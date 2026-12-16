# FlowEncode 依赖与工具清单

面向维护者的依赖、运行环境与外部工具版本基线文档，用于日常核查上游更新、评估破坏性变更与同步构建基线。调整任意依赖版本、基线标签或 SHA256 摘要时，请同步更新本文档。

- **最近核对日期**：2026-12-16
- **适用分支**：`main`（`.NET 10 LTS` 与 `WindowsAppSDK 2.7.2` 升级见分支 `chore/upgrade-net10-wasdk2`）

---

## 1. .NET 运行时、构建工具链与打包先决条件

| 项目 | 当前配置 / 版本 | 来源 / 锚点 | 说明与更新备注 |
| --- | --- | --- | --- |
| 目标框架（主程序） | `net8.0-windows10.0.26100.0`（最低 `10.0.17763.0`） | `FlowEncode/FlowEncode.csproj` | .NET 8 已于 2026-11-10 EOL；`.NET 10 LTS` 迁移已在 `chore/upgrade-net10-wasdk2` 分支完成验证 |
| 目标框架（库与测试） | `net8.0` | `FlowEncode.Domain` / `Application` / `Infrastructure` / `ToolStub` / `Domain.Tests` | 与主程序保持一致 |
| CI .NET SDK | `8.0.x` | `.github/workflows/build.yml`、`.github/workflows/release.yml` | — |
| CI Runner | `windows-latest`（`windows-2025-vs2026`） | `.github/workflows/*.yml` | 自带 VS 2026 MSBuild |
| GitHub Actions | `actions/checkout@v7`、`actions/setup-dotnet@v6`、`microsoft/setup-msbuild@v3`、`actions/upload-artifact@v7`、`softprops/action-gh-release@v3` | `.github/workflows/*.yml` | Pages 部署使用 `configure-pages@v6`、`upload-pages-artifact@v5`、`deploy-pages@v5` |
| 安装包打包器 | Inno Setup 6（`choco install innosetup`） | `installer/FlowEncode.iss`、`scripts/build-installer.ps1` | — |
| Visual C++ Redistributable | x64（`https://aka.ms/vs/17/release/vc_redist.x64.exe`） | `installer/FlowEncode.iss` | 安装器先决条件 |
| Windows App Runtime | `Microsoft.WindowsAppRuntime.1.8`（x64） | `installer/FlowEncode.iss` | 安装器地址：`https://download.microsoft.com/download/e28b236e-e201-409d-b045-f303907c5226/WindowsAppRuntimeInstall-x64.exe` |
| Edge WebView2 Runtime | Evergreen Bootstrapper（`LinkId=2124703`） | `scripts/build-installer.ps1`、`installer/FlowEncode.iss` | 供内置 VapourSynth 编辑器使用 |

---

## 2. NuGet 依赖（`Directory.Packages.props`）

| 包名 | 当前版本 | 作用范围 | 上游 / 说明与升级注意事项 |
| --- | --- | --- | --- |
| `CommunityToolkit.Mvvm` | `8.4.2` | `FlowEncode` | MVVM 基类与命令支持 |
| `Microsoft.Extensions.Hosting` | `10.0.6` | `FlowEncode` | DI 容器与宿主（上游 .NET 10 维护版已至 `10.0.16`） |
| `Microsoft.Graphics.Win2D` | `1.4.0` | `FlowEncode` | GPU 预览渲染与滤镜；依赖 `Microsoft.WindowsAppSDK.WinUI >= 1.8.260204000` |
| `Microsoft.Web.WebView2` | `1.0.3179.45` | `FlowEncode` | 依赖 `FlowEncode.csproj` 中 `NormalizeWebView2BuildOutput` 复制 `Microsoft.Web.WebView2.Core.dll` 与 `WebView2Loader.dll`（上游最新 `1.0.4402.50`） |
| `Microsoft.Windows.SDK.BuildTools` | `10.0.28000.1721` | `FlowEncode` | Windows SDK 构建与 `makepri` 工具（上游最新 `10.0.28000.3231`） |
| `Microsoft.WindowsAppSDK` | `1.8.260317003` | `FlowEncode` | WinUI 3 与 Windows App Runtime；上游 `2.7.2` 升级时须同步更新 `installer/FlowEncode.iss` 检测版本与安装器链接 |
| `SharpCompress` | `0.50.12` | `FlowEncode.Infrastructure` | 解压 `.7z` 归档（`SevenZipArchive.OpenArchive`）。**注意**：NuGet 上存在 2026-01-08 的旧构建 `1.0.0`，缺少 2026-11 安全修复且移除了 `OpenArchive`，切勿升级到 `1.0.0` |
| `Tomlyn` | `0.19.0` | `FlowEncode.Infrastructure` | 仅 `DeewConfigEditor.cs` 使用（按语法树区间原地改写 `deew` 的 `config.toml`）。上游 `1.0/2.x`（最新 `2.11.2`）移除了旧版 `Toml.*` 门面 API 且仅面向 TOML 1.1.0，与 `deew` 上游无关，暂维持 `0.19.0` |
| `Microsoft.NET.Test.Sdk` | `18.5.1` | `FlowEncode.Domain.Tests` | 单元测试宿主（上游最新 `18.13.0`） |
| `MSTest.TestAdapter` | `4.2.2` | `FlowEncode.Domain.Tests` | 测试适配器（上游最新 `4.5.3`） |
| `MSTest.TestFramework` | `4.2.2` | `FlowEncode.Domain.Tests` | 测试框架（上游最新 `4.5.3`） |

