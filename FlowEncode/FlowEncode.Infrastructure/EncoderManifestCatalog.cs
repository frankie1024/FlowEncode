using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

internal static class EncoderManifestCatalog
{
    private static readonly IReadOnlyList<string> X26xPresets =
    [
        "ultrafast", "superfast", "veryfast", "faster", "fast",
        "medium", "slow", "slower", "veryslow", "placebo"
    ];

    private static readonly IReadOnlyList<EncoderCapability> Capabilities =
    [
        new EncoderCapability(
            EncoderKind.X264,
            "H.264/AVC encoder with mature psy tuning and wide playback compatibility.",
            X26xPresets,
            ["Film", "Animation", "Grain", "StillImage", "PSNR", "SSIM", "FastDecode", "ZeroLatency", "Touhou"],
            ["Baseline", "Main", "High", "High10", "High422", "High444"],
            [RateControlMode.Crf, RateControlMode.Cq, RateControlMode.TwoPass, RateControlMode.Abr],
            ["264", "mkv"],
            false,
            [
                new EncoderUpdateChannel(
                    "FlowEncode x264 Windows Builds",
                    "https://github.com/frankie1024/x264-windows-builds/releases/latest",
                    "Windows x64 builds used by FlowEncode."),
                new EncoderUpdateChannel(
                    "VideoLAN x264",
                    "https://code.videolan.org/videolan/x264",
                    "Upstream x264 source repository.")
            ]),
        new EncoderCapability(
            EncoderKind.X265,
            "H.265/HEVC encoder with full preset, tune, profile, and HDR10 metadata support.",
            X26xPresets,
            ["Grain", "PSNR", "SSIM", "FastDecode", "ZeroLatency", "Animation"],
            ["main", "main10", "mainstillpicture"],
            [RateControlMode.Crf, RateControlMode.Cq, RateControlMode.TwoPass, RateControlMode.Abr],
            ["hevc", "mkv"],
            false,
            [
                new EncoderUpdateChannel(
                    "FlowEncode x265 Windows Builds",
                    "https://github.com/frankie1024/x265-windows-builds/releases/latest",
                    "Windows x64 builds used by FlowEncode."),
                new EncoderUpdateChannel(
                    "MulticoreWare x265",
                    "https://github.com/Multicorewareinc/x265",
                    "Upstream x265 source repository.")
            ]),
        new EncoderCapability(
            EncoderKind.SvtAv1,
            "AV1 encoder using a 10-bit YUV 4:2:0 pipeline aligned with SVT-AV1 CLI presets, tunes, and profiles.",
            ["13", "12", "11", "10", "9", "8", "7", "6", "5", "4", "3", "2", "1", "0", "-1"],
            ["VQ", "PSNR", "SSIM", "MS-SSIM"],
            ["main"],
            [RateControlMode.Crf, RateControlMode.Qp, RateControlMode.TwoPass, RateControlMode.Vbr],
            ["ivf", "mkv"],
            true,
            [
                new EncoderUpdateChannel(
                    "FlowEncode SVT-AV1 Windows Builds",
                    "https://github.com/frankie1024/svt-av1-windows-builds/releases/latest",
                    "Windows x64 SVT-AV1 builds used by FlowEncode."),
                new EncoderUpdateChannel(
                    "AOMedia SVT-AV1",
                    "https://github.com/AOMediaCodec/SVT-AV1",
                    "Upstream SVT-AV1 releases and changelog.")
            ])
    ];

    public static IReadOnlyList<EncoderCapability> GetAll() => Capabilities;
}
