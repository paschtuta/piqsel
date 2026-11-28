<script lang="ts">
  import Avatar from '../components/Avatar.svelte';
  import FollowButton from '../components/FollowButton.svelte';
  import Icon from '../components/Icon.svelte';
  import Masonry from '../components/Masonry.svelte';
  import Rarity from '../components/Rarity.svelte';
  import ReportDialog from '../components/ReportDialog.svelte';
  import { router } from '../lib/router.svelte';
  import { session } from '../lib/session.svelte';
  import { friendlyError, POST_FIELDS, publicUrl, supabase, type Comment, type Post } from '../lib/supabase';
  import { ui } from '../lib/ui.svelte';
  import { compact, timeAgo } from '../lib/util';

  let { id }: { id: string } = $props();

  let post = $state<Post | null>(null);
  let missing = $state(false);
  let liked = $state(false);
  let likeBurst = $state(false);
  let comments = $state<Comment[]>([]);
  let draft = $state('');
  let sending = $state(false);
  let reporting = $state(false);
  let more = $state<Post[]>([]);
  let imageLoaded = $state(false);

  $effect(() => {
    void load();
  });

  async function load() {
    const { data } = await supabase.from('posts').select(POST_FIELDS).eq('id', id).maybeSingle();
    if (!data) {
      missing = true;
      return;
    }
    post = data as unknown as Post;
    document.title = `${post.title} · Piqsel`;
    const [c, m] = await Promise.all([
      supabase.from('comments').select('id,post_id,user_id,body,created_at,author:profiles!comments_user_id_fkey(username,display_name,avatar_path)')
        .eq('post_id', id).order('created_at', { ascending: true }).limit(200),
      supabase.from('posts').select(POST_FIELDS).eq('user_id', post.user_id).eq('status', 'public').neq('id', id)
        .order('created_at', { ascending: false }).limit(12),
    ]);
    comments = (c.data ?? []) as unknown as Comment[];
    more = (m.data ?? []) as unknown as Post[];
    if (session.userId) {
      const { data: like } = await supabase.from('likes').select('post_id').eq('post_id', id).eq('user_id', session.userId).maybeSingle();
      liked = Boolean(like);
    }
  }

  async function toggleLike() {
    if (!post) return;
    if (!session.userId) return router.go('/login');
    const next = !liked;
    liked = next;
    post.like_count += next ? 1 : -1;
    if (next) {
      likeBurst = true;
      setTimeout(() => (likeBurst = false), 500);
    }
    const { error } = next
      ? await supabase.from('likes').insert({ post_id: post.id })
      : await supabase.from('likes').delete().eq('post_id', post.id).eq('user_id', session.userId);
    if (error && !error.message.includes('duplicate key')) {
      liked = !next;
      post.like_count += next ? -1 : 1;
      ui.toast(friendlyError(error), 'error');
    }
  }

  async function sendComment(e: SubmitEvent) {
    e.preventDefault();
    if (!post || !draft.trim()) return;
    sending = true;
    const { data, error } = await supabase.from('comments').insert({ post_id: post.id, body: draft.trim() })
      .select('id,post_id,user_id,body,created_at,author:profiles!comments_user_id_fkey(username,display_name,avatar_path)').single();
    sending = false;
    if (error) return ui.toast(friendlyError(error), 'error');
    comments.push(data as unknown as Comment);
    post.comment_count += 1;
    draft = '';
  }

  async function deleteComment(comment: Comment) {
    const { error } = await supabase.from('comments').delete().eq('id', comment.id);
    if (error) return ui.toast(friendlyError(error), 'error');
    comments = comments.filter((c) => c.id !== comment.id);
    if (post) post.comment_count -= 1;
  }

  async function share() {
    try {
      await navigator.clipboard.writeText(location.href);
      ui.toast('Link copied.');
    } catch {
      ui.toast(location.href);
    }
  }

  async function deletePost() {
    if (!post || !confirm('Delete this post? This can’t be undone.')) return;
    await supabase.storage.from('posts').remove([post.image_path, post.thumb_path]);
    const { error } = await supabase.from('posts').delete().eq('id', post.id);
    if (error) return ui.toast(friendlyError(error), 'error');
    ui.toast('Post deleted.');
    router.go(`/@${post.author.username}`);
  }

  async function moderate(status: 'public' | 'hidden' | 'removed') {
    if (!post) return;
    const { error } = await supabase.rpc('moderate_post', { target: post.id, new_status: status });
    if (error) return ui.toast(friendlyError(error), 'error');
    post.status = status;
    ui.toast(`Post is now ${status}.`);
  }

  const mine = $derived(post && session.userId === post.user_id);
