using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using FlowEncode.Application;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

internal sealed class ParallelVideoEncodingAv1anRunner
{
    private const string TempWorkspaceFolderName = ".flowencode-temp";
    private readonly ExternalToolLocator _toolLocator;
    private readonly EncodingJobLogWriter _logWriter;
    private readonly SourceVideoInfoProbe _sourceInfoProbe;
    private readonly IEncoderDiscoveryService _discoveryService;
    private readonly IAppSettingsService _settingsService;
    private readonly LocalAppPaths _appPaths;
    private readonly ConcurrentDictionary<Guid, ManagedProcessExecution> _activeExecutions = new();

    public ParallelVideoEncodingAv1anRunner(
        LocalAppPaths paths,
        IAppSettingsService settingsService,
        SourceVideoInfoProbe? sharedSourceInfoProbe = null,
        IEncoderDiscoveryService? discoveryService = null)
    {
        _appPaths = paths;
        _settingsService = settingsService;
        _toolLocator = new ExternalToolLocator(paths, settingsService);
        _logWriter = new EncodingJobLogWriter(paths, WriteDiagnostic);
        _sourceInfoProbe = sharedSourceInfoProbe ?? new SourceVideoInfoProbe(_toolLocator);
        _discoveryService = discoveryService ?? new LocalEncoderDiscoveryService(paths, settingsService);
    }

    public string BuildDisplayCommand(EncodingJobRequest request)
    {
        var parallelRequest = RequestValidation.CreateParallelVideoEncodingRequest(request);
        var av1anPath = _toolLocator.ResolveAv1an();
        var tempDirectory = GetTempDirectory(request);
        var sourceInfo = ProbeSourceInfo(
            request,
            includeSourceMetadata: true,
            required: false,
            cancellationToken: CancellationToken.None);
        return ParallelVideoAv1anArgumentBuilder
            .BuildCommand(parallelRequest, av1anPath, tempDirectory, request.OutputPath, sourceInfo)
            .DisplayCommand;
    }

    internal string BuildValidatedDisplayCommand(EncodingJobRequest request, CancellationToken token)
    {
        RequestValidation.ValidateEncodingJobRequest(request);
        var parallel = RequestValidation.CreateParallelVideoEncodingRequest(request);
        LegacyAv1anCliFallbackRunner.EnsureAv1anRuntimeReadyAsync(_toolLocator.ResolveAv1an(), GetLanguage(), token).GetAwaiter().GetResult();
        var source = ProbeSourceInfo(request, true, RequiresSourceMetadata(parallel), token, allowCached: false);
        var profile = new EncodingProfile(parallel.EncoderKind, "", "", parallel.Preset, parallel.Tune, parallel.Profile,
            RateControlMode.Crf, parallel.Crf, null, "mkv", parallel.VideoParameters, parallel.UhdParameters);
        if (profile.Kind == EncoderKind.SvtAv1)
        {
            EncoderRuntimeValidation.EnsureSvtAv1TenBit(profile, source);
        }
        var ffmpeg = _toolLocator.ResolveFfmpeg(); var ffprobe = _toolLocator.ResolveFfprobe();
        FfmpegCapabilityProbe.ValidatePair(ffmpeg, ffprobe, token);
        FfmpegCapabilityProbe.RequireVideo(ffmpeg, token);
        EncoderRuntimeValidation.Validate(ResolveEncoderForValidation(parallel.EncoderKind), ffprobe, profile, source, token);
        return ParallelVideoAv1anArgumentBuilder.BuildCommand(parallel, _toolLocator.ResolveAv1an(), GetTempDirectory(request), request.OutputPath, source).DisplayCommand;
    }

    public void Abort(Guid jobId)
    {
        if (_activeExecutions.TryRemove(jobId, out var execution))
        {
            execution.Terminate();
            execution.Dispose();
        }
    }

