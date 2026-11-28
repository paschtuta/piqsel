<script lang="ts">
  import Icon from '../components/Icon.svelte';
  import Logo from '../components/Logo.svelte';

  const base = 'https://github.com/paschtuta/piqsel/releases/latest/download';
</script>

<div class="container">
  <section class="hero rise">
    <Logo size={56} />
    <h1>Get Piqsel</h1>
    <p class="muted">Free AI image upscaler for Windows and Mac. Upscale to 1080p, 4K, 8K or any size, edit in your gallery, and publish straight to Piqsel.</p>
  </section>

  <div class="grid">
    <a class="card option" href="{base}/Piqsel_Setup_x64.exe">
      <strong>Windows</strong>
      <span class="muted">Windows 10 or 11, 64-bit</span>
      <span class="btn primary"><Icon name="download" size={16} /> Download</span>
    </a>
    <a class="card option" href="{base}/Piqsel_mac_AppleSilicon.zip">
      <strong>Mac · Apple Silicon</strong>
      <span class="muted">M1, M2, M3, M4 and newer</span>
      <span class="btn primary"><Icon name="download" size={16} /> Download</span>
    </a>
    <a class="card option" href="{base}/Piqsel_mac_Intel.zip">
      <strong>Mac · Intel</strong>
      <span class="muted">Older Intel Macs</span>
      <span class="btn"><Icon name="download" size={16} /> Download</span>
    </a>
  </div>

  <p class="faint note">
    Windows may say "Windows protected your PC": choose More info → Run anyway. On a Mac, approve Piqsel once in
    System Settings → Privacy & Security. <a href="https://github.com/paschtuta/piqsel#installing" target="_blank" rel="noopener">Install help</a>
  </p>
</div>

<style>
  .hero { display: flex; flex-direction: column; align-items: center; text-align: center; gap: 12px; padding: 20px 0 32px; }
  h1 { font-size: 40px; }
  .hero p { max-width: 520px; margin: 0; line-height: 1.5; }
  .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(230px, 1fr)); gap: 16px; max-width: 900px; margin: 0 auto; }
  .option { padding: 24px; display: flex; flex-direction: column; gap: 6px; align-items: flex-start; transition: transform 0.2s, box-shadow 0.2s; }
  .option:hover { transform: translateY(-2px); box-shadow: var(--shadow); }
  .option strong { font-size: 18px; }
  .option .btn { margin-top: 12px; }
  .note { text-align: center; max-width: 620px; margin: 28px auto 0; font-size: 13px; line-height: 1.5; }
  .note a { text-decoration: underline; }
</style>
