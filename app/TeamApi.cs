// Quillion - the connection of the team panel (Team.cs) with the Discord bot.
// Kept apart, so the JSON and encryption parts of Windows are only loaded when the team uses them.
// There is no password or key in this code: the pass comes from a code that only the bot gives out, and the bot
// checks with Discord on every single request if you are still on the team.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Pulse
{
    static class TeamApi
    {
        static string Url { get { return Site + "/panel/api"; } }
        public static string Site
        {
            get
            {
                // only for testing against a pretend bot on this same PC
                string t = Environment.GetEnvironmentVariable("QUILLION_PANEL");
                return (t != null && Regex.IsMatch(t, @"^http://127\.0\.0\.1:\d+$") ? t : "https://quillion-bot.quillion.workers.dev");
            }
        }

        /// Sends one request and gives the answer back. "error" is filled in when it did not work.
        public static Dictionary<string, object> Call(Dictionary<string, object> body, string pass)
        {
            var js = new JavaScriptSerializer { MaxJsonLength = 8000000 };
            string text;
            try
            {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2
                var rq = (HttpWebRequest)WebRequest.Create(Url);
                rq.Method = "POST"; rq.ContentType = "application/json"; rq.UserAgent = "Quillion"; rq.Timeout = 45000; rq.AllowAutoRedirect = false;
                if (pass != null) rq.Headers[HttpRequestHeader.Authorization] = "Bearer " + pass;
                var data = Encoding.UTF8.GetBytes(js.Serialize(body));
                using (var s = rq.GetRequestStream()) s.Write(data, 0, data.Length);
                using (var rs = rq.GetResponse()) text = Read(rs);
            }
            catch (WebException ex)
            {
                if (ex.Response == null) return Fail("No connection. Check your internet and try again.");
                using (ex.Response) text = Read(ex.Response);
            }
            try { return js.DeserializeObject(text) as Dictionary<string, object> ?? Fail("The bot gave a strange answer. Try it again."); }
            catch { return Fail("The bot gave a strange answer. Try it again."); }
        }
        static string Read(WebResponse r) { using (var s = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) return s.ReadToEnd(); }
        static Dictionary<string, object> Fail(string why) { return new Dictionary<string, object> { { "error", why } }; }

        // the pass is saved encrypted by Windows: only your own Windows account on this PC can read it
        static readonly byte[] Extra = Encoding.UTF8.GetBytes("Quillion team pass");
        public static string Lock(string pass) { return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(pass), Extra, DataProtectionScope.CurrentUser)); }
        public static string Unlock(string saved)
        {
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(saved), Extra, DataProtectionScope.CurrentUser)); }
            catch { return null; } // another Windows account, or damaged: sign in again
        }
    }

    /// Reads values out of an answer without ever failing on a missing or odd one.
    static class J
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static object Get(Dictionary<string, object> o, string k) { object v; return o != null && o.TryGetValue(k, out v) ? v : null; }
        public static string Str(Dictionary<string, object> o, string k) { return Convert.ToString(Get(o, k), Inv) ?? ""; }
        public static double Num(Dictionary<string, object> o, string k) { var v = Get(o, k); if (v == null) return 0; try { return Convert.ToDouble(v, Inv); } catch { return 0; } }
        public static bool Yes(Dictionary<string, object> o, string k) { var v = Get(o, k); return v is bool && (bool)v; }
        public static Dictionary<string, object> Obj(Dictionary<string, object> o, string k) { return Get(o, k) as Dictionary<string, object>; }
        public static List<Dictionary<string, object>> List(Dictionary<string, object> o, string k) { var a = Get(o, k) as object[]; return a == null ? new List<Dictionary<string, object>>() : a.OfType<Dictionary<string, object>>().ToList(); }
        public static List<string> Words(Dictionary<string, object> o, string k) { var a = Get(o, k) as object[]; return a == null ? new List<string>() : a.Where(x => x != null).Select(x => Convert.ToString(x, Inv)).ToList(); }
        public static Dictionary<string, object> New(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }

        public static double NowMs { get { return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; } }
        public static DateTime Date(double ms) { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Math.Max(0, Math.Min(ms, 4e12))).ToLocalTime(); }
        public static string Day(double ms) { return Date(ms).ToString("d MMM yyyy", Inv); }
        public static string Ago(double t) { double m = Math.Round((NowMs - t) / 60000); return m < 1 ? "just now" : m < 60 ? m + " min ago" : m < 1440 ? Math.Round(m / 60) + " h ago" : Math.Round(m / 1440) + " d ago"; }
        public static string Left(double t) { double m = Math.Max(0, Math.Round((t - NowMs) / 60000)); return m < 60 ? m + " min" : m < 2880 ? Math.Round(m / 60) + " h" : Math.Round(m / 1440) + " days"; }
        public static string Count(double n) { return n.ToString("N0", Inv); }
    }
}
