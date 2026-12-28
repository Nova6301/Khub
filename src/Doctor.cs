using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Khub
{
    /// One result of the problem finder: 0 fine, 1 worth knowing, 2 should be fixed, 3 serious
    public class Finding
    {
        public int Level; internal int Page = -1; internal string Open;
        public string Title { get; set; }
        public string Text { get; set; }
        public string Button { get; set; }
        public string ButtonVis { get { return Button == null ? "Collapsed" : "Visible"; } }
        public string Glyph { get { return Level == 0 ? "\uE73E" : Level == 1 ? "\uE946" : "\uE7BA"; } }
        public string Color { get { return Level == 0 ? "#35B89F" : Level == 1 ? "#8D9BF5" : Level == 2 ? "#E0A84A" : "#E5675F"; } }
    }

    /// A crash or sudden shutdown from the Windows log, in plain words
    public class CrashItem
    {
        public DateTime When; internal string Kind; internal uint Code; internal int Count = 1; internal List<DateTime> Dates = new List<DateTime>();
        internal int Since(DateTime t) { return Dates.Count == 0 ? When > t ? Count : 0 : Dates.Count(x => x > t); }
        public string WhenText { get { return When.ToString("dd.MM.yyyy HH:mm"); } }
        public string Title { get; set; }
        public string Why { get; set; }
        public string Todo { get; set; }
        public string Detail { get; set; }
    }

    internal static class Crashes
    {
        // Stop codes grouped by what usually causes them. The names are the official ones.
        static readonly Dictionary<uint, string[]> Codes = new Dictionary<uint, string[]>();
        static void Add(string group, params object[] a) { for (int i = 0; i < a.Length; i += 2) Codes[Convert.ToUInt32(a[i])] = new string[] { group, (string)a[i + 1] }; }
        static Crashes()
        {
            Add("drv", 0x0A, "IRQL_NOT_LESS_OR_EQUAL", 0xD1, "DRIVER_IRQL_NOT_LESS_OR_EQUAL", 0x7E, "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", 0x1E, "KMODE_EXCEPTION_NOT_HANDLED", 0x3B, "SYSTEM_SERVICE_EXCEPTION", 0x8E, "KERNEL_MODE_EXCEPTION_NOT_HANDLED", 0xC4, "DRIVER_VERIFIER_DETECTED_VIOLATION", 0xCE, "DRIVER_UNLOADED_WITHOUT_CANCELLING_PENDING_OPERATIONS", 0xD5, "DRIVER_PAGE_FAULT_IN_FREED_SPECIAL_POOL", 0xFC, "ATTEMPTED_EXECUTE_OF_NOEXECUTE_MEMORY", 0x139, "KERNEL_SECURITY_CHECK_FAILURE", 0xBE, "ATTEMPTED_WRITE_TO_READONLY_MEMORY");
            Add("mem", 0x1A, "MEMORY_MANAGEMENT", 0x50, "PAGE_FAULT_IN_NONPAGED_AREA", 0x4E, "PFN_LIST_CORRUPT", 0xC2, "BAD_POOL_CALLER", 0x19, "BAD_POOL_HEADER", 0xC5, "DRIVER_CORRUPTED_EXPOOL", 0x13A, "KERNEL_MODE_HEAP_CORRUPTION", 0x12B, "FAULTY_HARDWARE_CORRUPTED_PAGE", 0x7F, "UNEXPECTED_KERNEL_MODE_TRAP");
            Add("gpu", 0x116, "VIDEO_TDR_FAILURE", 0x117, "VIDEO_TDR_TIMEOUT_DETECTED", 0x119, "VIDEO_SCHEDULER_INTERNAL_ERROR", 0x113, "VIDEO_DXGKRNL_FATAL_ERROR", 0x10E, "VIDEO_MEMORY_MANAGEMENT_INTERNAL", 0xEA, "THREAD_STUCK_IN_DEVICE_DRIVER", 0x141, "VIDEO_ENGINE_TIMEOUT_DETECTED");
            Add("disk", 0x7A, "KERNEL_DATA_INPAGE_ERROR", 0x77, "KERNEL_STACK_INPAGE_ERROR", 0x24, "NTFS_FILE_SYSTEM", 0xF4, "CRITICAL_OBJECT_TERMINATION", 0x7B, "INACCESSIBLE_BOOT_DEVICE", 0x154, "UNEXPECTED_STORE_EXCEPTION");
            Add("hw", 0x124, "WHEA_UNCORRECTABLE_ERROR", 0x101, "CLOCK_WATCHDOG_TIMEOUT", 0x9C, "MACHINE_CHECK_EXCEPTION");
            Add("slow", 0x133, "DPC_WATCHDOG_VIOLATION", 0x9F, "DRIVER_POWER_STATE_FAILURE", 0xA0, "INTERNAL_POWER_ERROR");
            Add("sys", 0xEF, "CRITICAL_PROCESS_DIED", 0xF7, "DRIVER_OVERRAN_STACK_BUFFER", 0xC000021A, "STATUS_SYSTEM_PROCESS_TERMINATED");
        }
        internal static string GroupOf(uint code) { string[] g; if (Codes.TryGetValue(code & 0xEFFFFFFF, out g) || Codes.TryGetValue(code, out g)) return g[0]; return "other"; }
        internal static CrashItem Blue(DateTime when, uint code)
        {
            string[] g; string name = Codes.TryGetValue(code & 0xEFFFFFFF, out g) || Codes.TryGetValue(code, out g) ? g[1] : ""; string k = GroupOf(code);
            return new CrashItem { When = when, Kind = "blue", Code = code, Title = L.T("cr_blue"), Why = L.T("cw_" + k), Todo = L.T("ct_do_" + k), Detail = ("0x" + code.ToString("X") + " " + name).Trim() };
        }
        internal static CrashItem Other(DateTime when, string kind, string detail) { return new CrashItem { When = when, Kind = kind, Title = L.T("cr_" + kind), Why = L.T("cw_" + kind), Todo = L.T("ct_do_" + kind), Detail = detail ?? "" }; }

        static IEnumerable<EventRecord> Log(string log, string where, int days)
        {
            List<EventRecord> r = new List<EventRecord>(); string q = "*[System[TimeCreated[timediff(@SystemTime) <= " + (days * 86400000L).ToString(CultureInfo.InvariantCulture) + "] and (" + where + ")]]";
            try { using (EventLogReader e = new EventLogReader(new EventLogQuery(log, PathType.LogName, q) { ReverseDirection = true })) for (EventRecord x = e.ReadEvent(); x != null && r.Count < 400; x = e.ReadEvent()) r.Add(x); }
            catch (EventLogException) { } catch (UnauthorizedAccessException) { }
            return r;
        }
        static string Data(string xml, string name) { Match m = Regex.Match(xml, "<Data Name=['\"]" + name + "['\"]>([^<]*)<"); return m.Success ? m.Groups[1].Value : ""; }
        static uint Number(string s) { uint v; s = s.Trim(); return s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? uint.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) ? v : 0 : uint.TryParse(s, out v) ? v : 0; }

        /// Blue screens, sudden power loss, graphics driver resets, hardware errors and programs that crash repeatedly
        public static List<CrashItem> Read(int days)
        {
            List<CrashItem> r = new List<CrashItem>();
            foreach (EventRecord e in Log("System", "(Provider[@Name='Microsoft-Windows-WER-SystemErrorReporting' or @Name='BugCheck'] and EventID=1001) or (Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41) or (Provider[@Name='Display'] and EventID=4101) or (Provider[@Name='Microsoft-Windows-WHEA-Logger'] and (EventID=1 or EventID=17 or EventID=18 or EventID=19 or EventID=47))", days))
                using (e)
                {
                    DateTime t = e.TimeCreated ?? DateTime.MinValue; string xml = e.ToXml();
                    if (e.Id == 1001) { Match m = Regex.Match(xml, @"0x([0-9a-fA-F]{8,16})\s*\("); if (m.Success) r.Add(Blue(t, (uint)Convert.ToUInt64(m.Groups[1].Value, 16))); }
                    else if (e.Id == 41) { uint code = Number(Data(xml, "BugcheckCode")); if (code != 0) r.Add(Blue(t, code)); else { string b = Data(xml, "PowerButtonTimestamp"); uint going = Number(Data(xml, "SleepInProgress")); r.Add(Other(t, going != 0 ? "off" : b != "" && b != "0" ? "button" : "power", "")); } /* going: Windows was already shutting down or asleep */ }
                    else if (e.Id == 4101) r.Add(Other(t, "display", "")); else r.Add(Other(t, e.Id == 18 || e.Id == 1 ? "hwbad" : "hwfix", "WHEA " + e.Id));
                }
            r = Merge(r); List<string[]> apps = new List<string[]>();
            foreach (EventRecord e in Log("Application", "Provider[@Name='Application Error'] and EventID=1000", days)) using (e) try { if (e.Properties.Count > 6) apps.Add(new string[] { Convert.ToString(e.Properties[0].Value), Convert.ToString(e.Properties[3].Value), (e.TimeCreated ?? DateTime.MinValue).Ticks.ToString(), Convert.ToString(e.Properties[6].Value) }); } catch (EventLogException) { }
            foreach (IGrouping<string, string[]> g in apps.GroupBy(x => x[0].ToLowerInvariant()).Where(x => x.Count() >= 3).OrderByDescending(x => x.Count()).Take(5)) r.Add(App(g.First()[0], g.Select(x => x[1]).ToList(), new DateTime(g.Max(x => long.Parse(x[2]))), g.Count()));
            return r.OrderByDescending(x => x.When).ToList();
        }
        internal static CrashItem App(string exe, List<string> modules, DateTime last, int count)
        {
            string top = modules.GroupBy(x => x.ToLowerInvariant()).OrderByDescending(x => x.Count()).First().Key; bool gpu = Regex.IsMatch(top, "^(atidxx|atiumd|amdxx|amdxc|amdvlk|aticfx|nvwgf|nvoglv|nvd3d|nvlddm|igd|d3d1|dxgi)"), self = top == exe.ToLowerInvariant();
            return new CrashItem { When = last, Kind = "app", Count = count, Title = string.Format(L.T("cr_app"), exe, count), Why = L.T(gpu ? "cw_appgpu" : self ? "cw_appself" : "cw_app"), Todo = L.T(gpu ? "ct_do_gpu" : "ct_do_app"), Detail = top };
        }
        /// Windows writes the same crash twice; after that, equal ones become one line with their dates
        internal static List<CrashItem> Merge(List<CrashItem> l)
        {
            List<CrashItem> blue = l.Where(x => x.Kind == "blue").ToList(), r = new List<CrashItem>();
            foreach (CrashItem c in l.OrderByDescending(x => x.When))
            {
                if (c.Kind == "blue" && r.Any(x => x.Kind == "blue" && Math.Abs((x.When - c.When).TotalMinutes) < 15)) continue; if ((c.Kind == "power" || c.Kind == "button" || c.Kind == "off") && blue.Any(x => Math.Abs((x.When - c.When).TotalMinutes) < 15)) continue; r.Add(c);
            }
            List<CrashItem> one = new List<CrashItem>();
            foreach (IGrouping<string, CrashItem> g in r.GroupBy(x => x.Kind + x.Code))
            {
                CrashItem c = g.OrderByDescending(x => x.When).First(); c.Dates = g.Select(x => x.When).OrderByDescending(x => x).ToList(); c.Count = c.Dates.Count; one.Add(c); if (c.Count == 1) continue;
                c.Title += " ×" + c.Count; c.Detail = (c.Detail + " · " + string.Format(L.T("cr_dates"), string.Join(", ", c.Dates.Take(4).Select(x => x.ToString("d MMM HH:mm"))))).Trim(' ', '·');
            }
            return one;
        }
    }

    internal static class Doctor
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; public ushort Spec, Driver, Size, Extra; public uint Fields; public int X, Y; public uint Orient, Fixed; public short Color, Duplex, YRes, TT, Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form; public ushort Log; public uint Bits, Width, Height, Flags, Hz, A, B, C, D, E, F, G, H;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DevMode m);
        static Finding F(int level, string key, string text, int page = -1, string open = null) { return new Finding { Level = level, Title = L.T("dr_" + key), Text = text, Page = page, Open = open, Button = level > 0 && (page >= 0 || open != null) ? L.T(page >= 0 ? "dr_go" : "dr_open") : null }; }
        static string Fmt(string k, params object[] a) { return string.Format(L.T(k), a); }

        static readonly int[] Speeds = { 2133, 2400, 2666, 2800, 2933, 3000, 3200, 3333, 3466, 3600, 3733, 3800, 4000, 4133, 4266, 4400, 4600, 4800, 5000, 5200, 5333, 5600, 5800, 6000, 6200, 6400, 6600, 6800, 7000, 7200, 7600, 7800, 8000, 8200, 8400 };
        /// Speed printed in the part number, 0 if it is not there for sure
        internal static int Printed(string part)
        {
            part = (part ?? "").ToUpperInvariant(); Match k = Regex.Match(part, @"^KF[3-5](\d{2})[CS]"); if (k.Success) return int.Parse(k.Groups[1].Value) * 100; // Kingston: KF432C16 is 3200
            foreach (Match m in Regex.Matches(part, @"(?<!\d)\d{4}(?!\d)")) if (Speeds.Contains(int.Parse(m.Value))) return int.Parse(m.Value); return 0;
        }
        internal static Finding RamSpeed(List<Bios.Module> m)
        {
            if (m.Count == 0 || m[0].Speed == 0) return null; int now = m.Min(x => x.Speed), can = m.Min(x => Math.Max(Printed(x.Part), x.Rated));
            return can > now + 100 ? F(2, "xmp", Fmt("dr_xmp_no", now, can)) : F(0, "xmp", Fmt("dr_xmp_ok", now));
        }
        internal static Finding RamCount(List<Bios.Module> m, int slots) { return m.Count == 0 ? null : m.Count == 1 && slots > 1 ? F(2, "ram", Fmt("dr_ram_one", Util.Size(m[0].Size), m[0].Type, m[0].Speed)) : F(0, "ram", Fmt("dr_ram_ok", m.Count)); }
        internal static Finding Hz(string screen, int now, int max) { return max > now + 5 ? F(2, "hz", Fmt("dr_hz_no", screen, now, max), -1, "ms-settings:display-advanced") : F(0, "hz", Fmt("dr_hz_ok", screen, now)); }
        internal static Finding Space(string drive, long free, long total) { double p = 100.0 * free / Math.Max(1, total); return p < 10 ? F(p < 5 ? 3 : 2, "space", Fmt("dr_space_no", drive, Util.Size(free), L.Pct(p.ToString("0"))), 0) : null; }

        static List<Finding> Screens()
        {
            List<Finding> r = new List<Finding>(); int n = 0;
            foreach (System.Windows.Forms.Screen s in System.Windows.Forms.Screen.AllScreens)
            {
                n++; DevMode c = new DevMode(); c.Size = (ushort)Marshal.SizeOf(typeof(DevMode)); if (!EnumDisplaySettings(s.DeviceName, -1, ref c) || c.Hz < 2) continue; uint max = c.Hz;
                DevMode m = new DevMode(); m.Size = c.Size; for (int i = 0; EnumDisplaySettings(s.DeviceName, i, ref m); i++) if (m.Width == c.Width && m.Height == c.Height && m.Bits == c.Bits && (m.Flags & 2) == 0) max = Math.Max(max, m.Hz);
                r.Add(Hz(Fmt("dr_screen", n), (int)c.Hz, (int)max));
            }
            return r;
        }
        /// Every check stands alone: one that fails is left out, it never counts as "fine"
        public static List<Finding> Run(Action<string> progress, out List<CrashItem> crashes)
        {
            List<Finding> r = new List<Finding>(); Action<Func<IEnumerable<Finding>>> check = f => { try { IEnumerable<Finding> x = f(); if (x != null) r.AddRange(x.Where(y => y != null)); } catch (Exception e) { CrashLog.Write(e, "doctor"); } }; Func<Finding, Finding[]> one = f => new Finding[] { f };
            progress(L.T("dr_p_hw")); Bios b = Bios.Read();
            if (b != null) { check(() => one(RamCount(b.Modules(), b.Slots))); check(() => one(RamSpeed(b.Modules()))); }
            check(Screens);
            check(() => { BatteryInfo bt = Portable.Battery(); return bt == null || double.IsNaN(bt.Health) ? null : one(F(bt.Level, "batt", Fmt("dr_batt_t", bt.HealthText, bt.Verdict) + (bt.Cycles >= 0 ? " " + Fmt("dr_batt_c", bt.Cycles.ToString("N0")) : ""))); });
            check(() => { List<Finding> l = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => Space(d.Name.TrimEnd('\\'), d.TotalFreeSpace, d.TotalSize)).Where(x => x != null).ToList(); return l.Count > 0 ? l : one(F(0, "space", L.T("dr_space_ok"))).ToList(); });
            check(() =>
            {
                List<Finding> l = new List<Finding>(); string sys = Environment.SystemDirectory.Substring(0, 2); List<DiskItem> d = SysInfo.Disks(); if (d.Count == 0) return null;
                foreach (DiskItem x in d.Where(x => x.Level > 0)) l.Add(F(x.Level + 1, "disk", x.Name + " · " + x.Health, 4)); if (l.Count == 0) l.Add(F(0, "disk", d.Any(x => x.Health.StartsWith("Windows:") || x.Health == L.T("h_unread")) ? L.T("dr_disk_part") : L.T("dr_disk_ok")));
                if (d.Any(x => x.Sub.StartsWith("HDD") && x.Sub.Contains(sys))) l.Add(F(2, "hdd", L.T("dr_hdd_no"))); return l;
            });
            progress(L.T("dr_p_win"));
            check(() => { Native.MemStatus m = new Native.MemStatus(); m.len = (uint)Marshal.SizeOf(m); Native.GlobalMemoryStatusEx(ref m); return one(m.load >= 85 ? F(2, "mem", Fmt("dr_mem_no", L.Pct(m.load)), 10) : F(0, "mem", Fmt("dr_mem_ok", L.Pct(m.load)))); });
            check(() => { int n = Startup.List().Count(x => x.On); return one(n > 12 ? F(1, "start", Fmt("dr_start_no", n), 10) : F(0, "start", Fmt("dr_start_ok", n))); });
            check(() => { double d = Native.GetTickCount64() / 86400000.0; return one(d > 14 ? F(1, "up", Fmt("dr_up_no", (int)d)) : F(0, "up", L.T("dr_up_ok"))); });
            check(() => { Guid g = GamePower.Active(); return one(g == GamePower.Saver ? F(2, "power", L.T("dr_power_no"), -1, "ms-settings:powersleep") : F(0, "power", L.T("dr_power_ok"))); });
            check(() => SysInfo.DoctorDevices().Select(x => F(x == "" ? 0 : 2, "dev", x == "" ? L.T("dr_dev_ok") : x, x == "" ? -1 : 9)));
            check(() => { double age; string name = SysInfo.GpuDriverAge(out age); return name == null ? null : one(age > 365 ? F(1, "gdrv", Fmt("dr_gdrv_no", name, (int)(age / 30.4)), 9) : F(0, "gdrv", Fmt("dr_gdrv_ok", name))); });
            check(() => NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType == NetworkInterfaceType.Ethernet && n.Speed > 0 && n.Speed <= 100000000 && n.GetIPProperties().GatewayAddresses.Count > 0).Take(1).Select(n => F(2, "cable", Fmt("dr_cable_no", n.Speed / 1000000))));
            check(() => one(WinState.Get().Check()));
            progress(L.T("dr_p_heat"));
            check(() => { double g = SensorHub.GpuTempOnly(); return g <= 0 ? null : one(g >= 88 ? F(3, "gheat", Fmt("dr_heat_no", g.ToString("0")), 12) : F(0, "gheat", g.ToString("0") + " °C")); });
            check(() => { List<double> t = SensorHub.CpuTemps(); return t.Count == 0 ? null : one(t[0] >= 95 ? F(3, "cheat", Fmt("dr_heat_no", t[0].ToString("0")), 12) : F(0, "cheat", t[0].ToString("0") + " °C")); });
            check(() => { string t = TempLog.Trend(TempLog.Read(), DateTime.UtcNow); return t == null ? null : one(F(2, "trend", t, 23)); });
            progress(L.T("dr_p_crash")); List<CrashItem> c = new List<CrashItem>(); check(() =>
            {
                c = Crashes.Read(60); DateTime month = DateTime.Now.AddDays(-30); int blue = c.Where(x => x.Kind == "blue" || x.Kind == "power").Sum(x => x.Since(month)), hw = c.Where(x => x.Kind == "hwbad").Sum(x => x.Since(month)), cut = c.Where(x => x.Kind == "off").Sum(x => x.Since(month)); List<Finding> l = new List<Finding>();
                if (blue > 0) l.Add(F(blue > 2 ? 3 : 2, "crash", Fmt("dr_crash_no", blue))); else l.Add(F(0, "crash", L.T("dr_crash_ok"))); if (cut > 2) l.Add(F(2, "off", Fmt("dr_off_no", cut))); if (hw > 0) l.Add(F(3, "hwerr", Fmt("dr_hwerr_no", hw))); return l;
            });
            crashes = c; return r.OrderByDescending(x => x.Level).ToList();
        }
    }

    internal static partial class SysInfo
    {
        /// Devices Windows reports a fault for; one empty text if there are none
        public static List<string> DoctorDevices()
        {
            List<string> r = Q("SELECT Name,DeviceID,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode<>0").Where(o => N(o, "ConfigManagerErrorCode") != 45 && N(o, "ConfigManagerErrorCode") != 22).Select(o => (S(o, "Name") == "" ? S(o, "DeviceID") : S(o, "Name")) + " · " + string.Format(L.T("dev_err"), S(o, "ConfigManagerErrorCode"))).Take(5).ToList(); if (r.Count == 0) r.Add(""); return r;
        }
        public static string GpuDriverAge(out double days)
        {
            days = 0; System.Management.ManagementObject o = Q("SELECT Name,DriverDate FROM Win32_VideoController").OrderByDescending(x => Vram(S(x, "Name"))).FirstOrDefault(); DateTime d; if (o == null || S(o, "DriverDate").Length < 8 || !DateTime.TryParseExact(S(o, "DriverDate").Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return null;
            days = (DateTime.Today - d).TotalDays; return S(o, "Name");
        }
    }

    internal partial class MainWindow
    {
        bool doctorBusy, doctorDone;
        void InitDoctor()
        {
            Btn("JScan").Click += delegate { RunDoctor(); };
            F<ItemsControl>("JList").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => { Button b = e.OriginalSource as Button; Finding f = b == null ? null : b.DataContext as Finding; if (f == null) return; if (f.Page >= 0) Go(f.Page); else if (f.Open != null) try { Process_(f.Open); } catch (System.ComponentModel.Win32Exception) { } }));
            ToggleButton g = F<ToggleButton>("JGoodOpen"); g.Checked += delegate { F<Fold>("JGoodBody").IsOpen = true; }; g.Unchecked += delegate { F<Fold>("JGoodBody").IsOpen = false; };
        }
        async void RunDoctor()
        {
            if (doctorBusy) return; doctorBusy = doctorDone = true; Btn("JScan").IsEnabled = false; List<CrashItem> c = null; List<Finding> r = null;
            try { r = await Task.Run(() => Doctor.Run(s => Window.Dispatcher.BeginInvoke((Action)(() => { if (doctorBusy) Txt("JInfo").Text = s; })), out c)); ShowDoctor(r, c); }
            finally { doctorBusy = false; Btn("JScan").IsEnabled = true; Btn("JScan").Content = L.T("rescan"); }
        }
        internal void ShowDoctor(List<Finding> r, List<CrashItem> c)
        {
            List<Finding> bad = r.Where(x => x.Level > 0).ToList(), good = r.Where(x => x.Level == 0).ToList(); int fix = bad.Count(x => x.Level > 1); Settings.Set("doc_bad", fix);
            Txt("JInfo").Text = fix == 0 ? Fmt("dr_fine", r.Count) : Fmt("dr_found", fix, r.Count); F<ItemsControl>("JList").ItemsSource = bad; F<ItemsControl>("JGood").ItemsSource = good; Show_("JGoodCard", good.Count > 0); Txt("JGoodT").Text = Fmt("dr_good", good.Count);
            F<ItemsControl>("JCrash").ItemsSource = c.Take(12).ToList(); Show_("JCrashBox", true); Show_("JNoCrash", c.Count == 0);
        }
    }
}
