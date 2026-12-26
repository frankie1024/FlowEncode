using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using FlowEncode.Application;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

public abstract class CliBluRayDemuxBackendAdapterBase : IBluRayDemuxBackendAdapter
{
    private const string TempWorkspaceFolderName = ".flowencode-temp";
    private const int MaxLogLength = 240_000;
    private readonly IToolProbeService _toolProbeService;
    private readonly IAppSettingsService? _settingsService;
    private readonly ConcurrentDictionary<Guid, ManagedProcessExecution> _activeExecutions = new();

    protected CliBluRayDemuxBackendAdapterBase(
        IToolProbeService toolProbeService,
        IAppSettingsService? settingsService = null)
    {
        _toolProbeService = toolProbeService;
        _settingsService = settingsService;
    }

    protected AppLanguage GetLanguage() => _settingsService?.Load().Language ?? AppLanguage.Chinese;

    protected string T(string en, string zh) => GetLanguage() == AppLanguage.English ? en : zh;

    public abstract BluRayDemuxBackend Backend { get; }

    protected virtual bool UseWindowsAnsiOutputDecoding => false;

    public abstract Task<IReadOnlyList<BluRayPlaylistItem>> ScanDiscAsync(
        string discPath,
        CancellationToken cancellationToken = default);

    public abstract Task<BluRayPlaylistScanResult> ScanPlaylistAsync(
        string discPath,
        BluRayPlaylistItem playlist,
        CancellationToken cancellationToken = default);

    public abstract Task<BluRayDemuxResult> RunAsync(
        BluRayDemuxRequest request,
        IProgress<BluRayDemuxProgress>? progress = null,
        CancellationToken cancellationToken = default);

    public abstract string BuildDisplayCommand(BluRayDemuxRequest request);

    public void Abort(Guid jobId)
    {
        if (_activeExecutions.TryRemove(jobId, out var execution))
        {
            execution.Terminate();
        }
    }

