// Quillion - plays a GIF on your profile card. The frames are made small first and there is a limit, so a big GIF can't
// eat your RAM: at most 60 frames of 380 x 128 (about 12 MB), and only while the Profile page is open.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Pulse
{
    class GifPlayer
    {
        const int MaxFrames = 60, MaxSide = 2000, MaxCount = 900;
        List<BitmapSource> frames; List<int> times; int at; bool stopped;
        DispatcherTimer timer;
        public Action<ImageSource> Show;

        /// Reads the file on another thread, then starts. Show is called on the window's thread.
        public static GifPlayer Start(string file, int w, int h, Dispatcher ui, Action<ImageSource> show)
        {
            var g = new GifPlayer { Show = show }; byte[] all = File.ReadAllBytes(file); // at once, so the file is free again when you pick another one
            var t = new Thread(() =>
            {
                List<BitmapSource> f = null; List<int> ms = null;
                try { Read(all, w, h, () => g.stopped, out f, out ms); } catch (Exception) { f = null; } // not a good GIF: the still picture stays
                ui.BeginInvoke(new Action(() => { if (!g.stopped && f != null && f.Count > 1) { g.frames = f; g.times = ms; g.Play(); } }));
                Dispatcher.CurrentDispatcher.InvokeShutdown(); // pictures made here leave nothing behind
            }) { IsBackground = true, Name = "GIF", Priority = ThreadPriority.BelowNormal };
            t.Start();
            return g;
        }

        void Play()
        {
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(times[0]) };
            timer.Tick += (s, e) => { at = (at + 1) % frames.Count; timer.Interval = TimeSpan.FromMilliseconds(times[at]); Show(frames[at]); };
            Show(frames[0]); if (!paused) timer.Start();
        }
        bool paused;
        public ImageSource Now { get { return frames == null ? null : frames[at]; } }
        public void Pause(bool on) { paused = on; if (timer == null || stopped) return; if (on) timer.Stop(); else timer.Start(); }
        public void Stop() { stopped = true; if (timer != null) timer.Stop(); timer = null; frames = null; Show = null; }
        public int Count { get { return frames == null ? 0 : frames.Count; } }

        /// For a sticker: every picture as bytes (blue, green, red, how solid), the whole picture in a square. Also for a file with
        /// one picture. Stops after `most` milliseconds.
        public static void Pictures(byte[] file, int side, int most, out List<byte[]> list, out List<int> times)
        {
            list = new List<byte[]>(); times = new List<int>(); List<BitmapSource> f = null;
            if (file.Length > 6 && file[0] == 'G' && file[1] == 'I' && file[2] == 'F') Read(file, side, side, () => false, out f, out times, most);
            if (f == null || f.Count == 0) { using (var s = new MemoryStream(file)) f = new List<BitmapSource> { Whole(BitmapDecoder.Create(s, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0], side) }; times = new List<int> { 100 }; }
            foreach (var b in f) { var px = new byte[side * side * 4]; b.CopyPixels(px, side * 4, 0); list.Add(px); }
        }
        static BitmapSource Whole(BitmapSource b, int side)
        {
            double s = (double)side / Math.Max(b.PixelWidth, b.PixelHeight);
            var c = new FormatConvertedBitmap(new TransformedBitmap(new FormatConvertedBitmap(b, PixelFormats.Pbgra32, null, 0), new ScaleTransform(s, s)), PixelFormats.Bgra32, null, 0);
            int w = Math.Min(side, c.PixelWidth), h = Math.Min(side, c.PixelHeight); var px = new byte[side * side * 4];
            c.CopyPixels(new Int32Rect(0, 0, w, h), px, side * 4, ((side - h) / 2 * side + (side - w) / 2) * 4);
            var o = BitmapSource.Create(side, side, 96, 96, PixelFormats.Bgra32, null, px, side * 4); o.Freeze(); return o;
        }

        static int Num(BitmapMetadata m, string q, int def) { try { var v = m == null ? null : m.GetQuery(q); return v == null ? def : Convert.ToInt32(v); } catch { return def; } }

        static void Read(byte[] file, int w, int h, Func<bool> stop, out List<BitmapSource> list, out List<int> times, int whole = 0)
        {
            list = new List<BitmapSource>(); times = new List<int>();
            using (var fs = new MemoryStream(file))
            {
                var d = new GifBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                int n = d.Frames.Count; if (n < 2 || n > MaxCount) return;
                int W = Num(d.Metadata, "/logscrdesc/Width", d.Frames[0].PixelWidth), H = Num(d.Metadata, "/logscrdesc/Height", d.Frames[0].PixelHeight);
                if (W < 1 || H < 1 || W > MaxSide || H > MaxSide) return;
                // too many frames: show every second, third... one for longer, so the speed stays the same
                int step = whole > 0 ? 1 : (n + MaxFrames - 1) / MaxFrames, sum = 0, all0 = 0;
                var screen = new byte[W * H * 4]; byte[] keep = null;
                double scale = Math.Max((double)w / W, (double)h / H); int cw = Math.Min(W, (int)Math.Round(w / scale)), ch = Math.Min(H, (int)Math.Round(h / scale)); // the middle part that fits
                for (int i = 0; i < n; i++)
                {
                    if (stop()) return; if (whole > 0 && all0 >= whole) break;
                    var f = d.Frames[i]; var m = f.Metadata as BitmapMetadata;
                    int x0 = Num(m, "/imgdesc/Left", 0), y0 = Num(m, "/imgdesc/Top", 0), disposal = Num(m, "/grctlext/Disposal", 0), ms = Num(m, "/grctlext/Delay", 10) * 10;
                    if (ms < 20) ms = 100; // what browsers do too
                    var c = new FormatConvertedBitmap(f, PixelFormats.Bgra32, null, 0); int fw = c.PixelWidth, fh = c.PixelHeight;
                    if (disposal == 3) keep = (byte[])screen.Clone();
                    var px = new byte[fw * fh * 4]; c.CopyPixels(px, fw * 4, 0);
                    // GIF frames only hold what changed, so they are laid on top of the one before
                    for (int y = 0; y < fh; y++)
                    {
                        int ty = y + y0; if (ty < 0 || ty >= H) continue;
                        for (int x = 0; x < fw; x++) { int tx = x + x0, s = (y * fw + x) * 4; if (tx < 0 || tx >= W || px[s + 3] < 128) continue; int t = (ty * W + tx) * 4; screen[t] = px[s]; screen[t + 1] = px[s + 1]; screen[t + 2] = px[s + 2]; screen[t + 3] = 255; }
                    }
                    if (i % step == 0)
                    {
                        if (list.Count > 0) times[times.Count - 1] = sum; sum = 0;
                        var all = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, screen, W * 4);
                        if (whole > 0) { list.Add(Whole(all, w)); times.Add(ms); goto next; }
                        var part = new CroppedBitmap(all, new Int32Rect((W - cw) / 2, (H - ch) / 2, cw, ch));
                        var small = new TransformedBitmap(part, new ScaleTransform((double)w / cw, (double)h / ch));
                        var bgr = new FormatConvertedBitmap(small, PixelFormats.Bgr24, null, 0); // no see-through needed: a quarter less RAM
                        int stride = (bgr.PixelWidth * 3 + 3) & ~3; var o = new byte[stride * bgr.PixelHeight]; bgr.CopyPixels(o, stride, 0);
                        var done = BitmapSource.Create(bgr.PixelWidth, bgr.PixelHeight, 96, 96, PixelFormats.Bgr24, null, o, stride); done.Freeze();
                        list.Add(done); times.Add(ms);
                    }
                    next: sum += ms; all0 += ms;
                    if (disposal == 2) for (int y = Math.Max(0, y0); y < Math.Min(H, y0 + fh); y++) Array.Clear(screen, (y * W + Math.Max(0, x0)) * 4, Math.Max(0, Math.Min(W, x0 + fw) - Math.Max(0, x0)) * 4);
                    else if (disposal == 3 && keep != null) { screen = keep; keep = null; }
                }
                if (times.Count > 0) times[times.Count - 1] = Math.Max(20, sum);
            }
        }
    }
}
