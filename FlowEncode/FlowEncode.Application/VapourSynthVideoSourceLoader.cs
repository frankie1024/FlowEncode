namespace FlowEncode.Application;

internal static class VapourSynthVideoSourceLoader
{
    public static string Python { get; } = LoadPython();

    private static string LoadPython()
    {
        using var stream = typeof(VapourSynthVideoSourceLoader).Assembly.GetManifestResourceStream("FlowEncode.VideoSourceLoader")
            ?? throw new InvalidOperationException("The VapourSynth video source loader is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n").TrimEnd();
    }
}
