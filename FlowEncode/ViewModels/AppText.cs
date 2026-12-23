using System;
using System.IO;
using FlowEncode.Application;
using FlowEncode.Domain;

namespace FlowEncode.ViewModels;

public sealed class AppText
{
    public AppText(AppLanguage language)
    {
        Language = language;
    }

    public AppLanguage Language { get; }

    public bool IsChinese => Language == AppLanguage.Chinese;

    public string NavDashboard => Pick("工作台", "Dashboard");
    public string NavOverview => Pick("视频压制", "Video Encode");
    public string NavTemplates => Pick("模板库", "Templates");
    public string NavSettings => Pick("设置", "Settings");
    public string NavAutoCompression => Pick("自动压制", "Auto Encode");
    public string NavAudioProcessing => Pick("音频转码", "Audio Transcode");
    public string NavBluRayDemux => Pick("解复用", "Demux");
    public string NavVapourSynthWorkspace => "VapourSynth";
    public string DashboardDemuxCardDescription => Pick(
        "扫描蓝光目录，选择播放列表与轨道，导出视频、音频和字幕。",
        "Scan a Blu-ray folder, choose a playlist and tracks, then export video, audio, and subtitles.");
    public string DashboardVapourSynthCardDescription => Pick(
        "编辑和预览 VapourSynth 脚本。",
        "Edit and preview VapourSynth scripts.");
    public string DashboardVideoEncodeCardDescription => Pick(
        "配置输入输出、编码参数和任务队列，处理常规视频压制任务。",
        "Configure source, output, encoding parameters, and the job queue for standard video encode tasks.");
    public string DashboardAudioTranscodeCardDescription => Pick(
        "独立处理 FLAC、DDP、Opus 等音频转码流程。",
        "Run standalone audio transcode workflows for FLAC, DDP, Opus, and related formats.");
    public string DashboardAutoCompressionCardDescription => Pick(
        "基于 Av1an 的目标质量流程，自动搜索合适的编码参数。",
        "Use Av1an target-quality mode to search for suitable encoding parameters automatically.");
    public string DashboardSettingsCardDescription => Pick(
        "查看环境与依赖状态，管理主题、语言、更新和首启引导。",
        "Review environment readiness, then manage theme, language, updates, and first-run guidance.");
    public string StatusLabel => Pick("状态", "Status");
    public string ComposerTitle => Pick("新建任务", "New Job");
    public string SourceHeader => Pick("输入源", "Source");
    public string SourcePlaceholder => InputSourceSupport.PlaceholderExamples;
    public string SupportedSourceFileTypeDescription(string pattern) => Pick($"支持的输入文件 ({pattern})", $"Supported source files ({pattern})");
    public string SupportedAudioFileTypeDescription(string pattern) => Pick($"音频文件 ({pattern})", $"Audio files ({pattern})");
    public string AllFilesTypeDescription => Pick("所有文件 (*.*)", "All files (*.*)");
    public string BrowseButton => Pick("浏览", "Browse");
    public string DragDropScriptOverlayTitle => Pick("拖放脚本以打开", "Drop a script to open it");
    public string DragDropScriptOverlayHint => Pick("支持 .vpy 和 .py 文件", "Supports .vpy and .py files");
    public string DragDropVideoOverlayTitle => Pick("拖放视频以压制", "Drop a video to encode");
    public string DragDropVideoOverlayHint => Pick("支持 .mkv / .mp4 / .avi / .flv / .y4m / .yuv / .avs", "Supports .mkv / .mp4 / .avi / .flv / .y4m / .yuv / .avs");
    public string DragDropVapourSynthVideoOverlayTitle => Pick("拖入视频以创建 VPY", "Drop a video to create a VPY script");
    public string DragDropVapourSynthVideoOverlayHint => Pick("支持 MKV、AVC、HEVC、VC-1、IVF 等", "Supports MKV, AVC, HEVC, VC-1, IVF, and other formats");
    public string DragDropCompareVideoOverlayTitle => Pick("拖放两个视频以直接对比", "Drop two videos to compare");
    public string DragDropCompareVideoOverlayHint => Pick("将自动打开预览窗口对比两个画面，无需手动编写 .vpy 脚本", "Open both videos directly in preview compare mode without writing a .vpy script");
    public string DragDropAudioOverlayTitle => Pick("拖放音频以转码", "Drop an audio file to transcode");
    public string DragDropAudioOverlayHint => Pick("支持 .flac / .wav / .thd / .truehd / .dts / .mka 等", "Supports .flac / .wav / .thd / .truehd / .dts / .mka, etc.");
    public string DragDropBluRayOverlayTitle => Pick("拖放蓝光目录以解复用", "Drop a Blu-ray folder to demux");
    public string DragDropBluRayOverlayHint => Pick("支持包含 BDMV 的蓝光目录", "Supports Blu-ray folders containing BDMV");
    public string DragDropDemuxMkvOverlayTitle => Pick("拖放 MKV 文件以解复用", "Drop an MKV file to demux");
    public string DragDropDemuxMkvOverlayHint => Pick("使用当前 eac3to 后端读取轨道", "Uses the active eac3to backend to read tracks");
    public string OutputDirectoryHeader => Pick("输出目录", "Output Directory");
    public string OpenOutputFolderButton => Pick("打开输出目录", "Open Output Folder");
    public string OpenOutputFolderErrorTitle => Pick("无法打开输出目录", "Can't Open Output Folder");
    public string OutputFolderUnavailable(string path) =>
        Pick($"文件夹不存在或无法访问。\n{path}", $"The folder doesn't exist or can't be accessed.\n{path}");
    public string SaveAsButton => Pick("另存为", "Save as");
    public string ChooseFolderButton => Pick("选择目录", "Choose Folder");
    public string OutputPreviewPlaceholder => Pick("最终输出：等待输入源和输出目录。", "Final Output: waiting for source and output directory.");
    public string OutputPreviewText(string outputPath) =>
        IsChinese ? $"最终输出：{outputPath}" : $"Final Output: {outputPath}";
    public string OutputPreviewRunningConflict(string runningJobName, string outputPath) =>
        IsChinese
            ? $"最终输出冲突：运行中的任务「{runningJobName}」正在使用 {outputPath}。请等待该任务完成，或调整参数生成新的输出名。"
            : $"Final Output Conflict: running job \"{runningJobName}\" is using {outputPath}. Wait for it to finish, or adjust parameters to generate a different output name.";
    public string QueueButton => Pick("加入队列", "Queue");
    public string QueueAndStartButton => Pick("加入队列并开始", "Queue and Start");
    public string EncoderHeader => Pick("编码器", "Encoder");
    public string RateControlHeader => Pick("码率控制", "Rate Control");
    public string PresetHeader => "Preset";
    public string TuneHeader => "Tune";
    public string ProfileHeader => "Profile";
    public string OutputFormatHeader => Pick("输出容器", "Container");
    public string OverviewAdvancedOptionsHeader => Pick("输出与高级选项", "Output & Advanced");
    public string AdditionalArgumentsHeader => Pick("自定义参数", "Custom Arguments");
    public string VideoEncodingModeHeader => Pick("压制方式", "Encoding Mode");
    public string TraditionalVideoEncodingMode => Pick("传统单进程压制", "Traditional single-process encode");
    public string Av1anParallelVideoMode => Pick("Av1an 分块并行压制", "Av1an chunked parallel encode");
    public string Av1anParallelWorkersHeader => Pick("并发数 (0 = 自动)", "Workers (0 = Auto)");
    public string UhdArgumentsHeader => Pick("x265 HDR 参数", "x265 HDR Arguments");
    public string UhdArgumentsPlaceholder => Pick(
        "例如：--master-display \"G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)\"",
        "Example: --master-display \"G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)\"");
    public string ImportHdrButton => Pick("导入 HDR", "Import HDR");
    public string ImportHdrToolTip => Pick("从 BDInfo / MediaInfo 文本解析 HDR 参数", "Parse HDR arguments from BDInfo / MediaInfo text");
    public string ImportHdrDialogTitle => Pick("导入 HDR 信息", "Import HDR Information");
    public string ImportHdrDialogDescription => Pick("粘贴 BDInfo 或 MediaInfo 的 HDR 相关文本。", "Paste the HDR-related text from BDInfo or MediaInfo.");
    public string ImportHdrDialogPlaceholder => Pick("支持常见的 BDInfo / MediaInfo 英文文本格式。", "Supports common BDInfo / MediaInfo English text formats.");
    public string HdrParametersImportedStatus => Pick("已写入 HDR 参数。", "HDR arguments were imported.");
    public string HdrImportFailedStatus => Pick("未识别到可用的 HDR 信息。", "No usable HDR information was detected.");
    public string LoadTemplateButton => Pick("载入模板", "Load Template");
    public string TemplateNameHeader => Pick("模板名称", "Template Name");
    public string TemplateNotesHeader => Pick("模板备注", "Notes");
    public string NotesHeader => Pick("备注", "Notes");
    public string SaveCurrentConfigurationButton => Pick("保存当前配置", "Save Current Configuration");
    public string LoadTemplateDialogTitle => Pick("载入模板", "Load Template");
    public string TemplateFileTypeDescription => Pick("FlowEncode 模板 (*.profile)", "FlowEncode Template (*.profile)");
    public string TemplateExportUnavailableMessage => Pick(
        "请先选择一个有效模板并填写模板名称，然后再导出。",
        "Select a valid template and provide a template name before exporting.");
    public string CommandPreviewTitle => Pick("命令预览", "Command Preview");
    public string CommandPreviewCopyButton => Pick("复制命令", "Copy Command");
    public string CommandPreviewEmptyPlaceholder => Pick("当前还没有可显示的命令。", "No command is available yet.");
    public string CommandPreviewCopiedStatus => Pick("命令已复制。", "Command copied.");
    public string CommandPreviewCopyUnavailableStatus => Pick("当前没有可复制的命令。", "No command is available to copy.");
    public string CommandPreviewCopyFailedStatus(string detail) =>
        IsChinese ? $"复制命令失败：{detail}" : $"Copying the command failed: {detail}";
    public string QueueTaskColumn => Pick("任务", "Job");
    public string QueueCodecCrfColumn => Pick("编码 / 码控", "Codec / Rate");
    public string QueueStatusColumn => Pick("状态", "Status");
    public string QueueOverviewTitle => Pick("队列概览", "Queue Overview");
    public string QueueProgressColumn => Pick("进度", "Progress");
    public string EmptyQueue => Pick("暂无任务", "No Jobs");
    public string AutoCompressionTitle => Pick("自动压制", "Auto Encode");
    public string AudioProcessingTitle => Pick("音频转码", "Audio Transcode");
    public string BluRayDemuxTitle => Pick("蓝光 / MKV 解复用", "Blu-ray / MKV Demux");
    public string BluRayDemuxBackendHeader => Pick("解复用后端", "Backend");
    public string BluRayDemuxScanButton => Pick("扫描源", "Scan Source");
    public string BluRayPlaylistListTitle => Pick("播放列表 / MKV 文件", "Playlists / MKV Files");
    public string BluRaySelectAllTracksButton => Pick("全部勾选", "Select All");
    public string BluRayInvertTracksButton => Pick("反选", "Invert");
    public string BluRayDemuxStartButton => Pick("开始解复用", "Start Demux");
    public string BluRayDemuxCancelButton => Pick("取消解复用", "Cancel Demux");
    public string BluRayDemuxClearButton => Pick("清空任务", "Clear Task");
    public string BluRayDemuxStatusTitle => Pick("任务状态", "Task Status");
    public string BluRayDemuxCommandTitle => Pick("解复用命令", "Demux Command");
    public string BluRayDemuxLogTitle => Pick("解复用日志", "Demux Log");
    public string BluRayDemuxCommandPlaceholder => Pick("扫描并选择轨道后，这里会显示最终执行命令。", "The resolved command appears after scanning and selecting tracks.");
    public string BluRayDemuxLogPlaceholder => Pick("开始任务后显示实时日志。", "Live log appears after start.");
    public string BluRayDemuxProgressActiveLabel => Pick("解复用中...", "Demuxing...");
    public string BluRayDemuxAnalyzePhaseLabel => Pick("分析阶段", "Analyze");
    public string BluRayDemuxProcessPhaseLabel => Pick("解复用阶段", "Process");
    public string AudioWorkflowHeader => Pick("转码器", "Encoder");
    public string AudioEac3ToOutputFormatHeader => Pick("目标格式", "Target Format");
    public string AudioEac3ToAdditionalArgumentsHeader => Pick("额外参数", "Extra Arguments");
    public string AudioEac3ToAdditionalArgumentsPlaceholder => Pick("可选：-down16 -mono", "Optional: -down16 -mono");
    public string AudioOpusBitrateHeader => Pick("Opus 码率", "Opus Bitrate");
    public string AudioOpusNoAdvancedOptionsHint => Pick("Opus 的码率和环绕映射已显示在主页面，无需额外设置。", "Opus bitrate and surround mapping are available on the main page. No additional settings are needed.");
    public string AudioOpusMappingFamilyHeader => Pick("环绕映射", "Surround Mapping");
    public string AudioOpusMappingFamilyTooltip => Pick(
        "开启：改用 FFmpeg libopus（-mapping_family 1）以正确保留 5.1/7.1 环绕声道映射；关闭：使用 opusenc 默认映射。立体声建议关闭，5.1/7.1 建议开启。",
        "On: encode via FFmpeg libopus (-mapping_family 1) for Vorbis 5.1/7.1 surround channel mapping. Off: use opusenc with standard mapping. Leave off for stereo; enable for 5.1/7.1.");
    public string AudioProcessingStartButton => Pick("开始转码", "Start Transcode");
    public string AudioProcessingCancelButton => Pick("取消转码", "Cancel Transcode");
    public string AudioProcessingDeleteButton => Pick("删除任务", "Delete Task");
    public string AudioProcessingStatusTitle => Pick("任务状态", "Task Status");
    public string AudioProcessingCommandTitle => Pick("音频命令", "Audio Command");
    public string AudioProcessingLogTitle => Pick("音频日志", "Audio Log");
    public string AudioProcessingCommandPlaceholder => Pick("输入源与工作流就绪后，这里会显示最终执行命令。", "The resolved command appears when the source and workflow are ready.");
    public string AudioProcessingLogPlaceholder => Pick("开始任务后显示实时日志。", "Live log appears after start.");
    public string AudioProcessingProgressActiveLabel => Pick("转码中…", "Transcoding...");
    public string AudioProcessingDdpWarmupHint => Pick("FFmpeg 正在准备源文件，请稍候…", "FFmpeg is preparing the source. Please wait...");
    public string AudioProcessingProgressIndeterminateHint => Pick("当前阶段暂时无法准确计算进度，任务仍在运行。", "This stage has no reliable percentage yet. The task is still running.");
    public string AutoCompressionMetricHeader => Pick("画质指标", "Target Metric");
    public string BluRayDemuxScanStepTitle => Pick("1. 扫描与播放列表", "1. Scan & Playlists");
    public string BluRayDemuxExportStepTitle => Pick("2. 选择轨道与导出", "2. Choose Tracks & Export");
    public string AutoCompressionTargetVmafHeader => Pick("目标分数", "Target Score");
    public string AutoCompressionProbesHeader => Pick("每段试压上限", "Max Probes per Chunk");
    public string AutoCompressionProbesShortLabel => Pick("试压", "Probes");
    public string AutoCompressionWorkersHeader => Pick("并发数 (0 = 自动)", "Workers (0 = Auto)");
    public string AutoCompressionWorkersShortLabel => Pick("并发", "Workers");
    public string AutoCompressionSmallParametersHeader => Pick("编码器参数 (--video-params)", "Encoder Args (--video-params)");
    public string AutoCompressionVideoPlaceholder => Pick("可填写 preset 等参数，Av1an 会按场景自动搜索质量参数。", "Enter preset or tuning options. Av1an searches quality per scene.");
    public string AutoCompressionAdvancedHeader => Pick("高级探测 / 后端参数", "Advanced Probing / Backend Args");
    public string AutoCompressionBackendArgumentsHeader => Pick("Av1an 附加参数", "Av1an Extra Args");
    public string AutoCompressionBackendArgumentsPlaceholder => "--chunk-method lsmash --concat mkvmerge";
    public string AutoCompressionProbingRateHeader => Pick("抽帧间隔 (--probing-rate)", "Probing Rate (--probing-rate)");
    public string AutoCompressionProbeResolutionHeader => Pick("探测分辨率 (--probe-res)", "Probe Resolution (--probe-res)");
    public string AutoCompressionProbeResolutionPlaceholder => Pick("如 1280x720，仅用于评分", "e.g. 1280x720, scoring only");
    public string AutoCompressionProbingStatisticHeader => Pick("帧分数统计 (--probing-stat)", "Probing Statistic (--probing-stat)");
    public string AutoCompressionInterpolationMethodHeader => Pick("插值方法 (--interp-method)", "Interpolation Method (--interp-method)");
    public string AutoCompressionQuantizerRangeHeader => Pick("量化搜索范围 (--qp-range)", "Quantizer Range (--qp-range)");
    public string AutoCompressionQuantizerRangePlaceholder => Pick("如 16-28，留空用后端默认值", "e.g. 16-28, blank for backend defaults");
    public string AutoCompressionCopyVideoParameters => Pick("试压时使用正式编码参数", "Use final encoder arguments for probes");
    public string AutoCompressionCopyHint => Pick("试压可能更慢。启用颗粒合成时，分数可能受影响。", "Probes may take longer. Grain synthesis can affect scores.");
    public string AutoCompressionMetricGuidance(AutoCompressionMetric metric, string statistic, bool subsampled, bool fewProbes)
    {
        var inverse = AutoCompressionMetricSelection.LowerIsBetter(metric);
        var hint = metric switch
        {
            AutoCompressionMetric.Vmaf => Pick("分数越高越好，最高 100。建议对照原片检查暗场和颗粒。", "Higher is better, up to 100. Compare dark scenes and grain with the source."),
            AutoCompressionMetric.Ssimulacra2 => Pick("分数越高越好，上限 100（常见目标 70–90）。需要 Vship 或 VSZip。", "Higher is better, up to 100 (typical targets: 70–90). Requires Vship or VSZip."),
            AutoCompressionMetric.Xpsnr or AutoCompressionMetric.XpsnrWeighted => subsampled
                ? Pick("分数越高越好。抽帧需要 VSZip R7 或更新版。", "Higher is better. Subsampling needs VSZip R7 or newer.")
                : Pick("分数越高越好。逐帧评分需要 FFmpeg 的 xpsnr 滤镜。", "Higher is better. Full-frame scoring requires the FFmpeg xpsnr filter."),
            AutoCompressionMetric.ButteraugliInf => Pick("分数越低越好。需要 Vship 或 Julek 插件。", "Lower is better. Requires Vship or Julek."),
            AutoCompressionMetric.Butteraugli3 => Pick("分数越低越好。需要 Vship。", "Lower is better. Requires Vship."),
            _ => string.Empty
        };
        hint += statistic switch
        {
            "percentile" => inverse ? Pick(" 按第 95 百分位评分。", " Uses the 95th percentile.") : Pick(" 按第 5 百分位评分。", " Uses the 5th percentile."),
            "standard-deviation" => inverse ? Pick(" 按均值加一个标准差评分。", " Uses mean + 1σ.") : Pick(" 按均值减一个标准差评分。", " Uses mean − 1σ."),
            "harmonic" when inverse || metric == AutoCompressionMetric.Ssimulacra2 => Pick(" 调和平均可能低估画质损失，建议选 Auto。", " Harmonic mean can understate quality loss. Consider Auto."),
            _ => string.Empty
        };
        if (subsampled) hint += Pick(" 抽帧可能漏掉短暂的画质下降。", " Subsampling can miss brief quality drops.");
        if (fewProbes) hint += Pick(" 建议每段至少允许试压 4 次。", " Allow at least 4 probes per chunk.");
        return hint;
    }
    public string AutoCompressionStartButton => Pick("开始自动压制", "Start Auto Encode");
    public string AutoCompressionCancelButton => Pick("取消自动压制", "Cancel Auto Encode");
    public string AutoCompressionStatusTitle => Pick("任务状态", "Task Status");
    public string AutoCompressionCommandTitle => Pick("执行计划", "Execution Plan");
    public string AutoCompressionLogTitle => Pick("后端日志", "Backend Log");
    public string AutoCompressionCommandPlaceholder => Pick("开始任务后显示当前后端执行计划。", "The active backend execution plan appears after start.");
    public string AutoCompressionLogPlaceholder => Pick("开始任务后显示实时日志。", "Live log appears after start.");
    public string AutoCompressionProgressActiveLabel => Pick("压制中…", "Encoding...");
    public string AutoCompressionProgressIndeterminateHint => Pick("当前阶段暂无法计算百分比，任务仍在执行。", "This stage has no reliable percentage yet. The task is still running.");
    public string JobLogTitle => Pick("任务日志", "Job Log");
    public string JobLogPlaceholder => Pick("选择任务后，这里显示日志输出。", "Job output appears here after you select a job.");
    public string TemplateLibraryTitle => Pick("模板库", "Template Library");
    public string TemplateSearchPlaceholder => Pick("搜索模板名称", "Search templates");
    public string TemplateEmptyLibraryTitle => Pick("还没有模板", "No templates yet");
    public string TemplateEmptyLibraryDescription => Pick("新建模板后会显示在这里。", "New templates will appear here.");
    public string TemplateSearchEmptyTitle => Pick("未找到匹配模板", "No matching templates");
    public string TemplateSearchEmptyDescription => Pick("尝试其他名称，或清除搜索后查看全部模板。", "Try a different name or clear the search to see all templates.");
    public string ClearTemplateSearchButton => Pick("清除搜索", "Clear search");
    public string TemplateModifiedLabel => Pick("已修改", "Modified");
    public string TemplateEditorTitle => Pick("模板编辑", "Template Editor");
    public string VapourSynthWorkspaceTitle => "VapourSynth";
    public string VapourSynthOpenButton => Pick("打开", "Open");
    public string VapourSynthRepairAnalyzeButton => Pick("自动检测", "Detect Issues");
    public string VapourSynthRepairDeepButton => Pick("深度扫描", "Deep Scan");
    public string VapourSynthRepairPlaylistButton => Pick("检查蓝光接缝", "Check Blu-ray Seams");
    public string VapourSynthRepairPlaylistType => Pick("蓝光播放列表（MPLS）", "Blu-ray Playlist (MPLS)");
    public string VapourSynthRepairPlaylistMismatch => Pick("这个播放列表没有可用的接缝，或时长与当前输出不匹配。", "This playlist has no usable seams or its duration differs from the current output.");
    public string VapourSynthRepairDeepStatus => Pick("正在逐帧检查解码、闪帧和冻结…", "Scanning every frame for decode errors, flashes, and freezes...");
    public string VapourSynthRepairDeepSummary(int frames, int chapters, int seams) => Pick($"已逐帧检查 {frames} 帧，覆盖 {chapters} 个章节边界和 {seams} 个播放列表接缝。点时间戳查看异常。", $"Checked {frames} frames, including {chapters} chapter boundaries and {seams} playlist seams. Select a timestamp to inspect a finding.");
    public string VapourSynthRepairSampleSummary(int frames, int windows, int chapters, int output) => Pick($"已检查输出 {output} 的 {windows} 段和 {frames} 个取样帧，覆盖 {chapters} 个章节边界。点时间戳预览，勾选要写入脚本的修复。", $"Checked {windows} windows and {frames} sample frames in output {output}, covering {chapters} chapter boundaries. Select a timestamp to preview or select a fix to add it to the script.");
    public string VapourSynthRepairTruncated => Pick("异常较多，显示前 500 条。", "Showing the first 500 findings.");
    public string VapourSynthRepairPgs => Pick("原片含 PGS 字幕。裁切前请确认字幕位置。", "The source contains PGS subtitles. Check their placement before cropping.");
    public string VapourSynthRepairFieldsUnavailable => Pick("场序检测未完成，请检查 FFmpeg。", "Field detection did not complete. Check FFmpeg.");
    public string VapourSynthRepairRegion(int x1, int y1, int x2, int y2) => Pick($"疑似区域（原片像素）({x1}, {y1})–({x2}, {y2})", $"Suspected region (source pixels) ({x1}, {y1})–({x2}, {y2})");
    public string VapourSynthRepairMoreRanges(string ranges, int count) => Pick($"{ranges} 等 {count} 段", $"{ranges} and more ({count} ranges)");
    public string VapourSynthRepairScope(string scope, int hits, int samples) => scope switch
    {
        "widespread" => Pick($"跨片反复出现 · {hits}/{samples} 个样本", $"Recurring across the video · {hits}/{samples} samples"),
        "local" => Pick($"集中在部分区间 · {hits}/{samples} 个样本", $"Concentrated in some intervals · {hits}/{samples} samples"),
        _ => Pick($"范围证据不足 · {hits}/{samples} 个样本", $"Insufficient coverage · {hits}/{samples} samples")
    };
    public string VapourSynthRepairFinding(string kind) => kind switch
    {
        "subtitle" => Pick("疑似字幕占用黑边，已暂停裁切建议", "Possible subtitles in the border. Cropping is paused."),
        "variable-crop" => Pick("疑似变画幅", "Possible Aspect Ratio Changes"),
        "telecine" => Pick("疑似 3:2 下拉 (Telecine)", "Possible 3:2 Telecine"),
        "interlace" => Pick("疑似隔行梳齿", "Possible Interlacing"),
        "freeze" => Pick("疑似冻结或重复帧", "Possible Freeze or Duplicate Frames"),
        "duplicate" => Pick("运动画面中的疑似重复帧", "Possible Duplicate Frames Within Motion"),
        "black-run" => Pick("疑似异常短黑场", "Possible Abnormally Short Black Segment"),
        "flash" => Pick("疑似异常闪帧", "Possible Isolated Flash"),
        "decode" => Pick("帧解码失败", "Frame Decode Error"),
        "seam" => Pick("章节边界画面突变", "Abrupt Change at Chapter Boundary"),
        "playlist-seam" => Pick("蓝光播放列表接缝画面突变", "Abrupt Change at Blu-ray Playlist Seam"),
        "block" => Pick("疑似压缩块或画质骤降", "Possible Blocking or Abrupt Quality Drop"),
        "ring" => Pick("疑似振铃或锐化光晕", "Possible Ringing or Sharpening Halo"),
        "chroma" => Pick("疑似色度偏移", "Possible Chroma Shift"),
        "chroma-edge" => Pick("疑似色度脏边", "Possible Chroma Border Artifacts"),
        "native" => Pick("疑似放大源", "Possible Upscaled Source"),
        _ => kind
    };
    public string VapourSynthRepairEvidence(string evidence, double? value, int? total) => evidence switch
    {
        "border-consensus" => Pick($"按 {value:0} 个样帧的共有边界裁切。", $"Uses borders shared by {value:0} sample frames."),
        "edge-consensus" => Pick($"在 {total} 个样帧中，{value:0} 帧的相同边缘出现亮线或暗线。", $"The same bright or dark edge appeared in {value:0} of {total} samples."),
        "bright-margin" => Pick("在暗色边缘检测到成行的亮像素。", "Found rows of bright pixels in a dark margin."),
        "aspect-change" => Pick($"不同样帧的边界总宽度相差 {value:0} 像素。", $"Combined border widths differ by {value:0} px between samples."),
        "staircase" => Pick($"最明显的样帧有 {value:0} 处斜线呈阶梯状。", $"The strongest sample contains {value:0} diagonal stair-step patches."),
        "cambi-pq" or "cambi-sdr" => $"CAMBI {(evidence == "cambi-pq" ? "PQ" : "SDR")} {value:0.00}",
        "idet-tff" or "idet-bff" => Pick($"idet 在 {total} 帧中判定 {value:0} 帧为{(evidence == "idet-tff" ? "顶场优先" : "底场优先")}。", $"idet marked {value:0} of {total} frames as {(evidence == "idet-tff" ? "top" : "bottom")} field first."),
        "cadence" or "cadence-vivtc" => Pick($"在 {total} 帧中检测到 {value:0} 个符合五帧节奏的重复场。{(evidence == "cadence-vivtc" ? "已用 VIVTC 复核。" : "")}", $"Found {value:0} repeated fields in a five-frame pattern across {total} frames.{(evidence == "cadence-vivtc" ? " Checked with VIVTC." : "")}"),
        "freeze" or "duplicate" => Pick("连续画面的亮度几乎相同。", "Adjacent frames have nearly identical luma."),
        "black-run" => Pick("连续几帧接近全黑，随后恢复画面。", "A short run of nearly black frames is followed by picture content."),
        "decode" => Pick("VapourSynth 请求该帧时出错。", "VapourSynth failed to read this frame."),
        "ring" => Pick($"强边缘两侧检测到 {value:0} 处亮度过冲。", $"Found {value:0} overshoots next to strong edges."),
        "chroma" => Pick($"多条边缘的亮度和色度位置相差约 {value:0.0} 像素。", $"Luma and chroma edges are separated by about {value:0.0} px."),
        "chroma-edge1" or "chroma-edge2" => Pick($"{value:0} 个样帧的 {(evidence == "chroma-edge1" ? "U" : "V")} 平面在同一边缘出现异常。", $"The {(evidence == "chroma-edge1" ? "U" : "V")} plane shows an anomaly along the same edge in {value:0} samples."),
        "native" => Pick($"逆缩放误差的候选高度为 {value:0} 像素。", $"Descale error suggests a candidate height of {value:0} px."),
        "block" => Pick($"检测到规则的块边界，强度约为对照的 {value:0.0} 倍。", $"Detected regular block boundaries at about {value:0.0}× the baseline."),
        _ => Pick($"相邻画面的亮度差异为 {value:0.0}。", $"Adjacent frame luma difference was {value:0.0}.")
    };
    public string VapourSynthRepairScanningStatus => Pick("正在抽样检查画面…", "Analyzing sample frames...");
    public string VapourSynthRepairValidatingStatus => Pick("正在测试所选修复…", "Testing the selected repairs...");
    public string VapourSynthRepairTitle => Pick("画面修复建议", "Picture Repair Suggestions");
    public string VapourSynthRepairNoSuggestions => Pick("抽样画面里没有找到可建议修复的问题。", "The sampled frames yielded no repair suggestions.");
    public string VapourSynthRepairVariableCrop => Pick("抽样帧的黑边宽度不一致。裁切建议只采用共有的黑边范围。", "Border widths vary across samples. Any crop uses only the border area common to the samples.");
    public string VapourSynthRepairBandingUnavailable => Pick("CAMBI 无法分析此片的色带。", "CAMBI could not analyze banding in this clip.");
    public string VapourSynthRepairCrop => Pick("裁掉黑边", "Crop Black Borders");
    public string VapourSynthRepairEdge => Pick("修复疑似脏边", "Fix Suspected Dirty Borders");
    public string VapourSynthRepairEdgeNeedsCrop => Pick("这项修复需要先裁掉黑边。", "This repair requires cropping the black borders first.");
    public string VapourSynthRepairCropVerified => Pick("对比取样帧的边界已用 AutoCrop 复核。", "AutoCrop corroborated the borders on the comparison frames.");
    public string VapourSynthRepairAa => Pick("试用抗锯齿（AA）", "Try Anti-Aliasing (AA)");
    public string VapourSynthRepairDeband => Pick("试用轻度去色带", "Try Mild Debanding");
    public string VapourSynthRepairManual => Pick("手动试滤镜", "Try Filters Manually");
    public string VapourSynthRepairCas => Pick("轻度锐化（CAS）", "Mild Sharpening (CAS)");
    public string VapourSynthRepairDedot => Pick("减轻彩虹纹和边缘爬点（DeDot）", "Reduce Rainbows and Dot Crawl (DeDot)");
    public string VapourSynthRepairEdges(int left, int top, int right, int bottom) => IsChinese
        ? $"左 {left} · 上 {top} · 右 {right} · 下 {bottom} 像素"
        : $"Left {left} · Top {top} · Right {right} · Bottom {bottom} px";
    public string VapourSynthRepairCropRemainder => Pick("按色度采样对齐裁切，再补齐剩余黑边并缩放。", "Crop on the chroma grid, then fill the remaining border pixels and resize.");
    public string VapourSynthRepairFilterUnavailable => Pick("这个滤镜未能出帧。", "This filter could not render a frame.");
    public string VapourSynthRepairDraft => Pick("VPY 草稿", "VPY Draft");
    public string VapourSynthRepairDraftEmpty => Pick("勾选修复以生成脚本", "Select a repair to generate the script");
    public string VapourSynthRepairCopy => Pick("复制脚本", "Copy Script");
    public string VapourSynthRepairInsert => Pick("插回原 VPY", "Insert Into Original VPY");
    public string VapourSynthRepairCopied => Pick("已复制 VPY 脚本。", "Copied the VPY script.");
    public string VapourSynthRepairInserted => Pick("已将所选修复插回原脚本。", "Inserted the selected repairs into the original script.");
    public string VapourSynthRepairScriptChanged => Pick("原脚本已关闭或有改动。请重新检测后再插入。", "The original script was closed or changed. Run detection again before inserting.");
    public string VapourSynthRepairBefore => Pick("处理前", "Before");
    public string VapourSynthRepairAfter => Pick("处理后", "After");
    public string VapourSynthRepairPreviewFailed => Pick("无法打开这项修复的对比预览。", "Could not open the comparison for this repair.");
    public string VapourSynthRepairPreviewLoading => Pick("正在打开对比…", "Opening comparison...");
    public string VapourSynthReloadButton => Pick("重新加载", "Reload");
    public string VapourSynthFindButton => Pick("查找", "Find");
    public string VapourSynthReplaceButton => Pick("替换", "Replace");
    public string VapourSynthGoToButton => Pick("跳转行", "Go to Line");
    public string VapourSynthUndoButton => Pick("撤销", "Undo");
    public string VapourSynthRedoButton => Pick("重做", "Redo");
    public string VapourSynthPreviewButton => Pick("预览 F5", "Preview F5");
    public string VapourSynthEncodeButton => Pick("压制 F9", "Encode F9");
    public string VapourSynthSmartInsertButton => Pick("智能插入", "Smart Insert");
    public string VapourSynthSmartCategoryDepthColor => Pick("位深与色彩", "Depth & Color");
    public string VapourSynthSmartCategoryCropEdge => Pick("裁切与修边", "Crop & Edge");
    public string VapourSynthSmartCategoryDeinterlace => Pick("反交错与 IVTC", "Deinterlace & IVTC");
    public string VapourSynthSmartCategoryDebandGrain => Pick("去色带与加噪", "Deband & Grain");
    public string VapourSynthSmartCategoryDenoise => Pick("降噪", "Denoise");
    public string VapourSynthSmartCategoryAaScale => Pick("抗锯齿 / 去光晕 / 缩放", "AA / Dehalo / Scale");
    public string VapourSynthSmartCategoryMaskDebug => Pick("遮罩 / 替换 / 调试", "Mask / Scening / Debug");
    public string VapourSynthSmartSamplingItem => Pick("样片取样", "Clip Sampling");
    public string VapourSynthSmartSamplingComment => Pick(
        "取样参数以帧为单位。将下方开关改为 False 可恢复整片输出。",
        "Sampling options are in frames. Set the switch below to False to restore full-length output.");
    public string VapourSynthSmartSamplingEnabledStatus => Pick(
        "已切换到样片输出。按 F9 试压，再点一次「样片取样」可恢复整片。",
        "Switched to sample output. Press F9 for a test encode, or select Clip Sampling again to restore the full clip.");
    public string VapourSynthSmartSamplingDisabledStatus => Pick("已恢复整片输出。", "Restored full-length output.");
    public string VapourSynthSmartFrameInfoItem => Pick("FrameInfo 帧信息叠加", "FrameInfo Overlay");
    public string VapourSynthSmartFrameInfoComment => Pick(
        "将下方开关改为 False 可关闭帧信息叠加。",
        "Set the switch below to False to disable the FrameInfo overlay.");
    public string VapourSynthSmartFrameInfoEnabledStatus => Pick(
        "已开启 FrameInfo 帧信息叠加，再点一次可关闭。",
        "Enabled FrameInfo overlay. Select again to turn it off.");
    public string VapourSynthSmartFrameInfoEnabledWithManualOverlayStatus => Pick(
        "已开启 FrameInfo 帧信息叠加。脚本里已有手动帧信息或字幕叠加，预览时注意避免重影。",
        "Enabled FrameInfo overlay. The script already contains a manual frame info or subtitle overlay; check the preview to avoid duplicate text.");
    public string VapourSynthSmartFrameInfoDisabledStatus => Pick(
        "已关闭 FrameInfo 帧信息叠加。",
        "Disabled FrameInfo overlay.");
    public string VapourSynthAutoReloadPreviewOnSaveItem => Pick(
        "保存时自动刷新预览",
        "Auto-Reload Preview on Save");
    public string VapourSynthPreviewAutoReloadedStatus => Pick(
        "已保存并刷新预览窗口。",
        "Saved and reloaded the preview window.");
    public string VapourSynthPipelineHeader => Pick("滤镜链", "Pipeline");
    public string VapourSynthPreviewNodeAtCursorItem => Pick(
        "预览光标所在节点（Shift+F5）",
        "Preview Node at Cursor (Shift+F5)");
    public string VapourSynthPipelinePreviewNodeButton => Pick("预览当前节点", "Preview Node");
    public string VapourSynthPipelinePreviewNodeItem => Pick("预览此节点（不改动脚本）", "Preview This Node (Non-Destructive)");
    public string VapourSynthPipelineCompareNodeItem => Pick("与上一步前后对比（A/B）", "Compare With Previous Step (A/B)");
    public string VapourSynthPipelineJumpToLineItem => Pick("跳转到定义行", "Go to Definition");
    public string VapourSynthPipelineNodeTooltip(string variableName, int lineNumber, string summary) => IsChinese
        ? $"{variableName}（第 {lineNumber} 行）· {summary}\n单击跳转，右键可单独预览或 A/B 对比"
        : $"{variableName} (line {lineNumber}) · {summary}\nClick to jump; right-click to preview or A/B compare";
    public string VapourSynthPipelineNodePreviewOpenedStatus(string variableName, int lineNumber) => IsChinese
        ? $"正在预览节点 {variableName}（第 {lineNumber} 行），原脚本未改动。"
        : $"Previewing node {variableName} (line {lineNumber}) without modifying the script.";
    public string VapourSynthPipelineNodeCompareOpenedStatus(string beforeVariableName, string afterVariableName, int lineNumber) => IsChinese
        ? $"正在对比 {beforeVariableName} 与 {afterVariableName}（第 {lineNumber} 行），原脚本未改动。"
        : $"Comparing {beforeVariableName} vs {afterVariableName} (line {lineNumber}) without modifying the script.";
    public string VapourSynthPipelineNoNodeStatus => Pick(
        "当前脚本中未找到可预览的画面节点。",
        "No previewable clip node was found in the current script.");
    public string VapourSynthPipelineNoCompareTargetStatus => Pick(
        "该节点前面没有可对比的画面步骤。",
        "No previous clip step was found before this node to compare.");
    public string VapourSynthPluginBrowserItem => Pick("插件与函数速查…", "Plugin & Function Browser...");
    public string VapourSynthPluginBrowserTitle => Pick("已安装插件与函数速查", "Installed Plugins & Functions");
    public string VapourSynthPluginBrowserSearchPlaceholder => Pick(
        "输入插件命名空间或函数名，如 deband、resize、DFTTest…",
        "Filter by namespace or function name (e.g. deband, resize, DFTTest)...");
    public string VapourSynthPluginBrowserSummary(int pluginCount, int functionCount, int matchedCount) => IsChinese
        ? $"已加载 {pluginCount} 个插件、{functionCount} 个函数（当前显示 {matchedCount} 项）"
        : $"{pluginCount} plugins, {functionCount} functions loaded ({matchedCount} shown)";
    public string VapourSynthPluginBrowserInsertButton => Pick("插入到编辑器", "Insert into Editor");
    public string VapourSynthPluginBrowserCopyButton => Pick("复制名称", "Copy Name");
    public string VapourSynthPluginBrowserRuntimeLoading => Pick(
        "尚未获取到 VapourSynth 运行时插件列表，请先配置环境或刷新运行时缓存。",
        "VapourSynth runtime plugins have not been loaded yet. Configure the runtime or refresh the cache first.");
    public string VapourSynthPluginBrowserNoSelection => Pick(
        "选择左侧函数可查看参数签名与说明。",
        "Select a function to view its signature, parameters, and documentation.");
    public string VapourSynthPluginBrowserCopiedStatus(string qualifiedName) => IsChinese
        ? $"已复制函数名：{qualifiedName}"
        : $"Copied function name: {qualifiedName}";
    public string VapourSynthMySnippetsMenu => Pick("我的片段", "My Snippets");
    public string VapourSynthSaveSelectionAsSnippetItem => Pick("将选中代码存为个人片段…", "Save Selection as Snippet...");
    public string VapourSynthManageUserLibraryItem => Pick("在模板库中管理…", "Manage in Template Library...");
    public string VapourSynthScriptTemplatesMenu => Pick("脚本模板", "Script Templates");
    public string VapourSynthSaveAsScriptTemplateItem => Pick("将当前脚本存为模板…", "Save Current Script as Template...");
    public string VapourSynthUserSnippetEmptyHint => Pick("暂无个人片段", "No custom snippets yet");
    public string VapourSynthScriptTemplateEmptyHint => Pick("暂无脚本模板", "No script templates yet");
    public string VapourSynthSaveSnippetDialogTitle => Pick("保存个人滤镜片段", "Save Custom Filter Snippet");
    public string VapourSynthSaveTemplateDialogTitle => Pick("保存脚本模板", "Save Script Template");
    public string VapourSynthLibraryNameHeader => Pick("名称", "Name");
    public string VapourSynthLibraryOutputVarHeader => Pick("输出变量名（可选）", "Output Variable (Optional)");
    public string VapourSynthLibraryOutputVarPlaceholder => Pick("留空则原样插入，填写如 denoise 可自动重命名", "Leave blank to insert as-is, or enter a name such as denoise");
    public string VapourSynthLibraryImportHeader => Pick("依赖导入行（可选）", "Import Statement (Optional)");
    public string VapourSynthLibraryImportPlaceholder => Pick("例如 from vsdenoise import DFTTest", "e.g. from vsdenoise import DFTTest");
    public string VapourSynthLibraryCodeHeader => Pick("代码内容（可用 {clip} 指代当前画面变量）", "Code (use {clip} for the current clip variable)");
    public string VapourSynthLibraryScriptContentHeader => Pick("脚本内容（.vpy）", "Script Content (.vpy)");
    public string VapourSynthDeleteButton => Pick("删除", "Delete");
    public string CloseButton => Pick("关闭", "Close");
    public string TemplatesCategoryEncodingProfiles => Pick("压制参数模板", "Encoding Profiles");
    public string TemplatesCategoryVsScriptTemplates => Pick("VS 脚本模板", "VS Script Templates");
    public string TemplatesCategoryVsUserSnippets => Pick("VS 滤镜片段", "VS Filter Snippets");
    public string TemplatesVsScriptsSearchPlaceholder => Pick("按名称或代码搜索脚本模板…", "Search script templates by name or code...");
    public string TemplatesVsSnippetsSearchPlaceholder => Pick("按名称、输出变量或代码搜索片段…", "Search snippets by name, output variable, or code...");
    public string TemplatesVsScriptEditorTitle => Pick("脚本模板编辑", "Script Template Editor");
    public string TemplatesVsSnippetEditorTitle => Pick("滤镜片段编辑", "Filter Snippet Editor");
    public string TemplatesVsOpenInEditorButton => Pick("在编辑器中打开", "Open in Editor");
    public string TemplatesVsInsertToEditorButton => Pick("插入到当前脚本", "Insert into Script");
    public string TemplatesVsImportVpyButton => Pick("导入 .vpy", "Import .vpy");
    public string TemplatesVsExportVpyButton => Pick("导出 .vpy", "Export .vpy");
    public string TemplatesVsPinnedBadge => Pick("已置顶", "Pinned");
    public string TemplatesVsPinButton => Pick("置顶", "Pin");
    public string TemplatesVsUnpinButton => Pick("取消置顶", "Unpin");
    public string TemplatesVsLineCountBadge(int count) => IsChinese ? $"{count} 行" : count == 1 ? "1 line" : $"{count} lines";
    public string TemplatesVsEmptyScriptsDescription => Pick(
        "可在下方新建，或在 VapourSynth 编辑器将当前脚本存为模板。",
        "Create one here or save the current script from the VapourSynth editor.");
    public string TemplatesVsEmptySnippetsDescription => Pick(
        "可在下方新建，或在 VapourSynth 编辑器选中代码存为个人片段。",
        "Create one here or save selected code from the VapourSynth editor.");
    public string TemplatesVsSearchEmptyDescription => Pick(
        "未找到匹配项，可调整或清空搜索关键词。",
        "No matches found. Try another keyword or clear the search box.");
    public string TemplatesVsScriptImportedStatus(string name) => IsChinese
        ? $"已导入脚本模板：{name}"
        : $"Imported script template: {name}";
    public string TemplatesVsScriptExportedStatus(string path) => IsChinese
        ? $"已导出到：{path}"
        : $"Exported to: {path}";
    public string TemplatesVsItemDeletedStatus(string name) => IsChinese
        ? $"已删除：{name}"
        : $"Deleted: {name}";
    public string VapourSynthSnippetSavedStatus(string name) => IsChinese
        ? $"已保存个人片段：{name}"
        : $"Saved custom snippet: {name}";
    public string VapourSynthTemplateSavedStatus(string name) => IsChinese
        ? $"已保存脚本模板：{name}"
        : $"Saved script template: {name}";
    public string VapourSynthTemplateAppliedStatus(string name) => IsChinese
        ? $"已从模板新建脚本：{name}"
        : $"Created new script from template: {name}";
    public string VapourSynthEncodePreflightTitle => Pick("压制前检查", "Encode Preflight");
    public string VapourSynthEncodePreflightIntro => Pick(
        "当前脚本存在以下可能影响成片输出的配置项：",
        "The current script contains items that may affect final encode output:");
    public string VapourSynthEncodePreflightSamplingItem => Pick(
        "• 已启用样片取样：直接压制将仅输出抽样片段（可自动关闭）。",
        "• Clip Sampling is active: encoding now will output only sampled segments (auto-fixable).");
    public string VapourSynthEncodePreflightAbItem => Pick(
        "• 已启用 A/B 前后对比：脚本当前输出对比分支（可自动还原）。",
        "• A/B Compare is active: the script outputs comparison branches (auto-fixable).");
    public string VapourSynthEncodePreflightFrameInfoItem => Pick(
        "• 已启用 FrameInfo 叠加：帧信息将被烧录至输出画面（可自动关闭）。",
        "• FrameInfo overlay is active: frame metadata will be burned into the output (auto-fixable).");
    public string VapourSynthEncodePreflightManualOverlayItem => Pick(
        "• 检测到帧信息或文本叠加滤镜（FrameInfo / text.*），正式压制前请确认是否保留。",
        "• Detected frame info or text overlay filters (FrameInfo / text.*). Confirm whether they are intended for the final encode.");
    public string VapourSynthEncodePreflightMultiOutputItem(int count) => IsChinese
        ? $"• 检测到 {count} 个 set_output 输出节点，编码管线默认读取索引 0 的输出。"
        : $"• Detected {count} set_output nodes. The encoding pipeline reads output index 0 by default.";
    public string VapourSynthEncodePreflightUnguardedVsviewItem => Pick(
        "• 检测到顶层直接导入 vsview：仅内置预览提供兼容层；若本地环境未安装 vsview，vspipe 压制将报错。建议使用 try/except ImportError 包裹，或改用原生 clip.set_output()。",
        "• Detected an unconditional top-level vsview import: only the built-in preview provides a shim, and vspipe encoding fails if vsview is not installed locally. Wrap the import in try/except ImportError or use clip.set_output().");
    public string VapourSynthEncodePreflightAutoFixButton => Pick("修复并继续", "Fix & Proceed");
    public string VapourSynthEncodePreflightContinueButton => Pick("忽略并继续", "Ignore & Proceed");
    public string VapourSynthSmartToggleAbCompareItem => Pick("切换当前行前后对比（A/B）", "Toggle Filter Before/After Compare (A/B)");
    public string VapourSynthSmartRenameSymbolItem => Pick("重命名变量（F2）", "Rename Symbol (F2)");
    public string VapourSynthSmartQuickFixItem => Pick("快速修复（Ctrl+.）", "Quick Fix (Ctrl+.)");
    public string VapourSynthSmartMissingDepSuffix(string depName) => IsChinese
        ? $"（未安装 {depName}）"
        : $" (missing {depName})";
    public string VapourSynthSmartAbEnabledStatus(string pairLabel) => IsChinese
        ? $"已开启前后对比（{pairLabel}），再次点击可还原单路输出。"
        : $"Opened A/B compare ({pairLabel}). Click again to restore single-output mode.";
    public string VapourSynthSmartAbRestoredStatus => Pick(
        "已恢复单路输出。",
        "Restored single-output script.");
    public string VapourSynthSmartEditAppliedStatus(string variableName, int lineNumber) => IsChinese
        ? $"已插入 {variableName}（第 {lineNumber} 行），按 Ctrl+Z 可撤销。"
        : $"Inserted for {variableName} (line {lineNumber}). Press Ctrl+Z to undo.";
    public string VapourSynthDroppedVideoScriptCreatedStatus(string fileName) => IsChinese
        ? $"已为 {fileName} 创建 VPY 草稿。"
        : $"Created a VPY draft for {fileName}.";
    public string VapourSynthPreviewPreparingStatus => Pick(
        "正在加载预览，首次读取视频可能需要建立 .lwi 等索引，请稍候…",
        "Loading preview. First read may build an index such as .lwi...");
    public string VapourSynthComparePreparingStatus => Pick(
        "正在准备与源文件对比，首次读取视频可能需要建立 .lwi 索引，请稍候…",
        "Preparing source comparison. First read may build an .lwi index...");
    public string VapourSynthEncodePreparingStatus => Pick(
        "正在准备压制，首次读取视频可能需要建立 .lwi 等索引，请稍候…",
        "Preparing to encode. First read may build an index such as .lwi...");
    public string VapourSynthPreviewBusyToolTip => Pick(
        "当前正在处理其他任务，请等待完成后再预览。",
        "Another task is currently running. Please wait for it to finish before previewing.");
    public string VapourSynthEncodeBusyToolTip => Pick(
        "当前正在处理其他任务，请等待完成后再压制。",
        "Another task is currently running. Please wait for it to finish before encoding.");
    public string VapourSynthPinTabButton => Pick("固定标签", "Pin Tab");
    public string VapourSynthUnpinTabButton => Pick("取消固定", "Unpin Tab");
    public string VapourSynthShowSideBySideButton => Pick("加入左右展示", "Show Side by Side");
    public string VapourSynthExitSideBySideButton => Pick("退出左右展示", "Exit Side by Side");
    public string VapourSynthCloseOtherTabsButton => Pick("关闭其他标签", "Close Other Tabs");
    public string VapourSynthCompareNeedsTwoTabsStatus => Pick(
        "至少需要两个标签才能开启左右对比。",
        "Open at least two tabs to use side-by-side.");
    public string VapourSynthLogTitle => Pick("日志", "Log");
    public string VapourSynthClearLogButton => Pick("清空日志", "Clear Log");
    public string VapourSynthLogEmptyPlaceholder => Pick(
        "预览和脚本评估日志会显示在这里。",
        "Preview and script evaluation logs appear here.");
    public string VapourSynthUntitledDocument => "untitled.vpy";
    public string VapourSynthPathPlaceholder => Pick("尚未保存到磁盘。", "Not saved to disk yet.");
    public string VapourSynthModifiedBadge => Pick("未保存修改", "Modified");
    public string VapourSynthFileTypeDescription => Pick("VapourSynth 脚本", "VapourSynth Script");
    public string VapourSynthPythonFileTypeDescription => Pick("Python 脚本", "Python Script");
    public string VapourSynthEditorReadyStatus => Pick("编辑器已就绪。", "Editor ready.");
    public string VapourSynthEditorRetryButton => Pick("重试编辑器", "Retry Editor");
    public string VapourSynthNewDocumentStatus => Pick("已新建脚本。", "Created a new script.");
    public string VapourSynthOpenedStatus(string filePath) =>
        IsChinese ? $"已打开脚本：{filePath}" : $"Opened script: {filePath}";
    public string VapourSynthSavedStatus(string filePath) =>
        IsChinese ? $"已保存脚本：{filePath}" : $"Saved script: {filePath}";
    public string VapourSynthReloadedStatus(string filePath) =>
        IsChinese ? $"已从磁盘重新加载：{filePath}" : $"Reloaded from disk: {filePath}";
    public string VapourSynthRestoredFromDiskStatus(string filePath) =>
        IsChinese ? $"已从磁盘恢复脚本：{filePath}" : $"Restored script from disk: {filePath}";
    public string VapourSynthRestoredFromSessionSnapshotStatus(string filePath) =>
        IsChinese ? $"已从会话快照恢复脚本：{filePath}" : $"Restored script from session snapshot: {filePath}";
    public string VapourSynthRecoveredUnsavedDraftStatus(string filePath) =>
        IsChinese ? $"已恢复未保存草稿：{filePath}" : $"Recovered unsaved draft: {filePath}";
    public string VapourSynthRecoveredExternalChangeDraftStatus(string filePath) =>
        IsChinese
            ? $"已恢复未保存草稿；磁盘文件也有变更：{filePath}"
            : $"Recovered unsaved draft; the file also changed on disk: {filePath}";
    public string VapourSynthRecoveredMissingFileDraftStatus(string filePath) =>
        IsChinese
            ? $"原文件不存在，已恢复为未保存草稿：{filePath}"
            : $"Original file is missing; recovered as an unsaved draft: {filePath}";
    public string VapourSynthEditorCursorStatus(int line, int column, int lineCount, int charCount, bool isDirty) =>
        IsChinese
            ? $"第 {line} 行，第 {column} 列  |  {lineCount} 行  |  {charCount} 字符"
            : $"Ln {line}, Col {column}  |  {lineCount} lines  |  {charCount} chars";
    public string VapourSynthUnsavedChangesTitle => Pick("保存脚本修改", "Save Script Changes");
    public string VapourSynthUnsavedChangesMessage => Pick("当前脚本有未保存的修改。是否先保存再继续？", "The current script has unsaved changes. Save before continuing?");
    public string VapourSynthPreviewWindowTitle(string documentName) =>
        IsChinese ? $"{documentName} - 预览" : $"{documentName} - Preview";
    public string VapourSynthPreviewIdleStatus => Pick("等待预览。", "Preview is idle.");
    public string VapourSynthPreviewUnknownTime => "--:--.---";
    public string VapourSynthPreviewFramePropsPlaceholder => Pick(
        "载入脚本并渲染一帧后，这里会显示帧属性（Frame Props）。",
        "Frame props are not available yet. Render a frame to inspect its metadata here.");
    public string VapourSynthPreviewFramePropsEmpty => Pick(
        "当前帧没有可显示的属性。",
        "The current frame does not expose any properties.");
    public string VapourSynthPreviewZoomFitLabel => Pick("适应窗口", "Fit");
    public string VapourSynthPreviewZoomActualLabel => Pick("实际大小", "Actual");
    public string VapourSynthPreviewZoomCustomLabel => Pick("自定义", "Custom");
    public string VapourSynthPreviewOutputLabel(int index, string name)
    {
        var fallbackLabel = Pick($"输出 {index}", $"Output {index}");
        if (string.IsNullOrWhiteSpace(name)
            || string.Equals(name, fallbackLabel, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, $"Output {index}", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, $"输出 {index}", StringComparison.OrdinalIgnoreCase))
        {
            return fallbackLabel;
        }

        return $"{fallbackLabel} · {name}";
    }
    public string VapourSynthPreviewOutputHeader => Pick("输出", "Output");
    public string VapourSynthPreviewFrameHeader => Pick("帧", "Frame");
    public string VapourSynthPreviewZoomHeader => Pick("缩放", "Zoom");
    public string VapourSynthPreviewExitButton => Pick("退出预览", "Exit Preview");
    public string VapourSynthPreviewSaveFrameButton => Pick("保存帧", "Save Frame");
    public string VapourSynthPreviewSaveAllFramesButton => Pick("保存所有输出的当前帧", "Save All Outputs");
    public string VapourSynthPreviewCopyFrameButton => Pick("复制帧", "Copy Frame");
    public string VapourSynthPreviewFilterHeader => Pick("预览滤镜", "Preview Filter");
    public string VapourSynthPreviewFilterHint => Pick(
        "按 F / Shift+F 切换原图、Y/U/V 平面与诊断滤镜，按 Alt+F 重置全部预览滤镜。",
        "Press F / Shift+F to cycle original, Y/U/V planes, and diagnostic filters; Alt+F resets all.");

