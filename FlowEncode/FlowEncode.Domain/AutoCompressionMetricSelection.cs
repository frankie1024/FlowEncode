namespace FlowEncode.Domain;

internal static class AutoCompressionMetricSelection
{
    // Starting points for a trial encode, not conversions between metric scales.
    public static double InitialTarget(AutoCompressionMetric metric) => metric switch
    {
        AutoCompressionMetric.Vmaf => 95,
        AutoCompressionMetric.Ssimulacra2 => 80,
        AutoCompressionMetric.ButteraugliInf => 5.4,
        AutoCompressionMetric.Butteraugli3 => 1.5,
        AutoCompressionMetric.Xpsnr or AutoCompressionMetric.XpsnrWeighted => 40,
        _ => throw new ArgumentOutOfRangeException(nameof(metric))
    };

    public static bool LowerIsBetter(AutoCompressionMetric metric) =>
        metric is AutoCompressionMetric.ButteraugliInf or AutoCompressionMetric.Butteraugli3;

    public static double MaximumTarget(AutoCompressionMetric metric) =>
        metric is AutoCompressionMetric.Vmaf or AutoCompressionMetric.Ssimulacra2 ? 100 : double.PositiveInfinity;

    // Av1an aggregates raw frame scores before it inverts the Butteraugli scale.
    public static string? ResolveStatistic(AutoCompressionMetric metric, string statistic) => statistic switch
    {
        "auto" or "" => null,
        "percentile" => LowerIsBetter(metric) ? "percentile=95" : "percentile=5",
        "standard-deviation" => LowerIsBetter(metric) ? "standard-deviation=1" : "standard-deviation=-1",
        _ => statistic
    };

    public static AutoCompressionMetric ResolvePreferredMetric(
        AutoCompressionMetric currentMetric,
        IEnumerable<AutoCompressionMetric> supportedMetrics)
    {
        ArgumentNullException.ThrowIfNull(supportedMetrics);

        var supported = supportedMetrics
            .Distinct()
            .ToArray();
        if (supported.Length == 0)
        {
            return currentMetric;
        }

        return supported.Contains(currentMetric)
            ? currentMetric
            : supported[0];
    }
}
