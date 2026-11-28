-- Piqsel community backend: profiles with Discord-style usernames, synced upscale history,
-- published posts, likes, comments, follows and reports. Every table has row level security;
-- the public website and the apps talk to the database directly with the anon key, so these
-- policies are the actual security boundary.

create extension if not exists citext;

-- ───────────────────────── Profiles & usernames ─────────────────────────

-- Names nobody can register (impersonation, routes on the website, generic system words).
create table public.reserved_usernames (name citext primary key);
insert into public.reserved_usernames (name) values
  ('admin'), ('administrator'), ('mod'), ('moderator'), ('moderation'), ('piqsel'), ('support'),
  ('help'), ('staff'), ('official'), ('team'), ('root'), ('system'), ('api'), ('www'), ('app'),
  ('settings'), ('login'), ('logout'), ('register'), ('signup'), ('about'), ('terms'), ('privacy'),
  ('explore'), ('following'), ('feed'), ('post'), ('posts'), ('user'), ('users'), ('me'),
  ('null'), ('undefined'), ('anonymous'), ('guest'), ('deleted');

create table public.profiles (
  id uuid primary key references auth.users (id) on delete cascade,
  -- 1-20 chars, lowercase letters, digits, underscore and dot; no leading, trailing or double dots.
  username citext not null unique
    check (username::text = lower(username::text)
       and username::text ~ '^[a-z0-9_.]{1,20}$'
       and username::text !~ '(^\.)|(\.$)|(\.\.)'),
  display_name text check (char_length(display_name) <= 40),
  bio text check (char_length(bio) <= 160),
  avatar_path text,
  is_admin boolean not null default false,
  follower_count integer not null default 0,
  following_count integer not null default 0,
  post_count integer not null default 0,
  username_changed_at timestamptz not null default now(),
  created_at timestamptz not null default now()
);

create or replace function public.normalize_username(name text)
returns text language sql immutable as $$ select lower(trim(name)) $$;

-- Live "is this name free?" check for the sign-up and settings forms.
create or replace function public.username_available(name text)
returns boolean language sql stable security definer set search_path = public as $$
  select public.normalize_username(name) ~ '^[a-z0-9_.]{1,20}$'
     and public.normalize_username(name) !~ '(^\.)|(\.$)|(\.\.)'
     and not exists (select 1 from public.reserved_usernames r where r.name = public.normalize_username(name))
     and not exists (select 1 from public.profiles p where p.username = public.normalize_username(name));
$$;

-- Creates the profile when an account is registered. The username comes from the sign-up
-- metadata; if it is taken or invalid the whole sign-up fails, so names are first come, first served.
create or replace function public.handle_new_user()
returns trigger language plpgsql security definer set search_path = public as $$
declare
  wanted text := public.normalize_username(new.raw_user_meta_data ->> 'username');
begin
  if wanted is null or not public.username_available(wanted) then
    raise exception 'USERNAME_TAKEN' using errcode = 'unique_violation';
  end if;
  insert into public.profiles (id, username, display_name)
  values (new.id, wanted, nullif(trim(new.raw_user_meta_data ->> 'display_name'), ''));
  return new;
end $$;

create trigger on_auth_user_created
  after insert on auth.users
  for each row execute function public.handle_new_user();

-- Changing a username: once every 7 days, so rare short names can't be farmed by cycling.
create or replace function public.change_username(new_name text)
returns void language plpgsql security definer set search_path = public as $$
declare
  wanted text := public.normalize_username(new_name);
  last_change timestamptz;
begin
  if auth.uid() is null then raise exception 'NOT_SIGNED_IN'; end if;
  select username_changed_at into last_change from public.profiles where id = auth.uid();
  if last_change > now() - interval '7 days' then
    raise exception 'USERNAME_COOLDOWN';
  end if;
  if not public.username_available(wanted) then
    raise exception 'USERNAME_TAKEN';
  end if;
  update public.profiles set username = wanted, username_changed_at = now() where id = auth.uid();
end $$;

-- ───────────────────────── History (synced upscale log) ─────────────────────────

create table public.history (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null default auth.uid() references public.profiles (id) on delete cascade,
  file_name text check (char_length(file_name) <= 255),
  src_width integer, src_height integer,
  out_width integer, out_height integer,
  engine text check (engine in ('ai', 'fast')),
  model text check (char_length(model) <= 40),
  format text check (format in ('png', 'jpg', 'webp')),
  bytes bigint,
  seconds real,
  thumb_path text,
  created_at timestamptz not null default now()
);
create index history_user_created on public.history (user_id, created_at desc);

-- ───────────────────────── Posts ─────────────────────────

