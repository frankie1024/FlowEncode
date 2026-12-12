using System;
using System.Linq;
using FlowEncode.Application;
using FlowEncode.Domain;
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
    public void BuildUniformSampleFrames_ExpandsPreferredRangeToFitRequestedCount()
    {
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5, 6, 7, 8 },
            PreviewComparisonExportCoordinator.BuildUniformSampleFrames(10, 8, skipEdgeRatio: 0.35).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 1, 2 },
            PreviewComparisonExportCoordinator.BuildUniformSampleFrames(3, 8).ToArray());
        CollectionAssert.AreEqual(new[] { 5 },
            PreviewComparisonExportCoordinator.BuildUniformSampleFrames(10, 1).ToArray());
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

    [TestMethod]
    public void FileNameRule_CombinesSourceRegexGroupsAndFormattedNumbers()
    {
        var rule = new PreviewComparisonFileNameRule(
            new("{source}_{params}_{编码器}_{role}_f{frame:000000}_o{output:D2}_{targetFrame}.PNG",
                @"(?<编码器>x264|x265)-(?<params>crf\d{2})"),
            "对比 #01.vpy", "episode01-x265-crf18.mkv");

        Assert.AreEqual(
            "对比 #01_crf18_x265_Source_f000042_o00_42.png",
            rule.BuildFileName(42, 0, 42, "Source", "对比 #01.vpy"));
        Assert.AreEqual(
            "对比 #01_crf18_x265_Encode_f000042_o01_45.png",
            rule.BuildFileName(42, 1, 45, "Encode", "episode01-x265-crf18.mkv"));
    }

    [TestMethod]
    public void FileNameRule_DefaultTemplateMatchesDefaultExportName()
    {
        const string documentName = "ColorBars.vpy";
        var template = PreviewComparisonFileNameRule.DefaultTemplate;
        var rule = new PreviewComparisonFileNameRule(new(template), "RawSource.mkv", "ColorBars_encode.mkv", baseDocumentName: documentName);

        Assert.IsTrue(PreviewComparisonFileNameRule.IsDefaultTemplate(template));
        Assert.IsFalse(PreviewComparisonFileNameRule.IsDefaultTemplate(template.Replace("{document}", "{source}")));
        Assert.AreEqual(
            PreviewComparisonExportCoordinator.BuildComparisonExportFileName(10, 0, "Source", documentName),
            rule.BuildFileName(10, 0, 10, "Source", "RawSource.mkv"));
        Assert.AreEqual(
            PreviewComparisonExportCoordinator.BuildComparisonExportFileName(10, 1, "Encode", documentName),
            rule.BuildFileName(10, 1, 10, "Encode", "ColorBars_encode.mkv"));
    }

    [TestMethod]
    public void FileNameRule_UsesManualParametersThenCaptureThenProfile()
    {
        var profile = new EncodingProfile(EncoderKind.X265, "Test", "", "slow", "grain", "", RateControlMode.Crf,
            18.5, null, "mkv", "--rd 4", "");
        var profileRule = new PreviewComparisonFileNameRule(new("{params}_{tune}_{args}"), "src.vpy", "out.mkv", profile);
        Assert.AreEqual("x265-crf18.5-slow_grain_--rd 4.png", profileRule.BuildFileName(1, 0, 1, "Source", "src.vpy"));

        var captureRule = new PreviewComparisonFileNameRule(new("{params}", @"(?<params>crf\d+)"), "src.vpy", "out-crf22.mkv", profile);
        Assert.AreEqual("crf22.png", captureRule.BuildFileName(1, 0, 1, "Source", "src.vpy"));

        var manualRule = new PreviewComparisonFileNameRule(new("{params}", @"(?<params>crf\d+)", "qp20"), "src.vpy", "out-crf22.mkv", profile);
        Assert.AreEqual("qp20.png", manualRule.BuildFileName(1, 0, 1, "Source", "src.vpy"));
    }

    [TestMethod]
    public void FileNameRule_DoesNotOverwriteAfterSanitizingOrIgnoringCase()
    {
        var rule = new PreviewComparisonFileNameRule(new("{file}.png"), null, null);

        Assert.AreEqual("clip_name.png", rule.BuildFileName(1, 0, 1, "Source", "clip/name"));
        Assert.AreEqual("CLIP_NAME_2.png", rule.BuildFileName(1, 1, 1, "Encode", "CLIP_NAME"));
        Assert.AreEqual("clip_name_2_2.png", rule.BuildFileName(1, 2, 1, "Filtered", "clip_name_2"));
        Assert.AreEqual("_CON.png", rule.BuildFileName(1, 3, 1, "Output 3", "CON"));
    }

    [TestMethod]
    [DataRow("{unknown}")]
    [DataRow("{source:000}")]
    [DataRow("{frame:D100000}")]
    [DataRow("{frame")]
    public void FileNameRule_RejectsUnknownOrInvalidFields(string template)
    {
        Assert.ThrowsExactly<FormatException>(() => new PreviewComparisonFileNameRule(new(template), "src", "out"));
    }

    [TestMethod]
    public void ResolveDefaultSampleFrameRange_Skips5000ForLongVideosAndFallsBackForShortVideos()
    {
        Assert.AreEqual((5000, 114671 - 5000), PreviewComparisonExportCoordinator.ResolveDefaultSampleFrameRange(114672));
        Assert.AreEqual((80, 919), PreviewComparisonExportCoordinator.ResolveDefaultSampleFrameRange(1000));
        Assert.AreEqual((0, 0), PreviewComparisonExportCoordinator.ResolveDefaultSampleFrameRange(1));
        Assert.AreEqual((0, 0), PreviewComparisonExportCoordinator.ResolveDefaultSampleFrameRange(0));
    }

    [TestMethod]
    public async Task WriteHtmlFileAsync_StreamsEmbeddedPngWithoutEscapingBase64PlusOrLeakingTempFiles()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"flowencode-html-stream-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            // > 48 KiB + non-multiple-of-3 tail to exercise streaming triplets and final Base64 padding,
            // plus byte sequence 0xFB 0xEF 0xBE which encodes to "++++" in Base64.
            var payload = new byte[48 * 1024 + 17];
            for (var i = 0; i < payload.Length; i++)
            {
                payload[i] = (byte)((i * 37) & 0xFF);
            }

            payload[0] = 0xFB;
            payload[1] = 0xEF;
            payload[2] = 0xBE;

            var pngPath = Path.Combine(tempDir, "frame.png");
            await File.WriteAllBytesAsync(pngPath, payload);

            var htmlPath = Path.Combine(tempDir, "compare.html");
            var groups = new[]
            {
                new PreviewComparisonGroup(
                    "Frame 123 </script>",
                    123,
                    [new PreviewComparisonImageEntry("Source <A>", pngPath)])
            };

            await PreviewOfflineHtmlBuilder.WriteHtmlFileAsync(
                htmlPath,
                "Test <Title> & \"Quotes\"",
                groups,
                PreviewHtmlPackageMode.SingleFileEmbedded,
                isChinese: false);

            var html = await File.ReadAllTextAsync(htmlPath);
            var expectedDataUri = "data:image/png;base64," + Convert.ToBase64String(payload);

            Assert.IsTrue(html.Contains("Test &lt;Title&gt; &amp; &quot;Quotes&quot;", StringComparison.Ordinal));
            Assert.IsTrue(html.Contains(expectedDataUri, StringComparison.Ordinal), "Streamed Base64 URI must match Convert.ToBase64String verbatim.");
            Assert.IsFalse(html.Contains("\\u002B", StringComparison.Ordinal), "Base64 '+' characters must not be escaped as \\u002B.");
            Assert.IsFalse(html.Contains("Frame 123 </script>", StringComparison.Ordinal), "Closing script tag must be escaped inside JSON.");
            Assert.AreEqual(0, Directory.GetFiles(tempDir, "*.tmp").Length, "Temporary staging file must be cleaned up.");
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [TestMethod]
    public async Task WriteHtmlFileAsync_FolderLinkedNormalizesRelativePaths()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"flowencode-html-folder-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var htmlPath = Path.Combine(tempDir, "index.html");
            var groups = new[]
            {
                new PreviewComparisonGroup(
                    "Frame 1",
                    1,
                    [new PreviewComparisonImageEntry("Encode", @"images\f000001_00_Encode.png")])
            };

            await PreviewOfflineHtmlBuilder.WriteHtmlFileAsync(
                htmlPath,
                "Folder __FLOWENCODE_DATA_JSON__ & __FLOWENCODE_BTN_FLIP__",
                groups,
                PreviewHtmlPackageMode.FolderLinked,
                isChinese: true);

            var html = await File.ReadAllTextAsync(htmlPath);
            StringAssert.Contains(html, "<title>Folder __FLOWENCODE_DATA_JSON__ &amp; __FLOWENCODE_BTN_FLIP__</title>");
            Assert.IsTrue(html.Contains("images/f000001_00_Encode.png", StringComparison.Ordinal));
            Assert.IsTrue(html.Contains("FolderLinked", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
}
