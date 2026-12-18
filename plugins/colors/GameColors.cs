// Quillion - Game colors: more colour in grey games. Windows lays a colour filter over the whole screen (the same
// tool its Magnifier uses). Nothing inside a game is touched, and Windows takes the filter away by itself when
// Quillion closes, also after a crash. Tests never touch the screen: they only remember what would have been set.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Pulse;
using Quillion;
using Quillion.Kit;

namespace QuillionColors
{
    /// One look: colour (saturation), contrast, brightness and warmth.
    class ColLook
    {
        public double Sat = 1, Con = 1, Bri = 0, Warm = 0;
        public bool Plain { get { return Math.Abs(Sat - 1) < 0.005 && Math.Abs(Con - 1) < 0.005 && Math.Abs(Bri) < 0.005 && Math.Abs(Warm) < 0.005; } }
        public override string ToString() { return string.Join(",", new[] { Sat, Con, Bri, Warm }.Select(x => x.ToString("0.###", CultureInfo.InvariantCulture))); }
        public static ColLook Parse(string t)
        {
            var l = new ColLook(); var p = (t ?? "").Split(','); double v;
            Func<int, double, double, double, double> get = (i, def, lo, hi) => p.Length > i && double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? Math.Max(lo, Math.Min(hi, v)) : def;
            l.Sat = get(0, 1, 0.5, 2); l.Con = get(1, 1, 0.8, 1.3); l.Bri = get(2, 0, -0.1, 0.15); l.Warm = get(3, 0, -1, 1);
            return l;
        }
        /// The 5x5 colour matrix of Windows: a row per colour that goes in, a column per colour that comes out, the last row is added.
        public float[] Matrix()
        {
            double[] lum = { 0.2126, 0.7152, 0.0722 }, gain = { Con * (1 + 0.09 * Warm), Con * (1 + 0.015 * Warm), Con * (1 - 0.09 * Warm) };
            var m = new float[25];
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) m[i * 5 + j] = (float)(((1 - Sat) * lum[i] + (i == j ? Sat : 0)) * gain[j]);
            for (int j = 0; j < 3; j++) m[20 + j] = (float)(0.5 * (1 - Con) + Bri);
            m[18] = 1; m[24] = 1; // see-through stays, and the last one keeps the sum right
            return m;
        }
        /// The same filter on one pixel, for the preview in the app.
        public void Apply(byte[] px, byte[] into)
        {
            var m = Matrix();
            for (int i = 0; i + 3 < px.Length; i += 4)
            {
                double b = px[i] / 255.0, g = px[i + 1] / 255.0, r = px[i + 2] / 255.0;
                double R = r * m[0] + g * m[5] + b * m[10] + m[20], G = r * m[1] + g * m[6] + b * m[11] + m[21], B = r * m[2] + g * m[7] + b * m[12] + m[22];
                into[i] = (byte)Math.Max(0, Math.Min(255, B * 255 + 0.5)); into[i + 1] = (byte)Math.Max(0, Math.Min(255, G * 255 + 0.5)); into[i + 2] = (byte)Math.Max(0, Math.Min(255, R * 255 + 0.5)); into[i + 3] = px[i + 3];
            }
        }
    }

    static class ScreenColor
    {
        [DllImport("Magnification.dll")] static extern bool MagInitialize();
        [DllImport("Magnification.dll")] static extern bool MagUninitialize();
        [DllImport("Magnification.dll")] static extern bool MagSetFullscreenColorEffect(float[] m);
        static bool ready, broken;
        public static bool Test;          // tests: never touch the screen
        public static ColLook Now;        // what is on the screen, null = normal colours
        public static string Problem = "";

        public static void Set(ColLook l)
        {
            if (l != null && l.Plain) l = null;
            if (l == null && Now == null) return;
            if (Test) { Now = l; return; }
            try
            {
                if (!ready && !broken) { ready = MagInitialize(); broken = !ready; }
                if (!ready) { Problem = "Windows did not allow the colour filter on this PC."; return; }
                float[] m = l != null ? l.Matrix() : new ColLook().Matrix();
                if (MagSetFullscreenColorEffect(m)) { Now = l; Problem = ""; }
                else Problem = "Windows did not allow the colour filter right now. Is the Windows Magnifier open? Close it and try again.";
            }
            catch (Exception) { broken = true; Problem = "Windows did not allow the colour filter on this PC."; }
        }
        public static void Stop() { try { Set(null); if (ready && !Test) MagUninitialize(); } catch { } ready = false; }
    }

    public partial class ColorsPlugin : KitPlugin
    {
        // name, colour, contrast, brightness, warmth
        static readonly string[][] ColPresets =
        {
            new[] { "Normal", "1,1,0,0" }, new[] { "Vivid", "1.35,1.05,0,0" }, new[] { "Extra vivid", "1.7,1.08,0,0" },
            new[] { "Cinema", "1.15,1.12,-0.02,0.25" }, new[] { "Warm", "1.15,1,0,0.6" }, new[] { "Cool", "1.15,1,0,-0.6" },
        };
        DispatcherTimer colFront; bool colPaused; ColLook colShown;
        StackPanel colGamesBox; Image colPreview; byte[] colBase; int colW, colH; TextBlock colState;
        readonly Dictionary<string, Slider> colSliders = new Dictionary<string, Slider>();

        static ColLook ColMain { get { return ColLook.Parse(S("colLook", ColPresets[1][1])); } }
        string ColMode { get { return S("colMode", "off"); } } // off, game, always

        static Dictionary<string, string> ColGames()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in (Settings.Get("colGames") ?? "").Split('|')) { int i = part.LastIndexOf(':'); if (i > 0) d[part.Substring(0, i)] = part.Substring(i + 1); }
            return d;
        }
        static void ColGamesSave(Dictionary<string, string> d) { Settings.Set("colGames", d.Count == 0 ? null : string.Join("|", d.Select(kv => kv.Key.Replace("|", "").Replace(":", "") + ":" + kv.Value))); }

        void StartGameColors()
        {
            ScreenColor.Test = selfTest;
            ColUpdate();
        }

        /// Is the game in front right now? Then its look, else the normal look or nothing.
        void ColUpdate()
        {
            ScreenColor.Test = selfTest || Settings.Test; // a test never colours the screen of the person at this PC
            string mode = ColMode; var per = ColGames(); ColLook want = null;
            bool front = curGame != null && ColGameInFront();
            if (!colPaused)
            {
                string mine; if (front && per.TryGetValue(curGame.Name, out mine)) want = ColLook.Parse(mine);
                else if (mode == "always" || mode == "game" && front) want = ColMain;
            }
            ScreenColor.Set(want); colShown = ScreenColor.Now;
            // only watch which window is in front while that matters: once a second, almost no work
            bool watch = !colPaused && curGame != null && (mode == "game" || per.Count > 0);
            if (watch && colFront == null) { colFront = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) }; colFront.Tick += (s, e) => ColUpdate(); }
            if (colFront != null) { if (watch) colFront.Start(); else colFront.Stop(); }
            ColStateUi();
        }

        bool ColGameInFront()
        {
            if (selfTest) return curGame.Foreground;
            if (curGame == null) return false;
            try { uint pid; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid); return pid == (uint)curGame.Pid; } catch { return false; }
        }

        void ColHotkey()
        {
            colPaused = !colPaused; ColUpdate();
            Log(colPaused ? "Game colors are paused. Ctrl+Shift+K turns them on again." : "Game colors are on again.", "ok");
        }

        // ------------------------------------------------------------ the page
        void ShowGameColors()
        {
            var to = body; to.Children.Clear(); colSliders.Clear();

            // a picture that shows what changes: the normal colours on the left, yours on the right
            if (colBase == null) ColDrawScene();
            colPreview = new Image { Stretch = Stretch.Uniform, MaxHeight = 300, HorizontalAlignment = HorizontalAlignment.Left };
            var pic = new Grid { HorizontalAlignment = HorizontalAlignment.Left }; pic.Children.Add(new Border { CornerRadius = new CornerRadius(14), ClipToBounds = true, Child = colPreview });
            pic.Clip = null; var labels = new Grid { IsHitTestVisible = false }; labels.ColumnDefinitions.Add(new ColumnDefinition()); labels.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < 2; i++) { var t = new Border { Background = Brush("#C0101317"), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(10), HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = new TextBlock { Text = i == 0 ? "Normal" : "With Game colors", Foreground = Brushes.White, FontSize = 12 } }; Grid.SetColumn(t, i); labels.Children.Add(t); }
            pic.Children.Add(labels); pic.Children.Add(new Rectangle { Width = 2, Fill = Brushes.White, Opacity = 0.85, HorizontalAlignment = HorizontalAlignment.Center });
            var hero = new Grid(); hero.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); hero.ColumnDefinitions.Add(new ColumnDefinition());
            hero.Children.Add(pic);
            var when = new StackPanel { Margin = new Thickness(28, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(when, 1); hero.Children.Add(when);
            when.Children.Add(TeamText("When", "CardTitle"));
            var modes = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var x in new[] { new[] { "off", "Off" }, new[] { "game", "While I play" }, new[] { "always", "Always" } })
            {
                string id = x[0]; var b = TeamButton(x[1], ColMode == id ? "On" : "Ghost", z => { Settings.Set("colMode", id == "off" ? null : id); colPaused = false; ColUpdate(); ShowGameColors(); });
                b.Margin = new Thickness(0, 0, 8, 8); AutomationProperties.SetName(b, "When: " + x[1]); modes.Children.Add(b);
            }
            when.Children.Add(modes);
            colState = TeamText("", "Small", 6); when.Children.Add(colState);
            when.Children.Add(TeamText("Ctrl+Shift+K turns them off and on, also in a game.", "Small", 6));
            to.Children.Add(hero);

            var looks = PfSection(to, "Look");
            looks.Children.Add(TeamText("Pick one, then change it with the sliders if you like.", "Small", 2));
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; string cur = ColMain.ToString();
            foreach (var x in ColPresets.Skip(1))
            {
                var p = x; var b = TeamButton(p[0], ColLook.Parse(p[1]).ToString() == cur ? "On" : "Ghost", z => { Settings.Set("colLook", p[1]); if (ColMode == "off") Settings.Set("colMode", "game"); ColUpdate(); ShowGameColors(); });
                b.Margin = new Thickness(0, 0, 8, 8); b.Padding = new Thickness(16, 8, 16, 8); AutomationProperties.SetName(b, "Look " + p[0]); row.Children.Add(b);
            }
            looks.Children.Add(row);
            var grid = new Grid { Margin = new Thickness(0, 14, 0, 0) }; grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) }); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
            var main = ColMain; int r = 0;
            foreach (var x in new[] { new object[] { "Colour", 0.5, 2.0, main.Sat }, new object[] { "Contrast", 0.8, 1.3, main.Con }, new object[] { "Brightness", -0.1, 0.15, main.Bri }, new object[] { "Warmth", -1.0, 1.0, main.Warm } })
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) }); string name = (string)x[0];
                var l = TeamText(name, "Small", 0); l.VerticalAlignment = VerticalAlignment.Center; Grid.SetRow(l, r); grid.Children.Add(l);
                var s = new Slider { Style = (Style)win.FindResource("Slim"), Minimum = (double)x[1], Maximum = (double)x[2], Value = (double)x[3], VerticalAlignment = VerticalAlignment.Center, SmallChange = 0.01, LargeChange = 0.05 };
                AutomationProperties.SetName(s, name); Grid.SetRow(s, r); Grid.SetColumn(s, 1); grid.Children.Add(s); colSliders[name] = s;
                var v = TeamText("", "Small", 0); v.HorizontalAlignment = HorizontalAlignment.Right; v.VerticalAlignment = VerticalAlignment.Center; Grid.SetRow(v, r); Grid.SetColumn(v, 2); grid.Children.Add(v);
                Action show = () => v.Text = name == "Colour" || name == "Contrast" ? Math.Round(s.Value * 100) + "%" : (s.Value > 0.004 ? "+" : "") + Math.Round(s.Value * (name == "Warmth" ? 100 : 200));
                show(); s.ValueChanged += (o, e) => { show(); ColFromSliders(); };
                r++;
            }
            looks.Children.Add(grid);
            var reset = TeamButton("Back to normal colours", "Quiet", z => { Settings.Set("colMode", null); Settings.Set("colLook", null); ColUpdate(); ShowGameColors(); }); reset.HorizontalAlignment = HorizontalAlignment.Left; reset.Margin = new Thickness(0, 6, 0, 0); looks.Children.Add(reset);

            var games = PfSection(to, "A look per game");
            games.Children.Add(TeamText("Some games are grey, others are bright enough already. Give a game its own look: it is used while that game is in front, also when When is Off.", "Small", 2));
            colGamesBox = new StackPanel { Margin = new Thickness(0, 8, 0, 0) }; games.Children.Add(colGamesBox); ColGamesUi();

            var note = PfSection(to, "Good to know");
            foreach (var t in new[] { "It works on your whole screen and in most games. See no change in a game? Pick Borderless or Windowed fullscreen in its settings.",
                "Your screenshots and clips may show the normal colours: the filter is added just before your screen.",
                "It costs almost nothing. Close Quillion and your colours are normal at once." })
                note.Children.Add(TeamText(t, "Small", 6));
            ColPreviewUi();
        }

        void ColFromSliders()
        {
            if (colSliders.Count < 4) return;
            var l = new ColLook { Sat = colSliders["Colour"].Value, Con = colSliders["Contrast"].Value, Bri = colSliders["Brightness"].Value, Warm = colSliders["Warmth"].Value };
            Settings.SetMem("colLook", ColLook.Parse(l.ToString()).ToString());
            if (ColMode == "off") Settings.SetMem("colMode", "game");
            if (colSave == null) { colSave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) }; colSave.Tick += (s, e) => { colSave.Stop(); if (!selfTest) Settings.Save(); }; }
            colSave.Stop(); colSave.Start();
            ColUpdate(); ColPreviewUi();
        }
        DispatcherTimer colSave;

        void ColGamesUi()
        {
            if (colGamesBox == null) return;
            colGamesBox.Children.Clear(); var per = ColGames();
            foreach (var kv in per.OrderBy(k => k.Key))
            {
                string game = kv.Key; var l = ColLook.Parse(kv.Value); string look = ColPresets.Where(p => ColLook.Parse(p[1]).ToString() == l.ToString()).Select(p => p[0]).FirstOrDefault() ?? "Own look";
                var words = new StackPanel(); words.Children.Add(TeamLine(game, true)); words.Children.Add(TeamLine(look + ", colour " + Math.Round(l.Sat * 100) + "%", false));
                var rm = TeamButton("Remove", "Quiet", z => { var d = ColGames(); d.Remove(game); ColGamesSave(d); ColUpdate(); ColGamesUi(); }); AutomationProperties.SetName(rm, "Remove " + game);
                var line = TwoSides(words, rm); line.Margin = new Thickness(0, 6, 0, 6); colGamesBox.Children.Add(line);
            }
            if (curGame != null && !per.ContainsKey(curGame.Name))
            {
                var add = TeamButton("Use this look for " + curGame.Name, "Ghost", z => { var d = ColGames(); d[curGame.Name] = ColMain.ToString(); ColGamesSave(d); ColUpdate(); ColGamesUi(); });
                add.HorizontalAlignment = HorizontalAlignment.Left; add.Margin = new Thickness(0, 6, 0, 0); colGamesBox.Children.Add(add);
            }
            else if (per.Count == 0) colGamesBox.Children.Add(TeamText("Start a game, then come back here to give it its own look.", "Small", 2));
        }

        void ColStateUi()
        {
            if (colState == null) return;
            string mode = ColMode;
            colState.Text = ScreenColor.Problem != "" ? ScreenColor.Problem : colPaused ? "Paused with Ctrl+Shift+K." : colShown != null ? "On now." : mode == "game" ? "Ready. It turns on when a game is in front." : mode == "always" ? "On now." : ColGames().Count > 0 ? "Only for your games with their own look." : "Off. Your colours are normal.";
            if (ScreenColor.Problem != "") colState.Foreground = Brush("#F5A524"); else Themed(colState, TextBlock.ForegroundProperty, colShown != null ? "AccentText" : "Muted");
        }

        void ColPreviewUi()
        {
            if (colPreview == null || colBase == null) return;
            var outPx = (byte[])colBase.Clone(); var half = new byte[colBase.Length]; ColMain.Apply(colBase, half);
            int stride = colW * 4; for (int y = 0; y < colH; y++) Buffer.BlockCopy(half, y * stride + stride / 2, outPx, y * stride + stride / 2, stride / 2);
            var bmp = BitmapSource.Create(colW, colH, 96, 96, PixelFormats.Bgra32, null, outPx, stride); bmp.Freeze(); colPreview.Source = bmp;
        }

        /// A calm landscape in the grey colours many games have.
        void ColDrawScene()
        {
            colW = 560; colH = 300; var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x7E, 0x93, 0xA6), Color.FromRgb(0xC8, 0xC6, 0xBC), 90), null, new Rect(0, 0, colW, colH));
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xE6, 0xD3, 0xA8)), null, new Point(430, 80), 34, 34);
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x6B, 0x77, 0x82)), null, Geometry.Parse("M0,190 L90,110 L170,175 L260,95 L360,170 L450,120 L560,185 L560,300 L0,300 Z"));
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x6F, 0x82, 0x5E)), null, Geometry.Parse("M0,220 C120,190 220,215 330,200 C430,188 500,205 560,198 L560,300 L0,300 Z"));
                dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x84, 0x7C, 0x6E)), null, Geometry.Parse("M250,300 L300,214 L322,214 L420,300 Z"));
                foreach (var x in new[] { 60.0, 110, 160, 470, 520 }) { dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x4E, 0x62, 0x4E)), null, Geometry.Parse(string.Format(CultureInfo.InvariantCulture, "M{0},250 L{1},180 L{2},250 Z", x - 22, x, x + 22))); dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x5A, 0x4A, 0x3E)), null, new Rect(x - 3, 250, 6, 14)); }
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x9E, 0x6E, 0x62)), null, new Rect(360, 206, 54, 36)); dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(0x6E, 0x55, 0x52)), null, Geometry.Parse("M354,208 L387,186 L420,208 Z"));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xC9, 0xB9, 0x7E)), null, new Rect(372, 218, 10, 10));
                dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xA8, 0x63, 0x6A)), null, new Point(205, 262), 7, 7); dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x8E, 0x86, 0xB0)), null, new Point(225, 270), 6, 6);
            }
            var rtb = new RenderTargetBitmap(colW, colH, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
            colBase = new byte[colW * colH * 4]; rtb.CopyPixels(colBase, colW * 4, 0);
        }

        void GameColorsLeave() { colPreview = null; colGamesBox = null; colState = null; colSliders.Clear(); body.Children.Clear(); }

        // ------------------------------------------------------------ --selftest part
        void GameColorsTest(Action<string, bool> ok)
        {
            Settings.SetMem("colMode", null); Settings.SetMem("colGames", null); Settings.SetMem("colLook", null); ColUpdate();
            ok("colors: off by default", ScreenColor.Now == null);
            var l = ColLook.Parse("1.35,1.05,0,0"); var m = l.Matrix();
            ok("colors: grey stays grey", Math.Abs(m[0] + m[5] + m[10] - (m[1] + m[6] + m[11])) < 0.0001 && Math.Abs(m[1] + m[6] + m[11] - (m[2] + m[7] + m[12])) < 0.0001);
            var px = new byte[] { 40, 160, 200, 255 }; var o = new byte[4]; l.Apply(px, o); ok("colors: red gets redder, blue less", o[2] > px[2] && o[0] < px[0]);
            ok("colors: odd text is safe", ColLook.Parse("9,x,-5").Sat == 2 && ColLook.Parse("9,x,-5").Bri == -0.1 && ColLook.Parse(null).Plain);
            Settings.SetMem("colMode", "game"); var g = curGame; curGame = new GameInfo { Name = "Testgame", Pid = 1, Foreground = true }; ColUpdate();
            ok("colors: on while a game is in front", ScreenColor.Now != null && Math.Abs(ScreenColor.Now.Sat - 1.35) < 0.001);
            curGame.Foreground = false; ColUpdate(); ok("colors: off when you leave the game", ScreenColor.Now == null);
            curGame.Foreground = true; ColHotkey(); ok("colors: Ctrl+Shift+K pauses", ScreenColor.Now == null); ColHotkey(); ok("colors: and back", ScreenColor.Now != null);
            Settings.SetMem("colMode", null); var d = ColGames(); d["Testgame"] = "1.7,1.08,0,0"; Settings.SetMem("colGames", "Testgame:1.7,1.08,0,0"); ColUpdate();
            ok("colors: a game's own look, also when When is off", ScreenColor.Now != null && Math.Abs(ScreenColor.Now.Sat - 1.7) < 0.001);
            curGame = null; ColUpdate(); ok("colors: game closed, normal colours", ScreenColor.Now == null && (colFront == null || !colFront.IsEnabled));
            curGame = g; Settings.SetMem("colGames", null); ColUpdate();
        }
    }
}
