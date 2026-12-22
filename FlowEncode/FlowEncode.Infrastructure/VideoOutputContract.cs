using System.Globalization;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

internal sealed record VideoOutputContract(EncoderKind Kind, int BitDepth, string? Chroma, long? Frames)
{
    internal static VideoOutputContract ForAutoEncode(EncoderKind kind, string parameters, SourceVideoInfo source)
    {
        var options = EncoderCliParameters.Read(parameters);
        if (kind == EncoderKind.X265 && options.TryGetValue("-D", out var shortDepth) && !options.ContainsKey("--output-depth"))
        {
            parameters += $" --output-depth {shortDepth}";
        }
        var profile = new EncodingProfile(kind, "", "", "", "", "", RateControlMode.Crf, 0, null, "mkv", parameters, "");
        // The managed backend defaults to 10-bit HEVC. x264 otherwise defaults to 8-bit even on 10-bit sources.
        var defaultDepth = kind == EncoderKind.X264 && source.BitDepth < 10 ? 8 : 10;
        var depth = EncoderCliParameters.ResolveOutputDepth(profile, defaultDepth) ?? defaultDepth;
        var frames = source.IsFrameCountEstimated || source.TotalFrames is not > 0 ? null : source.TotalFrames;
        // Av1an can convert chroma independently of the source with --pix-format.
        return new VideoOutputContract(kind, depth, null, frames);
    }

    internal static VideoOutputContract Resolve(EncodingProfile profile, SourceVideoInfo? source, bool ignorePreflightChecks = false)
    {
        var options = EncoderCliParameters.Read(profile.AdditionalArguments,
            profile.Kind == EncoderKind.X265 ? profile.UhdParameters : null);
        var name = options.GetValueOrDefault("--profile", profile.Profile).ToLowerInvariant();
        var resolvedDepth = EncoderCliParameters.ResolveOutputDepth(profile, source?.BitDepth is > 0 ? source.BitDepth : null);
        var depth = resolvedDepth ?? (profile.Kind == EncoderKind.SvtAv1 ? 10 : 8);
        var chroma = ChromaOf(source?.PixelFormat);
        if (!ignorePreflightChecks)
        {
            if (chroma == "rgb")
                throw new ArgumentException("Convert RGB input to a supported YUV format before using the Y4M pipeline. / Y4M 管线不支持 RGB 输入，请先转换为编码器支持的 YUV 格式。");
        }
        if (profile.Kind == EncoderKind.X264 && options.TryGetValue("--output-csp", out var csp))
            chroma = csp.ToLowerInvariant() switch { "i420" => "420", "i422" => "422", "i444" => "444", _ => chroma };

        if (!ignorePreflightChecks)
        {
            if (profile.Kind == EncoderKind.SvtAv1)
            {
                var bitDepthParamError = SvtAv1ProfileConstraints.GetBitDepthParameterError(profile.AdditionalArguments);
                if (bitDepthParamError is not null)
                    throw new ArgumentException(bitDepthParamError);
                if (source is not null && source.BitDepth != 10)
                    throw new ArgumentException(FormatSvtAv1BitDepthError(source.BitDepth));
                if (depth != 10)
                    throw new ArgumentException(FormatSvtAv1BitDepthError(depth));
                if (chroma is not (null or "420"))
                    throw new ArgumentException("FlowEncode's SVT-AV1 pipeline requires 10-bit YUV 4:2:0 input. Convert the script or source first. / 当前 SVT-AV1 压制管线要求 10-bit YUV 4:2:0 输入，请先转换脚本或片源。");
                var svtProfile = EncoderArgumentValueNormalizer.NormalizeProfileForCli(profile.Kind, name);
                if (svtProfile is "1" or "2")
                    throw new ArgumentException("FlowEncode's SVT-AV1 pipeline only supports Main profile with YUV 4:2:0 (High/Professional are unavailable). / 当前 SVT-AV1 管线仅支持 YUV 4:2:0 的 Main Profile，不支持 High/Professional。");
            }

            if (profile.Kind == EncoderKind.X264 && name is "baseline" or "main" or "high" or "high10"
                && chroma is not (null or "420"))
                throw new ArgumentException("The selected H.264 profile requires YUV 4:2:0. / 所选 H.264 Profile 仅支持 YUV 4:2:0。");
            if (profile.Kind == EncoderKind.X265 && name is "main" or "main10" or "mainstillpicture"
                && chroma is not (null or "420"))
                throw new ArgumentException("The selected HEVC profile requires YUV 4:2:0. / 所选 HEVC Profile 仅支持 YUV 4:2:0。");
        }
        var frames = source?.IsFrameCountEstimated == true ? null : source?.TotalFrames;
        if (options.TryGetValue("--seek", out var seekValue) || options.TryGetValue("--skip", out seekValue))
            if (long.TryParse(seekValue, out var skip) && frames.HasValue) frames = Math.Max(0, frames.Value - skip);
        if (options.TryGetValue("--frames", out var frameValue) || options.TryGetValue("-n", out frameValue))
            if (long.TryParse(frameValue, out var limit) && limit > 0) frames = frames.HasValue ? Math.Min(frames.Value, limit) : limit;
        return new VideoOutputContract(profile.Kind, depth, chroma, frames);
    }

