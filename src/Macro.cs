using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Khub
{
    public enum Ev { Move, Down, Up, Wheel, HWheel, KeyDown, KeyUp }

    public class MacroEvent
    {
        public double T;         // ms since the start
        public Ev Type;
        public int A, B, C;      // Move: x,y | Down/Up: x,y,button | Wheel: x,y,delta | Key: vk,scan,ext
        public string Time { get { return (T / 1000).ToString("0.000") + " s"; } }
        public string What { get { return L.T("ev_" + Type); } }
        public string Detail
        {
            get
            {
                if (Type == Ev.KeyDown || Type == Ev.KeyUp) return Native.KeyName(A, B, C == 1);
                string p = A + ", " + B;
                if (Type == Ev.Down || Type == Ev.Up) return L.T("mb_" + C) + "  (" + p + ")";
                if (Type == Ev.Wheel || Type == Ev.HWheel) return (C > 0 ? "+" : "") + C + "  (" + p + ")";
                return p;
            }
        }
    }

    internal class MacroEngine
    {
        public List<MacroEvent> Events = new List<MacroEvent>();
        public double Duration;
        public volatile bool Recording, Playing;
        public volatile int Loop;
        public int Count { get { lock (gate) return Events.Count; } }
        public double Elapsed { get { return clock.Elapsed.TotalMilliseconds; } }

        // Can be changed during playback
        double speed = 1; public double Speed { get { return Volatile.Read(ref speed); } set { Volatile.Write(ref speed, Math.Max(0.05, value)); } }
        public bool RecordMoves = true;
        public HashSet<int> IgnoreKeys = new HashSet<int>(); // hotkeys are not recorded

        readonly object gate = new object();
        readonly Stopwatch clock = new Stopwatch();
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        Thread hookThread, playThread; uint hookTid;
        Native.HookProc kbProc, msProc; // kept in fields so the GC does not collect them

        // ---- Recording ----
        public bool StartRecording()
        {
            if (Recording) return false;
            StopPlaying();
            lock (gate) Events = new List<MacroEvent>();
            Duration = 0;
            bool ok = false;
            using (ManualResetEvent ready = new ManualResetEvent(false))
            {
                hookThread = new Thread(delegate()
                {
                    hookTid = Native.GetCurrentThreadId();
                    kbProc = OnKey; msProc = OnMouse;
                    IntPtr mod = Native.GetModuleHandle(null);
                    IntPtr k = Native.SetWindowsHookEx(13, kbProc, mod, 0), m = Native.SetWindowsHookEx(14, msProc, mod, 0);
                    ok = k != IntPtr.Zero && m != IntPtr.Zero;
                    clock.Restart(); Recording = ok; ready.Set();
                    Native.Msg msg; while (ok && Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) { }
                    Native.UnhookWindowsHookEx(k); Native.UnhookWindowsHookEx(m);
                });
                hookThread.IsBackground = true; hookThread.Priority = ThreadPriority.Highest; hookThread.Start();
                ready.WaitOne();
            }
            return ok;
        }
        /// viaButton: when recording is stopped with the on-screen button, that last click is dropped.
        public void StopRecording(bool viaButton)
        {
            if (!Recording) return;
            Recording = false; Duration = clock.Elapsed.TotalMilliseconds; clock.Stop();
            Native.PostThreadMessage(hookTid, 0x12, IntPtr.Zero, IntPtr.Zero);
            hookThread.Join(1000);
            lock (gate)
            {
                if (viaButton)
                {
                    int i = Events.FindLastIndex(e => e.Type == Ev.Down && e.C == 0);
                    if (i >= 0) { Duration = Events[i].T; Events.RemoveRange(i, Events.Count - i); }
                }
            }
        }
        void Add(Ev t, int a, int b, int c)
        {
            if (!Recording) return;
            lock (gate) Events.Add(new MacroEvent { T = clock.Elapsed.TotalMilliseconds, Type = t, A = a, B = b, C = c });
        }
        IntPtr OnKey(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                Native.KbHook k = (Native.KbHook)Marshal.PtrToStructure(l, typeof(Native.KbHook));
                // 0x200: the fake Ctrl produced by AltGr; Windows produces it again on playback
                if (k.extra != Native.Magic && (k.scan & 0x200) == 0 && !IgnoreKeys.Contains((int)k.vk))
                    Add((k.flags & 0x80) != 0 ? Ev.KeyUp : Ev.KeyDown, (int)k.vk, (int)k.scan, (int)(k.flags & 1));
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
        }
        IntPtr OnMouse(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                Native.MsHook m = (Native.MsHook)Marshal.PtrToStructure(l, typeof(Native.MsHook));
                if (m.extra != Native.Magic)
                {
                    int x = m.pt.X, y = m.pt.Y, hi = (short)(m.data >> 16);
                    switch (w.ToInt32())
                    {
                        case 0x200: if (RecordMoves) Add(Ev.Move, x, y, 0); break;
                        case 0x201: Add(Ev.Down, x, y, 0); break;
                        case 0x202: Add(Ev.Up, x, y, 0); break;
                        case 0x204: Add(Ev.Down, x, y, 1); break;
                        case 0x205: Add(Ev.Up, x, y, 1); break;
                        case 0x207: Add(Ev.Down, x, y, 2); break;
                        case 0x208: Add(Ev.Up, x, y, 2); break;
                        case 0x20B: Add(Ev.Down, x, y, 2 + hi); break;
                        case 0x20C: Add(Ev.Up, x, y, 2 + hi); break;
                        case 0x20A: Add(Ev.Wheel, x, y, hi); break;
                        case 0x20E: Add(Ev.HWheel, x, y, hi); break;
                    }
                }
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
        }

        // ---- Playback ----
        /// repeat 0 runs until stopped.
        public bool Play(int repeat, double gapMs)
        {
            if (Recording || Playing || Count == 0) return false;
            MacroEvent[] ev; lock (gate) ev = Events.ToArray();
            double tail = Math.Max(0, Duration - ev[ev.Length - 1].T);
            stop.Reset(); Loop = 0; Playing = true;
            playThread = new Thread(delegate() { Run(ev, repeat, gapMs, tail); });
            playThread.IsBackground = true; playThread.Priority = ThreadPriority.AboveNormal; playThread.Start();
            return true;
        }
        public void StopPlaying()
        {
            stop.Set();
            if (playThread != null && playThread.IsAlive) playThread.Join(2000);
        }
        void Run(MacroEvent[] ev, int repeat, double gap, double tail)
        {
            HashSet<int> buttons = new HashSet<int>(); Dictionary<int, MacroEvent> keys = new Dictionary<int, MacroEvent>();
            Native.timeBeginPeriod(1);
            try
            {
                Stopwatch sw = Stopwatch.StartNew(); double target = 0;
                for (int n = 1; repeat == 0 || n <= repeat; n++)
                {
                    Loop = n; double prev = 0;
                    foreach (MacroEvent e in ev)
                    {
                        target += (e.T - prev) / Speed; prev = e.T;
                        if (!Native.WaitUntil(sw, target, stop)) return;
                        if (e.Type <= Ev.HWheel) Native.MoveTo(e.A, e.B);
                        switch (e.Type)
                        {
                            case Ev.Down: Native.Button(e.C, true); buttons.Add(e.C); break;
                            case Ev.Up: Native.Button(e.C, false); buttons.Remove(e.C); break;
                            case Ev.Wheel: Native.Wheel(e.C, false); break;
                            case Ev.HWheel: Native.Wheel(e.C, true); break;
                            case Ev.KeyDown: Native.Key(e.A, e.B, e.C == 1, true); keys[e.A] = e; break;
                            case Ev.KeyUp: Native.Key(e.A, e.B, e.C == 1, false); keys.Remove(e.A); break;
                        }
                    }
                    Release(buttons, keys);
                    bool last = repeat != 0 && n == repeat;
                    if (last) break;
                    target += Math.Max(1, tail / Speed + gap);
                    if (!Native.WaitUntil(sw, target, stop)) return;
                }
            }
            finally { Release(buttons, keys); Native.timeEndPeriod(1); Playing = false; }
        }
        /// Leave no key or button pressed when interrupted.
        static void Release(HashSet<int> buttons, Dictionary<int, MacroEvent> keys)
        {
            foreach (int b in buttons) Native.Button(b, false);
            foreach (MacroEvent e in keys.Values) Native.Key(e.A, e.B, e.C == 1, false);
            buttons.Clear(); keys.Clear();
        }

        // ---- List and file ----
        public List<MacroEvent> Snapshot() { lock (gate) return Events.ToList(); }
        public void Remove(IEnumerable<MacroEvent> items)
        {
            HashSet<MacroEvent> s = new HashSet<MacroEvent>(items);
            lock (gate) Events = Events.Where(e => !s.Contains(e)).ToList();
        }
        public void Save(string path)
        {
            StringBuilder sb = new StringBuilder("KHUBMACRO 1 " + Duration.ToString("0.###", CultureInfo.InvariantCulture) + "\r\n");
            foreach (MacroEvent e in Snapshot())
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0:0.###} {1} {2} {3} {4}\r\n", e.T, e.Type, e.A, e.B, e.C);
            File.WriteAllText(path, sb.ToString());
        }
        public void Load(string path)
        {
            string[] lines = File.ReadAllLines(path);
            string[] h = lines.Length > 0 ? lines[0].Split(' ') : new string[0];
            if (h.Length < 3 || h[0] != "KHUBMACRO") throw new InvalidDataException(L.T("bad_macro"));
            List<MacroEvent> r = new List<MacroEvent>(); double prev = 0;
            foreach (string line in lines.Skip(1))
            {
                if (line.Trim() == "") continue;
                string[] p = line.Split(' '); MacroEvent e = new MacroEvent();
                if (p.Length != 5 || !double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out e.T) || !Enum.TryParse(p[1], out e.Type)
                    || !int.TryParse(p[2], out e.A) || !int.TryParse(p[3], out e.B) || !int.TryParse(p[4], out e.C) || e.T < prev)
                    throw new InvalidDataException(L.T("bad_macro"));
                prev = e.T; r.Add(e);
            }
            double d; double.TryParse(h[2], NumberStyles.Float, CultureInfo.InvariantCulture, out d);
            StopPlaying();
            lock (gate) Events = r;
            Duration = Math.Max(prev, d);
        }
    }

    internal class ClickerOptions
    {
        public bool Keyboard; public int Code;   // mouse button or virtual key
        public double Cps = 10; public bool Double; public int Limit; public double Jitter;
        public bool Fixed; public int X, Y;
        public int HoldKey;                      // 0: toggle; otherwise while this key is held
    }

    internal class ClickerEngine
    {
        public volatile bool Running;
        long count; public long Count { get { return Interlocked.Read(ref count); } }
        double measured; public double Measured { get { return Volatile.Read(ref measured); } }
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        Thread th;

        public void Start(ClickerOptions o)
        {
            if (Running) return;
            stop.Reset(); Interlocked.Exchange(ref count, 0); Volatile.Write(ref measured, 0); Running = true;
            th = new Thread(delegate() { Run(o); }); th.IsBackground = true; th.Priority = ThreadPriority.AboveNormal; th.Start();
        }
        public void Stop() { stop.Set(); if (th != null && th.IsAlive) th.Join(2000); }

        void Run(ClickerOptions o)
        {
            int scan = 0; bool ext = false; if (o.Keyboard) Native.ScanOf(o.Code, out scan, out ext);
            Random rnd = new Random(); double interval = 1000.0 / o.Cps, hold = Math.Min(interval * (o.Double ? 0.2 : 0.4), 30);
            Native.timeBeginPeriod(1);
            try
            {
                Stopwatch sw = Stopwatch.StartNew(); double next = 0, winStart = 0; int winCount = 0;
                while (true)
                {
                    if (!Native.WaitUntil(sw, next, stop)) return;
                    if (o.HoldKey != 0 && (Native.GetAsyncKeyState(o.HoldKey) & 0x8000) == 0) return;
                    // Never click Khub's own window, or the Start button would stop itself
                    if (!OverSelf(o))
                    {
                        if (o.Fixed && !o.Keyboard) Native.MoveTo(o.X, o.Y);
                        for (int i = 0; i < (o.Double ? 2 : 1); i++)
                        {
                            if (i > 0 && !Native.WaitUntil(sw, next + hold * 2, stop)) return;
                            Press(o, scan, ext, true);
                            Native.WaitUntil(sw, next + hold * (i * 2 + 1), stop);
                            Press(o, scan, ext, false);
                        }
                        winCount++;
                        if (Interlocked.Increment(ref count) >= o.Limit && o.Limit > 0) return;
                    }
                    double now = sw.Elapsed.TotalMilliseconds;
                    if (now - winStart >= 1000) { Volatile.Write(ref measured, winCount * 1000.0 / (now - winStart)); winStart = now; winCount = 0; }
                    next += interval * (1 + (rnd.NextDouble() * 2 - 1) * o.Jitter);
                    if (now - next > 200) next = now; // no burst after falling behind
                }
            }
            finally { Native.timeEndPeriod(1); Running = false; }
        }
        static bool OverSelf(ClickerOptions o)
        {
            if (o.Keyboard) return Native.IsMine(Native.GetForegroundWindow());
            Native.Pt p; if (o.Fixed) { p.X = o.X; p.Y = o.Y; } else Native.GetCursorPos(out p);
            return Native.IsMine(Native.WindowFromPoint(p));
        }
        static void Press(ClickerOptions o, int scan, bool ext, bool down)
        {
            if (o.Keyboard) Native.Key(o.Code, scan, ext, down); else Native.Button(o.Code, down);
        }
    }
}
