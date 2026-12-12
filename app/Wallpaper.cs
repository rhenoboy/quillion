// Quillion - your own background behind the glass panels: a picture (still or slowly moving), a video or a GIF.
// Moving backgrounds need the graphics card (Settings › Smoothness & RAM) and stand still while you use another window or a game.
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Pulse
{
    public partial class PulseApp
    {
        const int WallVideoMb = 300, WallMoveMb = 150;
        Grid wallHost;
        Image wallImg;
        MediaElement wallVideo;
        Border wallDim;
        AnimationClock[] wallClocks;
        bool wallPaused;

        string WallPicture { get { return Path.Combine(logDir, "background.jpg"); } }
        static bool IsMovie(string f)
        {
            string e = (Path.GetExtension(f) ?? "").ToLowerInvariant();
            return e == ".mp4" || e == ".m4v" || e == ".mov" || e == ".wmv" || e == ".avi" || e == ".mkv" || e == ".gif";
        }

        void WireWallpaper()
        {
            E<Button>("BtnWallPicture").Click += (s, e) => WallPick(false);
            E<Button>("BtnWallVideo").Click += (s, e) => WallPick(true);
            E<Button>("BtnWallRemove").Click += (s, e) =>
            {
                Settings.Set("wall", null); Settings.Set("wallFile", null);
                ApplyWallpaper();
                try { File.Delete(WallPicture); } catch { }
                Log("Background removed.", "ok");
            };
            InitSlider("WallDim", "WallDimVal", "wallDim", 70, "%", () => { if (wallDim != null) wallDim.Opacity = SD("wallDim", 70) / 100.0; });
            InitToggle("WallMove", "wallMove", false, ApplyWallpaper);
            E<Button>("BtnWallGpu").Click += (s, e) =>
            {
                Settings.Set("ramBudget", Math.Max(Budget.Mb, WallNeeds()).ToString());
                RestartQuillion();
            };
            win.Activated += (s, e) => WallPause(false);
            win.Deactivated += (s, e) => WallPause(true); // another window or a game is in front: use nothing
            win.StateChanged += (s, e) => WallPause(win.WindowState == WindowState.Minimized || !win.IsActive);
            ApplyWallpaper();
        }

        void WallPick(bool movie)
        {
            string test = Environment.GetEnvironmentVariable("QUILLION_WALLFILE");
            if (test != null) { SetWallpaper(test); return; } // tests can't use the Windows file window
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = movie ? "Choose a video or GIF" : "Choose a picture",
                Filter = movie ? "Videos and GIFs|*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mkv;*.gif|All files|*.*" : "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.webp|All files|*.*"
            };
            string start = Path.Combine(DeskUser.Profile, movie ? "Videos" : "Pictures");
            if (Directory.Exists(start)) dlg.InitialDirectory = start;
            if (dlg.ShowDialog(win) == true) SetWallpaper(dlg.FileName);
        }

        void SetWallpaper(string file)
        {
            try
            {
                bool movie = IsMovie(file);
                // a small copy in Quillion's own folder: it keeps working when the original is moved, and it saves RAM
                if (!movie || Path.GetExtension(file).ToLowerInvariant() == ".gif") SaveWallCopy(file);
                else try { File.Delete(WallPicture); } catch { }
                Settings.Set("wall", movie ? "video" : "pic");
                Settings.Set("wallFile", movie ? file : null);
                ApplyWallpaper();
                Log("Background set to " + Path.GetFileName(file) + ".", "ok");
            }
            catch (Exception ex) { Log("This file can't be used as a background: " + ex.Message, "warn"); }
        }

        void SaveWallCopy(string file)
        {
            int w, turn = 0;
            using (var fs = File.OpenRead(file))
            {
                var fr = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
                w = fr.PixelWidth;
                try // photos from a phone are often stored sideways
                {
                    var md = fr.Metadata as BitmapMetadata;
                    object o = md != null ? md.GetQuery("/app1/ifd/{ushort=274}") : null;
                    if (o is ushort) turn = (ushort)o == 6 ? 90 : (ushort)o == 3 ? 180 : (ushort)o == 8 ? 270 : 0;
                }
                catch { }
            }
            var bi = new BitmapImage();
            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (w > 1920) bi.DecodePixelWidth = 1920;
            bi.UriSource = new Uri(file); bi.EndInit(); bi.Freeze();
            BitmapSource src = turn == 0 ? (BitmapSource)bi : new TransformedBitmap(bi, new RotateTransform(turn));
            var enc = new JpegBitmapEncoder { QualityLevel = 90 };
            enc.Frames.Add(BitmapFrame.Create(src));
            using (var fs = File.Create(WallPicture + ".tmp")) enc.Save(fs);
            File.Delete(WallPicture); File.Move(WallPicture + ".tmp", WallPicture);
        }

        /// How much RAM budget the chosen moving background needs (0 = none needed).
        int WallNeeds()
        {
            string kind = S("wall", "");
            return kind == "video" ? WallVideoMb : kind == "pic" && S("wallMove", "0") == "1" ? WallMoveMb : 0;
        }

        void ApplyWallpaper()
        {
            string kind = S("wall", ""), file = S("wallFile", "");
            bool moves = WallNeeds() > 0 && Budget.GpuAtStart && Budget.Mb >= WallNeeds();
            StopWallpaper();
            bool video = kind == "video" && moves && File.Exists(file), pic = !video && kind != "" && File.Exists(WallPicture);
            if (video || pic)
            {
                wallHost = new Grid { IsHitTestVisible = false, ClipToBounds = true };
                if (video) StartWallVideo(file); else StartWallPicture(moves && kind == "pic");
                wallDim = new Border { Opacity = SD("wallDim", 70) / 100.0 };
                wallDim.SetResourceReference(Border.BackgroundProperty, "Base"); // the style's own colour, so text stays readable
                wallHost.Children.Add(wallDim);
                E<Grid>("Backdrop").Children.Add(wallHost);
                wallPaused = false;
                if (!stress && !win.IsActive && win.IsLoaded) WallPause(true);
            }
            RenderWallpaper(kind, file, video || pic, moves);
        }

        void RenderWallpaper(string kind, string file, bool shown, bool moves)
        {
            E<TextBlock>("WallState").Text = kind == "" ? "Pick a picture, a video or a GIF from your PC. It stays on your PC."
                : kind == "video" && !File.Exists(file) ? "Your video is gone: " + Path.GetFileName(file) + " was moved or deleted."
                : kind == "video" ? Path.GetFileName(file) + (moves ? " - plays without sound, and stands still when you use another window." : "")
                : "Your picture" + (moves ? " moves slowly, and stands still when you use another window." : " is the background.");
            E<FrameworkElement>("WallOptions").Visibility = kind == "" ? Visibility.Collapsed : Visibility.Visible;
            E<FrameworkElement>("WallMoveRow").Visibility = kind == "pic" ? Visibility.Visible : Visibility.Collapsed;
            E<Button>("BtnWallRemove").Visibility = kind == "" ? Visibility.Collapsed : Visibility.Visible;
            int need = WallNeeds();
            E<FrameworkElement>("WallGpuRow").Visibility = need > 0 && !moves ? Visibility.Visible : Visibility.Collapsed;
            E<TextBlock>("WallGpuText").Text = "A moving background needs your graphics card and " + need + " MB RAM (now " + Budget.Name(Budget.Mb) + ").";
            E<Button>("BtnWallGpu").Content = Budget.Mb >= need ? "Restart now" : "Use " + need + " MB and restart";
        }

        void StartWallPicture(bool move)
        {
            var bi = new BitmapImage();
            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            if (!Budget.GpuAtStart) bi.DecodePixelWidth = 1280; // low-memory mode
            bi.UriSource = new Uri(WallPicture); bi.EndInit(); bi.Freeze();
            wallImg = new Image { Source = bi, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(wallImg, Budget.GpuAtStart ? BitmapScalingMode.HighQuality : BitmapScalingMode.LowQuality);
            wallHost.Children.Add(wallImg);
            if (!move) return;
            var scale = new ScaleTransform(1.06, 1.06); var shift = new TranslateTransform();
            wallImg.RenderTransformOrigin = new Point(0.5, 0.5);
            wallImg.RenderTransform = new TransformGroup { Children = { scale, shift } };
            Func<double, double, double, AnimationClock> drift = (from, to, sec) =>
            {
                var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(sec)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                return a.CreateClock();
            };
            // the picture is always at least 6% bigger than the window, so the edges never show while it drifts
            var z = drift(1.06, 1.18, 24); var x = drift(-16, 16, 31); var y = drift(10, -10, 19);
            scale.ApplyAnimationClock(ScaleTransform.ScaleXProperty, z); scale.ApplyAnimationClock(ScaleTransform.ScaleYProperty, z);
            shift.ApplyAnimationClock(TranslateTransform.XProperty, x); shift.ApplyAnimationClock(TranslateTransform.YProperty, y);
            wallClocks = new[] { z, x, y };
        }

        void StartWallVideo(string file)
        {
            var v = new MediaElement { LoadedBehavior = System.Windows.Controls.MediaState.Manual, UnloadedBehavior = System.Windows.Controls.MediaState.Manual, IsMuted = true, Volume = 0, Stretch = Stretch.UniformToFill,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            wallVideo = v;
            v.MediaEnded += (s, e) => { v.Position = TimeSpan.FromMilliseconds(1); if (!wallPaused) v.Play(); }; // again from the start
            v.MediaFailed += (s, e) =>
            {
                if (wallVideo != v) return;
                StopWallpaper();
                E<TextBlock>("WallState").Text = "Windows can't play " + Path.GetFileName(file) + ". Try an MP4 (H.264) video.";
                Log("The background video can't be played: " + e.ErrorException.Message, "warn");
            };
            wallHost.Children.Add(v);
            v.Source = new Uri(file);
            v.Play();
        }

        void WallPause(bool pause)
        {
            if (wallHost == null || pause == wallPaused || stress) return;
            wallPaused = pause;
            if (wallVideo != null) { if (pause) wallVideo.Pause(); else wallVideo.Play(); }
            if (wallClocks != null) foreach (var c in wallClocks) { if (pause) c.Controller.Pause(); else c.Controller.Resume(); }
        }

        void StopWallpaper()
        {
            if (wallVideo != null) { try { wallVideo.Stop(); wallVideo.Close(); wallVideo.Source = null; } catch { } wallVideo = null; }
            if (wallClocks != null) { foreach (var c in wallClocks) c.Controller.Remove(); wallClocks = null; }
            if (wallHost != null) { E<Grid>("Backdrop").Children.Remove(wallHost); wallHost = null; }
            wallImg = null; wallDim = null;
        }
    }
}
