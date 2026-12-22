// Christmas inside Quillion: six styles, their decoration at the top of the window, and the Christmas card in Settings.
// A style never writes over your own look and colour: it is only laid over them. Switch it off and everything is as it was.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Pulse
{
    class XmasStyle
    {
        public string Id, Name, About, A1, A2, Base; public string[] Bulbs;
        public static readonly XmasStyle[] All =
        {
            new XmasStyle { Id = "classic", Name = "Classic", About = "Red, green and gold", A1 = "#FF5A5F", A2 = "#2E9E5B", Base = "#0D1D16", Bulbs = new[] { "#FF4A4A", "#4CD97B", "#FFC83D" } },
            new XmasStyle { Id = "winter", Name = "Winter white", About = "Ice blue and snowflakes", A1 = "#BFE6FF", A2 = "#6FB4E8", Base = "#142A40", Bulbs = new[] { "#FFFFFF", "#9AD8FF" } },
            new XmasStyle { Id = "cosy", Name = "Cosy evening", About = "Dark with warm lights", A1 = "#FFC27A", A2 = "#D9782F", Base = "#1A120E", Bulbs = new[] { "#FFD9A0" } },
            new XmasStyle { Id = "aurora", Name = "Northern lights", About = "A quiet night, green and purple", A1 = "#5FE3B0", A2 = "#8B7CFF", Base = "#0A1526", Bulbs = new[] { "#5FE3B0", "#8B7CFF", "#7FC4FF" } },
            new XmasStyle { Id = "ginger", Name = "Gingerbread", About = "Biscuit, icing and sweets", A1 = "#FFB38A", A2 = "#C8693B", Base = "#26170F", Bulbs = new[] { "#FF7A8A", "#8FE3C0", "#FFE08A" } },
            new XmasStyle { Id = "candy", Name = "Candy cane", About = "Red and white stripes", A1 = "#FF6B81", A2 = "#C22B45", Base = "#220E15", Bulbs = new[] { "#FF5468", "#FFFFFF" } },
        };
        public static XmasStyle Of(string id) { return All.FirstOrDefault(s => s.Id == id) ?? All[0]; }

        const string Surfaces = "Base Side Bar CardBg CardBorder Inset Line GhostBg GhostBorder GhostHover GhostPressed NavHover Track HeroBg HeroBorder HeroTrack NavActive TabPillBg TabPillLine RowLine";
        /// The calm look, with every surface moved to the colour of the style. Text and buttons keep their contrast.
        public void Fill(ResourceDictionary r, bool sharp)
        {
            Color a1 = Theme.C(A1), a2 = Theme.C(A2), to = Theme.C(Base), from = Theme.C("#101317"); Theme.Fill(r, "Quillion", a1, a2, sharp);
            foreach (string k in Surfaces.Split(' ')) { var b = r[k] as SolidColorBrush; if (b == null || b.Color.A == 0) continue; var c = b.Color; var n = new SolidColorBrush(Color.FromArgb(c.A, Move(c.R, to.R - from.R), Move(c.G, to.G - from.G), Move(c.B, to.B - from.B))); n.Freeze(); r[k] = n; }
            var sub = new SolidColorBrush(Theme.Lerp(Theme.C("#C3CBD6"), a1, .10)); sub.Freeze(); r["SubText"] = sub; var mut = new SolidColorBrush(Theme.Lerp(Theme.C("#A2ACB9"), a1, .10)); mut.Freeze(); r["Muted"] = mut;
            Color dark = Theme.C("#10151A"); double lum = Theme.Luma(a1); var on = new SolidColorBrush(lum > .36 ? dark : Colors.White); on.Freeze(); r["OnAccent"] = on; // the words on a coloured button
        }
        static byte Move(byte v, int by) { return (byte)Math.Max(0, Math.Min(255, v + by)); }
    }

    /// The decoration at the top of the window: a string of lights, and something of the style itself. It lets every click through.
    class XmasDecor : FrameworkElement
    {
        XmasStyle style; int tick; readonly bool small;
        public XmasDecor(XmasStyle s, bool preview) { style = s; small = preview; IsHitTestVisible = false; }
        public void Next() { tick++; InvalidateVisual(); }
        static Brush B(string hex, double a) { var b = new SolidColorBrush(Theme.C(hex)) { Opacity = a }; b.Freeze(); return b; }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 20 || h < 10) return;
            if (small) d.DrawRoundedRectangle(B(style.Base, 1), null, new Rect(0, 0, w, h), 6, 6);
            var wave = new StreamGeometry(); double deep = small ? 5 : 7;
            if (style.Id == "aurora") { var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) }; g.GradientStops.Add(new GradientStop(Theme.A(Theme.C("#5FE3B0"), 70), 0)); g.GradientStops.Add(new GradientStop(Theme.A(Theme.C("#8B7CFF"), 34), .45)); g.GradientStops.Add(new GradientStop(Theme.A(Theme.C("#8B7CFF"), 0), 1)); g.Freeze(); d.DrawRoundedRectangle(g, null, new Rect(0, 0, w, small ? h : Math.Min(h, 74)), small ? 6 : 0, small ? 6 : 0); }
            else if (style.Id == "candy") { d.PushClip(new RectangleGeometry(new Rect(0, 0, w, deep), small ? 3 : 0, small ? 3 : 0)); d.DrawRectangle(B("#FFFFFF", .92), null, new Rect(0, 0, w, deep)); var red = new Pen(B("#E8394F", 1), 6); red.Freeze(); for (double x = -deep; x < w + deep; x += 16) d.DrawLine(red, new Point(x, deep + 2), new Point(x + deep + 4, -2)); d.Pop(); }
            else if (style.Id != "cosy")
            {
                // snow, or icing with drips
                bool ice = style.Id == "ginger"; using (var c = wave.Open()) { c.BeginFigure(new Point(0, 0), true, true); c.LineTo(new Point(w, 0), false, false); for (double x = w; x >= 0; x -= 6) { double y = ice ? 4 + 4 * Math.Pow(Math.Abs(Math.Sin(x / 19)), 3) : 4 + 1.8 * Math.Sin(x / 31) + 1.3 * Math.Sin(x / 12); c.LineTo(new Point(x, y * deep / 7), false, true); } } wave.Freeze(); d.DrawGeometry(B(ice ? "#FFF6EC" : "#F4FAFF", .93), null, wave);
            }
            if (style.Id == "winter") { var p = new Pen(B("#DDF1FF", small ? .5 : .2), small ? 1 : 1.5); p.Freeze(); var at = small ? new[] { .22, .68, .5, .84 } : new[] { .30, .55, .47, .8, .62, .5, .74, .78 }; for (int i = 0; i + 1 < at.Length; i += 2) { double r = small ? 6 : 9 + i; for (int k = 0; k < 3; k++) { double t = k * Math.PI / 3 + i; d.DrawLine(p, new Point(w * at[i] - Math.Cos(t) * r, h * at[i + 1] - Math.Sin(t) * r), new Point(w * at[i] + Math.Cos(t) * r, h * at[i + 1] + Math.Sin(t) * r)); } } }
            // the lights
            double gap = small ? 22 : 54, y0 = small ? 9 : 10; double room = small ? w : Math.Max(120, w - 150); /* the window buttons stay free */ int n = Math.Max(2, (int)(room / gap)); gap = room / n; var wire = new Pen(B("#5B7F6E", .9), small ? 1 : 1.3); wire.Freeze(); var line = new StreamGeometry(); using (var c = line.Open()) { c.BeginFigure(new Point(0, y0), false, false); for (int i = 0; i < n; i++) c.QuadraticBezierTo(new Point(gap * (i + .5), y0 + (small ? 6 : 9)), new Point(gap * (i + 1), y0), true, true); } line.Freeze(); d.DrawGeometry(null, wire, line);
            for (int i = 0; i < n; i++) { string c = style.Bulbs[i % style.Bulbs.Length]; bool on = small || (i * 7 + tick) % 5 != 0; double x = gap * (i + .5), y = y0 + (small ? 6 : 8), r = small ? 2.4 : 3.3; if (on) d.DrawEllipse(B(c, .22), null, new Point(x, y), r * 2.5, r * 2.5); d.DrawEllipse(B(c, on ? 1 : .42), null, new Point(x, y), r, r * 1.3); }
        }
    }

    public partial class PulseApp
    {
        XmasDecor xmasDecor; DispatcherTimer xmasTimer; string xmasShown = "";
        static bool XmasOn { get { return S("xmasOn", "0") == "1"; } }
        /// The look that really shows: Christmas is laid over the calm one.
        static string LookNow { get { return XmasOn ? "Quillion" : S("look", "Quillion"); } }
        /// Where christmas.ini is. A test has its own folder.
        string XmasDir { get { return selfTest ? shotDir : logDir; } }

        /// Called at the end of ApplyLook: puts the style and its lights there, or takes them away.
        void XmasApply()
        {
            var frame = E<Grid>("Frame"); if (frame == null) return; string want = XmasOn ? XmasStyle.Of(S("xmasStyle", "classic")).Id : "";
            if (want != "") { var st = XmasStyle.Of(want); st.Fill(win.Resources, S("corners", "Rounded") == "Sharp"); Theme.Look = "Quillion"; Theme.Acc1 = Theme.C(st.A1); Theme.Acc2 = Theme.C(st.A2); }
            if (want != xmasShown)
            {
                xmasShown = want; if (xmasDecor != null) { frame.Children.Remove(xmasDecor); xmasDecor = null; } if (xmasTimer != null) { xmasTimer.Stop(); xmasTimer = null; }
                if (want != "")
                {
                    xmasDecor = new XmasDecor(XmasStyle.Of(want), false) { Height = 80, VerticalAlignment = VerticalAlignment.Top }; Grid.SetRowSpan(xmasDecor, 2); Grid.SetColumnSpan(xmasDecor, 2); Panel.SetZIndex(xmasDecor, 40); frame.Children.Add(xmasDecor);
                    xmasTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(900) }; xmasTimer.Tick += (s, e) => { if (xmasDecor != null && Motion && win.IsActive) xmasDecor.Next(); }; xmasTimer.Start();
                }
            }
        }
        void XmasSet(string style) { if (style == null) Settings.Set("xmasOn", "0"); else { Settings.Set("xmasOn", "1"); Settings.Set("xmasStyle", style); } ThemeChanged(); XmasCard(); }

        // ------------------------------------------------------------ on the screen: a small helper of its own (Christmas.cs)
        /// Starts the helper when it is on. A second one closes itself, so calling this too often is fine.
        void XmasStart()
        {
            if (selfTest || Settings.Test || !XmasCfg.Load(logDir).On) return; string d = logDir; bool admin = isAdmin;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { string why; if (XmasLaunch(d, admin, out why) == 0) try { win.Dispatcher.BeginInvoke(new Action(delegate { Log("Christmas on your screen could not start: " + why, "warn"); })); } catch { } }); // the log is a part of the window: only its own thread may touch it
        }
        /// As administrator it starts with the normal rights of the person at the desk. Without those rights Windows does not allow that, and then it simply starts as we are. Returns its number, or 0.
        static int XmasLaunch(string folder, bool admin, out string why)
        {
            why = ""; try
            {
                string me = System.Reflection.Assembly.GetExecutingAssembly().Location, args = "--christmas \"" + folder.TrimEnd('\\') + "\""; int err, pid = admin ? DeskRun.StartPid(me, args, Path.GetDirectoryName(me), out err) : 0; if (pid != 0) return pid;
                using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(me, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(me) })) return p == null ? 0 : p.Id;
            }
            catch (Exception ex) { why = ex.Message; return 0; }
        }
        void XmasDesk(string key, string value) { XmasCfg.Set(XmasDir, key, value); if (key == "on" && value == "1") XmasStart(); XmasCard(); }
        void XmasAllOff() { XmasCfg.Set(XmasDir, "on", "0"); XmasSet(null); Log("Christmas is off. Everything looks like before.", "ok"); }

        // ------------------------------------------------------------ the card in Settings
        bool xmasWired;
        void XmasCard()
        {
            var box = E<StackPanel>("XmasBox"); if (box == null) return; if (!xmasWired) { xmasWired = true; E<FrameworkElement>("PageSettings").IsVisibleChanged += (s, e) => { if ((bool)e.NewValue) XmasCard(); }; }
            box.Children.Clear(); var c = XmasCfg.Load(XmasDir);
            box.Children.Add(XmasRow("Christmas in Quillion", "Your own style and colour come back when you switch it off.", XmasOn, on => XmasSet(on ? S("xmasStyle", "classic") : null)));
            if (XmasOn) box.Children.Add(XmasTiles(S("xmasStyle", "classic"), id => XmasSet(id)));
            box.Children.Add(XmasRow("Christmas on my whole screen", "Your mouse goes right through it. It pauses by itself during a game, a film on the full screen, and with the battery saver.", c.On, on => XmasDesk("on", on ? "1" : "0"), 18));
            if (c.On)
            {
                var g = new StackPanel { Margin = new Thickness(18, 4, 0, 0) }; box.Children.Add(g);
                g.Children.Add(XmasChoice("Falling snow", XmasCfg.SnowNames, c.Snow, i => XmasDesk("snow", i.ToString(CultureInfo.InvariantCulture))));
                g.Children.Add(XmasRow("Christmas lights", "A string of lights along the top of your screen", c.Lights, on => XmasDesk("lights", on ? "1" : "0"), 12));
                if (c.Lights) { g.Children.Add(XmasChoice("Colours", XmasCfg.LightNames, c.LightSet, i => XmasDesk("lightSet", i.ToString(CultureInfo.InvariantCulture)))); g.Children.Add(XmasChoice("How they move", XmasCfg.MoveNames, c.Move, i => XmasDesk("move", i.ToString(CultureInfo.InvariantCulture)))); }
                g.Children.Add(XmasRow("Snowy edge", "A thin layer of snow around your screen", c.Edge, on => XmasDesk("edge", on ? "1" : "0"), 12));
                g.Children.Add(XmasRow("Snow on the taskbar", "It piles up slowly and always stays low", c.Pile, on => XmasDesk("pile", on ? "1" : "0"), 12));
                g.Children.Add(XmasRow("Snow plough", "Comes by itself when the taskbar is full of snow", c.Plough, on => XmasDesk("plough", on ? "1" : "0"), 12));
                var go = new Button { Style = (Style)win.FindResource("Ghost"), Content = "Send the plough now", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(14, 7, 14, 7) }; go.Click += (s, e) => XmasDesk("go", ((XmasCfg.Load(XmasDir).Go + 1) % 1000000).ToString(CultureInfo.InvariantCulture)); g.Children.Add(go);
                g.Children.Add(XmasRow("Santa", "Flies over your screen now and then", c.Santa, on => XmasDesk("santa", on ? "1" : "0"), 12));
                g.Children.Add(XmasRow("Snowman and tree", "They stand on your taskbar", c.Snowman, on => XmasDesk("snowman", on ? "1" : "0"), 12));
                var seen = Xmas.Screens();
                if (seen.Count > 1)
                {
                    var names = new List<string> { "All screens" }; var ids = new List<string> { "all" }; foreach (var s in seen) { ids.Add(s.Name); names.Add("Screen " + s.Name.Replace("DISPLAY", "") + (s.Main ? " (main)" : "") + ", " + (s.Area.R - s.Area.L) + " x " + (s.Area.B - s.Area.T)); }
                    int now = ids.IndexOf(c.Screen); if (now < 0) now = 1 + seen.FindIndex(s => s.Main); g.Children.Add(XmasChoice("On which screen", names.ToArray(), now, i => XmasDesk("screen", ids[i])));
                }
                g.Children.Add(XmasRow("Keep going when I close Quillion", "Stop it with the Quillion icon next to the clock. It never starts with Windows.", c.Keep, on => XmasDesk("keep", on ? "1" : "0"), 12));
            }
            var row = new WrapPanel { Margin = new Thickness(0, 18, 0, 0) }; box.Children.Add(row);
            if (XmasOn || c.On) { var off = new Button { Style = (Style)win.FindResource("Ghost"), Content = "Turn all of Christmas off", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0) }; off.Click += (s, e) => XmasAllOff(); row.Children.Add(off); }
            var again = new Button { Style = (Style)win.FindResource("Ghost"), Content = "Build my app again", Padding = new Thickness(14, 7, 14, 7), ToolTip = "Menu, colour, Christmas and your name, step by step" }; again.Click += (s, e) => ShowFirstRun(delegate { FirstRunDone(); XmasCard(); }); row.Children.Add(again);
        }
        Grid XmasRow(string title, string about, bool on, Action<bool> set, double top = 0)
        {
            var g = new Grid { Margin = new Thickness(0, top, 0, 0) }; g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var t = new StackPanel(); t.Children.Add(T(title, 14, true, "Text")); var a = T(about, 12.5, false, "SubText"); a.TextWrapping = TextWrapping.Wrap; a.Margin = new Thickness(0, 2, 0, 0); t.Children.Add(a); g.Children.Add(t);
            var sw = new ToggleButton { Style = (Style)win.FindResource("Switch"), IsChecked = on, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) }; AutomationProperties.SetName(sw, title); Grid.SetColumn(sw, 1); sw.Click += (s, e) => set(sw.IsChecked == true); g.Children.Add(sw); return g;
        }
        StackPanel XmasChoice(string title, string[] names, int now, Action<int> set)
        {
            var p = new StackPanel { Margin = new Thickness(0, 12, 0, 0) }; p.Children.Add(T(title, 14, true, "Text")); var w = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; p.Children.Add(w);
            for (int i = 0; i < names.Length; i++) { int at = i; var b = new Button { Style = (Style)win.FindResource(i == now ? "Primary" : "Ghost"), Content = names[i], Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 8) }; AutomationProperties.SetName(b, title + ": " + names[i] + (i == now ? ", chosen" : "")); b.Click += (s, e) => set(at); w.Children.Add(b); } return p;
        }
        WrapPanel XmasTiles(string now, Action<string> pick)
        {
            var w = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var st in XmasStyle.All) { string id = st.Id; var sp = new StackPanel { Width = 150 }; sp.Children.Add(new XmasDecor(st, true) { Width = 150, Height = 44, Margin = new Thickness(0, 0, 0, 8) }); sp.Children.Add(T(st.Name, 14, true, "Text")); var a = T(st.About, 12, false, "SubText"); a.TextWrapping = TextWrapping.Wrap; a.Margin = new Thickness(0, 3, 0, 0); sp.Children.Add(a); var tile = Tile(sp, id == now, st.Name, delegate { pick(id); }); AutomationProperties.SetName(tile, "Christmas style " + st.Name); w.Children.Add(tile); }
            return w;
        }

        // ------------------------------------------------------------ tests, part of --profiletest
        void XmasTests(StringBuilder rep)
        {
            Action<string, bool> ok = (n, good) => rep.AppendLine((good ? "ok   " : "FAIL ") + "christmas: " + n); string on0 = Settings.Get("xmasOn"), st0 = Settings.Get("xmasStyle"), look0 = Settings.Get("look"), acc0 = Settings.Get("accent"), cust0 = Settings.Get("customized"), done0 = Settings.Get("setupDone"); double h0 = win.Height;
            Func<string> print = delegate { var sb = new StringBuilder(); foreach (string k in "Base Side CardBg Text SubText Accent Accent2 NavActive Line OnAccent".Split(' ')) sb.Append(win.Resources[k] is Color ? win.Resources[k].ToString() : (win.Resources[k] ?? "").ToString()).Append('|'); return sb + Theme.Look + Theme.Acc1; };
            try
            {
                // ---- the styles
                Settings.SetMem("xmasOn", null); Settings.SetMem("look", "Neon"); Settings.SetMem("accent", "Violet"); ApplyLook(); string before = print(); ok("off by default", !XmasOn && xmasDecor == null);
                Func<Color, Color, double> contrast = (a, b) => { Func<Color, double> l = z => { Func<byte, double> f = v => { double x = v / 255.0; return x <= .03928 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); }; return .2126 * f(z.R) + .7152 * f(z.G) + .0722 * f(z.B); }; double p = l(a), q = l(b); return (Math.Max(p, q) + .05) / (Math.Min(p, q) + .05); }; Func<string, Color> col = k => win.Resources[k] is Color ? (Color)win.Resources[k] : ((SolidColorBrush)win.Resources[k]).Color;
                foreach (var st in XmasStyle.All)
                {
                    Settings.SetMem("xmasOn", "1"); Settings.SetMem("xmasStyle", st.Id); ApplyLook(); XmasCard(); var bad = new List<string>(); foreach (string bg in new[] { "Base", "Side" }) { if (contrast(col("Text"), col(bg)) < 7) bad.Add("Text on " + bg); if (contrast(col("SubText"), col(bg)) < 4.5) bad.Add("SubText on " + bg); if (contrast(col("Muted"), col(bg)) < 4.5) bad.Add("Muted on " + bg); } if (contrast(col("OnAccent"), Theme.C(st.A1)) < 4.5) bad.Add("button");
                    ok(st.Name + " is easy to read" + (bad.Count > 0 ? ": " + string.Join(", ", bad) : ""), bad.Count == 0); ok(st.Name + " has its lights and lets clicks through", xmasDecor != null && !xmasDecor.IsHitTestVisible); ShowPage("Dashboard"); DoEvents(); Shot("xmas_" + st.Id);
                }
                ok("your own style is not written over", Settings.Get("look") == "Neon" && Settings.Get("accent") == "Violet"); Settings.SetMem("xmasOn", "0"); ApplyLook(); ok("off gives back exactly what you had", print() == before && xmasDecor == null && xmasTimer == null);
                // ---- the settings of the screen
                string d = Path.Combine(XmasDir, "xmas"); Directory.CreateDirectory(d); ok("the screen is off by default", !XmasCfg.Load(d).On && XmasCfg.Load(d).Snow == 2); File.WriteAllText(Path.Combine(d, XmasCfg.FileName), "on=1\r\nsnow=99\r\nmove=x\r\nrubbish\r\nlights=0\r\n"); var c = XmasCfg.Load(d); ok("broken values are the normal ones", c.On && c.Snow == 2 && c.Move == 2 && !c.Lights);
                XmasCfg.Set(d, "keep", "1"); c = XmasCfg.Load(d); ok("changing one thing keeps the others", c.Keep && c.On && !c.Lights);
                var two = new List<Xmas.Seen> { new Xmas.Seen { Name = "DISPLAY1", Main = true }, new Xmas.Seen { Name = "DISPLAY2" } }; ok("you choose the screen", Xmas.Pick(two, "all").Count == 2 && Xmas.Pick(two, "DISPLAY2").Single().Name == "DISPLAY2" && Xmas.Pick(two, "DISPLAY7").Single().Main); var real = Xmas.Screens(); ok("it finds the screens of this PC", real.Count > 0 && real.Count(s => s.Main) == 1 && real.All(s => s.Name.StartsWith("DISPLAY") && s.Area.R > s.Area.L));
                XmasCfg.Set(d, "screen", "DISPLAY2"); ok("and it is kept", XmasCfg.Load(d).Screen == "DISPLAY2");
                // ---- the real helper, with nothing to see: it starts, and off is really off
                File.WriteAllText(Path.Combine(d, XmasCfg.FileName), "on=1\r\nkeep=1\r\nsnow=0\r\nlights=0\r\nedge=0\r\npile=0\r\nsanta=0\r\n"); string why; int id = XmasLaunch(d, isAdmin, out why); ok("the helper starts" + (why == "" ? "" : ": " + why), id != 0); bool gone = false; Pause(1.5); XmasCfg.Set(d, "on", "0"); for (int i = 0; i < 50 && !gone; i++) { Pause(.1); try { using (var hp = System.Diagnostics.Process.GetProcessById(id)) gone = hp.HasExited; } catch (ArgumentException) { gone = true; } } ok("and it is gone when you switch it off", gone);
                // ---- snow and plough, without a window
                var p1 = new SnowPile(400); for (int i = 0; i < 6000; i++) p1.Grow(.1, 1); p1.Smooth(); ok("snow on the taskbar never gets too high", p1.H.Max() <= SnowPile.Max && p1.Average > SnowPile.Max * .8f); p1 = new SnowPile(400); p1.Grow(20, 1); ok("it grows slowly", p1.Average > .1f && p1.Average < 3); for (int i = 0; i < 400; i++) p1.H[i] = 9; p1.Clear(100, 200); ok("the plough only clears where it was", p1.H[99] == 9 && p1.H[100] == 0 && p1.H[199] == 0 && p1.H[200] == 9); p1.Clear(-50, 9999); ok("and never falls off the edge", p1.Average == 0);
                using (var art = new XmasArt())
                {
                    var all = new XmasCfg { On = true, Snow = 3, Lights = true, Move = 4, Edge = true, Pile = true, Plough = true, Santa = true, Snowman = true }; long m0 = GC.GetTotalMemory(true);
                    using (var s = new XmasScreen(new N.RECT { R = 1280, B = 720 }, 672, all, art, IntPtr.Zero))
                    {
                        s.Demo(); for (int i = 0; i < 96; i++) s.Frame(1 / 24.0); double at = s.TruckX + 50; ok("the plough drives and the snow behind it is gone", !double.IsNaN(s.TruckX) && s.Pile.H[(int)at] < 1 && s.Pile.H[1200] > 5); Xmas.Bmp(s, Path.Combine(shotDir, "xmas_screen.bmp")); for (int i = 0; i < 24 * 9; i++) s.Frame(1 / 24.0); ok("the plough leaves by itself and the taskbar is clean", double.IsNaN(s.TruckX) && s.Pile.Average < 1.5f); for (int i = 0; i < 1280; i++) s.Pile.H[i] = 13; s.Frame(.04); ok("it comes back when the taskbar is full", !double.IsNaN(s.TruckX));
                    }
                    var few = new XmasCfg { On = true, Snow = 0, Edge = true }; using (var s = new XmasScreen(new N.RECT { R = 1280, B = 720 }, -1, few, art, IntPtr.Zero)) { s.Frame(.1); s.StartTruck(); ok("no taskbar: no plough, and almost nothing to draw", double.IsNaN(s.TruckX) && s.Pile == null && s.Fps <= 2); }
                }
                // ---- once after the update
                Settings.SetMem("customized", null); Settings.SetMem("setupDone", "1"); ok("after the update the build screen shows", FirstRunNeeded()); FirstRunDone(); ok("and only once", !FirstRunNeeded());
                Settings.SetMem("xmasOn", "1"); Settings.SetMem("xmasStyle", "classic"); XmasCfg.Set(XmasDir, "on", "1"); ApplyLook(); XmasCard(); win.Height = 1500; ShowPage("Settings"); DoEvents(); E<StackPanel>("XmasBox").BringIntoView(); DoEvents(); Shot("xmas_settings"); XmasCfg.Set(XmasDir, "on", "0"); ShowPage("Dashboard");
            }
            catch (Exception ex) { ok("the tests ran without an error: " + ex.GetType().Name + " " + ex.Message, false); }
            finally { win.Height = h0; Settings.SetMem("xmasOn", on0); Settings.SetMem("xmasStyle", st0); Settings.SetMem("look", look0); Settings.SetMem("accent", acc0); Settings.SetMem("customized", cust0); Settings.SetMem("setupDone", done0); ApplyLook(); XmasCard(); }
        }
    }
}
