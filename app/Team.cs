// Quillion - Team panel (Settings > Team): the admin panel of our Discord server, for the Owner and Moderators.
// You sign in with a code that only the bot gives out (#admin-panel > Open panel > Use it in the Quillion app).
// - Without signing in this page does nothing and talks to nobody. After that it only asks the bot while the page is open.
// - Everything is thrown away when you leave the page, so it costs no RAM in the background.
// The forms for a post are in TeamPosts.cs, the connection with the bot in TeamApi.cs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Pulse
{
    public partial class PulseApp
    {
        string teamPass, teamView = "members", teamOpen, teamWhy;
        Dictionary<string, object> team; // the last answer of the bot
        Dictionary<string, Dictionary<string, object>> teamOnline;
        readonly Dictionary<string, ImageSource> teamFaces = new Dictionary<string, ImageSource>();
        int teamRound; // goes up when you leave: late answers are then ignored
        bool teamBusy;
        DispatcherTimer teamTimer;
        TextBlock teamSay, teamRaidT, teamRaidP;
        ToggleButton teamRaid;
        TextBox teamFind;
        StackPanel teamTabs, teamList, teamForm, teamSide;

        bool TeamSignedIn { get { return teamPass != null || Settings.Get("teamPass") != null; } }

        void WireTeam() { E<Button>("BtnSupportTeam").Click += (s, e) => E<RadioButton>("NavTeam").IsChecked = true; }

        // ------------------------------------------------------------ building blocks
        static void Themed(FrameworkElement e, DependencyProperty p, string key) { e.SetResourceReference(p, key); }
        TextBlock TeamText(string text, string style, double top = 0) { return new TextBlock { Text = text, Style = (Style)win.FindResource(style), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) }; }
        /// One line that ends in ... when it does not fit.
        TextBlock TeamLine(string text, bool strong)
        {
            var t = TeamText(text, "Small");
            t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis;
            if (strong) { t.FontSize = 13.5; t.FontWeight = FontWeights.SemiBold; Themed(t, TextBlock.ForegroundProperty, "Text"); }
            return t;
        }
        Button TeamButton(string text, string style, Action<Button> run)
        {
            var b = new Button { Content = text, Style = (Style)win.FindResource(style) };
            b.Click += (s, e) => run(b);
            return b;
        }
        Border TeamRow(UIElement child)
        {
            var b = new Border { Child = child, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 9, 0, 9) };
            Themed(b, Border.BorderBrushProperty, "Line");
            return b;
        }
        static Grid TwoSides(FrameworkElement l, FrameworkElement r)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(l);
            r.Margin = new Thickness(12, 0, 0, 0); r.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(r, 1);
            g.Children.Add(r);
            return g;
        }

        /// You have to keep it pressed until it is full, so nothing big happens by accident.
        Border TeamHold(string text, double ms, Action run)
        {
            var red = Brush("#FF7A7A");
            var fill = new Border { Background = Brush("#55FF7A7A"), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            var g = new Grid { ClipToBounds = true };
            g.Children.Add(fill);
            g.Children.Add(new TextBlock { Text = text, Foreground = red, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(17, 8, 17, 8), HorizontalAlignment = HorizontalAlignment.Center });
            var b = new Border { Child = g, Cursor = Cursors.Hand, Focusable = true, BorderBrush = red, BorderThickness = new Thickness(1), Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left };
            Themed(b, Border.CornerRadiusProperty, "RBtn");
            AutomationProperties.SetName(b, text);
            var sw = new Stopwatch();
            var t = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
            Action stop = () => { t.Stop(); sw.Reset(); fill.Width = 0; };
            Action start = () => { if (sw.IsRunning || teamBusy) return; sw.Restart(); t.Start(); };
            t.Tick += (s, e) =>
            {
                if (!b.IsVisible) { stop(); return; }
                double p = sw.ElapsedMilliseconds / ms;
                if (p < 1) { fill.Width = g.ActualWidth * p; return; }
                stop();
                if (b.IsMouseCaptured) b.ReleaseMouseCapture();
                run();
            };
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; b.Focus(); b.CaptureMouse(); start(); };
            b.MouseLeftButtonUp += (s, e) => { stop(); b.ReleaseMouseCapture(); };
            b.LostMouseCapture += (s, e) => stop();
            b.LostKeyboardFocus += (s, e) => stop();
            b.KeyDown += (s, e) => { if (e.Key == Key.Space || e.Key == Key.Enter) { e.Handled = true; if (!e.IsRepeat) start(); } };
            b.KeyUp += (s, e) => stop();
            return b;
        }

        static readonly int[] TeamMin = { 5, 10, 30, 60, 180, 720, 1440, 4320, 10080, 20160, 40320 };
        static readonly string[] TeamMinName = { "5 minutes", "10 minutes", "30 minutes", "1 hour", "3 hours", "12 hours", "1 day", "3 days", "1 week", "2 weeks", "4 weeks" };
        static int Minutes(Slider s) { return TeamMin[(int)Math.Round(s.Value)]; }
        StackPanel TeamTime(string label, int start, out Slider slider)
        {
            var name = new Run(TeamMinName[start]) { FontWeight = FontWeights.SemiBold };
            name.SetResourceReference(TextElement.ForegroundProperty, "Text");
            var t = TeamText("", "Small");
            t.Inlines.Add(new Run(label + "  ")); t.Inlines.Add(name);
            var s = new Slider { Style = (Style)win.FindResource("Slim"), Minimum = 0, Maximum = TeamMin.Length - 1, Value = start, IsSnapToTickEnabled = true, TickFrequency = 1, SmallChange = 1, LargeChange = 1, Margin = new Thickness(0, 4, 0, 0), Focusable = true };
            AutomationProperties.SetName(s, label);
            s.ValueChanged += (a, e) => name.Text = TeamMinName[(int)Math.Round(s.Value)];
            var p = new StackPanel();
            p.Children.Add(t); p.Children.Add(s);
            slider = s;
            return p;
        }

        /// Discord's own codes become normal words.
        string TeamPlain(string t)
        {
            var people = J.List(team, "people"); var ch = J.Obj(team, "channels");
            t = Regex.Replace(t ?? "", @"<@!?(\d+)>", m => { var p = people.FirstOrDefault(x => J.Str(x, "id") == m.Groups[1].Value); return p == null ? "someone" : J.Str(p, "name"); });
            t = Regex.Replace(t, @"<#(\d+)>", m => "#" + (ch == null ? "channel" : ch.Where(k => Convert.ToString(k.Value) == m.Groups[1].Value).Select(k => k.Key).DefaultIfEmpty("channel").First()));
            t = Regex.Replace(t, @"<t:(\d{1,10})(?::\w)?>", m => J.Date(double.Parse(m.Groups[1].Value, Inv) * 1000).ToString("d MMM yyyy, HH:mm", Inv));
            t = Regex.Replace(t, @"\[([^\]]+)\]\([^)]+\)", "$1");
            t = Regex.Replace(t, @":? ?https://discord\.com/channels/\S+", "");
            t = Regex.Replace(t, @"\*\*|`|\*(?=\S)", "");
            t = Regex.Replace(t, @"^[^\p{L}\p{N}#@]+", "");
            return t.Replace("\r", "").Split(new[] { "\n\n" }, StringSplitOptions.None)[0].Trim();
        }

        // ------------------------------------------------------------ talking to the bot
        void TeamCall(Dictionary<string, object> body, Action<Dictionary<string, object>> done)
        {
            int round = teamRound; string pass = teamPass;
            SetBusy(1);
            Task.Run(() => TeamApi.Call(body, pass)).ContinueWith(t => win.Dispatcher.BeginInvoke(new Action(() =>
            {
                SetBusy(-1);
                var d = t.IsFaulted ? J.New("error", "Something went wrong. Try it again.") : t.Result;
                if (round != teamRound) { if (J.Str(body, "op") == "act") TeamLog(d); return; } // you already left the page
                if (pass != null && J.Yes(d, "login")) { TeamSignOut(J.Str(d, "error") + " Get a new code in Discord."); return; }
                done(d);
            })));
        }

        static bool TeamOk(Dictionary<string, object> d) { return J.Str(d, "error") == "" && J.Yes(d, "ok"); }
        string TeamResult(Dictionary<string, object> d) { string e = J.Str(d, "error"); return e != "" ? e : (J.Str(d, "title").TrimEnd('.') + ". " + TeamPlain(J.Str(d, "text"))).Trim(); }
        void TeamLog(Dictionary<string, object> d) { Log("Team: " + TeamResult(d), TeamOk(d) ? "ok" : "warn"); }
        void TeamTell(string text, bool bad)
        {
            if (teamSay == null) return;
            teamSay.Text = text;
            teamSay.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
            if (bad) teamSay.Foreground = Brush("#F5A524"); else Themed(teamSay, TextBlock.ForegroundProperty, "AccentText");
        }

        void TeamAct(string act, Dictionary<string, object> v, Action ok)
        {
            if (teamBusy) return;
            teamBusy = true;
            TeamTell("Working on it...", false);
            TeamCall(J.New("op", "act", "act", act, "v", v), d =>
            {
                teamBusy = false;
                TeamLog(d);
                TeamTell(TeamResult(d), !TeamOk(d));
                if (!TeamOk(d)) return;
                if (ok != null) ok();
                TeamRefresh();
            });
        }

        void TeamRefresh()
        {
            TeamCall(J.New("op", "state"), d =>
            {
                var st = J.Obj(d, "state");
                if (st != null) { team = st; TeamDraw(); }
                else if (team == null) TeamTell(J.Str(d, "error"), true);
            });
        }

        // ------------------------------------------------------------ opening and leaving the page
        void ShowTeam()
        {
            TeamLeave();
            if (teamPass == null && !selfTest && Settings.Get("teamPass") != null) teamPass = TeamApi.Unlock(Settings.Get("teamPass"));
            if (teamPass == null) { TeamSignInPage(null); return; }
            TeamPage();
            TeamTell("Loading...", false);
            TeamRefresh();
            teamTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
            teamTimer.Tick += (s, e) => { if (teamOpen == null && !teamBusy && win.IsVisible && win.WindowState != WindowState.Minimized) TeamRefresh(); };
            teamTimer.Start();
        }

        void TeamLeave()
        {
            teamRound++;
            teamBusy = false; teamOpen = null; teamWhy = null; team = null; teamOnline = null; teamView = "members";
            teamFaces.Clear();
            if (teamTimer != null) { teamTimer.Stop(); teamTimer = null; }
            teamSay = teamRaidT = teamRaidP = null; teamRaid = null; teamFind = null; teamTabs = teamList = teamForm = teamSide = null;
            E<StackPanel>("TeamRoot").Children.Clear();
        }

        void TeamSignOut(string why)
        {
            teamPass = null;
            if (!selfTest) Settings.Set("teamPass", null);
            TeamLeave();
            TeamSignInPage(why);
        }

        void TeamSignInPage(string why)
        {
            var root = E<StackPanel>("TeamRoot");
            root.Children.Clear();
            root.Children.Add(TeamText("Team panel", "H1"));
            root.Children.Add(TeamText("For the Owner and Moderators of the Quillion Discord server. You sign in with a code from Discord, not with a password.", "Sub", 4));
            var steps = TeamText("1.  In Discord, open #admin-panel and click Open panel\n2.  Click Use it in the Quillion app and copy the code\n3.  Paste it here. The code works for 3 minutes", "Small", 22);
            steps.LineHeight = 24; steps.FontSize = 13.5;
            root.Children.Add(steps);
            var box = new TextBox { Style = (Style)win.FindResource("Input"), MaxLength = 600, Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 0) };
            AutomationProperties.SetName(box, "Code from Discord");
            root.Children.Add(box);
            var say = TeamText(why ?? "", "Small", 10);
            say.Foreground = Brush("#F5A524");
            Button go = null;
            Action run = () =>
            {
                string code = Regex.Replace(box.Text, @"[\s`]", "");
                if (!go.IsEnabled) return;
                if (code == "") { say.Text = "Paste the code first."; return; }
                go.IsEnabled = false; say.Text = "Signing in...";
                TeamCall(J.New("op", "login", "app", true, "token", code), d =>
                {
                    go.IsEnabled = true;
                    string pass = J.Str(d, "session");
                    if (pass == "") { say.Text = J.Str(d, "error") == "" ? "That did not work. Try it again." : J.Str(d, "error"); return; }
                    teamPass = pass;
                    if (!selfTest)
                        try { Settings.Set("teamPass", TeamApi.Lock(pass)); }
                        catch { Log("Windows could not save the sign-in, so you need a new code next time.", "warn"); }
                    Log("Signed in to the team panel.", "ok");
                    ShowTeam();
                });
            };
            go = TeamButton("Sign in", "Primary", b => run());
            go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0);
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) run(); };
            root.Children.Add(go);
            root.Children.Add(say);
        }

        // ------------------------------------------------------------ the page
        void TeamPage()
        {
            var root = E<StackPanel>("TeamRoot");
            root.Children.Clear();
            root.Children.Add(TwoSides(TeamText("Team panel", "H1"), TeamButton("Sign out", "Quiet", b => TeamSignOut(null))));
            teamSay = TeamText("", "Small", 6);
            teamSay.Visibility = Visibility.Collapsed;
            AutomationProperties.SetLiveSetting(teamSay, AutomationLiveSetting.Polite);
            root.Children.Add(teamSay);

            var g = new Grid { Margin = new Thickness(0, 16, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
            var left = new StackPanel { Margin = new Thickness(0, 0, 36, 0) };
            var right = new StackPanel();
            Grid.SetColumn(right, 1);
            g.Children.Add(left); g.Children.Add(right);
            root.Children.Add(g);

            // left: who
            teamTabs = new StackPanel { Orientation = Orientation.Horizontal };
            teamFind = new TextBox { Style = (Style)win.FindResource("Input"), MaxLength = 60, Margin = new Thickness(0, 10, 0, 4) };
            AutomationProperties.SetName(teamFind, "Find a member");
            teamFind.TextChanged += (s, e) => { teamOpen = null; TeamPeople(); };
            var hint = TeamText("Find a member", "Small");
            hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Center; hint.Margin = new Thickness(12, 6, 0, 0);
            Themed(hint, TextBlock.ForegroundProperty, "Muted");
            teamFind.TextChanged += (s, e) => hint.Visibility = ((TextBox)s).Text == "" ? Visibility.Visible : Visibility.Hidden;
            var find = new Grid(); find.Children.Add(teamFind); find.Children.Add(hint);
            teamList = new StackPanel();
            left.Children.Add(teamTabs); left.Children.Add(find); left.Children.Add(teamList);

            // right: make a post, raid mode, and what is going on
            var keys = new UniformGrid { Rows = 1, Margin = new Thickness(-4, 0, -4, 0) };
            keys.Children.Add(TeamKey("News", "key_news.png", TeamNews));
            keys.Children.Add(TeamKey("Giveaway", "key_giveaway.png", TeamGiveaway));
            keys.Children.Add(TeamKey("Partner", "key_partner.png", TeamPartner));
            keys.Children.Add(TeamKey("TikTok", "key_tiktok.png", TeamTikTok));
            teamForm = new StackPanel();
            teamSide = new StackPanel();
            right.Children.Add(keys); right.Children.Add(teamForm); right.Children.Add(TeamRaidRow()); right.Children.Add(teamSide);
        }

        Button TeamKey(string name, string picture, Action run)
        {
            var p = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            try
            {
                using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(picture))
                {
                    var i = new Image { Source = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad), Width = 46, Height = 46 };
                    RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
                    p.Children.Add(i);
                }
            }
            catch { } // the name is enough
            p.Children.Add(new TextBlock { Text = name, FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) });
            var b = new Button { Style = (Style)win.FindResource("Key"), Content = p, Margin = new Thickness(4, 0, 4, 0) };
            AutomationProperties.SetName(b, name);
            b.Click += (s, e) =>
            {
                if (team == null || teamBusy) return;
                bool same = teamForm.Tag as string == name;
                TeamCloseForm();
                if (!same) { teamForm.Tag = name; run(); }
            };
            return b;
        }

        Border TeamRaidRow()
        {
            teamRaidT = TeamLine("Raid mode", true);
            teamRaidP = TeamText("", "Small", 2);
            var words = new StackPanel();
            words.Children.Add(teamRaidT); words.Children.Add(teamRaidP);
            teamRaid = new ToggleButton { Style = (Style)win.FindResource("Switch") };
            AutomationProperties.SetName(teamRaid, "Raid mode");
            var sure = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };
            sure.Children.Add(TeamText("New members then need a verified phone number before they can talk. People who are already here notice nothing.", "Small"));
            var hold = TeamHold("Hold to turn on", 900, () => { sure.Visibility = Visibility.Collapsed; TeamAct("raid", J.New("on", true), null); });
            hold.Margin = new Thickness(0, 10, 0, 0);
            sure.Children.Add(hold);
            teamRaid.Click += (s, e) =>
            {
                bool want = teamRaid.IsChecked == true;
                TeamRaidUi(); // the switch shows what is true, not what you want
                if (team == null || teamBusy) return;
                if (!want) TeamAct("raid", J.New("on", false), null);
                else sure.Visibility = sure.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            };
            var all = new StackPanel();
            all.Children.Add(TwoSides(words, teamRaid)); all.Children.Add(sure);
            var row = TeamRow(all);
            row.Margin = new Thickness(0, 14, 0, 0);
            return row;
        }

        void TeamRaidUi()
        {
            if (teamRaid == null) return;
            bool on = J.Yes(team, "raid");
            teamRaid.IsChecked = on;
            teamRaidT.Text = on ? "Raid mode is on" : "Raid mode";
            teamRaidP.Text = on ? "New members need a verified phone number" : "For when fake accounts pour in";
            if (on) teamRaidT.Foreground = Brush("#FF7A7A"); else Themed(teamRaidT, TextBlock.ForegroundProperty, "Text");
        }

        void TeamDraw()
        {
            if (teamList == null || team == null) return;
            if (teamSay.Text == "Loading...") TeamTell("", false);
            TeamRaidUi();
            if (teamOpen == null) TeamPeople(); else TeamCounts();
            teamSide.Children.Clear();
            var gives = J.List(team, "giveaways");
            TeamSection("Giveaways", gives.Where(x => J.Yes(x, "running")).Concat(gives.Where(x => !J.Yes(x, "running")).Take(3)).Select(x =>
            {
                bool run = J.Yes(x, "running"); string id = J.Str(x, "id"), won = TeamPlain(J.Str(x, "winners"));
                return TeamItem(J.Str(x, "prize"), run ? J.Count(J.Num(x, "joined")) + " joined, " + J.Left(J.Num(x, "end")) + " left" : "Won by " + (won == "" ? "nobody" : won),
                    run ? "End" : "Redraw", run ? "Hold to pick the winner" : "Hold to pick again", () => TeamAct(run ? "giveaway-end" : "giveaway-reroll", J.New("id", id), null));
            }), "Nothing running");
            TeamSection("Partners", J.List(team, "partners").Select(x => { string id = J.Str(x, "id"); return TeamItem(J.Str(x, "name"), null, "Remove", "Hold to remove", () => TeamAct("partner-remove", J.New("id", id), null)); }), "None yet");
            TeamSection("Open bugs", J.List(team, "bugs").Take(8).Select(x => TeamLink(x, string.Join(", ", J.Words(x, "tags")))), "None");
            TeamSection("Ideas", J.List(team, "ideas").Take(8).Select(x => TeamLink(x, J.Num(x, "votes") == 1 ? "1 vote" : J.Count(J.Num(x, "votes")) + " votes")), "None");
            TeamSection("Done by the team", J.List(team, "log").Select(x => (UIElement)TeamRow(TeamText(TeamPlain(J.Str(x, "text")) + "  " + J.Ago(J.Num(x, "at")), "Small"))), "Nothing yet");
        }

        void TeamSection(string title, IEnumerable<UIElement> rows, string empty)
        {
            teamSide.Children.Add(TeamText(title, "CardTitle", 24));
            int n = 0;
            foreach (var r in rows) { teamSide.Children.Add(r); n++; }
            if (n == 0) teamSide.Children.Add(TeamText(empty, "Small", 8));
        }

        /// A row with something you can do: the first click asks, holding does it.
        UIElement TeamItem(string title, string small, string action, string hold, Action run)
        {
            var words = new StackPanel();
            words.Children.Add(TeamLine(title, true));
            if (small != null) words.Children.Add(TeamLine(small, false));
            var all = new StackPanel();
            Border h = null;
            var link = TeamButton(action, "Quiet", b =>
            {
                if (h != null) { all.Children.Remove(h); h = null; b.Content = action; return; }
                b.Content = "Cancel";
                h = TeamHold(hold, 900, run);
                h.Margin = new Thickness(0, 8, 0, 2);
                all.Children.Add(h);
            });
            AutomationProperties.SetName(link, action + " " + title);
            all.Children.Add(TwoSides(words, link));
            return TeamRow(all);
        }

        UIElement TeamLink(Dictionary<string, object> t, string side)
        {
            string id = J.Str(t, "id"), g = J.Str(team, "guild");
            var b = new Button { Style = (Style)win.FindResource("Bare"), Content = TwoSides(TeamLine(J.Str(t, "name"), true), TeamText(side, "Small")), ToolTip = "Open in Discord" };
            AutomationProperties.SetName(b, J.Str(t, "name"));
            b.Click += (s, e) => { if (Regex.IsMatch(id, @"^\d{15,22}$") && Regex.IsMatch(g, @"^\d{15,22}$")) OpenLink("https://discord.com/channels/" + g + "/" + id, "Opened it in Discord."); };
            return TeamRow(b);
        }

        // ------------------------------------------------------------ who: members, online, boosts, downloads
        void TeamCounts()
        {
            teamTabs.Children.Clear();
            double online = teamOnline == null ? J.Num(team, "online") : J.List(team, "people").Count(p => teamOnline.ContainsKey(J.Str(p, "id")));
            TeamCount("members", "Members", J.Num(team, "members"));
            TeamCount("online", "Online", online);
            TeamCount("boosts", "Boosts", J.Num(team, "boosts"));
            TeamCount("downloads", "Downloads", J.Num(team, "downloads"));
        }
        void TeamCount(string id, string name, double n)
        {
            var b = TeamButton(name + "  " + J.Count(n), "Quiet", x =>
            {
                teamView = id; teamOpen = null;
                if (teamFind.Text != "") teamFind.Text = ""; // this draws the list again
                else TeamPeople();
                if (id == "online") TeamWhoOnline();
            });
            b.Margin = new Thickness(0, 0, 22, 0); b.FontSize = 14;
            AutomationProperties.SetName(b, name);
            if (id == teamView) b.Tag = "on";
            teamTabs.Children.Add(b);
        }

        void TeamWhoOnline() // asked only when you look at it
        {
            teamWhy = null;
            TeamCall(J.New("op", "online"), d =>
            {
                if (J.Yes(d, "intent")) teamWhy = "Discord keeps this hidden until you allow it for the bot. Open the Discord Developer Portal, pick the bot, go to Bot and turn on Presence Intent. Then click Online again.";
                else if (J.Str(d, "error") != "") teamWhy = J.Str(d, "error");
                else
                {
                    teamOnline = new Dictionary<string, Dictionary<string, object>>();
                    foreach (var o in J.List(d, "online")) teamOnline[J.Str(o, "id")] = o;
                }
                if (teamView == "online" && teamOpen == null) TeamPeople();
            });
        }

        void TeamPeople()
        {
            if (team == null || teamList == null) return;
            TeamCounts();
            teamList.Children.Clear();
            ((UIElement)teamFind.Parent).Visibility = teamView == "downloads" ? Visibility.Collapsed : Visibility.Visible;
            if (teamView == "downloads") { TeamDownloads(); return; }
            string s = teamFind.Text.Trim(), top = null;
            IEnumerable<Dictionary<string, object>> list = J.List(team, "people");
            if (s != "") list = list.Where(p => (J.Str(p, "name") + " " + J.Str(p, "user")).IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0); // searching looks through everyone
            else if (teamView == "members") list = list.Where(p => J.Num(p, "boost") == 0 || J.Yes(p, "owner"));
            else if (teamView == "boosts")
            {
                list = list.Where(p => J.Num(p, "boost") > 0).OrderBy(p => J.Num(p, "boost")).ToList();
                int n = list.Count();
                top = J.Count(J.Num(team, "boosts")) + " boosts from " + n + (n == 1 ? " person" : " people") + ". Discord does not tell how many each of them gives.";
            }
            else if (teamWhy != null || teamOnline == null) { teamList.Children.Add(TeamText(teamWhy ?? "Asking Discord who is online...", "Small", 12)); return; }
            else { list = list.Where(p => teamOnline.ContainsKey(J.Str(p, "id"))); top = "People who are set to invisible are not in this list."; }
            if (top != null) teamList.Children.Add(TeamText(top, "Small", 10));
            var show = list.Take(100).ToList();
            foreach (var p in show) teamList.Children.Add(TeamPerson(p, s != ""));
            if (show.Count == 0) teamList.Children.Add(TeamText(s != "" ? "Nobody with that name" : "Nobody right now", "Small", 12));
        }

        void TeamDownloads()
        {
            teamList.Children.Add(TeamText("GitHub only counts downloads. It never tells who they were.", "Small", 12));
            foreach (var r in J.List(team, "releases"))
            {
                var p = new StackPanel();
                p.Children.Add(TwoSides(TeamLine(J.Str(r, "name"), true), TeamLine(J.Count(J.Num(r, "count")), true)));
                foreach (var f in J.List(r, "files")) p.Children.Add(TwoSides(TeamLine(J.Str(f, "name"), false), TeamLine(J.Count(J.Num(f, "count")), false)));
                p.Children.Add(TeamLine(J.Day(J.Num(r, "at")), false));
                teamList.Children.Add(TeamRow(p));
            }
        }

        string TeamNote(Dictionary<string, object> p, bool searching)
        {
            if (J.Num(p, "muted") > J.NowMs) return "muted, " + J.Left(J.Num(p, "muted")) + " left";
            if (J.Yes(p, "hidden")) return "hidden";
            if (!searching && teamView == "boosts") return "since " + J.Day(J.Num(p, "boost"));
            Dictionary<string, object> o;
            if (!searching && teamView == "online" && teamOnline != null && teamOnline.TryGetValue(J.Str(p, "id"), out o))
            {
                string st = J.Str(o, "status");
                return J.Str(o, "doing") != "" ? J.Str(o, "doing") : st == "dnd" ? "do not disturb" : st == "idle" ? "away" : "online";
            }
            return J.Yes(p, "team") ? "team" : "joined " + J.Ago(J.Num(p, "joined"));
        }

        UIElement TeamPerson(Dictionary<string, object> p, bool searching)
        {
            string id = J.Str(p, "id"), note = TeamNote(p, searching);
            bool muted = J.Num(p, "muted") > J.NowMs;
            var face = new Ellipse { Width = 34, Height = 34, Margin = new Thickness(0, 0, 12, 0) };
            var pic = TeamFace(J.Str(p, "face"));
            if (pic != null) face.Fill = new ImageBrush(pic) { Stretch = Stretch.UniformToFill }; else Themed(face, Shape.FillProperty, "Inset");
            var words = TeamLine("", true);
            words.VerticalAlignment = VerticalAlignment.Center;
            words.Inlines.Add(new Run(J.Str(p, "name")));
            var at = new Run("  @" + J.Str(p, "user")) { FontWeight = FontWeights.Normal, FontSize = 12.5 };
            at.SetResourceReference(TextElement.ForegroundProperty, "Muted");
            words.Inlines.Add(at);
            var l = new DockPanel();
            DockPanel.SetDock(face, Dock.Left);
            l.Children.Add(face); l.Children.Add(words);
            var right = TeamLine(note, false);
            if (muted || J.Yes(p, "hidden")) right.Foreground = Brush("#FF7A7A");
            var head = new Button { Style = (Style)win.FindResource("Bare"), Content = TwoSides(l, right) };
            AutomationProperties.SetName(head, J.Str(p, "name") + ", " + note);
            head.Click += (s, e) => { teamOpen = teamOpen == id ? null : id; TeamPeople(); };
            var all = new StackPanel();
            all.Children.Add(head);
            if (teamOpen == id) all.Children.Add(TeamChoices(p, id, muted));
            return TeamRow(all);
        }

        ImageSource TeamFace(string url)
        {
            ImageSource i;
            if (teamFaces.TryGetValue(url, out i)) return i;
            if (!url.StartsWith("https://cdn.discordapp.com/", StringComparison.Ordinal)) return null; // pictures only come from Discord
            try
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.UriSource = new Uri(url.Replace("size=128", "size=64"));
                b.DecodePixelWidth = 68; b.CacheOption = BitmapCacheOption.OnLoad;
                b.EndInit();
                i = b;
            }
            catch { }
            teamFaces[url] = i;
            return i;
        }

        UIElement TeamChoices(Dictionary<string, object> p, string id, bool muted)
        {
            var box = new StackPanel { Margin = new Thickness(46, 10, 0, 6) };
            if (J.Yes(p, "team")) { box.Children.Add(TeamText("This person is on the team. Change their roles in Discord first.", "Small")); return box; }
            Action close = () => { teamOpen = null; TeamPeople(); };
            if (muted)
            {
                var b = TeamButton("Let them talk again", "Ghost", x => TeamAct("unmute", J.New("user", id), close));
                b.HorizontalAlignment = HorizontalAlignment.Left;
                box.Children.Add(b);
            }
            else
            {
                Slider t;
                var time = TeamTime("Mute for", 3, out t);
                box.Children.Add(TwoSides(time, TeamButton("Mute", "Ghost", x => TeamAct("mute", J.New("user", id, "minutes", Minutes(t)), close))));
            }
            bool hidden = J.Yes(p, "hidden");
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            row.Children.Add(TeamButton(hidden ? "Show the server again" : "Hide all channels", "Ghost", x => TeamAct(hidden ? "show" : "hide", J.New("user", id), close)));
            var ban = TeamHold("Hold to ban", 1300, () => TeamAct("ban", J.New("user", id), close));
            ban.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(ban);
            box.Children.Add(row);
            return box;
        }
    }
}
