namespace FlowEncode.Domain;

public static class RegisteredToolKindExtensions
{
    public static string ToDisplayName(this RegisteredToolKind kind)
    {
        return kind switch
        {
            RegisteredToolKind.X264 => "x264",
            RegisteredToolKind.X265 => "x265",
            RegisteredToolKind.SvtAv1 => "SVT-AV1",
            RegisteredToolKind.Ffmpeg => "FFmpeg",
            RegisteredToolKind.Ffprobe => "FFprobe",
            RegisteredToolKind.Vspipe => "VSPipe",
            RegisteredToolKind.Python => "Python",
            RegisteredToolKind.Pip => "pip",
            RegisteredToolKind.PythonModuleAwsmfunc => "awsmfunc",
            RegisteredToolKind.PythonModuleVsjetpack => "vsjetpack",
            RegisteredToolKind.VapourSynthUtilityPlugins => "vapoursynth-fillborders / vsfpng",
            RegisteredToolKind.PythonModuleNumpy => "numpy",
            RegisteredToolKind.Avs2PipeMod => "Avs2PipeMod",
            RegisteredToolKind.Av1an => "Av1an",
            RegisteredToolKind.DgDemux => "DGDemux",
            RegisteredToolKind.Eac3To => "eac3to",
            RegisteredToolKind.Deew => "deew",
            RegisteredToolKind.Dee => "DEE",
            RegisteredToolKind.OpusExt => "Opus Encoder",
            RegisteredToolKind.VapourSynthVshipPlugin => "Vship (VapourSynth)",
            RegisteredToolKind.Ffvship => "FFVship",
            RegisteredToolKind.VsScope => "VSScope",
            _ => kind.ToString()
        };
    }
}
