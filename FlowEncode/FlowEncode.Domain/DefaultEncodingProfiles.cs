namespace FlowEncode.Domain;

public static class DefaultEncodingProfiles
{
    private static readonly EncodingProfile X264Profile = new(
        EncoderKind.X264,
        "x264 默认参数",
        "通用 AVC 参数，默认 8-bit 输出，CRF + veryslow + High。",
        "veryslow",
        string.Empty,
        "High",
        RateControlMode.Crf,
        18,
        null,
        "264",
        "--level 4.1 --vbv-bufsize 78125 --vbv-maxrate 62500 --ref 4 --keyint 240 --deblock -1:-1 --psy-rd 1.00:0.00 --qcomp 0.65 --aq-mode 3 --aq-strength 0.8 --no-mbtree --ipratio 1.30 --pbratio 1.20 --no-fast-pskip --no-dct-decimate",
        string.Empty);

    private static readonly EncodingProfile X265Profile = new(
        EncoderKind.X265,
        "x265 默认参数",
        "通用 HEVC 参数，默认 10-bit 输出，CRF + slower + main10。",
        "slower",
        string.Empty,
        "main10",
        RateControlMode.Crf,
        18,
        null,
        "hevc",
        "--level-idc 5.1 --high-tier --vbv-bufsize 160000 --vbv-maxrate 160000 --hrd --aud --repeat-headers --no-open-gop --keyint 240 --no-sao --no-strong-intra-smoothing --deblock -1:-1 --psy-rd 1.5 --psy-rdoq 1.0 --rskip 2 --rskip-edge-threshold 2 --qcomp 0.65 --aq-mode 3 --aq-strength 0.75 --cbqpoffs -2 --crqpoffs -2 --no-cutree --ipratio 1.3 --pbratio 1.2",
        string.Empty);

    private static readonly EncodingProfile SvtAv1Profile = new(
        EncoderKind.SvtAv1,
        "AV1 默认参数",
        "通用 SVT-AV1 参数，默认 10-bit，CRF + preset 3 + VQ。",
        "3",
        "VQ",
        "main",
        RateControlMode.Crf,
        17,
        null,
        "ivf",
        "--keyint 10s --lookahead 60 --hierarchical-levels 4 --enable-tf 0 --enable-qm 1 --qm-min 8 --enable-variance-boost 1 --variance-boost-strength 2 --sharpness 0 --ac-bias 1.5 --enable-stat-report 1",
        string.Empty);

    public static EncodingProfile GetDefault(EncoderKind kind)
    {
        return kind switch
        {
            EncoderKind.X264 => X264Profile,
            EncoderKind.X265 => X265Profile,
            EncoderKind.SvtAv1 => SvtAv1Profile,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };
    }
}
