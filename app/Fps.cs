// Quillion - FPS measurement (ETW present events, read-only) and the in-game overlay window.
// Nothing is injected into games: Windows itself reports every frame a game presents.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Pulse
{
    static class FpsMonitor
    {
        const string SessionName = "QuillionFps";
        static readonly Guid DxgiGuid = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");   // Microsoft-Windows-DXGI
        static readonly Guid D3d9Guid = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");   // Microsoft-Windows-D3D9
        static readonly Guid KrnlGuid = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");   // Microsoft-Windows-DxgKrnl
        static long dxA, dxB, d9A, d9B, krA, krB;

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint StartTrace(out ulong handle, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern uint ControlTrace(ulong handle, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll")] static extern uint EnableTraceEx2(ulong handle, ref Guid provider, uint control, byte level, ulong anyKeyword, ulong allKeyword, uint timeout, IntPtr parameters);
        [DllImport("advapi32.dll", EntryPoint = "OpenTraceW", ExactSpelling = true, SetLastError = true)] static extern ulong OpenTrace(IntPtr logfile);
        [DllImport("advapi32.dll")] static extern uint ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")] static extern uint CloseTrace(ulong handle);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate void EventRecordCallback(IntPtr record);

        static EventRecordCallback callback;
        static ulong consumer = ulong.MaxValue;
        static IntPtr logfileBuf = IntPtr.Zero, nameBuf = IntPtr.Zero;
        static readonly object sync = new object();
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

        public static bool Running { get; private set; }
        public static string LastError { get; private set; }
        public static bool DebugMode;
        public static string Diag = "";
        public static int TotalEvents;
        public static readonly Dictionary<string, int> DebugCounts = new Dictionary<string, int>();

        static void Halves(Guid g, out long a, out long b) { var x = g.ToByteArray(); a = BitConverter.ToInt64(x, 0); b = BitConverter.ToInt64(x, 8); }

        static IntPtr NewProps()
        {
            const int size = 120 + 2048;
            IntPtr p = Marshal.AllocHGlobal(size);
            Marshal.Copy(new byte[size], 0, p, size);
            Marshal.WriteInt32(p, 0, size);          // Wnode.BufferSize
            Marshal.WriteInt32(p, 40, 1);            // Wnode.ClientContext = QPC clock
            Marshal.WriteInt32(p, 44, 0x00020000);   // Wnode.Flags = WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 64);           // BufferSize (KB)
            Marshal.WriteInt32(p, 64, 0x00000100);   // LogFileMode = EVENT_TRACE_REAL_TIME_MODE
            Marshal.WriteInt32(p, 68, 1);            // FlushTimer = 1 s
            Marshal.WriteInt32(p, 116, 120);         // LoggerNameOffset
            return p;
        }

        static void StopSession()
        {
            IntPtr p = NewProps();
            try { ControlTrace(0, SessionName, p, 1); } catch { } finally { Marshal.FreeHGlobal(p); }
        }

        public static bool Start()
        {
            if (Running) return true;
            LastError = null;
            if (IntPtr.Size != 8) { LastError = "FPS counter needs 64-bit Windows."; return false; }
            Halves(DxgiGuid, out dxA, out dxB); Halves(D3d9Guid, out d9A, out d9B); Halves(KrnlGuid, out krA, out krB);
            try
            {
                StopSession(); // stale session from a previous crash
                ulong session;
                IntPtr props = NewProps();
                uint r;
                try { r = StartTrace(out session, SessionName, props); } finally { Marshal.FreeHGlobal(props); }
                if (r != 0) { LastError = r == 5 ? "Needs administrator rights." : "Windows could not start FPS tracing (error " + r + ")."; return false; }

                Guid g = DxgiGuid; uint e1 = EnableTraceEx2(session, ref g, 1, 4, 0, 0, 0, IntPtr.Zero);
                g = D3d9Guid; uint e2 = EnableTraceEx2(session, ref g, 1, 4, 0, 0, 0, IntPtr.Zero);
                g = KrnlGuid; uint e3 = EnableTraceEx2(session, ref g, 1, 4, 0x8000000, 0, 0, IntPtr.Zero); // Present keyword only
                Diag = "session=" + session + " enable=" + e1 + "/" + e2 + "/" + e3;

                callback = OnEvent;
                logfileBuf = Marshal.AllocHGlobal(448);                       // sizeof(EVENT_TRACE_LOGFILEW) on x64
                Marshal.Copy(new byte[448], 0, logfileBuf, 448);
                nameBuf = Marshal.StringToHGlobalUni(SessionName);
                Marshal.WriteIntPtr(logfileBuf, 8, nameBuf);                  // LoggerName
                Marshal.WriteInt32(logfileBuf, 28, 0x00000100 | 0x10000000);  // REAL_TIME | EVENT_RECORD
                Marshal.WriteIntPtr(logfileBuf, 424, Marshal.GetFunctionPointerForDelegate(callback)); // EventRecordCallback
                consumer = OpenTrace(logfileBuf);
                if (consumer == ulong.MaxValue) { LastError = "Windows could not open the FPS trace (error " + Marshal.GetLastWin32Error() + ")."; StopSession(); FreeBuffers(); return false; }

                Diag += " consumer=" + consumer;
                var t = new Thread(() => { try { uint pr = ProcessTrace(new[] { consumer }, 1, IntPtr.Zero, IntPtr.Zero); Diag += " processTrace=" + pr; } catch (Exception ex) { Diag += " processTraceEx=" + ex.Message; } }) { IsBackground = true, Name = "Quillion FPS" };
                t.Start();
                Running = true;
                lock (sync) { appFrames.Clear(); krnlFrames.Clear(); }
                return true;
            }
            catch (Exception ex) { LastError = ex.Message; return false; }
        }

        public static void Stop()
        {
            if (!Running) { return; }
            Running = false;
            StopSession();
            try { if (consumer != ulong.MaxValue) CloseTrace(consumer); } catch { }
            consumer = ulong.MaxValue;
            // buffers are freed on next start (ProcessTrace may still be returning)
        }

        static void FreeBuffers()
        {
            if (logfileBuf != IntPtr.Zero) { Marshal.FreeHGlobal(logfileBuf); logfileBuf = IntPtr.Zero; }
            if (nameBuf != IntPtr.Zero) { Marshal.FreeHGlobal(nameBuf); nameBuf = IntPtr.Zero; }
        }

        static void OnEvent(IntPtr rec)
        {
            if (DebugMode) Interlocked.Increment(ref TotalEvents);
            try
            {
                int pid = Marshal.ReadInt32(rec, 12);
                long a = Marshal.ReadInt64(rec, 24), b = Marshal.ReadInt64(rec, 32);
                int id = (ushort)Marshal.ReadInt16(rec, 40);
                int kind = 0; string prov = null;
                if (a == dxA && b == dxB) { prov = "DXGI"; if (id == 42 || id == 55) kind = 1; }
                else if (a == d9A && b == d9B) { prov = "D3D9"; if (id == 1) kind = 1; }
                else if (a == krA && b == krB) { prov = "DxgKrnl"; if (id == 184) kind = 2; }
                if (kind == 0 && !DebugMode) return; // most kernel graphics events are not frames
                lock (sync)
                {
                    if (DebugMode)
                    {
                        if (prov == null) prov = new Guid(BitConverter.GetBytes(a).Concat(BitConverter.GetBytes(b)).ToArray()).ToString().Substring(0, 8);
                        string k = pid + " " + prov + " " + id; int c;
                        DebugCounts.TryGetValue(k, out c); DebugCounts[k] = c + 1;
                    }
                    if (kind == 0) return;
                    long ts = Marshal.ReadInt64(rec, 16); // QPC time the frame was presented
                    var d = kind == 1 ? appFrames : krnlFrames;
                    Queue<long> q;
                    if (!d.TryGetValue(pid, out q)) { q = new Queue<long>(256); d[pid] = q; }
                    q.Enqueue(ts);
                    long keep = ts - 2 * Qpc;
                    while (q.Count > 0 && q.Peek() < keep) q.Dequeue();
                    if (q.Count > 4000) q.Dequeue();
                }
            }
            catch { }
        }

        static readonly long Qpc = System.Diagnostics.Stopwatch.Frequency;
        static Dictionary<int, Queue<long>> appFrames = new Dictionary<int, Queue<long>>(), krnlFrames = new Dictionary<int, Queue<long>>();

        /// FPS of a process over the last second, based on the frames' own timestamps,
        /// so it does not matter that Windows delivers the events in bursts. 0 = not presenting.
        public static double SampleFps(int pid)
        {
            lock (sync)
            {
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                // forget processes that stopped presenting
                foreach (var d in new[] { appFrames, krnlFrames })
                    foreach (var k in d.Where(kv => kv.Value.Count == 0 || now - Last(kv.Value) > 5 * Qpc).Select(kv => kv.Key).ToList()) d.Remove(k);
                double f = Rate(appFrames, pid, now);
                return f > 0 ? f : Rate(krnlFrames, pid, now);
            }
        }

        static long Last(Queue<long> q) { long l = 0; foreach (var t in q) l = t; return l; }

        static double Rate(Dictionary<int, Queue<long>> d, int pid, long now)
        {
            Queue<long> q;
            if (!d.TryGetValue(pid, out q) || q.Count < 2) return 0;
            long last = Last(q);
            if (now - last > 3 * Qpc) return 0;            // game paused / minimized
            long from = last - Qpc;                          // 1-second window ending at the newest frame
            int n = 0; long first = 0;
            foreach (var t in q) if (t >= from) { if (n == 0) first = t; n++; }
            if (n < 2 || last <= first) return 0;
            return (n - 1) * (double)Qpc / (last - first);
        }
    }

    /// Small always-on-top, click-through window that shows FPS over games.
    class OverlayWindow : Window
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

        readonly TextBlock fps, unit, frame, stats, game;
        readonly StackPanel statsRow, fpsRow, mainRow;
        readonly Border accentBar, frameBorder;
        readonly System.Windows.Shapes.Ellipse avatar;
        readonly Border musicRow, musicCover;
        readonly TextBlock musicTitle, musicArtist;
        ImageSource musicImg;

        /// Shows the song that is playing (with its cover) under the FPS; null title hides the row.
        public void SetMusic(ImageSource cover, string title, string artist)
        {
            bool show = !string.IsNullOrEmpty(title);
            var vis = show ? Visibility.Visible : Visibility.Collapsed;
            if (musicRow.Visibility != vis) musicRow.Visibility = vis;
            if (!show) return;
            if (musicTitle.Text != title) musicTitle.Text = title;
            if (musicArtist.Text != (artist ?? "")) musicArtist.Text = artist ?? "";
            if (!ReferenceEquals(musicImg, cover))
            {
                musicImg = cover;
                musicCover.Background = cover != null ? new ImageBrush(cover) { Stretch = Stretch.UniformToFill } : (Brush)B("#33FFFFFF");
            }
        }

        /// Matches the overlay to the app's accent colour and (optionally) shows the player's avatar.
        public void SetLook(Color accent, ImageSource avatarImage, bool showAvatar)
        {
            var a = new SolidColorBrush(accent); a.Freeze();
            accentBar.Background = a;
            frameBorder.BorderBrush = B("#30" + accent.R.ToString("X2") + accent.G.ToString("X2") + accent.B.ToString("X2"));
            if (showAvatar && avatarImage != null)
            {
                avatar.Fill = new ImageBrush(avatarImage) { Stretch = Stretch.UniformToFill };
                avatar.Stroke = a;
                avatar.Visibility = Visibility.Visible;
            }
            else { avatar.Fill = null; avatar.Visibility = Visibility.Collapsed; }
        }

        static SolidColorBrush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }

        public OverlayWindow()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
            Title = "Quillion FPS";
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

            fps = new TextBlock { Text = "--", FontSize = 26, FontWeight = FontWeights.Bold, Foreground = B("#3DDC84"), FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI") };
            unit = new TextBlock { Text = "FPS", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = B("#AEB3C2"), Margin = new Thickness(5, 0, 0, 5), VerticalAlignment = VerticalAlignment.Bottom };
            frame = new TextBlock { Text = "", FontSize = 11, Foreground = B("#7F8699"), Margin = new Thickness(10, 0, 0, 5), VerticalAlignment = VerticalAlignment.Bottom };
            var top = fpsRow = new StackPanel { Orientation = Orientation.Horizontal };
            top.Children.Add(fps); top.Children.Add(unit); top.Children.Add(frame);
            stats = new TextBlock { FontSize = 11, Foreground = B("#C9CDD8") };
            statsRow = new StackPanel { Margin = new Thickness(0, 1, 0, 0) };
            statsRow.Children.Add(stats);
            game = new TextBlock { FontSize = 10, Foreground = B("#7F8699"), MaxWidth = 200, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(top); stack.Children.Add(statsRow); stack.Children.Add(game);
            accentBar = new Border { Width = 3, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 2, 10, 2), Background = B("#FF2E4D") };
            avatar = new System.Windows.Shapes.Ellipse { Width = 34, Height = 34, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, StrokeThickness = 1.5 };
            var row = mainRow = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(accentBar); row.Children.Add(avatar); row.Children.Add(stack);

            // now playing (Spotify): small cover + song + artist
            musicCover = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(6), Background = B("#33FFFFFF"), VerticalAlignment = VerticalAlignment.Center };
            musicTitle = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = B("#F3F3F6"), MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis };
            musicArtist = new TextBlock { FontSize = 10, Foreground = B("#9BA1B0"), MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis };
            var mText = new StackPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            mText.Children.Add(musicTitle); mText.Children.Add(musicArtist);
            var mRow = new StackPanel { Orientation = Orientation.Horizontal };
            mRow.Children.Add(musicCover); mRow.Children.Add(mText);
            musicRow = new Border { Child = mRow, Margin = new Thickness(13, 7, 0, 0), Padding = new Thickness(0, 7, 0, 0), BorderBrush = B("#22FFFFFF"), BorderThickness = new Thickness(0, 1, 0, 0), Visibility = Visibility.Collapsed };
            var outer = new StackPanel();
            outer.Children.Add(row); outer.Children.Add(musicRow);

            frameBorder = new Border
            {
                CornerRadius = new CornerRadius(12), Background = B("#E0090A0D"), BorderBrush = B("#30FFFFFF"),
                BorderThickness = new Thickness(1), Padding = new Thickness(8, 7, 14, 8), Child = outer, MinWidth = 118
            };
            Content = frameBorder;
            SourceInitialized += (s, e) =>
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                // WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED -> clicks go straight to the game
                SetWindowLong(h, -20, GetWindowLong(h, -20) | (Editing ? 0 : 0x20) | 0x80 | 0x08000000 | 0x80000);
            };
        }

        public void UpdateView(double value, string gameName, double cpu, double ram, bool showStats, bool showFrame, string note)
        {
            if (value >= 1)
            {
                int f = (int)Math.Round(value);
                fps.Text = f.ToString();
                fps.Foreground = B(f >= 60 ? "#3DDC84" : f >= 30 ? "#F5A524" : "#FF5C5C");
                frame.Text = showFrame ? (1000.0 / value).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " ms" : "";
            }
            else { fps.Text = "--"; fps.Foreground = B("#7F8699"); frame.Text = ""; }
            statsRow.Visibility = showStats ? Visibility.Visible : Visibility.Collapsed;
            stats.Text = "CPU " + Math.Round(cpu) + "%   RAM " + Math.Round(ram) + "%";
            game.Text = note ?? gameName ?? "";
            game.Visibility = string.IsNullOrEmpty(game.Text) ? Visibility.Collapsed : Visibility.Visible;
        }

        /// A window for one part: "Music" or "Stats" (see OverlayParts.cs).
        public void Only(string part)
        {
            Title = "Quillion " + part;
            if (part == "Music") { mainRow.Visibility = Visibility.Collapsed; musicRow.Margin = new Thickness(2, 1, 0, 1); musicRow.Padding = new Thickness(0); musicRow.BorderThickness = new Thickness(0); }
            else { fpsRow.Visibility = Visibility.Collapsed; stats.FontSize = 13; }
        }

        public void Place(string corner) { Place(corner, 0); }
        public void Place(string corner, double offset)
        {
            UpdateLayout();
            double w = ActualWidth, h = ActualHeight, sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            Left = corner.EndsWith("Left") ? 14 : sw - w - 14;
            Top = corner.StartsWith("Top") ? 14 + offset : sh - h - 14 - offset;
        }

        // ---- your own spot: drag the window with the mouse (see OverlayParts.cs)
        [StructLayout(LayoutKind.Sequential)] struct R { public int l, t, r, b; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MonInfo { public int size; public R all, work; public int flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name; }
        delegate bool MonProc(IntPtr m, IntPtr dc, IntPtr r, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonProc f, IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr m, ref MonInfo mi);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);

        static bool Info(IntPtr m, out MonInfo mi) { mi = new MonInfo(); mi.size = Marshal.SizeOf(typeof(MonInfo)); return GetMonitorInfo(m, ref mi); }

        // the part of the free space left of and above the window: 0 = against the left (top) edge, 1 = against the right
        // (bottom) edge. So a window at an edge stays there when its text gets longer or shorter.
        public double FreeX, FreeY;
        public string ScreenName = "";
        public bool Editing { get; private set; }
        public event Action Moved;
        public bool ClicksGoThrough { get { return (GetWindowLong(new WindowInteropHelper(this).Handle, -20) & 0x20) != 0; } }

        /// On: the window can be dragged with the mouse. Off: clicks go to the game again.
        public void Edit(bool on)
        {
            if (Editing == on) return;
            Editing = on; Cursor = on ? Cursors.SizeAll : null;
            IntPtr h = new WindowInteropHelper(this).Handle;
            if (h != IntPtr.Zero) { int s = GetWindowLong(h, -20); SetWindowLong(h, -20, on ? s & ~0x20 : s | 0x20); }
            frameBorder.BorderBrush = on ? Brushes.White : B("#30FFFFFF");
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (!Editing) return;
            try { DragMove(); } catch { return; }
            Dropped();
        }

        /// Remembers where the window is now.
        public void Dropped()
        {
            IntPtr h = new WindowInteropHelper(this).Handle; R r; MonInfo mi;
            if (!GetWindowRect(h, out r) || !Info(MonitorFromWindow(h, 2), out mi)) return;
            FreeX = Part(r.l - mi.all.l, mi.all.r - mi.all.l - (r.r - r.l));
            FreeY = Part(r.t - mi.all.t, mi.all.b - mi.all.t - (r.b - r.t));
            ScreenName = mi.name;
            if (Moved != null) Moved();
        }
        static double Part(double at, double free) { return free <= 0 ? 0 : Math.Max(0, Math.Min(1, at / free)); }

        /// Puts the window on its own spot, always completely on the screen. Is that screen gone? Then on the main screen.
        public void PlaceOwn()
        {
            UpdateLayout();
            IntPtr h = new WindowInteropHelper(this).Handle; R r;
            if (h == IntPtr.Zero || !GetWindowRect(h, out r)) return;
            MonInfo to = new MonInfo(); bool found = false, right = false;
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, dc, x, d) =>
            {
                MonInfo mi;
                if (!Info(m, out mi)) return true;
                if (mi.name == ScreenName) { to = mi; found = right = true; }
                else if (!right && (mi.flags & 1) != 0) { to = mi; found = true; } // the main screen
                return !right;
            }, IntPtr.Zero);
            if (!found) return;
            int x0 = to.all.l + (int)Math.Round(FreeX * Math.Max(0, to.all.r - to.all.l - (r.r - r.l)));
            int y0 = to.all.t + (int)Math.Round(FreeY * Math.Max(0, to.all.b - to.all.t - (r.b - r.t)));
            if (x0 != r.l || y0 != r.t) SetWindowPos(h, IntPtr.Zero, x0, y0, 0, 0, 0x0001 | 0x0004 | 0x0010); // NOSIZE|NOZORDER|NOACTIVATE
        }

        public void KeepOnTop()
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            if (h != IntPtr.Zero) SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200); // TOPMOST, NOSIZE|NOMOVE|NOACTIVATE|NOOWNERZORDER
        }
    }
}
