using System.Diagnostics;
using System.Runtime.Versioning;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
[SupportedOSPlatform("windows")]
public sealed class VshipToolchainAndSpotCheckTests
{
    [TestMethod]
    public void VshipPluginPackage_ImportReplaceAndUninstallOnlyManagesImportedFiles()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var pluginsDir = Directory.CreateDirectory(Path.Combine(root.Path, "vs-plugins")).FullName;
        var settingsRoot = Path.Combine(root.Path, "settings");
        var unrelatedPlugin = Path.Combine(pluginsDir, "vszip.dll");
        File.WriteAllText(unrelatedPlugin, "keep-me");

        var vulkanDll = Path.Combine(root.Path, "downloads", "libvship_VULKAN.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(vulkanDll)!);
        File.WriteAllText(vulkanDll, "vulkan-vship");

        var first = VshipPluginPackage.Import(vulkanDll, pluginsDir, settingsRoot);
        Assert.IsTrue(VshipPluginPackage.HasManagedInstallation(settingsRoot));
        CollectionAssert.AreEqual(new[] { "libvship_VULKAN.dll" }, first.ImportedFiles);
        Assert.IsTrue(File.Exists(Path.Combine(pluginsDir, "libvship_VULKAN.dll")));

        var nvidiaDir = Directory.CreateDirectory(Path.Combine(root.Path, "downloads", "libvship_NVIDIA")).FullName;
        File.WriteAllText(Path.Combine(nvidiaDir, "libvship.dll"), "cuda-vship");
        File.WriteAllText(Path.Combine(nvidiaDir, "cudart64_12.dll"), "cuda-rt");

        var second = VshipPluginPackage.Import(nvidiaDir, pluginsDir, settingsRoot);
        CollectionAssert.AreEquivalent(new[] { "libvship.dll", "cudart64_12.dll" }, second.ImportedFiles);
        Assert.IsFalse(File.Exists(Path.Combine(pluginsDir, "libvship_VULKAN.dll")));
        Assert.IsTrue(File.Exists(Path.Combine(pluginsDir, "libvship.dll")));
        Assert.IsTrue(File.Exists(Path.Combine(pluginsDir, "cudart64_12.dll")));

        VshipPluginPackage.Uninstall(settingsRoot);
        Assert.IsFalse(VshipPluginPackage.HasManagedInstallation(settingsRoot));
        Assert.IsFalse(File.Exists(Path.Combine(pluginsDir, "libvship.dll")));
        Assert.IsFalse(File.Exists(Path.Combine(pluginsDir, "cudart64_12.dll")));
        Assert.IsTrue(File.Exists(unrelatedPlugin));
    }

    [TestMethod]
    public void VshipPluginPackage_RejectsUnrelatedDllAndOverlappingPluginsFolder()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var pluginsDir = Directory.CreateDirectory(Path.Combine(root.Path, "vs-plugins")).FullName;
        var settingsRoot = Path.Combine(root.Path, "settings");
        var randomDll = Path.Combine(root.Path, "other.dll");
        File.WriteAllText(randomDll, "other");
        var inPlaceVshipDll = Path.Combine(pluginsDir, "libvship_VULKAN.dll");
        File.WriteAllText(inPlaceVshipDll, "already-in-plugins");

