using System.Text.Json;
using System.Text.RegularExpressions;
using FlowEncode.Application;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class VapourSynthSmartScriptEditorTests
{
    [TestMethod]
    public void ToggleSmartSampling_UpdatesOutputZeroAndPreservesEditsWhenToggled()
    {
        const string script = """
            from vstools import core
            src = core.std.BlankClip(length=172800)
            ref = src
            src.set_output(0)
            ref.set_output(1)
            """;

        var inserted = VapourSynthSmartScriptEditor.ToggleSmartSampling(script, ["Set the switch below to False to restore the full clip."]);
        Assert.IsTrue(VapourSynthSmartScriptEditor.IsSmartSamplingEnabled(inserted.UpdatedScript));
        StringAssert.Contains(inserted.UpdatedScript, "import awsmfunc as awf");
        StringAssert.Contains(inserted.UpdatedScript.ReplaceLineEndings("\n"), """
            # Set the switch below to False to restore the full clip.
            sample_enabled = True  # [FlowEncode Smart Sampling]
            sample = src
            if sample_enabled:
                _sample_offset = min(5000, max(0, (src.num_frames - 100) // 3))
                if src.num_frames > _sample_offset * 2 + 100:
                    sample = awf.SelectRangeEvery(src, every=3000, length=100, offset=[_sample_offset, _sample_offset])
            """.ReplaceLineEndings("\n"));
        StringAssert.Contains(inserted.UpdatedScript, "sample.set_output(0)");
        StringAssert.Contains(inserted.UpdatedScript, "ref.set_output(1)");

        var customized = inserted.UpdatedScript.Replace("length=100", "length=80", StringComparison.Ordinal)
            .ReplaceLineEndings("\r\n");
        var disabled = VapourSynthSmartScriptEditor.ToggleSmartSampling(customized);
        Assert.IsTrue(disabled.UpdatedInPlace);
        Assert.IsFalse(VapourSynthSmartScriptEditor.IsSmartSamplingEnabled(disabled.UpdatedScript));
        Assert.AreEqual(customized.Replace("sample_enabled = True", "sample_enabled = False", StringComparison.Ordinal), disabled.UpdatedScript);
        Assert.AreEqual(customized, VapourSynthSmartScriptEditor.ToggleSmartSampling(disabled.UpdatedScript).UpdatedScript);
    }

    [TestMethod]
    [DataRow("sample = src", "")]
    [DataRow("sample = src", "\nsample.set_output(2)")]
    public void ToggleSmartSampling_CreatesOutputZeroWithoutReusingAnExistingName(string sourceAssignment, string existingOutput)
    {
        var script = $"src = core.std.BlankClip()\n{sourceAssignment}{existingOutput}";

        var inserted = VapourSynthSmartScriptEditor.ToggleSmartSampling(script);

        Assert.AreEqual("sample2", inserted.ResolvedVariableName);
        StringAssert.Contains(inserted.UpdatedScript, sourceAssignment + existingOutput);
        StringAssert.Contains(inserted.UpdatedScript, "sample2 = awf.SelectRangeEvery(sample, every=3000, length=100, offset=[_sample2_offset, _sample2_offset])");
        Assert.AreEqual(0, VapourSynthSmartScriptEditor.ResolveOutputTarget(inserted.UpdatedScript).OutputIndex);
        StringAssert.Contains(inserted.UpdatedScript, "sample2.set_output()");
    }

    [TestMethod]
    public void EnsureVapourSynthRuntime_RecognizesFromVstoolsCoreWithoutDuplicatingCore()
    {
        const string draft = "from vstools import core\nsrc = core.lsmas.LWLibavSource(\"movie.mkv\")\nsrc.set_output()";

        var cropped = VapourSynthSmartScriptEditor.ApplyCrop(draft, 0, isAbsolute: false, left: 0, top: 20, widthOrRight: 0, heightOrBottom: 20);

        Assert.IsFalse(cropped.AddedImport);
        Assert.IsFalse(cropped.UpdatedScript.Contains("core = vs.core", StringComparison.Ordinal));
        StringAssert.Contains(cropped.UpdatedScript, "from vstools import core");
        StringAssert.Contains(cropped.UpdatedScript, "cropped = core.std.CropRel(src, left=0, right=0, top=20, bottom=20)");
        StringAssert.Contains(cropped.UpdatedScript, "cropped.set_output()");
    }

    [TestMethod]
    public void EnsureFromImportSymbol_IgnoresStringLiteralsContainingSymbolNameOrHash()
    {
        const string script = """
            from vstools import core
            file = R"D:\depth\ep#1.mkv"
            src = core.lsmas.LWLibavSource(file)
            src.set_output()
            """;

        var result = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            script, 0, "{symbol}({var}, 16)", fromModule: "vstools", fromSymbol: "depth", derivedVariableName: "src16");

        StringAssert.Contains(result.UpdatedScript, "from vstools import depth");
        Assert.IsFalse(result.UpdatedScript.Contains("jet_depth", StringComparison.Ordinal));
        StringAssert.Contains(result.UpdatedScript, "src16 = depth(src, 16)");
    }

    [TestMethod]
    public void SharedFilterTemplate_UsesItsOwnImportAndDoesNotOverwriteWorkVariables()
    {
        const string script = """
            import vapoursynth as video
            from other import bm3d
            clip = video.core.std.BlankClip()
            clip_work = clip
            clip.set_output(0)
            """;

        var result = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            script, 0, "{symbol}({temp})", fromModule: "vsdenoise", fromSymbol: "bm3d",
            setup: ["{temp} = {var}.resize.Point(format=vs.GRAYS)"]);

        StringAssert.Contains(result.UpdatedScript, "from other import bm3d");
        StringAssert.Contains(result.UpdatedScript, "from vsdenoise import bm3d as jet_bm3d");
        StringAssert.Contains(result.UpdatedScript, "clip_work2 = clip.resize.Point(format=video.GRAYS)");
        StringAssert.Contains(result.UpdatedScript, "clip = jet_bm3d(clip_work2)");
        StringAssert.Contains(result.UpdatedScript, "clip.set_output(0)");
    }

    [TestMethod]
    public void ResolveOutputTarget_FindsRealVariableNameForMultipleOutputs()
    {
        var script = """
            import vapoursynth as vs
            core = vs.core
            src16 = core.lsmas.LWLibavSource("bd.mkv")
            enc = core.lsmas.LWLibavSource("enc.mkv")
            src16.set_output(0)
            enc.set_output(1)
            """;

        var out0 = VapourSynthSmartScriptEditor.ResolveOutputTarget(script, 0);
        var out1 = VapourSynthSmartScriptEditor.ResolveOutputTarget(script, 1);

        Assert.AreEqual("src16", out0.VariableName);
        Assert.IsTrue(out0.FoundSetOutput);
        Assert.AreEqual("enc", out1.VariableName);
        Assert.IsTrue(out1.FoundSetOutput);
    }

    [TestMethod]
    public void ApplyCrop_UsesSemanticVariableAndUpdatesExistingCropInPlace()
    {
        var script = """
            import vapoursynth as vs
            core = vs.core
            src16 = core.lsmas.LWLibavSource("bd.mkv")
            src16.set_output()
            """;

        var first = VapourSynthSmartScriptEditor.ApplyCrop(script, 0, isAbsolute: false, left: 0, top: 140, widthOrRight: 0, heightOrBottom: 140);
        Assert.AreEqual("cropped", first.ResolvedVariableName);
        Assert.IsFalse(first.UpdatedInPlace);
        StringAssert.Contains(first.UpdatedScript, "cropped = core.std.CropRel(src16, left=0, right=0, top=140, bottom=140)");
        Assert.IsTrue(first.UpdatedScript.IndexOf("CropRel") < first.UpdatedScript.IndexOf("cropped.set_output()"));

        var second = VapourSynthSmartScriptEditor.ApplyCrop(first.UpdatedScript, 0, isAbsolute: false, left: 2, top: 138, widthOrRight: 2, heightOrBottom: 138);
        Assert.AreEqual("cropped", second.ResolvedVariableName);
        Assert.IsTrue(second.UpdatedInPlace);
        StringAssert.Contains(second.UpdatedScript, "cropped = core.std.CropRel(src16, left=2, right=2, top=138, bottom=138)");
        Assert.IsFalse(second.UpdatedScript.Contains("top=140"));
    }

    [TestMethod]
    public void ApplyAlignment_TargetsSecondaryOutputVariableBeforeSetOutput()
    {
        var script = """
            import vapoursynth as vs
            core = vs.core
            bd = core.lsmas.LWLibavSource("bd.mkv")
            web = core.lsmas.LWLibavSource("web.mkv")
            bd.set_output(0)
            web.set_output(1)
            """;

        var res = VapourSynthSmartScriptEditor.ApplyAlignment(script, outputIndex: 1, frameOffset: 12, subpixelOffsetX: 0.25, subpixelOffsetY: -0.5);
        Assert.AreEqual("aligned", res.ResolvedVariableName);
        StringAssert.Contains(res.UpdatedScript, "aligned = web[12:]");
        StringAssert.Contains(res.UpdatedScript, "aligned = aligned.resize.Spline36(src_left=0.25, src_top=-0.5)");
        Assert.IsTrue(res.UpdatedScript.IndexOf("Spline36") < res.UpdatedScript.IndexOf("aligned.set_output(1)"));
    }

    [TestMethod]
    public void ApplyDerivedVariableAndRewireOutput_UpdatesSetOutputFromSrc8ToSrc16()
    {
        var script = """
            import vapoursynth as vs
            core = vs.core
            src8 = core.lsmas.LWLibavSource("bd.mkv")
            src8.set_output()
            """;

        var res = VapourSynthSmartScriptEditor.ApplyDerivedVariableAndRewireOutput(
            script,
            outputIndex: 0,
            newVariableName: "src16",
            expressionTemplateWithPlaceholder: "core.fmtc.bitdepth({var}, bits=16)");

        Assert.AreEqual("src16", res.ResolvedVariableName);
        StringAssert.Contains(res.UpdatedScript, "src16 = core.fmtc.bitdepth(src8, bits=16)");
        StringAssert.Contains(res.UpdatedScript, "src16.set_output()");
        Assert.IsFalse(res.UpdatedScript.Contains("src8.set_output()"));
    }

    [TestMethod]
    public void ApplyFilterTemplate_PromotesBitdepthAndRewiresOutputAndAutoImports()
    {
        var script = """
            import vapoursynth as vs
            core = vs.core
            src8 = core.lsmas.LWLibavSource("bd.mkv")
            src8.set_output()
            """;

        var promoted = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            script,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "core.fmtc.bitdepth({var}, bits=16)",
            derivedVariableName: "src16");

        Assert.AreEqual("src16", promoted.ResolvedVariableName);
        StringAssert.Contains(promoted.UpdatedScript, "src16 = core.fmtc.bitdepth(src8, bits=16)");
        StringAssert.Contains(promoted.UpdatedScript, "src16.set_output()");
        Assert.IsFalse(promoted.UpdatedScript.Contains("src8.set_output()"));

        var withFrameInfo = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            promoted.UpdatedScript,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "{alias}.FrameInfo({var}, title=\"Clip\")",
            importModule: "awsmfunc",
            importAlias: "awf");

        Assert.IsTrue(withFrameInfo.AddedImport);
        Assert.AreEqual("src16", withFrameInfo.ResolvedVariableName);
        StringAssert.Contains(withFrameInfo.UpdatedScript, "import awsmfunc as awf");
        StringAssert.Contains(withFrameInfo.UpdatedScript, "src16 = awf.FrameInfo(src16, title=\"Clip\")");
        Assert.IsTrue(withFrameInfo.UpdatedScript.IndexOf("FrameInfo") < withFrameInfo.UpdatedScript.IndexOf("src16.set_output()"));
    }

    [TestMethod]
    public void ToggleBeforeAfterCompare_WrapsInPlaceAndDerivedFiltersAndRestoresCleanly()
    {
        var script = """
            import vapoursynth as vs
            core = vs.core
            src16 = core.lsmas.LWLibavSource("bd.mkv")
            src16 = core.placebo.Deband(src16, threshold=4.0)
            src16 = core.dfttest.DFTTest(src16, sigma=2.0)
            src16.set_output()
            """;

        Assert.IsFalse(VapourSynthSmartScriptEditor.IsBeforeAfterCompareEnabled(script));
        var enabled = VapourSynthSmartScriptEditor.ToggleBeforeAfterCompare(script, cursorLineNumber: 4);
        Assert.IsTrue(VapourSynthSmartScriptEditor.IsBeforeAfterCompareEnabled(enabled.UpdatedScript));
        Assert.IsFalse(enabled.UpdatedInPlace);
        StringAssert.Contains(enabled.UpdatedScript, "_fe_before = src16");
        StringAssert.Contains(enabled.UpdatedScript, "_fe_after = src16");
        Assert.IsTrue(enabled.UpdatedScript.IndexOf("_fe_after = src16") < enabled.UpdatedScript.IndexOf("DFTTest"));
        StringAssert.Contains(enabled.UpdatedScript, "_fe_before.set_output(0)");
        StringAssert.Contains(enabled.UpdatedScript, "_fe_after.set_output(1)");
        StringAssert.Contains(enabled.UpdatedScript, "# [FlowEncode A/B saved] src16.set_output()");

        var restored = VapourSynthSmartScriptEditor.ToggleBeforeAfterCompare(enabled.UpdatedScript, cursorLineNumber: 4);
        Assert.IsFalse(VapourSynthSmartScriptEditor.IsBeforeAfterCompareEnabled(restored.UpdatedScript));
        Assert.IsTrue(restored.UpdatedInPlace);
        Assert.AreEqual(script, restored.UpdatedScript);
    }

    [TestMethod]
    public void ApplyMultiLineFilterTemplate_InsertsStatementsBeforeSetOutput()
    {
        var script = """
            import vapoursynth as vs
            core = vs.core
            src = core.lsmas.LWLibavSource("dvd.mkv")
            src.set_output()
            """;

        var res = VapourSynthSmartScriptEditor.ApplyMultiLineFilterTemplate(
            script,
            outputIndex: 0,
            ["{var} = core.vivtc.VFM({var}, order=1)", "{var} = core.vivtc.VDecimate({var})"]);

        StringAssert.Contains(res.UpdatedScript, "src = core.vivtc.VFM(src, order=1)");
        StringAssert.Contains(res.UpdatedScript, "src = core.vivtc.VDecimate(src)");
        Assert.IsTrue(res.UpdatedScript.IndexOf("VDecimate") < res.UpdatedScript.IndexOf("src.set_output()"));
    }

    [TestMethod]
    public void ApplyMaskedMerge_AutoDefinesFltWhenMissing()
    {
        var scriptNoFlt = """
            import vapoursynth as vs
            core = vs.core
            sample10 = core.lsmas.LWLibavSource("a.mkv")
            sample10.set_output(0)
            """;

        var m1 = VapourSynthSmartScriptEditor.ApplyMaskedMerge(scriptNoFlt, outputIndex: 0);
        Assert.AreEqual("merged", m1.ResolvedVariableName);
        StringAssert.Contains(m1.UpdatedScript, "flt = sample10");
        StringAssert.Contains(m1.UpdatedScript, "merged = core.std.MaskedMerge(flt, sample10, mask)");
        StringAssert.Contains(m1.UpdatedScript, "merged.set_output(0)");
    }

    [TestMethod]
    public void SmartInsert_EnsuresRuntimeImportsBaseClipAndReusesCustomAliases()
    {
        // 1. Blank script -> auto-adds vs, core, BlankClip, filter, and set_output()
        var fromEmpty = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            string.Empty,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "core.placebo.Deband({var}, threshold=4.0)");
        Assert.IsTrue(fromEmpty.AddedImport);
        StringAssert.Contains(fromEmpty.UpdatedScript, "import vapoursynth as vs");
        StringAssert.Contains(fromEmpty.UpdatedScript, "core = vs.core");
        StringAssert.Contains(fromEmpty.UpdatedScript, "clip = core.std.BlankClip(");
        StringAssert.Contains(fromEmpty.UpdatedScript, "clip = core.placebo.Deband(clip, threshold=4.0)");
        StringAssert.Contains(fromEmpty.UpdatedScript, "clip.set_output()");

        // 2. Custom vs alias and missing core -> reuses 'v' and inserts 'core = v.core'
        var customVs = """
            import vapoursynth as v
            src = v.core.lsmas.LWLibavSource("a.mkv")
            src.set_output()
            """;
        var hdr = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            customVs,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "core.placebo.Tonemap({var}.resize.Spline36(format=vs.YUV444P16))");
        Assert.IsTrue(hdr.AddedImport);
        StringAssert.Contains(hdr.UpdatedScript, "core = v.core");
        StringAssert.Contains(hdr.UpdatedScript, "format=v.YUV444P16");
        Assert.IsFalse(hdr.UpdatedScript.Contains("import vapoursynth as vs"));

        // 3. Script with only set_output() and no clip assignment -> scaffolds BlankClip and inserts filter BEFORE set_output()
        var onlyOutput = """
            import vapoursynth as vs
            core = vs.core

            clip.set_output()
            """;
        var withClip = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            onlyOutput,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "core.placebo.Deband({var}, threshold=4.0)");
        StringAssert.Contains(withClip.UpdatedScript, "clip = core.std.BlankClip(");
        StringAssert.Contains(withClip.UpdatedScript, "clip = core.placebo.Deband(clip, threshold=4.0)");
        Assert.IsTrue(withClip.UpdatedScript.IndexOf("BlankClip") < withClip.UpdatedScript.IndexOf("Deband"));
        Assert.IsTrue(withClip.UpdatedScript.IndexOf("Deband") < withClip.UpdatedScript.IndexOf("clip.set_output()"));
    }

    [TestMethod]
    public void SmartInsert_PlacesLocalizedCommentsBeforeSetupAndTargetsCode()
    {
        var script = "src = make_clip()\r\nsrc.set_output(0)\r\nother.set_output(1)\r\n";
        var result = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            script, 0, "{temp}.process()", derivedVariableName: "out",
            setup: ["{temp} = Filter({var})"],
            comments: ["radius 是处理半径。", "0 跳过处理。"]);

        var lines = result.UpdatedScript.Split("\r\n");
        CollectionAssert.AreEqual(new[]
        {
            "src = make_clip()", "# radius 是处理半径。", "# 0 跳过处理。", "src_work = Filter(src)",
            "out = src_work.process()", "out.set_output(0)", "other.set_output(1)", ""
        }, lines);
        Assert.AreEqual("src_work = Filter(src)", lines[result.TargetLineNumber - 1]);
    }

    [TestMethod]
    public void ApplyCrop_ReplacesMultiLineCropWithoutOrphanArguments()
    {
        var script = """
            import vapoursynth as vs
            core = vs.core
            src = core.lsmas.LWLibavSource("bd.mkv")
            src = core.std.CropRel(
                src,
                left=0,
                right=0,
                top=140,
                bottom=140
            )
            src.set_output()
            """;

        var updated = VapourSynthSmartScriptEditor.ApplyCrop(script, 0, isAbsolute: false, left: 2, top: 138, widthOrRight: 2, heightOrBottom: 138);
        Assert.IsTrue(updated.UpdatedInPlace);
        StringAssert.Contains(updated.UpdatedScript, "src = core.std.CropRel(src, left=2, right=2, top=138, bottom=138)");
        Assert.IsFalse(updated.UpdatedScript.Contains("top=140"));
        Assert.IsFalse(updated.UpdatedScript.Contains("bottom=140"));
    }

    [TestMethod]
    public void EnsureImports_DoesNotSplitMultiLineFromImportOrIndentedImport()
    {
        var script = """
            import vapoursynth as vs
            from vstools import (
                core,
                replace_ranges,
            )

            def helper():
                import math
                return math.pi

            src = core.lsmas.LWLibavSource("bd.mkv")
            src.set_output()
            """;

        var res = VapourSynthSmartScriptEditor.ToggleSmartSampling(script);
        Assert.IsTrue(res.AddedImport);
        var importIdx = res.UpdatedScript.IndexOf("import awsmfunc as awf", StringComparison.Ordinal);
        var closeParenIdx = res.UpdatedScript.IndexOf(")", StringComparison.Ordinal);
        var defIdx = res.UpdatedScript.IndexOf("def helper():", StringComparison.Ordinal);
        Assert.IsTrue(importIdx > closeParenIdx && importIdx < defIdx);
    }

    [TestMethod]
    public void ToggleBeforeAfterCompare_NoOpsOnFirstAssignmentWithoutPriorClip()
    {
        var script = """
            import vapoursynth as vs
            core = vs.core
            src = core.lsmas.LWLibavSource("bd.mkv")
            src.set_output()
            """;

        var res = VapourSynthSmartScriptEditor.ToggleBeforeAfterCompare(script, cursorLineNumber: 3);
        Assert.AreEqual(script, res.UpdatedScript);
    }

    [TestMethod]
    public void SmartInsert_AfterSmartSampling_AssignsDistinctSemanticVariablesAndDeduplicates()
    {
        const string draft = "from vstools import core\nsrc = core.lsmas.LWLibavSource(R\"F:\\yp\\tr\\00001 PID 4113.avc\")\nsrc.set_output()";
        var sampled = VapourSynthSmartScriptEditor.ToggleSmartSampling(draft);
        Assert.AreEqual("sample", sampled.ResolvedVariableName);

        var denoised = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            sampled.UpdatedScript,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "{symbol}(backend={symbol}.Backend.CPU).denoise({var}, sigma=2.0)",
            fromModule: "vsdenoise",
            fromSymbol: "DFTTest",
            derivedVariableName: "denoise");

        Assert.AreEqual("denoise", denoised.ResolvedVariableName);
        StringAssert.Contains(denoised.UpdatedScript, "denoise = DFTTest(backend=DFTTest.Backend.CPU).denoise(sample, sigma=2.0)");
        StringAssert.Contains(denoised.UpdatedScript, "denoise.set_output()");
        Assert.IsFalse(denoised.UpdatedScript.Contains("sample = DFTTest", StringComparison.Ordinal));
        Assert.IsFalse(denoised.UpdatedScript.Contains("sample.set_output()", StringComparison.Ordinal));

        var denoisedAgain = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            denoised.UpdatedScript,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "{symbol}({var}, h=0.8, tr=1, a=2, backend={symbol}.Backend.CPU)",
            fromModule: "vsdenoise",
            fromSymbol: "nl_means",
            derivedVariableName: "denoise");

        Assert.AreEqual("denoise2", denoisedAgain.ResolvedVariableName);
        StringAssert.Contains(denoisedAgain.UpdatedScript, "denoise2 = nl_means(denoise, h=0.8, tr=1, a=2, backend=nl_means.Backend.CPU)");
        StringAssert.Contains(denoisedAgain.UpdatedScript, "denoise2.set_output()");

        var debanded = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            denoisedAgain.UpdatedScript,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "{symbol}({var}, radius=16, thr=48, grain=0)",
            fromModule: "vsdeband",
            fromSymbol: "f3k_deband",
            derivedVariableName: "deband");

        Assert.AreEqual("deband", debanded.ResolvedVariableName);
        StringAssert.Contains(debanded.UpdatedScript, "deband = f3k_deband(denoise2, radius=16, thr=48, grain=0)");
        StringAssert.Contains(debanded.UpdatedScript, "deband.set_output()");
    }

    [TestMethod]
    public void SmartInsert_DeduplicatesAgainstExistingVariablesImportsFunctionsAndNumericSuffixes()
    {
        // String literal containing "denoise" and "sample" must not trigger false collisions.
        const string scriptWithPathStrings = """
            from vstools import core
            file = R"D:\sample\denoise\movie.mkv"
            src = core.lsmas.LWLibavSource(file)
            src.set_output()
            """;

        var sampled = VapourSynthSmartScriptEditor.ToggleSmartSampling(scriptWithPathStrings);
        Assert.AreEqual("sample", sampled.ResolvedVariableName);

        var denoised = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            sampled.UpdatedScript, 0, "{symbol}(backend={symbol}.Backend.CPU).denoise({var}, sigma=2.0)",
            fromModule: "vsdenoise", fromSymbol: "DFTTest", derivedVariableName: "denoise");
        Assert.AreEqual("denoise", denoised.ResolvedVariableName);

        // Numeric-ending variable names use an underscore separator (src16 -> src16_2, not src162).
        const string scriptWithSrc16AndCollisions = """
            from vstools import core, depth
            from custom import denoise
            def deband(clip):
                return clip
            src = core.lsmas.LWLibavSource("a.mkv")
            src16 = depth(src, 16)
            src16.set_output()
            """;

        var secondBit16 = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            scriptWithSrc16AndCollisions, 0, "{symbol}({var}, 16)",
            fromModule: "vstools", fromSymbol: "depth", derivedVariableName: "src16");
        Assert.AreEqual("src16_2", secondBit16.ResolvedVariableName);
        StringAssert.Contains(secondBit16.UpdatedScript, "src16_2 = depth(src16, 16)");
        StringAssert.Contains(secondBit16.UpdatedScript, "src16_2.set_output()");

        // Colliding with an imported name ("denoise") resolves to "denoise2".
        var noShadowImport = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            scriptWithSrc16AndCollisions, 0, "DFTTest().denoise({var})",
            derivedVariableName: "denoise");
        Assert.AreEqual("denoise2", noShadowImport.ResolvedVariableName);
        StringAssert.Contains(noShadowImport.UpdatedScript, "denoise2 = DFTTest().denoise(src16)");

        // Colliding with a defined function ("deband") resolves to "deband2".
        var noShadowDef = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            scriptWithSrc16AndCollisions, 0, "f3k_deband({var})",
            derivedVariableName: "deband");
        Assert.AreEqual("deband2", noShadowDef.ResolvedVariableName);
        StringAssert.Contains(noShadowDef.UpdatedScript, "deband2 = f3k_deband(src16)");
    }

    [TestMethod]
    public void ApplyCrop_InPlaceUpdatePreservesSourceClipForMethodStyleAndDerivedCrop()
    {
        const string methodStyleScript = """
            from vstools import core
            src = core.lsmas.LWLibavSource("bd.mkv")
            cropped = src.std.CropRel(left=0, top=2, right=0, bottom=2)
            cropped.set_output()
            """;

        var updated = VapourSynthSmartScriptEditor.ApplyCrop(
            methodStyleScript, 0, isAbsolute: false, left: 4, top: 140, widthOrRight: 4, heightOrBottom: 140);
        Assert.IsTrue(updated.UpdatedInPlace);
        Assert.AreEqual("cropped", updated.ResolvedVariableName);
        StringAssert.Contains(updated.UpdatedScript, "cropped = core.std.CropRel(src, left=4, right=4, top=140, bottom=140)");
        StringAssert.Contains(updated.UpdatedScript, "cropped.set_output()");
    }

    [TestMethod]
    public void ToggleFrameInfo_InsertsManagedBlockWithClipTitleAndPreservesEditsOnToggle()
    {
        const string script = """
            from vstools import core
            from vsdenoise import DFTTest
            src = core.std.BlankClip(length=1000)
            denoise = DFTTest(backend=DFTTest.Backend.CPU).denoise(src, sigma=2.0)
            denoise.set_output()
            """;

        var enabled = VapourSynthSmartScriptEditor.ToggleFrameInfo(script, ["Set the switch below to False to disable FrameInfo."]);
        Assert.IsTrue(VapourSynthSmartScriptEditor.IsFrameInfoEnabled(enabled.UpdatedScript));
        Assert.AreEqual("frameinfo", enabled.ResolvedVariableName);
        StringAssert.Contains(enabled.UpdatedScript, "import awsmfunc as awf");
        StringAssert.Contains(enabled.UpdatedScript, "frameinfo_enabled = True  # [FlowEncode FrameInfo]");
        StringAssert.Contains(enabled.UpdatedScript, "frameinfo = awf.FrameInfo(denoise, title=\"denoise\")");
        StringAssert.Contains(enabled.UpdatedScript, "frameinfo.set_output()");

        var customized = enabled.UpdatedScript.Replace("title=\"denoise\"", "title=\"Custom Title\"", StringComparison.Ordinal);
        var disabled = VapourSynthSmartScriptEditor.ToggleFrameInfo(customized);
        Assert.IsTrue(disabled.UpdatedInPlace);
        Assert.IsFalse(VapourSynthSmartScriptEditor.IsFrameInfoEnabled(disabled.UpdatedScript));
        Assert.AreEqual(customized.Replace("frameinfo_enabled = True", "frameinfo_enabled = False", StringComparison.Ordinal), disabled.UpdatedScript);
        Assert.AreEqual(customized, VapourSynthSmartScriptEditor.ToggleFrameInfo(disabled.UpdatedScript).UpdatedScript);
    }

    [TestMethod]
    public void AnalyzeEncodePreflight_DetectsManagedDebugItemsAndAdvisoryRisks()
    {
        const string baseScript = "from vstools import core\nsrc = core.lsmas.LWLibavSource(\"movie.mkv\")\nsrc.set_output()";
        var cleanReport = VapourSynthSmartScriptEditor.AnalyzeEncodePreflight(baseScript);
        Assert.IsFalse(cleanReport.HasAnyIssue);

        var withSamplingAndFrameInfo = VapourSynthSmartScriptEditor.ToggleFrameInfo(
            VapourSynthSmartScriptEditor.ToggleSmartSampling(baseScript).UpdatedScript).UpdatedScript;
        var managedReport = VapourSynthSmartScriptEditor.AnalyzeEncodePreflight(withSamplingAndFrameInfo);
        Assert.IsTrue(managedReport.HasActiveSampling);
        Assert.IsTrue(managedReport.HasActiveManagedFrameInfo);
        Assert.IsFalse(managedReport.HasManualDebugOverlay);
        Assert.IsTrue(managedReport.HasAutoFixableIssues);

        // Turning off managed FrameInfo should NOT trigger manual overlay warning.
        var turnedOffFrameInfo = VapourSynthSmartScriptEditor.ToggleFrameInfo(withSamplingAndFrameInfo).UpdatedScript;
        var offReport = VapourSynthSmartScriptEditor.AnalyzeEncodePreflight(turnedOffFrameInfo);
        Assert.IsFalse(offReport.HasActiveManagedFrameInfo);
        Assert.IsFalse(offReport.HasManualDebugOverlay);

        const string riskyScript = """
            from vstools import core
            src = core.lsmas.LWLibavSource("a.mkv")
            annotated = src.text.Text("debug")
            annotated.set_output(0)
            src.set_output(1)
            """;

        var riskyReport = VapourSynthSmartScriptEditor.AnalyzeEncodePreflight(riskyScript);
        Assert.IsFalse(riskyReport.HasAutoFixableIssues);
        Assert.IsTrue(riskyReport.HasManualDebugOverlay);
        Assert.IsTrue(riskyReport.HasMultipleOutputs);
        Assert.AreEqual(2, riskyReport.OutputCount);

        // Hardsubbing via sub.Subtitle should NOT be flagged as a debug overlay.
        const string hardsubScript = """
            from vstools import core
            src = core.lsmas.LWLibavSource("a.mkv")
            subbed = src.sub.Subtitle("dialogue.ass")
            subbed.set_output(0)
            """;
        Assert.IsFalse(VapourSynthSmartScriptEditor.AnalyzeEncodePreflight(hardsubScript).HasManualDebugOverlay);

        // Bare FrameInfo(...) / frame_info(...) imports should also be detected, while function definitions should not.
        const string bareFrameInfoScript = """
            from vstools import core
            from awsmfunc import FrameInfo
            src = core.lsmas.LWLibavSource("a.mkv")
            out = FrameInfo(src, "Source")
            out.set_output(0)
            """;
        Assert.IsTrue(VapourSynthSmartScriptEditor.AnalyzeEncodePreflight(bareFrameInfoScript).HasManualDebugOverlay);

        const string snakeFrameInfoScript = """
            from vstools import core
            src = core.lsmas.LWLibavSource("a.mkv")
            out = frame_info(src, "Source")
            out.set_output(0)
            """;
        Assert.IsTrue(VapourSynthSmartScriptEditor.AnalyzeEncodePreflight(snakeFrameInfoScript).HasManualDebugOverlay);

        const string defOnlyScript = """
            from vstools import core
            def FrameInfo(clip):
                return clip
            src = core.lsmas.LWLibavSource("a.mkv")
            src.set_output(0)
            """;
        Assert.IsFalse(VapourSynthSmartScriptEditor.AnalyzeEncodePreflight(defOnlyScript).HasManualDebugOverlay);
    }

    [TestMethod]
    public void PipelineOutlineAndTemporaryNodePreview_ExtractsStagesAndTruncatesDownstreamFilters()
    {
        const string draft = "from vstools import core\nsrc = core.lsmas.LWLibavSource(\"movie.mkv\")\nsrc.set_output()";
        var sampled = VapourSynthSmartScriptEditor.ToggleSmartSampling(draft).UpdatedScript;
        var denoised = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            sampled, 0, "{symbol}(backend={symbol}.Backend.CPU).denoise({var}, sigma=2.0)",
            fromModule: "vsdenoise", fromSymbol: "DFTTest", derivedVariableName: "denoise").UpdatedScript;
        var debanded = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            denoised, 0, "{symbol}({var}, radius=16, thr=48, grain=0)",
            fromModule: "vsdeband", fromSymbol: "f3k_deband", derivedVariableName: "deband").UpdatedScript;

        var nodes = VapourSynthSmartScriptEditor.ExtractPipelineNodes(debanded);
        CollectionAssert.AreEqual(new[] { "src", "sample", "denoise", "deband" }, nodes.Select(n => n.VariableName).ToArray());
        Assert.IsFalse(nodes[0].IsOutputTarget);
        Assert.IsTrue(nodes[^1].IsOutputTarget);
        StringAssert.Contains(nodes[1].Summary, "SelectRangeEvery");

        // Cursor inside the indented "if sample_enabled:" block resolves back to the "sample" node.
        var sampleNode = nodes[1];
        var atCursor = VapourSynthSmartScriptEditor.FindPipelineNodeAtOrBeforeLine(debanded, sampleNode.LineNumber + 2);
        Assert.IsNotNull(atCursor);
        Assert.AreEqual("sample", atCursor.VariableName);

        // Previewing "sample" includes its if-block and omits downstream DFTTest / f3k_deband completely.
        var tempPreview = VapourSynthSmartScriptEditor.BuildTemporaryNodePreviewScript(debanded, sampleNode.VariableName, sampleNode.LineNumber);
        StringAssert.Contains(tempPreview, "SelectRangeEvery");
        StringAssert.Contains(tempPreview, "sample.set_output(0)");
        Assert.IsFalse(tempPreview.Contains("DFTTest(", StringComparison.Ordinal));
        Assert.IsFalse(tempPreview.Contains("f3k_deband(", StringComparison.Ordinal));
    }

    [TestMethod]
    public void AnalyzeEncodePreflight_IgnoresFlowEncodeRepairBlockOutputAndAlphaCrop()
    {
        var repairedScript = string.Join('\n',
            "from vstools import core",
            "src = core.std.BlankClip(width=1920, height=1080)",
            "src.set_output(0)",
            "# FlowEncode repair",
            "_fe_repair_alpha = core.std.BlankClip(width=1920, height=1080)",
            "_fe_repair_alpha = _fe_repair_alpha.std.Crop(top=21, bottom=21)",
            "_fe_repaired = src",
            "_fe_repaired.set_output(0, alpha=_fe_repair_alpha)");

        var report = VapourSynthSmartScriptEditor.AnalyzeEncodePreflight(repairedScript);
        Assert.AreEqual(1, report.OutputCount);
        Assert.IsFalse(report.HasAnyIssue);
    }

    [TestMethod]
    public void AnalyzeEncodePreflight_HandlesVsviewPreviewGuardAndUnguardedImports()
    {
        var guardedVsviewScript = string.Join('\n',
            "import vapoursynth as vs",
            "core = vs.core",
            "src = core.std.BlankClip(width=1920, height=1080)",
            "flt = src.std.FlipVertical()",
            "try:",
            "    from vsview.api.info import is_preview",
            "except ImportError:",
            "    is_preview = lambda: False",
            "if is_preview():",
            "    from vsview import set_output",
            "    set_output(src, 'Source')",
            "    set_output(flt, 'Filtered')",
            "else:",
            "    flt.set_output(0)");

        var guardedReport = VapourSynthSmartScriptEditor.AnalyzeEncodePreflight(guardedVsviewScript);
        Assert.AreEqual(1, guardedReport.OutputCount);
        Assert.IsFalse(guardedReport.HasMultipleOutputs);
        Assert.IsFalse(guardedReport.HasUnguardedVsviewImport);
        Assert.IsFalse(guardedReport.HasAnyIssue);

        var unguardedVsviewScript = string.Join('\n',
            "from vsview import set_output",
            "import vapoursynth as vs",
            "src = vs.core.std.BlankClip()",
            "flt = src.std.FlipVertical()",
            "set_output(src, 'Source')",
            "set_output(flt, 'Filtered')");

        var unguardedReport = VapourSynthSmartScriptEditor.AnalyzeEncodePreflight(unguardedVsviewScript);
        Assert.AreEqual(2, unguardedReport.OutputCount);
        Assert.IsTrue(unguardedReport.HasMultipleOutputs);
        Assert.IsTrue(unguardedReport.HasUnguardedVsviewImport);
        Assert.IsTrue(unguardedReport.HasAdvisoryWarnings);
    }

    [TestMethod]
    public void ToggleBeforeAfterCompare_SkipsPureStringLiteralAssignments()
    {
        var script = string.Join('\n',
            "from vstools import core",
            "file = R\"D:\\movie.mkv\"",
            "src = core.lsmas.LWLibavSource(file)",
            "src.set_output(0)");

        // Line 3 is `src = ...`; `file` is a pure string literal and must not be treated as a clip.
        var result = VapourSynthSmartScriptEditor.ToggleBeforeAfterCompare(script, 3);
        Assert.AreEqual(script, result.UpdatedScript);
    }

    [TestMethod]
    public void BuildTemporaryNodePreviewScript_PreservesValidSyntaxForIndentedSetOutput()
    {
        var script = string.Join('\n',
            "from vstools import core",
            "src = core.std.BlankClip()",
            "if True:",
            "    src.set_output(0)",
            "flt = src.std.FlipVertical()",
            "flt.set_output(0)");

        var temp = VapourSynthSmartScriptEditor.BuildTemporaryNodePreviewScript(script, "flt", 5);
        StringAssert.Contains(temp, "    pass  # [FlowEncode Node Preview] src.set_output(0)");
        StringAssert.Contains(temp, "flt.set_output(0)");
    }

    [TestMethod]
    public void BuildTemporaryNodeCompareScript_ComparesDerivedGuardedAndInPlaceNodesWithoutDownstream()
    {
        var script = string.Join('\n',
            "from vstools import core",
            "file = R\"D:\\movie.mkv\"",
            "src = core.lsmas.LWLibavSource(file)",
            "cropped = core.std.CropRel(src, left=220, right=220)",
            "sample_enabled = True",
            "sample = cropped",
            "if sample_enabled:",
            "    sample = sample.std.Trim(0, 100)",
            "denoise = sample.std.BoxBlur()",
            "denoise.set_output(0)");

        // First clip node has no prior clip to compare against.
        Assert.IsNull(VapourSynthSmartScriptEditor.BuildTemporaryNodeCompareScript(script, "src", 3));

        // Comparing `cropped` compares src vs cropped and omits downstream sample/denoise.
        var cropCompare = VapourSynthSmartScriptEditor.BuildTemporaryNodeCompareScript(script, "cropped", 4);
        Assert.IsNotNull(cropCompare);
        Assert.AreEqual("src", cropCompare.BeforeVariableName);
        Assert.AreEqual("cropped", cropCompare.AfterVariableName);
        StringAssert.Contains(cropCompare.Script, "_fe_before = src");
        StringAssert.Contains(cropCompare.Script, "_fe_after = cropped");
        StringAssert.Contains(cropCompare.Script, "__flowencode_output_names__ = {0: \"Before (src)\", 1: \"After (cropped)\"}");
        StringAssert.Contains(cropCompare.Script, "_fe_before.set_output(0)");
        StringAssert.Contains(cropCompare.Script, "_fe_after.set_output(1)");
        Assert.IsFalse(cropCompare.Script.Contains("BoxBlur", StringComparison.Ordinal));
        Assert.IsTrue(cropCompare.Script.IndexOf("_fe_before = src", StringComparison.Ordinal)
            < cropCompare.Script.IndexOf("cropped = core.std.CropRel", StringComparison.Ordinal));
        Assert.IsTrue(cropCompare.Script.IndexOf("cropped = core.std.CropRel", StringComparison.Ordinal)
            < cropCompare.Script.IndexOf("_fe_after = cropped", StringComparison.Ordinal));

        // Comparing guarded `sample` includes the `if sample_enabled:` block before `_fe_after = sample`.
        var sampleCompare = VapourSynthSmartScriptEditor.BuildTemporaryNodeCompareScript(script, "sample", 6);
        Assert.IsNotNull(sampleCompare);
        Assert.AreEqual("cropped", sampleCompare.BeforeVariableName);
        Assert.AreEqual("sample", sampleCompare.AfterVariableName);
        Assert.IsTrue(sampleCompare.Script.IndexOf("sample.std.Trim(0, 100)", StringComparison.Ordinal)
            < sampleCompare.Script.IndexOf("_fe_after = sample", StringComparison.Ordinal));
        Assert.IsFalse(sampleCompare.Script.Contains("BoxBlur", StringComparison.Ordinal));

        // Existing managed `# [FlowEncode A/B]` blocks are stripped cleanly when building temporary node compare.
        var toggled = VapourSynthSmartScriptEditor.ToggleBeforeAfterCompare(script, 4).UpdatedScript;
        var nodesAfterToggle = VapourSynthSmartScriptEditor.ExtractPipelineNodes(toggled);
        var croppedNode = nodesAfterToggle.Single(n => n.VariableName == "cropped");
        var cleanCompare = VapourSynthSmartScriptEditor.BuildTemporaryNodeCompareScript(toggled, croppedNode.VariableName, croppedNode.LineNumber);
        Assert.IsNotNull(cleanCompare);
        Assert.AreEqual("src", cleanCompare.BeforeVariableName);
        Assert.AreEqual("cropped", cleanCompare.AfterVariableName);
        Assert.AreEqual(1, cleanCompare.Script.Split("_fe_before = ").Length - 1);
        Assert.AreEqual(1, cleanCompare.Script.Split("_fe_after = ").Length - 1);

        // In-place reassignment uses generic Before / After output labels.
        var inPlaceScript = string.Join('\n',
            "from vstools import core",
            "clip = core.std.BlankClip()",
            "clip = clip.std.FlipVertical()",
            "clip.set_output(0)");
        var inPlaceCompare = VapourSynthSmartScriptEditor.BuildTemporaryNodeCompareScript(inPlaceScript, "clip", 3);
        Assert.IsNotNull(inPlaceCompare);
        Assert.AreEqual("clip", inPlaceCompare.BeforeVariableName);
        Assert.AreEqual("clip", inPlaceCompare.AfterVariableName);
        StringAssert.Contains(inPlaceCompare.Script, "__flowencode_output_names__ = {0: \"Before\", 1: \"After\"}");
    }

    [TestMethod]
    public void ToggleSmartSampling_MidPipeline_InsertsBetweenNodesAndRewiresDownstream()
    {
        var script = string.Join('\n',
            "from vstools import core",
            "from vstools import depth",
            "",
            "src = core.std.BlankClip()",
            "out10 = depth(src, 10, dither_type=\"error_diffusion\")",
            "",
            "# crop comment",
            "cropped = out10.std.CropRel(left=0, top=2, right=0, bottom=2)",
            "fix = core.edgefixer.Continuity(cropped, left=0, right=0, top=1, bottom=1)",
            "fix.set_output()");

        // Cursor on the blank line (line 6) between out10 and cropped.
        var inserted = VapourSynthSmartScriptEditor.ToggleSmartSampling(
            script,
            ["Smart sampling"],
            insertAtLineNumber: 6);

        Assert.AreEqual("sample", inserted.ResolvedVariableName);
        Assert.IsTrue(inserted.AddedImport);
        StringAssert.Contains(inserted.UpdatedScript, "import awsmfunc as awf");
        StringAssert.Contains(inserted.UpdatedScript, "sample = out10");
        StringAssert.Contains(inserted.UpdatedScript, "awf.SelectRangeEvery(out10,");
        StringAssert.Contains(inserted.UpdatedScript, "cropped = sample.std.CropRel(left=0, top=2, right=0, bottom=2)");
        StringAssert.Contains(inserted.UpdatedScript, "fix = core.edgefixer.Continuity(cropped, left=0, right=0, top=1, bottom=1)");
        StringAssert.Contains(inserted.UpdatedScript, "fix.set_output()");

        // Verify pipeline order is src -> out10 -> sample -> cropped -> fix and crop comment stays attached to cropped.
        var nodes = VapourSynthSmartScriptEditor.ExtractPipelineNodes(inserted.UpdatedScript);
        CollectionAssert.AreEqual(
            new[] { "src", "out10", "sample", "cropped", "fix" },
            nodes.Select(static n => n.VariableName).ToArray());
        Assert.IsTrue(inserted.UpdatedScript.IndexOf("sample = awf.SelectRangeEvery", StringComparison.Ordinal)
            < inserted.UpdatedScript.IndexOf("# crop comment", StringComparison.Ordinal));
        Assert.IsTrue(inserted.UpdatedScript.IndexOf("# crop comment", StringComparison.Ordinal)
            < inserted.UpdatedScript.IndexOf("cropped = sample.std.CropRel", StringComparison.Ordinal));

        // Toggling smart sampling again turns it off in place.
        var disabled = VapourSynthSmartScriptEditor.ToggleSmartSampling(inserted.UpdatedScript, insertAtLineNumber: 6);
        Assert.IsTrue(disabled.UpdatedInPlace);
        Assert.IsFalse(VapourSynthSmartScriptEditor.IsSmartSamplingEnabled(disabled.UpdatedScript));
        StringAssert.Contains(disabled.UpdatedScript, "sample_enabled = False");
    }

    [TestMethod]
    public void ApplyFilterTemplate_MidPipeline_RewiresOnlyCodeReferencesAndHandlesImports()
    {
        var script = string.Join('\n',
            "from vstools import core",
            "from vstools import depth",
            "",
            "src = core.std.BlankClip()",
            "out10 = depth(src, 10, dither_type=\"error_diffusion\")",
            "# keep out10 in comment",
            "out10_work = out10.resize.Point(format=out10.format.id)",
            "deband = core.std.MaskedMerge(out10, out10_work, out10.std.Prewitt())",
            "tagged = deband.sub.Subtitle(\"out10\")",
            "def helper(out10):",
            "    return out10",
            "tagged.set_output()");

        // Cursor on out10's line (line 5) inserts edgefixer right after out10 and adds vsdeband/awf import if needed.
        var inserted = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            script,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "awf.bbmod({var}, top=2, bottom=2)",
            importModule: "awsmfunc",
            importAlias: "awf",
            derivedVariableName: "bbmod",
            insertAtLineNumber: 5);

        Assert.AreEqual("bbmod", inserted.ResolvedVariableName);
        Assert.IsTrue(inserted.AddedImport);
        StringAssert.Contains(inserted.UpdatedScript, "bbmod = awf.bbmod(out10, top=2, bottom=2)");
        // Comment, string literal, out10_work identifier, and def helper(out10) must remain intact.
        StringAssert.Contains(inserted.UpdatedScript, "# keep out10 in comment");
        StringAssert.Contains(inserted.UpdatedScript, "out10_work = bbmod.resize.Point(format=bbmod.format.id)");
        StringAssert.Contains(inserted.UpdatedScript, "deband = core.std.MaskedMerge(bbmod, out10_work, bbmod.std.Prewitt())");
        StringAssert.Contains(inserted.UpdatedScript, "tagged = deband.sub.Subtitle(\"out10\")");
        StringAssert.Contains(inserted.UpdatedScript, "def helper(out10):\n    return out10");
        StringAssert.Contains(inserted.UpdatedScript, "tagged.set_output()");
    }

    [TestMethod]
    public void ApplyFilterTemplate_MidPipeline_StopsRewiringAfterTopLevelRebindingAndRespectsGuardBlocks()
    {
        // In-place reassignment script: clip -> clip (depth) -> clip (crop) -> clip.set_output()
        var inPlaceScript = string.Join('\n',
            "from vstools import core",
            "from vstools import depth",
            "clip = core.std.BlankClip()",
            "clip = depth(clip, 16)",
            "clip = clip.std.CropRel(left=0, top=2, right=0, bottom=2)",
            "clip.set_output()");

        var spliced = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            inPlaceScript,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "core.edgefixer.Continuity({var}, top=1, bottom=1)",
            derivedVariableName: "fix",
            insertAtLineNumber: 4);

        StringAssert.Contains(spliced.UpdatedScript, "fix = core.edgefixer.Continuity(clip, top=1, bottom=1)");
        StringAssert.Contains(spliced.UpdatedScript, "clip = fix.std.CropRel(left=0, top=2, right=0, bottom=2)");
        StringAssert.Contains(spliced.UpdatedScript, "clip.set_output()");

        // Guarded block: cursor inside `if sample_enabled:` must insert AFTER the guard block, not split it.
        var guardedScript = string.Join('\n',
            "from vstools import core",
            "import awsmfunc as awf",
            "src = core.std.BlankClip()",
            "sample_enabled = True  # [FlowEncode Smart Sampling]",
            "sample = src",
            "if sample_enabled:",
            "    sample = awf.SelectRangeEvery(src, every=3000, length=100)",
            "cropped = sample.std.CropRel(top=2)",
            "cropped.set_output()");

        var afterGuard = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            guardedScript,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "core.edgefixer.Continuity({var}, top=1)",
            derivedVariableName: "fix",
            insertAtLineNumber: 6);

        Assert.IsTrue(afterGuard.UpdatedScript.IndexOf("sample = awf.SelectRangeEvery", StringComparison.Ordinal)
            < afterGuard.UpdatedScript.IndexOf("fix = core.edgefixer.Continuity(sample, top=1)", StringComparison.Ordinal));
        StringAssert.Contains(afterGuard.UpdatedScript, "cropped = fix.std.CropRel(top=2)");
        StringAssert.Contains(afterGuard.UpdatedScript, "cropped.set_output()");
    }

    [TestMethod]
    public void ApplyFilterTemplate_CursorAtHeaderOrTail_FallsBackToTailInsertion()
    {
        var script = string.Join('\n',
            "from vstools import core",
            "src = core.std.BlankClip()",
            "cropped = src.std.CropRel(top=2)",
            "cropped.set_output()");

        // Cursor on line 1 (imports, before any pipeline node) appends at the tail before set_output().
        var fromHeader = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            script,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "core.edgefixer.Continuity({var}, top=1)",
            derivedVariableName: "fix",
            insertAtLineNumber: 1);

        StringAssert.Contains(fromHeader.UpdatedScript, "fix = core.edgefixer.Continuity(cropped, top=1)");
        StringAssert.Contains(fromHeader.UpdatedScript, "fix.set_output()");

        // Cursor on the last pipeline node (line 3) also appends at the tail before set_output().
        var fromTailNode = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            script,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "core.edgefixer.Continuity({var}, top=1)",
            derivedVariableName: "fix",
            insertAtLineNumber: 3);

        StringAssert.Contains(fromTailNode.UpdatedScript, "fix = core.edgefixer.Continuity(cropped, top=1)");
        StringAssert.Contains(fromTailNode.UpdatedScript, "fix.set_output()");
    }

    [TestMethod]
    public void ApplyFilterTemplate_MidPipeline_RespectsConditionalRebindingAndSiblingClauses()
    {
        var singleIfScript = string.Join('\n',
            "from vstools import core",
            "clip = core.std.BlankClip()",
            "if crop_enabled:",
            "    clip = clip.std.CropRel(top=2)",
            "    clip = clip.std.FlipVertical()",
            "out = clip.std.AssumeFPS(fpsnum=24000, fpsden=1001)",
            "out.set_output()");

        var singleIfResult = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            singleIfScript,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "core.edgefixer.Continuity({var}, top=1)",
            derivedVariableName: "fix",
            insertAtLineNumber: 2);

        StringAssert.Contains(singleIfResult.UpdatedScript, "fix = core.edgefixer.Continuity(clip, top=1)");
        StringAssert.Contains(singleIfResult.UpdatedScript, "    clip = fix.std.CropRel(top=2)");
        StringAssert.Contains(singleIfResult.UpdatedScript, "    clip = clip.std.FlipVertical()");
        StringAssert.Contains(singleIfResult.UpdatedScript, "out = clip.std.AssumeFPS(fpsnum=24000, fpsden=1001)");
        StringAssert.Contains(singleIfResult.UpdatedScript, "out.set_output()");

        var ifElseScript = string.Join('\n',
            "from vstools import core",
            "clip = core.std.BlankClip()",
            "if cond:",
            "    clip = clip.std.CropRel(top=2)",
            "elif clip.width > 1000:",
            "    clip = clip.std.AddBorders(top=2)",
            "else:",
            "    other = clip.std.FlipHorizontal()",
            "out = clip.std.AssumeFPS(fpsnum=24000, fpsden=1001)",
            "out.set_output()");

        var ifElseResult = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            ifElseScript,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "core.edgefixer.Continuity({var}, top=1)",
            derivedVariableName: "fix",
            insertAtLineNumber: 2);

        StringAssert.Contains(ifElseResult.UpdatedScript, "    clip = fix.std.CropRel(top=2)");
        StringAssert.Contains(ifElseResult.UpdatedScript, "elif fix.width > 1000:");
        StringAssert.Contains(ifElseResult.UpdatedScript, "    clip = fix.std.AddBorders(top=2)");
        StringAssert.Contains(ifElseResult.UpdatedScript, "    other = fix.std.FlipHorizontal()");
        StringAssert.Contains(ifElseResult.UpdatedScript, "out = clip.std.AssumeFPS(fpsnum=24000, fpsden=1001)");
        StringAssert.Contains(ifElseResult.UpdatedScript, "out.set_output()");
    }

    [TestMethod]
    public void ApplyFilterTemplate_MidPipeline_PreservesOtherOutputSetOutputCalls()
    {
        var multiOutputScript = string.Join('\n',
            "from vstools import core",
            "src = core.std.BlankClip()",
            "out = src.std.CropRel(top=2)",
            "out.set_output(0)",
            "src.set_output(1)");

        var edited = VapourSynthSmartScriptEditor.ApplyFilterTemplate(
            multiOutputScript,
            outputIndex: 0,
            expressionTemplateWithPlaceholder: "core.edgefixer.Continuity({var}, top=1)",
            derivedVariableName: "fix",
            insertAtLineNumber: 2);

        StringAssert.Contains(edited.UpdatedScript, "fix = core.edgefixer.Continuity(src, top=1)");
        StringAssert.Contains(edited.UpdatedScript, "out = fix.std.CropRel(top=2)");
        StringAssert.Contains(edited.UpdatedScript, "out.set_output(0)");
        StringAssert.Contains(edited.UpdatedScript, "src.set_output(1)");
    }
}
