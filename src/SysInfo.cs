using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using Microsoft.Win32;

namespace Khub
{
    public class Row { public string Key { get; set; } public string Value { get; set; } }
    public class Section { public string Title { get; set; } public List<Row> Rows { get; set; } }
    public class Volume
    {
        public string Name { get; set; }
        public string Text { get; set; }
        public double Percent { get; set; }
        public string PercentText { get { return "%" + Percent.ToString("0"); } }
        public string Color { get { return Percent >= 90 ? "#E5675F" : Percent >= 75 ? "#E0A84A" : "#35B89F"; } }
    }
    public class DiskItem
    {
        public string Name { get; set; }
        public string Sub { get; set; }
        public string Health { get; set; }
        public string Color { get; set; }
        public List<Row> Rows { get; set; }
        public string Note { get; set; }
        public string NoteVis { get { return Note == null ? "Collapsed" : "Visible"; } }
    }

    internal static class SysInfo
    {
        static IEnumerable<ManagementObject> Q(string scope, string query)
        {
            List<ManagementObject> r = new List<ManagementObject>();
            try { using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, query)) foreach (ManagementObject o in s.Get()) r.Add(o); }
            catch { }
            return r;
        }
        static IEnumerable<ManagementObject> Q(string query) { return Q(@"root\cimv2", query); }
        static string S(ManagementBaseObject o, string p) { try { return (Convert.ToString(o[p]) ?? "").Trim(); } catch { return ""; } }
        static long N(ManagementBaseObject o, string p) { try { return o[p] == null ? -1 : Convert.ToInt64(o[p]); } catch { return -1; } }
        static string Reg(string path, string name)
        {
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = b.OpenSubKey(path)) return Convert.ToString(k.GetValue(name));
            }
            catch { return ""; }
        }

        public static List<Section> Read()
        {
            const string nt = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            List<Section> r = new List<Section>();
            List<Row> l = New(r, "s_os");
            foreach (ManagementObject o in Q("SELECT Caption,BuildNumber,OSArchitecture,InstallDate FROM Win32_OperatingSystem"))
            {
                Add(l, "r_os", S(o, "Caption") + " " + Reg(nt, "DisplayVersion"));
                Add(l, "r_build", S(o, "BuildNumber") + "." + Reg(nt, "UBR") + " · " + S(o, "OSArchitecture"));
                try { Add(l, "r_installed", ManagementDateTimeConverter.ToDateTime(S(o, "InstallDate")).ToString("dd.MM.yyyy")); } catch { }
            }
            Add(l, "r_pcname", Environment.MachineName);

            l = New(r, "s_cpu");
            foreach (ManagementObject o in Q("SELECT Name,NumberOfCores,NumberOfLogicalProcessors,MaxClockSpeed,L3CacheSize FROM Win32_Processor"))
            {
                Add(l, "r_model", S(o, "Name"));
                Add(l, "r_cores", S(o, "NumberOfCores") + " / " + S(o, "NumberOfLogicalProcessors"));
                Add(l, "r_clock", (N(o, "MaxClockSpeed") / 1000.0).ToString("0.00") + " GHz");
                if (N(o, "L3CacheSize") > 0) Add(l, "r_cache", Util.Size(N(o, "L3CacheSize") * 1024));
            }
            l = New(r, "s_gpu");
            foreach (ManagementObject o in Q("SELECT Name,DriverVersion,CurrentHorizontalResolution,CurrentVerticalResolution,CurrentRefreshRate FROM Win32_VideoController"))
            {
                string name = S(o, "Name"); long vram = Vram(name);
                Add(l, "r_model", name + (vram > 0 ? " · " + Util.Size(vram) : ""));
                Add(l, "r_driver", S(o, "DriverVersion"));
                if (N(o, "CurrentHorizontalResolution") > 0)
                    Add(l, "r_screen", S(o, "CurrentHorizontalResolution") + " × " + S(o, "CurrentVerticalResolution") + " · " + S(o, "CurrentRefreshRate") + " Hz");
            }
            l = New(r, "s_ram"); long total = 0; List<Row> mods = new List<Row>();
            foreach (ManagementObject o in Q("SELECT Capacity,Speed,ConfiguredClockSpeed,Manufacturer,PartNumber,DeviceLocator,SMBIOSMemoryType FROM Win32_PhysicalMemory"))
            {
                total += Math.Max(0, N(o, "Capacity")); long t = N(o, "SMBIOSMemoryType");
                string type = t == 34 || t == 35 ? "DDR5" : t == 26 || t == 30 ? "DDR4" : t == 24 ? "DDR3" : "";
                long sp = N(o, "ConfiguredClockSpeed"); if (sp <= 0) sp = N(o, "Speed");
                mods.Add(new Row { Key = S(o, "DeviceLocator"), Value = Util.Size(N(o, "Capacity")) + " " + type + " " + sp + " MT/s · " + S(o, "Manufacturer") + " " + S(o, "PartNumber") });
            }
            Add(l, "r_total", Util.Size(total)); l.AddRange(mods);

            l = New(r, "s_board");
            foreach (ManagementObject o in Q("SELECT Manufacturer,Model FROM Win32_ComputerSystem")) Add(l, "r_pcmodel", S(o, "Manufacturer") + " " + S(o, "Model"));
            foreach (ManagementObject o in Q("SELECT Manufacturer,Product FROM Win32_BaseBoard")) Add(l, "r_model", S(o, "Manufacturer") + " " + S(o, "Product"));
            foreach (ManagementObject o in Q("SELECT SMBIOSBIOSVersion,ReleaseDate FROM Win32_BIOS"))
            {
                string d = ""; try { d = " · " + ManagementDateTimeConverter.ToDateTime(S(o, "ReleaseDate")).ToString("dd.MM.yyyy"); } catch { }
                Add(l, "r_bios", S(o, "SMBIOSBIOSVersion") + d);
            }
            l = New(r, "s_net");
            foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                string ip = string.Join(", ", n.GetIPProperties().UnicastAddresses.Where(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork).Select(a => a.Address.ToString()));
                if (ip != "") l.Add(new Row { Key = n.Name, Value = n.Description + " · " + ip });
            }
            return r.Where(s => s.Rows.Count > 0).ToList();
        }
        static List<Row> New(List<Section> r, string t) { List<Row> l = new List<Row>(); r.Add(new Section { Title = L.T(t), Rows = l }); return l; }
        static void Add(List<Row> l, string k, string v) { if (!string.IsNullOrWhiteSpace(v)) l.Add(new Row { Key = L.T(k), Value = v.Trim() }); }

        /// WMI 4 GB üzerini gösteremediği için ekran belleği kayıt defterinden okunur.
        static long Vram(string name)
        {
            for (int i = 0; i < 12; i++)
            {
                string p = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\" + i.ToString("0000"); long v;
                if (Reg(p, "DriverDesc") == name && long.TryParse(Reg(p, "HardwareInformation.qwMemorySize"), out v)) return v;
            }
            return 0;
        }

        public static List<Volume> Volumes()
        {
            List<Volume> r = new List<Volume>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
                try
                {
                    if (!d.IsReady || d.TotalSize == 0 || d.DriveType == DriveType.CDRom) continue;
                    long used = d.TotalSize - d.TotalFreeSpace;
                    r.Add(new Volume
                    {
                        Name = d.Name.TrimEnd('\\') + (d.VolumeLabel != "" ? "  " + d.VolumeLabel : ""),
                        Percent = 100.0 * used / d.TotalSize,
                        Text = string.Format(L.T("vol_text"), Util.Size(used), Util.Size(d.TotalSize), Util.Size(d.TotalFreeSpace))
                    });
                }
                catch { }
            return r;
        }

        public static List<DiskItem> Disks()
        {
            const string ns = @"root\Microsoft\Windows\Storage";
            Dictionary<long, string> letters = new Dictionary<long, string>();
            foreach (ManagementObject p in Q(ns, "SELECT DiskNumber,DriveLetter FROM MSFT_Partition"))
            {
                string c = S(p, "DriveLetter"); if (c.Length != 1 || !char.IsLetter(c[0])) continue;
                long n = N(p, "DiskNumber"); string old; letters.TryGetValue(n, out old);
                letters[n] = (old == null ? "" : old + " ") + c + ":";
            }
            List<DiskItem> r = new List<DiskItem>();
            foreach (ManagementObject d in Q(ns, "SELECT * FROM MSFT_PhysicalDisk").OrderBy(x => S(x, "DeviceId")))
            {
                long media = N(d, "MediaType"), bus = N(d, "BusType"), h = N(d, "HealthStatus"), num; long.TryParse(S(d, "DeviceId"), out num);
                string type = bus == 17 ? "NVMe SSD" : media == 4 ? "SSD" : media == 3 ? "HDD" : L.T("disk");
                string busName = bus == 11 ? "SATA" : bus == 7 ? "USB" : bus == 8 ? "RAID" : "";
                string let; letters.TryGetValue(num, out let);
                DiskItem it = new DiskItem { Name = S(d, "FriendlyName"), Rows = new List<Row>() };
                it.Sub = string.Join(" · ", new string[] { type, busName, Util.Size(Math.Max(0, N(d, "Size"))), let }.Where(x => !string.IsNullOrEmpty(x)));
                it.Health = L.T(h == 0 ? "h_ok" : h == 1 ? "h_warn" : h == 2 ? "h_bad" : "h_unknown");
                it.Color = h == 0 ? "#35B89F" : h == 1 ? "#E0A84A" : h == 2 ? "#E5675F" : "#8D96A5";
                Add(it.Rows, "r_fw", S(d, "FirmwareVersion"));
                bool got = false;
                if (App.Admin)
                    try
                    {
                        foreach (ManagementObject c in d.GetRelated("MSFT_StorageReliabilityCounter"))
                        {
                            got = true;
                            long wear = N(c, "Wear"), temp = N(c, "Temperature"), hours = N(c, "PowerOnHours"), re = N(c, "ReadErrorsUncorrected"), we = N(c, "WriteErrorsUncorrected");
                            if (wear >= 0 && type != "HDD") Add(it.Rows, "r_life", "%" + Math.Max(0, 100 - wear));
                            if (temp > 0) Add(it.Rows, "r_temp", temp + " °C");
                            if (hours > 0) Add(it.Rows, "r_hours", hours.ToString("N0") + " " + L.T("hours") + " (" + (hours / 24).ToString("N0") + " " + L.T("days") + ")");
                            if (N(c, "StartStopCycleCount") > 0) Add(it.Rows, "r_cycles", N(c, "StartStopCycleCount").ToString("N0"));
                            if (re >= 0) Add(it.Rows, "r_rerr", re.ToString("N0"));
                            if (we >= 0) Add(it.Rows, "r_werr", we.ToString("N0"));
                        }
                    }
                    catch { }
                if (!App.Admin) it.Note = L.T("smart_admin"); else if (!got) it.Note = L.T("smart_none");
                r.Add(it);
            }
            return r;
        }

        // ---- Canlı değerler ----
        static long pi, pk, pu;
        public static double Cpu()
        {
            long i, k, u; Native.GetSystemTimes(out i, out k, out u);
            long di = i - pi, dt = (k - pk) + (u - pu); bool first = pk == 0; pi = i; pk = k; pu = u;
            return first || dt <= 0 ? 0 : Math.Max(0, Math.Min(100, 100.0 * (dt - di) / dt));
        }
        public static double Ram(out string text)
        {
            Native.MemStatus m = new Native.MemStatus(); m.len = (uint)System.Runtime.InteropServices.Marshal.SizeOf(m);
            Native.GlobalMemoryStatusEx(ref m);
            text = Util.Size((long)(m.total - m.avail)) + " / " + Util.Size((long)m.total);
            return m.load;
        }
    }
}
