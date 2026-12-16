using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

internal static class DeewToolchain
{
    internal static readonly Version MinimumDeeVersion = new(6, 7, 0);
    private static readonly Dictionary<string, Version> MinimumComponentVersions = new(StringComparer.Ordinal)
    {
        ["truehdd"] = new(0, 6, 3),
        ["harletty"] = new(0, 9, 0),
        ["dee_shim"] = new(0, 5, 0)
    };

    internal static bool IsSupportedVersion(string text)
    {
        var match = Regex.Match(text, @"(?<!\d)(\d+\.\d+\.\d+)(?!\d)");
        return match.Success && Version.TryParse(match.Value, out var version) && version >= Version.Parse(DeewArguments.MinimumVersion);
    }

    internal static bool UsesVersion2Config(string text)
    {
        var match = Regex.Match(text, @"(?<!\d)(\d+\.\d+\.\d+)(?!\d)");
        return match.Success && Version.TryParse(match.Value, out var version) && version >= new Version(5, 8, 0);
    }

    internal static bool SupportsFillGaps(string text)
    {
        var match = Regex.Match(text, @"(?<!\d)(\d+\.\d+\.\d+)(?!\d)");
        return match.Success && Version.TryParse(match.Value, out var version) && version >= new Version(5, 9, 0);
    }

    internal static string ReadReportedVersion(string output) =>
        Regex.Match(output, @"^[ \t]*(?:deew[ \t]+)?(?<version>\d+\.\d+\.\d+(?:[-+]\S+)?)(?=\s|$)",
            RegexOptions.IgnoreCase | RegexOptions.Multiline).Groups["version"].Value;

    public static ProcessStartInfo StartInfo(string deew, string ffmpeg, string ffprobe) =>
        StartInfo(deew, BuildSearchPath(deew, ffmpeg, ffprobe));