    internal string VapourSynthPreviewFilterLabel(PreviewDisplayFilter filter) => filter switch
    {
        PreviewDisplayFilter.ShadowBoost => Pick("暗场提亮", "Shadow Boost"),
        PreviewDisplayFilter.Solar => Pick("Solar 色带", "Solar (Banding)"),
        PreviewDisplayFilter.EdgeHighlight => Pick("边缘/高频", "Edge / Detail"),
        _ => Pick("原图", "Original")
    };
    public string VapourSynthPreviewLegalRangeLabel => Pick("范围越界", "Out-of-Range (Legal)");
    public string VapourSynthPreviewPlaneModeLabel(PreviewPlaneMode mode, bool isRgbSource = false) => (mode, isRgbSource) switch
    {
        (PreviewPlaneMode.Y, true) => Pick("R 红色平面", "R Red Plane"),
        (PreviewPlaneMode.U, true) => Pick("G 绿色平面", "G Green Plane"),
        (PreviewPlaneMode.V, true) => Pick("B 蓝色平面", "B Blue Plane"),
        (PreviewPlaneMode.Y, false) => Pick("Y 亮度平面", "Y Luma Plane"),
        (PreviewPlaneMode.U, false) => Pick("U 色度平面", "U Chroma Plane"),
        (PreviewPlaneMode.V, false) => Pick("V 色度平面", "V Chroma Plane"),
        _ => Pick("原图", "Original")
    };
    public string VapourSynthPreviewPlaneShortTag(PreviewPlaneMode mode, bool isRgbSource = false) => (mode, isRgbSource) switch
    {
        (PreviewPlaneMode.Y, true) => "R",
        (PreviewPlaneMode.U, true) => "G",
        (PreviewPlaneMode.V, true) => "B",
        (PreviewPlaneMode.Y, false) => "Y",
        (PreviewPlaneMode.U, false) => "U",
        (PreviewPlaneMode.V, false) => "V",
        _ => string.Empty
    };
    public string VapourSynthPreviewHdrToneMapToggle => Pick("HDR 转 SDR 预览映射", "HDR to SDR Tone Map");
    public string VapourSynthPreviewHdrNotDetectedSuffix => Pick("（当前非 HDR）", " (Not HDR)");
    public string VapourSynthPreviewHdrTargetNitsSubmenuHeader => Pick("HDR 映射亮度", "HDR Target Peak");
    public string VapourSynthPreviewHdrBannerMessage(string? transferName) => IsChinese
        ? (string.IsNullOrWhiteSpace(transferName)
            ? "检测到 HDR 画面，预览映射默认关闭，可按需开启。"
            : $"检测到 HDR 画面（{transferName}），预览映射默认关闭，可按需开启。")
        : (string.IsNullOrWhiteSpace(transferName)
            ? "HDR source detected. Preview tone mapping is off by default."
            : $"HDR source detected ({transferName}). Preview tone mapping is off by default.");
    public string VapourSynthPreviewHdrBannerEnableButton => Pick("开启映射", "Enable");
    public string VapourSynthPreviewHdrBannerDismissButton => Pick("关闭提示", "Dismiss");
    public string VapourSynthPreviewAlphaBannerPrefix => "Alpha";
    public string VapourSynthPreviewAlphaModeLabel(PreviewAlphaMode mode) => mode switch
    {
        PreviewAlphaMode.MaskTint => Pick("遮罩", "Mask"),
        PreviewAlphaMode.Checkerboard => Pick("棋盘格", "Checker"),
        PreviewAlphaMode.AlphaPlane => Pick("灰度", "Plane"),
        _ => "RGB"
    };
    public string VapourSynthPreviewAlphaBannerTooltip => Pick(
        "当前输出包含 Alpha 通道。点击按钮或按 A（Shift+A 逆序）切换：RGB / 洋红遮罩叠层 / 棋盘格透明 / Alpha 灰度。",
        "Output includes an alpha channel. Click or press A (Shift+A reverse) to cycle: RGB / Mask tint / Checkerboard / Alpha plane.");
    public string VapourSynthPreviewAlphaModeStatus(PreviewAlphaMode mode) => mode switch
    {
        PreviewAlphaMode.MaskTint => Pick("Alpha 视图：遮罩叠层（洋红 45%）", "Alpha view: Mask overlay (45% magenta)"),
        PreviewAlphaMode.Checkerboard => Pick("Alpha 视图：棋盘格透明合成", "Alpha view: Checkerboard composite"),
        PreviewAlphaMode.AlphaPlane => Pick("Alpha 视图：Alpha 灰度平面", "Alpha view: Alpha grayscale plane"),
        _ => Pick("Alpha 视图：RGB 原画", "Alpha view: RGB original")
    };
    public string VapourSynthPreviewLoupeButton => Pick("放大镜", "Loupe");
    public string VapourSynthPreviewLoupeTooltip => Pick(
        "悬浮放大镜（按住 Z 临时查看，Shift+Z 常驻；Z+滚轮或 [ / ] 调倍率，对比模式按 M 切双镜/单镜，左键锚定）",
        "Pixel loupe (hold Z for temporary, Shift+Z to toggle; Z+wheel or [ / ] for zoom, M for A|B dual/single, click to pin)");
    public string VapourSynthPreviewLoupePinnedTag => Pick("已锚定", "Pinned");
    public string VapourSynthPreviewReloadTooltip => Pick("从编辑器重新加载脚本 (F5 / Ctrl+R)", "Reload script from editor (F5 / Ctrl+R)");
    public string VapourSynthPreviewCropTooltip => Pick("裁切助手与遮罩预览", "Crop assistant and overlay preview");
    public string VapourSynthPreviewInspectorTooltip => Pick("打开侧边检查器（对比篮 / 最差帧 / 场景 / 帧属性）", "Toggle inspector panel (Basket / Worst frames / Scenes / Frame properties)");
    public string VapourSynthPreviewShortcutsButtonTooltip => Pick("查看快捷键说明 (F1)", "View keyboard shortcuts (F1)");
    public string VapourSynthPreviewExitTooltip => Pick("返回编辑器 (Esc)", "Return to editor (Esc)");
    public string VapourSynthPreviewSeparateFieldsToggle => Pick("分场检查（顶/底场）", "Separate Fields (Top/Bottom)");
    public string VapourSynthPreviewResetFiltersMenu => Pick("重置全部预览滤镜", "Reset Preview Filters");
    public string VapourSynthPreviewExportMenuTooltip => Pick("保存当前帧 (S / Ctrl+S)，或展开复制 (Ctrl+C) 与批量导出", "Save current frame (S / Ctrl+S), or open menu to copy (Ctrl+C) or export");
    public string VapourSynthPreviewCompareHeader => Pick("对比", "Compare");
    public string VapourSynthPreviewCompareHint => Pick(
        "按 C 切换对比模式，按住 Tab 瞬切 A/B，按 X 交换 A/B，Alt+, / Alt+. 调 B 路帧偏移。",
        "Press C to cycle compare modes, hold Tab to flip A/B, X to swap A/B, Alt+, / Alt+. to nudge Output B offset.");
    public string VapourSynthPreviewCompareNeedsTwoOutputsHint => Pick(
        "脚本需要至少 2 个 set_output 输出才能对比。",
        "Expose at least 2 set_output clips to compare outputs.");
    public string VapourSynthPreviewCompareModeLabel(PreviewCompareMode mode) => mode switch
    {
        PreviewCompareMode.Wipe => Pick("卷帘对比", "Wipe Split"),
        PreviewCompareMode.SideBySide => Pick("左右并排", "Side by Side"),
        PreviewCompareMode.Difference => Pick("差异图", "Difference"),
        PreviewCompareMode.Flicker => Pick("闪烁对比", "Flicker"),
        _ => Pick("单图", "Single")
    };
    public string VapourSynthPreviewCompareDiffStyleHeader => Pick("样式", "Style");
    public string VapourSynthPreviewCompareDiffStyleLabel(PreviewDifferenceStyle style) => style switch
    {
        PreviewDifferenceStyle.Heatmap => Pick("热力图", "Heatmap"),
        PreviewDifferenceStyle.Signed => Pick("有符号", "Signed"),
        _ => Pick("绝对差值", "Absolute")
    };
    public string VapourSynthPreviewFlickerIntervalHeader => Pick("间隔", "Interval");
    public string VapourSynthPreviewFlickerIntervalLabel(int milliseconds) => $"{milliseconds / 1000.0:0.0}s";
    public string VapourSynthPreviewAlignFlyoutButton(int frameOffset) => frameOffset == 0
        ? VapourSynthPreviewCompareSizeAlignmentHeader
        : $"{VapourSynthPreviewCompareSizeAlignmentHeader} ({(frameOffset > 0 ? "+" : string.Empty)}{frameOffset}f)";
    public string VapourSynthPreviewFrameOffsetHeader => Pick("B 路帧偏移", "Output B Frame Offset");
    public string VapourSynthPreviewFrameOffsetHint => Pick("支持快捷键 Alt+, / Alt+. 单帧微调，无需重载脚本。", "Use Alt+, / Alt+. to step by 1 frame without reloading.");
    public string VapourSynthPreviewResetOffsetButton => Pick("归零", "Reset");
    public string VapourSynthPreviewCopyAlignSnippetButton => Pick("复制 .vpy 对齐代码", "Copy .vpy Alignment");
    public string VapourSynthPreviewCopyAlignSnippetStatus => Pick("已复制对齐代码。", "Alignment snippet copied.");
    public string VapourSynthPreviewAlignFlyoutButton(int frameOffset, double subpixelX, double subpixelY)
    {
        var parts = new System.Collections.Generic.List<string>(2);
        if (frameOffset != 0)
        {
            parts.Add($"{(frameOffset > 0 ? "+" : string.Empty)}{frameOffset}f");
        }
        if (Math.Abs(subpixelX) >= 0.005 || Math.Abs(subpixelY) >= 0.005)
        {
            parts.Add($"{subpixelX:0.##},{subpixelY:0.##}px");
        }
        return parts.Count == 0
            ? VapourSynthPreviewCompareSizeAlignmentHeader
            : $"{VapourSynthPreviewCompareSizeAlignmentHeader} ({string.Join(" · ", parts)})";
    }
    public string VapourSynthPreviewAutoTemporalAlignButton => Pick("自动时间对齐", "Auto Temporal Sync");
    public string VapourSynthPreviewAutoSpatialAlignButton => Pick("自动空间对齐", "Auto Subpixel Align");
    public string VapourSynthPreviewSearchRadiusHeader => Pick("搜索范围", "Search Range");
    public string VapourSynthPreviewSubpixelOffsetHeader => Pick("B 路空间亚像素偏移 (px)", "Output B Subpixel Offset (px)");
    public string VapourSynthPreviewTemporalAligningStatus => Pick("正在计算时间轴对齐…", "Calculating temporal alignment...");
    public string VapourSynthPreviewSpatialAligningStatus => Pick("正在计算空间亚像素对齐…", "Calculating spatial subpixel alignment...");
    public string VapourSynthPreviewTemporalAlignedStatus(int offset, double confidence, double elapsedMs, bool hasDrift, string? driftSummary) =>
        IsChinese
            ? (hasDrift
                ? $"时间对齐完成：{(offset > 0 ? "+" : string.Empty)}{offset} 帧（置信度 {confidence:P0}，{elapsedMs:0} ms）· 检测到偏移漂移：{driftSummary}"
                : $"时间对齐完成：{(offset > 0 ? "+" : string.Empty)}{offset} 帧（置信度 {confidence:P0}，{elapsedMs:0} ms）。")
            : (hasDrift
                ? $"Temporal sync: {(offset > 0 ? "+" : string.Empty)}{offset}f (conf {confidence:P0}, {elapsedMs:0} ms) · Drift detected: {driftSummary}"
                : $"Temporal sync: {(offset > 0 ? "+" : string.Empty)}{offset}f (conf {confidence:P0}, {elapsedMs:0} ms).");
    public string VapourSynthPreviewSpatialAlignedStatus(double dx, double dy, double confidence, double elapsedMs) =>
        IsChinese
            ? $"空间对齐完成：dX={dx:0.###} px, dY={dy:0.###} px（置信度 {confidence:P0}，{elapsedMs:0} ms）。"
            : $"Spatial sync: dX={dx:0.###} px, dY={dy:0.###} px (conf {confidence:P0}, {elapsedMs:0} ms).";
    public string VapourSynthPreviewAlignFailedStatus(string detail) =>
        IsChinese ? $"自动对齐失败：{detail}" : $"Auto alignment failed: {detail}";
    public string VapourSynthPreviewPipetteButton => Pick("吸管", "Pipette");
    public string VapourSynthPreviewPipetteHint => Pick(
        "开启后在画面悬停可查看像素值，单击可锁定坐标并读取原始位深 YUV/RGB。",
        "Hover over the image to inspect RGB/delta; click to lock coordinates and read native bit-depth YUV/RGB.");
    public string VapourSynthPreviewPipetteIdleText => Pick("移动鼠标到画面上查看像素值，单击锁定。", "Move pointer over image to sample; click to lock.");
    public string VapourSynthPreviewPipetteLockedTag => Pick("已锁定", "Locked");
    public string VapourSynthPreviewInspectorButton => Pick("检查器", "Inspector");
    public string VapourSynthPreviewInspectorTabProps => Pick("属性", "Props");
    public string VapourSynthPreviewPropsSearchPlaceholder => Pick("筛选属性名或值…", "Filter props by key or value...");
    public string VapourSynthPreviewPropsCopyButton => Pick("复制", "Copy");
    public string VapourSynthPreviewPropsCopiedStatus => Pick("已复制帧属性。", "Frame props copied.");
    public string VapourSynthPreviewPropsOnlyDiffsToggle => Pick("仅差异", "Diffs Only");
    public string VapourSynthPreviewPropsNoDiffs => Pick("A/B 当前帧属性完全一致。", "Output A and B have identical frame properties.");
    public string VapourSynthPreviewPropsNoMatches => Pick("没有匹配的帧属性。", "No matching frame properties.");
    public string VapourSynthPreviewPropsDiffsHeader => Pick("── A / B 差异属性 ──", "── A / B Differences ──");
    public string VapourSynthPreviewInspectorTabBasket => Pick("对比篮", "Basket");
    public string VapourSynthPreviewBookmarkFrameMenu => Pick("收藏当前帧", "Bookmark Frame");
    public string VapourSynthPreviewOpenBasketMenu => Pick("对比篮 / 导出与上传", "Compare Basket / Export & Upload");
    public string VapourSynthPreviewBasketAddCurrentButton => Pick("收藏当前帧", "Add Current");
    public string VapourSynthPreviewBasketSampleButton => Pick("抽帧…", "Sample…");
    public string VapourSynthPreviewBasketSampleTitle => Pick("批量抽帧", "Sample Frames");
    public string VapourSynthPreviewBasketSampleCountsSection => Pick("抽帧数量", "Frame counts");
    public string VapourSynthPreviewRemoveItemButton => Pick("移除", "Remove");
    public string VapourSynthPreviewDecrementOffsetTooltip => Pick("B 路帧偏移 -1", "Decrease Output B frame offset by 1");
    public string VapourSynthPreviewIncrementOffsetTooltip => Pick("B 路帧偏移 +1", "Increase Output B frame offset by 1");
    public string VapourSynthPreviewSubpixelXHeader => "dX (px)";
    public string VapourSynthPreviewSubpixelYHeader => "dY (px)";
    public string VapourSynthPreviewBasketSampleNormalCount => Pick("常规帧", "Normal");
    public string VapourSynthPreviewBasketSampleDarkCount => Pick("暗场帧", "Dark");
    public string VapourSynthPreviewBasketSampleLightCount => Pick("亮场帧", "Light");
    public string VapourSynthPreviewBasketSampleSeed => Pick("随机种子（可选）", "Seed (optional)");
    public string VapourSynthPreviewBasketSampleSeedPlaceholder => Pick("留空则每次随机", "Leave blank for random");
    public string VapourSynthPreviewBasketSamplePictureTypesSection => Pick("帧类型筛选", "Picture types");
    public string VapourSynthPreviewBasketSampleFilterByPictureType => Pick("按帧类型筛选（I / P / B）", "Filter by picture type (I / P / B)");
    public string VapourSynthPreviewBasketSampleTypeI => Pick("I 帧", "I-Frame");
    public string VapourSynthPreviewBasketSampleTypeP => Pick("P 帧", "P-Frame");
    public string VapourSynthPreviewBasketSampleTypeB => Pick("B 帧", "B-Frame");
    public string VapourSynthPreviewBasketSampleRequireSameType => Pick(
        "多源同类型对齐（如 B 对 B、P 对 P）",
        "Require matching picture type across outputs");
    public string VapourSynthPreviewBasketSampleSkipCombed => Pick(
        "跳过拉丝帧（_Combed）",
        "Skip combed frames (_Combed)");
    public string VapourSynthPreviewBasketSamplePictureTypesHint => Pick(
        "压制对比通常只勾 B 帧；多源同时勾多项时建议开启同类型对齐。取消「按帧类型筛选」可直接分层抽帧，不解码探测。",
        "B-frames are usually best for encode comparisons; keep matching types enabled when selecting multiple types across outputs. Uncheck picture-type filtering for instant stratified sampling without frame decoding.");
    public string VapourSynthPreviewBasketSampleRangeSection => Pick("抽帧范围", "Frame range");
    public string VapourSynthPreviewBasketSampleStartFrame => Pick("起始帧", "Start frame");
    public string VapourSynthPreviewBasketSampleEndFrame => Pick("结束帧", "End frame");
    public string VapourSynthPreviewBasketSamplePresetSkip5000 => Pick("跳过首尾 5000 帧", "Skip 5000");
    public string VapourSynthPreviewBasketSamplePresetSkip8Pct => Pick("跳过首尾 8%", "Skip 8%");
    public string VapourSynthPreviewBasketSamplePresetFull => Pick("全片", "Full");
    public string VapourSynthPreviewBasketSampleRangeHint(int totalFrames) => Pick(
        $"共 {totalFrames} 帧。长片默认跳过头尾 5000 帧，避开片头片尾。",
        $"{totalFrames} frames total. Long videos skip the first and last 5000 frames by default.");
    public string VapourSynthPreviewBasketSampleOutputsSection => Pick("参与帧类型校验的输出", "Outputs checked for picture type");
    public string VapourSynthPreviewBasketSampleReplaceBasket => Pick("替换当前对比篮中的帧", "Replace existing basket frames");
    public string VapourSynthPreviewBasketSampleConfirm => Pick("开始抽帧", "Sample");
    public string VapourSynthPreviewBasketSamplingStatus => Pick("正在筛选匹配帧…", "Selecting matching frames...");
    public string VapourSynthPreviewBasketSampleStatus(int sampleCount, int addedCount) => Pick(
        $"已抽取 {sampleCount} 帧，新增 {addedCount} 帧到对比篮。",
        $"Sampled {sampleCount} frames and added {addedCount} to the basket.");
    public string VapourSynthPreviewBasketSmartSampleStatus(int selectedCount, int probedCount, double elapsedMs, int addedCount) => Pick(
        $"已选出 {selectedCount} 帧（检测 {probedCount} 帧，{elapsedMs / 1000.0:0.0}s），新增 {addedCount} 帧到对比篮。",
        $"Selected {selectedCount} frames ({probedCount} probed, {elapsedMs / 1000.0:0.0}s) and added {addedCount} to the basket.");
    public string VapourSynthPreviewBasketSmartSamplePartialStatus(int selectedCount, int requestedCount, int probedCount, int addedCount) => Pick(
        $"找到 {selectedCount}/{requestedCount} 个满足条件的帧（检测 {probedCount} 帧），新增 {addedCount} 帧。可放宽帧类型或扩大范围重试。",
        $"Found {selectedCount}/{requestedCount} matching frames ({probedCount} probed) and added {addedCount}. Try broadening picture types or frame range.");
    public string VapourSynthPreviewBasketSmartSampleNoPictTypeStatus => Pick(
        "当前输出缺少 _PictType 帧属性，无法按帧类型筛选。请取消勾选「按帧类型筛选」后重试。",
        "The selected outputs do not expose _PictType metadata. Uncheck picture-type filtering and try again.");
    public string VapourSynthPreviewBasketSmartSampleMissingOutputsNote(string outputs) => Pick(
        $"注意：输出 {outputs} 缺少 _PictType 帧属性，未能参与帧类型校验。",
        $"Note: output(s) {outputs} lacked _PictType metadata and were skipped during picture-type matching.");
    public string VapourSynthPreviewBasketSampleFailedStatus(string detail) => Pick(
        $"抽帧失败：{detail}",
        $"Frame sampling failed: {detail}");
    public string VapourSynthPreviewBasketCategoryDark => Pick("暗", "Dark");
    public string VapourSynthPreviewBasketCategoryLight => Pick("亮", "Light");
    public string VapourSynthPreviewBasketClearButton => Pick("清空", "Clear");
    public string VapourSynthPreviewBasketEmptyHint => Pick(
        "按 B 收藏当前帧，或点击“抽帧…”按帧类型与亮度选帧。收藏后可导出离线 HTML、PNG 或上传 slow.pics。",
        "Press B to bookmark the current frame, or click Sample… to pick frames by picture type and brightness. Export as offline HTML, PNG, or upload to slow.pics.");
    public string VapourSynthPreviewBasketModeHint(int frameCount) => IsChinese
        ? (frameCount <= PreviewComparisonExportCoordinator.AutoSingleFileFrameThreshold
            ? $"当前 {frameCount} 帧（≤ 10 帧默认导出单文件便携 HTML）"
            : $"当前 {frameCount} 帧（> 10 帧默认导出文件夹模式，避免大图卡顿）")
        : (frameCount <= PreviewComparisonExportCoordinator.AutoSingleFileFrameThreshold
            ? $"{frameCount} frame(s) (<= 10: single self-contained HTML)"
            : $"{frameCount} frame(s) (> 10: folder mode with images/)");
    public string VapourSynthPreviewExportHtmlButton => Pick("导出离线 HTML", "Export HTML");
    public string VapourSynthPreviewExportPngPackButton => Pick("导出 PNG 图片", "Export PNG");
    public string VapourSynthPreviewUploadSlowPicsButton => Pick("上传到 slow.pics…", "Upload to slow.pics…");
    public string VapourSynthPreviewSlowPicsDialogTitle => Pick("上传到 slow.pics", "Upload to slow.pics");
    public string VapourSynthPreviewSlowPicsConfirm => Pick("开始上传", "Upload");
    public string VapourSynthPreviewSlowPicsCollectionName => Pick("对比集名称", "Collection name");
    public string VapourSynthPreviewSlowPicsCollectionPlaceholder => Pick("例如：片名 S01E01 Source vs Encode", "e.g. Title S01E01 Source vs Encode");
    public string VapourSynthPreviewSlowPicsOutputsSection => Pick("上传输出与显示名", "Outputs & display names");
    public string VapourSynthPreviewSlowPicsOptionsSection => Pick("公开与元数据", "Visibility & metadata");
    public string VapourSynthPreviewSlowPicsPublic => Pick("公开到 slow.pics 列表", "Public");
    public string VapourSynthPreviewSlowPicsNsfw => Pick("包含 NSFW / 成人内容", "NSFW");
    public string VapourSynthPreviewSlowPicsAppendPictType => Pick("图片标题附加帧类型（如 Source (B)）", "Append picture type to labels (e.g. Source (B))");
    public string VapourSynthPreviewSlowPicsRemoveAfter => Pick("自动过期（天，0 为永久）", "Delete after (days, 0 = never)");
    public string VapourSynthPreviewSlowPicsTmdbId => Pick("TMDB ID（可选）", "TMDB ID (optional)");
    public string VapourSynthPreviewSlowPicsTmdbPlaceholder => Pick("数字 ID，例如 1399", "Numeric ID, e.g. 1399");
    public string VapourSynthPreviewSlowPicsTmdbType => Pick("类型", "Type");
    public string VapourSynthPreviewSlowPicsTags => Pick("标签（公开时生效，逗号分隔）", "Tags (comma-separated, public only)");
    public string VapourSynthPreviewSlowPicsLoadTags => Pick("读取官方标签", "Load tags");
    public string VapourSynthPreviewSlowPicsTagsLoaded(int count) => Pick($"已读取 {count} 个官方标签。", $"Loaded {count} slow.pics tags.");
    public string VapourSynthPreviewSlowPicsTagsFailed(string detail) => Pick($"读取标签失败：{detail}", $"Failed to load tags: {detail}");
    public string VapourSynthPreviewSlowPicsMaxFramesWarning => Pick(
        "slow.pics 单次最多上传 100 帧，请先删减对比篮。",
        "slow.pics supports at most 100 frames per upload. Remove some frames from the basket first.");
    public string VapourSynthPreviewSlowPicsPreparingStatus => Pick("正在连接 slow.pics…", "Connecting to slow.pics...");
    public string VapourSynthPreviewSlowPicsHashingStatus => Pick("正在计算图片校验和…", "Hashing exported PNGs...");
    public string VapourSynthPreviewSlowPicsCreatingStatus => Pick("正在创建 slow.pics 对比集…", "Creating slow.pics comparison...");
    public string VapourSynthPreviewSlowPicsUploadingStatus(int completed, int total) => Pick(
        $"正在上传图片到 slow.pics（{completed}/{total}）…",
        $"Uploading images to slow.pics ({completed}/{total})...");
    public string VapourSynthPreviewSlowPicsUploadedStatus(int total, string url) => Pick(
        $"已匿名上传到 slow.pics（{total} 张图）：{url}",
        $"Uploaded {total} images anonymously to slow.pics: {url}");
    public string VapourSynthPreviewSlowPicsUploadedSignedInStatus(string username, int total, string url) => Pick(
        $"已以账号 {username} 上传到 slow.pics（{total} 张图）：{url}",
        $"Uploaded {total} images to slow.pics as {username}: {url}");
    public string VapourSynthPreviewSlowPicsAccountSection => Pick("slow.pics 账号", "slow.pics Account");
    public string VapourSynthPreviewSlowPicsAccountAnonymous => Pick(
        "当前未登录（匿名上传）",
        "Not signed in (anonymous upload)");
    public string VapourSynthPreviewSlowPicsAccountSignedIn(string username, bool hasSavedCredentials) => Pick(
        hasSavedCredentials ? $"已登录：{username}（本机加密保存，过期自动续登）" : $"已登录：{username}（仅保存本次会话）",
        hasSavedCredentials ? $"Signed in: {username} (encrypted locally, auto-renew)" : $"Signed in: {username} (current session only)");
    public string VapourSynthPreviewSlowPicsSignInToggle => Pick("登录账号", "Sign In");
    public string VapourSynthPreviewSlowPicsHideLogin => Pick("收起", "Hide");
    public string VapourSynthPreviewSlowPicsSignOutButton => Pick("退出登录", "Sign Out");
    public string VapourSynthPreviewSlowPicsUsername => Pick("用户名", "Username");
    public string VapourSynthPreviewSlowPicsPassword => Pick("密码", "Password");
    public string VapourSynthPreviewSlowPicsRememberCredentials => Pick(
        "记住凭据（本机加密保存，会话过期自动续登）",
        "Remember credentials (encrypted locally for automatic sign-in)");
    public string VapourSynthPreviewSlowPicsSignInConfirm => Pick("登录", "Sign In");
    public string VapourSynthPreviewSlowPicsSigningInStatus => Pick("正在登录 slow.pics…", "Signing in to slow.pics...");
    public string VapourSynthPreviewSlowPicsSignedInStatus(string username) => Pick($"已登录账号：{username}", $"Signed in as {username}.");
    public string VapourSynthPreviewSlowPicsSignInFailedStatus(string detail) => Pick($"登录失败：{detail}", $"Sign-in failed: {detail}");
    public string VapourSynthPreviewSlowPicsSignedOutStatus => Pick("已退出 slow.pics 账号。", "Signed out of slow.pics.");
    public string VapourSynthPreviewSlowPicsSessionExpiredStatus(bool hadSavedCredentials) => Pick(
        hadSavedCredentials
            ? "slow.pics 登录已失效，自动续登失败并已清除旧凭据。请重新登录，或再次上传改为匿名发布。"
            : "slow.pics 会话已过期。请重新登录，或再次上传改为匿名发布。",
        hadSavedCredentials
            ? "Your slow.pics session expired and automatic re-login failed. Saved credentials were cleared. Sign in again, or retry to upload anonymously."
            : "Your slow.pics session expired. Sign in again, or retry to upload anonymously.");
    public string VapourSynthPreviewSlowPicsFailedStatus(string detail) => Pick(
        $"上传到 slow.pics 失败：{detail}",
        $"slow.pics upload failed: {detail}");
    public string VapourSynthPreviewSlowPicsCopyUrl => Pick("复制链接", "Copy URL");
    public string VapourSynthPreviewSlowPicsOpenUrl => Pick("打开", "Open");
    public string VapourSynthPreviewSlowPicsCopiedStatus => Pick("已复制 slow.pics 链接。", "Copied slow.pics URL.");
    public string VapourSynthPreviewBasketExportFolderTitle => Pick("选择对比图导出目录", "Choose Comparison Export Folder");
    public string VapourSynthPreviewBasketExportFrameInfo => Pick("导出时叠加帧信息", "Overlay frame info on export");
    public string VapourSynthPreviewBasketNamingRuleButton => Pick("命名规则…", "File Naming…");
    public string VapourSynthPreviewBasketNamingRuleTitle => Pick("图片命名规则", "Image File Naming");
    public string VapourSynthPreviewBasketNamingTemplate => Pick("文件名模板", "File name template");
    public string VapourSynthPreviewBasketNamingTemplateHint => Pick(
        "留空沿用默认命名。{document} 是默认命名用的文件名，包含原扩展名。{source} 源名，{encode} 成片名，{params} 压制参数，{frame} 收藏帧号，{targetFrame} 实际导出帧号，{output} 输出编号，{role} 输出角色，{file} 输出名称。用 {frame:000000} 补零。重名会自动编号。",
        "Leave blank for default names. {document} is the file name used in default names, including its original extension. {source} source name, {encode} encoded file name, {params} encoding parameters, {frame} bookmarked frame, {targetFrame} exported frame, {output} output index, {role} output role, {file} output name. Use {frame:000000} for zero padding. Duplicate names are numbered automatically.");
    public string VapourSynthPreviewBasketNamingEncodingFields => Pick(
        "从压制任务打开对比时，还可用 {codec}、{preset}、{tune}、{args}。",
        "When comparing from an encoding job, {codec}, {preset}, {tune}, and {args} are also available.");
    public string VapourSynthPreviewBasketNamingPattern => Pick("从成片文件名提取（正则，可选）", "Extract from encoded file name (optional regex)");
    public string VapourSynthPreviewBasketNamingPatternHint => Pick(
        "正则匹配不含扩展名的成片名。用 (?<params>crf\\d+) 提取 CRF，再在模板中写 {params}。其他命名捕获组也可用同名字段，未匹配的组留空。",
        "The regex matches the encoded file name without its extension. Use (?<params>crf\\d+) to extract CRF, then add {params} to the template. Other named groups can be used as {groupName}. Unmatched groups are empty.");
    public string VapourSynthPreviewBasketNamingParameters => Pick("手动填写压制参数（可选）", "Encoding parameters override (optional)");
    public string VapourSynthPreviewBasketNamingParametersHint => Pick(
        "{params} 依次使用手动填写的值、正则提取的值或压制任务的参数。都没有时留空。",
        "{params} uses the manual value, the regex capture, or the encoding job settings, in that order. It is empty if none are available.");
    public string VapourSynthPreviewBasketNamingPreview => Pick("文件名预览", "File name preview");
    public string VapourSynthPreviewBasketNamingEmptyResult => Pick(
        "模板生成的文件名为空，请填写文字或添加有值的字段。",
        "The template produced an empty file name. Add text or a field with a value.");
    public string VapourSynthPreviewBasketNamingInvalidTemplate(string field) => Pick(
        $"请检查模板中的 {field}，确认字段名、花括号和数字格式。", $"Check the field name, braces, and number format in {field}.");
    public string VapourSynthPreviewBasketNamingInvalidRegex(int offset) => Pick(
        $"正则表达式无效，请检查第 {offset + 1} 个字符附近。", $"Invalid regular expression. Check near character {offset + 1}.");
    public string VapourSynthPreviewBasketNamingRegexTimeout => Pick(
        "正则匹配超时，请简化表达式。", "The regular expression timed out. Try a simpler expression.");
    public string VapourSynthPreviewBookmarkedAddedStatus(int frame, int total) =>
        IsChinese ? $"已收藏第 {frame} 帧到对比篮（共 {total} 帧）。" : $"Bookmarked frame {frame} ({total} total).";
    public string VapourSynthPreviewBookmarkedRemovedStatus(int frame, int total) =>
        IsChinese ? $"已从对比篮移除第 {frame} 帧（剩余 {total} 帧）。" : $"Removed frame {frame} from basket ({total} left).";
    public string VapourSynthPreviewBasketExportingStatus(int totalImages) =>
        IsChinese ? $"正在导出 {totalImages} 张无损 PNG…" : $"Exporting {totalImages} lossless PNG frames...";
    public string VapourSynthPreviewBasketExportFailedStatus(string detail) =>
        Pick($"导出失败：{detail}", $"Export failed: {detail}");
    public string VapourSynthPreviewBasketOpenFailedStatus(string detail) =>
        Pick($"未能自动打开，请前往保存位置查看。{detail}", $"Couldn't open the export automatically. Open it from the saved location. {detail}");
    public string VapourSynthPreviewHtmlExportedStatus(string path, int count, double elapsedMs) =>
        IsChinese ? $"离线对比页已导出（{count} 张图，{elapsedMs / 1000.0:0.0}s）：{path}" : $"Offline HTML exported ({count} images, {elapsedMs / 1000.0:0.0}s): {path}";
    public string VapourSynthPreviewPngPackExportedStatus(string folderPath, int count, double elapsedMs) =>
        IsChinese
            ? $"已导出 {count} 张 PNG 图片（{elapsedMs / 1000.0:0.0}s），保存位置：{folderPath}"
            : $"Exported {count} PNG images ({elapsedMs / 1000.0:0.0}s) to {folderPath}";
    public string VapourSynthPreviewBasketSkippedFrameInfoNote => Pick(
        "部分输出已自带帧信息，已跳过重复叠加。",
        "Skipped duplicate frame info overlay on outputs that already had one.");
    public string VapourSynthPreviewCancelButton => Pick("取消", "Cancel");
    public string VapourSynthPreviewCancelledStatus => Pick("已取消当前操作。", "Operation cancelled.");
    public string VapourSynthPreviewInspectorTabWorst => Pick("质检", "QC");
    public string VapourSynthPreviewInspectorTabScenes => Pick("场景", "Scenes");
    public string VapourSynthPreviewWorstSkipHeader => Pick("跳过首尾", "Skip Ends");
    public string VapourSynthPreviewWorstSamplesHeader => Pick("抽样帧数", "Samples");
    public string VapourSynthPreviewWorstMetricHeader => Pick("指标", "Metric");
    public string VapourSynthPreviewWorstStartButton => Pick("开始片中抽样检测", "Run Mid-Clip Scan");
    public string VapourSynthPreviewWorstSendToBasketButton => Pick("加入对比篮", "Send to Basket");
    public string VapourSynthPreviewWorstNeedsCompareHint => Pick(
        "当前仅有 1 路输出，对比检错需要至少 2 路输出（A/B）。可启用第 2 个 set_output，或选择对比视频。",
        "Only 1 output is active. Comparison scan needs 2 outputs (A/B) — enable a second set_output or pick a video to compare.");
    public string VapourSynthPreviewPickCompareVideoButton => Pick("选择对比视频…", "Pick Video to Compare...");
    public string VapourSynthPreviewPickCompareVideoTitle => Pick("选择要对比的视频或脚本", "Select Video or Script to Compare");
    public string VapourSynthPreviewWorstScanningStatus(int sampleCount, double appliedSkipMinutes, bool adjusted) => IsChinese
        ? (adjusted
            ? $"正在片中抽样检测 {sampleCount} 帧（短片已自动调整为跳过首尾各 {appliedSkipMinutes:0.#} 分钟）…"
            : $"正在片中抽样检测 {sampleCount} 帧（跳过首尾各 {appliedSkipMinutes:0.#} 分钟）…")
        : (adjusted
            ? $"Scanning {sampleCount} sampled frames (short clip: skipping {appliedSkipMinutes:0.#} min each end)..."
            : $"Scanning {sampleCount} sampled frames (skipping {appliedSkipMinutes:0.#} min each end)...");
    public string VapourSynthPreviewWorstSummary(string metric, string backend, int count, double median, double p10OrP90, double minOrMax, double elapsedMs, bool higherIsWorse = false, int? targetOutputIndex = null)
    {
        var targetPart = targetOutputIndex is int outIdx
            ? (IsChinese ? $" · 输出 {outIdx}" : $" · Out {outIdx}")
            : string.Empty;
        if (higherIsWorse)
        {
            return IsChinese
                ? $"{metric}（{backend}{targetPart}）· {count} 帧 · {elapsedMs / 1000.0:0.0}s | 中位 {median:0.##} · P90 {p10OrP90:0.##} · 最高 {minOrMax:0.##}"
                : $"{metric} ({backend}{targetPart}) · {count}f · {elapsedMs / 1000.0:0.0}s | Med {median:0.##} · P90 {p10OrP90:0.##} · Max {minOrMax:0.##}";
        }

        return IsChinese
            ? $"{metric}（{backend}{targetPart}）· {count} 帧 · {elapsedMs / 1000.0:0.0}s | 中位 {median:0.##} · P10 {p10OrP90:0.##} · 最低 {minOrMax:0.##}"
            : $"{metric} ({backend}{targetPart}) · {count}f · {elapsedMs / 1000.0:0.0}s | Med {median:0.##} · P10 {p10OrP90:0.##} · Min {minOrMax:0.##}";
    }
    public string VapourSynthPreviewWorstAddedToBasketStatus(int count) =>
        IsChinese ? $"已将前 {count} 个最差帧加入对比篮。" : $"Added top {count} worst frames to Compare Basket.";
    public string VapourSynthPreviewWorstFailedStatus(string error) =>
        IsChinese ? $"抽样检测失败：{error}" : $"Worst-frame scan failed: {error}";
    public string VapourSynthPreviewSceneMarkInButton => Pick("起点 (I)", "In (I)");
    public string VapourSynthPreviewSceneMarkOutButton => Pick("终点 (O)", "Out (O)");
    public string VapourSynthPreviewSceneNeedInStatus => Pick("请先按 I 记下起点帧，再按 O 记下终点帧。", "Press I to mark the start frame before pressing O.");
    public string VapourSynthPreviewSceneDuplicateStatus(int startFrame, int endFrame) =>
        IsChinese ? $"场景区间 #{startFrame}–#{endFrame} 已存在。" : $"Scene range #{startFrame}–#{endFrame} already exists.";
    public string VapourSynthPreviewSceneEmptyHint => Pick(
        "按 I 记下起点帧，再按 O 记下终点帧即可添加场景区间；支持一键复制 replace_ranges、x264/x265 --zones 与 Av1an zones。",
        "Press I for start and O for end to add scene ranges, then copy replace_ranges, --zones, or Av1an zones.");
    public string VapourSynthPreviewScenePendingInText(int startFrame) =>
        IsChinese ? $"当前起点：#{startFrame}（移动至终点后按 O 添加）" : $"Pending In: #{startFrame} (seek and press O to finish)";
    public string VapourSynthPreviewSceneCopyReplaceRangesButton => Pick("复制 replace_ranges", "Copy replace_ranges");
    public string VapourSynthPreviewSceneCopyZonesButton => Pick("复制 --zones", "Copy --zones");
    public string VapourSynthPreviewSceneCopyAv1anZonesButton => Pick("复制 Av1an zones", "Copy Av1an zones");
    public string VapourSynthPreviewSceneCopiedStatus => Pick("已复制场景区间代码。", "Scene ranges copied.");
    public string VapourSynthPreviewAutoCropButton => Pick("自动黑边", "AutoCrop");
    public string VapourSynthPreviewCropOverlayToggle => Pick("黑边遮罩", "Overlay");
    public string VapourSynthPreviewCropOverlayTooltip => Pick(
        "开启后在原画面上用半透明遮罩标出裁切边界；关闭后直接预览裁切结果。",
        "Show semi-transparent crop borders on the original frame; turn off to preview the cropped image.");
    public string VapourSynthPreviewCropOddWarning(int stepW, int stepH) => IsChinese
        ? $"当前格式要求 {stepW}×{stepH} 对齐，奇数裁切可能导致 VapourSynth 报错。"
        : $"Current format requires {stepW}×{stepH} alignment; odd crop values may fail in VapourSynth.";
    public string VapourSynthPreviewPreviousChapterButton => Pick("上一章", "Previous Chapter");
    public string VapourSynthPreviewEmbeddedChaptersLoadedStatus(int count) => IsChinese
        ? $"已读取媒体内嵌章节（共 {count} 条）。"
        : $"Loaded {count} embedded chapter(s) from media.";
    public string VapourSynthPreviewReturnToScriptButton => Pick("返回原脚本", "Return to Script");
    public string VapourSynthPreviewAutoCropRunningStatus => Pick("正在片中抽样检测黑边…", "Detecting letterbox borders...");
    public string VapourSynthPreviewAutoCropDoneStatus(int left, int top, int right, int bottom, double elapsedMs) => IsChinese
        ? $"自动黑边检测完成：左 {left}、上 {top}、右 {right}、下 {bottom}（{elapsedMs:0} ms）。"
        : $"AutoCrop: L={left}, T={top}, R={right}, B={bottom} ({elapsedMs:0} ms).";
    public string VapourSynthPreviewAutoCropFailedStatus(string error) =>
        IsChinese ? $"自动黑边检测失败：{error}" : $"AutoCrop failed: {error}";
    public string VapourSynthPreviewAutoCropRemainderUnavailable => Pick("补边滤镜未能出帧，已保留对齐裁切值。", "The border-fill filter could not render. The aligned crop values were kept.");
    public string VapourSynthPreviewInsertToEditorButton => Pick("插回编辑器", "Insert to Editor");
    public string VapourSynthPreviewInsertReplaceRangesButton => Pick("插回 replace_ranges", "Insert replace_ranges");
    public string VapourSynthPreviewSmartInsertedStatus(string variableName, int lineNumber, bool updatedInPlace) => IsChinese
        ? (updatedInPlace
            ? $"已原地更新 {variableName} 的语句（第 {lineNumber} 行），按 Ctrl+Z 可撤销。"
            : $"已智能插入到 {variableName}（第 {lineNumber} 行），按 Ctrl+Z 可撤销。")
        : (updatedInPlace
            ? $"Updated {variableName} in place (line {lineNumber}). Press Ctrl+Z in editor to undo."
            : $"Inserted for {variableName} (line {lineNumber}). Press Ctrl+Z in editor to undo.");
    public string VapourSynthPreviewNoBoundEditorFallbackStatus => Pick(
        "当前为临时快速对比会话，未绑定脚本，已将代码复制到剪贴板。",
        "No script tab is bound to this quick compare session; code copied to clipboard instead.");
    public string VapourSynthPreviewQuickCompareTitle(string nameA, string nameB) => $"{nameA} vs {nameB}";
    public string VapourSynthPreviewDropCompareLoadingStatus(string nameA, string nameB) => IsChinese
        ? $"正在加载对比：{nameA} vs {nameB}…"
        : $"Loading comparison: {nameA} vs {nameB}...";
    public string VapourSynthPreviewDropCompareUnsupportedStatus => Pick(
        "请拖入视频文件或 VapourSynth 脚本（.vpy / .py）进行对比。",
        "Drop a video file or VapourSynth script (.vpy / .py) to compare.");
    public string VapourSynthPreviewCompareOutputAHeader => Pick("输出 A", "Output A");
    public string VapourSynthPreviewCompareOutputBHeader => Pick("输出 B", "Output B");
    public string VapourSynthPreviewCompareSwapButton => Pick("交换 A/B", "Swap A/B");
    public string VapourSynthPreviewCompareCenterSplitButton => Pick("分割线居中", "Center Split");
    public string VapourSynthPreviewCompareDiffGainHeader => Pick("差异增益", "Diff Gain");
    public string VapourSynthPreviewCompareDiffGainLabel(PreviewDifferenceGain gain) => gain switch
    {
        PreviewDifferenceGain.X4 => "×4",
        PreviewDifferenceGain.X16 => "×16",
        PreviewDifferenceGain.Boost => Pick("增强", "Boost"),
        _ => "×1"
    };
    public string VapourSynthPreviewCompareSizeAlignmentHeader => Pick("对齐", "Align");
    public string VapourSynthPreviewCompareSizeAlignmentLabel(PreviewCompareSizeAlignment alignment) => alignment switch
    {
        PreviewCompareSizeAlignment.UniformFit => Pick("等比缩放", "Uniform Scale"),
        _ => Pick("居中 1:1", "Center 1:1")
    };
    public string VapourSynthPreviewCompareReadyStatus(int outputA, int frameA, int outputB, int frameB) =>
        IsChinese
            ? $"对比已就绪：输出 {outputA} 第 {frameA} 帧 / 输出 {outputB} 第 {frameB} 帧。"
            : $"Compare ready: Output {outputA} frame {frameA} / Output {outputB} frame {frameB}.";
    public string VapourSynthPreviewCompareSecondaryFrameHint(int outputIndex, int frameNumber) =>
        IsChinese ? $"B：输出 {outputIndex} · 第 {frameNumber} 帧" : $"B: Output {outputIndex} · Frame {frameNumber}";
    public string VapourSynthPreviewCompareDimensionMismatchHint(int widthA, int heightA, int widthB, int heightB) =>
        IsChinese
            ? $"尺寸：A {widthA}×{heightA} / B {widthB}×{heightB}"
            : $"Size: A {widthA}×{heightA} / B {widthB}×{heightB}";
    public string VapourSynthPreviewComparePropsSectionHeader(string slot, int outputIndex, int frameNumber) =>
        IsChinese
            ? $"── {slot}：输出 {outputIndex} · 第 {frameNumber} 帧 ──"
            : $"── {slot}: Output {outputIndex} · Frame {frameNumber} ──";
    public string VapourSynthPreviewInsertFrameButton => Pick("插入帧号", "Insert Frame");
    public string VapourSynthPreviewQuickSnapshotMenu => Pick("快速截图", "Quick Snapshot");
    public string VapourSynthPreviewShortcutsButton => Pick("查看快捷键 (F1)", "Keyboard shortcuts (F1)");
    public string VapourSynthPreviewShortcutsTitle => Pick("预览快捷键", "Preview Shortcuts");
    public string VapourSynthPreviewInsertedFrameStatus(int frameNumber) =>
        IsChinese ? $"已将帧号 {frameNumber} 插入编辑器。" : $"Inserted frame {frameNumber} into the editor.";
    public string VapourSynthPreviewCopiedFrameNumberStatus(int frameNumber) =>
        IsChinese ? $"已复制帧号 {frameNumber}。" : $"Copied frame number {frameNumber}.";
    public string VapourSynthScriptToolsButton => Pick("脚本工具", "Script Tools");
    public string VapourSynthReloadFromDiskItem => Pick("从磁盘重新加载", "Reload from Disk");
    public string VapourSynthReloadDiscardTitle => Pick("放弃未保存修改？", "Discard unsaved changes?");
    public string VapourSynthReloadDiscardMessage => Pick("当前标签有未保存修改。重新加载会覆盖编辑器里的内容。", "This tab has unsaved changes. Reloading from disk will overwrite your edits.");
    public string VapourSynthReloadDiscardPrimary => Pick("重新加载", "Reload");
    public string VapourSynthRefreshRuntimeCacheItem => Pick("刷新插件与语言缓存", "Refresh Plugin & Language Cache");
    public string VapourSynthRefreshRuntimeCacheDoneStatus => Pick("已刷新插件与语言缓存。", "Plugin and language cache refreshed.");
    public string VapourSynthToggleWordWrapItem => Pick("切换自动换行（Alt+Z）", "Toggle Word Wrap (Alt+Z)");
    public string VapourSynthCopyFilePathMenu => Pick("复制文件路径", "Copy File Path");
    public string VapourSynthRevealInExplorerMenu => Pick("在资源管理器中显示", "Reveal in Explorer");
    public string VapourSynthCopiedFilePathStatus => Pick("已复制文件路径。", "File path copied.");
    public string VapourSynthCopyLogButton => Pick("复制日志", "Copy Log");
    public string VapourSynthCopiedLogStatus => Pick("已复制日志。", "Log copied.");
    public string VapourSynthLogJumpHint => Pick("双击含行号的日志可跳转到对应代码行。", "Double-click a log line with a line number to jump to it.");
    public string VapourSynthPreviewAdvancedSettingsButton => Pick("高级设置", "Advanced");
    public string VapourSynthPreviewCropButton => Pick("裁切助手", "Crop");
    public string VapourSynthPreviewStepHeader => Pick("步长（帧）", "Step (frames)");
    public string VapourSynthPreviewFirstFrameButton => Pick("第一帧", "First Frame");
    public string VapourSynthPreviewFrameStepBackButton => Pick("按设定帧数后退", "Step back by frames");
    public string VapourSynthPreviewPlayPauseButton => Pick("播放/暂停", "Play/Pause");
    public string VapourSynthPreviewFrameStepForwardButton => Pick("按设定帧数前进", "Step forward by frames");
    public string VapourSynthPreviewLastFrameButton => Pick("最后一帧", "Last Frame");
    public string VapourSynthPreviewTimeStepBackButton => Pick("按设定秒数后退", "Step back by seconds");
    public string VapourSynthPreviewTimeStepForwardButton => Pick("按设定秒数前进", "Step forward by seconds");
    public string VapourSynthPreviewTimelineModeHeader => Pick("显示模式", "Display");
    public string VapourSynthPreviewTimelineFramesMode => Pick("帧", "Frames");
    public string VapourSynthPreviewTimelineTimeMode => Pick("时间", "Time");
    public string VapourSynthPreviewTimeStepHeader => Pick("步长（秒）", "Step (s)");
    public string VapourSynthPreviewImportChaptersButton => Pick("导入章节", "Import Chapters");
    public string VapourSynthPreviewExportChaptersButton => Pick("导出章节", "Export Chapters");
    public string VapourSynthPreviewAddChapterButton => Pick("添加章节", "Add Chapter");
    public string VapourSynthPreviewEditChapterButton => Pick("编辑章节", "Edit Chapter");
    public string VapourSynthPreviewDeleteChapterButton => Pick("删除章节", "Delete Chapter");
    public string VapourSynthPreviewNextChapterButton => Pick("下一章", "Next Chapter");
    public string VapourSynthPreviewNoChapters => Pick("暂无章节", "No chapters");
    public string VapourSynthPreviewSelectChapter => Pick("跳转到章节", "Go to chapter");
    public string VapourSynthPreviewChapterDialogTitle => Pick("章节", "Chapter");
    public string VapourSynthPreviewChapterTitleHeader => Pick("章节名", "Title");
    public string VapourSynthPreviewChapterTimecodeHeader => Pick("时间码", "Timecode");
    public string VapourSynthPreviewChapterFileTypeDescription => Pick("章节文件", "Chapter File");
    public string VapourSynthPreviewOgmChapterFileTypeDescription => Pick("OGM 章节文本", "OGM Chapter Text");
    public string VapourSynthPreviewXmlChapterFileTypeDescription => Pick("Matroska Chapters XML", "Matroska Chapters XML");
    public string VapourSynthPreviewChapterFallbackTitle(int index) =>
        IsChinese ? $"章节 {index:00}" : $"Chapter {index:00}";
    public string VapourSynthPreviewChaptersImportedStatus(int count) =>
        IsChinese ? $"已导入 {count} 个章节。" : $"Imported {count} chapters.";
    public string VapourSynthPreviewChaptersExportedStatus(int count, string filePath) =>
        IsChinese ? $"已导出 {count} 个章节：{filePath}" : $"Exported {count} chapters: {filePath}";
    public string VapourSynthPreviewNoChaptersFoundStatus => Pick("没有找到有效章节。", "No valid chapters were found.");
    public string VapourSynthPreviewChapterAddedStatus(string title) =>
        IsChinese ? $"已添加章节：{title}" : $"Added chapter: {title}";
    public string VapourSynthPreviewChapterUpdatedStatus(string title) =>
        IsChinese ? $"已更新章节：{title}" : $"Updated chapter: {title}";
    public string VapourSynthPreviewChapterDeletedStatus(string title) =>
        IsChinese ? $"已删除章节：{title}" : $"Deleted chapter: {title}";
    public string VapourSynthPreviewChapterImportFailedStatus(string detail) =>
        IsChinese ? $"章节导入失败：{detail}" : $"Chapter import failed: {detail}";
    public string VapourSynthPreviewChapterExportFailedStatus(string detail) =>
        IsChinese ? $"章节导出失败：{detail}" : $"Chapter export failed: {detail}";
    public string VapourSynthPreviewChapterDialogFailedStatus(string detail) =>
        IsChinese ? $"打开章节编辑对话框失败：{detail}" : $"Opening the chapter dialog failed: {detail}";
    public string VapourSynthPreviewChapterTimecodeInvalidStatus =>
        Pick("时间码格式无效，请使用 HH:MM:SS.mmm。", "Invalid timecode. Use HH:MM:SS.mmm.");
    public string VapourSynthPreviewCropModeHeader => Pick("裁切模式", "Crop Mode");
    public string VapourSynthPreviewCropAbsoluteMode => Pick("绝对", "Absolute");
    public string VapourSynthPreviewCropRelativeMode => Pick("相对", "Relative");
    public string VapourSynthPreviewCropLeftHeader => Pick("左", "Left");
    public string VapourSynthPreviewCropTopHeader => Pick("上", "Top");
    public string VapourSynthPreviewCropWidthHeader => Pick("宽", "Width");
    public string VapourSynthPreviewCropHeightHeader => Pick("高", "Height");
    public string VapourSynthPreviewCropRightHeader => Pick("右", "Right");
    public string VapourSynthPreviewCropBottomHeader => Pick("下", "Bottom");
    public string VapourSynthPreviewCopyCropCommandButton => Pick("复制裁切命令", "Copy Crop");
    public string VapourSynthPreviewAdvancedSettingsTitle => Pick("预览高级设置", "Preview Advanced Settings");
    public string VapourSynthPreviewOutputSyncHeader => Pick("输出同步", "Output Sync");
    public string VapourSynthPreviewOutputSyncRemember => Pick("记住各输出状态", "Remember Per Output");
    public string VapourSynthPreviewOutputSyncFrame => Pick("按帧同步", "Sync by Frame");
    public string VapourSynthPreviewOutputSyncTimestamp => Pick("按时间戳同步", "Sync by Timestamp");
    public string VapourSynthPreviewOutputSyncTimeline => Pick("跟随时间线模式", "Follow Timeline Mode");
    public string VapourSynthPreviewSilentSnapshotHeader => Pick("静默保存快照", "Silent Snapshot");
    public string VapourSynthPreviewSnapshotTemplateHeader => Pick("快照模板", "Snapshot Template");
    public string VapourSynthPreviewSnapshotTemplateHint => Pick(
        "可用占位符：{scriptName} {output} {frame} {time} {ext}。",
        "Placeholders: {scriptName} {output} {frame} {time} {ext}.");
    public string VapourSynthPreviewScalingAlgorithmHeader => Pick("缩放算法", "Scaling Algorithm");
    public string VapourSynthPreviewScalingAlgorithmNearest => Pick("Nearest Neighbor", "Nearest Neighbor");
    public string VapourSynthPreviewScalingAlgorithmBilinear => Pick("Bilinear", "Bilinear");
    public string VapourSynthPreviewAdvancedSettingsSavedStatus => Pick("预览高级设置已更新。", "Preview advanced settings updated.");
    public string VapourSynthPreviewAdvancedSettingsFailedStatus(string detail) =>
        IsChinese ? $"打开预览高级设置失败：{detail}" : $"Opening preview advanced settings failed: {detail}";
    public string VapourSynthPreviewEvaluatingStatus(string documentName) =>
        IsChinese ? $"正在运行脚本：{documentName}" : $"Evaluating script: {documentName}";
    public string VapourSynthPreviewSessionReadyStatus => Pick(
        "脚本运行成功，可以开始预览。",
        "The script is ready for preview.");
    public string VapourSynthPreviewOpenedStatus(string documentName) =>
        IsChinese ? $"预览已打开：{documentName}" : $"Preview opened: {documentName}";
    public string VapourSynthPreviewReadyStatus(int outputIndex, int frameNumber) =>
        IsChinese
            ? $"输出 {outputIndex} 的第 {frameNumber} 帧已就绪。"
            : $"Output {outputIndex}, frame {frameNumber} is ready.";
    public string VapourSynthPreviewRenderFailedStatus(string detail) =>
        IsChinese ? $"预览失败：{detail}" : $"Preview failed: {detail}";
    public string VapourSynthPreviewEvaluationFailedStatus => Pick(
        "脚本运行失败，未打开预览。详细错误请查看下方日志。",
        "Script evaluation failed. Preview was not opened. See the log below.");
    public string VapourSynthEncodePreparationFailedStatus => Pick(
        "压制准备失败。详见下方日志。",
        "Encode preparation failed. See the log below.");
    public string VapourSynthPreviewPlaybackStatus => Pick("正在播放预览。", "Playing preview.");
    public string VapourSynthPreviewSnapshotFileTypeDescription => Pick("PNG 图像", "PNG Image");
    public string VapourSynthPreviewSnapshotSavedStatus(string filePath) =>
        IsChinese ? $"已保存当前帧：{filePath}" : $"Saved current frame: {filePath}";
    public string VapourSynthPreviewSnapshotSaveFailedStatus(string detail) =>
        IsChinese ? $"保存当前帧失败：{detail}" : $"Saving the current frame failed: {detail}";
    public string VapourSynthPreviewAllSnapshotsSavedStatus(int savedCount, int totalCount, int frameNumber) =>
        IsChinese
            ? $"已保存 {savedCount}/{totalCount} 个输出的第 {frameNumber} 帧。"
            : $"Saved frame {frameNumber} for {savedCount}/{totalCount} outputs.";
    public string VapourSynthPreviewAllSnapshotsFailedStatus(string detail) =>
        IsChinese ? $"保存所有输出失败：{detail}" : $"Saving all outputs failed: {detail}";
    public string VapourSynthPreviewFrameCopiedStatus => Pick("已复制当前帧到剪贴板。", "Copied the current frame to the clipboard.");
    public string VapourSynthPreviewFrameCopyFailedStatus(string detail) =>
        IsChinese ? $"复制当前帧失败：{detail}" : $"Copying the current frame failed: {detail}";
    public string VapourSynthPreviewCropCommandCopiedStatus => Pick("已复制裁切命令。", "Copied the crop command.");
    public string VapourSynthPreviewCropCommandCopyFailedStatus(string detail) =>
        IsChinese ? $"复制裁切命令失败：{detail}" : $"Copying the crop command failed: {detail}";
    public string VapourSynthPreviewSnapshotTemplateFailedStatus(string detail) =>
        IsChinese ? $"快照模板不可用，已切回手动保存：{detail}" : $"The snapshot template is invalid. Falling back to manual save: {detail}";
    public string VapourSynthEditorAssetsMissingStatus(string assetPath) =>
        IsChinese ? $"缺少编辑器组件文件：{assetPath}" : $"Editor component files were not found: {assetPath}";
    public string VapourSynthEditorLoadFailedStatus(string detail) =>
        IsChinese ? $"编辑器初始化失败：{detail}" : $"Failed to initialize the editor: {detail}";
    public string VapourSynthEditorBridgeFailedStatus(string detail) =>
        IsChinese ? $"编辑器通信异常：{detail}" : $"Editor communication error: {detail}";
    public string VapourSynthLanguageRuntimeUnavailableStatus(string detail) =>
        IsChinese ? $"编辑器已启动，但 VapourSynth 语言功能不可用：{detail}" : $"The editor started, but VapourSynth language features are unavailable: {detail}";
    public string NewButton => Pick("新建", "New");
    public string SaveButton => Pick("保存", "Save");
    public string SettingsTitle => Pick("设置", "Settings");
    public string SettingsGeneralTitle => Pick("常规", "General");
    public string SettingsBehaviorTitle => Pick("行为", "Behavior");
    public string ThemeHeader => Pick("主题", "Theme");
    public string LanguageHeader => Pick("语言", "Language");
    public string ToggleOnLabel => Pick("开", "On");
    public string ToggleOffLabel => Pick("关", "Off");
    public string PreferSystemEncodersHeader => Pick("本地缺失时回退系统编码器", "Fall back to system encoders when local is missing");
    public string PreferSystemEncodersTooltip => Pick(
        "工作目录中未找到某个编码器时，自动从系统 PATH 中查找同名可执行文件；关闭后仅使用工作目录内的本地编码器。",
        "When an encoder is not found in the workspace folder, search the system PATH for a matching executable. When off, only local workspace encoders are used.");
    public string AutoCheckUpdatesHeader => Pick("启动时自动检查程序更新", "Check app updates on startup");
    public string AutoCheckUpdatesTooltip => Pick(
        "每次启动 FlowEncode 时自动连接 GitHub 检查是否有新版本。关闭后仍可手动在设置页检查更新。",
        "Automatically checks GitHub for new FlowEncode versions on each startup. When off, you can still check manually from the Settings page.");
    public string IndependentConcurrencyHeader => Pick("音频和蓝光解复用单独计数", "Separate audio and demux limits");
    public string IndependentConcurrencyHint => Pick(
        "开启后，音频转码和蓝光解复用各自额外保留 1 个并发名额，不占用视频压制上限；Av1an 并行压制期间仍会独占视频并发。",
        "When enabled, audio transcode and Blu-ray demux each get 1 extra slot outside the video limit. Parallel Av1an encodes still run exclusively among video jobs.");
    public string ExclusiveVideoWait => Pick(
        "Av1an 分块并行压制需要独占视频并发，请等待当前视频任务完成后再启动。",
        "Parallel Av1an encoding requires exclusive video access. Wait for active video jobs to finish.");

