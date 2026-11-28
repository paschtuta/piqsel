<script lang="ts">
  import Logo from '../components/Logo.svelte';
  import Rarity from '../components/Rarity.svelte';
  import { router } from '../lib/router.svelte';
  import { session } from '../lib/session.svelte';
  import { friendlyError, supabase } from '../lib/supabase';
  import { ui } from '../lib/ui.svelte';
  import { debounce, usernameProblem } from '../lib/util';

  let { mode }: { mode: 'login' | 'register' } = $props();

  let email = $state('');
  let password = $state('');
  let username = $state('');
  let displayName = $state('');
  let ageOk = $state(false);
  let busy = $state(false);
  let error = $state('');
  let checkEmail = $state(false);
  let availability = $state<'idle' | 'checking' | 'free' | 'taken'>('idle');

  const nameProblem = $derived(username ? usernameProblem(username) : null);

  const check = debounce(async (name: string) => {
    const { data } = await supabase.rpc('username_available', { name });
    if (name === username) availability = data ? 'free' : 'taken';
  }, 350);

  function onUsername(e: Event) {
    username = (e.target as HTMLInputElement).value.toLowerCase().replace(/\s/g, '');
    availability = 'idle';
    if (username && !usernameProblem(username)) {
      availability = 'checking';
      check(username);
    }
  }

  $effect(() => {
    if (session.userId && !checkEmail) router.go('/', true);
  });

  async function submit(e: SubmitEvent) {
    e.preventDefault();
    error = '';
    busy = true;
    try {
      if (mode === 'login') {
        const { error: err } = await supabase.auth.signInWithPassword({ email, password });
        if (err) throw err;
        await session.loadProfile();
        ui.toast('Welcome back.');
        router.go('/');
      } else {
        if (nameProblem || availability === 'taken') throw new Error(nameProblem ?? 'USERNAME_TAKEN');
        const { data, error: err } = await supabase.auth.signUp({
          email,
          password,
          options: { data: { username, display_name: displayName.trim() }, emailRedirectTo: `${location.origin}/` },
        });
        if (err) throw err;
        if (data.session) {
          await session.loadProfile();
          ui.toast(`Welcome to Piqsel, @${username}!`);
          router.go(`/@${username}`);
        } else {
          checkEmail = true;
        }
      }
    } catch (err) {
      error = friendlyError(err);
    } finally {
      busy = false;
    }
  }

  async function forgot() {
    if (!email) {
      error = 'Enter your email above first.';
      return;
    }
    const { error: err } = await supabase.auth.resetPasswordForEmail(email, { redirectTo: `${location.origin}/reset` });
    if (err) error = friendlyError(err);
    else ui.toast('If that email has an account, a reset link is on its way.');
  }
</script>

<div class="container">
  <div class="panel card rise">
    <div class="top">
      <Logo size={36} />
      <h1>{mode === 'login' ? 'Welcome back' : 'Join Piqsel'}</h1>
      <p class="muted">{mode === 'login' ? 'Log in to like, comment and follow.' : 'Claim your username before someone else does.'}</p>
    </div>

    {#if checkEmail}
      <div class="sent">
        <p><strong>Check your inbox.</strong></p>
        <p class="muted">We sent a confirmation link to {email}. Your username <strong>@{username}</strong> is reserved for you.</p>
      </div>
    {:else}
      <form onsubmit={submit}>
        {#if mode === 'register'}
          <label class="field">
            <span>Username</span>
            <div class="username">
              <span class="at">@</span>
              <input class="input" value={username} oninput={onUsername} maxlength="20" autocomplete="username" required
                placeholder="pick something short" autocapitalize="off" spellcheck="false" />
            </div>
            <div class="status">
              {#if nameProblem}
                <span class="error">{nameProblem}</span>
              {:else if availability === 'checking'}
                <span class="hint">Checking…</span>
              {:else if availability === 'free'}
                <span class="ok">@{username} is available</span> <Rarity {username} />
              {:else if availability === 'taken'}
                <span class="error">@{username} is taken</span>
              {:else}
                <span class="hint">1–4 letter names are rare. Letters, numbers, _ and . only.</span>
              {/if}
            </div>
          </label>
          <label class="field">
            <span>Display name <span class="faint">(optional)</span></span>
            <input class="input" bind:value={displayName} maxlength="40" />
          </label>
        {/if}
        <label class="field">
          <span>Email</span>
          <input class="input" type="email" bind:value={email} autocomplete="email" required />
        </label>
        <label class="field">
          <span>Password</span>
          <input class="input" type="password" bind:value={password} minlength="8" required
            autocomplete={mode === 'login' ? 'current-password' : 'new-password'} />
          {#if mode === 'register'}<span class="hint">At least 8 characters.</span>{/if}
        </label>
        {#if mode === 'register'}
          <label class="check">
            <input type="checkbox" bind:checked={ageOk} required />
            <span>I'm at least 13 and agree to the <a href="/terms" target="_blank">Terms</a> and <a href="/privacy" target="_blank">Privacy Policy</a>.</span>
          </label>
        {/if}
        {#if error}<p class="error">{error}</p>{/if}
        <button class="btn primary submit" disabled={busy || (mode === 'register' && (!ageOk || availability === 'taken' || !!nameProblem))}>
          {busy ? 'One moment…' : mode === 'login' ? 'Log in' : 'Create account'}
        </button>
        {#if mode === 'login'}
          <button type="button" class="btn ghost small" onclick={forgot}>Forgot password?</button>
        {/if}
      </form>
    {/if}

    <p class="switch muted">
      {#if mode === 'login'}New here? <a href="/register">Create an account</a>{:else}Already have an account? <a href="/login">Log in</a>{/if}
    </p>
  </div>
</div>

<style>
  .panel { max-width: 420px; margin: 12px auto; padding: 28px; display: grid; gap: 20px; }
  .top { display: flex; flex-direction: column; align-items: center; gap: 8px; text-align: center; }
  .top h1 { font-size: 26px; margin-top: 6px; }
  .top p { margin: 0; }
  form { display: grid; gap: 14px; }
  .username { position: relative; }
  .at { position: absolute; left: 14px; top: 50%; transform: translateY(-50%); color: var(--text-3); }
  .username .input { padding-left: 30px; }
  .status { min-height: 20px; display: flex; align-items: center; gap: 8px; font-size: 13px; }
  .ok { color: #5fd3a8; font-size: 13px; }
  .check { display: flex; gap: 10px; align-items: flex-start; font-size: 13px; color: var(--text-2); line-height: 1.45; }
  .check input { margin-top: 3px; accent-color: var(--text); }
  .check a, .switch a { color: var(--text); text-decoration: underline; }
  .submit { height: 46px; }
  .switch { text-align: center; margin: 0; font-size: 14px; }
  .sent { text-align: center; display: grid; gap: 6px; }
  .sent p { margin: 0; }
</style>