create table public.posts (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null default auth.uid() references public.profiles (id) on delete cascade,
  title text not null check (char_length(title) between 1 and 80),
  description text check (char_length(description) <= 500),
  image_path text not null,
  thumb_path text not null,
  width integer not null check (width > 0),
  height integer not null check (height > 0),
  original_width integer,
  original_height integer,
  -- Score from the NSFW model in the app; anything at or above the threshold is refused.
  nsfw_score real not null check (nsfw_score >= 0 and nsfw_score < 0.5),
  status text not null default 'public' check (status in ('public', 'hidden', 'removed')),
  like_count integer not null default 0,
  comment_count integer not null default 0,
  report_count integer not null default 0,
  created_at timestamptz not null default now()
);
create index posts_public_created on public.posts (created_at desc) where status = 'public';
create index posts_user_created on public.posts (user_id, created_at desc);

create table public.likes (
  user_id uuid not null default auth.uid() references public.profiles (id) on delete cascade,
  post_id uuid not null references public.posts (id) on delete cascade,
  created_at timestamptz not null default now(),
  primary key (user_id, post_id)
);
create index likes_post on public.likes (post_id);

create table public.comments (
  id uuid primary key default gen_random_uuid(),
  post_id uuid not null references public.posts (id) on delete cascade,
  user_id uuid not null default auth.uid() references public.profiles (id) on delete cascade,
  body text not null check (char_length(trim(body)) between 1 and 500),
  created_at timestamptz not null default now()
);
create index comments_post_created on public.comments (post_id, created_at);

create table public.follows (
  follower_id uuid not null default auth.uid() references public.profiles (id) on delete cascade,
  followee_id uuid not null references public.profiles (id) on delete cascade,
  created_at timestamptz not null default now(),
  primary key (follower_id, followee_id),
  check (follower_id <> followee_id)
);
create index follows_followee on public.follows (followee_id);

create table public.reports (
  id uuid primary key default gen_random_uuid(),
  post_id uuid not null references public.posts (id) on delete cascade,
  reporter_id uuid not null default auth.uid() references public.profiles (id) on delete cascade,
  reason text not null check (reason in ('nsfw', 'violence', 'harassment', 'spam', 'copyright', 'other')),
  details text check (char_length(details) <= 500),
  resolved boolean not null default false,
  created_at timestamptz not null default now(),
  unique (post_id, reporter_id)
);

-- ───────────────────────── Counters, limits and auto-hide ─────────────────────────

create or replace function public.is_admin()
returns boolean language sql stable security definer set search_path = public as $$
  select coalesce((select is_admin from public.profiles where id = auth.uid()), false);
$$;

create or replace function public.bump_counters()
returns trigger language plpgsql security definer set search_path = public as $$
declare d integer := case when tg_op = 'INSERT' then 1 else -1 end;
begin
  if tg_table_name = 'likes' then
    update public.posts set like_count = greatest(0, like_count + d) where id = coalesce(new.post_id, old.post_id);
  elsif tg_table_name = 'comments' then
    update public.posts set comment_count = greatest(0, comment_count + d) where id = coalesce(new.post_id, old.post_id);
  elsif tg_table_name = 'follows' then
    update public.profiles set follower_count = greatest(0, follower_count + d) where id = coalesce(new.followee_id, old.followee_id);
    update public.profiles set following_count = greatest(0, following_count + d) where id = coalesce(new.follower_id, old.follower_id);
  elsif tg_table_name = 'posts' then
    update public.profiles set post_count = greatest(0, post_count + d) where id = coalesce(new.user_id, old.user_id);
  end if;
  return null;
end $$;

create trigger likes_count after insert or delete on public.likes for each row execute function public.bump_counters();
create trigger comments_count after insert or delete on public.comments for each row execute function public.bump_counters();
create trigger follows_count after insert or delete on public.follows for each row execute function public.bump_counters();
create trigger posts_count after insert or delete on public.posts for each row execute function public.bump_counters();

-- Anti-spam: 20 posts a day and 60 comments an hour per account.
create or replace function public.enforce_rate_limits()
returns trigger language plpgsql security definer set search_path = public as $$
begin
  if tg_table_name = 'posts' and (select count(*) from public.posts where user_id = new.user_id and created_at > now() - interval '1 day') >= 20 then
    raise exception 'RATE_LIMIT_POSTS';
  elsif tg_table_name = 'comments' and (select count(*) from public.comments where user_id = new.user_id and created_at > now() - interval '1 hour') >= 60 then
    raise exception 'RATE_LIMIT_COMMENTS';
  end if;
  return new;
end $$;

create trigger posts_rate before insert on public.posts for each row execute function public.enforce_rate_limits();
create trigger comments_rate before insert on public.comments for each row execute function public.enforce_rate_limits();

-- Three reports hide a post until a moderator reviews it.
create or replace function public.handle_report()
returns trigger language plpgsql security definer set search_path = public as $$
begin
  update public.posts
     set report_count = report_count + 1,
         status = case when status = 'public' and report_count + 1 >= 3 then 'hidden' else status end
   where id = new.post_id;
  return new;
end $$;

create trigger reports_count after insert on public.reports for each row execute function public.handle_report();

