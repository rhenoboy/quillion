// Quillion - looks: themes, layouts, cursor aura, hover glow, page motion, settings page and gamer profile.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Ellipse = System.Windows.Shapes.Ellipse;

namespace Pulse
{
    public partial class PulseApp
    {
        // ------------------------------------------------------------ helpers
        static string Acc { get { return Theme.Hex(Theme.Acc1); } }
        static string AccL { get { return Theme.Hex(Theme.Lerp(Theme.Acc1, Colors.White, 0.28)); } }
        static string Acc2L { get { return Theme.Hex(Theme.Lerp(Theme.Acc2, Colors.White, 0.22)); } }
        static string AccA(byte a) { return "#" + a.ToString("X2") + Acc.Substring(1); }

        static string S(string key, string def) { string v = Settings.Get(key); return string.IsNullOrEmpty(v) ? def : v; }
        static string AuraDefault { get { return S("look", "Quillion") == "Quillion" ? "0" : "1"; } } // the calm look has no light behind the mouse, unless you want it
        static double SD(string key, double def)
        {
            double d;
            return double.TryParse(Settings.Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : def;
        }
        static SolidColorBrush CB(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        // ------------------------------------------------------------ theme
        void ApplyLook()
        {
            Color a1, a2;
            Theme.ResolveAccent(S("accent", "Sky"), out a1, out a2);
            string look = S("look", "Quillion");
            Theme.Apply(win.Resources, look, a1, a2, S("corners", "Rounded") == "Sharp");
            Theme.ApplyHover(win.Resources, SD("hoverStrength", 60) / 100.0);
            ApplyGlow();
            UpdateAuraBrush();
            if (overlay != null) overlay.SetLook(a1, avatarImg, Settings.Get("ovAvatar") == "1");
        }

        void ApplyGlow()
        {
            string look = S("look", "Quillion");
            double glow = SD("glow", 70) / 100.0;
            if (look == "Solid") glow *= 0.35; else if (!Theme.Glows(look)) glow = 0;
            SetBlob("Blob1", Theme.Acc1, 0.62 * glow);
            SetBlob("Blob2", Theme.Acc2, 0.70 * glow);
            SetBlob("Blob3", Theme.Lerp(Theme.Acc1, Theme.Acc2, 0.5), 0.30 * glow);
        }

        void SetBlob(string name, Color c, double opacity)
        {
            var e = E<Ellipse>(name);
            var b = new RadialGradientBrush();
            b.GradientStops.Add(new GradientStop(Theme.A(c, 0xB4), 0));
            b.GradientStops.Add(new GradientStop(Theme.A(c, 0x3C), 0.48));
            b.GradientStops.Add(new GradientStop(Theme.A(c, 0x00), 1));
            b.Freeze();
            e.Fill = b;
            e.Opacity = opacity;
            e.Visibility = opacity < 0.01 ? Visibility.Collapsed : Visibility.Visible;
        }

        /// Things drawn in code with the accent colour must be redrawn after a theme change.
        void ThemeChanged()
        {
            ApplyLook();
            if (!started) return;
            BuildTweakLists();
            UpdateLive();
            UpdateHealth();
            UpdateMemoryHero();
            UpdatePowerUi();
            UpdateOverlayButtons();
            RenderGameHero();
            if (lastChecks != null) RenderChecks();
            BuildSettingsLists();
            LoadAvatarUi();
        }

        // ------------------------------------------------------------ layout
        readonly Dictionary<RadioButton, string> navLabels = new Dictionary<RadioButton, string>();
        string layoutMode = "Sidebar";
        static readonly string[] LayoutModes = { "Sidebar", "Compact", "Top", "Bottom", "Right" };

        void ApplyLayout()
        {
            string mode = S("layout", "Sidebar");
            if (Array.IndexOf(LayoutModes, mode) < 0) mode = "Sidebar"; // an unknown value is the Sidebar
            layoutMode = mode;
            bool top = mode == "Top", bottom = mode == "Bottom", bar = top || bottom, compact = mode == "Compact", right = mode == "Right";
            var frame = E<Grid>("Frame");
            // the bar sits under the content for Bottom, the side menu on the right for Right
            frame.RowDefinitions[0].Height = bottom ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            frame.RowDefinitions[1].Height = bottom ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            frame.ColumnDefinitions[0].Width = right ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            frame.ColumnDefinitions[1].Width = right ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            var r = win.Resources;
            var side = E<Border>("Sidebar");
            var main = E<Grid>("MainArea");
            var dock = E<DockPanel>("SideDock");
            var cap = E<StackPanel>("CaptionPanel");
            var logo = E<StackPanel>("LogoPanel");
            var nav = E<StackPanel>("NavPanel");
            var scroll = E<ScrollViewer>("NavScroll");
            var pc = E<Border>("ProfileCard");

            var parent = cap.Parent as Panel;
            if (parent != null) parent.Children.Remove(cap);
            if (top)
            {
                DockPanel.SetDock(cap, Dock.Right);
                cap.VerticalAlignment = VerticalAlignment.Center;
                dock.Children.Insert(0, cap);
            }
            else
            {
                Grid.SetRow(cap, 0);
                cap.VerticalAlignment = VerticalAlignment.Top;
                main.Children.Add(cap);
            }

            if (bar)
            {
                Grid.SetRow(side, bottom ? 1 : 0); Grid.SetRowSpan(side, 1); Grid.SetColumn(side, 0); Grid.SetColumnSpan(side, 2);
                side.Width = double.NaN; side.Height = 66; side.BorderThickness = bottom ? new Thickness(0, 1, 0, 0) : new Thickness(0, 0, 0, 1);
                Grid.SetRow(main, bottom ? 0 : 1); Grid.SetRowSpan(main, 1); Grid.SetColumn(main, 0); Grid.SetColumnSpan(main, 2);
                main.RowDefinitions[0].Height = new GridLength(bottom ? 44 : 18); // Bottom: the window buttons stay at the top of the content
                DockPanel.SetDock(logo, Dock.Left); logo.Margin = new Thickness(22, 0, 18, 0);
                E<FrameworkElement>("LogoText").Visibility = Visibility.Visible;
                E<Border>("AdminCard").Visibility = Visibility.Collapsed;
                DockPanel.SetDock(pc, Dock.Right); pc.Margin = new Thickness(8, 0, 10, 0); pc.Padding = new Thickness(2);
                pc.VerticalAlignment = VerticalAlignment.Center; pc.CornerRadius = new CornerRadius(22);
                E<FrameworkElement>("SideProfileText").Visibility = Visibility.Collapsed;
                nav.Orientation = Orientation.Horizontal; nav.VerticalAlignment = VerticalAlignment.Center;
                scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled; scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
                r["NavMargin"] = new Thickness(1, 0, 1, 0);
                r["NavPad"] = new Thickness(11, 0, 11, 0);
                r["NavLblMargin"] = new Thickness(9, 0, 3, 0);
                r["NavAlign"] = HorizontalAlignment.Center;
                r["IndVis"] = Visibility.Collapsed;
                r["IndBVis"] = Visibility.Visible;
                r["NavActiveThick"] = new Thickness(1);
                // the menu sits in one rounded "dock" bar
                if (scroll.Content == nav) { scroll.Content = null; navShell.Child = nav; scroll.Content = navShell; }
                scroll.VerticalAlignment = VerticalAlignment.Center; scroll.Margin = new Thickness(0, 0, 8, 0);
            }
            else
            {
                Grid.SetRow(side, 0); Grid.SetRowSpan(side, 2); Grid.SetColumn(side, right ? 1 : 0); Grid.SetColumnSpan(side, 1);
                side.Height = double.NaN; side.Width = compact ? 84 : 248; side.BorderThickness = right ? new Thickness(1, 0, 0, 0) : new Thickness(0, 0, 1, 0);
                Grid.SetRow(main, 0); Grid.SetRowSpan(main, 2); Grid.SetColumn(main, right ? 0 : 1); Grid.SetColumnSpan(main, 1);
                main.RowDefinitions[0].Height = new GridLength(44);
                DockPanel.SetDock(logo, Dock.Top); logo.Margin = compact ? new Thickness(22, 22, 0, 22) : new Thickness(24, 22, 0, 22);
                E<FrameworkElement>("LogoText").Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                E<Border>("AdminCard").Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                DockPanel.SetDock(pc, Dock.Bottom); pc.Margin = compact ? new Thickness(17, 0, 17, 16) : new Thickness(16, 0, 16, 10); pc.Padding = new Thickness(compact ? 6 : 10);
                E<FrameworkElement>("SideProfileText").Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                nav.Orientation = Orientation.Vertical; nav.VerticalAlignment = VerticalAlignment.Top;
                scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                if (scroll.Content == navShell) { scroll.Content = null; navShell.Child = null; scroll.Content = nav; }
                scroll.VerticalAlignment = VerticalAlignment.Stretch; scroll.Margin = new Thickness(0);
                pc.VerticalAlignment = VerticalAlignment.Stretch; pc.ClearValue(Border.CornerRadiusProperty); pc.SetResourceReference(Border.CornerRadiusProperty, "RRow");
                r["IndBVis"] = Visibility.Collapsed;
                r["NavLblMargin"] = new Thickness(14, 0, 12, 0);
                r["NavActiveThick"] = new Thickness(0);
                r["NavMargin"] = new Thickness(14, 1, 14, 1);
                r["NavPad"] = compact ? new Thickness(0) : new Thickness(16, 0, 0, 0);
                r["NavAlign"] = compact ? HorizontalAlignment.Center : HorizontalAlignment.Left;
                r["IndVis"] = Visibility.Visible;
            }
            foreach (var n in new[] { "MenuLabel1", "MenuLabel2" })
                E<FrameworkElement>(n).Visibility = (bar || compact) ? Visibility.Collapsed : Visibility.Visible;
            ApplyNavLabels();
            PfSide(); // the nameplate only fits in the wide menu
        }

        Border navShellB;
        Border navShell
        {
            get
            {
                if (navShellB == null)
                {
                    navShellB = new Border { Padding = new Thickness(4), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), HorizontalAlignment = HorizontalAlignment.Left };
                    navShellB.SetResourceReference(Border.BackgroundProperty, "Inset");
                    navShellB.SetResourceReference(Border.BorderBrushProperty, "Line");
                }
                return navShellB;
            }
        }

        void ApplyNavLabels()
        {
            foreach (var kv in navLabels)
            {
                bool show = layoutMode == "Sidebar" || layoutMode == "Right" || ((layoutMode == "Top" || layoutMode == "Bottom") && kv.Key.IsChecked == true);
                kv.Key.Content = show ? kv.Value : null;
                kv.Key.ToolTip = kv.Value;
            }
        }

        // ------------------------------------------------------------ page motion
        internal bool motionForTest; // only the intro test switches it on
        bool Motion { get { return (!selfTest || stress || motionForTest) && S("anim", "1") == "1"; } }

        /// Page switch: the cards slide in one after another (a short cascade), then the animations let go.
        void AnimatePage(FrameworkElement page)
        {
            if (!Motion) return;
            var sv = page as ScrollViewer;
            var stack = sv != null ? sv.Content as Panel : null;
            var items = stack != null ? stack.Children.OfType<FrameworkElement>().Where(c => c.Visibility == Visibility.Visible).Take(Budget.Max ? 14 : 9).ToList() : new List<FrameworkElement> { page };
            var ease = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut }; // fast start, long soft landing
            bool side = pageDir != 0; // between sub-tabs the page slides in from the side you are going to
            for (int i = 0; i < items.Count; i++)
            {
                var el = items[i];
                var tt = el.RenderTransform as TranslateTransform;
                if (tt == null) { if (el.RenderTransform != null && el.RenderTransform != Transform.Identity) continue; tt = new TranslateTransform(); el.RenderTransform = tt; }
                var begin = TimeSpan.FromMilliseconds(i * (side ? 28 : 45));
                var d = new Duration(TimeSpan.FromMilliseconds(side ? 420 : 520));
                var prop = side ? TranslateTransform.XProperty : TranslateTransform.YProperty;
                var fade = new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(side ? 260 : 340))) { BeginTime = begin };
                var move = new DoubleAnimation(side ? 46 * pageDir : 26, 0, d) { BeginTime = begin, EasingFunction = ease };
                move.Completed += (s, e) => { if (!waiting.Contains(el)) el.BeginAnimation(UIElement.OpacityProperty, null); tt.BeginAnimation(prop, null); };
                el.Opacity = 1; tt.X = 0; tt.Y = 0;
                tt.BeginAnimation(prop, move);
                el.BeginAnimation(UIElement.OpacityProperty, fade);
            }
        }

        // ------------------------------------------------------------ value tweens (rings, numbers)
        class Tween { public double From, To; public DateTime Start; public Action<double> Apply; }
        readonly Dictionary<object, Tween> tweens = new Dictionary<object, Tween>();
        readonly Dictionary<object, double> tweenVal = new Dictionary<object, double>();
        bool tweenHooked;

        /// Glides a value from where it is now to "to" (ease-out, 0.65 s). Runs only while something moves.
        void Animate(object key, double to, Action<double> apply)
        {
            double from;
            if (!tweenVal.TryGetValue(key, out from)) from = 0;
            if (!Motion || Math.Abs(from - to) < 0.05 || win == null || !win.IsVisible || win.WindowState == WindowState.Minimized)
            {
                tweens.Remove(key); tweenVal[key] = to; apply(to); return;
            }
            tweens[key] = new Tween { From = from, To = to, Start = DateTime.Now, Apply = apply };
            if (!tweenHooked) { tweenHooked = true; CompositionTarget.Rendering += TweenStep; }
        }

        void TweenStep(object sender, EventArgs e)
        {
            var now = DateTime.Now;
            foreach (var kv in tweens.ToList())
            {
                var a = kv.Value;
                double t = Math.Min(1, (now - a.Start).TotalMilliseconds / 650.0), k = 1 - Math.Pow(1 - t, 3);
                double v = a.From + (a.To - a.From) * k;
                tweenVal[kv.Key] = v; a.Apply(v);
                if (t >= 1) tweens.Remove(kv.Key);
            }
            if (tweens.Count == 0) { CompositionTarget.Rendering -= TweenStep; tweenHooked = false; }
        }

        // ------------------------------------------------------------ cursor aura + hover glow
        Canvas auraLayer;
        Ellipse auraGlow, auraRing;
        Border hoverHi;
        FrameworkElement hoverTarget;
        Point auraTarget, ringPos;
        bool ringAnimating, auraOn, hoverOn;
        string auraStyle = "Glow", auraColorMode = "Accent";
        double hue;

        void SetupAura()
        {
            auraLayer = E<Canvas>("AuraLayer");
            auraGlow = E<Ellipse>("AuraGlow");
            auraRing = E<Ellipse>("AuraRing");
            hoverHi = new Border { BorderThickness = new Thickness(1.5), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
            hoverHi.SetResourceReference(Border.BackgroundProperty, "HoverBg");
            hoverHi.SetResourceReference(Border.BorderBrushProperty, "HoverBorder");
            auraLayer.Children.Insert(0, hoverHi);

            win.PreviewMouseMove += (s, e) => OnMouseMoved(e);
            win.MouseLeave += (s, e) => { auraGlow.Visibility = Visibility.Collapsed; auraRing.Visibility = Visibility.Collapsed; SetHover(null); };
            win.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) => RefreshHover()));
            win.SizeChanged += (s, e) => RefreshHover();
            UpdateAuraBrush();
        }

        void OnMouseMoved(MouseEventArgs e)
        {
            if (hoverOn) SetHover(FindGlow(e.OriginalSource as DependencyObject));
            if (!auraOn) return;
            var p = e.GetPosition(auraLayer);
            auraTarget = p;
            if (auraColorMode == "Rainbow") { hue = (hue + 1.6) % 360; UpdateAuraBrush(); }
            double gs = auraGlow.Width;
            Canvas.SetLeft(auraGlow, p.X - gs / 2);
            Canvas.SetTop(auraGlow, p.Y - gs / 2);
            auraGlow.Visibility = Visibility.Visible;
            if (auraStyle == "Ring")
            {
                if (auraRing.Visibility != Visibility.Visible) { ringPos = p; auraRing.Visibility = Visibility.Visible; }
                if (!ringAnimating) { ringAnimating = true; CompositionTarget.Rendering += RingStep; }
            }
            else auraRing.Visibility = Visibility.Collapsed;
        }

        void RingStep(object sender, EventArgs e)
        {
            double dx = auraTarget.X - ringPos.X, dy = auraTarget.Y - ringPos.Y;
            ringPos.X += dx * 0.22; ringPos.Y += dy * 0.22;
            Canvas.SetLeft(auraRing, ringPos.X - auraRing.Width / 2);
            Canvas.SetTop(auraRing, ringPos.Y - auraRing.Height / 2);
            if (Math.Abs(dx) < 0.4 && Math.Abs(dy) < 0.4) { CompositionTarget.Rendering -= RingStep; ringAnimating = false; }
        }

        static Color Hsv(double h)
        {
            double c = 1, x = c * (1 - Math.Abs((h / 60) % 2 - 1));
            double r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; }
            else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromRgb((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
        }

        void UpdateAuraBrush()
        {
            if (auraGlow == null) return;
            auraOn = S("aura", AuraDefault) == "1";
            hoverOn = S("hover", "1") == "1";
            auraStyle = S("auraStyle", "Glow");
            auraColorMode = S("auraColor", "Accent");
            if (!hoverOn) SetHover(null);
            if (!auraOn) { auraGlow.Visibility = Visibility.Collapsed; auraRing.Visibility = Visibility.Collapsed; }
            double size = SD("auraSize", 240), str = SD("auraStrength", 55) / 100.0;
            Color c = auraColorMode == "White" ? Colors.White : auraColorMode == "Rainbow" ? Hsv(hue) : Theme.Acc1;
            if (auraStyle == "Spotlight") { c = Theme.Lerp(c, Colors.White, 0.55); size *= 1.5; }
            if (auraStyle == "Ring") size *= 0.55;
            auraGlow.Width = auraGlow.Height = size;
            var b = new RadialGradientBrush();
            b.GradientStops.Add(new GradientStop(Theme.A(c, (byte)Math.Min(255, 200 * str)), 0));
            b.GradientStops.Add(new GradientStop(Theme.A(c, (byte)Math.Min(255, 80 * str)), 0.42));
            b.GradientStops.Add(new GradientStop(Theme.A(c, 0), 1));
            b.Freeze();
            auraGlow.Fill = b;
            auraRing.Stroke = CB(Theme.A(c, (byte)(140 + 110 * str)));
        }

        static FrameworkElement FindGlow(DependencyObject d)
        {
            int n = 0;
            while (d != null && n++ < 80)
            {
                var b = d as Border;
                if (b != null)
                {
                    string t = b.Tag as string;
                    if (t == "glow" || t == "glowb") return b;
                }
                d = (d is Visual || d is System.Windows.Media.Media3D.Visual3D) ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        void SetHover(FrameworkElement target)
        {
            hoverTarget = target;
            if (hoverHi == null) return;
            if (target == null || !target.IsVisible) { hoverHi.Visibility = Visibility.Collapsed; return; }
            try
            {
                Rect rc = target.TransformToVisual(auraLayer).TransformBounds(new Rect(target.RenderSize));
                // keep the light inside the scrolling page area
                var sv = FindAncestor<ScrollViewer>(target);
                if (sv != null)
                {
                    Rect clip = sv.TransformToVisual(auraLayer).TransformBounds(new Rect(sv.RenderSize));
                    rc.Intersect(clip);
                    if (rc.IsEmpty) { hoverHi.Visibility = Visibility.Collapsed; return; }
                }
                var bt = target as Border;
                hoverHi.CornerRadius = bt != null ? bt.CornerRadius : new CornerRadius(8);
                if ((target.Tag as string) == "glowb") hoverHi.Background = Brushes.Transparent;
                else hoverHi.SetResourceReference(Border.BackgroundProperty, "HoverBg");
                Canvas.SetLeft(hoverHi, rc.X); Canvas.SetTop(hoverHi, rc.Y);
                hoverHi.Width = rc.Width; hoverHi.Height = rc.Height;
                hoverHi.Visibility = Visibility.Visible;
            }
            catch { hoverHi.Visibility = Visibility.Collapsed; }
        }

        void RefreshHover()
        {
            if (!hoverOn || hoverHi == null || hoverHi.Visibility != Visibility.Visible) return;
            win.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
            {
                var over = Mouse.DirectlyOver as DependencyObject;
                SetHover(over == null ? null : FindGlow(over));
            }));
        }

        static T FindAncestor<T>(DependencyObject d) where T : class
        {
            d = VisualTreeHelper.GetParent(d);
            while (d != null) { var t = d as T; if (t != null) return t; d = VisualTreeHelper.GetParent(d); }
            return null;
        }

        // ------------------------------------------------------------ settings page
        void WireSettings()
        {
            foreach (var src in new[] { "Roblox", "Minecraft", "Custom", "None" })
            {
                string s = src;
                E<Button>("Src" + s).Click += (o, e) =>
                {
                    Settings.Set("avatarSrc", s);
                    if (s == "None") { Avatar.Remove(); Settings.Set("avatarName", null); Log("Avatar removed.", "ok"); }
                    LoadAvatarUi();
                };
            }
            E<Button>("BtnProfileLoad").Click += (o, e) => LoadAvatarClicked();
            E<TextBox>("ProfileName").KeyDown += (o, e) => { if (e.Key == Key.Enter) LoadAvatarClicked(); };
            WireProfile();

            InitSlider("GlowSlider", "GlowVal", "glow", 70, "%", ApplyGlow);
            InitSlider("AuraSize", "AuraSizeVal", "auraSize", 240, "", UpdateAuraBrush);
            InitSlider("AuraStrength", "AuraStrengthVal", "auraStrength", 55, "%", UpdateAuraBrush);
            InitSlider("HoverStrength", "HoverStrengthVal", "hoverStrength", 60, "%", () => Theme.ApplyHover(win.Resources, SD("hoverStrength", 60) / 100.0));

            InitToggle("AuraToggle", "aura", true, () => { UpdateAuraBrush(); E<FrameworkElement>("AuraOptions").Opacity = auraOn ? 1 : 0.45; });
            InitToggle("HoverToggle", "hover", true, UpdateAuraBrush);
            InitToggle("AnimToggle", "anim", true, null);
            E<FrameworkElement>("AuraOptions").Opacity = S("aura", AuraDefault) == "1" ? 1 : 0.45;

            var hexBox = E<TextBox>("AccentHex");
            Action useHex = () =>
            {
                Color c;
                if (!Theme.TryParse(hexBox.Text, out c)) { Ask("Type a colour like #FF2E4D (6 hex digits)."); return; }
                Settings.Set("accent", Theme.Hex(c));
                ThemeChanged();
                Log("Accent colour set to " + Theme.Hex(c) + ".", "ok");
            };
            E<Button>("BtnAccentHex").Click += (o, e) => useHex();
            hexBox.KeyDown += (o, e) => { if (e.Key == Key.Enter) useHex(); };

            E<Button>("BtnResetLook").Click += (o, e) =>
            {
                foreach (var k in new[] { "look", "accent", "glow", "corners", "layout", "aura", "auraStyle", "auraSize", "auraStrength", "auraColor", "hover", "hoverStrength", "anim", "wall", "wallFile", "wallDim", "wallMove" })
                    Settings.Set(k, null);
                ApplyWallpaper();
                ApplyLayout();
                ThemeChanged();
                SyncSettingsControls();
                Log("Look reset to the default red glass style.", "ok");
            };
        }

        void InitSlider(string name, string valName, string key, double def, string unit, Action changed)
        {
            var sl = E<Slider>(name);
            var val = E<TextBlock>(valName);
            sl.Value = SD(key, def);
            val.Text = ((int)sl.Value).ToString(Inv) + unit;
            sl.ValueChanged += (s, e) =>
            {
                Settings.SetMem(key, ((int)sl.Value).ToString(Inv));
                val.Text = ((int)sl.Value).ToString(Inv) + unit;
                if (changed != null) changed();
            };
            sl.PreviewMouseUp += (s, e) => Settings.Save();
            sl.LostMouseCapture += (s, e) => Settings.Save();
        }

        void InitToggle(string name, string key, bool def, Action changed)
        {
            var t = E<ToggleButton>(name);
            t.IsChecked = S(key, def ? "1" : "0") == "1";
            t.Click += (s, e) => { Settings.Set(key, t.IsChecked == true ? "1" : "0"); if (changed != null) changed(); };
        }

        void SyncSettingsControls()
        {
            E<Slider>("GlowSlider").Value = SD("glow", 70);
            E<Slider>("WallDim").Value = SD("wallDim", 70);
            E<ToggleButton>("WallMove").IsChecked = S("wallMove", "0") == "1";
            E<Slider>("AuraSize").Value = SD("auraSize", 240);
            E<Slider>("AuraStrength").Value = SD("auraStrength", 55);
            E<Slider>("HoverStrength").Value = SD("hoverStrength", 60);
            E<ToggleButton>("AuraToggle").IsChecked = S("aura", AuraDefault) == "1";
            E<ToggleButton>("HoverToggle").IsChecked = S("hover", "1") == "1";
            E<ToggleButton>("AnimToggle").IsChecked = S("anim", "1") == "1";
            E<FrameworkElement>("AuraOptions").Opacity = 1;
            BuildSettingsLists();
        }

        Button Tile(UIElement content, bool active, string tip, Action click)
        {
            var b = new Button { Style = (Style)win.FindResource("Tile"), Content = content, ToolTip = tip };
            if (active) b.SetResourceReference(Control.BorderBrushProperty, "Accent");
            b.Click += (s, e) => click();
            return b;
        }

        static TextBlock T(string text, double size, bool bold, string brushKey)
        {
            var t = new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
            t.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            return t;
        }

        void BuildSettingsLists()
        {
            Color a1 = Theme.Acc1, a2 = Theme.Acc2;
            // ---- looks
            var looks = E<WrapPanel>("LookList");
            looks.Children.Clear();
            string curLook = S("look", "Quillion");
            foreach (var l in Theme.Looks)
            {
                string name = l[0];
                var sp = new StackPanel { Width = 156 };
                sp.Children.Add(LookPreview(name, a1, a2));
                var title = T(name, 13, true, "Text"); title.Margin = new Thickness(2, 8, 0, 0);
                var desc = T(l[1], 11.5, false, "SubText"); desc.Margin = new Thickness(2, 2, 0, 2);
                sp.Children.Add(title); sp.Children.Add(desc);
                looks.Children.Add(Tile(sp, name == curLook, name, () => { Settings.Set("look", name); ThemeChanged(); Log("Style set to " + name + ".", "ok"); }));
            }
            // ---- accents
            var accents = E<WrapPanel>("AccentList");
            accents.Children.Clear();
            string curAcc = S("accent", "Sky");
            foreach (var p in Theme.Accents)
            {
                var pr = p;
                var dot = new Ellipse { Width = 34, Height = 34, Fill = S("look", "Quillion") == "Quillion" ? (Brush)CB(Theme.C(pr.A1)) : new LinearGradientBrush(Theme.C(pr.A1), Theme.C(pr.A2), 45) };
                var sp = new StackPanel { Width = 62 };
                sp.Children.Add(dot);
                var tl = T(pr.Name, 11, false, "SubText"); tl.HorizontalAlignment = HorizontalAlignment.Center; tl.Margin = new Thickness(0, 5, 0, 0);
                sp.Children.Add(tl);
                dot.HorizontalAlignment = HorizontalAlignment.Center;
                var tile = Tile(sp, string.Equals(curAcc, pr.Name, StringComparison.OrdinalIgnoreCase), pr.Name, () => { Settings.Set("accent", pr.Name); ThemeChanged(); Log("Accent colour set to " + pr.Name + ".", "ok"); });
                tile.Padding = new Thickness(6, 8, 6, 6);
                accents.Children.Add(tile);
            }
            E<TextBox>("AccentHex").Text = Theme.Hex(a1);
            // ---- layouts
            var layouts = E<WrapPanel>("LayoutList");
            layouts.Children.Clear();
            foreach (var lay in new[] { new[] { "Sidebar", "Sidebar", "Full menu on the left" }, new[] { "Compact", "Compact", "Icons only - more room" }, new[] { "Top", "Top bar", "Menu along the top" }, new[] { "Bottom", "Bottom bar", "Menu along the bottom" }, new[] { "Right", "Right side", "Full menu on the right" } })
            {
                string key = lay[0];
                var sp = new StackPanel { Width = 150 };
                sp.Children.Add(LayoutPreview(key, a1));
                var title = T(lay[1], 13, true, "Text"); title.Margin = new Thickness(2, 8, 0, 0);
                var desc = T(lay[2], 11.5, false, "SubText"); desc.Margin = new Thickness(2, 2, 0, 2);
                sp.Children.Add(title); sp.Children.Add(desc);
                layouts.Children.Add(Tile(sp, key == layoutMode, lay[1], () => { Settings.Set("layout", key); ApplyLayout(); BuildSettingsLists(); RefreshHover(); Log("Layout set to " + lay[1] + ".", "ok"); }));
            }
            // ---- corners
            var corners = E<WrapPanel>("CornerList");
            corners.Children.Clear();
            string curCorner = S("corners", "Rounded");
            foreach (var c in new[] { "Rounded", "Sharp" })
            {
                string key = c;
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                var shape = new Border { Width = 26, Height = 18, CornerRadius = new CornerRadius(key == "Sharp" ? 2 : 8), BorderThickness = new Thickness(2), Margin = new Thickness(0, 0, 10, 0) };
                shape.SetResourceReference(Border.BorderBrushProperty, "Accent");
                sp.Children.Add(shape);
                var tl = T(key, 13, true, "Text"); tl.VerticalAlignment = VerticalAlignment.Center;
                sp.Children.Add(tl);
                var tile = Tile(sp, key == curCorner, key + " corners", () => { Settings.Set("corners", key); ThemeChanged(); });
                tile.Padding = new Thickness(14, 10, 16, 10);
                corners.Children.Add(tile);
            }
            // ---- aura styles
            var styles = E<WrapPanel>("AuraStyleList");
            styles.Children.Clear();
            foreach (var st in new[] { new[] { "Glow", "Soft glow" }, new[] { "Ring", "Trailing ring" }, new[] { "Spotlight", "Big spotlight" } })
            {
                string key = st[0];
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                var icon = new Grid { Width = 26, Height = 26, Margin = new Thickness(0, 0, 10, 0) };
                if (key == "Ring") icon.Children.Add(new Ellipse { Stroke = CB(a1), StrokeThickness = 2 });
                var rg = new RadialGradientBrush(); rg.GradientStops.Add(new GradientStop(Theme.A(key == "Spotlight" ? Theme.Lerp(a1, Colors.White, 0.55) : a1, 0xD0), 0)); rg.GradientStops.Add(new GradientStop(Theme.A(a1, 0), 1));
                icon.Children.Add(new Ellipse { Fill = rg, Width = key == "Ring" ? 14 : 26, Height = key == "Ring" ? 14 : 26 });
                sp.Children.Add(icon);
                var tl = T(st[1], 13, true, "Text"); tl.VerticalAlignment = VerticalAlignment.Center;
                sp.Children.Add(tl);
                var tile = Tile(sp, key == S("auraStyle", "Glow"), st[1], () => { Settings.Set("auraStyle", key); UpdateAuraBrush(); BuildSettingsLists(); });
                tile.Padding = new Thickness(12, 9, 16, 9);
                styles.Children.Add(tile);
            }
            // ---- aura colours
            var colors = E<WrapPanel>("AuraColorList");
            colors.Children.Clear();
            foreach (var cm in new[] { "Accent", "White", "Rainbow" })
            {
                string key = cm;
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                Brush fill = key == "Accent" ? (Brush)new LinearGradientBrush(a1, a2, 45) : key == "White" ? (Brush)Brushes.White
                    : (Brush)new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.Red, 0), new GradientStop(Colors.Yellow, 0.25), new GradientStop(Colors.Lime, 0.5), new GradientStop(Colors.Cyan, 0.75), new GradientStop(Colors.Magenta, 1) }, 0);
                sp.Children.Add(new Ellipse { Width = 20, Height = 20, Fill = fill, Margin = new Thickness(0, 0, 10, 0) });
                var tl = T(key == "Accent" ? "Accent colour" : key, 13, true, "Text"); tl.VerticalAlignment = VerticalAlignment.Center;
                sp.Children.Add(tl);
                var tile = Tile(sp, key == S("auraColor", "Accent"), key, () => { Settings.Set("auraColor", key); UpdateAuraBrush(); BuildSettingsLists(); });
                tile.Padding = new Thickness(12, 9, 16, 9);
                colors.Children.Add(tile);
            }
        }

        /// A mini screen drawn with the look's real colours, borders and font.
        UIElement LookPreview(string look, Color a1, Color a2)
        {
            var p = new ResourceDictionary();
            Theme.Fill(p, look, a1, a2, S("corners", "Rounded") == "Sharp");
            Func<string, Brush> b = k => (Brush)p[k];
            var cr = (CornerRadius)p["RCard"]; var small = new CornerRadius(Math.Min(5, cr.TopLeft));
            var th = (Thickness)p["CardThick"];
            var g = new Grid { Width = 156, Height = 88, ClipToBounds = true };
            g.Children.Add(new Border { Background = b("Base"), CornerRadius = new CornerRadius(8) });
            if (Theme.Glows(look))
            {
                byte s = look == "Solid" ? (byte)0x38 : (byte)0xA0;
                var rg = new RadialGradientBrush(); rg.GradientStops.Add(new GradientStop(Theme.A(a1, s), 0)); rg.GradientStops.Add(new GradientStop(Theme.A(a1, 0), 1));
                g.Children.Add(new Ellipse { Width = 150, Height = 120, Fill = rg, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(-30, -50, 0, 0) });
                var rg2 = new RadialGradientBrush(); rg2.GradientStops.Add(new GradientStop(Theme.A(a2, s), 0)); rg2.GradientStops.Add(new GradientStop(Theme.A(a2, 0), 1));
                g.Children.Add(new Ellipse { Width = 130, Height = 110, Fill = rg2, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -40, -50) });
            }
            g.Children.Add(new Border { Width = 32, HorizontalAlignment = HorizontalAlignment.Left, Background = b("Side"), CornerRadius = new CornerRadius(8, 0, 0, 8), BorderBrush = b("Line"), BorderThickness = new Thickness(0, 0, 1, 0) });
            g.Children.Add(new Border { Margin = new Thickness(42, 10, 10, 44), Background = b("HeroBg"), BorderBrush = b("HeroBorder"), BorderThickness = th, CornerRadius = small,
                Child = new TextBlock { Text = "Aa 100", FontFamily = (FontFamily)p["HeadFont"], FontWeight = FontWeights.Bold, FontSize = 13, Foreground = b("HeroText"), Margin = new Thickness(7, 6, 0, 0) } });
            g.Children.Add(new Border { Margin = new Thickness(42, 50, 62, 10), Background = b("CardBg"), BorderBrush = b("CardBorder"), BorderThickness = th, CornerRadius = small,
                Child = new Border { Height = 6, Width = 22, CornerRadius = new CornerRadius(3), Background = b("AccentGrad"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(6, 0, 0, 7) } });
            g.Children.Add(new Border { Margin = new Thickness(100, 50, 10, 10), Background = b("CardBg"), BorderBrush = b("CardBorder"), BorderThickness = th, CornerRadius = small,
                Child = new TextBlock { Text = "ok", FontFamily = (FontFamily)p["BodyFont"], FontSize = 11, Foreground = b("SubText"), Margin = new Thickness(6, 4, 0, 0) } });
            for (int i = 0; i < 4; i++)
                g.Children.Add(new Border { Width = 14, Height = 4, CornerRadius = new CornerRadius(2), Background = i == 0 ? b("Accent") : b("Muted"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(9, 14 + i * 10, 0, 0) });
            return g;
        }
        static UIElement LayoutPreview(string mode, Color a1)
        {
            var g = new Grid { Width = 150, Height = 84 };
            g.Children.Add(new Border { Background = CB(Theme.C("#12FFFFFF")), CornerRadius = new CornerRadius(8) });
            var bar = new Border { Background = CB(Theme.A(a1, 0x50)), CornerRadius = new CornerRadius(8, 0, 0, 8) };
            if (mode == "Top") { bar.Height = 16; bar.VerticalAlignment = VerticalAlignment.Top; bar.CornerRadius = new CornerRadius(8, 8, 0, 0); }
            else if (mode == "Bottom") { bar.Height = 16; bar.VerticalAlignment = VerticalAlignment.Bottom; bar.CornerRadius = new CornerRadius(0, 0, 8, 8); }
            else if (mode == "Right") { bar.Width = 40; bar.HorizontalAlignment = HorizontalAlignment.Right; bar.CornerRadius = new CornerRadius(0, 8, 8, 0); }
            else { bar.Width = mode == "Compact" ? 14 : 40; bar.HorizontalAlignment = HorizontalAlignment.Left; }
            g.Children.Add(bar);
            double left = mode == "Top" || mode == "Bottom" || mode == "Right" ? 10 : mode == "Compact" ? 22 : 48, top = mode == "Top" ? 24 : 10;
            double right = mode == "Right" ? 48 : 10, low = mode == "Bottom" ? 24 : 8; // room left under the cards
            g.Children.Add(new Border { Margin = new Thickness(left, top, right, 84 - top - 28), Background = CB(Theme.C("#22FFFFFF")), CornerRadius = new CornerRadius(4) });
            g.Children.Add(new Border { Margin = new Thickness(left, top + 34, right, low), Background = CB(Theme.C("#18FFFFFF")), CornerRadius = new CornerRadius(4) });
            return g;
        }

        // ------------------------------------------------------------ gamer profile (avatar)
        ImageSource avatarImg;

        void LoadAvatarUi()
        {
            avatarImg = Avatar.Load();
            string src = S("avatarSrc", "None");
            string name = S("avatarDisplay", "Gamer");
            string ini = name.Length > 0 ? name.Substring(0, 1).ToUpperInvariant() : "?";
            foreach (var pair in new[] { new[] { "SideAvatar", "SideAvatarIni" }, new[] { "GameAvatar", "GameAvatarIni" }, new[] { "SetAvatar", "SetAvatarIni" } })
            {
                var el = E<Ellipse>(pair[0]);
                var tx = E<TextBlock>(pair[1]);
                tx.Text = ini;
                if (avatarImg != null) { el.Fill = new ImageBrush(avatarImg) { Stretch = Stretch.UniformToFill }; tx.Visibility = Visibility.Collapsed; }
                else { el.Fill = null; tx.Visibility = Visibility.Visible; }
            }
            E<TextBlock>("SideName").Text = name;
            if (curGame == null) E<TextBlock>("SideSub").Text = PfSideLine();

            foreach (var s in new[] { "Roblox", "Minecraft", "Custom", "None" }) SetButtonActive("Src" + s, s == src);
            var nameBox = E<TextBox>("ProfileName");
            var status = E<TextBlock>("ProfileStatus");
            var load = E<Button>("BtnProfileLoad");
            E<FrameworkElement>("ProfileNameRow").Visibility = src == "None" ? Visibility.Collapsed : Visibility.Visible;
            nameBox.Visibility = src == "Custom" ? Visibility.Collapsed : Visibility.Visible; // your name is in its own field
            load.Margin = new Thickness(src == "Custom" ? 0 : 10, 0, 0, 0);
            if (src == "Roblox") { status.Text = "Type your Roblox username and press Load avatar. Quillion gets your public avatar picture from Roblox."; load.Content = "Load avatar"; nameBox.Text = S("avatarName", ""); }
            else if (src == "Minecraft") { status.Text = "Type your Minecraft Java name and press Load avatar. Quillion shows your skin's face."; load.Content = "Load avatar"; nameBox.Text = S("avatarName", ""); }
            else if (src == "Custom") { status.Text = "Choose a picture. A screenshot of your character works great."; load.Content = "Choose picture..."; }
            else status.Text = "Pick your game (or your own picture) to show your avatar in Quillion and in the FPS overlay.";
            E<TextBlock>("ProfileTitle").Text = "Avatar";
            PfDraw(); PfSide();
            if (overlay != null) overlay.SetLook(Theme.Acc1, avatarImg, Settings.Get("ovAvatar") == "1");
        }

        void LoadAvatarClicked()
        {
            string src = S("avatarSrc", "None");
            string typed = E<TextBox>("ProfileName").Text.Trim();
            var status = E<TextBlock>("ProfileStatus");
            if (src == "Custom")
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Choose your avatar picture", Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|All files|*.*" };
                StartIn(dlg, "Pictures");
                if (dlg.ShowDialog(win) != true) return;
                string file = dlg.FileName;
                RunAvatarJob(() => { Avatar.SetCustom(file); return null; }, null);
                return;
            }
            if (src != "Roblox" && src != "Minecraft") return;
            if (typed.Length < 2) { status.Text = "Type your " + src + " username first."; return; }
            status.Text = "Loading your " + src + " avatar...";
            if (src == "Roblox") RunAvatarJob(() => Avatar.FetchRoblox(typed), typed);
            else RunAvatarJob(() => Avatar.FetchMinecraft(typed), typed);
        }

        void RunAvatarJob(Func<string> job, string username)
        {
            E<Button>("BtnProfileLoad").IsEnabled = false;
            SetBusy(1);
            Task.Run(() =>
            {
                try { return new[] { "1", job() }; }
                catch (System.Net.WebException) { return new[] { "0", "Could not reach the internet. Check your connection and try again." }; }
                catch (Exception ex) { return new[] { "0", ex.Message }; }
            }).ContinueWith(t => win.Dispatcher.BeginInvoke(new Action(() =>
            {
                SetBusy(-1);
                E<Button>("BtnProfileLoad").IsEnabled = true;
                var r = t.Result;
                if (r[0] == "1")
                {
                    if (r[1] != null) Settings.Set("avatarDisplay", r[1]);
                    if (pfCard != null) PfEditors(); // the name field shows the new name
                    if (username != null) Settings.Set("avatarName", username);
                    LoadAvatarUi();
                    Log(r[1] != null ? "Avatar loaded - welcome, " + r[1] + "!" : "Avatar set.", "ok");
                }
                else
                {
                    E<TextBlock>("ProfileStatus").Text = r[1];
                    Log("Avatar: " + r[1], "warn");
                }
            })));
        }
    }
}
