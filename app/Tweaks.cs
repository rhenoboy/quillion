// Quillion - tweak, cleanup and tool definitions
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IOPath = System.IO.Path;

namespace Pulse
{
    static class TweakHelp { public static Tweak Run(this Tweak t, Func<string> by) { t.ManagedBy = by; return t; } }

    class Tweak
    {
        public string Id, Cat, Name, Desc, Risk = "Safe", Note;
        public bool Admin, Rec, DefaultOn, Power; // Power: a power plan setting that Quillion keeps on (see LaptopKeeper)
        public Func<bool> Test, Available;
        public Action Apply, Revert;
        /// Power settings and "Best performance while charging" remember the old value themselves, plugins do what they want.
        bool Remembers { get { return !Power && Id != "lap_mode" && !(Cat ?? "").StartsWith("p:"); } }
        public void TurnOn()
        {
            if (!Remembers) { Apply(); return; }
            Undo.Start(Id); try { Apply(); } finally { Undo.Stop(); }
        }
        public void TurnOff()
        {
            Revert(); if (!Remembers) return;
            if (Undo.Restore(Id) > 0 && IsOn) Revert(); // whatever was there before: off is off
        }
        public bool IsOn { get { try { return Test(); } catch { return false; } } }
        public bool IsAvailable { get { try { return Available == null || Available(); } catch { return false; } } }
        /// Who else sets this on this PC, so it can not stay on (null = nobody). Quillion then does not fight it.
        public Func<string> ManagedBy;
        public string Managed { get { try { return ManagedBy == null ? null : ManagedBy(); } catch { return null; } } }
    }

    class CleanTarget
    {
        public string Id, Name, Desc, Tag, Proc, Base;
        public string[] Paths = new string[0];
        public double MinAge;
        public bool Default, Admin;
    }

    class Tool { public string Id, Glyph, Name, Desc, Button; public bool Admin; }

    static class Catalog
    {
        public const string CatLaptop = "Laptop";
        public const string CatMemory = "Memory";

        const string Desktop = "HKCU\\Control Panel\\Desktop";
        const string Adv = "HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced";
        const string Cdm = "HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager";
        const string MMSys = "HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile";
        const string Games = MMSys + "\\Tasks\\Games";
        const string Mouse = "HKCU\\Control Panel\\Mouse";
        const string Kbd = "HKCU\\Control Panel\\Keyboard";
        static readonly string[] CdmValues = { "SubscribedContent-338388Enabled", "SubscribedContent-338389Enabled", "SubscribedContent-353694Enabled", "SubscribedContent-353696Enabled", "SystemPaneSuggestionsEnabled", "SoftLandingEnabled", "SilentInstalledAppsEnabled" };

        // power setting GUIDs
        const string SubProc = "54533251-82be-4824-96c1-47b60b740d00";
        const string Boost = "be337238-0d82-4146-a960-4f3749d470c7";
        const string Epp = "36687f9e-e3a5-4dbf-b1dc-15eb381c6863";
        const string MinCores = "0cc5b647-c1df-4637-891a-dec35c318583";
        const string SubUsb = "2a737441-1930-4402-8d77-b2bebba308a3";
        const string UsbSuspend = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226";
        const string SubPci = "501a4d13-42af-4429-9fd1-a8139a2c26ac";
        const string Aspm = "ee12f906-d277-404b-b6da-e5fa1a576df5";
        const string SubWifi = "19cbb8fa-5279-450e-9fac-8a3d5fedd0c1";
        const string WifiPs = "12bbebe6-58d6-4636-95bb-3217ef867c1a";
        const string SubDisk = "0012ee47-9041-4b5d-9b77-535fba8b1442";
        const string DiskIdle = "6738e2c4-e8a5-4a42-b16a-e040e769756e";
        const string PowerKey = "HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power\\User\\PowerSchemes", BestPerf = "ded574b5-45a0-4f42-8737-46345c09c238", Balanced = "00000000-0000-0000-0000-000000000000";
        static bool? intelTuning;
        public static bool IntelTuning
        {
            get
            {
                if (intelTuning == null) try { using (var s = new System.ServiceProcess.ServiceController("esifsvc")) intelTuning = s.Status == System.ServiceProcess.ServiceControllerStatus.Running; } catch { intelTuning = false; }
                return intelTuning.Value;
            }
        }
        static bool Charging { get { Native.SYSTEM_POWER_STATUS ps; return Native.GetSystemPowerStatus(out ps) && ps.ACLineStatus == 1; } }
        const string Epp1 = "36687f9e-e3a5-4dbf-b1dc-15eb381c6864", MinCores1 = "0cc5b647-c1df-4637-891a-dec35c318584", HeteroLong = "93b8b6dc-0698-4d1c-9ee4-0644e900c85d";
        const string SubIgpu = "44f3beca-a7c0-460e-9df2-bb8b99e0cba6", IgpuPlan = "3619c3f2-afb2-4afc-b0e9-e7fef372de36", Usb3Link = "d4e98f31-5ffe-4ce1-be31-1b38b384c009";
        const string NvmeLat1 = "fc95af4d-40e7-4b6d-835a-56d131dbc80e", NvmeLat2 = "dbc9e238-6de9-49e3-92cd-8c2b4946b472", SubNone = "fea3413e-7e05-4911-9a71-700331f1c294", StandbyNet = "f15576e8-98b7-4186-b944-eafa664402d9";

