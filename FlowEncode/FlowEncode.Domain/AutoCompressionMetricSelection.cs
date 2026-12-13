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

internal sealed class AutoCompressionTargetScoreState
{
    public const double MinimumValue = 0.001;
    public const double UiMaximumCap = 1_000_000;

    private readonly Dictionary<AutoCompressionMetric, double> _targets = [];
    private bool _isSwitchingMetric;

    public AutoCompressionMetric CurrentMetric { get; private set; } = AutoCompressionMetric.Vmaf;

    public double CurrentTarget =>
        _targets.GetValueOrDefault(CurrentMetric, AutoCompressionMetricSelection.InitialTarget(CurrentMetric));

    public double Minimum => MinimumValue;

    public double Maximum => Math.Min(UiMaximumCap, AutoCompressionMetricSelection.MaximumTarget(CurrentMetric));

    public double Step => AutoCompressionMetricSelection.LowerIsBetter(CurrentMetric) ? 0.1 : 0.5;

    public bool TrySetTarget(double value)
    {
        if (_isSwitchingMetric)
        {
            return false;
        }

        var normalized = double.IsNaN(value) || double.IsInfinity(value)
            ? Minimum
            : Math.Clamp(value, Minimum, Maximum);
        if (CurrentTarget == normalized)
        {
            return false;
        }

        _targets[CurrentMetric] = normalized;
        return true;
    }

    public bool SwitchMetric(AutoCompressionMetric nextMetric, Action<bool> onSwitched)
    {
        if (CurrentMetric == nextMetric)
        {
            return false;
        }

        var previousMaximum = Maximum;
        CurrentMetric = nextMetric;
        var expandBoundsFirst = Maximum > previousMaximum;
        _isSwitchingMetric = true;
        try
        {
            onSwitched(expandBoundsFirst);
        }
        finally
        {
            _isSwitchingMetric = false;
        }

        return true;
    }
}
