using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;

namespace FlowEncode.ViewModels;

public sealed class SetupGuideViewModel : ObservableObject, ISetupDependencyModuleViewModel, IDisposable
{
    private readonly ISetupGuideHost _host;
    private readonly ISetupBootstrapService _setupBootstrapService;
    private readonly ISetupGuideCacheService _setupGuideCacheService;
    private readonly IToolRegistryService _toolRegistryService;
    private readonly LocalAppPaths _appPaths;
    private readonly SetupDependencyInstallCoordinator _installCoordinator = new();
    private readonly Dictionary<SetupDependencyKind, SetupGuideDependencyItemViewModel> _installingDependencies = [];
    private readonly HashSet<SetupDependencyKind> _checkingUpdateDependencies = [];
    private readonly SemaphoreSlim _dependencyRefreshGate = new(1, 1);

    private SetupDependencyStatusReport? _setupGuideStatusReport;
    private bool _isSetupGuideOpen;
    private int _selectedSetupGuideCardIndex;
    private bool _isSetupGuideInstallRunning;
    private bool _isRefreshingSetupGuide;
    private bool _isCheckingSetupDependencyUpdates;
    private DateTimeOffset? _setupGuideLocalCheckedAt;
    private DateTimeOffset? _setupGuideRemoteCheckedAt;

    public SetupGuideViewModel(
        ISetupGuideHost host,
        ISetupBootstrapService setupBootstrapService,
        ISetupGuideCacheService setupGuideCacheService,
        IToolRegistryService toolRegistryService,
        LocalAppPaths appPaths)
    {
        _host = host;
        _setupBootstrapService = setupBootstrapService;
        _setupGuideCacheService = setupGuideCacheService;
        _toolRegistryService = toolRegistryService;
        _appPaths = appPaths;
    }

    public AppText Texts => _host.Texts;

    public ObservableCollection<SetupGuideCardViewModel> SetupGuideCards { get; } = [];

    public bool IsSetupGuideOpen
    {
        get => _isSetupGuideOpen;
        private set
        {
            if (SetProperty(ref _isSetupGuideOpen, value))
            {
                OnPropertyChanged(nameof(SetupGuideVisibility));
                RaiseSetupGuideNavigationPropertyChanges();
            }
        }
    }

    public int SelectedSetupGuideCardIndex
    {
        get => _selectedSetupGuideCardIndex;
        set
        {
            var normalized = SetupGuideCards.Count == 0
                ? 0
                : Math.Clamp(value, 0, SetupGuideCards.Count - 1);

            if (SetProperty(ref _selectedSetupGuideCardIndex, normalized))
            {
                RaiseSetupGuideNavigationPropertyChanges();
            }
        }
    }

    public bool CanMoveSetupGuidePrevious => SelectedSetupGuideCardIndex > 0;

    public bool CanMoveSetupGuideNext => SelectedSetupGuideCardIndex < SetupGuideCards.Count - 1;

    public bool IsOnLastSetupGuideCard => SetupGuideCards.Count == 0 || SelectedSetupGuideCardIndex >= SetupGuideCards.Count - 1;

    public bool CanAdvanceOrDismissSetupGuide => IsSetupGuideOpen;

    public string SetupGuideForwardButtonText => IsOnLastSetupGuideCard
        ? Texts.SetupGuideCloseButton
        : Texts.SetupGuideNextButton;

    public string SetupGuidePositionText => SetupGuideCards.Count == 0
        ? string.Empty
        : $"{SelectedSetupGuideCardIndex + 1} / {SetupGuideCards.Count}";

    public Microsoft.UI.Xaml.Visibility SetupGuidePositionVisibility => SetupGuideCards.Count == 0
        ? Microsoft.UI.Xaml.Visibility.Collapsed
        : Microsoft.UI.Xaml.Visibility.Visible;

    public Microsoft.UI.Xaml.Visibility SetupGuideVisibility => IsSetupGuideOpen ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public string SetupGuideSummary
    {
        get
        {
            if (SetupGuideCards.Count == 0)
            {
                return Texts.EnvironmentStatePreparing;
            }

            var items = SetupGuideCards.SelectMany(static card => card.Items).ToList();
            var readyCount = items.Count(static item => item.State == ReadinessState.Ready);
            var avsItem = items.FirstOrDefault(static item => item.Kind == SetupDependencyKind.Avs2PipeMod);
            var avsNote = avsItem?.State == ReadinessState.Ready
                ? Texts.Pick("已检测到 Avs2PipeMod，可处理 .avs 输入。", "Avs2PipeMod is available for .avs input.")
                : Texts.Pick("如需 .avs 输入，请额外准备 Avs2PipeMod。", "If you need .avs input, prepare Avs2PipeMod separately.");

            return Texts.Pick(
                $"先准备 Python 3.13+ x64（推荐 3.14）和 VapourSynth，再安装 JET、awsmfunc 和配套插件。当前已就绪 {readyCount}/{items.Count} 项。{avsNote}",
                $"Set up Python 3.13+ x64 (3.14 recommended) and VapourSynth first, then install JET, awsmfunc, and companion plugins. {readyCount}/{items.Count} items are ready. {avsNote}");
        }
    }

    public string DependencyCheckSummary => _setupGuideRemoteCheckedAt.HasValue
        ? $"{GetSetupGuideLocalCheckedAtText()} · {Texts.SetupGuideRemoteCheckedAtLabel(_setupGuideRemoteCheckedAt.Value)}"
        : GetSetupGuideLocalCheckedAtText();

    public bool IsRefreshingSetupGuide => _isRefreshingSetupGuide;

    public bool IsCheckingSetupDependencyUpdates => _isCheckingSetupDependencyUpdates;

    public Microsoft.UI.Xaml.Visibility SetupGuideActionProgressVisibility => _isRefreshingSetupGuide || _isCheckingSetupDependencyUpdates
        ? Microsoft.UI.Xaml.Visibility.Visible
        : Microsoft.UI.Xaml.Visibility.Collapsed;

    public string SetupGuideRefreshActionText => _isRefreshingSetupGuide
        ? Texts.SetupGuideRefreshingButton
        : Texts.SetupGuideRefreshButton;

    public string SetupGuideUpdateCheckActionText => _isCheckingSetupDependencyUpdates
        ? Texts.CheckingUpdatesButton
        : Texts.SetupGuideCheckUpdatesButton;

    public bool CanExecuteSetupGuideRefreshAction => CanExecuteSetupGuideAction;

    public bool CanExecuteSetupGuideUpdateCheckAction => CanExecuteSetupGuideAction;

    private bool CanExecuteSetupGuideAction => !IsSetupGuideInstallRunning
        && !_isRefreshingSetupGuide
        && !_isCheckingSetupDependencyUpdates
        && _checkingUpdateDependencies.Count == 0;

    internal bool IsSetupGuideInstallRunning => _isSetupGuideInstallRunning || _installingDependencies.Count > 0;

    internal string AppRootPath => _appPaths.RootPath;

    internal string EncodersRootPath => _appPaths.ToolsetRootPath;

    internal string ToolsRootPath => _appPaths.ToolsRootPath;

    internal string SettingsRootPath => _appPaths.SettingsRootPath;

    internal string TemplatesRootPath => _appPaths.WorkspaceTemplatesRootPath;

    internal string LocalizationRootPath => _appPaths.LocalizationRootPath;

    internal string DownloadsRootPath => _appPaths.DownloadsRootPath;

    internal void OpenSetupGuide()
    {
        IsSetupGuideOpen = true;
    }

    public Task OpenAsync()
    {
        return OpenSetupGuideAsync();
    }

    internal async Task OpenSetupGuideAsync()
    {
        if (SetupGuideCards.Count > 0 && _setupGuideStatusReport is not null)
        {
            IsSetupGuideOpen = true;
            return;
        }

        if (SetupGuideCards.Count == 0 && _setupGuideStatusReport is not null)
        {
            RefreshSetupGuideCards();
            RaiseSetupGuideStatePropertyChanges();
            IsSetupGuideOpen = true;
            return;
        }

        if (TryRestoreSetupGuideSnapshot())
        {
            IsSetupGuideOpen = true;
            return;
        }

        await RefreshSetupGuideAsync(openWhenFinished: true);
    }

    internal async Task EnsureSetupGuideCardsAsync()
    {
        if (SetupGuideCards.Count > 0 && _setupGuideStatusReport is not null)
        {
            return;
        }

        if (SetupGuideCards.Count == 0 && _setupGuideStatusReport is not null)
        {
            RefreshSetupGuideCards();
            RaiseSetupGuideStatePropertyChanges();
            return;
        }

        if (TryRestoreSetupGuideSnapshot())
        {
            return;
        }

        if (_host.EnvironmentReadinessReport is null)
        {
            await _host.RefreshAsync(includeUpdates: false);
        }

        if (_host.EnvironmentReadinessReport is not null)
        {
            await RefreshSetupGuideStatusAsync(
                includeRemoteMetadata: false,
                statusOverride: null,
                openWhenFinished: false,
                forceEnvironmentScan: false,
                preferCachedSnapshot: false);
        }
    }

    public Task EnsureCardsAsync()
    {
        return EnsureSetupGuideCardsAsync();
    }

    public void MoveSetupGuidePrevious()
    {
        if (CanMoveSetupGuidePrevious)
        {
            SelectedSetupGuideCardIndex--;
        }
    }

    public void MoveSetupGuideNext()
    {
        if (CanMoveSetupGuideNext)
        {
            SelectedSetupGuideCardIndex++;
        }
    }

    public string? AdvanceOrDismissSetupGuide()
    {
        if (CanMoveSetupGuideNext)
        {
            MoveSetupGuideNext();
            return null;
        }

        return DismissSetupGuide();
    }

    public string? DismissSetupGuide()
    {
        IsSetupGuideOpen = false;

        if (_host.HasCompletedSetupGuide)
        {
            return null;
        }

        _host.HasCompletedSetupGuide = true;
        return _host.SaveSettings(updateStatusText: false);
    }

    public Task RefreshSetupGuideAsync()
    {
        return RefreshSetupGuideAsync(openWhenFinished: false);
    }

    internal async Task RefreshSetupGuideAsync(bool openWhenFinished)
    {
        await RefreshSetupGuideStatusAsync(
            includeRemoteMetadata: false,
            statusOverride: Texts.SetupGuideLocalRefreshCompletedStatus,
            openWhenFinished: openWhenFinished,
            forceEnvironmentScan: true,
            preferCachedSnapshot: false);
    }

    public async Task CheckSetupDependencyUpdatesAsync(bool openWhenFinished = false)
    {
        await RefreshSetupGuideStatusAsync(
            includeRemoteMetadata: true,
            statusOverride: null,
            openWhenFinished: openWhenFinished,
            forceEnvironmentScan: false,
            preferCachedSnapshot: true);
    }

