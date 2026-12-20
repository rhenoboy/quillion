// Quillion plugin: Potato mode. Pick a game: the screen goes to a lower resolution, the game's own graphics settings
// go to low when we know its settings file, and the game opens. When you stop playing, everything goes back.
// What it changed is written down first, so it also goes back after a crash or a restart.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Quillion;

namespace QuillionPotato
{
    public class PotatoPlugin : Plugin
    {
        static readonly string[] Levels = { "Light", "Potato", "Mashed" };
        const int StartMinutes = 5;
        StackPanel body; bool picking, scanning, checking; List<PotatoGame> games;
        DispatcherTimer timer; PotatoGame on; List<PotatoChange> changes = new List<PotatoChange>();
        int[] size; bool screenLow, seen; int again; DateTime began, gone;

        static int Level { get { int n; return int.TryParse(Q.Get("potato.level"), out n) && n >= 0 && n < 3 ? n : 1; } }
        static string Local { get { return Path.GetDirectoryName(Q.DataDir.TrimEnd('\\')); } }
        static string NoteFile { get { return Path.Combine(Q.DataDir, "potato.txt"); } }

        // ------------------------------------------------------------ the page
        public override void Show(string page, StackPanel to) { body = to; Render(); }
        public override void Leave(string page) { body = null; picking = false; }

        void Render()
        {
            if (body == null) return;
            body.Children.Clear();
            if (on != null) { RenderOn(); return; }

            var card = Q.Section(body, "How much potato?");
            var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            for (int i = 0; i < 3; i++)
            {
                int lv = i; var b = Q.Button(Levels[i], "Ghost", x => { Q.Set("potato.level", lv.ToString()); Render(); });
                if (lv == Level && Q.Window != null) b.Style = (Style)Q.Window.FindResource("On");
                b.Margin = new Thickness(0, 0, 8, 8); row.Children.Add(b);
            }
            card.Children.Add(row);
            var n = PotatoScreen.Normal(); var t = PotatoScreen.For(Level, n[0], PotatoScreen.Sizes());
            card.Children.Add(Q.Text(new[] { "A bit lower. The game still looks okay.", "Low screen and low graphics. The best pick for most PCs.", "As low as it goes. Small text can be hard to read." }[Level], "Small", 2));
            card.Children.Add(Q.Text(t == null ? "Your screen has no lower size with the same shape, so only the settings of the game go down."
                : "Screen: " + n[0] + "×" + n[1] + " to " + t[0] + "×" + t[1] + ", so " + Math.Round(100 - 100.0 * t[0] * t[1] / ((double)n[0] * n[1])) + "% fewer pixels to draw.", "Small", 4));
            if (picking) RenderGames();
            else card.Children.Add(Big("Load potato screen", () => { picking = true; Render(); if (games == null) Scan(); }));

            var info = Q.Section(body, "Good to know");
            info.Children.Add(Q.Text("Keep Quillion open while you play (minimized is fine). It puts your screen and settings back when you close the game.", "Small", 2));
            info.Children.Add(Q.Text("It only changes your screen and settings that are also in the menu of the game, never the game itself. Every game has its own rules, so we can not promise anything for them.", "Small", 6));
        }

