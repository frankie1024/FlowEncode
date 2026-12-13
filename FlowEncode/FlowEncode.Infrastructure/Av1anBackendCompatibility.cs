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
            ? "Detected an incompatible Av1an 1.0 (Condor) binary. FlowEncode currently uses the Av1an 0.6 (v0) CLI protocol and does not yet support Condor's JSON config and subcommand workflow. Use the supported Av1an 0.6.0-flowencode.1 or a compatible 0.6.x build instead."
            : "当前检测到不兼容的 Av1an 1.0（Condor）版本。FlowEncode 目前使用 Av1an 0.6（v0）命令行协议，暂不支持 Condor 的配置和子命令格式。请改用受支持的 Av1an 0.6.0-flowencode.1 或兼容的 0.6.x 版本。";
}