    public async Task CheckSingleDependencyUpdateAsync(SetupDependencyKind kind)
    {
        if (IsSetupGuideInstallRunning
            || _isRefreshingSetupGuide
            || _isCheckingSetupDependencyUpdates
            || !_checkingUpdateDependencies.Add(kind))
        {
            return;
        }

        var item = FindSetupGuideDependency(kind);
        item?.BeginUpdateCheck();
        RaiseSetupGuideStatePropertyChanges();

        try
        {
            if (_host.EnvironmentReadinessReport is null)
            {
                await _host.RefreshAsync(includeUpdates: false);
            }

            if (_host.EnvironmentReadinessReport is null)
            {
                return;
            }

            var readinessAtStart = _host.EnvironmentReadinessReport;
            var checkedReport = await _setupBootstrapService.CheckDependencyUpdateAsync(
                kind,
                readinessAtStart,
                _setupGuideStatusReport);
            var environmentChanged = !ReferenceEquals(_host.EnvironmentReadinessReport, readinessAtStart);
            var mergedReport = MergeSingleDependencyStatus(
                _setupGuideStatusReport,
                checkedReport,
                kind,
                environmentChanged,
                out var applied);
            if (!applied || mergedReport is null)
            {
                return;
            }

            _setupGuideStatusReport = mergedReport;
            _setupGuideRemoteCheckedAt = _setupGuideStatusReport.CheckedAt;
            PersistSetupGuideSnapshot();

            var updated = _setupGuideStatusReport.Dependencies.FirstOrDefault(status => status.Kind == kind);
            var title = GetSetupDependencyTitle(kind);
            if (updated is not null && HasSetupDependencyUpdate(kind, updated) && !string.IsNullOrWhiteSpace(updated.LatestVersion))
            {
                _host.StatusText = Texts.Pick(
                    $"检测到 {title} 新版本 {FormatShortVersion(updated.LatestVersion)}，点击「更新」即可升级。",
                    $"Update available for {title} ({FormatShortVersion(updated.LatestVersion)}). Click Update to upgrade.");
            }
            else if (updated is not null && !string.IsNullOrWhiteSpace(updated.LatestVersion))
            {
                _host.StatusText = Texts.Pick(
                    $"{title} 已是最新版本（{FormatShortVersion(updated.LatestVersion)}）。",
                    $"{title} is already up to date ({FormatShortVersion(updated.LatestVersion)}).");
            }
            else
            {
                _host.StatusText = Texts.Pick(
                    $"未能获取 {title} 的最新版本信息，请检查网络后重试。",
                    $"Could not retrieve the latest version for {title}. Check your network and try again.");
            }
        }
        catch (Exception ex)
        {
            _host.StatusText = Texts.UpdatesCheckFailedStatus(ex.Message);
        }
        finally
        {
            _checkingUpdateDependencies.Remove(kind);
            item?.FinishUpdateCheck();
            RefreshSetupGuideCards();
            _host.NotifyEnvironmentReadinessChanged();
            RaiseSetupGuideStatePropertyChanges();
        }
    }

    internal static SetupDependencyStatusReport? MergeSingleDependencyStatus(
        SetupDependencyStatusReport? currentReport,
        SetupDependencyStatusReport checkedReport,
        SetupDependencyKind kind,
        bool environmentChanged,
        out bool applied)
    {
        applied = false;
        if (currentReport is null)
        {
            if (environmentChanged)
            {
                return null;
            }

            applied = true;
            return checkedReport;
        }

        var updated = checkedReport.Dependencies.FirstOrDefault(status => status.Kind == kind);
        if (updated is null)
        {
            return currentReport;
        }

        var replaced = false;
        var merged = new List<SetupDependencyStatus>(currentReport.Dependencies.Count);
        foreach (var existing in currentReport.Dependencies)
        {
            if (existing.Kind != kind)
            {
                merged.Add(existing);
                continue;
            }

            replaced = true;
            if (!environmentChanged)
            {
                merged.Add(updated);
                applied = true;
            }
            else if (existing.State == updated.State
                && string.Equals(existing.InstalledVersion, updated.InstalledVersion, StringComparison.Ordinal)
                && string.Equals(existing.ExecutablePath, updated.ExecutablePath, StringComparison.OrdinalIgnoreCase))
            {
                var isPythonPrerequisiteGated = kind is SetupDependencyKind.VapourSynth
                    or SetupDependencyKind.Awsmfunc
                    or SetupDependencyKind.Vsjetpack
                    or SetupDependencyKind.VapourSynthUtilityPlugins;
                merged.Add(existing with
                {
                    LatestVersion = updated.LatestVersion,
                    UpdateAvailable = updated.UpdateAvailable,
                    ReleaseUrl = updated.ReleaseUrl,
                    IsInstallEnabled = isPythonPrerequisiteGated ? existing.IsInstallEnabled : updated.IsInstallEnabled
                });
                applied = true;
            }
            else
            {
                merged.Add(existing);
            }
        }

        if (!replaced && !environmentChanged)
        {
            merged.Add(updated);
            applied = true;
        }

        if (!applied)
        {
            return currentReport;
        }

        var checkedAt = checkedReport.CheckedAt >= currentReport.CheckedAt
            ? checkedReport.CheckedAt
            : currentReport.CheckedAt;
        return new SetupDependencyStatusReport(checkedAt, merged);
    }

    public async Task<string?> InstallSetupDependencyAsync(SetupDependencyKind kind)
    {
        return await InstallSetupDependencyCoreAsync(kind, externalProgress: null, CancellationToken.None);
    }

    internal async Task<string?> InstallVsScopeAsync(
        Action<SetupInstallProgress>? onProgress,
        CancellationToken cancellationToken)
    {
        if (FindSetupGuideDependency(SetupDependencyKind.VsScope) is null)
        {
            await EnsureSetupGuideCardsAsync();
        }

        return await InstallSetupDependencyCoreAsync(
            SetupDependencyKind.VsScope,
            externalProgress: onProgress,
            cancellationToken);
    }

    private async Task<string?> InstallSetupDependencyCoreAsync(
        SetupDependencyKind kind,
        Action<SetupInstallProgress>? externalProgress,
        CancellationToken cancellationToken)
    {
        var item = FindSetupGuideDependency(kind);
        if (item is null)
        {
            return Texts.Pick("未找到对应的依赖项。", "Dependency item was not found.");
        }

        if (_isSetupGuideInstallRunning || _installingDependencies.ContainsKey(kind))
        {
            return Texts.InstallAlreadyRunning;
        }

        if (kind != SetupDependencyKind.Python312 && HasManualPinnedSetupDependency(kind) && !RequiresSetupDependencyManualImport(kind))
        {
            return Texts.ManualToolPinnedUpdateBlocked(GetSetupDependencyTitle(kind));
        }

        var status = ResolveSetupStatus(kind);
        if (!status.IsInstallSupported || !status.IsInstallEnabled)
        {
            return Texts.Pick("请先安装此依赖所需的前置组件。", "Install the required prerequisites first.");
        }

        return await RunDependencyInstallAsync(
            item,
            (progress, ct) => _setupBootstrapService.InstallAsync(kind, progress, ct),
            externalProgress: externalProgress,
            cancellationToken: cancellationToken);
    }

    public async Task<string?> ChangeVapourSynthPluginAsync(string packageName, VapourSynthPluginAction action)
    {
        const SetupDependencyKind kind = SetupDependencyKind.VapourSynthUtilityPlugins;
        var name = VapourSynthPluginNames.Normalize(packageName);
        if (name is null)
            return Texts.OtherPluginsInvalidName;
        if (VapourSynthPluginNames.IsManagedSeparately(name))
            return Texts.OtherPluginsManagedSeparately(name);
        if (_isSetupGuideInstallRunning || _installingDependencies.ContainsKey(kind))
            return Texts.InstallAlreadyRunning;

        var item = FindSetupGuideDependency(kind);
        if (action != VapourSynthPluginAction.Install &&
            item?.OtherPlugins.Any(plugin => plugin.Name == name && plugin.IsInstalled) != true)
        {
            return action == VapourSynthPluginAction.Update
                ? Texts.OtherPluginsUnavailableForUpdate
                : Texts.OtherPluginsUnavailableForUninstall;
        }

        if (item is null || (action != VapourSynthPluginAction.Uninstall && !item.CanInstallOtherPlugins))
            return Texts.OtherPluginsNeedsRuntime;

        return await RunDependencyInstallAsync(item, (progress, cancellationToken) => action switch
        {
            VapourSynthPluginAction.Update => _setupBootstrapService.UpdateVapourSynthPluginAsync(name, item.ExecutablePath, progress, cancellationToken),
            VapourSynthPluginAction.Uninstall => _setupBootstrapService.UninstallVapourSynthPluginAsync(name, item.ExecutablePath, progress, cancellationToken),
            _ => _setupBootstrapService.InstallVapourSynthPluginAsync(name, item.ExecutablePath, progress, cancellationToken)
        });
    }

    internal async Task<string?> DownloadDeewComponentsAsync()
    {
        var item = FindSetupGuideDependency(SetupDependencyKind.Deew);
        if (_isSetupGuideInstallRunning || _installingDependencies.ContainsKey(SetupDependencyKind.Deew))
            return Texts.InstallAlreadyRunning;
        if (item is null || !item.DeewComponentsDownloadEnabled)
            return Texts.DeewComponentsDownloadUnavailable;

        return await RunDependencyInstallAsync(item, (progress, cancellationToken) =>
            _setupBootstrapService.DownloadDeewComponentsAsync(item.ExecutablePath, progress, cancellationToken),
            Texts.DeewComponentDownloading);
    }

    private async Task<string?> RunDependencyInstallAsync(SetupGuideDependencyItemViewModel item,
        Func<IProgress<SetupInstallProgress>, CancellationToken, Task> install,
        Func<string, string>? progressText = null,
        Action<SetupInstallProgress>? externalProgress = null,
        CancellationToken cancellationToken = default)
    {
        var kind = item.Kind;
        _installingDependencies.Add(kind, item);
        item.BeginOperation();
        RaiseSetupGuideStatePropertyChanges();
        string? errorMessage = null;
        OperationCanceledException? canceled = null;

        try
        {
            var progress = new Progress<SetupInstallProgress>(update =>
            {
                var mapped = progressText is null
                    ? update
                    : update with { StatusText = progressText(update.StatusText) };
                item.ReportProgress(mapped);
                externalProgress?.Invoke(mapped);
            });
            await _installCoordinator.RunAsync(
                kind,
                ct => install(progress, ct),
                () =>
                {
                    var waiting = new SetupInstallProgress(kind, 0,
                        Texts.Pick("等待安装空位或前置组件完成...", "Waiting for an install slot or prerequisites..."), true);
                    item.ReportProgress(waiting);
                    externalProgress?.Invoke(waiting);
                },
                cancellationToken);
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            canceled = ex;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
        }
        finally
        {
            try
            {
                // Serialize scans, but let other downloads and installs keep running.
                await _dependencyRefreshGate.WaitAsync();
                try
                {
                    _host.InvalidateToolProbeCache();
                    await _host.RefreshAsync(includeUpdates: false);
                    await RefreshSetupGuideStatusAsync(
                        includeRemoteMetadata: false,
                        statusOverride: null,
                        openWhenFinished: false,
                        forceEnvironmentScan: false,
                        preferCachedSnapshot: false,
                        allowDuringInstall: true);
                }
                finally
                {
                    _dependencyRefreshGate.Release();
                }
            }
            catch (Exception ex)
            {
                errorMessage ??= ex.Message;
            }
            finally
            {
                _installingDependencies.Remove(kind);
                item.FinishOperation();
                RefreshSetupGuideCards();
                RaiseSetupGuideStatePropertyChanges();
            }
        }

        if (canceled is not null)
        {
            throw canceled;
        }

        return errorMessage;
    }

