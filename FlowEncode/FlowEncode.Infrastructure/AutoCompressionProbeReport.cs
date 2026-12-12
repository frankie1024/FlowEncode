using System.Globalization;
using System.Text.RegularExpressions;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

internal static class AutoCompressionProbeReport
{
    private const string FileName = "probes.log";
    private static readonly Regex Header = new(
        @"chunk (\d+): Target=([\d.]+)-([\d.]+), Metric=([^,]+), P-Rate=\d+, (\d+) frames",
        RegexOptions.NonBacktracking);
    private static readonly Regex Final = new(
        @"^\s*Final Q=([\d.]+), Final Score=(-?[\d.]+)\s*$", RegexOptions.NonBacktracking);

    private sealed record Probe(int Frames, double Q, double Score, double Shortfall);

    internal static void AddLoggingArguments(List<string> args, List<string> extra, string directory)
    {
        if (extra.Any(token => token.Split('=', 2)[0] is "--log-file" or "--log-level" ||
                               token.StartsWith("-l", StringComparison.Ordinal))) return;

        // Av1an clears --temp at startup. Keep our log beside its work directory.
        args.AddRange(["--log-file", Path.Combine(directory, FileName), "--log-level", "debug"]);
    }

    internal static AutoCompressionResult Attach(AutoCompressionResult result, string directory,
        AutoCompressionMetric metric, AppLanguage language)
    {
        try
        {
            var path = Path.Combine(directory, FileName);
            if (!File.Exists(path)) return result;
            var summary = Summarize(File.ReadLines(path), metric, language);
            return summary is null ? result : result with { ProbeSummary = summary, Log = result.Log + Environment.NewLine + summary };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A missing or locked diagnostic log cannot invalidate an already verified output.
            return result;
        }
    }

    internal static string? Summarize(IEnumerable<string> lines, AutoCompressionMetric metric, AppLanguage language)
    {
        var name = LegacyAv1anCliFallbackRunner.MapMetric(metric);
        var inverse = AutoCompressionMetricSelection.LowerIsBetter(metric);
        var probes = new SortedDictionary<int, Probe>();
        using var reader = lines.GetEnumerator();
        while (reader.MoveNext())
        {
            if (!reader.Current.Contains(": Target=", StringComparison.Ordinal)) continue;
            var header = Header.Match(reader.Current);
            if (!header.Success || header.Groups[4].Value != name ||
                !int.TryParse(header.Groups[1].Value, out var id) ||
                !Number(header.Groups[2].Value, out var min) || !Number(header.Groups[3].Value, out var max) ||
                !int.TryParse(header.Groups[5].Value, out var frames) || frames <= 0 ||
                !reader.MoveNext() || !reader.Current.TrimStart().StartsWith("TQ-Probes:", StringComparison.Ordinal) ||
                !reader.MoveNext()) continue;

            var final = Final.Match(reader.Current);
            if (!final.Success || !Number(final.Groups[1].Value, out var q) || !Number(final.Groups[2].Value, out var score)) continue;
            probes[id] = new Probe(frames, q, score, inverse ? score - max : min - score);
        }
        if (probes.Count == 0) return null;

        // Workers finish out of order. Stop inferring frame positions after a missing chunk.
        var misses = new List<(int Id, long? Start, Probe Probe)>();
        long? start = 0;
        var nextId = 0;
        foreach (var (id, probe) in probes)
        {
            if (id != nextId++) start = null;
            if (probe.Shortfall > 0) misses.Add((id, start, probe));
            start += probe.Frames;
        }

        var english = language == AppLanguage.English;
        if (misses.Count == 0)
        {
            return english ? $"All {probes.Count} logged {name} probes met or exceeded the quality target."
                : $"{name} 试压记录中的 {probes.Count} 段均达到目标画质。";
        }
        var message = english
            ? $"In {name} probes, {misses.Count} of {probes.Count} logged chunks fell short of the target quality. Check these locations."
            : $"{name} 试压共记录 {probes.Count} 段，其中 {misses.Count} 段未达到目标画质。建议从以下位置开始检查。";
        foreach (var (id, frame, probe) in misses.OrderByDescending(m => m.Probe.Shortfall).Take(3))
        {
            var location = frame.HasValue ? (english ? $"frame {frame}" : $"帧 {frame}") : $"chunk {id}";
            message += $" {location} ({name} {probe.Score:0.##}, CRF {probe.Q:0.##})";
        }
        return message;
    }

    private static bool Number(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
}
