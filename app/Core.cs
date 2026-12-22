// Quillion - core helpers (native APIs, registry, files, power, RAM, startup items)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace Pulse
{
    // ------------------------------------------------------------------ native
    static class Native
    {
        [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] public static extern ulong GetTickCount64();
        [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] public static extern bool SetProcessWorkingSetSize(IntPtr h, IntPtr min, IntPtr max);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] public static extern IntPtr LocalFree(IntPtr p);
        [DllImport("psapi.dll")] public static extern bool EmptyWorkingSet(IntPtr h);
        [DllImport("ntdll.dll")] public static extern int NtSetSystemInformation(int infoClass, ref int info, int length);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

        [StructLayout(LayoutKind.Sequential)]
        public class MEMORYSTATUSEX
        {
            public uint dwLength; public uint dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
            public MEMORYSTATUSEX() { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)); }
        }
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX m);

        [StructLayout(LayoutKind.Sequential)]
        public struct PERFORMANCE_INFORMATION
        {
            public int cb;
            public IntPtr CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache, KernelTotal, KernelPaged, KernelNonpaged, PageSize;
            public int HandleCount, ProcessCount, ThreadCount;
        }
        [DllImport("psapi.dll", SetLastError = true)] public static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION pi, int size);

        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
            public int BatteryLifeTime, BatteryFullLifeTime;
        }
        [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

        [DllImport("user32.dll", SetLastError = true)] public static extern bool SystemParametersInfo(uint action, uint param, int[] data, uint winIni);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfo", SetLastError = true)] public static extern bool SystemParametersInfoPtr(uint action, uint param, IntPtr data, uint winIni);
        [StructLayout(LayoutKind.Sequential)] public struct ANIMATIONINFO { public uint cbSize; public int iMinAnimate; }
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfo", SetLastError = true)] public static extern bool SystemParametersInfoAnim(uint action, uint param, ref ANIMATIONINFO data, uint winIni);

        [DllImport("powrprof.dll")] public static extern uint PowerGetEffectiveOverlayScheme(out Guid overlay);
        [DllImport("powrprof.dll")] public static extern uint PowerSetActiveOverlayScheme(Guid overlay);
        [DllImport("powrprof.dll")] public static extern bool GetPwrCapabilities(byte[] caps);
        [DllImport("powrprof.dll")] public static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")] public static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("powrprof.dll")] public static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] public static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
        [DllImport("powrprof.dll")] public static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] public static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
        [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);
        [DllImport("powrprof.dll")] public static extern uint PowerReadACDefaultIndex(IntPtr root, ref Guid personality, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] public static extern uint PowerReadDCDefaultIndex(IntPtr root, ref Guid personality, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")] public static extern uint PowerReadFriendlyName(IntPtr root, ref Guid scheme, IntPtr sub, IntPtr setting, byte[] buffer, ref uint size);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);

        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct TOKEN_PRIVILEGES { public int Count; public long Luid; public int Attr; }
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr h, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string system, string name, out long luid);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES state, int len, IntPtr prev, IntPtr retLen);

        public static bool EnablePrivilege(string name)
        {
            IntPtr token;
            if (!OpenProcessToken(GetCurrentProcess(), 0x0020 | 0x0008, out token)) return false;
            try
            {
                TOKEN_PRIVILEGES tp; tp.Count = 1; tp.Attr = 2;
                if (!LookupPrivilegeValue(null, name, out tp.Luid)) return false;
                if (!AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero)) return false;
                return Marshal.GetLastWin32Error() == 0;
            }
            finally { CloseHandle(token); }
        }

        // ---- convenience
        static long pIdle, pKernel, pUser; static bool cpuInit;
        public static double CpuUsage()
        {
            long idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return 0;
            if (!cpuInit) { pIdle = idle; pKernel = kernel; pUser = user; cpuInit = true; return 0; }
            long dI = idle - pIdle, dK = kernel - pKernel, dU = user - pUser;
            pIdle = idle; pKernel = kernel; pUser = user;
            long total = dK + dU;
            if (total <= 0) return 0;
            return Math.Max(0, Math.Min(100, (total - dI) * 100.0 / total));
        }

        public static MEMORYSTATUSEX Memory()
        {
            var m = new MEMORYSTATUSEX();
            GlobalMemoryStatusEx(m);
            return m;
        }

        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetProcessWorkingSetSizeEx(IntPtr h, IntPtr min, IntPtr max, int flags);

        /// Quillion never uses more than this much RAM (working set): Windows itself enforces the limit.
        /// 72 MB by default; Settings › Smoothness & RAM can raise it (up to 1 GB).
        public static long RamCap = 72L * 1024 * 1024;

        public static bool CapSelf()
        {
            // QUOTA_LIMITS_HARDWS_MIN_DISABLE | QUOTA_LIMITS_HARDWS_MAX_ENABLE
            try { return SetProcessWorkingSetSizeEx(GetCurrentProcess(), (IntPtr)(16L * 1024 * 1024), (IntPtr)RamCap, 0x2 | 0x4); }
            catch { return false; }
        }

        public static void TrimSelf()
        {
            try { EmptyWorkingSet(GetCurrentProcess()); } catch { }
        }

        public static bool IsModernStandby()
        {
            try { var b = new byte[256]; if (GetPwrCapabilities(b)) return b[20] != 0; } catch { }
            return false;
        }

        public static string GetOverlay()
        {
            try { Guid g; if (PowerGetEffectiveOverlayScheme(out g) == 0) return g.ToString(); } catch { }
            return null;
        }
    }

    // ------------------------------------------------------------------ the person at the desktop
    /// On school / family laptops "Restart as admin" often asks for ANOTHER account's password. Quillion then runs
    /// as that admin account, and its own folders and HKCU belong to it, not to you. DeskUser always points at
    /// the account that owns the taskbar (you), so cleaning, tweaks, startup apps and Spotify act on your account.
    static class DeskUser
    {
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("userenv.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetUserProfileDirectory(IntPtr token, StringBuilder dir, ref int size);

        static bool loaded;
        static string profile, sid;

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                uint pid;
                GetWindowThreadProcessId(GetShellWindow(), out pid);
                if (pid == 0) return;
                IntPtr h = Native.OpenProcess(0x1000 /*QUERY_LIMITED_INFORMATION*/, false, (int)pid), tok;
                if (h == IntPtr.Zero) return;
                try
                {
                    if (!OpenProcessToken(h, 0x0008 /*QUERY*/ | 0x0002 /*DUPLICATE*/, out tok)) return;
                    try
                    {
                        var sb = new StringBuilder(260); int size = sb.Capacity;
                        if (GetUserProfileDirectory(tok, sb, ref size) && Directory.Exists(sb.ToString())) profile = sb.ToString().TrimEnd('\\');
                        using (var id = new System.Security.Principal.WindowsIdentity(tok)) sid = id.User.Value;
                    }
                    finally { Native.CloseHandle(tok); }
                }
                finally { Native.CloseHandle(h); }
            }
            catch { }
        }

        static string OwnSid { get { using (var id = System.Security.Principal.WindowsIdentity.GetCurrent()) return id.User.Value; } }

        /// True when Quillion runs as a different account than the person at the desktop.
        public static bool IsOther
        {
            get { Load(); return profile != null && sid != null && !string.Equals(sid, OwnSid, StringComparison.OrdinalIgnoreCase); }
        }
        public static string Sid { get { Load(); return sid; } }
        public static string Profile { get { return IsOther ? profile : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\'); } }
        public static string Local { get { return IsOther ? profile + "\\AppData\\Local" : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        public static string Roaming { get { return IsOther ? profile + "\\AppData\\Roaming" : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); } }
        public static string Temp { get { return IsOther ? Local + "\\Temp" : IOPath.GetTempPath().TrimEnd('\\'); } }
        public static string StartupFolder { get { return IsOther ? Roaming + "\\Microsoft\\Windows\\Start Menu\\Programs\\Startup" : Environment.GetFolderPath(Environment.SpecialFolder.Startup); } }
    }

    // ------------------------------------------------------------------ registry
    static class Reg
    {
        /// HKCU of the person at the desktop (see DeskUser) - writable when Quillion may write there.
        public static RegistryKey UserRoot(bool writable)
        {
            if (DeskUser.IsOther)
            {
                using (var users = RegistryKey.OpenBaseKey(RegistryHive.Users, RegistryView.Registry64))
                {
                    RegistryKey k = null;
                    try { k = users.OpenSubKey(DeskUser.Sid, writable); } catch { }
                    if (k == null && writable) try { k = users.OpenSubKey(DeskUser.Sid, false); } catch { }
                    if (k != null) return k;
                }
            }
            return RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        }

        static RegistryKey Hive(string h)
        {
            if (h == "HKCU") return UserRoot(true);
            if (h == "HKLM") return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            throw new ArgumentException("Unknown hive " + h);
        }
        static void Split(string path, out string hive, out string sub)
        {
            int i = path.IndexOf('\\');
            hive = path.Substring(0, i); sub = path.Substring(i + 1);
        }
        public static object Get(string path, string name)
        {
            try
            {
                string h, s; Split(path, out h, out s);
                using (var b = Hive(h))
                using (var k = b.OpenSubKey(s, false))
                {
                    if (k == null) return null;
                    return k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                }
            }
            catch { return null; }
        }
        static void SetValue(string path, string name, object value, RegistryValueKind kind)
        {
            Undo.Remember(path, name);
            string h, s; Split(path, out h, out s);
            using (var b = Hive(h))
            using (var k = b.CreateSubKey(s))
            {
                if (k == null) throw new Exception("Cannot open " + path);
                k.SetValue(name, value, kind);
            }
        }
        public static void SetDword(string path, string name, int value) { SetValue(path, name, value, RegistryValueKind.DWord); }
        public static void SetString(string path, string name, string value) { SetValue(path, name, value, RegistryValueKind.String); }
        public static void SetExpand(string path, string name, string value) { SetValue(path, name, value, RegistryValueKind.ExpandString); }
        public static bool IsExpand(string path, string name)
        {
            try { string h, s; Split(path, out h, out s); using (var b = Hive(h)) using (var k = b.OpenSubKey(s, false)) return k != null && k.GetValueKind(name) == RegistryValueKind.ExpandString; } catch { return false; }
        }
        public static void SetBinary(string path, string name, byte[] value) { SetValue(path, name, value, RegistryValueKind.Binary); }
        public static void Remove(string path, string name)
        {
            Undo.Remember(path, name);
            string h, s; Split(path, out h, out s);
            using (var b = Hive(h))
            using (var k = b.OpenSubKey(s, true))
            {
                if (k != null) k.DeleteValue(name, false);
            }
        }
        public static void DeleteKey(string path)
        {
            string h, s; Split(path, out h, out s);
            using (var b = Hive(h)) b.DeleteSubKeyTree(s, false);
        }
        public static bool IsDword(string path, string name, int value) { object o = Get(path, name); return o is int && (int)o == value; }
        public static bool IsString(string path, string name, string value) { string o = Get(path, name) as string; return o != null && o == value; }
        public static string Str(string path, string name) { object o = Get(path, name); return o == null ? null : o.ToString(); }
        public static string[] ValueNames(string path)
        {
            try
            {
                string h, s; Split(path, out h, out s);
                using (var b = Hive(h))
                using (var k = b.OpenSubKey(s, false))
                {
                    return k == null ? new string[0] : k.GetValueNames();
                }
            }
            catch { return new string[0]; }
        }
        public static string[] SubKeys(string path)
        {
            try
            {
                string h, s; Split(path, out h, out s);
                using (var b = Hive(h))
                using (var k = b.OpenSubKey(s, false))
                {
                    return k == null ? new string[0] : k.GetSubKeyNames();
                }
            }
            catch { return new string[0]; }
        }
    }

    // ------------------------------------------------------------------ undo
    /// While a tweak is switched on, this writes down what every registry value was before. Switching it off gives exactly that
    /// back, and not only the Windows default: someone who had their own setting keeps it.
    static class Undo
    {
        [ThreadStatic] static string id;
        static string Key(string path, string name) { return "was." + id + "." + path + "|" + name; }

        public static void Start(string tweak) { Forget(tweak); id = tweak; }
        public static void Stop() { id = null; }
        public static void Forget(string tweak) { foreach (var k in Settings.Keys("was." + tweak + ".")) Settings.Set(k, null); }

        public static void Remember(string path, string name)
        {
            if (id == null) return; string key = Key(path, name); if (Settings.Get(key) != null) return; // the first one counts: later ones are ours
            object v = Reg.Get(path, name); string t = v as string;
            if (v == null) Settings.Set(key, "none");
            else if (v is int) Settings.Set(key, "d:" + (int)v);
            else if (t != null && t.IndexOf('\n') < 0 && t.IndexOf('\r') < 0) Settings.Set(key, (Reg.IsExpand(path, name) ? "x:" : "s:") + t);
        }

        /// Puts back what was there. Returns how many values.
        public static int Restore(string tweak)
        {
            int n = 0; string start = "was." + tweak + ".";
            foreach (var key in Settings.Keys(start))
            {
                string at = key.Substring(start.Length), v = Settings.Get(key); int i = at.LastIndexOf('|'), d; if (i < 0 || v == null) continue;
                string path = at.Substring(0, i), name = at.Substring(i + 1);
                if (v == "none") Reg.Remove(path, name);
                else if (v.StartsWith("d:") && int.TryParse(v.Substring(2), out d)) Reg.SetDword(path, name, d);
                else if (v.StartsWith("s:")) Reg.SetString(path, name, v.Substring(2));
                else if (v.StartsWith("x:")) Reg.SetExpand(path, name, v.Substring(2));
                Settings.Set(key, null); n++;
            }
            return n;
        }
    }

    // ------------------------------------------------------------------ settings
    static class Settings
    {
        static readonly Dictionary<string, string> data = new Dictionary<string, string>();
        static string file;
        public static void Load(string dir)
        {
            file = IOPath.Combine(dir, "settings.ini");
            try
            {
                string from = File.Exists(file) && new FileInfo(file).Length > 0 ? file : file + ".bak"; // the copy of the time before, if the PC stopped while saving
                Existed = File.Exists(file) || File.Exists(file + ".bak");
                if (File.Exists(from))
                    foreach (var line in File.ReadAllLines(from))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) data[line.Substring(0, i)] = line.Substring(i + 1);
                    }
                // everyone who already has a settings file never sees the first run flow ("0" = a new person who stopped in the middle of it)
                if (Existed && Get("setupDone") != "1" && Get("setupDone") != "0") { SetMem("setupDone", "1"); } // in memory only: nothing is written at start (Existed keeps it true next time)
            }
            catch { }
        }
        /// True when settings.ini existed when the app started (set by Load).
        public static bool Existed;
        /// For tests: takes a copy of the whole state (values, file, Existed) and empties it, so Load can run on a temp folder.
        public static object TestIsolate()
        {
            lock (data)
            {
                var copy = new Dictionary<string, string>(data);
                data.Clear();
                var s = new object[] { copy, file, Existed };
                Existed = false;
                return s;
            }
        }
        /// For tests: puts back what TestIsolate took.
        public static void TestRestore(object saved)
        {
            var s = (object[])saved;
            lock (data)
            {
                data.Clear();
                foreach (var kv in (Dictionary<string, string>)s[0]) data[kv.Key] = kv.Value;
                file = (string)s[1]; Existed = (bool)s[2];
            }
        }
        public static string Get(string key) { string v; lock (data) return data.TryGetValue(key, out v) ? v : null; } // installers and other work on their own thread use this too
        public static List<string> Keys(string start) { lock (data) return data.Keys.Where(k => k.StartsWith(start, StringComparison.Ordinal)).ToList(); }
        public static void Set(string key, string value)
        {
            lock (data) { if (value == null) data.Remove(key); else data[key] = value; }
            Save();
        }
        /// Changes a value in memory only (for sliders); call Save() when the user lets go.
        public static void SetMem(string key, string value) { lock (data) { if (value == null) data.Remove(key); else data[key] = value; } }
        public static bool Test; // a test run never writes to the settings of the person at this PC
        public static void Save()
        {
            if (Test) return; lock (data) Write();
        }
        static void Write()
        {
            var lines = data.Select(kv => kv.Key + "=" + kv.Value).ToArray();
            // first next to it, then swap: a PC that stops halfway never leaves an empty file
            try { if (File.Exists(file)) { File.WriteAllLines(file + ".tmp", lines); File.Replace(file + ".tmp", file, file + ".bak", true); return; } } catch { }
            try { File.WriteAllLines(file, lines); } catch { }
        }
    }

    // ------------------------------------------------------------------ your own pictures (avatar, banner)
    /// Keeps a second copy in another folder. Is the first one gone (a cleaner, a moved folder)? Then it comes back by itself.
    static class Spare
    {
        static string Of(string file) { return IOPath.Combine(Settings.Test ? IOPath.Combine(IOPath.GetDirectoryName(file), "spare") : DeskUser.Roaming + "\\Quillion", IOPath.GetFileName(file)); }
        static void Copy(string from, string to) { Directory.CreateDirectory(IOPath.GetDirectoryName(to)); File.Copy(from, to + ".tmp", true); if (File.Exists(to)) File.Delete(to); File.Move(to + ".tmp", to); }
        public static void Keep(string file) { try { Copy(file, Of(file)); } catch { } }
        public static void Drop(string file) { try { File.Delete(Of(file)); } catch { } }
        /// Call before reading: puts a missing picture back, and makes the second copy if there is none yet.
        public static void Check(string file)
        {
            try { string s = Of(file); if (!File.Exists(file)) { if (File.Exists(s)) Copy(s, file); } else if (!File.Exists(s)) Copy(file, s); } catch { }
        }
    }

    // ------------------------------------------------------------------ safe file cleaning
    static class Files
    {
        static bool IsReparse(FileSystemInfo f) { return (f.Attributes & FileAttributes.ReparsePoint) != 0; }

        static bool IsSafePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string p = path.Trim().TrimEnd('\\');
            if (p.Length < 8) return false;
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
            string prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\');
            if (string.Equals(p, win, StringComparison.OrdinalIgnoreCase)) return false;
            if (string.Equals(p, prof, StringComparison.OrdinalIgnoreCase)) return false;
            if (string.Equals(p, DeskUser.Profile, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
        static DateTime Cutoff(double hours) { return hours > 0 ? DateTime.Now.AddHours(-hours) : DateTime.MaxValue; }

        public static long Size(string path, double minAgeHours)
        {
            if (!IsSafePath(path)) return 0;
            DateTime cutoff = Cutoff(minAgeHours);
            try
            {
                if (Directory.Exists(path)) return SizeDir(new DirectoryInfo(path), cutoff);
                if (File.Exists(path)) { var f = new FileInfo(path); return f.LastWriteTime < cutoff ? f.Length : 0; }
            }
            catch { }
            return 0;
        }
        static long SizeDir(DirectoryInfo d, DateTime cutoff)
        {
            long total = 0; FileSystemInfo[] items;
            try { items = d.GetFileSystemInfos(); } catch { return 0; }
            foreach (var it in items)
            {
                try
                {
                    if (IsReparse(it)) continue;
                    var sub = it as DirectoryInfo;
                    if (sub != null) total += SizeDir(sub, cutoff);
                    else if (it.LastWriteTime < cutoff) total += ((FileInfo)it).Length;
                }
                catch { }
            }
            return total;
        }

        /// Deletes the CONTENTS of a folder (or one file). Never follows links/junctions; skips files in use.
        public static long Clean(string path, double minAgeHours)
        {
            if (!IsSafePath(path)) return 0;
            DateTime cutoff = Cutoff(minAgeHours);
            try
            {
                if (Directory.Exists(path)) return CleanDir(new DirectoryInfo(path), cutoff);
                if (File.Exists(path)) return DeleteFile(new FileInfo(path), cutoff);
            }
            catch { }
            return 0;
        }
        static long DeleteFile(FileInfo f, DateTime cutoff)
        {
            try
            {
                if (IsReparse(f) || f.LastWriteTime >= cutoff) return 0;
                long len = f.Length;
                if ((f.Attributes & FileAttributes.ReadOnly) != 0) f.Attributes &= ~FileAttributes.ReadOnly;
                f.Delete();
                return len;
            }
            catch { return 0; }
        }
        static long CleanDir(DirectoryInfo d, DateTime cutoff)
        {
            long freed = 0; FileSystemInfo[] items;
            try { items = d.GetFileSystemInfos(); } catch { return 0; }
            foreach (var it in items)
            {
                try
                {
                    if (IsReparse(it)) continue;
                    var sub = it as DirectoryInfo;
                    if (sub != null)
                    {
                        DateTime stamp = sub.LastWriteTime;
                        freed += CleanDir(sub, cutoff);
                        if (stamp < cutoff) { try { sub.Delete(false); } catch { } }
                    }
                    else freed += DeleteFile((FileInfo)it, cutoff);
                }
                catch { }
            }
            return freed;
        }

        /// Expands patterns like "...\User Data\*\Cache\Cache_Data" or "...\thumbcache_*.db".
        public static List<string> Resolve(string pattern)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(pattern)) return result;
            if (pattern.IndexOf('*') < 0)
            {
                if (File.Exists(pattern) || Directory.Exists(pattern)) result.Add(pattern);
                return result;
            }
            string[] parts = pattern.Split('\\');
            var cur = new List<string> { parts[0] + "\\" };
            for (int i = 1; i < parts.Length; i++)
            {
                var next = new List<string>();
                bool last = i == parts.Length - 1;
                foreach (var c in cur)
                {
                    try
                    {
                        if (parts[i].IndexOf('*') >= 0)
                        {
                            next.AddRange(Directory.GetDirectories(c, parts[i]));
                            if (last) next.AddRange(Directory.GetFiles(c, parts[i]));
                        }
                        else
                        {
                            string p = IOPath.Combine(c, parts[i]);
                            if (last ? (File.Exists(p) || Directory.Exists(p)) : Directory.Exists(p)) next.Add(p);
                        }
                    }
                    catch { }
                }
                cur = next;
            }
            return cur;
        }
    }

    // ------------------------------------------------------------------ power settings
    class PSet
    {
        public Guid Sub, Setting; public uint Target; public bool Battery; // Battery: the value on battery instead of plugged in
        public PSet(string sub, string setting, uint target, bool battery = false) { Sub = new Guid(sub); Setting = new Guid(setting); Target = target; Battery = battery; }
    }

    static class Power
    {
        public static Guid ActiveScheme()
        {
            IntPtr p;
            if (Native.PowerGetActiveScheme(IntPtr.Zero, out p) != 0 || p == IntPtr.Zero) return Guid.Empty;
            try { return (Guid)Marshal.PtrToStructure(p, typeof(Guid)); }
            finally { Native.LocalFree(p); }
        }
        public static bool TryReadAC(Guid sub, Guid setting, out uint value)
        {
            value = 0;
            Guid s = ActiveScheme();
            if (s == Guid.Empty) return false;
            return Native.PowerReadACValueIndex(IntPtr.Zero, ref s, ref sub, ref setting, out value) == 0;
        }
        public static void WriteAC(Guid sub, Guid setting, uint value)
        {
            Guid s = ActiveScheme();
            uint r = Native.PowerWriteACValueIndex(IntPtr.Zero, ref s, ref sub, ref setting, value);
            if (r != 0) throw new Exception("Windows refused the power setting (error " + r + ").");
            Native.PowerSetActiveScheme(IntPtr.Zero, ref s);
        }
        /// Read / write one power setting of the active plan, plugged in (ac) or on battery.
        public static bool TryRead(bool ac, Guid sub, Guid setting, out uint value)
        {
            if (ac) return TryReadAC(sub, setting, out value);
            value = 0; Guid s = ActiveScheme();
            return s != Guid.Empty && Native.PowerReadDCValueIndex(IntPtr.Zero, ref s, ref sub, ref setting, out value) == 0;
        }
        public static void Write(bool ac, Guid sub, Guid setting, uint value)
        {
            if (ac) { WriteAC(sub, setting, value); return; }
            Guid s = ActiveScheme();
            uint r = Native.PowerWriteDCValueIndex(IntPtr.Zero, ref s, ref sub, ref setting, value);
            if (r != 0) throw new Exception("Windows refused the power setting (error " + r + ").");
            Native.PowerSetActiveScheme(IntPtr.Zero, ref s);
        }
        public static uint DefaultAC(Guid sub, Guid setting, uint fallback)
        {
            Guid s = ActiveScheme(); uint v;
            try { if (Native.PowerReadACDefaultIndex(IntPtr.Zero, ref s, ref sub, ref setting, out v) == 0) return v; } catch { }
            return fallback;
        }
        public static uint Default(bool ac, Guid sub, Guid setting, uint fallback)
        {
            if (ac) return DefaultAC(sub, setting, fallback);
            Guid s = ActiveScheme(); uint v;
            try { if (Native.PowerReadDCDefaultIndex(IntPtr.Zero, ref s, ref sub, ref setting, out v) == 0) return v; } catch { }
            return fallback;
        }
        public static string SchemeName(Guid scheme)
        {
            try
            {
                var buf = new byte[1024]; uint size = (uint)buf.Length;
                if (Native.PowerReadFriendlyName(IntPtr.Zero, ref scheme, IntPtr.Zero, IntPtr.Zero, buf, ref size) == 0)
                    return Encoding.Unicode.GetString(buf, 0, (int)size).TrimEnd('\0');
            }
            catch { }
            return "Unknown";
        }
    }

    // ------------------------------------------------------------------ RAM
    class ProcGroup { public string Name; public long Bytes; public int Count; public bool Protected; }

    static class Ram
    {
        static readonly HashSet<string> NoTrim = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "System", "Idle", "Registry", "Memory Compression", "smss", "csrss", "wininit", "services", "lsass", "dwm", "audiodg", "Secure System", "LsaIso", "vmmem" };

        public static readonly HashSet<string> Protected = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "System", "Idle", "Registry", "Memory Compression", "Secure System", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "LsaIso",
            "svchost", "dwm", "explorer", "fontdrvhost", "sihost", "ctfmon", "audiodg", "MsMpEng", "NisSrv", "SecurityHealthService", "SecurityHealthSystray",
            "spoolsv", "WUDFHost", "taskhostw", "StartMenuExperienceHost", "ShellExperienceHost", "SearchHost", "TextInputHost", "conhost", "dllhost",
            "WmiPrvSE", "smartscreen", "vmmem", "MpDefenderCoreService", "Quillion", "PulseOptimizer", "RuntimeBroker", "SearchIndexer", "System Idle Process", "Widgets", "LockApp", "claude"
        };

        public static long AvailBytes() { return (long)Native.Memory().ullAvailPhys; }

        public static long CacheBytes()
        {
            Native.PERFORMANCE_INFORMATION pi;
            if (Native.GetPerformanceInfo(out pi, Marshal.SizeOf(typeof(Native.PERFORMANCE_INFORMATION))))
                return (long)pi.SystemCache * (long)pi.PageSize;
            return 0;
        }

        public static long CommitBytes()
        {
            Native.PERFORMANCE_INFORMATION pi;
            if (Native.GetPerformanceInfo(out pi, Marshal.SizeOf(typeof(Native.PERFORMANCE_INFORMATION))))
                return (long)pi.CommitTotal * (long)pi.PageSize;
            return 0;
        }

        /// Trims idle working sets (not the app you are using) and, with admin rights, clears the standby cache.
        public static long Optimize(bool admin, out int trimmed, out bool purged)
        {
            long before = AvailBytes();
            trimmed = 0; purged = false;
            uint fg = 0;
            try { Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out fg); } catch { }
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id <= 4 || p.Id == (int)fg || NoTrim.Contains(p.ProcessName)) continue;
                    IntPtr h = Native.OpenProcess(0x1000 | 0x0100, false, p.Id);
                    if (h != IntPtr.Zero)
                    {
                        if (Native.EmptyWorkingSet(h)) trimmed++;
                        Native.CloseHandle(h);
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }
            if (admin)
            {
                try
                {
                    Native.EnablePrivilege("SeProfileSingleProcessPrivilege");
                    int cmd = 4; // MemoryPurgeStandbyList
                    purged = Native.NtSetSystemInformation(80, ref cmd, sizeof(int)) == 0;
                }
                catch { }
            }
            Thread.Sleep(400);
            return Math.Max(0, AvailBytes() - before);
        }

        public static List<ProcGroup> Top(int count)
        {
            var map = new Dictionary<string, ProcGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    string n = p.ProcessName; long ws = p.WorkingSet64;
                    ProcGroup g;
                    if (!map.TryGetValue(n, out g)) { g = new ProcGroup { Name = n, Protected = Protected.Contains(n) || p.Id <= 4 }; map[n] = g; }
                    g.Bytes += ws; g.Count++;
                }
                catch { }
                finally { p.Dispose(); }
            }
            return map.Values.OrderByDescending(g => g.Bytes).Take(count).ToList();
        }

        public static int Kill(string name)
        {
            int n = 0;
            foreach (var p in Process.GetProcessesByName(name))
            {
                try { p.Kill(); n++; } catch { }
                finally { p.Dispose(); }
            }
            return n;
        }
    }

    // ------------------------------------------------------------------ startup items
    class StartupItem { public string Name, Command, Location, Approved, ApprovedName; public bool Admin; }

    static class Startup
    {
        const string Ap = "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved";

        public static List<StartupItem> List()
        {
            var items = new List<StartupItem>();
            var sources = new[]
            {
                new { Key = "HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run", Approved = "HKCU\\" + Ap + "\\Run", Label = "This user", Admin = false },
                new { Key = "HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", Approved = "HKLM\\" + Ap + "\\Run", Label = "All users", Admin = true },
                new { Key = "HKLM\\SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run", Approved = "HKLM\\" + Ap + "\\Run32", Label = "All users (32-bit)", Admin = true }
            };
            foreach (var s in sources)
            {
                foreach (var n in Reg.ValueNames(s.Key))
                {
                    if (string.IsNullOrEmpty(n)) continue;
                    items.Add(new StartupItem { Name = n, Command = Reg.Str(s.Key, n) ?? "", Location = s.Label, Approved = s.Approved, ApprovedName = n, Admin = s.Admin });
                }
            }
            var folders = new[]
            {
                new { Path = DeskUser.StartupFolder, Approved = "HKCU\\" + Ap + "\\StartupFolder", Label = "Startup folder", Admin = false },
                new { Path = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), Approved = "HKLM\\" + Ap + "\\StartupFolder", Label = "Startup folder (all users)", Admin = true }
            };
            foreach (var f in folders)
            {
                try
                {
                    if (string.IsNullOrEmpty(f.Path) || !Directory.Exists(f.Path)) continue;
                    foreach (var file in Directory.GetFiles(f.Path))
                    {
                        string fn = IOPath.GetFileName(file);
                        if (fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        items.Add(new StartupItem { Name = IOPath.GetFileNameWithoutExtension(file), Command = file, Location = f.Label, Approved = f.Approved, ApprovedName = fn, Admin = f.Admin });
                    }
                }
                catch { }
            }
            return items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static bool IsEnabled(StartupItem it)
        {
            var b = Reg.Get(it.Approved, it.ApprovedName) as byte[];
            if (b != null && b.Length > 0) return (b[0] & 1) == 0;
            return true;
        }

        public static void SetEnabled(StartupItem it, bool enable)
        {
            var bytes = new byte[12];
            if (enable) bytes[0] = 2;
            else
            {
                bytes[0] = 3;
                Array.Copy(BitConverter.GetBytes(DateTime.Now.ToFileTimeUtc()), 0, bytes, 4, 8);
            }
            Reg.SetBinary(it.Approved, it.ApprovedName, bytes);
        }
    }

    // ------------------------------------------------------------------ hidden process runner
    static class Shell
    {
        public static int Run(string file, string args, out string output, Encoding enc = null, int timeoutMs = 3600000)
        {
            var psi = new ProcessStartInfo(file, args)
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            if (enc != null) { psi.StandardOutputEncoding = enc; psi.StandardErrorEncoding = enc; }
            using (var p = Process.Start(psi))
            {
                var errTask = p.StandardError.ReadToEndAsync();
                var outTask = p.StandardOutput.ReadToEndAsync(); // both async: the timeout below really works
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } p.WaitForExit(5000); output = "Timed out."; return -1; }
                p.WaitForExit();
                output = outTask.Result + errTask.Result;
                return p.ExitCode;
            }
        }
        public static int Run(string file, string args)
        {
            string ignored; return Run(file, args, out ignored);
        }
        public static string Sys(string exe) { return IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), exe); }

        /// Last meaningful lines of tool output (drops progress bars and blank lines).
        public static string Summary(string output, int lines)
        {
            if (string.IsNullOrEmpty(output)) return "";
            var all = output.Replace("\0", "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim()).Where(l => l.Length > 3 && !l.StartsWith("[") && l.IndexOf('%') < 0).ToList();
            return string.Join(" ", all.Skip(Math.Max(0, all.Count - lines)));
        }
    }
}
