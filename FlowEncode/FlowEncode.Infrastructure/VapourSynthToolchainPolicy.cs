namespace FlowEncode.Infrastructure;

internal static class VapourSynthToolchainPolicy
{
    internal const string MinimumVapourSynthVersion = "82";
    internal const string VsjetpackPackageSpec = "vsjetpack[full]";
    internal const string VsWheelsIndex = "https://jaded-encoding-thaumaturgy.github.io/vs-wheels/simple";
    internal const string ReleaseUrl = "https://github.com/vapoursynth/vapoursynth/releases";

    internal static IReadOnlyList<string> InstallArguments(string package, string? constraintPath = null) =>
        constraintPath is { Length: > 0 }
            ? ["-m", "pip", "install", "--upgrade", "--disable-pip-version-check", "--progress-bar", "off",
                "--only-binary=:all:", "--constraint", constraintPath, package]
            : ["-m", "pip", "install", "--upgrade", "--disable-pip-version-check", "--progress-bar", "off",
                "--only-binary=:all:", package];

    internal static IReadOnlyList<string> VsjetpackInstallArguments(string? constraintPath = null) =>
        constraintPath is { Length: > 0 }
            ? ["-m", "pip", "install", "--upgrade", "--disable-pip-version-check", "--progress-bar", "off",
                "--constraint", constraintPath, VsjetpackPackageSpec, "--extra-index-url", VsWheelsIndex]
            : ["-m", "pip", "install", "--upgrade", "--disable-pip-version-check", "--progress-bar", "off",
                VsjetpackPackageSpec, "--extra-index-url", VsWheelsIndex];
}
