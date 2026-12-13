namespace FlowEncode.Domain;

public enum GpuQualityMetric
{
    Ssimulacra2,
    Butteraugli,
    Cvvdp
}

public static class GpuQualityMetricExtensions
{
    public static string ToFfvshipArgument(this GpuQualityMetric metric) => metric switch
    {
        GpuQualityMetric.Ssimulacra2 => "SSIMULACRA2",
        GpuQualityMetric.Butteraugli => "Butteraugli",
        GpuQualityMetric.Cvvdp => "CVVDP",
        _ => throw new ArgumentOutOfRangeException(nameof(metric), metric, null)
    };

    public static string ToDisplayName(this GpuQualityMetric metric) => metric switch
    {
        GpuQualityMetric.Ssimulacra2 => "SSIMULACRA2",
        GpuQualityMetric.Butteraugli => "Butteraugli (INF)",
        GpuQualityMetric.Cvvdp => "CVVDP",
        _ => metric.ToString()
    };

    public static bool LowerIsBetter(this GpuQualityMetric metric) =>
        metric == GpuQualityMetric.Butteraugli;
}

public sealed record GpuQualitySpotCheckRequest(
    Guid JobId,
    string SourcePath,
    string EncodedPath,
    GpuQualityMetric Metric = GpuQualityMetric.Ssimulacra2,
    int EveryNthFrame = 12,
    int CpuThreads = 2,
    int GpuThreads = 4);

public sealed record GpuQualitySpotCheckProgress(
    Guid JobId,
    int CompletedSamples,
    int? TotalSamples,
    double? ProgressFraction,
    string StatusText);

public sealed record GpuQualityFrameScore(
    int FrameIndex,
    double PrimaryScore,
    double? SecondaryScore = null,
    double? TertiaryScore = null);

public sealed record GpuQualitySpotCheckResult(
    Guid JobId,
    GpuQualityMetric Metric,
    int EffectiveEveryNthFrame,
    int SampledFrameCount,
    double SummaryScore,
    double WeakTailScore,
    double WorstScore,
    int WorstFrameIndex,
    IReadOnlyList<GpuQualityFrameScore> WorstFrames,
    string DisplayCommand,
    TimeSpan Elapsed);
