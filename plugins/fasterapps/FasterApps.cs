// Quillion - Faster apps: puts the real Discord, Steam, Chrome... in their fastest settings. Never a changed version of an app:
// only switches the makers and Windows have themselves. Every change can be undone.
// While a game is in front, browsers and launchers also go to the efficiency mode of Windows: the game gets the fast cores.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Pulse;
using Quillion;
using Quillion.Kit;

namespace QuillionFasterApps
{
    class FastApp
    {
        public string Name, What, Json, Key; public string[] Start = new string[0], Procs = new string[0]; public string[] Files = new string[0]; // Json: the settings file of the app, Key: the switch in it that has to be off
        public bool Restarts;
        public bool Installed { get { return Files.Any(f => File.Exists(f) || Directory.Exists(f)) || Json != null && File.Exists(Json); } }
        public bool Running { get { return Procs.Any(n => { var l = Process.GetProcessesByName(n); foreach (var p in l) p.Dispose(); return l.Length > 0; }); } }
        public List<StartupItem> Autostart() { return Startup.List().Where(i => Start.Any(s => s.EndsWith("*") ? i.Name.StartsWith(s.TrimEnd('*'), StringComparison.OrdinalIgnoreCase) : i.Name.Equals(s, StringComparison.OrdinalIgnoreCase))).ToList(); }
        public bool SwitchOff { get { if (Json == null || !File.Exists(Json)) return true; try { return FasterApps.Read(File.ReadAllText(Json, Encoding.UTF8), Key) == false; } catch { return true; } } }
        public bool IsFast(bool admin) { return SwitchOff && Autostart().All(i => i.Admin && !admin || !Startup.IsEnabled(i)); }
    }

    static class FasterApps
    {
        public static List<FastApp> All()
        {
            string R = DeskUser.Roaming, L = DeskUser.Local, P = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), P86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            const string own = "No longer starts with Windows. ", back = "Stops running in the background after you close it, and no longer starts with Windows.";
            return new List<FastApp>
            {
                new FastApp { Name = "Discord", What = own + "Leaves the graphics card to your game. Your own stream can use a bit more processor.", Json = R + "\\discord\\settings.json", Key = "enableHardwareAcceleration", Start = new[] { "Discord" }, Procs = new[] { "Discord" }, Restarts = true, Files = new[] { L + "\\Discord\\Update.exe" } },
                new FastApp { Name = "Steam", What = own + "Open it when you want to play.", Start = new[] { "Steam" }, Files = new[] { P86 + "\\Steam\\steam.exe" } },
                new FastApp { Name = "Epic Games", What = own + "Open it when you want to play.", Start = new[] { "EpicGamesLauncher" }, Files = new[] { P86 + "\\Epic Games\\Launcher", P + "\\Epic Games\\Launcher" } },
                new FastApp { Name = "Roblox", What = "No longer waits in the background from the start of Windows. Games open the same way.", Start = new[] { "RobloxPlayerBeta", "Roblox*" } },
                new FastApp { Name = "Spotify", What = own + "Start it from Quillion without its window.", Start = new[] { "Spotify", "Spotify Web Helper" }, Files = new[] { R + "\\Spotify\\Spotify.exe" } },
                new FastApp { Name = "Microsoft Teams", What = own + "You get messages once you open it.", Start = new[] { "Teams", "com.squirrel.Teams.Teams", "MSTeams*" } },
                new FastApp { Name = "EA app", What = own, Start = new[] { "EADM", "EADesktop" }, Files = new[] { P + "\\Electronic Arts\\EA Desktop" } },
                new FastApp { Name = "Ubisoft Connect", What = own, Start = new[] { "Ubisoft Connect", "Uplay" }, Files = new[] { P86 + "\\Ubisoft\\Ubisoft Game Launcher\\UbisoftConnect.exe" } },
                new FastApp { Name = "Battle.net", What = own, Start = new[] { "Battle.net" }, Files = new[] { P86 + "\\Battle.net\\Battle.net.exe" } },
                new FastApp { Name = "GOG Galaxy", What = own, Start = new[] { "GalaxyClient", "GogGalaxy" }, Files = new[] { P86 + "\\GOG Galaxy\\GalaxyClient.exe" } },
                new FastApp { Name = "Google Chrome", What = back, Json = L + "\\Google\\Chrome\\User Data\\Local State", Key = "background_mode", Start = new[] { "GoogleChromeAutoLaunch*" }, Procs = new[] { "chrome" } },
                new FastApp { Name = "Brave", What = back, Json = L + "\\BraveSoftware\\Brave-Browser\\User Data\\Local State", Key = "background_mode", Start = new[] { "BraveSoftware*", "Brave*" }, Procs = new[] { "brave" } },
                new FastApp { Name = "Microsoft Edge", What = back, Json = L + "\\Microsoft\\Edge\\User Data\\Local State", Key = "background_mode", Start = new[] { "MicrosoftEdgeAutoLaunch*" }, Procs = new[] { "msedge" } },
                new FastApp { Name = "Opera", What = own, Start = new[] { "Opera*" }, Files = new[] { L + "\\Programs\\Opera GX", L + "\\Programs\\Opera", P + "\\Opera\\opera.exe" } },
            };
        }

