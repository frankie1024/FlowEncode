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

public sealed record TemporaryNodeCompareScriptResult(
    string Script,
    string BeforeVariableName,
    string AfterVariableName,
    int TargetLineNumber);

public sealed record VapourSynthEncodePreflightReport(
    bool HasActiveSampling,
    bool HasActiveAbCompare,
    bool HasActiveManagedFrameInfo,
    bool HasManualDebugOverlay,
    int OutputCount,
    bool HasUnguardedVsviewImport = false)
{
    public bool HasMultipleOutputs => OutputCount > 1 && !HasActiveAbCompare;
    public bool HasAutoFixableIssues => HasActiveSampling || HasActiveAbCompare || HasActiveManagedFrameInfo;
    public bool HasAdvisoryWarnings => HasManualDebugOverlay || HasMultipleOutputs || HasUnguardedVsviewImport;
    public bool HasAnyIssue => HasAutoFixableIssues || HasAdvisoryWarnings;
}

public static partial class VapourSynthSmartScriptEditor
{
    private const string FrameInfoMarker = "# [FlowEncode FrameInfo]";

    private static readonly Regex FrameInfoSwitchRegex = new(
        $@"^[ \t]*(?<variable>[A-Za-z_]\w*)_enabled[ \t]*=[ \t]*(?<enabled>True|False)[ \t]+{Regex.Escape(FrameInfoMarker)}[ \t]*\r?$",
        RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex ManualDebugOverlayRegex = new(
        @"(?:(?<!\bdef[ \t]+)\b(?:FrameInfo|frame_info)\s*\(|\.(?:text\.(?:Text|ClipInfo|FrameNum|FrameProps))\s*\()",
        RegexOptions.Compiled);

    private static readonly Regex PureLiteralRhsRegex = new(
        @"^(?:[rRbBuUfF]{0,2}(?:""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*')|-?\d+(?:\.\d+)?|True|False|None|\[.*\]|\{.*\})$",
        RegexOptions.Compiled);

    private static readonly Regex PipelineIdentifierRegex = new(@"\b[A-Za-z_]\w*\b", RegexOptions.Compiled);

    private static readonly Regex CallChainSummaryRegex = new(
        @"(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*\(",
        RegexOptions.Compiled);

    private static readonly Regex PreviewGuardIfRegex = new(
        @"^if\b.*\bis_preview\s*\(\s*\)\s*:",
        RegexOptions.Compiled);

    private static readonly Regex TryHeaderRegex = new(
        @"^try\s*:",
        RegexOptions.Compiled);

    private static readonly Regex VsviewImportRegex = new(
        @"^(?:import\s+vsview\b|from\s+vsview(?:\.[A-Za-z_]\w*)*\s+import\b)",
        RegexOptions.Compiled);

    private static readonly Regex HelperSetOutputRegex = new(
        @"^(?:vsview(?:\.api)?\.)?set_output\s*\((?<args>.*)\)\s*$",
        RegexOptions.Compiled);

    private static readonly Regex ExplicitIndexArgRegex = new(
        @"\bindex\s*=\s*(?<idx>\d+)\b",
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
        var hasUnguardedVsviewImport = false;

        var inManagedFrameInfoIf = false;
        var managedIfIndent = 0;
        var inPreviewGuardIf = false;
        var previewGuardIndent = 0;
        var tryBlockIndents = new Stack<int>();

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

            if (inPreviewGuardIf && indent <= previewGuardIndent)
            {
                inPreviewGuardIf = false;
            }

            while (tryBlockIndents.Count > 0 && indent <= tryBlockIndents.Peek())
            {
                tryBlockIndents.Pop();
            }

            if (TryHeaderRegex.IsMatch(trimmedStart))
            {
                tryBlockIndents.Push(indent);
                continue;
            }

            if (PreviewGuardIfRegex.IsMatch(trimmedStart))
            {
                inPreviewGuardIf = true;
                previewGuardIndent = indent;
                continue;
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
            var combinedTrimmed = combinedCode.Trim();

            if (!inPreviewGuardIf && tryBlockIndents.Count == 0 && VsviewImportRegex.IsMatch(combinedTrimmed))
            {
                hasUnguardedVsviewImport = true;
            }

            if (!inPreviewGuardIf)
            {
                var helperSetOutputMatch = HelperSetOutputRegex.Match(combinedTrimmed);
                if (helperSetOutputMatch.Success)
                {
                    var helperIdx = ParseHelperSetOutputIndex(helperSetOutputMatch.Groups["args"].Value, outputIndices);
                    outputIndices.Add(helperIdx);
                }
                else
                {
                    var setOutputMatch = SetOutputMethodRegex.Match(rawLine);
                    if (setOutputMatch.Success)
                    {
                        outputIndices.Add(ParseSetOutputIndex(setOutputMatch.Groups["args"].Value));
                    }
                }
            }

            if (!inManagedFrameInfoIf && ManualDebugOverlayRegex.IsMatch(combinedCode))
            {
                hasManualOverlay = true;
            }

            i = endIdx;
        }

        return new VapourSynthEncodePreflightReport(
            HasActiveSampling: hasSampling,
            HasActiveAbCompare: hasAbCompare,
            HasActiveManagedFrameInfo: hasManagedFrameInfo,
            HasManualDebugOverlay: hasManualOverlay,
            OutputCount: outputIndices.Count,
            HasUnguardedVsviewImport: hasUnguardedVsviewImport);
    }

    private static int ParseHelperSetOutputIndex(string argsText, IReadOnlySet<int> existingIndices)
    {
        var explicitMatch = ExplicitIndexArgRegex.Match(argsText);
        if (explicitMatch.Success
            && int.TryParse(explicitMatch.Groups["idx"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var explicitIdx))
        {
            return explicitIdx;
        }

        // Check if the 2nd positional argument is an integer literal, e.g. set_output(clip, 1).
        var parts = argsText.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length >= 2
            && !parts[1].Contains('=', StringComparison.Ordinal)
            && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var positionalIdx))
        {
            return positionalIdx;
        }

        return existingIndices.Count == 0 ? 0 : existingIndices.Max() + 1;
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
            var refsKnownClip = PipelineIdentifierRegex.Matches(rhsCode).Any(match => knownClips.Contains(match.Value));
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
        var endIdx = ExtendNodeEndForManagedGuard(lines, FindStatementEndLineIndex(lines, startIdx), variableName);

        var kept = new List<string>(endIdx + 3);
        for (var i = 0; i <= endIdx && i < lines.Count; i++)
        {
            kept.Add(CommentOutSetOutputLine(lines[i], "[FlowEncode Node Preview]"));
        }

        kept.Add($"{variableName}.set_output(0)");
        return string.Join(newline, kept);
    }