    public bool RequiresSetupDependencyManualImport(SetupDependencyKind kind)
    {
        if (kind is SetupDependencyKind.Deew or SetupDependencyKind.Avs2PipeMod or SetupDependencyKind.OpusExt)
        {
            return false;
        }

        return ManualToolPackage.Find(kind) is not null || kind == SetupDependencyKind.VshipPlugin;
    }

    public bool CanManuallySelectSetupDependency(SetupDependencyKind kind)
    {
        return GetManualPathKeys(kind).Count > 0;
    }

    public bool HasManualPinnedSetupDependency(SetupDependencyKind kind)
    {
        return GetManualPathKeys(kind).Any(key => _host.ManualToolPaths.ContainsKey(key))
            || (kind == SetupDependencyKind.VsScope && !string.IsNullOrWhiteSpace(_host.VsScopeExecutablePath));
    }

    public string GetSetupDependencyDisplayName(SetupDependencyKind kind)
    {
        return GetSetupDependencyTitle(kind);
    }

    public string GetSetupDependencyCurrentPath(SetupDependencyKind kind)
    {
        var item = FindSetupGuideDependency(kind);
        if (!string.IsNullOrWhiteSpace(item?.ExecutablePath))
        {
            return item.ExecutablePath;
        }

        var manualPath = GetManualPathKeys(kind)
            .Select(key => _host.ManualToolPaths.TryGetValue(key, out var path) ? path : null)
            .FirstOrDefault(path => !string.IsNullOrWhiteSpace(path));
        if (!string.IsNullOrWhiteSpace(manualPath))
        {
            return manualPath;
        }

        if (kind == SetupDependencyKind.VsScope && !string.IsNullOrWhiteSpace(_host.VsScopeExecutablePath))
        {
            return _host.VsScopeExecutablePath;
        }

        return kind switch
        {
            SetupDependencyKind.FfmpegBundle => _appPaths.ToolsRootPath,
            SetupDependencyKind.Awsmfunc or SetupDependencyKind.Vsjetpack or SetupDependencyKind.VapourSynthUtilityPlugins => _appPaths.WorkspaceRootPath,
            _ => _appPaths.ToolsRootPath
        };
    }

