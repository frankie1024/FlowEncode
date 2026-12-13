# FlowEncode 自动压制补强执行手册

面向接手开发、测试和验收的 agent。基线是 2026-12-12 的 `7f9afa28724427b8245d66f606c8282c7e1de200`，代码基线的父提交为 `4e72d87`。本手册跟踪自动压制模块，后续变更以仓库当前代码为准。

## 1. 接手后从哪里开始

先在仓库根目录读取 [AGENTS.md](../AGENTS.md)，执行下列命令。若当前分支已经包含后续提交，先对照任务表核实现状，保留用户已有修改。不要重置分支或重复应用基线补丁。

```powershell
git status --short --branch
git log -5 --oneline
git merge-base --is-ancestor 7f9afa2 HEAD
git show --stat 7f9afa2
git diff 7f9afa2..HEAD -- FlowEncode README.md README.en.md
```

`merge-base` 返回 0 表示当前分支已包含基线。返回 1 时先检查是否有等价的合并或拣选提交。若本地缺少该对象，按第 2 节逐项核对功能。

**完成目标**是让用户能在开始前判断当前工具能否完成任务，理解自动压制如何选择每段 CRF，压完后找到容易损失细节的片段，并在输出异常时保住原文件。

- 先做 A0，随后依次完成 A1–A5、B1–B4 和 C1。每一项都包括代码、测试、必要的中英文文案和验收记录。已有实现通过验收时只补缺失的证据。
- P0 处理会导致错误输出、误覆盖、任务失败或错误结论的问题。P1 完成操作体验和画质复核。C1 做整体验收。第 7 节列出需要单独确定范围的扩展，不能把它们算作这一轮已承诺或已实现的功能。
- 保持现有默认值和手动选择。任何自动修正都要能在执行计划中看出来。缺插件、缺片源或缺硬件时，先完成不依赖它们的任务，记录受阻用例和恢复条件。
- 每完成一项，在第 10 节登记提交、测试与剩余问题。交接时指出第一个未完成项。不要自行推送、发版、替换系统工具，或用真实用户文件测试覆盖。

| 顺序 | 优先级 | 任务 | 前置 | 完成标志 |
| --- | --- | --- | --- | --- |
| [~] A0 | P0 | 复现基线，建立可重放样片 | 无 | 已完成 8.1 工具探测与队列复现；转入策略一精简止血后不再展开 `v0` 全量对照 |
| [–] A1 | P0（冻结） | 统一参数解析和执行计划 | A0 | 高度绑定 `v0` CLI，已冻结；见 [项目开发计划](../docs/DEVELOPMENT_PLAN.md) |
| [~] A2 | P0（已完成最小止血） | 核对后端、插件和实际运行环境 | A1 | 已落地 Condor 1.0+ 二进制识别与拦截（`127158a`）；其余 `v0` 协议细化项随策略一冻结 |
| [~] A3 | P0（已完成脚本快照） | 固定脚本输入，明确位深、色度和色彩 | A1、A2 | 已在两条自动压制 runner 接入 `VapourSynthEncodingInput.Capture`（含 `.vpy`/`.py`）并验证清理（`127158a`） |
| [x] A4 | P0（止血完成） | 校验成片，保护旧文件和取消流程 | A3 | 覆盖确认绑定冻结请求、移除预存零字节误删、落盘等待可取消，双 runner 回归通过（`127158a`） |
| [–] A5 | P0（冻结） | 补齐 FFmpeg 兼容层的自动化验证 | A2 | 属 `v0` 历史债务（Condor 1.0 已原生化），暂冻结 |
| [~] B1 | P1（已完成切换防护） | 完善目标分数与搜索控制 | A1、A2 | 已落地 `AutoCompressionTargetScoreState` 防切换指标重入写回（`127158a`）；其余随 Condor 1.0 重设计 |
| [–] B2 | P1（冻结） | 将试压日志整理成可核查的分段结果 | A1、A4 | 高度绑定 `v0` 文本 `probes.log`，后续直接基于 Condor 1.0 结构化状态实现 |
| [ ] B3 | P1（转入 Phase 3） | 从报告打开原片和成片对比 | A3、B2 | 转入 [项目开发计划](../docs/DEVELOPMENT_PLAN.md) Phase 3，对接 Condor `quality-check` |
| [–] B4 | P1（冻结） | 根据素材做抽样对照，校准提示 | B1–B3 | 避免在 `v0` 策略上重复投入，待 Condor 1.0 接入后统一验证 |
| [ ] C1 | 验收 | 全量回归、便携版检查、双语文档 | A0–B4 | 策略一已完成 x64 Release 0 警告编译与 1017/1017 全量测试；完整 R01–R18 随 Condor 1.0 节点验收 |

## 2. 已提交的功能和实际边界

以下都已包含在 `7f9afa2`。接手时先复测，尤其不要再实现一套命令拼接器或独立的输出校验器。

| 已实现 | 当前边界 |
| --- | --- |
| 按指标保存目标分数，首次使用时提供试压起点 | 保存在当前窗口的内存中。重启不持久化。不同指标的分数没有直接换算关系 |
| 支持 Auto、均值等统计方式，新增较差帧百分位和一个标准差两种选择 | 预设方向由指标决定。Auto 交给后端。不能声称 P5 总比 Auto 更保守 |
| 抽帧间隔 1–4、评分分辨率、CRF 搜索范围、试压复用编码参数 | 默认 4 次试压、间隔 1、并发数 0 表示后端决定。搜索范围留空和复用开关关闭时不传这两项 |
| 检查常见参数冲突、非法区间、分辨率和部分分块组合 | 仍有多处解析代码。尚未逐项验证所有短选项、手写统计值、不同后端版本 |
| Av1an 调用 FFmpeg 前检测输入端队列选项兼容性 | 仅 Windows 自动压制相关路径启用。适配器是 `Av1anCompat/ffmpeg.exe`，真实 FFmpeg 另行解析。未改系统 PATH |
| x264 遇到 10 位片源保留 10 位，默认 HEVC 使用 10 位，显式配置优先 | 不代表保留了所有色度、色彩或动态 HDR 数据。SVT-AV1 仍要求 10 位输入 |
| 编码成功后用 FFprobe 核对视频编码、位深和可确定的帧数 | 帧数用包数核对，估算帧数跳过。自动压制的 `VideoOutputContract.Chroma` 目前为 null。未做全片解码或成片画质评分 |
| 从 Av1an 调试日志提取试压分数，显示最多 3 段偏差最大的位置 | 依赖具体日志格式。用户指定日志参数时保留其设置，可能没有汇总。暂未接入点击跳转或成片重测 |
| 结构化后端和旧 CLI 共用构参、工具路径处理、成片校验 | 旧 CLI 兼容性仍取决于其实际参数支持情况。日志解析失败不能推翻已校验成功的产物 |

### 指标约定

表中数值是初次试压的起点。VMAF、SSIMULACRA2 的目标上限为 100。请求最小值为 0.001。当前命令和自动文件名最多保留三位小数。下表针对项目管理的 Av1an 版本，其他版本应看本机能力和实际行为。

| 指标 | 起点 | 画质更好时 | 较差帧百分位 | 一个标准差 | 依赖检查 |
| --- | ---: | --- | --- | --- | --- |
| VMAF | 95 | 升高 | P5 | 均值减 σ | FFmpeg 的 `libvmaf`，自定义模型另验 |
| SSIMULACRA2 | 80 | 升高 | P5 | 均值减 σ | VapourSynth，VSHIP 或 VSZip |
| Butteraugli-INF | 5.4 | 降低 | P95 | 均值加 σ | VapourSynth，VSHIP 或 Julek |
| Butteraugli-3 | 1.5 | 降低 | P95 | 均值加 σ | VapourSynth，VSHIP |
| XPSNR | 40 | 升高 | P5 | 均值减 σ | 间隔 1 用 FFmpeg `xpsnr`，抽帧需 VSZip R7 或更新版 |
| XPSNR-Weighted | 40 | 升高 | P5 | 均值减 σ | 同 XPSNR，指标名为 `xpsnr-weighted` |

需要 VapourSynth 评分的组合还要有可用分块方法。项目指定后端接受 `lsmash`、`ffms2`、`bestsource` 或 `dgdecnv`，对应解码插件和设备仍需可用。后端声明支持某指标，只代表它认识这个名称。

### 基线证据

- Windows x64 Release 发布构建通过，0 警告、0 错误。全量测试 997 项通过，0 跳过。此数字只描述当时的版本，后续新增测试后以新报告为准。
- 上一轮用 480×270、24 fps、72 帧的合成片段做过真实试压。x264、x265、SVT-AV1 均出片。覆盖 VMAF、SSIMULACRA2、XPSNR、XPSNR-Weighted，包含抽帧 XPSNR、x265 手动指定 8 位、x264 保留 8 位与 10 位。未覆盖三种编码器与每个指标的全部组合。
- 已复现 FFmpeg 9.1 拒绝输入前的 `-thread_queue_size 1024`，也复现过 10 位片源经 x264 输出 8 位。修复后样片读回 72 帧。测试片人工加入的暗场从帧 24 开始，部分试压报告将它列为偏差最大的片段。不同构建的切分和分数可能不同。
- 未做 Butteraugli 两条路径的真实评分、本轮 WinUI 完整交互回归、长片稳定性或真实 HDR 保真度验证。不能由短片测试推断画质、压缩率或速度全面提升。临时测试工程不属于仓库，接手后按第 8 节重建。

