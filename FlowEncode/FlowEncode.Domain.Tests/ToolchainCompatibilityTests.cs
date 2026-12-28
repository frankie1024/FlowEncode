using System.Text.Json.Nodes;
using System.Runtime.Versioning;
using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass, SupportedOSPlatform("windows")]
public sealed class ToolchainCompatibilityTests
{
    internal static EncodingProfile Profile(EncoderKind kind = EncoderKind.SvtAv1) =>
        new(kind, "compatibility", "", "8", "", "", RateControlMode.Qp, 32, null, "ivf", "", "");

    private static JsonObject Release() => new()
    {
        ["tag_name"] = FfmpegReleasePolicy.Version, ["draft"] = false, ["prerelease"] = false,
        ["published_at"] = "2026-10-01T00:00:00Z",
        ["assets"] = new JsonArray(new JsonObject
        {
            ["name"] = FfmpegReleasePolicy.AssetName,
            ["browser_download_url"] = "https://example.invalid/latest/master.zip",
            ["digest"] = "sha256:" + FfmpegReleasePolicy.Sha256
        })
    };

    [TestMethod]
    public void StablePackage_UsesOnlyTaggedPinnedArchiveAndRequiresDigest()
    {
        var release = Release();
        var package = FfmpegReleasePolicy.SelectPackage(release.ToJsonString())!;
        Assert.IsTrue(package.IsAutomatic);
        StringAssert.Contains(package.DownloadUrl, "/download/" + FfmpegReleasePolicy.Version + "/");
        Assert.IsFalse(package.DownloadUrl.Contains("latest"));
        release["assets"]![0]!.AsObject().Remove("digest");
        Assert.IsFalse(FfmpegReleasePolicy.SelectPackage(release.ToJsonString())!.IsAutomatic);
    }

    [TestMethod]
    [DataRow("latest", false, false)]
    [DataRow("master", false, false)]
    [DataRow("9.1", true, false)]
    [DataRow("9.1", false, true)]
    public void StablePackage_RejectsFloatingOrUnstableRelease(string tag, bool draft, bool prerelease)
    {
        var release = Release(); release["tag_name"] = tag; release["draft"] = draft; release["prerelease"] = prerelease;
        Assert.IsNull(FfmpegReleasePolicy.SelectPackage(release.ToJsonString()));
    }

    [TestMethod]
    public void StablePackage_RejectsDailyBranchArchiveEvenInStableRelease()
    {
        var release = Release(); release["assets"]![0]!["name"] = "ffmpeg-n9.1-latest-win64-gpl-shared.zip";
        Assert.IsNull(FfmpegReleasePolicy.SelectPackage(release.ToJsonString()));
    }

    [TestMethod]
    public void Baseline_RejectsReplacedArchiveDigestAndAllowsExplicitStableUpgrade()
    {
        var release = Release();
        release["assets"]![0]!["digest"] = "sha256:" + new string('a', 64);
        Assert.IsFalse(FfmpegReleasePolicy.SelectPackage(release.ToJsonString())!.IsAutomatic);
        Assert.IsTrue(FfmpegReleasePolicy.SelectPackage(release.ToJsonString(), useBaseline: false)!.IsAutomatic);
        Assert.IsFalse(GitHubReleaseEncoderUpdateService.IsBaselineDigest(EncoderKind.X265, new string('a', 64)));
        Assert.IsTrue(GitHubReleaseEncoderUpdateService.IsBaselineDigest(EncoderKind.X265, "4496520b99735d2737ac25f1adbed97611e4f451bce3d61515966f3aafbddf10"));
        Assert.IsTrue(GitHubReleaseEncoderUpdateService.IsBaselineDigest(EncoderKind.SvtAv1, "4a8724445285cf1b0172b4f423b67d4ac70118e3aa0b5c82d9edee09e24e2c7c"));
    }

