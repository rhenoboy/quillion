// Quillion - Team panel: the forms for news, giveaways, partners and TikToks, with the optional AI writing help,
// and --teamtest, which clicks through the whole page with a pretend bot and takes pictures.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;

namespace Pulse
{
    public partial class PulseApp
    {
        // ------------------------------------------------------------ building blocks
        void TeamCloseForm() { if (teamForm == null) return; teamForm.Children.Clear(); teamForm.Tag = null; }

        void TeamFormHead(string title, string text)
        {
            teamForm.Children.Add(TeamText(title, "H2", 20));
            teamForm.Children.Add(TeamText(text, "Small", 2));
        }

        TextBox TeamField(string label, string hint, int max, bool tall)
        {
            teamForm.Children.Add(TeamText(label, "Small", 14));
            var t = new TextBox { Style = (Style)win.FindResource(tall ? "InputArea" : "Input"), MaxLength = max, Margin = new Thickness(0, 5, 0, 0) };
            if (tall) { t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.MinHeight = 92; t.MaxHeight = 260; }
            AutomationProperties.SetName(t, label);
            teamForm.Children.Add(t);
            if (hint != null)
            {
                var h = TeamText(hint, "Small", 4);
                Themed(h, TextBlock.ForegroundProperty, "Muted");
                teamForm.Children.Add(h);
            }
            return t;
        }

