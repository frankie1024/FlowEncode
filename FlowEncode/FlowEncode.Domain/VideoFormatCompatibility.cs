namespace FlowEncode.Domain;

public static class PixelFormatChroma
{
    public static string? Resolve(string? pixelFormat)
    {
        var value = pixelFormat?.Trim().ToLowerInvariant() ?? string.Empty;
        if (value.Length == 0 || value == "unknown")
        {
            return null;
        }

        if (value is "yv12" or "i420" or "nv12" or "nv21"
            || value.StartsWith("p010", StringComparison.Ordinal)
            || value.StartsWith("p012", StringComparison.Ordinal)
            || value.StartsWith("p016", StringComparison.Ordinal))
        {
            return "420";
        }

        if (value is "yv16" or "yuy2" or "nv16" or "uyvy" or "uyvy422" or "yuyv422"
            || value.StartsWith("p210", StringComparison.Ordinal)
            || value.StartsWith("p212", StringComparison.Ordinal)
            || value.StartsWith("p216", StringComparison.Ordinal))
        {
            return "422";
        }

        if (value is "yv24" or "nv24" or "nv42"
            || value.StartsWith("p410", StringComparison.Ordinal)
            || value.StartsWith("p412", StringComparison.Ordinal)
            || value.StartsWith("p416", StringComparison.Ordinal))
        {
            return "444";
        }

        foreach (var chroma in new[] { "420", "422", "444" })
        {
            if (value.Contains(chroma, StringComparison.Ordinal))
            {
                return chroma;
            }
        }

        if (value.StartsWith("gray", StringComparison.Ordinal))
        {
            return "400";
        }

        if (value.Contains("rgb", StringComparison.Ordinal)
            || value.Contains("bgr", StringComparison.Ordinal)
            || value.Contains("gbr", StringComparison.Ordinal))
        {
            return "rgb";
        }

        return null;
    }

    public static string FormatDisplay(string chroma) => chroma switch
    {
        "420" => "4:2:0",
        "422" => "4:2:2",
        "444" => "4:4:4",
        "400" => "4:0:0",
        _ => chroma
    };
}

public static class VideoFormatCompatibility
{
    public static string? GetVideoEncodeFormatError(
        EncodingProfile profile,
        SourceVideoMetadataSnapshot? source,
        AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (source is null)
        {
            return null;
        }

        var isZh = language == AppLanguage.Chinese;
        var chroma = PixelFormatChroma.Resolve(source.PixelFormat);
        if (chroma == "rgb")
        {
            return isZh
                ? "当前 Y4M 管线不支持 RGB 输入，请先转换为编码器支持的 YUV 格式。"
                : "The Y4M pipeline does not support RGB input. Convert the source to a supported YUV format first.";
        }

        var options = EncoderCliParameters.Read(
            profile.AdditionalArguments,
            profile.Kind == EncoderKind.X265 ? profile.UhdParameters : null);
        var profileName = options.GetValueOrDefault("--profile", profile.Profile).Trim().ToLowerInvariant();

        if (profile.Kind == EncoderKind.SvtAv1)
        {
            if (source.BitDepth > 0 && source.BitDepth != 10)
            {
                return isZh
                    ? $"当前 SVT-AV1 管线要求 10-bit 输入（当前源为 {source.BitDepth}-bit），请先转换片源或脚本输出位深。"
                    : $"FlowEncode's SVT-AV1 pipeline requires 10-bit input (detected {source.BitDepth}-bit). Convert the source or script output first.";
            }

            if (chroma is not (null or "420"))
            {
                var display = PixelFormatChroma.FormatDisplay(chroma);
                return isZh
                    ? $"当前 SVT-AV1 管线仅支持 YUV 4:2:0 输入（当前源为 YUV {display}），请先转换色度采样格式。"
                    : $"FlowEncode's SVT-AV1 pipeline requires YUV 4:2:0 input (detected YUV {display}). Convert the chroma subsampling first.";
            }

            var svtProfile = EncoderArgumentValueNormalizer.NormalizeProfileForCli(profile.Kind, profileName);
            if (svtProfile is "1" or "2")
            {
                return isZh
                    ? "当前 SVT-AV1 管线仅支持 YUV 4:2:0 的 Main Profile，不支持 High / Professional。"
                    : "FlowEncode's SVT-AV1 pipeline only supports Main profile with YUV 4:2:0 (High/Professional are unavailable).";
            }

            return null;
        }

        if (profile.Kind == EncoderKind.X264
            && profileName is "baseline" or "main" or "high" or "high10"
            && chroma is not (null or "420")
            && !options.ContainsKey("--output-csp"))
        {
            var display = PixelFormatChroma.FormatDisplay(chroma);
            return isZh
                ? $"所选 x264 Profile（{profileName}）仅支持 YUV 4:2:0 输入，当前源为 YUV {display}。请切换 Profile 或转换输入色度。"
                : $"The selected x264 profile ({profileName}) requires YUV 4:2:0 input, but the source is YUV {display}. Adjust the profile or input chroma.";
        }

        if (profile.Kind == EncoderKind.X265
            && profileName is "main" or "main10" or "mainstillpicture"
            && chroma is not (null or "420"))
        {
            var display = PixelFormatChroma.FormatDisplay(chroma);
            return isZh
                ? $"所选 x265 Profile（{profileName}）仅支持 YUV 4:2:0 输入，当前源为 YUV {display}。请切换 Profile 或转换输入色度。"
                : $"The selected x265 profile ({profileName}) requires YUV 4:2:0 input, but the source is YUV {display}. Adjust the profile or input chroma.";
        }

        return null;
    }

    public static string? GetAutoCompressionFormatError(
        EncoderKind encoderKind,
        SourceVideoMetadataSnapshot? source,
        AppLanguage language)
    {
        if (source is null)
        {
            return null;
        }

        var isZh = language == AppLanguage.Chinese;
        var chroma = PixelFormatChroma.Resolve(source.PixelFormat);
        if (chroma == "rgb")
        {
            return isZh
                ? "当前编码管线不支持 RGB 输入，请先转换为编码器支持的 YUV 格式。"
                : "This encoding pipeline does not support RGB input. Convert the source to a supported YUV format first.";
        }

        if (encoderKind == EncoderKind.SvtAv1)
        {
            if (source.BitDepth > 0 && source.BitDepth != 10)
            {
                return isZh
                    ? $"当前 SVT-AV1 管线要求 10-bit 输入（当前源为 {source.BitDepth}-bit），请先转换片源或脚本输出位深。"
                    : $"FlowEncode's SVT-AV1 pipeline requires 10-bit input (detected {source.BitDepth}-bit). Convert the source or script output first.";
            }

            if (chroma is not (null or "420"))
            {
                var display = PixelFormatChroma.FormatDisplay(chroma);
                return isZh
                    ? $"当前 SVT-AV1 管线仅支持 YUV 4:2:0 输入（当前源为 YUV {display}），请先转换色度采样格式。"
                    : $"FlowEncode's SVT-AV1 pipeline requires YUV 4:2:0 input (detected YUV {display}). Convert the chroma subsampling first.";
            }
        }

        return null;
    }
}
