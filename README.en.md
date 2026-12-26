<div align="center">
  <img src="./docs/assets/flowencode-hammer.png" alt="FlowEncode" width="96" height="96">

  <h1>FlowEncode</h1>

  <p><strong>A Windows x64 desktop frontend for video encoding, audio transcoding, and VapourSynth workflows</strong></p>

  <p>
    <a href="./README.md">中文</a> ·
    <a href="https://frankie1024.github.io/FlowEncode/en/">Website</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/releases">Download</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/discussions">Discussions</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/issues">Issues</a>
  </p>

  <p>
    <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%20x64-0078d4">
    <img alt="Version" src="https://img.shields.io/badge/version-3.8.0-167a7f">
    <img alt="License" src="https://img.shields.io/badge/license-GPL--3.0--only-blue">
  </p>
</div>

---

Use FlowEncode on Windows x64 to encode video, transcode audio, extract Blu-ray or MKV tracks, and pair bidirectionally with the standalone [VSScope](https://github.com/frankie1024/VSScope) workbench for VapourSynth script editing, Vulkan preview, and A/B comparison. Save frequently used settings as templates and run multiple jobs from one queue.

Get the installer or portable ZIP from [GitHub Releases](https://github.com/frankie1024/FlowEncode/releases). On first launch, follow the in-app guide to set up the tools you need.

![FlowEncode dark-mode Dashboard](./docs/assets/flowencode-dashboard-en.png)

## Table of Contents

- [Bidirectional VSScope Integration & Screenshots](#bidirectional-vsscope-integration--screenshots)
- [Feature Overview](#feature-overview)
- [Common Workflows](#common-workflows)
- [Supported Toolchain](#supported-toolchain)
- [Installation and Runtime Requirements](#installation-and-runtime-requirements)
- [Local Data and Privacy](#local-data-and-privacy)
- [Development and Build](#development-and-build)
- [Feedback and License](#feedback-and-license)

## Bidirectional VSScope Integration & Screenshots

Starting in `v3.8.0`, VapourSynth script editing, Vulkan live preview, multi-mode A/B comparison, and basket export are handled by the standalone **[VSScope](https://github.com/frankie1024/VSScope)** workbench, connected to FlowEncode over a local named-pipe bridge:

- **One-click launch & instance reuse**: Open or focus VSScope directly from the sidebar, Dashboard, the **VSScope** button on Video Encode, **Compare with Source** on completed jobs, or **Compare Worst Frame** in FFVship spot-checks—automatically syncing theme preference and target frame index.
- **Send back to encode with `F9`**: Press `F9` in VSScope after preflight to hand the script straight back to FlowEncode's Video Encode page and bring it to the front. Unsaved or auto-fixed scripts are staged while preserving the original script's working directory.
- **Drag-and-drop Quick Compare**: Drop two videos or scripts onto FlowEncode to launch VSScope directly in A/B compare mode.
- **One-click install & update**: Detect, install, update, or pin `VSScope.exe` directly under **Settings → Environment & Dependencies → Demux / Other Dependencies**, or click **Install VSScope Now** from the launch prompt on first use. WebView2 Runtime and Python LSP are no longer required.

<table>
  <tr>
    <td><img src="./docs/assets/flowencode-auto-encode-en.png" alt="FlowEncode Av1an Auto Encode" /></td>
    <td><img src="./docs/assets/flowencode-dashboard-en.png" alt="FlowEncode dark-mode Dashboard" /></td>
  </tr>
  <tr>
    <td align="center">Av1an target-quality Auto Encode (P5 / P95 weak-frame probing &amp; CRF bounds)</td>
    <td align="center">Unified WinUI 3 Dashboard &amp; built-in toolchain setup</td>
  </tr>
</table>

## Feature Overview

| Module | Description |
| --- | --- |
| Video Encode | Encode with `x264`, `x265`, or `SVT-AV1`, import HDR metadata, customize output naming rules, run encode preflight checks, preview or copy commands, and jump to VSScope to edit scripts. |
| Auto Encode | Encode to a target quality with `Av1an`, with output naming and preflight checks. Available metrics depend on the active `Av1an` build and installed metric plugins. |
| Audio Transcode | Convert to FLAC, AC-3, DDP, AC-4, AAC, TrueHD, or Opus, or measure loudness. With `deew ≥5.7.3` and `harletty ≥0.9.0`, convert DTS:X and Auro-3D tracks to Atmos or AC-4 IMS. |
| Blu-ray / MKV Demux | Extract video, audio, subtitles, and chapters from Blu-ray folders or folders containing `.mkv` files. |
| VSScope Integration | Bidirectional bridge with standalone [VSScope](https://github.com/frankie1024/VSScope) for `.vpy` editing, Vulkan preview, multi-mode A/B comparison, finished-encode verification, and `F9` encode handoff. |
| Queue and Templates | Manage jobs in batches, follow live progress and logs, open finished encodes in VSScope against the source, and reuse `.profile` encoding templates. |
| Environment and Settings | Check, install, or import tools (including VSScope detection and path pinning), and configure workspace, output naming, preflight rules, concurrency, language, and theme. |

## Common Workflows

- **Start an encode or transcode.** Drop a video, audio file, or script onto the main window. Optionally configure Output Naming (`{name}`, `{res}`, `{hdr}`, `{bitdepth}`, `{encoder}`, `{quality}`; `{hdr}` is included for HDR only) and Encode Preflight (hidden when clean; issues can be fixed or ignored) under **Settings → Behavior**, then run or queue the job.
- **Edit scripts and hand off to encoding.** Click **VSScope** from the sidebar or Dashboard, refine filters and preview in VSScope, then press `F9` to send the script directly into FlowEncode's Video Encode page.
- **Auto Encode and weak-frame checks.** Start with a short clip containing dark scenes, motion, and fine textures. Under **Advanced Probing**, enable **Weak frames (P5 / P95)** and optionally bound the quantizer search range (`--qp-range`, e.g. `16-28`). The log highlights the starting frames of chunks with the largest shortfalls, and FFVship spot-checks can open the worst frame directly in VSScope.
- **Extract tracks and chapters.** Open a Blu-ray folder with `DGDemux` or `eac3to`; for folders containing `.mkv` files, use `eac3to`.
- **Compare results quickly.** Drop two videos or scripts onto the main window, or click **Compare with Source** on a completed job, to launch VSScope in A/B compare mode.
- **Run jobs together.** All jobs share one concurrency limit by default. Enable **Separate audio and demux limits** under **Settings → Behavior** to reserve 1 extra slot each for audio transcode and Blu-ray demux. Parallel Av1an encodes still run exclusively among video jobs.

## Supported Toolchain

| Category | Components |
| --- | --- |
| Video encoders | `x264`, `x265`, `SVT-AV1` |
| Auto encoding | `Av1an`; the default VMAF metric requires `FFmpeg` with `libvmaf` |
| Quality metrics & QC | `VMAF`, `SSIMULACRA2`, `XPSNR` / `XPSNR-Weighted`, `Butteraugli-INF` / `Butteraugli-3` (depending on the active `Av1an` build and metric plugins), plus optional `Vship` / `FFVship` GPU spot-checks (`SSIMULACRA2`, `Butteraugli-INF`, `CVVDP`) |
| Blu-ray / MKV demuxing | `DGDemux`, `eac3to` |
| Audio transcoding | `eac3to`, `deew`, `opusenc`, `FFmpeg`; DD (AC-3), DDP, AC-4, TrueHD, and DEE AAC tasks require a user-supplied, properly licensed `Dolby Encoding Engine (DEE)` |
| Media probing & pipelines | `FFmpeg`, `FFprobe` |
| Script runtime & workbench | `Python 3.13+ x64` (3.14 recommended), `VapourSynth R82` (with `numpy`), `vsjetpack[full]`, `awsmfunc`, standalone [VSScope](https://github.com/frankie1024/VSScope) |
| Input bridges | `VSPipe`, `Avs2PipeMod` |

Install or update `Python`, `VapourSynth`, `vsjetpack[full]`, `awsmfunc`, `VSScope`, `FFmpeg`, `Av1an`, and video encoders from Settings. Obtain `Avs2PipeMod`, `DGDemux`, `eac3to`, `deew`, `DEE`, `opusenc`, and `Vship` / `FFVship` separately and import them in Settings. Installing `awsmfunc` also installs `vapoursynth-fillborders` and `vsfpng`.

## Installation and Runtime Requirements

### Download

- **Installer** `FlowEncode_Setup_v<version>.exe`. Follow the setup wizard.
- **Portable ZIP** `FlowEncode_Portable_v<version>.zip`. Extract it to a new folder and launch `FlowEncode.exe`. Extracting over an earlier version can leave obsolete files behind.
- **Checksums** `FlowEncode_Setup_v<version>.exe.sha256` and `SHA256SUMS.txt`. Use them to check the SHA256 of your download.

Transcoding with deew requires `deew ≥5.7.3` ([deew 5.9.2](https://github.com/pcrlnd/deew/releases/tag/5.9.2) recommended) and a user-supplied licensed copy of `DEE ≥6.7.0`. Select **Download other components** under deew in Settings to install or update `truehdd`, `harletty`, and `dee_shim` (`truehdd ≥0.8.0` for `deew ≥5.9.0`, `≥0.7.1` for `deew 5.8.x`; `harletty ≥0.9.0` for DTS:X / Auro-3D; `dee_shim ≥0.5.0`). Keep your `config.toml` and DEE folder alongside `deew.exe` when upgrading.

For `deew 3.x` / `DEE 5.2.1`, use the [2.0.3 compatibility release](https://github.com/frankie1024/FlowEncode/releases/tag/v2.0.3).

### Runtime prerequisites

Requires Windows 10 version 1809 or later on x64. The installer checks for these components and prompts you to install any that are missing.

| Dependency | Purpose |
| --- | --- |
| Microsoft Visual C++ Redistributable x64 | Provides native C++ runtime libraries required by desktop components. |
| Windows App Runtime 2.7.2 x64 | Provides the WinUI 3 desktop application framework runtime. |

### Workspace and system PATH

Choose a workspace in Settings to store downloads, tools, encoders, and templates. To run these tools from a terminal, select **Write System PATH** under **Settings → Environment & Dependencies**, approve the administrator prompt, and reopen the terminal.

## Local Data and Privacy

All media processing runs locally; FlowEncode does not upload your media files or scripts. App data lives in `%LocalAppData%\FlowEncode\data`. Custom `.profile` templates are stored in the workspace `Templates` folder.

## Development and Build

See [CONTRIBUTING.md](./CONTRIBUTING.md) for local build, test, and pull request guidelines, and [scripts/](./scripts/) for build and test scripts.

## Feedback and License

- Discussions & Templates: [GitHub Discussions](https://github.com/frankie1024/FlowEncode/discussions)
- Issues: [GitHub Issues](https://github.com/frankie1024/FlowEncode/issues)
- Releases: [GitHub Releases](https://github.com/frankie1024/FlowEncode/releases)
- Website: [GitHub Pages](https://frankie1024.github.io/FlowEncode/en/)

This repository's source code is licensed under `GNU General Public License v3.0` (`GPL-3.0-only`). See [LICENSE](./LICENSE) for the full text.

External tools, runtimes, plugins, and packages invoked or used by FlowEncode remain under their own licenses. See [THIRD_PARTY_LICENSES.md](./docs/THIRD_PARTY_LICENSES.md).
