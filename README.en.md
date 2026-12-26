<div align="center">
  <img src="./docs/assets/flowencode-hammer.png" alt="FlowEncode" width="96" height="96">

  <h1>FlowEncode</h1>

  <p><strong>All-in-One Windows x64 Frontend for Video Encoding, Target-Quality Av1an, Audio Transcoding &amp; Blu-ray Demuxing</strong></p>
  <p>Native WinUI 3 · <code>x264</code> / <code>x265</code> / <code>SVT-AV1</code> / <code>Av1an</code> · <code>Dolby Atmos</code> / <code>FLAC</code> / <code>Opus</code> · Paired with <a href="https://github.com/frankie1024/VSScope"><strong>VSScope</strong></a></p>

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
    <a href="https://github.com/frankie1024/FlowEncode/releases/latest"><img alt="Version" src="https://img.shields.io/badge/version-3.8.0-167a7f"></a>
    <a href="https://github.com/frankie1024/FlowEncode/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/frankie1024/FlowEncode/total?color=2ea44f&label=downloads"></a>
    <a href="https://github.com/frankie1024/FlowEncode/stargazers"><img alt="Stars" src="https://img.shields.io/github/stars/frankie1024/FlowEncode?style=flat&color=eab308"></a>
    <a href="https://github.com/frankie1024/VSScope"><img alt="Companion VSScope" src="https://img.shields.io/badge/companion-VSScope-6366f1"></a>
    <a href="./LICENSE"><img alt="License" src="https://img.shields.io/badge/license-GPL--3.0--only-blue"></a>
  </p>
</div>

---

**FlowEncode** is a modern Windows x64 desktop encoding workbench built for **BDRip, anime mastering, personal media archiving, and video quality benchmarking**. Built with native WinUI 3, it unifies standalone CLI encoders, Av1an target-quality encoding, Blu-ray/MKV track extraction, lossless & Dolby audio transcoding, and VapourSynth pipelines—giving you full CLI-level control with guided one-click setup and pre-encode safety checks.

<p align="center">
  <img src="./docs/assets/flowencode-dashboard-en.png" alt="FlowEncode dark-mode Dashboard" />
</p>

## Why FlowEncode?

