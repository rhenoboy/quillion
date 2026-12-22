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
            HbWire(); HbApply(); if (!xmasWired) XmasCard();
            HomeCard(); HomeChat(); HomeMusicBuild();
        }

        void HomeLeave()
        {
            HelloStop();
            if (homeCard == null) return;
            if (pfCard == null) { PfGifStop(); pfGifBrush = null; pfBannerImg = null; }
            homeCard = null; homeChat = null; hmBox = null;
            E<StackPanel>("HomeMusic").Children.Clear();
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

        // ------------------------------------------------------------ your music, under This PC
        Border hmBox, hmCover, hmBar; TextBlock hmTitle, hmArtist, hmPos, hmLen; Button hmPlay, hmStart; FrameworkElement hmControls; Slider hmVol; bool hmVolSync;

        void HomeMusicBuild()
        {
            var to = E<StackPanel>("HomeMusic"); to.Children.Clear();
            if (Settings.Get("homeMusic") == "0" || !HbOn("music")) return;
            var head = TwoSides(TeamText("Spotify", "H2"), TeamButton("Open", "Quiet", b => E<RadioButton>("NavMusic").IsChecked = true)); head.Margin = new Thickness(0, 0, 0, 12); to.Children.Add(head);
            hmBox = new Border { Style = (Style)win.FindResource("Card") }; to.Children.Add(hmBox);
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition());
            hmCover = new Border { Width = 88, Height = 88, CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Top, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Open Spotify in Quillion" };
            hmCover.MouseLeftButtonUp += (s, e) => E<RadioButton>("NavMusic").IsChecked = true; g.Children.Add(hmCover);
            var right = new StackPanel { Margin = new Thickness(16, 0, 0, 0) }; Grid.SetColumn(right, 1); g.Children.Add(right);
            hmTitle = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }; Themed(hmTitle, TextBlock.ForegroundProperty, "Text"); right.Children.Add(hmTitle);
            hmArtist = TeamText("", "Small", 2); hmArtist.TextTrimming = TextTrimming.CharacterEllipsis; hmArtist.TextWrapping = TextWrapping.NoWrap; right.Children.Add(hmArtist);
            // how far the song is
            var track = new Grid { Height = 4, Margin = new Thickness(0, 12, 0, 0) }; var back = new Border { CornerRadius = new CornerRadius(2) }; Themed(back, Border.BackgroundProperty, "Track"); track.Children.Add(back);
            hmBar = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }; Themed(hmBar, Border.BackgroundProperty, "Accent"); track.Children.Add(hmBar); right.Children.Add(track);
            var times = new Grid { Margin = new Thickness(0, 4, 0, 0) }; hmPos = TeamText("", "Small", 0); hmLen = TeamText("", "Small", 0); hmLen.HorizontalAlignment = HorizontalAlignment.Right; times.Children.Add(hmPos); times.Children.Add(hmLen); right.Children.Add(times);
            var row = new DockPanel { Margin = new Thickness(-8, 4, 0, 0), LastChildFill = true }; hmControls = row;
            Func<string, string, string, Button> media = (glyph, name, cmd) => { var b = new Button { Style = (Style)win.FindResource("Media"), Content = glyph, ToolTip = name }; AutomationProperties.SetName(b, name); b.Click += (s, e) => MusicCmd(cmd); DockPanel.SetDock(b, Dock.Left); row.Children.Add(b); return b; };
            media("\uE892", "Previous", "prev"); hmPlay = media("\uE768", "Play or pause", "play"); hmPlay.FontSize = 20; media("\uE893", "Next", "next");
            hmVol = new Slider { Style = (Style)win.FindResource("Slim"), Minimum = 0, Maximum = 100, Value = 100, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), MinWidth = 60, ToolTip = "Spotify volume (only Spotify)" };
            AutomationProperties.SetName(hmVol, "Spotify volume"); hmVol.ValueChanged += (s, e) => { if (!hmVolSync) E<Slider>("MusicVol").Value = hmVol.Value; }; // the Spotify page does the rest
            var vi = new TextBlock { Text = "\uE767", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) }; Themed(vi, TextBlock.ForegroundProperty, "Muted"); DockPanel.SetDock(vi, Dock.Left); row.Children.Add(vi);
            row.Children.Add(hmVol); right.Children.Add(row);
            hmStart = TeamButton("Start Spotify", "Ghost", b => { if (Spotify.Installed) MusicStartHidden(); else E<Button>("BtnMusicStart").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); MusicSoon(); });
            hmStart.HorizontalAlignment = HorizontalAlignment.Left; hmStart.Margin = new Thickness(0, 12, 0, 0); right.Children.Add(hmStart);
            hmBox.Child = g; HomeMusicUi();
        }

        void HomeMusicUi()
        {
            if (hmBox == null) return;
            bool installed = Spotify.Installed, song = musicSes != null || musicTitleSong != null;
            var cover = E<Border>("MiniCover").Background; // the mini player already has the cover
            hmCover.Background = song && cover is ImageBrush ? cover : (Brush)win.FindResource("Inset");
            hmCover.Child = song && cover is ImageBrush ? null : new TextBlock { Text = "\uE8D6", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 30, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)win.FindResource("Muted") };
            if (!installed) { hmTitle.Text = "Spotify is not installed"; hmArtist.Text = "Install it, then you control it from here."; hmStart.Content = "Get Spotify"; }
            else if (!musicRunning) { hmTitle.Text = "Spotify is off"; hmArtist.Text = "Start it without a window, just the music."; hmStart.Content = "Start Spotify"; }
            else if (!song) { hmTitle.Text = "Press play"; hmArtist.Text = "Go on where you left off."; }
            else { hmTitle.Text = E<TextBlock>("MusicTitle").Text; hmArtist.Text = E<TextBlock>("MusicArtist").Text; }
            hmStart.Visibility = installed && musicRunning ? Visibility.Collapsed : Visibility.Visible;
            hmControls.Visibility = installed && musicRunning ? Visibility.Visible : Visibility.Collapsed;
            hmPlay.Content = musicPlaying ? "\uE769" : "\uE768";
            double pos = 0, len = 0; bool known = true;
            if (musicSes != null) { len = musicLen; pos = Math.Min(len, musicPosBase + (musicPlaying ? (DateTime.Now - musicPosTime).TotalSeconds : 0)); }
            else if (musicTitleSong != null) { len = musicTitleLen; pos = MusicTitlePos(); known = musicTitleStartKnown && len > 0; }
            var track = (FrameworkElement)hmBar.Parent; double w = track.ActualWidth;
            hmBar.Width = song && known && len > 0 && w > 0 ? Math.Max(0, Math.Min(w, w * pos / len)) : 0;
            hmPos.Text = song ? (known ? Clock(pos) : "--:--") : ""; hmLen.Text = song && len > 0 ? Clock(len) : "";
            if (musicTick % 3 == 1 && musicRunning) { hmVolSync = true; hmVol.Value = E<Slider>("MusicVol").Value; hmVolSync = false; }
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
