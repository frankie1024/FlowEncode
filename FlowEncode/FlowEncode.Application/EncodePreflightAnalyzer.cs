using System.Globalization;
using System.Text.RegularExpressions;
using FlowEncode.Domain;

namespace FlowEncode.Application;

public sealed record VideoEncodePreflightInput(
    string SourcePath,
    EncodingProfile Profile,
    string RawAdditionalArguments,
    string RawUhdParameters,
    bool UseAv1anParallelVideoEncoding,
    string? ScriptText = null,
    SourceVideoMetadataSnapshot? SourceMetadata = null,
    bool SuppressConstraintDuplicates = false);

public sealed record AutoCompressionPreflightInput(
    string SourcePath,
    EncoderKind EncoderKind,
    string VideoParameters,
    string BackendArguments,
    string? ProbeResolution = null,
    string? ScriptText = null,
    SourceVideoMetadataSnapshot? SourceMetadata = null);

public static class EncodePreflightAnalyzer
{
    private static readonly HashSet<string> SdrColorValues = new(StringComparer.OrdinalIgnoreCase)
    {
        "bt709", "smpte170m", "bt470bg", "smpte240m", "fcc", "bt470m", "1", "5", "6"
    };

    private static readonly HashSet<string> ColorOptionNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "--colorprim", "--colormatrix", "--transfer",
        "--color-primaries", "--matrix-coefficients", "--transfer-characteristics"
    };

    private static readonly HashSet<string> PanelOverrideOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "--preset", "--tune", "--profile", "--crf", "--cq", "--qp", "--bitrate", "--tbr", "--pass", "--passes"
    };

    private static readonly HashSet<string> Av1anForbiddenRateControlOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "--crf", "--qp", "-q", "--cqp", "--bitrate", "--tbr", "--lossless", "--pass"
    };

    private static readonly Regex HdrUhdParameterRegex = new(
        @"(?:--hdr10(?:-opt)?|--master-display|--max-cll|--dhdr10-info)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static EncodePreflightReport AnalyzeVideoEncode(
        VideoEncodePreflightInput input,
        EncodePreflightOptions? options,
        AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(input);
        var effectiveOptions = options ?? EncodePreflightOptions.Default;
        if (!effectiveOptions.Enabled || string.IsNullOrWhiteSpace(input.SourcePath))
        {
            return EncodePreflightReport.Empty;
        }

        var issues = new List<EncodePreflightIssue>();
        var isZh = language == AppLanguage.Chinese;

        if (effectiveOptions.CheckVapourSynthDebug && !string.IsNullOrWhiteSpace(input.ScriptText))
        {
            AppendVapourSynthScriptIssues(issues, input.ScriptText, effectiveOptions.CheckFormatMismatch, isZh);
        }

        if (effectiveOptions.CheckFormatMismatch && input.SourceMetadata is not null)
        {
            AppendVideoFormatMismatchIssues(issues, input.Profile, input.SourceMetadata, isZh);
        }

        if (effectiveOptions.CheckColorAndHdr && input.SourceMetadata is not null)
        {
            AppendColorAndHdrIssues(issues, input.Profile, input.RawAdditionalArguments, input.RawUhdParameters, input.SourceMetadata, isZh);
        }

        if (effectiveOptions.CheckArgumentConflicts)
        {
            AppendVideoArgumentIssues(issues, input, isZh);
        }

        return issues.Count == 0 ? EncodePreflightReport.Empty : new EncodePreflightReport(issues);
    }

    public static EncodePreflightReport AnalyzeAutoCompression(
        AutoCompressionPreflightInput input,
        EncodePreflightOptions? options,
        AppLanguage language)
    {
        ArgumentNullException.ThrowIfNull(input);
        var effectiveOptions = options ?? EncodePreflightOptions.Default;
        if (!effectiveOptions.Enabled || string.IsNullOrWhiteSpace(input.SourcePath))
        {
            return EncodePreflightReport.Empty;
        }

        var issues = new List<EncodePreflightIssue>();
        var isZh = language == AppLanguage.Chinese;

        if (effectiveOptions.CheckVapourSynthDebug && !string.IsNullOrWhiteSpace(input.ScriptText))
        {
            AppendVapourSynthScriptIssues(issues, input.ScriptText, effectiveOptions.CheckFormatMismatch, isZh);
        }

        if (effectiveOptions.CheckFormatMismatch && input.SourceMetadata is not null)
        {
            var chroma = ResolveChroma(input.SourceMetadata.PixelFormat);
            if (chroma == "rgb")
            {
                issues.Add(new EncodePreflightIssue(
                    "format.rgb-input",
                    EncodePreflightSeverity.HighRisk,
                    isZh ? "输入为 RGB 格式" : "RGB input detected",
                    isZh ? "当前编码管线仅支持 YUV 输入，请先将 RGB 转为 YUV。" : "This encoding pipeline supports YUV input only. Convert RGB to YUV first."));
            }

            if (input.EncoderKind == EncoderKind.SvtAv1)
            {
                if (input.SourceMetadata.BitDepth > 0 && input.SourceMetadata.BitDepth != 10)
                {
                    issues.Add(new EncodePreflightIssue(
                        "format.svtav1-bitdepth",
                        EncodePreflightSeverity.HighRisk,
                        isZh ? $"SVT-AV1 输入位深为 {input.SourceMetadata.BitDepth}-bit" : $"SVT-AV1 source is {input.SourceMetadata.BitDepth}-bit",
                        isZh ? "当前 SVT-AV1 压制管线要求 10-bit 输入。" : "FlowEncode's SVT-AV1 pipeline requires 10-bit input."));
                }

                if (chroma is not (null or "420"))
                {
                    issues.Add(new EncodePreflightIssue(
                        "format.svtav1-chroma",
                        EncodePreflightSeverity.HighRisk,
                        isZh ? $"SVT-AV1 输入色度为 YUV {FormatChromaDisplay(chroma)}" : $"SVT-AV1 source uses YUV {FormatChromaDisplay(chroma)}",
                        isZh ? "SVT-AV1 Main Profile 仅支持 YUV 4:2:0 输入。" : "SVT-AV1 Main profile requires YUV 4:2:0 input."));
                }
            }
        }

        if (effectiveOptions.CheckColorAndHdr && input.SourceMetadata is { IsHdr: true } && HasConflictingSdrColorArgs(input.VideoParameters))
        {
            issues.Add(new EncodePreflightIssue(
                "color.hdr-bt709-conflict",
                EncodePreflightSeverity.Warning,
                isZh ? "视频参数中包含 SDR 色彩标记（与 HDR 片源冲突）" : "SDR color flags conflict with HDR source",
                isZh ? "检测到 bt709 等 SDR 色彩参数，可能覆盖片源的 HDR 色彩信息。" : "Found SDR color flags (e.g. bt709) that may override HDR metadata.",
                EncodePreflightFixKind.RemoveConflictingColorArgs,
                isZh ? "移除冲突色彩参数" : "Remove SDR flags"));
        }

        if (effectiveOptions.CheckArgumentConflicts)
        {
            if (HasAv1anForbiddenRateControlArgs(input.VideoParameters))
            {
                issues.Add(new EncodePreflightIssue(
                    "args.av1an-rate-control",
                    EncodePreflightSeverity.HighRisk,
                    isZh ? "视频参数包含与 Av1an 目标画质冲突的码控开关" : "Video parameters contain rate-control flags that conflict with Av1an",
                    isZh ? "Av1an 按场景动态搜索 CRF；如需限幅请使用 --qp-range。" : "Av1an picks CRF per scene. Use --qp-range to bound quality instead.",
                    EncodePreflightFixKind.RemoveAv1anForbiddenArgs,
                    isZh ? "移除冲突码控参数" : "Strip rate-control flags"));
            }

            if (input.SourceMetadata is { Width: > 0, Height: > 0 }
                && TryParseResolutionPair(input.ProbeResolution, out var probeW, out var probeH)
                && (probeW > input.SourceMetadata.Width || probeH > input.SourceMetadata.Height))
            {
                issues.Add(new EncodePreflightIssue(
                    "args.av1an-proberes-upscale",
                    EncodePreflightSeverity.Warning,
                    isZh ? $"探测分辨率 ({probeW}x{probeH}) 高于片源 ({input.SourceMetadata.Width}x{input.SourceMetadata.Height})" : $"Probe resolution ({probeW}x{probeH}) exceeds source ({input.SourceMetadata.Width}x{input.SourceMetadata.Height})",
                    isZh ? "放大探测既拖慢试压速度，也容易扭曲画质评分。" : "Upscaling during probing slows down search and can skew quality metrics.",
                    EncodePreflightFixKind.ClearAutoProbeResolution,
                    isZh ? "清空探测分辨率" : "Clear probe resolution"));
            }
        }

        return issues.Count == 0 ? EncodePreflightReport.Empty : new EncodePreflightReport(issues);
    }

    public static string DisableVapourSynthDebugSwitches(string script)
    {
        var updated = script ?? string.Empty;
        if (VapourSynthSmartScriptEditor.IsSmartSamplingEnabled(updated))
        {
            updated = VapourSynthSmartScriptEditor.ToggleSmartSampling(updated).UpdatedScript;
        }

        if (VapourSynthSmartScriptEditor.IsBeforeAfterCompareEnabled(updated))
        {
            updated = VapourSynthSmartScriptEditor.ToggleBeforeAfterCompare(updated, 1).UpdatedScript;
        }

        if (VapourSynthSmartScriptEditor.IsFrameInfoEnabled(updated))
        {
            updated = VapourSynthSmartScriptEditor.ToggleFrameInfo(updated).UpdatedScript;
        }

        return updated;
    }

    public static string RemoveConflictingSdrColorArguments(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
        {
            return string.Empty;
        }

        var tokens = CommandArgumentTokenizer.Tokenize(arguments);
        var kept = new List<string>(tokens.Count);
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (CommandArgumentTokenizer.TryParseInlineOption(token, out var inlineName, out var inlineValue))
            {
                if (ColorOptionNames.Contains(inlineName) && inlineValue is not null && SdrColorValues.Contains(inlineValue))
                {
                    continue;
                }

                kept.Add(QuoteIfNeeded(token));
                continue;
            }

            if (ColorOptionNames.Contains(token)
                && CommandArgumentTokenizer.TryReadValue(tokens, i, out var nextValue)
                && SdrColorValues.Contains(nextValue))
            {
                i++;
                continue;
            }

            kept.Add(QuoteIfNeeded(token));
        }

        return string.Join(' ', kept);
    }

    public static string RemoveAv1anForbiddenArguments(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
        {
            return string.Empty;
        }

        var tokens = CommandArgumentTokenizer.Tokenize(arguments);
        var kept = new List<string>(tokens.Count);
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (CommandArgumentTokenizer.TryParseInlineOption(token, out var inlineName, out var inlineValue))
            {
                if (Av1anForbiddenRateControlOptions.Contains(inlineName)
                    || (string.Equals(inlineName, "--rc", StringComparison.OrdinalIgnoreCase) && inlineValue != "0"))
                {
                    continue;
                }

                kept.Add(QuoteIfNeeded(token));
                continue;
            }

            if (Av1anForbiddenRateControlOptions.Contains(token))
            {
                if (!string.Equals(token, "--lossless", StringComparison.OrdinalIgnoreCase)
                    && CommandArgumentTokenizer.TryReadValue(tokens, i, out _))
                {
                    i++;
                }

                continue;
            }

            if (string.Equals(token, "--rc", StringComparison.OrdinalIgnoreCase)
                && CommandArgumentTokenizer.TryReadValue(tokens, i, out var rcVal)
                && rcVal != "0")
            {
                i++;
                continue;
            }

            kept.Add(QuoteIfNeeded(token));
        }

        return string.Join(' ', kept);
    }

    public static string RemovePanelOverrideArguments(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
        {
            return string.Empty;
        }

        var tokens = CommandArgumentTokenizer.Tokenize(arguments);
        var kept = new List<string>(tokens.Count);
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (CommandArgumentTokenizer.TryParseInlineOption(token, out var inlineName, out _))
            {
                if (PanelOverrideOptions.Contains(inlineName))
                {
                    continue;
                }

                kept.Add(QuoteIfNeeded(token));
                continue;
            }

            if (PanelOverrideOptions.Contains(token))
            {
                if (CommandArgumentTokenizer.TryReadValue(tokens, i, out _))
                {
                    i++;
                }

                continue;
            }

            kept.Add(QuoteIfNeeded(token));
        }

        return string.Join(' ', kept);
    }

    private static void AppendVapourSynthScriptIssues(
        ICollection<EncodePreflightIssue> issues,
        string scriptText,
        bool checkFormatMismatch,
        bool isZh)
    {
        var report = VapourSynthSmartScriptEditor.AnalyzeEncodePreflight(scriptText);
        if (report.HasAutoFixableIssues)
        {
            var activeNames = new List<string>(3);
            if (report.HasActiveSampling) activeNames.Add(isZh ? "取样" : "Sampling");
            if (report.HasActiveAbCompare) activeNames.Add(isZh ? "A/B 对比" : "A/B Compare");
            if (report.HasActiveManagedFrameInfo) activeNames.Add("FrameInfo");

            issues.Add(new EncodePreflightIssue(
                "vs.managed-debug-switches",
                EncodePreflightSeverity.Warning,
                isZh ? $"VS 脚本仍启用调试开关：{string.Join("、", activeNames)}" : $"VS script has active debug switches: {string.Join(", ", activeNames)}",
                isZh ? "忘记关闭会导致成片仅为抽样片段或带有调试叠加。" : "Leaving these on will encode only a sample or burn debug text into the video.",
                EncodePreflightFixKind.DisableVsDebugSwitches,
                isZh ? "关闭调试开关" : "Disable switches"));
        }

        if (report.HasManualDebugOverlay)
        {
            issues.Add(new EncodePreflightIssue(
                "vs.manual-debug-overlay",
                EncodePreflightSeverity.Warning,
                isZh ? "VS 脚本包含手动调试叠加（FrameInfo / Subtitle / text）" : "VS script contains manual debug overlays (FrameInfo / Subtitle / text)",
                isZh ? "请确认不是测试时忘记删除的调试文本叠加。" : "Verify this overlay is intentional before encoding."));
        }

        if (report.HasMultipleOutputs)
        {
            issues.Add(new EncodePreflightIssue(
                "vs.multiple-outputs",
                EncodePreflightSeverity.Warning,
                isZh ? $"VS 脚本存在 {report.OutputCount} 个 set_output 输出节点" : $"VS script defines {report.OutputCount} set_output nodes",
                isZh ? "压制默认使用索引 0 的输出，请确认目标节点正确。" : "Encoding consumes output index 0 by default; verify the intended clip is on index 0."));
        }

        if (checkFormatMismatch && report.HasLikely16BitOutput)
        {
            issues.Add(new EncodePreflightIssue(
                "vs.likely-16bit-output",
                EncodePreflightSeverity.HighRisk,
                isZh ? "VS 脚本末尾疑似仍为 16-bit 输出" : "VS script likely outputs 16-bit video",
                isZh ? "滤镜链升至 16-bit 后若未在末尾降回 10-bit / 8-bit，多数编码器无法直接接收。" : "Most encoders require converting back to 10-bit or 8-bit at the end of a 16-bit filter chain."));
        }

        if (checkFormatMismatch && report.HasOddCropForSubsampled)
        {
            issues.Add(new EncodePreflightIssue(
                "vs.odd-crop",
                EncodePreflightSeverity.Warning,
                isZh ? "VS 脚本存在奇数裁切参数（色度子采样）" : "VS script contains odd crop values for subsampled chroma",
                isZh ? "违反色度子采样偶对齐的奇数裁切（4:2:0 任意边、4:2:2 水平边）会导致脚本运行报错。" : "Odd crop values violating chroma subsampling alignment (4:2:0 any edge, 4:2:2 horizontal) fail at runtime."));
        }
    }

    private static void AppendVideoFormatMismatchIssues(
        ICollection<EncodePreflightIssue> issues,
        EncodingProfile profile,
        SourceVideoMetadataSnapshot source,
        bool isZh)
    {
        var chroma = ResolveChroma(source.PixelFormat);
        if (chroma == "rgb")
        {
            issues.Add(new EncodePreflightIssue(
                "format.rgb-input",
                EncodePreflightSeverity.HighRisk,
                isZh ? "输入为 RGB 格式" : "RGB input detected",
                isZh ? "Y4M 管线仅支持 YUV 输入，请先将 RGB 转为 YUV。" : "The Y4M pipeline supports YUV input only. Convert RGB to YUV first."));
        }

        if (chroma == "420" && ((source.Width > 0 && source.Width % 2 != 0) || (source.Height > 0 && source.Height % 2 != 0)))
        {
            issues.Add(new EncodePreflightIssue(
                "format.odd-dimensions",
                EncodePreflightSeverity.Warning,
                isZh ? $"YUV 4:2:0 片源分辨率存在奇数（{source.Width}×{source.Height}）" : $"Odd dimensions on YUV 4:2:0 source ({source.Width}x{source.Height})",
                isZh ? "YUV 4:2:0 编码要求宽高均为偶数。" : "YUV 4:2:0 encoding requires even width and height."));
        }

        var options = EncoderCliParameters.Read(profile.AdditionalArguments,
            profile.Kind == EncoderKind.X265 ? profile.UhdParameters : null);
        var profileName = options.GetValueOrDefault("--profile", profile.Profile).Trim().ToLowerInvariant();

        if (profile.Kind == EncoderKind.SvtAv1)
        {
            if (source.BitDepth > 0 && source.BitDepth != 10)
            {
                issues.Add(new EncodePreflightIssue(
                    "format.svtav1-bitdepth",
                    EncodePreflightSeverity.HighRisk,
                    isZh ? $"SVT-AV1 输入位深为 {source.BitDepth}-bit" : $"SVT-AV1 input is {source.BitDepth}-bit",
                    isZh ? "当前 SVT-AV1 压制管线要求 10-bit 输入。" : "FlowEncode's SVT-AV1 pipeline requires 10-bit input."));
            }

            if (chroma is not (null or "420"))
            {
                issues.Add(new EncodePreflightIssue(
                    "format.svtav1-chroma",
                    EncodePreflightSeverity.HighRisk,
                    isZh ? $"SVT-AV1 输入色度为 YUV {FormatChromaDisplay(chroma)}" : $"SVT-AV1 input uses YUV {FormatChromaDisplay(chroma)}",
                    isZh ? "SVT-AV1 Main Profile 仅支持 YUV 4:2:0 输入。" : "SVT-AV1 Main profile requires YUV 4:2:0 input."));
            }
        }
        else if (profile.Kind == EncoderKind.X264
                 && profileName is "baseline" or "main" or "high" or "high10"
                 && chroma is not (null or "420")
                 && !options.ContainsKey("--output-csp"))
        {
            issues.Add(new EncodePreflightIssue(
                "format.x264-profile-chroma",
                EncodePreflightSeverity.HighRisk,
                isZh ? $"x264 {profileName} 与 YUV {FormatChromaDisplay(chroma)} 输入不匹配" : $"x264 {profileName} does not match YUV {FormatChromaDisplay(chroma)} input",
                isZh ? "所选 H.264 Profile 仅支持 YUV 4:2:0，请调整 Profile 或输入色度。" : "The selected H.264 profile requires YUV 4:2:0. Adjust the profile or input chroma."));
        }
        else if (profile.Kind == EncoderKind.X265
                 && profileName is "main" or "main10" or "mainstillpicture"
                 && chroma is not (null or "420"))
        {
            issues.Add(new EncodePreflightIssue(
                "format.x265-profile-chroma",
                EncodePreflightSeverity.HighRisk,
                isZh ? $"x265 {profileName} 与 YUV {FormatChromaDisplay(chroma)} 输入不匹配" : $"x265 {profileName} does not match YUV {FormatChromaDisplay(chroma)} input",
                isZh ? "所选 HEVC Profile 仅支持 YUV 4:2:0，请调整 Profile 或输入色度。" : "The selected HEVC profile requires YUV 4:2:0. Adjust the profile or input chroma."));
        }
    }

    private static void AppendColorAndHdrIssues(
        ICollection<EncodePreflightIssue> issues,
        EncodingProfile profile,
        string rawAdditionalArguments,
        string rawUhdParameters,
        SourceVideoMetadataSnapshot source,
        bool isZh)
    {
        var isHdr = source.IsHdr;
        var profileName = profile.Profile?.Trim().ToLowerInvariant() ?? string.Empty;

        if (isHdr && profile.Kind == EncoderKind.X265 && profileName == "main")
        {
            issues.Add(new EncodePreflightIssue(
                "color.hdr-8bit-profile",
                EncodePreflightSeverity.Warning,
                isZh ? $"HDR 片源（{source.HdrLabel}）选用了 8-bit Profile (main)" : $"HDR source ({source.HdrLabel}) uses 8-bit profile (main)",
                isZh ? "8-bit 压制 HDR 极易出现严重色带，建议切换为 main10。" : "Encoding HDR at 8-bit causes severe banding; switching to main10 is strongly recommended.",
                EncodePreflightFixKind.SwitchX265ToMain10,
                isZh ? "切为 main10" : "Switch to main10"));
        }

        if (isHdr && (HasConflictingSdrColorArgs(rawAdditionalArguments) || HasConflictingSdrColorArgs(rawUhdParameters)))
        {
            issues.Add(new EncodePreflightIssue(
                "color.hdr-bt709-conflict",
                EncodePreflightSeverity.Warning,
                isZh ? "自定义参数中残留 SDR 色彩标记（与 HDR 片源冲突）" : "SDR color flags conflict with HDR source",
                isZh ? "检测到 bt709 等 SDR 色彩标记；移除后将自动透传片源的 HDR 色彩信息。" : "Found SDR color flags (e.g. bt709); removing them lets FlowEncode pass through HDR color signaling automatically.",
                EncodePreflightFixKind.RemoveConflictingColorArgs,
                isZh ? "移除冲突色彩标记" : "Remove SDR flags"));
        }

        if (!isHdr && profile.Kind == EncoderKind.X265 && !string.IsNullOrWhiteSpace(rawUhdParameters) && HdrUhdParameterRegex.IsMatch(rawUhdParameters))
        {
            issues.Add(new EncodePreflightIssue(
                "color.sdr-hdr-uhd-leftover",
                EncodePreflightSeverity.Warning,
                isZh ? "SDR 片源带有 HDR 专属参数" : "SDR source has HDR parameters set",
                isZh ? "HDR 参数框中存在 --hdr10-opt / --master-display 等参数，可能是上次模板残留。" : "HDR parameters contain flags (e.g. --hdr10-opt or --master-display) that may be left over from an HDR encode.",
                EncodePreflightFixKind.ClearUhdParameters,
                isZh ? "清空 HDR 参数" : "Clear HDR params"));
        }
    }

    private static void AppendVideoArgumentIssues(
        ICollection<EncodePreflightIssue> issues,
        VideoEncodePreflightInput input,
        bool isZh)
    {
        if (!input.SuppressConstraintDuplicates)
        {
            var conflict = EncoderArgumentConflictValidator.FindFirstConflict(
                input.Profile.Kind,
                input.RawAdditionalArguments,
                input.Profile.Kind == EncoderKind.X265 ? input.RawUhdParameters : null);
            if (conflict is not null)
            {
                issues.Add(new EncodePreflightIssue(
                    "args.conflict",
                    EncodePreflightSeverity.HighRisk,
                    isZh ? $"自定义参数存在冲突（{conflict.OptionName}）" : $"Conflicting arguments detected ({conflict.OptionName})",
                    isZh ? $"同时指定了 {conflict.FirstOptionName} 与 {conflict.SecondOptionName}，实际生效结果可能与预期不符。" : $"Both {conflict.FirstOptionName} and {conflict.SecondOptionName} are specified; effective behavior may be unintended."));
            }
        }

        var overridden = FindPanelOverrideOptions(input.RawAdditionalArguments);
        if (overridden.Count > 0)
        {
            var joined = string.Join(" / ", overridden);
            issues.Add(new EncodePreflightIssue(
                "args.panel-override",
                EncodePreflightSeverity.Warning,
                isZh ? $"自定义参数包含与面板重复的选项：{joined}" : $"Custom arguments duplicate panel controls: {joined}",
                isZh ? "自定义参数中重复填写这些选项可能会覆盖或忽略界面面板的对应设置。" : "Specifying these options in custom arguments may override or ignore the UI controls.",
                EncodePreflightFixKind.RemoveOverriddenPanelArgs,
                isZh ? "移除重复参数" : "Remove duplicates"));
        }

        if (!input.SuppressConstraintDuplicates
            && input.UseAv1anParallelVideoEncoding
            && HasAv1anForbiddenRateControlArgs(input.RawAdditionalArguments))
        {
            issues.Add(new EncodePreflightIssue(
                "args.av1an-parallel-conflict",
                EncodePreflightSeverity.HighRisk,
                isZh ? "Av1an 并行压制的自定义参数包含冲突码控选项" : "Av1an parallel mode arguments contain conflicting rate-control flags",
                isZh ? "Av1an 并行压制会自动注入 CRF，请移除自定义参数中的 --crf / --pass / --bitrate 等。" : "Av1an parallel encoding supplies CRF automatically; remove --crf / --pass / --bitrate from custom arguments.",
                EncodePreflightFixKind.RemoveAv1anForbiddenArgs,
                isZh ? "移除冲突参数" : "Remove conflicting flags"));
        }
    }

    private static List<string> FindPanelOverrideOptions(string? arguments)
    {
        var found = new List<string>();
        if (string.IsNullOrWhiteSpace(arguments))
        {
            return found;
        }

        var tokens = CommandArgumentTokenizer.Tokenize(arguments);
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            var name = CommandArgumentTokenizer.TryParseInlineOption(token, out var inlineName, out _)
                ? inlineName
                : token;
            if (PanelOverrideOptions.Contains(name))
            {
                if (!found.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    found.Add(name);
                }

                if (!token.Contains('=') && CommandArgumentTokenizer.TryReadValue(tokens, i, out _))
                {
                    i++;
                }
            }
        }

        return found;
    }

    private static bool HasConflictingSdrColorArgs(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
        {
            return false;
        }

        var options = EncoderCliParameters.Read(arguments);
        foreach (var (name, value) in options)
        {
            if (ColorOptionNames.Contains(name) && SdrColorValues.Contains(value))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasAv1anForbiddenRateControlArgs(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
        {
            return false;
        }

        var options = EncoderCliParameters.Read(arguments);
        foreach (var (name, value) in options)
        {
            if (Av1anForbiddenRateControlOptions.Contains(name)
                || (string.Equals(name, "--rc", StringComparison.OrdinalIgnoreCase) && value != "0"))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryParseResolutionPair(string? text, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Trim().Split('x', 'X');
        return parts.Length == 2
            && int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out width)
            && int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out height)
            && width > 0
            && height > 0;
    }

    private static string? ResolveChroma(string? pixelFormat)
    {
        var value = pixelFormat?.ToLowerInvariant().Trim() ?? string.Empty;
        if (value.Length == 0 || value == "unknown") return null;
        if (value is "yv12" or "i420" or "nv12" or "nv21"
            || value.StartsWith("p010", StringComparison.Ordinal)
            || value.StartsWith("p012", StringComparison.Ordinal)
            || value.StartsWith("p016", StringComparison.Ordinal))
        {
            return "420";
        }

        if (value is "yv16" or "yuy2" or "uyvy" or "yuyv422" or "nv16"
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

    private static string FormatChromaDisplay(string chroma) => chroma switch
    {
        "420" => "4:2:0",
        "422" => "4:2:2",
        "444" => "4:4:4",
        "400" => "4:0:0",
        _ => chroma
    };

    private static string QuoteIfNeeded(string token) =>
        token.Any(char.IsWhiteSpace) && !(token.StartsWith('"') && token.EndsWith('"'))
            ? $"\"{token}\""
            : token;
}
