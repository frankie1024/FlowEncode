using FlowEncode.Domain;

namespace FlowEncode.Application;

public interface IGpuQualitySpotCheckRunner
{
    bool IsFfvshipAvailable();

    string? GetUnsupportedSourceReason(string sourcePath, AppLanguage language);

    Task<GpuQualitySpotCheckResult> RunAsync(
        GpuQualitySpotCheckRequest request,
        IProgress<GpuQualitySpotCheckProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
