// Quillion - the stickers of the chat.
// Bolt: our own lightning bolt (modelled in stickers/stickers.html, made by stickers/make.mjs). A sticker is a normal message with
//   only its name, like :q-gg: - no picture is ever sent. An older Quillion shows the name. The colours are in stickers.jpg and
//   what is see-through is in stickers.png (stickers/make.mjs tells why).
// Your own: a GIF or picture is made again here, at most 30 pictures of 160 pixels next to each other in one JPEG, with below them
//   what is see-through (the same as in the phone app, android/assets/chat.js). So the file itself never goes to anyone, and who
//   gets it only ever opens a plain JPEG. The message only has its number, like :c-Ab12...: and only friends can ask for it.
// The pictures are only in memory while you look at a chat, and they rest after a few seconds.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Pulse
{
    static class Stickers
    {
        public static readonly string[] Names = { "gg", "hi", "lol", "hype", "love", "sad", "rage", "gn", "cool", "lag", "ready", "brb" }; // the rows of the pictures
        const int Size = 128, Count = 20, Side = 160, Most = 30, Biggest = 690000; // Bolt, and own ones
        class Film { public ImageBrush B; public int N, Ms; }
        static readonly Dictionary<string, Film> films = new Dictionary<string, Film>(); // "gg", or the number of an own one
        static DispatcherTimer timer; static readonly Stopwatch clock = new Stopwatch();

        /// The name of the sticker when the whole message is one, otherwise null.
        public static string Of(string text) { var m = Regex.Match(text ?? "", "^:q-([a-z]{2,8}):$"); return m.Success && Names.Contains(m.Groups[1].Value) ? m.Groups[1].Value : null; }
        /// The number of an own sticker, or null.
        public static string Own(string text) { var m = Regex.Match(text ?? "", "^:c-([A-Za-z0-9_-]{16}):$"); return m.Success ? m.Groups[1].Value : null; }
        public static bool Is(string text) { return Of(text) != null || Own(text) != null; }
        /// What a list or a notification says.
        public static string Plain(string text) { string n = Of(text); return n != null ? "Sticker: " + n : Own(text) != null ? "Sticker" : text; }

        static Film Make(byte[] px, int w, int h, int n, int ms)
        {
            var row = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4); row.Freeze();
            return new Film { N = n, Ms = ms, B = new ImageBrush(row) { ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Viewbox = new Rect(0, 0, 1.0 / n, 1) } };
        }
        /// Colours and see-through together, the way WPF wants it.
        static byte[] Join(byte[] px, Func<int, int> see) { for (int n = 0, o = 0; o < px.Length; n++, o += 4) { int v = see(n); if (v < 10) v = 0; else if (v > 245) v = 255; px[o] = (byte)(px[o] * v / 255); px[o + 1] = (byte)(px[o + 1] * v / 255); px[o + 2] = (byte)(px[o + 2] * v / 255); px[o + 3] = (byte)v; } return px; }

        static void Load()
        {
            if (films.ContainsKey(Names[0])) return;
            var a = Assembly.GetExecutingAssembly();
            using (var s1 = a.GetManifestResourceStream("stickers.jpg")) using (var s2 = a.GetManifestResourceStream("stickers.png"))
            {
                var all = new FormatConvertedBitmap(BitmapFrame.Create(s1, BitmapCreateOptions.None, BitmapCacheOption.OnLoad), PixelFormats.Bgr32, null, 0);
                var mask = new FormatConvertedBitmap(BitmapFrame.Create(s2, BitmapCreateOptions.None, BitmapCacheOption.OnLoad), PixelFormats.Gray8, null, 0);
                int w = Size * Count; var px = new byte[w * 4 * Size]; var see = new byte[w * Size];
                for (int i = 0; i < Names.Length; i++)
                {
                    all.CopyPixels(new Int32Rect(0, i * Size, w, Size), px, w * 4, 0); mask.CopyPixels(new Int32Rect(0, i * Size, w, Size), see, w, 0);
                    films[Names[i]] = Make(Join(px, n => see[n]), w, Size, Count, 60);
                }
            }
        }

        static Rectangle Box(double size, string say)
        {
            var r = new Rectangle { Width = size, Height = size, Fill = Brushes.Transparent };
            RenderOptions.SetBitmapScalingMode(r, BitmapScalingMode.HighQuality); AutomationProperties.SetName(r, say);
            return r;
        }
        public static FrameworkElement Draw(string name, double size) { Load(); var r = Box(size, "Sticker: " + name); r.Fill = films[name].B; return r; }
        /// An own sticker that is not here yet stays empty until Show.
        public static Rectangle DrawOwn(string id, double size) { var r = Box(size, "Sticker"); Film f; if (films.TryGetValue(id, out f)) r.Fill = f.B; return r; }
        public static bool Has(string id) { return films.ContainsKey(id); }
        public static void Show(Rectangle r, string id) { Film f; if (films.TryGetValue(id, out f)) r.Fill = f.B; }

        /// Reads what the server gave. false = this is not a sticker.
        public static bool Keep(string id, string data, int n, int ms)
        {
            try
            {
                if (n < 1 || n > Most || ms < 20 || ms > 1000 || !data.StartsWith("/9j/", StringComparison.Ordinal)) return false;
                BitmapSource all; using (var s = new MemoryStream(Convert.FromBase64String(data))) all = new JpegBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
                int w = Side * n; if (all.PixelWidth != w || all.PixelHeight != Side * 2) return false;
                all = new FormatConvertedBitmap(all, PixelFormats.Bgr32, null, 0);
                var px = new byte[w * 4 * Side]; var see = new byte[w * 4 * Side]; all.CopyPixels(new Int32Rect(0, 0, w, Side), px, w * 4, 0); all.CopyPixels(new Int32Rect(0, Side, w, Side), see, w * 4, 0);
                films[id] = Make(Join(px, i => see[i * 4 + 1]), w, Side, n, ms); return true;
            }
            catch (Exception) { return false; }
        }

        // ------------------------------------------------------------ making one of a file
        /// Runs on its own thread. done is called on the window's thread: what goes to the server, or why it did not work.
        public static void Pack(string file, Dispatcher ui, Action<Dictionary<string, object>, string> done)
        {
            var t = new Thread(() =>
            {
                Dictionary<string, object> v = null; string why = null;
                try { v = Pack(file, out why); } catch (Exception) { why = "This is not a picture that Quillion can read."; }
                ui.BeginInvoke(new Action(() => done(v, why)));
                Dispatcher.CurrentDispatcher.InvokeShutdown(); // pictures made here leave nothing behind
            }) { IsBackground = true, Name = "Sticker", Priority = ThreadPriority.BelowNormal };
            t.Start();
        }

        static Dictionary<string, object> Pack(string file, out string why)
        {
            why = null; if (new FileInfo(file).Length > 25000000) { why = "This file is too big. Pick one under 25 MB."; return null; }
            List<byte[]> f; List<int> times; GifPlayer.Pictures(File.ReadAllBytes(file), Side, 3600, out f, out times);
            int total = times.Sum(), n = Math.Min(Most, f.Count), ms = Math.Max(20, Math.Min(1000, (int)Math.Round(total / (double)n))), w = Side * n, line = w * 4;
            var o = new byte[line * Side * 2]; byte[] ink = { 0x16, 0x10, 0x0B }; // behind the see-through parts, so the edges stay clean
            for (int i = 0; i < n; i++)
            {
                double at = (i + 0.5) * total / n; int k = 0; while (k < f.Count - 1 && (at -= times[k]) >= 0) k++;
                var p = f[k];
                for (int y = 0; y < Side; y++) for (int x = 0; x < Side; x++)
                {
                    int s = (y * Side + x) * 4, d = y * line + (i * Side + x) * 4, m = d + line * Side, a = p[s + 3];
                    for (int c = 0; c < 3; c++) { o[d + c] = (byte)((p[s + c] * a + ink[c] * (255 - a)) / 255); o[m + c] = (byte)a; }
                }
            }
            var all = BitmapSource.Create(w, Side * 2, 96, 96, PixelFormats.Bgr32, null, o, line);
            foreach (int q in new[] { 86, 74, 60, 45 })
            {
                var enc = new JpegBitmapEncoder { QualityLevel = q }; enc.Frames.Add(BitmapFrame.Create(all));
                using (var m = new MemoryStream()) { enc.Save(m); if (m.Length * 4 / 3 < Biggest - 10) return J.New("data", Convert.ToBase64String(m.ToArray()), "count", n, "ms", ms); }
            }
            why = "This GIF is too big. Try a shorter one."; return null;
        }

        // ------------------------------------------------------------ moving
        /// Moves all stickers for a few seconds. Then they rest, so an open chat costs nothing.
        public static void Play()
        {
            if (films.Count == 0) return;
            clock.Restart();
            if (timer == null) { timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(40) }; timer.Tick += (s, e) => Step(); }
            timer.Start();
        }
        static void Step()
        {
            long t = clock.ElapsedMilliseconds; bool rest = t > 7200; if (rest) timer.Stop();
            foreach (var f in films.Values) { if (f.N < 2) continue; var v = new Rect((rest ? 0 : t / f.Ms % f.N) / (double)f.N, 0, 1.0 / f.N, 1); if (f.B.Viewbox != v) f.B.Viewbox = v; }
        }
        public static bool Playing { get { return timer != null && timer.IsEnabled; } }
        public static bool Loaded { get { return films.Count > 0; } }
        public static void Drop(string id) { films.Remove(id); }

        /// The chat page was closed.
        public static void Forget() { if (timer != null) timer.Stop(); films.Clear(); }
    }

    public partial class PulseApp
    {
        StackPanel chatPick; // all stickers, above the place where you type
        readonly Dictionary<string, List<Action<bool>>> stickerWait = new Dictionary<string, List<Action<bool>>>();

        /// Gets an own sticker of you or a friend, once. then(false) = it is gone.
        void StickerGet(string id, Action<bool> then)
        {
            if (Stickers.Has(id)) { then(true); return; }
            List<Action<bool>> l; if (stickerWait.TryGetValue(id, out l)) { l.Add(then); return; }
            if (chat == null || !chat.Open) return; // it comes when the line is back and the talk is drawn again
            stickerWait[id] = new List<Action<bool>> { then };
            chat.Ask("sticker", J.New("id", id), d =>
            {
                var all = stickerWait.ContainsKey(id) ? stickerWait[id] : new List<Action<bool>>(); stickerWait.Remove(id);
                if (J.Yes(d, "lost")) return;
                bool ok = J.Yes(d, "ok") && chatPick != null && Stickers.Keep(id, J.Str(d, "data"), (int)J.Num(d, "n"), (int)J.Num(d, "ms"));
                foreach (var a in all) a(ok);
                if (ok && Motion) Stickers.Play();
            });
        }

        /// A sticker in a conversation.
        FrameworkElement StickerIn(string text)
        {
            string name = Stickers.Of(text), id = Stickers.Own(text);
            if (name != null) return Stickers.Draw(name, 128);
            var g = new Grid { Width = 128, Height = 128 }; var r = Stickers.DrawOwn(id, 128); g.Children.Add(r);
            if (!Stickers.Has(id)) StickerGet(id, ok => { if (ok) { Stickers.Show(r, id); return; } g.Children.Clear(); g.Height = 24; var t = TeamText("Sticker is gone", "Small"); Themed(t, TextBlock.ForegroundProperty, "Muted"); g.Children.Add(t); });
            return g;
        }

        /// The button under the message box. One click on a sticker sends it.
        Button ChatStickerButton(Panel above)
        {
            var pick = chatPick = new StackPanel { Margin = new Thickness(0, 8, 0, 4), Visibility = Visibility.Collapsed };
            above.Children.Add(pick);
            var b = TeamButton("Stickers", "Quiet", x =>
            {
                bool open = pick.Visibility != Visibility.Visible; pick.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                if (open) StickerPick(pick, false, "");
            });
            b.HorizontalAlignment = HorizontalAlignment.Left;
            return b;
        }

        void StickerPick(StackPanel pick, bool remove, string say)
        {
            pick.Children.Clear();
            Action<string> send = t => { pick.Visibility = Visibility.Collapsed; ChatSend(chatWith, t); if (chatInput != null) chatInput.Focus(); };
            Func<FrameworkElement, string, Action, Button> one = (pic, name, run) => { var s = new Button { Style = (Style)win.FindResource("Bare"), Content = pic, Margin = new Thickness(0, 0, 6, 6) }; AutomationProperties.SetName(s, name); s.Click += (o, e) => run(); return s; };
            if (!remove) { var bolt = new WrapPanel(); foreach (var n in Stickers.Names) { string name = n; var s = one(Stickers.Draw(n, 72), "Send sticker " + n, () => send(":q-" + name + ":")); s.ToolTip = n; bolt.Children.Add(s); } pick.Children.Add(bolt); }
            pick.Children.Add(TeamText(remove ? "Click the one you want to remove" : "Your own", "Small", 4));
            var mine = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; pick.Children.Add(mine);
            var note = TeamText(say, "Small"); AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(TeamButton("Add a GIF or picture", "Ghost", b => StickerAdd(pick, note)));
            var r2 = TeamButton(remove ? "Done" : "Remove", "Quiet", b => StickerPick(pick, !remove, "")); r2.Margin = new Thickness(16, 0, 0, 0); row.Children.Add(r2); pick.Children.Add(row); pick.Children.Add(note);
            var rule = TeamText("Use only what you made or may use. Your friends can see and report it.", "Small", 4); Themed(rule, TextBlock.ForegroundProperty, "Muted"); pick.Children.Add(rule);
            if (Motion) Stickers.Play();
            if (chat != null) chat.Ask("stickers", null, d =>
            {
                if (chatPick != pick) return; if (!J.Yes(d, "ok")) { note.Text = J.Str(d, "error"); return; }
                foreach (var x in J.Words(d, "list"))
                {
                    string id = x; var pic = Stickers.DrawOwn(id, 72); StickerGet(id, ok => { if (ok) Stickers.Show(pic, id); });
                    mine.Children.Add(one(pic, remove ? "Remove this sticker" : "Send your sticker", () => { if (!remove) { send(":c-" + id + ":"); return; } chat.Ask("sticker-del", J.New("id", id), a => { Stickers.Drop(id); if (chatPick == pick) StickerPick(pick, true, J.Str(a, "error")); }); }));
                }
                if (mine.Children.Count == 0) mine.Children.Add(TeamText("None yet", "Small"));
            });
        }

        void StickerAdd(StackPanel pick, TextBlock note)
        {
            string file = Environment.GetEnvironmentVariable("QUILLION_STICKERFILE"); // tests can't use the Windows file window
            if (file == null)
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Choose a GIF or picture", Filter = "Pictures|*.gif;*.png;*.jpg;*.jpeg;*.bmp;*.webp|All files|*.*" };
                StartIn(dlg, "Pictures");
                if (dlg.ShowDialog(win) != true) return;
                file = dlg.FileName;
            }
            note.Text = "Making your sticker...";
            Stickers.Pack(file, win.Dispatcher, (v, why) =>
            {
                if (chatPick != pick) return; if (v == null || chat == null) { note.Text = why ?? ""; return; }
                chat.Ask("sticker-add", v, d => { if (chatPick == pick) { if (J.Yes(d, "ok")) StickerPick(pick, false, ""); else note.Text = J.Str(d, "error"); } });
            });
        }
    }
}
