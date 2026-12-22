using System.Globalization;

namespace FlowEncode.Domain;

internal static class AutoCompressionOutputPathPlanner
{
    public static string BuildOutputPath(
        string sourcePath,
        string outputDirectory,
        EncoderKind encoderKind,
        AutoCompressionMetric metric,
        double targetQuality)
    {
        return BuildOutputPath(sourcePath, outputDirectory, encoderKind, metric, targetQuality, outputNamingTemplate: null, videoParameters: null, sourceMetadata: null);
    }

    public static string BuildOutputPath(
        string sourcePath,
        string outputDirectory,
        EncoderKind encoderKind,
        AutoCompressionMetric metric,
        double targetQuality,
        string? outputNamingTemplate,
        string? videoParameters = null,
        SourceVideoMetadataSnapshot? sourceMetadata = null)
    {
        var fileName = Path.GetFileNameWithoutExtension(sourcePath);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            fileName = EncodingOutputPathPlanner.DefaultBaseFileName;
        }

        if (!string.IsNullOrWhiteSpace(outputNamingTemplate))
        {
            var values = new OutputNamingValues(
                Name: fileName,
                Resolution: sourceMetadata?.ResolutionLabel ?? string.Empty,
                Hdr: sourceMetadata?.HdrLabel ?? string.Empty,
                BitDepth: OutputNamingTemplate.ResolveAutoCompressionBitDepthLabel(encoderKind, videoParameters, sourceMetadata),
                Encoder: OutputNamingTemplate.FormatEncoderToken(encoderKind),
                Quality: FormatTemplateQualityToken(metric, targetQuality));

            if (OutputNamingTemplate.TryRenderFileName(outputNamingTemplate, values, "mkv", out var renderedFileName, out _))
            {
                return Path.Combine(outputDirectory, renderedFileName);
            }
        }

        return Path.Combine(
            outputDirectory,
            $"{fileName}.{GetEncoderToken(encoderKind)}.{GetMetricToken(metric)}{FormatQualityToken(targetQuality)}.mkv");
    }

    internal static string GetMetricToken(AutoCompressionMetric metric)
    {
        return metric switch
        {
            AutoCompressionMetric.Vmaf => "vmaf",
            AutoCompressionMetric.Ssimulacra2 => "ssimulacra2",
            AutoCompressionMetric.ButteraugliInf => "butteraugliinf",
            AutoCompressionMetric.Butteraugli3 => "butteraugli3",
            AutoCompressionMetric.Xpsnr => "xpsnr",
            AutoCompressionMetric.XpsnrWeighted => "xpsnrw",
            _ => "metric"
        };
    }

    private static string GetEncoderToken(EncoderKind encoderKind)
    {
        return encoderKind switch
        {
            EncoderKind.X264 => "x264",
            EncoderKind.X265 => "x265",
            EncoderKind.SvtAv1 => "av1",
            _ => "encode"
        };
    }

    private static string FormatTemplateQualityToken(AutoCompressionMetric metric, double targetQuality)
    {
        var score = FormatQualityToken(targetQuality);
        return metric switch
        {
            AutoCompressionMetric.Vmaf => $"vmaf{score}",
            AutoCompressionMetric.Ssimulacra2 => $"ssimu2-{score}",
            AutoCompressionMetric.ButteraugliInf => $"butteraugli-inf-{score}",
            AutoCompressionMetric.Butteraugli3 => $"butteraugli-3-{score}",
            AutoCompressionMetric.Xpsnr => $"xpsnr{score}",
            AutoCompressionMetric.XpsnrWeighted => $"xpsnrw{score}",
            _ => $"metric-{score}"
        };
    }

    private static string FormatQualityToken(double targetQuality)
    {
        var token = Math.Max(0, targetQuality).ToString("0.###", CultureInfo.InvariantCulture);
        return token.Replace(".", "p", StringComparison.Ordinal);
    }
}
