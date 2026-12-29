using System.Net;
using System.Runtime.Versioning;
using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
[SupportedOSPlatform("windows")]
public sealed class SetupBootstrapOfflineStatusTests
{
    private static LocalAppPaths CreateIsolatedPaths(string rootPath)
        => new(rootPath, Path.Combine(rootPath, "install"), [Path.Combine(rootPath, "workspace")]);

    [TestMethod]
    public async Task LocalStatusCheck_DoesNotQueryReleaseApisAndKeepsInstallsEnabled()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = CreateIsolatedPaths(root.Path);
        using var factory = new OfflineFactory();
        using var updates = new GitHubReleaseEncoderUpdateService(paths, factory);
        using var tools = new LocalExternalToolService(paths, factory);
        using var service = new SetupBootstrapService(paths, updates, null!, tools,
            new CliEnvironmentIntegrationService(paths), factory);
        var readiness = new EnvironmentReadinessReport(DateTimeOffset.Now, [], []);

        var local = await service.GetLocalStatusReportAsync(readiness);

        Assert.AreEqual(0, factory.RequestCount);
        foreach (var kind in new[] { SetupDependencyKind.FfmpegBundle, SetupDependencyKind.X264,
            SetupDependencyKind.X265, SetupDependencyKind.SvtAv1, SetupDependencyKind.Av1an,
            SetupDependencyKind.Deew, SetupDependencyKind.Avs2PipeMod, SetupDependencyKind.OpusExt })
        {
            var status = local.Dependencies.Single(item => item.Kind == kind);
            Assert.AreEqual(string.Empty, status.LatestVersion);
            Assert.IsFalse(status.UpdateAvailable);
            Assert.IsTrue(status.IsInstallSupported);
            Assert.IsTrue(status.IsInstallEnabled);
        }
    }

    [TestMethod]
    public async Task LocalStatus_DowngradesBelowMinimumVapourSynthAndAllowsR83()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = CreateIsolatedPaths(root.Path);
        using var factory = new OfflineFactory();
        using var service = new SetupBootstrapService(paths, null!, null!, null!,
            new CliEnvironmentIntegrationService(paths), factory);
        ToolProbeResult Tool(RegisteredToolKind kind, string version) => new(kind, ReadinessState.Ready,
            ToolDetectionSource.ManualSelection, "retained", Path.Combine(root.Path, "python.exe"), version, "", "");

        var belowMinReadiness = new EnvironmentReadinessReport(DateTimeOffset.Now,
            [Tool(RegisteredToolKind.Python, "3.14.10 x64"), Tool(RegisteredToolKind.Pip, "25.0"),
                Tool(RegisteredToolKind.Vspipe, "R81"), Tool(RegisteredToolKind.PythonModuleNumpy, "2.2.4")], []);
        var belowMin = (await service.GetLocalStatusReportAsync(belowMinReadiness))
            .Dependencies.Single(item => item.Kind == SetupDependencyKind.VapourSynth);
        Assert.AreEqual(ReadinessState.Partial, belowMin.State);

        var r83Readiness = new EnvironmentReadinessReport(DateTimeOffset.Now,
            [Tool(RegisteredToolKind.Python, "3.14.10 x64"), Tool(RegisteredToolKind.Pip, "25.0"),
                Tool(RegisteredToolKind.Vspipe, "R83"), Tool(RegisteredToolKind.PythonModuleNumpy, "2.2.4")], []);
        var r83 = (await service.GetLocalStatusReportAsync(r83Readiness))
            .Dependencies.Single(item => item.Kind == SetupDependencyKind.VapourSynth);
        Assert.AreEqual(ReadinessState.Ready, r83.State);
        Assert.IsFalse(r83.UpdateAvailable);
        Assert.AreEqual(0, factory.RequestCount);
    }

    [TestMethod]
    public async Task SingleDependencyUpdateCheck_DetectsRemoteVersionWithoutInstallingAndClearsAfterUpgrade()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = CreateIsolatedPaths(root.Path);
        using var factory = new StubPyPiFactory("83");
        using var service = new SetupBootstrapService(paths, null!, null!, null!,
            new CliEnvironmentIntegrationService(paths), factory);
        ToolProbeResult Tool(RegisteredToolKind kind, string version) => new(kind, ReadinessState.Ready,
            ToolDetectionSource.ManualSelection, "retained", Path.Combine(root.Path, "python.exe"), version, "", "");

        var r82Readiness = new EnvironmentReadinessReport(DateTimeOffset.Now,
            [Tool(RegisteredToolKind.Python, "3.14.10 x64"), Tool(RegisteredToolKind.Pip, "25.0"),
                Tool(RegisteredToolKind.Vspipe, "R82"), Tool(RegisteredToolKind.PythonModuleNumpy, "2.2.4")], []);

        var checkedReport = await service.CheckDependencyUpdateAsync(SetupDependencyKind.VapourSynth, r82Readiness);
        var vsChecked = checkedReport.Dependencies.Single(item => item.Kind == SetupDependencyKind.VapourSynth);
        Assert.AreEqual(1, factory.RequestCount);
        Assert.AreEqual(ReadinessState.Ready, vsChecked.State);
        Assert.AreEqual("R83", vsChecked.LatestVersion);
        Assert.IsTrue(vsChecked.UpdateAvailable);

        var r83Readiness = new EnvironmentReadinessReport(DateTimeOffset.Now,
            [Tool(RegisteredToolKind.Python, "3.14.10 x64"), Tool(RegisteredToolKind.Pip, "25.0"),
                Tool(RegisteredToolKind.Vspipe, "R83"), Tool(RegisteredToolKind.PythonModuleNumpy, "2.2.4")], []);
        var afterUpgrade = await service.GetLocalStatusReportAsync(r83Readiness, checkedReport);
        var vsUpgraded = afterUpgrade.Dependencies.Single(item => item.Kind == SetupDependencyKind.VapourSynth);
        Assert.AreEqual(1, factory.RequestCount);
        Assert.AreEqual("R83", vsUpgraded.LatestVersion);
        Assert.IsFalse(vsUpgraded.UpdateAvailable);
    }

    [TestMethod]
    public async Task LocalStatus_ReusesPythonAndDistributionVersionsFromReadiness()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = CreateIsolatedPaths(root.Path);
        using var factory = new OfflineFactory();
        using var service = new SetupBootstrapService(paths, null!, null!, null!,
            new CliEnvironmentIntegrationService(paths), factory);
        ToolProbeResult Tool(RegisteredToolKind kind, string version) => new(kind, ReadinessState.Ready,
            ToolDetectionSource.ManualSelection, "retained", Path.Combine(root.Path, "python.exe"), version, "", "");
        PythonPackageStatus[] jetPackages = [new("vapoursynth-zsmooth", "0.20.0", true), new("vapoursynth-bwdif", "", false)];
        PythonPackageStatus[] utilityPlugins = [new("vapoursynth-fillborders", "5.0", true), new("vsfpng", "1.3", false)];
        var readiness = new EnvironmentReadinessReport(DateTimeOffset.Now,
            [Tool(RegisteredToolKind.Python, "3.14.10 x64"), Tool(RegisteredToolKind.Pip, "25.0"),
                Tool(RegisteredToolKind.Vspipe, "R82"),
                Tool(RegisteredToolKind.PythonModuleNumpy, "2.2.4"),
                Tool(RegisteredToolKind.PythonModuleAwsmfunc, "1.3.5"),
                Tool(RegisteredToolKind.PythonModuleVsjetpack, "3.0.0") with
                {
                    State = ReadinessState.Partial,
                    FailureReason = "Missing bwdif",
                    PythonPackages = jetPackages
                },
                Tool(RegisteredToolKind.VapourSynthUtilityPlugins, "") with
                {
                    State = ReadinessState.Partial,
                    PythonPackages = utilityPlugins
                }], []);

        var report = await service.GetLocalStatusReportAsync(readiness);

        Assert.AreEqual("3.14.10 x64", report.Dependencies.Single(item => item.Kind == SetupDependencyKind.Python312).InstalledVersion);
        Assert.AreEqual(ReadinessState.Ready, report.Dependencies.Single(item => item.Kind == SetupDependencyKind.VapourSynth).State);
        Assert.AreEqual("1.3.5", report.Dependencies.Single(item => item.Kind == SetupDependencyKind.Awsmfunc).InstalledVersion);
        var jet = report.Dependencies.Single(item => item.Kind == SetupDependencyKind.Vsjetpack);
        Assert.AreEqual("3.0.0", jet.InstalledVersion);
        Assert.AreEqual(string.Empty, jet.LatestVersion);
        Assert.AreEqual(string.Empty, jet.Detail);
        Assert.IsTrue(jet.IsInstallEnabled);
        CollectionAssert.AreEqual(jetPackages, jet.PythonPackages);
        var plugins = report.Dependencies.Single(item => item.Kind == SetupDependencyKind.VapourSynthUtilityPlugins);
        Assert.AreEqual(ReadinessState.Partial, plugins.State);
        Assert.IsTrue(plugins.IsInstallEnabled);
        CollectionAssert.AreEqual(utilityPlugins, plugins.PythonPackages);
        Assert.AreEqual(ReadinessState.Ready, report.Dependencies.Single(item => item.Kind == SetupDependencyKind.Awsmfunc).State);
        Assert.AreEqual(0, factory.RequestCount);
    }

    [TestMethod]
    public async Task LocalStatus_WhenNumpyMissing_DowngradesVapourSynthToPartial()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = CreateIsolatedPaths(root.Path);
        using var factory = new OfflineFactory();
        using var service = new SetupBootstrapService(paths, null!, null!, null!,
            new CliEnvironmentIntegrationService(paths), factory);
        ToolProbeResult Tool(RegisteredToolKind kind, ReadinessState state, string version) => new(kind, state,
            ToolDetectionSource.ManualSelection, "retained", Path.Combine(root.Path, "python.exe"), version, "", "");
        var readiness = new EnvironmentReadinessReport(DateTimeOffset.Now,
            [Tool(RegisteredToolKind.Python, ReadinessState.Ready, "3.14.10 x64"),
                Tool(RegisteredToolKind.Pip, ReadinessState.Ready, "25.0"),
                Tool(RegisteredToolKind.Vspipe, ReadinessState.Ready, "R82"),
                Tool(RegisteredToolKind.PythonModuleNumpy, ReadinessState.Missing, "")], []);

        var report = await service.GetLocalStatusReportAsync(readiness);

        var vs = report.Dependencies.Single(item => item.Kind == SetupDependencyKind.VapourSynth);
        Assert.AreEqual(ReadinessState.Partial, vs.State);
        Assert.IsFalse(ToolchainBaseline.MeetsMinimumInstallation(vs));
        StringAssert.Contains(vs.Detail, "numpy");
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task LocalStatus_ProbesDeeSubfolderThenDeewDirectoryThenPath()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = CreateIsolatedPaths(root.Path);
        using var factory = new OfflineFactory();
        using var service = new SetupBootstrapService(paths, null!, null!, null!,
            new CliEnvironmentIntegrationService(paths), factory);
        var portable = Directory.CreateDirectory(Path.Combine(root.Path, "portable")).FullName;
        var deew = Path.Combine(portable, "deew.exe");
        var adjacent = Directory.CreateDirectory(Path.Combine(portable, "dee")).FullName;
        var onPath = Directory.CreateDirectory(Path.Combine(root.Path, "path")).FullName;
        var oldPath = Environment.GetEnvironmentVariable("PATH");
        try
        {
            Environment.SetEnvironmentVariable("PATH", onPath);
            var missing = await CheckAsync();
            Assert.AreEqual(ReadinessState.Missing, missing.State);

            var localEncoder = AddComponent(adjacent, "dee_ddp_encoder");
            var flatEncoder = AddComponent(portable, "dee_ddp_encoder");
            var fallbackEncoder = AddComponent(onPath, "dee_ddp_encoder");
            var scenario = Path.Combine(adjacent, "business-scenario.txt");
            await File.WriteAllTextAsync(scenario, "legacy-dee");

            var incompatible = await CheckAsync();
            Assert.AreEqual(ReadinessState.Misconfigured, incompatible.State);
            Assert.AreEqual("6.6.0", incompatible.InstalledVersion);
            StringAssert.Contains(incompatible.Detail, localEncoder);
            Assert.IsFalse(incompatible.Detail.Contains(flatEncoder, StringComparison.OrdinalIgnoreCase));
            Assert.IsFalse(incompatible.Detail.Contains(fallbackEncoder, StringComparison.OrdinalIgnoreCase));

            File.Delete(scenario);
            var aac = AddComponent(portable, "dee_aac_encoder");
            var pathAac = AddComponent(onPath, "dee_aac_encoder");
            var measurement = AddComponent(onPath, "dee_measure_loudness");
            var partial = await CheckAsync();
            Assert.AreEqual(ReadinessState.Partial, partial.State);
            Assert.AreEqual("6.7.0", partial.InstalledVersion);
            StringAssert.Contains(partial.Detail, aac);
            Assert.IsFalse(partial.Detail.Contains(pathAac, StringComparison.OrdinalIgnoreCase));
            StringAssert.Contains(partial.Detail, measurement);
            StringAssert.Contains(partial.Detail, "dee_ddpjoc_encoder: Missing");

            var executionPath = DeewToolchain.StartInfo(deew, "", "").Environment["PATH"];
            Assert.AreEqual(aac, DeewToolchain.Resolve(deew, "dee_aac_encoder", executionPath!));

            foreach (var name in new[] { "dee_ddpjoc_encoder", "dee_dthd_encoder", "dee_ac4_encoder", "dee_ac4ajoc_encoder" })
            {
                AddComponent(adjacent, name);
            }

            var ready = await CheckAsync();
            Assert.AreEqual(ReadinessState.Ready, ready.State);
            Assert.IsFalse(ready.IsInstallSupported);
            Assert.AreEqual(0, factory.RequestCount);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", oldPath);
        }

        async Task<SetupDependencyStatus> CheckAsync()
        {
            var readiness = new EnvironmentReadinessReport(DateTimeOffset.Now,
                [new ToolProbeResult(RegisteredToolKind.Deew, ReadinessState.Ready, ToolDetectionSource.ManualSelection,
                    "test", deew, DeewArguments.MinimumVersion, "", ""),
                 new ToolProbeResult(RegisteredToolKind.Dee, ReadinessState.Ready, ToolDetectionSource.ManualSelection,
                    "test", Path.Combine(portable, "dee.exe"), "5.2.1", "", "")], []);
            var report = await service.GetLocalStatusReportAsync(readiness);
            return report.Dependencies.Single(item => item.Kind == SetupDependencyKind.Dee);
        }

        static string AddComponent(string directory, string name)
        {
            var stubDirectory = Path.Combine(AppContext.BaseDirectory, "ToolStub");
            foreach (var file in Directory.EnumerateFiles(stubDirectory, "FlowEncode.ToolStub.*")
                .Where(file => !file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
            {
                File.Copy(file, Path.Combine(directory, Path.GetFileName(file)), overwrite: true);
            }

            var path = Path.Combine(directory, name + ".exe");
            File.Copy(Path.Combine(stubDirectory, "FlowEncode.ToolStub.exe"), path);
            return path;
        }
    }

    [TestMethod]
    public void VersionExtractionAndComparison_HandlesAvs2PipeModAndOpusTools()
    {
        Assert.AreEqual("1.3.1", ProcessToolProbeService.TryExtractAvs2PipeModVersion("avs2pipemod  ver 1.3.1\nusage: avs2pipemod [options]"));
        Assert.AreEqual(
            "0.2-51-g4110587 (libopus 1.6.1)",
            ProcessToolProbeService.TryExtractOpusEncoderVersion("opusenc opus-tools 0.2-51-g4110587 (using libopus 1.6.1)"));

        Assert.IsTrue(SetupBootstrapService.HasSetupDependencyVersionUpdate(
            SetupDependencyKind.OpusExt,
            "0.2-3-gf5f571b",
            "0.2-51-g4110587-libopus-1.6.1"));
        Assert.IsFalse(SetupBootstrapService.HasSetupDependencyVersionUpdate(
            SetupDependencyKind.OpusExt,
            "0.2-51-g4110587 (libopus 1.6.1)",
            "0.2-51-g4110587-libopus-1.6.1"));
        Assert.IsTrue(SetupBootstrapService.HasSetupDependencyVersionUpdate(
            SetupDependencyKind.OpusExt,
            "0.2-51-g4110587 (libopus 1.6.1)",
            "0.2-51-g4110587-libopus-1.6.2"));
        Assert.IsTrue(SetupBootstrapService.IsInstalledVersionVerified(
            SetupDependencyKind.OpusExt,
            "0.2-51-g4110587 (libopus 1.6.1)",
            "0.2-51-g4110587-libopus-1.6.1"));
    }

    [TestMethod]
    public async Task CheckDependencyUpdate_DetectsDeewAvs2PipeModOpusAndVshipWithoutInstalling()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = CreateIsolatedPaths(root.Path);
        const string digest = "sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        using var factory = new RoutingStubFactory(uri => uri.AbsoluteUri switch
        {
            "https://api.github.com/repos/pcrlnd/deew/releases/latest" =>
                $"{{\"tag_name\":\"v5.11.0\",\"html_url\":\"https://github.com/pcrlnd/deew/releases/tag/v5.11.0\",\"assets\":[{{\"name\":\"deew.exe\",\"browser_download_url\":\"https://github.com/pcrlnd/deew/releases/download/v5.11.0/deew.exe\",\"digest\":\"{digest}\"}}]}}",
            "https://api.github.com/repos/chikuzen/avs2pipemod/releases/latest" =>
                $"{{\"tag_name\":\"v1.3.1\",\"html_url\":\"https://github.com/chikuzen/avs2pipemod/releases/tag/v1.3.1\",\"assets\":[{{\"name\":\"avs2pipemod-1.3.1.zip\",\"browser_download_url\":\"https://github.com/chikuzen/avs2pipemod/releases/download/v1.3.1/avs2pipemod-1.3.1.zip\",\"digest\":\"{digest}\"}}]}}",
            "https://api.github.com/repos/frankie1024/opus-tools-windows-builds/releases/latest" =>
                $"{{\"tag_name\":\"0.2-51-g4110587-libopus-1.6.1\",\"html_url\":\"https://github.com/frankie1024/opus-tools-windows-builds/releases/tag/0.2-51-g4110587-libopus-1.6.1\",\"assets\":[{{\"name\":\"opus-tools-0.2-51-g4110587-libopus-1.6.1-x64.zip\",\"browser_download_url\":\"https://github.com/frankie1024/opus-tools-windows-builds/releases/download/0.2-51-g4110587-libopus-1.6.1/opus-tools-0.2-51-g4110587-libopus-1.6.1-x64.zip\",\"digest\":\"{digest}\"}}]}}",
            "https://codeberg.org/api/v1/repos/Line-fr/Vship/releases?limit=5" =>
                "[{\"tag_name\":\"v5.1.2\",\"draft\":false,\"prerelease\":false}]",
            _ => "{}"
        });
        using var service = new SetupBootstrapService(paths, null!, null!, null!,
            new CliEnvironmentIntegrationService(paths), factory);
        ToolProbeResult Tool(RegisteredToolKind kind, string version) => new(kind, ReadinessState.Ready,
            ToolDetectionSource.ManualSelection, "workspace", Path.Combine(root.Path, $"{kind}.exe"), version, "", "");

        var readiness = new EnvironmentReadinessReport(DateTimeOffset.Now,
        [
            Tool(RegisteredToolKind.Deew, "5.10.0"),
            Tool(RegisteredToolKind.Avs2PipeMod, "1.3.0"),
            Tool(RegisteredToolKind.OpusExt, "0.2-3-gf5f571b"),
            Tool(RegisteredToolKind.VapourSynthVshipPlugin, "5.0.0"),
            Tool(RegisteredToolKind.Ffvship, "5.0.0")
        ], []);

        var deew = (await service.CheckDependencyUpdateAsync(SetupDependencyKind.Deew, readiness))
            .Dependencies.Single(item => item.Kind == SetupDependencyKind.Deew);
        Assert.AreEqual("5.11.0", deew.LatestVersion);
        Assert.IsTrue(deew.UpdateAvailable);
        Assert.IsTrue(deew.IsInstallSupported);
        Assert.IsTrue(deew.IsInstallEnabled);

        var avs = (await service.CheckDependencyUpdateAsync(SetupDependencyKind.Avs2PipeMod, readiness))
            .Dependencies.Single(item => item.Kind == SetupDependencyKind.Avs2PipeMod);
        Assert.AreEqual("1.3.1", avs.LatestVersion);
        Assert.IsTrue(avs.UpdateAvailable);
        Assert.IsTrue(avs.IsInstallSupported);
        Assert.IsTrue(avs.IsInstallEnabled);

        var opus = (await service.CheckDependencyUpdateAsync(SetupDependencyKind.OpusExt, readiness))
            .Dependencies.Single(item => item.Kind == SetupDependencyKind.OpusExt);
        Assert.AreEqual("0.2-51-g4110587-libopus-1.6.1", opus.LatestVersion);
        Assert.IsTrue(opus.UpdateAvailable);
        Assert.IsTrue(opus.IsInstallSupported);
        Assert.IsTrue(opus.IsInstallEnabled);

        var vship = (await service.CheckDependencyUpdateAsync(SetupDependencyKind.VshipPlugin, readiness))
            .Dependencies.Single(item => item.Kind == SetupDependencyKind.VshipPlugin);
        Assert.AreEqual("5.1.2", vship.LatestVersion);
        Assert.IsTrue(vship.UpdateAvailable);
        Assert.IsFalse(vship.IsInstallSupported);

        var ffvship = (await service.CheckDependencyUpdateAsync(SetupDependencyKind.Ffvship, readiness))
            .Dependencies.Single(item => item.Kind == SetupDependencyKind.Ffvship);
        Assert.AreEqual("5.1.2", ffvship.LatestVersion);
        Assert.IsTrue(ffvship.UpdateAvailable);
        Assert.IsFalse(ffvship.IsInstallSupported);
    }

    [TestMethod]
    public async Task UninstallDeew_RemovesOnlyExecutableAndPreservesConfigAndDeeFolder()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = CreateIsolatedPaths(root.Path);
        using var factory = new OfflineFactory();
        using var service = new SetupBootstrapService(paths, null!, null!, null!,
            new CliEnvironmentIntegrationService(paths), factory);

        var deewDir = Path.Combine(paths.ToolsRootPath, "imported", "deew");
        var deeDir = Path.Combine(deewDir, "dee");
        Directory.CreateDirectory(deeDir);
        var deewExe = Path.Combine(deewDir, "deew.exe");
        var configToml = Path.Combine(deewDir, "config.toml");
        var deeEncoder = Path.Combine(deeDir, "dee_ddp_encoder.exe");
        await File.WriteAllTextAsync(deewExe, "stub");
        await File.WriteAllTextAsync(configToml, "version = 2");
        await File.WriteAllTextAsync(deeEncoder, "licensed");

        await service.UninstallAsync(SetupDependencyKind.Deew);

        Assert.IsFalse(File.Exists(deewExe));
        Assert.IsTrue(File.Exists(configToml));
        Assert.IsTrue(File.Exists(deeEncoder));
    }

    [TestMethod]
    public async Task UninstallDeew_RemovesDirectoryAndLockFileWhenExecutableWasOnlyFile()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = CreateIsolatedPaths(root.Path);
        using var factory = new OfflineFactory();
        using var service = new SetupBootstrapService(paths, null!, null!, null!,
            new CliEnvironmentIntegrationService(paths), factory);

        var deewDir = Path.Combine(paths.ToolsRootPath, "imported", "deew");
        Directory.CreateDirectory(deewDir);
        var deewExe = Path.Combine(deewDir, "deew.exe");
        await File.WriteAllTextAsync(deewExe, "stub");

        await service.UninstallAsync(SetupDependencyKind.Deew);

        Assert.IsFalse(File.Exists(deewExe));
        var remaining = Directory.Exists(deewDir)
            ? string.Join(", ", Directory.EnumerateFileSystemEntries(deewDir))
            : string.Empty;
        Assert.IsFalse(Directory.Exists(deewDir), $"Directory still exists with entries: [{remaining}]");
    }

    private sealed class RoutingStubFactory(Func<Uri, string> responder) : HttpMessageHandler, IFlowEncodeHttpClientFactory
    {
        public HttpClient CreateClient(FlowEncodeHttpClientProfile profile = FlowEncodeHttpClientProfile.Api)
            => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responder(request.RequestUri!))
            });
        }
    }

    private sealed class StubPyPiFactory(string version) : HttpMessageHandler, IFlowEncodeHttpClientFactory
    {
        public int RequestCount { get; private set; }
        public HttpClient CreateClient(FlowEncodeHttpClientProfile profile = FlowEncodeHttpClientProfile.Api)
            => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($"{{\"info\":{{\"version\":\"{version}\"}}}}")
            });
        }
    }

    private sealed class OfflineFactory : HttpMessageHandler, IFlowEncodeHttpClientFactory
    {
        public int RequestCount { get; private set; }
        public HttpClient CreateClient(FlowEncodeHttpClientProfile profile = FlowEncodeHttpClientProfile.Api)
            => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }
    }
}
