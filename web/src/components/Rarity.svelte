<script lang="ts">
  import { rarity } from '../lib/util';
  let { username }: { username: string } = $props();
  const r = $derived(rarity(username));
</script>

{#if r}
  <span class="rarity tier-{r.tier}" title="{username.length}-character username">{r.label}</span>
{/if}

<style>
  .rarity {
    display: inline-flex;
    align-items: center;
    height: 20px;
    padding: 0 8px;
    border-radius: 6px;
    font-size: 11px;
    font-weight: 600;
    letter-spacing: 0.02em;
    vertical-align: middle;
  }
  .tier-1 { background: var(--surface-3); color: var(--text-2); }
  .tier-2 { background: rgba(120, 170, 255, 0.16); color: #8fb6ff; }
  .tier-3 { background: rgba(184, 174, 255, 0.18); color: #c6bdff; }
  .tier-4 { background: var(--iris); color: #16171c; box-shadow: 0 0 14px rgba(255, 194, 176, 0.45); }
  :global([data-theme='light']) .tier-2 { color: #2f62c8; }
  :global([data-theme='light']) .tier-3 { color: #5a47d6; }
</style>
