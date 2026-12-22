using System.Text.Json.Serialization;

namespace FlowEncode.Domain;

public sealed record SlowPicsPreferences(
    bool PublicByDefault = false,
    bool NsfwByDefault = false,
    bool AppendPictureTypeToImageName = true,
    int RemoveAfterDays = 0,
    string DefaultTmdbType = "TV",
    string DefaultTags = "",
    string BrowserId = "")
{
    public static SlowPicsPreferences Default { get; } = new();
}

public sealed record AppSettings(
    bool PreferSystemEncoders,
    bool AutoCheckUpdatesOnStartup,
    AppThemePreference Theme,
    AppLanguage Language,
    bool HasSeenSetupGuide = false,
    string WorkspaceRootPath = "",
    IReadOnlyDictionary<string, string>? ManualToolPaths = null,
    bool HasRunInitialVsPluginDependencyUpdate = false,
    int MaxConcurrentEncodingJobs = 1,
    QueueCompletionAction QueueCompletionAction = QueueCompletionAction.None,
    string PreviewScalingAlgorithm = "nearest",
    string LastFileDialogDirectory = "",
    DeewOptions? DeewOptions = null,
    bool VapourSynthAutoReloadPreviewOnSave = true,
    SlowPicsPreferences? SlowPicsPreferences = null,
    bool AllowIndependentNonVideoConcurrency = false,
    string OutputNamingTemplate = "",
    EncodePreflightOptions? EncodePreflight = null)
{
    public static AppSettings Default { get; } = new(
        PreferSystemEncoders: true,
        AutoCheckUpdatesOnStartup: true,
        Theme: AppThemePreference.Default,
        Language: AppLanguage.Chinese,
        HasSeenSetupGuide: false,
        WorkspaceRootPath: string.Empty,
        ManualToolPaths: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
        HasRunInitialVsPluginDependencyUpdate: false,
        MaxConcurrentEncodingJobs: 1,
        QueueCompletionAction: QueueCompletionAction.None,
        PreviewScalingAlgorithm: "nearest",
        LastFileDialogDirectory: string.Empty);

    [JsonIgnore]
    public IReadOnlyDictionary<string, string> EffectiveManualToolPaths =>
        ManualToolPaths ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    [JsonIgnore]
    public SlowPicsPreferences EffectiveSlowPicsPreferences =>
        SlowPicsPreferences ?? SlowPicsPreferences.Default;

    [JsonIgnore]
    public EncodePreflightOptions EffectiveEncodePreflight =>
        EncodePreflight ?? EncodePreflightOptions.Default;
}
