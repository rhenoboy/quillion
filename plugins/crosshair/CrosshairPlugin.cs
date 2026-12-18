// Quillion plugin: Crosshair. Your own crosshair on top of every game, with a profile per game and Ctrl+Shift+X.
using System.Linq;
using System.Windows.Controls;
using Pulse;
using Quillion;
using Quillion.Kit;

namespace QuillionCrosshair
{
    public partial class CrosshairPlugin : KitPlugin
    {
        GameInfo curGame;
        public override void Start()
        {
            LoadPage("crosshair"); WireCrosshair();
            if (!Q.Hotkey('X', CrosshairHotkey)) Log("Hotkey Ctrl+Shift+X is already used by another app.", "warn");
        }
        public override void Show(string id, StackPanel body)
        {
            var old = page.Parent as Panel; if (old != null) old.Children.Remove(page);
            body.Children.Add(page); BuildXhProfiles(); BuildXhScreens();
        }
        public override bool WatchGames { get { return crosshair != null && Q.Get("xhAuto") != "0" && !string.IsNullOrEmpty(Q.Get("xhProfiles")); } }
        public override void GameChanged(string game) { curGame = Q.App.PlugGameInfo; CrosshairOnGame(); }
        public override void Closing() { if (crosshair != null) crosshair.Close(); }
        public override void Test(System.Action<string, bool> ok)
        {
            ok("crosshair: its page is there", E<Canvas>("XhPreview") != null && E<WrapPanel>("XhColorList").Children.Count >= 7);
        }
    }
}
