using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FlowEncode.Application;
using FlowEncode.Domain;
using Microsoft.Win32;

namespace FlowEncode.Infrastructure;

[SupportedOSPlatform("windows")]
public sealed class SetupBootstrapService : ISetupBootstrapService, IDisposable
{
    private const string PythonReleasesApiUrl = "https://www.python.org/api/v2/downloads/release/?is_published=true";
    private const string PythonReleaseFilesApiUrl = "https://www.python.org/api/v2/downloads/release_file/?release=";
    private static readonly PythonInstallerPackage PythonFallbackInstallerPackage = new(
        new Version(3, 14, 10),
        "python-3.14.10-amd64.exe",
        "https://www.python.org/ftp/python/3.14.10/python-3.14.10-amd64.exe",
        "92480239264744fe0386a1bd8275786fefa126e3129e56a68e22b52c73329965",
        "https://www.python.org/downloads/release/python-31410/");
    private const string VapourSynthReleaseUrl = "https://www.vapoursynth.com/doc/installation.html";
    private static readonly IReadOnlyList<string> PythonInstallerPublishers = ["Python Software Foundation"];
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly LocalAppPaths _paths;
    private readonly IEncoderUpdateService _encoderUpdateService;
    private readonly IEncoderToolchainService _toolchainService;
    private readonly IExternalToolService _externalToolService;
    private readonly CliEnvironmentIntegrationService _cliEnvironmentIntegrationService;
    private readonly HttpClient _apiHttpClient;
    private readonly HttpClient _downloadHttpClient;
    private readonly IAppSettingsService _appSettingsService;
    private PythonInstallerPackage _latestPythonInstallerPackage = PythonFallbackInstallerPackage;
    private EnvironmentReadinessReport? _localContextReadiness;
    private SetupStatusLocalContext? _localContext;

