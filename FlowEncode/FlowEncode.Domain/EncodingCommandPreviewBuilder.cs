namespace FlowEncode.Domain;

public static class EncodingCommandPreviewBuilder
{
    public static CommandPreview Build(EncodingProfile profile, AppLanguage language = AppLanguage.Chinese)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var isEnglish = language == AppLanguage.English;

        return profile.Kind switch
        {
            EncoderKind.X264 => new CommandPreview(
                isEnglish ? $"{profile.Name} · x264 Pipeline Preview" : $"{profile.Name} · x264 管线预览",
                BuildX264Preview(profile),
                isEnglish
                    ? "Preview uses a VapourSynth y4m pipe placeholder; queued jobs automatically resolve the input pipeline and output path."
                    : "命令预览以 VapourSynth y4m 管线占位展示；加入队列后会自动解析实际输入管线与输出路径。"),
            EncoderKind.X265 => new CommandPreview(
                isEnglish ? $"{profile.Name} · x265 Pipeline Preview" : $"{profile.Name} · x265 管线预览",
                BuildX265Preview(profile),
                isEnglish
                    ? "x265 reads y4m pipe input from VapourSynth, AviSynth, or FFmpeg depending on the source type."
                    : "x265 通过 y4m 管道接收输入，根据片源类型自动选择 VapourSynth、AviSynth 或 FFmpeg。"),
            EncoderKind.SvtAv1 => new CommandPreview(
                isEnglish ? $"{profile.Name} · SVT-AV1 Pipeline Preview" : $"{profile.Name} · SVT-AV1 管线预览",
                BuildSvtAv1Preview(profile),
                isEnglish
                    ? "Default container is IVF; MKV output is also supported."
                    : "默认输出 IVF 容器，也可切换为 MKV 输出。"),
            _ => new CommandPreview(profile.Name, string.Empty, string.Empty)
        };
    }

    private static string BuildX264Preview(EncodingProfile profile)
    {
        var preset = EncoderArgumentValueNormalizer.NormalizePresetForCli(profile.Kind, profile.Preset);
        var tune = EncoderArgumentValueNormalizer.NormalizeTuneForCli(profile.Kind, profile.Tune);
        var profileValue = EncoderArgumentValueNormalizer.NormalizeProfileForCli(profile.Kind, profile.Profile);
        var statsFile = "\"{output}.x264_2pass.log\"";

        if (profile.RateControl == RateControlMode.TwoPass)
        {
            var pass1 = JoinArguments(
                @"vspipe -c y4m ""{input}.vpy"" - |",
                "x264",
                $"--preset {preset}",
                BuildRateControlArguments(profile.Kind, profile, statsFile, passIndex: 1),
                BuildOptionalArgument("--tune", tune),
                BuildOptionalArgument("--profile", profileValue),
                BuildOutputDepthArgument(profile),
                "--demuxer y4m --stdin y4m",
                BuildOptionalSegment(profile.AdditionalArguments),
                "-o \"NUL\" -");

            var pass2 = JoinArguments(
                @"vspipe -c y4m ""{input}.vpy"" - |",
                "x264",
                $"--preset {preset}",
                BuildRateControlArguments(profile.Kind, profile, statsFile, passIndex: 2),
                BuildOptionalArgument("--tune", tune),
                BuildOptionalArgument("--profile", profileValue),
                BuildOutputDepthArgument(profile),
                "--demuxer y4m --stdin y4m",
                BuildOptionalSegment(profile.AdditionalArguments),
                $"-o \"{{output}}.{profile.OutputContainer}\" -");

            return JoinStagePreview(pass1, pass2);
        }

        return JoinArguments(
            @"vspipe -c y4m ""{input}.vpy"" - |",
            "x264",
            $"--preset {preset}",
            BuildRateControlArguments(profile.Kind, profile),
            BuildOptionalArgument("--tune", tune),
            BuildOptionalArgument("--profile", profileValue),
            BuildOutputDepthArgument(profile),
                "--demuxer y4m --stdin y4m",
            BuildOptionalSegment(profile.AdditionalArguments),
            $"-o \"{{output}}.{profile.OutputContainer}\" -");
    }

    private static string BuildX265Preview(EncodingProfile profile)
    {
        var preset = EncoderArgumentValueNormalizer.NormalizePresetForCli(profile.Kind, profile.Preset);
        var tune = EncoderArgumentValueNormalizer.NormalizeTuneForCli(profile.Kind, profile.Tune);
        var profileValue = EncoderArgumentValueNormalizer.NormalizeProfileForCli(profile.Kind, profile.Profile);
        var statsFile = "\"{output}.x265_2pass.log\"";

        if (profile.RateControl == RateControlMode.TwoPass)
        {
            var pass1 = JoinArguments(
                @"vspipe -c y4m ""{input}.vpy"" - |",
                "x265",
                $"--preset {preset}",
                BuildRateControlArguments(profile.Kind, profile, statsFile, passIndex: 1),
                BuildOptionalArgument("--tune", tune),
                BuildOptionalArgument("--profile", profileValue),
                BuildOutputDepthArgument(profile),
                "--y4m --input -",
                BuildOptionalSegment(profile.AdditionalArguments),
                BuildOptionalSegment(profile.UhdParameters),
                "-o \"NUL\"");

            var pass2 = JoinArguments(
                @"vspipe -c y4m ""{input}.vpy"" - |",
                "x265",
                $"--preset {preset}",
                BuildRateControlArguments(profile.Kind, profile, statsFile, passIndex: 2),
                BuildOptionalArgument("--tune", tune),
                BuildOptionalArgument("--profile", profileValue),
                BuildOutputDepthArgument(profile),
                "--y4m --input -",
                BuildOptionalSegment(profile.AdditionalArguments),
                BuildOptionalSegment(profile.UhdParameters),
                $"-o \"{{output}}.{profile.OutputContainer}\"");

            return JoinStagePreview(pass1, pass2);
        }

        return JoinArguments(
            @"vspipe -c y4m ""{input}.vpy"" - |",
            "x265",
            $"--preset {preset}",
            BuildRateControlArguments(profile.Kind, profile),
            BuildOptionalArgument("--tune", tune),
            BuildOptionalArgument("--profile", profileValue),
            BuildOutputDepthArgument(profile),
                "--y4m --input -",
            BuildOptionalSegment(profile.AdditionalArguments),
            BuildOptionalSegment(profile.UhdParameters),
            $"-o \"{{output}}.{profile.OutputContainer}\"");
    }

    private static string BuildSvtAv1Preview(EncodingProfile profile)
    {
        var preset = EncoderArgumentValueNormalizer.NormalizePresetForCli(profile.Kind, profile.Preset);
        var tune = EncoderArgumentValueNormalizer.NormalizeTuneForCli(profile.Kind, profile.Tune);
        var profileValue = EncoderArgumentValueNormalizer.NormalizeProfileForCli(profile.Kind, profile.Profile);
        var statsFile = "\"{output}.svt-av1_2pass.log\"";

        if (profile.RateControl == RateControlMode.TwoPass)
        {
            var pass1 = JoinArguments(
                @"vspipe -c y4m ""{input}.vpy"" - |",
                "SvtAv1EncApp",
                $"--preset {preset}",
                BuildRateControlArguments(profile.Kind, profile, statsFile, passIndex: 1),
                BuildOptionalArgument("--tune", tune),
                BuildOptionalArgument("--profile", profileValue),
                "--progress 2",
                "--width {width}",
                "--height {height}",
                "--frames {frames}",
                "--input-depth 10",
                "--input -",
                BuildOptionalSegment(profile.AdditionalArguments),
                "-b \"NUL\"");

            var pass2 = JoinArguments(
                @"vspipe -c y4m ""{input}.vpy"" - |",
                "SvtAv1EncApp",
                $"--preset {preset}",
                BuildRateControlArguments(profile.Kind, profile, statsFile, passIndex: 2),
                BuildOptionalArgument("--tune", tune),
                BuildOptionalArgument("--profile", profileValue),
                "--progress 2",
                "--width {width}",
                "--height {height}",
                "--frames {frames}",
                "--input-depth 10",
                "--input -",
                BuildOptionalSegment(profile.AdditionalArguments),
                $"-b \"{{output}}.{profile.OutputContainer}\"");

            return JoinStagePreview(pass1, pass2);
        }

        return JoinArguments(
            @"vspipe -c y4m ""{input}.vpy"" - |",
            "SvtAv1EncApp",
            $"--preset {preset}",
            BuildRateControlArguments(profile.Kind, profile),
            BuildOptionalArgument("--tune", tune),
            BuildOptionalArgument("--profile", profileValue),
            "--progress 2",
            "--width {width}",
            "--height {height}",
            "--frames {frames}",
            "--input-depth 10",
            "--input -",
            BuildOptionalSegment(profile.AdditionalArguments),
            $"-b \"{{output}}.{profile.OutputContainer}\"");
    }

    private static string BuildRateControlArguments(EncoderKind kind, EncodingProfile profile)
    {
        return BuildRateControlArguments(kind, profile, null, null);
    }

    private static string BuildRateControlArguments(
        EncoderKind kind,
        EncodingProfile profile,
        string? statsFile,
        int? passIndex)
    {
        return profile.RateControl switch
        {
            RateControlMode.Crf => kind == EncoderKind.SvtAv1
                ? $"--rc 0 --crf {FormatNumber(profile.Quality)}"
                : $"--crf {FormatNumber(profile.Quality)}",
            RateControlMode.Cq or RateControlMode.Qp => kind == EncoderKind.SvtAv1
                ? EncoderCliParameters.BuildSvtQpArguments(profile.Quality)
                : EncoderCliParameters.BuildIntegerQpArgument(profile.Quality),
            RateControlMode.Abr or RateControlMode.Vbr => kind == EncoderKind.SvtAv1
                ? $"--rc 1 --tbr {profile.Bitrate ?? 3500}"
                : $"--bitrate {profile.Bitrate ?? 3500}",
            RateControlMode.TwoPass => kind switch
            {
                EncoderKind.X264 or EncoderKind.X265 => JoinArguments(
                    $"--bitrate {profile.Bitrate ?? 3500}",
                    passIndex.HasValue ? $"--pass {passIndex.Value}" : "--pass 1",
                    BuildOptionalArgument("--stats", statsFile ?? string.Empty)),
                EncoderKind.SvtAv1 => JoinArguments(
                    $"--rc 1 --tbr {profile.Bitrate ?? 3500}",
                    passIndex.HasValue ? $"--pass {passIndex.Value}" : "--pass 1",
                    BuildOptionalArgument("--stats", statsFile ?? string.Empty)),
                _ => string.Empty
            },
            _ => string.Empty
        };
    }

    private static string BuildOutputDepthArgument(EncodingProfile profile) =>
        $"--output-depth {EncoderCliParameters.ResolveOutputDepth(profile)?.ToString() ?? "{input_bit_depth}"}";

    private static string FormatNumber(double value)
    {
        return value.ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string BuildOptionalArgument(string option, string value)
    {
        return string.IsNullOrWhiteSpace(value) ? string.Empty : $"{option} {value}";
    }

    private static string BuildOptionalSegment(string segment)
    {
        return string.IsNullOrWhiteSpace(segment) ? string.Empty : segment.Trim();
    }

    private static string JoinArguments(params string[] arguments)
    {
        return string.Join(" ", arguments.Where(static part => !string.IsNullOrWhiteSpace(part)));
    }

    private static string JoinStagePreview(string pass1, string pass2)
    {
        return $"[Pass 1/2]{Environment.NewLine}{pass1}{Environment.NewLine}{Environment.NewLine}[Pass 2/2]{Environment.NewLine}{pass2}";
    }
}
