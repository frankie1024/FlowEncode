using System.Text;
using System.Text.Json;
using FlowEncode.Domain;
using Tomlyn;
using Tomlyn.Model;
using Tomlyn.Syntax;

namespace FlowEncode.Infrastructure;

internal sealed class DeewConfigEditor
{
    internal const string TrueHdSurroundAttenuationWarning =
        "The deew config reduces the TrueHD surround channels by 3 dB. The decoded audio will differ from the source.";

    private readonly string _text;
    private readonly DocumentSyntax _syntax;
    private readonly bool _legacyMigrationPreview;
    public TomlTable Model { get; }
    public string DdpMode => Mode("ddp", "standard");
    public string AtmosMode => Mode("ddp_atmos", "streaming");
    public string Ac4ImsMode => Mode("ac4_ims", "general");
    public bool IsVersion2 { get; }
    private TomlTable Defaults { get; }
    private TomlTable BitrateTable { get; }
    public string TempPath => Optional(Defaults, "temp_path", "");
    public bool Pipe { get; }
    public bool SurroundPhaseShift => Optional(Defaults, "surround_phase_shift", true);
    public bool LowPassFilter => Optional(Defaults, "low_pass_filter", true);
    public string? TrueHdWarpMode { get; }
    public bool TrueHdBedConform => Optional(Defaults, "truehdd_bed_conform", false);
    public bool TrueHdFillGaps => Optional(Defaults, "truehdd_fill_gaps", true);
    public string OutputTemplate { get; }
    public IReadOnlyDictionary<string, int> Bitrates => BitrateTable
        .Where(p => !_legacyMigrationPreview || DeewBitrates.Defaults.ContainsKey(p.Key))
        .ToDictionary(p => p.Key, p => checked((int)(long)p.Value));

