// Quillion V2 - the blocks of the Home page: order, hide, the hello block with the live clock, and the settings rows for it.
// main.xaml is loaded without x:Class, so it cannot name event handlers: everything is wired from here (HbWire, called by ShowHome).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace Pulse
{
    public partial class PulseApp
    {
        // id, name in Settings, name of the element on the page. The order here is the old Home.
        static readonly string[][] HbDefs = {
            new[] { "hello", "Greeting and clock", "HbHello" }, new[] { "health", "PC health", "HbHealth" }, new[] { "graph", "Processor graph", "HbGraph" },
            new[] { "tiles", "Numbers", "HbTiles" }, new[] { "reco", "What you can do", "HbReco" }, new[] { "you", "Your card and chat", "HomeYou" },
            new[] { "pc", "This PC", "HbPc" }, new[] { "music", "Spotify", "HomeMusic" } };

        class HbPart { public string Id; public bool On; }

        static bool HbLeftCol(string id) { return id == "reco" || id == "you"; }
        static bool HbRightCol(string id) { return id == "pc" || id == "music"; }

        /// "hello:1,tiles:0": keeps your order, drops what is unknown or double, puts what is new at the end (visible). Empty text is the old Home.
        static List<HbPart> HbParse(string s)
        {
            var l = new List<HbPart>();
            foreach (var p in (s ?? "").Split(','))
            {
                var f = p.Split(':'); string id = f[0].Trim().ToLowerInvariant();
                if (HbDefs.Any(d => d[0] == id) && !l.Any(x => x.Id == id)) l.Add(new HbPart { Id = id, On = !(f.Length > 1 && f[1].Trim() == "0") });
            }
            foreach (var d in HbDefs) if (!l.Any(x => x.Id == d[0])) l.Add(new HbPart { Id = d[0], On = true });
            return l;
        }

        static string HbWrite(List<HbPart> l) { return string.Join(",", l.Select(p => p.Id + ":" + (p.On ? "1" : "0")).ToArray()); }

        /// What really shows: the old switches (homeHello, homeMusic) count too, and Home is never empty.
        List<HbPart> HbEffective()
        {
            var l = HbParse(Settings.Get("homeBlocks"));
            foreach (var p in l)
            {
                if (p.Id == "hello" && S("homeHello", "1") == "0") p.On = false;
                if (p.Id == "music" && Settings.Get("homeMusic") == "0") p.On = false;
            }
            if (!l.Any(p => p.On)) l.First(p => p.Id == "hello").On = true;
            return l;
        }

        bool HbOn(string id) { return HbEffective().First(p => p.Id == id).On; }

        /// Puts the blocks in the saved order and hides the hidden ones. Safe to call at any time.
        void HbApply()
        {
            var stack = E<StackPanel>("HomeStack"); var left = E<StackPanel>("HbLeft"); var right = E<StackPanel>("HbRight"); var cols = E<Grid>("HbCols");
            if (stack == null || left == null || right == null || cols == null) return;
            var l = HbEffective();
            Func<string, FrameworkElement> el = id => E<FrameworkElement>(HbDefs.First(d => d[0] == id)[2]);
            var top = new List<UIElement>(); bool placed = false;
            foreach (var p in l)
            {
                if (HbLeftCol(p.Id) || HbRightCol(p.Id)) { if (!placed) { top.Add(cols); placed = true; } }
                else top.Add(el(p.Id));
            }
            stack.Children.Clear(); foreach (var u in top) stack.Children.Add(u);
            left.Children.Clear(); foreach (var p in l.Where(x => HbLeftCol(x.Id))) left.Children.Add(el(p.Id));
            right.Children.Clear(); foreach (var p in l.Where(x => HbRightCol(x.Id))) right.Children.Add(el(p.Id));
            foreach (var p in l) el(p.Id).Visibility = p.On ? Visibility.Visible : Visibility.Collapsed;
            cols.Visibility = l.Any(p => p.On && (HbLeftCol(p.Id) || HbRightCol(p.Id))) ? Visibility.Visible : Visibility.Collapsed;
            if (homeCard != null) { if (l.First(p => p.Id == "hello").On) { if (helloTimer == null) HelloStart(); } else HelloStop(); }
        }

        // ------------------------------------------------------------ the hello block
        DispatcherTimer helloTimer; // only while Home is open

        void HelloStart()
        {
            HelloStop();
            HelloFill(DateTime.Now);
            helloTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            helloTimer.Tick += (s, e) => { if (win.WindowState != WindowState.Minimized) HelloFill(DateTime.Now); }; // nobody sees it while minimized
            helloTimer.Start();
        }

        void HelloStop()
        {
            if (helloTimer == null) return;
            helloTimer.Stop(); helloTimer = null;
        }

        void HelloFill(DateTime now)
        {
            var line = E<TextBlock>("HelloLine"); var date = E<TextBlock>("HelloDate"); var clock = E<TextBlock>("HelloClock");
            if (line == null || date == null || clock == null) return;
            string hi = Greeting.Hello(now.Hour, HelloName()), day = Greeting.DateLine(now);
            if (line.Text != hi) line.Text = hi;
            if (date.Text != day) date.Text = day;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (clock.Inlines.Count != 2)
            {
                clock.Inlines.Clear();
                var small = new Run { FontSize = 16, FontWeight = FontWeights.Normal }; small.SetResourceReference(TextElement.ForegroundProperty, "Muted");
                clock.Inlines.Add(new Run()); clock.Inlines.Add(small);
            }
            ((Run)clock.Inlines.FirstInline).Text = now.ToString("HH:mm", inv);
            ((Run)clock.Inlines.LastInline).Text = now.ToString(":ss", inv);
        }

        // ------------------------------------------------------------ Settings: the rows
        bool hbWired;

        void HbWire()
        {
            if (hbWired || E<StackPanel>("HbRows") == null) return;
            hbWired = true;
            E<Button>("HbReset").Click += (s, e) => HbReset();
            var intro = E<ToggleButton>("HbIntroToggle");
            intro.Click += (s, e) => Settings.Set("introOn", intro.IsChecked == true ? "1" : "0");
            E<FrameworkElement>("PageSettings").IsVisibleChanged += (s, e) => { if ((bool)e.NewValue) HbSync(); };
            HbSync();
        }

        void HbSync()
        {
            E<ToggleButton>("HbIntroToggle").IsChecked = S("introOn", "1") != "0";
            var box = E<StackPanel>("HbRows"); box.Children.Clear();
            var l = HbEffective();
            for (int i = 0; i < l.Count; i++)
            {
                string id = l[i].Id; var row = new Grid { Margin = new Thickness(0, i == 0 ? 0 : 8, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                for (int c = 0; c < 3; c++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var name = new TextBlock { Text = HbDefs.First(d => d[0] == id)[1], FontSize = 14, VerticalAlignment = VerticalAlignment.Center }; row.Children.Add(name);
                int at = i;
                row.Children.Add(HbArrow("\uE70E", "Move up", 1, at > 0, () => HbMove(id, -1)));
                row.Children.Add(HbArrow("\uE70D", "Move down", 2, at < l.Count - 1, () => HbMove(id, 1)));
                var sw = new ToggleButton { Style = (Style)win.FindResource("Switch"), IsChecked = l[i].On, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0), ToolTip = "Show or hide this block" };
                AutomationProperties.SetName(sw, "Show " + name.Text); Grid.SetColumn(sw, 3);
                sw.Click += (s, e) => HbSet(id, sw.IsChecked == true);
                row.Children.Add(sw); box.Children.Add(row);
            }
        }

        Button HbArrow(string glyph, string tip, int col, bool enabled, Action run)
        {
            var b = new Button { Style = (Style)win.FindResource("Ghost"), Content = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(8, 0, 0, 0), IsEnabled = enabled, ToolTip = tip };
            AutomationProperties.SetName(b, tip); Grid.SetColumn(b, col);
            b.Click += (s, e) => run();
            return b;
        }

        void HbMove(string id, int by)
        {
            var l = HbParse(Settings.Get("homeBlocks")); int i = l.FindIndex(p => p.Id == id), j = i + by;
            if (i < 0 || j < 0 || j >= l.Count) return;
            var t = l[i]; l[i] = l[j]; l[j] = t;
            Settings.Set("homeBlocks", HbWrite(l)); HbChanged(false);
        }

        void HbSet(string id, bool on)
        {
            var l = HbParse(Settings.Get("homeBlocks")); l.First(p => p.Id == id).On = on;
            Settings.Set("homeBlocks", HbWrite(l));
            if (id == "hello") Settings.Set("homeHello", on ? "1" : "0");
            if (id == "music") Settings.Set("homeMusic", on ? null : "0");
            HbChanged(id == "music");
        }

        void HbReset()
        {
            Settings.Set("homeBlocks", null); Settings.Set("homeHello", null); Settings.Set("homeMusic", null);
            HbChanged(true);
        }

        void HbChanged(bool music)
        {
            HbApply(); HbSync();
            if (music && homeCard != null) HomeMusicBuild();
        }
    }
}
