using System.Threading.Tasks;
using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.ViewModels;

namespace FlowEncode.Controls.Templates;

internal interface ITemplatesViewHost
{
    void SetOverviewTemplateSelection(TemplateLibraryItemViewModel? templateItem);

    void SetSavedTemplateQuickSelection(SavedTemplate? template);

    Task OpenVapourSynthScriptTemplateAsync(VapourSynthUserScriptTemplate template);

    Task InsertVapourSynthUserSnippetAsync(VapourSynthUserSnippet snippet);

    Task NotifyVapourSynthUserLibraryChangedAsync();
}
