<div align="center">
  <img src="./docs/assets/flowencode-hammer.png" alt="FlowEncode" width="96" height="96">

  <h1>FlowEncode</h1>

  <p><strong>A Windows x64 desktop frontend for video encoding, audio transcoding, and VapourSynth workflows</strong></p>

  <p>
    <a href="./README.md">中文</a> ·
    <a href="https://frankie1024.github.io/FlowEncode/">Website</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/releases">Download</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/discussions">Discussions</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/issues">Issues</a>
  </p>

  <p>
    <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%20x64-0078d4">
    <img alt="Version" src="https://img.shields.io/badge/version-3.6.0-167a7f">
    <img alt="License" src="https://img.shields.io/badge/license-GPL--3.0--only-blue">
  </p>
</div>

---

Use FlowEncode on Windows x64 to encode video, transcode audio, extract Blu-ray or MKV tracks, and edit and compare VapourSynth scripts. Save frequently used settings as templates and run multiple jobs from one queue.

Get the installer or portable ZIP from [GitHub Releases](https://github.com/frankie1024/FlowEncode/releases). On first launch, follow the in-app guide to set up the tools you need.

![FlowEncode VapourSynth Wipe Split comparison preview](./docs/assets/flowencode-vs-compare-en.png)

## Table of Contents

- [VapourSynth Editor & Visual Comparison](#vapoursynth-editor--visual-comparison)
- [Feature Overview](#feature-overview)
- [Common Workflows](#common-workflows)
- [Supported Toolchain](#supported-toolchain)
- [Installation and Runtime Requirements](#installation-and-runtime-requirements)
- [Local Data and Privacy](#local-data-and-privacy)
- [Development and Build](#development-and-build)
- [Feedback and License](#feedback-and-license)

## VapourSynth Editor & Visual Comparison

### Live Multi-Mode A/B Comparison & Basket

![FlowEncode Wipe Split, Side-by-Side, and Difference map comparison demo](./docs/assets/flowencode-vs-compare-demo-en.gif)

- Press `C` to cycle **Wipe Split, Side-by-Side, Difference map, and Flicker** modes and sweep the divider across filtered or encoded outputs against the source. Dual HUDs track frame number, pixel format, bit depth, and picture type for both streams.
- Includes automatic frame alignment, crop overlay, and `F` / `Shift+F` cycling through planes and diagnostic filters.
- Press `B` to bookmark frames into the comparison basket, or batch-sample by brightness and I / P / B picture type to export offline HTML, PNGs, or upload to slow.pics on confirmation.

### Built-in VapourSynth Editor & Pipeline Node Preview

![FlowEncode VapourSynth editor with filter-chain node breadcrumbs](./docs/assets/flowencode-vs-editor-en.png)

- Multi-tab `.vpy` / `.py` editing with a plugin/function browser, chained completion, diagnostics with Quick Fixes, and auto-reload preview on save. Drop any video to generate a draft script.
- Automatically parses filter-chain nodes into a clickable pipeline bar; press `Shift+F5` to preview up to the variable at your cursor without editing `set_output`.
- Built-in detection for black borders, dirty edges, banding, aliasing, interlacing, and Blu-ray `.mpls` seams. Pressing `F9` to start encoding cleans up sampling, A/B comparison, and editor-managed FrameInfo in one step.

### More Screenshots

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
| Video Encode | Encode with `x264`, `x265`, or `SVT-AV1`, import HDR settings, and preview and copy commands. |
| Auto Encode | Encode to a target quality with `Av1an`. Available metrics depend on the selected backend. |
| Audio Transcode | Convert to FLAC, AC3, DDP, AC4, AAC, TrueHD, or Opus, or measure loudness. With `deew ≥5.7.3` and `harletty ≥0.9.0`, convert DTS:X and Auro-3D tracks to Atmos or AC4 IMS. |
| Blu-ray / MKV Demux | Extract video, audio, subtitles, and chapters from Blu-ray folders or folders containing `.mkv` files. |
| VapourSynth | Edit `.vpy` and `.py` scripts in tabs with completion, diagnostics, pipeline node preview, and automatic issue detection. Compare previews side by side, with a wipe, difference, or flicker, and use auto-alignment, crop overlay, and batch frame export. |
| Queue and Templates | Manage jobs in batches, follow live progress and logs, and reuse `.profile` encoding templates, VS script templates, and filter snippets. |
| Environment and Settings | Check tools, install supported components, import existing tools, and set your workspace, language, and theme. |

## Common Workflows

- **Start an encode or transcode.** Drop a video, audio file, or script onto the main window, choose the output and settings, then run the job or add it to the queue.
- **Try Auto Encode.** Start with a short clip containing dark scenes, motion, and fine textures. Each metric keeps its own target for the current session. Scores are on different scales. Lower is better for Butteraugli.
- **Check weaker frames.** In Advanced Probing, choose **Weak frames (P5 / P95)** to use the 5th percentile per chunk, or the 95th for Butteraugli. Optionally limit the CRF search range, for example to `16-28`. A narrow range can prevent the encoder from reaching the target. When probe records are available, the log identifies up to three chunks with the largest quality shortfalls. Compare the export with the source at the listed starting frames. Probe scores can differ from final quality.
- **Extract tracks and chapters.** Open a Blu-ray folder with `DGDemux` or `eac3to`. For folders containing `.mkv` files, use `eac3to`.
- **Compare results.** Drop two videos or scripts onto the main window. In the preview, use `F` / `Shift+F` to cycle filters and press `B` to save the current frame. The comparison basket can also sample frames by brightness and picture type (I, P, or B) and export offline HTML or PNGs.
- **Run jobs together.** All jobs share one concurrency limit by default. Enable **Separate audio and demux limits** under **Settings → Behavior** to run one additional audio transcode and one additional Blu-ray demux job. Other video encodes and auto-encodes wait while Av1an parallel encoding runs.

## Supported Toolchain

| Category | Components |
| --- | --- |
| Video encoders | `x264`, `x265`, `SVT-AV1` |
| Auto encoding | `Av1an`, `FFmpeg` and `FFprobe`. The default VMAF metric requires FFmpeg with `libvmaf`. |
| Quality metrics & QC | `VMAF`, `SSIMULACRA2`, `XPSNR` / `XPSNR-Weighted`, `Butteraugli-INF` / `Butteraugli-3` (subject to the active `Av1an` backend), plus optional `Vship` / `FFVship` GPU spot-checks (`SSIMULACRA2`, `Butteraugli (INF)`, `CVVDP`) |
| Blu-ray / MKV demuxing | `DGDemux`, `eac3to` |
| Audio processing | `eac3to`, `deew`, `opusenc` / `Opus Encoder`, `FFmpeg`; DDP, AC4, TrueHD, and DEE AAC tasks require a user-supplied, properly licensed `Dolby Encoding Engine` / `DEE` |
| Media probing & pipelines | `FFmpeg`, `FFprobe` |
| Script runtime | `Python 3.14 x64` (recommended, minimum 3.13 x64), `VapourSynth R82` (with `numpy`), `vsjetpack[full]`, `awsmfunc`, optional `Python LSP` (`jedi-language-server`) |
| Input bridges | `VSPipe`, `Avs2PipeMod` |

Install or update `Python`, `VapourSynth`, `vsjetpack[full]`, `awsmfunc`, `Python LSP`, `FFmpeg`, and video encoders from the app. You can also install `Av1an` when a compatible package is available. Get `Avs2PipeMod`, `DGDemux`, `eac3to`, `deew`, `DEE`, and `opusenc` separately and import them in Settings.

The built-in VS editor templates run on the CPU and require no separate model downloads. When you install `awsmfunc`, the setup guide also installs `vapoursynth-fillborders` for Fill Borders and `vsfpng` for PNG export.

## Installation and Runtime Requirements

### Download

- **Installer** `FlowEncode_Setup_v<version>.exe`. Follow the setup wizard.
- **Portable ZIP** `FlowEncode_Portable_v<version>.zip`. Extract it to a new folder and open `FlowEncode.exe`. Extracting over an earlier version can leave obsolete files behind.
- **Checksums** `FlowEncode_Setup_v<version>.exe.sha256` and `SHA256SUMS.txt`. Use them to check the SHA256 of your download.

Transcoding with deew requires `deew ≥5.7.3` ([deew 5.9.2](https://github.com/pcrlnd/deew/releases/tag/5.9.2) recommended) and a user-supplied licensed copy of `DEE ≥6.7.0`. Select **Download other components** in the deew card in Settings to install or update `truehdd`, `harletty`, and `dee_shim`. TrueHD Atmos decoding with `deew ≥5.9.0` requires `truehdd ≥0.8.0` (`≥0.7.1` for `deew 5.8.0`); DTS:X and Auro-3D transcoding requires `harletty ≥0.9.0`; tasks using `dee_shim` require version 0.5.0 or newer. When upgrading deew, keep the existing `config.toml` and DEE folder next to `deew.exe`. On the first transcode, deew automatically migrates and backs up the old config.

For `deew 3.x` / `DEE 5.2.1`, use the [2.0.3 compatibility release](https://github.com/frankie1024/FlowEncode/releases/tag/v2.0.3).

### Runtime prerequisites

Requires Windows 10 version 1809 or later on x64. The installer checks for these components and prompts you to install any that are missing.

| Dependency | Purpose |
| --- | --- |
| Microsoft Visual C++ Redistributable x64 | Starts the desktop app. |
| Windows App Runtime 2.7.2 x64 | Starts the desktop app. |
| Microsoft Edge WebView2 Runtime | Opens the built-in VapourSynth editor. |

### Workspace and system PATH

Choose a workspace in Settings to store downloads, tools, encoders, and templates. To run these tools from a terminal, select **Write System PATH** under **Settings → Environment & Dependencies**, approve the administrator prompt, and reopen the terminal.

## Local Data and Privacy

Source and output files are processed locally by default. FlowEncode sends selected frames to slow.pics only when you confirm the upload in the comparison basket. App data lives in `%LocalAppData%\FlowEncode\data`. Custom `.profile` templates are stored in the workspace `Templates` folder.

## Development and Build

Developer resources are available in [CONTRIBUTING.md](./CONTRIBUTING.md), [repository scripts](./scripts/), [toolchain manifest](./docs/TOOLS.md), and the [release guide](./.github/RELEASING.md).

## Feedback and License

- Discussions & Templates: [GitHub Discussions](https://github.com/frankie1024/FlowEncode/discussions)
- Issues: [GitHub Issues](https://github.com/frankie1024/FlowEncode/issues)
- Releases: [GitHub Releases](https://github.com/frankie1024/FlowEncode/releases)
- Website: [GitHub Pages](https://frankie1024.github.io/FlowEncode/)

This repository's source code is licensed under `GNU General Public License v3.0` (`GPL-3.0-only`). See [LICENSE](./LICENSE) for the full text.

External tools, runtimes, plugins, and packages invoked or used by FlowEncode remain under their own licenses. See [THIRD_PARTY_LICENSES.md](./docs/THIRD_PARTY_LICENSES.md).