    public async Task<string?> PinSetupDependencyBinaryAsync(SetupDependencyKind kind, string sourcePath)
    {
        if (IsSetupGuideInstallRunning)
        {
            return Texts.InstallAlreadyRunning;
        }

        var selectedCardIndex = SelectedSetupGuideCardIndex;
        if (!CanManuallySelectSetupDependency(kind))
        {
            return Texts.ManualToolSelectUnsupported;
        }

        if (string.IsNullOrWhiteSpace(sourcePath)
            || !File.Exists(sourcePath)
            || !string.Equals(Path.GetExtension(sourcePath), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            return Texts.ManualToolInvalidSelection;
        }

        var normalizedPath = Path.GetFullPath(sourcePath);
        var manualEntries = BuildManualPathEntries(kind, normalizedPath);
        if (manualEntries.Count == 0)
        {
            return Texts.ManualToolInvalidSelection;
        }

        var updatedPaths = new Dictionary<string, string>(_host.ManualToolPaths, StringComparer.OrdinalIgnoreCase);
        foreach (var key in GetManualPathKeys(kind))
        {
            updatedPaths.Remove(key);
        }

        foreach (var entry in manualEntries)
        {
            updatedPaths[entry.Key] = entry.Value;
        }

        _host.ManualToolPaths = updatedPaths;
        if (kind == SetupDependencyKind.VsScope)
        {
            _host.VsScopeExecutablePath = string.Empty;
        }

        var saveError = _host.SaveSettings(updateStatusText: false);
        if (!string.IsNullOrWhiteSpace(saveError))
        {
            return saveError;
        }

        var title = GetSetupDependencyTitle(kind);
        _host.InvalidateToolProbeCache();
        await _host.RefreshAsync(Texts.ManualToolPinnedStatus(title), includeUpdates: false);
        await RefreshSetupGuideAfterDependencyMutationAsync();
        RestoreSetupGuideCardSelection(selectedCardIndex);
        return null;
    }

    public async Task<string?> ClearManualPinnedSetupDependencyAsync(SetupDependencyKind kind, bool refreshAfterClear = true)
    {
        if (IsSetupGuideInstallRunning)
        {
            return Texts.InstallAlreadyRunning;
        }

        var selectedCardIndex = SelectedSetupGuideCardIndex;
        var keys = GetManualPathKeys(kind);
        if (keys.Count == 0)
        {
            return Texts.ManualToolSelectUnsupported;
        }

        var hasLegacyVsScopePath = kind == SetupDependencyKind.VsScope
            && !string.IsNullOrWhiteSpace(_host.VsScopeExecutablePath);
        if (!keys.Any(key => _host.ManualToolPaths.ContainsKey(key)) && !hasLegacyVsScopePath)
        {
            return null;
        }

        var updatedPaths = new Dictionary<string, string>(_host.ManualToolPaths, StringComparer.OrdinalIgnoreCase);
        foreach (var key in keys)
        {
            updatedPaths.Remove(key);
        }

        _host.ManualToolPaths = updatedPaths;
        if (kind == SetupDependencyKind.VsScope)
        {
            _host.VsScopeExecutablePath = string.Empty;
        }

        var saveError = _host.SaveSettings(updateStatusText: false);
        if (!string.IsNullOrWhiteSpace(saveError))
        {
            return saveError;
        }

        if (!refreshAfterClear)
        {
            _host.InvalidateToolProbeCache();
            await RefreshSetupGuideAfterDependencyMutationAsync();
            RestoreSetupGuideCardSelection(selectedCardIndex);
            return null;
        }

        var title = GetSetupDependencyTitle(kind);
        _host.InvalidateToolProbeCache();
        await _host.RefreshAsync(Texts.ManualToolPinClearedStatus(title), includeUpdates: false);
        await RefreshSetupGuideAfterDependencyMutationAsync();
        RestoreSetupGuideCardSelection(selectedCardIndex);
        return null;
    }

    public async Task<string?> ImportSetupDependencyAsync(SetupDependencyKind kind, string sourcePath)
    {
        var selectedCardIndex = SelectedSetupGuideCardIndex;
        var package = ManualToolPackage.Find(kind);
        var isVshipPlugin = kind == SetupDependencyKind.VshipPlugin;
        if (package is null && !isVshipPlugin)
        {
            return Texts.Pick("当前依赖不支持本地导入。", "This dependency does not support local import.");
        }

        var item = FindSetupGuideDependency(kind);
        if (item is null)
        {
            return Texts.Pick("未找到对应的依赖项。", "Dependency item was not found.");
        }

        if (IsSetupGuideInstallRunning)
        {
            return Texts.InstallAlreadyRunning;
        }

        _isSetupGuideInstallRunning = true;
        _host.NotifyBusyChanged();
        item.BeginOperation();
        var shouldRefreshSetupGuideStatus = false;
        string? errorMessage = null;

        try
        {
            item.ReportProgress(new SetupInstallProgress(kind, 15, Texts.Pick("正在导入本地工具…", "Importing local tool…"), false));
            var toolsRoot = _appPaths.ToolsRootPath;
            if (isVshipPlugin)
            {
                var pythonPath = GetToolResult(RegisteredToolKind.Python).ExecutablePath;
                var settingsRoot = _appPaths.SettingsRootPath;
                await Task.Run(() =>
                {
                    var pluginsDirectory = VshipPluginPackage.ResolvePluginsDirectory(pythonPath);
                    VshipPluginPackage.Import(sourcePath, pluginsDirectory, settingsRoot);
                });
            }
            else
            {
                await Task.Run(() => package!.Import(sourcePath, toolsRoot));
            }

            item.ReportProgress(new SetupInstallProgress(kind, 100, Texts.Pick("本地工具已导入。", "Local tool imported."), false));

            _host.InvalidateToolProbeCache();
            await _host.RefreshAsync(Texts.SetupDependencyImportedStatus(item.Title), includeUpdates: false);
            shouldRefreshSetupGuideStatus = true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
        }
        finally
        {
            item.FinishOperation();
            _isSetupGuideInstallRunning = false;
            _host.NotifyBusyChanged();
        }

        if (shouldRefreshSetupGuideStatus)
        {
            await RefreshSetupGuideAfterDependencyMutationAsync();
        }

        RestoreSetupGuideCardSelection(selectedCardIndex);
        return errorMessage;
    }

    public async Task<string?> UninstallSetupDependencyAsync(SetupDependencyKind kind)
    {
        var selectedCardIndex = SelectedSetupGuideCardIndex;
        var item = FindSetupGuideDependency(kind);
        if (item is null)
        {
            return Texts.Pick("未找到对应的依赖项。", "Dependency item was not found.");
        }

        if (IsSetupGuideInstallRunning)
        {
            return Texts.InstallAlreadyRunning;
        }

        if (!item.IsUninstallBaseEnabled)
        {
            return Texts.SetupDependencyUninstallUnavailable;
        }

        _isSetupGuideInstallRunning = true;
        _host.NotifyBusyChanged();
        item.BeginOperation();
        var shouldRefreshSetupGuideStatus = false;
        string? errorMessage = null;

        try
        {
            var progress = new Progress<SetupInstallProgress>(item.ReportProgress);
            await _setupBootstrapService.UninstallAsync(kind, progress);
            _host.InvalidateToolProbeCache();
            await _host.RefreshAsync(Texts.SetupDependencyUninstalledStatus(item.Title), includeUpdates: false);
            shouldRefreshSetupGuideStatus = true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
        }
        finally
        {
            item.FinishOperation();
            _isSetupGuideInstallRunning = false;
            _host.NotifyBusyChanged();
        }

        if (shouldRefreshSetupGuideStatus)
        {
            await RefreshSetupGuideAfterDependencyMutationAsync();
        }

        RestoreSetupGuideCardSelection(selectedCardIndex);
        return errorMessage;
    }

    internal void ApplyEnvironmentReadiness(EnvironmentReadinessReport report)
    {
        _setupGuideLocalCheckedAt = report.CheckedAt;
        RaiseSetupGuidePropertyChanges();
    }

    internal void RefreshLocalizedState()
    {
        RaiseSetupGuidePropertyChanges();
    }

    internal bool HasSetupGuideStatusReport => _setupGuideStatusReport is not null;

    internal SetupDependencyStatus ResolveSetupStatus(SetupDependencyKind kind)
    {
        return _setupGuideStatusReport?.Dependencies.FirstOrDefault(item => item.Kind == kind)
            ?? BuildFallbackSetupStatus(kind);
    }

    internal bool TryRestoreCachedSnapshot()
    {
        return TryRestoreSetupGuideSnapshot();
    }

    private Task RefreshSetupGuideAfterDependencyMutationAsync()
    {
        return RefreshSetupGuideStatusAsync(
            includeRemoteMetadata: false,
            statusOverride: null,
            openWhenFinished: false,
            forceEnvironmentScan: false,
            preferCachedSnapshot: false);
    }

    internal Task RefreshFromEnvironmentAsync() => RefreshSetupGuideAfterDependencyMutationAsync();

    private async Task RefreshSetupGuideStatusAsync(
        bool includeRemoteMetadata,
        string? statusOverride,
        bool openWhenFinished,
        bool forceEnvironmentScan,
        bool preferCachedSnapshot,
        bool allowDuringInstall = false)
    {
        if ((!allowDuringInstall && IsSetupGuideInstallRunning)
            || _isRefreshingSetupGuide
            || _isCheckingSetupDependencyUpdates)
        {
            return;
        }

        var shouldReopen = IsSetupGuideOpen || openWhenFinished;
        var cachedSnapshot = preferCachedSnapshot ? _setupGuideCacheService.Load() : null;
        var cachedReport = cachedSnapshot?.StatusReport is null
            ? null
            : RestoreSetupGuideStatusReport(cachedSnapshot.StatusReport);
        var previousReport = _setupGuideStatusReport ?? cachedReport;
        var previousRemoteCheckedAt = _setupGuideRemoteCheckedAt ?? cachedSnapshot?.RemoteCheckedAt;

        if (includeRemoteMetadata)
        {
            _isCheckingSetupDependencyUpdates = true;
        }
        else
        {
            _isRefreshingSetupGuide = true;
        }

        RaiseSetupGuideStatePropertyChanges();

        try
        {
            if (preferCachedSnapshot && SetupGuideCards.Count == 0 && _setupGuideStatusReport is null)
            {
                TryRestoreSetupGuideSnapshot();
            }

            if (forceEnvironmentScan || _host.EnvironmentReadinessReport is null)
            {
                if (forceEnvironmentScan)
                {
                    _host.InvalidateToolProbeCache();
                }
                await _host.RefreshAsync(includeUpdates: false);
            }

            if (_host.EnvironmentReadinessReport is null)
            {
                if (!TryRestoreSetupGuideSnapshot())
                {
                    _setupGuideStatusReport = null;
                    RefreshSetupGuideCards();
                }

                return;
            }

            _setupGuideStatusReport = includeRemoteMetadata
                ? await _setupBootstrapService.GetStatusReportAsync(_host.EnvironmentReadinessReport)
                : await _setupBootstrapService.GetLocalStatusReportAsync(_host.EnvironmentReadinessReport, previousReport);

            if (includeRemoteMetadata)
            {
                _setupGuideRemoteCheckedAt = _setupGuideStatusReport.CheckedAt;
            }
            else if (previousRemoteCheckedAt.HasValue)
            {
                _setupGuideRemoteCheckedAt = previousRemoteCheckedAt;
            }

            PersistSetupGuideSnapshot();
            RefreshSetupGuideCards();
            _host.NotifyEnvironmentReadinessChanged();

            if (statusOverride is not null)
            {
                _host.StatusText = statusOverride;
            }
            else if (includeRemoteMetadata)
            {
                _host.StatusText = BuildSetupDependencyUpdateStatus(_setupGuideStatusReport);
            }
        }
        catch (Exception ex)
        {
            _host.StatusText = includeRemoteMetadata
                ? Texts.UpdatesCheckFailedStatus(ex.Message)
                : Texts.RefreshFailedStatus(ex.Message);
        }
        finally
        {
            IsSetupGuideOpen = shouldReopen;

            if (includeRemoteMetadata)
            {
                _isCheckingSetupDependencyUpdates = false;
            }
            else
            {
                _isRefreshingSetupGuide = false;
            }

            RaiseSetupGuideStatePropertyChanges();
        }
    }

    private void RefreshSetupGuideCards()
    {
        var selectedCardIndex = SelectedSetupGuideCardIndex;
        var expansionStates = SetupGuideCards.Select(static card => card.IsExpanded).ToArray();

        if (_host.EnvironmentReadinessReport is null && _setupGuideStatusReport is null)
        {
            ReplaceItems(SetupGuideCards, Array.Empty<SetupGuideCardViewModel>());
            RestoreSetupGuideCardSelection(selectedCardIndex);
            RaiseSetupGuideNavigationPropertyChanges();
            OnPropertyChanged(nameof(SetupGuideSummary));
            return;
        }

        SetupGuideCardViewModel CreateCard(
            int index,
            string title,
            string description,
            string summary,
            IEnumerable<SetupGuideDependencyItemViewModel> items)
        {
            return new SetupGuideCardViewModel(
                Texts,
                title,
                description,
                summary,
                items,
                index < expansionStates.Length && expansionStates[index]);
        }

        var cards = new[]
        {
            CreateCard(
                0,
                Texts.Pick("Python", "Python"),
                Texts.Pick("请先准备 Python，后续 Python 组件的安装都依赖它。", "Required first step for VapourSynth and Python filter packages."),
                Texts.Pick("推荐 Python 3.14 x64，已有 Python 3.13+ x64 环境也可直接使用。", "Python 3.14 x64 is recommended; Python 3.13+ x64 is also supported."),
                [BuildSetupDependencyItem(SetupDependencyKind.Python312)]),
            CreateCard(
                1,
                Texts.Pick("VapourSynth", "VapourSynth"),
                Texts.Pick("Python 准备好后，在这里安装 VapourSynth 运行时和脚本依赖。", "Install VapourSynth and its filter packages after Python is ready."),
                Texts.Pick("需先就绪 Python 3.13+ x64（推荐 3.14），再安装本组依赖。", "Requires Python 3.13+ x64 (3.14 recommended) before installing this group."),
                [
                    BuildSetupDependencyItem(SetupDependencyKind.VapourSynth),
                    BuildSetupDependencyItem(SetupDependencyKind.Awsmfunc),
                    BuildSetupDependencyItem(SetupDependencyKind.Vsjetpack),
                    BuildSetupDependencyItem(SetupDependencyKind.VapourSynthUtilityPlugins),
                    BuildSetupDependencyItem(SetupDependencyKind.VshipPlugin)
                ]),
            CreateCard(
                2,
                Texts.Pick("编码器 / FFmpeg", "Encoders / FFmpeg"),
                Texts.Pick("常用视频压制与画质分析工具；FFmpeg 支持自动安装，Av1an 支持自动安装或手动导入。", "Core binaries for video encoding and quality checks. FFmpeg installs automatically; Av1an supports automatic install or manual import."),
                Texts.Pick("本地编码器存放在工作目录的 encoders 下，命令行工具存放在 tools 下。", "Local encoders are stored in the workspace encoders folder, and CLI tools in tools."),
                [
                    BuildSetupDependencyItem(SetupDependencyKind.FfmpegBundle),
                    BuildSetupDependencyItem(SetupDependencyKind.X264),
                    BuildSetupDependencyItem(SetupDependencyKind.X265),
                    BuildSetupDependencyItem(SetupDependencyKind.SvtAv1),
                    BuildSetupDependencyItem(SetupDependencyKind.Av1an),
                    BuildSetupDependencyItem(SetupDependencyKind.Ffvship)
                ]),
            CreateCard(
                3,
                Texts.Pick("解复用 / 其他依赖", "Demux / Other Dependencies"),
                Texts.Pick("Avs2PipeMod、deew、opusenc 与 VSScope 支持自动安装和更新；DGDemux、eac3to 与 DEE 需手动导入。", "Avs2PipeMod, deew, opusenc, and VSScope support automatic install and updates; DGDemux, eac3to, and DEE require manual import."),
                Texts.Pick("蓝光解复用默认使用 DGDemux，也可选 eac3to；这些工具按类别保存在工作目录中。", "DGDemux is the default Blu-ray demuxer, with eac3to as an alternative. Imported tools are stored by category in the workspace."),
                [
                    BuildSetupDependencyItem(SetupDependencyKind.Avs2PipeMod),
                    BuildSetupDependencyItem(SetupDependencyKind.DgDemux),
                    BuildSetupDependencyItem(SetupDependencyKind.Eac3To),
                    BuildSetupDependencyItem(SetupDependencyKind.Deew),
                    BuildSetupDependencyItem(SetupDependencyKind.Dee),
                    BuildSetupDependencyItem(SetupDependencyKind.OpusExt),
                    BuildSetupDependencyItem(SetupDependencyKind.VsScope)
                ])
        };

        if (SetupGuideCards.Count == cards.Length)
        {
            for (var i = 0; i < cards.Length; i++)
            {
                SetupGuideCards[i].UpdateFrom(cards[i]);
            }
        }
        else
        {
            ReplaceItems(SetupGuideCards, cards);
        }

        RestoreSetupGuideCardSelection(selectedCardIndex);
        RaiseSetupGuideNavigationPropertyChanges();
        OnPropertyChanged(nameof(SetupGuideSummary));
    }

    private void RestoreSetupGuideCardSelection(int selectedCardIndex)
    {
        SelectedSetupGuideCardIndex = Math.Min(selectedCardIndex, Math.Max(SetupGuideCards.Count - 1, 0));
    }

    private void RaiseSetupGuidePropertyChanges()
    {
        if (_host.HasCompletedSetupGuide && SetupGuideCards.Count == 0 && !IsSetupGuideOpen)
        {
            RaiseSetupGuideStatePropertyChanges();
            return;
        }

        RefreshSetupGuideCards();
        RaiseSetupGuideStatePropertyChanges();
    }

    private void RaiseSetupGuideNavigationPropertyChanges()
    {
        OnPropertyChanged(nameof(CanMoveSetupGuidePrevious));
        OnPropertyChanged(nameof(CanMoveSetupGuideNext));
        OnPropertyChanged(nameof(IsOnLastSetupGuideCard));
        OnPropertyChanged(nameof(CanAdvanceOrDismissSetupGuide));
        OnPropertyChanged(nameof(SetupGuideForwardButtonText));
        OnPropertyChanged(nameof(SetupGuidePositionText));
        OnPropertyChanged(nameof(SetupGuidePositionVisibility));
    }

    private void RaiseSetupGuideStatePropertyChanges()
    {
        _host.NotifyBusyChanged();
        OnPropertyChanged(nameof(DependencyCheckSummary));
        OnPropertyChanged(nameof(IsRefreshingSetupGuide));
        OnPropertyChanged(nameof(IsCheckingSetupDependencyUpdates));
        OnPropertyChanged(nameof(SetupGuideActionProgressVisibility));
        OnPropertyChanged(nameof(SetupGuideRefreshActionText));
        OnPropertyChanged(nameof(SetupGuideUpdateCheckActionText));
        OnPropertyChanged(nameof(CanExecuteSetupGuideRefreshAction));
        OnPropertyChanged(nameof(CanExecuteSetupGuideUpdateCheckAction));
    }

    private bool TryRestoreSetupGuideSnapshot()
    {
        var snapshot = _setupGuideCacheService.Load();
        if (snapshot?.StatusReport is null
            || snapshot.StatusReport.CheckedAt < snapshot.EnvironmentCheckedAt)
        {
            return false;
        }

        _setupGuideLocalCheckedAt = snapshot.LocalCheckedAt;
        _setupGuideRemoteCheckedAt = snapshot.RemoteCheckedAt;
        _setupGuideStatusReport = RestoreSetupGuideStatusReport(snapshot.StatusReport);

        RefreshSetupGuideCards();
        RaiseSetupGuideStatePropertyChanges();
        _host.NotifyEnvironmentReadinessChanged();
        return SetupGuideCards.Count > 0;
    }

    private void PersistSetupGuideSnapshot()
    {
        if (_setupGuideStatusReport is null)
        {
            _setupGuideCacheService.Clear();
            return;
        }

        var environmentSnapshot = _setupGuideCacheService.Load();
        _setupGuideCacheService.Save(new SetupGuideCacheSnapshot(
            SetupGuideCacheSnapshot.CurrentSchemaVersion,
            DateTimeOffset.Now,
            _setupGuideLocalCheckedAt,
            _setupGuideRemoteCheckedAt,
            BuildSetupGuideCacheStatusReport(_setupGuideStatusReport),
            environmentSnapshot?.EnvironmentTools,
            environmentSnapshot?.EnvironmentSignature ?? string.Empty,
            environmentSnapshot?.EnvironmentCheckedAt));
    }

    private SetupDependencyStatusReport RestoreSetupGuideStatusReport(SetupGuideCacheStatusReport report)
    {
        return new SetupDependencyStatusReport(
            report.CheckedAt,
            report.Dependencies
                .Select(dependency => new SetupDependencyStatus(
                    dependency.Kind,
                    dependency.State,
                    dependency.InstalledVersion,
                    dependency.LatestVersion,
                    dependency.UpdateAvailable,
                    dependency.ExecutablePath,
                    GetCurrentSetupDependencyReleaseUrl(dependency.Kind),
                    dependency.IsInstallSupported,
                    dependency.IsInstallEnabled,
                    dependency.Detail,
                    PythonPackages: dependency.PythonPackages))
                .ToArray());
    }

    private SetupGuideCacheStatusReport BuildSetupGuideCacheStatusReport(SetupDependencyStatusReport report)
    {
        return new SetupGuideCacheStatusReport(
            report.CheckedAt,
            report.Dependencies
                .Select(dependency => new SetupGuideCacheDependencyStatus(
                    dependency.Kind,
                    dependency.State,
                    dependency.InstalledVersion,
                    dependency.LatestVersion,
                    dependency.UpdateAvailable,
                    dependency.ExecutablePath,
                    dependency.IsInstallSupported,
                    dependency.IsInstallEnabled,
                    dependency.Detail,
                    dependency.PythonPackages))
                .ToArray());
    }

    private string GetCurrentSetupDependencyReleaseUrl(SetupDependencyKind kind, string fallbackUrl = "")
    {
        try
        {
            var toolKind = kind switch
            {
                SetupDependencyKind.Python312 => RegisteredToolKind.Python,
                SetupDependencyKind.VapourSynth => RegisteredToolKind.Vspipe,
                SetupDependencyKind.Awsmfunc => RegisteredToolKind.PythonModuleAwsmfunc,
                SetupDependencyKind.Vsjetpack => RegisteredToolKind.PythonModuleVsjetpack,
                SetupDependencyKind.VshipPlugin => RegisteredToolKind.VapourSynthVshipPlugin,
                SetupDependencyKind.FfmpegBundle => RegisteredToolKind.Ffmpeg,
                SetupDependencyKind.X264 => RegisteredToolKind.X264,
                SetupDependencyKind.X265 => RegisteredToolKind.X265,
                SetupDependencyKind.SvtAv1 => RegisteredToolKind.SvtAv1,
                SetupDependencyKind.Av1an => RegisteredToolKind.Av1an,
                SetupDependencyKind.Ffvship => RegisteredToolKind.Ffvship,
                SetupDependencyKind.Avs2PipeMod => RegisteredToolKind.Avs2PipeMod,
                SetupDependencyKind.DgDemux => RegisteredToolKind.DgDemux,
                SetupDependencyKind.Eac3To => RegisteredToolKind.Eac3To,
                SetupDependencyKind.Deew => RegisteredToolKind.Deew,
                SetupDependencyKind.OpusExt => RegisteredToolKind.OpusExt,
                SetupDependencyKind.VsScope => RegisteredToolKind.VsScope,
                _ => (RegisteredToolKind?)null
            };

            if (!toolKind.HasValue)
            {
                return fallbackUrl;
            }

            var releaseUrl = _toolRegistryService.GetTool(toolKind.Value).ReleaseUrl;
            return string.IsNullOrWhiteSpace(releaseUrl)
                ? fallbackUrl
                : releaseUrl;
        }
        catch
        {
            return fallbackUrl;
        }
    }

    private string GetSetupGuideLocalCheckedAtText()
    {
        return _setupGuideLocalCheckedAt.HasValue
            ? Texts.SetupGuideLocalCheckedAtLabel(_setupGuideLocalCheckedAt.Value)
            : Texts.SetupGuideLocalCheckIdleStatus;
    }

    private string BuildSetupDependencyUpdateStatus(SetupDependencyStatusReport report)
    {
        var updatableCount = report.Dependencies.Count(status =>
            IsSetupDependencyInstalled(status.Kind, status)
            && HasSetupDependencyUpdate(status.Kind, status));
        return updatableCount > 0
            ? Texts.Pick(
                $"检查完成：发现 {updatableCount} 项可更新，点击对应卡片上的「更新」确认升级。",
                $"Check complete: {updatableCount} update(s) available. Click Update on any card to upgrade.")
            : Texts.Pick(
                "检查完成：当前已安装的受管依赖均为最新版本。",
                "Check complete: all installed updatable dependencies are up to date.");
    }

    private SetupGuideDependencyItemViewModel BuildSetupDependencyItem(SetupDependencyKind kind)
    {
        // Keep progress bindings attached when a different install refreshes the cards.
        if (_installingDependencies.TryGetValue(kind, out var installingItem))
        {
            return installingItem;
        }

        var status = ResolveSetupStatus(kind);
        var title = GetSetupDependencyTitle(kind);
        var canManage = kind != SetupDependencyKind.Dee;
        var isInstalled = IsSetupDependencyInstalled(kind, status);
        var isBelowMinimum = isInstalled && ToolchainBaseline.IsBelowMinimumVersion(kind, status.InstalledVersion);
        var hasUpdateAvailable = HasSetupDependencyUpdate(kind, status);
        var supportsUpdateCheck = SupportsRemoteUpdateCheck(kind);
        var isManualImport = RequiresSetupDependencyManualImport(kind);
        var canUninstall = canManage && CanUninstallSetupDependency(kind, status, isInstalled);
        var showUninstall = canUninstall || (canManage && isInstalled && (HasLocalManagedUninstallScope(kind)
            || kind is SetupDependencyKind.Python312 or SetupDependencyKind.VapourSynth or SetupDependencyKind.Awsmfunc or SetupDependencyKind.Vsjetpack));
        var isManualPinned = canManage && HasManualPinnedSetupDependency(kind);
        var statusText = BuildSetupStatusText(kind, status);
        var warningText = BuildSetupWarningText(kind, status, isInstalled, isBelowMinimum);
        var noteText = BuildSetupNoteText(kind, isInstalled, canUninstall, isManualPinned);

        var isManualReleaseUpdate = isManualImport && isInstalled && status.State == ReadinessState.Ready
            && hasUpdateAvailable && !string.IsNullOrWhiteSpace(status.ReleaseUrl);
        var showPrimaryAction = canManage && (kind == SetupDependencyKind.VapourSynthUtilityPlugins
            ? status.State != ReadinessState.Ready
            : isManualImport
                ? (!isInstalled || status.State != ReadinessState.Ready || isManualReleaseUpdate)
                : (!isInstalled || isBelowMinimum || hasUpdateAvailable
                    || status.State is ReadinessState.Partial or ReadinessState.Misconfigured));

        var primaryActionText = GetSetupPrimaryActionText(kind, status, isInstalled, isBelowMinimum, hasUpdateAvailable, isManualReleaseUpdate);
        var primaryActionIcon = GetSetupPrimaryActionIcon(kind, isInstalled, isBelowMinimum, hasUpdateAvailable, isManualImport, isManualReleaseUpdate);
        var primaryActionEnabled = canManage && (isManualReleaseUpdate || IsSetupPrimaryActionEnabled(kind, status, isInstalled));
        var showCheckUpdateButton = canManage && isInstalled && supportsUpdateCheck && !showPrimaryAction;

        var versionBadgeText = BuildVersionBadgeText(status);
        var shortLatest = FormatShortVersion(status.LatestVersion);
        var updateBadgeText = isInstalled && hasUpdateAvailable && !string.IsNullOrWhiteSpace(shortLatest)
            ? Texts.Pick($"可更新至 {shortLatest}", $"Update to {shortLatest}")
            : string.Empty;
        var upToDateBadgeText = isInstalled && status.State == ReadinessState.Ready && !isBelowMinimum
            && !hasUpdateAvailable && supportsUpdateCheck && !string.IsNullOrWhiteSpace(shortLatest)
                ? Texts.Pick("已是最新", "Up to date")
                : string.Empty;
        var minimumRequirementText = (!isInstalled || isBelowMinimum) && ToolchainBaseline.HasMinimumVersion(kind)
            ? Texts.Pick($"最低 ≥ {FormatMinimumRequirement(kind)}", $"Min ≥ {FormatMinimumRequirement(kind)}")
            : string.Empty;
        var primaryActionToolTip = hasUpdateAvailable && !string.IsNullOrWhiteSpace(shortLatest)
            ? Texts.Pick($"点击更新至 {shortLatest}", $"Click to update to {shortLatest}")
            : primaryActionText;

        var built = new SetupGuideDependencyItemViewModel(
            kind,
            title,
            status.State,
            Texts.ReadinessStateLabel(status.State),
            versionBadgeText,
            updateBadgeText,
            upToDateBadgeText,
            minimumRequirementText,
            statusText,
            warningText,
            noteText,
            status.ExecutablePath,
            status.ReleaseUrl,
            primaryActionText,
            primaryActionIcon,
            showPrimaryAction,
            primaryActionEnabled,
            isManualReleaseUpdate,
            supportsUpdateCheck && isInstalled,
            showCheckUpdateButton,
            Texts.CheckUpdatesButton,
            showUninstall,
            canUninstall,
            canManage && CanManuallySelectSetupDependency(kind),
            isManualPinned,
            Texts.Pick("更多", "More"),
            primaryActionToolTip)
        {
            UninstallToolTip = canUninstall ? Texts.UninstallTooltip : Texts.SetupDependencyUninstallUnavailable,
            PythonPackages = status.PythonPackages ?? [],
            IsOtherPluginInstallationAvailable = kind == SetupDependencyKind.VapourSynthUtilityPlugins
                && status.IsInstallEnabled && !string.IsNullOrWhiteSpace(status.ExecutablePath),
            OtherPlugins = kind == SetupDependencyKind.VapourSynthUtilityPlugins ? BuildOtherPluginRows(status) : []
        };
        if (_checkingUpdateDependencies.Contains(kind))
        {
            built.BeginUpdateCheck();
        }
        return built;
    }

    private static bool SupportsRemoteUpdateCheck(SetupDependencyKind kind) => kind is
        SetupDependencyKind.Python312
        or SetupDependencyKind.VapourSynth
        or SetupDependencyKind.Awsmfunc
        or SetupDependencyKind.Vsjetpack
        or SetupDependencyKind.VshipPlugin
        or SetupDependencyKind.FfmpegBundle
        or SetupDependencyKind.X264
        or SetupDependencyKind.X265
        or SetupDependencyKind.SvtAv1
        or SetupDependencyKind.Av1an
        or SetupDependencyKind.Ffvship
        or SetupDependencyKind.Avs2PipeMod
        or SetupDependencyKind.Deew
        or SetupDependencyKind.OpusExt
        or SetupDependencyKind.VsScope;

    private string BuildVersionBadgeText(SetupDependencyStatus status)
    {
        var installed = FormatShortVersion(status.InstalledVersion);
        if (status.Kind == SetupDependencyKind.Vsjetpack && status.PythonPackages is { Length: > 0 } packages)
        {
            var count = Texts.JetpackPackageCount(packages.Count(static package => package.IsReady), packages.Length);
            return string.IsNullOrWhiteSpace(installed) ? count : $"{installed} · {count}";
        }

        if (status.Kind == SetupDependencyKind.Python312
            && !string.IsNullOrWhiteSpace(installed)
            && status.InstalledVersion.Contains("x64", StringComparison.OrdinalIgnoreCase))
        {
            return $"{installed} x64";
        }

        if (status.Kind == SetupDependencyKind.X265
            && !string.IsNullOrWhiteSpace(installed)
            && ToolchainBaseline.SupportsX265EightAndTenBit(status.InstalledVersion))
        {
            return $"{installed} (8+10-bit)";
        }

        if (status.Kind == SetupDependencyKind.OpusExt
            && !string.IsNullOrWhiteSpace(status.InstalledVersion))
        {
            var libopusMatch = Regex.Match(status.InstalledVersion, @"\blibopus[\s-]+(\d+(?:\.\d+)+)", RegexOptions.IgnoreCase);
            if (libopusMatch.Success && !string.IsNullOrWhiteSpace(installed))
            {
                return $"{installed} (libopus {libopusMatch.Groups[1].Value})";
            }
        }

        return installed;
    }

    private static string FormatShortVersion(string reportedVersion)
    {
        if (string.IsNullOrWhiteSpace(reportedVersion))
        {
            return string.Empty;
        }

        var trimmed = reportedVersion.Trim();
        var match = Regex.Match(trimmed, @"(?<![\w.])(?:R\d+(?:\.\d+)*|v?(?<number>\d+(?:\.\d+)+(?:[-+~][a-z0-9.+~-]+)?))",
            RegexOptions.IgnoreCase);
        if (!match.Success)
        {
            return trimmed;
        }

        return match.Groups["number"].Success ? match.Groups["number"].Value : match.Value;
    }

    private static string FormatMinimumRequirement(SetupDependencyKind kind) => kind switch
    {
        SetupDependencyKind.Python312 => "3.13 x64",
        SetupDependencyKind.X265 => "4.4 (8+10-bit)",
        _ => ToolchainBaseline.MinimumVersionFor(kind)
    };

    private SetupGuideDependencyItemViewModel? FindSetupGuideDependency(SetupDependencyKind kind)
    {
        return SetupGuideCards
            .SelectMany(static card => card.Items)
            .FirstOrDefault(item => item.Kind == kind);
    }

    private SetupDependencyStatus BuildFallbackSetupStatus(SetupDependencyKind kind)
    {
        var python = GetToolResult(RegisteredToolKind.Python);
        var pip = GetToolResult(RegisteredToolKind.Pip);
        var detectedPythonVersion = ExtractComparableSetupVersion(python.DetectedVersion);
        var compatiblePythonReady = python.State == ReadinessState.Ready
            && detectedPythonVersion is not null
            && detectedPythonVersion.Major == 3
            && detectedPythonVersion >= new Version(3, 13)
            && python.DetectedVersion.Contains("x64", StringComparison.OrdinalIgnoreCase);
        var pythonReady = compatiblePythonReady && pip.State == ReadinessState.Ready;
        var pythonState = pythonReady
            ? ReadinessState.Ready
            : compatiblePythonReady && pip.State == ReadinessState.Misconfigured
                ? ReadinessState.Misconfigured
                : compatiblePythonReady
                    ? ReadinessState.Partial
                    : python.State == ReadinessState.Ready ? ReadinessState.Partial : python.State;

        return kind switch
        {
            SetupDependencyKind.Python312 => new SetupDependencyStatus(
                kind,
                pythonState,
                python.DetectedVersion,
                string.Empty,
                false,
                python.ExecutablePath,
                python.ReleaseUrl,
                true,
                true,
                string.Join(Environment.NewLine, [BuildToolProbeDetail(python), $"pip: {BuildToolProbeDetail(pip)}"])),
            SetupDependencyKind.VapourSynth => BuildFallbackVapourSynthStatus(compatiblePythonReady),
            SetupDependencyKind.Awsmfunc => BuildFallbackToolStatus(kind, RegisteredToolKind.PythonModuleAwsmfunc, compatiblePythonReady),
            SetupDependencyKind.Vsjetpack => BuildFallbackToolStatus(kind, RegisteredToolKind.PythonModuleVsjetpack, compatiblePythonReady),
            SetupDependencyKind.VapourSynthUtilityPlugins => BuildFallbackToolStatus(kind, RegisteredToolKind.VapourSynthUtilityPlugins,
                compatiblePythonReady && GetToolResult(RegisteredToolKind.Vspipe).IsReady),
            SetupDependencyKind.FfmpegBundle => new SetupDependencyStatus(
                kind,
                ResolveCompositeSetupState(GetToolResult(RegisteredToolKind.Ffmpeg), GetToolResult(RegisteredToolKind.Ffprobe)),
                GetToolResult(RegisteredToolKind.Ffmpeg).DetectedVersion,
                string.Empty,
                false,
                GetToolResult(RegisteredToolKind.Ffmpeg).ExecutablePath,
                GetToolResult(RegisteredToolKind.Ffmpeg).ReleaseUrl,
                true,
                true,
                string.Join(Environment.NewLine, [
                    $"ffmpeg: {BuildToolProbeDetail(GetToolResult(RegisteredToolKind.Ffmpeg))}",
                    $"ffprobe: {BuildToolProbeDetail(GetToolResult(RegisteredToolKind.Ffprobe))}"
                ])),
            SetupDependencyKind.X264 => BuildFallbackToolStatus(kind, RegisteredToolKind.X264, true),
            SetupDependencyKind.X265 => BuildFallbackToolStatus(kind, RegisteredToolKind.X265, true),
            SetupDependencyKind.SvtAv1 => BuildFallbackToolStatus(kind, RegisteredToolKind.SvtAv1, true),
            SetupDependencyKind.Av1an => BuildFallbackToolStatus(kind, RegisteredToolKind.Av1an, true),
            SetupDependencyKind.Ffvship => BuildFallbackToolStatus(kind, RegisteredToolKind.Ffvship, true, installSupported: false),
            SetupDependencyKind.VshipPlugin => BuildFallbackToolStatus(kind, RegisteredToolKind.VapourSynthVshipPlugin, true, installSupported: false),
            SetupDependencyKind.Avs2PipeMod => BuildFallbackToolStatus(kind, RegisteredToolKind.Avs2PipeMod, true, installSupported: true),
            SetupDependencyKind.DgDemux => BuildFallbackToolStatus(kind, RegisteredToolKind.DgDemux, true, installSupported: false),
            SetupDependencyKind.Eac3To => BuildFallbackToolStatus(kind, RegisteredToolKind.Eac3To, true, installSupported: false),
            SetupDependencyKind.Deew => BuildFallbackToolStatus(kind, RegisteredToolKind.Deew, true, installSupported: true),
            SetupDependencyKind.OpusExt => BuildFallbackToolStatus(kind, RegisteredToolKind.OpusExt, true, installSupported: true),
            SetupDependencyKind.VsScope => BuildFallbackToolStatus(kind, RegisteredToolKind.VsScope, true, installSupported: true),
            _ => new SetupDependencyStatus(kind, ReadinessState.Unknown, string.Empty, string.Empty, false, string.Empty, string.Empty, false, false, string.Empty)
        };
    }

    private SetupDependencyStatus BuildFallbackVapourSynthStatus(bool compatiblePythonReady)
    {
        var vspipe = GetToolResult(RegisteredToolKind.Vspipe);
        var numpy = GetToolResult(RegisteredToolKind.PythonModuleNumpy);
        var numpyProblem = numpy.State is ReadinessState.Missing or ReadinessState.Partial or ReadinessState.Misconfigured;
        var effectiveState = vspipe.State == ReadinessState.Ready && numpyProblem
            ? ReadinessState.Partial
            : vspipe.State;
        var detail = numpyProblem
            ? string.Join(Environment.NewLine, new[]
            {
                BuildToolProbeDetail(vspipe),
                $"numpy: {BuildToolProbeDetail(numpy)}"
            }.Where(static line => !string.IsNullOrWhiteSpace(line)))
            : BuildToolProbeDetail(vspipe);

        return new SetupDependencyStatus(
            SetupDependencyKind.VapourSynth,
            effectiveState,
            vspipe.DetectedVersion,
            string.Empty,
            false,
            vspipe.ExecutablePath,
            vspipe.ReleaseUrl,
            true,
            compatiblePythonReady,
            detail);
    }

    private SetupDependencyStatus BuildFallbackToolStatus(
        SetupDependencyKind dependencyKind,
        RegisteredToolKind toolKind,
        bool isInstallEnabled,
        bool installSupported = true)
    {
        var result = GetToolResult(toolKind);
        if (toolKind == RegisteredToolKind.Av1an)
        {
            var effectiveState = result.State == ReadinessState.Ready && !result.IsProtocolCompatible
                ? ReadinessState.Partial
                : result.State;
            var compatibilityDetail = result.State switch
            {
                ReadinessState.Ready when result.IsProtocolCompatible => Texts.SetupAv1anCompatibleStatus,
                ReadinessState.Ready => Texts.SetupAv1anCompatibilityPendingStatus,
                _ => result.BackendCompatibilityDetail
            };
            var detail = string.IsNullOrWhiteSpace(result.DetectedVersion)
                ? compatibilityDetail
                : string.IsNullOrWhiteSpace(compatibilityDetail)
                    ? result.DetectedVersion
                    : $"{result.DetectedVersion} · {compatibilityDetail}";

            return new SetupDependencyStatus(
                dependencyKind,
                effectiveState,
                result.DetectedVersion,
                string.Empty,
                false,
                result.ExecutablePath,
                result.ReleaseUrl,
                installSupported,
                isInstallEnabled,
                detail,
                result.IsProtocolCompatible,
                result.ProtocolVersion,
                compatibilityDetail);
        }

        return new SetupDependencyStatus(
            dependencyKind,
            result.State,
            result.DetectedVersion,
            string.Empty,
            false,
            result.ExecutablePath,
            result.ReleaseUrl,
            installSupported,
            isInstallEnabled,
            result.PythonPackages is null ? BuildToolProbeDetail(result) : string.Empty,
            PythonPackages: result.PythonPackages);
    }

    private string GetSetupDependencyTitle(SetupDependencyKind kind)
    {
        return kind switch
        {
            SetupDependencyKind.Python312 => "Python",
            SetupDependencyKind.VapourSynth => "VapourSynth",
            SetupDependencyKind.Awsmfunc => "awsmfunc",
            SetupDependencyKind.Vsjetpack => "vsjetpack[full] (JET)",
            SetupDependencyKind.VapourSynthUtilityPlugins => Texts.OtherPluginsTitle,
            SetupDependencyKind.VshipPlugin => Texts.Pick("Vship（VapourSynth GPU 插件）", "Vship (VapourSynth GPU Plugin)"),
            SetupDependencyKind.FfmpegBundle => "FFmpeg / FFprobe",
            SetupDependencyKind.X264 => "x264",
            SetupDependencyKind.X265 => "x265",
            SetupDependencyKind.SvtAv1 => "SVT-AV1",
            SetupDependencyKind.Av1an => "Av1an",
            SetupDependencyKind.Ffvship => Texts.Pick("FFVship（GPU 画质抽检）", "FFVship (GPU Quality Check)"),
            SetupDependencyKind.Avs2PipeMod => "Avs2PipeMod",
            SetupDependencyKind.DgDemux => "DGDemux",
            SetupDependencyKind.Eac3To => "eac3to",
            SetupDependencyKind.Deew => "deew",
            SetupDependencyKind.Dee => "DEE (Dolby Encoding Engine)",
            SetupDependencyKind.OpusExt => Texts.Pick("Opus 编码器 (opusenc)", "Opus Encoder (opusenc)"),
            SetupDependencyKind.VsScope => Texts.Pick("VSScope（VapourSynth 编辑器与预览）", "VSScope (VapourSynth Editor & Preview)"),
            _ => kind.ToString()
        };
    }

    private string BuildSetupStatusText(SetupDependencyKind kind, SetupDependencyStatus status)
    {
        if (kind == SetupDependencyKind.VapourSynthUtilityPlugins)
        {
            if (status.State == ReadinessState.Ready)
                return string.Empty;
            return status.IsInstallEnabled
                ? Texts.OtherPluginsRequiredMissing
                : Texts.OtherPluginsNeedsRuntime;
        }

        if (status.State == ReadinessState.Ready)
            return string.Empty;

        if (kind is SetupDependencyKind.VapourSynth or SetupDependencyKind.Awsmfunc or SetupDependencyKind.Vsjetpack
            && !status.IsInstallEnabled)
        {
            return Texts.Pick("请先安装 Python 3.13 x64 或更高版本。", "Install Python 3.13 x64 or newer first.");
        }

        return kind switch
        {
            SetupDependencyKind.Python312 => BuildPythonStatusText(status),
            SetupDependencyKind.VapourSynth when status.State == ReadinessState.Partial
                && status.Detail.Contains("numpy", StringComparison.OrdinalIgnoreCase) =>
                Texts.Pick("已检测到 VapourSynth，但缺少 numpy。点击右侧按钮补装。",
                    "VapourSynth is detected, but numpy is missing. Click the button to repair."),
            SetupDependencyKind.Dee => Texts.Pick(
                $"按音频任务准备所需的授权 DEE {DeewToolchain.MinimumDeeVersion} 或更新版本。",
                $"Provide the licensed DEE {DeewToolchain.MinimumDeeVersion} or newer components required by your audio tasks."),
            SetupDependencyKind.Vsjetpack when status.PythonPackages is { Length: > 0 } => string.Empty,
            SetupDependencyKind.FfmpegBundle when status.State is ReadinessState.Partial or ReadinessState.Misconfigured =>
                Texts.Pick("请检查 FFmpeg 和 FFprobe，或更新到兼容版本。", "Check FFmpeg and FFprobe or update to a compatible version."),
            _ when status.State is ReadinessState.Partial or ReadinessState.Misconfigured =>
                status.Detail.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()
                    ?? Texts.Pick("请查看详情，确认此工具能否运行。", "Open Details to check whether this tool can run."),
            _ => string.Empty
        };
    }

    private string BuildPythonStatusText(SetupDependencyStatus status)
    {
        var version = ExtractComparableSetupVersion(status.InstalledVersion);
        return version >= new Version(3, 13) && status.InstalledVersion.Contains("x64", StringComparison.OrdinalIgnoreCase)
            ? Texts.Pick("请修复此环境的 pip。", "Repair pip in this environment.")
            : Texts.Pick("VapourSynth 需要 Python 3.13 x64 或更高版本。", "VapourSynth requires Python 3.13 x64 or newer.");
    }

    private IReadOnlyList<OtherVapourSynthPluginItem> BuildOtherPluginRows(SetupDependencyStatus status)
    {
        var probed = status.PythonPackages;
        var defaults = VapourSynthPluginNames.DefaultPlugins;
        var packages = defaults.Select(name => probed?.FirstOrDefault(package => package.Name == name)
                ?? new PythonPackageStatus(name, "", false))
            .Concat(probed?.Where(package => !defaults.Contains(package.Name)) ?? []);
        var canInstall = status.IsInstallEnabled && !string.IsNullOrWhiteSpace(status.ExecutablePath);
        return packages.Select(package =>
        {
            var hasVersion = !string.IsNullOrWhiteSpace(package.InstalledVersion);
            var isRequired = VapourSynthPluginNames.Required.Contains(package.Name);
            var requiresLoadCheck = VapourSynthPluginNames.DefaultPlugins.Contains(package.Name)
                && !string.Equals(package.Name, "nativeres", StringComparison.OrdinalIgnoreCase);
            return new OtherVapourSynthPluginItem(
                package.Name,
                hasVersion ? $"{package.Name} {package.InstalledVersion}" : package.Name,
                Texts.OtherPluginStatus(package, probed is not null, requiresLoadCheck, isRequired),
                Texts.InstallButton,
                Texts.UpdateButton,
                Texts.UninstallButton,
                Texts.OtherPluginUninstallLabel(package.Name),
                hasVersion,
                canInstall);
        }).ToArray();
    }

    private string BuildSetupWarningText(
        SetupDependencyKind kind,
        SetupDependencyStatus status,
        bool isInstalled,
        bool isBelowMinimum)
    {
        var warnings = new List<string>();
        if (kind == SetupDependencyKind.X265
            && isInstalled
            && !string.IsNullOrWhiteSpace(status.InstalledVersion)
            && !ToolchainBaseline.SupportsX265EightAndTenBit(status.InstalledVersion))
        {
            warnings.Add(Texts.Pick(
                "当前 x265 不满足 8+10 位 multilib 要求，请更新以同时支持 8 位和 10 位压制。",
                "The current x265 build does not meet the 8+10-bit multilib requirement. Update it to support both 8-bit and 10-bit encoding."));
        }
        else if (isBelowMinimum && ToolchainBaseline.HasMinimumVersion(kind))
        {
            var installed = FormatShortVersion(status.InstalledVersion);
            var minimum = FormatMinimumRequirement(kind);
            warnings.Add(Texts.Pick(
                $"当前版本（{installed}）低于最低要求 {minimum}，请更新以保证兼容。",
                $"Installed version ({installed}) is below the minimum requirement ({minimum}). Please update."));
        }

        if (status.IsInstallSupported && !status.IsInstallEnabled
            && kind is not (SetupDependencyKind.VapourSynth or SetupDependencyKind.Awsmfunc or SetupDependencyKind.Vsjetpack or SetupDependencyKind.VapourSynthUtilityPlugins))
        {
            warnings.Add(Texts.Pick(
                "当前未找到带完整性校验的自动安装包，请稍后重新检查更新或打开发布页手动安装。",
                "No integrity-verified automatic package is currently available. Check again later or install manually from the release page."));
        }

        return string.Join(Environment.NewLine, warnings);
    }

    private string BuildSetupNoteText(
        SetupDependencyKind kind,
        bool isInstalled,
        bool canUninstall,
        bool isManualPinned)
    {
        var notes = new List<string>();
        if (isManualPinned)
        {
            notes.Add(Texts.ManualToolPinnedStatus(GetSetupDependencyTitle(kind)));
        }

        if (kind != SetupDependencyKind.Dee && isInstalled && !canUninstall && HasLocalManagedUninstallScope(kind))
        {
            notes.Add(Texts.SetupDependencyExternalLocationWarning);
        }

        return string.Join(Environment.NewLine, notes);
    }

    private string GetSetupPrimaryActionText(
        SetupDependencyKind kind,
        SetupDependencyStatus status,
        bool isInstalled,
        bool isBelowMinimum,
        bool hasUpdateAvailable,
        bool isManualReleaseUpdate)
    {
        if (isManualReleaseUpdate)
        {
            return Texts.Pick("前往下载", "Download");
        }

        if (RequiresSetupDependencyManualImport(kind))
        {
            return Texts.ImportButton;
        }

        if (kind == SetupDependencyKind.VapourSynthUtilityPlugins)
        {
            return status.State is ReadinessState.Partial or ReadinessState.Misconfigured
                ? Texts.Pick("修复必装插件", "Repair required plugins")
                : Texts.Pick("安装必装插件", "Install required plugins");
        }

        if (!isInstalled)
        {
            return Texts.InstallButton;
        }

        if (isBelowMinimum || hasUpdateAvailable)
        {
            return Texts.UpdateButton;
        }

        return Texts.SetupRepairDependenciesButton;
    }

    private static Microsoft.UI.Xaml.Controls.Symbol GetSetupPrimaryActionIcon(
        SetupDependencyKind kind,
        bool isInstalled,
        bool isBelowMinimum,
        bool hasUpdateAvailable,
        bool isManualImport,
        bool isManualReleaseUpdate)
    {
        if (isManualReleaseUpdate)
        {
            return Microsoft.UI.Xaml.Controls.Symbol.Link;
        }

        if (isManualImport)
        {
            return Microsoft.UI.Xaml.Controls.Symbol.OpenFile;
        }

        if (!isInstalled || isBelowMinimum || hasUpdateAvailable)
        {
            return Microsoft.UI.Xaml.Controls.Symbol.Download;
        }

        return Microsoft.UI.Xaml.Controls.Symbol.Sync;
    }

    private bool IsSetupPrimaryActionEnabled(
        SetupDependencyKind kind,
        SetupDependencyStatus status,
        bool isInstalled)
    {
        if (RequiresSetupDependencyManualImport(kind))
        {
            return true;
        }

        if (isInstalled)
        {
            return !status.IsInstallSupported || status.IsInstallEnabled;
        }

        return kind == SetupDependencyKind.Python312 || status.IsInstallEnabled;
    }

    private static bool HasSetupDependencyUpdate(SetupDependencyKind kind, SetupDependencyStatus status)
    {
        if (status.UpdateAvailable)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(status.InstalledVersion)
            || string.IsNullOrWhiteSpace(status.LatestVersion))
        {
            return false;
        }

        return SetupBootstrapService.HasSetupDependencyVersionUpdate(kind, status.InstalledVersion, status.LatestVersion);
    }

