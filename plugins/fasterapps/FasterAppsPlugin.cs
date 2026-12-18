// Quillion plugin: Faster apps. Discord, Steam, browsers and more start lighter, and other apps calm down while you play.
using System.Windows.Controls;
using Quillion;
using Quillion.Kit;

namespace QuillionFasterApps
{
    public partial class FasterAppsPlugin : KitPlugin
    {
        StackPanel body;
        public override void Start() { StartFasterApps(); }
        public override void Show(string id, StackPanel to) { body = to; ShowFasterApps(); }
        public override void Leave(string id) { if (body != null) FasterAppsLeave(); }
        public override bool WatchGames { get { return CalmWanted || calmNow; } }
        public override void GameChanged(string game) { CalmUpdate(); }
        public override void Closing() { CalmStop(); }
        public override void Test(System.Action<string, bool> ok) { FasterAppsTest(System.IO.Path.GetTempPath(), ok, wait); }
    }
}
