using System.Text;
using System.Text.Json;
using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class Deew5ExecutionTests
{
    [TestMethod]
    public async Task StageEstimate_UpdatesWithoutNewEventsResetsOnStageChangeAndClearsAtCompletion()
    {
        using var fixture = new Fixture();
        var updates = new System.Collections.Concurrent.ConcurrentQueue<AudioProcessingProgress>();
        var result = await fixture.Runner.RunAsync(fixture.Request(scenario: "stage-eta"),
            new InlineProgress(updates.Enqueue));

        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);
        var estimated = updates.FirstOrDefault(p => p.PhaseLabel == "ffmpeg" && p.Telemetry?.Remaining.HasValue == true);
        Assert.IsNotNull(estimated, "A silent stage must gain an estimate after five seconds.");
        Assert.AreEqual(.075, estimated.ProgressFraction!.Value, .000001);
        Assert.IsNull(estimated.Telemetry!.SpeedMultiplier);
        Assert.IsNull(estimated.Telemetry.BitrateKbps);
        Assert.IsNull(estimated.Telemetry.EstimatedOutputBytes);
        var measure = updates.Where(p => p.PhaseLabel == "measure").ToArray();
        Assert.IsTrue(measure.Length > 0);
        Assert.IsTrue(measure.All(p => p.Telemetry?.Remaining is null));
        Assert.IsTrue(measure.Any(p => p.Telemetry?.DeewDb == -27));
        Assert.IsNull(updates.Last().Telemetry);
        Assert.AreEqual(result.Log, updates.Last().LogSnapshot);
    }

    [TestMethod]
    public async Task LiveLogs_ForwardActualOutputWithoutLosingProgressOrTruncatingFinalLog()
    {
        using var fixture = new Fixture();
        var updates = new System.Collections.Concurrent.ConcurrentQueue<AudioProcessingProgress>();
        var result = await fixture.Runner.RunAsync(fixture.Request(scenario: "live-log"),
            new InlineProgress(updates.Enqueue));

        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);
        var live = updates.FirstOrDefault(p => p.State == EncodingJobState.Running
            && p.LogSnapshot?.Contains("实际 stdout 输出") == true
            && p.LogSnapshot.Contains("实际 stderr 输出"));
        Assert.IsNotNull(live, result.Log + "\n" + JsonSerializer.Serialize(updates));
        Assert.AreEqual(.7, live.ProgressFraction!.Value, .000001);
        Assert.AreEqual("encode", live.PhaseLabel);
        Assert.IsNull(live.Telemetry, "Unavailable deew metrics must not produce empty telemetry placeholders.");
        StringAssert.Contains(live.LogSnapshot!, "输入摘要 0");
        StringAssert.Contains(live.LogSnapshot!, "输入摘要 59");
        StringAssert.Contains(live.DetailLine, "实际 stdout 输出");
        Assert.IsFalse(live.LogSnapshot!.Contains('\u001b'));
        StringAssert.Contains(result.Log, "warning: 测试诊断");
        StringAssert.Contains(result.Log, "末尾未换行");
        Assert.AreEqual(result.Log, updates.Last().LogSnapshot);
        Assert.AreEqual(1.0, updates.Last().ProgressFraction);
    }

    [TestMethod]
    public async Task OutputCollision_PreflightsAllMediaBeforePublishingAnyFile()
    {
        using var fixture = new Fixture();
        var request = fixture.Request(scenario: "collision") with { OverwriteOutput = false };
        var source = Path.Combine(fixture.InputDirectory, "a-source.wav");
        File.Move(request.SourcePath, source);
        request = request with { SourcePath = source };
        Directory.CreateDirectory(request.OutputPath);
        var existing = Path.Combine(request.OutputPath, "z-conflict.ec3");
        await File.WriteAllTextAsync(existing, "existing output");

        var result = await fixture.Runner.RunAsync(request);

        Assert.AreEqual(EncodingJobState.Failed, result.State, result.Log);
        Assert.AreEqual("existing output", await File.ReadAllTextAsync(existing));
        Assert.IsFalse(File.Exists(Path.Combine(request.OutputPath,
            Path.GetFileNameWithoutExtension(request.SourcePath) + ".ec3")));
        Assert.AreEqual(0, result.OutputFiles!.Count);
        StringAssert.Contains(result.Summary, "Recoverable output retained:");
        Assert.AreEqual(fixture.InitialConfig, await File.ReadAllTextAsync(fixture.ConfigPath));
    }

    [TestMethod]
    public async Task Encoding_PublishesOnlyNewMediaAndRestoresConfig()
    {
        using var fixture = new Fixture();
        var request = fixture.Request(new(KeepLog: true));
        Directory.CreateDirectory(request.OutputPath);
        var existing = Path.Combine(request.OutputPath, "older.ec3");
        await File.WriteAllTextAsync(existing, "older output");
        var result = await fixture.Runner.RunAsync(request);
        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);
        Assert.AreEqual(1, result.OutputFiles!.Count);
        Assert.AreEqual(3, result.DiagnosticFiles!.Count);
        Assert.IsTrue(result.OutputFiles.All(File.Exists));
        Assert.AreEqual("older output", await File.ReadAllTextAsync(existing));
        Assert.IsFalse(Directory.EnumerateFiles(fixture.InputDirectory).Any(p => Path.GetExtension(p) == ".ec3"));
        Assert.IsFalse(Directory.EnumerateFiles(request.OutputPath, "*", SearchOption.TopDirectoryOnly).Any(p => p.EndsWith(".html")));
        Assert.AreEqual(fixture.InitialConfig, await File.ReadAllTextAsync(fixture.ConfigPath));
        Assert.IsFalse(Directory.Exists(Path.Combine(request.OutputPath, ".flowencode-temp")));
    }

    [TestMethod]
    [DataRow("empty")][DataRow("error-tail")]
    public async Task EmptyStagingOrTailError_CannotUseAnOldFileAsSuccess(string scenario)
    {
        using var fixture = new Fixture();
        var request = fixture.Request(scenario: scenario);
        Directory.CreateDirectory(request.OutputPath);
        var old = Path.Combine(request.OutputPath, "source.ec3"); await File.WriteAllTextAsync(old, "old");
        var result = await fixture.Runner.RunAsync(request);
        Assert.AreEqual(EncodingJobState.Failed, result.State, result.Log);
        Assert.AreEqual(0, result.OutputFiles!.Count);
        Assert.AreEqual("old", await File.ReadAllTextAsync(old));
        if (scenario == "error-tail") StringAssert.Contains(result.Summary, "error appended after done");
    }

    [TestMethod]
    [DataRow(5)][DataRow(7)][DataRow(8)]
    public async Task Measurement_ReturnsLoudnessWithoutMediaOrFormatEncoder(int channels)
    {
        using var fixture = new Fixture(channels >= 7 ? ["dee_measure_loudness", "dee_shim"] : ["dee_measure_loudness"]);
        var result = await fixture.Runner.RunAsync(fixture.Request(new(Format: "aac", MeasureOnly: true, Dialnorm: -30), channels: channels));
        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);
        Assert.AreEqual(-27, result.LoudnessDb); Assert.IsNull(result.DialnormDb);
        Assert.AreEqual(0, result.OutputFiles!.Count);
    }

    [TestMethod]
    public async Task Measurement_WithoutDbFailsEvenWithRequestedDialnorm()
    {
        using var fixture = new Fixture();
        var result = await fixture.Runner.RunAsync(fixture.Request(new(MeasureOnly: true, Dialnorm: -27), "missing-db"));
        Assert.AreEqual(EncodingJobState.Failed, result.State); Assert.IsNull(result.LoudnessDb);
    }

    [TestMethod]
    public async Task DirectDialnorm_IsNotReportedAsMeasuredLoudness()
    {
        using var fixture = new Fixture(["dee_ddp_encoder"]);
        var result = await fixture.Runner.RunAsync(fixture.Request(new(Dialnorm: -27)));
        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);
        Assert.AreEqual(-27, result.DialnormDb); Assert.IsNull(result.LoudnessDb);
    }

    [TestMethod]
    [DataRow("success", true)][DataRow("failure", true)][DataRow("failure", false)]
    public async Task KeepTemp_PreservesOnlyRequestedIntermediates(string scenario, bool keep)
    {
        using var fixture = new Fixture();
        var request = fixture.Request(new(KeepTemp: keep), scenario);
        var result = await fixture.Runner.RunAsync(request);
        if (keep)
        {
            Assert.IsNotNull(result.RetainedTempPath); Assert.IsTrue(File.Exists(Path.Combine(result.RetainedTempPath, "intermediate.pcm")));
            Assert.IsFalse(File.Exists(Path.Combine(Path.GetDirectoryName(result.RetainedTempPath)!, "events.jsonl")));
        }
        else { Assert.IsNull(result.RetainedTempPath); Assert.IsFalse(Directory.Exists(Path.Combine(request.OutputPath, ".flowencode-temp"))); }
    }

    [TestMethod]
    [DataRow(true)][DataRow(false)]
    public async Task Cancellation_KillsWaitsDrainsAndRestoresBeforeReturning(bool abort)
    {
        using var fixture = new Fixture();
        using var cts = new CancellationTokenSource();
        var request = fixture.Request(new(KeepTemp: true, KeepLog: true), "cancel");
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reporter = new InlineProgress(p => { if (p.PhaseLabel == "starting") started.TrySetResult(); });
        var run = fixture.Runner.RunAsync(request, reporter, cts.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(20));
        if (abort) fixture.Runner.Abort(request.JobId); else cts.Cancel();
        var result = await run.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.AreEqual(EncodingJobState.Cancelled, result.State, result.Log);
        Assert.IsNotNull(result.RetainedTempPath);
        var childId = int.Parse(await File.ReadAllTextAsync(Path.Combine(result.RetainedTempPath, "process-id.txt")));
        try
        {
            using var child = System.Diagnostics.Process.GetProcessById(childId);
            Assert.IsTrue(child.HasExited, "Cancellation must finish the child before returning.");
        }
        catch (ArgumentException) { /* The OS has already removed the exited process. */ }
        Assert.AreEqual(fixture.InitialConfig, await File.ReadAllTextAsync(fixture.ConfigPath));
        Assert.IsTrue(result.DiagnosticFiles!.Any(p => p.EndsWith("flowencode.log")));
    }

    [TestMethod]
    public async Task Exit130_IsCancellationEvenWithoutHostToken()
    {
        using var fixture = new Fixture();
        var result = await fixture.Runner.RunAsync(fixture.Request(scenario: "exit130"));
        Assert.AreEqual(EncodingJobState.Cancelled, result.State);
        Assert.AreEqual(0, result.OutputFiles!.Count);
    }

    [TestMethod]
    public async Task SelectedAudioTrack_IsUsedForLayoutDependenciesAndOutput()
    {
        using var fixture = new Fixture();
        var result = await fixture.Runner.RunAsync(fixture.Request(new(TrackIndex: 1, DdpMode: "bluray"), channels: 2));
        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);
        StringAssert.EndsWith(result.OutputFiles![0], ".eb3");
        var tokens = CommandArgumentTokenizer.Tokenize(result.DisplayCommand).ToList();
        Assert.AreEqual("1", tokens[tokens.IndexOf("-ti") + 1]);
    }

    [TestMethod]
    public async Task MissingConfig_IsInitializedOnceAndNewBaselineIsPreserved()
    {
        using var fixture = new Fixture(); File.Delete(fixture.ConfigPath);
        var first = await fixture.Runner.RunAsync(fixture.Request(new(NoPhaseShift: true)));
        Assert.AreEqual(EncodingJobState.Completed, first.State, first.Log);
        var tokens = CommandArgumentTokenizer.Tokenize(first.DisplayCommand).ToList();
        var spsIndex = tokens.IndexOf("-sps");
        Assert.IsTrue(spsIndex >= 0 && tokens[spsIndex + 1] == "off");
        var generated = await File.ReadAllBytesAsync(fixture.ConfigPath);
        StringAssert.Contains(Encoding.UTF8.GetString(generated), "pipe = 'auto'");
        var second = await fixture.Runner.RunAsync(fixture.Request());
        Assert.AreEqual(EncodingJobState.Completed, second.State, second.Log);
        CollectionAssert.AreEqual(generated, await File.ReadAllBytesAsync(fixture.ConfigPath));
    }

    [TestMethod]
    public async Task MalformedExistingConfig_IsNeverReset()
    {
        using var fixture = new Fixture(); const string invalid = "logo = 'bad'\n";
        await File.WriteAllTextAsync(fixture.ConfigPath, invalid);
        var result = await fixture.Runner.RunAsync(fixture.Request());
        Assert.AreEqual(EncodingJobState.Failed, result.State);
        Assert.AreEqual(invalid, await File.ReadAllTextAsync(fixture.ConfigPath));
    }

    internal sealed class Fixture : IDisposable
    {
        private readonly string _root = Deew5ContractTests.NewRoot();
        public string InputDirectory => Path.Combine(_root, "input");
        public string ConfigPath => Path.Combine(_root, "config.toml");
        public string InitialConfig { get; }
        public CliAudioProcessingRunner Runner { get; }
        public IToolProbeService Probes { get; }
        public Fixture(string[]? tools = null, string? version2Config = null)
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "ToolStub"))) File.Copy(file, Path.Combine(_root, Path.GetFileName(file)));
            var extension = OperatingSystem.IsWindows() ? ".exe" : "";
            var stub = Path.Combine(_root, "FlowEncode.ToolStub" + extension);
            foreach (var name in new[] { "deew", "ffmpeg", "ffprobe" }.Concat(tools ?? ["dee_ddp_encoder", "dee_measure_loudness", "dee_shim"]))
            {
                var directory = name.StartsWith("dee_") && name != "dee_shim" ? Path.Combine(_root, "dee") : _root;
                Directory.CreateDirectory(directory);
                // All apphosts resolve the same managed stub assembly in their executable directory.
                foreach (var file in Directory.EnumerateFiles(_root, "FlowEncode.ToolStub.*").Where(p => !p.EndsWith(".exe")))
                    if (directory != _root) File.Copy(file, Path.Combine(directory, Path.GetFileName(file)), true);
                var target = Path.Combine(directory, name + extension); File.Copy(stub, target);
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(target, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            Directory.CreateDirectory(InputDirectory);
            InitialConfig = version2Config is not null
                ? Deew5ContractTests.Config
                : "config_version = 2\nlogo = 1 # keep this comment\nsummary_sections = ['deew_info', 'binaries', 'input_info', 'output_info', 'other']\n" +
                  "[defaults]\npipe = 'auto'\ntemp_path = ''\nmax_instances = '50%'\noutput_to_input = true # do not write beside source\noutput_template = '{stem}'\n" +
                  "ddp_mode = 'standard'\nddp_atmos_mode = 'streaming'\nac4_ims_mode = 'general'\n" +
                  "surround_phase_shift = true\nlow_pass_filter = true\nsurround_3db_attenuation = false\ntruehdd_warp_mode = ''\ntruehdd_bed_conform = false\ntruehdd_fill_gaps = true\n" +
                  "[defaults.bitrates]\ndd_1_0 = 128\ndd_2_0 = 256\ndd_5_1 = 640\nddp_1_0 = 128\nddp_2_0 = 256\nddp_5_1 = 640\nddp_7_1_standard = 1024\nddp_7_1_bluray = 1024\n" +
                  "ddp_atmos_streaming = 768\nddp_atmos_standard = 1024\nddp_atmos_bluray = 1280\nac4_2_0 = 192\nac4_5_1 = 384\nac4_atmos = 384\nac4_ims = 256\naac_2_0 = 256\n" +
                  "[gui_web]\ntheme = 'system'\n[gui_web.web_users]\n";
            File.WriteAllText(ConfigPath, InitialConfig, new UTF8Encoding(false));
            if (version2Config is not null)
            {
                File.WriteAllText(Path.Combine(_root, "deew-version.txt"), "5.10.0");
                File.WriteAllText(Path.Combine(_root, "deew-v2-template.toml"), version2Config);
            }
            Probes = new Probe(_root, extension);
            Runner = new CliAudioProcessingRunner(Probes, new Settings());
        }
        public AudioProcessingRequest Request(DeewOptions? options = null, string scenario = "success", int channels = 2)
        {
            var source = Path.Combine(InputDirectory, "中文 source.wav");
            File.WriteAllText(source, JsonSerializer.Serialize(new { scenario, channels }));
            return new(Guid.NewGuid(), source, Path.Combine(_root, "output"), AudioProcessingMode.Ddp, null, [], 60, channels, "stereo", null, false, options);
        }
        public void Dispose()
        {
            // Windows can briefly retain an image-file lock after the child has exited.
            for (var attempt = 0; ; attempt++)
            {
                try { Directory.Delete(_root, true); return; }
                catch (IOException) when (attempt < 20) { Thread.Sleep(100); }
                catch (UnauthorizedAccessException) when (attempt < 20) { Thread.Sleep(100); }
            }
        }
    }

    private sealed class Probe(string root, string extension) : IToolProbeService
    {
        public Task<ToolProbeResult> ProbeAsync(RegisteredToolKind kind, CancellationToken cancellationToken = default) => Task.FromResult(new ToolProbeResult(kind, ReadinessState.Ready, ToolDetectionSource.ManualSelection, "test", Path.Combine(root, kind.ToString().ToLowerInvariant() + extension), "test", "", ""));
        public Task<IReadOnlyList<ToolProbeResult>> ProbeAllAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public void InvalidateCache() { }
    }
    private sealed class Settings : IAppSettingsService
    {
        public AppSettings Load() => AppSettings.Default;
        public void Save(AppSettings settings) { }
    }
    private sealed class InlineProgress(Action<AudioProcessingProgress> report) : IProgress<AudioProcessingProgress>
    { public void Report(AudioProcessingProgress value) => report(value); }
}
