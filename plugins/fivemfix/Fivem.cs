// Quillion plugin: FiveM fix. Clears the cache of FiveM, the fix the FiveM team itself gives for stutters, crashes
// and long loading. The "game" folder in the cache stays: it holds the GTA V files, and without it FiveM downloads
// gigabytes again. Only while FiveM is closed. Nothing of GTA V itself changes.
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Quillion;
using Quillion.Kit;

namespace QuillionFivem
{
    public class FivemPlugin : Plugin
    {
        static string Data { get { return Path.Combine(Desk.Local, "FiveM\\FiveM.app\\data"); } }
        static readonly string[] Parts = { "cache", "server-cache", "server-cache-priv" };
        TextBlock state; Button go;

        /// Bytes that clearing would free: everything in the parts, except cache\game.
        static long Waste(string data)
        {
            long n = 0;
            foreach (var p in Parts)
            {
                string d = Path.Combine(data, p); if (!Directory.Exists(d)) continue;
                n += p == "cache" ? Directory.GetDirectories(d).Where(s => !Path.GetFileName(s).Equals("game", StringComparison.OrdinalIgnoreCase)).Sum(s => Desk.Size(s)) + Directory.GetFiles(d).Sum(f => new FileInfo(f).Length) : Desk.Size(d);
            }
            return n;
        }
        static long Clear(string data)
        {
            long n = 0;
            foreach (var p in Parts) n += Desk.Empty(Path.Combine(data, p), p == "cache" ? new[] { "game" } : new string[0]);
            return n;
        }

        public override void Show(string page, StackPanel to)
        {
            var card = Q.Section(to, "Clear the FiveM cache");
            card.Children.Add(Q.Text("FiveM keeps the files of every server you joined. After a while that gives stutters, crashes and long loading. Clearing it is the fix the FiveM team gives itself. Your GTA V files stay, so nothing big has to download again; servers load their own files once more.", "Small", 2));
            go = Q.Button("Clear the cache", "Primary", b => Run()); go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0); card.Children.Add(go);
            state = Q.Text("", "Small", 10); card.Children.Add(state);
            if (!Directory.Exists(Data)) state.Text = "FiveM is not found on this PC.";
            else
            {
                state.Text = "Measuring..."; string d = Data;
                System.Threading.Tasks.Task.Run(() => Waste(d)).ContinueWith(t => Q.UI(() => state.Text = t.IsFaulted ? "" : Desk.MB(t.Result) + " can be cleared."));
            }

            var tips = Q.Section(to, "GTA V settings for FiveM");
            foreach (var tip in new[]
            {
                "Texture Quality: Normal or High, not Very High. Servers add many cars and maps, and those fill your video memory.",
                "Extended Distance Scaling and Extended Shadows Distance: all the way down.",
                "Grass Quality: Normal. Grass costs the most FPS of all.",
                "MSAA off, FXAA on. Reflection MSAA off.",
                "Stutters while you drive? In FiveM, Settings > Game: lower the streaming memory.",
            }) tips.Children.Add(Q.Row(Q.Text(tip, "Small")));
        }

        void Run()
        {
            if (Q.Testing) return;
            if (!Directory.Exists(Data)) return;
            if (Desk.Running("FiveM")) { Q.Ask("Close FiveM first: it uses these files while it runs."); return; }
            go.IsEnabled = false; string d = Data; Q.Busy(1);
            System.Threading.Tasks.Task.Run(() => Clear(d)).ContinueWith(t => Q.UI(() =>
            {
                Q.Busy(-1); go.IsEnabled = true;
                if (t.IsFaulted) { Q.Log("Could not clear the FiveM cache: " + t.Exception.GetBaseException().Message, "error"); return; }
                state.Text = Desk.MB(t.Result) + " cleared."; Q.Log("FiveM: " + Desk.MB(t.Result) + " of cache cleared.", "ok");
            }));
        }

        public override void Test(Action<string, bool> ok)
        {
            string root = Path.Combine(Path.GetTempPath(), "qtest-fivem-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "cache\\game")); Directory.CreateDirectory(Path.Combine(root, "cache\\nui"));
                Directory.CreateDirectory(Path.Combine(root, "server-cache\\a")); Directory.CreateDirectory(Path.Combine(root, "game-storage"));
                File.WriteAllBytes(Path.Combine(root, "cache\\game\\big.rpf"), new byte[1000]); File.WriteAllBytes(Path.Combine(root, "cache\\nui\\x"), new byte[300]);
                File.WriteAllBytes(Path.Combine(root, "server-cache\\a\\y"), new byte[200]); File.WriteAllBytes(Path.Combine(root, "game-storage\\z"), new byte[50]);
                ok("fivemfix: counts only what goes", Waste(root) == 500);
                ok("fivemfix: clears it", Clear(root) == 500);
                ok("fivemfix: the GTA files stay", File.Exists(Path.Combine(root, "cache\\game\\big.rpf")) && File.Exists(Path.Combine(root, "game-storage\\z")));
                ok("fivemfix: the rest is gone", !File.Exists(Path.Combine(root, "cache\\nui\\x")) && !File.Exists(Path.Combine(root, "server-cache\\a\\y")));
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }
    }
}
