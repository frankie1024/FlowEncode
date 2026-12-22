using FlowEncode.Domain;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class OutputNamingTemplateTests
{
    [TestMethod]
    public void TryRenderFileName_WhenHdrSource_RendersAllSixVariables()
    {
        var values = new OutputNamingValues(
            Name: "Dune.Part.Two",
            Resolution: "2160p",
            Hdr: "HDR10",
            BitDepth: "10bit",
            Encoder: "x265",
            Quality: "crf17.5");

        var ok = OutputNamingTemplate.TryRenderFileName(
            OutputNamingTemplate.StandardPreset,
            values,
            "mkv",
            out var fileName,
            out var validation);

        Assert.IsTrue(ok);
        Assert.IsTrue(validation.IsValid);
        Assert.AreEqual("Dune.Part.Two.2160p.HDR10.10bit.x265.crf17.5.mkv", fileName);
    }

    [TestMethod]
    public void TryRenderFileName_WhenSdrSource_OmitsHdrAndCollapsesAdjacentSeparator()
    {
        var values = new OutputNamingValues(
            Name: "Frieren_EP01",
            Resolution: "1080p",
            Hdr: string.Empty,
            BitDepth: "10bit",
            Encoder: "x265",
            Quality: "crf18");

        var ok = OutputNamingTemplate.TryRenderFileName(
            OutputNamingTemplate.StandardPreset,
            values,
            "mkv",
            out var fileName,
            out _);

        Assert.IsTrue(ok);
        Assert.AreEqual("Frieren_EP01.1080p.10bit.x265.crf18.mkv", fileName);
    }

    [TestMethod]
    public void ResolveResolutionLabel_HandlesCroppedLetterboxFrames()
    {
        Assert.AreEqual("2160p", OutputNamingTemplate.ResolveResolutionLabel(3840, 1600));
        Assert.AreEqual("1080p", OutputNamingTemplate.ResolveResolutionLabel(1920, 800));
        Assert.AreEqual("720p", OutputNamingTemplate.ResolveResolutionLabel(1280, 540));
    }

    [TestMethod]
    public void ResolveHdrLabel_OnlyReturnsTagForHdrSources()
    {
        var hdr10 = new SourceVideoMetadataSnapshot(3840, 2160, 10, "yuv420p10le", ColorTransfer: "smpte2084");
        var hlg = new SourceVideoMetadataSnapshot(3840, 2160, 10, "yuv420p10le", ColorTransfer: "arib-std-b67");
        var sdr = new SourceVideoMetadataSnapshot(1920, 1080, 10, "yuv420p10le", ColorTransfer: "bt709");

        Assert.AreEqual("HDR10", OutputNamingTemplate.ResolveHdrLabel(hdr10));
        Assert.AreEqual("HLG", OutputNamingTemplate.ResolveHdrLabel(hlg));
        Assert.AreEqual(string.Empty, OutputNamingTemplate.ResolveHdrLabel(sdr));
    }

    [TestMethod]
    public void Validate_RejectsUnknownPlaceholderPathSeparatorAndUnclosedBrace()
    {
        Assert.AreEqual(OutputNamingTemplateErrorKind.UnknownPlaceholder, OutputNamingTemplate.Validate("{name}.{foo}").ErrorKind);
        Assert.AreEqual(OutputNamingTemplateErrorKind.ContainsPathSeparator, OutputNamingTemplate.Validate("{name}/{encoder}").ErrorKind);
        Assert.AreEqual(OutputNamingTemplateErrorKind.UnclosedBrace, OutputNamingTemplate.Validate("{name-{encoder}").ErrorKind);
        Assert.AreEqual(OutputNamingTemplateErrorKind.UnexpectedClosingBrace, OutputNamingTemplate.Validate("{name}}").ErrorKind);
    }

    [TestMethod]
    public void TryRenderFileName_GuardsWindowsReservedNames()
    {
        var values = new OutputNamingValues(Name: "CON");
        var ok = OutputNamingTemplate.TryRenderFileName("{name}", values, "mkv", out var fileName, out _);

        Assert.IsTrue(ok);
        Assert.AreEqual("_CON.mkv", fileName);
    }

    [TestMethod]
    public void EncodingOutputPathPlanner_WithCustomTemplateAndMetadata_UsesAllFields()
    {
        var profile = new EncodingProfile(
            EncoderKind.X265, "Test", "", "slow", "", "main10",
            RateControlMode.Crf, 17.5, null, "mkv", "", "");
        var hdrMeta = new SourceVideoMetadataSnapshot(3840, 1600, 10, "yuv420p10le", ColorTransfer: "smpte2084");

        var path = EncodingOutputPathPlanner.BuildDefaultOutputPath(
            @"D:\src\Movie.mkv",
            @"D:\out",
            profile,
            OutputNamingTemplate.StandardPreset,
            hdrMeta);

        Assert.AreEqual(@"D:\out\Movie.2160p.HDR10.10bit.x265.crf17.5.mkv", path);
    }

    [TestMethod]
    public void AutoCompressionOutputPathPlanner_WithCustomTemplate_RendersSdrCleanly()
    {
        var sdrMeta = new SourceVideoMetadataSnapshot(1920, 1080, 10, "yuv420p10le", ColorTransfer: "bt709");

        var path = AutoCompressionOutputPathPlanner.BuildOutputPath(
            @"D:\src\EP01.mkv",
            @"D:\out",
            EncoderKind.SvtAv1,
            AutoCompressionMetric.Vmaf,
            95,
            OutputNamingTemplate.StandardPreset,
            videoParameters: string.Empty,
            sourceMetadata: sdrMeta);

        Assert.AreEqual(@"D:\out\EP01.1080p.10bit.av1.vmaf95.mkv", path);

        var ssimu2Path = AutoCompressionOutputPathPlanner.BuildOutputPath(
            @"D:\src\EP01.mkv",
            @"D:\out",
            EncoderKind.SvtAv1,
            AutoCompressionMetric.Ssimulacra2,
            82,
            OutputNamingTemplate.CompactPreset,
            videoParameters: string.Empty,
            sourceMetadata: sdrMeta);

        Assert.AreEqual(@"D:\out\EP01-av1-ssimu2-82.mkv", ssimu2Path);
    }

    [TestMethod]
    public void RateControlMode_CqDisplaysAndFormatsAsQp()
    {
        Assert.AreEqual("QP", RateControlMode.Cq.ToDisplayLabel());
        var profile = new EncodingProfile(
            EncoderKind.X264, "Test", "", "slow", "", "high",
            RateControlMode.Cq, 20, null, "mkv", "", "");
        Assert.AreEqual("qp20", OutputNamingTemplate.FormatQualityToken(profile));
    }

    [TestMethod]
    public void NormalizeAppSettings_ResetsInvalidOutputNamingTemplate()
    {
        var normalized = RequestValidation.NormalizeAppSettings(AppSettings.Default with
        {
            OutputNamingTemplate = "{name}.{invalid}"
        });

        Assert.AreEqual(string.Empty, normalized.OutputNamingTemplate);
    }
}
