-- Fixes from Supabase's security advisor (`supabase db advisors`).

-- Trigger functions are only meant to run as triggers; nobody should call them through the API.
revoke execute on function public.bump_counters() from public, anon, authenticated;
revoke execute on function public.enforce_rate_limits() from public, anon, authenticated;
revoke execute on function public.handle_report() from public, anon, authenticated;

-- Account actions need a signed-in user (they also check auth.uid() themselves).
revoke execute on function public.change_username(text) from public, anon;
revoke execute on function public.delete_my_account() from public, anon;
revoke execute on function public.moderate_post(uuid, text) from public, anon;

alter function public.normalize_username(text) set search_path = public;

-- Wrap auth.uid() in a sub-select so Postgres evaluates it once per query instead of once per row.
drop policy "edit own profile" on public.profiles;
create policy "edit own profile" on public.profiles for update
  using (id = (select auth.uid())) with check (id = (select auth.uid()));

drop policy "own history" on public.history;
drop policy "add own history" on public.history;
drop policy "delete own history" on public.history;
create policy "own history" on public.history for select using (user_id = (select auth.uid()));
create policy "add own history" on public.history for insert with check (user_id = (select auth.uid()));
create policy "delete own history" on public.history for delete using (user_id = (select auth.uid()));

drop policy "visible posts" on public.posts;
drop policy "publish own posts" on public.posts;
drop policy "edit own posts" on public.posts;
drop policy "delete own posts" on public.posts;
create policy "visible posts" on public.posts for select
  using (status = 'public' or user_id = (select auth.uid()) or (select public.is_admin()));
create policy "publish own posts" on public.posts for insert
  with check (user_id = (select auth.uid()) and status = 'public' and like_count = 0 and comment_count = 0 and report_count = 0);
create policy "edit own posts" on public.posts for update
  using (user_id = (select auth.uid())) with check (user_id = (select auth.uid()));
create policy "delete own posts" on public.posts for delete
  using (user_id = (select auth.uid()) or (select public.is_admin()));

drop policy "like as self" on public.likes;
drop policy "unlike as self" on public.likes;
create policy "like as self" on public.likes for insert
  with check (user_id = (select auth.uid()) and exists (select 1 from public.posts p where p.id = post_id and p.status = 'public'));
create policy "unlike as self" on public.likes for delete using (user_id = (select auth.uid()));

drop policy "comments on visible posts" on public.comments;
drop policy "comment as self" on public.comments;
drop policy "delete comment" on public.comments;
create policy "comments on visible posts" on public.comments for select
  using (exists (select 1 from public.posts p where p.id = post_id
    and (p.status = 'public' or p.user_id = (select auth.uid()) or (select public.is_admin()))));
create policy "comment as self" on public.comments for insert
  with check (user_id = (select auth.uid()) and exists (select 1 from public.posts p where p.id = post_id and p.status = 'public'));
create policy "delete comment" on public.comments for delete
  using (user_id = (select auth.uid()) or (select public.is_admin())
    or exists (select 1 from public.posts p where p.id = post_id and p.user_id = (select auth.uid())));

drop policy "follow as self" on public.follows;
drop policy "unfollow as self" on public.follows;
create policy "follow as self" on public.follows for insert with check (follower_id = (select auth.uid()));
create policy "unfollow as self" on public.follows for delete using (follower_id = (select auth.uid()));

drop policy "report as self" on public.reports;
drop policy "see own reports or moderate" on public.reports;
create policy "report as self" on public.reports for insert
  with check (reporter_id = (select auth.uid()) and resolved = false);
create policy "see own reports or moderate" on public.reports for select
  using (reporter_id = (select auth.uid()) or (select public.is_admin()));
