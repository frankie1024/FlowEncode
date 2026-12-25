using FlowEncode.Domain;

namespace FlowEncode.Application;

public sealed record VsScopeEncodeScriptRequest(
    string ResolvedScriptPath,
    string? OriginalScriptPath,
    bool WasStagedFromBuffer);

public sealed record VsScopeDetectionResult(
    bool IsAvailable,
    string? ExecutablePath,
    string? SourceLabel)
{
    public static VsScopeDetectionResult NotFound { get; } = new(false, null, null);
}

public sealed record VsScopeLaunchResult(
    bool Succeeded,
    bool ForwardedToRunningInstance,
    string? ExecutablePath,
    string? ErrorMessage = null,
    bool MissingExecutable = false)
{
    public static VsScopeLaunchResult Forwarded() =>
        new(true, true, null);

    public static VsScopeLaunchResult Launched(string executablePath) =>
        new(true, false, executablePath);

    public static VsScopeLaunchResult NotFound(string message) =>
        new(false, false, null, message, MissingExecutable: true);

    public static VsScopeLaunchResult Failed(string message, string? executablePath = null) =>
        new(false, false, executablePath, message, MissingExecutable: false);
}

public interface IVsScopeBridgeService : IDisposable
{
    const string DefaultFeBridgePipeName = "FlowEncode.VSBridge.v1";
    const string DefaultVsScopeInstancePipeName = "VSScope.Instance.v1";
    const string ReleaseUrl = "https://github.com/frankie1024/VSScope/releases";

    event Func<VsScopeEncodeScriptRequest, Task<string?>>? EncodeScriptReceived;

    string BridgePipeName { get; }

    void StartBridgeServer();

    VsScopeDetectionResult DetectExecutable(string? configuredPath = null);

    string? ResolveCompareSourcePath(string sourcePath, VapourSynthScriptSnapshot? snapshot = null);

    Task<VsScopeLaunchResult> LaunchOrFocusAsync(
        AppThemePreference theme,
        string? configuredPath = null,
        CancellationToken cancellationToken = default);

    Task<VsScopeLaunchResult> OpenFileAsync(
        string filePath,
        AppThemePreference theme,
        int? frame = null,
        bool autoPreview = false,
        string? configuredPath = null,
        CancellationToken cancellationToken = default);

    Task<VsScopeLaunchResult> CompareAsync(
        IReadOnlyList<string> paths,
        AppThemePreference theme,
        int? frame = null,
        string? configuredPath = null,
        CancellationToken cancellationToken = default);
}
