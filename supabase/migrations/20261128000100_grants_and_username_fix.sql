-- New Supabase projects don't grant table access to the API roles by default, so the website
-- got "permission denied". Grant exactly what the row level security policies expect; the
-- policies still decide which rows each user can see or change.

grant usage on schema public to anon, authenticated;

grant select on public.profiles, public.posts, public.likes, public.comments, public.follows to anon, authenticated;
grant select, insert, delete on public.history to authenticated;
grant insert, delete on public.posts to authenticated;
grant insert, delete on public.likes, public.comments, public.follows to authenticated;
grant select, insert on public.reports to authenticated;

grant execute on function public.is_admin() to anon, authenticated;

-- username_available() compared reserved_usernames.name with itself: inside the subquery the
-- unqualified "name" resolved to the table's column instead of the function parameter, so every
-- name looked reserved. Use the positional parameter so there is nothing to confuse it with.
create or replace function public.username_available(name text)
returns boolean language sql stable security definer set search_path = public as $$
  select public.normalize_username($1) ~ '^[a-z0-9_.]{1,20}$'
     and public.normalize_username($1) !~ '(^\.)|(\.$)|(\.\.)'
     and not exists (select 1 from public.reserved_usernames r where r.name = public.normalize_username($1))
     and not exists (select 1 from public.profiles p where p.username = public.normalize_username($1));
$$;
