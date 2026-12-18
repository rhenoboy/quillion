// Quillion - Music: Spotify plays invisibly in the background and is controlled from Quillion.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using GsmManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using GsmSession = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using GsmStatus = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;
using RepeatMode = Windows.Media.MediaPlaybackAutoRepeatMode;

namespace Pulse
{
    public partial class PulseApp
    {
        GsmManager musicMgr;
        GsmSession musicSes;
        bool musicRequesting, musicMediaOk = Environment.GetEnvironmentVariable("QUILLION_NOMEDIA") == null /* test: act like another account */, musicRunning, musicSeekDrag, musicVolSync, musicMuted, musicPlaying, musicShuffle;
        RepeatMode musicRepeat = RepeatMode.None;
        DispatcherTimer musicTimer, musicHideTimer;
        DateTime musicHideUntil = DateTime.MinValue;
        int musicTick;
        string musicTrackKey = "";
        double musicLen;
        double musicPosBase; DateTime musicPosTime = DateTime.MinValue; // the exact song time, see MusicReadSession

        // ------------------------------------------------------------ wiring
        void WireMusic()
        {
            E<Button>("BtnMusicStart").Click += (s, e) => MusicStartHidden();
            E<Button>("BtnMusicShow").Click += (s, e) => MusicShowWindow();
            E<Button>("BtnMusicHide").Click += (s, e) =>
            {
                if (Spotify.Hide() > 0) { Log("Spotify window hidden - the music keeps playing.", "ok"); MusicSaveSpotifyRam(true); }
                else if (!Spotify.Running) Log("Spotify is not running.", "info");
                MusicSoon();
            };
            E<Button>("MusicPlay").Click += (s, e) => MusicCmd("play");
            E<Button>("MusicPrev").Click += (s, e) => MusicCmd("prev");
            E<Button>("MusicNext").Click += (s, e) => MusicCmd("next");
            E<Button>("MusicShuffle").Click += (s, e) => MusicCmd("shuffle");
            E<Button>("MusicRepeat").Click += (s, e) => MusicCmd("repeat");
            E<Button>("MiniPlay").Click += (s, e) => MusicCmd("play");
            E<Button>("MiniPrev").Click += (s, e) => MusicCmd("prev");
            E<Button>("MiniNext").Click += (s, e) => MusicCmd("next");
            E<TextBlock>("MiniText").MouseLeftButtonUp += (s, e) => E<RadioButton>("NavMusic").IsChecked = true;
            E<Button>("MusicMute").Click += (s, e) =>
            {
                if (AppVolume.Mute(Spotify.Pids(), !musicMuted)) { musicMuted = !musicMuted; MusicVolumeUi(); }
                else Log("Spotify has no sound yet - start a song first.", "info");
            };

            var seek = E<Slider>("MusicSeek");
            seek.PreviewMouseLeftButtonDown += (s, e) => musicSeekDrag = true;
            seek.PreviewMouseLeftButtonUp += (s, e) =>
            {
                musicSeekDrag = false;
                MusicSeekTo(seek.Value);
            };
            seek.ValueChanged += (s, e) => { if (musicSeekDrag) E<TextBlock>("MusicPos").Text = Clock(seek.Value); };

            var vol = E<Slider>("MusicVol");
            vol.ValueChanged += (s, e) =>
            {
                E<TextBlock>("MusicVolVal").Text = (int)Math.Round(vol.Value) + "%";
                if (musicVolSync) return;
                if (musicMuted) { AppVolume.Mute(Spotify.Pids(), false); musicMuted = false; MusicVolumeUi(); }
                AppVolume.Set(Spotify.Pids(), (float)(vol.Value / 100.0));
            };

            var box = E<TextBox>("MusicSearch");
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter) MusicSearchGo(); };
            E<Button>("BtnMusicSearch").Click += (s, e) => MusicSearchGo();

