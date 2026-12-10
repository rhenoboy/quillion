// Quillion - Frame Gen link with Lossless Scaling (a separate paid app by THS that does the frame generation).
// Quillion never copies or ships Lossless Scaling: it finds your own copy, can set it up for your PC
// (LSFG 3, X2, performance mode), starts it with your game and presses its hotkey for you.
// Plus Smooth Play: Windows' own variable refresh rate + optimizations for windowed games.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Xml;

namespace Pulse
{
    static class Lossless
    {
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        public const string SteamId = "993090";

        public static string SettingsFile { get { return Path.Combine(DeskUser.Profile, "AppData\\Local\\Lossless Scaling\\Settings.xml"); } }
        public static bool Installed { get { return File.Exists(SettingsFile) || Exe != null; } }
        public static bool Running { get { return Process.GetProcessesByName("LosslessScaling").Length > 0; } }

        public static string Exe
        {
            get
            {
                string steam = Reg.Str("HKLM\\SOFTWARE\\WOW6432Node\\Valve\\Steam", "InstallPath") ?? Reg.Str("HKLM\\SOFTWARE\\Valve\\Steam", "InstallPath");
                if (steam == null) return null;
                var libs = new System.Collections.Generic.List<string> { steam };
                try
                {
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Path.Combine(steam, "steamapps\\libraryfolders.vdf")), "\"path\"\\s+\"([^\"]+)\""))
                        libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
                }
                catch { }
                return libs.Select(l => Path.Combine(l, "steamapps\\common\\Lossless Scaling\\LosslessScaling.exe")).FirstOrDefault(File.Exists);
            }
        }

        /// What the first profile is set to, in plain words ("LSFG 3.1 · X2 · performance").
        public static string Summary()
        {
            try
            {
                var p = FirstProfile(Load());
                if (p == null) return null;
                string fg = Val(p, "FrameGeneration");
                if (fg == "Off" || string.IsNullOrEmpty(fg)) return "frame generation is off";
                string name = fg == "LSFG3" ? "LSFG 3.1" : fg == "LSFG2" ? "LSFG 2.3" : fg == "LSFG1" ? "LSFG 1.1" : fg;
                string mult = fg == "LSFG3" ? (Val(p, "LSFG3Mode1") == "ADAPTIVE" ? "adaptive " + Val(p, "LSFG3Target") + " FPS" : "X" + Val(p, "LSFG3Multiplier")) : Val(p, "LSFG2Mode");
                return name + " · " + mult + (Val(p, "LSFGSize") == "PERFORMANCE" ? " · performance mode" : "");
            }
            catch { return null; }
        }

        static XmlDocument Load() { var d = new XmlDocument(); d.Load(SettingsFile); return d; }
        static XmlElement FirstProfile(XmlDocument d) { return d.SelectSingleNode("/Settings/GameProfiles/Profile") as XmlElement; }
        static string Val(XmlElement p, string name) { var n = p[name]; return n == null ? "" : n.InnerText; }
        static void Set(XmlElement p, string name, string value) { var n = p[name]; if (n == null) { n = p.OwnerDocument.CreateElement(name); p.AppendChild(n); } n.InnerText = value; }

        /// Recommended frame gen for this PC in the first ("Default") profile. Lossless Scaling must be closed
        /// (it writes its own settings when it exits). A backup of the original file is kept once.
        public static void SetUp(bool weakGpu)
        {
            string backup = Path.Combine(Path.GetDirectoryName(SettingsFile), "Settings.before-quillion.xml");
            if (!File.Exists(backup)) File.Copy(SettingsFile, backup);
            var d = Load();
            var p = FirstProfile(d);
            if (p == null) throw new Exception("no profile found");
            Set(p, "FrameGeneration", "LSFG3");      // the newest and best frame generation
            Set(p, "LSFG3Mode1", "FIXED");
            Set(p, "LSFG3Multiplier", "2");          // 40 FPS -> 80 FPS: the smoothest with the least lag
            Set(p, "LSFGSize", weakGpu ? "PERFORMANCE" : "BALANCED");
            Set(p, "LSFGFlowScale", weakGpu ? "75" : "100");
            Set(p, "ScalingType", "Off");            // frame gen only, no extra scaling
            Set(p, "DrawFps", "true");
            d.Save(SettingsFile);
        }

        /// The hotkey from Lossless Scaling's settings (default Ctrl + Alt + S), pressed for you.
        public static string HotkeyText()
        {
            try
            {
                var s = Load().DocumentElement;
                string key = s["Hotkey"] != null ? s["Hotkey"].InnerText : "S", mods = s["HotkeyModifierKeys"] != null ? s["HotkeyModifierKeys"].InnerText : "Alt Control";
                return string.Join(" + ", mods.Split(' ').Where(m => m != "").Select(m => m == "Control" ? "Ctrl" : m == "Windows" ? "Win" : m).Concat(new[] { key }));
            }
            catch { return "Ctrl + Alt + S"; }
        }

        public static bool PressHotkey()
        {
            string key = "S", mods = "Alt Control";
            try { var s = Load().DocumentElement; if (s["Hotkey"] != null) key = s["Hotkey"].InnerText; if (s["HotkeyModifierKeys"] != null) mods = s["HotkeyModifierKeys"].InnerText; } catch { }
            byte vk;
            if (key.Length == 1 && char.IsLetterOrDigit(key[0])) vk = (byte)char.ToUpperInvariant(key[0]);
            else if (key.StartsWith("F") && key.Length <= 3) { int f; if (!int.TryParse(key.Substring(1), out f)) return false; vk = (byte)(0x6F + f); }
            else return false;
            var down = new System.Collections.Generic.List<byte>();
            if (mods.Contains("Control")) down.Add(0x11);
            if (mods.Contains("Alt")) down.Add(0x12);
            if (mods.Contains("Shift")) down.Add(0x10);
            if (mods.Contains("Windows")) down.Add(0x5B);
            foreach (var m in down) keybd_event(m, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, 2, UIntPtr.Zero);
            foreach (var m in Enumerable.Reverse(down)) keybd_event(m, 0, 2, UIntPtr.Zero);
            return true;
        }
    }

    public partial class PulseApp
    {
        int fgPid; // game that already got frame gen this session (the hotkey turns it on AND off, so only once)

        void WireFrameGen()
        {
            var auto = E<ToggleButton>("FgAuto");
            auto.IsChecked = Settings.Get("fgAuto") == "1";
            auto.Checked += (s, e) => Settings.Set("fgAuto", "1");
            auto.Unchecked += (s, e) => Settings.Set("fgAuto", "0");
            E<Button>("FgSetup").Click += (s, e) => FrameGenSetUp();
            E<Button>("FgNow").Click += (s, e) => FrameGenSoon(null);
            E<Button>("FgGet").Click += (s, e) => OpenLink("steam://store/" + Lossless.SteamId, "Opened Lossless Scaling in Steam.");
            var smooth = E<ToggleButton>("SmoothToggle");
            smooth.IsChecked = SmoothPlayOn();
            smooth.Checked += (s, e) => SetSmoothPlay(true);
            smooth.Unchecked += (s, e) => SetSmoothPlay(false);
            RenderFrameGen();
        }

        void RenderFrameGen()
        {
            bool have = Lossless.Installed;
            E<FrameworkElement>("FgGet").Visibility = have ? Visibility.Collapsed : Visibility.Visible;
            foreach (var n in new[] { "FgSetup", "FgNow", "FgAuto" }) E<FrameworkElement>(n).IsEnabled = have;
            string sum = have ? Lossless.Summary() : null;
            E<TextBlock>("FgState").Text = !have ? "Lossless Scaling is not installed - it's a separate app on Steam (about €7) that does the frame generation."
                : "Your Lossless Scaling: " + (sum ?? "found") + "  ·  hotkey " + Lossless.HotkeyText() + (Lossless.Running ? "  ·  running" : "");
        }

        /// Puts the recommended frame gen settings in Lossless Scaling (closes and restarts it if it is open).
        void FrameGenSetUp()
        {
            bool weak = GpuVendor() == "intel" || gpuCount < 2;
            bool wasRunning = Lossless.Running;
            Bg("Frame Gen set-up", () =>
            {
                foreach (var p in Process.GetProcessesByName("LosslessScaling")) { try { p.CloseMainWindow(); p.WaitForExit(5000); } catch { } finally { p.Dispose(); } }
                if (Lossless.Running) return "Close Lossless Scaling first, then try again.";
                Lossless.SetUp(weak);
                return null;
            }, err =>
            {
                if (err != null) { Log(err, "warn"); return; }
                Log("Lossless Scaling set up: LSFG 3.1, X2" + (weak ? ", performance mode (best for laptop graphics)" : "") + ".", "ok");
                if (wasRunning) StartLossless();
                RenderFrameGen();
            });
        }

        void StartLossless()
        {
            if (Lossless.Running) return;
            try { Discord.Uri("steam://rungameid/" + Lossless.SteamId); } catch { }
        }

        /// Starts Lossless Scaling (if needed), waits until a game is in front, then presses the frame gen hotkey.
        /// game = the game to wait for (null = whatever is in front after 5 seconds).
        void FrameGenSoon(GameInfo game)
        {
            if (!Lossless.Installed) return;
            StartLossless();
            Log("Frame Gen: switch to your game - it turns on in a few seconds (" + Lossless.HotkeyText() + ").", "info");
            int tries = 0;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(game == null ? 5 : 2) };
            t.Tick += (s, e) =>
            {
                tries++;
                uint fg = 0;
                try { Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out fg); } catch { }
                bool ready = Lossless.Running && (game == null ? fg != (uint)Process.GetCurrentProcess().Id : (int)fg == game.Pid);
                if (ready)
                {
                    t.Stop();
                    // give Lossless Scaling a moment after it starts
                    var go = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                    go.Tick += (s2, e2) => { go.Stop(); if (Lossless.PressHotkey()) Log("Frame Gen turned on - press " + Lossless.HotkeyText() + " in the game to turn it off.", "ok"); };
                    go.Start();
                }
                else if (tries > 45) { t.Stop(); Log("Frame Gen: the game did not come to the front - press " + Lossless.HotkeyText() + " yourself in the game.", "warn"); }
            };
            t.Start();
        }

        /// The game watcher calls this: a game came to the front and "Frame Gen with my games" is on.
        void FrameGenOnGame(GameInfo g)
        {
            if (g == null) { fgPid = 0; return; }
            if (Settings.Get("fgAuto") != "1" || !g.Foreground || fgPid == g.Pid || !Lossless.Installed) return;
            fgPid = g.Pid;
            FrameGenSoon(g);
        }

        // ------------------------------------------------------------ Smooth Play (Windows' own settings)
        const string DxKey = "HKCU\\Software\\Microsoft\\DirectX\\UserGpuPreferences";

        bool SmoothPlayOn()
        {
            string v = Reg.Str(DxKey, "DirectXUserGlobalSettings") ?? "";
            return v.Contains("VRROptimizeEnable=1") && v.Contains("SwapEffectUpgradeEnable=1");
        }

        /// Variable refresh rate (the screen follows the game's FPS when it supports it) + optimizations for
        /// windowed games (smoother and less delay in borderless). Same switches as Windows Settings › Display › Graphics.
        void SetSmoothPlay(bool on)
        {
            string v = Reg.Str(DxKey, "DirectXUserGlobalSettings") ?? "";
            var parts = v.Split(';').Where(p => p.Trim() != "" && !p.StartsWith("VRROptimizeEnable=") && !p.StartsWith("SwapEffectUpgradeEnable=")).ToList();
            parts.Add("VRROptimizeEnable=" + (on ? "1" : "0"));
            parts.Add("SwapEffectUpgradeEnable=" + (on ? "1" : "0"));
            try { Reg.SetString(DxKey, "DirectXUserGlobalSettings", string.Join(";", parts) + ";"); Log(on ? "Smooth Play on: variable refresh rate + optimizations for windowed games (restart the game to use it)." : "Smooth Play off.", "ok"); }
            catch (Exception ex) { Log("Smooth Play: " + ex.Message, "warn"); }
        }
    }
}