> 修改 `Directory.Packages.props` 后必须执行还原更新所有 `packages.lock.json`，并在本地验证 `/p:RestoreLockedMode=true` 通过。

---

## 3. 内置前端与第三方静态资源

| 组件 | 当前版本 | 位置 | 上游 / 说明 |
| --- | --- | --- | --- |
| Monaco Editor | `0.55.1` | `FlowEncode/Assets/VapourSynthEditor/vendor/monaco` | `https://github.com/microsoft/monaco-editor`（上游最新 `0.58.0`）；通过 `vs/loader.js`（AMD）加载，`FlowEncode.csproj` 按文件模式筛选打包 |
| yacomp | 固定算法片段 | `FlowEncode/Assets/ThirdPartyNotices/yacomp.txt` | 预览窗口 Solar 曲线，MIT 许可 |

---

## 4. 视频编码器与核心管线工具

| 工具 | 基线 / 推荐版本 | 获取与管理方式 | 托管 / 官方上游 | 校验摘要（SHA256）与适配说明 |
| --- | --- | --- | --- | --- |
| **x264** | `0.165.3222`（tag `stable-20250608-b35605ace3dd`） | 自动安装 / 更新 / 手动导入 | 托管：`https://github.com/frankie1024/x264-windows-builds`<br>上游：`https://code.videolan.org/videolan/x264` | `3f60ff87f577307c1d452ff4a221b833d0978627b8ada96819b8d1f2d970cbbb` |
| **x265** | `4.4 (8+10-bit multilib)`（tag `4.4`） | 自动安装 / 更新 / 手动导入 | 托管：`https://github.com/frankie1024/x265-windows-builds`<br>上游：`https://github.com/Multicorewareinc/x265` | `4496520b99735d2737ac25f1adbed97611e4f451bce3d61515966f3aafbddf10`；要求 8+10-bit multilib 构建 |
| **SVT-AV1** | `4.3.1`（tag `v4.3.1`） | 自动安装 / 更新 / 手动导入 | 托管：`https://github.com/frankie1024/svt-av1-windows-builds`<br>上游：`https://github.com/AOMediaCodec/SVT-AV1` | `4a8724445285cf1b0172b4f423b67d4ac70118e3aa0b5c82d9edee09e24e2c7c`；官方已从 GitLab 迁回 GitHub，托管构建仓已同步 |
| **FFmpeg / FFprobe** | `9.1`（Gyan Full Shared） | 自动安装 / 更新 / 手动导入 | `https://github.com/GyanD/codexffmpeg/releases/tag/9.1` | `d010a19b78d5eae62dca8d4c7f195acd56dae8ed6fb85f72821edd9437da2898`；仅跟随正式点版本，不跟随每日构建 |
| **Av1an** | `0.6.0-flowencode.1`（tag `v0.6.0-flowencode.1`） | 自动安装 / 更新 / 手动导入 | 托管：`https://github.com/frankie1024/Av1an`<br>上游：`https://github.com/rust-av/Av1an` | `ded80fced3cbcbd80ee31fe6243eca6c8970c48367a47064a61698e2e288df6b`；当前仅兼容 `v0`（0.6.x）协议，对上游 Condor 1.0 二进制执行前置拦截，演进计划见 [DEVELOPMENT_PLAN.md](DEVELOPMENT_PLAN.md) |
| **Avs2PipeMod** | 无固定基线 | 检测 / 手动导入 | `https://github.com/chikuzen/avs2pipemod` | 仅在 `.avs` 输入时使用 |

