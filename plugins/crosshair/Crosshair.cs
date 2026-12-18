// Quillion - crosshair system: a click-through window that draws a crosshair over your game.
// It never touches the game (no injection, no memory reading) - it is only a see-through window on top,
// so it works in borderless / windowed games. Ctrl + Shift + X shows or hides it.
// Per-game profiles: save a look for a game, and it switches by itself when that game is in front.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Pulse;
using Quillion;
using Quillion.Kit;

namespace QuillionCrosshair
{
    /// What the crosshair looks like - shared by the overlay, the preview and the per-game profiles.
    class CrosshairLook
    {
        public string Style = "cross";   // cross, crossdot, dot, circle, ring, t, x, square, chevron
        public Color Color = Color.FromRgb(0x3D, 0xDC, 0x84);
        public double Size = 12, Thick = 2, Gap = 4, Opacity = 100, Rotation = 0;
        public bool Outline = true;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public string Hex { get { return "#" + Color.R.ToString("X2") + Color.G.ToString("X2") + Color.B.ToString("X2"); } }

        public string Save()
        {
            return string.Join("|", Style, Hex, Size.ToString(Inv), Thick.ToString(Inv), Gap.ToString(Inv), Outline ? "1" : "0", Opacity.ToString(Inv), Rotation.ToString(Inv));
        }

        public static CrosshairLook Load(string s)
        {
            var l = new CrosshairLook();
            if (string.IsNullOrEmpty(s)) return l;
            var p = s.Split('|');
            try
            {
                l.Style = p[0];
                l.Color = (Color)ColorConverter.ConvertFromString(p[1]);
                l.Size = double.Parse(p[2], Inv); l.Thick = double.Parse(p[3], Inv); l.Gap = double.Parse(p[4], Inv);
                l.Outline = p[5] == "1";
                if (p.Length > 6) l.Opacity = double.Parse(p[6], Inv);
                if (p.Length > 7) l.Rotation = double.Parse(p[7], Inv);
            }
            catch { }
            return l;
        }

