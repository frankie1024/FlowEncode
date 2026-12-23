using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

internal sealed partial class SourceVideoInfoProbe
{
    private const int DefaultMaxCachedSourceInfoEntries = 256;
    private const string VapourSynthFramePropertyProbeResourceName = "FlowEncode.Infrastructure.Resources.VapourSynthFramePropertyProbe.py";
    private const string VapourSynthProbeResultPrefix = "__FLOWENCODE_VS_PROBE__:";
    private const string VapourSynthProbeUnavailableMarker = "__FLOWENCODE_VS_UNAVAILABLE__";

    private static readonly TimeSpan SourceInfoProbeTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan FramePropertyProbeTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan StaleFramePropertyProbeScriptAge = TimeSpan.FromDays(1);

    private static readonly object SharedCacheTrimGate = new();
    private static readonly ConcurrentDictionary<SourceVideoInfoCacheKey, Lazy<SourceVideoInfo?>> SharedCache = new();

    private readonly object _cacheTrimGate;
    private readonly ExternalToolLocator _toolLocator;
    private readonly int _maxCachedEntries;
    private readonly ConcurrentDictionary<SourceVideoInfoCacheKey, Lazy<SourceVideoInfo?>> _cache;

    public SourceVideoInfoProbe(ExternalToolLocator toolLocator)
        : this(toolLocator, DefaultMaxCachedSourceInfoEntries, SharedCache, SharedCacheTrimGate)
    {
    }

    internal SourceVideoInfoProbe(ExternalToolLocator toolLocator, int maxCachedEntries)
        : this(toolLocator, maxCachedEntries, new ConcurrentDictionary<SourceVideoInfoCacheKey, Lazy<SourceVideoInfo?>>(), new object())
    {
    }

    private SourceVideoInfoProbe(
        ExternalToolLocator toolLocator,
        int maxCachedEntries,
        ConcurrentDictionary<SourceVideoInfoCacheKey, Lazy<SourceVideoInfo?>> cache,
        object cacheTrimGate)
    {
        _toolLocator = toolLocator;
        _maxCachedEntries = maxCachedEntries > 0
            ? maxCachedEntries
            : throw new ArgumentOutOfRangeException(nameof(maxCachedEntries), maxCachedEntries, "Cache capacity must be positive.");
        _cache = cache;
        _cacheTrimGate = cacheTrimGate;
    }

    internal int CacheCountForTesting => _cache.Count;

    public SourceVideoInfo? TryGetCached(string sourcePath, InputPipelineKind pipelineKind)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
        {
            return null;
        }

        if (TryBuildCacheKey(sourcePath, pipelineKind) is { } cacheKey
            && _cache.TryGetValue(cacheKey, out var entry)
            && entry.IsValueCreated)
        {
            return entry.Value;
        }

