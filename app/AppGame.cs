// Quillion - Game Boost: detects the game, analyses what slows it down and tunes the laptop for it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Ellipse = System.Windows.Shapes.Ellipse;

namespace Pulse
{
    public partial class PulseApp
    {
        class GbCheck { public string Level, Title, Detail, Fix, FixLabel; public int Weight; }
        class GbData
        {
            public bool HasBattery, OnAc;
            public string Overlay, Priority;
            public bool GpuHigh;
            public double AvailPct;
            public ulong Avail;
            public List<ProcGroup> Hogs = new List<ProcGroup>();
        }

        List<GameInfo> games = new List<GameInfo>();
        GameInfo curGame;
        List<GbCheck> lastChecks;
        GbData lastData;
        DispatcherTimer gameTimer;
        int autoBoostPid, gpuCount = 1;
        bool gameScanning;

        void WireGame()
        {
            E<Button>("BtnGbAnalyze").Click += (s, e) => ScanGames(true);
            E<Button>("BtnGbBoost").Click += (s, e) => BoostGame();
            E<Button>("BtnGbRestore").Click += (s, e) => RestoreBoost(true);
            E<Button>("BtnDashGame").Click += (s, e) => E<RadioButton>("NavGame").IsChecked = true;
            var auto = E<ToggleButton>("GbAuto");
            auto.IsChecked = Settings.Get("gbAuto") == "1";
            auto.Click += (s, e) =>
            {
                Settings.Set("gbAuto", auto.IsChecked == true ? "1" : "0");
                Log(auto.IsChecked == true ? "Auto-boost on: Quillion tunes your laptop as soon as a game starts." : "Auto-boost off.", "ok");
                if (auto.IsChecked == true) GameWatchTick();
            };
        }

        void StartGameWatcher()
        {
            gameTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(6) };
            gameTimer.Tick += (s, e) => GameWatchTick();
            gameTimer.Start();
            GameWatchTick();
        }

        void GameWatchTick()
        {
            if (gameScanning) return;
            bool auto = Settings.Get("gbAuto") == "1";
            bool xhProfiles = crosshair != null && Settings.Get("xhAuto") != "0" && !string.IsNullOrEmpty(Settings.Get("xhProfiles"));
            bool colors = Settings.Get("colMode") != null || !string.IsNullOrEmpty(Settings.Get("colGames")) || CalmWanted || Settings.Get("noScan") == "1";
            if (win.WindowState == WindowState.Minimized && !auto && !xhProfiles && !colors) return;
            gameScanning = true;
            Task.Run(() => Games.Detect()).ContinueWith(t => win.Dispatcher.BeginInvoke(new Action(() =>
            {
                gameScanning = false;
                if (!t.IsFaulted) OnGamesDetected(t.Result, false);
            })));
        }

        void ScanGames(bool analyze)
        {
            Bg("Game scan", () => Games.Detect(), list => OnGamesDetected(list, analyze));
        }

        void OnGamesDetected(List<GameInfo> list, bool analyze)
        {
            games = list;
            GameInfo keep = curGame == null ? null : list.FirstOrDefault(g => g.Pid == curGame.Pid);
            bool changed = (keep == null) != (curGame == null) || (keep == null && list.Count > 0);
            curGame = keep ?? list.FirstOrDefault();
            E<TextBlock>("DashGame").Text = curGame != null ? "Playing " + curGame.Name : "No game running";
            if (curGame != null) E<TextBlock>("SideSub").Text = "Playing " + curGame.Name;
            else if (changed) LoadAvatarUi();

            if (Settings.Get("gbAuto") == "1")
            {
                if (curGame != null && autoBoostPid != curGame.Pid) { autoBoostPid = curGame.Pid; SessionBoost(curGame); }
                else if (curGame == null && autoBoostPid != 0) { autoBoostPid = 0; RestoreBoost(false); }
            }
            CrosshairOnGame();
            ColUpdate(); ColGamesUi(); CalmUpdate(); ScanUpdate();
            FrameGenOnGame(curGame);
            bool visible = E<FrameworkElement>("PageGame").Visibility == Visibility.Visible;
            if (visible || analyze) RenderGameHero();
            if (analyze || (visible && changed)) Analyze();
        }

