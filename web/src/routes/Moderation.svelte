<script lang="ts">
  import { router } from '../lib/router.svelte';
  import { session } from '../lib/session.svelte';
  import { friendlyError, publicUrl, supabase } from '../lib/supabase';
  import { ui } from '../lib/ui.svelte';
  import { timeAgo } from '../lib/util';

  type Report = {
    id: string;
    reason: string;
    details: string | null;
    created_at: string;
    post: { id: string; title: string; thumb_path: string; status: string; report_count: number; author: { username: string } } | null;
    reporter: { username: string } | null;
  };
  type Group = { post: NonNullable<Report['post']>; reports: Report[] };

  let groups = $state<Group[]>([]);
  let loaded = $state(false);

  $effect(() => {
    if (!session.ready) return;
    if (!session.profile?.is_admin) {
      router.go('/', true);
      return;
    }
    void load();
  });

  async function load() {
    const { data, error } = await supabase.from('reports')
      .select('id,reason,details,created_at,post:posts(id,title,thumb_path,status,report_count,author:profiles!posts_user_id_fkey(username)),reporter:profiles!reports_reporter_id_fkey(username)')
      .eq('resolved', false).order('created_at', { ascending: false }).limit(500);
    if (error) ui.toast(friendlyError(error), 'error');
    const byPost = new Map<string, Group>();
    for (const r of (data ?? []) as unknown as Report[]) {
      if (!r.post) continue;
      const g = byPost.get(r.post.id) ?? { post: r.post, reports: [] };
      g.reports.push(r);
      byPost.set(r.post.id, g);
    }
    groups = [...byPost.values()].sort((a, b) => b.reports.length - a.reports.length);
    loaded = true;
  }

  async function decide(group: Group, status: 'public' | 'removed') {
    const { error } = await supabase.rpc('moderate_post', { target: group.post.id, new_status: status });
    if (error) return ui.toast(friendlyError(error), 'error');
    groups = groups.filter((g) => g !== group);
    ui.toast(status === 'public' ? 'Post restored and reports cleared.' : 'Post removed.');
  }
</script>

<div class="container narrow">
  <h1>Moderation</h1>
  <p class="muted">Open reports, most-reported first. Posts with 3 or more reports are hidden automatically until you decide.</p>

  {#if loaded && groups.length === 0}
    <div class="card empty">All clear. No open reports.</div>
  {/if}

  {#each groups as group (group.post.id)}
    <article class="card item">
      <a href="/p/{group.post.id}" class="thumb"><img src={publicUrl('posts', group.post.thumb_path)} alt="" /></a>
      <div class="body">
        <div class="head">
          <a href="/p/{group.post.id}"><strong>{group.post.title}</strong></a>
          <span class="badge" class:hidden={group.post.status !== 'public'}>{group.post.status}</span>
        </div>
        <span class="faint small">by @{group.post.author.username} · {group.reports.length} open report{group.reports.length === 1 ? '' : 's'}</span>
        <ul>
          {#each group.reports as r (r.id)}
            <li><strong>{r.reason}</strong>{#if r.details}: {r.details}{/if} <span class="faint">· @{r.reporter?.username ?? 'deleted'} · {timeAgo(r.created_at)}</span></li>
          {/each}
        </ul>
        <div class="actions">
          <button class="btn small" onclick={() => decide(group, 'public')}>Keep it (dismiss reports)</button>
          <button class="btn small danger" onclick={() => decide(group, 'removed')}>Remove post</button>
        </div>
      </div>
    </article>
  {/each}
</div>

<style>
  .narrow { max-width: 820px; display: grid; gap: 14px; }
  h1 { font-size: 28px; }
  p { margin: 0; }
  .empty { padding: 30px; text-align: center; color: var(--text-2); }
  .item { display: flex; gap: 16px; padding: 14px; }
  .thumb { flex: none; width: 120px; height: 120px; border-radius: 12px; overflow: hidden; background: var(--surface-2); }
  .thumb img { width: 100%; height: 100%; object-fit: cover; }
  .body { flex: 1; min-width: 0; display: grid; gap: 6px; }
  .head { display: flex; gap: 10px; align-items: center; }
  .badge { font-size: 11px; font-weight: 600; text-transform: uppercase; padding: 2px 8px; border-radius: 6px; background: var(--surface-3); }
  .badge.hidden { background: var(--danger); color: #fff; }
  .small { font-size: 13px; }
  ul { margin: 0; padding-left: 18px; font-size: 14px; display: grid; gap: 4px; }
  .actions { display: flex; gap: 8px; margin-top: 4px; }
</style>
