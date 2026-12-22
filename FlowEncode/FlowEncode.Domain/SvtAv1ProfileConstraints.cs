using System.Globalization;
using System.Text.RegularExpressions;

namespace FlowEncode.Domain;

public static partial class SvtAv1ProfileConstraints
{
    public const string NonTenBitParameterError =
        "FlowEncode's SVT-AV1 pipeline requires 10-bit input. Remove non-10-bit depth arguments or set bit depth to 10. / 当前 SVT-AV1 压制管线要求 10-bit 输入，请移除非 10-bit 位深参数或将其改为 10。";

    public const string UnsupportedOutputDepthError =
        "SVT-AV1 does not support --output-depth; FlowEncode's SVT-AV1 pipeline requires 10-bit input. Remove --output-depth and provide 10-bit input. / SVT-AV1 不支持 --output-depth，且当前管线要求 10-bit 输入，请移除 --output-depth 并提供 10-bit 输入。";

    public static string? GetParameterError(EncodingProfile profile)
    {
        if (profile.Kind != EncoderKind.SvtAv1) return null;
        var bitDepthError = GetBitDepthParameterError(profile.AdditionalArguments);
        if (bitDepthError is not null) return bitDepthError;

        var options = EncoderCliParameters.Read(profile.AdditionalArguments);
        var tune = options.GetValueOrDefault("--tune", profile.Tune);
        if (EncoderArgumentValueNormalizer.NormalizeTuneForCli(EncoderKind.SvtAv1, tune) == "3"
            && options.GetValueOrDefault("--avif") != "1"
            && options.GetValueOrDefault("--keyint") != "0")
            return "IQ tune requires all-intra (--keyint 0) or AVIF (--avif 1) mode. / IQ tune 仅支持全帧内 (--keyint 0) 或 AVIF (--avif 1) 模式。";

        if (options.TryGetValue("--lp", out var lp)
            && (!int.TryParse(lp, out var level) || level < 0 || level > 6))
            return "SVT-AV1 --lp is a parallelism level (0 = auto, 1–6 = level), not a CPU thread count. / SVT-AV1 的 --lp 表示并行级别（0 为自动，1–6 为并行档位），并非 CPU 线程数。";

        if (profile.RateControl is RateControlMode.Qp or RateControlMode.Cq)
        {
            if (options.TryGetValue("--aq-mode", out var aq) && aq != "0")
                return "QP mode requires --aq-mode 0. / QP 模式要求 --aq-mode 0。";
            if (options.ContainsKey("--crf") || options.TryGetValue("--rc", out var rc) && rc != "0")
                return "QP conflicts with the manually specified rate control. / QP 与自定义参数中的码率控制模式冲突。";
            foreach (var option in new[] { "--qp", "--cqp" })
                if (options.TryGetValue(option, out var value)
                    && (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var quality)
                        || quality != profile.Quality
                        || option == "--qp" && (!int.TryParse(value, out _) || quality > 63)))
                    return "Manual QP must match the selected quality (--qp: integer 1–63; --cqp: 1–70). / 自定义 QP 必须与界面质量值一致（--qp 为 1–63 整数，--cqp 为 1–70）。";
        }
        else if (options.ContainsKey("--qp") || options.ContainsKey("--cqp"))
            return "Manual QP conflicts with the selected rate control. / 自定义 QP 与所选码率控制模式冲突。";
        return null;
    }

    public static string? GetBitDepthParameterError(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments)) return null;
        var options = EncoderCliParameters.Read(arguments);
        if (options.ContainsKey("--output-depth"))
            return UnsupportedOutputDepthError;
        if (options.TryGetValue("--input-depth", out var inputDepth) && !IsTenBitValue(inputDepth))
            return NonTenBitParameterError;
        return null;
    }

    public static string? GetBackendBitDepthParameterError(string? backendArguments)
    {
        if (string.IsNullOrWhiteSpace(backendArguments)) return null;
        var tokens = CommandArgumentTokenizer.Tokenize(backendArguments);
        string? pixFormat = null;
        string? videoParams = null;
        string? ffmpegArgs = null;

        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            if (TryReadBackendOptionValue(tokens, ref index, "--pix-format", out var parsedPixFormat))
            {
                pixFormat = parsedPixFormat;
                continue;
            }

            if (TryReadBackendOptionValue(tokens, ref index, "--video-params", out var parsedVideoParams)
                || TryReadBackendOptionValue(tokens, ref index, "-v", out parsedVideoParams))
            {
                videoParams = parsedVideoParams;
                continue;
            }

            if (TryReadBackendOptionValue(tokens, ref index, "--ffmpeg", out var parsedFfmpegArgs)
                || TryReadBackendOptionValue(tokens, ref index, "-f", out parsedFfmpegArgs))
            {
                ffmpegArgs = parsedFfmpegArgs;
            }
        }

        if (pixFormat is not null && !IsTenBitPixelFormat(pixFormat))
            return NonTenBitParameterError;

        if (!string.IsNullOrWhiteSpace(videoParams))
        {
            var videoParamError = GetBitDepthParameterError(videoParams);
            if (videoParamError is not null)
                return videoParamError;
        }

        if (!string.IsNullOrWhiteSpace(ffmpegArgs))
        {
            var ffmpegPixFormat = ReadLastOptionValue(CommandArgumentTokenizer.Tokenize(ffmpegArgs), "-pix_fmt", "--pix_fmt");
            if (ffmpegPixFormat is not null && !IsTenBitPixelFormat(ffmpegPixFormat))
                return NonTenBitParameterError;
        }

        return null;
    }

    private static bool TryReadBackendOptionValue(IReadOnlyList<string> tokens, ref int index, string optionName, out string value)
    {
        var token = tokens[index];
        var prefix = optionName + "=";
        if (token.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            value = token[prefix.Length..];
            return true;
        }

        if (token.Equals(optionName, StringComparison.OrdinalIgnoreCase))
        {
            if (index + 1 < tokens.Count)
            {
                value = tokens[++index];
                return true;
            }

            value = string.Empty;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static string? ReadLastOptionValue(IReadOnlyList<string> tokens, params string[] optionNames)
    {
        string? latest = null;
        for (var index = 0; index < tokens.Count; index++)
        {
            foreach (var optionName in optionNames)
            {
                if (TryReadBackendOptionValue(tokens, ref index, optionName, out var value))
                {
                    latest = value;
                    break;
                }
            }
        }

        return latest;
    }

    public static bool HasTwoPassOverlayConflict(EncodingProfile profile)
    {
        return profile.Kind == EncoderKind.SvtAv1
            && profile.RateControl == RateControlMode.TwoPass
            && IsOverlayEnabled(profile.AdditionalArguments);
    }

    private static bool IsTenBitValue(string? value) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed == 10;

    private static bool IsTenBitPixelFormat(string? pixelFormat)
    {
        if (string.IsNullOrWhiteSpace(pixelFormat)) return false;
        var match = PixelFormatBitDepthRegex().Match(pixelFormat.Trim());
        return match.Success
            && int.TryParse(match.Groups["bits"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var bits)
            && bits == 10;
    }

    private static bool IsOverlayEnabled(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
        {
            return false;
        }

        var enabled = false;
        var tokens = CommandArgumentTokenizer.Tokenize(arguments);

        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];

            if (CommandArgumentTokenizer.TryParseInlineOption(token, "--enable-overlays", out var overlayValue))
            {
                enabled = IsTruthyValue(overlayValue);
                continue;
            }

            if (token.Equals("--enable-overlays", StringComparison.OrdinalIgnoreCase))
            {
                if (CommandArgumentTokenizer.TryReadValue(tokens, index, out var explicitValue))
                {
                    enabled = IsTruthyValue(explicitValue);
                    index++;
                }
                else
                {
                    enabled = true;
                }

                continue;
            }

            if (CommandArgumentTokenizer.TryParseInlineOption(token, "--svtav1-params", out var inlineParams))
            {
                ApplySvtParamOverrides(inlineParams, ref enabled);
                continue;
            }

            if (token.Equals("--svtav1-params", StringComparison.OrdinalIgnoreCase)
                && CommandArgumentTokenizer.TryReadValue(tokens, index, out var parameterValue))
            {
                ApplySvtParamOverrides(parameterValue, ref enabled);
                index++;
            }
        }

        return enabled;
    }

    private static void ApplySvtParamOverrides(string parameterValue, ref bool enabled)
    {
        foreach (var entry in parameterValue.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separatorIndex = entry.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = entry[..separatorIndex].Trim();
            var value = entry[(separatorIndex + 1)..].Trim();

            if (key.Equals("enable-overlays", StringComparison.OrdinalIgnoreCase))
            {
                enabled = IsTruthyValue(value);
            }
        }
    }

    private static bool IsTruthyValue(string value)
    {
        return value.Trim().ToLowerInvariant() switch
        {
            "0" or "false" or "off" or "no" => false,
            _ => true
        };
    }

    [GeneratedRegex(@"(?:p|gray|p0)(?<bits>8|9|10|12|14|16)(?:le|be)?$", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex PixelFormatBitDepthRegex();
}