    public SetupBootstrapService(
        LocalAppPaths paths,
        IEncoderUpdateService encoderUpdateService,
        IEncoderToolchainService toolchainService,
        IExternalToolService externalToolService,
        CliEnvironmentIntegrationService cliEnvironmentIntegrationService,
        IFlowEncodeHttpClientFactory httpClientFactory,
        IAppSettingsService? appSettingsService = null)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);

        _paths = paths;
        _encoderUpdateService = encoderUpdateService;
        _toolchainService = toolchainService;
        _externalToolService = externalToolService;
        _cliEnvironmentIntegrationService = cliEnvironmentIntegrationService;
        _apiHttpClient = httpClientFactory.CreateClient(FlowEncodeHttpClientProfile.Api);
        _downloadHttpClient = httpClientFactory.CreateClient(FlowEncodeHttpClientProfile.Download);
        _appSettingsService = appSettingsService ?? new LocalAppSettingsService(paths);
    }

    public Task<SetupDependencyStatusReport> GetStatusReportAsync(
        EnvironmentReadinessReport readiness,
        CancellationToken cancellationToken = default)
    {
        return GetStatusReportCoreAsync(readiness, cancellationToken);
    }

    public Task<SetupDependencyStatusReport> GetLocalStatusReportAsync(
        EnvironmentReadinessReport readiness,
        SetupDependencyStatusReport? previousReport = null,
        CancellationToken cancellationToken = default)
    {
        return GetLocalStatusReportCoreAsync(readiness, previousReport, cancellationToken);
    }

    public async Task InstallAsync(
        SetupDependencyKind kind,
        IProgress<SetupInstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        await InstallCoreAsync(kind, progress, cancellationToken);
    }

    public Task<SetupDependencyStatusReport> CheckDependencyUpdateAsync(
        SetupDependencyKind kind,
        EnvironmentReadinessReport readiness,
        SetupDependencyStatusReport? previousReport = null,
        CancellationToken cancellationToken = default)
    {
        return CheckDependencyUpdateCoreAsync(kind, readiness, previousReport, cancellationToken);
    }

    public Task DownloadDeewComponentsAsync(string executablePath,
        IProgress<SetupInstallProgress>? progress = null, CancellationToken cancellationToken = default) =>
        DeewComponentInstaller.InstallAsync(executablePath, _apiHttpClient, _downloadHttpClient, progress, cancellationToken);

    public Task InstallVapourSynthPluginAsync(string packageName, string pythonPath,
        IProgress<SetupInstallProgress>? progress = null, CancellationToken cancellationToken = default)
        => InstallVapourSynthPluginCoreAsync(packageName, pythonPath, false, progress, cancellationToken);

    public Task UpdateVapourSynthPluginAsync(string packageName, string pythonPath,
        IProgress<SetupInstallProgress>? progress = null, CancellationToken cancellationToken = default)
        => InstallVapourSynthPluginCoreAsync(packageName, pythonPath, true, progress, cancellationToken);

    private async Task InstallVapourSynthPluginCoreAsync(string packageName, string pythonPath, bool upgrade,
        IProgress<SetupInstallProgress>? progress, CancellationToken cancellationToken)
    {
        const SetupDependencyKind kind = SetupDependencyKind.VapourSynthUtilityPlugins;
        var name = NormalizeVapourSynthPluginName(packageName);
        pythonPath = await ValidateVapourSynthPluginPythonAsync(pythonPath, cancellationToken);
        var runtimeVersion = await QueryPythonDistributionVersionAsync(pythonPath, "vapoursynth", cancellationToken, propagateProbeFailure: true);
        if (string.IsNullOrWhiteSpace(runtimeVersion))
            throw new InvalidOperationException("VapourSynth must be installed in the selected Python environment first.");
        if (upgrade && string.IsNullOrWhiteSpace(await QueryPythonDistributionVersionAsync(
            pythonPath, name, cancellationToken, propagateProbeFailure: true)))
        {
            throw new InvalidOperationException($"{name} is no longer installed in the selected Python environment.");
        }

        var isRequired = VapourSynthPluginNames.Required.Contains(name);
        IReadOnlyList<string> packageOptions = isRequired
            ? ["--force-reinstall", "--no-deps", name]
            : [name, $"vapoursynth=={runtimeVersion}"];
        IReadOnlyList<string> upgradeOptions = upgrade ? ["--upgrade"] : [];

        ReportProgress(progress, kind, 10, upgrade ? $"Updating {name}..." : $"Installing {name}...");
        await RunProcessAsync(pythonPath,
            ["-m", "pip", "install", "--disable-pip-version-check", "--no-input", "--progress-bar", "off",
                "--only-binary=:all:", "--extra-index-url", VapourSynthToolchainPolicy.VsWheelsIndex,
                .. upgradeOptions, .. packageOptions],
            cancellationToken, timeoutMs: 600_000,
            onOutput: line => ReportProgress(progress, kind, MapPipProgress(line, 95), line),
            onError: line => ReportProgress(progress, kind, MapPipProgress(line, 95), line));

        if (string.IsNullOrWhiteSpace(await QueryPythonDistributionVersionAsync(pythonPath, name, cancellationToken, propagateProbeFailure: true)))
            throw new InvalidOperationException($"pip completed, but {name} could not be found in the selected Python environment.");
        LocalVapourSynthPluginList.Track(_paths, name);
        if (isRequired)
        {
            await RunProcessAsync(pythonPath, ["-c", ProcessToolProbeService.VapourSynthUtilityPluginsProbeScript, "--only", name],
                cancellationToken, timeoutMs: 30_000);
        }
        ReportProgress(progress, kind, 100, upgrade ? $"{name} is up to date." : $"{name} was installed.");
    }

    public async Task UninstallVapourSynthPluginAsync(string packageName, string pythonPath,
        IProgress<SetupInstallProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        const SetupDependencyKind kind = SetupDependencyKind.VapourSynthUtilityPlugins;
        var name = NormalizeVapourSynthPluginName(packageName);
        if (!LocalVapourSynthPluginList.Read(_paths).Contains(name))
            throw new InvalidOperationException("This package is not listed under Other Plugins.");

        pythonPath = await ValidateVapourSynthPluginPythonAsync(pythonPath, cancellationToken);
        ReportProgress(progress, kind, 15, $"Uninstalling {name}...");
        await RunProcessAsync(pythonPath, ["-m", "pip", "uninstall", "--yes", name], cancellationToken, timeoutMs: 600_000,
            onOutput: line => ReportProgress(progress, kind, 50, line),
            onError: line => ReportProgress(progress, kind, 50, line));
        if (!string.IsNullOrWhiteSpace(await QueryPythonDistributionVersionAsync(pythonPath, name, cancellationToken, propagateProbeFailure: true)))
            throw new InvalidOperationException($"{name} is still installed in the selected Python environment.");
        LocalVapourSynthPluginList.Untrack(_paths, name);
        ReportProgress(progress, kind, 100, $"{name} was removed.");
    }

    private static string NormalizeVapourSynthPluginName(string packageName) =>
        VapourSynthPluginNames.Normalize(packageName) is { } name && !VapourSynthPluginNames.IsManagedSeparately(name)
            ? name
            : throw new ArgumentException("Enter a package name that can be managed under Other Plugins.", nameof(packageName));

    private async Task<string> ValidateVapourSynthPluginPythonAsync(string pythonPath, CancellationToken cancellationToken)
    {
        var installation = File.Exists(pythonPath)
            ? await ProbePythonInstallationAsync(pythonPath, cancellationToken)
            : null;
        if (installation is null || !PythonRuntimeCompatibility.IsSupportedRuntime(installation.Version, installation.Is64Bit))
            throw new InvalidOperationException("The Python environment shown on the plugin card is no longer available or supported. Refresh the environment and try again.");
        return installation.ExecutablePath;
    }

    private async Task InstallCoreAsync(SetupDependencyKind kind, IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        await (kind switch
        {
            SetupDependencyKind.Python312 => InstallPythonAsync(progress, cancellationToken),
            SetupDependencyKind.VapourSynth => InstallVapourSynthAsync(progress, cancellationToken),
            SetupDependencyKind.Awsmfunc => InstallPythonPackageAsync(kind, "awsmfunc", progress, cancellationToken),
            SetupDependencyKind.Vsjetpack => InstallPythonPackageAsync(kind, VapourSynthToolchainPolicy.VsjetpackPackageSpec, progress, cancellationToken),
            SetupDependencyKind.VapourSynthUtilityPlugins => InstallVapourSynthUtilityPluginsAsync(progress, cancellationToken),
            SetupDependencyKind.FfmpegBundle => InstallLatestToolAsync(ExternalToolKind.Ffmpeg, kind, progress, cancellationToken),
            SetupDependencyKind.X264 => InstallLatestEncoderAsync(EncoderKind.X264, kind, progress, cancellationToken),
            SetupDependencyKind.X265 => InstallLatestEncoderAsync(EncoderKind.X265, kind, progress, cancellationToken),
            SetupDependencyKind.SvtAv1 => InstallLatestEncoderAsync(EncoderKind.SvtAv1, kind, progress, cancellationToken),
            SetupDependencyKind.Av1an => InstallLatestToolAsync(ExternalToolKind.Av1an, kind, progress, cancellationToken),
            SetupDependencyKind.VsScope => InstallLatestToolAsync(ExternalToolKind.VsScope, kind, progress, cancellationToken),
            SetupDependencyKind.Deew => InstallDeewAsync(progress, cancellationToken),
            SetupDependencyKind.Avs2PipeMod => InstallAvs2PipeModAsync(progress, cancellationToken),
            SetupDependencyKind.OpusExt => InstallOpusToolsAsync(progress, cancellationToken),
            _ => Task.FromException(new InvalidOperationException("This dependency does not support automatic installation in the setup guide."))
        });

        string? pythonPath = null;
        if (kind is SetupDependencyKind.Python312
            or SetupDependencyKind.VapourSynth
            or SetupDependencyKind.Awsmfunc
            or SetupDependencyKind.Vsjetpack
            or SetupDependencyKind.VapourSynthUtilityPlugins)
        {
            pythonPath = await ResolvePreferredPythonAsync(cancellationToken);
        }

        _cliEnvironmentIntegrationService.Synchronize(pythonPath);
        await _cliEnvironmentIntegrationService.VerifyCliEnvironmentAsync(kind, pythonPath, cancellationToken);
    }

    public Task UninstallAsync(
        SetupDependencyKind kind,
        IProgress<SetupInstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return kind switch
        {
            SetupDependencyKind.Python312 => UninstallPythonAsync(progress, cancellationToken),
            SetupDependencyKind.VapourSynth => UninstallPythonPackageAsync(kind, "vapoursynth", progress, cancellationToken),
            SetupDependencyKind.Awsmfunc => UninstallPythonPackageAsync(kind, "awsmfunc", progress, cancellationToken),
            SetupDependencyKind.Vsjetpack => UninstallPythonPackageAsync(kind, "vsjetpack", progress, cancellationToken),
            SetupDependencyKind.FfmpegBundle => UninstallManagedToolAsync(ExternalToolKind.Ffmpeg, kind, progress, cancellationToken),
            SetupDependencyKind.X264 => UninstallManagedEncoderAsync(EncoderKind.X264, kind, progress, cancellationToken),
            SetupDependencyKind.X265 => UninstallManagedEncoderAsync(EncoderKind.X265, kind, progress, cancellationToken),
            SetupDependencyKind.SvtAv1 => UninstallManagedEncoderAsync(EncoderKind.SvtAv1, kind, progress, cancellationToken),
            SetupDependencyKind.Av1an => UninstallManagedToolAsync(ExternalToolKind.Av1an, kind, progress, cancellationToken),
            SetupDependencyKind.VsScope => UninstallManagedToolAsync(ExternalToolKind.VsScope, kind, progress, cancellationToken),
            SetupDependencyKind.Avs2PipeMod or
            SetupDependencyKind.DgDemux or
            SetupDependencyKind.Eac3To or
            SetupDependencyKind.Deew or
            SetupDependencyKind.Dee or
            SetupDependencyKind.OpusExt or
            SetupDependencyKind.Ffvship => UninstallManualDependencyAsync(kind, progress, cancellationToken),
            SetupDependencyKind.VshipPlugin => UninstallVshipPluginAsync(progress, cancellationToken),
            _ => Task.FromException(new InvalidOperationException("This dependency does not support uninstall in the setup guide."))
        };
    }

    public bool CanUninstall(SetupDependencyKind kind)
    {
        if (kind == SetupDependencyKind.VshipPlugin)
        {
            return VshipPluginPackage.HasManagedInstallation(_paths.SettingsRootPath);
        }

        var componentKey = kind switch
        {
            SetupDependencyKind.Python312 => CliEnvironmentIntegrationService.GetPythonComponentKey(),
            SetupDependencyKind.VapourSynth => CliEnvironmentIntegrationService.GetPythonPackageComponentKey("vapoursynth"),
            SetupDependencyKind.Awsmfunc => CliEnvironmentIntegrationService.GetPythonPackageComponentKey("awsmfunc"),
            SetupDependencyKind.Vsjetpack => CliEnvironmentIntegrationService.GetPythonPackageComponentKey("vsjetpack"),
            _ => null
        };

        return componentKey is null
            || _cliEnvironmentIntegrationService.GetComponentOwnership(componentKey)?.OwnsComponent == true;
    }

    public void Dispose()
    {
        _apiHttpClient.Dispose();
        _downloadHttpClient.Dispose();
    }

    private async Task<SetupDependencyStatusReport> GetStatusReportCoreAsync(
        EnvironmentReadinessReport readiness,
        CancellationToken cancellationToken)
    {
        var localContextTask = BuildLocalStatusContextAsync(readiness, cancellationToken);
        var pypiVersionsTask = GetLatestPyPiVersionsAsync(cancellationToken);
        var pythonInstallerPackageTask = SafeGetLatestPythonInstallerPackageAsync(cancellationToken);
        var encoderUpdatesTask = SafeGetEncoderUpdatesAsync(cancellationToken);
        var toolUpdatesTask = SafeGetToolUpdatesAsync(cancellationToken);
        var latestDeewPackageTask = SafeGetLatestDeewPackageAsync(cancellationToken);
        var latestAvs2PipeModPackageTask = SafeGetLatestAvs2PipeModPackageAsync(cancellationToken);
        var latestOpusToolsPackageTask = SafeGetLatestOpusToolsPackageAsync(cancellationToken);
        var latestVshipVersionTask = SafeGetLatestVshipVersionAsync(cancellationToken);

        await Task.WhenAll(
            localContextTask,
            pypiVersionsTask,
            pythonInstallerPackageTask,
            encoderUpdatesTask,
            toolUpdatesTask,
            latestDeewPackageTask,
            latestAvs2PipeModPackageTask,
            latestOpusToolsPackageTask,
            latestVshipVersionTask);

        return BuildStatusReport(
            readiness,
            localContextTask.Result,
            pypiVersionsTask.Result,
            pythonInstallerPackageTask.Result,
            encoderUpdatesTask.Result,
            toolUpdatesTask.Result,
            latestDeewPackageTask.Result,
            latestAvs2PipeModPackageTask.Result,
            latestOpusToolsPackageTask.Result,
            latestVshipVersionTask.Result,
            DateTimeOffset.Now,
            hasRemoteMetadata: true);
    }

    private async Task<SetupDependencyStatusReport> CheckDependencyUpdateCoreAsync(
        SetupDependencyKind kind,
        EnvironmentReadinessReport readiness,
        SetupDependencyStatusReport? previousReport,
        CancellationToken cancellationToken)
    {
        var localContext = await BuildLocalStatusContextAsync(readiness, cancellationToken);
        var baseReport = BuildLocalStatusReportFromContext(readiness, localContext, previousReport);

        SetupDependencyStatus? updated = kind switch
        {
            SetupDependencyKind.Python312 => BuildPythonStatus(
                readiness,
                localContext.TargetPython,
                localContext.HighestPython,
                await SafeGetLatestPythonInstallerPackageAsync(cancellationToken)),
            SetupDependencyKind.VapourSynth => BuildVapourSynthStatus(
                readiness,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["vapoursynth"] = await GetLatestPyPiVersionAsync("vapoursynth", cancellationToken)
                },
                localContext.CompatiblePythonReady),
            SetupDependencyKind.Awsmfunc => BuildAwsmfuncStatus(
                readiness,
                localContext.AwsmfuncVersion,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["awsmfunc"] = await GetLatestPyPiVersionAsync("awsmfunc", cancellationToken)
                },
                localContext.CompatiblePythonReady),
            SetupDependencyKind.Vsjetpack => BuildVsjetpackStatus(
                readiness,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["vsjetpack"] = await GetLatestPyPiVersionAsync("vsjetpack", cancellationToken)
                },
                localContext.CompatiblePythonReady),
            SetupDependencyKind.FfmpegBundle => BuildFfmpegBundleStatus(
                readiness,
                await SafeGetSingleToolUpdateAsync(ExternalToolKind.Ffmpeg, cancellationToken),
                hasRemoteMetadata: true),
            SetupDependencyKind.Av1an => BuildAv1anBackendStatus(
                readiness,
                await SafeGetSingleToolUpdateAsync(ExternalToolKind.Av1an, cancellationToken),
                hasRemoteMetadata: true),
            SetupDependencyKind.VsScope => BuildToolStatus(
                readiness,
                SetupDependencyKind.VsScope,
                RegisteredToolKind.VsScope,
                await SafeGetSingleToolUpdateAsync(ExternalToolKind.VsScope, cancellationToken),
                installSupported: true,
                hasRemoteMetadata: true),
            SetupDependencyKind.X264 => BuildEncoderStatus(
                readiness,
                RegisteredToolKind.X264,
                await SafeGetEncoderUpdatesAsync(cancellationToken),
                hasRemoteMetadata: true),
            SetupDependencyKind.X265 => BuildEncoderStatus(
                readiness,
                RegisteredToolKind.X265,
                await SafeGetEncoderUpdatesAsync(cancellationToken),
                hasRemoteMetadata: true),
            SetupDependencyKind.SvtAv1 => BuildEncoderStatus(
                readiness,
                RegisteredToolKind.SvtAv1,
                await SafeGetEncoderUpdatesAsync(cancellationToken),
                hasRemoteMetadata: true),
            SetupDependencyKind.Deew => BuildDeewStatus(
                readiness,
                await SafeGetLatestDeewPackageAsync(cancellationToken),
                hasRemoteMetadata: true),
            SetupDependencyKind.Avs2PipeMod => BuildAvs2PipeModStatus(
                readiness,
                await SafeGetLatestAvs2PipeModPackageAsync(cancellationToken),
                hasRemoteMetadata: true),
            SetupDependencyKind.OpusExt => BuildOpusToolsStatus(
                readiness,
                await SafeGetLatestOpusToolsPackageAsync(cancellationToken),
                hasRemoteMetadata: true),
            SetupDependencyKind.VshipPlugin => BuildVshipStatus(
                readiness,
                SetupDependencyKind.VshipPlugin,
                RegisteredToolKind.VapourSynthVshipPlugin,
                await SafeGetLatestVshipVersionAsync(cancellationToken)),
            SetupDependencyKind.Ffvship => BuildVshipStatus(
                readiness,
                SetupDependencyKind.Ffvship,
                RegisteredToolKind.Ffvship,
                await SafeGetLatestVshipVersionAsync(cancellationToken)),
            _ => null
        };

        if (updated is null)
        {
            return baseReport;
        }

        var enforced = ApplyMinimumVersionPolicy(updated);
        var dependencies = baseReport.Dependencies
            .Select(item => item.Kind == kind ? enforced : item)
            .ToArray();
        return new SetupDependencyStatusReport(DateTimeOffset.Now, dependencies);
    }

    private async Task<SetupDependencyStatusReport> GetLocalStatusReportCoreAsync(
        EnvironmentReadinessReport readiness,
        SetupDependencyStatusReport? previousReport,
        CancellationToken cancellationToken)
    {
        var localContext = await BuildLocalStatusContextAsync(readiness, cancellationToken);
        return BuildLocalStatusReportFromContext(readiness, localContext, previousReport);
    }

    private SetupDependencyStatusReport BuildLocalStatusReportFromContext(
        EnvironmentReadinessReport readiness,
        SetupStatusLocalContext localContext,
        SetupDependencyStatusReport? previousReport)
    {
        var localReport = BuildStatusReport(
            readiness,
            localContext,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
            pythonInstallerPackage: null,
            Array.Empty<EncoderUpdatePackage>(),
            Array.Empty<ExternalToolUpdatePackage>(),
            latestDeewPackage: null,
            latestAvs2PipeModPackage: null,
            latestOpusToolsPackage: null,
            latestVshipVersion: string.Empty,
            DateTimeOffset.Now,
            hasRemoteMetadata: false);

        if (previousReport is null)
        {
            return localReport;
        }

        var previousByKind = previousReport.Dependencies.ToDictionary(static item => item.Kind);
        var merged = localReport.Dependencies.Select(current =>
        {
            if (!previousByKind.TryGetValue(current.Kind, out var previous)
                || string.IsNullOrWhiteSpace(previous.LatestVersion))
            {
                return current;
            }

            var updateAvailable = !string.IsNullOrWhiteSpace(current.InstalledVersion)
                && HasSetupDependencyVersionUpdate(current.Kind, current.InstalledVersion, previous.LatestVersion);
            var releaseUrl = string.IsNullOrWhiteSpace(previous.ReleaseUrl) ? current.ReleaseUrl : previous.ReleaseUrl;
            return current with
            {
                LatestVersion = previous.LatestVersion,
                UpdateAvailable = updateAvailable,
                ReleaseUrl = releaseUrl
            };
        }).ToArray();

        return new SetupDependencyStatusReport(localReport.CheckedAt, merged);
    }

    private async Task<SetupStatusLocalContext> BuildLocalStatusContextAsync(
        EnvironmentReadinessReport readiness,
        CancellationToken cancellationToken)
    {
        if (ReferenceEquals(readiness, _localContextReadiness) && _localContext is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return _localContext;
        }

        cancellationToken.ThrowIfCancellationRequested();
        // The readiness scan already selected and validated Python and read distribution versions.
        using var discoveryScope = PythonRuntimeCompatibility.BeginDiscoveryScope(forceRefresh: true);
        var python = GetToolResult(readiness, RegisteredToolKind.Python);
        var versionMatch = Regex.Match(python.DetectedVersion, @"\d+\.\d+(?:\.\d+)?");
        var targetPython = python.State == ReadinessState.Ready
            && python.DetectedVersion.Contains("x64", StringComparison.OrdinalIgnoreCase)
            && Version.TryParse(versionMatch.Value, out var version)
            && PythonRuntimeCompatibility.IsSupportedRuntime(version, is64Bit: true)
                ? new PythonInstallation(version, python.ExecutablePath, true)
                : null;
        var deeStatus = await BuildDeeStatusAsync(readiness, cancellationToken);

        var context = new SetupStatusLocalContext(
            targetPython,
            null,
            targetPython is not null,
            GetToolResult(readiness, RegisteredToolKind.PythonModuleAwsmfunc).DetectedVersion,
            deeStatus);
        _localContextReadiness = readiness;
        _localContext = context;
        return context;
    }

    private SetupDependencyStatusReport BuildStatusReport(
        EnvironmentReadinessReport readiness,
        SetupStatusLocalContext localContext,
        IReadOnlyDictionary<string, string> pypiVersions,
        PythonInstallerPackage? pythonInstallerPackage,
        IReadOnlyList<EncoderUpdatePackage> encoderUpdates,
        IReadOnlyList<ExternalToolUpdatePackage> toolUpdates,
        DirectDownloadPackage? latestDeewPackage,
        DirectDownloadPackage? latestAvs2PipeModPackage,
        DirectDownloadPackage? latestOpusToolsPackage,
        string latestVshipVersion,
        DateTimeOffset checkedAt,
        bool hasRemoteMetadata)
    {
        var dependencies = new List<SetupDependencyStatus>
        {
            BuildPythonStatus(readiness, localContext.TargetPython, localContext.HighestPython, pythonInstallerPackage),
            BuildVapourSynthStatus(readiness, pypiVersions, localContext.CompatiblePythonReady),
            BuildAwsmfuncStatus(readiness, localContext.AwsmfuncVersion, pypiVersions, localContext.CompatiblePythonReady),
            BuildVsjetpackStatus(readiness, pypiVersions, localContext.CompatiblePythonReady),
            BuildVapourSynthUtilityPluginsStatus(readiness, localContext.CompatiblePythonReady),
            BuildVshipStatus(readiness, SetupDependencyKind.VshipPlugin, RegisteredToolKind.VapourSynthVshipPlugin, latestVshipVersion),
            BuildFfmpegBundleStatus(readiness, toolUpdates, hasRemoteMetadata),
            BuildEncoderStatus(readiness, RegisteredToolKind.X264, encoderUpdates, hasRemoteMetadata),
            BuildEncoderStatus(readiness, RegisteredToolKind.X265, encoderUpdates, hasRemoteMetadata),
            BuildEncoderStatus(readiness, RegisteredToolKind.SvtAv1, encoderUpdates, hasRemoteMetadata),
            BuildAv1anBackendStatus(readiness, toolUpdates, hasRemoteMetadata),
            BuildVshipStatus(readiness, SetupDependencyKind.Ffvship, RegisteredToolKind.Ffvship, latestVshipVersion),
            BuildAvs2PipeModStatus(readiness, latestAvs2PipeModPackage, hasRemoteMetadata),
            BuildToolStatus(readiness, SetupDependencyKind.DgDemux, RegisteredToolKind.DgDemux),
            BuildToolStatus(readiness, SetupDependencyKind.Eac3To, RegisteredToolKind.Eac3To),
            BuildDeewStatus(readiness, latestDeewPackage, hasRemoteMetadata),
            localContext.DeeStatus,
            BuildOpusToolsStatus(readiness, latestOpusToolsPackage, hasRemoteMetadata),
            BuildToolStatus(readiness, SetupDependencyKind.VsScope, RegisteredToolKind.VsScope, toolUpdates, installSupported: true, hasRemoteMetadata)
        };

        return new SetupDependencyStatusReport(checkedAt, dependencies.Select(ApplyMinimumVersionPolicy).ToArray());
    }

    private static SetupDependencyStatus ApplyMinimumVersionPolicy(SetupDependencyStatus status)
    {
        if (status.State == ReadinessState.Ready
            && ToolchainBaseline.IsBelowMinimumVersion(status.Kind, status.InstalledVersion))
        {
            return status with { State = ReadinessState.Partial };
        }

        return status;
    }

    private SetupDependencyStatus BuildPythonStatus(
        EnvironmentReadinessReport readiness,
        PythonInstallation? targetPython,
        PythonInstallation? highestPython,
        PythonInstallerPackage? installerPackage)
    {
        var latestVersion = installerPackage?.Version.ToString() ?? string.Empty;
        var releaseUrl = installerPackage?.ReleaseUrl ?? "https://www.python.org/downloads/windows/";
        if (targetPython is not null)
        {
            var pip = GetToolResult(readiness, RegisteredToolKind.Pip);
            var state = pip.State switch
            {
                ReadinessState.Ready => ReadinessState.Ready,
                ReadinessState.Misconfigured => ReadinessState.Misconfigured,
                _ => ReadinessState.Partial
            };
            return new SetupDependencyStatus(
                SetupDependencyKind.Python312,
                state,
                targetPython.VersionText,
                latestVersion,
                installerPackage is not null && targetPython.Version < installerPackage.Version,
                targetPython.ExecutablePath,
                releaseUrl,
                true,
                true,
                string.Join(
                    Environment.NewLine,
                    [$"pip: {BuildToolDetail(pip)}"]));
        }

        if (highestPython is not null)
        {
            var state = PythonRuntimeCompatibility.IsSupportedVersion(highestPython.Version) && highestPython.Is64Bit
                ? ReadinessState.Partial
                : ReadinessState.Missing;

            return new SetupDependencyStatus(
                SetupDependencyKind.Python312,
                state,
                highestPython.VersionText,
                latestVersion,
                installerPackage is not null && highestPython.Version < installerPackage.Version,
                highestPython.ExecutablePath,
                releaseUrl,
                true,
                true,
                string.Empty);
        }

        return new SetupDependencyStatus(
            SetupDependencyKind.Python312,
            ReadinessState.Missing,
            string.Empty,
            latestVersion,
            false,
            string.Empty,
            releaseUrl,
            true,
            true,
            string.Empty);
    }

    private SetupDependencyStatus BuildVapourSynthStatus(
        EnvironmentReadinessReport readiness,
        IReadOnlyDictionary<string, string> pypiVersions,
        bool targetPythonReady)
    {
        var probe = GetToolResult(readiness, RegisteredToolKind.Vspipe);
        var numpy = GetToolResult(readiness, RegisteredToolKind.PythonModuleNumpy);
        var latestVersion = NormalizeVapourSynthVersion(GetValueOrEmpty(pypiVersions, "vapoursynth"));
        var numpyProblem = numpy.State is ReadinessState.Missing or ReadinessState.Partial or ReadinessState.Misconfigured;
        var effectiveState = probe.State == ReadinessState.Ready && numpyProblem
            ? ReadinessState.Partial
            : probe.State;
        var detail = numpyProblem
            ? string.Join(Environment.NewLine, new[]
            {
                BuildToolDetail(probe),
                $"numpy: {BuildToolDetail(numpy)}"
            }.Where(static line => !string.IsNullOrWhiteSpace(line)))
            : BuildToolDetail(probe);

        return new SetupDependencyStatus(
            SetupDependencyKind.VapourSynth,
            effectiveState,
            NormalizeVapourSynthVersion(probe.DetectedVersion),
            latestVersion,
            !string.IsNullOrWhiteSpace(latestVersion)
                && AreVersionsComparableAndDifferent(probe.DetectedVersion, latestVersion),
            probe.ExecutablePath,
            VapourSynthToolchainPolicy.ReleaseUrl,
            true,
            targetPythonReady,
            detail);
    }

    private SetupDependencyStatus BuildAwsmfuncStatus(
        EnvironmentReadinessReport readiness,
        string installedVersion,
        IReadOnlyDictionary<string, string> pypiVersions,
        bool targetPythonReady)
    {
        var probe = GetToolResult(readiness, RegisteredToolKind.PythonModuleAwsmfunc);
        var latestVersion = GetValueOrEmpty(pypiVersions, "awsmfunc");
        return new SetupDependencyStatus(
            SetupDependencyKind.Awsmfunc,
            probe.State,
            installedVersion,
            latestVersion,
            !string.IsNullOrWhiteSpace(latestVersion)
                && AreVersionsComparableAndDifferent(installedVersion, latestVersion),
            probe.ExecutablePath,
            probe.ReleaseUrl,
            true,
            targetPythonReady,
            BuildToolDetail(probe));
    }

    private static SetupDependencyStatus BuildVapourSynthUtilityPluginsStatus(
        EnvironmentReadinessReport readiness,
        bool targetPythonReady)
    {
        var probe = GetToolResult(readiness, RegisteredToolKind.VapourSynthUtilityPlugins);
        var pythonPath = string.IsNullOrWhiteSpace(probe.ExecutablePath)
            ? GetToolResult(readiness, RegisteredToolKind.Python).ExecutablePath
            : probe.ExecutablePath;
        var canInstall = targetPythonReady && !string.IsNullOrWhiteSpace(pythonPath)
            && GetToolResult(readiness, RegisteredToolKind.Vspipe).IsReady;
        return new SetupDependencyStatus(
            SetupDependencyKind.VapourSynthUtilityPlugins, probe.State, string.Empty, string.Empty,
            false, pythonPath, string.Empty, true, canInstall,
            probe.PythonPackages is null ? probe.FailureReason : string.Empty,
            PythonPackages: probe.PythonPackages);
    }

    private SetupDependencyStatus BuildVsjetpackStatus(
        EnvironmentReadinessReport readiness,
        IReadOnlyDictionary<string, string> pypiVersions,
        bool targetPythonReady)
    {
        var probe = GetToolResult(readiness, RegisteredToolKind.PythonModuleVsjetpack);
        var latestVersion = GetValueOrEmpty(pypiVersions, "vsjetpack");

        return new SetupDependencyStatus(
            SetupDependencyKind.Vsjetpack,
            probe.State,
            probe.DetectedVersion,
            latestVersion,
            !string.IsNullOrWhiteSpace(latestVersion)
                && AreVersionsComparableAndDifferent(probe.DetectedVersion, latestVersion),
            probe.ExecutablePath,
            probe.ReleaseUrl,
            true,
            targetPythonReady,
            probe.PythonPackages is null ? BuildToolDetail(probe) : string.Empty,
            PythonPackages: probe.PythonPackages);
    }

    private SetupDependencyStatus BuildDeewStatus(
        EnvironmentReadinessReport readiness,
        DirectDownloadPackage? latestPackage,
        bool hasRemoteMetadata)
    {
        var probe = GetToolResult(readiness, RegisteredToolKind.Deew);
        var latestVersion = latestPackage?.Version ?? string.Empty;
        var updateAvailable = !string.IsNullOrWhiteSpace(latestVersion)
            && !string.IsNullOrWhiteSpace(probe.DetectedVersion)
            && AreVersionsComparableAndDifferent(probe.DetectedVersion, latestVersion);
        var automaticInstallEnabled = !hasRemoteMetadata || latestPackage is null || latestPackage.IsAutomatic;
        return new SetupDependencyStatus(
            SetupDependencyKind.Deew,
            probe.State,
            probe.DetectedVersion,
            latestVersion,
            updateAvailable,
            probe.ExecutablePath,
            latestPackage?.ReleaseUrl ?? probe.ReleaseUrl,
            true,
            automaticInstallEnabled,
            BuildToolDetail(probe));
    }

    private SetupDependencyStatus BuildAvs2PipeModStatus(
        EnvironmentReadinessReport readiness,
        DirectDownloadPackage? latestPackage,
        bool hasRemoteMetadata)
    {
        var probe = GetToolResult(readiness, RegisteredToolKind.Avs2PipeMod);
        var latestVersion = latestPackage?.Version ?? string.Empty;
        var updateAvailable = !string.IsNullOrWhiteSpace(latestVersion)
            && !string.IsNullOrWhiteSpace(probe.DetectedVersion)
            && AreVersionsComparableAndDifferent(probe.DetectedVersion, latestVersion);
        var automaticInstallEnabled = !hasRemoteMetadata || latestPackage is null || latestPackage.IsAutomatic;
        return new SetupDependencyStatus(
            SetupDependencyKind.Avs2PipeMod,
            probe.State,
            probe.DetectedVersion,
            latestVersion,
            updateAvailable,
            probe.ExecutablePath,
            latestPackage?.ReleaseUrl ?? probe.ReleaseUrl,
            true,
            automaticInstallEnabled,
            BuildToolDetail(probe));
    }

    private SetupDependencyStatus BuildOpusToolsStatus(
        EnvironmentReadinessReport readiness,
        DirectDownloadPackage? latestPackage,
        bool hasRemoteMetadata)
    {
        var probe = GetToolResult(readiness, RegisteredToolKind.OpusExt);
        var latestVersion = latestPackage?.Version ?? string.Empty;
        var updateAvailable = !string.IsNullOrWhiteSpace(latestVersion)
            && !string.IsNullOrWhiteSpace(probe.DetectedVersion)
            && HasSetupDependencyVersionUpdate(SetupDependencyKind.OpusExt, probe.DetectedVersion, latestVersion);
        var automaticInstallEnabled = !hasRemoteMetadata || latestPackage is null || latestPackage.IsAutomatic;
        return new SetupDependencyStatus(
            SetupDependencyKind.OpusExt,
            probe.State,
            probe.DetectedVersion,
            latestVersion,
            updateAvailable,
            probe.ExecutablePath,
            latestPackage?.ReleaseUrl ?? probe.ReleaseUrl,
            true,
            automaticInstallEnabled,
            BuildToolDetail(probe));
    }

    private SetupDependencyStatus BuildVshipStatus(
        EnvironmentReadinessReport readiness,
        SetupDependencyKind dependencyKind,
        RegisteredToolKind toolKind,
        string latestVersion)
    {
        var probe = GetToolResult(readiness, toolKind);
        var updateAvailable = !string.IsNullOrWhiteSpace(latestVersion)
            && !string.IsNullOrWhiteSpace(probe.DetectedVersion)
            && AreVersionsComparableAndDifferent(probe.DetectedVersion, latestVersion);
        return new SetupDependencyStatus(
            dependencyKind,
            probe.State,
            probe.DetectedVersion,
            latestVersion,
            updateAvailable,
            probe.ExecutablePath,
            probe.ReleaseUrl,
            false,
            false,
            BuildToolDetail(probe));
    }

    private SetupDependencyStatus BuildFfmpegBundleStatus(
        EnvironmentReadinessReport readiness,
        IReadOnlyList<ExternalToolUpdatePackage> toolUpdates,
        bool hasRemoteMetadata)
    {
        var ffmpeg = GetToolResult(readiness, RegisteredToolKind.Ffmpeg);
        var ffprobe = GetToolResult(readiness, RegisteredToolKind.Ffprobe);
        var latestPackage = toolUpdates.FirstOrDefault(static package => package.Kind == ExternalToolKind.Ffmpeg);
        var automaticInstallEnabled = !hasRemoteMetadata || latestPackage is null || latestPackage.IsAutomatic;
        var detail = string.Join(
            Environment.NewLine,
            [
                $"ffmpeg: {BuildToolDetail(ffmpeg)}",
                $"ffprobe: {BuildToolDetail(ffprobe)}"
            ]);

        return new SetupDependencyStatus(
            SetupDependencyKind.FfmpegBundle,
            ResolveCompositeState(ffmpeg, ffprobe),
            ffmpeg.DetectedVersion,
            latestPackage?.ReleaseName ?? string.Empty,
            latestPackage is not null && HasSetupDependencyVersionUpdate(
                SetupDependencyKind.FfmpegBundle,
                ffmpeg.DetectedVersion,
                latestPackage.ReleaseName),
            ffmpeg.ExecutablePath,
            latestPackage?.ReleaseUrl ?? ffmpeg.ReleaseUrl,
            true,
            automaticInstallEnabled,
            detail);
    }

    private SetupDependencyStatus BuildEncoderStatus(
        EnvironmentReadinessReport readiness,
        RegisteredToolKind toolKind,
        IReadOnlyList<EncoderUpdatePackage> encoderUpdates,
        bool hasRemoteMetadata)
    {
        var probe = GetToolResult(readiness, toolKind);
        var encoderKind = toolKind switch
        {
            RegisteredToolKind.X264 => EncoderKind.X264,
            RegisteredToolKind.X265 => EncoderKind.X265,
            RegisteredToolKind.SvtAv1 => EncoderKind.SvtAv1,
            _ => throw new ArgumentOutOfRangeException(nameof(toolKind), toolKind, null)
        };
        var dependencyKind = toolKind switch
        {
            RegisteredToolKind.X264 => SetupDependencyKind.X264,
            RegisteredToolKind.X265 => SetupDependencyKind.X265,
            RegisteredToolKind.SvtAv1 => SetupDependencyKind.SvtAv1,
            _ => throw new ArgumentOutOfRangeException(nameof(toolKind), toolKind, null)
        };
        var latestPackage = encoderUpdates.FirstOrDefault(package => package.Kind == encoderKind && package.Architecture == EncoderArchitecture.X64);
        var automaticInstallEnabled = !hasRemoteMetadata || latestPackage is null || latestPackage.IsAutomatic;
        var latestLabel = latestPackage is null
            ? string.Empty
            : dependencyKind == SetupDependencyKind.X265 && !ToolchainBaseline.RequiresX265Multilib(latestPackage.ReleaseName)
                ? $"{latestPackage.ReleaseName} (8+10-bit multilib)"
                : latestPackage.ReleaseName;

        return new SetupDependencyStatus(
            dependencyKind,
            probe.State,
            probe.DetectedVersion,
            latestLabel,
            latestPackage is not null && HasSetupDependencyVersionUpdate(
                dependencyKind,
                probe.DetectedVersion,
                latestLabel),
            probe.ExecutablePath,
            latestPackage?.ReleaseUrl ?? probe.ReleaseUrl,
            true,
            automaticInstallEnabled,
            BuildToolDetail(probe));
    }

    private SetupDependencyStatus BuildToolStatus(
        EnvironmentReadinessReport readiness,
        SetupDependencyKind dependencyKind,
        RegisteredToolKind toolKind,
        IReadOnlyList<ExternalToolUpdatePackage>? toolUpdates = null,
        bool installSupported = false,
        bool hasRemoteMetadata = false)
    {
        var probe = GetToolResult(readiness, toolKind);
        var latestPackage = dependencyKind switch
        {
            SetupDependencyKind.Av1an => toolUpdates?.FirstOrDefault(static package => package.Kind == ExternalToolKind.Av1an),
            SetupDependencyKind.VsScope => toolUpdates?.FirstOrDefault(static package => package.Kind == ExternalToolKind.VsScope),
            _ => null
        };
        var isInstallEnabled = installSupported && (!hasRemoteMetadata || latestPackage is null || latestPackage.IsAutomatic);

        return new SetupDependencyStatus(
            dependencyKind,
            probe.State,
            probe.DetectedVersion,
            latestPackage?.ReleaseName ?? string.Empty,
            latestPackage is not null && AreVersionsComparableAndDifferent(probe.DetectedVersion, latestPackage.ReleaseName),
            probe.ExecutablePath,
            latestPackage?.ReleaseUrl ?? probe.ReleaseUrl,
            installSupported,
            isInstallEnabled,
            BuildToolDetail(probe));
    }

    private static async Task<SetupDependencyStatus> BuildDeeStatusAsync(
        EnvironmentReadinessReport readiness,
        CancellationToken cancellationToken)
    {
        var deewPath = GetToolResult(readiness, RegisteredToolKind.Deew).ExecutablePath;
        var ffmpegPath = GetToolResult(readiness, RegisteredToolKind.Ffmpeg).ExecutablePath;
        var ffprobePath = GetToolResult(readiness, RegisteredToolKind.Ffprobe).ExecutablePath;
        var searchPath = DeewToolchain.BuildSearchPath(deewPath, ffmpegPath, ffprobePath);
        string[] names = ["dee_ddp_encoder", "dee_ddpjoc_encoder", "dee_dthd_encoder", "dee_ac4_encoder",
            "dee_ac4ajoc_encoder", "dee_aac_encoder", "dee_measure_loudness"];
        var components = await Task.WhenAll(names.Select(ProbeComponentAsync));
        var state = components.Count(component => component.State == ReadinessState.Ready) switch
        {
            var ready when ready == components.Length => ReadinessState.Ready,
            > 0 => ReadinessState.Partial,
            _ when components.All(component => component.State == ReadinessState.Missing) => ReadinessState.Missing,
            _ => ReadinessState.Misconfigured
        };
        var versions = components.Select(component => component.Version).OfType<Version>().Distinct().ToArray();
        return new SetupDependencyStatus(SetupDependencyKind.Dee, state,
            versions.Length == 1 ? versions[0].ToString() : string.Empty,
            string.Empty, false, string.Empty, string.Empty, false, false,
            string.Join(Environment.NewLine, components.Select(component => component.Detail)));

        async Task<(ReadinessState State, Version? Version, string Detail)> ProbeComponentAsync(string name)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = DeewToolchain.FindTool(deewPath, name, searchPath);
            if (path is null)
                return (ReadinessState.Missing, null, $"{name}: Missing");

            try
            {
                var output = await DeewToolchain.ProbeAsync(
                    DeewToolchain.StartInfo(path, searchPath), "--help", cancellationToken);
                var version = DeewToolchain.ReadDeeVersion(output);
                if (version is null)
                    return (ReadinessState.Misconfigured, null, $"{name}: DEE version unavailable | {path}");
                if (version < DeewToolchain.MinimumDeeVersion)
                    return (ReadinessState.Misconfigured, version,
                        $"{name}: {version} (requires ≥{DeewToolchain.MinimumDeeVersion}) | {path}");

                return (ReadinessState.Ready, version, $"{name}: {version} | {path}");
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException
                or UnauthorizedAccessException or InvalidOperationException)
            {
                return (ReadinessState.Misconfigured, null, $"{name}: {ex.Message.Split('\n', 2)[0].TrimEnd()}");
            }
        }
    }

    private SetupDependencyStatus BuildAv1anBackendStatus(
        EnvironmentReadinessReport readiness,
        IReadOnlyList<ExternalToolUpdatePackage>? toolUpdates,
        bool hasRemoteMetadata = false)
    {
        var probe = GetToolResult(readiness, RegisteredToolKind.Av1an);
        var latestPackage = toolUpdates?.FirstOrDefault(static package => package.Kind == ExternalToolKind.Av1an);
        var automaticInstallEnabled = !hasRemoteMetadata || latestPackage is null || latestPackage.IsAutomatic;
        var effectiveState = probe.State == ReadinessState.Ready && !probe.IsProtocolCompatible
            ? ReadinessState.Partial
            : probe.State;
        var compatibilityDetail = probe.State switch
        {
            ReadinessState.Ready when probe.IsProtocolCompatible => "Protocol compatible",
            ReadinessState.Ready => "Executable detected, protocol compatibility pending",
            _ => probe.BackendCompatibilityDetail
        };

        var detail = string.IsNullOrWhiteSpace(probe.DetectedVersion)
            ? compatibilityDetail
            : string.IsNullOrWhiteSpace(compatibilityDetail)
                ? probe.DetectedVersion
                : $"{probe.DetectedVersion} · {compatibilityDetail}";

        return new SetupDependencyStatus(
            SetupDependencyKind.Av1an,
            effectiveState,
            probe.DetectedVersion,
            latestPackage?.ReleaseName ?? string.Empty,
            latestPackage is not null && HasSetupDependencyVersionUpdate(SetupDependencyKind.Av1an, probe.DetectedVersion, latestPackage.ReleaseName),
            probe.ExecutablePath,
            latestPackage?.ReleaseUrl ?? probe.ReleaseUrl,
            true,
            automaticInstallEnabled,
            detail,
            probe.IsProtocolCompatible,
            probe.ProtocolVersion,
            compatibilityDetail);
    }

    private async Task InstallPythonAsync(
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        var installationsBeforeInstall = await DiscoverPythonInstallationsAsync(null, cancellationToken);
        var package = await SafeGetLatestPythonInstallerPackageAsync(cancellationToken) ?? _latestPythonInstallerPackage;
        Directory.CreateDirectory(_paths.DownloadsRootPath);
        var installerPath = Path.Combine(_paths.DownloadsRootPath, package.FileName);

        ReportProgress(progress, SetupDependencyKind.Python312, 5, $"Preparing Python {package.Version} installer...");
        await DownloadFileAsync(package.DownloadUrl, installerPath, SetupDependencyKind.Python312, progress, cancellationToken);

        ReportProgress(progress, SetupDependencyKind.Python312, 72, "Verifying Python installer integrity...");
        var language = _appSettingsService.Load().Language;
        var pythonInstallerLabel = language == AppLanguage.English ? "Python installer" : "Python 安装器";
        if (!string.IsNullOrWhiteSpace(package.Sha256))
        {
            await PackageIntegrityVerifier.VerifySha256Async(
                installerPath,
                package.Sha256,
                cancellationToken,
                pythonInstallerLabel,
                language);
        }

        PackageIntegrityVerifier.VerifyAuthenticodeSignature(
            installerPath,
            PythonInstallerPublishers,
            pythonInstallerLabel,
            language);

        ReportProgress(progress, SetupDependencyKind.Python312, 78, "Running Python installer...");
        await RunProcessAsync(
            installerPath,
            ["/quiet", "InstallAllUsers=0", "PrependPath=0", "Include_launcher=0", "AssociateFiles=0", "Include_test=0"],
            cancellationToken,
            timeoutMs: 600_000);

        ReportProgress(progress, SetupDependencyKind.Python312, 92, $"Verifying Python {package.Version}...");
        var installations = await DiscoverPythonInstallationsAsync(null, cancellationToken);
        var installedPython = installations
            .Where(static item => item.Is64Bit)
            .OrderByDescending(static item => item.Version)
            .FirstOrDefault(item => item.Version.Major == package.Version.Major && item.Version.Minor == package.Version.Minor && item.Version >= package.Version);
        if (installedPython is null)
        {
            throw new InvalidOperationException($"Python {package.Version} x64 installation finished, but the interpreter could not be detected afterwards.");
        }

        await EnsurePipCliLauncherAsync(installedPython.ExecutablePath, cancellationToken);
        var wasPreexisting = installationsBeforeInstall.Any(item =>
            string.Equals(item.ExecutablePath, installedPython.ExecutablePath, StringComparison.OrdinalIgnoreCase));
        _cliEnvironmentIntegrationService.RecordComponentOwnership(
            CliEnvironmentIntegrationService.GetPythonComponentKey(),
            ownsComponent: !wasPreexisting,
            installedPython.ExecutablePath,
            installedPython.Version.ToString(),
            [installerPath]);
        ReportProgress(progress, SetupDependencyKind.Python312, 100, $"Python {installedPython.Version} is ready.");
    }

    private async Task InstallVapourSynthAsync(
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        var pythonPath = await ResolveCompatiblePythonAsync(cancellationToken);
        await InstallPythonPackageCoreAsync(
            SetupDependencyKind.VapourSynth,
            pythonPath,
            "vapoursynth",
            progress,
            cancellationToken,
            finishPercent: 82);

        ReportProgress(progress, SetupDependencyKind.VapourSynth, 88, "Configuring VapourSynth...");
        await RunProcessAsync(
            pythonPath,
            ["-m", "vapoursynth", "config"],
            cancellationToken,
            timeoutMs: 120_000);

        await EnsureVspipeCliLauncherAsync(pythonPath, cancellationToken);

        ReportProgress(progress, SetupDependencyKind.VapourSynth, 92, "Installing numpy...");
        var installedRuntime = await QueryPythonDistributionVersionAsync(pythonPath, "vapoursynth", cancellationToken);
        var constraintPath = WriteVapourSynthConstraints(installedRuntime);
        List<string> numpyArgs =
        [
            "-m", "pip", "install",
            "--disable-pip-version-check", "--progress-bar", "off",
            "--only-binary=:all:"
        ];
        if (!string.IsNullOrWhiteSpace(constraintPath))
        {
            numpyArgs.Add("-c");
            numpyArgs.Add(constraintPath);
        }
        numpyArgs.Add("numpy");

        await RunProcessAsync(
            pythonPath,
            numpyArgs,
            cancellationToken,
            timeoutMs: 300_000,
            onOutput: line => ReportProgress(progress, SetupDependencyKind.VapourSynth, 95, line),
            onError: line => ReportProgress(progress, SetupDependencyKind.VapourSynth, 95, line));
        await RunProcessAsync(
            pythonPath,
            ["-c", ProcessToolProbeService.NumpyProbeScript],
            cancellationToken,
            timeoutMs: 30_000);

        ReportProgress(progress, SetupDependencyKind.VapourSynth, 100, "VapourSynth is ready.");
    }

    private async Task InstallPythonPackageAsync(
        SetupDependencyKind kind,
        string packageSpec,
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        var pythonPath = await ResolveCompatiblePythonAsync(cancellationToken);
        await InstallPythonPackageCoreAsync(kind, pythonPath, packageSpec, progress, cancellationToken, finishPercent: 100);
        ReportProgress(progress, kind, 100, "Installation completed.");
    }

    private async Task InstallVapourSynthUtilityPluginsAsync(
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        const SetupDependencyKind kind = SetupDependencyKind.VapourSynthUtilityPlugins;
        var pythonPath = await ResolveCompatiblePythonAsync(cancellationToken);
        await EnsurePipCliLauncherAsync(pythonPath, cancellationToken);
        IReadOnlyList<string> arguments =
            ["-m", "pip", "install", "--upgrade", "--force-reinstall", "--no-deps", "--only-binary=:all:",
                "--disable-pip-version-check", "--progress-bar", "off",
                "--extra-index-url", VapourSynthToolchainPolicy.VsWheelsIndex, .. VapourSynthPluginNames.Required];

        ReportProgress(progress, kind, 10, "Installing required VapourSynth plugins...");
        await RunProcessAsync(pythonPath, arguments, cancellationToken, timeoutMs: 600_000,
            onOutput: line => ReportProgress(progress, kind, MapPipProgress(line, 100), line),
            onError: line => ReportProgress(progress, kind, MapPipProgress(line, 100), line));
        await RunProcessAsync(pythonPath, ["-c", ProcessToolProbeService.VapourSynthUtilityPluginsProbeScript], cancellationToken, timeoutMs: 30_000);
        ReportProgress(progress, kind, 100, "Required VapourSynth plugins are installed.");
    }

    private async Task InstallLatestEncoderAsync(
        EncoderKind encoderKind,
        SetupDependencyKind dependencyKind,
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        ReportProgress(progress, dependencyKind, 10, "Checking encoder package...");
        var package = (await _encoderUpdateService.GetAvailableUpdatesAsync(cancellationToken))
            .FirstOrDefault(item => item.Kind == encoderKind && item.Architecture == EncoderArchitecture.X64 && item.IsAutomatic)
            ?? throw new InvalidOperationException($"No automatic package was found for {encoderKind.ToDisplayName()}.");

        ReportProgress(progress, dependencyKind, 35, $"Installing {package.ReleaseName}...");
        var downloadProgress = new Progress<PackageDownloadProgress>(download =>
            ReportPackageDownloadProgress(progress, dependencyKind, package.ReleaseName, download));
        var installedPath = await _encoderUpdateService.InstallUpdateAsync(package, cancellationToken, downloadProgress);
        ReportProgress(progress, dependencyKind, 92, "Verifying and deploying encoder files...");
        VerifyInstalledEncoder(package, installedPath);
        ReportProgress(progress, dependencyKind, 100, $"{encoderKind.ToDisplayName()} is ready.");
    }

    private async Task InstallLatestToolAsync(
        ExternalToolKind toolKind,
        SetupDependencyKind dependencyKind,
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        ReportProgress(progress, dependencyKind, 10, "Checking tool package...");
        var package = await _externalToolService.GetLatestPackageAsync(toolKind, useBaseline: false, cancellationToken);
        if (package is not { IsAutomatic: true })
        {
            var isEnglish = _appSettingsService.Load().Language == AppLanguage.English;
            throw new InvalidOperationException(toolKind switch
            {
                ExternalToolKind.Av1an => isEnglish
                    ? "No automatic Av1an package was found. Import av1an.exe manually instead."
                    : "当前未找到可自动安装的 Av1an 安装包，请手动导入 av1an.exe。",
                ExternalToolKind.VsScope => isEnglish
                    ? "No automatic VSScope release package was found. Confirm a Windows x64 archive is available on GitHub Releases, or locate VSScope.exe manually."
                    : "当前未找到可自动安装的 VSScope 发布包，请确认 GitHub Releases 已发布 Windows x64 压缩包或手动定位 VSScope.exe。",
                _ => isEnglish
                    ? $"No automatic package was found for {toolKind.ToDisplayName()}."
                    : $"未找到可自动安装的 {toolKind.ToDisplayName()} 安装包。"
            });
        }

        ReportProgress(progress, dependencyKind, 35, $"Installing {package.ReleaseName}...");
        var downloadProgress = new Progress<PackageDownloadProgress>(download =>
            ReportPackageDownloadProgress(progress, dependencyKind, package.ReleaseName, download));
        var installedPath = await _externalToolService.InstallUpdateAsync(package, cancellationToken, downloadProgress);
        ReportProgress(progress, dependencyKind, 92, "Verifying and deploying tool files...");
        await VerifyInstalledToolAsync(package, installedPath, cancellationToken);
        ReportProgress(progress, dependencyKind, 100, $"{toolKind.ToDisplayName()} is ready.");
    }

    private async Task InstallDeewAsync(
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        ReportProgress(progress, SetupDependencyKind.Deew, 10, "Checking deew release package...");
        var package = await SafeGetLatestDeewPackageAsync(cancellationToken);
        if (package is not { IsAutomatic: true, Sha256: { Length: 64 } sha256 })
        {
            throw new InvalidOperationException("No integrity-verified automatic package was found for deew.");
        }

        var manualPackage = ManualToolPackage.Find(SetupDependencyKind.Deew)
            ?? throw new InvalidOperationException("Managed deew directory configuration was not found.");
        var targetDirectory = manualPackage.GetDirectory(_paths.ToolsRootPath);
        Directory.CreateDirectory(_paths.DownloadsRootPath);
        Directory.CreateDirectory(targetDirectory);

        var stagingDirectory = Path.Combine(targetDirectory, $".flowencode-deew-install-{Guid.NewGuid():N}");
        Directory.CreateDirectory(stagingDirectory);
        var stagedExe = Path.Combine(stagingDirectory, "deew.exe");
        var language = _appSettingsService.Load().Language;

        try
        {
            ReportProgress(progress, SetupDependencyKind.Deew, 20, $"Downloading deew {package.Version}...");
            await DownloadFileAsync(package.DownloadUrl, stagedExe, SetupDependencyKind.Deew, progress, cancellationToken);

            ReportProgress(progress, SetupDependencyKind.Deew, 78, "Verifying deew SHA256 digest...");
            await PackageIntegrityVerifier.VerifySha256Async(
                stagedExe,
                sha256,
                cancellationToken,
                "deew",
                language);

            ReportProgress(progress, SetupDependencyKind.Deew, 86, "Deploying deew.exe...");
            var targetExe = Path.Combine(targetDirectory, "deew.exe");
            using (await DeewConfigLease.LockToolchainAsync(targetDirectory, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                ExecutionOutputStaging.FinalizeFiles([(stagedExe, targetExe)], overwrite: true);
            }

            ReportProgress(progress, SetupDependencyKind.Deew, 94, "Verifying installed deew...");
            var versionResult = await RunProcessAsync(targetExe, ["--version"], cancellationToken, timeoutMs: 20_000);
            var detectedVersion = DeewToolchain.ReadReportedVersion(versionResult.CombinedOutput);
            if (!DeewToolchain.IsSupportedVersion(versionResult.CombinedOutput)
                || !IsInstalledVersionVerified(SetupDependencyKind.Deew, detectedVersion, package.Version))
            {
                throw new InvalidOperationException(
                    $"deew update verification failed. Installed: {detectedVersion}; expected: {package.Version}.");
            }

            ReportProgress(progress, SetupDependencyKind.Deew, 100, $"deew {detectedVersion} is ready.");
        }
        finally
        {
            ExecutionOutputStaging.CleanupStagedDirectory(stagingDirectory);
        }
    }

    private async Task InstallAvs2PipeModAsync(
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        ReportProgress(progress, SetupDependencyKind.Avs2PipeMod, 10, "Checking Avs2PipeMod release package...");
        var package = await SafeGetLatestAvs2PipeModPackageAsync(cancellationToken);
        if (package is not { IsAutomatic: true, Sha256: { Length: 64 } sha256 })
        {
            throw new InvalidOperationException("No integrity-verified automatic package was found for Avs2PipeMod.");
        }

        var manualPackage = ManualToolPackage.Find(SetupDependencyKind.Avs2PipeMod)
            ?? throw new InvalidOperationException("Managed Avs2PipeMod directory configuration was not found.");
        var targetDirectory = manualPackage.GetDirectory(_paths.ToolsRootPath);
        Directory.CreateDirectory(_paths.DownloadsRootPath);
        var downloadPath = Path.Combine(_paths.DownloadsRootPath, $"avs2pipemod-{Guid.NewGuid():N}.zip");
        var extractRoot = Path.Combine(_paths.DownloadsRootPath, $"avs2pipemod-{Guid.NewGuid():N}");
        var language = _appSettingsService.Load().Language;

        try
        {
            ReportProgress(progress, SetupDependencyKind.Avs2PipeMod, 20, $"Downloading Avs2PipeMod {package.Version}...");
            await DownloadFileAsync(package.DownloadUrl, downloadPath, SetupDependencyKind.Avs2PipeMod, progress, cancellationToken);

            ReportProgress(progress, SetupDependencyKind.Avs2PipeMod, 76, "Verifying Avs2PipeMod SHA256 digest...");
            await PackageIntegrityVerifier.VerifySha256Async(
                downloadPath,
                sha256,
                cancellationToken,
                "Avs2PipeMod",
                language);

            ReportProgress(progress, SetupDependencyKind.Avs2PipeMod, 84, "Extracting Avs2PipeMod...");
            var sourceDirectory = await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(extractRoot);
                ExtractZipArchiveSafely(downloadPath, extractRoot);
                var extractedExe = manualPackage.FindExecutable(extractRoot)
                    ?? throw new FileNotFoundException("avs2pipemod64.exe was not found in the archive.");
                return Path.GetDirectoryName(extractedExe)!;
            }, cancellationToken);

            ReportProgress(progress, SetupDependencyKind.Avs2PipeMod, 90, "Deploying Avs2PipeMod...");
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                ManagedDirectoryInstaller.ReplaceDirectoryByMove(sourceDirectory, targetDirectory);
            }, cancellationToken);

            var installedExe = manualPackage.FindExecutable(targetDirectory)
                ?? throw new FileNotFoundException("Avs2PipeMod executable was not found after installation.");
            ReportProgress(progress, SetupDependencyKind.Avs2PipeMod, 95, "Verifying installed Avs2PipeMod...");
            var probeOutput = await RunProcessOutputAllowNonZeroAsync(installedExe, ["-version"], cancellationToken, timeoutMs: 20_000);
            var detectedVersion = ProcessToolProbeService.TryExtractAvs2PipeModVersion(probeOutput);
            if (!IsInstalledVersionVerified(SetupDependencyKind.Avs2PipeMod, detectedVersion, package.Version))
            {
                throw new InvalidOperationException(
                    $"Avs2PipeMod update verification failed. Installed: {detectedVersion}; expected: {package.Version}.");
            }

            ReportProgress(progress, SetupDependencyKind.Avs2PipeMod, 100, $"Avs2PipeMod {detectedVersion} is ready.");
        }
        finally
        {
            BestEffortCleanup.DeleteFile(downloadPath, $"Avs2PipeMod package '{package.AssetName}'");
            ExecutionOutputStaging.CleanupStagedDirectory(extractRoot);
        }
    }

    private async Task InstallOpusToolsAsync(
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        ReportProgress(progress, SetupDependencyKind.OpusExt, 10, "Checking opus-tools release package...");
        var package = await SafeGetLatestOpusToolsPackageAsync(cancellationToken);
        if (package is not { IsAutomatic: true, Sha256: { Length: 64 } sha256 })
        {
            throw new InvalidOperationException("No integrity-verified automatic package was found for opusenc.");
        }

        var manualPackage = ManualToolPackage.Find(SetupDependencyKind.OpusExt)
            ?? throw new InvalidOperationException("Managed opusenc directory configuration was not found.");
        var targetDirectory = manualPackage.GetDirectory(_paths.ToolsRootPath);
        Directory.CreateDirectory(_paths.DownloadsRootPath);
        var downloadPath = Path.Combine(_paths.DownloadsRootPath, $"opus-tools-{Guid.NewGuid():N}.zip");
        var extractRoot = Path.Combine(_paths.DownloadsRootPath, $"opus-tools-{Guid.NewGuid():N}");
        var language = _appSettingsService.Load().Language;

        try
        {
            ReportProgress(progress, SetupDependencyKind.OpusExt, 20, $"Downloading opus-tools {package.Version}...");
            await DownloadFileAsync(package.DownloadUrl, downloadPath, SetupDependencyKind.OpusExt, progress, cancellationToken);

            ReportProgress(progress, SetupDependencyKind.OpusExt, 76, "Verifying opus-tools SHA256 digest...");
            await PackageIntegrityVerifier.VerifySha256Async(
                downloadPath,
                sha256,
                cancellationToken,
                "opus-tools",
                language);

            ReportProgress(progress, SetupDependencyKind.OpusExt, 84, "Extracting opus-tools...");
            var sourceDirectory = await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(extractRoot);
                ExtractZipArchiveSafely(downloadPath, extractRoot);
                var extractedExe = manualPackage.FindExecutable(extractRoot)
                    ?? throw new FileNotFoundException("opusenc.exe was not found in the archive.");
                return Path.GetDirectoryName(extractedExe)!;
            }, cancellationToken);

            ReportProgress(progress, SetupDependencyKind.OpusExt, 90, "Deploying opusenc...");
            await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                ManagedDirectoryInstaller.ReplaceDirectoryByMove(sourceDirectory, targetDirectory);
            }, cancellationToken);

            var installedExe = manualPackage.FindExecutable(targetDirectory)
                ?? throw new FileNotFoundException("opusenc.exe was not found after installation.");
            ReportProgress(progress, SetupDependencyKind.OpusExt, 95, "Verifying installed opusenc...");
            var versionResult = await RunProcessAsync(installedExe, ["--version"], cancellationToken, timeoutMs: 20_000);
            var detectedVersion = ProcessToolProbeService.TryExtractOpusEncoderVersion(versionResult.CombinedOutput);
            if (!IsInstalledVersionVerified(SetupDependencyKind.OpusExt, detectedVersion, package.Version))
            {
                throw new InvalidOperationException(
                    $"opusenc update verification failed. Installed: {detectedVersion}; expected: {package.Version}.");
            }

            ReportProgress(progress, SetupDependencyKind.OpusExt, 100, $"opusenc {detectedVersion} is ready.");
        }
        finally
        {
            BestEffortCleanup.DeleteFile(downloadPath, $"opus-tools package '{package.AssetName}'");
            ExecutionOutputStaging.CleanupStagedDirectory(extractRoot);
        }
    }

    private static void ExtractZipArchiveSafely(string archivePath, string destinationDirectory)
    {
        var fullDestination = Path.GetFullPath(destinationDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        using var archive = ZipFile.OpenRead(archivePath);
        foreach (var entry in archive.Entries)
        {
            var destinationPath = Path.GetFullPath(Path.Combine(destinationDirectory, entry.FullName));
            if (!destinationPath.StartsWith(fullDestination, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Archive entry '{entry.FullName}' escapes the extraction directory.");
            }

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(destinationPath);
                continue;
            }

            var entryDirectory = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrWhiteSpace(entryDirectory))
            {
                Directory.CreateDirectory(entryDirectory);
            }

            entry.ExtractToFile(destinationPath, overwrite: true);
        }
    }

    private static void VerifyInstalledEncoder(EncoderUpdatePackage package, string installedPath)
    {
        if (string.IsNullOrWhiteSpace(installedPath) || !File.Exists(installedPath))
        {
            throw new InvalidOperationException($"{package.Kind.ToDisplayName()} update completed, but the managed executable was not found.");
        }

        if (EncoderBinaryProbe.DetectArchitecture(installedPath) != package.Architecture)
        {
            throw new InvalidOperationException($"{package.Kind.ToDisplayName()} update installed an unexpected executable architecture.");
        }

        var detectedVersion = EncoderBinaryProbe.ProbeVersion(installedPath, package.Kind);
        var dependencyKind = package.Kind switch
        {
            EncoderKind.X264 => SetupDependencyKind.X264,
            EncoderKind.X265 => SetupDependencyKind.X265,
            EncoderKind.SvtAv1 => SetupDependencyKind.SvtAv1,
            _ => throw new ArgumentOutOfRangeException(nameof(package), package.Kind, null)
        };
        if (!IsInstalledVersionVerified(dependencyKind, detectedVersion, package.ReleaseName))
        {
            throw new InvalidOperationException(
                $"{package.Kind.ToDisplayName()} update verification failed. Installed: {detectedVersion}; expected: {package.ReleaseName}.");
        }
    }

    private async Task VerifyInstalledToolAsync(
        ExternalToolUpdatePackage package,
        string installedPath,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(installedPath) || !File.Exists(installedPath))
        {
            throw new InvalidOperationException($"{package.Kind.ToDisplayName()} update completed, but the managed executable was not found.");
        }

        var versionArguments = package.Kind == ExternalToolKind.Ffmpeg ? "-version" : "--version";
        var versionResult = await RunProcessAsync(
            installedPath,
            [versionArguments],
            cancellationToken,
            timeoutMs: 20_000);
        var detectedVersion = FirstMeaningfulLine(versionResult.CombinedOutput);
        var dependencyKind = package.Kind switch
        {
            ExternalToolKind.Ffmpeg => SetupDependencyKind.FfmpegBundle,
            ExternalToolKind.Av1an => SetupDependencyKind.Av1an,
            ExternalToolKind.VsScope => SetupDependencyKind.VsScope,
            _ => throw new ArgumentOutOfRangeException(nameof(package), package.Kind, null)
        };
        if (!IsInstalledVersionVerified(dependencyKind, detectedVersion, package.ReleaseName))
        {
            throw new InvalidOperationException(
                $"{package.Kind.ToDisplayName()} update verification failed. Installed: {detectedVersion}; expected: {package.ReleaseName}.");
        }

        if (package.Kind == ExternalToolKind.Ffmpeg)
        {
            var ffprobePath = Path.Combine(Path.GetDirectoryName(installedPath) ?? string.Empty, "ffprobe.exe");
            if (!File.Exists(ffprobePath))
            {
                throw new InvalidOperationException("FFmpeg update completed, but ffprobe.exe was not deployed.");
            }

            await RunProcessAsync(ffprobePath, ["-version"], cancellationToken, timeoutMs: 20_000);
            return;
        }

        if (package.Kind == ExternalToolKind.VsScope)
        {
            var workerPath = Path.Combine(Path.GetDirectoryName(installedPath) ?? string.Empty, "vsscope-worker.exe");
            if (!File.Exists(workerPath))
            {
                throw new InvalidOperationException("VSScope update completed, but vsscope-worker.exe was not deployed.");
            }

            return;
        }

        var protocolResult = await RunProcessAsync(
            installedPath,
            ["--protocol-version"],
            cancellationToken,
            timeoutMs: 20_000);
        if (string.IsNullOrWhiteSpace(FirstMeaningfulLine(protocolResult.CombinedOutput)))
        {
            throw new InvalidOperationException("Av1an update completed, but protocol compatibility could not be verified.");
        }
    }

    private async Task UninstallPythonAsync(
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        var componentKey = CliEnvironmentIntegrationService.GetPythonComponentKey();
        var ownership = RequireOwnedComponent(componentKey, "Python");
        if (!Version.TryParse(ownership.InstalledVersion, out var installedVersion))
        {
            throw new InvalidOperationException("The managed Python version record is invalid; uninstall was refused.");
        }

        ReportProgress(progress, SetupDependencyKind.Python312, 10, $"Locating Python {installedVersion} uninstall entry...");
        var installerPath = ownership.OwnedItems.FirstOrDefault(path =>
            File.Exists(path)
            && Path.GetFileName(path).Contains(installedVersion.ToString(), StringComparison.OrdinalIgnoreCase));
        SilentCommand command;
        if (!string.IsNullOrWhiteSpace(installerPath))
        {
            command = new SilentCommand(installerPath, ["/uninstall", "/quiet"]);
        }
        else
        {
            var uninstallEntry = FindPythonUninstallEntry(installedVersion, ownership.InstallationPath)
                ?? throw new InvalidOperationException("The exact FlowEncode-managed Python uninstall entry was not found; uninstall was refused.");
            command = BuildSilentUninstallCommand(uninstallEntry);
        }

        ReportProgress(progress, SetupDependencyKind.Python312, 35, "Running Python uninstaller...");
        await RunProcessAsync(command.FileName, command.Arguments, cancellationToken, timeoutMs: 600_000);

        ReportProgress(progress, SetupDependencyKind.Python312, 90, $"Verifying Python {installedVersion} removal...");
        if (File.Exists(ownership.InstallationPath))
        {
            throw new InvalidOperationException($"Python {installedVersion} is still present after uninstall completed.");
        }

        _cliEnvironmentIntegrationService.RemoveComponentOwnership(componentKey);
        _cliEnvironmentIntegrationService.Synchronize();
        ReportProgress(progress, SetupDependencyKind.Python312, 100, $"Python {installedVersion} was removed.");
    }

    private async Task UninstallPythonPackageAsync(
        SetupDependencyKind kind,
        string packageName,
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        var componentKey = CliEnvironmentIntegrationService.GetPythonPackageComponentKey(packageName);
        var ownership = RequireOwnedComponent(componentKey, packageName);
        var pythonPath = ownership.InstallationPath;
        if (!File.Exists(pythonPath))
        {
            throw new InvalidOperationException($"The Python interpreter recorded for {packageName} no longer exists; uninstall was refused.");
        }

        ReportProgress(progress, kind, 15, $"Uninstalling {packageName}...");
        await RunProcessAsync(
            pythonPath,
            ["-m", "pip", "uninstall", "-y", packageName],
            cancellationToken,
            timeoutMs: 600_000,
            onOutput: line => ReportProgress(progress, kind, 50, line),
            onError: line => ReportProgress(progress, kind, 50, line));
        _cliEnvironmentIntegrationService.RemoveComponentOwnership(componentKey);

        ReportProgress(progress, kind, 100, $"{packageName} was removed.");
    }

    private async Task UninstallManagedEncoderAsync(
        EncoderKind encoderKind,
        SetupDependencyKind dependencyKind,
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        ReportProgress(progress, dependencyKind, 25, $"Removing {encoderKind.ToDisplayName()}...");
        await _toolchainService.RemoveBinaryAsync(encoderKind, cancellationToken);
        ReportProgress(progress, dependencyKind, 100, $"{encoderKind.ToDisplayName()} was removed.");
    }

    private async Task UninstallManagedToolAsync(
        ExternalToolKind toolKind,
        SetupDependencyKind dependencyKind,
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        ReportProgress(progress, dependencyKind, 25, $"Removing {toolKind.ToDisplayName()}...");
        await _externalToolService.RemoveManagedBinaryAsync(toolKind, cancellationToken);
        ReportProgress(progress, dependencyKind, 100, $"{toolKind.ToDisplayName()} was removed.");
    }

    private async Task UninstallManualDependencyAsync(
        SetupDependencyKind kind,
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ReportProgress(progress, kind, 25, "Removing installed files...");

        var package = ManualToolPackage.Find(kind)
            ?? throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        var toolsRoot = _paths.ToolsRootPath;
        var managedDirectory = package.GetDirectory(toolsRoot);

        if (kind == SetupDependencyKind.Deew)
        {
            if (Directory.Exists(managedDirectory))
            {
                var shouldDeleteDirectory = false;
                var lockFilePath = Path.Combine(managedDirectory, DeewConfigLease.LockFileName);
                using (await DeewConfigLease.LockToolchainAsync(managedDirectory, cancellationToken))
                {
                    foreach (var name in package.ExecutableNames)
                    {
                        var candidate = Path.Combine(managedDirectory, name);
                        if (File.Exists(candidate))
                        {
                            File.Delete(candidate);
                        }
                    }

                    shouldDeleteDirectory = !Directory.EnumerateFileSystemEntries(managedDirectory)
                        .Any(static entry => !string.Equals(Path.GetFileName(entry), DeewConfigLease.LockFileName, StringComparison.OrdinalIgnoreCase));
                }

                if (shouldDeleteDirectory)
                {
                    try
                    {
                        if (File.Exists(lockFilePath))
                        {
                            File.Delete(lockFilePath);
                        }

                        if (Directory.Exists(managedDirectory) && !Directory.EnumerateFileSystemEntries(managedDirectory).Any())
                        {
                            Directory.Delete(managedDirectory, recursive: false);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // Another process or scanner acquired the lock/directory concurrently; leave the directory intact.
                    }
                }
            }

            foreach (var path in package.GetLegacyPaths(toolsRoot))
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }

            ReportProgress(progress, kind, 100, "Installed files were removed.");
            return;
        }

        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Directory.Exists(managedDirectory))
            {
                Directory.Delete(managedDirectory, recursive: true);
            }

            foreach (var path in package.GetLegacyPaths(toolsRoot))
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }, cancellationToken);

        ReportProgress(progress, kind, 100, "Installed files were removed.");
    }

    private Task UninstallVshipPluginAsync(
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReportProgress(progress, SetupDependencyKind.VshipPlugin, 25, "Removing imported Vship plugin files...");
            VshipPluginPackage.Uninstall(_paths.SettingsRootPath);
            ReportProgress(progress, SetupDependencyKind.VshipPlugin, 100, "Imported Vship plugin files were removed.");
        }, cancellationToken);
    }

    private async Task InstallPythonPackageCoreAsync(
        SetupDependencyKind kind,
        string pythonPath,
        string packageSpec,
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken,
        double finishPercent)
    {
        var distributionName = ExtractPythonDistributionName(packageSpec);
        var versionBeforeInstall = await QueryPythonDistributionVersionAsync(
            pythonPath,
            distributionName,
            cancellationToken);
        await EnsurePipCliLauncherAsync(pythonPath, cancellationToken);
        ReportProgress(progress, kind, 10, "Preparing compatible pip install...");
        IReadOnlyList<string> arguments;
        if (kind == SetupDependencyKind.Vsjetpack)
        {
            var installedRuntime = await QueryPythonDistributionVersionAsync(pythonPath, "vapoursynth", cancellationToken);
            arguments = VapourSynthToolchainPolicy.VsjetpackInstallArguments(WriteVapourSynthConstraints(installedRuntime));
        }
        else if (kind == SetupDependencyKind.VapourSynth)
        {
            arguments = VapourSynthToolchainPolicy.InstallArguments(packageSpec);
        }
        else
        {
            var installedRuntime = await QueryPythonDistributionVersionAsync(pythonPath, "vapoursynth", cancellationToken);
            arguments = VapourSynthToolchainPolicy.InstallArguments(packageSpec, WriteVapourSynthConstraints(installedRuntime));
        }
        if (kind == SetupDependencyKind.Awsmfunc)
            arguments = [.. arguments, "--extra-index-url", VapourSynthToolchainPolicy.VsWheelsIndex, .. VapourSynthPluginNames.Required];

        await RunProcessAsync(
            pythonPath,
            arguments,
            cancellationToken,
            timeoutMs: 600_000,
            onOutput: line => ReportProgress(progress, kind, MapPipProgress(line, finishPercent), line),
            onError: line => ReportProgress(progress, kind, MapPipProgress(line, finishPercent), line));

        if (kind == SetupDependencyKind.Vsjetpack)
        {
            await RunProcessAsync(pythonPath, ["-c", ProcessToolProbeService.VsjetpackFullProbeScript], cancellationToken, timeoutMs: 30_000);
        }
        else if (kind == SetupDependencyKind.Awsmfunc)
        {
            await RunProcessAsync(pythonPath, ["-c", ProcessToolProbeService.AwsmfuncProbeScript], cancellationToken, timeoutMs: 30_000);
            await RunProcessAsync(pythonPath, ["-c", ProcessToolProbeService.VapourSynthUtilityPluginsProbeScript], cancellationToken, timeoutMs: 30_000);
        }

        var installedVersion = await QueryPythonDistributionVersionAsync(
            pythonPath,
            distributionName,
            cancellationToken);
        if (string.IsNullOrWhiteSpace(installedVersion))
        {
            throw new InvalidOperationException($"pip completed, but distribution '{distributionName}' could not be verified.");
        }

        _cliEnvironmentIntegrationService.RecordComponentOwnership(
            CliEnvironmentIntegrationService.GetPythonPackageComponentKey(distributionName),
            ownsComponent: string.IsNullOrWhiteSpace(versionBeforeInstall),
            pythonPath,
            installedVersion,
            [distributionName]);
    }

    private string? WriteVapourSynthConstraints(string? installedRuntimeVersion = null)
    {
        if (string.IsNullOrWhiteSpace(installedRuntimeVersion))
        {
            return null;
        }

        var path = Path.Combine(_paths.DownloadsRootPath, "vapoursynth-runtime-constraints.txt");
        PersistentFileWriter.WriteAllText(path, "vapoursynth==" + installedRuntimeVersion.Trim(), new System.Text.UTF8Encoding(false));
        return path;
    }

    private static string ExtractPythonDistributionName(string packageSpec)
    {
        var match = Regex.Match(packageSpec, @"^[A-Za-z0-9_.-]+");
        return match.Success
            ? match.Value
            : throw new InvalidOperationException($"Unable to determine the Python distribution name from '{packageSpec}'.");
    }

    private async Task<string> ResolveCompatiblePythonAsync(CancellationToken cancellationToken)
    {
        var installations = await DiscoverPythonInstallationsAsync(null, cancellationToken);
        var target = OrderPythonInstallations(installations)
            .FirstOrDefault(static item => PythonRuntimeCompatibility.IsSupportedRuntime(item.Version, item.Is64Bit));

        return target?.ExecutablePath
            ?? throw new InvalidOperationException("Python 3.13 or newer x64 was not detected. Install a supported x64 Python first.");
    }

    private async Task<string> ResolvePreferredPythonAsync(CancellationToken cancellationToken)
    {
        var installations = await DiscoverPythonInstallationsAsync(null, cancellationToken);
        var ordered = OrderPythonInstallations(installations).ToList();
        var target = ordered.FirstOrDefault(static item => PythonRuntimeCompatibility.IsSupportedRuntime(item.Version, item.Is64Bit));
        return target?.ExecutablePath
            ?? ordered.FirstOrDefault()?.ExecutablePath
            ?? throw new InvalidOperationException("No Python interpreter was detected.");
    }

    private PythonUninstallEntry? FindPythonUninstallEntry(Version expectedVersion, string expectedExecutablePath)
    {
        var paths = new[]
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
        };

        foreach (var path in paths)
        {
            using var currentUser = Registry.CurrentUser.OpenSubKey(path);
            foreach (var entry in EnumeratePythonUninstallEntries(currentUser))
            {
                if (IsMatchingPythonUninstallEntry(entry, expectedVersion, expectedExecutablePath))
                {
                    return entry;
                }
            }

            using var localMachine = Registry.LocalMachine.OpenSubKey(path);
            foreach (var entry in EnumeratePythonUninstallEntries(localMachine))
            {
                if (IsMatchingPythonUninstallEntry(entry, expectedVersion, expectedExecutablePath))
                {
                    return entry;
                }
            }
        }

        return null;
    }

    private static bool IsMatchingPythonUninstallEntry(
        PythonUninstallEntry entry,
        Version expectedVersion,
        string expectedExecutablePath)
    {
        if (entry.Version != expectedVersion)
        {
            return false;
        }

        var expectedDirectory = Path.GetDirectoryName(expectedExecutablePath);
        return !string.IsNullOrWhiteSpace(entry.InstallLocation)
            && !string.IsNullOrWhiteSpace(expectedDirectory)
            && string.Equals(
                Path.GetFullPath(entry.InstallLocation).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(expectedDirectory).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<PythonUninstallEntry> EnumeratePythonUninstallEntries(RegistryKey? root)
    {
        if (root is null)
        {
            yield break;
        }

        foreach (var keyName in root.GetSubKeyNames())
        {
            using var subKey = root.OpenSubKey(keyName);
            if (subKey is null)
            {
                continue;
            }

            var displayName = subKey.GetValue("DisplayName") as string;
            if (string.IsNullOrWhiteSpace(displayName)
                || !displayName.Contains("Python", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var uninstallString = subKey.GetValue("QuietUninstallString") as string
                ?? subKey.GetValue("UninstallString") as string;
            if (string.IsNullOrWhiteSpace(uninstallString))
            {
                continue;
            }

            var versionText = (subKey.GetValue("DisplayVersion") as string) ?? ExtractVersionFromText(displayName);
            if (!Version.TryParse(ExtractVersionFromText(versionText), out var version))
            {
                continue;
            }

            yield return new PythonUninstallEntry(
                displayName,
                version,
                uninstallString,
                subKey.GetValue("QuietUninstallString") as string,
                subKey.GetValue("InstallLocation") as string);
        }
    }

    private static SilentCommand BuildSilentUninstallCommand(PythonUninstallEntry entry)
    {
        var commandLine = !string.IsNullOrWhiteSpace(entry.QuietUninstallString)
            ? entry.QuietUninstallString
            : entry.UninstallString;
        var parsed = ParseCommandLine(commandLine);
        var arguments = parsed.Arguments.ToList();

        if (Path.GetFileName(parsed.FileName).Contains("msiexec", StringComparison.OrdinalIgnoreCase))
        {
            if (!arguments.Any(static argument => argument.Equals("/qn", StringComparison.OrdinalIgnoreCase)))
            {
                arguments.Add("/qn");
            }

            if (!arguments.Any(static argument => argument.Equals("/norestart", StringComparison.OrdinalIgnoreCase)))
            {
                arguments.Add("/norestart");
            }
        }
        else if (!arguments.Any(static argument =>
                     argument.Equals("/quiet", StringComparison.OrdinalIgnoreCase)
                     || argument.Equals("-quiet", StringComparison.OrdinalIgnoreCase)
                     || argument.Equals("/passive", StringComparison.OrdinalIgnoreCase)))
        {
            arguments.Add("/quiet");
        }

        return new SilentCommand(parsed.FileName, arguments);
    }

    private ManagedComponentOwnership RequireOwnedComponent(string componentKey, string displayName)
    {
        var ownership = _cliEnvironmentIntegrationService.GetComponentOwnership(componentKey);
        return ownership is { OwnsComponent: true }
            ? ownership
            : throw new InvalidOperationException($"{displayName} was not installed by FlowEncode; uninstall was refused to protect the user's environment.");
    }

    private static SilentCommand ParseCommandLine(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
        {
            throw new InvalidOperationException("The uninstall command line is empty.");
        }

        var text = commandLine.Trim();
        string fileName;
        string remaining;

        if (text.StartsWith('"'))
        {
            var closingQuote = text.IndexOf('"', 1);
            if (closingQuote < 0)
            {
                throw new InvalidOperationException("The uninstall command line is malformed.");
            }

            fileName = text[1..closingQuote];
            remaining = text[(closingQuote + 1)..].Trim();
        }
        else
        {
            var separator = text.IndexOf(' ');
            if (separator < 0)
            {
                fileName = text;
                remaining = string.Empty;
            }
            else
            {
                fileName = text[..separator];
                remaining = text[(separator + 1)..].Trim();
            }
        }

        return new SilentCommand(fileName, SplitCommandLineArguments(remaining));
    }

    private static IReadOnlyList<string> SplitCommandLineArguments(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Array.Empty<string>();
        }

        var arguments = new List<string>();
        var builder = new System.Text.StringBuilder();
        var inQuotes = false;

        foreach (var character in value)
        {
            switch (character)
            {
                case '"':
                    inQuotes = !inQuotes;
                    break;
                case ' ' when !inQuotes:
                    if (builder.Length > 0)
                    {
                        arguments.Add(builder.ToString());
                        builder.Clear();
                    }

                    break;
                default:
                    builder.Append(character);
                    break;
            }
        }

        if (builder.Length > 0)
        {
            arguments.Add(builder.ToString());
        }

        return arguments;
    }

    private static string ExtractVersionFromText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var match = Regex.Match(value, "(\\d+\\.\\d+(?:\\.\\d+)*)");
        return match.Success ? match.Value : value;
    }

    private async Task DownloadFileAsync(
        string url,
        string destinationPath,
        SetupDependencyKind kind,
        IProgress<SetupInstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var response = await _downloadHttpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength;
        await using var sourceStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var targetStream = File.Open(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);

        var buffer = new byte[81920];
        long totalRead = 0;
        while (true)
        {
            var read = await sourceStream.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                break;
            }

            await targetStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            totalRead += read;

            if (totalBytes.HasValue && totalBytes.Value > 0)
            {
                var percent = 5 + (totalRead * 65.0 / totalBytes.Value);
                ReportProgress(progress, kind, percent, $"Downloading installer... {totalRead / 1024 / 1024} MB");
            }
        }
    }

    private async Task<IReadOnlyList<PythonInstallation>> DiscoverPythonInstallationsAsync(
        EnvironmentReadinessReport? readiness,
        CancellationToken cancellationToken)
    {
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new List<PythonInstallation>();

        var pythonProbe = readiness?.Tools.FirstOrDefault(static tool => tool.Kind == RegisteredToolKind.Python);
        if (!string.IsNullOrWhiteSpace(pythonProbe?.ExecutablePath))
        {
            candidates.Add(pythonProbe.ExecutablePath);
        }

        foreach (var root in EnumeratePathRoots())
        {
            var candidatePath = Path.Combine(root, "python.exe");
            if (File.Exists(candidatePath))
            {
                candidates.Add(candidatePath);
            }
        }

        candidates.UnionWith(GetPythonBindings());
        candidates.UnionWith(PythonRuntimeCompatibility.EnumerateKnownPythonExecutablePaths());

        foreach (var candidate in candidates)
        {
            var installation = await ProbePythonInstallationAsync(candidate, cancellationToken);
            if (installation is not null)
            {
                results.Add(installation);
            }
        }

        return results;
    }

    private async Task<PythonInstallation?> ProbePythonInstallationAsync(string pythonPath, CancellationToken cancellationToken)
    {
        try
        {
            var result = await RunProcessAsync(
                pythonPath,
                ["-c", PythonRuntimeCompatibility.BuildProbeScript()],
                cancellationToken,
                timeoutMs: 20_000);
            var lines = SplitLines(result.Output);
            if (result.ExitCode != 0
                || lines.Count < 3
                || !Version.TryParse(lines[0], out var version)
                || !int.TryParse(lines[2], out var pointerSize))
            {
                return null;
            }

            var executablePath = lines.Count > 1 && File.Exists(lines[1])
                ? Path.GetFullPath(lines[1])
                : Path.GetFullPath(pythonPath);
            return new PythonInstallation(version, executablePath, pointerSize == 64, lines.Contains("VS_PRESENT"));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    private IReadOnlyList<string> GetPythonBindings()
    {
        var bindings = new List<string>();
        if (_appSettingsService.Load().EffectiveManualToolPaths.TryGetValue(
            ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Python), out var manual))
        {
            var resolved = PythonRuntimeCompatibility.ResolvePythonExecutablePath(manual);
            if (resolved is not null) bindings.Add(resolved);
        }
        if (_appSettingsService.Load().EffectiveManualToolPaths.TryGetValue(
            ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Vspipe), out var vspipe))
        {
            var owner = PythonRuntimeCompatibility.FindOwningPython(vspipe);
            if (owner is not null) bindings.Add(owner);
        }
        bindings.AddRange(PythonRuntimeCompatibility.EnumerateEnvironmentPythonExecutablePaths());
        return bindings.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private IEnumerable<PythonInstallation> OrderPythonInstallations(IEnumerable<PythonInstallation> installations)
    {
        var bindings = GetPythonBindings();
        var pathRuntimes = PythonRuntimeCompatibility.EnumeratePathPythonExecutablePaths().ToArray();
        return installations.OrderByDescending(static item => PythonRuntimeCompatibility.IsSupportedRuntime(item.Version, item.Is64Bit))
            .ThenBy(item => PythonRuntimeCompatibility.SelectionRank(item.ExecutablePath, item.HasVapourSynth, item.Version, bindings, pathRuntimes))
            .ThenByDescending(static item => item.Version);
    }

    private async Task<string> QueryPythonDistributionVersionAsync(
        string? pythonPath,
        string distributionName,
        CancellationToken cancellationToken,
        bool propagateProbeFailure = false)
    {
        if (string.IsNullOrWhiteSpace(pythonPath) || !File.Exists(pythonPath))
        {
            return string.Empty;
        }

        var escapedName = distributionName.Replace("\\", "\\\\").Replace("'", "\\'");
        var script = string.Join(
            "\n",
            "import importlib.metadata, sys",
            $"name = '{escapedName}'",
            "try:",
            "    print(importlib.metadata.version(name))",
            "except importlib.metadata.PackageNotFoundError:",
            "    pass");

        try
        {
            var result = await RunProcessAsync(
                pythonPath,
                ["-c", script],
                cancellationToken,
                timeoutMs: 20_000);
            return FirstMeaningfulLine(result.Output);
        }
        catch (Exception ex) when (!propagateProbeFailure && ex is not OperationCanceledException)
        {
            return string.Empty;
        }
    }

    private async Task<IReadOnlyDictionary<string, string>> GetLatestPyPiVersionsAsync(CancellationToken cancellationToken)
    {
        var packageNames = new[] { "vapoursynth", "awsmfunc", "vsjetpack" };
        var tasks = packageNames.ToDictionary(
            static packageName => packageName,
            packageName => GetLatestPyPiVersionAsync(packageName, cancellationToken));

        await Task.WhenAll(tasks.Values);

        return tasks.ToDictionary(
            static pair => pair.Key,
            static pair => pair.Value.Result,
            StringComparer.OrdinalIgnoreCase);
    }

    private async Task<string> GetLatestPyPiVersionAsync(string packageName, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _apiHttpClient.GetAsync($"https://pypi.org/pypi/{packageName}/json", cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var payload = await JsonSerializer.DeserializeAsync<PyPiPackageResponse>(stream, JsonOptions, cancellationToken);
            return payload?.Info?.Version ?? string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return string.Empty;
        }
    }

    private async Task<IReadOnlyList<EncoderUpdatePackage>> SafeGetEncoderUpdatesAsync(CancellationToken cancellationToken)
    {
        if (_encoderUpdateService is null) return Array.Empty<EncoderUpdatePackage>();
        try
        {
            return await _encoderUpdateService.GetAvailableUpdatesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Array.Empty<EncoderUpdatePackage>();
        }
    }

    private async Task<IReadOnlyList<ExternalToolUpdatePackage>> SafeGetToolUpdatesAsync(CancellationToken cancellationToken)
    {
        if (_externalToolService is null) return Array.Empty<ExternalToolUpdatePackage>();
        try
        {
            return await _externalToolService.GetAvailableUpdatesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Array.Empty<ExternalToolUpdatePackage>();
        }
    }

    private async Task<IReadOnlyList<ExternalToolUpdatePackage>> SafeGetSingleToolUpdateAsync(
        ExternalToolKind toolKind,
        CancellationToken cancellationToken)
    {
        if (_externalToolService is null) return Array.Empty<ExternalToolUpdatePackage>();
        try
        {
            var package = await _externalToolService.GetLatestPackageAsync(toolKind, useBaseline: false, cancellationToken);
            return package is null ? Array.Empty<ExternalToolUpdatePackage>() : [package];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Array.Empty<ExternalToolUpdatePackage>();
        }
    }

    private Task<DirectDownloadPackage?> SafeGetLatestDeewPackageAsync(CancellationToken cancellationToken) =>
        SafeGetGitHubDirectPackageAsync(
            "pcrlnd/deew",
            static asset => asset.Name.Equals("deew.exe", StringComparison.OrdinalIgnoreCase),
            cancellationToken);

    private Task<DirectDownloadPackage?> SafeGetLatestAvs2PipeModPackageAsync(CancellationToken cancellationToken) =>
        SafeGetGitHubDirectPackageAsync(
            "chikuzen/avs2pipemod",
            static asset => asset.Name.StartsWith("avs2pipemod-", StringComparison.OrdinalIgnoreCase)
                && asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase),
            cancellationToken);

    private Task<DirectDownloadPackage?> SafeGetLatestOpusToolsPackageAsync(CancellationToken cancellationToken) =>
        SafeGetGitHubDirectPackageAsync(
            "frankie1024/opus-tools-windows-builds",
            static asset => asset.Name.StartsWith("opus-tools-", StringComparison.OrdinalIgnoreCase)
                && asset.Name.EndsWith("-x64.zip", StringComparison.OrdinalIgnoreCase),
            cancellationToken);

    private async Task<DirectDownloadPackage?> SafeGetGitHubDirectPackageAsync(
        string repository,
        Func<GitHubReleaseAsset, bool> assetPredicate,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _apiHttpClient.GetAsync($"https://api.github.com/repos/{repository}/releases/latest", cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var release = await JsonSerializer.DeserializeAsync<GitHubRelease>(stream, JsonOptions, cancellationToken);
            var version = release?.TagName?.Trim().TrimStart('v', 'V') ?? string.Empty;
            if (string.IsNullOrWhiteSpace(version))
            {
                return null;
            }

            var releaseUrl = string.IsNullOrWhiteSpace(release?.HtmlUrl)
                ? $"https://github.com/{repository}/releases/latest"
                : release.HtmlUrl;
            var expectedPrefix = $"https://github.com/{repository}/releases/download/";
            var asset = release?.Assets?.FirstOrDefault(assetPredicate);
            var digest = PackageIntegrityVerifier.NormalizeSha256Digest(asset?.Digest);
            var isAutomatic = asset is not null
                && !string.IsNullOrWhiteSpace(asset.BrowserDownloadUrl)
                && asset.BrowserDownloadUrl.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase)
                && digest is { Length: 64 };

            return new DirectDownloadPackage(
                version,
                asset?.Name ?? string.Empty,
                asset?.BrowserDownloadUrl ?? string.Empty,
                releaseUrl,
                digest,
                isAutomatic);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    private async Task<string> SafeGetLatestVshipVersionAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _apiHttpClient.GetAsync("https://codeberg.org/api/v1/repos/Line-fr/Vship/releases?limit=5", cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var releases = await JsonSerializer.DeserializeAsync<List<CodebergRelease>>(stream, JsonOptions, cancellationToken);
            var release = releases?.FirstOrDefault(static item => !item.Draft && !item.Prerelease && !string.IsNullOrWhiteSpace(item.TagName));
            return release?.TagName?.Trim().TrimStart('v', 'V') ?? string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return string.Empty;
        }
    }

    private async Task<PythonInstallerPackage?> SafeGetLatestPythonInstallerPackageAsync(CancellationToken cancellationToken)
    {
        try
        {
            var package = await GetLatestPythonInstallerPackageAsync(cancellationToken);
            _latestPythonInstallerPackage = package;
            return package;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AppDiagnosticsLog.Write(
                _paths,
                nameof(SetupBootstrapService),
                $"Failed to resolve the latest Python Windows installer. {ex.GetType().Name}: {ex.Message}",
                AppDiagnosticSeverity.Warning,
                exception: ex);
            return null;
        }
    }

    private async Task<PythonInstallerPackage> GetLatestPythonInstallerPackageAsync(CancellationToken cancellationToken)
    {
        using var releasesResponse = await _apiHttpClient.GetAsync(PythonReleasesApiUrl, cancellationToken);
        releasesResponse.EnsureSuccessStatusCode();
        await using var releasesStream = await releasesResponse.Content.ReadAsStreamAsync(cancellationToken);
        var releases = await JsonSerializer.DeserializeAsync<List<PythonReleaseResponse>>(
                releasesStream,
                JsonOptions,
                cancellationToken)
            ?? [];

        var candidates = releases
            .Where(static release => release.IsPublished && !release.PreRelease)
            .Select(release => new
            {
                Release = release,
                Version = Version.TryParse(ExtractVersionFromText(release.Name), out var version) ? version : null
            })
            .Where(static candidate => IsPythonReleaseEligible(
                candidate.Version,
                candidate.Release.IsPublished,
                candidate.Release.PreRelease, allowOtherStableMinor: false))
            .OrderByDescending(static candidate => candidate.Version)
            .ToArray();

        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var releaseId = ExtractTrailingResourceId(candidate.Release.ResourceUri);
            if (string.IsNullOrWhiteSpace(releaseId))
            {
                continue;
            }

            using var filesResponse = await _apiHttpClient.GetAsync(PythonReleaseFilesApiUrl + releaseId, cancellationToken);
            filesResponse.EnsureSuccessStatusCode();
            await using var filesStream = await filesResponse.Content.ReadAsStreamAsync(cancellationToken);
            var files = await JsonSerializer.DeserializeAsync<List<PythonReleaseFileResponse>>(
                    filesStream,
                    JsonOptions,
                    cancellationToken)
                ?? [];
            var installer = files.FirstOrDefault(static file => IsPythonInstallerFileEligible(
                file.Name,
                file.Url,
                file.Sha256Sum));
            if (installer is null || string.IsNullOrWhiteSpace(installer.Url))
            {
                continue;
            }

            return new PythonInstallerPackage(
                candidate.Version!,
                Path.GetFileName(new Uri(installer.Url).LocalPath),
                installer.Url,
                PackageIntegrityVerifier.NormalizeSha256Digest(installer.Sha256Sum) ?? string.Empty,
                string.IsNullOrWhiteSpace(candidate.Release.Slug)
                    ? "https://www.python.org/downloads/windows/"
                    : $"https://www.python.org/downloads/release/{candidate.Release.Slug}/");
        }

        throw new InvalidOperationException("Python.org did not return a supported Windows x64 installer.");
    }

    internal static bool IsPythonReleaseEligible(Version? version, bool isPublished, bool isPreRelease, bool allowOtherStableMinor = false)
        => version is not null
            && isPublished
            && !isPreRelease
            && (allowOtherStableMinor ? PythonRuntimeCompatibility.IsSupportedVersion(version) : PythonRuntimeCompatibility.IsTargetMinor(version));

    internal static bool IsPythonInstallerFileEligible(string name, string url, string? sha256)
        => name.Equals("Windows installer (64-bit)", StringComparison.OrdinalIgnoreCase)
            && url.EndsWith("-amd64.exe", StringComparison.OrdinalIgnoreCase)
            && PackageIntegrityVerifier.NormalizeSha256Digest(sha256) is not null;

    private static string ExtractTrailingResourceId(string? resourceUri)
    {
        if (string.IsNullOrWhiteSpace(resourceUri))
        {
            return string.Empty;
        }

        return Regex.Match(resourceUri, @"/(\d+)/?$").Groups[1].Value;
    }

    private async Task EnsurePipCliLauncherAsync(string pythonPath, CancellationToken cancellationToken)
    {
        var scriptsDirectory = Path.Combine(Path.GetDirectoryName(pythonPath) ?? string.Empty, "Scripts");
        var pipPath = Path.Combine(scriptsDirectory, "pip.exe");
        if (await IsCliCommandHealthyAsync(pipPath, ["--version"], cancellationToken))
        {
            return;
        }

        await RunProcessAsync(
            pythonPath,
            ["-m", "pip", "install", "--upgrade", "--force-reinstall", "--disable-pip-version-check", "--progress-bar", "off", "pip"],
            cancellationToken,
            timeoutMs: 600_000);
        if (!await IsCliCommandHealthyAsync(pipPath, ["--version"], cancellationToken))
        {
            throw new InvalidOperationException($"pip was installed for '{pythonPath}', but the pip command-line launcher is not usable.");
        }
    }

    private async Task EnsureVspipeCliLauncherAsync(string pythonPath, CancellationToken cancellationToken)
    {
        var scriptsDirectory = Path.Combine(Path.GetDirectoryName(pythonPath) ?? string.Empty, "Scripts");
        var vspipePath = Path.Combine(scriptsDirectory, "vspipe.exe");
        if (await IsCliCommandHealthyAsync(vspipePath, ["--version"], cancellationToken))
        {
            return;
        }

        await RunProcessAsync(
            pythonPath,
            ["-m", "pip", "install", "--upgrade", "--force-reinstall", "--no-deps", "--disable-pip-version-check", "--progress-bar", "off", "vapoursynth"],
            cancellationToken,
            timeoutMs: 600_000);
        await RunProcessAsync(
            pythonPath,
            ["-m", "vapoursynth", "config"],
            cancellationToken,
            timeoutMs: 120_000);
        if (!await IsCliCommandHealthyAsync(vspipePath, ["--version"], cancellationToken))
        {
            throw new InvalidOperationException($"VapourSynth was installed for '{pythonPath}', but the vspipe command-line launcher is not usable.");
        }
    }

    private async Task<bool> IsCliCommandHealthyAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
        {
            return false;
        }

        try
        {
            var result = await RunProcessAsync(executablePath, arguments, cancellationToken, timeoutMs: 30_000);
            return result.ExitCode == 0;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    private static ToolProbeResult GetToolResult(EnvironmentReadinessReport readiness, RegisteredToolKind kind)
    {
        return readiness.Tools.FirstOrDefault(result => result.Kind == kind)
            ?? new ToolProbeResult(kind, ReadinessState.Unknown, ToolDetectionSource.None, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
    }

    private static CapabilityReadiness GetCapabilityReadiness(EnvironmentReadinessReport readiness, EnvironmentCapabilityKind kind)
    {
        return readiness.Capabilities.FirstOrDefault(result => result.Kind == kind)
            ?? new CapabilityReadiness(kind, ReadinessState.Unknown, Array.Empty<CapabilityRequirementReadiness>());
    }

    private static ReadinessState ResolveCompositeState(params ToolProbeResult[] results)
    {
        var requirements = results
            .Select(result => new CapabilityRequirementReadiness(
                new CapabilityToolRequirement(result.Kind),
                [result]))
            .ToArray();

        return ReadinessStateResolver.ResolveFromRequirements(requirements);
    }

    private static string BuildToolDetail(ToolProbeResult result)
    {
        return result.State switch
        {
            ReadinessState.Ready when !string.IsNullOrWhiteSpace(result.DetectedVersion) =>
                $"{GetSourceLabel(result)} | {result.DetectedVersion}",
            ReadinessState.Ready => GetSourceLabel(result),
            ReadinessState.Partial or ReadinessState.Misconfigured when !string.IsNullOrWhiteSpace(result.FailureReason) => result.FailureReason,
            ReadinessState.Missing => "Missing",
            ReadinessState.Unknown when !string.IsNullOrWhiteSpace(result.FailureReason) => result.FailureReason,
            _ => "Not detected"
        };
    }

    private static string GetSourceLabel(ToolProbeResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.SourceLabel))
        {
            return result.SourceLabel;
        }

        return result.Source.ToString();
    }

    private static bool AreVersionsComparableAndDifferent(string installedVersion, string latestVersion)
    {
        var installed = ExtractComparableVersion(installedVersion);
        var latest = ExtractComparableVersion(latestVersion);
        return installed is not null && latest is not null && installed < latest;
    }

    internal static bool HasSetupDependencyVersionUpdate(
        SetupDependencyKind kind,
        string installedVersion,
        string latestVersion)
    {
        if (string.IsNullOrWhiteSpace(installedVersion) || string.IsNullOrWhiteSpace(latestVersion))
        {
            return false;
        }

        if (kind == SetupDependencyKind.FfmpegBundle && FfmpegReleasePolicy.ReadStableVersion(latestVersion) is { } stableTarget)
        {
            if (FfmpegReleasePolicy.ReadStableVersion(installedVersion) is not { } installedStable)
            {
                return true;
            }

            var installedParsed = ToolchainBaseline.ParseNormalizedVersion(installedStable);
            var targetParsed = ToolchainBaseline.ParseNormalizedVersion(stableTarget);
            return installedParsed is not null && targetParsed is not null && installedParsed < targetParsed;
        }
        if (kind == SetupDependencyKind.X265
            && !string.IsNullOrWhiteSpace(installedVersion)
            && ToolchainBaseline.RequiresX265Multilib(latestVersion)
            && !ToolchainBaseline.SupportsX265EightAndTenBit(installedVersion))
        {
            return true;
        }

        if (kind is SetupDependencyKind.X264 or SetupDependencyKind.X265 or SetupDependencyKind.SvtAv1
            && TryResolveEncoderVersionUpdate(installedVersion, latestVersion, out var encoderUpdateAvailable))
        {
            return encoderUpdateAvailable;
        }

        if (kind == SetupDependencyKind.FfmpegBundle
            && TryExtractFfmpegBuildDate(installedVersion, out var installedBuildDate)
            && TryExtractFfmpegBuildDate(latestVersion, out var latestBuildDate))
        {
            return installedBuildDate.Date < latestBuildDate.Date;
        }

        if (kind == SetupDependencyKind.Av1an
            && TryCompareAv1anVersion(installedVersion, latestVersion, out var av1anComparison))
        {
            return av1anComparison < 0;
        }

        if (kind == SetupDependencyKind.OpusExt
            && TryResolveOpusToolsVersionUpdate(installedVersion, latestVersion, out var opusUpdateAvailable))
        {
            return opusUpdateAvailable;
        }

        return AreVersionsComparableAndDifferent(installedVersion, latestVersion);
    }

    internal static bool IsInstalledVersionVerified(
        SetupDependencyKind kind,
        string installedVersion,
        string expectedVersion)
    {
        if (string.IsNullOrWhiteSpace(installedVersion)
            || string.IsNullOrWhiteSpace(expectedVersion)
            || installedVersion.Contains("probe failed", StringComparison.OrdinalIgnoreCase)
            || installedVersion.Contains("probe timed out", StringComparison.OrdinalIgnoreCase)
            || installedVersion.Contains("version string unavailable", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (kind == SetupDependencyKind.FfmpegBundle && FfmpegReleasePolicy.ReadStableVersion(expectedVersion) is { } stableTarget)
        {
            if (FfmpegReleasePolicy.ReadStableVersion(installedVersion) is not { } installedStable)
            {
                return false;
            }

            var installedParsed = ToolchainBaseline.ParseNormalizedVersion(installedStable);
            var targetParsed = ToolchainBaseline.ParseNormalizedVersion(stableTarget);
            return installedParsed is not null && targetParsed is not null && installedParsed >= targetParsed;
        }

        if (kind == SetupDependencyKind.X265
            && ToolchainBaseline.RequiresX265Multilib(expectedVersion)
            && !ToolchainBaseline.SupportsX265EightAndTenBit(installedVersion))
        {
            return false;
        }

        if (kind is SetupDependencyKind.X264 or SetupDependencyKind.X265 or SetupDependencyKind.SvtAv1
            && TryResolveEncoderVersionUpdate(installedVersion, expectedVersion, out var encoderUpdateAvailable))
        {
            return !encoderUpdateAvailable;
        }

        if (kind == SetupDependencyKind.FfmpegBundle
            && TryExtractFfmpegBuildDate(installedVersion, out var installedBuildDate)
            && TryExtractFfmpegBuildDate(expectedVersion, out var expectedBuildDate))
        {
            return installedBuildDate.Date >= expectedBuildDate.Date;
        }

        if (kind == SetupDependencyKind.Av1an
            && TryCompareAv1anVersion(installedVersion, expectedVersion, out var av1anComparison))
        {
            return av1anComparison >= 0;
        }

        if (kind == SetupDependencyKind.OpusExt
            && TryResolveOpusToolsVersionUpdate(installedVersion, expectedVersion, out var opusUpdateAvailable))
        {
            return !opusUpdateAvailable;
        }

        var installed = ExtractComparableVersion(installedVersion);
        var expected = ExtractComparableVersion(expectedVersion);
        return installed is not null && expected is not null && installed >= expected;
    }

    private static bool TryCompareAv1anVersion(string installedVersion, string targetVersion, out int comparison)
    {
        comparison = 0;
        var installed = ExtractComparableVersion(installedVersion);
        var target = ExtractComparableVersion(targetVersion);
        if (installed is null || target is null)
        {
            return false;
        }

        comparison = installed.CompareTo(target);
        if (comparison != 0)
        {
            return true;
        }

        var installedRevision = ExtractFlowEncodeRevision(installedVersion);
        var targetRevision = ExtractFlowEncodeRevision(targetVersion);
        if (installedRevision.HasValue || targetRevision.HasValue)
        {
            comparison = (installedRevision ?? 0).CompareTo(targetRevision ?? 0);
        }

        return true;
    }

    private static int? ExtractFlowEncodeRevision(string value)
    {
        var match = Regex.Match(value, @"-flowencode\.(\d+)\b", RegexOptions.IgnoreCase);
        return match.Success && int.TryParse(match.Groups[1].Value, out var revision) ? revision : null;
    }

    private static bool TryResolveOpusToolsVersionUpdate(
        string installedVersion,
        string latestVersion,
        out bool updateAvailable)
    {
        updateAvailable = false;
        if (string.IsNullOrWhiteSpace(installedVersion) || string.IsNullOrWhiteSpace(latestVersion))
        {
            return false;
        }

        var installedBase = ExtractComparableVersion(installedVersion);
        var latestBase = ExtractComparableVersion(latestVersion);
        if (installedBase is not null && latestBase is not null && installedBase != latestBase)
        {
            updateAvailable = installedBase < latestBase;
            return true;
        }

        var installedCommit = ExtractOpusToolsCommit(installedVersion);
        var latestCommit = ExtractOpusToolsCommit(latestVersion);
        var installedLibopus = ExtractLibopusVersion(installedVersion);
        var latestLibopus = ExtractLibopusVersion(latestVersion);

        if (installedCommit is not null && latestCommit is not null && RevisionsMatch(installedCommit, latestCommit))
        {
            if (installedLibopus is not null && latestLibopus is not null)
            {
                updateAvailable = installedLibopus < latestLibopus;
            }
            else
            {
                updateAvailable = false;
            }

            return true;
        }

        var installedAhead = ExtractGitDescribeDistance(installedVersion);
        var latestAhead = ExtractGitDescribeDistance(latestVersion);
        if (installedAhead.HasValue && latestAhead.HasValue && installedAhead.Value != latestAhead.Value)
        {
            updateAvailable = installedAhead.Value < latestAhead.Value;
            return true;
        }

        if (!installedAhead.HasValue && latestAhead is > 0)
        {
            updateAvailable = true;
            return true;
        }

        if (installedLibopus is not null && latestLibopus is not null && installedLibopus != latestLibopus)
        {
            updateAvailable = installedLibopus < latestLibopus;
            return true;
        }

        if (installedCommit is not null && latestCommit is not null)
        {
            updateAvailable = true;
            return true;
        }

        return false;
    }

    private static string? ExtractOpusToolsCommit(string value)
    {
        var gitDescribeMatch = Regex.Match(value, @"-g([a-f0-9]{7,40})\b", RegexOptions.IgnoreCase);
        return gitDescribeMatch.Success
            ? gitDescribeMatch.Groups[1].Value.ToLowerInvariant()
            : ExtractGitRevision(value);
    }

    private static int? ExtractGitDescribeDistance(string value)
    {
        var match = Regex.Match(value, @"\d+(?:\.\d+)+-(\d+)-g[a-f0-9]{7,40}\b", RegexOptions.IgnoreCase);
        return match.Success && int.TryParse(match.Groups[1].Value, out var distance) ? distance : null;
    }

    private static Version? ExtractLibopusVersion(string value)
    {
        var match = Regex.Match(value, @"\blibopus[\s-]+(\d+(?:\.\d+)+)", RegexOptions.IgnoreCase);
        return match.Success && Version.TryParse(match.Groups[1].Value, out var version) ? version : null;
    }

    private static bool TryResolveEncoderVersionUpdate(
        string installedVersion,
        string latestVersion,
        out bool updateAvailable)
    {
        updateAvailable = false;

        if (string.IsNullOrWhiteSpace(installedVersion) || string.IsNullOrWhiteSpace(latestVersion))
        {
            return false;
        }

        var installedRevision = ExtractGitRevision(installedVersion);
        var latestRevision = ExtractGitRevision(latestVersion);
        if (installedRevision is not null && latestRevision is not null)
        {
            if (RevisionsMatch(installedRevision, latestRevision))
            {
                updateAvailable = false;
                return true;
            }

            if (TryExtractReleaseDate(installedVersion, out var installedDate)
                && TryExtractReleaseDate(latestVersion, out var latestDate))
            {
                updateAvailable = installedDate.Date < latestDate.Date;
                return true;
            }

            updateAvailable = true;
            return true;
        }

        return false;
    }

    private static string? ExtractGitRevision(string value)
    {
        var matches = Regex.Matches(value, @"(?<![A-Za-z0-9])[a-f0-9]{7,40}(?![A-Za-z0-9])", RegexOptions.IgnoreCase);
        foreach (Match match in matches)
        {
            var revision = match.Value;
            if (!Regex.IsMatch(revision, "[a-f]", RegexOptions.IgnoreCase))
            {
                continue;
            }

            return revision.ToLowerInvariant();
        }

        return null;
    }

    private static bool RevisionsMatch(string left, string right)
    {
        var shortestLength = Math.Min(left.Length, right.Length);
        if (shortestLength < 7)
        {
            return false;
        }

        return left.AsSpan(0, shortestLength).SequenceEqual(right.AsSpan(0, shortestLength));
    }

    private static bool TryExtractReleaseDate(string value, out DateTime releaseDate)
    {
        return TryExtractFfmpegBuildDate(value, out releaseDate);
    }

    private static Version? ExtractComparableVersion(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        // Try semver-style extraction on the original string first (e.g. "4.1.0", "SVT-AV1 Encoder Lib v4.1.0").
        // This must happen before NormalizeVapourSynthVersion because that function collapses
        // "4.1.0" to "R4" (first standalone digit), losing minor/patch information.
        var versionMatch = Regex.Match(value, "(\\d+\\.\\d+(?:\\.\\d+)*)");
        if (versionMatch.Success && Version.TryParse(versionMatch.Value, out var parsedVersion))
        {
            return parsedVersion;
        }

        // Fall back to VapourSynth R-style versioning (e.g. "R70", "VapourSynth R70").
        var normalized = NormalizeVapourSynthVersion(value);
        var releaseMatch = Regex.Match(normalized, "R(\\d+)", RegexOptions.IgnoreCase);
        if (releaseMatch.Success && int.TryParse(releaseMatch.Groups[1].Value, out var releaseNumber))
        {
            return new Version(releaseNumber, 0);
        }

        return null;
    }

    private static string NormalizeVapourSynthVersion(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var releaseMatch = Regex.Match(value, "R(\\d+)", RegexOptions.IgnoreCase);
        if (releaseMatch.Success)
        {
            return $"R{releaseMatch.Groups[1].Value}";
        }

        var numericMatch = Regex.Match(value, "\\b(\\d+)\\b");
        if (numericMatch.Success)
        {
            return $"R{numericMatch.Groups[1].Value}";
        }

        return value.Trim();
    }

    private static bool TryExtractFfmpegBuildDate(string value, out DateTime buildDate)
    {
        buildDate = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var compactMatch = Regex.Match(value, "(?<!\\d)(20\\d{6})(?!\\d)");
        if (compactMatch.Success
            && DateTime.TryParseExact(
                compactMatch.Groups[1].Value,
                "yyyyMMdd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out buildDate))
        {
            return true;
        }

        var dashedMatch = Regex.Match(value, "(?<!\\d)(20\\d{2})[-/.](\\d{2})[-/.](\\d{2})(?!\\d)");
        if (!dashedMatch.Success)
        {
            return false;
        }

        var normalized = string.Concat(
            dashedMatch.Groups[1].Value,
            dashedMatch.Groups[2].Value,
            dashedMatch.Groups[3].Value);

        return DateTime.TryParseExact(
            normalized,
            "yyyyMMdd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out buildDate);
    }

    private static void ReportPackageDownloadProgress(
        IProgress<SetupInstallProgress>? progress,
        SetupDependencyKind kind,
        string packageName,
        PackageDownloadProgress download)
    {
        var downloadedMegabytes = download.BytesReceived / 1024d / 1024d;
        if (download.TotalBytes is not > 0)
        {
            ReportProgress(progress, kind, 35, $"Downloading {packageName}... {downloadedMegabytes:F1} MB");
            return;
        }

        var totalMegabytes = download.TotalBytes.Value / 1024d / 1024d;
        var ratio = Math.Clamp(download.BytesReceived / (double)download.TotalBytes.Value, 0, 1);
        var percent = 35 + (ratio * 55);
        ReportProgress(
            progress,
            kind,
            percent,
            $"Downloading {packageName}... {downloadedMegabytes:F1}/{totalMegabytes:F1} MB");
    }

    private static double MapPipProgress(string line, double finishPercent,
        bool useBaseline = true)
    {
        if (line.Contains("Collecting", StringComparison.OrdinalIgnoreCase))
        {
            return Math.Min(finishPercent, 24);
        }

        if (line.Contains("Downloading", StringComparison.OrdinalIgnoreCase) || line.Contains("Installing build dependencies", StringComparison.OrdinalIgnoreCase))
        {
            return Math.Min(finishPercent, 48);
        }

        if (line.Contains("Building wheel", StringComparison.OrdinalIgnoreCase) || line.Contains("Preparing metadata", StringComparison.OrdinalIgnoreCase))
        {
            return Math.Min(finishPercent, 64);
        }

        if (line.Contains("Installing collected packages", StringComparison.OrdinalIgnoreCase))
        {
            return Math.Min(finishPercent, 78);
        }

        if (line.Contains("Successfully installed", StringComparison.OrdinalIgnoreCase))
        {
            return Math.Min(finishPercent, 95);
        }

        return Math.Min(finishPercent, 18);
    }

    private static void ReportProgress(
        IProgress<SetupInstallProgress>? progress,
        SetupDependencyKind kind,
        double percent,
        string statusText,
        bool isIndeterminate = false)
    {
        progress?.Report(new SetupInstallProgress(kind, Math.Clamp(percent, 0, 100), statusText, isIndeterminate));
    }

    private static string GetValueOrEmpty(IReadOnlyDictionary<string, string> dictionary, string key)
    {
        return dictionary.TryGetValue(key, out var value) ? value : string.Empty;
    }

    private static IEnumerable<string> EnumeratePathRoots()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pathVariables = new[]
        {
            Environment.GetEnvironmentVariable("PATH"),
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User),
            Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine)
        };

        foreach (var pathVariable in pathVariables)
        {
            if (string.IsNullOrWhiteSpace(pathVariable))
            {
                continue;
            }

            foreach (var root in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (seen.Add(root) && Directory.Exists(root))
                {
                    yield return root;
                }
            }
        }
    }

    private async Task<string> RunProcessOutputAllowNonZeroAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken,
        int timeoutMs)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(fileName) ?? AppContext.BaseDirectory
            }
        };

        foreach (var argument in arguments)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        var outputLines = new ConcurrentQueue<string>();
        var errorLines = new ConcurrentQueue<string>();
        cancellationToken.ThrowIfCancellationRequested();
        process.Start();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeoutMs);
        using var registration = timeoutCts.Token.Register(() =>
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(true);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to terminate probe process after cancellation. {ex}");
            }
        });

        var stdoutTask = PumpReaderAsync(process.StandardOutput, outputLines, null, timeoutCts.Token);
        var stderrTask = PumpReaderAsync(process.StandardError, errorLines, null, timeoutCts.Token);

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"Command timed out: {fileName}");
        }

        await Task.WhenAll(stdoutTask, stderrTask);
        return string.Join(
            Environment.NewLine,
            new[] { string.Join(Environment.NewLine, outputLines), string.Join(Environment.NewLine, errorLines) }
                .Where(static part => !string.IsNullOrWhiteSpace(part)));
    }

    private async Task<ProcessExecutionResult> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken,
        int timeoutMs,
        Action<string>? onOutput = null,
        Action<string>? onError = null)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(fileName) ?? AppContext.BaseDirectory
            }
        };

        foreach (var argument in arguments)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }

        VapourSynthRuntimePathResolver.EnrichProcessPath(process.StartInfo);

        var outputLines = new ConcurrentQueue<string>();
        var errorLines = new ConcurrentQueue<string>();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeoutMs);
        using var registration = timeoutCts.Token.Register(() =>
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(true);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to terminate setup bootstrap process after cancellation. {ex}");
            }
        });

        process.Start();

        var stdoutTask = PumpReaderAsync(process.StandardOutput, outputLines, onOutput, timeoutCts.Token);
        var stderrTask = PumpReaderAsync(process.StandardError, errorLines, onError, timeoutCts.Token);

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"Command timed out: {fileName}");
        }

        await Task.WhenAll(stdoutTask, stderrTask);

        if (process.ExitCode != 0)
        {
            var combinedOutput = new[]
            {
                string.Join(Environment.NewLine, outputLines),
                string.Join(Environment.NewLine, errorLines)
            };

            throw new InvalidOperationException(string.IsNullOrWhiteSpace(string.Join(Environment.NewLine, outputLines))
                && string.IsNullOrWhiteSpace(string.Join(Environment.NewLine, errorLines))
                ? $"Command failed with exit code {process.ExitCode}: {fileName}"
                : string.Join(Environment.NewLine, combinedOutput.Where(static part => !string.IsNullOrWhiteSpace(part))));
        }

        return new ProcessExecutionResult(
            process.ExitCode,
            string.Join(Environment.NewLine, outputLines),
            string.Join(Environment.NewLine, errorLines));
    }

    private static async Task PumpReaderAsync(
        StreamReader reader,
        ConcurrentQueue<string> sink,
        Action<string>? callback,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                break;
            }

            sink.Enqueue(line);
            callback?.Invoke(line);
        }
    }

    private static string FirstMeaningfulLine(string output)
    {
        return SplitLines(output).FirstOrDefault(static line => !string.IsNullOrWhiteSpace(line)) ?? string.Empty;
    }

    private static List<string> SplitLines(string output)
    {
        return output
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
    }

    private sealed record PythonInstallation(Version Version, string ExecutablePath, bool Is64Bit, bool HasVapourSynth = false)
    {
        public string VersionText => $"{Version} {(Is64Bit ? "x64" : "x86")}";
    }

    private sealed record SetupStatusLocalContext(
        PythonInstallation? TargetPython,
        PythonInstallation? HighestPython,
        bool CompatiblePythonReady,
        string AwsmfuncVersion,
        SetupDependencyStatus DeeStatus);

    private sealed record PythonUninstallEntry(
        string DisplayName,
        Version Version,
        string UninstallString,
        string? QuietUninstallString,
        string? InstallLocation);

    private sealed record SilentCommand(string FileName, IReadOnlyList<string> Arguments);

    private sealed record ProcessExecutionResult(int ExitCode, string Output, string Error)
    {
        public string CombinedOutput => string.Join(Environment.NewLine, new[] { Output, Error }.Where(static part => !string.IsNullOrWhiteSpace(part)));
    }

    private sealed record PyPiPackageResponse(PyPiPackageInfo? Info);

    private sealed record PyPiPackageInfo(string? Version);

    private sealed record PythonInstallerPackage(
        Version Version,
        string FileName,
        string DownloadUrl,
        string Sha256,
        string ReleaseUrl);

    private sealed record PythonReleaseResponse(
        string Name,
        string Slug,
        [property: JsonPropertyName("is_published")] bool IsPublished,
        [property: JsonPropertyName("pre_release")] bool PreRelease,
        [property: JsonPropertyName("resource_uri")] string ResourceUri);

    private sealed record PythonReleaseFileResponse(
        string Name,
        string Url,
        [property: JsonPropertyName("sha256_sum")] string? Sha256Sum);

    private sealed record DirectDownloadPackage(
        string Version,
        string AssetName,
        string DownloadUrl,
        string ReleaseUrl,
        string? Sha256,
        bool IsAutomatic);

    private sealed record CodebergRelease(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("draft")] bool Draft,
        [property: JsonPropertyName("prerelease")] bool Prerelease);
}
