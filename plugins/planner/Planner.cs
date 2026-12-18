// Quillion - planner: a simple to-do list with a day and (optionally) a time per task, grouped into
// Overdue / Today / Tomorrow / Later / No date, and a small reminder popup when a task with a time is due.
// Everything stays on this PC (settings.ini) - nothing is sent anywhere.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Pulse;
using Quillion;
using Quillion.Kit;

namespace QuillionPlanner
{
    class PlanTask
    {
        public long Id;
        public string Title;
        public DateTime? Day;      // date only
        public TimeSpan? Time;     // optional time of day
        public bool Done, Reminded;

        public DateTime? Due { get { return Day.HasValue ? Day.Value.Date + (Time ?? TimeSpan.Zero) : (DateTime?)null; } }

        const char F = '\u001f';
        public string Save()
        {
            return string.Join(F.ToString(), Id.ToString(CultureInfo.InvariantCulture), (Title ?? "").Replace(F, ' ').Replace('\u001e', ' '),
                Day.HasValue ? Day.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "",
                Time.HasValue ? Time.Value.ToString(@"hh\:mm", CultureInfo.InvariantCulture) : "", Done ? "1" : "0", Reminded ? "1" : "0");
        }

        public static PlanTask Load(string s)
        {
            var p = s.Split(F);
            if (p.Length < 6) return null;
            var t = new PlanTask { Title = p[1], Done = p[4] == "1", Reminded = p[5] == "1" };
            long.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out t.Id);
            DateTime d; if (DateTime.TryParseExact(p[2], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) t.Day = d;
            TimeSpan ts; if (TimeSpan.TryParseExact(p[3], @"hh\:mm", CultureInfo.InvariantCulture, out ts)) t.Time = ts;
            return t;
        }
    }