### 上游 Av1an 现状与路线分叉（2026-12-13 核对）

本轮已核对 `rust-av/Av1an` 上游与项目维护分支 `frankie1024/Av1an` 的提交、分支与发布状态：

| 仓库与分支 | 核对状态（截至 2026-12-13） | 对本轮自动压制补强的影响 |
| --- | --- | --- |
| `rust-av/Av1an` `v0`（原 `master`） | 停留在 `v0.6.0`（`641ce62`，2026-10-25），其后无维护提交 | `v0` 线未修复 FFmpeg 9.1 输入端 `-thread_queue_size 1024` 报错，也未新增结构化试压事件 |
| `frankie1024/Av1an` `main` | 正式版 `v0.6.0-flowencode.1`（本机 `rev 566b717`，2026-11-12）已完整合入上游 `0.6.0`；其后仅 3 个 CI/Clippy 提交至 `c617514`，无行为变更 | 当前托管基线仍是唯一同时支持 `v0` 参数与 FlowEncode 协议 1 的发行版；A5 适配层与 B2 日志解析兜底在本轮依然必需 |
| `rust-av/Av1an` `main`（Condor 1.0.0） | 2026-11-17 起切换为默认分支（`d1a318c`），持续更新至 `2026-12-07`（`e74c3e2`），重构为 `andean-condor` + `california-condor`（版本 `1.0.0`）+ `av-metrics-{vmaf,vship,fmetrics}`；尚未发布 crates.io 包或 Windows 预构建压缩包 | 可执行文件名仍为 `av1an.exe`，但改为单 JSON 配置 + 子命令（`init`/`detect-scenes`/`target-quality`/`encode`/`concatenate`/`quality-check` 等）+ TUI，**与 `v0` CLI 和协议完全不兼容**。A2 必须识别并阻断误回退；Condor 适配单列为第 7 节 D7，不混入本轮 P0/P1 |

上游 Condor 1.0 中值得本轮设计对照（但不改变本轮 `v0` 后端边界）的工程语义：

- 目标画质未命中目标区间时，选择最接近目标中点的实测量化值作为回退，但明确不宣称达标；B2 报告同样不得将未达标或缺失分块包装成全片达标。
- 上游新增了独立 `quality-check` 子命令与已校验分块 checkpoint 恢复（`519be48`），分别对应第 7 节 D2（成片独立评分）和 D4（失败段重试）的长期演进方向。

### 7f9afa2 代码基线审计缺口（施工前已核实）

按第 3 节入口逐项复核 `7f9afa2` 代码后，确认下列具体缺口须在对应步骤中关闭：

| 归属 | 核实位置 | 已确认缺口 |
| --- | --- | --- |
| A1 | `AutoCompressionParameterValidation.cs`、`LegacyAv1anCliFallbackRunner.cs`、`AutoCompressionProbeReport.cs`、`MainWindowViewModel.AutoCompression.cs` | `ReadBackendOptions` 仅拦 `-i`/`-o`，漏拦 `--input`/`--output` 及 `-y`/`--yes`/`--keep`/`-r`/`--resume`/`-p`/`--passes`；手写 `--workers`/`--probing-stat`/`--interp-method` 未校验值合法性；手写 `--probe-res` 未对 `×`/`X` 归一化；`ValidateRateControl` 未按编码器核对短参（如 x264 `-B`/`-p`）；`AddLoggingArguments` 以 `StartsWith("-l")` 粗判自定义日志；`AutoCompressionQuantizerRange` 未触发 `CanStartAutoCompression`；`Probes`/`Workers`/`ProbingRate` 在 UI 接受小数但提交前被 `Math.Round`；校验/合并/成片校验各自重复拆词 |
| A2 | `MainWindowViewModel.cs`、`StructuredAv1anRunner.cs`、`LegacyAv1anCliFallbackRunner.cs`、`FfmpegCapabilityProbe.cs`、`ProcessToolProbeService.cs` | `RefreshAutoCompressionMetricOptionsFromEnvironment` 只看 Av1an 声明的指标，未联动 FFmpeg `libvmaf`/`xpsnr` 与 VapourSynth 插件实测；`FfmpegCapabilityProbe` 未探 `libvmaf`/`xpsnr`，自动压制未调用 `ValidatePair`；`EnsureProtocolSupportsRequest` 未检查 `ProbingStatistics` 与 `InterpolationMethods`；`!IsProtocolCompatible` 时直接回退 CLI 且 `EnsureAv1anRuntimeReadyAsync` 仅看 `--version` 退出码 0，无法拦截 Condor 1.0+ 二进制；非结构化路径残留 `ScoutEnabled -> --probe-slow` 占位；`ConfigureAutoEncodeToolsAsync` 未校验非标准文件名，且抽帧 XPSNR（`ProbingRate > 1` 走 VSZip）仍会触发 FFmpeg 队列探测 |
| A3 | `StructuredAv1anRunner.cs`、`LegacyAv1anCliFallbackRunner.cs`、`VideoOutputContract.cs`、`AutoCompressionView.xaml.cs` | 自动压制两条 runner 均未接入 `VapourSynthEncodingInput.Capture`，运行中改写 `.vpy` 会导致探测/试压/编码输入不一致；`ResolveAutoCompressionPipeline` 未识别 `.py`，也未前置拦截不支持的 `.avs`；选择器复用主界面 `InputSourceSupport.PreferredPickerPattern`；`VideoOutputContract.ForAutoEncode` 固定 `Chroma = null`，未解析 `--pix-format`、`--output-csp` 与 profile 色度冲突 |
| A4 | `AutoCompressionView.xaml.cs`、`MainWindowViewModel.AutoCompression.cs`、`LegacyAv1anCliFallbackRunner.cs`、`AutoCompressionOutputFinalizer.cs`、`EncodedMediaVerifier.cs` | 存在确认与启动间的 TOCTOU：`ValidateAutoCompressionForStart` 与 `StartAutoCompressionAsync` 分别构造请求，且 `OverwriteOutput` 默认 `true`，弹窗期间表单变动或原先不存在的目标在等待期出现都会被覆盖；`CleanupPartialOutputFile` 在失败/取消时可能误删目标路径上**预先存在的零字节文件**；`WaitForStagedOutput` 使用不可取消的 `Thread.Sleep`（最长 10 秒）；`EncodedMediaVerifier.ValidateVideo` 位深正则与严格包数校验在特殊像素格式或 VFR/改帧率场景存在误判风险 |
| A5 | `Av1anFfmpegAdapter.cs`、`LegacyAv1anCliFallbackRunner.cs`、`AutoCompressionQualityTests.cs` | 仅有 `AdjustArguments` 纯函数单测，缺真实启动 `Av1anCompat/ffmpeg.exe` 的 Windows 进程集成测试（二进制管道、中文/空格/引号/尾反斜杠、防自递归、父进程取消）；`RejectsInputQueueSizeAsync` 未把缺 `lavfi` 或超时与队列不兼容明确区分；抽帧 XPSNR 走 VS 时无需触发适配 |
| B1 | `MainWindowViewModel.AutoCompression.cs`、`MainWindowViewModel.cs`、`AutoCompressionView.xaml` | 切换指标时先通知 `AutoCompressionTargetScoreMaximum` 再通知 `AutoCompressionTargetVmaf`，从 XPSNR（>100）切回 VMAF 时存在 `NumberBox` TwoWay 先夹紧并覆盖目标的风险；`AutoCompressionMetricGuidanceText` 未反映手写 `BackendArguments`；统计项文案静态显示「P5 / P95」「1 个标准差」而非当前指标方向；右侧摘要条未展示统计规则、搜索范围与参数来源 |
| B2 | `AutoCompressionProbeReport.cs`、`MainWindowViewModel.AutoCompression.cs` | `Summarize` 耦合解析与文案，且依赖相邻 3 行连续匹配，多 worker 交错写入 `probes.log` 时会丢段；未结合计划分块总数（如 `chunk_plan`/`scenes.json`），缺段时可能误报全部达标；`Attach` 写入 `result.Log` 与 ViewModel 再次 `AppendAutoCompressionLogLine` 存在重复追加路径；缺结构化分段记录和触底/停止原因诊断 |
| B3 | `AutoCompressionView.xaml`、`MainWindowViewModel.AutoCompression.cs` | 完成区仅保留打开输出目录，尚未保存已完成任务快照（源/输出/参数身份）、展示分段报告或接入现有 `VapourSynthPreviewOpenRequest` 对比跳转 |

## 3. 代码入口与调用关系

以下路径相对仓库根目录。主线为表单 → 创建请求 → 任务协调 → 后端探测及分流 → 试压与编码 → 临时文件校验 → 替换或移动 → 试压摘要。先读两条 runner 对取消、失败和清理的处理。

