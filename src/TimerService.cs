using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Threading;

namespace Pomo
{
    /// <summary>A stretch of focused time, clipped to one day, ready to draw.</summary>
    public class Seg
    {
        public string Label;
        public DateTime Start;   // local
        public DateTime End;     // local
        public bool Open;        // still running
        public int Color;
        public double Seconds { get { return (End - Start).TotalSeconds; } }
    }

    /// <summary>Owns the timers. Time is wall-clock based, so timers keep running while the window is hidden.</summary>
    public class TimerService
    {
        public readonly ObservableCollection<TimerItem> Timers;
        public readonly TimerItem Stopwatch;       // the single count-up stopwatch (not part of Timers)
        public event Action Changed;               // a timer was added / removed / changed state
        public event Action Ticked;                // roughly once a second
        public event Action<TimerItem> Finished;   // a timer ran out

        readonly DispatcherTimer tick = new DispatcherTimer();
        long lastSecond;

        public TimerService()
        {
            Timers = new ObservableCollection<TimerItem>(Store.Data.Timers);
            DateTime now = DateTime.UtcNow;
            Stopwatch = Store.Data.Stopwatch;
            if (Stopwatch == null)
            {
                Stopwatch = new TimerItem();
                Stopwatch.Id = "stopwatch";
                Stopwatch.Label = "";
                Stopwatch.State = TimerItem.Paused;
                Store.Data.Stopwatch = Stopwatch;
            }
            Stopwatch.IsStopwatch = true;
            if (Stopwatch.State == TimerItem.Finished) Stopwatch.State = TimerItem.Paused;
            Stopwatch.Update(now, true);
            foreach (TimerItem t in Timers) t.Update(now, true);
            tick.Interval = TimeSpan.FromMilliseconds(200);
            tick.Tick += delegate { OnTick(); };
        }

        public void Begin()
        {
            OnTick();
            tick.Start();
        }

        void OnTick()
        {
            DateTime now = DateTime.UtcNow;
            foreach (TimerItem t in Timers.ToList())
            {
                if (t.State == TimerItem.Running && now.Ticks >= t.EndTicks) Finish(t);
                else t.Update(now, false);
            }
            Stopwatch.Update(now, false);
            long sec = now.Ticks / TimeSpan.TicksPerSecond;
            if (sec != lastSecond)
            {
                lastSecond = sec;
                if (Ticked != null) Ticked();
            }
        }

        public TimerItem Start(string label, int minutes)
        {
            DateTime now = DateTime.UtcNow;
            TimerItem t = new TimerItem();
            t.Id = Guid.NewGuid().ToString("N");
            t.Label = label;
            t.ColorIndex = Store.ColorFor(label);
            t.State = TimerItem.Running;
            t.SpanSec = minutes * 60.0;
            t.EndTicks = now.AddMinutes(minutes).Ticks;
            t.SegStartTicks = now.Ticks;
            t.Update(now, true);
            Timers.Insert(0, t);
            Commit();
            return t;
        }

        /// <summary>Starts, pauses or resumes the stopwatch. A non-empty label replaces the current one on start.</summary>
        public void ToggleStopwatch(string label)
        {
            DateTime now = DateTime.UtcNow;
            TimerItem s = Stopwatch;
            if (s.State == TimerItem.Running)
            {
                s.ElapsedSec = s.ElapsedAt(now);
                CloseSegment(s, now);   // each running stretch is logged to history
                s.State = TimerItem.Paused;
            }
            else
            {
                if (label != null) label = label.Trim();
                if (!string.IsNullOrEmpty(label)) s.Label = label;
                if (string.IsNullOrEmpty(s.Label)) s.Label = "Stopwatch";
                s.ColorIndex = Store.ColorFor(s.Label);
                s.SegStartTicks = now.Ticks;
                s.State = TimerItem.Running;
            }
            s.Update(now, true);
            Commit();
        }

        /// <summary>Stops the stopwatch and returns it to zero. Time already tracked stays in history.</summary>
        public void FinishStopwatch()
        {
            DateTime now = DateTime.UtcNow;
            TimerItem s = Stopwatch;
            if (s.State == TimerItem.Running) CloseSegment(s, now);
            s.ElapsedSec = 0;
            s.SegStartTicks = 0;
            s.State = TimerItem.Paused;
            s.Label = "";
            s.Update(now, true);
            Commit();
        }

