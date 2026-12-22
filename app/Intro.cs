// Quillion V2 - the intro: it says hello, then you zoom into the app. Also the shared cover layer for the first-start screens.
using System;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Pulse
{
    /// The words of the hello. Pure text, so a test can check every hour.
    public static class Greeting
    {
        static readonly string[] Days = { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
        static readonly string[] Months = { "January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December" };

        /// "Good morning, Milo."  At night: "Still up, Milo?"  No name: "Good morning."
        public static string Hello(int hour, string name)
        {
            string g, end = ".";
            if (hour >= 5 && hour <= 11) g = "Good morning";
            else if (hour >= 12 && hour <= 17) g = "Good afternoon";
            else if (hour >= 18 && hour <= 23) g = "Good evening";
            else { g = "Still up"; end = "?"; }
            string n = CleanName(name);
            if (n.Length == 0) return g + end;
            return g + ", " + n + end;
        }

        /// "Tuesday 22 December"
        public static string DateLine(DateTime now)
        {
            return Days[(int)now.DayOfWeek] + " " + now.Day + " " + Months[now.Month - 1];
        }

        /// No control characters, no spaces around it, 24 characters at most.
        public static string CleanName(string name)
        {
            if (name == null) return "";
            var sb = new StringBuilder();
            foreach (char c in name) if (!char.IsControl(c)) sb.Append(c);
            string n = sb.ToString().Trim();
            if (n.Length > 24) n = n.Substring(0, 24).TrimEnd();
            return n;
        }
    }

    public partial class PulseApp
    {
        // ------------------------------------------------------------ the cover layer (intro and first start)
        Grid ovHost;       // the grid that holds the app and the cover while the cover is there
        UIElement ovRoot;  // the app itself

        /// Puts one ink-coloured layer over the whole window. Returns null when it cannot (then nothing was changed).
        Grid OverlayOpen()
        {
            if (ovHost != null || win == null) return null;
            var root = win.Content as UIElement;
            if (root == null) return null;
            var host = new Grid();
            var cover = new Grid { Background = CB(Theme.C("#101317")) };
            try
            {
                win.Content = null;
                host.Children.Add(root);
                host.Children.Add(cover);
                win.Content = host;
            }
            catch
            {
                try { host.Children.Clear(); win.Content = root; } catch { }
                return null;
            }
            ovHost = host; ovRoot = root;
            return cover;
        }

        /// Takes the layer away and gives the window its normal content back. Safe to call twice.
        void OverlayClose()
        {
            var host = ovHost; var root = ovRoot;
            ovHost = null; ovRoot = null;
            if (host == null || root == null) return;
            try
            {
                host.Children.Clear();
                if (ReferenceEquals(win.Content, host)) win.Content = null;
                win.Content = root;
            }
            catch { }
            // putting the content back drops the keyboard focus: give it back to the window (the wallpaper video is untouched, it has UnloadedBehavior=Manual)
            try
            {
                win.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
                {
                    try { if (win.IsActive && ovHost == null && !win.IsKeyboardFocusWithin) { if (!win.Focus()) Keyboard.Focus(win); } } catch { }
                }));
            }
            catch { }
        }

        /// The name for the hello: the raw setting. "Gamer" is only the placeholder of the profile card, so no name set means no name in the hello.
        string HelloName()
        {
            return Settings.Get("avatarDisplay") ?? "";
        }

        // ------------------------------------------------------------ the intro
        static DoubleAnimation Fade(double from, double to, double begin, double seconds)
        {
            return new DoubleAnimation(from, to, new Duration(TimeSpan.FromSeconds(seconds))) { BeginTime = TimeSpan.FromSeconds(begin) };
        }

        /// A calm zoom: the words of the hello appear one by one, then the app grows from far away. About 4.5 seconds.
        /// A click or Escape ends it at once. It does nothing when animations are off or the intro is switched off.
        /// afterLoad: the layer is there at once, but the words wait for the work that is already in line (the startup load), so nothing stands still halfway.
        void StartIntro(bool afterLoad = false)
        {
            if (!Motion || S("introOn", "1") == "0" || win == null || ovHost != null) return;
            bool done = false;
            Action finish = null;
            KeyEventHandler keyH = null;
            DispatcherTimer guard = null;
            Grid cover = null;
            ScaleTransform zoom = null;
            UIElement root = null;
            Transform oldTransform = null;
            Point oldOrigin = new Point(0, 0);
            CacheMode oldCache = null; BitmapScalingMode oldScaling = BitmapScalingMode.Unspecified;
            bool wasEnabled = true;
            EventHandler closedH = null;
            finish = delegate
            {
                if (done) return;
                done = true;
                try { if (keyH != null) win.PreviewKeyDown -= keyH; } catch { }
                try { if (closedH != null) win.Closed -= closedH; } catch { }
                try { if (guard != null) guard.Stop(); } catch { }
                try
                {
                    if (zoom != null) { zoom.BeginAnimation(ScaleTransform.ScaleXProperty, null); zoom.BeginAnimation(ScaleTransform.ScaleYProperty, null); }
                    if (cover != null) cover.BeginAnimation(UIElement.OpacityProperty, null);
                }
                catch { }
                try { if (root != null) { root.RenderTransform = oldTransform; root.RenderTransformOrigin = oldOrigin; root.CacheMode = oldCache; RenderOptions.SetBitmapScalingMode(root, oldScaling); } } catch { }
                try { var fe = root as UIElement; if (fe != null) fe.IsEnabled = wasEnabled; } catch { } // before the layer goes, so the app is never left switched off
                OverlayClose();
            };
            try
            {
                cover = OverlayOpen();
                if (cover == null) return;
                root = ovRoot;
                wasEnabled = root.IsEnabled;
                root.IsEnabled = false; // no key can reach the app while the intro plays (Escape, a click and the guard still end it)
                closedH = delegate { finish(); };
                win.Closed += closedH;
                oldTransform = root.RenderTransform; oldOrigin = root.RenderTransformOrigin; oldCache = root.CacheMode; oldScaling = RenderOptions.GetBitmapScalingMode(root);

                // a click or Escape ends it at once, also while it still waits
                cover.MouseDown += delegate { finish(); };
                keyH = delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) { e.Handled = true; finish(); } };
                win.PreviewKeyDown += keyH;

                Action play = delegate
                {
                if (done) return;
                try {
                // the words
                string hello = Greeting.Hello(DateTime.Now.Hour, HelloName());
                string[] words = hello.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var textLayer = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
                var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                for (int i = 0; i < words.Length; i++)
                {
                    var tb = new TextBlock { Text = words[i], FontSize = 46, FontWeight = FontWeights.SemiBold, Foreground = CB(Theme.C("#EEF1F5")), Margin = new Thickness(i == 0 ? 0 : 14, 0, 0, 0), Opacity = 0 };
                    tb.SetResourceReference(TextBlock.FontFamilyProperty, "HeadFont");
                    var tt = new TranslateTransform(0, 12);
                    tb.RenderTransform = tt;
                    double at = 0.3 + 0.26 * i;
                    tb.BeginAnimation(UIElement.OpacityProperty, Fade(0, 1, at, 0.7));
                    tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, new Duration(TimeSpan.FromSeconds(0.7))) { BeginTime = TimeSpan.FromSeconds(at), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                    line.Children.Add(tb);
                }
                var box = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = line, Margin = new Thickness(40, 0, 40, 0) };
                textLayer.Children.Add(box);
                var date = new TextBlock { Text = Greeting.DateLine(DateTime.Now), FontSize = 17, Foreground = CB(Theme.C("#8B96A5")), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0), Opacity = 0 };
                date.SetResourceReference(TextBlock.FontFamilyProperty, "BodyFont");
                date.BeginAnimation(UIElement.OpacityProperty, Fade(0, 1, 0.3 + 0.26 * words.Length + 0.2, 0.7));
                textLayer.Children.Add(date);
                textLayer.BeginAnimation(UIElement.OpacityProperty, Fade(1, 0, 2.5, 0.5));
                cover.Children.Add(textLayer);

                // the app grows from far away while the cover goes
                zoom = new ScaleTransform(0.14, 0.14);
                root.RenderTransformOrigin = new Point(0.5, 0.5);
                root.RenderTransform = zoom;
                // Quillion draws without the graphics card to save memory: then the app is drawn once, and only that picture grows
                root.CacheMode = new BitmapCache(1); RenderOptions.SetBitmapScalingMode(root, BitmapScalingMode.LowQuality);
                var ease = new QuinticEase { EasingMode = EasingMode.EaseInOut };
                var grow = new DoubleAnimation(0.14, 1, new Duration(TimeSpan.FromSeconds(1.9))) { BeginTime = TimeSpan.FromSeconds(2.6), EasingFunction = ease };
                var growY = new DoubleAnimation(0.14, 1, new Duration(TimeSpan.FromSeconds(1.9))) { BeginTime = TimeSpan.FromSeconds(2.6), EasingFunction = ease };
                grow.Completed += delegate { finish(); };
                cover.BeginAnimation(UIElement.OpacityProperty, Fade(1, 0, 2.75, 0.6)); // gone before the app gets big: two full layers at once is what costs frames

                guard = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
                guard.Tick += delegate { finish(); };
                guard.Start();

                zoom.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
                zoom.BeginAnimation(ScaleTransform.ScaleYProperty, growY);
                } catch { finish(); }
                };
                if (afterLoad) win.Dispatcher.BeginInvoke(DispatcherPriority.Background, play); else play();
            }
            catch { finish(); }
        }

        // ------------------------------------------------------------ tests
        /// The same checks, with the result put in introTestReport.
        string introTestReport = "";
        void IntroTests()
        {
            var rep = new StringBuilder();
            IntroTests(delegate(string n, bool c) { rep.AppendLine((c ? "ok   " : "FAIL ") + n); });
            introTestReport = rep.ToString();
        }

        /// Part of --profiletest: call ok(what, worked) for each check.
        void IntroTests(Action<string, bool> ok)
        {
            try
            {
                var want = new string[24];
                for (int h = 0; h < 24; h++) want[h] = h < 5 ? "Still up" : h < 12 ? "Good morning" : h < 18 ? "Good afternoon" : "Good evening";
                bool all = true, allName = true;
                for (int h = 0; h < 24; h++)
                {
                    string end = want[h] == "Still up" ? "?" : ".";
                    all &= Greeting.Hello(h, "") == want[h] + end;
                    allName &= Greeting.Hello(h, "Milo") == want[h] + ", Milo" + end;
                }
                ok("intro: the right words at every hour", all);
                ok("intro: the name is in every hello", allName);
                ok("intro: morning with a name", Greeting.Hello(9, "Milo") == "Good morning, Milo.");
                ok("intro: night asks", Greeting.Hello(2, "Milo") == "Still up, Milo?" && Greeting.Hello(2, null) == "Still up?");
                ok("intro: edges of the hours", Greeting.Hello(4, "") == "Still up?" && Greeting.Hello(5, "") == "Good morning." && Greeting.Hello(11, "") == "Good morning." && Greeting.Hello(12, "") == "Good afternoon." && Greeting.Hello(17, "") == "Good afternoon." && Greeting.Hello(18, "") == "Good evening." && Greeting.Hello(23, "") == "Good evening.");
                ok("intro: no name, spaces or null", Greeting.Hello(9, null) == "Good morning." && Greeting.Hello(9, "") == "Good morning." && Greeting.Hello(9, "   ") == "Good morning.");
                ok("intro: name is trimmed", Greeting.Hello(9, "  Milo  ") == "Good morning, Milo.");
                ok("intro: long name is cut at 24", Greeting.Hello(9, new string('W', 40)) == "Good morning, " + new string('W', 24) + ".");
                ok("intro: a date line", Greeting.DateLine(new DateTime(2026, 12, 22)) == "Tuesday 22 December");
                if (!Motion)
                {
                    object before = win.Content;
                    StartIntro();
                    ok("intro: does nothing when animations are off", ovHost == null && ReferenceEquals(win.Content, before));
                }
            }
            catch (Exception ex) { ok("intro: tests ran without an error " + ex.Message, false); }
            CoverTests(ok);
            LookTests(ok);
        }

        // ------------------------------------------------------------ pictures of the first run screens and the intro
        static void Kids<T>(DependencyObject o, System.Collections.Generic.List<T> into) where T : DependencyObject
        {
            if (o == null) return;
            int n = VisualTreeHelper.GetChildrenCount(o);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(o, i);
                var t = c as T; if (t != null) into.Add(t);
                Kids(c, into);
            }
        }

        /// A picture of the whole window, with the cover layer on it (Shot only takes the app itself).
        void ShotWin(string name)
        {
            DoEvents();
            var fe = win.Content as FrameworkElement;
            fe.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)fe.ActualWidth, (int)fe.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(fe);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = System.IO.File.Create(System.IO.Path.Combine(shotDir, name + ".png"))) enc.Save(fs);
        }

        /// Presses a button found by its automation name (the same click as the mouse gives). Returns false when there is none with that name.
        bool Press(DependencyObject where, string name)
        {
            var all = new System.Collections.Generic.List<Button>();
            Kids(where, all);
            foreach (var b in all)
            {
                if (b.IsVisible && System.Windows.Automation.AutomationProperties.GetName(b) == name)
                {
                    b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    return true;
                }
            }
            return false;
        }

        void Pause(double sec)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < sec) { DoEvents(); Thread.Sleep(15); }
        }

        void LookTests(Action<string, bool> ok)
        {
            string anim0 = Settings.Get("anim"), intro0 = Settings.Get("introOn"), lay0 = Settings.Get("layout"), acc0 = Settings.Get("accent"), name0 = Settings.Get("avatarDisplay"), look0 = Settings.Get("look"), corners0 = Settings.Get("corners"), done0 = Settings.Get("setupDone");
            bool ex0 = Settings.Existed;
            double w0 = win.Width, h0 = win.Height;
            try
            {
                motionForTest = true; Settings.SetMem("anim", "1"); Settings.SetMem("introOn", "1");
                Settings.SetMem("look", null); Settings.SetMem("corners", null); ApplyLook(); // a new person has the normal look
                win.Width = 1260; win.Height = 900; Pause(0.2);
                var root = win.Content as UIElement;

                // ---- first run, the long way: every screen, Back, a name, Finish
                Settings.SetMem("layout", "Sidebar"); Settings.SetMem("accent", "Sky"); Settings.SetMem("avatarDisplay", null); ApplyLayout(); ApplyLook();
                Settings.Existed = false; Settings.SetMem("setupDone", null);
                ok("look: a fresh profile needs the first run", FirstRunNeeded());
                int doneCount = 0;
                ShowFirstRun(delegate { FirstRunDone(); doneCount++; });
                Pause(0.5);
                var cover = ovHost.Children[1] as Grid;
                ShotWin("fr_1_welcome");
                ok("look: Next is pressed on the welcome screen", Press(cover, "Next"));
                Pause(0.5); ShotWin("fr_2_menu");
                bool top = Press(cover, "Top bar"); Pause(0.5);
                ok("look: a menu tile can be pressed", top && S("layout", "") == "Top" && layoutMode == "Top");
                ShotWin("fr_2_menu_top");
                Press(cover, "Next"); Pause(0.5); ShotWin("fr_3_colour");
                string pickName = Theme.Accents[Theme.Accents.Length > 3 ? 3 : 0].Name;
                bool col = Press(cover, "Colour " + pickName); Pause(0.3);
                ok("look: a colour can be pressed", col && S("accent", "") == pickName);
                ShotWin("fr_3_colour_picked");
                win.Width = win.MinWidth; win.Height = win.MinHeight; Pause(0.4); ShotWin("fr_3_colour_smallest_window");
                win.Width = 1260; win.Height = 900; Pause(0.3);
                Press(cover, "Next"); Pause(0.5); ShotWin("fr_4_christmas");
                ok("look: a Christmas style can be pressed", Press(cover, "Christmas Classic") && XmasOn && xmasDecor != null); Pause(0.3); ShotWin("fr_4_christmas_on"); Press(cover, "Christmas No Christmas"); ok("look: and No Christmas takes it away", !XmasOn && xmasDecor == null);
                Press(cover, "Next"); Pause(0.5); ShotWin("fr_4_name_empty");
                var boxes = new System.Collections.Generic.List<TextBox>(); Kids(cover, boxes);
                ok("look: the name box is there", boxes.Count == 1);
                boxes[0].Text = "Milo"; Pause(0.2); ShotWin("fr_4_name");
                Press(cover, "Back"); Press(cover, "Back"); Pause(0.4);
                ok("look: Back goes to the colours and keeps the colour", S("accent", "") == pickName);
                Press(cover, "Next"); Press(cover, "Next"); Pause(0.4);
                boxes.Clear(); Kids(cover, boxes);
                ok("look: the name is still there after Back and Next", boxes.Count == 1 && boxes[0].Text == "Milo");
                ok("look: Finish is pressed", Press(cover, "Finish"));
                Pause(0.3);
                ok("look: done ran once and the layer is gone", doneCount == 1 && ovHost == null && root.IsEnabled && ReferenceEquals(win.Content, root));
                ok("look: layout, colour and name were kept", S("layout", "") == "Top" && S("accent", "") == pickName && S("avatarDisplay", "") == "Milo" && S("setupDone", "") == "1");
                Pause(0.3); Shot("fr_5_home_after");

                // ---- first run, Skip: the defaults come back
                Settings.SetMem("layout", "Sidebar"); Settings.SetMem("accent", "Sky"); Settings.SetMem("avatarDisplay", null);
                ApplyLayout(); ApplyLook();
                Settings.SetMem("setupDone", "0");
                doneCount = 0;
                ShowFirstRun(delegate { FirstRunDone(); doneCount++; });
                Pause(0.4); cover = ovHost.Children[1] as Grid;
                Press(cover, "Next"); Pause(0.3); Press(cover, "Right side"); Pause(0.3);
                ShotWin("fr_6_menu_right");
                ok("look: Skip is pressed", Press(cover, "Skip and use the defaults"));
                Pause(0.3);
                ok("look: Skip gives back the defaults, done ran once", doneCount == 1 && ovHost == null && S("layout", "") == "Sidebar" && S("accent", "") == "Sky" && layoutMode == "Sidebar");

                // ---- the intro with motion, pictures at 0.5 / 1.5 / 3 / 4 seconds
                Settings.SetMem("avatarDisplay", "Milo"); ApplyLayout(); ApplyLook(); ShowPage("Dashboard"); Pause(0.4);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                StartIntro();
                ok("look: the intro starts", ovHost != null);
                foreach (double at in new[] { 0.5, 1.5, 3.0, 3.4, 3.7, 4.0 })
                {
                    while (sw.Elapsed.TotalSeconds < at) { DoEvents(); Thread.Sleep(10); }
                    ShotWin("intro_" + at.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture).Replace(".", "_") + "s");
                }
                while (ovHost != null && sw.Elapsed.TotalSeconds < 9) { DoEvents(); Thread.Sleep(15); }
                ok("look: the intro ends by itself (" + sw.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s)", ovHost == null && sw.Elapsed.TotalSeconds < 8);
                ok("look: after the intro the app is normal and clickable", ReferenceEquals(win.Content, root) && root.IsEnabled && root.RenderTransform != null && (root.RenderTransform == Transform.Identity || root.RenderTransform.Value.IsIdentity));
                Pause(0.3); Shot("intro_end_home");
                var setBtn = E<RadioButton>("GrpSettings"); var homeBtn = E<RadioButton>("GrpHome");
                setBtn.IsChecked = true;
                Pause(0.4);
                ok("look: a menu click works after the intro", curPage != null && curPage != "Dashboard");
                homeBtn.IsChecked = true; Pause(0.3);

                // ---- the intro ended by a click
                sw.Restart();
                StartIntro();
                while (sw.Elapsed.TotalSeconds < 0.9) { DoEvents(); Thread.Sleep(10); }
                ShotWin("intro_click_0_9s");
                var cv = ovHost != null ? ovHost.Children[1] as Grid : null;
                if (cv != null) cv.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseDownEvent, Source = cv });
                Pause(0.3);
                ok("look: a click ends the intro and the app is back", ovHost == null && ReferenceEquals(win.Content, root) && root.IsEnabled && root.RenderTransform.Value.IsIdentity);
                Shot("intro_click_home");
            }
            catch (Exception ex) { ok("look: tests ran without an error " + ex.GetType().Name + " " + ex.Message, false); }
            finally
            {
                motionForTest = false;
                try { OverlayClose(); } catch { }
                Settings.Existed = ex0;
                Settings.SetMem("anim", anim0); Settings.SetMem("introOn", intro0); Settings.SetMem("layout", lay0); Settings.SetMem("accent", acc0); Settings.SetMem("avatarDisplay", name0); Settings.SetMem("setupDone", done0); Settings.SetMem("look", look0); Settings.SetMem("corners", corners0);
                try { win.Width = w0; win.Height = h0; ApplyLayout(); ApplyLook(); } catch { }
            }
        }

        /// The cover layer: the app is found by name while it is there, and it is back after Escape (intro and first run screens).
        void CoverTests(Action<string, bool> ok)
        {
            object before = win.Content;
            string anim0 = Settings.Get("anim"), intro0 = Settings.Get("introOn"), lay0 = Settings.Get("layout"), acc0 = Settings.Get("accent");
            Action<Key> esc = delegate(Key k)
            {
                var src = PresentationSource.FromVisual(win);
                if (src == null) return;
                win.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, src, 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            };
            try
            {
                motionForTest = true; Settings.SetMem("anim", "1"); Settings.SetMem("introOn", "1");
                var root = before as UIElement;
                var oldT = root.RenderTransform;
                StartIntro();
                for (int i = 0; i < 5; i++) { DoEvents(); Thread.Sleep(20); }
                ok("cover: the intro puts a layer over the app", ovHost != null && !ReferenceEquals(win.Content, before));
                ok("cover: the app is still found by name during the intro", E<Grid>("Frame") != null && E<Border>("Sidebar") != null);
                ok("cover: the app is switched off while the intro plays (no key reaches it)", !root.IsEnabled);
                esc(Key.Escape);
                DoEvents();
                ok("cover: Escape ends the intro, the content is back", ovHost == null && ReferenceEquals(win.Content, before));
                ok("cover: the app is enabled again after Escape", root.IsEnabled);
                for (int i = 0; i < 5; i++) { DoEvents(); Thread.Sleep(20); }
                ok("cover: the keyboard focus is back in the window after the intro", !win.IsActive || win.IsKeyboardFocusWithin);
                ok("cover: the app is not moved or covered after the intro", ReferenceEquals(root.RenderTransform, oldT) && root.IsEnabled && E<Grid>("Frame") != null);

                ok("cover: the app draws itself again after the intro, not a picture of it", root.CacheMode == null && RenderOptions.GetBitmapScalingMode(root) == BitmapScalingMode.Unspecified);
                // at a real start the words wait for the startup load
                bool loaded = false;
                win.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { loaded = ovHost != null && root.CacheMode == null; }));
                StartIntro(true);
                ok("cover: at the start the layer is there at once", ovHost != null && !root.IsEnabled);
                Pause(0.3);
                ok("cover: the words come after the startup load", loaded && ovHost != null && root.CacheMode != null);
                esc(Key.Escape); DoEvents();
                ok("cover: Escape ends that one too", ovHost == null && ReferenceEquals(win.Content, before) && root.CacheMode == null && root.IsEnabled);
                StartIntro(true); esc(Key.Escape); Pause(0.3);
                ok("cover: Escape before the words: nothing starts afterwards", ovHost == null && ReferenceEquals(root.RenderTransform, oldT) && root.CacheMode == null && root.IsEnabled);

                bool called = false;
                ShowFirstRun(delegate { called = true; });
                for (int i = 0; i < 3; i++) { DoEvents(); Thread.Sleep(20); }
                ok("cover: the first run screens open on a layer", ovHost != null && !root.IsEnabled);
                ok("cover: the app is still found by name during the first run", E<Grid>("Frame") != null);
                // Escape is one step back, also in the name box; only on the first step it ends the flow
                Func<string> stepNow = delegate
                {
                    var tbs = new System.Collections.Generic.List<TextBlock>(); Kids(ovHost.Children[1], tbs);
                    foreach (var tb in tbs) if (tb.Text != null && tb.Text.StartsWith("Step ")) return tb.Text;
                    return "";
                };
                ok("cover: the first run starts at step 1", stepNow() == "Step 1 of 5");
                Press(ovHost.Children[1], "Next"); Press(ovHost.Children[1], "Next"); Press(ovHost.Children[1], "Next"); Press(ovHost.Children[1], "Next");
                DoEvents();
                ok("cover: the name step is step 5", stepNow() == "Step 5 of 5");
                var nameBoxes = new System.Collections.Generic.List<TextBox>(); Kids(ovHost.Children[1], nameBoxes);
                if (nameBoxes.Count == 1) nameBoxes[0].Text = "Milo";
                esc(Key.Escape); DoEvents();
                ok("cover: Escape in the name box goes back to step 4 and the first run goes on", stepNow() == "Step 4 of 5" && ovHost != null && !called);
                esc(Key.Escape); DoEvents(); esc(Key.Escape); DoEvents(); esc(Key.Escape); DoEvents();
                ok("cover: Escape again goes back to step 1", stepNow() == "Step 1 of 5" && ovHost != null && !called);
                Press(ovHost.Children[1], "Next"); Press(ovHost.Children[1], "Next"); Press(ovHost.Children[1], "Next"); Press(ovHost.Children[1], "Next"); DoEvents();
                nameBoxes.Clear(); Kids(ovHost.Children[1], nameBoxes);
                ok("cover: the typed name is still there after going back", nameBoxes.Count == 1 && nameBoxes[0].Text == "Milo");
                esc(Key.Escape); esc(Key.Escape); esc(Key.Escape); esc(Key.Escape); DoEvents();
                ok("cover: four Escapes from step 5 are only back to step 1", stepNow() == "Step 1 of 5" && ovHost != null && !called);
                esc(Key.Escape); DoEvents();
                ok("cover: on step 1, Escape does the same as Skip", called && ovHost == null);
                called = false;
                ShowFirstRun(delegate { called = true; });
                for (int i = 0; i < 3; i++) { DoEvents(); Thread.Sleep(20); }
                esc(Key.Escape);
                DoEvents();
                ok("cover: Escape ends the first run, the app works again", called && ovHost == null && ReferenceEquals(win.Content, before) && root.IsEnabled);
                OverlayClose();
                ok("cover: closing twice is safe", ReferenceEquals(win.Content, before));
            }
            catch (Exception ex) { ok("cover: tests ran without an error " + ex.Message, false); }
            finally
            {
                motionForTest = false;
                try { OverlayClose(); } catch { }
                Settings.SetMem("anim", anim0); Settings.SetMem("introOn", intro0); Settings.SetMem("layout", lay0); Settings.SetMem("accent", acc0);
                try { ApplyLayout(); ApplyLook(); } catch { }
            }
        }
    }
}
