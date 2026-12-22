using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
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
        var input = new VideoEncodePreflightInput(@"D:\movie.mkv", profile, "--aq-mode 3", string.Empty, false, null, meta);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, EncodePreflightOptions.Default, AppLanguage.Chinese);

        Assert.IsFalse(report.HasIssues);
    }

    [TestMethod]
    public void AnalyzeVideoEncode_WhenDisabled_ReturnsEmpty()
    {
        var profile = CreateX265Profile(profileName: "main");
        var meta = new SourceVideoMetadataSnapshot(3840, 2160, 10, "yuv420p10le", ColorTransfer: "smpte2084");
        var input = new VideoEncodePreflightInput(@"D:\movie.mkv", profile, "--colorprim bt709", string.Empty, false, null, meta);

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
        var input = new VideoEncodePreflightInput(@"D:\movie.mkv", profile, "--aq-mode 3 --colorprim bt709 --colormatrix=bt709", string.Empty, false, null, hdrMeta);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, EncodePreflightOptions.Default, AppLanguage.Chinese);

        Assert.IsTrue(report.Issues.Any(i => i.FixKind == EncodePreflightFixKind.SwitchX265ToMain10));
        Assert.IsTrue(report.Issues.Any(i => i.FixKind == EncodePreflightFixKind.RemoveConflictingColorArgs));

        var cleaned = EncodePreflightAnalyzer.RemoveConflictingSdrColorArguments("--aq-mode 3 --colorprim bt709 --colormatrix=bt709 --no-sao");
        Assert.AreEqual("--aq-mode 3 --no-sao", cleaned);
    }

    [TestMethod]
    public void AnalyzeVideoEncode_DetectsSdrWithHdrUhdParams()
    {
        var profile = CreateX265Profile(profileName: "main10", uhdParams: "--hdr10-opt --repeat-headers");
        var sdrMeta = new SourceVideoMetadataSnapshot(1920, 1080, 10, "yuv420p10le", ColorTransfer: "bt709");
        var input = new VideoEncodePreflightInput(@"D:\anime.mkv", profile, string.Empty, "--hdr10-opt --repeat-headers", false, null, sdrMeta);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, EncodePreflightOptions.Default, AppLanguage.Chinese);

        Assert.IsTrue(report.Issues.Any(i => i.FixKind == EncodePreflightFixKind.ClearUhdParameters));
    }

    [TestMethod]
    public void AnalyzeVideoEncode_DetectsVapourSynthDebugAnd16Bit_AndDisablesManagedSwitches()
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
        var input = new VideoEncodePreflightInput(@"D:\encode.vpy", profile, string.Empty, string.Empty, false, script, null);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, EncodePreflightOptions.Default, AppLanguage.Chinese);

        Assert.IsTrue(report.Issues.Any(i => i.FixKind == EncodePreflightFixKind.DisableVsDebugSwitches));
        Assert.IsTrue(report.Issues.Any(i => i.RuleId == "vs.likely-16bit-output" && i.Severity == EncodePreflightSeverity.HighRisk));

        var fixedScript = EncodePreflightAnalyzer.DisableVapourSynthDebugSwitches(script);
        Assert.IsFalse(VapourSynthSmartScriptEditor.IsSmartSamplingEnabled(fixedScript));
    }

    [TestMethod]
    public void AnalyzeAutoCompression_DetectsForbiddenRateControlAndOversizedProbeRes()
    {
        var meta = new SourceVideoMetadataSnapshot(1920, 1080, 10, "yuv420p10le", ColorTransfer: "bt709");
        var input = new AutoCompressionPreflightInput(
            @"D:\ep01.mkv",
            EncoderKind.SvtAv1,
            "--preset 4 --crf 22 --film-grain 8",
            string.Empty,
            ProbeResolution: "3840x2160",
            SourceMetadata: meta);

        var report = EncodePreflightAnalyzer.AnalyzeAutoCompression(input, EncodePreflightOptions.Default, AppLanguage.Chinese);

        Assert.IsTrue(report.Issues.Any(i => i.FixKind == EncodePreflightFixKind.RemoveAv1anForbiddenArgs));
        Assert.IsTrue(report.Issues.Any(i => i.FixKind == EncodePreflightFixKind.ClearAutoProbeResolution));

        var stripped = EncodePreflightAnalyzer.RemoveAv1anForbiddenArguments("--preset 4 --crf 22 --film-grain 8");
        Assert.AreEqual("--preset 4 --film-grain 8", stripped);
    }

    [TestMethod]
    public void VideoOutputContract_WhenIgnorePreflightChecksTrue_AllowsSpecialCombinations()
    {
        var profile = CreateX265Profile(profileName: "main10");
        var source = new SourceVideoInfo(1920, 1080, 1000, 10, 24000, 1001, "yuv444p10le");

        var forcedContract = VideoOutputContract.Resolve(profile, source, ignorePreflightChecks: true);

        Assert.AreEqual(EncoderKind.X265, forcedContract.Kind);
        Assert.AreEqual("444", forcedContract.Chroma);
    }

    [TestMethod]
    public void AnalyzeVideoEncode_SemiPlanarYuv_IsNotMisclassifiedAsRgb()
    {
        var profile = CreateX265Profile(profileName: "main10");
        foreach (var pixFmt in new[] { "nv12", "p010le", "p016le" })
        {
            var meta = new SourceVideoMetadataSnapshot(1920, 1080, 10, pixFmt, ColorTransfer: "bt709");
            var input = new VideoEncodePreflightInput(@"D:\movie.mkv", profile, string.Empty, string.Empty, false, null, meta);
            var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, EncodePreflightOptions.Default, AppLanguage.Chinese);

            Assert.IsFalse(report.Issues.Any(i => i.RuleId == "format.rgb-y4m"), $"Unexpected RGB warning for {pixFmt}");
            Assert.AreEqual("420", VideoOutputContract.ChromaOf(pixFmt));
        }
    }

    [TestMethod]
    public void AnalyzeVideoEncode_SvtAv1HdrWithBt709ColorPrimaries_DetectsAndCleans()
    {
        var profile = new EncodingProfile(
            EncoderKind.SvtAv1, "Test", "", "6", "", "main",
            RateControlMode.Crf, 24, null, "mkv", "--color-primaries bt709 --film-grain 4", "");
        var hdrMeta = new SourceVideoMetadataSnapshot(3840, 2160, 10, "yuv420p10le", ColorTransfer: "smpte2084");
        var input = new VideoEncodePreflightInput(@"D:\hdr.mkv", profile, "--color-primaries bt709 --film-grain 4", string.Empty, false, null, hdrMeta);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, EncodePreflightOptions.Default, AppLanguage.English);

        Assert.IsTrue(report.Issues.Any(i => i.FixKind == EncodePreflightFixKind.RemoveConflictingColorArgs));
        Assert.AreEqual("--film-grain 4", EncodePreflightAnalyzer.RemoveConflictingSdrColorArguments("--color-primaries bt709 --film-grain 4"));
    }

    [TestMethod]
    public void AnalyzeVideoEncode_WhenSuppressConstraintDuplicatesTrue_SkipsOverlappingConstraintWarnings()
    {
        var profile = CreateX265Profile(profileName: "main10");
        var input = new VideoEncodePreflightInput(
            @"D:\movie.mkv",
            profile,
            "--sao --no-sao",
            string.Empty,
            false,
            null,
            null,
            SuppressConstraintDuplicates: true);

        var report = EncodePreflightAnalyzer.AnalyzeVideoEncode(input, EncodePreflightOptions.Default, AppLanguage.Chinese);

        Assert.IsFalse(report.Issues.Any(i => i.RuleId == "args.conflict"));
    }

    private static EncodingProfile CreateX265Profile(string profileName, string uhdParams = "") =>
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
            string.Empty,
            uhdParams);
}
