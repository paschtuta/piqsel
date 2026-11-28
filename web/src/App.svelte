<script lang="ts">
  import Nav from './components/Nav.svelte';
  import { router } from './lib/router.svelte';
  import { configured } from './lib/supabase';
  import { ui } from './lib/ui.svelte';
  import Auth from './routes/Auth.svelte';
  import Download from './routes/Download.svelte';
  import Explore from './routes/Explore.svelte';
  import Legal from './routes/Legal.svelte';
  import Moderation from './routes/Moderation.svelte';
  import NotFound from './routes/NotFound.svelte';
  import PostPage from './routes/Post.svelte';
  import Profile from './routes/Profile.svelte';
  import Reset from './routes/Reset.svelte';
  import Settings from './routes/Settings.svelte';

  const route = $derived(router.route);

  $effect(() => {
    const titles: Record<string, string> = {
      explore: 'Piqsel', login: 'Log in · Piqsel', register: 'Sign up · Piqsel', settings: 'Settings · Piqsel',
      moderation: 'Moderation · Piqsel', terms: 'Terms · Piqsel', privacy: 'Privacy · Piqsel',
      download: 'Get the app · Piqsel', reset: 'Reset password · Piqsel', notfound: 'Not found · Piqsel',
    };
    if (titles[route.name]) document.title = titles[route.name];
  });
</script>

<Nav />

<main>
  {#if !configured}
    <div class="container"><p class="card setup">The site isn't connected to its database yet (missing VITE_SUPABASE_URL / VITE_SUPABASE_ANON_KEY).</p></div>
  {:else if route.name === 'explore'}
    {#key route.tab}<Explore tab={route.tab} />{/key}
  {:else if route.name === 'post'}
    {#key route.id}<PostPage id={route.id} />{/key}
  {:else if route.name === 'profile'}
    {#key route.username}<Profile username={route.username} />{/key}
  {:else if route.name === 'login' || route.name === 'register'}
    {#key route.name}<Auth mode={route.name} />{/key}
  {:else if route.name === 'reset'}
    <Reset />
  {:else if route.name === 'settings'}
    <Settings />
  {:else if route.name === 'moderation'}
    <Moderation />
  {:else if route.name === 'terms' || route.name === 'privacy'}
    {#key route.name}<Legal page={route.name} />{/key}
  {:else if route.name === 'download'}
    <Download />
  {:else}
    <NotFound />
  {/if}
</main>

<footer class="container footer">
  <span>© 2026 Piqsel</span>
  <a href="/terms">Terms</a>
  <a href="/privacy">Privacy</a>
  <a href="https://github.com/paschtuta/piqsel" target="_blank" rel="noopener">GitHub</a>
</footer>

<div class="toasts" aria-live="polite">
  {#each ui.toasts as toast (toast.id)}
    <div class="toast card" class:error={toast.kind === 'error'}>{toast.text}</div>
  {/each}
</div>

<style>
  main { min-height: calc(100vh - 64px - 80px); padding: 28px 0 48px; }
  .setup { padding: 20px; }
  .footer { display: flex; gap: 18px; padding-top: 24px; padding-bottom: 32px; font-size: 13px; color: var(--text-3); }
  .footer a:hover { color: var(--text); }
  .toasts { position: fixed; bottom: 24px; left: 50%; transform: translateX(-50%); z-index: 60; display: grid; gap: 8px; }
  .toast {
    padding: 11px 16px; font-size: 14px; background: var(--popup); box-shadow: var(--shadow);
    animation: rise 0.35s cubic-bezier(0.2, 0.9, 0.3, 1.2);
  }
  .toast.error { color: var(--danger); }
</style>
