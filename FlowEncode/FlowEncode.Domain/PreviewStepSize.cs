namespace FlowEncode.Domain;

internal sealed class PreviewStepSize
{
    private int _frames = 1;
    private double _seconds = 1;

    public const double MinimumSeconds = 0.001;
    public const double MaximumSeconds = 3600;

    public double GetValue(bool byTime) => byTime ? _seconds : _frames;

    public void SetValue(bool byTime, double value)
    {
        if (!double.IsFinite(value)) return;
        if (byTime)
            _seconds = Math.Clamp(value, MinimumSeconds, MaximumSeconds);
        else
            _frames = (int)Math.Clamp(Math.Round(value), 1, int.MaxValue);
    }

    public int FrameCount(bool byTime, double fps) => byTime
        ? (int)Math.Clamp(Math.Round(_seconds * fps), 1, int.MaxValue)
        : _frames;
}