    public string MaxConcurrentEncodingJobsHeader => Pick("并发任务数", "Concurrent Jobs");
    public string QueueCompletionActionHeader => Pick("全部任务完成后", "After Queue Finishes");
    public string AppUpdateSectionTitle => Pick("程序更新", "App Updates");
    public string CheckUpdatesButton => Pick("检查更新", "Check for Updates");
    public string CheckingUpdatesButton => Pick("检查中...", "Checking...");
    public string DownloadingUpdateButton => Pick("下载中...", "Downloading...");
    public string DownloadingUpdateButtonWithProgress(int progressPercent) =>
        IsChinese
            ? $"下载中 {progressPercent}%"
            : $"Downloading {progressPercent}%";
    public string WorkspaceDirectoryHeader => Pick("工作目录", "Workspace Folder");
    public string SetupGuideButton => Pick("首启引导", "Setup Guide");
    public string SetupGuideTitle => Pick("首次启动环境引导", "First-run Environment Guide");
    public string SetupGuideRefreshButton => Pick("重新检测", "Recheck");
    public string SetupGuideRefreshingButton => Pick("检测中...", "Checking...");
    public string OpenWorkspaceFolderButton => Pick("打开目录", "Open Folder");
    public string SetupAv1anCompatibleStatus => Pick("兼容当前版本", "Compatible");
    public string SetupAv1anCompatibilityPendingStatus => Pick("已检测到可执行文件，待验证版本兼容性", "Executable detected; compatibility pending");

