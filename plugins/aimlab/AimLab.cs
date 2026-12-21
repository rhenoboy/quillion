// Quillion plugin: Aim lab. A small aim trainer that moves like a shooter: the raw mouse turns the view with the
// sensitivity of your game, so it feels like that game. It looks at each target: did you go past it (overshoot) or
// stop short (undershoot)? From that it advises a bit lower or higher, and shows the same feel for other games.
// It only writes the sensitivity line that CS2 or Minecraft already has, and only while the game is closed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Ellipse = System.Windows.Shapes.Ellipse;
using Shape = System.Windows.Shapes.Shape;
using Quillion;
using Quillion.Kit;

namespace QuillionAimLab
{
    /// A game and how far its view turns for one count of the mouse.
    class AimGame
    {
        public string Id, Name, Unit, Where; public double Def;
        public Func<double, double> Deg;   // sensitivity -> degrees per count
        public Func<double, double> Sens;  // degrees per count -> sensitivity
        public static readonly AimGame[] All =
        {
            Linear("cs2", "CS2", 0.022, 1.5, "", "Settings > Keyboard / Mouse > Sensitivity"),
            Linear("valorant", "Valorant", 0.07, 0.4, "", "Settings > General > Mouse > Sensitivity"),
            Linear("fortnite", "Fortnite", 0.005555, 8.0, "%", "Settings > Mouse & Keyboard > X and Y sensitivity"),
            Linear("overwatch", "Overwatch 2", 0.0066, 5.0, "", "Options > Controls > Sensitivity"),
            new AimGame { Id = "minecraft", Name = "Minecraft", Unit = "%", Def = 100, Where = "Options > Controls > Mouse Settings > Sensitivity",
                Deg = p => { double f = p / 200 * 0.6 + 0.2; return f * f * f * 1.2; },
                Sens = d => (Math.Pow(d / 1.2, 1.0 / 3) - 0.2) / 0.6 * 200 },
        };
        static AimGame Linear(string id, string name, double yaw, double def, string unit, string where)
        { return new AimGame { Id = id, Name = name, Unit = unit, Def = def, Where = where, Deg = s => s * yaw, Sens = d => d / yaw }; }
        public string Show(double s) { return s.ToString(s >= 20 ? "0" : s >= 2 ? "0.0#" : "0.0##", CultureInfo.InvariantCulture) + Unit; }
    }

    /// One target: where the view started, where the target was, and the path of the view.
    class Shot
    {
        public double Y0, P0, Ty, Tp, Start, Hit = -1; public int Misses;
        public List<double[]> Path = new List<double[]>(); // time, yaw, pitch
    }

    static class Judge
    {
        /// How far along the line from start to target the view went: the furthest point and the first stop.
        public static void Along(Shot s, double radius, out bool over, out bool under)
        {
            double dy = s.Ty - s.Y0, dp = s.Tp - s.P0, d = Math.Sqrt(dy * dy + dp * dp); over = under = false;
            if (d < radius * 2 || s.Path.Count < 3) return;
            var along = s.Path.Select(p => new[] { p[0], ((p[1] - s.Y0) * dy + (p[2] - s.P0) * dp) / d }).ToList();
            over = along.Max(a => a[1]) > d + radius;
            // first stop: the first point after it got going where it did not go further for 40 ms
            for (int i = 0; i < along.Count; i++)
            {
                if (along[i][1] < d * 0.3) continue;
                double best = along[i][1]; bool stopped = true;
                for (int j = i + 1; j < along.Count && along[j][0] - along[i][0] < 0.04; j++) if (along[j][1] > best + 0.05) { stopped = false; break; }
                if (stopped) { under = along[i][1] < d - radius; return; }
            }
        }

        /// Advice as a factor for the sensitivity: below 1 = lower, above 1 = higher.
        public static double Factor(int over, int under, int n)
        {
            if (n < 10) return 1;
            double o = (double)over / n, u = (double)under / n;
            if (o - u > 0.15) return 1 - Math.Min(0.2, (o - u) * 0.4);
            if (u - o > 0.25) return 1 + Math.Min(0.2, (u - o - 0.1) * 0.4);
            return 1;
        }
        public static double Cm360(double degPerCount, double dpi) { return 360 / degPerCount / dpi * 2.54; }
    }

