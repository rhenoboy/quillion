// Quillion - game detection, per-game tuning helpers and the gamer-profile avatar.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Pulse
{
    class GameInfo
    {
        public int Pid;
        public string Exe, Name, Path;
        public long Ram;
        public bool Foreground;
    }

    static class Games
    {
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);

        /// Well-known games (process name, lower case, without .exe).
        static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "robloxplayerbeta", "Roblox" }, { "minecraft.windows", "Minecraft" }, { "fortniteclient-win64-shipping", "Fortnite" },
            { "valorant-win64-shipping", "Valorant" }, { "cs2", "Counter-Strike 2" }, { "gta5", "GTA V" }, { "gta5_enhanced", "GTA V" },
            { "r5apex", "Apex Legends" }, { "r5apex_dx12", "Apex Legends" }, { "rocketleague", "Rocket League" },
            { "league of legends", "League of Legends" }, { "overwatch", "Overwatch 2" }, { "destiny2", "Destiny 2" },
            { "eldenring", "Elden Ring" }, { "rainbowsix", "Rainbow Six Siege" }, { "cyberpunk2077", "Cyberpunk 2077" },
            { "marvel-win64-shipping", "Marvel Rivals" }, { "discovery", "The Finals" }, { "among us", "Among Us" },
            { "terraria", "Terraria" }, { "rustclient", "Rust" }, { "palworld-win64-shipping", "Palworld" },
            { "genshinimpact", "Genshin Impact" }, { "zenlesszonezero", "Zenless Zone Zero" }, { "starrail", "Honkai: Star Rail" },
            { "dota2", "Dota 2" }, { "warframe.x64", "Warframe" }, { "tslgame", "PUBG" }, { "osu!", "osu!" },
            { "geometrydash", "Geometry Dash" }, { "cod", "Call of Duty" }, { "fc25", "EA FC 25" }, { "fc26", "EA FC 26" },
            { "brawlhalla", "Brawlhalla" }, { "deadlock", "Deadlock" }, { "helldivers2", "Helldivers 2" }, { "stumbleguys", "Stumble Guys" },
            { "fallguys_client_game", "Fall Guys" }, { "rdr2", "Red Dead Redemption 2" }, { "witcher3", "The Witcher 3" },
            { "bf2042", "Battlefield 2042" }, { "pathofexile", "Path of Exile" }, { "pathofexile_x64", "Path of Exile" },
        };

        /// Folders that only contain games (launchers themselves are excluded below).
        static readonly string[] GameFolders =
        {
            "\\steamapps\\common\\", "\\epic games\\", "\\xboxgames\\", "\\riot games\\", "\\ea games\\", "\\gog galaxy\\games\\",
            "\\ubisoft game launcher\\games\\", "\\battle.net\\games\\", "\\windowsapps\\microsoft.minecraftuwp"
        };

        static readonly HashSet<string> NotGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "steam", "steamwebhelper", "steamservice", "epicgameslauncher", "epicwebhelper", "epiconlineservices", "epiconlineservicesuserhelper",
            "epiconlineservicesinstallhelper", "riotclientservices", "riotclientux", "riotclientuxrender", "riotclientcrashhandler", "vgc", "vgtray",
            "easyanticheat", "easyanticheat_eos", "beservice", "battleye", "unitycrashhandler64", "unitycrashhandler32", "crashreportclient",
            "crashpad_handler", "eadesktop", "eabackgroundservice", "ubisoftconnect", "upc", "galaxyclient", "battle.net", "agent",
            "robloxcrashhandler", "robloxplayerinstaller", "gameoverlayui", "gameoverlayui64", "steamerrorreporter", "redistributable",
            "crosshairx", "crosshair x", "wallpaper32", "wallpaper64", "wallpaperengine", "lossless scaling", "losslessscaling", "fpsmonitor", "soundpad"
        };

        /// For the launcher: is this a game folder / a well-known game name?
        public static bool IsGamePath(string lowPath) { return !string.IsNullOrEmpty(lowPath) && GameFolders.Any(f => lowPath.Contains(f)); }
        public static bool KnownName(string name) { return Known.Values.Any(v => name.IndexOf(v, StringComparison.OrdinalIgnoreCase) >= 0); }

        public static string ImagePath(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024); int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        static string Pretty(string exe)
        {
            string s = exe.Replace("-Win64-Shipping", "").Replace("_", " ").Replace("-", " ");
            return s.Length > 0 ? char.ToUpperInvariant(s[0]) + s.Substring(1) : exe;
        }

        public static List<GameInfo> Detect()
        {
            var list = new List<GameInfo>();
            uint fg = 0;
            try { Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out fg); } catch { }
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    string n = p.ProcessName;
                    if (NotGames.Contains(n) || n.IndexOf("crash", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("launcher", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    string name = null, path = null;
                    if (Known.TryGetValue(n, out name)) path = ImagePath(p.Id);
                    else if (n.Equals("javaw", StringComparison.OrdinalIgnoreCase) || n.Equals("java", StringComparison.OrdinalIgnoreCase))
                    {
                        if (p.MainWindowHandle != IntPtr.Zero && p.MainWindowTitle.StartsWith("Minecraft", StringComparison.OrdinalIgnoreCase)) { name = "Minecraft Java"; path = ImagePath(p.Id); }
                    }
                    else if (p.MainWindowHandle != IntPtr.Zero)
                    {
                        path = ImagePath(p.Id);
                        if (path != null)
                        {
                            string low = path.ToLowerInvariant();
                            if (GameFolders.Any(f => low.Contains(f)))
                            {
                                try { name = FileVersionInfo.GetVersionInfo(path).ProductName; } catch { }
                                if (string.IsNullOrWhiteSpace(name) || name.Length > 40) name = Pretty(n);
                            }
                        }
                    }
                    if (name == null) continue;
                    var existing = list.FirstOrDefault(g => g.Name == name);
                    long ram = 0; try { ram = p.WorkingSet64; } catch { }
                    if (existing != null) { if (ram > existing.Ram) { existing.Pid = p.Id; existing.Ram = ram; } if (p.Id == fg) existing.Foreground = true; continue; }
                    list.Add(new GameInfo { Pid = p.Id, Exe = n, Name = name, Path = path, Ram = ram, Foreground = p.Id == fg });
                }
                catch { }
                finally { p.Dispose(); }
            }
            return list.OrderByDescending(g => g.Foreground).ThenByDescending(g => g.Ram).ToList();
        }

        // ---- GPU preference (Settings > Display > Graphics), per game exe, current user only
        const string GpuKey = @"Software\Microsoft\DirectX\UserGpuPreferences";
        public static bool GpuHigh(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return false;
            using (var root = Reg.UserRoot(false))
            using (var k = root.OpenSubKey(GpuKey))
            {
                var v = k == null ? null : k.GetValue(exePath) as string;
                return v != null && v.Contains("GpuPreference=2;");
            }
        }
        public static void SetGpuHigh(string exePath, bool on)
        {
            using (var root = Reg.UserRoot(true))
            using (var k = root.CreateSubKey(GpuKey))
            {
                if (on) k.SetValue(exePath, "GpuPreference=2;", RegistryValueKind.String);
                else if (k.GetValue(exePath) != null) k.DeleteValue(exePath, false);
            }
        }

        /// Apps that gamers keep open on purpose (voice chat, music, launchers, recording) - never suggested for closing.
        public static readonly HashSet<string> Companions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "discord", "discordptb", "discordcanary", "spotify", "steam", "steamwebhelper", "epicgameslauncher", "obs64", "obs32", "medal",
            "overwolf", "nvcontainer", "nvidia share", "nvidia app", "razer synapse", "lghub", "icue", "battle.net", "riotclientservices",
            "teamspeak", "ts3client_win64", "wallpaper32", "wallpaper64", "msiafterburner", "rtss", "quillion", "pulseoptimizer", "claude"
        };

        public static string[] Tips(string game)
        {
            switch (game)
            {
                case "Roblox": return new[] {
                    "In Roblox: Settings > Graphics Mode = Manual, then a quality of 4-7 gives smooth FPS on most laptops.",
                    "Roblox Settings > Maximum Frame Rate: set it to your screen's refresh rate (or higher) instead of 60.",
                    "Use F11 for borderless fullscreen - the FPS overlay keeps working there." };
                case "Minecraft Java": return new[] {
                    "Install the Sodium mod (Fabric) - it often doubles FPS on laptops.",
                    "Render distance 8-12 chunks and Simulation distance 6-8 keep FPS high.",
                    "Give Minecraft 4-6 GB RAM in the launcher; more than that can make it stutter." };
                case "Minecraft": return new[] {
                    "Turn off Ray Tracing and Fancy Graphics; lower Render Distance to 8-12 chunks.",
                    "Turn on 'Vsync' only if you see tearing - off gives lower input delay." };
                case "Fortnite": return new[] {
                    "Settings > Video > Rendering Mode = Performance - made for laptops, much higher FPS.",
                    "Set a Frame Rate Limit equal to your screen's refresh rate.",
                    "Turn on NVIDIA Reflex Low Latency if your laptop has an NVIDIA GPU." };
                case "Valorant": return new[] {
                    "Limit FPS Always: set it a bit above your screen's refresh rate to keep the laptop cool.",
                    "Material/Texture/Detail quality Low and Anti-Aliasing MSAA 2x give the best FPS.",
                    "Turn on NVIDIA Reflex (On + Boost) if available." };
                case "Counter-Strike 2": return new[] {
                    "Boost Player Contrast on, Shadow quality Medium, everything else Low for max FPS.",
                    "Use 'Fullscreen Windowed' so the overlay and Alt-Tab work smoothly." };
                case "Apex Legends": return new[] {
                    "Set 'fps_max' in launch options or limit to your refresh rate to avoid thermal throttling.",
                    "Texture Streaming Budget: keep it below your GPU memory." };
                default: return new[] {
                    "Lower the resolution scale (or use FSR / DLSS) before lowering every detail setting - it gives the most FPS.",
                    "Limit the FPS to your screen's refresh rate: the laptop stays cooler, so it can keep boosting longer.",
                    "Play while plugged in - most laptops slow down the GPU and CPU on battery.",
                    "Use borderless or windowed fullscreen so the FPS overlay stays visible." };
            }
        }
    }

    /// The player's avatar: Roblox / Minecraft (public profile pictures) or a picture of their own. Stored locally.
    static class Avatar
    {
        public static string Dir;
        public static string FilePath { get { return System.IO.Path.Combine(Dir, "avatar.png"); } }

        static WebClient Client()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { } // TLS 1.2
            var wc = new WebClient { Encoding = Encoding.UTF8 };
            wc.Headers[HttpRequestHeader.UserAgent] = "Quillion/2.4";
            return wc;
        }

        static void SaveImage(byte[] data)
        {
            // decode + re-encode small: validates that it is a real picture and keeps the file tiny
            var bi = new BitmapImage();
            using (var ms = new MemoryStream(data))
            {
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 256; bi.StreamSource = ms; bi.EndInit();
            }
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bi));
            Directory.CreateDirectory(Dir);
            using (var fs = File.Create(FilePath)) enc.Save(fs);
            Spare.Keep(FilePath);
        }

        /// Looks up a Roblox username and downloads its avatar headshot. Returns the display name.
        public static string FetchRoblox(string username)
        {
            using (var wc = Client())
            {
                wc.Headers[HttpRequestHeader.ContentType] = "application/json";
                string body = "{\"usernames\":[\"" + username.Replace("\\", "").Replace("\"", "") + "\"],\"excludeBannedUsers\":true}";
                string res = wc.UploadString("https://users.roblox.com/v1/usernames/users", body);
                var id = Regex.Match(res, "\"id\"\\s*:\\s*(\\d+)");
                if (!id.Success) throw new Exception("Roblox user \"" + username + "\" was not found.");
                var disp = Regex.Match(res, "\"displayName\"\\s*:\\s*\"([^\"]*)\"");
                string thumbs = wc.DownloadString("https://thumbnails.roblox.com/v1/users/avatar-headshot?userIds=" + id.Groups[1].Value + "&size=150x150&format=Png&isCircular=false");
                var url = Regex.Match(thumbs, "\"imageUrl\"\\s*:\\s*\"([^\"]+)\"");
                if (!url.Success) throw new Exception("Roblox has no avatar picture for this user yet. Try again in a minute.");
                SaveImage(wc.DownloadData(url.Groups[1].Value.Replace("\\u0026", "&")));
                return disp.Success && disp.Groups[1].Value.Length > 0 ? Regex.Unescape(disp.Groups[1].Value) : username;
            }
        }

        public static string FetchMinecraft(string username)
        {
            if (!Regex.IsMatch(username, "^[A-Za-z0-9_]{2,16}$")) throw new Exception("A Minecraft name has 2-16 letters, numbers or _.");
            using (var wc = Client())
            {
                byte[] data;
                try { data = wc.DownloadData("https://mc-heads.net/avatar/" + username + "/256"); }
                catch (WebException) { throw new Exception("Minecraft player \"" + username + "\" was not found."); }
                SaveImage(data);
            }
            return username;
        }

        public static void SetCustom(string file)
        {
            var fi = new FileInfo(file);
            if (fi.Length > 25L << 20) throw new Exception("That picture is too big (max 25 MB).");
            SaveImage(File.ReadAllBytes(file));
        }

        public static void Remove() { Spare.Drop(FilePath); try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { } }

        public static ImageSource Load()
        {
            try
            {
                Spare.Check(FilePath);
                if (!File.Exists(FilePath)) return null;
                var bi = new BitmapImage();
                using (var ms = new MemoryStream(File.ReadAllBytes(FilePath)))
                {
                    bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 160; bi.StreamSource = ms; bi.EndInit();
                }
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }
    }
}
