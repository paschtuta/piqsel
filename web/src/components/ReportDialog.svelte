<script lang="ts">
  import { friendlyError, supabase } from '../lib/supabase';
  import { ui } from '../lib/ui.svelte';
  import Modal from './Modal.svelte';

  let { postId, onclose }: { postId: string; onclose: () => void } = $props();

  const reasons = [
    ['nsfw', 'Nudity or sexual content'],
    ['violence', 'Violence or gore'],
    ['harassment', 'Harassment or hate'],
    ['spam', 'Spam or scam'],
    ['copyright', "Someone else's work"],
    ['other', 'Something else'],
  ] as const;

  let reason = $state<(typeof reasons)[number][0]>('nsfw');
  let details = $state('');
  let busy = $state(false);

  async function submit() {
    busy = true;
    const { error } = await supabase.from('reports').insert({ post_id: postId, reason, details: details.trim() || null });
    busy = false;
    if (error && !error.message.includes('duplicate key')) return ui.toast(friendlyError(error), 'error');
    ui.toast(error ? "You've already reported this post." : 'Thanks. Our moderators will take a look.');
    onclose();
  }
</script>

<Modal title="Report post" {onclose}>
  <div class="reasons">
    {#each reasons as [value, label] (value)}
      <label class="reason" class:active={reason === value}>
        <input type="radio" name="reason" {value} bind:group={reason} />
        {label}
      </label>
    {/each}
  </div>
  <label class="field">
    <span>Details (optional)</span>
    <textarea class="input" maxlength="500" bind:value={details} placeholder="Anything that helps us understand"></textarea>
  </label>
  <p class="hint">Posts with several reports are hidden until a moderator reviews them.</p>
  <div class="actions">
    <button class="btn" onclick={onclose}>Cancel</button>
    <button class="btn primary" disabled={busy} onclick={submit}>Send report</button>
  </div>
</Modal>

<style>
  .reasons { display: grid; gap: 6px; margin-bottom: 14px; }
  .reason {
    display: flex; align-items: center; gap: 10px;
    padding: 10px 12px; border-radius: 12px; cursor: pointer;
    background: var(--surface-2); border: 1px solid var(--line);
    font-size: 14px;
  }
  .reason.active { border-color: var(--text); background: var(--surface-3); }
  .reason input { accent-color: var(--text); }
  .actions { display: flex; justify-content: flex-end; gap: 8px; margin-top: 14px; }
</style>