    /// The small reminder that slides in at the bottom right. It never steals focus from a game.
    class ReminderWindow : Window
    {
        public ReminderWindow(string title, string when, Action done)
        {
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight; Title = "Quillion reminder";
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            var stack = new StackPanel { Width = 300 };
            stack.Children.Add(new TextBlock { Text = "Reminder", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Br("#6CB6FF") });
            stack.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Br("#F3F3F6"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 2) });
            stack.Children.Add(new TextBlock { Text = when, FontSize = 12, Foreground = Br("#9BA1B0") });
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            var ok = new Button { Content = "Done", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0), Background = Br("#6CB6FF"), Foreground = Br("#0B1016"), BorderThickness = new Thickness(0), FontWeight = FontWeights.SemiBold };
            var later = new Button { Content = "Close", Padding = new Thickness(14, 6, 14, 6), Background = Br("#262A35"), Foreground = Br("#F3F3F6"), BorderThickness = new Thickness(0) };
            ok.Click += (s, e) => { done(); Close(); };
            later.Click += (s, e) => Close();
            row.Children.Add(ok); row.Children.Add(later);
            stack.Children.Add(row);
            Content = new Border { Child = stack, Padding = new Thickness(18, 14, 18, 16), CornerRadius = new CornerRadius(14), Background = Br("#F0121419"), BorderBrush = Br("#2A3440"), BorderThickness = new Thickness(1) };
            Loaded += (s, e) =>
            {
                var area = SystemParameters.WorkArea;
                Left = area.Right - ActualWidth - 16; Top = area.Bottom - ActualHeight - 16;
            };
            var close = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            close.Tick += (s, e) => { close.Stop(); if (IsVisible) Close(); };
            close.Start();
        }
        static SolidColorBrush Br(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
    }

    public partial class PlannerPlugin : KitPlugin
    {
        List<PlanTask> plan = new List<PlanTask>();
        DateTime? planDay = DateTime.Today;   // the day picked for the next new task (null = no date)
        DateTime planMade = DateTime.Today;   // the day the buttons were made for
        DispatcherTimer planTimer;

        void WirePlanner()
        {
            plan = (Settings.Get("plan") ?? "").Split(new[] { '\u001e' }, StringSplitOptions.RemoveEmptyEntries).Select(PlanTask.Load).Where(t => t != null).ToList();
            E<Button>("PlAdd").Click += (s, e) => AddTask();
            E<TextBox>("PlTitle").KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) AddTask(); };
            E<Button>("PlClearDone").Click += (s, e) => { plan.RemoveAll(t => t.Done); SavePlan(); RenderPlanner(); };
            BuildPlanDays();
            RenderPlanner();
            if (selfTest) return;
            planTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
            planTimer.Tick += (s, e) => { PlanNewDay(DateTime.Today); CheckReminders(); };
            planTimer.Start();
            CheckReminders();
        }

        /// Quillion stayed open past midnight: Today is another day now.
        void PlanNewDay(DateTime today)
        {
            if (today == planMade) return;
            if (planDay.HasValue && planDay.Value < today) planDay = today;
            planMade = today; BuildPlanDays(); RenderPlanner();
        }

        /// Day buttons for a new task: Today, Tomorrow, the next 5 weekdays and "No date".
        void BuildPlanDays()
        {
            var panel = E<WrapPanel>("PlDays");
            panel.Children.Clear();
            var days = new List<KeyValuePair<string, DateTime?>> { new KeyValuePair<string, DateTime?>("Today", DateTime.Today), new KeyValuePair<string, DateTime?>("Tomorrow", DateTime.Today.AddDays(1)) };
            for (int i = 2; i <= 6; i++) { var d = DateTime.Today.AddDays(i); days.Add(new KeyValuePair<string, DateTime?>(d.ToString("ddd d MMM", CultureInfo.GetCultureInfo("en-GB")), d)); }
            days.Add(new KeyValuePair<string, DateTime?>("No date", null));
            foreach (var kv in days)
            {
                var day = kv.Value;
                bool on = day == planDay;
                var b = new Button { Style = (Style)win.FindResource(on ? "On" : "Ghost"), Content = kv.Key, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 8) };
                b.Click += (s, e) => { planDay = day; BuildPlanDays(); };
                panel.Children.Add(b);
            }
        }

        void AddTask()
        {
            PlanNewDay(DateTime.Today);
            var box = E<TextBox>("PlTitle");
            string title = box.Text.Trim();
            if (title == "") { box.Focus(); return; }
            TimeSpan? time = null;
            string ts = E<TextBox>("PlTime").Text.Trim().Replace('.', ':');
            if (ts != "")
            {
                TimeSpan t;
                if (!TimeSpan.TryParse(ts.Contains(":") ? ts : ts + ":00", CultureInfo.InvariantCulture, out t) || t < TimeSpan.Zero || t >= TimeSpan.FromDays(1))
                { Log("Type the time like 18:30 (or leave it empty).", "warn"); return; }
                time = t;
            }
            var task = new PlanTask { Id = DateTime.UtcNow.Ticks, Title = title, Day = planDay ?? (time.HasValue ? DateTime.Today : (DateTime?)null), Time = time };
            if (task.Due.HasValue && task.Time.HasValue && task.Due.Value <= DateTime.Now) task.Reminded = true; // already past: no popup
            plan.Add(task);
            SavePlan();
            box.Text = ""; E<TextBox>("PlTime").Text = "";
            box.Focus();
            RenderPlanner();
        }

        void SavePlan() { Settings.Set("plan", string.Join("\u001e", plan.Select(t => t.Save()))); }

        void RenderPlanner()
        {
            var host = E<StackPanel>("PlGroups");
            host.Children.Clear();
            DateTime today = DateTime.Today, now = DateTime.Now;
            var open = plan.Where(t => !t.Done).ToList();
            var groups = new List<Tuple<string, string, List<PlanTask>>>
            {
                Tuple.Create("Overdue", "#FF5C5C", open.Where(t => t.Due.HasValue && (t.Day.Value.Date < today || (t.Time.HasValue && t.Due.Value < now && t.Day.Value.Date == today))).ToList()),
                Tuple.Create("Today", "#3DDC84", open.Where(t => t.Day.HasValue && t.Day.Value.Date == today && !(t.Time.HasValue && t.Due.Value < now)).ToList()),
                Tuple.Create("Tomorrow", "#22D3EE", open.Where(t => t.Day.HasValue && t.Day.Value.Date == today.AddDays(1)).ToList()),
                Tuple.Create("Later", "#8B7CFF", open.Where(t => t.Day.HasValue && t.Day.Value.Date > today.AddDays(1)).ToList()),
                Tuple.Create("No date", "#9BA1B0", open.Where(t => !t.Day.HasValue).ToList()),
            };
            foreach (var g in groups.Where(g => g.Item3.Count > 0))
                host.Children.Add(PlanGroup(g.Item1, g.Item2, g.Item3.OrderBy(t => t.Due ?? DateTime.MaxValue).ThenBy(t => t.Id).ToList()));
            var done = plan.Where(t => t.Done).OrderByDescending(t => t.Id).ToList();
            if (done.Count > 0) host.Children.Add(PlanGroup("Done", "#5F6573", done));
            E<FrameworkElement>("PlEmpty").Visibility = plan.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            E<FrameworkElement>("PlClearDone").Visibility = done.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            int todayCount = groups[0].Item3.Count + groups[1].Item3.Count;
            E<TextBlock>("PlSummary").Text = open.Count == 0 ? "Nothing planned" : todayCount + " for today" + (groups[0].Item3.Count > 0 ? " (" + groups[0].Item3.Count + " overdue)" : "") + " · " + open.Count + " open in total";
        }

        FrameworkElement PlanGroup(string name, string color, List<PlanTask> tasks)
        {
            var card = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            head.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = (Brush)new BrushConverter().ConvertFromString(color), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            head.Children.Add(new TextBlock { Text = name + "  ·  " + tasks.Count, FontWeight = FontWeights.SemiBold, Foreground = (Brush)win.FindResource("Title") });
            card.Children.Add(head);
            foreach (var t in tasks)
            {
                var task = t;
                var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var check = new CheckBox { Style = (Style)win.FindResource("Check"), IsChecked = task.Done, VerticalAlignment = VerticalAlignment.Center };
                check.Click += (s, e) => { task.Done = check.IsChecked == true; SavePlan(); RenderPlanner(); };
                row.Children.Add(check);
                var text = new StackPanel { Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
                var title = new TextBlock { Text = task.Title, TextWrapping = TextWrapping.Wrap, FontSize = 14 };
                if (task.Done) { title.TextDecorations = TextDecorations.Strikethrough; title.Foreground = (Brush)win.FindResource("SubText"); }
                text.Children.Add(title);
                string when = WhenText(task);
                if (when != "") text.Children.Add(new TextBlock { Text = when, FontSize = 11.5, Foreground = (Brush)win.FindResource("SubText"), Margin = new Thickness(0, 2, 0, 0) });
                Grid.SetColumn(text, 1); row.Children.Add(text);
                var del = new Button { Style = (Style)win.FindResource("Ghost"), Content = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), Padding = new Thickness(9, 6, 9, 6), ToolTip = "Remove", VerticalAlignment = VerticalAlignment.Center };
                del.Click += (s, e) => { plan.Remove(task); SavePlan(); RenderPlanner(); };
                Grid.SetColumn(del, 2); row.Children.Add(del);
                card.Children.Add(row);
            }
            return new Border { Style = (Style)win.FindResource("Card"), Padding = new Thickness(18, 14, 14, 12), Margin = new Thickness(0, 0, 0, 12), Child = card };
        }

        static string WhenText(PlanTask t)
        {
            if (!t.Day.HasValue) return "";
            var d = t.Day.Value.Date;
            string day = d == DateTime.Today ? "Today" : d == DateTime.Today.AddDays(1) ? "Tomorrow" : d == DateTime.Today.AddDays(-1) ? "Yesterday" : d.ToString("ddd d MMM", CultureInfo.GetCultureInfo("en-GB"));
            return day + (t.Time.HasValue ? " at " + t.Time.Value.ToString(@"hh\:mm", CultureInfo.InvariantCulture) : "");
        }

        /// Every 30 seconds: tasks with a time that is now due get one reminder popup.
        void CheckReminders()
        {
            var due = plan.Where(t => !t.Done && !t.Reminded && t.Time.HasValue && t.Due.Value <= DateTime.Now && DateTime.Now - t.Due.Value < TimeSpan.FromHours(12)).ToList();
            if (due.Count == 0) { if (page != null && page.IsVisible) RenderPlanner(); return; }
            foreach (var t in due)
            {
                var task = t;
                task.Reminded = true;
                try { new ReminderWindow(task.Title, WhenText(task), () => { task.Done = true; SavePlan(); RenderPlanner(); }).Show(); } catch { }
                Log("Reminder: " + task.Title, "info");
            }
            SavePlan();
            RenderPlanner();
        }
    }
}
