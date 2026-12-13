# FlowEncode 项目开发计划

面向维护者的中长期项目规划，记录当前基线、已冻结项与后续阶段目标。尚未完成或待验证的内容不提前写入面向用户的 [README](../README.md) 或发布说明。

## 1. 当前基线（2026-12-13）

- **自动压制止血已完成（提交 `127158a`）**：基于 `7f9afa2` 与 [自动压制执行手册](../.github/auto-compression-execution-plan.md) 完成策略一（低沉没成本止血项）：
  - **覆盖与文件安全（A4）**：确认覆盖绑定到单次冻结的请求实例；未确认覆盖时强制 `OverwriteOutput = false` 并在落盘冲突时保留 `*.recovered.*` 编码产物；移除失败/取消时误删预存零字节目标文件的清理调用；落盘等待支持取消。
  - **脚本输入一致性（A3）**：结构化与回退两条自动压制路径接入 `VapourSynthEncodingInput.Capture`，探测与编码共享同一 `.vpy`/`.py` 快照，任务结束、失败或取消后自动清理。
  - **不兼容后端拦截（A2 最小项）**：在工具探测和运行时预检阶段识别上游 Av1an 1.0（Condor）二进制，直接阻断并提示改用受支持的 `0.6.0-flowencode.1` 或兼容 `0.6.x` 版本，不再静默回退到旧 CLI 或覆盖手动选择。
  - **指标切换防护（B1 最小项）**：抽出 `AutoCompressionTargetScoreState`，切换指标时按范围扩张/收缩顺序通知绑定并拦截重入写回，避免 WinUI `NumberBox` 把高上限指标（如 XPSNR > 100）的旧值夹紧覆盖到 VMAF 等目标。
- **Vship 环境管理与 GPU 成片画质抽检已完成**：
  - **工具链与环境管理**：将 **Vship（VapourSynth GPU 插件 `vs.core.vship`）** 与 **FFVship（独立 CLI）** 纳入工具注册表、离线环境诊断、向导与设置页面；支持手动导入目录（含 CUDA 配套 DLL）或单个 DLL/EXE、手动指定路径、版本与后端（Cuda / Vulkan / HIP）探测，以及仅清理 FlowEncode 导入文件的安全卸载。
  - **普通/并行压制 GPU 画质抽检**：在总览页已完成视频任务的标题栏与右键菜单新增「GPU 画质抽检」入口，支持 `SSIMULACRA2`、`Butteraugli`、`CVVDP` 三项指标、抽样间隔配置、实时进度展示、进程树取消与结果写回任务日志；结果弹窗列出最差帧并可一键跳转到 `VapourSynthPreviewWindow` 的对应帧进行原片/成片 A/B 对比（暂对 `.vpy`/`.py`/`.avs`/`.yuv` 等脚本/裸流输入做前置拦截提示）。
- **验证状态**：Windows x64 Release 主程序与测试工程均 0 警告、0 错误；自动化测试 1034 项全部通过（策略一新增 20 项 + Vship/FFVship 新增 17 项）。

## 2. 短期冻结项（`v0` 线停止重投入）

上游 `rust-av/Av1an` 的 `v0` 分支停留在 `v0.6.0`（`641ce62`），主线 `main` 已全面转向架构与 CLI 完全不兼容的 **California Condor / Andean Condor 1.0.0**。为避免在即将替换的 `v0` 协议上产生沉没成本，原手册中高度绑定 `v0` 的重改项暂行冻结：

- **A1 大规模 `v0` CLI 拼参重构**：Condor 1.0 改用单 JSON 配置与子命令，不再沿用 `v0` 的细粒度命令行开关。
- **A5 FFmpeg 队列适配层扩展**：Condor 1.0 通过原生指标 crate（`av-metrics-vmaf`/`vship`/`fmetrics`）评分，不再依赖 FFmpeg `-thread_queue_size 1024` 滤镜管道。
- **B2 多 worker 并发交错 `probes.log` 文本解析器**：Condor 1.0 原生持久化结构化场景与试压数据。
- **B4 围绕 `v0` 参数组合的大规模默认策略调优**：待 Condor 1.0 指标与 `fast/standard/slow` 策略定型后统一开展。

