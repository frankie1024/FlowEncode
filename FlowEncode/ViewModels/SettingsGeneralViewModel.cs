using System.Collections.ObjectModel;
using System.Threading.Tasks;
using FlowEncode.Domain;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace FlowEncode.ViewModels;

public sealed class SettingsGeneralViewModel : ModuleViewModelBase
{
    public SettingsGeneralViewModel(MainWindowViewModel owner)
        : base(owner)
    {
    }

    public AppText Texts => Owner.Texts;

    public string AppCurrentVersionText => Owner.AppCurrentVersionText;

    public bool IsAppUpdateActionInProgress => Owner.IsAppUpdateActionInProgress;

    public Visibility AppUpdateProgressVisibility => Owner.AppUpdateProgressVisibility;

    public bool CanExecuteAppUpdateAction => Owner.CanExecuteAppUpdateAction;

    public string AppUpdateActionText => Owner.AppUpdateActionText;

    public Symbol AppUpdateActionIcon => Owner.AppUpdateActionIcon;

    public string AppUpdateActionGlyph => Owner.AppUpdateActionGlyph;

    public ObservableCollection<ThemeOption> ThemeOptions => Owner.ThemeOptions;

    public ThemeOption? SelectedTheme
    {
        get => Owner.SelectedTheme;
        set => Owner.SelectedTheme = value;
    }

    public ObservableCollection<LanguageOption> LanguageOptions => Owner.LanguageOptions;

    public LanguageOption? SelectedLanguage
    {
        get => Owner.SelectedLanguage;
        set => Owner.SelectedLanguage = value;
    }

    public bool PreferSystemEncoders
    {
        get => Owner.PreferSystemEncoders;
        set => Owner.PreferSystemEncoders = value;
    }

    public bool AutoCheckUpdatesOnStartup
    {
        get => Owner.AutoCheckUpdatesOnStartup;
        set => Owner.AutoCheckUpdatesOnStartup = value;
    }

    public string WorkspaceRootPath => Owner.WorkspaceRootPath;
    public bool AllowIndependentNonVideoConcurrency
    {
        get => Owner.AllowIndependentNonVideoConcurrency;
        set => Owner.AllowIndependentNonVideoConcurrency = value;
    }

    public string OutputNamingTemplateText
    {
        get => Owner.OutputNamingTemplateText;
        set => Owner.OutputNamingTemplateText = value;
    }

    public string OutputNamingDisplayText => Owner.OutputNamingDisplayText;

    public bool EncodePreflightEnabled
    {
        get => Owner.EncodePreflightEnabled;
        set => Owner.EncodePreflightEnabled = value;
    }

    public EncodePreflightOptions CurrentEncodePreflightOptions => Owner.CurrentEncodePreflightOptions;

    public void ApplyOutputNamingTemplateAndSave(string? template) => Owner.ApplyOutputNamingTemplateAndSave(template);

    public void ApplyEncodePreflightOptionsAndSave(EncodePreflightOptions options) => Owner.ApplyEncodePreflightOptionsAndSave(options);


    public string AppRootPath => Owner.AppRootPath;

    public Task<string?> PrepareWorkspaceRootChangeAsync(string proposedWorkspaceRootPath)
    {
        return Owner.PrepareWorkspaceRootChangeAsync(proposedWorkspaceRootPath);
    }

    public void CancelPreparedWorkspaceRootChange()
    {
        Owner.CancelPreparedWorkspaceRootChange();
    }
}
