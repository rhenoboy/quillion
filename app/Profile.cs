// Quillion - Profile page (in the main menu): your name, avatar, banner, colour, status and bio on one card.
// Everything stays on this PC (settings.ini, avatar.png and banner.jpg in Quillion's own folder). Nothing is uploaded:
// you share the card yourself, as a picture. The card is built when you open the page and thrown away when you leave.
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
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Pulse
{
    public partial class PulseApp
    {
        const double PfWidth = 380;
        static readonly string[] PfColors = { "#6CB6FF", "#5FD08A", "#F5B84A", "#FF7A7A", "#FF9AC8", "#C79BFF", "#E8ECF1", "#4A5563" };
        static readonly string[][] PfBanners = { new[] { "Line", "Frame line" }, new[] { "Grid", "Grid" }, new[] { "Plain", "One colour" }, new[] { "Picture", "My picture" } };
        static string PfPicture { get { return System.IO.Path.Combine(Avatar.Dir, "banner.jpg"); } }
        static string PfGif { get { return System.IO.Path.Combine(Avatar.Dir, "banner.gif"); } }
        GifPlayer pfGif; ImageBrush pfGifBrush;

        Border pfCard; // null while the page is closed
        ImageSource pfBannerImg;
        DispatcherTimer pfSave;
        TextBlock pfSay;

        static string PfColor { get { string c = S("pfColor", PfColors[0]); return Regex.IsMatch(c, "^#[0-9A-Fa-f]{6}$") ? c : PfColors[0]; } }

        void WireProfile()
        {
            // the card stays in sight while you scroll through the choices
            var page = E<ScrollViewer>("PageProfile"); var left = E<StackPanel>("PfLeft"); var move = new TranslateTransform(); left.RenderTransform = move;
            // nothing moves while you are in a game or another window: that would only cost FPS
            Action rest = () => { bool quiet = win.WindowState == WindowState.Minimized || !win.IsActive; if (quiet == pfQuiet) return; PfRest(quiet); };
            if (!selfTest) { win.StateChanged += (o, e) => rest(); win.Activated += (o, e) => rest(); win.Deactivated += (o, e) => rest(); }
            E<Grid>("HomeYou").SizeChanged += (o, e) => HomeFit(e.NewSize.Width);
            page.ScrollChanged += (o, e) =>
            {
                double top = left.TranslatePoint(new Point(0, 0), (UIElement)page.Content).Y - move.Y, room = ((FrameworkElement)left.Parent).ActualHeight - left.DesiredSize.Height;
                move.Y = left.ActualWidth <= 0 || left.DesiredSize.Height + 16 > page.ViewportHeight ? 0 : Math.Max(0, Math.Min(room, page.VerticalOffset - top + 8));
            };
            Action open = () => E<RadioButton>("NavProfile").IsChecked = true;
            E<Border>("ProfileCard").MouseLeftButtonUp += (o, e) => open();
        }

        // ------------------------------------------------------------ opening and leaving
        void ShowProfile()
        {
            pfBannerImg = PfLoadBanner();
            var left = E<StackPanel>("PfLeft");
            left.Children.Clear();
            pfCard = new Border { Width = PfWidth, HorizontalAlignment = HorizontalAlignment.Left };
            left.Children.Add(pfCard);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
            row.Children.Add(TeamButton("Copy card", "Primary", b => PfCopy()));
            var save = TeamButton("Save as picture", "Ghost", b => PfSaveAs());
            save.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(save);
            left.Children.Add(row);
            pfSay = TeamText("Copy it and paste it in Discord with Ctrl+V.", "Small", 10);
            AutomationProperties.SetLiveSetting(pfSay, AutomationLiveSetting.Polite);
            left.Children.Add(pfSay);
            PfEditors();
            PfDraw();
        }

        void ProfileLeave()
        {
            PfFlush(); ChatSync();
            PfGifStop(); pfGifBrush = null;
            pfCard = null; pfBannerImg = null; pfSay = null;
            E<StackPanel>("PfLeft").Children.Clear();
            E<StackPanel>("PfEdit").Children.Clear();
        }

        /// Typing changes the card at once; the file is written when you pause.
        void PfSet(string key, string value)
        {
            Settings.SetMem(key, string.IsNullOrWhiteSpace(value) ? null : value);
            if (pfSave == null)
            {
                pfSave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                pfSave.Tick += (s, e) => PfFlush();
            }
            pfSave.Stop(); pfSave.Start();
            PfDraw();
        }
        void PfFlush() { if (pfSave == null || !pfSave.IsEnabled) return; pfSave.Stop(); if (!selfTest) Settings.Save(); }

        // ------------------------------------------------------------ what you can change
        void PfEditors()
        {
            var to = E<StackPanel>("PfEdit");
            to.Children.Clear();

            var who = PfSection(to, "About you");
            var name = PfField(who, "Name", S("avatarDisplay", ""), 24, false);
            name.TextChanged += (s, e) => { PfSet("avatarDisplay", name.Text.Trim()); PfNames(); };
            var status = PfField(who, "Status", S("pfStatus", ""), 40, false);
            status.TextChanged += (s, e) => { PfSet("pfStatus", status.Text.Trim()); PfNames(); };
            var plays = PfField(who, "Games you play", S("pfPlays", ""), 60, false);
            plays.TextChanged += (s, e) => PfSet("pfPlays", plays.Text.Trim());
            var bio = PfField(who, "Bio", S("pfBio", ""), 190, true);
            var left = TeamText("", "Small", 4);
            left.HorizontalAlignment = HorizontalAlignment.Right;
            Action count = () => left.Text = 190 - bio.Text.Length + " left";
            bio.TextChanged += (s, e) => { PfSet("pfBio", Regex.Replace(bio.Text, @"\s*[\r\n]+\s*", " ")); count(); }; // one line in the settings file
            count();
            who.Children.Add(left);

            PresenceCard(to);

            var look = PfSection(to, "Colour and banner");
            var colors = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var hex = new TextBox { Style = (Style)win.FindResource("Input"), MaxLength = 7, Width = 96, Text = PfColor, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(hex, "Own colour, like #6CB6FF");
            Action marks = () => { foreach (var b in colors.Children.OfType<Button>()) ((Border)b.Content).BorderBrush = string.Equals((string)b.Tag, PfColor, StringComparison.OrdinalIgnoreCase) ? (Brush)win.FindResource("Text") : Brushes.Transparent; };
            foreach (var c in PfColors)
            {
                string col = c;
                var b = new Button { Style = (Style)win.FindResource("Bare"), Tag = col, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                b.Content = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(2), Padding = new Thickness(3), Child = new Border { CornerRadius = new CornerRadius(6), Background = Brush(col) } };
                AutomationProperties.SetName(b, "Colour " + col);
                b.Click += (s, e) => hex.Text = col;
                colors.Children.Add(b);
            }
            hex.TextChanged += (s, e) => { if (Regex.IsMatch(hex.Text, "^#[0-9A-Fa-f]{6}$")) { PfSet("pfColor", hex.Text.ToUpperInvariant()); marks(); PfSide(); } };
            hex.Margin = new Thickness(6, 0, 0, 0);
            colors.Children.Add(hex);
            marks();
            look.Children.Add(colors);

            look.Children.Add(TeamText(ServerTag.On ? "Second colour, for the card itself" : "Second colour, for the card itself. Comes with the QLN tag, see Dress it up", "Small", 14));
            var twos = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var hex2 = new TextBox { Style = (Style)win.FindResource("Input"), MaxLength = 7, Width = 96, Text = S("pfColor2", ""), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            AutomationProperties.SetName(hex2, "Second colour, like #0A0A0C");
            Action marks2 = () => { foreach (var b in twos.Children.OfType<Button>()) ((Border)b.Content).BorderBrush = string.Equals((string)b.Tag, S("pfColor2", ""), StringComparison.OrdinalIgnoreCase) ? (Brush)win.FindResource("Text") : Brushes.Transparent; };
            foreach (var c in new[] { "", "#0A0A0C", "#FFFFFF", "#173049", "#4B1F2A", "#1F3A2C", "#3A2352", "#4A3512" })
            {
                string col = c;
                var b = new Button { Style = (Style)win.FindResource("Bare"), Tag = col, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
                var dot = new Border { CornerRadius = new CornerRadius(6), Background = col == "" ? Brushes.Transparent : Brush(col) }; if (col == "") dot.Child = new TextBlock { Text = "off", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                b.Content = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(2), Padding = new Thickness(3), Child = dot };
                AutomationProperties.SetName(b, col == "" ? "No second colour" : "Second colour " + col);
                b.Click += (s, e) => { hex2.Text = col; PfSet("pfColor2", col); marks2(); PfSide(); };
                twos.Children.Add(b);
            }
            hex2.TextChanged += (s, e) => { if (Regex.IsMatch(hex2.Text, "^#[0-9A-Fa-f]{6}$")) { PfSet("pfColor2", hex2.Text.ToUpperInvariant()); marks2(); PfSide(); } };
            twos.Children.Add(hex2); marks2(); look.Children.Add(twos); if (!ServerTag.On) { twos.IsEnabled = false; twos.Opacity = 0.45; }
            look.Children.Add(TeamText("Banner", "Small", 14));

            var banners = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            Action chosen = () => { foreach (var b in banners.Children.OfType<Button>()) b.Tag = AutomationProperties.GetHelpText(b) == S("pfBanner", "Line") ? "on" : null; };
            foreach (var x in PfBanners)
            {
                string id = x[0];
                var b = TeamButton(x[1], "Quiet", z =>
                {
                    if (id == "Picture" && !PfPickBanner()) return;
                    PfSet("pfBanner", id); PfFlush(); chosen();
                });
                AutomationProperties.SetHelpText(b, id);
                b.Margin = new Thickness(0, 0, 20, 0);
                banners.Children.Add(b);
            }
            chosen();
            look.Children.Add(banners);

            PfStyleEditors(to);

            var pc = PfSection(to, null);
            var words = new StackPanel();
            words.Children.Add(TeamLine("Show my PC on the card", true));
            words.Children.Add(TeamText("Adds your graphics card, processor and memory. Off unless you want it.", "Small", 2));
            var sw = new ToggleButton { Style = (Style)win.FindResource("Switch"), IsChecked = Settings.Get("pfPc") == "1" };
            AutomationProperties.SetName(sw, "Show my PC on the card");
            sw.Click += (s, e) => PfSet("pfPc", sw.IsChecked == true ? "1" : null);
            pc.Children.Add(TwoSides(words, sw));
        }

        StackPanel PfSection(Panel to, string title)
        {
            var p = new StackPanel();
            if (title != null) p.Children.Add(TeamText(title, "CardTitle"));
            to.Children.Add(new Border { Style = (Style)win.FindResource("Card"), Margin = new Thickness(0, 0, 0, 12), Child = p });
            return p;
        }

        TextBox PfField(Panel to, string label, string value, int max, bool tall)
        {
            to.Children.Add(TeamText(label, "Small", 12));
            var t = new TextBox { Style = (Style)win.FindResource(tall ? "InputArea" : "Input"), MaxLength = max, Text = value, Margin = new Thickness(0, 5, 0, 0) };
            if (tall) { t.TextWrapping = TextWrapping.Wrap; t.AcceptsReturn = true; t.MinHeight = 76; }
            AutomationProperties.SetName(t, label);
            to.Children.Add(t);
            return t;
        }

        /// The name and status also show in the menu.
        void PfNames()
        {
            string name = S("avatarDisplay", "Gamer");
            E<TextBlock>("SideName").Text = name;
            string ini = name.Substring(0, 1).ToUpperInvariant();
            foreach (var t in new[] { "SideAvatarIni", "GameAvatarIni", "SetAvatarIni" }) E<TextBlock>(t).Text = ini;
            if (curGame == null) E<TextBlock>("SideSub").Text = PfSideLine();
        }
        static string PfSideLine()
        {
            string st = S("pfStatus", ""), src = S("avatarSrc", "None");
            return st != "" ? st : src == "Roblox" || src == "Minecraft" ? src + " player" : "Your profile";
        }

        // ------------------------------------------------------------ banner picture
        bool PfPickBanner()
        {
            string file = Environment.GetEnvironmentVariable("QUILLION_BANNERFILE"); // tests can't use the Windows file window
            if (file == null)
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Choose a banner", Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|All files|*.*" };
                StartIn(dlg, "Pictures");
                if (dlg.ShowDialog(win) != true) return false;
                file = dlg.FileName;
            }
            try
            {
                if (new FileInfo(file).Length > 25L << 20) throw new Exception("it is bigger than 25 MB");
                // a small copy, so it keeps working when the original is moved
                var bi = new BitmapImage();
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; bi.DecodePixelWidth = (int)(PfWidth * 2); bi.UriSource = new Uri(file); bi.EndInit();
                var enc = new JpegBitmapEncoder { QualityLevel = 88 };
                enc.Frames.Add(BitmapFrame.Create(bi));
                using (var fs = File.Create(PfPicture + ".tmp")) enc.Save(fs);
                File.Delete(PfPicture); File.Move(PfPicture + ".tmp", PfPicture);
                Spare.Keep(PfPicture); Spare.Drop(PfGif);
                PfGifStop(); try { File.Delete(PfGif); } catch { }
                if (System.IO.Path.GetExtension(file).ToLowerInvariant() == ".gif") { File.Copy(file, PfGif, true); Spare.Keep(PfGif); }
                pfBannerImg = PfLoadBanner(); PfGifStart();
                return pfBannerImg != null;
            }
            catch (Exception ex) { PfTell("This picture can't be used: " + ex.Message, true); return false; }
        }

        /// Opens a file window in the folder of the person at the desk. Quillion can run as another (administrator) account,
        /// and then Windows would show the empty folders of that account, with your own files nowhere to be seen.
        static void StartIn(Microsoft.Win32.FileDialog dlg, string folder)
        {
            string mine = System.IO.Path.Combine(DeskUser.Profile, folder);
            if (Directory.Exists(mine)) dlg.InitialDirectory = mine;
            foreach (var f in new[] { "Desktop", "Downloads", "Pictures", "Documents" })
            {
                string p = System.IO.Path.Combine(DeskUser.Profile, f);
                if (DeskUser.IsOther && Directory.Exists(p)) dlg.CustomPlaces.Add(new Microsoft.Win32.FileDialogCustomPlace(p)); // on the left side of the window
            }
        }

        void PfGifStart()
        {
            PfGifStop();
            if (!Motion || pfCard == null && homeCard == null || S("pfBanner", "Line") != "Picture" || !File.Exists(PfGif)) return;
            try { pfGif = GifPlayer.Start(PfGif, (int)PfWidth, 128, win.Dispatcher, f => { if (pfGifBrush != null) pfGifBrush.ImageSource = f; }); pfGif.Pause(pfQuiet); } catch (Exception) { pfGif = null; } // the still picture stays
        }
        bool pfQuiet;
        void PfRest(bool quiet) { pfQuiet = quiet; if (pfGif != null) pfGif.Pause(quiet); if (pfCard != null) PfDraw(); HomeCard(); }
        void PfGifStop() { if (pfGif != null) { pfGif.Stop(); pfGif = null; } }

        static ImageSource PfLoadBanner()
        {
            try
            {
                Spare.Check(PfPicture); Spare.Check(PfGif);
                if (!File.Exists(PfPicture)) return null;
                var bi = new BitmapImage();
                using (var ms = new MemoryStream(File.ReadAllBytes(PfPicture))) { bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = ms; bi.EndInit(); }
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        // ------------------------------------------------------------ the card
        static TextBlock PfText(string text, double size, string color, bool bold, double top)
        {
            return new TextBlock { Text = text, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), FontSize = size, Foreground = Brush(color), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, top, 0, 0) };
        }

        /// The card has its own colours, so it looks the same in every style and for everyone you share it with.
        void PfDraw()
        {
            if (pfCard == null) return;
            var pc = Settings.Get("pfPc") != "1" ? null : new[] { "InfoGPU", "InfoCPU", "InfoRAM" }.Select(f => E<TextBlock>(f).Text.Trim()).Where(x => x.Length > 1).ToArray();
            PfPaint(pfCard, S("avatarDisplay", "Gamer"), S("pfStatus", ""), S("pfBio", ""), S("pfPlays", ""), PfColor, S("pfBanner", "Line"), avatarImg, pfBannerImg, pc, PfStyle.Mine, Motion && !pfQuiet);
            PfGifTo(pfCard);
        }
        void PfGifTo(Border card)
        {
            pfGifBrush = S("pfBanner", "Line") == "Picture" ? ((((Grid)card.Child).Children[0] as StackPanel).Children[0] as Border).Background as ImageBrush : null; // the GIF paints here
            if (pfGifBrush == null) PfGifStop(); else if (pfGif == null) PfGifStart(); else if (pfGif.Now != null) pfGifBrush.ImageSource = pfGif.Now;
        }

        /// Paints a card: yours, or that of a friend in the chat. Everything is plain text, whatever someone typed.
        void PfPaint(Border card, string name, string status, string bio, string plays, string color, string banner, ImageSource pic, ImageSource bannerPic, string[] pc, PfStyle look, bool moves, bool small = false)
        {
            Color col; if (!Theme.TryParse(color, out col)) col = Theme.C(PfColors[0]);
            if (name == "") name = "Gamer";
            const string ink = "#F2F4F7"; string soft = "#B9C1CC", mute = "#8A94A1";
            // with a second colour the card runs from the first to the second, always dark enough to read white letters on
            Color second = PfSecond(look, col), low; Brush back = Brush("#14171C"), ringBack = back;
            if (look.Color2 != "" && Theme.TryParse(look.Color2, out low))
            {
                Func<Color, Color> deep = x => { double light = (0.299 * x.R + 0.587 * x.G + 0.114 * x.B) / 255; return Theme.Lerp(x, Theme.C("#0B0D10"), Math.Min(0.9, 0.42 + light * 0.42)); };
                back = new LinearGradientBrush(deep(col), deep(low), 90); ringBack = new SolidColorBrush(deep(col)); soft = "#D6DBE2"; mute = "#B4BBC5";
            }

            var body = new StackPanel { Margin = new Thickness(22, 0, 22, 20) };
            var face = new Grid { Width = 92, Height = 92, Margin = new Thickness(-4, -48, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            face.Children.Add(new Ellipse { Fill = ringBack });
            face.Children.Add(new Ellipse { Margin = new Thickness(5), Fill = pic != null ? (Brush)new ImageBrush(pic) { Stretch = Stretch.UniformToFill } : new SolidColorBrush(Theme.Lerp(col, Colors.Black, 0.35)) });
            if (pic == null)
            {
                var ini = PfText(name.Substring(0, 1).ToUpperInvariant(), 36, ink, true, 0);
                ini.HorizontalAlignment = HorizontalAlignment.Center; ini.VerticalAlignment = VerticalAlignment.Center;
                face.Children.Add(ini);
            }
            var deco = PfDeco(look.Deco, 82, col, moves); if (deco != null) face.Children.Add(deco);
            body.Children.Add(face);
            body.Children.Add(PfNameBlock(name, look, small ? 22 : 25, col, look.Deco == "wings" || look.Deco == "spikes" ? 14 : 8, moves));
            if (status != "") { var t = PfText(status, 14, soft, false, 1); t.Foreground = new SolidColorBrush(PfReadable(col)); body.Children.Add(t); }
            if (bio != "") { var t = PfText(bio, 14, soft, false, 12); t.LineHeight = 21; body.Children.Add(t); }
            if (plays != "") { body.Children.Add(PfText("Plays", 12.5, mute, false, 14)); body.Children.Add(PfText(plays, 14, ink, false, 1)); }
            if (pc != null)
            {
                body.Children.Add(PfText("PC", 12.5, mute, false, 14));
                foreach (var x in pc) body.Children.Add(PfText(x, 14, ink, false, 1));
            }
            var brand = PfText("Quillion", 12.5, mute, false, 18);
            brand.HorizontalAlignment = HorizontalAlignment.Right;
            if (!small) body.Children.Add(brand);

            var all = new StackPanel();
            var top = PfBanner(col, banner, bannerPic); if (small) top.Height = 100;
            all.Children.Add(top);
            all.Children.Add(body);
            card.Background = back;
            card.CornerRadius = new CornerRadius(16);
            // effect and frame lie on top, so they never change the size of the card
            var layers = new Grid(); layers.Children.Add(all);
            if (look.Fx != "")
            {
                var over = new Canvas { IsHitTestVisible = false }; layers.Children.Add(over);
                over.SizeChanged += (s, e) => // made for the real height of this card
                {
                    over.Children.Clear(); over.Clip = new RectangleGeometry(new Rect(0, 0, over.ActualWidth, over.ActualHeight), 16, 16);
                    var fx = PfEffect(look.Fx, over.ActualWidth, over.ActualHeight, col, moves, 16); if (fx != null) over.Children.Add(fx);
                };
            }
            var frame = PfFrame(look.Frame, 16, 1, col, second, moves); if (frame != null) layers.Children.Add(frame);
            card.Child = layers;
        }

        /// A dark colour would disappear on the dark card, so the status gets a lighter version of it.
        static Color PfReadable(Color c) { double light = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255; return light > 0.55 ? c : Theme.Lerp(c, Colors.White, Math.Min(0.7, 0.75 - light)); }

        static Border PfBanner(Color col, string kind, ImageSource picture)
        {
            var top = new CornerRadius(16, 16, 0, 0);
            var b = new Border { Height = 128, CornerRadius = top, Background = new SolidColorBrush(col) };
            if (kind == "Picture" && picture != null) { b.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill }; return b; }
            var line = new SolidColorBrush(Theme.Lerp(col, Colors.Black, 0.62));
            if (kind == "Grid")
            {
                var g = new GeometryGroup();
                g.Children.Add(new LineGeometry(new Point(0, 0), new Point(0, 16))); g.Children.Add(new LineGeometry(new Point(0, 0), new Point(16, 0)));
                var tile = new DrawingBrush(new GeometryDrawing(null, new Pen(line, 1), g)) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 16, 16), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 16, 16), ViewboxUnits = BrushMappingMode.Absolute, Opacity = 0.35 };
                b.Child = new Border { CornerRadius = top, Background = tile };
            }
            else if (kind == "Line")
            {
                // the frame time line of Quillion: nervous on the left, calm on the right
                var p = new Polyline { Stroke = line, StrokeThickness = 3, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
                double[] y = { 60, 34, 78, 26, 70, 40, 82, 30, 64, 44, 58, 48, 54, 50, 52, 51, 51, 51, 51, 51 };
                for (int i = 0; i < y.Length; i++) p.Points.Add(new Point(i * PfWidth / (y.Length - 1), y[i]));
                b.Child = p;
            }
            return b;
        }

        // ------------------------------------------------------------ sharing
        BitmapSource PfRender()
        {
            pfCard.UpdateLayout();
            const double scale = 2; // exactly the card: a wing that sticks out must not move the rest
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawRectangle(new VisualBrush(pfCard) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, pfCard.ActualWidth, pfCard.ActualHeight) }, null, new Rect(0, 0, pfCard.ActualWidth, pfCard.ActualHeight));
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(pfCard.ActualWidth * scale), (int)Math.Ceiling(pfCard.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            return bmp;
        }
        void PfTiny(string dir, string name) { using (var fs = File.Create(System.IO.Path.Combine(dir, name + ".png"))) using (var ms = PfPng(PfRender())) ms.CopyTo(fs); }
        // ------------------------------------------------------------ only for --stresstest
        /// Does one random thing on the Profile page. Never the buttons that open a window, use the internet or the clipboard.
        string PfPoke(Random rnd)
        {
            var edit = E<StackPanel>("PfEdit"); int what = rnd.Next(100);
            if (what < 55)
            {
                var all = Below(edit).OfType<Button>().Where(b => b.IsEnabled && (b.Style == (Style)win.FindResource("Bare") || PfSets.Any(x => "Look " + x[0] == AutomationProperties.GetName(b)))).ToList();
                if (all.Count == 0) return "no buttons"; var pick = all[rnd.Next(all.Count)]; string name = AutomationProperties.GetName(pick);
                pick.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); return "click " + name;
            }
            if (what < 78)
            {
                var all = Below(edit).OfType<Button>().ToList(); if (all.Count == 0) return "no buttons"; var pick = all[rnd.Next(all.Count)];
                foreach (var ev in new[] { Mouse.MouseEnterEvent, Mouse.MouseLeaveEvent }) if (ev == Mouse.MouseEnterEvent || rnd.Next(3) > 0) pick.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = ev });
                return "hover " + AutomationProperties.GetName(pick);
            }
            if (what < 86) { PfSet("pfBanner", PfBanners[rnd.Next(PfBanners.Length)][0]); return "banner"; }
            if (what < 92) { var box = Below(edit).OfType<TextBox>().ToList(); if (box.Count > 0) box[rnd.Next(box.Count)].Text = new string("aW #<>\u00e9\u6f22 1"[rnd.Next(10)], rnd.Next(60)); return "type"; }
            if (what < 95) { PfRender(); return "picture of the card"; }
            if (what < 97) { PfRest(!pfQuiet); return "rest"; }
            E<ScrollViewer>("PageProfile").ScrollToVerticalOffset(rnd.Next(3000)); return "scroll Profile";
        }

        /// What the card costs: with everything moving, at rest, and on another page.
        void PfCost(StringBuilder sb)
        {
            Func<double, double> cpu = secs =>
            {
                var f = new DispatcherFrame(); var t = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(secs) }; t.Tick += (o, e) => { t.Stop(); f.Continue = false; };
                using (var p = Process.GetCurrentProcess()) { var a = p.TotalProcessorTime; var w = Stopwatch.StartNew(); t.Start(); Dispatcher.PushFrame(f); p.Refresh(); return (p.TotalProcessorTime - a).TotalSeconds / w.Elapsed.TotalSeconds / Environment.ProcessorCount * 100; }
            };
            Action<string, string, string> say = (name, deco, fx) =>
            {
                E<RadioButton>("NavProfile").IsChecked = true; Settings.SetMem("pfDeco", deco); Settings.SetMem("pfFx", fx); Settings.SetMem("pfName", "chrome"); Settings.SetMem("pfFrame", "chrome"); Settings.SetMem("pfBanner", "Picture"); PfRest(false); cpu(4);
                Trace("cost " + name); string dir = System.IO.Path.GetDirectoryName(traceFile), pic = "move_" + deco; PfTiny(dir, pic + "1"); sb.AppendLine("COST " + name + ": " + cpu(6).ToString("0.00") + "% moving, GIF frames " + (pfGif == null ? 0 : pfGif.Count)); PfTiny(dir, pic + "2");
            };
            say("crown + sparks", "crown", "sparks"); say("wings + petals", "wings", "petals"); say("blossom + sword", "blossom", "blade"); say("chrome + code", "chrome", "code");
            PfRest(true); cpu(1); sb.AppendLine("COST at rest: " + cpu(6).ToString("0.00") + "%"); PfRest(false);
            E<RadioButton>("NavDashboard").IsChecked = true; cpu(2); sb.AppendLine("COST Home with your card: " + cpu(6).ToString("0.00") + "%");
            GC.Collect(); GC.WaitForPendingFinalizers(); sb.AppendLine("COST managed memory left: " + Bytes(GC.GetTotalMemory(true)));
        }

        static MemoryStream PfPng(BitmapSource b) { var ms = new MemoryStream(); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(b)); enc.Save(ms); ms.Position = 0; return ms; }
        void PfTell(string text, bool bad) { if (pfSay == null) return; pfSay.Text = text; if (bad) pfSay.Foreground = Brush("#F5A524"); else Themed(pfSay, TextBlock.ForegroundProperty, "SubText"); }

        void PfCopy()
        {
            try
            {
                var b = PfRender();
                var d = new DataObject();
                d.SetData("PNG", PfPng(b)); // keeps the round corners in apps that know it
                d.SetImage(b);
                Clipboard.SetDataObject(d, true);
                PfTell("Copied. Paste it in Discord with Ctrl+V.", false);
            }
            catch { PfTell("Windows is busy with the clipboard. Try it again.", true); }
        }

        void PfSaveAs()
        {
            string file = Environment.GetEnvironmentVariable("QUILLION_CARDFILE"); // tests can't use the Windows file window
            if (file == null)
            {
                var dlg = new Microsoft.Win32.SaveFileDialog { Title = "Save your card", Filter = "Picture|*.png", FileName = "Quillion profile.png" };
                StartIn(dlg, "Pictures");
                if (dlg.ShowDialog(win) != true) return;
                file = dlg.FileName;
            }
            try { using (var fs = File.Create(file)) using (var ms = PfPng(PfRender())) ms.CopyTo(fs); PfTell("Saved as " + System.IO.Path.GetFileName(file) + ".", false); }
            catch (Exception ex) { PfTell("Could not save it: " + ex.Message, true); }
        }

        /// --profiletest without anything set: safe values. No file window, no plugins, Discord, log or music history of this person.
        void TestDefaults(string dir)
        {
            dir = System.IO.Path.GetFullPath(dir); Directory.CreateDirectory(dir); logDir = dir; logFile = System.IO.Path.Combine(dir, "activity.log");
            Action<string, string> def = (k, v) => { if (Environment.GetEnvironmentVariable(k) == null) Environment.SetEnvironmentVariable(k, v); };
            Func<string, string> sub = n => { string p = System.IO.Path.Combine(dir, n); Directory.CreateDirectory(p); return p; };
            foreach (var n in new[] { "face.png", "banner.jpg" }) // pretend pictures
            {
                string f = System.IO.Path.Combine(dir, n); if (File.Exists(f)) continue; bool face = n == "face.png"; int w = face ? 256 : 1200, h = face ? 256 : 400;
                var dv = new DrawingVisual(); using (var dc = dv.RenderOpen()) { dc.DrawRectangle(Brush("#101317"), null, new Rect(0, 0, w, h)); dc.DrawEllipse(Brush("#6CB6FF"), null, new Point(w / 2.0, h / 2.0), h / 3.0, h / 3.0); }
                var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(dv); BitmapEncoder enc = face ? (BitmapEncoder)new PngBitmapEncoder() : new JpegBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(b)); using (var fs = File.Create(f)) enc.Save(fs);
            }
            def("QUILLION_PLUGINDIR", sub("no-plugins")); def("QUILLION_PRESENCEDIR", sub("presence")); def("QUILLION_DISCORDPIPE", "quillion-test-");
            def("QUILLION_BANNERFILE", System.IO.Path.Combine(dir, "banner.jpg")); def("QUILLION_CARDFILE", System.IO.Path.Combine(dir, "card-out.png"));
            def("QUILLION_TESTPLUGIN", System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dist-plugins", "aimready.qln"));
        }

        /// Switching a tweak off gives back what was there. Only in a registry key of its own, that is gone afterwards.
        void UndoTest(Action<string, bool> ok)
        {
            const string sub = "Software\\QuillionTest", at = "HKCU\\" + sub;
            var t = new Tweak { Id = "undo_test", Cat = "Test", Test = () => Reg.IsDword(at, "num", 1), Apply = () => { Reg.SetDword(at, "num", 1); Reg.SetString(at, "text", "on"); Reg.SetString(at, "path", "on"); Reg.Remove(at, "gone"); Reg.SetDword(at, "extra", 5); },
                Revert = () => { Reg.SetDword(at, "num", 0); Reg.SetString(at, "text", "default"); Reg.Remove(at, "extra"); } };
            try
            {
                Reg.SetDword(at, "num", 7); Reg.SetString(at, "text", "mine = 1|2"); Reg.SetExpand(at, "path", "%TEMP%\\x"); Reg.SetDword(at, "gone", -3);
                t.TurnOn(); ok("undo: the tweak is on", t.IsOn && Reg.IsString(at, "text", "on"));
                t.TurnOff(); ok("undo: numbers and texts are back", Reg.IsDword(at, "num", 7) && Reg.IsString(at, "text", "mine = 1|2"));
                ok("undo: a path keeps its kind", Reg.IsString(at, "path", "%TEMP%\\x") && Reg.IsExpand(at, "path"));
                ok("undo: what was removed is back, what was added is gone", Reg.IsDword(at, "gone", -3) && Reg.Get(at, "extra") == null);
                ok("undo: nothing is left in the settings", Settings.Keys("was.undo_test.").Count == 0);
                t.TurnOn(); Undo.Forget("undo_test"); t.TurnOff(); ok("undo: not remembered (switched on by an older Quillion): the default", Reg.IsDword(at, "num", 0) && Reg.IsString(at, "text", "default"));
                Reg.SetDword(at, "num", 7); t.TurnOn(); Reg.SetDword(at, "num", 9); t.TurnOn(); t.TurnOff(); ok("undo: changed by something else meanwhile: the newest own value", Reg.IsDword(at, "num", 9));
            }
            finally { try { Reg.DeleteKey(at); } catch { } }
            ok("undo: no trace of the test", Reg.ValueNames(at).Length == 0);
        }

        // ------------------------------------------------------------ --profiletest <folder>: pretend person, pictures of the page
        void ProfileTest(string dir)
        {
            shotDir = dir;
            string look0 = Environment.GetEnvironmentVariable("QUILLION_DEMO") != null ? Environment.GetEnvironmentVariable("QUILLION_LOOK") : null;
            var rep = new StringBuilder();
            Action<string, bool> ok = (n, c) => rep.AppendLine((c ? "ok   " : "FAIL ") + n);
            Action<double> wait = sec => { var sw = Stopwatch.StartNew(); while (sw.Elapsed.TotalSeconds < sec || busy > 0 && sw.Elapsed.TotalSeconds < 30) { DoEvents(); System.Threading.Thread.Sleep(15); } };
            var page = E<ScrollViewer>("PageProfile");
            Func<string, TextBox> box = n => Below(page).OfType<TextBox>().First(t => AutomationProperties.GetName(t) == n);
            Action<string> click = n => { var b = Below(page).OfType<Button>().FirstOrDefault(x => x.Content as string == n || AutomationProperties.GetName(x) == n); if (b == null) { ok("button '" + n + "' is there", false); return; } b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); wait(0.2); };
            Action<string> go = p => { E<RadioButton>("Nav" + p).IsChecked = true; wait(0.5); };
            Func<string, bool> says = x => Below(pfCard).OfType<TextBlock>().Any(t => t.Text.Contains(x));
            try
            {
                foreach (var k in new[] { "avatarDisplay", "avatarSrc", "avatarName", "pfStatus", "pfBio", "pfPlays", "pfColor", "pfBanner", "pfPc" }) Settings.SetMem(k, null);
                LoadAvatarUi();
                win.WindowStartupLocation = WindowStartupLocation.Manual;
                win.Left = -30000; win.Top = -30000; win.ShowActivated = false; win.ShowInTaskbar = false;
                win.Width = 1260; win.Height = 900;
                win.Show();
                started = true;
                Initialize();
                wait(1.5);
                E<FrameworkElement>("MiniPlayer").MaxWidth = 0; // not the music of whoever runs the test
                E<TextBlock>("InfoDevice").Text = "Desktop"; E<TextBlock>("InfoOS").Text = "Windows 11"; E<TextBlock>("InfoGPU").Text = "GeForce RTX 4060"; E<TextBlock>("InfoCPU").Text = "Ryzen 5 7600"; E<TextBlock>("InfoRAM").Text = "16 GB";
                go("Profile"); Shot("pf_empty");
                ok("Profile is in the main menu", E<RadioButton>("GrpProfile").IsChecked == true && E<Border>("SubTabs").Visibility == Visibility.Collapsed);
                ok("starts empty", says("Gamer") && pfCard.ActualHeight > 200);
                box("Name").Text = "Milo"; box("Status").Text = "Ranked tonight, who joins?"; box("Games you play").Text = "Fortnite, Rocket League, Minecraft";
                box("Bio").Text = "Laptop player from the couch.\r\nLooking for a calm squad in the evening."; wait(0.3);
                ok("card follows what you type", says("Milo") && says("Ranked tonight") && says("couch. Looking"));
                ok("menu shows the name and status", E<TextBlock>("SideName").Text == "Milo" && E<TextBlock>("SideSub").Text.StartsWith(curGame != null ? "Playing" : "Ranked"));
                Shot("pf_line");
                string pic = System.IO.Path.Combine(dir, "face.png");
                if (File.Exists(pic)) { Avatar.SetCustom(pic); Settings.SetMem("avatarSrc", "Custom"); LoadAvatarUi(); wait(0.2); ok("avatar on the card", avatarImg != null); }
                Shot("pf_face");
                ok("name is asked once", Below(page).OfType<TextBox>().Count(t => t.IsVisible && t.Text == "Milo") == 1);
                click("Colour #F5B84A"); ok("colour", PfColor == "#F5B84A"); Shot("pf_gold");
                box("Own colour, like #6CB6FF").Text = "#zzz"; ok("odd colour is ignored", PfColor == "#F5B84A");
                click("Colour #C79BFF"); click("Grid"); ok("grid", S("pfBanner", "") == "Grid"); Shot("pf_grid");
                click("My picture"); ok("own banner", S("pfBanner", "") == "Picture" && pfBannerImg != null); click("Colour #6CB6FF"); Shot("pf_picture");
                go("Dashboard"); go("Profile"); ok("banner is still there after leaving", pfBannerImg != null);
                go("Dashboard"); File.Delete(PfPicture); go("Profile"); ok("a deleted banner comes back", pfBannerImg != null && File.Exists(PfPicture));
                var sw = Below(page).OfType<ToggleButton>().First(t => AutomationProperties.GetName(t) == "Show my PC on the card");
                ok("PC is off by default", !says("RTX")); sw.IsChecked = true; sw.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); wait(0.2); ok("PC can be shown", says("RTX 4060")); Shot("pf_pc");
                click("Save as picture"); string file = Environment.GetEnvironmentVariable("QUILLION_CARDFILE"); ok("card is saved", file != null && File.Exists(file) && new FileInfo(file).Length > 5000);
                box("Name").Text = ""; wait(0.2); ok("empty name is fine", says("Gamer")); box("Name").Text = new string('W', 24); box("Bio").Text = new string('m', 190); wait(0.3); Shot("pf_long");
                box("Name").Text = "Milo"; box("Bio").Text = "Laptop player from the couch. Looking for a calm squad in the evening.";
                click("None"); ok("None only removes the picture", avatarImg == null && says("Milo"));
                if (File.Exists(pic)) { Avatar.SetCustom(pic); Settings.SetMem("avatarSrc", "Custom"); LoadAvatarUi(); }
                { var ps = Below(page).OfType<ToggleButton>().First(b => AutomationProperties.GetName(b) == "Show Quillion on your Discord profile"); ps.IsChecked = true; ps.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); ok("Discord switch works on both pages", Settings.Get("presence") == "1" && E<ToggleButton>("PresenceToggle").IsChecked == true); { var mine = Below(page).OfType<TextBox>().First(t => AutomationProperties.GetName(t) == "Discord: second line"); ok("own Discord text can be written when it is on", mine.IsVisible); mine.Text = "Ranked tonight"; ok("and is kept", Settings.Get("presence2") == "Ranked tonight"); } ps.BringIntoView(); wait(0.3); Shot("pf_presence"); ps.IsChecked = false; ps.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); ok("and off again", Settings.Get("presence") == null && Presence.State == ""); }
                PluginsTest(dir, ok, wait);
                UndoTest(ok); LaptopKeeperTest(ok); go("Laptop"); Shot("laptop"); E<ScrollViewer>("PageLaptop").ScrollToBottom(); wait(0.3); Shot("laptop_more");
                go("Dashboard"); ok("Home shows your card, and no chat when you are not in it", homeCard != null && homeChat.Children.Count == 0); ok("nothing stays after leaving", pfCard == null && E<StackPanel>("PfLeft").Children.Count == 0); Shot("pf_dashboard");
                go("Settings"); Shot("pf_settings"); go("Profile"); ok("everything is still there", says("Milo") && says("RTX"));
                foreach (var vr in new[] { new[] { "Top", "Pop", "Ocean" }, new[] { "Compact", "Terminal", "Toxic" } })
                {
                    Settings.SetMem("layout", vr[0]); Settings.SetMem("look", vr[1]); Settings.SetMem("accent", vr[2]); ApplyLayout(); ThemeChanged();
                    go("Dashboard"); go("Profile"); Shot("pf_look_" + vr[1]);
                }
                if (look0 != null) { var lk = look0.Split(','); Settings.SetMem("look", lk[0]); Settings.SetMem("accent", lk[1]); ThemeChanged(); }
                // every look, and every single part once: nothing may fail or change the size of the card
                foreach (var k in new[] { "avatarSrc" }) Settings.SetMem(k, "Custom");
                if (File.Exists(pic)) { Avatar.SetCustom(pic); LoadAvatarUi(); }
                Settings.SetMem("pfBanner", "Line"); Settings.SetMem("pfPc", null); PfDraw(); pfCard.UpdateLayout(); double tall = pfCard.ActualHeight;
                foreach (var k in new[] { "tagOk", "tagAt", "tagId" }) Settings.SetMem(k, null); PfEditors(); ok("locked without the tag", !ServerTag.On);
                click("Look Owner"); click("Avatar decoration: Wings"); ok("a locked part does nothing and says why", S("pfDeco", "") == "" && PfStyle.Mine.Deco == "" && tagSay.Text.StartsWith("Wear the QLN tag"));
                Settings.SetMem("pfDeco", "wings"); PfEditors(); ok("an old look rests", PfStyle.Mine.Deco == "" && PfStyle.Saved.Deco == "wings" && tagSay.Text.StartsWith("Your look is saved")); var lockAt = Below(page).OfType<TextBlock>().First(t => t.Text == "Dress it up"); page.UpdateLayout(); page.ScrollToVerticalOffset(lockAt.TranslatePoint(new Point(0, 0), (UIElement)page.Content).Y - 20); wait(0.3); Shot("pf_locked");
                if (Environment.GetEnvironmentVariable("QUILLION_PANEL") != null) // with the pretend bot: one person with and one without the tag
                {
                    Action<string> ask = id => { Environment.SetEnvironmentVariable("QUILLION_DISCORDID", id); click("Check my tag"); var swT = Stopwatch.StartNew(); while (tagBusy && swT.Elapsed.TotalSeconds < 10) { DoEvents(); System.Threading.Thread.Sleep(15); } };
                    ask("100000000000000003"); ok("no tag: stays closed, says why", !ServerTag.On && tagSay.Text.Contains("QLN tag yet")); ask("x"); ok("no Discord: says to open it", tagSay.Text.StartsWith("Open the Discord app"));
                    ask("100000000000000001"); ok("with the tag: open, and the old look is back", ServerTag.On && PfStyle.Mine.Deco == "wings" && tagSay == null); Environment.SetEnvironmentVariable("QUILLION_DISCORDID", "100000000000000003"); TagCheck(false); { var swT = Stopwatch.StartNew(); while (tagBusy && swT.Elapsed.TotalSeconds < 10) { DoEvents(); System.Threading.Thread.Sleep(15); } }
                    ok("tag taken off: it rests again", !ServerTag.On && PfStyle.Mine.Deco == "" && S("pfDeco", "") == "wings");
                }
                Settings.SetMem("tagOk", "1"); Settings.SetMem("tagAt", (J.NowMs - 15 * 86400000.0).ToString("0", Inv)); ok("an old answer runs out", !ServerTag.On); Settings.SetMem("tagAt", J.NowMs.ToString("0", Inv)); PfEditors();
                foreach (var x in PfSets) { click("Look " + x[0]); page.ScrollToVerticalOffset(0); Shot("look_" + x[0]); PfTiny(dir, "card_" + x[0]); ok("look " + x[0], PfStyle.Mine.Deco == x[1] && pfCard.ActualHeight >= tall - 30 && pfCard.ActualHeight < tall + 40); }
                int parts = 0; foreach (var set in new[] { PfDecos, PfEffects, PfFrames, PfPlates, PfNameStyles }) foreach (var x in set) { string key = set == PfDecos ? "pfDeco" : set == PfEffects ? "pfFx" : set == PfFrames ? "pfFrame" : set == PfPlates ? "pfPlate" : "pfName"; Settings.SetMem(key, x[0] == "" ? null : x[0]); PfDraw(); PfSide(); pfCard.UpdateLayout(); parts++; }
                ok(parts + " parts are drawn", true);
                foreach (var x in PfDecos) { Settings.SetMem("pfDeco", x[0] == "" ? null : x[0]); PfDraw(); var shot = PfRender(); var px = new byte[4]; bool full = true; foreach (int at in new[] { 1, shot.PixelWidth - 3 }) { shot.CopyPixels(new Int32Rect(at, shot.PixelHeight / 2, 1, 1), px, 4, 0); full &= px[3] > 250; } if (!full) ok("the picture is exactly the card, with " + x[1], false); }
                ok("pictures have no empty edge", true); click("Look Owner"); ok("style text", PfStyle.Mine.ToString() == "crown.chrome.sparks.chrome.crown.0a0a0c" && PfStyle.Parse(PfStyle.Mine.ToString()).ToString() == PfStyle.Mine.ToString()); ok("odd style text is harmless", PfStyle.Parse("a.b").Deco == "" && PfStyle.Parse(null).Name == "");
                var dress = Below(page).OfType<TextBlock>().First(t => t.Text == "Dress it up"); page.ScrollToVerticalOffset(dress.TranslatePoint(new Point(0, 0), (UIElement)page.Content).Y - 20); wait(0.3); Shot("pf_tiles");
                foreach (var k in new[] { "pfDeco", "pfName", "pfFx", "pfFrame", "pfPlate", "pfColor2" }) Settings.SetMem(k, null); PfDraw(); PfSide();
                // separate overlays: two parts in one corner stand under each other, and none of them stays behind
                Action song = () => { musicTitleSong = "x"; musicPlaying = true; musicNowTitle = "Night Drive"; musicNowArtist = "Example Artist"; musicCoverImg = PfLoadBanner(); };
                foreach (var part in new[] { "Music", "Stats" }) { Settings.SetMem("ov" + part, "1"); Settings.SetMem("ov" + part + "At", "TopLeft"); }
                song(); OvPartsTick(); wait(1.2); song(); OvPartsTick();
                ok("two separate overlays", ovParts.Count == 2 && ovParts["Stats"].Top >= ovParts["Music"].Top + ovParts["Music"].ActualHeight);
                Action<Window, string> pic3 = (w, n) => { w.UpdateLayout(); var b = new RenderTargetBitmap((int)(w.ActualWidth * 3), (int)(w.ActualHeight * 3), 288, 288, PixelFormats.Pbgra32); b.Render(w); using (var fs = File.Create(System.IO.Path.Combine(dir, "ov_" + n + ".png"))) using (var ms = PfPng(b)) ms.CopyTo(fs); };
                foreach (var kv in ovParts) pic3(kv.Value, kv.Key);
                foreach (bool all in new[] { true, false }) // the normal overlay, with everything in it and with only the FPS
                {
                    var w = new OverlayWindow { Left = -3000, Top = -3000 }; w.SetLook(Theme.Acc1, null, false); w.UpdateView(120, null, 34, 61, all, false, null); if (all) w.SetMusic(musicCoverImg, musicNowTitle, musicNowArtist);
                    w.Show(); pic3(w, all ? "All" : "Fps"); w.Close();
                }
                musicPlaying = false; OvPartsTick(); ok("no music, no music overlay", ovParts.Count == 1);
                OvDragTest(ok, go, wait);
                foreach (var part in new[] { "Music", "Stats" }) Settings.SetMem("ov" + part + "At", null);
                OvPartsUpdate(); ok("overlays are gone", ovParts.Count == 0);
                go("Overlay"); page.UpdateLayout(); E<ScrollViewer>("PageOverlay").ScrollToVerticalOffset(330); wait(0.3); Shot("pf_overlays"); go("Discord"); Shot("pf_discord"); go("Profile");
                win.Width = win.MinWidth; wait(0.4); Shot("pf_small");
                if (look0 != null) // pictures of the other pages, without anything of the person at this PC
                {
                    var l = look0.Split(','); Settings.SetMem("look", l[0]); Settings.SetMem("accent", l[1]); Settings.SetMem("layout", l[2]); ApplyLayout(); ThemeChanged();
                    win.Width = 1260; go("Dashboard"); wait(60); Shot("demo_Home");
                    foreach (var p in new[] { "Performance", "Memory", "Cleanup", "Game", "Overlay", "Settings", "Profile", "Discord" }) { go(p); Shot("demo_" + p); }
                }
                // V2: menu positions + first run, the new Home, the intro. A method that throws is reported, never hidden.
                try { LayoutTests(); rep.Append(layoutTestReport); } catch (Exception ex) { rep.AppendLine("FAIL LayoutTests crashed: " + ex.Message); }
                try { HomeTests(); rep.Append(homeTestReport); } catch (Exception ex) { rep.AppendLine("FAIL HomeTests crashed: " + ex.Message); }
                try { XmasTests(rep); } catch (Exception ex) { rep.AppendLine("FAIL XmasTests crashed: " + ex.Message); }
                try { IntroTests(); rep.Append(introTestReport); } catch (Exception ex) { rep.AppendLine("FAIL IntroTests crashed: " + ex.Message); }
            }
            catch (Exception ex) { rep.AppendLine("FAIL " + ex); }
            ok("no errors in the window", uiErrors == 0);
            foreach (var e in uiErrorList) rep.AppendLine(e);
            File.WriteAllText(System.IO.Path.Combine(dir, "profile.txt"), rep.ToString());
            win.Close();
        }
    }
}