    [TestMethod]
    public void AviSynthMetadata_Preserves10BitFormatAndExactFrameCount()
    {
        var source = SourceVideoInfoProbe.ParseAviSynthInfo("v:width 128\nv:height 72\nv:pixel_type YUV420P10\nv:bit_depth 10\nv:fps 24000/1001\nv:frames 240\n");
        Assert.AreEqual(10, source.BitDepth);
        Assert.AreEqual(240L, source.TotalFrames);
        Assert.AreEqual(24000, source.FpsNumerator);
        Assert.IsFalse(source.IsFrameCountEstimated);
    }

    [TestMethod]
    [DataRow("ffmpeg version N-126175-g0056dd32fd-20260816", true, false)]
    [DataRow("ffmpeg version n9.1-14-g123-20261125", true, false)]
    [DataRow("ffmpeg version 9.1-full_build-www.gyan.dev", false, true)]
    [DataRow("ffmpeg version 9.0.2-full_build-www.gyan.dev", true, false)]
    [DataRow("9.1.1", false, true)]
    public void StableVersion_AllowsTargetOrNewerAndFlagsOlderOrNightly(string installed, bool update, bool verified)
    {
        Assert.AreEqual(update, SetupBootstrapService.HasSetupDependencyVersionUpdate(SetupDependencyKind.FfmpegBundle, installed, FfmpegReleasePolicy.Version));
        Assert.AreEqual(verified, SetupBootstrapService.IsInstalledVersionVerified(SetupDependencyKind.FfmpegBundle, installed, FfmpegReleasePolicy.Version));
    }

    [TestMethod]
    [DataRow(32.0, "--rc 0 --aq-mode 0 --qp 32")]
    [DataRow(32.25, "--cqp 32.25")]
    [DataRow(70.0, "--cqp 70")]
    public void SvtQp_GeneratesValidCqpSemanticsInExecutionAndPreview(double quality, string expected)
    {
        var profile = Profile() with { Quality = quality };
        Assert.AreEqual(expected, EncoderCliParameters.BuildSvtQpArguments(quality));
        StringAssert.Contains(EncodingCommandPreviewBuilder.Build(profile).CommandLine, expected);
        RequestValidation.ValidateEncodingProfile(profile);
    }

