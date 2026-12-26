using System.Globalization;
using System.IO.Enumeration;
using System.Text.RegularExpressions;
using FlowEncode.Application;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

public sealed class DgDemuxBackendAdapter : CliBluRayDemuxBackendAdapterBase
{
    private static readonly Regex PlaylistLineRegex = new(@"^(?<id>\d{5})\.mpls\s+(?<duration>\d{1,2}:\d{2}:\d{2})\s+\[(?<chapters>\d+)\s+chapters\]$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex StreamLineRegex = new(@"^\*?\s*(?<pid>\d+):\s+(?<body>.+)$", RegexOptions.Compiled);
    private static readonly Regex ChapterLineRegex = new(@"^Chapters\s+\[(?<count>\d+)\]$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex LanguageRegex = new(@"\[(?<lang>[^\]]+)\]\s*$", RegexOptions.Compiled);
    private static readonly Regex ProgressRegex = new(@"(?<value>\d{1,3}(?:\.\d+)?)\s*%\s*$", RegexOptions.Compiled);

    private readonly IAppDiagnostics? _diagnostics;

    public DgDemuxBackendAdapter(
        IToolProbeService toolProbeService,
        IAppDiagnostics? diagnostics = null,
        IAppSettingsService? settingsService = null)
        : base(toolProbeService, settingsService)
    {
        _diagnostics = diagnostics;
    }

    public override BluRayDemuxBackend Backend => BluRayDemuxBackend.DgDemux;

    public override async Task<IReadOnlyList<BluRayPlaylistItem>> ScanDiscAsync(string discPath, CancellationToken cancellationToken = default)
    {
        if (BluRayDemuxSourceSupport.IsMkvSourcePath(discPath)
            || (!BluRayDemuxSourceSupport.IsBluRayDiscDirectory(discPath)
                && BluRayDemuxSourceSupport.FindMkvFilesInDirectory(discPath).Count > 0))
        {
            throw new InvalidOperationException(T(
                "DGDemux supports Blu-ray folders only and does not read MKV files. Switch the backend to eac3to.",
                "DGDemux 仅支持蓝光目录，不支持 MKV 文件。请切换为 eac3to 后端。"));
        }

        var dgDemuxPath = await ResolveToolPathAsync(RegisteredToolKind.DgDemux, cancellationToken);
        var startInfo = CreateStartInfo(dgDemuxPath);
        startInfo.ArgumentList.Add("-d");
        startInfo.ArgumentList.Add(discPath);

        var capture = await CaptureProcessAsync(startInfo, cancellationToken);
        if (capture.ExitCode != 0)
        {
            throw new InvalidOperationException(MeaningfulLineHelpers.FirstMeaningfulLine(capture.Output, T("DGDemux could not read the Blu-ray folder.", "DGDemux 无法读取蓝光目录。")));
        }

        var playlists = capture.Output
            .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(ParsePlaylist)
            .Where(static item => item is not null)
            .Select(static item => item!)
            .ToList();

        if (playlists.Count == 0)
        {
            throw new InvalidOperationException(T("DGDemux returned no usable playlists.", "DGDemux 未返回可用播放列表。"));
        }

        return playlists;

        BluRayPlaylistItem? ParsePlaylist(string line)
        {
            var match = PlaylistLineRegex.Match(line);
            if (!match.Success)
            {
                return null;
            }

            var id = match.Groups["id"].Value;
            var durationText = match.Groups["duration"].Value;
            var chapterCount = int.TryParse(match.Groups["chapters"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedChapterCount)
                ? parsedChapterCount
                : (int?)null;

            return new BluRayPlaylistItem(
                id,
                $"{id}.mpls",
                chapterCount.HasValue ? $"{durationText} · {chapterCount.Value} chapters" : durationText,
                Path.Combine(discPath, "BDMV", "PLAYLIST", $"{id}.mpls"),
                Path.Combine(discPath, "BDMV", "PLAYLIST", $"{id}.mpls"),
                durationText,
                TryParseDuration(durationText),
                chapterCount);
        }
    }

    public override async Task<BluRayPlaylistScanResult> ScanPlaylistAsync(string discPath, BluRayPlaylistItem playlist, CancellationToken cancellationToken = default)
    {
        if (BluRayDemuxSourceSupport.IsMkvSourcePath(discPath) || BluRayDemuxSourceSupport.IsMkvSourcePath(playlist.SourcePath))
        {
            throw new InvalidOperationException(T(
                "DGDemux supports Blu-ray folders only and does not read MKV files. Switch the backend to eac3to.",
                "DGDemux 仅支持蓝光目录，不支持 MKV 文件。请切换为 eac3to 后端。"));
        }

        var dgDemuxPath = await ResolveToolPathAsync(RegisteredToolKind.DgDemux, cancellationToken);
        var startInfo = CreateStartInfo(dgDemuxPath);
        startInfo.ArgumentList.Add("-i");
        startInfo.ArgumentList.Add(playlist.SourcePath);

        var capture = await CaptureProcessAsync(startInfo, cancellationToken);
        if (capture.ExitCode != 0)
        {
            throw new InvalidOperationException(MeaningfulLineHelpers.FirstMeaningfulLine(capture.Output, T("DGDemux could not read the playlist.", "DGDemux 无法读取播放列表。")));
        }

        var lines = capture.Output
            .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        var streamSectionReached = false;
        var fileSectionReached = false;
        var fileCount = 0;
        var trackItems = new List<BluRayTrackItem>();
        var order = 1;

        foreach (var line in lines)
        {
            if (line.Equals("Files:", StringComparison.OrdinalIgnoreCase))
            {
                fileSectionReached = true;
                streamSectionReached = false;
                continue;
            }

            if (line.Equals("Streams:", StringComparison.OrdinalIgnoreCase))
            {
                streamSectionReached = true;
                fileSectionReached = false;
                continue;
            }

            if (fileSectionReached && line.EndsWith(".m2ts", StringComparison.OrdinalIgnoreCase))
            {
                fileCount++;
                continue;
            }

            if (!streamSectionReached)
            {
                continue;
            }

            var chapterMatch = ChapterLineRegex.Match(line);
            if (chapterMatch.Success)
            {
                var count = int.TryParse(chapterMatch.Groups["count"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedCount)
                    ? parsedCount
                    : 0;

                trackItems.Add(new BluRayTrackItem(
                    "chapters",
                    order++,
                    "Chapters",
                    BluRayTrackKind.Chapters,
                    $"Chapters · {count}",
                    line,
                    string.Empty));

                continue;
            }

            var streamMatch = StreamLineRegex.Match(line);
            if (!streamMatch.Success)
            {
                continue;
            }

            var pid = streamMatch.Groups["pid"].Value;
            var body = streamMatch.Groups["body"].Value.Trim();
            var language = string.Empty;

            var languageMatch = LanguageRegex.Match(body);
            if (languageMatch.Success)
            {
                language = languageMatch.Groups["lang"].Value.Trim();
                body = body[..languageMatch.Index].TrimEnd();
            }

            var kind = ResolveTrackKind(body);
            trackItems.Add(new BluRayTrackItem(
                pid,
                order++,
                pid,
                kind,
                BuildDisplayName(pid, kind, body, language),
                string.IsNullOrWhiteSpace(language) ? body : $"{body} [{language}]",
                language));
        }

        if (trackItems.Count == 0)
        {
            throw new InvalidOperationException(T("DGDemux parsed no selectable tracks.", "DGDemux 未解析出可选轨道。"));
        }

        return new BluRayPlaylistScanResult(
            Backend,
            discPath,
            playlist,
            trackItems,
            fileCount > 0
                ? $"{playlist.DisplayName} · {fileCount} m2ts · {trackItems.Count} items"
                : $"{playlist.DisplayName} · {trackItems.Count} items",
            capture.Output);
    }

    public override async Task<BluRayDemuxResult> RunAsync(
        BluRayDemuxRequest request,
        IProgress<BluRayDemuxProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ValidateInput(request);
        var stagedRequest = CreateStagedRequest(request);
        var dgDemuxPath = await ResolveToolPathAsync(RegisteredToolKind.DgDemux, cancellationToken);
        ExecutionOutputStaging.EnsureFreshDirectory(stagedRequest.OutputDirectory);

        var startInfo = CreateStartInfo(dgDemuxPath);
        startInfo.ArgumentList.Add("-i");
        startInfo.ArgumentList.Add(stagedRequest.Playlist.SourcePath);
        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add(stagedRequest.OutputPrefixPath);
        startInfo.ArgumentList.Add("-demux");
        startInfo.ArgumentList.Add(string.Join(',', stagedRequest.Selections.Select(static selection => selection.Track.DemuxToken)));

        var preserveStagedOutput = false;
        try
        {
            var result = await RunProcessAsync(
                request,
                BuildDisplayCommand(request),
                startInfo,
                ParseProgress,
                IsSuccessfulTerminalLine,
                T("DGDemux demuxing", "DGDemux 解复用中"),
                T("DGDemux demux completed", "DGDemux 解复用完成"),
                T("DGDemux demux cancelled", "DGDemux 解复用已取消"),
                T("DGDemux demux failed", "DGDemux 解复用失败"),
                progress,
                cancellationToken);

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
        var selectionToken = string.Join(',', request.Selections.Select(static selection => selection.Track.DemuxToken));
        return $"DGDemux.exe -i {Quote(request.Playlist.SourcePath)} -o {Quote(request.OutputPrefixPath)} -demux {selectionToken}";
    }

    protected override BluRayTrackSelection? FindMissingTrackOutput(BluRayDemuxRequest request, IReadOnlyList<string> outputNames)
    {
        var outputPrefix = Path.GetFileName(request.OutputPrefixPath);
        var selections = request.Selections.DistinctBy(selection => selection.Track.DemuxToken, StringComparer.OrdinalIgnoreCase).ToArray();
        var hasPidOutputs = outputNames.Any(name => name.StartsWith(outputPrefix + " PID ", StringComparison.OrdinalIgnoreCase));
        // Legacy untagged output can only be attributed when there is one media track and one media file.
        var hasUnambiguousLegacyOutput = !hasPidOutputs
            && selections.Count(selection => selection.Track.Kind != BluRayTrackKind.Chapters) == 1
            && outputNames.Count(name => name.StartsWith(outputPrefix + ".", StringComparison.OrdinalIgnoreCase)
                && IsMediaOutput(name)) == 1;

        foreach (var selection in selections)
        {
            var patterns = BluRayDemuxSourceSupport.ResolveDgDemuxTrackOutputPatterns(outputPrefix, selection.Track);
            if (outputNames.Any(name => (selection.Track.Kind == BluRayTrackKind.Chapters || IsMediaOutput(name))
                && patterns.Any(pattern => FileSystemName.MatchesSimpleExpression(pattern, name, ignoreCase: true))))
                continue;

            if (selection.Track.Kind == BluRayTrackKind.Chapters || !hasUnambiguousLegacyOutput)
                return selection;
        }

        return null;
    }

    private static bool IsMediaOutput(string name) => Path.GetExtension(name).ToLowerInvariant() is not (".txt" or ".lwi");

    private static BluRayTrackKind ResolveTrackKind(string body)
    {
        if (body.StartsWith("Video", StringComparison.OrdinalIgnoreCase))
        {
            return BluRayTrackKind.Video;
        }

        if (body.Contains("subtitle", StringComparison.OrdinalIgnoreCase))
        {
            return BluRayTrackKind.Subtitle;
        }

        return body.Contains("AC3", StringComparison.OrdinalIgnoreCase)
            || body.Contains("DTS", StringComparison.OrdinalIgnoreCase)
            || body.Contains("TrueHD", StringComparison.OrdinalIgnoreCase)
            || body.Contains("PCM", StringComparison.OrdinalIgnoreCase)
            || body.Contains("Audio", StringComparison.OrdinalIgnoreCase)
                ? BluRayTrackKind.Audio
                : BluRayTrackKind.Other;
    }

    private static string BuildDisplayName(string pid, BluRayTrackKind kind, string body, string language)
    {
        return kind switch
        {
            BluRayTrackKind.Video => $"{pid} · {body}",
            BluRayTrackKind.Subtitle when !string.IsNullOrWhiteSpace(language) => $"{pid} · {body} · {language}",
            BluRayTrackKind.Audio when !string.IsNullOrWhiteSpace(language) => $"{pid} · {body} · {language}",
            _ => $"{pid} · {body}"
        };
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
        return line.Equals("Done!", StringComparison.OrdinalIgnoreCase);
    }

    private static BluRayDemuxRequest CreateStagedRequest(BluRayDemuxRequest request)
    {
        var stagedOutputDirectory = CreateStagedOutputDirectory(request.OutputDirectory, "bluray-demux", request.JobId);
        return request with
        {
            OutputDirectory = stagedOutputDirectory,
            OutputPrefixPath = Path.Combine(stagedOutputDirectory, Path.GetFileName(request.OutputPrefixPath))
        };
    }

    private void FinalizeStagedOutputDirectory(string stagedOutputDirectory, string finalOutputDirectory, bool overwrite)
    {
        try
        {
            ExecutionOutputStaging.FinalizeDirectory(stagedOutputDirectory, finalOutputDirectory, overwrite, _diagnostics);
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException(
                $"DGDemux completed but failed to finalize the output directory '{finalOutputDirectory}'. {ex.Message}",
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

}