-- Moderator actions (website moderation page).
create or replace function public.moderate_post(target uuid, new_status text)
returns void language plpgsql security definer set search_path = public as $$
begin
  if not public.is_admin() then raise exception 'NOT_ADMIN'; end if;
  if new_status not in ('public', 'hidden', 'removed') then raise exception 'BAD_STATUS'; end if;
  update public.posts set status = new_status where id = target;
  update public.reports set resolved = true where post_id = target;
end $$;

-- Lets people delete their account; storage files are removed by the client first.
create or replace function public.delete_my_account()
returns void language plpgsql security definer set search_path = public, auth as $$
begin
  if auth.uid() is null then raise exception 'NOT_SIGNED_IN'; end if;
  delete from auth.users where id = auth.uid();
end $$;

-- ───────────────────────── Row level security ─────────────────────────

alter table public.reserved_usernames enable row level security;
alter table public.profiles enable row level security;
alter table public.history enable row level security;
alter table public.posts enable row level security;
alter table public.likes enable row level security;
alter table public.comments enable row level security;
alter table public.follows enable row level security;
alter table public.reports enable row level security;

create policy "profiles are public" on public.profiles for select using (true);
create policy "edit own profile" on public.profiles for update using (id = auth.uid()) with check (id = auth.uid());
-- Only these columns are editable directly; username goes through change_username(), is_admin never.
revoke update on public.profiles from anon, authenticated;
grant update (display_name, bio, avatar_path) on public.profiles to authenticated;

create policy "own history" on public.history for select using (user_id = auth.uid());
create policy "add own history" on public.history for insert with check (user_id = auth.uid());
create policy "delete own history" on public.history for delete using (user_id = auth.uid());

create policy "visible posts" on public.posts for select
  using (status = 'public' or user_id = auth.uid() or public.is_admin());
create policy "publish own posts" on public.posts for insert
  with check (user_id = auth.uid() and status = 'public' and like_count = 0 and comment_count = 0 and report_count = 0);
create policy "edit own posts" on public.posts for update using (user_id = auth.uid()) with check (user_id = auth.uid());
create policy "delete own posts" on public.posts for delete using (user_id = auth.uid() or public.is_admin());
revoke update on public.posts from anon, authenticated;
grant update (title, description) on public.posts to authenticated;

create policy "likes are public" on public.likes for select using (true);
create policy "like as self" on public.likes for insert
  with check (user_id = auth.uid() and exists (select 1 from public.posts p where p.id = post_id and p.status = 'public'));
create policy "unlike as self" on public.likes for delete using (user_id = auth.uid());

create policy "comments on visible posts" on public.comments for select
  using (exists (select 1 from public.posts p where p.id = post_id and (p.status = 'public' or p.user_id = auth.uid() or public.is_admin())));
create policy "comment as self" on public.comments for insert
  with check (user_id = auth.uid() and exists (select 1 from public.posts p where p.id = post_id and p.status = 'public'));
create policy "delete comment" on public.comments for delete
  using (user_id = auth.uid() or public.is_admin() or exists (select 1 from public.posts p where p.id = post_id and p.user_id = auth.uid()));

create policy "follows are public" on public.follows for select using (true);
create policy "follow as self" on public.follows for insert with check (follower_id = auth.uid());
create policy "unfollow as self" on public.follows for delete using (follower_id = auth.uid());

create policy "report as self" on public.reports for insert
  with check (reporter_id = auth.uid() and resolved = false);
create policy "see own reports or moderate" on public.reports for select
  using (reporter_id = auth.uid() or public.is_admin());

grant execute on function public.username_available(text) to anon, authenticated;
grant execute on function public.change_username(text) to authenticated;
grant execute on function public.moderate_post(uuid, text) to authenticated;
grant execute on function public.delete_my_account() to authenticated;
revoke execute on function public.handle_new_user() from anon, authenticated, public;

-- ───────────────────────── Storage ─────────────────────────
-- Each user writes only inside a folder named after their user id.

insert into storage.buckets (id, name, public, file_size_limit, allowed_mime_types) values
  ('avatars', 'avatars', true, 1048576, array['image/webp', 'image/png', 'image/jpeg']),
  ('posts', 'posts', true, 6291456, array['image/webp', 'image/jpeg']),
  ('history', 'history', false, 262144, array['image/webp', 'image/jpeg'])
on conflict (id) do nothing;

create policy "public images are readable" on storage.objects for select
  using (bucket_id in ('avatars', 'posts'));
create policy "own history thumbs are readable" on storage.objects for select
  using (bucket_id = 'history' and (storage.foldername(name))[1] = auth.uid()::text);
create policy "upload to own folder" on storage.objects for insert
  with check (bucket_id in ('avatars', 'posts', 'history') and (storage.foldername(name))[1] = auth.uid()::text);
create policy "replace own files" on storage.objects for update
  using (bucket_id in ('avatars', 'posts', 'history') and (storage.foldername(name))[1] = auth.uid()::text);
create policy "delete own files" on storage.objects for delete
  using (bucket_id in ('avatars', 'posts', 'history') and ((storage.foldername(name))[1] = auth.uid()::text or public.is_admin()));