    public string RecommendedVersionHelp => Pick("推荐版本已通过配套兼容性验证，通常无需更新。", "The recommended versions have been tested together; routine updates are usually unnecessary.");
    public string SetupCheckAndUpdateButton => Pick("检查并更新", "Check and update");
    public string SetupRepairDependenciesButton => Pick("修复依赖", "Repair dependencies");
    public string SetupGuideCheckUpdatesButton => Pick("核对推荐版本", "Check Recommended Versions");
    public string SetupGuideCloseButton => Pick("进入工作台", "Enter Workspace");
    public string SetupGuidePreviousButton => Pick("上一页", "Previous");
    public string SetupGuideNextButton => Pick("下一页", "Next");
    public string SetupGuideLocalCheckIdleStatus => Pick("本地环境状态：尚未检测。", "Local environment status has not been checked.");
    public string SetupGuideLocalRefreshCompletedStatus => Pick("本地环境状态已更新。", "Local environment status refreshed.");
    public string SetupGuideLocalCheckedAtLabel(DateTimeOffset time) =>
        IsChinese
            ? $"本地检测：{time.ToLocalTime():yyyy-MM-dd HH:mm:ss}"
            : $"Local check: {time.ToLocalTime():yyyy-MM-dd HH:mm:ss}";

    public string SetupGuideRemoteCheckedAtLabel(DateTimeOffset time) =>
        IsChinese
            ? $"推荐版本核对：{time.ToLocalTime():yyyy-MM-dd HH:mm:ss}"
            : $"Recommended version check: {time.ToLocalTime():yyyy-MM-dd HH:mm:ss}";
    public string ClearManualPinButton => Pick("取消固定", "Clear Pin");
    public string ManualToolPinnedStatus(string dependencyLabel) =>
        IsChinese
            ? $"{dependencyLabel} 已固定为手动选择路径。"
            : $"{dependencyLabel} was pinned to the selected path.";
    public string ManualToolPinClearedStatus(string dependencyLabel) =>
        IsChinese
            ? $"{dependencyLabel} 已取消手动固定。"
            : $"{dependencyLabel} manual pin was cleared.";
    public string ManualToolSelectUnsupported => Pick("当前依赖不支持手动选择可执行文件。", "This dependency does not support manual executable selection.");
    public string ManualToolInvalidSelection => Pick("请选择有效的可执行文件。", "Choose a valid executable file.");
    public string ManualToolUpdateOverrideTitle => Pick("覆盖手动固定路径", "Override Manual Pin");
    public string ManualToolUpdateOverrideMessage(string dependencyLabel) =>
        IsChinese
            ? $"{dependencyLabel} 当前使用手动固定路径。继续更新会取消手动固定，并改用程序自动安装/更新的版本。是否继续？"
            : $"{dependencyLabel} currently uses a manually pinned path. Continuing will clear the manual pin and use the app-managed updated version. Continue?";
    public string ManualToolPinnedUpdateBlocked(string dependencyLabel) =>
        IsChinese
            ? $"{dependencyLabel} 当前使用手动固定路径。请先确认取消固定，再执行自动更新。"
            : $"{dependencyLabel} currently uses a manually pinned path. Confirm clearing the pin before running the automatic update.";
    public string ImportButton => Pick("导入", "Import");
    public string ExportButton => Pick("导出", "Export");
    public string InstallButton => Pick("安装", "Install");
    public string UpdateButton => Pick("更新", "Update");
    public string UninstallButton => Pick("卸载", "Uninstall");
    public string UninstallTooltip => Pick("卸载 FlowEncode 管理的这份安装。", "Uninstall the copy managed by FlowEncode.");
    public string SetupDependencyUninstallUnavailable => Pick(
        "这项依赖由外部管理，请通过原安装方式卸载。",
        "This dependency is managed outside FlowEncode. Use its original installation method to uninstall it.");
    public string ReleasePageButton => Pick("发布页", "Release Page");
    public string EnvironmentAndDependenciesTitle => Pick("环境与依赖", "Environment & Dependencies");
    public string WriteSystemPathButton => Pick("写入系统 PATH", "Write System PATH");
    public string SystemPathHint => Pick(
        "一键将已安装和已检测到的编码器、工具及 Python 命令目录加入系统 PATH，供所有用户使用。需要管理员授权；安装新工具或迁移工作目录后可再次点击更新。",
        "Add installed and detected encoders, tools, and Python command directories to the system PATH for all users. Administrator authorization is required. Run again after installing tools or moving the workspace.");
    public string SystemPathWritingStatus => Pick("正在检测工具并写入系统 PATH，请在 Windows 提示时允许管理员授权…", "Detecting tools and updating the system PATH. Allow administrator authorization when Windows prompts…");
    public string SystemPathWrittenStatus(int count, bool changed) => IsChinese
        ? $"{(changed ? "已更新系统 PATH" : "系统 PATH 已包含所需目录")}（{count} 个目录）。请重新打开终端或相关应用。"
        : $"{(changed ? "System PATH updated" : "System PATH already contains the required directories")} ({count} directories). Reopen terminals or related applications.";
    public string SystemPathCancelledStatus => Pick("已取消管理员授权，系统 PATH 未改动。", "Administrator authorization cancelled. The system PATH was not changed.");
    public string SystemPathFailedStatus(string detail) => Pick($"写入系统 PATH 失败：{detail}", $"Failed to update the system PATH: {detail}");
    public string SystemPathErrorTitle => Pick("写入系统 PATH 失败", "System PATH Update Failed");
    public string TemplateSourceUser => Pick("用户", "User");
    public string TemplateSourcePinned => Pick("置顶", "Pinned");
    public string PinTemplateButton => Pick("置顶", "Pin");
    public string UnpinTemplateButton => Pick("取消置顶", "Unpin Template");
    public string DeleteTemplateButton => Pick("删除模板", "Delete Template");
    public string JobMenuStart => Pick("开始", "Start");
    public string JobMenuCancel => Pick("取消任务", "Cancel Job");
    public string JobMenuRestart => Pick("重启任务", "Restart Job");
    public string JobMenuDelete => Pick("删除任务", "Delete Job");
    public string JobMenuCompareWithSource => Pick("与源文件对比", "Compare with Source");
    public string JobMenuGpuQualityCheck => Pick("GPU 画质抽检 (FFVship)", "GPU Quality Check (FFVship)");
    public string GpuQualityCheckButton => Pick("GPU 质检", "GPU QC");
    public string GpuQualityCheckTitle => Pick("GPU 成片画质抽检", "GPU Encoded Quality Check");
    public string GpuQualityCheckMetricHeader => Pick("评分指标", "Metric");
    public string GpuQualityCheckSamplingHeader => Pick("抽帧间隔", "Frame Sampling");
    public string GpuQualityCheckStartButton => Pick("开始抽检", "Start Check");
    public string GpuQualityCheckCompareWorstButton => Pick("定位最差帧对比", "Compare Worst Frame");
    public string GpuQualityCheckCompareFrameButton => Pick("对比", "Compare");
    public string GpuQualityCheckRunningTitle => Pick("GPU 画质抽检中", "Running GPU Quality Check");
    public string GpuQualityCheckResultTitle => Pick("GPU 画质抽检结果", "GPU Quality Check Result");
    public string GpuQualityCheckFailedTitle => Pick("GPU 画质抽检失败", "GPU Quality Check Failed");
    public string GpuQualityCheckSourceMissingMessage => Pick(
        "未找到原片视频文件，请确认原片仍在原路径且可读。",
        "Source video was not found. Make sure the original file is still accessible.");
    public string GpuQualityCheckMissingToolMessage => Pick(
        "未检测到 FFVship。请在「设置 → 环境与依赖」中导入 FFVship，或将其加入系统 PATH 后重试。",
        "FFVship was not found. Import FFVship under Settings → Environment & Dependencies or add it to PATH, then try again.");
    public string GpuQualityCheckCvvdpNote => Pick(
        "CVVDP 是时域指标，FFVship 会固定逐帧顺序评分。",
        "CVVDP is a temporal metric, so FFVship always scores sequentially frame by frame.");
    public string GpuQualityCheckWorstFramesHeader => Pick("最差帧（点击可打开 A/B 对比）", "Worst frames (click Compare for A/B preview)");
    public string JobMenuCompareWithSourceBusy => Pick("与源文件对比（正在处理中）", "Compare with Source (Busy)");
    public string JobMenuCompareWithSourceBusyToolTip => Pick(
        "已有预览或对比任务正在处理，请等待完成后再操作。",
        "Another preview or comparison task is already running. Please wait for it to finish.");
    public string CompareWithSourceFailedTitle => Pick("无法打开对比预览", "Unable to Open Compare Preview");
    public string CompareWithSourceFailedMessage => Pick(
        "对比预览加载失败。请确认源文件和输出文件可读，且 VapourSynth 源滤镜可用。",
        "Failed to load the comparison preview. Make sure both files are readable and a VapourSynth source plugin is available.");
    public string CompareSourceOutputLabel(string fileName) => Pick($"源 · {fileName}", $"Source · {fileName}");
    public string CompareFilteredOutputLabel(string fileName) => Pick($"滤镜 · {fileName}", $"Filtered · {fileName}");
    public string CompareEncodedOutputLabel(string fileName) => Pick($"成片 · {fileName}", $"Encode · {fileName}");
    public string VapourSynthPreviewFrameInfoHudToggle => Pick("帧信息", "FrameInfo");
    public string QueueSelectAllButton => Pick("全选", "Select All");
    public string QueueInvertSelectionButton => Pick("反选", "Invert");
    public string QueueClearSelectionButton => Pick("清空选择", "Clear Selection");
    public string QueueBatchStartButton => Pick("批量开始", "Start Selected");
    public string QueueBatchCancelButton => Pick("批量取消", "Cancel Selected");
    public string QueueBatchDeleteButton => Pick("批量删除", "Delete Selected");
    public string OkButton => Pick("确定", "OK");
    public string OverwriteButton => Pick("覆盖", "Overwrite");
    public string CancelButton => Pick("取消", "Cancel");
    public string DontSaveButton => Pick("不保存", "Don't Save");
    public string DefaultProgressPrimary => "0%   0/? frames";
    public string DefaultProgressSecondary => Pick("预计剩余 --:--:--   预计大小 --", "eta --:--:--   est. size --");
    public string EtaPrefix => Pick("预计剩余", "eta");
    public string EstimatedSizePrefix => Pick("预计大小", "est. size");
    public string SvtAv1TwoPassOverlayConflict =>
        Pick(
            "SVT-AV1 的 2-Pass 与 `--enable-overlays 1` 冲突。请在自定义参数中移除该项，或改为 `--enable-overlays 0`。",
            "SVT-AV1 2-pass conflicts with `--enable-overlays 1`. Remove it from custom arguments or change it to `--enable-overlays 0`.");
    public string DescribeArgumentConflict(EncoderArgumentConflict conflict)
    {
        return conflict.Kind switch
        {
            EncoderArgumentConflictKind.OppositeSwitches => DescribeOppositeSwitchConflict(conflict),
            _ => DescribeConflictingValueConflict(conflict)
        };
    }

