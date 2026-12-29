using System;
using System.Collections.Generic;
using FlowEncode.Domain;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowEncode.ViewModels;

public sealed class SetupGuideDependencyItemViewModel : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    private bool _isBusy;
    private bool _isCheckingUpdate;
    private bool _isInstallIndeterminate;
    private double _installProgressPercent;
    private string _installProgressText;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                RaiseOperationStateChanged();
            }
        }
    }

    public bool IsCheckingUpdate
    {
        get => _isCheckingUpdate;
        private set
        {
            if (SetProperty(ref _isCheckingUpdate, value))
            {
                RaiseOperationStateChanged();
            }
        }
    }

    public bool IsInstallIndeterminate
    {
        get => _isInstallIndeterminate;
        private set
        {
            if (SetProperty(ref _isInstallIndeterminate, value))
            {
                OnPropertyChanged(nameof(InstallProgressPercentText));
            }
        }
    }

    public double InstallProgressPercent
    {
        get => _installProgressPercent;
        private set
        {
            if (SetProperty(ref _installProgressPercent, value))
            {
                OnPropertyChanged(nameof(InstallProgressPercentText));
            }
        }
    }

    public string InstallProgressText
    {
        get => _installProgressText;
        private set => SetProperty(ref _installProgressText, value);
    }

    public SetupGuideDependencyItemViewModel(
        SetupDependencyKind kind,
        string title,
        ReadinessState state,
        string statusTitle,
        string versionBadgeText,
        string updateBadgeText,
        string upToDateBadgeText,
        string minimumRequirementText,
        string statusText,
        string warningText,
        string noteText,
        string executablePath,
        string releaseUrl,
        string primaryActionText,
        Symbol primaryActionIcon,
        bool isPrimaryActionVisible,
        bool isPrimaryActionEnabled,
        bool isPrimaryActionManualReleaseLink,
        bool supportsUpdateCheck,
        bool showCheckUpdateButton,
        string checkUpdateButtonText,
        bool isUninstallVisible,
        bool isUninstallEnabled,
        bool isManualSelectVisible,
        bool isManualPinned,
        string moreActionText = "More",
        string primaryActionToolTip = "")
    {
        Kind = kind;
        Title = title;
        State = state;
        StatusTitle = statusTitle;
        VersionBadgeText = versionBadgeText;
        UpdateBadgeText = updateBadgeText;
        UpToDateBadgeText = upToDateBadgeText;
        MinimumRequirementText = minimumRequirementText;
        StatusText = statusText;
        WarningText = warningText;
        NoteText = noteText;
        ExecutablePath = executablePath;
        ReleaseUrl = releaseUrl;
        PrimaryActionText = primaryActionText;
        PrimaryActionIcon = primaryActionIcon;
        IsPrimaryActionVisible = isPrimaryActionVisible;
        IsPrimaryActionBaseEnabled = isPrimaryActionEnabled;
        IsPrimaryActionManualReleaseLink = isPrimaryActionManualReleaseLink;
        SupportsUpdateCheck = supportsUpdateCheck;
        ShowCheckUpdateButton = showCheckUpdateButton;
        CheckUpdateButtonText = checkUpdateButtonText;
        IsUninstallVisible = isUninstallVisible;
        IsUninstallBaseEnabled = isUninstallEnabled;
        IsManualSelectVisible = isManualSelectVisible;
        IsManualPinned = isManualPinned;
        MoreActionText = moreActionText;
        PrimaryActionToolTip = string.IsNullOrWhiteSpace(primaryActionToolTip) ? primaryActionText : primaryActionToolTip;
        _installProgressText = string.Empty;
    }

    public SetupDependencyKind Kind { get; }
    public string Title { get; }
    public ReadinessState State { get; }
    public string StatusTitle { get; }
    public string VersionBadgeText { get; }
    public string UpdateBadgeText { get; }
    public string UpToDateBadgeText { get; }
    public string MinimumRequirementText { get; }
    public string StatusText { get; }
    public string WarningText { get; }
    public string NoteText { get; }
    public string ExecutablePath { get; }
    public string ReleaseUrl { get; }
    public string PrimaryActionText { get; }
    public Symbol PrimaryActionIcon { get; }

    public string PrimaryActionGlyph => PrimaryActionIcon switch
    {
        Symbol.Link => "\uE8A7",
        Symbol.OpenFile => "\uE8E5",
        Symbol.Sync => "\uE895",
        _ => "\uE896"
    };
    public string PrimaryActionToolTip { get; }
    public bool IsPrimaryActionVisible { get; }
    public bool IsPrimaryActionBaseEnabled { get; }
    public bool IsPrimaryActionManualReleaseLink { get; }
    public bool SupportsUpdateCheck { get; }
    public bool ShowCheckUpdateButton { get; }
    public string CheckUpdateButtonText { get; }
    public bool IsUninstallVisible { get; }
    public bool IsUninstallBaseEnabled { get; }
    public string UninstallToolTip { get; init; } = string.Empty;
    public bool IsManualSelectVisible { get; }
    public bool IsManualPinned { get; }
    public string MoreActionText { get; }

    public IReadOnlyList<PythonPackageStatus> PythonPackages { get; init; } = [];
    public IReadOnlyList<OtherVapourSynthPluginItem> OtherPlugins { get; init; } = [];
    public Visibility OtherPluginsVisibility => Kind == SetupDependencyKind.VapourSynthUtilityPlugins ? Visibility.Visible : Visibility.Collapsed;
    public bool IsOtherPluginInstallationAvailable { get; init; }
    public bool OtherPluginControlsEnabled => !IsBusy && !IsCheckingUpdate;
    public bool CanInstallOtherPlugins => IsOtherPluginInstallationAvailable && OtherPluginControlsEnabled;

    public Visibility JetpackPackagesVisibility => Kind == SetupDependencyKind.Vsjetpack && PythonPackages.Count > 0
        ? Visibility.Visible
        : Visibility.Collapsed;

    public bool DeewComponentsDownloadEnabled => Kind == SetupDependencyKind.Deew && !IsBusy && !IsCheckingUpdate
        && State == ReadinessState.Ready && !string.IsNullOrWhiteSpace(ExecutablePath);

    public Visibility ReadyBadgeVisibility => State == ReadinessState.Ready ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WarningBadgeVisibility => State is ReadinessState.Partial or ReadinessState.Unknown ? Visibility.Visible : Visibility.Collapsed;
    public Visibility BlockedBadgeVisibility => State is ReadinessState.Missing or ReadinessState.Misconfigured ? Visibility.Visible : Visibility.Collapsed;

    public Visibility VersionBadgeVisibility => string.IsNullOrWhiteSpace(VersionBadgeText) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility UpdateBadgeVisibility => string.IsNullOrWhiteSpace(UpdateBadgeText) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility UpToDateBadgeVisibility => string.IsNullOrWhiteSpace(UpToDateBadgeText) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility MinimumRequirementVisibility => string.IsNullOrWhiteSpace(MinimumRequirementText) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility MetadataRowVisibility => !string.IsNullOrWhiteSpace(VersionBadgeText)
        || !string.IsNullOrWhiteSpace(MinimumRequirementText)
        || !string.IsNullOrWhiteSpace(UpdateBadgeText)
        || !string.IsNullOrWhiteSpace(UpToDateBadgeText)
            ? Visibility.Visible
            : Visibility.Collapsed;
    public Visibility StatusTextVisibility => string.IsNullOrWhiteSpace(StatusText) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility WarningVisibility => string.IsNullOrWhiteSpace(WarningText) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility NoteVisibility => string.IsNullOrWhiteSpace(NoteText) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility PrimaryActionVisibility => IsPrimaryActionVisible ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CheckUpdateButtonVisibility => ShowCheckUpdateButton && !IsPrimaryActionVisible ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CheckingUpdateProgressVisibility => IsCheckingUpdate ? Visibility.Visible : Visibility.Collapsed;
    public Visibility MoreActionsVisibility => IsManualSelectVisible || IsManualPinned || IsUninstallVisible || SupportsUpdateCheck
        || !string.IsNullOrWhiteSpace(ReleaseUrl) ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ProgressVisibility => IsBusy ? Visibility.Visible : Visibility.Collapsed;

    public string InstallProgressPercentText => IsInstallIndeterminate
        ? "--"
        : $"{Math.Round(InstallProgressPercent):0}%";

    public bool PrimaryActionEnabled => IsPrimaryActionBaseEnabled && !IsBusy && !IsCheckingUpdate;
    public bool CheckUpdateActionEnabled => SupportsUpdateCheck && !IsBusy && !IsCheckingUpdate;
    public bool MoreActionsEnabled => !IsBusy && !IsCheckingUpdate;
    public bool UninstallActionEnabled => IsUninstallBaseEnabled && !IsBusy && !IsCheckingUpdate;
    public bool ManualSelectEnabled => IsManualSelectVisible && !IsBusy && !IsCheckingUpdate;
    public bool ClearManualPinEnabled => IsManualPinned && !IsBusy && !IsCheckingUpdate;

    public void BeginOperation()
    {
        IsBusy = true;
        IsInstallIndeterminate = false;
        InstallProgressPercent = 0;
        InstallProgressText = string.Empty;
    }

    public void ReportProgress(SetupInstallProgress progress)
    {
        IsInstallIndeterminate = progress.IsIndeterminate;
        InstallProgressPercent = progress.Percent;
        InstallProgressText = progress.StatusText;
    }

    public void FinishOperation()
    {
        IsInstallIndeterminate = false;
        IsBusy = false;
    }

    public void BeginUpdateCheck()
    {
        IsCheckingUpdate = true;
    }

    public void FinishUpdateCheck()
    {
        IsCheckingUpdate = false;
    }

    private void RaiseOperationStateChanged()
    {
        OnPropertyChanged(nameof(ProgressVisibility));
        OnPropertyChanged(nameof(CheckingUpdateProgressVisibility));
        OnPropertyChanged(nameof(PrimaryActionEnabled));
        OnPropertyChanged(nameof(CheckUpdateActionEnabled));
        OnPropertyChanged(nameof(MoreActionsEnabled));
        OnPropertyChanged(nameof(DeewComponentsDownloadEnabled));
        OnPropertyChanged(nameof(UninstallActionEnabled));
        OnPropertyChanged(nameof(ManualSelectEnabled));
        OnPropertyChanged(nameof(ClearManualPinEnabled));
        OnPropertyChanged(nameof(CanInstallOtherPlugins));
        OnPropertyChanged(nameof(OtherPluginControlsEnabled));
    }
}

public sealed record OtherVapourSynthPluginItem(
    string Name, string Label, string Status, string InstallLabel, string UpdateLabel, string UninstallLabel,
    string UninstallAutomationName, bool IsInstalled, bool CanInstall)
{
    public string Summary => $"{Label} · {Status}";
    public Visibility InstallVisibility => IsInstalled ? Visibility.Collapsed : Visibility.Visible;
    public Visibility UpdateVisibility => IsInstalled ? Visibility.Visible : Visibility.Collapsed;
}
