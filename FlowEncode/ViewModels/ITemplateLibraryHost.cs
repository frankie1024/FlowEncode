using System.Threading.Tasks;
using FlowEncode.Domain;

namespace FlowEncode.ViewModels;

public interface ITemplateLibraryHost
{
    AppText Texts { get; }

    bool TryBeginTemplateLibraryMutation();

    void EndTemplateLibraryMutation();

    void RaiseSummaryPropertyChanges();

    string StatusText { set; }
}

public interface ITemplateDraftEditor
{
    EncodingProfile? ActiveProfile { get; }

    string DraftTemplateName { get; }

    string DraftTemplateNotes { get; }

    void ApplyUserTemplateToDraft(SavedTemplate template);

    void ApplySavedTemplateToDraft(SavedTemplate savedTemplate);

    void BeginNewTemplateDraft();

    Task RefreshActiveProfilePreviewAsync();
}