    public string QueuePreparing => Pick("环境已就绪，等待首次刷新。", "Environment ready. Waiting for first refresh.");
    public string AutoCompressionIdleStatus => Pick("等待自动压制任务。", "Waiting for an auto-encode task.");
    public string AudioProcessingIdleStatus => Pick("等待音频转码任务。", "Waiting for an audio transcode task.");
    public string BluRayDemuxIdleStatus => Pick("等待解复用任务。", "Waiting for a demux task.");
    public string OutputPreviewUpdating => Pick("正在更新输出建议...", "Updating output suggestion...");
    public string DraftInputPreparingPreviewTitle => Pick("正在准备命令预览", "Preparing command preview");
    public string DraftInputPreparingPreviewNotes => Pick("路径已更新，正在刷新输出建议和命令预览。", "Path updated. Refreshing the output suggestion and command preview.");
    public string AutoCompressionInputPreparingStatus => Pick("路径已更新，正在准备自动压制预览。", "Path updated. Preparing the auto-encode preview.");
    public string AudioProcessingInputPreparingStatus => Pick("路径已更新，正在准备音频转码预览。", "Path updated. Preparing the audio transcode preview.");
    public string BluRayDemuxInputPreparingStatus => Pick("路径已更新，正在准备输入源状态。", "Path updated. Preparing the source state.");
    public string BluRayDemuxSourceReadyStatus => Pick("输入源已选择，点击「扫描源」读取播放列表或轨道。", "Source selected. Click Scan Source to read playlists or tracks.");
    public string BluRayDiscSummaryPlaceholder => Pick("选择蓝光目录或包含 MKV 的文件夹（eac3to）后点击「扫描源」。", "Choose a Blu-ray folder or a folder containing MKV files (eac3to), then click Scan Source.");
    public string BluRayPlaylistSummaryPlaceholder => Pick("扫描完成后，从左侧列表中选择播放列表或 MKV 文件以加载轨道。", "After scanning, select a playlist or MKV file on the left to load its tracks.");
    public string AudioSourceInfoPlaceholder => Pick("选择音频源后自动读取声道、位深和采样率。", "Channel layout, bit depth, and sample rate are detected automatically once a source is selected.");
    public string AudioSourceInspectingStatus => Pick("正在分析音频源信息。", "Inspecting audio source information.");
    public string AudioCapabilityPreparing => Pick("正在检查音频转码所需的依赖。", "Checking audio transcode dependencies.");
    public string InitialPreviewTitle => Pick("选择一个模板以生成命令预览", "Select a template to preview the command");
    public string InitialPreviewNotes => Pick("命令预览会显示任务队列和滤镜管线使用的命令。", "The preview command reflects the queue workflow and filter pipeline.");
    public string NoProfileSelectedCaption => Pick("尚未选择模板", "No template selected");
    public string SuggestedOutputName => "flowencode_output";
    public string DraftSuffix => Pick("草稿", "Draft");
    public string ManualDraftCaption => Pick("当前草稿 · 手动配置", "Current Draft · Manual");
    public string NewTemplateCaption => Pick("新建模板", "New Template");
    public string DraftNotReadyTitle => Pick("当前草稿未就绪", "Current draft is not ready");
    public string DraftNotReadyNotes => Pick("请先选择编码器，并填写当前任务的必要参数。", "Select an encoder and finish the key parameters for this job first.");
    public string SelectJobForCommandText => Pick("选择一个任务，查看实际执行命令。", "Select a job to view the actual command.");
    public string SelectJobForLogText => Pick("选择一个任务，查看关键编码日志。", "Select a job to view the key encoding log.");
    public string NoSelectedJobLogText => Pick("当前还没有可显示的关键日志。", "No key log is available yet.");
    public string SelectedJobSummaryPlaceholder => Pick("从队列中选择一个任务，查看完整命令和实时日志。", "Select a job from the queue to view the full command and live log.");
    public string EnvironmentStatePreparing => Pick("正在检查运行环境。", "Checking environment readiness.");
    public string NoQueueJobs => Pick("暂无编码任务。", "No encoding jobs.");
    public string InitializationStatus => Pick("环境已就绪。", "Environment ready.");
    public string SettingsSavedStatus => Pick("设置已保存。", "Settings saved.");
    public string WorkspaceDirectoryPreparingStatus => Pick("正在准备新的工作目录...", "Preparing the new workspace folder...");
    public string WorkspaceDirectorySavedStatus => Pick("工作目录已切换并立即生效。", "Workspace folder switched and is now active.");
    public string WorkspaceDirectoryChangeBlockedMessage => Pick(
        "当前存在排队或运行中的任务、预览、扫描、刷新、下载或依赖操作。请先完成、关闭、取消或清空这些操作，再调整工作目录。",
        "A queued or running job, preview, scan, refresh, download, or dependency operation is active. Finish, close, cancel, or clear it before changing the workspace folder.");
    public string WorkspaceDirectoryChangeInProgressMessage => Pick(
        "正在切换工作目录，请等待切换和环境刷新完成后再启动任务。",
        "The workspace folder is being switched. Wait for the switch and environment refresh to finish before starting a job.");
    public string WorkspaceDirectoryInvalidLocationMessage => Pick(
        "工作目录不能放在安装目录或 Program Files 下。请选择一个普通可写目录。",
        "The workspace folder cannot live inside the install directory or Program Files. Choose a normal writable folder instead.");
    public string WorkspaceDirectoryConflictMessage(string relativePath) =>
        IsChinese
            ? $"新工作目录里已存在不同内容：{relativePath}\n\n请选择一个空目录，或先清理该冲突项后再重试。"
            : $"The new workspace folder already contains different content at: {relativePath}\n\nChoose an empty folder, or remove the conflicting item and try again.";
    public string UserTemplateDeletedStatus => Pick("用户模板已删除。", "User template deleted.");
    public string CloseRunningJobsTitle => Pick("确认关闭程序", "Confirm Close");
    public string CloseRunningJobsButton => Pick("关闭程序", "Close App");
    public string CloseRunningJobsMessage(int count) =>
        IsChinese
            ? $"当前仍有 {count} 个任务正在编码。关闭程序会终止对应编码进程，并使这些任务失败。是否确认关闭？"
            : $"{count} encoding job(s) are still running. Closing the app will terminate the encoder processes and fail those jobs. Close anyway?";
    public string CloseRunningWorkMessage(int runningJobCount, bool autoCompressionRunning, bool audioProcessingRunning, bool bluRayDemuxRunning)
    {
        var items = new System.Collections.Generic.List<string>(4);
        if (runningJobCount > 0)
        {
            items.Add(IsChinese
                ? $"{runningJobCount} 个视频压制任务"
                : $"{runningJobCount} video encode job(s)");
        }
        if (autoCompressionRunning)
        {
            items.Add(IsChinese ? "1 个自动压制任务" : "1 auto-encode task");
        }
        if (audioProcessingRunning)
        {
            items.Add(IsChinese ? "1 个音频转码任务" : "1 audio transcode task");
        }
        if (bluRayDemuxRunning)
        {
            items.Add(IsChinese ? "1 个解复用任务" : "1 demux task");
        }

        if (items.Count == 0)
        {
            return CloseRunningJobsMessage(runningJobCount);
        }

        if (IsChinese)
        {
            var summary = items.Count switch
            {
                1 => items[0],
                2 => $"{items[0]}和 {items[1]}",
                _ => $"{string.Join("、", items.GetRange(0, items.Count - 1))}和 {items[^1]}"
            };
            var pronoun = items.Count == 1 && runningJobCount <= 1 ? "该任务" : "这些任务";
            return $"当前仍有 {summary}在运行。关闭程序会终止对应进程，并使{pronoun}失败。是否确认关闭？";
        }

        var enSummary = items.Count switch
        {
            1 => items[0],
            2 => $"{items[0]} and {items[1]}",
            _ => $"{string.Join(", ", items.GetRange(0, items.Count - 1))}, and {items[^1]}"
        };
        var verb = items.Count == 1 && runningJobCount <= 1 ? "is" : "are";
        var target = items.Count == 1 && runningJobCount <= 1 ? "its process and fail this run" : "their processes and fail these runs";
        return $"{enSummary} {verb} still running. Closing the app will terminate {target}. Close anyway?";
    }
    public string OverwriteOutputTitle => Pick("输出文件已存在", "Output File Exists");
    public string OverwriteOutputMessage(string path) =>
        IsChinese
            ? $"输出文件已存在：{Path.GetFileName(path)}{Environment.NewLine}{path}{Environment.NewLine}{Environment.NewLine}是否继续？"
            : $"The output file already exists: {Path.GetFileName(path)}{Environment.NewLine}{path}{Environment.NewLine}{Environment.NewLine}Continue?";
    public string ConfirmDuplicateQueueJobTitle => Pick("确认重复入队", "Confirm Duplicate Job");
    public string ConfirmDuplicateQueueJobButton => Pick("继续加入队列", "Queue Anyway");
    public string ConfirmDuplicateQueueJobMessage(string sourceFileName, string baseOutputPath, string finalOutputPath)
    {
        var outputLine = string.Equals(baseOutputPath, finalOutputPath, StringComparison.OrdinalIgnoreCase)
            ? baseOutputPath
            : IsChinese
                ? $"{baseOutputPath}{Environment.NewLine}将自动改名为：{finalOutputPath}"
                : $"{baseOutputPath}{Environment.NewLine}Will be renamed to: {finalOutputPath}";

        return IsChinese
            ? $"队列中已存在完全相同的压制任务：{sourceFileName}{Environment.NewLine}{Environment.NewLine}输出：{outputLine}{Environment.NewLine}{Environment.NewLine}是否仍然继续加入队列？"
            : $"An identical encode job is already in the queue: {sourceFileName}{Environment.NewLine}{Environment.NewLine}Output: {outputLine}{Environment.NewLine}{Environment.NewLine}Queue it anyway?";
    }
    public string QueueOutputPathRunningConflictMessage(string runningJobName, string outputPath) =>
        IsChinese
            ? $"输出路径已被运行中的任务占用：{runningJobName}{Environment.NewLine}{outputPath}{Environment.NewLine}{Environment.NewLine}请等待该任务完成，或更换输出目录 / 参数后再加入队列。"
            : $"The output path is already used by a running job: {runningJobName}{Environment.NewLine}{outputPath}{Environment.NewLine}{Environment.NewLine}Wait for that job to finish, or change the output folder or parameters before queuing.";
    public string ConfirmCancelJobTitle => Pick("确认取消任务", "Confirm Cancel Job");
    public string ConfirmCancelJobButton => Pick("取消任务", "Cancel Job");
    public string ConfirmCancelJobMessage(string sourceFileName, EncodingJobState state) =>
        state switch
        {
            EncodingJobState.Running => IsChinese
                ? $"任务正在编码：{sourceFileName}{Environment.NewLine}{Environment.NewLine}取消后会终止对应编码进程，并使本次任务失败。是否确认取消？"
                : $"The job is currently encoding: {sourceFileName}{Environment.NewLine}{Environment.NewLine}Cancelling it will terminate the encoder process and fail this run. Cancel anyway?",
            EncodingJobState.Queued => IsChinese
                ? $"任务尚未开始：{sourceFileName}{Environment.NewLine}{Environment.NewLine}是否从队列中取消该任务？"
                : $"The job has not started yet: {sourceFileName}{Environment.NewLine}{Environment.NewLine}Remove it from the queue?",
            _ => IsChinese
                ? $"是否取消任务：{sourceFileName}？"
                : $"Cancel job: {sourceFileName}?"
        };
    public string ConfirmCancelSelectedJobsTitle => Pick("确认批量取消", "Confirm Batch Cancel");
    public string ConfirmCancelSelectedJobsButton => Pick("批量取消", "Cancel Selected");
    public string ConfirmCancelSelectedJobsMessage(int selectedCount, int cancelableCount, int runningCount, int queuedCount)
    {
        var skippedCount = Math.Max(0, selectedCount - cancelableCount);
        if (runningCount > 0)
        {
            return skippedCount > 0
                ? IsChinese
                    ? $"已选择 {selectedCount} 个任务，将取消 {cancelableCount} 个可取消任务（运行中 {runningCount}，排队中 {queuedCount}），并跳过 {skippedCount} 个不可取消任务。{Environment.NewLine}{Environment.NewLine}取消运行中任务会终止对应编码进程。是否继续？"
                    : $"{selectedCount} job(s) are selected. {cancelableCount} cancellable job(s) will be cancelled ({runningCount} running, {queuedCount} queued), and {skippedCount} non-cancellable job(s) will be skipped.{Environment.NewLine}{Environment.NewLine}Cancelling running jobs will terminate their encoder processes. Continue?"
                : IsChinese
                    ? $"将取消 {cancelableCount} 个任务（运行中 {runningCount}，排队中 {queuedCount}）。{Environment.NewLine}{Environment.NewLine}取消运行中任务会终止对应编码进程。是否继续？"
                    : $"{cancelableCount} job(s) will be cancelled ({runningCount} running, {queuedCount} queued).{Environment.NewLine}{Environment.NewLine}Cancelling running jobs will terminate their encoder processes. Continue?";
        }

        return skippedCount > 0
            ? IsChinese
                ? $"已选择 {selectedCount} 个任务，将取消 {queuedCount} 个排队任务，并跳过 {skippedCount} 个不可取消任务。是否继续？"
                : $"{selectedCount} job(s) are selected. {queuedCount} queued job(s) will be cancelled, and {skippedCount} non-cancellable job(s) will be skipped. Continue?"
            : IsChinese
                ? $"将取消 {queuedCount} 个排队任务。是否继续？"
                : $"{queuedCount} queued job(s) will be cancelled. Continue?";
    }
    public string ConfirmDeleteSelectedJobsTitle => Pick("确认批量删除", "Confirm Batch Delete");
    public string ConfirmDeleteSelectedJobsButton => Pick("批量删除", "Delete Selected");
    public string ConfirmDeleteSelectedJobsMessage(int selectedCount, int removableCount, int runningCount) =>
        IsChinese
            ? $"已选择 {selectedCount} 个任务，其中 {removableCount} 个可删除、{runningCount} 个正在运行将被跳过。{Environment.NewLine}{Environment.NewLine}是否删除可删除任务？"
            : $"{selectedCount} job(s) are selected. {removableCount} can be deleted; {runningCount} running job(s) will be skipped.{Environment.NewLine}{Environment.NewLine}Delete the removable jobs?";
    public string ShuttingDownStatus(int count, bool autoCompressionRunning, bool audioProcessingRunning, bool bluRayDemuxRunning)
    {
        var extraCount = (autoCompressionRunning ? 1 : 0) + (audioProcessingRunning ? 1 : 0) + (bluRayDemuxRunning ? 1 : 0);
        var totalCount = count + extraCount;
        return IsChinese
            ? $"正在终止 {totalCount} 个运行中的任务..."
            : $"Stopping {totalCount} running job(s)...";
    }

