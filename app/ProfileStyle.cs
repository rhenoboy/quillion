// Quillion - how a profile is dressed up: avatar decoration, name style, effect, frame and nameplate.
// Everything is drawn here with lines and shapes, made for Quillion. There are no picture files, so it stays sharp and light.
// A style is a short text like "crown.chrome.snow.corners.birds.0a0a0c" and friends in the chat get only that text.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Pulse
{
    /// What someone picked. Unknown words are ignored, so an older Quillion never breaks on a newer style.
    class PfStyle
    {
        public string Deco = "", Name = "", Fx = "", Frame = "", Plate = "", Color2 = "";
        /// What others see: only with the server tag. Saved is what you picked, also while it rests.
        public static PfStyle Mine { get { return ServerTag.On ? Saved : new PfStyle(); } }
        public static PfStyle Saved
        {
            get { Func<string, string> g = k => Settings.Get(k) ?? ""; return new PfStyle { Deco = g("pfDeco"), Name = g("pfName"), Fx = g("pfFx"), Frame = g("pfFrame"), Plate = g("pfPlate"), Color2 = g("pfColor2") }; }
        }
        public static PfStyle Parse(string t)
        {
            var p = (t ?? "").Split('.'); var s = new PfStyle();
            if (p.Length != 6) return s;
            s.Deco = p[0]; s.Name = p[1]; s.Fx = p[2]; s.Frame = p[3]; s.Plate = p[4]; s.Color2 = Regex.IsMatch(p[5], "^[0-9a-fA-F]{6}$") ? "#" + p[5] : "";
            return s;
        }
        public override string ToString() { return string.Join(".", Deco, Name, Fx, Frame, Plate, Color2.TrimStart('#').ToLowerInvariant()); }
    }

    public partial class PulseApp
    {
        // id, name. The first one is always "nothing".
        static readonly string[][] PfDecos = { new[] { "", "None" }, new[] { "chrome", "Chrome ring" }, new[] { "crown", "Crown" }, new[] { "wings", "Wings" }, new[] { "spikes", "Spikes" }, new[] { "frames", "Frame line" }, new[] { "orbit", "Orbit" }, new[] { "blossom", "Blossom" }, new[] { "horns", "Horns" } };
        static readonly string[][] PfNameStyles = { new[] { "", "Normal" }, new[] { "chrome", "Chrome" }, new[] { "duo", "Two colours" }, new[] { "outline", "Outline" }, new[] { "block", "Block" }, new[] { "code", "Code" }, new[] { "script", "Written" }, new[] { "royal", "Royal" } };
        static readonly string[][] PfEffects = { new[] { "", "None" }, new[] { "snow", "Snow" }, new[] { "petals", "Petals" }, new[] { "blade", "Blade" }, new[] { "code", "Code" }, new[] { "sparks", "Sparks" }, new[] { "shine", "Shine" } };
        static readonly string[][] PfFrames = { new[] { "", "None" }, new[] { "line", "Line" }, new[] { "chrome", "Chrome" }, new[] { "twin", "Double" }, new[] { "corners", "Corners" }, new[] { "dash", "Dashes" }, new[] { "key", "Keycap" } };
        static readonly string[][] PfPlates = { new[] { "", "None" }, new[] { "duo", "Two colours" }, new[] { "birds", "Birds" }, new[] { "line", "Frame line" }, new[] { "code", "Code" }, new[] { "crown", "Crown" }, new[] { "blossom", "Blossom" } };
        // a whole look in one click: deco, name, effect, frame, plate, second colour, colour, banner
        static readonly string[][] PfSets =
        {
            new[] { "Owner", "crown", "chrome", "sparks", "chrome", "crown", "#0A0A0C", "#E8ECF1", "Line" }, new[] { "Dev", "frames", "code", "code", "corners", "code", "", "#6CB6FF", "Line" },
            new[] { "Angel", "wings", "royal", "snow", "line", "birds", "#2A2D33", "#E8ECF1", "Plain" }, new[] { "Samurai", "blossom", "script", "blade", "twin", "blossom", "#1A0F16", "#FF9AC8", "Plain" }, new[] { "Clean", "", "", "", "", "", "", null, null },
        };

        // ------------------------------------------------------------ drawing tools
        static double Rnd(int i) { double x = Math.Sin(i * 127.1 + 11.7) * 43758.5453; return x - Math.Floor(x); }
        static Brush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static LinearGradientBrush Metal(double angle)
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0.5 - Math.Cos(angle) / 2, 0.5 - Math.Sin(angle) / 2), EndPoint = new Point(0.5 + Math.Cos(angle) / 2, 0.5 + Math.Sin(angle) / 2) };
            foreach (var s in new[] { new object[] { "#5A626D", 0.0 }, new object[] { "#F7F9FB", 0.22 }, new object[] { "#9AA3AE", 0.42 }, new object[] { "#FFFFFF", 0.58 }, new object[] { "#6B7480", 0.8 }, new object[] { "#E3E7EC", 1.0 } }) g.GradientStops.Add(new GradientStop(Theme.C((string)s[0]), (double)s[1]));
            g.Freeze(); return g;
        }
        static void Add(DrawingGroup d, Brush fill, Brush line, double thick, Geometry g) { Pen p = null; if (line != null) { p = new Pen(line, thick) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); } d.Children.Add(new GeometryDrawing(fill, p, g)); }
        static Geometry Moved(string path, double x, double y, double scale, double angle)
        {
            var g = Geometry.Parse(path).Clone();
            var t = new TransformGroup(); t.Children.Add(new ScaleTransform(scale, scale)); t.Children.Add(new RotateTransform(angle)); t.Children.Add(new TranslateTransform(x, y));
            g.Transform = t; return g;
        }
        const string StarShape = "M0,-10 C1,-2 2,-1 10,0 C2,1 1,2 0,10 C-1,2 -2,1 -10,0 C-2,-1 -1,-2 0,-10 Z";
        const string CrownShape = "M-20,10 L-24,-9 L-12,0 L0,-16 L12,0 L24,-9 L20,10 Z";
        const string PetalShape = "M0,0 C-5,-4 -5,-11 -1.5,-13 L0,-11.5 L1.500,-13 C5,-11 5,-4 0,0 Z";
        const string BirdShape = "M-22,-6 C-16,-13 -8,-12 -2,-3 L0,0 L2,-4 C6,-14 15,-17 24,-13 C17,-11 12,-6 8,1 C5,6 1,7 -4,6 L-12,10 L-9,4 C-12,0 -16,-4 -22,-6 Z";
        const string FeatherShape = "M0,0 C10,-3 24,-12 30,-26 C18,-24 4,-14 0,0 Z";
        static void Flower(DrawingGroup d, double x, double y, double scale, Color c, double turn) { for (int i = 0; i < 5; i++) Add(d, Solid(i % 2 == 0 ? c : Theme.Lerp(c, Colors.White, 0.25)), null, 0, Moved(PetalShape, x, y, scale, turn + i * 72)); Add(d, Solid(Theme.C("#FFE9A8")), null, 0, new EllipseGeometry(new Point(x, y), 1.8 * scale, 1.8 * scale)); }

        // ------------------------------------------------------------ around the avatar
        /// One layer of a decoration, with how it moves: "" stands still.
        class Layer { public ImageSource Pic; public string Move; public Point Middle; public double Wait; }
        static readonly Dictionary<string, List<Layer>> pfLayers = new Dictionary<string, List<Layer>>(); // drawn once, used by every avatar that wears it

        static List<Layer> PfLayers(string id, Color c)
        {
            string key = id + c; List<Layer> l;
            if (pfLayers.TryGetValue(key, out l)) return l;
            if (pfLayers.Count > 60) pfLayers.Clear();
            l = new List<Layer>(); var mid = new Point(50, 50);
            // every layer is 140 x 140 around the middle of the avatar (a circle of 72), so nothing has to be measured
            Action<string, Point, double, Action<DrawingGroup>> put = (move, at, wait, draw) =>
            {
                var d = new DrawingGroup(); var all = new RectangleGeometry(new Rect(-20, -20, 140, 140)); d.Children.Add(new GeometryDrawing(Brushes.Transparent, null, all)); draw(d);
                d.ClipGeometry = all; var pic = new DrawingImage(d); pic.Freeze(); l.Add(new Layer { Pic = pic, Move = move, Middle = at, Wait = wait });
            };
            switch (id)
            {
                case "chrome":
                    put("spin", mid, 0, d => { Add(d, null, Metal(0.6), 4.5, new EllipseGeometry(mid, 38.5, 38.5)); Add(d, null, Metal(2.4), 1.6, new EllipseGeometry(mid, 44, 41, new RotateTransform(28, 50, 50))); });
                    put("back", mid, 0, d => Add(d, null, Metal(1.2), 1.2, new EllipseGeometry(mid, 41.5, 45, new RotateTransform(-20, 50, 50))));
                    put("twinkle", new Point(22, 16), 0, d => Add(d, Brushes.White, null, 0, Moved(StarShape, 22, 16, 0.95, 0))); put("twinkle", new Point(85, 74), 0.9, d => Add(d, Brushes.White, null, 0, Moved(StarShape, 85, 74, 0.65, 0))); put("twinkle", new Point(81, 18), 1.6, d => Add(d, Brushes.White, null, 0, Moved(StarShape, 81, 18, 0.45, 0)));
                    break;
                case "crown":
                    put("", mid, 0, d => Add(d, null, Metal(0.8), 2.6, new EllipseGeometry(mid, 37.3, 37.3)));
                    put("bob", new Point(36, 24), 0, d =>
                    {
                        Add(d, Metal(0.3), Solid(Theme.C("#2A3038")), 1, Moved(CrownShape, 31, 11, 1.06, -22));
                        foreach (var p in new[] { new Point(-24, -9), new Point(0, -16), new Point(24, -9) }) { var m = new TransformGroup(); m.Children.Add(new ScaleTransform(1.06, 1.06)); m.Children.Add(new RotateTransform(-22)); m.Children.Add(new TranslateTransform(31, 11)); Add(d, Brushes.White, Solid(Theme.C("#2A3038")), 0.6, new EllipseGeometry(m.Transform(p), 2.8, 2.8)); }
                        Add(d, Solid(c), null, 0, Moved("M0,-4 L3,0 L0,4 L-3,0 Z", 33, 16, 1.25, -22)); Add(d, Solid(c), null, 0, Moved("M0,-3 L2.2,0 L0,3 L-2.2,0 Z", 21, 20.5, 1.1, -22)); Add(d, Solid(c), null, 0, Moved("M0,-3 L2.2,0 L0,3 L-2.2,0 Z", 45, 11.2, 1.1, -22));
                    });
                    put("twinkle", new Point(47, -4), 0.6, d => Add(d, Brushes.White, null, 0, Moved(StarShape, 47, -4, 0.5, 0)));
                    break;
                case "wings":
                    foreach (int side in new[] { 1, -1 })
                        put(side > 0 ? "flap" : "flapback", new Point(side > 0 ? 80 : 20, 64), 0, d =>
                        {
                            for (int k = 0; k < 6; k++)
                            {
                                var t = new TransformGroup(); t.Children.Add(new ScaleTransform(1.02 - k * 0.11, 1.02 - k * 0.11)); t.Children.Add(new RotateTransform(-18 + k * 21)); t.Children.Add(new TranslateTransform(76 - k * 1.2, 50 + k * 5.2)); if (side < 0) t.Children.Add(new ScaleTransform(-1, 1, 50, 50));
                                var g = Geometry.Parse(FeatherShape).Clone(); g.Transform = t; Add(d, Solid(Theme.Lerp(Colors.White, Theme.C("#7C8592"), k * 0.13)), Solid(Theme.C("#2B3138")), 0.7, g);
                            }
                        });
                    put("", mid, 0, d => Add(d, null, Metal(1.5), 2.4, new EllipseGeometry(mid, 37.2, 37.2)));
                    break;
                case "spikes":
                    put("slow", mid, 0, d => { for (int k = 0; k < 28; k++) Add(d, k % 2 == 0 ? Metal(0.7) : Solid(Theme.C("#4B535E")), null, 0, Moved(k % 2 == 0 ? "M-3.6,0 L0,-12 L3.6,0 Z" : "M-2.8,0 L0,-7 L2.8,0 Z", 50 + Math.Sin(k * Math.PI / 14) * 36.5, 50 - Math.Cos(k * Math.PI / 14) * 36.5, 1, k * 360.0 / 28)); });
                    put("", mid, 0, d => Add(d, null, Metal(0.6), 3, new EllipseGeometry(mid, 37.4, 37.4)));
                    break;
                case "frames": // the frame time line, bent into a ring
                    put("slow", mid, 0, d =>
                    {
                        var f = new StreamGeometry();
                        using (var w = f.Open()) for (int k = 0; k < 120; k++) { double a = k * Math.PI / 60, calm = Math.Pow(Math.Max(0, Math.Sin(a / 2)), 3), q = 41 + (Rnd(k) - 0.5) * 13 * calm; var p = new Point(50 + Math.Cos(a) * q, 50 + Math.Sin(a) * q); if (k == 0) w.BeginFigure(p, false, true); else w.LineTo(p, true, true); }
                        Add(d, null, Solid(c), 2.4, f);
                    });
                    break;
                case "orbit":
                    put("", mid, 0, d => Add(d, null, Solid(Color.FromArgb(0x70, c.R, c.G, c.B)), 1.2, new EllipseGeometry(mid, 43, 43)));
                    put("spin", mid, 0, d => { Add(d, Solid(c), null, 0, new EllipseGeometry(new Point(93, 50), 4.2, 4.2)); Add(d, Solid(c), null, 0, new EllipseGeometry(new Point(28.5, 12.8), 1.8, 1.8)); });
                    put("back", mid, 0, d => Add(d, Brushes.White, null, 0, new EllipseGeometry(new Point(28.5, 87.2), 2.6, 2.6)));
                    break;
                case "blossom":
                    var pink = Theme.C("#FF9AC8");
                    put("sway", new Point(14, 74), 0, d => { Add(d, null, Solid(Theme.C("#4A3B37")), 2.6, Geometry.Parse("M14,74 C6,52 10,28 30,14 C40,8 52,7 62,10")); Add(d, null, Solid(Theme.C("#4A3B37")), 1.6, Geometry.Parse("M12,44 C6,40 4,34 4,28 M34,12 C34,7 37,4 41,2")); Flower(d, 14, 40, 0.75, pink, 10); Flower(d, 30, 14, 0.95, pink, 40); Flower(d, 47, 8, 0.6, pink, 0); Flower(d, 12, 62, 0.55, pink, 25); });
                    put("swayback", new Point(80, 78), 0.7, d => { Add(d, null, Solid(Theme.C("#4A3B37")), 1.6, Geometry.Parse("M88,64 C86,76 78,86 66,90")); Flower(d, 86, 70, 0.7, pink, 15); Flower(d, 74, 86, 0.5, pink, 50); });
                    put("drop", new Point(30, 14), 0, d => Add(d, Solid(Theme.Lerp(pink, Colors.White, 0.3)), null, 0, Moved(PetalShape, 30, 18, 0.6, 30)));
                    break;
                case "horns":
                    put("", mid, 0, d =>
                    {
                        foreach (int side in new[] { 1, -1 }) { var g = Geometry.Parse("M66,20 C76,14 82,6 80,-4 C92,6 92,24 80,33 Z").Clone(); if (side < 0) g.Transform = new ScaleTransform(-1, 1, 50, 50); Add(d, new LinearGradientBrush(Theme.Lerp(c, Colors.White, 0.35), Theme.Lerp(c, Colors.Black, 0.6), 90), Solid(Theme.Lerp(c, Colors.Black, 0.75)), 1, g); }
                        Add(d, null, Solid(Theme.Lerp(c, Colors.Black, 0.35)), 3, new EllipseGeometry(mid, 37.4, 37.4));
                    });
                    put("glow", mid, 0, d => Add(d, null, Solid(Theme.Lerp(c, Colors.White, 0.25)), 2, new EllipseGeometry(mid, 38.6, 38.6)));
                    break;
            }
            return pfLayers[key] = l;
        }

        /// Lies on top of the avatar and never moves anything next to it.
        FrameworkElement PfDeco(string id, double avatar, Color c, bool moves)
        {
            var l = PfLayers(id, c); if (l.Count == 0) return null;
            double k = avatar / 72, size = 140 * k, edge = -(size - avatar) / 2;
            var all = new Grid { Width = avatar, Height = avatar, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            foreach (var x in l)
            {
                var img = new Image { Source = x.Pic, Width = size, Height = size, Stretch = Stretch.Fill, Margin = new Thickness(edge) };
                all.Children.Add(img); if (moves && x.Move != "") PfMove(img, x, k);
            }
            return all;
        }

        static void PfMove(Image img, Layer x, double k)
        {
            double cx = (x.Middle.X + 20) * k, cy = (x.Middle.Y + 20) * k;
            Func<double, double, double, DoubleAnimation> swing = (from, to, secs) => { var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(secs)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-x.Wait), EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }; Timeline.SetDesiredFrameRate(a, 30); return a; };
            switch (x.Move)
            {
                case "spin": case "back": case "slow": { var t = new RotateTransform(0, cx, cy); img.RenderTransform = t; t.BeginAnimation(RotateTransform.AngleProperty, Forever(0, x.Move == "back" ? -360 : 360, x.Move == "slow" ? 40 : x.Move == "back" ? 17 : 12, 0)); break; }
                case "flap": case "flapback": { double s = x.Move == "flap" ? 1 : -1; var t = new RotateTransform(0, cx, cy); img.RenderTransform = t; t.BeginAnimation(RotateTransform.AngleProperty, swing(-5 * s, 8 * s, 1.7)); break; }
                case "sway": case "swayback": { double s = x.Move == "sway" ? 1 : -1; var t = new RotateTransform(0, cx, cy); img.RenderTransform = t; t.BeginAnimation(RotateTransform.AngleProperty, swing(-2.2 * s, 2.2 * s, 2.6)); break; }
                case "bob": { var g = new TransformGroup(); var t = new RotateTransform(0, cx, cy); var m = new TranslateTransform(); g.Children.Add(t); g.Children.Add(m); img.RenderTransform = g; t.BeginAnimation(RotateTransform.AngleProperty, swing(-3, 3, 2.2)); m.BeginAnimation(TranslateTransform.YProperty, swing(0.6 * k, -2.2 * k, 1.6)); break; }
                case "twinkle": { var t = new ScaleTransform(1, 1, cx, cy); img.RenderTransform = t; t.BeginAnimation(ScaleTransform.ScaleXProperty, swing(0.25, 1.15, 1.1)); t.BeginAnimation(ScaleTransform.ScaleYProperty, swing(0.25, 1.15, 1.1)); img.BeginAnimation(UIElement.OpacityProperty, swing(0.15, 1, 1.1)); break; }
                case "glow": img.BeginAnimation(UIElement.OpacityProperty, swing(0.1, 1, 1.3)); break;
                case "drop": { var m = new TranslateTransform(); img.RenderTransform = m; m.BeginAnimation(TranslateTransform.YProperty, Forever(0, 78 * k, 4.5, 0)); m.BeginAnimation(TranslateTransform.XProperty, swing(-5 * k, 5 * k, 1.2)); var f = Forever(1, 0, 4.5, 0); f.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }; img.BeginAnimation(UIElement.OpacityProperty, f); break; }
            }
        }

        static DoubleAnimation Forever(double from, double to, double seconds, double ahead)
        {
            var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds)) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-ahead) };
            Timeline.SetDesiredFrameRate(a, 30); return a;
        }

        // ------------------------------------------------------------ the name
        static string PfFont(string id) { return id == "block" ? "Impact, Segoe UI Black" : id == "code" ? "Cascadia Mono, Consolas" : id == "script" ? "Segoe Script, Segoe Print" : id == "royal" ? "Georgia, Times New Roman" : "Segoe UI Variable Display, Segoe UI"; }
        static Brush PfNameBrush(string id, Color c, Color c2)
        {
            if (id == "chrome") { var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) }; foreach (var s in new[] { new object[] { "#FFFFFF", 0.1 }, new object[] { "#C9D0D8", 0.45 }, new object[] { "#7D8793", 0.54 }, new object[] { "#F4F6F8", 0.72 }, new object[] { "#AEB6C0", 1.0 } }) g.GradientStops.Add(new GradientStop(Theme.C((string)s[0]), (double)s[1])); g.Freeze(); return g; }
            if (id == "duo") { var g = new LinearGradientBrush(PfReadable(c), PfReadable(c2), 0); g.Freeze(); return g; }
            if (id == "code") return Solid(PfReadable(c));
            return Solid(Theme.C("#F2F4F7"));
        }
        /// For the menu and the chat: the same letters and colour, on one line.
        void PfDressName(TextBlock t, PfStyle s, Color c)
        {
            if (s.Name == "" || s.Name == "outline") { t.ClearValue(TextBlock.FontFamilyProperty); Themed(t, TextBlock.ForegroundProperty, "Text"); return; }
            t.FontFamily = new FontFamily(PfFont(s.Name));
            if ((s.Name == "chrome" || s.Name == "duo" || s.Name == "code") && !Theme.IsLight(Theme.Look)) t.Foreground = PfNameBrush(s.Name, c, PfSecond(s, c)); else Themed(t, TextBlock.ForegroundProperty, "Text");
        }
        static Color PfSecond(PfStyle s, Color c) { Color x; return s.Color2 != "" && Theme.TryParse(s.Color2, out x) ? x : Theme.Lerp(c, Colors.White, 0.65); }

        static FrameworkElement PfNameBlock(string name, PfStyle s, double size, Color c, double top, bool moves = false)
        {
            if (moves && (s.Name == "chrome" || s.Name == "duo"))
            {
                var el = (TextBlock)PfNameBlock(name, s, size, c, top); Color a = PfReadable(c), b = PfReadable(PfSecond(s, c));
                var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, s.Name == "chrome" ? 0.35 : 0), SpreadMethod = GradientSpreadMethod.Repeat };
                if (s.Name == "chrome") foreach (var q in new[] { new object[] { "#AEB6C0", 0.0 }, new object[] { "#E9EDF1", 0.2 }, new object[] { "#B9C1CB", 0.42 }, new object[] { "#FFFFFF", 0.5 }, new object[] { "#B9C1CB", 0.58 }, new object[] { "#E9EDF1", 0.8 }, new object[] { "#AEB6C0", 1.0 } }) g.GradientStops.Add(new GradientStop(Theme.C((string)q[0]), (double)q[1]));
                else { g.GradientStops.Add(new GradientStop(a, 0)); g.GradientStops.Add(new GradientStop(b, 0.5)); g.GradientStops.Add(new GradientStop(a, 1)); }
                var run = new TranslateTransform(); g.RelativeTransform = run; run.BeginAnimation(TranslateTransform.XProperty, Forever(0, 1, s.Name == "chrome" ? 4 : 6, 0)); el.Foreground = g; return el;
            }
            if (s.Name == "outline") // letters you can look through
            {
                var ft = new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(PfFont("")), FontStyles.Normal, FontWeights.Black, FontStretches.Normal), size * 1.06, Brushes.White) { MaxTextWidth = 330 };
                var g = ft.BuildGeometry(new Point(0, 0)); g.Freeze();
                return new Path { Data = g, Stroke = Solid(Theme.C("#F2F4F7")), StrokeThickness = size / 19, StrokeLineJoin = PenLineJoin.Round, Margin = new Thickness(0, top, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            }
            var t = new TextBlock { Text = s.Name == "code" ? "<" + name + " />" : name, FontFamily = new FontFamily(PfFont(s.Name)), FontSize = s.Name == "code" ? size * 0.86 : s.Name == "block" ? size * 1.12 : size, FontWeight = s.Name == "block" || s.Name == "script" ? FontWeights.Normal : s.Name == "chrome" ? FontWeights.Bold : FontWeights.SemiBold, Foreground = PfNameBrush(s.Name, c, PfSecond(s, c)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            return t;
        }

        // ------------------------------------------------------------ effects over the card
        Canvas PfEffect(string id, double w, double h, Color c, bool moves, int count)
        {
            if (id == "" || PfEffects.All(x => x[0] != id)) return null;
            var all = new Canvas { IsHitTestVisible = false, Width = w, Height = h, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            double k = Math.Min(1, w / 380);
            if (id == "shine")
            {
                var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) }; g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0)); g.GradientStops.Add(new GradientStop(Color.FromArgb(0x38, 255, 255, 255), 0.5)); g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
                var r = new Rectangle { Width = w * 0.38, Height = h * 1.6, Fill = g }; var t = new TranslateTransform(w * 0.42, 0); var tg = new TransformGroup(); tg.Children.Add(new RotateTransform(18)); tg.Children.Add(t); r.RenderTransform = tg; Canvas.SetTop(r, -h * 0.25); all.Children.Add(r);
                if (moves) t.BeginAnimation(TranslateTransform.XProperty, Forever(-w * 0.6, w * 2.6, 5, 1)); return all;
            }
            if (id == "blade") // a sword that leans on the card, with petals
            {
                var d = new DrawingGroup();
                Add(d, Metal(0), Solid(Theme.C("#2B3138")), 0.7, Geometry.Parse("M0,0 C5,40 7,120 3,196 L-5,196 C-3,120 -5,44 0,0 Z")); Add(d, null, Solid(Color.FromArgb(0xAA, 0x5A, 0x62, 0x6D)), 0.8, Geometry.Parse("M1,10 C4,60 4,130 0,194"));
                Add(d, Solid(Theme.C("#C9A45C")), Solid(Theme.C("#3A2E18")), 0.8, new EllipseGeometry(new Point(-1, 199), 13, 4)); Add(d, Solid(Theme.C("#17191D")), Solid(Theme.C("#3A3F47")), 0.8, Geometry.Parse("M-6,203 L4,203 L6,262 L-6,262 Z"));
                for (int i = 0; i < 6; i++) Add(d, null, Solid(c), 1.4, Geometry.Parse("M-5," + (208 + i * 9) + " L5," + (214 + i * 9) + " M5," + (208 + i * 9) + " L-5," + (214 + i * 9))); d.Freeze();
                var blade = new Image { Source = new DrawingImage(d), Height = h * 0.86, Opacity = 0.92, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(12) }; Canvas.SetLeft(blade, w * 0.845 - h * 0.022); Canvas.SetTop(blade, h * 0.07); all.Children.Add(blade);
            }
            for (int i = 0; i < count; i++)
            {
                double sz = (0.6 + Rnd(i + 40) * 0.8) * k, x = Rnd(i) * w, secs = 7 + Rnd(i + 80) * 8, at = Rnd(i + 120); bool up = id == "sparks"; FrameworkElement e;
                if (id == "petals" || id == "blade") e = new Path { Data = Geometry.Parse(PetalShape), Fill = Solid(Theme.Lerp(Theme.C("#FF9AC8"), Colors.White, Rnd(i + 9) * 0.5)), Opacity = 0.85 };
                else if (id == "code") { e = new TextBlock { Text = new[] { "01", "{ }", "if", "</>", "10", "=>", "++", "();" }[i % 8], FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 13 * Math.Max(0.6, k), Foreground = Solid(PfReadable(c)), Opacity = 0.18 + Rnd(i + 5) * 0.3 }; secs *= 0.8; }
                else e = new Ellipse { Width = (up ? 4 : 5) * sz, Height = (up ? 4 : 5) * sz, Fill = up && i % 3 != 0 ? Solid(PfReadable(c)) : Brushes.White, Opacity = 0.35 + Rnd(i + 5) * 0.5 };
                double from = up ? h + 14 : -24, to = up ? -14 : h + 24; var fall = new TranslateTransform(0, from + (to - from) * at); var t = new TransformGroup(); var spin = new RotateTransform(Rnd(i + 33) * 360);
                if (id == "petals" || id == "blade") { t.Children.Add(new ScaleTransform(sz, sz)); t.Children.Add(spin); if (moves) spin.BeginAnimation(RotateTransform.AngleProperty, Forever(spin.Angle, spin.Angle + 360, secs * 0.7, 0)); }
                t.Children.Add(fall); e.RenderTransform = t; Canvas.SetLeft(e, x); all.Children.Add(e);
                if (!moves) continue;
                fall.BeginAnimation(TranslateTransform.YProperty, Forever(from, to, secs, secs * at));
                var side = new DoubleAnimation(-12, 12, TimeSpan.FromSeconds(2.5 + Rnd(i + 60) * 2)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }; Timeline.SetDesiredFrameRate(side, 30); if (id != "code") fall.BeginAnimation(TranslateTransform.XProperty, side);
            }
            return all;
        }

        // ------------------------------------------------------------ the frame
        static UIElement PfFrame(string id, double r, double scale, Color c, Color c2, bool moves)
        {
            var light = PfReadable(c); Func<Brush, double, double, Border> ring = (b, t, m) => new Border { BorderBrush = b, BorderThickness = new Thickness(t * scale), CornerRadius = new CornerRadius(Math.Max(0, r - m * scale)), Margin = new Thickness(m * scale), IsHitTestVisible = false };
            switch (id)
            {
                case "line": return ring(Solid(light), 3, 0);
                case "chrome": { var m = Metal(0.75); if (moves) { m = m.Clone(); var t = new RotateTransform(0, 0.5, 0.5); m.RelativeTransform = t; t.BeginAnimation(RotateTransform.AngleProperty, Forever(0, 360, 9, 0)); } return ring(m, 5, 0); }
                case "twin": { var g = new Grid { IsHitTestVisible = false }; g.Children.Add(ring(Solid(light), 3, 0)); g.Children.Add(ring(Solid(PfReadable(c2)), 1.3, 7)); return g; }
                case "dash": var dash = new Rectangle { Stroke = Solid(light), StrokeThickness = 3 * scale, RadiusX = r, RadiusY = r, StrokeDashArray = new DoubleCollection { 4, 3 }, StrokeDashCap = PenLineCap.Round, Margin = new Thickness(1.5 * scale), IsHitTestVisible = false }; if (moves) dash.BeginAnimation(Shape.StrokeDashOffsetProperty, Forever(0, -14, 2.4, 0)); return dash;
                case "key": { var b = ring(Solid(Theme.Lerp(light, Colors.Black, 0.25)), 3, 0); b.BorderThickness = new Thickness(3 * scale, 3 * scale, 3 * scale, 12 * scale); return b; }
                case "corners":
                    {
                        var g = new Grid { IsHitTestVisible = false, Margin = new Thickness(9 * scale) };
                        foreach (var a in new[] { HorizontalAlignment.Left, HorizontalAlignment.Right }) foreach (var v in new[] { VerticalAlignment.Top, VerticalAlignment.Bottom })
                            g.Children.Add(new Border { Width = 34 * scale, Height = 34 * scale, HorizontalAlignment = a, VerticalAlignment = v, BorderBrush = Solid(light), BorderThickness = new Thickness(a == HorizontalAlignment.Left ? 3 * scale : 0, v == VerticalAlignment.Top ? 3 * scale : 0, a == HorizontalAlignment.Right ? 3 * scale : 0, v == VerticalAlignment.Bottom ? 3 * scale : 0) });
                        if (moves) { var a = new DoubleAnimation(0.45, 1, TimeSpan.FromSeconds(1.4)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }; Timeline.SetDesiredFrameRate(a, 20); g.BeginAnimation(UIElement.OpacityProperty, a); }
                        return g;
                    }
            }
            return null;
        }

        // ------------------------------------------------------------ the nameplate: behind your name in the menu and in the chat
        static Brush PfPlate(string id, Color c, Color c2)
        {
            if (id == "" || PfPlates.All(x => x[0] != id)) return null;
            var d = new DrawingGroup(); var dark = Theme.Lerp(c, Theme.C("#0C0F12"), 0.86); var all = new RectangleGeometry(new Rect(0, 0, 220, 58));
            var g = new LinearGradientBrush(dark, Theme.Lerp(id == "duo" ? c2 : c, Theme.C("#0C0F12"), id == "duo" ? 0.45 : 0.62), 0); d.Children.Add(new GeometryDrawing(g, null, all));
            Color light = PfReadable(c); Func<byte, Brush> tint = a => Solid(Color.FromArgb(a, light.R, light.G, light.B));
            if (id == "birds") { Add(d, Solid(Color.FromArgb(0x66, 0xE8, 0xEC, 0xF1)), null, 0, new EllipseGeometry(new Point(168, 27), 21, 21)); var b = Solid(Theme.C("#07090B")); Add(d, b, null, 0, Moved(BirdShape, 164, 26, 0.95, -8)); Add(d, b, null, 0, Moved(BirdShape, 203, 13, 0.55, 6)); Add(d, b, null, 0, Moved(BirdShape, 128, 42, 0.45, -14)); }
            else if (id == "line") Add(d, null, tint(0xB0), 2, Geometry.Parse("M90,42 L104,41 L112,36 L118,45 L125,22 L133,49 L140,14 L148,47 L155,27 L162,43 L170,36 L178,40 L188,38 L220,38"));
            else if (id == "crown") { Add(d, Metal(0.4), Solid(Theme.C("#14171C")), 1, Moved(CrownShape, 186, 34, 0.95, 10)); Add(d, Solid(light), null, 0, Moved("M0,-4 L3,0 L0,4 L-3,0 Z", 185.5, 37, 1, 10)); Add(d, Solid(Color.FromArgb(0xCC, 255, 255, 255)), null, 0, Moved(StarShape, 148, 16, 0.5, 0)); Add(d, Solid(Color.FromArgb(0x99, 255, 255, 255)), null, 0, Moved(StarShape, 160, 45, 0.3, 0)); }
            else if (id == "blossom") { Add(d, null, Solid(Theme.C("#5A4843")), 2.4, Geometry.Parse("M222,6 C196,12 176,22 150,20 M196,13 C190,26 178,36 168,42")); var p = Theme.C("#FF9AC8"); Flower(d, 190, 16, 0.9, p, 20); Flower(d, 168, 41, 0.7, p, 0); Flower(d, 152, 20, 0.6, p, 40); Flower(d, 210, 34, 0.5, p, 10); }
            else if (id == "code") { double y = 6; foreach (var t in new[] { "if (owner) build();", "while (true) improve();", "return moreFps;" }) { d.Children.Add(new GeometryDrawing(tint(0x62), null, new FormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Consolas"), 11.5, Brushes.White).BuildGeometry(new Point(96, y)))); y += 16; } }
            d.ClipGeometry = all; var br = new DrawingBrush(d) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Right, AlignmentY = AlignmentY.Center }; br.Freeze(); return br;
        }

        // ------------------------------------------------------------ picking it
        void PfStyleEditors(Panel to)
        {
            var p = PfSection(to, "Dress it up");
            TagNote(p);
            var sets = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (var x in PfSets)
            {
                var set = x; var b = TeamButton(set[0], "Ghost", z =>
                {
                    if (TagLocked()) return;
                    var keys = new[] { "pfDeco", "pfName", "pfFx", "pfFrame", "pfPlate", "pfColor2", "pfColor", "pfBanner" };
                    for (int i = 0; i < keys.Length; i++) if (set[i + 1] != null && !(keys[i] == "pfBanner" && S("pfBanner", "") == "Picture")) Settings.SetMem(keys[i], set[i + 1] == "" ? null : set[i + 1]); // your own banner picture stays
                    PfSet("pfDeco", set[1]); PfSide(); PfEditors(); PfPop();
                });
                if (!ServerTag.On) b.Opacity = .45; AutomationProperties.SetName(b, "Look " + set[0]); b.Margin = new Thickness(0, 0, 8, 8); b.Padding = new Thickness(16, 8, 16, 8); sets.Children.Add(b);
            }
            p.Children.Add(sets);
            PfTiles(p, "Avatar decoration", "pfDeco", PfDecos, (id, c, c2, go) => { var g = new Grid { Width = 40, Height = 40 }; g.Children.Add(PfFaceDot(40, c)); var d = PfDeco(id, 40, c, go); if (d != null) g.Children.Add(d); return g; });
            PfTiles(p, "Name style", "pfName", PfNameStyles, (id, c, c2, go) => new Viewbox { MaxWidth = 78, MaxHeight = 30, StretchDirection = StretchDirection.DownOnly, Child = PfNameBlock(S("avatarDisplay", "Gamer"), new PfStyle { Name = id, Color2 = PfStyle.Mine.Color2 }, 19, c, 0, go) });
            PfTiles(p, "Nameplate", "pfPlate", PfPlates, (id, c, c2, go) => new Border { Width = 82, Height = 26, CornerRadius = new CornerRadius(5), Background = PfPlate(id, c, c2) ?? Solid(Theme.C("#262D36")) });
            PfTiles(p, "Effect", "pfFx", PfEffects, (id, c, c2, go) => { var g = new Grid { Width = 42, Height = 52, ClipToBounds = true, Background = Solid(Theme.C("#14171C")) }; g.Children.Add(new Border { Height = 14, VerticalAlignment = VerticalAlignment.Top, Background = Solid(c) }); var e = PfEffect(id, 42, 52, c, go, 9); if (e != null) g.Children.Add(e); return g; });
            PfTiles(p, "Frame", "pfFrame", PfFrames, (id, c, c2, go) => { var g = new Grid { Width = 48, Height = 52 }; g.Children.Add(new Border { CornerRadius = new CornerRadius(6), Background = Solid(Theme.C("#14171C")) }); var f = PfFrame(id, 6, 0.55, c, c2, go); if (f != null) g.Children.Add(f); return g; });
        }
        static FrameworkElement PfFaceDotShape(double size, Brush fill) { return new Ellipse { Width = size, Height = size, Fill = fill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; }
        FrameworkElement PfFaceDot(double size, Color c) { return PfFaceDotShape(size, avatarImg != null ? (Brush)new ImageBrush(avatarImg) { Stretch = Stretch.UniformToFill } : Solid(Theme.Lerp(c, Colors.Black, 0.35))); }

        /// A row of small real previews. One click puts it on the card.
        void PfTiles(Panel to, string title, string key, string[][] list, Func<string, Color, Color, bool, FrameworkElement> draw)
        {
            to.Children.Add(TeamText(title, "Small", 16));
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; var c = Theme.C(PfColor); var c2 = PfSecond(PfStyle.Mine, c);
            Action mark = () => { foreach (var b in row.Children.OfType<Button>()) { bool on = ServerTag.On && (string)b.Tag == S(key, ""); var first = ((StackPanel)b.Content).Children[0]; var box = first as Border ?? (Border)((Grid)first).Children[0]; if (on) Themed(box, Border.BorderBrushProperty, "Accent"); else box.BorderBrush = Brushes.Transparent; } };
            foreach (var x in list)
            {
                string id = x[0]; var pic = draw(id, c, c2, false); pic.HorizontalAlignment = HorizontalAlignment.Center; pic.VerticalAlignment = VerticalAlignment.Center;
                var box = new Border { Width = 96, Height = 72, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2), Background = Solid(Theme.C("#0F1216")), Child = pic };
                var s = new StackPanel(); if (!ServerTag.On && id != "") { box.Opacity = .38; var g = new Grid(); g.Children.Add(box); var lk = new TextBlock { Text = "\uE72E", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 13, Foreground = Brushes.White, Margin = new Thickness(0, 5, 7, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top }; g.Children.Add(lk); s.Children.Add(g); } else s.Children.Add(box); var n = TeamText(x[1], "Small", 4); n.FontSize = 11.5; n.HorizontalAlignment = HorizontalAlignment.Center; s.Children.Add(n);
                var b = new Button { Style = (Style)win.FindResource("Bare"), Content = s, Tag = id, Margin = new Thickness(0, 0, 8, 10) }; AutomationProperties.SetName(b, title + ": " + x[1]);
                b.Click += (o, e) => { if (TagLocked()) return; PfSet(key, id); mark(); PfSide(); PfPop(); }; row.Children.Add(b);
                if (id == "" || !Motion) continue;
                Action<bool> live = on => { var n2 = draw(id, c, c2, on); n2.HorizontalAlignment = HorizontalAlignment.Center; n2.VerticalAlignment = VerticalAlignment.Center; box.Child = n2; };
                b.MouseEnter += (o, e) => live(true); b.MouseLeave += (o, e) => live(false);
            }
            mark(); to.Children.Add(row);
        }

        /// The card gives a tiny push when something new is put on.
        void PfPop()
        {
            if (!Motion || pfCard == null) return;
            var t = pfCard.RenderTransform as ScaleTransform; if (t == null) { t = new ScaleTransform(1, 1); pfCard.RenderTransformOrigin = new Point(0.5, 0.5); pfCard.RenderTransform = t; }
            var a = new DoubleAnimation(0.975, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut } }; t.BeginAnimation(ScaleTransform.ScaleXProperty, a); t.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }

        // ------------------------------------------------------------ your own place in the menu
        void PfSide()
        {
            var s = PfStyle.Mine; var c = Theme.C(PfColor); var box = E<Grid>("SideDeco"); if (box == null) return; HomeCard();
            box.Children.Clear(); var d = PfDeco(s.Deco, 38, c, false); if (d != null) box.Children.Add(d);
            var card = E<Border>("ProfileCard"); var plate = (layoutMode == "Sidebar" || layoutMode == "Right") ? PfPlate(s.Plate, c, PfSecond(s, c)) : null;
            if (plate != null) card.Background = plate; else card.SetResourceReference(Border.BackgroundProperty, "Inset");
            var n = E<TextBlock>("SideName"); PfDressName(n, s, c); var sub = E<TextBlock>("SideSub"); n.MaxWidth = sub.MaxWidth = plate != null && s.Plate != "duo" ? 98 : 150; // the drawing on the right stays free
            if (plate != null) { if (s.Name == "" || s.Name == "outline" || Theme.IsLight(Theme.Look)) n.Foreground = Brushes.White; sub.Foreground = Solid(Theme.C("#C4CBD4")); } else Themed(sub, TextBlock.ForegroundProperty, "Muted");
        }
    }
}
