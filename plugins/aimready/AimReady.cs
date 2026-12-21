// Quillion plugin: Aim ready. Turns off mouse acceleration ("Enhance pointer precision"), can set the Windows
// pointer speed to 1:1, and measures how often your mouse reports (polling rate). Only Windows settings of your
// own account change, and both switches put back exactly what you had.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Quillion;
using Quillion.Kit;

namespace QuillionAimReady
{
    static class MouseSet
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, int[] data, uint ini);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, IntPtr data, uint ini);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, ref int data, uint ini);
        const uint GETMOUSE = 0x0003, SETMOUSE = 0x0004, GETSPEED = 0x0070, SETSPEED = 0x0071, SAVE = 0x01 | 0x02;

        /// threshold 1, threshold 2, acceleration (0 = off).
        public static int[] Accel() { var a = new int[3]; SystemParametersInfo(GETMOUSE, 0, a, 0); return a; }
        public static void SetAccel(int[] a) { SystemParametersInfo(SETMOUSE, 0, a, SAVE); }
        /// 1 to 20; 10 is the middle (6 of 11 in Settings), where one count of the mouse is one pixel.
        public static int Speed() { int s = 10; SystemParametersInfo(GETSPEED, 0, ref s, 0); return s; }
        public static void SetSpeed(int s) { SystemParametersInfo(SETSPEED, 0, new IntPtr(Math.Max(1, Math.Min(20, s))), SAVE); }
    }

    public class AimReadyPlugin : Plugin
    {
        const string OldAccel = "aimready.oldaccel", OldSpeed = "aimready.oldspeed";
        StackPanel output; Button go; bool measuring;

        public override IEnumerable<PluginTweak> Tweaks()
        {
            yield return new PluginTweak
            {
                Id = "aim_noaccel", Name = "Mouse acceleration off", Recommended = true,
                Desc = "Windows moves the pointer further when you move the mouse fast (\"Enhance pointer precision\"). Then the same hand movement does not always go the same distance, and that is bad for aim. With it off, your muscle memory works. Most games read the mouse raw and ignore this, but menus, Roblox and Minecraft do not.",
                Available = () => Desk.SameUser,
                IsOn = () => MouseSet.Accel()[2] == 0,
                TurnOn = () =>
                {
                    if (Q.Testing) return; var a = MouseSet.Accel(); if (a[2] == 0) return;
                    Q.Set(OldAccel, string.Join(",", a)); MouseSet.SetAccel(new[] { 0, 0, 0 });
                },
                TurnOff = () =>
                {
                    if (Q.Testing) return; var old = (Q.Get(OldAccel) ?? "6,10,1").Split(',').Select(s => { int n; return int.TryParse(s, out n) ? n : 0; }).ToArray();
                    if (old.Length != 3 || old[2] == 0) old = new[] { 6, 10, 1 };
                    MouseSet.SetAccel(old); Q.Set(OldAccel, null);
                }
            };
            yield return new PluginTweak
            {
                Id = "aim_speed1to1", Name = "Windows pointer speed 1:1", Advanced = true,
                Desc = "Sets the pointer speed in Windows to the middle (6 of 11). There one step of your mouse is one pixel, so nothing is skipped or doubled. Change your speed with the DPI of your mouse instead. Your pointer can feel faster or slower on the desktop after this.",
                Available = () => Desk.SameUser,
                IsOn = () => MouseSet.Speed() == 10,
                TurnOn = () => { if (Q.Testing) return; int s = MouseSet.Speed(); if (s == 10) return; Q.Set(OldSpeed, s.ToString()); MouseSet.SetSpeed(10); },
                TurnOff = () => { if (Q.Testing) return; int s; if (!int.TryParse(Q.Get(OldSpeed), out s) || s == 10) return; MouseSet.SetSpeed(s); Q.Set(OldSpeed, null); }
            };
        }

        public override void Show(string page, StackPanel to)
        {
            var list = new StackPanel(); to.Children.Add(list); Q.TweakList(this, list, "MOUSE");
            if (!Desk.SameUser) to.Children.Add(Q.Text("Quillion runs as another account than yours, so it cannot change your mouse settings. Start Quillion from your own account.", "Small", 8));

            var card = Q.Section(to, "How fast does my mouse report?");
            card.Children.Add(Q.Text("A gaming mouse tells the PC where it is 500 to 1000 times a second (polling rate). At 125 Hz your aim feels a bit slower. Click the button and move your mouse in fast circles for 3 seconds.", "Small", 2));
            go = Q.Button("Test my mouse", "Primary", b => Measure()); go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0); card.Children.Add(go);
            output = new StackPanel { Margin = new Thickness(0, 12, 0, 0) }; card.Children.Add(output);
            to.Children.Add(Q.Text("Your sensitivity itself: train it on the Aim lab page.", "Small", 18));
        }

        void Measure()
        {
            if (measuring) return; output.Children.Clear();
            RawMouse raw;
            try { raw = new RawMouse(Q.Window); } catch (Exception ex) { output.Children.Add(Q.Text("Could not read the mouse: " + ex.Message, "Small")); return; }
            measuring = true; go.IsEnabled = false;
            var buckets = new List<int>(); int now = 0; var sw = Stopwatch.StartNew(); long next = 100;
            var status = Q.Text("Move your mouse in circles now...", "Value"); output.Children.Add(status);
            raw.Moved += (dx, dy, b) => { if (dx != 0 || dy != 0) now++; };
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
            t.Tick += (s, e) =>
            {
                while (sw.ElapsedMilliseconds >= next) { buckets.Add(now); now = 0; next += 100; }
                if (sw.ElapsedMilliseconds < 3500) return;
                t.Stop(); raw.Dispose(); measuring = false; go.IsEnabled = true; output.Children.Clear();
                int hz = RawMouse.Rate(buckets);
                output.Children.Add(Q.Text(hz == 0 ? "Not enough movement. Try again and keep moving the mouse." : "About " + hz + " Hz", "H2"));
                if (hz > 0) output.Children.Add(Q.Text(Verdict(hz), "Small", 4));
            };
            t.Start();
        }

        public static string Verdict(int hz)
        {
            if (hz <= 150) return "125 Hz is the slowest setting. If your mouse has its own app (Logitech G HUB, Razer Synapse, ...) or a button under it, set it to 1000 Hz.";
            if (hz < 900) return hz + " Hz is fine. 1000 Hz is a little smoother, if your mouse can do it.";
            if (hz <= 1100) return "1000 Hz: perfect for gaming.";
            return hz + " Hz is very fast. If games stutter on an older PC, try 1000 Hz.";
        }

        public override void Test(Action<string, bool> ok)
        {
            ok("aimready: 1000 Hz is seen", RawMouse.Rate(Enumerable.Repeat(98, 20).Concat(Enumerable.Repeat(0, 10)).ToList()) == 1000);
            ok("aimready: 125 Hz is seen", RawMouse.Rate(Enumerable.Repeat(12, 25).ToList()) == 125);
            ok("aimready: no movement is no result", RawMouse.Rate(new List<int> { 0, 1, 2 }) == 0);
            ok("aimready: advice for a slow mouse", Verdict(125).Contains("1000 Hz"));
            ok("aimready: its switches are there", Tweaks().Count() == 2);
            ok("aimready: reads the mouse settings", MouseSet.Accel().Length == 3 && MouseSet.Speed() >= 1);
        }
    }
}
