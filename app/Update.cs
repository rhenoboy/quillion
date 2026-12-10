// Quillion - update check: once a day (and on "Check now") it reads the newest release number from GitHub.
// Only a version number is read and nothing is sent. A newer version shows an "Update" button at the bottom
// right, and a popup asks once: download now, later (tomorrow) or skip this version. "Update now" lets the browser
// download the installer from GitHub - Quillion itself never downloads or runs an installer.
using System;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Pulse
{
    public partial class PulseApp
    {
        const string ReleasesApi = "https://api.github.com/repos/rhenoboy/quillion/releases/latest";
        string updateUrl;
        bool updateBusy, updateAsked;

        void WireUpdates()
        {
            var toggle = E<ToggleButton>("UpdateToggle");
            toggle.IsChecked = Settings.Get("updateCheck") != "0";
            toggle.Checked += (s, e) => { Settings.Set("updateCheck", "1"); CheckForUpdate(true); };
            toggle.Unchecked += (s, e) => { Settings.Set("updateCheck", "0"); E<TextBlock>("UpdateState").Text = "Update check is off."; };
            E<Button>("BtnUpdateCheck").Click += (s, e) => CheckForUpdate(true);
            E<Button>("UpdatePill").Click += (s, e) => { if (updateUrl != null) OpenLink(updateUrl, "Opened the download page of the new Quillion version."); };
            if (selfTest) return;
            // the first automatic check waits until Quillion has settled after starting
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            t.Tick += (s, e) => { t.Stop(); CheckForUpdate(false); };
            t.Start();
        }

        /// manual = the user asked (Check now / turned it on): ignores the once-a-day limit.
        void CheckForUpdate(bool manual)
        {
            if (updateBusy) return;
            if (!manual)
            {
                if (Settings.Get("updateCheck") == "0") return;
                long last;
                if (long.TryParse(Settings.Get("updateLast"), out last) && DateTime.UtcNow.Ticks - last < TimeSpan.FromHours(20).Ticks) { ShowSavedUpdate(); return; }
            }
            updateBusy = true;
            E<TextBlock>("UpdateState").Text = "Checking...";
            Task.Run(() =>
            {
                string tag = null, url = null, error = null;
                long downloads = -1;
                try
                {
                    try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2
                    using (var wc = new WebClient { Encoding = Encoding.UTF8 })
                    {
                        wc.Headers[HttpRequestHeader.UserAgent] = "Quillion/" + Version;
                        wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                        string json = wc.DownloadString(ReleasesApi);
                        var m = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"v?([0-9.]+)\"");
                        var u = Regex.Match(json, "\"html_url\"\\s*:\\s*\"(https://github\\.com/rhenoboy/quillion/releases/[^\"]+)\"");
                        if (m.Success) tag = m.Groups[1].Value;
                        if (u.Success) url = u.Groups[1].Value;
                        // how often Quillion was downloaded (every release, PC + Android) - shown on the Support page
                        try
                        {
                            wc.Headers[HttpRequestHeader.UserAgent] = "Quillion/" + Version;
                            string all = wc.DownloadString(ReleasesApi.Replace("/latest", "?per_page=100"));
                            long n = 0;
                            foreach (Match d in Regex.Matches(all, "\"download_count\"\\s*:\\s*(\\d+)")) n += long.Parse(d.Groups[1].Value);
                            downloads = n;
                        }
                        catch { }
                    }
                }
                catch (Exception ex) { error = ex.Message; }
                win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    updateBusy = false;
                    if (tag == null)
                    {
                        E<TextBlock>("UpdateState").Text = "Could not reach GitHub" + (manual ? " - check your internet." : ".");
                        if (manual && error != null) Log("Update check failed: " + error, "warn");
                        return;
                    }
                    if (downloads >= 0) Settings.Set("downloads", downloads.ToString());
                    Settings.Set("updateLast", DateTime.UtcNow.Ticks.ToString());
                    Settings.Set("updateTag", tag);
                    Settings.Set("updateUrl", url ?? "https://github.com/rhenoboy/quillion/releases/latest");
                    if (manual) { updateAsked = false; Settings.Set("updateSkip", null); Settings.Set("updateLater", null); }
                    ShowSavedUpdate();
                    if (manual && !IsNewer(tag)) Log("Quillion v" + Version + " is the newest version.", "ok");
                }));
            });
        }

        /// Shows (or hides) the Update button from the last check, so it is there right after starting.
        void ShowSavedUpdate()
        {
            long dl;
            if (long.TryParse(Settings.Get("downloads"), out dl) && dl > 0)
                E<TextBlock>("SupportDownloads").Text = "⬇️  Quillion has been downloaded " + dl.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("en-US")) + " times - thank you!";
            string tag = Settings.Get("updateTag");
            var pill = E<Button>("UpdatePill");
            if (tag != null && IsNewer(tag))
            {
                updateUrl = Settings.Get("updateUrl") ?? "https://github.com/rhenoboy/quillion/releases/latest";
                pill.Content = "Update to v" + tag;
                pill.Visibility = Visibility.Visible;
                E<TextBlock>("UpdateState").Text = "Quillion v" + tag + " is out - click Update at the bottom right.";
                if (Settings.Get("updateToldTag") != tag) { Settings.Set("updateToldTag", tag); Log("Quillion v" + tag + " is out - click Update at the bottom right.", "ok"); }
                AskToUpdate(tag);
            }
            else
            {
                pill.Visibility = Visibility.Collapsed;
                E<TextBlock>("UpdateState").Text = "You have the newest version (v" + Version + ").";
            }
        }

        /// The popup: at most once per start, never for a skipped version, and "Later" waits a day.
        /// It waits until the Quillion window is on screen, so it never jumps up during a game.
        void AskToUpdate(string tag)
        {
            if (updateAsked || selfTest || Settings.Get("updateSkip") == tag) return;
            long later;
            if (long.TryParse(Settings.Get("updateLater"), out later) && DateTime.UtcNow.Ticks < later) return;
            if (!win.IsVisible || win.WindowState == WindowState.Minimized || !win.IsActive)
            {
                EventHandler again = null;
                again = (s, e) => { win.Activated -= again; win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => AskToUpdate(tag))); };
                win.Activated += again;
                return;
            }
            updateAsked = true;
            var a = Ask("Quillion v" + tag + " is out! You have v" + Version + ".\n\nDo you want to update now?\n\n"
                + "Yes = download the update now (then open it to install - your settings stay)\n"
                + "No = remind me tomorrow\n"
                + "Cancel = skip this version", MessageBoxButton.YesNoCancel, MessageBoxImage.Information);
            if (a == MessageBoxResult.Yes)
                OpenLink("https://github.com/rhenoboy/quillion/releases/download/v" + tag + "/Quillion.Setup.exe", "Downloading Quillion v" + tag + " - open the file when it is done to update.");
            else if (a == MessageBoxResult.No)
                Settings.Set("updateLater", DateTime.UtcNow.AddHours(20).Ticks.ToString());
            else
            {
                Settings.Set("updateSkip", tag);
                Log("Skipped Quillion v" + tag + " - the Update button stays at the bottom right.", "info");
            }
        }

        static bool IsNewer(string tag)
        {
            System.Version a, b;
            return System.Version.TryParse(Pad(tag), out a) && System.Version.TryParse(Pad(Version), out b) && a > b;
        }
        static string Pad(string v) { return v.Split('.').Length < 2 ? v + ".0" : v; }
    }
}
