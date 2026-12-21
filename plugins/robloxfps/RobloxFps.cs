// Quillion plugin: Roblox FPS. Roblox has its own setting "Maximum Frame Rate". This sets it to what your screen can
// show, in the settings file Roblox writes itself, and only the line that is already there. No FPS unlockers and no
// FFlags: those change the game client, and Roblox does not allow them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Quillion;
using Quillion.Kit;

namespace QuillionRobloxFps
{
    static class Cap
    {
        public static readonly Regex Line = new Regex("(<int name=\"FramerateCap\">)(-?\\d+)(</int>)");
        public static List<string> Files()
        {
            var list = new List<string>();
            foreach (var d in new[] { "Roblox", "RobloxPCGDK" })
            {
                string dir = Path.Combine(Desk.Local, d); if (!Directory.Exists(dir)) continue;
                list.AddRange(Directory.GetFiles(dir, "GlobalBasicSettings_*.xml").Where(f => Regex.IsMatch(f, @"_\d+\.xml$")));
            }
            return list;
        }
        public static int? Read(string text) { var m = Line.Match(text); return m.Success ? (int?)int.Parse(m.Groups[2].Value) : null; }
        public static string Set(string text, int fps) { return Line.Replace(text, m => m.Groups[1].Value + fps + m.Groups[3].Value); }
        /// The choices Roblox has (60, 144, 240) that are closest to the screen, never below 60.
        public static int For(int hz) { return hz >= 200 ? 240 : hz >= 120 ? 144 : 60; }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc, int what);
        public static int ScreenHz() { var dc = GetDC(IntPtr.Zero); try { return GetDeviceCaps(dc, 116 /*VREFRESH*/); } finally { ReleaseDC(IntPtr.Zero, dc); } }
    }

    public class RobloxFpsPlugin : Plugin
    {
        TextBlock state;

        public override void Show(string page, StackPanel to)
        {
            int hz = Cap.ScreenHz(), want = Cap.For(hz);
            var card = Q.Section(to, "Maximum Frame Rate");
            card.Children.Add(Q.Text("Roblox stops at 60 FPS unless you raise its own setting. Your screen shows " + hz + " Hz, so " + want + " FPS fits it. This uses the setting of Roblox itself: allowed, no unlocker.", "Small", 2));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            row.Children.Add(Q.Button("Set to " + want + " FPS", "Primary", b => Apply(want)));
            var back = Q.Button("Back to 60", "Ghost", b => Apply(60)); back.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(back);
            card.Children.Add(row);
            state = Q.Text("", "Small", 10); card.Children.Add(state); Status();
            to.Children.Add(Q.Text("Roblox writes this file when it closes, so close Roblox first. More FPS than your screen shows gives no smoother picture, only more heat.", "Small", 18));
        }

        void Status()
        {
            var files = Cap.Files(); var now = files.Select(f => { try { return Cap.Read(File.ReadAllText(f)); } catch { return null; } }).FirstOrDefault(x => x != null);
            state.Text = files.Count == 0 ? "Roblox settings not found. Play Roblox once, then come back."
                : now == null ? "Open Roblox once, go to Settings and change Maximum Frame Rate one time (to anything). Then Roblox has the setting and Quillion can set it."
                : "Now: " + (now <= 0 ? "no limit" : now + " FPS") + ".";
        }

        void Apply(int fps)
        {
            if (Q.Testing) return;
            if (Desk.Running("RobloxPlayerBeta", "Windows10Universal")) { Q.Ask("Close Roblox first: it writes its own settings when it closes."); return; }
            int n = 0;
            foreach (var f in Cap.Files()) try { if (Cap.Read(File.ReadAllText(f)) != null && Desk.Edit(f, t => Cap.Set(t, fps))) n++; } catch { }
            Q.Log(n > 0 ? "Roblox: Maximum Frame Rate is " + fps + "." : "Roblox does not have the setting yet: change it once in Roblox itself.", n > 0 ? "ok" : "warn");
            Status();
        }

        public override void Test(Action<string, bool> ok)
        {
            string x = "<Item><Properties><int name=\"FramerateCap\">60</int><int name=\"GraphicsQualityLevel\">5</int></Properties></Item>";
            ok("robloxfps: reads it", Cap.Read(x) == 60);
            ok("robloxfps: sets only that line", Cap.Set(x, 144).Contains(">144<") && Cap.Set(x, 144).Contains("GraphicsQualityLevel\">5<"));
            ok("robloxfps: no line, no change", Cap.Read("<int name=\"Other\">1</int>") == null);
            ok("robloxfps: fits the screen", Cap.For(60) == 60 && Cap.For(144) == 144 && Cap.For(165) == 144 && Cap.For(240) == 240);
        }
    }
}
