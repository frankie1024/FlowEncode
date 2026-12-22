using System.Text.RegularExpressions;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

internal static class Av1anBackendCompatibility
{
    private static readonly Regex AnsiEscapeRegex = new(@"\x1B\[[0-9;?]*[A-Za-z]", RegexOptions.Compiled);
    private static readonly Regex MajorVersionRegex = new(
        @"^\s*(?:av1an\s+)?v?(?<major>[1-9]\d*)\.\d+(?:\.\d+)?(?=[-+\s(|]|$)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    internal static bool IsIncompatibleCondorOutput(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return false;
        }

        var normalized = AnsiEscapeRegex.Replace(output, string.Empty);
        if (normalized.Contains("Quality Metric Libraries", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("california-condor", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("andean-condor", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("condor.json", StringComparison.OrdinalIgnoreCase)
            || (normalized.Contains("VapourSynth Plugins Installed", StringComparison.OrdinalIgnoreCase)
                && normalized.Contains("Encoders Installed", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var firstLine = normalized
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();
        return !string.IsNullOrWhiteSpace(firstLine) && MajorVersionRegex.IsMatch(firstLine);
    }

    internal static string BuildIncompatibleCondorMessage(AppLanguage language) =>
        language == AppLanguage.English
            ? "Detected Av1an 1.0 (Condor), which is not yet supported. Please use Av1an 0.6.x (such as 0.6.0-flowencode.1)."
            : "当前检测到 Av1an 1.0（Condor），暂不受支持。请改用 Av1an 0.6.x（如 0.6.0-flowencode.1）。";
}
