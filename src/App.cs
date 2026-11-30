using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using D = System.Drawing;
using WF = System.Windows.Forms;

namespace Pomo
{
    public class App : Application
    {
        static EventWaitHandle showSignal;

        TimerService svc;
        MainWindow main;
        WidgetWindow widget;
        WF.NotifyIcon tray;
        WF.ToolStripMenuItem widgetItem;

        public bool Quitting { get; private set; }

        [STAThread]
        public static void Main()
        {
            bool first;
            Mutex mutex = new Mutex(true, "Pomo.SingleInstance.6f1d", out first);
            showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Pomo.Show.6f1d");
            if (!first)
            {
                showSignal.Set();   // ask the running copy to show itself
                return;
            }
            App app = new App();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.Run();
            GC.KeepAlive(mutex);
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnCrash;

            Resources["AppFont"] = Ui.Font;
            Resources.MergedDictionaries.Add((ResourceDictionary)Ui.Load("Theme.xaml"));
            Store.Load();
            svc = new TimerService();
            main = new MainWindow(svc, this);
            widget = new WidgetWindow(svc, this);
            BuildTray();

            svc.Finished += OnFinished;
            svc.Ticked += UpdateTrayText;
            svc.Changed += UpdateTrayText;

            main.Show();
            if (!Store.Data.WidgetHidden) widget.Show();
            svc.Begin();

            Thread listener = new Thread(delegate()
            {
                while (true)
                {
                    showSignal.WaitOne();
                    Dispatcher.BeginInvoke(new Action(ShowMain));
                }
            });
            listener.IsBackground = true;
            listener.Start();
        }

        void OnCrash(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(Store.Dir);
                File.AppendAllText(Path.Combine(Store.Dir, "error.log"),
                    DateTime.Now.ToString("s") + Environment.NewLine + e.Exception + Environment.NewLine + Environment.NewLine);
            }
            catch { }
            e.Handled = true;
        }

        // ---------- tray ----------

        void BuildTray()
        {
            tray = new WF.NotifyIcon();
            tray.Icon = MakeTrayIcon();
            tray.Text = "Pomo";
            tray.Visible = true;
            tray.MouseClick += delegate(object s, WF.MouseEventArgs e)
            {
                if (e.Button == WF.MouseButtons.Left) ShowMain();
            };
            tray.BalloonTipClicked += delegate { ShowMain(); };

            WF.ContextMenuStrip menu = new WF.ContextMenuStrip();
            menu.Items.Add("Open Pomo", null, delegate { ShowMain(); });
            widgetItem = new WF.ToolStripMenuItem("Floating widget", null, delegate { ToggleWidget(); });
            menu.Items.Add(widgetItem);
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add("Quit", null, delegate { Quit(); });
            menu.Opening += delegate { widgetItem.Checked = widget.IsVisible; };
            tray.ContextMenuStrip = menu;
        }

        static D.Icon MakeTrayIcon()
        {
            using (D.Bitmap bmp = new D.Bitmap(32, 32))
            {
                using (D.Graphics g = D.Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
                    g.Clear(D.Color.Transparent);
                    using (D.SolidBrush b = new D.SolidBrush(D.Color.FromArgb(169, 155, 239)))
                        g.FillEllipse(b, 1, 1, 30, 30);
                    using (D.Pen track = new D.Pen(D.Color.FromArgb(90, 255, 255, 255), 3.4f))
                        g.DrawEllipse(track, 9, 9, 14, 14);
                    using (D.Pen pen = new D.Pen(D.Color.White, 3.4f))
                    {
                        pen.StartCap = D.Drawing2D.LineCap.Round;
                        pen.EndCap = D.Drawing2D.LineCap.Round;
                        g.DrawArc(pen, 9, 9, 14, 14, -90, 250);
                    }
                }
                return D.Icon.FromHandle(bmp.GetHicon());
            }
        }

        void UpdateTrayText()
        {
            if (tray == null) return;
            string text = "Pomo";
            TimerItem t = svc.Timers.Where(x => x.IsRunning).OrderBy(x => x.EndTicks).FirstOrDefault();
            if (t != null) text = "Pomo — " + t.Label + " " + t.TimeText;
            if (text.Length > 60) text = text.Substring(0, 60);
            if (tray.Text != text) tray.Text = text;
        }

        public void Notify(string title, string text)
        {
            try { tray.ShowBalloonTip(4000, title, text, WF.ToolTipIcon.None); } catch { }
        }

        // ---------- actions ----------

        void OnFinished(TimerItem t)
        {
            widget.Alert();
            PlayChime();   // no toast here: it would land on top of the widget
        }

        static void PlayChime()
        {
            try
            {
                string media = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media");
                string[] names = { "Windows Notify Calendar.wav", "Alarm01.wav", "notify.wav" };
                foreach (string n in names)
                {
                    string p = Path.Combine(media, n);
                    if (File.Exists(p))
                    {
                        new System.Media.SoundPlayer(p).Play();
                        return;
                    }
                }
                System.Media.SystemSounds.Exclamation.Play();
            }
            catch { }
        }

        public void ShowMain()
        {
            main.Show();
            if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
            main.Activate();
        }

        public bool WidgetVisible { get { return widget != null && widget.IsVisible; } }

        public void ToggleWidget()
        {
            SetWidgetVisible(!widget.IsVisible);
        }

        public void SetWidgetVisible(bool visible)
        {
            if (visible) widget.Reveal(); else widget.Hide();
            Store.Data.WidgetHidden = !visible;
            Store.SaveSoon();
        }

        public void Quit()
        {
            Quitting = true;
            Store.Save();
            if (tray != null)
            {
                tray.Visible = false;
                tray.Dispose();
                tray = null;
            }
            Shutdown();
        }
    }
}
