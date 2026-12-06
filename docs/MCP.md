# FlowEncode MCP / 本地 AI 接入

FlowEncode 3.x 内置 stdio MCP 桥接程序 `mcp/FlowEncode.Mcp.exe`。任务队列、设置、工具链和进程生命周期均由桌面端统一管理，手动任务与 MCP 任务共用并发上限和输出占用检查。

## 接入 / Connect

1. 安装或解压完整的 FlowEncode 包，保留 `mcp` 目录与主程序的相对位置。
2. 在桌面端设置中开启「本地 MCP 自动化」（默认关闭）。关闭后不再接受新的自动化调用，已接收的任务会继续完成。
3. 运行 `mcp\FlowEncode.Mcp.exe --check` 检查连通性，或将设置页中的配置复制到 MCP 客户端：

```json
{
  "mcpServers": {
    "flowencode": {
      "command": "C:\\Program Files\\FlowEncode\\mcp\\FlowEncode.Mcp.exe"
    }
  }
}
```

请按实际安装路径修改 `command`。开发调试时可通过环境变量 `FLOWENCODE_DESKTOP_EXE` 指定桌面端可执行文件。命名管道仅限当前 Windows 用户和登录会话访问，不开启任何网络监听或远程访问。调用任务类工具时桥接程序会按需启动桌面端，`get_app_status` 不会主动启动。

## 工作流 / Workflow

1. 先调用 `get_capabilities`、`probe_media`，按需调用 `list_templates` 或 `get_default_profile`。
2. 用 `create_video_plan`、`create_audio_plan` 或 `create_task_plan` 生成计划，检查解析后的命令、生效参数、警告与预期输出。
3. 用 `submit_plan(planId, idempotencyKey)` 提交计划并保存这两个值，随后用 `get_task(taskId)` 轮询进度，需要时调用 `cancel_task(taskId)` 或 `retry_task(taskId, newIdempotencyKey)`。

关键行为约定：

- 计划有效期为 15 分钟；源文件、工具、配置或编码设置变化后请重新创建计划。
- 提交后若未收到响应，用相同的 `planId` 和 `idempotencyKey` 重试会返回原任务，不会重复提交（任务已完成或桌面端重启后同样生效）。重试失败或已取消的任务会生成新的 `taskId`。
- MCP 客户端断开后，已接收的任务会继续在桌面端执行；若桌面端退出，未完成任务会在历史记录中标为中断失败，不会自动重跑。
- `list_tasks` 与 `get_task` 统一返回手动与 MCP 任务记录，产物区分媒体文件、诊断日志和保留的临时文件。`get_task.logLines` 返回范围限制为 `0–2000`。
- 所有 MCP 入口的 `overwriteOutput` 默认均为 `false`。`deew` / DDP 模式使用输出**目录**；视频压制、Opus 和 `eac3to` 使用完整输出**文件路径**。普通视频压制仅生成视频基础流，不会自动混流原音频或字幕。

## deew 示例 / Example

`create_audio_plan` 参数示例：

```json
{
  "sourcePath": "D:\\media\\sample.flac",
  "outputPath": "D:\\output\\sample-ddp",
  "mode": "Ddp",
  "deew": { "format": "ddp", "trackIndex": 0, "keepLog": true },
  "overwriteOutput": false
}
```

`deew` 参数与依赖要点：

