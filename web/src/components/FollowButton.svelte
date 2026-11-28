<script lang="ts">
  import { router } from '../lib/router.svelte';
  import { session } from '../lib/session.svelte';
  import { friendlyError, supabase } from '../lib/supabase';
  import { ui } from '../lib/ui.svelte';

  let { userId, onchange }: { userId: string; onchange?: (following: boolean) => void } = $props();

  let following = $state(false);
  let busy = $state(false);

  $effect(() => {
    const me = session.userId;
    if (!me || me === userId) return;
    supabase.from('follows').select('followee_id').eq('follower_id', me).eq('followee_id', userId).maybeSingle()
      .then(({ data }) => (following = Boolean(data)));
  });

  async function toggle() {
    if (!session.userId) return router.go('/login');
    busy = true;
    const next = !following;
    following = next; // optimistic
    const { error } = next
      ? await supabase.from('follows').insert({ followee_id: userId })
      : await supabase.from('follows').delete().eq('follower_id', session.userId).eq('followee_id', userId);
    busy = false;
    if (error) {
      following = !next;
      ui.toast(friendlyError(error), 'error');
    } else onchange?.(next);
  }
</script>

{#if session.userId !== userId}
  <button class="btn small" class:primary={!following} disabled={busy} onclick={toggle}>
    {following ? 'Following' : 'Follow'}
  </button>
{/if}
