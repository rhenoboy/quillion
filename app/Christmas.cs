// Christmas on the whole screen: falling snow, lights, a snowy edge, snow on the taskbar, a snow plough, Santa and a snowman.
// It runs in a tiny process of its own ("Quillion.exe --christmas <folder>"): plain Windows drawing, no WPF, so it needs little memory,
// it can go on when the Quillion window is closed, and nothing stays on the screen when it stops or crashes.
// It only draws see-through windows that let every click through. It changes no setting of Windows, no taskbar and no wallpaper.
// What is on is in christmas.ini, next to settings.ini. Both sides read that file again before they write in it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Pulse
{
    /// The start of the program. The Christmas helper leaves here before anything of the big window is loaded.
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 1 && args[0] == "--christmas") return Xmas.Run(args[1], 0, null);
            if (args.Length > 3 && args[0] == "--christmasmeasure") return Xmas.Run(args[1], int.Parse(args[2], CultureInfo.InvariantCulture), args[3]);
            return Big(args);
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int Big(string[] args) { return PulseApp.Start(args); }
    }

    // ------------------------------------------------------------------ what is on
    /// christmas.ini. Unknown or broken values are the normal ones.
    class XmasCfg
    {
        public const string FileName = "christmas.ini";
        public static readonly string[] SnowNames = { "Off", "A little", "Normal", "A lot" };
        public static readonly string[] LightNames = { "Classic", "Warm white", "Ice", "Candy cane", "Rainbow", "Northern lights" };
        public static readonly string[] MoveNames = { "Still", "Calm", "Twinkle", "Running", "Changing colours" };
        public bool On, Lights, Edge, Pile, Plough, Santa, Snowman, Keep;
        public string Screen = "all"; // "all", or one screen: "DISPLAY2"
        public int Snow, LightSet, Move, Go;

        public static Dictionary<string, string> Read(string dir)
        {
            var d = new Dictionary<string, string>();
            for (int i = 0; i < 3; i++)
            {
                try
                {
                    string f = Path.Combine(dir, FileName); if (!File.Exists(f)) return d;
                    foreach (var l in File.ReadAllLines(f)) { int at = l.IndexOf('='); if (at > 0) d[l.Substring(0, at)] = l.Substring(at + 1); }
                    return d;
                }
                catch (IOException) { Thread.Sleep(30); } catch { return d; }
            }
            return d;
        }
        static bool B(Dictionary<string, string> d, string k, bool def) { string v; return d.TryGetValue(k, out v) ? v == "1" : def; }
        static int N(Dictionary<string, string> d, string k, int def, int max) { string v; int n; return d.TryGetValue(k, out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 0 && n <= max ? n : def; }
        public static XmasCfg Load(string dir)
        {
            var d = Read(dir);
            return new XmasCfg { On = B(d, "on", false), Snow = N(d, "snow", 2, 3), Lights = B(d, "lights", true), LightSet = N(d, "lightSet", 0, LightNames.Length - 1), Move = N(d, "move", 2, MoveNames.Length - 1), Edge = B(d, "edge", true), Pile = B(d, "pile", true), Plough = B(d, "plough", true),
                Santa = B(d, "santa", true), Snowman = B(d, "snowman", false), Screen = d.ContainsKey("screen") && d["screen"].StartsWith("DISPLAY") ? d["screen"] : "all", Keep = B(d, "keep", false), Go = N(d, "go", 0, int.MaxValue) };
        }
        /// Changes one value and keeps the others, also when the other side wrote something in the meantime.
        public static void Set(string dir, string key, string value)
        {
            bool mine = false; Mutex m = null;
            try
            {
                try { m = new Mutex(false, "Quillion.Christmas.File"); mine = m.WaitOne(1000); } catch (AbandonedMutexException) { mine = true; } catch { }
                var d = Read(dir); d[key] = value; var l = new List<string>(); foreach (var kv in d) l.Add(kv.Key + "=" + kv.Value);
                string f = Path.Combine(dir, FileName); File.WriteAllLines(f + ".tmp", l.ToArray());
                if (File.Exists(f)) File.Replace(f + ".tmp", f, null); else File.Move(f + ".tmp", f);
            }
            catch { }
            finally { if (m != null) { if (mine) try { m.ReleaseMutex(); } catch { } m.Dispose(); } }
        }
    }

    // ------------------------------------------------------------------ drawing
    /// A small picture made of simple shapes, with soft edges. Made once at the start, then only copied.
    class Art
    {
        public readonly int W, H; readonly float[] p; // premultiplied r g b a
        public Art(int w, int h) { W = w; H = h; p = new float[w * h * 4]; }
        public delegate bool Shape(double x, double y);
        void Put(int i, uint rgb, double a)
        {
            float k = (float)a, q = 1 - k; int o = i * 4;
            p[o] = ((rgb >> 16) & 255) * k + p[o] * q; p[o + 1] = ((rgb >> 8) & 255) * k + p[o + 1] * q; p[o + 2] = (rgb & 255) * k + p[o + 2] * q; p[o + 3] = 255 * k + p[o + 3] * q;
        }
        public Art Fill(uint rgb, Shape s) { return Fill(rgb, 1, s); }
        public Art Fill(uint rgb, double alpha, Shape s)
        {
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                int n = 0; for (int a = 0; a < 3; a++) for (int b = 0; b < 3; b++) if (s(x + (b * 2 + 1) / 6.0, y + (a * 2 + 1) / 6.0)) n++;
                if (n > 0) Put(y * W + x, rgb, alpha * n / 9.0);
            }
            return this;
        }
        public Art Glow(uint rgb, double alpha, double cx, double cy, double r)
        {
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { double dx = x + .5 - cx, dy = y + .5 - cy, d = Math.Sqrt(dx * dx + dy * dy) / r; if (d < 1) Put(y * W + x, rgb, alpha * (1 - d) * (1 - d)); }
            return this;
        }
        public static Shape Oval(double cx, double cy, double rx, double ry) { return delegate(double x, double y) { double a = (x - cx) / rx, b = (y - cy) / ry; return a * a + b * b <= 1; }; }
        public static Shape Rect(double l, double t, double w, double h, double r)
        {
            return delegate(double x, double y) { if (x < l || y < t || x > l + w || y > t + h) return false; double dx = Math.Max(Math.Max(l + r - x, x - (l + w - r)), 0), dy = Math.Max(Math.Max(t + r - y, y - (t + h - r)), 0); return dx * dx + dy * dy <= r * r || r == 0; };
        }
        public static Shape Line(double x1, double y1, double x2, double y2, double r)
        {
            return delegate(double x, double y) { double vx = x2 - x1, vy = y2 - y1, t = ((x - x1) * vx + (y - y1) * vy) / Math.Max(1e-6, vx * vx + vy * vy); t = Math.Max(0, Math.Min(1, t)); double dx = x - x1 - vx * t, dy = y - y1 - vy * t; return dx * dx + dy * dy <= r * r; };
        }
        public static Shape Poly(params double[] v)
        {
            return delegate(double x, double y) { bool c = false; for (int i = 0, j = v.Length - 2; i < v.Length; j = i, i += 2) if ((v[i + 1] > y) != (v[j + 1] > y) && x < (v[j] - v[i]) * (y - v[i + 1]) / (v[j + 1] - v[i + 1]) + v[i]) c = !c; return c; };
        }
        public int[] Pixels(bool mirror)
        {
            var o = new int[W * H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { int i = (y * W + (mirror ? W - 1 - x : x)) * 4; o[y * W + x] = (int)(((uint)(p[i + 3] + .5f) << 24) | ((uint)(p[i] + .5f) << 16) | ((uint)(p[i + 1] + .5f) << 8) | (uint)(p[i + 2] + .5f)); }
            return o;
        }
        public Layer ToLayer(bool mirror = false) { var l = new Layer(W, H); l.Put(Pixels(mirror), 0, W); return l; }
    }

    /// A see-through picture in memory that Windows can copy fast.
    class Layer : IDisposable
    {
        public readonly int W, H; public IntPtr Dc; IntPtr bmp, old, bits;
        public Layer(int w, int h)
        {
            W = w; H = h; Dc = N.CreateCompatibleDC(IntPtr.Zero);
            var i = new N.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            bmp = N.CreateDIBSection(Dc, ref i, 0, out bits, IntPtr.Zero, 0); if (bmp == IntPtr.Zero) { N.DeleteDC(Dc); Dc = IntPtr.Zero; throw new OutOfMemoryException(); }
            old = N.SelectObject(Dc, bmp);
        }
        /// Writes the columns from..to of a picture as wide as this layer.
        public void Put(int[] px, int from, int to) { N.GdiFlush(); for (int y = 0; y < H; y++) Marshal.Copy(px, y * W + from, new IntPtr(bits.ToInt64() + (y * (long)W + from) * 4), to - from); }
        public int[] Get() { N.GdiFlush(); var o = new int[W * H]; Marshal.Copy(bits, o, 0, o.Length); return o; }
        public void Clear(N.RECT r) { N.PatBlt(Dc, r.L, r.T, r.R - r.L, r.B - r.T, 0x42 /*BLACKNESS: also see-through*/); }
        public void Draw(Layer s, int x, int y, byte alpha) { N.AlphaBlend(Dc, x, y, s.W, s.H, s.Dc, 0, 0, s.W, s.H, new N.BLEND { Alpha = alpha, Format = 1 }); }
        /// Only the part of s (placed at sx, sy) that is inside r.
        public void DrawPart(Layer s, int sx, int sy, N.RECT r)
        {
            int l = Math.Max(r.L, sx), t = Math.Max(r.T, sy), w = Math.Min(r.R, sx + s.W) - l, h = Math.Min(r.B, sy + s.H) - t;
            if (w > 0 && h > 0) N.AlphaBlend(Dc, l, t, w, h, s.Dc, l - sx, t - sy, w, h, new N.BLEND { Alpha = 255, Format = 1 });
        }
        public void Dispose() { if (Dc == IntPtr.Zero) return; N.SelectObject(Dc, old); N.DeleteObject(bmp); N.DeleteDC(Dc); Dc = IntPtr.Zero; }
    }

    /// The pictures, shared by all screens.
    class XmasArt : IDisposable
    {
        public readonly Layer[] Flakes, Puffs, Bulbs, Glows; public readonly Layer Truck, TruckBack, Beacon, Santa, Snowman, Spark;
        public static readonly uint[] Colors = { 0xFF4A4A, 0x4CD97B, 0xFFC83D, 0x5AA9FF, 0xFFD9A0, 0xE8F6FF, 0x9AD8FF, 0xFFFFFF, 0xB57BFF, 0xFF8A3D, 0x3FE0C5 };
        /// Which colours each light set uses.
        public static readonly int[][] Sets = { new[] { 0, 1, 2, 3 }, new[] { 4 }, new[] { 5, 6 }, new[] { 0, 7 }, new[] { 0, 9, 2, 1, 3, 8 }, new[] { 1, 10, 8 } };
        public XmasArt()
        {
            Flakes = new Layer[6]; double[] r = { 1.3, 1.8, 2.4, 3.1 };
            for (int i = 0; i < 4; i++) { int n = (int)Math.Ceiling(r[i] * 2 + 3); Flakes[i] = new Art(n, n).Glow(0xDCEBFF, .35, n / 2.0, n / 2.0, r[i] + 1.5).Fill(0xFFFFFF, .92, Art.Oval(n / 2.0, n / 2.0, r[i], r[i])).ToLayer(); }
            for (int k = 0; k < 2; k++) { int n = 11 + k * 4; double c = n / 2.0, q = c - 1; var a = new Art(n, n).Glow(0xBFD9F5, .25, c, c, c); for (int i = 0; i < 3; i++) { double t = i * Math.PI / 3, x = Math.Cos(t), y = Math.Sin(t); a.Fill(0xFFFFFF, .9, Art.Line(c - x * q, c - y * q, c + x * q, c + y * q, .62)); foreach (int s in new[] { -1, 1 }) foreach (double w in new[] { -.6, .6 }) a.Fill(0xFFFFFF, .85, Art.Line(c + s * x * q * .55, c + s * y * q * .55, c + s * (x * q * .85 - y * w * q * .4), c + s * (y * q * .85 + x * w * q * .4), .5)); } Flakes[4 + k] = a.ToLayer(); }
            Puffs = new Layer[3]; for (int i = 0; i < 3; i++) { int n = 6 + i * 4; Puffs[i] = new Art(n, n).Glow(0xFFFFFF, .95, n / 2.0, n / 2.0, n / 2.0).ToLayer(); }
            Bulbs = new Layer[Colors.Length]; Glows = new Layer[Colors.Length];
            for (int i = 0; i < Colors.Length; i++)
            {
                Bulbs[i] = new Art(12, 18).Fill(0x2C3A32, Art.Rect(4, 0, 4, 5, 1)).Fill(Dim(Colors[i], .62), Art.Oval(6, 10.5, 4.3, 6.4)).Fill(0xFFFFFF, .35, Art.Oval(4.6, 8.4, 1.1, 2)).ToLayer();
                Glows[i] = new Art(30, 34).Glow(Colors[i], .75, 15, 18, 15).Fill(Colors[i], .95, Art.Oval(15, 18.5, 4.3, 6.4)).Fill(0xFFFFFF, .55, Art.Oval(15, 17.5, 1.9, 3.2)).ToLayer();
            }
            var t1 = Plough(); Truck = t1.ToLayer(); TruckBack = t1.ToLayer(true); Beacon = new Art(26, 26).Glow(0xFFB020, .95, 13, 13, 13).ToLayer(); Santa = Sleigh().ToLayer(); Snowman = Man().ToLayer(); Spark = new Art(7, 7).Glow(0xFFE9A8, 1, 3.5, 3.5, 3.5).ToLayer();
        }
        static uint Dim(uint c, double k) { return ((uint)(((c >> 16) & 255) * k) << 16) | ((uint)(((c >> 8) & 255) * k) << 8) | (uint)((c & 255) * k); }
        /// A small truck with a plough in front. It drives to the right.
        static Art Plough()
        {
            var a = new Art(112, 48).Fill(0x000000, .25, Art.Oval(52, 45.5, 48, 2.4));
            a.Fill(0x2A3138, Art.Rect(8, 32, 78, 6, 2)).Fill(0xC8323C, Art.Rect(6, 12, 46, 21, 3)).Fill(0xA5242E, Art.Rect(6, 26, 46, 7, 2)).Fill(0xFFFFFF, .95, Art.Oval(29, 11.5, 22, 4.6)).Fill(0xFFFFFF, .95, Art.Oval(17, 10, 9, 5)).Fill(0xF5C542, Art.Rect(27, 13, 4, 20, 0)).Fill(0xF5C542, Art.Rect(6, 20, 46, 3, 0));
            a.Fill(0xF07A28, Art.Poly(54, 34, 54, 9, 72, 9, 81, 21, 87, 23, 87, 34)).Fill(0xD9661B, Art.Rect(54, 28, 33, 6, 1)).Fill(0xBFE6FF, Art.Poly(60, 20.5, 60, 12, 70.5, 12, 76.5, 20.5)).Fill(0xFFFFFF, .55, Art.Poly(62, 20, 66, 12.5, 68, 12.5, 64, 20)).Fill(0xFFF3B0, Art.Oval(85, 27, 2, 2.4)).Fill(0xFFB020, Art.Rect(60, 5, 7, 4, 1.5));
            foreach (double x in new[] { 20.0, 36.0, 73.0 }) a.Fill(0x15191D, Art.Oval(x, 38, 7.2, 7.2)).Fill(0x8D99A6, Art.Oval(x, 38, 3.3, 3.3)).Fill(0x15191D, Art.Oval(x, 38, 1.1, 1.1));
            a.Fill(0x4A545E, Art.Line(86, 34, 97, 35, 1.6)).Fill(0xF5C542, Art.Poly(96, 20, 101, 20, 98.5, 32, 106, 45, 97, 45, 94, 32)).Fill(0xC79A22, Art.Poly(98, 41, 104, 41, 106, 45, 97, 45)); return a;
        }
        static Art Sleigh()
        {
            var a = new Art(190, 62); uint fur = 0x9A6A44, dark = 0x6E4A2E;
            foreach (double x in new[] { 104.0, 146.0 })
            {
                foreach (double l in new[] { -9.0, -5.0, 8.0, 12.0 }) a.Fill(dark, Art.Line(x + l, 40, x + l + (l < 0 ? -5 : 6), 53, 1.3));
                a.Fill(fur, Art.Oval(x + 1, 36, 14, 7)).Fill(fur, Art.Line(x + 12, 33, x + 19, 23, 3)).Fill(fur, Art.Oval(x + 22, 21, 5.6, 3.7)).Fill(0xE9D7C2, Art.Oval(x - 13, 33, 2.4, 2));
                a.Fill(dark, Art.Line(x + 19, 18, x + 15, 9, .8)).Fill(dark, Art.Line(x + 17, 13, x + 12, 12, .7)).Fill(dark, Art.Line(x + 20, 18, x + 22, 9, .8)).Fill(x > 120 ? 0xFF3B3Bu : 0x2B1D12u, Art.Oval(x + 27.4, 21.5, 1.6, 1.6)); a.Fill(0xC8323C, Art.Line(x + 12, 28, x + 15, 35, 1));
            }
            a.Fill(0xD9B45A, .9, Art.Line(62, 34, 160, 31, .6)).Fill(0xC8323C, Art.Poly(12, 24, 20, 40, 58, 40, 68, 27, 61, 29, 54, 33, 28, 33, 22, 22)).Fill(0xF5C542, Art.Line(14, 25, 22, 39, .9)).Fill(0xF5C542, Art.Line(8, 49, 62, 49, 1.3)).Fill(0xF5C542, Art.Line(62, 49, 70, 41, 1.3)).Fill(0xF5C542, Art.Line(24, 40, 24, 49, 1)).Fill(0xF5C542, Art.Line(52, 40, 52, 49, 1));
            a.Fill(0x7A5230, Art.Oval(27, 23, 9, 10)).Fill(0xC8323C, Art.Oval(45, 25, 8.5, 9.5)).Fill(0xFFFFFF, Art.Rect(38, 27, 14, 2.6, 1)).Fill(0xF2C6A2, Art.Oval(47, 14, 4.8, 4.8)).Fill(0xFFFFFF, Art.Oval(48.5, 18, 5, 4.4)).Fill(0xC8323C, Art.Poly(42, 11, 52, 11, 41, 1, 36, 6)).Fill(0xFFFFFF, Art.Rect(41.5, 9.6, 11.5, 2.8, 1.3)).Fill(0xFFFFFF, Art.Oval(37, 6, 2.2, 2.2)); return a;
        }
        static Art Man()
        {
            var a = new Art(104, 74).Fill(0x5A3B22, Art.Rect(27, 62, 7, 11, 1)); double[] top = { 4, 18, 33 }, wide = { 15, 21, 27 }, low = { 26, 43, 63 };
            for (int i = 2; i >= 0; i--) a.Fill(i % 2 == 0 ? 0x1F7A46u : 0x24894Fu, Art.Poly(30.5, top[i], 30.5 + wide[i], low[i], 30.5 - wide[i], low[i])).Fill(0xFFFFFF, .85, Art.Poly(30.5, top[i], 30.5 + wide[i] * .42, top[i] + (low[i] - top[i]) * .42, 30.5 - wide[i] * .3, top[i] + (low[i] - top[i]) * .34));
            uint[] c = { 0xFF4A4A, 0xFFC83D, 0x5AA9FF, 0xFFC83D, 0xFF4A4A, 0x5AA9FF }; double[] q = { 27, 22, 36, 33, 20, 50, 33, 47, 44, 56, 27, 58 }; for (int i = 0; i < 6; i++) a.Fill(c[i], Art.Oval(q[i * 2], q[i * 2 + 1], 2, 2)); a.Fill(0xFFD84A, Art.Oval(30.5, 4, 3, 3));
            a.Fill(0xF4F9FF, Art.Oval(78, 61, 14, 12.5)).Fill(0xFFFFFF, Art.Oval(78, 43, 10, 9)).Fill(0xFFFFFF, Art.Oval(78, 28.5, 7.6, 7.4)).Fill(0x22282E, Art.Rect(70, 21, 16, 2.4, 1)).Fill(0x22282E, Art.Rect(73, 11, 10, 11, 1)).Fill(0xC8323C, Art.Rect(73, 18, 10, 2.4, 0)).Fill(0x22282E, Art.Oval(75.5, 27, .95, .95)).Fill(0x22282E, Art.Oval(80.5, 27, .95, .95)).Fill(0xF08A24, Art.Poly(78, 28.6, 78, 31, 86, 30.6)).Fill(0xC8323C, Art.Rect(71, 34, 14, 3.4, 1.6)).Fill(0xC8323C, Art.Rect(82, 35, 3.6, 10, 1.4)).Fill(0x22282E, Art.Oval(78, 42, 1, 1)).Fill(0x22282E, Art.Oval(78, 47, 1, 1)).Fill(0x6E4A2E, Art.Line(69, 42, 59.5, 35, .9)).Fill(0x6E4A2E, Art.Line(87, 42, 97, 36, .9)); return a;
        }
        public void Dispose() { foreach (var l in new[] { Flakes, Puffs, Bulbs, Glows }) foreach (var x in l) x.Dispose(); Truck.Dispose(); TruckBack.Dispose(); Beacon.Dispose(); Santa.Dispose(); Snowman.Dispose(); Spark.Dispose(); }
    }

    // ------------------------------------------------------------------ the snow that stays on the taskbar
    class SnowPile
    {
        public const int Max = 14; public readonly float[] H; readonly Random rnd = new Random(7); double rest;
        public SnowPile(int width) { H = new float[width]; }
        /// A flake fell here: a small heap that slides out to the sides.
        public void Add(int x, float amount) { for (int i = -5; i <= 5; i++) { int q = x + i; if (q >= 0 && q < H.Length) H[q] = Math.Min(Max, H[q] + amount * (6 - Math.Abs(i)) / 6f); } }
        /// It also grows by itself, slowly: full in about five minutes with normal snow.
        public void Grow(double seconds, double speed) { rest += seconds * speed * H.Length / 26.0 / 2.4; while (rest >= 1) { rest--; Add(rnd.Next(H.Length), .28f); } }
        public void Smooth() { for (int i = 1; i < H.Length - 1; i++) { float m = (H[i - 1] + H[i + 1]) / 2; if (H[i] > 0 || m > .4f) H[i] += (m - H[i]) * .25f; } }
        public float Average { get { double s = 0; foreach (var h in H) s += h; return H.Length == 0 ? 0 : (float)(s / H.Length); } }
        /// Takes the snow away between two places and says how much it was.
        public float Clear(int a, int b) { float s = 0; for (int i = Math.Max(0, Math.Min(a, b)); i < Math.Min(H.Length, Math.Max(a, b)); i++) { s += H[i]; H[i] = 0; } return s; }
    }

    // ------------------------------------------------------------------ one screen
    class XmasScreen : IDisposable
    {
        struct Flake { public float X, Y, Vy, Sway, T; public byte Kind; }
        struct Bit { public float X, Y, Vx, Vy, Life; public byte Kind; }
        class Strip { public int X, Y; public Layer L; }

        public readonly N.RECT Area; public readonly int W, H; public int BarTop; // BarTop: where the taskbar starts, or -1
        public readonly IntPtr Hwnd; readonly XmasArt art; readonly XmasCfg cfg; readonly Random rnd; readonly Layer page; readonly IntPtr info;
        readonly List<Strip> strips = new List<Strip>(); readonly List<N.RECT> dirty = new List<N.RECT>();
        Flake[] flakes = new Flake[0]; readonly List<Bit> bits = new List<Bit>(); public SnowPile Pile; Strip pileStrip; int[] pilePx; int pileFrom, pileTo; double pileWait;
        int[] lightX = new int[0], lightY = new int[0]; float[] lightNow = new float[0]; int[] lightInk = new int[0]; double lightWait, now;
        public double TruckX = double.NaN; int truckDir = 1; double santaX = double.NaN, santaIn, santaY; bool all = true;
        const int TruckSpeed = 150;

        public XmasScreen(N.RECT area, int barTop, XmasCfg c, XmasArt a, IntPtr hwnd)
        {
            Area = area; W = area.R - area.L; H = area.B - area.T; BarTop = barTop; cfg = c; art = a; Hwnd = hwnd; rnd = new Random(area.L * 31 + area.T + Environment.TickCount); page = new Layer(W, H); info = Marshal.AllocHGlobal(256);
            int n = c.Snow == 0 ? 0 : Math.Min(260, (int)(W * (long)H / 2073600.0 * (c.Snow == 1 ? 45 : c.Snow == 2 ? 100 : 190))); flakes = new Flake[n]; for (int i = 0; i < n; i++) { flakes[i] = NewFlake(); flakes[i].Y = rnd.Next(-20, H); }
            if (c.Edge || c.Lights) Edges();
            if (barTop > 0 && c.Snowman) strips.Add(new Strip { X = Math.Max(0, W - 330), Y = barTop - art.Snowman.H + 2, L = art.Snowman });
            if (barTop > 0 && c.Pile) { Pile = new SnowPile(W); pilePx = new int[W * (SnowPile.Max + 4)]; pileStrip = new Strip { X = 0, Y = barTop - SnowPile.Max - 2, L = new Layer(W, SnowPile.Max + 4) }; strips.Add(pileStrip); pileFrom = W; }
            santaIn = 20 + rnd.Next(60);
        }
        Flake NewFlake() { double k = rnd.NextDouble(); byte kind = (byte)(k < .3 ? 0 : k < .58 ? 1 : k < .78 ? 2 : k < .9 ? 3 : k < .96 ? 4 : 5); return new Flake { X = rnd.Next(-30, W + 30), Y = -16, Kind = kind, Vy = (26 + kind * 11) * (float)(.8 + rnd.NextDouble() * .5), Sway = (float)(6 + rnd.NextDouble() * 20), T = (float)(rnd.NextDouble() * 6.28) }; }

        /// The snow and the cable along the edges. They never move, so they are drawn once.
        void Edges()
        {
            const int top = 40; var px = new int[W * top]; var hgt = new double[W]; double a = rnd.NextDouble() * 9, b = rnd.NextDouble() * 9;
            if (cfg.Edge)
            {
                for (int x = 0; x < W; x++) hgt[x] = 6 + 2.2 * Math.Sin(x / 37.0 + a) + 1.6 * Math.Sin(x / 13.0 + b) + 5 * Math.Exp(-x / 60.0) + 5 * Math.Exp(-(W - x) / 60.0);
                for (int x = 20; x < W - 20; x += rnd.Next(38, 120)) { int len = rnd.Next(5, 13), half = 2 + len / 6; for (int i = -half; i <= half; i++) hgt[x + i] += len * (1 - Math.Abs(i) / (half + 1.0)); }
                for (int x = 0; x < W; x++) for (int y = 0; y < top; y++) { double k = Math.Max(0, Math.Min(1, hgt[x] - y)); if (k > 0) px[y * W + x] = Snowy(k * .94, y / 16.0); }
                foreach (int side in new[] { 0, 1 }) { var l = new Layer(12, H); var sp = new int[12 * H]; double s = rnd.NextDouble() * 9; for (int y = 0; y < H; y++) { double w = 3.4 + 1.5 * Math.Sin(y / 29.0 + s) + 1.1 * Math.Sin(y / 11.0 + s * 2) + 4 * Math.Exp(-y / 50.0); for (int x = 0; x < 12; x++) { double k = Math.Max(0, Math.Min(1, w - x)); if (k > 0) sp[y * 12 + (side == 0 ? x : 11 - x)] = Snowy(k * .9, x / 12.0); } } l.Put(sp, 0, 12); strips.Add(new Strip { X = side == 0 ? 0 : W - 12, Y = 0, L = l }); }
            }
            // the lights: a full string, or only a few small ones in the snow
            int step = cfg.Lights ? 58 : 330, n = Math.Max(2, W / step); lightX = new int[n]; lightY = new int[n]; lightNow = new float[n]; lightInk = new int[n]; double gap = W / (double)n;
            for (int i = 0; i < n; i++) { lightX[i] = (int)(gap * (i + .5)); lightY[i] = cfg.Lights ? 15 : (int)hgt[Math.Min(W - 1, lightX[i])] - 3; lightInk[i] = i; }
            if (cfg.Lights) for (int x = 0; x < W; x++) { double p = (x / gap + .5) % 1; int y = (int)(13 - 22 * p * (1 - p)); for (int k = 0; k < 2; k++) if (y + k >= 0) px[(y + k) * W + x] = unchecked((int)0xFF24443A); }
            var t = new Layer(W, top); t.Put(px, 0, W); strips.Add(new Strip { X = 0, Y = 0, L = t });
        }
        static int Snowy(double a, double depth) { uint k = (uint)(a * 255), r = (uint)((250 - 34 * Math.Min(1, depth)) * a), g = (uint)((253 - 20 * Math.Min(1, depth)) * a), b = (uint)(255 * a); return unchecked((int)(k << 24 | r << 16 | g << 8 | b)); }

        void Mark(int x, int y, int w, int h) { var r = new N.RECT { L = Math.Max(0, x), T = Math.Max(0, y), R = Math.Min(W, x + w), B = Math.Min(H, y + h) }; if (r.R > r.L && r.B > r.T) dirty.Add(r); }
        void Sprite(Layer s, double x, double y, byte alpha) { int a = (int)Math.Round(x), b = (int)Math.Round(y); page.Draw(s, a, b, alpha); Mark(a, b, s.W, s.H); }
        void Restore(N.RECT r) { page.Clear(r); foreach (var s in strips) page.DrawPart(s.L, s.X, s.Y, r); }

        public bool Moving { get { return flakes.Length > 0 || !double.IsNaN(TruckX) || !double.IsNaN(santaX) || bits.Count > 0; } }
        /// How often this screen has to be drawn. Nothing moves: almost never.
        public int Fps { get { return Moving ? 24 : cfg.Lights && cfg.Move != 0 ? 10 : 2; } }
        public void StartTruck() { if (BarTop > 0 && double.IsNaN(TruckX)) { TruckX = truckDir > 0 ? -art.Truck.W : W; } }

        /// For measuring and pictures: a full taskbar, the plough and Santa at once.
        public void Demo() { if (Pile != null) { for (int i = 0; i < W; i++) Pile.H[i] = (float)(9 + 2 * Math.Sin(i / 41.0) + 1.5 * Math.Sin(i / 13.0)); pileFrom = 0; pileTo = W; } santaIn = 0; StartTruck(); }

        /// One step. Returns the part of the screen that changed.
        public N.RECT Frame(double dt)
        {
            now += dt; var before = dirty.ToArray(); dirty.Clear(); if (all) { before = new[] { new N.RECT { R = W, B = H } }; all = false; }
            // snow on the taskbar
            if (Pile != null)
            {
                Pile.Grow(dt, cfg.Snow == 0 ? .6 : cfg.Snow * .5); pileWait -= dt; if (pileWait <= 0 && double.IsNaN(TruckX)) { pileWait = .8; Pile.Smooth(); pileFrom = 0; pileTo = W; }
                if (cfg.Plough && double.IsNaN(TruckX) && Pile.Average > SnowPile.Max * .8f) StartTruck();
            }
            MoveTruck(dt); if (Pile != null && pileTo > pileFrom) { PaintPile(pileFrom, pileTo); Array.Resize(ref before, before.Length + 1); before[before.Length - 1] = new N.RECT { L = pileFrom, T = pileStrip.Y, R = pileTo, B = pileStrip.Y + pileStrip.L.H }; pileFrom = W; pileTo = 0; }
            MoveSanta(dt); if (cfg.Lights || lightX.Length > 0) MoveLights(dt);
            // put back what was under everything that moved, then draw it on its new place
            foreach (var r in before) Restore(r);
            for (int i = 0; i < lightX.Length; i++) DrawLight(i);
            for (int i = 0; i < flakes.Length; i++)
            {
                flakes[i].Y += (float)(flakes[i].Vy * dt); flakes[i].T += (float)dt; var f = flakes[i]; double x = f.X + Math.Sin(f.T * .9) * f.Sway; int floor = BarTop > 0 ? BarTop - (Pile != null && x >= 0 && x < W ? (int)Pile.H[(int)x] : 0) : H;
                if (f.Y > floor - 3) { if (Pile != null && x >= 0 && x < W) Pile.Add((int)x, .12f + f.Kind * .05f); flakes[i] = NewFlake(); continue; }
                Sprite(art.Flakes[f.Kind], x, f.Y, 255);
            }
            if (!double.IsNaN(santaX)) Sprite(art.Santa, santaX, santaY + Math.Sin(now * 1.6) * 7, 255);
            if (!double.IsNaN(TruckX)) { var t = truckDir > 0 ? art.Truck : art.TruckBack; double y = BarTop - t.H + 3 + (Math.Sin(now * 21) > .4 ? 1 : 0); Sprite(t, TruckX, y, 255); Sprite(art.Beacon, TruckX + (truckDir > 0 ? 63.5 : t.W - 63.5) - 13, y + 7 - 13, (byte)(Math.Sin(now * 9) > 0 ? 235 : 50)); }
            for (int i = bits.Count - 1; i >= 0; i--) { var b = bits[i]; b.Life -= (float)dt; b.X += b.Vx * (float)dt; b.Y += b.Vy * (float)dt; if (b.Kind < 3) b.Vy += 190 * (float)dt; if (b.Life <= 0) { bits.RemoveAt(i); continue; } bits[i] = b; Sprite(b.Kind < 3 ? art.Puffs[b.Kind] : art.Spark, b.X, b.Y, (byte)(Math.Min(1, b.Life * 2.2) * 255)); }
            var u = new N.RECT { L = W, T = H }; foreach (var r in before) Join(ref u, r); foreach (var r in dirty) Join(ref u, r); return u;
        }
        static void Join(ref N.RECT u, N.RECT r) { if (r.L < u.L) u.L = r.L; if (r.T < u.T) u.T = r.T; if (r.R > u.R) u.R = r.R; if (r.B > u.B) u.B = r.B; }

        void MoveTruck(double dt)
        {
            if (double.IsNaN(TruckX)) return;
            double old = TruckX + (truckDir > 0 ? 103 : art.Truck.W - 103); TruckX += truckDir * TruckSpeed * dt; double blade = TruckX + (truckDir > 0 ? 103 : art.Truck.W - 103);
            if (Pile != null)
            {
                int a = (int)Math.Min(old, blade) - 1, b = (int)Math.Max(old, blade) + 1; float gone = Pile.Clear(a, b); pileFrom = Math.Min(pileFrom, Math.Max(0, a)); pileTo = Math.Max(pileTo, Math.Min(W, b));
                if (gone > 3) for (int i = 0; i < 3 && bits.Count < 60; i++) bits.Add(new Bit { X = (float)blade, Y = BarTop - 8 - rnd.Next(5), Vx = truckDir * rnd.Next(60, 210), Vy = -rnd.Next(40, 120), Life = .45f + (float)rnd.NextDouble() * .4f, Kind = (byte)rnd.Next(3) });
            }
            if (truckDir > 0 ? TruckX > W + 4 : TruckX < -art.Truck.W - 4) { TruckX = double.NaN; truckDir = -truckDir; }
        }
        void MoveSanta(double dt)
        {
            if (!cfg.Santa) return; if (double.IsNaN(santaX)) { santaIn -= dt; if (santaIn <= 0) { santaX = -art.Santa.W; santaY = 60 + rnd.Next(Math.Max(1, H / 4)); } return; }
            santaX += 120 * dt; if (rnd.Next(4) == 0 && bits.Count < 60) bits.Add(new Bit { X = (float)santaX + rnd.Next(4, 40), Y = (float)santaY + 46 + rnd.Next(8), Vx = -14, Vy = 12, Life = 1.1f, Kind = 3 });
            if (santaX > W + 4) { santaX = double.NaN; santaIn = 150 + rnd.Next(150); }
        }
        void MoveLights(double dt)
        {
            lightWait -= dt; if (lightWait > 0) return; lightWait = .1; int m = cfg.Lights ? cfg.Move : 1;
            for (int i = 0; i < lightX.Length; i++)
            {
                double v = 1; if (m == 1) v = .55 + .45 * Math.Sin(now * 1.1 + i * .25); else if (m == 2) { v = lightNow[i] - .09; if (rnd.Next(26) == 0) v = 1; v = Math.Max(.18, v); } else if (m == 3) v = .15 + .85 * Math.Pow(Math.Max(0, Math.Sin(now * 3 - i * .7)), 2); else if (m == 4) { double p = now / 3; v = .35 + .65 * Math.Abs(Math.Sin(p * Math.PI)); lightInk[i] = i + (int)p; }
                lightNow[i] = (float)v;
            }
        }
        void DrawLight(int i)
        {
            var set = XmasArt.Sets[cfg.Lights ? cfg.LightSet : 1]; int c = set[lightInk[i] % set.Length]; if (cfg.Lights) Sprite(art.Bulbs[c], lightX[i] - 6, lightY[i] - 2, 255); Sprite(art.Glows[c], lightX[i] - 15, lightY[i] - 10, (byte)(lightNow[i] * (cfg.Lights ? 255 : 170)));
        }
        void PaintPile(int from, int to)
        {
            int hh = SnowPile.Max + 4; for (int x = from; x < to; x++) { double h = Pile.H[x]; for (int y = 0; y < hh; y++) { double k = Math.Max(0, Math.Min(1, h - (hh - 2 - y) + 1)); if (y >= hh - 2) k = h > .3 ? Math.Min(1, h) : 0; pilePx[y * W + x] = k <= 0 ? 0 : Snowy(k * .97, 1 - Math.Min(1, (h - (hh - 2 - y)) < 2 ? 1 : .45)); } }
            pileStrip.L.Put(pilePx, from, to);
        }

        /// Gives the changed part to Windows.
        public void Show(N.RECT r)
        {
            if (r.R <= r.L || r.B <= r.T) return; int p = IntPtr.Size; IntPtr data = new IntPtr(info.ToInt64() + 128);
            Marshal.WriteInt32(data, 0, Area.L); Marshal.WriteInt32(data, 4, Area.T); Marshal.WriteInt32(data, 8, W); Marshal.WriteInt32(data, 12, H); Marshal.WriteInt32(data, 16, 0); Marshal.WriteInt32(data, 20, 0); Marshal.WriteInt32(data, 24, 0x01FF0000); Marshal.WriteInt32(data, 28, r.L); Marshal.WriteInt32(data, 32, r.T); Marshal.WriteInt32(data, 36, r.R); Marshal.WriteInt32(data, 40, r.B);
            var u = new N.ULWINFO { Size = Marshal.SizeOf(typeof(N.ULWINFO)), Dst = data, SizeP = At(data, 8), Dc = page.Dc, Src = At(data, 16), Blend = At(data, 24), Flags = 2, Dirty = At(data, 28) }; N.UpdateLayeredWindowIndirect(Hwnd, ref u);
        }
        static IntPtr At(IntPtr p, int o) { return new IntPtr(p.ToInt64() + o); }
        public int[] Picture() { return page.Get(); }
        public void Dispose() { page.Dispose(); foreach (var s in strips) if (s.L != art.Snowman) s.L.Dispose(); strips.Clear(); Marshal.FreeHGlobal(info); }
    }

    // ------------------------------------------------------------------ the helper itself
    static class Xmas
    {
        static string dir; static XmasCfg cfg; static XmasArt art; static readonly List<XmasScreen> screens = new List<XmasScreen>(); static readonly List<IntPtr> windows = new List<IntPtr>(); static string shape = "";
        static IntPtr main, icon; static bool quit, trayOn; static uint msgExit, msgTaskbar; static N.WndProc proc; static DateTime fileTime; static int lastGo;
        const string Class = "Quillion.Christmas";

        /// seconds > 0: only for measuring. It stops by itself and writes what it used.
        public static int Run(string folder, int seconds, string report)
        {
            bool first; using (var one = new Mutex(true, "Quillion.Christmas" + (seconds > 0 ? ".Measure" : ""), out first))
            {
                if (!first) return 0; dir = folder; try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                proc = Proc; var wc = new N.WNDCLASS { lpfnWndProc = proc, hInstance = N.GetModuleHandle(null), lpszClassName = Class }; N.RegisterClass(ref wc);
                main = N.CreateWindowEx(0x80, Class, "Quillion Christmas", unchecked((int)0x80000000), 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
                msgExit = N.RegisterWindowMessage("Quillion.Exit"); msgTaskbar = N.RegisterWindowMessage("TaskbarCreated"); foreach (uint m in new[] { msgExit, msgTaskbar }) try { N.ChangeWindowMessageFilterEx(main, m, 1, IntPtr.Zero); } catch { }
                try { Loop(seconds, report); return 0; } catch (Exception ex) { if (report != null) File.WriteAllText(report, ex.ToString()); return 1; } finally { Hide(); Tray(false); if (art != null) art.Dispose(); N.DestroyWindow(main); GC.KeepAlive(one); }
            }
        }
        static void Loop(int seconds, string report)
        {
            var clock = Stopwatch.StartNew(); double last = 0, check = 0; bool paused = true; int frames = 0; var me = Process.GetCurrentProcess(); double cpu0 = 0, t0 = 0; bool through = true; Read(); lastGo = cfg.Go; if (seconds == 0) Tray(true);
            while (!quit)
            {
                N.MSG m; while (N.PeekMessage(out m, IntPtr.Zero, 0, 0, 1)) { N.TranslateMessage(ref m); N.DispatchMessage(ref m); if (m.message == 0x12) quit = true; }
                double now = clock.Elapsed.TotalSeconds;
                if (now >= check)
                {
                    check = now + 1; Read(); if (seconds == 0 && !cfg.Keep && !BigOpen()) break; if (!cfg.On && seconds == 0) break; // off is really off: nothing stays running
                    bool p = !cfg.On || Busy(); if (p && !paused) Hide(); if (!p) { if (Build(paused)) last = now; foreach (var s in screens) N.SetWindowPos(s.Hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13 | 0x40); } paused = p;
                    if (cfg.Go != lastGo) { lastGo = cfg.Go; foreach (var s in screens) s.StartTruck(); }
                    if (seconds > 0 && t0 == 0 && now > 4) { foreach (var s in screens) s.Demo(); me.Refresh(); cpu0 = me.TotalProcessorTime.TotalSeconds; t0 = now; frames = 0; }
                    if (seconds > 0) foreach (var s in screens) for (int i = 1; i < 6; i++) { var at = N.WindowFromPoint(new N.POINT { X = s.Area.L + s.W * i / 6, Y = s.Area.T + s.H * i / 6 }); if (at == s.Hwnd) through = false; }
                    if (seconds > 0 && now > seconds) { me.Refresh(); double used = (me.TotalProcessorTime.TotalSeconds - cpu0) / (now - t0); if (screens.Count > 0) Bmp(screens[0], report + ".bmp"); File.WriteAllText(report, string.Format(CultureInfo.InvariantCulture, "screens={0} paused={1} fps={2:0.0} cpuOneCore={3:0.0}% cpuAll={4:0.00}% private={5:0.0}MB workingset={6:0.0}MB clickthrough={7} focus={8}", screens.Count, paused, frames / (now - t0), used * 100, used * 100 / Environment.ProcessorCount, me.PrivateMemorySize64 / 1048576.0, me.WorkingSet64 / 1048576.0, through, windows.Contains(N.GetForegroundWindow()) ? "TAKEN" : "ok")); return; }
                }
                int fps = 1; if (!paused) foreach (var s in screens) fps = Math.Max(fps, s.Fps);
                double wait = 1.0 / fps - (clock.Elapsed.TotalSeconds - last);
                if (wait <= 0.002) { double n = clock.Elapsed.TotalSeconds, dt = Math.Min(.12, n - last); last = n; if (!paused) { foreach (var s in screens) s.Show(s.Frame(fps <= 2 ? .5 : dt)); frames++; } wait = 1.0 / fps - (clock.Elapsed.TotalSeconds - last); }
                N.MsgWaitForMultipleObjectsEx(0, IntPtr.Zero, (uint)Math.Max(1, Math.Min(1000, wait * 1000)), 0x4FF, 4);
            }
        }
        /// A picture of one screen on a dark background, for looking at it afterwards.
        public static void Bmp(XmasScreen s, string file)
        {
            var px = s.Picture(); int w = s.W, h = s.H, row = (w * 3 + 3) / 4 * 4; var b = new byte[54 + row * h]; b[0] = 66; b[1] = 77; BitConverter.GetBytes(b.Length).CopyTo(b, 2); b[10] = 54; b[14] = 40; BitConverter.GetBytes(w).CopyTo(b, 18); BitConverter.GetBytes(h).CopyTo(b, 22); b[26] = 1; b[28] = 24;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { uint p = unchecked((uint)px[y * w + x]); uint q = 255 - (p >> 24); int o = 54 + (h - 1 - y) * row + x * 3; b[o] = (byte)Math.Min(255, (p & 255) + 62 * q / 255); b[o + 1] = (byte)Math.Min(255, ((p >> 8) & 255) + 48 * q / 255); b[o + 2] = (byte)Math.Min(255, ((p >> 16) & 255) + 38 * q / 255); }
            File.WriteAllBytes(file, b);
        }
        static void Read()
        {
            DateTime t = DateTime.MinValue; try { t = File.GetLastWriteTimeUtc(Path.Combine(dir, XmasCfg.FileName)); } catch { } if (cfg != null && t == fileTime) return; fileTime = t; int go = cfg == null ? 0 : cfg.Go; cfg = XmasCfg.Load(dir); if (cfg.Go == go) shape = ""; // everything new, except when only the plough was asked
        }
        /// Is the big Quillion window open? It holds this name as long as it runs.
        static bool BigOpen() { Mutex m; try { if (!Mutex.TryOpenExisting("Quillion.SingleInstance", System.Security.AccessControl.MutexRights.Synchronize, out m)) return false; m.Dispose(); return true; } catch (UnauthorizedAccessException) { return true; } catch { return false; } }

        /// A game, a video or a presentation on the whole screen, a locked PC, or the battery saver: then everything stops and gives its memory back.
        static bool Busy()
        {
            int s; if (N.SHQueryUserNotificationState(out s) == 0 && (s == 1 || s == 3 || s == 4)) return true; N.POWER p; if (N.GetSystemPowerStatus(out p) && p.Saver == 1) return true;
            var h = N.GetForegroundWindow(); if (h == IntPtr.Zero || windows.Contains(h) || h == main) return false; var c = new StringBuilder(64); N.GetClassName(h, c, 64); string n = c.ToString(); if (n == "Progman" || n == "WorkerW" || n == "Shell_TrayWnd" || n.StartsWith("Windows.UI.Core") || n.StartsWith("XamlExplorerHost")) return false;
            N.RECT r; var mi = new N.MONITORINFO { Size = 40 }; return N.GetWindowRect(h, out r) && N.GetMonitorInfo(N.MonitorFromWindow(h, 2), ref mi) && r.L <= mi.All.L && r.T <= mi.All.T && r.R >= mi.All.R && r.B >= mi.All.B && (N.GetWindowLong(h, -16) & 0xC00000) != 0xC00000;
        }
        static void Hide() { foreach (var s in screens) s.Dispose(); screens.Clear(); foreach (var w in windows) N.DestroyWindow(w); windows.Clear(); shape = ""; GC.Collect(); try { N.SetProcessWorkingSetSize(N.GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1)); } catch { } }

        /// Where the taskbar of this screen starts. -1: it hides itself, or it is not at the bottom.
        static int Bar(N.RECT area)
        {
            foreach (string cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" }) { IntPtr h = IntPtr.Zero; while ((h = N.FindWindowEx(IntPtr.Zero, h, cls, null)) != IntPtr.Zero) { N.RECT r; if (!N.GetWindowRect(h, out r) || !N.IsWindowVisible(h)) continue; if (r.L >= area.L - 2 && r.R <= area.R + 2 && r.R - r.L > (area.R - area.L) * 3 / 4 && r.B >= area.B - 2 && r.B <= area.B + 2 && r.T < area.B - 20 && r.T > area.T + (area.B - area.T) / 2) return r.T - area.T; } } return -1;
        }
        /// Makes the windows again when something changed: a screen, the taskbar or what is on.
        static bool Build(bool must)
        {
            var list = new List<N.RECT>(); foreach (var o in Pick(Screens(), cfg.Screen)) list.Add(o.Area);
            var sb = new StringBuilder("v"); var bars = new List<int>(); foreach (var r in list) { int b = Bar(r); bars.Add(b); sb.Append(r.L).Append(',').Append(r.T).Append(',').Append(r.R).Append(',').Append(r.B).Append(',').Append(b).Append(';'); } if (sb.ToString() == shape && !must) return false;
            Hide(); shape = sb.ToString(); if (art == null) art = new XmasArt();
            for (int i = 0; i < list.Count; i++)
            {
                var r = list[i]; // layered, click-through, not in Alt+Tab, never active, always on top
                var h = N.CreateWindowEx(0x80000 | 0x20 | 0x80 | 0x08000000 | 0x8, Class, "", unchecked((int)0x80000000), r.L, r.T, r.R - r.L, r.B - r.T, IntPtr.Zero, IntPtr.Zero, N.GetModuleHandle(null), IntPtr.Zero); if (h == IntPtr.Zero) continue; windows.Add(h);
                var s = new XmasScreen(r, bars[i], cfg, art, h); screens.Add(s); s.Show(s.Frame(.01)); N.ShowWindow(h, 8);
            }
            return true;
        }

        public class Seen { public string Name; public N.RECT Area; public bool Main; }
        /// The screens of this PC, in the order of their number in Windows.
        public static List<Seen> Screens()
        {
            var l = new List<Seen>(); N.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, ref N.RECT r, IntPtr x) { var mi = new N.MONITORINFOEX { Size = 104 }; if (N.GetMonitorInfo(m, ref mi)) l.Add(new Seen { Name = (mi.Device ?? "").Replace(@"\\.\", ""), Area = mi.All, Main = (mi.Flags & 1) == 1 }); return true; }, IntPtr.Zero);
            l.Sort((a, b) => a.Name.Length != b.Name.Length ? a.Name.Length - b.Name.Length : string.CompareOrdinal(a.Name, b.Name)); return l;
        }
        /// All of them, or the one that was chosen. Is that one unplugged? Then the main screen.
        public static List<Seen> Pick(List<Seen> l, string want) { if (want == "all") return l; var one = l.FindAll(s => s.Name == want); return one.Count > 0 ? one : l.FindAll(s => s.Main); }

        // ------------------------------------------------------------ the icon next to the clock
        static void Tray(bool on)
        {
            if (on == trayOn && on) return; if (icon == IntPtr.Zero) { IntPtr big; N.ExtractIconEx(System.Reflection.Assembly.GetExecutingAssembly().Location, 0, out big, out icon, 1); if (big != IntPtr.Zero) N.DestroyIcon(big); }
            var d = new N.NOTIFYICON { Size = Marshal.SizeOf(typeof(N.NOTIFYICON)), Hwnd = main, Id = 1, Flags = 7, Callback = 0x8001, Icon = icon, Tip = "Quillion Christmas" }; if (on) trayOn = N.Shell_NotifyIcon(0, ref d); else if (trayOn) { N.Shell_NotifyIcon(2, ref d); trayOn = false; }
        }
        static void Menu()
        {
            var m = N.CreatePopupMenu(); N.AppendMenu(m, cfg.On && screens.Count > 0 ? 0u : 1u, new IntPtr(2), "Send the snow plough"); N.AppendMenu(m, 0x800, IntPtr.Zero, null); N.AppendMenu(m, 0, new IntPtr(3), "Open Quillion"); N.AppendMenu(m, 0, new IntPtr(4), "Turn Christmas off");
            N.POINT p; N.GetCursorPos(out p); N.SetForegroundWindow(main); int c = N.TrackPopupMenu(m, 0x100 | 0x20, p.X, p.Y, 0, main, IntPtr.Zero); N.DestroyMenu(m);
            if (c == 2) foreach (var s in screens) s.StartTruck(); else if (c == 3) { try { Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location) { UseShellExecute = true }); } catch { } } else if (c == 4) { XmasCfg.Set(dir, "on", "0"); quit = true; }
        }
        static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            if (h == main && m != 0) { if (m == msgExit) { quit = true; return IntPtr.Zero; } if (m == msgTaskbar && trayOn) { trayOn = false; Tray(true); } if (m == 0x8001) { int e = l.ToInt32() & 0xFFFF; if (e == 0x205 || e == 0x202) Menu(); return IntPtr.Zero; } if (m == 0x11 || m == 0x10) { quit = true; } }
            if (m == 0x84) return new IntPtr(-1); /* the mouse goes through */ if (m == 0x21) return new IntPtr(3); /* a click never makes it active */ return N.DefWindowProc(h, m, w, l);
        }
    }

    /// The Windows functions for Christmas.
    static class N
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biX, biY, biUsed, biImportant; }
        [StructLayout(LayoutKind.Sequential)] public struct ULWINFO { public int Size; public IntPtr DcDst, Dst, SizeP, Dc, Src; public int Key; public IntPtr Blend; public int Flags; public IntPtr Dirty; }
        [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int Size; public RECT All, Work; public int Flags; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct MONITORINFOEX { public int Size; public RECT All, Work; public int Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }
        [StructLayout(LayoutKind.Sequential)] public struct POWER { public byte Ac, Battery, Percent, Saver; public int Life, Full; }
        [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr hwnd; public uint message; public IntPtr w, l; public uint time; public POINT pt; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct WNDCLASS { public uint style; public WndProc lpfnWndProc; public int cls, wnd; public IntPtr hInstance, hIcon, hCursor, hbr; public string menu; public string lpszClassName; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct NOTIFYICON { public int Size; public IntPtr Hwnd; public int Id, Flags, Callback; public IntPtr Icon; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip; public int State, Mask; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info; public int Version; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title; public int InfoFlags; public Guid G; public IntPtr Balloon; }
        public delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        public delegate bool MonitorProc(IntPtr m, IntPtr dc, ref RECT r, IntPtr l);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr h);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr h);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER i, int use, out IntPtr bits, IntPtr sec, int off);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool PatBlt(IntPtr dc, int x, int y, int w, int h, int op);
        [DllImport("gdi32.dll")] public static extern bool GdiFlush();
        [DllImport("msimg32.dll")] public static extern bool AlphaBlend(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, BLEND b);
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindowIndirect(IntPtr h, ref ULWINFO i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern ushort RegisterClass(ref WNDCLASS c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr CreateWindowEx(int ex, string c, string t, int s, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
        [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int g, int f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
        [DllImport("user32.dll")] public static extern bool ChangeWindowMessageFilterEx(IntPtr h, uint m, int a, IntPtr p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint r);
        [DllImport("user32.dll")] public static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll")] public static extern uint MsgWaitForMultipleObjectsEx(uint n, IntPtr h, uint ms, uint mask, uint f);
        [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr c, MonitorProc p, IntPtr l);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFOEX i);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, int f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool AppendMenu(IntPtr m, uint f, IntPtr id, string t);
        [DllImport("user32.dll")] public static extern int TrackPopupMenu(IntPtr m, uint f, int x, int y, int r, IntPtr h, IntPtr rc);
        [DllImport("user32.dll")] public static extern bool DestroyMenu(IntPtr m);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int ExtractIconEx(string f, int i, out IntPtr big, out IntPtr small, int n);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern bool Shell_NotifyIcon(int m, ref NOTIFYICON d);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int s);
        [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out POWER p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string n);
        [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] public static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr a, IntPtr b);
    }
}
