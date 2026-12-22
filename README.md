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
    <img alt="Version" src="https://img.shields.io/badge/version-3.6.0-167a7f">
    <img alt="License" src="https://img.shields.io/badge/license-GPL--3.0--only-blue">
  </p>
</div>

---

在 Windows x64 上用 FlowEncode 压制视频、转码音频、提取蓝光或 MKV 轨道，也可以编辑 VapourSynth 脚本并对比预览。常用参数可以保存为模板，多个任务可以加入同一队列。

在 [GitHub Releases](https://github.com/frankie1024/FlowEncode/releases) 下载安装包或便携 ZIP。第一次打开时，按应用内引导配置所需工具。

![FlowEncode VapourSynth 卷帘对比预览](./docs/assets/flowencode-vs-compare.png)

## 目录

- [VapourSynth 编辑器与画质对比](#vapoursynth-编辑器与画质对比)
- [功能概览](#功能概览)
- [常见工作流](#常见工作流)
- [支持的工具链](#支持的工具链)
- [安装与运行要求](#安装与运行要求)
- [本地数据与隐私](#本地数据与隐私)
- [开发与构建](#开发与构建)
- [反馈与许可](#反馈与许可)

## VapourSynth 编辑器与画质对比

### 实时多模式 A/B 对比与对比篮

![FlowEncode 卷帘、左右并排与差异图实时对比演示](./docs/assets/flowencode-vs-compare-demo.gif)

- 按 `C` 在卷帘、左右并排、差异图和闪烁模式间切换，拖动分割线核对滤镜前后或成片与原片差异；顶部同步显示双路帧号、色彩格式、位深和帧类型。
- 支持自动帧对齐、裁切遮罩叠加，以及按 `F` / `Shift+F` 切换平面与诊断滤镜。
- 按 `B` 收藏当前帧到对比篮，也可按亮度和 I / P / B 帧类型批量抽帧，导出离线 HTML / PNG，或确认后上传至 slow.pics。

### 内置 VapourSynth 编辑器与滤镜链调试

![FlowEncode VapourSynth 编辑器与滤镜链节点预览](./docs/assets/flowencode-vs-editor.png)

- 多标签编辑 `.vpy` / `.py` 脚本，支持插件与函数浏览器、链式补全、诊断修复和保存时自动重载预览；拖入视频即可生成草稿。
- 顶部自动解析滤镜链变量节点，按 `Shift+F5` 直接预览光标所在节点，无需手动修改 `set_output`。
- 内置黑边、脏边、色带、锯齿、隔行自动检测与蓝光 `.mpls` 接缝检查；按 `F9` 转入压制时可自动关闭样片取样、A/B 对比与 FrameInfo 叠加。

### 更多界面预览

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
| 视频压制 | 用 `x264`、`x265` 或 `SVT-AV1` 压制，支持导入 HDR 元数据、自定义输出命名规则、压制前预检以及命令预览复制。 |
| 自动压制 | 用 `Av1an` 按目标画质自动搜索质量参数，支持输出命名规则与压制前预检，可用指标取决于当前 `Av1an` 版本及已安装的指标插件。 |
| 音频转码 | 转为 FLAC、AC-3、DDP、AC-4、AAC、TrueHD 或 Opus，或仅测响度；配合 `deew ≥5.7.3` 和 `harletty ≥0.9.0` 可将 DTS:X 与 Auro-3D 转为 Atmos 或 AC-4 IMS。 |
| 蓝光 / MKV 解复用 | 从蓝光目录或包含 `.mkv` 的目录提取视频、音频、字幕和章节。 |
| VapourSynth | 多标签编辑 `.vpy` / `.py` 脚本，提供 LSP 补全、滤镜链节点预览、自动画面检测、多模式 A/B 对比与批量导出。 |
| 队列与模板 | 批量管理任务、查看实时进度与日志，复用 `.profile` 压制模板、VS 脚本模板和滤镜片段。 |
| 环境与设置 | 检查并安装或导入依赖工具，配置工作目录、输出命名规则、预检规则、并发策略、语言和主题。 |

## 常见工作流

- **开始压制或转码**。把视频、音频或脚本拖入主窗口，按需在「设置 → 行为」配置输出命名规则（支持 `{name}`、`{res}`、`{hdr}`、`{bitdepth}`、`{encoder}`、`{quality}`，`{hdr}` 仅在 HDR 片源显示）和压制前预检（无问题自动隐藏，发现问题可修复或忽略继续），再直接运行或加入队列。
- **自动压制与弱帧检查**。建议先用包含暗场、运动和细纹理的短片段试压；在「高级探测」中可选「较差帧（P5 / P95）」与量化搜索范围（`--qp-range`，如 `16-28`）。压制完成后日志会列出偏差最大的未达标片段起始帧，便于结合原片复核。
- **提取轨道和章节**。打开蓝光目录可选 `DGDemux` 或 `eac3to`；打开包含 `.mkv` 文件的目录，使用 `eac3to`。
- **快速对比成片**。把两个视频或脚本直接拖入主窗口即可进入 A/B 对比，随后收藏或批量抽帧导出离线 HTML / PNG。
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
| 脚本环境 | `Python 3.13+ x64`（推荐 3.14）、`VapourSynth R82`（含 `numpy`）、`vsjetpack[full]`、`awsmfunc`、可选 `Python LSP`（`jedi-language-server`） |
| 输入桥接 | `VSPipe`、`Avs2PipeMod` |

可在应用内自动安装或更新 `Python`、`VapourSynth`、`vsjetpack[full]`、`awsmfunc`、`Python LSP`、`FFmpeg`、`Av1an` 和视频编码器；`Avs2PipeMod`、`DGDemux`、`eac3to`、`deew`、`DEE`、`opusenc` 及 `Vship` / `FFVship` 需自行获取后在设置中导入。安装 `awsmfunc` 时会一并安装补边插件 `vapoursynth-fillborders` 与 PNG 导出插件 `vsfpng`。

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
| Microsoft Edge WebView2 Runtime | 承载内置 VapourSynth 代码编辑器。 |

### 工作目录与系统 PATH

在设置中选择工作目录，用来存放下载文件、工具、编码器和模板。如需在终端直接运行这些工具，进入「设置 → 环境与依赖」，点击「写入系统 PATH」，完成管理员授权后重新打开终端。

## 本地数据与隐私

所有媒体处理均在本地执行。只有在对比篮中确认上传时，FlowEncode 才会将所选画面发送到 slow.pics。应用数据保存在 `%LocalAppData%\FlowEncode\data`，自定义 `.profile` 模板保存在工作目录的 `Templates` 文件夹。

## 开发与构建

本地构建、测试与提交说明见 [CONTRIBUTING.md](./CONTRIBUTING.md)，构建和测试脚本位于 [scripts/](./scripts/)。

## 反馈与许可

- 讨论与模板分享：[GitHub Discussions](https://github.com/frankie1024/FlowEncode/discussions)
- 问题反馈：[GitHub Issues](https://github.com/frankie1024/FlowEncode/issues)
- 版本下载：[GitHub Releases](https://github.com/frankie1024/FlowEncode/releases)
- 项目官网：[GitHub Pages](https://frankie1024.github.io/FlowEncode/)

本仓库源码采用 `GNU General Public License v3.0`（`GPL-3.0-only`），完整文本见 [LICENSE](./LICENSE)。

应用调用或协作的第三方工具、运行时、插件与依赖包各自遵循原许可证，说明见 [THIRD_PARTY_LICENSES.md](./docs/THIRD_PARTY_LICENSES.md)。
