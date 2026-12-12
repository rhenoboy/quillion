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
using System.Windows.Media.Animation;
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
                foreach (var t in new[] { title, plain }.Distinct())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = "Quillion (https://github.com/rhenoboy/quillion)";
                    string json = wc.DownloadString("https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(t) + "&artist_name=" + Uri.EscapeDataString(first));
                    string best = null; double off = 4; // the same recording: at most 4 seconds longer or shorter
                    foreach (var item in Regex.Split(json, "(?<=\\}),(?=\\{\"id\")"))
                    {
                        string lrc = Field(item, "syncedLyrics");
                        var d = Regex.Match(item, "\"duration\":([\\d.]+)");
                        if (lrc.Length == 0 || !d.Success) continue;
                        double diff = seconds <= 0 ? 0 : Math.Abs(double.Parse(d.Groups[1].Value, CultureInfo.InvariantCulture) - seconds);
                        if (diff < off) { off = diff; best = lrc; }
                    }
                    if (best != null) { var l = Parse(best); if (l.Count > 2) return l; }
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
        [StructLayout(LayoutKind.Sequential)] struct MonInfo { public int size, l, t, r, b, wl, wt, wr, wb, flags; }
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MonInfo mi);

        readonly TextBlock prev = Line(0.5), now = Line(1), next = Line(0.5);
        readonly TranslateTransform slide = new TranslateTransform();
        readonly Border box;
        readonly DispatcherTimer keep;
        public string Spot = "bottom";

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
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20 | 0x80 | 0x08000000 | 0x80000); // click-through, like the FPS overlay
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
            box.Background = new SolidColorBrush(Color.FromArgb((byte)(back * 255), 8, 8, 12));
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
            if (h == IntPtr.Zero || src == null) return;
            var mi = new MonInfo(); mi.size = Marshal.SizeOf(typeof(MonInfo));
            if (!GetMonitorInfo(MonitorFromWindow(GetForegroundWindow(), 1), ref mi)) return;
            var m = src.CompositionTarget.TransformToDevice;
            int w = (int)(ActualWidth * m.M11), tall = (int)(ActualHeight * m.M22), full = mi.b - mi.t;
            int y = Spot == "top" ? mi.t + full / 14 : Spot == "middle" ? mi.t + (int)(full * 0.62) : mi.b - tall - full / 9;
            SetWindowPos(h, IntPtr.Zero, mi.l + (mi.r - mi.l - w) / 2, y, 0, 0, 0x0001 | 0x0004 | 0x0010);
        }
    }

    public partial class PulseApp
    {
        LyricsWindow lyricsWin;
        List<LyricLine> lyrics;
        string lyricsKey = "", lyricsNote = "Turn it on and play a song.";
        int lyricsAt = -2, lyricsNr;
        DispatcherTimer lyricsTimer;
        double musicPosBase; DateTime musicPosTime = DateTime.MinValue; // the exact song time, see MusicReadSession

        bool LyricsOn { get { return S("lyrics", "0") == "1"; } }

        void WireLyrics()
        {
            InitToggle("LyricsToggle", "lyrics", false, LyricsChanged);
            InitSlider("LyricsSize", "LyricsSizeVal", "lyricsSize", 26, "", LyricsLook);
            InitSlider("LyricsBack", "LyricsBackVal", "lyricsBack", 45, "%", LyricsLook);
            InitSlider("LyricsShift", "LyricsShiftVal", "lyricsShift", 0, "", () => { E<TextBlock>("LyricsShiftVal").Text = LyricsShiftText(); lyricsAt = -2; });
            E<TextBlock>("LyricsShiftVal").Text = LyricsShiftText();
            foreach (var p in new[] { "top", "middle", "bottom" })
            {
                string spot = p;
                E<Button>("Lyrics_" + p).Click += (s, e) => { Settings.Set("lyricsSpot", spot); LyricsLook(); LyricsSpots(); };
            }
            LyricsSpots(); LyricsUi();
        }

        string LyricsShiftText() { double v = SD("lyricsShift", 0) / 10; return (v > 0 ? "+" : "") + v.ToString("0.0", Inv) + " s"; }

        void LyricsSpots()
        {
            foreach (var p in new[] { "top", "middle", "bottom" })
                E<Button>("Lyrics_" + p).SetResourceReference(Control.BorderBrushProperty, S("lyricsSpot", "bottom") == p ? "Accent" : "Line");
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

        void LyricsUi() { E<TextBlock>("LyricsState").Text = lyricsNote; }

        void LyricsLook()
        {
            if (lyricsWin == null) return;
            lyricsWin.Spot = S("lyricsSpot", "bottom");
            lyricsWin.Look(SD("lyricsSize", 26), SD("lyricsBack", 45) / 100.0);
            lyricsAt = -2;
        }

        void LyricsHide()
        {
            if (lyricsTimer != null) lyricsTimer.Stop();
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
            if (!playing) { if (lyricsWin != null && lyricsWin.IsVisible) LyricsHide(); return; }
            if (musicTrackKey != lyricsKey)
            {
                double len = musicSes != null ? musicLen : musicTitleLen;
                if (len <= 0 && (musicSes != null || (DateTime.Now - musicTitleStart).TotalSeconds < 4)) return; // the length arrives in a moment
                string key = lyricsKey = musicTrackKey, title = musicNowTitle, artist = musicNowArtist ?? "";
                int nr = ++lyricsNr;
                lyrics = null; LyricsHide();
                if (string.Equals(artist, "Spotify", StringComparison.OrdinalIgnoreCase)) { lyricsNote = "Waiting for the next song."; LyricsUi(); return; }
                lyricsNote = "Looking for the lyrics of " + title + "..."; LyricsUi();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    List<LyricLine> found = null; bool failed = false;
                    try { found = Lyrics.Find(title, artist, "", len); } catch { failed = true; }
                    win.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (nr != lyricsNr || key != musicTrackKey) return;
                        lyrics = found;
                        lyricsNote = found != null ? "Showing the lyrics of " + title + "." : failed ? "LRCLIB did not answer - the next song tries again." : "No timed lyrics found for " + title + ".";
                        LyricsUi(); LyricsTick();
                    }));
                });
                return;
            }
            if (lyrics == null || (lyricsTimer != null && lyricsTimer.IsEnabled)) return;
            lyricsAt = -2;
            if (lyricsTimer == null)
            {
                lyricsTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(120) };
                lyricsTimer.Tick += (s, e) => LyricsStep();
            }
            lyricsTimer.Start(); LyricsStep();
        }

        void LyricsStep()
        {
            if (lyrics == null || !musicPlaying || musicTrackKey != lyricsKey) { LyricsHide(); return; }
            double t = SongTime();
            if (t < 0) return; // Quillion opened halfway the song and does not know the time yet
            t += SD("lyricsShift", 0) / 10 + 0.15; // a hair early reads better
            int i = -1;
            while (i + 1 < lyrics.Count && lyrics[i + 1].At <= t) i++;
            if (i == lyricsAt) return;
            bool first = lyricsAt == -2; lyricsAt = i;
            if (lyricsWin == null) { lyricsWin = new LyricsWindow(); lyricsWin.Spot = S("lyricsSpot", "bottom"); lyricsWin.Look(SD("lyricsSize", 26), SD("lyricsBack", 45) / 100.0); }
            lyricsWin.SetLines(i > 0 ? lyrics[i - 1].Text : " ", i >= 0 ? lyrics[i].Text : "♪", i + 1 < lyrics.Count ? lyrics[i + 1].Text : " ", !first && S("anim", "1") == "1");
            if (!lyricsWin.IsVisible) lyricsWin.Show();
        }
    }
}
