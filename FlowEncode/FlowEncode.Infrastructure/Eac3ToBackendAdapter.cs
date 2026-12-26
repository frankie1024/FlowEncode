using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FlowEncode.Application;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

public sealed class Eac3ToBackendAdapter : CliBluRayDemuxBackendAdapterBase
{
    private static readonly Regex TitleLineRegex = new(@"^(?<index>\d+)\)\s+(?<body>.+)$", RegexOptions.Compiled);
    private static readonly Regex MplsFileRegex = new(@"(?<id>[^,\s\\/\(\)\[\]]+)\.mpls\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex ChapterSummaryRegex = new(@"^-\s*Chapters,\s*(?<count>\d+)\s+chapters", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex ChapterTrackCountRegex = new(@"^Chapters,\s*(?<count>\d+)\s+chapters", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex MkvDurationRegex = new(@"\b(?<duration>\d{1,2}:\d{2}:\d{2})\b", RegexOptions.Compiled);
    private static readonly Regex TrackLineRegex = new(@"^(?<index>\d+):\s+(?<body>.+)$", RegexOptions.Compiled);
    private static readonly Regex ProgressRegex = new(@"^process:\s*(?<value>\d{1,3}(?:\.\d+)?)\s*%$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex AdditionalPassNeededRegex = new(@"(?<pass>\d+)(?:st|nd|rd|th)\s+pass\s+will\s+be\s+necessary", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex StartingPassRegex = new(@"Starting\s+(?<pass>\d+)(?:st|nd|rd|th)\s+pass", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly string[] VideoCodecTokens =
    [
        "AVC",
        "HEVC",
        "H264",
        "H.264",
        "H265",
        "H.265",
        "VC-1",
        "MPEG1",
        "MPEG2",
        "MPEG4",
        "MPEG-4",
        "XVID",
        "DIVX",
        "VP8",
        "VP9",
        "AV1",
        "THEORA",
        "MJPG",
        "PRORES"
    ];

    private readonly LocalAppPaths _appPaths;
    private sealed record MkvTracks(string? Header, IReadOnlyList<BluRayTrackItem> Tracks, string Output);
    private readonly ScanCache<MkvTracks> _mkvScanCache = new(64);
    private readonly ScanCache<IReadOnlyList<MkvChapterEntry>> _mkvChapterCache = new(64);
    private readonly ScanCache<IReadOnlyList<BluRayPlaylistItem>> _discScanCache;
    private readonly ScanCache<BluRayPlaylistScanResult> _playlistScanCache;
    private readonly ScanCache<bool> _minDurationSupport = new(8);

    public Eac3ToBackendAdapter(
        IToolProbeService toolProbeService,
        LocalAppPaths appPaths,
        TimeProvider? clock = null,
        IAppSettingsService? settingsService = null)
        : base(toolProbeService, settingsService)
    {
        _appPaths = appPaths;
        var lifetime = TimeSpan.FromSeconds(30);
        _discScanCache = new(16, lifetime, clock);
        _playlistScanCache = new(64, lifetime, clock);
    }

    public override BluRayDemuxBackend Backend => BluRayDemuxBackend.Eac3To;

    protected override bool UseWindowsAnsiOutputDecoding => true;

    public override async Task<IReadOnlyList<BluRayPlaylistItem>> ScanDiscAsync(string discPath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (BluRayDemuxSourceSupport.IsMkvSourcePath(discPath))
        {
            var mkv = await ScanMkvAsync(discPath, cancellationToken);
            return [mkv.Playlist];
        }

        if (Directory.Exists(discPath) && !BluRayDemuxSourceSupport.IsBluRayDiscDirectory(discPath))
        {
            var mkvFiles = BluRayDemuxSourceSupport.FindMkvFilesInDirectory(discPath);
            if (mkvFiles.Count > 0)
            {
                await ResolveToolPathAsync(RegisteredToolKind.Eac3To, cancellationToken);
                return BuildMkvDirectoryItems(mkvFiles);
            }
        }

        var eac3ToPath = await ResolveToolPathAsync(RegisteredToolKind.Eac3To, cancellationToken);
        var toolStamp = TryBuildFileStamp(eac3ToPath);
        var cacheKey = DiscStamp(discPath, toolStamp);
        if (_discScanCache.TryGet(cacheKey, out var cached))
            return cached;

        Directory.CreateDirectory(_appPaths.LogsRootPath);
        var includeMinimum = !_minDurationSupport.TryGet(toolStamp, out var supported) || supported;
        var capture = await CaptureBluRayScanAsync(eac3ToPath, discPath, includeMinimum, cancellationToken);
        var lines = NormalizeEac3ToOutputLines(capture.Output);
        var playlists = capture.ExitCode == 0 ? ParsePlaylists(discPath, lines) : [];

        if (includeMinimum && playlists.Count > 0)
            _minDurationSupport.Store(toolStamp, true);

        if (includeMinimum && playlists.Count == 0)
        {
            var fallbackCapture = await CaptureBluRayScanAsync(eac3ToPath, discPath, includeMinDuration: false, cancellationToken);
            var fallbackLines = NormalizeEac3ToOutputLines(fallbackCapture.Output);
            var fallbackPlaylists = fallbackCapture.ExitCode == 0 ? ParsePlaylists(discPath, fallbackLines) : [];
            if (fallbackPlaylists.Count > 0 || (capture.ExitCode != 0 && fallbackCapture.ExitCode == 0))
            {
                // A damaged or empty disc does not establish a tool-wide capability.
                if (fallbackPlaylists.Count > 0 && capture.Output.Contains("minDuration", StringComparison.OrdinalIgnoreCase)
                    && Regex.IsMatch(capture.Output, @"unknown|invalid|unrecognized|unsupported|not (?:supported|recognized|valid)", RegexOptions.IgnoreCase))
                    _minDurationSupport.Store(toolStamp, false);
                capture = fallbackCapture;
                lines = fallbackLines;
                playlists = fallbackPlaylists;
            }
        }

        if (capture.ExitCode != 0)
        {
            throw new InvalidOperationException(FirstEac3ToMeaningfulLine(lines, T("eac3to could not read the Blu-ray folder.", "eac3to 无法读取蓝光目录。")));
        }

        if (playlists.Count == 0)
        {
            var detail = FirstEac3ToMeaningfulLine(lines, string.Empty);
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(detail)
                ? T("eac3to returned no usable playlists.", "eac3to 未返回可用播放列表。")
                : T($"eac3to returned no usable playlists ({detail}).", $"eac3to 未返回可用播放列表（{detail}）。"));
        }

        var result = playlists.AsReadOnly();
        _discScanCache.Store(cacheKey, result);
        return result;
    }

    public override async Task<BluRayPlaylistScanResult> ScanPlaylistAsync(string discPath, BluRayPlaylistItem playlist, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var isMkvSource = BluRayDemuxSourceSupport.IsMkvSourcePath(playlist.SourcePath)
            || BluRayDemuxSourceSupport.IsMkvSourcePath(discPath);
        if (isMkvSource)
        {
            var path = BluRayDemuxSourceSupport.IsMkvSourcePath(playlist.SourcePath) ? playlist.SourcePath : discPath;
            var scan = await ScanMkvAsync(path, cancellationToken);
            return WithPlaylist(scan, discPath, scan.Playlist with { Id = playlist.Id, DisplayName = playlist.DisplayName });
        }

        var eac3ToPath = await ResolveToolPathAsync(RegisteredToolKind.Eac3To, cancellationToken);
        var discStamp = DiscStamp(discPath, TryBuildFileStamp(eac3ToPath));
        var playlistStamp = TryBuildFileStamp(playlist.SourcePath);
        var cacheKey = discStamp is null || playlistStamp is null
            ? null : $"{discStamp}|{playlistStamp}|{playlist.SelectionToken}";
        if (_playlistScanCache.TryGet(cacheKey, out var cached))
            return WithPlaylist(cached, discPath, playlist);

        Directory.CreateDirectory(_appPaths.LogsRootPath);
        var startInfo = CreateStartInfo(eac3ToPath, _appPaths.LogsRootPath);
        startInfo.ArgumentList.Add(discPath);
        if (!string.IsNullOrWhiteSpace(playlist.SelectionToken))
        {
            startInfo.ArgumentList.Add(playlist.SelectionToken);
        }

        var capture = await CaptureProcessAsync(startInfo, cancellationToken);
        var lines = NormalizeEac3ToOutputLines(capture.Output);
        if (capture.ExitCode != 0)
        {
            throw new InvalidOperationException(FirstEac3ToMeaningfulLine(lines, T("eac3to could not read the playlist.", "eac3to 无法读取播放列表。")));
        }

        var tracks = ParseTracks(lines);
        if (tracks.Count == 0)
        {
            throw new InvalidOperationException(T("eac3to parsed no selectable tracks.", "eac3to 未解析出可选轨道。"));
        }

        var result = new BluRayPlaylistScanResult(Backend, discPath, playlist, tracks.AsReadOnly(),
            $"{playlist.DisplayName} · {tracks.Count} items", capture.Output);
        _playlistScanCache.Store(cacheKey, result);
        return result;
    }

    public override async Task<BluRayDemuxResult> RunAsync(
        BluRayDemuxRequest request,
        IProgress<BluRayDemuxProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ValidateInput(request);
        var stagedRequest = CreateStagedRequest(request);
        var orderedSelections = stagedRequest.Selections.OrderBy(static item => item.Track.Order).ToList();
        var mkvChapterSelections = orderedSelections.Where(static item => BluRayDemuxSourceSupport.IsMkvChaptersTrack(item.Track)).ToList();
        var eac3ToSelections = orderedSelections.Where(static item => !BluRayDemuxSourceSupport.IsMkvChaptersTrack(item.Track)).ToList();
        var sourcePath = BluRayDemuxSourceSupport.ResolveExecutionSourcePath(stagedRequest);
        var displayCommand = BuildDisplayCommand(request);

        ExecutionOutputStaging.EnsureFreshDirectory(stagedRequest.OutputDirectory);

        var preserveStagedOutput = false;
        try
        {
            BluRayDemuxResult result;
            if (eac3ToSelections.Count == 0)
            {
                var extractingChapters = T("Extracting MKV chapters...", "正在提取 MKV 章节...");
                progress?.Report(new(request.JobId, EncodingJobState.Running, null, extractingChapters, extractingChapters));
                var chapterLog = await ExportMkvChaptersAsync(sourcePath, mkvChapterSelections, cancellationToken);
                result = new BluRayDemuxResult(
                    request.JobId,
                    EncodingJobState.Completed,
                    0,
                    T("MKV chapters extracted", "MKV 章节提取完成"),
                    chapterLog,
                    displayCommand,
                    request.Selections.Select(static selection => selection.OutputPath).ToList());
            }
            else
            {
                var eac3ToPath = await ResolveToolPathAsync(RegisteredToolKind.Eac3To, cancellationToken);
                Directory.CreateDirectory(_appPaths.LogsRootPath);

                var startInfo = CreateStartInfo(eac3ToPath, _appPaths.LogsRootPath);
                startInfo.ArgumentList.Add(sourcePath);
                if (!string.IsNullOrWhiteSpace(stagedRequest.Playlist.SelectionToken))
                {
                    startInfo.ArgumentList.Add(stagedRequest.Playlist.SelectionToken);
                }

                foreach (var selection in eac3ToSelections)
                {
                    startInfo.ArgumentList.Add($"{selection.Track.DemuxToken}:");
                    startInfo.ArgumentList.Add(selection.OutputPath);
                }

                startInfo.ArgumentList.Add("-progressnumbers");

                var passState = new Eac3ToDemuxPassState();
                var runningLabel = T("eac3to demuxing", "eac3to 解复用中");
                result = await RunProcessAsync(
                    request,
                    displayCommand,
                    startInfo,
                    passState.ParseProgress,
                    IsSuccessfulTerminalLine,
                    runningLabel,
                    T("eac3to demux completed", "eac3to 解复用完成"),
                    T("eac3to demux cancelled", "eac3to 解复用已取消"),
                    T("eac3to demux failed", "eac3to 解复用失败"),
                    progress,
                    cancellationToken,
                    startDetail: T("Starting eac3to demux...", "正在启动 eac3to 解复用..."),
                    runningSummaryFormatter: (fraction, hasKnown) => passState.FormatSummary(runningLabel, fraction, hasKnown),
                    allowProgressReset: () => passState.TotalPasses > 1);

                if (result.State == EncodingJobState.Completed && mkvChapterSelections.Count > 0)
                {
                    var extractingChapters = T("Extracting MKV chapters...", "正在提取 MKV 章节...");
                    progress?.Report(new(request.JobId, EncodingJobState.Running, 0.999, extractingChapters, extractingChapters));
                    var chapterLog = await ExportMkvChaptersAsync(sourcePath, mkvChapterSelections, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(chapterLog))
                    {
                        result = result with
                        {
                            Log = string.IsNullOrWhiteSpace(result.Log)
                                ? chapterLog
                                : $"{result.Log}{Environment.NewLine}{chapterLog}"
                        };
                    }
                }
            }

            if (result.State == EncodingJobState.Completed)
            {
                preserveStagedOutput = true;
                var outputs = ValidateStagedOutputs(request, stagedRequest.OutputDirectory);
                FinalizeStagedOutputDirectory(stagedRequest.OutputDirectory, request.OutputDirectory, request.OverwriteOutput);
                preserveStagedOutput = false;
                result = result with { OutputPaths = outputs };
                progress?.Report(new(request.JobId, EncodingJobState.Completed, 1, result.Summary, string.Empty));
            }

            return result;
        }
        finally
        {
            if (!preserveStagedOutput) CleanupStagedOutputDirectory(stagedRequest.OutputDirectory);
        }
    }

    public override string BuildDisplayCommand(BluRayDemuxRequest request)
    {
        var sourcePath = BluRayDemuxSourceSupport.ResolveExecutionSourcePath(request);
        var orderedSelections = request.Selections.OrderBy(static item => item.Track.Order).ToList();
        var eac3ToSelections = orderedSelections.Where(static item => !BluRayDemuxSourceSupport.IsMkvChaptersTrack(item.Track)).ToList();
        var mkvChapterSelections = orderedSelections.Where(static item => BluRayDemuxSourceSupport.IsMkvChaptersTrack(item.Track)).ToList();
        var commands = new List<string>();

        if (eac3ToSelections.Count > 0)
        {
            var builder = new StringBuilder();
            builder.Append("eac3to.exe ");
            builder.Append(Quote(sourcePath));
            if (!string.IsNullOrWhiteSpace(request.Playlist.SelectionToken))
            {
                builder.Append(' ');
                builder.Append(request.Playlist.SelectionToken);
            }

            foreach (var selection in eac3ToSelections)
            {
                builder.Append(' ');
                builder.Append(selection.Track.DemuxToken);
                builder.Append(':');
                builder.Append(' ');
                builder.Append(Quote(selection.OutputPath));
            }

            builder.Append(" -progressnumbers");
            commands.Add(builder.ToString());
        }

        foreach (var chapterSelection in mkvChapterSelections)
        {
            commands.Add($"ffprobe.exe -v error -show_chapters -of json {Quote(sourcePath)} -> {Quote(chapterSelection.OutputPath)}");
        }

        return string.Join(Environment.NewLine, commands);
    }

    private static IReadOnlyList<BluRayPlaylistItem> BuildMkvDirectoryItems(IReadOnlyList<string> mkvFiles)
    {
        var items = new List<BluRayPlaylistItem>(mkvFiles.Count);
        foreach (var mkvFile in mkvFiles)
        {
            var fullPath = Path.GetFullPath(mkvFile);
            var fileName = Path.GetFileName(fullPath);
            var summary = "MKV";
            try
            {
                var info = new FileInfo(fullPath);
                if (info.Exists)
                {
                    summary = $"MKV · {BluRayDemuxSourceSupport.FormatFileSize(info.Length)}";
                }
            }
            catch
            {
                // Fall back to plain MKV summary if file metadata cannot be read.
            }

            items.Add(new BluRayPlaylistItem(
                BluRayDemuxSourceSupport.SanitizeOutputStem(Path.GetFileNameWithoutExtension(fullPath)),
                fileName,
                summary,
                fullPath,
                string.Empty,
                string.Empty,
                null,
                null));
        }

        return items;
    }

    private static BluRayPlaylistScanResult WithPlaylist(
        BluRayPlaylistScanResult scan, string discPath, BluRayPlaylistItem playlist) =>
        scan with { DiscPath = discPath, Playlist = playlist, Summary = $"{playlist.DisplayName} · {scan.Tracks.Count} items" };

    private async Task<BluRayPlaylistScanResult> ScanMkvAsync(string sourcePath, CancellationToken cancellationToken)
    {
        var fullMkvPath = Path.GetFullPath(sourcePath.Trim());
        if (!File.Exists(fullMkvPath))
            throw new FileNotFoundException(T($"MKV source file was not found: {fullMkvPath}", $"未找到 MKV 源文件：{fullMkvPath}"), fullMkvPath);

        var eac3ToPath = await ResolveToolPathAsync(RegisteredToolKind.Eac3To, cancellationToken);
        var toolStamp = TryBuildFileStamp(eac3ToPath);
        var fileStamp = TryBuildFileStamp(fullMkvPath);
        var cacheKey = toolStamp is null || fileStamp is null ? null : $"{toolStamp}|{fileStamp}";
        cancellationToken.ThrowIfCancellationRequested();
        if (!_mkvScanCache.TryGet(cacheKey, out var media))
        {
            Directory.CreateDirectory(_appPaths.LogsRootPath);
            var startInfo = CreateStartInfo(eac3ToPath, _appPaths.LogsRootPath);
            startInfo.ArgumentList.Add(fullMkvPath);

            var capture = await CaptureProcessAsync(startInfo, cancellationToken);
            var lines = NormalizeEac3ToOutputLines(capture.Output);
            if (capture.ExitCode != 0)
                throw new InvalidOperationException(FirstEac3ToMeaningfulLine(lines, T("eac3to could not read the MKV file.", "eac3to 无法读取 MKV 文件。")));

            media = new MkvTracks(lines.FirstOrDefault(static line => line.StartsWith("MKV,", StringComparison.OrdinalIgnoreCase)),
                ParseTracks(lines).AsReadOnly(), capture.Output);
            if (media.Tracks.Count > 0)
                _mkvScanCache.Store(cacheKey, media);
        }

        // Keep the optional ffprobe result separate so tool recovery is visible on the next scan.
        var tracks = media.Tracks.ToList();
        if (!tracks.Any(static track => track.Kind == BluRayTrackKind.Chapters))
        {
            var chapters = await ProbeMkvChaptersAsync(fullMkvPath, cancellationToken);
            if (chapters.Count > 0)
            {
                var nextOrder = tracks.Count > 0 ? tracks.Max(static track => track.Order) + 1 : 1;
                tracks.Add(new BluRayTrackItem(
                    "chapters",
                    nextOrder,
                    BluRayDemuxSourceSupport.MkvChaptersDemuxToken,
                    BluRayTrackKind.Chapters,
                    $"#{nextOrder:00} · Chapters",
                    $"Chapters, {chapters.Count} chapters",
                    string.Empty));
            }
        }

        if (tracks.Count == 0)
        {
            throw new InvalidOperationException(T("eac3to parsed no selectable tracks from the MKV file.", "eac3to 未从 MKV 文件解析出可选轨道。"));
        }

        var headerLine = media.Header;
        var durationText = TryExtractMkvDuration(headerLine);
        var chapterCount = TryExtractChapterCount(tracks);
        var fileName = Path.GetFileName(fullMkvPath);
        var playlist = new BluRayPlaylistItem(
            BluRayDemuxSourceSupport.SanitizeOutputStem(Path.GetFileNameWithoutExtension(fullMkvPath)),
            fileName,
            !string.IsNullOrWhiteSpace(headerLine)
                ? headerLine
                : BuildMkvFallbackSummary(durationText, tracks.Count, chapterCount),
            fullMkvPath,
            string.Empty,
            durationText,
            TryParseDuration(durationText),
            chapterCount);

        return new BluRayPlaylistScanResult(
            Backend,
            fullMkvPath,
            playlist,
            tracks.AsReadOnly(),
            $"{playlist.DisplayName} · {tracks.Count} items",
            media.Output);
    }

    private static string? DiscStamp(string discPath, string? toolStamp)
    {
        if (toolStamp is null) return null;
        try
        {
            var directory = new DirectoryInfo(discPath);
            if (!directory.Exists) return null;
            var playlists = new DirectoryInfo(Path.Combine(directory.FullName, "BDMV", "PLAYLIST"));
            var stamp = new HashCode();
            if (playlists.Exists)
            {
                stamp.Add(playlists.LastWriteTimeUtc);
                foreach (var file in playlists.EnumerateFiles("*.mpls"))
                {
                    stamp.Add(file.Name);
                    stamp.Add(file.Length);
                    stamp.Add(file.LastWriteTimeUtc);
                }
            }
            return $"{toolStamp}|{directory.FullName}|{directory.LastWriteTimeUtc.Ticks}|{stamp.ToHashCode()}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? TryBuildFileStamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists
                ? $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}"
                : null;
        }
        catch
        {
            return null;
        }
    }

