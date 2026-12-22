using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FlowEncode.Domain;

public sealed record OutputNamingValues(
    string Name = "",
    string Resolution = "",
    string Hdr = "",
    string BitDepth = "",
    string Encoder = "",
    string Quality = "")
{
    public string Get(string placeholder) => placeholder.ToLowerInvariant() switch
    {
        "name" => Name,
        "res" => Resolution,
        "hdr" => Hdr,
        "bitdepth" => BitDepth,
        "encoder" => Encoder,
        "quality" => Quality,
        _ => string.Empty
    };
}

public enum OutputNamingTemplateErrorKind
{
    None,
    EmptyTemplate,
    ContainsPathSeparator,
    UnclosedBrace,
    UnexpectedClosingBrace,
    UnknownPlaceholder,
    EmptyRenderedName
}

public sealed record OutputNamingValidationResult(
    bool IsValid,
    OutputNamingTemplateErrorKind ErrorKind = OutputNamingTemplateErrorKind.None,
    string? ErrorToken = null);

public static class OutputNamingTemplate
{
    public const string CompactPreset = "{name}-{encoder}-{quality}";
    public const string StandardPreset = "{name}.{res}.{hdr}.{bitdepth}.{encoder}.{quality}";
    public static readonly string[] Placeholders = ["name", "res", "hdr", "bitdepth", "encoder", "quality"];

    private const int MaximumFileNameLength = 220;
    private static readonly HashSet<string> PlaceholderSet = new(Placeholders, StringComparer.OrdinalIgnoreCase);
    private static readonly char[] Separators = ['.', ' ', '_', '-'];
    private static readonly Regex ReservedWindowsName = new(
        @"^(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[1-9¹²³])(?: *\.|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private sealed record Part(bool IsField, string Text);

    public static OutputNamingValidationResult Validate(string? template)
    {
        var parsed = Parse(template, out var errorKind, out var errorToken);
        return parsed is null
            ? new OutputNamingValidationResult(false, errorKind, errorToken)
            : new OutputNamingValidationResult(true);
    }

    public static bool UsesSourceProbeVariables(string? template)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            return false;
        }

        var parts = Parse(template, out _, out _);
        if (parts is null)
        {
            return false;
        }

        foreach (var part in parts)
        {
            if (part.IsField && part.Text is "res" or "hdr" or "bitdepth")
            {
                return true;
            }
        }