        /// A tweak that changes power settings for "plugged in" only. The original value is remembered for undo.
        static Tweak PowerTweak(string id, string name, string desc, params PSet[] sets) { return PowerTweak(id, name, desc, true, sets); }
        static Tweak PowerTweak(string id, string name, string desc, bool rec, params PSet[] sets)
        {
            var t = new Tweak { Id = id, Cat = CatLaptop, Name = name, Desc = desc, Rec = rec, Note = sets.All(x => x.Battery) ? "On battery only" : "Plugged in only", Power = true };
            // a part this PC does not have is left out; the tweak is there when at least one part is
            Func<PSet, bool> has = x => { uint v; return Power.TryRead(!x.Battery, x.Sub, x.Setting, out v); };
            t.Available = () => sets.Any(has);
            t.Test = () =>
            {
                foreach (var s in sets) { uint v; if (!has(s)) continue; if (!Power.TryRead(!s.Battery, s.Sub, s.Setting, out v) || v != s.Target) return false; }
                return true;
            };
            t.Apply = () =>
            {
                for (int i = 0; i < sets.Length; i++)
                {
                    string key = "orig." + id + "." + i; uint cur;
                    bool ac = !sets[i].Battery; if (!Power.TryRead(ac, sets[i].Sub, sets[i].Setting, out cur)) continue; // not on this PC
                    if (Settings.Get(key) == null && cur != sets[i].Target) Settings.Set(key, cur.ToString());
                    if (cur != sets[i].Target) Power.Write(ac, sets[i].Sub, sets[i].Setting, sets[i].Target);
                }
            };
            t.Revert = () =>
            {
                for (int i = 0; i < sets.Length; i++)
                {
                    string key = "orig." + id + "." + i; uint v;
                    string saved = Settings.Get(key);
                    bool ac = !sets[i].Battery; uint now; if (!Power.TryRead(ac, sets[i].Sub, sets[i].Setting, out now)) continue;
                    if (saved == null || !uint.TryParse(saved, out v)) v = Power.Default(ac, sets[i].Sub, sets[i].Setting, 1);
                    if (v == sets[i].Target && saved == null) continue; // nothing to undo
                    Power.Write(ac, sets[i].Sub, sets[i].Setting, v);
                    Settings.Set(key, null);
                }
            };
            return t;
        }

