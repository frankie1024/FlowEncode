<div align="center">
  <img src="./docs/assets/flowencode-hammer.png" alt="FlowEncode" width="96" height="96">

  <h1>FlowEncode</h1>

  <p><strong>一站式 Windows x64 视频压制、目标画质自动编码、蓝光音频与 VapourSynth 预览对比套件</strong></p>
  <p>原生 WinUI 3 · <code>x264</code> / <code>x265</code> / <code>SVT-AV1</code> / <code>Av1an</code> · <code>Dolby Atmos</code> / <code>FLAC</code> / <code>Opus</code> · 深度联动 <a href="https://github.com/frankie1024/VSScope"><strong>VSScope</strong></a>（Rust + Vulkan 1.3 HDR 预览与脚本 IDE）</p>

  <p>
    <a href="./README.en.md"><strong>English</strong></a> ·
    <a href="https://frankie1024.github.io/FlowEncode/">官网</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/releases/latest"><strong>下载最新版</strong></a> ·
    <a href="https://github.com/frankie1024/VSScope">VSScope 工作台</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/discussions">讨论与模板</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/issues">问题反馈</a>
  </p>

  <p>
    <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%20x64-0078d4">
    <a href="https://github.com/frankie1024/FlowEncode/releases/latest"><img alt="Version" src="https://img.shields.io/badge/version-3.8.0-167a7f"></a>
    <a href="https://github.com/frankie1024/FlowEncode/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/frankie1024/FlowEncode/total?color=2ea44f&label=downloads"></a>
    <a href="https://github.com/frankie1024/FlowEncode/stargazers"><img alt="Stars" src="https://img.shields.io/github/stars/frankie1024/FlowEncode?style=flat&color=eab308"></a>
    <a href="https://github.com/frankie1024/VSScope"><img alt="Companion VSScope" src="https://img.shields.io/badge/companion-VSScope%20(Vulkan%201.3%2B)-6366f1"></a>
    <a href="./LICENSE"><img alt="License" src="https://img.shields.io/badge/license-GPL--3.0--only-blue"></a>
  </p>
</div>

---