    public string Pick(string zh, string en) => IsChinese ? zh : en;

    private string DescribeOppositeSwitchConflict(EncoderArgumentConflict conflict)
    {
        if (conflict.FirstSource == conflict.SecondSource)
        {
            var sourceLabel = GetArgumentSourceLabel(conflict.FirstSource);
            return Pick(
                $"参数冲突：{sourceLabel} 中同时出现 `{conflict.FirstOptionName}` 与 `{conflict.SecondOptionName}`，请只保留一种写法。",
                $"Argument conflict: `{conflict.FirstOptionName}` and `{conflict.SecondOptionName}` both appear in {sourceLabel}. Keep only one form.");
        }

        return Pick(
            $"参数冲突：{GetArgumentSourceLabel(conflict.FirstSource)} 中的 `{conflict.FirstOptionName}` 与 {GetArgumentSourceLabel(conflict.SecondSource)} 中的 `{conflict.SecondOptionName}` 互相冲突，请只保留一种写法。",
            $"Argument conflict: `{conflict.FirstOptionName}` in {GetArgumentSourceLabel(conflict.FirstSource)} conflicts with `{conflict.SecondOptionName}` in {GetArgumentSourceLabel(conflict.SecondSource)}. Keep only one form.");
    }

    private string DescribeConflictingValueConflict(EncoderArgumentConflict conflict)
    {
        var firstValue = conflict.FirstValue ?? string.Empty;
        var secondValue = conflict.SecondValue ?? string.Empty;

        if (conflict.FirstSource == conflict.SecondSource)
        {
            var sourceLabel = GetArgumentSourceLabel(conflict.FirstSource);
            return Pick(
                $"参数冲突：{sourceLabel} 中的 `{conflict.OptionName}` 被设置为不同的值（`{firstValue}` / `{secondValue}`），请只保留一个值。",
                $"Argument conflict: `{conflict.OptionName}` is assigned different values in {sourceLabel} (`{firstValue}` / `{secondValue}`). Keep only one value.");
        }

        return Pick(
            $"参数冲突：`{conflict.OptionName}` 在 {GetArgumentSourceLabel(conflict.FirstSource)} 和 {GetArgumentSourceLabel(conflict.SecondSource)} 中被设置为不同的值（`{firstValue}` / `{secondValue}`），请统一为同一个值。",
            $"Argument conflict: `{conflict.OptionName}` is assigned different values in {GetArgumentSourceLabel(conflict.FirstSource)} and {GetArgumentSourceLabel(conflict.SecondSource)} (`{firstValue}` / `{secondValue}`). Use a single value.");
    }

    private string GetArgumentSourceLabel(EncoderArgumentSource source)
    {
        return source switch
        {
            EncoderArgumentSource.AdditionalArguments => AdditionalArgumentsHeader,
            EncoderArgumentSource.UhdParameters => UhdArgumentsHeader,
            _ => Pick("参数区", "arguments")
        };
    }

    public string ThemeLabel(AppThemePreference preference) =>
        preference switch
        {
            AppThemePreference.Default => Pick("跟随系统", "Use system"),
            AppThemePreference.Light => Pick("浅色", "Light"),
            AppThemePreference.Dark => Pick("深色", "Dark"),
            _ => preference.ToString()
        };

    public string AudioWorkflowLabel(AudioProcessingMode mode) =>
        mode switch
        {
            AudioProcessingMode.Eac3To => "eac3to",
            AudioProcessingMode.Ddp => "deew",
            AudioProcessingMode.Opus => "Opus",
            _ => mode.ToString()
        };

    public string BluRayBackendLabel(BluRayDemuxBackend backend) =>
        backend switch
        {
            BluRayDemuxBackend.DgDemux => "DGDemux",
            BluRayDemuxBackend.Eac3To => "eac3to",
            _ => backend.ToString()
        };

    public string BluRayBackendNote(BluRayDemuxBackend backend) =>
        backend switch
        {
            BluRayDemuxBackend.DgDemux => Pick(
                "DGDemux 仅支持蓝光目录，按播放列表前缀输出，可能额外生成 .qp.txt 等辅助文件。",
                "DGDemux supports Blu-ray folders only, writes files by playlist prefix, and may emit auxiliary files such as .qp.txt."),
            BluRayDemuxBackend.Eac3To => Pick(
                "eac3to 支持蓝光目录和 MKV 文件，按轨道号导出并匹配扩展名；日志写入程序日志目录。",
                "eac3to supports both Blu-ray folders and MKV files, exports by track number with matched extensions, and writes logs to the app log folder."),
            _ => string.Empty
        };

    public string AudioEac3ToOutputFormatLabel(AudioEac3ToOutputFormat format) =>
        format switch
        {
            AudioEac3ToOutputFormat.Flac => ".flac",
            AudioEac3ToOutputFormat.Ac3 => ".ac3",
            _ => format.ToString()
        };

    public string AudioChannelProfileLabel(AudioChannelProfile profile) =>
        profile switch
        {
            AudioChannelProfile.Auto => Pick("自动判断", "Auto Detect"),
            AudioChannelProfile.Mono => "1.0",
            AudioChannelProfile.Stereo => "2.0",
            AudioChannelProfile.Surround51 => "5.1",
            AudioChannelProfile.Surround71 => "7.1",
            _ => profile.ToString()
        };

    public string AudioProcessingTelemetrySummary(AudioProcessingTelemetry telemetry)
    {
        if (telemetry.DeewDbSource.HasValue || telemetry.DeewDb.HasValue || telemetry.LoudnessMetrics is not null)
        {
            var parts = new System.Collections.Generic.List<string>();
            if (telemetry.Remaining.HasValue)
            {
                var time = FormatTelemetryDuration(telemetry.Remaining.Value);
                parts.Add(Pick($"当前阶段剩余约 {time}", $"Current stage: ~{time} left"));
            }
            if (telemetry.DeewDb.HasValue)
            {
                var label = telemetry.DeewDbSource switch
                {
                    DeewDbSource.Measured => Pick("实测响度", "Measured loudness"),
                    DeewDbSource.SpecifiedDialnorm => Pick("指定 dialnorm", "Specified dialnorm"),
                    _ => Pick("dB（来源未知）", "dB (unknown source)")
                };
                parts.Add($"{label}: {telemetry.DeewDb:0.##} dB");
            }
            if (telemetry.LoudnessMetrics is { } metrics)
            {
                if (metrics.Gating is "dialogue" or "level") parts.Add(metrics.Gating == "dialogue"
                    ? Pick("对白门控", "Dialogue-gated") : Pick("电平门控", "Level-gated"));
                if (metrics.SpeechPercent.HasValue) parts.Add(Pick($"对白占比 {metrics.SpeechPercent:0.#}%", $"Speech {metrics.SpeechPercent:0.#}%"));
                if (metrics.ProgramLoudnessLkfs.HasValue) parts.Add(Pick($"节目响度 {metrics.ProgramLoudnessLkfs:0.#} LKFS", $"Program loudness {metrics.ProgramLoudnessLkfs:0.#} LKFS"));
                if (metrics.LoudnessRangeLu.HasValue) parts.Add(Pick($"响度范围 {metrics.LoudnessRangeLu:0.#} LU", $"Loudness range {metrics.LoudnessRangeLu:0.#} LU"));
                if (metrics.TruePeakDbtp.HasValue) parts.Add(Pick($"真峰值 {metrics.TruePeakDbtp:0.#} dBTP", $"True peak {metrics.TruePeakDbtp:0.#} dBTP"));
            }
            return string.Join(" · ", parts);
        }
        var speedText = telemetry.SpeedMultiplier.HasValue && telemetry.SpeedMultiplier.Value > 0
            ? $"{telemetry.SpeedMultiplier.Value:0.#}x"
            : "--";
        var bitrateText = telemetry.BitrateKbps.HasValue && telemetry.BitrateKbps.Value > 0
            ? $"{telemetry.BitrateKbps.Value:0.#} kbps"
            : "--";
        var remainingText = telemetry.Remaining.HasValue
            ? FormatTelemetryDuration(telemetry.Remaining.Value)
            : "--";
        var sizeText = telemetry.EstimatedOutputBytes.HasValue && telemetry.EstimatedOutputBytes.Value > 0
            ? FormatTelemetrySize(telemetry.EstimatedOutputBytes.Value)
            : "--";

        return IsChinese
            ? $"速度 {speedText} · 码率 {bitrateText} · 剩余 {remainingText} · 预估 {sizeText}"
            : $"Speed {speedText} · Bitrate {bitrateText} · ETA {remainingText} · Est. {sizeText}";
    }

    public string DeewFormatHeader => Pick("输出格式", "Output format");
    public string DeewDecoderLabel(string decoder) => Pick($"解码器 {decoder}", $"Decoder · {decoder}");
    public string DeewDdpModeHeader => Pick("DDP 档位", "DDP mode");
    public string DeewAtmosModeHeader => Pick("DDP Atmos 档位", "DDP Atmos mode");
    public string DeewAc4ImsModeHeader => Pick("AC-4 IMS 档位", "AC-4 IMS mode");
    public string DeewDrcHeader => "DRC";
    public string DeewDialnormHeader => Pick("Dialnorm (-31..-1，0 = 自动)", "Dialnorm (-31..-1, 0 = auto)");
    public string DeewDialnormTooltip => Pick("有效值为 -31 至 -1 dB；填 0 时由 DEE 自动测量响度。", "Valid Dolby range is -31 to -1 dB; set 0 for automatic loudness measurement.");
    public string DeewPipeModeHeader => Pick("管道模式 (-p)", "Pipe mode (-p)");
    public string DeewWarpModeHeader => Pick("Atmos Warp 模式 (-wm)", "Atmos warp mode (-wm)");
    public string DeewWarpModeHint => Pick("仅在音轨缺少 Warp 模式元数据时使用此设置。", "Used when the source track has no warp mode metadata.");
    public string DeewBedConformHeader => Pick("Bed 规整 (-bc)", "Bed conform (-bc)");
    public string DeewFillGapsHeader => Pick("静音补齐间隙 (-fg)", "Fill gaps (-fg)");
    public string DeewFillGapsHint => Pick("TrueHD Atmos 源有缺失片段时补静音保持同步；需要 deew 5.9.0 或更高版本。", "Fill missing time in TrueHD Atmos sources with silence to stay in sync; requires deew 5.9.0 or newer.");
    public string DeewForcedBedConformHint => Pick("harletty 解码 DTS:X 或 Auro-3D 时会自动开启 Bed 规整。", "Bed conform is always on when harletty decodes DTS:X or Auro-3D.");
    public string DeewSpatialAudioLabel => Pick("空间音频", "Spatial audio");
    public string DeewLosslessLabel => Pick("无损", "Lossless");
    public string DeewBitrateHeader => Pick("码率 (kbps)", "Bitrate (kbps)");
    public string DeewDownmixHeader => Pick("声道下混", "Downmix");
    public string DeewLfeHeader => Pick("禁用 LFE", "Disable LFE");
    public string DeewNoPhaseShiftHeader => Pick("关闭环绕声道的 90° 相移", "Disable 90° surround phase shift");
    public string DeewTrueHdSurroundAttenuationWarning => Pick(
        "deew 配置会将 TrueHD 的环绕声道衰减 3 dB，解码后的音频会与源音频不同。",
        "The deew config reduces the TrueHD surround channels by 3 dB. The decoded audio will differ from the source.");
    public string DeewDelayHeader => Pick("延迟（如 -5ms）", "Delay (e.g. -5ms)");
    public string DeewTrackHeader => Pick("音轨索引（从 0 开始）", "Track index (zero-based)");
    public string DeewAdvancedHeader => Pick("高级参数", "Advanced parameters");
    public string DeewMeasureOnlyHeader => Pick("仅测响度 (-mo)", "Measure only (-mo)");
    public string DeewInstancesHeader => Pick("并行实例", "Instances");
    public string DeewAdditionalHeader => Pick("自定义参数（覆盖面板值）", "Custom arguments (override panel values)");
    public string DeewTempHeader => Pick("临时目录模式", "Temporary directory mode");
    public string DeewTempRootHeader => Pick("自定义临时根目录", "Custom temporary root");
    public string DeewOutputHint => Pick("命令预览中的 -o 指向最终输出目录。运行时会先写入临时目录，确认无误后再移入。", "Preview -o shows the final directory. Output is written to a temporary folder first, then moved on completion.");
    public string PinExternalToolButton => Pick("固定外部工具…", "Pin external tool…");
    public string ToolGuidePageButton => Pick("工具主页 / 安装指引", "Tool website / setup guide");
    public string JobStateLabel(EncodingJobState state) => state switch
    {
        EncodingJobState.Queued => Pick("排队中", "Queued"), EncodingJobState.Running => Pick("处理中", "Running"),
        EncodingJobState.Completed => Pick("已完成", "Completed"), EncodingJobState.Cancelled => Pick("已取消", "Cancelled"),
        _ => Pick("失败", "Failed")
    };

    public string UserCaption(string name) => $"{name} · {Pick("用户模板", "User Template")}";

    public string QueueSummary(int running, int queued, int completed, int failed, int cancelled) =>
        IsChinese
            ? $"进行中 {running} · 排队 {queued} · 已完成 {completed} · 失败 {failed} · 已取消 {cancelled}"
            : $"Running {running} · Queued {queued} · Completed {completed} · Failed {failed} · Cancelled {cancelled}";

    public string QueueCompletionActionLabel(QueueCompletionAction action) =>
        action switch
        {
            QueueCompletionAction.Sleep => Pick("睡眠", "Sleep"),
            QueueCompletionAction.Shutdown => Pick("关机", "Shut Down"),
            _ => Pick("不执行操作", "Do Nothing")
        };

    public string QueueCompletionActionExecutingStatus(QueueCompletionAction action) =>
        action switch
        {
            QueueCompletionAction.Sleep => Pick("队列已完成，系统即将睡眠。", "Queue finished. Putting the PC to sleep."),
            QueueCompletionAction.Shutdown => Pick("队列已完成，系统即将关机。", "Queue finished. Shutting down the PC."),
            _ => Pick("队列已完成。", "Queue finished.")
        };

    public string QueueCompletionActionPendingIdleStatus(QueueCompletionAction action, TimeSpan requiredIdleTime)
    {
        var idleMinutes = Math.Max(1, (int)Math.Ceiling(requiredIdleTime.TotalMinutes));
        return action switch
        {
            QueueCompletionAction.Sleep => Pick(
                $"队列已全部成功完成。系统连续空闲 {idleMinutes} 分钟后将自动睡眠。",
                $"All queued jobs finished successfully. The PC will sleep after {idleMinutes} minutes of system idle."),
            QueueCompletionAction.Shutdown => Pick(
                $"队列已全部成功完成。系统连续空闲 {idleMinutes} 分钟后将自动关机。",
                $"All queued jobs finished successfully. The PC will shut down after {idleMinutes} minutes of system idle."),
            _ => Pick("队列已完成。", "Queue finished.")
        };
    }

