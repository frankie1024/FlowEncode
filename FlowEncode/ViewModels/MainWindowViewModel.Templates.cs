using System.Threading.Tasks;
using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;

namespace FlowEncode.ViewModels;

public partial class MainWindowViewModel : ITemplateLibraryHost
{
    internal IProfileLibraryService ProfileLibraryService => _profileLibraryService;

    internal LocalAppPaths AppPaths => _appPaths;

    AppText ITemplateLibraryHost.Texts => Texts;

    bool ITemplateLibraryHost.TryBeginTemplateLibraryMutation()
    {
        lock (_workspaceOperationGate)
        {
            if (_isChangingWorkspaceRoot)
            {
                return false;
            }

            _templateLibraryMutationCount++;
            return true;
        }
    }

    void ITemplateLibraryHost.EndTemplateLibraryMutation()
    {
        lock (_workspaceOperationGate)
        {
            _templateLibraryMutationCount--;
        }
    }

    void ITemplateLibraryHost.RaiseSummaryPropertyChanges() => RaiseSummaryPropertyChanges();

    string ITemplateLibraryHost.StatusText { set => StatusText = value; }

    internal void RefreshTemplateLibraryView() => TemplatesModule.Library.RefreshLibraryView();

    internal async Task ApplyUserTemplateToEncodingDraftAsync(SavedTemplate? template)
    {
        if (template is null)
        {
            return;
        }

        ApplyProfileToDraft(
            template.Profile,
            template.Name,
            template.Notes);

        if (_activeProfile is not null)
        {
            await RefreshPreviewNowAsync(_activeProfile);
        }
    }

    internal async Task<SavedTemplate?> SaveEncodingDraftAsTemplateAsync(
        string templateName,
        string templateNotes,
        string? overwriteTemplateId = null)
    {
        var savedTemplate = await TemplatesModule.Library.SaveProfileAsTemplateAsync(
            templateName,
            templateNotes,
            _activeProfile,
            overwriteTemplateId);
        if (savedTemplate is not null)
        {
            DraftTemplateName = savedTemplate.Name;
            DraftTemplateNotes = savedTemplate.Notes;
        }

        return savedTemplate;
    }
}
