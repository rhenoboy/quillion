// Quillion V2 - the screens of the very first start: welcome, menu place, colour, name.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Ellipse = System.Windows.Shapes.Ellipse;

namespace Pulse
{
    public partial class PulseApp
    {
        /// Five screens on the cover layer: Welcome, menu place, colour, Christmas, name. Skip ends it with the defaults. Escape goes one step back (on the first step it is Skip).
        /// done() is called once, also when the layer could not be shown.
        void ShowFirstRun(Action done)
        {
            Grid cover = null;
            try { cover = OverlayOpen(); } catch { cover = null; }
            if (cover == null) { if (done != null) done(); return; }

            var appRoot = ovRoot as FrameworkElement;
            string layout0 = Settings.Get("layout"), accent0 = Settings.Get("accent");
            string layoutPick = S("layout", "Sidebar"), accentPick = S("accent", "Sky"), nameText = HelloName(), xOn0 = Settings.Get("xmasOn"), xStyle0 = Settings.Get("xmasStyle"), xmasPick = XmasOn ? S("xmasStyle", "classic") : "off"; bool desk0 = XmasCfg.Load(XmasDir).On, known = Settings.Get("setupDone") == "1";
            int step = 0;
            bool finished = false;
            KeyEventHandler keyH = null;
            Action<bool> finish = null;
            Action render = null;
            var tiles = new List<Button>();
            var tileKeys = new List<string>();

            // ---- the frame of every screen
            var col = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 620, MinHeight = 400, Margin = new Thickness(32) };
            var stepLine = T("", 12.5, false, "SubText"); stepLine.Margin = new Thickness(0, 0, 0, 10);
            var title = new TextBlock { Style = (Style)win.FindResource("H1"), TextWrapping = TextWrapping.Wrap };
            var sub = new TextBlock { Style = (Style)win.FindResource("Sub"), FontSize = 15, Margin = new Thickness(0, 8, 0, 22) };
            var body = new WrapPanel { Orientation = Orientation.Horizontal };
            var skip = new Button { Style = (Style)win.FindResource("Ghost"), Content = "Skip" };
            var back = new Button { Style = (Style)win.FindResource("Ghost"), Content = "Back", Margin = new Thickness(0, 0, 10, 0) };
            var next = new Button { Style = (Style)win.FindResource("Primary"), Content = "Next", IsDefault = true };
            AutomationProperties.SetName(skip, "Skip and use the defaults");
            AutomationProperties.SetName(back, "Back");
            AutomationProperties.SetName(next, "Next");
            var buttons = new Grid { Margin = new Thickness(0, 26, 0, 0) };
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            right.Children.Add(back); right.Children.Add(next);
            Grid.SetColumn(skip, 0); Grid.SetColumn(right, 2);
            buttons.Children.Add(skip); buttons.Children.Add(right);
            col.Children.Add(stepLine); col.Children.Add(title); col.Children.Add(sub); col.Children.Add(body); col.Children.Add(buttons);
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = col };
            cover.Children.Add(scroll);
            KeyboardNavigation.SetTabNavigation(cover, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetControlTabNavigation(cover, KeyboardNavigationMode.Cycle);

            var nameBox = new TextBox { Style = (Style)win.FindResource("Input"), MaxLength = 24, FontSize = 18, Padding = new Thickness(12, 10, 12, 10), Width = 340, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(nameBox, "Your name");
            nameBox.TextChanged += delegate { nameText = nameBox.Text; };

            Action mark = delegate
            {
                for (int i = 0; i < tiles.Count; i++)
                {
                    bool on = step == 1 ? tileKeys[i] == layoutPick : step == 3 ? tileKeys[i] == xmasPick : string.Equals(tileKeys[i], accentPick, StringComparison.OrdinalIgnoreCase);
                    tiles[i].SetResourceReference(Control.BorderBrushProperty, on ? "Accent" : "GhostBorder");
                }
            };

            Action advance = delegate
            {
                if (step < 4) { step++; render(); }
                else finish(false);
            };
            nameBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; advance(); } };

