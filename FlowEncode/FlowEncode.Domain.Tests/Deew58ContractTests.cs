using System.Text;
using System.Text.Json;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class Deew58ContractTests
{
    // Structure and defaults from the deew 5.8.0 config template.
    private static string Config => """
        config_version = 2
        logo = 1 # preserve logo comment
        summary_sections = ['input_info', 'output_info', 'other']
        [defaults]
        pipe = 'never'
        output_to_input = true # preserve output comment
        output_template = '{stem}.{format}'
        ddp_mode = 'bluray'
        ddp_atmos_mode = 'standard'
        ac4_ims_mode = 'music'
        surround_phase_shift = false
        surround_3db_attenuation = true
        low_pass_filter = false
        truehdd_warp_mode = 'loro'
        truehdd_bed_conform = true
        [defaults.bitrates]
        dd_1_0 = 128
        dd_2_0 = 256
        dd_5_1 = 640
        ddp_1_0 = 128
        ddp_2_0 = 256
        ddp_5_1 = 768
        ac4_2_0 = 256
        ac4_5_1 = 448
        ac4_atmos = 448
        aac_2_0 = 256
        [gui_web]
        theme = 'system'
        [gui_web.web_users]
        """;

    [TestMethod]
    public void Version2Config_ReadsMovedFieldsAndOptionalDefaults()
    {
        var editor = new DeewConfigEditor(Encoding.UTF8.GetBytes(Config));
        Assert.IsTrue(editor.IsVersion2);
        Assert.AreEqual("", editor.TempPath);
        Assert.IsFalse(editor.Pipe);
        Assert.IsFalse(editor.SurroundPhaseShift);
        Assert.IsFalse(editor.LowPassFilter);
        Assert.IsTrue(editor.TrueHdBedConform);
        Assert.AreEqual("loro", editor.TrueHdWarpMode);
        Assert.AreEqual("bluray", editor.DdpMode);
        Assert.AreEqual("standard", editor.AtmosMode);
        Assert.AreEqual("music", editor.Ac4ImsMode);
        Assert.AreEqual(768, editor.Bitrates["ddp_5_1"]);
        Assert.AreEqual("{stem}.{format}", editor.OutputTemplate);
        Assert.IsTrue(editor.AttenuatesTrueHdSurround(DeewArguments.Resolve(new(Format: "thd"), 6)));
        var edited = new DeewConfigEditor(editor.Edit(null));
        Assert.AreEqual("", edited.TempPath);
        Assert.AreEqual("{stem}.{format}", edited.OutputTemplate);
        Assert.AreEqual(0L, edited.Model["logo"]);
        var editedText = Encoding.UTF8.GetString(editor.Edit(null));
        StringAssert.Contains(editedText, "logo = 0 # preserve logo comment");
        StringAssert.Contains(editedText, "output_to_input = false # preserve output comment");
    }

    [TestMethod]
    [DataRow("summary_sections = ['other', 'other']")]
    [DataRow("summary_sections = ['unknown']")]
    [DataRow("summary_sections = [1]")]
    public void Version2Config_RejectsInvalidSummary(string assignment)
    {
        var malformed = Config.Replace("summary_sections = ['input_info', 'output_info', 'other']", assignment);
        Assert.ThrowsExactly<InvalidDataException>(() => new DeewConfigEditor(Encoding.UTF8.GetBytes(malformed)));
    }

    [TestMethod]
    [DataRow("existing", DeewTempMode.OutputVolume)]
    [DataRow("existing", DeewTempMode.Custom)]
    [DataRow("existing", DeewTempMode.DeewSettings)]
    [DataRow("migrate", DeewTempMode.OutputVolume)]
    [DataRow("migrate-partial", DeewTempMode.OutputVolume)]
    [DataRow("generate", DeewTempMode.OutputVolume)]
    public async Task Version2Execution_MigratesBeforeLeaseAndUsesCorrectTempDirectory(string scenario, DeewTempMode mode)
    {
        var version2 = scenario == "existing"
            ? Config.Replace("[defaults]", "[defaults]\ntemp_path = 'configured-temp'")
            : Config;
        using var fixture = new Deew5ExecutionTests.Fixture(version2Config: version2);
        if (scenario == "existing") await File.WriteAllTextAsync(fixture.ConfigPath, version2);
        else if (scenario == "migrate-partial") await File.WriteAllTextAsync(fixture.ConfigPath, "[default_bitrates]\nddp_5_1 = 768\n");
        else if (scenario == "generate") File.Delete(fixture.ConfigPath);
        var original = File.Exists(fixture.ConfigPath) ? await File.ReadAllTextAsync(fixture.ConfigPath) : null;
        var root = Path.GetDirectoryName(fixture.ConfigPath)!;
        var request = fixture.Request(new(TempMode: mode, CustomTempRoot: Path.Combine(root, "custom"), KeepTemp: true), channels: 6);
        var plan = await new DeewPlanningService(fixture.Probes).InspectAsync(request.SourcePath, request.Deew!);
        if (scenario == "existing")
        {
            Assert.AreEqual("bluray", plan.DefaultDdpMode);
            Assert.AreEqual(768, plan.Profile.EffectiveBitrateKbps);
            StringAssert.Contains(plan.ExpectedOutputFileName, ".ddp");
        }
        if (scenario == "migrate-partial") Assert.AreEqual(768, plan.Profile.EffectiveBitrateKbps);
        if (original is not null) Assert.AreEqual(original, await File.ReadAllTextAsync(fixture.ConfigPath), "Preview must not migrate the config.");
        var result = await fixture.Runner.RunAsync(request);
        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);
        Assert.IsTrue(File.Exists(result.OutputFiles!.Single()));
        Assert.IsFalse(Directory.EnumerateFiles(fixture.InputDirectory, "*.ec3").Any());
        Assert.AreEqual(version2, await File.ReadAllTextAsync(fixture.ConfigPath));
        Assert.IsFalse(File.Exists(fixture.ConfigPath + ".flowencode-backup.json"));
        if (scenario.StartsWith("migrate", StringComparison.Ordinal))
            Assert.AreEqual(original, await File.ReadAllTextAsync(Path.Combine(root, "config_v1.toml")));
        var tokens = CommandArgumentTokenizer.Tokenize(result.DisplayCommand).ToList();
        if (mode == DeewTempMode.DeewSettings)
        {
            CollectionAssert.DoesNotContain(tokens, "--temp-path");
            Assert.AreEqual(Path.Combine(root, "configured-temp"), result.RetainedTempPath);
        }
        else
        {
            var tempIndex = tokens.IndexOf("--temp-path");
            Assert.IsTrue(tempIndex >= 0);
            Assert.AreEqual(result.RetainedTempPath, tokens[tempIndex + 1]);
            var tempRoot = mode == DeewTempMode.Custom ? Path.Combine(root, "custom") : request.OutputPath;
            Assert.AreEqual(Path.Combine(tempRoot, ".flowencode-temp", "deew", request.JobId.ToString("N"), "temp"), result.RetainedTempPath);
            Assert.IsFalse(Directory.Exists(Path.Combine(root, "configured-temp")));
        }
        Assert.IsTrue(File.Exists(Path.Combine(result.RetainedTempPath!, "intermediate.pcm")));
    }

    [TestMethod]
    public async Task Version2Cancellation_BlocksConcurrentPreviewAndRestoresOriginalConfig()
    {
        using var fixture = new Deew5ExecutionTests.Fixture(version2Config: Config);
        await File.WriteAllTextAsync(fixture.ConfigPath, Config);
        using var cancellation = new CancellationTokenSource();
        var request = fixture.Request(scenario: "cancel");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var planService = new DeewPlanningService(fixture.Probes);
        var run = fixture.Runner.RunAsync(request, new Progress<AudioProcessingProgress>(p =>
        {
            if (p.PhaseLabel == "starting") started.TrySetResult();
        }), cancellation.Token);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(20));
            var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => planService.InspectAsync(request.SourcePath, new()));
            StringAssert.Contains(error.Message, "configuration lock");
        }
        finally { cancellation.Cancel(); }
        var result = await run.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.AreEqual(EncodingJobState.Cancelled, result.State, result.Log);
        Assert.AreEqual(Config, await File.ReadAllTextAsync(fixture.ConfigPath));
        Assert.IsFalse(File.Exists(fixture.ConfigPath + ".flowencode-backup.json"));
        await planService.InspectAsync(request.SourcePath, new());
    }

    [TestMethod]
    public async Task Version2Config_WithLegacyExecutableIsRejectedWithoutChanges()
    {
        using var fixture = new Deew5ExecutionTests.Fixture();
        await File.WriteAllTextAsync(fixture.ConfigPath, Config);
        var request = fixture.Request();
        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            new DeewPlanningService(fixture.Probes).InspectAsync(request.SourcePath, new()));
        StringAssert.Contains(error.Message, "5.8.0 or newer");
        var result = await fixture.Runner.RunAsync(request);
        Assert.AreEqual(EncodingJobState.Failed, result.State);
        Assert.AreEqual(Config, await File.ReadAllTextAsync(fixture.ConfigPath));
        Assert.IsFalse(File.Exists(fixture.ConfigPath + ".flowencode-backup.json"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task InterruptedLegacyConfig_IsRecoveredBeforeVersion2Migration(bool alreadyRestored)
    {
        using var fixture = new Deew5ExecutionTests.Fixture(version2Config: Config);
        var original = Encoding.UTF8.GetBytes(Deew5ContractTests.Config);
        var temporary = new DeewConfigEditor(original).Edit(Path.Combine(Path.GetDirectoryName(fixture.ConfigPath)!, "interrupted-temp"));
        var current = alreadyRestored ? original : temporary;
        var backupPath = fixture.ConfigPath + ".flowencode-backup.json";
        await File.WriteAllBytesAsync(fixture.ConfigPath, current);
        await File.WriteAllTextAsync(backupPath, JsonSerializer.Serialize(new
        {
            Original = Convert.ToBase64String(original), Temporary = Convert.ToBase64String(temporary)
        }));
        var request = fixture.Request();
        var plan = await new DeewPlanningService(fixture.Probes).InspectAsync(request.SourcePath, new());
        Assert.AreEqual("standard", plan.DefaultDdpMode);
        Assert.IsTrue(plan.Diagnostics.Any(line => line.Contains("restored before execution")));
        CollectionAssert.AreEqual(current, await File.ReadAllBytesAsync(fixture.ConfigPath));
        Assert.IsTrue(File.Exists(backupPath));

        var result = await fixture.Runner.RunAsync(request);
        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);
        CollectionAssert.AreEqual(original, await File.ReadAllBytesAsync(Path.Combine(Path.GetDirectoryName(fixture.ConfigPath)!, "config_v1.toml")));
        Assert.AreEqual(Config, await File.ReadAllTextAsync(fixture.ConfigPath));
        Assert.IsFalse(File.Exists(backupPath));
    }

    [TestMethod]
    public async Task InterruptedConfig_WithExternalChangesRemainsBlockedWithoutLosingEitherFile()
    {
        using var fixture = new Deew5ExecutionTests.Fixture(version2Config: Config);
        var original = Encoding.UTF8.GetBytes(Config);
        var temporary = new DeewConfigEditor(original).Edit(null);
        var edited = Config + "\n# external change\n";
        var backupPath = fixture.ConfigPath + ".flowencode-backup.json";
        var backup = JsonSerializer.Serialize(new
        {
            Original = Convert.ToBase64String(original), Temporary = Convert.ToBase64String(temporary)
        });
        await File.WriteAllTextAsync(fixture.ConfigPath, edited);
        await File.WriteAllTextAsync(backupPath, backup);
        var request = fixture.Request();
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            new DeewPlanningService(fixture.Probes).InspectAsync(request.SourcePath, new()));
        StringAssert.Contains(error.Message, "edited externally");
        Assert.AreEqual(edited, await File.ReadAllTextAsync(fixture.ConfigPath));
        Assert.AreEqual(backup, await File.ReadAllTextAsync(backupPath));
    }

    [TestMethod]
    [DataRow("0.7.0", false)]
    [DataRow("0.7.1", true)]
    public async Task Version2TrueHdAtmos_RequiresUpdatedTrueHdd(string trueHddVersion, bool supported)
    {
        using var fixture = new Deew5ExecutionTests.Fixture(["dee_measure_loudness", "truehdd"], version2Config: Config);
        var root = Path.GetDirectoryName(fixture.ConfigPath)!;
        await File.WriteAllTextAsync(fixture.ConfigPath, Config);
        await File.WriteAllTextAsync(Path.Combine(root, "truehdd-version.txt"), trueHddVersion);
        var request = fixture.Request(new(MeasureOnly: true));
        var source = Path.ChangeExtension(request.SourcePath, ".mkv");
        await File.WriteAllTextAsync(source, JsonSerializer.Serialize(new
        {
            channels = 8, codec = "truehd", profile = "Dolby TrueHD + Dolby Atmos", sampleRate = "48000"
        }));
        var planService = new DeewPlanningService(fixture.Probes);
        if (supported)
        {
            var plan = await planService.InspectAsync(source, request.Deew!);
            CollectionAssert.Contains(plan.Profile.RequiredTools.ToArray(), "truehdd");
        }
        else
        {
            var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => planService.InspectAsync(source, request.Deew!));
            StringAssert.Contains(error.Message, "requires version 0.7.1");
        }
    }

    [TestMethod]
    [DataRow("0.7.1", false)]
    [DataRow("0.8.0", true)]
    public async Task Deew59TrueHdAtmos_RequiresTrueHdd080(string trueHddVersion, bool supported)
    {
        using var fixture = new Deew5ExecutionTests.Fixture(["dee_measure_loudness", "truehdd"], version2Config: Config);
        var root = Path.GetDirectoryName(fixture.ConfigPath)!;
        await File.WriteAllTextAsync(Path.Combine(root, "deew-version.txt"), "5.9.2");
        await File.WriteAllTextAsync(fixture.ConfigPath, Config);
        await File.WriteAllTextAsync(Path.Combine(root, "truehdd-version.txt"), trueHddVersion);
        var request = fixture.Request(new(MeasureOnly: true, FillGaps: false));
        var source = Path.ChangeExtension(request.SourcePath, ".mkv");
        await File.WriteAllTextAsync(source, JsonSerializer.Serialize(new
        {
            channels = 8, codec = "truehd", profile = "Dolby TrueHD + Dolby Atmos", sampleRate = "48000"
        }));
        var planService = new DeewPlanningService(fixture.Probes);
        if (supported)
        {
            var plan = await planService.InspectAsync(source, request.Deew!);
            CollectionAssert.Contains(plan.Profile.RequiredTools.ToArray(), "truehdd");
            Assert.AreEqual(false, plan.Profile.Options.FillGaps);
        }
        else
        {
            var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => planService.InspectAsync(source, request.Deew!));
            StringAssert.Contains(error.Message, "requires version 0.8.0");
        }
    }

    [TestMethod]
    public async Task Deew58_RejectsFillGapsOption()
    {
        using var fixture = new Deew5ExecutionTests.Fixture(["dee_measure_loudness", "truehdd"], version2Config: Config);
        var root = Path.GetDirectoryName(fixture.ConfigPath)!;
        await File.WriteAllTextAsync(fixture.ConfigPath, Config);
        await File.WriteAllTextAsync(Path.Combine(root, "truehdd-version.txt"), "0.8.0");
        var request = fixture.Request(new(MeasureOnly: true, FillGaps: false));
        var source = Path.ChangeExtension(request.SourcePath, ".mkv");
        await File.WriteAllTextAsync(source, JsonSerializer.Serialize(new
        {
            channels = 8, codec = "truehd", profile = "Dolby TrueHD + Dolby Atmos", sampleRate = "48000"
        }));
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            new DeewPlanningService(fixture.Probes).InspectAsync(source, request.Deew!));
        StringAssert.Contains(error.Message, "deew 5.9.0 or newer");
    }

    [TestMethod]
    public void FillGaps_NormalizesBuildsAndValidatesFormat()
    {
        var profile = DeewArguments.Resolve(new(Format: "ddp-atmos", AdditionalArguments: "--fill-gaps off"), 8, sourceIsTrueHdAtmos: true);
        Assert.AreEqual(false, profile.Options.FillGaps);
        var args = DeewArguments.Build("in.mkv", "out", profile.Options);
        var idx = args.ToList().IndexOf("-fg");
        Assert.IsTrue(idx >= 0 && args[idx + 1] == "off");

        var mo = DeewArguments.Resolve(new(Format: "ddp", MeasureOnly: true, AdditionalArguments: "-fg on"), 8, sourceIsTrueHdAtmos: true);
        Assert.AreEqual(true, mo.Options.FillGaps);

        foreach (var format in new[] { "dd", "ddp", "thd", "ac4", "aac" })
            Assert.ThrowsExactly<InvalidOperationException>(() => DeewArguments.Resolve(new(Format: format, FillGaps: true), 6));
    }

    [TestMethod]
    public void Version2Config_ReadsAndValidatesTrueHdFillGaps()
    {
        var defaultEditor = new DeewConfigEditor(Encoding.UTF8.GetBytes(Config));
        Assert.IsTrue(defaultEditor.TrueHdFillGaps);

        var disabledEditor = new DeewConfigEditor(Encoding.UTF8.GetBytes(Config.Replace("truehdd_bed_conform = true", "truehdd_bed_conform = true\ntruehdd_fill_gaps = false")));
        Assert.IsFalse(disabledEditor.TrueHdFillGaps);

        var invalid = Config.Replace("truehdd_bed_conform = true", "truehdd_fill_gaps = 'yes'");
        Assert.ThrowsExactly<InvalidDataException>(() => new DeewConfigEditor(Encoding.UTF8.GetBytes(invalid)));
    }
}
