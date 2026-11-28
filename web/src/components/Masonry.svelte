<script lang="ts">
  import type { Post } from '../lib/supabase';
  import PostCard from './PostCard.svelte';

  // Pinterest-style layout: each post goes into the currently shortest column, so the
  // newest posts stay at the top and loading more never reshuffles what's already shown.
  let { posts, minColumn = 236 }: { posts: Post[]; minColumn?: number } = $props();

  let width = $state(0);
  const gap = 16;
  const count = $derived(Math.max(2, Math.floor((width + gap) / (minColumn + gap))));
  const columns = $derived.by(() => {
    const cols: Post[][] = Array.from({ length: count }, () => []);
    const heights = new Array(count).fill(0);
    for (const post of posts) {
      const i = heights.indexOf(Math.min(...heights));
      cols[i].push(post);
      heights[i] += post.height / post.width + 0.25; // +0.25 for the caption row
    }
    return cols;
  });
</script>

<div class="masonry" bind:clientWidth={width} style:--gap="{gap}px">
  {#each columns as column, c (c)}
    <div class="column">
      {#each column as post (post.id)}
        <PostCard {post} />
      {/each}
    </div>
  {/each}
</div>

<style>
  .masonry { display: flex; gap: var(--gap); align-items: flex-start; }
  .column { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: var(--gap); }
</style>
