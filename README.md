<p align="center">
  <img src="docs/icon.png" width="112" alt="Piqsel icon">
</p>

<h1 align="center">Piqsel</h1>

<p align="center"><b>Every pixel, sharper.</b><br>
A free image upscaler for Windows and Mac. Turn any photo into 1080p, 2K, 4K, 8K or any custom size, with AI that runs entirely on your own computer.</p>

<p align="center">
  <a href="https://github.com/paschtuta/piqsel/releases/latest/download/Piqsel_Setup_x64.exe"><b>⬇ Download for Windows</b></a>
  &nbsp;·&nbsp;
  <a href="https://github.com/paschtuta/piqsel/releases/latest/download/Piqsel_mac_AppleSilicon.zip"><b>⬇ Mac (Apple Silicon)</b></a>
  &nbsp;·&nbsp;
  <a href="https://github.com/paschtuta/piqsel/releases/latest/download/Piqsel_mac_Intel.zip"><b>⬇ Mac (Intel)</b></a>
</p>

<p align="center">
  <img src="docs/render.png" width="760" alt="Piqsel rendering an image pass by pass">
</p>

## Features

- **AI Enhance:** Real-ESRGAN rebuilds real detail on your graphics card, with models tuned for photos or for art and anime.
- **Fast mode:** instant high-quality resampling that runs on any PC.
- **Presets:** 1080p, 2K, 4K, 8K, 2× and 4×, or any custom width and height with an aspect-ratio lock.
- **Live file-size estimate:** shown before you upscale, for PNG, JPG or WebP output.
- **Before/after slider:** compare at real 100% pixels, then drag to look around.
- **Light and dark mode**, drag and drop, paste from the clipboard, and an "Upscale with Piqsel" right-click option on Windows.
- **Updates itself:** Piqsel tells you when a new version is out and installs it in one click (downloads are checked against GitHub's SHA-256).
- **Private:** your images never leave your computer unless you choose to publish one.

### With a free account

- **Unique username**, Discord-style: first come, first served. 1–4 letter names are rare (Legendary, Epic, Rare, Uncommon).
- **Profile** with picture, display name and bio.
- **Gallery** of everything you upscale, plus **history** synced across your PCs.
- **Photo editor:** 10 filters, 13 adjustments (exposure, contrast, highlights, shadows, temperature, vignette, grain…), crop and rotate.
- **Publish** to the community at **[piqsel.pages.dev](https://piqsel.pages.dev)**, where people follow, like, comment and report. Every upload passes an on-device NSFW check first.

Prefer not to sign up? **Continue as guest** and upscale as much as you like.

<p align="center">
  <img src="docs/result.png" width="760" alt="Before and after comparison in Piqsel">
</p>

## Download

Get the latest version from the **[Releases page](https://github.com/paschtuta/piqsel/releases/latest)**.

| Your computer | Download |
|---|---|
| Windows 10 or 11 (64-bit) | `Piqsel_Setup_x64.exe` |
| Mac with an M1, M2, M3, M4 or newer chip | `Piqsel_mac_AppleSilicon.zip` |
| Older Mac with an Intel processor | `Piqsel_mac_Intel.zip` |

Not sure which Mac you have? Click the Apple menu → **About This Mac**. "Chip: Apple M…" means Apple Silicon, and "Processor: Intel…" means Intel.

## Installing

### Windows
Run `Piqsel_Setup_x64.exe` and follow the setup wizard. No admin rights needed.

Piqsel isn't code-signed yet, so Windows may show **"Windows protected your PC"**. Click **More info → Run anyway**.

### Mac
1. Unzip the download and drag **Piqsel.app** into your **Applications** folder.
2. The first time, approve it once, because Piqsel isn't from the App Store:
   - **macOS 15 and newer:** open Piqsel, click **Done**, then go to **System Settings → Privacy & Security** and click **Open Anyway**.
   - **macOS 12–14:** right-click Piqsel → **Open** → **Open**.

If macOS says the app "is damaged", run this in Terminal:
```
xattr -cr /Applications/Piqsel.app
```

## Requirements

- **Windows:** 10 (1809) or 11, 64-bit.
- **Mac:** macOS 12 Monterey or newer.
- **AI Enhance** needs a graphics card or chip with Vulkan (Windows) or Metal (Mac) support, which almost every computer from the last ten years has. If it can't start, Piqsel switches to Fast mode automatically.

## Building from source

The repo has two apps that share one image engine:

| Path | What |
|---|---|
| `src/Piqsel/Core` | The shared pipeline: decoding, resizing, Real-ESRGAN runner, presets/limits, file-size estimator, NSFW check, photo editor, update checker. |
| `src/Piqsel` | Windows app (WPF, .NET 8). `Themes/` holds the design system and the dark/light palettes. |
| `mac/Piqsel.Mac` | Mac app (Avalonia 12). Same design and features; it compiles `src/Piqsel/Core` and `src/Piqsel/Services` directly and also runs on Windows for testing. |
| `src/Piqsel/Core/Cloud` | Small Supabase client (auth, profiles, history, storage, posts) shared by both apps. |
| `web/` | The community website (Svelte + Vite), deployed to Cloudflare Pages at piqsel.pages.dev. |
| `supabase/migrations` | Database schema: profiles and usernames, posts, likes, comments, follows, reports, storage, with row level security on every table. |
| `tests/Piqsel.Check` | Headless checks: upscale pipeline in every format; `core` mode tests the NSFW model, photo editor and cloud client. |
| `installer/` | Inno Setup script, wizard art, macOS `Info.plist` and icon. |
| `tools/` | Build, packaging, art and release scripts. |

**You need:** Windows, the [.NET 10 SDK](https://dotnet.microsoft.com/download) (the Windows app targets .NET 8; `src/global.json` uses a .NET 8 SDK when one is installed), and a GPU with Vulkan for AI mode.

```powershell
# 1. Fetch the Real-ESRGAN engine and models (not stored in git; checksums are verified)
powershell -ExecutionPolicy Bypass -File tools\get-engine.ps1

# 2. Run the Windows app
dotnet run --project src\Piqsel

# 3. Or run the Mac app's UI on Windows
dotnet run --project mac\Piqsel.Mac
```

**Website and backend:** apply `supabase/migrations` to a Supabase project (`supabase db push`), copy `web/.env.example` with its URL and publishable key, then run `npm install` and `npm run dev` in `web/`. The apps read the same values from `src/Piqsel/Core/Cloud/CloudConfig.cs`.

**Packaging:**

| Command | Produces | Also needs |
|---|---|---|
| `tools\build.ps1` | `dist\Piqsel_Setup_x64.exe` | [Inno Setup 6.3+](https://jrsoftware.org/isinfo.php) (`ISCC.exe`) |
| `tools\build-mac.ps1` | `dist\Piqsel_mac_AppleSilicon.zip`, `dist\Piqsel_mac_Intel.zip` | [rcodesign](https://github.com/indygreg/apple-platform-rs/releases) for ad-hoc signing, Python 3 |
| `tools\make-art.ps1` | App icon, macOS `.icns`, installer artwork | — |

Mac builds are made on Windows: the app is published as a single file so only code sits in `Contents/MacOS` (models go in `Contents/Resources`), ad-hoc signed, and zipped with Unix permissions intact. They are not notarized.

**Limits worth knowing:** there is no fixed size cap. Outputs are limited only by Skia (32,767 px per side, ~536 MP per image), WebP (16,383 px per side), and on smaller machines a RAM budget of RAM ÷ 32 bytes.

## Credits

Piqsel uses [Real-ESRGAN](https://github.com/xinntao/Real-ESRGAN) by Xintao Wang et al. (via [ncnn](https://github.com/Tencent/ncnn)), [SkiaSharp](https://github.com/mono/SkiaSharp), [Marqo's NSFW detector](https://huggingface.co/Marqo/nsfw-image-detection-384) with [ONNX Runtime](https://github.com/microsoft/onnxruntime), [Avalonia](https://avaloniaui.net) on Mac, [Supabase](https://supabase.com), [Svelte](https://svelte.dev), and the [Outfit](https://github.com/Outfitio/Outfit-Fonts) typeface. See [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

Piqsel is released under the [MIT License](LICENSE).
