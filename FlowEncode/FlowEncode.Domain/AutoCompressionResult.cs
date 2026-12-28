namespace FlowEncode.Domain;

public sealed record AutoCompressionResult(
    Guid JobId,
    EncodingJobState State,
    int ExitCode,
    string Summary,
    string Log,
    string DisplayCommand,
    AutoCompressionBackendCapabilities? BackendCapabilities = null)
{
    public string? ProbeSummary { get; init; }
    public string LogFilePath { get; init; } = string.Empty;
}