> **恢复条件**：仅当上游 Condor 1.0 长期停滞超过预期，或项目决定继续长期以 `0.6.0-flowencode.1` 为唯一自动压制后端时，再按 [auto-compression-execution-plan.md](../.github/auto-compression-execution-plan.md) 恢复上述条目。

## 3. 后续开发计划：Av1an Condor 1.0 后端接入与画质工作台演进

### 启动准入门槛（Gate）

截至 2026-12-13，上游 Condor 1.0 核心流水线已合入 `main`，但尚未发布 crates.io 与正式 `v1.0.0` Release，且上游 `Release California Condor` 工作流的 Windows 构建仍在修复中（CI 当前固定 `vapoursynth==79`，尚未对齐 FlowEncode 的 `R82` 基线）。正式立项前需满足以下条件：

1. 上游 `rust-av/Av1an` 的 Windows 发布构建恢复通过，并产出正式 `v1.0.x` 预构建 Windows 发行包（含 `libvship`、`libvmaf`、`fmetrics`、`transnetv2.onnx` 等固定目录布局）。
2. 在本机 `VapourSynth R82` + `Python 3.14` 环境下完成实机冒烟，确认原生 DLL、解码器与脚本输入无 ABI 冲突。
3. 明确机器可读进度方案：评估直接驱动官方 `av1an` 子命令（读 `condor.json` + compact/stderr 日志），还是基于 `andean-condor` Rust 库维护极薄的 headless CLI 输出 JSONL 事件。

### 阶段规划

| 阶段 | 对应扩展编号 | 目标与交付 | 关键依赖与边界 |
| --- | --- | --- | --- |
| **Phase 1：Condor 工具链与隔离 runner** | D7 | 新增独立的 `CondorAv1anRunner` 与 `condor.json` 生成/读取层；在设置与环境诊断中管理 Condor 发行包、原生指标库及 ONNX 模型状态；保留对旧 `v0` 二进制的明确区分与提示 | 不把 Condor 1.0 硬塞进现有 `v0` 参数拼接器；延续既有覆盖保护、临时目录隔离与进程树取消机制 |
| **Phase 2：结构化自动压制流水线** | D7 | 接入 Condor 多步流水线：`init` → `detect-scenes`（含可选 TransNetV2 神经切分）→ `target-quality`（支持 CVVDP、SSIMULACRA2、Butteraugli、VMAF、XPSNR 及 `fast/standard/slow` 策略）→ `encode`（复用已校验分块 checkpoint 恢复）→ `concatenate` | 保留编码器位深/色度/色彩契约检查与成片 FFprobe 兜底校验；沿用 VapourSynth 脚本冻结快照 |
| **Phase 3：成片质检、A/B 对比与单段重压** | B3、D2、D4 | 接入 Condor 原生 `quality-check` 读取逐场景实测分数与精确帧区间；在自动压制完成区展示场景画质列表，一键打开现有 `VapourSynthPreviewWindow` 做原片/成片逐帧 A/B 对比；支持针对劣化片段生成 Condor `zone` 覆写参数并仅重压/重新合并受影响场景 | 成片质检默认可选、可取消，失败或取消不得删除已验证成片；未达标片段不得标示为全片达标 |
| **Phase 4：高级自动化与批量模板** | D1、D3、D5 | 按需评估接入目标区间、`scale-noise`（逐场景颗粒缩放）、`scale-speed`（量化-速度曲线）、`optimize-bitrate`（高码率离群压制）以及跨机器可移植的自动压制模板与批量队列 | 只保存可移植偏好，排除本机探测结果、临时路径和源色彩；不将题材标签映射为强制滤镜 |

## 4. 配套治理与验收约束

- **发布与文档纪律**：遵循 [AGENTS.md](../AGENTS.md) 与 [.github/RELEASING.md](../.github/RELEASING.md)，所有面向用户的中文文案使用 `humanizer-zh` 润色，并保持中英文含义一致；未实机验证通过的功能不写入发布说明。
- **跨平台/本地手测要求**：每次交付 Windows 本地手测构建时，按 [AGENTS.md](../AGENTS.md) 交付解压到下载目录的 x64 Release 便携版并从文件资源管理器验证启动窗口响应。
- **回归基线**：任意阶段合入前须保证普通视频压制、Av1an 并行 CRF、音频转码、蓝光解复用、VapourSynth 编辑器与 A/B 预览的既有自动化测试全部通过，Release 编译保持 0 警告、0 错误。