| 入口 | 接手时要看什么 |
| --- | --- |
| [自动压制界面](../FlowEncode/Controls/AutoCompression/AutoCompressionView.xaml) 与 [交互代码](../FlowEncode/Controls/AutoCompression/AutoCompressionView.xaml.cs) | 表单布局、紧凑模式、覆盖确认、开始与取消 |
| [表单转发](../FlowEncode/ViewModels/AutoCompressionFormViewModel.cs)、[主状态](../FlowEncode/ViewModels/MainWindowViewModel.AutoCompression.cs)、[能力与选项刷新](../FlowEncode/ViewModels/MainWindowViewModel.cs)、[双语文案](../FlowEncode/ViewModels/AppText.cs) | `CreateAutoCompressionRequest`、`BuildAutoCompressionSearchProfile`、`RefreshAutoCompressionCommandPreview`、`RefreshAutoCompressionMetricOptionsFromEnvironment` |
| [请求](../FlowEncode/FlowEncode.Domain/AutoCompressionRequest.cs)、[搜索参数](../FlowEncode/FlowEncode.Domain/AutoCompressionSearchProfile.cs)、[指标规则](../FlowEncode/FlowEncode.Domain/AutoCompressionMetricSelection.cs)、[路径规划](../FlowEncode/FlowEncode.Domain/AutoCompressionOutputPathPlanner.cs) | 保留默认行为、文件名和已有构造调用 |
| [校验入口](../FlowEncode/FlowEncode.Domain/RequestValidation.cs)、[自动压制参数校验](../FlowEncode/FlowEncode.Domain/AutoCompressionParameterValidation.cs)、[分词](../FlowEncode/FlowEncode.Domain/CommandArgumentTokenizer.cs)、[编码器选项](../FlowEncode/FlowEncode.Domain/EncoderCliParameters.cs) | UI 和程序调用均须校验。避免靠字符串包含关系判断参数 |
| [任务协调](../FlowEncode/FlowEncode.Application/TaskCoordinator.cs)、[协调包装](../FlowEncode/FlowEncode.Infrastructure/CoordinatedRunners.cs)、[执行接口](../FlowEncode/FlowEncode.Application/IAutoCompressionRunner.cs) | 并发配额、输出冲突、排队与取消 |
| [结构化执行](../FlowEncode/FlowEncode.Infrastructure/StructuredAv1anRunner.cs)、[CLI 与共享构参](../FlowEncode/FlowEncode.Infrastructure/LegacyAv1anCliFallbackRunner.cs)、[事件解析](../FlowEncode/FlowEncode.Infrastructure/JsonlEventParser.cs) | `EnsureProtocolSupportsRequest`、`BuildArgumentParts`、`ConfigureAutoEncodeToolsAsync`、`ValidateSource`、`VerifyAutoEncodeOutput` |
| [工具探测](../FlowEncode/FlowEncode.Infrastructure/ProcessToolProbeService.cs)、[能力快照](../FlowEncode/FlowEncode.Domain/Av1anCapabilitiesSnapshot.cs)、[FFmpeg 探测](../FlowEncode/FlowEncode.Infrastructure/FfmpegCapabilityProbe.cs)、[工具定位](../FlowEncode/FlowEncode.Infrastructure/ExternalToolLocator.cs) | 协议、编码器、指标、统计、插值、版本缓存与实际路径 |
| [源信息](../FlowEncode/FlowEncode.Infrastructure/SourceVideoInfoProbe.cs)、[脚本快照](../FlowEncode/FlowEncode.Infrastructure/VapourSynthEncodingInput.cs)、[并行压制参考实现](../FlowEncode/FlowEncode.Infrastructure/ParallelVideoEncodingAv1anRunner.cs)、[色彩参数](../FlowEncode/FlowEncode.Infrastructure/EncodingCommandBuilder.cs) | 只借用可共享的逻辑。不要改变普通压制、并行 CRF 或脚本编辑行为 |
| [输出约束](../FlowEncode/FlowEncode.Infrastructure/VideoOutputContract.cs)、[媒体校验](../FlowEncode/FlowEncode.Infrastructure/EncodedMediaVerifier.cs)、[临时文件](../FlowEncode/FlowEncode.Infrastructure/ExecutionOutputStaging.cs)、[输出落盘](../FlowEncode/FlowEncode.Infrastructure/AutoCompressionOutputFinalizer.cs) | 先校验再发布。基线已经移除旧的 `ParallelVideoEncodingOutputVerifier` |
| [评分兼容程序](../FlowEncode/FlowEncode.Infrastructure/Av1anFfmpegAdapter.cs)、[构建目标](../FlowEncode/FlowEncode.Infrastructure/FlowEncode.Infrastructure.csproj)、[进程管理](../FlowEncode/FlowEncode.Infrastructure/ManagedProcessExecution.cs) | `BuildAv1anFfmpegAdapter`、二进制管道、进程树、发布目录 |
| [试压分析](../FlowEncode/FlowEncode.Infrastructure/AutoCompressionProbeReport.cs)、[返回值](../FlowEncode/FlowEncode.Domain/AutoCompressionResult.cs)、[预览接口](../FlowEncode/FlowEncode.Application/IVapourSynthPreviewService.cs)、[预览窗口](../FlowEncode/VapourSynthPreviewWindow.xaml.cs) | 汇总、定位、对齐和 A/B 预览，复用已有播放器 |

## 4. P0 执行步骤

### A0　复现并保留基线

1. 运行第 8 节的环境检查，保存实际使用的工具路径、版本、`--capabilities`、`--help`、FFmpeg 滤镜和 VS 插件信息。比较用户指定、工作目录托管和 PATH 中的工具。若版本不同，先记录实际运行的是哪一份。
2. 在改动前运行第 8 节的定向测试，生成两种位深的样片。跑一次默认配置，再跑一次 `16-28`、P5、试压复用参数的组合。分别保留执行计划、终态、最终文件探测结果和试压摘要。
3. 在临时目录保留一个已存在的输出作为保护测试对象，先用 `Get-FileHash` 记录 SHA256。所有失败用例都对照它检查。不要指向影片库。
4. 标注问题属于可稳定复现、偶发、仅代码审查发现还是环境缺项。以下步骤中列出的风险都要先验证。已通过且有测试覆盖的路径无需重写。

**验收**　同一份样片与设置可交给第二人重跑。比较用例只改变一个因素。工具版本、命令和验证依据齐全。

### A1　让用户看到的参数与实际执行一致

**先看**　`AutoCompressionParameterValidation.ReadBackendOptions`、`CommandArgumentTokenizer`、`EncoderCliParameters.Read`、`BuildArgumentParts`、`TryMergeColorMetadataIntoBackendVideoParams` 和 `VerifyAutoEncodeOutput`。当前校验、元数据合并和输出校验会分别读取用户参数。

1. 用表格测试锁定现有行为，再提取一份只读的有效参数结果。至少区分来自界面的选项、用户手写的 Av1an 选项、内嵌编码器参数、试压编码器参数及后端默认项。保留原始 token 顺序和未知扩展参数。校验、计划展示、实际执行和预期输出复用这份结果。
2. 覆盖 `--flag value`、`--flag=value`、`-v "..."`、`-v=...`、`-m`、`-e`、`-w` 和后端确实接受的紧凑短写。按参数语义读值。引号内的 `--preset`、负数、带空格的模型路径不能误判为外层选项。未闭合引号、缺值、重复别名在启动前指出具体字段。验证颜色参数的合并只发生一次。
3. 明确参数归属。输入、输出、临时目录、后端协议、编码器、指标、目标及试压次数由程序管理（必须同时覆盖 `-i`/`--input`、`-o`/`--output`）。界面未设置的高级选项允许手写，已有同名项时提示用户删掉一处。手写 `--workers`、`--probing-stat`、`--interp-method`、`--probe-res`（含 `×`/`X` 归一化）须在启动前校验值合法性。不要吞掉手写参数或生成第二个 `--video-params`。检查 `--keep`、`-y`/`--yes`、`-p`/`--passes`、`-l`/`--log-file`/`--log-level`、`-r`/`--resume` 等与临时文件、目标模式的冲突，按实际帮助和可复现结果处理，并修正 `AutoCompressionProbeReport.AddLoggingArguments` 仅用 `StartsWith("-l")` 判重的问题。
4. 固定 CRF、QP、目标码率、无损或多遍控制与自动搜索冲突时，在编码器参数和嵌套参数中均能拦截。保留 `--rc 0` 和合法的 AQ、psy、VBV 限制。对不同编码器分别核对同一短选项的含义（例如 x264 `-B`/`-p`、SVT-AV1 `-q` 等），避免漏拦或拒绝合法参数。用户设置滤镜、代理或分区时保留其语义，不自动替换为项目预设。
5. 统一分数精度、整数步进和十进制分隔符。测试 `0`、`0.0001`、`0.001`、`95.125`、`100`、`100.1`、NaN、无穷大、浮点步进累积、逗号小数区域设置。整数输入（`Probes`、`Workers`、`ProbingRate`）不得界面显示 1.5、后端执行 2。`AutoCompressionQuantizerRange` 变更需同步校验状态。选择统一的舍入或拒绝策略，并让输入框、摘要、文件名和命令一致。
6. 验证 `--probe-res` 两边都是正整数。UI 已支持 `×`、`X` 归一化。测试 `1280x0`、缺一维、溢出、多分隔符和错误宽高比。`--qp-range` 的端点须为升序整数，当前项目对 x264/x265 使用 0–51，SVT-AV1 使用 1–70。不同版本需验证编码器上限，不能凭示例更改。手写 `--probing-stat` 与 `--interp-method` 也要检查格式及可用性。
7. 执行计划和真实命令允许因临时路径、脚本快照、源探测结果与协议分流不同而变化。正式启动后以运行时解析结果更新计划，记录选择的后端，避免展示一条实际不能执行的旧预览。

