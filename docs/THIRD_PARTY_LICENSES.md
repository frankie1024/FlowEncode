# FlowEncode Third-Party Licenses

This document records the third-party components and tools that FlowEncode may bundle, invoke, detect, guide users to install, or allow users to import manually.

FlowEncode's own source code is distributed under `GPL-3.0-only`. That license applies to this repository's source code, not to independent runtimes, NuGet packages, encoders, media tools, VapourSynth plugins, or user-installed tools. Each third-party component remains governed by its own license.

## Bundled Or Build-Time Components

| Component | Role | License / Terms |
| --- | --- | --- |
| CommunityToolkit.Mvvm | MVVM helpers | MIT |
| Microsoft.Extensions.Hosting | Application hosting and dependency injection | MIT |
| Microsoft.Graphics.Win2D | Composition geometry and progress visual effects | MIT |
| SharpCompress | Archive handling | MIT |
| Tomlyn | TOML parsing and editing for deew configuration | BSD-2-Clause |
| Microsoft.WindowsAppSDK | Windows app framework package/runtime | Microsoft license terms for the package and runtime |
| Microsoft.Windows.SDK.BuildTools | Windows SDK build tooling | Microsoft license terms |
| Microsoft.NET.Test.Sdk / MSTest | Test-only packages | MIT |

## Public External Toolchain

| Component | Role | License / Terms |
| --- | --- | --- |
| Python 3.13+ x64 (3.14 recommended) | Script runtime | Python Software Foundation License |
| VapourSynth / VSPipe | Script runtime and pipe output | LGPL-2.1-or-later |
| NumPy | Array runtime installed alongside VapourSynth | BSD-3-Clause |
| awsmfunc | VapourSynth helper package | MIT |
| vsjetpack (vs-jetpack) | VapourSynth helper package | MIT |
| VapourSynth plugins | Required and optional processing plugins (`vapoursynth-fillborders`, `vsfpng`, etc.) | Follow each plugin's own license |
| VSScope | Standalone VapourSynth script editor, Vulkan preview, and A/B comparison workbench | GPL-3.0-only |
| x264 | Video encoder | GPL-2.0-or-later |
| x265 | Video encoder | GPL-2.0-or-later or commercial license, depending on distribution |
| SVT-AV1 | Video encoder | BSD-3-Clause-Clear + AOM Patent License 1.0 |
| FFmpeg / FFprobe | Media processing and probing tools | LGPL or GPL, depending on build configuration |
| Av1an | Target-quality encoding orchestration | GPL-3.0-only |
| Avs2PipeMod | `.avs` input bridge | GPL-3.0 |
| deew | Audio transcoding wrapper for Dolby formats | MIT |
| Opus Encoder / opusenc | Opus command-line encoder (`frankie1024/opus-tools-windows-builds`, static Windows x64 build from upstream `xiph/opus-tools` + `xiph/opus`) | BSD-3-Clause |

FlowEncode's setup guide supports automatic SHA256-verified installation or updates for Python, VapourSynth (with `numpy`), `vsjetpack[full]`, `awsmfunc`, VapourSynth plugins listed under Other Plugins, VSScope, FFmpeg / FFprobe, x264, x265, SVT-AV1, Av1an, Avs2PipeMod, deew (plus `truehdd` / `harletty` / `dee_shim`), and opusenc. Vship / FFVship support remote version checks with manual import. Other command-line tools are detected, configured by path, or manually imported only.

## Optional User-Supplied Tools

These tools are optional external binaries. FlowEncode may detect them from configured paths, the local tools folder, or `PATH`, and may allow users to copy a local binary into the app workspace. FlowEncode does not bundle them in the installer or grant a license to use them.

| Component | Role | License / Terms |
| --- | --- | --- |
| DGDemux | Blu-ray / UHD Blu-ray demux backend | Upstream/distributor terms; user-supplied only |
| eac3to | Blu-ray / MKV demux and audio conversion backend | Upstream/distributor terms; user-supplied only |
| truehdd / harletty / dee_shim | Optional companion binaries downloadable from Settings for deew Atmos, spatial audio, and high-sample-rate TrueHD tasks | Follow each upstream project's own license |
| Dolby Encoding Engine / DEE | Dolby audio encoding backend used by deew | Proprietary Dolby component; user-supplied and separately licensed |
| Vship / FFVship | Optional GPU visual quality metrics (`SSIMULACRA2`, `Butteraugli`, `CVVDP`) for VapourSynth and post-encode spot checks | Upstream Vship license (MIT with additional non-ML-training restrictions); remote version check only, user-supplied |