</script>

<div class="container">
  {#if missing}
    <div class="card gone">
      <h2>This post isn't available</h2>
      <p class="muted">It may have been deleted or hidden by moderators.</p>
      <a class="btn" href="/">Back to Explore</a>
    </div>
  {:else if post}
    <article class="layout card rise">
      <div class="media" style:aspect-ratio="{post.width} / {post.height}">
        <img src={publicUrl('posts', post.image_path)} alt={post.title} class:loaded={imageLoaded} onload={() => (imageLoaded = true)} />
        {#if post.status !== 'public'}<span class="status">{post.status}</span>{/if}
      </div>

      <div class="side">
        <div class="toolbar">
          <button class="btn like" class:liked onclick={toggleLike} aria-pressed={liked}>
            <span class:burst={likeBurst}><Icon name="heart" filled={liked} /></span>
            {compact(post.like_count)}
          </button>
          <button class="btn icon" aria-label="Copy link" onclick={share}><Icon name="share" /></button>
          {#if session.userId && !mine}
            <button class="btn icon" aria-label="Report" title="Report" onclick={() => (reporting = true)}><Icon name="flag" /></button>
          {/if}
          {#if mine || session.profile?.is_admin}
            <button class="btn icon danger" aria-label="Delete post" title="Delete" onclick={deletePost}><Icon name="trash" /></button>
          {/if}
        </div>

        <h1>{post.title}</h1>
        {#if post.description}<p class="desc">{post.description}</p>{/if}
        <p class="faint small">
          {timeAgo(post.created_at)}
          {#if post.original_width}· upscaled from {post.original_width}×{post.original_height}{/if}
        </p>

        <div class="author">
          <a href="/@{post.author.username}" class="who">
            <Avatar user={post.author} size={40} />
            <span>
              <strong>{post.author.display_name || post.author.username}</strong>
              <span class="faint">@{post.author.username} <Rarity username={post.author.username} /></span>
            </span>
          </a>
          <FollowButton userId={post.user_id} />
        </div>

        {#if session.profile?.is_admin}
          <div class="mod card">
            <span class="faint small">Moderation · {post.report_count} report{post.report_count === 1 ? '' : 's'}</span>
            <div class="row">
              <button class="btn small" disabled={post.status === 'public'} onclick={() => moderate('public')}>Restore</button>
              <button class="btn small" disabled={post.status === 'hidden'} onclick={() => moderate('hidden')}>Hide</button>
              <button class="btn small danger" disabled={post.status === 'removed'} onclick={() => moderate('removed')}>Remove</button>
            </div>
          </div>
        {/if}

        <section class="comments">
          <h3>{post.comment_count} comment{post.comment_count === 1 ? '' : 's'}</h3>
          {#each comments as comment (comment.id)}
            <div class="comment">
              <a href="/@{comment.author.username}"><Avatar user={comment.author} size={30} /></a>
              <div class="bubble">
                <div class="line">
                  <a href="/@{comment.author.username}"><strong>{comment.author.display_name || comment.author.username}</strong></a>
                  <span class="faint small">{timeAgo(comment.created_at)}</span>
                  {#if comment.user_id === session.userId || mine || session.profile?.is_admin}
                    <button class="del" aria-label="Delete comment" onclick={() => deleteComment(comment)}><Icon name="close" size={13} /></button>
                  {/if}
                </div>
                <p>{comment.body}</p>
              </div>
            </div>
          {/each}
          {#if session.userId && post.status === 'public'}
            <form class="compose" onsubmit={sendComment}>
              <input class="input" maxlength="500" placeholder="Add a comment" bind:value={draft} />
              <button class="btn primary" disabled={sending || !draft.trim()}>Post</button>
            </form>
          {:else if !session.userId}
            <p class="muted small"><a class="link" href="/login">Log in</a> to like and comment.</p>
          {/if}
        </section>
      </div>
    </article>

    {#if more.length}
      <h2 class="more-title">More from {post.author.display_name || post.author.username}</h2>
      <Masonry posts={more} />
    {/if}
  {:else}
    <div class="layout card"><div class="media skeleton" style="aspect-ratio: 4 / 3"></div><div class="side"></div></div>
  {/if}
</div>

{#if reporting && post}
  <ReportDialog postId={post.id} onclose={() => (reporting = false)} />
{/if}

<style>
  .layout { display: grid; grid-template-columns: minmax(0, 1.35fr) minmax(300px, 1fr); overflow: hidden; }
  @media (max-width: 860px) { .layout { grid-template-columns: 1fr; } }
  .media { position: relative; background: var(--surface-2); max-height: 82vh; width: 100%; }
  .media img { width: 100%; height: 100%; object-fit: contain; opacity: 0; transition: opacity 0.4s; }
  .media img.loaded { opacity: 1; }
  .status { position: absolute; top: 12px; left: 12px; padding: 4px 10px; border-radius: 8px; background: var(--danger); color: #fff; font-size: 12px; font-weight: 600; text-transform: uppercase; }
  .side { padding: 22px; display: flex; flex-direction: column; gap: 12px; min-width: 0; }
  .toolbar { display: flex; gap: 8px; }
  .like.liked { color: var(--like); }
  .like span { display: inline-flex; }
  .burst { animation: burst 0.5s cubic-bezier(0.2, 0.9, 0.3, 1.4); }
  @keyframes burst { 30% { transform: scale(1.45); } 100% { transform: scale(1); } }
  h1 { font-size: 26px; line-height: 1.2; word-wrap: break-word; }
  .desc { margin: 0; line-height: 1.55; white-space: pre-wrap; word-wrap: break-word; }
  .small { font-size: 13px; margin: 0; }
  .author { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 8px 0; }
  .who { display: flex; align-items: center; gap: 10px; min-width: 0; }
  .who > span { display: flex; flex-direction: column; font-size: 14px; }
  .mod { padding: 12px; display: grid; gap: 8px; }
  .row { display: flex; gap: 8px; }
  .comments { border-top: 1px solid var(--line); padding-top: 14px; display: grid; gap: 12px; }
  .comments h3 { font-size: 15px; }
  .comment { display: flex; gap: 10px; }
  .bubble { flex: 1; min-width: 0; }
  .line { display: flex; align-items: center; gap: 8px; font-size: 14px; }
  .bubble p { margin: 2px 0 0; font-size: 14px; line-height: 1.45; word-wrap: break-word; }
  .del { margin-left: auto; border: 0; background: none; color: var(--text-3); cursor: pointer; padding: 2px; border-radius: 6px; }
  .del:hover { color: var(--danger); }
  .compose { display: flex; gap: 8px; }
  .link { text-decoration: underline; }
  .gone { padding: 40px; text-align: center; display: grid; gap: 10px; justify-items: center; max-width: 460px; margin: 40px auto; }
  .gone p { margin: 0; }
  .more-title { font-size: 20px; margin: 36px 0 18px; }
</style>