        return false;
    }

    public static bool TryRenderFileName(
        string? template,
        OutputNamingValues values,
        string extension,
        out string fileName,
        out OutputNamingValidationResult validation)
    {
        fileName = string.Empty;
        var parts = Parse(template, out var errorKind, out var errorToken);
        if (parts is null)
        {
            validation = new OutputNamingValidationResult(false, errorKind, errorToken);
            return false;
        }

        var stem = RenderBase(parts, values);
        if (string.IsNullOrWhiteSpace(stem))
        {
            validation = new OutputNamingValidationResult(false, OutputNamingTemplateErrorKind.EmptyRenderedName);
            return false;
        }

        var normalizedExt = NormalizeExtension(extension);
        if (stem.EndsWith($".{normalizedExt}", StringComparison.OrdinalIgnoreCase))
        {
            stem = stem[..^(normalizedExt.Length + 1)].TrimEnd('.', ' ');
        }

        if (string.IsNullOrWhiteSpace(stem))
        {
            validation = new OutputNamingValidationResult(false, OutputNamingTemplateErrorKind.EmptyRenderedName);
            return false;
        }

        if (ReservedWindowsName.IsMatch(stem))
        {
            stem = "_" + stem;
        }

        var maxStemLength = Math.Max(16, MaximumFileNameLength - normalizedExt.Length - 1);
        if (stem.Length > maxStemLength)
        {
            var length = char.IsHighSurrogate(stem[maxStemLength - 1]) ? maxStemLength - 1 : maxStemLength;
            stem = stem[..length].TrimEnd('.', ' ');
        }

        fileName = $"{stem}.{normalizedExt}";
        validation = new OutputNamingValidationResult(true);
        return true;
    }

    public static string ResolveResolutionLabel(int width, int height)
    {
        if (width <= 0 && height <= 0)
        {
            return string.Empty;
        }

        if (width >= 7600 || height >= 4200) return "4320p";
        if (width >= 3700 || height >= 2050) return "2160p";
        if (width >= 2500 || height >= 1400) return "1440p";
        if (width >= 1860 || height >= 1020) return "1080p";
        if (width >= 1220 || height >= 680) return "720p";
        if (height >= 560) return "576p";
        if (height >= 460) return "480p";
        return height > 0 ? $"{height.ToString(CultureInfo.InvariantCulture)}p" : string.Empty;
    }

    public static string ResolveHdrLabel(SourceVideoMetadataSnapshot? source)
    {
        if (source is null)
        {
            return string.Empty;
        }

        var transfer = source.ColorTransfer?.Trim().ToLowerInvariant() ?? string.Empty;
        if (transfer is "smpte2084" or "pq" or "smpte st 2084" or "st 2084" or "16")
        {
            return "HDR10";
        }

        if (transfer is "arib-std-b67" or "hlg" or "18")
        {
            return "HLG";
        }

        if (!string.IsNullOrWhiteSpace(source.MasteringDisplay) || !string.IsNullOrWhiteSpace(source.ContentLightLevel))
        {
            return "HDR10";
        }

        return string.Empty;
    }

    public static string ResolveBitDepthLabel(EncodingProfile? profile, SourceVideoMetadataSnapshot? source)
    {
        int? effectiveDepth = null;
        if (profile is not null)
        {
            var defaultDepth = profile.Kind == EncoderKind.SvtAv1
                ? 10
                : source?.BitDepth is > 0 ? source.BitDepth : (int?)null;
            effectiveDepth = EncoderCliParameters.ResolveOutputDepth(profile, defaultDepth);
            if (!effectiveDepth.HasValue)
            {
                var p = profile.Profile?.Trim().ToLowerInvariant() ?? string.Empty;
                if (p is "main10" or "high10")
                {
                    effectiveDepth = 10;
                }
                else if (p is "main12")
                {
                    effectiveDepth = 12;
                }
                else if (p is "baseline" or "main" or "high")
                {
                    effectiveDepth = 8;
                }
            }
        }

        effectiveDepth ??= source?.BitDepth is > 0 ? source.BitDepth : null;
        return effectiveDepth is > 0 ? $"{effectiveDepth.Value.ToString(CultureInfo.InvariantCulture)}bit" : string.Empty;
    }

    public static string ResolveAutoCompressionBitDepthLabel(EncoderKind kind, string? videoParameters, SourceVideoMetadataSnapshot? source)
    {
        var profile = new EncodingProfile(kind, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, RateControlMode.Crf, 0, null, "mkv", videoParameters ?? string.Empty, string.Empty);
        var defaultDepth = kind == EncoderKind.X264 && (source?.BitDepth ?? 8) < 10 ? 8 : 10;
        var depth = EncoderCliParameters.ResolveOutputDepth(profile, defaultDepth) ?? defaultDepth;
        return $"{depth.ToString(CultureInfo.InvariantCulture)}bit";
    }

    public static string FormatQualityToken(EncodingProfile? profile)
    {
        if (profile is null)
        {
            return string.Empty;
        }

        return profile.RateControl switch
        {
            RateControlMode.Crf => $"crf{FormatNumber(profile.Quality)}",
            RateControlMode.Qp or RateControlMode.Cq => $"qp{FormatNumber(profile.Quality)}",
            RateControlMode.TwoPass => $"2pass{(profile.Bitrate ?? 3500).ToString(CultureInfo.InvariantCulture)}k",
            RateControlMode.Abr or RateControlMode.Vbr => $"{(profile.Bitrate ?? 3500).ToString(CultureInfo.InvariantCulture)}k",
            _ => string.Empty
        };
    }

    public static string FormatEncoderToken(EncoderKind kind) => kind switch
    {
        EncoderKind.X264 => "x264",
        EncoderKind.X265 => "x265",
        EncoderKind.SvtAv1 => "av1",
        _ => kind.ToString().ToLowerInvariant()
    };

    private static string FormatNumber(double value) =>
        Math.Max(0, value)
            .ToString("0.0##", CultureInfo.InvariantCulture)
            .TrimEnd('0')
            .TrimEnd('.');

    private static string NormalizeExtension(string? extension)
    {
        var trimmed = extension?.Trim().TrimStart('.');
        return string.IsNullOrWhiteSpace(trimmed) ? "mkv" : trimmed;
    }

    private static List<Part>? Parse(string? template, out OutputNamingTemplateErrorKind errorKind, out string? errorToken)
    {
        errorKind = OutputNamingTemplateErrorKind.None;
        errorToken = null;

        if (string.IsNullOrWhiteSpace(template))
        {
            errorKind = OutputNamingTemplateErrorKind.EmptyTemplate;
            return null;
        }

        var text = template.Trim();
        if (text.IndexOfAny(['/', '\\']) >= 0)
        {
            errorKind = OutputNamingTemplateErrorKind.ContainsPathSeparator;
            return null;
        }

        var parts = new List<Part>();
        var literal = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '{')
            {
                var field = new StringBuilder();
                var closed = false;
                while (++i < text.Length)
                {
                    var next = text[i];
                    if (next == '}')
                    {
                        closed = true;
                        break;
                    }

                    if (next == '{')
                    {
                        errorKind = OutputNamingTemplateErrorKind.UnclosedBrace;
                        return null;
                    }

                    field.Append(next);
                }

                if (!closed)
                {
                    errorKind = OutputNamingTemplateErrorKind.UnclosedBrace;
                    return null;
                }

                var name = field.ToString().Trim().ToLowerInvariant();
                if (!PlaceholderSet.Contains(name))
                {
                    errorKind = OutputNamingTemplateErrorKind.UnknownPlaceholder;
                    errorToken = name;
                    return null;
                }

                if (literal.Length > 0)
                {
                    parts.Add(new Part(false, literal.ToString()));
                    literal.Clear();
                }

                parts.Add(new Part(true, name));
            }
            else if (c == '}')
            {
                errorKind = OutputNamingTemplateErrorKind.UnexpectedClosingBrace;
                return null;
            }
            else
            {
                literal.Append(c);
            }
        }

        if (literal.Length > 0)
        {
            parts.Add(new Part(false, literal.ToString()));
        }

        return parts;
    }

    private static string RenderBase(List<Part> parts, OutputNamingValues values)
    {
        var items = new List<(int Kind, string Text)>(parts.Count); // 0=Text, 1=Value, 2=Empty
        var anyEmpty = false;
        foreach (var part in parts)
        {
            if (!part.IsField)
            {
                items.Add((0, Sanitize(part.Text)));
            }
            else
            {
                var value = Sanitize(values.Get(part.Text));
                if (string.IsNullOrWhiteSpace(value))
                {
                    items.Add((2, string.Empty));
                    anyEmpty = true;
                }
                else
                {
                    items.Add((1, value));
                }
            }
        }

        var done = new List<(int Kind, string Text)>();
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Kind == 2)
            {
                var left = string.Empty;
                if (done.Count > 0 && done[^1].Kind == 0)
                {
                    var text = done[^1].Text;
                    var kept = text.TrimEnd(Separators).Length;
                    left = text[kept..];
                    done[^1] = (0, text[..kept]);
                }

                var right = string.Empty;
                if (i + 1 < items.Count && items[i + 1].Kind == 0)
                {
                    var text = items[i + 1].Text;
                    var cut = text.Length - text.TrimStart(Separators).Length;
                    right = text[..cut];
                    items[i + 1] = (0, text[cut..]);
                }

                var merged = string.IsNullOrEmpty(left) ? right : left;
                if (merged.Length > 0)
                {
                    done.Add((0, merged));
                }
            }
            else if (item.Kind == 0 && item.Text.Length == 0)
            {
            }
            else
            {
                done.Add(item);
            }
        }

        if (anyEmpty)
        {
            for (var i = 0; i < done.Count; i++)
            {
                if (done[i].Kind != 0) break;
                var trimmed = done[i].Text.TrimStart(Separators);
                done[i] = (0, trimmed);
                if (trimmed.Length > 0) break;
            }

            for (var i = done.Count - 1; i >= 0; i--)
            {
                if (done[i].Kind != 0) break;
                var trimmed = done[i].Text.TrimEnd(Separators);
                done[i] = (0, trimmed);
                if (trimmed.Length > 0) break;
            }
        }

        var sb = new StringBuilder();
        foreach (var item in done)
        {
            if (item.Kind is 0 or 1)
            {
                sb.Append(item.Text);
            }
        }

        return sb.ToString().TrimEnd('.', ' ');
    }

    private static string Sanitize(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            sb.Append(c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*' || char.IsControl(c) ? '_' : c);
        }

        return sb.ToString();
    }
}
