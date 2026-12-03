using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class LegacyAv1anCliFallbackRunnerTests
{
    [TestMethod]
    [DataRow("natural-cubic-polynomial", "natural-cubicpolynomial")]
    [DataRow("fritschcarlson-pchip", "fritschcarlson-pchip")]
    public void InterpolationSelection_UsesUpstreamRoundPairSyntax(string selection, string expected)
    {
        var request = new AutoCompressionRequest(Guid.NewGuid(), @"D:\input.vpy", @"D:\output.mkv",
            EncoderKind.X264, AutoCompressionMetric.Vmaf, 95, 4, "", "", 2,
            new AutoCompressionSearchProfile(selection, null, null, 1, false));
        var arguments = LegacyAv1anCliFallbackRunner.BuildArgumentParts(request, @"D:\temp", AppLanguage.English, true).ToList();
        Assert.AreEqual(expected, arguments[arguments.IndexOf("--interp-method") + 1]);
    }

    [TestMethod]
    public void GetWorkingDirectory_WhenSourceHasDirectory_UsesSourceDirectory()
    {
        var request = new AutoCompressionRequest(
            Guid.NewGuid(),
            @"D:\YP\mercy\CRFtest.vpy",
            @"D:\YP\mercy\CRFtest.av1.vmaf95.mkv",
            EncoderKind.SvtAv1,
            AutoCompressionMetric.Vmaf,
            95,
            4,
            string.Empty,
            string.Empty,
            null);

        var workingDirectory = LegacyAv1anCliFallbackRunner.GetWorkingDirectory(request, @"E:\cmct_encode\tools\av1an.exe");

        Assert.AreEqual(@"D:\YP\mercy", workingDirectory);
    }

    [TestMethod]
    public void BuildArgumentParts_WithSvtAv1SourceColorAndHdrMetadata_InjectsMetadataIntoVideoParams()
    {
        var request = new AutoCompressionRequest(
            Guid.NewGuid(),
            @"D:\input.vpy",
            @"D:\output.mkv",
            EncoderKind.SvtAv1,
            AutoCompressionMetric.Vmaf,
            95,
            4,
            "--preset 4 --color-range 1",
            string.Empty,
            2);
        var sourceInfo = new SourceVideoInfo(
            3840,
            2160,
            2400,
            10,
            24000,
            1001,
            "YUV420P10",
            ColorRange: "tv",
            ColorPrimaries: "bt2020",
            ColorTransfer: "smpte2084",
            ColorMatrix: "bt2020nc",
            ChromaLocation: "topleft",
            MasteringDisplay: "G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)",
            ContentLightLevel: "1000,400");

        var arguments = LegacyAv1anCliFallbackRunner.BuildArgumentParts(
            request,
            @"D:\temp",
            AppLanguage.English,
            useStructuredProgress: true,
            sourceInfo: sourceInfo).ToList();

        var videoParamsIndex = arguments.IndexOf("--video-params");
        Assert.IsGreaterThanOrEqualTo(0, videoParamsIndex);
        var videoParams = arguments[videoParamsIndex + 1];
        StringAssert.Contains(videoParams, "--color-primaries 9");
        StringAssert.Contains(videoParams, "--transfer-characteristics 16");
        StringAssert.Contains(videoParams, "--matrix-coefficients 9");
        StringAssert.Contains(videoParams, "--chroma-sample-position topleft");
        StringAssert.Contains(videoParams, "--mastering-display G(0.265,0.69)B(0.15,0.06)R(0.68,0.32)WP(0.3127,0.329)L(1000,0.0001)");
        StringAssert.Contains(videoParams, "--content-light 1000,400");
        StringAssert.Contains(videoParams, "--preset 4 --color-range 1");
        Assert.IsFalse(videoParams.Contains("--color-range 0", StringComparison.Ordinal));
    }

    [TestMethod]
    public void BuildArgumentParts_WhenBackendArgumentsHasVideoParams_MergesColorMetadataWithoutDuplicatingOption()
    {
        var request = new AutoCompressionRequest(
            Guid.NewGuid(),
            @"D:\input.vpy",
            @"D:\output.mkv",
            EncoderKind.SvtAv1,
            AutoCompressionMetric.Vmaf,
            95,
            4,
            string.Empty,
            "-v \"--preset 4\"",
            2);
        var sourceInfo = new SourceVideoInfo(
            1920,
            1080,
            2400,
            10,
            24000,
            1001,
            "YUV420P10",
            ColorRange: "tv",
            ColorPrimaries: "bt709",
            ColorTransfer: "bt709",
            ColorMatrix: "bt709");

        var arguments = LegacyAv1anCliFallbackRunner.BuildArgumentParts(
            request,
            @"D:\temp",
            AppLanguage.English,
            useStructuredProgress: true,
            sourceInfo: sourceInfo).ToList();

        Assert.AreEqual(0, arguments.Count(arg => arg.Equals("--video-params", StringComparison.OrdinalIgnoreCase)));
        var shortIndex = arguments.IndexOf("-v");
        Assert.IsGreaterThanOrEqualTo(0, shortIndex);
        var merged = arguments[shortIndex + 1];
        StringAssert.Contains(merged, "--color-range 0");
        StringAssert.Contains(merged, "--color-primaries 1");
        StringAssert.Contains(merged, "--preset 4");
    }
}
