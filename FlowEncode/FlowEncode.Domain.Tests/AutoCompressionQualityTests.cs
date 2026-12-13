using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class AutoCompressionQualityTests
{
    private static readonly AutoCompressionRequest Request = new(Guid.NewGuid(), "input.mkv", "output.mkv",
        EncoderKind.X265, AutoCompressionMetric.Vmaf, 95, 4, "", "", null);
    private static readonly AutoCompressionSearchProfile Profile = new(null, null, null, 1, false);
    private static readonly SourceVideoInfo Source = new(1280, 720, 72, 10, 24, 1, "yuv420p10le");

    [TestMethod]
    [DataRow(AutoCompressionMetric.Vmaf, 95d, false)]
    [DataRow(AutoCompressionMetric.Ssimulacra2, 80d, false)]
    [DataRow(AutoCompressionMetric.Xpsnr, 40d, false)]
    [DataRow(AutoCompressionMetric.XpsnrWeighted, 40d, false)]
    [DataRow(AutoCompressionMetric.Butteraugli3, 1.5, true)]
    [DataRow(AutoCompressionMetric.ButteraugliInf, 5.4, true)]
    public void TrialDefaultsAndWeakFrameStatisticsFollowTheMetricScale(AutoCompressionMetric metric, double target, bool inverse)
    {
        Assert.AreEqual(target, AutoCompressionMetricSelection.InitialTarget(metric));
        Assert.IsNull(AutoCompressionMetricSelection.ResolveStatistic(metric, "auto"));
        Assert.AreEqual(inverse ? "percentile=95" : "percentile=5", AutoCompressionMetricSelection.ResolveStatistic(metric, "percentile"));
        Assert.AreEqual(inverse ? "standard-deviation=1" : "standard-deviation=-1", AutoCompressionMetricSelection.ResolveStatistic(metric, "standard-deviation"));
        Assert.AreEqual("mean", AutoCompressionMetricSelection.ResolveStatistic(metric, "mean"));
        RequestValidation.ValidateAutoCompressionRequest(Request with { Metric = metric, TargetQuality = target });
    }

    [TestMethod]
    [DataRow(AutoCompressionMetric.Vmaf, 100.1)]
    [DataRow(AutoCompressionMetric.Ssimulacra2, 101d)]
    [DataRow(AutoCompressionMetric.Butteraugli3, 0.0001)]
    public void RejectsUnrepresentableTargets(AutoCompressionMetric metric, double target) =>
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            RequestValidation.ValidateAutoCompressionRequest(Request with { Metric = metric, TargetQuality = target }));

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SearchOptionsReachBothRunners(bool structured)
    {
        var request = Request with { SearchProfile = new(null, "percentile=5", "1280x720", 4, false, "12-32", true) };
        RequestValidation.ValidateAutoCompressionRequest(request);
        var args = LegacyAv1anCliFallbackRunner.BuildArgumentParts(request, "temp", AppLanguage.English, structured).ToList();
        foreach (var (key, value) in new[] { ("--probing-stat", "percentile=5"), ("--probe-res", "1280x720"),
            ("--probing-rate", "4"), ("--qp-range", "12-32"), ("--probe-video-params", "copy") })
        {
            Assert.AreEqual(1, args.Count(item => item == key));
            Assert.AreEqual(value, args[args.IndexOf(key) + 1]);
        }
    }

    [TestMethod]
    [DataRow("--qp-range=28-16")]
    [DataRow("--qp-range 16-16")]
    [DataRow("--qp-range 5-52")]
    [DataRow("--qp-range 15.5-29")]
    [DataRow("--probe-res 1280x0")]
    [DataRow("--probe-res=1920x1080x2")]
    [DataRow("--probing-rate 5")]
    [DataRow("--target-quality 98")]
    [DataRow("-v \"--preset slow --crf 18\"")]
    [DataRow("--video-params=\"--bitrate=4000\"")]
    [DataRow("--probe-video-params \"--qp 20\"")]
    public void ExtraArgumentsCannotBypassChecks(string backend) =>
        Assert.Throws<ArgumentException>(() => RequestValidation.ValidateAutoCompressionRequest(Request with { BackendArguments = backend }));

    [TestMethod]
    [DataRow("--qp-range=14-26")]
    [DataRow("--probe-video-params copy")]
    [DataRow("--probing-stat mean")]
    [DataRow("-v \"--preset slow\"")]
    public void RejectsDuplicateOptionsWithoutDroppingUserValues(string backend)
    {
        var request = Request with { BackendArguments = backend, VideoParameters = "--preset slow",
            SearchProfile = Profile with { ProbingStatistic = "percentile=5", QuantizerRange = "16-28", CopyVideoParameters = true } };
        Assert.ThrowsExactly<ArgumentException>(() => RequestValidation.ValidateAutoCompressionRequest(request));
    }

    [TestMethod]
    public void SupportsManualSearchControlsAndDistinguishesSubsampledXpsnr()
    {
        var request = Request with { EncoderKind = EncoderKind.SvtAv1, Metric = AutoCompressionMetric.Xpsnr,
            TargetQuality = 40, BackendArguments = "-m select --qp-range 10-70 --probing-stat percentile=12 --probe-video-params \"--preset 8\"" };
        RequestValidation.ValidateAutoCompressionRequest(request);
        Assert.ThrowsExactly<ArgumentException>(() => RequestValidation.ValidateAutoCompressionRequest(
            request with { SearchProfile = Profile with { ProbingRate = 2 } }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RequestValidation.ValidateAutoCompressionRequest(
            request with { SearchProfile = Profile with { ProbingRate = 5 } }));
    }

    [TestMethod]
    [DataRow(EncoderKind.X264, "", 10)]
    [DataRow(EncoderKind.X264, "--profile high", 8)]
    [DataRow(EncoderKind.X265, "--output-depth 8", 8)]
    [DataRow(EncoderKind.X265, "-D 8", 8)]
    public void PlansAndChecksDepthIncludingNestedEncoderOptions(EncoderKind encoder, string parameters, int expectedDepth)
    {
        var request = Request with { EncoderKind = encoder, BackendArguments = $"-v \"--preset slow {parameters}\"" };
        var args = LegacyAv1anCliFallbackRunner.BuildArgumentParts(request, "temp", AppLanguage.English, true, Source).ToList();
        var video = args[args.IndexOf("-v") + 1];
        Assert.AreEqual(1, CommandArgumentTokenizer.Tokenize(video).Count(token => token is "--output-depth" or "-D"));
        StringAssert.Contains(video, parameters.StartsWith("-D") ? "-D 8" : $"--output-depth {expectedDepth}");
        var contract = VideoOutputContract.ForAutoEncode(encoder, parameters, Source);
        Assert.AreEqual(expectedDepth, contract.BitDepth);
        Assert.AreEqual(72L, contract.Frames);
        Assert.IsNull(VideoOutputContract.ForAutoEncode(encoder, parameters, Source with { IsFrameCountEstimated = true }).Frames);
    }

    [TestMethod]
    [DataRow("libvmaf=log_fmt=json")]
    [DataRow("xpsnr=stats_file=test.log")]
    public void AdapterOnlyRemovesTheIncompatibleMetricInputOption(string filter)
    {
        string[] args = ["-thread_queue_size", "1024", "-i", "测试 1.mkv", "-i", "-", "-filter_complex", filter, "-thread_queue_size", "512", "out.mkv"];
        CollectionAssert.AreEqual(args[2..], Av1anFfmpegAdapter.AdjustArguments(args));
        CollectionAssert.AreEqual(args[2..], Av1anFfmpegAdapter.AdjustArguments(args[2..]));
        args[7] = "scale=1280:720";
        Assert.AreSame(args, Av1anFfmpegAdapter.AdjustArguments(args));
        Assert.AreEqual(0, Av1anFfmpegAdapter.AdjustArguments([]).Length);
    }

    [TestMethod]
    public void ProbeReportOrdersWorkersByChunkAndOnlyFlagsQualityShortfalls()
    {
        var lines = new[]
        {
            "DEBUG chunk 00001: Target=94.05-95.95, Metric=vmaf, P-Rate=1, 25 frames",
            "  TQ-Probes: [(14.00, 70.22)]", "  Final Q=14.00, Final Score=70.22",
            "DEBUG chunk 00000: Target=94.05-95.95, Metric=vmaf, P-Rate=1, 24 frames",
            "  TQ-Probes: [(28.00, 98.22)]", "  Final Q=28.00, Final Score=98.22"
        };
        var report = AutoCompressionProbeReport.Summarize(lines.Concat(lines), AutoCompressionMetric.Vmaf, AppLanguage.English);
        Assert.IsNotNull(report);
        StringAssert.Contains(report, "1 of 2");
        StringAssert.Contains(report, "frame 24");
        StringAssert.Contains(report, "CRF 14");
        Assert.IsNull(AutoCompressionProbeReport.Summarize(lines.Take(2), AutoCompressionMetric.Vmaf, AppLanguage.English));
    }

    [TestMethod]
    public void ProbeReportHandlesInverseScoresAndMissingChunksWithoutGuessingFramePositions()
    {
        string[] lines =
        [
            "DEBUG chunk 00002: Target=1.4-1.6, Metric=butteraugli-3, P-Rate=2, 30 frames",
            "  TQ-Probes: [(14.00, 2.00)]", "  Final Q=14.00, Final Score=2.00"
        ];
        var report = AutoCompressionProbeReport.Summarize(lines, AutoCompressionMetric.Butteraugli3, AppLanguage.English);
        Assert.IsNotNull(report);
        StringAssert.Contains(report, "1 of 1");
        StringAssert.Contains(report, "chunk 2");
        Assert.IsFalse(report.Contains("frame 0"));
    }

    [TestMethod]
    [DataRow("-l user.log")]
    [DataRow("--log-file=user.log")]
    [DataRow("--log-level warn")]
    public void KeepsCustomLogOptions(string backend)
    {
        var args = LegacyAv1anCliFallbackRunner.BuildArgumentParts(Request with { BackendArguments = backend }, "temp", AppLanguage.English);
        Assert.IsFalse(args.Any(arg => arg.EndsWith("probes.log")));
    }

    [TestMethod]
    [DataRow("1.0.0-unstable (rev e74c3e2) (Release)\n\nVapourSynth Plugins Installed\nEncoders Installed\nQuality Metric Libraries", true)]
    [DataRow("\u001b[0;32m✓\u001b[0m Quality Metric Libraries", true)]
    [DataRow("1.0.0", true)]
    [DataRow("av1an 1.0.0", true)]
    [DataRow("california-condor 1.0.0", true)]
    [DataRow("av1an 0.6.0-flowencode.1 (rev 566b717) (Release) | rustc 1.101.0-nightly", false)]
    [DataRow("av1an 0.6.0", false)]
    [DataRow("av1an 0.5.2", false)]
    [DataRow("av1an version 1.0.0", false)]
    public void CondorDetection_IdentifiesCondorOneAndKeepsV0AndToolStubCompatible(string versionOutput, bool expectedCondor)
    {
        Assert.AreEqual(expectedCondor, Av1anBackendCompatibility.IsIncompatibleCondorOutput(versionOutput));
    }

    [TestMethod]
    public void TargetScoreState_PreservesPerMetricTargetsAndIgnoresReEntrantWriteBackDuringSwitch()
    {
        var state = new AutoCompressionTargetScoreState();
        Assert.IsTrue(state.TrySetTarget(96.5));
        Assert.AreEqual(96.5, state.CurrentTarget);

        var expandFlags = new List<bool>();
        Assert.IsTrue(state.SwitchMetric(AutoCompressionMetric.Xpsnr, expandFirst =>
        {
            expandFlags.Add(expandFirst);
            // Simulate a TwoWay NumberBox write-back firing during metric transition.
            Assert.IsFalse(state.TrySetTarget(96.5));
        }));
        Assert.IsTrue(expandFlags[^1]);
        Assert.AreEqual(40, state.CurrentTarget);
        Assert.IsTrue(state.TrySetTarget(120));
        Assert.AreEqual(120, state.CurrentTarget);

        Assert.IsTrue(state.SwitchMetric(AutoCompressionMetric.Vmaf, expandFirst =>
        {
            expandFlags.Add(expandFirst);
            // Simulate WinUI clamping the old XPSNR score (120) to VMAF's Maximum (100) during switch.
            Assert.IsFalse(state.TrySetTarget(100));
        }));
        Assert.IsFalse(expandFlags[^1]);
        Assert.AreEqual(96.5, state.CurrentTarget);

        Assert.IsTrue(state.SwitchMetric(AutoCompressionMetric.Butteraugli3, _ => { }));
        Assert.AreEqual(1.5, state.CurrentTarget);
        Assert.IsTrue(state.TrySetTarget(1.7));

        Assert.IsTrue(state.SwitchMetric(AutoCompressionMetric.Xpsnr, _ => { }));
        Assert.AreEqual(120, state.CurrentTarget);
        Assert.IsTrue(state.SwitchMetric(AutoCompressionMetric.Butteraugli3, _ => { }));
        Assert.AreEqual(1.7, state.CurrentTarget);
        Assert.IsTrue(state.SwitchMetric(AutoCompressionMetric.Vmaf, _ => { }));
        Assert.AreEqual(96.5, state.CurrentTarget);
    }
}
