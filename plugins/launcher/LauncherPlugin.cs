// Quillion plugin: Launcher. All apps and games on this PC in one place, with Boost & play.
using System.Windows.Controls;
using Quillion;
using Quillion.Kit;

namespace QuillionLauncher
{
    public partial class LauncherPlugin : KitPlugin
    {
        public override void Start() { LoadPage("launcher"); WireLauncher(); }
        public override void Show(string id, StackPanel body)
        {
            var old = page.Parent as Panel; if (old != null) old.Children.Remove(page);
            body.Children.Add(page); if (lnItems == null) ScanApps(); else RenderLauncher();
        }
        public override void Test(System.Action<string, bool> ok)
        {
            ok("launcher: its page is there", E<Button>("LnScan") != null && E<WrapPanel>("LnList") != null);
        }
    }
}
