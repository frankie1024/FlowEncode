using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class SourceVideoInfoProbeTests
{
    private string? _testRoot;

    [TestInitialize]
    public void SetUp()
    {
        _testRoot = Path.Combine(Path.GetTempPath(), "FlowEncodeSourceVideoInfoProbeTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testRoot);
    }

    [TestCleanup]
    public void TearDown()
    {
        if (!string.IsNullOrWhiteSpace(_testRoot) && Directory.Exists(_testRoot))
        {
            Directory.Delete(_testRoot, recursive: true);
        }
    }

    [TestMethod]
    public void Probe_WhenCacheLimitIsReached_ClearsOldCachedEntries()
    {
        var probe = new SourceVideoInfoProbe(CreateToolLocator(), maxCachedEntries: 3);

        for (var index = 0; index < 5; index++)
        {
            var sourcePath = WriteY4mFile(index);
            var sourceInfo = probe.Probe(
                sourcePath,
                InputPipelineKind.Y4mFile,
                allowCached: true);

            Assert.IsNotNull(sourceInfo);
            Assert.IsTrue(
                probe.CacheCountForTesting <= 3,
                $"Cache count exceeded limit after item {index}: {probe.CacheCountForTesting}");
        }
    }

    [TestMethod]
    public void Probe_WhenCachedSourceWasDeleted_RejectsIt()
    {
        var probe = new SourceVideoInfoProbe(CreateToolLocator());
        var sourcePath = WriteY4mFile(0);
        Assert.IsNotNull(probe.Probe(sourcePath, InputPipelineKind.Y4mFile, allowCached: true));
        File.Delete(sourcePath);

        var error = Assert.ThrowsExactly<FileNotFoundException>(() =>
            probe.Probe(sourcePath, InputPipelineKind.Y4mFile, allowCached: true));
        Assert.AreEqual(sourcePath, error.FileName);
    }

    [TestMethod]
    public void VapourSynthFramePropertyProbeScriptResource_CanBeRead()
    {
        var script = SourceVideoInfoProbe.ReadVapourSynthFramePropertyProbeScriptForTesting();

        StringAssert.Contains(script, "import vapoursynth as vs");
        StringAssert.Contains(script, "json.dumps");
        StringAssert.Contains(script, "vs.get_output(0)");
    }

    [TestMethod]
    public void CleanupStaleFramePropertyProbeScriptsForTesting_DeletesOnlyOldMatchingScripts()
    {
        var now = new DateTimeOffset(2026, 5, 15, 12, 0, 0, TimeSpan.Zero);
        var oldMatchingScript = Path.Combine(_testRoot!, "flowencode-vs-props-old.py");
        var freshMatchingScript = Path.Combine(_testRoot!, "flowencode-vs-props-fresh.py");
        var oldNonMatchingScript = Path.Combine(_testRoot!, "other.py");

        File.WriteAllText(oldMatchingScript, string.Empty);
        File.WriteAllText(freshMatchingScript, string.Empty);
        File.WriteAllText(oldNonMatchingScript, string.Empty);
        File.SetLastWriteTimeUtc(oldMatchingScript, now.AddDays(-2).UtcDateTime);
        File.SetLastWriteTimeUtc(freshMatchingScript, now.AddMinutes(-10).UtcDateTime);
        File.SetLastWriteTimeUtc(oldNonMatchingScript, now.AddDays(-2).UtcDateTime);

        var deletedCount = SourceVideoInfoProbe.CleanupStaleFramePropertyProbeScriptsForTesting(
            _testRoot!,
            now,
            TimeSpan.FromDays(1));

        Assert.AreEqual(1, deletedCount);
        Assert.IsFalse(File.Exists(oldMatchingScript));
        Assert.IsTrue(File.Exists(freshMatchingScript));
        Assert.IsTrue(File.Exists(oldNonMatchingScript));
    }

    [TestMethod]
    public void Probe_WhenAllowCachedIsFalse_PopulatesCacheForSubsequentCachedLookup()
    {
        var probe = new SourceVideoInfoProbe(CreateToolLocator(), maxCachedEntries: 64);
        var sourcePath = WriteY4mFile(0);

        var fresh = probe.Probe(sourcePath, InputPipelineKind.Y4mFile, allowCached: false);

        Assert.IsNotNull(fresh);
        Assert.AreEqual(1, probe.CacheCountForTesting);

        var cached = probe.Probe(sourcePath, InputPipelineKind.Y4mFile, allowCached: true);
        Assert.AreEqual(fresh, cached);
        Assert.AreEqual(1, probe.CacheCountForTesting);
    }

    [TestMethod]
    public void Probe_WhenAllowCachedIsFalseFails_RemovesStaleCacheEntry()
    {
        var probe = new SourceVideoInfoProbe(CreateToolLocator(), maxCachedEntries: 64);
        var sourcePath = WriteY4mFile(0);
        var originalTimestamp = File.GetLastWriteTimeUtc(sourcePath);
        var originalLength = new FileInfo(sourcePath).Length;

        Assert.IsNotNull(probe.Probe(sourcePath, InputPipelineKind.Y4mFile, allowCached: true));
        Assert.AreEqual(1, probe.CacheCountForTesting);

        File.WriteAllText(sourcePath, new string('X', checked((int)originalLength)));
        File.SetLastWriteTimeUtc(sourcePath, originalTimestamp);

        Assert.ThrowsExactly<InvalidOperationException>(() =>
            probe.Probe(sourcePath, InputPipelineKind.Y4mFile, allowCached: false));
        Assert.AreEqual(0, probe.CacheCountForTesting);
    }

    [TestMethod]
    public void Probe_DefaultInstances_ShareCachedMetadataAcrossProbes()
    {
        var producer = new SourceVideoInfoProbe(CreateToolLocator());
        var consumer = new SourceVideoInfoProbe(CreateToolLocator());
        var sourcePath = WriteY4mFile(0);

        var probed = producer.Probe(sourcePath, InputPipelineKind.Y4mFile, allowCached: false);

        Assert.IsNotNull(probed);
        Assert.AreEqual(probed, consumer.TryGetCached(sourcePath, InputPipelineKind.Y4mFile));
    }

    [TestMethod]
    [DataRow("portable", "vspipe.exe")]
    [DataRow("scripts", @"Scripts\vspipe.exe")]
    [DataRow("lib-site-packages", @"Lib\site-packages\vapoursynth\vspipe.exe")]
    [DataRow("site-packages", @"site-packages\vapoursynth\vspipe.exe")]
    public void ResolveSidecarPythonForVspipe_FindsMatchingPythonLayout(string caseName, string relativeVspipePath)
    {
        var envRoot = Path.Combine(_testRoot!, caseName);
        var pythonPath = Path.Combine(envRoot, "python.exe");
        var vspipePath = Path.Combine(envRoot, relativeVspipePath);
        Directory.CreateDirectory(Path.GetDirectoryName(vspipePath)!);
        File.WriteAllText(pythonPath, string.Empty);
        File.WriteAllText(vspipePath, string.Empty);

        var resolved = SourceVideoInfoProbe.ResolveSidecarPythonForVspipe(vspipePath);

        Assert.AreEqual(pythonPath, resolved);
    }

    [TestMethod]
    public void TryParseVapourSynthUnifiedProbeOutput_ParsesClipMetadataAndFrameProperties()
    {
        var output = "Creating lwi index file 100%\n__FLOWENCODE_VS_PROBE__:{\"width\":1920,\"height\":1080,\"frames\":2400,\"format_name\":\"YUV420P10\",\"bits\":10,\"fps_num\":24000,\"fps_den\":1001,\"_Range\":0,\"_Primaries\":1,\"_Transfer\":1,\"_Matrix\":1,\"_ChromaLocation\":0}\n";

        var parsed = SourceVideoInfoProbe.TryParseVapourSynthUnifiedProbeOutput(output, out var info);

        Assert.IsTrue(parsed);
        Assert.AreEqual(1920, info.Width);
        Assert.AreEqual(1080, info.Height);
        Assert.AreEqual(2400L, info.TotalFrames);
        Assert.AreEqual(10, info.BitDepth);
        Assert.AreEqual(24000, info.FpsNumerator);
        Assert.AreEqual(1001, info.FpsDenominator);
        Assert.AreEqual("YUV420P10", info.PixelFormat);
        Assert.AreEqual("tv", info.ColorRange);
        Assert.AreEqual("bt709", info.ColorPrimaries);
        Assert.AreEqual("bt709", info.ColorTransfer);
        Assert.AreEqual("bt709", info.ColorMatrix);
        Assert.AreEqual("left", info.ChromaLocation);
    }

    [TestMethod]
    public void TryParseVapourSynthUnifiedProbeOutput_WithoutFrameProps_StillReturnsClipMetadata()
    {
        var output = "__FLOWENCODE_VS_PROBE__:{\"width\":1280,\"height\":720,\"frames\":120,\"format_name\":\"YUV420P8\",\"bits\":8,\"fps_num\":30,\"fps_den\":1}\n";

        var parsed = SourceVideoInfoProbe.TryParseVapourSynthUnifiedProbeOutput(output, out var info);

        Assert.IsTrue(parsed);
        Assert.AreEqual(1280, info.Width);
        Assert.AreEqual(720, info.Height);
        Assert.AreEqual(120L, info.TotalFrames);
        Assert.AreEqual(8, info.BitDepth);
        Assert.IsNull(info.ColorMatrix);
    }

    [TestMethod]
    public void TryParseVapourSynthUnifiedProbeOutput_FallsBackToLegacyColorRangeWithInvertedSemantics()
    {
        var limitedOutput = "__FLOWENCODE_VS_PROBE__:{\"width\":1920,\"height\":1080,\"frames\":24,\"format_name\":\"YUV420P10\",\"bits\":10,\"fps_num\":24,\"fps_den\":1,\"_ColorRange\":1}\n";
        var fullOutput = "__FLOWENCODE_VS_PROBE__:{\"width\":1920,\"height\":1080,\"frames\":24,\"format_name\":\"YUV420P10\",\"bits\":10,\"fps_num\":24,\"fps_den\":1,\"_ColorRange\":0}\n";
        var apiPriorityOutput = "__FLOWENCODE_VS_PROBE__:{\"width\":1920,\"height\":1080,\"frames\":24,\"format_name\":\"YUV420P10\",\"bits\":10,\"fps_num\":24,\"fps_den\":1,\"_Range\":0,\"_ColorRange\":0}\n";

        Assert.IsTrue(SourceVideoInfoProbe.TryParseVapourSynthUnifiedProbeOutput(limitedOutput, out var limitedInfo));
        Assert.AreEqual("tv", limitedInfo.ColorRange);

        Assert.IsTrue(SourceVideoInfoProbe.TryParseVapourSynthUnifiedProbeOutput(fullOutput, out var fullInfo));
        Assert.AreEqual("pc", fullInfo.ColorRange);

        Assert.IsTrue(SourceVideoInfoProbe.TryParseVapourSynthUnifiedProbeOutput(apiPriorityOutput, out var priorityInfo));
        Assert.AreEqual("tv", priorityInfo.ColorRange);
    }

    [TestMethod]
    public void TryParseVapourSynthUnifiedProbeOutput_ParsesHdr10MasteringDisplayAndContentLightLevel()
    {
        var output = "__FLOWENCODE_VS_PROBE__:{\"width\":3840,\"height\":2160,\"frames\":240,\"format_name\":\"YUV420P10\",\"bits\":10,\"fps_num\":24000,\"fps_den\":1001,\"_Range\":0,\"_Primaries\":9,\"_Transfer\":16,\"_Matrix\":9,\"_ChromaLocation\":2,\"MasteringDisplayPrimariesX\":[0.68,0.265,0.15],\"MasteringDisplayPrimariesY\":[0.32,0.69,0.06],\"MasteringDisplayWhitePointX\":0.3127,\"MasteringDisplayWhitePointY\":0.329,\"MasteringDisplayMaxLuminance\":1000.0,\"MasteringDisplayMinLuminance\":0.0001,\"ContentLightLevelMax\":1000,\"ContentLightLevelAverage\":400}\n";

        Assert.IsTrue(SourceVideoInfoProbe.TryParseVapourSynthUnifiedProbeOutput(output, out var info));
        Assert.AreEqual("tv", info.ColorRange);
        Assert.AreEqual("bt2020", info.ColorPrimaries);
        Assert.AreEqual("smpte2084", info.ColorTransfer);
        Assert.AreEqual("bt2020nc", info.ColorMatrix);
        Assert.AreEqual("topleft", info.ChromaLocation);
        Assert.AreEqual("G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)", info.MasteringDisplay);
        Assert.AreEqual("1000,400", info.ContentLightLevel);

        var zeroHdrOutput = "__FLOWENCODE_VS_PROBE__:{\"width\":3840,\"height\":2160,\"frames\":240,\"format_name\":\"YUV420P10\",\"bits\":10,\"fps_num\":24000,\"fps_den\":1001,\"MasteringDisplayPrimariesX\":[0,0,0],\"MasteringDisplayPrimariesY\":[0,0,0],\"MasteringDisplayWhitePointX\":0,\"MasteringDisplayWhitePointY\":0,\"MasteringDisplayMaxLuminance\":0,\"MasteringDisplayMinLuminance\":0,\"ContentLightLevelMax\":0,\"ContentLightLevelAverage\":0}\n";
        Assert.IsTrue(SourceVideoInfoProbe.TryParseVapourSynthUnifiedProbeOutput(zeroHdrOutput, out var zeroInfo));
        Assert.IsNull(zeroInfo.MasteringDisplay);
        Assert.IsNull(zeroInfo.ContentLightLevel);

        var invertedLuminanceOutput = "__FLOWENCODE_VS_PROBE__:{\"width\":3840,\"height\":2160,\"frames\":240,\"format_name\":\"YUV420P10\",\"bits\":10,\"fps_num\":24000,\"fps_den\":1001,\"MasteringDisplayPrimariesX\":[0.68,0.265,0.15],\"MasteringDisplayPrimariesY\":[0.32,0.69,0.06],\"MasteringDisplayWhitePointX\":0.3127,\"MasteringDisplayWhitePointY\":0.329,\"MasteringDisplayMaxLuminance\":100.0,\"MasteringDisplayMinLuminance\":1000.0}\n";
        Assert.IsTrue(SourceVideoInfoProbe.TryParseVapourSynthUnifiedProbeOutput(invertedLuminanceOutput, out var invertedInfo));
        Assert.IsNull(invertedInfo.MasteringDisplay);

        var yuv410Output = "__FLOWENCODE_VS_PROBE__:{\"width\":640,\"height\":480,\"frames\":24,\"format_name\":\"yuv410p\",\"bits\":0,\"fps_num\":24,\"fps_den\":1}\n";
        Assert.IsTrue(SourceVideoInfoProbe.TryParseVapourSynthUnifiedProbeOutput(yuv410Output, out var yuv410Info));
        Assert.AreEqual(8, yuv410Info.BitDepth);

        var p210Output = "__FLOWENCODE_VS_PROBE__:{\"width\":640,\"height\":480,\"frames\":24,\"format_name\":\"p210le\",\"bits\":0,\"fps_num\":24,\"fps_den\":1}\n";
        Assert.IsTrue(SourceVideoInfoProbe.TryParseVapourSynthUnifiedProbeOutput(p210Output, out var p210Info));
        Assert.AreEqual(10, p210Info.BitDepth);
    }

    private ExternalToolLocator CreateToolLocator()
    {
        var localStatePath = Path.Combine(_testRoot!, "local-state");
        var installRootPath = Path.Combine(_testRoot!, "install-root");
        var workspaceRootPath = Path.Combine(_testRoot!, "workspace");
        Directory.CreateDirectory(localStatePath);
        Directory.CreateDirectory(installRootPath);

        return new ExternalToolLocator(new LocalAppPaths(localStatePath, installRootPath, [workspaceRootPath]));
    }

    private string WriteY4mFile(int index)
    {
        var sourcePath = Path.Combine(_testRoot!, $"source-{index}.y4m");
        File.WriteAllText(sourcePath, "YUV4MPEG2 W16 H16 F24000:1001 C420\n");
        return sourcePath;
    }
}