    public string QueueCompletionActionFailedStatus(QueueCompletionAction action, string detail) =>
        action switch
        {
            QueueCompletionAction.Sleep => Pick($"执行睡眠失败：{detail}", $"Failed to enter sleep mode: {detail}"),
            QueueCompletionAction.Shutdown => Pick($"执行关机失败：{detail}", $"Failed to shut down the PC: {detail}"),
            _ => Pick($"任务完成后动作执行失败：{detail}", $"Failed to run the completion action: {detail}")
        };

    public string AudioSourceChannelLabel(AudioSourceInfo sourceInfo)
    {
        if (sourceInfo.Channels <= 0)
        {
            return Pick("声道数未知", "channel count unknown");
        }

        var layout = sourceInfo.ChannelLayout;
        if (string.IsNullOrWhiteSpace(layout) && sourceInfo.InferProfile() is { } profile)
        {
            layout = AudioChannelProfileLabel(profile);
        }

        var count = IsChinese ? $"{sourceInfo.Channels} 声道" : $"{sourceInfo.Channels} channels";
        return string.IsNullOrWhiteSpace(layout) ? count : $"{count} ({layout})";
    }

    public string AudioDdpUnsupportedChannels(AudioSourceInfo sourceInfo) =>
        IsChinese
            ? $"检测到 {AudioSourceChannelLabel(sourceInfo)}。deew 的普通声道模式支持 1、2、5、6、7、8 声道。"
            : $"Detected {AudioSourceChannelLabel(sourceInfo)}. Channel-based deew processing supports 1, 2, 5, 6, 7 or 8 channels.";

    public string DeewSourceCodecLabel(AudioSourceInfo source) => source.Auro3DLayout switch
    {
        "" => "Auro-3D",
        { } layout => $"Auro-3D {layout}",
        _ when source.IsDtsX => "DTS:X",
        _ => string.IsNullOrWhiteSpace(source.CodecName) ? "unknown" : source.CodecName
    };

    public string AudioSourceInfoSummary(string codecName, string channelLabel, int? bitDepth, int? sampleRate, bool isLossless) =>
        IsChinese
            ? $"源信息：{channelLabel} · {codecName} · {(isLossless ? "无损" : "有损/未知")} · {(bitDepth.HasValue ? $"{bitDepth.Value}-bit" : "位深未知")} · {(sampleRate.HasValue ? $"{sampleRate.Value} Hz" : "采样率未知")}"
            : $"Source: {channelLabel} · {codecName} · {(isLossless ? "lossless" : "lossy/unknown")} · {(bitDepth.HasValue ? $"{bitDepth.Value}-bit" : "bit depth unknown")} · {(sampleRate.HasValue ? $"{sampleRate.Value} Hz" : "sample rate unknown")}";

    public string AudioSourceProbeFailed(string message) =>
        IsChinese
            ? $"音频源信息分析失败：{message}"
            : $"Audio source inspection failed: {message}";

    public string AudioSourceRecommendation(AudioSourceInfo? sourceInfo)
    {
        if (sourceInfo is { IsDts: true } && sourceInfo.DeewChannelCount != sourceInfo.Channels)
        {
            var bed = sourceInfo.DeewChannelCount == 6 ? "5.1" : "7.1";
            return Pick(
                $"转码为普通声道格式或仅测响度时，deew 会将 DTS 高度声道混入 {bed}。",
                $"For channel-based encoding or loudness measurement, deew folds DTS height channels into {bed}.");
        }

        if (sourceInfo is { Channels: > 0 } && !AudioSourceInfo.IsDeewChannelCountSupported(sourceInfo.Channels))
        {
            return AudioDdpUnsupportedChannels(sourceInfo);
        }

        var profile = sourceInfo?.InferProfile();
        if (sourceInfo?.HasStereoOrGreaterChannels() == true && sourceInfo.IsLossless())
        {
            return Pick(
                "检测到 2.0 及以上无损音频，适合使用 deew 处理。",
                "Lossless 2.0+ source detected; well suited for deew.");
        }

        return profile switch
        {
            AudioChannelProfile.Mono => Pick("检测到 1.0 声道，可按目标格式选择 eac3to、deew 或 Opus。", "Mono source detected. Choose eac3to, deew, or Opus based on your target."),
            AudioChannelProfile.Stereo => Pick("检测到 2.0 声道。使用 deew 时建议使用无损输入。", "Stereo source detected. Lossless input is recommended when using deew."),
            AudioChannelProfile.Surround51 or AudioChannelProfile.Surround71 => Pick("检测到多声道音频，可按目标格式选择 eac3to、deew 或 Opus。", "Multichannel source detected. Choose eac3to, deew, or Opus based on your target."),
            _ => Pick("未能自动识别声道或编码格式，请手动确认后选择转码器。", "Channel layout or codec could not be detected automatically. Confirm manually before choosing an encoder.")
        };
    }

    public string AudioCapabilityReadySummary(string workflowLabel) =>
        IsChinese
            ? $"{workflowLabel} 依赖已就绪，可以直接启动。"
            : $"{workflowLabel} dependencies are ready.";

    public string AudioCapabilityUnavailableSummary(string workflowLabel, string detail) =>
        IsChinese
            ? $"{workflowLabel} 依赖未就绪：{detail}"
            : $"{workflowLabel} dependencies are not ready: {detail}";

    public string BluRayToolPreparing => Pick("正在检查蓝光解复用工具。", "Preparing Blu-ray demux tool readiness.");

    public string BluRayToolReadySummary(string backendLabel, string detail) =>
        IsChinese
            ? $"{backendLabel} 已就绪：{detail}"
            : $"{backendLabel} is ready: {detail}";

    public string BluRayToolUnavailableSummary(string backendLabel, string detail) =>
        IsChinese
            ? $"{backendLabel} 未就绪：{detail}"
            : $"{backendLabel} is not ready: {detail}";

    public string BluRayTrackSelectionSummary(int selected, int total) =>
        IsChinese
            ? $"已选 {selected} / {total} 条轨道"
            : $"{selected} / {total} tracks selected";

    public string ReadinessStateLabel(ReadinessState state) =>
        state switch
        {
            ReadinessState.Ready => Pick("已就绪", "Ready"),
            ReadinessState.Missing => Pick("缺失", "Missing"),
            ReadinessState.Misconfigured => Pick("异常", "Misconfigured"),
            ReadinessState.Partial => Pick("部分可用", "Partial"),
            ReadinessState.Unknown => Pick("未知", "Unknown"),
            _ => state.ToString()
        };

    public string ToolMissingDetail(string toolLabel) =>
        IsChinese
            ? $"未找到 {toolLabel}。"
            : $"{toolLabel} was not found.";

    public string ToolUnknownDetail(string toolLabel) =>
        IsChinese
            ? $"暂时无法判断 {toolLabel} 的状态。"
            : $"The status of {toolLabel} could not be determined.";

    public string ToolDetectionSourceLabel(ToolDetectionSource source, string sourceLabel) =>
        source switch
        {
            ToolDetectionSource.ManualSelection => $"{Pick("手动固定", "Manual Pin")} · {sourceLabel}",
            ToolDetectionSource.LocalToolset => $"{Pick("本地工具链", "Local Toolset")} · {sourceLabel}",
            ToolDetectionSource.LocalTools => $"{Pick("本地工具目录", "Local Tools")} · {sourceLabel}",
            ToolDetectionSource.EnvironmentVariable => $"{Pick("环境变量", "Environment Variable")} · {sourceLabel}",
            ToolDetectionSource.Path => $"PATH · {sourceLabel}",
            ToolDetectionSource.SystemEncoder => $"{Pick("系统编码器", "System Encoder")} · {sourceLabel}",
            ToolDetectionSource.SpecialLocation => $"{Pick("系统默认目录", "Standard Location")} · {sourceLabel}",
            _ => sourceLabel
        };

    public string RefreshCompletedStatus(DateTime time) =>
        IsChinese
            ? $"工具链已刷新，{time:HH:mm:ss}"
            : $"Toolchain refreshed at {time:HH:mm:ss}.";

    public string RefreshFailedStatus(string message) =>
        IsChinese
            ? $"刷新失败：{message}"
            : $"Refresh failed: {message}";

    public string UpdatesCheckFailedStatus(string message) =>
        IsChinese
            ? $"检查更新失败：{message}"
            : $"Update check failed: {message}";

    public string AppUpdateAvailableStatus(string currentVersion, string latestVersion) =>
        IsChinese
            ? $"检测到新版本：{latestVersion}（当前版本号 {currentVersion}）。"
            : $"A newer app release is available: {latestVersion} (current: {currentVersion}).";

    public string AppUpdateDownloadingStatus(string latestVersion, int? progressPercent = null) =>
        IsChinese
            ? progressPercent.HasValue
                ? $"正在下载 {latestVersion} 的安装包，进度 {progressPercent.Value}%。"
                : $"正在下载 {latestVersion} 的安装包。"
            : progressPercent.HasValue
                ? $"Downloading the installer for {latestVersion}: {progressPercent.Value}%."
                : $"Downloading the installer for {latestVersion}.";

    public string AppUpdateManualDownloadStatus(string currentVersion, string latestVersion) =>
        IsChinese
            ? $"检测到新版本：{latestVersion}（当前版本号 {currentVersion}），但当前发布未提供可校验安装包，请改为打开发布页手动更新。"
            : $"A newer app release is available: {latestVersion} (current: {currentVersion}), but no verifiable installer was published. Open the release page for a manual update.";

    public string AppUpdateInstallerReadyStatus =>
        Pick(
            "更新安装包已下载完成，可以立即安装。",
            "The update installer has finished downloading and is ready to install.");

    public string AppUpdateDownloadFailedStatus(string message) =>
        IsChinese
            ? $"下载安装包失败：{message}"
            : $"Failed to download the installer: {message}";

    public string AppUpdateReadyTitle => Pick("安装更新", "Install Update");

    public string AppUpdateReadyMessage =>
        Pick(
            "更新安装包已下载完成。是否立即关闭程序并启动安装器？",
            "The update installer has finished downloading. Close the app and launch the installer now?");

    public string AppUpdateInstallRequiresIdleMessage =>
        Pick(
            "当前仍有进行中的解复用、压制或转码任务。请先停止这些任务，再执行安装更新。",
            "Demux, encode, or transcode work is still running. Stop those tasks before installing the update.");

    public string InstallNowButton => Pick("立即安装", "Install Now");
    public string LaterButton => Pick("稍后", "Later");

    public string AppReleaseNotPublishedStatus(string currentVersion) =>
        IsChinese
            ? $"尚未发布稳定版（当前版本 {currentVersion}）。"
            : $"No stable app release has been published yet. Current version: {currentVersion}.";

    public string AppUpdateIdleStatus =>
        Pick(
            "尚未检查主程序更新。",
            "App updates have not been checked yet.");

    public string AppAlreadyLatestStatus(string currentVersion) =>
        IsChinese
            ? $"已是最新稳定版（{currentVersion}）。"
            : $"The app is already on the latest stable release: {currentVersion}.";

    public string AppCurrentVersionAheadStatus(string currentVersion, string latestVersion) =>
        IsChinese
            ? $"当前版本 {currentVersion} 高于最新稳定版 {latestVersion}。"
            : $"The current app version {currentVersion} is newer than the latest stable release {latestVersion}.";

    public string AppUpdateComparisonUnavailableStatus(string currentVersion, string latestVersion) =>
        IsChinese
            ? $"已检查更新：当前版本 {currentVersion}，最新发布版 {latestVersion}。"
            : $"App update check finished. Current version: {currentVersion}; latest release: {latestVersion}.";

    public string AppCurrentVersionLabel(string currentVersion) =>
        IsChinese
            ? $"当前版本：{currentVersion}"
            : $"Current version: {currentVersion}";

    public string AppLatestVersionLabel(string latestVersion) =>
        IsChinese
            ? $"发布页稳定版：{latestVersion}"
            : $"Latest stable release: {latestVersion}";

    public string AutoCompressionStartingStatus(string sourceFileName) =>
        IsChinese ? $"开始自动压制：{sourceFileName}" : $"Auto encode started: {sourceFileName}";

    public string AudioProcessingStartingStatus(string sourceFileName, string workflowLabel) =>
        IsChinese ? $"开始 {workflowLabel}：{sourceFileName}" : $"{workflowLabel} started: {sourceFileName}";

    public string AudioProcessingCompletedStatus(string workflowLabel) =>
        IsChinese ? $"{workflowLabel} 已完成。" : $"{workflowLabel} completed.";

    public string AudioProcessingCancelledStatus(string workflowLabel) =>
        IsChinese ? $"{workflowLabel} 已取消。" : $"{workflowLabel} cancelled.";

    public string AudioProcessingCancellingStatus(string workflowLabel) =>
        IsChinese ? $"正在取消 {workflowLabel}..." : $"Cancelling {workflowLabel}...";

    public string AudioProcessingFailedStatus(string detail) =>
        IsChinese ? $"音频转码失败：{detail}" : $"Audio transcode failed: {detail}";

    public string BluRayDiscScanStatus(string backendLabel) =>
        IsChinese ? $"正在使用 {backendLabel} 扫描蓝光目录..." : $"Scanning the Blu-ray folder with {backendLabel}...";

    public string BluRayMkvScanStatus(string backendLabel) =>
        IsChinese ? $"正在使用 {backendLabel} 扫描 MKV 文件..." : $"Scanning the MKV file with {backendLabel}...";

    public string BluRayDiscScanCompletedStatus(string backendLabel, int count) =>
        IsChinese ? $"{backendLabel} 扫描完成，共发现 {count} 条播放列表。" : $"{backendLabel} scan completed. Found {count} playlists.";

    public string BluRayMkvFolderScanCompletedStatus(string backendLabel, int count) =>
        IsChinese ? $"{backendLabel} 扫描完成，共发现 {count} 个 MKV 文件。" : $"{backendLabel} scan completed. Found {count} MKV files.";

    public string BluRayDiscScanFailedStatus(string message) =>
        IsChinese ? $"扫描失败：{message}" : $"Scan failed: {message}";

    public string BluRayPlaylistLoadStatus(string playlistName) =>
        IsChinese ? $"正在加载播放列表：{playlistName}" : $"Loading playlist: {playlistName}";

    public string BluRayPlaylistLoadedStatus(string playlistName, int trackCount) =>
        IsChinese ? $"播放列表已加载：{playlistName} · {trackCount} 条轨道" : $"Playlist loaded: {playlistName} · {trackCount} tracks";

    public string BluRayMkvLoadedStatus(string fileName, int trackCount) =>
        IsChinese ? $"MKV 已加载：{fileName} · {trackCount} 条轨道" : $"MKV loaded: {fileName} · {trackCount} tracks";

    public string BluRayPlaylistLoadFailedStatus(string message) =>
        IsChinese ? $"播放列表加载失败：{message}" : $"Playlist load failed: {message}";

    public string BluRayDemuxStartingStatus(string backendLabel, string playlistName) =>
        IsChinese ? $"{backendLabel} 开始解复用：{playlistName}" : $"{backendLabel} demux started: {playlistName}";

    public string BluRayDemuxAnalyzingStatus(string backendLabel, double? percent = null)
    {
        if (!percent.HasValue)
        {
            return IsChinese ? $"{backendLabel} 分析中..." : $"{backendLabel} analyzing...";
        }

        return IsChinese
            ? $"{backendLabel} 分析中 {percent.Value:0.#}%"
            : $"{backendLabel} analyzing {percent.Value:0.#}%";
    }

    public string BluRayDemuxCompletedStatus(string backendLabel) =>
        IsChinese ? $"{backendLabel} 解复用完成。" : $"{backendLabel} demux completed.";

    public string BluRayDemuxCancelledStatus(string backendLabel) =>
        IsChinese ? $"{backendLabel} 解复用已取消。" : $"{backendLabel} demux cancelled.";

    public string BluRayDemuxCancellingStatus(string backendLabel) =>
        IsChinese ? $"正在取消 {backendLabel} 解复用..." : $"Cancelling {backendLabel} demux...";

    public string BluRayDemuxFailedStatus(string detail) =>
        IsChinese ? $"蓝光解复用失败：{detail}" : $"Blu-ray demux failed: {detail}";

    public string BluRayTaskClearedStatus => Pick("蓝光解复用任务已清空。", "Blu-ray demux task cleared.");

    public string AutoCompressionCancellingStatus => Pick("正在取消自动压制任务...", "Cancelling auto encode...");

    public string AutoCompressionCompletedStatus => Pick("自动压制完成。", "Auto encode completed.");

    public string AutoCompressionCancelledStatus => Pick("自动压制已取消。", "Auto encode cancelled.");

    public string AutoCompressionFailedStatus(string message) =>
        IsChinese ? $"自动压制失败：{message}" : $"Auto encode failed: {message}";

    public string TemplateSavedStatus(string name) =>
        IsChinese
            ? $"模板已保存：{name}"
            : $"Template saved: {name}";

    public string TemplateImportedStatus(string name) =>
        IsChinese
            ? $"模板已导入：{name}"
            : $"Template imported: {name}";

    public string TemplateExportedStatus(string filePath) =>
        IsChinese
            ? $"模板已导出：{filePath}"
            : $"Template exported: {filePath}";

    public string TemplatePinnedStatus(string name) =>
        IsChinese
            ? $"模板已置顶：{name}"
            : $"Template pinned: {name}";

    public string TemplateUnpinnedStatus(string name) =>
        IsChinese
            ? $"模板已取消置顶：{name}"
            : $"Template unpinned: {name}";

    public string InstallAlreadyRunning => Pick("当前已有依赖安装任务在运行。", "Another setup dependency operation is already running.");
    public string DeewComponentsDownloadButton => Pick("下载其他组件", "Download other components");
    public string JetpackPackagesButton => Pick("查看插件与依赖", "View plugins and dependencies");
    public string OtherPluginsTitle => Pick("其他插件", "Other Plugins");
    public string OtherPluginsPackagePrompt => Pick("输入包名（如 vsfpng），安装到当前 VapourSynth 的 Python 环境", "Enter a package name (e.g. vsfpng) to install it in the current VapourSynth Python environment");
    public string OtherPluginsNeedsRuntime => Pick("请先安装 Python 和 VapourSynth。", "Install Python and VapourSynth first.");
    public string OtherPluginsRequiredMissing => Pick("缺少应用必装插件（vapoursynth-fillborders、vsfpng），可点击右侧按钮安装。", "Required app plugins (vapoursynth-fillborders, vsfpng) are missing. Click the button on the right to install them.");
    public string OtherPluginsInvalidName => Pick("请输入一个包名，例如 vsfpng。", "Enter a package name such as vsfpng.");
    public string OtherPluginsManagedSeparately(string name) => Pick($"{name} 由 Python 或 VapourSynth 的依赖设置管理。", $"{name} is managed through the Python or VapourSynth dependency settings.");
    public string OtherPluginsUnavailableForUpdate => Pick("当前 Python 环境中找不到要更新的插件。", "The plugin to update could not be found in the current Python environment.");
    public string OtherPluginsUnavailableForUninstall => Pick("当前 Python 环境中找不到可卸载的插件。", "The plugin is no longer available to uninstall in the current Python environment.");
    public string OtherPluginUninstallLabel(string name) => Pick($"卸载 {name}", $"Uninstall {name}");
    public string OtherPluginUninstallMessage(string name) => Pick($"从当前 Python 环境卸载 {name}？使用它的脚本可能无法运行。", $"Uninstall {name} from the current Python environment? Scripts that use it may stop working.");
    public string OtherPluginStatus(PythonPackageStatus package, bool checkedPackage, bool requiresLoadCheck, bool isRequired = false)
    {
        var baseStatus = !checkedPackage
            ? Pick("尚未检测", "Not checked")
            : package.IsReady
                ? (requiresLoadCheck ? Pick("已加载", "Loaded") : Pick("已安装", "Installed"))
                : string.IsNullOrWhiteSpace(package.InstalledVersion)
                    ? Pick("未安装", "Not installed")
                    : Pick("已安装，未加载", "Installed, not loaded");
        return isRequired ? Pick($"必装 · {baseStatus}", $"Required · {baseStatus}") : baseStatus;
    }
    public string JetpackPackagesTitle => Pick("JET 插件与依赖", "JET plugins and dependencies");
    public string JetpackPackagesSearch => Pick("按名称或版本搜索", "Search by name or version");
    public string JetpackPackagesNoMatches => Pick("没有符合条件的软件包。", "No matching packages.");
    public string JetpackPackageCount(int ready, int total) => Pick($"已满足 {ready}/{total} 项依赖", $"{ready} of {total} dependencies satisfied");
    public string JetpackPackageState(PythonPackageStatus package) => package.IsReady
        ? Pick("已安装", "Installed")
        : string.IsNullOrWhiteSpace(package.InstalledVersion)
            ? Pick("未安装", "Not installed")
            : Pick("不满足要求", "Does not meet requirements");
    public string DeewComponentsDownloadHint => Pick("将 truehdd、harletty 和 dee_shim 下载到 deew 所在目录。", "Download truehdd, harletty and dee_shim to the deew folder.");
    public string DeewComponentsDownloadUnavailable => Pick($"请先配置 deew {DeewArguments.MinimumVersion} 或更新版本。", $"Set up deew {DeewArguments.MinimumVersion} or newer first.");
    public string DeewComponentsDownloadFailed => Pick("deew 组件下载失败", "Could not download deew components");
    public string DeewComponentsDownloadComplete => Pick("truehdd、harletty 和 dee_shim 已安装到 deew 所在目录。", "truehdd, harletty and dee_shim are installed in the deew folder.");
    public string DeewComponentDownloading(string component) => Pick($"正在下载 {component}…", $"Downloading {component}…");
    public string SetupDependencyImportedStatus(string dependencyLabel) =>
        IsChinese
            ? $"{dependencyLabel} 已导入到工作目录。"
            : $"{dependencyLabel} was imported into the workspace folder.";

    public string SetupDependencyUninstalledStatus(string dependencyLabel) =>
        IsChinese
            ? $"{dependencyLabel} 已卸载。"
            : $"{dependencyLabel} was uninstalled.";

    public string SetupDependencyExternalLocationWarning =>
        Pick(
            "当前工具来自工作目录外部。更新会安装到工作目录，卸载仅移除由 FlowEncode 安装的版本。",
            "The detected binary lives outside the workspace folder. Update installs into the workspace folder, while uninstall only removes the copy installed by FlowEncode.");

    public string JobQueuedStatus(string sourceFileName, bool startImmediately, bool hasRunningJob)
    {
        if (IsChinese)
        {
            if (!startImmediately)
            {
                return hasRunningJob
                    ? $"任务已加入队列：{sourceFileName}"
                    : $"任务已加入队列，等待开始：{sourceFileName}";
            }

            return hasRunningJob
                ? $"任务已加入队列：{sourceFileName}"
                : $"任务已加入队列并开始：{sourceFileName}";
        }

        if (!startImmediately)
        {
            return hasRunningJob
                ? $"Queued: {sourceFileName}"
                : $"Queued and waiting: {sourceFileName}";
        }

        return hasRunningJob
            ? $"Queued: {sourceFileName}"
            : $"Queued and started: {sourceFileName}";
    }

    public string JobQueuedWithAutoOutputNameStatus(
        string sourceFileName,
        string outputFileName,
        bool startImmediately,
        bool hasRunningJob,
        int queueOutputConflictCount,
        bool diskOutputPathExists)
    {
        var baseStatus = JobQueuedStatus(sourceFileName, startImmediately, hasRunningJob);
        var reason = (queueOutputConflictCount > 0, diskOutputPathExists) switch
        {
            (true, true) => Pick("原输出名与队列任务 / 磁盘文件冲突", "the original output name conflicts with queued jobs and an existing disk file"),
            (true, false) => Pick("原输出名已被队列任务占用", "the original output name is already used by a job in the queue"),
            (false, true) => Pick("磁盘上已有同名输出文件", "an output file with the same name already exists on disk"),
            _ => Pick("原输出名已被占用", "the original output name is already occupied")
        };

        return IsChinese
            ? $"{baseStatus}；{reason}，输出名已自动改为 {outputFileName}"
            : $"{baseStatus}; {reason}, output name changed to {outputFileName}";
    }

    public string QueuedJobCancelledStatus(string sourceFileName) =>
        IsChinese ? $"已取消排队任务：{sourceFileName}" : $"Queued job cancelled: {sourceFileName}";

    public string RunningJobCancellingStatus(string sourceFileName) =>
        IsChinese ? $"正在取消任务：{sourceFileName}" : $"Cancelling job: {sourceFileName}";

    public string JobRestartedStatus(string sourceFileName) =>
        IsChinese ? $"任务已重新加入队列：{sourceFileName}" : $"Job re-queued: {sourceFileName}";

    public string RemoveJobMissingError => Pick("未找到要删除的任务。", "The job to delete was not found.");
    public string RemoveRunningJobError => Pick("运行中的任务请先取消，再删除。", "Cancel a running job before deleting it.");
    public string RemoveJobFailedError => Pick("任务删除失败。", "Failed to delete the job.");

    public string JobDeletedStatus(string sourceFileName) =>
        IsChinese ? $"任务已删除：{sourceFileName}" : $"Job deleted: {sourceFileName}";

    public string QueueSelectionStatus(int selectedCount, int totalCount) =>
        totalCount <= 0
            ? Pick("未选择任务", "No jobs selected")
            : IsChinese
                ? $"已选择 {selectedCount}/{totalCount} 个任务"
                : $"{selectedCount}/{totalCount} job(s) selected";

    public string NoSelectedJobsError => Pick("请先选择至少一个任务。", "Select at least one job first.");
    public string BatchStartNoQueuedJobsError => Pick("所选任务中没有排队中的任务。", "No selected jobs are queued.");
    public string BatchCancelNoCancelableJobsError => Pick("所选任务中没有可取消的任务。", "No selected jobs can be cancelled.");
    public string BatchDeleteNoRemovableJobsError => Pick("所选任务中没有可删除的任务。", "No selected jobs can be deleted.");

    public string BatchJobsStartedStatus(int startedCount) =>
        IsChinese ? $"已开始 {startedCount} 个任务。" : $"Started {startedCount} job(s).";

    public string BatchJobsStartedPartialStatus(int startedCount, int requestedCount, int limit) =>
        IsChinese
            ? $"已开始 {startedCount}/{requestedCount} 个选中排队任务；其余选中任务已移到队列前部等待空闲，并发上限为 {limit}。"
            : $"Started {startedCount}/{requestedCount} selected queued job(s); the remaining selected jobs were moved to the front and will wait for capacity. Concurrent limit is {limit}.";