**验收**　为每种写法断言具体 token、出现次数和值，逐一对照两条 runner。畸形输入不启动子进程，不创建产物。有效的高级参数应完整传递。切换语言后命令值不变。重点扩充 `AutoCompressionQualityTests`、`CommandArgumentTokenizerTests`、`RequestValidationTests`、`LegacyAv1anCliFallbackRunnerTests`。

### A2　让能力检测反映当前机器

1. 合并三层证据。第一层读取 Av1an 协议、支持列表、插值及统计方法。第二层核对本次任务实际解析出的编码器、FFmpeg（扩展 `FfmpegCapabilityProbe` 覆盖 `libvmaf`/`xpsnr` 并接入 `ValidatePair`）、FFprobe、VapourSynth 和插件（含 `vszip` 版本与 `vship`/`julek`/解码插件）。第三层根据输入、指标、抽帧间隔及分块方式判断组合是否可用。为每个不可用项说明缺什么、如何恢复。未探测或探测超时要单独标记。
2. 对第 2 节六行逐项生成表驱动测试。验证 `--chunk-method select/segment/hybrid` 对 VS 评分路径的冲突。XPSNR 从间隔 1 切至 2 时，依赖提示要同步变为 VSZip 路径。检查手写 `--probing-rate` 也会更新提示。VMAF 不能因无关的 VSHIP 缺失被禁用。
3. 检查 `EnsureProtocolSupportsRequest` 对统计和插值的约束（当前仅核对了指标与编码器）。能力名称是 `percentile`，传参是 `percentile=5`。插值按第 4、5 轮解读，保留 `cubic-polynomial` 到 `cubicpolynomial` 的映射。不能简单按所有连字符分割。当前 `ScoutEnabled` 在非结构化路径仍有 `--probe-slow` 占位，未验证时不开放新 UI 开关并移除误触发风险。
4. 检查结构化运行、回退 CLI 与**上游 Condor 1.0+ 不兼容二进制识别**。缺少协议时仅允许回退到已确认支持 `v0` CLI（如 `--target-quality` / `-i` / `-o`）的旧版 Av1an；若探测到上游 California Condor `1.0+`（子命令/JSON 模式，不兼容 `v0` 参数），必须在启动前明确拦截并提示更换受支持的 `v0.6.x` 后端，不能仅凭 `--version` 退出码为 0 就回退执行。明确不支持所选指标时说明原因。已经开始编码后不要因失败自动切后端重跑。能力刷新优先保留已选指标、统计方法及插值。必须切换时展示原因，并载入新指标自己的目标值。
5. 复用现有工具定位和探测缓存。工具替换、路径变化、插件升级或用户重新检测时能刷新。探测可取消、有超时，不能在 UI 每次输入时启动外部工具。模拟 A、B 两次异步探测乱序返回，旧结果不得覆盖新选择。
6. 对比用户手选的文件和 Av1an 通过 PATH 启动的真实程序。特别测试不同目录存在同名 EXE、手选非标准文件名、FFmpeg 与 FFprobe 来自不同包、系统工具优先开关。若后端只接受固定文件名且无法使用选择的工具，要在启动前说明。只修改本任务的子进程环境。

**验收**　缺件、未知、可用三种状态可辨认。切换间隔、路径和指标后，状态及命令一致。工具不可用时不浪费时间开始整片分段。重点覆盖 `ProcessToolProbeServiceTests`、`ToolchainCompatibilityTests` 和实际插件正反例。

### A3　保证试压和正式编码用同一份输入

1. 分别检查普通媒体、Y4M、`.vpy`、`.avs` 和 `.py` 的选择器、拖入、探测与实际 Av1an 支持。后端不支持的组合应在开始前说明。不要把主程序可预览的格式全部当作自动压制可用格式。
2. 对 VS 脚本参考 `VapourSynthEncodingInput.Capture`。明确冻结时点，建议在开始执行任务时只捕获一次，在结构化和回退路径之间共用。源探测、分段、试压和正式编码引用同一快照。保留原工作目录、`__file__`、相对导入和编码声明。显示路径与自动文件名仍来自原文件。脚本快照不包含外部媒体和导入模块，不能宣称冻结了全部依赖。
3. 覆盖运行中改写脚本、相对媒体路径、中文路径和多输出脚本。明确后端实际使用的 output。若 UI 预览与后端输出不一致，指出差异。普通媒体在工作期间被替换时不要继续沿用旧缓存。取消、异常和正常退出都释放快照。
4. 统一解析 `--profile`、`--output-depth`、x265 `-D`、`--pix-format`、x264 `--output-csp` 及嵌套 `-v`。显式选项与 profile 冲突时给出兼容组合。核对 `--no-defaults` 和试压复用开关对后端默认位深的影响。SVT-AV1 保持项目现有 10 位输入限制。确认 4:2:2、4:4:4、灰度、RGB 和 12 位输入实际经过哪些转换。
5. 分开记录源格式、送给编码器的像素格式、预期成片格式。只有可确定时才设置输出色度约束。检查 limited/full、BT.709、BT.2020、PQ、HLG、色度位置、Mastering Display 和 MaxCLL/MaxFALL 的传递。优先保留用户显式值。转换后的内容不能盲目套用原始标签。缺失元数据不凭分辨率猜测，动态 HDR 元数据另行验证。
6. 检查 HDR、胶片颗粒、强噪声、跨场景闪光和隔行素材对评分的影响。给出适用性提示和复核建议。不要默认叠加降噪、去色带、补帧、反交错、锐化、色调映射或去黑边，也不要把仅修改色彩标签描述成颜色转换。

**验收**　试压及编码使用一致的脚本版本和有效颜色参数。10 位样片经 x264、x265、SVT-AV1 均按计划输出。显式输出 8 位和兼容 profile 不被覆盖。用 FFprobe 留存输入和成片的流信息。已有 `SourceVideoInfoProbeTests`、`ToolchainCompatibilityTests` 和 `LegacyAv1anCliFallbackRunnerTests` 应继续通过。

### A4　让失败和取消都能保住用户已有文件

1. 逐段检查 `ValidateAutoCompressionForStart`、覆盖确认、`StartAutoCompressionAsync` 与最终落盘。基线在确认前后分别创建请求，`OverwriteOutput` 默认 true。用测试复现弹窗期间表单变化、输出原先不存在但等待期间被创建、同路径文件被替换三种情况。将同意覆盖绑定到实际确认的请求和目标，未授权覆盖时保留已有文件。
2. 校验必须发生在移动到正式路径之前。确认输出存在、非空、能读取视频流、编码正确、位深一致。色度和帧数只在可确定时硬校验。测试 VFR、B 帧、AV1、裁剪或改变帧率的自定义处理。若包数无法等价为目标帧数，采用有依据的替代验证或标记未知，不能按时长乘平均帧率硬判。
3. 对两条 runner 注入无输出、空文件、FFprobe 非零、畸形 JSON、缺字段、错误编码、静默降位深、错误色度、缺帧、锁定目标、磁盘写入失败。结构化路径增加 `run_failed`、`run_cancelled`、`run_completed` 乱序和退出码相互冲突用例。后端完成事件只进入校验阶段，用户可见的成功事件在发布完成后只发一次。
4. 分别在工具探测、分段、试压、正式编码、合并、FFprobe 校验、最终移动前发起取消（包括让 `AutoCompressionOutputFinalizer.WaitForStagedOutput` 响应 `CancellationToken` 而不是同步 `Thread.Sleep` 阻塞最多 10 秒）。检查主进程、适配器、FFmpeg、编码器和脚本进程是否退出。检查任务配额、输出路径锁、临时目录和快照。落盘已经成功时，迟到的取消不能把已发布文件当成临时文件删除。
5. 只清理此任务创建的临时文件。重点修复 `CleanupPartialOutputFile` 在 `outputFinalized == false` 时对目标路径调用 `DeleteFileIfZeroLength` 从而误删预先存在零字节文件的缺陷。发布失败但临时成片完整时保留可恢复路径。测试同名并发任务和网络路径失败，不要删除其他任务的工作目录。

**验收**　所有异常用例对照旧文件 SHA256 和存在状态。无误报完成、无遗留运行进程、无静默覆盖。保留可恢复文件的情况有明确提示。扩充 `BusinessExecutionSafetyTests`、`AutoCompressionOutputFinalizerTests`、`JsonlEventParserTests`、`TaskConcurrencyTests`，使用 [ToolStub](../FlowEncode/FlowEncode.ToolStub/Program.cs) 做故障注入。

### A5　验证 FFmpeg 兼容处理的边界