    public async Task<EncodingJobResult> RunAsync(
        EncodingJobRequest request,
        IProgress<EncodingJobProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var language = GetLanguage();
        RequestValidation.ValidateEncodingJobRequest(request);
        var parallelRequest = RequestValidation.CreateParallelVideoEncodingRequest(request);
        if (!File.Exists(request.SourcePath))
        {
            throw new FileNotFoundException(T(language, "Encoding source file was not found.", "未找到压制输入源文件。"), request.SourcePath);
        }

        var pipelineKind = request.PipelineKind == InputPipelineKind.Auto
            ? InputSourceSupport.ResolvePipelineKind(request.SourcePath)
            : request.PipelineKind;
        using var frozenInput = VapourSynthEncodingInput.Capture(request.SourcePath, pipelineKind, WriteDiagnostic);
        var executionRequest = frozenInput is null
            ? request
            : request with { SourcePath = frozenInput.ScriptPath, PipelineKind = pipelineKind };

        var av1anPath = _toolLocator.ResolveAv1an();
        await LegacyAv1anCliFallbackRunner.EnsureAv1anRuntimeReadyAsync(av1anPath, language, cancellationToken);

        var tempDirectory = GetTempDirectory(request);
        var stagedOutputPath = CreateStagedOutputPath(request, tempDirectory);

        var sourceInfo = ProbeSourceInfo(
            executionRequest,
            includeSourceMetadata: true,
            required: RequiresSourceMetadata(parallelRequest),
            cancellationToken,
            allowCached: false);

        var encoderProfile = new EncodingProfile(parallelRequest.EncoderKind, string.Empty, string.Empty,
            parallelRequest.Preset, parallelRequest.Tune, parallelRequest.Profile, RateControlMode.Crf,
            parallelRequest.Crf, null, "mkv", parallelRequest.VideoParameters, parallelRequest.UhdParameters);
        if (encoderProfile.Kind == EncoderKind.SvtAv1)
        {
            EncoderRuntimeValidation.EnsureSvtAv1TenBit(encoderProfile, sourceInfo);
        }

        var encoderPath = ResolveEncoderForValidation(parallelRequest.EncoderKind);
        var ffmpegPath = _toolLocator.ResolveFfmpeg();
        var ffprobePath = _toolLocator.ResolveFfprobe();
        FfmpegCapabilityProbe.ValidatePair(ffmpegPath, ffprobePath, cancellationToken);
        FfmpegCapabilityProbe.RequireVideo(ffmpegPath, cancellationToken);
        EncoderRuntimeValidation.Validate(encoderPath, ffprobePath, encoderProfile, sourceInfo, cancellationToken);
        var outputContract = VideoOutputContract.Resolve(encoderProfile, sourceInfo);
        var displayCommand = ParallelVideoAv1anArgumentBuilder.BuildCommand(
            parallelRequest,
            av1anPath,
            tempDirectory,
            request.OutputPath,
            sourceInfo).DisplayCommand;

        Directory.CreateDirectory(tempDirectory);
        var outputDirectory = Path.GetDirectoryName(request.OutputPath);
        if (!string.IsNullOrWhiteSpace(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        var rawLogPath = CreateTemporaryRawLogPath(request, tempDirectory);
        var av1anLogPath = CreateAv1anLogPath(request, tempDirectory);
        var executionCommand = ParallelVideoAv1anArgumentBuilder.BuildCommand(
            frozenInput is null ? parallelRequest : parallelRequest with { SourcePath = frozenInput.ScriptPath },
            av1anPath,
            tempDirectory,
            stagedOutputPath,
            sourceInfo,
            logFilePath: av1anLogPath);
        var visibleLogBuilder = new StringBuilder();
        var rawLogWriter = EncodingJobLogWriter.CreateRawLogWriter(rawLogPath);
        var rawLogWriterDisposed = false;
        var gate = new object();
        var currentState = EncodingJobState.Running;
        double? currentProgress = null;
        var currentSummary = T(language, "Av1an parallel encoding started", "Av1an 并行压制已启动");
        var outputFinalized = false;
        var preserveStagedOutput = false;
        var reportedFailure = false;
        var reportedCancellation = false;
        string? backendFailureMessage = null;
        var finalExitCode = -1;
        var startedAt = Stopwatch.GetTimestamp();

        void AppendLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            rawLogWriter.WriteLine(line);
            if (visibleLogBuilder.Length > 0)
            {
                visibleLogBuilder.AppendLine();
            }

            visibleLogBuilder.Append(line);
            EncodingJobLogWriter.TrimVisibleLogIfNeeded(visibleLogBuilder);
        }

        void AppendRawLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            rawLogWriter.WriteLine(line);
        }

        async Task CloseRawLogWriterAsync()
        {
            if (rawLogWriterDisposed)
            {
                return;
            }

            await rawLogWriter.FlushAsync();
            await rawLogWriter.DisposeAsync();
            rawLogWriterDisposed = true;
        }

        var lastReportAt = DateTimeOffset.MinValue;
        var reportInterval = TimeSpan.FromMilliseconds(150);
        string? lastProgressDetailLine = null;

        void HandleLine(string line)
        {
            var normalizedLine = ConsoleOutputLineNormalizer.Normalize(line);
            if (string.IsNullOrWhiteSpace(normalizedLine))
            {
                return;
            }

            EncodingJobProgress? update = null;
            lock (gate)
            {
                var now = DateTimeOffset.UtcNow;
                if (JsonlEventParser.TryParse(normalizedLine, out var parsedEvent) && parsedEvent is not null)
                {
                    var encoderLogLines = JsonlEventParser.BuildEncoderLogLines(parsedEvent);
                    foreach (var encoderLogLine in encoderLogLines)
                    {
                        if (!EncodingLogLineClassifier.IsTransientProgressLine(parallelRequest.EncoderKind, encoderLogLine))
                        {
                            AppendRawLine(encoderLogLine);
                        }
                    }

                    var eventProgress = JsonlEventParser.TryGetProgressFraction(parsedEvent);
                    if (eventProgress.HasValue)
                    {
                        currentProgress = currentProgress.HasValue
                            ? Math.Max(currentProgress.Value, eventProgress.Value)
                            : eventProgress.Value;
                    }

                    var detailLine = JsonlEventParser.BuildDetailLine(parsedEvent);
                    var isProgressTick = string.Equals(parsedEvent.Type, "encode_progress", StringComparison.Ordinal);
                    if (isProgressTick)
                    {
                        lastProgressDetailLine = detailLine;
                    }
                    else
                    {
                        AppendLine(detailLine);
                    }
                    var stage = JsonlEventParser.MapStage(parsedEvent.Type);
                    var isCriticalStage = false;
                    switch (stage)
                    {
                        case AutoCompressionExecutionStage.Failed:
                            reportedFailure = true;
                            backendFailureMessage = JsonlEventParser.TryGetFailureMessage(parsedEvent) ?? backendFailureMessage ?? detailLine;
                            if (!string.IsNullOrWhiteSpace(lastProgressDetailLine))
                            {
                                AppendRawLine($"[last progress] {lastProgressDetailLine}");
                                lastProgressDetailLine = null;
                            }
                            isCriticalStage = true;
                            break;
                        case AutoCompressionExecutionStage.Cancelled:
                            reportedCancellation = true;
                            if (!string.IsNullOrWhiteSpace(lastProgressDetailLine))
                            {
                                AppendRawLine($"[last progress] {lastProgressDetailLine}");
                                lastProgressDetailLine = null;
                            }
                            isCriticalStage = true;
                            break;
                        case AutoCompressionExecutionStage.Completed:
                            isCriticalStage = true;
                            break;
                    }
                    currentSummary = BuildRunningSummary(language, currentProgress);
                    if (!isProgressTick || isCriticalStage || now - lastReportAt >= reportInterval)
                    {
                        lastReportAt = now;
                        update = new EncodingJobProgress(
                            request.JobId,
                            currentState,
                            currentProgress,
                            currentSummary,
                            detailLine,
                            ShouldShowInLog: !isProgressTick);
                    }
                }
                else
                {
                    var isTransient = EncodingLogLineClassifier.IsNormalizedProgressLine(parallelRequest.EncoderKind, normalizedLine);
                    if (!isTransient)
                    {
                        AppendLine(normalizedLine);
                    }
                    else
                    {
                        lastProgressDetailLine = normalizedLine;
                    }
                    if (!isTransient || now - lastReportAt >= reportInterval)
                    {
                        lastReportAt = now;
                        update = new EncodingJobProgress(
                            request.JobId,
                            currentState,
                            currentProgress,
                            currentSummary,
                            normalizedLine,
                            ShouldShowInLog: !isTransient);
                    }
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

        try
        {
            progress?.Report(new EncodingJobProgress(
                request.JobId,
                EncodingJobState.Running,
                0.0,
                currentSummary,
                displayCommand));

            process = LegacyAv1anCliFallbackRunner.CreateProcess(
                av1anPath,
                executionCommand.Arguments,
                GetWorkingDirectory(request, av1anPath));
            var validatedToolDirectories = new[] { encoderPath, ffmpegPath, ffprobePath }
                .Select(Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase);
            process.StartInfo.Environment.TryGetValue("PATH", out var inheritedPath);
            process.StartInfo.Environment["PATH"] = string.Join(Path.PathSeparator, validatedToolDirectories)
                + Path.PathSeparator + inheritedPath;
            process.Start();
            activeExecution = new ManagedProcessExecution(
                message => WriteDiagnostic($"Parallel video encoding job {request.JobId}: {message}"),
                process);
            _activeExecutions[request.JobId] = activeExecution;

            pumpOutput = PumpAsync(process.StandardOutput, HandleLine, cancellationToken);
            pumpError = PumpAsync(process.StandardError, HandleLine, cancellationToken);

            await ProcessExecutionMonitor.WaitForExitAsync(process, cancellationToken, pumpOutput, pumpError);
            activeExecution.Terminate();
            await ProcessExecutionMonitor.DrainAsync(cancellationToken, pumpOutput, pumpError);
            finalExitCode = process.ExitCode;
            _activeExecutions.TryRemove(request.JobId, out _);

            await rawLogWriter.FlushAsync();
            var visibleLog = visibleLogBuilder.ToString();
            if (finalExitCode == 0 && !reportedFailure && !reportedCancellation)
            {
                try
                {
                    EncodedMediaVerifier.VerifyVideo(_toolLocator.ResolveFfprobe(), stagedOutputPath, outputContract, cancellationToken);
                    var completionSnapshot = BuildCompletionSnapshot(executionRequest, stagedOutputPath, startedAt, sourceInfo, cancellationToken);
                    var reportLine = BuildPostEncodeReportLine(language, completionSnapshot);
                    AppendLine(reportLine);
                    AppendAv1anFileLog(av1anLogPath, parallelRequest.EncoderKind, rawLogWriter, visibleLogBuilder);
                    await rawLogWriter.FlushAsync();
                    visibleLog = visibleLogBuilder.ToString();
                    FinalizeOutputFile(stagedOutputPath, request.OutputPath, request.JobId, request.OverwriteOutput);

                    currentProgress = 1.0;
                    progress?.Report(new EncodingJobProgress(
                        request.JobId,
                        EncodingJobState.Running,
                        currentProgress,
                        T(language, "Av1an parallel encoding finalizing", "Av1an 并行压制收尾中"),
                        reportLine,
                        completionSnapshot));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    preserveStagedOutput = true;
                    currentState = EncodingJobState.Failed;
                    var finalizationFailureSummary = T(
                        language,
                        $"Av1an output verification failed: {ex.Message}. Recovery file: {stagedOutputPath}",
                        $"Av1an 输出校验失败：{ex.Message}。恢复文件：{stagedOutputPath}");
                    AppendLine(finalizationFailureSummary);
                    await CloseRawLogWriterAsync();
                    visibleLog = visibleLogBuilder.ToString();
                    var outputFailureLogPath = await _logWriter.WriteSidecarLogAsync(request, displayCommand, currentState, finalExitCode, rawLogPath);
                    progress?.Report(new EncodingJobProgress(
                        request.JobId,
                        currentState,
                        currentProgress,
                        finalizationFailureSummary,
                        finalizationFailureSummary));

                    return new EncodingJobResult(
                        request.JobId,
                        currentState,
                        finalExitCode,
                        finalizationFailureSummary,
                        visibleLog,
                        outputFailureLogPath);
                }

                outputFinalized = true;
                currentState = EncodingJobState.Completed;
                currentProgress = 1.0;
                var summary = T(language, "Av1an parallel encoding completed", "Av1an 并行压制完成");
                await CloseRawLogWriterAsync();
                var sidecarLogPath = await _logWriter.WriteSidecarLogAsync(request, displayCommand, currentState, 0, rawLogPath);
                progress?.Report(new EncodingJobProgress(
                    request.JobId,
                    currentState,
                    currentProgress,
                    summary,
                    EncodingJobLogWriter.LastMeaningfulLine(visibleLog)));

                return new EncodingJobResult(
                    request.JobId,
                    currentState,
                    0,
                    summary,
                    visibleLog,
                    sidecarLogPath,
                    frozenInput?.Snapshot);
            }

            currentState = reportedCancellation && !reportedFailure ? EncodingJobState.Cancelled : EncodingJobState.Failed;
            var failureSummary = currentState == EncodingJobState.Cancelled
                ? T(language, "Av1an parallel encoding cancelled", "Av1an 并行压制已取消")
                : BuildFailureSummary(language, finalExitCode, visibleLog, backendFailureMessage);
            if (!string.IsNullOrWhiteSpace(lastProgressDetailLine))
            {
                AppendRawLine($"[last progress] {lastProgressDetailLine}");
                lastProgressDetailLine = null;
            }
            await CloseRawLogWriterAsync();
            var failedLogPath = await _logWriter.WriteSidecarLogAsync(request, displayCommand, currentState, finalExitCode, rawLogPath);
            progress?.Report(new EncodingJobProgress(
                request.JobId,
                currentState,
                currentProgress,
                failureSummary,
                EncodingJobLogWriter.LastMeaningfulLine(visibleLog)));

            return new EncodingJobResult(
                request.JobId,
                currentState,
                finalExitCode,
                failureSummary,
                visibleLog,
                failedLogPath);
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
                WriteDiagnostic($"Parallel video encoding job {request.JobId}: failed to drain process output after cancellation. {ex.GetType().Name}: {ex.Message}");
            }

            currentState = EncodingJobState.Cancelled;
            if (!string.IsNullOrWhiteSpace(lastProgressDetailLine))
            {
                AppendRawLine($"[last progress] {lastProgressDetailLine}");
                lastProgressDetailLine = null;
            }
            await CloseRawLogWriterAsync();
            var visibleLog = visibleLogBuilder.ToString();
            var sidecarLogPath = await _logWriter.WriteSidecarLogAsync(request, displayCommand, currentState, -1, rawLogPath);
            var summary = T(language, "Av1an parallel encoding cancelled", "Av1an 并行压制已取消");
            progress?.Report(new EncodingJobProgress(
                request.JobId,
                currentState,
                currentProgress,
                summary,
                T(language, "The task was cancelled.", "任务已取消。")));

            return new EncodingJobResult(
                request.JobId,
                currentState,
                -1,
                summary,
                visibleLog,
                sidecarLogPath);
        }
        finally
        {
            _activeExecutions.TryRemove(request.JobId, out _);
            activeExecution?.Dispose();
            process?.Dispose();
            await CloseRawLogWriterAsync();
            if (!outputFinalized && !preserveStagedOutput)
            {
                ExecutionOutputStaging.CleanupStagedFile(stagedOutputPath, request.OutputPath, request.JobId, WriteDiagnostic);
            }

            CleanupTemporaryRawLog(rawLogPath);
            CleanupTemporaryRawLog(av1anLogPath);
            if (!preserveStagedOutput) CleanupJobTempDirectory(tempDirectory);
        }
    }

    private static Task PumpAsync(StreamReader reader, Action<string> onLine, CancellationToken cancellationToken)
    {
        return ProcessOutputPump.PumpLinesAsync(
            reader,
            onLine,
            cancellationToken,
            new ProcessOutputPumpOptions(
                StripControlCharacters: true,
                NormalizeLine: ConsoleOutputLineNormalizer.Normalize));
    }

    private string ResolveEncoderForValidation(EncoderKind kind)
    {
        var setting = _settingsService.Load();
        return _discoveryService.ResolveEncoder(kind, EncoderArchitecture.X64, setting.PreferSystemEncoders)?.ExecutablePath
            ?? throw new FileNotFoundException($"{kind} was not found. / 未找到编码器 {kind}。");
    }

    private static string BuildRunningSummary(AppLanguage language, double? progressFraction)
    {
        return progressFraction is { } value
            ? T(language, $"Av1an parallel encoding {value:P0}", $"Av1an 并行压制中 {value:P0}")
            : T(language, "Av1an parallel encoding", "Av1an 并行压制中");
    }

    private static string BuildFailureSummary(AppLanguage language, int exitCode, string visibleLog, string? backendFailureMessage)
    {
        var lastLine = string.IsNullOrWhiteSpace(backendFailureMessage)
            ? EncodingJobLogWriter.LastMeaningfulLine(visibleLog)
            : backendFailureMessage;
        if (!string.IsNullOrWhiteSpace(lastLine))
        {
            return T(
                language,
                $"Av1an parallel encoding failed: {lastLine}",
                $"Av1an 并行压制失败：{lastLine}");
        }

        return T(
            language,
            $"Av1an parallel encoding failed (exit code {exitCode})",
            $"Av1an 并行压制失败，退出代码 {exitCode}");
    }

    private SourceVideoInfo? ProbeSourceInfo(
        EncodingJobRequest request,
        bool includeSourceMetadata,
        bool required,
        CancellationToken cancellationToken,
        bool allowCached = true)
    {
        if (!includeSourceMetadata)
        {
            return null;
        }

        try
        {
            var sourceInfo = _sourceInfoProbe.Probe(
                request.SourcePath,
                request.PipelineKind == InputPipelineKind.Auto
                    ? InputSourceSupport.ResolvePipelineKind(request.SourcePath)
                    : request.PipelineKind,
                cancellationToken: cancellationToken,
                allowCached: allowCached);

            if (sourceInfo is null && required)
            {
                throw new InvalidOperationException(T(
                    GetLanguage(),
                    "SVT-AV1 requires detectable source metadata. Make sure the current input can be recognized by ffprobe or vspipe.",
                    "SVT-AV1 需要可探测的源信息。请确保当前输入可被 ffprobe / vspipe 正常识别。"));
            }

            return sourceInfo;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (!required && IsOptionalSourceMetadataFailure(ex))
        {
            return null;
        }
    }

    private static bool IsOptionalSourceMetadataFailure(Exception ex) =>
        ex is InvalidOperationException or JsonException;

    private static bool RequiresSourceMetadata(ParallelVideoEncodingRequest request) =>
        (request.PipelineKind == InputPipelineKind.Auto
            ? InputSourceSupport.ResolvePipelineKind(request.SourcePath)
            : request.PipelineKind) != InputPipelineKind.RawYuvFile;

    internal static string GetTempDirectory(EncodingJobRequest request)
    {
        var outputDirectory = Path.GetDirectoryName(request.OutputPath);
        var baseDirectory = string.IsNullOrWhiteSpace(outputDirectory)
            ? Environment.CurrentDirectory
            : outputDirectory;
        return Path.Combine(baseDirectory, TempWorkspaceFolderName, "av1an-parallel", request.JobId.ToString("N"));
    }

    private static string CreateStagedOutputPath(EncodingJobRequest request, string tempDirectory)
    {
        return Path.Combine(tempDirectory, Path.GetFileName(request.OutputPath));
    }

    private EncodingProgressSnapshot BuildCompletionSnapshot(
        EncodingJobRequest request,
        string outputPath,
        long startedAt,
        SourceVideoInfo? sourceInfo,
        CancellationToken cancellationToken)
    {
        var elapsed = Stopwatch.GetElapsedTime(startedAt);
        if (sourceInfo is null)
        {
            try
            {
                var resolvedPipeline = request.PipelineKind == InputPipelineKind.Auto
                    ? InputSourceSupport.ResolvePipelineKind(request.SourcePath)
                    : request.PipelineKind;
                sourceInfo = _sourceInfoProbe.Probe(
                    request.SourcePath,
                    resolvedPipeline,
                    cancellationToken: cancellationToken,
                    allowCached: true);
            }
            catch (Exception ex)
            {
                WriteDiagnostic($"Failed to probe source info for parallel video completion report. {ex.GetType().Name}: {ex.Message}");
            }
        }

        var outputSizeBytes = File.Exists(outputPath)
            ? new FileInfo(outputPath).Length
            : (long?)null;
        var totalFrames = sourceInfo?.TotalFrames is > 0 ? sourceInfo.TotalFrames.Value : (long?)null;
        var effectiveFps = totalFrames is > 0 && elapsed.TotalSeconds > 0
            ? totalFrames.Value / elapsed.TotalSeconds
            : (double?)null;
        var durationSeconds = TryGetDurationSeconds(sourceInfo);
        var bitrateKbps = outputSizeBytes is > 0 && durationSeconds is > 0
            ? outputSizeBytes.Value * 8.0 / durationSeconds.Value / 1000.0
            : (double?)null;

        return new EncodingProgressSnapshot(
            totalFrames,
            totalFrames,
            effectiveFps,
            bitrateKbps,
            TimeSpan.Zero,
            outputSizeBytes);
    }

    private static string BuildPostEncodeReportLine(AppLanguage language, EncodingProgressSnapshot snapshot)
    {
        var frames = snapshot.TotalFrames?.ToString(CultureInfo.InvariantCulture) ?? "?";
        var fps = snapshot.FramesPerSecond is > 0
            ? snapshot.FramesPerSecond.Value.ToString("0.00", CultureInfo.InvariantCulture)
            : "--";
        var bitrate = snapshot.BitrateKbps is > 0
            ? snapshot.BitrateKbps.Value.ToString("0.00", CultureInfo.InvariantCulture)
            : "--";
        var size = snapshot.EstimatedFileSizeBytes is > 0
            ? FormatByteSize(snapshot.EstimatedFileSizeBytes.Value)
            : "--";

        return T(
            language,
            $"post-encode report: {frames} frames, {fps} fps, {bitrate} kb/s, output {size}",
            $"压制后报告：{frames} frames，{fps} fps，{bitrate} kb/s，输出 {size}");
    }

    private static double? TryGetDurationSeconds(SourceVideoInfo? sourceInfo)
    {
        if (sourceInfo?.TotalFrames is not > 0
            || sourceInfo.FpsNumerator is not > 0
            || sourceInfo.FpsDenominator is not > 0)
        {
            return null;
        }

        return sourceInfo.TotalFrames.Value * sourceInfo.FpsDenominator.Value / (double)sourceInfo.FpsNumerator.Value;
    }

    private static string FormatByteSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        var value = (double)Math.Max(0, bytes);
        var unitIndex = 0;
        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return unitIndex == 0
            ? $"{value:0} {units[unitIndex]}"
            : $"{value:0.##} {units[unitIndex]}";
    }

    internal static string CreateTemporaryRawLogPath(EncodingJobRequest request, string tempDirectory)
    {
        var directory = GetTemporaryLogDirectory(request, tempDirectory);
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, $"{request.JobId:N}.raw.log");
    }

    private static string CreateAv1anLogPath(EncodingJobRequest request, string tempDirectory)
    {
        var directory = GetTemporaryLogDirectory(request, tempDirectory);
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, $"{request.JobId:N}.av1an.log");
    }

