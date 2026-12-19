using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Khub
{
    /// Frame times of one program
    internal class FrameStats
    {
        readonly Queue<double> at = new Queue<double>(); double last; // seconds
        public void Add(double t) { if (t < last - 1) at.Clear(); last = t; at.Enqueue(t); while (at.Count > 0 && t - at.Peek() > 10) at.Dequeue(); }
        public double Newest { get { return last; } }
        /// Average over the last second, and the 1% low: the rate of the slowest hundredth of the last ten seconds
        public void Read(out double fps, out double low)
        {
            double[] a = at.ToArray(); fps = low = 0; if (a.Length < 3) return;
            double[] one = a.Where(t => last - t <= 1).ToArray(); if (one.Length > 1) fps = (one.Length - 1) / (one[one.Length - 1] - one[0]);
            low = Low(a.Skip(1).Zip(a, (x, y) => x - y));
        }
        public static double Low(IEnumerable<double> seconds) { double[] d = seconds.Where(x => x > 0).OrderByDescending(x => x).ToArray(); if (d.Length < 10) return 0; return 1 / d.Take(Math.Max(1, d.Length / 100)).Average(); }
    }

    /// Counts presented frames with Windows event tracing. Nothing is injected into games. Needs administrator rights.
    internal class FpsMonitor
    {
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int StartTrace(out ulong h, string name, byte[] props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int ControlTrace(ulong h, string name, byte[] props, uint code);
        [DllImport("advapi32.dll")] static extern int EnableTraceEx2(ulong h, ref Guid provider, uint code, byte level, ulong any, ulong all, uint timeout, IntPtr p);
        [DllImport("advapi32.dll", EntryPoint = "OpenTraceW", SetLastError = true)] static extern ulong OpenTrace(IntPtr log);
        [DllImport("advapi32.dll")] static extern int ProcessTrace(ulong[] h, uint n, IntPtr from, IntPtr to);
        [DllImport("advapi32.dll")] static extern int CloseTrace(ulong h);
        delegate void RecordCallback(IntPtr r);
        static Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9"), D3d9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9"), Kernel = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");
        const string Name = "KhubFps"; readonly object gate = new object(); readonly Dictionary<int, FrameStats> user = new Dictionary<int, FrameStats>(), kernel = new Dictionary<int, FrameStats>();
        RecordCallback callback; Thread th; ulong session, trace; public volatile bool Running; public int Error; public long Events;

        static byte[] Props() { byte[] b = new byte[120 + 512]; BitConverter.GetBytes(b.Length).CopyTo(b, 0); BitConverter.GetBytes(1).CopyTo(b, 40); BitConverter.GetBytes(0x20000).CopyTo(b, 44); BitConverter.GetBytes(64).CopyTo(b, 48); BitConverter.GetBytes(8).CopyTo(b, 52); BitConverter.GetBytes(64).CopyTo(b, 56); BitConverter.GetBytes(0x100).CopyTo(b, 64); BitConverter.GetBytes(1).CopyTo(b, 68); BitConverter.GetBytes(120).CopyTo(b, 116); return b; }
        public bool Start()
        {
            if (Running) return true; ControlTrace(0, Name, Props(), 1); // left over from a crash
            Error = StartTrace(out session, Name, Props()); if (Error != 0) return false;
            Error = EnableTraceEx2(session, ref Dxgi, 1, 4, 0, 0, 0, IntPtr.Zero); EnableTraceEx2(session, ref D3d9, 1, 4, 0, 0, 0, IntPtr.Zero); EnableTraceEx2(session, ref Kernel, 1, 4, 0x8000000, 0, 0, IntPtr.Zero); // kernel: OpenGL and Vulkan
            callback = OnEvent; Running = true;
            th = new Thread(delegate()
            {
                IntPtr log = Marshal.AllocHGlobal(448), name = Marshal.StringToHGlobalUni(Name);
                try
                {
                    for (int i = 0; i < 448; i += 8) Marshal.WriteInt64(log, i, 0); Marshal.WriteIntPtr(log, 8, name); Marshal.WriteInt32(log, 28, 0x100 | 0x10000000 | 0x1000); Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(callback));
                    trace = OpenTrace(log); if (trace == ulong.MaxValue || trace == 0xFFFFFFFF) { Error = Marshal.GetLastWin32Error(); return; } ProcessTrace(new ulong[] { trace }, 1, IntPtr.Zero, IntPtr.Zero);
                }
                finally { Running = false; Marshal.FreeHGlobal(name); Marshal.FreeHGlobal(log); }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }; th.Start(); return true;
        }
        public void Stop() { if (session == 0) return; ControlTrace(session, null, Props(), 1); session = 0; if (th != null) th.Join(3000); if (trace != 0) CloseTrace(trace); trace = 0; lock (gate) { user.Clear(); kernel.Clear(); } }
        void OnEvent(IntPtr r)
        {
            Events++; int id = (ushort)Marshal.ReadInt16(r, 40); if (id != 42 && id != 1 && id != 184) return;
            int g = Marshal.ReadInt32(r, 24); bool dxgi = g == unchecked((int)0xCA11C036) && id == 42, d9 = g == 0x783ACA0A && id == 1, k = g == unchecked((int)0x802EC45A) && id == 184; if (!dxgi && !d9 && !k) return;
            int pid = Marshal.ReadInt32(r, 12); double t = Marshal.ReadInt64(r, 16) / (double)Stopwatch.Frequency;
            lock (gate) { Dictionary<int, FrameStats> d = k ? kernel : user; FrameStats s; if (!d.TryGetValue(pid, out s)) d[pid] = s = new FrameStats(); s.Add(t); }
        }
        /// The graphics API events are exact; the kernel ones only serve programs without them.
        public bool Read(int pid, out double fps, out double low)
        {
            fps = low = 0; double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
            lock (gate) foreach (Dictionary<int, FrameStats> d in new Dictionary<int, FrameStats>[] { user, kernel }) { FrameStats s; if (d.TryGetValue(pid, out s) && now - s.Newest < 3) { s.Read(out fps, out low); if (fps > 0) return true; } }
            return false;
        }
    }
}