    private static Version? ExtractComparableSetupVersion(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var versionMatch = Regex.Match(value, "(\\d+\\.\\d+(?:\\.\\d+)*)");
        return versionMatch.Success && Version.TryParse(versionMatch.Value, out var parsedVersion)
            ? parsedVersion
            : null;
    }

    private bool IsSetupDependencyInstalled(SetupDependencyKind kind, SetupDependencyStatus status)
    {
        return kind switch
        {
            SetupDependencyKind.Python312 => status.State == ReadinessState.Ready,
            SetupDependencyKind.VapourSynthUtilityPlugins => status.PythonPackages?.Any(static package =>
                package.IsReady || !string.IsNullOrWhiteSpace(package.InstalledVersion)) == true,
            SetupDependencyKind.VapourSynth or
            SetupDependencyKind.Awsmfunc or
            SetupDependencyKind.Vsjetpack or
            SetupDependencyKind.VshipPlugin => status.State != ReadinessState.Missing
                && (!string.IsNullOrWhiteSpace(status.InstalledVersion)
                    || !string.IsNullOrWhiteSpace(status.ExecutablePath)
                    || status.State is ReadinessState.Ready or ReadinessState.Partial or ReadinessState.Misconfigured),
            _ => !string.IsNullOrWhiteSpace(status.ExecutablePath)
                || status.State is ReadinessState.Ready or ReadinessState.Partial or ReadinessState.Misconfigured
        };
    }