    public static TemporaryNodeCompareScriptResult? BuildTemporaryNodeCompareScript(
        string script,
        string variableName,
        int nodeLineNumber)
    {
        if (string.IsNullOrWhiteSpace(script) || string.IsNullOrWhiteSpace(variableName))
        {
            return null;
        }

        var rawLines = SplitLines(script, out var newline);
        if (rawLines.Count == 0)
        {
            return null;
        }

        // Strip any existing managed A/B compare lines while preserving the target node line mapping.
        var originalStartIdx = Math.Clamp(nodeLineNumber - 1, 0, rawLines.Count - 1);
        var lines = new List<string>(rawLines.Count);
        var removedBeforeTarget = 0;
        for (var i = 0; i < rawLines.Count; i++)
        {
            var rawLine = rawLines[i];
            if (rawLine.Contains(AbCompareMarker, StringComparison.Ordinal))
            {
                if (i < originalStartIdx)
                {
                    removedBeforeTarget++;
                }
                continue;
            }

            var trimmedStart = rawLine.TrimStart();
            if (trimmedStart.StartsWith(AbCompareSavedPrefix, StringComparison.Ordinal))
            {
                var leading = rawLine[..(rawLine.Length - trimmedStart.Length)];
                lines.Add(leading + trimmedStart[AbCompareSavedPrefix.Length..]);
                continue;
            }

            lines.Add(rawLine);
        }

        if (lines.Count == 0)
        {
            return null;
        }

        var startIdx = Math.Clamp(originalStartIdx - removedBeforeTarget, 0, lines.Count - 1);
        var targetMatch = AssignmentRegex.Match(lines[startIdx]);
        if (!targetMatch.Success
            || targetMatch.Groups["indent"].Value.Length != 0
            || !string.Equals(targetMatch.Groups["var"].Value, variableName, StringComparison.Ordinal))
        {
            var fallbackIdx = -1;
            var bestDistance = int.MaxValue;
            for (var i = 0; i < lines.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]) || lines[i][0] is ' ' or '\t' or '#')
                {
                    continue;
                }

                if (IsTopLevelImportStart(lines[i]) || DefOrClassRegex.IsMatch(lines[i]))
                {
                    i = FindStatementEndLineIndex(lines, i);
                    continue;
                }

