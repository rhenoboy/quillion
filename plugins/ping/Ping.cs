// Quillion plugin: Ping. Finds out where lag comes from (your Wi-Fi or your internet), how far the game server
// cities are, and stops the Wi-Fi scan Windows makes about once a minute while a game runs.
// Nothing here changes DNS or routes: on a school or work PC that would go around its filters.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Quillion;

namespace QuillionPing
{
    class PingResult { public string Name; public int Sent, Lost; public double Avg, Worst, Jitter; public bool Ok { get { return Sent > Lost; } } }

    static class Lag
    {
        /// The Wi-Fi or cable that is in use now, with its router.
        public static NetworkInterface Active(out IPAddress router)
        {
            router = null;
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == OperationalStatus.Up && x.NetworkInterfaceType != NetworkInterfaceType.Loopback && x.NetworkInterfaceType != NetworkInterfaceType.Tunnel))
            {
                var g = n.GetIPProperties().GatewayAddresses.Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
                if (g != null) { router = g; return n; }
            }
            return null;
        }
        public static bool WiFi(NetworkInterface n) { return n != null && n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211; }

        /// count pings, one every gap ms. Runs on the calling thread.
        public static PingResult Measure(string name, IPAddress to, int count, int gap)
        {
            var r = new PingResult { Name = name }; var times = new List<double>();
            using (var p = new Ping())
                for (int i = 0; i < count; i++)
                {
                    r.Sent++;
                    try { var a = p.Send(to, 1000); if (a.Status == IPStatus.Success) times.Add(a.RoundtripTime); else r.Lost++; } catch { r.Lost++; }
                    Thread.Sleep(gap);
                }
            if (times.Count > 0) { r.Avg = times.Average(); r.Worst = times.Max(); r.Jitter = times.Count < 2 ? 0 : times.Zip(times.Skip(1), (x, y) => Math.Abs(x - y)).Average(); }
            return r;
        }

        /// Quality and band of the Wi-Fi, as Windows tells it ("" when it does not).
        public static string WiFiInfo()
        {
            try
            {
                string o; Q.Run("netsh.exe", "wlan show interfaces", out o, 8000);
                var sig = Regex.Match(o, @"(\d{1,3})\s*%"); var band = Regex.Match(o, @"(2[.,]4|5|6)\s*GHz");
                return (sig.Success ? "signal " + sig.Groups[1].Value + "%" : "") + (band.Success ? (sig.Success ? ", " : "") + band.Groups[1].Value.Replace(',', '.') + " GHz" : "");
            }
            catch { return ""; }
        }

        // ------------------------------------------------------------ how far the server cities are
        // Many games (Fortnite, Valorant, League and more) run in these data centres. Quillion measures how long a
        // connection to each city takes: the shortest is where your games feel best.
        static readonly string[][] Cities = { new[] { "Frankfurt", "eu-central-1" }, new[] { "Paris", "eu-west-3" }, new[] { "London", "eu-west-2" }, new[] { "Ireland", "eu-west-1" }, new[] { "Stockholm", "eu-north-1" }, new[] { "Milan", "eu-south-1" }, new[] { "Spain", "eu-south-2" }, new[] { "US East", "us-east-1" } };
        public static List<KeyValuePair<string, double>> Servers()
        {
            var got = new Dictionary<string, double>(); var all = new List<Thread>();
            foreach (var c in Cities)
            {
                var city = c; var t = new Thread(() =>
                {
                    double best = double.MaxValue;
                    for (int i = 0; i < 3; i++)
                        try { var sw = Stopwatch.StartNew(); using (var tc = new TcpClient()) { if (tc.ConnectAsync("dynamodb." + city[1] + ".amazonaws.com", 443).Wait(2500)) best = Math.Min(best, sw.Elapsed.TotalMilliseconds); } } catch { }
                    if (best < double.MaxValue) lock (got) got[city[0]] = best;
                }) { IsBackground = true }; t.Start(); all.Add(t);
            }
            foreach (var t in all) t.Join(10000);
            lock (got) return got.OrderBy(k => k.Value).ToList();
        }

        // ------------------------------------------------------------ the Wi-Fi scan
        /// Turns the automatic Wi-Fi of Windows off (no scans) or on again, for one Wi-Fi card. Needs administrator rights.
        public static bool Scans(string wifi, bool on)
        {
            if (string.IsNullOrEmpty(wifi) || wifi.IndexOf('"') >= 0) return false;
            try { return Q.Run("netsh.exe", "wlan set autoconfig enabled=" + (on ? "yes" : "no") + " interface=\"" + wifi + "\"", out wifi, 10000) == 0; } catch { return false; }
        }
    }

    public class PingPlugin : Plugin
    {
        bool busy; StackPanel output; Button go;
        const string NoScan = "noScan", ScanOff = "scanOff"; // the setting, and the Wi-Fi card that is off right now

        public override void Start()
        {
            // Quillion stopped hard while a game ran: the Wi-Fi must find networks again
            string off = Q.Get(ScanOff); if (off != null && !Q.Testing) WiFiBack(off);
        }

        /// Wi-Fi searches for networks again. Only forgotten when it worked: without administrator rights it can not, then the next start tries again.
        static void WiFiBack(string card)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool done = Lag.Scans(card, true);
                Q.UI(() => { if (done) Q.Set(ScanOff, null); else Q.Log("Windows does not look for Wi-Fi networks right now. Restart Quillion as admin once, and it does again.", "warn"); });
            });
        }

        public override IEnumerable<PluginTweak> Tweaks()
        {
            yield return new PluginTweak
            {
                Id = "net_noscan", Name = "No Wi-Fi scans while you play", Recommended = true, Admin = true, Note = "Wi-Fi only",
                Desc = "About once a minute Windows looks for other Wi-Fi networks. On many laptops that gives a short lag spike, every minute. While a game runs, Quillion stops that scan and turns it on again when you close the game. Your Wi-Fi stays connected; if it drops during the game, it comes back after.",
                IsOn = () => Q.Get(NoScan) == "1", TurnOn = () => Q.Set(NoScan, "1"), TurnOff = () => { Q.Set(NoScan, null); GameChanged(null); }
            };
        }

        public override bool WatchGames { get { return Q.Get(NoScan) == "1" || Q.Get(ScanOff) != null; } }

        public override void GameChanged(string game)
        {
            if (Q.Testing || !Q.IsAdmin) return;
            bool want = Q.Get(NoScan) == "1" && game != null; string off = Q.Get(ScanOff);
            if (want && off == null)
            {
                IPAddress r; var n = Lag.Active(out r); if (!Lag.WiFi(n)) return;
                string name = n.Name; Q.Set(ScanOff, name);
                ThreadPool.QueueUserWorkItem(_ => { if (Lag.Scans(name, false)) Q.UI(() => Q.Log("Wi-Fi scans are off while you play: no more lag spike every minute.", "ok")); else Q.UI(() => Q.Set(ScanOff, null)); });
            }
            else if (!want && off != null) WiFiBack(off);
        }
        public override void Closing() { string off = Q.Get(ScanOff); if (off != null && !Q.Testing) { if (Lag.Scans(off, true)) Q.Set(ScanOff, null); } }

        public override void Show(string page, StackPanel to)
        {
            var card = Q.Section(to, "Where does my lag come from?");
            card.Children.Add(Q.Text("Quillion pings your router and the internet for a few seconds, and measures how far the game servers are. Best while nothing big downloads.", "Small", 2));
            go = Q.Button("Test my ping", "Primary", b => Test()); go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0); card.Children.Add(go);
            output = new StackPanel { Margin = new Thickness(0, 12, 0, 0) }; AutomationProperties.SetLiveSetting(output, AutomationLiveSetting.Polite); card.Children.Add(output);
            var list = new StackPanel(); to.Children.Add(list); Q.TweakList(this, list, "LESS LAG");
            if (Q.IsOn("lap_wifi") == false) { var tip = Q.Section(to, null); tip.Children.Add(Q.TwoSides(Q.Text("Wi-Fi power saving is on. That adds delay to every packet while charging. Turn on Wi-Fi maximum performance on the Laptop page.", "Small", 0), Q.Button("Laptop", "Ghost", b => Q.Open("Laptop")))); }
            to.Children.Add(Q.Text("Ping is mostly your Wi-Fi and the distance to the game server. This plugin does not reroute your connection: apps that do that are paid VPNs, and on a school or work PC they go around its filters.", "Small", 18));
        }
        public override void Leave(string page) { output = null; go = null; }

        void Test()
        {
            if (busy) return; busy = true; go.IsEnabled = false; output.Children.Clear(); output.Children.Add(Q.Text("Testing for about 8 seconds...", "Small", 0));
            var t = new Thread(() =>
            {
                IPAddress r; var n = Lag.Active(out r); PingResult home = null, net = null; List<KeyValuePair<string, double>> cities = null; var c = new Thread(() => cities = Lag.Servers()) { IsBackground = true }; c.Start(); string info = Lag.WiFi(n) ? Lag.WiFiInfo() : "";
                if (n != null)
                {
                    var a = new Thread(() => home = Lag.Measure("Your router", r, 30, 200)); a.Start();
                    net = Lag.Measure("The internet", IPAddress.Parse("1.1.1.1"), 30, 200); a.Join();
                }
                c.Join(12000);
                Q.UI(() => { busy = false; if (go != null) go.IsEnabled = true; ShowResult(n, home, net, info, cities); });
            }) { IsBackground = true, Name = "Ping test" };
            t.Start();
        }

        void ShowResult(NetworkInterface n, PingResult home, PingResult net, string info, List<KeyValuePair<string, double>> cities)
        {
            if (output == null) return; output.Children.Clear();
            if (n == null) { output.Children.Add(Q.Text("No connection found. Check your Wi-Fi or cable.", "Small", 0)); return; }
            var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition());
            int col = 0;
            foreach (var x in new[] { home, net })
            {
                var s = new StackPanel { Margin = new Thickness(0, 0, 20, 0) }; Grid.SetColumn(s, col++);
                s.Children.Add(Q.Text(x.Name + (x == home && Lag.WiFi(n) ? " (Wi-Fi" + (info != "" ? ", " + info : "") + ")" : x == home ? " (cable)" : ""), "Small", 0));
                var big = Q.Text(x.Ok ? Math.Round(x.Avg) + " ms" : "no answer", "H1", 2); s.Children.Add(big);
                s.Children.Add(Q.Text(x.Ok ? "worst " + Math.Round(x.Worst) + " ms, jitter " + Math.Round(x.Jitter) + " ms" + (x.Lost > 0 ? ", " + x.Lost + " of " + x.Sent + " lost" : "") : "", "Small", 2));
                grid.Children.Add(s);
            }
            output.Children.Add(grid);
            { var v = Q.Text(Verdict(Lag.WiFi(n), home, net, info), "Small", 14); v.FontSize = 14.5; Q.Theme(v, TextBlock.ForegroundProperty, "Text"); output.Children.Add(v); }
            if (cities == null || cities.Count == 0) return;
            output.Children.Add(Q.Text("Closest game servers", "CardTitle", 22));
            output.Children.Add(Q.Text("Fortnite, Valorant, League and many more games have servers in these cities. A shorter bar is faster. You pick the server in the game itself, not here.", "Small", 2));
            var list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) }; double most = Math.Max(1, cities.Max(c => c.Value));
            for (int i = 0; i < cities.Count; i++)
            {
                // a measurement, not a button: name, a thin bar and the time on one line
                var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) }); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
                var name = new TextBlock { Text = cities[i].Key, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 }; Q.Theme(name, TextBlock.ForegroundProperty, i == 0 ? "AccentText" : "Text");
                var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center }; Q.Theme(track, Border.BackgroundProperty, "Inset");
                var bar = new Border { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left }; Q.Theme(bar, Border.BackgroundProperty, i == 0 ? "Accent" : "Muted");
                double part = Math.Max(.04, cities[i].Value / most); var holder = new Grid { VerticalAlignment = VerticalAlignment.Center }; holder.Children.Add(track); holder.Children.Add(bar);
                holder.SizeChanged += (s, e) => bar.Width = holder.ActualWidth * part;
                var ms = new TextBlock { Text = Math.Round(cities[i].Value) + " ms", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 }; Q.Theme(ms, TextBlock.ForegroundProperty, i == 0 ? "AccentText" : "SubText");
                Grid.SetColumn(holder, 1); Grid.SetColumn(ms, 2); row.Children.Add(name); row.Children.Add(holder); row.Children.Add(ms);
                AutomationProperties.SetName(row, cities[i].Key + ", " + Math.Round(cities[i].Value) + " milliseconds" + (i == 0 ? ", closest" : ""));
                list.Children.Add(row);
            }
            output.Children.Add(list);
            output.Children.Add(Q.Text("Closest for you: " + cities[0].Key + ". In games where you choose a region, pick the one with " + cities[0].Key + " in it (Fortnite: Europe). Roblox and most other games choose a close server by themselves.", "Small", 6));
        }

        /// What it means, in plain words. Also used by the test.
        internal static string Verdict(bool wifi, PingResult home, PingResult net, string info)
        {
            bool homeBad = !home.Ok || home.Avg > 10 || home.Worst > 80 || home.Lost > 0, netBad = !net.Ok || net.Avg - home.Avg > 60 || net.Lost > home.Lost + 1;
            if (!home.Ok && !net.Ok) return "Nothing answered. Your network may block pings: that is normal on some school and work networks.";
            if (homeBad && wifi) return "Your Wi-Fi is the problem: the router alone already takes " + Math.Round(home.Worst) + " ms at its worst." + (info.Contains("2.4") ? " You are on 2.4 GHz: pick the 5 GHz network of your router if it has one." : "") + " Sit closer to the router, or use a cable for games.";
            if (homeBad) return "The connection to your router is slow or loses packets. Check the cable, or try another port.";
            if (netBad) return "Your Wi-Fi is fine. The delay is in your internet connection itself: try again when nobody else is streaming or downloading at home.";
            return "All good: your Wi-Fi and internet are fast and steady. If a game still lags, it is the distance to its server: pick a server close to you in the game.";
        }

        public override void Test(Action<string, bool> ok)
        {
            Func<double, double, int, PingResult> pr = (a, w, l) => new PingResult { Name = "x", Sent = 30, Lost = l, Avg = a, Worst = w };
            ok("ping: Wi-Fi spikes are the Wi-Fi", Verdict(true, pr(4, 140, 0), pr(20, 150, 0), "signal 60%, 2.4 GHz").StartsWith("Your Wi-Fi is the problem") && Verdict(true, pr(4, 140, 0), pr(20, 150, 0), "signal 60%, 2.4 GHz").Contains("5 GHz"));
            ok("ping: a slow internet is the internet", Verdict(true, pr(3, 9, 0), pr(95, 120, 0), "").StartsWith("Your Wi-Fi is fine"));
            ok("ping: all good", Verdict(false, pr(1, 3, 0), pr(14, 22, 0), "").StartsWith("All good"));
            ok("ping: blocked pings are explained", Verdict(true, pr(0, 0, 30), pr(0, 0, 30), "").StartsWith("Nothing answered"));
            ok("ping: a Wi-Fi name with odd signs is refused", !Lag.Scans("a\" & del", false) && !Lag.Scans("", false));
            IPAddress r; var n = Lag.Active(out r); var one = r == null ? null : Lag.Measure("router", r, 3, 50); ok("ping: measuring works", n == null || one != null && one.Sent == 3); var near = Lag.Servers(); ok("ping: server cities, closest first", near.Count == 0 || near.Count >= 4 && near[0].Value <= near[near.Count - 1].Value);
            ok("ping: the switch is there", Tweaks().Any(t => t.Id == "net_noscan"));
            if (go != null) { Test(); var sw = Stopwatch.StartNew(); while (busy && sw.Elapsed.TotalSeconds < 20) { Q.DoEvents(); Thread.Sleep(50); } Q.DoEvents(); Q.Shot("ping_result"); ok("ping: a result is shown", output != null && output.Children.Count > 1); }
        }
    }
}
