// Quillion - Discord page: keep Discord running for your friends, with far less RAM.
// Quillion never logs in to Discord and never reads messages - it only manages the Discord app's memory and window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Pulse
{
    /// RAM saver for any app: low memory priority + unused memory out of RAM. The app keeps running normally;
    /// what it really needs comes straight back, the rest stays out of the way of your game.
    static class AppRam
    {
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr h, int infoClass, ref int info, int size);
        [DllImport("psapi.dll")] static extern bool GetProcessMemoryInfo(IntPtr h, ref MemCounters c, int size);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        [StructLayout(LayoutKind.Sequential)]
        struct MemCounters
        {
            public int cb, PageFaultCount;
            public IntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage, QuotaPeakNonPagedPoolUsage,
                QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivateUsage, PrivateWorkingSetSize, SharedCommitUsage;
        }

        public static HashSet<uint> Pids(params string[] names)
        {
            var set = new HashSet<uint>();
            foreach (var n in names)
                foreach (var p in Process.GetProcessesByName(n)) { set.Add((uint)p.Id); p.Dispose(); }
            return set;
        }

        /// RAM the processes really hold right now - the number Task Manager shows (private working set).
        public static long InUse(HashSet<uint> pids)
        {
            long total = 0;
            foreach (var pid in pids)
            {
                IntPtr h = OpenProcess(0x1000 /*QUERY_LIMITED_INFORMATION*/ | 0x0010 /*VM_READ*/, false, (int)pid);
                if (h == IntPtr.Zero) continue;
                var c = new MemCounters();
                c.cb = Marshal.SizeOf(typeof(MemCounters));
                if (GetProcessMemoryInfo(h, ref c, c.cb)) total += c.PrivateWorkingSetSize.ToInt64();
                CloseHandle(h);
            }
            return total;
        }

        /// How many of these processes Quillion may manage (others run as another account, e.g. started as admin).
        public static int Reachable(HashSet<uint> pids)
        {
            int n = 0;
            foreach (var pid in pids)
            {
                IntPtr h = OpenProcess(0x0100 /*SET_QUOTA*/ | 0x0200 /*SET_INFORMATION*/ | 0x1000, false, (int)pid);
                if (h != IntPtr.Zero) { n++; CloseHandle(h); }
            }
            return n;
        }

        /// True while you are using one of these apps yourself (then Quillion leaves it alone).
        public static bool InFront(HashSet<uint> pids)
        {
            uint pid;
            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            return pids.Contains(pid);
        }

        /// Low memory priority (your game gets RAM first) + clears the memory the app is not using. Returns how many processes it reached.
        public static int Save(HashSet<uint> pids)
        {
            int n = 0;
            foreach (var pid in pids)
            {
                IntPtr h = OpenProcess(0x0100 /*SET_QUOTA*/ | 0x0200 /*SET_INFORMATION*/ | 0x1000, false, (int)pid);
                if (h == IntPtr.Zero) continue;
                int prio = 2; // MEMORY_PRIORITY_LOW
                SetProcessInformation(h, 0 /*ProcessMemoryPriority*/, ref prio, 4);
                if (EmptyWorkingSet(h)) n++;
                CloseHandle(h);
            }
            return n;
        }
    }

    static class Discord
    {
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        static readonly string[] Names = { "Discord", "DiscordPTB", "DiscordCanary" };

        public static HashSet<uint> Pids() { return AppRam.Pids(Names); }
        public static bool Running { get { return Pids().Count > 0; } }
        public static bool Installed
        {
            get
            {
                foreach (var n in Names) if (File.Exists(Path.Combine(DeskUser.Local, n, "Update.exe"))) return true;
                return false;
            }
        }

        public static long RamInUse() { return AppRam.InUse(Pids()); }
        public static bool InFront { get { return AppRam.InFront(Pids()); } }
        public static int SaveRam() { return AppRam.Save(Pids()); }

        /// Discord's main windows (titled Chromium frames, not popups or the in-game overlay helpers) -
        /// only of a Discord Quillion may manage, never one that runs as another (admin) account.
        static List<IntPtr> Windows(bool onlyVisible)
        {
            var list = new List<IntPtr>();
            var pids = new HashSet<uint>();
            foreach (var pid in Pids()) if (AppRam.Reachable(new HashSet<uint> { pid }) == 1) pids.Add(pid);
            if (pids.Count == 0) return list;
            var sb = new StringBuilder(256);
            EnumWindows((h, l) =>
            {
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (!pids.Contains(pid)) return true;
                if (onlyVisible && !IsWindowVisible(h)) return true;
                if (GetWindow(h, 4) != IntPtr.Zero) return true; // owned popup
                sb.Clear(); GetClassName(h, sb, 256);
                if (!sb.ToString().StartsWith("Chrome_WidgetWin", StringComparison.Ordinal)) return true;
                sb.Clear(); GetWindowText(h, sb, 256);
                if (sb.ToString().IndexOf("Discord", StringComparison.OrdinalIgnoreCase) < 0) return true;
                list.Add(h);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

        /// Visible and not minimized.
        public static bool WindowOpen
        {
            get { foreach (var h in Windows(true)) if (!IsIconic(h)) return true; return false; }
        }

        /// Minimizes the Discord window - Windows tells Discord, so it stays in a normal state. Calls and chats keep running.
        /// (Never hidden from outside: Discord would not know and show a grey window when it comes back.)
        public static int Minimize()
        {
            int n = 0;
            foreach (var h in Windows(true)) if (!IsIconic(h)) { ShowWindow(h, 6 /*SW_MINIMIZE*/); n++; }
            return n;
        }

        /// Brings Discord in front. A window in the tray is opened by Discord itself (its own discord: link),
        /// which also starts Discord when it is not running.
        public static void Open()
        {
            var vis = Windows(true);
            if (vis.Count > 0)
            {
                var h = vis[0];
                if (IsIconic(h)) ShowWindow(h, 9 /*SW_RESTORE*/);
                SetForegroundWindow(h);
                return;
            }
            Uri("discord://-/channels/@me");
        }

        /// discord: links open in the Discord app - always as you, never as administrator (see DeskUser).
        public static void Uri(string uri)
        {
            bool admin = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
                .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            if (admin) Process.Start(new ProcessStartInfo("explorer.exe", "\"" + uri + "\"") { UseShellExecute = false });
            else Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
    }

    public partial class PulseApp
    {
        DispatcherTimer discordTimer;
        int discordTick;
        long discordBefore = -1, discordAfter = -1;

        void WireDiscord()
        {
            E<Button>("BtnDiscordOpen").Click += (s, e) =>
            {
                if (!Discord.Running && !Discord.Installed) { try { Discord.Uri("https://discord.com/download"); } catch { } return; }
                try { Discord.Open(); } catch (Exception ex) { Log("Could not open Discord: " + ex.Message, "warn"); }
                DiscordSoon();
            };
            E<Button>("BtnDiscordTray").Click += (s, e) =>
            {
                int n = Discord.Minimize();
                if (n > 0) { DiscordSave(true); Log("Discord is minimized - calls and chats keep running.", "ok"); }
                DiscordUi();
            };
            E<Button>("BtnDiscordFree").Click += (s, e) => { DiscordSave(true); DiscordUi(); };
            E<Button>("BtnDiscordClean").Click += (s, e) => E<RadioButton>("NavCleanup").IsChecked = true;
            MusicToggle("DiscordRamToggle", "discordRam", true, on => { if (on) DiscordSave(true); DiscordUi(); });

            discordTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
            discordTimer.Tick += (s, e) => DiscordTimerTick();
            discordTimer.Start();
        }

        void DiscordTimerTick()
        {
            discordTick++;
            if (discordTick % 10 == 0) DiscordSave(false); // every 20 seconds
            if (E<FrameworkElement>("PageDiscord").Visibility == Visibility.Visible) DiscordUi();
        }

        void DiscordSoon()
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            t.Tick += (s, e) => { t.Stop(); DiscordUi(); };
            t.Start();
        }

        /// now = you pressed a button: also clean while Discord is in front, and log the result.
        void DiscordSave(bool now)
        {
            if (selfTest) return;
            if (!now && Settings.Get("discordRam") == "0") return;
            var pids = Discord.Pids();
            if (pids.Count == 0) return;
            if (!now && AppRam.InFront(pids)) return; // you are using Discord right now - leave it alone
            long before = AppRam.InUse(pids);
            if (AppRam.Save(pids) == 0)
            {
                if (now) Log("Quillion could not reach Discord's memory (Discord runs as another account).", "warn");
                return;
            }
            long after = AppRam.InUse(pids);
            discordBefore = before; discordAfter = after;
            if (now) Log("Discord RAM: " + Bytes(before) + " -> " + Bytes(after) + ". Calls and chats keep working.", "ok");
        }

        void DiscordUi()
        {
            PresenceUi();
            bool running = Discord.Running;
            bool saver = Settings.Get("discordRam") != "0";
            E<TextBlock>("DiscordKicker").Text = running ? "Discord is running" : "Discord is off";
            E<FrameworkElement>("DiscordDot").Opacity = running ? 1 : 0.35;
            long now = running ? Discord.RamInUse() : 0;
            E<TextBlock>("DiscordRam").Text = running ? Bytes(now) : "--";
            E<TextBlock>("DiscordTitle").Text = running ? "Discord uses " + Bytes(now) + " of RAM" : "Discord with less RAM";
            string sub;
            if (!running) sub = Discord.Installed ? "Start Discord - Quillion keeps its memory small while you play." : "Discord is not installed on this account.";
            else if (discordBefore > 0 && discordAfter >= 0 && saver) sub = "Last clean-up: " + Bytes(discordBefore) + " -> " + Bytes(discordAfter) + ". Discord gets back only what it really uses.";
            else if (saver) sub = "The RAM saver cleans Discord every 20 seconds (not while you are using the Discord window).";
            else sub = "The RAM saver is off - turn it on below, or press 'Free RAM now'.";
            if (running)
            {
                var pids = Discord.Pids();
                if (AppRam.Reachable(pids) < pids.Count)
                    sub = "A second Discord runs as administrator (another account) - Quillion can't reach it and it is not counted here. " +
                          "Quit Discord in the tray (right-click > Quit Discord) and start it again normally, or restart Quillion as admin.";
            }
            E<TextBlock>("DiscordSub").Text = sub;
            E<Button>("BtnDiscordOpen").Content = running ? "Open Discord" : (Discord.Installed ? "Start Discord" : "Get Discord");
            bool open = running && Discord.WindowOpen;
            E<Button>("BtnDiscordTray").IsEnabled = open;
            E<Button>("BtnDiscordFree").IsEnabled = running;
            E<TextBlock>("DiscordWinState").Text = !running ? "Discord is not running." :
                (open ? "The Discord window is open." : "Discord runs in the background - your friends still see you online.");
        }
    }
}