- **One-click guided toolchain setup**: Install and update `Python 3.14`, `VapourSynth R82`, `vsjetpack[full]`, `awsmfunc`, `FFmpeg`, `Av1an`, `x264`, `x265`, `SVT-AV1`, and standalone `VSScope` directly inside the app with SHA256 integrity checks—plus one-click **Write System PATH** for terminal use.
- **Target-quality Av1an + GPU spot-check loop**: Encode to `VMAF`, `SSIMULACRA2`, `XPSNR`, or `Butteraugli` targets with `P5 / P95` weak-frame probing and `--qp-range` bounds. Spot-check finished encodes with `Vship / FFVship` on GPU and **jump straight to the worst frame in VSScope** for pixel-accurate A/B inspection.
- **Hard-constraint guardrails & encode preflight**: Keep full custom CLI arguments while catching broken setups before launch—hard blocking on incompatible formats (RGB into Y4M, SVT-AV1 bit-depth/chroma mismatches, conflicting switches) and one-click fixes for HDR/SDR flag mismatches or leftover VapourSynth debug switches.
- **Blu-ray demuxing & pro audio in one app**: Extract video, audio, subtitles, and chapters from Blu-ray BDMV folders or MKV directories via `DGDemux` / `eac3to`, and transcode to `FLAC`, `Opus`, `AC-3`, `DDP`, `AC-4`, `TrueHD`, or AAC. With `deew ≥5.7.3`, `harletty ≥0.9.0`, and a user-supplied licensed `DEE`, convert **DTS:X and Auro-3D to Dolby Atmos or AC-4 IMS**.
- **Lightweight native shell paired with VSScope**: Zero WebView2 / Chromium overhead. FlowEncode stays focused on encoding and job queues, while standalone **[VSScope](https://github.com/frankie1024/VSScope)** handles VapourSynth editing, Vulkan zero-copy preview, and A/B comparison—press `F9` to hand scripts straight back to encoding.

## Quick Start in 3 Steps

1. **Download**: Grab `FlowEncode_Setup_v*.exe` (or `FlowEncode_Portable_v*.zip`) from [GitHub Releases](https://github.com/frankie1024/FlowEncode/releases/latest).
2. **Guided Setup**: On first launch, install Python, VapourSynth, FFmpeg, video encoders, and **VSScope** in a few clicks (or let FlowEncode auto-detect existing tools).
3. **Drop & Encode**: Drag a video, audio file, `.vpy` / `.avs` script, or Blu-ray folder onto the main window, pick a `.profile` template, and queue it—or drop **two videos/scripts** to open instant A/B comparison in VSScope.

## Table of Contents

- [Screenshots & Highlights](#screenshots--highlights)
- [FlowEncode × VSScope Bidirectional Workflow](#flowencode--vsscope-bidirectional-workflow)
- [Feature Overview](#feature-overview)
- [Supported Toolchain](#supported-toolchain)
- [Installation and Runtime Requirements](#installation-and-runtime-requirements)
- [FAQ](#faq)
- [Local Data and Privacy](#local-data-and-privacy)
- [Development and Build](#development-and-build)
- [Feedback and License](#feedback-and-license)

## Screenshots & Highlights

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

## FlowEncode × VSScope Bidirectional Workflow

Starting in `v3.8.0`, VapourSynth script editing, Vulkan live preview, multi-mode A/B comparison, and comparison basket export live in standalone **[VSScope](https://github.com/frankie1024/VSScope)**, connected to FlowEncode via a local named-pipe bridge:

| Flow | Trigger | Experience |
| --- | --- | --- |
| **One-click install / update** | First click on VSScope or **Settings → Environment & Dependencies** | Downloads `VSScope-*-win-x64.zip` from GitHub Releases, verifies SHA256, installs, and launches automatically |
| **FlowEncode → VSScope** | Sidebar, Dashboard, **Edit in VSScope** on Video Encode, **Compare with Source** in Queue, or **Inspect Worst Frame** in FFVship | Reuses running VSScope instance, syncs theme preference, and jumps directly to the target frame |
| **VSScope → FlowEncode** | Press `F9` in VSScope | Runs preflight and sends the script straight to FlowEncode's Video Encode page while preserving relative working directory |
| **Drag-and-drop Quick Compare** | Drop two videos or scripts onto FlowEncode | Launches VSScope immediately in Wipe / Side-by-Side / Difference A/B compare mode |

## Feature Overview

| Module | Capabilities |
| --- | --- |
| **Video Encode** | Encode with `x264`, `x265`, or `SVT-AV1`, import HDR10 metadata, use templated output naming (`{name}`, `{res}`, `{hdr}`, `{bitdepth}`, `{encoder}`, `{quality}`), run preflight checks, inspect live commands, and jump to VSScope. |
| **Auto Encode (Av1an)** | Automated target-quality search with `P5 / P95` weak-frame probing and `--qp-range` bounds; highlights shortfall chunks in logs and pairs with `FFVship` GPU spot-checks for worst-frame inspection. |
| **Audio Transcode** | Transcode to `FLAC`, `AC-3`, `DDP`, `AC-4`, `AAC`, `TrueHD`, or `Opus`, or measure loudness; supports DTS:X & Auro-3D to Dolby Atmos / AC-4 IMS with `deew ≥5.7.3`, `harletty ≥0.9.0`, and licensed `DEE`. |
| **Blu-ray / MKV Demux** | Scan Blu-ray BDMV folders (`DGDemux` / `eac3to`) or MKV folders (`eac3to`) to visually select playlists, video, audio, subtitles, and chapters. |
| **Queue & Profiles** | Batch job queue with live progress/ETA, logs, post-queue shutdown/sleep actions, optional separate audio/demux concurrency slots, and reusable `.profile` templates. |
| **Environment & Settings** | One-click install, update, and uninstall for public tools, manual import/pinning for external binaries, integrity verification, and one-click system `PATH` registration. |

## Supported Toolchain

| Category | Components | Setup |
| --- | --- | --- |
| **Video encoders** | `x264`, `x265` (8+10-bit multilib), `SVT-AV1` | One-click install / update in app |
| **Auto encoding** | `Av1an`; default VMAF requires `FFmpeg (libvmaf)` | One-click install / update in app |
| **Quality metrics & GPU QC** | `VMAF`, `SSIMULACRA2`, `XPSNR` / `XPSNR-Weighted`, `Butteraugli-INF` / `Butteraugli-3`, `Vship` / `FFVship` (`SSIMULACRA2` / `Butteraugli-INF` / `CVVDP`) | Import `Vship` / `FFVship` in Settings |
| **Script runtime & workbench** | `Python 3.13+ x64` (3.14 recommended), `VapourSynth R82` (with `numpy`), `vsjetpack[full]`, `awsmfunc` (with `vapoursynth-fillborders` & `vsfpng`), **[VSScope](https://github.com/frankie1024/VSScope)** | One-click install / update in app |
| **Media pipelines & bridges** | `FFmpeg`, `FFprobe`, `VSPipe`, `Avs2PipeMod` | One-click `FFmpeg`; import `Avs2PipeMod` |
| **Blu-ray / MKV demuxing** | `DGDemux`, `eac3to` | Import separately in Settings |
| **Audio transcoding** | `FFmpeg`, `eac3to`, `deew` (`truehdd` / `harletty` / `dee_shim`), `opusenc`, user-supplied licensed `Dolby Encoding Engine (DEE)` | One-click helper download under `deew` |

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

Transcoding with deew requires `deew ≥5.7.3` ([deew 5.9.2](https://github.com/pcrlnd/deew/releases/tag/5.9.2) recommended) and a user-supplied licensed copy of `DEE ≥6.7.0`. Use **Download other components** under `deew` in Settings to install or update `truehdd` (`≥0.8.0` for `deew ≥5.9.0`, `≥0.7.1` for `5.8.x`), `harletty` (`≥0.9.0` for DTS:X / Auro-3D), and `dee_shim` (`≥0.5.0`). Keep `config.toml` and your DEE folder alongside `deew.exe` when upgrading. For `deew 3.x` / `DEE 5.2.1`, use the [2.0.3 compatibility release](https://github.com/frankie1024/FlowEncode/releases/tag/v2.0.3).

## FAQ

<details>
<summary><strong>How does FlowEncode compare to HandBrake or StaxRip?</strong></summary>

- Compared to **HandBrake**: FlowEncode targets advanced encoding workflows with standalone `x264` / `x265` / `SVT-AV1` builds, `Av1an` target-quality encoding, `VapourSynth` scripts, Blu-ray demuxing, and pro Dolby/lossless audio pipelines while preserving full CLI control.
- Compared to **StaxRip**: FlowEncode offers a native WinUI 3 interface, one-click SHA256-verified dependency setup, GPU spot-checking (`FFVship`), pre-encode guardrail checks, and a dedicated Rust + Vulkan zero-copy preview workbench (**VSScope**).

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

All media probing, demuxing, encoding, and transcoding runs locally—FlowEncode never uploads your media files or scripts. App state lives in `%LocalAppData%\FlowEncode\data`, while custom `.profile` templates and downloaded tools live in your chosen workspace directory.

## Development and Build

See [CONTRIBUTING.md](./CONTRIBUTING.md) for local build, test, and pull request guidelines, and [scripts/](./scripts/) for build, version sync, and packaging scripts.

## Feedback and License

- Discussions & Profiles: [GitHub Discussions](https://github.com/frankie1024/FlowEncode/discussions)
- Issues & Feature Requests: [GitHub Issues](https://github.com/frankie1024/FlowEncode/issues)
- All Releases: [GitHub Releases](https://github.com/frankie1024/FlowEncode/releases)
- Companion Workbench (VS Editor & Vulkan Preview): [VSScope](https://github.com/frankie1024/VSScope)
- Website: [GitHub Pages](https://frankie1024.github.io/FlowEncode/en/)

This repository's source code is licensed under `GNU General Public License v3.0` (`GPL-3.0-only`). See [LICENSE](./LICENSE) for the full text.
External tools, runtimes, plugins, and packages invoked or used by FlowEncode remain under their own licenses. See [THIRD_PARTY_LICENSES.md](./docs/THIRD_PARTY_LICENSES.md).

---

<p align="center">If FlowEncode helps your encoding or archiving workflow, consider giving it a ⭐ <strong>Star</strong>!</p>
