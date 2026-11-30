using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace Pomo
{
    /// <summary>Pastel palette. Every label gets one colour and keeps it.</summary>
    public static class Palette
    {
        //                                   lavender   peach      mint       sky        butter     rose
        static readonly string[] soft   = { "#ECE8FD", "#FFE6DC", "#DDF5EA", "#DDEEFC", "#FCF1D2", "#FCE1EA" };
        static readonly string[] strong = { "#A99BEF", "#F5A88E", "#7FCFAE", "#84BDEE", "#E9C25F", "#EE94B4" };
        static readonly string[] deep   = { "#5B4BB5", "#B5583A", "#2F8463", "#2F6FA8", "#94701A", "#B04672" };

        public const int Count = 6;
        static readonly Brush[] softB = new Brush[Count], strongB = new Brush[Count], deepB = new Brush[Count];
        public static readonly Brush Line = Hex("#EFEDF5");
        public static readonly Brush Ink = Hex("#2D2B38");
        public static readonly Brush Sub = Hex("#9A97A8");

        static Palette()
        {
            for (int i = 0; i < Count; i++)
            {
                softB[i] = Hex(soft[i]);
                strongB[i] = Hex(strong[i]);
                deepB[i] = Hex(deep[i]);
            }
        }

        static int Wrap(int i) { return ((i % Count) + Count) % Count; }
        public static Brush Soft(int i) { return softB[Wrap(i)]; }
        public static Brush Strong(int i) { return strongB[Wrap(i)]; }
        public static Brush Deep(int i) { return deepB[Wrap(i)]; }
        public static Color SoftColor(int i) { return (Color)ColorConverter.ConvertFromString(soft[Wrap(i)]); }

        public static Brush Hex(string hex)
        {
            SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }

    public static class Fmt
    {
        public static string Clock(double seconds)
        {
            int s = (int)Math.Ceiling(seconds - 0.001);
            if (s < 0) s = 0;
            if (s >= 3600) return string.Format("{0}:{1:00}:{2:00}", s / 3600, (s / 60) % 60, s % 60);
            return string.Format("{0:00}:{1:00}", s / 60, s % 60);
        }

        public static string Elapsed(double seconds)
        {
            int s = (int)Math.Floor(Math.Max(0, seconds));
            if (s >= 3600) return string.Format("{0}:{1:00}:{2:00}", s / 3600, (s / 60) % 60, s % 60);
            return string.Format("{0:00}:{1:00}", s / 60, s % 60);
        }

        public static string Dur(double seconds)
        {
            int s = (int)Math.Round(seconds);
            if (s < 60) return s + "s";
            int m = (int)Math.Round(s / 60.0);
            if (m < 60) return m + "m";
            return (m % 60 == 0) ? (m / 60) + "h" : string.Format("{0}h {1}m", m / 60, m % 60);
        }
    }

    [DataContract]
    public class TimerItem : INotifyPropertyChanged
    {
        public const int Running = 0, Paused = 1, Finished = 2;

        [DataMember] public string Id { get; set; }
        [DataMember] public string Label { get; set; }
        [DataMember] public int State { get; set; }
        [DataMember] public long EndTicks { get; set; }        // UTC, valid while running / finished
        [DataMember] public double RemainingSec { get; set; }  // valid while paused
        [DataMember] public double SpanSec { get; set; }       // length the ring represents
        [DataMember] public long SegStartTicks { get; set; }   // UTC start of the open history segment
        [DataMember] public int ColorIndex { get; set; }
        [DataMember] public bool IsStopwatch { get; set; }     // counts up instead of down
        [DataMember] public double ElapsedSec { get; set; }    // stopwatch: time banked before the open segment

        public double ElapsedAt(DateTime utcNow)
        {
            double e = ElapsedSec;
            if (State == Running && SegStartTicks > 0) e += (utcNow.Ticks - SegStartTicks) / (double)TimeSpan.TicksPerSecond;
            return Math.Max(0, e);
        }

        public event PropertyChangedEventHandler PropertyChanged;

        string timeText = "00:00";
        string statusText = "";
        double progress;

        public string TimeText { get { return timeText; } }
        public string StatusText { get { return statusText; } }
        public double Progress { get { return progress; } }

        public bool IsRunning { get { return State == Running; } }
        public bool IsPaused { get { return State == Paused; } }
        public bool IsFinished { get { return State == Finished; } }
        public bool NotFinished { get { return State != Finished; } }

        public Brush Soft { get { return Palette.Soft(ColorIndex); } }
        public Brush Strong { get { return Palette.Strong(ColorIndex); } }
        public Brush Deep { get { return Palette.Deep(ColorIndex); } }
        public Brush CardBrush { get { return IsFinished ? Soft : Brushes.White; } }
        public Brush CardBorder { get { return IsFinished ? Soft : Palette.Line; } }
        public Brush RingTrack { get { return IsFinished ? Brushes.White : Soft; } }

        public string RingGlyph
        {
            get { return State == Running ? "" : State == Paused ? "" : ""; }
        }

        public double RemainingAt(DateTime utcNow)
        {
            if (State == Running) return Math.Max(0, (new DateTime(EndTicks, DateTimeKind.Utc) - utcNow).TotalSeconds);
            if (State == Paused) return Math.Max(0, RemainingSec);
            return 0;
        }

        /// <summary>Recomputes the display values. Returns quietly if nothing visible changed.</summary>
        public void Update(DateTime utcNow, bool force)
        {
            double rem = RemainingAt(utcNow);
            string tt = Fmt.Clock(rem);
            double pr = SpanSec > 0 ? Math.Max(0, Math.Min(1, rem / SpanSec)) : 0;
            string st;
            if (IsStopwatch)
            {
                double el = ElapsedAt(utcNow);
                tt = Fmt.Elapsed(el);
                pr = (el % 60) / 60;   // the ring sweeps once a minute
                st = State == Running ? "Running" : el > 0 ? "Paused" : "Ready";
            }
            else if (State == Running) st = "Ends " + new DateTime(EndTicks, DateTimeKind.Utc).ToLocalTime().ToString("t");
            else if (State == Paused) st = "Paused";
            else st = "Time's up";

            if (!force && tt == timeText && st == statusText && Math.Abs(pr - progress) < 0.0015) return;
            timeText = tt;
            statusText = st;
            progress = pr;
            PropertyChangedEventHandler h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(string.Empty));
        }
    }

    [DataContract]
    public class SessionData
    {
        [DataMember] public string Label { get; set; }
        [DataMember] public long StartTicks { get; set; }  // UTC
        [DataMember] public long EndTicks { get; set; }    // UTC
    }

    [DataContract]
    public class LabelColor
    {
        [DataMember] public string Label { get; set; }
        [DataMember] public int Index { get; set; }
    }

    [DataContract]
    public class AppData
    {
        [DataMember] public List<TimerItem> Timers { get; set; }
        [DataMember] public TimerItem Stopwatch { get; set; }
        [DataMember] public List<SessionData> Sessions { get; set; }
        [DataMember] public List<LabelColor> Colors { get; set; }
        [DataMember] public bool HasWidgetBounds { get; set; }
        [DataMember] public double WidgetLeft { get; set; }
        [DataMember] public double WidgetTop { get; set; }
        [DataMember] public double WidgetWidth { get; set; }
        [DataMember] public double WidgetHeight { get; set; }
        [DataMember] public bool WidgetHidden { get; set; }
        [DataMember] public bool TrayHintShown { get; set; }
        [DataMember] public int LastMinutes { get; set; }
    }

    /// <summary>JSON persistence in %AppData%\Pomo\data.json.</summary>
    public static class Store
    {
        public static AppData Data = new AppData();
        // POMO_DATA overrides the folder (used for testing without touching real data)
        public static readonly string Dir = Environment.GetEnvironmentVariable("POMO_DATA") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Pomo");
        static readonly string FilePath = Path.Combine(Dir, "data.json");
        static DispatcherTimer saveTimer;

        public static void Load()
        {
            AppData d = null;
            try
            {
                if (File.Exists(FilePath))
                {
                    using (FileStream fs = File.OpenRead(FilePath))
                        d = (AppData)new DataContractJsonSerializer(typeof(AppData)).ReadObject(fs);
                }
            }
            catch
            {
                try { File.Copy(FilePath, FilePath + ".bad", true); } catch { }
            }
            if (d == null) d = new AppData();
            if (d.Timers == null) d.Timers = new List<TimerItem>();
            if (d.Sessions == null) d.Sessions = new List<SessionData>();
            if (d.Colors == null) d.Colors = new List<LabelColor>();
            if (d.LastMinutes <= 0) d.LastMinutes = 25;

            long cutoff = DateTime.UtcNow.AddDays(-120).Ticks;
            d.Sessions.RemoveAll(s => s == null || s.EndTicks < cutoff);
            d.Timers.RemoveAll(t => t == null || string.IsNullOrEmpty(t.Label));
            Data = d;
        }

        public static void Save()
        {
            if (saveTimer != null) saveTimer.Stop();
            try
            {
                Directory.CreateDirectory(Dir);
                string tmp = FilePath + ".tmp";
                using (FileStream fs = File.Create(tmp))
                    new DataContractJsonSerializer(typeof(AppData)).WriteObject(fs, Data);
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
            }
            catch { }
        }

        public static void SaveSoon()
        {
            if (saveTimer == null)
            {
                saveTimer = new DispatcherTimer();
                saveTimer.Interval = TimeSpan.FromMilliseconds(600);
                saveTimer.Tick += delegate { Save(); };
            }
            saveTimer.Stop();
            saveTimer.Start();
        }

        public static int ColorFor(string label)
        {
            foreach (LabelColor c in Data.Colors)
                if (string.Equals(c.Label, label, StringComparison.OrdinalIgnoreCase)) return c.Index;
            LabelColor n = new LabelColor();
            n.Label = label;
            n.Index = Data.Colors.Count % Palette.Count;
            Data.Colors.Add(n);
            return n.Index;
        }
    }

    public static class Ui
    {
        static FontFamily font;

        /// <summary>Nunito, embedded in the exe; Segoe UI covers any missing characters.</summary>
        public static FontFamily Font
        {
            get
            {
                if (font == null)
                    font = new FontFamily(new Uri("pack://application:,,,/"), "./fonts/#Nunito, Segoe UI");
                return font;
            }
        }

        public static object Load(string name)
        {
            using (Stream s = typeof(Ui).Assembly.GetManifestResourceStream(name))
                return XamlReader.Load(s);
        }
    }
}
