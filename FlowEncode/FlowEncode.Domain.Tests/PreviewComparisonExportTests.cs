using System;
using System.Linq;
using FlowEncode.Application;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class PreviewComparisonExportTests
{
    [TestMethod]
    public void ResolveHtmlPackageMode_UsesTenFrameThreshold()
    {
        Assert.AreEqual(PreviewHtmlPackageMode.SingleFileEmbedded, PreviewComparisonExportCoordinator.ResolveHtmlPackageMode(1));
        Assert.AreEqual(PreviewHtmlPackageMode.SingleFileEmbedded, PreviewComparisonExportCoordinator.ResolveHtmlPackageMode(10));
        Assert.AreEqual(PreviewHtmlPackageMode.FolderLinked, PreviewComparisonExportCoordinator.ResolveHtmlPackageMode(11));
        Assert.AreEqual(PreviewHtmlPackageMode.SingleFileEmbedded, PreviewComparisonExportCoordinator.ResolveHtmlPackageMode(25, PreviewHtmlPackageModePreference.SingleFileEmbedded));
        Assert.AreEqual(PreviewHtmlPackageMode.FolderLinked, PreviewComparisonExportCoordinator.ResolveHtmlPackageMode(3, PreviewHtmlPackageModePreference.FolderLinked));
    }

    [TestMethod]
    public void BuildUniformSampleFrames_ReturnsOrderedUniqueInRangeFrames()
    {
        var frames = PreviewComparisonExportCoordinator.BuildUniformSampleFrames(1000, 8);
        Assert.AreEqual(8, frames.Count);
        Assert.IsTrue(frames[0] >= 70 && frames[0] <= 90);
        Assert.IsTrue(frames[^1] >= 900 && frames[^1] <= 930);
        for (var i = 1; i < frames.Count; i++)
        {
            Assert.IsTrue(frames[i] > frames[i - 1]);
        }
    }

    [TestMethod]
    public void BuildHtml_EscapesTitleEmbedsLinksAndLocalizesUi()
    {
        var groups = new[]
        {
            new PreviewComparisonGroup("#100", 100,
            [
                new PreviewComparisonImageEntry("Source", "images/a.png", "data:image/png;base64,AAAA"),
                new PreviewComparisonImageEntry("Encode", "images/b.png", "data:image/png;base64,BBBB")
            ])
        };

        var singleHtml = PreviewOfflineHtmlBuilder.BuildHtml("Test </script> <Comp>", groups, PreviewHtmlPackageMode.SingleFileEmbedded, isChinese: true);
        StringAssert.Contains(singleHtml, "lang=\"zh-CN\"");
        StringAssert.Contains(singleHtml, "data:image/png;base64,AAAA");
        StringAssert.Contains(singleHtml, "Test &lt;/script&gt; &lt;Comp&gt;");
        Assert.IsFalse(singleHtml.Contains("</script> <Comp>", StringComparison.Ordinal));

        var folderHtmlEn = PreviewOfflineHtmlBuilder.BuildHtml("Folder Comp", groups, PreviewHtmlPackageMode.FolderLinked, isChinese: false);
        StringAssert.Contains(folderHtmlEn, "lang=\"en\"");
        StringAssert.Contains(folderHtmlEn, "images/a.png");
        StringAssert.Contains(folderHtmlEn, ">Heatmap<");
        StringAssert.Contains(folderHtmlEn, "bottom: 12px;");
        Assert.IsFalse(folderHtmlEn.Contains("data:image/png;base64,AAAA", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ResolveFrameInfoLabels_MapsCompareOutputsToSourceAndEncode()
    {
        var zhCompare = PreviewComparisonExportCoordinator.ResolveFrameInfoLabels(
        [
            new PreviewExportOutputSpec(0, "源 · movie.mkv"),
            new PreviewExportOutputSpec(1, "成片 · movie_out.mkv")
        ]);
        CollectionAssert.AreEqual(new[] { "Source", "Encode" }, new System.Collections.ArrayList(zhCompare.ToArray()));

        var enCompare = PreviewComparisonExportCoordinator.ResolveFrameInfoLabels(
        [
            new PreviewExportOutputSpec(0, "Source · movie.mkv"),
            new PreviewExportOutputSpec(1, "Encode · movie_out.mkv")
        ]);
        CollectionAssert.AreEqual(new[] { "Source", "Encode" }, new System.Collections.ArrayList(enCompare.ToArray()));

        var swappedCompare = PreviewComparisonExportCoordinator.ResolveFrameInfoLabels(
        [
            new PreviewExportOutputSpec(1, "成片 · movie_out.mkv"),
            new PreviewExportOutputSpec(0, "源 · movie.mkv")
        ]);
        CollectionAssert.AreEqual(new[] { "Encode", "Source" }, new System.Collections.ArrayList(swappedCompare.ToArray()));

        var genericTwoOutputs = PreviewComparisonExportCoordinator.ResolveFrameInfoLabels(
        [
            new PreviewExportOutputSpec(0, "raw.mkv"),
            new PreviewExportOutputSpec(1, "rip.mkv")
        ]);
        CollectionAssert.AreEqual(new[] { "Source", "Encode" }, new System.Collections.ArrayList(genericTwoOutputs.ToArray()));

        var threeOutputs = PreviewComparisonExportCoordinator.ResolveFrameInfoLabels(
        [
            new PreviewExportOutputSpec(0, "Output 0"),
            new PreviewExportOutputSpec(1, "Output 1"),
            new PreviewExportOutputSpec(2, "Output 2")
        ]);
        CollectionAssert.AreEqual(new[] { "Source", "Filtered", "Encode" }, new System.Collections.ArrayList(threeOutputs.ToArray()));

        var threeWayZh = PreviewComparisonExportCoordinator.ResolveFrameInfoLabels(
        [
            new PreviewExportOutputSpec(0, "源 · ep01.vpy"),
            new PreviewExportOutputSpec(1, "滤镜 · ep01.vpy"),
            new PreviewExportOutputSpec(2, "成片 · ep01_hevc.mkv")
        ]);
        CollectionAssert.AreEqual(new[] { "Source", "Filtered", "Encode" }, new System.Collections.ArrayList(threeWayZh.ToArray()));

        var fourOutputs = PreviewComparisonExportCoordinator.ResolveFrameInfoLabels(
        [
            new PreviewExportOutputSpec(0, "Output 0"),
            new PreviewExportOutputSpec(1, "Output 1"),
            new PreviewExportOutputSpec(2, "Output 2"),
            new PreviewExportOutputSpec(3, "Alt Encode")
        ]);
        CollectionAssert.AreEqual(new[] { "Source", "Filtered", "Encode", "Alt Encode" }, new System.Collections.ArrayList(fourOutputs.ToArray()));
    }

    [TestMethod]
    public void BuildComparisonExportFileName_UsesSixDigitFrameOutputIndexRoleAndBaseName()
    {
        var specs = new[]
        {
            new PreviewExportOutputSpec(0, "源 · episode01.vpy"),
            new PreviewExportOutputSpec(1, "滤镜 · episode01.vpy"),
            new PreviewExportOutputSpec(2, "成片 · episode01_hevc.mkv")
        };

        var baseName = PreviewComparisonExportCoordinator.ResolveComparisonExportBaseName(
            specs,
            sourceFilePath: null,
            fallbackDocumentName: "对比：源 · episode01.vpy ↔ 成片 · episode01_hevc.mkv");
        Assert.AreEqual("episode01.vpy", baseName);

        Assert.AreEqual(
            "f000100_00_Source · episode01.vpy.png",
            PreviewComparisonExportCoordinator.BuildComparisonExportFileName(100, 0, "Source", baseName));
        Assert.AreEqual(
            "f000100_01_Filtered · episode01.vpy.png",
            PreviewComparisonExportCoordinator.BuildComparisonExportFileName(100, 1, "Filtered", baseName));
        Assert.AreEqual(
            "f000100_02_Encode · episode01.vpy.png",
            PreviewComparisonExportCoordinator.BuildComparisonExportFileName(100, 2, "Encode", baseName));
        Assert.AreEqual(
            "f172800_01_Encode · movie.mkv.png",
            PreviewComparisonExportCoordinator.BuildComparisonExportFileName(172800, 1, "Encode", "movie.mkv"));
        Assert.AreEqual(
            "f000042_00_Source.png",
            PreviewComparisonExportCoordinator.BuildComparisonExportFileName(42, 0, "Source", null));
    }
}
