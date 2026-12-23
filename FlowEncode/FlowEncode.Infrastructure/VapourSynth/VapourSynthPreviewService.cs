using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FlowEncode.Application;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

[SupportedOSPlatform("windows")]
public sealed class VapourSynthPreviewService : IVapourSynthPreviewService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly LocalAppPaths _appPaths;
    private readonly IPreviewFrameTransportFactory _frameTransportFactory;
    private readonly IVapourSynthPreviewHostFactory _hostFactory;
    private readonly IToolProbeService? _toolProbeService;
    private readonly string _sessionRootPath;
    private readonly SemaphoreSlim _stateLock = new(1, 1);
    private readonly TimeSpan _closeTimeout = TimeSpan.FromSeconds(2);
    private readonly TimeSpan _killWaitTimeout = TimeSpan.FromSeconds(5);
    private readonly TimeSpan _responseTimeout;
    private readonly TimeSpan _sessionOpenTimeout;
    private static readonly string[] WarningTokens = ["warning", "warn"];
    private static readonly string[] ErrorTokens = ["error", "failed", "exception", "fatal"];
    private readonly StringBuilder _stderrBuffer = new();
    private IPreviewFrameTransportSession? _frameTransportSession;
    private IVapourSynthPreviewHostSession? _hostSession;
    private string? _activeSessionPath;
    private int _commandCounter;
    private int _sessionOpenRequestCount;
    private int _activeSessionState;
    private int _disposeStarted;
    private bool _stderrTracebackActive;
    private bool _disposed;

    public event EventHandler<VapourSynthPreviewLogEventArgs>? LogEmitted;

    public bool HasActiveSession => Volatile.Read(ref _sessionOpenRequestCount) > 0
        || Volatile.Read(ref _activeSessionState) != 0;

    public VapourSynthPreviewService(
        IToolProbeService toolProbeService,
        LocalAppPaths appPaths)
        : this(appPaths, new ProcessVapourSynthPreviewHostFactory(toolProbeService), new SharedMemoryPreviewFrameTransportFactory())
    {
        _toolProbeService = toolProbeService;
    }

    internal VapourSynthPreviewService(
        LocalAppPaths appPaths,
        IVapourSynthPreviewHostFactory hostFactory,
        IPreviewFrameTransportFactory? frameTransportFactory = null,
        string? sessionRootPath = null,
        TimeSpan? responseTimeout = null)
    {
        _appPaths = appPaths;
        _hostFactory = hostFactory;
        _responseTimeout = responseTimeout ?? TimeSpan.FromMinutes(2);
        _sessionOpenTimeout = responseTimeout ?? TimeSpan.FromMinutes(10);
        _frameTransportFactory = frameTransportFactory ?? new SharedMemoryPreviewFrameTransportFactory();
        _sessionRootPath = string.IsNullOrWhiteSpace(sessionRootPath)
            ? Path.Combine(appPaths.DataRootPath, "vapoursynth-preview")
            : sessionRootPath;
        Directory.CreateDirectory(_sessionRootPath);
    }

    public async Task<VapourSynthPreviewSessionInfo> OpenSessionAsync(
        VapourSynthPreviewOpenRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        Interlocked.Increment(ref _sessionOpenRequestCount);

        try
        {
            return await OpenSessionCoreAsync(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref _sessionOpenRequestCount);
        }
    }

    private async Task<VapourSynthPreviewSessionInfo> OpenSessionCoreAsync(
        VapourSynthPreviewOpenRequest request,
        CancellationToken cancellationToken)
    {
        // The host factory may run tool probes while this lock is held.
        await _stateLock.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

        try
        {
            ThrowIfDisposed();
            var normalizedSourceFilePath = NormalizeAbsolutePath(request.SourceFilePath);
            var normalizedWorkingDirectory = NormalizeWorkingDirectory(request.WorkingDirectory, normalizedSourceFilePath);

            await CloseHostCoreAsync().ConfigureAwait(false);

            var sessionPath = CreateSessionDirectory();
            _activeSessionPath = sessionPath;

            var startupPath = Path.Combine(sessionPath, "startup.json");
            var startupPayload = new StartupRequestDto(
                normalizedSourceFilePath,
                request.DisplayName,
                request.Content ?? string.Empty,
                normalizedWorkingDirectory);
            var startupJson = JsonSerializer.Serialize(startupPayload, JsonOptions);
            await File.WriteAllTextAsync(startupPath, startupJson, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);

            _hostSession = await _hostFactory.StartAsync(
                normalizedWorkingDirectory,
                startupPath,
                HostSession_StderrLineReceived,
                cancellationToken).ConfigureAwait(false);

            var response = await ReadResponseAsync(cancellationToken, _sessionOpenTimeout).ConfigureAwait(false);
            if (!string.Equals(response.Type, "ready", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(GetResponseErrorMessage(response)
                    ?? "Preview helper did not finish initialization.");
            }

            var outputs = response.Outputs?
                .Select(static output => new VapourSynthPreviewOutputInfo(
                    output.Index,
                    string.IsNullOrWhiteSpace(output.Name) ? $"Output {output.Index}" : output.Name,
                    output.Width,
                    output.Height,
                    output.TotalFrames,
                    output.FpsNumerator,
                    output.FpsDenominator,
                    string.IsNullOrWhiteSpace(output.FormatName) ? "Unknown" : output.FormatName,
                    output.BitsPerSample,
                    output.IsHdr,
                    string.IsNullOrWhiteSpace(output.HdrTransferName) ? null : output.HdrTransferName,
                    output.SubsamplingW,
                    output.SubsamplingH,
                    output.HasEmbeddedFrameInfo,
                    output.HasAlpha,
                    string.IsNullOrWhiteSpace(output.AlphaFormatName) ? null : output.AlphaFormatName,
                    output.AlphaBitsPerSample))
                .OrderBy(static output => output.Index)
                .ToArray()
                ?? [];

            if (outputs.Length == 0)
            {
                throw new InvalidOperationException("The script did not expose any video outputs.");
            }

            _frameTransportSession = _frameTransportFactory.CreateSession(GetMaximumFrameByteSize(outputs));
            Volatile.Write(ref _activeSessionState, 1);
            return new VapourSynthPreviewSessionInfo(
                outputs,
                response.HasCambi);
        }
        catch (Exception)
        {
            await CloseHostCoreAsync().ConfigureAwait(false);
            throw;
        }
        finally
        {
            _stateLock.Release();
        }
    }

    public Task<VapourSynthPreviewFrameData> RenderFrameAsync(
        int outputIndex,
        int frameNumber,
        byte[]? reusablePixelBuffer = null,
        CancellationToken cancellationToken = default) =>
        RenderFrameAsync(outputIndex, frameNumber, null, reusablePixelBuffer, cancellationToken);

    public async Task StopPlaybackAsync()
    {
        try
        {
            await _stateLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_hostSession is { HasExited: false } session)
                {
                    // One-way command serialized after any outstanding render.
                    await session.WriteLineAsync("""{"command":"stopPlayback"}""").ConfigureAwait(false);
                }
            }
            finally
            {
                _stateLock.Release();
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            Debug.WriteLine(ex);
        }
    }

    public async Task<VapourSynthPreviewFrameData> RenderFrameAsync(
        int outputIndex,
        int frameNumber,
        PreviewRenderOptions? renderOptions,
        byte[]? reusablePixelBuffer = null,
        CancellationToken cancellationToken = default,
        bool playback = false,
        bool secondary = false,
        bool includeProperties = true)
    {
        await _stateLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            ThrowIfDisposed();
            if (_hostSession is null || string.IsNullOrWhiteSpace(_activeSessionPath))
            {
                throw new InvalidOperationException("Preview session is not open.");
            }

            if (_frameTransportSession is null)
            {
                throw new InvalidOperationException("Preview frame transport is not ready.");
            }

            if (_hostSession.HasExited)
            {
                throw new InvalidOperationException(BuildHostFailureMessage(
                    "Preview helper exited unexpectedly before rendering a frame."));
            }

            var requestId = Interlocked.Increment(ref _commandCounter);
            var transportDescriptor = _frameTransportSession.Descriptor;
            var helperRenderStopwatch = Stopwatch.StartNew();
            var effectiveOptions = renderOptions ?? PreviewRenderOptions.Default;
            var command = new FrameCommandDto(
                "renderFrame",
                requestId,
                outputIndex,
                frameNumber,
                transportDescriptor.Kind,
                transportDescriptor.SharedMemoryName,
                transportDescriptor.CapacityBytes,
                effectiveOptions.IsDefault ? null : effectiveOptions.ToPlaneModeWireValue(),
                effectiveOptions.ToneMapHdr ? true : null,
                effectiveOptions.ToneMapHdr ? effectiveOptions.ToneMapTargetNits : null,
                effectiveOptions.SeparateFields ? true : null,
                effectiveOptions.LegalRangeAlert ? true : null,
                Math.Abs(effectiveOptions.SubpixelOffsetX) >= 0.0001 ? effectiveOptions.SubpixelOffsetX : null,
                Math.Abs(effectiveOptions.SubpixelOffsetY) >= 0.0001 ? effectiveOptions.SubpixelOffsetY : null,
                playback ? true : null,
                playback && secondary ? true : null,
                includeProperties ? null : false,
                effectiveOptions.AlphaMode == PreviewAlphaMode.None ? null : effectiveOptions.ToAlphaModeWireValue());
            var commandJson = JsonSerializer.Serialize(command, JsonOptions);
            HostResponseDto response;
            try
            {
                await _hostSession.WriteLineAsync(commandJson, cancellationToken).ConfigureAwait(false);
                response = await ReadResponseAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await CloseHostCoreAsync().ConfigureAwait(false);
                throw;
            }

            helperRenderStopwatch.Stop();
            if (string.Equals(response.Type, "error", StringComparison.Ordinal) && response.RequestId == requestId)
            {
                // Keep the host alive on single-frame decode/filter errors so the user can step to other frames.
                throw new InvalidOperationException(GetResponseErrorMessage(response)
                    ?? "Preview helper failed to render this frame.");
            }

            try
            {
                if (!string.Equals(response.Type, "frame", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(GetResponseErrorMessage(response)
                        ?? "Preview helper returned an invalid frame response.");
                }

                if (response.RequestId != requestId)
                {
                    throw new InvalidOperationException("Preview helper returned a mismatched frame response.");
                }

                var expectedPixelBytes = checked(response.Width * response.Height * 4);
                if (response.PixelBytes <= 0 || response.PixelBytes != expectedPixelBytes)
                {
                    throw new InvalidOperationException("Preview helper did not produce a frame buffer.");
                }

                var transportReadStopwatch = Stopwatch.StartNew();
                var pixels = await _frameTransportSession.ReadFrameAsync(
                    response.PixelBytes,
                    reusablePixelBuffer,
                    cancellationToken).ConfigureAwait(false);
                transportReadStopwatch.Stop();

                var properties = response.Properties?
                    .Select(static item => new VapourSynthPreviewFrameProperty(
                        item.Key ?? string.Empty,
                        item.Value ?? string.Empty))
                    .ToArray()
                    ?? [];

                return new VapourSynthPreviewFrameData(
                    response.OutputIndex,
                    response.FrameNumber,
                    response.Width,
                    response.Height,
                    pixels,
                    response.FrameType,
                    properties,
                    helperRenderStopwatch.Elapsed,
                    transportReadStopwatch.Elapsed);
            }
            catch
            {
                await CloseHostCoreAsync().ConfigureAwait(false);
                throw;
            }
        }
        finally
        {
            _stateLock.Release();
        }
    }

    public async Task<PreviewTemporalAlignmentResult> AutoAlignTemporalAsync(
        int outputIndexA,
        int outputIndexB,
        int anchorFrameA,
        int baseFrameB,
        int initialOffset = 0,
        int searchRadius = 120,
        bool verifyMultiAnchor = true,
        string syncMode = "time",
        CancellationToken cancellationToken = default)
    {
        await _stateLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            EnsureActiveHost();
            var requestId = Interlocked.Increment(ref _commandCounter);
            var command = new TemporalAlignCommandDto(
                "autoAlignTemporal",
                requestId,
                outputIndexA,
                outputIndexB,
                anchorFrameA,
                baseFrameB,
                initialOffset,
                searchRadius,
                verifyMultiAnchor,
                string.IsNullOrWhiteSpace(syncMode) ? "time" : syncMode);
            var response = await SendCommandAndReadResponseAsync(command, requestId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(response.Type, "temporalAlignment", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(GetResponseErrorMessage(response)
                    ?? "Preview helper failed to compute temporal alignment.");
            }

            return new PreviewTemporalAlignmentResult(
                response.FrameOffset,
                response.Confidence,
                response.HasDrift,
                response.DriftSummary,
                response.ElapsedMs);
        }
        finally
        {
            _stateLock.Release();
        }
    }

    public async Task<PreviewSpatialAlignmentResult> AutoAlignSpatialAsync(
        int outputIndexA,
        int outputIndexB,
        int frameNumberA,
        int frameNumberB,
        CancellationToken cancellationToken = default)
    {
        await _stateLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            EnsureActiveHost();
            var requestId = Interlocked.Increment(ref _commandCounter);
            var command = new SpatialAlignCommandDto(
                "autoAlignSpatial",
                requestId,
                outputIndexA,
                outputIndexB,
                frameNumberA,
                frameNumberB);
            var response = await SendCommandAndReadResponseAsync(command, requestId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(response.Type, "spatialAlignment", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(GetResponseErrorMessage(response)
                    ?? "Preview helper failed to compute spatial alignment.");
            }

            return new PreviewSpatialAlignmentResult(
                response.OffsetX,
                response.OffsetY,
                response.Confidence,
                response.ElapsedMs);
        }
        finally
        {
            _stateLock.Release();
        }
    }

    public async Task<PreviewPixelSampleResult> SamplePixelAsync(
        int outputIndex,
        int frameNumber,
        int x,
        int y,
        bool separateFields = false,
        double subpixelOffsetX = 0.0,
        double subpixelOffsetY = 0.0,
        CancellationToken cancellationToken = default)
    {
        await _stateLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            EnsureActiveHost();
            var requestId = Interlocked.Increment(ref _commandCounter);
            var command = new SamplePixelCommandDto(
                "samplePixel",
                requestId,
                outputIndex,
                frameNumber,
                x,
                y,
                separateFields,
                subpixelOffsetX,
                subpixelOffsetY);
            var response = await SendCommandAndReadResponseAsync(command, requestId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(response.Type, "pixelSample", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(GetResponseErrorMessage(response)
                    ?? "Preview helper failed to sample pixel.");
            }

            return new PreviewPixelSampleResult(
                response.X,
                response.Y,
                string.IsNullOrWhiteSpace(response.ColorFamily) ? "UNKNOWN" : response.ColorFamily,
                response.BitsPerSample,
                string.IsNullOrWhiteSpace(response.Plane0Name) ? "P0" : response.Plane0Name,
                response.Plane0Raw,
                response.Plane0Normalized,
                response.Plane1Name,
                response.Plane1Raw,
                response.Plane1Normalized,
                response.Plane2Name,
                response.Plane2Raw,
                response.Plane2Normalized,
                response.AlphaRaw,
                response.AlphaNormalized,
                response.AlphaBitsPerSample);
        }
        finally
        {
            _stateLock.Release();
        }
    }

    public async Task<PreviewExportFramesResult> ExportFramesAsync(
        IReadOnlyList<PreviewExportFrameRequestItem> items,
        PreviewRenderOptions? renderOptions = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            return new PreviewExportFramesResult(0, 0, "none");
        }

        await _stateLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            EnsureActiveHost();
            var requestId = Interlocked.Increment(ref _commandCounter);
            var opts = renderOptions ?? PreviewRenderOptions.Default;
            var command = new ExportFramesCommandDto(
                "exportFrames",
                requestId,
                items.Select(static i => new ExportFrameItemDto(
                    i.OutputIndex,
                    i.TargetFrameNumber,
                    i.FilePath,
                    i.SubpixelOffsetX,
                    i.SubpixelOffsetY,
                    i.FrameInfoTitle)).ToArray(),
                opts.ToPlaneModeWireValue(),
                opts.ToneMapHdr,
                opts.ToneMapTargetNits,
                opts.SeparateFields);
            var response = await SendCommandAndReadResponseAsync(command, requestId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(response.Type, "exportFrames", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(GetResponseErrorMessage(response)
                    ?? "Preview helper failed to export frames.");
            }

            return new PreviewExportFramesResult(
                response.ExportedCount,
                response.ElapsedMs,
                string.IsNullOrWhiteSpace(response.EncoderUsed) ? "png" : response.EncoderUsed,
                response.FrameTypes?.ToArray(),
                response.SkippedFrameInfoCount);
        }
        finally
        {
            _stateLock.Release();
        }
    }

    public async Task<PreviewComparisonFrameSelectionResult> SelectComparisonFramesAsync(
        PreviewComparisonFrameSelectionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _stateLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            EnsureActiveHost();
            var requestId = Interlocked.Increment(ref _commandCounter);
            var targets = (request.Targets ?? [])
                .Select(static t => new ComparisonFrameTargetDto(t.OutputIndex, t.FrameOffset))
                .ToArray();
            var pictureTypes = (request.PictureTypes ?? ["B"])
                .Where(static pt => !string.IsNullOrWhiteSpace(pt))
                .Select(static pt => pt.Trim().ToUpperInvariant())
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var command = new SelectComparisonFramesCommandDto(
                "selectComparisonFrames",
                requestId,
                request.PrimaryOutputIndex,
                targets,
                Math.Max(0, request.StartFrame),
                Math.Max(0, request.EndFrame),
                Math.Max(0, request.NormalCount),
                Math.Max(0, request.DarkCount),
                Math.Max(0, request.LightCount),
                pictureTypes.Length == 0 ? ["I", "P", "B"] : pictureTypes,
                request.RequireSamePictureType,
                request.SkipCombed,
                string.IsNullOrWhiteSpace(request.SyncMode) ? "time" : request.SyncMode,
                string.IsNullOrWhiteSpace(request.Seed) ? null : request.Seed.Trim(),
                request.ExcludeFrames?.ToArray() ?? [],
                Math.Clamp(request.MaxAttemptsPerFrame, 5, 500));

            var response = await SendCommandAndReadResponseAsync(command, requestId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(response.Type, "comparisonFrameSelection", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(GetResponseErrorMessage(response)
                    ?? "Preview helper failed to select comparison frames.");
            }

            var selected = response.Frames?
                .Select(static item =>
                {
                    var outputTypes = new Dictionary<int, string>();
                    if (item.OutputPictureTypes is not null)
                    {
                        foreach (var (key, value) in item.OutputPictureTypes)
                        {
                            if (int.TryParse(key, out var outputIdx) && !string.IsNullOrWhiteSpace(value))
                            {
                                outputTypes[outputIdx] = value.Trim().ToUpperInvariant();
                            }
                        }
                    }

                    return new PreviewSelectedComparisonFrame(
                        item.FrameNumber,
                        string.IsNullOrWhiteSpace(item.Category) ? "random" : item.Category,
                        string.IsNullOrWhiteSpace(item.PrimaryPictureType) ? null : item.PrimaryPictureType.Trim().ToUpperInvariant(),
                        outputTypes,
                        item.LumaAverage);
                })
                .ToArray()
                ?? [];

            return new PreviewComparisonFrameSelectionResult(
                selected,
                response.RequestedCount,
                response.SelectedCount,
                response.ProbedCount,
                response.ElapsedMs,
                response.OutputsMissingPictureType?.ToArray() ?? [],
                response.NoPictureTypeMetadata);
        }
        finally
        {
            _stateLock.Release();
        }
    }

    public async Task<PreviewWorstFrameScanResult> ScanWorstFramesAsync(
        int outputIndexA,
        int outputIndexB,
        IReadOnlyList<int> sampleFramesA,
        IReadOnlyList<int> sampleFramesB,
        string metric = "xpsnr",
        int topN = 15,
        double subpixelOffsetX = 0.0,
        double subpixelOffsetY = 0.0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sampleFramesA);
        ArgumentNullException.ThrowIfNull(sampleFramesB);
        await _stateLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            EnsureActiveHost();
            var requestId = Interlocked.Increment(ref _commandCounter);
            var command = new ScanWorstFramesCommandDto(
                "scanWorstFrames",
                requestId,
                outputIndexA,
                outputIndexB,
                sampleFramesA.ToArray(),
                sampleFramesB.ToArray(),
                string.IsNullOrWhiteSpace(metric) ? "xpsnr" : metric,
                Math.Clamp(topN, 1, 50),
                subpixelOffsetX,
                subpixelOffsetY);
            var response = await SendCommandAndReadResponseAsync(command, requestId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(response.Type, "worstFrames", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(GetResponseErrorMessage(response)
                    ?? "Preview helper failed to scan worst frames.");
            }

            var entries = response.WorstFrames?
                .Select(static item => new PreviewWorstFrameEntry(
                    item.FrameNumber,
                    item.SecondaryFrameNumber,
                    item.Score,
                    item.FrameType))
                .ToArray()
                ?? [];

            return new PreviewWorstFrameScanResult(
                string.IsNullOrWhiteSpace(response.MetricUsed) ? metric : response.MetricUsed,
                string.IsNullOrWhiteSpace(response.BackendUsed) ? "cpu" : response.BackendUsed,
                response.SampledCount,
                response.MedianScore,
                response.P10Score,
                response.MinScore,
                response.ElapsedMs,
                entries,
                response.HigherIsWorse,
                string.IsNullOrWhiteSpace(response.FallbackReason) ? null : response.FallbackReason);
        }
        finally
        {
            _stateLock.Release();
        }
    }

    public async Task<PreviewAutoCropResult> AutoDetectCropAsync(
        int outputIndex,
        int sampleCount = 24,
        CancellationToken cancellationToken = default)
    {
        await _stateLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            EnsureActiveHost();
            var requestId = Interlocked.Increment(ref _commandCounter);
            var command = new AutoCropCommandDto(
                "autoDetectCrop",
                requestId,
                outputIndex,
                Math.Clamp(sampleCount, 3, 48));
            var response = await SendCommandAndReadResponseAsync(command, requestId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(response.Type, "autoCrop", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(GetResponseErrorMessage(response)
                    ?? "Preview helper failed to detect crop bounds.");
            }

            return new PreviewAutoCropResult(
                response.CropLeft,
                response.CropTop,
                response.CropRight,
                response.CropBottom,
                response.SampledCount,
                response.ElapsedMs,
                response.CropRepair);
        }
        finally
        {
            _stateLock.Release();
        }
    }

    public async Task<PreviewRepairAnalysisResult> AnalyzeRepairsAsync(
        int outputIndex,
        CancellationToken cancellationToken = default,
        string? mediaSource = null,
        bool deep = false,
        string? playlistPath = null)
    {
        var ffmpegTask = deep ? Task.FromResult<string?>(null) : FindMediaToolAsync(RegisteredToolKind.Ffmpeg, cancellationToken);
        var ffprobeTask = mediaSource is null ? Task.FromResult<string?>(null) : FindMediaToolAsync(RegisteredToolKind.Ffprobe, cancellationToken);
        await Task.WhenAll(ffmpegTask, ffprobeTask).ConfigureAwait(false);
        await _stateLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            EnsureActiveHost();
            var requestId = Interlocked.Increment(ref _commandCounter);
            var command = new RepairScanCommandDto("analyzeRepairs", requestId, outputIndex, deep, mediaSource,
                await ffmpegTask.ConfigureAwait(false), await ffprobeTask.ConfigureAwait(false), playlistPath);
            var response = await SendCommandAndReadResponseAsync(command, requestId, cancellationToken).ConfigureAwait(false);
            if (!string.Equals(response.Type, "repairAnalysis", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(GetResponseErrorMessage(response) ?? "Preview helper failed to analyze repairs.");
            }

            var suggestions = response.Suggestions ?? [];
            string? bandingFailure = null;
            if (!deep)
            {
                try
                {
                    // Keep the other findings if the optional native CAMBI filter terminates the helper.
                    var bandingRequestId = Interlocked.Increment(ref _commandCounter);
                    var banding = await SendCommandAndReadResponseAsync(
                        new RepairBandingCommandDto("analyzeRepairBanding", bandingRequestId), bandingRequestId, cancellationToken).ConfigureAwait(false);
                    bandingFailure = banding.Type == "repairBanding"
                        ? banding.BandingScanFailure
                        : GetResponseErrorMessage(banding) ?? "Preview helper failed to analyze banding.";
                    if (banding.Type == "repairBanding" && banding.Suggestions is { } bandingSuggestions)
                    {
                        suggestions.AddRange(bandingSuggestions);
                    }
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
                {
                    bandingFailure = ex.Message;
                }
            }

            return new PreviewRepairAnalysisResult(response.SampledCount, response.VariableCrop, bandingFailure, suggestions,
                response.ChapterCount, response.WindowCount, response.HasPgs, response.FieldScanFailure, response.Deep, response.Truncated,
                response.PlaylistSeamCount, response.PlaylistMismatch);
        }
        finally
        {
            _stateLock.Release();
        }
    }

    public async Task<IReadOnlyList<PreviewEmbeddedChapter>> ReadEmbeddedChaptersAsync(
        string mediaFilePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(mediaFilePath) || !File.Exists(mediaFilePath))
        {
            return [];
        }

        var ffprobePath = await FindMediaToolAsync(RegisteredToolKind.Ffprobe, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(ffprobePath) || !File.Exists(ffprobePath))
        {
            return [];
        }

        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = ffprobePath,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                }
            };
            process.StartInfo.ArgumentList.Add("-v");
            process.StartInfo.ArgumentList.Add("error");
            process.StartInfo.ArgumentList.Add("-show_chapters");
            process.StartInfo.ArgumentList.Add("-of");
            process.StartInfo.ArgumentList.Add("json");
            process.StartInfo.ArgumentList.Add("-i");
            process.StartInfo.ArgumentList.Add(mediaFilePath);

            if (!process.Start())
            {
                return [];
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));
            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
            try
            {
                await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                }
                throw;
            }
            var stdout = await stdoutTask.ConfigureAwait(false);
            _ = await stderrTask.ConfigureAwait(false);
            if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(stdout))
            {
                return [];
            }

            using var doc = JsonDocument.Parse(stdout);
            if (!doc.RootElement.TryGetProperty("chapters", out var chaptersElement)
                || chaptersElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var chapters = new List<PreviewEmbeddedChapter>();
            var index = 0;
            foreach (var item in chaptersElement.EnumerateArray())
            {
                index++;
                if (!item.TryGetProperty("start_time", out var startProp))
                {
                    continue;
                }

                var startRaw = startProp.ValueKind == JsonValueKind.String
                    ? startProp.GetString()
                    : startProp.GetRawText();
                if (!double.TryParse(startRaw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds)
                    || double.IsNaN(seconds)
                    || double.IsInfinity(seconds)
                    || seconds < 0)
                {
                    continue;
                }

                string? title = null;
                if (item.TryGetProperty("tags", out var tags)
                    && tags.ValueKind == JsonValueKind.Object
                    && tags.TryGetProperty("title", out var titleProp)
                    && titleProp.ValueKind == JsonValueKind.String)
                {
                    title = titleProp.GetString()?.Trim();
                }

                chapters.Add(new PreviewEmbeddedChapter(
                    string.IsNullOrWhiteSpace(title) ? $"Chapter {index:D2}" : title,
                    TimeSpan.FromSeconds(seconds)));
            }

            return chapters
                .OrderBy(static c => c.StartTime)
                .ToArray();
        }
        catch
        {
            return [];
        }
    }

    private async Task<string?> FindMediaToolAsync(RegisteredToolKind tool, CancellationToken cancellationToken)
    {
        if (_toolProbeService is null)
        {
            return null;
        }
        var result = await _toolProbeService.ProbeAsync(tool, cancellationToken).ConfigureAwait(false);
        return result.IsReady ? result.ExecutablePath : null;
    }

    private async Task<HostResponseDto> SendCommandAndReadResponseAsync<TCommand>(
        TCommand command,
        int requestId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _hostSession!.WriteLineAsync(JsonSerializer.Serialize(command, JsonOptions), cancellationToken).ConfigureAwait(false);
            HostResponseDto response;
            do
            {
                response = await ReadResponseAsync(cancellationToken).ConfigureAwait(false);
            } while (response.RequestId == requestId && string.Equals(response.Type, "repairProgress", StringComparison.Ordinal));
            if (response.RequestId != requestId)
            {
                throw new InvalidOperationException($"Preview helper returned a mismatched response (expected {requestId}, got {response.RequestId}).");
            }

            return response;
        }
        catch
        {
            await CloseHostCoreAsync().ConfigureAwait(false);
            throw;
        }
    }

    private void EnsureActiveHost()
    {
        if (_hostSession is null || string.IsNullOrWhiteSpace(_activeSessionPath))
        {
            throw new InvalidOperationException("Preview session is not open.");
        }

        if (_hostSession.HasExited)
        {
            throw new InvalidOperationException(BuildHostFailureMessage(
                "Preview helper exited unexpectedly."));
        }
    }

    public async Task CloseSessionAsync(CancellationToken cancellationToken = default)
    {
        await _stateLock.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            await CloseHostCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _stateLock.Release();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeStarted, 1) != 0)
        {
            return;
        }

        _stateLock.Wait();
        try
        {
            _disposed = true;
            CloseHostCoreAsync().GetAwaiter().GetResult();
        }
        finally
        {
            _stateLock.Release();
            _stateLock.Dispose();
        }
    }

    private void HostSession_StderrLineReceived(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        lock (_stderrBuffer)
        {
            if (_stderrBuffer.Length > 0)
            {
                _stderrBuffer.AppendLine();
            }

            _stderrBuffer.Append(line);
        }

        EmitLog(
            ClassifyHelperStderrLine(line),
            "helper",
            line);
    }

    private async Task<HostResponseDto> ReadResponseAsync(
        CancellationToken cancellationToken,
        TimeSpan? timeoutOverride = null)
    {
        using var responseCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        responseCancellation.CancelAfter(timeoutOverride ?? _responseTimeout);
        try
        {
            return await ReadResponseCoreAsync(responseCancellation.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException(BuildHostFailureMessage("Preview helper response timed out / 预览辅助进程响应超时。"));
        }
    }

    private async Task<HostResponseDto> ReadResponseCoreAsync(CancellationToken cancellationToken)
    {
        if (_hostSession is null)
        {
            throw new InvalidOperationException("Preview helper output is unavailable.");
        }

        while (true)
        {
            var line = await _hostSession.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(line))
            {
                throw new InvalidOperationException(BuildHostFailureMessage(
                    "Preview helper returned no response."));
            }

            var response = JsonSerializer.Deserialize<HostResponseDto>(line, JsonOptions);
            if (response is null)
            {
                throw new InvalidOperationException("Preview helper returned invalid JSON.");
            }

            if (string.Equals(response.Type, "log", StringComparison.OrdinalIgnoreCase))
            {
                EmitLog(
                    MapLogLevel(response.Level),
                    string.IsNullOrWhiteSpace(response.Source) ? "helper" : response.Source,
                    response.Message ?? string.Empty);
                continue;
            }

            return response;
        }
    }

    private async Task CloseHostCoreAsync()
    {
        var session = _hostSession;
        if (session is not null)
        {
            try
            {
                if (!session.HasExited)
                {
                    var closeJson = JsonSerializer.Serialize(new CloseCommandDto("close"), JsonOptions);
                    using var timeoutCancellationTokenSource = new CancellationTokenSource(_closeTimeout);
                    await session.WriteLineAsync(closeJson, timeoutCancellationTokenSource.Token).ConfigureAwait(false);
                    await session.WaitForExitAsync(timeoutCancellationTokenSource.Token).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                WriteDiagnostic($"Preview helper graceful shutdown failed for PID {session.ProcessId}. {ex.GetType().Name}: {ex.Message}");

                try
                {
                    if (!session.HasExited)
                    {
                        session.Kill(entireProcessTree: true);
                        using var killTimeoutCancellationTokenSource = new CancellationTokenSource(_killWaitTimeout);
                        await session.WaitForExitAsync(killTimeoutCancellationTokenSource.Token).ConfigureAwait(false);
                    }
                }
                catch (Exception killEx)
                {
                    WriteDiagnostic($"Preview helper forced shutdown failed for PID {session.ProcessId}. {killEx.GetType().Name}: {killEx.Message}");
                }
            }

            session.Dispose();
        }

        _hostSession = null;
        Volatile.Write(ref _activeSessionState, 0);
        _frameTransportSession?.Dispose();
        _frameTransportSession = null;
        _commandCounter = 0;
        _stderrTracebackActive = false;

        if (!string.IsNullOrWhiteSpace(_activeSessionPath))
        {
            BestEffortCleanup.DeleteDirectoryRecursively(
                _activeSessionPath,
                $"preview session directory '{_activeSessionPath}'",
                WriteDiagnostic);
            _activeSessionPath = null;
        }

        lock (_stderrBuffer)
        {
            _stderrBuffer.Clear();
        }
    }

    private string CreateSessionDirectory()
    {
        var sessionPath = Path.Combine(_sessionRootPath, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sessionPath);
        return sessionPath;
    }

    private string NormalizeWorkingDirectory(string? workingDirectory, string? sourceFilePath)
    {
        var normalizedWorkingDirectory = NormalizeAbsolutePath(workingDirectory);
        if (!string.IsNullOrWhiteSpace(normalizedWorkingDirectory) && Directory.Exists(normalizedWorkingDirectory))
        {
            return normalizedWorkingDirectory;
        }

        var sourceDirectory = !string.IsNullOrWhiteSpace(sourceFilePath)
            ? Path.GetDirectoryName(sourceFilePath)
            : null;
        if (!string.IsNullOrWhiteSpace(sourceDirectory) && Directory.Exists(sourceDirectory))
        {
            return sourceDirectory;
        }

        var fallbackDirectory = Path.Combine(_sessionRootPath, "cache");
        Directory.CreateDirectory(fallbackDirectory);
        return fallbackDirectory;
    }

    private static string? NormalizeAbsolutePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(path);
        }
        catch
        {
            return path;
        }
    }

    private void WriteDiagnostic(string message)
    {
        AppDiagnosticsLog.Write(_appPaths, nameof(VapourSynthPreviewService), message);
    }

    private string BuildHostFailureMessage(string fallbackMessage)
    {
        lock (_stderrBuffer)
        {
            return _stderrBuffer.Length == 0
                ? fallbackMessage
                : $"{fallbackMessage} {_stderrBuffer}";
        }
    }

    private static string? GetResponseErrorMessage(HostResponseDto response)
    {
        return string.IsNullOrWhiteSpace(response.Message)
            ? null
            : response.Message;
    }

    private void EmitLog(
        VapourSynthPreviewLogLevel level,
        string source,
        string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        var normalizedMessage = message
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');
        var normalizedSource = string.IsNullOrWhiteSpace(source) ? "preview" : source.Trim();

        foreach (var line in normalizedMessage.Split('\n'))
        {
            var trimmedLine = ConsoleOutputLineNormalizer.Normalize(line);
            if (string.IsNullOrWhiteSpace(trimmedLine))
            {
                continue;
            }

            LogEmitted?.Invoke(
                this,
                new VapourSynthPreviewLogEventArgs(
                    new VapourSynthPreviewLogEntry(
                        DateTimeOffset.Now,
                        level,
                        normalizedSource,
                        trimmedLine)));
        }
    }

    private static VapourSynthPreviewLogLevel MapLogLevel(string? level)
    {
        return level?.Trim().ToLowerInvariant() switch
        {
            "warning" or "warn" => VapourSynthPreviewLogLevel.Warning,
            "error" => VapourSynthPreviewLogLevel.Error,
            _ => VapourSynthPreviewLogLevel.Information
        };
    }

    private VapourSynthPreviewLogLevel ClassifyHelperStderrLine(string line)
    {
        var normalizedLine = line.Trim();
        if (normalizedLine.Length == 0)
        {
            return VapourSynthPreviewLogLevel.Information;
        }

        if (normalizedLine.Contains("traceback", StringComparison.OrdinalIgnoreCase))
        {
            _stderrTracebackActive = true;
            return VapourSynthPreviewLogLevel.Error;
        }

        if (_stderrTracebackActive)
        {
            return VapourSynthPreviewLogLevel.Error;
        }

        if (ContainsAny(normalizedLine, WarningTokens))
        {
            return VapourSynthPreviewLogLevel.Warning;
        }

        if (ContainsAny(normalizedLine, ErrorTokens))
        {
            return VapourSynthPreviewLogLevel.Error;
        }

        return VapourSynthPreviewLogLevel.Information;
    }

    private static bool ContainsAny(string line, params string[] tokens)
    {
        foreach (var token in tokens)
        {
            if (line.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed || Volatile.Read(ref _disposeStarted) != 0, nameof(VapourSynthPreviewService));
    }

    private static int GetMaximumFrameByteSize(IReadOnlyList<VapourSynthPreviewOutputInfo> outputs)
    {
        var maxSize = 0;
        foreach (var output in outputs)
        {
            var outputBytes = checked(output.Width * output.Height * 4);
            if (outputBytes > maxSize)
            {
                maxSize = outputBytes;
            }
        }

        return Math.Max(1, maxSize);
    }

    private sealed record StartupRequestDto(
        string? SourceFilePath,
        string DisplayName,
        string Content,
        string WorkingDirectory);

    private sealed record FrameCommandDto(
        string Command,
        int RequestId,
        int OutputIndex,
        int FrameNumber,
        string TransportKind,
        string SharedMemoryName,
        int SharedMemoryCapacity,
        string? PlaneMode = null,
        bool? ToneMapHdr = null,
        double? ToneMapTargetNits = null,
        bool? SeparateFields = null,
        bool? LegalRangeAlert = null,
        double? SubpixelOffsetX = null,
        double? SubpixelOffsetY = null,
        bool? Playback = null,
        bool? Secondary = null,
        bool? IncludeProperties = null,
        string? AlphaMode = null);

    private sealed record TemporalAlignCommandDto(
        string Command,
        int RequestId,
        int OutputIndexA,
        int OutputIndexB,
        int AnchorFrameA,
        int BaseFrameB,
        int InitialOffset,
        int SearchRadius,
        bool VerifyMultiAnchor,
        string SyncMode);

    private sealed record SpatialAlignCommandDto(
        string Command,
        int RequestId,
        int OutputIndexA,
        int OutputIndexB,
        int FrameNumberA,
        int FrameNumberB);

    private sealed record SamplePixelCommandDto(
        string Command,
        int RequestId,
        int OutputIndex,
        int FrameNumber,
        int X,
        int Y,
        bool SeparateFields = false,
        double SubpixelOffsetX = 0.0,
        double SubpixelOffsetY = 0.0);

    private sealed record ExportFrameItemDto(
        int OutputIndex,
        int TargetFrameNumber,
        string FilePath,
        double SubpixelOffsetX,
        double SubpixelOffsetY,
        string? FrameInfoTitle);

    private sealed record ExportFramesCommandDto(
        string Command,
        int RequestId,
        ExportFrameItemDto[] Items,
        string PlaneMode,
        bool ToneMapHdr,
        double ToneMapTargetNits,
        bool SeparateFields);

    private sealed record ComparisonFrameTargetDto(
        int OutputIndex,
        int FrameOffset);

    private sealed record SelectComparisonFramesCommandDto(
        string Command,
        int RequestId,
        int PrimaryOutputIndex,
        ComparisonFrameTargetDto[] Targets,
        int StartFrame,
        int EndFrame,
        int NormalCount,
        int DarkCount,
        int LightCount,
        string[] PictureTypes,
        bool RequireSamePictureType,
        bool SkipCombed,
        string SyncMode,
        string? Seed,
        int[] ExcludeFrames,
        int MaxAttemptsPerFrame);

    private sealed record ScanWorstFramesCommandDto(
        string Command,
        int RequestId,
        int OutputIndexA,
        int OutputIndexB,
        int[] SampleFramesA,
        int[] SampleFramesB,
        string Metric,
        int TopN,
        double SubpixelOffsetX,
        double SubpixelOffsetY);

    private sealed record AutoCropCommandDto(
        string Command,
        int RequestId,
        int OutputIndex,
        int SampleCount);

    private sealed record RepairBandingCommandDto(string Command, int RequestId);

    private sealed record RepairScanCommandDto(string Command, int RequestId, int OutputIndex, bool Deep,
        string? MediaSource, string? FfmpegPath, string? FfprobePath, string? PlaylistPath);

    private sealed record CloseCommandDto(string Command);

    private sealed class HostResponseDto
    {
        public string? Type { get; set; }

        public string? Level { get; set; }

        public string? Source { get; set; }

        public int RequestId { get; set; }

        public string? Message { get; set; }

        public int OutputIndex { get; set; }

        public int FrameNumber { get; set; }

        public int Width { get; set; }

        public int Height { get; set; }

        public int PixelBytes { get; set; }

        public string? FrameType { get; set; }

        public List<HostOutputDto>? Outputs { get; set; }

        public List<HostPropertyDto>? Properties { get; set; }

        public bool HasCambi { get; set; }

        public int FrameOffset { get; set; }

        public double Confidence { get; set; }

        public bool HasDrift { get; set; }

        public string? DriftSummary { get; set; }

        public double ElapsedMs { get; set; }

        public double OffsetX { get; set; }

        public double OffsetY { get; set; }

        public int X { get; set; }

        public int Y { get; set; }

        public string? ColorFamily { get; set; }

        public int BitsPerSample { get; set; }

        public string? Plane0Name { get; set; }

        public double Plane0Raw { get; set; }

        public double Plane0Normalized { get; set; }

        public string? Plane1Name { get; set; }

        public double? Plane1Raw { get; set; }

        public double? Plane1Normalized { get; set; }

        public string? Plane2Name { get; set; }

        public double? Plane2Raw { get; set; }

        public double? Plane2Normalized { get; set; }

        public double? AlphaRaw { get; set; }

        public double? AlphaNormalized { get; set; }

        public int? AlphaBitsPerSample { get; set; }

        public int ExportedCount { get; set; }

        public string? EncoderUsed { get; set; }

        public List<string?>? FrameTypes { get; set; }

        public int SkippedFrameInfoCount { get; set; }

        public List<HostSelectedComparisonFrameDto>? Frames { get; set; }

        public int RequestedCount { get; set; }

        public int SelectedCount { get; set; }

        public int ProbedCount { get; set; }

        public List<int>? OutputsMissingPictureType { get; set; }

        public bool NoPictureTypeMetadata { get; set; }

        public string? MetricUsed { get; set; }

        public string? BackendUsed { get; set; }

        public int SampledCount { get; set; }

        public double MedianScore { get; set; }

        public double P10Score { get; set; }

        public double MinScore { get; set; }

        public List<HostWorstFrameDto>? WorstFrames { get; set; }

        public bool HigherIsWorse { get; set; }

        public string? FallbackReason { get; set; }

        public int CropLeft { get; set; }

        public int CropTop { get; set; }

        public int CropRight { get; set; }

        public int CropBottom { get; set; }

        public PreviewRepairSuggestion? CropRepair { get; set; }

        public bool VariableCrop { get; set; }

        public string? BandingScanFailure { get; set; }

        public List<PreviewRepairSuggestion>? Suggestions { get; set; }
        public int ChapterCount { get; set; }
        public int WindowCount { get; set; }
        public bool HasPgs { get; set; }
        public string? FieldScanFailure { get; set; }
        public bool Deep { get; set; }
        public bool Truncated { get; set; }
        public int PlaylistSeamCount { get; set; }
        public bool PlaylistMismatch { get; set; }
    }

    private sealed class HostSelectedComparisonFrameDto
    {
        public int FrameNumber { get; set; }

        public string? Category { get; set; }

        public string? PrimaryPictureType { get; set; }

        public Dictionary<string, string?>? OutputPictureTypes { get; set; }

        public double? LumaAverage { get; set; }
    }

    private sealed class HostWorstFrameDto
    {
        public int FrameNumber { get; set; }

        public int SecondaryFrameNumber { get; set; }

        public double Score { get; set; }

        public string? FrameType { get; set; }
    }

    private sealed class HostOutputDto
    {
        public int Index { get; set; }

        public string? Name { get; set; }

        public int Width { get; set; }

        public int Height { get; set; }

        public int TotalFrames { get; set; }

        public int FpsNumerator { get; set; }

        public int FpsDenominator { get; set; }

        public string? FormatName { get; set; }

        public int BitsPerSample { get; set; }

        public bool IsHdr { get; set; }

        public string? HdrTransferName { get; set; }

        public int SubsamplingW { get; set; }

        public int SubsamplingH { get; set; }

        public bool HasEmbeddedFrameInfo { get; set; }

        public bool HasAlpha { get; set; }

        public string? AlphaFormatName { get; set; }

        public int AlphaBitsPerSample { get; set; }
    }

    private sealed class HostPropertyDto
    {
        public string? Key { get; set; }

        public string? Value { get; set; }
    }
}
