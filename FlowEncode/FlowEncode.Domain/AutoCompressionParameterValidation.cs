using System.Globalization;

namespace FlowEncode.Domain;

internal static class AutoCompressionParameterValidation
{
    public static void Validate(AutoCompressionRequest request)
    {
        var profile = request.SearchProfile;
        var options = ReadBackendOptions(request);
        var rate = profile?.ProbingRate ?? 1;
        if (options.TryGetValue("--probing-rate", out var manualRate))
        {
            TryInteger(manualRate, out rate);
        }
        if (rate is < 1 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(request.SearchProfile),
                "Probing rate must be an integer between 1 and 4. / 抽帧间隔只能填 1 到 4 的整数。");
        }

        var resolution = options.GetValueOrDefault("--probe-res") ?? profile?.ProbeResolution;
        if (resolution is not null && (!TryPair(resolution, 'x', out var width, out var height) || width < 1 || height < 1))
        {
            throw new ArgumentException("Use widthxheight for --probe-res, e.g. 1280x720. / 探测分辨率请按宽x高填写，如 1280x720。");
        }

        var range = options.GetValueOrDefault("--qp-range") ?? profile?.QuantizerRange;
        var (min, max) = request.EncoderKind == EncoderKind.SvtAv1 ? (1, 70) : (0, 51);
        if (range is not null && (!TryPair(range, '-', out var low, out var high) || low < min || low >= high || high > max))
        {
            throw new ArgumentException($"Use two increasing integers in {min}–{max} for --qp-range (e.g. 16-28). / 量化搜索范围请填 {min} 到 {max} 之间的两个递增整数，如 16-28。");
        }

        var requiresVs = request.Metric switch
        {
            AutoCompressionMetric.Vmaf => false,
            AutoCompressionMetric.Xpsnr or AutoCompressionMetric.XpsnrWeighted => rate > 1,
            _ => true
        };
        if (requiresVs && options.GetValueOrDefault("--chunk-method") is "select" or "segment" or "hybrid")
        {
            throw new ArgumentException("This metric and probing rate require a VapourSynth chunk method (lsmash, ffms2, bestsource, or dgdecnv). / 当前指标和抽帧间隔需要 VapourSynth 分块方式，请选 lsmash、ffms2、bestsource 或 dgdecnv。");
        }

        ValidateRateControl(options.GetValueOrDefault("--video-params", request.VideoParameters));
        if (options.TryGetValue("--probe-video-params", out var probeParameters))
        {
            ValidateRateControl(probeParameters);
        }
    }

    private static void ValidateRateControl(string parameters)
    {
        var options = EncoderCliParameters.Read(parameters);
        foreach (var (name, value) in options)
        {
            if (name is "--crf" or "--qp" or "-q" or "--cqp" or "--bitrate" or "--tbr" or "--lossless" or "--pass" ||
                name == "--rc" && value != "0")
            {
                throw new ArgumentException($"Remove {name} so Av1an can choose quality per scene (use --qp-range to bound the search). / 请移除 {name}，让 Av1an 按场景搜索质量参数；如需限制范围，请使用 --qp-range。");
            }
        }
    }

    internal static Dictionary<string, string> ReadBackendOptions(AutoCompressionRequest request)
    {
        var profile = request.SearchProfile;
        var tokens = CommandArgumentTokenizer.Tokenize(request.BackendArguments, throwOnUnclosedQuote: true);
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < tokens.Count; i++)
        {
            var parts = tokens[i].Split('=', 2);
            var name = parts[0] switch
            {
                "-v" => "--video-params",
                "-m" => "--chunk-method",
                "-w" => "--workers",
                "-e" => "--encoder",
                _ => parts[0]
            };
            bool supplied;
            switch (name)
            {
                case "-i" or "-o" or "--temp" or "--encoder" or "--target-quality" or "--target-metric" or "--probes" or "--progress-format":
                    supplied = true;
                    break;
                case "--workers": supplied = request.Workers.HasValue; break;
                case "--video-params": supplied = !string.IsNullOrWhiteSpace(request.VideoParameters); break;
                case "--probe-video-params": supplied = profile?.CopyVideoParameters == true; break;
                case "--qp-range": supplied = profile?.QuantizerRange is not null; break;
                case "--probing-rate": supplied = profile is { ProbingRate: not 1 }; break;
                case "--probe-res": supplied = profile?.ProbeResolution is not null; break;
                case "--probing-stat": supplied = profile?.ProbingStatistic is not null; break;
                case "--interp-method": supplied = profile?.InterpolationMethod is not null; break;
                case "--chunk-method": supplied = false; break;
                default: continue;
            }
            if (supplied || options.ContainsKey(name))
            {
                throw new ArgumentException($"Remove the duplicate {name} from Av1an extra arguments. / 请删除 Av1an 附加参数里重复的 {name}。");
            }
            var value = parts.Length == 2 ? parts[1] : ++i < tokens.Count ? tokens[i] : "";
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException($"Missing value for {name}. / 请补全 {name} 的参数值。");
            }
            options.Add(name, value);
        }
        return options;
    }

    private static bool TryInteger(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static bool TryPair(string text, char separator, out int first, out int second)
    {
        first = second = 0;
        var parts = text.Split(separator);
        return parts.Length == 2 && TryInteger(parts[0], out first) && TryInteger(parts[1], out second);
    }
}
