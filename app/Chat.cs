// Quillion - Chat: friends and private messages. This file holds what is going on (who, what, unread) and the page itself.
// The connection is in ChatLine.cs, the page parts for settings and profiles in ChatMore.cs, the chat over a game in ChatPop.cs.
// Nothing of this runs or connects until you sign in with a code from our Discord bot.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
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
        ChatLine chat;
        string chatPass, chatWith, chatSide = "", chatTyping, chatPickMsg; // chatSide: "" = messages, "me", "add", "who"
        Dictionary<string, object> chatMe;
        List<Dictionary<string, object>> chatFriends = new List<Dictionary<string, object>>(), chatAsked = new List<Dictionary<string, object>>(), chatWaiting = new List<Dictionary<string, object>>(), chatBlocked = new List<Dictionary<string, object>>();
        readonly Dictionary<string, List<Dictionary<string, object>>> chatMsgs = new Dictionary<string, List<Dictionary<string, object>>>(); // only of people you opened
        readonly HashSet<string> chatMore = new HashSet<string>();                 // there are older messages
        readonly Dictionary<string, double> chatSeen = new Dictionary<string, double>(); // how far the other one has read
        readonly Dictionary<string, ImageSource> chatFaces = new Dictionary<string, ImageSource>();
        readonly Dictionary<string, string> chatDraft = new Dictionary<string, string>();
        DispatcherTimer chatTick, chatTypeEnd;
        DateTime chatTyped;
        // parts of the page, null while it is closed
        StackPanel chatList, chatBox; ScrollViewer chatScroll; Grid chatRight; TextBox chatInput; TextBlock chatNote, chatHeadSub; Border chatDot;

        bool ChatSignedIn { get { return chatPass != null; } }
        bool ChatPageOpen { get { return curPage == "Chat" && win.IsVisible && win.WindowState != WindowState.Minimized; } }
        static string NewId() { return Guid.NewGuid().ToString("N"); }
        Dictionary<string, object> Friend(string id) { return id == null ? null : chatFriends.FirstOrDefault(f => J.Str(f, "id") == id); }
        int ChatUnread { get { return chatFriends.Sum(f => (int)J.Num(f, "unread")) + chatAsked.Count; } }

        // ------------------------------------------------------------ starting and stopping
        void WireChat() { E<Button>("BtnChatOpen").Click += (s, e) => E<RadioButton>("NavChat").IsChecked = true; win.Activated += (s, e) => { if (ChatSignedIn && ChatPageOpen && chatWith != null && chatSide == "") ChatRead(chatWith); }; ChatNav(); }

        void StartChat()
        {
            if (selfTest) return;
            string saved = Settings.Get("chatPass");
            if (saved == null) return;
            chatPass = TeamApi.Unlock(saved);
            if (chatPass != null) ChatConnect();
            ChatNav();
        }

        void ChatConnect()
        {
            if (chat != null) chat.Stop();
            chat = new ChatLine(chatPass, win.Dispatcher);
            chat.Changed = on =>
            {
                if (on) { ChatHome(); ChatPresence(true); ChatSync(); foreach (var id in chatMsgs.Keys.ToList()) ChatCatchUp(id); }
                ChatNote();
            };
            chat.Event = ChatEvent;
            chat.SignedOut = () => { ChatForget("You are signed out of the chat. Get a new code in Discord to come back."); };
            chat.Start();
            if (chatTick == null)
            {
                chatTick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(15) };
                chatTick.Tick += (s, e) => ChatPresence(false);
            }
            chatTick.Start();
            ChatHotkey(true);
        }

        /// Throws everything of the chat away on this PC.
        void ChatForget(string why)
        {
            if (chat != null) { chat.Stop(); chat = null; }
            chatPass = null; chatMe = null; chatWith = null; chatSide = ""; chatDoing = null;
            chatFriends.Clear(); chatAsked.Clear(); chatWaiting.Clear(); chatBlocked.Clear(); chatMsgs.Clear(); chatMore.Clear(); chatSeen.Clear(); chatFaces.Clear(); chatDraft.Clear();
            if (chatTick != null) chatTick.Stop();
            ChatHotkey(false); ChatPopClose();
            if (!selfTest) foreach (var k in new[] { "chatPass", "chatSent", "chatFace" }) Settings.SetMem(k, null);
            Settings.Save();
            if (why != null) Log(why, "warn");
            ChatNav();
            if (curPage == "Chat") { ChatLeave(); ChatSignInPage(why); }
        }

        /// The menu shows Chat only when you are signed in, with the number of new messages.
        void ChatNav()
        {
            var rb = E<RadioButton>("GrpChat");
            rb.Visibility = ChatSignedIn || curPage == "Chat" ? Visibility.Visible : Visibility.Collapsed;
            int n = ChatUnread;
            navLabels[rb] = n > 0 ? "Chat   " + (n > 99 ? "99+" : n.ToString(Inv)) : "Chat";
            ApplyNavLabels(); HomeChat();
        }

        // ------------------------------------------------------------ what the server tells
        void ChatHome()
        {
            chat.Ask("home", null, d =>
            {
                if (!J.Yes(d, "ok")) return;
                chatMe = J.Obj(d, "me"); chatFriends = J.List(d, "friends"); chatAsked = J.List(d, "asked"); chatWaiting = J.List(d, "waiting"); chatBlocked = J.List(d, "blocked");
                if (chatWith != null && Friend(chatWith) == null) { chatMsgs.Remove(chatWith); chatWith = null; if (chatSide == "who") chatSide = ""; ChatRight(); }
                ChatDrawList(); ChatHead(); ChatNav();
            });
        }

        void ChatEvent(Dictionary<string, object> d)
        {
            string ev = J.Str(d, "ev"), id = J.Str(d, "with") != "" ? J.Str(d, "with") : J.Str(d, "id");
            var f = Friend(id);
            switch (ev)
            {
                case "friends": ChatHome(); return;
                case "me": if (chatMe != null) chatMe["state"] = J.Str(d, "state"); ChatDrawList(); return;
                case "presence": if (f != null) { f["state"] = J.Str(d, "state"); f["doing"] = J.Str(d, "doing"); ChatDrawList(); ChatHead(); } return;
                case "seen": chatSeen[id] = J.Num(d, "upto"); if (id == chatWith) ChatMarkSeen(); return;
                case "read": if (f != null) { f["unread"] = 0; ChatDrawList(); ChatNav(); } return;
                case "typing":
                    chatTyping = id; if (id == chatWith) ChatNote();
                    if (chatTypeEnd == null) { chatTypeEnd = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; chatTypeEnd.Tick += (s, e) => { chatTypeEnd.Stop(); chatTyping = null; ChatNote(); }; }
                    chatTypeEnd.Stop(); chatTypeEnd.Start();
                    return;
                case "erased":
                    foreach (var m in chatMsgs.ContainsKey(id) ? chatMsgs[id] : new List<Dictionary<string, object>>()) if (J.Num(m, "id") == J.Num(d, "m")) { m["gone"] = true; m["text"] = ""; }
                    var last = J.Obj(f, "last"); if (last != null && J.Num(last, "id") == J.Num(d, "m")) { last["gone"] = true; last["text"] = ""; }
                    if (id == chatWith) ChatDrawMessages(false); ChatDrawList(); ChatPopDraw();
                    return;
                case "message": ChatGot(id, J.Obj(d, "m")); return;
            }
        }

        void ChatGot(string with, Dictionary<string, object> m)
        {
            var f = Friend(with);
            if (m == null || f == null) return;
            bool mine = J.Str(m, "by") != with;
            ChatAdd(with, m);
            ChatLast(f, m, mine);
            if (!mine)
            {
                if (chatTyping == with) { chatTyping = null; ChatNote(); }
                bool looking = chatWith == with && chatSide == "" && ChatPageOpen && win.IsActive || ChatPopLooking(with);
                if (looking) ChatRead(with); else { f["unread"] = J.Num(f, "unread") + 1; ChatToast(f, Stickers.Plain(J.Str(m, "text"))); }
            }
            ChatDrawList(); ChatNav(); ChatPopDraw();
        }
        static void ChatLast(Dictionary<string, object> f, Dictionary<string, object> m, bool mine) { f["last"] = J.New("id", m["id"], "mine", mine, "text", J.Str(m, "text"), "gone", false, "at", m["at"]); }

        /// Puts a message in the list of a conversation, once, in the right place.
        void ChatAdd(string with, Dictionary<string, object> m)
        {
            List<Dictionary<string, object>> l;
            if (!chatMsgs.TryGetValue(with, out l)) return; // you never opened it: it comes with the history
            int at = l.FindIndex(x => J.Str(x, "cid") == J.Str(m, "cid") && J.Str(x, "by") == J.Str(m, "by"));
            if (at >= 0) l[at] = m;
            else
            {
                l.Add(m);
                if (l.Count > 400) { l.RemoveRange(0, l.Count - 300); chatMore.Add(with); }
            }
            if (with == chatWith) ChatDrawMessages(true);
        }

        void ChatOpen(string id)
        {
            ChatKeepDraft();
            chatWith = id; chatSide = ""; chatPickMsg = null;
            ChatRight(); ChatDrawList();
            ChatLoad(id, () => { if (id == chatWith) { ChatDrawMessages(true); if (ChatPageOpen) ChatRead(id); } });
        }
        void ChatLoad(string id, Action done)
        {
            if (chatMsgs.ContainsKey(id)) { done(); return; }
            chat.Ask("history", J.New("id", id), d =>
            {
                if (!J.Yes(d, "ok")) { ChatSay(J.Str(d, "error"), true); return; }
                chatMsgs[id] = J.List(d, "list"); chatSeen[id] = J.Num(d, "seen");
                if (J.Yes(d, "more")) chatMore.Add(id); else chatMore.Remove(id);
                done();
            });
        }
        void ChatOlder()
        {
            string id = chatWith; List<Dictionary<string, object>> l;
            if (id == null || !chatMsgs.TryGetValue(id, out l) || l.Count == 0) return;
            chat.Ask("history", J.New("id", id, "before", (long)J.Num(l[0], "id")), d =>
            {
                if (!J.Yes(d, "ok") || !chatMsgs.ContainsKey(id)) return;
                chatMsgs[id].InsertRange(0, J.List(d, "list"));
                if (!J.Yes(d, "more")) chatMore.Remove(id);
                if (id == chatWith) ChatDrawMessages(false);
            });
        }
        /// After a lost connection: only what you missed.
        void ChatCatchUp(string id)
        {
            var known = chatMsgs[id].Where(m => J.Num(m, "id") > 0).ToList();
            chat.Ask("history", J.New("id", id, "after", known.Count == 0 ? 0L : (long)J.Num(known[known.Count - 1], "id")), d =>
            {
                if (!J.Yes(d, "ok")) return;
                var l = J.List(d, "list");
                if (l.Count >= 200) { chatMsgs.Remove(id); if (id == chatWith) ChatOpen(id); return; }
                foreach (var m in l) ChatAdd(id, m);
                if (l.Count > 0) ChatPopDraw();
            });
        }
        void ChatRead(string id)
        {
            var f = Friend(id); List<Dictionary<string, object>> l;
            if (f == null || chat == null) return;
            double up = chatMsgs.TryGetValue(id, out l) && l.Count > 0 ? l.Max(m => J.Num(m, "id")) : J.Num(J.Obj(f, "last"), "id");
            if (J.Num(f, "unread") == 0 && l == null) return;
            f["unread"] = 0;
            if (up > 0) chat.Ask("seen", J.New("id", id, "upto", (long)up), null);
            ChatDrawList(); ChatNav();
        }

        // ------------------------------------------------------------ sending
        /// Shows the message at once. When it can't be sent it stays, with a button to try again.
        void ChatSend(string id, string text)
        {
            text = (text ?? "").Trim();
            if (text == "" || Friend(id) == null || chat == null || chatMe == null) return;
            if (text.Length > 2000) { ChatSay("A message can be 2000 characters long. This one has " + text.Length + ".", true); return; }
            var m = J.New("id", 0, "by", J.Str(chatMe, "id"), "cid", NewId(), "text", text, "at", J.NowMs, "gone", false, "wait", true);
            ChatLoad(id, () => { ChatAdd(id, m); ChatPopDraw(); ChatTrySend(id, m); });
        }
        void ChatTrySend(string id, Dictionary<string, object> m)
        {
            m["wait"] = true; m.Remove("fail");
            chat.Ask("send", J.New("id", id, "cid", J.Str(m, "cid"), "text", J.Str(m, "text")), d =>
            {
                var f = Friend(id);
                if (J.Yes(d, "ok")) { var got = J.Obj(d, "m"); ChatAdd(id, got); if (f != null) ChatLast(f, got, true); ChatDrawList(); }
                else { m["wait"] = false; m["fail"] = J.Str(d, "error"); if (id == chatWith) ChatDrawMessages(true); }
                ChatPopDraw();
            });
        }

        // ------------------------------------------------------------ what your friends see of you
        string chatDoing;
        string ChatStateWanted { get { return S("chatState", "online"); } }
        void ChatPresence(bool always)
        {
            if (chat == null || !chat.Open) return;
            string doing = S("chatGame", "0") == "1" && curGame != null && ChatStateWanted != "invisible" ? "Playing " + curGame.Name : "", now = ChatStateWanted + "|" + doing;
            if (!always && now == chatDoing) return;
            chatDoing = now;
            chat.Ask("presence", J.New("state", ChatStateWanted, "doing", doing), null);
        }

        /// Sends your profile card when it changed. Only what you filled in yourself on the Profile page.
        void ChatSync()
        {
            if (chat == null || !chat.Open) return;
            var v = new Dictionary<string, object>();
            string name = S("avatarDisplay", "");
            if (name != "") v["name"] = name;
            v["status"] = S("pfStatus", ""); v["bio"] = S("pfBio", ""); v["plays"] = S("pfPlays", ""); v["color"] = PfColor;
            v["banner"] = S("pfBanner", "Line") == "Picture" ? "Plain" : S("pfBanner", "Line");
            v["look"] = PfStyle.Mine.ToString();
            string all = string.Join("\u0001", v.Select(x => x.Key + x.Value));
            if (Settings.Get("chatSent") != Sha(all)) chat.Ask("profile", J.New("v", v), d => { if (J.Yes(d, "ok")) Settings.Set("chatSent", Sha(all)); });
            string pic = "";
            try { if (avatarImg != null && File.Exists(Avatar.FilePath)) pic = SmallJpeg(Avatar.FilePath); } catch { }
            if (S("chatFace", "") != (pic == "" ? "" : Sha(pic))) chat.Ask("face", J.New("data", pic), d => { if (J.Yes(d, "ok")) Settings.Set("chatFace", pic == "" ? null : Sha(pic)); });
        }
        static string Sha(string t) { using (var h = System.Security.Cryptography.SHA256.Create()) return BitConverter.ToString(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes(t)), 0, 12); }
        static string SmallJpeg(string file)
        {
            var bi = new BitmapImage();
            using (var ms = new MemoryStream(File.ReadAllBytes(file))) { bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 160; bi.StreamSource = ms; bi.EndInit(); }
            var enc = new JpegBitmapEncoder { QualityLevel = 84 };
            enc.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(bi, PixelFormats.Bgr24, null, 0)));
            using (var o = new MemoryStream()) { enc.Save(o); return Convert.ToBase64String(o.ToArray()); }
        }

        /// The picture of a person. It is asked once and drawn again small, so it can only ever be a picture.
        ImageSource ChatFace(Dictionary<string, object> p)
        {
            string id = J.Str(p, "id"); double ver = J.Num(p, "face");
            if (chatMe != null && id == J.Str(chatMe, "id")) return avatarImg;
            if (ver == 0) return null;
            string key = id + "|" + ver.ToString(Inv); ImageSource i;
            if (chatFaces.TryGetValue(key, out i)) return i;
            chatFaces[key] = null;
            if (chat != null) chat.Ask("picture", J.New("id", id), d =>
            {
                try
                {
                    string data = J.Str(d, "data");
                    if (data == "") return;
                    var bi = new BitmapImage();
                    using (var ms = new MemoryStream(Convert.FromBase64String(data))) { bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 160; bi.StreamSource = ms; bi.EndInit(); }
                    bi.Freeze();
                    chatFaces[key] = bi;
                    ChatDrawList(); if (id == chatWith) { if (chatSide == "who") ChatRight(); else ChatDrawMessages(false); } ChatPopDraw();
                }
                catch { }
            });
            return null;
        }

        static string ChatStateColor(string s) { return s == "online" ? "#3DDC84" : s == "away" ? "#F5A524" : s == "busy" ? "#FF6B6B" : null; }
        FrameworkElement ChatAvatar(Dictionary<string, object> p, double size, string state)
        {
            var g = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Top };
            var pic = ChatFace(p); string name = J.Str(p, "name");
            Color c = Theme.C("#6CB6FF"); Theme.TryParse(J.Str(p, "color"), out c);
            g.Children.Add(new Ellipse { Fill = pic != null ? (Brush)new ImageBrush(pic) { Stretch = Stretch.UniformToFill } : new SolidColorBrush(Theme.Lerp(c, Colors.Black, 0.35)) });
            if (pic == null) g.Children.Add(new TextBlock { Text = name.Length > 0 ? StringInfo.GetNextTextElement(name).ToUpperInvariant() : "?", FontSize = size * 0.4, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            var look = chatMe != null && J.Str(p, "id") == J.Str(chatMe, "id") ? PfStyle.Mine : PfStyle.Parse(J.Str(p, "look"));
            var deco = PfDeco(look.Deco, size, c, false); if (deco != null) g.Children.Add(deco);
            string dot = state == null ? null : ChatStateColor(state);
            if (state != null)
            {
                var d = new Ellipse { Width = 12, Height = 12, StrokeThickness = 2.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -2, -2) };
                if (dot != null) d.Fill = Brush(dot); else Themed(d, Shape.FillProperty, "Muted");
                Themed(d, Shape.StrokeProperty, "CardBg");
                g.Children.Add(d);
            }
            return g;
        }
        static string ChatStateWord(Dictionary<string, object> f)
        {
            string s = J.Str(f, "state"), doing = J.Str(f, "doing");
            return doing != "" && s != "off" ? doing : s == "online" ? "Online" : s == "away" ? "Away" : s == "busy" ? "Do not disturb" : s == "invisible" ? "Invisible" : "Offline";
        }

        // ------------------------------------------------------------ the page
        void ShowChat()
        {
            ChatLeave(); ChatNav();
            if (!ChatSignedIn) { ChatSignInPage(null); return; }
            var root = E<Grid>("PageChat");
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
            root.ColumnDefinitions.Add(new ColumnDefinition());
            var left = new DockPanel { Margin = new Thickness(0, 0, 20, 0) };
            var head = TwoSides(TeamText("Chat", "H1"), TeamButton("Add a friend", "Quiet", b => { ChatKeepDraft(); chatSide = chatSide == "add" ? "" : "add"; ChatRight(); ChatDrawList(); }));
            head.Margin = new Thickness(0, 0, 0, 12);
            DockPanel.SetDock(head, Dock.Top); left.Children.Add(head);
            chatDot = new Border(); DockPanel.SetDock(chatDot, Dock.Bottom); left.Children.Add(chatDot);
            chatList = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            left.Children.Add(new ScrollViewer { Margin = new Thickness(-8, 0, 0, 0), Content = chatList, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            root.Children.Add(left);
            chatRight = new Grid(); Grid.SetColumn(chatRight, 1); root.Children.Add(chatRight);
            ChatDrawList(); ChatRight();
            if (chatWith != null) ChatOpen(chatWith);
        }

        void ChatLeave()
        {
            ChatKeepDraft();
            chatList = chatBox = null; chatScroll = null; chatRight = null; chatInput = null; chatNote = chatHeadSub = null; chatDot = null; chatPick = null; Stickers.Forget();
            var root = E<Grid>("PageChat");
            root.Children.Clear(); root.ColumnDefinitions.Clear();
        }
        void ChatKeepDraft() { if (chatInput != null && chatWith != null) chatDraft[chatWith] = chatInput.Text; }

        void ChatDrawList()
        {
            HomeChat();
            if (chatList == null) return;
            chatList.Children.Clear();
            foreach (var p in chatAsked) chatList.Children.Add(ChatAskRow(p));
            foreach (var f in ChatSorted()) chatList.Children.Add(ChatFriendRow(f));
            foreach (var p in chatWaiting) { var t = TeamText(J.Str(p, "name") + " has not answered yet", "Small", 8); Themed(t, TextBlock.ForegroundProperty, "Muted"); chatList.Children.Add(t); }
            if (chatFriends.Count + chatAsked.Count + chatWaiting.Count == 0) chatList.Children.Add(TeamText(chatMe == null ? "Connecting..." : "No friends here yet. Click Add a friend and share your code.", "Small"));
            if (chatMe == null || chatDot == null) return;
            // you, at the bottom
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            words.Children.Add(TeamLine(J.Str(chatMe, "name"), true)); words.Children.Add(TeamLine(chat != null && chat.Open ? ChatStateWord(chatMe) : "Connecting...", false));
            var dock = new DockPanel(); var av = ChatAvatar(chatMe, 36, chat != null && chat.Open ? J.Str(chatMe, "state") : "off"); DockPanel.SetDock(av, Dock.Left); dock.Children.Add(av); dock.Children.Add(words);
            var me = new Button { Style = (Style)win.FindResource("Bare"), Content = dock, ToolTip = "Your chat settings" };
            AutomationProperties.SetName(me, "Your chat settings");
            me.Click += (s, e) => { ChatKeepDraft(); chatSide = chatSide == "me" ? "" : "me"; ChatRight(); ChatDrawList(); };
            chatDot.Child = me; chatDot.Padding = new Thickness(0, 12, 0, 0); chatDot.BorderThickness = new Thickness(0, 1, 0, 0); Themed(chatDot, Border.BorderBrushProperty, "Line");
        }

        /// Who wrote last comes first, then who is online.
        IEnumerable<Dictionary<string, object>> ChatSorted() { return chatFriends.OrderByDescending(f => J.Num(J.Obj(f, "last"), "at")).ThenBy(f => J.Str(f, "state") == "off").ThenBy(f => J.Str(f, "name"), StringComparer.OrdinalIgnoreCase); }

        UIElement ChatAskRow(Dictionary<string, object> p)
        {
                string id = J.Str(p, "id");
                var box = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
                box.Children.Add(TeamText(J.Str(p, "name") + " wants to be friends", "Small"));
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
                row.Children.Add(TeamButton("Say yes", "On", b => ChatDo("accept", J.New("id", id))));
                var no = TeamButton("No", "Ghost", b => ChatDo("remove", J.New("id", id))); no.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(no);
                box.Children.Add(row); return box;
        }

        UIElement ChatFriendRow(Dictionary<string, object> f, bool home = false)
        {
            string id = J.Str(f, "id"); int n = (int)J.Num(f, "unread"); var last = J.Obj(f, "last");
            var words = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var fl = PfStyle.Parse(J.Str(f, "look")); Color fc; if (!Theme.TryParse(J.Str(f, "color"), out fc)) fc = Theme.C(PfColors[0]); var plate = PfPlate(fl.Plate, fc, PfSecond(fl, fc));
            var nl = TeamLine(J.Str(f, "name"), true); PfDressName(nl, fl, fc); if (plate != null && nl.ReadLocalValue(TextBlock.FontFamilyProperty) == DependencyProperty.UnsetValue) nl.Foreground = Brushes.White; words.Children.Add(nl);
            string sub = !(n > 0 && last != null) && J.Str(f, "state") != "off" && J.Str(f, "doing") != "" ? J.Str(f, "doing") : last == null ? ChatStateWord(f) : J.Yes(last, "gone") ? "Message deleted" : (J.Yes(last, "mine") ? "You: " : "") + Stickers.Plain(J.Str(last, "text")).Replace("\n", " ");
            var line = TeamLine(sub, false); if (n > 0) Themed(line, TextBlock.ForegroundProperty, "Text"); if (plate != null) { line.Foreground = Brush("#D6DBE2"); if (fl.Plate != "duo") line.Margin = new Thickness(line.Margin.Left, line.Margin.Top, n > 0 ? 34 : 62, 0); } words.Children.Add(line); // the drawing on the right stays free
            var dock = new DockPanel(); var av = ChatAvatar(f, 36, J.Str(f, "state")); DockPanel.SetDock(av, Dock.Left); dock.Children.Add(av);
            if (n > 0)
            {
                var num = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(6, 1, 6, 1), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Child = new TextBlock { Text = n > 99 ? "99+" : n.ToString(Inv), FontSize = 11.5, FontWeight = FontWeights.SemiBold } };
                Themed(num, Border.BackgroundProperty, "Accent"); ((TextBlock)num.Child).SetResourceReference(TextBlock.ForegroundProperty, "OnAccent");
                DockPanel.SetDock(num, Dock.Right); dock.Children.Add(num);
            }
            dock.Children.Add(words);
            var b = new Button { Style = (Style)win.FindResource("Bare"), Content = dock }; AutomationProperties.SetName(b, J.Str(f, "name") + (n > 0 ? ", " + n + " new" : ""));
            b.Click += (s, e) => { if (home) { chatWith = id; chatSide = ""; E<RadioButton>("NavChat").IsChecked = true; } else ChatOpen(id); };
            var row = new Border { Child = b, Padding = new Thickness(8, 8, 8, 8), Margin = new Thickness(home && plate != null ? 0 : -8, 0, 0, home ? 6 : 2) }; Themed(row, Border.CornerRadiusProperty, "RRow");
            bool chosen = !home && id == chatWith && (chatSide == "" || chatSide == "who");
            if (plate != null) row.Background = plate; else if (chosen) Themed(row, Border.BackgroundProperty, "NavActive");
            if (plate != null) { row.BorderThickness = new Thickness(1.5); if (chosen) Themed(row, Border.BorderBrushProperty, "Accent"); else row.BorderBrush = Brushes.Transparent; }
            return row;
        }

        void ChatDo(string op, Dictionary<string, object> v) { if (chat != null) chat.Ask(op, v, d => { ChatSay(J.Str(d, "error") != "" ? J.Str(d, "error") : J.Str(d, "text"), J.Str(d, "error") != ""); }); }
        /// A short line under the conversation, and in the status bar.
        void ChatSay(string text, bool bad) { if (text == "") return; Log("Chat: " + text, bad ? "warn" : "ok"); if (chatNote == null) return; chatNote.Text = text; if (bad) chatNote.Foreground = Brush("#F5A524"); else Themed(chatNote, TextBlock.ForegroundProperty, "AccentText"); }
        void ChatNote()
        {
            if (chatNote == null) return;
            var f = Friend(chatWith); Themed(chatNote, TextBlock.ForegroundProperty, "Muted");
            chatNote.Text = chat == null || !chat.Open ? "No connection. Quillion keeps trying." : chatTyping != null && chatTyping == chatWith && f != null ? J.Str(f, "name") + " is typing" : "";
            ChatDrawList();
        }

        /// The right side: a conversation, adding a friend, your settings, or someone's profile.
        void ChatRight()
        {
            if (chatRight == null) return;
            chatRight.Children.Clear(); chatRight.RowDefinitions.Clear();
            chatBox = null; chatScroll = null; chatInput = null; chatNote = chatHeadSub = null;
            var f = Friend(chatWith);
            if (chatSide != "" || f == null)
            {
                var p = new StackPanel { Margin = new Thickness(0, 4, 8, 24) };
                chatRight.Children.Add(new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
                if (chatSide == "me") ChatMePage(p); else if (chatSide == "who" && f != null) ChatWhoPage(p, f); else ChatAddPage(p);
                return;
            }
            chatRight.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); chatRight.RowDefinitions.Add(new RowDefinition()); chatRight.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var words = new StackPanel(); words.Children.Add(new TextBlock { Text = J.Str(f, "name"), Style = (Style)win.FindResource("H2") }); chatHeadSub = TeamLine("", false); words.Children.Add(chatHeadSub);
            var head = new Border { Child = TwoSides(words, TeamButton("Profile", "Ghost", b => { ChatKeepDraft(); chatSide = "who"; ChatRight(); })), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 12) };
            Themed(head, Border.BorderBrushProperty, "Line"); chatRight.Children.Add(head);
            chatBox = new StackPanel { Margin = new Thickness(0, 8, 12, 8), VerticalAlignment = VerticalAlignment.Bottom };
            chatScroll = new ScrollViewer { Content = chatBox, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; Grid.SetRow(chatScroll, 1); chatRight.Children.Add(chatScroll);
            var foot = new StackPanel(); Grid.SetRow(foot, 2); chatRight.Children.Add(foot);
            chatNote = TeamText("", "Small"); chatNote.MinHeight = 18; AutomationProperties.SetLiveSetting(chatNote, AutomationLiveSetting.Polite); foot.Children.Add(chatNote);
            string draft; chatDraft.TryGetValue(chatWith, out draft);
            chatInput = new TextBox { Style = (Style)win.FindResource("InputArea"), MaxLength = 2000, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 42, MaxHeight = 150, Margin = new Thickness(0, 4, 0, 0), Text = draft ?? "" };
            AutomationProperties.SetName(chatInput, "Message to " + J.Str(f, "name"));
            chatInput.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return; // Shift+Enter = a new line
                e.Handled = true; string t = chatInput.Text; if (t.Trim() == "") return;
                chatInput.Text = ""; ChatSend(chatWith, t);
            };
            chatInput.TextChanged += (s, e) =>
            {
                if (chatInput == null || chatInput.Text == "" || (DateTime.UtcNow - chatTyped).TotalSeconds < 3 || chat == null || !chat.Open) return;
                chatTyped = DateTime.UtcNow; chat.Ask("typing", J.New("id", chatWith), null);
            };
            var hint = TeamText("Message " + J.Str(f, "name"), "Small"); hint.IsHitTestVisible = false; hint.Margin = new Thickness(19, 16, 0, 0); Themed(hint, TextBlock.ForegroundProperty, "Muted");
            hint.Visibility = chatInput.Text == "" ? Visibility.Visible : Visibility.Hidden; chatInput.TextChanged += (s, e) => hint.Visibility = ((TextBox)s).Text == "" ? Visibility.Visible : Visibility.Hidden;
            var sticker = ChatStickerButton(foot); var ig = new Grid(); ig.Children.Add(chatInput); ig.Children.Add(hint); foot.Children.Add(ig); foot.Children.Add(sticker);
            ChatHead(); ChatNote(); chatInput.CaretIndex = chatInput.Text.Length; chatInput.Focus();
        }
        void ChatHead() { var f = Friend(chatWith); if (chatHeadSub != null && f != null) chatHeadSub.Text = ChatStateWord(f); }

        // ------------------------------------------------------------ messages
        void ChatDrawMessages(bool toEnd)
        {
            List<Dictionary<string, object>> l;
            if (chatBox == null || chatWith == null || !chatMsgs.TryGetValue(chatWith, out l)) return;
            bool atEnd = toEnd && (chatScroll.ScrollableHeight - chatScroll.VerticalOffset < 120 || l.Count > 0 && J.Yes(l[l.Count - 1], "wait") || chatBox.Children.Count == 0);
            double fromEnd = chatScroll.ScrollableHeight - chatScroll.VerticalOffset;
            chatBox.Children.Clear();
            if (chatMore.Contains(chatWith)) { var b = TeamButton("Older messages", "Quiet", x => ChatOlder()); b.HorizontalAlignment = HorizontalAlignment.Center; chatBox.Children.Add(b); }
            if (l.Count == 0) chatBox.Children.Add(TeamText("This is the start of your conversation. Say hi.", "Small"));
            string by = null, day = null; double at = 0;
            foreach (var m in l)
            {
                var when = J.Date(J.Num(m, "at")); string d = when.ToString("d MMMM yyyy", Inv);
                if (d != day) { var t = TeamText(when.Date == DateTime.Today ? "Today" : when.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : d, "Small", day == null ? 0 : 18); t.HorizontalAlignment = HorizontalAlignment.Center; Themed(t, TextBlock.ForegroundProperty, "Muted"); chatBox.Children.Add(t); day = d; by = null; }
                bool first = J.Str(m, "by") != by || J.Num(m, "at") - at > 300000;
                chatBox.Children.Add(ChatBubble(m, first)); by = J.Str(m, "by"); at = J.Num(m, "at");
            }
            if (toEnd && Motion && l.Any(m => Stickers.Is(J.Str(m, "text")))) Stickers.Play();
            ChatMarkSeen();
            chatScroll.UpdateLayout();
            if (atEnd) chatScroll.ScrollToEnd(); else chatScroll.ScrollToVerticalOffset(Math.Max(0, chatScroll.ScrollableHeight - fromEnd));
        }

        TextBlock chatSeenLine;
        /// "Seen" under your last message, when the other one has read it.
        void ChatMarkSeen()
        {
            if (chatBox == null || chatWith == null || !chatMsgs.ContainsKey(chatWith)) return;
            if (chatSeenLine != null) chatBox.Children.Remove(chatSeenLine);
            chatSeenLine = null;
            var last = chatMsgs[chatWith].LastOrDefault(); double up; chatSeen.TryGetValue(chatWith, out up);
            if (last == null || J.Str(last, "by") == chatWith || J.Num(last, "id") == 0 || up < J.Num(last, "id")) return;
            chatSeenLine = TeamText("Seen", "Small", 2); chatSeenLine.Margin = new Thickness(48, 2, 0, 0); Themed(chatSeenLine, TextBlock.ForegroundProperty, "Muted"); chatBox.Children.Add(chatSeenLine);
        }

        UIElement ChatBubble(Dictionary<string, object> m, bool first)
        {
            bool mine = J.Str(m, "by") != chatWith, gone = J.Yes(m, "gone"), wait = J.Yes(m, "wait"); string fail = J.Str(m, "fail"), cid = J.Str(m, "cid"); var who = mine ? chatMe : Friend(chatWith);
            var g = new Grid { Margin = new Thickness(0, first ? 12 : 2, 0, 0), Background = Brushes.Transparent };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            if (first) { var av = ChatAvatar(who, 34, null); av.HorizontalAlignment = HorizontalAlignment.Left; av.Margin = new Thickness(0, 3, 0, 0); g.Children.Add(av); }
            var p = new StackPanel(); Grid.SetColumn(p, 1); g.Children.Add(p);
            if (first)
            {
                var h = TeamLine(J.Str(who, "name"), true); var time = new Run("   " + J.Date(J.Num(m, "at")).ToString("HH:mm", Inv)) { FontSize = 11.5, FontWeight = FontWeights.Normal }; time.SetResourceReference(TextElement.ForegroundProperty, "Muted"); h.Inlines.Add(time); p.Children.Add(h);
            }
            var t = new TextBlock { FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Opacity = wait ? 0.55 : 1 };
            if (gone) { t.Text = "Message deleted"; Themed(t, TextBlock.ForegroundProperty, "Muted"); } else { ChatText(t, J.Str(m, "text")); Themed(t, TextBlock.ForegroundProperty, "Text"); }
            bool sticker = !gone && Stickers.Is(J.Str(m, "text"));
            if (sticker) { var pic = StickerIn(J.Str(m, "text")); pic.HorizontalAlignment = HorizontalAlignment.Left; pic.Opacity = t.Opacity; p.Children.Add(pic); } else p.Children.Add(t);
            if (fail != "")
            {
                string to = chatWith; var bad = TeamText("Not sent. " + fail, "Small"); bad.Foreground = Brush("#F5A524"); p.Children.Add(bad);
                var again = TeamButton("Send again", "Quiet", b => { ChatTrySend(to, m); ChatDrawMessages(false); }); again.HorizontalAlignment = HorizontalAlignment.Left; p.Children.Add(again);
            }
            if (gone || wait || fail != "") return g;
            g.Cursor = Cursors.Hand; g.ToolTip = J.Date(J.Num(m, "at")).ToString("d MMM yyyy, HH:mm", Inv);
            g.MouseLeftButtonUp += (s, e) => { if (e.OriginalSource is Hyperlink || e.Handled) return; chatPickMsg = chatPickMsg == cid ? null : cid; ChatDrawMessages(false); };
            if (chatPickMsg == cid)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal }; string from = chatWith; long id = (long)J.Num(m, "id");
                if (!sticker) row.Children.Add(TeamButton("Copy", "Quiet", b => CopyText(b, J.Str(m, "text"))));
                var other = mine ? TeamButton("Delete for both", "Quiet", b => { chatPickMsg = null; ChatDo("erase", J.New("m", id)); }) : TeamButton("Report", "Quiet", b => { chatPickMsg = null; ChatDo("report", J.New("id", from, "m", id, "reason", "message")); ChatDrawMessages(false); });
                other.Margin = new Thickness(sticker ? 0 : 18, 0, 0, 0); row.Children.Add(other); p.Children.Add(row);
            }
            return g;
        }

        /// Plain text. Links can be clicked, but the whole address is shown first.
        void ChatText(TextBlock t, string text)
        {
            int at = 0;
            foreach (Match m in Regex.Matches(text, @"https?://[^\s<>""]+", RegexOptions.IgnoreCase))
            {
                string url = m.Value.TrimEnd('.', ',', '!', '?', ')', ';', ':', '\''); Uri u;
                if (!Uri.TryCreate(url, UriKind.Absolute, out u)) continue;
                if (m.Index > at) t.Inlines.Add(new Run(text.Substring(at, m.Index - at)));
                var h = new Hyperlink(new Run(url)) { Cursor = Cursors.Hand }; h.SetResourceReference(TextElement.ForegroundProperty, "AccentText");
                h.Click += (s, e) => { if (Ask("Open this link in your browser?\n\n" + u.AbsoluteUri + "\n\nOnly open links from people you trust. Never type a password or a code on a page you got in a chat.", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) OpenLink(u.AbsoluteUri, "Opened a link from the chat."); };
                t.Inlines.Add(h); at = m.Index + url.Length;
            }
            if (at < text.Length) t.Inlines.Add(new Run(text.Substring(at)));
        }
    }
}
