<script lang="ts">
  // Plain-language drafts. They are a starting point, not legal advice: review them for your country.
  let { page }: { page: 'terms' | 'privacy' } = $props();
</script>

<div class="container">
  <article class="card doc">
    {#if page === 'terms'}
      <h1>Terms of Use</h1>
      <p class="faint">Last updated: November 28, 2026</p>
      <h2>Who can use Piqsel</h2>
      <p>You must be at least 13 years old to create an account. You're responsible for what happens on your account, so keep your password safe.</p>
      <h2>What you can post</h2>
      <p>Only post images you made or have the right to share. You keep ownership of your posts; by publishing one you allow Piqsel to store and show it on this site and in the apps.</p>
      <p>Not allowed: nudity or sexual content, violence or gore, harassment or hate, spam or scams, other people's work posted as your own, and anything illegal. Usernames follow the same rules and can't impersonate others.</p>
      <h2>Moderation</h2>
      <p>Anyone can report a post. Posts with several reports are hidden until a moderator reviews them. We may remove content or accounts that break these rules, at our discretion.</p>
      <h2>Usernames</h2>
      <p>Usernames are first come, first served and can be changed once every 7 days. Inactive or rule-breaking accounts may lose their username.</p>
      <h2>No warranty</h2>
      <p>Piqsel is provided free and as is, without guarantees of availability. We may change or end the service, and we'll update these terms when things change.</p>
      <h2>Contact</h2>
      <p>Questions or copyright complaints: open an issue at <a href="https://github.com/paschtuta/piqsel/issues" target="_blank" rel="noopener">github.com/paschtuta/piqsel</a>.</p>
    {:else}
      <h1>Privacy Policy</h1>
      <p class="faint">Last updated: November 28, 2026</p>
      <h2>What we store</h2>
      <ul>
        <li><strong>Account:</strong> your email address and password (stored hashed by our database provider), username, display name, bio and profile picture.</li>
        <li><strong>Activity:</strong> posts you publish, likes, comments, follows and reports you send.</li>
        <li><strong>Upscale history</strong> (app users who are signed in): file name, sizes, settings and a small thumbnail. Your full-size images stay on your computer unless you publish them.</li>
      </ul>
      <h2>What's public</h2>
      <p>Your username, display name, bio, profile picture, posts, comments, likes counts and follower lists are visible to everyone. Your email, history and reports are private.</p>
      <h2>Where it's stored</h2>
      <p>Data is stored with Supabase (database, sign-in and files) and the website is served by Cloudflare. We don't sell your data or show ads, and we use no tracking cookies. The site stores your sign-in session and theme choice in your browser.</p>
      <h2>Your choices</h2>
      <p>You can edit your profile, delete posts and comments, and permanently delete your account and everything in it from Settings at any time.</p>
      <h2>Contact</h2>
      <p>Privacy questions: open an issue at <a href="https://github.com/paschtuta/piqsel/issues" target="_blank" rel="noopener">github.com/paschtuta/piqsel</a>.</p>
    {/if}
  </article>
</div>

<style>
  .doc { max-width: 720px; margin: 0 auto; padding: 32px; line-height: 1.6; }
  h1 { font-size: 30px; }
  h2 { font-size: 17px; margin-top: 24px; }
  p, ul { margin: 8px 0; color: var(--text-2); }
  a { text-decoration: underline; color: var(--text); }
</style>
