// Quillion - smooth motion like the website: smooth mouse-wheel scrolling, and cards that glide in
// when they scroll into view. Only runs while something moves; switched off with Settings › Page animations.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Pulse
{
    public partial class PulseApp
    {
        // ------------------------------------------------------------ smooth scrolling
        ScrollViewer glideSv;
        double glideTarget, glidePos; // our own smooth position: Windows applies a new offset a frame later
        TimeSpan glideTime;
        bool glideHooked;
        // QUILLION_MOTIONLOG=<file>: writes how many frames each glide got (for testing smoothness)
        static readonly string motionLog = Environment.GetEnvironmentVariable("QUILLION_MOTIONLOG");
        int glideFrames; DateTime glideStart;

        void WireMotion()
        {
            win.PreviewMouseWheel += OnSmoothWheel;
            win.PreviewMouseDown += (s, e) => StopGlide(); // grabbing the scrollbar (or any click) stops the glide
            foreach (var p in Pages)
            {
                var sv = E<FrameworkElement>("Page" + p) as ScrollViewer;
                if (sv != null) sv.ScrollChanged += (s, e) => { if (e.VerticalChange != 0 || e.ViewportHeightChange != 0) RevealInView((ScrollViewer)s); };
            }
        }

        static ScrollViewer ScrollerUnder(DependencyObject d, int dir)
        {
            for (; d != null; d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            {
                var sv = d as ScrollViewer;
                if (sv == null || sv.ScrollableHeight <= 0 || sv.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled) continue;
                // the innermost list that can still move this way gets the wheel; at its end the page takes over
                if (dir > 0 ? sv.VerticalOffset < sv.ScrollableHeight - 0.5 : sv.VerticalOffset > 0.5) return sv;
            }
            return null;
        }

        void OnSmoothWheel(object sender, MouseWheelEventArgs e)
        {
            if (!Motion || Keyboard.Modifiers != ModifierKeys.None) return;
            var src = e.OriginalSource as DependencyObject;
            if (FindParent<ComboBox>(src) != null || FindParent<Slider>(src) != null) return;
            int dir = e.Delta < 0 ? 1 : -1;
            var sv = ScrollerUnder(src, dir);
            if (sv == null) return;
            e.Handled = true;
            if (sv != glideSv || !glideHooked) { StopGlide(); glideSv = sv; glideTarget = glidePos = sv.VerticalOffset; }
            // one wheel notch = 140 px; quick notches add up, so a fast flick travels far
            glideTarget = Math.Max(0, Math.Min(sv.ScrollableHeight, glideTarget - e.Delta * (140.0 / 120)));
            if (!glideHooked) { CacheForGlide(sv, true); glideHooked = true; glideTime = TimeSpan.Zero; glideFrames = 0; glideStart = DateTime.Now; CompositionTarget.Rendering += GlideFrame; }
        }

        void GlideFrame(object sender, EventArgs e)
        {
            var sv = glideSv;
            if (sv == null || !sv.IsVisible) { StopGlide(); return; }
            // time-based, so it feels the same at 60, 120 or 144 Hz; Rendering can fire twice per frame
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (now == glideTime) return;
            double dt = glideTime == TimeSpan.Zero ? 1 / 60.0 : Math.Min(0.05, (now - glideTime).TotalSeconds);
            glideTime = now; glideFrames++;
            // ease-out "zoom": covers most of the way fast, then a long soft landing (~0.45 s)
            glidePos += (glideTarget - glidePos) * (1 - Math.Exp(-dt * (Budget.Max ? 5.5 : Budget.Mb >= 600 ? 6.5 : 7.5)));
            if (Math.Abs(glideTarget - glidePos) < 0.4) glidePos = glideTarget;
            sv.ScrollToVerticalOffset(glidePos);
            if (glidePos == glideTarget) StopGlide();
        }

        void StopGlide()
        {
            if (!glideHooked) return;
            CompositionTarget.Rendering -= GlideFrame; glideHooked = false;
            if (glideSv != null) CacheForGlide(glideSv, false);
            if (motionLog != null)
            {
                double secs = (DateTime.Now - glideStart).TotalSeconds;
                try { System.IO.File.AppendAllText(motionLog, string.Format("glide {0:0.00}s {1} frames = {2:0} fps\r\n", secs, glideFrames, glideFrames / Math.Max(0.01, secs))); } catch { }
            }
        }

        static T FindParent<T>(DependencyObject d) where T : DependencyObject
        {
            for (; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
                if (d is T) return (T)d;
            return null;
        }

        // ------------------------------------------------------------ cards glide in when they scroll into view
        readonly HashSet<FrameworkElement> waiting = new HashSet<FrameworkElement>();
        static readonly DoubleAnimation HoldHidden = new DoubleAnimation(0, TimeSpan.Zero);

        /// After a page switch: every card below the visible part waits (invisible) until you scroll to it.
        void HideBelowFold(ScrollViewer sv, int alreadyAnimated)
        {
            var stack = sv.Content as Panel;
            if (stack == null) return;
            foreach (var el in stack.Children.OfType<FrameworkElement>().Where(c => c.Visibility == Visibility.Visible).Skip(alreadyAnimated))
            {
                if (TopIn(sv, el) < sv.ViewportHeight - 10) continue;
                el.BeginAnimation(UIElement.OpacityProperty, HoldHidden);
                waiting.Add(el);
            }
        }

        static double TopIn(ScrollViewer sv, FrameworkElement el)
        {
            try { return el.TranslatePoint(new Point(0, 0), sv).Y; } catch { return 0; }
        }

        void RevealInView(ScrollViewer sv)
        {
            if (waiting.Count == 0) return;
            var ease = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut };
            int n = 0;
            foreach (var el in waiting.ToList())
            {
                if (FindParent<ScrollViewer>(VisualTreeHelper.GetParent(el)) != sv) continue;
                if (TopIn(sv, el) > sv.ViewportHeight - 30) continue;
                waiting.Remove(el);
                GlideIn(el, n++ * 60, ease);
            }
        }

        /// Fade + slide up from 34 px, with a soft landing - the same feel as the website.
        void GlideIn(FrameworkElement el, int delayMs, IEasingFunction ease)
        {
            var tt = el.RenderTransform as TranslateTransform;
            if (tt == null)
            {
                if (el.RenderTransform != null && el.RenderTransform != Transform.Identity) { el.BeginAnimation(UIElement.OpacityProperty, null); return; }
                tt = new TranslateTransform(); el.RenderTransform = tt;
            }
            var begin = TimeSpan.FromMilliseconds(delayMs);
            var fade = new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(420))) { BeginTime = begin };
            var move = new DoubleAnimation(34, 0, new Duration(TimeSpan.FromMilliseconds(650))) { BeginTime = begin, EasingFunction = ease };
            move.Completed += (s, e) => { el.BeginAnimation(UIElement.OpacityProperty, null); tt.BeginAnimation(TranslateTransform.YProperty, null); };
            tt.BeginAnimation(TranslateTransform.YProperty, move);
            el.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        /// Leaving a page: anything still waiting becomes normal again (so nothing can stay invisible).
        void ReleaseWaiting()
        {
            foreach (var el in waiting) el.BeginAnimation(UIElement.OpacityProperty, null);
            waiting.Clear();
            StopGlide();
        }
    }
}