        static Button Big(string text, Action run)
        {
            var b = Q.Button(text, "Primary", x => run()); b.Margin = new Thickness(0, 14, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Left; return b;
        }

        void RenderGames()
        {
            var card = Q.Section(body, "Which game?");
            if (games == null) { card.Children.Add(Q.Text("Looking for your games...", "Small", 2)); return; }
            var all = games.Concat(Own()).ToList();
            if (all.Count == 0) card.Children.Add(Q.Text("No games found. Add one below.", "Small", 2));
            foreach (var game in all)
            {
                var g = game;
                var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                left.Children.Add(Q.Line(g.Name, true));
                left.Children.Add(Q.Line(What(g), false));
                var right = new StackPanel { Orientation = Orientation.Horizontal };
                if (g.Own) { var rm = Q.Button("Remove", "Quiet", x => { SaveOwn(Own().Where(o => o.Exe != g.Exe)); Render(); }); rm.Margin = new Thickness(0, 0, 8, 0); right.Children.Add(rm); }
                right.Children.Add(Q.Button("Play", "Primary", x => Play(g)));
                card.Children.Add(Q.Row(Q.TwoSides(left, right)));
            }
            var foot = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            var add = Q.Button("Add a game", "Ghost", x => AddOwn()); add.Margin = new Thickness(0, 0, 8, 0); foot.Children.Add(add);
            foot.Children.Add(Q.Button("Search again", "Quiet", x => { games = null; Render(); Scan(); }));
            card.Children.Add(foot);
        }

        static string What(PotatoGame g)
        {
            if (g.HasSettings) return g.Source + " · lower screen and low graphics";
            return g.Source + (g.Kind != "" ? " · lower screen. Low graphics too, after you played it once" : " · lower screen");
        }

        void RenderOn()
        {
            var card = Q.Section(body, on.Name + (!seen ? " is starting" : screenLow || changes.Count == 0 ? " is in potato mode" : " has low graphics"));
            card.Children.Add(Q.Text(!seen && screenLow ? "Does it not open in " + StartMinutes + " minutes? Then everything goes back."
                : screenLow ? "Have fun. Everything goes back when you close the game." : "Your screen is normal. The rest goes back when the game is fully closed.", "Small", 2));
            if (screenLow) card.Children.Add(Q.Text("Screen: " + size[0] + "×" + size[1], "Small", 6));
            if (changes.Count > 0) card.Children.Add(Q.Text("Graphics settings that are low now: " + changes.Count, "Small", 2));
            if (screenLow) card.Children.Add(Big("Screen back to normal", () => { ScreenBack(); Render(); }));
        }

        void Scan()
        {
            if (scanning) return; scanning = true; Q.Busy(1); string local = Local;
            Task.Run(() => PotatoFind.Scan(local)).ContinueWith(t => Q.UI(() => { Q.Busy(-1); scanning = false; games = t.IsFaulted ? new List<PotatoGame>() : t.Result; Render(); }));
        }

        // ------------------------------------------------------------ games you add yourself
        static List<PotatoGame> Own()
        {
            return (Q.Get("potato.own") ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Where(File.Exists)
                .Select(f => new PotatoGame { Name = Path.GetFileNameWithoutExtension(f), Source = "Added by you", Target = f, Exe = f, Own = true }).ToList();
        }
        static void SaveOwn(IEnumerable<PotatoGame> list) { Q.Set("potato.own", string.Join("|", list.Select(g => g.Exe))); }
        void AddOwn()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Pick the .exe of your game", Filter = "Games (*.exe)|*.exe" };
            if (d.ShowDialog(Q.Window) != true) return;
            SaveOwn(Own().Where(o => !string.Equals(o.Exe, d.FileName, StringComparison.OrdinalIgnoreCase)).Concat(new[] { new PotatoGame { Exe = d.FileName } })); Render();
        }

        // ------------------------------------------------------------ on and off
        void Play(PotatoGame g)
        {
            if (on != null || Q.Testing) return;
            bool open = PotatoFind.State(g) > 0;
            if (open && g.HasSettings && Q.Ask(g.Name + " is already open. Close it first, then its graphics can go down too. (Roblox can also be next to the clock.)\n\nOnly lower the screen now?", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            on = g; seen = false; again = 0; began = DateTime.UtcNow; gone = DateTime.MinValue; changes = new List<PotatoChange>();
            if (!open && g.HasSettings)
                try
                {
                    // first only look what will change, write that down, and then change it
                    int level = Level;
                    bool can = PotatoSettings.Edit(g.File, t => { PotatoSettings.Lower(g.Kind, t, level, changes); return t; });
                    if (!can) Q.Log("The settings file of " + g.Name + " is read-only, so only the screen goes down.", "warn");
                    else if (changes.Count > 0) { SaveNote(); PotatoSettings.Edit(g.File, t => PotatoSettings.Lower(g.Kind, t, level, new List<PotatoChange>())); }
                }
                catch (Exception ex) { Q.Log("Could not change the settings of " + g.Name + ": " + ex.Message, "warn"); }
            try { SaveNote(); } catch { }
            try { Q.Boost(); } catch { }
            size = PotatoScreen.For(Level, PotatoScreen.Normal()[0], PotatoScreen.Sizes());
            screenLow = size != null && PotatoScreen.Set(size[0], size[1]);
            if (!open)
                try { Process.Start(new ProcessStartInfo("explorer.exe", "\"" + g.Target + "\"") { UseShellExecute = false }); } // as you, never as administrator
                catch (Exception ex) { Q.Log("Could not open " + g.Name + ": " + ex.Message, "error"); ScreenBack(); TryFinish(); Render(); return; }
            Q.Log("Potato mode is on for " + g.Name + ".", "ok");
            Watch(); Render();
        }

        void Watch()
        {
            if (timer == null) { timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; timer.Tick += (s, e) => Look(); }
            timer.Start();
        }

        void Look()
        {
            if (on == null) { timer.Stop(); return; }
            if (checking) return; checking = true; var g = on;
            Task.Run(() => PotatoFind.State(g)).ContinueWith(t => Q.UI(() => { checking = false; if (on == g && !t.IsFaulted) Next(t.Result, DateTime.UtcNow); }));
        }

        /// state: see PotatoFind.State. Decides if the game still runs.
        void Next(int state, DateTime now)
        {
            if (state == 2)
            {
                if (!seen) { seen = true; Render(); }
                gone = DateTime.MinValue;
                // Resolution Boost of Quillion also picks a size when a game starts: this one wins, but it does not keep fighting the game
                if (screenLow && again < 3 && !Q.Testing) { var c = PotatoScreen.Current(); if (c[0] != size[0] || c[1] != size[1]) { again++; PotatoScreen.Set(size[0], size[1]); } }
                return;
            }
            if (!seen)
            {
                if ((now - began).TotalMinutes < StartMinutes) return;
                if (screenLow) { ScreenBack(); Q.Log(on.Name + " did not open, so your screen is back to normal.", "warn"); Render(); }
                if (state == 0 && TryFinish()) Render();
                return;
            }
            if (gone == DateTime.MinValue) { gone = now; return; }
            // a launcher closes before the game opens, so wait a moment
            if ((now - gone).TotalSeconds < (state == 0 ? 12 : 40)) return;
            if (screenLow) { ScreenBack(); Render(); }
            if (state != 0) return;
            string name = on.Name; if (!TryFinish()) return;
            Q.Log(name + " is closed. Your screen and settings are back to normal.", "ok"); Render();
        }

        void ScreenBack() { if (!screenLow) return; screenLow = false; if (!Q.Testing) PotatoScreen.Back(); }

        /// Puts the settings of the game back. Not possible right now? Then it stays written down for the next try.
        bool TryFinish()
        {
            try
            {
                var g = on; var c = changes;
                if (c.Count > 0 && File.Exists(g.File) && !PotatoSettings.Edit(g.File, t => PotatoSettings.Back(g.Kind, t, c))) return false;
                if (!Q.Testing && File.Exists(NoteFile)) File.Delete(NoteFile);
            }
            catch { return false; }
            on = null; changes = new List<PotatoChange>(); if (timer != null) timer.Stop();
            return true;
        }

        // ------------------------------------------------------------ the note: what to put back
        static string Note(PotatoGame g, List<PotatoChange> c) { return g.Pack() + "\n" + string.Join("\n", c.Select(x => x.Key + "\t" + x.Old + "\t" + x.New)); }
        static PotatoGame ReadNote(string text, List<PotatoChange> c)
        {
            var l = text.Split('\n'); var g = PotatoGame.Unpack(l[0]); if (g == null) return null;
            foreach (var x in l.Skip(1).Select(x => x.Split('\t')).Where(x => x.Length == 3)) c.Add(new PotatoChange { Key = x[0], Old = x[1], New = x[2] });
            return g;
        }
        void SaveNote() { File.WriteAllText(NoteFile, Note(on, changes), new UTF8Encoding(false)); }

        public override void Start()
        {
            if (Q.Testing) return;
            try
            {
                if (!File.Exists(NoteFile)) return;
                var c = new List<PotatoChange>(); var g = ReadNote(File.ReadAllText(NoteFile), c);
                if (g == null) { File.Delete(NoteFile); return; }
                // Quillion stopped while you played: the screen goes back now, and the settings when the game is closed
                PotatoScreen.Back();
                on = g; changes = c; seen = true; gone = DateTime.MinValue; Watch();
            }
            catch { }
        }

        public override void Closing()
        {
            if (timer != null) timer.Stop();
            if (on == null || Q.Testing) return;
            ScreenBack();
            if (PotatoFind.State(on) == 0) TryFinish(); // still playing: the next start of Quillion does it
        }

        // ------------------------------------------------------------ tests: only with its own files, never with your screen or games
        public override void Test(Action<string, bool> ok)
        {
            string dir = Path.Combine(Path.GetTempPath(), "potato-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            var wasGames = games; string wasOwn = Q.Get("potato.own"), wasLevel = Q.Get("potato.level");
            try
            {
                Func<string, string, string, Encoding, bool> trip = (kind, text, expect, enc) =>
                {
                    string f = Path.Combine(dir, kind + ".txt"); File.WriteAllText(f, text, enc); var before = File.ReadAllBytes(f); var c = new List<PotatoChange>();
                    PotatoSettings.Edit(f, t => PotatoSettings.Lower(kind, t, 1, c)); string low = File.ReadAllText(f);
                    var c2 = new List<PotatoChange>(); ReadNote(Note(new PotatoGame { Name = "x", Kind = kind, File = f }, c), c2);
                    PotatoSettings.Edit(f, t => PotatoSettings.Back(kind, t, c2));
                    return low == expect && before.SequenceEqual(File.ReadAllBytes(f));
                };
                ok("potato: Fortnite goes low and comes back exactly", trip("unreal", "[ScalabilityGroups]\r\nsg.ResolutionQuality=100.000000\r\nsg.ShadowQuality=3\r\nsg.FoliageQuality=0\r\n[D3DRHIPreference]\r\nPreferredFeatureLevel=sm6\r\n[Other]\r\nbShowGrass=True\r\nFrameRateLimit=240.0\r\n",
                    "[ScalabilityGroups]\r\nsg.ResolutionQuality=70\r\nsg.ShadowQuality=0\r\nsg.FoliageQuality=0\r\n[D3DRHIPreference]\r\nPreferredFeatureLevel=es31\r\n[Other]\r\nbShowGrass=False\r\nFrameRateLimit=240.0\r\n", Encoding.Unicode));
                ok("potato: Roblox goes low and comes back exactly", trip("roblox", "<a>\n<int name=\"FramerateCap\">240</int>\n<token name=\"SavedQualityLevel\">5</token>\n</a>", "<a>\n<int name=\"FramerateCap\">240</int>\n<token name=\"SavedQualityLevel\">1</token>\n</a>", new UTF8Encoding(false)));
                ok("potato: Minecraft goes low and comes back exactly", trip("minecraft", "renderDistance:12\nao:true\nrenderClouds:\"true\"\nmaxFps:120\nlang:nl_nl\n", "renderDistance:6\nao:false\nrenderClouds:\"false\"\nmaxFps:120\nlang:nl_nl\n", new UTF8Encoding(false)));

                var ch = new List<PotatoChange>(); string tx = PotatoSettings.Lower("minecraft", "renderDistance:12\nmipmapLevels:4\n", 1, ch);
                ok("potato: a setting you change in the game stays", PotatoSettings.Back("minecraft", tx.Replace("renderDistance:6", "renderDistance:9"), ch) == "renderDistance:9\nmipmapLevels:4\n");
                ch.Clear(); ok("potato: never makes a low setting higher", PotatoSettings.Lower("minecraft", "renderDistance:2\n", 1, ch) == "renderDistance:2\n" && ch.Count == 0);
                ch.Clear(); ok("potato: automatic in Roblox goes to the lowest", PotatoSettings.Lower("roblox", "<token name=\"SavedQualityLevel\">0</token>", 1, ch).Contains(">1<"));
                string ro = Path.Combine(dir, "ro.txt"); File.WriteAllText(ro, "ao:true"); File.SetAttributes(ro, FileAttributes.ReadOnly);
                ok("potato: a read-only file is left alone", !PotatoSettings.Edit(ro, t => "x") && File.ReadAllText(ro) == "ao:true"); File.SetAttributes(ro, FileAttributes.Normal);

                var sz = new List<int[]> { new[] { 1680, 1050 }, new[] { 1440, 900 }, new[] { 1280, 800 }, new[] { 960, 600 } };
                ok("potato: more potato is a lower screen", PotatoScreen.For(0, 1920, sz)[0] == 1440 && PotatoScreen.For(1, 1920, sz)[0] == 1280 && PotatoScreen.For(2, 1920, sz)[0] == 960 && PotatoScreen.For(1, 1920, new List<int[]>()) == null);

                // a whole round with a pretend game: open, a moment without window, closed
                string gf = Path.Combine(dir, "game.txt"); File.WriteAllText(gf, "mipmapLevels:4\n"); ch = new List<PotatoChange>(); PotatoSettings.Edit(gf, t => PotatoSettings.Lower("minecraft", t, 1, ch));
                var t0 = DateTime.UtcNow; began = t0; gone = DateTime.MinValue;
                on = new PotatoGame { Name = "Pretend game", Source = "Test", Target = "", Kind = "minecraft", File = gf }; changes = ch; size = new[] { 1280, 800 }; screenLow = true; seen = false;
                Next(0, t0.AddSeconds(30)); bool waits = screenLow && on != null; Next(2, t0.AddSeconds(60)); Next(0, t0.AddSeconds(70)); Next(0, t0.AddSeconds(75)); bool gap = screenLow; Next(2, t0.AddSeconds(78));
                Next(1, t0.AddSeconds(100)); Next(1, t0.AddSeconds(145)); bool tray = !screenLow && on != null && File.ReadAllText(gf) == "mipmapLevels:0\n"; Next(0, t0.AddSeconds(150));
                ok("potato: waits for the game, and survives the gap after a launcher", waits && gap);
                ok("potato: screen first, settings when the game is fully closed", tray && on == null && File.ReadAllText(gf) == "mipmapLevels:4\n");
                on = new PotatoGame { Name = "Pretend game" }; screenLow = true; seen = false; began = t0; Next(0, t0.AddMinutes(6));
                ok("potato: a game that never opens gives your screen back", on == null && !screenLow);

                var found = PotatoFind.Scan(Local); ok("potato: the search works", found.All(g => g.Name != "" && g.Target != "" && (g.Folder != null || g.Process != null)));

                // pictures of the page with pretend games
                games = new List<PotatoGame> { new PotatoGame { Name = "Fortnite", Source = "Epic Games", Target = "x", Kind = "unreal", File = gf }, new PotatoGame { Name = "Roblox", Source = "Microsoft Store", Target = "x", Kind = "roblox", File = gf }, new PotatoGame { Name = "ROB RUN", Source = "Steam", Target = "x" } };
                Q.SetMem("potato.level", "1"); Q.SetMem("potato.own", ""); Q.Open("Potato"); Q.DoEvents(); ok("potato: the page opens", body != null && body.Children.Count == 2); Q.Shot("potato");
                picking = true; Render(); Q.DoEvents(); ok("potato: the games are listed", body.Children.Count == 3); Q.Shot("potato-games");
                on = games[2]; seen = true; screenLow = true; size = new[] { 1280, 800 }; Render(); Q.DoEvents(); ok("potato: playing has one clear page", body.Children.Count == 1); Q.Shot("potato-on");
            }
            finally
            {
                on = null; screenLow = false; picking = false; games = wasGames; changes = new List<PotatoChange>(); Q.SetMem("potato.own", wasOwn); Q.SetMem("potato.level", wasLevel); Render();
                try { Directory.Delete(dir, true); } catch { }
            }
        }
    }
}
