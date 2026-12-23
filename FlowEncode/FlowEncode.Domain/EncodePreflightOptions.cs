namespace FlowEncode.Domain;

public sealed record EncodePreflightOptions(
    bool Enabled = true,
    bool CheckVapourSynthDebug = true,
    bool CheckColorAndHdr = true,
    bool CheckArgumentConflicts = true)
{
    public static EncodePreflightOptions Default { get; } = new();
}
