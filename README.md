<div align="center">
  <img src="./docs/assets/flowencode-hammer.png" alt="FlowEncode" width="96" height="96">

  <h1>FlowEncode</h1>

  <p><strong>面向 Windows x64 的视频压制、音频转码与 VapourSynth 桌面前端</strong></p>

  <p>
    <a href="./README.en.md">English</a> ·
    <a href="https://frankie1024.github.io/FlowEncode/">官网</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/releases">下载</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/discussions">讨论区</a> ·
    <a href="https://github.com/frankie1024/FlowEncode/issues">问题反馈</a>
  </p>

  <p>
    <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%20x64-0078d4">
    <img alt="Version" src="https://img.shields.io/badge/version-3.8.0-167a7f">
    <img alt="License" src="https://img.shields.io/badge/license-GPL--3.0--only-blue">
  </p>
</div>

---

在 Windows x64 上用 FlowEncode 压制视频、转码音频、提取蓝光或 MKV 轨道，并与独立工作台 [VSScope](https://github.com/frankie1024/VSScope) 双向联动完成 VapourSynth 脚本编辑、Vulkan 预览和 A/B 画质对比。常用参数可以保存为模板，多个任务可以加入同一队列。

在 [GitHub Releases](https://github.com/frankie1024/FlowEncode/releases) 下载安装包或便携 ZIP。第一次打开时，按应用内引导配置所需工具。

![FlowEncode 深色工作台](./docs/assets/flowencode-dashboard.png)

## 目录

- [VSScope 双向联动与界面预览](#vsscope-双向联动与界面预览)
- [功能概览](#功能概览)
- [常见工作流](#常见工作流)
- [支持的工具链](#支持的工具链)
- [安装与运行要求](#安装与运行要求)
- [本地数据与隐私](#本地数据与隐私)
- [开发与构建](#开发与构建)
- [反馈与许可](#反馈与许可)

## VSScope 双向联动与界面预览

自 `v3.8.0` 起，VapourSynth 脚本编辑、Vulkan 实时预览、A/B 多模式对比与对比篮导出由独立项目 **[VSScope](https://github.com/frankie1024/VSScope)** 承接，FlowEncode 与 VSScope 通过本地命名管道双向协作：

- **一键拉起与复用实例**：从侧边栏、工作台、视频压制页「VSScope」按钮、任务队列「与源文件对比」或 FFVship 质检「定位最差帧对比」均可直接唤起 VSScope，自动同步深浅主题与目标帧号。
- **按 `F9` 一键送回压制**：在 VSScope 完成滤镜编写与预检后按 `F9`，脚本自动回传至 FlowEncode 视频压制页并切到前台，未保存或自动修复的脚本也会保留原工作目录。
- **主窗口双文件快比**：把两个视频或脚本拖入 FlowEncode 主窗口，直接拉起 VSScope 进入 A/B 对比模式。
- **环境页一键安装与更新**：在「设置 → 环境与依赖 → 解复用 / 其他依赖」中支持自动检测、一键安装/更新或手动定位 `VSScope.exe`；首次点击 VSScope 若尚未安装，弹窗内即可直接一键下载安装并拉起，无需再安装 WebView2 Runtime 或 Python LSP。

<table>
  <tr>
    <td><img src="./docs/assets/flowencode-auto-encode.png" alt="FlowEncode Av1an 自动压制" /></td>
    <td><img src="./docs/assets/flowencode-dashboard.png" alt="FlowEncode 深色工作台" /></td>
  </tr>
  <tr>
    <td align="center">Av1an 目标画质自动压制（支持 P5 / P95 弱帧探测与 CRF 范围）</td>
    <td align="center">统一 WinUI 3 工作台与内置工具链引导</td>
  </tr>
</table>

## 功能概览

| 模块 | 说明 |
| --- | --- |
| 视频压制 | 用 `x264`、`x265` 或 `SVT-AV1` 压制，支持导入 HDR 元数据、自定义输出命名规则、压制前预检、命令预览复制及一键在 VSScope 中编辑脚本。 |
| 自动压制 | 用 `Av1an` 按目标画质自动搜索质量参数，支持输出命名规则与压制前预检，可用指标取决于当前 `Av1an` 版本及已安装的指标插件。 |
| 音频转码 | 转为 FLAC、AC-3、DDP、AC-4、AAC、TrueHD 或 Opus，或仅测响度；配合 `deew ≥5.7.3` 和 `harletty ≥0.9.0` 可将 DTS:X 与 Auro-3D 转为 Atmos 或 AC-4 IMS。 |
| 蓝光 / MKV 解复用 | 从蓝光目录或包含 `.mkv` 的目录提取视频、音频、字幕和章节。 |
| VSScope 联动 | 与独立 [VSScope](https://github.com/frankie1024/VSScope) 双向联动，完成 `.vpy` 脚本编辑、Vulkan 预览、多模式 A/B 对比、成片核对与 `F9` 回传压制。 |
| 队列与模板 | 批量管理任务、查看实时进度与日志、一键在 VSScope 对比成片与原片，并复用 `.profile` 压制模板。 |
| 环境与设置 | 检查并安装或导入依赖工具（含 VSScope 检测与定位），配置工作目录、输出命名规则、预检规则、并发策略、语言和主题。 |

## 常见工作流

- **开始压制或转码**。把视频、音频或脚本拖入主窗口，按需在「设置 → 行为」配置输出命名规则（支持 `{name}`、`{res}`、`{hdr}`、`{bitdepth}`、`{encoder}`、`{quality}`，`{hdr}` 仅在 HDR 片源显示）和压制前预检（无问题自动隐藏，发现问题可修复或忽略继续），再直接运行或加入队列。
- **编辑脚本并送回压制**。点击侧边栏或工作台的 **VSScope** 打开脚本工作台，调试滤镜与画质后按 `F9` 自动送回 FlowEncode 视频压制页。
- **自动压制与弱帧检查**。建议先用包含暗场、运动和细纹理的短片段试压；在「高级探测」中可选「较差帧（P5 / P95）」与量化搜索范围（`--qp-range`，如 `16-28`）。压制完成后日志会列出偏差最大的未达标片段起始帧，支持用 FFVship 抽检并直接拉起 VSScope 定位最差帧。
- **提取轨道和章节**。打开蓝光目录可选 `DGDemux` 或 `eac3to`；打开包含 `.mkv` 文件的目录，使用 `eac3to`。
- **快速对比成片**。把两个视频或脚本直接拖入主窗口，或在已完成任务点击「与源文件对比」，自动拉起 VSScope 进入 A/B 对比。
- **安排并发任务**。默认所有任务共用并发上限。在「设置 → 行为」开启「音频和蓝光解复用单独计数」后，音频转码和蓝光解复用各自额外保留 1 个并发名额；Av1an 并行压制期间仍会独占视频并发。

## 支持的工具链

| 类型 | 组件 |
| --- | --- |
| 视频编码器 | `x264`、`x265`、`SVT-AV1` |
| 自动压制 | `Av1an`；默认 VMAF 指标需要 `FFmpeg` 支持 `libvmaf` |
| 质量指标与抽检 | `VMAF`、`SSIMULACRA2`、`XPSNR` / `XPSNR-Weighted`、`Butteraugli-INF` / `Butteraugli-3`（取决于当前 `Av1an` 版本及指标插件），支持 `Vship` / `FFVship` GPU 成片抽检（`SSIMULACRA2`、`Butteraugli-INF`、`CVVDP`） |
| 蓝光 / MKV 解复用 | `DGDemux`、`eac3to` |
| 音频转码 | `eac3to`、`deew`、`opusenc`、`FFmpeg`；DD (AC-3)、DDP、AC-4、TrueHD、DEE AAC 等任务需要用户自备授权 `Dolby Encoding Engine (DEE)` |
| 媒体探测与管线 | `FFmpeg`、`FFprobe` |
| 脚本环境与联动 | `Python 3.13+ x64`（推荐 3.14）、`VapourSynth R82`（含 `numpy`）、`vsjetpack[full]`、`awsmfunc`、独立工作台 [VSScope](https://github.com/frankie1024/VSScope) |
| 输入桥接 | `VSPipe`、`Avs2PipeMod` |

可在应用内自动安装或更新 `Python`、`VapourSynth`、`vsjetpack[full]`、`awsmfunc`、`VSScope`、`FFmpeg`、`Av1an` 和视频编码器；`Avs2PipeMod`、`DGDemux`、`eac3to`、`deew`、`DEE`、`opusenc` 及 `Vship` / `FFVship` 需自行获取后在设置中导入。安装 `awsmfunc` 时会一并安装补边插件 `vapoursynth-fillborders` 与 PNG 导出插件 `vsfpng`。

## 安装与运行要求

### 获取发布包

- **安装包** `FlowEncode_Setup_v<version>.exe`，按向导安装。
- **便携包** `FlowEncode_Portable_v<version>.zip`，请解压到新文件夹，再运行 `FlowEncode.exe`。升级时直接覆盖旧目录会留下旧版文件。
- **校验文件** `FlowEncode_Setup_v<version>.exe.sha256` 和 `SHA256SUMS.txt`，用来核对下载文件的 SHA256。

使用 deew 需 `deew ≥5.7.3`（推荐 [deew 5.9.2](https://github.com/pcrlnd/deew/releases/tag/5.9.2)）和自备授权 `DEE ≥6.7.0`。可在设置的 deew 项点击 **下载其他组件** 安装或更新 `truehdd`、`harletty` 和 `dee_shim`（`deew ≥5.9.0` 需 `truehdd ≥0.8.0`，`deew 5.8.x` 需 `≥0.7.1`；DTS:X / Auro-3D 需 `harletty ≥0.9.0`；`dee_shim` 需 `≥0.5.0`）。升级 deew 时保留同目录的 `config.toml` 和 DEE 目录即可。

如需继续使用 `deew 3.x` / `DEE 5.2.1`，请选择 [2.0.3 兼容维护版](https://github.com/frankie1024/FlowEncode/releases/tag/v2.0.3)。

### 运行前置依赖

需要 x64 版 Windows 10 1809 或更新版本。安装器会检查以下组件，缺少时会提示安装。

| 依赖 | 用途 |
| --- | --- |
| Microsoft Visual C++ Redistributable x64 | 提供原生组件与桌面界面所需的 C++ 运行库。 |
| Windows App Runtime 2.7.2 x64 | 提供 WinUI 3 应用框架运行时。 |

### 工作目录与系统 PATH

在设置中选择工作目录，用来存放下载文件、工具、编码器和模板。如需在终端直接运行这些工具，进入「设置 → 环境与依赖」，点击「写入系统 PATH」，完成管理员授权后重新打开终端。

## 本地数据与隐私

所有媒体处理均在本地执行，FlowEncode 不会上传你的媒体文件或脚本。应用数据保存在 `%LocalAppData%\FlowEncode\data`，自定义 `.profile` 模板保存在工作目录的 `Templates` 文件夹。

## 开发与构建

本地构建、测试与提交说明见 [CONTRIBUTING.md](./CONTRIBUTING.md)，构建和测试脚本位于 [scripts/](./scripts/)。

## 反馈与许可

- 讨论与模板分享：[GitHub Discussions](https://github.com/frankie1024/FlowEncode/discussions)
- 问题反馈：[GitHub Issues](https://github.com/frankie1024/FlowEncode/issues)
- 版本下载：[GitHub Releases](https://github.com/frankie1024/FlowEncode/releases)
- 项目官网：[GitHub Pages](https://frankie1024.github.io/FlowEncode/)

本仓库源码采用 `GNU General Public License v3.0`（`GPL-3.0-only`），完整文本见 [LICENSE](./LICENSE)。

应用调用或协作的第三方工具、运行时、插件与依赖包各自遵循原许可证，说明见 [THIRD_PARTY_LICENSES.md](./docs/THIRD_PARTY_LICENSES.md)。
