using System;
using System.Collections.Generic;
using System.Threading;

namespace Khub
{
    /// One source of readings with a thread of its own. A driver that does not answer holds up only its own values:
    /// the others go on, and an old value is never shown as if it were new.
    internal class SourceLine
    {
        readonly string name; readonly object one = new object(); readonly AutoResetEvent go = new AutoResetEvent(false); readonly ManualResetEvent free = new ManualResetEvent(true);
        Thread th; Func<List<object[]>> job; volatile bool ok, stuck; bool noted, ever; List<object[]> rows; long okAt = -1, rowsAt = -1, askedAt; const int First = 15000;
        public SourceLine(string name) { this.name = name; }
        static long Now { get { return System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency; } }
        /// Milliseconds since the last answer; very large when there was none
        public long Age { get { long a = Interlocked.Read(ref okAt); return a < 0 ? long.MaxValue : Now - a; } }
        public bool Stuck { get { return stuck; } }
        /// The newest rows, or none when they are older than this
        public List<object[]> Rows(int maxAge) { lock (free) return rows == null || Now - rowsAt > maxAge ? new List<object[]>() : rows; }

        /// Asks and waits at most this long. An answer that comes later still counts for the next reader. True when there is an answer not older than maxAge.
        public bool Ask(Func<List<object[]>> what, int wait, int maxAge = 5000)
        {
            lock (one)
            {
                if (!free.WaitOne(stuck ? 0 : wait)) { stuck = true; if (!noted && Now - askedAt > 5000) { noted = true; CrashLog.Write(new TimeoutException("No answer for 5 s: " + name), "sensor"); } return Age <= maxAge; }
                stuck = false; noted = false; free.Reset(); job = what; askedAt = Now;
                if (th == null) { th = new Thread(Loop) { IsBackground = true, Name = "Sensor " + name, Priority = ThreadPriority.AboveNormal }; th.Start(); }
                go.Set(); if (!free.WaitOne(ever ? wait : Math.Max(wait, wait == 0 ? 0 : First))) return Age <= maxAge; ever = true; return ok;
            }
        }
        void Loop()
        {
            for (; ; )
            {
                go.WaitOne(); ok = false;
                try { List<object[]> r = job(); if (r != null) lock (free) { rows = r; rowsAt = Now; } Interlocked.Exchange(ref okAt, Now); ok = true; }
                catch (Exception e) { if (!failed) { failed = true; CrashLog.Write(e, "sensor " + name); } }
                free.Set();
            }
        }
        bool failed;
    }
}
