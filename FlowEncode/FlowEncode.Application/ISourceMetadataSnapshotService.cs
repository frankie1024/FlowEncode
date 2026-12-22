using FlowEncode.Domain;

namespace FlowEncode.Application;

public interface ISourceMetadataSnapshotService
{
    SourceVideoMetadataSnapshot? TryGetCached(string? sourcePath);

    Task<SourceVideoMetadataSnapshot?> ProbeLightweightAsync(
        string? sourcePath,
        bool yieldToActiveWork = false,
        CancellationToken cancellationToken = default);

    string? TryReadCachedScriptText(string? scriptPath);

    void InvalidateScriptCache(string? scriptPath);
}
