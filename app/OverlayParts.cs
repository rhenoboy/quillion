// Quillion - separate overlays (an idea from our Discord): the music and the CPU and RAM line can have their own place on
// the screen, apart from the FPS. They also work when the FPS overlay is off. Same kind of window: clicks go to the game.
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
        static readonly string[][] OvPlaces = { new[] { "", "With the FPS" }, new[] { "TopLeft", "Top left" }, new[] { "TopRight", "Top right" }, new[] { "BottomLeft", "Bottom left" }, new[] { "BottomRight", "Bottom right" } };
        readonly Dictionary<string, OverlayWindow> ovParts = new Dictionary<string, OverlayWindow>();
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
                Action mark = () => { foreach (var b in row.Children.OfType<Button>()) b.Style = (Style)win.FindResource(AutomationProperties.GetHelpText(b) == OvAt(part) ? "On" : "Ghost"); };
                foreach (var pl in OvPlaces)
                {
                    string at = pl[0];
                    var b = TeamButton(pl[1], "Ghost", z => { Settings.Set("ov" + part + "At", at == "" ? null : at); mark(); OvPartsUpdate(); MusicPushOverlay(); });
                    b.Padding = new Thickness(14, 7, 14, 7); b.Margin = new Thickness(0, 0, 8, 6);
                    AutomationProperties.SetHelpText(b, at); AutomationProperties.SetName(b, x[1] + ": " + pl[1]);
                    row.Children.Add(b);
                }
                mark();
                to.Children.Add(row);
            }
        }

        /// Starts or stops the small windows. Nothing runs when no part has its own place.
        void OvPartsUpdate()
        {
            bool any = OvPartList.Any(x => OvOwn(x[0]));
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
            // windows in the same corner stand under (or above) each other, the FPS first
            var used = new Dictionary<string, double>();
            if (overlay != null && overlay.IsVisible) used[OverlayCorner] = overlay.ActualHeight + 8;
            foreach (var x in OvPartList)
            {
                string part = x[0], at = OvAt(part); OverlayWindow w; ovParts.TryGetValue(part, out w);
                if (!OvOwn(part) || part == "Music" && !MusicToShow) { if (w != null) { w.Close(); ovParts.Remove(part); } continue; }
                if (w == null) { w = ovParts[part] = new OverlayWindow(); w.Only(part); w.SetLook(Theme.Acc1, null, false); }
                if (part == "Music") w.SetMusic(musicCoverImg, musicNowTitle, musicNowArtist);
                else
                {
                    var m = Native.Memory();
                    w.UpdateView(0, null, overlay != null && ovCpu >= 0 ? ovCpu : Native.CpuUsage(), m.ullTotalPhys > 0 ? (m.ullTotalPhys - m.ullAvailPhys) * 100.0 / m.ullTotalPhys : 0, true, false, null);
                }
                if (!w.IsVisible) w.Show();
                double off; used.TryGetValue(at, out off);
                w.Place(at, off); w.KeepOnTop();
                used[at] = off + w.ActualHeight + 8;
            }
        }
    }
}