    internal static string FormatSvtAv1BitDepthError(int? actualBitDepth, bool allowManualDepthHint = false) =>
        actualBitDepth is > 0
            ? $"FlowEncode's SVT-AV1 pipeline requires 10-bit input (detected {actualBitDepth}-bit). Convert the script or source to 10-bit first. / 当前 SVT-AV1 压制管线要求 10-bit 输入（当前为 {actualBitDepth}-bit），请先将脚本或片源转换为 10-bit。"
            : allowManualDepthHint
                ? "FlowEncode's SVT-AV1 pipeline requires 10-bit input, but the input bit depth could not be confirmed. Use a 10-bit source or specify --input-depth 10. / 当前 SVT-AV1 压制管线要求 10-bit 输入，目前无法确认输入位深，请使用 10-bit 片源或指定 --input-depth 10。"
                : "FlowEncode's SVT-AV1 pipeline requires 10-bit input, but the input bit depth could not be confirmed. Convert the script or source to 10-bit first. / 当前 SVT-AV1 压制管线要求 10-bit 输入，目前无法确认输入位深，请先将脚本或片源转换为 10-bit。";

    internal static string? ChromaOf(string? pixelFormat)
    {
        var value = pixelFormat?.Trim().ToLowerInvariant() ?? string.Empty;
        if (value.Length == 0 || value == "unknown") return null;
        if (value is "yv12" or "i420" or "nv12" or "nv21"
            || value.StartsWith("p010", StringComparison.Ordinal)
            || value.StartsWith("p012", StringComparison.Ordinal)
            || value.StartsWith("p016", StringComparison.Ordinal)) return "420";
        if (value is "yv16" or "yuy2" or "nv16" or "uyvy" or "uyvy422" or "yuyv422"
            || value.StartsWith("p210", StringComparison.Ordinal)
            || value.StartsWith("p212", StringComparison.Ordinal)
            || value.StartsWith("p216", StringComparison.Ordinal)) return "422";
        if (value is "yv24" or "nv24" or "nv42"
            || value.StartsWith("p410", StringComparison.Ordinal)
            || value.StartsWith("p412", StringComparison.Ordinal)
            || value.StartsWith("p416", StringComparison.Ordinal)) return "444";
        foreach (var chroma in new[] { "420", "422", "444" })
            if (value.Contains(chroma, StringComparison.Ordinal)) return chroma;
        if (value.StartsWith("gray", StringComparison.Ordinal)) return "400";
        if (value.Contains("rgb", StringComparison.Ordinal)
            || value.Contains("bgr", StringComparison.Ordinal)
            || value.Contains("gbr", StringComparison.Ordinal)) return "rgb";
        return null;
    }
}
