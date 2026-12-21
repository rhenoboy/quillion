// Quillion plugin: CS2 config. Writes a block of console settings into autoexec.cfg, the file CS2 runs at the start
// (with the launch option +exec autoexec). Only official console commands of CS2. Lines that you wrote yourself in
// that file stay; "Remove" takes out only the block of Quillion.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Quillion;
using Quillion.Kit;

namespace QuillionCs2
{
    static class Cfg
    {
        public const string Start = "// --- Quillion start (remove it in Quillion > CS2 config) ---", End = "// --- Quillion end ---";
        public static string Block(int maxPing, bool showFps)
        {
            return Start + "\r\n" +
                "fps_max 0                                  // no FPS limit\r\n" +
                "rate 786432                                // the fastest network rate\r\n" +
                "mm_dedicated_search_maxping " + maxPing + "            // only find matches on servers with good ping\r\n" +
                "engine_low_latency_sleep_after_client_tick true // less input delay\r\n" +
                "r_player_visibility_mode 1                 // players stand out a bit more\r\n" +
                (showFps ? "cl_showfps 1                               // FPS in the corner\r\n" : "") +
                End + "\r\n";
        }
        public static string Without(string text)
        {
            int a = text.IndexOf(Start, StringComparison.Ordinal); if (a < 0) return text;
            int b = text.IndexOf(End, a, StringComparison.Ordinal); if (b < 0) return text;
            b += End.Length; while (b < text.Length && (text[b] == '\r' || text[b] == '\n')) b++;
            return text.Substring(0, a) + text.Substring(b);
        }
        public static string With(string text, string block) { var rest = Without(text ?? ""); return block + (rest.Length > 0 && !rest.StartsWith("\r\n") ? "\r\n" : "") + rest; }
    }

    public class Cs2Plugin : Plugin
    {
        static string Folder { get { var g = Steam.Game("730"); return g == null ? null : Path.Combine(g, "game\\csgo\\cfg"); } }
        static string File_ { get { var f = Folder; return f == null ? null : Path.Combine(f, "autoexec.cfg"); } }
        static int MaxPing { get { int p; return int.TryParse(Q.Get("cs2config.maxping"), out p) && p >= 25 && p <= 350 ? p : 80; } }
        TextBlock state; CheckBox fps;

        public override void Show(string page, StackPanel to)
        {
            var card = Q.Section(to, "Settings for CS2");
            card.Children.Add(Q.Text("No FPS limit, the fastest network rate, less input delay, players that stand out a bit more, and only matches on servers with a ping under " + MaxPing + " ms. These are console commands of CS2 itself: allowed everywhere, also with VAC and on FACEIT.", "Small", 2));
            fps = new CheckBox { Content = "Show my FPS in the corner", IsChecked = Q.Get("cs2config.fps") == "1", Margin = new Thickness(0, 10, 0, 0) };
            fps.SetResourceReference(FrameworkElement.StyleProperty, "Check"); card.Children.Add(fps);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            row.Children.Add(Q.Button("Make my config", "Primary", b => Make()));
            var rm = Q.Button("Remove", "Ghost", b => Remove()); rm.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(rm);
            card.Children.Add(row);
            state = Q.Text("", "Small", 10); card.Children.Add(state); Status();

            var how = Q.Section(to, "One time: tell CS2 to run it");
            how.Children.Add(Q.Text("In Steam, right-click Counter-Strike 2 > Properties > General > Launch options, and add:", "Small", 2));
            how.Children.Add(Q.TwoSides(Q.Text("+exec autoexec", "Value"), Q.Button("Copy", "Ghost", b => { try { Clipboard.SetText("+exec autoexec"); Q.Log("Copied: +exec autoexec", "ok"); } catch { } })));
            to.Children.Add(Q.Text("Want a better ping limit? The Server picker plugin measures your ping to the CS2 data centres and sets it here.", "Small", 18));
        }

        void Status()
        {
            if (state == null) return;
            var f = File_;
            state.Text = f == null ? "CS2 is not found on this PC (Steam)." : File.Exists(f) && File.ReadAllText(f).Contains(Cfg.Start) ? "Your config is made: " + f : "No config of Quillion yet.";
        }

        void Make()
        {
            if (Q.Testing) return;
            var f = File_; if (f == null) { Status(); return; }
            Q.Set("cs2config.fps", fps.IsChecked == true ? "1" : "0");
            try
            {
                string old = File.Exists(f) ? File.ReadAllText(f) : "";
                File.WriteAllText(f, Cfg.With(old, Cfg.Block(MaxPing, fps.IsChecked == true)));
                Q.Log("CS2 config made. It works from the next start of CS2.", "ok");
            }
            catch (Exception ex) { Q.Log("Could not write the CS2 config: " + ex.Message, "error"); }
            Status();
        }

        void Remove()
        {
            if (Q.Testing) return;
            var f = File_; if (f == null || !File.Exists(f)) { Status(); return; }
            try
            {
                string rest = Cfg.Without(File.ReadAllText(f));
                if (rest.Trim().Length == 0) File.Delete(f); else File.WriteAllText(f, rest);
                Q.Log("The CS2 config of Quillion is removed.", "ok");
            }
            catch (Exception ex) { Q.Log("Could not change the CS2 config: " + ex.Message, "error"); }
            Status();
        }

        public override void Test(Action<string, bool> ok)
        {
            string mine = "bind \"f\" \"+lookatweapon\"\r\n", block = Cfg.Block(60, false);
            string once = Cfg.With(mine, block), twice = Cfg.With(once, Cfg.Block(70, true));
            ok("cs2config: the block goes in", once.Contains("mm_dedicated_search_maxping 60") && once.Contains(mine));
            ok("cs2config: making it again replaces it", Regex.Matches(twice, Regex.Escape(Cfg.Start)).Count == 1 && twice.Contains("maxping 70") && twice.Contains("cl_showfps 1"));
            ok("cs2config: remove leaves your own lines", Cfg.Without(twice) == mine);
            ok("cs2config: an empty file", Cfg.Without(Cfg.With("", block)) == "");
        }
    }
}