1. 用第 8 节的微型命令判断真实 FFmpeg 是否拒绝输入端队列选项。版本字符串只作为记录。兼容构建应直连。确认探测命令自身失败或超时时报告的原因，不要把缺少 `lavfi` 误诊成队列选项不兼容。
2. 当前适配器只针对第一个 `-i` 前的 `-thread_queue_size 1024` 和包含 `libvmaf=` 或 `xpsnr=` 的复杂滤镜。验证其他大小、其他滤镜、输出端选项、二进制 stdin/stdout、非零退出码和 stderr 不被破坏。抽帧 XPSNR 走 VS 时评估能否省掉无用适配。
3. 添加 Windows 集成测试，真正启动发布出的适配器，使用可记录参数和原样回送二进制的测试进程。验证中文、空格、引号、末尾反斜杠、缺失真实程序路径、误指向自身和父进程取消。禁止把适配器注册成系统 FFmpeg。
4. 检查 x64 Release 的构建、Publish、清理、压缩和解压后都保留 `Av1anCompat/ffmpeg.exe`。普通视频、并行 CRF、音频和预览路径不应受影响。将来 Av1an 修掉该选项时，复测后再决定是否移除适配程序。

**验收**　至少有一个真实不兼容构建和一个兼容行为用例。没有第二份真实 FFmpeg 时使用桩补足分支测试，单列真实兼容构建待测。直接跑 CLI 与从 FlowEncode 调用要区分记录，后者才会配置适配器。

## 5. P1 执行步骤

### B1　让用户看懂搜索方式

1. 检查 `AutoCompressionTargetVmaf` 这个历史属性的所有绑定。对外显示统一称为目标分数，内部若重命名必须同步表单、摘要、命令预览和通知。切换指标前先保存当前编辑并加切换保护，修复 `MainWindowViewModel.AutoCompression.cs` 先通知 `AutoCompressionTargetScoreMaximum` 再通知 `AutoCompressionTargetVmaf` 导致 `NumberBox` TwoWay 把高上限旧值（如 XPSNR > 100）夹紧写回新指标的风险。测试键盘直接输入后立即开始、清空、失焦、步进和输入小数。
2. 手动将 VMAF 改为 96.5，切到 Butteraugli-3 应先显示 1.5，改成 1.7，再切回 VMAF 必须恢复 96.5。反复切换语言、刷新工具列表、收起高级区后复查。覆盖原先的 XPSNR 分数高于 100 再切回 VMAF 的边界。
3. 让用户随时看到当前实际统计规则。P5/P95 选择显示对应百分位，标准差选项显示加或减。Auto 只表明后端决定。当前管理版 VMAF 的 Auto 采用第 1 百分位，别将第 5 百分位宣传成必然更严格。提示反向指标不宜直接照搬调和平均，SSIMULACRA2 可能出现负帧分。
4. 区分每段最多试压次数、抽帧间隔、评分分辨率和正式输出分辨率。少于 4 次时说明搜索余量有限，抽帧时提醒可能漏掉瞬间损失。插值只对相应轮次有意义。试压复用 `--probe-video-params copy` 时说明复用了用户编码参数，后端默认值、滤镜、代理及颗粒合成仍会影响分数。不得承诺每段都能达到目标。
5. 在合适位置显示搜索区间、是否使用后端默认值及每个参数的来源。留空时不传 `--qp-range`。过窄时说明可能碰到边界。不要静默扩大区间。输入错误在相应控件附近给出可修正提示，开始前再做一次完整校验。
6. 在中英文、浅色与深色、窄窗和高 DPI 下检查布局、Tab 顺序、读屏名称、滚动区和固定按钮。切换指标或语言只刷新相关选项，不重置用户填写的路径、参数和正在执行的任务。

**验收**　用第 6 节逐项核对表单、执行计划、输出预览和实际参数。给指标切换、目标记忆、能力列表重建增加自动化用例。确实需要 WinUI 的部分保留手测记录。

### B2　把试压摘要变成可追查的分段报告

1. 从 `AutoCompressionProbeReport.Summarize` 分离解析、排序和本地化文案。建议新增不可变的分段记录，包含任务 ID、分块序号、可选起止帧、帧数、指标、目标上下界、抽帧间隔、最终试压 CRF、试压分数、质量差距和可选停止原因。保持 `AutoCompressionResult.ProbeSummary` 向后兼容。
2. 优先使用经过验证的结构化数据。当前托管版的 JSONL 不能假定含每段最终评分，现有 `probes.log` 是兜底来源。重构 `AutoCompressionProbeReport.Summarize` 当前仅匹配严格相邻 3 行（`Header` → `TQ-Probes:` → `Final Q=...`）的实现：逐行处理并容忍多 worker 并发交错写入，检查同一条记录的头、探测历史和结果；遇到截断、重试、负分、非有限值、格式变化时跳过不可靠记录，不能把一段的分数配到另一段。最后一次完整记录覆盖同编号早期记录。
3. 目标取每段实际记录的区间，不能用 UI 中心值重新判定。正向指标差距为 `max(0, 下界 - 分数)`，Butteraugli 为 `max(0, 分数 - 上界)`。优于目标的片段不算失败。分数用 invariant culture 解析，显示时本地化。后端只打印两位小数时，边界附近注明基于日志精度判断。
4. 有可靠的分段映射时用真实起止帧，统一零基、左闭右开。若使用 `scenes.json`，先核对 `split_scenes`、额外切分、区间和实际 chunk ID。只能累计时，要求从 0 连续、帧数有效、顺序经验证。缺块、分区重排、代理长度不同属于未知位置，只显示分块号。VFR 不用平均 fps 推算精确时间。
5. 报告至少区分「成功解析数 / 计划分块数」「未达标数」「缺少记录数」。计划数未知时直接写已读数量。只对完整覆盖声称全部片段达到目标。默认按偏差降序列前三段，同差距按原顺序。混合指标按指标分组，不能用原始分值跨指标排序。
6. 仅在有边界或停止原因证据时给出建议。已到最低允许 CRF 且质量不足，可考虑放宽下限。仅次数耗尽可考虑增加试压次数。抽帧可能漏检时建议间隔 1 复核。CRF 已触底时不要声称增加次数必然有效。没有有效记录时仍保留已通过媒体校验的成片，显示本次没有可用试压报告。
7. 自定义 `-l`、`--log-file`、`--log-level` 时保持用户的路径和级别，不读取混有历史任务的文件做本次汇总。自动生成的原始日志限本任务使用。采集放在清理之前，避免长日志阻塞 UI。摘要与结构化报告同源，完成事件、状态区、日志不能重复追加同一段文字。

**验收**　以下为可直接写入 `AutoCompressionQualityTests` 的判断用例。包括乱序、重试、缺号、只写头、跨行交错、空日志、只读日志和自定义日志。

| 指标及目标区间 | 实际记录 | 应得结果 |
| --- | --- | --- |
| VMAF 94.05–95.95 | 93.10 / 94.05 / 98.00 | 仅第一段未达标，差距 0.95 |
| Butteraugli-3 1.4–1.6 | 1.2 / 1.6 / 2.0 | 仅第三段未达标，差距 0.4 |
| SSIMULACRA2 79–81 | -3.5 | 不能丢弃负分，差距 82.5 |
| 块 1、0、2 依次返回 | 按编号帧数为 24、25、23 | 起始帧依次为 0、24、49，最后一帧为 71 |
| 仅返回块 0、2 | 缺少块 1，没有可靠映射 | 块 2 显示分块号，起始帧未知 |
| 计划 3 段，读到 2 段且都达标 | 第三段日志截断 | 报告已读 2 段，缺 1 段，不下全片结论 |

### B3　把结果接入现有对比预览

1. 在自动压制完成区展示报告、原始任务参数及「对比原片和成片」入口。保存已完成任务的源与输出身份，不能读取下一次编辑中的路径。只有成功发布且文件存在才开放对比。
2. 复用 `VapourSynthPreviewOpenRequest`、`PreviewComparisonMedia`、现有帧请求和对齐逻辑。选中报告项从该段起始帧打开，允许向前后逐帧查看。起始帧是定位点，不能标成整段最差帧。保留并排、卷帘、差值等原有交互。
3. 检查截取、变帧率、帧数不同、分辨率变化、脚本改写、源移动、成片删除和缓存过期。源与成片无法可靠对应时允许用户手动对齐或只查看成片，不显示虚构的精确位置。脚本快照若已释放，打开前重新核对原脚本身份。
4. 提供复制分块号、起始帧与试压数值的文本操作。关闭窗口或切换任务时取消旧帧请求。缺少 VS 预览环境时保留文本报告、打开输出目录和恢复建议，不影响压制完成状态。

**验收**　对照样片首帧、帧 24、末帧检查零基定位。测试用户压完立即换源，再打开上一任务结果的场景。执行 `VapourSynthPreviewServiceTests`、`PreviewComparisonExportTests`，若改动抽帧或播放代码再运行相关 Python 测试。

### B4　用实际素材检验默认策略

按相同片源、同一码流条件、同一解码和对齐方式对比。优先用项目已有的 [抽帧逻辑](../FlowEncode/Assets/VapourSynthEditor/python/comparison_sampling.py) 和对比篮。保存起止帧及选择理由。合成样片只用于流程回归，画质结论另用有权使用的真实素材。

