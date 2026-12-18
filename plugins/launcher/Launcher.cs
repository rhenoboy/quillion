// Quillion - launcher: finds the apps and games on this PC (Start menu, Steam, Epic) and starts them.
// "Boost & play" frees RAM and switches to best performance first, so the game gets as much memory as possible.
// Everything starts as the signed-in user (never as administrator) and nothing is sent anywhere.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Pulse;
using Quillion;
using Quillion.Kit;

namespace QuillionLauncher
{
    public partial class LauncherPlugin : KitPlugin
    {
        List<LaunchItem> lnItems;
        string lnFilter = "all";
        bool lnScanning;

        void WireLauncher()
        {
            E<Button>("LnScan").Click += (s, e) => ScanApps();
            foreach (var f in new[] { "all", "games", "apps" })
            {
                string flt = f;
                E<Button>("LnFilter_" + f).Click += (s, e) => { lnFilter = flt; RenderLauncher(); };
            }
            E<TextBox>("LnSearch").TextChanged += (s, e) => RenderLauncher();
        }

        void ScanApps()
        {
            if (lnScanning) return;
            lnScanning = true;
            E<TextBlock>("LnState").Text = "Looking for apps and games...";
            Bg("App scan", () => AppScanner.Scan(), list =>
            {
                lnScanning = false;
                lnItems = list;
                E<TextBlock>("LnState").Text = list.Count(i => i.Game) + " games and " + list.Count(i => !i.Game) + " apps found.";
                RenderLauncher();
            });
        }

        void RenderLauncher()
        {
            if (lnItems == null) return;
            foreach (var f in new[] { "all", "games", "apps" }) SetButtonActive("LnFilter_" + f, f == lnFilter);
            string q = E<TextBox>("LnSearch").Text.Trim();
            var shown = lnItems.Where(i => (lnFilter == "all" || (lnFilter == "games") == i.Game) && (q == "" || i.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            var panel = E<WrapPanel>("LnList");
            panel.Children.Clear();
            foreach (var it in shown) panel.Children.Add(LaunchTile(it));
            E<TextBlock>("LnEmpty").Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            // recently played (names, newest first)
            var recent = (Settings.Get("lnRecent") ?? "").Split(new[] { '\u001f' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(n => lnItems.FirstOrDefault(i => i.Name == n)).Where(i => i != null).Take(6).ToList();
            var rp = E<WrapPanel>("LnRecent");
            rp.Children.Clear();
            foreach (var it in recent) rp.Children.Add(LaunchTile(it));
            E<FrameworkElement>("LnRecentCard").Visibility = recent.Count > 0 && q == "" ? Visibility.Visible : Visibility.Collapsed;
        }

        FrameworkElement LaunchTile(LaunchItem it)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            FrameworkElement icon = it.Icon != null
                ? (FrameworkElement)new Image { Source = it.Icon, Width = 32, Height = 32 }
                : new TextBlock { Text = it.Game ? "\uE7FC" : "\uE737", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 24, Width = 32, TextAlignment = TextAlignment.Center, Foreground = (Brush)win.FindResource("AccentText") };
            icon.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(icon);
            var text = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = it.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = it.Name });
            text.Children.Add(new TextBlock { Text = (it.Game ? "Game · " : "") + it.Source, FontSize = 11, Foreground = (Brush)win.FindResource("SubText") });
            Grid.SetColumn(text, 1); grid.Children.Add(text);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            var play = new Button { Style = (Style)win.FindResource("Primary"), Content = "Play", Padding = new Thickness(14, 5, 14, 5) };
            play.Click += (s, e) => Launch(it, false);
            buttons.Children.Add(play);
            if (it.Game)
            {
                var boost = new Button { Style = (Style)win.FindResource("Ghost"), Content = "⚡ Boost & play", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Frees RAM and switches to best performance first, then starts the game" };
                boost.Click += (s, e) => Launch(it, true);
                buttons.Children.Add(boost);
                if (Lossless.Installed)
                {
                    var fg = new Button { Style = (Style)win.FindResource("Ghost"), Content = "🎞️", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Boost & play with Frame Gen (Lossless Scaling turns on when the game is in front)" };
                    fg.Click += (s, e) => { Launch(it, true); FrameGenSoon(null); };
                    buttons.Children.Add(fg);
                }
            }
            var stack = new StackPanel();
            stack.Children.Add(grid); stack.Children.Add(buttons);
            return new Border { Style = (Style)win.FindResource("Card"), Width = 285, Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 10, 10), Child = stack };
        }

        /// Starts an app or game as the signed-in user. With boost: free RAM + best performance first.
        void Launch(LaunchItem it, bool boost)
        {
            var recent = (Settings.Get("lnRecent") ?? "").Split(new[] { '\u001f' }, StringSplitOptions.RemoveEmptyEntries).Where(n => n != it.Name).ToList();
            recent.Insert(0, it.Name);
            Settings.Set("lnRecent", string.Join("\u001f", recent.Take(12)));
            Action go = () =>
            {
                try { Discord.Uri(it.Target); Log("Starting " + it.Name + "...", "ok"); }
                catch (Exception ex) { Log("Could not start " + it.Name + ": " + ex.Message, "warn"); }
            };
            if (!boost) { go(); RenderLauncher(); return; }
            var done = Q.Boost();
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            t.Tick += (s, e) => { t.Stop(); go(); };
            t.Start();
            RenderLauncher();
        }
    }
}
