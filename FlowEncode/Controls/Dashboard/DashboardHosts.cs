using System.Threading.Tasks;

namespace FlowEncode.Controls.Dashboard;

internal interface IDashboardViewHost
{
    void NavigateToShellSection(string tag);

    Task LaunchVsScopeAsync();
}
