using System.Threading.Tasks;

namespace FlowEncode.Controls.Overview;

internal interface IOverviewViewHost
{
    Task<bool> PersistSettingsAsync(bool refreshTemplateLibrary);

    Task OpenInVsScopeAsync(string? filePath, int? frame = null, bool autoPreview = false);
}
