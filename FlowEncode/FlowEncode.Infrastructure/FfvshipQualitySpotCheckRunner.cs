using System.Diagnostics;
using System.Globalization;
using System.Text;
using FlowEncode.Application;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

public sealed class FfvshipQualitySpotCheckRunner : IGpuQualitySpotCheckRunner
{
    private static readonly TimeSpan ProgressReportInterval = TimeSpan.FromMilliseconds(100);
    private static readonly HashSet<string> UnsupportedScriptExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".vpy",
        ".py",
        ".avs",
        ".yuv"
    };

    private readonly LocalAppPaths _appPaths;
    private readonly IAppSettingsService _settingsService;
    private readonly ExternalToolLocator _toolLocator;

    public FfvshipQualitySpotCheckRunner(LocalAppPaths paths, IAppSettingsService settingsService)
    {
        _appPaths = paths;
        _settingsService = settingsService;
        _toolLocator = new ExternalToolLocator(paths, settingsService);
    }

    public bool IsFfvshipAvailable()
    {
        try
        {
            var path = _toolLocator.ResolveFfvship();
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path);
        }
        catch
        {
            return false;
        }
    }

    public string? GetUnsupportedSourceReason(string sourcePath, AppLanguage language)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            return T(language, "Source file path is missing.", "缺少源文件路径。");
        }

        var extension = Path.GetExtension(sourcePath);
        if (UnsupportedScriptExtensions.Contains(extension))
        {
            return T(
                language,
                $"FFVship reads container and Y4M videos directly and does not open {extension} inputs. Use \"Compare with Source\" to inspect script outputs in VapourSynth preview.",
                $"FFVship 直接读取视频容器或 Y4M 文件，不支持 {extension} 输入。脚本任务请直接使用「与源文件对比」在 VapourSynth 预览中查看。");
        }

        return null;
    }

    public async Task<GpuQualitySpotCheckResult> RunAsync(
        GpuQualitySpotCheckRequest request,
        IProgress<GpuQualitySpotCheckProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var language = GetLanguage();

        if (GetUnsupportedSourceReason(request.SourcePath, language) is { } unsupportedReason)
        {
            throw new NotSupportedException(unsupportedReason);
        }

        if (!File.Exists(request.SourcePath))
        {
            throw new FileNotFoundException(
                T(language, "Source video was not found.", "未找到原片视频文件。"),
                request.SourcePath);
        }

        if (!File.Exists(request.EncodedPath))
        {
            throw new FileNotFoundException(
                T(language, "Encoded video was not found.", "未找到成片视频文件。"),
                request.EncodedPath);
        }

        var ffvshipPath = _toolLocator.ResolveFfvship();
        var effectiveEvery = GetEffectiveEveryNthFrame(request);
        var arguments = BuildArgumentParts(request);
        var displayCommand = $"{CommandLineDisplay.Quote(ffvshipPath)} {CommandLineDisplay.JoinArguments(arguments)}";

        var startInfo = new ProcessStartInfo
        {
            FileName = ffvshipPath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(ffvshipPath) ?? AppContext.BaseDirectory
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var startedAt = Stopwatch.StartNew();
        progress?.Report(new GpuQualitySpotCheckProgress(
            request.JobId,
            0,
            null,
            null,
            T(language, "Indexing source and encoded streams with FFVship...", "正在使用 FFVship 建立原片与成片索引...")));

        var gate = new object();
        int? totalSamples = null;
        var scores = new Dictionary<int, GpuQualityFrameScore>();
        var errorLines = new Queue<string>();
        var diagnosticStdoutLines = new Queue<string>();
        var lastReportAt = DateTimeOffset.MinValue;

        void HandleStdoutLine(string rawLine)
        {
            var line = ConsoleOutputLineNormalizer.Normalize(rawLine).Trim();
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            GpuQualitySpotCheckProgress? update = null;
            lock (gate)
            {
                if (!totalSamples.HasValue
                    && int.TryParse(line, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedTotal)
                    && parsedTotal > 0)
                {
                    totalSamples = parsedTotal;
                    update = new GpuQualitySpotCheckProgress(
                        request.JobId,
                        scores.Count,
                        totalSamples,
                        0.0,
                        T(language, $"Scoring {parsedTotal} frames on GPU...", $"正在 GPU 上评分（共 {parsedTotal} 帧）..."));
                }
                else if (TryParseLiveScoreLine(line, request.Metric, effectiveEvery, out var frameScore))
                {
                    scores[frameScore.FrameIndex] = frameScore;
                    var now = DateTimeOffset.UtcNow;
                    if (now - lastReportAt >= ProgressReportInterval || (totalSamples.HasValue && scores.Count >= totalSamples.Value))
                    {
                        lastReportAt = now;
                        var fraction = totalSamples is > 0
                            ? Math.Clamp((double)scores.Count / totalSamples.Value, 0.0, 1.0)
                            : (double?)null;
                        var status = totalSamples is > 0
                            ? T(language, $"Scored {scores.Count}/{totalSamples.Value} frames", $"已完成 {scores.Count}/{totalSamples.Value} 帧评分")
                            : T(language, $"Scored {scores.Count} frames", $"已完成 {scores.Count} 帧评分");
                        update = new GpuQualitySpotCheckProgress(request.JobId, scores.Count, totalSamples, fraction, status);
                    }
                }
                else
                {
                    if (diagnosticStdoutLines.Count >= 10)
                    {
                        diagnosticStdoutLines.Dequeue();
                    }

                    diagnosticStdoutLines.Enqueue(line);
                }
            }

            if (update is not null)
            {
                progress?.Report(update);
            }
        }

        void HandleStderrLine(string rawLine)
        {
            var line = ConsoleOutputLineNormalizer.Normalize(rawLine).Trim();
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            lock (gate)
            {
                if (errorLines.Count >= 40)
                {
                    errorLines.Dequeue();
                }

                errorLines.Enqueue(line);
            }
        }

        using var process = new Process { StartInfo = startInfo };
        ManagedProcessExecution? activeExecution = null;
        Task pumpOutput = Task.CompletedTask;
        Task pumpError = Task.CompletedTask;

        try
        {
            process.Start();
            activeExecution = new ManagedProcessExecution(
                message => WriteDiagnostic($"GPU quality spot check {request.JobId}: {message}"),
                process);

            pumpOutput = ProcessOutputPump.PumpLinesAsync(process.StandardOutput, HandleStdoutLine, cancellationToken);
            pumpError = ProcessOutputPump.PumpLinesAsync(process.StandardError, HandleStderrLine, cancellationToken);

            await ProcessExecutionMonitor.WaitForExitAsync(process, cancellationToken, pumpOutput, pumpError);
            activeExecution.Terminate();
            await ProcessExecutionMonitor.DrainAsync(cancellationToken, pumpOutput, pumpError);

            if (process.ExitCode != 0)
            {
                var detail = errorLines.LastOrDefault() ?? diagnosticStdoutLines.LastOrDefault();
                throw new InvalidOperationException(
                    string.IsNullOrWhiteSpace(detail)
                        ? T(language, $"FFVship exited with code {process.ExitCode}.", $"FFVship 运行失败，退出码 {process.ExitCode}。")
                        : T(language, $"FFVship failed (exit code {process.ExitCode}): {detail}", $"FFVship 运行失败（退出码 {process.ExitCode}）：{detail}"));
            }

            startedAt.Stop();
            return Aggregate(request.JobId, request.Metric, effectiveEvery, scores.Values, displayCommand, startedAt.Elapsed, language);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            activeExecution?.Terminate();
            try
            {
                await ProcessExecutionMonitor.DrainAsync(CancellationToken.None, pumpOutput, pumpError);
            }
            catch
            {
            }

            throw;
        }
        finally
        {
            activeExecution?.Dispose();
        }
    }

    internal static int GetEffectiveEveryNthFrame(GpuQualitySpotCheckRequest request) =>
        request.Metric == GpuQualityMetric.Cvvdp ? 1 : Math.Max(1, request.EveryNthFrame);

    internal static IReadOnlyList<string> BuildArgumentParts(GpuQualitySpotCheckRequest request)
    {
        var effectiveEvery = GetEffectiveEveryNthFrame(request);
        var args = new List<string>
        {
            "--source",
            request.SourcePath,
            "--encoded",
            request.EncodedPath,
            "-m",
            request.Metric.ToFfvshipArgument(),
            "--live-score-output"
        };

        if (request.Metric != GpuQualityMetric.Cvvdp)
        {
            if (effectiveEvery > 1)
            {
                args.Add("--every");
                args.Add(effectiveEvery.ToString(CultureInfo.InvariantCulture));
            }

            args.Add("-t");
            args.Add(Math.Clamp(request.CpuThreads, 1, 16).ToString(CultureInfo.InvariantCulture));
            args.Add("-g");
            args.Add(Math.Clamp(request.GpuThreads, 1, 16).ToString(CultureInfo.InvariantCulture));
        }

        return args;
    }

    internal static bool TryParseLiveScoreLine(
        string line,
        GpuQualityMetric metric,
        int effectiveEveryNthFrame,
        out GpuQualityFrameScore frameScore)
    {
        frameScore = default!;
        if (string.IsNullOrWhiteSpace(line))
        {
            return false;
        }

        var parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2
            || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var subjectiveIndex)
            || subjectiveIndex < 0)
        {
            return false;
        }

        var values = new List<double>(parts.Length - 1);
        for (var i = 1; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                || !double.IsFinite(parsed))
            {
                return false;
            }

            values.Add(parsed);
        }

        var step = Math.Max(1, effectiveEveryNthFrame);
        var actualFrameIndexLong = (long)subjectiveIndex * step;
        if (actualFrameIndexLong > int.MaxValue)
        {
            return false;
        }

        var actualFrameIndex = (int)actualFrameIndexLong;

        if (metric == GpuQualityMetric.Butteraugli)
        {
            // FFVship emits: NormQ Norm3 NormINF
            frameScore = values.Count >= 3
                ? new GpuQualityFrameScore(actualFrameIndex, PrimaryScore: values[2], SecondaryScore: values[1], TertiaryScore: values[0])
                : new GpuQualityFrameScore(actualFrameIndex, PrimaryScore: values[0]);
            return true;
        }

        frameScore = new GpuQualityFrameScore(actualFrameIndex, PrimaryScore: values[0]);
        return true;
    }

    internal static GpuQualitySpotCheckResult Aggregate(
        Guid jobId,
        GpuQualityMetric metric,
        int effectiveEveryNthFrame,
        IEnumerable<GpuQualityFrameScore> rawScores,
        string displayCommand,
        TimeSpan elapsed,
        AppLanguage language = AppLanguage.Chinese)
    {
        var deduped = new Dictionary<int, GpuQualityFrameScore>();
        foreach (var item in rawScores)
        {
            if (item.FrameIndex >= 0 && double.IsFinite(item.PrimaryScore))
            {
                deduped[item.FrameIndex] = item;
            }
        }

        if (deduped.Count == 0)
        {
            throw new InvalidOperationException(T(
                language,
                "FFVship returned no valid frame scores.",
                "FFVship 未返回任何有效的帧评分结果。"));
        }

        var orderedByFrame = deduped.Values.OrderBy(static item => item.FrameIndex).ToArray();
        var sortedPrimary = orderedByFrame.Select(static item => item.PrimaryScore).OrderBy(static value => value).ToArray();
        var count = sortedPrimary.Length;

        double summaryScore;
        double weakTailScore;
        IReadOnlyList<GpuQualityFrameScore> worstFrames;

        if (metric == GpuQualityMetric.Butteraugli)
        {
            summaryScore = sortedPrimary.Average();
            var p95Index = Math.Clamp((int)Math.Ceiling((count - 1) * 0.95), 0, count - 1);
            weakTailScore = sortedPrimary[p95Index];
            worstFrames = orderedByFrame
                .OrderByDescending(static item => item.PrimaryScore)
                .ThenBy(static item => item.FrameIndex)
                .Take(5)
                .ToArray();
        }
        else if (metric == GpuQualityMetric.Cvvdp)
        {
            // CVVDP scores are cumulative over the sequence; the last frame holds the clip score.
            summaryScore = orderedByFrame[^1].PrimaryScore;
            var p5Index = Math.Clamp((int)Math.Floor((count - 1) * 0.05), 0, count - 1);
            weakTailScore = sortedPrimary[p5Index];
            worstFrames = orderedByFrame
                .OrderBy(static item => item.PrimaryScore)
                .ThenBy(static item => item.FrameIndex)
                .Take(5)
                .ToArray();
        }
        else
        {
            summaryScore = sortedPrimary.Average();
            var p5Index = Math.Clamp((int)Math.Floor((count - 1) * 0.05), 0, count - 1);
            weakTailScore = sortedPrimary[p5Index];
            worstFrames = orderedByFrame
                .OrderBy(static item => item.PrimaryScore)
                .ThenBy(static item => item.FrameIndex)
                .Take(5)
                .ToArray();
        }

        return new GpuQualitySpotCheckResult(
            jobId,
            metric,
            Math.Max(1, effectiveEveryNthFrame),
            count,
            summaryScore,
            weakTailScore,
            worstFrames[0].PrimaryScore,
            worstFrames[0].FrameIndex,
            worstFrames,
            displayCommand,
            elapsed);
    }

    internal static string FormatSummaryLine(GpuQualitySpotCheckResult result, AppLanguage language)
    {
        var metricName = result.Metric.ToDisplayName();
        var summaryLabel = result.Metric == GpuQualityMetric.Cvvdp
            ? T(language, "Clip", "整片")
            : T(language, "Mean", "均值");
        var tailLabel = result.Metric.LowerIsBetter() ? "P95" : "P5";
        var samplingText = result.EffectiveEveryNthFrame > 1
            ? T(language, $"every {result.EffectiveEveryNthFrame} frames", $"每 {result.EffectiveEveryNthFrame} 帧抽检")
            : T(language, "every frame", "逐帧");
        var elapsedSeconds = result.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);

        return T(
            language,
            $"GPU QC ({metricName}, {result.SampledFrameCount} samples, {samplingText}, {elapsedSeconds}s): {summaryLabel} {result.SummaryScore:0.##}, {tailLabel} {result.WeakTailScore:0.##}, worst {result.WorstScore:0.##} at frame {result.WorstFrameIndex}",
            $"GPU 画质抽检（{metricName}，共 {result.SampledFrameCount} 帧，{samplingText}，耗时 {elapsedSeconds}s）：{summaryLabel} {result.SummaryScore:0.##}，{tailLabel} {result.WeakTailScore:0.##}，最差 {result.WorstScore:0.##}（帧 {result.WorstFrameIndex}）");
    }

    private void WriteDiagnostic(string message)
    {
        AppDiagnosticsLog.Write(_appPaths, nameof(FfvshipQualitySpotCheckRunner), message);
    }

    private AppLanguage GetLanguage() => _settingsService.Load().Language;

    private static string T(AppLanguage language, string en, string zh) =>
        language == AppLanguage.English ? en : zh;
}
