// Quillion - plugins: parts of Quillion you add or remove yourself. A plugin is a .qln file (a zip):
//   plugin.json  what it is and which pages it adds
//   plugin.dll   its code, built against Quillion.exe (see PluginApi.cs and plugins/README.md)
//   signature    our team signs official plugins in GitHub; Quillion checks that before it loads one, every time
// Plugins run with the same rights as Quillion, so a plugin without our signature ("your own plugin") only loads
// after you turned that on yourself, said yes to a warning, and only on this PC (its hash is kept in HKLM).
// Installed plugins are in ProgramData\Quillion\plugins, where only administrators can write.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Pulse
{
    class PluginPage { public string Id, Tab, Icon, Title, Sub; }

    class PluginFile
    {
        public string Id, Name, Version, About, By, Group, Class, Min, Hash;
        public bool Official;
        public List<PluginPage> Pages = new List<PluginPage>();
        public byte[] Dll, Raw;
    }

    static class PluginStore
    {
        public const int Api = 1;
        public static readonly string[] Places = { "Optimize", "Gaming", "Apps", "Tools" };
        /// The public half of the key that signs official plugins (the private half is a GitHub secret).
        const string Key = "<RSAKeyValue><Modulus>0bOKLv0GYzxo43TS/U7XnjXl/cE8vIRbAuJbm5EViA/E1f5dqmKXXWw1AtKjR0F5YJxg2vEe17YDYliRRiixOxPk3BQWcy9f2ZY30Nk2jRpJxmv2fguN2G30tRVE7mS708Kb+EKzG+aH9sPhlsKyorh8AalCYvTO02DcEGSRLs5z9vi4OJNeLxWXRGVCCwknoOCSjkXg0BOiiJfaQdeli0vaHX7dYdir+rZ+s+s8odMotXGmKOz43LlOx0SiKBIpgkRg8N+F7VemcyMISP3yJwuxoPk/dwNJ233UiMDhq3uwVG+bZJBOCGs7z5zhj8KpC7GdgplFzRwZ3xH80hV2xUr0JlflJMf9KkgfMEnIHTwQHBLFBZ5GkzL6Oycbv5HZnFf/XHyPrdNtCqUoM+KPSiHEFz6riCe8I1hWMotCEzys3/hM4/JVHOnHsOs5kP8WRBWLd2UCY0Vydqkau0EBDXQvMytd4QmoceP1gkSIBU+1qyYp9A5UBBye3Nf2pnld</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        internal static string TestKey; // only while a test runs
        static readonly Dictionary<string, string> testOwn = new Dictionary<string, string>();
        const string OwnKey = @"SOFTWARE\Quillion\OwnPlugins";

        public static string Dir
        {
            get
            {
                string t = Settings.Test ? Environment.GetEnvironmentVariable("QUILLION_PLUGINDIR") : null;
                return t ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Quillion", "plugins");
            }
        }

        /// What the signature covers: every file in the zip but the signature, by name and SHA-256.
        static byte[] Body(SortedDictionary<string, byte[]> files)
        {
            var sb = new StringBuilder();
            using (var sha = SHA256.Create())
                foreach (var f in files) if (f.Key != "signature") sb.Append(f.Key).Append(':').Append(Hex(sha.ComputeHash(f.Value))).Append('\n');
            return Encoding.UTF8.GetBytes(sb.ToString());
        }
        public static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }
        public static string Sha(byte[] b) { using (var sha = SHA256.Create()) return Hex(sha.ComputeHash(b)); }

        static bool Verify(byte[] body, string sig, string key)
        {
            if (string.IsNullOrEmpty(key) || key.StartsWith("PLUGIN_")) return false;
            try { using (var rsa = new RSACng()) { rsa.FromXmlString(key); return rsa.VerifyData(body, Convert.FromBase64String(sig.Trim()), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1); } }
            catch { return false; }
        }

        /// Signs a plugin (for plugins/build.ps1 and the tests).
        public static byte[] Sign(byte[] qln, string privateKey)
        {
            var files = Unzip(qln); files.Remove("signature");
            string sig; using (var rsa = new RSACng()) { rsa.FromXmlString(privateKey); sig = Convert.ToBase64String(rsa.SignData(Body(files), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)); }
            files["signature"] = Encoding.ASCII.GetBytes(sig); return Zip(files);
        }

        static SortedDictionary<string, byte[]> Unzip(byte[] qln)
        {
            var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal); long all = 0;
            using (var z = new ZipArchive(new MemoryStream(qln), ZipArchiveMode.Read))
                foreach (var e in z.Entries)
                {
                    if (e.FullName.EndsWith("/")) continue;
                    if (files.ContainsKey(e.FullName) || e.Length > 30000000 || (all += e.Length) > 60000000) throw new InvalidDataException("bad zip");
                    using (var s = e.Open()) { var m = new MemoryStream(); s.CopyTo(m); files[e.FullName] = m.ToArray(); }
                }
            return files;
        }
        public static byte[] Zip(SortedDictionary<string, byte[]> files)
        {
            var m = new MemoryStream();
            using (var z = new ZipArchive(m, ZipArchiveMode.Create, true))
                foreach (var f in files) using (var s = z.CreateEntry(f.Key).Open()) s.Write(f.Value, 0, f.Value.Length);
            return m.ToArray();
        }

        /// Reads a .qln and checks it. null + why when it is not good.
        public static PluginFile Read(byte[] qln, out string why)
        {
            why = null;
            try
            {
                if (qln == null || qln.Length < 30 || qln.Length > 40000000) { why = "This is not a Quillion plugin."; return null; }
                var files = Unzip(qln); byte[] json, dll, sig;
                if (!files.TryGetValue("plugin.json", out json) || !files.TryGetValue("plugin.dll", out dll)) { why = "This is not a Quillion plugin."; return null; }
                var d = new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(json)) as Dictionary<string, object>;
                if (d == null) { why = "This plugin is broken."; return null; }
                var p = new PluginFile { Id = J.Str(d, "id"), Name = J.Str(d, "name"), Version = J.Str(d, "version"), About = J.Str(d, "about"), By = J.Str(d, "by"), Group = J.Str(d, "group"), Class = J.Str(d, "class"), Min = J.Str(d, "min"), Dll = dll, Raw = qln, Hash = Sha(qln) };
                int api; int.TryParse(Convert.ToString(d.ContainsKey("api") ? d["api"] : "0"), out api);
                if (!Regex.IsMatch(p.Id ?? "", @"^[a-z][a-z0-9-]{1,29}$") || string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 40 || !Regex.IsMatch(p.Version ?? "", @"^\d{1,4}(\.\d{1,4}){1,3}$")
                    || !Places.Contains(p.Group) || !Regex.IsMatch(p.Class ?? "", @"^[A-Za-z_][A-Za-z0-9_.]{1,120}$")) { why = "This plugin is broken: its plugin.json is not right."; return null; }
                if (api > Api || Newer(p.Min, PulseApp.AppVersion)) { why = p.Name + " needs a newer Quillion. Update Quillion first."; return null; }
                foreach (var o in J.List(d, "pages"))
                {
                    var pg = new PluginPage { Id = J.Str(o, "id"), Tab = J.Str(o, "tab"), Icon = J.Str(o, "icon"), Title = J.Str(o, "title"), Sub = J.Str(o, "sub") };
                    if (!Regex.IsMatch(pg.Id ?? "", @"^[A-Z][A-Za-z0-9]{1,23}$") || string.IsNullOrWhiteSpace(pg.Tab) || pg.Tab.Length > 24) { why = "This plugin is broken: a page is not right."; return null; }
                    if (string.IsNullOrEmpty(pg.Title)) pg.Title = pg.Tab; p.Pages.Add(pg);
                }
                if (p.Pages.Count == 0 || p.Pages.Count > 4) { why = "This plugin is broken: it needs one to four pages."; return null; }
                p.Official = files.TryGetValue("signature", out sig) && (Verify(Body(files), Encoding.ASCII.GetString(sig), Key) || Settings.Test && Verify(Body(files), Encoding.ASCII.GetString(sig), TestKey));
                return p;
            }
            catch { why = "This is not a Quillion plugin, or it is broken."; return null; }
        }

        public static bool Newer(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return false;
            Version x, y; return Version.TryParse(a, out x) && Version.TryParse(b, out y) && x > y;
        }

        // ---- your own plugins: allowed one by one, by their hash, in a place only administrators can write
        public static bool OwnAllowed(string id, string hash)
        {
            if (Settings.Test) { string h; return testOwn.TryGetValue(id, out h) && h == hash; }
            try { using (var k = Registry.LocalMachine.OpenSubKey(OwnKey)) return k != null && (k.GetValue(id) as string) == hash; } catch { return false; }
        }
        static void Own(string id, string hash)
        {
            if (Settings.Test) { if (hash == null) testOwn.Remove(id); else testOwn[id] = hash; return; }
            using (var k = Registry.LocalMachine.CreateSubKey(OwnKey)) { if (hash == null) k.DeleteValue(id, false); else k.SetValue(id, hash); }
        }

        /// Only administrators may change the folder: plugins run with the rights of Quillion.
        static void MakeDir()
        {
            var ds = new DirectorySecurity(); ds.SetAccessRuleProtection(true, false);
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            foreach (var who in new[] { admins, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null) })
                ds.AddAccessRule(new FileSystemAccessRule(who, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            ds.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            if (Settings.Test) { Directory.CreateDirectory(Dir); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(Dir)); Directory.CreateDirectory(Dir);
            try { ds.SetOwner(admins); } catch { }
            Directory.SetAccessControl(Dir, ds);
        }

        /// Puts a plugin in. own: the person said yes to a plugin without our signature.
        public static bool Install(PluginFile p, bool own, out string why)
        {
            why = null;
            if (!p.Official && !own) { why = "This plugin is not signed by the Quillion team."; return false; }
            try
            {
                MakeDir(); string to = Path.Combine(Dir, p.Id + ".qln"), tmp = to + ".new";
                File.WriteAllBytes(tmp, p.Raw); if (File.Exists(to)) File.Delete(to); File.Move(tmp, to);
                Own(p.Id, p.Official ? null : p.Hash); return true;
            }
            catch (UnauthorizedAccessException) { why = "Installing plugins needs administrator rights. Restart Quillion as admin."; return false; }
            catch (Exception ex) { why = "Could not install it: " + ex.Message; return false; }
        }

        public static void Remove(string id)
        {
            try { File.Delete(Path.Combine(Dir, id + ".qln")); } catch { }
            try { Own(id, null); } catch { }
        }

        /// The plugins that may load: official ones, and your own ones you allowed on this PC.
        public static List<PluginFile> Installed(out List<string> refused)
        {
            var list = new List<PluginFile>(); refused = new List<string>();
            if (!Directory.Exists(Dir)) return list;
            foreach (var f in Directory.GetFiles(Dir, "*.qln").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                string why; byte[] b; try { b = File.ReadAllBytes(f); } catch { continue; }
                var p = Read(b, out why);
                if (p == null) { refused.Add(Path.GetFileNameWithoutExtension(f) + ": " + why); continue; }
                if (!string.Equals(p.Id + ".qln", Path.GetFileName(f), StringComparison.OrdinalIgnoreCase)) { refused.Add(p.Name + ": the file has another name than the plugin."); continue; }
                if (!p.Official && !OwnAllowed(p.Id, p.Hash)) { refused.Add(p.Name + ": not signed, and not allowed on this PC."); continue; }
                list.Add(p);
            }
            return list;
        }

        // ---- the official list on our website
        public const string Site = "https://quillion-optimizer.pages.dev/plugins/";
        public static List<Dictionary<string, object>> Index(out string why)
        {
            why = null;
            try
            {
                string t = Settings.Test ? Environment.GetEnvironmentVariable("QUILLION_PLUGININDEX") : null;
                string json = t != null ? File.ReadAllText(t) : Encoding.UTF8.GetString(Fetch(Site + "index.json", 2000000));
                var d = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
                return J.List(d, "plugins").Where(x => Regex.IsMatch(J.Str(x, "id") ?? "", @"^[a-z][a-z0-9-]{1,29}$")).ToList();
            }
            catch { why = "Could not get the list of plugins. Check your internet."; return new List<Dictionary<string, object>>(); }
        }
        public static byte[] Get(string id)
        {
            string t = Settings.Test ? Environment.GetEnvironmentVariable("QUILLION_PLUGININDEX") : null;
            if (t != null) return File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(t), id + ".qln"));
            return Fetch(Site + id + ".qln", 40000000);
        }
        static byte[] Fetch(string url, int max)
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            var rq = (HttpWebRequest)WebRequest.Create(url); rq.UserAgent = "Quillion"; rq.Timeout = 30000; rq.AllowAutoRedirect = false;
            using (var rs = rq.GetResponse()) using (var s = rs.GetResponseStream())
            {
                var m = new MemoryStream(); var buf = new byte[65536]; int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) { m.Write(buf, 0, n); if (m.Length > max) throw new InvalidDataException("too big"); }
                return m.ToArray();
            }
        }
    }

    public partial class PulseApp
    {
        internal const string AppVersion = Version;
        readonly Dictionary<string, Quillion.Plugin> plugs = new Dictionary<string, Quillion.Plugin>();
        readonly Dictionary<string, PluginFile> plugFiles = new Dictionary<string, PluginFile>();
        readonly Dictionary<string, string> plugPage = new Dictionary<string, string>(); // page id -> plugin id
        readonly Dictionary<string, string> plugGameSent = new Dictionary<string, string>();
        List<string> plugRefused = new List<string>();
        static readonly List<string> plugAsk = new List<string>(); // .qln files opened with Quillion
        StackPanel plugOut; List<Dictionary<string, object>> plugIndex; bool plugBusy;

        // ---- what Quillion.Q uses
        internal bool PlugIsAdmin { get { return isAdmin; } }
        internal bool PlugTesting { get { return selfTest || Settings.Test; } }
        internal string PlugGame { get { return curGame == null ? null : curGame.Name; } }
        internal Window PlugWindow { get { return win; } }
        internal void PlugLog(string t, string k) { Log(t, k); }
        internal void PlugOpen(string page) { var rb = E<RadioButton>("Nav" + page); if (rb != null) rb.IsChecked = true; }
        internal TextBlock PlugText(string t, string s, double top) { return TeamText(t, s, top); }
        internal Button PlugButton(string t, string k, Action<Button> a) { return TeamButton(t, k, a); }
        internal StackPanel PlugSection(Panel to, string t) { return PfSection(to, t); }
        internal Grid PlugTwoSides(FrameworkElement l, FrameworkElement r) { return TwoSides(l, r); }
        internal List<string> PlugBoost()
        {
            var done = new List<string>(); string ov = Native.GetOverlay();
            if (ov != null && ov != Overlay["Performance"])
            {
                if (string.IsNullOrEmpty(Settings.Get("gbPrevOverlay"))) Settings.Set("gbPrevOverlay", ov);
                try { Native.PowerSetActiveOverlayScheme(new Guid(Overlay["Performance"])); done.Add("best performance on"); } catch { }
            }
            FreeRam(true); done.Add("RAM freed");
            if (Settings.Get("resBoost") == "1") { ResBoostOn(false); if (resBoosted) done.Add("Resolution Boost on"); }
            UpdatePowerUi(); return done;
        }
        internal bool PlugGameInFront()
        {
            if (curGame == null) return false; if (selfTest) return curGame.Foreground;
            try { uint pid; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid); return pid == (uint)curGame.Pid; } catch { return false; }
        }
        internal GameInfo PlugGameInfo { get { return curGame; } } // for official plugins
        // the music state, for the Lyrics plugin
        internal bool LyrSes { get { return musicSes != null; } }
        internal bool LyrPlaying { get { return musicPlaying; } }
        internal string LyrTrackKey { get { return musicTrackKey; } }
        internal string LyrTitle { get { return musicNowTitle; } }
        internal string LyrArtist { get { return musicNowArtist; } }
        internal bool LyrHelperOk { get { return musicHelperOk; } }
        internal bool LyrTitleSongKnown { get { return musicTitleSong != null; } }
        internal double LyrLen { get { return musicLen; } }
        internal double LyrTitleLen { get { return musicTitleLen; } }
        internal DateTime LyrTitleStart { get { return musicTitleStart; } }
        internal bool LyrTitleStartKnown { get { return musicTitleStartKnown; } }
        internal double LyrTitlePos() { return MusicTitlePos(); }
        internal double LyrPosBase { get { return musicPosBase; } }
        internal DateTime LyrPosTime { get { return musicPosTime; } }
        internal void LyrAskTime() { MusicAsk("time", 0); }
        internal void PlugMusicTick() { foreach (var p in plugs.Values.ToList()) { var x = p; PlugSafe(x, () => x.MusicTick()); } }
        internal string PlugDataDir { get { return logDir; } }
        internal void PlugFrameGen() { FrameGenSoon(null); }
        internal void PlugBusy(int c) { SetBusy(c); }
        internal MessageBoxResult PlugAsk(string t, MessageBoxButton b, MessageBoxImage i) { return Ask(t, b, i); }
        internal Border PlugRow(UIElement c) { return TeamRow(c); }
        internal TextBlock PlugLine(string t, bool strong) { return TeamLine(t, strong); }
        internal static void PlugDoEvents() { DoEvents(); }
        internal void PlugShot(string n) { Shot(n); }
        readonly Dictionary<int, Action> plugKeys = new Dictionary<int, Action>();
        readonly Dictionary<int, string> plugKeyOwner = new Dictionary<int, string>();
        string plugStarting; // the plugin whose Start runs now, so its hotkeys can be removed with it
        internal bool PlugHotkey(char key, Action run)
        {
            if (selfTest || Settings.Test) return true;
            key = char.ToUpperInvariant(key); if (key < 'A' || key > 'Z') return false;
            int id = HotkeyId + 100 + (key - 'A'); if (plugKeys.ContainsKey(id)) return false;
            var h = new System.Windows.Interop.WindowInteropHelper(win).Handle;
            if (!RegisterHotKey(h, id, 0x0002 | 0x0004 | 0x4000, key)) return false;
            plugKeys[id] = run; plugKeyOwner[id] = plugStarting; return true;
        }
        void PlugDropKeys(string pluginId)
        {
            var h = new System.Windows.Interop.WindowInteropHelper(win).Handle;
            foreach (var id in plugKeyOwner.Where(x => x.Value == pluginId).Select(x => x.Key).ToList()) { UnregisterHotKey(h, id); plugKeys.Remove(id); plugKeyOwner.Remove(id); }
        }
        internal bool? PlugIsOn(string id) { var t = tweaks.FirstOrDefault(x => x.Id == id); if (t == null || !t.IsAvailable) return null; return t.IsOn; }
        void RestartApp()
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--restart") { UseShellExecute = false }); Application.Current.Shutdown(); }
            catch { Log("Could not restart. Close Quillion and open it again.", "warn"); }
        }
        internal void PlugTweakList(Quillion.Plugin p, StackPanel to, string header) { BuildTweakList(to, tweaks.Where(t => t.Cat == "p:" + p.Id), header); }

        /// Before the pages are wired: loads every plugin that may load and adds its pages.
        void LoadPlugins()
        {
            Quillion.Q.App = this;
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) => new AssemblyName(e.Name).Name == "Quillion" ? typeof(PulseApp).Assembly : null;
            List<PluginFile> list; try { list = PluginStore.Installed(out plugRefused); } catch { list = new List<PluginFile>(); }
            foreach (var f in list) PlugLoad(f);
        }

        bool PlugLoad(PluginFile f)
        {
            if (plugs.ContainsKey(f.Id)) return false;
            if (f.Pages.Any(pg => Pages.Contains(pg.Id) || plugPage.ContainsKey(pg.Id))) { plugRefused.Add(f.Name + ": one of its pages has the same name as another page."); return false; }
            Quillion.Plugin p;
            try
            {
                var t = Assembly.Load(f.Dll).GetType(f.Class, true);
                if (!typeof(Quillion.Plugin).IsAssignableFrom(t)) throw new InvalidCastException();
                p = (Quillion.Plugin)Activator.CreateInstance(t); p.Id = f.Id;
                foreach (var tw in p.Tweaks() ?? new Quillion.PluginTweak[0])
                {
                    var x = tw; if (x == null || x.Id == null || tweaks.Any(o => o.Id == x.Id)) continue;
                    tweaks.Add(new Tweak { Id = x.Id, Cat = "p:" + f.Id, Name = x.Name, Desc = x.Desc, Note = x.Note, Admin = x.Admin, Rec = x.Recommended, Risk = x.Advanced ? "Advanced" : "Safe", Test = x.IsOn, Available = x.Available, Apply = x.TurnOn, Revert = x.TurnOff });
                }
            }
            catch (Exception ex) { plugRefused.Add(f.Name + ": could not start (" + ex.GetType().Name + ")."); return false; }
            plugs[f.Id] = p; plugFiles[f.Id] = f;
            foreach (var pg in f.Pages) PlugAddPage(f, pg);
            return true;
        }

        void PlugAddPage(PluginFile f, PluginPage pg)
        {
            plugPage[pg.Id] = f.Id;
            var body = new StackPanel { Name = "PlugBody" + pg.Id };
            var inner = new StackPanel { Margin = new Thickness(36, 0, 36, 28) };
            inner.Children.Add(TeamText(pg.Title, "H1"));
            if (!string.IsNullOrEmpty(pg.Sub)) { var sub = TeamText(pg.Sub, "Sub"); sub.Margin = new Thickness(0, 4, 0, 22); inner.Children.Add(sub); }
            inner.Children.Add(body);
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed, Content = inner };
            var host = (Panel)E<FrameworkElement>("PageDashboard").Parent; host.Children.Add(sv); Grid.SetRow(sv, 1);
            var rb = new RadioButton { GroupName = "pages" }; ((Panel)E<RadioButton>("NavDashboard").Parent).Children.Add(rb);
            win.RegisterName("Page" + pg.Id, sv); win.RegisterName("Nav" + pg.Id, rb); win.RegisterName("PlugBody" + pg.Id, body);
            Pages.Add(pg.Id); Tabs[pg.Id] = new[] { pg.Tab, string.IsNullOrEmpty(pg.Icon) ? "\uEA86" : pg.Icon };
            int g = Array.FindIndex(Groups, x => x[0] == f.Group); if (g >= 0 && !Groups[g].Contains(pg.Id)) Groups[g] = Groups[g].Concat(new[] { pg.Id }).ToArray(); // official ones keep their old place
            string id = pg.Id; rb.Checked += (s, e) => ShowPage(id);
        }

        void PlugDropPages(string pluginId)
        {
            foreach (var pg in plugPage.Where(x => x.Value == pluginId).Select(x => x.Key).ToList())
            {
                if (curPage == pg) E<RadioButton>("NavPlugins").IsChecked = true;
                var sv = E<FrameworkElement>("Page" + pg); var rb = E<RadioButton>("Nav" + pg);
                if (sv != null) ((Panel)sv.Parent).Children.Remove(sv); if (rb != null) ((Panel)rb.Parent).Children.Remove(rb);
                foreach (var n in new[] { "Page", "Nav", "PlugBody" }) try { win.UnregisterName(n + pg); } catch { }
                Pages.Remove(pg); Tabs.Remove(pg); plugPage.Remove(pg);
                foreach (var k in lastPage.Where(x => x.Value == pg).Select(x => x.Key).ToList()) lastPage.Remove(k);
            }
            tweaks.RemoveAll(t => t.Cat == "p:" + pluginId);
        }

        /// After the window is up: every plugin starts, and a .qln that opened Quillion is offered.
        void StartPlugins()
        {
            if (!selfTest && Settings.Get("plugRestart") != null) Settings.Set("plugRestart", null); // this is that restart, also when it was not done with our button
            foreach (var p in plugs.Values.ToList()) { plugStarting = p.Id; PlugSafe(p, () => p.Start()); } plugStarting = null;
            foreach (var r in plugRefused) Log("Plugin not loaded: " + r, "warn");
            string off = Settings.Get("scanOff");
            if (off != null && !plugs.ContainsKey("ping") && !selfTest && !Settings.Test && off.IndexOf('"') < 0)
            { ThreadPool.QueueUserWorkItem(_ => { string o; try { if (Shell.Run(Shell.Sys("netsh.exe"), "wlan set autoconfig enabled=yes interface=\"" + off + "\"", out o, null, 10000) == 0) win.Dispatcher.BeginInvoke(new Action(() => Settings.Set("scanOff", null))); } catch { } }); }
            PlugInbox(); PlugMove();
        }

        void PlugSafe(Quillion.Plugin p, Action a)
        {
            try { a(); } catch (Exception ex) { Log("The plugin " + (plugFiles.ContainsKey(p.Id) ? plugFiles[p.Id].Name : p.Id) + " had a problem: " + ex.Message, "warn"); }
        }

        void PlugShow(string page)
        {
            string id; if (!plugPage.TryGetValue(page, out id)) return;
            var body = E<StackPanel>("PlugBody" + page); body.Children.Clear(); var p = plugs[id]; PlugSafe(p, () => p.Show(page, body));
        }
        void PlugLeave(string page, string next)
        {
            string id; if (page == next || !plugPage.TryGetValue(page, out id)) return; var p = plugs[id]; PlugSafe(p, () => p.Leave(page));
        }
        bool PlugWatch { get { return plugs.Values.Any(p => { try { return p.WatchGames; } catch { return false; } }); } }
        void PlugGames()
        {
            string g = PlugGame;
            foreach (var p in plugs.Values.ToList())
            {
                bool w; try { w = p.WatchGames; } catch { w = false; }
                string was; plugGameSent.TryGetValue(p.Id, out was);
                if (!w || was == g) continue; plugGameSent[p.Id] = g; var x = p; PlugSafe(x, () => x.GameChanged(g));
            }
        }
        void PlugClose() { foreach (var p in plugs.Values.ToList()) { var x = p; PlugSafe(x, () => x.Closing()); } }

        // ------------------------------------------------------------ installing
        /// Quillion opened with a .qln (double-click): the running Quillion finds it in this folder.
        static string PlugInboxDir { get { return Path.Combine(DeskUser.Local, "Quillion", "open"); } }
        static void PlugHandOver(string file)
        {
            try { Directory.CreateDirectory(PlugInboxDir); File.Copy(file, Path.Combine(PlugInboxDir, Guid.NewGuid().ToString("N") + ".qln"), true); } catch { }
        }
        void PlugInbox()
        {
            try
            {
                if (!Directory.Exists(PlugInboxDir)) return;
                foreach (var f in Directory.GetFiles(PlugInboxDir, "*.qln")) { byte[] b = null; try { b = File.ReadAllBytes(f); File.Delete(f); } catch { } if (b != null) PlugOffer(b, Path.GetFileName(f)); }
            }
            catch { }
        }

        /// Asks, then installs a .qln you opened yourself.
        void PlugOffer(byte[] qln, string from)
        {
            string why; var p = PluginStore.Read(qln, out why);
            E<RadioButton>("NavPlugins").IsChecked = true;
            if (p == null) { Ask(why, MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            bool own = false;
            if (!p.Official)
            {
                if (Settings.Get("ownPlugins") != "1") { Ask(p.Name + " is not signed by the Quillion team, so Quillion does not open it.\n\nDid you make it yourself? Turn on \"Allow my own plugins\" on the Plugins page first.", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
                if (Ask(p.Name + " is NOT checked by the Quillion team.\n\nA plugin can do everything Quillion can do on this PC, as administrator. Only install it if you made it yourself, or fully trust who did.\n\nInstall it, only on this PC?", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                own = true;
            }
            else if (Ask("Install the plugin " + p.Name + " " + p.Version + "?\n\n" + p.About, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            PlugPut(p, own);
        }

        bool PlugPut(PluginFile p, bool own)
        {
            string why; bool update = plugs.ContainsKey(p.Id);
            if (!PluginStore.Install(p, own, out why)) { Log(why, "warn"); if (plugOut != null) PlugDraw(); return false; }
            if (update) { Log(p.Name + " is updated. Restart Quillion to use the new version.", "ok"); Settings.Set("plugRestart", "1"); }
            else if (PlugLoad(p)) { var x = plugs[p.Id]; plugStarting = p.Id; PlugSafe(x, () => x.Start()); plugStarting = null; Log(p.Name + " is added. It is under " + p.Group + ".", "ok"); }
            else Log(p.Name + " is installed, but could not start: " + (plugRefused.LastOrDefault() ?? ""), "warn");
            if (plugOut != null) PlugDraw();
            return true;
        }

        void PlugRemove(string id)
        {
            Quillion.Plugin p; PluginFile f; plugs.TryGetValue(id, out p); plugFiles.TryGetValue(id, out f);
            string name = f != null ? f.Name : id;
            if (p != null)
            {
                foreach (var t in tweaks.Where(t => t.Cat == "p:" + id && t.IsOn).ToList()) try { if (!selfTest) t.Revert(); } catch { }
                PlugSafe(p, () => p.Closing());
            }
            PlugDropPages(id); PlugDropKeys(id); plugs.Remove(id); plugFiles.Remove(id); plugGameSent.Remove(id); PluginStore.Remove(id);
            Settings.Set("plugGone." + id, "1"); // not put back by the move to plugins
            Log(name + " is removed.", "ok"); if (plugOut != null) PlugDraw();
        }

        /// Updated from a Quillion without plugins, but adding them needs administrator rights: say so, or parts just seem gone.
        bool PlugWaits { get { return !isAdmin && Settings.Get("plugStart") == null && Settings.Get("plugWant") == "1"; } }

        /// In the background: newer versions of official plugins, and once the parts that used to be built in.
        void PlugMove()
        {
            if (selfTest) return;
            bool first = Settings.Get("plugStart") == null;
            if (first && Settings.Get("plugWant") == null) Settings.Set("plugWant", Settings.Get("v3") != null ? "1" : "0"); // 1: had Quillion before plugins, so the parts come back
            bool before = Settings.Get("plugWant") == "1";
            if (!isAdmin) return; // PlugWaits tells why they are not there yet
            var mine = new Dictionary<string, PluginFile>(plugFiles); // a copy: the window changes the real one meanwhile
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string why; var list = PluginStore.Index(out why); if (why != null) return; bool all = true;
                foreach (var d in list)
                {
                    string id = J.Str(d, "id"), ver = J.Str(d, "version"); PluginFile have; bool had = mine.TryGetValue(id, out have);
                    bool wasIn = J.Yes(d, "wasBuiltIn") && first && before && Settings.Get("plugGone." + id) == null;
                    if (!(had && have.Official && PluginStore.Newer(ver, have.Version)) && !(wasIn && !had)) continue;
                    try
                    {
                        var p = PluginStore.Read(PluginStore.Get(id), out why);
                        bool put = p != null && p.Official && p.Id == id && (bool)win.Dispatcher.Invoke(new Func<bool>(() => PlugPut(p, false)));
                        if (!put && wasIn) all = false;
                    }
                    catch { if (wasIn) all = false; }
                }
                if (all) win.Dispatcher.BeginInvoke(new Action(() => Settings.Set("plugStart", "1"))); // a download failed, or it could not be saved: the next start tries again
            });
        }

        // ------------------------------------------------------------ the page
        void ShowPlugins()
        {
            var to = E<StackPanel>("PluginsBody"); to.Children.Clear();
            plugOut = new StackPanel(); to.Children.Add(plugOut); PlugDraw();
            if (plugIndex == null && !plugBusy)
            {
                plugBusy = true;
                ThreadPool.QueueUserWorkItem(_ => { string why; var l = PluginStore.Index(out why); win.Dispatcher.BeginInvoke(new Action(() => { plugBusy = false; plugIndex = why == null ? l : null; if (plugOut != null) PlugDraw(why); })); });
            }
        }
        void PluginsLeave() { plugOut = null; }

        void PlugDraw(string why = null)
        {
            if (plugOut == null) return; plugOut.Children.Clear();
            if (Settings.Get("plugRestart") == "1")
            {
                var r = PfSection(plugOut, null); r.Children.Add(TwoSides(TeamText("A plugin was updated. Restart Quillion to use the new version.", "Small"), TeamButton("Restart", "Primary", b => { Settings.Set("plugRestart", null); RestartApp(); })));
            }
            if (PlugWaits)
            {
                var w = PfSection(plugOut, "Your parts are plugins now");
                w.Children.Add(TeamText("Crosshair, Ping, Launcher and more are plugins since 3.5. Restart Quillion as admin once, and the ones you had come back by themselves.", "Small", 2));
                var go = TeamButton("Restart as admin", "Primary", b => RestartAsAdmin()); go.HorizontalAlignment = HorizontalAlignment.Left; go.Margin = new Thickness(0, 14, 0, 0); w.Children.Add(go);
            }
            var mine = PfSection(plugOut, "Your plugins");
            if (plugs.Count == 0) mine.Children.Add(TeamText("No plugins yet. Pick what you want below: only what you use is in Quillion.", "Small", 2));
            foreach (var f in plugFiles.Values.OrderBy(x => x.Name))
            {
                var id = f.Id; var words = new StackPanel();
                words.Children.Add(TeamText(f.Name + "  " + f.Version, "CardTitle"));
                words.Children.Add(TeamText((f.Official ? "Official" : "Not checked by the Quillion team") + "  \u00B7  " + f.Group + (string.IsNullOrEmpty(f.About) ? "" : "  \u00B7  " + f.About), "Small", 2));
                var rm = TeamButton("Remove", "Ghost", b => PlugRemove(id)); AutomationProperties.SetName(rm, "Remove " + f.Name); rm.VerticalAlignment = VerticalAlignment.Center;
                var line = TwoSides(words, rm); line.Margin = new Thickness(0, 12, 0, 0); mine.Children.Add(line);
            }
            foreach (var r in plugRefused.Distinct()) mine.Children.Add(TeamText("Not loaded: " + r, "Small", 10));

            var get = PfSection(plugOut, "Add plugins");
            if (plugIndex == null) get.Children.Add(TeamText(why ?? "Getting the list...", "Small", 2));
            else
            {
                var left = plugIndex.Where(d => !plugs.ContainsKey(J.Str(d, "id"))).ToList();
                if (left.Count == 0) get.Children.Add(TeamText("You have every plugin.", "Small", 2));
                foreach (var grp in left.GroupBy(d => J.Str(d, "group")).OrderBy(g => Array.IndexOf(PluginStore.Places, g.Key)))
                {
                    get.Children.Add(TeamText(grp.Key, "Label", 16));
                    foreach (var d in grp)
                    {
                        string id = J.Str(d, "id"), name = J.Str(d, "name"); var words = new StackPanel();
                        words.Children.Add(TeamText(name, "CardTitle")); words.Children.Add(TeamText(J.Str(d, "about") ?? "", "Small", 2));
                        var add = TeamButton("Add", "Primary", b => PlugGet(id, name, b)); AutomationProperties.SetName(add, "Add " + name); add.VerticalAlignment = VerticalAlignment.Center;
                        if (!isAdmin) { add.IsEnabled = false; add.ToolTip = "Restart Quillion as admin to add plugins"; }
                        var line = TwoSides(words, add); line.Margin = new Thickness(0, 10, 0, 0); get.Children.Add(line);
                    }
                }
            }
            var file = TeamButton("Install a .qln file", "Ghost", b => PlugPickFile()); file.HorizontalAlignment = HorizontalAlignment.Left; file.Margin = new Thickness(0, 16, 0, 0); get.Children.Add(file);

            var own = PfSection(plugOut, "Your own plugins");
            own.Children.Add(TeamText("Anyone can make a plugin. Until our team has checked it, it only works on the PC of who made it. Plugins run as administrator, like Quillion, so only allow this for plugins you made yourself.", "Small", 2));
            var sw = new System.Windows.Controls.Primitives.ToggleButton { Style = (Style)win.FindResource("Switch"), IsChecked = Settings.Get("ownPlugins") == "1", VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(sw, "Allow my own plugins");
            sw.Click += (s, e) =>
            {
                if (sw.IsChecked == true && Ask("Allow plugins that are not checked by the Quillion team?\n\nYou are still asked for each plugin. A bad plugin can do anything on this PC.", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) { sw.IsChecked = false; return; }
                Settings.Set("ownPlugins", sw.IsChecked == true ? "1" : null);
            };
            var row = TwoSides(TeamText("Allow my own plugins", "CardTitle"), sw); row.Margin = new Thickness(0, 12, 0, 0); own.Children.Add(row);
            var how = TeamButton("How to make a plugin", "Quiet", b => OpenLink("https://github.com/rhenoboy/quillion/tree/main/plugins", "Opened how to make a plugin.")); how.HorizontalAlignment = HorizontalAlignment.Left; how.Margin = new Thickness(0, 12, 0, 0); own.Children.Add(how);
        }

        void PlugGet(string id, string name, Button b)
        {
            b.IsEnabled = false; b.Content = "Adding...";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string why = null; PluginFile p = null;
                try { p = PluginStore.Read(PluginStore.Get(id), out why); if (p != null && (!p.Official || p.Id != id)) { p = null; why = "The download is not signed by the Quillion team, so it is not installed."; } }
                catch { why = "Could not download " + name + ". Check your internet."; }
                win.Dispatcher.BeginInvoke(new Action(() => { if (p != null) PlugPut(p, false); else { Log(why, "warn"); PlugDraw(); } }));
            });
        }

        void PlugPickFile()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Quillion plugin (*.qln)|*.qln", Title = "Install a Quillion plugin" };
            if (dlg.ShowDialog(win) != true) return;
            byte[] b; try { b = File.ReadAllBytes(dlg.FileName); } catch { Log("Could not read that file.", "warn"); return; }
            PlugOffer(b, Path.GetFileName(dlg.FileName));
        }

        /// .qln files open with Quillion (only as admin: machine-wide, so it also works for the person at the desk).
        void PlugFileType()
        {
            if (selfTest || Settings.Test || !isAdmin) return;
            try
            {
                string me = Assembly.GetExecutingAssembly().Location;
                using (var k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Classes\.qln")) k.SetValue("", "Quillion.Plugin");
                using (var k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Classes\Quillion.Plugin")) { k.SetValue("", "Quillion plugin"); using (var i = k.CreateSubKey("DefaultIcon")) i.SetValue("", "\"" + me + "\",0"); using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + me + "\" --plugin \"%1\""); }
            }
            catch { }
        }

        // ------------------------------------------------------------ test
        void PluginsTest(string dir, Action<string, bool> ok, Action<double> wait)
        {
            // a key pair only for this test, a plugin made of the test plugin in plugins/, signed with it
            string folder = Path.Combine(dir, "plugtest"); Directory.CreateDirectory(folder);
            Environment.SetEnvironmentVariable("QUILLION_PLUGINDIR", Path.Combine(folder, "installed"));
            string priv, pub; using (var rsa = new RSACng(3072)) { priv = rsa.ToXmlString(true); pub = rsa.ToXmlString(false); }
            PluginStore.TestKey = pub;
            string src = Environment.GetEnvironmentVariable("QUILLION_TESTPLUGIN");
            if (src == null || !File.Exists(src)) { ok("plugins: test plugin given (QUILLION_TESTPLUGIN)", false); return; }
            var raw = File.ReadAllBytes(src); var signed = PluginStore.Sign(raw, priv); string why;
            var p = PluginStore.Read(signed, out why); ok("plugins: a signed plugin is official", p != null && p.Official);
            var q = PluginStore.Read(raw, out why); ok("plugins: without signature it is not", q != null && !q.Official);
            var bad = (byte[])signed.Clone(); var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            using (var z = new ZipArchive(new MemoryStream(signed))) foreach (var e in z.Entries) using (var s = e.Open()) { var m = new MemoryStream(); s.CopyTo(m); files[e.FullName] = m.ToArray(); }
            files["plugin.dll"] = files["plugin.dll"].Concat(new byte[] { 0 }).ToArray(); var t2 = PluginStore.Read(PluginStore.Zip(files), out why);
            ok("plugins: a changed plugin loses its signature", t2 != null && !t2.Official);
            string other; using (var r2 = new RSACng(3072)) other = r2.ToXmlString(true);
            var o = PluginStore.Read(PluginStore.Sign(raw, other), out why); ok("plugins: another key is not ours", o != null && !o.Official);
            ok("plugins: rubbish is refused", PluginStore.Read(Encoding.UTF8.GetBytes("MZ not a zip at all, really not"), out why) == null && why != null);
            ok("plugins: unsigned is not installed without a yes", !PluginStore.Install(q, false, out why));

            // add it like a person: from the list
            File.WriteAllBytes(Path.Combine(folder, p.Id + ".qln"), signed);
            File.WriteAllText(Path.Combine(folder, "index.json"), "{\"plugins\":[{\"id\":\"" + p.Id + "\",\"name\":\"" + p.Name + "\",\"version\":\"" + p.Version + "\",\"group\":\"" + p.Group + "\",\"about\":\"" + p.About + "\"}]}");
            Environment.SetEnvironmentVariable("QUILLION_PLUGININDEX", Path.Combine(folder, "index.json"));
            bool realAdmin = isAdmin; isAdmin = true; // the list only offers Add as admin: test it like that, also from a shell without admin rights
            plugIndex = null; E<RadioButton>("NavPlugins").IsChecked = true; for (int i = 0; i < 50 && plugBusy; i++) wait(0.1); wait(0.2);
            var add = Below(E<ScrollViewer>("PagePlugins")).OfType<Button>().FirstOrDefault(b => AutomationProperties.GetName(b) == "Add " + p.Name);
            ok("plugins: the list shows it", add != null); Shot("plugins");
            {
                Func<string, bool> says = x => Below(win).OfType<TextBlock>().Any(t => new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text.Contains(x));
                bool adm = isAdmin; string st = Settings.Get("plugStart"), wa = Settings.Get("plugWant"); isAdmin = false; Settings.SetMem("plugStart", null);
                Settings.SetMem("plugWant", "1"); PlugDraw(); UpdateHealth(); ok("plugins: updated without admin rights, the page and Home say why parts are gone", says("Your parts are plugins now") && says("are plugins now. Restart as admin once")); Shot("plugins_waits");
                Settings.SetMem("plugWant", "0"); PlugDraw(); UpdateHealth(); ok("plugins: someone new does not see that", !says("Your parts are plugins now") && !says("are plugins now. Restart as admin once"));
                isAdmin = adm; Settings.SetMem("plugStart", st); Settings.SetMem("plugWant", wa); PlugDraw(); UpdateHealth();
                add = Below(E<ScrollViewer>("PagePlugins")).OfType<Button>().FirstOrDefault(b => AutomationProperties.GetName(b) == "Add " + p.Name);
            }
            if (add == null) { isAdmin = realAdmin; return; }
            bool admin = isAdmin; isAdmin = true; PlugDraw(); add = Below(E<ScrollViewer>("PagePlugins")).OfType<Button>().First(b => AutomationProperties.GetName(b) == "Add " + p.Name);
            add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); for (int i = 0; i < 50 && !plugs.ContainsKey(p.Id); i++) wait(0.1);
            ok("plugins: added from the list", plugs.ContainsKey(p.Id) && File.Exists(Path.Combine(PluginStore.Dir, p.Id + ".qln")));
            var page = p.Pages[0].Id; ok("plugins: its page is in its group", GroupOf(page)[0] == p.Group && Pages.Contains(page));
            E<RadioButton>("Nav" + page).IsChecked = true; wait(0.4); ok("plugins: its page opens and fills", E<StackPanel>("PlugBody" + page).Children.Count > 0 && curPage == page); Shot("plugin_page");
            List<string> refused; var inst = PluginStore.Installed(out refused); ok("plugins: it loads again after a restart", inst.Any(x => x.Id == p.Id && x.Official));
            var x0 = plugs[p.Id]; x0.Test(ok);
            E<RadioButton>("NavPlugins").IsChecked = true; wait(0.2);
            var rm = Below(E<ScrollViewer>("PagePlugins")).OfType<Button>().FirstOrDefault(b => AutomationProperties.GetName(b) == "Remove " + p.Name);
            ok("plugins: it can be removed", rm != null); if (rm != null) rm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ok("plugins: removed, page and file gone", !plugs.ContainsKey(p.Id) && !Pages.Contains(page) && E<RadioButton>("Nav" + page) == null && !File.Exists(Path.Combine(PluginStore.Dir, p.Id + ".qln")));
            // your own plugin: only after a yes, and only this exact file
            ok("plugins: own plugin allowed, it loads", PluginStore.Install(q, true, out why) && PluginStore.Installed(out refused).Any(x => x.Id == q.Id && !x.Official));
            File.WriteAllBytes(Path.Combine(PluginStore.Dir, q.Id + ".qln"), PluginStore.Zip(files));
            ok("plugins: a swapped own plugin is refused", !PluginStore.Installed(out refused).Any(x => x.Id == q.Id) && refused.Count == 1);
            PluginStore.Remove(q.Id); Settings.SetMem("plugGone." + p.Id, null); isAdmin = admin; plugIndex = null;

            // every plugin in the folder of the test plugin: added, each page opened and pictured, its own checks
            foreach (var f in Directory.GetFiles(Path.GetDirectoryName(src), "*.qln").OrderBy(x => x))
            {
                var one = PluginStore.Read(PluginStore.Sign(File.ReadAllBytes(f), priv), out why);
                if (one == null) { ok("plugins: " + Path.GetFileName(f) + " reads (" + why + ")", false); continue; }
                bool put = PlugPut(one, false); ok("plugins: " + one.Name + " is added", put && plugs.ContainsKey(one.Id)); if (!plugs.ContainsKey(one.Id)) continue;
                foreach (var pg in one.Pages)
                {
                    E<RadioButton>("Nav" + pg.Id).IsChecked = true; wait(0.5);
                    ok("plugins: " + one.Name + " page " + pg.Id + " opens", curPage == pg.Id && E<StackPanel>("PlugBody" + pg.Id).Children.Count > 0 && GroupOf(pg.Id)[0] == one.Group);
                    Shot("plugin_" + pg.Id);
                }
                var x1 = plugs[one.Id]; try { x1.Test(ok); } catch (Exception ex) { ok("plugins: " + one.Name + " test: " + ex.Message, false); }
            }
            // with every plugin the Gaming tabs are wider than the window: the row scrolls, and the open tab is in view
            {
                var gaming = GroupOf("Game").Skip(1).Where(Pages.Contains).ToList();
                if (gaming.Count > 8)
                {
                    E<RadioButton>("NavGame").IsChecked = true; wait(0.5); Shot("tabs_start");
                    var sv = E<ScrollViewer>("TabScroll");
                    ok("tabs: many tabs scroll, with arrows", sv.ScrollableWidth > 1 && E<Button>("TabRight").Visibility == Visibility.Visible && E<Button>("TabLeft").IsEnabled == false);
                    string last = gaming[gaming.Count - 1]; E<RadioButton>("Nav" + last).IsChecked = true; wait(0.6);
                    RadioButton tb; bool seen = tabButtons.TryGetValue(last, out tb) && tb.TranslatePoint(new Point(tb.ActualWidth, 0), sv).X <= sv.ViewportWidth + 1 && tb.TranslatePoint(new Point(0, 0), sv).X >= -1;
                    ok("tabs: the last tab opens and is in view", curPage == last && seen); Shot("tabs_many");
                    E<Button>("TabLeft").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); wait(0.3);
                    ok("tabs: the left arrow scrolls back", sv.HorizontalOffset < sv.ScrollableWidth - 1);
                }
            }
            foreach (var id in plugs.Keys.ToList()) PlugRemove(id);
            foreach (var id in plugFiles.Keys.ToList()) Settings.SetMem("plugGone." + id, null);
            isAdmin = realAdmin;

            // QUILLION_ONLINE=1: the real list and the real signed files from our website, like a person adds them
            if (Environment.GetEnvironmentVariable("QUILLION_ONLINE") == "1")
            {
                Environment.SetEnvironmentVariable("QUILLION_PLUGININDEX", null); PluginStore.TestKey = null;
                var online = PluginStore.Index(out why); ok("online: the list of plugins (" + online.Count + ")", why == null && online.Count >= 8);
                E<RadioButton>("NavPlugins").IsChecked = true; for (int i = 0; i < 60 && plugBusy; i++) wait(0.1); bool adm0 = isAdmin; isAdmin = true; plugIndex = online; PlugDraw(); Log("Ready.", "ok"); wait(0.4); E<ScrollViewer>("PagePlugins").ScrollToTop(); Shot("plugins_fresh"); isAdmin = adm0;
                foreach (var d in online)
                {
                    string id = J.Str(d, "id"); PluginFile one = null; try { one = PluginStore.Read(PluginStore.Get(id), out why); } catch (Exception ex) { why = ex.Message; }
                    ok("online: " + id + " is signed by the team", one != null && one.Official && one.Id == id);
                    if (one == null || !one.Official) continue;
                    PlugPut(one, false);
                    foreach (var pg in one.Pages) { E<RadioButton>("Nav" + pg.Id).IsChecked = true; wait(0.4); ok("online: " + one.Name + " opens", curPage == pg.Id && E<StackPanel>("PlugBody" + pg.Id).Children.Count > 0); }
                }
                E<RadioButton>("NavPlugins").IsChecked = true; plugIndex = null; wait(1.5); Log("Ready.", "ok"); wait(0.2); Shot("plugins_online");
                foreach (var id in plugs.Keys.ToList()) PlugRemove(id);
                foreach (var id in plugFiles.Keys.ToList()) Settings.SetMem("plugGone." + id, null);
            }
        }
    }
}
