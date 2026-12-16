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

- 按 `C` 在**卷帘、左右并排、差异图和闪烁**模式间切换，拖动分割线即时核对滤镜前后或成片与原片差异；顶部同步显示双路帧号、色彩格式、位深与帧类型。
- 支持自动帧对齐、裁切遮罩叠加，以及按 `F` / `Shift+F` 切换平面与诊断滤镜。
- 按 `B` 收藏当前帧到对比篮，也可按亮度和 I / P / B 帧类型批量抽帧，导出离线 HTML / PNG，或确认后上传至 slow.pics。

### 内置 VapourSynth 编辑器与滤镜链调试

![FlowEncode VapourSynth 编辑器与滤镜链节点预览](./docs/assets/flowencode-vs-editor.png)

- 多标签编辑 `.vpy` / `.py` 脚本，支持插件与函数浏览器、链式补全、诊断修复和保存时自动重载预览；拖入视频即可生成草稿。
- 顶部自动解析滤镜链变量节点，按 `Shift+F5` 直接预览光标所在节点，不用反复修改 `set_output`。
- 内置黑边、脏边、色带、锯齿、隔行自动检测与蓝光 `.mpls` 接缝检查；按 `F9` 转入压制时可一键关闭取样、A/B 对比和编辑器添加的 FrameInfo。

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
| 视频压制 | 用 `x264`、`x265` 或 `SVT-AV1` 编码，导入 HDR 参数，预览并复制命令。 |
| 自动压制 | 用 `Av1an` 按目标画质压制，质量指标随所用后端而定。 |
| 音频转码 | 转为 FLAC、AC3、DDP、AC4、AAC、TrueHD 或 Opus，也可以只测响度。配合 `deew ≥5.7.3` 和 `harletty ≥0.9.0` 可将 DTS:X 和 Auro-3D 音轨转为 Atmos 或 AC4 IMS。 |
| 蓝光 / MKV 解复用 | 从蓝光目录或包含 `.mkv` 的目录提取视频、音频、字幕和章节。 |
| VapourSynth | 多标签编辑 `.vpy` 和 `.py` 脚本，支持补全、诊断、滤镜管线节点预览和自动画面检测。预览可并排、卷帘、差值或闪烁对比，支持自动对齐、裁切叠加和批量导出对比帧。 |
| 队列与模板 | 批量管理任务，查看实时进度和日志，复用 `.profile` 压制参数模板、VS 脚本模板和个人滤镜片段。 |
| 环境与设置 | 检查工具、安装支持的组件、导入已有工具，并设置工作目录、语言和主题。 |

## 常见工作流

- **开始压制或转码**。把视频、音频或脚本拖入主窗口，选择输出位置和参数，再运行或加入队列。
- **自动压制**。先用一段有暗场、运动和细纹理的素材试压。切换画质指标时，程序会记住本次运行中各指标的目标值。不同指标的分数不能直接换算，Butteraugli 的分数越低越好。
- **检查容易压坏的片段**。在「高级探测」中选「较差帧（P5 / P95）」，按每段的第 5 百分位评分，Butteraugli 用第 95 百分位。需要控制 CRF 时填写搜索范围，例如 `16-28`。范围太窄可能达不到目标。后端提供试压记录时，日志会列出最多 3 个偏差最大的未达标片段，建议从标出的起始帧对照原片检查。试压分数仅供参考，成片画质可能有差异。
- **提取轨道和章节**。打开蓝光目录可选 `DGDemux` 或 `eac3to`。打开包含 `.mkv` 文件的目录，使用 `eac3to`。
- **检查压制效果**。把两个视频或脚本拖入主窗口开始对比。预览中可用 `F` / `Shift+F` 切换滤镜，按 `B` 收藏当前帧，也可以在对比篮中按亮度和 I / P / B 帧类型抽帧，再导出离线 HTML 或 PNG。
- **安排并发任务**。默认所有任务共用并发上限。在「设置 → 行为」开启「音频和蓝光解复用单独计数」后，音频转码和蓝光解复用各可额外运行一个任务。Av1an 并行编码期间，其他视频编码和自动压制任务都会等待。

## 支持的工具链

| 类型 | 组件 |
| --- | --- |
| 视频编码器 | `x264`、`x265`、`SVT-AV1` |
| 自动压制 | `Av1an`、`FFmpeg` 和 `FFprobe`。默认用 VMAF，需要 FFmpeg 支持 `libvmaf`。 |
| 质量指标与抽检 | `VMAF`、`SSIMULACRA2`、`XPSNR` / `XPSNR-Weighted`、`Butteraugli-INF` / `Butteraugli-3`（取决于当前 `Av1an` 后端能力），支持 `Vship` / `FFVship` GPU 成片抽检（`SSIMULACRA2`、`Butteraugli (INF)`、`CVVDP`） |
| 蓝光 / MKV 解复用 | `DGDemux`、`eac3to` |
| 音频处理 | `eac3to`、`deew`、`opusenc` / `Opus Encoder`、`FFmpeg`；DDP、AC4、TrueHD、DEE AAC 等任务需要用户自备授权 `Dolby Encoding Engine` / `DEE` |
| 媒体探测与管线 | `FFmpeg`、`FFprobe` |
| 脚本环境 | `Python 3.14 x64`（推荐，最低 3.13 x64）、`VapourSynth R82`（含 `numpy`）、`vsjetpack[full]`、`awsmfunc`、可选 `Python LSP`（`jedi-language-server`） |
| 输入桥接 | `VSPipe`、`Avs2PipeMod` |

