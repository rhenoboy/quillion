// Quillion - Stay awake & sleep: keep-awake timer and the (partly hidden) Windows sleep, screen and lid settings.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Pulse
{
    public partial class PulseApp
    {
        const uint EsContinuous = 0x80000000, EsSystem = 0x1, EsDisplay = 0x2;
        static readonly Guid SubButtons = new Guid("4f971e89-eebd-4455-a8de-9e59040e7347"), LidAction = new Guid("5ca83367-6e45-459f-a27b-476b1d01c936");
        static readonly Guid SubSleep = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20"), SleepIdle = new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");
        static readonly Guid SubVideo = new Guid("7516b95f-f776-4464-8c53-06167f40cc99"), VideoIdle = new Guid("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");

        DateTime awakeUntil = DateTime.MinValue; // MaxValue = always
        DispatcherTimer awakeTimer;

        /// One setting with a row of choices. get returns null when Windows has no value.
        void Choice(Panel list, string title, string[] labels, uint[] values, Func<uint?> get, Action<uint> set, Func<uint, string> describe)
        {
            var row = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(T(title, 13.5, true, "Text"));
            var now = T("", 11.5, false, "SubText"); texts.Children.Add(now);
            var buttons = new WrapPanel(); Grid.SetColumn(buttons, 1);
            row.Children.Add(texts); row.Children.Add(buttons);
            Action refresh = () =>
            {
                uint? cur = get();
                now.Text = cur == null ? "Not available on this laptop" : "Now: " + describe(cur.Value);
                for (int i = 0; i < values.Length; i++)
                    ((Button)buttons.Children[i]).Style = (Style)win.FindResource(cur == values[i] ? "Primary" : "Ghost");
            };
            for (int i = 0; i < values.Length; i++)
            {
                uint v = values[i];
                var b = new Button { Content = labels[i], Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 6, 6) };
                b.Click += (s, e) =>
                {
                    try { set(v); Log(title + " set to " + describe(v) + ".", "ok"); }
                    catch (Exception ex) { Log("Could not change \"" + title + "\": " + ex.Message, "error"); }
                    refresh();
                };
                buttons.Children.Add(b);
            }
            refresh();
            list.Children.Add(row);
        }

        static string Minutes(uint sec)
        {
            if (sec == 0) return "never";
            return sec % 3600 == 0 ? (sec / 3600) + (sec == 3600 ? " hour" : " hours") : (sec / 60) + " min";
        }

        void PowerChoice(Panel list, string title, bool ac, Guid sub, Guid setting, string[] labels, uint[] values, Func<uint, string> describe)
        {
            Choice(list, title + (ac ? " (plugged in)" : " (on battery)"), labels, values,
                () => { uint v; return Power.TryRead(ac, sub, setting, out v) ? v : (uint?)null; },
                v => Power.Write(ac, sub, setting, v), describe);
        }

        void BuildAwake()
        {
            var list = E<StackPanel>("AwakeList");
            list.Children.Clear();
            Choice(list, "Keep my laptop awake", new[] { "Off", "30 min", "1 hour", "2 hours", "Always" }, new uint[] { 0, 30, 60, 120, 9999 },
                () => awakeUntil == DateTime.MinValue ? 0u : awakeUntil == DateTime.MaxValue ? 9999u : (uint?)uint.MaxValue,
                v => SetAwake(v), v => v == 0 ? "off - Windows decides" : v == 9999 ? "always awake while Quillion runs" : v == uint.MaxValue ? "awake until " + awakeUntil.ToString("HH:mm") : "awake for " + Minutes(v * 60));
            Choice(list, "Screen while awake", new[] { "May turn off", "Stays on" }, new uint[] { 0, 1 },
                () => S("awakeScreen", "0") == "1" ? 1u : 0u,
                v => { Settings.Set("awakeScreen", v.ToString()); ApplyAwake(); }, v => v == 1 ? "stays on" : "may turn off (laptop stays awake)");

            Native.SYSTEM_POWER_STATUS ps;
            bool battery = Native.GetSystemPowerStatus(out ps) && (ps.BatteryFlag & 128) == 0;
            bool hiber = Reg.IsDword("HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power", "HibernateEnabled", 1);
            var lidL = hiber ? new[] { "Do nothing", "Sleep", "Hibernate", "Shut down" } : new[] { "Do nothing", "Sleep", "Shut down" };
            var lidV = hiber ? new uint[] { 0, 1, 2, 3 } : new uint[] { 0, 1, 3 };
            Func<uint, string> lidD = v => v == 0 ? "do nothing" : v == 1 ? "sleep" : v == 2 ? "hibernate" : "shut down";
            var sleepL = new[] { "15 min", "30 min", "1 hour", "2 hours", "Never" };
            var sleepV = new uint[] { 900, 1800, 3600, 7200, 0 };
            var scrL = new[] { "5 min", "10 min", "30 min", "1 hour", "Never" };
            var scrV = new uint[] { 300, 600, 1800, 3600, 0 };
            foreach (bool ac in battery ? new[] { true, false } : new[] { true })
            {
                if (battery) PowerChoice(list, "Closing the lid", ac, SubButtons, LidAction, lidL, lidV, lidD);
                PowerChoice(list, "Sleep after", ac, SubSleep, SleepIdle, sleepL, sleepV, Minutes);
                PowerChoice(list, "Screen off after", ac, SubVideo, VideoIdle, scrL, scrV, Minutes);
            }
            UpdateAwakeState();
        }

        void SetAwake(uint minutes)
        {
            awakeUntil = minutes == 0 ? DateTime.MinValue : minutes == 9999 ? DateTime.MaxValue : DateTime.Now.AddMinutes(minutes);
            Settings.Set("awake", minutes == 9999 ? "1" : "0"); // only "Always" is remembered after a restart
            ApplyAwake();
        }

        void ApplyAwake()
        {
            bool on = awakeUntil != DateTime.MinValue && awakeUntil > DateTime.Now;
            if (!on) awakeUntil = DateTime.MinValue;
            Native.SetThreadExecutionState(EsContinuous | (on ? EsSystem | (S("awakeScreen", "0") == "1" ? EsDisplay : 0) : 0));
            if (on && awakeTimer == null)
            {
                awakeTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
                awakeTimer.Tick += (s, e) =>
                {
                    if (awakeUntil == DateTime.MaxValue || awakeUntil > DateTime.Now) return;
                    awakeTimer.Stop(); ApplyAwake(); Log("Keep awake ended - Windows sleep settings apply again.");
                    if (E<FrameworkElement>("PageLaptop").Visibility == Visibility.Visible) BuildAwake();
                };
            }
            if (awakeTimer != null) { if (on) awakeTimer.Start(); else awakeTimer.Stop(); }
            UpdateAwakeState();
        }

        void UpdateAwakeState()
        {
            E<TextBlock>("AwakeState").Text = awakeUntil == DateTime.MinValue ? "" : awakeUntil == DateTime.MaxValue ? "Awake (always)" : "Awake until " + awakeUntil.ToString("HH:mm");
        }

        // ---- PC behaviour card (PC tab): power button, wake-ups, sleep on desktops, and hidden Windows timings
        static readonly Guid PowerButton = new Guid("7648efa3-dd9c-4e3e-b566-50f929386280"), WakeTimers = new Guid("bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d"), HiberIdle = new Guid("9d7815a6-7ee4-497e-8888-515a05f02364");

        /// A choice stored as one registry value (null = Windows default, value removed).
        void RegChoice(Panel list, string title, string path, string name, string[] labels, object[] values, object def, Action<object> after)
        {
            var nums = Enumerable.Range(0, values.Length).Select(i => (uint)i).ToArray();
            Func<uint?> get = () =>
            {
                object cur = Reg.Get(path, name) ?? def;
                for (int i = 0; i < values.Length; i++) if (string.Equals(Convert.ToString(values[i] ?? def), Convert.ToString(cur))) return (uint)i;
                return 99;
            };
            Choice(list, title, labels, nums, get, i =>
            {
                object v = values[i];
                if (v == null) Reg.Remove(path, name); else if (v is int) Reg.SetDword(path, name, (int)v); else Reg.SetString(path, name, (string)v);
                if (after != null) after(v ?? def);
            }, i => i < labels.Length ? labels[i].ToLowerInvariant() : "custom (" + Reg.Str(path, name) + ")");
        }

        void BuildPc()
        {
            var list = E<StackPanel>("PcList");
            list.Children.Clear();
            Native.SYSTEM_POWER_STATUS ps;
            bool battery = Native.GetSystemPowerStatus(out ps) && (ps.BatteryFlag & 128) == 0;
            bool hiber = Reg.IsDword("HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power", "HibernateEnabled", 1);
            var btnL = new List<string> { "Do nothing", "Sleep" }; var btnV = new List<uint> { 0, 1 };
            if (hiber) { btnL.Add("Hibernate"); btnV.Add(2); }
            btnL.Add("Shut down"); btnV.Add(3); btnL.Add("Screen off"); btnV.Add(4);
            Func<uint, string> btnD = v => v == 0 ? "do nothing" : v == 1 ? "sleep" : v == 2 ? "hibernate" : v == 3 ? "shut down" : "turn the screen off";
            foreach (bool ac in battery ? new[] { true, false } : new[] { true })
                PowerChoice(list, "Power button", ac, SubButtons, PowerButton, btnL.ToArray(), btnV.ToArray(), btnD);
            // wake timers: same choice for plugged in and battery
            Choice(list, "Apps may wake the PC", new[] { "Never", "Only important", "Always" }, new uint[] { 0, 2, 1 },
                () => { uint v; return Power.TryRead(true, SubSleep, WakeTimers, out v) ? v : (uint?)null; },
                v => { Power.Write(true, SubSleep, WakeTimers, v); if (battery) Power.Write(false, SubSleep, WakeTimers, v); },
                v => v == 0 ? "never - no surprise wake-ups at night" : v == 2 ? "only important (like scheduled updates)" : "always");
            if (!battery) // a desktop PC: sleep and screen are not on the laptop card
            {
                PowerChoice(list, "Sleep after", true, SubSleep, SleepIdle, new[] { "15 min", "30 min", "1 hour", "2 hours", "Never" }, new uint[] { 900, 1800, 3600, 7200, 0 }, Minutes);
                PowerChoice(list, "Screen off after", true, SubVideo, VideoIdle, new[] { "5 min", "10 min", "30 min", "1 hour", "Never" }, new uint[] { 300, 600, 1800, 3600, 0 }, Minutes);
            }
            if (hiber) PowerChoice(list, "Hibernate after", true, SubSleep, HiberIdle, new[] { "1 hour", "3 hours", "Never" }, new uint[] { 3600, 10800, 0 }, Minutes);
            RegChoice(list, "Notifications stay for", "HKCU\\Control Panel\\Accessibility", "MessageDuration",
                new[] { "5 sec", "15 sec", "30 sec", "1 min" }, new object[] { null, 15, 30, 60 }, 5,
                v => Native.SystemParametersInfoPtr(0x2017 /*SPI_SETMESSAGEDURATION*/, 0, (IntPtr)Convert.ToInt32(v), 3));
            RegChoice(list, "Close hanging apps at shutdown", "HKCU\\Control Panel\\Desktop", "WaitToKillAppTimeout",
                new[] { "After 2 sec", "After 5 sec", "After 20 sec" }, new object[] { "2000", "5000", null }, "20000", null);
            RegChoice(list, "Wallpaper quality", "HKCU\\Control Panel\\Desktop", "JPEGImportQuality",
                new[] { "Normal", "Sharpest" }, new object[] { null, 100 }, 85, v => Log("Wallpaper quality applies the next time you set a wallpaper."));
        }

        // ---- High / Ultimate performance on Modern Standby laptops (Windows hides those plans there)
        static readonly Guid SubCpu = new Guid("54533251-82be-4824-96c1-47b60b740d00");
        static readonly string[] VpIds = { "893dee8e-2bef-41e0-89c6-b55d0929964c", "be337238-0d82-4146-a960-4f3749d470c7", "36687f9e-e3a5-4dbf-b1dc-15eb381c6863", "0cc5b647-c1df-4637-891a-dec35c318583" };
        static readonly uint[] VpTarget = { 100, 2, 0, 100 }; // min CPU state 100%, aggressive boost, max performance preference, all cores awake

        string VirtualPlan()
        {
            uint ac, dc; var min = new Guid(VpIds[0]);
            if (!Power.TryRead(true, SubCpu, min, out ac) || ac != 100) return "Balanced";
            return Power.TryRead(false, SubCpu, min, out dc) && dc == 100 ? "Ultimate" : "High";
        }

        void SetVirtualPlan(string which)
        {
            try
            {
                for (int i = 0; i < VpIds.Length; i++)
                    foreach (bool ac in new[] { true, false })
                    {
                        var id = new Guid(VpIds[i]); string key = "vplan." + i + (ac ? ".ac" : ".dc"); uint cur;
                        bool want = which == "Ultimate" || (which == "High" && ac && i < 3);
                        if (!Power.TryRead(ac, SubCpu, id, out cur)) continue;
                        if (want)
                        {
                            if (cur == VpTarget[i]) continue;
                            if (Settings.Get(key) == null) Settings.Set(key, cur.ToString()); // remember the value from before, for Balanced
                            Power.Write(ac, SubCpu, id, VpTarget[i]);
                        }
                        else
                        {
                            uint old; string saved = Settings.Get(key);
                            if (saved == null || !uint.TryParse(saved, out old)) continue; // never changed by us
                            Power.Write(ac, SubCpu, id, old);
                            Settings.Set(key, null);
                        }
                    }
                if (which != "Balanced") SetPowerMode("Performance");
                Log(which == "Balanced" ? "Power plan back to Balanced - CPU settings restored." : which + " performance on: full CPU speed" + (which == "Ultimate" ? ", also on battery." : " while plugged in."), "ok");
            }
            catch (Exception ex) { Log("Could not change power plan: " + ex.Message, "error"); }
            UpdatePowerUi();
            SyncToggles();
        }

        void StartAwake() { if (S("awake", "0") == "1" && !selfTest) { awakeUntil = DateTime.MaxValue; ApplyAwake(); } }
    }
}
