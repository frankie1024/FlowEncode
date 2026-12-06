using System.Globalization;
using System.Text.RegularExpressions;
using FlowEncode.Domain;

namespace FlowEncode.Application;

public sealed record PreviewComparisonNamingOptions(string Template = "", string Pattern = "", string Parameters = "");

public sealed class PreviewComparisonFileNameRule
{
    public const string DefaultTemplate = "f{frame:000000}_{output:00}_{role} · {document}.png";

    private const int MaximumNameLength = 255;
    private const string Extension = ".png";
    private static readonly Regex TemplateFields = new(
        @"\{\{|\}\}|\{([\p{L}_]\w*)(?::(0{1,12}|[dD](?:[1-9]|1[0-2])))?\}|[{}]",
        RegexOptions.CultureInvariant);
    private static readonly Regex ReservedWindowsName = new(
        @"^(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[1-9¹²³])(?: *\.|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private readonly string _template;
    private readonly Dictionary<string, string> _textFields = new(StringComparer.Ordinal);
    private readonly HashSet<string> _usedNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _nextSuffix = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsDefaultTemplate(string? template) =>
        string.IsNullOrWhiteSpace(template) || string.Equals(template.Trim(), DefaultTemplate, StringComparison.Ordinal);

    public PreviewComparisonFileNameRule(
        PreviewComparisonNamingOptions options, string? sourceFile, string? encodedFile, EncodingProfile? profile = null,
        string? baseDocumentName = null)
    {
        _template = options.Template.Trim();
        var codec = profile?.Kind.ToShortName() ?? "";
        var preset = profile?.Preset ?? "";
        _textFields.Add("document", baseDocumentName ?? "");
        _textFields.Add("source", Path.GetFileNameWithoutExtension(sourceFile) ?? "");
        _textFields.Add("encode", Path.GetFileNameWithoutExtension(encodedFile) ?? "");
        _textFields.Add("codec", codec);
        _textFields.Add("preset", preset);
        _textFields.Add("tune", profile?.Tune ?? "");
        _textFields.Add("args", profile?.AdditionalArguments ?? "");

        // Match the encoded file name once per export. Both sides of a comparison share these captures.
        var capturedParameters = "";
        if (!string.IsNullOrWhiteSpace(options.Pattern))
        {
            var regex = new Regex(options.Pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            var match = regex.Match(_textFields["encode"]);
            capturedParameters = match.Groups["params"].Value;
            foreach (var group in regex.GetGroupNames().Where(name => !char.IsAsciiDigit(name[0]) && name != "params"))
            {
                _textFields.TryAdd(group, match.Groups[group].Value);
            }
        }

        _textFields.Add("params", !string.IsNullOrWhiteSpace(options.Parameters)
            ? options.Parameters.Trim()
            : !string.IsNullOrWhiteSpace(capturedParameters) ? capturedParameters : FormatParameters(profile, codec, preset));

        foreach (Match field in TemplateFields.Matches(_template))
        {
            if (field.Value is "{{" or "}}" || IsNumberField(field.Groups[1].Value))
            {
                continue;
            }

            var name = field.Groups[1].Value;
            if (field.Groups[2].Success || (name is not ("role" or "file") && !_textFields.ContainsKey(name)))
            {
                throw new FormatException(field.Value);
            }
        }
    }

    public string BuildFileName(int frame, int outputIndex, int targetFrame, string role, string displayName)
    {
        var expanded = TemplateFields.Replace(_template, field =>
        {
            var format = field.Groups[2].Success ? field.Groups[2].Value : null;
            return field.Groups[1].Value switch
            {
                "frame" => frame.ToString(format, CultureInfo.InvariantCulture),
                "output" => outputIndex.ToString(format, CultureInfo.InvariantCulture),
                "targetFrame" => targetFrame.ToString(format, CultureInfo.InvariantCulture),
                "role" => role,
                "file" => PreviewComparisonExportCoordinator.StripCompareRolePrefix(displayName),
                "" => field.Value[..1],
                var key => _textFields[key]
            };
        });

        var stem = PreviewComparisonExportCoordinator.SanitizeFileNameSegment(expanded, "").TrimEnd(' ', '.');
        if (stem.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
        {
            stem = PreviewComparisonExportCoordinator.SanitizeFileNameSegment(stem[..^Extension.Length], "").TrimEnd(' ', '.');
        }

        if (string.IsNullOrWhiteSpace(stem))
        {
            throw new FormatException("");
        }

        if (ReservedWindowsName.IsMatch(stem))
        {
            stem = "_" + stem;
        }

        var fileName = WithSuffix(stem, "");
        if (_usedNames.Add(fileName))
        {
            return fileName;
        }

        var key = fileName;
        var number = _nextSuffix.GetValueOrDefault(key, 2);
        do
        {
            fileName = WithSuffix(stem, $"_{number.ToString(CultureInfo.InvariantCulture)}");
            number++;
        }
        while (!_usedNames.Add(fileName));

        _nextSuffix[key] = number;
        return fileName;
    }

    private static bool IsNumberField(string field) => field is "frame" or "targetFrame" or "output";

    private static string WithSuffix(string stem, string suffix)
    {
        var maxStemLength = MaximumNameLength - Extension.Length - suffix.Length;
        if (stem.Length > maxStemLength)
        {
            var length = char.IsHighSurrogate(stem[maxStemLength - 1]) ? maxStemLength - 1 : maxStemLength;
            stem = stem[..length].TrimEnd(' ', '.');
        }

        return stem + suffix + Extension;
    }

    private static string FormatParameters(EncodingProfile? profile, string codec, string preset)
    {
        if (profile is null)
        {
            return "";
        }

        var rateControl = profile.RateControl.ToDisplayLabel().ToLowerInvariant();
        var value = profile.RateControl is RateControlMode.Abr or RateControlMode.Vbr or RateControlMode.TwoPass
            ? (profile.Bitrate ?? 3500).ToString(CultureInfo.InvariantCulture) + "k"
            : profile.Quality.ToString("0.###", CultureInfo.InvariantCulture);
        return string.IsNullOrWhiteSpace(preset) ? $"{codec}-{rateControl}{value}" : $"{codec}-{rateControl}{value}-{preset}";
    }
}
