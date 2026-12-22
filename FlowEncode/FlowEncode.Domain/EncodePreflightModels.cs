namespace FlowEncode.Domain;

public enum EncodePreflightSeverity
{
    Warning,
    HighRisk
}

public enum EncodePreflightFixKind
{
    None,
    DisableVsDebugSwitches,
    SwitchX265ToMain10,
    RemoveConflictingColorArgs,
    ClearUhdParameters,
    RemoveOverriddenPanelArgs,
    RemoveAv1anForbiddenArgs,
    ClearAutoProbeResolution
}

public sealed record EncodePreflightIssue(
    string RuleId,
    EncodePreflightSeverity Severity,
    string Title,
    string Detail,
    EncodePreflightFixKind FixKind = EncodePreflightFixKind.None,
    string? FixLabel = null)
{
    public bool CanAutoFix => FixKind != EncodePreflightFixKind.None;
}

public sealed record EncodePreflightReport(IReadOnlyList<EncodePreflightIssue> Issues)
{
    public static EncodePreflightReport Empty { get; } = new([]);

    public bool HasIssues => Issues.Count > 0;

    public int HighRiskCount => Issues.Count(static issue => issue.Severity == EncodePreflightSeverity.HighRisk);

    public int WarningCount => Issues.Count(static issue => issue.Severity == EncodePreflightSeverity.Warning);

    public int AutoFixableCount => Issues.Count(static issue => issue.CanAutoFix);

    public bool HasAutoFixableIssues => AutoFixableCount > 0;
}
