using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Khub
{
    /// One sensor row with its history since the last reset.
    public class Sensor : Notify
    {
        public string Group { get; set; }
        public string Name { get; set; }
        public string Unit, Id; public bool IsThread;
        /// Full name such as "CPU clock"; Name is the short one inside its group
        public string Title { get { string t = Id == null ? null : L.T("nn_" + Id); return t == null || t[0] == '[' ? Name : t; } }
        /// What the value means, in plain words
        public string Note { get; set; }
        public string NoteVis { get { return string.IsNullOrEmpty(Note) ? "Collapsed" : "Visible"; } }
        public List<double> History = new List<double>();
        double value, min = double.MaxValue, max = double.MinValue, sum; long n;
        public double Value { get { return value; } }
        public void Add(double v)
        {
            value = v; if (v < min) min = v; if (v > max) max = v; sum += v; n++; History.Add(v); if (History.Count > 300) History.RemoveAt(0);
            Raise("Now"); Raise("Min"); Raise("Max"); Raise("Avg");
        }
        public void Reset() { min = double.MaxValue; max = double.MinValue; sum = 0; n = 0; History.Clear(); }
        public string Text(double v) { return F(v); }
        string F(double v)
        {
            if (n == 0) return "—";
            if (Unit == "%") return L.Pct(v.ToString("0")); if (Unit == "B") return Util.Size((long)v); if (Unit == "B/s") return Util.Size((long)v) + "/s";
            return v.ToString(Unit == "W" || Unit == "V" ? (Unit == "V" ? "0.000" : "0.0") : "0") + " " + Unit;
        }
        public string Now { get { return F(value); } }
        public string Min { get { return F(min); } }
        public string Max { get { return F(max); } }
        public string Avg { get { return F(n == 0 ? 0 : sum / n); } }
    }

    /// One processor thread in the compact grid on the Sensors page
    public class ThreadTile : Notify
    {
        internal Sensor Load, Clock, Temp; public string Name { get; set; }
        public string Short { get { return Name.Substring(Name.LastIndexOf(' ') + 1); } }
        public string Percent { get { return Load == null ? "—" : Load.Now; } }
        public double Value { get { return Load == null ? 0 : Load.Value; } }
        public string Detail { get { return string.Join(" · ", new string[] { Clock == null ? "" : (Clock.Value / 1000).ToString("0.0") + " GHz", Temp == null ? "" : Temp.Value.ToString("0") + " °C" }.Where(x => x != "")); } }
        internal void Refresh() { Raise("Percent"); Raise("Value"); Raise("Detail"); }
    }
    /// One of the large values above the sensors and the stress tests
    public class LiveValue : Notify
    {
        public string Title { get; set; }
        public double From { get { return Lo; } }
        public double To { get { return Hi; } }
        public string Unit { get { return Lo > 0 ? "°C" : "%"; } }
        internal double Lo = 0, Hi = 100; readonly List<double> past = new List<double>();
        public double[] Points { get { return past.Count < 2 ? null : past.ToArray(); } }
        internal void Push(double v) { if (double.IsNaN(v) || v <= 0 && Lo > 0) return; past.Add(Math.Max(0, Math.Min(1, (v - Lo) / (Hi - Lo)))); if (past.Count > Spark.Length) past.RemoveAt(0); Raise("Points"); }
        string main = "—", sub = ""; bool action; System.Windows.Media.Brush color;
        public string Main { get { return main; } }
        public string Sub { get { return sub; } }
        public string SubVis { get { return action ? "Collapsed" : "Visible"; } }
        public string ActVis { get { return action ? "Visible" : "Collapsed"; } }
        public System.Windows.Media.Brush Color { get { return color; } }
        internal void Set(string m, string s, System.Windows.Media.Brush c, bool act = false) { main = m; sub = s; color = c; action = act; foreach (string n in new string[] { "Main", "Sub", "SubVis", "ActVis", "Color" }) Raise(n); }
    }

    /// Reads everything that is available without a kernel driver. CPU temperature is optional, see CpuTemp.
    /// Reads from a graphics driver can fault when the card restarts under them, for example while a driver is installed.
    /// Such a fault is caught here and the session is opened again later, instead of closing Khub.
    internal static class DriverGuard
    {
        [System.Runtime.ExceptionServices.HandleProcessCorruptedStateExceptions, System.Security.SecurityCritical]
        public static bool Run(Func<bool> read, Action reset)
        {
            if (SensorHub.Hold) return false; try { return read(); }
            catch (AccessViolationException e) { CrashLog.Write(e, "gpu-reset"); reset(); return false; } catch (SEHException e) { CrashLog.Write(e, "gpu-reset"); reset(); return false; }
        }
    }

    internal static class SensorHub
    {
        /// True while drivers are being installed: the graphics card may restart, so nothing is read from it
        public static volatile bool Hold;
        struct Reading { public string Group, Name, Unit; public double Value; }
        static readonly Dictionary<string, PerformanceCounter> counters = new Dictionary<string, PerformanceCounter>();
        static readonly HashSet<string> dead = new HashSet<string>(); static string[] cores, nets, rapl; static double baseMhz; static string cpuName, gpuName;
        static readonly object gate = new object();
        public static double CpuTempC, CpuLoad, CpuWatts, CpuMhz, GpuTemp, GpuHot, GpuLoad, GpuWatts, RamLoad, GpuMhz, GpuMemMhz, GpuMemTemp, GpuFan, CpuCoreC, VramUsed, VramTotal = -1; public static bool GpuFanPercent;
        /// Group name to its kind: c processor, g graphics, m memory, d disk, n network
        internal static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>(); static readonly HashSet<string> netSeen = new HashSet<string>();
        static readonly string[] noted = { "c_load", "c_clock", "c_pkg", "c_corew", "c_temp", "c_hotcore", "c_limit", "g_load", "g_temp", "g_hot", "g_memtemp", "g_vrm", "g_clock", "g_memclock", "g_power", "g_volt", "g_fan", "g_vram", "g_vrampct", "m_load", "m_used", "m_free", "m_commit", "d_active", "d_read", "d_write", "d_temp", "n_down", "n_up" };
        public static string Note(string group, string name) { string id = IdOf(group, name); return id == null ? null : L.T("nx_" + id); }
        public static string IdOf(string group, string name)
        {
            string kind; lock (Kinds) if (!Kinds.TryGetValue(group, out kind)) return null;
            return noted.FirstOrDefault(x => x[0] == kind[0] && L.T(x == kind + "_temp" ? "r_temp" : "sn_" + x.Substring(2)) == name);
        }
        internal static bool IsDisk(string group) { string k; lock (Kinds) return Kinds.TryGetValue(group, out k) && k == "d"; }
        internal static bool IsCpu(string group) { string k; lock (Kinds) return group != null && Kinds.TryGetValue(group, out k) && k == "c"; }
        internal static void Kind(string group, string kind) { lock (Kinds) Kinds[group] = kind; }
        static void ReadVram(string gpu)
        {
            if (VramTotal < 0) VramTotal = SysInfo.VramOf(gpu); VramUsed = Instances("GPU Adapter Memory").Select(x => Counter("GPU Adapter Memory", "Dedicated Usage", x)).Where(x => !double.IsNaN(x)).DefaultIfEmpty(0).Max();
        }

        /// Rates are measured between two reads, so every reader with its own rhythm passes its own name
        static double Counter(string cat, string name, string inst, string reader = "")
        {
            string k = cat + "|" + name + "|" + inst + "|" + reader; PerformanceCounter c; bool have; lock (counters) { if (dead.Contains(k)) return double.NaN; have = counters.TryGetValue(k, out c); }
            try { if (!have) { c = new PerformanceCounter(cat, name, inst, true); lock (counters) counters[k] = c; c.NextValue(); } return c.NextValue(); }
            catch { lock (counters) dead.Add(k); return double.NaN; }
        }
        static string[] Instances(string cat) { try { return new PerformanceCounterCategory(cat).GetInstanceNames(); } catch { return new string[0]; } }

        /// Updates the list in place; new sensors are appended.
        public static void Apply(List<object[]> data, IList<Sensor> target)
        {
            foreach (object[] r in data)
            {
                Sensor s = target.FirstOrDefault(x => x.Group == (string)r[0] && x.Name == (string)r[1]); if (s == null) target.Add(s = new Sensor { Group = (string)r[0], Name = (string)r[1], Unit = (string)r[2], IsThread = ((string)r[1]).StartsWith(L.T("sn_thread")), Note = Note((string)r[0], (string)r[1]), Id = IdOf((string)r[0], (string)r[1]) });
                s.Add((double)r[3]);
            }
        }
        // Every source has its own line, so that one driver that hangs does not freeze the values of the others
        static readonly SourceLine cpuLine = new SourceLine("processor"), heatLine = new SourceLine("processor temperature"), gpuLine = new SourceLine("graphics card"), usedLine = new SourceLine("graphics counters"), diskLine = new SourceLine("drives and network"), smartLine = new SourceLine("drive temperature"); const int Wait = 1200, Fresh = 5000;
        /// How long ago the graphics card and the processor last gave a temperature, in seconds
        public static double GpuAge { get { return GpuTemp > 0 ? gpuLine.Age / 1000.0 : double.MaxValue; } }
        public static double CpuAge { get { return CpuTempC > 0 ? heatLine.Age / 1000.0 : double.MaxValue; } }
        internal static Func<bool> TestGpu; // tests only: stands in for a driver
        static string same; static DateTime sameSince, resetAt;
        /// The card's own values. A driver session that repeats exactly the same numbers under load is opened again.
        static bool AskGpu(string g, bool rows)
        {
            bool got = false; bool fine = gpuLine.Ask(() =>
            {
                List<object[]> r = new List<object[]>(); Action<string, string, string, double> add = (a, n, u, v) => { if (rows && !double.IsNaN(v) && !double.IsInfinity(v)) r.Add(new object[] { a, n, u, v }); };
                GpuTemp = GpuHot = GpuWatts = GpuMemTemp = GpuMhz = 0; GpuLoad = double.NaN;
                if (TestGpu != null) { got = TestGpu(); add(g, L.T("r_temp"), "°C", GpuTemp); return rows ? r : null; }
                got = Adl.Read(g, add) || Nvml.Read(g, add); if (!got) { GpuLoad = double.NaN; List<double> own = WinGpu.Temps(); if (own.Count > 0) { GpuTemp = own.Max(); add(g, L.T("r_temp"), "°C", GpuTemp); } }
                string now = GpuTemp + "|" + GpuHot + "|" + GpuWatts + "|" + GpuMhz + "|" + GpuLoad; DateTime t = DateTime.UtcNow; if (now != same || !StressTest.Any) { same = now; sameSince = t; }
                else if (got && (t - sameSince).TotalSeconds > 15 && (t - resetAt).TotalSeconds > 60) { resetAt = sameSince = t; Adl.Reset(); Nvml.Reset(); NvApi.Reset(); }
                return rows ? r : null;
            }, Wait, Fresh);
            if (!fine) { GpuTemp = GpuHot = GpuWatts = GpuMemTemp = GpuMhz = 0; GpuLoad = double.NaN; } return fine && (got || GpuTemp > 0 || !double.IsNaN(GpuLoad));
        }
        /// Processor temperatures as CpuTemp gives them; empty when there are none or they are old
        public static List<double> CpuTemps()
        {
            bool ok = heatLine.Ask(() => new List<object[]> { new object[] { CpuTemp.Read() } }, Wait, Fresh); List<object[]> r = heatLine.Rows(Fresh); return ok && r.Count > 0 ? (List<double>)r[0][0] : new List<double>();
        }
        static readonly Dictionary<int, double> diskHeat = new Dictionary<int, double>(); static DateTime diskAt;
        /// Every page shows this same number for a drive
        internal static void NoteDisk(int n, double t) { lock (diskHeat) diskHeat[n] = t; }
        public static double DiskTemp(int n) { double t; lock (diskHeat) return diskHeat.TryGetValue(n, out t) ? t : 0; }
        /// Reads the drives again when the last time is this many seconds ago. Does not wait: a sleeping drive can take long to answer.
        public static void RefreshDisks(int seconds, int wait = 0)
        {
            lock (diskHeat) { if ((DateTime.UtcNow - diskAt).TotalSeconds < seconds) return; diskAt = DateTime.UtcNow; }
            smartLine.Ask(() =>
            {
                foreach (int n in Instances("PhysicalDisk").Select(DiskNo).Where(x => x >= 0).Distinct()) { SmartInfo s = Smart.Read(n, true, true) ?? Smart.Read(n, false, false); bool ok = s != null && s.Temp > 0 && s.Temp < 120; if (ok) NoteDisk(n, s.Temp); else lock (diskHeat) diskHeat.Remove(n); }
                return null;
            }, wait);
        }
        static int DiskNo(string inst) { int n; return int.TryParse(inst.Split(' ')[0], out n) ? n : -1; }
        /// Cheap check for the background alert
        public static double GpuTempOnly() { lock (gate) { AskGpu("", false); return double.IsNaN(GpuTemp) ? 0 : GpuTemp; } }
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int what, long[] data, int bytes, out int used);
        static long[] coreTimes; static double netDown, netUp, netAt;
        /// Load of the whole processor and of its busiest thread since the last call
        static void CoreLoads(HwSample s)
        {
            int used; long[] t = new long[Environment.ProcessorCount * 6]; if (NtQuerySystemInformation(8, t, t.Length * 8, out used) != 0) return; long[] o = coreTimes; coreTimes = t; if (o == null) return;
            double busy = 0, all = 0, top = 0; // per thread: idle, kernel (with idle), user
            for (int i = 0; i < used / 48; i++) { double idle = t[i * 6] - o[i * 6], total = t[i * 6 + 1] - o[i * 6 + 1] + t[i * 6 + 2] - o[i * 6 + 2]; if (total <= 0) continue; busy += total - idle; all += total; top = Math.Max(top, (total - idle) / total * 100); }
            if (all > 0) { s.CpuLoad = Math.Max(0, Math.Min(100, busy / all * 100)); s.CpuTop = Math.Min(100, top); }
        }
        static void NetRate(HwSample s)
        {
            double down = 0, up = 0, now = OverlayData.Time; // the busiest adapter; virtual ones repeat its traffic
            foreach (NetworkInterface i in NetworkInterface.GetAllNetworkInterfaces()) { if (i.OperationalStatus != OperationalStatus.Up || i.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue; IPv4InterfaceStatistics x = i.GetIPv4Statistics(); if (x.BytesReceived > down) { down = x.BytesReceived; up = x.BytesSent; } }
            if (netAt > 0 && now - netAt < 10 && down >= netDown && up >= netUp) { s.Down = (down - netDown) / (now - netAt); s.Up = (up - netUp) / (now - netAt); }
            netDown = down; netUp = up; netAt = now;
        }
        /// For the game overlay: loads and clocks on every call, slower readings only now and then
        public static HwSample Fast(HwSample before, bool slow)
        {
            Func<double, double> real = v => v > 0 ? v : double.NaN;
            lock (gate)
            {
                HwSample s = before.Copy(); CoreLoads(s); s.GpuTemp = s.GpuHot = s.GpuWatts = double.NaN;
                if (AskGpu("", false)) { s.GpuMhz = real(GpuMhz); s.VramMhz = real(GpuMemMhz); s.VramTemp = real(GpuMemTemp); s.GpuFan = GpuFan; s.FanPercent = GpuFanPercent; s.GpuTemp = real(GpuTemp); s.GpuHot = real(GpuHot); s.GpuWatts = real(GpuWatts); }
                if (!double.IsNaN(GpuLoad)) s.GpuLoad = GpuLoad; else if (slow) { usedLine.Ask(() => { winLoad = Speed.GpuLoad(); return null; }, Wait); s.GpuLoad = usedLine.Age < Fresh ? winLoad : double.NaN; }
                Native.MemStatus m = new Native.MemStatus(); m.len = (uint)Marshal.SizeOf(m); Native.GlobalMemoryStatusEx(ref m); if (m.total > 0) { s.RamUsed = m.total - m.avail; s.RamLoad = 100.0 * s.RamUsed / m.total; }
                if (slow)
                {
                    if (baseMhz <= 0) baseMhz = SysInfo.BaseMhz(out cpuName); s.CpuMhz = real(Counter("Processor Information", "% Processor Performance", "_Total", "overlay") / 100 * baseMhz);
                    if (rapl == null) rapl = Instances("Energy Meter"); s.CpuWatts = real(rapl.Where(x => x.Contains("PKG")).Select(x => Counter("Energy Meter", "Power", x, "overlay") / 1000).Where(x => x > 0).Sum());
                    List<double> temps = CpuTemps(); s.CpuTemp = temps.Count > 0 ? temps[0] : double.NaN; s.CoreTemp = temps.Skip(1).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Max();
                    ReadVram(GpuName()); s.Vram = real(VramUsed); s.VramLoad = VramTotal > 0 && VramUsed > 0 ? Math.Min(100, 100 * VramUsed / VramTotal) : double.NaN; NetRate(s);
                }
                s.T = OverlayData.Time; return s;
            }
        }
        static bool primed; static double winLoad = double.NaN;
        delegate void Adder(string group, string name, string unit, double value);
        static Func<List<object[]>> Job(Action<Adder> read) { return () => { List<object[]> r = new List<object[]>(); read((g, n, u, v) => { if (!double.IsNaN(v) && !double.IsInfinity(v)) r.Add(new object[] { g, n, u, v }); }); return r; }; }
        public static List<object[]> Poll()
        {
            lock (gate)
            {
                if (!primed) { primed = true; Poll(); System.Threading.Thread.Sleep(400); } // rates need two samples; the first one is always zero
                if (!cpuLine.Ask(Job(ReadCpu), Wait, Fresh)) CpuLoad = CpuMhz = CpuWatts = 0; List<object[]> r = new List<object[]>(cpuLine.Rows(Fresh)); string cpu = cpuName ?? L.T("cpu");
                List<double> temps = CpuTemps(); CpuTempC = temps.Count > 0 ? temps[0] : 0; CpuCoreC = temps.Skip(1).Where(x => !double.IsNaN(x)).DefaultIfEmpty(0).Max();
                List<object[]> heat = Job(add => Heat(add, cpu, temps))(); int at = r.FindIndex(x => (string)x[1] == L.T("sn_limit") || (string)x[0] != cpu || ((string)x[1]).StartsWith(L.T("sn_thread"))); r.InsertRange(at < 0 ? r.Count : at, heat);

                string g0 = GpuName(); Kind(g0, "g"); if (AskGpu(g0, true)) r.AddRange(gpuLine.Rows(Fresh)); bool need = double.IsNaN(GpuLoad); double seen = double.NaN;
                bool used = usedLine.Ask(() => { if (need) winLoad = Speed.GpuLoad(); ReadVram(g0); return null; }, Wait, Fresh); r.AddRange(Job(add =>
                {
                    if (need) { GpuLoad = seen = used ? winLoad : double.NaN; add(g0, L.T("sn_load"), "%", seen); } if (!used) VramUsed = 0;
                    if (VramUsed > 0) { if (VramTotal > 0) add(g0, L.T("sn_vrampct"), "%", Math.Min(100, 100 * VramUsed / VramTotal)); add(g0, L.T("sn_vram"), "B", VramUsed); }
                })());
                RefreshDisks(10); diskLine.Ask(Job(ReadDisks), Wait, Fresh); r.AddRange(diskLine.Rows(Fresh)); return r;
            }
        }
        static void Heat(Adder add, string cpu, List<double> temps)
        {
            if (temps.Count == 0) return; add(cpu, L.T("r_temp"), "°C", temps[0]); List<double> each = temps.Skip(1).Where(x => !double.IsNaN(x)).ToList(); if (each.Count > 0) add(cpu, L.T("sn_hotcore"), "°C", each.Max());
            for (int i = 1; i < temps.Count; i++) if (!double.IsNaN(temps[i])) add(cpu, L.T("sn_thread") + " " + (i - 1) + " °C", "°C", temps[i]);
        }
        static void ReadCpu(Adder add)
        {
            if (cores == null)
            {
                cores = Instances("Processor Information").Where(x => Regex.IsMatch(x, @"^\d+,\d+$")).OrderBy(x => int.Parse(x.Split(',')[0]) * 1000 + int.Parse(x.Split(',')[1])).ToArray(); rapl = Instances("Energy Meter");
                baseMhz = SysInfo.BaseMhz(out cpuName);
            }
            string cpu = cpuName ?? L.T("cpu"); Kind(cpu, "c"); Kind(L.T("ram"), "m"); double perf = Counter("Processor Information", "% Processor Performance", "_Total");
            CpuLoad = Counter("Processor Information", "% Processor Time", "_Total"); CpuMhz = perf / 100 * baseMhz; CpuWatts = 0;
            add(cpu, L.T("sn_load"), "%", CpuLoad); if (baseMhz > 0) add(cpu, L.T("sn_clock"), "MHz", CpuMhz);
            foreach (string i in rapl.Where(x => x.Contains("PKG"))) { double w = Counter("Energy Meter", "Power", i) / 1000; if (w > 0) { CpuWatts += w; add(cpu, L.T("sn_pkg"), "W", w); } }
            foreach (string i in rapl.Where(x => x.Contains("PP0"))) { double w = Counter("Energy Meter", "Power", i) / 1000; if (w > 0) add(cpu, L.T("sn_corew"), "W", w); }
            add(cpu, L.T("sn_limit"), "%", Counter("Processor Information", "% Performance Limit", "_Total"));
            foreach (string c in cores) { string t = L.T("sn_thread") + " " + c.Split(',')[1]; add(cpu, t, "%", Counter("Processor Information", "% Processor Time", c)); if (baseMhz > 0) add(cpu, t + " " + L.T("sn_clock").ToLower(), "MHz", Counter("Processor Information", "% Processor Performance", c) / 100 * baseMhz); }

            string ram; RamLoad = SysInfo.Ram(out ram); Native.MemStatus m = new Native.MemStatus(); m.len = (uint)Marshal.SizeOf(m); Native.GlobalMemoryStatusEx(ref m);
            add(L.T("ram"), L.T("sn_load"), "%", RamLoad); add(L.T("ram"), L.T("sn_used"), "B", m.total - m.avail); add(L.T("ram"), L.T("sn_free"), "B", m.avail); add(L.T("ram"), L.T("sn_commit"), "B", m.totalPage - m.availPage);
        }
        static void ReadDisks(Adder add)
        {
            if (nets == null) nets = Instances("Network Interface");
            foreach (string d in Instances("PhysicalDisk").Where(x => x != "_Total"))
            {
                string g = L.T("disk") + " " + d; Kind(g, "d"); add(g, L.T("sn_active"), "%", Math.Min(100, Math.Max(0, 100 - Counter("PhysicalDisk", "% Idle Time", d)))); add(g, L.T("sn_read"), "B/s", Counter("PhysicalDisk", "Disk Read Bytes/sec", d)); add(g, L.T("sn_write"), "B/s", Counter("PhysicalDisk", "Disk Write Bytes/sec", d));
                double t = DiskTemp(DiskNo(d)); if (t > 0) add(g, L.T("r_temp"), "°C", t);
            }
            foreach (string n in nets)
            {
                // Virtual and unplugged adapters stay hidden until they carry traffic
                double down = Counter("Network Interface", "Bytes Received/sec", n), up = Counter("Network Interface", "Bytes Sent/sec", n); if (down > 0 || up > 0) netSeen.Add(n); if (!netSeen.Contains(n)) continue;
                Kind(n, "n"); add(n, L.T("sn_down"), "B/s", down); add(n, L.T("sn_up"), "B/s", up);
            }
        }
        static string GpuName() { if (gpuName == null) gpuName = SysInfo.MainGpu() ?? L.T("s_gpu"); return gpuName; }
    }

    /// Graphics card temperature as Windows itself gets it from the driver model (also shown in Task Manager)
    internal static class WinGpu
    {
        [StructLayout(LayoutKind.Sequential)] struct Adapter { public uint Handle, Low; public int High; public uint Sources; public int Move; }
        [StructLayout(LayoutKind.Sequential)] struct Enum_ { public uint Count; public IntPtr List; }
        [StructLayout(LayoutKind.Sequential)] struct Query { public uint Handle; public int Type; public IntPtr Data; public uint Size; }
        [StructLayout(LayoutKind.Sequential)] struct Close_ { public uint Handle; }
        [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref Enum_ e);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Query q);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref Close_ c);
        /// One value per adapter that reports a temperature
        public static List<double> Temps()
        {
            List<double> r = new List<double>(); IntPtr list = IntPtr.Zero, data = IntPtr.Zero;
            try
            {
                Enum_ e = new Enum_(); if (D3DKMTEnumAdapters2(ref e) != 0 || e.Count == 0) return r; int size = Marshal.SizeOf(typeof(Adapter)); list = e.List = Marshal.AllocHGlobal((int)e.Count * size); data = Marshal.AllocHGlobal(64); if (D3DKMTEnumAdapters2(ref e) != 0) return r;
                for (int i = 0; i < e.Count; i++)
                {
                    Adapter a = (Adapter)Marshal.PtrToStructure(IntPtr.Add(list, i * size), typeof(Adapter)); for (int k = 0; k < 64; k += 4) Marshal.WriteInt32(data, k, 0);
                    Query q = new Query { Handle = a.Handle, Type = 62, Data = data, Size = 64 }; if (D3DKMTQueryAdapterInfo(ref q) == 0) { double t = Marshal.ReadInt32(data, 56) / 10.0; if (t > 0 && t < 130) r.Add(t); } // tenths of a degree
                    Close_ c = new Close_ { Handle = a.Handle }; D3DKMTCloseAdapter(ref c);
                }
            }
            catch (EntryPointNotFoundException) { }
            finally { if (list != IntPtr.Zero) Marshal.FreeHGlobal(list); if (data != IntPtr.Zero) Marshal.FreeHGlobal(data); }
            return r;
        }
    }

    /// AMD: sensor log of the installed graphics driver.
    internal static class Adl
    {
        delegate IntPtr Malloc(int size); static readonly Malloc malloc = Marshal.AllocCoTaskMem;
        [DllImport("atiadlxx.dll")] static extern int ADL2_Main_Control_Create(Malloc m, int connected, out IntPtr ctx);
        [DllImport("atiadlxx.dll")] static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr ctx, out int n);
        [DllImport("atiadlxx.dll")] static extern int ADL2_New_QueryPMLogData_Get(IntPtr ctx, int adapter, int[] data);
        [DllImport("atiadlxx.dll")] static extern int ADL2_Device_PMLog_Device_Create(IntPtr ctx, int adapter, out uint dev);
        [DllImport("atiadlxx.dll")] static extern int ADL2_Adapter_PMLog_Start(IntPtr ctx, int adapter, byte[] input, byte[] output, uint dev);
        [DllImport("atiadlxx.dll")] static extern int ADL2_Adapter_PMLog_Stop(IntPtr ctx, int adapter, uint dev);
        static IntPtr ctx; static int adapter = -1; static bool off;
        static IntPtr log; static uint logDev; static int logTries; static long logStamp; static DateTime logSeen;
        /// Some cards, such as the RX 6750 XT, leave video memory and VRM temperature out of the normal query, but the driver does write them to its running log.
        /// Returns NaN unless the log is alive and the value is a possible temperature.
        static double Logged(int slot)
        {
            try
            {
                if (log != IntPtr.Zero)
                {
                    long now = Marshal.ReadInt64(log, 8); if (now != logStamp) { logStamp = now; logSeen = DateTime.UtcNow; }
                    if ((DateTime.UtcNow - logSeen).TotalSeconds > 6) { ADL2_Adapter_PMLog_Stop(ctx, adapter, logDev); log = IntPtr.Zero; } // an old value is worse than none
                }
                if (log == IntPtr.Zero)
                {
                    if (logTries >= 3) return double.NaN; logTries++; if (logDev == 0 && ADL2_Device_PMLog_Device_Create(ctx, adapter, out logDev) != 0) { logTries = 3; return double.NaN; }
                    byte[] i = new byte[640], o = new byte[256]; BitConverter.GetBytes((ushort)9).CopyTo(i, 0); BitConverter.GetBytes((ushort)10).CopyTo(i, 2); BitConverter.GetBytes(500u).CopyTo(i, 512); // sensors, then milliseconds between samples
                    if (ADL2_Adapter_PMLog_Start(ctx, adapter, i, o, logDev) != 0) return double.NaN; log = new IntPtr(BitConverter.ToInt64(o, 0)); logSeen = DateTime.UtcNow; return double.NaN;
                }
                if (Marshal.ReadInt32(log, 16 + slot * 8) != 9 + slot) return double.NaN; int v = Marshal.ReadInt32(log, 20 + slot * 8); return v > 0 && v < 130 ? v : double.NaN;
            }
            catch (EntryPointNotFoundException) { logTries = 3; return double.NaN; }
        }

        /// The driver session and the card, opened by the first reading
        internal static bool Handle(out IntPtr c, out int a) { if (ctx == IntPtr.Zero && !off) Read("", delegate { }); c = ctx; a = adapter; return !off && ctx != IntPtr.Zero && adapter >= 0; }
        /// Forgets the driver session; the next reading opens a new one
        internal static void Reset() { ctx = IntPtr.Zero; adapter = -1; off = false; log = IntPtr.Zero; logDev = 0; logTries = 0; }
        public static bool Read(string g, Action<string, string, string, double> add) { return DriverGuard.Run(() => ReadNow(g, add), Reset); }
        static bool ReadNow(string g, Action<string, string, string, double> add)
        {
            if (off) return false;
            try
            {
                int[] d = new int[1 + 256 * 2];
                if (ctx == IntPtr.Zero)
                {
                    int n; if (ADL2_Main_Control_Create(malloc, 1, out ctx) != 0 || ADL2_Adapter_NumberOfAdapters_Get(ctx, out n) != 0) { off = true; return false; }
                    for (int i = 0; i < n && adapter < 0; i++) { Array.Clear(d, 0, d.Length); if (ADL2_New_QueryPMLogData_Get(ctx, i, d) == 0 && d[1 + 8 * 2] != 0) adapter = i; }
                    if (adapter < 0) { off = true; return false; }
                }
                Array.Clear(d, 0, d.Length); if (ADL2_New_QueryPMLogData_Get(ctx, adapter, d) != 0) return false;
                Func<int, double> v = id => d[1 + id * 2] != 0 ? d[2 + id * 2] : double.NaN;
                SensorHub.GpuTemp = v(8); SensorHub.GpuHot = double.IsNaN(v(27)) ? 0 : v(27); SensorHub.GpuLoad = v(19); SensorHub.GpuWatts = double.IsNaN(v(23)) ? 0 : v(23); SensorHub.GpuMhz = v(1); SensorHub.GpuMemMhz = v(2); double memT = v(9), vrmT = v(10); if (double.IsNaN(memT) || memT <= 0) memT = Logged(0); if (double.IsNaN(vrmT) || vrmT <= 0) vrmT = Logged(1); SensorHub.GpuMemTemp = memT; SensorHub.GpuFan = v(14); SensorHub.GpuFanPercent = false;
                add(g, L.T("sn_load"), "%", v(19)); add(g, L.T("r_temp"), "°C", v(8)); add(g, L.T("sn_hot"), "°C", v(27)); add(g, L.T("sn_memtemp"), "°C", memT); add(g, L.T("sn_vrm"), "°C", vrmT); add(g, L.T("sn_clock"), "MHz", v(1)); add(g, L.T("sn_memclock"), "MHz", v(2));
                add(g, L.T("sn_power"), "W", v(23)); add(g, L.T("sn_volt"), "V", v(21) / 1000); add(g, L.T("sn_fan"), "RPM", v(14)); add(g, L.T("sn_fan"), "%", double.NaN);
                return true;
            }
            catch (DllNotFoundException) { off = true; return false; } catch (EntryPointNotFoundException) { off = true; return false; }
        }
    }
    /// NVIDIA: management library of the installed graphics driver.
    /// Hot spot and memory temperature of NVIDIA cards. The public NVML does not give them; this is the driver's own call that HWiNFO
    /// and LibreHardwareMonitor also read. Memory temperature exists on cards with GDDR6X and newer memory.
    internal static class NvApi
    {
        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr Query(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DInit();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DEnum([Out] IntPtr[] gpus, out int count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DSensors(IntPtr gpu, IntPtr data);
        static DSensors sensors; static IntPtr gpu; static uint mask; static bool tried, off; const int Size = 168; // version, mask, 8 reserved, 32 temperatures
        static T Get<T>(uint id) where T : class { IntPtr p = Query(id); return p == IntPtr.Zero ? null : (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T)); }
        static int Call(uint m, int[] temps)
        {
            IntPtr b = Marshal.AllocHGlobal(Size); try { for (int i = 0; i < Size; i += 4) Marshal.WriteInt32(b, i, 0); Marshal.WriteInt32(b, 0, Size | (2 << 16)); Marshal.WriteInt32(b, 4, (int)m); int r = sensors(gpu, b); if (r == 0 && temps != null) Marshal.Copy(new IntPtr(b.ToInt64() + 40), temps, 0, 32); return r; }
            finally { Marshal.FreeHGlobal(b); }
        }
        static bool Ready()
        {
            if (tried) return !off; tried = true; off = true;
            try
            {
                DInit init = Get<DInit>(0x0150E828); DEnum enumGpus = Get<DEnum>(0xE5AC921F); sensors = Get<DSensors>(0x65FE3AAD); if (init == null || enumGpus == null || sensors == null || init() != 0) return false;
                IntPtr[] list = new IntPtr[64]; int n; if (enumGpus(list, out n) != 0 || n < 1) return false; gpu = list[0];
                if (Call(1, null) != 0) return false; int bit = 0; while (bit < 32 && Call(1u << bit, null) == 0) bit++; mask = bit >= 32 ? uint.MaxValue : (1u << bit) - 1; // as many sensors as the card answers for
                off = false; return true;
            }
            catch (DllNotFoundException) { return false; } catch (EntryPointNotFoundException) { return false; } catch (BadImageFormatException) { return false; }
        }
        /// Values come in 1/256 °C: slot 1 is the hot spot, slot 9 the memory
        internal static void Pick(int[] t, out double hot, out double mem)
        {
            Func<int, double> c = i => { if (t == null || i >= t.Length) return double.NaN; double v = t[i] / 256.0; return v > 5 && v < 150 ? v : double.NaN; }; hot = c(1); mem = c(9);
        }
        internal static void Reset() { tried = false; off = false; }
        public static bool Thermal(out double hot, out double mem) { double h = double.NaN, m = double.NaN; bool ok = DriverGuard.Run(() => ThermalNow(out h, out m), Reset); hot = h; mem = m; return ok; }
        static bool ThermalNow(out double hot, out double mem)
        {
            hot = mem = double.NaN; if (!Ready()) return false; int[] t = new int[32];
            try { if (Call(mask, t) != 0) return false; } catch (AccessViolationException) { off = true; return false; } Pick(t, out hot, out mem); return true;
        }
    }

    internal static class Nvml
    {
        [DllImport("nvml.dll")] static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr d);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr d, int type, out uint t);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr d, out uint mw);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetClockInfo(IntPtr d, int type, out uint mhz);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetFanSpeed(IntPtr d, out uint pct);
        [StructLayout(LayoutKind.Sequential)] struct Util_ { public uint gpu, mem; }
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr d, out Util_ u);
        static IntPtr dev; static bool off;
        internal static void Reset() { dev = IntPtr.Zero; off = false; }
        public static bool Read(string g, Action<string, string, string, double> add) { return DriverGuard.Run(() => ReadNow(g, add), Reset); }
        static bool ReadNow(string g, Action<string, string, string, double> add)
        {
            if (off) return false;
            try
            {
                if (dev == IntPtr.Zero && (nvmlInit_v2() != 0 || nvmlDeviceGetHandleByIndex_v2(0, out dev) != 0)) { off = true; return false; }
                SensorHub.GpuMhz = SensorHub.GpuMemMhz = SensorHub.GpuMemTemp = SensorHub.GpuFan = double.NaN; SensorHub.GpuFanPercent = true;
                uint x; Util_ u; if (nvmlDeviceGetUtilizationRates(dev, out u) == 0) { SensorHub.GpuLoad = u.gpu; add(g, L.T("sn_load"), "%", u.gpu); }
                if (nvmlDeviceGetTemperature(dev, 0, out x) == 0) { SensorHub.GpuTemp = x; add(g, L.T("r_temp"), "°C", x); }
                double hot, mem; if (NvApi.Thermal(out hot, out mem)) { if (!double.IsNaN(hot)) { SensorHub.GpuHot = hot; add(g, L.T("sn_hot"), "°C", hot); } if (!double.IsNaN(mem)) { SensorHub.GpuMemTemp = mem; add(g, L.T("sn_memtemp"), "°C", mem); } }
                if (nvmlDeviceGetClockInfo(dev, 0, out x) == 0) { SensorHub.GpuMhz = x; add(g, L.T("sn_clock"), "MHz", x); } if (nvmlDeviceGetClockInfo(dev, 2, out x) == 0) { SensorHub.GpuMemMhz = x; add(g, L.T("sn_memclock"), "MHz", x); }
                if (nvmlDeviceGetPowerUsage(dev, out x) == 0) { SensorHub.GpuWatts = x / 1000.0; add(g, L.T("sn_power"), "W", x / 1000.0); } if (nvmlDeviceGetFanSpeed(dev, out x) == 0) { SensorHub.GpuFan = x; add(g, L.T("sn_fan"), "%", x); }
                return true;
            }
            catch (DllNotFoundException) { off = true; return false; } catch (EntryPointNotFoundException) { off = true; return false; }
        }
    }
}
