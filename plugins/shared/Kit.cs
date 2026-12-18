// Shared by the official plugins: the same helper names as inside Quillion, so a part of Quillion can move to a
// plugin with few changes. Each official plugin is built with this file (plugins/build.ps1).
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace Quillion.Kit
{
    public abstract class KitPlugin : Plugin
    {
        /// The page made from this plugin's .xaml (see LoadPage), so E<T>(name) finds its parts.
        protected FrameworkElement page;
        protected Window win { get { return Q.Window; } }
        protected bool isAdmin { get { return Q.IsAdmin; } }
        protected bool selfTest { get { return Q.Testing; } }
        protected static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        protected T E<T>(string name) where T : class
        {
            var x = page == null ? null : page.FindName(name) as T;
            return x ?? (Q.Window == null ? null : Q.Window.FindName(name) as T);
        }
        /// Reads Name.xaml that is built into this plugin. Use DynamicResource for the styles of Quillion.
        protected FrameworkElement LoadPage(string name)
        {
            using (var s = GetType().Assembly.GetManifestResourceStream(name + ".xaml"))
            using (var r = new StreamReader(s))
                page = (FrameworkElement)XamlReader.Parse(r.ReadToEnd());
            return page;
        }

        protected TextBlock TeamText(string text, string style, double top = 0) { return Q.Text(text, style, top); }
        protected Button TeamButton(string text, string style, Action<Button> run) { return Q.Button(text, style, run); }
        protected StackPanel PfSection(Panel to, string title) { return Q.Section(to, title); }
        protected static Grid TwoSides(FrameworkElement l, FrameworkElement r) { return Q.TwoSides(l, r); }
        protected static void Themed(FrameworkElement e, DependencyProperty p, string key) { Q.Theme(e, p, key); }
        protected static SolidColorBrush Brush(string hex) { return Q.Hex(hex); }
        protected Border TeamRow(UIElement child) { return Q.Row(child); }
        protected TextBlock TeamLine(string text, bool strong) { return Q.Line(text, strong); }
        protected void Log(string msg, string level = "info") { Q.Log(msg, level); }
        protected MessageBoxResult Ask(string text, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage icon = MessageBoxImage.Information) { return Q.Ask(text, buttons, icon); }
        protected void Shot(string name) { Q.Shot(name); }
        protected static void DoEvents() { Q.DoEvents(); }
        protected void Open(string pageId) { Q.Open(pageId); }
        protected string logDir { get { return Q.DataDir; } }
        /// For tests: wait while the window keeps drawing.
        protected static void wait(double seconds) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.Elapsed.TotalSeconds < seconds) { Q.DoEvents(); System.Threading.Thread.Sleep(15); } }
        protected void SetButtonActive(string name, bool active) { E<Button>(name).Style = (Style)win.FindResource(active ? "On" : "Ghost"); }
        protected void FrameGenSoon(object game) { Q.FrameGen(); }
        /// Work on another thread, then done on the window thread.
        protected void Bg<T>(string label, Func<T> work, Action<T> done)
        {
            Q.Busy(1);
            System.Threading.Tasks.Task.Run(work).ContinueWith(t => Q.UI(() =>
            {
                Q.Busy(-1);
                if (t.IsFaulted) { Log(label + " failed: " + t.Exception.GetBaseException().Message, "error"); return; }
                try { done(t.Result); } catch (Exception ex) { Log(label + ": " + ex.Message, "error"); }
            }));
        }
    }
}
