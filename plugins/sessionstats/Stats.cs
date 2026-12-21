// Quillion plugin: Session stats. Each time you play: which game, how long, and how smooth (average FPS and the low
// points). FPS comes from the FPS counter of Quillion (Windows reports each frame a game shows; nothing goes into the
// game). When that counter is not there, it keeps only the time. Everything stays on this PC, in Quillion's folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Quillion;

namespace QuillionStats
{
    public class Session { public string Game; public DateTime Start; public double Minutes, Avg, Low; }

    static class Calc
    {
        /// Average and the low points (the average of the worst 5% of the seconds). 0 when there are no samples.
        public static void Fps(List<double> s, out double avg, out double low)
        {
            avg = low = 0; var got = s.Where(x => x > 0).OrderBy(x => x).ToList(); if (got.Count == 0) return;
            avg = got.Average(); int n = Math.Max(1, (int)Math.Ceiling(got.Count * 0.05)); low = got.Take(n).Average();
        }
        public static string Time(double minutes) { var t = TimeSpan.FromMinutes(minutes); return t.TotalHours >= 1 ? (int)t.TotalHours + " h " + t.Minutes + " min" : Math.Max(1, (int)Math.Round(minutes)) + " min"; }
    }

    /// The FPS counter inside Quillion, reached by name. null when this version of Quillion does not have it.
    static class Counter
    {
        static Type t; static bool looked;
        static Type T { get { if (!looked) { looked = true; try { t = typeof(Q).Assembly.GetType("Pulse.FpsMonitor"); } catch { } } return t; } }
        public static bool Start()
        {
            try
            {
                if (T == null) return false;
                if ((bool)T.GetProperty("Running").GetValue(null, null)) return true;
                return (bool)T.GetMethod("Start").Invoke(null, null); // it keeps running: the FPS overlay may use it too, and Quillion stops it when it closes
            }
            catch { return false; }
        }
        public static double Sample(int pid) { try { return T == null ? 0 : (double)T.GetMethod("SampleFps").Invoke(null, new object[] { pid }); } catch { return 0; } }
    }

    public class StatsPlugin : Plugin
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        static string File_ { get { return Path.Combine(Q.DataDir, "sessionstats.json"); } }
        string game; int pid; DateTime start; List<double> fps = new List<double>(); DispatcherTimer timer; StackPanel shown;

        public override bool WatchGames { get { return true; } }

        public static List<Session> Load(string file)
        {
            List<Session> all;
            try { all = File.Exists(file) ? new JavaScriptSerializer().Deserialize<List<Session>>(File.ReadAllText(file)) ?? new List<Session>() : new List<Session>(); } catch { all = new List<Session>(); }
            foreach (var s in all) if (s.Start.Kind == DateTimeKind.Utc) s.Start = s.Start.ToLocalTime(); // the file keeps UTC
            return all;
        }
        static void Save(string file, List<Session> all) { File.WriteAllText(file, new JavaScriptSerializer().Serialize(all.Skip(Math.Max(0, all.Count - 300)).ToList())); }

        public override void GameChanged(string g)
        {
            if (Q.Testing) return;
            Q.UI(() =>
            {
                if (g == game) return;
                End();
                if (g == null) return;
                uint p; GetWindowThreadProcessId(GetForegroundWindow(), out p);
                game = g; pid = (int)p; start = DateTime.Now; fps.Clear();
                bool counting = Counter.Start();
                timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                timer.Tick += (s, e) => { if (counting) fps.Add(Counter.Sample(pid)); };
                timer.Start();
            });
        }

        void End()
        {
            if (game == null) return;
            if (timer != null) { timer.Stop(); timer = null; }
            double min = (DateTime.Now - start).TotalMinutes;
            if (min >= 1)
            {
                double avg, low; Calc.Fps(fps, out avg, out low);
                var all = Load(File_); all.Add(new Session { Game = game, Start = start, Minutes = Math.Round(min, 1), Avg = Math.Round(avg), Low = Math.Round(low) });
                try { Save(File_, all); } catch { }
                Q.Log(game + ": " + Calc.Time(min) + (avg > 0 ? ", average " + Math.Round(avg) + " FPS, low points " + Math.Round(low) + " FPS" : "") + ".", "info");
            }
            game = null;
            if (shown != null) Fill(shown);
        }
        public override void Closing() { End(); }

        public override void Show(string page, StackPanel to) { shown = to; Fill(to); }
        public override void Leave(string page) { shown = null; }

        void Fill(StackPanel to)
        {
            to.Children.Clear();
            var all = Load(File_);
            var last = Q.Section(to, "Last session");
            if (all.Count == 0) last.Children.Add(Q.Text("Play a game for at least a minute, and it shows here.", "Small"));
            else
            {
                var s = all[all.Count - 1];
                last.Children.Add(Q.Text(s.Game, "H2"));
                last.Children.Add(Q.Text(s.Start.ToString("ddd d MMM, HH:mm") + " - " + Calc.Time(s.Minutes), "Small", 2));
                last.Children.Add(Q.Text(s.Avg > 0 ? "Average " + s.Avg + " FPS, low points " + s.Low + " FPS" : "No FPS measured for this game.", "Value", 8));
                if (s.Avg > 0 && s.Low < s.Avg * 0.5) last.Children.Add(Q.Text("Your low points are less than half of your average: that feels like stutter. Try Potato mode or the Shader cleaner.", "Small", 4));
            }
            var week = Q.Section(to, "This week");
            var since = DateTime.Today.AddDays(-6);
            var games = all.Where(x => x.Start >= since).GroupBy(x => x.Game).OrderByDescending(g => g.Sum(x => x.Minutes)).ToList();
            if (games.Count == 0) week.Children.Add(Q.Text("Nothing played in the last 7 days.", "Small"));
            foreach (var g in games)
            {
                var withFps = g.Where(x => x.Avg > 0).ToList();
                week.Children.Add(Q.Row(Q.TwoSides(Q.Text(g.Key, "Small"), Q.Text(Calc.Time(g.Sum(x => x.Minutes)) + (withFps.Count > 0 ? ", " + Math.Round(withFps.Average(x => x.Avg)) + " FPS" : ""), "Small"))));
            }
            to.Children.Add(Q.Text("Low points: the average of your worst 5% seconds. The closer to your average, the smoother it felt.", "Small", 18));
        }

        public override void Test(Action<string, bool> ok)
        {
            double a, l; Calc.Fps(Enumerable.Repeat(120.0, 95).Concat(Enumerable.Repeat(40.0, 5)).ToList(), out a, out l);
            ok("sessionstats: average and low points", Math.Abs(a - 116) < 0.01 && Math.Abs(l - 40) < 0.01);
            Calc.Fps(new List<double>(), out a, out l); ok("sessionstats: no FPS is 0", a == 0 && l == 0);
            ok("sessionstats: time", Calc.Time(75) == "1 h 15 min" && Calc.Time(3) == "3 min");
            string f = Path.Combine(Path.GetTempPath(), "qtest-stats-" + Guid.NewGuid().ToString("N") + ".json");
            try { Save(f, new List<Session> { new Session { Game = "Fortnite", Start = DateTime.Now, Minutes = 12, Avg = 110, Low = 70 } }); var back = Load(f); ok("sessionstats: saves and reads", back.Count == 1 && back[0].Game == "Fortnite" && back[0].Avg == 110); }
            finally { try { File.Delete(f); } catch { } }
            ok("sessionstats: finds the FPS counter of Quillion", typeof(Q).Assembly.GetType("Pulse.FpsMonitor") != null);
        }
    }
}
