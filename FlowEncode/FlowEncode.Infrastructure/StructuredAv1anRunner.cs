using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using FlowEncode.Application;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

public sealed class StructuredAv1anRunner : IAutoCompressionRunner
{
    private readonly LegacyAv1anCliFallbackRunner _legacyRunner;
    private readonly ExternalToolLocator _toolLocator;
    private readonly IAppSettingsService _settingsService;
    private readonly IToolProbeService _toolProbeService;
    private readonly LocalAppPaths _appPaths;
    private readonly EncodingJobLogWriter _logWriter;
    private readonly ConcurrentDictionary<Guid, ManagedProcessExecution> _activeExecutions = new();

    public StructuredAv1anRunner(
        LocalAppPaths paths,
        IAppSettingsService settingsService,
        IToolProbeService toolProbeService)
    {
        _appPaths = paths;
        _settingsService = settingsService;
        _toolProbeService = toolProbeService;
        _logWriter = new EncodingJobLogWriter(paths, WriteDiagnostic);
        _toolLocator = new ExternalToolLocator(paths, settingsService);
        _legacyRunner = new LegacyAv1anCliFallbackRunner(paths, settingsService);
    }

    public async Task<AutoCompressionResult> RunAsync(
        AutoCompressionRequest request,
        IProgress<AutoCompressionProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        RequestValidation.ValidateAutoCompressionRequest(request);
        if (!File.Exists(request.SourcePath))
            throw new FileNotFoundException("Auto encode source file not found / 未找到自动压制输入文件。", request.SourcePath);
        var language = GetLanguage();
        var probe = await ProbeAv1anAsync(cancellationToken);
        if (probe.State == ReadinessState.Misconfigured
            && (Av1anBackendCompatibility.IsIncompatibleCondorOutput(probe.DetectedVersion)
                || Av1anBackendCompatibility.IsIncompatibleCondorOutput(probe.FailureReason)
                || Av1anBackendCompatibility.IsIncompatibleCondorOutput(probe.BackendCompatibilityDetail)))
        {
            throw new InvalidOperationException(Av1anBackendCompatibility.BuildIncompatibleCondorMessage(language));
        }

        if (probe.State != ReadinessState.Ready || !probe.IsProtocolCompatible)
        {
            return await _legacyRunner.RunAsync(request, progress, cancellationToken);
        }

        var pipeline = LegacyAv1anCliFallbackRunner.ResolveAutoCompressionPipeline(request.SourcePath);
        using var frozenInput = VapourSynthEncodingInput.Capture(request.SourcePath, pipeline, WriteDiagnostic);
        var effectiveSourcePath = frozenInput?.ScriptPath ?? request.SourcePath;
        var sourceInfo = _legacyRunner.ValidateSource(request with { SourcePath = effectiveSourcePath }, cancellationToken);

        EnsureProtocolSupportsRequest(probe.Av1anCapabilities, request, language);

        var av1anPath = !string.IsNullOrWhiteSpace(probe.ExecutablePath) && File.Exists(probe.ExecutablePath)
            ? probe.ExecutablePath
            : _toolLocator.ResolveAv1an();
        if (!string.Equals(av1anPath, probe.ExecutablePath, StringComparison.OrdinalIgnoreCase))
        {
            await LegacyAv1anCliFallbackRunner.EnsureAv1anRuntimeReadyAsync(av1anPath, language, cancellationToken);
        }

        var tempDirectory = LegacyAv1anCliFallbackRunner.GetTempDirectory(request);
        ExecutionOutputStaging.EnsureFreshDirectory(tempDirectory);
        var stagedOutputPath = LegacyAv1anCliFallbackRunner.CreateStagedOutputPath(request, tempDirectory);
        var executionRequest = request with { SourcePath = effectiveSourcePath, OutputPath = stagedOutputPath };
        var arguments = LegacyAv1anCliFallbackRunner.BuildArgumentParts(
            executionRequest,
            tempDirectory,
            language,
            useStructuredProgress: true,
            sourceInfo: sourceInfo);
        var displayCommand =
            $"{LegacyAv1anCliFallbackRunner.Quote(av1anPath)} " +
            $"{CommandLineDisplay.JoinArguments(LegacyAv1anCliFallbackRunner.BuildArgumentParts(request, tempDirectory, language, useStructuredProgress: true, sourceInfo: sourceInfo))}";
        var backendCapabilities = CreateBackendCapabilities(probe.Av1anCapabilities);
        var logBuilder = new StringBuilder();
        var outputDirectory = Path.GetDirectoryName(request.OutputPath);
        if (!string.IsNullOrWhiteSpace(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        progress?.Report(new AutoCompressionProgress(
            request.JobId,
            EncodingJobState.Running,
            AutoCompressionExecutionStage.Preparing,
            null,
            T(language, "Auto encode started", "自动压制已启动"),
            displayCommand));

        var gate = new object();
        var currentState = EncodingJobState.Running;
        var currentStage = AutoCompressionExecutionStage.Preparing;
        double? currentProgress = null;
        var currentSummary = T(language, "Auto encode started", "自动压制已启动");
        var lastFailureMessage = string.Empty;
        var reportedFailure = false;
        var reportedCancellation = false;
        var lastProgressReportAt = DateTimeOffset.MinValue;
        var progressReportInterval = TimeSpan.FromMilliseconds(150);

        void HandleStructuredStdoutLine(string line)
        {
            var normalizedLine = ConsoleOutputLineNormalizer.Normalize(line);
            if (string.IsNullOrWhiteSpace(normalizedLine))
            {
                return;
            }

            if (!JsonlEventParser.TryParse(normalizedLine, out var parsedEvent))
            {
                HandleDiagnosticLine(normalizedLine);
                return;
            }

            AutoCompressionProgress? update = null;
            lock (gate)
            {
                var parsedStructuredEvent = parsedEvent!;
                var previousStage = currentStage;
                currentStage = JsonlEventParser.MapStage(parsedStructuredEvent.Type);
                var eventProgress = JsonlEventParser.TryGetProgressFraction(parsedStructuredEvent);
                if (eventProgress.HasValue)
                {
                    currentProgress = currentProgress.HasValue
                        ? Math.Max(currentProgress.Value, eventProgress.Value)
                        : eventProgress.Value;
                }

                var detailLine = JsonlEventParser.BuildDetailLine(parsedStructuredEvent);
                LegacyAv1anCliFallbackRunner.AppendVisibleLogLine(logBuilder, detailLine);

                var isCriticalTransition = previousStage != currentStage;
                switch (currentStage)
                {
                    case AutoCompressionExecutionStage.Completed:
                        currentState = EncodingJobState.Running;
                        currentStage = AutoCompressionExecutionStage.Concatenating;
                        currentSummary = T(language, "Verifying auto encode output", "正在校验自动压制产物");
                        isCriticalTransition = true;
                        break;
                    case AutoCompressionExecutionStage.Failed:
                        reportedFailure = true;
                        currentState = EncodingJobState.Running;
                        lastFailureMessage = JsonlEventParser.TryGetFailureMessage(parsedStructuredEvent) ?? string.Empty;
                        currentSummary = string.IsNullOrWhiteSpace(lastFailureMessage)
                            ? T(language, "Auto encode failed", "自动压制失败")
                            : T(language, $"Auto encode failed: {lastFailureMessage}", $"自动压制失败：{lastFailureMessage}");
                        isCriticalTransition = true;
                        break;
                    case AutoCompressionExecutionStage.Cancelled:
                        reportedCancellation = true;
                        currentState = EncodingJobState.Running;
                        currentSummary = T(language, "Auto encode cancelled", "自动压制已取消");
                        isCriticalTransition = true;
                        break;
                    default:
                        currentState = EncodingJobState.Running;
                        currentSummary = BuildRunningSummary(language, currentStage, currentProgress);
                        break;
                }

                var now = DateTimeOffset.UtcNow;
                var isTransientProgressTick = string.Equals(parsedStructuredEvent.Type, "encode_progress", StringComparison.Ordinal);
                if (!isTransientProgressTick || isCriticalTransition || now - lastProgressReportAt >= progressReportInterval)
                {
                    lastProgressReportAt = now;
                    update = new AutoCompressionProgress(
                        request.JobId,
                        currentState,
                        currentStage,
                        currentProgress,
                        currentSummary,
                        detailLine);
                }
            }

            if (update is not null)
            {
                progress?.Report(update);
            }
        }

        void HandleDiagnosticLine(string line)
        {
            var normalizedLine = ConsoleOutputLineNormalizer.Normalize(line);
            if (string.IsNullOrWhiteSpace(normalizedLine))
            {
                return;
            }

            AutoCompressionProgress? update = null;
            lock (gate)
            {
                LegacyAv1anCliFallbackRunner.AppendVisibleLogLine(logBuilder, normalizedLine);
                update = new AutoCompressionProgress(
                    request.JobId,
                    currentState,
                    currentStage,
                    currentProgress,
                    currentSummary,
                    normalizedLine);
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
        var finalExitCode = -1;
        var preserveStagedOutput = false;

        try
        {
            process = LegacyAv1anCliFallbackRunner.CreateProcess(
                av1anPath,
                arguments,
                LegacyAv1anCliFallbackRunner.GetWorkingDirectory(request, av1anPath));
            await _legacyRunner.ConfigureAutoEncodeToolsAsync(process.StartInfo, request, cancellationToken);
            process.Start();
            activeExecution = new ManagedProcessExecution(
                message => WriteDiagnostic($"Structured auto compression job {request.JobId}: {message}"),
                process);
            _activeExecutions[request.JobId] = activeExecution;

            pumpOutput = PumpAsync(process.StandardOutput, HandleStructuredStdoutLine, cancellationToken);
            pumpError = PumpAsync(process.StandardError, HandleDiagnosticLine, cancellationToken);

            await ProcessExecutionMonitor.WaitForExitAsync(process, cancellationToken, pumpOutput, pumpError);
            activeExecution.Terminate();
            await ProcessExecutionMonitor.DrainAsync(cancellationToken, pumpOutput, pumpError);
            finalExitCode = process.ExitCode;

            _activeExecutions.TryRemove(request.JobId, out _);

            var log = logBuilder.ToString();
            var probesLogPath = Path.Combine(tempDirectory, "probes.log");
            if (reportedCancellation && !reportedFailure)
            {
                var summary = T(language, "Auto encode cancelled", "自动压制已取消");
                progress?.Report(new(request.JobId, EncodingJobState.Cancelled, AutoCompressionExecutionStage.Cancelled,
                    currentProgress, summary, summary));
                var cancelled = new AutoCompressionResult(request.JobId, EncodingJobState.Cancelled, finalExitCode, summary, log, displayCommand, backendCapabilities);
                return cancelled with { LogFilePath = await _logWriter.WriteAutoCompressionSidecarLogAsync(request, cancelled, probesLogPath) };
            }
            if (finalExitCode == 0 && !reportedFailure)
            {
                _legacyRunner.VerifyAutoEncodeOutput(request, sourceInfo, stagedOutputPath, cancellationToken);
                if (!AutoCompressionOutputFinalizer.TryFinalizeOutput(
                        request.JobId,
                        stagedOutputPath,
                        request.OutputPath,
                        language,
                        WriteDiagnostic,
                        out var finalizationFailureSummary,
                        request.OverwriteOutput,
                        cancellationToken))
                {
                    preserveStagedOutput = File.Exists(stagedOutputPath);
                    currentState = EncodingJobState.Failed;
                    currentStage = AutoCompressionExecutionStage.Failed;
                    currentSummary = finalizationFailureSummary;
                    progress?.Report(new AutoCompressionProgress(
                        request.JobId,
                        currentState,
                        currentStage,
                        currentProgress,
                        finalizationFailureSummary,
                        finalizationFailureSummary));

                    var finalizeFailed = new AutoCompressionResult(
                        request.JobId,
                        EncodingJobState.Failed,
                        finalExitCode,
                        finalizationFailureSummary,
                        log,
                        displayCommand,
                        backendCapabilities);
                    return finalizeFailed with { LogFilePath = await _logWriter.WriteAutoCompressionSidecarLogAsync(request, finalizeFailed, probesLogPath) };
                }

                if (currentState != EncodingJobState.Completed)
                {
                    currentState = EncodingJobState.Completed;
                    currentStage = AutoCompressionExecutionStage.Completed;
                    currentProgress = 1.0;
                    currentSummary = T(language, "Auto encode completed", "自动压制完成");
                    progress?.Report(new AutoCompressionProgress(
                        request.JobId,
                        currentState,
                        currentStage,
                        currentProgress,
                        currentSummary,
                        T(language, "run completed", "任务完成")));
                }

                var completed = new AutoCompressionResult(
                    request.JobId,
                    EncodingJobState.Completed,
                    0,
                    T(language, "Auto encode completed", "自动压制完成"),
                    log,
                    displayCommand,
                    backendCapabilities);
                completed = AutoCompressionProbeReport.Attach(completed, tempDirectory, request.Metric, language);
                return completed with { LogFilePath = await _logWriter.WriteAutoCompressionSidecarLogAsync(request, completed, probesLogPath) };
            }

            if (currentState != EncodingJobState.Failed)
            {
                currentState = EncodingJobState.Failed;
                currentStage = AutoCompressionExecutionStage.Failed;
                var summary = !string.IsNullOrWhiteSpace(lastFailureMessage)
                    ? lastFailureMessage
                    : LegacyAv1anCliFallbackRunner.LastMeaningfulLine(log);
                if (string.IsNullOrWhiteSpace(summary))
                {
                    summary = T(language, $"Auto encode failed (exit code {finalExitCode})", $"自动压制失败，退出代码 {finalExitCode}");
                }

                currentSummary = summary;
                progress?.Report(new AutoCompressionProgress(
                    request.JobId,
                    currentState,
                    currentStage,
                    currentProgress,
                    summary,
                    summary));
            }

            var failureSummary = !string.IsNullOrWhiteSpace(lastFailureMessage)
                ? lastFailureMessage
                : LegacyAv1anCliFallbackRunner.LastMeaningfulLine(log);
            if (string.IsNullOrWhiteSpace(failureSummary))
            {
                failureSummary = T(language, $"Auto encode failed (exit code {finalExitCode})", $"自动压制失败，退出代码 {finalExitCode}");
            }

            var failed = new AutoCompressionResult(
                request.JobId,
                EncodingJobState.Failed,
                finalExitCode,
                failureSummary,
                log,
                displayCommand,
                backendCapabilities);
            return failed with { LogFilePath = await _logWriter.WriteAutoCompressionSidecarLogAsync(request, failed, probesLogPath) };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            activeExecution?.Terminate();

            try
            {
                await ProcessExecutionMonitor.DrainAsync(CancellationToken.None, pumpOutput, pumpError);
            }
            catch (Exception ex)
            {
                WriteDiagnostic($"Structured auto compression job {request.JobId}: failed to drain process output after cancellation. {ex.GetType().Name}: {ex.Message}");
            }

            var log = logBuilder.ToString();
            progress?.Report(new AutoCompressionProgress(
                request.JobId,
                EncodingJobState.Cancelled,
                AutoCompressionExecutionStage.Cancelled,
                currentProgress,
                T(language, "Auto encode cancelled", "自动压制已取消"),
                T(language, "The task was cancelled.", "任务已取消。")));

            var cancelled = new AutoCompressionResult(
                request.JobId,
                EncodingJobState.Cancelled,
                -1,
                T(language, "Auto encode cancelled", "自动压制已取消"),
                log,
                displayCommand,
                backendCapabilities);
            return cancelled with { LogFilePath = await _logWriter.WriteAutoCompressionSidecarLogAsync(request, cancelled, Path.Combine(tempDirectory, "probes.log")) };
        }
        finally
        {
            _activeExecutions.TryRemove(request.JobId, out _);
            activeExecution?.Dispose();
            if (!preserveStagedOutput) ExecutionOutputStaging.CleanupStagedFile(stagedOutputPath, request.OutputPath, request.JobId, WriteDiagnostic);
            if (!preserveStagedOutput) LegacyAv1anCliFallbackRunner.CleanupJobTempDirectory(request, WriteDiagnostic);
        }
    }

    public string BuildDisplayCommand(AutoCompressionRequest request) =>
        BuildDisplayCommand(request, _legacyRunner.TryGetCachedSourceInfo(request));

    private string BuildDisplayCommand(AutoCompressionRequest request, SourceVideoInfo? sourceInfo)
    {
        var av1anPath = _toolLocator.ResolveAv1an();
        return
            $"{LegacyAv1anCliFallbackRunner.Quote(av1anPath)} " +
            $"{CommandLineDisplay.JoinArguments(LegacyAv1anCliFallbackRunner.BuildArgumentParts(request, LegacyAv1anCliFallbackRunner.GetTempDirectory(request), GetLanguage(), useStructuredProgress: true, sourceInfo: sourceInfo))}";
    }

    public void Abort(Guid jobId)
    {
        if (_activeExecutions.TryRemove(jobId, out var execution))
        {
            execution.Terminate();
            execution.Dispose();
        }

        _legacyRunner.Abort(jobId);
    }

    private async Task<ToolProbeResult> ProbeAv1anAsync(CancellationToken cancellationToken)
    {
        return await _toolProbeService.ProbeAsync(RegisteredToolKind.Av1an, cancellationToken);
    }

    private static async Task PumpAsync(
        StreamReader reader,
        Action<string> onLine,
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
                    FlushConsoleSegment(segmentBuilder, onLine);
                    continue;
                }

                if (!char.IsControl(character) || character == '\t')
                {
                    segmentBuilder.Append(character);
                }
            }
        }

        FlushConsoleSegment(segmentBuilder, onLine);
    }

    private static void FlushConsoleSegment(StringBuilder segmentBuilder, Action<string> onLine)
    {
        if (segmentBuilder.Length == 0)
        {
            return;
        }

        var normalized = ConsoleOutputLineNormalizer.Normalize(segmentBuilder.ToString());
        segmentBuilder.Clear();
        if (!string.IsNullOrWhiteSpace(normalized))
        {
            onLine(normalized);
        }
    }

    private static void EnsureProtocolSupportsRequest(
        Av1anCapabilitiesSnapshot? capabilities,
        AutoCompressionRequest request,
        AppLanguage language)
    {
        if (capabilities is null)
        {
            return;
        }

        if (capabilities.SupportedMetrics.Count > 0 && !capabilities.SupportedMetrics.Contains(request.Metric))
        {
            throw new InvalidOperationException(
                T(
                    language,
                    $"The current Av1an build does not support metric '{LegacyAv1anCliFallbackRunner.MapMetric(request.Metric)}'.",
                    $"当前 Av1an 版本不支持画质指标 '{LegacyAv1anCliFallbackRunner.MapMetric(request.Metric)}'。"));
        }

        if (capabilities.SupportedEncoders.Count > 0 && !capabilities.SupportedEncoders.Contains(request.EncoderKind))
        {
            throw new InvalidOperationException(
                T(
                    language,
                    $"The current Av1an build does not support encoder '{LegacyAv1anCliFallbackRunner.MapEncoder(request.EncoderKind, language)}'.",
                    $"当前 Av1an 版本不支持编码器 '{LegacyAv1anCliFallbackRunner.MapEncoder(request.EncoderKind, language)}'。"));
        }
    }

    private static AutoCompressionBackendCapabilities? CreateBackendCapabilities(Av1anCapabilitiesSnapshot? capabilities)
    {
        if (capabilities is null)
        {
            return null;
        }

        return new AutoCompressionBackendCapabilities(
            capabilities.Protocol,
            capabilities.BackendVersion,
            capabilities.SupportedMetrics
                .Select(metric => new AutoCompressionMetricCapability(metric, MetricAvailability.Supported))
                .ToArray(),
            capabilities.SupportedEncoders.ToArray(),
            capabilities.InterpolationMethods.ToArray(),
            capabilities.ProbingStatistics.ToArray());
    }

    private static string BuildRunningSummary(
        AppLanguage language,
        AutoCompressionExecutionStage stage,
        double? progressFraction)
    {
        var stageText = stage switch
        {
            AutoCompressionExecutionStage.InputProbing => T(language, "Input probing", "输入探测中"),
            AutoCompressionExecutionStage.SceneDetection => T(language, "Scene detection", "场景检测中"),
            AutoCompressionExecutionStage.ChunkPlanning => T(language, "Chunk planning", "分块规划中"),
            AutoCompressionExecutionStage.Probing => T(language, "Target probing", "目标探测中"),
            AutoCompressionExecutionStage.Encoding => T(language, "Encoding", "编码中"),
            AutoCompressionExecutionStage.Concatenating => T(language, "Finalizing", "收尾处理中"),
            _ => T(language, "Preparing", "预处理中")
        };

        return progressFraction is > 0
            ? $"{stageText} {progressFraction.Value:P0}"
            : stageText;
    }

    private void WriteDiagnostic(string message)
    {
        AppDiagnosticsLog.Write(_appPaths, nameof(StructuredAv1anRunner), message);
    }

    private AppLanguage GetLanguage() => _settingsService.Load().Language;

    private static string T(AppLanguage language, string en, string zh) =>
        language == AppLanguage.English ? en : zh;
}
