// Quillion - Ping: measures where lag comes from (your Wi-Fi or the internet) and stops the lag spike Windows makes
// about once a minute on Wi-Fi: the scan for other networks. Quillion turns that scan off while a game runs, and on again after.
// Nothing here changes DNS or routes: on a school or work PC that would go around its filters.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Pulse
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
                string o; Shell.Run(Shell.Sys("netsh.exe"), "wlan show interfaces", out o, Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage), 8000);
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
            try { return Shell.Run(Shell.Sys("netsh.exe"), "wlan set autoconfig enabled=" + (on ? "yes" : "no") + " interface=\"" + wifi + "\"", out wifi, null, 10000) == 0; } catch { return false; }
        }
    }

    public partial class PulseApp
    {
        bool pingBusy; StackPanel pingOut; Button pingGo;
        const string NoScan = "noScan", ScanOff = "scanOff"; // the setting, and the Wi-Fi card that is off right now

        void StartPing()
        {
            // Quillion stopped hard while a game ran: the Wi-Fi must find networks again
            string off = Settings.Get(ScanOff); if (off != null && !selfTest && !Settings.Test) { Settings.Set(ScanOff, null); ThreadPool.QueueUserWorkItem(_ => Lag.Scans(off, true)); }
        }

        /// Called when games start and stop.
        void ScanUpdate()
        {
            if (selfTest || Settings.Test || !isAdmin) return;
            bool want = Settings.Get(NoScan) == "1" && curGame != null; string off = Settings.Get(ScanOff);
            if (want && off == null)
            {
                IPAddress r; var n = Lag.Active(out r); if (!Lag.WiFi(n)) return;
                string name = n.Name; Settings.Set(ScanOff, name);
                ThreadPool.QueueUserWorkItem(_ => { if (Lag.Scans(name, false)) win.Dispatcher.BeginInvoke(new Action(() => Log("Wi-Fi scans are off while you play: no more lag spike every minute.", "ok"))); else win.Dispatcher.BeginInvoke(new Action(() => Settings.Set(ScanOff, null))); });
            }
            else if (!want && off != null) { Settings.Set(ScanOff, null); ThreadPool.QueueUserWorkItem(_ => Lag.Scans(off, true)); }
        }
        void PingClose() { string off = Settings.Get(ScanOff); if (off != null && !selfTest && !Settings.Test) { Lag.Scans(off, true); Settings.Set(ScanOff, null); } }

        // ------------------------------------------------------------ the page
        void ShowPing()
        {
            var to = E<StackPanel>("PingBody"); to.Children.Clear();
            var card = PfSection(to, "Where does my lag come from?");
            card.Children.Add(TeamText("Quillion pings your router and the internet for a few seconds. Then you know if it is your Wi-Fi or your connection. Best while nothing big downloads.", "Small", 2));
            pingGo = TeamButton("Test my ping", "Primary", b => PingTest()); pingGo.HorizontalAlignment = HorizontalAlignment.Left; pingGo.Margin = new Thickness(0, 12, 0, 0); card.Children.Add(pingGo);
            pingOut = new StackPanel { Margin = new Thickness(0, 12, 0, 0) }; AutomationProperties.SetLiveSetting(pingOut, AutomationLiveSetting.Polite); card.Children.Add(pingOut);
            BuildTweakLists();
            var w = tweaks.FirstOrDefault(t => t.Id == "lap_wifi");
            if (w != null && w.IsAvailable && !w.IsOn) { var tip = PfSection(to, null); tip.Children.Add(TwoSides(TeamText("Wi-Fi power saving is on. That adds delay to every packet while charging. Turn on Wi-Fi maximum performance on the Laptop page.", "Small", 0), TeamButton("Laptop", "Ghost", b => E<RadioButton>("NavLaptop").IsChecked = true))); }
            to.Children.Add(TeamText("Ping is mostly your Wi-Fi and the distance to the game server. Quillion does not reroute your connection: apps that do that are paid VPNs, and on a school or work PC they go around its filters.", "Small", 18));
        }
        void PingLeave() { pingOut = null; pingGo = null; }

        void PingTest()
        {
            if (pingBusy) return; pingBusy = true; pingGo.IsEnabled = false; pingOut.Children.Clear(); pingOut.Children.Add(TeamText("Testing for about 8 seconds...", "Small", 0));
            var t = new Thread(() =>
            {
                IPAddress r; var n = Lag.Active(out r); PingResult home = null, net = null; List<KeyValuePair<string, double>> cities = null; var c = new Thread(() => cities = Lag.Servers()) { IsBackground = true }; c.Start(); string info = Lag.WiFi(n) ? Lag.WiFiInfo() : "";
                if (n != null)
                {
                    var a = new Thread(() => home = Lag.Measure("Your router", r, 30, 200)); a.Start();
                    net = Lag.Measure("The internet", IPAddress.Parse("1.1.1.1"), 30, 200); a.Join();
                }
                c.Join(12000);
                win.Dispatcher.BeginInvoke(new Action(() => { pingBusy = false; if (pingGo != null) pingGo.IsEnabled = true; PingShow(n, home, net, info, cities); }));
            }) { IsBackground = true, Name = "Ping test" };
            t.Start();
        }

        void PingShow(NetworkInterface n, PingResult home, PingResult net, string info, List<KeyValuePair<string, double>> cities)
        {
            if (pingOut == null) return; pingOut.Children.Clear();
            if (n == null) { pingOut.Children.Add(TeamText("No connection found. Check your Wi-Fi or cable.", "Small", 0)); return; }
            var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition());
            int col = 0;
            foreach (var x in new[] { home, net })
            {
                var s = new StackPanel { Margin = new Thickness(0, 0, 20, 0) }; Grid.SetColumn(s, col++);
                s.Children.Add(TeamText(x.Name + (x == home && Lag.WiFi(n) ? " (Wi-Fi" + (info != "" ? ", " + info : "") + ")" : x == home ? " (cable)" : ""), "Small", 0));
                var big = TeamText(x.Ok ? Math.Round(x.Avg) + " ms" : "no answer", "H1", 2); s.Children.Add(big);
                s.Children.Add(TeamText(x.Ok ? "worst " + Math.Round(x.Worst) + " ms, jitter " + Math.Round(x.Jitter) + " ms" + (x.Lost > 0 ? ", " + x.Lost + " of " + x.Sent + " lost" : "") : "", "Small", 2));
                grid.Children.Add(s);
            }
            pingOut.Children.Add(grid);
            { var v = TeamText(PingVerdict(Lag.WiFi(n), home, net, info), "Small", 14); v.FontSize = 14.5; Themed(v, TextBlock.ForegroundProperty, "Text"); pingOut.Children.Add(v); }
            if (cities == null || cities.Count == 0) return;
            pingOut.Children.Add(TeamText("Closest game servers", "CardTitle", 22));
            pingOut.Children.Add(TeamText("Fortnite, Valorant, League and many more games have servers in these cities. Lower is better.", "Small", 2));
            var list = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            for (int i = 0; i < cities.Count; i++)
            {
                var b = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 8, 8) }; Themed(b, Border.BackgroundProperty, i == 0 ? "NavActive" : "Inset");
                var t = new TextBlock { Text = cities[i].Key + "  " + Math.Round(cities[i].Value) + " ms" }; Themed(t, TextBlock.ForegroundProperty, i == 0 ? "AccentText" : "Text"); b.Child = t; list.Children.Add(b);
            }
            pingOut.Children.Add(list);
            pingOut.Children.Add(TeamText("Can you pick a server in your game? Pick " + cities[0].Key + ", or the region it is in. Fortnite: Europe. Roblox and most other games choose a server close to you by themselves.", "Small", 6));
        }

        /// What it means, in plain words. Also used by the test.
        static string PingVerdict(bool wifi, PingResult home, PingResult net, string info)
        {
            bool homeBad = !home.Ok || home.Avg > 10 || home.Worst > 80 || home.Lost > 0, netBad = !net.Ok || net.Avg - home.Avg > 60 || net.Lost > home.Lost + 1;
            if (!home.Ok && !net.Ok) return "Nothing answered. Your network may block pings: that is normal on some school and work networks.";
            if (homeBad && wifi) return "Your Wi-Fi is the problem: the router alone already takes " + Math.Round(home.Worst) + " ms at its worst." + (info.Contains("2.4") ? " You are on 2.4 GHz: pick the 5 GHz network of your router if it has one." : "") + " Sit closer to the router, or use a cable for games.";
            if (homeBad) return "The connection to your router is slow or loses packets. Check the cable, or try another port.";
            if (netBad) return "Your Wi-Fi is fine. The delay is in your internet connection itself: try again when nobody else is streaming or downloading at home.";
            return "All good: your Wi-Fi and internet are fast and steady. If a game still lags, it is the distance to its server: pick a server close to you in the game.";
        }

        void PingTest(Action<string, bool> ok)
        {
            Func<double, double, int, PingResult> pr = (a, w, l) => new PingResult { Name = "x", Sent = 30, Lost = l, Avg = a, Worst = w };
            ok("ping: Wi-Fi spikes are the Wi-Fi", PingVerdict(true, pr(4, 140, 0), pr(20, 150, 0), "signal 60%, 2.4 GHz").StartsWith("Your Wi-Fi is the problem") && PingVerdict(true, pr(4, 140, 0), pr(20, 150, 0), "signal 60%, 2.4 GHz").Contains("5 GHz"));
            ok("ping: a slow internet is the internet", PingVerdict(true, pr(3, 9, 0), pr(95, 120, 0), "").StartsWith("Your Wi-Fi is fine"));
            ok("ping: all good", PingVerdict(false, pr(1, 3, 0), pr(14, 22, 0), "").StartsWith("All good"));
            ok("ping: blocked pings are explained", PingVerdict(true, pr(0, 0, 30), pr(0, 0, 30), "").StartsWith("Nothing answered"));
            ok("ping: a Wi-Fi name with odd signs is refused", !Lag.Scans("a\" & del", false) && !Lag.Scans("", false));
            IPAddress r; var n = Lag.Active(out r); var one = r == null ? null : Lag.Measure("router", r, 3, 50); ok("ping: measuring works", n == null || one != null && one.Sent == 3); var near = Lag.Servers(); ok("ping: server cities, closest first", near.Count == 0 || near.Count >= 4 && near[0].Value <= near[near.Count - 1].Value);
            E<RadioButton>("NavPing").IsChecked = true; DoEvents(); ok("ping: the page", pingGo != null && E<StackPanel>("PingTweakList").Children.Count > 1);
        }
    }
}