    internal static ProcessStartInfo StartInfo(string executable, string searchPath)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(executable))!,
            StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8
        };
        info.Environment["PATH"] = searchPath;
        info.Environment["NO_COLOR"] = "1";
        return info;
    }

    internal static string BuildSearchPath(string deew, string ffmpeg, string ffprobe) =>
        string.Join(Path.PathSeparator, new[]
        {
            string.IsNullOrWhiteSpace(deew) ? null : Path.GetDirectoryName(Path.GetFullPath(deew)),
            Path.GetDirectoryName(ffmpeg),
            Path.GetDirectoryName(ffprobe),
            Environment.GetEnvironmentVariable("PATH")
        }.Where(directory => !string.IsNullOrWhiteSpace(directory)));

    public static string Resolve(string deew, string name, string path) =>
        FindTool(deew, name, path)
        ?? throw new FileNotFoundException($"deew requires {ExecutableName(name)}. Searched {AdjacentToolPath(deew, name)}, then child process PATH. Keep DEE tools under their standard names in the adjacent dee directory, next to deew, or on PATH.");

    internal static string? FindTool(string deew, string name, string path)
    {
        if (!string.IsNullOrWhiteSpace(deew))
        {
            var local = AdjacentToolPath(deew, name);
            if (File.Exists(local)) return local;
        }

        foreach (var entry in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(entry.Trim('"'), ExecutableName(name));
            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
        }
        return null;
    }

    private static string AdjacentToolPath(string deew, string name) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(deew))!, IsDeeComponent(name) ? "dee" : "", ExecutableName(name));

    private static string ExecutableName(string name) => name + (OperatingSystem.IsWindows() ? ".exe" : "");

    private static bool IsDeeComponent(string name) => name.StartsWith("dee_", StringComparison.Ordinal) && name != "dee_shim";

    internal static Version? ReadDeeVersion(string output)
    {
        var match = Regex.Match(output, @"Dolby\s+Encoding\s+Engine\s+version\s+(?<version>\d+\.\d+\.\d+)", RegexOptions.IgnoreCase);
        return match.Success && Version.TryParse(match.Groups["version"].Value, out var version) ? version : null;
    }

    internal static async Task<AudioSourceInfo> ProbeSourceAsync(ProcessStartInfo environment, string sourcePath,
        DeewOptions options, CancellationToken token)
    {
        var searchPath = environment.Environment["PATH"] ?? "";
        var deew = environment.FileName;
        var ffprobe = Resolve(deew, "ffprobe", searchPath);
        var track = options.TrackIndex ?? 0;
        var source = await FfprobeAudioSourceInfoService.ProbeAtPathAsync(ffprobe, sourcePath, track, false, token)
            ?? throw new InvalidOperationException("Cannot inspect the selected audio track.");
        if (source.IsTrueHdAtmos)
            return source;

        // Use deew's own probe for Auro-3D. FFprobe only sees the lossless carrier.
        var auroCandidate = source.BitDepth == 24 && (source.IsDts && source.IsLossless()
            || source.HasSurround51Or71Channels() && source.CodecName is "flac" or "pcm_s24le" or "pcm_s24be" or "pcm_bluray" or "pcm_dvd" or "truehd");
        if (auroCandidate && !source.IsDtsX && FindTool(deew, "harletty", searchPath) is not null)
            source = source with { Auro3DLayout = await TryProbeAuroLayoutAsync(deew, searchPath, sourcePath, track, token) };

        return source;
    }

    private static async Task<string?> TryProbeAuroLayoutAsync(string deew, string searchPath, string sourcePath, int track, CancellationToken token)
    {
        var probe = StartInfo(deew, searchPath);
        foreach (var arg in new[] { "--probe-json", "-i", sourcePath, "-ti", track.ToString(CultureInfo.InvariantCulture) })
            probe.ArgumentList.Add(arg);

        try
        {
            var result = await ProcessProbeRunner.RunAsync(probe, TimeSpan.FromSeconds(30), "deew source probe timed out.", token);
            if (result.ExitCode != 0)
                return null;
            using var document = JsonDocument.Parse(result.StandardOutput);
            if (document.RootElement.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array && files.GetArrayLength() == 1
                && files[0].TryGetProperty("auro", out var auro) && auro.ValueKind == JsonValueKind.Object)
                return auro.TryGetProperty("layout", out var layout) && layout.ValueKind == JsonValueKind.String
                    ? layout.GetString() ?? "" : "";
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or System.ComponentModel.Win32Exception)
        {
            // Carrier information from FFprobe is still usable when spatial detection is unavailable.
        }
        return null;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> ProbeCache = new(StringComparer.OrdinalIgnoreCase);

    internal static void InvalidateCache() => ProbeCache.Clear();

    public static async Task ValidateAsync(string deew, string ffmpeg, string ffprobe,
        DeewEffectiveOutputProfile profile, Action<string> log, CancellationToken token)
    {
        var environment = StartInfo(deew, ffmpeg, ffprobe);
        var searchPath = environment.Environment["PATH"] ?? "";
        var version = await ProbeAsync(environment, "--version", token);
        var deewLine = version.Split('\n').FirstOrDefault(l => Regex.IsMatch(l.TrimStart(), @"^deew\s", RegexOptions.IgnoreCase)) ?? "";
        if (!IsSupportedVersion(deewLine)) throw new InvalidOperationException($"FlowEncode requires deew >={DeewArguments.MinimumVersion}. Upgrade the portable deew executable. " + deewLine);
        var usesVersion2Config = UsesVersion2Config(deewLine);
        var supportsFillGaps = SupportsFillGaps(deewLine);
        if (profile.Options.FillGaps.HasValue && !supportsFillGaps)
            throw new InvalidOperationException("Fill gaps (-fg) requires deew 5.9.0 or newer.");

        var toolNames = new[] { "ffmpeg", "ffprobe" }.Concat(profile.RequiredTools).ToArray();
        var probeTasks = toolNames.Select(async name =>
        {
            var actual = Resolve(deew, name, searchPath);
            var dee = IsDeeComponent(name);
            var info = StartInfo(actual, searchPath);
            var output = await ProbeAsync(info, dee ? "--help" : name is "ffmpeg" or "ffprobe" ? "-version" : "--version", token);
            if (dee)
            {
                var versionFound = ReadDeeVersion(output);
                if (versionFound is null || versionFound < MinimumDeeVersion)
                    throw new InvalidOperationException($"{name} at {actual} requires a readable DEE version >={MinimumDeeVersion}.");
            }
            else if (MinimumComponentVersions.TryGetValue(name, out var minimum))
            {
                if (name == "truehdd")
                {
                    if (supportsFillGaps) minimum = new Version(0, 8, 0);
                    else if (usesVersion2Config) minimum = new Version(0, 7, 1);
                }
                var match = Regex.Match(output, @"(?<!\d)\d+\.\d+\.\d+(?!\d)");
                if (!Version.TryParse(match.Value, out var installed) || installed < minimum)
                    throw new InvalidOperationException($"{name} at {actual} requires version {minimum} or newer. Use Download other components in the deew settings card.");
            }
            return $"{name}: {actual} — {output.Split('\n').FirstOrDefault()?.Trim()}";
        }).ToArray();

        var logLines = await Task.WhenAll(probeTasks);
        foreach (var line in logLines) log(line);
    }

    public static async Task<string> ProbeAsync(ProcessStartInfo info, string argument, CancellationToken token)
    {
        var cacheable = argument is "--version" or "-version" or "--help";
        string? cacheKey = null;
        if (cacheable)
        {
            try
            {
                var file = new FileInfo(info.FileName);
                if (file.Exists)
                {
                    var dirTicks = file.Directory?.LastWriteTimeUtc.Ticks ?? 0;
                    var dllStamp = file.Directory is not null
                        ? string.Join(',', file.Directory.EnumerateFiles("*.dll")
                            .OrderBy(static d => d.Name, StringComparer.OrdinalIgnoreCase)
                            .Select(static d => $"{d.Name}:{d.Length}:{d.LastWriteTimeUtc.Ticks}"))
                        : string.Empty;
                    cacheKey = $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}|{dirTicks}|{dllStamp}|{argument}";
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
        }

        info.ArgumentList.Add(argument);
        var result = await ProcessProbeRunner.RunAsync(info, TimeSpan.FromSeconds(15), "deew tool probe timed out: " + info.FileName, token);
        var output = result.StandardOutput + "\n" + result.StandardError;
        if (result.ExitCode != 0) throw new InvalidOperationException($"{info.FileName} {argument} exited {result.ExitCode}: {output.Trim()}");
        if (cacheKey is not null)
        {
            ProbeCache[cacheKey] = output;
        }

        return output;
    }
}