可在应用内安装或更新 `Python`、`VapourSynth`、`vsjetpack[full]`、`awsmfunc`、`Python LSP`、`FFmpeg` 和视频编码器。`Av1an` 有兼容安装包时也可直接安装。`Avs2PipeMod`、`DGDemux`、`eac3to`、`deew`、`DEE` 和 `opusenc` 需自行获取，可在设置中导入已有工具。

VS 编辑器内置的滤镜模板使用 CPU 后端，无需另下载模型。安装 `awsmfunc` 时，设置引导会同时安装补边插件 `vapoursynth-fillborders` 和 PNG 导出插件 `vsfpng`。

## 安装与运行要求

### 获取发布包

- **安装包** `FlowEncode_Setup_v<version>.exe`，按向导安装。
- **便携包** `FlowEncode_Portable_v<version>.zip`，请解压到新文件夹，再打开 `FlowEncode.exe`。升级时直接覆盖旧目录会留下旧版文件。
- **校验文件** `FlowEncode_Setup_v<version>.exe.sha256` 和 `SHA256SUMS.txt`，用来核对下载文件的 SHA256。

使用 deew 转码需要 `deew ≥5.7.3`（推荐 [deew 5.9.2](https://github.com/pcrlnd/deew/releases/tag/5.9.2)）和用户自备的授权 `DEE ≥6.7.0`。在设置的 deew 卡片中点击 **下载其他组件**，可以安装或更新 `truehdd`、`harletty` 和 `dee_shim`。使用 `deew ≥5.9.0` 解码 TrueHD Atmos 需要 `truehdd ≥0.8.0`（`deew 5.8.0` 需 `≥0.7.1`），DTS:X 和 Auro-3D 转码需要 `harletty ≥0.9.0`，使用 `dee_shim` 的任务需要 0.5.0 或更新版本。升级 deew 时保留与 `deew.exe` 同目录的 `config.toml` 和 DEE 目录即可。旧版配置会在首次转码时由 deew 自动迁移并备份。

如需继续使用 `deew 3.x` / `DEE 5.2.1`，请选择 [2.0.3 兼容维护版](https://github.com/frankie1024/FlowEncode/releases/tag/v2.0.3)。

### 运行前置依赖

需要 x64 版 Windows 10 1809 或更新版本。安装器会检查以下组件，缺少时会提示安装。

| 依赖 | 用途 |
| --- | --- |
| Microsoft Visual C++ Redistributable x64 | 启动桌面应用。 |
| Windows App Runtime 2.7.2 x64 | 启动桌面应用。 |
| Microsoft Edge WebView2 Runtime | 打开内置 VapourSynth 编辑器。 |

### 工作目录与系统 PATH

在设置中选择工作目录，用来存放下载文件、工具、编码器和模板。如需在终端直接运行这些工具，进入「设置 → 环境与依赖」，点击「写入系统 PATH」，完成管理员授权后重新打开终端。

## 本地数据与隐私

源文件和输出文件默认在本机处理。只有在对比篮中确认上传时，FlowEncode 才会将所选画面发送到 slow.pics。应用数据保存在 `%LocalAppData%\FlowEncode\data`，自定义 `.profile` 模板保存在工作目录的 `Templates` 文件夹。

## 开发与构建

开发者资料见 [参与贡献](./CONTRIBUTING.md)、[仓库脚本](./scripts/)、[工具链清单](./docs/TOOLS.md) 和 [发布约定](./.github/RELEASING.md)。

## 反馈与许可

- 讨论与模板分享：[GitHub Discussions](https://github.com/frankie1024/FlowEncode/discussions)
- 问题反馈：[GitHub Issues](https://github.com/frankie1024/FlowEncode/issues)
- 版本下载：[GitHub Releases](https://github.com/frankie1024/FlowEncode/releases)
- 项目官网：[GitHub Pages](https://frankie1024.github.io/FlowEncode/)

本仓库源码采用 `GNU General Public License v3.0`（`GPL-3.0-only`），完整文本见 [LICENSE](./LICENSE)。

应用调用或协作的第三方工具、运行时、插件与依赖包各自遵循原许可证，说明见 [THIRD_PARTY_LICENSES.md](./docs/THIRD_PARTY_LICENSES.md)。
