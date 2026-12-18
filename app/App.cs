// Quillion - main application (WPF, no console)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ellipse = System.Windows.Shapes.Ellipse;
using IOPath = System.IO.Path;

[assembly: AssemblyTitle("Quillion")]
[assembly: AssemblyDescription("Quillion - open-source Windows optimizer - github.com/rhenoboy/quillion")]
[assembly: AssemblyCompany("Quillion contributors")]
[assembly: AssemblyProduct("Quillion")]
[assembly: AssemblyCopyright("Copyright (c) The Quillion contributors - MIT license")]
[assembly: AssemblyVersion("3.5.0.0")]
[assembly: AssemblyFileVersion("3.5.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace Pulse
{
    public partial class PulseApp
    {
        const string AppName = "Quillion";
        const string Version = "3.5.0";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly List<string> Pages = new List<string> { "Dashboard", "Game", "Overlay", "Crosshair", "Colors", "Lyrics", "Get", "Fast", "Plugins", "Music", "Discord", "Laptop", "Memory", "Cleanup", "Performance", "Startup", "Tools", "Activity", "Settings", "Chat", "Profile", "Support", "Team" };

        // game overlay
        OverlayWindow overlay;
        DispatcherTimer ovTimer;
        readonly Dictionary<uint, string> procNames = new Dictionary<uint, string>();
        const int HotkeyId = 0x5046;
        double lastFps; uint lastFpsPid; int fpsMiss;
        static readonly uint selfPid = (uint)Process.GetCurrentProcess().Id;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr h, int msg, uint action, IntPtr info);
        static readonly int ShowMeMsg = RegisterWindowMessage("Quillion.ShowMe");
        static readonly int ExitMsg = RegisterWindowMessage("Quillion.Exit"); // the installer asks Quillion to close (also when it runs as admin)
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

        Window win;
        bool isAdmin, modernStandby, started, selfTest;
        string shotDir, logDir, logFile;
        readonly Dictionary<string, string> tpl = new Dictionary<string, string>();
        List<Tweak> tweaks;
        List<CleanTarget> cleanTargets;
        List<Tool> tools;
        Dictionary<string, long> scanSizes = new Dictionary<string, long>();
        readonly Dictionary<string, CheckBox> cleanChecks = new Dictionary<string, CheckBox>();
        readonly Dictionary<string, TextBlock> cleanSizes = new Dictionary<string, TextBlock>();
        readonly List<ToggleButton> tweakToggles = new List<ToggleButton>();
        long junkBytes = -1;
        int startupEnabled, busy, liveTick;
        double uptimeH, ramPct, diskFreePct = -1;
        DispatcherTimer liveTimer, autoRamTimer;
        DateTime lastAutoRam = DateTime.MinValue;
        bool ramBusy;

        static readonly Dictionary<string, string> Overlay = new Dictionary<string, string>
        {
            { "Efficiency", "961cc777-2547-4f9d-8174-7d86181b8a7a" },
            { "Balanced", "00000000-0000-0000-0000-000000000000" },
            { "Performance", "ded574b5-45a0-4f42-8737-46345c09c238" }
        };
        const string PlanBalanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
        const string PlanHigh = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        const string PlanUltimate = "e9a42b02-d5df-448d-aa00-03f14749eb61";
        const string PlanHighCopy = "4a7c2d3b-8e5f-4b6c-ad9e-2f3a4b5c6d7e";
        const string PlanUltimateCopy = "3f6b1c2a-7d4e-4a5b-9c8d-1e2f3a4b5c6d";

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length > 2 && args[0] == "--media") return MediaHelper.Run(args); // a moment as the desktop user, see MediaHelper.cs
            if (args.Length > 1 && args[0] == "--scantest")
            {
                var sw = Stopwatch.StartNew();
                var found = AppScanner.Scan();
                File.WriteAllLines(args[1], new[] { "ms=" + sw.ElapsedMilliseconds + " total=" + found.Count }.Concat(found.Select(i => (i.Game ? "GAME " : "app  ") + i.Source.PadRight(11) + (i.Icon != null ? " icon " : " ---- ") + i.Name + "  ->  " + i.Target)));
                return 0;
            }
            if (args.Length > 0 && args[0] == "--fpstest") return FpsTest(args.Length > 1 ? args[1] : ".");
            if (args.Length > 1 && args[0] == "--whoami") { string id = Presence.WhoIsThis(); if (id != null) File.WriteAllText(args[1], id); return id == null ? 1 : 0; }
            if (args.Length > 1 && args[0] == "--presence") { int parent; return int.TryParse(args[1], out parent) ? Presence.RunHelper(parent) : 2; }
            if (args.Length > 2 && args[0] == "--presencetest") return Presence.Test(args[1], int.Parse(args[2]));
            if (args.Length > 4 && args[0] == "--gettest") return GetApps.Test(args[1], args[2], int.Parse(args[3]), int.Parse(args[4]));
            if (args.Length > 0 && args[0] == "--avatartest") return AvatarTest(args.Length > 1 ? args[1] : ".");
            if (args.Length > 1 && args[0] == "--spotpath") { File.WriteAllText(args[1], "exe=" + Spotify.Exe + " other=" + DeskUser.IsOther + " sid=" + DeskUser.Sid + " profile=" + DeskUser.Profile + " temp=" + DeskUser.Temp + " startup=" + DeskUser.StartupFolder); return 0; }
            if (args.Length > 1 && args[0] == "--disctest")
            {
                // measures what the Discord RAM saver frees: before, right after, and 15 s later
                long a = Discord.RamInUse(); int n = Discord.SaveRam(); long b = Discord.RamInUse();
                Thread.Sleep(15000); long c = Discord.RamInUse();
                File.WriteAllText(args[1], string.Format("procs={0} saved={1} before={2} after={3} after15s={4} installed={5}", Discord.Pids().Count, n, Bytes(a), Bytes(b), Bytes(c), Discord.Installed));
                return 0;
            }
            if (args.Length > 1 && args[0] == "--spottest")
            {
                // measures what the Spotify RAM saver frees: before, right after, and 15 s later
                long a = Spotify.RamInUse(); int n = Spotify.SaveRam(); long b = Spotify.RamInUse();
                Thread.Sleep(15000); long c = Spotify.RamInUse();
                File.WriteAllText(args[1], string.Format("procs={0} saved={1} before={2} after={3} after15s={4}", Spotify.Pids().Count, n, Bytes(a), Bytes(b), Bytes(c)));
                return 0;
            }
            if (args.Length > 3 && args[0] == "--signplugin") // for plugins/build.ps1: in.qln key.xml out.qln
            {
                try { File.WriteAllBytes(args[3], PluginStore.Sign(File.ReadAllBytes(args[1]), File.ReadAllText(args[2]))); return 0; } catch { return 1; }
            }
            if (args.Length > 1 && args[0] == "--plugin") { PlugHandOver(args[1]); args = new string[0]; } // double-click on a .qln
            Mutex mutex = null;
            bool test = args.Length > 0 && (args[0] == "--selftest" || args[0] == "--teamtest" || args[0] == "--profiletest" || args[0] == "--chattest" || args[0] == "--ramtest" || args[0] == "--stresstest");
            if (!test)
            {
                bool created;
                mutex = new Mutex(true, "Quillion.SingleInstance", out created);
                // "Restart as admin": the old window is still closing - wait for it instead of handing over to it
                if (!created && (args.Contains("--elevated") || args.Contains("--restart")))
                {
                    try { created = mutex.WaitOne(15000); } catch (AbandonedMutexException) { created = true; }
                }
                if (!created)
                {
                    // Quillion is already open: bring that window forward instead of a message
                    AllowSetForegroundWindow(-1 /*ASFW_ANY*/);
                    if (ShowMeMsg == 0 || !PostMessage((IntPtr)0xFFFF /*HWND_BROADCAST*/, ShowMeMsg, IntPtr.Zero, IntPtr.Zero))
                        MessageBox.Show("Quillion is already running.", AppName, MessageBoxButton.OK, MessageBoxImage.Information);
                    return 0;
                }
            }
            try { return new PulseApp().Run(args); }
            catch (Exception ex)
            {
                try { File.WriteAllText(IOPath.Combine(IOPath.GetTempPath(), "Quillion-error.txt"), ex.ToString()); } catch { }
                if (test) return 1;
                MessageBox.Show("Quillion hit an unexpected error:\n\n" + ex.Message, AppName, MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
            finally { if (mutex != null) mutex.Dispose(); }
        }

        /// Diagnostic: records which present events Windows reports per process for 5 seconds (needs admin).
        static int FpsTest(string dir)
        {
            var sb = new StringBuilder();
            FpsMonitor.DebugMode = true;
            bool ok = FpsMonitor.Start();
            sb.AppendLine("started=" + ok + " error=" + FpsMonitor.LastError + " admin=" + new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator));
            if (ok)
            {
                // a small animated window so there are frames to count
                var w = new Window { Width = 300, Height = 200, Title = "Quillion FPS test", Topmost = true, WindowStartupLocation = WindowStartupLocation.CenterScreen };
                var r = new System.Windows.Shapes.Rectangle { Width = 80, Height = 80, Fill = Brushes.MediumPurple, RenderTransformOrigin = new Point(0.5, 0.5) };
                var rot = new RotateTransform(); r.RenderTransform = rot; w.Content = r;
                rot.BeginAnimation(RotateTransform.AngleProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                timer.Tick += (s, e) => { timer.Stop(); w.Close(); };
                timer.Start();
                w.ShowDialog();
                sb.AppendLine("testpid=" + selfPid + " total=" + FpsMonitor.TotalEvents + " diag=" + FpsMonitor.Diag);
                var names = new Dictionary<int, string>();
                foreach (var p in Process.GetProcesses()) { try { names[p.Id] = p.ProcessName; } catch { } p.Dispose(); }
                lock (FpsMonitor.DebugCounts)
                {
                    foreach (var kv in FpsMonitor.DebugCounts.OrderByDescending(k => k.Value).Take(40))
                    {
                        int pid = int.Parse(kv.Key.Split(' ')[0]); string n; names.TryGetValue(pid, out n);
                        sb.AppendLine(kv.Key + " (" + (n ?? "?") + ") = " + kv.Value + "  (" + (kv.Value / 5.0).ToString("0", Inv) + "/s)");
                    }
                }
                // end-to-end: measure the busiest DXGI app for 2 s and draw the real overlay
                int best = 0, bestN = 0;
                lock (FpsMonitor.DebugCounts)
                    foreach (var kv in FpsMonitor.DebugCounts)
                        if (kv.Key.EndsWith(" DXGI 42") && kv.Value > bestN) { bestN = kv.Value; best = int.Parse(kv.Key.Split(' ')[0]); }
                // sample like the overlay does (every second) and count gaps
                double f = 0; int zeros = 0; var seq = new List<string>();
                for (int i = 0; i < 12; i++)
                {
                    Thread.Sleep(1000);
                    f = FpsMonitor.SampleFps(best);
                    if (f < 1) zeros++;
                    seq.Add(f.ToString("0", Inv));
                }
                string bn; names.TryGetValue(best, out bn);
                sb.AppendLine("SAMPLE " + bn + " = " + string.Join(" ", seq) + "  zeros=" + zeros);
                var ov = new OverlayWindow { Left = -2000, Top = -2000 };
                ov.UpdateView(f, bn, Native.CpuUsage(), 50, true, true, null);
                ov.Show(); ov.UpdateLayout();
                var el = (FrameworkElement)ov.Content;
                var bmp = new RenderTargetBitmap((int)Math.Ceiling(el.ActualWidth), (int)Math.Ceiling(el.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                bmp.Render(el);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
                using (var fs = File.Create(IOPath.Combine(dir, "overlay.png"))) enc.Save(fs);
                ov.Close();
                FpsMonitor.Stop();
            }
            File.WriteAllText(IOPath.Combine(dir, "fpstest.txt"), sb.ToString());
            return 0;
        }

        int Run(string[] args)
        {
            AppDomain.CurrentDomain.ProcessExit += (s, e) => FpsMonitor.Stop(); // Discord removes Playing Quillion by itself when Quillion closes
            bool teamTest = args.Length > 2 && args[0] == "--teamtest", profileTest = args.Length > 1 && args[0] == "--profiletest", chatTest = args.Length > 3 && args[0] == "--chattest";
            selfTest = args.Length > 0 && args[0] == "--selftest" || teamTest || profileTest || chatTest;
            if (selfTest && args.Length > 1) shotDir = args[1];
            isAdmin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
            modernStandby = Native.IsModernStandby();
            logDir = IOPath.Combine(DeskUser.Local, "Quillion"); // same settings + music history as admin and as you
            string oldDir = IOPath.Combine(DeskUser.Local, "PulseOptimizer"); // the app was called Pulse before 2.4: keep its settings
            try { if (!Directory.Exists(logDir) && Directory.Exists(oldDir)) Directory.Move(oldDir, logDir); } catch { }
            try { Directory.CreateDirectory(logDir); } catch { }
            logFile = IOPath.Combine(logDir, "activity.log");
            Settings.Load(logDir);
            Settings.Test = selfTest || args.Length > 0 && (args[0] == "--ramtest" || args[0] == "--stresstest");
            string testLook = selfTest ? Environment.GetEnvironmentVariable("QUILLION_LOOK") : null; // "Solid,Ocean,Sidebar", in memory only
            if (testLook != null) { var l = testLook.Split(','); Settings.SetMem("look", l[0]); Settings.SetMem("accent", l[1]); Settings.SetMem("layout", l[2]); Settings.SetMem("wall", null); }

            // Low-memory mode: software rendering avoids the GPU driver's large memory footprint,
            // and batch GC keeps the managed heap small. The UI is simple, so it stays smooth.
            // (Settings › Smoothness & RAM can trade more RAM for the graphics card and smoother motion)
            ApplyBudgetAtStart();

            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.DispatcherUnhandledException += (s, e) =>
            {
                uiErrors++;
                if (uiErrorList.Count < 50) uiErrorList.Add(e.Exception.GetType().Name + ": " + e.Exception.Message + "\r\n" + e.Exception.StackTrace);
                try { Log("Unexpected error: " + e.Exception.Message, "error"); } catch { } e.Handled = true;
            };

            foreach (var n in new[] { "row_tweak", "row_clean", "row_startup", "card_tool", "row_reco", "row_proc" })
                tpl[n] = ReadResourceText(n + ".xaml");
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("main.xaml"))
                win = (Window)XamlReader.Load(s);
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("pulse.ico"))
                    if (s != null) win.Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            }
            catch { }

            SetupZoom();
            var wa = SystemParameters.WorkArea;
            if (win.Height > wa.Height - 20) win.Height = Math.Max(win.MinHeight, wa.Height - 20);
            if (win.Width > wa.Width - 20) win.Width = Math.Max(win.MinWidth, wa.Width - 20);

            tweaks = Catalog.BuildTweaks();
            cleanTargets = Catalog.BuildCleanTargets();
            tools = Catalog.BuildTools();
            Avatar.Dir = profileTest || chatTest ? args[1] : logDir;
            ApplyLook();
            WireUp();
            ApplyLayout();
            SetupAura();
            LoadAvatarUi();

            if (profileTest) { ProfileTest(args[1]); return 0; }
            if (chatTest) { ChatTest(args[1], args[2], args[3]); return 0; }
            if (teamTest) { TeamTest(args[1], args[2]); return 0; }
            if (selfTest) { RunSelfTest(); return 0; }

            win.ContentRendered += (s, e) => { if (!started) { started = true; Initialize(); } };
            if (args.Length > 1 && args[0] == "--ramtest") RamTest(args[1]);
            if (args.Length > 1 && args[0] == "--stresstest") StressTest(args[1], args.Length > 2 ? int.Parse(args[2]) : 120, args.Length > 3);
            app.Run(win);
            return 0;
        }

        static string ReadResourceText(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var r = new StreamReader(s, Encoding.UTF8))
                return r.ReadToEnd();
        }

        T E<T>(string name) where T : class { return win.FindName(name) as T; }
        static T F<T>(FrameworkElement root, string name) where T : class { return root.FindName(name) as T; }
        FrameworkElement Tpl(string name) { return (FrameworkElement)XamlReader.Parse(tpl[name]); }

        static SolidColorBrush Brush(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        static string Bytes(double b)
        {
            if (b < 0) return "-";
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            int i = 0;
            while (b >= 1024 && i < 4) { b /= 1024; i++; }
            return i == 0 ? ((long)b).ToString(Inv) + " B" : b.ToString("0.0", Inv) + " " + u[i];
        }

        // ------------------------------------------------------------ logging / busy
        void Log(string msg, string level = "info")
        {
            string line = "[" + DateTime.Now.ToString("HH:mm:ss", Inv) + "] " + msg;
            try { File.AppendAllText(logFile, DateTime.Now.ToString("yyyy-MM-dd ", Inv) + line + Environment.NewLine, Encoding.UTF8); } catch { }
            if (win == null) return;
            var box = E<TextBox>("LogBox");
            if (box.LineCount > 800) box.Clear();
            box.AppendText(line + Environment.NewLine);
            box.ScrollToEnd();
            E<TextBlock>("StatusText").Text = msg;
            string c = level == "ok" ? "#3DDC84" : level == "warn" ? "#F5A524" : level == "error" ? "#FF5C5C" : Acc;
            E<Ellipse>("StatusDot").Fill = Brush(c);
        }

        void SetBusy(int delta)
        {
            busy = Math.Max(0, busy + delta);
            E<ProgressBar>("BusyBar").Visibility = busy > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (busy == 0) ScheduleCompact();
        }

        DispatcherTimer compactTimer;
        /// After work finishes: give all temporary memory back to Windows so the app stays small.
        void ScheduleCompact()
        {
            if (compactTimer == null)
            {
                compactTimer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(2) };
                compactTimer.Tick += (s, e) => { compactTimer.Stop(); CompactMemory(); };
            }
            compactTimer.Stop();
            compactTimer.Start();
        }

        static void CompactMemory()
        {
            try
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            catch { }
            if (!Budget.NoTrim) Native.TrimSelf();
        }

        /// Runs work on a background thread and calls done on the UI thread - the window never freezes.
        void Bg<T>(string label, Func<T> work, Action<T> done)
        {
            SetBusy(1);
            Task.Run(work).ContinueWith(t => win.Dispatcher.BeginInvoke(new Action(() =>
            {
                SetBusy(-1);
                if (t.IsFaulted) { Log(label + " failed: " + t.Exception.GetBaseException().Message, "error"); return; }
                try { done(t.Result); } catch (Exception ex) { Log(label + ": " + ex.Message, "error"); }
            })));
        }

        MessageBoxResult Ask(string text, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage icon = MessageBoxImage.Information)
        {
            if (win != null && win.IsVisible) return MessageBox.Show(win, text, AppName, buttons, icon);
            return MessageBox.Show(text, AppName, buttons, icon);
        }

        static Border Badge(string text, string kind)
        {
            string bg = "#222736", fg = "#9AA0B2";
            switch (kind)
            {
                case "green": bg = "#16301F"; fg = "#3DDC84"; break;
                case "orange": bg = "#33270F"; fg = "#F5A524"; break;
                case "purple": bg = AccA(0x2E); fg = Theme.Hex(Theme.Lerp(Theme.Acc1, Colors.White, 0.35)); break;
                case "red": bg = "#3A1A1F"; fg = "#FF7A7A"; break;
                case "blue": bg = "#172A45"; fg = "#7FB2FF"; break;
            }
            if (Theme.Look == "Quillion")
                return new Border
                {
                    Margin = new Thickness(10, 1, 0, 1), VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = text, FontSize = 12, Foreground = kind == "red" || kind == "orange" ? Brush(fg) : (Brush)Application.Current.MainWindow.FindResource("Muted") }
                };
            return new Border
            {
                Background = Brush(bg), CornerRadius = new CornerRadius(4), Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 1, 0, 1), VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = text, FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Brush(fg) }
            };
        }

        /// Rings glide to their new value (see Animate in AppLook.cs).
        void SetRing(Ellipse e, double pct, double diameter, double thickness)
        {
            double circ = Math.PI * (diameter - thickness) / thickness;
            Animate(e, Math.Max(0, Math.Min(100, pct)), v => { e.StrokeDashArray = new DoubleCollection { circ * v / 100.0, 1000 }; e.Opacity = v < 0.5 ? 0 : 1; });
        }
        /// Numbers count up / down to their new value.
        void Num(TextBlock t, double v, string suffix) { Animate(t, v, x => t.Text = Math.Round(x).ToString(Inv) + suffix); }

        static string LoadColor(double p, string normal) { return p >= 90 ? "#FF5C5C" : p >= 75 ? "#F5A524" : normal; }

        // ------------------------------------------------------------ wiring
        void WireUp()
        {
            E<TextBlock>("VersionText").Text = AppName + " v" + Version + "  \u00B7  Created by Silent";
            if (!isAdmin)
            {
                E<Ellipse>("AdminDot").Fill = Brush("#F5A524");
                E<TextBlock>("AdminText").Text = "Limited mode";
                E<TextBlock>("AdminSub").Text = "Some features need administrator rights";
                E<Button>("BtnElevate").Visibility = Visibility.Visible;
            }
            foreach (var p in Pages)
            {
                string page = p;
                E<RadioButton>("Nav" + p).Checked += (s, e) => ShowPage(page);
            }
            LoadPlugins(); // their pages wire themselves
            WireNav();
            WireGame();
            WireSettings();
            WireMusic();
            WireDiscord();
            WirePresence();
            WireChat();
            WireSupport();
            WireTeam();
            WireCrosshair();
            WireResBoost();
            WireFrameGen();
            WireMotion();
            WireBudget();
            WireWallpaper();
            WireLyrics();
            var ovAvatar = E<ToggleButton>("OvAvatar");
            ovAvatar.IsChecked = Settings.Get("ovAvatar") == "1";
            ovAvatar.Click += (s, e) =>
            {
                Settings.Set("ovAvatar", ovAvatar.IsChecked == true ? "1" : "0");
                if (overlay != null) overlay.SetLook(Theme.Acc1, avatarImg, ovAvatar.IsChecked == true);
                if (ovAvatar.IsChecked == true && avatarImg == null) Log("Set your avatar on your Profile page first - then it shows up in the overlay.", "info");
            };
            E<Button>("BtnMin").Click += (s, e) => win.WindowState = WindowState.Minimized;
            E<Button>("BtnMax").Click += (s, e) => win.WindowState = win.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            E<Button>("BtnClose").Click += (s, e) => win.Close();
            win.StateChanged += (s, e) =>
            {
                bool max = win.WindowState == WindowState.Maximized;
                E<Border>("Root").Margin = new Thickness(max ? 7 : 0);
                E<Button>("BtnMax").Content = max ? "" : "";
                if (win.WindowState == WindowState.Minimized) { if (liveTimer != null) liveTimer.Stop(); if (!Budget.NoTrim) Native.TrimSelf(); }
                else if (liveTimer != null && started) liveTimer.Start();
            };
            win.Closed += (s, e) =>
            {
                PfFlush(); // what you typed just before closing
                CalmStop(); // other apps get their normal speed back
                PlugClose(); // plugins undo what must not stay on
                ScreenColor.Stop(); // normal colours again (Windows would do it too)
                if (liveTimer != null) liveTimer.Stop();
                if (autoRamTimer != null) autoRamTimer.Stop();
                if (ovTimer != null) ovTimer.Stop();
                if (gameTimer != null) gameTimer.Stop();
                MusicOnClose();
                if (!string.IsNullOrEmpty(Settings.Get("gbPrevOverlay"))) RestoreBoost(false);
                FpsMonitor.Stop();
                if (overlay != null) overlay.Close();
                OvPartsClose();
                try { UnregisterHotKey(new System.Windows.Interop.WindowInteropHelper(win).Handle, HotkeyId); } catch { }
                try { UnregisterHotKey(new System.Windows.Interop.WindowInteropHelper(win).Handle, HotkeyId + 1); } catch { }
                try { UnregisterHotKey(new System.Windows.Interop.WindowInteropHelper(win).Handle, HotkeyId + 2); LyricsHide(); } catch { }
                if (crosshair != null) crosshair.Close();
                ChatHotkey(false); ChatPopClose(); ChatNewsClose(); if (chat != null) chat.Stop();
                if (resBoosted || Settings.Get("resActive") == "1") { Screen.Restore(); Settings.Set("resActive", null); }
            };
            win.SourceInitialized += (s, e) =>
            {
                var h = new System.Windows.Interop.WindowInteropHelper(win).Handle;
                // Ctrl + Shift + F (MOD_CONTROL | MOD_SHIFT | MOD_NOREPEAT)
                if (!RegisterHotKey(h, HotkeyId, 0x0002 | 0x0004 | 0x4000, 0x46)) Log("Hotkey Ctrl+Shift+F is already used by another app.", "warn");
                // Ctrl + Shift + X: crosshair
                if (!RegisterHotKey(h, HotkeyId + 1, 0x0002 | 0x0004 | 0x4000, 0x58)) Log("Hotkey Ctrl+Shift+X is already used by another app.", "warn");
                if (!RegisterHotKey(h, HotkeyId + 2, 0x0002 | 0x0004 | 0x4000, 0x4C)) Log("Hotkey Ctrl+Shift+L is already used by another app.", "warn");
                if (!selfTest && !RegisterHotKey(h, HotkeyId + 4, 0x0002 | 0x0004 | 0x4000, 0x4B)) Log("Hotkey Ctrl+Shift+K (Game colors) is already used by another app.", "warn");
                // a second start of Quillion asks this window to come forward (also when this one runs as admin)
                try { ChangeWindowMessageFilterEx(h, ShowMeMsg, 1 /*MSGFLT_ALLOW*/, IntPtr.Zero); ChangeWindowMessageFilterEx(h, ExitMsg, 1, IntPtr.Zero); } catch { }
                System.Windows.Interop.HwndSource.FromHwnd(h).AddHook((IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
                {
                    if (msg == 0x0312 && wp.ToInt32() == HotkeyId) { SetOverlay(overlay == null || !overlay.IsVisible); handled = true; }
                    if (msg == 0x0312 && wp.ToInt32() == HotkeyId + 1) { CrosshairHotkey(); handled = true; }
                    if (msg == 0x0312 && wp.ToInt32() == HotkeyId + 2) { LyricsHotkey(); handled = true; }
                    if (msg == 0x0312 && wp.ToInt32() == HotkeyId + 3) { ChatPopToggle(); handled = true; }
                    if (msg == 0x0312 && wp.ToInt32() == HotkeyId + 4) { ColHotkey(); handled = true; }
                    Action plugKey; if (msg == 0x0312 && plugKeys.TryGetValue(wp.ToInt32(), out plugKey)) { try { plugKey(); } catch (Exception ex) { Log("A plugin hotkey had a problem: " + ex.Message, "warn"); } handled = true; }
                    if (msg == ExitMsg && msg != 0) { handled = true; win.Dispatcher.BeginInvoke(new Action(() => win.Close())); }
                    if (msg == ShowMeMsg && msg != 0)
                    {
                        if (win.WindowState == WindowState.Minimized) win.WindowState = WindowState.Normal;
                        win.Show(); win.Activate(); win.Topmost = true; win.Topmost = false;
                        if (started) win.Dispatcher.BeginInvoke(new Action(PlugInbox)); // a .qln opened while Quillion runs
                        handled = true;
                    }
                    return IntPtr.Zero;
                });
            };

            // overlay page
            var ovToggle = E<ToggleButton>("OvToggle");
            ovToggle.Click += (s, e) => SetOverlay(ovToggle.IsChecked == true);
            foreach (var c in new[] { "TopLeft", "TopRight", "BottomLeft", "BottomRight" })
            {
                string corner = c;
                E<Button>("Ov" + c).Click += (s, e) => { Settings.Set("ovCorner", corner); UpdateOverlayButtons(); if (overlay != null) overlay.Place(corner); };
            }
            var ovStats = E<ToggleButton>("OvStats");
            ovStats.IsChecked = Settings.Get("ovStats") != "0";
            ovStats.Click += (s, e) => { Settings.Set("ovStats", ovStats.IsChecked == true ? "1" : "0"); OvPartsUpdate(); };
            WireOverlayParts();
            var ovFrame = E<ToggleButton>("OvFrame");
            ovFrame.IsChecked = Settings.Get("ovFrame") == "1";
            ovFrame.Click += (s, e) => Settings.Set("ovFrame", ovFrame.IsChecked == true ? "1" : "0");
            UpdateOverlayButtons();

            E<Button>("BtnElevate").Click += (s, e) => RestartAsAdmin();
            E<Button>("BtnOptimize").Click += (s, e) => OneClick();
            E<Button>("BtnScan").Click += (s, e) => StartScan();
            E<Button>("BtnClean").Click += (s, e) => CleanSelectedClicked();
            E<Button>("BtnApplyRec").Click += (s, e) => ApplyTweaksWithRestore(tweaks.Where(t => t.Rec && CanUse(t) && !t.IsOn).ToList(), "recommended");
            E<Button>("BtnRevertAll").Click += (s, e) => RevertTweaks(tweaks.Where(t => t.Cat != Catalog.CatLaptop && t.Cat != Catalog.CatMemory && !t.Cat.StartsWith("p:")).ToList());
            E<Button>("BtnLaptopApply").Click += (s, e) => ApplyTweaksWithRestore(tweaks.Where(t => t.Cat == Catalog.CatLaptop && t.Rec && CanUse(t) && t.Managed == null && !t.IsOn).ToList(), "laptop");
            E<Button>("BtnLaptopUndo").Click += (s, e) => RevertTweaks(tweaks.Where(t => t.Cat == Catalog.CatLaptop).ToList());
            E<Button>("PmEff").Click += (s, e) => SetPowerMode("Efficiency");
            E<Button>("PmBal").Click += (s, e) => SetPowerMode("Balanced");
            E<Button>("PmPerf").Click += (s, e) => SetPowerMode("Performance");
            E<Button>("PlanBal").Click += (s, e) => SetPlan("Balanced");
            E<Button>("PlanHigh").Click += (s, e) => SetPlan("High");
            E<Button>("PlanUlt").Click += (s, e) => SetPlan("Ultimate");
            E<Button>("BtnStartupRefresh").Click += (s, e) => { BuildStartupList(); UpdateHealth(); Log("Startup list refreshed."); };
            E<Button>("BtnOpenLog").Click += (s, e) => { try { Process.Start("explorer.exe", "\"" + logDir + "\""); } catch { } };
            E<Button>("BtnFreeRam").Click += (s, e) => FreeRam(false);
            E<Button>("BtnProcRefresh").Click += (s, e) => BuildProcList();
            var auto = E<ToggleButton>("AutoRamToggle");
            auto.IsChecked = Settings.Get("autoRam") == "1";
            auto.Click += (s, e) =>
            {
                Settings.Set("autoRam", auto.IsChecked == true ? "1" : "0");
                Log(auto.IsChecked == true ? "Auto RAM optimization turned on (above 85% memory use)." : "Auto RAM optimization turned off.", "ok");
            };
        }

        void RestartAsAdmin()
        {
            try
            {
                Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--elevated") { UseShellExecute = true, Verb = "runas" });
                Application.Current.Shutdown();
            }
            catch { Log("Administrator rights were not granted.", "warn"); }
        }

        void ShowPage(string name)
        {
            foreach (var p in Pages)
                E<FrameworkElement>("Page" + p).Visibility = p == name ? Visibility.Visible : Visibility.Collapsed;
            SetHover(null);
            if (curPage == "Team" && name != "Team") TeamLeave();
            if (curPage == "Profile" && name != "Profile") ProfileLeave();
            if (curPage == "Dashboard" && name != "Dashboard") HomeLeave();
            if (curPage == "Colors" && name != "Colors") GameColorsLeave();
            if (curPage == "Get" && name != "Get") GetAppsLeave();
            if (curPage == "Fast" && name != "Fast") FasterAppsLeave();
            if (curPage == "Plugins" && name != "Plugins") PluginsLeave();
            PlugLeave(curPage, name);
            bool leftChat = curPage == "Chat" && name != "Chat";
            if (leftChat) ChatLeave();
            SyncNav(name);
            if (leftChat) ChatNav();
            ReleaseWaiting();
            if (Budget.CacheAlways) CachePage(name);
            AnimatePage(E<FrameworkElement>("Page" + name));
            var pageSv = E<FrameworkElement>("Page" + name) as ScrollViewer;
            if (Motion && pageSv != null) win.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { if (pageSv.IsVisible) HideBelowFold(pageSv, 0); }));
            if (name == "Game") { RenderGameHero(); if (started) ScanGames(true); }
            if (name == "Settings") BuildSettingsLists();
            if (name == "Team") ShowTeam();
            if (name == "Profile") { ShowProfile(); TagSoon(); }
            if (name == "Colors") ShowGameColors();
            if (name == "Get") ShowGetApps();
            if (name == "Fast") ShowFasterApps();
            if (name == "Plugins") ShowPlugins();
            PlugShow(name);
            if (name == "Chat") ShowChat();
            if (name == "Crosshair") { BuildXhProfiles(); BuildXhScreens(); }
            if (name == "Game") RenderFrameGen();
            if (name == "Music") MusicTick();
            if (name == "Discord") DiscordUi();
            if (name == "Dashboard") { UpdateHealth(); ShowHome(); }
            if (name == "Laptop") { UpdatePowerUi(); SyncToggles(); BuildAwake(); }
            if (name == "Performance") { SyncToggles(); BuildPc(); }
            if (name == "Memory") { UpdateMemoryHero(); BuildProcList(); SyncToggles(); }
        }

        /// Once, in version 3: who chose a style or colour before keeps it, unless they want to try the new look.
        void OfferNewLook()
        {
            if (selfTest || Settings.Get("v3") != null) return;
            string look = Settings.Get("look"), accent = Settings.Get("accent");
            if (look == "Quillion" || look == null && accent == null) { Settings.Set("v3", "1"); return; }
            // only when you are looking at Quillion, so it never jumps up during a game
            if (!win.IsVisible || win.WindowState == WindowState.Minimized || !win.IsActive)
            {
                EventHandler again = null;
                again = (s, e) => { win.Activated -= again; win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(OfferNewLook)); };
                win.Activated += again;
                return;
            }
            Settings.Set("v3", "1");
            if (Ask("Quillion 3 has a new look: calm, flat and with one colour.\n\nDo you want to try it? Your old style stays in Settings, so you can always go back.", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            foreach (var k in new[] { "look", "accent", "aura" }) { Settings.SetMem(k + "Old", Settings.Get(k)); Settings.SetMem(k, null); }
            Settings.Save();
            ThemeChanged();
            Log("The new look is on. Your old style was " + (look ?? "Glass") + (accent != null ? " with " + accent : "") + ". You can pick it again in Settings.", "ok");
        }

        // ------------------------------------------------------------ init
        void Initialize()
        {
            if (!Native.CapSelf()) Log("Could not set the RAM limit - Quillion trims itself instead.", "warn");
            LoadAvatarUi();
            FillDeviceInfo();
            Native.CpuUsage();
            BuildCleanList();
            BuildTweakLists();
            BuildStartupList();
            BuildToolList();
            UpdatePowerUi();
            UpdateLive();
            UpdateHealth();
            Log(AppName + " " + Version + " started (" + (isAdmin ? "administrator" : "limited") + " mode).");
            StartScan();

            liveTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(1500) };
            liveTimer.Tick += (s, e) =>
            {
                liveTick++;
                bool dash = E<FrameworkElement>("PageDashboard").Visibility == Visibility.Visible;
                bool mem = E<FrameworkElement>("PageMemory").Visibility == Visibility.Visible;
                if (dash || mem) UpdateLive(); else SampleCpu();
                if (mem) UpdateMemoryHero();
                if (dash && liveTick % 40 == 0) UpdateHealth();
                if (liveTick % 4 == 0) UpdateSelfRam();
                if (liveTick % 200 == 0 && !Budget.NoTrim) Native.TrimSelf();
            };
            liveTimer.Start();

            autoRamTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(20) };
            autoRamTimer.Tick += (s, e) =>
            {
                if (Settings.Get("autoRam") != "1" || ramBusy) return;
                var m = Native.Memory();
                double pct = 100.0 - m.ullAvailPhys * 100.0 / Math.Max(1, m.ullTotalPhys);
                if (pct >= 85 && (DateTime.Now - lastAutoRam).TotalMinutes >= 3) { lastAutoRam = DateTime.Now; FreeRam(true); }
            };
            autoRamTimer.Start();

            if (!isAdmin) E<TextBlock>("OvStatus").Text = "FPS counting needs administrator rights (Windows rule). Use 'Restart as admin' in the sidebar.";
            if (Settings.Get("overlay") == "1" && !selfTest) SetOverlay(true);
            if (!selfTest) OvPartsUpdate();
            StartGameWatcher();
            StartGameColors();
            StartLaptopKeeper();
            StartFasterApps();
            StartPlugins();
            PlugFileType();
            StartMusic();
            StartAwake();
            StartChat();
            StartServerTag();
            if (curPage == "Dashboard") ShowHome();
            BuildSettingsLists();
            win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(OfferNewLook));

            // keep the app itself light
            ScheduleCompact();
            UpdateSelfRam();
        }

        void UpdateSelfRam()
        {
            try
            {
                using (var p = Process.GetCurrentProcess())
                {
                    long ws = p.WorkingSet64;
                    if (ws > Native.RamCap - 2L * 1024 * 1024) { Native.TrimSelf(); p.Refresh(); ws = p.WorkingSet64; } // stay under the cap
                    E<TextBlock>("SelfRam").Text = "App RAM: " + Bytes(ws);
                }
            }
            catch { }
        }

        void FillDeviceInfo()
        {
            string bios = "HKLM\\HARDWARE\\DESCRIPTION\\System\\BIOS";
            string dev = ((Reg.Str(bios, "SystemManufacturer") ?? "") + " " + (Reg.Str(bios, "SystemProductName") ?? "")).Trim();
            string nt = "HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion";
            string prod = Reg.Str(nt, "ProductName") ?? "Windows";
            string build = Reg.Str(nt, "CurrentBuild") ?? "";
            int b; if (int.TryParse(build, out b) && b >= 22000) prod = prod.Replace("Windows 10", "Windows 11");
            string ver = Reg.Str(nt, "DisplayVersion");
            string os = prod + (string.IsNullOrEmpty(ver) ? "" : " " + ver) + " (build " + build + ")";
            string cpu = (Reg.Str("HKLM\\HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0", "ProcessorNameString") ?? "").Trim();
            while (cpu.Contains("  ")) cpu = cpu.Replace("  ", " ");
            var gpus = new List<string>();
            string cls = "HKLM\\SYSTEM\\CurrentControlSet\\Control\\Class\\{4d36e968-e325-11ce-bfc1-08002be10318}";
            foreach (var k in Reg.SubKeys(cls))
            {
                if (k.Length != 4) continue;
                string d = Reg.Str(cls + "\\" + k, "DriverDesc");
                if (!string.IsNullOrEmpty(d) && !gpus.Contains(d) && d.IndexOf("Basic Display", StringComparison.OrdinalIgnoreCase) < 0 && d.IndexOf("Remote", StringComparison.OrdinalIgnoreCase) < 0) gpus.Add(d);
            }
            SetInfo("InfoDevice", dev);
            SetInfo("InfoOS", os);
            SetInfo("InfoCPU", cpu);
            SetInfo("InfoGPU", gpus.Count > 0 ? string.Join(" + ", gpus) : "Unknown");
            // "two GPUs" only matters when one of them is a separate gaming GPU (NVIDIA / AMD Radeon RX / Intel Arc)
            bool discrete = gpus.Any(gn => gn.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 || gn.IndexOf("GeForce", StringComparison.OrdinalIgnoreCase) >= 0
                || gn.IndexOf("Radeon RX", StringComparison.OrdinalIgnoreCase) >= 0 || gn.IndexOf("Arc(TM) A", StringComparison.OrdinalIgnoreCase) >= 0 || gn.IndexOf("Arc A", StringComparison.OrdinalIgnoreCase) >= 0);
            gpuCount = discrete && gpus.Count > 1 ? 2 : 1;
            SetInfo("InfoRAM", Bytes(Native.Memory().ullTotalPhys) + " RAM");
        }
        void SetInfo(string name, string text) { var t = E<TextBlock>(name); t.Text = string.IsNullOrEmpty(text) ? "Unknown" : text; t.ToolTip = t.Text; }

        // ------------------------------------------------------------ live dashboard
        // the last two minutes of processor load, one point per 1.5 seconds
        const int CpuPoints = 80;
        readonly Queue<double> cpuPast = new Queue<double>();
        double SampleCpu()
        {
            double v = Native.CpuUsage();
            cpuPast.Enqueue(v);
            while (cpuPast.Count > CpuPoints) cpuPast.Dequeue();
            return v;
        }
        void DrawCpuLine()
        {
            var c = E<Canvas>("CpuCanvas");
            double w = c.ActualWidth, h = c.ActualHeight;
            if (w <= 0 || h <= 0) return;
            // not enough history yet: the line starts calm on the left
            var past = cpuPast.ToArray();
            // the scale follows the busiest moment, so small changes stay visible too
            double top = Math.Max(30, past.Length > 0 ? past.Max() * 1.1 : 0);
            var p = new PointCollection(CpuPoints);
            for (int i = 0; i < CpuPoints; i++)
            {
                int k = i - (CpuPoints - past.Length);
                double v = k < 0 ? (past.Length > 0 ? Math.Min(past[0], 12) : 0) : past[k];
                p.Add(new Point(i * w / (CpuPoints - 1), h - 4 - Math.Max(0, Math.Min(1, v / top)) * (h - 12)));
            }
            p.Freeze();
            E<System.Windows.Shapes.Polyline>("CpuLine").Points = p;
        }
        /// A thin bar under a figure. color null = the accent colour.
        void SetBar(string name, double pct, string color)
        {
            pct = Math.Max(0, Math.Min(100, pct));
            E<ColumnDefinition>(name + "On").Width = new GridLength(pct, GridUnitType.Star);
            E<ColumnDefinition>(name + "Off").Width = new GridLength(100 - pct, GridUnitType.Star);
            var b = E<Border>(name + "Bar");
            if (color == null) b.SetResourceReference(Border.BackgroundProperty, "Accent"); else b.Background = Brush(color);
        }

        void UpdateLive()
        {
            double cpu = SampleCpu();
            DrawCpuLine();
            SetBar("Cpu", cpu, cpu >= 75 ? LoadColor(cpu, Acc) : null);
            Num(E<TextBlock>("CpuVal"), cpu, "%");

            var m = Native.Memory();
            if (m.ullTotalPhys > 0)
            {
                double used = m.ullTotalPhys - m.ullAvailPhys;
                ramPct = used * 100.0 / m.ullTotalPhys;
                SetBar("Ram", ramPct, ramPct >= 75 ? LoadColor(ramPct, Acc) : null);
                Num(E<TextBlock>("RamVal"), ramPct, "%");
                E<TextBlock>("RamSub").Text = Bytes(used) + " of " + Bytes(m.ullTotalPhys) + " used";
            }

            try
            {
                string sys = IOPath.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
                var d = new DriveInfo(sys);
                double usedPct = (d.TotalSize - d.AvailableFreeSpace) * 100.0 / d.TotalSize;
                diskFreePct = 100 - usedPct;
                SetBar("Disk", usedPct, usedPct >= 75 ? LoadColor(usedPct, Acc) : null);
                E<TextBlock>("DiskTitle").Text = "Disk " + sys.TrimEnd('\\');
                Num(E<TextBlock>("DiskVal"), usedPct, "%");
                E<TextBlock>("DiskSub").Text = Bytes(d.AvailableFreeSpace) + " free of " + Bytes(d.TotalSize);
            }
            catch { }

            Native.SYSTEM_POWER_STATUS ps;
            if (Native.GetSystemPowerStatus(out ps) && (ps.BatteryFlag & 128) == 0 && ps.BatteryLifePercent <= 100)
            {
                double bp = ps.BatteryLifePercent;
                SetBar("Bat", bp, bp <= 20 && ps.ACLineStatus != 1 ? "#FF5C5C" : null);
                Num(E<TextBlock>("BatVal"), bp, "%");
                string state = "On battery";
                if (ps.ACLineStatus == 1) state = (ps.BatteryFlag & 8) != 0 ? "Plugged in, charging" : "Plugged in";
                else if (ps.BatteryLifeTime > 0) state = "About " + (ps.BatteryLifeTime / 3600) + "h " + ((ps.BatteryLifeTime % 3600) / 60).ToString("00", Inv) + "m left";
                E<TextBlock>("BatSub").Text = state;
            }
            else
            {
                SetBar("Bat", 0, null);
                E<TextBlock>("BatVal").Text = "AC";
                E<TextBlock>("BatSub").Text = "No battery (desktop PC)";
            }

            uptimeH = Native.GetTickCount64() / 3600000.0;
            int days = (int)(uptimeH / 24), hrs = (int)(uptimeH % 24), mins = (int)((uptimeH * 60) % 60);
            E<TextBlock>("InfoUptime").Text = days > 0 ? days + "d " + hrs + "h " + mins + "m" : hrs + "h " + mins + "m";
        }

        class Reco { public string Level, Text, Button, Target; }

        void UpdateHealth()
        {
            int score = 100;
            var recos = new List<Reco>();
            Action<string, string, string, string> add = (lv, tx, bt, tg) => recos.Add(new Reco { Level = lv, Text = tx, Button = bt, Target = tg });

            if (diskFreePct >= 0)
            {
                if (diskFreePct < 10) { score -= 25; add("bad", "Your system drive is almost full (" + diskFreePct.ToString("0", Inv) + "% free). Windows slows down when the disk is full.", "Clean up", "Cleanup"); }
                else if (diskFreePct < 20) { score -= 10; add("warn", "Disk space is getting low (" + diskFreePct.ToString("0", Inv) + "% free).", "Clean up", "Cleanup"); }
            }
            if (junkBytes > 1L << 30) { score -= 15; add("warn", Bytes(junkBytes) + " of junk files can be removed.", "Clean up", "Cleanup"); }
            else if (junkBytes > 200L << 20) { score -= 5; add("info", Bytes(junkBytes) + " of junk files can be removed.", "Clean up", "Cleanup"); }

            int lapPending = tweaks.Count(t => t.Cat == Catalog.CatLaptop && t.Rec && CanUse(t) && t.IsAvailable && t.Managed == null && !t.IsOn);
            if (lapPending > 0) { score -= Math.Min(12, 2 * lapPending); add("warn", lapPending + (lapPending == 1 ? " laptop tweak is" : " laptop tweaks are") + " not on yet.", "Laptop Optimize", "Laptop"); }
            int memPending = tweaks.Count(t => t.Cat == Catalog.CatMemory && t.Rec && CanUse(t) && !t.IsOn);
            if (memPending > 0) { score -= Math.Min(8, 2 * memPending); add("info", memPending + (memPending == 1 ? " memory tweak" : " memory tweaks") + " can free up RAM.", "Memory", "Memory"); }
            int pending = tweaks.Count(t => t.Rec && t.Cat != Catalog.CatLaptop && t.Cat != Catalog.CatMemory && !t.Cat.StartsWith("p:") && CanUse(t) && !t.IsOn);
            if (pending > 0) { score -= Math.Min(15, 3 * pending); add("warn", pending + (pending == 1 ? " recommended tweak is" : " recommended tweaks are") + " not on yet.", "Review", "Performance"); }

            if (startupEnabled > 10) { score -= 10; add("warn", startupEnabled + " apps start with Windows. Disable the ones you do not need.", "Manage", "Startup"); }
            else if (startupEnabled > 5) { score -= 5; add("info", startupEnabled + " apps start with Windows.", "Manage", "Startup"); }
            if (uptimeH >= 168) { score -= 10; add("warn", "Your PC has not fully restarted for " + (int)(uptimeH / 24) + " days. A restart clears memory and finishes updates.", null, null); }
            else if (uptimeH >= 72) { score -= 3; add("info", "Last full restart was " + (int)(uptimeH / 24) + " days ago.", null, null); }
            if (ramPct >= 85) { score -= 8; add("warn", "Memory is " + ramPct.ToString("0", Inv) + "% full. Free up RAM or close apps.", "Free RAM", "Memory"); }
            if (!isAdmin) add("info", "Quillion runs without administrator rights. The FPS counter, deep RAM cleaning and system tweaks need them.", "Restart as admin", "Elevate");

            score = Math.Max(0, Math.Min(100, score));
            Num(E<TextBlock>("HealthScore"), score, "");
            string label, color, hint;
            if (score >= 90) { label = "Excellent"; color = "#3DDC84"; hint = "Your PC is in great shape"; }
            else if (score >= 75) { label = "Good"; color = Acc; hint = "A few quick fixes are left"; }
            else if (score >= 55) { label = "Fair"; color = "#F5A524"; hint = "Some things slow your PC down"; }
            else { label = "Needs attention"; color = "#FF5C5C"; hint = "Your PC needs some attention"; }
            E<TextBlock>("HealthLabel").Text = label;
            E<TextBlock>("HealthHint").Text = hint;
            E<Ellipse>("HealthDot").Fill = Brush(color);

            var list = E<StackPanel>("RecoList");
            list.Children.Clear();
            if (recos.Count == 0) add("ok", "Everything looks good. No action needed right now.", null, null);
            foreach (var r in recos)
            {
                var row = Tpl("row_reco");
                var icon = F<TextBlock>(row, "Icon");
                switch (r.Level)
                {
                    case "bad": icon.Text = ""; icon.Foreground = Brush("#FF5C5C"); break;
                    case "warn": icon.Text = ""; icon.Foreground = Brush("#F5A524"); break;
                    case "ok": icon.Text = ""; icon.Foreground = Brush("#3DDC84"); break;
                    default: icon.Text = ""; icon.Foreground = Brush(Acc); break;
                }
                F<TextBlock>(row, "Text").Text = r.Text;
                var go = F<Button>(row, "Go");
                if (r.Button != null)
                {
                    go.Content = r.Button;
                    string target = r.Target;
                    go.Click += (s, e) => { if (target == "Elevate") RestartAsAdmin(); else E<RadioButton>("Nav" + target).IsChecked = true; };
                }
                else go.Visibility = Visibility.Collapsed;
                list.Children.Add(row);
            }
            int on = tweaks.Count(t => t.Cat != Catalog.CatLaptop && t.Cat != Catalog.CatMemory && !t.Cat.StartsWith("p:") && t.IsOn);
            int total = tweaks.Count(t => t.Cat != Catalog.CatLaptop && t.Cat != Catalog.CatMemory && !t.Cat.StartsWith("p:"));
            E<TextBlock>("TweakSummary").Text = on + " of " + total + " tweaks active";
            int lapOn = tweaks.Count(t => t.Cat == Catalog.CatLaptop && t.Managed == null && t.IsOn);
            int lapTotal = tweaks.Count(t => t.Cat == Catalog.CatLaptop && t.Managed == null);
            E<TextBlock>("LaptopScore").Text = lapOn + " of " + lapTotal + " active";
        }

        // ------------------------------------------------------------ tweaks
        bool CanUse(Tweak t) { return !t.Admin || isAdmin; }

        bool RunTweak(Tweak t, bool enable)
        {
            if (!CanUse(t)) { Log("'" + t.Name + "' needs administrator rights.", "warn"); return false; }
            try
            {
                if (enable) t.Apply(); else t.Revert();
                if (t.Power) Settings.Set("keep." + t.Id, enable ? "1" : null); // Quillion keeps it on, see LaptopKeeper
                Log((enable ? "Applied: " : "Reverted: ") + t.Name + (t.Note != null && t.Note != "Plugged in only" ? " (" + t.Note + " to take full effect)" : ""), "ok");
                return true;
            }
            catch (Exception ex) { Log("Could not change \"" + t.Name + "\": " + ex.Message, "error"); return false; }
        }

        void SyncToggles() { foreach (var tb in tweakToggles) tb.IsChecked = ((Tweak)tb.Tag).IsOn; }

        void BuildTweakLists()
        {
            tweakToggles.Clear();
            BuildTweakList(E<StackPanel>("LaptopTweakList"), tweaks.Where(t => t.Cat == Catalog.CatLaptop), "ZERO-DELAY LAPTOP TWEAKS");
            BuildTweakList(E<StackPanel>("MemTweakList"), tweaks.Where(t => t.Cat == Catalog.CatMemory), "MEMORY-SAVING TWEAKS");
            BuildTweakList(E<StackPanel>("TweakList"), tweaks.Where(t => t.Cat != Catalog.CatLaptop && t.Cat != Catalog.CatMemory && !t.Cat.StartsWith("p:")), null);
        }

        void BuildTweakList(StackPanel panel, IEnumerable<Tweak> items, string singleHeader)
        {
            panel.Children.Clear();
            string lastCat = null; var theirs = items.Where(t => t.Managed != null).ToList(); // no switches you can not use: those are one line at the end
            foreach (var t in items.Where(t => t.Managed == null))
            {
                string header = singleHeader ?? t.Cat;
                if (header != lastCat)
                {
                    { var hdr = new TextBlock { Text = header, FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(2, 14, 0, 8) }; hdr.SetResourceReference(TextBlock.ForegroundProperty, "AccentText"); panel.Children.Add(hdr); }
                    lastCat = header;
                }
                var row = Tpl("row_tweak");
                F<TextBlock>(row, "Title").Text = t.Name;
                F<TextBlock>(row, "Desc").Text = t.Desc;
                var head = F<WrapPanel>(row, "Head");
                head.Children.Add(t.Risk == "Safe" ? Badge("Safe", "green") : Badge("Advanced", "orange"));
                if (t.Rec) head.Children.Add(Badge("Recommended", "purple"));
                if (t.Note != null) head.Children.Add(Badge(t.Note, t.Note == "Plugged in only" ? "blue" : "gray"));
                if (!CanUse(t)) head.Children.Add(Badge("Needs admin", "gray"));
                var tgl = F<ToggleButton>(row, "Tgl");
                tgl.Tag = t;
                tgl.IsChecked = t.IsOn;
                tgl.IsEnabled = CanUse(t);
                tgl.Click += (s, e) =>
                {
                    var b = (ToggleButton)s; var tw = (Tweak)b.Tag;
                    RunTweak(tw, b.IsChecked == true);
                    SyncToggles();
                    UpdateHealth();
                };
                tweakToggles.Add(tgl);
                panel.Children.Add(row);
            }
            if (theirs.Count > 0)
            {
                var mode = tweaks.FirstOrDefault(t => t.Id == "lap_mode"); bool on = mode != null && mode.IsOn;
                panel.Children.Add(TeamText(theirs[0].Managed + " runs the processor of this laptop", "CardTitle", 18));
                panel.Children.Add(TeamText(on ? "It sets the speed of the cores itself, and Best performance while charging tells it to go fast. That is on, so there is nothing left to do here." : "It sets the speed of the cores itself. Turn on Best performance while charging, at the top of this list: that tells it to go fast.", "Small", 2));
            }
        }

        void ApplyTweaksWithRestore(List<Tweak> list, string what)
        {
            if (list.Count == 0) { Ask("All " + what + " tweaks are already active."); return; }
            WithRestorePoint(() =>
            {
                int n = list.Count(t => RunTweak(t, true));
                SyncToggles();
                UpdateHealth();
                Log(n + " " + what + " tweak(s) applied.", "ok");
            });
        }

        void RevertTweaks(List<Tweak> scope)
        {
            var active = scope.Where(t => !t.DefaultOn && CanUse(t) && t.IsOn).ToList();
            if (active.Count == 0) { Ask("Nothing to undo - these settings are already at the Windows defaults."); return; }
            if (Ask("Restore Windows defaults for " + active.Count + " active tweak(s)?", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            foreach (var t in active) RunTweak(t, false);
            SyncToggles();
            UpdateHealth();
        }

        // ------------------------------------------------------------ restore point
        void WithRestorePoint(Action then)
        {
            if (!isAdmin) { then(); return; } // restore points need admin - no pointless question
            var a = Ask("Create a system restore point first? (recommended)\n\nYes = create one, then continue\nNo = continue without a restore point", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (a == MessageBoxResult.Cancel) return;
            if (a == MessageBoxResult.Yes && isAdmin) CreateRestorePoint(ok => then());
            else then();
        }

        void CreateRestorePoint(Action<bool> then)
        {
            if (!isAdmin) { Log("Restore points need administrator rights - skipped.", "warn"); if (then != null) then(false); return; }
            Log("Creating a system restore point (this can take a minute)...");
            Bg("Restore point", () =>
            {
                const string key = "HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\SystemRestore";
                object had = Reg.Get(key, "SystemRestorePointCreationFrequency");
                try
                {
                    Reg.SetDword(key, "SystemRestorePointCreationFrequency", 0);
                    string script = "try { Enable-ComputerRestore -Drive ($env:SystemDrive + '\\') -ErrorAction SilentlyContinue; Checkpoint-Computer -Description 'Quillion' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop; 'PULSE-OK' } catch { 'PULSE-ERR ' + $_.Exception.Message }";
                    // plain, readable command (no encoding, no policy bypass) - anyone can see exactly what runs
                    string output;
                    Shell.Run(Shell.Sys("WindowsPowerShell\\v1.0\\powershell.exe"), "-NoProfile -NonInteractive -Command \"" + script + "\"", out output);
                    if (output.Contains("PULSE-OK")) return "OK";
                    int i = output.IndexOf("PULSE-ERR ", StringComparison.Ordinal);
                    return i >= 0 ? output.Substring(i + 10).Trim() : "Unknown error";
                }
                finally
                {
                    if (had is int) Reg.SetDword(key, "SystemRestorePointCreationFrequency", (int)had);
                    else Reg.Remove(key, "SystemRestorePointCreationFrequency");
                }
            }, r =>
            {
                bool ok = r == "OK";
                if (ok) Log("Restore point created. You can roll back any time via Windows System Restore.", "ok");
                else Log("Restore point failed: " + r, "warn");
                if (then != null) then(ok);
            });
        }

        // ------------------------------------------------------------ game overlay
        string OverlayCorner { get { string c = Settings.Get("ovCorner"); return string.IsNullOrEmpty(c) ? "TopRight" : c; } }

        void UpdateOverlayButtons()
        {
            string c = OverlayCorner;
            foreach (var n in new[] { "TopLeft", "TopRight", "BottomLeft", "BottomRight" }) SetButtonActive("Ov" + n, n == c);
        }

        void SetOverlay(bool on)
        {
            E<ToggleButton>("OvToggle").IsChecked = on;
            Settings.Set("overlay", on ? "1" : "0");
            if (on)
            {
                if (!isAdmin) E<TextBlock>("OvStatus").Text = "FPS needs administrator rights. Click 'Restart as admin' in the menu. CPU/RAM still work.";
                else if (!FpsMonitor.Running && !FpsMonitor.Start()) { E<TextBlock>("OvStatus").Text = "Could not start FPS capture: " + FpsMonitor.LastError; Log("FPS capture failed: " + FpsMonitor.LastError, "warn"); }
                if (overlay == null) { overlay = new OverlayWindow(); overlay.SetLook(Theme.Acc1, avatarImg, Settings.Get("ovAvatar") == "1"); }
                overlay.UpdateView(0, null, 0, 0, Settings.Get("ovStats") != "0" && OvAt("Stats") == "", false, "Waiting for a game...");
                overlay.Show();
                overlay.Place(OverlayCorner);
                if (ovTimer == null)
                {
                    ovTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
                    ovTimer.Tick += (s, e) => OverlayTick();
                }
                FpsMonitor.SampleFps(0); // reset the counters
                ovTimer.Start();
                Log("Game overlay on (Ctrl+Shift+F to hide).", "ok");
            }
            else
            {
                if (ovTimer != null) ovTimer.Stop();
                FpsMonitor.Stop();
                if (overlay != null) { overlay.Close(); overlay = null; }
                E<TextBlock>("OvFps").Text = "--";
                E<TextBlock>("OvTitle").Text = "Overlay is off";
                E<TextBlock>("OvStatus").Text = "Turn it on, then start a game. Press Ctrl + Shift + F any time to show or hide it.";
                Log("Game overlay off.");
                ScheduleCompact();
            }
        }

        void OverlayTick()
        {
            if (overlay == null) return;
            uint pid = 0;
            try { Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid); } catch { }
            double fps = FpsMonitor.Running ? FpsMonitor.SampleFps((int)pid) : 0;
            // hold the last value through short gaps so the counter never blinks to "--"
            if (fps >= 1) { lastFps = fps; lastFpsPid = pid; fpsMiss = 0; }
            else if (pid == lastFpsPid && lastFps >= 1 && ++fpsMiss <= 2) fps = lastFps;
            string name;
            if (!procNames.TryGetValue(pid, out name))
            {
                try { using (var p = Process.GetProcessById((int)pid)) name = p.ProcessName; } catch { name = ""; }
                if (procNames.Count > 200) procNames.Clear();
                procNames[pid] = name;
            }
            bool self = pid == selfPid;
            double cpu = ovCpu = Native.CpuUsage();
            var m = Native.Memory();
            double ram = m.ullTotalPhys > 0 ? (m.ullTotalPhys - m.ullAvailPhys) * 100.0 / m.ullTotalPhys : 0;
            string note = !isAdmin ? "FPS needs admin" : fps < 1 ? (self ? "Switch to your game" : "Waiting for a game...") : null;
            overlay.UpdateView(fps, fps >= 1 ? name : null, cpu, ram, Settings.Get("ovStats") != "0" && OvAt("Stats") == "", Settings.Get("ovFrame") == "1", note);
            overlay.Place(OverlayCorner);
            overlay.KeepOnTop();

            if (win.WindowState != WindowState.Minimized && E<FrameworkElement>("PageOverlay").Visibility == Visibility.Visible)
            {
                E<TextBlock>("OvFps").Text = fps >= 1 ? Math.Round(fps).ToString(Inv) : "--";
                E<TextBlock>("OvTitle").Text = fps >= 1 ? "Measuring " + name : "Overlay is on";
                if (isAdmin) E<TextBlock>("OvStatus").Text = fps >= 1 ? "Live FPS of the app in front. Frame time: " + (1000.0 / fps).ToString("0.0", Inv) + " ms."
                    : "Start a game (or any 3D app) and put it in front - FPS appears automatically.";
            }
        }

        // ------------------------------------------------------------ power
        void SetButtonActive(string name, bool active)
        {
            E<Button>(name).Style = (Style)win.FindResource(active ? "On" : "Ghost");
        }

        void UpdatePowerUi()
        {
            string ov = Native.GetOverlay();
            if (ov == null) E<FrameworkElement>("PowerModePanel").Visibility = Visibility.Collapsed;
            else
            {
                SetButtonActive("PmEff", ov == Overlay["Efficiency"]);
                SetButtonActive("PmBal", ov == Overlay["Balanced"]);
                SetButtonActive("PmPerf", ov == Overlay["Performance"]);
            }
            Guid active = Power.ActiveScheme();
            string g = active.ToString();
            E<TextBlock>("PlanName").Text = Power.SchemeName(active);
            SetButtonActive("PlanBal", g == PlanBalanced);
            SetButtonActive("PlanHigh", g == PlanHigh || g == PlanHighCopy);
            SetButtonActive("PlanUlt", g == PlanUltimate || g == PlanUltimateCopy);
            var note = E<TextBlock>("PlanNote");
            if (modernStandby)
            {
                string v = VirtualPlan();
                SetButtonActive("PlanBal", v == "Balanced"); SetButtonActive("PlanHigh", v == "High"); SetButtonActive("PlanUlt", v == "Ultimate");
                if (v != "Balanced") E<TextBlock>("PlanName").Text = Power.SchemeName(active) + " + Quillion " + (v == "High" ? "High" : "Ultimate") + " performance";
                note.Text = "This laptop uses Modern Standby, so Windows hides High and Ultimate. Quillion builds them on top of Balanced instead: the same CPU settings (full clock speed, fastest boost, no core parking), and sleep keeps working. High = plugged in only, Ultimate = also on battery. Balanced puts everything back.";
            }
            else if (!isAdmin)
            {
                E<Button>("PlanHigh").IsEnabled = false; E<Button>("PlanUlt").IsEnabled = false;
                note.Text = "Changing the power plan needs administrator rights.";
            }
            else note.Text = "High and Ultimate Performance keep the CPU at full speed but drain the battery faster. Use Balanced when you are not plugged in.";
        }

        void SetPowerMode(string mode)
        {
            try
            {
                uint rc = Native.PowerSetActiveOverlayScheme(new Guid(Overlay[mode]));
                if (rc != 0) throw new Exception("Windows returned error code " + rc + ".");
                Log("Power mode set to " + (mode == "Efficiency" ? "Best power efficiency" : mode == "Performance" ? "Best performance" : "Balanced") + ".", "ok");
            }
            catch (Exception ex) { Log("Could not change power mode: " + ex.Message, "error"); }
            UpdatePowerUi();
        }

        void SetPlan(string which)
        {
            if (modernStandby) { SetVirtualPlan(which); return; }
            try
            {
                string list; Shell.Run(Shell.Sys("powercfg.exe"), "/list", out list);
                list = list.ToLowerInvariant();
                string target = PlanBalanced, baseGuid = null;
                if (which == "High") { if (list.Contains(PlanHigh)) target = PlanHigh; else { target = PlanHighCopy; baseGuid = PlanHigh; } }
                if (which == "Ultimate") { if (list.Contains(PlanUltimate)) target = PlanUltimate; else { target = PlanUltimateCopy; baseGuid = PlanUltimate; } }
                if (baseGuid != null && !list.Contains(target))
                    if (Shell.Run(Shell.Sys("powercfg.exe"), "/duplicatescheme " + baseGuid + " " + target) != 0) throw new Exception("This power plan is not available on this device.");
                Guid g = new Guid(target);
                if (Native.PowerSetActiveScheme(IntPtr.Zero, ref g) != 0) throw new Exception("Windows refused to activate this power plan.");
                Log("Power plan switched to " + Power.SchemeName(g) + ".", "ok");
            }
            catch (Exception ex) { Log("Could not change power plan: " + ex.Message, "error"); }
            UpdatePowerUi();
            SyncToggles();
        }

        // ------------------------------------------------------------ memory page
        void UpdateMemoryHero()
        {
            var m = Native.Memory();
            if (m.ullTotalPhys == 0) return;
            double used = m.ullTotalPhys - m.ullAvailPhys;
            double pct = used * 100.0 / m.ullTotalPhys;
            SetRing(E<Ellipse>("MemRing"), pct, 148, 12);
            E<Ellipse>("MemRing").Stroke = Brush(LoadColor(pct, AccL));
            Num(E<TextBlock>("MemPct"), pct, "%");
            E<TextBlock>("MemUsed").Text = Bytes(used) + " of " + Bytes(m.ullTotalPhys) + " in use";
            E<TextBlock>("MemDetail").Text = "Available " + Bytes(m.ullAvailPhys) + "   ·   Cached " + Bytes(Ram.CacheBytes()) + "   ·   Committed " + Bytes(Ram.CommitBytes());
        }

        void FreeRam(bool auto)
        {
            if (ramBusy) return;
            ramBusy = true;
            E<Button>("BtnFreeRam").IsEnabled = false;
            if (!auto) Log("Freeing up RAM...");
            bool admin = isAdmin;
            Bg("RAM optimization", () =>
            {
                int trimmed; bool purged;
                long freed = Ram.Optimize(admin, out trimmed, out purged);
                return new long[] { freed, trimmed, purged ? 1 : 0 };
            }, r =>
            {
                ramBusy = false;
                E<Button>("BtnFreeRam").IsEnabled = true;
                string msg = (auto ? "Auto RAM optimization: " : "RAM optimized: ") + Bytes(r[0]) + " freed (" + r[1] + " apps trimmed" + (r[2] == 1 ? ", standby cache cleared" : "") + ").";
                Log(msg, "ok");
                E<TextBlock>("MemResult").Text = Bytes(r[0]) + " freed";
                if (!admin && !auto) Log("Tip: with administrator rights Quillion can also clear the standby cache and trim system apps.", "info");
                UpdateMemoryHero();
                UpdateLive();
                if (E<FrameworkElement>("PageMemory").Visibility == Visibility.Visible) BuildProcList();
            });
        }

        void BuildProcList()
        {
            Bg("Process list", () => Ram.Top(10), top =>
            {
                var list = E<StackPanel>("ProcList");
                list.Children.Clear();
                long max = top.Count > 0 ? Math.Max(1, top[0].Bytes) : 1;
                foreach (var g in top)
                {
                    var row = Tpl("row_proc");
                    F<TextBlock>(row, "Ini").Text = g.Name.Length > 0 ? g.Name.Substring(0, 1).ToUpperInvariant() : "?";
                    F<TextBlock>(row, "Title").Text = g.Name;
                    F<TextBlock>(row, "Sub").Text = (g.Count > 1 ? g.Count + " processes" : "1 process") + (g.Protected ? "  ·  Windows" : "");
                    F<TextBlock>(row, "Size").Text = Bytes(g.Bytes);
                    F<Border>(row, "Bar").Width = Math.Max(4, 150.0 * g.Bytes / max);
                    var end = F<Button>(row, "End");
                    if (g.Protected) { end.Content = "Protected"; end.IsEnabled = false; }
                    else
                    {
                        string name = g.Name; int count = g.Count;
                        end.Click += (s, e) =>
                        {
                            if (Ask("End \"" + name + "\"" + (count > 1 ? " (" + count + " processes)" : "") + "?\n\nUnsaved work in this app will be lost.", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                            int n = Ram.Kill(name);
                            Log(n > 0 ? "Ended " + name + " (" + n + " process" + (n > 1 ? "es" : "") + ")." : "Could not end " + name + " (needs admin or already closed).", n > 0 ? "ok" : "warn");
                            BuildProcList();
                        };
                    }
                    list.Children.Add(row);
                }
            });
        }

        // ------------------------------------------------------------ cleanup
        void BuildCleanList()
        {
            var list = E<StackPanel>("CleanList");
            list.Children.Clear(); cleanChecks.Clear(); cleanSizes.Clear();
            foreach (var t in cleanTargets)
            {
                var row = Tpl("row_clean");
                F<TextBlock>(row, "Title").Text = t.Name;
                F<TextBlock>(row, "Desc").Text = t.Desc;
                var head = F<WrapPanel>(row, "Head");
                switch (t.Tag)
                {
                    case "Safe": head.Children.Add(Badge("Safe", "green")); break;
                    case "Advanced": head.Children.Add(Badge("Advanced", "orange")); break;
                    case "Browser": head.Children.Add(Badge("Browser", "purple")); break;
                    case "App": head.Children.Add(Badge("App cache", "purple")); break;
                    case "Check first": head.Children.Add(Badge("Check first", "red")); break;
                }
                bool usable = !t.Admin || isAdmin;
                if (!usable) head.Children.Add(Badge("Needs admin", "gray"));
                var chk = F<CheckBox>(row, "Chk");
                chk.IsChecked = t.Default && usable;
                chk.IsEnabled = usable;
                chk.Click += (s, e) => { UpdateCleanTotals(); UpdateHealth(); };
                cleanChecks[t.Id] = chk;
                cleanSizes[t.Id] = F<TextBlock>(row, "Size");
                list.Children.Add(row);
            }
        }

        void UpdateCleanTotals()
        {
            long total = 0;
            foreach (var t in cleanTargets)
            {
                long size;
                if (!scanSizes.TryGetValue(t.Id, out size)) continue;
                cleanSizes[t.Id].Text = Bytes(size);
                var c = cleanChecks[t.Id];
                if (c.IsEnabled && c.IsChecked == true) total += size;
            }
            if (scanSizes.Count > 0)
            {
                E<TextBlock>("CleanTotal").Text = Bytes(total);
                E<TextBlock>("CleanHint").Text = "can be freed from the selected items";
                junkBytes = total;
            }
        }

        static IEnumerable<string> RecycleDirs()
        {
            string sid = DeskUser.Sid ?? WindowsIdentity.GetCurrent().User.Value;
            foreach (var d in DriveInfo.GetDrives())
            {
                string p = null;
                try { if (d.DriveType == DriveType.Fixed && d.IsReady) p = IOPath.Combine(d.RootDirectory.FullName, "$Recycle.Bin\\" + sid); } catch { }
                if (p != null && Directory.Exists(p)) yield return p;
            }
        }
        static long RecycleSize() { return RecycleDirs().Sum(p => Files.Size(p, 0)); }

        static IEnumerable<string> ResolveAll(CleanTarget t) { return t.Paths.SelectMany(p => Files.Resolve(p)); }

        void StartScan()
        {
            E<TextBlock>("CleanTotal").Text = "Scanning...";
            E<TextBlock>("CleanHint").Text = "Measuring temp files and caches";
            E<Button>("BtnClean").IsEnabled = false;
            foreach (var s in cleanSizes.Values) s.Text = "...";
            var targets = cleanTargets.ToList();
            Bg("Scan", () =>
            {
                var map = new Dictionary<string, long>();
                foreach (var t in targets)
                    map[t.Id] = t.Id == "recycle" ? RecycleSize() : ResolveAll(t).Sum(p => Files.Size(p, t.MinAge));
                return map;
            }, map =>
            {
                scanSizes = map;
                E<Button>("BtnClean").IsEnabled = true;
                UpdateCleanTotals();
                UpdateHealth();
                Log("Scan complete: " + Bytes(junkBytes) + " can be cleaned.", "ok");
            });
        }

        void CleanSelectedClicked()
        {
            var ids = cleanTargets.Where(t => cleanChecks[t.Id].IsEnabled && cleanChecks[t.Id].IsChecked == true).Select(t => t.Id).ToList();
            if (ids.Count == 0) { Ask("Select at least one item to clean."); return; }
            string msg = "Remove the selected temporary files and caches (" + E<TextBlock>("CleanTotal").Text + ")?";
            if (ids.Contains("recycle")) msg += "\n\nWarning: the Recycle Bin will be emptied permanently.";
            if (Ask(msg, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) StartClean(ids, null);
        }

        void StartClean(List<string> ids, Action<long> then)
        {
            var targets = cleanTargets.Where(t => ids.Contains(t.Id)).ToList();
            if (targets.Count == 0) { if (then != null) then(0); return; }
            Log("Cleaning " + targets.Count + " item(s)...");
            E<Button>("BtnClean").IsEnabled = false; E<Button>("BtnScan").IsEnabled = false;
            Bg("Cleanup", () =>
            {
                long total = 0; var notes = new List<string>();
                foreach (var t in targets)
                {
                    try
                    {
                        if (t.Id == "recycle")
                        {
                            long before = RecycleSize();
                            if (DeskUser.IsOther) foreach (var p in RecycleDirs()) Files.Clean(p, 0); // the bin of the person at the desk, not the admin account
                            else Native.SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);
                            total += Math.Max(0, before - RecycleSize());
                            continue;
                        }
                        if (t.Proc != null && Process.GetProcessesByName(t.Proc).Length > 0) { notes.Add(t.Name + " skipped: close the app first and clean again."); continue; }
                        if (t.Id == "wu_cache") { total += CleanWindowsUpdate(t, notes); continue; }
                        if (t.Id == "do_cache")
                        {
                            long before = ResolveAll(t).Sum(p => Files.Size(p, 0));
                            foreach (var p in ResolveAll(t)) Files.Clean(p, 0);
                            total += Math.Max(0, before - ResolveAll(t).Sum(p => Files.Size(p, 0)));
                            continue;
                        }
                        foreach (var p in ResolveAll(t).ToList()) total += Files.Clean(p, t.MinAge);
                    }
                    catch (Exception ex) { notes.Add(t.Name + ": " + ex.Message); }
                }
                return Tuple.Create(total, notes);
            }, r =>
            {
                E<Button>("BtnClean").IsEnabled = true; E<Button>("BtnScan").IsEnabled = true;
                foreach (var n in r.Item2) Log(n, "warn");
                Log("Cleanup finished: " + Bytes(r.Item1) + " freed.", "ok");
                StartScan();
                if (then != null) then(r.Item1);
            });
        }

        static long CleanWindowsUpdate(CleanTarget t, List<string> notes)
        {
            using (var ti = new ServiceController("TrustedInstaller"))
            {
                try { if (ti.Status == ServiceControllerStatus.Running) { notes.Add("Windows Update cache skipped: Windows is installing updates right now."); return 0; } } catch { }
            }
            var was = new Dictionary<string, bool>();
            foreach (var n in new[] { "wuauserv", "bits" })
            {
                try
                {
                    using (var sc = new ServiceController(n))
                    {
                        was[n] = sc.Status == ServiceControllerStatus.Running;
                        if (was[n]) { sc.Stop(); sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30)); }
                    }
                }
                catch { was[n] = false; }
            }
            long freed = 0;
            try { foreach (var p in ResolveAll(t).ToList()) freed += Files.Clean(p, 0); }
            finally
            {
                foreach (var kv in was)
                {
                    if (!kv.Value) continue;
                    try { using (var sc = new ServiceController(kv.Key)) sc.Start(); } catch { }
                }
            }
            return freed;
        }

        // ------------------------------------------------------------ startup
        void BuildStartupList()
        {
            var list = E<StackPanel>("StartupList");
            list.Children.Clear();
            var items = Startup.List();
            int enabled = 0;
            foreach (var it in items)
            {
                bool on = Startup.IsEnabled(it);
                if (on) enabled++;
                var row = Tpl("row_startup");
                F<TextBlock>(row, "Ini").Text = it.Name.Length > 0 ? it.Name.Substring(0, 1).ToUpperInvariant() : "?";
                F<TextBlock>(row, "Title").Text = it.Name;
                var cmd = F<TextBlock>(row, "Cmd"); cmd.Text = it.Command; cmd.ToolTip = it.Command;
                var head = F<WrapPanel>(row, "Head");
                head.Children.Add(Badge(it.Location, "gray"));
                if (it.Admin && !isAdmin) head.Children.Add(Badge("Needs admin", "gray"));
                var tgl = F<ToggleButton>(row, "Tgl");
                tgl.Tag = it; tgl.IsChecked = on; tgl.IsEnabled = !it.Admin || isAdmin;
                tgl.Click += (s, e) =>
                {
                    var b = (ToggleButton)s; var item = (StartupItem)b.Tag; bool want = b.IsChecked == true;
                    try
                    {
                        Startup.SetEnabled(item, want);
                        Log(want ? "Startup app enabled: " + item.Name : "Startup app disabled: " + item.Name + " (takes effect at next sign-in)", "ok");
                    }
                    catch (Exception ex) { Log("Could not change startup app \"" + item.Name + "\": " + ex.Message, "error"); }
                    b.IsChecked = Startup.IsEnabled(item);
                    startupEnabled = Startup.List().Count(Startup.IsEnabled);
                    E<TextBlock>("StartupSummary").Text = startupEnabled + " of " + list.Children.Count + " apps start with Windows";
                    UpdateHealth();
                };
                list.Children.Add(row);
            }
            startupEnabled = enabled;
            E<TextBlock>("StartupSummary").Text = items.Count == 0 ? "No startup apps found" : enabled + " of " + items.Count + " apps start with Windows";
        }

        // ------------------------------------------------------------ tools
        void BuildToolList()
        {
            var grid = E<UniformGrid>("ToolList");
            grid.Children.Clear();
            foreach (var t in tools)
            {
                var card = Tpl("card_tool");
                F<TextBlock>(card, "Glyph").Text = t.Glyph;
                F<TextBlock>(card, "Title").Text = t.Name;
                F<TextBlock>(card, "Desc").Text = t.Desc;
                var run = F<Button>(card, "Run");
                run.Content = t.Button;
                bool usable = !t.Admin || isAdmin;
                run.IsEnabled = usable;
                if (!usable) F<StackPanel>(card, "Foot").Children.Add(Badge("Needs admin", "gray"));
                string id = t.Id;
                run.Click += (s, e) => RunTool(id, (Button)s);
                grid.Children.Add(card);
            }
        }

        void RunHiddenTool(string label, string file, string args, Encoding enc, Button btn, string doneMsg)
        {
            btn.IsEnabled = false;
            Log(label + " is running in the background...");
            Bg(label, () => { string o; int code = Shell.Run(file, args, out o, enc); return Tuple.Create(code, o); }, r =>
            {
                btn.IsEnabled = true;
                string summary = Shell.Summary(r.Item2, 2);
                if (r.Item1 == 0) Log(label + " finished. " + (doneMsg ?? summary), "ok");
                else Log(label + " finished with code " + r.Item1 + ". " + summary, "warn");
            });
        }

        void RunTool(string id, Button btn)
        {
            switch (id)
            {
                case "restore": btn.IsEnabled = false; CreateRestorePoint(ok => btn.IsEnabled = true); break;
                case "dns":
                    Bg("DNS flush", () => Shell.Run(Shell.Sys("ipconfig.exe"), "/flushdns"), code => Log(code == 0 ? "DNS cache flushed." : "Could not flush the DNS cache.", code == 0 ? "ok" : "error"));
                    break;
                case "trim":
                    RunHiddenTool("Drive optimization", Shell.Sys("defrag.exe"), Environment.GetEnvironmentVariable("SystemDrive") + " /O", null, btn, "Your system drive is optimized.");
                    break;
                case "battery":
                    Native.SYSTEM_POWER_STATUS ps;
                    if (!Native.GetSystemPowerStatus(out ps) || (ps.BatteryFlag & 128) != 0) { Log("No battery detected on this device.", "warn"); return; }
                    string path = IOPath.Combine(logDir, "battery-report.html");
                    Log("Generating battery report...");
                    Bg("Battery report", () => { Shell.Run(Shell.Sys("powercfg.exe"), "/batteryreport /output \"" + path + "\""); return File.Exists(path); }, ok =>
                    {
                        if (ok) { Log("Battery report ready - opening it.", "ok"); try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { } }
                        else Log("Battery report could not be created.", "error");
                    });
                    break;
                case "explorer":
                    Log("Restarting Explorer...");
                    Bg("Restart Explorer", () =>
                    {
                        foreach (var p in Process.GetProcessesByName("explorer")) { try { p.Kill(); } catch { } p.Dispose(); }
                        Thread.Sleep(4000);
                        if (Process.GetProcessesByName("explorer").Length == 0) Process.Start(IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
                        return true;
                    }, ok => Log("Explorer restarted.", "ok"));
                    break;
                case "sfc": RunHiddenTool("System File Checker", Shell.Sys("sfc.exe"), "/scannow", Encoding.Unicode, btn, null); break;
                case "dism": RunHiddenTool("Windows image repair", Shell.Sys("dism.exe"), "/Online /Cleanup-Image /RestoreHealth", null, btn, null); break;
                case "components": RunHiddenTool("Update cleanup", Shell.Sys("dism.exe"), "/Online /Cleanup-Image /StartComponentCleanup", null, btn, null); break;
                case "netreset":
                    if (Ask("Reset the network stack?\n\nThis resets Winsock and TCP/IP to defaults. Wi-Fi passwords are kept, but custom IP/proxy settings and some VPN adapters may need to be set up again. A restart is required afterwards.", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                    Bg("Network reset", () => { int a = Shell.Run(Shell.Sys("netsh.exe"), "winsock reset"); Shell.Run(Shell.Sys("netsh.exe"), "int ip reset"); return a; },
                        code => Log(code == 0 ? "Network stack reset. Please restart your PC." : "Network reset reported a problem.", code == 0 ? "ok" : "warn"));
                    break;
                case "cleanmgr": StartShell(Shell.Sys("cleanmgr.exe"), "Opened Windows Disk Cleanup."); break;
                case "storage": StartShell("ms-settings:storagesense", "Opened storage settings."); break;
                case "power": StartShell("ms-settings:powersleep", "Opened power & battery settings."); break;
            }
        }

        void StartShell(string target, string msg)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); Log(msg); }
            catch (Exception ex) { Log("Could not open: " + ex.Message, "error"); }
        }

        // ------------------------------------------------------------ one-click
        void OneClick()
        {
            string steps = "Quillion will now:\n\n" + (isAdmin ? "  - Create a system restore point\n" : "") +
                "  - Apply all recommended tweaks (incl. zero-delay laptop tweaks)\n  - Clean temp files, crash dumps and caches\n  - Free up RAM\n  - Flush the DNS cache\n\nYour personal files are never touched and every tweak can be undone. Continue?";
            if (Ask(steps, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            E<Button>("BtnOptimize").IsEnabled = false;
            Action<bool> afterRestore = ok =>
            {
                int n = tweaks.Where(t => t.Rec && CanUse(t) && !t.IsOn).ToList().Count(t => RunTweak(t, true));
                SyncToggles();
                var ids = new List<string> { "temp_user", "thumbs" };
                if (isAdmin) ids.AddRange(new[] { "temp_win", "crash", "do_cache" });
                StartClean(ids, freed =>
                {
                    Shell.Run(Shell.Sys("ipconfig.exe"), "/flushdns");
                    Log("DNS cache flushed.", "ok");
                    FreeRam(false);
                    E<Button>("BtnOptimize").IsEnabled = true;
                    UpdateHealth();
                    Log("Optimization complete: " + n + " tweak(s) applied, " + Bytes(freed) + " of junk removed.", "ok");
                    Ask("Optimization complete!\n\n  - " + n + " tweak(s) applied\n  - " + Bytes(freed) + " of junk removed\n  - RAM freed and DNS cache flushed\n\nSome tweaks take full effect after you sign out or restart.");
                });
            };
            if (isAdmin) CreateRestorePoint(afterRestore); else afterRestore(false);
        }

        // ------------------------------------------------------------ self-test (no system changes)
        static void DoEvents()
        {
            var f = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new DispatcherOperationCallback(o => { ((DispatcherFrame)o).Continue = false; return null; }), f);
            Dispatcher.PushFrame(f);
        }

        static readonly double ShotScale = Environment.GetEnvironmentVariable("QUILLION_SHOTSCALE") == "2" ? 2 : 1; // sharp pictures for the website and videos
        void Shot(string name)
        {
            var stop = Stopwatch.StartNew();
            while (busy > 0 && stop.Elapsed.TotalSeconds < 20) { DoEvents(); Thread.Sleep(30); }
            DoEvents();
            var root = E<Border>("Root");
            root.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)(root.ActualWidth * ShotScale), (int)(root.ActualHeight * ShotScale), 96 * ShotScale, 96 * ShotScale, PixelFormats.Pbgra32);
            bmp.Render(root);
            var encd = new PngBitmapEncoder();
            encd.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(IOPath.Combine(shotDir, name + ".png"))) encd.Save(fs);
        }

        /// Diagnostic: downloads public avatars (the official "Roblox" account and "Notch") into a temp folder.
        static int AvatarTest(string dir)
        {
            var sb = new StringBuilder();
            Avatar.Dir = dir;
            try { sb.AppendLine("roblox ok display=" + Avatar.FetchRoblox("Roblox") + " size=" + new FileInfo(Avatar.FilePath).Length); File.Copy(Avatar.FilePath, IOPath.Combine(dir, "roblox.png"), true); }
            catch (Exception ex) { sb.AppendLine("roblox FAIL " + ex.Message); }
            try { sb.AppendLine("minecraft ok display=" + Avatar.FetchMinecraft("Notch") + " size=" + new FileInfo(Avatar.FilePath).Length); File.Copy(Avatar.FilePath, IOPath.Combine(dir, "minecraft.png"), true); }
            catch (Exception ex) { sb.AppendLine("minecraft FAIL " + ex.Message); }
            try { Avatar.FetchRoblox("zz_this_user_should_not_exist_93812"); sb.AppendLine("missing user: no error?!"); }
            catch (Exception ex) { sb.AppendLine("missing user -> " + ex.Message); }
            File.WriteAllText(IOPath.Combine(dir, "avatartest.txt"), sb.ToString());
            return 0;
        }

        /// --ramtest: the real app (all timers on) runs off-screen, visits every page 3 times and records its RAM.
        static int uiErrors;
        static readonly List<string> uiErrorList = new List<string>();
        bool stress;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetGuiResources(IntPtr h, int flags);

        /// --stresstest file seconds: the real app off-screen, a few hundred random page switches and wheel scrolls.
        /// Reports UI errors, freezes, and whether memory, handles, GDI objects or threads keep growing (a leak).
        string traceFile; void Trace(string x) { if (traceFile != null) File.AppendAllText(traceFile, DateTime.Now.ToString("HH:mm:ss.f ") + x + "\r\n"); }
        void StressTest(string outFile, int seconds, bool dress)
        {
            if (dress) { traceFile = outFile + ".trace"; File.Delete(traceFile); }
            selfTest = true; stress = true; // no Spotify windows touched; motion stays on
            win.WindowStartupLocation = WindowStartupLocation.Manual;
            win.Left = -30000; win.Top = -30000; win.ShowActivated = false; win.ShowInTaskbar = false;
            var rnd = new Random(42);
            var sb = new StringBuilder();
            var total = Stopwatch.StartNew(); var gap = Stopwatch.StartNew(); var sample = Stopwatch.StartNew();
            int actions = 0, freezes = 0; double worst = 0; string at = "start", worstAt = "";
            var t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(110) };
            t.Tick += (s, e) =>
            {
                double g = gap.Elapsed.TotalMilliseconds - 110; gap.Restart();
                if (g > 400) freezes++;
                if (g > worst) { worst = g; worstAt = at; }
                if (sample.Elapsed.TotalSeconds >= 5)
                {
                    File.WriteAllText(outFile + ".busy", "at " + total.Elapsed.TotalSeconds.ToString("0") + "s, actions " + actions + ", last: " + at + "\n" + sb);
                    sample.Restart();
                    using (var p = Process.GetCurrentProcess())
                        sb.AppendLine(string.Format("{0,5:0}s ws={1} private={2} handles={3} gdi={4} user={5} threads={6}",
                            total.Elapsed.TotalSeconds, Bytes(p.WorkingSet64), Bytes(p.PrivateMemorySize64), p.HandleCount,
                            GetGuiResources(p.Handle, 0), GetGuiResources(p.Handle, 1), p.Threads.Count));
                }
                if (total.Elapsed.TotalSeconds > seconds)
                {
                    t.Stop(); Trace("cost"); if (dress) PfCost(sb); Trace("cost done");
                    var head = new StringBuilder();
                    head.AppendLine("actions=" + actions + " uiErrors=" + uiErrors + " freezes(>0.4s)=" + freezes + " worst=" + worst.ToString("0") + "ms at " + worstAt);
                    foreach (var er in uiErrorList.Distinct().Take(10)) head.AppendLine("ERROR " + er);
                    File.WriteAllText(outFile, head.ToString() + sb);
                    win.Close();
                    return;
                }
                if (dress && actions == 3) { E<RadioButton>("NavProfile").IsChecked = true; PfPickBanner(); Settings.SetMem("pfBanner", "Picture"); Settings.SetMem("tagOk", "1"); Settings.SetMem("tagAt", J.NowMs.ToString("0", Inv)); PfEditors(); PfDraw(); } // QUILLION_BANNERFILE
                actions++; if (dress) Trace("after " + at);
                string page = curPage ?? Pages[0];
                if (dress && rnd.Next(100) < 75) { if (page != "Profile") { at = "open Profile"; E<RadioButton>("NavProfile").IsChecked = true; } else { at = PfPoke(rnd); } return; }
                if (rnd.Next(100) < 45)
                {
                    page = Pages[rnd.Next(Pages.Count)];
                    at = "open " + page;
                    E<RadioButton>("Nav" + page).IsChecked = true;
                    return;
                }
                var sv = E<FrameworkElement>("Page" + page) as ScrollViewer;
                if (sv == null) return;
                at = "scroll " + page;
                var target = sv.Content as UIElement ?? sv;
                int delta = rnd.Next(2) == 0 ? -360 : rnd.Next(3) == 0 ? 360 : -120;
                target.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = UIElement.PreviewMouseWheelEvent });
            };
            t.Start();
        }

        void RamTest(string outFile)
        {
            selfTest = true; // never touches Spotify windows or settings side effects
            win.WindowStartupLocation = WindowStartupLocation.Manual;
            win.Left = -30000; win.Top = -30000; win.ShowActivated = false; win.ShowInTaskbar = false;
            var sb = new StringBuilder();
            long max = 0; int tick = 0, page = 0;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            t.Tick += (s, e) =>
            {
                tick++;
                using (var p = Process.GetCurrentProcess())
                {
                    long ws = p.WorkingSet64;
                    max = Math.Max(max, ws);
                    sb.AppendLine((tick / 2.0).ToString("0.0") + "s ws=" + Bytes(ws) + " private=" + Bytes(p.PrivateMemorySize64) + " page=" + Pages[page % Pages.Count]);
                }
                if (tick > 6 && tick % 3 == 0) { page++; E<RadioButton>("Nav" + Pages[page % Pages.Count]).IsChecked = true; }
                if (page >= Pages.Count * 3)
                {
                    t.Stop();
                    sb.Insert(0, "MAX workingset=" + Bytes(max) + " (cap " + Bytes(Native.RamCap) + ")\r\n");
                    File.WriteAllText(outFile, sb.ToString());
                    win.Close();
                }
            };
            t.Start();
        }

        void RunSelfTest()
        {
            var rep = new StringBuilder();
            rep.AppendLine("Admin=" + isAdmin + " ModernStandby=" + modernStandby + " Overlay=" + Native.GetOverlay() + " Plan=" + Power.SchemeName(Power.ActiveScheme()));
            foreach (var t in tweaks) rep.AppendLine("TWEAK " + t.Cat.PadRight(22) + t.Id.PadRight(16) + " on=" + t.IsOn);
            uint v;
            rep.AppendLine("PWR read boost=" + (Power.TryReadAC(new Guid("54533251-82be-4824-96c1-47b60b740d00"), new Guid("be337238-0d82-4146-a960-4f3749d470c7"), out v) ? v.ToString() : "fail"));
            win.WindowStartupLocation = WindowStartupLocation.Manual;
            win.Left = -30000; win.Top = -30000; win.ShowActivated = false; win.ShowInTaskbar = false;
            win.Width = 1240; win.Height = 820;
            win.Show();
            started = true;
            Initialize();
            var sw = Stopwatch.StartNew();
            while (busy > 0 && sw.Elapsed.TotalSeconds < 120) { DoEvents(); Thread.Sleep(50); }
            Thread.Sleep(600); UpdateLive();
            foreach (var kv in scanSizes) rep.AppendLine("SCAN " + kv.Key.PadRight(10) + Bytes(kv.Value));
            rep.AppendLine("HEALTH " + E<TextBlock>("HealthScore").Text + " " + E<TextBlock>("HealthLabel").Text);
            foreach (var g in Ram.Top(5)) rep.AppendLine("PROC " + g.Name + " " + Bytes(g.Bytes) + " x" + g.Count + (g.Protected ? " (protected)" : ""));
            if (shotDir != null)
            {
                foreach (var p in Pages)
                {
                    E<RadioButton>("Nav" + p).IsChecked = true;
                    if (p == "Music")
                        for (int round = 0; round < 3; round++)
                        {
                            MusicTick();
                            var mw = Stopwatch.StartNew();
                            while (mw.ElapsedMilliseconds < 900) { DoEvents(); Thread.Sleep(40); }
                        }
                    var stop = Stopwatch.StartNew();
                    while (busy > 0 && stop.Elapsed.TotalSeconds < 20) { DoEvents(); Thread.Sleep(30); }
                    DoEvents();
                    var root = E<Border>("Root");
                    root.UpdateLayout();
                    var bmp = new RenderTargetBitmap((int)(root.ActualWidth * ShotScale), (int)(root.ActualHeight * ShotScale), 96 * ShotScale, 96 * ShotScale, PixelFormats.Pbgra32);
                    bmp.Render(root);
                    var encd = new PngBitmapEncoder();
                    encd.Frames.Add(BitmapFrame.Create(bmp));
                    using (var fs = File.Create(IOPath.Combine(shotDir, p + ".png"))) encd.Save(fs);
                }
                E<RadioButton>("NavDashboard").IsChecked = true;

                // cursor aura + hover glow on the dashboard
                DoEvents();
                var card = FindGlow(E<TextBlock>("InfoCPU"));
                SetHover(card);
                auraOn = true; UpdateAuraBrush();
                Canvas.SetLeft(auraGlow, 900 - auraGlow.Width / 2); Canvas.SetTop(auraGlow, 230 - auraGlow.Height / 2);
                auraGlow.Visibility = Visibility.Visible;
                Shot("Effects");
                SetHover(null); auraGlow.Visibility = Visibility.Collapsed;

                // other looks and layouts (memory only - the user's settings file is not changed)
                var variants = new[] { new[] { "Top", "Pop", "Ocean", "Rounded" }, new[] { "Top", "Terminal", "Toxic", "Rounded" }, new[] { "Sidebar", "Blueprint", "Gold", "Rounded" }, new[] { "Compact", "Neon", "Violet", "Rounded" } };
                var saved = new[] { Settings.Get("layout"), Settings.Get("look"), Settings.Get("accent"), Settings.Get("corners") };
                foreach (var vr in variants)
                {
                    Settings.SetMem("layout", vr[0]); Settings.SetMem("look", vr[1]); Settings.SetMem("accent", vr[2]); Settings.SetMem("corners", vr[3]);
                    ApplyLayout(); ThemeChanged();
                    Shot("Look_" + vr[0] + "_" + vr[1]);
                }
                Settings.SetMem("layout", saved[0]); Settings.SetMem("look", saved[1]); Settings.SetMem("accent", saved[2]); Settings.SetMem("corners", saved[3]);
                ApplyLayout(); ThemeChanged();
            }
            GC.Collect(); GC.WaitForPendingFinalizers(); Native.TrimSelf(); Thread.Sleep(300);
            using (var me = Process.GetCurrentProcess()) { me.Refresh(); rep.AppendLine("SELF workingset=" + Bytes(me.WorkingSet64) + " private=" + Bytes(me.PrivateMemorySize64)); }
            rep.AppendLine("LOG:\n" + E<TextBox>("LogBox").Text);
            File.WriteAllText(IOPath.Combine(shotDir ?? logDir, "selftest.txt"), rep.ToString());
            win.Close();
        }
    }
}