**FlowEncode** 是面向 **BDRip、动画重制、个人影音归档与画质研究** 打造的 Windows x64 现代压制套件。它由原生 WinUI 3 压制前端 **FlowEncode** 与脱胎于本项目的独立 Rust + Vulkan 工作台 **[VSScope](https://github.com/frankie1024/VSScope)** 深度联动组成——从蓝光/MKV 解复用、VapourSynth 脚本编写、Vulkan HDR 实时预览、多模式 A/B 对比与 36 帧画面诊断，到 `x264`/`x265`/`SVT-AV1`/`Av1an` 目标画质编码、杜比/无损音频转码与 `FFVship` GPU 成片质检，全链路一站打通。

<p align="center">
  <img src="./docs/assets/flowencode-dashboard.png" alt="FlowEncode 深色工作台" />
</p>

## 为什么选择 FlowEncode？

- **全链路压制套件，编码 + 预览对比无缝协同**：FlowEncode 与 **[VSScope](https://github.com/frankie1024/VSScope)** 本为一体、解耦独立以实现进程崩溃隔离和零 WebView2 负担；在 FlowEncode 内**一键下载安装/更新 VSScope**，编辑完按 `F9` 直接送回压制，成片点一下即进 A/B 对比。
- **Rust + Vulkan 1.3+ 专业 VapourSynth 工作台（由 VSScope 驱动）**：跨 NVIDIA/AMD/Intel 零拷贝直出预览、HDR10 PQ/HLG 色调映射（`BT.2390`/`Mobius`/`Reinhard`/`Nit Map`）与 Dolby Vision 检测、卷帘/并排/差异图/闪烁 A/B 对比、时空自动对齐、PSNR/SSIM/CAMBI 扫描、36 帧黑边/脏边/拉丝/锯齿自动诊断、Scening、离线 HTML / PNG / `slow.pics` 导出，以及兼容 `vsview`/`vspreview` 的现代多标签脚本 IDE。
- **一键配齐整套工具链，告别手搓环境**：首次启动按引导直接下载并 SHA256 校验安装 `Python 3.14`、`VapourSynth R82`、`vsjetpack[full]`、`awsmfunc`、`FFmpeg`、`Av1an`、`x264`、`x265`、`SVT-AV1` 与 `VSScope`，支持一键写入系统 `PATH`。
- **真·目标画质自动压制 + GPU 质检定位**：深度集成 `Av1an`，支持 `VMAF`、`SSIMULACRA2`、`XPSNR`、`Butteraugli` 目标质量搜索、`P5 / P95` 弱帧探测与 `--qp-range` 限制；压完后可用 `Vship / FFVship` 做 GPU 成片抽检，**点击最差帧一键跳转 VSScope 逐帧 A/B 对比**。
- **压制前硬约束阻断与智能预检，上线前防翻车**：保留完整命令行参数控制，同时自动拦截必错组合（RGB 进 Y4M、SVT-AV1 位深/色度不匹配、参数冲突）并提示风险项（HDR/SDR 色彩标记错配、`.vpy` 残留调试开关、多 `set_output`），支持一键修复。
- **蓝光解复用 + 全能音频转码一站打通**：内置 `DGDemux` / `eac3to` 蓝光与 MKV 提取；音频支持 `FLAC`、`Opus`、`AC-3`、`DDP`、`AC-4`、`TrueHD`、AAC 与响度测量，配合 `deew ≥5.7.3`、`harletty ≥0.9.0` 及自备授权 `DEE` 可将 **DTS:X / Auro-3D 转为 Atmos 或 AC-4 IMS**。

## 3 步快速上手

1. **下载安装**：前往 [GitHub Releases](https://github.com/frankie1024/FlowEncode/releases/latest) 下载 `FlowEncode_Setup_v*.exe`（或便携包 `FlowEncode_Portable_v*.zip`）。
2. **一键配环境**：首次启动打开应用内引导，按需勾选并一键安装 Python、VapourSynth、FFmpeg、编码器与 **VSScope**（已有工具自动识别复用）。
3. **拖入即压 / 拖入即比**：把视频、音频、`.vpy` / `.avs` 脚本或蓝光目录拖入主窗口，选择 `.profile` 模板运行或排队；拖入**两个视频/脚本**直接唤起 VSScope 进入 GPU A/B 对比。

## 目录

- [核心联动：VapourSynth 脚本编辑、Vulkan HDR 预览与画质对比（VSScope）](#核心联动vapoursynth-脚本编辑vulkan-hdr-预览与画质对比vsscope)
- [压制工作台界面预览](#压制工作台界面预览)
- [功能模块一览](#功能模块一览)
- [支持的工具链](#支持的工具链)
- [安装与运行要求](#安装与运行要求)
- [常见问题](#常见问题)
- [本地数据与隐私](#本地数据与隐私)
- [开发与构建](#开发与构建)
- [反馈与许可](#反馈与许可)

## 核心联动：VapourSynth 脚本编辑、Vulkan HDR 预览与画质对比（VSScope）

<p align="center">
  <a href="https://github.com/frankie1024/VSScope">
    <img src="https://raw.githubusercontent.com/frankie1024/VSScope/main/docs/assets/social-preview.jpg" alt="VSScope — FlowEncode 伴侣 VapourSynth IDE 与 Vulkan HDR 对比工作台" width="100%" />
  </a>
</p>

**[VSScope](https://github.com/frankie1024/VSScope)** 原本是 FlowEncode 的内置核心模块，在 `v3.8.0` 升级为 **Rust 独立核心 + Vulkan 1.3+ GPU 管线 + 原生 Avalonia 界面**的独立伴侣工作台：既彻底摆脱了 WebView2/Chromium 的内存负担、实现滤镜崩溃不拖累压制队列，又通过本地命名管道与 FlowEncode 保持一体化操作体验（应用内一键安装与自动更新）。

### VSScope 为 FlowEncode 带来的核心能力

- **隔离式 Rust `VSCore` + Vulkan 1.3+ 零拷贝 HDR 预览**
  - 跨 NVIDIA / AMD / Intel 显卡零拷贝直出（自动 SHM 回退），插件崩溃不卡 UI、不丢未保存脚本。
  - 逐帧严格解析 H.273 / VSAPI 4 色彩属性（SD BT.601 / 1080p BT.709 / 4K HDR10 PQ & HLG），内置 **`BT.2390` / `Mobius` / `Reinhard` / `Clip` / `Nit Map`** 交互式色调映射与 **Dolby Vision RPU / P5** 检测。
  - 支持按住 `Z` 呼出像素放大镜（含 `A | B` 双镜对比）、位精确像素吸管、`8×8`–`64×64` 宏块网格、2×2 GPU 四平面同屏、实时直方图 HUD、`ShadowBoost` / `EdgeHighlight` 暗部与边缘诊断增益以及 4 模式 GPU Alpha 查看。
- **专业 GPU A/B 对比、画质扫描与 36 帧自动诊断**
  - 实时 GPU **卷帘（Wipe）、左右并排、差异图（绝对值 / 带符号 / 热力图）、闪烁（Blink）** 与 VRAM 快照钉住，按住 `Tab` 瞬切对比；支持帧同步 / 时间同步 / 独立步进。
  - **时空自动对齐（Auto-Align）**：自动计算两路片源帧偏移 `ΔB` 与亚像素位移，一键写回脚本。
  - **最差帧与色带扫描**：内置 **`PSNR` / `SSIM`**（支持 A vs B 或外部视频文件）及 Netflix **`CAMBI`** 色带扫描，直接跳转问题帧。
  - **交互式裁切与 36 帧画面诊断**：四边可拖拽裁切（`std.Crop`/`CropAbs`）+ 自动检测黑边、可变黑边、Y/U/V 脏边、拉丝交错（`vivtc`/`bwdif` 提示）与斜线锯齿（AA 提示），一键生成修复滤镜代码。
- **章节、FrameProps、Scening 与 `slow.pics` 导出**
  - 语义化 FrameProps 面板（高亮拉丝帧与场景切点）；支持 OGM 章节导入导出、MKV/MP4 内嵌章节自动读取与**蓝光 `.mpls` 多 M2TS 接缝检测**。
  - 完整 **Scening** 区间标记（`I` / `O`），直接导入/导出 **`qpfile`、Aegisub 关键帧、`replace_ranges`、x264/x265 Zones、Av1an Zones**。
  - 持久化**对比篮**（重启不丢）+ 智能代表帧抽样 + 自定义命名模板，一键导出**离线交互式 HTML 对比页、PNG 图包或直传 `slow.pics`**。
- **兼容 `vsview` / `vspreview` 的高速脚本 IDE**
  - 内置 `vsview` / `vspreview` 兼容层，`0`–`9` 瞬切多路输出；顶部滤镜链节点导航支持 `Shift+F5` 预览任意中间节点及节点前后 A/B 对比。
  - 多标签与双栏分屏编辑，拖入视频/裸流/蓝光播放列表（`.mkv`/`.m2ts`/`.avc`/`.hevc`/`.dgi`/`.mpls` 等）自动生成干净 `.vpy` 草稿。
  - 实时 `VSAPI` + Python 诊断、参数签名提示、第三方库补全 / 悬停文档 / `F12` 跳转定义、内置 JET 3.0 片段库，并自动迁移旧版 FlowEncode 用户模板库。

### FlowEncode ↔ VSScope 双向无缝联动

| 联动场景 | 操作方式 | 实际效果 |
| --- | --- | --- |
| **一键安装与更新** | 首次点击 VSScope 弹窗「立即安装」或「设置 → 环境与依赖」 | 自动下载 `frankie1024/VSScope` Releases 资产、校验 SHA256、安装到工作目录并直接拉起 |
| **FlowEncode → VSScope** | 侧边栏、工作台、压制页「在 VSScope 中编辑」、任务队列「对比原片」、FFVship「查看最差帧」 | 复用运行中的 VSScope 实例，同步深浅主题并直接定位到目标帧号 |
| **VSScope → FlowEncode** | 在 VSScope 中按 `F9` | 预检通过后直传 FlowEncode 视频压制页并切到前台（未运行 FE 时自动拉起；未保存/自动修复脚本自动保留原工作目录） |
| **双文件极速快比** | 将两个视频或脚本直接拖入 FlowEncode 主窗口 | 立即唤起 VSScope 进入 GPU A/B 卷帘对比 |

## 压制工作台界面预览

<table>
  <tr>
    <td><img src="./docs/assets/flowencode-auto-encode.png" alt="FlowEncode Av1an 目标画质自动压制" /></td>
    <td><img src="./docs/assets/flowencode-dashboard.png" alt="FlowEncode 深色模式主工作台" /></td>
  </tr>
  <tr>
    <td align="center"><strong>Av1an 目标画质自动压制</strong><br/>VMAF / SSIMULACRA2 / XPSNR / Butteraugli + P5/P95 弱帧探测与 CRF 范围</td>
    <td align="center"><strong>原生 WinUI 3 统一工作台</strong><br/>深浅主题自适应、统一并发队列、模板库与环境依赖引导</td>
  </tr>
</table>

## 功能模块一览

| 模块 | 核心能力 |
| --- | --- |
| **视频压制** | 支持 `x264`、`x265`、`SVT-AV1`，支持导入 HDR10 元数据、模板化输出命名（`{name}`、`{res}`、`{hdr}`、`{bitdepth}`、`{encoder}`、`{quality}`）、压制前硬约束与风险预检、实时命令预览及一键转入 VSScope。 |
| **自动压制 (Av1an)** | 按目标画质自动搜索最优量化参数，支持 `P5 / P95` 弱帧探测与 `--qp-range` 上下界；日志汇总未达标片段起始帧，配合 `FFVship` GPU 抽检一键跳入 VSScope 核对最差帧。 |
| **脚本编辑与对比 (VSScope)** | 独立 Rust + Vulkan 1.3+ 工作台，涵盖 HDR10/DV 预览、多模式 GPU A/B 对比、Auto-Align、PSNR/SSIM/CAMBI、36 帧自动诊断、Scening、离线 HTML/`slow.pics` 导出及 `F9` 一键回传压制。 |
| **音频转码** | 支持转码为 `FLAC`、`AC-3`、`DDP`、`AC-4`、`AAC`、`TrueHD`、`Opus` 或单独测响度；搭配 `deew ≥5.7.3` + `harletty ≥0.9.0` + 自备授权 `DEE` 支持 DTS:X / Auro-3D 转 Atmos 与 AC-4 IMS。 |
| **蓝光 / MKV 解复用** | 扫描蓝光 BDMV 目录（`DGDemux` / `eac3to`）或 MKV 目录（`eac3to`），可视化勾选播放列表、视频、音轨、字幕与章节导出。 |
| **队列、模板与环境** | 统一批量队列与完成后动作、音频/解复用独立并发计数、`.profile` 压制模板复用、全套公开工具链一键安装更新与一键写入系统 `PATH`。 |

## 支持的工具链

| 分类 | 支持组件 | 获取方式 |
| --- | --- | --- |
| **视频编码器** | `x264`、`x265`（8+10-bit multilib）、`SVT-AV1` | 应用内一键安装 / 更新 |
| **目标画质自动压制** | `Av1an`；默认 VMAF 需 `FFmpeg (libvmaf)` | 应用内一键安装 / 更新 |
| **脚本 IDE 与 Vulkan 预览** | **[VSScope](https://github.com/frankie1024/VSScope)**（内置 Rust `VSCore` 与 Vulkan 1.3+ 渲染管线） | 应用内一键安装 / 更新 |
| **画质指标与 GPU 质检** | `VMAF`、`SSIMULACRA2`、`XPSNR` / `XPSNR-Weighted`、`Butteraugli-INF` / `Butteraugli-3`、`Vship` / `FFVship`（`SSIMULACRA2` / `Butteraugli-INF` / `CVVDP`）、`CAMBI`（VSScope 内置） | `Vship` / `FFVship` 手动导入 |
| **脚本运行环境** | `Python 3.13+ x64`（推荐 3.14）、`VapourSynth R82`（含 `numpy`）、`vsjetpack[full]`、`awsmfunc`（附带 `vapoursynth-fillborders` 与 `vsfpng`） | 应用内一键安装 / 更新 |
| **输入桥接与媒体管线** | `FFmpeg`、`FFprobe`、`VSPipe`、`Avs2PipeMod` | `FFmpeg` 一键安装；`Avs2PipeMod` 手动导入 |
| **蓝光 / MKV 解复用** | `DGDemux`、`eac3to` | 手动获取后在设置导入 |
| **音频转码** | `FFmpeg`、`eac3to`、`deew`（含 `truehdd` / `harletty` / `dee_shim`）、`opusenc`、自备授权 `Dolby Encoding Engine (DEE)` | `deew` 辅助组件可在设置内一键下载 |

## 安装与运行要求

### 下载发布包

- **安装版（推荐）**：`FlowEncode_Setup_v<version>.exe` — 向导自动检查前置运行库，并在覆盖升级旧版时自动清理遗留文件。
- **便携版**：`FlowEncode_Portable_v<version>.zip` — 解压到**新文件夹**运行 `FlowEncode.exe`（升级时不要直接覆盖旧目录，以免残留旧文件）。
- **哈希校验**：`FlowEncode_Setup_v<version>.exe.sha256` 与 `SHA256SUMS.txt`。

### 系统与运行前置依赖

需要 **Windows 10 1809 或 Windows 11（64 位 x64）**，不再需要 WebView2 Runtime。安装器会自动检测以下组件并在缺少时引导安装：

| 依赖 | 用途 |
| --- | --- |
| Microsoft Visual C++ Redistributable x64 | 原生组件与桌面界面所需的 C++ 运行库。 |
| Windows App Runtime 2.7.2 x64 | WinUI 3 应用框架运行时。 |

### deew / DEE 版本说明

使用 deew 需 `deew ≥5.7.3`（推荐 [deew 5.9.2](https://github.com/pcrlnd/deew/releases/tag/5.9.2)）和自备授权 `DEE ≥6.7.0`。可在设置的 deew 项点击 **下载其他组件** 安装或更新 `truehdd`（`deew ≥5.9.0` 需 `≥0.8.0`，`5.8.x` 需 `≥0.7.1`）、`harletty`（DTS:X / Auro-3D 需 `≥0.9.0`）和 `dee_shim`（`≥0.5.0`）。升级 deew 时保留同目录 `config.toml` 和 DEE 目录即可。如需继续使用 `deew 3.x` / `DEE 5.2.1`，请使用 [2.0.3 兼容维护版](https://github.com/frankie1024/FlowEncode/releases/tag/v2.0.3)。

## 常见问题

<details>
<summary><strong>FlowEncode 和 HandBrake / StaxRip 有什么区别？</strong></summary>

- 相比 **HandBrake**：FlowEncode 面向中高级压制流程，直接对接最新 `x264` / `x265` / `SVT-AV1` 独立二进制、`Av1an` 目标画质编码、`VapourSynth` 滤镜脚本、蓝光解复用和专业杜比/无损音频管线，同时支持完整命令行参数与自定义 `.profile`。
- 相比 **StaxRip**：采用现代原生 WinUI 3 界面，内置一站式环境引导与 SHA256 自动更新、GPU 质检（`FFVship`）、压制前硬约束防呆预检，以及脱胎于本项目、基于 Rust + Vulkan 1.3+ 的零拷贝 HDR 预览对比工作台 **VSScope**（支持 `slow.pics`、CAMBI 色带扫描与 36 帧自动诊断）。

</details>

<details>
<summary><strong>升级到 v3.8.0 后，没有提前装 VSScope 怎么办？</strong></summary>

直接点击 FlowEncode 侧边栏或工作台的 **VSScope**，弹窗中点击 **「立即安装 VSScope」** 即可自动从 GitHub Releases 下载校验并拉起；如果本机已有 VSScope，会自动识别复用。v3.7.0 之前保存的自定义 VS 脚本模板和滤镜片段保存在 `%LocalAppData%\FlowEncode\data\vapoursynth-user-library.json`，VSScope `v0.1.1+` 首次启动时会自动迁移导入。

</details>

<details>
<summary><strong>如何在终端直接使用 FlowEncode 安装的工具？</strong></summary>

在「设置 → 常规」选好工作目录后，进入「设置 → 环境与依赖」点击 **「写入系统 PATH」** 并通过管理员授权，重开终端即可直接调用 `ffmpeg`、`x264`、`x265`、`SvtAv1EncApp`、`av1an`、`vspipe` 等命令行工具。

</details>

## 本地数据与隐私

所有媒体探测、解复用、编码和音频转码均在本地完成，FlowEncode 不会上传你的任何视频、音频或脚本（仅在 VSScope 对比篮中手动确认上传 `slow.pics` 时发送所选帧）。应用状态保存在 `%LocalAppData%\FlowEncode\data`，自定义 `.profile` 模板与下载的工具链保存在你指定的工作目录中。

## 开发与构建

本地构建、测试与提交规范见 [CONTRIBUTING.md](./CONTRIBUTING.md)，构建、版本同步与打包脚本位于 [scripts/](./scripts/)。

## 反馈与许可

- 讨论与模板分享：[GitHub Discussions](https://github.com/frankie1024/FlowEncode/discussions)
- 问题反馈与功能建议：[GitHub Issues](https://github.com/frankie1024/FlowEncode/issues)
- 全部版本下载：[GitHub Releases](https://github.com/frankie1024/FlowEncode/releases)
- 伴侣项目（脚本 IDE 与 Vulkan HDR 预览）：[VSScope](https://github.com/frankie1024/VSScope)
- 项目官网：[GitHub Pages](https://frankie1024.github.io/FlowEncode/)

本仓库源码采用 `GNU General Public License v3.0`（`GPL-3.0-only`），完整文本见 [LICENSE](./LICENSE)。
应用调用或协作的第三方工具、运行时、插件与依赖包各自遵循原许可证，说明见 [THIRD_PARTY_LICENSES.md](./docs/THIRD_PARTY_LICENSES.md)。

---

<p align="center">如果 FlowEncode 与 VSScope 对你的压制或影音归档工作流有帮助，欢迎点一颗 ⭐ <strong>Star</strong> 支持项目持续迭代！</p>
