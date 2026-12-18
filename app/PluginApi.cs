// Quillion - what a plugin can use. A plugin is a .qln file: a zip with plugin.json, plugin.dll and a signature.
// The dll is built against Quillion.exe and has one class that extends Quillion.Plugin. See plugins/README.md.
// Keep this file stable: plugins that are already out there are built against it.
using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// official plugins may also use the inside of Quillion (settings, the desk user, ...); they are built from this repository
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Quillion.Plugin.ping")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Quillion.Plugin.getapps")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Quillion.Plugin.fasterapps")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Quillion.Plugin.launcher")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Quillion.Plugin.planner")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Quillion.Plugin.colors")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Quillion.Plugin.lyrics")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Quillion.Plugin.crosshair")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Quillion.Plugin.laptop")]

namespace Quillion
{
    /// One plugin. Quillion makes it once, calls Start, and then Show each time you open one of its pages.
    public abstract class Plugin
    {
        /// Its own id from plugin.json, like "ping".
        public string Id { get; internal set; }
        /// Once, after Quillion has started.
        public virtual void Start() { }
        /// One of its pages opens. body is empty: fill it.
        public virtual void Show(string page, StackPanel body) { }
        /// You go to another page.
        public virtual void Leave(string page) { }
        /// true: Quillion watches for games, also while it is minimized, and calls GameChanged.
        public virtual bool WatchGames { get { return false; } }
        /// A game came to the front (its name), or no game any more (null).
        public virtual void GameChanged(string game) { }
        /// Quillion closes, or the plugin is removed: undo everything that must not stay on.
        public virtual void Closing() { }
        /// Its switches. They show on its pages with Q.TweakList, and "Apply all" also uses the recommended ones.
        public virtual IEnumerable<PluginTweak> Tweaks() { return new PluginTweak[0]; }
        /// About once a second while Quillion follows the music (Spotify).
        public virtual void MusicTick() { }
        /// Checks for --profiletest: call ok(what, worked) for each check.
        public virtual void Test(Action<string, bool> ok) { }
    }

    /// A switch, like the tweaks of Quillion itself.
    public sealed class PluginTweak
    {
        public string Id, Name, Desc, Note;
        public bool Admin, Recommended, Advanced;
        public Func<bool> IsOn, Available;
        public Action TurnOn, TurnOff;
    }

    /// Everything a plugin may use from Quillion.
    public static class Q
    {
        internal static Pulse.PulseApp App;
        public static string Version { get { return Pulse.PulseApp.AppVersion; } }
        /// Quillion runs as administrator.
        public static bool IsAdmin { get { return App != null && App.PlugIsAdmin; } }
        /// A test is running: change nothing on this PC.
        public static bool Testing { get { return App == null || App.PlugTesting; } }
        /// The game in front, or null.
        public static string Game { get { return App == null ? null : App.PlugGame; } }
        public static Window Window { get { return App == null ? null : App.PlugWindow; } }

        /// Saved settings. Use keys that start with your plugin id, like "ping.mode".
        public static string Get(string key) { return Pulse.Settings.Get(key); }
        public static void Set(string key, string value) { Pulse.Settings.Set(key, value); }

        /// A line at the bottom of Quillion. kind: info, ok, warn or error.
        public static void Log(string text, string kind = "info") { if (App != null) App.PlugLog(text, kind); }
        /// Run code on the window thread, from another thread.
        public static void UI(Action a) { if (App != null) App.PlugWindow.Dispatcher.BeginInvoke(a); }
        /// Open a page of Quillion, like "Laptop", or one of a plugin.
        public static void Open(string page) { if (App != null) App.PlugOpen(page); }

        // ---- the look of Quillion
        /// style: H1, H2, CardTitle, Small, Sub, Label, Value.
        public static TextBlock Text(string text, string style = "Small", double top = 0) { return App.PlugText(text, style, top); }
        /// kind: Primary, Ghost or Quiet.
        public static Button Button(string text, string kind, Action<Button> click) { return App.PlugButton(text, kind, click); }
        /// A card with a title (or none) under to; put its content in the panel it gives back.
        public static StackPanel Section(Panel to, string title) { return App.PlugSection(to, title); }
        /// Left and right on one line.
        public static Grid TwoSides(FrameworkElement left, FrameworkElement right) { return App.PlugTwoSides(left, right); }
        /// A colour of the theme, that follows when you change the theme: Text, Muted, Accent, AccentText, Card, Inset, NavActive...
        public static void Theme(FrameworkElement e, DependencyProperty p, string key) { e.SetResourceReference(p, key); }
        public static SolidColorBrush Hex(string hex) { return (SolidColorBrush)new BrushConverter().ConvertFromString(hex); }
        /// Gets the PC ready for a game: best performance, RAM freed, Resolution Boost if it is on. Says what it did.
        public static List<string> Boost() { return App.PlugBoost(); }
        /// The game is the window in front right now (not only running).
        public static bool GameInFront { get { return App != null && App.PlugGameInFront(); } }
        /// The folder where Quillion keeps its own files for the person at the desk.
        public static string DataDir { get { return App == null ? null : App.PlugDataDir; } }
        /// Turns on Frame Gen (Lossless Scaling) for the next game, when it is installed.
        public static void FrameGen() { if (App != null) App.PlugFrameGen(); }
        /// Work is busy (+1) or done (-1): Quillion shows it, and tests wait for it.
        public static void Busy(int change) { if (App != null) App.PlugBusy(change); }
        /// A question with buttons, like a message box of Quillion.
        public static MessageBoxResult Ask(string text, MessageBoxButton buttons = MessageBoxButton.OK, MessageBoxImage icon = MessageBoxImage.Information) { return App.PlugAsk(text, buttons, icon); }
        /// A line in a list: a thin rule under it.
        public static Border Row(UIElement child) { return App.PlugRow(child); }
        /// One line of text that ends in "..." when it is too long.
        public static TextBlock Line(string text, bool strong) { return App.PlugLine(text, strong); }
        /// A setting only for now, not saved (tests).
        public static void SetMem(string key, string value) { Pulse.Settings.SetMem(key, value); }
        /// A key combination with Ctrl+Shift, like 'K'. false when another app has it.
        public static bool Hotkey(char key, Action run) { return App != null && App.PlugHotkey(key, run); }
        /// For tests: let the window draw, and save a picture of it.
        public static void DoEvents() { Pulse.PulseApp.PlugDoEvents(); }
        public static void Shot(string name) { if (App != null) App.PlugShot(name); }
        /// Is a switch of Quillion on, like "lap_wifi"? null when this PC does not have it.
        public static bool? IsOn(string tweakId) { return App == null ? null : App.PlugIsOn(tweakId); }
        /// The switches of this plugin, under a header.
        public static void TweakList(Plugin p, StackPanel to, string header) { App.PlugTweakList(p, to, header); }

        /// Runs a program and waits; a name without a folder is taken from Windows\System32. Gives the exit code.
        public static int Run(string exe, string args, out string output, int timeoutMs = 60000)
        {
            if (exe.IndexOf('\\') < 0) exe = Pulse.Shell.Sys(exe);
            return Pulse.Shell.Run(exe, args, out output, Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage), timeoutMs);
        }
    }
}
