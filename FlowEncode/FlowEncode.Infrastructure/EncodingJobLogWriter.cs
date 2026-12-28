using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

internal sealed class EncodingJobLogWriter
{
    private const int MaxVisibleLogLength = 200_000;
    private const int RetainedVisibleLogLength = 120_000;
    private const string VisibleLogTruncationMarker = "[Log truncated; only latest output is kept]";

    private readonly LocalAppPaths _appPaths;
    private readonly Action<string> _writeDiagnostic;

    public EncodingJobLogWriter(LocalAppPaths appPaths, Action<string> writeDiagnostic)
    {
        _appPaths = appPaths;
        _writeDiagnostic = writeDiagnostic;
    }

    internal async Task<string> WriteSidecarLogAsync(
        EncodingJobRequest request,
        string displayCommand,
        EncodingJobState state,
        int exitCode,
        string rawLogPath)
    {
        var primaryLogPath = GetAvailableLogPath(request);
        var primaryError = await TryWriteSidecarLogAsync(primaryLogPath, request, displayCommand, state, exitCode, rawLogPath);
        if (primaryError is null)
        {
            return primaryLogPath;
        }

        var fallbackLogPath = GetFallbackLogPath(request);
        var fallbackError = await TryWriteSidecarLogAsync(fallbackLogPath, request, displayCommand, state, exitCode, rawLogPath);
        if (fallbackError is null)
        {
            _writeDiagnostic(
                $"Encoding job {request.JobId}: primary sidecar log write failed for '{primaryLogPath}', "
                + $"fallback saved to '{fallbackLogPath}'. {primaryError.GetType().Name}: {primaryError.Message}");
            return fallbackLogPath;
        }

        _writeDiagnostic(
            $"Encoding job {request.JobId}: failed to write sidecar log. "
            + $"Primary='{primaryLogPath}' ({primaryError.GetType().Name}: {primaryError.Message}); "
            + $"Fallback='{fallbackLogPath}' ({fallbackError.GetType().Name}: {fallbackError.Message}); "
            + $"RawLog='{rawLogPath}'.");
        return string.Empty;
    }

    internal async Task<string> WriteAutoCompressionSidecarLogAsync(
        AutoCompressionRequest request,
        AutoCompressionResult result,
        string? probesLogPath)
    {
        var primaryLogPath = GetAvailableAutoCompressionLogPath(request);
        var primaryError = await TryWriteAutoCompressionSidecarLogAsync(primaryLogPath, request, result, probesLogPath);
        if (primaryError is null)
        {
            return primaryLogPath;
        }

        var fallbackLogPath = GetFallbackAutoCompressionLogPath(request);
        var fallbackError = await TryWriteAutoCompressionSidecarLogAsync(fallbackLogPath, request, result, probesLogPath);
        if (fallbackError is null)
        {
            _writeDiagnostic(
                $"Auto compression job {request.JobId}: primary sidecar log write failed for '{primaryLogPath}', "
                + $"fallback saved to '{fallbackLogPath}'. {primaryError.GetType().Name}: {primaryError.Message}");
            return fallbackLogPath;
        }

        _writeDiagnostic(
            $"Auto compression job {request.JobId}: failed to write sidecar log. "
            + $"Primary='{primaryLogPath}' ({primaryError.GetType().Name}: {primaryError.Message}); "
            + $"Fallback='{fallbackLogPath}' ({fallbackError.GetType().Name}: {fallbackError.Message}).");
        return string.Empty;
    }

