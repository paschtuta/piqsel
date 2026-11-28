<script lang="ts">
  import { router } from '../lib/router.svelte';
  import { session } from '../lib/session.svelte';
  import { ui } from '../lib/ui.svelte';
  import Avatar from './Avatar.svelte';
  import Icon from './Icon.svelte';
  import Logo from './Logo.svelte';

  let menuOpen = $state(false);
  const route = $derived(router.route);

  async function signOut() {
    menuOpen = false;
    await session.signOut();
    ui.toast('Signed out.');
    router.go('/');
  }
</script>

<svelte:window onclick={() => (menuOpen = false)} />

<header class="nav">
  <div class="container inner">
    <a class="brand" href="/"><Logo size={20} /> piqsel</a>

    <nav class="tabs">
      <a href="/" class:active={route.name === 'explore' && route.tab === 'new'}>Explore</a>
      {#if session.userId}
        <a href="/following" class:active={route.name === 'explore' && route.tab === 'following'}>Following</a>
      {/if}
      <a href="/download" class:active={route.name === 'download'}>Get the app</a>
    </nav>

    <div class="right">
      <button class="btn ghost icon" aria-label="Toggle theme" onclick={() => ui.toggleTheme()}>
        <Icon name={ui.dark ? 'moon' : 'sun'} />
      </button>
      {#if session.profile}
        <div class="menu-wrap">
          <button class="me" aria-label="Account menu" onclick={(e) => { e.stopPropagation(); menuOpen = !menuOpen; }}>
            <Avatar user={session.profile} size={34} />
          </button>
          {#if menuOpen}
            <div class="menu card" role="menu">
              <div class="who">
                <strong>{session.profile.display_name || session.profile.username}</strong>
                <span class="faint">@{session.profile.username}</span>
              </div>
              <a role="menuitem" href="/@{session.profile.username}"><Icon name="user" size={16} /> Profile</a>
              <a role="menuitem" href="/settings"><Icon name="settings" size={16} /> Settings</a>
              {#if session.profile.is_admin}
                <a role="menuitem" href="/moderation"><Icon name="shield" size={16} /> Moderation</a>
              {/if}
              <button role="menuitem" onclick={signOut}><Icon name="logout" size={16} /> Sign out</button>
            </div>
          {/if}
        </div>
      {:else if session.ready}
        <a class="btn ghost" href="/login">Log in</a>
        <a class="btn primary" href="/register">Sign up</a>
      {/if}
    </div>
  </div>
</header>

<style>
  .nav {
    position: sticky; top: 0; z-index: 40;
    backdrop-filter: blur(16px) saturate(1.3);
    background: color-mix(in srgb, var(--base) 72%, transparent);
    border-bottom: 1px solid var(--line);
  }
  .inner { display: flex; align-items: center; gap: 24px; height: 64px; }
  .brand { display: flex; align-items: center; gap: 9px; font-weight: 600; font-size: 17px; }
  .tabs { display: flex; gap: 4px; }
  .tabs a {
    padding: 8px 14px; border-radius: 10px; font-size: 14px; font-weight: 500; color: var(--text-2);
    transition: background-color 0.15s, color 0.15s;
  }
  .tabs a:hover { color: var(--text); background: var(--surface-2); }
  .tabs a.active { color: var(--text); background: var(--surface-2); }
  .right { margin-left: auto; display: flex; align-items: center; gap: 8px; }
  .menu-wrap { position: relative; }
  .me { border: 0; padding: 0; background: none; cursor: pointer; border-radius: 50%; }
  .menu {
    position: absolute; right: 0; top: 46px; width: 220px; padding: 6px;
    background: var(--popup); box-shadow: var(--shadow);
    display: flex; flex-direction: column; animation: rise 0.2s;
  }
  .who { display: flex; flex-direction: column; padding: 8px 10px 10px; border-bottom: 1px solid var(--line); margin-bottom: 4px; font-size: 14px; }
  .menu a, .menu button {
    display: flex; align-items: center; gap: 10px; padding: 9px 10px; border-radius: 10px;
    font-size: 14px; background: none; border: 0; cursor: pointer; text-align: left;
  }
  .menu a:hover, .menu button:hover { background: var(--surface-2); }
  @media (max-width: 640px) {
    .tabs a:not(.active) { display: none; }
    .inner { gap: 12px; }
  }
</style>
