using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Khub
{
    /// All processes of one program in a single row
    public class ProcItem : Notify
    {
        public string Path { get; set; }
        public string Name { get; set; }
        public string Why { get; set; }
        public bool Suggested, Window; public List<int> Pids = new List<int>();
        bool on; public Action Changed;
        public bool On { get { return on; } set { if (on == value) return; on = value; Raise("On"); if (Changed != null) Changed(); } }
        double cpu, gpu; long ram; ImageSource icon;
        public double Cpu { get { return cpu; } set { cpu = value; Raise("CpuText"); } }
        public double Gpu { get { return gpu; } set { gpu = value; Raise("GpuText"); } }
        public long Ram { get { return ram; } set { ram = value; Raise("RamText"); } }
        public ImageSource Icon { get { return icon; } set { icon = value; Raise("Icon"); } }
        public string CpuText { get { return L.Pct(cpu.ToString("0.0")); } }
        public string GpuText { get { return L.Pct(gpu.ToString("0.0")); } }
        public string RamText { get { return Util.Size(ram); } }
    }
    public class StartItem : Notify
    {
        public string Name { get; set; }
        public string Command { get; set; }
        public bool Machine; public string Approved, Key; // value under StartupApproved
        public bool Can { get { return !Machine || App.Admin; } }
        public string Where { get { return Can ? Command : L.T("need_admin"); } }
        internal bool on; public bool On { get { return on; } set { if (on == value) return; if (Startup.Set(this, value)) { on = value; History.Startup_(this, value); } Raise("On"); } }
    }

    internal static class Speed
    {
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long c, out long e, out long k, out long u);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);

        // Programs that need not stay in the background and reopen when needed
        static readonly Dictionary<string, string> Known = Make("sp_launcher", "epicgameslauncher epicwebhelper steam steamwebhelper eadesktop eabackgroundservice ealauncher origin battle.net agent upc ubisoftconnect uplaywebcore galaxyclient riotclientservices riotclientux rockstarservice launcher socialclubhelper playnite.desktopapp",
            "sp_updater", "googleupdate googleupdater microsoftedgeupdate braveupdate braveupdater jusched jucheck adobearm adobeupdateservice opera_autoupdate updater update squirrel",
            "sp_helper", "ccxprocess cclibrary creative cloud adobeipcbroker adobenotificationclient coresync phoneexperiencehost yourphone widgets widgetservice gamebar gamebarftserver gamebarpresencewriter xboxpcappft skypeapp cortana msteamsupdate");
        static Dictionary<string, string> Make(params string[] a)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < a.Length; i += 2) foreach (string n in a[i + 1].Split(' ')) d[n] = a[i]; return d;
        }
        static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
        static readonly string[] Guarded = { "windows defender", "\\kaspersky", "\\eset", "\\avast", "\\avg\\", "\\bitdefender", "\\malwarebytes", "\\norton", "\\mcafee", "easyanticheat", "\\riot vanguard" };
        /// Processes of Windows, security software and Khub are never listed.
        public static bool Protected(string path, int session)
        {
            if (string.IsNullOrEmpty(path) || session == 0) return true;
            string p = path.ToLowerInvariant();
            return p.StartsWith(Win.ToLowerInvariant()) || Guarded.Any(p.Contains) || p.Contains("\\windowsapps\\microsoftwindows.") || p == System.Reflection.Assembly.GetExecutingAssembly().Location.ToLowerInvariant();
        }

        static Dictionary<int, long> lastCpu = new Dictionary<int, long>(); static DateTime lastAt;
        static Dictionary<string, CounterSample> lastGpu = new Dictionary<string, CounterSample>(); static bool gpuOk = true;
        public static double GpuTotal;

        public static List<ProcItem> Snapshot()
        {
            Dictionary<int, double> gpu; lock (gpuGate) gpu = Gpus(); Dictionary<string, ProcItem> r = new Dictionary<string, ProcItem>(StringComparer.OrdinalIgnoreCase);
            Dictionary<int, long> cpuNow = new Dictionary<int, long>(); DateTime now = DateTime.UtcNow; double span = (now - lastAt).Ticks * (double)Environment.ProcessorCount;
            foreach (Process p in Process.GetProcesses())
                using (p)
                {
                    try
                    {
                        if (p.SessionId == 0) continue;
                        IntPtr h = OpenProcess(0x1000, false, p.Id); if (h == IntPtr.Zero) continue; string path; long c, e, k, u;
                        try { StringBuilder sb = new StringBuilder(1024); int n = 1024; if (!QueryFullProcessImageName(h, 0, sb, ref n)) continue; path = sb.ToString(); GetProcessTimes(h, out c, out e, out k, out u); }
                        finally { CloseHandle(h); }
                        if (Protected(path, p.SessionId)) continue;
                        ProcItem it; if (!r.TryGetValue(path, out it)) r[path] = it = new ProcItem { Path = path, Name = Nice(path) };
                        it.Pids.Add(p.Id); it.Ram += p.WorkingSet64; if (p.MainWindowHandle != IntPtr.Zero) it.Window = true;
                        cpuNow[p.Id] = k + u; long old; if (lastCpu.TryGetValue(p.Id, out old) && span > 0) it.Cpu += Math.Max(0, 100.0 * (k + u - old) / span);
                        double g; if (gpu.TryGetValue(p.Id, out g)) it.Gpu += g;
                    }
                    catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                }
            lastCpu = cpuNow; lastAt = now;
            foreach (ProcItem it in r.Values)
            {
                string why; bool known = Known.TryGetValue(System.IO.Path.GetFileNameWithoutExtension(it.Path), out why);
                it.Suggested = known && !it.Window; it.Why = it.Suggested ? L.T(why) : it.Window ? L.T("sp_open") : L.T("sp_back");
            }
            return r.Values.OrderByDescending(x => x.Ram).ToList();
        }
        static readonly Dictionary<string, string> names = new Dictionary<string, string>();
        internal static string Nice(string path)
        {
            string n; if (names.TryGetValue(path, out n)) return n;
            try { n = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch { n = null; }
            return names[path] = string.IsNullOrWhiteSpace(n) ? System.IO.Path.GetFileNameWithoutExtension(path) : n.Trim();
        }
        /// GPU usage per process (busiest engine), from the counters Task Manager uses
        static readonly object gpuGate = new object();
        public static double GpuLoad() { lock (gpuGate) { Gpus(); return GpuTotal; } }
        /// Work of one program on the graphics card since the last reading
        public static double GpuOf(int pid) { lock (gpuGate) { double v; return Gpus().TryGetValue(pid, out v) ? v : 0; } }
        public static string PathOf(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return null;
            try { StringBuilder sb = new StringBuilder(1024); int n = 1024; return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; } finally { CloseHandle(h); }
        }
        static Dictionary<int, double> Gpus()
        {
            Dictionary<int, double> r = new Dictionary<int, double>(); if (!gpuOk) return r;
            try
            {
                InstanceDataCollection d = new PerformanceCounterCategory("GPU Engine").ReadCategory()["Utilization Percentage"];
                Dictionary<string, CounterSample> now = new Dictionary<string, CounterSample>(); Dictionary<string, double> engines = new Dictionary<string, double>();
                foreach (InstanceData i in d.Values)
                {
                    now[i.InstanceName] = i.Sample; CounterSample old; if (!lastGpu.TryGetValue(i.InstanceName, out old)) continue;
                    double v = CounterSample.Calculate(old, i.Sample); if (v <= 0) continue;
                    Match m = Regex.Match(i.InstanceName, @"^pid_(\d+)_(.*)$"); if (!m.Success) continue;
                    int pid = int.Parse(m.Groups[1].Value); double o; r.TryGetValue(pid, out o); r[pid] = Math.Min(100, Math.Max(o, v));
                    engines.TryGetValue(m.Groups[2].Value, out o); engines[m.Groups[2].Value] = o + v;
                }
                lastGpu = now; GpuTotal = engines.Count == 0 ? 0 : Math.Min(100, engines.Values.Max());
            }
            catch { gpuOk = false; }
            return r;
        }

        /// Closes politely first; with force, ends what remains. Returns the number still running.
        public static int Close(ProcItem it, bool force)
        {
            List<Process> ps = new List<Process>(); bool asked = false;
            foreach (int id in it.Pids)
                try
                {
                    Process p = Process.GetProcessById(id);
                    // The id may belong to another program by now
                    if (!SamePath(id, it.Path)) { p.Dispose(); continue; }
                    ps.Add(p); if (p.MainWindowHandle != IntPtr.Zero) asked |= p.CloseMainWindow();
                }
                catch (ArgumentException) { } catch (InvalidOperationException) { }
            Stopwatch s = Stopwatch.StartNew(); if (asked) while (s.ElapsedMilliseconds < 4000 && ps.Any(Alive)) Thread.Sleep(100);
            int left = 0;
            foreach (Process p in ps)
                using (p)
                    try { if (!Alive(p)) continue; if (asked && !force) { left++; continue; } p.Kill(); if (!p.WaitForExit(3000)) left++; }
                    catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { left++; }
            return left;
        }
        static bool Alive(Process p) { try { return !p.HasExited; } catch (System.ComponentModel.Win32Exception) { return true; } catch (InvalidOperationException) { return false; } }
        static bool SamePath(int pid, string path)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); if (h == IntPtr.Zero) return false;
            try { StringBuilder sb = new StringBuilder(1024); int n = 1024; return QueryFullProcessImageName(h, 0, sb, ref n) && sb.ToString().Equals(path, StringComparison.OrdinalIgnoreCase); } finally { CloseHandle(h); }
        }
    }

    /// Uses the same registry values as Task Manager's "Startup apps", so it is reversible.
    internal static class Startup
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Appr = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        static RegistryKey Base(bool machine) { return RegistryKey.OpenBaseKey(machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64); }
        public static List<StartItem> List()
        {
            List<StartItem> r = new List<StartItem>();
            Reg(r, false, Run, "Run"); Reg(r, true, Run, "Run"); Reg(r, true, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32");
            Dir(r, false, Environment.SpecialFolder.Startup); Dir(r, true, Environment.SpecialFolder.CommonStartup);
            return r.OrderBy(x => x.Name).ToList();
        }
        static void Reg(List<StartItem> r, bool machine, string path, string ap)
        {
            using (RegistryKey b = Base(machine)) using (RegistryKey k = b.OpenSubKey(path)) if (k != null)
                foreach (string n in k.GetValueNames()) if (n != "") Add(r, new StartItem { Name = n, Key = n, Command = Convert.ToString(k.GetValue(n)), Machine = machine, Approved = Appr + ap });
        }
        static void Dir(List<StartItem> r, bool machine, Environment.SpecialFolder f)
        {
            string d = Environment.GetFolderPath(f); if (d == "" || !Directory.Exists(d)) return;
            foreach (string x in Directory.GetFiles(d)) if (!x.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase))
                Add(r, new StartItem { Name = System.IO.Path.GetFileNameWithoutExtension(x), Key = System.IO.Path.GetFileName(x), Command = x, Machine = machine, Approved = Appr + "StartupFolder" });
        }
        static void Add(List<StartItem> r, StartItem i)
        {
            using (RegistryKey b = Base(i.Machine)) using (RegistryKey k = b.OpenSubKey(i.Approved))
            { byte[] v = k == null ? null : k.GetValue(i.Key) as byte[]; i.on = v == null || v.Length == 0 || (v[0] & 1) == 0; } // odd: disabled
            r.Add(i);
        }
        public static bool Set(StartItem i, bool on)
        {
            try
            {
                byte[] v = new byte[12]; v[0] = (byte)(on ? 2 : 3); if (!on) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(v, 4);
                using (RegistryKey b = Base(i.Machine)) using (RegistryKey k = b.CreateSubKey(i.Approved)) k.SetValue(i.Key, v, RegistryValueKind.Binary);
                return true;
            }
            catch (UnauthorizedAccessException) { return false; } catch (System.Security.SecurityException) { return false; }
        }
    }

    internal partial class MainWindow
    {
        readonly ObservableCollection<ProcItem> procs = new ObservableCollection<ProcItem>(); bool procBusy, closing;

        void InitSpeed()
        {
            ListView l = F<ListView>("QList"); l.ItemsSource = procs; Fill("QList", 1); Fill("QStart", 1); Sortable("QList");
            Btn("QPick").Click += delegate { foreach (ProcItem p in procs) p.On = p.Suggested; SpeedButtons(); if (!procs.Any(p => p.Suggested)) Txt("QInfo").Text = L.T("sp_nosug"); };
            Btn("QClose").Click += delegate { CloseProcs(); };
            RoutedEventHandler tab = delegate
            {
                bool s = Checked("QTab2"); F<FrameworkElement>("QRunV").Visibility = s ? Visibility.Collapsed : Visibility.Visible; F<FrameworkElement>("QStartV").Visibility = s ? Visibility.Visible : Visibility.Collapsed;
                if (s) F<ListView>("QStart").ItemsSource = Startup.List();
            };
            F<RadioButton>("QTab1").Checked += tab; F<RadioButton>("QTab2").Checked += tab; SpeedButtons();
        }
        async Task RefreshProcs()
        {
            if (procBusy) return; procBusy = true;
            try
            {
                List<ProcItem> now = await Task.Run(() => { gpuHeat = SensorHub.GpuTempOnly(); return Speed.Snapshot(); }); if (closing) return; bool first = procs.Count == 0;
                for (int i = procs.Count - 1; i >= 0; i--) if (!now.Any(n => n.Path == procs[i].Path)) procs.RemoveAt(i);
                foreach (ProcItem n in now)
                {
                    ProcItem o = procs.FirstOrDefault(x => x.Path == n.Path);
                    if (o == null) { n.Changed = SpeedButtons; n.Icon = Icons.ForFile(n.Path, false); procs.Add(n); }
                    else { o.Pids = n.Pids; o.Cpu = n.Cpu; o.Gpu = n.Gpu; o.Ram = n.Ram; o.Window = n.Window; o.Suggested = n.Suggested; if (o.Why != n.Why) { o.Why = n.Why; o.Raise("Why"); } }
                }
                string ram; double c = SysInfo.Cpu(), r = SysInfo.Ram(out ram);
                Meters(c, r, ram, Speed.GpuTotal);
                if (first) SpeedButtons();
            }
            finally { procBusy = false; }
        }
        void SpeedButtons()
        {
            List<ProcItem> s = procs.Where(p => p.On).ToList(); Btn("QClose").IsEnabled = s.Count > 0 && !closing;
            Txt("QInfo").Text = s.Count == 0 ? Fmt("sp_info", procs.Count(p => p.Suggested)) : Fmt("sp_sel", s.Count, Util.Size(s.Sum(p => p.Ram)), s.Sum(p => p.Cpu).ToString("0.0"));
        }
        async void CloseProcs()
        {
            List<ProcItem> s = procs.Where(p => p.On).ToList(); if (s.Count == 0) return; bool force = Checked("QForce");
            string names = string.Join("\n", s.Take(10).Select(p => "• " + p.Name)) + (s.Count > 10 ? "\n…" : "");
            if (!Ask(Fmt("sp_ask", names) + (s.Any(p => p.Window) ? "\n\n" + L.T(force ? "sp_warnforce" : "sp_warn") : ""))) return;
            closing = true; Btn("QClose").IsEnabled = false; Txt("QInfo").Text = L.T("sp_closing"); long ram = s.Sum(p => p.Ram);
            int left = await Task.Run(() => s.Sum(p => Speed.Close(p, force)));
            History.Add("close", string.Join(", ", s.Select(p => p.Name)), ""); closing = false; foreach (ProcItem p in s) p.On = false; await RefreshProcs();
            long still = procs.Where(p => s.Any(x => x.Path == p.Path)).Sum(p => p.Ram);
            Txt("QInfo").Text = Fmt("sp_done", Util.Size(Math.Max(0, ram - still))) + (left > 0 ? " " + Fmt("sp_left", left) : "");
        }
    }
}
