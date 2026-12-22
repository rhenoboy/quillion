// Quillion - Setup.exe
// Installs Quillion for the current user (no admin needed): %LOCALAPPDATA%\Programs\Quillion,
// shortcuts in the Start menu (+ desktop), and an entry in Settings > Apps so it uninstalls cleanly.
// Switches: /S = silent install, /uninstall = remove (from Settings > Apps), add /S to remove silently.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

[assembly: AssemblyTitle("Quillion Setup")]
[assembly: AssemblyProduct("Quillion")]
[assembly: AssemblyDescription("Installer for Quillion, an open-source Windows optimizer - github.com/rhenoboy/quillion")]
[assembly: AssemblyCompany("Quillion contributors")]
[assembly: AssemblyCopyright("Copyright (c) The Quillion contributors - MIT license")]
[assembly: AssemblyVersion("4.1.0.0")]
[assembly: AssemblyFileVersion("4.1.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace PulseSetup
{
    static class Setup
    {
        public const string Name = "Quillion", Version = "4.1.0", ExeName = "Quillion.exe";
        const string UninstKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Quillion";

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", Name); } }
        public static string AppExe { get { return Path.Combine(Dir, ExeName); } }
        static string StartLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name + ".lnk"); } }
        static string DeskLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Name + ".lnk"); } }
        static string DataDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Quillion"); } }

        [STAThread]
        static int Main(string[] args)
        {
            bool silent = args.Any(a => a.Equals("/S", StringComparison.OrdinalIgnoreCase));
            try
            {
                if (args.Length > 0 && args[0].Equals("/uninstall", StringComparison.OrdinalIgnoreCase)) return Uninstall(silent);
                if (silent) { Install(true, null); return 0; }
                var app = new Application();
                return app.Run(new SetupWindow());
            }
            catch (Exception ex)
            {
                if (!silent) MessageBox.Show("Something went wrong:\n\n" + ex.Message, Name + " Setup", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }

        // ------------------------------------------------------------ install
        /// Copies Quillion + the uninstaller, makes shortcuts and the Settings > Apps entry. progress: 0..1
        public static void Install(bool desktopShortcut, Action<double, string> progress)
        {
            Action<double, string> step = progress ?? ((p, s) => { });
            step(0.1, "Closing Quillion if it is open...");
            CloseRunning();

            RemoveOldPulse();
            try { File.Delete(Path.Combine(Path.GetTempPath(), "Quillion-uninstall.exe")); } catch { } // left over from an earlier uninstall

            step(0.3, "Copying Quillion...");
            Directory.CreateDirectory(Dir);
            using (var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.exe"))
                CopyWithRetry(payload, AppExe);
            string uninst = Path.Combine(Dir, "Uninstall.exe");
            string me = Assembly.GetExecutingAssembly().Location;
            if (!string.Equals(Path.GetFullPath(me), Path.GetFullPath(uninst), StringComparison.OrdinalIgnoreCase))
                using (var self = File.OpenRead(me)) CopyWithRetry(self, uninst);

            step(0.6, "Making shortcuts...");
            Shortcut(StartLnk, AppExe);
            if (desktopShortcut) Shortcut(DeskLnk, AppExe);
            else if (File.Exists(DeskLnk)) File.Delete(DeskLnk);

            step(0.8, "Adding Quillion to Settings > Apps...");
            using (var k = Registry.CurrentUser.CreateSubKey(UninstKey))
            {
                k.SetValue("DisplayName", Name);
                k.SetValue("DisplayVersion", Version);
                k.SetValue("Publisher", "Quillion");
                k.SetValue("DisplayIcon", AppExe + ",0");
                k.SetValue("InstallLocation", Dir);
                k.SetValue("UninstallString", "\"" + uninst + "\" /uninstall");
                k.SetValue("QuietUninstallString", "\"" + uninst + "\" /uninstall /S");
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("EstimatedSize", (int)((new FileInfo(AppExe).Length + new FileInfo(uninst).Length) / 1024), RegistryValueKind.DWord);
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            step(1, "Done");
        }

        /// Before 2.4 the app was called "Pulse Optimizer": remove that copy, keep its settings (moved to the new name).
        static void RemoveOldPulse()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string oldDir = Path.Combine(local, "Programs", "Pulse Optimizer");
            foreach (var p in Process.GetProcessesByName("PulseOptimizer"))
            {
                try { p.CloseMainWindow(); if (!p.WaitForExit(3000)) { p.Kill(); p.WaitForExit(3000); } } catch { }
                finally { p.Dispose(); }
            }
            try { if (Directory.Exists(oldDir)) DeleteDir(oldDir); } catch { }
            foreach (var l in new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Pulse Optimizer.lnk"),
                                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Pulse Optimizer.lnk") })
                try { if (File.Exists(l)) File.Delete(l); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\PulseOptimizer", false); } catch { }
            string oldData = Path.Combine(local, "PulseOptimizer");
            try { if (!Directory.Exists(DataDir) && Directory.Exists(oldData)) Directory.Move(oldData, DataDir); } catch { }
        }

        static void CopyWithRetry(Stream src, string dest)
        {
            byte[] data;
            using (var ms = new MemoryStream()) { src.CopyTo(ms); data = ms.ToArray(); }
            for (int i = 0; ; i++)
            {
                try { File.WriteAllBytes(dest, data); return; }
                catch (IOException)
                {
                    if (i >= 10) throw new IOException("Quillion is still open. Close it (also when it runs as admin) and try again.");
                    Thread.Sleep(500);
                }
                catch (UnauthorizedAccessException)
                {
                    if (i >= 10) throw new IOException("Quillion is still open as admin. Close it and try again.");
                    Thread.Sleep(500);
                }
            }
        }

        /// Asks every Quillion started from the install folder to close, and ends it if it does not.
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        static void CloseRunning()
        {
            // 2.4+: ask every open Quillion to close itself - this also reaches one that runs as admin
            int exitMsg = RegisterWindowMessage("Quillion.Exit");
            if (exitMsg != 0 && Process.GetProcessesByName("Quillion").Length > 0)
            {
                PostMessage((IntPtr)0xFFFF, exitMsg, IntPtr.Zero, IntPtr.Zero);
                for (int i = 0; i < 25 && Process.GetProcessesByName("Quillion").Length > 0; i++) Thread.Sleep(200);
            }
            foreach (var p in Process.GetProcessesByName("Quillion"))
            {
                try
                {
                    string path = null;
                    try { path = p.MainModule.FileName; } catch { } // an admin Quillion can't be read - CopyWithRetry reports it
                    if (path == null || !string.Equals(Path.GetDirectoryName(path), Dir, StringComparison.OrdinalIgnoreCase)) continue;
                    p.CloseMainWindow();
                    if (!p.WaitForExit(3000)) { p.Kill(); p.WaitForExit(3000); }
                }
                catch { }
                finally { p.Dispose(); }
            }
        }

        /// .lnk via the Windows Script Host shell (part of every Windows).
        static void Shortcut(string lnkPath, string target)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            try
            {
                object lnk = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type lt = lnk.GetType();
                lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { target });
                lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(target) });
                lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { target + ",0" });
                lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "Makes your laptop faster for games" });
                lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(lnk);
            }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
        }

        public static void Launch()
        {
            Process.Start(new ProcessStartInfo(AppExe) { UseShellExecute = true, WorkingDirectory = Dir });
        }

        public static bool Installed { get { return File.Exists(AppExe); } }

        // ------------------------------------------------------------ uninstall
        static int Uninstall(bool silent)
        {
            string me = Assembly.GetExecutingAssembly().Location;
            // Windows can't delete a running exe: the copy inside the install folder hands over to a temp copy.
            if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(me)), Dir, StringComparison.OrdinalIgnoreCase))
            {
                string tmp = Path.Combine(Path.GetTempPath(), "Quillion-uninstall.exe");
                File.Copy(me, tmp, true);
                Process.Start(new ProcessStartInfo(tmp, "/uninstall" + (silent ? " /S" : "")) { UseShellExecute = false });
                return 0;
            }

            if (!silent && MessageBox.Show("Remove Quillion from this laptop?", Name, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return 0;
            bool keepData = true;
            if (!silent && Directory.Exists(DataDir))
                keepData = MessageBox.Show("Keep your Quillion settings and music history?\n\n(Choose No to remove everything.)", Name, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

            CloseRunning();
            string err = null;
            try { if (Directory.Exists(Dir)) DeleteDir(Dir); } catch (Exception ex) { err = ex.Message; }
            foreach (var l in new[] { StartLnk, DeskLnk }) try { if (File.Exists(l)) File.Delete(l); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstKey, false); } catch { }
            if (!keepData) foreach (var d in new[] { DataDir, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Name) }) try { if (Directory.Exists(d)) DeleteDir(d); } catch { }

            // The small temp copy of the uninstaller stays in the Windows temp folder: Windows' own cleanup
            // (Storage Sense / Disk Cleanup) removes it, and so does the next Quillion install. No hidden tricks.

            if (!silent)
            {
                if (err != null) MessageBox.Show("Quillion is removed, but some files are still in use:\n" + Dir + "\n\nRestart the laptop and delete that folder.", Name, MessageBoxButton.OK, MessageBoxImage.Warning);
                else MessageBox.Show("Quillion is removed.", Name, MessageBoxButton.OK, MessageBoxImage.Information);
            }
            return err == null ? 0 : 1;
        }

        static void DeleteDir(string dir)
        {
            for (int i = 0; ; i++)
            {
                try { Directory.Delete(dir, true); return; }
                catch (IOException) { if (i >= 8) throw; Thread.Sleep(500); }
                catch (UnauthorizedAccessException) { if (i >= 8) throw; Thread.Sleep(500); }
            }
        }
    }

    // ---------------------------------------------------------------- the setup window
    class SetupWindow : Window
    {
        // the colours of the website and the app: ink and one blue, flat
        static readonly Color Bg = Color.FromRgb(0x10, 0x13, 0x17), Panel = Color.FromRgb(0x18, 0x1D, 0x23), Line = Color.FromRgb(0x2A, 0x32, 0x3B),
            Accent = Color.FromRgb(0x6C, 0xB6, 0xFF), OnAccent = Color.FromRgb(0x0B, 0x10, 0x16), Muted = Color.FromRgb(0x9A, 0xA7, 0xB4);

        readonly StackPanel options, working, done;
        readonly CheckBox chkDesktop, chkOpen;
        readonly ProgressBar bar;
        readonly TextBlock status, doneText;

        public SetupWindow()
        {
            Title = Setup.Name + " Setup";
            Width = 520; SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            Icon = LoadIcon(256);

            var root = new Border
            {
                CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Line),
                Background = new SolidColorBrush(Bg), Padding = new Thickness(28, 18, 28, 26)
            };
            root.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            var main = new StackPanel();
            root.Child = main;

            // close button
            var close = new Button { Content = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right, Width = 32, Height = 28, Template = FlatTemplate(), Foreground = new SolidColorBrush(Muted), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
            close.Click += (s, e) => Close();
            main.Children.Add(close);

            // header
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 22) };
            head.Children.Add(new Image { Source = LoadIcon(64), Width = 56, Height = 56, Margin = new Thickness(0, 0, 16, 0) });
            var ht = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            ht.Children.Add(new TextBlock { Text = Setup.Name, FontSize = 24, FontWeight = FontWeights.Bold, Foreground = Brushes.White });
            ht.Children.Add(new TextBlock { Text = "Version " + Setup.Version + "  •  makes your laptop faster for games", FontSize = 13, Foreground = new SolidColorBrush(Muted) });
            head.Children.Add(ht);
            main.Children.Add(head);

            // --- options
            options = new StackPanel();
            var card = new Border { CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Panel), BorderBrush = new SolidColorBrush(Line), BorderThickness = new Thickness(1), Padding = new Thickness(16, 14, 16, 14), Margin = new Thickness(0, 0, 0, 18) };
            var cs = new StackPanel();
            cs.Children.Add(new TextBlock { Text = "Installs to", FontSize = 12, Foreground = new SolidColorBrush(Muted) });
            cs.Children.Add(new TextBlock { Text = Setup.Dir, FontSize = 13, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 12) });
            chkDesktop = Check("Put a shortcut on the desktop", true);
            chkOpen = Check("Open Quillion when it's done", true);
            cs.Children.Add(chkDesktop); cs.Children.Add(chkOpen);
            cs.Children.Add(new TextBlock { Text = "No admin password needed. You can remove Quillion any time in Settings > Apps.", FontSize = 12, Foreground = new SolidColorBrush(Muted), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
            card.Child = cs;
            options.Children.Add(card);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = Btn("Cancel", false); cancel.Click += (s, e) => Close();
            var install = Btn(Setup.Installed ? "Update" : "Install", true); install.Click += (s, e) => DoInstall();
            btns.Children.Add(cancel); btns.Children.Add(install);
            options.Children.Add(btns);
            main.Children.Add(options);

            // --- working
            working = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 8) };
            status = new TextBlock { Text = "Starting...", FontSize = 14, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 10) };
            bar = new ProgressBar { Height = 8, Maximum = 1, Foreground = new SolidColorBrush(Accent), Background = new SolidColorBrush(Panel), BorderThickness = new Thickness(0) };
            working.Children.Add(status); working.Children.Add(bar);
            main.Children.Add(working);

            // --- done
            done = new StackPanel { Visibility = Visibility.Collapsed };
            doneText = new TextBlock { FontSize = 15, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 18) };
            done.Children.Add(doneText);
            var finish = Btn("Finish", true); finish.HorizontalAlignment = HorizontalAlignment.Right;
            finish.Click += (s, e) => Close();
            done.Children.Add(finish);
            main.Children.Add(done);

            Content = root;
        }

        void DoInstall()
        {
            bool desk = chkDesktop.IsChecked == true, open = chkOpen.IsChecked == true;
            options.Visibility = Visibility.Collapsed; working.Visibility = Visibility.Visible;
            var t = new Thread(() =>
            {
                string error = null;
                try
                {
                    Setup.Install(desk, (p, s) => Dispatcher.Invoke(new Action(() => { bar.Value = p; status.Text = s; })));
                    Thread.Sleep(300);
                }
                catch (Exception ex) { error = ex.Message; }
                Dispatcher.Invoke(new Action(() =>
                {
                    working.Visibility = Visibility.Collapsed;
                    if (error != null)
                    {
                        MessageBox.Show(this, "Quillion could not be installed:\n\n" + error, Title, MessageBoxButton.OK, MessageBoxImage.Error);
                        options.Visibility = Visibility.Visible;
                        return;
                    }
                    doneText.Text = "Quillion is installed! You find it in the Start menu" + (desk ? " and on your desktop." : ".");
                    done.Visibility = Visibility.Visible;
                    if (open) { try { Setup.Launch(); } catch { } Close(); } // a declined admin prompt just means: open it later
                }));
            });
            t.IsBackground = true;
            t.Start();
        }

        // ------------------------------------------------------------ small UI helpers
        static ImageSource LoadIcon(int size)
        {
            try
            {
                var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("pulse.ico");
                var dec = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                return dec.Frames.OrderBy(f => Math.Abs(f.PixelWidth - size)).First();
            }
            catch { return null; }
        }

        static ControlTemplate FlatTemplate()
        {
            var t = new ControlTemplate(typeof(Button));
            var b = new FrameworkElementFactory(typeof(Border));
            b.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            b.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            b.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            b.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            var c = new FrameworkElementFactory(typeof(ContentPresenter));
            c.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            c.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            b.AppendChild(c);
            t.VisualTree = b;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.85));
            t.Triggers.Add(hover);
            return t;
        }

        static Button Btn(string text, bool primary)
        {
            return new Button
            {
                Content = text, Height = 40, MinWidth = 120, Padding = new Thickness(20, 0, 20, 0), Margin = new Thickness(10, 0, 0, 0),
                FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = primary ? new SolidColorBrush(OnAccent) : Brushes.White, Cursor = Cursors.Hand, Template = FlatTemplate(),
                Background = new SolidColorBrush(primary ? Accent : Panel),
                BorderBrush = new SolidColorBrush(primary ? Colors.Transparent : Line), BorderThickness = new Thickness(1)
            };
        }

        static CheckBox Check(string text, bool on)
        {
            return new CheckBox
            {
                Content = new TextBlock { Text = text, FontSize = 14, Foreground = Brushes.White, Margin = new Thickness(6, 0, 0, 0) },
                IsChecked = on, Margin = new Thickness(0, 4, 0, 4), VerticalContentAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand
            };
        }
    }
}
