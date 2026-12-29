<div align="center">
  <img src="./docs/assets/flowencode-hammer.png" alt="FlowEncode" width="96" height="96">

  <h1>FlowEncode</h1>

  <p><strong>All-in-One Windows x64 Suite for Video Encoding, Target-Quality Av1an, Blu-ray/Audio &amp; VapourSynth HDR Preview</strong></p>
  <p>Native WinUI 3 · <code>x264</code> / <code>x265</code> / <code>SVT-AV1</code> / <code>Av1an</code> · <code>Dolby Atmos</code> / <code>FLAC</code> / <code>Opus</code> · Paired with <a href="https://github.com/frankie1024/VSScope"><strong>VSScope</strong></a> (Rust + Vulkan 1.3 HDR IDE &amp; A/B Workbench)</p>

  <p>
    <a href="./README.md"><strong>中文</strong></a> ·
    <a href="https://frankie1024.github.io/FlowEncode/en/">Website</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/releases/latest"><strong>Download Latest</strong></a> ·
    <a href="https://github.com/frankie1024/VSScope">VSScope Workbench</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/discussions">Discussions &amp; Profiles</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/issues">Issues</a>
  </p>

  <p>
    <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%20x64-0078d4">
    <a href="https://github.com/frankie1024/FlowEncode/releases/latest"><img alt="Version" src="https://img.shields.io/badge/version-3.9.1-167a7f"></a>
    <a href="https://github.com/frankie1024/FlowEncode/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/frankie1024/FlowEncode/total?color=2ea44f&label=downloads"></a>
    <a href="https://github.com/frankie1024/FlowEncode/stargazers"><img alt="Stars" src="https://img.shields.io/github/stars/frankie1024/FlowEncode?style=flat&color=eab308"></a>
    <a href="https://github.com/frankie1024/VSScope"><img alt="Companion VSScope" src="https://img.shields.io/badge/companion-VSScope%20(Vulkan%201.3%2B)-6366f1"></a>
    <a href="./LICENSE"><img alt="License" src="https://img.shields.io/badge/license-GPL--3.0--only-blue"></a>
  </p>
</div>

---

