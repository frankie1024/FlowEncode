using System.Threading.Tasks;

namespace FlowEncode.Controls.Overview;

internal interface IOverviewViewHost
{
    Task<bool> PersistSettingsAsync(bool refreshTemplateLibrary);
}
