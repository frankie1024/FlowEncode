using System;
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
        Assert.IsFalse(folderHtmlEn.Contains("data:image/png;base64,AAAA", StringComparison.Ordinal));
    }
}
