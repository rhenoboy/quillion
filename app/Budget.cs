// Quillion - "Smoothness & RAM": how much RAM Quillion may use (75 MB up to 1 GB).
// More RAM = smoother: the graphics card draws the app, no memory trimming, cached pages, full refresh rate.
using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Pulse
{
    static class Budget
    {
        public static readonly int[] Levels = { 75, 150, 300, 600, 1000 };
        /// The chosen budget in MB (changes live when you move the slider).
        public static int Mb = 75;
        /// Whether the graphics card draws Quillion - only changes after a restart.
        public static bool GpuAtStart;

        public static int Snap(int v)
        {
            return Levels.OrderBy(l => Math.Abs(l - v)).First();
        }

        public static void Load()
        {
            int v;
            string test = Environment.GetEnvironmentVariable("QUILLION_BUDGET"); // only for tests
            Mb = int.TryParse(test ?? Settings.Get("ramBudget"), out v) ? Snap(v) : 75;
            GpuAtStart = Mb >= 150;
            ApplyCap();
        }

        public static void ApplyCap()
        {
            Native.RamCap = Mb <= 75 ? 72L * 1024 * 1024 : Mb * 1024L * 1024;
        }

        public static bool Gpu { get { return Mb >= 150; } }
        /// From 300 MB: Quillion stops giving its memory back to Windows while open (that causes hitches).
        public static bool NoTrim { get { return Mb >= 300; } }
        /// From 300 MB: the page is drawn once as a picture while it scrolls; from 600 MB always.
        public static bool CacheWhileScrolling { get { return GpuAtStart && Mb >= 300; } }
        public static bool CacheAlways { get { return GpuAtStart && Mb >= 600; } }
        public static bool Max { get { return Mb >= 1000; } }

        public static string Describe(int mb)
        {
            switch (mb)
            {
                case 75: return "Light - the smallest Quillion. Your CPU draws the app (about 35 FPS animations).";
                case 150: return "Smooth - your graphics card draws Quillion: animations and scrolling at about 60 FPS.";
                case 300: return "Smoother - also no memory trimming while you use it (no hitches), and pages glide as one picture while you scroll.";
                case 600: return "Ultra smooth - pages are always kept ready as pictures, and animations run at your screen's full refresh rate.";
                default: return "Maximum - everything on: highest image quality, longer and softer motion, nothing is ever trimmed.";
            }
        }

        public static string Name(int mb) { return mb >= 1000 ? "1 GB" : mb + " MB"; }
    }

    public partial class PulseApp
    {
        /// Called at startup before the window exists: render mode, garbage collector and frame rate.
        static void ApplyBudgetAtStart()
        {
            Budget.Load();
            if (!Budget.GpuAtStart)
                RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly; // low-memory mode
            System.Runtime.GCSettings.LatencyMode = Budget.Mb >= 300 ? System.Runtime.GCLatencyMode.SustainedLowLatency
                : Budget.GpuAtStart ? System.Runtime.GCLatencyMode.Interactive : System.Runtime.GCLatencyMode.Batch;
            if (Budget.Mb >= 600)
            {
                int hz = 60;
                try { var cur = Screen.Current(); if (cur != null && cur.Length > 2 && cur[2] > 1) hz = cur[2]; } catch { }
                try { Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline), new FrameworkPropertyMetadata { DefaultValue = Math.Max(60, hz) }); } catch { }
            }
        }

        void WireBudget()
        {
            var slider = E<Slider>("RamBudget");
            slider.Value = Array.IndexOf(Budget.Levels, Budget.Mb);
            slider.ValueChanged += (s, e) =>
            {
                Budget.Mb = Budget.Levels[(int)Math.Round(slider.Value)];
                Budget.ApplyCap();
                Native.CapSelf();
                Settings.Set("ramBudget", Budget.Mb.ToString());
                if (Budget.CacheAlways) CachePage(curPage); else UncacheAll();
                RenderBudget();
                ApplyWallpaper(); // a moving background starts or stops with the budget
            };
            E<Button>("BtnBudgetRestart").Click += (s, e) => RestartQuillion();
            RenderBudget();
            if (Budget.Max) RenderOptions.SetBitmapScalingMode(win, BitmapScalingMode.HighQuality);
        }

        void RenderBudget()
        {
            E<TextBlock>("RamBudgetValue").Text = Budget.Name(Budget.Mb);
            E<TextBlock>("RamBudgetText").Text = Budget.Describe(Budget.Mb);
            bool restart = Budget.Gpu != Budget.GpuAtStart;
            E<FrameworkElement>("BudgetRestartRow").Visibility = restart ? Visibility.Visible : Visibility.Collapsed;
        }

        /// Restarts Quillion (same rights: an administrator Quillion stays administrator).
        void RestartQuillion()
        {
            try
            {
                Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--restart") { UseShellExecute = false });
                Application.Current.Shutdown();
            }
            catch (Exception ex) { Log("Could not restart: " + ex.Message, "warn"); }
        }

        // ------------------------------------------------------------ cached pages (drawn once as a picture by the graphics card)
        static BitmapCache NewCache() { return new BitmapCache { EnableClearType = true, SnapsToDevicePixels = true, RenderAtScale = uiZoom / 100.0 }; }

        void CachePage(string name)
        {
            if (!Budget.GpuAtStart || name == null) return;
            var sv = E<FrameworkElement>("Page" + name) as ScrollViewer;
            var content = sv != null ? sv.Content as UIElement : null;
            if (content != null && content.CacheMode == null) content.CacheMode = NewCache();
        }

        void UncacheAll()
        {
            foreach (var p in Pages)
            {
                var sv = E<FrameworkElement>("Page" + p) as ScrollViewer;
                var content = sv != null ? sv.Content as UIElement : null;
                if (content != null) content.CacheMode = null;
            }
        }

        void CacheForGlide(ScrollViewer sv, bool on)
        {
            if (!Budget.CacheWhileScrolling || Budget.CacheAlways) return;
            var content = sv.Content as UIElement;
            if (content != null) content.CacheMode = on ? NewCache() : null;
        }
    }
}
