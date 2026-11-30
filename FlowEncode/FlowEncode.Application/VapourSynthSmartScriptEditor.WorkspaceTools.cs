using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace FlowEncode.Application;

public sealed record SmartScriptPipelineNode(
    string VariableName,
    int LineNumber,
    string Summary,
    bool IsOutputTarget);

public sealed record VapourSynthEncodePreflightReport(
    bool HasActiveSampling,
    bool HasActiveAbCompare,
    bool HasActiveManagedFrameInfo,
    bool HasManualDebugOverlay,
    int OutputCount,
    bool HasLikely16BitOutput,
    bool HasOddCropForSubsampled)
{
    public bool HasMultipleOutputs => OutputCount > 1 && !HasActiveAbCompare;
    public bool HasAutoFixableIssues => HasActiveSampling || HasActiveAbCompare || HasActiveManagedFrameInfo;
    public bool HasAdvisoryWarnings => HasManualDebugOverlay || HasMultipleOutputs || HasLikely16BitOutput || HasOddCropForSubsampled;
    public bool HasAnyIssue => HasAutoFixableIssues || HasAdvisoryWarnings;
}

public static partial class VapourSynthSmartScriptEditor
{
    private const string FrameInfoMarker = "# [FlowEncode FrameInfo]";

    private static readonly Regex FrameInfoSwitchRegex = new(
        $@"^[ \t]*(?<variable>[A-Za-z_]\w*)_enabled[ \t]*=[ \t]*(?<enabled>True|False)[ \t]+{Regex.Escape(FrameInfoMarker)}[ \t]*\r?$",
        RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex ManualDebugOverlayRegex = new(
        @"(?:\.FrameInfo\s*\(|\.(?:sub\.Subtitle|text\.(?:Text|ClipInfo|FrameNum|FrameProps))\s*\()",
        RegexOptions.Compiled);

    private static readonly Regex Promote16BitRegex = new(
        @"(?:\bdepth\s*\([^)]*,\s*16\b|\bbitdepth\s*\([^)]*\bbits\s*=\s*16\b|\bformat\s*=\s*(?:[A-Za-z_]\w*\.)?(?:YUV420P16|YUV422P16|YUV444P16|GRAY16|RGB48)\b)",
        RegexOptions.Compiled);

    private static readonly Regex DownConvertDepthRegex = new(
        @"(?:\bdepth\s*\([^)]*,\s*(?:8|10|12)\b|\bbitdepth\s*\([^)]*\bbits\s*=\s*(?:8|10|12)\b|\bformat\s*=\s*(?:[A-Za-z_]\w*\.)?(?:YUV420P8|YUV420P10|YUV420P12|YUV422P8|YUV422P10|YUV444P8|YUV444P10|GRAY8|GRAY10)\b)",
        RegexOptions.Compiled);

    private static readonly Regex NonSubsampledFormatRegex = new(
        @"\b(?:YUV444|RGB24|RGB27|RGB30|RGB48|RGBH|RGBS|GRAY8|GRAY9|GRAY10|GRAY12|GRAY14|GRAY16|GRAYH|GRAYS)\b",
        RegexOptions.Compiled);

    private static readonly Regex CropCallRegex = new(
        @"\.std\.Crop(?:Rel|Abs)?\s*\(",
        RegexOptions.Compiled);

    private static readonly Regex CropDimensionArgRegex = new(
        @"\b(?:left|right|top|bottom|width|height)\s*=\s*(?<val>\d+)\b",
        RegexOptions.Compiled);

    private static readonly Regex PureLiteralRhsRegex = new(
        @"^(?:[rRbBuUfF]{0,2}(?:""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*')|-?\d+(?:\.\d+)?|True|False|None|\[.*\]|\{.*\})$",
        RegexOptions.Compiled);

    private static readonly Regex CallChainSummaryRegex = new(
        @"(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*\(",
        RegexOptions.Compiled);

    public static bool IsFrameInfoEnabled(string script) =>
        FrameInfoSwitchRegex.Match(script ?? string.Empty).Groups["enabled"].Value == "True";

    public static SmartScriptEditResult ToggleFrameInfo(string script, IReadOnlyList<string>? comments = null)
    {
        script ??= string.Empty;
        var existing = FrameInfoSwitchRegex.Match(script);
        if (existing.Success)
        {
            var enabled = existing.Groups["enabled"];
            var value = enabled.Value == "True" ? "False" : "True";
            return new SmartScriptEditResult(
                script[..enabled.Index] + value + script[(enabled.Index + enabled.Length)..],
                script[..existing.Index].Count(static character => character == '\n') + 1,
                existing.Groups["variable"].Value, UpdatedInPlace: true, AddedImport: false);
        }

        var names = CollectBoundIdentifiers(SplitLines(script, out _));
        var frameinfo = "frameinfo";
        for (var suffix = 2; names.Contains(frameinfo) || names.Contains($"{frameinfo}_enabled"); suffix++)
        {
            frameinfo = $"frameinfo{suffix}";
        }

        var alias = "awf";
        for (var suffix = 2; names.Contains(alias); suffix++)
        {
            alias = $"awf{suffix}";
        }

        var target = ResolveOutputTarget(script);
        if (!target.FoundSetOutput || target.OutputIndex != 0)
        {
            var lines = SplitLines(script, out var newline);
            var insertAt = target.FoundSetOutput ? target.SetOutputLineIndex + 1 : lines.Count;
            var indent = target.FoundSetOutput ? SetOutputMethodRegex.Match(lines[target.SetOutputLineIndex]).Groups["indent"].Value : string.Empty;
            lines.Insert(insertAt, $"{indent}{target.VariableName}.set_output()");
            script = string.Join(newline, lines);
        }

        return ApplyMultiLineFilterTemplate(script, 0,
            [
                $"{frameinfo}_enabled = True  {FrameInfoMarker}",
                "{target} = {var}",
                $"if {frameinfo}_enabled:",
                $"    {{target}} = {{alias}}.FrameInfo({{var}}, title=\"{{var}}\")"
            ],
            importModule: "awsmfunc", importAlias: alias, derivedVariableName: frameinfo, comments: comments);
    }

    public static VapourSynthEncodePreflightReport AnalyzeEncodePreflight(string script)
    {
        script ??= string.Empty;
        var lines = SplitLines(script, out _);
        var hasSampling = IsSmartSamplingEnabled(script);
        var hasAbCompare = IsBeforeAfterCompareEnabled(script);
        var hasManagedFrameInfo = IsFrameInfoEnabled(script);

        var managedFrameInfoMatch = FrameInfoSwitchRegex.Match(script);
        var managedFrameInfoVar = managedFrameInfoMatch.Success ? managedFrameInfoMatch.Groups["variable"].Value : null;

        var hasManualOverlay = false;
        var outputIndices = new HashSet<int>();
        var isLikely16Bit = false;
        var hasNonSubsampled = false;
        var hasOddCrop = false;

        var inManagedFrameInfoIf = false;
        var managedIfIndent = 0;

        for (var i = 0; i < lines.Count; i++)
        {
            var rawLine = lines[i];
            var trimmedStart = rawLine.TrimStart();
            if (string.IsNullOrWhiteSpace(trimmedStart) || trimmedStart.StartsWith('#'))
            {
                continue;
            }

            var indent = rawLine.Length - trimmedStart.Length;
            if (inManagedFrameInfoIf && indent <= managedIfIndent)
            {
                inManagedFrameInfoIf = false;
            }

            if (managedFrameInfoVar is not null
                && Regex.IsMatch(trimmedStart, $@"^if[ \t]+{Regex.Escape(managedFrameInfoVar)}_enabled[ \t]*:"))
            {
                inManagedFrameInfoIf = true;
                managedIfIndent = indent;
                continue;
            }

            var endIdx = FindStatementEndLineIndex(lines, i);
            var combinedCode = string.Join(" ", lines.Skip(i).Take(endIdx - i + 1).Select(StripCommentsAndStrings));

            var setOutputMatch = SetOutputMethodRegex.Match(rawLine);
            if (setOutputMatch.Success)
            {
                outputIndices.Add(ParseSetOutputIndex(setOutputMatch.Groups["args"].Value));
            }

            if (!inManagedFrameInfoIf && ManualDebugOverlayRegex.IsMatch(combinedCode))
            {
                hasManualOverlay = true;
            }

            if (NonSubsampledFormatRegex.IsMatch(combinedCode))
            {
                hasNonSubsampled = true;
            }

            if (!hasNonSubsampled
                && !combinedCode.Contains("_fe_repair_alpha", StringComparison.Ordinal)
                && CropCallRegex.IsMatch(combinedCode))
            {
                foreach (Match argMatch in CropDimensionArgRegex.Matches(combinedCode))
                {
                    if (int.TryParse(argMatch.Groups["val"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var val)
                        && val % 2 != 0)
                    {
                        hasOddCrop = true;
                        break;
                    }
                }
            }

            var restoresInputFormat = Regex.IsMatch(combinedCode, @"\.format\.id\b");
            if (DownConvertDepthRegex.IsMatch(combinedCode))
            {
                isLikely16Bit = false;
            }
            else if (Promote16BitRegex.IsMatch(combinedCode) && !restoresInputFormat)
            {
                isLikely16Bit = true;
            }

            i = endIdx;
        }

        return new VapourSynthEncodePreflightReport(
            HasActiveSampling: hasSampling,
            HasActiveAbCompare: hasAbCompare,
            HasActiveManagedFrameInfo: hasManagedFrameInfo,
            HasManualDebugOverlay: hasManualOverlay,
            OutputCount: outputIndices.Count,
            HasLikely16BitOutput: isLikely16Bit,
            HasOddCropForSubsampled: hasOddCrop);
    }

    public static IReadOnlyList<SmartScriptPipelineNode> ExtractPipelineNodes(string script)
    {
        if (string.IsNullOrWhiteSpace(script))
        {
            return [];
        }

        var lines = SplitLines(script, out _);
        var outputTarget = ResolveOutputTarget(script, 0);
        var setOutputVars = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var outMatch = SetOutputMethodRegex.Match(line);
            if (outMatch.Success)
            {
                setOutputVars.Add(outMatch.Groups["var"].Value);
            }
        }

        var knownClips = new HashSet<string>(setOutputVars, StringComparer.Ordinal);
        var nodes = new List<SmartScriptPipelineNode>();

        for (var i = 0; i < lines.Count; i++)
        {
            var rawLine = lines[i];
            if (string.IsNullOrWhiteSpace(rawLine) || rawLine[0] is ' ' or '\t' or '#')
            {
                continue;
            }

            if (IsTopLevelImportStart(rawLine) || DefOrClassRegex.IsMatch(rawLine))
            {
                i = FindStatementEndLineIndex(lines, i);
                continue;
            }

            var match = AssignmentRegex.Match(rawLine);
            if (!match.Success)
            {
                continue;
            }

            var varName = match.Groups["var"].Value;
            var endIdx = FindStatementEndLineIndex(lines, i);

            if (NonClipVariableNames.Contains(varName)
                || varName.StartsWith('_')
                || varName.EndsWith("_enabled", StringComparison.Ordinal))
            {
                i = endIdx;
                continue;
            }

            var combined = string.Join(" ", lines.Skip(i).Take(endIdx - i + 1).Select(static l => StripInlineComment(l).Trim()));
            var eqIdx = combined.IndexOf('=');
            var rhs = eqIdx >= 0 ? combined[(eqIdx + 1)..].Trim() : string.Empty;
            var rhsCode = StripCommentsAndStrings(rhs).Trim();

            var isSetOutputVar = setOutputVars.Contains(varName);
            var hasCall = rhsCode.Contains('(', StringComparison.Ordinal);
            var refsKnownClip = knownClips.Any(clip => Regex.IsMatch(rhsCode, $@"\b{Regex.Escape(clip)}\b"));
            var isPureLiteral = PureLiteralRhsRegex.IsMatch(rhs);

            if (!isSetOutputVar && (isPureLiteral || (!hasCall && !refsKnownClip)))
            {
                i = endIdx;
                continue;
            }

            knownClips.Add(varName);
            var summarySource = rhs;

            // If this is a guarded block like "sample = src" followed by "if sample_enabled:", summarize the inner assignment.
            if (!hasCall && TryFindManagedGuardInnerRhs(lines, endIdx + 1, varName, out var innerRhs))
            {
                summarySource = innerRhs;
            }

            nodes.Add(new SmartScriptPipelineNode(
                varName,
                i + 1,
                SummarizePipelineRhs(summarySource),
                IsOutputTarget: false));

            i = endIdx;
        }

        if (nodes.Count > 0 && outputTarget.FoundSetOutput)
        {
            var outputLineNumber = outputTarget.SetOutputLineIndex + 1;
            var targetNodeIdx = nodes.FindLastIndex(n =>
                string.Equals(n.VariableName, outputTarget.VariableName, StringComparison.Ordinal)
                && n.LineNumber < outputLineNumber);
            if (targetNodeIdx >= 0)
            {
                nodes[targetNodeIdx] = nodes[targetNodeIdx] with { IsOutputTarget = true };
            }
        }
        else if (nodes.Count > 0)
        {
            nodes[^1] = nodes[^1] with { IsOutputTarget = true };
        }

        return nodes;
    }

    public static SmartScriptPipelineNode? FindPipelineNodeAtOrBeforeLine(string script, int cursorLineNumber)
    {
        var nodes = ExtractPipelineNodes(script);
        if (nodes.Count == 0)
        {
            return null;
        }

        var clampedLine = Math.Max(1, cursorLineNumber);
        for (var i = nodes.Count - 1; i >= 0; i--)
        {
            if (nodes[i].LineNumber <= clampedLine)
            {
                return nodes[i];
            }
        }

        return nodes[0];
    }

    public static string BuildTemporaryNodePreviewScript(string script, string variableName, int nodeLineNumber)
    {
        if (string.IsNullOrWhiteSpace(script) || string.IsNullOrWhiteSpace(variableName))
        {
            return script ?? string.Empty;
        }

        var lines = SplitLines(script, out var newline);
        if (lines.Count == 0)
        {
            return script;
        }

        var startIdx = Math.Clamp(nodeLineNumber - 1, 0, lines.Count - 1);
        var endIdx = FindStatementEndLineIndex(lines, startIdx);

        // Include an immediately following "if <var>_enabled:" guard block (Smart Sampling / Managed FrameInfo).
        var nextIdx = endIdx + 1;
        while (nextIdx < lines.Count && string.IsNullOrWhiteSpace(lines[nextIdx]))
        {
            nextIdx++;
        }

        if (nextIdx < lines.Count
            && Regex.IsMatch(lines[nextIdx], $@"^[ \t]*if[ \t]+{Regex.Escape(variableName)}_enabled[ \t]*:"))
        {
            var ifIndent = lines[nextIdx].Length - lines[nextIdx].TrimStart().Length;
            var blockEnd = nextIdx;
            for (var j = nextIdx + 1; j < lines.Count; j++)
            {
                if (string.IsNullOrWhiteSpace(lines[j]))
                {
                    continue;
                }

                var jIndent = lines[j].Length - lines[j].TrimStart().Length;
                if (jIndent > ifIndent)
                {
                    blockEnd = j;
                }
                else
                {
                    break;
                }
            }

            endIdx = blockEnd;
        }

        var kept = new List<string>(endIdx + 3);
        for (var i = 0; i <= endIdx && i < lines.Count; i++)
        {
            if (SetOutputMethodRegex.IsMatch(lines[i]))
            {
                var trimmedLine = lines[i].TrimStart();
                var indentText = lines[i][..(lines[i].Length - trimmedLine.Length)];
                kept.Add(indentText.Length > 0
                    ? $"{indentText}pass  # [FlowEncode Node Preview] {trimmedLine}"
                    : "# [FlowEncode Node Preview] " + lines[i]);
            }
            else
            {
                kept.Add(lines[i]);
            }
        }

        kept.Add($"{variableName}.set_output(0)");
        return string.Join(newline, kept);
    }

    private static bool IsPureLiteralRhs(string rhs)
    {
        var trimmed = StripInlineComment(rhs).Trim();
        return string.IsNullOrEmpty(trimmed) || PureLiteralRhsRegex.IsMatch(trimmed);
    }

    private static bool TryFindManagedGuardInnerRhs(List<string> lines, int startIdx, string varName, out string innerRhs)
    {
        innerRhs = string.Empty;
        var idx = startIdx;
        while (idx < lines.Count && string.IsNullOrWhiteSpace(lines[idx]))
        {
            idx++;
        }

        if (idx >= lines.Count
            || !Regex.IsMatch(lines[idx], $@"^[ \t]*if[ \t]+{Regex.Escape(varName)}_enabled[ \t]*:"))
        {
            return false;
        }

        var ifIndent = lines[idx].Length - lines[idx].TrimStart().Length;
        for (var j = idx + 1; j < lines.Count; j++)
        {
            if (string.IsNullOrWhiteSpace(lines[j]))
            {
                continue;
            }

            var jIndent = lines[j].Length - lines[j].TrimStart().Length;
            if (jIndent <= ifIndent)
            {
                break;
            }

            var assign = AssignmentRegex.Match(lines[j]);
            if (assign.Success && string.Equals(assign.Groups["var"].Value, varName, StringComparison.Ordinal))
            {
                innerRhs = StripInlineComment(assign.Groups["rhs"].Value).Trim();
                return !string.IsNullOrEmpty(innerRhs);
            }
        }

        return false;
    }

    private static string SummarizePipelineRhs(string rhs)
    {
        var trimmed = (rhs ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return string.Empty;
        }

        var matches = CallChainSummaryRegex.Matches(StripCommentsAndStrings(trimmed));
        if (matches.Count > 0)
        {
            var names = matches.Select(static m => m.Groups["name"].Value)
                .Where(n => !string.Equals(n, "Point", StringComparison.Ordinal) || matches.Count == 1)
                .Distinct(StringComparer.Ordinal)
                .Take(2)
                .ToArray();
            if (names.Length > 0)
            {
                return string.Join(".", names);
            }
        }

        return trimmed.Length <= 28 ? trimmed : trimmed[..25] + "...";
    }
}