| 场景 | 对照时观察 | 不应自动采取的动作 |
| --- | --- | --- |
| 动画线条、字幕边缘、细纹理 | 线条断裂、振铃、细字糊掉、彩边 | 套用整套压制组参数或统一锐化 |
| 暗场、渐变、淡入淡出 | 色带、暗部色块、亮度变化、黑位 | 根据一个分数强制去色带或提亮 |
| 真人胶片、低照度噪声 | 颗粒稳定性、发丝、肤质与纹理损失 | 强制降噪或打开颗粒合成 |
| 快速运动、闪白、短镜头 | 单帧崩坏、抽帧漏检、切点前后变化 | 默认提高抽帧间隔或强行延长分块 |
| HDR、广色域、非 16:9 | 标签、范围、宽高比、对比链路和显示条件 | 按 SDR 评分下结论或静默转换 HDR |

先跑控制组，再分别只改一个变量，至少比较 Auto 与 P5/P95、Auto 与 1σ、间隔 1 与 2 或 4、后端默认试压与 copy、默认 CRF 范围与受限范围。记录耗时、输出大小、搜索次数、边界命中次数、未达标比例和人工检查记录。不可取的数据填「未知」。若未对成片独立重测，结果表只写试压分数。任何默认值调整必须有多类素材的结果支持，单独提交，保留恢复原默认的途径。

## 6. 命令和文件名验收样例

以下是需要从参数数组中核对的片段，省略了路径、临时目录和进度参数。不要将展示字符串交给 shell 重新拆词。

| 界面输入 | 预期片段或行为 |
| --- | --- |
| x265、VMAF、95、默认搜索 | `--encoder x265 --target-metric vmaf --target-quality 95 --probes 4`。省略 `--workers`、`--probing-rate`、`--probing-stat`、`--qp-range`、`--probe-video-params` |
| x264、VMAF 96.5、P5、间隔 2、16-28、复用 | 分别有且仅有一次 `--probing-stat percentile=5`、`--probing-rate 2`、`--qp-range 16-28`、`--probe-video-params copy`。源 `movie.mkv` 输出 `movie.x264.vmaf96p5.mkv` |
| Butteraugli-3、1.5、较差帧 | `--target-metric butteraugli-3 --target-quality 1.5` 和 `--probing-stat percentile=95`，使用 1σ 时变为 `standard-deviation=1` |
| XPSNR-Weighted、40、1σ | `--target-metric xpsnr-weighted --target-quality 40` 和 `--probing-stat standard-deviation=-1` |
| 评分分辨率 `1280×720`，插值 `natural-cubic-polynomial` | `--probe-res 1280x720`、`--interp-method natural-cubicpolynomial`。不据此改变成片尺寸 |
| 手写 `-v "--preset slow"`，编码器框为空 | 合并位深和颜色后仍只有一个视频参数入口。用户显式颜色参数不重复 |
| 手写 `--qp-range=12-32`，界面也填了范围 | 显示冲突，用户清空其中一处后可继续 |
| 手写 `--crf 18`、`--qp 20` 或 `--bitrate 3000` 到编码器框 | 解释自动搜索为何与该值冲突，并给出设置 CRF 范围的方法 |
| 试压间隔 5、范围 30-15、空宽度或未闭合引号 | 开始前拒绝，不能让预览刷新抛出未处理异常 |

`--target-quality 95` 在当前托管版中展开为约 94.05–95.95。该行为随后端实现变化。分段判断优先用实际日志值。当其他参数相同，仅改变统计方法或 CRF 范围时，默认文件名可能相同，A/B 试验要分目录。

## 7. 后续扩展的范围

下列内容是建议单独评估的功能，当前交接不要求直接实现。先检查用户需求、后端支持和性能，再决定立项。

- **自定义目标区间**。现有 `AutoCompressionRequest.TargetQuality` 为单值。区间模式需要处理新旧后端、上下界精度、文件名冲突和报告显示。不要让区间字符串绕过分数校验。
- **成片独立评分**。需要可取消、默认关闭的独立任务。只有在参考源、时间轴、分辨率、色彩、模型、统计与抽样一致时才比较试压和成片分数。单独记录测量成本。评分中止或模型不可用不能删除已验证视频。
- **自动抽取代表片段试压、按场景重试、批量模板**。先解决场景映射、预算上限、重复任务去重和用户选择保存。禁止无上限重试或无提示更改编码策略。不得将动画、真人或颗粒标签直接映射成强制滤镜。
- **上游协作**。如维护 Av1an 分支，可提议添加结构化试压事件，包含分段边界、探测历史、最终 Q、实际区间、停止原因和协议版本。先保持旧日志兼容。当前任务无需改外部仓库或发布新二进制。

如后续纳入实施，按下列拆分验收。每一项先在关闭状态下复测既有工作流，再测试启用状态。

| 扩展 | 前置与落点 | 最小交付与对照用例 |
| --- | --- | --- |
| D1 目标区间 | A1、B1、B2。修改请求、校验、路径规划、表单和共享构参 | 单值模式保持旧命令与文件名。区间模式先验证版本支持，再分别测试 VMAF `94-96`、反向指标 `1.2-1.6`、端点相等、倒序、舍入后重合。老后端明确提示，不静默改用中点 |
| D2 成片独立评分 | A2–A5、B2。复用任务调度、媒体探测与进程管理 | 先支持同帧率、同尺寸、同帧数的 SDR VMAF。以相同视频自比、降质片和人为错开一帧的片段做正反例。报告标明参考源、被测成片、模型、采样范围和统计口径。错位、缺模型和取消时保留视频，不能把抽检结果显示成全片结果 |
| D3 代表片段试压 | B3、B4。复用对比篮和抽帧服务 | 按亮度、运动和场景覆盖选择连续窗口，允许用户增删。保存随机种子、去重后的区间和实际覆盖帧数。测试短片、纯黑片段、片头片尾过长和重复镜头。一个窗口失败不影响已有成片 |
| D4 失败段重试 | A4、B2、D2。先验证后端能稳定复用相同切分 | 默认关闭。固定分段映射，限定总次数与资源预算。验证单段重试前后帧数、时间戳、音画同步和合并边界。任何映射不可靠或校验失败时保留原成片，报告原因 |
| D5 模板与批量 | A1、A2、B1。复用现有模板和队列模型 | 只保存可移植的搜索偏好与用户参数，排除临时路径、任务 ID、机器探测结果和源色彩。测试旧设置迁移、跨机器能力差异、同名目标、取消和队列恢复。逐文件重新探测并生成请求 |
| D6 结构化试压事件 | B2。扩展能力快照、事件解析和 ToolStub | 先以固定 JSONL 样本验证新旧协议混用、未知字段、重复事件、缺字段和日志回退。没有版本声明或事件不完整时继续使用经过验证的数据源，同一分段只计一次 |
| D7 上游 Condor 1.0 后端评估与适配 | A2、B2。待上游 `rust-av/Av1an` 发布稳定 Condor 发行包后独立立项 | 评估独立 runner 生成 JSON 配置并驱动子命令（`init`/`detect-scenes`/`target-quality`/`encode`/`concatenate`/`quality-check`），不复用 `v0` 参数拼接器；核对 Windows 运行时 DLL、取消机制、事件回传及与 `0.6.0-flowencode.1` 的共存策略 |

## 8. 可复制的验证命令

先在仓库根目录打开 PowerShell，再用同一个会话执行以下命令。代码块之间先读说明。部分命令专用于复现错误，不能把整篇 Markdown 当作脚本运行。

### 8.1 工具与插件

版本基准见 [ToolchainBaseline.cs](../FlowEncode/FlowEncode.Domain/ToolchainBaseline.cs)。本轮核对的 Av1an 是 `0.6.0-flowencode.1`、提交 `566b717`、协议 1，项目推荐 FFmpeg/FFprobe 9.1、VapourSynth R82。以本机实际探测为准。PATH 只能反映当前终端环境。若设置中指定了其他程序，用对应绝对路径复查。Python 应与 vspipe 使用同一套 VS 环境。

```powershell
Get-Command dotnet, av1an, ffmpeg, ffprobe, x264, x265, SvtAv1EncApp, vspipe -All -ErrorAction SilentlyContinue |
    Select-Object Name, Source | Format-Table -AutoSize | Out-Host
dotnet --version
av1an --version
av1an --capabilities
av1an --help | Select-String 'target-quality|qp-range|probe-res|probing-stat|probing-rate|probe-video-params|interp-method|chunk-method|log-file'
ffmpeg -version | Select-Object -First 1
ffprobe -version | Select-Object -First 1
ffmpeg -hide_banner -filters 2>&1 | Select-String 'libvmaf|xpsnr'
vspipe --version
python -c "import vapoursynth as vs; print(sorted(p.namespace for p in vs.core.plugins()))"
```

下面的命令单独复现输入端队列问题。拒绝该用法的 FFmpeg 可能返回非零，stderr 会包含 `thread_queue_size`。确认失败由该选项引起后，再从应用运行 VMAF 任务验证适配。单独复制 Av1an 命令不会自动继承应用设置的子进程环境。

