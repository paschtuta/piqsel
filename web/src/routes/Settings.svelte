<script lang="ts">
  import Avatar from '../components/Avatar.svelte';
  import Rarity from '../components/Rarity.svelte';
  import { NSFW_THRESHOLD, nsfwScore } from '../lib/nsfw';
  import { router } from '../lib/router.svelte';
  import { session } from '../lib/session.svelte';
  import { friendlyError, supabase } from '../lib/supabase';
  import { ui } from '../lib/ui.svelte';
  import { debounce, squareWebp, usernameProblem } from '../lib/util';

  let displayName = $state('');
  let bio = $state('');
  let newUsername = $state('');
  let availability = $state<'idle' | 'checking' | 'free' | 'taken'>('idle');
  let newPassword = $state('');
  let confirmDelete = $state('');
  let busy = $state('');
  let fileInput = $state<HTMLInputElement>();

  $effect(() => {
    if (session.ready && !session.userId) router.go('/login', true);
  });

  // Fill the form once the profile has loaded.
  let filled = false;
  $effect(() => {
    if (session.profile && !filled) {
      filled = true;
      displayName = session.profile.display_name ?? '';
      bio = session.profile.bio ?? '';
      newUsername = session.profile.username;
    }
  });

  const cooldownUntil = $derived(
    session.profile ? new Date(new Date(session.profile.username_changed_at).getTime() + 7 * 86400000) : null,
  );
  const onCooldown = $derived(cooldownUntil ? cooldownUntil > new Date() : false);
  const nameProblem = $derived(newUsername && newUsername !== session.profile?.username ? usernameProblem(newUsername) : null);

  const check = debounce(async (name: string) => {
    const { data } = await supabase.rpc('username_available', { name });
    if (name === newUsername) availability = data ? 'free' : 'taken';
  }, 350);

  function onUsername(e: Event) {
    newUsername = (e.target as HTMLInputElement).value.toLowerCase().replace(/\s/g, '');
    availability = 'idle';
    if (newUsername !== session.profile?.username && !usernameProblem(newUsername)) {
      availability = 'checking';
      check(newUsername);
    }
  }

  async function saveProfile() {
    busy = 'profile';
    const { error } = await supabase.from('profiles')
      .update({ display_name: displayName.trim() || null, bio: bio.trim() || null }).eq('id', session.userId!);
    busy = '';
    if (error) return ui.toast(friendlyError(error), 'error');
    await session.loadProfile();
    ui.toast('Profile saved.');
  }

  async function onAvatar(e: Event) {
    const file = (e.target as HTMLInputElement).files?.[0];
    (e.target as HTMLInputElement).value = '';
    if (!file || !session.userId) return;
    busy = 'avatar';
    try {
      const blob = await squareWebp(file, 256);
      if ((await nsfwScore(blob)) >= NSFW_THRESHOLD) {
        ui.toast("That picture looks NSFW, so it can't be used as a profile picture.", 'error');
        return;
      }
      const path = `${session.userId}/avatar-${Date.now()}.webp`;
      const { error: upErr } = await supabase.storage.from('avatars').upload(path, blob, { contentType: 'image/webp', upsert: true });
      if (upErr) throw upErr;
      const old = session.profile?.avatar_path;
      const { error } = await supabase.from('profiles').update({ avatar_path: path }).eq('id', session.userId);
      if (error) throw error;
      if (old) await supabase.storage.from('avatars').remove([old]);
      await session.loadProfile();
      ui.toast('Profile picture updated.');
    } catch (err) {
      ui.toast(friendlyError(err), 'error');
    } finally {
      busy = '';
    }
  }

  async function removeAvatar() {
    const old = session.profile?.avatar_path;
    if (!old) return;
    await supabase.from('profiles').update({ avatar_path: null }).eq('id', session.userId!);
    await supabase.storage.from('avatars').remove([old]);
    await session.loadProfile();
  }

  async function changeUsername() {
    busy = 'username';
    const { error } = await supabase.rpc('change_username', { new_name: newUsername });
    busy = '';
    if (error) return ui.toast(friendlyError(error), 'error');
    await session.loadProfile();
    availability = 'idle';
    ui.toast(`You're now @${newUsername}.`);
  }

  async function changePassword() {
    busy = 'password';
    const { error } = await supabase.auth.updateUser({ password: newPassword });
    busy = '';
    if (error) return ui.toast(friendlyError(error), 'error');
    newPassword = '';
    ui.toast('Password changed.');
  }

  async function deleteAccount() {
    if (!session.userId) return;
    busy = 'delete';
    try {
      // Remove the user's files first; the database rows are removed by delete_my_account().
      for (const bucket of ['avatars', 'posts', 'history'] as const) {
        const { data } = await supabase.storage.from(bucket).list(session.userId, { limit: 1000 });
        if (data?.length) await supabase.storage.from(bucket).remove(data.map((f) => `${session.userId}/${f.name}`));
      }
      const { error } = await supabase.rpc('delete_my_account');
      if (error) throw error;
      await session.signOut();
      ui.toast('Your account has been deleted.');
      router.go('/');
    } catch (err) {
      ui.toast(friendlyError(err), 'error');
    } finally {
      busy = '';
    }
  }
