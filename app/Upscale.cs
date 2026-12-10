// Quillion - Resolution Boost and upscaler tips: the "DLSS-like" part that works without NVIDIA.
// Resolution Boost lowers the screen resolution while you play, so the GPU draws far fewer pixels (more FPS in
// every game); Windows scales the picture back up to fill the screen. It is temporary: nothing is saved in Windows,
// and Quillion switches back when the game stops, when Quillion closes, and on the next start after a crash.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Pulse
{
    static class Screen
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DEVMODE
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
        const int ENUM_CURRENT = -1, ENUM_REGISTRY = -2, CDS_FULLSCREEN = 0x4;

        static DEVMODE New() { var d = new DEVMODE(); d.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE)); return d; }

        /// The resolution Windows is set to (what the screen goes back to).
        public static int[] Normal()
        {
            var d = New();
            if (!EnumDisplaySettings(null, ENUM_REGISTRY, ref d)) EnumDisplaySettings(null, ENUM_CURRENT, ref d);
            return new[] { d.dmPelsWidth, d.dmPelsHeight, d.dmDisplayFrequency };
        }

        public static int[] Current()
        {
            var d = New();
            EnumDisplaySettings(null, ENUM_CURRENT, ref d);
            return new[] { d.dmPelsWidth, d.dmPelsHeight, d.dmDisplayFrequency };
        }

        /// Lower resolutions with the same shape as the screen (so nothing gets stretched), biggest first.
        public static List<int[]> Lower()
        {
            var n = Normal();
            double ratio = (double)n[0] / n[1];
            var list = new List<int[]>();
            var d = New();
            for (int i = 0; EnumDisplaySettings(null, i, ref d); i++)
            {
                if (d.dmBitsPerPel < 32 || d.dmPelsWidth >= n[0] || d.dmPelsWidth < 960) continue;
                if (Math.Abs((double)d.dmPelsWidth / d.dmPelsHeight - ratio) > 0.02) continue;
                if (!list.Any(m => m[0] == d.dmPelsWidth && m[1] == d.dmPelsHeight)) list.Add(new[] { d.dmPelsWidth, d.dmPelsHeight });
            }
            return list.OrderByDescending(m => m[0]).ToList();
        }

        /// Temporary change (not saved in Windows). Keeps the refresh rate when the screen offers it.
        public static bool Set(int w, int h)
        {
            var n = Normal();
            var d = New();
            DEVMODE best = d; bool found = false;
            for (int i = 0; EnumDisplaySettings(null, i, ref d); i++)
            {
                if (d.dmPelsWidth != w || d.dmPelsHeight != h || d.dmBitsPerPel < 32) continue;
                if (!found || Math.Abs(d.dmDisplayFrequency - n[2]) < Math.Abs(best.dmDisplayFrequency - n[2])) { best = d; found = true; }
            }
            if (!found) return false;
            best.dmFields = 0x80000 | 0x100000 | 0x400000; // width, height, frequency
            return ChangeDisplaySettingsEx(null, ref best, IntPtr.Zero, CDS_FULLSCREEN, IntPtr.Zero) == 0;
        }

        /// Back to what Windows is set to.
        public static void Restore() { ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero); }
    }

    public partial class PulseApp
    {
        bool resBoosted;

        void WireResBoost()
        {
            // Quillion closed or crashed during a boost last time: put the screen back first
            if (Settings.Get("resActive") == "1") { Screen.Restore(); Settings.Set("resActive", null); }
            var toggle = E<ToggleButton>("ResToggle");
            toggle.IsChecked = Settings.Get("resBoost") == "1";
            toggle.Checked += (s, e) => { Settings.Set("resBoost", "1"); RenderResBoost(); };
            toggle.Unchecked += (s, e) => { Settings.Set("resBoost", "0"); ResBoostOff(); RenderResBoost(); };
            E<Button>("ResTry").Click += (s, e) => { if (resBoosted) ResBoostOff(); else ResBoostOn(true); };
            RenderResBoost();
        }

        /// The resolution used while gaming, picked from the levels the screen offers.
        int[] ResTarget()
        {
            var lower = Screen.Lower();
            if (lower.Count == 0) return null;
            var n = Screen.Normal();
            double want = Settings.Get("resLevel") == "perf" ? 0.67 : 0.83;
            return lower.OrderBy(m => Math.Abs((double)m[0] / n[0] - want)).First();
        }

        void RenderResBoost()
        {
            var n = Screen.Normal();
            var target = ResTarget();
            var levels = E<WrapPanel>("ResLevels");
            levels.Children.Clear();
            foreach (var lv in new[] { new[] { "balanced", "Balanced" }, new[] { "perf", "Max FPS" } })
            {
                string key = lv[0];
                bool on = (Settings.Get("resLevel") ?? "balanced") == key;
                var b = new Button { Style = (Style)win.FindResource(on ? "Primary" : "Ghost"), Content = lv[1], Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 8) };
                b.Click += (s, e) => { Settings.Set("resLevel", key); if (resBoosted) ResBoostOn(false); RenderResBoost(); };
                levels.Children.Add(b);
            }
            if (target == null)
            {
                E<TextBlock>("ResState").Text = "Your screen offers no lower resolution with the same shape - Resolution Boost can't help here.";
                E<Button>("ResTry").IsEnabled = false;
                return;
            }
            double saved = 1 - (double)(target[0] * target[1]) / (n[0] * n[1]);
            E<TextBlock>("ResState").Text = (resBoosted ? "ON now: " : "While gaming: ") + n[0] + "×" + n[1] + " → " + target[0] + "×" + target[1]
                + "  ·  the GPU draws " + Math.Round(saved * 100) + "% fewer pixels";
            E<Button>("ResTry").Content = resBoosted ? "Back to normal" : "Try it now";
            E<Button>("ResTry").IsEnabled = true;
        }

        /// manual = the user pressed "Try it now" (works even when the switch is off).
        void ResBoostOn(bool manual)
        {
            if (!manual && Settings.Get("resBoost") != "1") return;
            var t = ResTarget();
            if (t == null) return;
            if (Screen.Set(t[0], t[1]))
            {
                resBoosted = true;
                Settings.Set("resActive", "1");
                Log("Resolution Boost: " + t[0] + "×" + t[1] + " while you play - back to normal when the game stops.", "ok");
            }
            else Log("Resolution Boost: the screen did not accept " + t[0] + "×" + t[1] + ".", "warn");
            RenderResBoost();
        }

        void ResBoostOff()
        {
            if (!resBoosted && Settings.Get("resActive") != "1") return;
            Screen.Restore();
            resBoosted = false;
            Settings.Set("resActive", null);
            Log("Resolution back to normal.", "info");
            RenderResBoost();
        }

        string GpuVendor()
        {
            string g = (E<TextBlock>("InfoGPU").Text ?? "").ToLowerInvariant();
            if (g.Contains("nvidia") || g.Contains("geforce") || g.Contains("rtx")) return "nvidia";
            if (g.Contains("radeon") || g.Contains("amd")) return "amd";
            return "intel";
        }

        /// The "DLSS-like" tip for this game and this GPU: which upscaler to turn on, and where.
        string UpscalerTip(string game)
        {
            string v = GpuVendor();
            string best = v == "nvidia" ? "DLSS" : v == "intel" ? "XeSS (made for Intel graphics) or else FSR" : "FSR";
            switch (game)
            {
                case "Fortnite": return "Upscaling: Settings › Video › Rendering Mode DirectX 12 › Temporal Super Resolution (TSR) on Performance - Fortnite's own DLSS-like upscaler, works on every GPU.";
                case "Counter-Strike 2": return "Upscaling: Video › Advanced › FidelityFX Super Resolution - try 'Balanced' for more FPS.";
                case "Cyberpunk 2077": return "Upscaling: Graphics › Resolution Scaling - " + (v == "nvidia" ? "DLSS (+ Frame Generation on RTX 40)" : "AMD FSR 3 with Frame Generation, or Intel XeSS") + ".";
                case "Marvel Rivals": return "Upscaling: Display › Super Resolution Type - " + (v == "intel" ? "Intel XeSS" : v == "nvidia" ? "NVIDIA DLSS" : "AMD FSR 3") + " on Balanced, and Frame Generation if it shows up.";
                case "The Finals": return "Upscaling: Video › Upscaling Method - " + (v == "intel" ? "Intel XeSS" : v == "nvidia" ? "DLSS" : "AMD FSR") + ".";
                case "Palworld": return "Upscaling: Graphics › Upscaling - " + (v == "intel" ? "XeSS" : v == "nvidia" ? "DLSS" : "FSR") + " on Performance.";
                case "Warframe": return "Upscaling: Display › Upscaling - AMD FSR 2 on Balanced.";
                case "Apex Legends": return "No DLSS-like option here - use Adaptive Resolution FPS Target (set it to your screen's Hz) or Resolution Boost.";
                case "Valorant": case "Roblox": case "League of Legends": case "Minecraft": case "Minecraft Java":
                    return "This game has no DLSS-like upscaler - Resolution Boost (above) is the way to get that extra FPS.";
                default: return "Upscaling: look in the game's video settings for " + best + " (or 'Resolution scale' / 'Render scale') - set it to Balanced. That's the DLSS-like way to get much more FPS. No such option? Use Resolution Boost.";
            }
        }
    }
}
