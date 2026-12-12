using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FlowEncode.Application;

public sealed record SmartScriptOutputTarget(
    string VariableName,
    int SetOutputLineIndex,
    int OutputIndex,
    bool FoundSetOutput);

public sealed record SmartScriptEditResult(
    string UpdatedScript,
    int TargetLineNumber,
    string ResolvedVariableName,
    bool UpdatedInPlace,
    bool AddedImport);

public static partial class VapourSynthSmartScriptEditor
{
    private static readonly Regex SetOutputMethodRegex = new(
        @"^(?<indent>[ \t]*)(?<var>[A-Za-z_][A-Za-z0-9_]*)\.set_output\s*\((?<args>[^)]*)\)",
        RegexOptions.Compiled);

    private static readonly Regex AssignmentRegex = new(
        @"^(?<indent>[ \t]*)(?<var>[A-Za-z_][A-Za-z0-9_]*)\s*=\s*(?<rhs>.+)$",
        RegexOptions.Compiled);

    private static readonly Regex ImportModuleAliasRegex = new(
        @"^[ \t]*import\s+(?<mod>[A-Za-z_][A-Za-z0-9_\.]*)(?:\s+as\s+(?<alias>[A-Za-z_][A-Za-z0-9_]*))?\s*(?:#.*)?$",
        RegexOptions.Compiled);

    private static readonly Regex FromImportRegex = new(
        @"^[ \t]*from\s+(?<mod>[A-Za-z_][A-Za-z0-9_\.]*)\s+import\s+(?<names>.+?)\s*(?:#.*)?$",
        RegexOptions.Compiled);

    private const string SmartSamplingMarker = "# [FlowEncode Smart Sampling]";
    private static readonly Regex SmartSamplingSwitchRegex = new(
        $@"^[ \t]*(?<variable>[A-Za-z_]\w*)_enabled[ \t]*=[ \t]*(?<enabled>True|False)[ \t]+{Regex.Escape(SmartSamplingMarker)}[ \t]*\r?$",
        RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex GeneratedVideoSourcePathRegex = new(
        """
        ^
        (?:
            file [ \t]* = [ \t]* (?<literal>[rR]"[^"\r\n]+"|"(?:[^"\\\r\n]|\\.)+") [ \t]* \r?\n
            \w+ [ \t]* = [ \t]* (?:_flowencode_load_video|core\.(?:lsmas\.LWLibavSource|ffms2\.Source))\( [ \t]* file [ \t]* \)
            |
            \w+ [ \t]* = [ \t]* core\.(?:lsmas\.LWLibavSource|ffms2\.Source)\( [ \t]* (?<literal>[rR]"[^"\r\n]+"|"(?:[^"\\\r\n]|\\.)+") [ \t]* (?:,[^)\r\n]*)? \)
            |
            \w+ [ \t]* = [ \t]* \w+\.(?:BestSource|LSMAS|FFMS2)\(\)\.source\( [ \t]* (?<literal>[rR]"[^"\r\n]+"|"(?:[^"\\\r\n]|\\.)+") (?:,[^)\r\n]*)? \)
        )
        [ \t]* \r?$
        """,
        RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.IgnorePatternWhitespace);

    private static readonly HashSet<string> VideoSourceExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mkv", ".mp4", ".mov", ".m4v", ".webm", ".avi", ".flv", ".y4m",
        ".m2ts", ".mts", ".ts", ".vob", ".mpg", ".mpeg", ".m2v", ".mpv", ".vc1",
        ".avc", ".h264", ".264", ".hevc", ".h265", ".265", ".ivf", ".obu"
    };

    private static readonly HashSet<string> NonClipVariableNames = new(StringComparer.Ordinal)
    {
        "core", "vs", "os", "sys", "math", "Path", "path"
    };

    private static readonly HashSet<string> PythonKeywords = new(StringComparer.Ordinal)
    {
        "False", "None", "True", "and", "as", "assert", "async", "await",
        "break", "class", "continue", "def", "del", "elif", "else", "except",
        "finally", "for", "from", "global", "if", "import", "in", "is",
        "lambda", "nonlocal", "not", "or", "pass", "raise", "return", "try",
        "while", "with", "yield"
    };

    private static readonly Regex DefOrClassRegex = new(
        @"^[ \t]*(?:async[ \t]+)?(?:def|class)[ \t]+(?<name>[A-Za-z_][A-Za-z0-9_]*)\b",
        RegexOptions.Compiled);

    private static readonly Regex BoundAssignmentTargetsRegex = new(
        @"^[ \t]*(?<targets>[A-Za-z_][A-Za-z0-9_]*(?:[ \t]*,[ \t]*[A-Za-z_][A-Za-z0-9_]*)*)[ \t]*(?::[^=]+)?=(?!=)",
        RegexOptions.Compiled);

    private static readonly Regex IdentifierRegex = new(
        @"[A-Za-z_][A-Za-z0-9_]*",
        RegexOptions.Compiled);

    public static SmartScriptOutputTarget ResolveOutputTarget(string script, int outputIndex = 0)
    {
        var lines = SplitLines(script ?? string.Empty, out _);
        SmartScriptOutputTarget? matched = null;
        SmartScriptOutputTarget? firstAnyOutput = null;

        for (var i = 0; i < lines.Count; i++)
        {
            var match = SetOutputMethodRegex.Match(lines[i]);
            if (!match.Success)
            {
                continue;
            }

            var varName = match.Groups["var"].Value;
            var parsedIndex = ParseSetOutputIndex(match.Groups["args"].Value);
            var candidate = new SmartScriptOutputTarget(varName, i, parsedIndex, FoundSetOutput: true);
            firstAnyOutput ??= candidate;
            if (parsedIndex == outputIndex)
            {
                matched = candidate;
            }
        }

        if (matched is not null)
        {
            return matched;
        }

        if (firstAnyOutput is not null && outputIndex == 0)
        {
            return firstAnyOutput;
        }

        // Fall back to the last top-level clip-like assignment before the end of the script.
        string? lastAssignedVar = null;
        for (var i = 0; i < lines.Count; i++)
        {
            var assign = AssignmentRegex.Match(lines[i]);
            if (assign.Success
                && assign.Groups["indent"].Value.Length == 0
                && !NonClipVariableNames.Contains(assign.Groups["var"].Value))
            {
                lastAssignedVar = assign.Groups["var"].Value;
            }
        }

        return new SmartScriptOutputTarget(
            lastAssignedVar ?? (outputIndex == 0 ? "clip" : $"clip_{outputIndex}"),
            lines.Count,
            outputIndex,
            FoundSetOutput: false);
    }

    public static SmartScriptEditResult ApplyCrop(
        string script,
        int outputIndex,
        bool isAbsolute,
        int left,
        int top,
        int widthOrRight,
        int heightOrBottom)
    {
        var lines = SplitLines(script ?? string.Empty, out var newline);
        var addedImport = EnsureVapourSynthRuntime(lines, needsCore: true, needsVs: false, out _);
        var target = ResolveOutputTarget(string.Join(newline, lines), outputIndex);
        var varName = target.VariableName;

        // Update existing crop statement for this same variable in place if present before set_output.
        var existingCropRegex = new Regex(
            $@"^(?<indent>[ \t]*){Regex.Escape(varName)}\s*=\s*(?:core\.std\.Crop(?:Rel|Abs)?|(?<recv>[A-Za-z_][A-Za-z0-9_]*)\.std\.Crop(?:Rel|Abs)?)\s*\(",
            RegexOptions.Compiled);

        var searchLimit = Math.Min(target.SetOutputLineIndex, lines.Count);
        for (var i = searchLimit - 1; i >= 0; i--)
        {
            var m = existingCropRegex.Match(lines[i]);
            if (m.Success)
            {
                var endIdx = FindStatementEndLineIndex(lines, i);
                var existingStatement = string.Join(" ", lines.Skip(i).Take(endIdx - i + 1));
                var inputClip = m.Groups["recv"].Success
                    ? m.Groups["recv"].Value
                    : ExtractCropInputClip(existingStatement, varName);
                var updatedStatement = BuildCropStatement(varName, inputClip, isAbsolute, left, top, widthOrRight, heightOrBottom);
                lines[i] = m.Groups["indent"].Value + updatedStatement;
                if (endIdx > i)
                {
                    lines.RemoveRange(i + 1, endIdx - i);
                }

                return new SmartScriptEditResult(
                    string.Join(newline, lines),
                    i + 1,
                    varName,
                    UpdatedInPlace: true,
                    AddedImport: addedImport);
            }
        }

        addedImport |= EnsureBaseClipIfMissing(lines, ref target, out var appendOutputAfterInsert);
        var oldVar = target.VariableName;
        var boundNames = CollectBoundIdentifiers(lines, oldVar);
        var targetVar = ResolveUniqueVariableName("cropped", boundNames);
        var statement = BuildCropStatement(targetVar, oldVar, isAbsolute, left, top, widthOrRight, heightOrBottom);
        var insertAt = InsertBeforeOutput(lines, target.SetOutputLineIndex, [statement]);
        FinalizeOutputLine(lines, target, insertAt, 1, oldVar, targetVar, appendOutputAfterInsert);

        return new SmartScriptEditResult(
            string.Join(newline, lines),
            insertAt + 1,
            targetVar,
            UpdatedInPlace: false,
            AddedImport: addedImport);
    }

