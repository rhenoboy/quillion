// Quillion - Spotify in the background.
// Starts / hides the Spotify window, sends it commands, and sets its own volume (Core Audio).
// Playback info comes from the Windows media controls (see AppMusic.cs) - Quillion never touches the Spotify account.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Threading;

namespace Pulse
{
    static class Spotify
    {
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        const int SW_HIDE = 0, SW_SHOW = 5, SW_SHOWMINNOACTIVE = 7, SW_RESTORE = 9;
        public const int CmdPlayPause = 14, CmdNext = 11, CmdPrev = 12;

        static IntPtr mainWnd = IntPtr.Zero;
        /// True once Quillion hid the window (so it can bring it back when Quillion closes).
        public static bool HiddenByPulse;

        /// Spotify of the person at the desktop first (Quillion may run as another admin account - see DeskUser).
        public static string Exe
        {
            get
            {
                var homes = new List<string> { DeskUser.Profile, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
                foreach (var home in homes)
                {
                    string p = Path.Combine(home, "AppData\\Roaming\\Spotify\\Spotify.exe");
                    if (File.Exists(p)) return p;
                    p = Path.Combine(home, "AppData\\Local\\Microsoft\\WindowsApps\\Spotify.exe");
                    if (File.Exists(p)) return p; // Microsoft Store version
                }
                return null;
            }
        }

        /// True when the Spotify file belongs to the person at the desktop (so explorer, running as them, may open it).
        static bool ExeIsDesktopUsers(string exe)
        {
            return exe != null && exe.StartsWith(DeskUser.Profile + "\\", StringComparison.OrdinalIgnoreCase);
        }
        public static bool Installed { get { return Exe != null; } }

        public static HashSet<uint> Pids()
        {
            var set = new HashSet<uint>();
            foreach (var p in Process.GetProcessesByName("Spotify")) { set.Add((uint)p.Id); p.Dispose(); }
            return set;
        }
        public static bool Running { get { return Pids().Count > 0; } }

        /// Spotify's real top-level windows (titled Chromium frames, not popups or helpers).
        static List<IntPtr> FindWindows(bool onlyVisible)
        {
            var list = new List<IntPtr>();
            var pids = Pids();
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
                if (sb.Length == 0) return true;
                list.Add(h);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        static IntPtr MainWindow()
        {
            if (mainWnd != IntPtr.Zero && IsWindow(mainWnd)) return mainWnd;
            var vis = FindWindows(true);
            if (vis.Count > 0) return mainWnd = vis[0];
            var all = FindWindows(false);
            return mainWnd = all.Count > 0 ? all[0] : IntPtr.Zero;
        }

        public static bool WindowVisible { get { return FindWindows(true).Count > 0; } }

        /// What Spotify shows in its window title: "Artist - Song" while playing, "Spotify ..." when paused.
        /// Works even when Windows does not share the media session (e.g. Quillion runs as another account).
        public static string NowPlayingTitle(out bool playing)
        {
            playing = false;
            var h = MainWindow();
            if (h == IntPtr.Zero) return null;
            var sb = new StringBuilder(512); GetWindowText(h, sb, 512);
            string t = sb.ToString();
            if (t.Length == 0 || t.StartsWith("Spotify", StringComparison.OrdinalIgnoreCase) || t.IndexOf(" - ", StringComparison.Ordinal) < 0) return null;
            playing = true;
            return t;
        }

        /// Hides every visible Spotify window. Music keeps playing.
        public static int Hide()
        {
            int n = 0;
            foreach (var h in FindWindows(true)) { mainWnd = h; ShowWindow(h, SW_HIDE); n++; }
            if (n > 0) HiddenByPulse = true;
            return n;
        }

        /// Brings the Spotify window back (activate = open it in front, otherwise only to the taskbar).
        public static bool Show(bool activate)
        {
            var h = MainWindow();
            if (h == IntPtr.Zero) return false;
            if (activate) { ShowWindow(h, SW_RESTORE); ShowWindow(h, SW_SHOW); SetForegroundWindow(h); }
            else ShowWindow(h, SW_SHOWMINNOACTIVE);
            return true;
        }

        static bool IsAdmin
        {
            get { return new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator); }
        }

        /// Starts Spotify as you - never as administrator, even when Quillion itself runs as admin.
        public static void Start(bool minimized)
        {
            string exe = Exe;
            if (IsAdmin)
            {
                // explorer runs as the person at the desktop, so Spotify starts as them (their account, their music).
                // Spotify in another account's folder is off-limits to them - then their own spotify: link starts it.
                string target = ExeIsDesktopUsers(exe) ? exe : "spotify:";
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + target + "\"") { UseShellExecute = false });
                return;
            }
            Process.Start(new ProcessStartInfo(exe, minimized ? "--minimized" : "") { UseShellExecute = true });
        }

