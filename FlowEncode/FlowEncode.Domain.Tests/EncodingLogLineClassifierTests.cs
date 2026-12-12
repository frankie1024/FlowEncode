using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class EncodingLogLineClassifierTests
{
    [TestMethod]
    public void EncoderErrorWithProgressCountersRemainsVisible()
    {
        const string error = "ERROR: output failed at frame=50 fps=12";
        Assert.IsFalse(EncodingLogLineClassifier.IsTransientProgressLine(EncoderKind.X265, error));
        Assert.IsTrue(VideoEncodingOutputBridge.ParseEncodingLine(EncoderKind.X265, null, null, error)!.ShouldShowInLog);
    }

    [TestMethod]
    public void IsTransientProgressLine_TreatsX264PipeTickerAsProgress()
    {
        var result = EncodingLogLineClassifier.IsTransientProgressLine(
            EncoderKind.X264,
            "x264 3025 frames @ 46.49 fps | 13974 kb/s | 220.4 MB");

        Assert.IsTrue(result);
    }

    [TestMethod]
    public void IsTransientProgressLine_TreatsX265PipeTickerAsProgress()
    {
        var result = EncodingLogLineClassifier.IsTransientProgressLine(
            EncoderKind.X265,
            "x265 3025 frames @ 46.49 fps | 13974 kb/s | 220.4 MB");

        Assert.IsTrue(result);
    }

    [TestMethod]
    public void IsTransientProgressLine_TreatsOfficialSvtAnsiTickerAsProgress()
    {
        var result = EncodingLogLineClassifier.IsTransientProgressLine(
            EncoderKind.SvtAv1,
            "Encoding: \u001b[33m 114/5400 Frames\u001b[0m @ \u001b[32m170.28\u001b[0m fps | \u001b[35m1108.11 kb/s\u001b[0m | Size: \u001b[31m1.19 MB\u001b[0m \u001b[38;5;248m[56.37 MB]\u001b[0m | Time: \u001b[36m0:00:01\u001b[0m \u001b[38;5;248m[-0:00:31]\u001b[0m");

        Assert.IsTrue(result);
    }

    [TestMethod]
    public void IsTransientProgressLine_PreservesEncoderSummariesForX264X265AndSvtAv1()
    {
        Assert.IsTrue(EncodingLogLineClassifier.IsTransientProgressLine(
            EncoderKind.SvtAv1,
            "Encoding: 133035/133035 Frames @ 27.01 fps | 4933.73 kb/s | Size: 3418.53 MB [3418.53 MB] | Time: 1:22:05 [-0:00:00]"));
        Assert.IsFalse(EncodingLogLineClassifier.IsTransientProgressLine(
            EncoderKind.SvtAv1,
            "SUMMARY ---------------------------------------------------------"));
        Assert.IsFalse(EncodingLogLineClassifier.IsTransientProgressLine(
            EncoderKind.SvtAv1,
            "Average Speed:    27.010 fps"));
        Assert.IsFalse(EncodingLogLineClassifier.IsTransientProgressLine(
            EncoderKind.X264,
            "encoded 133035 frames, 27.01 fps, 4933.73 kb/s"));
        Assert.IsFalse(EncodingLogLineClassifier.IsTransientProgressLine(
            EncoderKind.X265,
            "encoded 133035 frames in 4925.39s (27.01 fps), 4933.73 kb/s, Avg QP:16.24"));
    }
}
