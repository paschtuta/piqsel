import { svelte } from '@sveltejs/vite-plugin-svelte'
import { defineConfig } from 'vite'

export default defineConfig({
  plugins: [svelte()],
  build: {
    // The NSFW model (~3.5 MB) is one large chunk by nature; it is only loaded on avatar upload.
    chunkSizeWarningLimit: 4000,
  },
})
