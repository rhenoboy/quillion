// Quillion - "Playing Quillion" on your Discord profile (Discord calls it Rich Presence).
// Off until you turn it on. Quillion talks to the Discord app on this same PC, through the door Discord made for this
// (a named pipe). It needs no login and no internet. Discord answers with your public profile; Quillion only uses the
// user id of it, and only when you click Check my tag (ServerTag.cs).
// What others see: the name Quillion, its logo, two lines you can write yourself, how long it is open, and a button to the website.
using System;
using System.IO;
using System.IO.Pipes;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Pulse
{
    static class Presence
    {
        const string AppId = "1580275119291506730"; // the public number of the Quillion app on Discord
        static readonly object gate = new object();
        static Thread thread;
        static volatile bool on;
        static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static readonly long since = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        const string Normal = "Free Windows optimizer for gaming";
        static volatile string lines = Normal + "\n"; // the first and the second line under Playing Quillion
        /// Your own words. Empty = the normal text, or no second line. Discord wants 2 to 128 letters.
        public static void Words(string one, string two) { one = Line(one); two = Line(two); lines = (one.Length < 2 ? Normal : one) + "\n" + (two.Length < 2 ? "" : two); if (outside) Tell(on); else if (on) wake.Set(); }
        static string Line(string t) { t = Regex.Replace(t ?? "", @"[\s\p{Cc}\u202A-\u202E\u2066-\u2069]+", " ").Trim(); return t.Length <= 100 ? t : t.Substring(0, char.IsHighSurrogate(t[99]) ? 99 : 100); }
        // only for testing against a pretend Discord on this same PC
        static string Door(int n) { string t = Environment.GetEnvironmentVariable("QUILLION_DISCORDPIPE"); return (t != null && Regex.IsMatch(t, "^[a-z-]{3,30}$") ? t : "discord-ipc-") + n; }

        /// For the page: "" = off, "shown" = Discord accepted it, otherwise what is wrong.
        public static volatile string State = "";

        public static void Set(bool want)
        {
            if (DeskUser.IsOther && !Helper) { Outside(want); return; }
            lock (gate)
            {
                on = want;
                if (!want) State = "";
                if (want && thread == null) { thread = new Thread(Loop, 256 * 1024) { IsBackground = true, Name = "Discord presence" }; thread.Start(); }
            }
            wake.Set();
        }

        static void Loop()
        {
            while (true)
            {
                lock (gate) if (!on) { thread = null; return; }
                State = "waiting";
                for (int n = 0; n < 10 && on; n++) // Discord uses 0, a second Discord uses 1, and so on
                    try
                    {
                        using (var p = new NamedPipeClientStream(".", Door(n), PipeDirection.InOut, PipeOptions.Asynchronous))
                        {
                            p.Connect(150);
                            Talk(p);
                        }
                        break;
                    }
                    catch (TimeoutException) { }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { State = "denied"; break; }
                    catch (ObjectDisposedException) { }
                if (on) wake.WaitOne(20000); // Discord is closed, or it restarted: look again later
            }
        }

        static void Talk(Stream p)
        {
            Send(p, 0, "{\"v\":1,\"client_id\":\"" + AppId + "\"}");
            int op; string t = Read(p, out op);
            if (op != 1 || t.IndexOf("\"READY\"", StringComparison.Ordinal) < 0) { State = "refused"; return; }
            var who = Regex.Match(t, "\"user\"\\s*:\\s*\\{\\s*\"id\"\\s*:\\s*\"(\\d{15,22})\""); if (who.Success) UserId = who.Groups[1].Value;
            string shown = lines; Send(p, 1, Activity(shown));
            t = Read(p, out op);
            State = op == 1 && t.IndexOf("\"ERROR\"", StringComparison.Ordinal) < 0 ? "shown" : "refused";
            if (State == "refused") return;
            // stay connected: Discord takes it away by itself when this line closes
            var answer = new byte[8]; var reading = p.BeginRead(answer, 0, 8, null, null);
            while (on)
            {
                int w = WaitHandle.WaitAny(new WaitHandle[] { wake, reading.AsyncWaitHandle }, 30000);
                if (w != 1) { string now = lines; if (on && now != shown) { shown = now; Send(p, 1, Activity(now)); } continue; } // you changed the words
                int got = p.EndRead(reading);
                if (got < 8) return; // Discord was closed
                int kind = BitConverter.ToInt32(answer, 0), len = BitConverter.ToInt32(answer, 4);
                string body = Body(p, len);
                if (kind == 2) return;
                if (kind == 3) Send(p, 4, body);
                answer = new byte[8]; reading = p.BeginRead(answer, 0, 8, null, null);
            }
            try { Send(p, 1, Activity(null)); } catch { }
        }

        /// The public user id of who is signed in to Discord on this PC, or null. Nothing is shown on your profile.
        public static string WhoIsThis()
        {
            for (int n = 0; n < 10; n++)
                try
                {
                    using (var p = new NamedPipeClientStream(".", Door(n), PipeDirection.InOut, PipeOptions.Asynchronous))
                    {
                        p.Connect(200); Send(p, 0, "{\"v\":1,\"client_id\":\"" + AppId + "\"}");
                        int op; var d = new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(Read(p, out op)) as System.Collections.Generic.Dictionary<string, object>;
                        string id = J.Str(J.Obj(J.Obj(d, "data"), "user"), "id"); if (op == 1 && id != "") return id;
                    }
                }
                catch (Exception) { } // closed, busy or another account: try the next door
            return null;
        }

        // ------------------------------------------------------------ Quillion runs as another (administrator) account
        // Windows keeps the Discord of the person at the desk apart from it. So a small copy of Quillion runs as that person,
        // with their normal rights, and talks to Discord: "--presence <pid>". It stops by itself when Quillion closes.
        public static bool Helper; static bool outside; static int helperPid; public static string UserId;
        static string Folder { get { return Environment.GetEnvironmentVariable("QUILLION_PRESENCEDIR") ?? Path.Combine(DeskUser.Local, "Quillion"); } }
        static string Box { get { return Path.Combine(Folder, "presence.txt"); } }
        static string Said { get { return Path.Combine(Folder, "presence-state.txt"); } }
        static void Tell(bool want) { try { File.WriteAllText(Box, want ? "on\n" + lines : "off", Encoding.UTF8); } catch { } }
        static void Outside(bool want)
        {
            outside = true; on = want; Tell(want); if (!want) { State = ""; return; }
            bool alive = false; if (helperPid != 0) try { using (var p = Process.GetProcessById(helperPid)) alive = !p.HasExited; } catch { }
            if (alive) return;
            try
            {
                try { File.Delete(Said); } catch { }
                string me = System.Reflection.Assembly.GetExecutingAssembly().Location; int self; using (var p = Process.GetCurrentProcess()) self = p.Id; int err;
                helperPid = DeskRun.StartPid(me, "--presence " + self, Path.GetDirectoryName(me), out err);
                State = helperPid == 0 ? "denied" : "waiting";
            }
            catch { State = "denied"; }
        }
        /// What the helper found, read by the page and by Check my tag.
        public static void Look() { if (!outside) return; try { var l = File.ReadAllLines(Said); if (l.Length > 0 && on) State = l[0]; if (l.Length > 1 && l[1] != "") UserId = l[1]; } catch { } }

        /// The helper itself: runs as the person at the desk, until Quillion closes or switches it off.
        public static int RunHelper(int parent)
        {
            Helper = true; string last = null; bool started = false;
            while (true)
            {
                try { using (var p = Process.GetProcessById(parent)) if (p.HasExited) break; } catch (ArgumentException) { break; }
                string box; try { box = File.ReadAllText(Box, Encoding.UTF8); } catch { box = "off"; }
                if (!box.StartsWith("on\n", StringComparison.Ordinal)) break;
                if (box != last) { last = box; var w = box.Substring(3).Split('\n'); Words(w[0], w.Length > 1 ? w[1] : ""); if (!started) { started = true; Set(true); } }
                try { File.WriteAllText(Said, State + "\n" + (UserId ?? ""), Encoding.UTF8); } catch { }
                Thread.Sleep(1500);
            }
            Set(false); Thread.Sleep(900); try { File.WriteAllText(Said, "\n" + (UserId ?? ""), Encoding.UTF8); } catch { }
            return 0;
        }

        static string Activity(string words)
        {
            var js = new System.Web.Script.Serialization.JavaScriptSerializer(); var two = (words ?? "\n").Split('\n');
            string what = words == null ? "null" : "{\"name\":\"Quillion\",\"type\":0,\"details\":" + js.Serialize(two[0]) + (two[1] == "" ? "" : ",\"state\":" + js.Serialize(two[1])) + ",\"timestamps\":{\"start\":" + since + "}," +
                "\"assets\":{\"large_image\":\"https://quillion-optimizer.pages.dev/img/icon.png\",\"large_text\":\"Quillion\"}," +
                "\"buttons\":[{\"label\":\"Get Quillion\",\"url\":\"https://quillion-optimizer.pages.dev\"},{\"label\":\"Join the Discord\",\"url\":\"https://discord.gg/sq8KaxEPZu\"}]}";
            int pid; using (var me = Process.GetCurrentProcess()) pid = me.Id;
            return "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + pid + ",\"activity\":" + what + "},\"nonce\":\"" + Guid.NewGuid() + "\"}";
        }

        // every message: 4 bytes kind, 4 bytes length, then the text
        static void Send(Stream p, int op, string json)
        {
            var t = Encoding.UTF8.GetBytes(json); var b = new byte[8 + t.Length];
            BitConverter.GetBytes(op).CopyTo(b, 0); BitConverter.GetBytes(t.Length).CopyTo(b, 4); t.CopyTo(b, 8);
            p.Write(b, 0, b.Length); p.Flush();
        }
        static string Read(Stream p, out int op)
        {
            var h = Bytes(p, 8);
            op = BitConverter.ToInt32(h, 0);
            return Body(p, BitConverter.ToInt32(h, 4));
        }
        static string Body(Stream p, int len)
        {
            if (len < 0 || len > 1 << 20) throw new IOException("odd answer");
            return Encoding.UTF8.GetString(Bytes(p, len));
        }
        static byte[] Bytes(Stream p, int n)
        {
            var b = new byte[n]; int at = 0;
            while (at < n)
            {
                // never wait forever when Discord hangs
                var r = p.BeginRead(b, at, n - at, null, null);
                if (!r.AsyncWaitHandle.WaitOne(8000)) throw new IOException("no answer");
                int got = p.EndRead(r);
                if (got <= 0) throw new IOException("closed");
                at += got;
            }
            return b;
        }

        /// --presencetest <file> <seconds>: shows it for a moment and writes what Discord said.
        public static int Test(string file, int seconds)
        {
            Words("Grinding \"ranked\" 🎮", null); Set(true);
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < seconds) { Thread.Sleep(100); if (sw.Elapsed.TotalSeconds > seconds / 2.0) Words("x", "Looking for\r\na squad"); }
            string s = State;
            Set(false);
            Thread.Sleep(800);
            File.WriteAllText(file, "state=" + s + " after=" + (State == "" ? "off" : State) + " thread=" + (thread == null ? "gone" : "still there"));
            return s == "shown" ? 0 : 1;
        }
    }

    public partial class PulseApp
    {
        void WirePresence()
        {
            var t = E<ToggleButton>("PresenceToggle");
            t.IsChecked = Settings.Get("presence") == "1"; Presence.Words(Settings.Get("presence1"), Settings.Get("presence2"));
            t.Click += (s, e) => PresenceSwitch(t.IsChecked == true);
            if (!selfTest && t.IsChecked == true) Presence.Set(true);
        }

        /// The same switch is on the Discord page and on your Profile page.
        void PresenceSwitch(bool on)
        {
            Settings.Set("presence", on ? "1" : null);
            if (!selfTest) Presence.Set(on);
            E<ToggleButton>("PresenceToggle").IsChecked = on;
            Log(on ? "Your Discord profile shows that Quillion is open." : "Your Discord profile does not show Quillion any more.", "ok");
            PresenceUi();
        }

        /// A card on the Profile page, with what Discord says about it.
        void PresenceCard(Panel to)
        {
            var box = PfSection(to, null); var words = new StackPanel();
            words.Children.Add(TeamLine("Show Quillion on your Discord profile", true));
            words.Children.Add(TeamText("Next to your game and your music, as Playing Quillion. Off unless you want it.", "Small", 2));
            var state = TeamText("", "Small", 4); Themed(state, TextBlock.ForegroundProperty, "Muted"); words.Children.Add(state);
            var sw = new ToggleButton { Style = (Style)win.FindResource("Switch"), IsChecked = Settings.Get("presence") == "1" };
            System.Windows.Automation.AutomationProperties.SetName(sw, "Show Quillion on your Discord profile");
            Action say = () => { PresenceUi(); state.Text = E<TextBlock>("PresenceState").Text; };
            var look = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; int left = 0;
            look.Tick += (s, e) => { say(); if (--left <= 0 || !sw.IsVisible) look.Stop(); }; // Discord needs a moment to answer
            sw.Click += (s, e) => { PresenceSwitch(sw.IsChecked == true); say(); left = 25; look.Start(); };
            say(); box.Children.Add(TwoSides(words, sw));
            // your own words, only there while it is on
            var own = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Visibility = sw.IsChecked == true ? Visibility.Visible : Visibility.Collapsed };
            var send = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; // when you stop typing: Discord takes only a few changes in a row
            send.Tick += (s, e) => { send.Stop(); if (!selfTest) Settings.Save(); Presence.Words(Settings.Get("presence1"), Settings.Get("presence2")); };
            foreach (var f in new[] { new[] { "presence1", "First line", "Free Windows optimizer for gaming" }, new[] { "presence2", "Second line", "Looking for a squad" } })
            {
                string key = f[0]; own.Children.Add(TeamText(f[1], "Small", 6));
                var t = new TextBox { Style = (Style)win.FindResource("Input"), MaxLength = 100, Margin = new Thickness(0, 4, 0, 0), Text = Settings.Get(key) ?? "" }; System.Windows.Automation.AutomationProperties.SetName(t, "Discord: " + f[1].ToLowerInvariant());
                var hint = TeamText(f[2], "Small"); hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Center; hint.Margin = new Thickness(12, 4, 0, 0); Themed(hint, TextBlock.ForegroundProperty, "Muted"); hint.Visibility = t.Text == "" ? Visibility.Visible : Visibility.Hidden;
                t.TextChanged += (s, e) => { hint.Visibility = t.Text == "" ? Visibility.Visible : Visibility.Hidden; Settings.SetMem(key, t.Text.Trim() == "" ? null : t.Text.Replace("\r", " ").Replace("\n", " ")); send.Stop(); send.Start(); };
                var g = new Grid(); g.Children.Add(t); g.Children.Add(hint); own.Children.Add(g);
            }
            own.Children.Add(TeamText("Everyone who can see your Discord profile can read this. Empty is the normal text.", "Small", 6));
            sw.Click += (s, e) => own.Visibility = sw.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            box.Children.Add(own);
        }

        void PresenceUi()
        {
            Presence.Look();
            string s = Presence.State;
            E<TextBlock>("PresenceState").Text = Settings.Get("presence") != "1" ? "Off. Nobody sees that you use Quillion."
                : s == "shown" ? "On. Your profile says Playing Quillion."
                : s == "denied" ? "Discord runs as another Windows account, so Quillion can't reach it."
                : "Waiting for Discord. Check in Discord: Settings, Activity Privacy, Share my activity.";
        }
    }
}