        void RenderGameHero()
        {
            var g = curGame;
            E<TextBlock>("GbKicker").Text = g == null ? "Looking for games" : g.Foreground ? "Now playing" : "Game detected";
            E<TextBlock>("GbGame").Text = g == null ? "No game running" : g.Name;
            E<TextBlock>("GbSub").Text = g == null
                ? "Start a game (Roblox, Minecraft, Fortnite, Steam games...) and Quillion finds it by itself. You can already press Analyze to check your laptop."
                : "Using " + Bytes(g.Ram) + " RAM" + (g.Foreground ? " - in front right now" : " - running in the background") + ". Press Boost to tune your laptop for it.";

            var card = E<Border>("GbGamesCard");
            var listPanel = E<WrapPanel>("GbGameList");
            listPanel.Children.Clear();
            card.Visibility = games.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var game in games)
            {
                var gm = game;
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
                sp.Children.Add(new TextBlock { Text = gm.Name, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
                var tile = Tile(sp, g != null && gm.Pid == g.Pid, gm.Name, () => { curGame = gm; RenderGameHero(); Analyze(); });
                tile.Padding = new Thickness(14, 8, 16, 8);
                listPanel.Children.Add(tile);
            }

            string tipsFor = g == null ? null : g.Name;
            E<TextBlock>("GbTipsTitle").Text = tipsFor == null ? "Tips for better FPS" : "Tips for " + tipsFor;
            var tips = E<StackPanel>("GbTips");
            tips.Children.Clear();
            foreach (var tip in new[] { UpscalerTip(tipsFor) }.Concat(Games.Tips(tipsFor)))
            {
                var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                var dot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(2, 6, 12, 0), VerticalAlignment = VerticalAlignment.Top };
                dot.SetResourceReference(Shape_Fill, "Accent");
                var tx = T(tip, 12.5, false, "Text");
                Grid.SetColumn(tx, 1);
                row.Children.Add(dot); row.Children.Add(tx);
                tips.Children.Add(row);
            }
        }
        static readonly DependencyProperty Shape_Fill = System.Windows.Shapes.Shape.FillProperty;

        void Analyze()
        {
            var g = curGame;
            Bg("Game analysis", () => Gather(g), d =>
            {
                lastData = d;
                lastChecks = BuildChecks(g, d);
                RenderChecks();
            });
        }

        GbData Gather(GameInfo g)
        {
            var d = new GbData();
            Native.SYSTEM_POWER_STATUS ps;
            if (Native.GetSystemPowerStatus(out ps)) { d.HasBattery = (ps.BatteryFlag & 128) == 0 && ps.BatteryLifePercent <= 100; d.OnAc = ps.ACLineStatus == 1; }
            d.Overlay = Native.GetOverlay();
            if (g != null)
            {
                try { using (var p = Process.GetProcessById(g.Pid)) d.Priority = p.PriorityClass.ToString(); }
                catch { d.Priority = "protected"; }
                try { d.GpuHigh = Games.GpuHigh(g.Path); } catch { }
            }
            var m = Native.Memory();
            d.Avail = m.ullAvailPhys;
            d.AvailPct = m.ullTotalPhys > 0 ? m.ullAvailPhys * 100.0 / m.ullTotalPhys : 100;
            try
            {
                d.Hogs = Ram.Top(16).Where(p => !p.Protected && !Games.Companions.Contains(p.Name)
                    && (g == null || !p.Name.Equals(g.Exe, StringComparison.OrdinalIgnoreCase)) && p.Bytes > (350L << 20)).Take(5).ToList();
            }
            catch { }
            return d;
        }