        public static List<Tweak> BuildTweaks()
        {
            var L = new List<Tweak>();

            // ================= LAPTOP BOOST (all safe + recommended) =================
            // Intel Dynamic Tuning sets the processor speed settings itself every few seconds on many Intel laptops
            Func<string> intel = () => IntelTuning ? "Intel Dynamic Tuning" : null;
            L.Add(new Tweak
            {
                Id = "lap_mode", Cat = CatLaptop, Name = "Best performance while charging", Rec = true, Admin = true, Note = "Plugged in only",
                Desc = "Sets the Windows power mode for plugged in to Best performance. Many laptops leave it on Balanced, even at your desk. Intel Dynamic Tuning follows this mode, so on Intel laptops this is the way to a faster processor while charging.",
                Available = () => Reg.Get(PowerKey, "ActiveOverlayAcPowerScheme") is string,
                Test = () => Reg.IsString(PowerKey, "ActiveOverlayAcPowerScheme", BestPerf),
                Apply = () =>
                {
                    string cur = Reg.Get(PowerKey, "ActiveOverlayAcPowerScheme") as string;
                    if (Settings.Get("orig.lap_mode.0") == null && cur != null && cur != BestPerf) Settings.Set("orig.lap_mode.0", cur);
                    Reg.SetString(PowerKey, "ActiveOverlayAcPowerScheme", BestPerf);
                    if (Charging) Native.PowerSetActiveOverlayScheme(new Guid(BestPerf)); // now, not only after the next plug in
                },
                Revert = () =>
                {
                    string old = Settings.Get("orig.lap_mode.0") ?? Balanced;
                    Reg.SetString(PowerKey, "ActiveOverlayAcPowerScheme", old); Settings.Set("orig.lap_mode.0", null);
                    if (Charging) Native.PowerSetActiveOverlayScheme(new Guid(old));
                }
            });
            L.Add(PowerTweak("lap_cpu", "Instant CPU response",
                "Lets the processor boost aggressively and favor speed over saving power while charging. Removes the small \"wake-up\" delay when you click or open something.",
                new PSet(SubProc, Boost, 2), new PSet(SubProc, Epp, 0)).Run(intel));
            L.Add(PowerTweak("lap_cores", "No CPU core parking",
                "Keeps all CPU cores awake while charging, so heavy work and games get full power without waiting for cores to unpark.",
                new PSet(SubProc, MinCores, 100)).Run(intel));
            L.Add(PowerTweak("lap_usb", "No USB sleep (zero input delay)",
                "Stops Windows from putting USB devices to sleep while charging. Fixes mice, keyboards and headsets that lag or disconnect.",
                new PSet(SubUsb, UsbSuspend, 0)));
            L.Add(PowerTweak("lap_pcie", "No PCIe power saving",
                "Turns off PCI Express link power saving while charging, so the SSD, GPU and Wi-Fi card respond without wake-up latency.",
                new PSet(SubPci, Aspm, 0)));
            L.Add(PowerTweak("lap_wifi", "Wi-Fi maximum performance",
                "Disables Wi-Fi power saving while charging. Gives a more stable ping and fewer lag spikes in games and calls.",
                new PSet(SubWifi, WifiPs, 0)));
            L.Add(PowerTweak("lap_disk", "Keep the drive awake",
                "Prevents the disk from powering down while charging, so files and apps open without a spin-up pause.",
                new PSet(SubDisk, DiskIdle, 0)));
            // less known: most optimizers stop at the settings above
            L.Add(PowerTweak("lap_ecores", "Efficient cores at full speed too",
                "Newer Intel and AMD chips have fast cores and small efficient cores, and Windows has a separate speed setting for the small ones that almost no optimizer changes. This lets them respond as fast as the big cores and keeps them awake while charging.",
                new PSet(SubProc, Epp1, 0), new PSet(SubProc, MinCores1, 100)).Run(intel));
            L.Add(PowerTweak("lap_igpu", "Intel graphics at full power",
                "The Intel graphics driver has its own power plan inside Windows. It is set to balanced, even when you are charging. This sets it to maximum performance while charging, for more steady FPS on laptops without a separate graphics card.",
                new PSet(SubIgpu, IgpuPlan, 2)));
            L.Add(PowerTweak("lap_usb3", "No USB 3 link sleep",
                "Apart from USB sleep, USB 3 ports also put their connection in a light sleep between data. That adds small delays for fast mice, headsets and drives. This keeps the link awake while charging.",
                new PSet(SubUsb, Usb3Link, 0)));
            L.Add(PowerTweak("lap_nvme", "SSD always ready",
                "NVMe SSDs drop into deep power saving after a few milliseconds without work, and waking up costs time. While charging, this keeps the SSD in its ready states, so games load assets without small hitches.",
                new PSet(SubDisk, NvmeLat1, 0), new PSet(SubDisk, NvmeLat2, 0)));
            L.Add(PowerTweak("lap_bag", "Cool and full in your bag",
                "On battery, Windows keeps Wi-Fi on while the laptop sleeps, to fetch mail and updates. That is why a laptop can be warm and empty after a night in a bag. This turns network off during sleep on battery. Plugged in nothing changes.",
                new PSet(SubNone, StandbyNet, 0, true)));
            L.Add(PowerTweak("lap_pcores", "Games on the fast cores",
                "Asks Windows to put long running work, like a game, on the fast cores first and use the small cores when those are busy. Helps on chips with few fast cores. Not on by default: try it and keep it if your games feel smoother.", false,
                new PSet(SubProc, HeteroLong, 2)));
            L.Add(new Tweak
            {
                Id = "lap_keyboard", Cat = CatLaptop, Name = "Instant keyboard response", Rec = true,
                Desc = "Sets the key-repeat delay to the shortest value and the repeat rate to the fastest. Holding a key responds immediately.",
                Test = () => Reg.IsString(Kbd, "KeyboardDelay", "0"),
                // the registry first: Windows writes the same values itself, and then the old ones are gone before they are remembered (see Undo)
                Apply = () => { Reg.SetString(Kbd, "KeyboardDelay", "0"); Reg.SetString(Kbd, "KeyboardSpeed", "31"); Native.SystemParametersInfoPtr(0x0017, 0, IntPtr.Zero, 3); Native.SystemParametersInfoPtr(0x000B, 31, IntPtr.Zero, 3); },
                Revert = () => { Native.SystemParametersInfoPtr(0x0017, 1, IntPtr.Zero, 3); Reg.SetString(Kbd, "KeyboardDelay", "1"); }
            });
            L.Add(new Tweak
            {
                Id = "lap_p2p", Cat = CatLaptop, Name = "No background update uploads", Rec = true, Admin = true,
                Desc = "Stops Windows from uploading updates to other PCs over your internet connection (Delivery Optimization peer sharing). Less background network use = lower ping.",
                Test = () => Reg.IsDword("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeliveryOptimization", "DODownloadMode", 0),
                Apply = () => Reg.SetDword("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeliveryOptimization", "DODownloadMode", 0),
                Revert = () => Reg.Remove("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DeliveryOptimization", "DODownloadMode")
            });

            // ================= MEMORY =================
            L.Add(new Tweak
            {
                Id = "background_apps", Cat = CatMemory, Name = "Stop background apps", Rec = true,
                Desc = "Prevents Microsoft Store apps from running in the background. Saves RAM, CPU and battery. Some Store-app notifications may arrive later.",
                Test = () => Reg.IsDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\BackgroundAccessApplications", "GlobalUserDisabled", 1),
                Apply = () => Reg.SetDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\BackgroundAccessApplications", "GlobalUserDisabled", 1),
                Revert = () => Reg.Remove("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\BackgroundAccessApplications", "GlobalUserDisabled")
            });
            L.Add(new Tweak
            {
                Id = "mem_edge", Cat = CatMemory, Name = "Stop Edge running in the background", Rec = true, Admin = true,
                Desc = "Turns off Edge Startup Boost and background mode, which keep Edge loaded in memory even when it is closed. Edge may show \"managed by your organization\", that is normal.",
                Test = () => Reg.IsDword("HKLM\\SOFTWARE\\Policies\\Microsoft\\Edge", "StartupBoostEnabled", 0) && Reg.IsDword("HKLM\\SOFTWARE\\Policies\\Microsoft\\Edge", "BackgroundModeEnabled", 0),
                Apply = () => { Reg.SetDword("HKLM\\SOFTWARE\\Policies\\Microsoft\\Edge", "StartupBoostEnabled", 0); Reg.SetDword("HKLM\\SOFTWARE\\Policies\\Microsoft\\Edge", "BackgroundModeEnabled", 0); },
                Revert = () => { Reg.Remove("HKLM\\SOFTWARE\\Policies\\Microsoft\\Edge", "StartupBoostEnabled"); Reg.Remove("HKLM\\SOFTWARE\\Policies\\Microsoft\\Edge", "BackgroundModeEnabled"); }
            });
            L.Add(new Tweak
            {
                Id = "mem_chrome", Cat = CatMemory, Name = "Stop Chrome running in the background", Rec = true, Admin = true,
                Desc = "Chrome keeps running after you close it so its apps can work in the background. This turns that off and frees its memory.",
                Available = () => Directory.Exists(Environment.ExpandEnvironmentVariables("%ProgramFiles%\\Google\\Chrome")) || Directory.Exists(DeskUser.Local + "\\Google\\Chrome"),
                Test = () => Reg.IsDword("HKLM\\SOFTWARE\\Policies\\Google\\Chrome", "BackgroundModeEnabled", 0),
                Apply = () => Reg.SetDword("HKLM\\SOFTWARE\\Policies\\Google\\Chrome", "BackgroundModeEnabled", 0),
                Revert = () => Reg.Remove("HKLM\\SOFTWARE\\Policies\\Google\\Chrome", "BackgroundModeEnabled")
            });
            L.Add(new Tweak
            {
                Id = "mem_widgets", Cat = CatMemory, Name = "Disable Widgets", Rec = true, Admin = true, Note = "Sign out",
                Desc = "Removes the Widgets board (news and weather). It runs a hidden web browser in the background that often uses 100-300 MB of RAM.",
                Test = () => Reg.IsDword("HKLM\\SOFTWARE\\Policies\\Microsoft\\Dsh", "AllowNewsAndInterests", 0),
                Apply = () => Reg.SetDword("HKLM\\SOFTWARE\\Policies\\Microsoft\\Dsh", "AllowNewsAndInterests", 0),
                Revert = () => Reg.Remove("HKLM\\SOFTWARE\\Policies\\Microsoft\\Dsh", "AllowNewsAndInterests")
            });
            L.Add(new Tweak
            {
                Id = "mem_svchost", Cat = CatMemory, Name = "Group Windows services", Risk = "Advanced", Admin = true, Note = "Restart",
                Desc = "Lets Windows group its background services into fewer svchost processes (like on PCs with little RAM). Saves memory, but one crashing service can take a few others with it.",
                Test = () => { object o = Reg.Get("HKLM\\SYSTEM\\CurrentControlSet\\Control", "SvcHostSplitThresholdInKB"); return o is int && (uint)(int)o >= (uint)TotalRamKb(); },
                Apply = () => Reg.SetDword("HKLM\\SYSTEM\\CurrentControlSet\\Control", "SvcHostSplitThresholdInKB", TotalRamKb()),
                Revert = () => Reg.SetDword("HKLM\\SYSTEM\\CurrentControlSet\\Control", "SvcHostSplitThresholdInKB", 3670016)
            });

            // ================= RESPONSIVENESS =================
            L.Add(new Tweak
            {
                Id = "startup_delay", Cat = "Responsiveness", Name = "Remove startup app delay", Rec = true, Note = "Next sign-in",
                Desc = "Windows waits about 10 seconds before it launches startup apps. Removing that delay gets your desktop ready sooner.",
                Test = () => Reg.IsDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Serialize", "StartupDelayInMSec", 0),
                Apply = () => Reg.SetDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Serialize", "StartupDelayInMSec", 0),
                Revert = () => Reg.Remove("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Serialize", "StartupDelayInMSec")
            });
            L.Add(new Tweak
            {
                Id = "menu_delay", Cat = "Responsiveness", Name = "Instant menus", Rec = true, Note = "Next sign-in",
                Desc = "Lowers the hover delay before sub-menus open from 400 ms to 50 ms.",
                Test = () => Reg.IsString(Desktop, "MenuShowDelay", "50"),
                Apply = () => Reg.SetString(Desktop, "MenuShowDelay", "50"),
                Revert = () => Reg.SetString(Desktop, "MenuShowDelay", "400")
            });
            L.Add(new Tweak
            {
                Id = "prio_sep", Cat = "Responsiveness", Name = "Prioritize the app you are using", Risk = "Advanced", Admin = true,
                Desc = "Gives the foreground app longer CPU time slices (Win32PrioritySeparation 0x26). Helps when many things run in the background.",
                Test = () => Reg.IsDword("HKLM\\SYSTEM\\CurrentControlSet\\Control\\PriorityControl", "Win32PrioritySeparation", 38),
                Apply = () => Reg.SetDword("HKLM\\SYSTEM\\CurrentControlSet\\Control\\PriorityControl", "Win32PrioritySeparation", 38),
                Revert = () => Reg.SetDword("HKLM\\SYSTEM\\CurrentControlSet\\Control\\PriorityControl", "Win32PrioritySeparation", 2)
            });

            // ================= VISUAL =================
            L.Add(new Tweak
            {
                Id = "animations", Cat = "Visual effects", Name = "Disable window animations", Rec = true,
                Desc = "Turns off minimize/maximize and taskbar animations so windows appear instantly.",
                Test = () => Reg.IsString(Desktop + "\\WindowMetrics", "MinAnimate", "0"),
                Apply = () => { Reg.SetString(Desktop + "\\WindowMetrics", "MinAnimate", "0"); Reg.SetDword(Adv, "TaskbarAnimations", 0); SetAnimation(false); },
                Revert = () => { SetAnimation(true); Reg.SetString(Desktop + "\\WindowMetrics", "MinAnimate", "1"); Reg.SetDword(Adv, "TaskbarAnimations", 1); }
            });
            L.Add(new Tweak
            {
                Id = "transparency", Cat = "Visual effects", Name = "Disable transparency effects", Rec = true,
                Desc = "Removes the blur effect from Start, the taskbar and windows. Saves GPU work and battery.",
                Test = () => Reg.IsDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "EnableTransparency", 0),
                Apply = () => Reg.SetDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "EnableTransparency", 0),
                Revert = () => Reg.SetDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", "EnableTransparency", 1)
            });

