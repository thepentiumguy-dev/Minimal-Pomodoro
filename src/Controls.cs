using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace Pomo
{
    /// <summary>Circular progress ring with rounded ends. Progress 1 = full circle.</summary>
    public class ProgressRing : FrameworkElement
    {
        public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
            "Progress", typeof(double), typeof(ProgressRing),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
            "Stroke", typeof(Brush), typeof(ProgressRing),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
            "Track", typeof(Brush), typeof(ProgressRing),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
            "Thickness", typeof(double), typeof(ProgressRing),
            new FrameworkPropertyMetadata(4.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public double Progress { get { return (double)GetValue(ProgressProperty); } set { SetValue(ProgressProperty, value); } }
        public Brush Stroke { get { return (Brush)GetValue(StrokeProperty); } set { SetValue(StrokeProperty, value); } }
        public Brush Track { get { return (Brush)GetValue(TrackProperty); } set { SetValue(TrackProperty, value); } }
        public double Thickness { get { return (double)GetValue(ThicknessProperty); } set { SetValue(ThicknessProperty, value); } }

        protected override void OnRender(DrawingContext dc)
        {
            double th = Thickness;
            double r = Math.Min(ActualWidth, ActualHeight) / 2 - th / 2;
            if (r <= 0) return;
            Point c = new Point(ActualWidth / 2, ActualHeight / 2);

            if (Track != null) dc.DrawEllipse(null, new Pen(Track, th), c, r, r);

            double p = Progress;
            if (double.IsNaN(p) || p <= 0.0005 || Stroke == null) return;
            Pen pen = new Pen(Stroke, th);
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
            if (p >= 0.9995)
            {
                dc.DrawEllipse(null, pen, c, r, r);
                return;
            }

            double ang = p * 2 * Math.PI;
            Point start = new Point(c.X, c.Y - r);
            Point end = new Point(c.X + r * Math.Sin(ang), c.Y - r * Math.Cos(ang));
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(start, false, false);
                ctx.ArcTo(end, new Size(r, r), 0, ang > Math.PI, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }
    }

    internal static class Native
    {
        public const int WM_NCHITTEST = 0x0084;
        public const int GWL_EXSTYLE = -20;
        public const long WS_EX_TOOLWINDOW = 0x00000080L;
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        const int DWMWA_BORDER_COLOR = 34;

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        public static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        public static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

        /// <summary>Asks Windows 11 for rounded corners (and the shadow that comes with them).</summary>
        public static void RoundCorners(IntPtr hwnd, int colorRef)
        {
            try
            {
                int round = 2;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref colorRef, sizeof(int));
            }
            catch { }
        }
    }
}