    internal static List<BluRayTrackItem> ParseTracks(IReadOnlyList<string> lines)
    {
        var tracks = new List<BluRayTrackItem>();
        BluRayTrackItem? currentTrack = null;

        foreach (var line in lines)
        {
            var trackMatch = TrackLineRegex.Match(line);
            if (trackMatch.Success)
            {
                if (currentTrack is not null)
                {
                    tracks.Add(currentTrack);
                }

                var trackIndex = int.Parse(trackMatch.Groups["index"].Value, CultureInfo.InvariantCulture);
                var body = trackMatch.Groups["body"].Value.Trim();
                var language = ResolveLanguage(body);
                currentTrack = new BluRayTrackItem(
                    trackIndex.ToString(CultureInfo.InvariantCulture),
                    trackIndex,
                    trackIndex.ToString(CultureInfo.InvariantCulture),
                    ResolveTrackKind(body),
                    BuildDisplayName(trackIndex, body, language),
                    body,
                    language);
                continue;
            }

            if (currentTrack is not null && (line.StartsWith('(') || line.StartsWith('"')))
            {
                currentTrack = currentTrack with
                {
                    Detail = $"{currentTrack.Detail}{Environment.NewLine}{line}"
                };
            }
        }

        if (currentTrack is not null)
        {
            tracks.Add(currentTrack);
        }

        return tracks;
    }