            // ================= PRIVACY =================
            L.Add(new Tweak
            {
                Id = "tips_ads", Cat = "Background & privacy", Name = "Disable tips, suggestions and ads", Rec = true,
                Desc = "Stops Windows from showing suggestions and \"fun facts\" and from silently installing promoted apps.",
                Test = () => Reg.IsDword(Cdm, "SystemPaneSuggestionsEnabled", 0) && Reg.IsDword(Cdm, "SubscribedContent-338389Enabled", 0),
                Apply = () => { foreach (var v in CdmValues) Reg.SetDword(Cdm, v, 0); },
                Revert = () => { foreach (var v in CdmValues) Reg.SetDword(Cdm, v, 1); }
            });
            L.Add(new Tweak
            {
                Id = "web_search", Cat = "Background & privacy", Name = "Disable web results in Start search", Rec = true, Admin = true, Note = "Restart Explorer",
                Desc = "Start search only shows your own apps and files. Faster and more private.",
                Test = () => Reg.IsDword("HKCU\\Software\\Policies\\Microsoft\\Windows\\Explorer", "DisableSearchBoxSuggestions", 1),
                Apply = () => { Reg.SetDword("HKCU\\Software\\Policies\\Microsoft\\Windows\\Explorer", "DisableSearchBoxSuggestions", 1); Reg.SetDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Search", "BingSearchEnabled", 0); },
                Revert = () => { Reg.Remove("HKCU\\Software\\Policies\\Microsoft\\Windows\\Explorer", "DisableSearchBoxSuggestions"); Reg.Remove("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Search", "BingSearchEnabled"); }
            });
            L.Add(new Tweak
            {
                Id = "telemetry", Cat = "Background & privacy", Name = "Minimize telemetry", Rec = true, Admin = true,
                Desc = "Sets diagnostic data to the minimum (Required) level and turns off the advertising ID. Settings may show \"managed by your organization\", that is normal.",
                Test = () => { object v = Reg.Get("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection", "AllowTelemetry"); return v is int && (int)v <= 1 && Reg.IsDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo", "Enabled", 0); },
                Apply = () => { Reg.SetDword("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection", "AllowTelemetry", 1); Reg.SetDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo", "Enabled", 0); },
                Revert = () => { Reg.Remove("HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection", "AllowTelemetry"); Reg.SetDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo", "Enabled", 1); }
            });

            // ================= GAMING =================
            L.Add(new Tweak
            {
                Id = "game_mode", Cat = "Gaming", Name = "Game Mode", Rec = true, DefaultOn = true,
                Desc = "Windows pauses updates and gives games priority while you play. (On by default, keep it on.)",
                Test = () => { object v = Reg.Get("HKCU\\Software\\Microsoft\\GameBar", "AutoGameModeEnabled"); return v == null || (v is int && (int)v == 1); },
                Apply = () => Reg.SetDword("HKCU\\Software\\Microsoft\\GameBar", "AutoGameModeEnabled", 1),
                Revert = () => Reg.SetDword("HKCU\\Software\\Microsoft\\GameBar", "AutoGameModeEnabled", 0)
            });
            L.Add(new Tweak
            {
                Id = "game_dvr", Cat = "Gaming", Name = "Disable background game recording", Rec = true,
                Desc = "Turns off Xbox Game Bar background recording (Game DVR), which costs FPS and adds input delay. Screenshots with Win+Alt+PrtScn still work.",
                Test = () => Reg.IsDword("HKCU\\System\\GameConfigStore", "GameDVR_Enabled", 0),
                Apply = () => { Reg.SetDword("HKCU\\System\\GameConfigStore", "GameDVR_Enabled", 0); Reg.SetDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\GameDVR", "AppCaptureEnabled", 0); },
                Revert = () => { Reg.SetDword("HKCU\\System\\GameConfigStore", "GameDVR_Enabled", 1); Reg.Remove("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\GameDVR", "AppCaptureEnabled"); }
            });
            L.Add(new Tweak
            {
                Id = "hags", Cat = "Gaming", Name = "Hardware-accelerated GPU scheduling", Risk = "Advanced", Admin = true, Note = "Restart",
                Desc = "Lets the GPU schedule its own memory, which can lower latency. Needs a supported GPU and an up-to-date driver.",
                Test = () => Reg.IsDword("HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", "HwSchMode", 2),
                Apply = () => Reg.SetDword("HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", "HwSchMode", 2),
                Revert = () => Reg.Remove("HKLM\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", "HwSchMode")
            });
            L.Add(new Tweak
            {
                Id = "game_priority", Cat = "Gaming", Name = "Higher priority for games", Risk = "Advanced", Admin = true,
                Desc = "Raises the CPU and I/O priority games get from the Windows multimedia scheduler (MMCSS \"Games\" task).",
                Test = () => Reg.IsDword(Games, "Priority", 6),
                Apply = () => { Reg.SetDword(Games, "GPU Priority", 8); Reg.SetDword(Games, "Priority", 6); Reg.SetString(Games, "Scheduling Category", "High"); Reg.SetString(Games, "SFIO Priority", "High"); },
                Revert = () => { Reg.SetDword(Games, "GPU Priority", 8); Reg.SetDword(Games, "Priority", 2); Reg.SetString(Games, "Scheduling Category", "Medium"); Reg.SetString(Games, "SFIO Priority", "Normal"); }
            });
            L.Add(new Tweak
            {
                Id = "net_throttle", Cat = "Gaming", Name = "Disable multimedia network throttling", Risk = "Advanced", Admin = true, Note = "Restart",
                Desc = "Removes the network throttling Windows applies during media playback and reserves less CPU for background tasks (SystemResponsiveness 10).",
                Test = () => Reg.IsDword(MMSys, "NetworkThrottlingIndex", -1),
                Apply = () => { Reg.SetDword(MMSys, "NetworkThrottlingIndex", -1); Reg.SetDword(MMSys, "SystemResponsiveness", 10); },
                Revert = () => { Reg.SetDword(MMSys, "NetworkThrottlingIndex", 10); Reg.SetDword(MMSys, "SystemResponsiveness", 20); }
            });
            L.Add(new Tweak
            {
                Id = "mouse_accel", Cat = "Gaming", Name = "Disable mouse acceleration",
                Desc = "Turns off \"Enhance pointer precision\" for 1:1 mouse movement, preferred for gaming with a mouse.",
                Test = () => Reg.IsString(Mouse, "MouseSpeed", "0"),
                Apply = () => { Reg.SetString(Mouse, "MouseSpeed", "0"); Reg.SetString(Mouse, "MouseThreshold1", "0"); Reg.SetString(Mouse, "MouseThreshold2", "0"); Native.SystemParametersInfo(0x0004, 0, new[] { 0, 0, 0 }, 3); },
                Revert = () => { Native.SystemParametersInfo(0x0004, 0, new[] { 6, 10, 1 }, 3); Reg.SetString(Mouse, "MouseSpeed", "1"); Reg.SetString(Mouse, "MouseThreshold1", "6"); Reg.SetString(Mouse, "MouseThreshold2", "10"); }
            });

            // ================= STORAGE =================
            L.Add(new Tweak
            {
                Id = "storage_sense", Cat = "Storage", Name = "Enable Storage Sense", Rec = true,
                Desc = "Lets Windows automatically remove temporary files when your disk runs low on space.",
                Test = () => Reg.IsDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\StorageSense\\Parameters\\StoragePolicy", "01", 1),
                Apply = () => Reg.SetDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\StorageSense\\Parameters\\StoragePolicy", "01", 1),
                Revert = () => Reg.SetDword("HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\StorageSense\\Parameters\\StoragePolicy", "01", 0)
            });
            L.Add(new Tweak
            {
                Id = "hibernation", Cat = "Storage", Name = "Disable hibernation", Risk = "Advanced", Admin = true,
                Desc = "Deletes hiberfil.sys (often several GB). Sleep still works normally, but Hibernate and Fast Startup are turned off.",
                Test = () => Reg.IsDword("HKLM\\SYSTEM\\CurrentControlSet\\Control\\Power", "HibernateEnabled", 0),
                Apply = () => { if (Shell.Run(Shell.Sys("powercfg.exe"), "/hibernate off") != 0) throw new Exception("powercfg could not turn hibernation off."); },
                Revert = () => { if (Shell.Run(Shell.Sys("powercfg.exe"), "/hibernate on") != 0) throw new Exception("powercfg could not turn hibernation on."); }
            });

            // ================= HIDDEN WINDOWS SETTINGS (not in the Settings app) =================
            const string Hid = "Hidden Windows settings", Restart = "Restart Explorer";
            const string ClassicMenu = "HKCU\\Software\\Classes\\CLSID\\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
            L.Add(new Tweak
            {
                Id = "classic_menu", Cat = Hid, Name = "Full right-click menu", Note = Restart,
                Desc = "Right-click shows every option straight away, no more \"Show more options\" step in Windows 11.",
                Test = () => Reg.Get(ClassicMenu + "\\InprocServer32", "") != null,
                Apply = () => Reg.SetString(ClassicMenu + "\\InprocServer32", "", ""),
                Revert = () => Reg.DeleteKey(ClassicMenu)
            });
            L.Add(RegTweak("end_task", Hid, "\"End task\" in the taskbar", "Right-click any app on the taskbar to force-close it - no Task Manager needed when a game freezes.",
                Adv + "\\TaskbarDeveloperSettings", "TaskbarEndTask", 1, null, false, Restart));
            L.Add(RegTweak("clock_seconds", Hid, "Seconds in the taskbar clock", "Shows hh:mm:ss in the clock - handy for timers and game events.",
                Adv, "ShowSecondsInSystemClock", 1, null, false, Restart));
            L.Add(RegTweak("file_ext", Hid, "Show file extensions", "Shows .exe, .zip, .png ... after file names, so you can see what a file really is (safer against fake files).",
                Adv, "HideFileExt", 0, 1, false, Restart));
            L.Add(RegTweak("hover_fast", Hid, "Instant taskbar previews", "Window previews and tooltips appear right away when you hover, instead of after a pause.",
                Mouse, "MouseHoverTime", "10", "400", false, "Next sign-in"));
            L.Add(RegTweak("sticky_keys", Hid, "No Sticky Keys pop-up", "Pressing Shift 5 times in a game no longer throws you to the desktop with the Sticky Keys question.",
                "HKCU\\Control Panel\\Accessibility\\StickyKeys", "Flags", "506", "510", false, "Next sign-in"));
            L.Add(RegTweak("fast_shutdown", Hid, "Shut down without waiting", "Windows closes apps that hang by itself when you shut down - no \"This app is preventing shutdown\" screen.",
                Desktop, "AutoEndTasks", "1", null, false, null));
            L.Add(RegTweak("no_auto_reboot", Hid, "No surprise update restarts", "Windows Update never restarts the laptop on its own while you are signed in (e.g. when you leave it on overnight). Updates still install when you restart.",
                "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "NoAutoRebootWithLoggedOnUsers", 1, null, true, null));
            L.Add(RegTweak("no_recommended", Hid, "Clean Start menu", "Hides the \"Recommended\" files and ads part of the Start menu (works on Education, Pro and Enterprise).",
                "HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\Explorer", "HideRecommendedSection", 1, null, true, Restart));
            L.Add(RegTweak("fast_startup", Hid, "Real restarts (Fast Startup off)", "With Fast Startup, \"Shut down\" only half-sleeps Windows, so problems survive. Off = every start is a clean start. Startup takes a few seconds longer.",
                "HKLM\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Power", "HiberbootEnabled", 0, 1, true, null));

            return L.Where(t => t.IsAvailable).ToList();
        }

        /// A tweak that sets one registry value. off = null removes the value again (Windows default).
        static Tweak RegTweak(string id, string cat, string name, string desc, string path, string value, object on, object off, bool admin, string note)
        {
            Action<object> set = v => { if (v == null) Reg.Remove(path, value); else if (v is int) Reg.SetDword(path, value, (int)v); else Reg.SetString(path, value, (string)v); };
            return new Tweak
            {
                Id = id, Cat = cat, Name = name, Desc = desc, Admin = admin, Note = note,
                Test = () => { object cur = Reg.Get(path, value); return cur != null && cur.ToString() == on.ToString(); },
                Apply = () => set(on), Revert = () => set(off)
            };
        }

        static int TotalRamKb() { return (int)Math.Min(int.MaxValue, Native.Memory().ullTotalPhys / 1024); }

        static void SetAnimation(bool on)
        {
            var ai = new Native.ANIMATIONINFO();
            ai.cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.ANIMATIONINFO));
            ai.iMinAnimate = on ? 1 : 0;
            Native.SystemParametersInfoAnim(0x0049, ai.cbSize, ref ai, 3);
        }

        public static List<CleanTarget> BuildCleanTargets()
        {
            // your account's folders - also when Quillion runs as another (admin) account
            string L = DeskUser.Local, R = DeskUser.Roaming;
            string W = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string P = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string T = DeskUser.Temp;
            var list = new List<CleanTarget>
            {
                new CleanTarget { Id = "temp_user", Name = "Temporary files (your account)", Desc = "Leftovers from apps and installers. Only files older than 24 hours are removed.", Paths = new[] { T }, MinAge = 24, Default = true, Tag = "Safe" },
                new CleanTarget { Id = "temp_win", Name = "Windows temporary files", Desc = "System-wide temp folder. Only files older than 24 hours are removed.", Paths = new[] { W + "\\Temp" }, MinAge = 24, Default = true, Admin = true, Tag = "Safe" },
                new CleanTarget { Id = "crash", Name = "Crash dumps and error reports", Desc = "Memory dumps and Windows Error Reporting files from old crashes.", Paths = new[] { P + "\\Microsoft\\Windows\\WER\\ReportArchive", P + "\\Microsoft\\Windows\\WER\\ReportQueue", L + "\\Microsoft\\Windows\\WER\\ReportArchive", L + "\\Microsoft\\Windows\\WER\\ReportQueue", L + "\\CrashDumps", W + "\\Minidump", W + "\\MEMORY.DMP", W + "\\LiveKernelReports" }, Default = true, Admin = true, Tag = "Safe" },
                new CleanTarget { Id = "thumbs", Name = "Thumbnail cache", Desc = "Cached picture previews. Windows rebuilds them automatically when needed.", Paths = new[] { L + "\\Microsoft\\Windows\\Explorer\\thumbcache_*.db" }, Default = true, Tag = "Safe" },
                new CleanTarget { Id = "recycle", Name = "Recycle Bin", Desc = "Permanently empties the Recycle Bin on all drives. Check it first if you might need something back!", Tag = "Check first" },
                new CleanTarget { Id = "do_cache", Name = "Delivery Optimization cache", Desc = "Update files Windows keeps to share with other PCs. Safe to remove.", Paths = new[] { W + "\\ServiceProfiles\\NetworkService\\AppData\\Local\\Microsoft\\Windows\\DeliveryOptimization\\Cache" }, Default = true, Admin = true, Tag = "Safe" },
                new CleanTarget { Id = "wu_cache", Name = "Windows Update download cache", Desc = "Already-installed update packages. Skipped automatically while Windows is installing updates.", Paths = new[] { W + "\\SoftwareDistribution\\Download" }, Admin = true, Tag = "Advanced" },
                new CleanTarget { Id = "shader", Name = "GPU shader cache", Desc = "DirectX / NVIDIA / AMD / Intel shader caches. Games may stutter briefly while it rebuilds.", Paths = new[] { L + "\\D3DSCache", L + "\\NVIDIA\\DXCache", L + "\\NVIDIA\\GLCache", L + "\\AMD\\DxCache", L + "\\AMD\\DxcCache", L + "\\AMD\\GLCache", L + "\\Intel\\ShaderCache" }, Tag = "Advanced" },
                Browser("edge", "Microsoft Edge", "msedge", L + "\\Microsoft\\Edge\\User Data"),
                Browser("chrome", "Google Chrome", "chrome", L + "\\Google\\Chrome\\User Data"),
                Browser("brave", "Brave", "brave", L + "\\BraveSoftware\\Brave-Browser\\User Data"),
                Browser("opera", "Opera GX", "opera", L + "\\Opera Software\\Opera GX Stable"),
                new CleanTarget { Id = "firefox", Name = "Firefox cache", Desc = "Cached web files (no passwords, cookies or history). Skipped while Firefox is open.", Paths = new[] { L + "\\Mozilla\\Firefox\\Profiles\\*\\cache2" }, Tag = "Browser", Proc = "firefox", Base = L + "\\Mozilla\\Firefox\\Profiles" },
                new CleanTarget { Id = "discord", Name = "Discord cache", Desc = "Cached images and files from chats. Skipped while Discord is open.", Paths = new[] { R + "\\discord\\Cache\\Cache_Data", R + "\\discord\\Code Cache", R + "\\discord\\GPUCache" }, Tag = "App", Proc = "Discord", Base = R + "\\discord" },
            };
            return list.Where(t => t.Base == null || Directory.Exists(t.Base)).ToList();
        }

        static CleanTarget Browser(string id, string name, string proc, string userData)
        {
            bool opera = id == "opera";
            return new CleanTarget
            {
                Id = id, Name = name + " cache", Tag = "Browser", Proc = proc, Base = userData,
                Desc = "Cached web files (no passwords, cookies or history). Skipped while " + name + " is open.",
                Paths = opera
                    ? new[] { userData + "\\Cache\\Cache_Data", userData + "\\Code Cache", userData + "\\GPUCache" }
                    : new[] { userData + "\\*\\Cache\\Cache_Data", userData + "\\*\\Code Cache", userData + "\\*\\GPUCache" }
            };
        }

        public static List<Tool> BuildTools()
        {
            return new List<Tool>
            {
                new Tool { Id = "restore", Glyph = "", Name = "Create a restore point", Desc = "Snapshot of system settings you can roll back to with System Restore.", Admin = true, Button = "Create" },
                new Tool { Id = "dns", Glyph = "", Name = "Flush DNS cache", Desc = "Fixes websites that will not load or point to an old address.", Button = "Flush" },
                new Tool { Id = "trim", Glyph = "", Name = "Optimize system drive", Desc = "Runs TRIM on SSDs (or defrag on hard disks) to keep the drive fast.", Admin = true, Button = "Optimize" },
                new Tool { Id = "battery", Glyph = "", Name = "Battery health report", Desc = "Shows design vs. current capacity and recent battery usage.", Button = "Generate" },
                new Tool { Id = "explorer", Glyph = "", Name = "Restart Explorer", Desc = "Reloads the taskbar and desktop. Fixes glitches and applies some tweaks.", Button = "Restart" },
                new Tool { Id = "sfc", Glyph = "", Name = "System File Checker", Desc = "Scans and repairs corrupted Windows system files (takes 5-15 min).", Admin = true, Button = "Run" },
                new Tool { Id = "dism", Glyph = "", Name = "Repair Windows image", Desc = "DISM RestoreHealth fixes the component store SFC uses (10-20 min).", Admin = true, Button = "Run" },
                new Tool { Id = "components", Glyph = "", Name = "Clean up old updates", Desc = "Removes superseded update components (DISM StartComponentCleanup).", Admin = true, Button = "Run" },
                new Tool { Id = "netreset", Glyph = "", Name = "Reset network stack", Desc = "Resets Winsock and TCP/IP. Use when the internet is broken. Needs a restart.", Admin = true, Button = "Reset" },
                new Tool { Id = "cleanmgr", Glyph = "", Name = "Windows Disk Cleanup", Desc = "Opens the built-in Disk Cleanup tool for extra system files.", Button = "Open" },
                new Tool { Id = "storage", Glyph = "", Name = "Storage settings", Desc = "Opens Windows storage settings and Storage Sense options.", Button = "Open" },
                new Tool { Id = "power", Glyph = "", Name = "Power & battery settings", Desc = "Opens the Windows power mode, battery saver and screen timeout settings.", Button = "Open" },
            };
        }
    }
}