            MusicToggle("MusicKeepHidden", "musicHide", true, on => { if (on && !selfTest) Spotify.Hide(); MusicSoon(); });
            MusicToggle("MusicAuto", "musicAuto", false, null);
            MusicToggle("MusicCloseWith", "musicClose", false, null);
            MusicToggle("MusicMiniToggle", "musicMini", true, on => MusicSoon());

            // "Keep Spotify hidden": every time you come back to Quillion the Spotify window disappears again
            win.Activated += (s, e) =>
            {
                if (!selfTest && Settings.Get("musicHide") != "0" && Spotify.HiddenByPulse && Spotify.Hide() > 0) MusicSoon();
            };
            // the music timer keeps running while Quillion is minimized: the game overlay and the RAM saver need it
            win.StateChanged += (s, e) => { if (win.WindowState != WindowState.Minimized) MusicTick(); };
            WireMusicExtra();
        }

        void MusicToggle(string name, string key, bool def, Action<bool> changed)
        {
            var t = E<ToggleButton>(name);
            string v = Settings.Get(key);
            t.IsChecked = string.IsNullOrEmpty(v) ? def : v == "1";
            t.Click += (s, e) =>
            {
                bool on = t.IsChecked == true;
                Settings.Set(key, on ? "1" : "0");
                if (changed != null) changed(on);
            };
        }

        void StartMusic()
        {
            musicTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            musicTimer.Tick += (s, e) => MusicTick();
            musicTimer.Start();
            if (!selfTest && Settings.Get("musicAuto") == "1" && Spotify.Installed && !Spotify.Running) MusicStartHidden();
            MusicTick();
        }

        void MusicOnClose()
        {
            try
            {
                if (musicTimer != null) musicTimer.Stop();
                if (selfTest || !Spotify.Running) return;
                if (Settings.Get("musicClose") == "1") Spotify.Close();
                else if (Spotify.HiddenByPulse && !Spotify.WindowVisible) Spotify.Show(false); // back in the taskbar, so you can always stop it
            }
            catch { }
        }

        // ------------------------------------------------------------ actions
        void MusicStartHidden()
        {
            try
            {
                if (!Spotify.Installed)
                {
                    Process.Start(new ProcessStartInfo("https://www.spotify.com/download/windows/") { UseShellExecute = true });
                    return;
                }
                if (Spotify.Running) { Spotify.Hide(); Spotify.HiddenByPulse = true; MusicSoon(); return; }
                Spotify.Start(true);
                Spotify.HiddenByPulse = true;
                MusicHideBurst(25);
                Log("Spotify started in the background - no window, just music. Press play in Quillion.", "ok");
            }
            catch (Exception ex) { Log("Could not start Spotify: " + ex.Message, "warn"); }
        }

        /// Spotify shows its window while it loads - keep hiding it for a while.
        void MusicHideBurst(int seconds)
        {
            musicHideUntil = DateTime.Now.AddSeconds(seconds);
            if (musicHideTimer == null)
            {
                musicHideTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(120) };
                musicHideTimer.Tick += (s, e) =>
                {
                    if (DateTime.Now > musicHideUntil) { musicHideTimer.Stop(); MusicSoon(); return; }
                    Spotify.Hide();
                };
            }
            musicHideTimer.Start();
        }

        void MusicShowWindow()
        {
            try
            {
                if (musicHideTimer != null) musicHideTimer.Stop();
                if (!Spotify.Running) { if (Spotify.Installed) Spotify.Start(false); else MusicStartHidden(); return; }
                if (!Spotify.Show(true)) Spotify.Start(false); // a second start just brings the window up
            }
            catch (Exception ex) { Log("Could not open Spotify: " + ex.Message, "warn"); }
            MusicSoon();
        }

        void MusicSearchGo()
        {
            string q = E<TextBox>("MusicSearch").Text.Trim();
            if (q.Length == 0) { MusicShowWindow(); return; }
            if (!Spotify.Installed) { MusicStartHidden(); return; }
            try
            {
                if (musicHideTimer != null) musicHideTimer.Stop();
                Spotify.Open("spotify:search:" + Uri.EscapeDataString(q));
                Log("Searching Spotify for \"" + q + "\" - pick something, then come back to Quillion.", "info");
            }
            catch (Exception ex) { Log("Spotify search failed: " + ex.Message, "warn"); }
        }

        void MusicCmd(string what)
        {
            try
            {
                if (musicSes != null && MusicSessionCmd(what)) return;
                // Windows does not list Spotify as playing yet: talk to the Spotify window directly
                if (!Spotify.Running) { if (what == "play") MusicStartHidden(); return; }
                if (what == "shuffle" || what == "repeat")
                {
                    // show it right away; the helper reports what Spotify really did
                    if (what == "shuffle") musicShuffle = !musicShuffle;
                    else musicRepeat = musicRepeat == RepeatMode.None ? RepeatMode.List : musicRepeat == RepeatMode.List ? RepeatMode.Track : RepeatMode.None;
                    MusicPageUi();
                    MusicAsk(what, 0);
                    return;
                }
                int cmd = what == "play" ? Spotify.CmdPlayPause : what == "next" ? Spotify.CmdNext : what == "prev" ? Spotify.CmdPrev : 0;
                if (cmd != 0) Spotify.AppCommand(cmd);
                if (what == "play") { musicPlaying = !musicPlaying; MusicPlayGlyph(); musicTitleHold = DateTime.Now.AddSeconds(1.5); } // show it right away; the title confirms it
                else Log("Start a song first.", "info");
            }
            catch (Exception ex) { Log("Spotify did not respond: " + ex.Message, "warn"); }
            MusicSoon();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        bool MusicSessionCmd(string what)
        {
            var s = musicSes;
            Windows.Foundation.IAsyncOperation<bool> op = null;
            switch (what)
            {
                case "play":
                    op = s.TryTogglePlayPauseAsync();
                    musicPlaying = !musicPlaying; MusicPlayGlyph(); musicTitleHold = DateTime.Now.AddSeconds(1.5);
                    break;
                case "next": op = s.TrySkipNextAsync(); break;
                case "prev": op = s.TrySkipPreviousAsync(); break;
                case "shuffle": op = s.TryChangeShuffleActiveAsync(!musicShuffle); break;
                case "repeat":
                    op = s.TryChangeAutoRepeatModeAsync(musicRepeat == RepeatMode.None ? RepeatMode.List : musicRepeat == RepeatMode.List ? RepeatMode.Track : RepeatMode.None);
                    break;
            }
            if (op == null) return false;
            WinRt.Then(op, win.Dispatcher, ok => MusicSoon(), ex => MusicSoon());
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void MusicSeekTo(double sec)
        {
            var s = musicSes;
            if (s == null) { if (musicHelperOk) { MusicTitleSetPos(sec); MusicAsk("seek", sec); } return; }
            try { WinRt.Then(s.TryChangePlaybackPositionAsync((long)(sec * 10000000)), win.Dispatcher, ok => MusicSoon()); }
            catch { }
        }

        DispatcherTimer musicSoonTimer;
        void MusicSoon()
        {
            if (musicSoonTimer == null)
            {
                musicSoonTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(350) };
                musicSoonTimer.Tick += (s, e) => { musicSoonTimer.Stop(); MusicTick(); };
            }
            musicSoonTimer.Stop();
            musicSoonTimer.Start();
        }

        // ------------------------------------------------------------ state
        void MusicTick()
        {
            musicTick++;
            bool page = E<FrameworkElement>("PageMusic").Visibility == Visibility.Visible;
            try { if (musicMediaOk) MusicReadSession(); }
            catch (TypeLoadException) { musicMediaOk = false; musicSes = null; }    // Windows without media controls
            catch (FileNotFoundException) { musicMediaOk = false; musicSes = null; }
            catch { musicSes = null; }

            // checking for the Spotify process is only needed when Windows shows no Spotify session
            if (musicSes != null) musicRunning = true;
            else if (page || musicTick % 4 == 1) musicRunning = Spotify.Running;

            if (musicSes == null && musicRunning) MusicFromTitle(); else if (musicSes != null) musicTitleSong = null;
            MusicSaveSpotifyRam(false);
            MusicPushOverlay();
            PlugMusicTick();

            bool chip = (musicSes != null || musicTitleSong != null) && Settings.Get("musicMini") != "0";
            E<FrameworkElement>("MiniPlayer").Visibility = chip ? Visibility.Visible : Visibility.Collapsed;
            HomeMusicUi();
            if (!page && !chip) return;
            if (page) MusicPageUi();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void MusicReadSession()
        {
            if (musicMgr == null)
            {
                if (!musicRequesting)
                {
                    musicRequesting = true;
                    WinRt.Then(GsmManager.RequestAsync(), win.Dispatcher,
                        m => { musicMgr = m; musicRequesting = false; MusicTick(); },
                        ex => { musicMediaOk = false; });
                }
                return;
            }
            GsmSession found = null;
            foreach (var s in musicMgr.GetSessions())
                if (s.SourceAppUserModelId != null && s.SourceAppUserModelId.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0) { found = s; break; }
            musicSes = found;
            if (found == null) { if (musicTrackKey != "" && musicTitleSong == null) { musicTrackKey = ""; MusicCover(null); } return; }
            musicTitleKey = "";

            var pb = found.GetPlaybackInfo();
            if (DateTime.Now >= musicTitleHold) musicPlaying = pb.PlaybackStatus == GsmStatus.Playing; // right after a click, trust the click
            musicShuffle = pb.IsShuffleActive.HasValue && pb.IsShuffleActive.Value;
            musicRepeat = pb.AutoRepeatMode.HasValue ? pb.AutoRepeatMode.Value : RepeatMode.None;

            var tl = found.GetTimelineProperties();
            musicLen = Math.Max(0, (tl.EndTime - tl.StartTime).TotalSeconds);
            double pos = tl.Position.TotalSeconds;
            if (musicPlaying && tl.LastUpdatedTime.Year > 2000) pos += Math.Max(0, (DateTimeOffset.Now - tl.LastUpdatedTime).TotalSeconds);
            pos = Math.Min(pos, musicLen);
            musicPosBase = pos; musicPosTime = DateTime.Now;

            if (!musicSeekDrag)
            {
                var seek = E<Slider>("MusicSeek");
                seek.Maximum = Math.Max(1, musicLen);
                seek.Value = pos;
                E<TextBlock>("MusicPos").Text = Clock(pos);
            }
            E<TextBlock>("MusicLen").Text = Clock(musicLen);
            MusicPlayGlyph();

            WinRt.Then(found.TryGetMediaPropertiesAsync(), win.Dispatcher, p =>
            {
                if (p == null) return;
                string key = p.Title + "\u0001" + p.Artist;
                E<TextBlock>("MusicTitle").Text = string.IsNullOrEmpty(p.Title) ? "Spotify" : p.Title;
                E<TextBlock>("MusicArtist").Text = p.Artist + (string.IsNullOrEmpty(p.AlbumTitle) ? "" : "  •  " + p.AlbumTitle);
                E<TextBlock>("MiniText").Text = p.Title + (string.IsNullOrEmpty(p.Artist) ? "" : "  •  " + p.Artist);
                if (key != musicTrackKey)
                {
                    musicTrackKey = key;
                    MusicTrackChanged(p.Title, p.Artist, p.AlbumTitle);
                    MusicLoadCover(p.Thumbnail);
                }
            });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void MusicLoadCover(Windows.Storage.Streams.IRandomAccessStreamReference r)
        {
            if (r == null) { MusicCover(null); return; }
            WinRt.Then(r.OpenReadAsync(), win.Dispatcher, st =>
            {
                var reader = new Windows.Storage.Streams.DataReader(st);
                uint size = (uint)Math.Min(st.Size, 8L * 1024 * 1024);
                WinRt.Then(reader.LoadAsync(size), win.Dispatcher, n =>
                {
                    try
                    {
                        var buf = new byte[n];
                        reader.ReadBytes(buf);
                        var bi = new BitmapImage();
                        bi.BeginInit();
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.DecodePixelWidth = 240; // small and sharp - keeps RAM low
                        bi.StreamSource = new MemoryStream(buf);
                        bi.EndInit();
                        bi.Freeze();
                        MusicCover(bi);
                    }
                    catch { MusicCover(null); }
                    finally { reader.Dispose(); st.Dispose(); }
                }, ex => { reader.Dispose(); st.Dispose(); });
            }, ex => MusicCover(null));
        }

        void MusicCover(ImageSource img)
        {
            Brush b = null;
            if (img != null) { var ib = new ImageBrush(img) { Stretch = Stretch.UniformToFill }; ib.Freeze(); b = ib; }
            E<Border>("MusicCover").Background = b;
            E<Border>("MusicCover").BorderThickness = new Thickness(b == null ? 0 : 1);
            E<Border>("MiniCover").Background = b ?? (Brush)win.FindResource("AccentSoft");
            if (!ReferenceEquals(img, musicCoverImg)) MusicCoverArrived(img as BitmapSource);
        }

        // ---- no media session (Quillion runs as another account): read the song from the Spotify window title
        string musicTitleSong, musicTitleLast;
        DateTime musicTitleHold;

        void MusicFromTitle()
        {
            bool playing;
            string t = Spotify.NowPlayingTitle(out playing);
            if (t != null) musicTitleLast = t;
            if (DateTime.Now >= musicTitleHold) musicPlaying = playing;
            musicTitleSong = musicTitleLast; // paused: keep showing the last song
            if (musicTitleSong == null) return;
            int i = musicTitleSong.IndexOf(" - ", StringComparison.Ordinal);
            string artist = musicTitleSong.Substring(0, i), song = musicTitleSong.Substring(i + 3);
            E<TextBlock>("MiniText").Text = song + "  •  " + artist;
            E<TextBlock>("MusicTitle").Text = song;
            E<TextBlock>("MusicArtist").Text = artist + (musicTitleAlbum.Length > 0 ? "  •  " + musicTitleAlbum : "");
            MusicPlayGlyph();

            // Windows gives another account no cover or song time: Deezer knows the cover and the length,
            // and the time runs from the moment this song started (paused time does not count)
            string key = song + "\u0001" + artist;
            var now = DateTime.Now;
            if (key != musicTitleKey)
            {
                musicTitleStartKnown = musicTitleKey != ""; // Quillion just opened: the song was already playing
                musicTitleKey = musicTrackKey = key;
                musicTitleStart = now; musicTitlePaused = 0; musicTitleLen = 0; musicTitleAlbum = "";
                musicTitlePausedAt = musicPlaying ? DateTime.MinValue : now;
                MusicCover(null);
                MusicTrackChanged(song, artist, "");
                // ask Spotify itself for the cover and the exact time; Deezer is the backup
                if (selfTest) MusicTitleDetails(song, artist, key); else MusicAsk("look", 0);
            }
            if (!musicPlaying && musicTitlePausedAt == DateTime.MinValue) musicTitlePausedAt = now;
            else if (musicPlaying && musicTitlePausedAt != DateTime.MinValue) { musicTitlePaused += (now - musicTitlePausedAt).TotalSeconds; musicTitlePausedAt = DateTime.MinValue; }
        }

        string musicTitleKey = "", musicTitleAlbum = "";
        DateTime musicTitleStart, musicTitlePausedAt = DateTime.MinValue;
        double musicTitlePaused, musicTitleLen;
        bool musicTitleStartKnown;

        // ---- shuffle, repeat, seek, cover and exact time through the helper (see MediaHelper.cs)
        bool musicHelperOk;
        int musicAskNr, musicLookTries;

        void MusicAsk(string cmd, double value)
        {
            int nr = ++musicAskNr;
            string key = musicTitleKey;
            MediaHelper.Ask(cmd, value, win.Dispatcher, (st, why) =>
            {
                if (musicSes != null) return;
                if (st == null)
                {
                    if (cmd != "look" && cmd != "time") Log("Spotify did not respond: " + why, "warn");
                    else if (key == musicTitleKey) MusicHelperDeezer(key);
                    if (nr == musicAskNr && cmd != "look" && cmd != "time") MusicAsk("look", 0);
                    return;
                }
                musicHelperOk = true;
                if (nr != musicAskNr && cmd != "look") return; // clicked again meanwhile: the last answer counts
                musicShuffle = st.Shuffle;
                musicRepeat = (RepeatMode)st.Repeat;
                string now = st.Title + "\u0001" + st.Artist;
                bool same = key == musicTitleKey && (now == key || key.StartsWith(st.Title + "\u0001", StringComparison.Ordinal));
                if (same)
                {
                    musicLookTries = 0;
                    if (st.Len > 0) { musicTitleLen = st.Len; MusicTitleSetPos(st.PosNow); }
                    if (st.Album.Length > 0) musicTitleAlbum = st.Album;
                    if (cmd == "look") { var img = CoverFrom(st.Cover); if (img != null) MusicCover(img); else MusicHelperDeezer(key); }
                }
                else if (cmd == "look" && key == musicTitleKey)
                {
                    // Spotify reported the previous song: look again in a moment
                    if (++musicLookTries > 3) { musicLookTries = 0; MusicHelperDeezer(key); }
                    else { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; t.Tick += (s, e) => { t.Stop(); if (key == musicTitleKey) MusicAsk("look", 0); }; t.Start(); }
                }
                if (E<FrameworkElement>("PageMusic").Visibility == Visibility.Visible) MusicPageUi();
            });
        }

        void MusicHelperDeezer(string key)
        {
            int i = key.IndexOf('\u0001');
            if (i > 0) MusicTitleDetails(key.Substring(0, i), key.Substring(i + 1), key);
        }

        void MusicTitleSetPos(double sec)
        {
            musicTitleStart = DateTime.Now.AddSeconds(-sec); musicTitlePaused = 0; musicTitleStartKnown = true;
            musicTitlePausedAt = musicPlaying ? DateTime.MinValue : DateTime.Now;
        }

        static BitmapImage CoverFrom(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 240; bi.StreamSource = new MemoryStream(data); bi.EndInit(); bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        double MusicTitlePos()
        {
            var now = DateTime.Now;
            double pos = (now - musicTitleStart).TotalSeconds - musicTitlePaused
                - (musicTitlePausedAt == DateTime.MinValue ? 0 : (now - musicTitlePausedAt).TotalSeconds);
            return Math.Max(0, musicTitleLen > 0 ? Math.Min(pos, musicTitleLen) : pos);
        }

        void MusicPlayGlyph()
        {
            string g = musicPlaying ? "" : "";
            E<Button>("MusicPlay").Content = g;
            E<Button>("MiniPlay").Content = g;
        }

        void MusicPageUi()
        {
            bool installed = Spotify.Installed;
            bool hasSes = musicSes != null;
            var start = E<Button>("BtnMusicStart");
            var dot = E<Ellipse>("MusicDot");
            if (!installed)
            {
                E<TextBlock>("MusicKicker").Text = "SPOTIFY";
                E<TextBlock>("MusicTitle").Text = "Spotify is not installed";
                E<TextBlock>("MusicArtist").Text = "Install the Spotify app, then Quillion can play it in the background.";
                start.Content = "Get Spotify"; start.Visibility = Visibility.Visible;
                dot.Fill = (Brush)win.FindResource("Muted");
            }
            else if (!musicRunning)
            {
                E<TextBlock>("MusicKicker").Text = "Spotify is off";
                E<TextBlock>("MusicTitle").Text = "Music without the Spotify window";
                E<TextBlock>("MusicArtist").Text = "Start Spotify in the background. No window, just music.";
                start.Content = "Start Spotify (hidden)"; start.Visibility = Visibility.Visible;
                dot.Fill = (Brush)win.FindResource("Muted");
            }
            else if (!hasSes && musicTitleSong != null)
            {
                E<TextBlock>("MusicKicker").Text = musicPlaying ? "Now playing" : "Paused";
                start.Visibility = Visibility.Collapsed;
                dot.Fill = Brush(musicPlaying ? "#1DB954" : "#F5A524");
            }
            else if (!hasSes)
            {
                E<TextBlock>("MusicKicker").Text = "Spotify is ready";
                E<TextBlock>("MusicTitle").Text = "Press play";
                E<TextBlock>("MusicArtist").Text = "Continue where you left off, or search for music below.";
                start.Visibility = Visibility.Collapsed;
                dot.Fill = Brush("#F5A524");
            }
            else
            {
                E<TextBlock>("MusicKicker").Text = musicPlaying ? "Now playing" : "Paused";
                start.Visibility = Visibility.Collapsed;
                dot.Fill = Brush(musicPlaying ? "#1DB954" : "#F5A524");
            }
            if (!hasSes)
            {
                var seek = E<Slider>("MusicSeek");
                if (musicTitleSong != null)
                {
                    double pos = MusicTitlePos();
                    seek.Maximum = Math.Max(1, musicTitleLen);
                    if (!musicSeekDrag)
                    {
                        seek.Value = musicTitleStartKnown && musicTitleLen > 0 ? pos : 0;
                        E<TextBlock>("MusicPos").Text = musicTitleStartKnown ? Clock(pos) : "--:--";
                    }
                    E<TextBlock>("MusicLen").Text = musicTitleLen > 0 ? Clock(musicTitleLen) : "--:--";
                }
                else { seek.Value = 0; E<TextBlock>("MusicPos").Text = "0:00"; E<TextBlock>("MusicLen").Text = "0:00"; musicPlaying = false; }
                MusicPlayGlyph();
                if (musicTrackKey == "") MusicCover(null);
            }
            E<FrameworkElement>("MusicControls").IsEnabled = installed && musicRunning;
            E<Button>("MusicShuffle").IsEnabled = E<Button>("MusicRepeat").IsEnabled = E<Slider>("MusicSeek").IsEnabled = hasSes || musicHelperOk && musicTitleSong != null;
            bool helper = musicHelperOk && musicTitleSong != null;
            MusicAccent(E<Button>("MusicShuffle"), (hasSes || helper) && musicShuffle);
            var rep = E<Button>("MusicRepeat");
            rep.Content = musicRepeat == RepeatMode.Track ? "" : "";
            MusicAccent(rep, (hasSes || helper) && musicRepeat != RepeatMode.None);

            if (musicTick % 2 == 1 || !hasSes)
            {
                bool vis = musicRunning && Spotify.WindowVisible;
                E<TextBlock>("MusicWinState").Text = !musicRunning ? "Spotify is not running."
                    : vis ? "Visible - the Spotify window is open. Hide it and the music keeps playing."
                    : "Hidden - Spotify plays in the background without a window.";
                E<Button>("BtnMusicHide").IsEnabled = vis;
            }
            if (musicTick % 3 == 1 && musicRunning) MusicVolumeUi();
            if (musicTick % 5 == 1) MusicRamUi();
        }

        void MusicAccent(Button b, bool on)
        {
            if (on) b.Foreground = (Brush)win.FindResource("Accent"); else b.ClearValue(Control.ForegroundProperty);
        }

        void MusicVolumeUi()
        {
            bool muted;
            float v = AppVolume.Get(Spotify.Pids(), out muted);
            musicMuted = muted;
            E<Button>("MusicMute").Content = muted ? "" : "";
            MusicAccent(E<Button>("MusicMute"), muted);
            if (v < 0 || Mouse.LeftButton == MouseButtonState.Pressed) return;
            musicVolSync = true;
            E<Slider>("MusicVol").Value = Math.Round(v * 100);
            musicVolSync = false;
        }

        static string Clock(double sec)
        {
            if (double.IsNaN(sec) || sec < 0) sec = 0;
            int s = (int)sec;
            return s / 60 + ":" + (s % 60).ToString("00");
        }
    }
}
