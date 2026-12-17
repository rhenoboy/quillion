// Quillion - keeps your laptop tweaks on. Once a minute it looks at the tweaks you turned on, and only writes the ones
// that something else changed. Not the ones Intel Dynamic Tuning runs itself (it sets those every few seconds): fighting
// it would only cost power. For those the page points to Best performance while charging, which Intel follows.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;

namespace Pulse
{
    public partial class PulseApp
    {
        DispatcherTimer lapKeeper;
        readonly Dictionary<string, DateTime> lapTold = new Dictionary<string, DateTime>();
        public int LapPutBack; // for the test and the page

        void StartLaptopKeeper()
        {
            // tweaks turned on before this version left their old value behind: those count as on
            foreach (var t in tweaks.Where(x => x.Power))
                if (Settings.Get("keep." + t.Id) == null && Enumerable.Range(0, 3).Any(i => Settings.Get("orig." + t.Id + "." + i) != null)) Settings.SetMem("keep." + t.Id, "1");
            if (selfTest) return;
            lapKeeper = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
            lapKeeper.Tick += (s, e) => LaptopKeep();
            lapKeeper.Start();
        }

        /// Puts back what something else switched off. Returns how many.
        int LaptopKeep()
        {
            int n = 0;
            foreach (var t in tweaks.Where(x => x.Power && Settings.Get("keep." + x.Id) == "1"))
            {
                try
                {
                    if (t.Managed != null || !t.IsAvailable || t.IsOn) continue;
                    t.Apply(); n++; LapPutBack++;
                    DateTime last; // tell it once in a while, not every minute
                    if (!lapTold.TryGetValue(t.Id, out last) || DateTime.Now - last > TimeSpan.FromHours(6))
                    {
                        lapTold[t.Id] = DateTime.Now;
                        Log("Something on this PC switched \"" + t.Name + "\" off. Quillion turned it on again and keeps it on.", "info");
                    }
                }
                catch (Exception) { } // Windows refused: try again next minute
            }
            if (n > 0 && E<System.Windows.FrameworkElement>("PageLaptop").Visibility == System.Windows.Visibility.Visible) SyncToggles();
            return n;
        }

        // ------------------------------------------------------------ --selftest part (never writes the power plan of this PC)
        void LaptopKeeperTest(Action<string, bool> ok)
        {
            var lap = tweaks.Where(t => t.Cat == Catalog.CatLaptop).ToList();
            ok("laptop: new tweaks are in the list", new[] { "lap_mode", "lap_ecores", "lap_igpu", "lap_usb3", "lap_nvme", "lap_bag", "lap_pcores" }.All(id => lap.Any(t => t.Id == id)));
            ok("laptop: all power tweaks are kept", lap.Where(t => t.Id != "lap_keyboard" && t.Id != "lap_p2p" && t.Id != "lap_mode").All(t => t.Power));
            ok("laptop: Intel's own settings are left to Intel", lap.Where(t => t.Id == "lap_cpu" || t.Id == "lap_cores" || t.Id == "lap_ecores").All(t => t.ManagedBy != null) && lap.Where(t => t.Id == "lap_usb" || t.Id == "lap_mode").All(t => t.ManagedBy == null));
            ok("laptop: Games on the fast cores is a choice, not on by itself", !lap.First(t => t.Id == "lap_pcores").Rec);
            ok("laptop: Cool in your bag is for battery", lap.First(t => t.Id == "lap_bag").Note == "On battery only");
            // a pretend tweak: something switches it off, Quillion puts it back, and only when you turned it on
            bool on = true; int applied = 0;
            var fake = new Tweak { Id = "lap_test", Cat = Catalog.CatLaptop, Name = "Test", Power = true, Test = () => on, Apply = () => { on = true; applied++; }, Revert = () => on = false };
            tweaks.Add(fake);
            try
            {
                Settings.SetMem("keep.lap_test", "1"); on = false; LaptopKeep(); ok("laptop: switched off by something else, back on", on && applied == 1);
                LaptopKeep(); ok("laptop: nothing to do, nothing written", applied == 1);
                Settings.SetMem("keep.lap_test", null); on = false; LaptopKeep(); ok("laptop: you turned it off, it stays off", !on && applied == 1);
                bool intel = true; fake.ManagedBy = () => intel ? "Intel Dynamic Tuning" : null; Settings.SetMem("keep.lap_test", "1"); on = false; LaptopKeep(); ok("laptop: no fight with Intel", !on && applied == 1); fake.ManagedBy = null;
                Settings.SetMem("orig.lap_test.0", "5"); StartLaptopKeeper(); ok("laptop: tweaks of older versions count as on", Settings.Get("keep.lap_test") == "1");
            }
            finally { tweaks.Remove(fake); Settings.SetMem("keep.lap_test", null); Settings.SetMem("orig.lap_test.0", null); }
        }
    }
}