        /// Opens a spotify: link (search, liked songs...) in the Spotify app - again never as administrator.
        public static void Open(string uri)
        {
            if (IsAdmin) { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + uri + "\"") { UseShellExecute = false }); return; }
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }

        /// Media command straight to the Spotify window - used before Windows lists Spotify as a media session.
        public static bool AppCommand(int cmd)
        {
            var h = MainWindow();
            if (h == IntPtr.Zero) return false;
            SendMessage(h, 0x0319 /*WM_APPCOMMAND*/, h, (IntPtr)(cmd << 16));
            return true;
        }

        // ---------------------------------------------------------- RAM saver
        /// RAM Spotify really holds right now - the same number Task Manager shows.
        public static long RamInUse() { return AppRam.InUse(Pids()); }
        /// True while you are using the Spotify window yourself (then Quillion leaves it alone).
        public static bool InFront { get { return AppRam.InFront(Pids()); } }
        /// Low memory priority + unused memory out of RAM. Music keeps playing.
        public static int SaveRam() { return AppRam.Save(Pids()); }

        /// Closes Spotify: asks politely first, then ends what is left.
        public static void Close()
        {
            foreach (var h in FindWindows(false)) PostMessage(h, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero);
            var t = new Thread(() =>
            {
                Thread.Sleep(2500);
                foreach (var p in Process.GetProcessesByName("Spotify")) { try { p.Kill(); } catch { } p.Dispose(); }
            });
            t.IsBackground = false; // finish even while Quillion exits
            t.Start();
        }
    }

    // ---------------------------------------------------------------- per-app volume (Core Audio)
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCo { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr col);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice dev);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate([In] ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl();
        [PreserveSig] int GetSimpleAudioVolume();
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int n);
        [PreserveSig] int GetSession(int i, out IAudioSessionControl2 s);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(); [PreserveSig] int GetDisplayName(); [PreserveSig] int SetDisplayName(); [PreserveSig] int GetIconPath(); [PreserveSig] int SetIconPath();
        [PreserveSig] int GetGroupingParam(); [PreserveSig] int SetGroupingParam(); [PreserveSig] int RegisterAudioSessionNotification(); [PreserveSig] int UnregisterAudioSessionNotification();
        [PreserveSig] int GetSessionIdentifier(); [PreserveSig] int GetSessionInstanceIdentifier();
        [PreserveSig] int GetProcessId(out uint pid);
    }

    [ComImport, Guid("1C158861-B533-4B30-B1CF-E853E51C59B8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IChannelAudioVolume
    {
        [PreserveSig] int GetChannelCount(out uint n);
        [PreserveSig] int SetChannelVolume(uint index, float level, [In] ref Guid ctx);
        [PreserveSig] int GetChannelVolume(uint index, out float level);
    }

    static class AppVolume
    {
        /// Runs `act` on every audio session that belongs to one of `pids` (default speakers / headphones).
        static int ForEach(HashSet<uint> pids, Action<IChannelAudioVolume> act)
        {
            if (pids.Count == 0) return 0;
            int hits = 0;
            object enumObj = null, mgrObj = null;
            IMMDevice dev = null; IAudioSessionEnumerator list = null;
            try
            {
                enumObj = new MMDeviceEnumeratorCo();
                if (((IMMDeviceEnumerator)enumObj).GetDefaultAudioEndpoint(0 /*render*/, 1 /*multimedia*/, out dev) != 0 || dev == null) return 0;
                var iid = typeof(IAudioSessionManager2).GUID;
                if (dev.Activate(ref iid, 0x17, IntPtr.Zero, out mgrObj) != 0 || mgrObj == null) return 0;
                if (((IAudioSessionManager2)mgrObj).GetSessionEnumerator(out list) != 0 || list == null) return 0;
                int n; list.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IAudioSessionControl2 s;
                    if (list.GetSession(i, out s) != 0 || s == null) continue;
                    uint pid;
                    if (s.GetProcessId(out pid) == 0 && pids.Contains(pid))
                    {
                        var ch = s as IChannelAudioVolume;
                        if (ch != null) { act(ch); hits++; }
                    }
                    Marshal.ReleaseComObject(s);
                }
            }
            catch { }
            finally
            {
                if (list != null) Marshal.ReleaseComObject(list);
                if (mgrObj != null) Marshal.ReleaseComObject(mgrObj);
                if (dev != null) Marshal.ReleaseComObject(dev);
                if (enumObj != null) Marshal.ReleaseComObject(enumObj);
            }
            return hits;
        }

        static float beforeMute = 1f;

        /// Volume 0..1 (-1 when the app has no audio session yet). Muted = volume at 0.
        public static float Get(HashSet<uint> pids, out bool muted)
        {
            float v = -1;
            ForEach(pids, s =>
            {
                uint n;
                if (s.GetChannelCount(out n) != 0) return;
                for (uint c = 0; c < n; c++) { float x; if (s.GetChannelVolume(c, out x) == 0) v = Math.Max(v, x); }
            });
            muted = v >= 0 && v < 0.005f;
            return v;
        }

        public static bool Set(HashSet<uint> pids, float v)
        {
            var ctx = Guid.Empty;
            v = Math.Max(0f, Math.Min(1f, v));
            return ForEach(pids, s =>
            {
                uint n;
                if (s.GetChannelCount(out n) != 0) return;
                for (uint c = 0; c < n; c++) s.SetChannelVolume(c, v, ref ctx);
            }) > 0;
        }

        public static bool Mute(HashSet<uint> pids, bool mute)
        {
            if (mute)
            {
                bool m; float cur = Get(pids, out m);
                if (cur > 0.005f) beforeMute = cur;
                return Set(pids, 0f);
            }
            return Set(pids, beforeMute);
        }
    }

    // ---------------------------------------------------------------- WinRT async without the Windows SDK
    static class WinRt
    {
        /// Calls `ok` on the UI thread when the WinRT operation finishes (or `fail` when it does not).
        public static void Then<T>(Windows.Foundation.IAsyncOperation<T> op, Dispatcher d, Action<T> ok, Action<Exception> fail = null)
        {
            op.Completed = (o, status) =>
            {
                T result = default(T); Exception ex = null;
                try
                {
                    if (status == Windows.Foundation.AsyncStatus.Completed) result = o.GetResults();
                    else ex = new Exception("operation " + status);
                }
                catch (Exception e) { ex = e; }
                d.BeginInvoke(new Action(() =>
                {
                    try { if (ex == null) ok(result); else if (fail != null) fail(ex); }
                    catch { }
                }));
            };
        }
    }
}
