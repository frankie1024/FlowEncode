using System.Globalization;
using FlowEncode.Domain;

namespace FlowEncode.Application;

public sealed record VideoEncodePreflightInput(
    string SourcePath,
    EncodingProfile Profile,
    string RawAdditionalArguments,
    string RawUhdParameters,
    string? ScriptText = null,
    SourceVideoMetadataSnapshot? SourceMetadata = null);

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

    private static readonly HashSet<string> HdrFlagOnlyOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "--hdr10", "--hdr10-opt"
    };

    private static readonly HashSet<string> HdrValueOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "--master-display", "--mastering-display", "--max-cll", "--content-light", "--dhdr10-info"
    };

    private static readonly HashSet<string> PanelOverrideOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "--preset", "--tune", "--profile", "--crf", "--cq", "--qp", "--bitrate", "--tbr", "--pass", "--passes"
    };

    private static readonly HashSet<string> Av1anForbiddenRateControlOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "--crf", "--qp", "-q", "--cqp", "--bitrate", "--tbr", "--lossless", "--pass"
    };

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
            AppendVapourSynthScriptIssues(issues, input.ScriptText, isZh);
        }

        if (effectiveOptions.CheckColorAndHdr && input.SourceMetadata is not null)
        {
            AppendColorAndHdrIssues(
                issues,
                input.Profile,
                input.RawAdditionalArguments,
                input.RawUhdParameters,
                input.SourceMetadata,
                isZh);
        }

        if (effectiveOptions.CheckArgumentConflicts)
        {
            var overridden = FindPanelOverrideOptions(input.RawAdditionalArguments);
            if (overridden.Count > 0)
            {
                var joined = string.Join(" / ", overridden);
                issues.Add(new EncodePreflightIssue(
                    "args.panel-override",
                    EncodePreflightSeverity.Warning,
                    isZh ? $"自定义参数包含与面板重复的选项：{joined}" : $"Custom arguments duplicate UI controls: {joined}",
                    isZh ? "附加参数位于面板参数之后，可能导致面板对应设置被覆盖。" : "Custom arguments appear after UI options and may override the corresponding panel settings.",
                    EncodePreflightFixKind.RemoveOverriddenPanelArgs,
                    isZh ? "移除重复选项" : "Remove duplicates"));
            }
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
            AppendVapourSynthScriptIssues(issues, input.ScriptText, isZh);
        }

        if (effectiveOptions.CheckColorAndHdr && input.SourceMetadata is not null)
        {
            if (input.SourceMetadata.IsHdr && HasConflictingSdrColorArgs(input.VideoParameters))
            {
                issues.Add(new EncodePreflightIssue(
                    "color.hdr-bt709-conflict",
                    EncodePreflightSeverity.Warning,
                    isZh ? "视频参数包含与 HDR 片源冲突的 SDR 色彩标记" : "SDR color signaling conflicts with HDR source",
                    isZh ? "检测到 bt709 等 SDR 色彩参数；移除后将自动透传源视频的 HDR 色彩元数据。" : "Detected SDR color flags (e.g., bt709). Removing them allows automatic passthrough of source HDR metadata.",
                    EncodePreflightFixKind.RemoveConflictingColorArgs,
                    isZh ? "移除冲突标记" : "Remove SDR flags"));
            }

            if (!input.SourceMetadata.IsHdr && HasHdrLeftoverArgs(input.VideoParameters))
            {
                issues.Add(new EncodePreflightIssue(
                    "color.sdr-hdr-uhd-leftover",
                    EncodePreflightSeverity.Warning,
                    isZh ? "SDR 片源配置了 HDR 专用参数" : "HDR-specific parameters configured for SDR source",
                    isZh ? "当前片源为 SDR，但视频参数包含 HDR 专用选项（如 --hdr10-opt / --master-display），请确认是否沿用了 HDR 配置。" : "The source is SDR, but video parameters contain HDR-specific options (e.g., --hdr10-opt or --master-display).",
                    EncodePreflightFixKind.ClearHdrLeftoverArgs,
                    isZh ? "移除 HDR 参数" : "Remove HDR flags"));
            }
        }

        if (effectiveOptions.CheckArgumentConflicts
            && input.SourceMetadata is { Width: > 0, Height: > 0 }
            && TryParseResolutionPair(input.ProbeResolution, out var probeW, out var probeH)
            && (probeW > input.SourceMetadata.Width || probeH > input.SourceMetadata.Height))
        {
            issues.Add(new EncodePreflightIssue(
                "args.av1an-proberes-upscale",
                EncodePreflightSeverity.Warning,
                isZh ? $"探测分辨率（{probeW}×{probeH}）高于片源分辨率（{input.SourceMetadata.Width}×{input.SourceMetadata.Height}）" : $"Probe resolution ({probeW}x{probeH}) exceeds source ({input.SourceMetadata.Width}x{input.SourceMetadata.Height})",
                isZh ? "探测分辨率高于源分辨率会触发上采样，增加搜索耗时并影响质量评估准确性。" : "Probing above source resolution triggers upscaling, increasing search time and skewing quality evaluation.",
                EncodePreflightFixKind.ClearAutoProbeResolution,
                isZh ? "清空探测分辨率" : "Clear probe resolution"));
        }

        return issues.Count == 0 ? EncodePreflightReport.Empty : new EncodePreflightReport(issues);
    }

    public static bool HasAv1anForbiddenRateControlArgs(string? arguments)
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

    public static string RemoveHdrLeftoverArguments(string? arguments)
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
                if (HdrFlagOnlyOptions.Contains(inlineName) || HdrValueOptions.Contains(inlineName))
                {
                    continue;
                }

                kept.Add(QuoteIfNeeded(token));
                continue;
            }

            if (HdrFlagOnlyOptions.Contains(token))
            {
                continue;
            }

            if (HdrValueOptions.Contains(token))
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
        bool isZh)
    {
        var report = VapourSynthSmartScriptEditor.AnalyzeEncodePreflight(scriptText);
        if (report.HasAutoFixableIssues)
        {
            var activeNames = new List<string>(3);
            if (report.HasActiveSampling) activeNames.Add(isZh ? "样片取样" : "Clip Sampling");
            if (report.HasActiveAbCompare) activeNames.Add(isZh ? "A/B 对比" : "A/B Compare");
            if (report.HasActiveManagedFrameInfo) activeNames.Add("FrameInfo");

            issues.Add(new EncodePreflightIssue(
                "vs.managed-debug-switches",
                EncodePreflightSeverity.HighRisk,
                isZh ? $"VS 脚本启用了调试开关：{string.Join("、", activeNames)}" : $"VS script has active debug switches: {string.Join(", ", activeNames)}",
                isZh ? "当前脚本处于调试输出状态，直接压制将仅输出抽样片段或烧录帧信息。" : "The script is in a debug output state; encoding now will output sampled segments or burn frame info into the video.",
                EncodePreflightFixKind.DisableVsDebugSwitches,
                isZh ? "关闭调试开关" : "Disable switches"));
        }

        if (report.HasUnguardedVsviewImport)
        {
            issues.Add(new EncodePreflightIssue(
                "vs.unguarded-vsview-import",
                EncodePreflightSeverity.HighRisk,
                isZh ? "VS 脚本在顶层直接导入了 vsview" : "VS script imports vsview unconditionally at top level",
                isZh ? "仅 VSScope 等支持 vsview 的预览环境提供兼容层；若本地环境未安装 vsview，vspipe 压制将报错。建议使用 try/except ImportError 包裹，或改用原生 clip.set_output()。"
                     : "Only preview hosts such as VSScope provide a vsview shim; vspipe encoding fails if vsview is not installed locally. Wrap the import in try/except ImportError or use clip.set_output()."));
        }

        if (report.HasManualDebugOverlay)
        {
            issues.Add(new EncodePreflightIssue(
                "vs.manual-debug-overlay",
                EncodePreflightSeverity.Warning,
                isZh ? "VS 脚本包含帧信息或文本叠加滤镜（FrameInfo / text.*）" : "VS script contains frame info or text overlay filters (FrameInfo / text.*)",
                isZh ? "正式压制前请确认是否需要保留该叠加输出。" : "Confirm whether this overlay is intended for the final encode."));
        }

        if (report.HasMultipleOutputs)
        {
            issues.Add(new EncodePreflightIssue(
                "vs.multiple-outputs",
                EncodePreflightSeverity.Warning,
                isZh ? $"VS 脚本定义了 {report.OutputCount} 个 set_output 输出节点" : $"VS script defines {report.OutputCount} set_output nodes",
                isZh ? "编码管线默认读取索引 0 的输出节点，请确认目标输出已绑定至索引 0。" : "The encoding pipeline reads output index 0 by default; verify the target clip is bound to index 0."));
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

        if (isHdr && profile.Kind is EncoderKind.X265 or EncoderKind.X264)
        {
            var effectiveDepth = ResolveEffectiveBitDepth(profile, source.BitDepth);
            if (effectiveDepth == 8)
            {
                var options = EncoderCliParameters.Read(
                    rawAdditionalArguments,
                    profile.Kind == EncoderKind.X265 ? rawUhdParameters : null);
                var hasExplicitDepthFlag = options.ContainsKey("--output-depth")
                    || (profile.Kind == EncoderKind.X265 && options.ContainsKey("-D"));
                var canAutoSwitchX265 = profile.Kind == EncoderKind.X265
                    && profileName == "main"
                    && !hasExplicitDepthFlag
                    && !options.ContainsKey("--profile");

                issues.Add(new EncodePreflightIssue(
                    "color.hdr-8bit-profile",
                    EncodePreflightSeverity.HighRisk,
                    isZh ? $"HDR 片源（{source.HdrLabel}）当前输出位深为 8-bit" : $"HDR source ({source.HdrLabel}) is configured for 8-bit output",
                    isZh ? "HDR 内容采用 8-bit 编码易产生色彩断层，建议使用 10-bit 编码（如 x265 main10）。"
                         : "Encoding HDR content at 8-bit introduces severe color banding. Use a 10-bit profile (e.g., x265 main10).",
                    canAutoSwitchX265 ? EncodePreflightFixKind.SwitchX265ToMain10 : EncodePreflightFixKind.None,
                    canAutoSwitchX265 ? (isZh ? "切换为 main10" : "Switch to main10") : null));
            }
        }

        if (isHdr && (HasConflictingSdrColorArgs(rawAdditionalArguments) || HasConflictingSdrColorArgs(rawUhdParameters)))
        {
            issues.Add(new EncodePreflightIssue(
                "color.hdr-bt709-conflict",
                EncodePreflightSeverity.Warning,
                isZh ? "自定义参数包含与 HDR 片源冲突的 SDR 色彩标记" : "SDR color signaling conflicts with HDR source",
                isZh ? "检测到 bt709 等 SDR 色彩标记；移除后将自动透传源视频的 HDR 色彩元数据。"
                     : "Detected SDR color flags (e.g., bt709). Removing them allows automatic passthrough of source HDR metadata.",
                EncodePreflightFixKind.RemoveConflictingColorArgs,
                isZh ? "移除冲突标记" : "Remove SDR flags"));
        }

        if (!isHdr && (HasHdrLeftoverArgs(rawAdditionalArguments) || (profile.Kind == EncoderKind.X265 && HasHdrLeftoverArgs(rawUhdParameters))))
        {
            issues.Add(new EncodePreflightIssue(
                "color.sdr-hdr-uhd-leftover",
                EncodePreflightSeverity.Warning,
                isZh ? "SDR 片源配置了 HDR 专用参数" : "HDR-specific parameters configured for SDR source",
                isZh ? "当前片源为 SDR，但配置包含 HDR 专用选项（如 --hdr10-opt / --master-display），请确认是否沿用了 HDR 模板。"
                     : "The source is SDR, but parameters contain HDR-specific options (e.g., --hdr10-opt or --master-display). Verify no HDR template flags remain.",
                EncodePreflightFixKind.ClearHdrLeftoverArgs,
                isZh ? "移除 HDR 参数" : "Remove HDR flags"));
        }
    }

    private static int? ResolveEffectiveBitDepth(EncodingProfile profile, int sourceBitDepth)
    {
        try
        {
            var options = EncoderCliParameters.Read(
                profile.AdditionalArguments,
                profile.Kind == EncoderKind.X265 ? profile.UhdParameters : null);
            if (profile.Kind == EncoderKind.X265
                && options.TryGetValue("-D", out var shortDepth)
                && int.TryParse(shortDepth, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedShort))
            {
                return parsedShort;
            }

            return EncoderCliParameters.ResolveOutputDepth(profile, sourceBitDepth > 0 ? sourceBitDepth : null);
        }
        catch (ArgumentException)
        {
            return null;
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

    private static bool HasHdrLeftoverArgs(string? arguments)
    {
        if (string.IsNullOrWhiteSpace(arguments))
        {
            return false;
        }

        var options = EncoderCliParameters.Read(arguments);
        foreach (var name in options.Keys)
        {
            if (HdrFlagOnlyOptions.Contains(name) || HdrValueOptions.Contains(name))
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

    private static string QuoteIfNeeded(string token) =>
        token.Any(char.IsWhiteSpace) && !(token.StartsWith('"') && token.EndsWith('"'))
            ? $"\"{token}\""
            : token;
}