        List<GbCheck> BuildChecks(GameInfo g, GbData d)
        {
            var list = new List<GbCheck>();
            Action<string, string, string, string, string, int> add = (lv, title, detail, fix, fixLabel, w) =>
                list.Add(new GbCheck { Level = lv, Title = title, Detail = detail, Fix = fix, FixLabel = fixLabel, Weight = w });

            if (d.HasBattery)
            {
                if (d.OnAc) add("ok", "Plugged in", "Your laptop can use its full CPU and GPU power.", null, null, 0);
                else add("warn", "Running on battery", "Plug in your charger - laptops slow the CPU and GPU down on battery, which costs a lot of FPS.", null, null, 12);
            }
            if (d.Overlay != null)
            {
                bool perf = d.Overlay == Overlay["Performance"];
                string name = d.Overlay == Overlay["Efficiency"] ? "Best power efficiency" : d.Overlay == Overlay["Balanced"] ? "Balanced" : "custom";
                if (perf) add("ok", "Power mode: Best performance", "The CPU can boost to its highest speed.", null, null, 0);
                else add("warn", "Power mode: " + name, "Best performance lets the CPU boost harder while you play. Quillion can switch back afterwards.", "power", "Best performance", 15);
            }
            if (g != null)
            {
                if (gpuCount > 1 && !string.IsNullOrEmpty(g.Path))
                {
                    if (d.GpuHigh) add("ok", "Fast graphics chip", g.Name + " runs on the high-performance GPU.", null, null, 0);
                    else add("warn", "Graphics chip not chosen", "This laptop has two GPUs. Tell Windows to always run " + g.Name + " on the fast one.", "gpu", "Use fast GPU", 10);
                }
                else add("ok", "Graphics chip", gpuCount > 1 ? "Windows picks the GPU for this game automatically." : "This laptop has one graphics chip - nothing to switch.", null, null, 0);

                if (d.Priority == "High" || d.Priority == "AboveNormal" || d.Priority == "RealTime") add("ok", "Game priority: " + (d.Priority == "AboveNormal" ? "Above normal" : d.Priority), "Windows gives " + g.Name + " CPU time first.", null, null, 0);
                else if (d.Priority == "protected") add("ok", "Game priority", "Protected by the game or its anti-cheat - Windows handles it, nothing to do.", null, null, 0);
                else add("warn", "Game priority: Normal", "Background apps get the same CPU time as your game. Give " + g.Name + " priority (only while it runs).", "prio", "Give priority", 8);
            }

            if (d.AvailPct < 15) add("bad", "Memory almost full", "Only " + Bytes(d.Avail) + " free. The game will stutter when Windows has to swap.", "ram", "Free RAM", 15);
            else if (d.AvailPct < 30) add("warn", "Memory getting full", Bytes(d.Avail) + " free (" + d.AvailPct.ToString("0", Inv) + "%). Free some RAM for smoother frames.", "ram", "Free RAM", 8);
            else add("ok", "Enough free memory", Bytes(d.Avail) + " free (" + d.AvailPct.ToString("0", Inv) + "%).", null, null, 0);

            if (d.Hogs.Count > 0)
                add("warn", "Heavy apps in the background", string.Join(", ", d.Hogs.Select(h => h.Name + " (" + Bytes(h.Bytes) + ")")) + " use memory and CPU while you play.", "close", "Close them...", 8);
            else add("ok", "No heavy background apps", "Nothing big is fighting your game for memory.", null, null, 0);

            AddTweakCheck(list, "game_mode", "Windows Game Mode", "Stops Windows Update and background work from stealing CPU while you play.", 8);
            AddTweakCheck(list, "game_dvr", "Background recording off", "Xbox Game Bar is not secretly recording your gameplay (saves FPS).", 8);
            AddTweakCheck(list, "game_priority", "Game CPU and GPU scheduling", "Windows' multimedia scheduler puts games first.", 6);
            AddTweakCheck(list, "net_throttle", "No network throttling", "Lower ping spikes in online games.", 4);
            AddTweakCheck(list, "mouse_accel", "Raw mouse aim", "No mouse acceleration - the same hand movement always turns the same amount.", 4);

            int lap = tweaks.Count(t => t.Cat == Catalog.CatLaptop && CanUse(t) && !t.IsOn);
            if (lap > 0) add("warn", "Zero-delay laptop tweaks", lap + " safe laptop tweak(s) are not active (instant CPU response, no USB/Wi-Fi sleep delays).", "laptop", "Apply", 8);
            else add("ok", "Zero-delay laptop tweaks", "All laptop tweaks are active.", null, null, 0);
            return list;
        }

        void AddTweakCheck(List<GbCheck> list, string id, string title, string detail, int weight)
        {
            var t = tweaks.FirstOrDefault(x => x.Id == id);
            if (t == null) return;
            if (t.IsOn) list.Add(new GbCheck { Level = "ok", Title = title, Detail = detail });
            else if (!CanUse(t)) list.Add(new GbCheck { Level = "admin", Title = title, Detail = detail + " Needs administrator rights.", Fix = "elevate", FixLabel = "Restart as admin", Weight = weight / 2 });
            else list.Add(new GbCheck { Level = "warn", Title = title, Detail = detail, Fix = "tw:" + id, FixLabel = "Turn on", Weight = weight });
        }

