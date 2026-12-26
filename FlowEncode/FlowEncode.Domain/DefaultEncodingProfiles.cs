namespace FlowEncode.Domain;

public static class DefaultEncodingProfiles
{
    private static readonly EncodingProfile X264ProfileZh = new(
        EncoderKind.X264,
        "x264 默认参数",
        "1080p 高画质 AVC 参数，8-bit 输出，CRF + veryslow + High@L4.1。",
        "veryslow",
        string.Empty,
        "High",
        RateControlMode.Crf,
        18,
        null,
        "264",
        "--level 4.1 --vbv-bufsize 78125 --vbv-maxrate 62500 --ref 4 --keyint 240 --deblock -1:-1 --psy-rd 1.00:0.00 --qcomp 0.65 --aq-mode 3 --aq-strength 0.8 --no-mbtree --ipratio 1.30 --pbratio 1.20 --no-fast-pskip --no-dct-decimate",
        string.Empty);

    private static readonly EncodingProfile X264ProfileEn = X264ProfileZh with
    {
        Name = "x264 Default",
        Description = "High-quality 1080p AVC profile: 8-bit, CRF, veryslow, High@L4.1."
    };

    private static readonly EncodingProfile X265ProfileZh = new(
        EncoderKind.X265,
        "x265 默认参数",
        "通用高画质 HEVC 参数，10-bit 输出，CRF + slower + main10。",
        "slower",
        string.Empty,
        "main10",
        RateControlMode.Crf,
        18,
        null,
        "hevc",
        "--level-idc 5.1 --high-tier --vbv-bufsize 160000 --vbv-maxrate 160000 --hrd --aud --repeat-headers --no-open-gop --keyint 240 --no-sao --no-strong-intra-smoothing --deblock -1:-1 --psy-rd 1.5 --psy-rdoq 1.0 --rskip 2 --rskip-edge-threshold 2 --qcomp 0.65 --aq-mode 3 --aq-strength 0.75 --cbqpoffs -2 --crqpoffs -2 --no-cutree --ipratio 1.3 --pbratio 1.2",
        string.Empty);

    private static readonly EncodingProfile X265ProfileEn = X265ProfileZh with
    {
        Name = "x265 Default",
        Description = "General high-quality HEVC profile: 10-bit, CRF, slower, main10."
    };

    private static readonly EncodingProfile SvtAv1ProfileZh = new(
        EncoderKind.SvtAv1,
        "SVT-AV1 默认参数",
        "通用高画质 SVT-AV1 参数，10-bit 输出，CRF + preset 3 + VQ。",
        "3",
        "VQ",
        "main",
        RateControlMode.Crf,
        17,
        null,
        "ivf",
        "--keyint 10s --lookahead 60 --hierarchical-levels 4 --enable-qm 1 --qm-min 8 --enable-variance-boost 1 --variance-boost-strength 2 --sharpness 0 --ac-bias 1.5 --enable-stat-report 1",
        string.Empty);

    private static readonly EncodingProfile SvtAv1ProfileEn = SvtAv1ProfileZh with
    {
        Name = "SVT-AV1 Default",
        Description = "General high-quality SVT-AV1 profile: 10-bit, CRF, preset 3, VQ."
    };

    public static EncodingProfile GetDefault(EncoderKind kind, AppLanguage language = AppLanguage.Chinese)
    {
        var isEnglish = language == AppLanguage.English;
        return kind switch
        {
            EncoderKind.X264 => isEnglish ? X264ProfileEn : X264ProfileZh,
            EncoderKind.X265 => isEnglish ? X265ProfileEn : X265ProfileZh,
            EncoderKind.SvtAv1 => isEnglish ? SvtAv1ProfileEn : SvtAv1ProfileZh,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };
    }
}
