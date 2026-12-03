using System.Threading.Tasks;
using FlowEncode.Application;

namespace FlowEncode.Controls.Templates;

internal interface ITemplatesViewHost
{
    Task OpenVapourSynthScriptTemplateAsync(VapourSynthUserScriptTemplate template);

    Task InsertVapourSynthUserSnippetAsync(VapourSynthUserSnippet snippet);

    Task NotifyVapourSynthUserLibraryChangedAsync();
}
