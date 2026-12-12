// Quillion - lyrics overlay: the words of the song that is playing, line by line, on top of your game.
// The lyrics come from LRCLIB (lrclib.net, a free and open database). They are only looked up while the overlay is on,
// only the artist, song, album and length are sent, and nothing is stored.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Pulse
{
    struct LyricLine { public double At; public string Text; }

    static class Lyrics
    {
        public static List<LyricLine> Parse(string lrc)
        {
            var list = new List<LyricLine>();
            foreach (var raw in (lrc ?? "").Split('\n'))
            {
                var times = Regex.Matches(raw, @"\[(\d+):(\d+(?:\.\d+)?)\]");
                if (times.Count == 0) continue;
                string text = Regex.Replace(raw, @"\[[^\]]*\]|<\d+:[\d.]+>", "").Trim();
                foreach (Match m in times)
                    list.Add(new LyricLine { At = int.Parse(m.Groups[1].Value) * 60 + double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), Text = text.Length == 0 ? "♪" : text });
            }
            return list.OrderBy(l => l.At).ToList();
        }

        static string Field(string json, string name)
        {
            var m = Regex.Match(json, "\"" + name + "\":\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? Regex.Unescape(m.Groups[1].Value) : "";
        }

        static string Norm(string s) { return new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }

        static string Get(WebClient wc, string url)
        {
            for (int i = 0; ; i++)
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "Quillion (https://github.com/rhenoboy/quillion)";
                try { return wc.DownloadString(url); }
                catch (WebException) { if (i == 2) throw; Thread.Sleep(1500 * (i + 1)); } // busy or a hiccup: try again in a moment
            }
        }

        /// Null when there are no timed lyrics for this song. Throws when the internet or LRCLIB does not answer.
        public static List<LyricLine> Find(string title, string artist, string album, double seconds)
        {
            string test = Environment.GetEnvironmentVariable("QUILLION_LRC");
            if (test != null) return Parse(File.ReadAllText(test, Encoding.UTF8));
            string first = artist.Split(new[] { ",", "&", " feat", " ft" }, StringSplitOptions.RemoveEmptyEntries).Select(a => a.Trim()).FirstOrDefault() ?? "";
            string plain = Regex.Replace(title, @"\s*[\(\[].*?[\)\]]|\s+-\s.*$", "").Trim();
            if (plain.Length == 0) plain = title;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var wc = new WebClient { Encoding = Encoding.UTF8 })
            {
                // slowed and sped-up versions have the same words: the times are stretched to the length of this version
                bool tempo = Regex.IsMatch(title, @"slowed|sped|speed|nightcore|daycore|\d(\.\d+)?x", RegexOptions.IgnoreCase);
                foreach (var url in new[] { "track_name=" + Uri.EscapeDataString(plain) + "&artist_name=" + Uri.EscapeDataString(first), "q=" + Uri.EscapeDataString(plain + " " + first) })
                {
                    string json = Get(wc, "https://lrclib.net/api/search?" + url);
                    string best = null, other = null; double off = 4, otherLen = 0, otherOff = 1e9; // the same recording: at most 4 seconds longer or shorter
                    foreach (var item in Regex.Split(json, "(?<=\\}),(?=\\{\"id\")"))
                    {
                        string lrc = Field(item, "syncedLyrics"), by = Norm(Field(item, "artistName")), name = Norm(Field(item, "trackName"));
                        var d = Regex.Match(item, "\"duration\":([\\d.]+)");
                        if (lrc.Length == 0 || !d.Success) continue;
                        if (!(by.Contains(Norm(first)) || Norm(artist).Contains(by) && by.Length > 2) || !(name.Contains(Norm(plain)) || Norm(plain).Contains(name) && name.Length > 2)) continue; // never another song
                        double len = double.Parse(d.Groups[1].Value, CultureInfo.InvariantCulture), diff = seconds <= 0 ? 0 : Math.Abs(len - seconds);
                        if (diff < off) { off = diff; best = lrc; }
                        else if (tempo && len > 30 && seconds / len > 0.6 && seconds / len < 1.7 && diff < otherOff) { other = lrc; otherLen = len; otherOff = diff; }
                    }
                    var l = Parse(best ?? other);
                    if (l.Count < 3) continue;
                    if (best == null) { double f = seconds / otherLen; l = l.Select(x => new LyricLine { At = x.At * f, Text = x.Text }).ToList(); }
                    return l;
                }
            }
            return null;
        }
    }

    /// Three lines at the top, middle or bottom of the screen you play on. Clicks go straight to the game.
    class LyricsWindow : Window
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [StructLayout(LayoutKind.Sequential)] struct R { public int l, t, r, b; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
        [StructLayout(LayoutKind.Sequential)] struct MonInfo { public int size, l, t, r, b, wl, wt, wr, wb, flags; }
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MonInfo mi);

        readonly TextBlock prev = Line(0.5), now = Line(1), next = Line(0.5);
        readonly TranslateTransform slide = new TranslateTransform();
        readonly Border box;
        readonly DispatcherTimer keep;
        public string Spot = "bottom";
        public double X = 0.5, Y = 0.8; // own spot: the middle of the text, as a part of the screen
        public bool Editing { get; private set; }
        public event Action Moved;
        public event Action<int> Wheel;
        double backNow;

        /// On: the text can be dragged with the mouse. Off: clicks go to the game again.
        public void Edit(bool on)
        {
            Editing = on;
            IsHitTestVisible = on; Cursor = on ? Cursors.SizeAll : null;
            IntPtr h = new WindowInteropHelper(this).Handle;
            if (h != IntPtr.Zero) { int s = GetWindowLong(h, -20); SetWindowLong(h, -20, on ? s & ~0x20 : s | 0x20); }
            box.BorderThickness = new Thickness(on ? 2 : 0); box.BorderBrush = Brushes.White;
            Paint();
        }

        void Paint()
        {
            // while dragging always a little visible, or the mouse would fall straight through
            box.Background = new SolidColorBrush(Color.FromArgb((byte)(Math.Max(backNow, Editing ? 0.35 : 0) * 255), 8, 8, 12));
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (!Editing) return;
            try { DragMove(); } catch { return; }
            IntPtr h = new WindowInteropHelper(this).Handle;
            R r; var mi = new MonInfo(); mi.size = Marshal.SizeOf(typeof(MonInfo));
            if (!GetWindowRect(h, out r) || !GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)) return;
            X = Math.Max(0, Math.Min(1, ((r.l + r.r) / 2.0 - mi.l) / (mi.r - mi.l)));
            Y = Math.Max(0, Math.Min(1, ((r.t + r.b) / 2.0 - mi.t) / (mi.b - mi.t)));
            Spot = "own";
            if (Moved != null) Moved();
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e) { if (Editing && Wheel != null) Wheel(e.Delta > 0 ? 2 : -2); }

        static TextBlock Line(double opacity)
        {
            return new TextBlock { Foreground = Brushes.White, Opacity = opacity, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontWeight = opacity == 1 ? FontWeights.Bold : FontWeights.SemiBold, MaxWidth = 900 };
        }

        public LyricsWindow()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Title = "Quillion lyrics";
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false; IsHitTestVisible = false;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
            var stack = new StackPanel { RenderTransform = slide };
            now.Margin = new Thickness(0, 2, 0, 2);
            stack.Children.Add(prev); stack.Children.Add(now); stack.Children.Add(next);
            box = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(22, 10, 22, 12), Child = stack, ClipToBounds = true };
            Content = box;
            SourceInitialized += (s, e) =>
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, -20, GetWindowLong(h, -20) | (Editing ? 0 : 0x20) | 0x80 | 0x08000000 | 0x80000); // click-through, like the FPS overlay
                Place();
            };
            SizeChanged += (s, e) => Place();
            keep = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
            keep.Tick += (s, e) => { Topmost = false; Topmost = true; Place(); };
            IsVisibleChanged += (s, e) => { if (IsVisible) keep.Start(); else keep.Stop(); };
            Closed += (s, e) => keep.Stop();
        }

        public void Look(double size, double back)
        {
            now.FontSize = size; prev.FontSize = next.FontSize = Math.Max(11, size * 0.62);
            prev.MaxWidth = now.MaxWidth = next.MaxWidth = Math.Max(600, size * 34);
            backNow = back; Paint();
            // see-through: a dark edge around the letters keeps them readable on bright games
            box.Child.Effect = back < 0.5 ? new DropShadowEffect { Color = Colors.Black, BlurRadius = 5, ShadowDepth = 0, Opacity = 1, RenderingBias = RenderingBias.Performance } : null;
        }

        public void SetLines(string a, string b, string c, bool animate)
        {
            prev.Text = a; now.Text = b; next.Text = c;
            prev.Visibility = a == null ? Visibility.Collapsed : Visibility.Visible; next.Visibility = c == null ? Visibility.Collapsed : Visibility.Visible;
            if (!animate) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(now.FontSize * 0.7, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
            now.BeginAnimation(OpacityProperty, new DoubleAnimation(0.4, 1, TimeSpan.FromMilliseconds(260)));
        }

        /// On the screen of the window you are using, in real pixels.
        void Place()
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            var src = PresentationSource.FromVisual(this);
            if (h == IntPtr.Zero || src == null || Editing && IsMouseCaptured) return;
            var mi = new MonInfo(); mi.size = Marshal.SizeOf(typeof(MonInfo));
            if (!GetMonitorInfo(MonitorFromWindow(Editing ? h : GetForegroundWindow(), 1), ref mi)) return;
            var m = src.CompositionTarget.TransformToDevice;
            int w = (int)(ActualWidth * m.M11), tall = (int)(ActualHeight * m.M22), full = mi.b - mi.t;
            int y = Spot == "top" ? mi.t + full / 14 : Spot == "middle" ? mi.t + (int)(full * 0.62) : mi.b - tall - full / 9;
            int x = mi.l + (mi.r - mi.l - w) / 2;
            if (Spot == "own")
            {
                // the middle stays put when a line is longer or shorter, and the text never leaves the screen
                x = Math.Max(mi.l, Math.Min(mi.r - w, mi.l + (int)(X * (mi.r - mi.l)) - w / 2));
                y = Math.Max(mi.t, Math.Min(mi.b - tall, mi.t + (int)(Y * full) - tall / 2));
            }
            SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x0001 | 0x0004 | 0x0010);
        }
    }

    public partial class PulseApp
    {
        LyricsWindow lyricsWin;
        List<LyricLine> lyrics;
        string lyricsKey = "", lyricsNote = "Turn it on and play a song.";
        int lyricsAt = -2, lyricsNr;
        DispatcherTimer lyricsTimer;
        readonly Dictionary<string, List<LyricLine>> lyricsCache = new Dictionary<string, List<LyricLine>>(); // this session only
        DispatcherTimer lyricsNoteTimer;
        DateTime lyricsSync = DateTime.MinValue;
        bool lyricsSyncPlaying;
        double musicPosBase; DateTime musicPosTime = DateTime.MinValue; // the exact song time, see MusicReadSession

        bool LyricsOn { get { return S("lyrics", "0") == "1"; } }

        void WireLyrics()
        {
            InitToggle("LyricsToggle", "lyrics", false, LyricsChanged);
            InitSlider("LyricsSize", "LyricsSizeVal", "lyricsSize", 26, "", LyricsLook);
            InitSlider("LyricsBack", "LyricsBackVal", "lyricsBack", 25, "%", LyricsLook);
            InitSlider("LyricsShift", "LyricsShiftVal", "lyricsTiming", 0, "", () => { E<TextBlock>("LyricsShiftVal").Text = LyricsShiftText(); lyricsAt = -2; });
            E<TextBlock>("LyricsShiftVal").Text = LyricsShiftText();
            foreach (var p in new[] { "top", "middle", "bottom" })
            {
                string spot = p;
                E<Button>("Lyrics_" + p).Click += (s, e) => { if (lyricsWin != null && lyricsWin.Editing) LyricsEdit(false); Settings.Set("lyricsSpot", spot); LyricsLook(); LyricsSpots(); };
            }
            E<Button>("Lyrics_own").Click += (s, e) => LyricsEdit(!(lyricsWin != null && lyricsWin.Editing));
            E<Button>("BtnLyricsTiming").Click += (s, e) => { E<Slider>("LyricsShift").Value = 0; Settings.Save(); };
            LyricsSpots(); LyricsUi();
        }

        LyricsWindow NewLyricsWindow()
        {
            var w = new LyricsWindow { Spot = S("lyricsSpot", "bottom"), X = SD("lyricsX", 500) / 1000, Y = SD("lyricsY", 800) / 1000 };
            w.Look(SD("lyricsSize", 26), SD("lyricsBack", 25) / 100.0);
            w.Moved += () =>
            {
                Settings.Set("lyricsX", ((int)(w.X * 1000)).ToString(Inv)); Settings.Set("lyricsY", ((int)(w.Y * 1000)).ToString(Inv)); Settings.Set("lyricsSpot", "own");
                LyricsSpots();
            };
            w.Wheel += d => { E<Slider>("LyricsSize").Value += d; Settings.Save(); };
            return w;
        }

        /// "Drag it yourself": the text (or an example) can be dragged until you press Done.
        void LyricsEdit(bool on)
        {
            if (on)
            {
                if (lyricsWin == null)
                {
                    lyricsWin = NewLyricsWindow();
                    lyricsWin.SetLines("This is the line before", "Drag me where you want me", "Turn your mouse wheel for the size", false);
                }
                lyricsWin.Show(); lyricsWin.Edit(true);
            }
            else if (lyricsWin != null)
            {
                lyricsWin.Edit(false); lyricsAt = -2;
                if (lyrics == null || !LyricsOn || !musicPlaying) LyricsHide();
            }
            LyricsSpots();
        }

        string LyricsShiftText() { double v = SD("lyricsTiming", 0) / 10; return v == 0 ? "on time" : Math.Abs(v).ToString("0.0", Inv) + " s " + (v > 0 ? "earlier" : "later"); }

        void LyricsSpots()
        {
            foreach (var p in new[] { "top", "middle", "bottom", "own" })
                E<Button>("Lyrics_" + p).Style = (Style)win.FindResource(S("lyricsSpot", "bottom") == p ? "Primary" : "Ghost");
            E<Button>("Lyrics_own").Content = lyricsWin != null && lyricsWin.Editing ? "✓ Done" : "Drag it yourself";
        }

        void LyricsHotkey()
        {
            Settings.Set("lyrics", LyricsOn ? "0" : "1");
            E<ToggleButton>("LyricsToggle").IsChecked = LyricsOn;
            LyricsChanged();
            Log(LyricsOn ? "Lyrics overlay on (Ctrl+Shift+L to hide)." : "Lyrics overlay off.", "ok");
        }

        void LyricsChanged()
        {
            lyricsKey = ""; lyricsNr++; lyrics = null; lyricsNote = "Turn it on and play a song.";
            if (!LyricsOn) LyricsHide();
            LyricsTick(); LyricsUi();
        }

        void LyricsUi() { E<TextBlock>("LyricsState").Text = lyricsNote; E<TextBlock>("LyricsTitle").Text = LyricsOn ? "Lyrics are on" : "Lyrics are off"; }

        void LyricsLook()
        {
            if (lyricsWin == null) return;
            lyricsWin.Spot = S("lyricsSpot", "bottom");
            lyricsWin.Look(SD("lyricsSize", 26), SD("lyricsBack", 25) / 100.0);
            lyricsAt = -2;
        }

        void LyricsHide()
        {
            if (lyricsTimer != null) lyricsTimer.Stop();
            if (lyricsWin != null && lyricsWin.Editing && win.IsVisible) return; // being dragged right now
            if (lyricsWin != null) { lyricsWin.Close(); lyricsWin = null; }
        }

        double SongTime()
        {
            if (musicSes == null) return musicTitleStartKnown ? MusicTitlePos() : -1;
            if (musicPosTime == DateTime.MinValue) return -1;
            return musicPosBase + (musicPlaying ? (DateTime.Now - musicPosTime).TotalSeconds : 0);
        }

        /// Called every second by the music timer: looks up the words when the song changes.
        void LyricsTick()
        {
            if (selfTest || !LyricsOn) return;
            bool playing = musicPlaying && musicTrackKey != "" && !string.IsNullOrEmpty(musicNowTitle);
            // running as another account: ask Spotify for the exact time again now and then, and right after play
            // or pause - you may have skipped through the song in Spotify itself
            if (musicSes == null && musicHelperOk && musicTitleSong != null && lyrics != null && playing &&
                (!lyricsSyncPlaying || (DateTime.Now - lyricsSync).TotalSeconds > 8)) { lyricsSync = DateTime.Now; MusicAsk("time", 0); }
            lyricsSyncPlaying = playing;
            if (!playing) { if (lyricsWin != null && lyricsWin.IsVisible) LyricsHide(); return; }
            if (musicTrackKey != lyricsKey)
            {
                double len = musicSes != null ? musicLen : musicTitleLen;
                if (len <= 0 && (musicSes != null || (DateTime.Now - musicTitleStart).TotalSeconds < 4)) return; // the length arrives in a moment
                string key = lyricsKey = musicTrackKey, title = musicNowTitle, artist = musicNowArtist ?? "";
                int nr = ++lyricsNr;
                lyrics = null; LyricsHide(); lyricsSync = DateTime.Now.AddSeconds(-6); // check the time again 2 seconds into the song
                if (string.Equals(artist, "Spotify", StringComparison.OrdinalIgnoreCase)) { lyricsNote = "Waiting for the next song."; LyricsUi(); return; }
                List<LyricLine> known;
                if (lyricsCache.TryGetValue(key, out known)) { LyricsFound(known, false, title); return; }
                lyricsNote = "Looking for the lyrics of " + title + "..."; LyricsUi();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    List<LyricLine> found = null; bool failed = false;
                    try { found = Lyrics.Find(title, artist, "", len); } catch { failed = true; }
                    win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (nr != lyricsNr || key != musicTrackKey) return;
                        if (!failed) { if (lyricsCache.Count > 40) lyricsCache.Clear(); lyricsCache[key] = found; }
                        LyricsFound(found, failed, title);
                    }));
                });
                return;
            }
            if (lyrics == null || (lyricsTimer != null && lyricsTimer.IsEnabled)) return;
            lyricsAt = -2;
            if (lyricsTimer == null)
            {
                lyricsTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(80) };
                lyricsTimer.Tick += (s, e) => LyricsStep();
            }
            lyricsTimer.Start(); LyricsStep();
        }

        void LyricsFound(List<LyricLine> found, bool failed, string title)
        {
            lyrics = found;
            lyricsNote = found != null ? "Showing the lyrics of " + title + "." : failed ? "LRCLIB did not answer - the next song tries again." : "No timed lyrics found for " + title + ".";
            LyricsUi();
            if (found != null) { LyricsTick(); return; }
            // say it on the screen for a moment too, so you know why nothing shows up
            if (lyricsWin == null) lyricsWin = NewLyricsWindow();
            if (!lyricsWin.Editing) lyricsWin.SetLines(null, failed ? "Lyrics: no connection" : "No lyrics for this song", null, false);
            lyricsWin.Show();
            if (lyricsNoteTimer == null)
            {
                lyricsNoteTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                lyricsNoteTimer.Tick += (s, e) => { lyricsNoteTimer.Stop(); if (lyrics == null) LyricsHide(); };
            }
            lyricsNoteTimer.Stop(); lyricsNoteTimer.Start();
        }

        void LyricsStep()
        {
            if (lyrics == null || !musicPlaying || musicTrackKey != lyricsKey) { LyricsHide(); return; }
            double t = SongTime();
            if (t < 0) return; // Quillion opened halfway the song and does not know the time yet
            t += SD("lyricsTiming", 0) / 10 + 0.6; // just before it is sung, so you can read along
            int i = -1;
            while (i + 1 < lyrics.Count && lyrics[i + 1].At <= t) i++;
            if (i == lyricsAt) return;
            bool first = lyricsAt == -2; lyricsAt = i;
            if (lyricsWin == null) lyricsWin = NewLyricsWindow();
            lyricsWin.SetLines(i > 0 ? lyrics[i - 1].Text : " ", i >= 0 ? lyrics[i].Text : "♪", i + 1 < lyrics.Count ? lyrics[i + 1].Text : " ", !first && S("anim", "1") == "1");
            if (!lyricsWin.IsVisible) lyricsWin.Show();
        }
    }
}
