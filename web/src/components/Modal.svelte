<script lang="ts">
  import type { Snippet } from 'svelte';
  import Icon from './Icon.svelte';

  let { title, onclose, children }: { title: string; onclose: () => void; children: Snippet } = $props();

  function onkey(e: KeyboardEvent) {
    if (e.key === 'Escape') onclose();
  }
</script>

<svelte:window onkeydown={onkey} />

<div class="backdrop" role="presentation" onclick={(e) => e.target === e.currentTarget && onclose()}>
  <div class="dialog card" role="dialog" aria-modal="true" aria-label={title}>
    <header>
      <h3>{title}</h3>
      <button class="btn ghost small icon" aria-label="Close" onclick={onclose}><Icon name="close" size={16} /></button>
    </header>
    {@render children()}
  </div>
</div>

<style>
  .backdrop {
    position: fixed; inset: 0; z-index: 50;
    display: grid; place-items: center; padding: 16px;
    background: rgba(0, 0, 0, 0.5);
    backdrop-filter: blur(6px);
    animation: fade 0.2s;
  }
  .dialog {
    width: min(440px, 100%); max-height: 90vh; overflow: auto;
    padding: 20px; background: var(--popup); box-shadow: var(--shadow);
    animation: pop 0.3s cubic-bezier(0.2, 0.9, 0.3, 1.2);
  }
  header { display: flex; align-items: center; justify-content: space-between; margin-bottom: 14px; }
  h3 { font-size: 17px; }
  @keyframes fade { from { opacity: 0; } }
  @keyframes pop { from { opacity: 0; transform: scale(0.94) translateY(10px); } }
</style>