                var m = AssignmentRegex.Match(lines[i]);
                if (m.Success
                    && m.Groups["indent"].Value.Length == 0
                    && string.Equals(m.Groups["var"].Value, variableName, StringComparison.Ordinal))
                {
                    var distance = Math.Abs(i - startIdx);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        fallbackIdx = i;
                    }
                }

                i = FindStatementEndLineIndex(lines, i);
            }

            if (fallbackIdx < 0)
            {
                return null;
            }

            startIdx = fallbackIdx;
            targetMatch = AssignmentRegex.Match(lines[startIdx]);
        }

        var afterVar = targetMatch.Groups["var"].Value;
        var earlierVars = new List<string>();
        for (var i = 0; i < startIdx; i++)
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

            var prevEndIdx = FindStatementEndLineIndex(lines, i);
            var m = AssignmentRegex.Match(rawLine);
            if (m.Success && m.Groups["indent"].Value.Length == 0)
            {
                var prevVar = m.Groups["var"].Value;
                if (!NonClipVariableNames.Contains(prevVar)
                    && !prevVar.StartsWith('_')
                    && !prevVar.EndsWith("_enabled", StringComparison.Ordinal))
                {
                    var prevCombined = string.Join(" ", lines.Skip(i).Take(prevEndIdx - i + 1).Select(static l => StripInlineComment(l).Trim()));
                    var prevEqIdx = prevCombined.IndexOf('=');
                    var prevRhs = prevEqIdx >= 0 ? prevCombined[(prevEqIdx + 1)..].Trim() : string.Empty;
                    if (!IsPureLiteralRhs(prevRhs))
                    {
                        earlierVars.Add(prevVar);
                    }
                }
            }

            i = prevEndIdx;
        }

        if (earlierVars.Count == 0)
        {
            return null;
        }

        var stmtEndIdx = FindStatementEndLineIndex(lines, startIdx);
        var blockEndIdx = ExtendNodeEndForManagedGuard(lines, stmtEndIdx, afterVar);
        var targetCombined = string.Join(" ", lines.Skip(startIdx).Take(stmtEndIdx - startIdx + 1).Select(StripCommentsAndStrings));
        var targetEqIdx = targetCombined.IndexOf('=');
        var rhsCode = targetEqIdx >= 0 ? targetCombined[(targetEqIdx + 1)..] : targetMatch.Groups["rhs"].Value;

        string beforeVar;
        if (earlierVars.Contains(afterVar, StringComparer.Ordinal))
        {
            beforeVar = afterVar;
        }
        else
        {
            beforeVar = earlierVars
                .LastOrDefault(v => Regex.IsMatch(rhsCode, $@"\b{Regex.Escape(v)}\b"))
                ?? earlierVars[^1];
        }

        var kept = new List<string>(blockEndIdx + 8);
        for (var i = 0; i < startIdx; i++)
        {
            kept.Add(CommentOutSetOutputLine(lines[i], "[FlowEncode Node Compare]"));
        }

        kept.Add($"_fe_before = {beforeVar}");
        for (var i = startIdx; i <= blockEndIdx && i < lines.Count; i++)
        {
            kept.Add(CommentOutSetOutputLine(lines[i], "[FlowEncode Node Compare]"));
        }

        kept.Add($"_fe_after = {afterVar}");

        var isSameName = string.Equals(beforeVar, afterVar, StringComparison.Ordinal);
        var beforeLabel = isSameName ? "Before" : $"Before ({beforeVar})";
        var afterLabel = isSameName ? "After" : $"After ({afterVar})";
        kept.Add($"__flowencode_output_names__ = {{0: \"{beforeLabel}\", 1: \"{afterLabel}\"}}");
        kept.Add("_fe_before.set_output(0)");
        kept.Add("_fe_after.set_output(1)");

        return new TemporaryNodeCompareScriptResult(
            string.Join(newline, kept),
            beforeVar,
            afterVar,
            startIdx + 1);
    }

    private static int ExtendNodeEndForManagedGuard(List<string> lines, int endIdx, string variableName)
    {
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

            return blockEnd;
        }

        return endIdx;
    }

    private static string CommentOutSetOutputLine(string line, string tag)
    {
        if (!SetOutputMethodRegex.IsMatch(line))
        {
            return line;
        }

        var trimmedLine = line.TrimStart();
        var indentText = line[..(line.Length - trimmedLine.Length)];
        return indentText.Length > 0
            ? $"{indentText}pass  # {tag} {trimmedLine}"
            : $"# {tag} {line}";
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
