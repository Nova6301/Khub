using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Khub
{
    public class Tile { public string Glyph { get; set; } public string Title { get; set; } public string Main { get; set; } public string Sub { get; set; } }

    public class Section : Notify
    {
        public string Title { get; set; }
        /// Where the values come from
        public string Source { get; set; }
        public List<Row> All = new List<Row>();
        List<Row> shown; bool open;
        public List<Row> Rows { get { return shown ?? All; } }
        public bool Open { get { return open; } set { open = value; Raise("Open"); Raise("Arrow"); } }
        public string Arrow { get { return open ? "\uE70E" : "\uE70D"; } }
        public string Vis { get { return Rows.Count > 0 ? "Visible" : "Collapsed"; } }
        public string CountText { get { return Rows.Count.ToString(); } }
        bool before;
        public void Filter(string q)
        {
            if (q == "") { if (shown != null) { shown = null; Open = before; } }
            else
            {
                if (shown == null) before = open;
                CompareInfo c = CultureInfo.CurrentCulture.CompareInfo;
                shown = All.Where(r => c.IndexOf(Title + " " + r.Key + " " + r.Value, q, CompareOptions.IgnoreCase) >= 0).ToList(); Open = true;
            }
            Raise("Rows"); Raise("Vis"); Raise("CountText");
        }
    }

    internal static partial class SysInfo
    {
        [DllImport("kernel32.dll")] static extern bool GetFirmwareType(out int type);
        const string Nt = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

        static string Date(string wmi) { try { return ManagementDateTimeConverter.ToDateTime(wmi).ToString("dd.MM.yyyy"); } catch { return ""; } }
        /// A plain date without a time zone: converting it could move it by a day
        static string Day(string wmi) { DateTime d; return wmi.Length >= 8 && DateTime.TryParseExact(wmi.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : ""; }
        static string DateTimeOf(string wmi) { try { return ManagementDateTimeConverter.ToDateTime(wmi).ToString("dd.MM.yyyy HH:mm"); } catch { return ""; } }
        static string Join(params string[] a) { return string.Join(" · ", a.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim())); }
        static void Raw(List<Row> l, string k, string v) { if (!string.IsNullOrWhiteSpace(v)) l.Add(new Row { Key = k.Trim(), Value = v.Trim() }); }
        static string YesNo(bool b) { return L.T(b ? "yes" : "no"); }
        static string Mem(long b) { return b > 0 ? Util.Size(b) : ""; }
        static string MemType(long t) { return Bios.MemType(t); }

        static List<Section> Build(params KeyValuePair<string, Action<List<Row>>>[] parts)
        {
            Task<Section>[] t = parts.Select(p => Task.Run(() =>
            {
                Section s = new Section { Title = L.T(p.Key), Source = SourceOf(p.Key) };
                try { p.Value(s.All); } catch { } // one unreadable section must not block the rest
                return s;
            })).ToArray();
            Task.WaitAll(t);
            return t.Select(x => x.Result).Where(s => s.All.Count > 0).ToList();
        }
        static string SourceOf(string key) { string s = key == "s_board" || key == "s_ram" || key == "s_cpu" ? Bios.Read() == null ? "src_win" : key == "s_cpu" ? "src_cpu" : "src_bios" : key == "s_gpu" ? "src_drv" : key == "s_disk" ? "src_disk" : key == "s_check" ? null : "src_win"; return s == null ? "" : L.T(s); }
        static KeyValuePair<string, Action<List<Row>>> P(string k, Action<List<Row>> a) { return new KeyValuePair<string, Action<List<Row>>>(k, a); }

        /// Sections that read quickly
        public static List<Section> Quick()
        {
            return Build(P("s_problem", Problems), P("s_os", Windows), P("s_cpu", Cpu), P("s_gpu", Gpu), P("s_ram", Ram), P("s_board", Board), P("s_disk", DiskRows),
                P("s_mon", Monitors), P("s_net", Network), P("s_sound", l => { foreach (ManagementObject o in Q("SELECT Name,Manufacturer,Status FROM Win32_SoundDevice")) Raw(l, S(o, "Name"), Join(S(o, "Manufacturer"), S(o, "Status"))); }),
                P("s_batt", Battery), P("s_sec", Security));
        }
        /// Slow sections with long lists
        public static List<Section> Slow()
        {
            return Build(P("s_check", Checks), P("s_dev", Devices), P("s_print", l => { foreach (ManagementObject o in Q("SELECT Name,DriverName,Default FROM Win32_Printer")) Raw(l, S(o, "Name"), Join(S(o, "DriverName"), S(o, "Default") == "True" ? L.T("def") : "")); }),
                P("s_start", l => { foreach (ManagementObject o in Q("SELECT Name,Command FROM Win32_StartupCommand").OrderBy(x => S(x, "Name"))) Raw(l, S(o, "Name"), S(o, "Command")); }),
                P("s_upd", l => { foreach (ManagementObject o in Q("SELECT HotFixID,Description,InstalledOn FROM Win32_QuickFixEngineering")) Raw(l, S(o, "HotFixID"), Join(S(o, "Description"), S(o, "InstalledOn"))); }),
                P("s_drv", l =>
                {
                    foreach (ManagementObject o in Q("SELECT DeviceName,DriverVersion,DriverDate,DriverProviderName FROM Win32_PnPSignedDriver WHERE DeviceName IS NOT NULL").OrderBy(x => S(x, "DeviceName")))
                        Raw(l, S(o, "DeviceName"), Join(S(o, "DriverVersion"), Day(S(o, "DriverDate")), S(o, "DriverProviderName")));
                }),
                P("s_svc", l => { foreach (ManagementObject o in Q("SELECT DisplayName,StartMode,PathName FROM Win32_Service WHERE State='Running'").OrderBy(x => S(x, "DisplayName"))) Raw(l, S(o, "DisplayName"), Join(S(o, "StartMode"), S(o, "PathName"))); }));
        }

        static void Problems(List<Row> l)
        {
            // 22: disabled by the user, 45: not connected right now
            foreach (ManagementObject o in Q("SELECT Name,DeviceID,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode<>0"))
                if (N(o, "ConfigManagerErrorCode") != 45)
                    Raw(l, S(o, "Name") == "" ? S(o, "DeviceID") : S(o, "Name"), N(o, "ConfigManagerErrorCode") == 22 ? L.T("dev_off") : string.Format(L.T("dev_err"), S(o, "ConfigManagerErrorCode")));
        }
        static string BootType() { int t; return !GetFirmwareType(out t) || t < 1 || t > 2 ? "" : t == 2 ? "UEFI" : "Legacy BIOS"; }
        /// How this Windows starts: firmware mode and partition table of its disk
        static string BootMode()
        {
            long p = Q(@"root\Microsoft\Windows\Storage", "SELECT PartitionStyle FROM MSFT_Disk WHERE IsBoot=TRUE").Select(o => N(o, "PartitionStyle")).FirstOrDefault();
            return Join(BootType(), p == 2 ? "GPT" : p == 1 ? "MBR" : "");
        }
        static string SecureBoot() { string s = Reg(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled"); return s == "" ? "" : L.T(s == "1" ? "sb_on" : "sb_off"); }
        static void Windows(List<Row> l)
        {
            foreach (ManagementObject o in Q("SELECT * FROM Win32_OperatingSystem"))
            {
                Add(l, "r_os", S(o, "Caption") + " " + Reg(Nt, "DisplayVersion"));
                Add(l, "r_build", Join(S(o, "BuildNumber") + "." + Reg(Nt, "UBR"), S(o, "OSArchitecture"))); Add(l, "r_bootmode", Join(BootMode(), SecureBoot()));
                Add(l, "r_installed", Date(S(o, "InstallDate"))); Add(l, "r_boot", DateTimeOf(S(o, "LastBootUpTime")));
                Add(l, "r_windir", S(o, "WindowsDirectory")); Add(l, "r_procs", S(o, "NumberOfProcesses"));
            }
            Add(l, "r_pcname", Environment.MachineName); Add(l, "r_user", Environment.UserName);
            foreach (ManagementObject o in Q("SELECT Domain,PartOfDomain,Workgroup FROM Win32_ComputerSystem")) Add(l, "r_group", S(o, "PartOfDomain") == "True" ? S(o, "Domain") : S(o, "Workgroup"));
            Add(l, "r_lang", CultureInfo.InstalledUICulture.NativeName); Add(l, "r_tz", TimeZoneInfo.Local.DisplayName);
            Add(l, "r_net", Reg(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Version"));
        }
        static void Cpu(List<Row> l)
        {
            foreach (ManagementObject o in Q("SELECT * FROM Win32_Processor"))
            {
                Add(l, "r_model", S(o, "Name")); Add(l, "r_maker", S(o, "Manufacturer")); Bios sb = Bios.Read(); string sock = sb == null || sb.Cpu == null ? "" : Bios.Socket(sb.Cpu.Byte(25)); Add(l, "r_socket", sock != "" ? sock : Bios.Real(S(o, "SocketDesignation")));
                Add(l, "r_cores", S(o, "NumberOfCores") + " / " + S(o, "NumberOfLogicalProcessors"));
                Add(l, "r_clock", (N(o, "MaxClockSpeed") / 1000.0).ToString("0.00") + " GHz");
                Bios b = Bios.Read(); Add(l, "r_l2", Mem(b != null && b.Cache(2) > 0 ? b.Cache(2) : N(o, "L2CacheSize") * 1024)); Add(l, "r_cache", Mem(b != null && b.Cache(3) > 0 ? b.Cache(3) : N(o, "L3CacheSize") * 1024));
                Add(l, "r_cpuid", S(o, "Description")); Add(l, "r_ucode", S(o, "ProcessorId"));
                bool hyper = Q("SELECT HypervisorPresent FROM Win32_ComputerSystem").Any(c => S(c, "HypervisorPresent") == "True");
                Add(l, "r_virt", YesNo(hyper || S(o, "VirtualizationFirmwareEnabled") == "True"));
            }
        }
        static void Gpu(List<Row> l)
        {
            foreach (ManagementObject o in Q("SELECT * FROM Win32_VideoController").OrderByDescending(x => Vram(S(x, "Name"))))
            {
                Add(l, "r_model", S(o, "Name")); Add(l, "r_vram", Mem(Vram(S(o, "Name")))); Add(l, "r_maker", S(o, "AdapterCompatibility"));
                Add(l, "r_driver", Join(S(o, "DriverVersion"), Day(S(o, "DriverDate"))));
                if (N(o, "CurrentHorizontalResolution") > 0)
                    Add(l, "r_screen", S(o, "CurrentHorizontalResolution") + " × " + S(o, "CurrentVerticalResolution") + " · " + S(o, "CurrentRefreshRate") + " Hz · " + S(o, "CurrentBitsPerPixel") + " bit");
            }
        }
        static void Ram(List<Row> l)
        {
            Bios b = Bios.Read(); List<Bios.Module> mods = b == null ? new List<Bios.Module>() : b.Modules();
            if (mods.Count > 0)
            {
                Add(l, "r_total", Mem(mods.Sum(x => x.Size)) + " " + mods[0].Type); if (b.Slots > 0) Add(l, "r_slots", mods.Count + " / " + b.Slots); Add(l, "r_maxram", Mem(b.MaxMemory));
                foreach (Bios.Module x in mods) Raw(l, x.Slot == "" ? L.T("ram") : x.Slot, Join(Mem(x.Size) + " " + x.Type, x.Speed > 0 ? x.Speed + " MT/s" + (x.Rated > 0 && x.Rated != x.Speed ? " (" + string.Format(L.T("r_rated"), x.Rated) + ")" : "") : "", x.Volts > 0 ? x.Volts.ToString("0.00") + " V" : "", x.Ranks > 0 ? string.Format(L.T("r_rank"), x.Ranks) : "", (x.Maker + " " + x.Part).Trim()));
                foreach (ManagementObject o in Q("SELECT Name,AllocatedBaseSize,CurrentUsage FROM Win32_PageFileUsage")) Add(l, "r_page", S(o, "Name") + " · " + Mem(N(o, "AllocatedBaseSize") << 20));
                return;
            }
            List<ManagementObject> m = Q("SELECT * FROM Win32_PhysicalMemory").ToList();
            Add(l, "r_total", Mem(m.Sum(o => Math.Max(0, N(o, "Capacity")))));
            foreach (ManagementObject o in Q("SELECT MemoryDevices,MaxCapacityEx FROM Win32_PhysicalMemoryArray"))
            { Add(l, "r_slots", m.Count + " / " + S(o, "MemoryDevices")); Add(l, "r_maxram", Mem(N(o, "MaxCapacityEx") * 1024)); }
            foreach (ManagementObject o in m)
            {
                long sp = N(o, "ConfiguredClockSpeed"); if (sp <= 0) sp = N(o, "Speed");
                double v = N(o, "ConfiguredVoltage") / 1000.0;
                Raw(l, S(o, "DeviceLocator"), Join(Mem(N(o, "Capacity")) + " " + MemType(N(o, "SMBIOSMemoryType")), sp + " MT/s", v > 0 ? v.ToString("0.00") + " V" : "", S(o, "Manufacturer") + " " + S(o, "PartNumber")));
            }
            foreach (ManagementObject o in Q("SELECT Name,AllocatedBaseSize,CurrentUsage FROM Win32_PageFileUsage"))
                Add(l, "r_page", S(o, "Name") + " · " + Mem(N(o, "AllocatedBaseSize") << 20));
        }
        static void Board(List<Row> l)
        {
            Bios b = Bios.Read(); Bios.Entry pc = b == null ? null : b.First(1), mb = b == null ? null : b.First(2), fw = b == null ? null : b.First(0);
            if (pc != null) Add(l, "r_pcmodel", pc.Str(4) + " " + pc.Str(5)); else foreach (ManagementObject o in Q("SELECT Manufacturer,Model FROM Win32_ComputerSystem")) Add(l, "r_pcmodel", S(o, "Manufacturer") + " " + S(o, "Model"));
            if (mb != null) { Add(l, "r_model", mb.Str(4) + " " + mb.Str(5)); Add(l, "r_rev", mb.Str(6)); Add(l, "r_serial", mb.Str(7)); }
            else foreach (ManagementObject o in Q("SELECT Manufacturer,Product,Version,SerialNumber FROM Win32_BaseBoard")) { Add(l, "r_model", S(o, "Manufacturer") + " " + S(o, "Product")); Add(l, "r_rev", Bios.Real(S(o, "Version"))); Add(l, "r_serial", Bios.Real(S(o, "SerialNumber"))); }
            if (fw != null) Add(l, "r_bios", Join(fw.Str(4), fw.Str(5), b.Date)); else foreach (ManagementObject o in Q("SELECT Manufacturer,SMBIOSBIOSVersion,ReleaseDate FROM Win32_BIOS")) Add(l, "r_bios", Join(S(o, "Manufacturer"), S(o, "SMBIOSBIOSVersion"), Day(S(o, "ReleaseDate"))));
            Add(l, "r_fwtype", BootType());
            string sb = Reg(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled"); if (sb != "") Add(l, "r_secure", YesNo(sb == "1"));
        }
        /// Compares the BIOS with what the processor and Windows say on their own. A difference is shown, never hidden.
        internal static void Checks(List<Row> l)
        {
            Bios b = Bios.Read(); if (b == null) { Add(l, "s_board", L.T("ck_nobios")); return; } string same = L.T("ck_same");
            Action<string, string, string, bool> row = (k, bios, other, ok) => Add(l, k, ok ? bios + " · " + same : string.Format(L.T("ck_diff"), bios, other));
            string n1 = b.Cpu == null ? "" : b.Cpu.Str(16), n2 = Reg(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString").Trim(); if (n1 != "" && n2 != "") row("r_model", Clean(n1), Clean(n2), n1 == n2);
            int c1 = b.CpuCount(35, 42), c2 = Proof.Cores(), t1 = b.CpuCount(37, 46), t2 = Environment.ProcessorCount; if (c1 > 0 && c2 > 0 && t2 <= 64) row("r_cores", c1 + " / " + t1, c2 + " / " + t2, c1 == c2 && t1 == t2);
            long q1 = b.Cache(3), q2 = Proof.Cache(3); if (q1 > 0 && q2 > 0) row("r_cache", Mem(q1), Mem(q2), q1 == q2);
            long m1 = b.Modules().Sum(x => x.Size); Native.MemStatus m = new Native.MemStatus(); m.len = (uint)Marshal.SizeOf(m); Native.GlobalMemoryStatusEx(ref m); if (m1 > 0) row("r_total", string.Format(L.T("ck_ram"), Mem(m1), Mem((long)m.total)), Mem((long)m.total), (long)m.total <= m1 && m.total > m1 * 0.8);
            string name; double timed = 0, counted = 0, mhz = BaseMhz(out name); for (int i = 0; i < 3 && (i == 0 || Math.Abs(timed - counted) / timed >= 0.04); i++) Proof.Clock(mhz, out timed, out counted); /* the clock changes all the time, so one miss is not a difference */ if (timed > 0 && counted > 0) Add(l, "ck_clock", string.Format(L.T(Math.Abs(timed - counted) / timed < 0.04 ? "ck_clock_ok" : "ck_clock_no"), counted.ToString("N0"), timed.ToString("N0")));
            double g1 = SensorHub.GpuTempOnly(); List<double> g2 = WinGpu.Temps(); if (g1 > 0 && g2.Count > 0) { double near = g2.OrderBy(x => Math.Abs(x - g1)).First(); Add(l, "nn_g_temp", string.Format(L.T(Math.Abs(near - g1) <= 3 ? "ck_two_ok" : "ck_two_no"), g1.ToString("0"), near.ToString("0"), L.T("ck_drv"), "Windows")); }
            List<double> ct = CpuTemp.Read(), each = ct.Skip(1).Where(x => !double.IsNaN(x)).ToList(); if (ct.Count > 0 && each.Count > 0) Add(l, "nn_c_temp", string.Format(L.T(ct[0] >= each.Max() - 5 && ct[0] <= each.Max() + 20 ? "ck_two_ok" : "ck_two_no"), ct[0].ToString("0"), each.Max().ToString("0"), L.T("ck_whole"), L.T("sn_hotcore").ToLower()));
            Add(l, "ck_temp", L.T("ck_temp_s")); Add(l, "ck_load", L.T("ck_load_s"));
        }
        static void DiskRows(List<Row> l)
        {
            foreach (DiskItem d in Disks()) { Raw(l, d.Name, Join(d.Sub, d.Health)); foreach (Row r in d.Rows) l.Add(new Row { Key = "    " + r.Key, Value = r.Value, Disk = r.Disk }); }
            foreach (DriveInfo d in DriveInfo.GetDrives())
                try { if (d.IsReady) Raw(l, d.Name + " " + d.VolumeLabel, Join(d.DriveFormat, string.Format(L.T("vol_text"), Util.Size(d.TotalSize - d.TotalFreeSpace), Util.Size(d.TotalSize), Util.Size(d.TotalFreeSpace)))); } catch { }
        }
        static string Chars(object o) { ushort[] a = o as ushort[]; return a == null ? "" : new string(a.TakeWhile(c => c != 0).Select(c => (char)c).ToArray()); }
        static void Monitors(List<Row> l)
        {
            foreach (ManagementObject o in Q(@"root\wmi", "SELECT * FROM WmiMonitorID"))
                Raw(l, Chars(o["UserFriendlyName"]) == "" ? L.T("s_mon") : Chars(o["UserFriendlyName"]), Join(Chars(o["ManufacturerName"]), S(o, "YearOfManufacture")));
            foreach (System.Windows.Forms.Screen s in System.Windows.Forms.Screen.AllScreens)
                Raw(l, s.DeviceName.Replace(@"\\.\", ""), Join(s.Bounds.Width + " × " + s.Bounds.Height, s.Primary ? L.T("def") : ""));
        }
        static void Network(List<Row> l)
        {
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces().OrderBy(x => x.OperationalStatus))
            {
                if (n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                bool up = n.OperationalStatus == OperationalStatus.Up;
                Raw(l, n.Name, Join(n.Description, up ? (n.Speed > 0 ? n.Speed / 1000000 + " Mbps" : "") : L.T("net_off")));
                if (!up) continue;
                IPInterfaceProperties p = n.GetIPProperties();
                Add(l, "r_ip", string.Join(", ", p.UnicastAddresses.Select(a => a.Address.ToString())));
                Add(l, "r_gw", string.Join(", ", p.GatewayAddresses.Select(a => a.Address.ToString())));
                Add(l, "r_dns", string.Join(", ", p.DnsAddresses.Select(a => a.ToString())));
                byte[] mac = n.GetPhysicalAddress().GetAddressBytes(); if (mac.Length > 0) Add(l, "r_mac", BitConverter.ToString(mac));
            }
        }
        static void Battery(List<Row> l)
        {
            foreach (ManagementObject o in Q("SELECT Name,EstimatedChargeRemaining FROM Win32_Battery")) Raw(l, S(o, "Name"), L.Pct(S(o, "EstimatedChargeRemaining")));
            BatteryInfo b = Portable.Battery(); if (b != null) l.AddRange(b.Rows());
        }
        static void Security(List<Row> l)
        {
            foreach (string n in Q(@"root\SecurityCenter2", "SELECT displayName FROM AntiVirusProduct").Select(o => S(o, "displayName")).Distinct()) Add(l, "r_av", n);
            foreach (string n in Q(@"root\SecurityCenter2", "SELECT displayName FROM FirewallProduct").Select(o => S(o, "displayName")).Distinct()) Add(l, "r_fwall", n);
            string u = Reg(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA"); if (u != "") Add(l, "r_uac", YesNo(u == "1"));
        }
        static void Devices(List<Row> l)
        {
            string[] cls = { "Keyboard", "Mouse", "Camera", "Image", "Bluetooth", "MEDIA", "AudioEndpoint", "USB", "HIDClass", "Biometric", "WPD" };
            foreach (ManagementObject o in Q("SELECT Name,PNPClass,Manufacturer FROM Win32_PnPEntity WHERE Present=TRUE").Where(x => cls.Contains(S(x, "PNPClass"))).OrderBy(x => Array.IndexOf(cls, S(x, "PNPClass"))).ThenBy(x => S(x, "Name")))
                Raw(l, S(o, "Name"), Join(S(o, "PNPClass"), S(o, "Manufacturer")));
        }

        // ---- Summary cards ----
        public static List<Tile> Summary()
        {
            List<Tile> r = new List<Tile>();
            ManagementObject c = Q("SELECT Name,NumberOfCores,NumberOfLogicalProcessors FROM Win32_Processor").FirstOrDefault();
            if (c != null) r.Add(T("\uE950", "cpu", Clean(S(c, "Name")), string.Format(L.T("sum_cores"), S(c, "NumberOfCores"), S(c, "NumberOfLogicalProcessors"))));
            ManagementObject g = Q("SELECT Name,DriverVersion FROM Win32_VideoController").OrderByDescending(x => Vram(S(x, "Name"))).FirstOrDefault();
            if (g != null) r.Add(T("\uE7F4", "s_gpu", S(g, "Name"), Join(Mem(Vram(S(g, "Name"))), L.T("r_driver") + " " + S(g, "DriverVersion"))));
            Bios bt = Bios.Read(); List<Bios.Module> mods = bt == null ? new List<Bios.Module>() : bt.Modules(); List<ManagementObject> m = mods.Count > 0 ? new List<ManagementObject>() : Q("SELECT Capacity,ConfiguredClockSpeed,SMBIOSMemoryType FROM Win32_PhysicalMemory").ToList();
            if (mods.Count > 0) r.Add(T("\uE9D9", "ram", (Mem(mods.Sum(x => x.Size)) + " " + mods[0].Type).Trim(), string.Format(L.T("sum_mods"), mods.Count, mods[0].Speed)));
            else if (m.Count > 0) r.Add(T("\uE9D9", "ram", (Mem(m.Sum(o => Math.Max(0, N(o, "Capacity")))) + " " + MemType(N(m[0], "SMBIOSMemoryType"))).Trim(), string.Format(L.T("sum_mods"), m.Count, N(m[0], "ConfiguredClockSpeed"))));
            ManagementObject b = Q("SELECT Manufacturer,Product FROM Win32_BaseBoard").FirstOrDefault(); ManagementObject bi = Q("SELECT SMBIOSBIOSVersion FROM Win32_BIOS").FirstOrDefault();
            if (b != null) r.Add(T("\uE964", "s_board", S(b, "Product"), Join(S(b, "Manufacturer"), bi == null ? "" : "BIOS " + S(bi, "SMBIOSBIOSVersion")) + Line(BootType())));
            List<DiskItem> d = Disks();
            if (d.Count > 0) r.Add(T("\uEDA2", "s_disk", string.Join(" + ", d.Select(x => x.Sub.Split('·')[0].Trim() + " " + x.Size)), string.Join(", ", d.Select(x => x.Health).Distinct())));
            ManagementObject w = Q("SELECT Caption,BuildNumber,OSArchitecture FROM Win32_OperatingSystem").FirstOrDefault();
            if (w != null) r.Add(T("\uE770", "s_os", S(w, "Caption").Replace("Microsoft ", ""), Join(Reg(Nt, "DisplayVersion"), S(w, "BuildNumber") + "." + Reg(Nt, "UBR"), S(w, "OSArchitecture")) + Line(Join(BootMode(), SecureBoot()))));
            return r;
        }
        static string Line(string s) { return s == "" ? "" : "\n" + s; }
        static Tile T(string g, string title, string main, string sub) { return new Tile { Glyph = g, Title = L.T(title), Main = main, Sub = sub }; }
        static string Clean(string cpu) { return cpu.Replace("(R)", "").Replace("(TM)", "").Replace("  ", " "); }
        public static string Report(List<Section> s)
        {
            StringBuilder sb = new StringBuilder();
            foreach (Section x in s) { sb.AppendLine(x.Title); foreach (Row r in x.All) sb.AppendLine("  " + r.Key + ": " + r.Value); sb.AppendLine(); }
            return sb.ToString();
        }
    }
}
