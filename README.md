<div align="center">
  <img src="./docs/assets/flowencode-hammer.png" alt="FlowEncode" width="96" height="96">

  <h1>FlowEncode</h1>

  <p><strong>一站式 Windows x64 视频压制、目标画质自动编码、音频转码与蓝光解复用桌面前端</strong></p>
  <p>原生 WinUI 3 · <code>x264</code> / <code>x265</code> / <code>SVT-AV1</code> / <code>Av1an</code> · <code>Dolby Atmos</code> / <code>FLAC</code> / <code>Opus</code> · 与 <a href="https://github.com/frankie1024/VSScope"><strong>VSScope</strong></a> 双向联动</p>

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
    <a href="https://github.com/frankie1024/VSScope"><img alt="Companion VSScope" src="https://img.shields.io/badge/companion-VSScope-6366f1"></a>
    <a href="./LICENSE"><img alt="License" src="https://img.shields.io/badge/license-GPL--3.0--only-blue"></a>
  </p>
</div>

---

**FlowEncode** 是面向 **BDRip、动画重制、个人影音归档与画质研究** 打造的 Windows x64 现代桌面压制工作台。它用清晰的原生 WinUI 3 界面整合命令行编码器、Av1an 目标画质搜索、蓝光/MKV 轨道提取、杜比/无损音频转码与 VapourSynth 流程，既保留命令行级参数控制，又通过一键环境引导和压制前预检省去繁琐踩坑。

<p align="center">
  <img src="./docs/assets/flowencode-dashboard.png" alt="FlowEncode 深色工作台" />
</p>

## 为什么选择 FlowEncode？

