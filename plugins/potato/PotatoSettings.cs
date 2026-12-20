// Potato mode: which graphics settings of a game go down, and the size of the screen.
// Only settings files that the game itself writes from its own menu are changed, and only lines that are already there.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace QuillionPotato
{
    /// One line in a settings file that went down, to put it back later.
    class PotatoChange { public string Key, Old, New; }

    static class PotatoSettings
    {
        /// The new value for a setting, or null when it must stay. level: 0 light, 1 potato, 2 mashed.
        static string Low(string kind, string key, string old, int level)
        {
            if (kind == "roblox") return key == "SavedQualityLevel" ? (level == 0 ? "3" : "1") : null;
            if (kind == "minecraft")
                switch (key)
                {
                    case "graphicsMode": case "mipmapLevels": case "biomeBlendRadius": return "0";
                    case "renderDistance": return new[] { "8", "6", "4" }[level];
                    case "simulationDistance": return "5";
                    case "entityShadows": return "false";
                    case "entityDistanceScaling": return level == 0 ? "0.75" : "0.5";
                    case "renderClouds": return old.StartsWith("\"") ? "\"false\"" : "false";
                    case "ao": return Regex.IsMatch(old, @"^\d") ? "0" : "false";
                    default: return null;
                }
            if (kind != "unreal") return null;
            if (key == "sg.ResolutionQuality") return new[] { "85", "70", "50" }[level];
            if (Regex.IsMatch(key, @"^sg\.\w+Quality$")) return "0";
            switch (key) // Fortnite
            {
                case "PreferredFeatureLevel": return level == 0 ? null : "es31"; // its Performance mode
                case "MeshQuality": return level == 0 ? null : "0";
                case "bMotionBlur": case "bShowGrass": return "False";
                default: return null;
            }
        }

        static Regex Lines(string kind)
        {
            return kind == "roblox" ? new Regex("(<token name=\"(?<k>\\w+)\">)(?<v>[^<]*)(?=</token>)", RegexOptions.ExplicitCapture)
                : new Regex(kind == "minecraft" ? @"^(?<k>\w+):(?<v>[^\r\n]*)" : @"^(?<k>[\w.]+)=(?<v>[^\r\n]*)", RegexOptions.Multiline);
        }
        static string With(Match m, string value) { return m.Value.Substring(0, m.Groups["v"].Index - m.Index) + value; }
        static bool Number(string s, out double x) { return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out x); }
        static bool Same(string a, string b)
        {
            double x, y; if (Number(a, out x) && Number(b, out y)) return Math.Abs(x - y) < 0.001;
            return string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static string Lower(string kind, string text, int level, List<PotatoChange> changes)
        {
            return Lines(kind).Replace(text, m =>
            {
                string k = m.Groups["k"].Value, v = m.Groups["v"].Value, n = Low(kind, k, v, level);
                if (n == null || Same(v, n) || changes.Any(c => c.Key == k)) return m.Value;
                // already lower: leave it. Only 0 in these two means "let the game choose", and that is not low
                double x, y; bool auto = (kind == "roblox" || k == "sg.ResolutionQuality") && Same(v, "0");
                if (!auto && Number(v, out x) && Number(n, out y) && x < y) return m.Value;
                changes.Add(new PotatoChange { Key = k, Old = v, New = n });
                return With(m, n);
            });
        }

        /// Puts the old values back. A setting that you changed in the game in the meantime stays how you want it.
        public static string Back(string kind, string text, List<PotatoChange> changes)
        {
            var left = changes.ToList();
            return Lines(kind).Replace(text, m =>
            {
                var c = left.FirstOrDefault(x => x.Key == m.Groups["k"].Value); if (c == null) return m.Value;
                left.Remove(c);
                return Same(m.Groups["v"].Value, c.New) ? With(m, c.Old) : m.Value;
            });
        }

        /// Changes a file and keeps its encoding. false: it is gone or read-only, and nothing was changed.
        public static bool Edit(string file, Func<string, string> change)
        {
            if (!File.Exists(file) || (File.GetAttributes(file) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0) return false;
            string text; Encoding enc; var raw = File.ReadAllBytes(file);
            using (var r = new StreamReader(new MemoryStream(raw), new UTF8Encoding(false, true), true)) { text = r.ReadToEnd(); enc = r.CurrentEncoding; }
            string now = change(text); if (now == text) return true;
            bool bom = enc.GetPreamble().Length > 0 && raw.Take(enc.GetPreamble().Length).SequenceEqual(enc.GetPreamble());
            var all = (bom ? enc.GetPreamble() : new byte[0]).Concat(enc.GetBytes(now)).ToArray();
            using (var f = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.Read)) { f.Write(all, 0, all.Length); f.SetLength(all.Length); }
            return true;
        }
    }

    /// The resolution of the main screen, only for now: Windows keeps its own setting.
    static class PotatoScreen
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string device, ref DEVMODE dm, IntPtr hwnd, int flags, IntPtr param);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string device, IntPtr dm, IntPtr hwnd, int flags, IntPtr param);
        static DEVMODE New() { var d = new DEVMODE(); d.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)); return d; }

        /// What Windows is set to: width, height, refresh rate.
        public static int[] Normal() { var d = New(); if (!EnumDisplaySettings(null, -2, ref d)) EnumDisplaySettings(null, -1, ref d); return new[] { d.dmPelsWidth, d.dmPelsHeight, d.dmDisplayFrequency }; }
        public static int[] Current() { var d = New(); EnumDisplaySettings(null, -1, ref d); return new[] { d.dmPelsWidth, d.dmPelsHeight }; }

        /// Lower sizes with the same shape as the screen, so nothing is stretched.
        public static List<int[]> Sizes()
        {
            var n = Normal(); var list = new List<int[]>(); if (n[1] == 0) return list; var d = New();
            for (int i = 0; EnumDisplaySettings(null, i, ref d); i++)
                if (d.dmBitsPerPel >= 32 && d.dmPelsWidth < n[0] && d.dmPelsWidth >= 800 && Math.Abs((double)d.dmPelsWidth / d.dmPelsHeight - (double)n[0] / n[1]) < 0.02 && !list.Any(m => m[0] == d.dmPelsWidth && m[1] == d.dmPelsHeight))
                    list.Add(new[] { d.dmPelsWidth, d.dmPelsHeight });
            return list;
        }
        /// The size closest to what the level wants, or null when the screen has nothing lower.
        public static int[] For(int level, int width, List<int[]> sizes)
        {
            double want = new[] { 0.8, 0.67, 0.5 }[level];
            return sizes.OrderBy(m => Math.Abs((double)m[0] / width - want)).ThenBy(m => m[0]).FirstOrDefault();
        }
        public static bool Set(int w, int h)
        {
            int hz = Normal()[2]; DEVMODE d = New(), best = d; bool found = false;
            for (int i = 0; EnumDisplaySettings(null, i, ref d); i++)
                if (d.dmPelsWidth == w && d.dmPelsHeight == h && d.dmBitsPerPel >= 32 && (!found || Math.Abs(d.dmDisplayFrequency - hz) < Math.Abs(best.dmDisplayFrequency - hz))) { best = d; found = true; }
            if (!found) return false;
            best.dmFields = 0x80000 | 0x100000 | 0x400000; // width, height, refresh rate
            return ChangeDisplaySettingsEx(null, ref best, IntPtr.Zero, 4 /* only for now */, IntPtr.Zero) == 0;
        }
        public static void Back() { ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero); }
    }
}
