// Quillion - separate overlays (an idea from our Discord): the music and the CPU and RAM line can have their own place on
// the screen, apart from the FPS: a corner, or any spot you drag them to. They also work when the FPS overlay is off. Same kind of window: clicks go to the game.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Pulse
{
    public partial class PulseApp
    {
        // part, title, its on/off setting, what it says
        static readonly string[][] OvPartList = { new[] { "Music", "What's playing", "ovMusic" }, new[] { "Stats", "CPU and RAM", "ovStats" } };
        static readonly string[][] OvPlaces = { new[] { "", "With the FPS" }, new[] { "TopLeft", "Top left" }, new[] { "TopRight", "Top right" }, new[] { "BottomLeft", "Bottom left" }, new[] { "BottomRight", "Bottom right" }, new[] { "own", "Drag it yourself" } };
        readonly Dictionary<string, OverlayWindow> ovParts = new Dictionary<string, OverlayWindow>();
        readonly List<Action> ovMarks = new List<Action>();
        string ovDrag; // the part you are dragging right now
        DispatcherTimer ovPartTimer;
        double ovCpu = -1; // measured by the FPS overlay, so it is not measured twice

        static string OvAt(string part) { return S("ov" + part + "At", ""); }
        bool OvOwn(string part) { return OvAt(part) != "" && Settings.Get("ov" + part) != "0"; }
        bool MusicToShow { get { return (musicSes != null || musicTitleSong != null) && musicPlaying && !string.IsNullOrEmpty(musicNowTitle); } }

        void WireOverlayParts()
        {
            var to = E<StackPanel>("OvParts");
            foreach (var x in OvPartList)
            {
                string part = x[0];
                to.Children.Add(TeamText(x[1], "Small", 12));
                var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                Action mark = () => { foreach (var b in row.Children.OfType<Button>()) { string its = AutomationProperties.GetHelpText(b); b.Style = (Style)win.FindResource(its == OvAt(part) ? "On" : "Ghost"); if (its == "own") b.Content = ovDrag == part ? "✓ Done" : "Drag it yourself"; } };
                ovMarks.Add(mark);
                foreach (var pl in OvPlaces)
                {
                    string at = pl[0];
                    var b = TeamButton(pl[1], "Ghost", z =>
                    {
                        if (at == "own") { OvDrag(ovDrag == part ? null : part); return; }
                        OvDrag(null); Settings.Set("ov" + part + "At", at == "" ? null : at); mark(); OvPartsUpdate(); MusicPushOverlay();
                    });
                    b.Padding = new Thickness(14, 7, 14, 7); b.Margin = new Thickness(0, 0, 8, 6);
                    AutomationProperties.SetHelpText(b, at); AutomationProperties.SetName(b, x[1] + ": " + pl[1]);
                    row.Children.Add(b);
                }
                mark();
                to.Children.Add(row);
            }
        }

        /// "Drag it yourself": this part (or an example of it) can be dragged until you press Done. null = done.
        void OvDrag(string part)
        {
            if (ovDrag == part) return;
            OverlayWindow w;
            if (ovDrag != null && ovParts.TryGetValue(ovDrag, out w)) { w.Edit(false); w.SetLook(Theme.Acc1, null, false); }
            ovDrag = part;
            OvPartsUpdate(); MusicPushOverlay();
            foreach (var m in ovMarks) m();
        }

        OverlayWindow NewOvPart(string part)
        {
            var w = new OverlayWindow { FreeX = SD("ov" + part + "X", 500) / 1000, FreeY = SD("ov" + part + "Y", 500) / 1000, ScreenName = S("ov" + part + "Screen", "") };
            w.Only(part); w.SetLook(Theme.Acc1, null, false);
            w.Moved += () =>
            {
                Settings.SetMem("ov" + part + "X", (w.FreeX * 1000).ToString("0.#", Inv)); Settings.SetMem("ov" + part + "Y", (w.FreeY * 1000).ToString("0.#", Inv));
                Settings.SetMem("ov" + part + "Screen", w.ScreenName); Settings.Set("ov" + part + "At", "own");
                foreach (var m in ovMarks) m();
            };
            return w;
        }

        /// Part of --profiletest: the window is moved by code instead of by the mouse, the rest is the real thing.
        void OvDragTest(Action<string, bool> ok, Action<string> go, Action<double> wait)
        {
            Func<string, Button> btn = n => Below(E<StackPanel>("OvParts")).OfType<Button>().First(b => AutomationProperties.GetName(b) == n);
            Action<string> press = n => { btn(n).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); };
            // no music: also not the song that really plays on this PC, the music timer may have found that one
            Action<string> quiet = n => { wait(0.2); musicPlaying = false; press(n); };
            Func<double, double, bool> near = (a, b) => Math.Abs(a - b) < 2;
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            go("Overlay");
            quiet("What's playing: Drag it yourself");
            var m = ovParts["Music"];
            ok("drag: an example without music", m.IsVisible && m.Editing && !m.ClicksGoThrough && btn("What's playing: Drag it yourself").Content as string == "✓ Done");
            quiet("What's playing: Drag it yourself");
            ok("drag: not moved, nothing changes", OvAt("Music") != "own" && !ovParts.ContainsKey("Music"));
            quiet("What's playing: Drag it yourself"); m = ovParts["Music"];
            m.Left = sw - m.ActualWidth; m.Top = 300; m.UpdateLayout(); m.Dropped();
            OvPartsTick(); ok("drag: stays in your hand", near(m.Left + m.ActualWidth, sw) && near(m.Top, 300) && OvAt("Music") == "own");
            quiet("CPU and RAM: Drag it yourself"); var c = ovParts["Stats"];
            ok("drag: one at a time", c.Editing && !ovParts.ContainsKey("Music") && btn("What's playing: Drag it yourself").Content as string == "Drag it yourself");
            c.Left = sw / 2; c.Top = sh + 200; c.UpdateLayout(); c.Dropped();
            press("CPU and RAM: Drag it yourself");
            ok("drag: done, clicks go to the game", !c.Editing && c.ClicksGoThrough);
            ok("drag: never outside the screen", near(c.Top + c.ActualHeight, sh));
            musicPlaying = true; musicNowTitle = "A"; musicNowArtist = "B"; OvPartsTick(); m = ovParts["Music"];
            double small = m.ActualWidth; ok("drag: a new window is on your spot", near(m.Left + small, sw) && near(m.Top, 300) && m.ClicksGoThrough);
            musicNowTitle = "A much longer song title than before"; OvPartsTick();
            ok("drag: a longer title stays at the edge", m.ActualWidth > small + 20 && near(m.Left + m.ActualWidth, sw));
            m.ScreenName = "gone"; OvPartsTick(); ok("drag: a missing screen means the main screen", near(m.Left + m.ActualWidth, sw));
            press("What's playing: Top left"); ok("drag: back to a corner", near(m.Left, 14) && near(m.Top, 14) && OvAt("Music") == "TopLeft");
            press("What's playing: Drag it yourself"); Shot("pf_drag"); go("Dashboard"); OvPartsTick();
            OverlayWindow now; ovParts.TryGetValue("Music", out now); ok("drag: leaving the page lets go", ovDrag == null && (now == null || !now.Editing && now.ClicksGoThrough)); // the real music of this PC may close and open the window meanwhile
            musicPlaying = false;
        }

        /// Starts or stops the small windows. Nothing runs when no part has its own place.
        void OvPartsUpdate()
        {
            bool any = ovDrag != null || OvPartList.Any(x => OvOwn(x[0]));
            if (any && ovPartTimer == null)
            {
                ovPartTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
                ovPartTimer.Tick += (s, e) => OvPartsTick();
            }
            if (any) { ovPartTimer.Start(); OvPartsTick(); }
            else OvPartsClose();
        }
        void OvPartsClose()
        {
            if (ovPartTimer != null) ovPartTimer.Stop();
            foreach (var w in ovParts.Values.ToList()) w.Close();
            ovParts.Clear();
        }

        void OvPartsTick()
        {
            // you went to another page without pressing Done: clicks must go to the game again
            if (ovDrag != null && E<FrameworkElement>("PageOverlay").Visibility != Visibility.Visible) { OvDrag(null); return; }
            // windows in the same corner stand under (or above) each other, the FPS first
            var used = new Dictionary<string, double>();
            if (overlay != null && overlay.IsVisible) used[OverlayCorner] = overlay.ActualHeight + 8;
            foreach (var x in OvPartList)
            {
                string part = x[0], at = OvAt(part); OverlayWindow w; ovParts.TryGetValue(part, out w);
                bool drag = ovDrag == part;
                if (!drag && (!OvOwn(part) || part == "Music" && !MusicToShow)) { if (w != null) { w.Close(); ovParts.Remove(part); } continue; }
                if (w == null) w = ovParts[part] = NewOvPart(part);
                if (part == "Music" && !MusicToShow) w.SetMusic(null, "Drag me where you want me", "Your song shows up here");
                else if (part == "Music") w.SetMusic(musicCoverImg, musicNowTitle, musicNowArtist);
                else
                {
                    var m = Native.Memory();
                    w.UpdateView(0, null, overlay != null && ovCpu >= 0 ? ovCpu : Native.CpuUsage(), m.ullTotalPhys > 0 ? (m.ullTotalPhys - m.ullAvailPhys) * 100.0 / m.ullTotalPhys : 0, true, false, null);
                }
                if (!w.IsVisible) w.Show();
                if (drag && w.Editing) { w.KeepOnTop(); continue; } // in your hand: do not move it
                if (at == "own" || at == "") { w.PlaceOwn(); w.Edit(drag); w.KeepOnTop(); continue; }
                double off; used.TryGetValue(at, out off);
                w.Place(at, off); w.Edit(drag); w.KeepOnTop();
                used[at] = off + w.ActualHeight + 8;
            }
        }
    }
}
