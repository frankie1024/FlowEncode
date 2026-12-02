using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using FlowEncode.Application;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

public sealed class FfprobeAudioSourceInfoService : IAudioSourceInfoService
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromMinutes(2);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, AudioSourceInfo?> ProbeCache = new(StringComparer.OrdinalIgnoreCase);

    internal static void InvalidateCache() => ProbeCache.Clear();

    private readonly IToolProbeService _toolProbeService;

    public FfprobeAudioSourceInfoService(IToolProbeService toolProbeService)
    {
        _toolProbeService = toolProbeService;
    }

    public Task<AudioSourceInfo?> ProbeAsync(string sourcePath, CancellationToken cancellationToken = default)
        => ProbeAsync(sourcePath, estimatePacketDuration: true, cancellationToken);

    public async Task<AudioSourceInfo?> ProbeAsync(string sourcePath, int audioTrackIndex, CancellationToken cancellationToken = default)
    {
        if (audioTrackIndex < 0) throw new ArgumentOutOfRangeException(nameof(audioTrackIndex));
        var probe = await _toolProbeService.ProbeAsync(RegisteredToolKind.Ffprobe, cancellationToken);
        if (!probe.IsReady || !File.Exists(sourcePath)) return null;
        return await ProbeAtPathAsync(probe.ExecutablePath, sourcePath, audioTrackIndex, false, cancellationToken);
    }

    internal Task<AudioSourceInfo?> ProbeForDdpAsync(string sourcePath, CancellationToken cancellationToken)
        => ProbeAsync(sourcePath, estimatePacketDuration: false, cancellationToken);

    private async Task<AudioSourceInfo?> ProbeAsync(string sourcePath, bool estimatePacketDuration, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
        {
            return null;
        }

        var probe = await _toolProbeService.ProbeAsync(RegisteredToolKind.Ffprobe, cancellationToken);
        if (!probe.IsReady || string.IsNullOrWhiteSpace(probe.ExecutablePath))
        {
            return null;
        }

        return await ProbeAtPathAsync(probe.ExecutablePath, sourcePath, 0, estimatePacketDuration, cancellationToken);
    }

    internal static async Task<AudioSourceInfo?> ProbeAtPathAsync(string ffprobePath, string sourcePath, int trackIndex,
        bool estimatePacketDuration, CancellationToken cancellationToken)
    {
        string? cacheKey = null;
        try
        {
            var sourceFile = new FileInfo(sourcePath);
            var probeFile = new FileInfo(ffprobePath);
            if (sourceFile.Exists && probeFile.Exists)
            {
                cacheKey = $"{sourceFile.FullName}|{sourceFile.Length}|{sourceFile.LastWriteTimeUtc.Ticks}|{probeFile.FullName}|{probeFile.Length}|{probeFile.LastWriteTimeUtc.Ticks}|{trackIndex}|{estimatePacketDuration}";
                if (ProbeCache.TryGetValue(cacheKey, out var cached))
                {
                    return cached;
                }
            }
        }
        catch
        {
            cacheKey = null;
        }

        var output = await RunFfprobeAsync(
            ffprobePath,
            [
                "-v",
                "error",
                "-select_streams",
                $"a:{trackIndex}",
                "-show_entries",
                "format=duration,format_name:stream=codec_name,profile,channels,channel_layout,sample_rate,bits_per_sample,bits_per_raw_sample,sample_fmt,duration:stream_tags",
                "-of",
                "json",
                sourcePath
            ],
            "ffprobe failed to inspect the selected audio source.",
            cancellationToken);

        using var document = JsonDocument.Parse(output);
        if (!document.RootElement.TryGetProperty("streams", out var streams)
            || streams.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var formatDuration = document.RootElement.TryGetProperty("format", out var formatElement)
            ? ParseNullableDouble(GetJsonString(formatElement, "duration"))
            : null;
        var formatName = document.RootElement.TryGetProperty("format", out formatElement)
            ? GetJsonString(formatElement, "format_name")
            : string.Empty;

        foreach (var stream in streams.EnumerateArray())
        {
            var codecName = GetJsonString(stream, "codec_name");
            var durationSeconds = ParseNullableDouble(GetJsonString(stream, "duration")) ?? formatDuration;
            if (estimatePacketDuration && (!durationSeconds.HasValue || durationSeconds.Value <= 0)
                && ShouldEstimatePacketDuration(codecName, formatName))
            {
                try
                {
                    durationSeconds = await EstimateDurationFromPacketsAsync(ffprobePath, sourcePath, cancellationToken)
                        ?? durationSeconds;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Failed to estimate audio duration from packets for '{sourcePath}'. {ex}");
                }
            }

            var probed = new AudioSourceInfo(
                codecName,
                GetJsonString(stream, "profile"),
                ParseInt(GetJsonString(stream, "channels")),
                GetJsonString(stream, "channel_layout"),
                ParseNullableInt(GetJsonString(stream, "sample_rate")),
                ResolveBitDepth(stream),
                durationSeconds,
                ReadStreamTag(stream, "language"),
                ReadStreamTag(stream, "title"));
            if (cacheKey is not null)
            {
                if (ProbeCache.Count >= 256) ProbeCache.Clear();
                ProbeCache[cacheKey] = probed;
            }

            return probed;
        }

        return null;
    }

    private static async Task<string> RunFfprobeAsync(
        string ffprobePath,
        IReadOnlyList<string> arguments,
        string failureMessage,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = ffprobePath,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var result = await ProcessProbeRunner.RunAsync(
            startInfo,
            ProbeTimeout,
            "ffprobe audio source probe timed out.",
            cancellationToken);

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.StandardError)
                ? failureMessage
                : result.StandardError.Trim());
        }

        return result.StandardOutput;
    }

    private static string? ReadStreamTag(JsonElement stream, string key)
    {
        if (!stream.TryGetProperty("tags", out var tags) || tags.ValueKind != JsonValueKind.Object)
            return null;
        foreach (var property in tags.EnumerateObject())
        {
            if (property.Name.Equals(key, StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
            {
                var value = property.Value.GetString()?.Trim();
                return string.IsNullOrEmpty(value) ? null : value;
            }
        }
        return null;
    }

    private static string GetJsonString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var property)
            ? property.ToString()
            : string.Empty;
    }

    private static int ParseInt(string value)
    {
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : 0;
    }

    private static int? ParseNullableInt(string value)
    {
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    private static double? ParseNullableDouble(string value)
    {
        return double.TryParse(value, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }

    private static int? ResolveBitDepth(JsonElement stream)
    {
        var bitsPerSample = ParseNullableInt(GetJsonString(stream, "bits_per_sample"));
        if (bitsPerSample is > 0)
        {
            return bitsPerSample;
        }

        var bitsPerRawSample = ParseNullableInt(GetJsonString(stream, "bits_per_raw_sample"));
        if (bitsPerRawSample is > 0)
        {
            return bitsPerRawSample;
        }

        return InferBitDepthFromSampleFormat(GetJsonString(stream, "sample_fmt"));
    }

    private static int? InferBitDepthFromSampleFormat(string sampleFormat)
    {
        return sampleFormat.ToLowerInvariant() switch
        {
            "u8" or "u8p" => 8,
            "s16" or "s16p" => 16,
            "s24" or "s24p" => 24,
            "s32" or "s32p" or "flt" or "fltp" => 32,
            "dbl" or "dblp" => 64,
            _ => null
        };
    }

    private static bool ShouldEstimatePacketDuration(string codecName, string formatName)
    {
        return codecName.Equals("truehd", StringComparison.OrdinalIgnoreCase)
            || codecName.Equals("mlp", StringComparison.OrdinalIgnoreCase)
            || formatName.Contains("truehd", StringComparison.OrdinalIgnoreCase)
            || formatName.Contains("mlp", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<double?> EstimateDurationFromPacketsAsync(
        string ffprobePath,
        string sourcePath,
        CancellationToken cancellationToken)
    {
        var packetDurationSeconds = await ReadFirstPacketDurationSecondsAsync(ffprobePath, sourcePath, cancellationToken);
        var packetCount = await ReadPacketCountAsync(ffprobePath, sourcePath, cancellationToken);
        if (!packetDurationSeconds.HasValue
            || packetDurationSeconds.Value <= 0
            || !packetCount.HasValue
            || packetCount.Value <= 0)
        {
            return null;
        }

        return packetDurationSeconds.Value * packetCount.Value;
    }

    private static async Task<double?> ReadFirstPacketDurationSecondsAsync(
        string ffprobePath,
        string sourcePath,
        CancellationToken cancellationToken)
    {
        var output = await RunFfprobeAsync(
            ffprobePath,
            [
                "-v",
                "error",
                "-select_streams",
                "a:0",
                "-show_packets",
                "-show_entries",
                "packet=duration_time",
                "-read_intervals",
                "0%+#1",
                "-of",
                "json",
                sourcePath
            ],
            "ffprobe failed to inspect the selected audio source.",
            cancellationToken);

        using var document = JsonDocument.Parse(output);
        if (!document.RootElement.TryGetProperty("packets", out var packets)
            || packets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var packet in packets.EnumerateArray())
        {
            return ParseNullableDouble(GetJsonString(packet, "duration_time"));
        }

        return null;
    }

    private static async Task<long?> ReadPacketCountAsync(
        string ffprobePath,
        string sourcePath,
        CancellationToken cancellationToken)
    {
        var output = await RunFfprobeAsync(
            ffprobePath,
            [
                "-v",
                "error",
                "-select_streams",
                "a:0",
                "-count_packets",
                "-show_entries",
                "stream=nb_read_packets",
                "-of",
                "json",
                sourcePath
            ],
            "ffprobe failed to inspect the selected audio source.",
            cancellationToken);

        using var document = JsonDocument.Parse(output);
        if (!document.RootElement.TryGetProperty("streams", out var streams)
            || streams.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var stream in streams.EnumerateArray())
        {
            var rawPacketCount = GetJsonString(stream, "nb_read_packets");
            if (long.TryParse(rawPacketCount, NumberStyles.Integer, CultureInfo.InvariantCulture, out var packetCount))
            {
                return packetCount;
            }
        }

        return null;
    }
}
