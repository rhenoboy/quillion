// Quillion - --chattest <folder> <code of Milo> <code of Sam>: clicks through the chat against a server on this same PC
// (QUILLION_CHAT=127.0.0.1:8796, see chat/test.mjs). Milo uses the real page, Sam is a second connection in the same test.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Pulse
{
    public partial class PulseApp
    {
        void ChatTest(string dir, string codeA, string codeB)
        {
            shotDir = dir;
            var rep = new StringBuilder();
            Action<string, bool> ok = (n, c) => rep.AppendLine((c ? "ok   " : "FAIL ") + n);
            Action<double> wait = sec => { var sw = Stopwatch.StartNew(); while (sw.Elapsed.TotalSeconds < sec || busy > 0 && sw.Elapsed.TotalSeconds < 30) { DoEvents(); System.Threading.Thread.Sleep(15); } };
            Func<Func<bool>, bool> until = c => { var sw = Stopwatch.StartNew(); while (!c() && sw.Elapsed.TotalSeconds < 8) { DoEvents(); System.Threading.Thread.Sleep(15); } return c(); };
            Action<string> ram = n => { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); using (var me = Process.GetCurrentProcess()) rep.AppendLine("RAM  " + n + ": " + Bytes(me.PrivateMemorySize64)); };
            var page = E<Grid>("PageChat");
            Action<DependencyObject, string> clickIn = (root, n) => { var b = Below(root).OfType<Button>().FirstOrDefault(x => x.IsVisible && (x.Content as string == n || AutomationProperties.GetName(x) == n || AutomationProperties.GetName(x).StartsWith(n + ", ", StringComparison.Ordinal))); if (b == null) { ok("button '" + n + "' is there", false); return; } b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); wait(0.35); };
            Action<string> click = n => clickIn(page, n);
            Func<DependencyObject, string, bool> saysIn = (root, x) => Below(root).OfType<TextBlock>().Any(t => t.IsVisible && new TextRange(t.ContentStart, t.ContentEnd).Text.Contains(x));
            Func<string, bool> says = x => saysIn(page, x);
            Func<string, TextBox> box = n => Below(page).OfType<TextBox>().First(t => AutomationProperties.GetName(t).StartsWith(n, StringComparison.Ordinal));
            Action<string> go = p => { E<RadioButton>("Nav" + p).IsChecked = true; wait(0.5); };
            Action<Window, string> shotOf = (w, n) => { w.UpdateLayout(); var v = (FrameworkElement)w.Content; var b = new RenderTargetBitmap((int)(w.ActualWidth * 2), (int)(w.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32); b.Render(w); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(b)); using (var fs = File.Create(System.IO.Path.Combine(dir, n + ".png"))) enc.Save(fs); };
            ChatLine sam = null; var heard = new List<Dictionary<string, object>>(); Dictionary<string, object> got = null;
            Func<string, Dictionary<string, object>, Dictionary<string, object>> ask = (op, v) => { got = null; sam.Ask(op, v, d => got = d); until(() => got != null); return got; };
            try
            {
                foreach (var k in new[] { "chatPass", "chatSent", "chatFace", "chatState", "chatGame", "chatKey", "chatToast", "pfPc", "avatarName" }) Settings.SetMem(k, null);
                Settings.SetMem("avatarDisplay", "Milo"); Settings.SetMem("pfStatus", "Ranked tonight, who joins?"); Settings.SetMem("pfBio", "Laptop player from the couch."); Settings.SetMem("pfColor", "#6CB6FF"); Settings.SetMem("pfBanner", "Line"); Settings.SetMem("pfPlays", "Fortnite"); Settings.SetMem("avatarSrc", "Custom"); Settings.SetMem("tagOk", "1"); Settings.SetMem("tagAt", J.NowMs.ToString("0", Inv)); Settings.SetMem("pfDeco", "crown"); Settings.SetMem("pfName", "chrome"); Settings.SetMem("pfPlate", "crown");
                LoadAvatarUi();
                win.WindowStartupLocation = WindowStartupLocation.Manual; win.Left = -30000; win.Top = -30000; win.ShowActivated = false; win.ShowInTaskbar = false; win.Width = 1260; win.Height = 900;
                win.Show(); started = true; Initialize(); wait(1.5); E<FrameworkElement>("MiniPlayer").MaxWidth = 0;
                ok("no Chat in the menu before signing in", E<RadioButton>("GrpChat").Visibility == Visibility.Collapsed); ram("before");
                go("Profile"); clickIn(E<ScrollViewer>("PageProfile"), "Open chat"); ok("opens from the profile page", curPage == "Chat"); Shot("chat_signin");
                box("Code").Text = "wrong.code"; click("Sign in"); wait(0.5); ok("wrong code is refused", !ChatSignedIn && says("wrong or too old"));
                box("Code").Text = " " + codeA + "\r\n"; click("Sign in"); ok("signed in", until(() => ChatSignedIn && chat != null && chat.Open && chatMe != null)); wait(0.8);
                ok("profile is sent", until(() => { got = null; chat.Ask("home", null, d => got = d); until(() => got != null); return J.Str(J.Obj(got, "me"), "name") == "Milo" && J.Num(J.Obj(got, "me"), "face") > 0; })); Shot("chat_empty");
                ok("Chat is in the menu", E<RadioButton>("GrpChat").Visibility == Visibility.Visible);

                string why; string pb = ChatLine.SignIn(codeB, out why); ok("second person signs in", pb != null);
                sam = new ChatLine(pb, win.Dispatcher) { Event = d => heard.Add(d) }; sam.Start(); until(() => sam.Open);
                ask("profile", J.New("v", J.New("name", "Sam", "status", "gg", "bio", "Night owl. Looking for a duo.", "plays", "Rocket League", "color", "#F5B84A", "banner", "Grid", "look", "wings.royal.petals.twin.birds.1a0f16")));
                string user = J.Str(J.Obj(ask("home", null), "me"), "username");
                click("Add a friend"); box("Username").Text = user; click("Ask"); ok("asked", until(() => says("when they say yes"))); Shot("chat_add");
                var q = J.List(ask("home", null), "asked"); string miloId = q.Count > 0 ? J.Str(q[0], "id") : ""; ask("accept", J.New("id", miloId)); ok("friends", until(() => chatFriends.Count == 1 && says("Sam")));
                string samId = J.Str(chatFriends[0], "id"); ask("presence", J.New("state", "online", "doing", "Playing Rocket League")); ok("sees what Sam plays", until(() => says("Playing Rocket League")));

                click("Add a friend"); box("Your own code").Text = "a b"; click("Save"); ok("odd own code is explained", until(() => says("3 to 20 letters"))); string mineCode = "milo" + (DateTime.Now.Ticks % 100000); box("Your own code").Text = mineCode; click("Save"); ok("own code is saved", until(() => says("Friends can add you with " + mineCode))); Shot("chat_own");
                click("Sam"); ok("conversation opens", until(() => chatInput != null && says("start of your conversation")));
                ChatSend(samId, "hey, did you try the new look?"); ok("message arrives", until(() => heard.Any(d => J.Str(d, "ev") == "message" && J.Str(J.Obj(d, "m"), "text").StartsWith("hey, did")))); wait(0.3); ok("it is sent once", chatMsgs[samId].Count == 1 && J.Num(chatMsgs[samId][0], "id") > 0);
                double id1 = J.Num(chatMsgs[samId][0], "id"); ask("seen", J.New("id", miloId, "upto", (long)id1)); ok("seen", until(() => says("Seen")));
                foreach (var t in new[] { "yes! so much calmer", "and the live line is nice", "look: https://quillion-optimizer.pages.dev" }) ask("send", J.New("id", miloId, "cid", NewId(), "text", t));
                ok("answers show up", until(() => says("the live line is nice"))); ChatSend(samId, "haha thanks\nranked in 5 minutes?"); wait(0.5); ask("typing", J.New("id", miloId)); ok("typing", until(() => says("Sam is typing"))); Shot("chat_talk");
                chatPickMsg = J.Str(chatMsgs[samId][0], "cid"); ChatDrawMessages(false); wait(0.2); click("Delete for both"); ok("delete for both", until(() => says("Message deleted") && heard.Any(d => J.Str(d, "ev") == "erased")));
                ok("text is never a link to something else", Below(page).OfType<TextBlock>().SelectMany(t => t.Inlines.OfType<Hyperlink>()).Any(h => ((Run)h.Inlines.FirstInline).Text == "https://quillion-optimizer.pages.dev"));

                go("Dashboard"); ask("send", J.New("id", miloId, "cid", NewId(), "text", "you there?")); ok("unread in the menu", until(() => ChatUnread == 1 && ((string)E<RadioButton>("GrpChat").Content ?? "").Contains("1"))); ok("the page is thrown away", page.Children.Count == 0);
                var home = E<Grid>("HomeYou"); ok("Home shows the card and the new message", homeCard != null && saysIn(home, "Milo") && until(() => saysIn(home, "you there?"))); E<ScrollViewer>("PageDashboard").ScrollToBottom(); Shot("chat_home");
                win.Width = 900; wait(0.4); ok("small window: the chat is under the card", Grid.GetRow(homeChat) == 1); Shot("chat_home_small"); win.Width = 1260; wait(0.3);
                ok("small message pops up", chatNews != null); if (chatNews != null) shotOf(chatNews, "chat_toast");
                ChatPopToggle(); ok("chat over the game opens", chatPop != null && until(() => saysIn(chatPop, "you there?"))); if (chatPop != null) { chatPopIn.Text = "coming, one sec"; wait(0.2); shotOf(chatPop, "chat_pop"); }
                string last = chatPopIn.Text; ChatPopClose(); ChatSend(samId, last); ok("answer from the popup arrives", until(() => heard.Any(d => J.Str(d, "ev") == "message" && J.Str(J.Obj(d, "m"), "text") == last)));

                go("Dashboard"); clickIn(home, "Sam"); wait(0.5); ok("a friend on Home opens the conversation", curPage == "Chat" && chatWith == samId && homeCard == null); ok("conversation is back", says("coming, one sec")); click("Profile"); ok("profile of a friend", until(() => says("Night owl"))); ok("friend keeps their look", J.Str(chatFriends[0], "look").StartsWith("wings.")); Shot("chat_profile");
                click("Your chat settings"); Shot("chat_me"); click("Invisible"); ok("invisible is offline for Sam", until(() => heard.Any(d => J.Str(d, "ev") == "presence" && J.Str(d, "state") == "off"))); click("Online");
                box("Username").Text = "a b"; click("Save"); ok("odd username is explained", until(() => says("2 to 20 letters")));

                // a lost connection: the message waits, and comes after it is back. Nothing is lost or doubled
                click("Sam"); int before = chatMsgs[samId].Count; var line = chat; chat = new ChatLine("x", win.Dispatcher); ChatSend(samId, "sent while offline"); wait(0.3); ok("not sent is shown", says("Not sent")); Shot("chat_offline"); chat.Stop(); chat = line;
                ask("send", J.New("id", miloId, "cid", NewId(), "text", "are you back?")); until(() => says("are you back?")); click("Send again"); ok("send again works", until(() => heard.Any(d => J.Str(d, "ev") == "message" && J.Str(J.Obj(d, "m"), "text") == "sent while offline"))); wait(0.3); ok("not doubled", chatMsgs[samId].Count == before + 2);
                wait(10.5); // the server allows 12 messages in 10 seconds
                for (int i = 0; i < 8; i++) { ask("send", J.New("id", miloId, "cid", NewId(), "text", "line " + i + " " + new string('x', i * 40))); } ok("long talk scrolls to the end", until(() => says("line 7")) && chatScroll.VerticalOffset >= chatScroll.ScrollableHeight - 3); Shot("chat_long"); ram("page open");
                foreach (var vr in new[] { new[] { "Top", "Pop", "Ocean" }, new[] { "Compact", "Terminal", "Toxic" } }) { Settings.SetMem("layout", vr[0]); Settings.SetMem("look", vr[1]); Settings.SetMem("accent", vr[2]); ApplyLayout(); ThemeChanged(); go("Dashboard"); go("Chat"); wait(0.4); Shot("chat_look_" + vr[1]); }
                ask("block", J.New("id", miloId)); ok("blocked: the friend is gone", until(() => chatFriends.Count == 0) && chatWith == null);
                got = null; chat.Ask("signout", J.New("all", true), d => got = d); until(() => got != null); ChatForget("out"); wait(0.3); ok("signed out, nothing left", !ChatSignedIn && chat == null && chatMsgs.Count == 0 && says("closed test")); ram("after");
            }
            catch (Exception ex) { rep.AppendLine("FAIL " + ex); }
            if (sam != null) sam.Stop();
            ok("no errors in the window", uiErrors == 0);
            foreach (var e in uiErrorList) rep.AppendLine(e);
            File.WriteAllText(System.IO.Path.Combine(dir, "chat.txt"), rep.ToString());
            win.Close();
        }
    }
}
