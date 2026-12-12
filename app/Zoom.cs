// Quillion - "App size": makes everything in the window smaller or bigger (70% - 130%), like zoom in a browser.
// Settings › App size, or Ctrl with + and - (Ctrl+0 = 100%), or Ctrl and the mouse wheel.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace Pulse
{
    public partial class PulseApp
    {
        const int ZoomMin = 70, ZoomMax = 130;
        const double BaseMinWidth = 1090, BaseMinHeight = 620, BaseCaption = 44;
        static int uiZoom = 100;
        readonly ScaleTransform zoomScale = new ScaleTransform(1, 1);

        /// Called before the window opens, so it never jumps in size.
        void SetupZoom()
        {
            int v;
            uiZoom = int.TryParse(Environment.GetEnvironmentVariable("QUILLION_ZOOM") /* tests */ ?? Settings.Get("uiZoom"), out v) ? v : 100;
            ((FrameworkElement)E<Border>("Root").Child).LayoutTransform = zoomScale;
            ApplyZoom(uiZoom);
            if (uiZoom > 100) { win.Width *= uiZoom / 100.0; win.Height *= uiZoom / 100.0; } // bigger app, bigger window (fitted to the screen next)
            E<Button>("BtnZoomOut").Click += (s, e) => ChangeZoom(uiZoom - 10);
            E<Button>("BtnZoomIn").Click += (s, e) => ChangeZoom(uiZoom + 10);
            E<Button>("BtnZoomReset").Click += (s, e) => ChangeZoom(100);
            win.PreviewKeyDown += (s, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.Control) return;
                if (e.Key == Key.OemPlus || e.Key == Key.Add) ChangeZoom(uiZoom + 10);
                else if (e.Key == Key.OemMinus || e.Key == Key.Subtract) ChangeZoom(uiZoom - 10);
                else if (e.Key == Key.D0 || e.Key == Key.NumPad0) ChangeZoom(100);
                else return;
                e.Handled = true;
            };
            win.PreviewMouseWheel += (s, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.Control || e.Delta == 0) return;
                ChangeZoom(uiZoom + (e.Delta > 0 ? 10 : -10));
                e.Handled = true;
            };
        }

        /// The biggest size that still fits on this screen.
        static int ZoomLimit()
        {
            var wa = SystemParameters.WorkArea;
            int fit = (int)(Math.Min((wa.Width - 20) / BaseMinWidth, (wa.Height - 20) / BaseMinHeight) * 10) * 10;
            return Math.Max(ZoomMin, Math.Min(ZoomMax, fit));
        }

        void ChangeZoom(int percent)
        {
            int before = uiZoom;
            ApplyZoom(percent);
            if (uiZoom == before) return;
            Settings.Set("uiZoom", uiZoom.ToString());
            SetHover(null);
            if (Budget.CacheAlways) { UncacheAll(); CachePage(curPage); } // sharp at the new size
            win.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => { if (curPage != null) MovePill(curPage, false); }));
        }

        void ApplyZoom(int percent)
        {
            uiZoom = Math.Max(ZoomMin, Math.Min(ZoomLimit(), percent));
            double z = uiZoom / 100.0;
            zoomScale.ScaleX = zoomScale.ScaleY = z;
            win.MinWidth = BaseMinWidth * z; win.MinHeight = BaseMinHeight * z;
            var chrome = WindowChrome.GetWindowChrome(win);
            if (chrome != null)
            {
                if (chrome.IsFrozen) { chrome = (WindowChrome)chrome.Clone(); WindowChrome.SetWindowChrome(win, chrome); }
                chrome.CaptionHeight = BaseCaption * z; // the strip you drag the window with
            }
            E<TextBlock>("ZoomValue").Text = uiZoom + "%";
            E<Button>("BtnZoomOut").IsEnabled = uiZoom > ZoomMin;
            E<Button>("BtnZoomIn").IsEnabled = uiZoom < ZoomLimit();
            E<Button>("BtnZoomReset").IsEnabled = uiZoom != 100;
        }
    }
}
