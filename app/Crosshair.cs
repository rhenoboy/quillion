// Quillion - crosshair overlay: a small click-through window in the middle of the screen that draws a crosshair.
// Like the FPS overlay it never touches the game (no injection, no memory reading) - it is just a see-through window
// on top, so it works in borderless / windowed games. Ctrl + Shift + X shows or hides it.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Pulse
{
    /// What the crosshair looks like - shared by the overlay window and the preview in the app.
    class CrosshairLook
    {
        public string Style = "cross";   // cross, dot, circle, t, crossdot
        public Color Color = Color.FromRgb(0x3D, 0xDC, 0x84);
        public double Size = 12, Thick = 2, Gap = 4;
        public bool Outline = true;

        /// Draws the crosshair centred on (cx, cy) into a canvas.
        public void Draw(Canvas c, double cx, double cy)
        {
            c.Children.Clear();
            var fill = new SolidColorBrush(Color); fill.Freeze();
            var edge = new SolidColorBrush(Color.FromArgb(220, 0, 0, 0)); edge.Freeze();
            double t = Thick, half = t / 2;
            Action<double, double, double, double> bar = (x, y, w, h) =>
            {
                if (Outline) c.Children.Add(Rect(x - 1, y - 1, w + 2, h + 2, edge));
                c.Children.Add(Rect(x, y, w, h, fill));
            };
            Action<double> dot = (d) =>
            {
                if (Outline) c.Children.Add(Circle(cx, cy, d / 2 + 1, edge, null, 0));
                c.Children.Add(Circle(cx, cy, d / 2, fill, null, 0));
            };
            switch (Style)
            {
                case "dot":
                    dot(Math.Max(2, t * 2));
                    break;
                case "circle":
                    if (Outline) c.Children.Add(Circle(cx, cy, Size, null, edge, t + 2));
                    c.Children.Add(Circle(cx, cy, Size, null, fill, t));
                    dot(Math.Max(2, t));
                    break;
                default: // cross, t, crossdot
                    bar(cx - half, cy - Gap - Size, t, Size);                  // up
                    bar(cx - half, cy + Gap, t, Size);                         // down
                    bar(cx - Gap - Size, cy - half, Size, t);                  // left
                    bar(cx + Gap, cy - half, Size, t);                         // right
                    if (Style == "t") c.Children.RemoveRange(0, Outline ? 2 : 1); // no top line
                    if (Style == "crossdot") dot(Math.Max(2, t));
                    break;
            }
        }

        static Rectangle Rect(double x, double y, double w, double h, Brush b)
        {
            var r = new Rectangle { Width = Math.Max(0, w), Height = Math.Max(0, h), Fill = b, SnapsToDevicePixels = true };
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

    /// The see-through, click-through window in the middle of the main screen.
    class CrosshairWindow : Window
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
        const double Box = 120;
        readonly Canvas canvas = new Canvas { Width = Box, Height = Box, IsHitTestVisible = false };
        readonly DispatcherTimer keepOnTop;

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
            };
            // games that go fullscreen can push other windows down - put the crosshair back on top now and then
            keepOnTop = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
            keepOnTop.Tick += (s, e) => { if (IsVisible) { Topmost = false; Topmost = true; } };
            IsVisibleChanged += (s, e) => { if (IsVisible) keepOnTop.Start(); else keepOnTop.Stop(); };
            Closed += (s, e) => keepOnTop.Stop();
        }

        public void Apply(CrosshairLook look)
        {
            look.Draw(canvas, Box / 2, Box / 2);
            // centre of the main screen (in WPF units, so it also fits with display scaling)
            Left = SystemParameters.PrimaryScreenWidth / 2 - Box / 2;
            Top = SystemParameters.PrimaryScreenHeight / 2 - Box / 2;
        }
    }

    public partial class PulseApp
    {
        CrosshairWindow crosshair;
        readonly CrosshairLook xhLook = new CrosshairLook();
        static readonly string[][] XhColors =
        {
            new[] { "Green", "#3DDC84" }, new[] { "Red", "#FF2E4D" }, new[] { "Cyan", "#22D3EE" }, new[] { "Yellow", "#FACC15" },
            new[] { "Pink", "#FF4FD8" }, new[] { "White", "#FFFFFF" }, new[] { "Purple", "#8B7CFF" },
        };
        static readonly string[] XhStyles = { "cross", "crossdot", "dot", "circle", "t" };

        void WireCrosshair()
        {
            // load the saved look
            xhLook.Style = Settings.Get("xhStyle") ?? "cross";
            try { var c = Settings.Get("xhColor"); if (c != null) xhLook.Color = (Color)ColorConverter.ConvertFromString(c); } catch { }
            double v;
            if (double.TryParse(Settings.Get("xhSize"), System.Globalization.NumberStyles.Float, Inv, out v)) xhLook.Size = v;
            if (double.TryParse(Settings.Get("xhThick"), System.Globalization.NumberStyles.Float, Inv, out v)) xhLook.Thick = v;
            if (double.TryParse(Settings.Get("xhGap"), System.Globalization.NumberStyles.Float, Inv, out v)) xhLook.Gap = v;
            xhLook.Outline = Settings.Get("xhOutline") != "0";

            foreach (var st in XhStyles)
            {
                string s = st;
                E<Button>("XhStyle_" + s).Click += (o, e) => { xhLook.Style = s; Settings.Set("xhStyle", s); RefreshCrosshair(); };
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
                b.Click += (o, e) => { xhLook.Color = (Color)ColorConverter.ConvertFromString(hex); Settings.Set("xhColor", hex); RefreshCrosshair(); };
                list.Children.Add(b);
            }
            WireXhSlider("XhSize", "xhSize", xhLook.Size, x => xhLook.Size = x);
            WireXhSlider("XhThick", "xhThick", xhLook.Thick, x => xhLook.Thick = x);
            WireXhSlider("XhGap", "xhGap", xhLook.Gap, x => xhLook.Gap = x);
            var outline = E<ToggleButton>("XhOutline");
            outline.IsChecked = xhLook.Outline;
            outline.Checked += (o, e) => { xhLook.Outline = true; Settings.Set("xhOutline", "1"); RefreshCrosshair(); };
            outline.Unchecked += (o, e) => { xhLook.Outline = false; Settings.Set("xhOutline", "0"); RefreshCrosshair(); };

            var toggle = E<ToggleButton>("XhToggle");
            toggle.Click += (o, e) => SetCrosshair(toggle.IsChecked == true);
            RefreshCrosshair();
            if (Settings.Get("xhOn") == "1" && !selfTest) SetCrosshair(true);
        }

        void WireXhSlider(string name, string key, double start, Action<double> set)
        {
            var sl = E<Slider>(name);
            var val = E<TextBlock>(name + "Val");
            sl.Value = start; val.Text = ((int)Math.Round(start)).ToString();
            sl.ValueChanged += (o, e) => { double x = Math.Round(sl.Value); set(x); val.Text = ((int)x).ToString(); Settings.SetMem(key, x.ToString(Inv)); RefreshCrosshair(); };
            sl.PreviewMouseUp += (o, e) => Settings.Save();
        }

        void RefreshCrosshair()
        {
            xhLook.Draw(E<Canvas>("XhPreview"), 66, 66);
            foreach (var s in XhStyles) SetButtonActive("XhStyle_" + s, s == xhLook.Style);
            string hex = "#" + xhLook.Color.R.ToString("X2") + xhLook.Color.G.ToString("X2") + xhLook.Color.B.ToString("X2");
            foreach (Button b in E<WrapPanel>("XhColorList").Children)
                b.Style = (Style)win.FindResource(string.Equals((string)b.Tag, hex, StringComparison.OrdinalIgnoreCase) ? "Primary" : "Ghost");
            if (crosshair != null) crosshair.Apply(xhLook);
        }

        void SetCrosshair(bool on)
        {
            E<ToggleButton>("XhToggle").IsChecked = on;
            Settings.Set("xhOn", on ? "1" : "0");
            if (on)
            {
                if (crosshair == null) crosshair = new CrosshairWindow();
                crosshair.Apply(xhLook);
                crosshair.Show();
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
    }
}
