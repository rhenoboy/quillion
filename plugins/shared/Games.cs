// Shared by the official plugins: the folders of the person at the desk, where games are installed, and safe
// file work (sizes, emptying cache folders, editing one line of a settings file).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Quillion.Kit
{
    public static class Desk
    {
        /// AppData\Local of the person at the desk (Quillion keeps its own folder in there).
        public static string Local { get { return Path.GetDirectoryName(Q.DataDir.TrimEnd('\\')); } }
        public static string Roaming { get { return Path.Combine(Path.GetDirectoryName(Local), "Roaming"); } }
        public static string LocalLow { get { return Path.Combine(Path.GetDirectoryName(Local), "LocalLow"); } }
        /// Quillion runs as the person at the desk (not as another admin account): Windows settings of "this user" are theirs.
        public static bool SameUser
        {
            get { try { return string.Equals(Local.TrimEnd('\\'), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); } catch { return false; } }
        }

        /// A program whose name starts with one of these runs.
        public static bool Running(params string[] starts)
        {
            foreach (var p in System.Diagnostics.Process.GetProcesses())
                using (p) try { if (starts.Any(s => p.ProcessName.StartsWith(s, StringComparison.OrdinalIgnoreCase))) return true; } catch { }
            return false;
        }

        public static long Size(string dir)
        {
            long n = 0; if (!Directory.Exists(dir)) return 0;
            try { foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories)) try { n += f.Length; } catch { } } catch { }
            return n;
        }
        /// Deletes what is inside dir (not dir itself), but not the names in keep. Files in use stay. Gives the bytes freed.
        public static long Empty(string dir, params string[] keep)
        {
            long freed = 0; if (!Directory.Exists(dir)) return 0;
            var d = new DirectoryInfo(dir);
            if ((d.Attributes & FileAttributes.ReparsePoint) != 0) return 0; // never follow a link out of the folder
            foreach (var f in d.GetFiles())
                if (!keep.Contains(f.Name, StringComparer.OrdinalIgnoreCase)) try { long l = f.Length; f.Attributes = FileAttributes.Normal; f.Delete(); freed += l; } catch { }
            foreach (var s in d.GetDirectories())
                if (!keep.Contains(s.Name, StringComparer.OrdinalIgnoreCase))
                {
                    if ((s.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    freed += Empty(s.FullName);
                    try { s.Delete(false); } catch { }
                }
            return freed;
        }
        public static string MB(long bytes) { return bytes >= 1L << 30 ? (bytes / (double)(1L << 30)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB" : Math.Max(0, bytes >> 20) + " MB"; }

        /// Changes a text file and keeps its encoding. false: it is gone or read-only.
        public static bool Edit(string file, Func<string, string> change)
        {
            if (!File.Exists(file) || (File.GetAttributes(file) & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0) return false;
            string text; Encoding enc; var raw = File.ReadAllBytes(file);
            using (var r = new StreamReader(new MemoryStream(raw), new UTF8Encoding(false, true), true)) { text = r.ReadToEnd(); enc = r.CurrentEncoding; }
            string now = change(text); if (now == text) return true;
            bool bom = enc.GetPreamble().Length > 0 && raw.Take(enc.GetPreamble().Length).SequenceEqual(enc.GetPreamble());
            var all = (bom ? enc.GetPreamble() : new byte[0]).Concat(enc.GetBytes(now)).ToArray();
            using (var f = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.Read)) { f.Write(all, 0, all.Length); f.SetLength(all.Length); }
            return true;
        }
        /// Sets "key=value" style lines that are already there. pattern has groups k and v.
        public static string SetLines(string text, Regex lines, Func<string, string, string> newValue)
        {
            return lines.Replace(text, m =>
            {
                string n = newValue(m.Groups["k"].Value, m.Groups["v"].Value);
                if (n == null) return m.Value;
                return m.Value.Substring(0, m.Groups["v"].Index - m.Index) + n + m.Value.Substring(m.Groups["v"].Index - m.Index + m.Groups["v"].Length);
            });
        }
    }

    public static class Steam
    {
        static string Read(string f) { try { return File.ReadAllText(f); } catch { return ""; } }
        public static string Folder
        {
            get
            {
                foreach (var k in new[] { "SOFTWARE\\WOW6432Node\\Valve\\Steam", "SOFTWARE\\Valve\\Steam" })
                    try { using (var r = Registry.LocalMachine.OpenSubKey(k)) if (r != null && r.GetValue("InstallPath") is string) return (string)r.GetValue("InstallPath"); } catch { }
                return null;
            }
        }
        /// The install folder of a Steam game, or null.
        public static string Game(string appId)
        {
            string steam = Folder; if (steam == null) return null;
            var libs = new List<string> { steam };
            foreach (Match m in Regex.Matches(Read(Path.Combine(steam, "steamapps\\libraryfolders.vdf")), "\"path\"\\s+\"([^\"]+)\"")) libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string t = Read(Path.Combine(lib, "steamapps\\appmanifest_" + appId + ".acf"));
                var dir = Regex.Match(t, "\"installdir\"\\s+\"([^\"]+)\"");
                if (dir.Success) { string f = Path.Combine(lib, "steamapps\\common", dir.Groups[1].Value); if (Directory.Exists(f)) return f; }
            }
            return null;
        }
        /// Files of one game in the Steam folders of every account on this PC, like userdata\*\730\local\cfg\x.vcfg.
        public static List<string> UserFiles(string appId, string rest)
        {
            var list = new List<string>(); string steam = Folder; if (steam == null) return list;
            string ud = Path.Combine(steam, "userdata"); if (!Directory.Exists(ud)) return list;
            foreach (var u in Directory.GetDirectories(ud)) { string f = Path.Combine(u, appId, rest); if (File.Exists(f)) list.Add(f); }
            return list.OrderByDescending(File.GetLastWriteTimeUtc).ToList();
        }
    }
}
