// Lyrics plugin: the music quality of Spotify. Older Spotify versions keep it in their prefs file
// (audio.play_bitrate_*_enumeration); only those lines change, only while Spotify is closed. Newer versions moved it
// into their own playback settings ("..._migrated_to_playback_settings=true"): Quillion does not touch those, it shows
// where to change it in Spotify. Very high and Lossless need Spotify Premium.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Quillion;
using Quillion.Kit;

namespace QuillionLyrics
{
    static class SpotifyPrefs
    {
        public static readonly string[] Names = { "Automatic", "Low", "Normal", "High", "Very high" };
        public static readonly Regex Line = new Regex(@"^(?<k>audio\.play_bitrate(?:_non_metered)?_enumeration)=(?<v>\d+)", RegexOptions.Multiline);
        public static bool Moved(string text) { return Regex.IsMatch(text, @"^audio\.non_metered_quality_migrated_to_playback_settings=true", RegexOptions.Multiline); }
        /// The prefs of each Spotify account on this PC (also the Microsoft Store version).
        public static List<string> Files()
        {
            var list = new List<string>();
            var roots = new List<string> { Path.Combine(Desk.Roaming, "Spotify\\Users") };
            string pk = Path.Combine(Desk.Local, "Packages");
            if (Directory.Exists(pk)) roots.AddRange(Directory.GetDirectories(pk, "SpotifyAB.SpotifyMusic_*").Select(d => Path.Combine(d, "LocalState\\Spotify\\Users")));
            foreach (var r in roots) if (Directory.Exists(r)) foreach (var u in Directory.GetDirectories(r)) { string f = Path.Combine(u, "prefs"); if (File.Exists(f)) list.Add(f); }
            return list;
        }
        /// Can Quillion set it in this file? Only when Spotify still keeps it there.
        public static bool Settable(string text) { return !Moved(text) && Line.IsMatch(text); }
        public static int? Read(string text) { var m = Line.Match(text); return m.Success ? (int?)int.Parse(m.Groups["v"].Value) : null; }
        public static string Set(string text, int q) { return Desk.SetLines(text, Line, (k, v) => q.ToString()); }
    }

    public partial class LyricsPlugin
    {
        void QualityCard(StackPanel body)
        {
            var card = Q.Section(body, "Spotify music quality");
            card.Children.Add(Q.Text("Higher sounds better and uses more internet. Playing online on a slow connection? Low or Normal leaves more room for your game. Very high and Lossless need Spotify Premium.", "Small", 2));
            var files = SpotifyPrefs.Files(); string first = null;
            foreach (var f in files) try { var t = File.ReadAllText(f); if (SpotifyPrefs.Settable(t)) { first = t; break; } } catch { }
            if (first != null)
            {
                int now = SpotifyPrefs.Read(first) ?? 0;
                var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
                for (int i = 0; i < SpotifyPrefs.Names.Length; i++)
                {
                    int q = i; var b = Q.Button(SpotifyPrefs.Names[i] + (i == 4 ? " (Premium)" : ""), i == now ? "On" : "Ghost", x => SetQuality(q, card, body));
                    b.Margin = new Thickness(0, 0, 6, 6); row.Children.Add(b);
                }
                card.Children.Add(row);
                card.Children.Add(Q.Text("Spotify reads this when it starts, so Quillion changes it only while Spotify is closed.", "Small", 6));
                return;
            }
            card.Children.Add(Q.Text(files.Count == 0 ? "Spotify is not found on this PC, or you have not logged in yet."
                : "Your Spotify keeps this inside the app itself, so you change it there: in Spotify, click your picture > Settings > Audio quality > Streaming quality. Lossless is there too, with Premium.", "Small", 8));
            if (files.Count > 0)
            {
                var open = Q.Button("Open Spotify", "Ghost", x => { try { System.Diagnostics.Process.Start("spotify:"); } catch { Q.Log("Could not open Spotify.", "warn"); } });
                open.HorizontalAlignment = HorizontalAlignment.Left; open.Margin = new Thickness(0, 10, 0, 0); card.Children.Add(open);
            }
        }

        void SetQuality(int q, StackPanel card, StackPanel body)
        {
            if (Q.Testing) return;
            if (Desk.Running("Spotify")) { Q.Ask("Close Spotify first: it writes its own settings when it closes."); return; }
            int n = 0;
            foreach (var f in SpotifyPrefs.Files()) try { if (SpotifyPrefs.Settable(File.ReadAllText(f)) && Desk.Edit(f, t => SpotifyPrefs.Set(t, q))) n++; } catch { }
            Q.Log(n > 0 ? "Spotify music quality: " + SpotifyPrefs.Names[q] + (q == 4 ? " (needs Premium)." : ".") : "Could not change the Spotify settings.", n > 0 ? "ok" : "warn");
            body.Children.Remove(card); QualityCard(body);
        }

        void QualityTest(Action<string, bool> ok)
        {
            string old = "audio.play_bitrate_enumeration=2\r\naudio.play_bitrate_non_metered_enumeration=2\r\nui.zoom=100\r\n";
            ok("lyrics: older Spotify can be set", SpotifyPrefs.Settable(old) && SpotifyPrefs.Read(old) == 2);
            string hi = SpotifyPrefs.Set(old, 4);
            ok("lyrics: both quality lines change, the rest stays", hi.Contains("audio.play_bitrate_enumeration=4") && hi.Contains("audio.play_bitrate_non_metered_enumeration=4") && hi.Contains("ui.zoom=100"));
            ok("lyrics: newer Spotify is not touched", !SpotifyPrefs.Settable("audio.play_bitrate_non_metered_migrated=true\r\naudio.non_metered_quality_migrated_to_playback_settings=true\r\n"));
            ok("lyrics: no line, nothing added", SpotifyPrefs.Set("ui.zoom=100\r\n", 3) == "ui.zoom=100\r\n");
        }
    }
}
