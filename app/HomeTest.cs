// Quillion V2 - checks of the Home blocks. Called from the profile test (--profiletest): the lines are in HomeTestLog,
// in the same "ok   name" / "FAIL name" form as the rest of profile.txt, so the caller adds HomeTestLog.ToString() to its report.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Pulse
{
    public partial class PulseApp
    {
        internal readonly StringBuilder HomeTestLog = new StringBuilder();
        /// The result lines of HomeTests, read by the profile test.
        string homeTestReport = "";

        void HomeTests()
        {
            HomeTestLog.Length = 0;
            Action<string, bool> ok = (n, c) => HomeTestLog.AppendLine((c ? "ok   " : "FAIL ") + n);
            var keys = new[] { "homeBlocks", "homeHello", "homeMusic", "avatarDisplay" };
            var saved = keys.Select(k => Settings.Get(k)).ToArray();
            try
            {
                string all = string.Join(",", HbDefs.Select(d => d[0] + ":1").ToArray());
                ok("home blocks: empty text is the old order, all visible", HbWrite(HbParse("")) == all && HbWrite(HbParse(null)) == all);
                var l = HbParse("tiles:1,health:0,bogus:1,tiles:0,,hello");
                ok("home blocks: unknown ids are dropped", l.All(p => HbDefs.Any(d => d[0] == p.Id)));
                ok("home blocks: a double id counts once, the first one", l.Count(p => p.Id == "tiles") == 1 && l[0].Id == "tiles" && l[0].On);
                ok("home blocks: saved order and hidden stay", l[1].Id == "health" && !l[1].On && l[2].Id == "hello" && l[2].On);
                ok("home blocks: none is lost", l.Count == HbDefs.Length && HbDefs.All(d => l.Any(p => p.Id == d[0])));
                var n = HbParse("pc:0");
                ok("home blocks: new ones come at the end, visible", n[0].Id == "pc" && !n[0].On && n.Skip(1).All(p => p.On) && n[1].Id == "hello" && n.Last().Id == "music");
                ok("home blocks: write then parse gives the same", HbWrite(HbParse(HbWrite(l))) == HbWrite(l));

                // the real page
                Settings.SetMem("homeBlocks", null); Settings.SetMem("homeHello", null); Settings.SetMem("homeMusic", null); Settings.SetMem("avatarDisplay", "Milo");
                ShowHome();
                var stack = E<StackPanel>("HomeStack"); var left = E<StackPanel>("HbLeft");
                Func<string, int> at = nm => stack.Children.IndexOf(E<UIElement>(nm));
                ok("home: the old order without a setting", at("HbHello") == 0 && at("HbHealth") == 1 && at("HbGraph") == 2 && at("HbTiles") == 3 && at("HbCols") == 4 && left.Children.IndexOf(E<UIElement>("HbReco")) == 0);
                ok("home: everything is visible without a setting", HbDefs.All(d => E<FrameworkElement>(d[2]).Visibility == Visibility.Visible));
                // a picture of the Home blocks card in Settings (for the update video)
                string look0 = Settings.Get("look"), corners0 = Settings.Get("corners"), accent0 = Settings.Get("accent"), layout0 = Settings.Get("layout");
                try
                {
                    Settings.SetMem("look", null); Settings.SetMem("corners", null); Settings.SetMem("accent", null); Settings.SetMem("layout", null); ApplyLook(); ApplyLayout(); // the normal look, as a new person sees it
                    ShowPage("Settings"); Pause(0.3); var rows = E<StackPanel>("HbRows"); var sv = E<ScrollViewer>("PageSettings"); sv.UpdateLayout(); sv.ScrollToVerticalOffset(Math.Max(0, rows.TranslatePoint(new Point(0, 0), (UIElement)sv.Content).Y - 120)); Pause(0.4); Shot("home_blocks_settings"); sv.ScrollToVerticalOffset(0);
                }
                catch { }
                finally { Settings.SetMem("look", look0); Settings.SetMem("corners", corners0); Settings.SetMem("accent", accent0); Settings.SetMem("layout", layout0); try { ApplyLook(); ApplyLayout(); ShowHome(); Pause(0.2); } catch { } }
                Settings.SetMem("homeBlocks", "tiles:1,health:0,hello:1,graph:1,you:1,reco:1,pc:1,music:1"); HbApply();
                ok("home: the order really changes", at("HbTiles") < at("HbHello") && at("HbHello") < at("HbGraph") && at("HbGraph") < at("HbCols"));
                ok("home: a column changes its order", left.Children.IndexOf(E<UIElement>("HomeYou")) == 0 && left.Children.IndexOf(E<UIElement>("HbReco")) == 1);
                ok("home: a hidden block is collapsed", E<FrameworkElement>("HbHealth").Visibility == Visibility.Collapsed && E<FrameworkElement>("HbTiles").Visibility == Visibility.Visible);
                Settings.SetMem("homeBlocks", "hello:1,health:1,graph:1,tiles:1,reco:0,you:0,pc:0,music:0"); HbApply();
                ok("home: the columns are gone when all of them are hidden", E<FrameworkElement>("HbCols").Visibility == Visibility.Collapsed);
                Settings.SetMem("homeBlocks", null); Settings.SetMem("homeMusic", "0"); HbApply();
                ok("home: the old homeMusic switch still hides the music", E<FrameworkElement>("HomeMusic").Visibility == Visibility.Collapsed && !HbOn("music"));
                Settings.SetMem("homeMusic", null);
                Settings.SetMem("homeBlocks", string.Join(",", HbDefs.Select(d => d[0] + ":0").ToArray())); HbApply();
                ok("home: never empty, the hello block stays", E<FrameworkElement>("HbHello").Visibility == Visibility.Visible && HbDefs.Count(d => E<FrameworkElement>(d[2]).Visibility == Visibility.Visible) == 1);

                // hello block
                Settings.SetMem("homeBlocks", null); HbApply();
                var t = new DateTime(2026, 12, 22, 9, 5, 7); HelloFill(t);
                ok("hello: the greeting has the name", E<TextBlock>("HelloLine").Text == Greeting.Hello(9, "Milo") && E<TextBlock>("HelloLine").Text.Contains("Milo"));
                Settings.SetMem("avatarDisplay", null); HelloFill(t);
                ok("hello: no name set means no name (not the placeholder Gamer)", E<TextBlock>("HelloLine").Text == "Good morning." && HelloName() == "");
                Settings.SetMem("avatarDisplay", ""); HelloFill(t);
                ok("hello: an empty name is no name", E<TextBlock>("HelloLine").Text == "Good morning.");
                Settings.SetMem("avatarDisplay", "Gamer"); HelloFill(t);
                ok("hello: a name typed by the owner is kept, also Gamer", E<TextBlock>("HelloLine").Text == "Good morning, Gamer.");
                Settings.SetMem("avatarDisplay", "Milo"); HelloFill(t);
                ok("hello: the date line", E<TextBlock>("HelloDate").Text == Greeting.DateLine(t));
                var ck = E<TextBlock>("HelloClock").Inlines.OfType<Run>().ToList();
                ok("hello: the clock shows hours and minutes, small seconds", ck.Count == 2 && ck[0].Text == "09:05" && ck[1].Text == ":07");
                ok("hello: the clock runs while Home is open", helloTimer != null && helloTimer.IsEnabled);
                Settings.SetMem("homeHello", "0"); HbApply();
                ok("hello: the switch turns it off and stops the clock", E<FrameworkElement>("HbHello").Visibility == Visibility.Collapsed && helloTimer == null);
                Settings.SetMem("homeHello", null); HbApply();
                ok("hello: and on again", E<FrameworkElement>("HbHello").Visibility == Visibility.Visible && helloTimer != null);
                HomeLeave();
                ok("hello: the clock is stopped after HomeLeave", helloTimer == null);
            }
            catch (Exception ex) { HomeTestLog.AppendLine("FAIL home tests: " + ex); }
            finally
            {
                for (int i = 0; i < keys.Length; i++) Settings.SetMem(keys[i], saved[i]);
                try { HomeLeave(); HbApply(); if (curPage == "Dashboard") ShowHome(); } catch { }
                homeTestReport = HomeTestLog.ToString();
            }
        }
    }
}
