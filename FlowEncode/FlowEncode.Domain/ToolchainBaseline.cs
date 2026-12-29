using System.Text.RegularExpressions;

namespace FlowEncode.Domain;

public static class ToolchainBaseline
{
    public static string MinimumVersionFor(SetupDependencyKind kind) => kind switch
    {
        SetupDependencyKind.Python312 => "3.13",
        SetupDependencyKind.VapourSynth => "R82",
        SetupDependencyKind.Awsmfunc => "1.3.5",
        SetupDependencyKind.FfmpegBundle => "9.0",
        SetupDependencyKind.X264 => "0.165",
        SetupDependencyKind.X265 => "4.4 (8+10-bit multilib)",
        SetupDependencyKind.SvtAv1 => "4.3.0",
        SetupDependencyKind.Av1an => "0.6.0",
        SetupDependencyKind.Deew => DeewArguments.MinimumVersion,
        _ => string.Empty
    };

    // Preserved as a stable key for environment readiness cache invalidation.
    public static string VersionFor(SetupDependencyKind kind) => MinimumVersionFor(kind);

    public static bool HasMinimumVersion(SetupDependencyKind kind) => MinimumVersionFor(kind).Length > 0;

    public static bool MeetsMinimumInstallation(SetupDependencyStatus status)
        => status.State == ReadinessState.Ready
            && !IsBelowMinimumVersion(status.Kind, status.InstalledVersion)
            && (status.Kind != SetupDependencyKind.Av1an || status.IsProtocolCompatible);

    public static bool MeetsMinimumVersion(SetupDependencyKind kind, string installedVersion)
    {
        if (!HasMinimumVersion(kind)) return true;
        if (string.IsNullOrWhiteSpace(installedVersion)) return false;

        if (kind == SetupDependencyKind.VapourSynth)
        {
            var actualRelease = ParseVapourSynthRelease(installedVersion);
            var minimumRelease = ParseVapourSynthRelease(MinimumVersionFor(kind));
            return actualRelease.HasValue && minimumRelease.HasValue && actualRelease.Value >= minimumRelease.Value;
        }

        if (kind == SetupDependencyKind.Python312)
        {
            if (Regex.IsMatch(installedVersion, @"(?<![A-Za-z0-9_])x86(?!(?:[_-]?64|[A-Za-z0-9]))", RegexOptions.IgnoreCase)
                || installedVersion.Contains("32-bit", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var actualPython = ParseNormalizedVersion(installedVersion);
            var minimumPython = ParseNormalizedVersion(MinimumVersionFor(kind));
            return actualPython is not null && minimumPython is not null && actualPython >= minimumPython;
        }

        if (kind == SetupDependencyKind.X265)
        {
            var actualX265 = ParseNormalizedVersion(installedVersion);
            var minimumX265 = ParseNormalizedVersion(MinimumVersionFor(kind));
            return actualX265 is not null && minimumX265 is not null
                && actualX265 >= minimumX265
                && SupportsX265EightAndTenBit(installedVersion);
        }

        var actual = ParseNormalizedVersion(installedVersion);
        var minimum = ParseNormalizedVersion(MinimumVersionFor(kind));
        return actual is not null && minimum is not null && actual >= minimum;
    }

    public static bool IsBelowMinimumVersion(SetupDependencyKind kind, string installedVersion)
    {
        if (!HasMinimumVersion(kind) || string.IsNullOrWhiteSpace(installedVersion))
            return false;

        if (kind is SetupDependencyKind.VapourSynth
            or SetupDependencyKind.Python312
            or SetupDependencyKind.X265
            or SetupDependencyKind.Deew)
        {
            return !MeetsMinimumVersion(kind, installedVersion);
        }

        // Allow non-semver nightly/git builds (e.g. FFmpeg N-126175) without false below-minimum warnings.
        var actual = ParseNormalizedVersion(installedVersion);
        var minimum = ParseNormalizedVersion(MinimumVersionFor(kind));
        return actual is not null && minimum is not null && actual < minimum;
    }

    public static int? ParseVapourSynthRelease(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var releaseMatch = Regex.Match(text.Trim(), @"(?:^|\s)(?:VapourSynth\s+)?R(\d+)(?:\.\d+)*(?:\s|$)", RegexOptions.IgnoreCase);
        if (releaseMatch.Success && int.TryParse(releaseMatch.Groups[1].Value, out var release))
            return release;

        var bareMatch = Regex.Match(text.Trim(), @"^(\d+)(?:\.\d+)*(?:\s|$)");
        return bareMatch.Success && int.TryParse(bareMatch.Groups[1].Value, out var bare) ? bare : null;
    }

    public static Version? ParseNormalizedVersion(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var match = Regex.Match(text, @"(?<![\d.])(\d+(?:\.\d+)+)(?![\d.])");
        if (!match.Success || !Version.TryParse(match.Value, out var parsed))
            return null;

        return new Version(
            parsed.Major,
            Math.Max(parsed.Minor, 0),
            Math.Max(parsed.Build, 0),
            Math.Max(parsed.Revision, 0));
    }

    public static bool SupportsX265EightAndTenBit(string version)
        => !string.IsNullOrWhiteSpace(version)
            && ((Regex.IsMatch(version, @"(?<!\d)8-?bit\b", RegexOptions.IgnoreCase)
                    && Regex.IsMatch(version, @"(?<!\d)10-?bit\b", RegexOptions.IgnoreCase))
                || Regex.IsMatch(version, @"(?<!\d)8\+10(?:\+12)?-?bit\b", RegexOptions.IgnoreCase));

    public static bool RequiresX265Multilib(string expectedVersion)
        => !string.IsNullOrWhiteSpace(expectedVersion)
            && (expectedVersion.Contains("multilib", StringComparison.OrdinalIgnoreCase)
                || SupportsX265EightAndTenBit(expectedVersion));
}
