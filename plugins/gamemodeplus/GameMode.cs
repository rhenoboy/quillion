// Quillion plugin: Game mode+. While a game is in front, the game gets a bit more priority and apps in the background
// (browsers, Discord, Spotify, launchers, OneDrive) a bit less, so they wait when the processor is busy. Nothing is
// closed and nothing is lost. When the game closes, every app gets back the priority it had.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Quillion;

namespace QuillionGameMode
{
    public class GameModePlugin : Plugin
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        const string GameFirst = "gamemodeplus.game", Wait = "gamemodeplus.wait";
        public static readonly string[] Background = { "chrome", "msedge", "firefox", "opera", "brave", "Discord", "Spotify", "steamwebhelper", "EpicWebHelper", "EpicGamesLauncher", "OneDrive", "ms-teams", "Teams", "RiotClientServices", "Battle.net" };
        readonly Dictionary<int, KeyValuePair<DateTime, ProcessPriorityClass>> changed = new Dictionary<int, KeyValuePair<DateTime, ProcessPriorityClass>>(); // pid: when it started, old priority
        readonly object sync = new object();

        static bool On(string key) { return Q.Get(key) != "0"; }
        public override bool WatchGames { get { return true; } }

        public override IEnumerable<PluginTweak> Tweaks()
        {
            yield return new PluginTweak
            {
                Id = "gm_game_first", Name = "My game first", Recommended = true,
                Desc = "While you play, your game gets \"above normal\" priority: when the processor is busy, Windows gives it time first. Not \"high\": that can make the mouse and sound hang.",
                IsOn = () => On(GameFirst), TurnOn = () => Q.Set(GameFirst, "1"), TurnOff = () => Q.Set(GameFirst, "0")
            };
            yield return new PluginTweak
            {
                Id = "gm_background_wait", Name = "Background apps wait", Recommended = true,
                Desc = "While you play, browsers, Discord, Spotify, launchers and OneDrive get \"below normal\" priority. They keep running (your Discord call goes on), they only wait when your game needs the processor.",
                IsOn = () => On(Wait), TurnOn = () => Q.Set(Wait, "1"), TurnOff = () => Q.Set(Wait, "0")
            };
        }

        public override void GameChanged(string game)
        {
            if (Q.Testing) return;
            if (game == null) { Restore(); return; }
            uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            lock (sync)
            {
                if (On(GameFirst) && pid > 8) Lower((int)pid, ProcessPriorityClass.AboveNormal);
                if (!On(Wait)) return;
                foreach (var p in Process.GetProcesses())
                    using (p)
                        try { if (p.Id != pid && Background.Any(b => p.ProcessName.Equals(b, StringComparison.OrdinalIgnoreCase))) Lower(p.Id, ProcessPriorityClass.BelowNormal); } catch { }
            }
        }

        /// Gives a process a new priority and remembers the old one, once.
        void Lower(int pid, ProcessPriorityClass to)
        {
            try
            {
                using (var p = Process.GetProcessById(pid))
                {
                    var old = p.PriorityClass; if (old == to || old == ProcessPriorityClass.RealTime || old == ProcessPriorityClass.High && to == ProcessPriorityClass.AboveNormal) return;
                    if (!changed.ContainsKey(pid)) changed[pid] = new KeyValuePair<DateTime, ProcessPriorityClass>(p.StartTime, old);
                    p.PriorityClass = to;
                }
            }
            catch { }
        }

        void Restore()
        {
            lock (sync)
            {
                foreach (var kv in changed) try { using (var p = Process.GetProcessById(kv.Key)) if (p.StartTime == kv.Value.Key) p.PriorityClass = kv.Value.Value; } catch { } // a new process with the same number stays
                changed.Clear();
            }
        }
        public override void Closing() { Restore(); }

        public override void Show(string page, StackPanel to)
        {
            var list = new StackPanel(); to.Children.Add(list); Q.TweakList(this, list, "WHILE YOU PLAY");
            var card = Q.Section(to, "Apps that wait");
            card.Children.Add(Q.Text(string.Join(", ", Background.Distinct(StringComparer.OrdinalIgnoreCase)) + ".", "Small", 2));
            card.Children.Add(Q.Text("Nothing is closed. When your game closes, every app gets back what it had. It works next to Game Boost of Quillion.", "Small", 8));
        }

        public override void Test(Action<string, bool> ok)
        {
            ok("gamemodeplus: two switches", Tweaks().Count() == 2);
            ok("gamemodeplus: Discord waits, games are not on the list", Background.Contains("Discord") && !Background.Any(b => b.IndexOf("Fortnite", StringComparison.OrdinalIgnoreCase) >= 0));
            int me = Process.GetCurrentProcess().Id; var before = Process.GetCurrentProcess().PriorityClass;
            Lower(me, ProcessPriorityClass.BelowNormal); Restore();
            ok("gamemodeplus: puts the priority back", Process.GetCurrentProcess().PriorityClass == before);
        }
    }
}