        return null;
    }

    public SourceVideoInfo? Probe(
        string sourcePath,
        InputPipelineKind pipelineKind,
        Action<string>? progress = null,
        CancellationToken cancellationToken = default,
        bool allowCached = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!File.Exists(sourcePath))
            throw new FileNotFoundException($"Source file not found / 未找到输入源文件：{sourcePath}", sourcePath);

        if (TryBuildCacheKey(sourcePath, pipelineKind) is { } cacheKey)
        {
            if (allowCached)
            {
                return ProbeCached(cacheKey, sourcePath, pipelineKind, progress, cancellationToken);
            }

            return ProbeFreshAndUpdateCache(cacheKey, sourcePath, pipelineKind, progress, cancellationToken);
        }

        return ProbeCore(sourcePath, pipelineKind, progress, cancellationToken);
    }

    private SourceVideoInfo? ProbeFreshAndUpdateCache(
        SourceVideoInfoCacheKey initialCacheKey,
        string sourcePath,
        InputPipelineKind pipelineKind,
        Action<string>? progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var result = ProbeCore(sourcePath, pipelineKind, progress, cancellationToken);
            var effectiveCacheKey = TryBuildCacheKey(sourcePath, pipelineKind) ?? initialCacheKey;
            TrimCacheBeforeAdding(effectiveCacheKey);
            _cache[effectiveCacheKey] = new Lazy<SourceVideoInfo?>(result);
            if (!effectiveCacheKey.Equals(initialCacheKey))
            {
                _cache.TryRemove(initialCacheKey, out _);
            }

            return result;
        }
        catch
        {
            _cache.TryRemove(initialCacheKey, out _);
            throw;
        }
    }

    private SourceVideoInfo? ProbeCached(
        SourceVideoInfoCacheKey cacheKey,
        string sourcePath,
        InputPipelineKind pipelineKind,
        Action<string>? progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TrimCacheBeforeAdding(cacheKey);

        var lazy = _cache.GetOrAdd(
            cacheKey,
            _ => new Lazy<SourceVideoInfo?>(
                () => ProbeCore(sourcePath, pipelineKind, progress, cancellationToken),
                LazyThreadSafetyMode.ExecutionAndPublication));

        try
        {
            return lazy.Value;
        }
        catch
        {
            _cache.TryRemove(cacheKey, out _);
            throw;
        }
    }

    private void TrimCacheBeforeAdding(SourceVideoInfoCacheKey cacheKey)
    {
        if (_cache.ContainsKey(cacheKey) || _cache.Count < _maxCachedEntries)
        {
            return;
        }

        lock (_cacheTrimGate)
        {
            if (!_cache.ContainsKey(cacheKey) && _cache.Count >= _maxCachedEntries)
            {
                _cache.Clear();
            }
        }
    }

    private SourceVideoInfo? ProbeCore(
        string sourcePath,
        InputPipelineKind pipelineKind,
        Action<string>? progress,
        CancellationToken cancellationToken)
    {
        return pipelineKind switch
        {
            InputPipelineKind.VapourSynth => ProbeVapourSynth(sourcePath, progress, cancellationToken),
            InputPipelineKind.AviSynth => ProbeAviSynth(sourcePath, cancellationToken),
            InputPipelineKind.Y4mFile => ProbeY4m(sourcePath),
            InputPipelineKind.FfmpegPipe => ProbeFfprobe(sourcePath, cancellationToken),
            InputPipelineKind.RawYuvFile => null,
            _ => null
        };
    }

    private static SourceVideoInfoCacheKey? TryBuildCacheKey(string sourcePath, InputPipelineKind pipelineKind)
    {
        if (pipelineKind == InputPipelineKind.RawYuvFile || string.IsNullOrWhiteSpace(sourcePath))
        {
            return null;
        }

        string normalizedPath;
        try
        {
            normalizedPath = Path.GetFullPath(sourcePath);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to normalize source video path '{sourcePath}'. {ex}");
            normalizedPath = sourcePath.Trim();
        }

        var fileInfo = new FileInfo(normalizedPath);
        if (!fileInfo.Exists)
        {
            return null;
        }

        return new SourceVideoInfoCacheKey(
            normalizedPath,
            pipelineKind,
            fileInfo.Length,
            fileInfo.LastWriteTimeUtc.Ticks);
    }

    private SourceVideoInfo ProbeVapourSynth(string sourcePath, Action<string>? progress, CancellationToken cancellationToken)
    {
        using var _ = PythonRuntimeCompatibility.BeginDiscoveryScope(forceRefresh: false);
        var executablePath = _toolLocator.ResolveVspipe();
        var unifiedPythonPath = ResolveUnifiedProbePython(executablePath);
        if (!string.IsNullOrWhiteSpace(unifiedPythonPath)
            && TryProbeVapourSynthUnified(unifiedPythonPath, sourcePath, progress, cancellationToken, out var unifiedSourceInfo))
        {
            return unifiedSourceInfo;
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
            ArgumentList =
            {
                "--info",
                sourcePath
            }
        };

        VapourSynthRuntimePathResolver.EnrichProcessPath(startInfo, executablePath);
        var result = ProcessProbeRunner.Run(
            startInfo,
            SourceInfoProbeTimeout,
            $"vspipe --info 超时，已终止源信息探测：{sourcePath}",
            cancellationToken,
            ConsoleOutputLineNormalizer.Normalize,
            progress);

        cancellationToken.ThrowIfCancellationRequested();
        if (result.ExitCode != 0)
        {
            var detail = string.IsNullOrWhiteSpace(result.StandardError)
                ? result.StandardOutput.Trim()
                : result.StandardError.Trim();
            throw new InvalidOperationException($"VapourSynth script evaluation failed / 脚本加载失败：{Environment.NewLine}{detail}");
        }

        var sourceInfo = ParseVspipeInfo(result.StandardOutput);
        return MergeVapourSynthFrameProperties(
            sourcePath,
            executablePath,
            sourceInfo,
            cancellationToken,
            skipPythonPath: unifiedPythonPath);
    }

    private static SourceVideoInfo ProbeY4m(string sourcePath)
    {
        using var stream = File.OpenRead(sourcePath);
        using var reader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
        var header = reader.ReadLine();

        if (string.IsNullOrWhiteSpace(header) || !header.StartsWith("YUV4MPEG2", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Y4M 头信息无效，无法探测源信息。");
        }

        var width = 0;
        var height = 0;
        var bitDepth = 8;
        var fpsNumerator = default(int?);
        var fpsDenominator = default(int?);
        var pixelFormat = "YUV420P8";
        string? colorRange = null;
        string? colorPrimaries = null;
        string? colorTransfer = null;
        string? colorMatrix = null;
        string? chromaLocation = null;

        foreach (var token in header.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (token.Length < 2)
            {
                continue;
            }

            switch (token[0])
            {
                case 'W':
                    width = ParseInt(token[1..], "Y4M 宽度");
                    break;
                case 'H':
                    height = ParseInt(token[1..], "Y4M 高度");
                    break;
                case 'F':
                    (fpsNumerator, fpsDenominator) = ParseY4mFps(token[1..]);
                    break;
                case 'C':
                    bitDepth = ParseY4mBitDepth(token[1..]);
                    pixelFormat = NormalizeY4mPixelFormat(token[1..], bitDepth);
                    break;
                case 'X':
                    ReadY4mExtendedColorToken(
                        token[1..],
                        ref colorRange,
                        ref colorPrimaries,
                        ref colorTransfer,
                        ref colorMatrix,
                        ref chromaLocation);
                    break;
            }
        }

        if (width <= 0 || height <= 0)
        {
            throw new InvalidOperationException("Y4M 头信息缺少宽高字段。");
        }

        return new SourceVideoInfo(
            width,
            height,
            null,
            bitDepth,
            fpsNumerator,
            fpsDenominator,
            pixelFormat,
            colorRange,
            colorPrimaries,
            colorTransfer,
            colorMatrix,
            chromaLocation);
    }

    private SourceVideoInfo ProbeFfprobe(string sourcePath, CancellationToken cancellationToken)
    {
        var output = RunFfprobe(
            [
                "-v",
                "error",
                "-select_streams",
                "v:0",
                "-show_entries",
                "stream=width,height,avg_frame_rate,r_frame_rate,nb_frames,pix_fmt,bits_per_raw_sample,duration,color_range,color_space,color_transfer,color_primaries,chroma_location:stream_side_data:format=duration",
                "-of",
                "json",
                sourcePath
            ],
            cancellationToken);

        return ParseFfprobeInfo(output);
    }

    private SourceVideoInfo ProbeAviSynth(string sourcePath, CancellationToken token)
    {
        var start = new ProcessStartInfo(_toolLocator.ResolveAvs2PipeMod())
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        start.ArgumentList.Add("-info");
        start.ArgumentList.Add(sourcePath);
        var result = ProcessProbeRunner.Run(start, SourceInfoProbeTimeout, "AviSynth metadata probe timed out.", token);
        if (result.ExitCode != 0) throw new InvalidOperationException($"AviSynth metadata probe failed: {result.StandardError}");
        return ParseAviSynthInfo(result.StandardOutput);
    }

    internal static SourceVideoInfo ParseAviSynthInfo(string output)
    {
        string Read(string key) => Regex.Match(output, @"(?m)^v:" + Regex.Escape(key) + @"\s+([^\r\n]+)").Groups[1].Value.Trim();
        var format = Read("pixel_type");
        var depth = int.TryParse(Read("bit_depth"), out var parsedDepth) ? parsedDepth : ParseBitDepthFromFormat(format);
        var rate = Read("fps").Split('/');
        return new SourceVideoInfo(ParseInt(Read("width"), "Width"), ParseInt(Read("height"), "Height"),
            ParseLong(Read("frames")), depth,
            rate.Length == 2 ? ParseInt(rate[0], "FPS numerator") : null,
            rate.Length == 2 ? ParseInt(rate[1], "FPS denominator") : null, format);
    }

    private string RunFfprobe(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var executablePath = _toolLocator.ResolveFfprobe();
        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var result = ProcessProbeRunner.Run(
            startInfo,
            SourceInfoProbeTimeout,
            "ffprobe 探测超时，已终止源信息探测。",
            cancellationToken);

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"ffprobe 探测失败：{FirstMeaningfulLine(result.StandardError)}");
        }

        return result.StandardOutput;
    }

    private static SourceVideoInfo ParseVspipeInfo(string output)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var match = InfoLineRegex().Match(rawLine);
            if (!match.Success)
            {
                continue;
            }

            values[match.Groups["key"].Value.Trim()] = match.Groups["value"].Value.Trim();
        }

        var width = ParseInt(values.TryGetValue("Width", out var widthValue) ? widthValue : string.Empty, "Width");
        var height = ParseInt(values.TryGetValue("Height", out var heightValue) ? heightValue : string.Empty, "Height");
        var frames = ParseLong(values.TryGetValue("Frames", out var framesValue) ? framesValue : string.Empty);
        var pixelFormat = values.TryGetValue("Format Name", out var formatValue) ? formatValue : "Unknown";
        var bitDepth = values.TryGetValue("Bits", out var bitsValue)
            ? ParseInt(bitsValue, "Bits")
            : ParseBitDepthFromFormat(pixelFormat);
        var (fpsNumerator, fpsDenominator) = ParseVspipeFps(values.TryGetValue("FPS", out var fpsValue) ? fpsValue : string.Empty);

        return new SourceVideoInfo(width, height, frames, bitDepth, fpsNumerator, fpsDenominator, pixelFormat);
    }

    private static SourceVideoInfo ParseFfprobeInfo(string output)
    {
        using var document = JsonDocument.Parse(output);
        if (!document.RootElement.TryGetProperty("streams", out var streams)
            || streams.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("ffprobe 未返回可用的视频流信息。");
        }

        JsonElement? streamElement = null;
        foreach (var stream in streams.EnumerateArray())
        {
            streamElement = stream;
            break;
        }

        if (!streamElement.HasValue)
        {
            throw new InvalidOperationException("ffprobe 未找到视频流。");
        }

        var streamInfo = streamElement.Value;
        var width = ParseInt(GetJsonString(streamInfo, "width"), "Width");
        var height = ParseInt(GetJsonString(streamInfo, "height"), "Height");
        var pixelFormat = GetJsonString(streamInfo, "pix_fmt");
        var bitDepth = ParseBitDepthFromFfprobe(streamInfo, pixelFormat);
        var (fpsNumerator, fpsDenominator) = ParseFfprobeRate(
            GetJsonString(streamInfo, "avg_frame_rate"),
            GetJsonString(streamInfo, "r_frame_rate"));
        var durationSeconds = ParseInvariantDoubleNullable(GetJsonString(streamInfo, "duration"))
            ?? ParseFfprobeFormatDuration(document.RootElement);
        var totalFrames = ParseFfprobeFrameCount(GetJsonString(streamInfo, "nb_frames"), fpsNumerator, fpsDenominator, durationSeconds);

        var (masteringDisplay, contentLightLevel) = ParseFfprobeHdrMetadata(streamInfo);

        return new SourceVideoInfo(
            width,
            height,
            totalFrames,
            bitDepth,
            fpsNumerator,
            fpsDenominator,
            string.IsNullOrWhiteSpace(pixelFormat) ? "unknown" : pixelFormat,
            NormalizeMetadataValue(GetJsonString(streamInfo, "color_range")),
            NormalizeMetadataValue(GetJsonString(streamInfo, "color_primaries")),
            NormalizeMetadataValue(GetJsonString(streamInfo, "color_transfer")),
            NormalizeMetadataValue(GetJsonString(streamInfo, "color_space")),
            NormalizeMetadataValue(GetJsonString(streamInfo, "chroma_location")),
            masteringDisplay,
            contentLightLevel,
            IsFrameCountEstimated: !long.TryParse(GetJsonString(streamInfo, "nb_frames"), out var frameCount) || frameCount <= 0);
    }

    private bool TryProbeVapourSynthUnified(
        string pythonPath,
        string sourcePath,
        Action<string>? progress,
        CancellationToken cancellationToken,
        out SourceVideoInfo sourceInfo)
    {
        sourceInfo = null!;

        ProcessProbeResult result;
        try
        {
            Action<string>? filteredProgress = progress is null
                ? null
                : line =>
                {
                    if (!line.StartsWith(VapourSynthProbeResultPrefix, StringComparison.Ordinal)
                        && !line.StartsWith(VapourSynthProbeUnavailableMarker, StringComparison.Ordinal))
                    {
                        progress(line);
                    }
                };

            result = RunVapourSynthPythonProbe(
                pythonPath,
                sourcePath,
                SourceInfoProbeTimeout,
                $"VapourSynth 源信息探测超时，已终止探测：{sourcePath}",
                cancellationToken,
                filteredProgress);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (TimeoutException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Unified VapourSynth Python probe could not start for '{sourcePath}', falling back to vspipe. {ex}");
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (result.ExitCode == 2
            && result.StandardError.Contains(VapourSynthProbeUnavailableMarker, StringComparison.Ordinal))
        {
            return false;
        }

        if (result.ExitCode != 0)
        {
            var detail = string.IsNullOrWhiteSpace(result.StandardError)
                ? result.StandardOutput.Trim()
                : result.StandardError.Trim();
            throw new InvalidOperationException($"VapourSynth script evaluation failed / 脚本加载失败：{Environment.NewLine}{detail}");
        }

        return TryParseVapourSynthUnifiedProbeOutput(result.StandardOutput, out sourceInfo);
    }

    internal static bool TryParseVapourSynthUnifiedProbeOutput(string output, out SourceVideoInfo sourceInfo)
    {
        sourceInfo = null!;
        var payload = ExtractVapourSynthProbeJsonPayload(output);
        if (string.IsNullOrWhiteSpace(payload))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            var width = TryGetJsonInt(root, "width");
            var height = TryGetJsonInt(root, "height");
            if (width is not > 0 || height is not > 0)
            {
                return false;
            }

            var frames = TryGetJsonLong(root, "frames");
            var formatName = GetJsonString(root, "format_name");
            var pixelFormat = string.IsNullOrWhiteSpace(formatName) ? "Unknown" : formatName;
            var bits = TryGetJsonInt(root, "bits");
            var bitDepth = bits is > 0 ? bits.Value : ParseBitDepthFromFormat(pixelFormat);
            var fpsNum = TryGetJsonInt(root, "fps_num");
            var fpsDen = TryGetJsonInt(root, "fps_den");
            int? fpsNumerator = fpsNum is > 0 && fpsDen is > 0 ? fpsNum : null;
            int? fpsDenominator = fpsNum is > 0 && fpsDen is > 0 ? fpsDen : null;

            if (root.TryGetProperty("frame_props_timed_out", out var timedOutProp)
                && timedOutProp.ValueKind == JsonValueKind.True)
            {
                Debug.WriteLine("VapourSynth unified probe timed out while reading frame 0 color properties; continuing with clip-level metadata.");
            }

            var (masteringDisplay, contentLightLevel) = ParseVapourSynthHdrMetadata(root);
            sourceInfo = new SourceVideoInfo(
                width.Value,
                height.Value,
                frames,
                bitDepth,
                fpsNumerator,
                fpsDenominator,
                pixelFormat,
                ColorRange: MapVapourSynthRange(root),
                ColorPrimaries: MapH273ColorPrimaries(TryGetJsonInt(root, "_Primaries")),
                ColorTransfer: MapH273ColorTransfer(TryGetJsonInt(root, "_Transfer")),
                ColorMatrix: MapH273ColorMatrix(TryGetJsonInt(root, "_Matrix")),
                ChromaLocation: MapVapourSynthChromaLocation(root),
                MasteringDisplay: masteringDisplay,
                ContentLightLevel: contentLightLevel);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private SourceVideoInfo MergeVapourSynthFrameProperties(
        string sourcePath,
        string vspipePath,
        SourceVideoInfo sourceInfo,
        CancellationToken cancellationToken,
        string? skipPythonPath = null)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pythonPath = ResolvePythonForVspipe(vspipePath, skipPythonPath);
            if (string.IsNullOrWhiteSpace(pythonPath))
            {
                return sourceInfo;
            }

            var output = RunVapourSynthFramePropertyProbe(pythonPath, sourcePath, cancellationToken);
            var payload = ExtractVapourSynthProbeJsonPayload(output);
            if (string.IsNullOrWhiteSpace(payload))
            {
                return sourceInfo;
            }

            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;

            if (root.TryGetProperty("frame_props_timed_out", out var timedOutProp)
                && timedOutProp.ValueKind == JsonValueKind.True)
            {
                Debug.WriteLine("VapourSynth unified probe timed out while reading frame 0 color properties; continuing with clip-level metadata.");
            }

            var (masteringDisplay, contentLightLevel) = ParseVapourSynthHdrMetadata(root);
            return sourceInfo with
            {
                ColorRange = MapVapourSynthRange(root) ?? sourceInfo.ColorRange,
                ColorPrimaries = MapH273ColorPrimaries(TryGetJsonInt(root, "_Primaries")) ?? sourceInfo.ColorPrimaries,
                ColorTransfer = MapH273ColorTransfer(TryGetJsonInt(root, "_Transfer")) ?? sourceInfo.ColorTransfer,
                ColorMatrix = MapH273ColorMatrix(TryGetJsonInt(root, "_Matrix")) ?? sourceInfo.ColorMatrix,
                ChromaLocation = MapVapourSynthChromaLocation(root) ?? sourceInfo.ChromaLocation,
                MasteringDisplay = masteringDisplay ?? sourceInfo.MasteringDisplay,
                ContentLightLevel = contentLightLevel ?? sourceInfo.ContentLightLevel
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to enrich VapourSynth frame properties for '{sourcePath}'. {ex}");
            return sourceInfo;
        }
    }

    private string? ResolveUnifiedProbePython(string vspipePath)
    {
        return ResolveSidecarPythonForVspipe(vspipePath) ?? _toolLocator.ResolveManualPython();
    }

    private string? ResolvePythonForVspipe(string vspipePath, string? skipPythonPath = null)
    {
        var preferred = ResolveUnifiedProbePython(vspipePath);
        if (!string.IsNullOrWhiteSpace(preferred)
            && !string.Equals(preferred, skipPythonPath, StringComparison.OrdinalIgnoreCase))
        {
            return preferred;
        }

        foreach (var root in EnumeratePathRoots())
        {
            var candidate = Path.Combine(root, "python.exe");
            if (File.Exists(candidate)
                && !string.Equals(candidate, skipPythonPath, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return null;
    }

    internal static string? ResolveSidecarPythonForVspipe(string vspipePath)
    {
        var vspipeDirectory = Path.GetDirectoryName(vspipePath);
        if (string.IsNullOrWhiteSpace(vspipeDirectory))
        {
            return null;
        }

        var siblingPython = Path.Combine(vspipeDirectory, "python.exe");
        if (File.Exists(siblingPython))
        {
            return siblingPython;
        }

        var directoryInfo = new DirectoryInfo(vspipeDirectory);
        if (directoryInfo.Name.Equals("Scripts", StringComparison.OrdinalIgnoreCase)
            && directoryInfo.Parent is not null)
        {
            var scriptsParentPython = Path.Combine(directoryInfo.Parent.FullName, "python.exe");
            if (File.Exists(scriptsParentPython))
            {
                return scriptsParentPython;
            }
        }

        if (directoryInfo.Name.Equals("vapoursynth", StringComparison.OrdinalIgnoreCase)
            && directoryInfo.Parent is { } sitePackages
            && sitePackages.Name.Equals("site-packages", StringComparison.OrdinalIgnoreCase)
            && sitePackages.Parent is { } sitePackagesParent)
        {
            var packageRoot = sitePackagesParent.Name.Equals("Lib", StringComparison.OrdinalIgnoreCase)
                ? sitePackagesParent.Parent
                : sitePackagesParent;
            if (packageRoot is not null)
            {
                var packageRootPython = Path.Combine(packageRoot.FullName, "python.exe");
                if (File.Exists(packageRootPython))
                {
                    return packageRootPython;
                }
            }
        }

        return null;
    }

    private static string ExtractVapourSynthProbeJsonPayload(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return string.Empty;
        }

        var lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var index = lines.Length - 1; index >= 0; index--)
        {
            if (lines[index].StartsWith(VapourSynthProbeResultPrefix, StringComparison.Ordinal))
            {
                return lines[index][VapourSynthProbeResultPrefix.Length..].Trim();
            }
        }

        return output.Trim();
    }

    private static string RunVapourSynthFramePropertyProbe(
        string pythonPath,
        string sourcePath,
        CancellationToken cancellationToken)
    {
        var result = RunVapourSynthPythonProbe(
            pythonPath,
            sourcePath,
            FramePropertyProbeTimeout,
            $"VapourSynth frame property probe timed out: {sourcePath}",
            cancellationToken);
        return result.ExitCode == 0 ? result.StandardOutput : string.Empty;
    }

    private static ProcessProbeResult RunVapourSynthPythonProbe(
        string pythonPath,
        string sourcePath,
        TimeSpan timeout,
        string timeoutMessage,
        CancellationToken cancellationToken,
        Action<string>? progress = null)
    {
        var tempRoot = Path.GetTempPath();
        CleanupStaleFramePropertyProbeScripts(tempRoot, DateTimeOffset.UtcNow, StaleFramePropertyProbeScriptAge);

        var scriptPath = Path.Combine(tempRoot, $"flowencode-vs-props-{Guid.NewGuid():N}.py");

        try
        {
            File.WriteAllText(scriptPath, ReadVapourSynthFramePropertyProbeScript(), Encoding.UTF8);

            var startInfo = new ProcessStartInfo
            {
                FileName = pythonPath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                CreateNoWindow = true,
                ArgumentList =
                {
                    scriptPath,
                    sourcePath
                }
            };

            PythonProcessStartInfoHelper.ApplyUtf8(startInfo);
            VapourSynthRuntimePathResolver.EnrichProcessPath(startInfo, pythonPath);
            return ProcessProbeRunner.Run(
                startInfo,
                timeout,
                timeoutMessage,
                cancellationToken,
                progress is null ? null : ConsoleOutputLineNormalizer.Normalize,
                progress);
        }
        finally
        {
            try
            {
                if (File.Exists(scriptPath))
                {
                    File.Delete(scriptPath);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to delete temporary VapourSynth frame probe script '{scriptPath}'. {ex}");
            }
        }
    }

    internal static string ReadVapourSynthFramePropertyProbeScriptForTesting()
    {
        return ReadVapourSynthFramePropertyProbeScript();
    }

    internal static int CleanupStaleFramePropertyProbeScriptsForTesting(
        string tempRoot,
        DateTimeOffset now,
        TimeSpan minAge)
    {
        return CleanupStaleFramePropertyProbeScripts(tempRoot, now, minAge);
    }

    private static string ReadVapourSynthFramePropertyProbeScript()
    {
        var assembly = typeof(SourceVideoInfoProbe).Assembly;
        using var stream = assembly.GetManifestResourceStream(VapourSynthFramePropertyProbeResourceName);
        if (stream is null)
        {
            throw new InvalidOperationException(
                $"VapourSynth frame property probe script resource '{VapourSynthFramePropertyProbeResourceName}' was not found.");
        }

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static int CleanupStaleFramePropertyProbeScripts(
        string tempRoot,
        DateTimeOffset now,
        TimeSpan minAge)
    {
        if (string.IsNullOrWhiteSpace(tempRoot) || !Directory.Exists(tempRoot))
        {
            return 0;
        }

        string[] scriptPaths;
        try
        {
            scriptPaths = Directory.EnumerateFiles(tempRoot, "flowencode-vs-props-*.py", SearchOption.TopDirectoryOnly).ToArray();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to enumerate stale VapourSynth frame probe scripts in '{tempRoot}'. {ex}");
            return 0;
        }

        var deletedCount = 0;
        foreach (var scriptPath in scriptPaths)
        {
            try
            {
                var lastWriteTime = new DateTimeOffset(File.GetLastWriteTimeUtc(scriptPath), TimeSpan.Zero);
                if (now - lastWriteTime < minAge)
                {
                    continue;
                }

                File.Delete(scriptPath);
                deletedCount++;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to delete stale VapourSynth frame probe script '{scriptPath}'. {ex}");
            }
        }

        return deletedCount;
    }

    private static void ReadY4mExtendedColorToken(
        string token,
        ref string? colorRange,
        ref string? colorPrimaries,
        ref string? colorTransfer,
        ref string? colorMatrix,
        ref string? chromaLocation)
    {
        var separatorIndex = token.IndexOf('=');
        if (separatorIndex <= 0)
        {
            return;
        }

        var key = token[..separatorIndex].Trim().Replace("-", string.Empty, StringComparison.Ordinal).Replace("_", string.Empty, StringComparison.Ordinal);
        var value = NormalizeMetadataValue(token[(separatorIndex + 1)..]);
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        switch (key.ToUpperInvariant())
        {
            case "COLORRANGE":
            case "RANGE":
                colorRange = NormalizeColorRangeDescriptor(value);
                break;
            case "COLORPRIM":
            case "COLORPRIMARIES":
            case "PRIMARIES":
                colorPrimaries = value;
                break;
            case "COLORTRANSFER":
            case "TRANSFER":
                colorTransfer = value;
                break;
            case "COLORSPACE":
            case "COLORMATRIX":
            case "MATRIX":
                colorMatrix = value;
                break;
            case "CHROMALOC":
            case "CHROMALOCATION":
                chromaLocation = value;
                break;
        }
    }

    private static (string? MasteringDisplay, string? ContentLightLevel) ParseFfprobeHdrMetadata(JsonElement streamInfo)
    {
        if (!streamInfo.TryGetProperty("side_data_list", out var sideDataList)
            || sideDataList.ValueKind != JsonValueKind.Array)
        {
            return (null, null);
        }

        string? masteringDisplay = null;
        string? contentLightLevel = null;

        foreach (var sideData in sideDataList.EnumerateArray())
        {
            var sideDataType = GetJsonString(sideData, "side_data_type");
            if (sideDataType.Contains("Mastering display metadata", StringComparison.OrdinalIgnoreCase))
            {
                masteringDisplay ??= TryBuildMasteringDisplay(sideData);
                continue;
            }

            if (sideDataType.Contains("Content light level metadata", StringComparison.OrdinalIgnoreCase))
            {
                contentLightLevel ??= TryBuildContentLightLevel(sideData);
            }
        }

        return (masteringDisplay, contentLightLevel);
    }

    private static string? TryBuildMasteringDisplay(JsonElement sideData)
    {
        var greenX = ParseScaledMetadataValue(GetJsonString(sideData, "green_x"), 50_000d, 1d);
        var greenY = ParseScaledMetadataValue(GetJsonString(sideData, "green_y"), 50_000d, 1d);
        var blueX = ParseScaledMetadataValue(GetJsonString(sideData, "blue_x"), 50_000d, 1d);
        var blueY = ParseScaledMetadataValue(GetJsonString(sideData, "blue_y"), 50_000d, 1d);
        var redX = ParseScaledMetadataValue(GetJsonString(sideData, "red_x"), 50_000d, 1d);
        var redY = ParseScaledMetadataValue(GetJsonString(sideData, "red_y"), 50_000d, 1d);
        var whiteX = ParseScaledMetadataValue(GetJsonString(sideData, "white_point_x"), 50_000d, 1d);
        var whiteY = ParseScaledMetadataValue(GetJsonString(sideData, "white_point_y"), 50_000d, 1d);
        var maxLuminance = ParseScaledMetadataValue(GetJsonString(sideData, "max_luminance"), 10_000d, 10_000d);
        var minLuminance = ParseScaledMetadataValue(GetJsonString(sideData, "min_luminance"), 10_000d, 10_000d);

        if (greenX is null || greenY is null
            || blueX is null || blueY is null
            || redX is null || redY is null
            || whiteX is null || whiteY is null
            || maxLuminance is null || minLuminance is null)
        {
            return null;
        }

        return $"G({greenX},{greenY})B({blueX},{blueY})R({redX},{redY})WP({whiteX},{whiteY})L({maxLuminance},{minLuminance})";
    }

    private static string? TryBuildContentLightLevel(JsonElement sideData)
    {
        var maxContent = ParseIntegerMetadataValue(GetJsonString(sideData, "max_content"));
        var maxAverage = ParseIntegerMetadataValue(GetJsonString(sideData, "max_average"));
        return maxContent is not null && maxAverage is not null
            ? $"{maxContent},{maxAverage}"
            : null;
    }

    private static long? ParseScaledMetadataValue(string value, double scale, double alreadyScaledThreshold)
    {
        var parsed = ParseRationalMetadataValue(value);
        if (!parsed.HasValue)
        {
            return null;
        }

        var scaled = Math.Abs(parsed.Value) <= alreadyScaledThreshold
            ? parsed.Value * scale
            : parsed.Value;
        return (long)Math.Round(scaled, MidpointRounding.AwayFromZero);
    }

    private static long? ParseIntegerMetadataValue(string value)
    {
        var parsed = ParseRationalMetadataValue(value);
        return parsed.HasValue
            ? (long)Math.Round(parsed.Value, MidpointRounding.AwayFromZero)
            : null;
    }

    private static double? ParseRationalMetadataValue(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim();
        var separatorIndex = normalized.IndexOf('/');
        if (separatorIndex > 0
            && double.TryParse(normalized[..separatorIndex], NumberStyles.Float, CultureInfo.InvariantCulture, out var numerator)
            && double.TryParse(normalized[(separatorIndex + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var denominator)
            && Math.Abs(denominator) > double.Epsilon)
        {
            return numerator / denominator;
        }

        return double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    private static (int? Numerator, int? Denominator) ParseVspipeFps(string value)
    {
        var match = FractionRegex().Match(value);
        if (!match.Success)
        {
            return (null, null);
        }

        return (ParseInt(match.Groups["num"].Value, "FPS numerator"), ParseInt(match.Groups["den"].Value, "FPS denominator"));
    }

    private static (int? Numerator, int? Denominator) ParseFfprobeRate(string primaryValue, string fallbackValue)
    {
        var primaryRate = ParseFraction(primaryValue);
        if (primaryRate.Numerator is > 0 && primaryRate.Denominator is > 0)
        {
            return primaryRate;
        }

        return ParseFraction(fallbackValue);
    }

    private static (int? Numerator, int? Denominator) ParseY4mFps(string value)
    {
        var parts = value.Split(':', StringSplitOptions.TrimEntries);
        if (parts.Length != 2)
        {
            return (null, null);
        }

        return (ParseInt(parts[0], "Y4M FPS numerator"), ParseInt(parts[1], "Y4M FPS denominator"));
    }

    private static int ParseY4mBitDepth(string colorDescriptor)
    {
        var match = BitDepthRegex().Match(colorDescriptor);
        if (match.Success)
        {
            return ParseInt(match.Groups["bits"].Value, "Y4M bit depth");
        }

        return 8;
    }

    private static string NormalizeY4mPixelFormat(string colorDescriptor, int bitDepth)
    {
        var normalized = colorDescriptor.ToUpperInvariant();

        if (normalized.Contains("420", StringComparison.Ordinal))
        {
            return $"YUV420P{bitDepth}";
        }

        if (normalized.Contains("422", StringComparison.Ordinal))
        {
            return $"YUV422P{bitDepth}";
        }

        if (normalized.Contains("444", StringComparison.Ordinal))
        {
            return $"YUV444P{bitDepth}";
        }

        return $"YUV{bitDepth}";
    }

    private static int ParseBitDepthFromFormat(string formatName)
    {
        var match = BitDepthRegex().Match(formatName);
        return match.Success ? ParseInt(match.Groups["bits"].Value, "Format bit depth") : 8;
    }

    private static int ParseBitDepthFromFfprobe(JsonElement streamInfo, string pixelFormat)
    {
        var rawValue = GetJsonString(streamInfo, "bits_per_raw_sample");
        if (!string.IsNullOrWhiteSpace(rawValue)
            && int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            && parsed > 0)
        {
            return parsed;
        }

        return ParseBitDepthFromFormat(pixelFormat);
    }

    private static (int? Numerator, int? Denominator) ParseFraction(string value)
    {
        var match = FractionRegex().Match(value);
        if (!match.Success)
        {
            return (null, null);
        }

        return (ParseInt(match.Groups["num"].Value, "rate numerator"), ParseInt(match.Groups["den"].Value, "rate denominator"));
    }

    private static int ParseInt(string value, string fieldName)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        throw new InvalidOperationException($"无法解析 {fieldName}：{value}");
    }

    private static long? ParseLong(string value)
    {
        return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    private static double? ParseInvariantDoubleNullable(string value)
    {
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    private static long? ParseFfprobeFrameCount(
        string frameCountValue,
        int? fpsNumerator,
        int? fpsDenominator,
        double? durationSeconds)
    {
        var frameCount = ParseLong(frameCountValue);
        if (frameCount is > 0)
        {
            return frameCount;
        }

        if (durationSeconds is > 0
            && fpsNumerator is > 0
            && fpsDenominator is > 0)
        {
            var totalFrames = durationSeconds.Value * fpsNumerator.Value / fpsDenominator.Value;
            return (long)Math.Round(totalFrames, MidpointRounding.AwayFromZero);
        }

        return null;
    }

    private static double? ParseFfprobeFormatDuration(JsonElement rootElement)
    {
        if (!rootElement.TryGetProperty("format", out var formatElement)
            || formatElement.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return ParseInvariantDoubleNullable(GetJsonString(formatElement, "duration"));
    }

    private static string GetJsonString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return string.Empty;
        }

        return property.ValueKind switch
        {
            JsonValueKind.String => property.GetString() ?? string.Empty,
            JsonValueKind.Number => property.GetRawText(),
            JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
            _ => property.GetRawText().Trim('"')
        };
    }

    private static int? TryGetJsonInt(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return null;
        }

        return property.ValueKind switch
        {
            JsonValueKind.Number when property.TryGetInt32(out var number) => number,
            JsonValueKind.String when int.TryParse(property.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null
        };
    }

    private static long? TryGetJsonLong(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var property))
        {
            return null;
        }

        return property.ValueKind switch
        {
            JsonValueKind.Number when property.TryGetInt64(out var number) => number,
            JsonValueKind.String when long.TryParse(property.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null
        };
    }

    private static (string? MasteringDisplay, string? ContentLightLevel) ParseVapourSynthHdrMetadata(JsonElement root)
    {
        return (
            TryBuildVapourSynthMasteringDisplay(root),
            TryBuildVapourSynthContentLightLevel(root));
    }

    private static string? TryBuildVapourSynthMasteringDisplay(JsonElement root)
    {
        if (!TryGetJsonDoubleArray(root, "MasteringDisplayPrimariesX", 3, out var primariesX)
            || !TryGetJsonDoubleArray(root, "MasteringDisplayPrimariesY", 3, out var primariesY))
        {
            return null;
        }

        // VapourSynth/FFmpeg source filters store display primaries in [R, G, B] order.
        var redX = ScaleMetadataNumber(primariesX[0], 50_000d, 1d);
        var greenX = ScaleMetadataNumber(primariesX[1], 50_000d, 1d);
        var blueX = ScaleMetadataNumber(primariesX[2], 50_000d, 1d);
        var redY = ScaleMetadataNumber(primariesY[0], 50_000d, 1d);
        var greenY = ScaleMetadataNumber(primariesY[1], 50_000d, 1d);
        var blueY = ScaleMetadataNumber(primariesY[2], 50_000d, 1d);
        var whiteX = ParseScaledMetadataValue(GetJsonString(root, "MasteringDisplayWhitePointX"), 50_000d, 1d);
        var whiteY = ParseScaledMetadataValue(GetJsonString(root, "MasteringDisplayWhitePointY"), 50_000d, 1d);
        var maxLuminance = ParseScaledMetadataValue(GetJsonString(root, "MasteringDisplayMaxLuminance"), 10_000d, 10_000d);
        var minLuminance = ParseScaledMetadataValue(GetJsonString(root, "MasteringDisplayMinLuminance"), 10_000d, 10_000d);

        if (whiteX is null || whiteY is null
            || maxLuminance is null || minLuminance is null
            || maxLuminance <= 0 || minLuminance < 0 || minLuminance > maxLuminance
            || greenX < 0 || greenY < 0 || blueX < 0 || blueY < 0 || redX < 0 || redY < 0
            || greenX > 50_000 || greenY > 50_000 || blueX > 50_000 || blueY > 50_000
            || redX > 50_000 || redY > 50_000 || whiteX <= 0 || whiteY <= 0
            || whiteX > 50_000 || whiteY > 50_000
            || greenX + greenY + blueX + blueY + redX + redY <= 0)
        {
            return null;
        }

        return $"G({greenX},{greenY})B({blueX},{blueY})R({redX},{redY})WP({whiteX},{whiteY})L({maxLuminance},{minLuminance})";
    }

    private static string? TryBuildVapourSynthContentLightLevel(JsonElement root)
    {
        var maxContent = ParseIntegerMetadataValue(GetJsonString(root, "ContentLightLevelMax"));
        var maxAverage = ParseIntegerMetadataValue(GetJsonString(root, "ContentLightLevelAverage"));
        if (maxContent is null || maxAverage is null || maxContent < 0 || maxAverage < 0 || (maxContent == 0 && maxAverage == 0))
        {
            return null;
        }

        return $"{maxContent},{maxAverage}";
    }

    private static long ScaleMetadataNumber(double value, double scale, double alreadyScaledThreshold)
    {
        var scaled = Math.Abs(value) <= alreadyScaledThreshold
            ? value * scale
            : value;
        return (long)Math.Round(scaled, MidpointRounding.AwayFromZero);
    }

    private static bool TryGetJsonDoubleArray(JsonElement root, string propertyName, int expectedLength, out double[] values)
    {
        values = [];
        if (!root.TryGetProperty(propertyName, out var property)
            || property.ValueKind != JsonValueKind.Array
            || property.GetArrayLength() != expectedLength)
        {
            return false;
        }

        var parsedValues = new double[expectedLength];
        var index = 0;
        foreach (var element in property.EnumerateArray())
        {
            double? parsed = element.ValueKind switch
            {
                JsonValueKind.Number when element.TryGetDouble(out var number) && double.IsFinite(number) => number,
                JsonValueKind.String => ParseRationalMetadataValue(element.GetString() ?? string.Empty),
                _ => null
            };
            if (!parsed.HasValue || !double.IsFinite(parsed.Value))
            {
                return false;
            }

            parsedValues[index++] = parsed.Value;
        }

        values = parsedValues;
        return true;
    }

    private static string? MapVapourSynthRange(JsonElement root)
    {
        var apiRange = TryGetJsonInt(root, "_Range") switch
        {
            0 => "tv",
            1 => "pc",
            _ => null
        };
        if (apiRange is not null)
        {
            return apiRange;
        }

        // Legacy VapourSynth plugins write _ColorRange with inverted semantics (0 = full, 1 = limited).
        return TryGetJsonInt(root, "_ColorRange") switch
        {
            0 => "pc",
            1 => "tv",
            _ => null
        };
    }

    private static string? MapVapourSynthChromaLocation(JsonElement root)
    {
        var chromaLocation = TryGetJsonInt(root, "_ChromaLocation");
        if (!chromaLocation.HasValue)
        {
            return null;
        }

        return chromaLocation.Value switch
        {
            0 => "left",
            1 => "center",
            2 => "topleft",
            3 => "top",
            4 => "bottomleft",
            5 => "bottom",
            _ => null
        };
    }

    private static string? MapH273ColorPrimaries(int? value)
    {
        return value switch
        {
            1 => "bt709",
            4 => "bt470m",
            5 => "bt470bg",
            6 => "smpte170m",
            7 => "smpte240m",
            8 => "film",
            9 => "bt2020",
            10 => "smpte428",
            11 => "smpte431",
            12 => "smpte432",
            22 => "ebu3213",
            _ => null
        };
    }

    private static string? MapH273ColorTransfer(int? value)
    {
        return value switch
        {
            1 => "bt709",
            4 => "bt470m",
            5 => "bt470bg",
            6 => "smpte170m",
            7 => "smpte240m",
            8 => "linear",
            9 => "log100",
            10 => "log316",
            11 => "iec61966-2-4",
            12 => "bt1361e",
            13 => "iec61966-2-1",
            14 => "bt2020-10",
            15 => "bt2020-12",
            16 => "smpte2084",
            17 => "smpte428",
            18 => "arib-std-b67",
            _ => null
        };
    }

    private static string? MapH273ColorMatrix(int? value)
    {
        return value switch
        {
            0 => "gbr",
            1 => "bt709",
            4 => "fcc",
            5 => "bt470bg",
            6 => "smpte170m",
            7 => "smpte240m",
            8 => "ycgco",
            9 => "bt2020nc",
            10 => "bt2020c",
            11 => "smpte2085",
            12 => "chroma-derived-nc",
            13 => "chroma-derived-c",
            14 => "ictcp",
            _ => null
        };
    }

    private static string? NormalizeMetadataValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Trim().Trim('"').ToLowerInvariant();
        return normalized switch
        {
            "" or "n/a" or "na" or "unknown" or "unspecified" or "undef" or "undefined" or "reserved" => null,
            _ => NormalizeColorRangeDescriptor(normalized)
        };
    }

    private static string NormalizeColorRangeDescriptor(string value)
    {
        return value.Trim().ToLowerInvariant() switch
        {
            "full" or "pc" or "jpeg" => "pc",
            "limited" or "tv" or "mpeg" => "tv",
            var normalized => normalized
        };
    }

    private static IEnumerable<string> EnumeratePathRoots()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pathVariables = new[]
        {
            Environment.GetEnvironmentVariable("PATH"),
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User),
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine)
        };

        foreach (var pathVariable in pathVariables)
        {
            if (string.IsNullOrWhiteSpace(pathVariable))
            {
                continue;
            }

            foreach (var root in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (seen.Add(root))
                {
                    yield return root;
                }
            }
        }
    }

    private static string FirstMeaningfulLine(string output)
    {
        return output
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault(static line => !string.IsNullOrWhiteSpace(line))
            ?? "未返回可读的错误信息。";
    }

    [GeneratedRegex(@"^(?<key>[^:]+):\s*(?<value>.+)$", RegexOptions.Compiled)]
    private static partial Regex InfoLineRegex();

    [GeneratedRegex(@"(?<num>\d+)\s*/\s*(?<den>\d+)", RegexOptions.Compiled)]
    private static partial Regex FractionRegex();

    [GeneratedRegex(@"(?:p|gray|mono|p[024])(?<bits>8|9|10|12|14|16)(?:le|be)?\b", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex BitDepthRegex();

    private sealed record SourceVideoInfoCacheKey(
        string SourcePath,
        InputPipelineKind PipelineKind,
        long Length,
        long LastWriteTimeUtcTicks);
}
