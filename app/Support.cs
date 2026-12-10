// Quillion - Support page (Settings > Support): the Discord community invite, what you find there, and a
// "copy my system info" button so a help question has the Quillion + Windows version in it.
// Links open as you, never as administrator (Discord.Uri hands them to Explorer when Quillion runs elevated).
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Pulse
{
    public partial class PulseApp
    {
        const string SupportInvite = "https://discord.gg/sq8KaxEPZu";
        const string SourceUrl = "https://github.com/rhenoboy/quillion";

        void WireSupport()
        {
            E<Button>("BtnSupportJoin").Click += (s, e) => OpenLink(SupportInvite, "Opened the Quillion Discord invite.");
            E<Button>("BtnSupportGithub").Click += (s, e) => OpenLink(SourceUrl, "Opened the Quillion code on GitHub.");
            E<Button>("BtnSupportCopy").Click += (s, e) => CopyText((Button)s, SupportInvite);
            E<Button>("BtnSupportCopyInfo").Click += (s, e) => CopyText((Button)s, SupportInfo());
            WireUpdates();
        }

        void OpenLink(string url, string msg)
        {
            try { Discord.Uri(url); Log(msg); }
            catch { Log("Could not open the link - it is " + url, "warn"); }
        }

        /// Copies text and shows "Copied!" on the button for 2 seconds.
        void CopyText(Button b, string text)
        {
            try { Clipboard.SetText(text); }
            catch { Log("Could not copy to the clipboard.", "warn"); return; }
            var old = b.Content;
            b.Content = "Copied!";
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            t.Tick += (s, e) => { t.Stop(); b.Content = old; };
            t.Start();
        }

        /// Only versions and hardware names - nothing personal (no user name, no paths).
        string SupportInfo()
        {
            Native.SYSTEM_POWER_STATUS ps;
            bool laptop = Native.GetSystemPowerStatus(out ps) && (ps.BatteryFlag & 128) == 0 && ps.BatteryLifePercent <= 100;
            return "Quillion v" + Version + (isAdmin ? " (admin)" : "") + "\n"
                + "Windows: " + E<TextBlock>("InfoOS").Text + "\n"
                + "Device: " + (laptop ? "Laptop" : "PC") + " - " + E<TextBlock>("InfoDevice").Text + "\n"
                + "CPU: " + E<TextBlock>("InfoCPU").Text + "\n"
                + "GPU: " + E<TextBlock>("InfoGPU").Text + "\n"
                + "RAM: " + E<TextBlock>("InfoRAM").Text;
        }
    }
}
