<script lang="ts">
  // The Piqsel mark: a lens (the "q") whose handle breaks into pixels. Same geometry as the apps.
  let { size = 22 }: { size?: number } = $props();
</script>

<svg width={size} height={size} viewBox="0 0 96 96" aria-hidden="true">
  <defs>
    <linearGradient id="iris" x1="0" y1="0" x2="1" y2="1">
      <stop offset="0" stop-color="#b8aeff" /><stop offset="0.55" stop-color="#ffc2b0" /><stop offset="1" stop-color="#a9e8d6" />
    </linearGradient>
  </defs>
  <path fill="currentColor" fill-rule="evenodd" d="M40 4a36 36 0 1 1 0 72 36 36 0 0 1 0-72zm0 20a16 16 0 1 0 0 32 16 16 0 0 0 0-32z" />
  <rect x="62" y="62" width="18" height="18" rx="4.5" fill="currentColor" />
  <rect x="84" y="84" width="12" height="12" rx="3" fill="url(#iris)" />
</svg>
