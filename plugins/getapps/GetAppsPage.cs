// Quillion - the Get apps page: pick games and apps, Quillion downloads and installs them one after the other (see GetApps.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Pulse;
using Quillion;
using Quillion.Kit;

namespace QuillionGetApps
{
    public partial class GetAppsPlugin : KitPlugin
    {
        class GaRow { public GetApp App; public TextBlock Sub; public Border Bar, Track; public ContentControl Act; public string Shown; }
        List<GetApp> gaApps; HashSet<string> gaHave = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, GetJob> gaJobs = new Dictionary<string, GetJob>(StringComparer.OrdinalIgnoreCase); readonly Queue<GetJob> gaQueue = new Queue<GetJob>(); GetJob gaNow;
        readonly List<GaRow> gaRows = new List<GaRow>(); string gaCat, gaWhy = ""; bool gaLoading; WrapPanel gaCats; StackPanel gaList; TextBox gaFind; TextBlock gaState; DispatcherTimer gaTick;

        void ShowGetApps()
        {
            string want = Q.Get("ga.open"); if (want != null) { gaCat = want; Q.SetMem("ga.open", null); }
            var to = body; to.Children.Clear();
            gaFind = new TextBox { Style = (Style)win.FindResource("Input"), Width = 300, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 40 }; AutomationProperties.SetName(gaFind, "Search games and apps");
            gaFind.TextChanged += (s, e) => GaDraw();
            to.Children.Add(TeamText("Search", "Small", 0)); gaFind.Margin = new Thickness(0, 4, 0, 0); to.Children.Add(gaFind);
            gaCats = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) }; to.Children.Add(gaCats);
            gaState = TeamText("", "Small", 8); AutomationProperties.SetLiveSetting(gaState, AutomationLiveSetting.Polite); to.Children.Add(gaState);
            gaList = new StackPanel { Margin = new Thickness(0, 4, 0, 0) }; to.Children.Add(gaList);
            to.Children.Add(TeamText("Quillion downloads from the maker itself, not from a browser or the Microsoft Store, and only opens a file when its checksum or signature fits. When you install an app you agree to the terms of its maker. Games with Steam or Epic are installed by those apps.", "Small", 18));
            GaDraw(); if (gaApps == null) GaLoad(); else GaLook();
        }
        void GetAppsLeave() { gaRows.Clear(); gaCats = null; gaList = null; gaFind = null; gaState = null; body.Children.Clear(); }

        void GaLoad()
        {
            if (gaLoading) return; gaLoading = true; gaWhy = ""; GaDraw();
            string test = selfTest ? Environment.GetEnvironmentVariable("QUILLION_APPS") : null;
            var t = new Thread(() =>
            {
                string why = ""; List<GetApp> l; HashSet<string> have = null;
                try { l = test != null ? GetApps.Parse(File.ReadAllText(test, Encoding.UTF8)) : GetApps.Load(logDir, out why); have = GetApps.Installed(l); } catch (Exception ex) { l = new List<GetApp>(); why = ex.Message; }
                win.Dispatcher.BeginInvoke(new Action(() => { gaLoading = false; gaWhy = why; if (l.Count > 0) { gaApps = l; if (have != null) gaHave = have; } GaDraw(); }));
            }) { IsBackground = true, Name = "App list" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        /// Looks again what is installed, for example after you removed something.
        void GaLook()
        {
            var l = gaApps; var t = new Thread(() => { HashSet<string> have; try { have = GetApps.Installed(l); } catch { return; } win.Dispatcher.BeginInvoke(new Action(() => { gaHave = have; foreach (var j in gaJobs.Where(x => x.Value.State == GetState.Done && x.Value.App.Own).ToList()) if (j.Value.Text == "" && have.Contains(j.Key)) gaJobs.Remove(j.Key); GaUpdate(); })); }) { IsBackground = true, Name = "Installed apps" };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        // ------------------------------------------------------------ drawing
        void GaDraw()
        {
            if (gaList == null) return;
            gaRows.Clear(); gaList.Children.Clear(); gaCats.Children.Clear();
            if (gaApps == null)
            {
                gaState.Text = gaLoading ? "Getting the list..." : gaWhy;
                if (!gaLoading && gaWhy != "") { var again = TeamButton("Try again", "Ghost", b => GaLoad()); again.HorizontalAlignment = HorizontalAlignment.Left; gaList.Children.Add(again); }
                return;
            }
            var cats = gaApps.Select(a => a.Cat).Distinct().ToList(); if (gaCat == null || gaCat != "Installed" && !cats.Contains(gaCat)) gaCat = cats[0];
            string find = gaFind.Text.Trim();
            foreach (var c in cats.Concat(new[] { "Installed" }))
            {
                string cat = c; var b = TeamButton(c, find == "" && c == gaCat ? "On" : "Ghost", z => { gaCat = cat; if (gaFind.Text != "") gaFind.Text = ""; else GaDraw(); });
                b.Margin = new Thickness(0, 0, 8, 8); b.Padding = new Thickness(14, 7, 14, 7); gaCats.Children.Add(b);
            }
            var show = find != "" ? gaApps.Where(a => a.Name.IndexOf(find, StringComparison.OrdinalIgnoreCase) >= 0).Concat(gaApps.Where(a => a.Name.IndexOf(find, StringComparison.OrdinalIgnoreCase) < 0 && (a.What + " " + a.Cat).IndexOf(find, StringComparison.OrdinalIgnoreCase) >= 0)).ToList()
                : gaCat == "Installed" ? gaApps.Where(a => gaHave.Contains(a.Name)).ToList() : gaApps.Where(a => a.Cat == gaCat).ToList();
            if (show.Count == 0) gaList.Children.Add(TeamText(find != "" ? "Nothing with \"" + find + "\". Is something missing? Tell us in #ideas on our Discord." : "Nothing from this list is installed yet.", "Small", 6));
            foreach (var a in show) gaList.Children.Add(GaLine(a));
            GaUpdate();
        }

        UIElement GaLine(GetApp a)
        {
            var r = new GaRow { App = a };
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tile = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center }; Themed(tile, Border.BackgroundProperty, "Inset");
            var letter = new TextBlock { Text = a.Name.Substring(0, 1).ToUpperInvariant(), FontSize = 16, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; Themed(letter, TextBlock.ForegroundProperty, "AccentText"); tile.Child = letter; g.Children.Add(tile);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(words, 1); g.Children.Add(words);
            words.Children.Add(TeamLine(a.Name, true)); r.Sub = TeamText("", "Small", 1); words.Children.Add(r.Sub);
            r.Track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 7, 0, 1), Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Stretch }; Themed(r.Track, Border.BackgroundProperty, "Track");
            r.Bar = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }; Themed(r.Bar, Border.BackgroundProperty, "Accent"); r.Track.Child = r.Bar; words.Children.Add(r.Track);
            r.Act = new ContentControl { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0), Focusable = false }; Grid.SetColumn(r.Act, 2); g.Children.Add(r.Act);
            gaRows.Add(r); return TeamRow(g);
        }

        void GaUpdate()
        {
            if (gaList == null || gaApps == null) return;
            foreach (var r in gaRows)
            {
                var a = r.App; GetJob j; gaJobs.TryGetValue(a.Name, out j); bool have = gaHave.Contains(a.Name); string say = a.What, act; bool warn = false;
                if (j != null && j.Busy)
                {
                    act = j.State == GetState.Installing || j.State == GetState.Checking ? "busy" : "stop"; double p = j.Total > 0 ? Math.Min(1, (double)j.Got / j.Total) : 0;
                    if (j.State == GetState.Waiting) say = "Waiting for its turn";
                    else if (j.State == GetState.Loading) say = j.Got == 0 ? "Starting the download..." : "Downloading, " + GetApps.Mb(j.Got) + (j.Total > 0 ? " of " + GetApps.Mb(j.Total) : "") + (j.Speed > 1000 ? ", " + GetApps.Mb((long)j.Speed) + " per second" : "");
                    else if (j.State == GetState.Checking) say = "Checking if it is the real file...";
                    else say = a.Quiet ? "Installing. Windows can ask for permission." : "Its own window opens. Follow the steps there.";
                    r.Track.Visibility = j.State == GetState.Waiting ? Visibility.Collapsed : Visibility.Visible; r.Bar.Width = Math.Max(0, r.Track.ActualWidth) * (j.State == GetState.Loading ? p : 1);
                }
                else
                {
                    r.Track.Visibility = Visibility.Collapsed; act = have || j != null && j.State == GetState.Done && a.Own ? "have" : a.Steam > 0 ? "steam" : a.Epic != null ? "epic" : "get";
                    if (j != null && j.State == GetState.Failed) { say = j.Text; warn = true; } else if (j != null && j.Text != "") say = j.Text;
                    else if (a.Size > 0 && act == "get") say = a.What + "  ·  " + GetApps.Mb(a.Size);
                }
                if (r.Sub.Text != say) r.Sub.Text = say; if (warn) r.Sub.Foreground = Brush("#F5A524"); else Themed(r.Sub, TextBlock.ForegroundProperty, "SubText");
                if (r.Shown == act) continue; r.Shown = act; GaRow row = r;
                if (act == "have" || act == "busy") { var t = TeamText(act == "have" ? "Installed" : "Busy", "Small", 0); Themed(t, TextBlock.ForegroundProperty, act == "have" ? "AccentText" : "Muted"); r.Act.Content = t; continue; }
                var b = act == "stop" ? TeamButton("Stop", "Quiet", z => GaStop(row.App)) : TeamButton(act == "steam" ? "Install with Steam" : act == "epic" ? "Install with Epic" : "Install", "Ghost", z => GaInstall(row.App));
                b.Padding = act == "stop" ? b.Padding : new Thickness(16, 8, 16, 8); AutomationProperties.SetName(b, (act == "stop" ? "Stop " : "Install ") + a.Name); r.Act.Content = b;
            }
            int busy = gaJobs.Values.Count(x => x.Busy);
            gaState.Text = busy > 1 ? "Busy with " + gaNow.App.Name + ", then " + (busy - 1) + " more." : busy == 1 ? "Busy with " + gaJobs.Values.First(x => x.Busy).App.Name + ". You can use your PC." : gaApps.Count + " games and apps, " + gaHave.Count + " of them on this PC.";
        }

        // ------------------------------------------------------------ doing
        void GaInstall(GetApp a)
        {
            GetJob j; if (gaJobs.TryGetValue(a.Name, out j) && j.Busy) return;
            if (!a.Own)
            {
                bool there = a.Steam > 0 ? GetApps.SteamExe() != null : GetApps.HasEpic; string shop = a.Steam > 0 ? "Steam" : "Epic Games"; j = new GetJob { App = a, State = GetState.Done }; gaJobs[a.Name] = j;
                if (there)
                {
                    try { if (!selfTest) Discord.Uri(a.Steam > 0 ? "steam://install/" + a.Steam : "com.epicgames.launcher://store/p/" + a.Epic); j.Text = shop + " opens. Choose there where it goes."; Log(a.Name + ": " + shop + " takes it from here.", "ok"); }
                    catch (Exception ex) { j.State = GetState.Failed; j.Text = shop + " did not open: " + ex.Message; }
                }
                else
                {
                    var s = gaApps.FirstOrDefault(x => x.Name == shop); j.Text = "This needs " + shop + ". Quillion installs that first. Sign in there, then click here again.";
                    if (s != null) GaInstall(s);
                }
                GaUpdate(); return;
            }
            j = new GetJob { App = a }; gaJobs[a.Name] = j; gaQueue.Enqueue(j);
            if (gaTick == null) { gaTick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) }; gaTick.Tick += (s, e) => { GaUpdate(); if (gaNow == null && gaQueue.Count == 0) gaTick.Stop(); }; }
            gaTick.Start(); GaNext(); GaUpdate();
        }

        void GaStop(GetApp a)
        {
            GetJob j; if (!gaJobs.TryGetValue(a.Name, out j)) return; j.Stop = true;
            if (j.State == GetState.Waiting) { j.State = GetState.Stopped; gaJobs.Remove(a.Name); } GaUpdate();
        }

        void GaNext()
        {
            if (gaNow != null) return;
            while (gaQueue.Count > 0 && gaQueue.Peek().Stop) gaQueue.Dequeue();
            if (gaQueue.Count == 0) return;
            var j = gaNow = gaQueue.Dequeue(); bool admin = isAdmin, check = selfTest; // a test downloads and checks, but never installs
            var t = new Thread(() =>
            {
                GetApps.Run(j, admin, check); HashSet<string> have = null; if (j.State == GetState.Done) try { have = GetApps.Installed(gaApps); } catch { }
                win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    gaNow = null; if (have != null) gaHave = have;
                    if (j.State == GetState.Stopped) gaJobs.Remove(j.App.Name);
                    Log(j.State == GetState.Done ? j.App.Name + " is installed." + (j.Text == "" ? "" : " " + j.Text) : j.App.Name + (j.State == GetState.Stopped ? ": stopped." : ": " + j.Text), j.State == GetState.Done ? "ok" : j.State == GetState.Stopped ? "info" : "warn");
                    GaNext(); GaUpdate();
                }));
            }) { IsBackground = true, Name = "Get " + j.App.Name };
            t.SetApartmentState(ApartmentState.STA); t.Start();
        }

        // ------------------------------------------------------------ --profiletest part
        void GetAppsTest(Action<string, bool> ok, Action<double> wait)
        {
            Func<string, GetApp> mk = n => new GetApp { Name = n, Url = "https://x/y.exe" };
            var l = new List<GetApp> { mk("Roblox"), mk("Roblox Studio"), mk("Git"), mk("Steam"), new GetApp { Name = "Java 8", Url = "https://x/j.msi", Codes = { "{J8}" } } }; var have = new HashSet<string>();
            GetApps.Match(l, new List<string> { "Roblox Studio for Milo", "GitHub Desktop", "SteamVR" }, new HashSet<string> { "{J8}" }, have);
            ok("get apps: finds only what is really there", have.SetEquals(new[] { "Roblox Studio", "Java 8" }));
            ok("get apps: an unsafe or broken line is left out", GetApps.Parse("{\"v\":1,\"apps\":[{\"name\":\"A\",\"cat\":\"c\",\"url\":\"http://a/b.exe\",\"sha\":\"" + new string('a', 64) + "\",\"kind\":\"exe\"},{\"name\":\"B\",\"cat\":\"c\",\"url\":\"https://a/b.exe\",\"sha\":\"zz\",\"kind\":\"exe\"},{\"name\":\"C\",\"cat\":\"c\",\"epic\":\"a?b\"},{\"name\":\"D\",\"cat\":\"c\",\"steam\":730}]}").Select(x => x.Name).SequenceEqual(new[] { "D" }));
            string note = Shell.Sys("notepad.exe"), tmp = Path.Combine(Path.GetTempPath(), "quillion-sign-" + Guid.NewGuid().ToString("N") + ".exe"), mine = typeof(Quillion.Q).Assembly.Location;
            using (var f = new FileStream(mine, FileMode.Open, FileAccess.Read, FileShare.Read)) ok("get apps: an unsigned file does not pass", GetApps.SignedBy(mine) == null && GetApps.Check(new GetApp { Sha = new string('0', 64), Signer = "Valve Corp." }, mine, f) != null);
            if (Environment.GetEnvironmentVariable("QUILLION_APPS") == null) return;
            Open("Get"); for (int n = 0; n < 60 && gaApps == null; n++) wait(0.2);
            ok("get apps: the list is there", gaApps != null && gaApps.Count > 100 && gaRows.Count > 10); gaHave = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Discord", "Steam" }; GaDraw(); wait(0.3); Shot("get");
            gaFind.Text = "minecraft"; ok("get apps: search", gaRows.Count >= 6 && gaRows.Any(x => x.App.Name == "Minecraft Launcher") && gaRows.Any(x => x.App.Name == "OneClient")); gaFind.Text = "qqqq"; ok("get apps: nothing found says so", gaRows.Count == 0 && gaList.Children.Count == 1); gaFind.Text = "";
            // really download small ones (checked, never installed), and one with a wrong checksum
            var small = new[] { "Steam", "Process Lasso", "Minecraft Launcher", "MSI Afterburner" }.Select(n => gaApps.First(a => a.Name == n)).ToList(); var evil = gaApps.First(a => a.Name == "7-Zip"); string sha = evil.Sha; evil.Sha = new string('0', 64); gaHave.Clear();
            foreach (var a in small) GaInstall(a); GaInstall(evil); gaCat = "Launchers"; GaDraw(); wait(0.5); Shot("get_busy");
            for (int n = 0; n < 400 && (gaNow != null || gaQueue.Count > 0); n++) wait(0.2); evil.Sha = sha;
            foreach (var a in small) ok("get apps: " + a.Name + " downloads and is real " + gaJobs[a.Name].Text, gaJobs[a.Name].State == GetState.Done);
            ok("get apps: a changed file is not opened", gaJobs["7-Zip"].State == GetState.Failed && gaJobs["7-Zip"].Text.Contains("did not open it"));
            small[0].Sha = new string('1', 64); gaJobs.Clear(); GaInstall(small[0]); for (int n = 0; n < 200 && gaNow != null; n++) wait(0.2); ok("get apps: Steam with a new file passes on its signature", gaJobs["Steam"].State == GetState.Done);
            small[0].Signer = "Someone Else"; gaJobs.Clear(); GaInstall(small[0]); for (int n = 0; n < 200 && gaNow != null; n++) wait(0.2); ok("get apps: another signer is refused", gaJobs["Steam"].State == GetState.Failed);
            var big = gaApps.First(a => a.Name == "Spotify"); GaInstall(big); for (int n = 0; n < 100 && gaJobs["Spotify"].Got == 0; n++) wait(0.05); GaStop(big); for (int n = 0; n < 60 && gaNow != null; n++) wait(0.1); ok("get apps: Stop works", !gaJobs.ContainsKey("Spotify") && gaNow == null);
            ok("get apps: nothing stays behind", Directory.GetDirectories(isAdmin ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") : DeskUser.Temp, "Quillion-*").Length == 0);
            GaInstall(gaApps.First(a => a.Steam == 4262460)); ok("get apps: ROB RUN goes to Steam", gaJobs["ROB RUN"].Text != ""); for (int n = 0; n < 200 && gaNow != null; n++) wait(0.2);
            gaJobs.Clear(); gaCat = "Games"; GaDraw(); wait(0.2); Shot("get_games"); gaCat = null; gaApps = null;
        }
    }
}