- **一键配齐整套工具链，告别手搓环境**：首次启动按引导直接下载并 SHA256 校验安装 `Python 3.14`、`VapourSynth R82`、`vsjetpack[full]`、`awsmfunc`、`FFmpeg`、`Av1an`、`x264`、`x265`、`SVT-AV1` 与独立工作台 `VSScope`，还可一键写入系统 `PATH`。
- **真·目标画质自动压制 + GPU 质检定位**：深度集成 `Av1an`，支持 `VMAF`、`SSIMULACRA2`、`XPSNR`、`Butteraugli` 目标质量搜索、`P5 / P95` 弱帧探测与 `--qp-range` 限制；压完后可用 `Vship / FFVship` 做 GPU 成片抽检，**点击最差帧一键跳转 VSScope 逐帧 A/B 对比**。
- **压制前硬约束阻断与智能预检，上线前防翻车**：保留完整自定义参数能力，同时自动拦截必错组合（如 RGB 进 Y4M、SVT-AV1 位深/色度不匹配、参数冲突），并在启动前提示风险项（HDR/SDR 色彩标记错配、`.vpy` 残留调试开关、多 `set_output`），支持一键修复。
- **蓝光解复用 + 全能音频转码一站打通**：内置 `DGDemux` / `eac3to` 蓝光与 MKV 提取；音频支持 `FLAC`、`Opus`、`AC-3`、`DDP`、`AC-4`、`TrueHD`、AAC 与响度测量，配合 `deew ≥5.7.3`、`harletty ≥0.9.0` 及自备授权 `DEE` 可将 **DTS:X / Auro-3D 转为 Atmos 或 AC-4 IMS**。
- **轻量化原生架构 + 独立 VSScope 双向联动**：不捆绑 WebView2 / Chromium，压制前端轻量稳定；脚本编辑、Vulkan 零拷贝预览与 A/B 对比交由独立项目 **[VSScope](https://github.com/frankie1024/VSScope)** 承接，按 `F9` 一键送回压制，崩溃互不影响。

## 3 步快速上手

1. **下载安装**：前往 [GitHub Releases](https://github.com/frankie1024/FlowEncode/releases/latest) 下载 `FlowEncode_Setup_v*.exe`（或便携包 `FlowEncode_Portable_v*.zip`）。
2. **一键配环境**：首次启动打开应用内引导，按需勾选并一键安装 Python、VapourSynth、FFmpeg、编码器与 **VSScope**（已有工具也可直接自动识别或手动定位）。
3. **拖入即压**：把视频、音频、`.vpy` / `.avs` 脚本或蓝光目录拖入主窗口，选择 `.profile` 模板直接运行或加入队列；拖入**两个视频/脚本**直接唤起 VSScope 进入 A/B 对比。

## 目录

- [界面预览与核心亮点](#界面预览与核心亮点)
- [FlowEncode × VSScope 双向工作流](#flowencode--vsscope-双向工作流)
- [功能模块一览](#功能模块一览)
- [支持的工具链](#支持的工具链)
- [安装与运行要求](#安装与运行要求)
- [常见问题](#常见问题)
- [本地数据与隐私](#本地数据与隐私)
- [开发与构建](#开发与构建)
- [反馈与许可](#反馈与许可)

## 界面预览与核心亮点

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

## FlowEncode × VSScope 双向工作流

自 `v3.8.0` 起，VapourSynth 脚本编辑、Vulkan 实时预览、A/B 多模式对比与对比篮导出由独立项目 **[VSScope](https://github.com/frankie1024/VSScope)** 承载，双方通过本地命名管道紧密协作：

| 方向 | 触发方式 | 实际体验 |
| --- | --- | --- |
| **一键安装 / 更新** | 首次点击 VSScope 或「设置 → 环境与依赖」 | 自动从 `frankie1024/VSScope` Releases 下载、SHA256 校验安装并直接拉起，无需手动找包解压 |
| **FlowEncode → VSScope** | 侧边栏、工作台、压制页「在 VSScope 中编辑」、任务队列「对比原片」、FFVship「查看最差帧」 | 自动复用已运行的 VSScope 实例，同步当前深浅主题并直达目标帧 |
| **VSScope → FlowEncode** | 在 VSScope 编辑器中按 `F9` | 通过预检后自动送回 FlowEncode 视频压制页并切至前台；未保存或自动修复的脚本也会保留原工作目录 |
| **双文件极速对比** | 直接拖入两个视频或脚本到 FlowEncode 主窗口 | 立即拉起 VSScope 进入卷帘 / 并排 / 差异图 A/B 对比 |

## 功能模块一览

| 模块 | 核心能力 |
| --- | --- |
| **视频压制** | 支持 `x264`、`x265`、`SVT-AV1`，支持导入 HDR10 元数据、模板化输出命名（`{name}`、`{res}`、`{hdr}`、`{bitdepth}`、`{encoder}`、`{quality}`）、压制前预检、实时命令预览与一键转入 VSScope 编辑。 |
| **自动压制 (Av1an)** | 按目标画质自动搜索最优量化参数，支持 `P5 / P95` 弱帧探测与 `--qp-range` 上下界；日志汇总未达标片段起始帧，配合 `FFVship` GPU 抽检一键跳最差帧对比。 |
| **音频转码** | 支持转码为 `FLAC`、`AC-3`、`DDP`、`AC-4`、`AAC`、`TrueHD`、`Opus` 或单独测响度；搭配 `deew ≥5.7.3` + `harletty ≥0.9.0` + 自备授权 `DEE` 支持 DTS:X / Auro-3D 转 Atmos 与 AC-4 IMS。 |
| **蓝光 / MKV 解复用** | 扫描蓝光 BDMV 目录（`DGDemux` / `eac3to`）或 MKV 目录（`eac3to`），可视化勾选播放列表、视频、音轨、字幕与章节导出。 |
| **队列与模板库** | 统一批量队列管理、实时进度/预计剩余时间与完整日志、任务完成后自动关机/休眠/提醒；支持「音频与解复用独立并发计数」与 `.profile` 压制模板复用。 |
| **环境与依赖** | 一键安装、更新、卸载公开工具链，手动导入/锁定外部工具，自动校验完整性并支持一键写入系统 `PATH`。 |

## 支持的工具链

| 分类 | 支持组件 | 获取方式 |
| --- | --- | --- |
| **视频编码器** | `x264`、`x265`（8+10-bit multilib）、`SVT-AV1` | 应用内一键安装 / 更新 |
| **目标画质自动压制** | `Av1an`；默认 VMAF 需 `FFmpeg (libvmaf)` | 应用内一键安装 / 更新 |
| **画质指标与 GPU 质检** | `VMAF`、`SSIMULACRA2`、`XPSNR` / `XPSNR-Weighted`、`Butteraugli-INF` / `Butteraugli-3`、`Vship` / `FFVship`（`SSIMULACRA2` / `Butteraugli-INF` / `CVVDP`） | `Vship` / `FFVship` 手动导入 |
| **脚本环境与工作台** | `Python 3.13+ x64`（推荐 3.14）、`VapourSynth R82`（含 `numpy`）、`vsjetpack[full]`、`awsmfunc`（附带 `vapoursynth-fillborders` 与 `vsfpng`）、**[VSScope](https://github.com/frankie1024/VSScope)** | 应用内一键安装 / 更新 |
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
- 相比 **StaxRip**：采用现代原生 WinUI 3 界面，内置一站式环境引导与 SHA256 自动更新、GPU 质检（`FFVship`）、压制前硬约束防呆预检，以及独立的 Rust + Vulkan 零拷贝预览工作台 **VSScope**。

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

所有媒体探测、解复用、编码和音频转码均在本地完成，FlowEncode 不会上传你的任何视频、音频或脚本。应用状态保存在 `%LocalAppData%\FlowEncode\data`，自定义 `.profile` 模板与下载的工具链保存在你指定的工作目录中。

## 开发与构建

本地构建、测试与提交规范见 [CONTRIBUTING.md](./CONTRIBUTING.md)，构建、版本同步与打包脚本位于 [scripts/](./scripts/)。

## 反馈与许可

- 讨论与模板分享：[GitHub Discussions](https://github.com/frankie1024/FlowEncode/discussions)
- 问题反馈与功能建议：[GitHub Issues](https://github.com/frankie1024/FlowEncode/issues)
- 全部版本下载：[GitHub Releases](https://github.com/frankie1024/FlowEncode/releases)
- 伴侣项目（脚本编辑与 Vulkan 预览）：[VSScope](https://github.com/frankie1024/VSScope)
- 项目官网：[GitHub Pages](https://frankie1024.github.io/FlowEncode/)

本仓库源码采用 `GNU General Public License v3.0`（`GPL-3.0-only`），完整文本见 [LICENSE](./LICENSE)。
应用调用或协作的第三方工具、运行时、插件与依赖包各自遵循原许可证，说明见 [THIRD_PARTY_LICENSES.md](./docs/THIRD_PARTY_LICENSES.md)。

---

<p align="center">如果 FlowEncode 对你的压制或影音归档工作流有帮助，欢迎点一颗 ⭐ <strong>Star</strong> 支持项目持续迭代！</p>
