<script lang="ts">
  import { router } from '../lib/router.svelte';
  import { session } from '../lib/session.svelte';
  import { friendlyError, supabase } from '../lib/supabase';
  import { ui } from '../lib/ui.svelte';

  // The emailed reset link signs the user in temporarily; here they choose a new password.
  let password = $state('');
  let busy = $state(false);
  let error = $state('');

  async function submit(e: SubmitEvent) {
    e.preventDefault();
    busy = true;
    const { error: err } = await supabase.auth.updateUser({ password });
    busy = false;
    if (err) return (error = friendlyError(err));
    ui.toast('Password updated.');
    router.go('/');
  }
</script>

<div class="container">
  <form class="panel card" onsubmit={submit}>
    <h1>Choose a new password</h1>
    {#if !session.userId && session.ready}
      <p class="muted">This reset link has expired. Request a new one from the <a href="/login">login page</a>.</p>
    {:else}
      <label class="field">
        <span>New password</span>
        <input class="input" type="password" minlength="8" required bind:value={password} autocomplete="new-password" />
      </label>
      {#if error}<p class="error">{error}</p>{/if}
      <button class="btn primary" disabled={busy}>Save password</button>
    {/if}
  </form>
</div>

<style>
  .panel { max-width: 420px; margin: 12px auto; padding: 28px; display: grid; gap: 14px; }
  h1 { font-size: 22px; }
  p { margin: 0; }
  a { text-decoration: underline; }
</style>
