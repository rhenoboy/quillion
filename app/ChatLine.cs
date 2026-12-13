// Quillion - the line to the chat server (chat/src/index.js). Nothing here runs until you sign in to the chat.
// One encrypted connection stays open while Quillion runs, so messages arrive at once. It comes back by itself after
// a lost connection. The sign-in is kept encrypted by Windows for your own account, like the team panel does.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace Pulse
{
    class ChatLine
    {
        static string Server(bool live)
        {
            // only for testing against a server on this same PC
            string t = Environment.GetEnvironmentVariable("QUILLION_CHAT");
            string host = t != null && Regex.IsMatch(t, @"^127\.0\.0\.1:\d+$") ? "://" + t : "s://quillion-chat.quillion.workers.dev";
            return (live ? "ws" : "http") + host;
        }

        /// Swaps the code from the bot for a sign-in. Gives null and fills in why when it did not work.
        public static string SignIn(string code, out string why)
        {
            var js = new JavaScriptSerializer(); why = null; string text;
            try
            {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2
                var rq = (HttpWebRequest)WebRequest.Create(Server(false) + "/login");
                rq.Method = "POST"; rq.ContentType = "application/json"; rq.UserAgent = "Quillion"; rq.Timeout = 20000; rq.AllowAutoRedirect = false;
                var data = Encoding.UTF8.GetBytes(js.Serialize(J.New("code", code)));
                using (var s = rq.GetRequestStream()) s.Write(data, 0, data.Length);
                using (var rs = rq.GetResponse()) using (var r = new StreamReader(rs.GetResponseStream(), Encoding.UTF8)) text = r.ReadToEnd();
            }
            catch (WebException ex)
            {
                if (ex.Response == null) { why = "No connection. Check your internet and try again."; return null; }
                using (ex.Response) using (var r = new StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8)) text = r.ReadToEnd();
            }
            Dictionary<string, object> d = null;
            try { d = js.DeserializeObject(text) as Dictionary<string, object>; } catch { }
            string pass = J.Str(d, "session");
            if (pass != "") return pass;
            why = J.Str(d, "error") == "" ? "That did not work. Try it again." : J.Str(d, "error");
            return null;
        }

        readonly string pass;
        readonly Dispatcher ui;
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        readonly Dictionary<int, Action<Dictionary<string, object>>> waiting = new Dictionary<int, Action<Dictionary<string, object>>>(); // only used on the window's thread
        ClientWebSocket ws;
        SemaphoreSlim one = new SemaphoreSlim(1); // a socket may only send one thing at a time
        int nr;
        public bool Open { get; private set; }
        /// All of these are called on the window's thread.
        public Action<bool> Changed;                       // connected or not
        public Action<Dictionary<string, object>> Event;   // something happened
        public Action SignedOut;                           // the sign-in is not valid any more

        public ChatLine(string pass, Dispatcher ui) { this.pass = pass; this.ui = ui; }
        public void Start() { Task.Run(new Func<Task>(Run)); }
        public void Stop() { stop.Cancel(); Open = false; waiting.Clear(); }

        async Task Run()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            int wait = 1;
            while (!stop.IsCancellationRequested)
            {
                bool refused = false;
                using (var s = new ClientWebSocket())
                {
                    try
                    {
                        s.Options.SetRequestHeader("Authorization", "Bearer " + pass);
                        s.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);
                        using (var slow = CancellationTokenSource.CreateLinkedTokenSource(stop.Token)) { slow.CancelAfter(15000); await s.ConnectAsync(new Uri(Server(true) + "/live"), slow.Token).ConfigureAwait(false); }
                        ws = s; wait = 1;
                        Tell(() => { Open = true; if (Changed != null) Changed(true); });
                        await Listen(s).ConfigureAwait(false);
                        refused = (int?)s.CloseStatus == 4001;
                    }
                    catch (WebSocketException ex) { refused = IsRefused(ex); }
                    catch (Exception) { }
                    ws = null;
                }
                if (stop.IsCancellationRequested) return;
                Tell(() =>
                {
                    bool was = Open; Open = false;
                    var lost = new List<Action<Dictionary<string, object>>>(waiting.Values); waiting.Clear();
                    foreach (var a in lost) a(J.New("error", "The connection was lost. Try it again.", "lost", true));
                    if (was && Changed != null) Changed(false);
                });
                if (refused) { Tell(() => { if (SignedOut != null) SignedOut(); }); return; }
                try { await Task.Delay(TimeSpan.FromSeconds(wait), stop.Token).ConfigureAwait(false); } catch { return; }
                wait = Math.Min(60, wait * 2);
            }
        }

        /// The server said 401: the sign-in has ended.
        static bool IsRefused(Exception ex)
        {
            for (Exception e = ex; e != null; e = e.InnerException)
            {
                var w = e as WebException; var r = w != null ? w.Response as HttpWebResponse : null;
                if (r != null && r.StatusCode == HttpStatusCode.Unauthorized) return true;
            }
            return false;
        }

        async Task Listen(ClientWebSocket s)
        {
            var b = new byte[8192]; var js = new JavaScriptSerializer { MaxJsonLength = 4000000 };
            using (var all = new MemoryStream())
                while (s.State == WebSocketState.Open)
                {
                    var r = await s.ReceiveAsync(new ArraySegment<byte>(b), stop.Token).ConfigureAwait(false);
                    if (r.MessageType == WebSocketMessageType.Close) return;
                    all.Write(b, 0, r.Count);
                    if (all.Length > 4000000) return;
                    if (!r.EndOfMessage) continue;
                    string t = Encoding.UTF8.GetString(all.GetBuffer(), 0, (int)all.Length);
                    all.SetLength(0); if (all.Capacity > 200000) all.Capacity = 0; // a big answer does not stay in memory
                    Dictionary<string, object> d;
                    try { d = js.DeserializeObject(t) as Dictionary<string, object>; } catch { continue; }
                    if (d != null) Tell(() => Got(d));
                }
        }

        void Tell(Action a) { ui.BeginInvoke(new Action(() => { if (!stop.IsCancellationRequested) a(); })); }
        void Got(Dictionary<string, object> d)
        {
            int re = (int)J.Num(d, "re"); Action<Dictionary<string, object>> a;
            if (re > 0) { if (waiting.TryGetValue(re, out a)) { waiting.Remove(re); a(d); } return; }
            if (J.Str(d, "ev") == "out") { if (SignedOut != null) SignedOut(); return; }
            if (Event != null) Event(d);
        }

        /// Asks the server something. done can be null. Call it on the window's thread.
        public void Ask(string op, Dictionary<string, object> v, Action<Dictionary<string, object>> done)
        {
            var s = ws;
            if (!Open || s == null) { if (done != null) done(J.New("error", "There is no connection right now.", "lost", true)); return; }
            int n = ++nr; var q = v ?? new Dictionary<string, object>(); q["op"] = op; q["n"] = n;
            waiting[n] = done ?? (d => { });
            string t = new JavaScriptSerializer { MaxJsonLength = 800000 }.Serialize(q);
            Task.Run(async () =>
            {
                try
                {
                    await one.WaitAsync(stop.Token).ConfigureAwait(false);
                    try { await s.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(t)), WebSocketMessageType.Text, true, stop.Token).ConfigureAwait(false); }
                    finally { one.Release(); }
                }
                catch { try { s.Abort(); } catch { } } // the loop connects again
            });
        }
    }
}
