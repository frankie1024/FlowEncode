using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Tasks;
using FlowEncode.Domain;
using Microsoft.UI.Xaml;

namespace FlowEncode.ViewModels;

public sealed class SettingsDependenciesViewModel : ModuleViewModelBase, ISetupDependencyModuleViewModel
{
    public SettingsDependenciesViewModel(MainWindowViewModel owner)
        : base(owner)
    {
        owner.SetupGuideModule.PropertyChanged += SetupGuide_PropertyChanged;
        owner.PropertyChanged += Owner_SystemPathPropertyChanged;
    }

    private SetupGuideViewModel SetupGuide => Owner.SetupGuideModule;

    public AppText Texts => Owner.Texts;

    public string DependencyCheckSummary => SetupGuide.DependencyCheckSummary;

    public Visibility SetupGuideActionProgressVisibility => SetupGuide.SetupGuideActionProgressVisibility;

    public string SetupGuideRefreshActionText => SetupGuide.SetupGuideRefreshActionText;

    public bool CanExecuteSetupGuideRefreshAction => CanModifyDependencies && SetupGuide.CanExecuteSetupGuideRefreshAction;

    public string SetupGuideUpdateCheckActionText => SetupGuide.SetupGuideUpdateCheckActionText;

    public bool CanExecuteSetupGuideUpdateCheckAction => CanModifyDependencies && SetupGuide.CanExecuteSetupGuideUpdateCheckAction;

    public bool CanWriteSystemPath => !Owner.IsBusy;

    public bool CanModifyDependencies => !Owner.IsWritingSystemPath;

    public Visibility SystemPathProgressVisibility => Owner.SystemPathProgressVisibility;

    public string SystemPathStatusText => Owner.SystemPathStatusText;

    public Task WriteSystemPathAsync() => Owner.WriteSystemPathAsync();

    public ObservableCollection<SetupGuideCardViewModel> SetupGuideCards => SetupGuide.SetupGuideCards;

    public bool IsSetupGuideOpen => SetupGuide.IsSetupGuideOpen;

    public Task RefreshSetupGuideAsync()
    {
        return SetupGuide.RefreshSetupGuideAsync();
    }

    public Task CheckSetupDependencyUpdatesAsync(bool openWhenFinished = false)
    {
        return SetupGuide.CheckSetupDependencyUpdatesAsync(openWhenFinished);
    }

    public Task CheckSingleDependencyUpdateAsync(SetupDependencyKind kind)
    {
        return SetupGuide.CheckSingleDependencyUpdateAsync(kind);
    }

    public bool RequiresSetupDependencyManualImport(SetupDependencyKind kind)
    {
        return SetupGuide.RequiresSetupDependencyManualImport(kind);
    }

    public bool HasManualPinnedSetupDependency(SetupDependencyKind kind)
    {
        return SetupGuide.HasManualPinnedSetupDependency(kind);
    }

    public string GetSetupDependencyDisplayName(SetupDependencyKind kind)
    {
        return SetupGuide.GetSetupDependencyDisplayName(kind);
    }

    public string GetSetupDependencyCurrentPath(SetupDependencyKind kind)
    {
        return SetupGuide.GetSetupDependencyCurrentPath(kind);
    }

    public Task<string?> InstallSetupDependencyAsync(SetupDependencyKind kind)
    {
        return SetupGuide.InstallSetupDependencyAsync(kind);
    }

    public Task<string?> ChangeVapourSynthPluginAsync(string packageName, VapourSynthPluginAction action)
        => SetupGuide.ChangeVapourSynthPluginAsync(packageName, action);

    public async Task<string?> DownloadDeewComponentsAsync()
    {
        var error = await SetupGuide.DownloadDeewComponentsAsync();
        if (error is null) Owner.RefreshDeewAudioSource();
        return error;
    }

    public Task<string?> ImportSetupDependencyAsync(SetupDependencyKind kind, string sourcePath)
    {
        return SetupGuide.ImportSetupDependencyAsync(kind, sourcePath);
    }

    public Task<string?> PinSetupDependencyBinaryAsync(SetupDependencyKind kind, string sourcePath)
    {
        return SetupGuide.PinSetupDependencyBinaryAsync(kind, sourcePath);
    }

    public Task<string?> ClearManualPinnedSetupDependencyAsync(SetupDependencyKind kind, bool refreshAfterClear = true)
    {
        return SetupGuide.ClearManualPinnedSetupDependencyAsync(kind, refreshAfterClear);
    }

    public Task<string?> UninstallSetupDependencyAsync(SetupDependencyKind kind)
    {
        return SetupGuide.UninstallSetupDependencyAsync(kind);
    }

    private void SetupGuide_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(e.PropertyName);
    }

    private void Owner_SystemPathPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Owner.IsBusy) or nameof(Owner.IsWritingSystemPath))
        {
            OnPropertyChanged(nameof(CanWriteSystemPath));
            OnPropertyChanged(nameof(CanModifyDependencies));
            OnPropertyChanged(nameof(CanExecuteSetupGuideRefreshAction));
            OnPropertyChanged(nameof(CanExecuteSetupGuideUpdateCheckAction));
        }
    }

    public override void Dispose()
    {
        Owner.SetupGuideModule.PropertyChanged -= SetupGuide_PropertyChanged;
        Owner.PropertyChanged -= Owner_SystemPathPropertyChanged;
        base.Dispose();
    }
}
