// Quillion - launcher: finds the apps and games on this PC (Start menu, Steam, Epic) and starts them.
// "Boost & play" frees RAM and switches to best performance first, so the game gets as much memory as possible.
// Everything starts as the signed-in user (never as administrator) and nothing is sent anywhere.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Pulse
{
    class LaunchItem
    {
        public string Name, Target, Source, IconFile;
        public bool Game;
        public ImageSource Icon;
    }

    static class AppScanner
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO { public IntPtr hIcon; public int iIcon; public uint attr; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO info, uint size, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        static readonly string[] Skip = { "uninstall", "unins", "readme", "read me", "help", "manual", "documentation", "website", "release notes", "license", "support", "remove", "repair", "changelog", "update", "setup" };
        static readonly string[] GameWords = { "roblox", "minecraft", "fortnite", "valorant", "league of legends", "game" };
        static readonly string[] NotGameNames = { "epic games launcher", "steam", "battle.net", "ea app", "ubisoft connect", "xbox", "game bar", "gaming services" };
        // Start menu folders with Windows / Office tools - not something to launch from a game launcher
        static readonly string[] ToolFolders = { "\\administrative tools\\", "\\system tools\\", "\\accessibility\\", "\\windows powershell\\", "\\accessories\\", "\\windows tools\\", "hulpprogramma", "office tools", "\\startup\\", "\\maintenance\\" };
        static readonly string[] ToolNames = { "odbc", "microsoft intune", "telemetr", "taalvoorkeuren", "language preferences", "spreadsheet compare", "control panel", "configuratiescherm", "registry editor", "register-editor" };

        /// Runs on its own STA thread (Shell icons and shortcuts need it).
        public static List<LaunchItem> Scan()
        {
            List<LaunchItem> result = null;
            var t = new Thread(() => { try { result = ScanNow(); } catch { result = new List<LaunchItem>(); } });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start(); t.Join();
            return result ?? new List<LaunchItem>();
        }

        static List<LaunchItem> ScanNow()
        {
            var items = new Dictionary<string, LaunchItem>(StringComparer.OrdinalIgnoreCase);
            Action<LaunchItem> add = it =>
            {
                if (string.IsNullOrWhiteSpace(it.Name)) return;
                LaunchItem old;
                if (items.TryGetValue(it.Name, out old)) { if (it.Game && !old.Game) items[it.Name] = it; return; }
                items[it.Name] = it;
            };
            foreach (var g in SteamGames()) add(g);
            foreach (var g in EpicGames()) add(g);
            foreach (var a in StartMenu()) add(a);
            foreach (var g in StoreGames()) add(g);
            var list = items.Values.OrderByDescending(i => i.Game).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var i in list) i.Icon = IconOf(i.IconFile ?? i.Target);
            return list;
        }

        // ------------------------------------------------------------ Start menu (.lnk and Steam .url shortcuts)
        static IEnumerable<LaunchItem> StartMenu()
        {
            var dirs = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft\\Windows\\Start Menu\\Programs"),
                Path.Combine(DeskUser.Profile, "AppData\\Roaming\\Microsoft\\Windows\\Start Menu\\Programs"),
                Path.Combine(DeskUser.Profile, "Desktop"),
            };
            object shell = null;
            try { shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); } catch { }
            foreach (var dir in dirs.Where(Directory.Exists))
            {
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".url", StringComparison.OrdinalIgnoreCase)).ToList(); }
                catch { continue; }
                foreach (var f in files)
                {
                    string name = Path.GetFileNameWithoutExtension(f);
                    string low = name.ToLowerInvariant(), fl = f.ToLowerInvariant();
                    if (Skip.Any(s => low.Contains(s)) || ToolNames.Any(s => low.StartsWith(s)) || ToolFolders.Any(s => fl.Contains(s))) continue;
                    if (f.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
                    {
                        // only game links from Steam / Epic (no web pages)
                        string text; try { text = File.ReadAllText(f); } catch { continue; }
                        var url = Regex.Match(text, @"URL=(steam://rungameid/\d+|com\.epicgames\.launcher://\S+)");
                        if (!url.Success) continue;
                        var icon = Regex.Match(text, @"IconFile=(.+)");
                        yield return new LaunchItem { Name = name, Target = url.Groups[1].Value.Trim(), Source = url.Value.Contains("steam") ? "Steam" : "Epic Games", Game = true, IconFile = icon.Success ? icon.Groups[1].Value.Trim() : null };
                        continue;
                    }
                    string target = null;
                    try
                    {
                        if (shell != null)
                        {
                            var sc = shell.GetType().InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { f });
                            target = (string)sc.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, sc, null);
                            Marshal.ReleaseComObject(sc);
                        }
                    }
                    catch { }
                    string tl = (target ?? "").ToLowerInvariant();
                    if (tl.EndsWith(".chm") || tl.EndsWith(".txt") || tl.EndsWith(".pdf") || tl.EndsWith(".html") || tl.EndsWith(".url")) continue;
                    if (tl.Contains("\\windows\\system32\\") && !low.Contains("terminal")) continue; // Windows tools stay in Windows
                    bool game = !NotGameNames.Any(n => low == n || low.StartsWith(n + " ")) && (Games.IsGamePath(tl) || GameWords.Any(w => low.Contains(w)) || Games.KnownName(name));
                    yield return new LaunchItem { Name = name, Target = f, Source = "Start menu", Game = game, IconFile = f };
                }
            }
            if (shell != null) Marshal.ReleaseComObject(shell);
        }

        // ------------------------------------------------------------ Steam (every library folder)
        internal static IEnumerable<LaunchItem> SteamGames()
        {
            string steam = Reg.Str("HKLM\\SOFTWARE\\WOW6432Node\\Valve\\Steam", "InstallPath") ?? Reg.Str("HKLM\\SOFTWARE\\Valve\\Steam", "InstallPath");
            if (steam == null || !Directory.Exists(steam)) yield break;
            var libs = new List<string> { steam };
            try
            {
                string vdf = File.ReadAllText(Path.Combine(steam, "steamapps\\libraryfolders.vdf"));
                foreach (Match m in Regex.Matches(vdf, "\"path\"\\s+\"([^\"]+)\"")) libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            }
            catch { }
            foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string apps = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(apps)) continue;
                string[] manifests; try { manifests = Directory.GetFiles(apps, "appmanifest_*.acf"); } catch { continue; }
                foreach (var mf in manifests)
                {
                    string acf; try { acf = File.ReadAllText(mf); } catch { continue; }
                    string id = Regex.Match(acf, "\"appid\"\\s+\"(\\d+)\"").Groups[1].Value, name = Regex.Match(acf, "\"name\"\\s+\"([^\"]+)\"").Groups[1].Value;
                    string dir = Regex.Match(acf, "\"installdir\"\\s+\"([^\"]+)\"").Groups[1].Value;
                    if (id == "" || name == "" || id == "228980" || name.StartsWith("Steamworks", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Proton", StringComparison.OrdinalIgnoreCase) || name.Contains("Redistributable")) continue;
                    yield return new LaunchItem { Name = name, Target = "steam://rungameid/" + id, Source = "Steam", Game = true, IconFile = FirstExe(Path.Combine(apps, "common", dir)) };
                }
            }
        }

        // ------------------------------------------------------------ Epic Games
        internal static IEnumerable<LaunchItem> EpicGames()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic\\EpicGamesLauncher\\Data\\Manifests");
            if (!Directory.Exists(dir)) yield break;
            string[] files; try { files = Directory.GetFiles(dir, "*.item"); } catch { yield break; }
            foreach (var f in files)
            {
                string j; try { j = File.ReadAllText(f); } catch { continue; }
                Func<string, string> v = k => { var m = Regex.Match(j, "\"" + k + "\"\\s*:\\s*\"([^\"]*)\""); return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\") : ""; };
                if (Regex.IsMatch(j, "\"bIsIncompleteInstall\"\\s*:\\s*true")) continue;
                string name = v("DisplayName"), ns = v("CatalogNamespace"), item = v("CatalogItemId"), app = v("AppName");
                if (name == "" || app == "" || Regex.IsMatch(j, "\"bIsApplication\"\\s*:\\s*false") || name.EndsWith("content", StringComparison.OrdinalIgnoreCase)) continue;
                string exe = v("LaunchExecutable"), loc = v("InstallLocation");
                yield return new LaunchItem
                {
                    Name = name, Source = "Epic Games", Game = true,
                    Target = "com.epicgames.launcher://apps/" + Uri.EscapeDataString(ns) + "%3A" + Uri.EscapeDataString(item) + "%3A" + Uri.EscapeDataString(app) + "?action=launch&silent=true",
                    IconFile = exe != "" && loc != "" ? Path.Combine(loc, exe).Replace('/', '\\') : null,
                };
            }
        }

        // ------------------------------------------------------------ Microsoft Store games (Roblox, Minecraft...): no shortcut files,
        // so they are read from the Windows "Apps" folder and started by their app id
        internal static IEnumerable<LaunchItem> StoreGames()
        {
            var found = new List<LaunchItem>();
            try
            {
                var shellApp = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                var folder = shellApp.GetType().InvokeMember("NameSpace", System.Reflection.BindingFlags.InvokeMethod, null, shellApp, new object[] { "shell:AppsFolder" });
                var items = folder.GetType().InvokeMember("Items", System.Reflection.BindingFlags.InvokeMethod, null, folder, null);
                int count = (int)items.GetType().InvokeMember("Count", System.Reflection.BindingFlags.GetProperty, null, items, null);
                for (int n = 0; n < count; n++)
                {
                    var it = items.GetType().InvokeMember("Item", System.Reflection.BindingFlags.InvokeMethod, null, items, new object[] { n });
                    string name = (string)it.GetType().InvokeMember("Name", System.Reflection.BindingFlags.GetProperty, null, it, null);
                    string id = (string)it.GetType().InvokeMember("Path", System.Reflection.BindingFlags.GetProperty, null, it, null);
                    Marshal.ReleaseComObject(it);
                    if (string.IsNullOrEmpty(id) || !id.Contains("!")) continue; // only Store apps have an id like Publisher.App_xxx!App
                    string low = (name ?? "").ToLowerInvariant();
                    if (NotGameNames.Any(x => low == x || low.StartsWith(x + " ")) || !(Games.KnownName(name) || GameWords.Any(w => low.Contains(w)))) continue;
                    found.Add(new LaunchItem { Name = name, Target = "shell:AppsFolder\\" + id, Source = "Microsoft Store", Game = true });
                }
                Marshal.ReleaseComObject(items); Marshal.ReleaseComObject(folder); Marshal.ReleaseComObject(shellApp);
            }
            catch { }
            return found;
        }

        static string FirstExe(string dir)
        {
            try { return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.exe").OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault() : null; }
            catch { return null; }
        }

        /// The Windows icon of a file or shortcut (32 px), frozen so any thread can use it.
        static ImageSource IconOf(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Contains("://")) return null;
            try
            {
                var info = new SHFILEINFO();
                SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info), 0x100 /*SHGFI_ICON*/);
                if (info.hIcon == IntPtr.Zero) return null;
                try
                {
                    var img = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(32, 32));
                    img.Freeze();
                    return img;
                }
                finally { DestroyIcon(info.hIcon); }
            }
            catch { return null; }
        }
    }

    public partial class PulseApp
    {
        List<LaunchItem> lnItems;
        string lnFilter = "all";
        bool lnScanning;

        void WireLauncher()
        {
            E<Button>("LnScan").Click += (s, e) => ScanApps();
            foreach (var f in new[] { "all", "games", "apps" })
            {
                string flt = f;
                E<Button>("LnFilter_" + f).Click += (s, e) => { lnFilter = flt; RenderLauncher(); };
            }
            E<TextBox>("LnSearch").TextChanged += (s, e) => RenderLauncher();
        }

        void ScanApps()
        {
            if (lnScanning) return;
            lnScanning = true;
            E<TextBlock>("LnState").Text = "Looking for apps and games...";
            Bg("App scan", () => AppScanner.Scan(), list =>
            {
                lnScanning = false;
                lnItems = list;
                E<TextBlock>("LnState").Text = list.Count(i => i.Game) + " games and " + list.Count(i => !i.Game) + " apps found.";
                RenderLauncher();
            });
        }

        void RenderLauncher()
        {
            if (lnItems == null) return;
            foreach (var f in new[] { "all", "games", "apps" }) SetButtonActive("LnFilter_" + f, f == lnFilter);
            string q = E<TextBox>("LnSearch").Text.Trim();
            var shown = lnItems.Where(i => (lnFilter == "all" || (lnFilter == "games") == i.Game) && (q == "" || i.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            var panel = E<WrapPanel>("LnList");
            panel.Children.Clear();
            foreach (var it in shown) panel.Children.Add(LaunchTile(it));
            E<TextBlock>("LnEmpty").Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            // recently played (names, newest first)
            var recent = (Settings.Get("lnRecent") ?? "").Split(new[] { '\u001f' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(n => lnItems.FirstOrDefault(i => i.Name == n)).Where(i => i != null).Take(6).ToList();
            var rp = E<WrapPanel>("LnRecent");
            rp.Children.Clear();
            foreach (var it in recent) rp.Children.Add(LaunchTile(it));
            E<FrameworkElement>("LnRecentCard").Visibility = recent.Count > 0 && q == "" ? Visibility.Visible : Visibility.Collapsed;
        }

        FrameworkElement LaunchTile(LaunchItem it)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            FrameworkElement icon = it.Icon != null
                ? (FrameworkElement)new Image { Source = it.Icon, Width = 32, Height = 32 }
                : new TextBlock { Text = it.Game ? "\uE7FC" : "\uE737", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 24, Width = 32, TextAlignment = TextAlignment.Center, Foreground = (Brush)win.FindResource("AccentText") };
            icon.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(icon);
            var text = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = it.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = it.Name });
            text.Children.Add(new TextBlock { Text = (it.Game ? "Game · " : "") + it.Source, FontSize = 11, Foreground = (Brush)win.FindResource("SubText") });
            Grid.SetColumn(text, 1); grid.Children.Add(text);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            var play = new Button { Style = (Style)win.FindResource("Primary"), Content = "Play", Padding = new Thickness(14, 5, 14, 5) };
            play.Click += (s, e) => Launch(it, false);
            buttons.Children.Add(play);
            if (it.Game)
            {
                var boost = new Button { Style = (Style)win.FindResource("Ghost"), Content = "⚡ Boost & play", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Frees RAM and switches to best performance first, then starts the game" };
                boost.Click += (s, e) => Launch(it, true);
                buttons.Children.Add(boost);
                if (Lossless.Installed)
                {
                    var fg = new Button { Style = (Style)win.FindResource("Ghost"), Content = "🎞️", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Boost & play with Frame Gen (Lossless Scaling turns on when the game is in front)" };
                    fg.Click += (s, e) => { Launch(it, true); FrameGenSoon(null); };
                    buttons.Children.Add(fg);
                }
            }
            var stack = new StackPanel();
            stack.Children.Add(grid); stack.Children.Add(buttons);
            return new Border { Style = (Style)win.FindResource("Card"), Width = 285, Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 10, 10), Child = stack };
        }

        /// Starts an app or game as the signed-in user. With boost: free RAM + best performance first.
        void Launch(LaunchItem it, bool boost)
        {
            var recent = (Settings.Get("lnRecent") ?? "").Split(new[] { '\u001f' }, StringSplitOptions.RemoveEmptyEntries).Where(n => n != it.Name).ToList();
            recent.Insert(0, it.Name);
            Settings.Set("lnRecent", string.Join("\u001f", recent.Take(12)));
            Action go = () =>
            {
                try { Discord.Uri(it.Target); Log("Starting " + it.Name + "...", "ok"); }
                catch (Exception ex) { Log("Could not start " + it.Name + ": " + ex.Message, "warn"); }
            };
            if (!boost) { go(); RenderLauncher(); return; }
            var done = new List<string>();
            string ov = Native.GetOverlay();
            if (ov != null && ov != Overlay["Performance"])
            {
                if (string.IsNullOrEmpty(Settings.Get("gbPrevOverlay"))) Settings.Set("gbPrevOverlay", ov);
                try { Native.PowerSetActiveOverlayScheme(new Guid(Overlay["Performance"])); done.Add("best performance on"); } catch { }
            }
            FreeRam(true);
            done.Add("RAM freed");
            if (Settings.Get("resBoost") == "1") { ResBoostOn(false); if (resBoosted) done.Add("Resolution Boost on"); }
            Log("Boost & play: " + string.Join(", ", done) + " - starting " + it.Name + ".", "ok");
            UpdatePowerUi();
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            t.Tick += (s, e) => { t.Stop(); go(); };
            t.Start();
            RenderLauncher();
        }
    }
}