            render = delegate
            {
                body.Children.Clear(); tiles.Clear(); tileKeys.Clear();
                stepLine.Text = "Step " + (step + 1) + " of 5";
                back.Visibility = step == 0 ? Visibility.Collapsed : Visibility.Visible;
                next.Content = step == 4 ? "Finish" : "Next";
                AutomationProperties.SetName(next, step == 4 ? "Finish" : "Next");
                if (step == 0)
                {
                    title.Text = known ? "Make Quillion yours." : "Welcome to Quillion.";
                    sub.Text = known ? "A few quick choices. What you had is filled in already, and Skip changes nothing." : "Let us build your app.";
                    sub.Margin = new Thickness(0, 8, 0, 0);
                }
                else
                {
                    sub.Margin = new Thickness(0, 8, 0, 22);
                    if (step == 1)
                    {
                        title.Text = "Where should the menu be?";
                        sub.Text = "You can change this later in Settings.";
                        foreach (var lay in new[] { new[] { "Sidebar", "Sidebar", "Full menu on the left" }, new[] { "Compact", "Compact", "Icons only, more room" }, new[] { "Top", "Top bar", "Menu along the top" }, new[] { "Bottom", "Bottom bar", "Menu along the bottom" }, new[] { "Right", "Right side", "Full menu on the right" } })
                        {
                            string key = lay[0], label = lay[1];
                            var sp = new StackPanel { Width = 150 };
                            var tl = T(label, 14, true, "Text");
                            var ds = T(lay[2], 12, false, "SubText"); ds.Margin = new Thickness(0, 3, 0, 0);
                            sp.Children.Add(tl); sp.Children.Add(ds);
                            var tile = Tile(sp, false, label, delegate
                            {
                                layoutPick = key;
                                Settings.Set("layout", key);
                                try { ApplyLayout(); } catch { }
                                mark();
                            });
                            AutomationProperties.SetName(tile, label);
                            tiles.Add(tile); tileKeys.Add(key); body.Children.Add(tile);
                        }
                    }
                    else if (step == 2)
                    {
                        title.Text = "Pick your colour.";
                        sub.Text = "It is used for buttons and highlights.";
                        foreach (var pr in Theme.Accents)
                        {
                            string key = pr.Name;
                            var sp = new StackPanel { Width = 62 };
                            var dot = new Ellipse { Width = 34, Height = 34, Fill = CB(Theme.C(pr.A1)), HorizontalAlignment = HorizontalAlignment.Center };
                            var tl = T(pr.Name, 11, false, "SubText"); tl.HorizontalAlignment = HorizontalAlignment.Center; tl.Margin = new Thickness(0, 5, 0, 0);
                            sp.Children.Add(dot); sp.Children.Add(tl);
                            var tile = Tile(sp, false, pr.Name, delegate
                            {
                                accentPick = key;
                                Settings.Set("accent", key);
                                try { ApplyLook(); } catch { }
                                mark();
                            });
                            tile.Padding = new Thickness(6, 8, 6, 6);
                            AutomationProperties.SetName(tile, "Colour " + pr.Name);
                            tiles.Add(tile); tileKeys.Add(key); body.Children.Add(tile);
                        }
                    }
                    else if (step == 3)
                    {
                        title.Text = "A little Christmas?";
                        sub.Text = "Switch it on or off at any time in Settings.";
                        Action<string, StackPanel, string> add = delegate(string key, StackPanel sp, string label)
                        {
                            var tile = Tile(sp, false, label, delegate
                            {
                                xmasPick = key;
                                if (key == "off") Settings.Set("xmasOn", "0"); else { Settings.Set("xmasOn", "1"); Settings.Set("xmasStyle", key); }
                                try { ApplyLook(); } catch { }
                                mark();
                            });
                            AutomationProperties.SetName(tile, "Christmas " + label);
                            tiles.Add(tile); tileKeys.Add(key); body.Children.Add(tile);
                        };
                        var none = new StackPanel { Width = 150, Height = 70 }; none.Children.Add(T("No Christmas", 14, true, "Text")); var no = T("Quillion as you know it", 12, false, "SubText"); no.Margin = new Thickness(0, 3, 0, 0); no.TextWrapping = TextWrapping.Wrap; none.Children.Add(no);
                        add("off", none, "No Christmas");
                        foreach (var st in XmasStyle.All) { var sp = new StackPanel { Width = 150, Height = 70 }; sp.Children.Add(new XmasDecor(st, true) { Width = 150, Height = 44, Margin = new Thickness(0, 0, 0, 7) }); sp.Children.Add(T(st.Name, 13.5, true, "Text")); add(st.Id, sp, st.Name); }
                        var desk = XmasRow("Also on my whole screen", "Snow, lights and a snow plough on your taskbar. Your mouse goes right through it.", XmasCfg.Load(XmasDir).On, delegate(bool on) { XmasCfg.Set(XmasDir, "on", on ? "1" : "0"); if (on) XmasStart(); }, 12); desk.Width = 540; body.Children.Add(desk);
                    }
                    else
                    {
                        title.Text = "What should we call you?";
                        sub.Text = "We use it to say hello. You can leave it empty.";
                        nameBox.Text = nameText;
                        body.Children.Add(nameBox);
                    }
                }
                mark();
                if (Motion) col.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(240))));
                var focusThis = step == 4 ? (UIElement)nameBox : next;
                win.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { try { focusThis.Focus(); } catch { } }));
            };

            finish = delegate(bool useDefaults)
            {
                if (finished) return;
                finished = true;
                try { if (keyH != null) win.PreviewKeyDown -= keyH; } catch { }
                try
                {
                    if (useDefaults)
                    {
                        Settings.Set("layout", layout0); Settings.Set("accent", accent0);
                        Settings.Set("xmasOn", xOn0); Settings.Set("xmasStyle", xStyle0); XmasCfg.Set(XmasDir, "on", desk0 ? "1" : "0");
                        ApplyLayout(); ApplyLook();
                    }
                    else
                    {
                        string n = Greeting.CleanName(nameText);
                        if (n.Length > 0) { Settings.Set("avatarDisplay", n); LoadAvatarUi(); }
                    }
                }
                catch { }
                try { if (appRoot != null) appRoot.IsEnabled = true; } catch { }
                OverlayClose();
                try { if (done != null) done(); } catch { }
            };

            skip.Click += delegate { finish(true); };
            back.Click += delegate { if (step > 0) { step--; render(); } };
            next.Click += delegate { advance(); };
            // Escape goes one step back; on the first step it is the same as Skip
            keyH = delegate(object s, KeyEventArgs e)
            {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                if (step > 0) { step--; render(); } else finish(true);
            };
            win.PreviewKeyDown += keyH;
            try
            {
                if (appRoot != null) appRoot.IsEnabled = false;
                render();
            }
            catch { finish(true); }
        }
    }
}