        public void TogglePause(TimerItem t)
        {
            if (t.IsStopwatch)
            {
                ToggleStopwatch(null);
                return;
            }
            DateTime now = DateTime.UtcNow;
            if (t.State == TimerItem.Running)
            {
                t.RemainingSec = t.RemainingAt(now);
                CloseSegment(t, now);
                t.State = TimerItem.Paused;
            }
            else if (t.State == TimerItem.Paused)
            {
                t.EndTicks = now.AddSeconds(t.RemainingSec).Ticks;
                t.SegStartTicks = now.Ticks;
                t.State = TimerItem.Running;
            }
            else return;
            t.Update(now, true);
            Commit();
        }

        /// <summary>Adds minutes. On a finished timer this restarts it under the same label.</summary>
        public void AddMinutes(TimerItem t, int minutes)
        {
            DateTime now = DateTime.UtcNow;
            double add = minutes * 60.0;
            if (t.State == TimerItem.Finished)
            {
                t.SpanSec = add;
                t.EndTicks = now.AddSeconds(add).Ticks;
                t.SegStartTicks = now.Ticks;
                t.State = TimerItem.Running;
            }
            else if (t.State == TimerItem.Running)
            {
                t.EndTicks += TimeSpan.FromSeconds(add).Ticks;
                t.SpanSec += add;
            }
            else
            {
                t.RemainingSec += add;
                t.SpanSec += add;
            }
            t.Update(now, true);
            Commit();
        }

        public void Remove(TimerItem t)
        {
            if (t.State == TimerItem.Running) CloseSegment(t, DateTime.UtcNow);
            Timers.Remove(t);
            Commit();
        }

        void Finish(TimerItem t)
        {
            CloseSegment(t, new DateTime(t.EndTicks, DateTimeKind.Utc));
            t.State = TimerItem.Finished;
            t.Update(DateTime.UtcNow, true);
            Commit();
            if (Finished != null) Finished(t);
        }

        void CloseSegment(TimerItem t, DateTime endUtc)
        {
            if (t.SegStartTicks <= 0) return;
            if ((endUtc.Ticks - t.SegStartTicks) >= TimeSpan.FromSeconds(10).Ticks)
            {
                SessionData s = new SessionData();
                s.Label = t.Label;
                s.StartTicks = t.SegStartTicks;
                s.EndTicks = endUtc.Ticks;
                Store.Data.Sessions.Add(s);
            }
            t.SegStartTicks = 0;
        }

        void Commit()
        {
            Store.Data.Timers = Timers.ToList();
            Store.SaveSoon();
            if (Changed != null) Changed();
        }

        /// <summary>Everything tracked on the given local day, including timers still running.</summary>
        public List<Seg> SegmentsFor(DateTime day)
        {
            DateTime d0 = day.Date, d1 = d0.AddDays(1), nowLocal = DateTime.Now;
            List<Seg> list = new List<Seg>();
            foreach (SessionData s in Store.Data.Sessions)
                AddClipped(list, s.Label, s.StartTicks, new DateTime(s.EndTicks, DateTimeKind.Utc).ToLocalTime(), false, d0, d1);
            foreach (TimerItem t in Timers)
                if (t.State == TimerItem.Running && t.SegStartTicks > 0)
                    AddClipped(list, t.Label, t.SegStartTicks, nowLocal, true, d0, d1);
            if (Stopwatch.State == TimerItem.Running && Stopwatch.SegStartTicks > 0)
                AddClipped(list, Stopwatch.Label, Stopwatch.SegStartTicks, nowLocal, true, d0, d1);
            list.Sort((a, b) => a.Start.CompareTo(b.Start));
            return list;
        }

        static void AddClipped(List<Seg> list, string label, long startTicksUtc, DateTime endLocal, bool open, DateTime d0, DateTime d1)
        {
            DateTime start = new DateTime(startTicksUtc, DateTimeKind.Utc).ToLocalTime();
            if (endLocal <= d0 || start >= d1) return;
            Seg g = new Seg();
            g.Label = label;
            g.Start = start < d0 ? d0 : start;
            g.End = endLocal > d1 ? d1 : endLocal;
            g.Open = open;
            g.Color = Store.ColorFor(label);
            if (g.End > g.Start) list.Add(g);
        }

        /// <summary>Most recently used labels, newest first.</summary>
        public List<string> RecentLabels(int max)
        {
            List<string> result = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (TimerItem t in Timers)
                if (seen.Add(t.Label)) result.Add(t.Label);
            for (int i = Store.Data.Sessions.Count - 1; i >= 0 && result.Count < max; i--)
            {
                string l = Store.Data.Sessions[i].Label;
                if (!string.IsNullOrEmpty(l) && seen.Add(l)) result.Add(l);
            }
            return result.Count > max ? result.GetRange(0, max) : result;
        }
    }
}