    internal static StreamWriter CreateRawLogWriter(string path)
    {
        var stream = File.Open(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        return new StreamWriter(stream, Encoding.UTF8);
    }

    internal static string LastMeaningfulLine(string log)
    {
        return log
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(static line => !string.IsNullOrWhiteSpace(line))
            ?? string.Empty;
    }

    internal static void AppendStageHeader(EncodingExecutionStep step, StreamWriter rawLogWriter, StringBuilder visibleLogBuilder)
    {
        if (step.StageCount <= 1)
        {
            return;
        }

        AppendLogLine(rawLogWriter, $"--- PASS {step.StageIndex}/{step.StageCount} ---");
        AppendLogLine(rawLogWriter, step.DisplayCommand);
        AppendLogLine(visibleLogBuilder, $"--- PASS {step.StageIndex}/{step.StageCount} ---");
        AppendLogLine(visibleLogBuilder, step.DisplayCommand);
    }

    internal static void TrimVisibleLogIfNeeded(StringBuilder builder)
    {
        if (builder.Length <= MaxVisibleLogLength)
        {
            return;
        }

        var removeCount = Math.Max(0, builder.Length - RetainedVisibleLogLength);
        if (removeCount > 0)
        {
            builder.Remove(0, removeCount);
        }

        var firstLineBreak = IndexOfLineBreak(builder);
        if (firstLineBreak >= 0 && firstLineBreak + 1 < builder.Length)
        {
            builder.Remove(0, firstLineBreak + 1);
        }

        if (!StartsWith(builder, VisibleLogTruncationMarker))
        {
            builder.Insert(0, $"{VisibleLogTruncationMarker}{Environment.NewLine}");
        }
    }

    internal static string TrimVisibleLogForTesting(string text)
    {
        var builder = new StringBuilder(text);
        TrimVisibleLogIfNeeded(builder);
        return builder.ToString();
    }

    private static async Task<Exception?> TryWriteSidecarLogAsync(
        string logPath,
        EncodingJobRequest request,
        string displayCommand,
        EncodingJobState state,
        int exitCode,
        string rawLogPath)
    {
        try
        {
            var directory = Path.GetDirectoryName(logPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await using var stream = File.Open(logPath, FileMode.Create, FileAccess.Write, FileShare.None);
            await using var writer = new StreamWriter(stream, Encoding.UTF8);
            await writer.WriteLineAsync($"JobId: {request.JobId}");
            await writer.WriteLineAsync($"Encoder: {request.Profile.Kind.ToDisplayName()}");
            await writer.WriteLineAsync($"State: {state}");
            await writer.WriteLineAsync($"ExitCode: {exitCode}");
            await writer.WriteLineAsync($"Source: {request.SourcePath}");
            await writer.WriteLineAsync($"Output: {request.OutputPath}");
            await writer.WriteLineAsync($"Timestamp: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
            await writer.WriteLineAsync();
            await writer.WriteLineAsync("--- COMMAND ---");
            await writer.WriteLineAsync(displayCommand);
            await writer.WriteLineAsync();
            await writer.WriteLineAsync("--- LOG ---");

            if (File.Exists(rawLogPath))
            {
                await writer.FlushAsync();
                using var reader = File.OpenText(rawLogPath);
                await reader.BaseStream.CopyToAsync(stream);
            }

            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private static void AppendLogLine(StreamWriter writer, string line)
    {
        writer.WriteLine(line);
        writer.WriteLine();
    }

    private static void AppendLogLine(StringBuilder builder, string line)
    {
        if (builder.Length > 0)
        {
            builder.AppendLine();
        }

        builder.AppendLine(line);
        TrimVisibleLogIfNeeded(builder);
    }

    private static string GetAvailableLogPath(EncodingJobRequest request)
    {
        var outputPath = request.OutputPath;
        var directory = Path.GetDirectoryName(outputPath) ?? Environment.CurrentDirectory;
        var baseName = Path.GetFileNameWithoutExtension(outputPath);
        var suffix = BuildLogFileSuffix(request.Profile);
        var extension = ".log";
        var candidate = Path.Combine(directory, $"{baseName}{suffix}{extension}");

        if (!File.Exists(candidate))
        {
            return candidate;
        }

        for (var index = 0; index < 10000; index++)
        {
            var timestampSuffix = index == 0
                ? $"_{DateTime.Now:yyyyMMdd_HHmmss}"
                : $"_{DateTime.Now:yyyyMMdd_HHmmss}_{index + 1}";
            candidate = Path.Combine(directory, $"{baseName}{suffix}{timestampSuffix}{extension}");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }

        return Path.Combine(directory, $"{baseName}{suffix}_{Guid.NewGuid():N}{extension}");
    }

    private string GetFallbackLogPath(EncodingJobRequest request)
    {
        var baseName = Path.GetFileNameWithoutExtension(request.OutputPath);
        var prefix = string.IsNullOrWhiteSpace(baseName)
            ? request.JobId.ToString("N")
            : SanitizeFileName(baseName);
        var suffix = BuildLogFileSuffix(request.Profile);
        var candidate = Path.Combine(_appPaths.LogsRootPath, $"{prefix}{suffix}.log");

        if (!File.Exists(candidate))
        {
            return candidate;
        }

        for (var index = 0; index < 10000; index++)
        {
            var timestampSuffix = index == 0
                ? $"_{DateTime.Now:yyyyMMdd_HHmmss}"
                : $"_{DateTime.Now:yyyyMMdd_HHmmss}_{index + 1}";
            candidate = Path.Combine(_appPaths.LogsRootPath, $"{prefix}{suffix}{timestampSuffix}.log");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }

        return Path.Combine(_appPaths.LogsRootPath, $"{prefix}{suffix}_{Guid.NewGuid():N}.log");
    }

    private static async Task<Exception?> TryWriteAutoCompressionSidecarLogAsync(
        string logPath,
        AutoCompressionRequest request,
        AutoCompressionResult result,
        string? probesLogPath)
    {
        try
        {
            var directory = Path.GetDirectoryName(logPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await using var stream = File.Open(logPath, FileMode.Create, FileAccess.Write, FileShare.None);
            await using var writer = new StreamWriter(stream, Encoding.UTF8);
            await writer.WriteLineAsync($"JobId: {request.JobId}");
            await writer.WriteLineAsync("Backend: Av1an");
            await writer.WriteLineAsync($"Encoder: {request.EncoderKind.ToDisplayName()}");
            await writer.WriteLineAsync($"Metric: {request.Metric}");
            await writer.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"TargetQuality: {request.TargetQuality:0.##}"));
            await writer.WriteLineAsync($"State: {result.State}");
            await writer.WriteLineAsync($"ExitCode: {result.ExitCode}");
            await writer.WriteLineAsync($"Source: {request.SourcePath}");
            await writer.WriteLineAsync($"Output: {request.OutputPath}");
            await writer.WriteLineAsync($"Timestamp: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
            await writer.WriteLineAsync();
            await writer.WriteLineAsync("--- COMMAND ---");
            await writer.WriteLineAsync(result.DisplayCommand);
            if (!string.IsNullOrWhiteSpace(result.ProbeSummary))
            {
                await writer.WriteLineAsync();
                await writer.WriteLineAsync("--- PROBE SUMMARY ---");
                await writer.WriteLineAsync(result.ProbeSummary);
            }

            await writer.WriteLineAsync();
            await writer.WriteLineAsync("--- LOG ---");
            if (!string.IsNullOrWhiteSpace(result.Log))
            {
                await writer.WriteLineAsync(result.Log);
            }

            if (!string.IsNullOrWhiteSpace(probesLogPath) && File.Exists(probesLogPath))
            {
                try
                {
                    var cleanedLines = SanitizeAv1anProbesLog(File.ReadLines(probesLogPath)).ToList();
                    if (cleanedLines.Count > 0)
                    {
                        await writer.WriteLineAsync();
                        foreach (var line in cleanedLines)
                        {
                            await writer.WriteLineAsync(line);
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    await writer.WriteLineAsync();
                    await writer.WriteLineAsync($"[Av1an probes log unavailable: {ex.Message}]");
                }
            }

            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    private static string GetAvailableAutoCompressionLogPath(AutoCompressionRequest request)
    {
        var outputPath = request.OutputPath;
        var directory = Path.GetDirectoryName(outputPath) ?? Environment.CurrentDirectory;
        var baseName = Path.GetFileNameWithoutExtension(outputPath);
        var suffix = BuildAutoCompressionLogSuffix(request);
        const string extension = ".log";
        var candidate = Path.Combine(directory, $"{baseName}{suffix}{extension}");
        if (!File.Exists(candidate))
        {
            return candidate;
        }

        for (var index = 0; index < 10000; index++)
        {
            var timestampSuffix = index == 0
                ? $"_{DateTime.Now:yyyyMMdd_HHmmss}"
                : $"_{DateTime.Now:yyyyMMdd_HHmmss}_{index + 1}";
            candidate = Path.Combine(directory, $"{baseName}{suffix}{timestampSuffix}{extension}");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }

        return Path.Combine(directory, $"{baseName}{suffix}_{Guid.NewGuid():N}{extension}");
    }

    private string GetFallbackAutoCompressionLogPath(AutoCompressionRequest request)
    {
        var baseName = Path.GetFileNameWithoutExtension(request.OutputPath);
        var prefix = string.IsNullOrWhiteSpace(baseName)
            ? request.JobId.ToString("N")
            : SanitizeFileName(baseName);
        var suffix = BuildAutoCompressionLogSuffix(request);
        var candidate = Path.Combine(_appPaths.LogsRootPath, $"{prefix}{suffix}.log");
        if (!File.Exists(candidate))
        {
            return candidate;
        }

        for (var index = 0; index < 10000; index++)
        {
            var timestampSuffix = index == 0
                ? $"_{DateTime.Now:yyyyMMdd_HHmmss}"
                : $"_{DateTime.Now:yyyyMMdd_HHmmss}_{index + 1}";
            candidate = Path.Combine(_appPaths.LogsRootPath, $"{prefix}{suffix}{timestampSuffix}.log");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }

        return Path.Combine(_appPaths.LogsRootPath, $"{prefix}{suffix}_{Guid.NewGuid():N}.log");
    }

    private static string BuildAutoCompressionLogSuffix(AutoCompressionRequest request)
    {
        var encoderToken = request.EncoderKind.ToShortName();
        var metricToken = request.Metric.ToString().ToLowerInvariant();
        var targetToken = FormatFileTokenNumber(request.TargetQuality);
        return $"_av1an_{encoderToken}_{metricToken}{targetToken}";
    }

    private const int CompactProbeDetailChunkThreshold = 60;

    private static readonly Regex TracingHeaderRegex = new(
        @"^(?<ts>\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?Z)?\s*(?<level>ERROR|WARN|INFO|DEBUG|TRACE)\s+(?<rest>.+)$",
        RegexOptions.Compiled | RegexOptions.NonBacktracking);

    private static readonly Regex ChunkTargetHeaderRegex = new(
        @"chunk\s+(?<id>\d+):\s+Target=(?<min>-?[\d.]+)-(?<max>-?[\d.]+),\s+Metric=(?<metric>[^,]+),\s+P-Rate=(?<prate>\d+),\s+(?<frames>\d+)\s+frames",
        RegexOptions.Compiled | RegexOptions.NonBacktracking);

    private static readonly Regex ChunkFinalRegex = new(
        @"Final Q=(?<q>-?[\d.]+),\s+Final Score=(?<score>-?[\d.]+)",
        RegexOptions.Compiled | RegexOptions.NonBacktracking);

    private static readonly Regex ChunkFinishedRegex = new(
        @"finished chunk\s+(?<id>\d+):\s+(?<frames>\d+)\s+frames,\s+(?<fps>[\d.]+)\s+fps,\s+took\s+(?<elapsed>[\d.]+)s",
        RegexOptions.Compiled | RegexOptions.NonBacktracking);

    private static readonly Regex ProbeTupleRegex = new(
        @"\((?<q>-?[\d.]+),\s*(?<score>-?[\d.]+)\)",
        RegexOptions.Compiled | RegexOptions.NonBacktracking);

    private sealed class Av1anChunkSummaryRecord
    {
        public int Id { get; init; }
        public int Frames { get; set; }
        public double? FinalQ { get; set; }
        public double? FinalScore { get; set; }
        public double? TargetMin { get; set; }
        public double? TargetMax { get; set; }
        public string? Metric { get; set; }
        public int ProbeCount { get; set; }
        public string? ProbesRaw { get; set; }
        public string? ProbesNote { get; set; }
        public double? Fps { get; set; }
        public double? ElapsedSeconds { get; set; }

        public bool IsMissedTarget()
        {
            if (!FinalScore.HasValue || !TargetMin.HasValue || !TargetMax.HasValue)
            {
                return false;
            }

            var lowerIsBetter = Metric is not null
                && Metric.Contains("butteraugli", StringComparison.OrdinalIgnoreCase);
            return lowerIsBetter
                ? FinalScore.Value > TargetMax.Value
                : FinalScore.Value < TargetMin.Value;
        }
    }

    internal static IEnumerable<string> SanitizeAv1anProbesLog(IEnumerable<string> rawLines)
    {
        string? inputInfo = null;
        string? scenesInfo = null;
        string? queueInfo = null;
        string? paramsInfo = null;
        string? targetRange = null;
        string? metricName = null;
        var chunks = new SortedDictionary<int, Av1anChunkSummaryRecord>();
        var events = new List<string>();
        var seenEvents = new HashSet<string>(StringComparer.Ordinal);
        Av1anChunkSummaryRecord? activeProbeChunk = null;

        void AddEvent(string line)
        {
            if (seenEvents.Add(line))
            {
                events.Add(line);
            }
        }

        foreach (var rawLine in rawLines)
        {
            if (string.IsNullOrWhiteSpace(rawLine))
            {
                continue;
            }

            var cleaned = StripAllTracingSpanContexts(rawLine).TrimEnd();
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                continue;
            }

            // Continuation lines emitted immediately after a target_quality chunk header
            var trimmed = cleaned.Trim();
            if (trimmed.StartsWith("TQ-Probes:", StringComparison.Ordinal))
            {
                if (activeProbeChunk is not null)
                {
                    var probeBody = trimmed["TQ-Probes:".Length..].Trim();
                    var closeBracket = probeBody.IndexOf(']');
                    if (closeBracket >= 0)
                    {
                        var tuples = probeBody[..(closeBracket + 1)].Replace(", ", ",", StringComparison.Ordinal);
                        activeProbeChunk.ProbesRaw = tuples;
                        activeProbeChunk.ProbeCount = ProbeTupleRegex.Matches(tuples).Count;
                        var trailingNote = probeBody[(closeBracket + 1)..].Trim();
                        if (!string.IsNullOrEmpty(trailingNote))
                        {
                            activeProbeChunk.ProbesNote = trailingNote;
                        }
                    }
                    else
                    {
                        activeProbeChunk.ProbesRaw = probeBody;
                    }
                }

                continue;
            }

            var finalMatch = ChunkFinalRegex.Match(trimmed);
            if (finalMatch.Success && trimmed.StartsWith("Final Q=", StringComparison.Ordinal))
            {
                if (activeProbeChunk is not null
                    && double.TryParse(finalMatch.Groups["q"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var q)
                    && double.TryParse(finalMatch.Groups["score"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var score))
                {
                    activeProbeChunk.FinalQ = q;
                    activeProbeChunk.FinalScore = score;
                }

                activeProbeChunk = null;
                continue;
            }

            // Multiline continuation lines under "INFO av1an_core::context:" (Queue / Params)
            if (trimmed.StartsWith("Queue ", StringComparison.Ordinal) && trimmed.Contains("Workers ", StringComparison.Ordinal))
            {
                queueInfo = trimmed;
                continue;
            }

            if (trimmed.StartsWith("Params:", StringComparison.Ordinal))
            {
                paramsInfo = trimmed["Params:".Length..].Trim();
                continue;
            }

            // Drop harmless VapourSynth temp-snapshot CWD warning and internal temporary directory chatter
            if (cleaned.Contains("Target Quality with VapourSynth script file input not in current working directory", StringComparison.OrdinalIgnoreCase)
                || cleaned.Contains("av1an_core::context: temporary directory:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var headerMatch = TracingHeaderRegex.Match(cleaned);
            if (!headerMatch.Success)
            {
                activeProbeChunk = null;
                continue;
            }

            var level = headerMatch.Groups["level"].Value;
            var message = StripModulePrefix(headerMatch.Groups["rest"].Value);

            if (string.IsNullOrWhiteSpace(message))
            {
                continue;
            }

            // Capture high-value run metadata once
            if (message.StartsWith("Input:", StringComparison.Ordinal))
            {
                inputInfo = message["Input:".Length..].Trim();
                continue;
            }

            if (message.StartsWith("scenecut:", StringComparison.Ordinal))
            {
                scenesInfo = message["scenecut:".Length..].Trim();
                continue;
            }

            // Target quality chunk header
            var tqMatch = ChunkTargetHeaderRegex.Match(message);
            if (tqMatch.Success && int.TryParse(tqMatch.Groups["id"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tqId))
            {
                if (!chunks.TryGetValue(tqId, out var rec))
                {
                    rec = new Av1anChunkSummaryRecord { Id = tqId };
                    chunks[tqId] = rec;
                }

                if (int.TryParse(tqMatch.Groups["frames"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tqFrames))
                {
                    rec.Frames = tqFrames;
                }

                if (double.TryParse(tqMatch.Groups["min"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var min)
                    && double.TryParse(tqMatch.Groups["max"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var max))
                {
                    rec.TargetMin = min;
                    rec.TargetMax = max;
                    targetRange ??= $"{tqMatch.Groups["min"].Value}-{tqMatch.Groups["max"].Value}";
                }

                rec.Metric = tqMatch.Groups["metric"].Value.Trim();
                metricName ??= rec.Metric;
                activeProbeChunk = rec;
                continue;
            }

            activeProbeChunk = null;

            // Drop pure start-of-chunk noise (finished chunk already carries frames/fps/duration)
            if (message.StartsWith("started chunk ", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Finished chunk telemetry
            var finMatch = ChunkFinishedRegex.Match(message);
            if (finMatch.Success && int.TryParse(finMatch.Groups["id"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var finId))
            {
                if (!chunks.TryGetValue(finId, out var rec))
                {
                    rec = new Av1anChunkSummaryRecord { Id = finId };
                    chunks[finId] = rec;
                }

                if (rec.Frames <= 0
                    && int.TryParse(finMatch.Groups["frames"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var finFrames))
                {
                    rec.Frames = finFrames;
                }

                if (double.TryParse(finMatch.Groups["fps"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var fps))
                {
                    rec.Fps = fps;
                }

                if (double.TryParse(finMatch.Groups["elapsed"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var elapsed))
                {
                    rec.ElapsedSeconds = elapsed;
                }

                continue;
            }

            // Always preserve WARN / ERROR lines (with spans already stripped)
            if (level is "WARN" or "ERROR")
            {
                AddEvent($"[{level}] {message}");
                continue;
            }

            // Preserve notable global milestones (e.g. concatenation / FPS forcing), drop other DEBUG/TRACE spam
            if (level == "INFO"
                || message.Contains("concatenating", StringComparison.OrdinalIgnoreCase)
                || message.Contains("Forcing output FPS", StringComparison.OrdinalIgnoreCase))
            {
                AddEvent(message);
            }
        }

        var output = new List<string>();
        var hasSummaryHeader = inputInfo is not null || scenesInfo is not null || queueInfo is not null || paramsInfo is not null || chunks.Count > 0;
        if (hasSummaryHeader)
        {
            output.Add("--- AV1AN SUMMARY ---");
            if (inputInfo is not null) output.Add($"Input: {inputInfo}");
            if (scenesInfo is not null) output.Add($"Scenes: {scenesInfo}");
            if (queueInfo is not null) output.Add($"Queue: {queueInfo}");
            if (paramsInfo is not null) output.Add($"Params: {paramsInfo}");

            if (chunks.Count > 0)
            {
                var totalFrames = chunks.Values.Sum(c => c.Frames);
                var missedCount = chunks.Values.Count(c => c.IsMissedTarget());
                var chunkStats = new StringBuilder();
                chunkStats.Append(CultureInfo.InvariantCulture, $"Chunks: {chunks.Count}");
                if (totalFrames > 0)
                {
                    chunkStats.Append(CultureInfo.InvariantCulture, $" ({totalFrames} frames)");
                }

                if (targetRange is not null)
                {
                    chunkStats.Append(metricName is not null
                        ? $" | Target: {targetRange} ({metricName})"
                        : $" | Target: {targetRange}");
                    chunkStats.Append(CultureInfo.InvariantCulture, $" | Missed: {missedCount}");
                }

                output.Add(chunkStats.ToString());

                var qValues = chunks.Values.Where(c => c.FinalQ.HasValue).Select(c => c.FinalQ!.Value).ToList();
                var scoreValues = chunks.Values.Where(c => c.FinalScore.HasValue).Select(c => c.FinalScore!.Value).ToList();
                var fpsValues = chunks.Values.Where(c => c.Fps.HasValue).Select(c => c.Fps!.Value).ToList();

                var metricsParts = new List<string>();
                if (qValues.Count > 0)
                {
                    metricsParts.Add(string.Create(
                        CultureInfo.InvariantCulture,
                        $"Q: avg {qValues.Average():0.##} (min {qValues.Min():0.##}, max {qValues.Max():0.##})"));
                }

                if (scoreValues.Count > 0)
                {
                    metricsParts.Add(string.Create(
                        CultureInfo.InvariantCulture,
                        $"Score: avg {scoreValues.Average():0.##} (min {scoreValues.Min():0.##}, max {scoreValues.Max():0.##})"));
                }

                if (fpsValues.Count > 0)
                {
                    metricsParts.Add(string.Create(
                        CultureInfo.InvariantCulture,
                        $"Avg chunk speed: {fpsValues.Average():0.##} fps"));
                }

                if (metricsParts.Count > 0)
                {
                    output.Add(string.Join(" | ", metricsParts));
                }
            }
        }

        if (events.Count > 0)
        {
            if (output.Count > 0) output.Add(string.Empty);
            output.Add("--- AV1AN EVENTS ---");
            output.AddRange(events);
        }

        if (chunks.Count > 0)
        {
            if (output.Count > 0) output.Add(string.Empty);
            var compactPassedProbes = chunks.Count > CompactProbeDetailChunkThreshold;
            output.Add(compactPassedProbes
                ? $"--- AV1AN CHUNKS ({chunks.Count}, probe traces shown for missed chunks only) ---"
                : $"--- AV1AN CHUNKS ({chunks.Count}) ---");

            foreach (var rec in chunks.Values)
            {
                var line = new StringBuilder();
                line.Append(CultureInfo.InvariantCulture, $"#{rec.Id:D5}");
                if (rec.Frames > 0)
                {
                    line.Append(CultureInfo.InvariantCulture, $"  {rec.Frames,4}f");
                }

                var missed = rec.IsMissedTarget();
                if (rec.FinalQ.HasValue)
                {
                    line.Append(CultureInfo.InvariantCulture, $"  Q={rec.FinalQ.Value,5:0.00}");
                }

                if (rec.FinalScore.HasValue)
                {
                    line.Append(CultureInfo.InvariantCulture, $"  Score={rec.FinalScore.Value,6:0.00}");
                    if (missed)
                    {
                        line.Append(" [MISS]");
                    }
                }

                if (rec.ProbeCount > 0)
                {
                    line.Append(CultureInfo.InvariantCulture, $"  probes={rec.ProbeCount}");
                    if ((!compactPassedProbes || missed) && !string.IsNullOrEmpty(rec.ProbesRaw))
                    {
                        line.Append(' ');
                        line.Append(rec.ProbesRaw);
                        if (!string.IsNullOrEmpty(rec.ProbesNote))
                        {
                            line.Append(" (");
                            line.Append(rec.ProbesNote);
                            line.Append(')');
                        }
                    }
                }

                if (rec.Fps.HasValue && rec.ElapsedSeconds.HasValue)
                {
                    line.Append(CultureInfo.InvariantCulture, $"  {rec.Fps.Value:0.00} fps ({rec.ElapsedSeconds.Value:0.00}s)");
                }

                output.Add(line.ToString());
            }
        }

        return output;
    }

    private static string StripAllTracingSpanContexts(string line)
    {
        // Strip ANY Rust tracing structured span(s) right after the log level, e.g.:
        //   "2026-12-28T12:25:13Z WARN new{args=EncodeArgs { ... }}: av1an_core::..."
        //   "2026-12-28T12:32:16Z DEBUG encode_file{self=Context { ... }}: av1an_core::..."
        //   "2026-12-28T12:32:29Z DEBUG encode_chunk{worker_id=1 ...}: av1an_core::..."
        //   "2026-12-28T12:32:16Z INFO encode_file: av1an_core::..."
        var headerMatch = TracingHeaderRegex.Match(line);
        if (!headerMatch.Success)
        {
            return line;
        }

        var prefix = string.IsNullOrEmpty(headerMatch.Groups["ts"].Value)
            ? headerMatch.Groups["level"].Value
            : $"{headerMatch.Groups["ts"].Value} {headerMatch.Groups["level"].Value}";
        var rest = headerMatch.Groups["rest"].Value;
        var pos = 0;

        while (pos < rest.Length)
        {
            while (pos < rest.Length && rest[pos] == ' ')
            {
                pos++;
            }

            // Read identifier token (span name or module path)
            var identStart = pos;
            while (pos < rest.Length && (char.IsLetterOrDigit(rest[pos]) || rest[pos] == '_'))
            {
                pos++;
            }

            if (pos == identStart || pos >= rest.Length)
            {
                pos = identStart;
                break;
            }

            // Case 1: structured span `ident{ ... }:`
            if (rest[pos] == '{')
            {
                var spanEnd = FindMatchingBraceEnd(rest, pos);
                if (spanEnd < 0)
                {
                    return string.Empty;
                }

                pos = spanEnd;
                while (pos < rest.Length && (rest[pos] == ':' || rest[pos] == ' '))
                {
                    pos++;
                }

                continue;
            }

            // Case 2: bare span `encode_file: av1an_core::...` (only strip when followed by another span or Rust module path `::`)
            if (rest[pos] == ':' && (pos + 1 >= rest.Length || rest[pos + 1] != ':'))
            {
                var nextPos = pos + 1;
                while (nextPos < rest.Length && rest[nextPos] == ' ')
                {
                    nextPos++;
                }

                if (StartsWithSpanOrRustModule(rest, nextPos))
                {
                    pos = nextPos;
                    continue;
                }

                pos = identStart;
                break;
            }

            // Reached module path (`av1an_core::...`) or message text
            pos = identStart;
            break;
        }

        var remainder = rest[pos..].TrimStart();
        return string.IsNullOrWhiteSpace(remainder) ? string.Empty : $"{prefix} {remainder}";
    }

    private static bool StartsWithSpanOrRustModule(string text, int start)
    {
        var i = start;
        while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
        {
            i++;
        }

        if (i == start || i >= text.Length)
        {
            return false;
        }

        if (text[i] == '{')
        {
            return true;
        }

        return text[i] == ':' && i + 1 < text.Length && text[i + 1] == ':';
    }

    private static int FindMatchingBraceEnd(string text, int braceStart)
    {
        var depth = 0;
        var inString = false;
        var escaped = false;
        for (var i = braceStart; i < text.Length; i++)
        {
            var ch = text[i];
            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (ch == '\\')
                {
                    escaped = true;
                }
                else if (ch == '"')
                {
                    inString = false;
                }

                continue;
            }

            if (ch == '"')
            {
                inString = true;
            }
            else if (ch == '{')
            {
                depth++;
            }
            else if (ch == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return i + 1;
                }
            }
        }

        return -1;
    }

    private static string StripModulePrefix(string text)
    {
        // Strip leading `av1an_core::some_mod:` target prefix when present.
        var trimmed = text.TrimStart();
        var doubleColon = trimmed.IndexOf("::", StringComparison.Ordinal);
        if (doubleColon > 0 && doubleColon < 32)
        {
            var sep = trimmed.IndexOf(": ", doubleColon + 2, StringComparison.Ordinal);
            if (sep >= 0)
            {
                return trimmed[(sep + 2)..].Trim();
            }

            if (trimmed.EndsWith(':'))
            {
                return string.Empty;
            }
        }

        return trimmed;
    }

    private static string BuildLogFileSuffix(EncodingProfile profile)
    {
        var encoderToken = profile.Kind.ToShortName();

        var rateToken = profile.RateControl switch
        {
            RateControlMode.Crf => $"_crf{FormatFileTokenNumber(profile.Quality)}",
            RateControlMode.Cq => $"_cq{FormatFileTokenNumber(profile.Quality)}",
            RateControlMode.Qp => $"_qp{FormatFileTokenNumber(profile.Quality)}",
            RateControlMode.Abr => $"_abr{profile.Bitrate ?? 3500}",
            RateControlMode.Vbr => $"_vbr{profile.Bitrate ?? 3500}",
            RateControlMode.TwoPass => $"_2pass{profile.Bitrate ?? 3500}",
            _ => string.Empty
        };

        return $"_{encoderToken}{rateToken}";
    }

    private static string FormatFileTokenNumber(double value)
    {
        return value
            .ToString("0.0##", CultureInfo.InvariantCulture)
            .TrimEnd('0')
            .TrimEnd('.')
            .Replace('.', '_');
    }

    private static string SanitizeFileName(string fileName)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var sanitized = new string(fileName
            .Select(ch => invalidChars.Contains(ch) ? '_' : ch)
            .ToArray())
            .Trim();

        return string.IsNullOrWhiteSpace(sanitized) ? "encoding-job" : sanitized;
    }

    private static int IndexOfLineBreak(StringBuilder builder)
    {
        for (var index = 0; index < builder.Length; index++)
        {
            var character = builder[index];
            if (character is '\r' or '\n')
            {
                return index;
            }
        }

        return -1;
    }

    private static bool StartsWith(StringBuilder builder, string value)
    {
        if (builder.Length < value.Length)
        {
            return false;
        }

        for (var index = 0; index < value.Length; index++)
        {
            if (builder[index] != value[index])
            {
                return false;
            }
        }

        return true;
    }
}