    public class AimLabPlugin : Plugin
    {
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool ClipCursor(ref RECT r);
        [DllImport("user32.dll")] static extern bool ClipCursor(IntPtr r);

        const int Targets = 30; const double Fov = 100, Radius = 1.4;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        AimGame game; double sens, dpi;
        Canvas arena; Ellipse dot; TextBlock hint; StackPanel result, pick; TextBox sensBox, dpiBox;
        RawMouse raw; bool running; double yaw, pitch; Random rnd = new Random();
        List<Shot> shots = new List<Shot>(); Shot cur; System.Diagnostics.Stopwatch clock;

        static double Num(string s, double def) { double d; return double.TryParse((s ?? "").Replace(',', '.').TrimEnd('%'), NumberStyles.Float, Inv, out d) && d > 0 ? d : def; }

        public override void Show(string page, StackPanel to)
        {
            game = AimGame.All.FirstOrDefault(g => g.Id == Q.Get("aimlab.game")) ?? AimGame.All[0];
            var card = Q.Section(to, "1. Your game and sensitivity");
            card.Children.Add(Q.Text("Pick the game you play most and type the sensitivity you use now. The trainer then turns exactly like that game.", "Small", 2));
            pick = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) }; card.Children.Add(pick);
            foreach (var g in AimGame.All) { var gg = g; var b = Q.Button(g.Name, g == game ? "On" : "Ghost", x => { game = gg; Q.Set("aimlab.game", gg.Id); sensBox.Text = Current(gg); Mark(); }); b.Margin = new Thickness(0, 0, 6, 0); b.Tag = g; pick.Children.Add(b); }
            sensBox = Box(Current(game)); dpiBox = Box(Q.Get("aimlab.dpi") ?? "800");
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            row.Children.Add(Label("Sensitivity")); row.Children.Add(sensBox); row.Children.Add(Label("Mouse DPI")); row.Children.Add(dpiBox);
            card.Children.Add(row);

