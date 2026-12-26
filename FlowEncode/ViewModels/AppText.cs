using System;
using System.Globalization;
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

    public static AppText Fallback =>
        CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            ? new AppText(AppLanguage.Chinese)
            : new AppText(AppLanguage.English);

    public AppLanguage Language { get; }

    public bool IsChinese => Language == AppLanguage.Chinese;

    public string NavDashboard => Pick("工作台", "Dashboard");
    public string NavOverview => Pick("视频压制", "Video Encode");
    public string NavTemplates => Pick("模板库", "Templates");
    public string NavSettings => Pick("设置", "Settings");
    public string NavAutoCompression => Pick("自动压制", "Auto Encode");
    public string NavAudioProcessing => Pick("音频转码", "Audio Transcode");
    public string NavBluRayDemux => Pick("解复用", "Demux");
    public string NavVsScope => "VSScope";
    public string NavVsScopeTooltip => Pick(
        "启动 VSScope 进行 VapourSynth 脚本编辑、所见即所得预览与 A/B 对比（支持 F9 一键送入压制）",
        "Launch VSScope for VapourSynth script editing, WYSIWYG preview, and A/B comparison (press F9 to send back for encoding)");
    public string DashboardDemuxCardDescription => Pick(
        "扫描蓝光目录，选择播放列表与轨道，导出视频、音频和字幕。",
        "Scan a Blu-ray folder, choose a playlist and tracks, then export video, audio, and subtitles.");
    public string DashboardVsScopeCardDescription => Pick(
        "联动独立 VSScope 工作台，进行 VapourSynth 脚本编辑、Vulkan 预览与 A/B 对比，按 F9 一键送回压制。",
        "Launch standalone VSScope for VapourSynth editing, Vulkan preview, and A/B comparison; press F9 to send scripts back for encoding.");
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
    public string ExecutableFilesTypeDescription => Pick("可执行文件 (*.exe)", "Executable files (*.exe)");
    public string DllFilesTypeDescription => Pick("动态链接库 (*.dll)", "DLL files (*.dll)");
    public string AllFilesTypeDescription => Pick("所有文件 (*.*)", "All files (*.*)");
    public string SelectSourceFileDialogTitle => Pick("选择输入源", "Select Source File");
    public string SelectAudioSourceDialogTitle => Pick("选择音频输入源", "Select Audio Source");
    public string SelectOutputDirectoryDialogTitle => Pick("选择输出目录", "Select Output Directory");
    public string SelectBluRaySourceFolderDialogTitle => Pick("选择蓝光或 MKV 目录", "Select Blu-ray or MKV Folder");
    public string SelectWorkspaceDirectoryDialogTitle => Pick("选择工作目录", "Select Workspace Folder");
    public string ExportTemplateDialogTitle => Pick("导出模板", "Export Template");
    public string SelectDependencyExecutableDialogTitle(string name) => Pick($"选择 {name} 可执行文件", $"Select {name} Executable");
    public string SelectDependencyDllDialogTitle(string name) => Pick($"选择 {name} DLL", $"Select {name} DLL");
    public string SelectDependencyFolderDialogTitle(string name) => Pick($"选择解压后的 {name} 文件夹", $"Select the Extracted {name} Folder");
    public string ExpandButton => Pick("展开", "Expand");
    public string CollapseButton => Pick("折叠", "Collapse");
    public string AutoLabel => Pick("自动", "Auto");
    public string BackendDefaultLabel => Pick("后端默认", "Backend Default");
    public string BrowseButton => Pick("浏览", "Browse");
    public string DragDropScriptOverlayTitle => Pick("拖放脚本以压制", "Drop a script to encode");
    public string DragDropScriptOverlayHint => Pick("载入 .vpy / .py 到视频压制页", "Load .vpy / .py into Video Encode");
    public string DragDropVideoOverlayTitle => Pick("拖放视频以压制", "Drop a video to encode");
    public string DragDropVideoOverlayHint => Pick("支持 .mkv / .mp4 / .avi / .flv / .y4m / .yuv / .avs", "Supports .mkv / .mp4 / .avi / .flv / .y4m / .yuv / .avs");
    public string DragDropCompareVideoOverlayTitle => Pick("拖放两个文件到 VSScope 对比", "Drop two files to compare in VSScope");
    public string DragDropCompareVideoOverlayHint => Pick("将直接调用 VSScope 打开 A/B 卷帘对比", "Opens both files directly in VSScope A/B Wipe comparison");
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
    public string CloseButton => Pick("关闭", "Close");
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
    public string UnpinTemplateButton => Pick("取消置顶", "Unpin");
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
        "CVVDP 为时空域指标，FFVship 会固定逐帧顺序评分。",
        "CVVDP is a spatio-temporal metric, so FFVship always scores every frame sequentially.");
    public string GpuQualityMetricSsimulacra2Label => Pick("SSIMULACRA2（推荐）", "SSIMULACRA2 (Recommended)");
    public string GpuQualityMetricButteraugliLabel => Pick("Butteraugli（∞-Norm / 3-Norm，越低越好）", "Butteraugli (∞-Norm / 3-Norm, lower is better)");
    public string GpuQualityMetricCvvdpLabel => Pick("CVVDP（时空域 · 逐帧）", "CVVDP (Spatio-temporal, full frames)");
    public string GpuQualitySamplingFullLabel => Pick("逐帧（完整检测）", "Every frame (Full)");
    public string GpuQualitySampling4Label => Pick("每 4 帧（高精度）", "Every 4 frames (High precision)");
    public string GpuQualitySampling12Label => Pick("每 12 帧（推荐）", "Every 12 frames (Recommended)");
    public string GpuQualitySampling24Label => Pick("每 24 帧（极速抽检）", "Every 24 frames (Fastest)");
    public string GpuQualityStartingStatus => Pick("正在启动 FFVship…", "Starting FFVship...");
    public string GpuQualityWorstFrameLabel(int frameIndex, string scoreText) =>
        IsChinese ? $"第 {frameIndex} 帧（{scoreText}）" : $"Frame {frameIndex} ({scoreText})";
    public string GpuQualityCheckWorstFramesHeader => Pick("最差帧（点击可在 VSScope 中 A/B 对比）", "Worst frames (click Compare to open in VSScope)");
    public string CompareWithSourceFailedTitle => Pick("无法在 VSScope 中打开对比", "Unable to Open VSScope Compare");
    public string CompareWithSourceFailedMessage => Pick(
        "未能打开 VSScope 进行对比。请确认源文件与输出文件可读，且 VSScope 已正确配置。",
        "Failed to launch VSScope for comparison. Make sure both files are readable and VSScope is configured.");
    public string OpenInVsScopeButton => "VSScope";
    public string OpenInVsScopeTooltip => Pick(
        "在 VSScope 中打开当前片源或脚本（按 F9 可直接送回视频压制）",
        "Open the current source or script in VSScope (press F9 to send it back to Video Encode)");
    public string VsScopeSettingsHeader => "VSScope";
    public string VsScopeSettingsTooltip => Pick(
        "指定 VSScope.exe 路径以联动 VapourSynth 脚本编辑、预览与 A/B 对比；留空时会自动检测同目录、已关联的 .vpy 打开方式、PATH 及常见安装位置。",
        "Specify VSScope.exe for VapourSynth editing, preview, and A/B comparison. Leave blank to auto-detect from sidecar folder, .vpy association, PATH, or common install locations.");
    public string VsScopePickExecutableTitle => Pick("选择 VSScope 可执行文件", "Select VSScope Executable");
    public string VsScopeExecutableFilterDescription => Pick("VSScope 可执行文件 (VSScope.exe)", "VSScope Executable (VSScope.exe)");
    public string VsScopeClearManualPathTooltip => Pick("恢复自动检测", "Reset to auto-detect");
    public string VsScopeLaunchButtonTooltip => Pick("启动或唤起 VSScope", "Launch or focus VSScope");
    public string VsScopeNotFoundTitle => Pick("未找到 VSScope", "VSScope Not Found");
    public string VsScopeNotFoundMessage => Pick(
        "VapourSynth 脚本编辑、Vulkan 预览与 A/B 对比由独立工作台 VSScope 提供。\n\n未在本机检测到 VSScope.exe。你可以点击「立即安装 VSScope」直接从 GitHub Releases 下载安装到工作目录，或手动定位已有的 VSScope.exe。",
        "VapourSynth script editing, Vulkan preview, and A/B comparison are powered by standalone VSScope.\n\nVSScope.exe was not detected on this PC. Click Install VSScope Now to download and install the latest release into your workspace, or locate an existing VSScope.exe.");
    public string VsScopeInstallNowButton => Pick("立即安装 VSScope", "Install VSScope Now");
    public string VsScopeInstallingTitle => Pick("正在安装 VSScope", "Installing VSScope");
    public string VsScopePreparingInstallStatus => Pick("正在获取 VSScope 最新版本…", "Checking the latest VSScope release…");
    public string VsScopeInstallCancelledStatus => Pick("已取消安装 VSScope。", "VSScope installation was cancelled.");
    public string VsScopeInstallFailedTitle => Pick("安装 VSScope 失败", "Failed to Install VSScope");
    public string VsScopeReleasePageLink => Pick("打开发布页手动下载", "Open GitHub Releases");
    public string VsScopeLocateButton => Pick("手动定位…", "Locate Existing...");
    public string VsScopeDownloadButton => Pick("前往下载", "Download VSScope");
    public string VsScopeLaunchFailedTitle => Pick("启动 VSScope 失败", "Failed to Launch VSScope");
    public string VsScopeBridgeLoadedReply(string fileName) => Pick($"已载入视频压制页：{fileName}", $"Loaded in Video Encode: {fileName}");
    public string VsScopeBridgeUiUnavailableReply => Pick("FlowEncode 界面暂不可用", "FlowEncode UI is currently unavailable");
    public string VsScopeBridgeLoadedStatus(string fileName) => Pick($"已从 VSScope 接收脚本：{fileName}", $"Received script from VSScope: {fileName}");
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
                2 => $"{items[0]}和{items[1]}",
                _ => $"{string.Join("、", items.GetRange(0, items.Count - 1))}和{items[^1]}"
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
                var (label, unit) = telemetry.DeewDbSource switch
                {
                    DeewDbSource.Measured => (Pick("实测响度", "Measured loudness"), "LKFS"),
                    DeewDbSource.SpecifiedDialnorm => (Pick("指定 dialnorm", "Specified dialnorm"), "dB"),
                    _ => (Pick("响度（来源未知）", "Loudness (unknown source)"), "dB")
                };
                parts.Add($"{label}: {telemetry.DeewDb:0.##} {unit}");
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
        EncodingJobState.Queued => Pick("排队中", "Queued"), EncodingJobState.Running => Pick("进行中", "Running"),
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

    public string BluRayToolPreparing => Pick("正在检查解复用工具。", "Preparing demux tool readiness.");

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
            ? $"检测到新版本：{latestVersion}（当前版本 {currentVersion}）。"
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
            ? $"检测到新版本：{latestVersion}（当前版本 {currentVersion}），但当前发布未提供可校验安装包，请改为打开发布页手动更新。"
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
        IsChinese ? $"解复用失败：{detail}" : $"Demux failed: {detail}";

    public string BluRayTaskClearedStatus => Pick("解复用任务已清空。", "Demux task cleared.");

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
    public string BluRayDemuxAlreadyRunningError => Pick("当前已有解复用任务在运行。", "A demux task is already running.");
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
    public string ErrorInitializationFailedTitle => Pick("初始化失败", "Initialization Failed");
    public string ErrorOperationFailedTitle => Pick("操作失败", "Operation Failed");
    public string ErrorUpdateCheckFailedTitle => Pick("检查更新失败", "Update Check Failed");
    public string ErrorRefreshFailedTitle => Pick("刷新失败", "Refresh Failed");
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
        IsChinese ? $"确认删除模板「{name}」？此操作无法撤销。" : $"Delete the template \"{name}\"? This cannot be undone.";
    public string OverwriteTemplateTitle => Pick("覆盖模板", "Overwrite Template");
    public string OverwriteTemplateMessage(string name) =>
        IsChinese ? $"已存在同名模板「{name}」，是否覆盖？" : $"A template named \"{name}\" already exists. Overwrite it?";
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
        "encoder" => Pick("编码器 / 格式标记，如 x264 / x265 / av1", "Encoder / codec tag, e.g. x264 / x265 / av1"),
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
    public string OutputNamingSampleAutoEncodeLabel => Pick("SDR · 自动压制", "SDR · Auto Encode");
    public string ToolUpdateNotRecommendedTitle => Pick("不建议更新工具", "Tool Updates Are Not Recommended");
    public string ToolUpdateNotRecommendedMessage(SetupDependencyKind kind, string recommendedVersion)
    {
        var pythonNote = kind == SetupDependencyKind.Python312
            ? Pick(
                " Python 更新将以并行方式独立安装，不会自动迁移已有虚拟环境与插件。",
                " Python updates install side by side without migrating existing environments or packages.")
            : string.Empty;
        return Pick(
            $"当前推荐基线版本为 {recommendedVersion}。更新到其他正式版本可能导致编码参数、插件或 VapourSynth 脚本不兼容；除非需要特定修复，建议保留当前环境。{pythonNote}仍要继续更新吗？",
            $"Recommended version: {recommendedVersion}. Other stable releases can still break parameters, plugins, or scripts. Keep the current environment unless you need a specific fix.{pythonNote} Continue?");
    }
    public string ToolUpdateAnywayButton => Pick("仍然更新", "Update Anyway");
    public string KeepCurrentEnvironmentButton => Pick("保留当前环境", "Keep Current Environment");
    public string ImportDependencyDialogTitle(string name) => Pick($"导入 {name}", $"Import {name}");
    public string ImportVshipDialogMessage => Pick(
        "NVIDIA 版带有配套 DLL，请选择解压后的完整文件夹；Vulkan 单文件版可直接选择 libvship_VULKAN.dll。",
        "NVIDIA builds include supporting DLLs—select the full extracted folder. Standalone Vulkan builds can select libvship_VULKAN.dll directly.");
    public string ImportToolDialogMessage => Pick(
        "工具带有 DLL 或其他配套文件时，请选择完整的解压目录；独立版工具可直接选择 EXE。",
        "Select the extracted folder if the tool ships with DLLs or supporting files. For standalone tools, select the EXE directly.");
    public string SelectDllButton => Pick("选择 DLL", "Select DLL");
    public string SelectExeButton => Pick("选择 EXE", "Select EXE");
    public string Eac3ToUnclosedQuoteError => Pick("eac3to 额外参数中的引号未闭合。", "eac3to extra arguments contain an unclosed quote.");
    public string DeewMeasuredLoudnessStatus(double loudnessLkfs) =>
        IsChinese ? $"实测响度：{loudnessLkfs:0.##} LKFS" : $"Measured loudness: {loudnessLkfs:0.##} LKFS";
    public string AutoCompressionProbingStatisticLabel(string value) => value switch
    {
        "auto" => AutoLabel,
        "mean" => Pick("平均值", "Mean"),
        "median" => Pick("中位数", "Median"),
        "harmonic" => Pick("调和平均", "Harmonic"),
        "percentile" => Pick("较差帧（P5 / P95）", "Weak frames (P5 / P95)"),
        "standard-deviation" => Pick("较差帧（均值 ± 1σ）", "Weak frames (Mean ± 1σ)"),
        "mode" => Pick("众数", "Mode"),
        "minimum" => Pick("最小值", "Minimum"),
        "maximum" => Pick("最大值", "Maximum"),
        "root-mean-square" => Pick("均方根", "Root Mean Square"),
        _ => value
    };
    public string DefaultProfileName(EncoderKind kind) => kind switch
    {
        EncoderKind.X264 => Pick("x264 默认参数", "x264 Default"),
        EncoderKind.X265 => Pick("x265 默认参数", "x265 Default"),
        EncoderKind.SvtAv1 => Pick("SVT-AV1 默认参数", "SVT-AV1 Default"),
        _ => kind.ToShortName()
    };
    public string DefaultProfileNotes(EncoderKind kind) => kind switch
    {
        EncoderKind.X264 => Pick("1080p 高画质 AVC 参数，8-bit 输出，CRF + veryslow + High@L4.1。", "High-quality 1080p AVC profile: 8-bit, CRF, veryslow, High@L4.1."),
        EncoderKind.X265 => Pick("通用高画质 HEVC 参数，10-bit 输出，CRF + slower + main10。", "General high-quality HEVC profile: 10-bit, CRF, slower, main10."),
        EncoderKind.SvtAv1 => Pick("通用高画质 SVT-AV1 参数，10-bit 输出，CRF + preset 3 + VQ。", "General high-quality SVT-AV1 profile: 10-bit, CRF, preset 3, VQ."),
        _ => string.Empty
    };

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