- **依赖版本**：需要 `deew ≥5.7.3`（推荐 5.8.0）和用户自备的授权 `DEE ≥6.7.0`。解码 TrueHD Atmos 需要 `truehdd ≥0.6.3`，deew 5.8.0 则需要 0.7.1 或更新版本。按任务类型还需要 `harletty ≥0.9.0` 或 `dee_shim ≥0.5.0`。
- **轨道与默认值**：`trackIndex` 从 0 开始计音频轨；省略的选项沿用便携 `config.toml` 配置。
- **仅测响度（`measureOnly`）**：直接测量原音频，不输出媒体文件；忽略编码格式、下混、码率、DRC、dialnorm、相位偏移、低通滤波、环绕 3 dB 衰减和 LFE 设置，同时保留 `warpMode`、`bedConform` 和 `pipeMode`。TrueHD Atmos 测量使用 `truehdd` 和 `dee_measure_loudness`；7.0/7.1 声道源测量还会用到 `dee_shim`。
- **滤波与管线开关**：`noPhaseShift: true` 或 `surroundPhaseShift: false` 对 DD / DDP / DDP Atmos 传递 `-sps off`，`surroundPhaseShift: true` 传递 `-sps on`；`lowPassFilter`（`-lpf`，DD/DDP）、`surround3dbAttenuation`（`-s3a`，DD/DDP/TrueHD）和 `pipeMode`（`-p`：`auto`/`always`/`never`）覆盖对应配置项。当生效配置或 `-s3a on` 会对 5.1/7.1 TrueHD 输出应用 3 dB 环绕衰减时，计划会发出警告（`-s3a off` 可关闭）。
- **空间音频与 AC4 IMS**：`warpMode`（`-wm`：`normal`/`warping`/`prologiciix`/`loro`）与 `bedConform`（`-bc`）适用于 Atmos 格式、`ac4-ims` 与 `measureOnly`。`ddp-atmos`、`thd-atmos`、`ac4-atmos`、`ac4-ims` 对 TrueHD Atmos 源使用 `truehdd`，对 DTS:X 或 Auro-3D 源使用 `harletty`。`ac4-ims` 使用 `dee_ac4ims_encoder`，接受 5.0/5.1/7.0/7.1 声道源或空间音频源，支持 `--ac4-ims-mode`（`general`/`music`，`music` 需搭配 DRC `music_light`），不支持下混、关闭 LFE 和 dialnorm。AC4 Atmos 默认 DRC 为 `none`；普通 AC4 默认 `music_light` 且不接受 `none`。
- **高采样率 TrueHD**：以 96 kHz（含重采样到该采样率）编码 TrueHD 时，无论 DRC 设置如何都需要 `dee_shim`。
- **输出命名与保留文件**：`outputName`（`-on`）和 `outputTemplate`（`-ot`）用于自定义输出文件名，两者互斥且不可与 `measureOnly` 同用。省略时使用配置文件中的模板（5.8.0 为 `[defaults].output_template`，旧版为 `[output].template`），计划阶段会预先解析最终文件名。`keepTemp` 保留中间文件，`keepLog` 保存诊断日志。
- **响度遥测**：音频任务快照的 `audioTelemetry.loudnessMetrics` 在可用时提供 `gating`（`dialogue` / `level`）、`speechPercent`、`programLoudnessLkfs`（LKFS）、`loudnessRangeLu`（LU）和 `truePeakDbtp`（dBTP），与取整后的 `deewDb` 独立保存并在重启后保留；缺失字段为 `null`。仅测响度结果可低于 `-31 dB`，不受编码器 dialnorm 范围限制。

## Tool list

`get_app_status`, `launch_desktop_app`, `get_capabilities`, `probe_media`, `list_templates`, `get_default_profile`, `create_video_plan`, `create_audio_plan`, `create_task_plan`, `submit_plan`, `list_tasks`, `get_task`, `cancel_task`, `retry_task`, `scan_bluray_disc`, `scan_bluray_playlist`.

`create_task_plan` 接收带类型的 `TaskWorkload`，覆盖 Video、Audio、BluRay 和 AutoCompression。创建 BluRay 计划前，需先调用 `scan_bluray_disc` 和 `scan_bluray_playlist` 获取实际的播放列表与轨道记录；BluRay 与 AutoCompression 任务需已配置对应的本地依赖工具。

## Diagnostics

- `automation_disabled`：桌面端设置中的「本地 MCP 自动化」处于关闭状态。
- `not_found`：指定的任务或计划不存在。
- 过期计划、缺失依赖和输出冲突会在创建计划或入队前校验阶段被拒绝。
- 桥接程序仅将 MCP JSON-RPC 写入 `stdout`，诊断信息写入 `stderr`。
