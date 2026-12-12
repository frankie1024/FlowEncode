using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FlowEncode.Application;

public sealed record VapourSynthUserSnippet(
    string Id,
    string Name,
    string Code,
    string? OutputVariable = null,
    string? ImportLine = null,
    bool IsPinned = false);

public sealed record VapourSynthUserScriptTemplate(
    string Id,
    string Name,
    string Content,
    bool IsPinned = false);

public sealed record VapourSynthUserLibraryDocument(
    IReadOnlyList<VapourSynthUserSnippet> Snippets,
    IReadOnlyList<VapourSynthUserScriptTemplate> ScriptTemplates)
{
    public static VapourSynthUserLibraryDocument Empty { get; } = new([], []);
}

public static class VapourSynthUserLibraryStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private static readonly Regex ImportModuleRegex = new(
        @"^import\s+(?<mod>[A-Za-z_][A-Za-z0-9_\.]*)(?:\s+as\s+(?<alias>[A-Za-z_][A-Za-z0-9_]*))?\s*$",
        RegexOptions.Compiled);

    private static readonly Regex FromImportSingleRegex = new(
        @"^from\s+(?<mod>[A-Za-z_][A-Za-z0-9_\.]*)\s+import\s+(?<sym>[A-Za-z_][A-Za-z0-9_]*)\s*$",
        RegexOptions.Compiled);

    private static readonly Regex PythonIdentifierRegex = new(
        @"^[A-Za-z_][A-Za-z0-9_]*$",
        RegexOptions.Compiled);

    public static bool IsValidPythonIdentifier(string? value)
        => !string.IsNullOrWhiteSpace(value) && PythonIdentifierRegex.IsMatch(value.Trim());

    public static string NormalizeLineEndings(string? text)
        => string.IsNullOrEmpty(text) ? string.Empty : text.ReplaceLineEndings("\n");

    private static string? NormalizeOutputVariable(string? value)
    {
        var trimmed = value?.Trim();
        return IsValidPythonIdentifier(trimmed) ? trimmed : null;
    }

    public static VapourSynthUserLibraryDocument Load(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return VapourSynthUserLibraryDocument.Empty;
        }

        try
        {
            var json = File.ReadAllText(filePath);
            var parsed = JsonSerializer.Deserialize<VapourSynthUserLibraryDocument>(json, SerializerOptions);
            if (parsed is null)
            {
                return VapourSynthUserLibraryDocument.Empty;
            }

            var snippets = SortSnippets((parsed.Snippets ?? [])
                .Where(static s => !string.IsNullOrWhiteSpace(s.Name) && !string.IsNullOrWhiteSpace(s.Code))
                .Select(static s => s with
                {
                    Id = string.IsNullOrWhiteSpace(s.Id) ? Guid.NewGuid().ToString("N") : s.Id.Trim(),
                    Name = s.Name.Trim(),
                    Code = NormalizeLineEndings(s.Code).Trim('\n'),
                    OutputVariable = NormalizeOutputVariable(s.OutputVariable),
                    ImportLine = string.IsNullOrWhiteSpace(s.ImportLine) ? null : s.ImportLine.Trim()
                }));

            var templates = SortTemplates((parsed.ScriptTemplates ?? [])
                .Where(static t => !string.IsNullOrWhiteSpace(t.Name) && !string.IsNullOrWhiteSpace(t.Content))
                .Select(static t => t with
                {
                    Id = string.IsNullOrWhiteSpace(t.Id) ? Guid.NewGuid().ToString("N") : t.Id.Trim(),
                    Name = t.Name.Trim(),
                    Content = NormalizeLineEndings(t.Content)
                }));

            return new VapourSynthUserLibraryDocument(snippets, templates);
        }
        catch
        {
            return VapourSynthUserLibraryDocument.Empty;
        }
    }

    public static void Save(string filePath, VapourSynthUserLibraryDocument document)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(document);

        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var normalized = new VapourSynthUserLibraryDocument(
            SortSnippets(document.Snippets),
            SortTemplates(document.ScriptTemplates));
        var json = JsonSerializer.Serialize(normalized, SerializerOptions);
        var tempPath = filePath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, filePath, overwrite: true);
    }

    public static VapourSynthUserLibraryDocument AddOrUpdateSnippet(
        string filePath,
        string name,
        string code,
        string? outputVariable = null,
        string? importLine = null,
        string? existingId = null)
    {
        var trimmedName = name.Trim();
        var current = Load(filePath);
        var normalizedOutput = NormalizeOutputVariable(outputVariable);
        var normalizedImport = string.IsNullOrWhiteSpace(importLine) ? null : importLine.Trim();

        var list = current.Snippets.ToList();
        var existingIndex = !string.IsNullOrWhiteSpace(existingId)
            ? list.FindIndex(s => string.Equals(s.Id, existingId, StringComparison.Ordinal))
            : -1;
        if (existingIndex < 0)
        {
            existingIndex = list.FindIndex(s => string.Equals(s.Name, trimmedName, StringComparison.OrdinalIgnoreCase));
        }

        var preservedPin = existingIndex >= 0 && list[existingIndex].IsPinned;
        var entry = new VapourSynthUserSnippet(
            existingIndex >= 0 ? list[existingIndex].Id : Guid.NewGuid().ToString("N"),
            trimmedName,
            NormalizeLineEndings(code).Trim('\n'),
            normalizedOutput,
            normalizedImport,
            preservedPin);

        if (existingIndex >= 0)
        {
            list[existingIndex] = entry;
        }
        else
        {
            list.Add(entry);
        }

        var updated = current with { Snippets = SortSnippets(list) };
        Save(filePath, updated);
        return updated;
    }

    public static VapourSynthUserLibraryDocument ToggleSnippetPin(string filePath, string id)
    {
        var current = Load(filePath);
        var list = current.Snippets
            .Select(s => string.Equals(s.Id, id, StringComparison.Ordinal) ? s with { IsPinned = !s.IsPinned } : s)
            .ToList();
        var updated = current with { Snippets = SortSnippets(list) };
        Save(filePath, updated);
        return updated;
    }

    public static VapourSynthUserLibraryDocument RemoveSnippet(string filePath, string id)
    {
        var current = Load(filePath);
        var updated = current with
        {
            Snippets = SortSnippets(current.Snippets.Where(s => !string.Equals(s.Id, id, StringComparison.Ordinal)))
        };
        Save(filePath, updated);
        return updated;
    }

    public static VapourSynthUserLibraryDocument AddOrUpdateScriptTemplate(
        string filePath,
        string name,
        string content,
        string? existingId = null)
    {
        var trimmedName = name.Trim();
        var current = Load(filePath);
        var list = current.ScriptTemplates.ToList();
        var existingIndex = !string.IsNullOrWhiteSpace(existingId)
            ? list.FindIndex(t => string.Equals(t.Id, existingId, StringComparison.Ordinal))
            : -1;
        if (existingIndex < 0)
        {
            existingIndex = list.FindIndex(t => string.Equals(t.Name, trimmedName, StringComparison.OrdinalIgnoreCase));
        }

        var preservedPin = existingIndex >= 0 && list[existingIndex].IsPinned;
        var entry = new VapourSynthUserScriptTemplate(
            existingIndex >= 0 ? list[existingIndex].Id : Guid.NewGuid().ToString("N"),
            trimmedName,
            NormalizeLineEndings(content),
            preservedPin);

        if (existingIndex >= 0)
        {
            list[existingIndex] = entry;
        }
        else
        {
            list.Add(entry);
        }

        var updated = current with { ScriptTemplates = SortTemplates(list) };
        Save(filePath, updated);
        return updated;
    }

    public static VapourSynthUserLibraryDocument ToggleScriptTemplatePin(string filePath, string id)
    {
        var current = Load(filePath);
        var list = current.ScriptTemplates
            .Select(t => string.Equals(t.Id, id, StringComparison.Ordinal) ? t with { IsPinned = !t.IsPinned } : t)
            .ToList();
        var updated = current with { ScriptTemplates = SortTemplates(list) };
        Save(filePath, updated);
        return updated;
    }

    public static VapourSynthUserLibraryDocument RemoveScriptTemplate(string filePath, string id)
    {
        var current = Load(filePath);
        var updated = current with
        {
            ScriptTemplates = SortTemplates(current.ScriptTemplates.Where(t => !string.Equals(t.Id, id, StringComparison.Ordinal)))
        };
        Save(filePath, updated);
        return updated;
    }

    public static SmartScriptEditResult ApplyUserSnippet(
        string script,
        VapourSynthUserSnippet snippet,
        int? insertAtLineNumber = null)
    {
        ArgumentNullException.ThrowIfNull(snippet);

        var normalizedCode = NormalizeLineEndings(snippet.Code);
        var rawLines = normalizedCode.Split('\n');
        var templates = rawLines
            .Select(static line => line.Replace("{clip}", "{var}", StringComparison.Ordinal))
            .ToList();

        string? importModule = null;
        string? importAlias = null;
        string? fromModule = null;
        string? fromSymbol = null;
        string? rawImportLine = null;

        if (!string.IsNullOrWhiteSpace(snippet.ImportLine))
        {
            var trimmedImport = snippet.ImportLine.Trim();
            var modMatch = ImportModuleRegex.Match(trimmedImport);
            if (modMatch.Success)
            {
                importModule = modMatch.Groups["mod"].Value;
                importAlias = modMatch.Groups["alias"].Success ? modMatch.Groups["alias"].Value : importModule;
            }
            else
            {
                var fromMatch = FromImportSingleRegex.Match(trimmedImport);
                if (fromMatch.Success)
                {
                    fromModule = fromMatch.Groups["mod"].Value;
                    fromSymbol = fromMatch.Groups["sym"].Value;
                }
                else
                {
                    rawImportLine = trimmedImport;
                }
            }
        }

        var outputVariable = NormalizeOutputVariable(snippet.OutputVariable);
        if (!string.IsNullOrWhiteSpace(outputVariable)
            && !templates.Any(static line => line.Contains("{target}", StringComparison.Ordinal)))
        {
            var stmtStartIdx = FindLastStatementStartIndex(templates);
            if (stmtStartIdx >= 0)
            {
                var assignMatch = Regex.Match(templates[stmtStartIdx], @"^(?<indent>[ \t]*)(?<lhs>[A-Za-z_][A-Za-z0-9_]*)\s*=(?!=)\s*(?<rhs>.+)$");
                if (assignMatch.Success)
                {
                    templates[stmtStartIdx] = $"{assignMatch.Groups["indent"].Value}{{target}} = {assignMatch.Groups["rhs"].Value}";
                }
                else if (templates[stmtStartIdx].Length == templates[stmtStartIdx].TrimStart().Length)
                {
                    templates[stmtStartIdx] = "{target} = " + templates[stmtStartIdx];
                }
            }
        }

        return VapourSynthSmartScriptEditor.ApplyMultiLineFilterTemplate(
            script,
            outputIndex: 0,
            statementTemplatesWithPlaceholders: templates,
            importModule: importModule,
            importAlias: importAlias,
            fromModule: fromModule,
            fromSymbol: fromSymbol,
            derivedVariableName: outputVariable,
            rawImportLine: rawImportLine,
            insertAtLineNumber: insertAtLineNumber);
    }

    private static int FindLastStatementStartIndex(List<string> lines)
    {
        var lastCodeIdx = lines.FindLastIndex(static line => !string.IsNullOrWhiteSpace(line) && !line.TrimStart().StartsWith('#'));
        if (lastCodeIdx < 0)
        {
            return -1;
        }

        // Walk backward to the start of a multi-line parenthesized call or block if needed.
        var balance = 0;
        var idx = lastCodeIdx;
        while (idx > 0)
        {
            balance += CountBracketDelta(lines[idx]);
            var trimmed = lines[idx].TrimStart();
            var isIndented = lines[idx].Length > trimmed.Length;
            if (balance < 0 || isIndented)
            {
                idx--;
                continue;
            }
            break;
        }

        while (idx > 0 && (string.IsNullOrWhiteSpace(lines[idx]) || lines[idx].TrimStart().StartsWith('#')))
        {
            idx--;
        }

        return idx;
    }

    private static int CountBracketDelta(string line)
    {
        var delta = 0;
        var inSingle = false;
        var inDouble = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '\\' && (inSingle || inDouble)) { i++; continue; }
            if (ch == '\'' && !inDouble) { inSingle = !inSingle; continue; }
            if (ch == '"' && !inSingle) { inDouble = !inDouble; continue; }
            if (inSingle || inDouble) continue;
            if (ch == '#') break;
            if (ch is '(' or '[' or '{') delta++;
            else if (ch is ')' or ']' or '}') delta--;
        }
        return delta;
    }

    private static VapourSynthUserSnippet[] SortSnippets(IEnumerable<VapourSynthUserSnippet> items) =>
        items
            .OrderByDescending(static s => s.IsPinned)
            .ThenBy(static s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static VapourSynthUserScriptTemplate[] SortTemplates(IEnumerable<VapourSynthUserScriptTemplate> items) =>
        items
            .OrderByDescending(static t => t.IsPinned)
            .ThenBy(static t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
}