---

## 5. Python、VapourSynth 与 GPU 画质抽检栈

| 组件 | 基线 / 版本要求 | 获取与管理方式 | 上游 / 索引源 | 说明 |
| --- | --- | --- | --- | --- |
| **Python** | 最低 `3.13 x64`，优先 `3.14`，兜底安装包 `3.14.10` | 在线解析官方安装器 / 兜底直链 | `https://www.python.org/downloads/windows/` | 兜底 SHA256：`92480239264744fe0386a1bd8275786fefa126e3129e56a68e22b52c73329965`；已兼容本机 Python 3.15 探测，推荐仍以 3.14 为基线（最新维护版 `3.14.11`） |
| **VapourSynth** | `R82`（`vapoursynth==82`） | pip 固定约束安装 | `https://github.com/vapoursynth/vapoursynth/releases/tag/R82` | 约束文件防止下游包升级破坏核心版本；提供 `cp312-abi3` 与 `cp315t` wheel |
| **vsjetpack** | `vsjetpack[full]`（已适配 `v3.0.0`） | pip + `vs-wheels` 扩展索引 | `https://github.com/Jaded-Encoding-Thaumaturgy/vs-jetpack`<br>索引：`https://jaded-encoding-thaumaturgy.github.io/vs-wheels/simple` | `filter-templates.json` 已适配 `v3.0.0`（`vszip.BM3D`、`vszip.NLMeans`、`dfttest2_cpu.DFTTest`、`mvu.Analyse`，要求 Python ≥ 3.13） |
| **awsmfunc** | `1.3.5`（`awsmfunc==1.3.5`） | pip 固定版本安装 | `https://github.com/OpusGang/awsmfunc` | — |
| **numpy** | 随 VapourSynth 环境安装 | pip | `https://numpy.org/` | 供预览与修复分析脚本使用 |
| **Python LSP** | `jedi-language-server` + `jedi`（不锁小版） | 隔离安装到 `%LOCALAPPDATA%\FlowEncode\VapourSynthEditor\python-lsp` | `https://github.com/pappasam/jedi-language-server` | 最新 `jedi-language-server 0.47.0`、`jedi 0.20.2` |
| **VapourSynth 工具插件** | 必需：`vapoursynth-fillborders`、`vsfpng`<br>默认列表：`vapoursynth-autocrop`、`vapoursynth-cas`、`vapoursynth-dedot`、`vapoursynth-edgefixer`、`vapoursynth-scxvid`、`nativeres` | pip + `vs-wheels`（`--only-binary=:all:`） | `https://jaded-encoding-thaumaturgy.github.io/vs-wheels/simple` | 定义于 `VapourSynthPluginNames.cs` |
| **Vship（VapourSynth 插件）** | 对齐 `v5.1.2` | 手动导入 DLL / 文件夹 | `https://codeberg.org/Line-fr/Vship/releases` | 通过 `vs.core.vship` 探测版本与后端（CUDA / Vulkan / HIP） |
| **FFVship** | 对齐 `v5.1.2` | 手动导入 / 指定路径 / PATH 探测 | `https://codeberg.org/Line-fr/Vship/releases` | 用于普通/并行压制完成后的 GPU 画质抽检（SSIMULACRA2、Butteraugli、CVVDP） |

---

## 6. 音频处理与蓝光解复用工具