        Assert.ThrowsExactly<InvalidOperationException>(() => VshipPluginPackage.Import(randomDll, pluginsDir, settingsRoot));
        Assert.ThrowsExactly<InvalidOperationException>(() => VshipPluginPackage.Import(pluginsDir, pluginsDir, settingsRoot));
        Assert.ThrowsExactly<InvalidOperationException>(() => VshipPluginPackage.Import(inPlaceVshipDll, pluginsDir, settingsRoot));
    }

    [TestMethod]
    [DataRow("FFVship 5.1.2-a\nLinked against libvship version 5.1.2\nCuda version", "5.1.2 (Cuda)")]
    [DataRow("FFVship 5.1.2-a\nLinked against libvship version 5.1.2\nVulkan version", "5.1.2 (Vulkan)")]
    [DataRow("FFVship 5.1.1-a\nLinked against libvship version 5.1.1\nHIP version", "5.1.1 (HIP)")]
    [DataRow("FFVship 5.1.2-a", "5.1.2-a")]
    public void FfvshipVersionParser_ExtractsVersionAndBackend(string output, string expected)
    {
        Assert.AreEqual(expected, ProcessToolProbeService.TryExtractFfvshipVersion(output));
    }

    [TestMethod]
    public void FfvshipArgumentsAndParsing_RespectMetricSamplingAndCvvdpSequentialRule()
    {
        var baseReq = new GpuQualitySpotCheckRequest(Guid.NewGuid(), "src.mkv", "enc.mkv", GpuQualityMetric.Ssimulacra2, EveryNthFrame: 12, CpuThreads: 2, GpuThreads: 4);
        var ssimuArgs = FfvshipQualitySpotCheckRunner.BuildArgumentParts(baseReq).ToList();
        Assert.AreEqual("SSIMULACRA2", ssimuArgs[ssimuArgs.IndexOf("-m") + 1]);
        Assert.AreEqual("12", ssimuArgs[ssimuArgs.IndexOf("--every") + 1]);
        Assert.IsTrue(ssimuArgs.Contains("--live-score-output"));

        var cvvdpReq = baseReq with { Metric = GpuQualityMetric.Cvvdp, EveryNthFrame = 12 };
        var cvvdpArgs = FfvshipQualitySpotCheckRunner.BuildArgumentParts(cvvdpReq).ToList();
        Assert.AreEqual(1, FfvshipQualitySpotCheckRunner.GetEffectiveEveryNthFrame(cvvdpReq));
        Assert.AreEqual("CVVDP", cvvdpArgs[cvvdpArgs.IndexOf("-m") + 1]);
        Assert.IsFalse(cvvdpArgs.Contains("--every"));

        Assert.IsTrue(FfvshipQualitySpotCheckRunner.TryParseLiveScoreLine("3 -4.25", GpuQualityMetric.Ssimulacra2, 12, out var ssimuScore));
        Assert.AreEqual(36, ssimuScore.FrameIndex);
        Assert.AreEqual(-4.25, ssimuScore.PrimaryScore, 0.0001);

        Assert.IsTrue(FfvshipQualitySpotCheckRunner.TryParseLiveScoreLine("2 0.85 1.35 5.42", GpuQualityMetric.Butteraugli, 10, out var butterScore));
        Assert.AreEqual(20, butterScore.FrameIndex);
        Assert.AreEqual(5.42, butterScore.PrimaryScore, 0.0001);
        Assert.AreEqual(1.35, butterScore.SecondaryScore!.Value, 0.0001);
        Assert.AreEqual(0.85, butterScore.TertiaryScore!.Value, 0.0001);
        Assert.IsFalse(FfvshipQualitySpotCheckRunner.TryParseLiveScoreLine("2000000000 85.0", GpuQualityMetric.Ssimulacra2, 12, out _));
    }

    [TestMethod]
    [DataRow("clip.vpy", false)]
    [DataRow("clip.py", false)]
    [DataRow("clip.avs", false)]
    [DataRow("clip.yuv", false)]
    [DataRow("clip.mkv", true)]
    [DataRow("clip.mp4", true)]
    [DataRow("clip.y4m", true)]
    public void FfvshipRunner_GatesUnsupportedScriptInputsUpfront(string fileName, bool expectedSupported)
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = new LocalAppPaths(root.Path, root.Path);
        var settings = new LocalAppSettingsService(paths);
        var runner = new FfvshipQualitySpotCheckRunner(paths, settings);

        var reason = runner.GetUnsupportedSourceReason(Path.Combine(root.Path, fileName), AppLanguage.English);
        Assert.AreEqual(expectedSupported, reason is null);
    }

    [TestMethod]
    public async Task FfvshipProbeAndSpotCheck_StreamsScoresAndOrdersWorstFramesByMetricDirection()
    {
        using var root = new RetryingTestRoot();
        var paths = new LocalAppPaths(root.Path, root.Path);
        var ffvshipDir = Directory.CreateDirectory(Path.Combine(root.Path, "ffvship-pkg")).FullName;
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "ToolStub")))
        {
            File.Copy(file, Path.Combine(ffvshipDir, Path.GetFileName(file)));
        }
        File.Copy(Path.Combine(ffvshipDir, "FlowEncode.ToolStub.exe"), Path.Combine(ffvshipDir, "FFVship.exe"));

        var package = ManualToolPackage.Find(SetupDependencyKind.Ffvship)!;
        package.Import(ffvshipDir, paths.ToolsRootPath);

        var settings = new LocalAppSettingsService(paths);
        settings.Save(AppSettings.Default with { Language = AppLanguage.English });
        var probeService = new ProcessToolProbeService(
            new DefaultToolRegistryService(),
            paths,
            new LocalEncoderDiscoveryService(paths, settings),
            settings);
        var probe = await probeService.ProbeAsync(RegisteredToolKind.Ffvship);
        Assert.AreEqual(ReadinessState.Ready, probe.State);
        Assert.AreEqual("5.1.2 (Vulkan)", probe.DetectedVersion);

        var src = Path.Combine(root.Path, "source.mkv");
        var enc = Path.Combine(root.Path, "encoded.mkv");
        File.WriteAllText(src, "src");
        File.WriteAllText(enc, "enc");

        var runner = new FfvshipQualitySpotCheckRunner(paths, settings);
        Assert.IsTrue(runner.IsFfvshipAvailable());

        var updates = new List<GpuQualitySpotCheckProgress>();
        var ssimu = await runner.RunAsync(
            new GpuQualitySpotCheckRequest(Guid.NewGuid(), src, enc, GpuQualityMetric.Ssimulacra2, EveryNthFrame: 12),
            new InlineProgress<GpuQualitySpotCheckProgress>(updates.Add));
        Assert.AreEqual(4, ssimu.SampledFrameCount);
        Assert.AreEqual(24, ssimu.WorstFrameIndex);
        Assert.AreEqual(71.5, ssimu.WorstScore, 0.001);
        Assert.IsTrue(updates.Any(item => item.TotalSamples == 4));

        var butter = await runner.RunAsync(
            new GpuQualitySpotCheckRequest(Guid.NewGuid(), src, enc, GpuQualityMetric.Butteraugli, EveryNthFrame: 10));
        Assert.AreEqual(20, butter.WorstFrameIndex);
        Assert.AreEqual(4.9, butter.WorstScore, 0.001);
        Assert.AreEqual(1.2, butter.WorstFrames[0].SecondaryScore!.Value, 0.001);

        var cvvdp = await runner.RunAsync(
            new GpuQualitySpotCheckRequest(Guid.NewGuid(), src, enc, GpuQualityMetric.Cvvdp, EveryNthFrame: 12));
        Assert.AreEqual(1, cvvdp.EffectiveEveryNthFrame);
        Assert.AreEqual(9.2, cvvdp.SummaryScore, 0.001);
        Assert.AreEqual(2, cvvdp.WorstFrameIndex);
    }

    [TestMethod]
    public async Task FfvshipSpotCheck_CancellationTerminatesProcessAndFailureReportsStderr()
    {
        using var root = new RetryingTestRoot();
        var paths = new LocalAppPaths(root.Path, root.Path);
        var stubDir = Directory.CreateDirectory(Path.Combine(root.Path, "stub")).FullName;
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "ToolStub")))
        {
            File.Copy(file, Path.Combine(stubDir, Path.GetFileName(file)));
        }
        var ffvshipExe = Path.Combine(stubDir, "FFVship.exe");
        File.Copy(Path.Combine(stubDir, "FlowEncode.ToolStub.exe"), ffvshipExe);

        var settings = new LocalAppSettingsService(paths);
        settings.Save(AppSettings.Default with
        {
            Language = AppLanguage.English,
            ManualToolPaths = new Dictionary<string, string>
            {
                [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Ffvship)] = ffvshipExe
            }
        });

        var src = Path.Combine(root.Path, "source.mkv");
        var enc = Path.Combine(root.Path, "encoded.mkv");
        File.WriteAllText(src, "src");
        File.WriteAllText(enc, "enc");
        var runner = new FfvshipQualitySpotCheckRunner(paths, settings);

        File.WriteAllText(Path.Combine(stubDir, "business-scenario.txt"), "ffvship-fail");
        var failure = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            runner.RunAsync(new GpuQualitySpotCheckRequest(Guid.NewGuid(), src, enc)));
        StringAssert.Contains(failure.Message, "No compatible Vulkan GPU found");

        File.WriteAllText(Path.Combine(stubDir, "business-scenario.txt"), "ffvship-hang");
        using var cts = new CancellationTokenSource();
        var pending = runner.RunAsync(new GpuQualitySpotCheckRequest(Guid.NewGuid(), src, enc), cancellationToken: cts.Token);
        var pidFile = Path.Combine(stubDir, "ffvship-pid.txt");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!File.Exists(pidFile))
        {
            await Task.Delay(20, deadline.Token);
        }
        var pid = int.Parse(await File.ReadAllTextAsync(pidFile));
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        try
        {
            using var proc = Process.GetProcessById(pid);
            Assert.IsTrue(proc.WaitForExit(3000), "FFVship process did not exit promptly after cancellation.");
        }
        catch (ArgumentException)
        {
        }
    }

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    private sealed class RetryingTestRoot : IDisposable
    {
        public string Path { get; }

        public RetryingTestRoot()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "FlowEncodeTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public void Dispose()
        {
            for (var attempt = 0; attempt < 30; attempt++)
            {
                try
                {
                    if (Directory.Exists(Path))
                    {
                        Directory.Delete(Path, recursive: true);
                    }
                    return;
                }
                catch (IOException) when (attempt < 29)
                {
                    Thread.Sleep(50);
                }
                catch (UnauthorizedAccessException) when (attempt < 29)
                {
                    Thread.Sleep(50);
                }
            }
        }
    }
}
