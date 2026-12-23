using FlowEncode.Application;
using FlowEncode.Domain;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class EncodePreflightAnalyzerTests
{
    [TestMethod]
    public void AnalyzeVideoEncode_WhenClean_ReturnsEmpty()
    {
        var profile = CreateX265Profile(profileName: "main10");
        var meta = new SourceVideoMetadataSnapshot(1920, 1080, 10, "yuv420p10le", ColorTransfer: "bt709");
        var input = new VideoEncodePreflightInput(@"D:\movie.mkv", profile, "--aq-mode 3", string.Empty, null, meta);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, EncodePreflightOptions.Default, AppLanguage.Chinese);

        Assert.IsFalse(report.HasIssues);
    }

    [TestMethod]
    public void AnalyzeVideoEncode_WhenDisabled_ReturnsEmpty()
    {
        var profile = CreateX265Profile(profileName: "main");
        var meta = new SourceVideoMetadataSnapshot(3840, 2160, 10, "yuv420p10le", ColorTransfer: "smpte2084");
        var input = new VideoEncodePreflightInput(@"D:\movie.mkv", profile, "--colorprim bt709", string.Empty, null, meta);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(
            input,
            EncodePreflightOptions.Default with { Enabled = false },
            AppLanguage.Chinese);

        Assert.IsFalse(report.HasIssues);
    }

    [TestMethod]
    public void AnalyzeVideoEncode_DetectsHdr8BitAndBt709Leftover_AndAutoFixResolves()
    {
        var profile = CreateX265Profile(profileName: "main");
        var hdrMeta = new SourceVideoMetadataSnapshot(3840, 2160, 10, "yuv420p10le", ColorTransfer: "smpte2084");
        var input = new VideoEncodePreflightInput(@"D:\movie.mkv", profile, "--aq-mode 3 --colorprim bt709 --colormatrix=bt709", string.Empty, null, hdrMeta);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, EncodePreflightOptions.Default, AppLanguage.Chinese);

        Assert.IsTrue(report.Issues.Any(i => i.RuleId == "color.hdr-8bit-profile" && i.FixKind == EncodePreflightFixKind.SwitchX265ToMain10));
        Assert.IsTrue(report.Issues.Any(i => i.RuleId == "color.hdr-bt709-conflict" && i.FixKind == EncodePreflightFixKind.RemoveConflictingColorArgs));

        var cleaned = EncodePreflightAnalyzer.RemoveConflictingSdrColorArguments("--aq-mode 3 --colorprim bt709 --colormatrix=bt709 --no-sao");
        Assert.AreEqual("--aq-mode 3 --no-sao", cleaned);
    }

    [TestMethod]
    public void AnalyzeVideoEncode_DetectsSdrWithHdrParamsInEitherUhdOrAdditionalArgs()
    {
        var sdrMeta = new SourceVideoMetadataSnapshot(1920, 1080, 10, "yuv420p10le", ColorTransfer: "bt709");

        var uhdProfile = CreateX265Profile(profileName: "main10", uhdParams: "--hdr10-opt --repeat-headers");
        var uhdInput = new VideoEncodePreflightInput(@"D:\anime.mkv", uhdProfile, string.Empty, "--hdr10-opt --repeat-headers", null, sdrMeta);
        var uhdReport = EncodePreflightAnalyzer.AnalyzeVideoEncode(uhdInput, EncodePreflightOptions.Default, AppLanguage.Chinese);
        Assert.IsTrue(uhdReport.Issues.Any(i => i.RuleId == "color.sdr-hdr-uhd-leftover" && i.FixKind == EncodePreflightFixKind.ClearHdrLeftoverArgs));

        var customArgsProfile = CreateX265Profile(profileName: "main10", additionalArgs: "--aq-mode 3 --hdr10-opt --max-cll 1000,400");
        var customInput = new VideoEncodePreflightInput(@"D:\anime.mkv", customArgsProfile, "--aq-mode 3 --hdr10-opt --max-cll 1000,400", string.Empty, null, sdrMeta);
        var customReport = EncodePreflightAnalyzer.AnalyzeVideoEncode(customInput, EncodePreflightOptions.Default, AppLanguage.Chinese);
        Assert.IsTrue(customReport.Issues.Any(i => i.RuleId == "color.sdr-hdr-uhd-leftover" && i.FixKind == EncodePreflightFixKind.ClearHdrLeftoverArgs));

        var cleaned = EncodePreflightAnalyzer.RemoveHdrLeftoverArguments("--aq-mode 3 --hdr10-opt --max-cll 1000,400 --no-sao");
        Assert.AreEqual("--aq-mode 3 --no-sao", cleaned);
    }

    [TestMethod]
    public void AnalyzeVideoEncode_DetectsVapourSynthDebugSwitches_AndDisablesManagedSwitches()
    {
        const string script = """
            from vstools import core, depth
            import awsmfunc as awf
            src = core.std.BlankClip(width=1920, height=1080)
            src = depth(src, 16)
            sample_enabled = True  # [FlowEncode Smart Sampling]
            sample = src
            if sample_enabled:
                sample = awf.SelectRangeEvery(src, every=3000, length=100)
            sample.set_output()
            """;

        var profile = CreateX265Profile(profileName: "main10");
        var input = new VideoEncodePreflightInput(@"D:\encode.vpy", profile, string.Empty, string.Empty, script, null);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, EncodePreflightOptions.Default, AppLanguage.Chinese);

        Assert.IsTrue(report.Issues.Any(i => i.RuleId == "vs.managed-debug-switches" && i.FixKind == EncodePreflightFixKind.DisableVsDebugSwitches));
        Assert.IsFalse(report.Issues.Any(i => i.RuleId == "vs.likely-16bit-output"));

        var fixedScript = EncodePreflightAnalyzer.DisableVapourSynthDebugSwitches(script);
        Assert.IsFalse(VapourSynthSmartScriptEditor.IsSmartSamplingEnabled(fixedScript));
    }

    [TestMethod]
    public void AnalyzeAutoCompression_DetectsOversizedProbeResAndHdrLeftovers_AndRateControlHelperStripsFlags()
    {
        var meta = new SourceVideoMetadataSnapshot(1920, 1080, 10, "yuv420p10le", ColorTransfer: "bt709");
        var input = new AutoCompressionPreflightInput(
            @"D:\ep01.mkv",
            EncoderKind.SvtAv1,
            "--preset 4 --hdr10-opt --film-grain 8",
            string.Empty,
            ProbeResolution: "3840x2160",
            SourceMetadata: meta);

        var report = EncodePreflightAnalyzer.AnalyzeAutoCompression(input, EncodePreflightOptions.Default, AppLanguage.Chinese);

        Assert.IsTrue(report.Issues.Any(i => i.FixKind == EncodePreflightFixKind.ClearAutoProbeResolution));
        Assert.IsTrue(report.Issues.Any(i => i.FixKind == EncodePreflightFixKind.ClearHdrLeftoverArgs));

        Assert.IsTrue(EncodePreflightAnalyzer.HasAv1anForbiddenRateControlArgs("--preset 4 --crf 22 --film-grain 8"));
        var stripped = EncodePreflightAnalyzer.RemoveAv1anForbiddenArguments("--preset 4 --crf 22 --film-grain 8");
        Assert.AreEqual("--preset 4 --film-grain 8", stripped);
    }

    [TestMethod]
    public void VideoFormatCompatibility_ValidatesHardPipelineConstraints_AndResolvesSemiPlanarYuv()
    {
        var x265Main10 = CreateX265Profile(profileName: "main10");
        var svtProfile = new EncodingProfile(
            EncoderKind.SvtAv1, "Test", "", "6", "", "main",
            RateControlMode.Crf, 24, null, "mkv", string.Empty, string.Empty);

        foreach (var pixFmt in new[] { "nv12", "p010le", "p016le" })
        {
            Assert.AreEqual("420", PixelFormatChroma.Resolve(pixFmt));
            var meta = new SourceVideoMetadataSnapshot(1920, 1080, 10, pixFmt, ColorTransfer: "bt709");
            Assert.IsNull(VideoFormatCompatibility.GetVideoEncodeFormatError(x265Main10, meta, AppLanguage.Chinese));
        }

        var rgbMeta = new SourceVideoMetadataSnapshot(1920, 1080, 8, "RGB24");
        Assert.IsNotNull(VideoFormatCompatibility.GetVideoEncodeFormatError(x265Main10, rgbMeta, AppLanguage.Chinese));
        Assert.IsNotNull(VideoFormatCompatibility.GetAutoCompressionFormatError(EncoderKind.X265, rgbMeta, AppLanguage.Chinese));

        var yuv444Meta = new SourceVideoMetadataSnapshot(1920, 1080, 10, "YUV444P10");
        Assert.IsNotNull(VideoFormatCompatibility.GetVideoEncodeFormatError(x265Main10, yuv444Meta, AppLanguage.Chinese));
        Assert.IsNotNull(VideoFormatCompatibility.GetVideoEncodeFormatError(svtProfile, yuv444Meta, AppLanguage.Chinese));

        var yuv8BitMeta = new SourceVideoMetadataSnapshot(1920, 1080, 8, "YUV420P8");
        Assert.IsNotNull(VideoFormatCompatibility.GetVideoEncodeFormatError(svtProfile, yuv8BitMeta, AppLanguage.Chinese));
        Assert.IsNotNull(VideoFormatCompatibility.GetAutoCompressionFormatError(EncoderKind.SvtAv1, yuv8BitMeta, AppLanguage.Chinese));
    }

    [TestMethod]
    public void AnalyzeVideoEncode_SvtAv1HdrWithBt709ColorPrimaries_DetectsAndCleans()
    {
        var profile = new EncodingProfile(
            EncoderKind.SvtAv1, "Test", "", "6", "", "main",
            RateControlMode.Crf, 24, null, "mkv", "--color-primaries bt709 --film-grain 4", "");
        var hdrMeta = new SourceVideoMetadataSnapshot(3840, 2160, 10, "yuv420p10le", ColorTransfer: "smpte2084");
        var input = new VideoEncodePreflightInput(@"D:\hdr.mkv", profile, "--color-primaries bt709 --film-grain 4", string.Empty, null, hdrMeta);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, EncodePreflightOptions.Default, AppLanguage.English);

        Assert.IsTrue(report.Issues.Any(i => i.FixKind == EncodePreflightFixKind.RemoveConflictingColorArgs));
        Assert.AreEqual("--film-grain 4", EncodePreflightAnalyzer.RemoveConflictingSdrColorArguments("--color-primaries bt709 --film-grain 4"));
    }

    [TestMethod]
    public void AnalyzeVideoEncode_UnguardedVsviewImport_EmitsHighRiskIssue()
    {
        var profile = CreateX265Profile(profileName: "main10");
        var script = "from vsview import set_output\nimport vapoursynth as vs\nclip = vs.core.std.BlankClip()\nset_output(clip, 'Final')";
        var input = new VideoEncodePreflightInput(
            @"D:\script.vpy",
            profile,
            string.Empty,
            string.Empty,
            script,
            null);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, EncodePreflightOptions.Default, AppLanguage.Chinese);

        Assert.IsTrue(report.Issues.Any(i => i.RuleId == "vs.unguarded-vsview-import" && i.Severity == EncodePreflightSeverity.HighRisk));
        Assert.IsFalse(report.Issues.Any(i => i.RuleId == "vs.multiple-outputs"));
    }

    [TestMethod]
    public void AnalyzeVideoEncode_PanelOverrideArgs_DetectsAndStrips()
    {
        var profile = CreateX265Profile(profileName: "main10");
        var input = new VideoEncodePreflightInput(@"D:\movie.mkv", profile, "--crf 18 --aq-mode 3", string.Empty);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, EncodePreflightOptions.Default, AppLanguage.Chinese);

        Assert.IsTrue(report.Issues.Any(i => i.RuleId == "args.panel-override" && i.FixKind == EncodePreflightFixKind.RemoveOverriddenPanelArgs));
        Assert.AreEqual("--aq-mode 3", EncodePreflightAnalyzer.RemovePanelOverrideArguments("--crf 18 --aq-mode 3"));
    }

    private static EncodingProfile CreateX265Profile(string profileName, string uhdParams = "", string additionalArgs = "") =>
        new(
            EncoderKind.X265,
            "Test",
            string.Empty,
            "slow",
            string.Empty,
            profileName,
            RateControlMode.Crf,
            18,
            null,
            "mkv",
            additionalArgs,
            uhdParams);
}
