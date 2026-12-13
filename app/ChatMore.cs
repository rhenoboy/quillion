// Quillion - Chat: signing in, adding a friend, someone's profile and your chat settings.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Pulse
{
    public partial class PulseApp
    {
        // ------------------------------------------------------------ signing in
        void ChatSignInPage(string why)
        {
            var root = E<Grid>("PageChat"); root.Children.Clear(); root.ColumnDefinitions.Clear();
            var p = new StackPanel(); root.Children.Add(new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            p.Children.Add(TeamText("Chat", "H1"));
            p.Children.Add(TeamText("Friends and private messages, also on top of your game. This is a closed test: only our Discord team can sign in for now.", "Sub", 4));
            var steps = TeamText("1.  In Discord, open #admin-panel and click Open panel\n2.  Click Chat test and copy the code\n3.  Paste it here. The code works once, for 3 minutes", "Small", 22); steps.LineHeight = 24; steps.FontSize = 13.5; p.Children.Add(steps);
            var box = new TextBox { Style = (Style)win.FindResource("Input"), MaxLength = 900, Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 0) }; AutomationProperties.SetName(box, "Code from Discord"); p.Children.Add(box);
            var say = TeamText(why ?? "", "Small", 10); say.Foreground = Brush("#F5A524"); Button go = null;
            Action run = () =>
            {
                string code = Regex.Replace(box.Text, @"[\s`]", ""); if (!go.IsEnabled) return; if (code == "") { say.Text = "Paste the code first."; return; }
                go.IsEnabled = false; say.Text = "Signing in..."; SetBusy(1);
                Task.Run(() => { string no; string pass = ChatLine.SignIn(code, out no); return new[] { pass, no }; }).ContinueWith(t => win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    SetBusy(-1); go.IsEnabled = true; string pass = t.IsFaulted ? null : t.Result[0];
                    if (pass == null) { say.Text = t.IsFaulted ? "That did not work. Try it again." : t.Result[1]; return; }
                    chatPass = pass;
                    if (!selfTest) try { Settings.Set("chatPass", TeamApi.Lock(pass)); } catch { Log("Windows could not save the sign-in, so you need a new code next time.", "warn"); }
                    Log("Signed in to the chat.", "ok"); ChatConnect(); ChatNav(); if (curPage == "Chat") ShowChat();
                })));
            };
            go = TeamButton("Sign in", "Primary", b => run()); go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 12, 0, 0);
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) run(); };
            p.Children.Add(go); p.Children.Add(say);
            var know = TeamText("Good to know\n- Your friends see your profile card: name, picture, status, bio and the games you filled in.\n- Messages are stored on our server so you can read them back. They are encrypted on the way, but not end-to-end.\n- You can delete messages, or your whole account, at any time.\n- You must be at least 13. Never share passwords or codes, also not with us.", "Small", 26); know.LineHeight = 21; know.MaxWidth = 620; know.HorizontalAlignment = HorizontalAlignment.Left; p.Children.Add(know);
        }

        // ------------------------------------------------------------ adding a friend
        void ChatAddPage(StackPanel p)
        {
            p.Children.Add(TeamText(chatFriends.Count == 0 && chatSide == "" ? "Add your first friend" : "Add a friend", "H2"));
            p.Children.Add(TeamText("Type their username, or the code they gave you.", "Small", 4));
            var who = new TextBox { Style = (Style)win.FindResource("Input"), MaxLength = 80, Width = 260 }; AutomationProperties.SetName(who, "Username or code");
            chatNote = TeamText("", "Small", 8);
            Action ask = () =>
            {
                string t = who.Text.Trim(); if (t == "" || chat == null) return;
                chat.Ask("add", J.New("who", t), d => { string e = J.Str(d, "error"); ChatSay(e != "" ? e : J.Str(d, "text"), e != ""); if (e == "") who.Text = ""; });
            };
            who.KeyDown += (s, e) => { if (e.Key == Key.Enter) ask(); };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) }; row.Children.Add(who); var b = TeamButton("Ask", "Primary", x => ask()); b.Margin = new Thickness(10, 0, 0, 0); row.Children.Add(b); p.Children.Add(row); p.Children.Add(chatNote);
            if (chatMe == null) return;
            p.Children.Add(TeamText("Or let them add you", "CardTitle", 30));
            p.Children.Add(TeamText("Your username is " + J.Str(chatMe, "username") + ". Or send them this code:", "Small", 4));
            var code = TeamText(J.Str(chatMe, "invite"), "H2", 0); code.VerticalAlignment = VerticalAlignment.Center;
            var r2 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) }; r2.Children.Add(code);
            var copy = TeamButton("Copy", "Ghost", x => CopyText(x, code.Text)); copy.Margin = new Thickness(16, 0, 0, 0); r2.Children.Add(copy);
            var fresh = TeamButton("New code", "Quiet", x => chat.Ask("invite", null, d => { if (J.Yes(d, "ok")) { chatMe["invite"] = J.Str(d, "invite"); code.Text = J.Str(d, "invite"); } else ChatSay(J.Str(d, "error"), true); })); fresh.Margin = new Thickness(16, 0, 0, 0); fresh.VerticalAlignment = VerticalAlignment.Center; fresh.ToolTip = "The old code stops working"; r2.Children.Add(fresh);
            p.Children.Add(r2);

            p.Children.Add(TeamText("Your own code", "CardTitle", 30));
            p.Children.Add(TeamText("Easy to remember, like your name. For people who wear the QLN server tag in Discord. It rests while you don't wear the tag.", "Small", 4));
            var own = new TextBox { Style = (Style)win.FindResource("Input"), MaxLength = 20, Width = 200, Text = J.Str(chatMe, "own") }; AutomationProperties.SetName(own, "Your own code");
            var r3 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) }; r3.Children.Add(own);
            var ownSay = TeamText("", "Small", 6);
            var keep = TeamButton("Save", "Ghost", x => chat.Ask("own", J.New("code", own.Text), d =>
            {
                bool ok = J.Yes(d, "ok"); if (ok) { chatMe["own"] = J.Str(d, "own"); own.Text = J.Str(d, "own"); }
                ownSay.Text = !ok ? J.Str(d, "error") : own.Text == "" ? "Your own code is gone." : "Saved. Friends can add you with " + own.Text + "."; if (ok) Themed(ownSay, TextBlock.ForegroundProperty, "AccentText"); else ownSay.Foreground = Brush("#F5A524");
            })); keep.Margin = new Thickness(10, 0, 0, 0); r3.Children.Add(keep);
            var copyOwn = TeamButton("Copy", "Quiet", x => { if (own.Text.Trim() != "") CopyText(x, own.Text.Trim()); }); copyOwn.Margin = new Thickness(14, 0, 0, 0); copyOwn.VerticalAlignment = VerticalAlignment.Center; r3.Children.Add(copyOwn);
            p.Children.Add(r3); p.Children.Add(ownSay);
            who.Focus();
        }

        // ------------------------------------------------------------ someone's profile
        void ChatWhoPage(StackPanel p, Dictionary<string, object> f)
        {
            string id = J.Str(f, "id");
            var card = new Border { Width = PfWidth, HorizontalAlignment = HorizontalAlignment.Left };
            PfPaint(card, J.Str(f, "name"), J.Str(f, "status"), J.Str(f, "bio"), J.Str(f, "plays"), J.Str(f, "color"), J.Str(f, "banner"), ChatFace(f), null, null, PfStyle.Parse(J.Str(f, "look")), Motion);
            p.Children.Add(card);
            p.Children.Add(TeamText("@" + J.Str(f, "username") + "   " + ChatStateWord(f), "Small", 12));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            row.Children.Add(TeamButton("Message", "Primary", b => ChatOpen(id)));
            var report = TeamButton("Report", "Ghost", b => ChatDo("report", J.New("id", id, "reason", "profile"))); report.Margin = new Thickness(10, 0, 0, 0); row.Children.Add(report);
            p.Children.Add(row);
            chatNote = TeamText("", "Small", 8); p.Children.Add(chatNote);
            var r2 = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            r2.Children.Add(TeamHold("Hold to remove friend", 900, () => ChatDo("remove", J.New("id", id))));
            var block = TeamHold("Hold to block", 900, () => ChatDo("block", J.New("id", id))); block.Margin = new Thickness(10, 0, 0, 0); r2.Children.Add(block);
            p.Children.Add(r2);
        }

        // ------------------------------------------------------------ your chat settings
        void ChatMePage(StackPanel p)
        {
            if (chatMe == null) { p.Children.Add(TeamText("Connecting...", "Small")); return; }
            p.Children.Add(TeamText("You in the chat", "H2"));
            p.Children.Add(TeamText("Your friends see the card from your Profile page. Change it there.", "Small", 4));
            chatNote = TeamText("", "Small", 8);

            p.Children.Add(TeamText("Status", "CardTitle", 20));
            var states = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var x in new[] { new[] { "online", "Online" }, new[] { "away", "Away" }, new[] { "busy", "Do not disturb" }, new[] { "invisible", "Invisible" } })
            {
                string st = x[0]; var b = TeamButton(x[1], ChatStateWanted == st ? "On" : "Ghost", z => { Settings.Set("chatState", st); chatMe["state"] = st; ChatPresence(true); ChatRight(); ChatDrawList(); });
                b.Margin = new Thickness(0, 0, 8, 8); states.Children.Add(b);
            }
            p.Children.Add(states);
            var say = TeamText(ChatStateWanted == "busy" ? "You get your messages, but nothing pops up." : ChatStateWanted == "invisible" ? "You look offline for everyone. You can still chat." : "", "Small"); p.Children.Add(say);

            p.Children.Add(ChatSwitch("Show which game I play", "Your friends see it under your name, for example Playing Fortnite.", "chatGame", false, on => ChatPresence(true)));
            p.Children.Add(ChatSwitch("Show new messages on my screen", "A small message for 5 seconds, also over a game. It never takes your mouse or keyboard.", "chatToast", true, null));

            p.Children.Add(TeamText("Chat over your game", "CardTitle", 22));
            p.Children.Add(TeamText("Press this in any game: a small chat opens, Enter sends, and you are back in your game. It works in borderless and windowed games.", "Small", 2));
            var key = new TextBox { Style = (Style)win.FindResource("Input"), IsReadOnly = true, Width = 190, HorizontalAlignment = HorizontalAlignment.Left, Text = ChatKeyName, Margin = new Thickness(0, 8, 0, 0), ToolTip = "Click here and press the keys you want" }; AutomationProperties.SetName(key, "Keys for the chat over your game");
            var keySay = TeamText("Click the box and press other keys to change it.", "Small", 5);
            key.PreviewKeyDown += (s, e) =>
            {
                e.Handled = true; var k = e.Key == Key.System ? e.SystemKey : e.Key; var mod = Keyboard.Modifiers;
                if (k == Key.Tab || k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftShift || k == Key.RightShift || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LWin || k == Key.RWin) { if (k == Key.Tab) e.Handled = false; return; }
                bool f = k >= Key.F1 && k <= Key.F24;
                if ((mod & (ModifierKeys.Control | ModifierKeys.Alt)) == 0 && !f) { keySay.Text = "Use Ctrl or Alt with it, or a function key. Otherwise it would stop working in your game."; return; }
                string old = S("chatKey", "6,67"); Settings.Set("chatKey", (int)mod + "," + KeyInterop.VirtualKeyFromKey(k)); ChatHotkey(false);
                if (ChatHotkey(true)) keySay.Text = "Saved."; else { Settings.Set("chatKey", old); ChatHotkey(true); keySay.Text = "Another program already uses these keys. Pick something else."; }
                key.Text = ChatKeyName;
            };
            p.Children.Add(key); p.Children.Add(keySay);

            p.Children.Add(TeamText("Username", "CardTitle", 22)); p.Children.Add(TeamText("This is how friends find you.", "Small", 2));
            var user = new TextBox { Style = (Style)win.FindResource("Input"), MaxLength = 20, Width = 190, Text = J.Str(chatMe, "username") }; AutomationProperties.SetName(user, "Username");
            var ur = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) }; ur.Children.Add(user);
            var us = TeamButton("Save", "Ghost", b => chat.Ask("profile", J.New("v", J.New("username", user.Text)), d => { if (J.Yes(d, "ok")) { chatMe["username"] = J.Str(J.Obj(d, "me"), "username"); ChatSay("Your username is " + J.Str(chatMe, "username") + " now.", false); } else ChatSay(J.Str(d, "error"), true); })); us.Margin = new Thickness(10, 0, 0, 0); ur.Children.Add(us);
            p.Children.Add(ur); p.Children.Add(chatNote);

            if (chatBlocked.Count > 0)
            {
                p.Children.Add(TeamText("Blocked", "CardTitle", 18));
                foreach (var b in chatBlocked) { string id = J.Str(b, "id"); p.Children.Add(TeamRow(TwoSides(TeamLine(J.Str(b, "name"), true), TeamButton("Unblock", "Quiet", x => chat.Ask("unblock", J.New("id", id), d => { chatBlocked.Remove(b); ChatRight(); }))))); }
            }
            p.Children.Add(TeamText("Your account", "CardTitle", 22));
            var acc = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            Action<FrameworkElement> put = x => { x.Margin = new Thickness(0, 0, 10, 10); acc.Children.Add(x); };
            put(TeamButton("Sign out", "Ghost", b => ChatSignOut(false))); put(TeamButton("Sign out everywhere", "Ghost", b => ChatSignOut(true))); put(TeamButton("Save my data", "Ghost", b => ChatSaveData()));
            put(TeamHold("Hold to delete my account", 2000, () => chat.Ask("forget", J.New("sure", true), d => { if (J.Yes(d, "ok")) ChatForget("Your chat account and all your messages are deleted."); else ChatSay(J.Str(d, "error"), true); })));
            p.Children.Add(acc);
            p.Children.Add(TeamText("Deleting removes your profile, your friends and every message you sent or got. This can not be undone.", "Small"));
        }

        FrameworkElement ChatSwitch(string title, string text, string key, bool def, Action<bool> then)
        {
            var words = new StackPanel(); words.Children.Add(TeamLine(title, true)); words.Children.Add(TeamText(text, "Small", 2));
            var t = new ToggleButton { Style = (Style)win.FindResource("Switch"), IsChecked = S(key, def ? "1" : "0") == "1" }; AutomationProperties.SetName(t, title);
            t.Click += (s, e) => { bool on = t.IsChecked == true; Settings.Set(key, on ? "1" : "0"); if (then != null) then(on); };
            var g = TwoSides(words, t); g.Margin = new Thickness(0, 18, 0, 0); return g;
        }

        void ChatSignOut(bool all)
        {
            var line = chat; if (line == null) { ChatForget(null); return; }
            line.Ask("signout", J.New("all", all), d => ChatForget("You are signed out of the chat."));
        }

        void ChatSaveData()
        {
            chat.Ask("everything", null, d =>
            {
                if (!J.Yes(d, "ok")) { ChatSay(J.Str(d, "error"), true); return; }
                d.Remove("re"); d.Remove("ok");
                string file = Environment.GetEnvironmentVariable("QUILLION_CARDFILE");
                if (file == null)
                {
                    var dlg = new Microsoft.Win32.SaveFileDialog { Title = "Save your chat data", Filter = "Data|*.json", FileName = "Quillion chat.json" };
                    StartIn(dlg, "Documents");
                    if (dlg.ShowDialog(win) != true) return; file = dlg.FileName;
                }
                try { File.WriteAllText(file, new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 20000000 }.Serialize(d)); ChatSay("Saved your data.", false); } catch (Exception ex) { ChatSay("Could not save it: " + ex.Message, true); }
            });
        }
    }
}