        // ------------------------------------------------------------ one switch in a settings file. Only that bit of text changes, the rest stays as it was
        /// null = not in the file (then the app uses its own choice: on).
        public static bool? Read(string json, string key)
        {
            var m = Regex.Match(json, key == "background_mode" ? "\"background_mode\"\\s*:\\s*\\{[^{}]*?\"enabled\"\\s*:\\s*(true|false)" : "\"" + key + "\"\\s*:\\s*(true|false)");
            return m.Success ? m.Groups[1].Value == "true" : (bool?)null;
        }
        public static string Write(string json, string key, bool on)
        {
            string v = on ? "true" : "false"; if (Read(json, key) == on) return json;
            if (Read(json, key) != null) return key == "background_mode" ? Regex.Replace(json, "(\"background_mode\"\\s*:\\s*\\{[^{}]*?\"enabled\"\\s*:\\s*)(true|false)", "${1}" + v) : Regex.Replace(json, "(\"" + key + "\"\\s*:\\s*)(true|false)", "${1}" + v);
            int i = json.IndexOf('{'); if (i < 0 || json.Length > 20000000 || json.Contains("\"" + key + "\"")) throw new Exception("The settings file looks different than expected, so Quillion left it alone.");
            bool empty = Regex.IsMatch(json, "^\\s*\\{\\s*\\}\\s*$");
            return json.Substring(0, i + 1) + (key == "background_mode" ? "\"background_mode\":{\"enabled\":" + v + "}" : "\"" + key + "\":" + v) + (empty ? "" : ",") + json.Substring(i + 1);
        }
        public static void Switch(string file, string key, bool on)
        {
            string was = File.ReadAllText(file, Encoding.UTF8), now = Write(was, key, on); if (now == was) return;
            string tmp = file + ".quillion"; File.WriteAllText(tmp, now, new UTF8Encoding(false)); File.Replace(tmp, file, null, true);
        }