        void RenderChecks()
        {
            var panel = E<StackPanel>("GbChecks");
            panel.Children.Clear();
            if (lastChecks == null) return;
            int score = Math.Max(0, 100 - lastChecks.Where(c => c.Level != "ok").Sum(c => c.Weight));
            foreach (var c in lastChecks.OrderBy(c => c.Level == "bad" ? 0 : c.Level == "warn" ? 1 : c.Level == "admin" ? 2 : 3))
            {
                var row = new Border { Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, 8), Tag = "glow" };
                row.SetResourceReference(Border.BackgroundProperty, "Inset");
                row.SetResourceReference(Border.CornerRadiusProperty, "RRow");
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                string glyph, color;
                switch (c.Level)
                {
                    case "ok": glyph = ""; color = "#3DDC84"; break;
                    case "bad": glyph = ""; color = "#FF5C5C"; break;
                    case "admin": glyph = ""; color = "#9A9AA8"; break;
                    default: glyph = ""; color = "#F5A524"; break;
                }
                var icon = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, Foreground = Brush(color), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
                var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                texts.Children.Add(T(c.Title, 13.5, true, "Text"));
                var det = T(c.Detail, 12, false, "SubText"); det.Margin = new Thickness(0, 2, 0, 0);
                texts.Children.Add(det);
                Grid.SetColumn(texts, 1);
                grid.Children.Add(icon); grid.Children.Add(texts);
                if (c.Fix != null && c.Level != "ok")
                {
                    var fix = c.Fix;
                    var btn = new Button { Content = c.FixLabel, Style = (Style)win.FindResource("Ghost"), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    btn.Click += (s, e) => { ApplyFix(fix, false); ReanalyzeSoon(); };
                    Grid.SetColumn(btn, 2);
                    grid.Children.Add(btn);
                }
                row.Child = grid;
                panel.Children.Add(row);
            }
            int todo = lastChecks.Count(c => c.Level == "warn" || c.Level == "bad");
            E<TextBlock>("GbSummary").Text = todo == 0
                ? "Your laptop is ready" + (curGame != null ? " for " + curGame.Name : " for gaming") + "."
                : todo + " thing(s) can be improved" + (curGame != null ? " for " + curGame.Name : "") + ". Press Boost to fix them all at once.";
            Num(E<TextBlock>("GbScore"), score, "");
            var ring = E<Ellipse>("GbRing");
            SetRing(ring, score, 128, 10);
            ring.Stroke = Brush(score >= 85 ? "#3DDC84" : score >= 60 ? Acc : "#F5A524");
        }

        DispatcherTimer reanalyzeTimer;
        void ReanalyzeSoon()
        {
            if (reanalyzeTimer == null)
            {
                reanalyzeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
                reanalyzeTimer.Tick += (s, e) => { reanalyzeTimer.Stop(); Analyze(); };
            }
            reanalyzeTimer.Stop();
            reanalyzeTimer.Start();
            Analyze();
        }

        /// Applies one fix. Returns false if it was skipped.
        bool ApplyFix(string fix, bool silent)
        {
            var g = curGame;
            try
            {
                if (fix == "power")
                {
                    if (Settings.Get("gbPrevOverlay") == null || Settings.Get("gbPrevOverlay") == "") Settings.Set("gbPrevOverlay", Native.GetOverlay());
                    SetPowerMode("Performance");
                }
                else if (fix == "gpu" && g != null && !string.IsNullOrEmpty(g.Path))
                {
                    Games.SetGpuHigh(g.Path, true);
                    string list = S("gbGpu", "");
                    if (!list.Split('|').Contains(g.Path)) Settings.Set("gbGpu", list.Length == 0 ? g.Path : list + "|" + g.Path);
                    Log(g.Name + " now always runs on the high-performance GPU (takes effect next time you start it).", "ok");
                }
                else if (fix == "prio" && g != null)
                {
                    try
                    {
                        using (var p = Process.GetProcessById(g.Pid)) p.PriorityClass = ProcessPriorityClass.High;
                        Log(g.Name + " now has high CPU priority (until it closes).", "ok");
                    }
                    catch { if (!silent) Log("The game or its anti-cheat does not allow a priority change - that's fine, Windows handles it.", "warn"); }
                }
                else if (fix == "ram") FreeRam(silent);
                else if (fix == "close") CloseHogs();
                else if (fix == "elevate") RestartAsAdmin();
                else if (fix == "laptop")
                {
                    foreach (var t in tweaks.Where(t => t.Cat == Catalog.CatLaptop && CanUse(t) && !t.IsOn).ToList()) RunTweak(t, true);
                    SyncToggles();
                }
                else if (fix.StartsWith("tw:"))
                {
                    var t = tweaks.FirstOrDefault(x => x.Id == fix.Substring(3));
                    if (t != null && CanUse(t) && !t.IsOn) RunTweak(t, true);
                    SyncToggles();
                }
                else return false;
                return true;
            }
            catch (Exception ex) { Log("Game Boost: " + ex.Message, "error"); return false; }
        }

