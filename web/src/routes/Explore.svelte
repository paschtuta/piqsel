<script lang="ts">
  import Logo from '../components/Logo.svelte';
  import Masonry from '../components/Masonry.svelte';
  import { router } from '../lib/router.svelte';
  import { session } from '../lib/session.svelte';
  import { POST_FIELDS, supabase, type Post } from '../lib/supabase';

  let { tab }: { tab: 'new' | 'following' } = $props();

  const PAGE = 30;
  let posts = $state<Post[]>([]);
  let loading = $state(false);
  let done = $state(false);
  let followingIds = $state<string[] | null>(null);
  let sentinel = $state<HTMLElement>();

  async function loadMore() {
    if (loading || done) return;
    loading = true;
    let query = supabase.from('posts').select(POST_FIELDS).eq('status', 'public').order('created_at', { ascending: false });
    if (tab === 'following') {
      if (!session.userId) {
        loading = false;
        return router.go('/login', true);
      }
      if (followingIds === null) {
        const { data } = await supabase.from('follows').select('followee_id').eq('follower_id', session.userId);
        followingIds = (data ?? []).map((f) => f.followee_id);
      }
      if (followingIds.length === 0) {
        done = true;
        loading = false;
        return;
      }
      query = query.in('user_id', followingIds);
    }
    const { data } = await query.range(posts.length, posts.length + PAGE - 1);
    const page = (data ?? []) as unknown as Post[];
    posts.push(...page);
    done = page.length < PAGE;
    loading = false;
  }

  // Load the next page whenever the bottom of the feed scrolls into view.
  $effect(() => {
    if (!sentinel || !session.ready) return;
    const observer = new IntersectionObserver((entries) => entries[0].isIntersecting && loadMore(), { rootMargin: '800px' });
    observer.observe(sentinel);
    return () => observer.disconnect();
  });
</script>

<div class="container">
  {#if tab === 'new' && !session.userId && session.ready}
    <section class="hero rise">
      <Logo size={44} />
      <h1>Every pixel, <span class="iris-text">sharper</span>.</h1>
      <p class="muted">Discover art and photos upscaled with Piqsel. Follow creators, like and comment, and share your own from the app.</p>
      <div class="cta">
        <a class="btn primary" href="/register">Join Piqsel</a>
        <a class="btn" href="/download">Get the app</a>
      </div>
    </section>
  {/if}

  {#if tab === 'following'}
    <h2 class="heading">Following</h2>
  {/if}

  <Masonry {posts} />

  {#if loading}
    <div class="loading">
      {#each Array(6) as _, i (i)}<div class="ghost skeleton" style:height="{160 + ((i * 53) % 140)}px"></div>{/each}
    </div>
  {:else if done && posts.length === 0}
    <div class="empty card">
      {#if tab === 'following'}
        <p><strong>Nothing here yet.</strong></p>
        <p class="muted">Follow creators from their profiles and their new posts show up here.</p>
        <a class="btn" href="/">Explore</a>
      {:else}
        <p><strong>No posts yet.</strong></p>
        <p class="muted">Be the first: publish an upscaled image from the Piqsel app.</p>
        <a class="btn" href="/download">Get the app</a>
      {/if}
    </div>
  {/if}
  <div bind:this={sentinel} class="sentinel"></div>
</div>

<style>
  .hero { display: flex; flex-direction: column; align-items: center; text-align: center; gap: 14px; padding: 28px 0 40px; }
  .hero h1 { font-size: clamp(30px, 5vw, 48px); }
  .hero p { max-width: 520px; margin: 0; font-size: 16px; line-height: 1.5; }
  .cta { display: flex; gap: 10px; margin-top: 6px; }
  .heading { font-size: 24px; margin-bottom: 20px; }
  .loading { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 16px; margin-top: 16px; }
  .ghost { border-radius: var(--radius); }
  .empty { display: flex; flex-direction: column; align-items: center; gap: 6px; padding: 40px 20px; text-align: center; max-width: 480px; margin: 20px auto; }
  .empty p { margin: 0; }
  .empty .btn { margin-top: 10px; }
  .sentinel { height: 1px; }
</style>
