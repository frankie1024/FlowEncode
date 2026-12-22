# FlowEncode Third-Party Licenses

This document records the third-party components and tools that FlowEncode may bundle, invoke, detect, guide users to install, or allow users to import manually.

FlowEncode's own source code is distributed under `GPL-3.0-only`. That license applies to this repository's source code, not to independent runtimes, NuGet packages, encoders, media tools, VapourSynth plugins, or user-installed tools. Each third-party component remains governed by its own license.

## Bundled Or Build-Time Components

| Component | Role | License / Terms |
| --- | --- | --- |
| Monaco Editor | Bundled editor assets under `FlowEncode/Assets/VapourSynthEditor/vendor/monaco` | MIT |
| CommunityToolkit.Mvvm | MVVM helpers | MIT |
| Microsoft.Extensions.Hosting | Application hosting and dependency injection | MIT |
| Microsoft.Graphics.Win2D | GPU-accelerated preview filters and composition rendering | MIT |
| SharpCompress | Archive handling | MIT |
| Tomlyn | TOML parsing and editing for deew configuration | BSD-2-Clause |
| Microsoft.WindowsAppSDK | Windows app framework package/runtime | Microsoft license terms for the package and runtime |
| Microsoft.Windows.SDK.BuildTools | Windows SDK build tooling | Microsoft license terms |
| Microsoft.Web.WebView2 / WebView2 Runtime | WebView2 host used by the built-in VapourSynth editor | Microsoft license terms |
| Microsoft.NET.Test.Sdk / MSTest | Test-only packages | MIT |
| yacomp | Solar curve adapted for VapourSynth preview filters | [MIT notice](../FlowEncode/Assets/ThirdPartyNotices/yacomp.txt) |

## Public External Toolchain

| Component | Role | License / Terms |
| --- | --- | --- |
| Python 3.13+ x64 (3.14 recommended) | Script runtime | Python Software Foundation License |
| VapourSynth / VSPipe | Script runtime and pipe output | LGPL-2.1-or-later |
| NumPy | Array runtime installed alongside VapourSynth for preview and repair analysis | BSD-3-Clause |
| awsmfunc | VapourSynth helper package | MIT |
| vsjetpack (vs-jetpack) | VapourSynth helper package | MIT |
| jedi-language-server | Optional Python LSP for the VapourSynth editor | MIT |
| VapourSynth plugins | Required and optional processing plugins (`vapoursynth-fillborders`, `vsfpng`, etc.) | Follow each plugin's own license |
| x264 | Video encoder | GPL-2.0-or-later |
| x265 | Video encoder | GPL-2.0-or-later or commercial license, depending on distribution |
| SVT-AV1 | Video encoder | BSD-3-Clause-Clear + AOM Patent License 1.0 |
| FFmpeg / FFprobe | Media processing and probing tools | LGPL or GPL, depending on build configuration |
| Av1an | Target-quality encoding orchestration | GPL-3.0-only |
| Avs2PipeMod | `.avs` input bridge | GPL-3.0 |

FlowEncode's setup guide supports automatic installation or updates for Python, VapourSynth (with `numpy`), `vsjetpack[full]`, `awsmfunc`, optional `Python LSP` (`jedi-language-server`), VapourSynth plugins listed under Other Plugins, FFmpeg / FFprobe, x264, x265, SVT-AV1, and compatible Av1an packages. Other command-line tools are detected, configured by path, or manually imported only.

## Optional User-Supplied Tools

These tools are optional external binaries. FlowEncode may detect them from configured paths, the local tools folder, or `PATH`, and may allow users to copy a local binary into the app workspace. FlowEncode does not bundle them in the installer or grant a license to use them.

| Component | Role | License / Terms |
| --- | --- | --- |
| DGDemux | Blu-ray / UHD Blu-ray demux backend | Upstream/distributor terms; user-supplied only |
| eac3to | Blu-ray / MKV demux and audio conversion backend | Upstream/distributor terms; user-supplied only |
| deew | Audio transcoding wrapper for Dolby formats | MIT |
| truehdd / harletty / dee_shim | Optional companion binaries downloadable from Settings for deew Atmos, spatial audio, and high-sample-rate TrueHD tasks | Follow each upstream project's own license |
| Dolby Encoding Engine / DEE | Dolby audio encoding backend used by deew | Proprietary Dolby component; user-supplied and separately licensed |
| Opus Encoder / opusenc | Opus command-line encoder | opus-tools terms; opusenc is covered by the three-clause BSD-style Opus tools license |
| Vship / FFVship | Optional GPU visual quality metrics (`SSIMULACRA2`, `Butteraugli`, `CVVDP`) for VapourSynth and post-encode spot checks | Upstream Vship license (MIT with additional non-ML-training restrictions); user-supplied only |
