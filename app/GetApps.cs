// Quillion - the engine behind Get apps: downloads the installer straight from the maker, checks it, and runs it.
// The list (name, address of the maker, checksum) is apps.json on our website, made new every day by store/build.py.
// A file only runs when its checksum fits, or when it is signed by the maker that the list names. Otherwise it is deleted.
// Everything runs with your own rights. Windows asks for permission when an installer needs more.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Pulse
{
    class GetApp
    {
        public string Name, Cat, What, Url, Sha, Kind, Args, Scope, Version, Signer, Inner, Epic;
        public long Size; public int Steam; public bool Quiet, Admin;
        public List<string> Found = new List<string>(), Codes = new List<string>(); public List<int> Good = new List<int>();
        public bool Own { get { return Url != null; } } // Quillion installs it itself; the others go through Steam or Epic
    }

    enum GetState { Waiting, Loading, Checking, Installing, Done, Failed, Stopped }
    class GetJob
    {
        public GetApp App; public volatile GetState State = GetState.Waiting; public long Got, Total; public double Speed;
        public string Text = ""; public volatile bool Stop, Plain;
        public bool Busy { get { return State <= GetState.Installing; } }
    }

    static class GetApps
    {
        public const string ListUrl = "https://quillion-optimizer.pages.dev/apps.json";

        // ------------------------------------------------------------ the list
        public static List<GetApp> Parse(string json)
        {
            var root = new JavaScriptSerializer { MaxJsonLength = 4 << 20 }.DeserializeObject(json) as Dictionary<string, object>;
            if (root == null || J.Num(root, "v") != 1) throw new Exception("This list is for a newer Quillion. Update Quillion first.");
            var list = new List<GetApp>();
            foreach (var o in J.List(root, "apps"))
            {
                Func<string, string> s = k => { string v = J.Str(o, k); return v == "" ? null : v; };
                var a = new GetApp { Name = s("name"), Cat = s("cat"), What = s("what") ?? "", Url = s("url"), Sha = s("sha"), Kind = s("kind"), Args = s("args") ?? "", Scope = s("scope") ?? "", Version = s("ver"), Signer = s("signer"), Inner = s("inner"), Epic = s("epic"), Size = (long)J.Num(o, "size"), Steam = (int)J.Num(o, "steam"), Quiet = J.Yes(o, "quiet"), Admin = J.Yes(o, "admin"), Found = J.Words(o, "found"), Codes = J.Words(o, "codes") };
                object good; if (o.TryGetValue("ok", out good) && good is object[]) foreach (var g in (object[])good) if (g is int) a.Good.Add((int)g);
                if (a.Name == null || a.Cat == null) continue;
                if (a.Url != null) { if (!a.Url.StartsWith("https://", StringComparison.Ordinal) || a.Sha == null || !Regex.IsMatch(a.Sha, "^[0-9a-f]{64}$") || a.Kind != "exe" && a.Kind != "msi") continue; }
                else if (a.Steam <= 0 && (a.Epic == null || !Regex.IsMatch(a.Epic, "^[a-z0-9-]+$"))) continue;
                list.Add(a);
            }
            return list;
        }

        /// From the website, at most every six hours; without internet the last one.
        public static List<GetApp> Load(string dir, out string why)
        {
            why = ""; string file = Path.Combine(dir, "apps.json");
            try { var f = new FileInfo(file); if (f.Exists && DateTime.UtcNow - f.LastWriteTimeUtc < TimeSpan.FromHours(6)) return Parse(File.ReadAllText(file, Encoding.UTF8)); } catch { }
            try
            {
                Tls(); string t;
                var rq = (HttpWebRequest)WebRequest.Create(ListUrl); rq.UserAgent = "Quillion"; rq.Timeout = 20000; rq.AutomaticDecompression = DecompressionMethods.GZip;
                using (var rs = rq.GetResponse()) using (var r = new StreamReader(rs.GetResponseStream(), Encoding.UTF8)) t = r.ReadToEnd();
                var list = Parse(t); if (list.Count == 0) throw new Exception("The list is empty.");
                try { File.WriteAllText(file, t, new UTF8Encoding(false)); } catch { }
                return list;
            }
            catch (Exception ex) { why = ex is WebException ? "No connection. Check your internet and try again." : ex.Message; }
            try { var l = Parse(File.ReadAllText(file, Encoding.UTF8)); why = ""; return l; } catch { return new List<GetApp>(); }
        }
        static void Tls() { try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; if (ServicePointManager.DefaultConnectionLimit < 8) ServicePointManager.DefaultConnectionLimit = 8; } catch { } }

        // ------------------------------------------------------------ what is on this PC already
        /// The names of the apps in the list that are installed. Reads the same place as Windows Settings, Apps.
        public static HashSet<string> Installed(List<GetApp> apps)
        {
            var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var names = new List<string>(); var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            const string Un = "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall";
            Action<RegistryKey, string> read = (root, path) =>
            {
                try
                {
                    using (var k = root.OpenSubKey(path)) if (k != null)
                        foreach (var n in k.GetSubKeyNames())
                            try { using (var x = k.OpenSubKey(n)) { string d = x.GetValue("DisplayName") as string; if (string.IsNullOrEmpty(d)) continue; names.Add(d.Trim()); keys.Add(n); } } catch { }
                }
                catch { }
            };
            using (var m = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) { read(m, Un); read(m, Un.Replace("Software\\", "Software\\WOW6432Node\\")); }
            using (var u = Reg.UserRoot(false)) { read(u, Un); read(u, Un.Replace("Software\\", "Software\\WOW6432Node\\")); }
            try { foreach (var g in AppScanner.StoreGames()) names.Add(g.Name); } catch { } // Roblox and Minecraft can come from the Store too
            Match(apps, names, keys, have);
            foreach (var a in apps) { string k = Settings.Get("got." + a.Name); if (k != null && keys.Contains(k)) have.Add(a.Name); } // it came with another name than its own: remembered when Quillion installed it
            LastKeys = keys; LastNames = names; var games = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var steam = new HashSet<string>();
            try { foreach (var g in AppScanner.SteamGames()) steam.Add(g.Target.Substring(g.Target.LastIndexOf('/') + 1)); } catch { }
            try { foreach (var g in AppScanner.EpicGames()) games.Add(Plain(g.Name)); } catch { }
            foreach (var a in apps) if (a.Steam > 0 && steam.Contains(a.Steam.ToString(CultureInfo.InvariantCulture)) || a.Epic != null && games.Contains(Plain(a.Name))) have.Add(a.Name);
            return have;
        }
        public static HashSet<string> LastKeys = new HashSet<string>(); public static List<string> LastNames = new List<string>();
        static string Plain(string s) { return new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }

        /// "Roblox Player for Milo" is Roblox and "Roblox Studio for Milo" is Roblox Studio: the longest name that fits wins.
        public static void Match(List<GetApp> apps, List<string> names, HashSet<string> keys, HashSet<string> have)
        {
            var own = apps.Where(a => a.Own).OrderByDescending(a => a.Name.Length).ToList();
            foreach (var a in own) if (a.Codes.Any(keys.Contains) || a.Found.Any(f => names.Any(n => string.Equals(n, f, StringComparison.OrdinalIgnoreCase)))) have.Add(a.Name);
            foreach (var n in names)
            {
                var hit = own.FirstOrDefault(a => n.Equals(a.Name, StringComparison.OrdinalIgnoreCase) || n.StartsWith(a.Name + " ", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Microsoft " + a.Name, StringComparison.OrdinalIgnoreCase));
                if (hit != null) have.Add(hit.Name);
            }
        }

        public static string SteamExe()
        {
            string d = Reg.Str("HKLM\\SOFTWARE\\WOW6432Node\\Valve\\Steam", "InstallPath") ?? Reg.Str("HKLM\\SOFTWARE\\Valve\\Steam", "InstallPath");
            string f = d == null ? null : Path.Combine(d, "steam.exe"); return f != null && File.Exists(f) ? f : null;
        }
        public static bool HasEpic { get { try { using (var k = Registry.ClassesRoot.OpenSubKey("com.epicgames.launcher\\shell\\open\\command")) if (k != null) return true; using (var u = Reg.UserRoot(false)) using (var k = u.OpenSubKey("Software\\Classes\\com.epicgames.launcher\\shell\\open\\command")) return k != null; } catch { return false; } } }

        // ------------------------------------------------------------ one app, from start to end. Runs on its own thread.
        public static void Run(GetJob job, bool admin, bool onlyCheck)
        {
            var a = job.App; string dir = null;
            try
            {
                var one = new List<GetApp> { a }; Installed(one); var before = new HashSet<string>(LastKeys, StringComparer.OrdinalIgnoreCase);
                job.State = GetState.Loading; dir = Folder(admin);
                string last = ""; try { last = Uri.UnescapeDataString(new Uri(a.Url).Segments.Last()); } catch { }
                string ext = a.Inner != null ? ".zip" : "." + a.Kind;
                string file = Path.Combine(dir, Regex.IsMatch(last, @"^[\w .()+-]{1,90}$") && last.EndsWith(ext, StringComparison.OrdinalIgnoreCase) ? last : Regex.Replace(a.Name, @"[^\w]", "") + "Setup" + ext);
                Download(job, file);
                job.State = GetState.Checking;
                // open until the installer is done: nobody can swap the file between the check and the start
                using (var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    string bad = Check(a, file, held, job.Plain); if (bad != null) throw new Exception(bad);
                    if (a.Inner == null) { if (!onlyCheck) Install(job, file, admin); }
                    else
                    {
                        string inner = Path.Combine(dir, Path.GetFileName(a.Inner.Replace('/', '\\')));
                        using (var z = new ZipArchive(held, ZipArchiveMode.Read, true))
                        {
                            var e = z.Entries.FirstOrDefault(x => x.FullName.Replace('\\', '/').Equals(a.Inner, StringComparison.OrdinalIgnoreCase)); if (e == null) throw new Exception("The installer is not in the zip of the maker.");
                            using (var from = e.Open()) using (var to = new FileStream(inner, FileMode.CreateNew, FileAccess.Write)) from.CopyTo(to);
                        }
                        using (new FileStream(inner, FileMode.Open, FileAccess.Read, FileShare.Read)) if (!onlyCheck) Install(job, inner, admin);
                    }
                }
                if (!onlyCheck && !Installed(one).Contains(a.Name)) { var fresh = LastKeys.Where(k => !before.Contains(k)).ToList(); if (fresh.Count > 0) Settings.Set("got." + a.Name, fresh[0]); }
                job.State = GetState.Done;
            }
            catch (OperationCanceledException) { job.State = GetState.Stopped; job.Text = "Stopped."; }
            catch (Exception ex) { job.Text = Why(ex); job.State = GetState.Failed; }
            finally { if (dir != null) Clean(dir); }
        }

        static string Why(Exception ex)
        {
            var w = ex as WebException;
            if (w != null)
            {
                var r = w.Response as HttpWebResponse; int code = r == null ? 0 : (int)r.StatusCode; if (r != null) r.Close();
                return code == 404 || code == 410 ? "The maker moved this download. Our list is made new every day, so try it tomorrow." : code > 0 ? "The maker does not give the download right now (" + code + "). Try it again later." : "The connection was lost. Check your internet and try again.";
            }
            var n = ex as Win32Exception; if (n != null && n.NativeErrorCode == 1223) return "You said no in the Windows question, so nothing was installed.";
            if (n != null && (n.NativeErrorCode == 1260 || n.NativeErrorCode == 4551)) return "The rules of this PC (school or work) do not allow this app.";
            return ex.Message;
        }

        /// As administrator: a folder only administrators can write in, so no other program can put something next to the installer.
        static string Folder(bool admin)
        {
            string name = "Quillion-" + Guid.NewGuid().ToString("N");
            if (!admin) { string d = Path.Combine(DeskUser.Temp, name); Directory.CreateDirectory(d); return d; }
            string s = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", name); var sec = new DirectorySecurity(); sec.SetAccessRuleProtection(true, false);
            var inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            foreach (var who in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid }) sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(who, null), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
            sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, inherit, PropagationFlags.None, AccessControlType.Allow));
            Directory.CreateDirectory(s, sec); return s;
        }
        static void Clean(string dir)
        {
            for (int n = 0; n < 5; n++)
            {
                try { foreach (var f in Directory.GetFiles(dir)) File.Delete(f); Directory.Delete(dir, false); return; } catch (DirectoryNotFoundException) { return; } catch { Thread.Sleep(700); }
            }
        }

        static void Download(GetJob job, string file)
        {
            Tls(); var a = job.App; job.Total = a.Size;
            if (job.Stop) throw new OperationCanceledException();
            try { var d = new DriveInfo(Path.GetPathRoot(file)); if (a.Size > 0 && d.AvailableFreeSpace < a.Size * 3) throw new IOException("There is not enough free space on drive " + d.Name.TrimEnd('\\') + ". This needs about " + Mb(a.Size * 3) + "."); } catch (ArgumentException) { }
            var rq = (HttpWebRequest)WebRequest.Create(a.Url); rq.UserAgent = "Quillion"; rq.Timeout = 30000; rq.ReadWriteTimeout = 30000; rq.MaximumAutomaticRedirections = 8;
            using (var rs = (HttpWebResponse)rq.GetResponse())
            {
                job.Plain = rs.ResponseUri.Scheme != "https"; // some makers use mirrors without https: then only the exact file from our list will do
                if (rs.ContentLength > 0) job.Total = rs.ContentLength;
                using (var from = rs.GetResponseStream()) using (var to = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
                {
                    var buf = new byte[1 << 17]; int n; var sw = Stopwatch.StartNew(); long mark = 0; double at = 0;
                    while ((n = from.Read(buf, 0, buf.Length)) > 0)
                    {
                        if (job.Stop) { rq.Abort(); throw new OperationCanceledException(); }
                        to.Write(buf, 0, n); job.Got += n; if (job.Got > 4L << 30) throw new Exception("This download is far too big, so Quillion stopped it.");
                        double t = sw.Elapsed.TotalSeconds; if (t - at > 0.7) { double v = (job.Got - mark) / (t - at); job.Speed = job.Speed == 0 ? v : job.Speed * 0.6 + v * 0.4; mark = job.Got; at = t; }
                    }
                    if (rs.ContentLength > 0 && job.Got != rs.ContentLength) throw new Exception("The download stopped halfway. Try it again.");
                }
            }
        }
        public static string Mb(long b) { double m = b / 1048576.0; return m >= 1000 ? (m / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " GB" : m >= 10 ? m.ToString("0", CultureInfo.InvariantCulture) + " MB" : Math.Max(0.1, m).ToString("0.0", CultureInfo.InvariantCulture) + " MB"; }

        // ------------------------------------------------------------ is it the real file?
        public static string Check(GetApp a, string file, Stream held, bool exact = false)
        {
            string got; using (var h = SHA256.Create()) got = BitConverter.ToString(h.ComputeHash(held)).Replace("-", "").ToLowerInvariant(); held.Position = 0;
            if (got == a.Sha) return null;
            if (a.Signer == null || exact) return "This file is not the one in our list, so Quillion did not open it. Often the maker just put a new version online: try it tomorrow.";
            return SignedBy(file) == a.Signer ? null : "This file is not signed by " + a.Signer + ", so Quillion did not open it.";
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct TrustFile { public int cb; public string path; public IntPtr file, subject; }
        [StructLayout(LayoutKind.Sequential)] struct TrustData { public int cb; public IntPtr policy, sip; public uint ui, revoke, union; public IntPtr info; public uint action; public IntPtr state, url; public uint flags, context; public IntPtr settings; }
        [DllImport("wintrust.dll")] static extern int WinVerifyTrust(IntPtr h, ref Guid action, ref TrustData data);
        /// The name of the signer when Windows trusts the whole signature, or null.
        public static string SignedBy(string file)
        {
            var f = new TrustFile { path = file }; f.cb = Marshal.SizeOf(typeof(TrustFile)); IntPtr p = Marshal.AllocHGlobal(f.cb);
            try
            {
                Marshal.StructureToPtr(f, p, false);
                var d = new TrustData { ui = 2, revoke = 0, union = 1, info = p, action = 0, flags = 0x1000 }; d.cb = Marshal.SizeOf(typeof(TrustData)); // no window; only cached revocation
                var g = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
                if (WinVerifyTrust(new IntPtr(-1), ref g, ref d) != 0) return null;
                using (var c = new X509Certificate2(X509Certificate.CreateFromSignedFile(file))) return c.GetNameInfo(X509NameType.SimpleName, false);
            }
            catch { return null; }
            finally { Marshal.DestroyStructure(p, typeof(TrustFile)); Marshal.FreeHGlobal(p); }
        }

        // ------------------------------------------------------------ running it
        static void Install(GetJob job, string file, bool admin)
        {
            var a = job.App; if (job.Stop) throw new OperationCanceledException();
            job.State = GetState.Installing;
            bool msi = file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase), all = a.Scope == "machine" || a.Admin || msi && a.Scope != "user";
            string exe = msi ? Shell.Sys("msiexec.exe") : file, args = msi ? "/i \"" + file + "\" " + a.Args : a.Args; int code;
            if (admin && all) code = Wait(Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(file) }), a);
            else if (admin)
            {
                int err; code = DeskRun.Start(exe, args, Path.GetDirectoryName(file), Minutes(a), out err);
                if (err == 740) code = Wait(Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(file) }), a); // it needs an administrator, and Quillion is one
                else if (err != 0) throw new Win32Exception(err);
            }
            else code = Wait(Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true, Verb = msi && all ? "runas" : "", WorkingDirectory = Path.GetDirectoryName(file) }), a); // Windows asks when it needs more rights
            if (code == 0 || a.Good.Contains(code)) return;
            if (code == 3010 || code == 1641) { job.Text = "Restart your PC to finish."; return; }
            if (code == 1602 || code == 1223) throw new OperationCanceledException();
            if (code == 1618) throw new Exception("Windows is still busy with another installation. Try it again in a minute.");
            if (code == 1625) throw new Exception("The rules of this PC (school or work) do not allow this app.");
            if (code == -1 && !a.Quiet) return; // its own window is still open: that is fine
            // some installers give an odd number back although it worked
            for (int n = 0; n < 6; n++) { if (Installed(new List<GetApp> { a }).Contains(a.Name)) return; Thread.Sleep(1000); }
            throw new Exception(code == -1 ? "The installer takes very long. Look if it has a window open." : "The installer of " + a.Name + " stopped with number " + code + ". Try it again, or after a restart.");
        }
        /// --gettest <result> <apps.json> <part> <parts>: really installs a part of the list. Only for a throwaway PC (.github/workflows/store.yml).
        public static int Test(string result, string list, int part, int parts)
        {
            if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return 2;
            bool admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); int bad = 0;
            var apps = Parse(File.ReadAllText(list, Encoding.UTF8)); var mine = apps.Where(a => a.Own && a.Quiet).Where((a, i) => i % parts == part).ToList();
            foreach (var a in mine)
            {
                Installed(apps); var was = LastNames; var job = new GetJob { App = a }; var sw = Stopwatch.StartNew(); var t = new Thread(() => Run(job, admin, false)) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start();
                bool ended = t.Join(TimeSpan.FromMinutes(6)), seen = false; for (int n = 0; n < 15 && ended && job.State == GetState.Done && !(seen = Installed(apps).Contains(a.Name)); n++) Thread.Sleep(2000);
                string now = ended && !seen ? ", new on this PC: " + string.Join(" / ", LastNames.Except(was)) : "";
                string s = !ended ? "HANGS while " + job.State : job.State != GetState.Done ? "FAILED " + job.Text : seen ? "ok" : "NOT SEEN after installing" + now; if (s != "ok") bad++;
                File.AppendAllText(result, a.Name + " | " + s + " | " + (int)sw.Elapsed.TotalSeconds + "s\r\n");
            }
            return bad == 0 ? 0 : 1;
        }
        static int Minutes(GetApp a) { return a.Quiet ? 30 : 60; }
        static int Wait(Process p, GetApp a) { if (p == null) return 0; using (p) return p.WaitForExit(Minutes(a) * 60000) ? p.ExitCode : -1; }
    }

    /// Starts a program as the person at the desktop, with their normal rights, while Quillion itself runs as administrator.
    static class DeskRun
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Startup { public int cb; public string a, desktop, title; public int x, y, xs, ys, xc, yc, fill, flags; public short show, cb2; public IntPtr res, hIn, hOut, hErr; }
        [StructLayout(LayoutKind.Sequential)] struct Info { public IntPtr process, thread; public int pid, tid; }
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr p, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool DuplicateTokenEx(IntPtr t, uint access, IntPtr attr, int level, int type, out IntPtr copy);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessWithTokenW(IntPtr t, int logon, string app, StringBuilder cmd, int flags, IntPtr env, string dir, ref Startup si, out Info pi);
        [DllImport("userenv.dll", SetLastError = true)] static extern bool CreateEnvironmentBlock(out IntPtr env, IntPtr token, bool inherit);
        [DllImport("userenv.dll")] static extern bool DestroyEnvironmentBlock(IntPtr env);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out int code);

        /// Gives the exit code back, or -1 when it still runs after the given minutes. err is the Windows error when it did not start.
        /// Starts it and does not wait: gives its process number, or 0.
        public static int StartPid(string exe, string args, string dir, out int err) { int pid; Run(exe, args, dir, -1, out err, out pid); return pid; }
        public static int Start(string exe, string args, string dir, double minutes, out int err) { int pid; return Run(exe, args, dir, minutes, out err, out pid); }
        static int Run(string exe, string args, string dir, double minutes, out int err, out int started)
        {
            err = 0; started = 0; uint pid; GetWindowThreadProcessId(GetShellWindow(), out pid); IntPtr h = Native.OpenProcess(0x1000, false, (int)pid), tok = IntPtr.Zero, copy = IntPtr.Zero, env = IntPtr.Zero;
            if (h == IntPtr.Zero) { err = DeskUser.IsOther ? 5 : 740; return -1; } // no desktop at all: then it runs as we are
            try
            {
                if (!OpenProcessToken(h, 0x0002 | 0x0008, out tok) || !DuplicateTokenEx(tok, 0x0001 | 0x0002 | 0x0008 | 0x0080 | 0x0100, IntPtr.Zero, 2, 1, out copy)) { err = Marshal.GetLastWin32Error(); return -1; }
                CreateEnvironmentBlock(out env, copy, false);
                var si = new Startup(); si.cb = Marshal.SizeOf(typeof(Startup)); Info pi;
                if (!CreateProcessWithTokenW(copy, 0, exe, new StringBuilder("\"" + exe + "\" " + args), env == IntPtr.Zero ? 0 : 0x400, env, dir, ref si, out pi)) { err = Marshal.GetLastWin32Error(); return -1; }
                started = pi.pid; if (minutes < 0) return -1;
                try { int code; if (WaitForSingleObject(pi.process, (uint)(minutes * 60000)) != 0) return -1; return GetExitCodeProcess(pi.process, out code) ? code : 0; }
                finally { Native.CloseHandle(pi.thread); Native.CloseHandle(pi.process); }
            }
            finally { if (env != IntPtr.Zero) DestroyEnvironmentBlock(env); if (copy != IntPtr.Zero) Native.CloseHandle(copy); if (tok != IntPtr.Zero) Native.CloseHandle(tok); Native.CloseHandle(h); }
        }
    }
}
