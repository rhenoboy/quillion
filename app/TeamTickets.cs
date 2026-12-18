// Quillion - Team panel: the open tickets of our Discord server. Read them, answer, close them, and handle plugin
// reviews (Approve & publish, Not really useful, Not approved, a strike). The same as the Tickets page of the
// admin panel on the website: both ask the bot (op "ticket", and the acts ticket-* and plugin-*).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Pulse
{
    public partial class PulseApp
    {
        StackPanel teamTickets; string teamTk; Dictionary<string, object> teamTkData;
        readonly Dictionary<string, string> teamDrafts = new Dictionary<string, string>(); TextBox teamAnswerBox; double teamTkLast; // what you typed stays when the page refreshes
        static readonly Dictionary<string, string> TkStage = new Dictionary<string, string>
        {
            { "upload", "Waiting for the files" }, { "ai", "The AI is checking" }, { "fix", "Not allowed by the AI" }, { "team", "Waiting for the team" },
            { "approved", "Approved and public" }, { "meh", "Not really useful" }, { "rejected", "Not approved" },
        };

        Dictionary<string, object> TeamPerson(string id) { return J.List(team, "people").FirstOrDefault(p => J.Str(p, "id") == id); }

        /// The card: the list of open tickets, and the one you opened underneath.
        void TeamTicketsDraw()
        {
            if (teamTickets == null || team == null) return;
            int caret = teamAnswerBox != null && teamAnswerBox.IsKeyboardFocused ? teamAnswerBox.CaretIndex : -1; teamAnswerBox = null;
            teamTickets.Children.Clear();
            var list = J.List(team, "tickets");
            teamTickets.Children.Add(TwoSides(TeamText("Tickets", "CardTitle"), TeamText(list.Count == 0 ? "" : list.Count + " open", "Small")));
            if (list.Count == 0) { teamTickets.Children.Add(TeamText("No open tickets. Nice!", "Small", 8)); teamTk = null; teamTkData = null; return; }
            if (teamTk != null && !list.Any(t => J.Str(t, "id") == teamTk)) { teamTk = null; teamTkData = null; }
            foreach (var t in list)
            {
                string id = J.Str(t, "id"); var p = TeamPerson(J.Str(t, "owner"));
                var b = new Button { Style = (Style)win.FindResource("Bare"), Content = TwoSides(TeamLine(J.Str(t, "emoji") + " " + J.Str(t, "kind") + (id == teamTk ? "  (open)" : ""), true), TeamText((p == null ? "Someone who left" : J.Str(p, "name")) + " · " + J.Ago(J.Num(t, "last")), "Small")) };
                AutomationProperties.SetName(b, J.Str(t, "kind") + " ticket of " + (p == null ? "someone" : J.Str(p, "name")));
                b.Click += (s, e) => TeamTicketOpen(id);
                teamTickets.Children.Add(TeamRow(b));
            }
            if (teamTk != null) teamTickets.Children.Add(TeamTicketView());
            if (caret >= 0 && teamAnswerBox != null) { teamAnswerBox.Focus(); teamAnswerBox.CaretIndex = Math.Min(caret, teamAnswerBox.Text.Length); }
            // someone wrote in the open ticket: get the new messages
            var cur = list.FirstOrDefault(t => J.Str(t, "id") == teamTk);
            if (cur != null && teamTkData != null && J.Num(cur, "last") > teamTkLast) { teamTkLast = J.Num(cur, "last"); TeamTicketLoad(teamTk); }
        }

        void TeamTicketOpen(string id)
        {
            if (teamTk == id) { teamTk = null; teamTkData = null; TeamTicketsDraw(); return; } // a second click closes it
            teamTk = id; teamTkData = null; TeamTicketsDraw(); TeamTicketLoad(id);
        }

        void TeamTicketLoad(string id)
        {
            TeamCall(J.New("op", "ticket", "id", id), d =>
            {
                if (teamTk != id) return;
                var t = J.Obj(d, "ticket");
                if (t == null) { if (teamTkData != null) return; TeamTell(J.Str(d, "error"), true); teamTk = null; }
                else { var cur = J.List(team, "tickets").FirstOrDefault(x => J.Str(x, "id") == id); if (cur != null) teamTkLast = Math.Max(teamTkLast, J.Num(cur, "last")); }
                teamTkData = t; TeamTicketsDraw();
            });
        }

        void TeamTicketAct(string act, Dictionary<string, object> v)
        {
            string id = teamTk; v["id"] = id;
            TeamAct(act, v, () => { if (act == "ticket-reply") teamDrafts.Remove(id); if (act == "ticket-close") { teamTk = null; teamTkData = null; } else if (teamTk == id) { teamTk = null; TeamTicketOpen(id); } });
        }

        UIElement TeamTicketView()
        {
            var box = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            if (teamTkData == null) { box.Children.Add(TeamText("Opening the ticket...", "Small")); return box; }
            var t = teamTkData; var owner = TeamPerson(J.Str(t, "owner")); string who = owner == null ? "someone who left" : J.Str(owner, "name");
            var r = J.Obj(t, "review");
            box.Children.Add(TeamText("#" + J.Str(t, "name") + (r == null ? "" : "  ·  " + J.Str(r, "name") + ": " + (TkStage.ContainsKey(J.Str(r, "stage")) ? TkStage[J.Str(r, "stage")] : J.Str(r, "stage"))), "CardTitle"));

            // the plugin buttons, when it is a plugin review that waits for the team
            if (r != null)
            {
                string stage = J.Str(r, "stage"); var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
                if (stage == "team")
                {
                    var why = new TextBox { Style = (Style)win.FindResource("Input"), MaxLength = 500, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) }; AutomationProperties.SetName(why, "Why is it not approved?");
                    row.Children.Add(TeamButton("Approve & publish", "Primary", b => TeamTicketAct("plugin-ok", J.New())));
                    row.Children.Add(TeamButton("Not really useful", "Ghost", b => TeamTicketAct("plugin-meh", J.New())));
                    row.Children.Add(TeamButton("Not approved", "Ghost", b =>
                    {
                        if (why.Visibility != Visibility.Visible) { why.Visibility = Visibility.Visible; why.Focus(); b.Content = "Send: not approved"; return; }
                        if (why.Text.Trim() == "") { TeamTell("Write why it is not approved: the maker sees it.", true); return; }
                        TeamTicketAct("plugin-no", J.New("reason", why.Text.Trim()));
                    }));
                    foreach (UIElement x in row.Children) ((FrameworkElement)x).Margin = new Thickness(0, 0, 8, 8);
                    box.Children.Add(row); box.Children.Add(why);
                }
                if (stage == "fix" || stage == "rejected") { var h = TeamHold("Hold: give a strike", 900, () => TeamTicketAct("plugin-strike", J.New())); h.Margin = new Thickness(0, 10, 0, 0); box.Children.Add(h); }
            }

            // the talk
            foreach (var m in J.List(t, "messages"))
            {
                var one = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
                var name = TeamText(J.Str(m, "name") + "   " + J.Ago(J.Num(m, "at")), "Small"); if (J.Yes(m, "bot")) Themed(name, TextBlock.ForegroundProperty, "AccentText");
                one.Children.Add(name);
                string text = TeamPlain(J.Str(m, "text")).Replace("**", "");
                if (text != "") { var tx = TeamText(text, "Small", 2); tx.FontSize = 14; Themed(tx, TextBlock.ForegroundProperty, "Text"); one.Children.Add(tx); }
                foreach (var f in J.List(m, "files"))
                {
                    string url = J.Str(f, "url"), fname = J.Str(f, "name");
                    var fb = TeamButton(fname + " · " + Math.Max(1, (int)Math.Ceiling(J.Num(f, "size") / 1024)) + " KB", "Quiet", b => { if (Regex.IsMatch(url, @"^https://(cdn|media)\.discordapp\.(com|net)/")) OpenLink(url, "Opened " + fname + "."); });
                    fb.HorizontalAlignment = HorizontalAlignment.Left; fb.Margin = new Thickness(0, 6, 0, 0); one.Children.Add(fb);
                }
                box.Children.Add(one);
            }

            // answer, open in Discord, close
            var answer = new TextBox { Style = (Style)win.FindResource("Input"), MaxLength = 1800, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 72, Margin = new Thickness(0, 14, 0, 0) };
            AutomationProperties.SetName(answer, "Answer " + who); string tkId = J.Str(t, "id"), draft;
            if (teamDrafts.TryGetValue(tkId, out draft)) answer.Text = draft; answer.TextChanged += (s, e) => teamDrafts[tkId] = answer.Text; teamAnswerBox = answer;
            box.Children.Add(TeamText("Your answer (" + who + " sees your name)", "Small", 14)); box.Children.Add(answer);
            var acts = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            var send = TeamButton("Send answer", "Primary", b => { if (answer.Text.Trim() == "") { TeamTell("Write an answer first.", true); return; } TeamTicketAct("ticket-reply", J.New("text", answer.Text.Trim())); });
            string g = J.Str(team, "guild"), cid = J.Str(t, "id");
            var open = TeamButton("Open in Discord", "Quiet", b => { if (Regex.IsMatch(g, @"^\d{15,22}$") && Regex.IsMatch(cid, @"^\d{15,22}$")) OpenLink("https://discord.com/channels/" + g + "/" + cid, "Opened the ticket in Discord."); });
            send.Margin = open.Margin = new Thickness(0, 0, 8, 8); acts.Children.Add(send); acts.Children.Add(open); box.Children.Add(acts);
            var close = TeamHold("Hold: close ticket", 900, () => TeamTicketAct("ticket-close", J.New())); close.Margin = new Thickness(0, 4, 0, 0); box.Children.Add(close);
            return box;
        }

        // ------------------------------------------------------------ --teamtest <folder> tickets:<code>, with a pretend bot in QUILLION_PANEL
        void TeamTicketsTest(string dir, string code)
        {
            shotDir = dir; var rep = new System.Text.StringBuilder(); var root = E<StackPanel>("TeamRoot");
            Action<string, bool> ok = (n, c) => rep.AppendLine((c ? "ok   " : "FAIL ") + n);
            Action<double> wait = sec => { var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.Elapsed.TotalSeconds < sec || busy > 0 && sw.Elapsed.TotalSeconds < 30) { DoEvents(); System.Threading.Thread.Sleep(15); } };
            Func<string, Button> find = n => Below(root).OfType<Button>().FirstOrDefault(b => b.IsVisible && (b.Content as string == n || AutomationProperties.GetName(b) == n));
            Action<string> click = n => { var b = find(n); if (b == null) { ok("button '" + n + "' is there", false); return; } b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); wait(0.8); root.UpdateLayout(); };
            Func<string, bool> says = x => Below(root).OfType<TextBlock>().Any(t => t.IsVisible && new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text.Contains(x));
            try
            {
                win.WindowStartupLocation = WindowStartupLocation.Manual; win.Left = -30000; win.Top = -30000; win.ShowActivated = false; win.ShowInTaskbar = false; win.Width = 1260; win.Height = 900;
                win.Show(); started = true; Initialize(); wait(2);
                E<RadioButton>("NavTeam").IsChecked = true; wait(0.6);
                Below(root).OfType<TextBox>().First().Text = code; click("Sign in"); wait(2.5);
                ok("signed in", teamPass != null && team != null);
                ok("the Tickets card lists the open tickets", says("Tickets") && says("2 open") && find("Plugin ticket of keano") != null); Shot("team_tickets");
                click("Plugin ticket of keano"); wait(1.5);
                ok("a ticket opens: its talk and its file", says("Is it good like this?") && find("Better_ping-source.txt · 4 KB") != null);
                ok("a plugin waiting for the team has its buttons", find("Approve & publish") != null && find("Not really useful") != null && find("Not approved") != null); Shot("team_ticket");
                var answer = Below(root).OfType<TextBox>().First(b => b.IsVisible && AutomationProperties.GetName(b) == "Answer keano"); answer.Text = "Looks good!"; TeamRefresh(); wait(1.5);
                var again = Below(root).OfType<TextBox>().First(b => b.IsVisible && AutomationProperties.GetName(b) == "Answer keano"); ok("a refresh keeps the answer you are typing", again != answer && again.Text == "Looks good!"); click("Send answer"); wait(1.5);
                ok("the answer is sent", System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "acts.txt")).Contains("ticket-reply 111111111111111111 Looks good!")); ok("and the box is empty after sending", Below(root).OfType<TextBox>().First(b => b.IsVisible && AutomationProperties.GetName(b) == "Answer keano").Text == "");
                click("Approve & publish"); wait(1.5);
                ok("approve & publish is sent", System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "acts.txt")).Contains("plugin-ok 111111111111111111"));
                click("Not approved"); click("Send: not approved"); ok("not approved asks why first", teamSay.Text.Contains("Write why"));
            }
            catch (Exception ex) { ok(ex.GetType().Name + ": " + ex.Message, false); }
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "team.txt"), rep.ToString());
            try { TeamLeave(); } catch { }
            win.Close();
        }
    }
}
