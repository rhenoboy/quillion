// Quillion plugin: Fortnite comp. Puts Fortnite on the settings competitive players use: Performance mode, low
// effects, no motion blur, no V-Sync. Only lines that Fortnite itself wrote in GameUserSettings.ini change, and a copy
// of your file is kept so "Back to my settings" puts everything back. Only while Fortnite is closed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Quillion;
using Quillion.Kit;

namespace QuillionFnComp
{
    static class Comp
    {
        public static readonly Regex Lines = new Regex(@"^(?<k>[\w.]+)=(?<v>[^\r\n]*)", RegexOptions.Multiline);
        /// The competitive value for a line, or null to leave it.
        public static string Value(string key, string old)
        {
            switch (key)
            {
                case "PreferredFeatureLevel": return "es31";   // Performance mode
                case "MeshQuality": return "0";
                case "bMotionBlur": case "bShowGrass": case "bUseVSync": return "False";
                case "bDisableMouseAcceleration": return "True";
                case "FrameRateLimit": return "0.000000";      // no limit
                case "sg.ResolutionQuality": return "100.000000";
                case "sg.ViewDistanceQuality": return "2";
                case "sg.ShadowQuality": case "sg.PostProcessQuality": case "sg.EffectsQuality": case "sg.FoliageQuality":
                case "sg.ShadingQuality": case "sg.GlobalIlluminationQuality": case "sg.ReflectionQuality": case "sg.AntiAliasingQuality": return "0";
                default: return null;
            }
        }
        public static string Apply(string text, out int changed)
        {
            int n = 0;
            string r = Desk.SetLines(text, Lines, (k, v) => { var c = Value(k, v); if (c == null || string.Equals(c, v.Trim(), StringComparison.OrdinalIgnoreCase)) return null; n++; return c; });
            changed = n; return r;
        }
    }

    public class FnCompPlugin : Plugin
    {
        static string File_ { get { return Path.Combine(Desk.Local, "FortniteGame\\Saved\\Config\\WindowsClient\\GameUserSettings.ini"); } }
        static string Backup { get { return Path.Combine(Q.DataDir, "fncomp\\GameUserSettings.mine.ini"); } }
        TextBlock state;

        public override void Show(string page, StackPanel to)
        {
            var card = Q.Section(to, "Competitive settings");
            card.Children.Add(Q.Text("Performance mode, the lowest effects and shadows, view distance on Far, no motion blur, no V-Sync and no FPS limit. Most competitive players play like this: more FPS and enemies are easier to see.", "Small", 2));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            row.Children.Add(Q.Button("Use comp settings", "Primary", b => Use()));
            var back = Q.Button("Back to my settings", "Ghost", b => Restore()); back.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(back);
            card.Children.Add(row);
            state = Q.Text("", "Small", 10); card.Children.Add(state); Status();
            to.Children.Add(Q.Text("Fortnite reads these when it starts, so close Fortnite first. Your sensitivity and keybinds do not change. In Fortnite you can still change anything yourself.", "Small", 18));
        }

        void Status()
        {
            if (state == null) return;
            state.Text = !File.Exists(File_) ? "Fortnite settings not found. Start Fortnite once, then come back."
                : File.Exists(Backup) ? "Comp settings are on. Your own settings are saved." : "Your own settings are on now.";
        }

        void Use()
        {
            if (Q.Testing) return;
            if (!File.Exists(File_)) { Status(); return; }
            if (Desk.Running("FortniteClient")) { Q.Ask("Close Fortnite first: it writes its own settings when it closes."); return; }
            if (!File.Exists(Backup)) { Directory.CreateDirectory(Path.GetDirectoryName(Backup)); File.Copy(File_, Backup); }
            int n = 0; bool ok = Desk.Edit(File_, t => Comp.Apply(t, out n));
            Q.Log(ok ? "Fortnite: " + n + " settings set for competitive play." : "Could not change the Fortnite settings (the file is read-only).", ok ? "ok" : "warn");
            Status();
        }

        void Restore()
        {
            if (Q.Testing) return;
            if (!File.Exists(Backup)) { Q.Log("Your own Fortnite settings are already on.", "info"); return; }
            if (Desk.Running("FortniteClient")) { Q.Ask("Close Fortnite first: it writes its own settings when it closes."); return; }
            try { File.Copy(Backup, File_, true); File.Delete(Backup); Q.Log("Fortnite: your own settings are back.", "ok"); }
            catch (Exception ex) { Q.Log("Could not put your Fortnite settings back: " + ex.Message, "error"); }
            Status();
        }

        public override void Test(Action<string, bool> ok)
        {
            string ini = "[ScalabilityGroups]\r\nsg.ShadowQuality=3\r\nsg.ResolutionQuality=75.000000\r\n[/Script/FortniteGame.FortGameUserSettings]\r\nbMotionBlur=True\r\nbUseVSync=False\r\nPreferredFeatureLevel=sm5\r\nUserName=Player\r\n";
            int n; string got = Comp.Apply(ini, out n);
            ok("fncomp: shadows go off", got.Contains("sg.ShadowQuality=0\r\n"));
            ok("fncomp: Performance mode", got.Contains("PreferredFeatureLevel=es31"));
            ok("fncomp: no motion blur", got.Contains("bMotionBlur=False"));
            ok("fncomp: other lines stay", got.Contains("UserName=Player") && got.Contains("[ScalabilityGroups]"));
            ok("fncomp: only changes are counted", n == 4);
            ok("fncomp: no new lines are added", !got.Contains("bShowGrass"));
        }
    }
}