**FlowEncode** is a modern Windows x64 encoding suite built for **BDRip, anime mastering, personal media archiving, and video quality benchmarking**. It unites the native WinUI 3 encoding workbench **FlowEncode** with its dedicated Rust + Vulkan companion **[VSScope](https://github.com/frankie1024/VSScope)** (born out of FlowEncode and decoupled for crash isolation and zero WebView2 overhead)—covering the entire pipeline from Blu-ray/MKV demuxing, VapourSynth scripting, Vulkan HDR live preview, multi-mode A/B comparison & 36-frame auto-diagnosis, to `x264`/`x265`/`SVT-AV1`/`Av1an` target-quality encoding, Dolby/lossless audio transcoding, and `FFVship` GPU spot-checks.

<p align="center">
  <img src="./docs/assets/flowencode-dashboard-en.png" alt="FlowEncode dark-mode Dashboard" />
</p>

## Why FlowEncode?

- **One cohesive encoding + preview suite, zero WebView2 bloat**: FlowEncode and **[VSScope](https://github.com/frankie1024/VSScope)** were designed as one workflow and separated into two crash-isolated native processes. Install or update VSScope with **1 click inside FlowEncode**, press `F9` in VSScope to send scripts straight to encode, and inspect finished encodes in A/B compare with one click.
- **Rust + Vulkan 1.3+ VapourSynth IDE & HDR A/B Workbench (powered by VSScope)**: Cross-vendor zero-copy GPU preview, interactive HDR10 PQ/HLG tone mapping (`BT.2390`/`Mobius`/`Reinhard`/`Nit Map`) & Dolby Vision detection, GPU Wipe/Side-by-Side/Difference/Blink compare, spatiotemporal Auto-Align, PSNR/SSIM/CAMBI scanning, 36-frame border/dirty-edge/combing/aliasing auto-diagnosis, Scening (`qpfile`/Zones/`replace_ranges`), offline HTML / PNG / `slow.pics` export, and a `vsview`/`vspreview`-compatible multi-tab IDE.
- **One-click guided toolchain setup**: Install and update `Python 3.13+`, `VapourSynth ≥R82`, `vsjetpack[full]`, `awsmfunc`, `FFmpeg`, `Av1an`, `x264`, `x265`, `SVT-AV1`, and `VSScope` right inside the app with SHA256 verification—warning only when below minimum requirements, with opt-in update checks and one-click **Write System PATH**.
- **Target-quality Av1an + GPU spot-check loop**: Encode to `VMAF`, `SSIMULACRA2`, `XPSNR`, or `Butteraugli` targets with `P5 / P95` weak-frame probing and `--qp-range` bounds. Spot-check finished encodes with `Vship / FFVship` on GPU and **jump straight to the worst frame in VSScope**.
- **Hard-constraint guardrails & encode preflight**: Keep full custom CLI control while catching broken setups before launch—hard blocking on incompatible formats (RGB into Y4M, SVT-AV1 bit-depth/chroma mismatches, conflicting flags) and one-click fixes for HDR/SDR flag mismatches or leftover VapourSynth debug switches.
- **Blu-ray demuxing & pro audio in one app**: Extract tracks and chapters from Blu-ray BDMV or MKV folders via `DGDemux` / `eac3to`, and transcode to `FLAC`, `Opus`, `AC-3`, `DDP`, `AC-4`, `TrueHD`, or AAC. With `deew ≥5.10.0`, `harletty ≥0.10.0`, and licensed `DEE`, convert **DTS:X and Auro-3D to Dolby Atmos or AC-4 IMS**.

## Quick Start in 3 Steps

1. **Download**: Grab `FlowEncode_Setup_v*.exe` (or `FlowEncode_Portable_v*.zip`) from [GitHub Releases](https://github.com/frankie1024/FlowEncode/releases/latest).
2. **Guided Setup**: On first launch, install Python, VapourSynth, FFmpeg, video encoders, and **VSScope** in a few clicks (existing installs are auto-detected).
3. **Drop to Encode or Compare**: Drag a video, audio file, `.vpy` / `.avs` script, or Blu-ray folder onto FlowEncode to encode or queue—or drop **two videos/scripts** to open instant GPU A/B comparison in VSScope.

## Table of Contents

- [Flagship Companion: VapourSynth IDE, Vulkan HDR Preview & A/B Comparison (VSScope)](#flagship-companion-vapoursynth-ide-vulkan-hdr-preview--ab-comparison-vsscope)
- [Encoding Workbench Screenshots](#encoding-workbench-screenshots)
- [Feature Overview](#feature-overview)
- [Supported Toolchain](#supported-toolchain)
- [Installation and Runtime Requirements](#installation-and-runtime-requirements)
- [FAQ](#faq)
- [Local Data and Privacy](#local-data-and-privacy)
- [Development and Build](#development-and-build)
- [Feedback and License](#feedback-and-license)

## Flagship Companion: VapourSynth IDE, Vulkan HDR Preview & A/B Comparison (VSScope)

<p align="center">
  <a href="https://github.com/frankie1024/VSScope">
    <img src="./docs/assets/vsscope-social-preview.jpg" alt="VSScope — FlowEncode's companion VapourSynth IDE & Vulkan HDR Workbench" width="100%" />
  </a>
</p>

**[VSScope](https://github.com/frankie1024/VSScope)** originated as FlowEncode's built-in VapourSynth editor and evolved in `v3.8.0` into a dedicated **Rust `VSCore` + Vulkan 1.3+ GPU + native Avalonia** companion workbench. Separating it eliminates WebView2/Chromium memory overhead and isolates plugin crashes from your encoding queue while preserving seamless one-app ergonomics over a local named-pipe bridge (with one-click install and updates inside FlowEncode).

### Core Capabilities Brought by VSScope

- **Crash-Isolated Rust `VSCore` & Vulkan 1.3+ Zero-Copy HDR Preview**
  - Cross-vendor NVIDIA / AMD / Intel zero-copy GPU presentation (with automatic SHM fallback); plugin crashes never freeze the UI or lose unsaved scripts.
  - Per-frame H.273 / VSAPI 4 colorimetry across SD BT.601, 1080p SDR BT.709, and UHD 4K HDR10 PQ/HLG, with interactive **`BT.2390` / `Mobius` / `Reinhard` / `Clip` / `Nit Map`** tone mapping and **Dolby Vision RPU / Profile 5** detection.
  - Hold-`Z` **Pixel Loupe** (including Dual `A | B` split loupe), bit-exact pixel pipette, `8×8`–`64×64` macroblock/CTU grid, 2×2 GPU Split Planes, real-time Histogram HUD (Linear/Log + TV-range clipping), adjustable `ShadowBoost` / `EdgeHighlight` gain, and 4-mode GPU Alpha inspection.
- **Pro GPU A/B Comparison, Quality Metrics & 36-Frame Auto-Diagnosis**
  - Real-time GPU **Wipe**, **Side-by-Side**, **Difference** (`Absolute` / `Signed` / `Heatmap`), **Blink**, VRAM **Snapshot Pin**, instant hold-`Tab` A/B flip, and Frame / Time / Independent output sync modes.
  - **Spatiotemporal Auto-Align**: Automatically detects frame offset (`ΔB`) and subpixel spatial shift, applying directly to your script in one click.
  - **Worst-Frame & Banding Scanner**: Built-in **`PSNR` / `SSIM`** (A vs B or against external video files) and Netflix **`CAMBI`** banding scan to jump straight to problem frames.
  - **Interactive Crop & 36-Frame Auto-Diagnosis**: Draggable 4-edge crop (`std.Crop` / `std.CropAbs`) plus automatic detection of black bars, variable borders, Y/U/V dirty edge lines, interlacing/combing (`vivtc`/`bwdif` hints), and diagonal aliasing (AA hints) with one-click repair snippet generation.
- **Chapters, FrameProps, Scening & `slow.pics` Export**
  - Semantic H.273 / VSAPI 4 FrameProps inspector (highlighting combing and scene cuts); OGM chapter import/export, automatic MKV/MP4 embedded chapter extraction, and **Blu-ray `.mpls` PlayItem seam detection**.
  - Labeled **Scening** (`I` / `O`) with direct import/export for **`qpfile`, Aegisub keyframes, `replace_ranges`, x264/x265 Zones, and Av1an Zones**.
  - Persistent **Comparison Basket** across restarts, smart representative frame sampling, customizable naming templates, and direct export to **Offline HTML Comparator**, **PNG Pack**, or **`slow.pics`**.
- **Fast `vsview` / `vspreview`-Compatible Encoding IDE**
  - Drop-in `vsview` / `vspreview` shims (`0`–`9` instant output switching) plus a filter-chain node strip (`Shift+F5` sticky intermediate node preview and instant before/after A/B compare).
  - Multi-tab and side-by-side split editor; drag-and-drop video, raw streams, or Blu-ray playlists (`.mkv`, `.m2ts`, `.avc`, `.hevc`, `.dgi`, `.mpls`, images) to generate clean encode-ready `.vpy` drafts.
  - Live `VSAPI` + Python diagnostics, parameter signature help, third-party package completion / hover docs / `F12` Go to Definition, categorized JET 3.0 snippets, and automatic migration of legacy FlowEncode user libraries.

### Bidirectional FlowEncode ↔ VSScope Integration

| Flow | Trigger | Experience |
| --- | --- | --- |
| **One-click install / update** | First click on VSScope (**Install VSScope Now**) or **Settings → Environment & Dependencies** | Downloads `VSScope-*-win-x64.zip` from GitHub Releases, verifies SHA256, installs, and launches automatically |
| **FlowEncode → VSScope** | Sidebar, Dashboard, **Edit in VSScope**, Queue **Compare with Source**, or FFVship **Inspect Worst Frame** | Reuses running VSScope instance, syncs theme preference, and jumps directly to the target frame |
| **VSScope → FlowEncode** | Press `F9` in VSScope | Runs preflight and sends the script straight to FlowEncode's Video Encode page (auto-launching FlowEncode if closed, and preserving relative working directories for staged scripts) |
| **Drag-and-drop Quick Compare** | Drop two videos or scripts onto FlowEncode | Launches VSScope immediately in GPU Wipe A/B compare mode |

## Encoding Workbench Screenshots

<table>
  <tr>
    <td><img src="./docs/assets/flowencode-auto-encode-en.png" alt="FlowEncode Av1an Target-Quality Auto Encode" /></td>
    <td><img src="./docs/assets/flowencode-dashboard-en.png" alt="FlowEncode dark-mode Dashboard" /></td>
  </tr>
  <tr>
    <td align="center"><strong>Av1an Target-Quality Auto Encode</strong><br/>VMAF / SSIMULACRA2 / XPSNR / Butteraugli + P5/P95 weak-frame probing &amp; CRF bounds</td>
    <td align="center"><strong>Native WinUI 3 Unified Workbench</strong><br/>Adaptive dark/light theme, unified queue, reusable profiles &amp; guided dependency setup</td>
  </tr>
</table>

## Feature Overview

| Module | Capabilities |
| --- | --- |
| **Video Encode** | Encode with `x264`, `x265`, or `SVT-AV1`, import HDR10 metadata, use templated output naming (`{name}`, `{res}`, `{hdr}`, `{bitdepth}`, `{encoder}`, `{quality}`), run hard-constraint & advisory preflight checks, inspect live commands, and jump to VSScope. |
| **Auto Encode (Av1an)** | Automated target-quality search with `P5 / P95` weak-frame probing and `--qp-range` bounds; highlights shortfall chunks in logs and pairs with `FFVship` GPU spot-checks to inspect worst frames in VSScope. |
| **Scripting & Visual QC (VSScope)** | Dedicated Rust + Vulkan 1.3+ workbench featuring HDR10/DV preview, GPU A/B compare, Auto-Align, PSNR/SSIM/CAMBI, 36-frame auto-diagnosis, Scening, offline HTML/`slow.pics` export, and `F9` handoff to encode. |
| **Audio Transcode** | Transcode to `FLAC`, `AC-3`, `DDP`, `AC-4`, `AAC`, `TrueHD`, or `Opus`, or measure loudness; supports DTS:X & Auro-3D to Dolby Atmos / AC-4 IMS with `deew ≥5.10.0`, `harletty ≥0.10.0`, and licensed `DEE`. |
| **Blu-ray / MKV Demux** | Scan Blu-ray BDMV folders (`DGDemux` / `eac3to`) or MKV folders (`eac3to`) to visually select playlists, video, audio, subtitles, and chapters. |
| **Queue, Profiles & Setup** | Batch job queue with post-queue actions, separate audio/demux concurrency slots, reusable `.profile` templates, one-click SHA256-verified tool installs/updates, and system `PATH` registration. |

## Supported Toolchain

| Category | Components | Setup |
| --- | --- | --- |
| **Video encoders** | `x264`, `x265` (8+10-bit multilib), `SVT-AV1` | One-click install / update in app |
| **Auto encoding** | `Av1an`; default VMAF requires `FFmpeg (libvmaf)` | One-click install / update in app |
| **Script IDE & Vulkan Preview** | **[VSScope](https://github.com/frankie1024/VSScope)** (Rust `VSCore` + Vulkan 1.3+ pipeline) | One-click install / update in app |
| **Quality metrics & GPU QC** | `VMAF`, `SSIMULACRA2`, `XPSNR` / `XPSNR-Weighted`, `Butteraugli-INF` / `Butteraugli-3`, `Vship` / `FFVship` (`SSIMULACRA2` / `Butteraugli-INF` / `CVVDP`), `CAMBI` (built into VSScope) | Remote update checks in app; import `Vship` / `FFVship` by GPU backend |
| **Script runtime** | `Python 3.13+ x64`, `VapourSynth ≥R82` (with `numpy`), `vsjetpack[full]`, `awsmfunc` (with `vapoursynth-fillborders` & `vsfpng`) | One-click install / check updates in app |
| **Media pipelines & bridges** | `FFmpeg`, `FFprobe`, `VSPipe`, `Avs2PipeMod` | One-click install / update in app |
| **Blu-ray / MKV demuxing** | `DGDemux`, `eac3to` | Import separately in Settings |
| **Audio transcoding** | `FFmpeg`, `eac3to`, `deew` (`truehdd` / `harletty` / `dee_shim`), `opusenc`, user-supplied licensed `Dolby Encoding Engine (DEE)` | One-click install / update for `deew` (+ helpers) & `opusenc`; user-supplied `DEE` |

## Installation and Runtime Requirements

### Download

- **Installer (recommended)**: `FlowEncode_Setup_v<version>.exe` — checks prerequisites automatically and cleans legacy files when upgrading.
- **Portable ZIP**: `FlowEncode_Portable_v<version>.zip` — extract into a **new folder** and run `FlowEncode.exe` (avoid extracting over an older version).
- **Checksums**: `FlowEncode_Setup_v<version>.exe.sha256` and `SHA256SUMS.txt`.

### Runtime prerequisites

Requires **Windows 10 version 1809 or Windows 11 (x64)**. WebView2 Runtime is no longer required. The installer checks for these components and prompts if missing:

| Dependency | Purpose |
| --- | --- |
| Microsoft Visual C++ Redistributable x64 | Native C++ runtime libraries required by desktop components. |
| Windows App Runtime 2.7.2 x64 | WinUI 3 desktop application framework runtime. |

### deew / DEE notes

Transcoding with deew requires [deew ≥5.10.0](https://github.com/pcrlnd/deew/releases/latest) and a user-supplied licensed copy of `DEE ≥6.7.0`. Use **Download other components** under `deew` in Settings to install or update `truehdd` (`≥0.8.0`), `harletty` (`≥0.10.0` for DTS:X / Auro-3D), and `dee_shim` (`≥0.5.0`). Keep `config.toml` and your DEE folder alongside `deew.exe` when upgrading. For `deew 3.x` / `DEE 5.2.1`, use the [2.0.3 compatibility release](https://github.com/frankie1024/FlowEncode/releases/tag/v2.0.3).

## FAQ

<details>
<summary><strong>How does FlowEncode compare to HandBrake or StaxRip?</strong></summary>

- Compared to **HandBrake**: FlowEncode targets advanced encoding workflows with standalone `x264` / `x265` / `SVT-AV1` builds, `Av1an` target-quality encoding, `VapourSynth` scripts, Blu-ray demuxing, and pro Dolby/lossless audio pipelines while preserving full CLI control.
- Compared to **StaxRip**: FlowEncode offers a native WinUI 3 interface, one-click SHA256-verified dependency setup, GPU spot-checking (`FFVship`), pre-encode guardrail checks, and its dedicated Rust + Vulkan 1.3+ zero-copy HDR preview & comparison workbench (**VSScope**, with `slow.pics`, CAMBI banding scan, and 36-frame auto-diagnosis).

</details>

<details>
<summary><strong>What if I upgrade to v3.8.0 without installing VSScope first?</strong></summary>

Click **VSScope** from the sidebar or Dashboard and select **Install VSScope Now** in the prompt—FlowEncode downloads, verifies, installs, and launches it automatically. Existing VSScope installs are auto-detected. Custom VS script templates and snippets from earlier FlowEncode versions stay safe at `%LocalAppData%\FlowEncode\data\vapoursynth-user-library.json` and are migrated automatically by VSScope `v0.1.1+`.

</details>

<details>
<summary><strong>Can I use FlowEncode-installed CLI tools from my terminal?</strong></summary>

Yes. Choose a workspace folder in **Settings → General**, then click **Write System PATH** under **Settings → Environment & Dependencies** and reopen your terminal to call `ffmpeg`, `x264`, `x265`, `SvtAv1EncApp`, `av1an`, `vspipe`, and more directly.

</details>

## Local Data and Privacy

All media probing, demuxing, encoding, and transcoding runs locally—FlowEncode never uploads your media files or scripts (frames are uploaded to `slow.pics` only when you explicitly confirm inside VSScope's comparison basket). App state lives in `%LocalAppData%\FlowEncode\data`, while custom `.profile` templates and downloaded tools live in your chosen workspace directory.

## Development and Build

See [CONTRIBUTING.md](./CONTRIBUTING.md) for local build, test, and pull request guidelines, and [scripts/](./scripts/) for build, version sync, and packaging scripts.

## Feedback and License

- Discussions & Profiles: [GitHub Discussions](https://github.com/frankie1024/FlowEncode/discussions)
- Issues & Feature Requests: [GitHub Issues](https://github.com/frankie1024/FlowEncode/issues)
- All Releases: [GitHub Releases](https://github.com/frankie1024/FlowEncode/releases)
- Companion Workbench (VS IDE & Vulkan HDR Preview): [VSScope](https://github.com/frankie1024/VSScope)
- Website: [GitHub Pages](https://frankie1024.github.io/FlowEncode/en/)

This repository's source code is licensed under `GNU General Public License v3.0` (`GPL-3.0-only`). See [LICENSE](./LICENSE) for the full text.
External tools, runtimes, plugins, and packages invoked or used by FlowEncode remain under their own licenses. See [THIRD_PARTY_LICENSES.md](./docs/THIRD_PARTY_LICENSES.md).

---

<p align="center">If FlowEncode &amp; VSScope help your encoding or archiving workflow, consider giving the repo a ⭐ <strong>Star</strong>!</p>
