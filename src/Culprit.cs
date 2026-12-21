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
    /// What ran at the same moment as a stutter
    public class Hitch
    {
        public DateTime When; public int Ms; public string Kind = "self", Name = "";
        public string Time { get { return When.ToString("HH:mm:ss"); } }
        public string Length { get { return Ms + " ms"; } }
        public string Text { get { return string.Format(L.T("cu_" + Kind), Name); } }
    }
    public class Suspect
    {
        public string Kind = "self", Name = ""; public int Count, All;
        public string Share { get { return Count + "/" + All; } }
        public string Text { get { return string.Format(L.T("cu_" + Kind), Name); } }
    }

    /// Processor time and file traffic of every program, from one quiet system call. Needs no rights and opens no program.
    internal static class ProcUse
    {
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int what, IntPtr buffer, int size, out int need);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr t);
        [DllImport("kernel32.dll")] static extern bool DeviceIoControl(IntPtr h, uint code, IntPtr i, int isize, byte[] o, int osize, out int got, IntPtr ov);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        public class Item { public int Pid; public string Name; public long Born, Cpu, Io; }

        public static List<Item> Read()
        {
            List<Item> r = new List<Item>(); int size = 1 << 20;
            for (int go = 0; go < 4; go++)
            {
                IntPtr b = Marshal.AllocHGlobal(size); try
                {
                    int need, hr = NtQuerySystemInformation(5, b, size, out need); if (hr == unchecked((int)0xC0000004)) { size = need + (1 << 18); continue; } if (hr != 0) return r;
                    for (long at = 0; ; )
                    {
                        IntPtr p = new IntPtr(b.ToInt64() + at); int len = Marshal.ReadInt16(p, 56); IntPtr s = Marshal.ReadIntPtr(p, 64);
                        r.Add(new Item { Pid = (int)Marshal.ReadInt64(p, 80), Name = s == IntPtr.Zero ? "Idle" : Marshal.PtrToStringUni(s, len / 2), Born = Marshal.ReadInt64(p, 32), Cpu = Marshal.ReadInt64(p, 40) + Marshal.ReadInt64(p, 48), Io = Marshal.ReadInt64(p, 232) + Marshal.ReadInt64(p, 240) });
                        int next = Marshal.ReadInt32(p, 0); if (next == 0) break; at += next;
                    }
                    return r;
                }
                finally { Marshal.FreeHGlobal(b); }
            }
            return r;
        }
        /// Idle and clock time of each drive, in 100 ns
        public static Dictionary<int, long[]> Drives()
        {
            Dictionary<int, long[]> r = new Dictionary<int, long[]>();
            for (int i = 0; i < 8; i++)
            {
                IntPtr h = CreateFile(@"\\.\PhysicalDrive" + i, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h == new IntPtr(-1)) continue;
                try { byte[] o = new byte[88]; int got; if (DeviceIoControl(h, 0x70020, IntPtr.Zero, 0, o, o.Length, out got, IntPtr.Zero)) r[i] = new long[] { BitConverter.ToInt64(o, 32), BitConverter.ToInt64(o, 56) }; } finally { CloseHandle(h); }
            }
            return r;
        }
        /// How busy the busiest drive was between two readings, in percent
        public static double Busy(Dictionary<int, long[]> a, Dictionary<int, long[]> b)
        {
            double top = 0; foreach (KeyValuePair<int, long[]> x in b) { long[] o; if (!a.TryGetValue(x.Key, out o)) continue; double dt = x.Value[1] - o[1]; if (dt > 0) top = Math.Max(top, 100 * (1 - (x.Value[0] - o[0]) / dt)); } return Math.Max(0, Math.Min(100, top));
        }
    }

    /// Compares each stutter of a game with what every other program did at that moment
    internal class Suspects
    {
        internal class Step { public double From, To, Disk; public Dictionary<string, double[]> Use = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase); public double GameIo; } // per program: cores in use, MB/s
        readonly int game; readonly FrameLog log; readonly Queue<Step> recent = new Queue<Step>(); readonly Dictionary<string, double[]> usual = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, int> active = new Dictionary<string, int>(); int steps; readonly ManualResetEvent stop = new ManualResetEvent(false); Thread th; public volatile HwSample Hardware = new HwSample(); public readonly List<Hitch> Found = new List<Hitch>();
        readonly Dictionary<string, int> pids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); static readonly int Threads = Environment.ProcessorCount; static double Now { get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; } }
        public Suspects(int pid, FrameLog l) { game = pid; log = l; }
        public void Start() { th = new Thread(Run) { IsBackground = true, Name = "Suspects" }; th.Start(); }
        public void Stop() { stop.Set(); if (th != null) th.Join(3000); }
        void Run()
        {
            try
            {
                List<ProcUse.Item> old = ProcUse.Read(); Dictionary<int, long[]> drives = ProcUse.Drives(); double at = Now;
                while (!stop.WaitOne(400))
                {
                    List<ProcUse.Item> now = ProcUse.Read(); Dictionary<int, long[]> d = ProcUse.Drives(); double t = Now; Step s = Between(old, now, at, t, game); s.Disk = ProcUse.Busy(drives, d); old = now; drives = d; at = t;
                    foreach (ProcUse.Item x in now) pids[x.Name] = x.Pid; Add(s); foreach (double[] h in log.Hitches(t - 1.5)) Judge(h[0], h[1], DateTime.Now.AddSeconds(h[0] - t)); // events arrive a little late
                }
                foreach (double[] h in log.Hitches(double.MaxValue)) Judge(h[0], h[1], DateTime.Now.AddSeconds(h[0] - Now));
            }
            catch (Exception e) { CrashLog.Write(e, "suspects"); }
        }
        internal static Step Between(List<ProcUse.Item> a, List<ProcUse.Item> b, double from, double to, int game)
        {
            Step s = new Step { From = from, To = to }; double dt = Math.Max(0.01, to - from); Dictionary<int, ProcUse.Item> before = new Dictionary<int, ProcUse.Item>(); foreach (ProcUse.Item x in a) before[x.Pid] = x;
            foreach (ProcUse.Item x in b)
            {
                if (x.Pid == 0) continue; ProcUse.Item o; bool known = before.TryGetValue(x.Pid, out o) && o.Born == x.Born; double cores = (x.Cpu - (known ? o.Cpu : 0)) / 1e7 / dt, io = (x.Io - (known ? o.Io : 0)) / 1048576.0 / dt;
                if (x.Pid == game) { s.GameIo = io; continue; } if (cores < 0.1 && io < 2) continue; double[] u; if (!s.Use.TryGetValue(x.Name, out u)) s.Use[x.Name] = u = new double[2]; u[0] += cores; u[1] += io;
            }
            return s;
        }
        internal List<Step> Recent() { return recent.ToList(); }
        static double CpuNeed { get { return Math.Max(1, Threads * 0.12); } }
        /// More than this program usually does, and enough to be felt
        string Kind(string name, double cores, double io, double disk)
        {
            double[] u; if (!usual.TryGetValue(name, out u)) u = new double[2]; if (io >= 20 && io >= u[1] * 1.5 + 10 && disk >= 60) return "disk"; return cores >= CpuNeed && cores >= u[0] * 1.5 + 0.5 ? "cpu" : null;
        }
        internal void Add(Step s)
        {
            steps++; foreach (KeyValuePair<string, double[]> x in s.Use) { string k = Kind(x.Key, x.Value[0], x.Value[1], s.Disk); if (k == null) continue; int n; active.TryGetValue(x.Key + k, out n); active[x.Key + k] = n + 1; }
            foreach (string n in usual.Keys.ToList()) { double[] u = usual[n], v; s.Use.TryGetValue(n, out v); for (int i = 0; i < 2; i++) u[i] += ((v == null ? 0 : v[i]) - u[i]) * 0.02; }
            foreach (KeyValuePair<string, double[]> x in s.Use) if (!usual.ContainsKey(x.Key)) usual[x.Key] = new double[] { x.Value[0] * 0.02, x.Value[1] * 0.02 };
            recent.Enqueue(s); while (recent.Count > 50) recent.Dequeue();
        }
        internal Hitch Judge(double t, double length, DateTime when)
        {
            Hitch h = new Hitch { When = when, Ms = (int)Math.Round(length * 1000) }; List<Step> near = recent.Where(s => s.To > t - length - 0.1 && s.From < t).ToList(); double best = 0; HwSample w = Hardware;
            foreach (Step s in near) foreach (KeyValuePair<string, double[]> x in s.Use)
            {
                string k = Kind(x.Key, x.Value[0], x.Value[1], s.Disk); if (k == null) continue; double score = k == "disk" ? 1 + x.Value[1] / 100 : x.Value[0] / CpuNeed; if (score > best) { best = score; h.Kind = k; h.Name = x.Key; }
            }
            if (best == 0) h.Kind = w.RamLoad >= 94 ? "ram" : w.VramLoad >= 96 ? "vram" : w.CpuTemp >= 97 || w.GpuHot >= 107 || w.GpuTemp >= 88 ? "heat" : near.Any(s => s.GameIo >= 20 && s.Disk >= 50) ? "load" : "self";
            if (Found.Count < 5000) Found.Add(h); return h;
        }
        /// A program that is busy all the time would be near every stutter by chance; it only counts if it is there clearly more often during stutters.
        internal void Finish(GameRun r)
        {
            if (Found.Count == 0) return; foreach (IGrouping<string, Hitch> g in Found.Where(x => x.Name != "").GroupBy(x => x.Name + x.Kind).ToList()) { int n; active.TryGetValue(g.Key, out n); double chance = n / (double)Math.Max(1, steps); if (g.Count() / (double)Found.Count < chance * 2) foreach (Hitch h in g) { h.Kind = "self"; h.Name = ""; } }
            foreach (Hitch h in Found) if (h.Name != "") { int pid; pids.TryGetValue(h.Name, out pid); h.Name = Friendly(h.Name, pid); }
            r.Causes = Found.GroupBy(x => x.Kind + "\t" + x.Name).Select(g => new Suspect { Kind = g.First().Kind, Name = g.First().Name, Count = g.Count(), All = Found.Count }).OrderByDescending(x => x.Kind == "self" ? 0 : 1).ThenByDescending(x => x.Count).Take(4).ToList();
            r.Hitches = Found.OrderByDescending(x => x.Kind == "self" ? 0 : 1).ThenByDescending(x => x.Ms).Take(6).OrderBy(x => x.When).ToList();
        }
        static readonly string[] Known = { "tiworker", "Windows Update", "trustedinstaller", "Windows Update", "wuauclt", "Windows Update", "usoclient", "Windows Update", "mousocoreworker", "Windows Update", "msmpeng", "Windows Defender", "mpdefendercoreservice", "Windows Defender", "mrt", "Windows Defender", "nissrv", "Windows Defender",
            "searchindexer", "*cu_search", "searchprotocolhost", "*cu_search", "searchfilterhost", "*cu_search", "svchost", "*cu_service", "system", "*cu_system", "registry", "*cu_system", "memory compression", "*cu_memory", "dwm", "*cu_desktop", "csrss", "*cu_system", "compattelrunner", "*cu_telemetry", "defrag", "*cu_defrag", "khub", "Khub" };
        internal static string Friendly(string exe, int pid)
        {
            string n = exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe.Substring(0, exe.Length - 4) : exe; int i = Array.FindIndex(Known, x => x.Equals(n, StringComparison.OrdinalIgnoreCase)); if (i >= 0 && i % 2 == 0) return Known[i + 1][0] == '*' ? L.T(Known[i + 1].Substring(1)) : Known[i + 1];
            string path = pid > 0 ? Speed.PathOf(pid) : null; return path != null && Path.GetFileName(path).Equals(exe, StringComparison.OrdinalIgnoreCase) ? Speed.Nice(path) : n;
        }
        // ---- Saved with the game report ----
        static string Clean(string s) { return new string((s ?? "").Where(c => c >= ' ' && c != '~' && c != ';').ToArray()); }
        internal static string Save(List<Suspect> l) { return string.Join(";", l.Select(x => x.Kind + "~" + Clean(x.Name) + "~" + x.Count + "~" + x.All)); }
        internal static string Save(List<Hitch> l) { return string.Join(";", l.Select(x => x.When.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "~" + x.Ms + "~" + x.Kind + "~" + Clean(x.Name))); }
        static readonly string[] Kinds = { "disk", "cpu", "ram", "vram", "heat", "load", "self" };
        internal static List<Suspect> ReadSuspects(string s) { List<Suspect> r = new List<Suspect>(); foreach (string x in s.Split(';')) { string[] p = x.Split('~'); int n, a; if (p.Length == 4 && Kinds.Contains(p[0]) && int.TryParse(p[2], out n) && int.TryParse(p[3], out a)) r.Add(new Suspect { Kind = p[0], Name = p[1], Count = n, All = a }); } return r; }
        internal static List<Hitch> ReadHitches(string s) { List<Hitch> r = new List<Hitch>(); foreach (string x in s.Split(';')) { string[] p = x.Split('~'); int ms; DateTime t; if (p.Length == 4 && Kinds.Contains(p[2]) && int.TryParse(p[1], out ms) && DateTime.TryParseExact(p[0], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) r.Add(new Hitch { When = t, Ms = ms, Kind = p[2], Name = p[3] }); } return r; }
    }
}