        /// Gives "" or what you still have to do yourself.
        public static string Make(FastApp a, bool fast, bool admin)
        {
            string say = "", key = "fast." + a.Name; bool file = a.Json != null && File.Exists(a.Json) && a.SwitchOff != fast, open = file && a.Running;
            if (open && !a.Restarts) return "Close " + a.Name + " completely, then click once more. It saves its settings when it closes."; // before anything changes, so Undo stays
            var mine = (Settings.Get(key) ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            foreach (var i in a.Autostart().Where(x => !x.Admin || admin))
                if (fast && Startup.IsEnabled(i)) { Startup.SetEnabled(i, false); if (!mine.Contains(i.Name)) mine.Add(i.Name); }
                else if (!fast && mine.Contains(i.Name)) Startup.SetEnabled(i, true);
            Settings.Set(key, fast ? "|" + string.Join("|", mine) : null);
            if (!file) return say;
            if (open) { foreach (var n in a.Procs) foreach (var p in Process.GetProcessesByName(n)) using (p) try { p.Kill(); p.WaitForExit(4000); } catch { } }
            try { Switch(a.Json, a.Key, !fast); }
            finally { if (open) Open(a, admin); }
            return say;
        }
        static void Open(FastApp a, bool admin)
        {
            string exe = a.Files.FirstOrDefault(File.Exists); if (exe == null) return; string args = a.Name == "Discord" ? "--processStart Discord.exe" : "";
            try { int err; if (admin) DeskRun.Start(exe, args, Path.GetDirectoryName(exe), 0.05, out err); else using (Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true })) { } } catch { }
        }

        // ------------------------------------------------------------ efficiency mode while you play
        static readonly string[] Calm = { "chrome", "brave", "msedge", "opera", "firefox", "vivaldi", "steamwebhelper", "EpicGamesLauncher", "EpicWebHelper", "EADesktop", "UplayWebCore", "Battle.net", "GalaxyClient", "GalaxyClient Helper", "ms-teams", "Teams", "OneDrive" };
        [StructLayout(LayoutKind.Sequential)] struct Throttle { public uint Version, ControlMask, StateMask; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessInformation(IntPtr h, int kind, ref Throttle t, int size);
        static readonly Dictionary<int, ProcessPriorityClass> calm = new Dictionary<int, ProcessPriorityClass>();
        public static int CalmCount { get { return calm.Count; } }

        static bool Eco(IntPtr h, bool on) { var t = new Throttle { Version = 1, ControlMask = on ? 1u : 0u, StateMask = on ? 1u : 0u }; return SetProcessInformation(h, 4, ref t, Marshal.SizeOf(typeof(Throttle))); } // 1 = execution speed
        public static void Down(IEnumerable<Process> list)
        {
            foreach (var p in list) using (p)
                try { if (calm.ContainsKey(p.Id)) continue; var was = p.PriorityClass; if (was != ProcessPriorityClass.Normal && was != ProcessPriorityClass.AboveNormal) continue; if (!Eco(p.Handle, true)) continue; p.PriorityClass = ProcessPriorityClass.BelowNormal; calm[p.Id] = was; }
                catch { } // closed meanwhile, or it runs as another account
        }
        public static void Up()
        {
            foreach (var kv in calm.ToList()) try { using (var p = Process.GetProcessById(kv.Key)) { Eco(p.Handle, false); if (p.PriorityClass == ProcessPriorityClass.BelowNormal) p.PriorityClass = kv.Value; } } catch { }
            calm.Clear();
        }
        public static void DownAll() { Down(Calm.SelectMany(n => Process.GetProcessesByName(n))); }
        /// Quillion was stopped hard while a game ran: give everything its normal speed back.
        public static void Repair() { foreach (var p in Calm.SelectMany(n => Process.GetProcessesByName(n))) using (p) try { Eco(p.Handle, false); if (p.PriorityClass == ProcessPriorityClass.BelowNormal && !Regex.IsMatch(p.ProcessName, "^(chrome|brave|msedge|opera|vivaldi|firefox)$")) p.PriorityClass = ProcessPriorityClass.Normal; } catch { } }
    }

    public partial class FasterAppsPlugin : KitPlugin
    {
        DispatcherTimer calmTimer; bool calmNow; string fastSay = ""; StackPanel fastList; bool fastBusy; TextBlock fastNote;
        bool CalmWanted { get { return Settings.Get("calm") == "1"; } }

        void StartFasterApps()
        {
            if (selfTest || Settings.Test) return;
            if (Settings.Get("calmOn") == "1") { Settings.Set("calmOn", null); ThreadPool.QueueUserWorkItem(_ => FasterApps.Repair()); }
        }

        /// Called when games start and stop. The timer only runs while a game does.
        void CalmUpdate()
        {
            if (selfTest || Settings.Test) return; bool watch = CalmWanted && Q.Game != null;
            if (watch && calmTimer == null) { int n = 0; calmTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) }; calmTimer.Tick += (s, e) => CalmTick(++n % 5 == 0); }
            if (calmTimer != null && calmTimer.IsEnabled != watch) { if (watch) calmTimer.Start(); else calmTimer.Stop(); }
            CalmTick(false);
        }
        void CalmTick(bool again)
        {
            bool want = CalmWanted && Q.GameInFront; if (want == calmNow && !(want && again)) return;
            if (want != calmNow) Settings.Set("calmOn", want ? "1" : null); calmNow = want;
            if (want) ThreadPool.QueueUserWorkItem(_ => { lock (fastGate) if (calmNow) FasterApps.DownAll(); }); else lock (fastGate) FasterApps.Up();
        }
        readonly object fastGate = new object();
        void CalmStop() { calmNow = false; lock (fastGate) FasterApps.Up(); if (!selfTest && !Settings.Test) Settings.SetMem("calmOn", null); }

        // ------------------------------------------------------------ the page
        void ShowFasterApps()
        {
            var to = body; to.Children.Clear();
            var play = PfSection(to, null); var words = new StackPanel(); words.Children.Add(TeamLine("Calm other apps while I play", true));
            words.Children.Add(TeamText("While your game is in front, browsers and launchers go to the efficiency mode of Windows. Your game gets the fast cores. Discord and Spotify keep their speed, so calls and music stay smooth.", "Small", 2));
            var sw = new ToggleButton { Style = (Style)win.FindResource("Switch"), IsChecked = CalmWanted }; AutomationProperties.SetName(sw, "Calm other apps while I play"); sw.Click += (s, e) => { Settings.Set("calm", sw.IsChecked == true ? "1" : null); CalmUpdate(); };
            play.Children.Add(TwoSides(words, sw));
            fastNote = TeamText(fastSay, "Small", 4); AutomationProperties.SetLiveSetting(fastNote, AutomationLiveSetting.Polite);
            fastList = new StackPanel { Margin = new Thickness(0, 8, 0, 0) }; to.Children.Add(fastList); to.Children.Add(fastNote);
            to.Children.Add(TeamText("Minecraft", "CardTitle", 26)); to.Children.Add(TeamText("Minecraft itself gets much faster with performance mods. OneClient installs those for you. It is in Get apps.", "Small", 2));
            var one = TeamButton("Open Get apps", "Ghost", b => { Q.SetMem("ga.open", "Minecraft"); Open("Get"); }); one.HorizontalAlignment = HorizontalAlignment.Left; one.Margin = new Thickness(0, 10, 0, 0); to.Children.Add(one);
            to.Children.Add(TeamText("These are the real apps of their makers. Quillion only changes settings that are already in the app or in Windows, and Undo puts them back. A changed version of Discord or Roblox can get your account banned, so you will not find those here.", "Small", 22));
            FastDraw();
        }
        void FasterAppsLeave() { fastList = null; fastNote = null; body.Children.Clear(); }

        void FastDraw()
        {
            if (fastList == null) return; fastList.Children.Clear(); fastNote.Text = fastSay;
            var apps = FasterApps.All().Where(a => a.Installed || a.Autostart().Count > 0).ToList(); int slow = apps.Count(a => !a.IsFast(isAdmin));
            if (apps.Count == 0) { fastList.Children.Add(TeamText("None of the apps Quillion knows is on this PC yet.", "Small", 2)); return; }
            var head = TeamText(slow == 0 ? "All your apps are in their fastest settings" : slow + " of " + apps.Count + " apps can be faster", "CardTitle"); var all = TeamButton("Make all faster", "Primary", b => FastDo(apps.Where(a => !a.IsFast(isAdmin)).ToList(), true)); all.Visibility = slow == 0 ? Visibility.Collapsed : Visibility.Visible;
            head.VerticalAlignment = VerticalAlignment.Center; var line = TwoSides(head, all); line.Margin = new Thickness(0, 10, 0, 6); fastList.Children.Add(line);
            foreach (var x in apps)
            {
                var a = x; bool fast = a.IsFast(isAdmin), undo = Settings.Get("fast." + a.Name) != null; var w = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) }; w.Children.Add(TeamLine(a.Name, true)); w.Children.Add(TeamText(a.What.Trim() + (a.Restarts && !fast ? " Restarts Discord, so not during a call." : ""), "Small", 1));
                FrameworkElement act; if (!fast) act = TeamButton("Make faster", "Ghost", b => FastDo(new List<FastApp> { a }, true));
                else { var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; var t = TeamText("Fast", "Small", 0); t.VerticalAlignment = VerticalAlignment.Center; Themed(t, TextBlock.ForegroundProperty, "AccentText"); p.Children.Add(t); if (undo) { var u = TeamButton("Undo", "Quiet", b => FastDo(new List<FastApp> { a }, false)); u.Margin = new Thickness(16, 0, 0, 0); AutomationProperties.SetName(u, "Undo " + a.Name); p.Children.Add(u); } act = p; }
                if (!fast) AutomationProperties.SetName(act, "Make " + a.Name + " faster"); act.VerticalAlignment = VerticalAlignment.Center; act.IsEnabled = !fastBusy; fastList.Children.Add(TeamRow(TwoSides(w, act)));
            }
        }

        void FastDo(List<FastApp> list, bool fast)
        {
            if (fastBusy || list.Count == 0) return; fastBusy = true; fastSay = "Working on it..."; if (fastNote != null) Themed(fastNote, TextBlock.ForegroundProperty, "Muted"); FastDraw(); bool admin = isAdmin;
            var t = new Thread(() =>
            {
                var say = new List<string>(); int good = 0; foreach (var a in list) try { string s = FasterApps.Make(a, fast, admin); if (s != "") say.Add(s); else good++; } catch (Exception ex) { say.Add(a.Name + ": " + ex.Message); }
                win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    fastBusy = false; string done = good == 0 ? "" : list.Count == 1 ? (fast ? list[0].Name + " is in its fastest settings." : list[0].Name + " is back to how it was.") : good + " apps are in their fastest settings.";
                    fastSay = (done + " " + string.Join(" ", say)).Trim(); if (fastNote != null && say.Count > 0) fastNote.Foreground = Brush("#F5A524"); Log(fastSay, say.Count > 0 ? "warn" : "ok"); FastDraw();
                }));
            }) { IsBackground = true, Name = "Faster apps" };
            t.Start();
        }

        // ------------------------------------------------------------ --profiletest part. Own files and an own process only, never the apps of this PC
        void FasterAppsTest(string dir, Action<string, bool> ok, Action<double> wait)
        {
            Func<string, string, bool, string> w = FasterApps.Write;
            ok("faster: a switch that is there", w("{\"a\":1,\"enableHardwareAcceleration\": true,\"b\":{\"c\":2}}", "enableHardwareAcceleration", false) == "{\"a\":1,\"enableHardwareAcceleration\": false,\"b\":{\"c\":2}}");
            ok("faster: a switch that is not there yet", w("{\n  \"a\": 1\n}", "enableHardwareAcceleration", false) == "{\"enableHardwareAcceleration\":false,\n  \"a\": 1\n}" && w("{}", "background_mode", false) == "{\"background_mode\":{\"enabled\":false}}");
            ok("faster: the browser switch, nothing else changes", w("{\"x\":{\"enabled\":true},\"background_mode\":{\"enabled\":true},\"y\":{\"enabled\":true}}", "background_mode", false) == "{\"x\":{\"enabled\":true},\"background_mode\":{\"enabled\":false},\"y\":{\"enabled\":true}}");
            bool threw = false; try { w("{\"background_mode\":7}", "background_mode", false); } catch { threw = true; } ok("faster: a file it does not know is left alone", threw);
            string f = Path.Combine(dir, "fast.json"); File.WriteAllText(f, "{\"name\":\"\u00e9\",\"enableHardwareAcceleration\":true}", new UTF8Encoding(false)); var a = new FastApp { Name = "Test", Json = f, Key = "enableHardwareAcceleration" };
            FasterApps.Make(a, true, false); bool off = a.SwitchOff && File.ReadAllText(f).Contains("\u00e9"); FasterApps.Make(a, false, false); ok("faster: on and undone", off && !a.SwitchOff); File.Delete(f);
            var p = Process.Start(new ProcessStartInfo(Shell.Sys("ping.exe"), "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }); int id = p.Id;
            FasterApps.Down(new[] { Process.GetProcessById(id) }); p.Refresh(); bool low = p.PriorityClass == ProcessPriorityClass.BelowNormal && FasterApps.CalmCount == 1; FasterApps.Up(); p.Refresh(); ok("faster: calm while you play, normal after", low && p.PriorityClass == ProcessPriorityClass.Normal && FasterApps.CalmCount == 0); p.Kill(); p.Dispose();
            {
                string g = Path.Combine(dir, "fast2.json"); File.WriteAllText(g, "{\"background_mode\":{\"enabled\":true}}"); var br = new FastApp { Name = "Test2", Json = g, Key = "background_mode" }; FasterApps.Make(br, true, false);
                var run = Process.Start(new ProcessStartInfo(Shell.Sys("ping.exe"), "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }); br.Procs = new[] { run.ProcessName };
                string told = FasterApps.Make(br, false, false); bool kept = Settings.Get("fast.Test2") != null && br.SwitchOff; run.Kill(); run.WaitForExit(3000); br.Procs = new string[0];
                ok("faster: undo while the app is open asks to close it, and undo stays", told.StartsWith("Close Test2") && kept && FasterApps.Make(br, false, false) == "" && !br.SwitchOff && Settings.Get("fast.Test2") == null); File.Delete(g);
            }
            Open("Fast"); wait(0.4); ok("faster: the page", fastList != null && fastList.Children.Count > 0); Shot("fast");
        }
    }
}