    [TestMethod]
    [DataRow(0.0)] [DataRow(70.25)] [DataRow(32.1)]
    public void SvtQuality_InvalidValueIsRejectedWithoutRounding(double quality) =>
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RequestValidation.ValidateEncodingProfile(Profile() with { Quality = quality }));

    [TestMethod]
    [DataRow("--aq-mode 2")] [DataRow("--svtav1-params aq-mode=1")]
    [DataRow("--crf 32")] [DataRow("--rc 1")] [DataRow("--qp 32.0")]
    [DataRow("--qp 31")] [DataRow("--cqp 32.25")] [DataRow("--lp 20")]
    public void SvtOverrides_RejectConflictsAndLegacyThreadCount(string arguments)
    {
        // Integer-looking decimal text is also rejected by EncApp's --qp parser.
        Assert.IsNotNull(SvtAv1ProfileConstraints.GetParameterError(Profile() with { AdditionalArguments = arguments }));
    }

    [TestMethod]
    public void PackedOptions_UseFinalOverrideInArgumentOrder()
    {
        var options = EncoderCliParameters.Read("--aq-mode 2 --svtav1-params aq-mode=0:lp=4 --lp=6 --keyint -1");
        Assert.AreEqual("0", options["--aq-mode"]); Assert.AreEqual("6", options["--lp"]); Assert.AreEqual("-1", options["--keyint"]);
    }

    [TestMethod]
    public void SvtIq_RequiresAllIntraAndSvtProfilesRequire420Main()
    {
        Assert.IsNotNull(SvtAv1ProfileConstraints.GetParameterError(Profile() with { Tune = "3" }));
        Assert.IsNull(SvtAv1ProfileConstraints.GetParameterError(Profile() with { Tune = "3", AdditionalArguments = "--keyint 0" }));
        var source = new SourceVideoInfo(64, 64, 24, 10, 24, 1, "yuv420p10le");
        Assert.ThrowsExactly<ArgumentException>(() => VideoOutputContract.Resolve(Profile() with { Profile = "high" }, source));
        Assert.ThrowsExactly<ArgumentException>(() => VideoOutputContract.Resolve(Profile(), source with { PixelFormat = "yuv422p10le" }));
    }

    [TestMethod]
    [DataRow(8, "yuv420p")]
    [DataRow(12, "yuv420p12le")]
    [DataRow(16, "yuv420p16le")]
    [DataRow(0, "yuv420p")]
    public void SvtBitDepth_RejectsNonTenBitSourcesEvenWithDepthOverride(int bitDepth, string pixelFormat)
    {
        var source = new SourceVideoInfo(64, 64, 24, bitDepth, 24, 1, pixelFormat);
        Assert.ThrowsExactly<ArgumentException>(() => VideoOutputContract.Resolve(Profile(), source));
        Assert.ThrowsExactly<ArgumentException>(() => VideoOutputContract.Resolve(Profile() with { AdditionalArguments = "--input-depth 10" }, source));
        Assert.ThrowsExactly<ArgumentException>(() => VideoOutputContract.Resolve(Profile() with { AdditionalArguments = "--output-depth 10" }, source));
        Assert.ThrowsExactly<InvalidOperationException>(() => EncoderRuntimeValidation.EnsureSvtAv1TenBit(Profile(), source));
        Assert.ThrowsExactly<InvalidOperationException>(() => EncoderRuntimeValidation.EnsureSvtAv1TenBit(Profile() with { AdditionalArguments = "--output-depth 10" }, source));
    }

    [TestMethod]
    [DataRow("--input-depth 8")]
    [DataRow("--input-depth 12")]
    [DataRow("--svtav1-params input-depth=8")]
    [DataRow("--output-depth 8")]
    [DataRow("--output-depth 10")]
    public void SvtBitDepth_RejectsNonTenBitParameters(string arguments)
    {
        Assert.IsNotNull(SvtAv1ProfileConstraints.GetParameterError(Profile() with { AdditionalArguments = arguments }));
        Assert.ThrowsExactly<ArgumentException>(() => RequestValidation.ValidateEncodingProfile(Profile() with { AdditionalArguments = arguments }));
        var autoRequest = new AutoCompressionRequest(Guid.NewGuid(), "in.y4m", "out.mkv", EncoderKind.SvtAv1, AutoCompressionMetric.Vmaf, 95, 4, arguments, "", 1);
        Assert.ThrowsExactly<ArgumentException>(() => RequestValidation.ValidateAutoCompressionRequest(autoRequest));
    }

    [TestMethod]
    [DataRow("--pix-format yuv420p")]
    [DataRow("--pix-format yuv420p8")]
    [DataRow("--pix-format yuv420p12le")]
    [DataRow("-v \"--input-depth 8\"")]
    [DataRow("--video-params \"--output-depth 10\"")]
    [DataRow("-f \"-pix_fmt yuv420p\"")]
    [DataRow("--ffmpeg \"-pix_fmt yuv420p12le\"")]
    public void SvtBitDepth_RejectsNonTenBitAutoCompressionBackendPixelFormat(string backendArguments)
    {
        var autoRequest = new AutoCompressionRequest(Guid.NewGuid(), "in.y4m", "out.mkv", EncoderKind.SvtAv1, AutoCompressionMetric.Vmaf, 95, 4, "", backendArguments, 1);
        Assert.ThrowsExactly<ArgumentException>(() => RequestValidation.ValidateAutoCompressionRequest(autoRequest));
    }

    [TestMethod]
    [DataRow("--pix-format yuv420p10le")]
    [DataRow("-f \"-pix_fmt yuv420p10le\"")]
    [DataRow("-v \"--input-depth 10\"")]
    public void SvtBitDepth_AllowsTenBitAutoCompressionBackendArguments(string backendArguments)
    {
        var autoRequest = new AutoCompressionRequest(Guid.NewGuid(), "in.y4m", "out.mkv", EncoderKind.SvtAv1, AutoCompressionMetric.Vmaf, 95, 4, "", backendArguments, 1);
        RequestValidation.ValidateAutoCompressionRequest(autoRequest);
    }

    [TestMethod]
    public void SvtBitDepth_RequiresExplicitTenBitWhenSourceIsUnknown()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => EncoderRuntimeValidation.EnsureSvtAv1TenBit(Profile(), null));
        EncoderRuntimeValidation.EnsureSvtAv1TenBit(Profile() with { AdditionalArguments = "--input-depth 10" }, null);
    }

    [TestMethod]
    public void VideoContract_PreservesDepthAndHonorsExplicit8BitTarget()
    {
        var source = new SourceVideoInfo(64, 64, 24, 10, 24, 1, "yuv420p10le");
        var profile = Profile(EncoderKind.X264) with { Preset = "ultrafast" };
        Assert.AreEqual(10, VideoOutputContract.Resolve(profile, source).BitDepth);
        Assert.AreEqual(8, VideoOutputContract.Resolve(profile with { Profile = "high" }, source).BitDepth);
        Assert.AreEqual(10, VideoOutputContract.Resolve(profile with { Profile = "high444" }, source).BitDepth);
        Assert.ThrowsExactly<ArgumentException>(() => VideoOutputContract.Resolve(profile with { Profile = "high", AdditionalArguments = "--output-depth 10" }, source));
        Assert.AreEqual(8, VideoOutputContract.Resolve(profile with { AdditionalArguments = "--output-depth 8" }, source).BitDepth);
        StringAssert.Contains(EncodingCommandPreviewBuilder.Build(profile with { Profile = "high" }).CommandLine, "--output-depth 8");
    }

    [TestMethod]
    public void FrameContract_DoesNotTreatDurationEstimatesAsExactCounts()
    {
        var source = new SourceVideoInfo(64, 64, 24, 10, 24, 1, "yuv420p10le");
        Assert.AreEqual(24L, VideoOutputContract.Resolve(Profile(), source).Frames);
        Assert.IsNull(VideoOutputContract.Resolve(Profile(), source with { IsFrameCountEstimated = true }).Frames);
        Assert.AreEqual(10L, VideoOutputContract.Resolve(Profile() with { AdditionalArguments = "--frames 10" }, source).Frames);
    }

    [TestMethod]
    public void OutputVerification_RejectsSilentBitDepthFallbackWrongCodecChromaAndTruncation()
    {
        var contract = new VideoOutputContract(EncoderKind.X265, 10, "420", 24);
        const string valid = """{"streams":[{"codec_name":"hevc","pix_fmt":"yuv420p10le","nb_read_packets":"24"}]}""";
        EncodedMediaVerifier.ValidateVideo(valid, contract);
        foreach (var invalid in new[] { valid.Replace("p10le", "p"), valid.Replace("hevc", "h264"), valid.Replace("420", "422"), valid.Replace("24", "23"), valid.Replace("24", "N/A") })
            Assert.ThrowsExactly<InvalidOperationException>(() => EncodedMediaVerifier.ValidateVideo(invalid, contract));
    }

    [TestMethod]
    public void OutputVerification_CountsPacketsInsteadOfDecodingAllFrames()
    {
        var withCount = EncodedMediaVerifier.BuildProbeArguments("out.hevc", "v:0", "stream=codec_name,pix_fmt,nb_read_packets", countPackets: true);
        CollectionAssert.Contains(withCount.ToArray(), "-count_packets");
        CollectionAssert.DoesNotContain(withCount.ToArray(), "-count_frames");

        var withoutCount = EncodedMediaVerifier.BuildProbeArguments("out.hevc", "v:0", "stream=codec_name,pix_fmt,nb_read_packets", countPackets: false);
        CollectionAssert.DoesNotContain(withoutCount.ToArray(), "-count_packets");
        CollectionAssert.DoesNotContain(withoutCount.ToArray(), "-count_frames");
    }

    [TestMethod]
    public async Task OpusProgressReader_ReadsIncrementallyAcrossAppendsAndPartialLines()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"flowencode-opus-progress-{Guid.NewGuid():N}.txt");
        try
        {
            var state = new CliAudioProcessingRunner.OpusProgressFileReaderState();
            await File.WriteAllTextAsync(tempFile, "out_time=00:00:05.000000\nspeed=12.5x\nout_ti");
            var first = await CliAudioProcessingRunner.ReadOpusProgressFileSnapshotAsync(tempFile, state);
            Assert.IsNotNull(first);
            Assert.AreEqual("out_time=00:00:05.000000", first.ProgressTimeLine);
            Assert.AreEqual("speed=12.5x", first.SpeedLine);
            var offsetAfterFirst = state.Offset;
            Assert.IsGreaterThan(0L, offsetAfterFirst);

            // Second read with no new bytes returns cached values without advancing offset.
            var unchanged = await CliAudioProcessingRunner.ReadOpusProgressFileSnapshotAsync(tempFile, state);
            Assert.IsNotNull(unchanged);
            Assert.AreEqual("out_time=00:00:05.000000", unchanged.ProgressTimeLine);
            Assert.AreEqual(offsetAfterFirst, state.Offset);

            // Appending completes the partial trailing line and updates speed.
            await File.AppendAllTextAsync(tempFile, "me=00:00:12.500000\nspeed=18.2x\nout_time=00:00:19.000000");
            var second = await CliAudioProcessingRunner.ReadOpusProgressFileSnapshotAsync(tempFile, state);
            Assert.IsNotNull(second);
            Assert.AreEqual("out_time=00:00:12.500000", second.ProgressTimeLine);
            Assert.AreEqual("speed=18.2x", second.SpeedLine);
            Assert.IsGreaterThan(offsetAfterFirst, state.Offset);

            // Final flush after process exit captures a trailing line lacking a newline.
            var finalSnapshot = await CliAudioProcessingRunner.ReadOpusProgressFileSnapshotAsync(tempFile, state, final: true);
            Assert.IsNotNull(finalSnapshot);
            Assert.AreEqual("out_time=00:00:19.000000", finalSnapshot.ProgressTimeLine);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [TestMethod]
    public async Task LocalEncoderToolchainService_GetCatalogAsync_ReusesSingleSystemBinaryDiscoveryPass()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"flowencode-catalog-dedupe-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var paths = new LocalAppPaths(tempRoot);
            var discovery = new CountingEncoderDiscoveryService();
            var toolProbe = new NoOpToolProbeService();
            var service = new LocalEncoderToolchainService(paths, discovery, toolProbe);

            var catalog = await service.GetCatalogAsync();
            Assert.AreEqual(EncoderManifestCatalog.GetAll().Count, catalog.Count);
            Assert.AreEqual(1, discovery.DiscoverCalls, "GetCatalogAsync should discover system binaries once across all encoders.");

            var prediscovered = discovery.DiscoverSystemBinaries();
            Assert.AreEqual(2, discovery.DiscoverCalls);

            var sharedCatalog = await service.GetCatalogAsync(prediscovered);
            Assert.AreEqual(EncoderManifestCatalog.GetAll().Count, sharedCatalog.Count);
            Assert.AreEqual(2, discovery.DiscoverCalls, "GetCatalogAsync(prediscovered) should not trigger another system discovery pass.");
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    private sealed class CountingEncoderDiscoveryService : IEncoderDiscoveryService
    {
        public int DiscoverCalls { get; private set; }

        public IReadOnlyList<DiscoveredEncoderBinary> DiscoverSystemBinaries()
        {
            DiscoverCalls++;
            return [];
        }

        public DiscoveredEncoderBinary? ResolveEncoder(
            EncoderKind kind,
            EncoderArchitecture preferredArchitecture,
            bool preferSystemEncoders) => null;

        public void InvalidateCache()
        {
        }
    }

    private sealed class NoOpToolProbeService : IToolProbeService
    {
        public Task<IReadOnlyList<ToolProbeResult>> ProbeAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ToolProbeResult>>([]);

        public Task<ToolProbeResult> ProbeAsync(RegisteredToolKind kind, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public void InvalidateCache()
        {
        }
    }
}
