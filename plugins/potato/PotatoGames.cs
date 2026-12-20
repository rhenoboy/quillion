// Potato mode: finds the games on this PC and looks if they run.
// It only reads where games are installed. No game files are changed and no game memory is read.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace QuillionPotato
{
    class PotatoGame
    {
        public string Name, Target, Source;
        public string Folder;       // its programs are in here
        public string Exe;          // a game that was added by hand: only this program
        public string Process;      // or: the start of the program name
        public string Title;        // and: the start of the window title (Minecraft runs as Java)
        public string Kind = "";    // how its settings look: unreal, roblox, minecraft or nothing
        public string File;         // its settings file
        public bool Own;
        public bool HasSettings { get { return File != null && System.IO.File.Exists(File); } }

        public string Pack() { return string.Join("\t", new[] { Name, Target, Source, Folder, Exe, Process, Title, Kind, File }.Select(x => x ?? "")); }
        public static PotatoGame Unpack(string s)
        {
            var p = (s ?? "").TrimEnd('\r').Split('\t'); if (p.Length != 9 || p[0] == "") return null;
            Func<int, string> v = i => p[i] == "" ? null : p[i];
            return new PotatoGame { Name = p[0], Target = p[1], Source = p[2], Folder = v(3), Exe = v(4), Process = v(5), Title = v(6), Kind = p[7], File = v(8) };
        }
    }

    static class PotatoFind
    {
        static string Read(string f) { try { return File.ReadAllText(f); } catch { return ""; } }
        static string One(string text, string pattern) { var m = Regex.Match(text, pattern); return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\") : ""; }

        /// Every game Potato mode can open. local = AppData\Local of the person at the desk.
        public static List<PotatoGame> Scan(string local)
        {
            var all = new List<PotatoGame>();
            foreach (var part in new Func<string, IEnumerable<PotatoGame>>[] { Steam, Epic, Roblox, Store })
                try { all.AddRange(part(local).ToList()); } catch { }
            return all.GroupBy(g => g.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static IEnumerable<PotatoGame> Steam(string local)
        {
            string steam = null;
            foreach (var k in new[] { "SOFTWARE\\WOW6432Node\\Valve\\Steam", "SOFTWARE\\Valve\\Steam" })
                using (var r = Registry.LocalMachine.OpenSubKey(k)) if (steam == null && r != null) steam = r.GetValue("InstallPath") as string;
            if (steam == null) yield break;
            var libs = new List<string> { steam };
            foreach (Match m in Regex.Matches(Read(Path.Combine(steam, "steamapps\\libraryfolders.vdf")), "\"path\"\\s+\"([^\"]+)\"")) libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string apps = Path.Combine(lib, "steamapps"); if (!Directory.Exists(apps)) continue;
                foreach (var f in Directory.GetFiles(apps, "appmanifest_*.acf"))
                {
                    string t = Read(f), id = One(t, "\"appid\"\\s+\"(\\d+)\""), name = One(t, "\"name\"\\s+\"([^\"]+)\""), dir = One(t, "\"installdir\"\\s+\"([^\"]+)\"");
                    if (id == "" || name == "" || dir == "" || NotAGame(name)) continue;
                    string folder = Path.Combine(apps, "common", dir); if (!Directory.Exists(folder)) continue;
                    yield return Unreal(new PotatoGame { Name = name, Source = "Steam", Target = "steam://rungameid/" + id, Folder = folder }, local);
                }
            }
        }

        static IEnumerable<PotatoGame> Epic(string local)
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic\\EpicGamesLauncher\\Data\\Manifests");
            if (!Directory.Exists(dir)) yield break;
            foreach (var f in Directory.GetFiles(dir, "*.item"))
            {
                string j = Read(f); Func<string, string> v = k => One(j, "\"" + k + "\"\\s*:\\s*\"([^\"]*)\"");
                string name = v("DisplayName"), app = v("AppName"), folder = v("InstallLocation").Replace('/', '\\');
                if (name == "" || app == "" || !Directory.Exists(folder) || Regex.IsMatch(j, "\"bIsIncompleteInstall\"\\s*:\\s*true") || Regex.IsMatch(j, "\"bIsApplication\"\\s*:\\s*false") || name.EndsWith("content", StringComparison.OrdinalIgnoreCase)) continue;
                yield return Unreal(new PotatoGame
                {
                    Name = name, Source = "Epic Games", Folder = folder,
                    Target = "com.epicgames.launcher://apps/" + Uri.EscapeDataString(v("CatalogNamespace")) + "%3A" + Uri.EscapeDataString(v("CatalogItemId")) + "%3A" + Uri.EscapeDataString(app) + "?action=launch&silent=true",
                }, local);
            }
        }

        /// Roblox from roblox.com. The one from the Microsoft Store is in Store().
        static IEnumerable<PotatoGame> Roblox(string local)
        {
            string dir = Path.Combine(local, "Roblox\\Versions"); if (!Directory.Exists(dir)) yield break;
            var exe = Directory.GetDirectories(dir).Select(d => Path.Combine(d, "RobloxPlayerBeta.exe")).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (exe != null) yield return new PotatoGame { Name = "Roblox", Source = "Roblox", Target = exe, Process = "Roblox", Kind = "roblox", File = RobloxFile(Path.Combine(local, "Roblox")) };
        }
        static string RobloxFile(string dir)
        {
            return Directory.Exists(dir) ? Directory.GetFiles(dir, "GlobalBasicSettings_*.xml").Where(f => Regex.IsMatch(f, @"_\d+\.xml$")).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
        }

        /// Store games have no shortcut files: Windows lists them in its Apps folder.
        static IEnumerable<PotatoGame> Store(string local)
        {
            var found = new List<PotatoGame>();
            var th = new Thread(() =>
            {
                try
                {
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                    string roaming = Path.Combine(Path.GetDirectoryName(local), "Roaming");
                    foreach (dynamic it in shell.NameSpace("shell:AppsFolder").Items())
                    {
                        string id = it.Path; if (id == null || id.IndexOf('!') < 0) continue;
                        string low = id.ToLowerInvariant(), go = "shell:AppsFolder\\" + id;
                        if (low.StartsWith("robloxcorporation.") && low.IndexOf("studio") < 0)
                            found.Add(new PotatoGame { Name = "Roblox", Source = "Microsoft Store", Target = go, Process = "Roblox", Kind = "roblox", File = RobloxFile(Path.Combine(local, "RobloxPCGDK")) });
                        else if (low.StartsWith("microsoft.minecraftuwp_"))
                            found.Add(new PotatoGame { Name = "Minecraft for Windows", Source = "Microsoft Store", Target = go, Process = "Minecraft.Windows" });
                        else if (low.StartsWith("microsoft.4297127d64ec6_"))
                            found.Add(new PotatoGame { Name = "Minecraft: Java Edition", Source = "Minecraft Launcher", Target = go, Process = "javaw", Title = "Minecraft", Kind = "minecraft", File = Path.Combine(roaming, ".minecraft\\options.txt") });
                    }
                }
                catch { }
            });
            th.SetApartmentState(ApartmentState.STA); th.IsBackground = true; th.Start();
            return th.Join(15000) ? found : new List<PotatoGame>();
        }

        /// Games made with Unreal Engine (like Fortnite) keep their settings in AppData\Local\<project>\Saved.
        static PotatoGame Unreal(PotatoGame g, string local)
        {
            try
            {
                foreach (var d in Directory.GetDirectories(g.Folder).Where(d => Directory.Exists(Path.Combine(d, "Content\\Paks"))))
                    foreach (var w in new[] { "WindowsClient", "Windows", "WindowsNoEditor" })
                    {
                        string f = Path.Combine(local, Path.GetFileName(d), "Saved\\Config", w, "GameUserSettings.ini");
                        if (g.Kind == "" || (!g.HasSettings && File.Exists(f))) { g.Kind = "unreal"; g.File = f; }
                    }
            }
            catch { }
            return g;
        }

        static bool NotAGame(string n)
        {
            return Regex.IsMatch(n, @"^(Steamworks|Proton|Steam Linux|SteamVR)|Redistributable|Dedicated Server|Soundtrack|^(Wallpaper Engine|Lossless Scaling|Crosshair X|Crosshair V2|RTSS|OBS Studio|Blender|3DMark|Aseprite|Krita|fpsVR|Borderless Gaming|MSI Afterburner)\b", RegexOptions.IgnoreCase);
        }

        // ------------------------------------------------------------ is it running?
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        static string PathOf(int pid)
        {
            IntPtr h = OpenProcess(0x1000 /* only its name */, false, pid); if (h == IntPtr.Zero) return "";
            try { var sb = new StringBuilder(1024); int n = sb.Capacity; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : ""; } finally { CloseHandle(h); }
        }
        static readonly Regex Helper = new Regex("crash|unins|setup|installer|webhelper|studio|easyanticheat|battleye|^beservice|redist", RegexOptions.IgnoreCase);

        /// 0 = not running, 1 = running without a window (starting, or still closing), 2 = it has a window.
        public static int State(PotatoGame g)
        {
            int best = 0;
            foreach (var p in System.Diagnostics.Process.GetProcesses())
                using (p)
                    try
                    {
                        if (p.Id < 8 || Helper.IsMatch(p.ProcessName)) continue;
                        bool mine;
                        if (g.Process != null) mine = p.ProcessName.StartsWith(g.Process, StringComparison.OrdinalIgnoreCase);
                        else
                        {
                            string path = PathOf(p.Id);
                            mine = g.Exe != null ? string.Equals(path, g.Exe, StringComparison.OrdinalIgnoreCase) : g.Folder != null && path.StartsWith(g.Folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
                        }
                        if (!mine || (g.Title != null && !p.MainWindowTitle.StartsWith(g.Title, StringComparison.OrdinalIgnoreCase))) continue;
                        best = Math.Max(best, p.MainWindowHandle != IntPtr.Zero ? 2 : 1);
                    }
                    catch { }
            return best;
        }
    }
}