    protected async Task<string> ResolveToolPathAsync(RegisteredToolKind kind, CancellationToken cancellationToken)
    {
        var result = await _toolProbeService.ProbeAsync(kind, cancellationToken);
        if (result.IsReady && File.Exists(result.ExecutablePath))
        {
            return result.ExecutablePath;
        }

        throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.FailureReason)
            ? T($"No usable {kind.ToDisplayName()} was found.", $"未找到可用的 {kind.ToDisplayName()}。")
            : result.FailureReason);
    }

    protected async Task<string?> TryResolveToolPathAsync(RegisteredToolKind kind, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _toolProbeService.ProbeAsync(kind, cancellationToken);
            return result.IsReady && File.Exists(result.ExecutablePath)
                ? result.ExecutablePath
                : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    protected static ProcessStartInfo CreateStartInfo(string executablePath, string? workingDirectory = null)
    {
        return new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory
                ?? Path.GetDirectoryName(executablePath)
                ?? AppContext.BaseDirectory
        };
    }

    protected async Task<ProcessCaptureResult> CaptureProcessAsync(ProcessStartInfo startInfo, CancellationToken cancellationToken)
    {
        var result = await ProcessProbeRunner.RunAsync(startInfo, TimeSpan.FromMinutes(2),
            "Blu-ray scan timed out / 蓝光扫描超时。", cancellationToken, useWindowsAnsiDecoding: UseWindowsAnsiOutputDecoding);
        return new ProcessCaptureResult(result.ExitCode,
            $"{result.StandardOutput}{Environment.NewLine}{result.StandardError}".Trim());
    }

    protected static void ValidateInput(BluRayDemuxRequest request)
    {
        BluRayDemuxSourceSupport.ValidateExecutionSource(request);
        if (request.Selections.Count == 0 || request.Selections.Any(s => string.IsNullOrWhiteSpace(s.Track.DemuxToken)))
            throw new ArgumentException("Select valid tracks to demux / 请选择有效的解复用轨道。");
    }

    protected IReadOnlyList<string> ValidateStagedOutputs(BluRayDemuxRequest request, string stagedDirectory)
    {
        var files = Directory.GetFiles(stagedDirectory, "*", SearchOption.AllDirectories)
            .Where(p => new FileInfo(p).Length > 0 && Path.GetExtension(p).ToLowerInvariant() is not (".log" or ".html" or ".json"))
            .ToArray();
        var missing = FindMissingTrackOutput(request, files.Select(static file => Path.GetFileName(file)).ToArray());
        if (missing is not null)
            throw new InvalidOperationException($"No non-empty output for the selected track / 选中轨道未生成有效产物：{missing.Track.DisplayName}");
        if (files.Length < request.Selections.Select(s => s.Track.DemuxToken).Distinct().Count())
            throw new InvalidOperationException("Some selected tracks produced no output / 部分选中轨道未生成有效产物。");
        return files.Select(p => Path.Combine(request.OutputDirectory, Path.GetRelativePath(stagedDirectory, p))).ToArray();
    }

    protected virtual BluRayTrackSelection? FindMissingTrackOutput(BluRayDemuxRequest request, IReadOnlyList<string> outputNames)
    {
        return request.Selections.FirstOrDefault(selection =>
            !outputNames.Any(name => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(
                Path.GetFileName(selection.OutputPath), name, ignoreCase: true)));
    }

    protected async Task<BluRayDemuxResult> RunProcessAsync(
        BluRayDemuxRequest request,
        string displayCommand,
        ProcessStartInfo startInfo,
        Func<string, double?> progressParser,
        Func<string, bool>? successLineDetector,
        string startSummary,
        string completedSummary,
        string cancelledSummary,
        string failedSummary,
        IProgress<BluRayDemuxProgress>? progress,
        CancellationToken cancellationToken,
        string? startDetail = null,
        Func<double, bool, string>? runningSummaryFormatter = null,
        Func<bool>? allowProgressReset = null)
    {
        var logBuilder = new StringBuilder();
        var gate = new object();
        var lastReportedProgress = 0.0;
        var hasKnownProgress = false;
        var hasReportedAny = false;
        var lastReportAt = DateTimeOffset.MinValue;
        var reportInterval = TimeSpan.FromMilliseconds(150);
        var lastDetailLine = string.Empty;

        void HandleLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            BluRayDemuxProgress? update = null;
            lock (gate)
            {
                if (logBuilder.Length < MaxLogLength) logBuilder.AppendLine(line);
                lastDetailLine = line;
                var previousProgress = lastReportedProgress;
                var parsedProgress = progressParser(line);
                if (parsedProgress.HasValue)
                {
                    hasKnownProgress = true;
                    var normalizedProgress = NormalizeRunningProgress(parsedProgress.Value);
                    lastReportedProgress = allowProgressReset?.Invoke() == true
                        ? normalizedProgress
                        : Math.Max(lastReportedProgress, normalizedProgress);
                }

                var now = DateTimeOffset.UtcNow;
                var reachedTerminalProgress = parsedProgress.HasValue && lastReportedProgress >= 0.999 && previousProgress < 0.999;
                if (!hasReportedAny || reachedTerminalProgress || !parsedProgress.HasValue || now - lastReportAt >= reportInterval)
                {
                    hasReportedAny = true;
                    lastReportAt = now;
                    var runningSummary = runningSummaryFormatter is not null
                        ? runningSummaryFormatter(lastReportedProgress, hasKnownProgress)
                        : hasKnownProgress ? $"{startSummary} {lastReportedProgress * 100:0.#}%" : startSummary;
                    update = new BluRayDemuxProgress(
                        request.JobId,
                        EncodingJobState.Running,
                        hasKnownProgress ? lastReportedProgress : null,
                        runningSummary,
                        line);
                }
            }

            if (update is not null)
            {
                progress?.Report(update);
            }
        }

        Process? process = null;
        ManagedProcessExecution? activeExecution = null;
        Task pumpOutput = Task.CompletedTask;
        Task pumpError = Task.CompletedTask;
        var exitCode = -1;
        var hasExitCode = false;

        progress?.Report(new BluRayDemuxProgress(
            request.JobId,
            EncodingJobState.Running,
            null,
            startSummary,
            string.IsNullOrWhiteSpace(startDetail) ? startSummary : startDetail));

        try
        {
            process = new Process
            {
                StartInfo = startInfo
            };

            process.Start();
            activeExecution = new ManagedProcessExecution(process);
            _activeExecutions[request.JobId] = activeExecution;

            using var registration = cancellationToken.Register(static state =>
            {
                if (state is ManagedProcessExecution execution)
                {
                    execution.Terminate();
                }
            }, activeExecution);
            pumpOutput = UseWindowsAnsiOutputDecoding
                ? ReadLinesWindowsAnsiAsync(process.StandardOutput.BaseStream, null, HandleLine, cancellationToken)
                : ReadLinesAsync(process.StandardOutput, null, HandleLine, cancellationToken);
            pumpError = UseWindowsAnsiOutputDecoding
                ? ReadLinesWindowsAnsiAsync(process.StandardError.BaseStream, null, HandleLine, cancellationToken)
                : ReadLinesAsync(process.StandardError, null, HandleLine, cancellationToken);

            await ProcessExecutionMonitor.WaitForExitAsync(process, cancellationToken, pumpOutput, pumpError);
            activeExecution.Terminate();
            await ProcessExecutionMonitor.DrainAsync(cancellationToken, pumpOutput, pumpError);
            hasExitCode = TryGetExitCode(process, out exitCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            activeExecution?.Terminate();

            try
            {
                await ProcessExecutionMonitor.DrainAsync(CancellationToken.None, pumpOutput, pumpError);
            }
            catch (OperationCanceledException)
            {
                // Expected while draining cancelled process output.
            }

            hasExitCode = TryGetExitCode(process, out exitCode);

            var cancelledLog = logBuilder.ToString().Trim();
            progress?.Report(new BluRayDemuxProgress(
                request.JobId,
                EncodingJobState.Cancelled,
                hasKnownProgress ? lastReportedProgress : null,
                cancelledSummary,
                lastDetailLine));

            return new BluRayDemuxResult(
                request.JobId,
                EncodingJobState.Cancelled,
                hasExitCode ? exitCode : -1,
                string.IsNullOrWhiteSpace(lastDetailLine) ? cancelledSummary : lastDetailLine,
                cancelledLog,
                displayCommand,
                request.Selections.Select(static selection => selection.OutputPath).ToList());
        }
        finally
        {
            _activeExecutions.TryRemove(request.JobId, out _);
            if (activeExecution is not null)
            {
                activeExecution.Dispose();
            }
            else
            {
                process?.Dispose();
            }
        }

        var log = logBuilder.ToString().Trim();
        var lastMeaningfulLine = GetLastMeaningfulLine(log);
        if (hasExitCode && exitCode == 0)
        {
            // The adapter validates and publishes staged files before reporting completion.
            return new BluRayDemuxResult(
                request.JobId,
                EncodingJobState.Completed,
                hasExitCode ? exitCode : 0,
                string.IsNullOrWhiteSpace(lastMeaningfulLine) ? completedSummary : lastMeaningfulLine,
                log,
                displayCommand,
                request.Selections.Select(static selection => selection.OutputPath).ToList());
        }

        if (!hasExitCode)
        {
            var exitStateUnavailable = T("Unable to read the process exit status.", "无法读取进程退出状态。");
            var exitStateUnavailableDetail = string.IsNullOrWhiteSpace(lastMeaningfulLine)
                ? exitStateUnavailable
                : $"{lastMeaningfulLine}{Environment.NewLine}{exitStateUnavailable}";

            progress?.Report(new BluRayDemuxProgress(
                request.JobId,
                EncodingJobState.Failed,
                hasKnownProgress ? lastReportedProgress : null,
                failedSummary,
                exitStateUnavailableDetail));

            return new BluRayDemuxResult(
                request.JobId,
                EncodingJobState.Failed,
                -1,
                exitStateUnavailableDetail,
                log,
                displayCommand,
                request.Selections.Select(static selection => selection.OutputPath).ToList());
        }

        progress?.Report(new BluRayDemuxProgress(
            request.JobId,
            EncodingJobState.Failed,
            hasKnownProgress ? lastReportedProgress : null,
            failedSummary,
            lastMeaningfulLine));

        return new BluRayDemuxResult(
            request.JobId,
            EncodingJobState.Failed,
            exitCode,
            string.IsNullOrWhiteSpace(lastMeaningfulLine) ? failedSummary : lastMeaningfulLine,
            log,
            displayCommand,
            request.Selections.Select(static selection => selection.OutputPath).ToList());
    }

    protected static string Quote(string value)
    {
        return $"\"{value.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
    }

    protected static string CreateStagedOutputDirectory(string finalOutputDirectory, string scope, Guid jobId)
    {
        var baseDirectory = ResolveStagingBaseDirectory(finalOutputDirectory);
        return Path.Combine(baseDirectory, TempWorkspaceFolderName, scope, jobId.ToString("N"));
    }

    private static string ResolveStagingBaseDirectory(string? outputPath)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return Environment.CurrentDirectory;
        }

        var trimmed = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputPath));
        return Path.GetDirectoryName(trimmed) ?? trimmed;
    }

    protected static void CleanupStagedOutputDirectory(string stagedOutputDirectory)
    {
        ExecutionOutputStaging.CleanupStagedDirectory(
            stagedOutputDirectory,
            emptyParentLevels: 2);
    }

    private static async Task ReadLinesAsync(
        StreamReader reader,
        StringBuilder? sink,
        Action<string>? lineHandler,
        CancellationToken cancellationToken)
    {
        var buffer = new char[512];
        var segmentBuilder = new StringBuilder();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = await reader.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
            if (read == 0)
            {
                break;
            }

            for (var index = 0; index < read; index++)
            {
                var character = buffer[index];
                if (character is '\r' or '\n')
                {
                    FlushConsoleSegment(segmentBuilder, sink, lineHandler);
                    continue;
                }

                if (!char.IsControl(character) || character == '\t')
                {
                    segmentBuilder.Append(character);
                }
            }
        }

        FlushConsoleSegment(segmentBuilder, sink, lineHandler);
    }

    private static async Task ReadLinesWindowsAnsiAsync(
        Stream stream,
        StringBuilder? sink,
        Action<string>? lineHandler,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[1024];
        using var lineBytes = new MemoryStream();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
            if (read == 0)
            {
                break;
            }

            for (var index = 0; index < read; index++)
            {
                var value = buffer[index];
                if (value is (byte)'\r' or (byte)'\n')
                {
                    FlushConsoleByteSegment(lineBytes, sink, lineHandler);
                    continue;
                }

                lineBytes.WriteByte(value);
            }
        }

        FlushConsoleByteSegment(lineBytes, sink, lineHandler);
    }

    private static void FlushConsoleByteSegment(
        MemoryStream lineBytes,
        StringBuilder? sink,
        Action<string>? lineHandler)
    {
        if (lineBytes.Length == 0)
        {
            return;
        }

        var decoded = WindowsConsoleTextDecoder.Decode(lineBytes.GetBuffer().AsSpan(0, (int)lineBytes.Length));
        lineBytes.SetLength(0);

        var segmentBuilder = new StringBuilder(decoded.Length);
        foreach (var character in decoded)
        {
            if (!char.IsControl(character) || character == '\t')
            {
                segmentBuilder.Append(character);
            }
        }

        FlushConsoleSegment(segmentBuilder, sink, lineHandler);
    }

    private static void FlushConsoleSegment(
        StringBuilder segmentBuilder,
        StringBuilder? sink,
        Action<string>? lineHandler)
    {
        if (segmentBuilder.Length == 0)
        {
            return;
        }

        var normalized = ConsoleOutputLineNormalizer.Normalize(segmentBuilder.ToString());
        segmentBuilder.Clear();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return;
        }

        sink?.AppendLine(normalized);
        lineHandler?.Invoke(normalized);
    }

    private static bool TryGetExitCode(Process? process, out int exitCode)
    {
        exitCode = -1;
        if (process is null)
        {
            return false;
        }

        try
        {
            exitCode = process.ExitCode;
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static bool HasSuccessfulTerminalLine(string log, Func<string, bool>? successLineDetector)
    {
        if (successLineDetector is null || string.IsNullOrWhiteSpace(log))
        {
            return false;
        }

        var lastMeaningfulLine = GetLastMeaningfulLine(log);
        return !string.IsNullOrWhiteSpace(lastMeaningfulLine) && successLineDetector(lastMeaningfulLine);
    }

    private static string GetLastMeaningfulLine(string log)
    {
        if (string.IsNullOrWhiteSpace(log))
        {
            return string.Empty;
        }

        return log
            .Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(static line => !string.IsNullOrWhiteSpace(line))
            ?? string.Empty;
    }

    private static double NormalizeRunningProgress(double value)
    {
        var clamped = Math.Clamp(value, 0.0, 1.0);
        return clamped >= 1.0 ? 0.999 : clamped;
    }

    protected sealed record ProcessCaptureResult(int ExitCode, string Output);
}