    private static string TryExtractMkvDuration(string? headerLine)
    {
        if (string.IsNullOrWhiteSpace(headerLine))
        {
            return string.Empty;
        }

        var match = MkvDurationRegex.Match(headerLine);
        return match.Success ? match.Groups["duration"].Value : string.Empty;
    }

    private static int? TryExtractChapterCount(IReadOnlyList<BluRayTrackItem> tracks)
    {
        foreach (var track in tracks)
        {
            if (track.Kind != BluRayTrackKind.Chapters)
            {
                continue;
            }

            var match = ChapterTrackCountRegex.Match(track.Detail);
            if (match.Success
                && int.TryParse(match.Groups["count"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
            {
                return count;
            }
        }

        return null;
    }

    private static string BuildMkvFallbackSummary(string durationText, int trackCount, int? chapterCount)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(durationText))
        {
            parts.Add(durationText);
        }

        if (chapterCount.HasValue)
        {
            parts.Add($"{chapterCount.Value} chapters");
        }

        parts.Add($"{trackCount} tracks");
        return string.Join(" · ", parts);
    }

    private Task<ProcessCaptureResult> CaptureBluRayScanAsync(
        string eac3ToPath,
        string discPath,
        bool includeMinDuration,
        CancellationToken cancellationToken)
    {
        var startInfo = CreateStartInfo(eac3ToPath, _appPaths.LogsRootPath);
        startInfo.ArgumentList.Add(discPath);
        if (includeMinDuration)
        {
            startInfo.ArgumentList.Add("-minDuration=0");
        }

        return CaptureProcessAsync(startInfo, cancellationToken);
    }

    internal static List<string> NormalizeEac3ToOutputLines(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return [];
        }

        var segments = output.Split(["\r\n", "\n", "\r"], StringSplitOptions.RemoveEmptyEntries);
        var normalizedLines = new List<string>(segments.Length);
        foreach (var segment in segments)
        {
            var resolved = ApplyBackspaces(segment);
            var normalized = ConsoleOutputLineNormalizer.Normalize(resolved);
            if (!string.IsNullOrWhiteSpace(normalized))
            {
                normalizedLines.Add(normalized);
            }
        }

        return normalizedLines;
    }

