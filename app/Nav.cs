// Quillion - navigation: 8 main categories, each with its own sub-tabs (a sliding pill shows where you are).
// To add a page: add its ScrollViewer "Page<Name>" + hidden "Nav<Name>" in main.xaml, then one line in Groups and Tabs below.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Pulse
{
    public partial class PulseApp
    {
        /// Category name, then its pages (the first one opens by default).
        static readonly string[][] Groups =
        {
            new[] { "Home", "Dashboard" },
            new[] { "Optimize", "Performance", "Laptop", "Memory", "Cleanup", "Startup" },
            new[] { "Gaming", "Game", "Ping", "Overlay", "Crosshair", "Colors", "Lyrics" },
            new[] { "Apps", "Launcher", "Get", "Fast", "Planner", "Music", "Discord" },
            new[] { "Tools", "Tools", "Activity" },
            new[] { "Plugins", "Plugins" },
            new[] { "Chat", "Chat" },
            new[] { "Profile", "Profile" },
            new[] { "Settings", "Settings", "Support", "Team" },
        };
        /// Sub-tab label + icon per page.
        static readonly Dictionary<string, string[]> Tabs = new Dictionary<string, string[]>
        {
            { "Performance", new[] { "PC", "" } }, { "Laptop", new[] { "Laptop", "" } }, { "Memory", new[] { "RAM", "" } },
            { "Cleanup", new[] { "Junk files", "" } }, { "Startup", new[] { "Startup apps", "" } },
            { "Game", new[] { "Game Boost", "" } }, { "Overlay", new[] { "FPS Overlay", "" } }, { "Crosshair", new[] { "Crosshair", "\uE710" } }, { "Fast", new[] { "Faster apps", "\uEC4A" } }, { "Get", new[] { "Get apps", "\uE896" } }, { "Plugins", new[] { "Plugins", "\uEA86" } }, { "Colors", new[] { "Game colors", "\uE790" } }, { "Lyrics", new[] { "Lyrics", "\uE720" } }, { "Launcher", new[] { "Launcher", "\uE7FC" } }, { "Planner", new[] { "Planner", "\uE787" } },
            { "Music", new[] { "Spotify", "" } }, { "Discord", new[] { "Discord", "" } },
            { "Tools", new[] { "Tools", "" } }, { "Activity", new[] { "Activity log", "" } },
            { "Settings", new[] { "Settings", "\uE713" } }, { "Profile", new[] { "Profile", "\uE77B" } }, { "Support", new[] { "Support", "\uE8BD" } }, { "Team", new[] { "Team", "\uE83D" } },
        };

        string curGroup, curPage = "Dashboard";
        readonly Dictionary<string, string> lastPage = new Dictionary<string, string>();
        readonly Dictionary<string, RadioButton> tabButtons = new Dictionary<string, RadioButton>();
        bool tabScrollReady;

        /// With many tabs (plugins) the row is wider than the window: it scrolls with the mouse wheel and the arrows.
        void TabScrollSetup()
        {
            if (tabScrollReady) return; tabScrollReady = true;
            var sv = E<ScrollViewer>("TabScroll"); Button left = E<Button>("TabLeft"), right = E<Button>("TabRight");
            Action arrows = () =>
            {
                bool more = sv.ScrollableWidth > 1;
                left.Visibility = more ? Visibility.Visible : Visibility.Collapsed; right.Visibility = left.Visibility;
                left.IsEnabled = sv.HorizontalOffset > 1; right.IsEnabled = sv.HorizontalOffset < sv.ScrollableWidth - 1;
            };
            sv.ScrollChanged += (s, e) => arrows();
            sv.SizeChanged += (s, e) => arrows();
            sv.PreviewMouseWheel += (s, e) => { if (sv.ScrollableWidth <= 1) return; sv.ScrollToHorizontalOffset(sv.HorizontalOffset - e.Delta); e.Handled = true; };
            left.Click += (s, e) => sv.ScrollToHorizontalOffset(sv.HorizontalOffset - Math.Max(120, sv.ViewportWidth * 0.6));
            right.Click += (s, e) => sv.ScrollToHorizontalOffset(sv.HorizontalOffset + Math.Max(120, sv.ViewportWidth * 0.6));
        }
        /// The open tab is always fully in view.
        void TabIntoView(RadioButton tb)
        {
            var sv = E<ScrollViewer>("TabScroll"); if (sv == null || tb == null || tb.ActualWidth <= 0) return;
            double x = tb.TranslatePoint(new Point(0, 0), E<StackPanel>("TabRow")).X;
            if (x < sv.HorizontalOffset) sv.ScrollToHorizontalOffset(Math.Max(0, x - 24));
            else if (x + tb.ActualWidth > sv.HorizontalOffset + sv.ViewportWidth) sv.ScrollToHorizontalOffset(x + tb.ActualWidth - sv.ViewportWidth + 24);
        }
        bool syncingNav;
        int pageDir; // -1 / +1 = sideways between sub-tabs, 0 = new category

        static string[] GroupOf(string page) { return Groups.First(g => g.Skip(1).Contains(page)); }

        void WireNav()
        {
            foreach (var p in Pages) Grid.SetRow(E<FrameworkElement>("Page" + p), 1);
            foreach (var g in Groups)
            {
                var grp = g;
                var rb = E<RadioButton>("Grp" + grp[0]);
                navLabels[rb] = (string)rb.Content;
                rb.Checked += (s, e) =>
                {
                    if (layoutMode == "Top" || layoutMode == "Bottom") ApplyNavLabels();
                    if (syncingNav) return;
                    string target;
                    if (!lastPage.TryGetValue(grp[0], out target) || !Pages.Contains(target)) target = grp.Skip(1).FirstOrDefault(Pages.Contains) ?? "Plugins"; // a page of a plugin that is not there is skipped
                    E<RadioButton>("Nav" + target).IsChecked = true;
                };
            }
        }

        /// Called by ShowPage: lights up the category, rebuilds the sub-tabs and slides the pill.
        void SyncNav(string page)
        {
            var g = GroupOf(page);
            var oldGroup = GroupOf(curPage);
            pageDir = g == oldGroup && page != curPage ? Math.Sign(Array.IndexOf(g, page) - Array.IndexOf(g, curPage)) : 0;
            curPage = page;
            lastPage[g[0]] = page;
            syncingNav = true;
            try
            {
                E<RadioButton>("Grp" + g[0]).IsChecked = true;
                int shown = g.Skip(1).Count(Pages.Contains);
                bool newStrip = curGroup != g[0] || shown > 1 && !tabButtons.ContainsKey(page);
                curGroup = g[0];
                var strip = E<Border>("SubTabs"); TabScrollSetup();
                if (newStrip)
                {
                    var row = E<StackPanel>("TabRow");
                    row.Children.Clear(); tabButtons.Clear();
                    foreach (var p in g.Skip(1))
                    {
                        string pg = p;
                        if (!Pages.Contains(p)) continue; // from a plugin that is not added
                        if (p == "Team" && page != "Team" && !TeamSignedIn) continue; // only the team sees this tab
                        var tb = new RadioButton { Style = (Style)win.FindResource("Tab"), Content = Tabs.ContainsKey(p) ? Tabs[p][0] : p, Tag = Tabs.ContainsKey(p) ? Tabs[p][1] : "" };
                        tb.Checked += (s, e) => { if (!syncingNav) E<RadioButton>("Nav" + pg).IsChecked = true; };
                        tabButtons[p] = tb;
                        row.Children.Add(tb);
                    }
                    strip.Visibility = shown > 1 ? Visibility.Visible : Visibility.Collapsed;
                    if (Motion && strip.Visibility == Visibility.Visible)
                        strip.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
                }
                RadioButton cur;
                if (tabButtons.TryGetValue(page, out cur)) cur.IsChecked = true;
                if (strip.Visibility == Visibility.Visible)
                {
                    bool animate = !newStrip;
                    win.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => MovePill(page, animate)));
                }
            }
            finally { syncingNav = false; }
        }

        void MovePill(string page, bool animate)
        {
            RadioButton tb;
            if (!tabButtons.TryGetValue(page, out tb) || tb.ActualWidth <= 0) return;
            TabIntoView(tb);
            var pill = E<Border>("TabPill");
            var tt = (TranslateTransform)pill.RenderTransform;
            double x = tb.TranslatePoint(new Point(0, 0), E<StackPanel>("TabRow")).X;
            pill.Height = tb.ActualHeight;
            if (!animate || !Motion)
            {
                tt.BeginAnimation(TranslateTransform.XProperty, null); pill.BeginAnimation(FrameworkElement.WidthProperty, null);
                tt.X = x; pill.Width = tb.ActualWidth;
                return;
            }
            var ease = new BackEase { Amplitude = 0.22, EasingMode = EasingMode.EaseOut };
            var d = new Duration(TimeSpan.FromMilliseconds(380));
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, d) { EasingFunction = ease });
            pill.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(tb.ActualWidth, d) { EasingFunction = ease });
        }
    }
}
