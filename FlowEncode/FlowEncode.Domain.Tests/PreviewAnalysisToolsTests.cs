using FlowEncode.Application;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class PreviewAnalysisToolsTests
{
    [TestMethod]
    public void BuildSamplingPlan_SkipsTenMinutesOnLongMovie()
    {
        // 120 min @ 24fps = 172800 frames
        var plan = PreviewWorstFramePlanner.BuildSamplingPlan(172800, 24.0, requestedSkipMinutes: 10.0, sampleCount: 80);
        Assert.IsFalse(plan.AdjustedForShortVideo);
        Assert.AreEqual(10.0, plan.AppliedSkipMinutes, 0.01);
        Assert.AreEqual(14400, plan.StartFrame);
        Assert.AreEqual(172799 - 14400, plan.EndFrame);
        Assert.AreEqual(80, plan.SampleFrames.Count);
        Assert.IsTrue(plan.SampleFrames[0] >= 14400);
        Assert.IsTrue(plan.SampleFrames[^1] <= 172799 - 14400);
    }

    [TestMethod]
    public void BuildSamplingPlan_AutoAdjustsSkipForShortAnimeEpisode()
    {
        // 24 min @ 23.976fps ≈ 34525 frames; skipping 10+10 min would skip 83% -> auto-adjusts to 10% (2.4 min)
        var plan = PreviewWorstFramePlanner.BuildSamplingPlan(34525, 24000.0 / 1001.0, requestedSkipMinutes: 10.0, sampleCount: 60);
        Assert.IsTrue(plan.AdjustedForShortVideo);
        Assert.IsTrue(plan.AppliedSkipMinutes > 2.0 && plan.AppliedSkipMinutes < 3.0);
        Assert.AreEqual(60, plan.SampleFrames.Count);
        Assert.IsTrue(plan.StartFrame > 3000 && plan.StartFrame < 4000);
    }

    [TestMethod]
    public void SceningFormatter_GeneratesReplaceRangesAndZones()
    {
        var ranges = new[]
        {
            new PreviewSceneRange(2400, 3600, "Dark", 1.25),
            new PreviewSceneRange(100, 500, "OP", 1.1)
        };

        var replace = PreviewSceningFormatter.FormatReplaceRanges(ranges, "src16", "deband");
        Assert.AreEqual("src16 = replace_ranges(src16, deband, [(100, 500), (2400, 3600)])", replace);

        var zones = PreviewSceningFormatter.FormatEncoderZones(ranges);
        Assert.AreEqual("--zones 100,500,b=1.1/2400,3600,b=1.25", zones);

        var av1an = PreviewSceningFormatter.FormatAv1anZones(ranges);
        StringAssert.Contains(av1an, "100 501 svt-av1 --crf 18");
        StringAssert.Contains(av1an, "2400 3601 svt-av1 --crf 18");
    }

    [TestMethod]
    public void PreviewCompareScriptBuilder_IncludesNativeFallbackAndInlineScriptSupport()
    {
        var twoSource = PreviewCompareScriptBuilder.BuildTwoSourceCompareScript("a.mkv", "b.mkv", "A", "B");
        StringAssert.Contains(twoSource, "bs.VideoSource");
        StringAssert.Contains(twoSource, "lsmas.LWLibavSource");
        StringAssert.Contains(twoSource, "ffms2.Source");

        var inlineVsFile = PreviewCompareScriptBuilder.BuildScriptVsFileCompareScript(
            "clip.set_output(1)",
            "unsaved.vpy",
            ".",
            preferredOutputIndexA: 1,
            sourceBPath: "ref.mkv",
            labelA: "Draft",
            labelB: "Ref");
        StringAssert.Contains(inlineVsFile, "_flowencode_eval_script_code");
        StringAssert.Contains(inlineVsFile, "clip.set_output(1)");
        StringAssert.Contains(inlineVsFile, ", 1, \"__vapoursynth__\", inspect_source=False)");
    }

    [TestMethod]
    public void PreviewCompareScriptBuilder_UsesVspipeRunNameAndPreservesCustomSampleSnapshot()
    {
        const string customSampleScript = "\uFEFFimport awsmfunc as awf\nsample = awf.SelectRangeEvery(src, every=2400, length=80, offset=[3000, 3000])\nsample.set_output()\n";

        var encodedBytes = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(customSampleScript));
        var snapshotCompare = PreviewCompareScriptBuilder.BuildSnapshotVsFileCompareScript(
            new FlowEncode.Domain.VapourSynthScriptSnapshot(encodedBytes),
            @"C:\videos\mutiny.vpy",
            preferredOutputIndexA: 0,
            sourceBPath: @"C:\videos\mutiny-svtav1-crf17.ivf",
            labelA: "源 · mutiny.vpy",
            labelB: "成片 · mutiny-svtav1-crf17.ivf");

        StringAssert.Contains(snapshotCompare, "ns = {'__name__': run_name, '__file__': compile_path, '__package__': None}");
        StringAssert.Contains(snapshotCompare, $"base64.b64decode(\"{encodedBytes}\")");
        StringAssert.Contains(snapshotCompare, ", 0, \"__vapoursynth__\", inspect_source=False)");

        var previewCompare = PreviewCompareScriptBuilder.BuildScriptVsFileCompareScript(
            "clip.set_output(0)",
            @"C:\videos\mutiny.vpy",
            @"C:\videos",
            preferredOutputIndexA: 0,
            sourceBPath: @"C:\videos\mutiny-svtav1-crf17.ivf",
            scriptARunName: "__flowencode_vapoursynth_preview__");

        StringAssert.Contains(previewCompare, ", 0, \"__flowencode_vapoursynth_preview__\", inspect_source=False)");

        var threeWayCompare = PreviewCompareScriptBuilder.BuildScriptVsFileCompareScript(
            "import vapoursynth as vs\ncore = vs.core\nsrc = core.lsmas.LWLibavSource('a.mkv')\nclip = src.std.Crop(top=2, bottom=2)\nclip.set_output()\n",
            @"C:\videos\ep01.vpy",
            @"C:\videos",
            preferredOutputIndexA: 0,
            sourceBPath: @"C:\videos\ep01_enc.mkv",
            labelA: "源 · ep01.vpy",
            labelB: "成片 · ep01_enc.mkv",
            filteredLabel: "滤镜 · ep01.vpy");
        StringAssert.Contains(threeWayCompare, "clip_raw_source.set_output(0)");
        StringAssert.Contains(threeWayCompare, "clip_a.set_output(1)");
        StringAssert.Contains(threeWayCompare, "clip_b.set_output(2)");
        StringAssert.Contains(threeWayCompare, "1: \"滤镜 · ep01.vpy\"");
        StringAssert.Contains(threeWayCompare, "inspect_source=True)");
        Assert.IsFalse(threeWayCompare.Contains("vs.core =", StringComparison.Ordinal));
    }
}