    internal static List<BluRayPlaylistItem> ParsePlaylists(string discPath, IReadOnlyList<string> lines)
    {
        var playlists = new List<BluRayPlaylistItem>();
        for (var index = 0; index < lines.Count; index++)
        {
            var titleMatch = TitleLineRegex.Match(lines[index]);
            if (!titleMatch.Success)
            {
                continue;
            }

            var titleIndex = titleMatch.Groups["index"].Value;
            var body = titleMatch.Groups["body"].Value.Trim();
            var playlistId = ResolvePlaylistId(body);
            if (string.IsNullOrWhiteSpace(playlistId))
            {
                continue;
            }

            var durationText = TryExtractMkvDuration(body);
            int? chapterCount = null;

            for (var lookAhead = index + 1; lookAhead < lines.Count; lookAhead++)
            {
                if (TitleLineRegex.IsMatch(lines[lookAhead]))
                {
                    break;
                }

                var chapterMatch = ChapterSummaryRegex.Match(lines[lookAhead]);
                if (chapterMatch.Success
                    && int.TryParse(chapterMatch.Groups["count"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedCount))
                {
                    chapterCount = parsedCount;
                    break;
                }
            }

            var summary = BuildPlaylistSummary(durationText, chapterCount, body);
            playlists.Add(new BluRayPlaylistItem(
                playlistId,
                $"{playlistId}.mpls",
                summary,
                Path.Combine(discPath, "BDMV", "PLAYLIST", $"{playlistId}.mpls"),
                $"{titleIndex})",
                durationText,
                TryParseDuration(durationText),
                chapterCount));
        }

        return playlists;
    }

    private static string ApplyBackspaces(string value)
    {
        if (!value.Contains('\b', StringComparison.Ordinal))
        {
            return value;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (character == '\b')
            {
                if (builder.Length > 0)
                {
                    builder.Length--;
                }

                continue;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    private static string BuildPlaylistSummary(string durationText, int? chapterCount, string fallbackBody)
    {
        if (!string.IsNullOrWhiteSpace(durationText))
        {
            return chapterCount.HasValue
                ? $"{durationText} · {chapterCount.Value} chapters"
                : durationText;
        }

        return chapterCount.HasValue
            ? $"{chapterCount.Value} chapters"
            : fallbackBody;
    }

    private static string FirstEac3ToMeaningfulLine(IReadOnlyList<string> lines, string fallback)
    {
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)
                || line.Equals("Fast mode enabled", StringComparison.OrdinalIgnoreCase)
                || line.Equals("Keeping dialnorm", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("analyze:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return line;
        }

        return lines.FirstOrDefault(static line => !string.IsNullOrWhiteSpace(line)) ?? fallback;
    }

    private static string ResolvePlaylistId(string source)
    {
        var match = MplsFileRegex.Match(source);
        return match.Success ? match.Groups["id"].Value : string.Empty;
    }

    internal static BluRayTrackKind ResolveTrackKind(string body)
    {
        if (body.StartsWith("Chapters", StringComparison.OrdinalIgnoreCase))
        {
            return BluRayTrackKind.Chapters;
        }

        if (body.StartsWith("Subtitle", StringComparison.OrdinalIgnoreCase))
        {
            return BluRayTrackKind.Subtitle;
        }

        if (body.StartsWith("Video", StringComparison.OrdinalIgnoreCase))
        {
            return BluRayTrackKind.Video;
        }

        foreach (var token in VideoCodecTokens)
        {
            if (body.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return BluRayTrackKind.Video;
            }
        }

        return BluRayTrackKind.Audio;
    }

    internal static string ResolveLanguage(string body)
    {
        var parts = body.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return string.Empty;
        }

        var candidate = parts[1].Trim();
        if (candidate.Length >= 3 && candidate.StartsWith('[') && candidate.EndsWith(']'))
        {
            candidate = candidate[1..^1].Trim();
        }

        if (string.IsNullOrWhiteSpace(candidate))
        {
            return string.Empty;
        }

        if (body.StartsWith("Subtitle", StringComparison.OrdinalIgnoreCase))
        {
            return char.IsDigit(candidate[0]) ? string.Empty : candidate;
        }

        return candidate.All(static character => char.IsLetter(character) || character == '-')
            ? candidate
            : string.Empty;
    }

    private static string BuildDisplayName(int trackIndex, string body, string language)
    {
        var coreLabel = body.Split(',', 2, StringSplitOptions.TrimEntries)[0];
        return string.IsNullOrWhiteSpace(language)
            ? $"#{trackIndex:00} · {coreLabel}"
            : $"#{trackIndex:00} · {coreLabel} · {language}";
    }

    internal sealed class Eac3ToDemuxPassState
    {
        public int CurrentPass { get; private set; } = 1;

        public int TotalPasses { get; private set; } = 1;

        public string? PhaseLabel => TotalPasses > 1 ? $"Pass {CurrentPass}/{TotalPasses}" : null;

        public double? ParseProgress(string line)
        {
            var additionalMatch = AdditionalPassNeededRegex.Match(line);
            if (additionalMatch.Success
                && int.TryParse(additionalMatch.Groups["pass"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var requiredPass)
                && requiredPass > 1)
            {
                TotalPasses = Math.Max(TotalPasses, requiredPass);
            }

            var startingMatch = StartingPassRegex.Match(line);
            if (startingMatch.Success
                && int.TryParse(startingMatch.Groups["pass"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var currentPass)
                && currentPass > 1)
            {
                CurrentPass = Math.Max(CurrentPass, currentPass);
                TotalPasses = Math.Max(TotalPasses, currentPass);
            }

            var rawProgress = Eac3ToBackendAdapter.ParseProgress(line);
            if (!rawProgress.HasValue)
            {
                return null;
            }

            if (TotalPasses <= 1)
            {
                return rawProgress.Value;
            }

            var passIndex = Math.Clamp(CurrentPass - 1, 0, TotalPasses - 1);
            return ((double)passIndex + rawProgress.Value) / TotalPasses;
        }

        public string FormatSummary(string startSummary, double progress, bool hasKnownProgress)
        {
            var phase = PhaseLabel;
            if (hasKnownProgress)
            {
                return string.IsNullOrWhiteSpace(phase)
                    ? $"{startSummary} {progress * 100:0.#}%"
                    : $"{startSummary} {phase} · {progress * 100:0.#}%";
            }

            return string.IsNullOrWhiteSpace(phase)
                ? startSummary
                : $"{startSummary} {phase}";
        }
    }

    private static double? ParseProgress(string line)
    {
        var match = ProgressRegex.Match(line);
        if (!match.Success)
        {
            return null;
        }

        return double.TryParse(match.Groups["value"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? Math.Clamp(value / 100.0, 0.0, 1.0)
            : null;
    }

    private static bool IsSuccessfulTerminalLine(string line)
    {
        return line.Equals("Done.", StringComparison.OrdinalIgnoreCase);
    }

    private static BluRayDemuxRequest CreateStagedRequest(BluRayDemuxRequest request)
    {
        var stagedOutputDirectory = CreateStagedOutputDirectory(request.OutputDirectory, "bluray-demux", request.JobId);
        var stagedSelections = request.Selections
            .Select(selection => selection with
            {
                OutputPath = Path.Combine(stagedOutputDirectory, Path.GetFileName(selection.OutputPath))
            })
            .ToList();

        return request with
        {
            OutputDirectory = stagedOutputDirectory,
            OutputPrefixPath = Path.Combine(stagedOutputDirectory, Path.GetFileName(request.OutputPrefixPath)),
            Selections = stagedSelections
        };
    }

    private static void FinalizeStagedOutputDirectory(string stagedOutputDirectory, string finalOutputDirectory, bool overwrite)
    {
        try
        {
            ExecutionOutputStaging.FinalizeDirectory(stagedOutputDirectory, finalOutputDirectory, overwrite);
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException(
                $"eac3to completed but failed to finalize the output directory '{finalOutputDirectory}'. {ex.Message}",
                ex);
        }
    }

    private static TimeSpan? TryParseDuration(string value)
    {
        return TimeSpan.TryParseExact(
            value,
            ["h\\:mm\\:ss", "hh\\:mm\\:ss"],
            CultureInfo.InvariantCulture,
            out var duration)
            ? duration
            : null;
    }

    private async Task<IReadOnlyList<MkvChapterEntry>> ProbeMkvChaptersAsync(
        string fullMkvPath,
        CancellationToken cancellationToken,
        bool throwOnError = false)
    {
        var ffprobePath = await TryResolveToolPathAsync(RegisteredToolKind.Ffprobe, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(ffprobePath))
        {
            if (throwOnError)
            {
                throw new InvalidOperationException(T("No usable ffprobe was found to extract MKV chapters.", "未找到可用的 ffprobe，无法提取 MKV 章节。"));
            }

            return [];
        }

        var toolStamp = TryBuildFileStamp(ffprobePath);
        var fileStamp = TryBuildFileStamp(fullMkvPath);
        var cacheKey = toolStamp is null || fileStamp is null ? null : $"{toolStamp}|{fileStamp}";
        if (_mkvChapterCache.TryGet(cacheKey, out var cachedChapters))
            return cachedChapters;

        try
        {
            var startInfo = CreateStartInfo(ffprobePath);
            startInfo.ArgumentList.Add("-v");
            startInfo.ArgumentList.Add("error");
            startInfo.ArgumentList.Add("-show_chapters");
            startInfo.ArgumentList.Add("-of");
            startInfo.ArgumentList.Add("json");
            startInfo.ArgumentList.Add(fullMkvPath);

            var result = await ProcessProbeRunner.RunAsync(
                startInfo,
                TimeSpan.FromSeconds(30),
                T("MKV chapter probe timed out.", "MKV 章节扫描超时。"),
                cancellationToken);
            if (result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.StandardOutput))
            {
                if (throwOnError)
                {
                    throw new InvalidOperationException(MeaningfulLineHelpers.FirstMeaningfulLine(result.StandardError, T("ffprobe could not read MKV chapters.", "ffprobe 无法读取 MKV 章节。")));
                }

                return [];
            }

            var chapters = ParseFfprobeChaptersJson(result.StandardOutput);
            cancellationToken.ThrowIfCancellationRequested();
            _mkvChapterCache.Store(cacheKey, chapters);
            return chapters;
        }
        catch (Exception ex) when (!throwOnError && ex is not OperationCanceledException)
        {
            return [];
        }
    }

    private async Task<string> ExportMkvChaptersAsync(
        string sourcePath,
        IReadOnlyList<BluRayTrackSelection> chapterSelections,
        CancellationToken cancellationToken)
    {
        var chapters = await ProbeMkvChaptersAsync(sourcePath, cancellationToken, throwOnError: true);
        if (chapters.Count == 0)
        {
            throw new InvalidOperationException(T("No exportable chapters were detected in the MKV file.", "未在 MKV 文件中检测到可导出的章节。"));
        }

        var content = FormatOggChapters(chapters);
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var logLines = new List<string>(chapterSelections.Count);
        foreach (var selection in chapterSelections)
        {
            var directory = Path.GetDirectoryName(selection.OutputPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllTextAsync(selection.OutputPath, content, utf8NoBom, cancellationToken);
            logLines.Add($"Exported {chapters.Count} MKV chapters -> {Path.GetFileName(selection.OutputPath)}");
        }

        return string.Join(Environment.NewLine, logLines);
    }

    internal static IReadOnlyList<MkvChapterEntry> ParseFfprobeChaptersJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("chapters", out var chaptersElement)
            || chaptersElement.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("Missing or invalid ffprobe chapter list.");
        }

        var entries = new List<MkvChapterEntry>();
        foreach (var item in chaptersElement.EnumerateArray())
        {
            var startMs = TryReadChapterStartMilliseconds(item);
            var title = string.Empty;
            if (item.TryGetProperty("tags", out var tags)
                && tags.ValueKind == JsonValueKind.Object
                && tags.TryGetProperty("title", out var titleElement)
                && titleElement.ValueKind == JsonValueKind.String)
            {
                title = titleElement.GetString()?.Trim() ?? string.Empty;
            }

            entries.Add(new MkvChapterEntry(startMs, title));
        }

        return entries;
    }

    internal static string FormatOggChapters(IReadOnlyList<MkvChapterEntry> chapters)
    {
        var builder = new StringBuilder();
        for (var index = 0; index < chapters.Count; index++)
        {
            var number = index + 1;
            var chapter = chapters[index];
            builder.AppendLine($"CHAPTER{number:00}={FormatChapterTimecode(chapter.StartMilliseconds)}");
            builder.AppendLine($"CHAPTER{number:00}NAME={chapter.Title}");
        }

        return builder.ToString();
    }

    private static long TryReadChapterStartMilliseconds(JsonElement item)
    {
        if (item.TryGetProperty("start_time", out var startTimeElement))
        {
            var raw = startTimeElement.ValueKind == JsonValueKind.String
                ? startTimeElement.GetString()
                : startTimeElement.GetRawText();
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
                && !double.IsNaN(seconds)
                && !double.IsInfinity(seconds))
            {
                return Math.Max(0L, (long)Math.Round(seconds * 1000.0, MidpointRounding.AwayFromZero));
            }
        }

        return 0L;
    }

    private static string FormatChapterTimecode(long totalMilliseconds)
    {
        var clamped = Math.Max(0L, totalMilliseconds);
        var hours = clamped / 3_600_000;
        var minutes = (clamped % 3_600_000) / 60_000;
        var seconds = (clamped % 60_000) / 1_000;
        var milliseconds = clamped % 1_000;
        return string.Format(
            CultureInfo.InvariantCulture,
            "{0:00}:{1:00}:{2:00}.{3:000}",
            hours,
            minutes,
            seconds,
            milliseconds);
    }

    internal sealed class ScanCache<T>(int capacity, TimeSpan? lifetime = null, TimeProvider? clock = null)
    {
        private readonly TimeProvider _clock = clock ?? TimeProvider.System;
        private readonly LinkedList<string> _recency = new();
        private readonly Dictionary<string, (LinkedListNode<string> Node, long Created, T Value)> _entries =
            new(StringComparer.OrdinalIgnoreCase);

        public bool TryGet(string? key, out T value)
        {
            lock (_entries)
            {
                if (key is not null && _entries.TryGetValue(key, out var entry))
                {
                    _recency.Remove(entry.Node);
                    if (lifetime is null || _clock.GetElapsedTime(entry.Created) < lifetime)
                    {
                        _recency.AddFirst(entry.Node);
                        value = entry.Value;
                        return true;
                    }
                    _entries.Remove(key);
                }
                value = default!;
                return false;
            }
        }

        public void Store(string? key, T value)
        {
            if (key is null) return;
            lock (_entries)
            {
                if (_entries.Remove(key, out var previous))
                    _recency.Remove(previous.Node);
                if (_entries.Count == capacity)
                {
                    _entries.Remove(_recency.Last!.Value);
                    _recency.RemoveLast();
                }
                _entries.Add(key, (_recency.AddFirst(key), _clock.GetTimestamp(), value));
            }
        }
    }

    internal sealed record MkvChapterEntry(long StartMilliseconds, string Title);
}
