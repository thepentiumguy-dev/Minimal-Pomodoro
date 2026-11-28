using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Pomo
{
    /// <summary>Always-on-top, draggable, resizable mini timer. Turns into the alert when a timer runs out.</summary>
    public class WidgetWindow : Window
    {
        const double Shadow = 12;   // transparent margin around the card (holds the shadow)
        const double Grip = 19;     // resize zone measured from the window edge

        readonly TimerService svc;
        readonly App app;
        readonly FrameworkElement root;
        readonly FrameworkElement normalPanel, alertPanel, emptyPanel, hoverBtns;
        readonly TextBlock moreText;
        readonly SolidColorBrush cardBrush = new SolidColorBrush(Colors.White);
        TimerItem pulsing;
        bool ready;

        public WidgetWindow(TimerService svc, App app)
        {
            this.svc = svc;
            this.app = app;

            Title = "Pomo widget";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanResize;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            MinWidth = 180;
            MinHeight = 86;
            FontFamily = new FontFamily("Segoe UI");
            Foreground = Palette.Ink;
            UseLayoutRounding = true;

            root = (FrameworkElement)Ui.Load("WidgetWindow.xaml");
            Content = root;
            normalPanel = (FrameworkElement)root.FindName("NormalPanel");
            alertPanel = (FrameworkElement)root.FindName("AlertPanel");
            emptyPanel = (FrameworkElement)root.FindName("EmptyPanel");
            hoverBtns = (FrameworkElement)root.FindName("HoverBtns");
            moreText = (TextBlock)root.FindName("MoreText");
            ((Border)root.FindName("Card")).Background = cardBrush;

            AppData d = Store.Data;
            if (d.HasWidgetBounds && d.WidgetWidth >= MinWidth && d.WidgetHeight >= MinHeight)
            {
                Left = d.WidgetLeft; Top = d.WidgetTop; Width = d.WidgetWidth; Height = d.WidgetHeight;
            }
            else
            {
                Width = 272; Height = 116;
                Rect wa = SystemParameters.WorkArea;
                Left = wa.Right - Width - 16;
                Top = wa.Bottom - Height - 16;
            }
            WindowStartupLocation = WindowStartupLocation.Manual;

            root.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnClick));
            MouseLeftButtonDown += OnMouseDown;
            MouseEnter += delegate { FadeHover(1); };
            MouseLeave += delegate { FadeHover(0); };
            LocationChanged += delegate { SaveBounds(); };
            SizeChanged += delegate { SaveBounds(); };
            svc.Changed += Refresh;
            Refresh();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            // keep the widget out of Alt+Tab
            long ex = Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE).ToInt64();
            Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TOOLWINDOW));
            HwndSource.FromHwnd(hwnd).AddHook(WndProc);
            EnsureOnScreen();
            ready = true;
        }

        /// <summary>Lets the edges and corners of the borderless window resize it.</summary>
        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != Native.WM_NCHITTEST) return IntPtr.Zero;
            long lp = lParam.ToInt64();
            Point p;
            try { p = PointFromScreen(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF))); }
            catch { return IntPtr.Zero; }

            bool l = p.X < Grip, r = p.X > ActualWidth - Grip, t = p.Y < Grip, b = p.Y > ActualHeight - Grip;
            int code = 0;
            if (t && l) code = 13; else if (t && r) code = 14;
            else if (b && l) code = 16; else if (b && r) code = 17;
            else if (l) code = 10; else if (r) code = 11;
            else if (t) code = 12; else if (b) code = 15;
            if (code == 0) return IntPtr.Zero;
            handled = true;
            return new IntPtr(code);
        }

        void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                app.ShowMain();
                return;
            }
            try { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); } catch { }
        }

        void OnClick(object sender, RoutedEventArgs e)
        {
            FrameworkElement fe = e.OriginalSource as FrameworkElement;
            string tag = fe == null ? null : fe.Tag as string;
            if (tag == null) return;
            TimerItem t = DataContext as TimerItem;
            switch (tag)
            {
                case "open": app.ShowMain(); break;
                case "hide": app.SetWidgetVisible(false); break;
                case "toggle": if (t != null) svc.TogglePause(t); break;
                case "add5": if (t != null) svc.AddMinutes(t, 5); break;
                case "add10": if (t != null) svc.AddMinutes(t, 10); break;
                case "add15": if (t != null) svc.AddMinutes(t, 15); break;
                case "done": if (t != null) svc.Remove(t); break;
            }
        }

        /// <summary>Picks what to show: a finished timer first, then the one ending soonest, then a paused one.</summary>
        public void Refresh()
        {
            TimerItem alert = svc.Timers.Where(t => t.IsFinished).OrderBy(t => t.EndTicks).FirstOrDefault();
            TimerItem cur = alert;
            if (cur == null) cur = svc.Timers.Where(t => t.IsRunning).OrderBy(t => t.EndTicks).FirstOrDefault();
            TimerItem sw = svc.Stopwatch;
            bool swActive = sw.IsRunning || sw.ElapsedSec > 0;
            if (cur == null && sw.IsRunning) cur = sw;
            if (cur == null) cur = svc.Timers.FirstOrDefault(t => t.IsPaused);
            if (cur == null && swActive) cur = sw;

            DataContext = cur;
            alertPanel.Visibility = alert != null ? Visibility.Visible : Visibility.Collapsed;
            normalPanel.Visibility = cur != null && alert == null ? Visibility.Visible : Visibility.Collapsed;
            emptyPanel.Visibility = cur == null ? Visibility.Visible : Visibility.Collapsed;

            int others = svc.Timers.Count(t => !t.IsFinished) + (swActive ? 1 : 0) - 1;
            moreText.Text = others > 0 ? "+" + others : "";

            if (!ReferenceEquals(alert, pulsing))
            {
                pulsing = alert;
                if (alert != null)
                {
                    ColorAnimation a = new ColorAnimation(Colors.White, Palette.SoftColor(alert.ColorIndex), TimeSpan.FromMilliseconds(850));
                    a.AutoReverse = true;
                    a.RepeatBehavior = RepeatBehavior.Forever;
                    a.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
                    cardBrush.BeginAnimation(SolidColorBrush.ColorProperty, a);
                }
                else
                {
                    cardBrush.BeginAnimation(SolidColorBrush.ColorProperty, null);
                    cardBrush.Color = Colors.White;
                }
            }
        }

        /// <summary>Brings the widget onto the screen, above everything, without stealing keyboard focus.</summary>
        public void Alert()
        {
            Refresh();
            Reveal();
            Store.Data.WidgetHidden = false;
        }

        public void Reveal()
        {
            if (!IsVisible) Show();
            EnsureOnScreen();
            Topmost = false;
            Topmost = true;
        }

        void EnsureOnScreen()
        {
            double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
            double vr = vl + SystemParameters.VirtualScreenWidth, vb = vt + SystemParameters.VirtualScreenHeight;
            if (Left + Width > vr) Left = vr - Width;
            if (Top + Height > vb) Top = vb - Height;
            if (Left < vl) Left = vl;
            if (Top < vt) Top = vt;
        }

        void FadeHover(double to)
        {
            hoverBtns.BeginAnimation(OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(140)));
        }

        void SaveBounds()
        {
            if (!ready || !IsVisible || WindowState != WindowState.Normal) return;
            AppData d = Store.Data;
            d.HasWidgetBounds = true;
            d.WidgetLeft = Left; d.WidgetTop = Top; d.WidgetWidth = ActualWidth; d.WidgetHeight = ActualHeight;
            Store.SaveSoon();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!app.Quitting)
            {
                e.Cancel = true;
                app.SetWidgetVisible(false);
            }
            base.OnClosing(e);
        }
    }
}