```powershell
ffmpeg -nostdin -loglevel error -thread_queue_size 1024 -f lavfi -i 'color=s=16x16:d=0.01' -f null -
$LASTEXITCODE
```

### 8.2 生成短样片

使用具备 `lavfi`、`libx264` 和 10 位编码能力的 FFmpeg。以下脚本创建唯一临时目录，不覆盖已存在文件。两份样片均为 480×270、24 fps、3 秒，帧 24 附近进入暗场。设置噪声种子方便同版本复测。它们是流程样片，不能代替真实影片。

```powershell
$qa = Join-Path $env:TEMP ("FlowEncode-AutoQA-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $qa -ErrorAction Stop | Out-Null
$src8 = Join-Path $qa '暗场 动态 8bit.mkv'
$src10 = Join-Path $qa '暗场 动态 10bit.mp4'
$filter = "eq=brightness=-0.25:enable='between(t,1,2)',noise=alls=4:allf=t+u:all_seed=42"
foreach ($case in @(@('yuv420p', $src8), @('yuv420p10le', $src10))) {
    ffmpeg -nostdin -n -hide_banner -loglevel error -f lavfi -i 'testsrc2=size=480x270:rate=24:duration=3' -vf $filter -c:v libx264 -crf 11 -pix_fmt $case[0] -colorspace bt709 -color_primaries bt709 -color_trc bt709 $case[1]
    if ($LASTEXITCODE) { throw "生成样片失败 $($case[1])" }
}
function Show-AutoEncodeSampleInfo([string]$Path) {
    ffprobe -v error -select_streams v:0 -count_frames -show_entries 'stream=codec_name,width,height,pix_fmt,nb_frames,nb_read_frames,color_range,color_space,color_transfer,color_primaries,chroma_location' -of json $Path
    if ($LASTEXITCODE) { throw "无法检查视频 $Path" }
}
Show-AutoEncodeSampleInfo $src8
Show-AutoEncodeSampleInfo $src10
$qa
```

在自动压制页分别选择 `$src8` 和 `$src10`。每组使用 `$qa` 下独立输出目录。任务结束后用 `Show-AutoEncodeSampleInfo` 检查实际文件。应读回 72 帧，编码分别对应 `h264`、`hevc`、`av1`。对照实际像素格式和颜色标签，不要根据文件名判断。若输入没有 `nb_frames`，仍可用短片的 `nb_read_frames` 做独立复核。长片不默认逐帧解码。

### 8.3 定向测试和完整构建

先执行定向测试。下列过滤器是起点，改动预览、分词器或任务管理后补跑对应测试。

```powershell
$tests = '.\FlowEncode\FlowEncode.Domain.Tests\FlowEncode.Domain.Tests.csproj'
$filterTests = 'FullyQualifiedName~AutoCompression|FullyQualifiedName~LegacyAv1an|FullyQualifiedName~BusinessExecutionSafety|FullyQualifiedName~ToolchainCompatibility|FullyQualifiedName~ProcessToolProbe|FullyQualifiedName~JsonlEventParser|FullyQualifiedName~TaskConcurrency'
dotnet test $tests -c Release --filter $filterTests --nologo
```

从仓库根目录运行项目脚本。构建需要 Windows x64 及仓库要求的 Visual Studio/MSBuild 工作负载。脚本包含版本元数据检查，不要为了通过检查而改版本号。

```powershell
& .\scripts\build.ps1 -Configuration Release -Platform x64
& .\scripts\test.ps1 -Configuration Release
```

若出现 `testhost` 打开父进程被拒绝，先运行 `icacls.exe .\FlowEncode\FlowEncode.Domain.Tests\bin\Release\net8.0\testhost.exe` 看完整性标签。上一轮工作区继承了 Low Mandatory Level，采用下面的隔离测试目录运行同一份构建产物。该方法不改变原仓库权限。`VersionMetadataScriptTests` 从测试目录向上定位仓库，必须保留以下脚本和元数据。若测试新增了其他仓库依赖，要一起复制或使用完整临时工作副本，不能排除失败用例。

```powershell
dotnet build $tests -c Release --nologo
if ($LASTEXITCODE) { throw '测试项目构建失败' }
$root = Join-Path $env:TEMP ("FlowEncode-TestRun-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path (Join-Path $root 'FlowEncode') -Force | Out-Null
Copy-Item -LiteralPath '.\scripts','.\build' -Destination $root -Recurse
Copy-Item -LiteralPath '.\README.md','.\README.en.md' -Destination $root
Copy-Item -LiteralPath '.\FlowEncode\Package.appxmanifest','.\FlowEncode\app.manifest' -Destination (Join-Path $root 'FlowEncode')
Copy-Item -LiteralPath '.\FlowEncode\FlowEncode.Domain.Tests\bin\Release\net8.0' -Destination (Join-Path $root 'tests') -Recurse
$assembly = Join-Path $root 'tests\FlowEncode.Domain.Tests.dll'
$root
dotnet vstest $assembly "--TestCaseFilter:$filterTests"
if ($LASTEXITCODE) { throw '定向测试失败' }
dotnet vstest $assembly
if ($LASTEXITCODE) { throw '全量测试失败' }
```

直接检查发布布局可以使用新的临时输出目录。此处只执行本地 Publish，不更新版本、不上传任何文件。PowerShell 的 `$publish` 仅指本次新建目录。完整便携包和安装包的构建流程另见 [build-release-assets.ps1](../scripts/build-release-assets.ps1)，注意该脚本会重建其目标目录。

```powershell
. .\scripts\repo-build-common.ps1
$msbuild = Resolve-MsBuildPath
$publish = Join-Path $env:TEMP ("FlowEncode-Publish-" + [guid]::NewGuid().ToString("N"))
& $msbuild .\FlowEncode\FlowEncode.csproj /restore /t:Publish /p:Configuration=Release /p:Platform=x64 /p:PublishProfile=win-x64 "/p:PublishDir=$publish/" /m:1
if ($LASTEXITCODE) { throw 'Release 发布构建失败' }
Get-Item -LiteralPath (Join-Path $publish 'FlowEncode.exe'), (Join-Path $publish 'Av1anCompat\ffmpeg.exe') -ErrorAction Stop
```

若用户需要直接运行 EXE，按 [AGENTS.md](../AGENTS.md) 交付完整 x64 Release 便携包。在下载目录新建文件夹解压，保留相对路径。从文件资源管理器启动最终位置，核实进程路径、主窗口可见且有响应，再提供绝对路径。仅验证构建不能代替窗口和功能手测。

## 9. C1 验收矩阵

每行独立记录结果。状态使用「通过 / 失败 / 受阻 / 未执行」，注明自动化、真实工具或人工检查。测试桩不能替代真实插件的结果。

| 编号 | 组合与操作 | 预期及需保留的证据 |
| --- | --- | --- |
| R01 | 默认 x264 + VMAF，8 位 MKV 与 10 位 MP4 各一次 | 两份都 72 帧，各自位深正确，确认两种源帧数分支 |
| R02 | x265 + VMAF，分别默认与显式 8 位 | 两份 HEVC，默认 10 位，显式输出 8 位。核对实际命令及流信息 |
| R03 | SVT-AV1 + VMAF，10 位与 8 位源 | 10 位成功。8 位在编码前提示，旧输出不变 |
| R04 | SSIMULACRA2 + VSZip 或 VSHIP | 正向统计，记录插件版本、实际分块、评分结果 |
| R05 | Butteraugli-INF + Julek 或 VSHIP | P95 与 +1σ 各一次，检查较大分数才是较差结果 |
| R06 | Butteraugli-3 + VSHIP | 成功调用插件。只有 Julek 时应说明缺 VSHIP，不能伪报可用 |
| R07 | XPSNR / Weighted，间隔 1、2、4；另试 5 | 逐帧和抽帧走正确依赖。超范围输入无法传给后端 |
| R08 | CRF 窄范围、宽范围、空值；copy 开与关 | 单一参数来源，边界和报告可解释。核对 copy 下位深和色彩参数 |
| R09 | CLI、结构化、协议不符、能力缺失，用户自定义日志 | 只执行一次，不误降级。缺日志无虚构报告，用户日志不被删 |
| R10 | 兼容与不兼容 FFmpeg，发布目录含空格和中文 | 需要时启动适配器并保留二进制管道。验证任务后系统环境未改 |
| R11 | VPY 相对依赖、运行中改脚本、切换源和多输出 | 快照一致，任务结束正确清理。复核时不把新脚本视作旧参考 |
| R12 | 零字节、损坏、错误位深、错误编码、缺帧、目标被占用 | 不发布无效文件，不误报完成，旧文件哈希一致 |
| R13 | 等待时目标出现、同名并发、各阶段取消、迟到事件 | 无误覆盖、无串任务、配额释放、进程树退出 |
| R14 | 试压数据乱序、缺段、重试、反向指标、VFR | 数量和排序正确，位置不确定时只给分块号，不下整片达标结论 |
| R15 | 暗场、运动、动画、颗粒和 HDR 代表片段 | 记录 A/B 对应帧、可见差异及评分条件，明确哪些结论仅来自试压 |
| R16 | 中英文切换、100% / 150% DPI、窄窗、键盘操作、重开应用 | 文案与参数一致，按钮可用，目标记忆范围符合当前设计 |
| R17 | 连续两次压制、长片、多 worker、同时排队普通视频或并行 CRF | 检查峰值资源、日志增长、取消延迟、调度顺序和残留临时文件 |
| R18 | Release、Publish、完整测试、双语 README、`git diff --check` | 记录实际版本、测试数、警告、失败原因和未覆盖范围 |

