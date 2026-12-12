// Quillion - Music extras: recently played (with covers), artist photos, Spotify RAM saver, now playing in the overlay.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Pulse
{
    class MusicItem
    {
        public string Title, Artist, Album, Cover;
        public DateTime When;
        public string Key { get { return Title + "\u0001" + Artist; } }
    }

    public partial class PulseApp
    {
        readonly List<MusicItem> musicHistory = new List<MusicItem>();
        readonly Dictionary<string, ImageSource> artistPics = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        ImageSource musicCoverImg;
        string musicNowTitle, musicNowArtist, artistWanted;
        int musicRamTick;

        string MusicHistoryFile { get { return System.IO.Path.Combine(logDir, "music_history.txt"); } }
        string CoverDir { get { return System.IO.Path.Combine(logDir, "covers"); } }

        void WireMusicExtra()
        {
            E<Button>("BtnMusicLiked").Click += (s, e) => MusicOpen("spotify:collection:tracks", "Liked Songs");
            E<Button>("BtnMusicLibrary").Click += (s, e) => MusicOpen("spotify:collection:playlists", "your playlists");
            MusicToggle("MusicRamToggle", "musicRam", true, on => { if (on) MusicSaveSpotifyRam(true); });
            MusicToggle("OvMusic", "ovMusic", true, on => MusicPushOverlay());
            MusicHistoryLoad();
            MusicHistoryRender();
        }

        void MusicOpen(string uri, string what)
        {
            if (!Spotify.Installed) { MusicStartHidden(); return; }
            try
            {
                if (musicHideTimer != null) musicHideTimer.Stop();
                Spotify.Open(uri);
                Log("Opened " + what + " in Spotify - pick something, then come back to Quillion.", "info");
            }
            catch (Exception ex) { Log("Could not open Spotify: " + ex.Message, "warn"); }
        }

        // ------------------------------------------------------------ Spotify RAM saver
        void MusicSaveSpotifyRam(bool now)
        {
            if (selfTest || Settings.Get("musicRam") == "0" || !musicRunning) return;
            musicRamTick++;
            if (!now && musicRamTick % 20 != 0) return;  // every 20 seconds
            if (Spotify.InFront) return;                  // you are using Spotify right now - leave it alone
            long before = Spotify.RamInUse();
            if (Spotify.SaveRam() == 0) return;
            if (now)
            {
                long after = Spotify.RamInUse();
                if (before - after > 20L * 1024 * 1024) Log("Spotify RAM: " + Bytes(before) + " -> " + Bytes(after) + ". The music keeps playing.", "ok");
            }
        }

        void MusicRamUi()
        {
            E<TextBlock>("MusicSpotRam").Text = musicRunning ? Bytes(Spotify.RamInUse()) : "--";
        }

        // ------------------------------------------------------------ now playing in the game overlay
        void MusicPushOverlay()
        {
            if (overlay == null) return;
            bool show = Settings.Get("ovMusic") != "0" && (musicSes != null || musicTitleSong != null) && musicPlaying && !string.IsNullOrEmpty(musicNowTitle);
            overlay.SetMusic(musicCoverImg, show ? musicNowTitle : null, musicNowArtist);
        }

        // ------------------------------------------------------------ track changed
        void MusicTrackChanged(string title, string artist, string album)
        {
            musicNowTitle = title; musicNowArtist = artist;
            if (!string.IsNullOrEmpty(title)) MusicHistoryAdd(title, artist, album);
            MusicArtistPhoto(artist);
            MusicPushOverlay();
        }

        /// The cover of the song that is playing arrived - remember a small copy for the history list.
        void MusicCoverArrived(BitmapSource img)
        {
            musicCoverImg = img;
            MusicPushOverlay();
            if (img == null || musicHistory.Count == 0) return;
            var top = musicHistory[0];
            if (top.Key != musicTrackKey || top.Cover != null) return;
            try
            {
                Directory.CreateDirectory(CoverDir);
                double scale = 96.0 / Math.Max(1, img.PixelWidth);
                var small = new TransformedBitmap(img, new ScaleTransform(scale, scale));
                string file = System.IO.Path.Combine(CoverDir, Fnv(top.Key) + ".png");
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(small));
                using (var fs = File.Create(file)) enc.Save(fs);
                top.Cover = file;
                MusicHistorySave();
                MusicHistoryRender();
            }
            catch { }
        }

        static string Fnv(string s)
        {
            uint h = 2166136261;
            foreach (char c in s) { h ^= c; h *= 16777619; }
            return h.ToString("x8");
        }

        // ------------------------------------------------------------ recently played
        void MusicHistoryAdd(string title, string artist, string album)
        {
            if (string.Equals(artist, "Spotify", StringComparison.OrdinalIgnoreCase) || title == "Advertisement") return; // Spotify's own ads
            var item = new MusicItem { Title = title, Artist = artist ?? "", Album = album ?? "", When = DateTime.Now };
            if (musicHistory.Count > 0 && musicHistory[0].Key == item.Key) return;
            var old = musicHistory.Find(m => m.Key == item.Key);
            if (old != null) { musicHistory.Remove(old); if (old.Cover != null && File.Exists(old.Cover)) item.Cover = old.Cover; }
            musicHistory.Insert(0, item);
            while (musicHistory.Count > 30)
            {
                var last = musicHistory[musicHistory.Count - 1];
                musicHistory.RemoveAt(musicHistory.Count - 1);
                try { if (last.Cover != null && !musicHistory.Exists(m => m.Cover == last.Cover)) File.Delete(last.Cover); } catch { }
            }
            MusicHistorySave();
            MusicHistoryRender();
        }

        void MusicHistoryLoad()
        {
            try
            {
                if (!File.Exists(MusicHistoryFile)) return;
                foreach (var line in File.ReadAllLines(MusicHistoryFile, Encoding.UTF8))
                {
                    var p = line.Split('\t');
                    if (p.Length < 5) continue;
                    long ticks;
                    if (!long.TryParse(p[0], out ticks)) continue;
                    musicHistory.Add(new MusicItem { When = new DateTime(ticks), Title = p[1], Artist = p[2], Album = p[3], Cover = p[4].Length > 0 && File.Exists(p[4]) ? p[4] : null });
                }
            }
            catch { }
        }

        void MusicHistorySave()
        {
            try
            {
                var sb = new StringBuilder();
                foreach (var m in musicHistory)
                    sb.Append(m.When.Ticks).Append('\t').Append(Clean(m.Title)).Append('\t').Append(Clean(m.Artist)).Append('\t')
                      .Append(Clean(m.Album)).Append('\t').Append(m.Cover ?? "").Append("\r\n");
                File.WriteAllText(MusicHistoryFile, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

        void MusicHistoryRender()
        {
            var panel = E<StackPanel>("MusicRecent");
            panel.Children.Clear();
            int shown = 0;
            foreach (var m in musicHistory)
            {
                if (m.Key == musicTrackKey && musicSes != null) continue; // the song playing now is already at the top
                panel.Children.Add(MusicRow(m));
                if (++shown == 3) break;
            }
            E<FrameworkElement>("MusicRecentEmpty").Visibility = shown == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        FrameworkElement MusicRow(MusicItem m)
        {
            var row = new Border { Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 8), BorderThickness = new Thickness(1), Tag = "glow" };
            row.SetResourceReference(Border.BackgroundProperty, "Inset");
            row.SetResourceReference(Border.BorderBrushProperty, "Line");
            row.SetResourceReference(Border.CornerRadiusProperty, "RRow");
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var cover = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(8) };
            cover.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
            var img = LoadSmall(m.Cover);
            if (img != null) { var ib = new ImageBrush(img) { Stretch = Stretch.UniformToFill }; ib.Freeze(); cover.Background = ib; }
            else cover.Child = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 };
            g.Children.Add(cover);

            var text = new StackPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            var t1 = new TextBlock { Text = m.Title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            t1.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            var t2 = new TextBlock { Text = m.Artist + "  •  " + Ago(m.When), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
            t2.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            text.Children.Add(t1); text.Children.Add(t2);
            Grid.SetColumn(text, 1);
            g.Children.Add(text);

            var btn = new Button { Content = "Find in Spotify", Padding = new Thickness(14, 7, 14, 7), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Opens this song in Spotify" };
            btn.SetResourceReference(FrameworkElement.StyleProperty, "Ghost");
            string q = m.Title + " " + m.Artist;
            btn.Click += (s, e) => MusicOpen("spotify:search:" + Uri.EscapeDataString(q), "\"" + m.Title + "\"");
            Grid.SetColumn(btn, 2);
            g.Children.Add(btn);
            row.Child = g;
            return row;
        }

        static ImageSource LoadSmall(string file)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad; // no file lock
                bi.DecodePixelWidth = 96;
                bi.UriSource = new Uri(file);
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "just now";
            if (d.TotalMinutes < 60) return (int)d.TotalMinutes + " min ago";
            if (d.TotalHours < 24) return (int)d.TotalHours + " h ago";
            return (int)d.TotalDays + " d ago";
        }

        // ------------------------------------------------------------ cover + length of a song (Deezer public API, no login)
        /// Used when Quillion runs as another account (administrator on a managed PC) and Windows hides the media session.
        void MusicTitleDetails(string song, string artist, string key)
        {
            string first = (artist ?? "").Split(new[] { ",", "&", " feat", " ft" }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).FirstOrDefault() ?? "";
            string plain = Regex.Replace(song ?? "", @"\s*[\(\[].*?[\)\]]|\s+-\s.*$", "").Trim(); // "Song (Remastered)" / "Song - Live" -> "Song"
            if (plain.Length == 0) plain = song ?? "";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                double len = 0; string album = ""; BitmapImage img = null;
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    using (var wc = new WebClient())
                    {
                        wc.Headers[HttpRequestHeader.UserAgent] = "Quillion/2.6";
                        wc.Encoding = Encoding.UTF8;
                        Match hit = null;
                        foreach (var q in new[] { "artist:\"" + first + "\" track:\"" + plain + "\"", plain + " " + first })
                        {
                            string json = wc.DownloadString("https://api.deezer.com/search/track?limit=8&q=" + Uri.EscapeDataString(q));
                            foreach (Match m in Regex.Matches(json, "\"title\":\"((?:[^\"\\\\]|\\\\.)*)\".*?\"duration\":(\\d+).*?\"artist\":\\{.*?\"name\":\"((?:[^\"\\\\]|\\\\.)*)\".*?\"album\":\\{.*?\"title\":\"((?:[^\"\\\\]|\\\\.)*)\".*?\"cover_medium\":\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Singleline))
                            {
                                string t = Norm(Regex.Unescape(m.Groups[1].Value)), ar = Norm(Regex.Unescape(m.Groups[3].Value));
                                if (ar != Norm(first) && !(ar.Length > 2 && Norm(artist).Contains(ar))) continue; // never a wrong artist
                                if (t == Norm(plain)) { hit = m; break; }                       // the exact song
                                if (hit == null && t.Contains(Norm(plain))) hit = m;           // "Other name (Song)" - keep looking for a better one
                            }
                            if (hit != null) break;
                        }
                        if (hit != null)
                        {
                            len = double.Parse(hit.Groups[2].Value);
                            album = Regex.Unescape(hit.Groups[4].Value);
                            byte[] data = wc.DownloadData(Regex.Unescape(hit.Groups[5].Value));
                            img = new BitmapImage();
                            img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad; img.DecodePixelWidth = 240; img.StreamSource = new MemoryStream(data); img.EndInit(); img.Freeze();
                        }
                    }
                }
                catch { }
                win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (musicTrackKey != key || musicSes != null) return; // the song changed meanwhile
                    if (musicTitleLen <= 0) musicTitleLen = len;
                    if (musicTitleAlbum.Length == 0) musicTitleAlbum = album;
                    if (img != null) MusicCover(img);
                    MusicPushOverlay();
                    if (E<FrameworkElement>("PageMusic").Visibility == Visibility.Visible) MusicPageUi();
                }));
            });
        }

        // ------------------------------------------------------------ artist photo (Deezer public API, no login)
        void MusicArtistPhoto(string artistField)
        {
            var pic = E<Ellipse>("MusicArtistPic");
            string a = (artistField ?? "").Split(new[] { ',', '&' }, StringSplitOptions.RemoveEmptyEntries).Length > 0
                ? artistField.Split(new[] { ',', '&' }, StringSplitOptions.RemoveEmptyEntries)[0].Trim() : "";
            artistWanted = a;
            if (a.Length == 0) { pic.Visibility = Visibility.Collapsed; return; }
            ImageSource cached;
            if (artistPics.TryGetValue(a, out cached)) { SetArtistPic(cached); return; }
            pic.Visibility = Visibility.Collapsed;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                ImageSource img = null;
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    using (var wc = new WebClient())
                    {
                        wc.Headers[HttpRequestHeader.UserAgent] = "Quillion/2.4";
                        wc.Encoding = Encoding.UTF8;
                        string json = wc.DownloadString("https://api.deezer.com/search/artist?limit=1&q=" + Uri.EscapeDataString(a));
                        var name = Regex.Match(json, "\"name\":\"((?:[^\"\\\\]|\\\\.)*)\"");
                        var url = Regex.Match(json, "\"picture_medium\":\"((?:[^\"\\\\]|\\\\.)*)\"");
                        // only use it when Deezer found exactly this artist - never a wrong face
                        if (name.Success && url.Success && Norm(Regex.Unescape(name.Groups[1].Value)) == Norm(a))
                        {
                            byte[] data = wc.DownloadData(Regex.Unescape(url.Groups[1].Value));
                            var bi = new BitmapImage();
                            bi.BeginInit();
                            bi.CacheOption = BitmapCacheOption.OnLoad;
                            bi.DecodePixelWidth = 64;
                            bi.StreamSource = new MemoryStream(data);
                            bi.EndInit();
                            bi.Freeze();
                            img = bi;
                        }
                    }
                }
                catch { }
                win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (artistPics.Count > 40) artistPics.Clear();
                    artistPics[a] = img;
                    if (artistWanted == a) SetArtistPic(img);
                }));
            });
        }

        void SetArtistPic(ImageSource img)
        {
            var pic = E<Ellipse>("MusicArtistPic");
            if (img == null) { pic.Fill = null; pic.Visibility = Visibility.Collapsed; return; }
            pic.Fill = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
            pic.Visibility = Visibility.Visible;
        }

        static string Norm(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in (s ?? "").ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
            return sb.ToString();
        }
    }
}
