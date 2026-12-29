using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class ProcessToolProbeServiceTests
{
    private string _testRoot = string.Empty;

    [TestInitialize]
    public void SetUp()
    {
        _testRoot = Path.Combine(Path.GetTempPath(), "FlowEncodeProcessToolProbeServiceTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testRoot);
    }

    [TestCleanup]
    public void TearDown()
    {
        if (Directory.Exists(_testRoot))
        {
            Directory.Delete(_testRoot, true);
        }
    }

    [TestMethod]
    public async Task ProbeAsync_WhenManualCandidateExists_LoadsSettingsOncePerCall()
    {
        var toolPath = Path.Combine(_testRoot, "DGDemux.exe");
        await File.WriteAllTextAsync(toolPath, "stub");

        var settings = new CountingSettingsService(new AppSettings(
            PreferSystemEncoders: true,
            AutoCheckUpdatesOnStartup: true,
            Theme: AppThemePreference.Default,
            Language: AppLanguage.Chinese,
            ManualToolPaths: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.DgDemux)] = toolPath
            }));
        var definition = new ToolDefinition(
            RegisteredToolKind.DgDemux,
            ToolProbeMode.ExistenceOnly,
            ["DGDemux.exe"],
            [],
            ToolSearchLocation.None,
            string.Empty,
            "https://example.invalid/dgdemux");
        var registry = new StubToolRegistryService(definition);
        var service = new ProcessToolProbeService(
            registry,
            new LocalAppPaths(_testRoot, _testRoot),
            new StubEncoderDiscoveryService(),
            settings);

        var result = await service.ProbeAsync(RegisteredToolKind.DgDemux);

        Assert.AreEqual(ReadinessState.Ready, result.State);
        Assert.AreEqual(1, settings.LoadCount);
    }

    [TestMethod]
    public async Task ProbeAsync_WhenPreferSystemEncodersChanges_DoesNotReuseCachedEncoderResult()
    {
        var settings = new MutableSettingsService(AppSettings.Default);
        var definition = new ToolDefinition(
            RegisteredToolKind.X264,
            ToolProbeMode.EncoderBinary,
            ["x264.exe"],
            [],
            ToolSearchLocation.None,
            string.Empty,
            "https://example.invalid/x264");
        var registry = new StubToolRegistryService(definition);
        var encoderPath = Path.Combine(_testRoot, "x264.exe");
        var service = new ProcessToolProbeService(
            registry,
            new LocalAppPaths(_testRoot, _testRoot),
            new PreferenceAwareEncoderDiscoveryService(encoderPath),
            settings);

        var enabledResult = await service.ProbeAsync(RegisteredToolKind.X264);

        Assert.AreEqual(ReadinessState.Ready, enabledResult.State);
        Assert.AreEqual(ToolDetectionSource.SystemEncoder, enabledResult.Source);

        settings.Settings = settings.Settings with
        {
            PreferSystemEncoders = false
        };

        var disabledResult = await service.ProbeAsync(RegisteredToolKind.X264);

        Assert.AreEqual(ReadinessState.Missing, disabledResult.State);
    }

    [TestMethod]
    public void KnownVapourSynthPlugins_KeepDefaultsAndDeduplicatePreviouslyTrackedNames()
    {
        var paths = new LocalAppPaths(_testRoot, _testRoot);
        string[] defaults =
        [
            "vapoursynth-fillborders", "vsfpng", "vapoursynth-autocrop", "vapoursynth-cas",
            "vapoursynth-dedot", "vapoursynth-edgefixer", "vapoursynth-scxvid", "nativeres"
        ];
        CollectionAssert.AreEqual(defaults, LocalVapourSynthPluginList.Read(paths).ToArray());

        var savedList = Path.Combine(paths.SettingsRootPath, "vapoursynth-plugins.txt");
        File.WriteAllLines(savedList, ["vapoursynth-autocrop", "VapourSynth.CAS", "example-plugin"]);
        LocalVapourSynthPluginList.Track(paths, "vapoursynth-scxvid");

        CollectionAssert.AreEqual(new[] { "vapoursynth-autocrop", "VapourSynth.CAS", "example-plugin" }, File.ReadAllLines(savedList));
        CollectionAssert.AreEqual(defaults.Append("example-plugin").ToArray(), LocalVapourSynthPluginList.Read(paths).ToArray());
    }

    [TestMethod]
    public async Task ProbeAsync_VsScope_FallsBackToLegacyPathWhenManualToolPathIsBlank()
    {
        var vsScopePath = Path.Combine(_testRoot, "VSScope.exe");
        await File.WriteAllTextAsync(vsScopePath, "stub");

        var settings = new MutableSettingsService(AppSettings.Default with
        {
            VsScopeExecutablePath = vsScopePath,
            ManualToolPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.VsScope)] = "   "
            }
        });
        var definition = new ToolDefinition(
            RegisteredToolKind.VsScope,
            ToolProbeMode.ExistenceOnly,
            ["VSScope.exe", "vsscope.exe"],
            [],
            ToolSearchLocation.None,
            string.Empty,
            "https://example.invalid/vsscope");
        var service = new ProcessToolProbeService(
            new StubToolRegistryService(definition),
            new LocalAppPaths(_testRoot, Path.Combine(_testRoot, "install"), [Path.Combine(_testRoot, "workspace")]),
            new StubEncoderDiscoveryService(),
            settings);

        var result = await service.ProbeAsync(RegisteredToolKind.VsScope);

        Assert.AreEqual(ReadinessState.Ready, result.State);
        Assert.AreEqual(vsScopePath, result.ExecutablePath);
    }

    private sealed class CountingSettingsService : IAppSettingsService
    {
        private readonly AppSettings _settings;

        public CountingSettingsService(AppSettings settings)
        {
            _settings = settings;
        }

        public int LoadCount { get; private set; }

        public AppSettings Load()
        {
            LoadCount++;
            return _settings;
        }

        public void Save(AppSettings settings)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class MutableSettingsService : IAppSettingsService
    {
        public MutableSettingsService(AppSettings settings)
        {
            Settings = settings;
        }

        public AppSettings Settings { get; set; }

        public AppSettings Load() => Settings;

        public void Save(AppSettings settings)
        {
            Settings = settings;
        }
    }

    private sealed class StubToolRegistryService : IToolRegistryService
    {
        private readonly ToolDefinition _definition;

        public StubToolRegistryService(ToolDefinition definition)
        {
            _definition = definition;
        }

        public IReadOnlyList<ToolDefinition> GetTools() => [_definition];

        public ToolDefinition GetTool(RegisteredToolKind kind)
        {
            if (kind != _definition.Kind)
            {
                throw new KeyNotFoundException();
            }

            return _definition;
        }

        public IReadOnlyList<CapabilityDefinition> GetCapabilities() => [];
    }

    private sealed class StubEncoderDiscoveryService : IEncoderDiscoveryService
    {
        public IReadOnlyList<DiscoveredEncoderBinary> DiscoverSystemBinaries() => [];

        public DiscoveredEncoderBinary? ResolveEncoder(
            EncoderKind kind,
            EncoderArchitecture preferredArchitecture,
            bool preferSystemEncoders) => null;

        public void InvalidateCache()
        {
        }
    }

    private sealed class PreferenceAwareEncoderDiscoveryService : IEncoderDiscoveryService
    {
        private readonly string _encoderPath;

        public PreferenceAwareEncoderDiscoveryService(string encoderPath)
        {
            _encoderPath = encoderPath;
        }

        public IReadOnlyList<DiscoveredEncoderBinary> DiscoverSystemBinaries() => [];

        public DiscoveredEncoderBinary? ResolveEncoder(
            EncoderKind kind,
            EncoderArchitecture preferredArchitecture,
            bool preferSystemEncoders)
        {
            return preferSystemEncoders
                ? new DiscoveredEncoderBinary(
                    kind,
                    preferredArchitecture,
                    _encoderPath,
                    EncoderBinarySource.Path,
                    "PATH",
                    "3.0")
                : null;
        }

        public void InvalidateCache()
        {
        }
    }
}
