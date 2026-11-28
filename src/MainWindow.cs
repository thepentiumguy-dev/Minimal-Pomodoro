using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Pomo
{
    public class MainWindow : Window
    {
        readonly TimerService svc;
        readonly App app;
        readonly FrameworkElement root;

        readonly TextBox labelBox, minutesBox;
        readonly TextBlock labelHint, dateText, todayText, emptyText;
        readonly TextBlock histDate, histTitle, statFocus, statCount, histEmpty, sessionsHeader;
        readonly WrapPanel recentPanel, legendPanel;
        readonly Panel chipPanel, sessionList;
        readonly Canvas tlCanvas, axisCanvas;
        readonly ScrollViewer timersView, historyView, stopwatchView;
        readonly Button nextBtn, swToggleBtn, swFinishBtn;
        readonly TextBox swLabelBox;
        readonly TextBlock swLabelHint, swDate;
        readonly WrapPanel swRecentPanel;

        int minutes = 25;
        bool syncing;
        DateTime histDay = DateTime.Today;
        List<Seg> daySegs = new List<Seg>();
        int tickCount;

        T Get<T>(string name) where T : class { return root.FindName(name) as T; }

        public MainWindow(TimerService svc, App app)
        {
            this.svc = svc;
            this.app = app;

            Title = "Pomo";
            Width = 404;
            Height = 690;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanMinimize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Brushes.White;
            Foreground = Palette.Ink;
            FontFamily = new FontFamily("Segoe UI");
            UseLayoutRounding = true;
            double maxH = SystemParameters.WorkArea.Height - 40;
            if (Height > maxH) Height = Math.Max(480, maxH);

            root = (FrameworkElement)Ui.Load("MainWindow.xaml");
            Content = root;

            labelBox = Get<TextBox>("LabelBox");
            minutesBox = Get<TextBox>("MinutesBox");
            labelHint = Get<TextBlock>("LabelHint");
            dateText = Get<TextBlock>("DateText");
            todayText = Get<TextBlock>("TodayText");
            emptyText = Get<TextBlock>("EmptyText");
            histDate = Get<TextBlock>("HistDate");
            histTitle = Get<TextBlock>("HistTitle");
            statFocus = Get<TextBlock>("StatFocus");
            statCount = Get<TextBlock>("StatCount");
            histEmpty = Get<TextBlock>("HistEmpty");
            sessionsHeader = Get<TextBlock>("SessionsHeader");
            recentPanel = Get<WrapPanel>("RecentPanel");
            legendPanel = Get<WrapPanel>("LegendPanel");
            chipPanel = Get<Panel>("ChipPanel");
            sessionList = Get<Panel>("SessionList");
            tlCanvas = Get<Canvas>("TimelineCanvas");
            axisCanvas = Get<Canvas>("AxisCanvas");
            timersView = Get<ScrollViewer>("TimersView");
            historyView = Get<ScrollViewer>("HistoryView");
            nextBtn = Get<Button>("NextBtn");
            stopwatchView = Get<ScrollViewer>("StopwatchView");
            swToggleBtn = Get<Button>("SwToggleBtn");
            swFinishBtn = Get<Button>("SwFinishBtn");
            swLabelBox = Get<TextBox>("SwLabelBox");
            swLabelHint = Get<TextBlock>("SwLabelHint");
            swDate = Get<TextBlock>("SwDate");
            swRecentPanel = Get<WrapPanel>("SwRecentPanel");
            Get<FrameworkElement>("SwFace").DataContext = svc.Stopwatch;
            swLabelBox.TextChanged += delegate
            {
                swLabelHint.Visibility = swLabelBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            swLabelBox.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter && !svc.Stopwatch.IsRunning)
                {
                    svc.ToggleStopwatch(swLabelBox.Text);
                    e.Handled = true;
                }
            };
            if (svc.Stopwatch.IsRunning || svc.Stopwatch.ElapsedSec > 0) swLabelBox.Text = svc.Stopwatch.Label;

            Get<ItemsControl>("TimerList").ItemsSource = svc.Timers;
            Get<FrameworkElement>("TitleBar").MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                try { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); } catch { }
            };

            root.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnClick));
            root.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                FrameworkElement fe = e.OriginalSource as FrameworkElement;
                string tag = fe == null ? null : fe.Tag as string;
                if (tag == "nav-timers") ShowView(timersView);
                else if (tag == "nav-stopwatch") ShowView(stopwatchView);
                else if (tag == "nav-history") ShowView(historyView);
            }));
            labelBox.TextChanged += delegate
            {
                labelHint.Visibility = labelBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            };
            labelBox.KeyDown += OnEnterStarts;
            minutesBox.KeyDown += OnEnterStarts;
            minutesBox.PreviewTextInput += delegate(object s, TextCompositionEventArgs e)
            {
                e.Handled = !e.Text.All(char.IsDigit);
            };
            minutesBox.TextChanged += delegate
            {
                int v;
                if (!syncing && int.TryParse(minutesBox.Text, out v)) SetMinutes(v, false);
            };
            minutesBox.LostFocus += delegate { SetMinutes(minutes, true); };
            tlCanvas.SizeChanged += delegate { LayoutTimeline(); };

            svc.Changed += OnServiceChanged;
            svc.Ticked += OnTicked;

            SetMinutes(Store.Data.LastMinutes, true);
            OnServiceChanged();
            UpdateHeader();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Native.RoundCorners(new WindowInteropHelper(this).Handle, 0x00F2E6E9);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!app.Quitting)
            {
                // closing only hides: timers keep running and the tray icon stays
                e.Cancel = true;
                Hide();
                if (!Store.Data.TrayHintShown)
                {
                    Store.Data.TrayHintShown = true;
                    Store.SaveSoon();
                    app.Notify("Pomo is still running", "Your timers keep going. Find Pomo in the system tray; right-click it to quit.");
                }
            }
            base.OnClosing(e);
        }

        // ---------- input ----------

        void OnEnterStarts(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                StartTimer();
                e.Handled = true;
            }
        }

        void OnClick(object sender, RoutedEventArgs e)
        {
            FrameworkElement fe = e.OriginalSource as FrameworkElement;
            string tag = fe == null ? null : fe.Tag as string;
            if (tag == null) return;
            TimerItem t = fe.DataContext as TimerItem;

            switch (tag)
            {
                case "min": WindowState = WindowState.Minimized; break;
                case "close": Close(); break;
                case "widget": app.ToggleWidget(); break;

                case "start": StartTimer(); break;
                case "minus": SetMinutes(minutes <= 5 ? minutes - 1 : ((minutes - 1) / 5) * 5, true); break;
                case "plus": SetMinutes((minutes / 5 + 1) * 5, true); break;
                case "dur": SetMinutes(int.Parse((string)((ContentControl)fe).Content), true); break;
                case "recent":
                    labelBox.Text = (string)((ContentControl)fe).Content;
                    labelBox.CaretIndex = labelBox.Text.Length;
                    labelBox.Focus();
                    break;

                case "swrecent":
                    if (!svc.Stopwatch.IsRunning)
                    {
                        swLabelBox.Text = (string)((ContentControl)fe).Content;
                        swLabelBox.CaretIndex = swLabelBox.Text.Length;
                        swLabelBox.Focus();
                    }
                    break;
                case "sw-toggle": svc.ToggleStopwatch(swLabelBox.Text); break;
                case "sw-finish":
                    svc.FinishStopwatch();
                    swLabelBox.Clear();
                    break;

                case "toggle": if (t != null) svc.TogglePause(t); break;
                case "add5": if (t != null) svc.AddMinutes(t, 5); break;
                case "add10": if (t != null) svc.AddMinutes(t, 10); break;
                case "add15": if (t != null) svc.AddMinutes(t, 15); break;
                case "done":
                case "delete": if (t != null) svc.Remove(t); break;

                case "prev":
                    if (histDay > DateTime.Today.AddDays(-119)) histDay = histDay.AddDays(-1);
                    RenderHistory();
                    break;
                case "next":
                    histDay = histDay.AddDays(1);
                    RenderHistory();
                    break;
            }
        }

        void SetMinutes(int value, bool writeBox)
        {
            minutes = Math.Max(1, Math.Min(600, value));
            syncing = true;
            if (writeBox) minutesBox.Text = minutes.ToString();
            string m = minutes.ToString();
            foreach (object c in chipPanel.Children)
            {
                RadioButton rb = c as RadioButton;
                if (rb != null) rb.IsChecked = (string)rb.Content == m;
            }
            syncing = false;
        }

        void StartTimer()
        {
            SetMinutes(minutes, true);
            string label = labelBox.Text.Trim();
            if (label.Length == 0) label = "Focus";
            svc.Start(label, minutes);
            Store.Data.LastMinutes = minutes;
            labelBox.Clear();
            timersView.ScrollToTop();
        }

        // ---------- timers view ----------

        void OnServiceChanged()
        {
            emptyText.Visibility = svc.Timers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            List<string> recent = svc.RecentLabels(4);
            FillRecent(recentPanel, recent, "recent");
            FillRecent(swRecentPanel, recent, "swrecent");

            // stopwatch controls
            TimerItem sw = svc.Stopwatch;
            bool started = sw.IsRunning || sw.ElapsedSec > 0;
            swToggleBtn.Content = sw.IsRunning ? "Pause" : started ? "Resume" : "Start";
            swFinishBtn.Visibility = started ? Visibility.Visible : Visibility.Collapsed;
            swLabelBox.IsReadOnly = sw.IsRunning;
            if (sw.IsRunning && swLabelBox.Text != sw.Label) swLabelBox.Text = sw.Label;

            UpdateHeader();
            if (historyView.Visibility == Visibility.Visible) RenderHistory();
        }

        void FillRecent(WrapPanel panel, List<string> labels, string tag)
        {
            panel.Children.Clear();
            foreach (string label in labels)
            {
                int ci = Store.ColorFor(label);
                Button b = new Button();
                b.Style = (Style)FindResource("PillBtn");
                b.Tag = tag;
                b.Content = label;
                b.Background = Palette.Soft(ci);
                b.Foreground = Palette.Deep(ci);
                b.FontSize = 11.5;
                b.Padding = new Thickness(10, 4, 10, 5);
                b.Margin = new Thickness(0, 0, 6, 6);
                b.MaxWidth = 150;
                panel.Children.Add(b);
            }
            panel.Visibility = labels.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void OnTicked()
        {
            if (!IsVisible) return;
            UpdateHeader();
            tickCount++;
            // keep the growing "in progress" block and the now-marker moving
            if (historyView.Visibility == Visibility.Visible && histDay == DateTime.Today && tickCount % 20 == 0)
                RenderHistory();
        }

        void UpdateHeader()
        {
            DateTime today = DateTime.Today;
            dateText.Text = today.ToString("dddd, d MMMM").ToUpper();
            swDate.Text = dateText.Text;
            double total = svc.SegmentsFor(today).Sum(s => s.Seconds);
            todayText.Text = total < 30 ? "Nothing focused yet today" : Fmt.Dur(total) + " focused today";
        }

        void ShowView(ScrollViewer show)
        {
            if (show == null || show.Visibility == Visibility.Visible) return;
            foreach (ScrollViewer v in new[] { timersView, stopwatchView, historyView })
                if (v != show) v.Visibility = Visibility.Collapsed;
            show.Visibility = Visibility.Visible;
            show.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            if (show == historyView)
            {
                histDay = DateTime.Today;
                RenderHistory();
            }
        }

        // ---------- history view ----------

        void RenderHistory()
        {
            DateTime today = DateTime.Today;
            if (histDay > today) histDay = today;
            bool isToday = histDay == today;

            histTitle.Text = isToday ? "Today" : histDay == today.AddDays(-1) ? "Yesterday" : histDay.ToString("ddd, d MMM");
            histDate.Text = histDay.ToString("dddd, d MMMM").ToUpper();
            nextBtn.IsEnabled = !isToday;

            daySegs = svc.SegmentsFor(histDay);
            statFocus.Text = Fmt.Dur(daySegs.Sum(s => s.Seconds));
            statCount.Text = daySegs.Count.ToString();
            LayoutTimeline();

            // per-label totals
            legendPanel.Children.Clear();
            foreach (var grp in daySegs.GroupBy(s => s.Label, StringComparer.OrdinalIgnoreCase)
                                       .OrderByDescending(g => g.Sum(s => s.Seconds)))
            {
                int ci = grp.First().Color;
                StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = Palette.Strong(ci), VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(Text(grp.First().Label, 11.5, Palette.Ink, FontWeights.SemiBold, new Thickness(6, 0, 0, 0), 120));
                sp.Children.Add(Text(Fmt.Dur(grp.Sum(s => s.Seconds)), 11.5, Palette.Sub, FontWeights.Normal, new Thickness(6, 0, 0, 0), 0));
                Border chip = new Border
                {
                    Background = Brushes.White,
                    CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(9, 4, 10, 5),
                    Margin = new Thickness(0, 0, 6, 6),
                    Child = sp
                };
                legendPanel.Children.Add(chip);
            }
            legendPanel.Visibility = daySegs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            // session list, newest first
            sessionList.Children.Clear();
            for (int i = daySegs.Count - 1; i >= 0; i--) sessionList.Children.Add(SessionRow(daySegs[i]));
            histEmpty.Visibility = daySegs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            sessionsHeader.Visibility = daySegs.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        UIElement SessionRow(Seg s)
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            g.Children.Add(new Border
            {
                Width = 4,
                Height = 30,
                CornerRadius = new CornerRadius(2),
                Background = Palette.Strong(s.Color),
                VerticalAlignment = VerticalAlignment.Center
            });

            StackPanel mid = new StackPanel { Margin = new Thickness(12, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            mid.Children.Add(Text(s.Label, 13.5, Palette.Ink, FontWeights.SemiBold, new Thickness(0), 0));
            string range = s.Start.ToString("t") + "  –  " + (s.Open ? "now" : s.End.ToString("t"));
            mid.Children.Add(Text(range, 11.5, Palette.Sub, FontWeights.Normal, new Thickness(0, 2, 0, 0), 0));
            Grid.SetColumn(mid, 1);
            g.Children.Add(mid);

            TextBlock dur = Text(Fmt.Dur(s.Seconds), 13, Palette.Deep(s.Color), FontWeights.SemiBold, new Thickness(0), 0);
            dur.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(dur, 2);
            g.Children.Add(dur);

            return new Border
            {
                Background = Brushes.White,
                BorderBrush = Palette.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(14, 10, 16, 10),
                Margin = new Thickness(0, 0, 0, 8),
                Child = g
            };
        }

        static TextBlock Text(string text, double size, Brush color, FontWeight weight, Thickness margin, double maxWidth)
        {
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = size,
                Foreground = color,
                FontWeight = weight,
                Margin = margin,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            if (maxWidth > 0) tb.MaxWidth = maxWidth;
            return tb;
        }

        /// <summary>Draws the day strip: hour grid, one rounded block per session, and a "now" marker.</summary>
        void LayoutTimeline()
        {
            tlCanvas.Children.Clear();
            axisCanvas.Children.Clear();
            double w = tlCanvas.ActualWidth, h = tlCanvas.ActualHeight;
            if (w <= 0 || h <= 0) return;

            DateTime day = histDay.Date;
            bool isToday = day == DateTime.Today;
            double nowH = (DateTime.Now - day).TotalHours;

            // visible hour range: fit the day's activity, never narrower than 4 hours
            double a, b;
            if (daySegs.Count == 0)
            {
                a = isToday ? Math.Floor(nowH) - 3 : 8;
                b = a + 8;
            }
            else
            {
                a = Math.Floor(daySegs.Min(s => (s.Start - day).TotalHours));
                b = Math.Ceiling(daySegs.Max(s => (s.End - day).TotalHours));
                if (isToday) b = Math.Max(b, Math.Ceiling(nowH + 0.01));
            }
            a = Math.Max(0, a);
            b = Math.Min(24, b);
            while (b - a < 4)
            {
                if (a > 0) a--;
                if (b - a < 4 && b < 24) b++;
            }
            double span = b - a;
            int step = span <= 6 ? 1 : span <= 12 ? 2 : span <= 18 ? 3 : 4;
            bool h24 = CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains("H");

            for (int hr = (int)(Math.Ceiling(a / step) * step); hr <= b; hr += step)
            {
                double x = (hr - a) / span * w;
                if (hr > a && hr < b)
                {
                    Rectangle line = new Rectangle { Width = 1, Height = h - 18, Fill = Palette.Line };
                    Canvas.SetLeft(line, Math.Round(x));
                    Canvas.SetTop(line, 9);
                    tlCanvas.Children.Add(line);
                }
                string label;
                if (h24) label = (hr % 24).ToString("00");
                else label = (hr % 12 == 0 ? 12 : hr % 12) + (hr % 24 < 12 ? " am" : " pm");
                TextBlock tb = Text(label, 10, Palette.Sub, FontWeights.Normal, new Thickness(0), 0);
                tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double lx = Math.Max(0, Math.Min(w - tb.DesiredSize.Width, x - tb.DesiredSize.Width / 2));
                Canvas.SetLeft(tb, lx);
                axisCanvas.Children.Add(tb);
            }

            foreach (Seg s in daySegs)
            {
                double x0 = ((s.Start - day).TotalHours - a) / span * w;
                double x1 = ((s.End - day).TotalHours - a) / span * w;
                double bw = Math.Max(4, x1 - x0);
                Border block = new Border
                {
                    Width = bw,
                    Height = h - 22,
                    CornerRadius = new CornerRadius(Math.Min(6, bw / 2)),
                    Background = Palette.Strong(s.Color),
                    Opacity = s.Open ? 0.75 : 1,
                    ToolTip = s.Label + "  ·  " + s.Start.ToString("t") + " – " + (s.Open ? "now" : s.End.ToString("t")) +
                              "  ·  " + Fmt.Dur(s.Seconds)
                };
                Canvas.SetLeft(block, Math.Min(x0, w - bw));
                Canvas.SetTop(block, 11);
                tlCanvas.Children.Add(block);
            }

            if (isToday && nowH >= a && nowH <= b)
            {
                double x = (nowH - a) / span * w;
                Rectangle now = new Rectangle { Width = 2, Height = h - 10, RadiusX = 1, RadiusY = 1, Fill = Palette.Ink, Opacity = 0.55 };
                Canvas.SetLeft(now, Math.Min(w - 2, x - 1));
                Canvas.SetTop(now, 5);
                tlCanvas.Children.Add(now);
            }
        }
    }
}