    private bool CanUninstallSetupDependency(
        SetupDependencyKind kind,
        SetupDependencyStatus status,
        bool isInstalled)
    {
        if (ManualToolPackage.Find(kind) is { } package)
        {
            var toolsRoot = _appPaths.ToolsRootPath;
            var managedDirectory = package.GetDirectory(toolsRoot);
            if (kind == SetupDependencyKind.Deew)
            {
                return package.ExecutableNames.Any(name => File.Exists(Path.Combine(managedDirectory, name)))
                    || package.GetLegacyPaths(toolsRoot).Any(File.Exists);
            }

            return Directory.Exists(managedDirectory) || package.GetLegacyPaths(toolsRoot).Any(File.Exists);
        }

        if (kind == SetupDependencyKind.VshipPlugin)
        {
            return VshipPluginPackage.HasManagedInstallation(_appPaths.SettingsRootPath);
        }

        if (!isInstalled)
        {
            return false;
        }

        return kind switch
        {
            SetupDependencyKind.Python312 => _setupBootstrapService.CanUninstall(kind),
            SetupDependencyKind.VapourSynthUtilityPlugins => false,
            SetupDependencyKind.VapourSynth or
            SetupDependencyKind.Awsmfunc or
            SetupDependencyKind.Vsjetpack => _setupBootstrapService.CanUninstall(kind),
            SetupDependencyKind.X264 => HasManagedEncoderBinary(EncoderKind.X264),
            SetupDependencyKind.X265 => HasManagedEncoderBinary(EncoderKind.X265),
            SetupDependencyKind.SvtAv1 => HasManagedEncoderBinary(EncoderKind.SvtAv1),
            SetupDependencyKind.FfmpegBundle => HasManagedToolBinary(ExternalToolKind.Ffmpeg),
            SetupDependencyKind.Av1an => HasManagedToolBinary(ExternalToolKind.Av1an),
            SetupDependencyKind.VsScope => HasManagedToolBinary(ExternalToolKind.VsScope)
                || Directory.Exists(Path.Combine(_appPaths.ToolsRootPath, "imported", "vsscope")),
            _ => IsPathInsideAppRoot(status.ExecutablePath)
        };
    }