        void TeamFormEnd(string button, Action send)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 18, 0, 0) };
            row.Children.Add(TeamButton(button, "Primary", b => send()));
            var c = TeamButton("Cancel", "Ghost", b => TeamCloseForm());
            c.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(c);
            teamForm.Children.Add(row);
        }

        // ------------------------------------------------------------ the forms
        void TeamNews()
        {
            TeamFormHead("Post news", "Goes to the announcements channel, without a ping.");
            var t = TeamField("Title", null, 200, false);
            var m = TeamField("Message", null, 3500, true);
            TeamWriter("news", t, m);
            teamForm.Children.Add(TeamText("This is how it looks", "Small", 16));
            var look = TeamText("", "Small");
            look.FontSize = 13; look.LineHeight = 19;
            Themed(look, TextBlock.ForegroundProperty, "Text");
            var b = new Border { Child = look, BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 6, 0, 0) };
            Themed(b, Border.BorderBrushProperty, "Accent"); Themed(b, Border.BackgroundProperty, "Inset");
            teamForm.Children.Add(b);
            Action up = () =>
            {
                look.Inlines.Clear();
                look.Inlines.Add(new Run((t.Text.Trim() == "" ? "Title" : t.Text.Trim()) + "\n") { FontWeight = FontWeights.Bold });
                TeamMarkdown(look, m.Text.Trim() == "" ? "Your message" : m.Text.Trim());
            };
            t.TextChanged += (s, e) => up(); m.TextChanged += (s, e) => up();
            up();
            TeamFormEnd("Post it", () => TeamAct("announce", J.New("title", t.Text, "text", m.Text), TeamCloseForm));
            t.Focus();
        }

        void TeamGiveaway()
        {
            TeamFormHead("Start a giveaway", "People with the Giveaway pings role get a ping.");
            var p = TeamField("Prize", null, 100, false);
            Slider d;
            var time = TeamTime("How long?", 6, out d);
            time.Margin = new Thickness(0, 16, 0, 0);
            teamForm.Children.Add(time);
            int n = 1;
            var num = TeamText("1", "H2");
            num.Margin = new Thickness(14, 0, 14, 0); num.VerticalAlignment = VerticalAlignment.Center;
            Func<string, int, string, Button> step = (x, by, name) =>
            {
                var b = TeamButton(x, "Ghost", z => { n = Math.Max(1, Math.Min(20, n + by)); num.Text = n.ToString(Inv); });
                AutomationProperties.SetName(b, name);
                return b;
            };
            teamForm.Children.Add(TeamText("Winners", "Small", 14));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
            row.Children.Add(step("\u2212", -1, "One winner less")); row.Children.Add(num); row.Children.Add(step("+", 1, "One winner more"));
            teamForm.Children.Add(row);
            var info = TeamField("Extra info (not needed)", null, 800, true);
            TeamWriter("giveaway", null, info);
            var w = TeamField("Together with", "Only when you do this with a partner", 80, false);
            TeamFormEnd("Start", () => TeamAct("giveaway", J.New("prize", p.Text, "time", Minutes(d) + "m", "winners", n.ToString(Inv), "text", info.Text, "with", w.Text), TeamCloseForm));
            p.Focus();
        }

        void TeamPartner()
        {
            TeamFormHead("Add a partner", "Makes a post in the partners channel.");
            var n = TeamField("Name of the server", null, 80, false);
            var l = TeamField("Invite link", "Use one that never expires", 200, false);
            var t = TeamField("What is it?", null, 600, true);
            TeamWriter("partner", null, t);
            var c = TeamField("Contact", "Their Discord name. They get the Partner role.", 40, false);
            TeamFormEnd("Add partner", () => TeamAct("partner", J.New("name", n.Text, "invite", l.Text, "text", t.Text, "contact", c.Text), TeamCloseForm));
            n.Focus();
        }

        void TeamTikTok()
        {
            TeamFormHead("Share a TikTok", "New videos of our own account are posted by themselves.");
            var u = TeamField("Link to the video", "In TikTok: Share, then Copy link", 300, false);
            var t = TeamField("Message (empty = text of the video)", null, 300, true);
            TeamWriter("tiktok", null, t);
            TeamFormEnd("Share", () => TeamAct("tiktok", J.New("url", u.Text, "text", t.Text), TeamCloseForm));
            u.Focus();
        }

        // ------------------------------------------------------------ improve with AI
        /// Optional: the AI of the bot writes it better. It only fills in the text, you read it and post it yourself.
        void TeamWriter(string kind, TextBox title, TextBox text)
        {
            string style = "normal";
            string[] mine = null;
            var say = TeamText("", "Small", 6);
            Action<string, bool> tell = (x, warn) => { say.Text = x; if (warn) say.Foreground = Brush("#F5A524"); else Themed(say, TextBlock.ForegroundProperty, "SubText"); };

            var picks = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var x in new[] { new[] { "normal", "Normal" }, new[] { "hype", "Excited" }, new[] { "short", "Short" } })
            {
                string id = x[0];
                var b = TeamButton(x[1], "Quiet", z => { style = id; foreach (var o in picks.Children.OfType<Button>()) o.Tag = null; z.Tag = "on"; });
                b.Margin = new Thickness(0, 0, 16, 0);
                if (id == style) b.Tag = "on";
                picks.Children.Add(b);
            }
            var emoji = new CheckBox { Style = (Style)win.FindResource("Check"), IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(emoji, "Emojis");
            var word = TeamText("Emojis", "Small");
            word.Margin = new Thickness(8, 0, 0, 0); word.VerticalAlignment = VerticalAlignment.Center; word.Cursor = System.Windows.Input.Cursors.Hand;
            word.MouseLeftButtonUp += (s, e) => emoji.IsChecked = emoji.IsChecked != true;
            picks.Children.Add(emoji); picks.Children.Add(word);

            Button back = null;
            back = TeamButton("Put mine back", "Quiet", b =>
            {
                if (mine == null) return;
                if (title != null) title.Text = mine[0];
                text.Text = mine[1];
                mine = null;
                back.Visibility = Visibility.Collapsed;
                tell("Your own text is back.", false);
            });
            back.Visibility = Visibility.Collapsed; back.HorizontalAlignment = HorizontalAlignment.Left;

            var go = TeamButton("Improve with AI", "Ghost", b =>
            {
                if (teamBusy) return;
                var old = new[] { title == null ? "" : title.Text, text.Text };
                Action<bool> work = on => { teamBusy = on; b.IsEnabled = !on; text.IsReadOnly = on; if (title != null) title.IsReadOnly = on; };
                work(true);
                tell("Writing. This takes a few seconds.", false);
                TeamCall(J.New("op", "write", "v", J.New("kind", kind, "style", style, "emoji", emoji.IsChecked == true, "title", old[0], "text", old[1])), d =>
                {
                    work(false);
                    string better = J.Str(d, "text");
                    if (better == "") { tell(J.Str(d, "error") == "" ? "The AI did not answer. Try it again." : J.Str(d, "error"), true); return; }
                    if (mine == null) mine = old;
                    if (title != null) title.Text = J.Str(d, "title");
                    text.Text = better;
                    back.Visibility = Visibility.Visible;
                    var added = J.Words(J.Obj(d, "check"), "added"); var lost = J.Words(J.Obj(d, "check"), "lost");
                    if (added.Count + lost.Count == 0) tell("Done. Read it before you post.", false);
                    else tell("Check this first." + (added.Count > 0 ? " New, not in your text: " + string.Join(", ", added) + "." : "") + (lost.Count > 0 ? " Left out: " + string.Join(", ", lost) + "." : ""), true);
                });
            });
            go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 10, 0, 0);
            teamForm.Children.Add(go); teamForm.Children.Add(picks); teamForm.Children.Add(say); teamForm.Children.Add(back);
        }

        /// **bold**, lists and headings like Discord shows them.
        static void TeamMarkdown(TextBlock t, string text)
        {
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                var li = Regex.Match(raw, @"^\s*[-*] (.*)"); var h = Regex.Match(raw, @"^#{1,3} (.*)");
                string x = li.Success ? li.Groups[1].Value : h.Success ? h.Groups[1].Value : raw;
                if (li.Success) t.Inlines.Add(new Run("  \u2022  "));
                var parts = Regex.Split(x, @"\*\*(.+?)\*\*");
                for (int i = 0; i < parts.Length; i++)
                    if (parts[i] != "") t.Inlines.Add(new Run(parts[i]) { FontWeight = i % 2 == 1 || h.Success ? FontWeights.Bold : FontWeights.Normal });
                t.Inlines.Add(new LineBreak());
            }
        }

        // ------------------------------------------------------------ --teamtest <folder> <code>, with a pretend bot in QUILLION_PANEL
        void TeamTest(string dir, string code)
        {
            if (code.StartsWith("tickets:")) { TeamTicketsTest(dir, code.Substring(8)); return; } // only the tickets, see TeamTickets.cs
            shotDir = dir;
            var rep = new StringBuilder();
            var root = E<StackPanel>("TeamRoot");
            Action<string, bool> ok = (n, c) => rep.AppendLine((c ? "ok   " : "FAIL ") + n);
            Action<double> wait = sec => { var sw = Stopwatch.StartNew(); while (sw.Elapsed.TotalSeconds < sec || busy > 0 && sw.Elapsed.TotalSeconds < 30) { DoEvents(); System.Threading.Thread.Sleep(15); } };
            Action<string> ram = n => { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); using (var me = Process.GetCurrentProcess()) rep.AppendLine("RAM  " + n + ": " + Bytes(me.PrivateMemorySize64)); };
            Func<string, Button> find = n => Below(root).OfType<Button>().FirstOrDefault(b => b.IsVisible && (b.Content as string == n || AutomationProperties.GetName(b) == n || AutomationProperties.GetName(b).StartsWith(n + ", ", StringComparison.Ordinal)));
            Action<string> click = n => { var b = find(n); if (b == null) { ok("button '" + n + "' is there", false); return; } b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); wait(0.5); root.UpdateLayout(); };
            Func<string, bool> says = x => Below(root).OfType<TextBlock>().Any(t => t.IsVisible && new TextRange(t.ContentStart, t.ContentEnd).Text.Contains(x));
            Action<string> go = p => { E<RadioButton>("Nav" + p).IsChecked = true; wait(0.6); };
            try
            {
                win.WindowStartupLocation = WindowStartupLocation.Manual;
                win.Left = -30000; win.Top = -30000; win.ShowActivated = false; win.ShowInTaskbar = false;
                win.Width = 1260; win.Height = 900;
                win.Show();
                started = true;
                Initialize();
                wait(2);
                go("Support"); ok("no Team tab before signing in", TeamSignedIn || !tabButtons.ContainsKey("Team"));
                ram("before");
                go("Team"); Shot("team_signin");
                var box = Below(root).OfType<TextBox>().First();
                box.Text = "wrong.code"; click("Sign in"); wait(1);
                ok("a wrong code is refused", teamPass == null && says("wrong or too old")); Shot("team_wrong");
                box.Text = " " + code + "\n"; click("Sign in"); wait(2.5);
                ok("signed in", teamPass != null && team != null); Shot("team_home"); ram("page open");
                ok("names stay text", says("<b>Test</b>"));
                click("Boosts"); ok("boosts", says("28 boosts from 2 people")); Shot("team_boosts");
                click("Downloads"); wait(1); ok("downloads", says("Quillion 2.7.0")); ok("who clicked Download", says("Luna") && says("#downloads") && says("2 clicks")); Shot("team_downloads");
                click("Online"); wait(1.5); ok("online", says("Playing Fortnite") && teamList.Children.Count == 3); Shot("team_online");
                click("Members");
                teamFind.Text = "luna"; wait(0.3); ok("search", teamList.Children.Count == 1); teamFind.Text = ""; wait(0.2);
                click("Bob <b>Test</b>"); Shot("team_person");
                click("Mute"); wait(1.5); ok("mute", teamSay.Text.Contains("is muted until")); Shot("team_muted");
                click("News");
                var f = Below(teamForm).OfType<TextBox>().ToList();
                f[0].Text = "overlays"; f[1].Text = "separate overlays, 2 of them"; wait(0.2); Shot("team_news");
                click("Improve with AI"); wait(1.5); ok("AI text is in", f[1].Text.Contains("**FPS**") && says("Check this first")); Shot("team_ai");
                E<ScrollViewer>("PageTeam").ScrollToVerticalOffset(340); wait(0.4); Shot("team_ai2");
                click("Put mine back"); ok("my text is back", f[1].Text == "separate overlays, 2 of them" && f[0].Text == "overlays");
                E<ScrollViewer>("PageTeam").ScrollToTop();
                click("Giveaway"); click("One winner more"); ok("winners", says("2")); Shot("team_giveaway");
                click("Partner"); click("TikTok"); click("TikTok"); ok("a second click closes the form", teamForm.Children.Count == 0);
                teamRaid.IsChecked = true; teamRaid.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); wait(0.4);
                ok("raid mode asks first", teamRaid.IsChecked == false && !J.Yes(team, "raid") && says("notice nothing"));
                click("Remove Example Craft"); Shot("team_raid");
                go("Dashboard"); ok("nothing stays after leaving", root.Children.Count == 0 && team == null && teamTimer == null && teamFaces.Count == 0); ram("after leaving");
                go("Support"); ok("Team tab after signing in", tabButtons.ContainsKey("Team")); Shot("team_support");
                go("Team"); wait(1.5); ok("still signed in", team != null);
                click("Sign out"); ok("signed out", teamPass == null && team == null); Shot("team_out");
                var mineLook = new[] { "layout", "look", "accent" }.Select(k => new[] { k, Settings.Get(k) }).ToArray(); // memory only, and put back after
                foreach (var vr in new[] { new[] { "Top", "Pop", "Ocean" }, new[] { "Compact", "Terminal", "Toxic" } })
                {
                    Settings.SetMem("layout", vr[0]); Settings.SetMem("look", vr[1]); Settings.SetMem("accent", vr[2]); ApplyLayout(); ThemeChanged();
                    go("Support"); go("Team"); Shot("team_look_" + vr[1]);
                }
                foreach (var k in mineLook) Settings.SetMem(k[0], k[1]);
            }
            catch (Exception ex) { rep.AppendLine("FAIL " + ex); }
            ok("no errors in the window", uiErrors == 0);
            foreach (var e in uiErrorList) rep.AppendLine(e);
            File.WriteAllText(System.IO.Path.Combine(dir, "team.txt"), rep.ToString());
            win.Close();
        }

        static IEnumerable<DependencyObject> Below(DependencyObject o)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            {
                var c = VisualTreeHelper.GetChild(o, i);
                yield return c;
                foreach (var d in Below(c)) yield return d;
            }
        }
    }
}
