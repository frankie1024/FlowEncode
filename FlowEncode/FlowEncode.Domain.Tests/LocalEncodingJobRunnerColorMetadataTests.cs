using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class LocalEncodingJobRunnerColorMetadataTests
{
    [TestMethod]
    public void BuildEncoderColorMetadataArguments_WithBt2020PqSource_MapsX265Metadata()
    {
        var sourceInfo = CreateSourceInfo(
            colorRange: "tv",
            colorPrimaries: "bt2020",
            colorTransfer: "smpte2084",
            colorMatrix: "bt2020nc");

        var arguments = EncodingCommandBuilder.BuildEncoderColorMetadataArguments(
            EncoderKind.X265,
            sourceInfo,
            additionalArguments: string.Empty,
            x265UhdParameters: string.Empty);

        Assert.AreEqual("--range limited --colorprim bt2020 --transfer smpte2084 --colormatrix bt2020nc", arguments);
    }

    [TestMethod]
    public void BuildEncoderColorMetadataArguments_WithBt2020PqSource_MapsSvtMetadata()
    {
        var sourceInfo = CreateSourceInfo(
            colorRange: "tv",
            colorPrimaries: "bt2020",
            colorTransfer: "smpte2084",
            colorMatrix: "bt2020nc",
            chromaLocation: "left");

        var arguments = EncodingCommandBuilder.BuildEncoderColorMetadataArguments(
            EncoderKind.SvtAv1,
            sourceInfo,
            additionalArguments: string.Empty,
            x265UhdParameters: string.Empty);

        Assert.AreEqual("--color-range 0 --color-primaries 9 --transfer-characteristics 16 --matrix-coefficients 9 --chroma-sample-position left", arguments);
    }

    [TestMethod]
    public void BuildEncoderColorMetadataArguments_WhenUserProvidesSameOption_KeepsUserOverride()
    {
        var sourceInfo = CreateSourceInfo(
            colorRange: "tv",
            colorPrimaries: "bt2020",
            colorTransfer: "smpte2084",
            colorMatrix: "bt2020nc");

        var arguments = EncodingCommandBuilder.BuildEncoderColorMetadataArguments(
            EncoderKind.X265,
            sourceInfo,
            additionalArguments: "--colorprim bt709",
            x265UhdParameters: string.Empty);

        Assert.AreEqual("--range limited --transfer smpte2084 --colormatrix bt2020nc", arguments);
    }

    [TestMethod]
    public void BuildEncoderColorMetadataArguments_WhenX265SignalPresetIsManual_SkipsAutomaticMetadata()
    {
        var sourceInfo = CreateSourceInfo(
            colorRange: "tv",
            colorPrimaries: "bt2020",
            colorTransfer: "smpte2084",
            colorMatrix: "bt2020nc");

        var arguments = EncodingCommandBuilder.BuildEncoderColorMetadataArguments(
            EncoderKind.X265,
            sourceInfo,
            additionalArguments: string.Empty,
            x265UhdParameters: "--video-signal-type-preset BT2100_PQ_YCC");

        Assert.AreEqual(string.Empty, arguments);
    }

    [TestMethod]
    public void BuildEncoderColorMetadataArguments_WithHdr10Metadata_FormatsSvtMasteringDisplayAsDecimals()
    {
        var sourceInfo = new SourceVideoInfo(
            3840,
            2160,
            1000,
            10,
            24000,
            1001,
            "yuv420p10le",
            ColorRange: "tv",
            ColorPrimaries: "bt2020",
            ColorTransfer: "smpte2084",
            ColorMatrix: "bt2020nc",
            ChromaLocation: "topleft",
            MasteringDisplay: "G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)",
            ContentLightLevel: "1000,400");

        var svtArgs = EncodingCommandBuilder.BuildEncoderColorMetadataArguments(
            EncoderKind.SvtAv1,
            sourceInfo,
            additionalArguments: string.Empty,
            x265UhdParameters: string.Empty);
        var x265Args = EncodingCommandBuilder.BuildEncoderColorMetadataArguments(
            EncoderKind.X265,
            sourceInfo,
            additionalArguments: string.Empty,
            x265UhdParameters: string.Empty);

        StringAssert.Contains(svtArgs, "--mastering-display G(0.265,0.69)B(0.15,0.06)R(0.68,0.32)WP(0.3127,0.329)L(1000,0.0001)");
        StringAssert.Contains(svtArgs, "--content-light 1000,400");
        StringAssert.Contains(svtArgs, "--chroma-sample-position topleft");
        StringAssert.Contains(x265Args, "--master-display G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)");
        StringAssert.Contains(x265Args, "--max-cll 1000,400");
    }

    [TestMethod]
    public void BuildEncoderColorMetadataArguments_WhenSvtAv1ParamsSpecifiesOption_DoesNotDuplicate()
    {
        var sourceInfo = CreateSourceInfo(
            colorRange: "tv",
            colorPrimaries: "bt709",
            colorTransfer: "bt709",
            colorMatrix: "bt709");

        var svtArgs = EncodingCommandBuilder.BuildEncoderColorMetadataArguments(
            EncoderKind.SvtAv1,
            sourceInfo,
            additionalArguments: "--svtav1-params color-primaries=9:matrix-coefficients=9",
            x265UhdParameters: string.Empty);

        Assert.AreEqual("--color-range 0 --transfer-characteristics 1", svtArgs);
    }

    private static SourceVideoInfo CreateSourceInfo(
        string? colorRange = null,
        string? colorPrimaries = null,
        string? colorTransfer = null,
        string? colorMatrix = null,
        string? chromaLocation = null)
    {
        return new SourceVideoInfo(
            3840,
            2160,
            1000,
            10,
            24000,
            1001,
            "yuv420p10le",
            colorRange,
            colorPrimaries,
            colorTransfer,
            colorMatrix,
            chromaLocation);
    }
}
