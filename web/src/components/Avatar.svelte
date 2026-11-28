<script lang="ts">
  import { publicUrl, type Author } from '../lib/supabase';

  let { user, size = 36 }: { user: Pick<Author, 'username' | 'avatar_path' | 'display_name'> | null; size?: number } = $props();

  const url = $derived(publicUrl('avatars', user?.avatar_path));
  const initial = $derived((user?.display_name || user?.username || '?').slice(0, 1).toUpperCase());
</script>

<span class="avatar" style:width="{size}px" style:height="{size}px" style:font-size="{size * 0.42}px">
  {#if url}
    <img src={url} alt="" loading="lazy" />
  {:else}
    {initial}
  {/if}
</span>

<style>
  .avatar {
    flex: none;
    display: inline-grid;
    place-items: center;
    border-radius: 50%;
    overflow: hidden;
    background: var(--iris);
    color: #16171c;
    font-weight: 600;
  }
  img { width: 100%; height: 100%; object-fit: cover; }
</style>