        /// Draws the crosshair centred on (cx, cy) into a canvas.
        public void Draw(Canvas c, double cx, double cy)
        {
            c.Children.Clear();
            var fill = new SolidColorBrush(Color); fill.Freeze();
            var edge = new SolidColorBrush(Color.FromArgb(220, 0, 0, 0)); edge.Freeze();
            double t = Thick, half = t / 2;
            Action<double, double, double, double> bar = (x, y, w, h) =>
            {
                if (Outline) c.Children.Add(Rect(x - 1, y - 1, w + 2, h + 2, edge, null, 0));
                c.Children.Add(Rect(x, y, w, h, fill, null, 0));
            };
            Action<double> dot = (d) =>
            {
                if (Outline) c.Children.Add(Circle(cx, cy, d / 2 + 1, edge, null, 0));
                c.Children.Add(Circle(cx, cy, d / 2, fill, null, 0));
            };
            Action<double> ring = (r) =>
            {
                if (Outline) c.Children.Add(Circle(cx, cy, r, null, edge, t + 2));
                c.Children.Add(Circle(cx, cy, r, null, fill, t));
            };
            switch (Style)
            {
                case "dot": dot(Math.Max(2, t * 2)); break;
                case "circle": ring(Size); dot(Math.Max(2, t)); break;
                case "ring": ring(Size); break;
                case "square":
                    double s = Size;
                    if (Outline) c.Children.Add(Rect(cx - s, cy - s, s * 2, s * 2, null, edge, t + 2));
                    c.Children.Add(Rect(cx - s, cy - s, s * 2, s * 2, null, fill, t));
                    dot(Math.Max(2, t));
                    break;
                case "chevron":
                    var pts = new PointCollection { new Point(cx - Size, cy + Gap + Size * 0.8), new Point(cx, cy + Gap), new Point(cx + Size, cy + Gap + Size * 0.8) };
                    if (Outline) c.Children.Add(new Polyline { Points = pts, Stroke = edge, StrokeThickness = t + 2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                    c.Children.Add(new Polyline { Points = pts, Stroke = fill, StrokeThickness = t, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                    break;
                default: // cross, crossdot, t, x (x = a cross turned 45 degrees)
                    bar(cx - half, cy - Gap - Size, t, Size);   // up
                    bar(cx - half, cy + Gap, t, Size);          // down
                    bar(cx - Gap - Size, cy - half, Size, t);   // left
                    bar(cx + Gap, cy - half, Size, t);          // right
                    if (Style == "t") c.Children.RemoveRange(0, Outline ? 2 : 1);
                    if (Style == "crossdot") dot(Math.Max(2, t));
                    break;
            }
            double angle = Rotation + (Style == "x" ? 45 : 0);
            c.RenderTransform = angle != 0 ? new RotateTransform(angle, cx, cy) : null;
            c.Opacity = Math.Max(0.1, Opacity / 100.0);
        }

        static Rectangle Rect(double x, double y, double w, double h, Brush fill, Brush stroke, double sw)
        {
            var r = new Rectangle { Width = Math.Max(0, w), Height = Math.Max(0, h), Fill = fill, Stroke = stroke, StrokeThickness = sw, SnapsToDevicePixels = true };
            Canvas.SetLeft(r, x); Canvas.SetTop(r, y);
            return r;
        }
        static Ellipse Circle(double cx, double cy, double r, Brush fill, Brush stroke, double sw)
        {
            var e = new Ellipse { Width = r * 2, Height = r * 2, Fill = fill, Stroke = stroke, StrokeThickness = sw };
            Canvas.SetLeft(e, cx - r); Canvas.SetTop(e, cy - r);
            return e;
        }
    }

    /// The screens of this PC, in physical pixels.
    static class Screens
    {
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
        delegate bool MonitorProc(IntPtr h, IntPtr dc, ref RECT r, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFO mi);

        /// Each screen: left, top, width, height (pixels), primary first.
        public static List<int[]> All()
        {
            var list = new List<int[]>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref RECT r, IntPtr d) =>
            {
                var mi = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (GetMonitorInfo(h, ref mi))
                {
                    var m = new[] { mi.Monitor.L, mi.Monitor.T, mi.Monitor.R - mi.Monitor.L, mi.Monitor.B - mi.Monitor.T };
                    if ((mi.Flags & 1) != 0) list.Insert(0, m); else list.Add(m);
                }
                return true;
            }, IntPtr.Zero);
            return list;
        }
    }

    /// The see-through, click-through window that shows the crosshair.
    class CrosshairWindow : Window
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        const double Box = 160;
        readonly Canvas canvas = new Canvas { Width = Box, Height = Box, IsHitTestVisible = false };
        readonly DispatcherTimer keepOnTop;
        int screen, offX, offY;

        public CrosshairWindow()
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false; IsHitTestVisible = false;
            ResizeMode = ResizeMode.NoResize; Width = Box; Height = Box; Title = "Quillion crosshair";
            Content = canvas;
            SourceInitialized += (s, e) =>
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                // WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED -> clicks go straight to the game
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20 | 0x80 | 0x08000000 | 0x80000);
                Place();
            };
            // games that go fullscreen can push other windows down - put the crosshair back on top now and then
            keepOnTop = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
            keepOnTop.Tick += (s, e) => { if (IsVisible) { Topmost = false; Topmost = true; } };
            IsVisibleChanged += (s, e) => { if (IsVisible) keepOnTop.Start(); else keepOnTop.Stop(); };
            Closed += (s, e) => keepOnTop.Stop();
        }

        public void Apply(CrosshairLook look, int screenIndex, int offsetX, int offsetY)
        {
            look.Draw(canvas, Box / 2, Box / 2);
            screen = screenIndex; offX = offsetX; offY = offsetY;
            Place();
        }

        /// Centres the window on the chosen screen (plus the offset), in real pixels so display scaling can't shift it.
        void Place()
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            var all = Screens.All();
            if (all.Count == 0) return;
            var m = all[Math.Min(screen, all.Count - 1)];
            var src = PresentationSource.FromVisual(this);
            double scale = src != null && src.CompositionTarget != null ? src.CompositionTarget.TransformToDevice.M11 : 1;
            int px = (int)Math.Round(Box * scale);
            int x = m[0] + m[2] / 2 - px / 2 + offX, y = m[1] + m[3] / 2 - px / 2 + offY;
            SetWindowPos(h, new IntPtr(-1) /*HWND_TOPMOST*/, x, y, px, px, 0x0010 /*SWP_NOACTIVATE*/);
        }
    }

    public partial class CrosshairPlugin : KitPlugin
    {
        CrosshairWindow crosshair;
        CrosshairLook xhLook = new CrosshairLook();   // the look you are editing (= the default for all games)
        CrosshairLook xhShown;                        // what the overlay shows right now (a game profile or the default)
        string xhProfileGame;                         // game whose profile is shown, or null
        bool xhLoading;
        static readonly string[][] XhColors =
        {
            new[] { "Green", "#3DDC84" }, new[] { "Red", "#FF2E4D" }, new[] { "Cyan", "#22D3EE" }, new[] { "Yellow", "#FACC15" },
            new[] { "Pink", "#FF4FD8" }, new[] { "White", "#FFFFFF" }, new[] { "Purple", "#8B7CFF" },
        };
        static readonly string[] XhStyles = { "cross", "crossdot", "dot", "circle", "ring", "t", "x", "square", "chevron" };

        int XhScreen { get { int v; return int.TryParse(Settings.Get("xhScreen"), out v) ? v : 0; } }
        int XhOff(string k) { int v; return int.TryParse(Settings.Get(k), out v) ? v : 0; }

        void WireCrosshair()
        {
            xhLook = Settings.Get("xhLook") != null ? CrosshairLook.Load(Settings.Get("xhLook")) : LegacyLook();

            foreach (var st in XhStyles)
            {
                string s = st;
                E<Button>("XhStyle_" + s).Click += (o, e) => { xhLook.Style = s; SaveXh(); };
            }
            var list = E<WrapPanel>("XhColorList");
            foreach (var c in XhColors)
            {
                string hex = c[1];
                var b = new Button { Style = (Style)win.FindResource("Ghost"), Padding = new Thickness(10, 6, 12, 6), Margin = new Thickness(0, 0, 8, 8), Tag = hex };
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(new Ellipse { Width = 14, Height = 14, Fill = (Brush)new BrushConverter().ConvertFromString(hex), Stroke = Brushes.Black, StrokeThickness = 1, Margin = new Thickness(0, 0, 8, 0) });
                row.Children.Add(new TextBlock { Text = c[0], VerticalAlignment = VerticalAlignment.Center });
                b.Content = row;
                b.Click += (o, e) => { xhLook.Color = (Color)ColorConverter.ConvertFromString(hex); SaveXh(); };
                list.Children.Add(b);
            }
            // own colour: any hex code like #FF8800
            Action useHex = () =>
            {
                string t = E<TextBox>("XhHex").Text.Trim();
                if (!t.StartsWith("#")) t = "#" + t;
                try { xhLook.Color = (Color)ColorConverter.ConvertFromString(t); SaveXh(); }
                catch { Log("That is not a colour code - try something like #FF8800.", "warn"); }
            };
            E<Button>("XhHexUse").Click += (o, e) => useHex();
            E<TextBox>("XhHex").KeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Enter) useHex(); };

            WireXhSlider("XhSize", () => xhLook.Size, x => xhLook.Size = x, null);
            WireXhSlider("XhThick", () => xhLook.Thick, x => xhLook.Thick = x, null);
            WireXhSlider("XhGap", () => xhLook.Gap, x => xhLook.Gap = x, null);
            WireXhSlider("XhOpacity", () => xhLook.Opacity, x => xhLook.Opacity = x, "%");
            WireXhSlider("XhRotation", () => xhLook.Rotation, x => xhLook.Rotation = x, "°");
            WireXhSlider("XhOffX", () => XhOff("xhOffX"), x => Settings.SetMem("xhOffX", ((int)x).ToString()), " px");
            WireXhSlider("XhOffY", () => XhOff("xhOffY"), x => Settings.SetMem("xhOffY", ((int)x).ToString()), " px");
            E<Button>("XhCenter").Click += (o, e) => { E<Slider>("XhOffX").Value = 0; E<Slider>("XhOffY").Value = 0; Settings.Save(); };

            var outline = E<ToggleButton>("XhOutline");
            outline.Checked += (o, e) => { if (!xhLoading) { xhLook.Outline = true; SaveXh(); } };
            outline.Unchecked += (o, e) => { if (!xhLoading) { xhLook.Outline = false; SaveXh(); } };

            // screens
            BuildXhScreens();

            // per-game profiles
            var auto = E<ToggleButton>("XhAutoProfile");
            auto.IsChecked = Settings.Get("xhAuto") != "0";
            auto.Checked += (o, e) => { Settings.Set("xhAuto", "1"); XhPickProfile(); };
            auto.Unchecked += (o, e) => { Settings.Set("xhAuto", "0"); XhPickProfile(); };
            E<Button>("XhSaveProfile").Click += (o, e) => XhSaveProfileForGame();

            var toggle = E<ToggleButton>("XhToggle");
            toggle.Click += (o, e) => SetCrosshair(toggle.IsChecked == true);
            LoadXhControls();
            BuildXhProfiles();
            if (Settings.Get("xhOn") == "1" && !selfTest) SetCrosshair(true);
        }

        /// Settings from 2.4.5 (one value per key) become the new single look.
        CrosshairLook LegacyLook()
        {
            var l = new CrosshairLook();
            l.Style = Settings.Get("xhStyle") ?? "cross";
            try { var c = Settings.Get("xhColor"); if (c != null) l.Color = (Color)ColorConverter.ConvertFromString(c); } catch { }
            double v;
            if (double.TryParse(Settings.Get("xhSize"), NumberStyles.Float, Inv, out v)) l.Size = v;
            if (double.TryParse(Settings.Get("xhThick"), NumberStyles.Float, Inv, out v)) l.Thick = v;
            if (double.TryParse(Settings.Get("xhGap"), NumberStyles.Float, Inv, out v)) l.Gap = v;
            l.Outline = Settings.Get("xhOutline") != "0";
            return l;
        }

        void WireXhSlider(string name, Func<double> get, Action<double> set, string unit)
        {
            var sl = E<Slider>(name);
            var val = E<TextBlock>(name + "Val");
            sl.Tag = get;
            sl.ValueChanged += (o, e) =>
            {
                double x = Math.Round(sl.Value);
                val.Text = ((int)x).ToString() + (unit ?? "");
                if (xhLoading) return;
                set(x);
                if (name == "XhOffX" || name == "XhOffY") ShowXh(); else SaveXh(false);
            };
            sl.PreviewMouseUp += (o, e) => Settings.Save();
        }

        /// Puts the current look into all controls (without saving).
        void LoadXhControls()
        {
            xhLoading = true;
            foreach (var n in new[] { "XhSize", "XhThick", "XhGap", "XhOpacity", "XhRotation", "XhOffX", "XhOffY" })
            {
                var sl = E<Slider>(n);
                var get = sl.Tag as Func<double>;
                if (get != null) sl.Value = get();
                string unit = n == "XhOpacity" ? "%" : n == "XhRotation" ? "°" : n.StartsWith("XhOff") ? " px" : "";
                E<TextBlock>(n + "Val").Text = ((int)Math.Round(sl.Value)).ToString() + unit;
            }
            E<ToggleButton>("XhOutline").IsChecked = xhLook.Outline;
            E<TextBox>("XhHex").Text = xhLook.Hex;
            xhLoading = false;
            RefreshXhUi();
        }

        void SaveXh(bool now = true)
        {
            if (now) Settings.Set("xhLook", xhLook.Save()); else Settings.SetMem("xhLook", xhLook.Save());
            E<TextBox>("XhHex").Text = xhLook.Hex;
            RefreshXhUi();
        }

        void RefreshXhUi()
        {
            xhLook.Draw(E<Canvas>("XhPreview"), 66, 66);
            foreach (var s in XhStyles) SetButtonActive("XhStyle_" + s, s == xhLook.Style);
            foreach (Button b in E<WrapPanel>("XhColorList").Children)
                b.Style = (Style)win.FindResource(string.Equals((string)b.Tag, xhLook.Hex, StringComparison.OrdinalIgnoreCase) ? "On" : "Ghost");
            XhPickProfile();
        }

        void BuildXhScreens()
        {
            var panel = E<WrapPanel>("XhScreenList");
            panel.Children.Clear();
            var all = Screens.All();
            for (int n = 0; n < all.Count; n++)
            {
                int idx = n;
                var b = new Button { Style = (Style)win.FindResource(idx == Math.Min(XhScreen, all.Count - 1) ? "On" : "Ghost"), Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 8),
                    Content = (idx == 0 ? "Main screen" : "Screen " + (idx + 1)) + "  (" + all[idx][2] + "×" + all[idx][3] + ")" };
                b.Click += (o, e) => { Settings.Set("xhScreen", idx.ToString()); BuildXhScreens(); ShowXh(); };
                panel.Children.Add(b);
            }
            E<FrameworkElement>("XhScreenCard").Visibility = all.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        // ------------------------------------------------------------ per-game profiles
        static string XhKey(string game) { return "xhp_" + new string(game.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant(); }
        List<string> XhProfileGames() { return (Settings.Get("xhProfiles") ?? "").Split(new[] { '\u001f' }, StringSplitOptions.RemoveEmptyEntries).ToList(); }

        void XhSaveProfileForGame()
        {
            var g = curGame;
            if (g == null) { Log("Start your game first - then save the crosshair for it.", "warn"); return; }
            var names = XhProfileGames();
            if (!names.Contains(g.Name)) { names.Add(g.Name); Settings.Set("xhProfiles", string.Join("\u001f", names)); }
            Settings.Set(XhKey(g.Name), xhLook.Save());
            Log("Saved this crosshair for " + g.Name + ".", "ok");
            BuildXhProfiles();
            XhPickProfile();
        }

        void BuildXhProfiles()
        {
            var panel = E<StackPanel>("XhProfileList");
            panel.Children.Clear();
            var names = XhProfileGames();
            E<TextBlock>("XhSaveProfileHint").Text = curGame != null ? "Detected: " + curGame.Name : "Start a game to save a crosshair for it.";
            E<Button>("XhSaveProfile").Content = curGame != null ? "Save for " + curGame.Name : "Save for this game";
            foreach (var n in names)
            {
                string game = n;
                var look = CrosshairLook.Load(Settings.Get(XhKey(game)));
                var row = new Grid { Margin = new Thickness(0, 6, 0, 0) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var box = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x26)), ClipToBounds = true };
                var cv = new Canvas { Width = 40, Height = 40 };
                var small = CrosshairLook.Load(look.Save()); small.Size = Math.Min(small.Size, 14); small.Gap = Math.Min(small.Gap, 5);
                small.Draw(cv, 20, 20);
                box.Child = cv;
                row.Children.Add(box);
                var label = new TextBlock { Text = game, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
                Grid.SetColumn(label, 1); row.Children.Add(label);
                var edit = new Button { Style = (Style)win.FindResource("Ghost"), Content = "Edit", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0) };
                edit.Click += (o, e) => { xhLook = CrosshairLook.Load(Settings.Get(XhKey(game))); SaveXh(); LoadXhControls(); Log("Loaded the " + game + " crosshair - change it, then press Save for this game while it runs.", "info"); };
                Grid.SetColumn(edit, 2); row.Children.Add(edit);
                var del = new Button { Style = (Style)win.FindResource("Ghost"), Content = "Remove", Padding = new Thickness(12, 5, 12, 5) };
                del.Click += (o, e) =>
                {
                    var list = XhProfileGames(); list.Remove(game);
                    Settings.Set("xhProfiles", string.Join("\u001f", list)); Settings.Set(XhKey(game), null);
                    BuildXhProfiles(); XhPickProfile();
                };
                Grid.SetColumn(del, 3); row.Children.Add(del);
                panel.Children.Add(row);
            }
            E<TextBlock>("XhNoProfiles").Visibility = names.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// Called when the game in front changes (and when the look changes): shows that game's profile or the default.
        void XhPickProfile()
        {
            string game = null;
            if (Settings.Get("xhAuto") != "0" && curGame != null && curGame.Foreground && XhProfileGames().Contains(curGame.Name)) game = curGame.Name;
            xhProfileGame = game;
            xhShown = game != null ? CrosshairLook.Load(Settings.Get(XhKey(game))) : xhLook;
            var state = E<TextBlock>("XhProfileState");
            state.Text = game != null ? "Showing the " + game + " crosshair" : "Showing your default crosshair";
            ShowXh();
        }

        void ShowXh()
        {
            if (crosshair != null) crosshair.Apply(xhShown ?? xhLook, XhScreen, XhOff("xhOffX"), XhOff("xhOffY"));
        }

        void SetCrosshair(bool on)
        {
            E<ToggleButton>("XhToggle").IsChecked = on;
            Settings.Set("xhOn", on ? "1" : "0");
            if (on)
            {
                if (crosshair == null) crosshair = new CrosshairWindow();
                crosshair.Show();
                ShowXh();
                E<TextBlock>("XhTitle").Text = "Crosshair is on";
                Log("Crosshair on (Ctrl+Shift+X to hide).", "ok");
            }
            else
            {
                if (crosshair != null) { crosshair.Close(); crosshair = null; }
                E<TextBlock>("XhTitle").Text = "Crosshair is off";
                Log("Crosshair off.");
            }
        }

        /// Ctrl + Shift + X: hides or shows the crosshair, also while you are in a game.
        void CrosshairHotkey() { SetCrosshair(crosshair == null || !crosshair.IsVisible); }

        /// The game watcher calls this when it found (or lost) a game.
        void CrosshairOnGame()
        {
            if (E<FrameworkElement>("PageCrosshair").Visibility == Visibility.Visible) BuildXhProfiles();
            string want = Settings.Get("xhAuto") != "0" && curGame != null && curGame.Foreground && XhProfileGames().Contains(curGame.Name) ? curGame.Name : null;
            if (want != xhProfileGame) XhPickProfile();
        }
    }
}
