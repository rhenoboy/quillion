// Quillion plugin: Game colors. More colour in grey games: a colour filter of Windows over the screen while a game is in front.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Pulse;
using Quillion;
using Quillion.Kit;

namespace QuillionColors
{
    public partial class ColorsPlugin : KitPlugin
    {
        StackPanel body; GameInfo curGame; bool testing;
        public override void Start()
        {
            StartGameColors();
            if (!Q.Hotkey('K', ColHotkey)) Log("Hotkey Ctrl+Shift+K (Game colors) is already used by another app.", "warn");
        }
        public override void Show(string id, StackPanel to) { body = to; ShowGameColors(); }
        public override void Leave(string id) { if (body != null) GameColorsLeave(); }
        public override bool WatchGames { get { return Q.Get("colMode") != null || !string.IsNullOrEmpty(Q.Get("colGames")); } }
        public override void GameChanged(string game) { if (testing) return; curGame = Q.App.PlugGameInfo; ColUpdate(); ColGamesUi(); }
        public override void Closing() { ScreenColor.Stop(); }
        public override void Test(Action<string, bool> ok)
        {
            testing = true;
            try
            {
                GameColorsTest(ok);
                Settings.SetMem("colLook", "1.35,1.05,0,0"); Settings.SetMem("colMode", "game"); var gk = curGame; curGame = new GameInfo { Name = "Roblox", Pid = 1, Foreground = false };
                Open("Colors"); wait(0.4); ok("Game colors page", colPreview != null && colPreview.Source != null && Below(E<ScrollViewer>("PageColors")).OfType<Button>().Any(b => AutomationProperties.GetName(b) == "Look Vivid")); Shot("colors");
                curGame = new GameInfo { Name = "Roblox", Pid = 1, Foreground = false }; ColGamesUi(); // the real game watch must not change the pretend game
                Below(E<ScrollViewer>("PageColors")).OfType<Button>().First(b => (b.Content as string ?? "").StartsWith("Use this look for")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); ok("a look for Roblox", ColGames().ContainsKey("Roblox"));
                colSliders["Colour"].Value = 1.6; ok("slider changes the look", Math.Abs(ColMain.Sat - 1.6) < 0.01); E<ScrollViewer>("PageColors").ScrollToBottom(); wait(0.3); Shot("colors_more");
                curGame = gk; Settings.SetMem("colGames", null); Settings.SetMem("colMode", null); ColUpdate(); ok("colors: screen untouched in tests", ScreenColor.Test);
            }
            finally { testing = false; }
        }
    }
}
