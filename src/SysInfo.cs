using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using Microsoft.Win32;

namespace Khub
{
    public class Row : Notify { string v; internal int Disk = -1; /* the drive whose temperature this is */ public string Key { get; set; } public string Value { get { return v; } set { if (v == value) return; v = value; Raise("Value"); } } }
    public class Volume
    {
        public string Name { get; set; }
        public string Text { get; set; }
        public double Percent { get; set; }
        public string PercentText { get { return L.Pct(Percent.ToString("0")); } }
        public string Color { get { return Percent >= 90 ? "#E5675F" : Percent >= 75 ? "#E0A84A" : Theme.Accent; } }
    }
    public class DiskItem
    {
        public string Name { get; set; }
        public string Sub { get; set; }
        public string Size; public int Level; // 0 fine or unknown, 1 warning, 2 failing
        public string Health { get; set; }
        public string Color { get; set; }
        public List<Row> Rows { get; set; }
        public string Note { get; set; }
        public string NoteVis { get { return Note == null ? "Collapsed" : "Visible"; } }
    }

    internal static partial class SysInfo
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

        static void Add(List<Row> l, string k, string v) { if (!string.IsNullOrWhiteSpace(v)) l.Add(new Row { Key = L.T(k), Value = v.Trim() }); }

        /// WMI cannot report more than 4 GB, so video memory is read from the registry.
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
                DiskItem it = new DiskItem { Name = S(d, "FriendlyName"), Size = Util.Size(Math.Max(0, N(d, "Size"))), Rows = new List<Row>() };
                it.Sub = string.Join(" · ", new string[] { type, busName, Util.Size(Math.Max(0, N(d, "Size"))), let }.Where(x => !string.IsNullOrEmpty(x)));
                it.Health = L.T(h == 0 ? "h_ok" : h == 1 ? "h_warn" : h == 2 ? "h_bad" : "h_unknown");
                it.Color = h == 0 ? "#35B89F" : h == 1 ? "#E0A84A" : h == 2 ? "#E5675F" : "#8D96A5";
                Add(it.Rows, "r_fw", S(d, "FirmwareVersion"));
                it.Level = h == 1 || h == 2 ? (int)h : 0; SmartInfo s = Smart.Read((int)num, bus == 17, media == 4);
                if (s != null)
                {
                    /* a USB case gives its own name; what matters is the drive in it */
                    if (bus == 7 && s.Model != "" && !it.Name.Contains(s.Model)) { it.Sub = string.Join(" · ", new string[] { s.Turns == 1 ? "SSD" : s.Turns > 1 ? "HDD" : type, busName + " (" + it.Name + ")", it.Size, let }.Where(x => !string.IsNullOrEmpty(x))); it.Name = s.Model; if (s.Firmware != "") it.Rows[0].Value = s.Firmware; }
                    SmartRows(it, s, h);
                }
                else
                {
                    // Without SMART data, do not present Windows' general status as if it were a percentage
                    if (h == 0) { it.Health = L.T("h_unread"); it.Color = "#8D96A5"; } else it.Health = "Windows: " + it.Health;
                    if (App.Admin) Counters(it.Rows, d, type);
                    it.Note = L.T(App.Admin ? "smart_none" : "smart_admin");
                }
                foreach (Row t in it.Rows.Where(x => x.Key == L.T("r_temp"))) t.Disk = (int)num; if (s != null && s.Temp > 0 && s.Temp < 120) SensorHub.NoteDisk((int)num, s.Temp);
                r.Add(it);
            }
            return r;
        }

        static void SmartRows(DiskItem it, SmartInfo s, long win)
        {
            double p = Math.Max(0, Math.Min(100, s.Health)); int shown = s.Reasons.Count > 0 && p > 99 ? 99 : (int)Math.Round(p);
            int lv = win == 2 || p < 40 ? 2 : win == 1 || p < 80 ? 1 : 0;
            it.Level = lv; it.Health = L.Pct(shown) + " · " + L.T(lv == 0 ? "h_ok" : lv == 1 ? "h_warn" : "h_bad"); it.Color = lv == 0 ? "#35B89F" : lv == 1 ? "#E0A84A" : "#E5675F";
            Add(it.Rows, "r_why", s.Reasons.Count == 0 ? L.T("why_none") : string.Join(", ", s.Reasons));
            if (s.Temp > 0 && s.Temp < 120) Add(it.Rows, "r_temp", s.Temp + " °C");
            if (s.Hours >= 0) Add(it.Rows, "r_hours", s.Hours.ToString("N0") + " " + L.T("hours") + " (" + (s.Hours / 24).ToString("N0") + " " + L.T("days") + ")");
            if (s.Cycles >= 0) Add(it.Rows, "r_cycles", s.Cycles.ToString("N0"));
            if (s.Written > 0) Add(it.Rows, "r_written", Util.Size(s.Written));
            if (s.Realloc >= 0) Add(it.Rows, "r_realloc", s.Realloc.ToString("N0"));
            if (s.Pending >= 0) Add(it.Rows, "r_pending", s.Pending.ToString("N0"));
            if (s.Uncorrectable >= 0) Add(it.Rows, "r_uncorr", s.Uncorrectable.ToString("N0"));
            if (s.Crc >= 0) Add(it.Rows, "r_crc", s.Crc.ToString("N0") + (s.Crc > 0 ? " · " + L.T("crc_note") : ""));
            if (s.MediaErrors >= 0) Add(it.Rows, "r_media", s.MediaErrors.ToString("N0"));
            if (s.Spare >= 0) Add(it.Rows, "r_spare", L.Pct(s.Spare));
            if (s.Unsafe >= 0) Add(it.Rows, "r_unsafe", s.Unsafe.ToString("N0"));
            it.Note = L.T("smart_note");
        }
        static void Counters(List<Row> l, ManagementObject d, string type)
        {
            try
            {
                foreach (ManagementObject c in d.GetRelated("MSFT_StorageReliabilityCounter"))
                {
                    long wear = N(c, "Wear"), temp = N(c, "Temperature"), hours = N(c, "PowerOnHours");
                    if (wear > 0 && type != "HDD") Add(l, "r_life", L.Pct(Math.Max(0, 100 - wear)));
                    if (temp > 0) Add(l, "r_temp", temp + " °C");
                    if (hours > 0) Add(l, "r_hours", hours.ToString("N0") + " " + L.T("hours"));
                }
            }
            catch { }
        }

        public static double BaseMhz(out string name) { ManagementObject o = Q("SELECT Name,MaxClockSpeed FROM Win32_Processor").FirstOrDefault(); name = o == null ? null : Clean(S(o, "Name")); return o == null ? 0 : N(o, "MaxClockSpeed"); }
        public static double VramOf(string gpu) { return Vram(gpu); }
        public static string MainGpu() { ManagementObject o = Q("SELECT Name FROM Win32_VideoController").OrderByDescending(x => Vram(S(x, "Name"))).FirstOrDefault(); return o == null ? null : S(o, "Name"); }
        public static List<string> DiskNames() { List<string> r = Q("SELECT Index,Model,Size FROM Win32_DiskDrive").Where(o => N(o, "Size") > 0).OrderBy(o => N(o, "Index")).Select(o => S(o, "Index") + "  " + S(o, "Model")).ToList(); if (r.Count == 0) r.Add("0"); return r; }

        // ---- Live values ----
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