    internal static string GetTemporaryLogDirectory(EncodingJobRequest request, string tempDirectory) =>
        Path.Combine(Path.GetDirectoryName(tempDirectory) ?? tempDirectory, "logs", request.JobId.ToString("N"));

    private void AppendAv1anFileLog(string av1anLogPath, EncoderKind encoderKind, StreamWriter rawLogWriter, StringBuilder visibleLogBuilder)
    {
        if (!File.Exists(av1anLogPath))
        {
            return;
        }

        try
        {
            rawLogWriter.WriteLine("--- AV1AN LOG ---");
            visibleLogBuilder.AppendLine("--- AV1AN LOG ---");
            foreach (var line in File.ReadLines(av1anLogPath))
            {
                if (string.IsNullOrWhiteSpace(line)
                    || EncodingLogLineClassifier.IsTransientProgressLine(encoderKind, line))
                {
                    continue;
                }

                rawLogWriter.WriteLine(line);
                visibleLogBuilder.AppendLine(line);
            }

            EncodingJobLogWriter.TrimVisibleLogIfNeeded(visibleLogBuilder);
        }
        catch (Exception ex)
        {
            WriteDiagnostic($"Failed to append Av1an log file '{av1anLogPath}'. {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static string GetWorkingDirectory(EncodingJobRequest request, string fileName)
    {
        var sourceDirectory = Path.GetDirectoryName(request.SourcePath);
        if (!string.IsNullOrWhiteSpace(sourceDirectory))
        {
            return sourceDirectory;
        }

        return Path.GetDirectoryName(fileName) ?? AppContext.BaseDirectory;
    }

    private static void FinalizeOutputFile(string stagedOutputPath, string finalOutputPath, Guid jobId, bool overwrite)
    {
        try
        {
            ExecutionOutputStaging.FinalizeFile(stagedOutputPath, finalOutputPath, jobId, overwrite);
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException($"Encoding completed but the output file could not be finalized: {finalOutputPath}", ex);
        }
    }

    private void CleanupJobTempDirectory(string tempDirectory)
    {
        BestEffortCleanup.DeleteDirectoryRecursively(
            tempDirectory,
            $"parallel video encoding temp directory '{tempDirectory}'",
            WriteDiagnostic);
        BestEffortCleanup.DeleteDirectoryIfEmpty(Path.GetDirectoryName(tempDirectory), WriteDiagnostic);
        BestEffortCleanup.DeleteDirectoryIfEmpty(Path.GetDirectoryName(Path.GetDirectoryName(tempDirectory)), WriteDiagnostic);
    }

    private void CleanupTemporaryRawLog(string path)
    {
        BestEffortCleanup.DeleteFile(
            path,
            $"temporary raw log '{path}'",
            WriteDiagnostic);
        BestEffortCleanup.DeleteDirectoryIfEmpty(Path.GetDirectoryName(path), WriteDiagnostic);
        BestEffortCleanup.DeleteDirectoryIfEmpty(Path.GetDirectoryName(Path.GetDirectoryName(path)), WriteDiagnostic);
    }

    private void WriteDiagnostic(string message)
    {
        AppDiagnosticsLog.Write(_appPaths, nameof(ParallelVideoEncodingAv1anRunner), message);
    }

    private AppLanguage GetLanguage() => _settingsService.Load().Language;

    private static string T(AppLanguage language, string en, string zh) =>
        language == AppLanguage.English ? en : zh;
}
