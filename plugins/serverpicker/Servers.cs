// Quillion plugin: Server picker. Valve publishes the list of its CS2 data centres (with their relay addresses). This
// pings one relay of each and shows which are closest. It can set the CS2 config so matchmaking only uses servers with
// good ping for you. Nothing reroutes your connection.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using Quillion;

namespace QuillionServers
{
    public class Pop { public string Id, Name, Ip; public double Ms; }

    static class Valve
    {
        const string Url = "https://api.steampowered.com/ISteamApps/GetSDRConfig/v1/?appid=730";
        /// The data centres in Valve's list (the ones that have relays).
        public static List<Pop> Parse(string json)
        {
            var list = new List<Pop>();
            var root = new JavaScriptSerializer { MaxJsonLength = 8 << 20 }.Deserialize<Dictionary<string, object>>(json);
            object pops; if (root == null || !root.TryGetValue("pops", out pops) || !(pops is Dictionary<string, object>)) return list;
            foreach (var kv in (Dictionary<string, object>)pops)
            {
                var p = kv.Value as Dictionary<string, object>; if (p == null) continue;
                object relays, desc; if (!p.TryGetValue("relays", out relays) || !(relays is System.Collections.ArrayList) || ((System.Collections.ArrayList)relays).Count == 0) continue;
                var first = ((System.Collections.ArrayList)relays)[0] as Dictionary<string, object>; object ip;
                if (first == null || !first.TryGetValue("ipv4", out ip)) continue;
                IPAddress a; if (!IPAddress.TryParse(ip as string, out a)) continue;
                list.Add(new Pop { Id = kv.Key, Name = p.TryGetValue("desc", out desc) ? desc as string ?? kv.Key : kv.Key, Ip = a.ToString() });
            }
            return list;
        }
        public static List<Pop> Measure()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            string json; using (var w = new WebClient()) { w.Headers[HttpRequestHeader.UserAgent] = "Quillion"; json = w.DownloadString(Url); }
            var pops = Parse(json);
            Parallel.ForEach(pops, new ParallelOptions { MaxDegreeOfParallelism = 12 }, p =>
            {
                double best = double.MaxValue;
                using (var ping = new Ping()) for (int i = 0; i < 3; i++) try { var r = ping.Send(p.Ip, 1500); if (r.Status == IPStatus.Success) best = Math.Min(best, r.RoundtripTime); } catch { }
                p.Ms = best;
            });
            return pops.Where(p => p.Ms < double.MaxValue).OrderBy(p => p.Ms).ToList();
        }
        /// The ping limit for matchmaking: your best plus some room, between 40 and 150 ms.
        public static int Limit(double best) { return (int)Math.Max(40, Math.Min(150, Math.Ceiling((best + 30) / 10) * 10)); }
    }

    public class ServersPlugin : Plugin
    {
        StackPanel output; Button go;

        public override void Show(string page, StackPanel to)
        {
            var card = Q.Section(to, "CS2 data centres");
            card.Children.Add(Q.Text("Quillion pings the data centres of Valve for a few seconds. The lower the number, the better your games feel there.", "Small", 2));
            go = Q.Button("Measure", "Primary", b => Run()); go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0); card.Children.Add(go);
            output = new StackPanel { Margin = new Thickness(0, 12, 0, 0) }; card.Children.Add(output);
            var other = Q.Section(to, "Other games");
            other.Children.Add(Q.Text("Fortnite shows the ping of each region itself: Settings > Game > Matchmaking region. Valorant and League pick the closest server for you. For where lag comes from (your Wi-Fi or your internet), use the Ping plugin.", "Small", 2));
            other.Children.Add(Q.Button("Open Ping", "Ghost", b => Q.Open("Ping")));
        }

        void Run()
        {
            go.IsEnabled = false; output.Children.Clear(); output.Children.Add(Q.Text("Measuring...", "Small")); Q.Busy(1);
            Task.Run(() => Valve.Measure()).ContinueWith(t => Q.UI(() =>
            {
                Q.Busy(-1); go.IsEnabled = true; output.Children.Clear();
                if (t.IsFaulted || t.Result.Count == 0) { output.Children.Add(Q.Text("Could not reach the servers of Valve. Is your internet on?", "Small")); return; }
                var list = t.Result; int limit = Valve.Limit(list[0].Ms);
                foreach (var p in list.Take(8)) output.Children.Add(Q.Row(Q.TwoSides(Q.Text(p.Name, "Small"), Q.Text(Math.Round(p.Ms) + " ms", "Small"))));
                output.Children.Add(Q.Text("Closest: " + list[0].Name + ". A good ping limit for you is " + limit + " ms: CS2 then skips servers that are further away (finding a match can take a bit longer).", "Small", 10));
                var use = Q.Button("Use " + limit + " ms in my CS2 config", "Ghost", b =>
                {
                    Q.Set("cs2config.maxping", limit.ToString());
                    Q.Log("Ping limit " + limit + " ms saved. Click Make my config on the CS2 config page to write it.", "ok");
                });
                use.HorizontalAlignment = HorizontalAlignment.Left; use.Margin = new Thickness(0, 10, 0, 0); output.Children.Add(use);
            }));
        }

        public override void Test(Action<string, bool> ok)
        {
            string json = "{\"pops\":{\"ams\":{\"desc\":\"Amsterdam (Netherlands)\",\"relays\":[{\"ipv4\":\"155.133.248.36\"}]},\"ctu\":{\"desc\":\"China\"},\"bad\":{\"relays\":[{\"ipv4\":\"x\"}]}}}";
            var pops = Valve.Parse(json);
            ok("serverpicker: reads Valve's list", pops.Count == 1 && pops[0].Name == "Amsterdam (Netherlands)" && pops[0].Ip == "155.133.248.36");
            ok("serverpicker: ping limit", Valve.Limit(12) == 50 && Valve.Limit(2) == 40 && Valve.Limit(300) == 150);
        }
    }
}
