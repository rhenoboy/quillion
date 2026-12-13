// Quillion - Chat over your game. Press the keys (Ctrl+Shift+C, you can change them), type, Enter, and you are back.
// These are normal see-through windows on top, like the FPS counter. Nothing is put into the game, so anti-cheat has
// nothing to complain about. It works in borderless and windowed games, not in old exclusive fullscreen.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Pulse
{
    class ChatPopWindow : Window
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        public readonly Border Box;

        /// quiet = only to look at: clicks go through it and it never takes the keyboard.
        public ChatPopWindow(ResourceDictionary look, bool quiet)
        {
            Resources.MergedDictionaries.Add(look);
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; ShowActivated = !quiet;
            SizeToContent = SizeToContent.Height; Width = 372; Title = "Quillion chat"; FontFamily = (FontFamily)look["BodyFont"]; UseLayoutRounding = true;
            Box = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Margin = new Thickness(6), Padding = new Thickness(14) };
            var bg = (look["Side"] as SolidColorBrush ?? Brushes.Black).Color;
            Box.Background = new SolidColorBrush(Color.FromArgb(0xF0, bg.R, bg.G, bg.B)); Box.SetResourceReference(Border.BorderBrushProperty, "GhostBorder");
            Content = Box;
            SourceInitialized += (s, e) =>
            {
                var h = new WindowInteropHelper(this).Handle;
                // not in Alt+Tab. Quiet ones also let clicks through and never become active
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | (quiet ? 0x20 | 0x08000000 : 0));
                SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            };
            SizeChanged += (s, e) => Place();
        }
        void Place() { var a = SystemParameters.WorkArea; Left = a.Right - ActualWidth - 14; Top = a.Bottom - ActualHeight - 14; }
    }

    public partial class PulseApp
    {
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        ChatPopWindow chatPop, chatNews;
        string chatPopWith;
        IntPtr chatBack; // the game you came from
        StackPanel chatPopLines, chatPopWho;
        TextBox chatPopIn;
        DispatcherTimer chatNewsEnd;
        bool chatKeyOn;

        // ------------------------------------------------------------ the keys
        static int[] ChatKey
        {
            get
            {
                var p = S("chatKey", "6,67").Split(','); int m, k; // 6 = Ctrl + Shift, 67 = C
                return p.Length == 2 && int.TryParse(p[0], out m) && int.TryParse(p[1], out k) && k > 0 && k < 255 ? new[] { m & 15, k } : new[] { 6, 67 };
            }
        }
        static string ChatKeyName
        {
            get
            {
                var k = ChatKey; var m = (ModifierKeys)k[0]; var l = new List<string>();
                if ((m & ModifierKeys.Control) != 0) l.Add("Ctrl"); if ((m & ModifierKeys.Alt) != 0) l.Add("Alt"); if ((m & ModifierKeys.Shift) != 0) l.Add("Shift"); if ((m & ModifierKeys.Windows) != 0) l.Add("Win");
                string n = KeyInterop.KeyFromVirtualKey(k[1]).ToString(); l.Add(n.Length == 2 && n[0] == 'D' ? n.Substring(1) : n);
                return string.Join(" + ", l);
            }
        }
        bool ChatHotkey(bool on)
        {
            var h = new WindowInteropHelper(win).Handle;
            if (h == IntPtr.Zero || selfTest) return true;
            if (chatKeyOn) { UnregisterHotKey(h, HotkeyId + 3); chatKeyOn = false; }
            if (!on) return true;
            var k = ChatKey;
            // WPF and Windows use the same numbers for Alt 1, Ctrl 2, Shift 4 and Win 8
            chatKeyOn = RegisterHotKey(h, HotkeyId + 3, (uint)k[0] | 0x4000, (uint)k[1]);
            if (!chatKeyOn) Log(ChatKeyName + " is already used by another app. Pick other keys in Chat, your settings.", "warn");
            return chatKeyOn;
        }

        // ------------------------------------------------------------ the small chat
        bool ChatPopLooking(string id) { return chatPop != null && chatPop.IsActive && chatPopWith == id; }

        void ChatPopToggle()
        {
            if (chatPop != null) { ChatPopClose(); return; }
            if (!ChatSignedIn) return;
            chatBack = Native.GetForegroundWindow();
            if (chatNews != null) ChatNewsClose();
            // someone with a new message first, otherwise the last conversation
            var f = chatFriends.Where(x => J.Num(x, "unread") > 0).OrderByDescending(x => J.Num(J.Obj(x, "last"), "at")).FirstOrDefault() ?? Friend(chatPopWith) ?? Friend(chatWith) ?? chatFriends.OrderByDescending(x => J.Num(J.Obj(x, "last"), "at")).FirstOrDefault();
            chatPopWith = f == null ? null : J.Str(f, "id");
            chatPop = new ChatPopWindow(win.Resources, false);
            var p = new StackPanel(); chatPop.Box.Child = p;
            chatPopWho = new StackPanel { Orientation = Orientation.Horizontal, ClipToBounds = true }; p.Children.Add(chatPopWho);
            chatPopLines = new StackPanel { Margin = new Thickness(0, 10, 0, 0) }; p.Children.Add(chatPopLines);
            if (f != null)
            {
                chatPopIn = new TextBox { Style = (Style)win.FindResource("Input"), MaxLength = 2000, Margin = new Thickness(0, 12, 0, 0) }; AutomationProperties.SetName(chatPopIn, "Message"); p.Children.Add(chatPopIn);
                var help = TeamText("Enter sends and goes back to your game. Esc closes.", "Small", 8); help.FontSize = 11.5; Themed(help, TextBlock.ForegroundProperty, "Muted"); p.Children.Add(help);
            }
            chatPop.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; ChatPopClose(); }
                else if (e.Key == Key.Enter && chatPopIn != null) { e.Handled = true; string t = chatPopIn.Text, to = chatPopWith; ChatPopClose(); ChatSend(to, t); }
            };
            chatPop.Closed += (s, e) => { chatPop = null; chatPopLines = chatPopWho = null; chatPopIn = null; };
            chatPop.Show(); chatPop.Activate();
            if (!selfTest) SetForegroundWindow(new WindowInteropHelper(chatPop).Handle); // allowed, because you just pressed our keys
            ChatPopDraw(); ChatPopLoad();
            if (chatPopIn != null) chatPopIn.Focus();
        }

        void ChatPopLoad() { string id = chatPopWith; if (id != null) ChatLoad(id, () => { if (chatPopWith == id && chatPop != null) ChatRead(id); ChatPopDraw(); }); }

        void ChatPopClose()
        {
            var w = chatPop; if (w == null) return;
            bool active = w.IsActive; w.Close();
            if (active && !selfTest && chatBack != IntPtr.Zero) SetForegroundWindow(chatBack);
            chatBack = IntPtr.Zero;
        }

        void ChatPopDraw()
        {
            if (chatPop == null || chatPopLines == null) return;
            chatPopWho.Children.Clear(); chatPopLines.Children.Clear();
            var me = Friend(chatPopWith);
            if (me == null) { chatPopLines.Children.Add(TeamText("No friends here yet. Add someone in Quillion, on the Chat page.", "Small")); return; }
            foreach (var f in chatFriends.OrderByDescending(x => J.Str(x, "id") == chatPopWith).ThenByDescending(x => J.Num(J.Obj(x, "last"), "at")).Take(4))
            {
                string id = J.Str(f, "id"), name = J.Str(f, "name"); int n = (int)J.Num(f, "unread");
                var b = TeamButton((name.Length > 11 ? name.Substring(0, 10) + "…" : name) + (n > 0 ? "  " + n : ""), "Quiet", x => { chatPopWith = id; ChatPopDraw(); ChatPopLoad(); if (chatPopIn != null) chatPopIn.Focus(); });
                b.Margin = new Thickness(0, 0, 16, 0); if (id == chatPopWith) b.Tag = "on"; chatPopWho.Children.Add(b);
            }
            List<Dictionary<string, object>> l; chatMsgs.TryGetValue(chatPopWith, out l);
            if (l == null) { chatPopLines.Children.Add(TeamText("Loading...", "Small")); return; }
            if (l.Count == 0) chatPopLines.Children.Add(TeamText("Say hi to " + J.Str(me, "name") + ".", "Small"));
            foreach (var m in l.Skip(Math.Max(0, l.Count - 5)))
            {
                bool mine = J.Str(m, "by") != chatPopWith; var t = TeamText("", "Small", 3); t.FontSize = 13.5; t.MaxHeight = 58; t.TextTrimming = TextTrimming.CharacterEllipsis;
                var who = new System.Windows.Documents.Run((mine ? "You" : J.Str(me, "name")) + "  ") { FontWeight = FontWeights.SemiBold }; who.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, mine ? "Muted" : "AccentText");
                t.Inlines.Add(who); t.Inlines.Add(new System.Windows.Documents.Run(J.Yes(m, "gone") ? "Message deleted" : J.Str(m, "fail") != "" ? "Not sent: " + Stickers.Plain(J.Str(m, "text")) : Stickers.Plain(J.Str(m, "text")))); Themed(t, TextBlock.ForegroundProperty, "Text"); chatPopLines.Children.Add(t);
            }
        }

        // ------------------------------------------------------------ a new message, shown for a moment
        void ChatToast(Dictionary<string, object> f, string text)
        {
            if (S("chatToast", "1") != "1" || ChatStateWanted == "busy" || chatPop != null || win.IsActive && !selfTest) return;
            if (chatNews == null) { chatNews = new ChatPopWindow(win.Resources, true); chatNews.Closed += (s, e) => chatNews = null; }
            var words = new StackPanel { Margin = new Thickness(12, 0, 0, 0) }; words.Children.Add(TeamLine(J.Str(f, "name"), true));
            var t = TeamText(text.Replace("\n", " "), "Small", 1); t.MaxHeight = 36; t.TextTrimming = TextTrimming.CharacterEllipsis; Themed(t, TextBlock.ForegroundProperty, "Text"); words.Children.Add(t);
            var help = TeamText(ChatKeyName + " to answer", "Small", 4); help.FontSize = 11.5; Themed(help, TextBlock.ForegroundProperty, "Muted"); words.Children.Add(help);
            var d = new DockPanel(); var av = ChatAvatar(f, 36, null); DockPanel.SetDock(av, Dock.Left); d.Children.Add(av); d.Children.Add(words); chatNews.Box.Child = d;
            chatNews.Show();
            if (chatNewsEnd == null) { chatNewsEnd = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; chatNewsEnd.Tick += (s, e) => ChatNewsClose(); }
            chatNewsEnd.Stop(); chatNewsEnd.Start();
        }
        void ChatNewsClose() { if (chatNewsEnd != null) chatNewsEnd.Stop(); if (chatNews != null) chatNews.Close(); }
    }
}
