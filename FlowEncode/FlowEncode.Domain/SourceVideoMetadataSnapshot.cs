namespace FlowEncode.Domain;

public sealed record SourceVideoMetadataSnapshot(
    int Width,
    int Height,
    int BitDepth,
    string PixelFormat,
    string? ColorRange = null,
    string? ColorPrimaries = null,
    string? ColorTransfer = null,
    string? ColorMatrix = null,
    string? MasteringDisplay = null,
    string? ContentLightLevel = null,
    bool IsFromScript = false)
{
    public bool IsHdr => !string.IsNullOrEmpty(OutputNamingTemplate.ResolveHdrLabel(this));

    public string ResolutionLabel => OutputNamingTemplate.ResolveResolutionLabel(Width, Height);

    public string HdrLabel => OutputNamingTemplate.ResolveHdrLabel(this);
}
