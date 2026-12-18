// Quillion plugin: Get apps. Installs games and apps from their makers, checked before they run (the engine is GetApps.cs in Quillion).
using System.Windows.Controls;
using Quillion;
using Quillion.Kit;

namespace QuillionGetApps
{
    public partial class GetAppsPlugin : KitPlugin
    {
        StackPanel body;
        public override void Show(string id, StackPanel to) { body = to; ShowGetApps(); }
        public override void Leave(string id) { if (body != null) GetAppsLeave(); }
        public override void Test(System.Action<string, bool> ok) { GetAppsTest(ok, wait); }
    }
}
