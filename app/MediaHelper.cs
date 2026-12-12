// Quillion - reaches Spotify's media session when Quillion runs as another account (administrator on a managed PC).
// Windows only shows the session to the person at the desktop. So Quillion starts itself for a moment as that person
// ("--media"), with their normal rights: it does one thing (shuffle, repeat, seek or just look), writes the answer and stops.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Threading;
using GsmManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using GsmSession = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using GsmStatus = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;
using RepeatMode = Windows.Media.MediaPlaybackAutoRepeatMode;

namespace Pulse
{
    class MediaState
    {
        public bool Playing, Shuffle;
        public int Repeat; // 0 off, 1 one song, 2 the list
        public double Pos, Len;
        public string Title = "", Artist = "", Album = "";
        public byte[] Cover;
        public DateTime Measured;
        /// The song time right now: the answer is a moment old when it arrives.
        public double PosNow { get { return Pos + (Playing ? Math.Max(0, Math.Min(10, (DateTime.UtcNow - Measured).TotalSeconds)) : 0); } }
    }

    static class MediaHelper
    {
        // ------------------------------------------------------------ the short-lived side: Quillion.exe --media <command> <answer file> [seconds]
        public static int Run(string[] args)
        {
            int code = 1;
            var t = new Thread(() => { try { code = Work(args); } catch { code = 1; } });
            t.SetApartmentState(ApartmentState.MTA); t.IsBackground = true; t.Start();
            return t.Join(8000) ? code : 2;
        }

        static T Wait<T>(Windows.Foundation.IAsyncOperation<T> op)
        {
            using (var done = new ManualResetEvent(false))
            {
                op.Completed = (o, s) => { try { done.Set(); } catch { } };
                if (op.Status == Windows.Foundation.AsyncStatus.Started && !done.WaitOne(3000)) throw new TimeoutException();
                return op.GetResults();
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Work(string[] args)
        {
            string cmd = args[1], file = args[2];
            GsmSession s = null;
            foreach (var x in Wait(GsmManager.RequestAsync()).GetSessions())
                if (x.SourceAppUserModelId != null && x.SourceAppUserModelId.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0) { s = x; break; }
            if (s == null) return 3;

            var pb = s.GetPlaybackInfo();
            bool shuffle = pb.IsShuffleActive.HasValue && pb.IsShuffleActive.Value;
            var repeat = pb.AutoRepeatMode.HasValue ? pb.AutoRepeatMode.Value : RepeatMode.None;
            if (cmd == "shuffle") Wait(s.TryChangeShuffleActiveAsync(!shuffle));
            else if (cmd == "repeat") Wait(s.TryChangeAutoRepeatModeAsync(repeat == RepeatMode.None ? RepeatMode.List : repeat == RepeatMode.List ? RepeatMode.Track : RepeatMode.None));
            else if (cmd == "seek") Wait(s.TryChangePlaybackPositionAsync((long)(double.Parse(args[3], CultureInfo.InvariantCulture) * 10000000)));
            if (cmd != "look" && cmd != "time") // Spotify needs a moment: wait until the change shows up, then report what is really on
                for (int i = 0; i < 12; i++)
                {
                    Thread.Sleep(100);
                    pb = s.GetPlaybackInfo();
                    bool sh = pb.IsShuffleActive.HasValue && pb.IsShuffleActive.Value;
                    var rp = pb.AutoRepeatMode.HasValue ? pb.AutoRepeatMode.Value : RepeatMode.None;
                    if (cmd == "shuffle" && sh != shuffle || cmd == "repeat" && rp != repeat || cmd == "seek" && i == 4) break;
                }

            var tl = s.GetTimelineProperties();
            bool playing = pb.PlaybackStatus == GsmStatus.Playing;
            double len = Math.Max(0, (tl.EndTime - tl.StartTime).TotalSeconds), pos = tl.Position.TotalSeconds;
            if (playing && tl.LastUpdatedTime.Year > 2000) pos += Math.Max(0, (DateTimeOffset.Now - tl.LastUpdatedTime).TotalSeconds);
            long measured = DateTime.UtcNow.Ticks;
            var p = Wait(s.TryGetMediaPropertiesAsync());
            string cover = "";
            if (cmd == "look" && p.Thumbnail != null)
            {
                try
                {
                    var st = Wait(p.Thumbnail.OpenReadAsync());
                    var reader = new Windows.Storage.Streams.DataReader(st);
                    var load = reader.LoadAsync((uint)Math.Min(st.Size, 4L * 1024 * 1024));
                    for (int i = 0; i < 150 && load.Status == Windows.Foundation.AsyncStatus.Started; i++) Thread.Sleep(10);
                    var buf = new byte[load.GetResults()];
                    reader.ReadBytes(buf);
                    cover = Convert.ToBase64String(buf);
                    reader.Dispose(); st.Dispose();
                }
                catch { }
            }
            Func<string, string> b64 = x => Convert.ToBase64String(Encoding.UTF8.GetBytes(x ?? ""));
            var ci = CultureInfo.InvariantCulture;
            File.WriteAllLines(file + ".tmp", new[] {
                playing ? "1" : "0", pb.IsShuffleActive.HasValue && pb.IsShuffleActive.Value ? "1" : "0",
                ((int)(pb.AutoRepeatMode.HasValue ? pb.AutoRepeatMode.Value : RepeatMode.None)).ToString(ci),
                pos.ToString(ci), len.ToString(ci), b64(p.Title), b64(p.Artist), b64(p.AlbumTitle), cover, measured.ToString(ci) });
            File.Move(file + ".tmp", file);
            return 0;
        }

        // ------------------------------------------------------------ the asking side
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct StartupInfo
        {
            public int cb; public string reserved, desktop, title;
            public int x, y, xSize, ySize, xChars, yChars, fill, flags; public short show, cb2; public IntPtr res2, hIn, hOut, hErr;
        }
        [StructLayout(LayoutKind.Sequential)] struct ProcessInfo { public IntPtr process, thread; public int pid, tid; }
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool DuplicateTokenEx(IntPtr token, uint access, IntPtr attr, int level, int type, out IntPtr copy);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateProcessWithTokenW(IntPtr token, int logon, string app, StringBuilder cmd, int flags, IntPtr env, string dir, ref StartupInfo si, out ProcessInfo pi);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);

        /// Starts Quillion's helper as the person at the desktop (their normal rights, never more) and waits for it.
        static void StartAsDesktopUser(string exe, string arguments)
        {
            if (!DeskUser.IsOther)
            {
                using (var p = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false })) p.WaitForExit(9000);
                return;
            }
            uint pid; GetWindowThreadProcessId(GetShellWindow(), out pid);
            IntPtr h = Native.OpenProcess(0x1000, false, (int)pid), tok = IntPtr.Zero, copy = IntPtr.Zero;
            if (h == IntPtr.Zero) throw new Win32Exception();
            try
            {
                if (!OpenProcessToken(h, 0x0002 | 0x0008, out tok)) throw new Win32Exception();
                if (!DuplicateTokenEx(tok, 0x0001 | 0x0002 | 0x0008 | 0x0080 | 0x0100, IntPtr.Zero, 2, 1, out copy)) throw new Win32Exception();
                var si = new StartupInfo(); si.cb = Marshal.SizeOf(typeof(StartupInfo));
                ProcessInfo pi;
                if (!CreateProcessWithTokenW(copy, 0, exe, new StringBuilder("\"" + exe + "\" " + arguments), 0, IntPtr.Zero, Path.GetDirectoryName(exe), ref si, out pi)) throw new Win32Exception();
                WaitForSingleObject(pi.process, 9000);
                Native.CloseHandle(pi.thread); Native.CloseHandle(pi.process);
            }
            finally { if (copy != IntPtr.Zero) Native.CloseHandle(copy); if (tok != IntPtr.Zero) Native.CloseHandle(tok); Native.CloseHandle(h); }
        }