    private bool HasLocalManagedUninstallScope(SetupDependencyKind kind)
    {
        return kind is SetupDependencyKind.FfmpegBundle
            or SetupDependencyKind.X264
            or SetupDependencyKind.X265
            or SetupDependencyKind.SvtAv1
            or SetupDependencyKind.Av1an
            or SetupDependencyKind.VsScope
            or SetupDependencyKind.Avs2PipeMod
            or SetupDependencyKind.Deew
            or SetupDependencyKind.OpusExt
            || RequiresSetupDependencyManualImport(kind);
    }

    private bool HasManagedToolBinary(ExternalToolKind kind)
    {
        return File.Exists(_appPaths.GetManagedExternalToolPath(kind));
    }

    private bool HasManagedEncoderBinary(EncoderKind kind)
    {
        return File.Exists(_appPaths.GetInstalledBinaryPath(kind, EncoderArchitecture.X64));
    }

    private bool IsPathInsideAppRoot(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            var normalizedRoot = Path.GetFullPath(_appPaths.RootPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            var normalizedPath = Path.GetFullPath(path);
            return normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private IReadOnlyList<string> GetManualPathKeys(SetupDependencyKind kind)
    {
        return kind switch
        {
            SetupDependencyKind.Python312 => [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Python)],
            SetupDependencyKind.VapourSynth => [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Vspipe)],
            SetupDependencyKind.FfmpegBundle =>
            [
                ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Ffmpeg),
                ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Ffprobe)
            ],
            SetupDependencyKind.X264 => [ManualToolPathKeys.ForEncoder(EncoderKind.X264)],
            SetupDependencyKind.X265 => [ManualToolPathKeys.ForEncoder(EncoderKind.X265)],
            SetupDependencyKind.SvtAv1 => [ManualToolPathKeys.ForEncoder(EncoderKind.SvtAv1)],
            SetupDependencyKind.Av1an => [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Av1an)],
            SetupDependencyKind.Ffvship => [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Ffvship)],
            SetupDependencyKind.Avs2PipeMod => [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Avs2PipeMod)],
            SetupDependencyKind.DgDemux => [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.DgDemux)],
            SetupDependencyKind.Eac3To => [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Eac3To)],
            SetupDependencyKind.Deew => [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Deew)],
            SetupDependencyKind.Dee => [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Dee)],
            SetupDependencyKind.OpusExt => [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.OpusExt)],
            SetupDependencyKind.VsScope => [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.VsScope)],
            _ => []
        };
    }

    private IReadOnlyDictionary<string, string> BuildManualPathEntries(SetupDependencyKind kind, string executablePath)
    {
        if (kind == SetupDependencyKind.FfmpegBundle)
        {
            return BuildFfmpegBundleManualPathEntries(executablePath);
        }

        var key = GetManualPathKeys(kind).FirstOrDefault();
        return string.IsNullOrWhiteSpace(key)
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [key] = executablePath
            };
    }

    private static IReadOnlyDictionary<string, string> BuildFfmpegBundleManualPathEntries(string executablePath)
    {
        var fileName = Path.GetFileName(executablePath);
        var directory = Path.GetDirectoryName(executablePath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (fileName.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase)
            || fileName.Equals("ffmpeg64.exe", StringComparison.OrdinalIgnoreCase))
        {
            entries[ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Ffmpeg)] = executablePath;
            var ffprobePath = ResolveSiblingExecutable(directory, "ffprobe.exe", "ffprobe64.exe");
            if (!string.IsNullOrWhiteSpace(ffprobePath))
            {
                entries[ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Ffprobe)] = ffprobePath;
            }

            return entries;
        }

        if (fileName.Equals("ffprobe.exe", StringComparison.OrdinalIgnoreCase)
            || fileName.Equals("ffprobe64.exe", StringComparison.OrdinalIgnoreCase))
        {
            entries[ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Ffprobe)] = executablePath;
            var ffmpegPath = ResolveSiblingExecutable(directory, "ffmpeg.exe", "ffmpeg64.exe");
            if (!string.IsNullOrWhiteSpace(ffmpegPath))
            {
                entries[ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.Ffmpeg)] = ffmpegPath;
            }
        }

        return entries;
    }

    private static string? ResolveSiblingExecutable(string directory, params string[] fileNames)
    {
        foreach (var fileName in fileNames)
        {
            var candidate = Path.Combine(directory, fileName);
            if (File.Exists(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }

        return null;
    }

    private static ReadinessState ResolveCompositeSetupState(ToolProbeResult primary, ToolProbeResult secondary)
    {
        if (primary.State == ReadinessState.Ready && secondary.State == ReadinessState.Ready)
        {
            return ReadinessState.Ready;
        }

        if (primary.State == ReadinessState.Misconfigured || secondary.State == ReadinessState.Misconfigured)
        {
            return ReadinessState.Misconfigured;
        }

        if (primary.State == ReadinessState.Ready || secondary.State == ReadinessState.Ready)
        {
            return ReadinessState.Partial;
        }

        return primary.State == ReadinessState.Unknown || secondary.State == ReadinessState.Unknown
            ? ReadinessState.Unknown
            : ReadinessState.Missing;
    }

    private ToolProbeResult GetToolResult(RegisteredToolKind kind)
    {
        return _host.GetToolResult(kind);
    }

    private string BuildToolProbeDetail(ToolProbeResult result)
    {
        if (result.Kind == RegisteredToolKind.Av1an && !string.IsNullOrWhiteSpace(result.BackendCompatibilityDetail))
        {
            var sourceLabel = Texts.ToolDetectionSourceLabel(result.Source, result.SourceLabel);
            var versionLabel = string.IsNullOrWhiteSpace(result.DetectedVersion)
                ? sourceLabel
                : $"{sourceLabel} · {result.DetectedVersion}";
            return string.IsNullOrWhiteSpace(versionLabel)
                ? result.BackendCompatibilityDetail
                : $"{versionLabel} · {result.BackendCompatibilityDetail}";
        }

        return result.State switch
        {
            ReadinessState.Ready when !string.IsNullOrWhiteSpace(result.DetectedVersion) =>
                $"{Texts.ToolDetectionSourceLabel(result.Source, result.SourceLabel)} · {result.DetectedVersion}",
            ReadinessState.Ready => Texts.ToolDetectionSourceLabel(result.Source, result.SourceLabel),
            ReadinessState.Partial or ReadinessState.Misconfigured when !string.IsNullOrWhiteSpace(result.FailureReason) => result.FailureReason,
            ReadinessState.Missing => Texts.ToolMissingDetail(result.DisplayName),
            ReadinessState.Unknown when !string.IsNullOrWhiteSpace(result.FailureReason) => result.FailureReason,
            _ => Texts.ToolUnknownDetail(result.DisplayName)
        };
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
    }

    private static void ReplaceItems<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        target.Clear();

        foreach (var item in source)
        {
            target.Add(item);
        }
    }
}