    public string BatchJobsPrioritizedStatus(int requestedCount, int limit) =>
        IsChinese
            ? $"当前并发上限 {limit} 已满；已将 {requestedCount} 个选中排队任务移到队列前部等待空闲。"
            : $"The concurrent limit ({limit}) is already full; moved {requestedCount} selected queued job(s) to the front to wait for capacity.";

    public string BatchJobsCancelRequestedStatus(int totalCount, int runningCount, int queuedCount) =>
        IsChinese
            ? $"已请求取消 {totalCount} 个任务（运行中 {runningCount}，排队中 {queuedCount}）。"
            : $"Requested cancellation for {totalCount} job(s) ({runningCount} running, {queuedCount} queued).";

    public string BatchJobsDeletedStatus(int removedCount, int skippedRunningCount) =>
        skippedRunningCount > 0
            ? IsChinese
                ? $"已删除 {removedCount} 个任务，跳过 {skippedRunningCount} 个运行中任务。"
                : $"Deleted {removedCount} job(s), skipped {skippedRunningCount} running job(s)."
            : IsChinese
                ? $"已删除 {removedCount} 个任务。"
                : $"Deleted {removedCount} job(s).";

    public string QueueBatchSelectionSummary(int selectedCount, int runningCount, int queuedCount, int completedCount, int failedCount, int cancelledCount) =>
        IsChinese
            ? $"批量选择 {selectedCount} 个任务：运行中 {runningCount}，排队 {queuedCount}，已完成 {completedCount}，失败 {failedCount}，已取消 {cancelledCount}。"
            : $"{selectedCount} jobs selected: {runningCount} running, {queuedCount} queued, {completedCount} completed, {failedCount} failed, {cancelledCount} cancelled.";

    public string QueueBatchSelectionProgressLabel(int selectedCount) =>
        IsChinese ? $"{selectedCount} 项" : $"{selectedCount} selected";

    public string QueueBatchSelectionQueuedMetric(int queuedCount) =>
        IsChinese ? $"排队 {queuedCount}" : $"Queued {queuedCount}";

    public string QueueBatchSelectionRunningMetric(int runningCount) =>
        IsChinese ? $"运行 {runningCount}" : $"Running {runningCount}";

    public string QueueBatchSelectionCancelableMetric(int cancelableCount) =>
        IsChinese ? $"可取消 {cancelableCount}" : $"Cancellable {cancelableCount}";

    public string QueueBatchSelectionRemovableMetric(int removableCount) =>
        IsChinese ? $"可删除 {removableCount}" : $"Removable {removableCount}";

    public string QueueBatchSelectionCommandText => Pick("当前为批量选择状态。使用队列工具栏执行批量开始、取消或删除。", "Multiple jobs are selected. Use the queue toolbar to start, cancel, or delete them in batch.");

    public string QueueBatchSelectionLogText => Pick("批量选择不显示单个任务日志；只选择一个任务可查看对应命令和日志。", "Batch selection does not show a single job log. Select one job to view its command and log.");

    public string StartJobMissingError => Pick("未找到要开始的任务。", "The job to start was not found.");
    public string StartJobInvalidError => Pick("只有排队中的任务才能开始。", "Only queued jobs can be started.");
    public string ConcurrentEncodingLimitReached(int limit) =>
        IsChinese
            ? $"当前同时编码任务数已达到上限：{limit}。"
            : $"The concurrent encode job limit has been reached: {limit}.";

    public string JobStartedManuallyStatus(string sourceFileName) =>
        IsChinese ? $"已手动开始：{sourceFileName}" : $"Started manually: {sourceFileName}";

    public string EncodingStartedStatus(string sourceFileName) =>
        IsChinese ? $"开始编码：{sourceFileName}" : $"Encoding started: {sourceFileName}";

    public string EncodingFinishedStatus(string sourceFileName, string summary) =>
        IsChinese ? $"{sourceFileName}：{summary}" : $"{sourceFileName}: {summary}";

    public string EncodingCancelledStatus(string sourceFileName) =>
        IsChinese ? $"已取消：{sourceFileName}" : $"Cancelled: {sourceFileName}";

    public string EncodingFailedStatus(string sourceFileName) =>
        IsChinese ? $"失败：{sourceFileName}" : $"Failed: {sourceFileName}";

    public string MissingEncoderError => Pick("请先选择编码器，并完成当前草稿的关键参数。", "Select an encoder and finish the key draft parameters first.");
    public string MissingSourceError => Pick("请先选择输入源。", "Select a source file first.");
    public string MissingOutputError => Pick("请先指定输出目录。", "Select an output directory first.");
    public string OutputDirectoryInvalidError => Pick("输出目录不能指向现有文件。请改为选择目录。", "The output directory cannot point to an existing file. Choose a folder instead.");
    public string SourceFileMissingError => Pick("未找到输入源。", "The source file was not found.");
    public string SourceOutputPathConflictError => Pick("输出文件不能与输入源相同。请更换输出目录或输出容器。", "The output file must be different from the source. Choose another output folder or container.");
    public string Av1anParallelRequiresCrfError => Pick(
        "Av1an 分块并行模式目前仅支持 CRF。请切换到 CRF，或关闭该模式。",
        "Av1an chunked parallel mode currently supports CRF only. Switch to CRF or turn the mode off.");
    public string Av1anParallelForbiddenArgumentError(string argument) =>
        IsChinese
            ? $"Av1an 分块并行模式不支持参数 {argument}；输入、输出和 two-pass/stats 由 Av1an 管理。"
            : $"Av1an chunked parallel mode does not support argument {argument}; input, output, and two-pass/stats are managed by Av1an.";
    public string AutoCompressionMissingEncoderError => Pick("请先选择编码器。", "Select an encoder first.");
    public string AutoCompressionMissingSourceError => Pick("请先选择输入源。", "Select a source file first.");
    public string AutoCompressionMissingOutputError => Pick("请先指定输出目录。", "Select an output directory first.");
    public string AutoCompressionOutputDirectoryInvalidError => Pick("输出目录不能指向现有文件。请改为选择目录。", "The output directory cannot point to an existing file. Choose a folder instead.");
    public string AutoCompressionSourceFileMissingError => Pick("输入源不存在。", "The source file was not found.");
    public string AutoCompressionSourceOutputPathConflictError => Pick("输出文件不能与输入源相同。请更换输出目录。", "The output file must be different from the source. Choose another output folder.");
    public string AutoCompressionAlreadyRunningError => Pick("当前已有自动压制任务在运行。", "An auto-encode task is already running.");
    public string AudioSourceMissingError => Pick("请先选择音频输入源。", "Select an audio source first.");
    public string AudioOutputMissingError => Pick("请先指定音频输出目录。", "Select an audio output directory first.");
    public string AudioOutputDirectoryInvalidError => Pick("音频输出目录不能指向现有文件。请改为选择目录。", "The audio output directory cannot point to an existing file. Choose a folder instead.");
    public string AudioSourceOutputPathConflictError => Pick("音频输出文件不能与输入源相同。请更换输出目录或目标格式。", "The audio output file must be different from the source. Choose another output folder or target format.");
    public string AudioProcessingAlreadyRunningError => Pick("当前已有音频转码任务在运行。", "An audio transcode task is already running.");
    public string BluRayDiscSourceMissingError => Pick("请先选择蓝光目录或 MKV 文件。", "Select a Blu-ray folder or MKV file first.");
    public string BluRayMkvSourceMissingError => Pick("未找到指定的 MKV 文件。", "The selected MKV file was not found.");
    public string BluRayMkvRequiresEac3ToError => Pick("MKV 解复用仅支持 eac3to，请将后端切换为 eac3to。", "MKV demuxing requires eac3to. Switch the backend to eac3to first.");
    public string BluRayDiscStructureInvalidError => Pick("输入目录中未找到有效的 BDMV/PLAYLIST 结构。", "The selected folder does not contain a valid BDMV/PLAYLIST structure.");
    public string BluRayEac3ToSourceStructureInvalidError => Pick("输入目录中未找到有效的 BDMV/PLAYLIST 结构，也未找到 .mkv 文件。", "The selected folder contains neither a valid BDMV/PLAYLIST structure nor any .mkv files.");
    public string BluRayOutputDirectoryMissingError => Pick("请先指定解复用输出目录。", "Select a demux output directory first.");
    public string BluRayOutputDirectoryInvalidError => Pick("解复用输出目录不能指向现有文件。请改为选择目录。", "The demux output directory cannot point to an existing file. Choose a folder instead.");
    public string BluRayPlaylistMissingError => Pick("请先选择一条播放列表。", "Select a playlist first.");
    public string BluRayTrackSelectionMissingError => Pick("请至少选择一条需要导出的轨道。", "Select at least one track to export.");
    public string BluRayDemuxAlreadyRunningError => Pick("当前已有蓝光解复用任务在运行。", "A Blu-ray demux task is already running.");
    public string BluRayToolMissingError(string backendLabel) =>
        IsChinese
            ? $"{backendLabel} 未就绪，请先检查当前环境。"
            : $"{backendLabel} is not ready. Check the current environment first.";
    public string AudioWorkflowCapabilityMissingError(string workflowLabel) =>
        IsChinese
            ? $"{workflowLabel} 依赖未就绪，请先检查环境页中的音频能力。"
            : $"{workflowLabel} dependencies are not ready. Check the environment section first.";
    public string AudioDirectSourceUnsupportedError(string workflowLabel) =>
        IsChinese
            ? $"{workflowLabel} 当前仅支持音频文件或单音轨容器，暂不处理 .mkv / .mp4 / .m2ts 这类多音轨视频容器。"
            : $"{workflowLabel} currently supports direct audio sources or single-audio containers only, not general multi-track video containers such as .mkv / .mp4 / .m2ts.";
    public string AudioEac3ToOutputFormatMissingError => Pick("请先选择 eac3to 的目标格式。", "Select an eac3to target format first.");
    public string AudioOpusBitrateMissingError => Pick("请先选择 Opus 码率。", "Select an Opus bitrate first.");
    public string AudioOpusBitrateLabel(int bitrateKbps) =>
        bitrateKbps switch
        {
            510 => Pick("7.1 声道建议 510 kbps", "Recommended for 7.1: 510 kbps"),
            384 => Pick("5.1 声道建议 384 kbps", "Recommended for 5.1: 384 kbps"),
            192 => Pick("2.0 声道建议 192 kbps", "Recommended for 2.0: 192 kbps"),
            96 => Pick("1.0 声道建议 96 kbps", "Recommended for 1.0: 96 kbps"),
            _ => $"{bitrateKbps} kbps"
        };

    public string ActualCommandTitle(string profileName) =>
        IsChinese ? $"{profileName} · 实际执行命令" : $"{profileName} · Actual Command";

    public string ActualDraftNotReadyMessage(string message) =>
        IsChinese
            ? $"当前任务草稿未就绪：{message}"
            : $"The current job draft is not ready: {message}";

    public string ResolvedBinaryMissing => Pick("当前尚未发现可用编码器。", "No available encoder was found.");

    public string ResolvedBinarySummary(string sourceSummary, string executableName) =>
        IsChinese
            ? $"将调用 {sourceSummary} 中的 {executableName}。"
            : $"Will use {executableName} from {sourceSummary}.";

    public string ResolvedPreviewNotes(string outputPath, string binarySummary) =>
        IsChinese
            ? $"输入方式将根据文件类型自动选择，输出至 {outputPath}。{Environment.NewLine}{binarySummary}"
            : $"Input mode is selected automatically by file type. Output: {outputPath}.{Environment.NewLine}{binarySummary}";

    public string BinarySourceType(EncoderBinarySource source) =>
        source switch
        {
            EncoderBinarySource.ManualSelection => Pick("手动固定", "Manual Pin"),
            EncoderBinarySource.EnvironmentVariable => Pick("环境变量", "Environment Variable"),
            EncoderBinarySource.Path => "PATH",
            EncoderBinarySource.LocalToolset => Pick("本地工具链", "Local Toolset"),
            _ => source.ToString()
        };

    public string BinarySourceSummary(EncoderBinarySource source, string sourceLabel) => $"{BinarySourceType(source)} · {sourceLabel}";

    public string QueueSelectionSummary(string stateLabel, string summary) => $"{stateLabel} · {summary}";

    public string PipelinePreviewTitle(string profileName, EncoderKind kind) =>
        kind switch
        {
            EncoderKind.X264 => IsChinese ? $"{profileName} · x264 管线预览" : $"{profileName} · x264 Pipeline Preview",
            EncoderKind.X265 => IsChinese ? $"{profileName} · x265 管线预览" : $"{profileName} · x265 Pipeline Preview",
            EncoderKind.SvtAv1 => IsChinese ? $"{profileName} · SVT-AV1 管线预览" : $"{profileName} · SVT-AV1 Pipeline Preview",
            _ => profileName
        };

    public string PipelinePreviewNotes(EncoderKind kind) =>
        kind switch
        {
            EncoderKind.X264 => Pick(
                "示例命令以 VapourSynth 管线展示；加入队列后会自动识别 .avs / .vpy / .mkv / .mp4 / .avi / .flv / .y4m / .yuv。",
                "Shown with an example VapourSynth pipeline; queued jobs auto-detect .avs / .vpy / .mkv / .mp4 / .avi / .flv / .y4m / .yuv."),
            EncoderKind.X265 => Pick(
                "x265 通过 y4m 管道输入；.mkv / .mp4 / .avi / .flv 经由 FFmpeg 解码，.yuv 按原始流处理。",
                "x265 uses a y4m pipe; .mkv / .mp4 / .avi / .flv are decoded via FFmpeg, and .yuv is read as raw input."),
            EncoderKind.SvtAv1 => Pick(
                "默认输出 IVF；加入队列后会自动识别 .avs / .vpy / .mkv / .mp4 / .avi / .flv / .y4m / .yuv。",
                "Default output is IVF; queued jobs auto-detect .avs / .vpy / .mkv / .mp4 / .avi / .flv / .y4m / .yuv."),
            _ => string.Empty
        };

    public string ErrorCannotQueueTitle => Pick("无法加入队列", "Unable to queue");
    public string ErrorCannotStartAutoCompressionTitle => Pick("无法启动自动压制", "Unable to start auto encode");
    public string ErrorCannotStartAudioProcessingTitle => Pick("无法启动音频转码", "Unable to start audio transcode");
    public string ErrorCannotStartBluRayDemuxTitle => Pick("无法启动解复用", "Unable to start demux");
    public string ErrorCannotStartTitle => Pick("无法开始任务", "Unable to start");
    public string ErrorCannotCancelTitle => Pick("无法取消任务", "Unable to cancel");
    public string ErrorCannotRestartTitle => Pick("无法重启任务", "Unable to restart");

    private static string FormatTelemetryDuration(TimeSpan duration)
    {
        duration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
        return duration.TotalHours >= 1
            ? duration.ToString(@"hh\:mm\:ss")
            : duration.ToString(@"mm\:ss");
    }

    private static string FormatTelemetrySize(long bytes)
    {
        const double kilo = 1024;
        const double mega = kilo * 1024;
        const double giga = mega * 1024;

        var value = (double)bytes;
        return value switch
        {
            >= giga => $"{value / giga:0.##} GB",
            >= mega => $"{value / mega:0.##} MB",
            >= kilo => $"{value / kilo:0.##} KB",
            _ => $"{bytes} B"
        };
    }
    public string ErrorCannotDeleteTitle => Pick("无法删除任务", "Unable to delete");
    public string ErrorSelectionFailedTitle => Pick("选择失败", "Selection Failed");
    public string ErrorInstallFailedTitle => Pick("安装失败", "Install Failed");
    public string ErrorUpdateFailedTitle => Pick("更新失败", "Update Failed");
    public string ErrorUninstallFailedTitle => Pick("卸载失败", "Uninstall Failed");
    public string ErrorSaveFailedTitle => Pick("保存失败", "Save Failed");
    public string ErrorImportFailedTitle => Pick("导入失败", "Import Failed");
    public string ErrorExportFailedTitle => Pick("导出失败", "Export Failed");
    public string ErrorDeleteFailedTitle => Pick("删除失败", "Delete Failed");
    public string ErrorPinFailedTitle => Pick("置顶操作失败", "Pin Action Failed");
    public string ErrorSaveSettingsFailedTitle => Pick("保存设置失败", "Save Settings Failed");
    public string SettingsRecoveredTitle => Pick("设置已恢复默认值", "Settings Reset to Defaults");
    public string SettingsRecoveredMessage(string? backupPath, string loadError, string? backupError)
    {
        if (IsChinese)
        {
            if (!string.IsNullOrWhiteSpace(backupPath))
            {
                return $"设置文件读取失败，程序已回退到默认设置，并备份损坏文件：{backupPath}\n\n原始错误：{loadError}";
            }

            return $"设置文件读取失败，程序已回退到默认设置，但未能备份原文件。\n\n读取错误：{loadError}\n备份错误：{backupError ?? "未知错误"}";
        }

        if (!string.IsNullOrWhiteSpace(backupPath))
        {
            return $"The settings file could not be read. FlowEncode reset to defaults and backed up the broken file to:\n{backupPath}\n\nOriginal error: {loadError}";
        }

        return $"The settings file could not be read. FlowEncode reset to defaults, but the original file could not be backed up.\n\nLoad error: {loadError}\nBackup error: {backupError ?? "Unknown error"}";
    }
    public string WorkspaceRecoveredTitle => Pick("工作目录已临时回退", "Workspace Folder Temporarily Redirected");
    public string WorkspaceRecoveredMessage(string configuredPath, string activePath)
    {
        return IsChinese
            ? $"已保存的工作目录当前不可用，FlowEncode 本次启动临时改用：\n{activePath}\n\n原设置仍保留为：\n{configuredPath}\n\n修复原目录后，重启应用即可恢复。"
            : $"The saved workspace folder is currently unavailable, so FlowEncode is temporarily using:\n{activePath}\n\nThe saved setting is still:\n{configuredPath}\n\nRestore the original folder and restart the app to use it again.";
    }
    public string ErrorCannotSaveTemplateTitle => Pick("无法保存模板", "Unable to Save Template");
    public string EmptyTemplateNameMessage => Pick("模板名称不能为空。", "Template name cannot be empty.");
    public string IncompleteTemplateMessage => Pick("请先选择编码配置并填写模板名称。", "Select an encoding configuration and provide a template name first.");
    public string TemplateMissingMessage => Pick("模板不存在或已被移除。", "The template no longer exists.");
    public string PinnedTemplateLockedMessage => Pick(
        "置顶模板需要先取消置顶，之后才能修改或删除。",
        "Pinned templates must be unpinned before they can be modified or deleted.");
    public string ConfirmDeleteTemplateTitle => Pick("删除模板", "Delete Template");
    public string ConfirmDeleteTemplateMessage(string name) =>
        IsChinese ? $"确认删除模板“{name}”？此操作无法撤销。" : $"Delete the template \"{name}\"? This cannot be undone.";
    public string OverwriteTemplateTitle => Pick("覆盖模板", "Overwrite Template");
    public string OverwriteTemplateMessage(string name) =>
        IsChinese ? $"已存在同名模板“{name}”，是否覆盖？" : $"A template named \"{name}\" already exists. Overwrite it?";
    public string UnsavedTemplateChangesTitle => Pick("保存模板修改", "Save Template Changes");
    public string UnsavedTemplateChangesMessage => Pick("当前模板有未保存的修改，是否先保存？", "The current template has unsaved changes. Save first?");

    // Output naming template & encode preflight
    public string OutputNamingRuleHeader => Pick("输出命名规则", "Output Naming");
    public string OutputNamingRuleTooltip => Pick(
        "使用 {name}、{res}、{hdr}、{bitdepth}、{encoder}、{quality} 自定义输出文件名。{hdr} 仅在 HDR 片源时显示，SDR 自动省略。",
        "Customize output filenames with {name}, {res}, {hdr}, {bitdepth}, {encoder}, and {quality}. {hdr} appears only for HDR sources.");
    public string OutputNamingEditButton => Pick("编辑", "Edit");
    public string OutputNamingDialogTitle => Pick("输出命名规则", "Output Naming Rule");
    public string OutputNamingCompactPresetButton => Pick("默认简洁", "Compact");
    public string OutputNamingStandardPresetButton => Pick("完整规范", "Standard");
    public string OutputNamingInsertHint => Pick("点击插入变量：", "Insert variable:");
    public string OutputNamingPlaceholderTooltip(string key) => key switch
    {
        "name" => Pick("片源基础文件名（不含扩展名）", "Source file base name (without extension)"),
        "res" => Pick("分辨率档位，如 2160p / 1080p / 720p", "Resolution tier, e.g. 2160p / 1080p / 720p"),
        "hdr" => Pick("HDR 标记（HDR10 / HLG），SDR 片源自动省略", "HDR tag (HDR10 / HLG); omitted for SDR"),
        "bitdepth" => Pick("输出位深，如 8bit / 10bit", "Output bit depth, e.g. 8bit / 10bit"),
        "encoder" => Pick("编码器简称，如 x264 / x265 / av1", "Encoder tag, e.g. x264 / x265 / av1"),
        "quality" => Pick("质量或码率标记，如 crf18 / qp20 / 3500k / ssimu2-82", "Quality or bitrate token, e.g. crf18 / qp20 / 3500k / ssimu2-82"),
        _ => string.Empty
    };
    public string OutputNamingHdrNote => Pick(
        "{hdr} 仅在 HDR 时输出，SDR 自动省略并折叠分隔符；{quality} 适配 CRF / 码率 / 自动压制指标。",
        "{hdr} is output only for HDR (omitted for SDR with collapsed separators); {quality} adapts to CRF, bitrate, or auto-encode metrics.");
    public string OutputNamingPreviewHeader => Pick("实时预览", "Live Preview");
    public string OutputNamingQuickMenuTitle => Pick("输出命名规则", "Output Naming");
    public string OutputNamingEditRuleLink => Pick("编辑规则…", "Edit Rule…");
    public string OutputNamingResetDefaultButton => Pick("恢复默认", "Reset Default");
    public string DescribeOutputNamingError(OutputNamingValidationResult result) => result.ErrorKind switch
    {
        OutputNamingTemplateErrorKind.EmptyTemplate => Pick("命名模板不能为空。", "The naming template cannot be empty."),
        OutputNamingTemplateErrorKind.ContainsPathSeparator => Pick("命名模板不能包含路径分隔符（/ 或 \\）。", "The naming template cannot contain path separators (/ or \\)."),
        OutputNamingTemplateErrorKind.UnclosedBrace => Pick("花括号未闭合，请检查 { 和 }。", "Unclosed brace in the naming template."),
        OutputNamingTemplateErrorKind.UnexpectedClosingBrace => Pick("存在多余的右花括号 }。", "Unexpected closing brace } in the naming template."),
        OutputNamingTemplateErrorKind.UnknownPlaceholder => Pick(
            $"不支持的变量 {{{result.ErrorToken}}}，仅支持：name / res / hdr / bitdepth / encoder / quality。",
            $"Unsupported placeholder {{{result.ErrorToken}}}. Supported: name, res, hdr, bitdepth, encoder, quality."),
        OutputNamingTemplateErrorKind.EmptyRenderedName => Pick("当前模板渲染结果为空。", "The rendered filename is empty."),
        _ => string.Empty
    };

    public string EncodePreflightHeader => Pick("压制前预检", "Encode Preflight");
    public string EncodePreflightTooltip => Pick(
        "在入队或压制前检查常见脚本与参数风险；无异常时自动隐藏，检出项可一键修复或忽略继续。",
        "Checks for common script and parameter risks before starting. Hidden when clean; findings can be fixed or ignored.");
    public string EncodePreflightRulesButton => Pick("规则", "Rules");
    public string EncodePreflightRulesDialogTitle => Pick("压制前预检规则", "Encode Preflight Rules");
    public string EncodePreflightRulesDialogHint => Pick(
        "按需启用以下风险检查项（硬性格式或参数错误将始终阻断执行）；预检风险均可在执行时忽略继续。",
        "Toggle advisory checks below. Hard format or argument errors always block execution; advisory findings can be ignored.");
    public string PreflightRuleVsDebugTitle => Pick("VS 脚本调试与输出检查", "VS Script Debug & Output Checks");
    public string PreflightRuleVsDebugDetail => Pick("检测样片取样、A/B 对比、帧信息叠加、多 set_output 与顶层 vsview 导入", "Detects clip sampling, A/B compare, frame overlays, multiple outputs, and unguarded vsview imports");
    public string PreflightRuleColorTitle => Pick("HDR / SDR 色彩与位深配置", "HDR / SDR Color & Bit-Depth Checks");
    public string PreflightRuleColorDetail => Pick("检测 HDR 片源配 8-bit 或残留 SDR 色彩标记，以及 SDR 片源残留 HDR 参数", "Detects 8-bit or SDR color flags on HDR sources, and HDR parameters on SDR sources");
    public string PreflightRuleArgsTitle => Pick("参数覆盖与探测配置", "Argument Overrides & Probe Settings");
    public string PreflightRuleArgsDetail => Pick("检测自定义参数覆盖面板选项，以及自动压制探测分辨率高于片源", "Detects custom arguments duplicating UI controls and probe resolutions exceeding the source");
    public string PreflightFixAllButton => Pick("全部修复", "Fix All");
    public string PreflightConfirmTitle => Pick("压制前检查", "Encode Preflight");
    public string PreflightConfirmMessage => Pick(
        "检测到以下配置或脚本风险。可应用建议修复，或忽略后继续执行。",
        "The following configuration or script risks were detected. Apply the suggested fixes, or ignore and proceed.");
    public string PreflightFixAndProceedButton => Pick("修复并继续", "Fix & Proceed");
    public string PreflightIgnoreAndProceedButton => Pick("忽略并继续", "Ignore & Proceed");
    public string AutoConstraintForbiddenRateControlError => Pick(
        "目标质量模式下由 Av1an 按场景自动搜索量化参数，请移除视频参数中的码控选项（--crf / --qp / --bitrate 等）；如需限制范围，请使用 --qp-range。",
        "In target-quality mode, Av1an selects quantizers per scene. Remove rate-control options (--crf / --qp / --bitrate, etc.) from video parameters; use --qp-range to bound the search.");
    public string AutoConstraintStripRateControlButton => Pick("移除冲突码控参数", "Remove conflicting flags");
    public string PreflightSummary(int highRiskCount, int warningCount)
    {
        if (IsChinese)
        {
            if (highRiskCount > 0 && warningCount > 0) return $"预检发现 {highRiskCount} 项高风险 · {warningCount} 项提醒";
            if (highRiskCount > 0) return $"预检发现 {highRiskCount} 项高风险";
            return $"预检发现 {warningCount} 项提醒";
        }

        if (highRiskCount > 0 && warningCount > 0) return $"Preflight: {highRiskCount} high risk · {warningCount} warning(s)";
        if (highRiskCount > 0) return $"Preflight: {highRiskCount} high risk";
        return $"Preflight: {warningCount} warning(s)";
    }
}
