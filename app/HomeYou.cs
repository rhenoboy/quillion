// Quillion - your card and your chat on the Home page. Only there while Home is open, so it costs nothing on other pages.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Pulse
{
    public partial class PulseApp
    {
        Border homeCard; StackPanel homeChat; // null while Home is closed

        void ShowHome()
        {
            HomeLeave();
            var box = E<Grid>("HomeYou");
            homeCard = new Border { Width = 296, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            var open = new Button { Style = (Style)win.FindResource("Bare"), Content = homeCard, ToolTip = "Change your profile", HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            AutomationProperties.SetName(open, "Your profile");
            open.Click += (s, e) => E<RadioButton>("NavProfile").IsChecked = true;
            homeChat = new StackPanel();
            if (box.RowDefinitions.Count == 0) for (int i = 0; i < 2; i++) box.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            box.Children.Add(open); box.Children.Add(homeChat);
            HomeFit(box.ActualWidth);
            HomeCard(); HomeChat();
        }

        void HomeLeave()
        {
            if (homeCard == null) return;
            if (pfCard == null) { PfGifStop(); pfGifBrush = null; pfBannerImg = null; }
            homeCard = null; homeChat = null;
            E<Grid>("HomeYou").Children.Clear();
        }

        /// Next to each other when there is room, else the chat goes under the card.
        void HomeFit(double width)
        {
            if (homeChat == null) return;
            bool wide = width >= 540;
            Grid.SetRow(homeChat, wide ? 0 : 1); homeChat.Margin = wide ? new Thickness(296 + 32, 0, 0, 0) : new Thickness(0, 28, 0, 0);
        }

        void HomeCard()
        {
            if (homeCard == null) return;
            bool own = S("pfBanner", "Line") == "Picture"; if (own && pfBannerImg == null) pfBannerImg = PfLoadBanner();
            PfPaint(homeCard, S("avatarDisplay", "Gamer"), S("pfStatus", ""), "", S("pfPlays", ""), PfColor, S("pfBanner", "Line"), avatarImg, pfBannerImg, null, PfStyle.Mine, Motion && !pfQuiet, true);
            PfGifTo(homeCard);
        }

        void HomeChat()
        {
            if (homeChat == null) return;
            homeChat.Children.Clear();
            if (!ChatSignedIn) return; // the chat is a closed test: who is not in it sees only the card
            Action<string> go = side => { ChatKeepDraft(); chatSide = side; E<RadioButton>("NavChat").IsChecked = true; };
            var head = TwoSides(TeamText("Chat", "H2"), TeamButton("Open chat", "Quiet", b => go(""))); head.Margin = new Thickness(0, 0, 0, 10);
            homeChat.Children.Add(head);
            foreach (var p in chatAsked.Take(2)) homeChat.Children.Add(ChatAskRow(p));
            var show = ChatSorted().Take(Math.Max(1, 4 - Math.Min(2, chatAsked.Count))).ToList();
            foreach (var f in show) homeChat.Children.Add(ChatFriendRow(f, true));
            if (chatFriends.Count > show.Count) homeChat.Children.Add(TeamText(chatFriends.Count - show.Count + " more in the chat", "Small", 6));
            if (chatFriends.Count + chatAsked.Count > 0) return;
            homeChat.Children.Add(TeamText(chatMe == null ? "Connecting..." : "No friends here yet.", "Small"));
            if (chatMe != null) { var add = TeamButton("Add a friend", "Ghost", b => go("add")); add.HorizontalAlignment = HorizontalAlignment.Left; add.Margin = new Thickness(0, 12, 0, 0); homeChat.Children.Add(add); }
        }
    }
}