</script>

{#if session.profile}
  <div class="container narrow">
    <h1>Settings</h1>

    <section class="card block">
      <h2>Profile</h2>
      <div class="avatar-row">
        <Avatar user={session.profile} size={80} />
        <div class="avatar-actions">
          <input type="file" accept="image/*" hidden bind:this={fileInput} onchange={onAvatar} />
          <button class="btn" disabled={busy === 'avatar'} onclick={() => fileInput?.click()}>
            {busy === 'avatar' ? 'Checking…' : 'Upload picture'}
          </button>
          {#if session.profile.avatar_path}<button class="btn ghost" onclick={removeAvatar}>Remove</button>{/if}
        </div>
      </div>
      <label class="field">
        <span>Display name</span>
        <input class="input" maxlength="40" bind:value={displayName} />
      </label>
      <label class="field">
        <span>Bio <span class="faint">{bio.length}/160</span></span>
        <textarea class="input" maxlength="160" bind:value={bio} placeholder="A few words about you"></textarea>
      </label>
      <div class="actions"><button class="btn primary" disabled={busy === 'profile'} onclick={saveProfile}>Save profile</button></div>
    </section>

    <section class="card block">
      <h2>Username</h2>
      <label class="field">
        <span>Current: @{session.profile.username} <Rarity username={session.profile.username} /></span>
        <input class="input" value={newUsername} oninput={onUsername} maxlength="20" disabled={onCooldown} autocapitalize="off" spellcheck="false" />
      </label>
      <div class="status">
        {#if onCooldown}
          <span class="hint">You can change it again on {cooldownUntil?.toLocaleDateString()}.</span>
        {:else if nameProblem}
          <span class="error">{nameProblem}</span>
        {:else if availability === 'checking'}
          <span class="hint">Checking…</span>
        {:else if availability === 'free'}
          <span class="ok">@{newUsername} is available</span> <Rarity username={newUsername} />
        {:else if availability === 'taken'}
          <span class="error">@{newUsername} is taken</span>
        {:else}
          <span class="hint">You can change your username once every 7 days.</span>
        {/if}
      </div>
      <div class="actions">
        <button class="btn primary" disabled={onCooldown || availability !== 'free' || busy === 'username'} onclick={changeUsername}>Change username</button>
      </div>
    </section>

    <section class="card block">
      <h2>Account</h2>
      <label class="field">
        <span>New password</span>
        <input class="input" type="password" minlength="8" bind:value={newPassword} autocomplete="new-password" />
      </label>
      <div class="actions"><button class="btn" disabled={newPassword.length < 8 || busy === 'password'} onclick={changePassword}>Change password</button></div>
      <div class="row">
        <span>Theme</span>
        <button class="btn small" onclick={() => ui.toggleTheme()}>{ui.dark ? 'Dark' : 'Light'}</button>
      </div>
    </section>

    <section class="card block danger-zone">
      <h2>Delete account</h2>
      <p class="muted">This permanently deletes your profile, posts, likes, comments and history. Your username becomes free for others.</p>
      <label class="field">
        <span>Type <strong>{session.profile.username}</strong> to confirm</span>
        <input class="input" bind:value={confirmDelete} autocapitalize="off" />
      </label>
      <div class="actions">
        <button class="btn danger" disabled={confirmDelete !== session.profile.username || busy === 'delete'} onclick={deleteAccount}>Delete my account</button>
      </div>
    </section>
  </div>
{/if}

<style>
  .narrow { max-width: 640px; display: grid; gap: 16px; }
  h1 { font-size: 28px; margin-bottom: 4px; }
  .block { padding: 22px; display: grid; gap: 14px; }
  h2 { font-size: 17px; }
  .avatar-row { display: flex; align-items: center; gap: 16px; }
  .avatar-actions { display: flex; gap: 8px; }
  .actions { display: flex; justify-content: flex-end; }
  .status { min-height: 20px; display: flex; align-items: center; gap: 8px; font-size: 13px; margin-top: -6px; }
  .ok { color: #5fd3a8; }
  .row { display: flex; align-items: center; justify-content: space-between; font-size: 14px; border-top: 1px solid var(--line); padding-top: 14px; }
  .danger-zone p { margin: 0; font-size: 14px; }
</style>