    public DeewConfigEditor(byte[] bytes, bool previewLegacyMigration = false)
    {
        _text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
        _syntax = Toml.Parse(_text);
        if (_syntax.HasErrors) throw new InvalidDataException("Invalid deew config.toml: " + _syntax.Diagnostics);
        Model = _syntax.ToModel();
        if (Model.TryGetValue("config_version", out var configVersion))
        {
            if (configVersion is not 2L)
                throw new InvalidDataException("deew config: unsupported config_version " + configVersion);
            IsVersion2 = true;
        }
        _legacyMigrationPreview = !IsVersion2 && previewLegacyMigration;
        Defaults = IsVersion2 ? Require<TomlTable>(Model, "defaults") : Model;
        if (!IsVersion2 && !_legacyMigrationPreview) Require<string>(Defaults, "temp_path");
        else _ = TempPath;
        // FlowEncode passes one input per process, so auto uses the pipe when the format allows it.
        Pipe = Defaults.TryGetValue("pipe", out var pipe) ? pipe switch
        {
            true or "auto" or "always" => true,
            false or "never" => false,
            _ => throw new InvalidDataException("deew config: pipe must be a boolean or 'auto', 'always' or 'never'.")
        } : true;
        foreach (var key in new[] { "surround_phase_shift", "low_pass_filter", "surround_3db_attenuation", "truehdd_bed_conform", "truehdd_fill_gaps" })
            if (Defaults.ContainsKey(key)) Require<bool>(Defaults, key);
        if (Defaults.ContainsKey("truehdd_warp_mode"))
        {
            var warp = Require<string>(Defaults, "truehdd_warp_mode");
            if (!string.IsNullOrEmpty(warp) && !DeewArguments.WarpModes.Contains(warp))
                throw new InvalidDataException("deew config: truehdd_warp_mode must be '', 'normal', 'warping', 'prologiciix' or 'loro'.");
            TrueHdWarpMode = string.IsNullOrEmpty(warp) ? null : warp;
        }
        if (!_legacyMigrationPreview || Model.ContainsKey("logo")) Require<long>(Model, "logo");
        if ((!IsVersion2 && !_legacyMigrationPreview || Defaults.ContainsKey("max_instances")) &&
            (!Defaults.TryGetValue("max_instances", out var instances) || instances is not (string or long)))
            throw new InvalidDataException("deew config: max_instances must be an integer or string.");
        var bitrates = BitrateTable = IsVersion2 ? Require<TomlTable>(Defaults, "bitrates")
            : _legacyMigrationPreview ? LegacyTable("default_bitrates") ?? new TomlTable()
            : Require<TomlTable>(Model, "default_bitrates");
        foreach (var key in new[] { "dd_1_0", "dd_2_0", "dd_5_1", "ddp_1_0", "ddp_2_0", "ddp_5_1", "ac4_2_0", "ac4_5_1", "ac4_atmos", "aac_2_0" })
            if (!_legacyMigrationPreview || bitrates.ContainsKey(key)) Require<long>(bitrates, key);
        foreach (var key in new[] { "ddp_7_1_standard", "ddp_7_1_bluray", "ddp_atmos_streaming", "ddp_atmos_standard", "ddp_atmos_bluray", "ac4_ims" })
            if (bitrates.ContainsKey(key)) Require<long>(bitrates, key);
        var summaryNames = new[] { "deew_info", "binaries", "input_info", "output_info", "other" };
        if (IsVersion2)
        {
            if (bitrates.Keys.Any(key => !DeewBitrates.Defaults.ContainsKey(key)))
                throw new InvalidDataException("deew config: unknown key in [defaults.bitrates].");
            var summary = Require<TomlArray>(Model, "summary_sections");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in summary)
                if (entry is not string name || !summaryNames.Contains(name) || !seen.Add(name))
                    throw new InvalidDataException("deew config: invalid or duplicate summary_sections entry.");
        }
        else if (!_legacyMigrationPreview)
        {
            var summary = Require<TomlTable>(Model, "summary_sections");
            foreach (var key in summaryNames) Require<bool>(summary, key);
        }
        OutputTemplate = DeewOutputNaming.DefaultTemplate;
        if (IsVersion2)
        {
            _ = Optional(Defaults, "output_path", "");
            _ = Optional(Defaults, "output_to_input", false);
            OutputTemplate = ValidateTemplate(Optional(Defaults, "output_template", ""));
        }
        else if (LegacyTable("output") is { } table)
        {
            if (table.ContainsKey("to_input")) Require<bool>(table, "to_input");
            if (table.ContainsKey("path")) Require<string>(table, "path");
            if (table.ContainsKey("template"))
            {
                var template = Require<string>(table, "template");
                OutputTemplate = ValidateTemplate(template);
            }
        }
        if (DdpMode is not ("standard" or "bluray") || AtmosMode is not ("streaming" or "standard" or "bluray")
            || Ac4ImsMode is not ("general" or "music"))
            throw new InvalidDataException("deew config: unsupported default_modes value.");
    }

    internal bool AttenuatesTrueHdSurround(DeewEffectiveOutputProfile profile) =>
        profile.Options.Format == "thd" && profile.OutputSlots >= 6
        && (profile.Options.Surround3dbAttenuation
            ?? Optional(Defaults, "surround_3db_attenuation", false));

    private string Mode(string key, string fallback)
    {
        if (IsVersion2) return Optional(Defaults, key + "_mode", fallback);
        if (LegacyTable("default_modes") is not { } table) return fallback;
        return table.ContainsKey(key) ? Require<string>(table, key) : fallback;
    }

    private TomlTable? LegacyTable(string key)
    {
        if (!Model.TryGetValue(key, out var value)) return null;
        if (value is TomlTable table) return table;
        // deew's v1 migrator skips fields it cannot look up inside an old table.
        if (_legacyMigrationPreview) return null;
        throw new InvalidDataException($"deew config: {key} must be a table.");
    }

    public byte[] Edit(string? managedTempPath)
    {
        if (IsVersion2) return EditVersion2(managedTempPath);
        var edits = new List<(int Offset, int Length, string Value)>();
        void Replace(KeyValueSyntax node, string value)
        {
            var span = node.Value!.Span;
            edits.Add((span.Offset, span.Length, value));
        }
        // Syntax spans handle quoted keys, both string forms and multiline strings without regex guessing.
        foreach (var node in _syntax.KeyValues)
        {
            var key = node.Key!.ToString().Trim().Trim('"', '\'');
            if (key == "logo") Replace(node, "0");
            if (key == "temp_path" && managedTempPath is not null) Replace(node, Quote(managedTempPath));
        }
        var output = _syntax.Tables.FirstOrDefault(t => t.Name!.ToString().Trim().Trim('"', '\'') == "output");
        var toInput = output?.Items.FirstOrDefault(k => k.Key!.ToString().Trim().Trim('"', '\'') == "to_input");
        var newline = _text.Contains("\r\n") ? "\r\n" : "\n";
        if (toInput is not null) Replace(toInput, "false");
        else if (output is not null) edits.Add((output.CloseBracket!.Span.End.Offset + 1, 0, newline + "to_input = false"));
        else if (Model.ContainsKey("output"))
        {
            // Inline/dotted tables are valid TOML; preserve their metadata through the TOML model serializer.
            Model["logo"] = 0L;
            if (managedTempPath is not null) Model["temp_path"] = managedTempPath;
            ((TomlTable)Model["output"])["to_input"] = false;
            return Encoding.UTF8.GetBytes(Toml.FromModel(Model));
        }
        else edits.Add((_text.Length, 0, newline + "[output]" + newline + "to_input = false" + newline));
        var text = new StringBuilder(_text);
        foreach (var edit in edits.OrderByDescending(e => e.Offset)) text.Remove(edit.Offset, edit.Length).Insert(edit.Offset, edit.Value);
        var bytes = Encoding.UTF8.GetBytes(text.ToString());
        var check = new DeewConfigEditor(bytes);
        if ((bool)((TomlTable)check.Model["output"])["to_input"] || (long)check.Model["logo"] != 0
            || managedTempPath is not null && check.TempPath != managedTempPath)
            throw new InvalidDataException("Could not safely edit deew config.toml.");
        return bytes;
    }

    private byte[] EditVersion2(string? managedTempPath)
    {
        // 5.8+ normally receives its temporary directory on the command line.
        // Only change config defaults which cannot be disabled by a CLI override.
        var logo = FindKey(_syntax.KeyValues, "logo");
        var defaultsSection = _syntax.Tables.FirstOrDefault(t => t.Name!.ToString().Trim().Trim('"', '\'') == "defaults");
        var toInput = defaultsSection is null ? null : FindKey(defaultsSection.Items, "output_to_input");
        var temp = defaultsSection is null ? null : FindKey(defaultsSection.Items, "temp_path");
        var disableToInput = Optional(Defaults, "output_to_input", false);
        byte[] bytes;
        if (logo is not null && (!disableToInput || toInput is not null) && (managedTempPath is null || temp is not null))
        {
            var edits = new List<(KeyValueSyntax Node, string Value)> { (logo, "0") };
            if (disableToInput) edits.Add((toInput!, "false"));
            if (managedTempPath is not null) edits.Add((temp!, Quote(managedTempPath)));
            var text = new StringBuilder(_text);
            foreach (var edit in edits.OrderByDescending(e => e.Node.Value!.Span.Offset))
            {
                var span = edit.Node.Value!.Span;
                text.Remove(span.Offset, span.Length).Insert(span.Offset, edit.Value);
            }
            bytes = Encoding.UTF8.GetBytes(text.ToString());
        }
        else
        {
            // Inline/dotted tables and omitted optional fields may need model-level editing.
            var model = _syntax.ToModel();
            var defaults = Require<TomlTable>(model, "defaults");
            model["logo"] = 0L;
            if (disableToInput) defaults["output_to_input"] = false;
            if (managedTempPath is not null) defaults["temp_path"] = managedTempPath;
            bytes = Encoding.UTF8.GetBytes(Toml.FromModel(model));
        }
        var check = new DeewConfigEditor(bytes);
        if (Optional(check.Defaults, "output_to_input", false) || (long)check.Model["logo"] != 0
            || managedTempPath is not null && check.TempPath != managedTempPath)
            throw new InvalidDataException("Could not safely edit deew config.toml.");
        return bytes;
    }

    private static KeyValueSyntax? FindKey(IEnumerable<KeyValueSyntax> items, string key) =>
        items.FirstOrDefault(node => node.Key!.ToString().Trim().Trim('"', '\'') == key);

    private static string ValidateTemplate(string template)
    {
        if (string.IsNullOrEmpty(template)) return DeewOutputNaming.DefaultTemplate;
        try { DeewOutputNaming.ValidateTemplate(template); }
        catch (InvalidOperationException ex) { throw new InvalidDataException("deew config: " + ex.Message, ex); }
        return template;
    }

    private static T Optional<T>(TomlTable table, string key, T fallback) =>
        table.ContainsKey(key) ? Require<T>(table, key) : fallback;

    private static string Quote(string value) => JsonSerializer.Serialize(value);
    private static T Require<T>(TomlTable table, string key) => table.TryGetValue(key, out var value) && value is T typed
        ? typed : throw new InvalidDataException($"deew config: missing or invalid {key} ({typeof(T).Name}). Repair the config manually; -gc would reset it.");
}