**完成条件**

- [ ] 所有 P0 任务均有测试证据。发生失败时可以说明受影响路径和恢复方法。未解决的覆盖风险、静默输出错误与错误成功状态不得标记为完成。
- [ ] B1–B4 各有至少一条从设置、执行到复核的可重做用例。明确哪些是自动检查，哪些需要肉眼判断。
- [ ] 真实环境验收逐项标注，受阻项有具体缺件与重跑方法。未验证的指标、编码器或素材不写成已验证。
- [ ] 执行完整测试并核对结果。新增功能补齐相关测试，普通压制、预览、音频和队列的原有测试继续通过。
- [ ] 中文界面、README 和帮助文案按 `humanizer-zh` 润色。英文含义一致。维护者测试数据留在本手册或独立维护记录中。若另有发布任务，再按项目发布技能和 [.github/RELEASING.md](RELEASING.md) 处理。
- [ ] 检查最终 diff，排除样片、工具二进制、个人路径、原始日志、缓存和构建产物。只清理本任务确实创建且已核对归属的临时文件。

## 10. 提交与交接记录

按可独立验证的任务组织提交。每次提交前运行相关测试和 `git diff --check`，确认暂存区只含本项修改。共享构参或校验回归时先用失败样例定位影响范围，单独修复或撤回引入问题的改动。不要整体重置工作区。报告解析故障可退回纯文本摘要或无报告状态，预览故障可保留手动对比入口，均不得绕过媒体校验与覆盖保护。

完成一项就复制下面的表格行填写。记录中用相对路径、脱敏命令和素材代号，不上传私有片源。若决定调整任务，写出依据及替代验收方法。

| 任务 | 状态 | 提交 | 复现条件及命令 | 证据、实际结果与偏差 | 受阻原因和下一步 |
| --- | --- | --- | --- | --- | --- |
| 基线 | 已提交 | `7f9afa2` | 第 2 节 | 997 项通过，真实短片覆盖四种指标 | 两种 Butteraugli 尚需真实插件 |
| 手册自检 | 已验证 | 代码基线 `7f9afa2` | 第 8 节样片和隔离测试 | 两份样片各 72 帧。定向 184 项通过，全量 997 项通过，两个计数有重叠 | 下次接手仍需用当时的工具版本重跑 |
| 施工前档案完善 | 已核对（未改代码） | `26fa5b0`（基线 `7f9afa2`） | 只读查询 `rust-av/Av1an`、`frankie1024/Av1an`、第 8.1 节工具探测与第 3 节源码逐项审计 | 上游 `v0` 停在 `0.6.0`，`main` 为尚未发包的 Condor 1.0.0（不兼容 `v0` CLI，且 Windows Release CI 连续失败）；本机实测 `dotnet 9.0.320`、`av1an 0.6.0-flowencode.1 (566b717)`、`FFmpeg/FFprobe 9.1`（已复现 `-thread_queue_size 1024` 退出码 `-22`，含 `libvmaf`/`xpsnr`）、`x264 0.165.3222`、`x265 4.3 (8+10-bit)`、`SVT-AV1 4.3.0`、`VS R82`、`Python 3.14.10`、`vszip 24.0` + `lsmas`/`ffms2`/`bs`；定位 A1–B3 具体代码缺口并更新第 2、4、7、11 节 | 本机缺 `vship`、`julek`、`dgdecnv`（R05/R06 真实插件通过用例当前受阻）；决定采用策略一精简止血，将 `v0` 专属重改冻结并转入项目开发计划 |
| 策略一（精简止血版：A4 + A3 快照 + A2 Condor 拦截 + B1 切换保护） | 已完成 | `127158a` | `scripts/build.ps1 -Configuration Release -Platform x64` 与第 8.3 节隔离测试目录（定向 + 全量） | Windows x64 Release 构建 0 警告、0 错误；定向测试 204/204 通过；全量测试 1017/1017 通过（新增 20 项用例覆盖覆盖保护与恢复文件、预存零字节不误删、落盘等待取消、`.vpy` 快照冻结与清理、Condor 1.0+ 探测/执行拦截、指标切换防重入写回） | 其余 `v0` 重活冻结，后续路线已写入 [docs/DEVELOPMENT_PLAN.md](../docs/DEVELOPMENT_PLAN.md)，待上游 Condor 1.0 Windows 正式发行包稳定后启动 Phase 1（D7） |

单次画质对照记录建议用以下字段。

```text
任务 / 提交 / 日期 / 机器与工具版本
素材代号 / 帧区间 / 分辨率 / 帧率模式 / 色度与位深 / 色彩标签
编码器 / 有效参数 / 后端版本与协议 / 分块方法 / workers
指标与模型 / 目标区间 / 统计方法 / 抽帧间隔 / 评分分辨率
试压次数 / 搜索范围 / 是否复用编码参数 / 代理或滤镜
已读分段数 / 计划分段数 / 未达标数 / 触及边界数 / 最需复核的位置
实际耗时 / 输出字节 / FFprobe 结果 / 旧文件保护与临时文件检查
成片独立重测结果或未执行 / A/B 所见 / 结论适用范围
遗留问题 / 下一项任务 / 复现命令或测试名
```

**可直接发给下一位 agent 的指令**

> 读取仓库根目录的 AGENTS.md 和 .github/auto-compression-execution-plan.md。核实 7f9afa2 以及其后的实际代码，从第一个未完成项开始，按依赖执行 A0–A5、B1–B4、C1。逐项补测试并更新第 10 节。保留用户现有更改和已确认的输出保护，环境受阻时先推进其他独立任务。区分试压数据、成片实际检查和未验证项。第 7 节只作备选。结束时汇报实际改动、测试、提交与剩余风险，不推送或发版。

## 11. 参考资料与证据来源

| 资料 | 用途及限制 |
| --- | --- |
| [项目使用的 Av1an 命令行定义](https://github.com/frankie1024/Av1an/blob/566b71727de2981ae26ad8f3683c8b091587b489/av1an/src/main.rs) 和 [目标搜索实现](https://github.com/frankie1024/Av1an/blob/566b71727de2981ae26ad8f3683c8b091587b489/av1an-core/src/target_quality.rs) | 确认参数格式、目标容差、统计方向、搜索停止及日志字段。命令行语法以安装的版本为准 |
| [分块与插件检查](https://github.com/frankie1024/Av1an/blob/566b71727de2981ae26ad8f3683c8b091587b489/av1an-core/src/settings.rs)、[编码器默认值](https://github.com/frankie1024/Av1an/blob/566b71727de2981ae26ad8f3683c8b091587b489/av1an-core/src/encoder/mod.rs)、[试压复用条件](https://github.com/frankie1024/Av1an/blob/566b71727de2981ae26ad8f3683c8b091587b489/av1an-core/src/broker.rs) | 对照后端依赖、默认位深和参数复用的条件 |
| [Av1an 目标画质说明](https://rust-av.github.io/Av1an/Cli/target_quality.html)、[SSIMULACRA2 说明](https://github.com/cloudinary/ssimulacra2) | 理解分数量纲，选择试压起点。上游文档的参数拼写可能与项目分支不同，示例分值不能视为通用等效画质 |
| [上游 Av1an `v0` 分支](https://github.com/rust-av/Av1an/tree/v0) 与 [`main`（California Condor 1.0）](https://github.com/rust-av/Av1an/tree/main)（含 [target-quality](https://github.com/rust-av/Av1an/blob/main/california-condor/docs/commands/target-quality.md)、[quality-check](https://github.com/rust-av/Av1an/blob/main/california-condor/docs/commands/quality-check.md)、提交 `519be48` / `e74c3e2`） | 核对上游路线分叉（`v0` 止于 `0.6.0`，`main` 为尚无预构建发行包且 CLI 不兼容的 1.0 重写）、A2 不兼容后端拦截依据，以及 D2/D4/D7 的长期演进参考 |
| [JET 画面对比指南](https://jaded-encoding-thaumaturgy.github.io/JET-guide/master/misc/comparison/)、[VCB-Studio 视频编码器基础](https://guides.vcb-s.com/basic-guide-07/) | 对照同一帧，观察暗场、线条、纹理，明确速度、体积和画质之间的取舍 |
| [OpusGang/vstest](https://github.com/OpusGang/vstest)、[Beatrice-Raws 编码脚本](https://github.com/Beatrice-Raws/encode-scripts) | 参考试压比较方法和真实素材的处理差异。不要整套照搬参数或将外部脚本直接加入默认执行链 |
| [Doom9 的 x265 设置讨论](https://forum.doom9.org/archive/index.php/t-186827.html) 和 [4K 画质讨论](https://forum.doom9.org/archive/index.php/t-186479.html) | 上一轮只读到搜索摘要，未核实全文。仅作为暗场和高分段复核的线索，不据此设置强制阈值 |