            var tr = Q.Section(to, "2. Train");
            tr.Children.Add(Q.Text("Click Start, then shoot " + Targets + " targets with the left mouse button. Your mouse stays in the box until you finish. Esc stops.", "Small", 2));
            arena = new Canvas { Height = 360, Margin = new Thickness(0, 12, 0, 0), ClipToBounds = true, Background = Brushes.Black, Focusable = true };
            Q.Theme(arena, Panel.BackgroundProperty, "Inset");
            dot = new Ellipse { Visibility = Visibility.Collapsed }; Q.Theme(dot, Shape.FillProperty, "Accent"); arena.Children.Add(dot);
            var ch = new Ellipse { Width = 4, Height = 4, IsHitTestVisible = false }; Q.Theme(ch, Shape.FillProperty, "Text"); arena.Children.Add(ch);
            hint = new TextBlock { Text = "Click Start", FontSize = 16, IsHitTestVisible = false }; Q.Theme(hint, TextBlock.ForegroundProperty, "Muted"); arena.Children.Add(hint);
            arena.SizeChanged += (s, e) => { Canvas.SetLeft(ch, arena.ActualWidth / 2 - 2); Canvas.SetTop(ch, arena.ActualHeight / 2 - 2); Canvas.SetLeft(hint, 16); Canvas.SetTop(hint, 12); };
            tr.Children.Add(arena);
            var start = Q.Button("Start", "Primary", b => Begin()); start.HorizontalAlignment = HorizontalAlignment.Left; start.Margin = new Thickness(0, 12, 0, 0); tr.Children.Add(start);
            result = new StackPanel { Margin = new Thickness(0, 12, 0, 0) }; tr.Children.Add(result);
            to.Children.Add(Q.Text("A perfect sensitivity does not exist: this is advice from how you aimed in one round. Do a few rounds, and keep what feels good for a week before you change again.", "Small", 18));
        }

        TextBox Box(string text) { var t = new TextBox { Text = text, Width = 90, Margin = new Thickness(0, 0, 16, 0) }; t.SetResourceReference(FrameworkElement.StyleProperty, "Input"); return t; }
        TextBlock Label(string text) { var t = Q.Text(text, "Small"); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 8, 0); return t; }
        void Mark() { foreach (Button b in pick.Children) b.SetResourceReference(FrameworkElement.StyleProperty, b.Tag == game ? "On" : "Ghost"); }

        /// The sensitivity saved for a game, or what the game itself has, or a usual one.
        string Current(AimGame g)
        {
            var saved = Q.Get("aimlab.sens." + g.Id); if (!string.IsNullOrEmpty(saved)) return saved;
            double s = ReadGame(g); return g.Show(s > 0 ? s : g.Def);
        }
        static double ReadGame(AimGame g)
        {
            try
            {
                if (g.Id == "cs2") foreach (var f in Steam.UserFiles("730", "local\\cfg\\cs2_user_convars_0_slot0.vcfg")) { var m = Regex.Match(File.ReadAllText(f), "\"sensitivity\"\\s+\"([\\d.]+)\""); if (m.Success) return Num(m.Groups[1].Value, 0); }
                if (g.Id == "minecraft") { var m = Regex.Match(File.ReadAllText(McFile), @"^mouseSensitivity:([\d.]+)", RegexOptions.Multiline); if (m.Success) return Num(m.Groups[1].Value, 0) * 200; }
            }
            catch { }
            return 0;
        }
        static string McFile { get { return Path.Combine(Desk.Roaming, ".minecraft\\options.txt"); } }

        void Begin()
        {
            if (running) return;
            sens = Num(sensBox.Text, game.Def); dpi = Num(dpiBox.Text, 800);
            Q.Set("aimlab.sens." + game.Id, game.Show(sens)); Q.Set("aimlab.dpi", dpi.ToString(Inv));
            try { raw = new RawMouse(Q.Window); } catch (Exception ex) { Q.Log("Aim lab could not read the mouse: " + ex.Message, "warn"); return; }
            raw.Moved += OnMouse;
            result.Children.Clear(); shots.Clear(); yaw = pitch = 0; running = true; hint.Text = "";
            clock = System.Diagnostics.Stopwatch.StartNew();
            var a = arena.PointToScreen(new Point(0, 0)); var b = arena.PointToScreen(new Point(arena.ActualWidth, arena.ActualHeight));
            var r = new RECT { L = (int)a.X, T = (int)a.Y, R = (int)b.X, B = (int)b.Y }; ClipCursor(ref r);
            Mouse.OverrideCursor = Cursors.None;
            Q.Window.Deactivated += Lost; Q.Window.PreviewKeyDown += Key;
            CompositionTarget.Rendering += Draw;
            Next();
        }
        void Lost(object s, EventArgs e) { End(false); }
        void Key(object s, KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; End(false); } }

        void Next()
        {
            cur = new Shot { Y0 = yaw, P0 = pitch, Start = clock.Elapsed.TotalSeconds };
            double side = rnd.Next(2) == 0 ? -1 : 1, dist = 8 + rnd.NextDouble() * 27;
            cur.Ty = yaw + side * dist; cur.Tp = Math.Max(-20, Math.Min(20, pitch + (rnd.NextDouble() * 2 - 1) * 12));
            shots.Add(cur);
        }

        void OnMouse(int dx, int dy, int buttons)
        {
            if (!running) return;
            double d = game.Deg(sens);
            yaw += dx * d; pitch = Math.Max(-80, Math.Min(80, pitch - dy * d));
            double t = clock.Elapsed.TotalSeconds;
            if (dx != 0 || dy != 0) cur.Path.Add(new[] { t - cur.Start, yaw, pitch });
            if ((buttons & 1) == 0) return;
            double ey = cur.Ty - yaw, ep = cur.Tp - pitch;
            if (Math.Sqrt(ey * ey + ep * ep) <= Radius) { cur.Hit = t - cur.Start; if (shots.Count >= Targets) End(true); else Next(); }
            else cur.Misses++;
            if (running && t > 120) End(true);
        }

        void Draw(object s, EventArgs e)
        {
            if (!running || cur == null) return;
            double w = arena.ActualWidth, h = arena.ActualHeight, k = (w / 2) / Math.Tan(Fov / 2 * Math.PI / 180);
            double ry = (cur.Ty - yaw) * Math.PI / 180, rp = (cur.Tp - pitch) * Math.PI / 180;
            if (Math.Abs(ry) > 1.5 || Math.Abs(rp) > 1.5) { dot.Visibility = Visibility.Collapsed; return; }
            double size = 2 * k * Math.Tan(Radius * Math.PI / 180);
            dot.Width = dot.Height = size; dot.Visibility = Visibility.Visible;
            Canvas.SetLeft(dot, w / 2 + k * Math.Tan(ry) - size / 2); Canvas.SetTop(dot, h / 2 - k * Math.Tan(rp) - size / 2);
            hint.Text = shots.Count + " / " + Targets;
        }

        void End(bool done)
        {
            if (!running) return; running = false;
            CompositionTarget.Rendering -= Draw; Q.Window.Deactivated -= Lost; Q.Window.PreviewKeyDown -= Key;
            if (raw != null) { raw.Dispose(); raw = null; }
            ClipCursor(IntPtr.Zero); Mouse.OverrideCursor = null; dot.Visibility = Visibility.Collapsed;
            var hit = shots.Where(x => x.Hit >= 0).ToList();
            hint.Text = done ? "Done" : "Stopped";
            if (hit.Count < 10) { result.Children.Add(Q.Text("Shoot at least 10 targets for advice.", "Small")); return; }
            int over = 0, under = 0;
            foreach (var x in hit) { bool o, u; Judge.Along(x, Radius, out o, out u); if (o) over++; else if (u) under++; }
            Report(hit, over, under);
        }

        void Report(List<Shot> hit, int over, int under)
        {
            double time = hit.Average(x => x.Hit) * 1000; int miss = shots.Sum(x => x.Misses);
            double f = Judge.Factor(over, under, hit.Count), best = sens * f;
            result.Children.Add(Q.Text(hit.Count + " targets, " + Math.Round(time) + " ms each, " + Math.Round(100.0 * hit.Count / (hit.Count + miss)) + "% of your shots hit", "Value"));
            result.Children.Add(Q.Text("You went past " + over + " targets (overshoot) and stopped short of " + under + " (undershoot).", "Small", 4));
            string advice = f < 1 ? "You often go past the target: your sensitivity is a bit high. Try " + game.Show(best) + " instead of " + game.Show(sens) + " (" + Math.Round((f - 1) * 100) + "%)."
                : f > 1 ? "You often stop short and need a second move: your sensitivity is a bit low. Try " + game.Show(best) + " instead of " + game.Show(sens) + " (+" + Math.Round((f - 1) * 100) + "%)."
                : "Your sensitivity fits how you aim. Keep " + game.Show(sens) + ".";
            result.Children.Add(Q.Text(advice, "CardTitle", 10));
            double deg = game.Deg(best);
            result.Children.Add(Q.Text("That is " + Judge.Cm360(deg, dpi).ToString("0.#", Inv) + " cm of mouse for one full turn at " + dpi + " DPI. The same feel in other games:", "Small", 10));
            foreach (var g in AimGame.All)
            {
                var gg = g; double s = g.Sens(deg);
                FrameworkElement right;
                if (g.Id == "cs2" || g.Id == "minecraft") right = Q.Button("Set in " + g.Name, "Ghost", b => Apply(gg, s));
                else right = Q.Text(g.Where, "Small");
                result.Children.Add(Q.Row(Q.TwoSides(Q.Text(g.Name + ": " + (s > 0 && !double.IsNaN(s) ? g.Show(s) : "-"), "Small"), right)));
            }
        }

        void Apply(AimGame g, double s)
        {
            if (Q.Testing) return;
            if (g.Id == "cs2")
            {
                if (Desk.Running("cs2")) { Q.Ask("Close CS2 first: it writes its own settings when it closes."); return; }
                int n = 0; string v = s.ToString("0.000000", Inv);
                foreach (var f in Steam.UserFiles("730", "local\\cfg\\cs2_user_convars_0_slot0.vcfg"))
                    if (Desk.Edit(f, t => Regex.Replace(t, "(\"sensitivity\"\\s+\")[^\"]*(\")", m => m.Groups[1].Value + v + m.Groups[2].Value))) n++;
                Q.Log(n > 0 ? "CS2 sensitivity is now " + g.Show(s) + "." : "No CS2 settings found. Start CS2 once, then try again.", n > 0 ? "ok" : "warn");
            }
            else
            {
                if (Desk.Running("javaw", "Minecraft")) { Q.Ask("Close Minecraft first: it writes its own settings when it closes."); return; }
                string v = Math.Max(0, Math.Min(1, s / 200)).ToString("0.########", Inv);
                bool ok = File.Exists(McFile) && Regex.IsMatch(File.ReadAllText(McFile), @"^mouseSensitivity:", RegexOptions.Multiline)
                    && Desk.Edit(McFile, t => Regex.Replace(t, @"^(mouseSensitivity:)[^\r\n]*", m => m.Groups[1].Value + v, RegexOptions.Multiline));
                Q.Log(ok ? "Minecraft sensitivity is now " + g.Show(s) + "." : "No Minecraft settings found. Start Minecraft once, then try again.", ok ? "ok" : "warn");
            }
            Q.Set("aimlab.sens." + g.Id, g.Show(s));
        }

        public override void Leave(string page) { End(false); }
        public override void Closing() { if (running) End(false); }

        public override void Test(Action<string, bool> ok)
        {
            var cs = AimGame.All[0]; var mc = AimGame.All.First(g => g.Id == "minecraft"); var val = AimGame.All.First(g => g.Id == "valorant");
            ok("aimlab: CS2 1.0 is 0.022 per count", Math.Abs(cs.Deg(1) - 0.022) < 1e-9);
            ok("aimlab: CS2 to Valorant is divided by 3.18", Math.Abs(val.Sens(cs.Deg(1.6)) - 0.503) < 0.01);
            ok("aimlab: Minecraft goes back and forth", Math.Abs(mc.Sens(mc.Deg(100)) - 100) < 0.01);
            ok("aimlab: cm per turn", Math.Abs(Judge.Cm360(0.022 * 1.6, 800) - 32.5) < 0.2);
            Func<double, double, Shot> line = (end, back) =>
            {
                var s = new Shot { Ty = 20 }; for (int i = 0; i <= 20; i++) s.Path.Add(new[] { i * 0.01, end * i / 20, 0.0 });
                for (int i = 1; i <= 10; i++) s.Path.Add(new[] { 0.2 + i * 0.01, end + (back - end) * i / 10, 0.0 }); return s;
            };
            bool o, u;
            Judge.Along(line(25, 20), 1.4, out o, out u); ok("aimlab: going past is overshoot", o);
            var stop = line(12, 12); for (int i = 1; i <= 10; i++) stop.Path.Add(new[] { 0.3 + i * 0.01, 12.0, 0.0 }); for (int i = 1; i <= 10; i++) stop.Path.Add(new[] { 0.4 + i * 0.01, 12 + 8.0 * i / 10, 0.0 });
            Judge.Along(stop, 1.4, out o, out u); ok("aimlab: stopping short is undershoot", u && !o);
            ok("aimlab: many overshoots lower it", Judge.Factor(15, 2, 30) < 1 && Judge.Factor(15, 2, 30) >= 0.8);
            ok("aimlab: many undershoots raise it", Judge.Factor(1, 18, 30) > 1 && Judge.Factor(1, 18, 30) <= 1.2);
            ok("aimlab: a mix keeps it", Judge.Factor(5, 6, 30) == 1);
            ok("aimlab: too few targets gives no advice", Judge.Factor(5, 0, 5) == 1);
        }
    }
}
