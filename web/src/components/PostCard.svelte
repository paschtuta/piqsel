<script lang="ts">
  import { publicUrl, type Post } from '../lib/supabase';
  import { compact } from '../lib/util';
  import Avatar from './Avatar.svelte';
  import Icon from './Icon.svelte';

  let { post }: { post: Post } = $props();
  let loaded = $state(false);
</script>

<a class="card-link rise" href="/p/{post.id}">
  <div class="frame" style:aspect-ratio="{post.width} / {post.height}" class:skeleton={!loaded}>
    <img src={publicUrl('posts', post.thumb_path)} alt={post.title} loading="lazy" onload={() => (loaded = true)} class:loaded />
    <div class="overlay">
      <span class="stat"><Icon name="heart" size={14} filled /> {compact(post.like_count)}</span>
      {#if post.comment_count}<span class="stat"><Icon name="comment" size={14} /> {compact(post.comment_count)}</span>{/if}
    </div>
  </div>
  <div class="meta">
    <span class="title">{post.title}</span>
    <span class="by"><Avatar user={post.author} size={18} /> {post.author.display_name || post.author.username}</span>
  </div>
</a>

<style>
  .card-link { display: block; }
  .frame {
    position: relative;
    border-radius: var(--radius);
    overflow: hidden;
    background: var(--surface-2);
    transition: transform 0.2s cubic-bezier(0.2, 0.8, 0.2, 1), box-shadow 0.2s;
  }
  .card-link:hover .frame { transform: translateY(-2px); box-shadow: var(--shadow); }
  img { width: 100%; height: 100%; object-fit: cover; opacity: 0; transition: opacity 0.35s; }
  img.loaded { opacity: 1; }
  .overlay {
    position: absolute; inset: auto 0 0 0;
    display: flex; gap: 10px; padding: 28px 12px 10px;
    background: linear-gradient(transparent, rgba(0, 0, 0, 0.55));
    color: #fff; font-size: 13px; font-weight: 500;
    opacity: 0; transition: opacity 0.2s;
  }
  .card-link:hover .overlay { opacity: 1; }
  .stat { display: inline-flex; align-items: center; gap: 4px; }
  .meta { display: flex; flex-direction: column; gap: 4px; padding: 8px 4px 0; }
  .title { font-size: 14px; font-weight: 500; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .by { display: flex; align-items: center; gap: 6px; font-size: 12.5px; color: var(--text-2); }
</style>