        void CloseHogs()
        {
            var hogs = lastData != null ? lastData.Hogs : new List<ProcGroup>();
            if (hogs.Count == 0) return;
            string names = string.Join("\n", hogs.Select(h => "  - " + h.Name + " (" + Bytes(h.Bytes) + ")"));
            if (Ask("Close these apps to give your game more memory?\n\n" + names + "\n\nUnsaved work in them will be lost. Discord, Spotify, Steam and other gaming apps are never closed.", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            int n = 0;
            foreach (var h in hogs) n += Ram.Kill(h.Name);
            Log("Closed " + n + " background process(es) for your game.", "ok");
        }

        void BoostGame()
        {
            var g = curGame;
            if (g == null && Ask("No game is running right now.\n\nQuillion can still tune Windows for gaming (power mode, Game Mode, laptop tweaks). Continue?", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            E<Button>("BtnGbBoost").IsEnabled = false;
            Bg("Game Boost", () => Gather(g), d =>
            {
                lastData = d;
                var checks = BuildChecks(g, d);
                int n = 0;
                foreach (var c in checks.Where(c => (c.Level == "warn" || c.Level == "bad") && c.Fix != null && c.Fix != "close" && c.Fix != "elevate"))
                    if (ApplyFix(c.Fix, true)) n++;
                E<Button>("BtnGbBoost").IsEnabled = true;
                Log("Game Boost" + (g != null ? " for " + g.Name : "") + ": " + n + " improvement(s) applied.", "ok");
                if (d.Hogs.Count > 0) CloseHogs();
                ReanalyzeSoon();
            });
        }

        /// Light automatic boost when a game starts (Auto-boost).
        void SessionBoost(GameInfo g)
        {
            var applied = new List<string>();
            string ov = Native.GetOverlay();
            if (ov != null && ov != Overlay["Performance"])
            {
                if (string.IsNullOrEmpty(Settings.Get("gbPrevOverlay"))) Settings.Set("gbPrevOverlay", ov);
                try { Native.PowerSetActiveOverlayScheme(new Guid(Overlay["Performance"])); applied.Add("Best performance"); } catch { }
            }
            try { using (var p = Process.GetProcessById(g.Pid)) { if (p.PriorityClass == ProcessPriorityClass.Normal) { p.PriorityClass = ProcessPriorityClass.High; applied.Add("high priority"); } } } catch { }
            var m = Native.Memory();
            if (m.ullTotalPhys > 0 && m.ullAvailPhys * 100.0 / m.ullTotalPhys < 30) { FreeRam(true); applied.Add("RAM freed"); }
            if (Settings.Get("resBoost") == "1") { ResBoostOn(false); if (resBoosted) applied.Add("Resolution Boost"); }
            Log("Auto-boost: " + g.Name + " detected" + (applied.Count > 0 ? " - " + string.Join(", ", applied) + "." : " - already tuned."), "ok");
            UpdatePowerUi();
        }

        void RestoreBoost(bool manual)
        {
            var parts = new List<string>();
            if (resBoosted || Settings.Get("resActive") == "1") { ResBoostOff(); parts.Add("resolution"); }
            string prev = Settings.Get("gbPrevOverlay");
            if (!string.IsNullOrEmpty(prev))
            {
                try { Native.PowerSetActiveOverlayScheme(new Guid(prev)); parts.Add("power mode"); } catch { }
                Settings.Set("gbPrevOverlay", null);
            }
            if (manual && curGame != null)
            {
                try { using (var p = Process.GetProcessById(curGame.Pid)) if (p.PriorityClass == ProcessPriorityClass.High) { p.PriorityClass = ProcessPriorityClass.Normal; parts.Add("game priority"); } } catch { }
            }
            if (manual)
            {
                string gpus = S("gbGpu", "");
                foreach (var path in gpus.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                    try { Games.SetGpuHigh(path, false); } catch { }
                if (gpus.Length > 0) { Settings.Set("gbGpu", null); parts.Add("GPU choice"); }
            }
            UpdatePowerUi();
            if (manual)
            {
                Log(parts.Count > 0 ? "Game Boost undone: " + string.Join(", ", parts) + " back to normal. Windows tweaks stay on - switch them off on their own pages if you want." : "Nothing to undo - Game Boost changes are already reverted.", "ok");
                ReanalyzeSoon();
            }
            else if (parts.Count > 0) Log("Game closed - " + string.Join(", ", parts) + " restored.", "ok");
        }
    }
}