        /// Runs one command in the background; `done` gets the state on the UI thread, or null with the reason.
        public static void Ask(string cmd, double value, Dispatcher d, Action<MediaState, string> done)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                MediaState st = null; string why = "no answer";
                string dir = Path.Combine(DeskUser.Local, "Quillion"), file = Path.Combine(dir, "media-" + Guid.NewGuid().ToString("N") + ".txt");
                try
                {
                    StartAsDesktopUser(Assembly.GetExecutingAssembly().Location, "--media " + cmd + " \"" + file + "\" " + value.ToString(CultureInfo.InvariantCulture));
                    if (File.Exists(file))
                    {
                        var l = File.ReadAllLines(file); var ci = CultureInfo.InvariantCulture;
                        Func<string, string> text = x => Encoding.UTF8.GetString(Convert.FromBase64String(x));
                        st = new MediaState { Playing = l[0] == "1", Shuffle = l[1] == "1", Repeat = int.Parse(l[2], ci), Pos = double.Parse(l[3], ci), Len = double.Parse(l[4], ci),
                            Title = text(l[5]), Artist = text(l[6]), Album = text(l[7]), Cover = l[8].Length > 0 ? Convert.FromBase64String(l[8]) : null, Measured = new DateTime(long.Parse(l[9], ci), DateTimeKind.Utc) };
                    }
                }
                catch (Exception ex) { why = ex.Message; st = null; }
                try { File.Delete(file); File.Delete(file + ".tmp"); } catch { }
                d.BeginInvoke(new Action(() => { try { done(st, why); } catch { } }));
            });
        }
    }
}