| 工具 | 最低 / 推荐版本 | 获取与管理方式 | 上游地址 | 适配与兼容说明 |
| --- | --- | --- | --- | --- |
| **deew** | 最低 `5.7.3`；推荐 **`5.9.2`** | 手动导入 / 指定路径 / PATH 探测 | `https://github.com/pcrlnd/deew/releases` | `>= 5.8.0` 使用 `config_version = 2`；`>= 5.9.0` 新增 `-fg`/`--fill-gaps`（配置 `truehdd_fill_gaps`）并将 `truehdd` 最低版本提升至 `0.8.0` |
| **DEE（Dolby Encoding Engine）** | 最低 `6.7.0` | 用户自行放置于 `deew` 同级 `dee/` 或 PATH | 商业闭源工具 | 由 `DeewToolchain.cs` 按格式检查对应 `dee_*_encoder` / `dee_measure_loudness` |
| **truehdd** | `>= 0.6.3`（`deew 5.8.x` 要求 `>= 0.7.1`；`deew 5.9+` 要求 **`>= 0.8.0`**） | 设置卡片一键下载（SHA256 校验） | `https://github.com/truehdd/truehdd/releases` | 资产匹配：`truehdd-*-x86_64-pc-windows-msvc.zip` |
| **harletty** | 最低 `0.9.0`（最新 `v0.9.1`） | 设置卡片一键下载（SHA256 校验） | `https://github.com/pcrlnd/harletty-bridge/releases` | 资产匹配：`harletty-cli-*-windows-x86_64.zip`；用于 DTS:X / Auro-3D 解码 |
| **dee_shim** | 最低 `0.5.0`（最新 `v0.6.0`） | 设置卡片一键下载（SHA256 校验） | `https://github.com/truehdd/dee-shim/releases` | 资产匹配：`dee-shim-*-windows-x86_64.zip` |
| **opusenc（opus-tools）** | 无硬性下限（上游 `0.2` / `libopus 1.6.1`） | 手动导入 / PATH 探测 | `https://www.opus-codec.org/downloads/` | 用于 Opus 音频编码 |
| **DGDemux** | 无硬性下限（已核对 `1.0.0.88`） | 手动导入 / PATH 探测 | `https://www.rationalqm.us/dgdemux/binaries/` | 仅支持蓝光目录，解析 `-d` / `-i` / `-demux` 文本输出 |
| **eac3to** | 无硬性下限（已核对 `4.04`） | 手动导入 / PATH 探测 | `https://www.rationalqm.us/eac3to/` | FlowEncode 始终显式指定每条轨的输出文件名，不调用 `-demux`，不受 4.04 `-demux` 默认 PCM→FLAC 变化影响 |

---

## 7. 更新核查代码锚点速查

后续升级依赖或工具基线时，可按以下清单逐项核对：

- **NuGet 与框架**：`Directory.Packages.props`、各 `.csproj`、`.github/workflows/build.yml`、`.github/workflows/release.yml`、`installer/FlowEncode.iss`
- **编码器与 FFmpeg / Av1an 基线**：
  - `FlowEncode/FlowEncode.Domain/ToolchainBaseline.cs`
  - `FlowEncode/FlowEncode.Infrastructure/GitHubReleaseEncoderUpdateService.cs`
  - `FlowEncode/FlowEncode.Infrastructure/EncoderManifestCatalog.cs`
  - `FlowEncode/FlowEncode.Infrastructure/FfmpegReleasePolicy.cs`
  - `FlowEncode/FlowEncode.Infrastructure/LocalExternalToolService.cs`
  - `FlowEncode/FlowEncode.Infrastructure/Av1anBackendCompatibility.cs`
- **Python / VapourSynth / Vship**：
  - `FlowEncode/FlowEncode.Infrastructure/PythonRuntimeCompatibility.cs`
  - `FlowEncode/FlowEncode.Infrastructure/SetupBootstrapService.cs`
  - `FlowEncode/FlowEncode.Infrastructure/VapourSynthToolchainPolicy.cs`
  - `FlowEncode/FlowEncode.Domain/VapourSynthPluginNames.cs`
  - `FlowEncode/FlowEncode.Infrastructure/VshipPluginPackage.cs`
  - `FlowEncode/Assets/VapourSynthEditor/filter-templates.json`
- **deew 与音频工具链**：
  - `FlowEncode/FlowEncode.Domain/DeewOptions.cs`
  - `FlowEncode/FlowEncode.Infrastructure/DeewToolchain.cs`
  - `FlowEncode/FlowEncode.Infrastructure/DeewConfigEditor.cs`
  - `FlowEncode/FlowEncode.Infrastructure/DeewComponentInstaller.cs`
- **工具注册表与下载页链接**：
  - `FlowEncode/FlowEncode.Infrastructure/DefaultToolRegistryService.cs`
