<script lang="ts">
  import Avatar from '../components/Avatar.svelte';
  import FollowButton from '../components/FollowButton.svelte';
  import Masonry from '../components/Masonry.svelte';
  import Modal from '../components/Modal.svelte';
  import Rarity from '../components/Rarity.svelte';
  import { session } from '../lib/session.svelte';
  import { POST_FIELDS, supabase, type Author, type Post, type Profile } from '../lib/supabase';
  import { compact } from '../lib/util';

  let { username }: { username: string } = $props();

  let profile = $state<Profile | null>(null);
  let missing = $state(false);
  let posts = $state<Post[]>([]);
  let list = $state<{ title: string; people: Author[] } | null>(null);

  $effect(() => {
    void load();
  });

  async function load() {
    const { data } = await supabase.from('profiles').select('*').eq('username', username).maybeSingle();
    if (!data) {
      missing = true;
      return;
    }
    profile = data as Profile;
    document.title = `${profile.display_name || profile.username} (@${profile.username}) · Piqsel`;
    const { data: p } = await supabase.from('posts').select(POST_FIELDS).eq('user_id', profile.id)
      .order('created_at', { ascending: false }).limit(200);
    // Owners also see their hidden posts; everyone else only gets public ones from the database.
    posts = (p ?? []) as unknown as Post[];
  }

  async function showList(kind: 'followers' | 'following') {
    if (!profile) return;
    const { data } = kind === 'followers'
      ? await supabase.from('follows').select('who:profiles!follows_follower_id_fkey(username,display_name,avatar_path)').eq('followee_id', profile.id).limit(500)
      : await supabase.from('follows').select('who:profiles!follows_followee_id_fkey(username,display_name,avatar_path)').eq('follower_id', profile.id).limit(500);
    list = { title: kind === 'followers' ? 'Followers' : 'Following', people: (data ?? []).map((r) => (r as unknown as { who: Author }).who) };
  }

  const isMe = $derived(profile && session.userId === profile.id);
</script>

<div class="container">
  {#if missing}
    <div class="card gone">
      <h2>@{username} doesn't exist</h2>
      <p class="muted">Maybe it's still free? Short usernames are rare.</p>
      <a class="btn primary" href="/register">Claim it</a>
    </div>
  {:else if profile}
    <section class="header rise">
      <Avatar user={profile} size={112} />
      <h1>{profile.display_name || profile.username}</h1>
      <div class="handle">@{profile.username} <Rarity username={profile.username} /></div>
      {#if profile.bio}<p class="bio">{profile.bio}</p>{/if}
      <div class="counts">
        <span><strong>{compact(profile.post_count)}</strong> posts</span>
        <button onclick={() => showList('followers')}><strong>{compact(profile.follower_count)}</strong> followers</button>
        <button onclick={() => showList('following')}><strong>{compact(profile.following_count)}</strong> following</button>
      </div>
      {#if isMe}
        <a class="btn" href="/settings">Edit profile</a>
      {:else}
        <FollowButton userId={profile.id} onchange={(f) => profile && (profile.follower_count += f ? 1 : -1)} />
      {/if}
    </section>

    {#if posts.length}
      <Masonry {posts} />
    {:else}
      <p class="muted none">{isMe ? 'Publish your first upscale from the Piqsel app.' : 'No posts yet.'}</p>
    {/if}
  {/if}
</div>

{#if list}
  <Modal title={list.title} onclose={() => (list = null)}>
    {#if list.people.length === 0}
      <p class="muted">Nobody yet.</p>
    {/if}
    <div class="people">
      {#each list.people as person (person.username)}
        <a class="person" href="/@{person.username}" onclick={() => (list = null)}>
          <Avatar user={person} size={36} />
          <span><strong>{person.display_name || person.username}</strong><span class="faint">@{person.username}</span></span>
        </a>
      {/each}
    </div>
  </Modal>
{/if}

<style>
  .header { display: flex; flex-direction: column; align-items: center; text-align: center; gap: 8px; padding: 12px 0 36px; }
  h1 { font-size: 28px; margin-top: 8px; }
  .handle { color: var(--text-2); display: flex; align-items: center; gap: 8px; }
  .bio { max-width: 460px; margin: 4px 0 0; line-height: 1.5; white-space: pre-wrap; }
  .counts { display: flex; gap: 18px; margin: 6px 0 10px; font-size: 14px; color: var(--text-2); }
  .counts strong { color: var(--text); }
  .counts button { background: none; border: 0; padding: 0; cursor: pointer; color: inherit; }
  .counts button:hover { color: var(--text); }
  .none { text-align: center; }
  .gone { padding: 40px; text-align: center; display: grid; gap: 10px; justify-items: center; max-width: 460px; margin: 40px auto; }
  .gone p { margin: 0; }
  .people { display: grid; gap: 4px; }
  .person { display: flex; align-items: center; gap: 10px; padding: 8px; border-radius: 12px; }
  .person:hover { background: var(--surface-2); }
  .person > span { display: flex; flex-direction: column; font-size: 14px; }
</style>