    public static SmartScriptEditResult ApplyAlignment(
        string script,
        int outputIndex,
        int frameOffset,
        double subpixelOffsetX,
        double subpixelOffsetY)
    {
        var lines = SplitLines(script ?? string.Empty, out var newline);
        var target = ResolveOutputTarget(script ?? string.Empty, outputIndex);
        var hasSubpixel = Math.Abs(subpixelOffsetX) >= 0.0005 || Math.Abs(subpixelOffsetY) >= 0.0005;
        if (frameOffset == 0 && !hasSubpixel)
        {
            return new SmartScriptEditResult(script ?? string.Empty, Math.Max(1, target.SetOutputLineIndex), target.VariableName, false, false);
        }

        var addedImport = EnsureBaseClipIfMissing(lines, ref target, out var appendOutputAfterInsert);
        var oldVar = target.VariableName;
        var boundNames = CollectBoundIdentifiers(lines, oldVar);
        var targetVar = ResolveUniqueVariableName("aligned", boundNames);

        var statements = new List<string>();
        var currentVar = oldVar;
        if (frameOffset > 0)
        {
            statements.Add($"{targetVar} = {currentVar}[{frameOffset}:]");
            currentVar = targetVar;
        }
        else if (frameOffset < 0)
        {
            statements.Add($"{targetVar} = {currentVar}[0] * {-frameOffset} + {currentVar}");
            currentVar = targetVar;
        }

        if (hasSubpixel)
        {
            statements.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"{targetVar} = {currentVar}.resize.Spline36(src_left={subpixelOffsetX:0.###}, src_top={subpixelOffsetY:0.###})"));
        }

        var insertAt = InsertBeforeOutput(lines, target.SetOutputLineIndex, statements);
        FinalizeOutputLine(lines, target, insertAt, statements.Count, oldVar, targetVar, appendOutputAfterInsert);

        return new SmartScriptEditResult(
            string.Join(newline, lines),
            insertAt + 1,
            targetVar,
            UpdatedInPlace: false,
            AddedImport: addedImport);
    }

    public static SmartScriptEditResult ApplyReplaceRanges(
        string script,
        int outputIndex,
        IReadOnlyList<PreviewSceneRange> ranges,
        string filteredVariable = "flt")
    {
        var lines = SplitLines(script ?? string.Empty, out var newline);
        var addedImport = EnsureFromImportSymbol(lines, "vstools", "replace_ranges", out var resolvedFunc);
        var target = ResolveOutputTarget(string.Join(newline, lines), outputIndex);
        addedImport |= EnsureBaseClipIfMissing(lines, ref target, out var appendOutputAfterInsert);
        var oldVar = target.VariableName;
        var boundNames = CollectBoundIdentifiers(lines, oldVar, resolvedFunc, filteredVariable);
        var targetVar = ranges.Count > 0 ? ResolveUniqueVariableName("replaced", boundNames) : oldVar;

        var statements = new List<string>(2);
        if (!IsVariableDefinedBefore(lines, filteredVariable, target.SetOutputLineIndex))
        {
            statements.Add($"{filteredVariable} = {oldVar}  # 在此替换为目标滤镜处理后的画面");
        }

        var formatted = PreviewSceningFormatter.FormatReplaceRanges(ranges, oldVar, filteredVariable, targetVar);
        if (!string.Equals(resolvedFunc, "replace_ranges", StringComparison.Ordinal))
        {
            formatted = formatted.Replace("= replace_ranges(", $"= {resolvedFunc}(", StringComparison.Ordinal);
        }

        statements.Add(formatted);
        var insertAt = InsertBeforeOutput(lines, target.SetOutputLineIndex, statements);
        FinalizeOutputLine(lines, target, insertAt, statements.Count, oldVar, targetVar, appendOutputAfterInsert);

        return new SmartScriptEditResult(
            string.Join(newline, lines),
            insertAt + 1,
            targetVar,
            UpdatedInPlace: false,
            AddedImport: addedImport);
    }

    public static SmartScriptEditResult ApplyMaskedMerge(
        string script,
        int outputIndex,
        string filteredVariable = "flt")
    {
        var lines = SplitLines(script ?? string.Empty, out var newline);
        var addedImport = EnsureVapourSynthRuntime(lines, needsCore: true, needsVs: false, out _);
        var target = ResolveOutputTarget(string.Join(newline, lines), outputIndex);
        addedImport |= EnsureBaseClipIfMissing(lines, ref target, out var appendOutputAfterInsert);
        var oldVar = target.VariableName;
        var boundNames = CollectBoundIdentifiers(lines, oldVar, filteredVariable);
        var maskVar = ResolveUniqueVariableName("mask", boundNames);
        boundNames.Add(maskVar);
        var targetVar = ResolveUniqueVariableName("merged", boundNames);

        var statements = new List<string>(3);
        if (!IsVariableDefinedBefore(lines, filteredVariable, target.SetOutputLineIndex))
        {
            statements.Add($"{filteredVariable} = {oldVar}  # 在此替换为目标滤镜处理后的画面");
        }

        statements.Add($"{maskVar} = {oldVar}.std.Prewitt().std.Maximum()");
        statements.Add($"{targetVar} = core.std.MaskedMerge({filteredVariable}, {oldVar}, {maskVar})");
        var insertAt = InsertBeforeOutput(lines, target.SetOutputLineIndex, statements);
        FinalizeOutputLine(lines, target, insertAt, statements.Count, oldVar, targetVar, appendOutputAfterInsert);

        return new SmartScriptEditResult(
            string.Join(newline, lines),
            insertAt + 1,
            targetVar,
            UpdatedInPlace: false,
            AddedImport: addedImport);
    }

    public static SmartScriptEditResult ApplyDerivedVariableAndRewireOutput(
        string script,
        int outputIndex,
        string newVariableName,
        string expressionTemplateWithPlaceholder)
    {
        return ApplyFilterTemplate(
            script,
            outputIndex,
            expressionTemplateWithPlaceholder,
            derivedVariableName: newVariableName);
    }

    public static SmartScriptEditResult ApplyFilterTemplate(
        string script,
        int outputIndex,
        string expressionTemplateWithPlaceholder,
        string? importModule = null,
        string? importAlias = null,
        string? fromModule = null,
        string? fromSymbol = null,
        string? derivedVariableName = null,
        IReadOnlyList<string>? setup = null,
        IReadOnlyList<string>? comments = null,
        int? insertAtLineNumber = null)
    {
        return ApplyMultiLineFilterTemplate(
            script, outputIndex, [.. setup ?? [], "{target} = " + expressionTemplateWithPlaceholder],
            importModule, importAlias, fromModule, fromSymbol, derivedVariableName, comments,
            insertAtLineNumber: insertAtLineNumber);
    }

    public static bool IsSmartSamplingEnabled(string script) =>
        SmartSamplingSwitchRegex.Match(script).Groups["enabled"].Value == "True";

    public static SmartScriptEditResult ToggleSmartSampling(
        string script,
        IReadOnlyList<string>? comments = null,
        int? insertAtLineNumber = null)
    {
        var existing = SmartSamplingSwitchRegex.Match(script);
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
        var sample = "sample";
        for (var suffix = 2; names.Contains(sample) || names.Contains($"{sample}_enabled") || names.Contains($"_{sample}_offset"); suffix++)
        {
            sample = $"sample{suffix}";
        }

        var alias = "awf";
        for (var suffix = 2; names.Contains(alias); suffix++)
        {
            alias = $"awf{suffix}";
        }

        var adjustedInsertAtLineNumber = insertAtLineNumber;
        var target = ResolveOutputTarget(script);
        if (!target.FoundSetOutput || target.OutputIndex != 0)
        {
            var lines = SplitLines(script, out var newline);
            var insertAt = target.FoundSetOutput ? target.SetOutputLineIndex + 1 : lines.Count;
            var indent = target.FoundSetOutput ? SetOutputMethodRegex.Match(lines[target.SetOutputLineIndex]).Groups["indent"].Value : string.Empty;
            lines.Insert(insertAt, $"{indent}{target.VariableName}.set_output()");
            if (adjustedInsertAtLineNumber is { } lineNum && insertAt < lineNum - 1)
            {
                adjustedInsertAtLineNumber = lineNum + 1;
            }
            script = string.Join(newline, lines);
        }

        return ApplyMultiLineFilterTemplate(script, 0,
            [
                $"{sample}_enabled = True  {SmartSamplingMarker}",
                "{target} = {var}",
                $"if {sample}_enabled:",
                $"    _{sample}_offset = min(5000, max(0, ({{var}}.num_frames - 100) // 3))",
                $"    if {{var}}.num_frames > _{sample}_offset * 2 + 100:",
                $"        {{target}} = {{alias}}.SelectRangeEvery({{var}}, every=3000, length=100, offset=[_{sample}_offset, _{sample}_offset])"
            ],
            importModule: "awsmfunc", importAlias: alias, derivedVariableName: sample, comments: comments,
            insertAtLineNumber: adjustedInsertAtLineNumber);
    }

    public static SmartScriptEditResult ApplyMultiLineFilterTemplate(
        string script,
        int outputIndex,
        IReadOnlyList<string> statementTemplatesWithPlaceholders,
        string? importModule = null,
        string? importAlias = null,
        string? fromModule = null,
        string? fromSymbol = null,
        string? derivedVariableName = null,
        IReadOnlyList<string>? comments = null,
        string? rawImportLine = null,
        int? insertAtLineNumber = null)
    {
        var originalScript = script ?? string.Empty;
        var lines = SplitLines(originalScript, out var newline);
        var hasMidPipelineAnchor = TryResolveMidPipelineAnchor(
            originalScript,
            lines,
            outputIndex,
            insertAtLineNumber,
            out var midAnchor);
        var lastImportIdxBefore = FindAfterLastImportIndex(lines);
        var lineCountBeforeImports = lines.Count;

        var addedImport = false;
        var resolvedAlias = importAlias ?? importModule ?? string.Empty;
        var resolvedSymbol = fromSymbol ?? string.Empty;

        var needsCore = statementTemplatesWithPlaceholders.Any(static s => s.Contains("core.", StringComparison.Ordinal));
        var needsVs = statementTemplatesWithPlaceholders.Any(static s => s.Contains("vs.", StringComparison.Ordinal))
            || string.Equals(importModule, "vapoursynth", StringComparison.Ordinal);
        addedImport |= EnsureVapourSynthRuntime(lines, needsCore, needsVs, out var vsAlias);

        if (!string.IsNullOrWhiteSpace(importModule) && !string.Equals(importModule, "vapoursynth", StringComparison.Ordinal))
        {
            addedImport |= EnsureImportModule(
                lines,
                importModule,
                string.IsNullOrWhiteSpace(importAlias) ? importModule : importAlias,
                out resolvedAlias);
        }
        else if (string.Equals(importModule, "vapoursynth", StringComparison.Ordinal))
        {
            resolvedAlias = vsAlias;
        }
        else if (!string.IsNullOrWhiteSpace(fromModule) && !string.IsNullOrWhiteSpace(fromSymbol))
        {
            addedImport |= EnsureFromImportSymbol(lines, fromModule, fromSymbol, out resolvedSymbol);
        }
        else if (!string.IsNullOrWhiteSpace(rawImportLine))
        {
            var trimmedRaw = rawImportLine.Trim();
            var alreadyImported = lines.Any(line =>
            {
                var t = line.Trim();
                return !t.StartsWith('#') && string.Equals(t, trimmedRaw, StringComparison.Ordinal);
            });
            if (!alreadyImported)
            {
                lines.Insert(FindAfterLastImportIndex(lines), trimmedRaw);
                addedImport = true;
            }
        }

        var addedImportLines = lines.Count - lineCountBeforeImports;
        if (hasMidPipelineAnchor && addedImportLines > 0 && lastImportIdxBefore <= midAnchor.InsertAtLineIndex)
        {
            midAnchor = midAnchor with { InsertAtLineIndex = midAnchor.InsertAtLineIndex + addedImportLines };
        }

        SmartScriptOutputTarget target = default!;
        var appendOutputAfterInsert = false;
        string oldVar;
        int filteredLookupLimit;
        if (hasMidPipelineAnchor)
        {
            oldVar = midAnchor.UpstreamVariable;
            filteredLookupLimit = midAnchor.InsertAtLineIndex;
        }
        else
        {
            target = ResolveOutputTarget(string.Join(newline, lines), outputIndex);
            addedImport |= EnsureBaseClipIfMissing(lines, ref target, out appendOutputAfterInsert);
            oldVar = target.VariableName;
            filteredLookupLimit = target.SetOutputLineIndex;
        }

        const string filteredVariable = "flt";
        var usesFilteredClip = statementTemplatesWithPlaceholders.Any(static statement => statement.Contains("{filtered}", StringComparison.Ordinal));
        var boundNames = CollectBoundIdentifiers(lines, oldVar, vsAlias, resolvedAlias, resolvedSymbol, usesFilteredClip ? filteredVariable : null);
        var targetVar = string.IsNullOrWhiteSpace(derivedVariableName)
            ? oldVar
            : ResolveUniqueVariableName(derivedVariableName.Trim(), boundNames);
        boundNames.Add(targetVar);

        var temp = oldVar + "_work";
        for (var suffix = 2; boundNames.Contains(temp); suffix++)
            temp = $"{oldVar}_work{suffix}";

        var statements = new List<string>(statementTemplatesWithPlaceholders.Count + 1);
        if (usesFilteredClip
            && !IsVariableDefinedBefore(lines, filteredVariable, filteredLookupLimit))
        {
            statements.Add($"{filteredVariable} = {oldVar}  # Replace with the filtered clip");
        }

        var firstCodeOffset = 0;
        if (comments is { Count: > 0 })
        {
            statements.AddRange(comments.Select(static comment => "# " + comment));
            firstCodeOffset = statements.Count;
        }

        foreach (var template in statementTemplatesWithPlaceholders)
        {
            var expanded = template
                .Replace("{var}", oldVar, StringComparison.Ordinal)
                .Replace("{target}", targetVar, StringComparison.Ordinal)
                .Replace("{temp}", temp, StringComparison.Ordinal)
                .Replace("{filtered}", filteredVariable, StringComparison.Ordinal)
                .Replace("{alias}", resolvedAlias, StringComparison.Ordinal)
                .Replace("{symbol}", resolvedSymbol, StringComparison.Ordinal);
            if (!string.IsNullOrEmpty(vsAlias) && !string.Equals(vsAlias, "vs", StringComparison.Ordinal))
                expanded = Regex.Replace(expanded, @"\bvs\.", $"{vsAlias}.");
            if (!string.IsNullOrWhiteSpace(importAlias) && !string.IsNullOrWhiteSpace(resolvedAlias)
                && !string.Equals(importAlias, resolvedAlias, StringComparison.Ordinal))
            {
                expanded = Regex.Replace(expanded, $@"\b{Regex.Escape(importAlias)}\.", $"{resolvedAlias}.");
            }
            if (!string.IsNullOrWhiteSpace(fromSymbol) && !string.IsNullOrWhiteSpace(resolvedSymbol)
                && !string.Equals(fromSymbol, resolvedSymbol, StringComparison.Ordinal))
            {
                expanded = Regex.Replace(expanded, $@"\b{Regex.Escape(fromSymbol)}\b", resolvedSymbol);
            }
            statements.Add(expanded);
        }

        int insertAt;
        if (hasMidPipelineAnchor)
        {
            insertAt = Math.Clamp(midAnchor.InsertAtLineIndex, 0, lines.Count);
            for (var i = 0; i < statements.Count; i++)
            {
                lines.Insert(insertAt + i, statements[i]);
            }

            if (!string.Equals(targetVar, oldVar, StringComparison.Ordinal))
            {
                RewriteDownstreamReferences(lines, insertAt + statements.Count, oldVar, targetVar, outputIndex);
            }
        }
        else
        {
            insertAt = InsertBeforeOutput(lines, target.SetOutputLineIndex, statements);
            FinalizeOutputLine(lines, target, insertAt, statements.Count, oldVar, targetVar, appendOutputAfterInsert);
        }

        return new SmartScriptEditResult(
            string.Join(newline, lines),
            insertAt + firstCodeOffset + 1,
            targetVar,
            UpdatedInPlace: false,
            AddedImport: addedImport);
    }

    public static bool IsSupportedVideoSourcePath(string filePath) => VideoSourceExtensions.Contains(Path.GetExtension(filePath));

    public static SmartScriptEditResult BuildVideoSourceScript(string videoFilePath) =>
        BuildVideoSourceScriptForPath(Path.GetFullPath(videoFilePath));

    public static string BuildVideoSourceTemplate() => BuildVideoSourceScriptForPath("source.mkv").UpdatedScript;

    private static SmartScriptEditResult BuildVideoSourceScriptForPath(string path)
    {
        var literal = path.Any(static character => character is '"' or '\r' or '\n') || path.EndsWith('\\')
            ? JsonSerializer.Serialize(path)
            : $"R\"{path}\"";
        var script = string.Join('\n',
            "from vstools import core",
            "",
            VapourSynthVideoSourceLoader.Python,
            "",
            $"file = {literal}",
            "src = _flowencode_load_video(file)",
            "src.set_output()");
        return new SmartScriptEditResult(script, script.Count(static c => c == '\n'), "src", UpdatedInPlace: false, AddedImport: true);
    }

    public static string? FindGeneratedVideoSourcePath(string script)
    {
        var matches = GeneratedVideoSourcePathRegex.Matches(script);
        if (matches.Count != 1)
        {
            return null;
        }

        var literal = matches[0].Groups["literal"].Value;
        if (literal[0] is 'r' or 'R')
        {
            return literal[2..^1];
        }

        try
        {
            return JsonSerializer.Deserialize<string>(literal);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private const string AbCompareMarker = "# [FlowEncode A/B]";
    private const string AbCompareSavedPrefix = "# [FlowEncode A/B saved] ";

    public static bool IsBeforeAfterCompareEnabled(string script)
    {
        if (string.IsNullOrEmpty(script))
        {
            return false;
        }

        var lines = SplitLines(script, out _);
        return lines.Any(static l => l.Contains(AbCompareMarker, StringComparison.Ordinal)
            || l.TrimStart().StartsWith(AbCompareSavedPrefix, StringComparison.Ordinal));
    }

    public static SmartScriptEditResult ToggleBeforeAfterCompare(string script, int cursorLineNumber)
    {
        var lines = SplitLines(script ?? string.Empty, out var newline);
        var hasAbBlock = lines.Any(static l => l.Contains(AbCompareMarker, StringComparison.Ordinal)
            || l.TrimStart().StartsWith(AbCompareSavedPrefix, StringComparison.Ordinal));

        if (hasAbBlock)
        {
            var restored = new List<string>(lines.Count);
            var firstRestoredLine = 1;
            var foundSaved = false;
            foreach (var line in lines)
            {
                if (line.Contains(AbCompareMarker, StringComparison.Ordinal))
                {
                    continue;
                }

                var trimmedStart = line.TrimStart();
                if (trimmedStart.StartsWith(AbCompareSavedPrefix, StringComparison.Ordinal))
                {
                    var leading = line[..(line.Length - trimmedStart.Length)];
                    var original = trimmedStart[AbCompareSavedPrefix.Length..];
                    restored.Add(leading + original);
                    if (!foundSaved)
                    {
                        firstRestoredLine = restored.Count;
                        foundSaved = true;
                    }
                    continue;
                }

                restored.Add(line);
            }

            var targetAfterRestore = ResolveOutputTarget(string.Join(newline, restored), 0);
            return new SmartScriptEditResult(
                string.Join(newline, restored),
                firstRestoredLine,
                targetAfterRestore.VariableName,
                UpdatedInPlace: true,
                AddedImport: false);
        }

        // Locate candidate filter assignment at cursorLineNumber or fallback to the last assignment before set_output.
        var outputTarget = ResolveOutputTarget(script ?? string.Empty, 0);
        var limit = Math.Min(outputTarget.SetOutputLineIndex, lines.Count);
        var targetLineIdx = -1;

        var clampedCursorIdx = Math.Clamp(cursorLineNumber - 1, 0, Math.Max(0, lines.Count - 1));
        if (clampedCursorIdx < limit && IsFilterAssignmentLine(lines[clampedCursorIdx]))
        {
            targetLineIdx = clampedCursorIdx;
        }
        else
        {
            for (var i = Math.Min(clampedCursorIdx, limit - 1); i >= 0; i--)
            {
                if (IsFilterAssignmentLine(lines[i]))
                {
                    targetLineIdx = i;
                    break;
                }
            }

            if (targetLineIdx < 0)
            {
                for (var i = limit - 1; i >= 0; i--)
                {
                    if (IsFilterAssignmentLine(lines[i]))
                    {
                        targetLineIdx = i;
                        break;
                    }
                }
            }
        }

        if (targetLineIdx < 0)
        {
            return new SmartScriptEditResult(script ?? string.Empty, Math.Max(1, cursorLineNumber), outputTarget.VariableName, false, false);
        }

        var filterMatch = AssignmentRegex.Match(lines[targetLineIdx]);
        var afterVar = filterMatch.Groups["var"].Value;
        var rhs = filterMatch.Groups["rhs"].Value;

        // Collect clip variables defined strictly before targetLineIdx to determine the "before" clip variable.
        var earlierVars = new List<string>();
        for (var i = 0; i < targetLineIdx; i++)
        {
            var m = AssignmentRegex.Match(lines[i]);
            if (m.Success
                && m.Groups["indent"].Value.Length == 0
                && !NonClipVariableNames.Contains(m.Groups["var"].Value)
                && !IsPureLiteralRhs(m.Groups["rhs"].Value))
            {
                earlierVars.Add(m.Groups["var"].Value);
            }
        }

        if (earlierVars.Count == 0)
        {
            return new SmartScriptEditResult(script ?? string.Empty, Math.Max(1, cursorLineNumber), afterVar, false, false);
        }

        string beforeVar;
        if (earlierVars.Contains(afterVar, StringComparer.Ordinal))
        {
            beforeVar = afterVar;
        }
        else
        {
            beforeVar = earlierVars
                .LastOrDefault(v => Regex.IsMatch(rhs, $@"\b{Regex.Escape(v)}\b"))
                ?? earlierVars[^1];
        }

        // Find the end line of this statement (supports multi-line parenthesized filter calls).
        var stmtEndIdx = FindStatementEndLineIndex(lines, targetLineIdx);

        // Comment out existing top-level set_output lines so toggling restores cleanly.
        for (var i = 0; i < lines.Count; i++)
        {
            if (SetOutputMethodRegex.IsMatch(lines[i]))
            {
                var trimmedStart = lines[i].TrimStart();
                var leading = lines[i][..(lines[i].Length - trimmedStart.Length)];
                lines[i] = leading + AbCompareSavedPrefix + trimmedStart;
            }
        }

        lines.Insert(stmtEndIdx + 1, $"_fe_after = {afterVar}  {AbCompareMarker}");
        lines.Insert(targetLineIdx, $"_fe_before = {beforeVar}  {AbCompareMarker}");
        lines.Add($"_fe_before.set_output(0)  {AbCompareMarker}");
        lines.Add($"_fe_after.set_output(1)  {AbCompareMarker}");

        return new SmartScriptEditResult(
            string.Join(newline, lines),
            targetLineIdx + 2,
            $"{beforeVar} vs {afterVar}",
            UpdatedInPlace: false,
            AddedImport: false);
    }

    private static bool EnsureVapourSynthRuntime(
        List<string> lines,
        bool needsCore,
        bool needsVs,
        out string vsAlias)
    {
        vsAlias = "vs";
        if (!needsCore && !needsVs)
        {
            return false;
        }

        var added = false;
        if (lines.Count == 1 && string.IsNullOrWhiteSpace(lines[0]))
        {
            lines.Clear();
        }

        var hasCore = HasCoreBinding(lines);

        var hasVsImport = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var m = ImportModuleAliasRegex.Match(lines[i]);
            if (m.Success && string.Equals(m.Groups["mod"].Value, "vapoursynth", StringComparison.Ordinal))
            {
                vsAlias = m.Groups["alias"].Success ? m.Groups["alias"].Value : "vapoursynth";
                hasVsImport = true;
                break;
            }
        }

        if (needsVs || (needsCore && !hasCore))
        {
            if (!hasVsImport)
            {
                added |= EnsureImportModule(lines, "vapoursynth", "vs", out vsAlias);
            }
        }

        if (needsCore && !hasCore)
        {
            var insertAt = FindAfterLastImportIndex(lines);
            lines.Insert(insertAt, $"core = {vsAlias}.core");
            added = true;
        }

        return added;
    }

    private static bool EnsureBaseClipIfMissing(
        List<string> lines,
        ref SmartScriptOutputTarget target,
        out bool appendOutputAfterInsert)
    {
        appendOutputAfterInsert = false;
        if (IsVariableDefinedBefore(lines, target.VariableName, target.SetOutputLineIndex))
        {
            return false;
        }

        // Script has no clip variable defined yet (e.g. blank tab or imports-only tab): scaffold a valid runnable clip.
        var countBefore = lines.Count;
        if (lines.Count == 1 && string.IsNullOrWhiteSpace(lines[0]))
        {
            lines.Clear();
            countBefore = 0;
        }

        var added = EnsureVapourSynthRuntime(lines, needsCore: true, needsVs: true, out var vsAlias);

        var insertAt = FindAfterLastImportIndex(lines);
        while (insertAt < lines.Count && Regex.IsMatch(lines[insertAt], @"^[ \t]*core\s*="))
        {
            insertAt++;
        }

        if (insertAt > 0 && (insertAt >= lines.Count || !string.IsNullOrWhiteSpace(lines[insertAt - 1])))
        {
            lines.Insert(insertAt, string.Empty);
            insertAt++;
        }

        lines.Insert(insertAt, $"{target.VariableName} = core.std.BlankClip(width=1920, height=1080, format={vsAlias}.YUV420P8)  # Replace with the source clip");
        var delta = lines.Count - countBefore;
        target = target with
        {
            SetOutputLineIndex = target.FoundSetOutput ? target.SetOutputLineIndex + delta : insertAt + 1
        };
        if (!target.FoundSetOutput)
        {
            appendOutputAfterInsert = true;
        }

        return added || true;
    }

    private static bool IsVariableDefinedBefore(List<string> lines, string variableName, int limitLineIndex)
    {
        if (string.IsNullOrWhiteSpace(variableName))
        {
            return false;
        }

        var maxIdx = Math.Min(limitLineIndex, lines.Count);
        for (var i = 0; i < maxIdx; i++)
        {
            var match = AssignmentRegex.Match(lines[i]);
            if (match.Success && string.Equals(match.Groups["var"].Value, variableName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static int FindStatementEndLineIndex(List<string> lines, int startLineIdx)
    {
        var depth = 0;
        for (var i = startLineIdx; i < lines.Count; i++)
        {
            var line = lines[i];
            char? quote = null;
            for (var c = 0; c < line.Length; c++)
            {
                var ch = line[c];
                if (quote.HasValue)
                {
                    if (ch == '\\')
                    {
                        c++;
                        continue;
                    }
                    if (ch == quote.Value)
                    {
                        quote = null;
                    }
                    continue;
                }
                if (ch == '#')
                {
                    break;
                }
                if (ch is '"' or '\'')
                {
                    quote = ch;
                }
                else if (ch is '(' or '[' or '{')
                {
                    depth++;
                }
                else if (ch is ')' or ']' or '}')
                {
                    depth = Math.Max(0, depth - 1);
                }
            }

            if (depth <= 0 && !line.TrimEnd().EndsWith('\\'))
            {
                return i;
            }
        }

        return startLineIdx;
    }

    private static bool IsFilterAssignmentLine(string line)
    {
        var match = AssignmentRegex.Match(line);
        if (!match.Success || match.Groups["indent"].Value.Length != 0)
        {
            return false;
        }

        var varName = match.Groups["var"].Value;
        if (NonClipVariableNames.Contains(varName) || varName.StartsWith("_fe_", StringComparison.Ordinal))
        {
            return false;
        }

        var rhs = match.Groups["rhs"].Value.Trim();
        return rhs.Contains('(', StringComparison.Ordinal);
    }

    private static bool IsTopLevelImportStart(string line)
    {
        if (string.IsNullOrEmpty(line) || char.IsWhiteSpace(line[0]))
        {
            return false;
        }

        return line.StartsWith("import ", StringComparison.Ordinal)
            || line.StartsWith("from ", StringComparison.Ordinal);
    }

    private static int FindAfterLastImportIndex(List<string> lines)
    {
        var lastImportLine = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (IsTopLevelImportStart(lines[i]))
            {
                var endIdx = FindStatementEndLineIndex(lines, i);
                lastImportLine = endIdx;
                i = endIdx;
            }
        }

        return lastImportLine + 1;
    }

    private static bool EnsureImportModule(List<string> lines, string moduleName, string defaultAlias, out string resolvedAlias)
    {
        var lastImportLine = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (IsTopLevelImportStart(lines[i]))
            {
                var endIdx = FindStatementEndLineIndex(lines, i);
                lastImportLine = endIdx;
                var match = ImportModuleAliasRegex.Match(lines[i]);
                if (match.Success && string.Equals(match.Groups["mod"].Value, moduleName, StringComparison.Ordinal))
                {
                    resolvedAlias = match.Groups["alias"].Success ? match.Groups["alias"].Value : moduleName;
                    return false;
                }

                i = endIdx;
            }
        }

        resolvedAlias = defaultAlias;
        var importLine = string.Equals(moduleName, defaultAlias, StringComparison.Ordinal)
            ? $"import {moduleName}"
            : $"import {moduleName} as {defaultAlias}";
        lines.Insert(lastImportLine + 1, importLine);
        return true;
    }

    private static bool EnsureFromImportSymbol(
        List<string> lines,
        string moduleName,
        string symbolName,
        out string resolvedSymbol)
    {
        resolvedSymbol = symbolName;
        var lastImportLine = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            if (!IsTopLevelImportStart(lines[i]))
            {
                continue;
            }

            var endIdx = FindStatementEndLineIndex(lines, i);
            lastImportLine = endIdx;

            var combined = endIdx > i
                ? string.Join(" ", lines.Skip(i).Take(endIdx - i + 1).Select(static l => StripInlineComment(l).Trim()))
                    .Replace("(", " ", StringComparison.Ordinal)
                    .Replace(")", " ", StringComparison.Ordinal)
                : lines[i];

            var fromMatch = FromImportRegex.Match(combined);
            if (fromMatch.Success && string.Equals(fromMatch.Groups["mod"].Value, moduleName, StringComparison.Ordinal))
            {
                var namesPart = fromMatch.Groups["names"].Value;
                foreach (var entry in namesPart.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var aliasMatch = Regex.Match(entry, @"^(?<orig>[A-Za-z_][A-Za-z0-9_]*)(?:\s+as\s+(?<alias>[A-Za-z_][A-Za-z0-9_]*))?$");
                    if (aliasMatch.Success && string.Equals(aliasMatch.Groups["orig"].Value, symbolName, StringComparison.Ordinal))
                    {
                        resolvedSymbol = aliasMatch.Groups["alias"].Success
                            ? aliasMatch.Groups["alias"].Value
                            : symbolName;
                        return false;
                    }
                }
            }

            i = endIdx;
        }

        if (IsIdentifierUsedInCode(lines, symbolName))
        {
            resolvedSymbol = "jet_" + symbolName;
            for (var suffix = 2; IsIdentifierUsedInCode(lines, resolvedSymbol); suffix++)
                resolvedSymbol = $"jet_{symbolName}{suffix}";
        }
        var aliasSuffix = resolvedSymbol == symbolName ? string.Empty : $" as {resolvedSymbol}";
        lines.Insert(lastImportLine + 1, $"from {moduleName} import {symbolName}{aliasSuffix}");
        return true;
    }

    private static bool HasCoreBinding(List<string> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (Regex.IsMatch(lines[i], @"^[ \t]*core\s*="))
            {
                return true;
            }

            if (!IsTopLevelImportStart(lines[i]))
            {
                continue;
            }

            var endIdx = FindStatementEndLineIndex(lines, i);
            var combined = endIdx > i
                ? string.Join(" ", lines.Skip(i).Take(endIdx - i + 1).Select(static l => StripInlineComment(l).Trim()))
                    .Replace("(", " ", StringComparison.Ordinal)
                    .Replace(")", " ", StringComparison.Ordinal)
                : StripInlineComment(lines[i]);

            var fromMatch = FromImportRegex.Match(combined);
            if (fromMatch.Success
                && fromMatch.Groups["mod"].Value is "vapoursynth" or "vstools")
            {
                foreach (var entry in fromMatch.Groups["names"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var aliasMatch = Regex.Match(entry, @"^(?<orig>[A-Za-z_][A-Za-z0-9_]*)(?:\s+as\s+(?<alias>[A-Za-z_][A-Za-z0-9_]*))?$");
                    if (aliasMatch.Success)
                    {
                        var boundName = aliasMatch.Groups["alias"].Success
                            ? aliasMatch.Groups["alias"].Value
                            : aliasMatch.Groups["orig"].Value;
                        if (string.Equals(boundName, "core", StringComparison.Ordinal))
                        {
                            return true;
                        }
                    }
                }
            }

            i = endIdx;
        }

        return false;
    }

    private static bool IsIdentifierUsedInCode(List<string> lines, string identifier)
    {
        var pattern = $@"\b{Regex.Escape(identifier)}\b";
        return lines.Any(line => Regex.IsMatch(StripCommentsAndStrings(line), pattern));
    }

    private static string StripInlineComment(string line)
    {
        char? quote = null;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quote.HasValue)
            {
                if (ch == '\\')
                {
                    i++;
                    continue;
                }

                if (ch == quote.Value)
                {
                    quote = null;
                }

                continue;
            }

            if (ch is '"' or '\'')
            {
                quote = ch;
            }
            else if (ch == '#')
            {
                return line[..i];
            }
        }

        return line;
    }

    private static string StripCommentsAndStrings(string line)
    {
        var chars = new char[line.Length];
        var length = 0;
        char? quote = null;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quote.HasValue)
            {
                if (ch == '\\')
                {
                    i++;
                    continue;
                }

                if (ch == quote.Value)
                {
                    quote = null;
                }

                continue;
            }

            if (ch is '"' or '\'')
            {
                quote = ch;
                chars[length++] = ' ';
                continue;
            }

            if (ch == '#')
            {
                break;
            }

            chars[length++] = ch;
        }

        return new string(chars, 0, length);
    }

    private static string BuildCropStatement(
        string targetVar,
        string inputClip,
        bool isAbsolute,
        int left,
        int top,
        int widthOrRight,
        int heightOrBottom)
    {
        return isAbsolute
            ? $"{targetVar} = core.std.CropAbs({inputClip}, width={widthOrRight}, height={heightOrBottom}, left={left}, top={top})"
            : $"{targetVar} = core.std.CropRel({inputClip}, left={left}, right={widthOrRight}, top={top}, bottom={heightOrBottom})";
    }

    private static string ExtractCropInputClip(string statementText, string fallbackVar)
    {
        var openParen = statementText.IndexOf('(');
        if (openParen < 0)
        {
            return fallbackVar;
        }

        var args = SplitTopLevelArguments(statementText, openParen + 1);
        foreach (var arg in args)
        {
            var clipKeyword = Regex.Match(arg, @"^clip\s*=\s*(?<val>.+)$");
            if (clipKeyword.Success)
            {
                var value = clipKeyword.Groups["val"].Value.Trim();
                if (!string.IsNullOrEmpty(value))
                {
                    return value;
                }
            }
        }

        if (args.Count > 0 && !HasTopLevelEquals(args[0]))
        {
            var positional = args[0].Trim();
            if (!string.IsNullOrEmpty(positional))
            {
                return positional;
            }
        }

        return fallbackVar;
    }

    private static List<string> SplitTopLevelArguments(string text, int startIndex)
    {
        var result = new List<string>();
        var depth = 0;
        char? quote = null;
        var argStart = startIndex;

        for (var i = startIndex; i < text.Length; i++)
        {
            var ch = text[i];
            if (quote.HasValue)
            {
                if (ch == '\\')
                {
                    i++;
                    continue;
                }
                if (ch == quote.Value)
                {
                    quote = null;
                }
                continue;
            }

            if (ch == '#')
            {
                break;
            }

            if (ch is '"' or '\'')
            {
                quote = ch;
            }
            else if (ch is '(' or '[' or '{')
            {
                depth++;
            }
            else if (ch is ')' or ']' or '}')
            {
                if (depth == 0)
                {
                    var last = text[argStart..i].Trim();
                    if (!string.IsNullOrEmpty(last))
                    {
                        result.Add(last);
                    }
                    return result;
                }
                depth--;
            }
            else if (ch == ',' && depth == 0)
            {
                result.Add(text[argStart..i].Trim());
                argStart = i + 1;
            }
        }

        var tail = text[argStart..].Trim();
        if (!string.IsNullOrEmpty(tail))
        {
            result.Add(tail);
        }
        return result;
    }

    private static bool HasTopLevelEquals(string text)
    {
        var depth = 0;
        char? quote = null;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quote.HasValue)
            {
                if (ch == '\\')
                {
                    i++;
                    continue;
                }
                if (ch == quote.Value)
                {
                    quote = null;
                }
                continue;
            }

            if (ch is '"' or '\'')
            {
                quote = ch;
            }
            else if (ch is '(' or '[' or '{')
            {
                depth++;
            }
            else if (ch is ')' or ']' or '}')
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (ch == '=' && depth == 0)
            {
                var nextIsEq = i + 1 < text.Length && text[i + 1] == '=';
                var prevIsOp = i > 0 && text[i - 1] is '!' or '<' or '>' or '=' or ':';
                if (!nextIsEq && !prevIsOp)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static HashSet<string> CollectBoundIdentifiers(List<string> lines, params string?[] extraReserved)
    {
        var bound = new HashSet<string>(NonClipVariableNames, StringComparer.Ordinal);
        bound.UnionWith(PythonKeywords);
        foreach (var name in extraReserved)
        {
            if (!string.IsNullOrWhiteSpace(name))
            {
                bound.Add(name.Trim());
            }
        }

        for (var i = 0; i < lines.Count; i++)
        {
            if (IsTopLevelImportStart(lines[i]))
            {
                var endIdx = FindStatementEndLineIndex(lines, i);
                var combined = endIdx > i
                    ? string.Join(" ", lines.Skip(i).Take(endIdx - i + 1).Select(static l => StripInlineComment(l).Trim()))
                        .Replace("(", " ", StringComparison.Ordinal)
                        .Replace(")", " ", StringComparison.Ordinal)
                    : StripInlineComment(lines[i]);

                var fromMatch = FromImportRegex.Match(combined);
                if (fromMatch.Success)
                {
                    foreach (var entry in fromMatch.Groups["names"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        var aliasMatch = Regex.Match(entry, @"^(?<orig>[A-Za-z_][A-Za-z0-9_]*)(?:\s+as\s+(?<alias>[A-Za-z_][A-Za-z0-9_]*))?$");
                        if (aliasMatch.Success)
                        {
                            bound.Add(aliasMatch.Groups["alias"].Success
                                ? aliasMatch.Groups["alias"].Value
                                : aliasMatch.Groups["orig"].Value);
                        }
                    }
                }
                else if (combined.TrimStart().StartsWith("import ", StringComparison.Ordinal))
                {
                    var importList = combined.TrimStart()["import ".Length..];
                    foreach (var entry in importList.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        var modMatch = Regex.Match(entry, @"^(?<mod>[A-Za-z_][A-Za-z0-9_\.]*)(?:\s+as\s+(?<alias>[A-Za-z_][A-Za-z0-9_]*))?$");
                        if (modMatch.Success)
                        {
                            bound.Add(modMatch.Groups["alias"].Success
                                ? modMatch.Groups["alias"].Value
                                : modMatch.Groups["mod"].Value.Split('.')[0]);
                        }
                    }
                }

                i = endIdx;
                continue;
            }

            var code = StripCommentsAndStrings(lines[i]);
            if (string.IsNullOrWhiteSpace(code))
            {
                continue;
            }

            var defMatch = DefOrClassRegex.Match(code);
            if (defMatch.Success)
            {
                bound.Add(defMatch.Groups["name"].Value);
                continue;
            }

            var outMatch = SetOutputMethodRegex.Match(code);
            if (outMatch.Success)
            {
                bound.Add(outMatch.Groups["var"].Value);
            }

            var assignMatch = BoundAssignmentTargetsRegex.Match(code);
            if (assignMatch.Success)
            {
                foreach (Match idMatch in IdentifierRegex.Matches(assignMatch.Groups["targets"].Value))
                {
                    bound.Add(idMatch.Value);
                }
            }
        }

        return bound;
    }

    private static string ResolveUniqueVariableName(string baseName, HashSet<string> boundNames)
    {
        var candidate = baseName.Trim();
        if (!boundNames.Contains(candidate))
        {
            return candidate;
        }

        var separator = candidate.Length > 0 && char.IsAsciiDigit(candidate[^1]) ? "_" : string.Empty;
        for (var suffix = 2; ; suffix++)
        {
            var next = $"{candidate}{separator}{suffix}";
            if (!boundNames.Contains(next))
            {
                return next;
            }
        }
    }

    private static void FinalizeOutputLine(
        List<string> lines,
        SmartScriptOutputTarget target,
        int insertAt,
        int insertedCount,
        string oldVar,
        string targetVar,
        bool appendOutputAfterInsert)
    {
        if (appendOutputAfterInsert)
        {
            lines.Insert(insertAt + insertedCount, $"{targetVar}.set_output()");
        }
        else if (target.FoundSetOutput && !string.Equals(targetVar, oldVar, StringComparison.Ordinal))
        {
            var newOutputLineIndex = target.SetOutputLineIndex + insertedCount;
            if (newOutputLineIndex < lines.Count)
            {
                var line = lines[newOutputLineIndex];
                var match = SetOutputMethodRegex.Match(line);
                if (match.Success && string.Equals(match.Groups["var"].Value, oldVar, StringComparison.Ordinal))
                {
                    lines[newOutputLineIndex] = $"{match.Groups["indent"].Value}{targetVar}.set_output({match.Groups["args"].Value})";
                }
            }
        }
    }

    private static int InsertBeforeOutput(List<string> lines, int outputLineIndex, IReadOnlyList<string> statements)
    {
        var clampedIndex = Math.Clamp(outputLineIndex, 0, lines.Count);
        var indent = string.Empty;
        if (clampedIndex < lines.Count)
        {
            var match = SetOutputMethodRegex.Match(lines[clampedIndex]);
            if (match.Success)
            {
                indent = match.Groups["indent"].Value;
            }
        }

        for (var i = 0; i < statements.Count; i++)
        {
            var stmt = string.IsNullOrEmpty(indent) || string.IsNullOrWhiteSpace(statements[i])
                ? statements[i]
                : indent + statements[i];
            lines.Insert(clampedIndex + i, stmt);
        }

        return clampedIndex;
    }

    private static int ParseSetOutputIndex(string args)
    {
        var trimmed = (args ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return 0;
        }

        var firstArg = trimmed.Split(',')[0].Trim();
        if (firstArg.StartsWith("index=", StringComparison.Ordinal))
        {
            firstArg = firstArg["index=".Length..].Trim();
        }

        return int.TryParse(firstArg, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)
            ? index
            : 0;
    }

    private readonly record struct MidPipelineInsertAnchor(
        string UpstreamVariable,
        int InsertAtLineIndex);

    private static bool TryResolveMidPipelineAnchor(
        string script,
        List<string> lines,
        int outputIndex,
        int? insertAtLineNumber,
        out MidPipelineInsertAnchor anchor)
    {
        anchor = default;
        if (insertAtLineNumber is not { } cursorLine || cursorLine < 1 || lines.Count == 0)
        {
            return false;
        }

        var outputTarget = ResolveOutputTarget(script, outputIndex);
        var cursorIdx = Math.Clamp(cursorLine - 1, 0, lines.Count - 1);
        if (outputTarget.FoundSetOutput && cursorIdx >= outputTarget.SetOutputLineIndex)
        {
            return false;
        }

        var nodes = ExtractPipelineNodes(script);
        if (nodes.Count == 0)
        {
            return false;
        }

        var eligibleNodes = outputTarget.FoundSetOutput
            ? nodes.Where(n => n.LineNumber - 1 < outputTarget.SetOutputLineIndex).ToList()
            : nodes.ToList();
        if (eligibleNodes.Count == 0)
        {
            return false;
        }

        var upstreamIdx = -1;
        for (var i = eligibleNodes.Count - 1; i >= 0; i--)
        {
            if (eligibleNodes[i].LineNumber - 1 <= cursorIdx)
            {
                upstreamIdx = i;
                break;
            }
        }

        if (upstreamIdx < 0)
        {
            return false;
        }

        var upstreamNode = eligibleNodes[upstreamIdx];
        var hasDownstreamNode = upstreamIdx < eligibleNodes.Count - 1;
        var differsFromOutputVar = outputTarget.FoundSetOutput
            && !string.Equals(upstreamNode.VariableName, outputTarget.VariableName, StringComparison.Ordinal);
        if (!hasDownstreamNode && !differsFromOutputVar)
        {
            return false;
        }

        var nodeStartIdx = Math.Clamp(upstreamNode.LineNumber - 1, 0, lines.Count - 1);
        var nodeEndIdx = ExtendNodeEndForManagedGuard(
            lines,
            FindStatementEndLineIndex(lines, nodeStartIdx),
            upstreamNode.VariableName);
        var insertAt = Math.Min(nodeEndIdx + 1, lines.Count);
        if (outputTarget.FoundSetOutput
            && insertAt >= outputTarget.SetOutputLineIndex
            && string.Equals(upstreamNode.VariableName, outputTarget.VariableName, StringComparison.Ordinal))
        {
            return false;
        }

        anchor = new MidPipelineInsertAnchor(upstreamNode.VariableName, insertAt);
        return true;
    }

    private static bool IsSiblingCompoundClause(string trimmedStart) =>
        trimmedStart.StartsWith("elif ", StringComparison.Ordinal)
        || trimmedStart.StartsWith("elif\t", StringComparison.Ordinal)
        || trimmedStart.StartsWith("elif(", StringComparison.Ordinal)
        || Regex.IsMatch(trimmedStart, @"^(?:else[ \t]*:|except(?:[ \t]|$|:)|finally[ \t]*:)", RegexOptions.CultureInvariant);

    private static void RewriteDownstreamReferences(
        List<string> lines,
        int startLineIndex,
        string oldVar,
        string newVar,
        int targetOutputIndex = 0)
    {
        if (string.IsNullOrWhiteSpace(oldVar)
            || string.IsNullOrWhiteSpace(newVar)
            || string.Equals(oldVar, newVar, StringComparison.Ordinal))
        {
            return;
        }

        string? openTripleQuote = null;
        int? skipDefOrClassIndent = null;
        int? skipBranchIndent = null;
        int? pendingRebindIndent = null;
        int? skipBranchAfterCurrentStatement = null;
        var parenDepth = 0;
        var stopAfterCurrentStatement = false;

        for (var i = Math.Max(0, startLineIndex); i < lines.Count; i++)
        {
            var line = lines[i];

            if (openTripleQuote is null && skipDefOrClassIndent.HasValue)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                var currentIndent = line.Length - line.TrimStart().Length;
                if (currentIndent > skipDefOrClassIndent.Value)
                {
                    continue;
                }

                skipDefOrClassIndent = null;
            }

            if (openTripleQuote is null && parenDepth == 0)
            {
                var trimmedStart = line.TrimStart();
                if (string.IsNullOrWhiteSpace(trimmedStart) || trimmedStart.StartsWith('#'))
                {
                    continue;
                }

                var currentIndent = line.Length - trimmedStart.Length;
                var isSiblingClause = IsSiblingCompoundClause(trimmedStart);

                if (skipBranchIndent.HasValue)
                {
                    if (currentIndent >= skipBranchIndent.Value)
                    {
                        continue;
                    }

                    if (isSiblingClause)
                    {
                        skipBranchIndent = null;
                    }
                    else if (currentIndent == 0)
                    {
                        return;
                    }
                    else
                    {
                        skipBranchIndent = currentIndent;
                        pendingRebindIndent = Math.Min(pendingRebindIndent ?? int.MaxValue, currentIndent);
                        continue;
                    }
                }
                else if (pendingRebindIndent.HasValue
                    && currentIndent < pendingRebindIndent.Value
                    && !isSiblingClause)
                {
                    if (currentIndent == 0)
                    {
                        return;
                    }

                    skipBranchIndent = currentIndent;
                    pendingRebindIndent = currentIndent;
                    continue;
                }

                if (IsTopLevelImportStart(line))
                {
                    i = FindStatementEndLineIndex(lines, i);
                    continue;
                }

                if (DefOrClassRegex.IsMatch(line))
                {
                    skipDefOrClassIndent = currentIndent;
                    continue;
                }

                // Keep set_output() calls for other output indices (e.g. reference output 1) untouched.
                var setOutputMatch = SetOutputMethodRegex.Match(line);
                if (setOutputMatch.Success && ParseSetOutputIndex(setOutputMatch.Groups["args"].Value) != targetOutputIndex)
                {
                    continue;
                }
            }

            var lineIndent = line.Length - line.TrimStart().Length;
            var rewriteStartOffset = 0;

            if (openTripleQuote is null
                && parenDepth == 0
                && TryFindTopLevelAssignment(line, out var lhsText, out var rhsStartIndex, out _))
            {
                var rebindsOldVar = AssignmentLhsContainsIdentifier(lhsText, oldVar);
                if (rebindsOldVar)
                {
                    if (lineIndent == 0)
                    {
                        stopAfterCurrentStatement = true;
                    }
                    else
                    {
                        skipBranchAfterCurrentStatement = lineIndent;
                    }
                }

                // Never rewrite assignment targets on the LHS (including augmented assignments).
                rewriteStartOffset = rhsStartIndex;
            }

            lines[i] = RewriteIdentifierInLine(
                line,
                rewriteStartOffset,
                oldVar,
                newVar,
                ref openTripleQuote,
                ref parenDepth);

            if (openTripleQuote is null
                && parenDepth == 0
                && !line.TrimEnd().EndsWith('\\'))
            {
                if (stopAfterCurrentStatement)
                {
                    return;
                }

                if (skipBranchAfterCurrentStatement.HasValue)
                {
                    skipBranchIndent = skipBranchAfterCurrentStatement.Value;
                    pendingRebindIndent = Math.Min(pendingRebindIndent ?? int.MaxValue, skipBranchAfterCurrentStatement.Value);
                    skipBranchAfterCurrentStatement = null;
                }
            }
        }
    }

    private static bool TryFindTopLevelAssignment(
        string line,
        out string lhsText,
        out int rhsStartIndex,
        out bool isAugmented)
    {
        lhsText = string.Empty;
        rhsStartIndex = 0;
        isAugmented = false;

        var depth = 0;
        char? quote = null;
        string? tripleQuote = null;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (tripleQuote is not null)
            {
                if (ch == '\\')
                {
                    i++;
                    continue;
                }
                if (i + 2 < line.Length
                    && line[i] == tripleQuote[0]
                    && line[i + 1] == tripleQuote[1]
                    && line[i + 2] == tripleQuote[2])
                {
                    tripleQuote = null;
                    i += 2;
                }
                continue;
            }
            if (quote.HasValue)
            {
                if (ch == '\\')
                {
                    i++;
                    continue;
                }
                if (ch == quote.Value)
                {
                    quote = null;
                }
                continue;
            }

            if (ch == '#')
            {
                break;
            }

            if (ch is '"' or '\'')
            {
                if (i + 2 < line.Length && line[i + 1] == ch && line[i + 2] == ch)
                {
                    tripleQuote = ch == '"' ? "\"\"\"" : "'''";
                    i += 2;
                }
                else
                {
                    quote = ch;
                }
            }
            else if (ch is '(' or '[' or '{')
            {
                depth++;
            }
            else if (ch is ')' or ']' or '}')
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (ch == '=' && depth == 0)
            {
                var nextIsEq = i + 1 < line.Length && line[i + 1] == '=';
                var prevChar = i > 0 ? line[i - 1] : '\0';
                if (nextIsEq || prevChar is '!' or '<' or '>' or '=' or ':')
                {
                    continue;
                }

                isAugmented = prevChar is '+' or '-' or '*' or '/' or '%' or '&' or '|' or '^' or '@';
                var lhsEnd = isAugmented ? i - 1 : i;
                if (isAugmented && lhsEnd > 0 && line[lhsEnd - 1] == prevChar && prevChar is '*' or '/')
                {
                    lhsEnd--;
                }

                lhsText = line[..lhsEnd];
                rhsStartIndex = i + 1;
                return !string.IsNullOrWhiteSpace(lhsText);
            }
        }

        return false;
    }

    private static bool AssignmentLhsContainsIdentifier(string lhsText, string identifier)
    {
        // Strip top-level type annotation if present (e.g., "out10: vs.VideoNode"), ignoring subscripts/attributes.
        var bracketDepth = 0;
        for (var i = 0; i < lhsText.Length; i++)
        {
            var ch = lhsText[i];
            if (ch == ':' && bracketDepth == 0)
            {
                break;
            }
            if (ch == '[')
            {
                bracketDepth++;
                continue;
            }
            if (ch == ']')
            {
                bracketDepth = Math.Max(0, bracketDepth - 1);
                continue;
            }
            if (bracketDepth > 0)
            {
                continue;
            }
            if (char.IsLetter(ch) || ch == '_')
            {
                var start = i;
                i++;
                while (i < lhsText.Length && (char.IsLetterOrDigit(lhsText[i]) || lhsText[i] == '_'))
                {
                    i++;
                }

                var prev = start - 1;
                while (prev >= 0 && lhsText[prev] is ' ' or '\t')
                {
                    prev--;
                }

                if ((prev < 0 || lhsText[prev] != '.')
                    && i - start == identifier.Length
                    && string.CompareOrdinal(lhsText, start, identifier, 0, identifier.Length) == 0)
                {
                    return true;
                }

                i--;
            }
        }

        return false;
    }

    private static string RewriteIdentifierInLine(
        string line,
        int startOffset,
        string oldVar,
        string newVar,
        ref string? openTripleQuote,
        ref int parenDepth)
    {
        var sb = new System.Text.StringBuilder(line.Length + 16);
        if (startOffset > 0)
        {
            sb.Append(line, 0, startOffset);
        }

        var i = startOffset;
        while (i < line.Length)
        {
            if (openTripleQuote is not null)
            {
                if (line[i] == '\\' && i + 1 < line.Length)
                {
                    sb.Append(line, i, 2);
                    i += 2;
                    continue;
                }

                if (i + 2 < line.Length
                    && line[i] == openTripleQuote[0]
                    && line[i + 1] == openTripleQuote[1]
                    && line[i + 2] == openTripleQuote[2])
                {
                    sb.Append(openTripleQuote);
                    i += 3;
                    openTripleQuote = null;
                    continue;
                }

                sb.Append(line[i]);
                i++;
                continue;
            }

            var ch = line[i];
            if (ch == '#')
            {
                sb.Append(line, i, line.Length - i);
                break;
            }

            if (ch is '"' or '\'')
            {
                if (i + 2 < line.Length && line[i + 1] == ch && line[i + 2] == ch)
                {
                    openTripleQuote = ch == '"' ? "\"\"\"" : "'''";
                    sb.Append(openTripleQuote);
                    i += 3;
                    continue;
                }

                sb.Append(ch);
                i++;
                while (i < line.Length)
                {
                    var sCh = line[i];
                    sb.Append(sCh);
                    i++;
                    if (sCh == '\\' && i < line.Length)
                    {
                        sb.Append(line[i]);
                        i++;
                        continue;
                    }

                    if (sCh == ch)
                    {
                        break;
                    }
                }
                continue;
            }

            if (ch is '(' or '[' or '{')
            {
                parenDepth++;
                sb.Append(ch);
                i++;
                continue;
            }

            if (ch is ')' or ']' or '}')
            {
                parenDepth = Math.Max(0, parenDepth - 1);
                sb.Append(ch);
                i++;
                continue;
            }

            if (char.IsLetter(ch) || ch == '_')
            {
                var tokStart = i;
                i++;
                while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] == '_'))
                {
                    i++;
                }

                var tokLen = i - tokStart;
                var isMatch = tokLen == oldVar.Length
                    && string.CompareOrdinal(line, tokStart, oldVar, 0, tokLen) == 0;

                if (isMatch)
                {
                    // Skip string prefixes like r"...", f"...", b"..."
                    if (i < line.Length && line[i] is '"' or '\'')
                    {
                        isMatch = false;
                    }
                }

                if (isMatch)
                {
                    // Skip attribute access like obj.oldVar
                    var prev = tokStart - 1;
                    while (prev >= 0 && line[prev] is ' ' or '\t')
                    {
                        prev--;
                    }
                    if (prev >= 0 && line[prev] == '.')
                    {
                        isMatch = false;
                    }
                }

                if (isMatch)
                {
                    // Skip keyword argument names like foo(oldVar=1) or walrus targets like (oldVar := 1)
                    var next = i;
                    while (next < line.Length && line[next] is ' ' or '\t')
                    {
                        next++;
                    }
                    if (next < line.Length)
                    {
                        var nextIsSingleEq = line[next] == '=' && (next + 1 >= line.Length || line[next + 1] != '=');
                        var nextIsWalrus = line[next] == ':' && next + 1 < line.Length && line[next + 1] == '=';
                        if (nextIsSingleEq || nextIsWalrus)
                        {
                            isMatch = false;
                        }
                    }
                }

                sb.Append(isMatch ? newVar : line.AsSpan(tokStart, tokLen));
                continue;
            }

            sb.Append(ch);
            i++;
        }

        return sb.ToString();
    }

    private static List<string> SplitLines(string text, out string newline)
    {
        newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        return [.. text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')];
    }
}
