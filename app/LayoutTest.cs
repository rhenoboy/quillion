// Quillion V2: tests of the five menu positions and of the first run logic (part of --profiletest).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Pulse
{
    public partial class PulseApp
    {
        /// The result lines of LayoutTests ("ok name" or "FAIL name"), read by the profile test.
        string layoutTestReport = "";

        void LayoutTests()
        {
            var rep = new StringBuilder();
            Action<string, bool> ok = delegate(string n, bool c) { rep.AppendLine((c ? "ok   " : "FAIL ") + n); };
            string layout0 = Settings.Get("layout"), look0 = Settings.Get("look"), corners0 = Settings.Get("corners"), accent0 = Settings.Get("accent");
            double w0 = win.Width, h0 = win.Height;
            try
            {
                Settings.SetMem("look", null); Settings.SetMem("corners", null); Settings.SetMem("accent", null); ApplyLook(); // the pictures show the normal look and colour, not one left by an earlier test
                var frame = E<Grid>("Frame");
                Action settle = delegate { for (int i = 0; i < 4; i++) { DoEvents(); Thread.Sleep(15); } win.UpdateLayout(); };
                // the rectangle of an element inside the frame
                Func<FrameworkElement, Rect> box = delegate(FrameworkElement el) { Point p = el.TranslatePoint(new Point(0, 0), frame); return new Rect(p.X, p.Y, el.ActualWidth, el.ActualHeight); };
                Func<Rect, bool> inside = delegate(Rect r) { return r.Width > 0 && r.Height > 0 && r.Left >= -1 && r.Top >= -1 && r.Right <= frame.ActualWidth + 1 && r.Bottom <= frame.ActualHeight + 1; };
                var sizes = new[] { new Size(win.MinWidth, win.MinHeight), new Size(1600, 1000) };
                // what the grid must look like for a mode, written out from the rules (not read back from the app)
                Func<string, string> expect = delegate(string m)
                {
                    bool bottom = m == "Bottom", bar = m == "Top" || bottom, right = m == "Right";
                    string star = new GridLength(1, GridUnitType.Star).ToString(), auto = GridLength.Auto.ToString();
                    string s = "rows " + (bottom ? star : auto) + "," + (bottom ? auto : star) + " cols " + (right ? star : auto) + "," + (right ? auto : star);
                    if (bar) s += " menu r" + (bottom ? 1 : 0) + " c0 rs1 cs2 content r" + (bottom ? 0 : 1) + " c0 rs1 cs2 contentrow0 " + new GridLength(bottom ? 44 : 18).ToString();
                    else s += " menu r0 c" + (right ? 1 : 0) + " rs2 cs1 content r0 c" + (right ? 0 : 1) + " rs2 cs1 contentrow0 " + new GridLength(44).ToString();
                    s += m == "Top" ? " buttons in SideDock" : " buttons in MainArea r0";
                    return s;
                };
                Func<string> actual = delegate
                {
                    var f = E<Grid>("Frame"); var sd = E<Border>("Sidebar"); var mn = E<Grid>("MainArea"); var cp = E<StackPanel>("CaptionPanel");
                    string s = "rows " + f.RowDefinitions[0].Height + "," + f.RowDefinitions[1].Height + " cols " + f.ColumnDefinitions[0].Width + "," + f.ColumnDefinitions[1].Width;
                    s += " menu r" + Grid.GetRow(sd) + " c" + Grid.GetColumn(sd) + " rs" + Grid.GetRowSpan(sd) + " cs" + Grid.GetColumnSpan(sd);
                    s += " content r" + Grid.GetRow(mn) + " c" + Grid.GetColumn(mn) + " rs" + Grid.GetRowSpan(mn) + " cs" + Grid.GetColumnSpan(mn) + " contentrow0 " + mn.RowDefinitions[0].Height;
                    s += ReferenceEquals(cp.Parent, E<DockPanel>("SideDock")) ? " buttons in SideDock" : ReferenceEquals(cp.Parent, mn) ? " buttons in MainArea r" + Grid.GetRow(cp) : " buttons somewhere else";
                    return s;
                };
                string lastMode = "start";
                // switches to a mode and checks the same things every time; full = also open every page and take pictures
                Action<string, bool> visit = delegate(string mode, bool full)
                {
                    string tag = full ? "layout " + mode : "layout " + lastMode + " -> " + mode;
                    lastMode = mode;
                    Settings.SetMem("layout", mode);
                    ApplyLayout();
                    ok(tag + ": opens", layoutMode == mode);
                    string want = expect(mode), got = actual();
                    ok(tag + ": rows, columns, menu and content places are right" + (want == got ? "" : " - want [" + want + "] got [" + got + "]"), want == got);
                    ok(tag + ": window buttons are inside the window (parent)", ReferenceEquals(E<StackPanel>("CaptionPanel").Parent, mode == "Top" ? (object)E<DockPanel>("SideDock") : E<Grid>("MainArea")));
                    foreach (var sz in sizes)
                    {
                        win.Width = sz.Width; win.Height = sz.Height; settle();
                        string at = tag + " at " + (int)sz.Width + "x" + (int)sz.Height;
                        var side = box(E<Border>("Sidebar")); var main = box(E<Grid>("MainArea")); var cap = box(E<StackPanel>("CaptionPanel"));
                        ok(at + ": menu is inside the window", inside(side));
                        ok(at + ": window buttons are inside the window", inside(cap));
                        var inter = Rect.Intersect(side, main);
                        ok(at + ": menu and content do not cover each other", inter.IsEmpty || inter.Width < 2 || inter.Height < 2);
                        ok(at + ": profile card is inside the window", E<Border>("ProfileCard").ActualWidth > 0 && inside(box(E<Border>("ProfileCard"))));
                        if (mode == "Bottom") ok(at + ": bar is under the content", side.Top >= main.Bottom - 2 && side.Bottom <= frame.ActualHeight + 1);
                        if (mode == "Top") ok(at + ": bar is above the content", side.Bottom <= main.Top + 2);
                        if (mode == "Right") ok(at + ": menu is on the right", side.Left >= main.Right - 2 && side.Right >= frame.ActualWidth - 1);
                        if (mode == "Sidebar" || mode == "Compact") ok(at + ": menu is on the left", side.Left <= 1 && side.Right <= main.Left + 2);
                        // Home and Settings stay reachable
                        var home = E<RadioButton>("GrpHome"); var set = E<RadioButton>("GrpSettings");
                        ok(at + ": Home and Settings are in the menu", home.IsVisible && set.IsVisible && home.ActualWidth > 0 && set.ActualWidth > 0);
                        set.IsChecked = true; settle(); bool toSet = curPage != null && curPage != "Dashboard";
                        home.IsChecked = true; settle();
                        ok(at + ": Settings and Home open from the menu", toSet && curPage == "Dashboard");
                    }
                    win.Width = 1260; win.Height = 900; settle();
                    if (!full) return;
                    int errors = uiErrors; var bad = new List<string>();
                    foreach (string p in Pages)
                    {
                        if (p == "Chat" || p == "Team") continue; // these two talk to the internet: the chat and team tests open them
                        try { ShowPage(p); settle(); if (E<FrameworkElement>("Page" + p).Visibility != Visibility.Visible) bad.Add(p); }
                        catch (Exception ex) { bad.Add(p + " (" + ex.GetType().Name + ")"); }
                    }
                    ShowPage("Dashboard"); settle();
                    try { Shot("layout_" + mode + "_home"); win.Width = win.MinWidth; win.Height = win.MinHeight; settle(); Shot("layout_" + mode + "_small"); win.Width = 1260; win.Height = 900; settle(); } catch { }
                    ok("layout " + mode + ": every page opens" + (bad.Count > 0 ? " - not: " + string.Join(", ", bad.ToArray()) : ""), bad.Count == 0 && uiErrors == errors);
                };
                var order = new[] { "Sidebar", "Compact", "Top", "Bottom", "Right" };
                foreach (string mode in order) visit(mode, true);
                // and back again, and in a mixed order: nothing of Bottom or Right may stay in the next mode
                for (int back = order.Length - 1; back >= 0; back--) visit(order[back], false);
                foreach (string mode in new[] { "Sidebar", "Bottom", "Sidebar", "Right", "Top", "Right", "Compact", "Bottom", "Right", "Bottom", "Top", "Bottom", "Compact", "Right", "Sidebar", "Top", "Compact", "Top", "Right", "Sidebar" }) visit(mode, false);
                ok("layout: all switches ran", lastMode == "Sidebar");

                // an unknown value is the Sidebar
                foreach (string odd in new[] { "Banana", "", "top", "LEFT" })
                {
                    Settings.SetMem("layout", odd); ApplyLayout();
                    ok("layout '" + odd + "' falls back to Sidebar", layoutMode == "Sidebar" && E<Border>("Sidebar").Width == 248 && Grid.GetColumn(E<Border>("Sidebar")) == 0);
                }

                // the first run logic: the real Settings.Load on a real temporary folder
                if (Settings.Test)
                {
                    string dir = Path.Combine(Path.GetTempPath(), "quillion-layouttest-" + Guid.NewGuid().ToString("N"));
                    object saved = Settings.TestIsolate(); // the global state is put back in the finally
                    try
                    {
                        Directory.CreateDirectory(dir);
                        string ini = Path.Combine(dir, "settings.ini");
                        // (a) an existing settings.ini (an old profile without setupDone): no first run, and the file is not touched
                        string text = "look=Solid\r\nlayout=Top\r\navatarDisplay=Milo\r\n";
                        File.WriteAllText(ini, text);
                        Settings.TestRestore(new object[] { new Dictionary<string, string>(), null, false });
                        Settings.Load(dir);
                        ok("first run: Load sees the settings.ini", Settings.Existed && Settings.Get("look") == "Solid");
                        ok("first run: an old profile is marked done in memory by Load", Settings.Get("setupDone") == "1");
                        ok("first run: someone who already used Quillion sees it once, after the update", FirstRunNeeded()); FirstRunDone(); ok("first run: and never again", !FirstRunNeeded());
                        ok("first run: the old file was not changed (no key added, removed or changed)", File.ReadAllText(ini) == text);
                        // (b) an empty new folder
                        string empty = Path.Combine(dir, "new"); Directory.CreateDirectory(empty);
                        Settings.TestRestore(new object[] { new Dictionary<string, string>(), null, true });
                        Settings.Load(empty);
                        ok("first run: an empty folder is a new profile", !Settings.Existed && Settings.Get("setupDone") == null);
                        ok("first run: an empty folder needs the first run", FirstRunNeeded());
                        ok("first run: a new profile writes no file in a test", !File.Exists(Path.Combine(empty, "settings.ini")));
                        // (c) setupDone=0 in an existing file: stopped in the middle
                        File.WriteAllText(ini, "look=Solid\r\nsetupDone=0\r\n");
                        Settings.TestRestore(new object[] { new Dictionary<string, string>(), null, false });
                        Settings.Load(dir);
                        ok("first run: setupDone=0 stays 0 after Load", Settings.Existed && Settings.Get("setupDone") == "0");
                        ok("first run: stopped in the middle, it comes back", FirstRunNeeded());
                        // (d) setupDone=1: finished stays finished
                        File.WriteAllText(ini, "setupDone=1\r\n");
                        Settings.TestRestore(new object[] { new Dictionary<string, string>(), null, false });
                        Settings.Load(dir);
                        FirstRunDone(); ok("first run: finished stays finished", !FirstRunNeeded());
                        // done sticks
                        Settings.TestRestore(new object[] { new Dictionary<string, string>(), null, false });
                        Settings.Load(empty);
                        FirstRunDone();
                        ok("first run: done sticks", Settings.Get("setupDone") == "1" && !FirstRunNeeded());
                    }
                    catch (Exception ex) { ok("first run: tests ran without an error " + ex.GetType().Name + " " + ex.Message, false); }
                    finally
                    {
                        Settings.TestRestore(saved);
                        try { Directory.Delete(dir, true); } catch { }
                    }
                }
                else ok("first run: logic checks only run in a test", true);
            }
            catch (Exception ex) { ok("layout tests: no crash - " + ex.GetType().Name + ": " + ex.Message, false); }
            finally
            {
                try { Settings.SetMem("look", look0); Settings.SetMem("corners", corners0); Settings.SetMem("accent", accent0); ApplyLook(); Settings.SetMem("layout", layout0); ApplyLayout(); win.Width = w0; win.Height = h0; }
                catch { }
            }
            layoutTestReport = rep.ToString();
        }
    }
}
