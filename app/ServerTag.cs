// Quillion - dressing up your profile is for people who wear our server tag (QLN) in Discord.
// The Discord app on this PC says who is signed in (only the public user id is used), and our bot looks at that public
// profile to see the tag. Nothing happens before you click Check my tag. After that it is checked again now and then.
// What you picked is always kept: without the tag it only rests.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Pulse
{
    static class ServerTag
    {
        const double Days = 14; // without internet or Discord the last answer stays good this long

        /// Quillion runs as another account: a copy of Quillion asks Discord as the person at the desk (see Presence).
        static string HelperId()
        {
            Presence.Look(); if (Presence.UserId != null || !DeskUser.IsOther) return Presence.UserId;
            try
            {
                string me = System.Reflection.Assembly.GetExecutingAssembly().Location, file = Path.Combine(DeskUser.Local, "Quillion", "discord-id.txt"); try { File.Delete(file); } catch { }
                int err; DeskRun.Start(me, "--whoami \"" + file + "\"", Path.GetDirectoryName(me), 0.25, out err);
                string id = File.Exists(file) ? File.ReadAllText(file).Trim() : ""; try { File.Delete(file); } catch { }
                return Regex.IsMatch(id, @"^\d{15,22}$") ? id : null;
            }
            catch { return null; }
        }
        public static bool On
        {
            get
            {
                double at; if (Settings.Get("tagOk") != "1" || !double.TryParse(Settings.Get("tagAt"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out at)) return false;
                double old = J.NowMs - at; return old > -86400000 && old < Days * 86400000;
            }
        }

        /// Asks Discord and our bot. "" = no answer, so nothing changes; "why" says what to do.
        public static string Ask(string savedId, out string id, out string why)
        {
            id = Environment.GetEnvironmentVariable("QUILLION_DISCORDID") ?? (savedId != null && Regex.IsMatch(savedId, @"^\d{15,22}$") ? savedId : null) ?? Presence.WhoIsThis() ?? HelperId(); why = "";
            if (id == null || !Regex.IsMatch(id, @"^\d{15,22}$")) { id = null; why = "Open the Discord app on this PC first, then try it again. Discord in your browser does not work for this."; return ""; }
            try
            {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2
                var rq = (HttpWebRequest)WebRequest.Create(TeamApi.Site + "/tag");
                rq.Method = "POST"; rq.ContentType = "application/json"; rq.UserAgent = "Quillion"; rq.Timeout = 15000; rq.AllowAutoRedirect = false;
                var data = Encoding.UTF8.GetBytes("{\"u\":\"" + id + "\"}"); using (var s = rq.GetRequestStream()) s.Write(data, 0, data.Length);
                using (var rs = rq.GetResponse()) using (var r = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                {
                    var d = new JavaScriptSerializer().DeserializeObject(r.ReadToEnd()) as Dictionary<string, object>;
                    if (d == null || !d.ContainsKey("tag")) { why = "The bot gave a strange answer. Try it again later."; return ""; }
                    return J.Yes(d, "tag") ? "yes" : "no";
                }
            }
            catch (WebException ex)
            {
                var rs = ex.Response as HttpWebResponse; why = rs == null ? "No connection. Check your internet and try again." : (int)rs.StatusCode == 429 ? "That was a bit too often. Try it again in a minute." : "Discord does not answer right now. Try it again later.";
                if (rs != null) rs.Close(); return "";
            }
            catch (Exception) { why = "That did not work. Try it again later."; return ""; }
        }
    }

    public partial class PulseApp
    {
        DispatcherTimer tagTimer; bool tagBusy; TextBlock tagSay; DateTime tagLast = DateTime.MinValue;

        /// Nobody has to click Check my tag: Quillion looks a little after the start and every half hour,
        /// and again when you open your profile (TagSoon).
        void StartServerTag()
        {
            if (selfTest || tagTimer != null) return;
            tagTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(25) };
            tagTimer.Tick += (s, e) => { tagTimer.Interval = TimeSpan.FromMinutes(30); TagCheck(false); };
            tagTimer.Start();
        }
        void TagSoon() { if (!selfTest && (DateTime.Now - tagLast).TotalMinutes > 5) TagCheck(false); }

        void TagCheck(bool asked)
        {
            if (tagBusy) return; tagBusy = true; tagLast = DateTime.Now;
            if (asked && tagSay != null) { Themed(tagSay, TextBlock.ForegroundProperty, "Muted"); tagSay.Text = "Checking..."; }
            string saved = Settings.Get("tagId"); bool was = ServerTag.On;
            var t = new Thread(() =>
            {
                string id, why, r = ServerTag.Ask(asked ? null : saved, out id, out why);
                win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    tagBusy = false;
                    if (r != "")
                    {
                        Settings.SetMem("tagId", id); Settings.SetMem("tagOk", r == "yes" ? "1" : null); Settings.SetMem("tagAt", r == "yes" ? J.NowMs.ToString("0", Inv) : null); Settings.Save();
                    }
                    if (r == "no") why = "You don't wear the QLN tag yet. Did you just put it on? Wait a minute, then check again.";
                    if (ServerTag.On != was)
                    {
                        Log(ServerTag.On ? "You wear the QLN tag. Dressing up your profile is open." : "You don't wear the QLN tag any more. Your look is saved and rests until you wear it again.", ServerTag.On ? "ok" : "info");
                        PfDraw(); PfSide(); if (pfCard != null) { var page = E<ScrollViewer>("PageProfile"); double y = page.VerticalOffset; PfEditors(); page.UpdateLayout(); page.ScrollToVerticalOffset(y); }
                        ChatSync();
                    }
                    else if (asked && tagSay != null) { tagSay.Text = why; tagSay.Foreground = Brush("#F5A524"); }
                }));
            }) { IsBackground = true, Name = "Server tag" };
            t.Start();
        }

        /// On top of Dress it up: what to do, for who does not wear the tag.
        void TagNote(StackPanel to)
        {
            tagSay = null;
            if (ServerTag.On) { to.Children.Add(TeamText("You wear the QLN tag, so everything is open. Start with a whole look, or pick every part yourself.", "Small", 2)); return; }
            to.Children.Add(TeamText("For people who wear our server tag in Discord. Your picture, text, colour and banner are free for everyone.", "Small", 2));
            int n = 1; foreach (var x in new[] { "Join our Discord server", "In Discord, open User Settings, Profiles, Server Tag and choose QLN", "Quillion sees it by itself in a moment. In a hurry? Click Check my tag" }) to.Children.Add(TeamText(n++ + ".  " + x, "Small", n == 2 ? 12 : 4));
            var row = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
            row.Children.Add(TeamButton("Check my tag", "Primary", b => TagCheck(true)));
            var join = TeamButton("Join our Discord", "Ghost", b => OpenLink(SupportInvite, "Opened the Quillion Discord invite.")); join.Margin = new Thickness(10, 0, 0, 0); row.Children.Add(join); to.Children.Add(row);
            tagSay = TeamText(PfStyle.Saved.ToString().Trim('.') != "" ? "Your look is saved. It comes back when you wear the tag." : "", "Small", 8); to.Children.Add(tagSay);
            to.Children.Add(TeamText("Quillion asks the Discord app on this PC who you are, and our bot if you wear the tag. It looks by itself every half hour. Only your public Discord number is sent.", "Small", 8));
        }

        /// Someone clicks a locked part: show what to do instead of doing nothing.
        bool TagLocked()
        {
            if (ServerTag.On) return false;
            if (tagSay != null) { tagSay.Text = "Wear the QLN tag to use this, then click Check my tag."; tagSay.Foreground = Brush("#F5A524"); tagSay.BringIntoView(new Rect(0, -190, 10, 230)); }
            return true;
        }
    }
}
