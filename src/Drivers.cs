using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using Microsoft.CSharp.RuntimeBinder;

namespace Khub
{
    public class DriverUpdate : Notify
    {
        public string Id, Hw = ""; public int Revision; public bool Missing; internal string Class = "", Maker = "", OldVer = "", NewVer = ""; internal DateTime OldDate, NewDate; string state = "";
        public string Glyph { get { return DeviceKind.Glyph(Class); } }
        public string Kind { get { return DeviceKind.Name(Class) + (Maker != "" ? " · " + Maker : ""); } }
        public string NowText { get { return Missing ? L.T("drv_tag") : string.Format(L.T("drv_now"), OldDate > DateTime.MinValue ? OldDate.ToString("dd.MM.yyyy") : OldVer); } }
        public string NewDateText { get { return string.Format(L.T("drv_avail"), NewDate > DateTime.MinValue ? NewDate.ToString("dd.MM.yyyy") : NewVer); } }
        public string Versions { get { return (OldVer == "" ? "—" : OldVer) + "  →  " + NewVer; } }
        /// Waiting, being installed, done or failed: shown on the row
        public string State { get { return state; } set { state = value; Raise("State"); Raise("StateVis"); Raise("ButtonVis"); } }
        public string StateVis { get { return state == "" ? "Collapsed" : "Visible"; } }
        public string ButtonVis { get { return state == "" ? "Visible" : "Collapsed"; } }
        public string Title { get; set; }
        public string Sub { get; set; }
        public string NewText { get; set; }
        public string OldText { get; set; }
        bool on = true; public Action Changed;
        public bool On { get { return on; } set { on = value; Raise("On"); if (Changed != null) Changed(); } }
    }
    public class DriverItem
    {
        public string Name { get; set; }
        public string Provider { get; set; }
        public string Version { get; set; }
        public DateTime Date { get; set; }
        internal DateTime Raw; // as written in the driver, also when it is only a placeholder
        public string Hw, Class = "";
        public string Kind { get { return DeviceKind.Name(Class); } }
        public string DateText { get { return Date == DateTime.MinValue ? "—" : Date.ToString("dd.MM.yyyy"); } }
        public string AgeText
        {
            get
            {
                if (Date == DateTime.MinValue) return "";
                int m = (int)((DateTime.Now - Date).TotalDays / 30.4); return m < 1 ? L.T("age_new") : m < 24 ? string.Format(L.T("age_m"), m) : string.Format(L.T("age_y"), m / 12);
            }
        }
    }
    /// Device classes as people call them, with an icon
    internal static class DeviceKind
    {
        static readonly Dictionary<string, string[]> map = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase) { { "DISPLAY", new[] { "dk_display", "\uE7F4" } }, { "MEDIA", new[] { "dk_media", "\uE767" } }, { "AUDIOENDPOINT", new[] { "dk_media", "\uE767" } }, { "NET", new[] { "dk_net", "\uE839" } }, { "BLUETOOTH", new[] { "dk_bt", "\uE702" } }, { "SYSTEM", new[] { "dk_system", "\uE964" } }, { "USB", new[] { "dk_usb", "\uECF0" } }, { "HIDCLASS", new[] { "dk_input", "\uE765" } }, { "KEYBOARD", new[] { "dk_input", "\uE765" } }, { "MOUSE", new[] { "dk_input", "\uE962" } }, { "MONITOR", new[] { "dk_monitor", "\uE7F8" } }, { "CAMERA", new[] { "dk_camera", "\uE722" } }, { "IMAGE", new[] { "dk_camera", "\uE722" } }, { "HDC", new[] { "dk_storage", "\uEDA2" } }, { "SCSIADAPTER", new[] { "dk_storage", "\uEDA2" } }, { "DISKDRIVE", new[] { "dk_storage", "\uEDA2" } }, { "BIOMETRIC", new[] { "dk_bio", "\uE928" } }, { "PRINTER", new[] { "dk_printer", "\uE749" } }, { "SOFTWARECOMPONENT", new[] { "dk_soft", "\uE74C" } } };
        public static string Name(string c) { string[] v; return L.T(c != null && map.TryGetValue(c, out v) ? v[0] : "dk_other"); }
        public static string Glyph(string c) { string[] v; return c != null && map.TryGetValue(c, out v) ? v[1] : "\uE772"; }
    }
    internal enum DriverOutcome { Installed, Kept, Failed }
    internal class InstallResult { public int Ok, Failed, Kept; public bool Reboot, RestorePoint; public readonly List<string> Why = new List<string>(); }

    /// Drivers only come from Microsoft's signed Windows Update catalog.
    internal static class Drivers
    {
        static dynamic Session() { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")); s.ClientApplicationID = "Khub"; return s; }
        static dynamic Found(dynamic session) { return session.CreateUpdateSearcher().Search("IsInstalled=0 and IsHidden=0 and Type='Driver'").Updates; }

        public static List<DriverItem> Installed()
        {
            List<DriverItem> r = new List<DriverItem>();
            using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT DeviceName,DriverProviderName,DriverVersion,DriverDate,HardWareID,DeviceClass FROM Win32_PnPSignedDriver WHERE DeviceName IS NOT NULL"))
                foreach (ManagementObject o in q.Get())
                {
                    DateTime d = DateTime.MinValue; try { d = ManagementDateTimeConverter.ToDateTime(Convert.ToString(o["DriverDate"])); } catch { }
                    DateTime raw = d;
                    // 18.07.1968 (Intel) ve 21.06.2006 (Windows) are placeholders, not real dates
                    if (d.Year < 2000 || d.Date == new DateTime(2006, 6, 21)) d = DateTime.MinValue;
                    r.Add(new DriverItem { Name = Convert.ToString(o["DeviceName"]), Provider = Convert.ToString(o["DriverProviderName"]), Version = Convert.ToString(o["DriverVersion"]), Date = d, Raw = raw, Hw = Convert.ToString(o["HardWareID"]), Class = Convert.ToString(o["DeviceClass"]) });
                }
            return r;
        }
        /// Windows' own drivers are updated with Windows, so only vendor drivers are listed.
        public static List<DriverItem> Vendor(List<DriverItem> all)
        {
            return all.Where(d => d.Provider != "" && d.Provider.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) < 0)
                .GroupBy(d => d.Name + "|" + d.Version).Select(g => g.First()).OrderBy(d => d.Date == DateTime.MinValue).ThenBy(d => d.Date).ToList();
        }
        /// Devices Windows found but has no driver for (error 28 in Device Manager): name and hardware IDs
        public static List<string[]> Missing()
        {
            List<string[]> r = new List<string[]>();
            using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT Name,DeviceID,HardwareID FROM Win32_PnPEntity WHERE ConfigManagerErrorCode = 28"))
                foreach (ManagementObject o in q.Get()) { string[] ids = o["HardwareID"] as string[] ?? new string[0]; r.Add(new string[] { Convert.ToString(o["Name"] ?? o["DeviceID"]) }.Concat(ids).ToArray()); }
            return r;
        }
        /// A catalog driver fits a device if its hardware ID is one of the device's IDs
        internal static bool Fits(string hw, string[] device) { return hw != "" && device.Skip(1).Any(x => x.Equals(hw, StringComparison.OrdinalIgnoreCase)); }
        public static List<DriverUpdate> Search(List<DriverItem> installed) { return Search(installed, new List<string[]>()); }
        public static List<DriverUpdate> Search(List<DriverItem> installed, List<string[]> missing)
        {
            List<DriverUpdate> r = new List<DriverUpdate>(); dynamic list = Found(Session()); int n = list.Count;
            for (int i = 0; i < n; i++)
            {
                dynamic u = list.Item(i); string hw = "", model = "", prov = "", cls = ""; DateTime date = DateTime.MinValue; long size = 0;
                try { hw = (string)u.DriverHardwareID; model = (string)u.DriverModel; prov = (string)u.DriverProvider; date = (DateTime)u.DriverVerDate; size = Convert.ToInt64(u.MaxDownloadSize); cls = (string)u.DriverClass; } catch (RuntimeBinderException) { }
                DriverItem old = installed.FirstOrDefault(d => d.Hw.Equals(hw, StringComparison.OrdinalIgnoreCase)); bool gap = missing.Any(m => Fits(hw, m));
                r.Add(new DriverUpdate
                {
                    Missing = gap, Hw = hw, Class = old != null && old.Class != "" ? old.Class : cls, Maker = prov, OldVer = old == null ? "" : old.Version, OldDate = old == null ? DateTime.MinValue : old.Date, NewDate = date, NewVer = ((string)u.Title).Split(' ').LastOrDefault() ?? "",
                    Id = (string)u.Identity.UpdateID, Revision = (int)u.Identity.RevisionNumber, Title = model == "" ? (string)u.Title : model, Sub = (gap ? L.T("drv_tag") + " · " : "") + prov + " · " + (string)u.Title,
                    NewText = (date == DateTime.MinValue ? "" : date.ToString("dd.MM.yyyy")) + (size > 0 ? " · " + Util.Size(size) : ""), OldText = gap ? L.T("drv_tag") : old == null ? "—" : old.DateText + " · " + old.Version
                });
            }
            return r;
        }
        public static InstallResult Install(List<DriverUpdate> pick, Action<string> progress) { return Install(pick, progress, delegate { }); }
        /// state: 0 starting, 1 installed, 2 failed
        public static InstallResult Install(List<DriverUpdate> pick, Action<string> progress, Action<DriverUpdate, int> state)
        {
            InstallResult res = new InstallResult(); progress(L.T("drv_point")); res.RestorePoint = RestorePoint();
            dynamic session = Session(); dynamic list = Found(session); int n = list.Count;
            for (int i = 0; i < n; i++)
            {
                dynamic u = list.Item(i); string id = (string)u.Identity.UpdateID; DriverUpdate want = pick.FirstOrDefault(p => p.Id == id); if (want == null) continue;
                // Installed one by one: a failure does not affect the others
                try
                {
                    progress(string.Format(L.T("drv_doing"), want.Title)); state(want, 0);
                    if (!(bool)u.EulaAccepted) u.AcceptEula();
                    dynamic one = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")); one.Add(u);
                    dynamic dl = session.CreateUpdateDownloader(); dl.Updates = one; dynamic got = dl.Download(); if ((int)got.ResultCode != 2) { res.Failed++; res.Why.Add(want.Title + ": " + string.Format(L.T("drv_code"), "0x" + ((int)got.HResult).ToString("X8"))); state(want, 2); continue; }
                    dynamic ins = session.CreateUpdateInstaller(); ins.Updates = one; dynamic r = ins.Install();
                    if ((int)r.ResultCode == 2) { res.Ok++; state(want, 1); } else { res.Failed++; res.Why.Add(want.Title + ": " + string.Format(L.T("drv_code"), "0x" + ((int)r.HResult).ToString("X8"))); state(want, 2); } if ((bool)r.RebootRequired) res.Reboot = true;
                }
                catch (Exception e) { res.Failed++; res.Why.Add(want.Title + ": " + e.Message); state(want, 2); }
            }
            return res;
        }
        /// What to tell at the end: only what happened, with the reason of every failure
        internal static string Summary(InstallResult r)
        {
            List<string> m = new List<string>(); if (r.Ok > 0 || r.Failed > 0) m.Add(string.Format(L.T("drv_done"), r.Ok, r.Failed)); if (r.Kept > 0) m.Add(string.Format(L.T("drv_kept"), r.Kept));
            if (r.Why.Count > 0) m.Add(string.Join("\n", r.Why.Take(5))); if (r.Reboot) m.Add(L.T("drv_reboot")); if (!r.RestorePoint && r.Ok > 0) m.Add(L.T("drv_nopoint")); return string.Join("\n\n", m);
        }
        internal static bool RestorePoint()
        {
            try
            {
                using (ManagementClass c = new ManagementClass(@"\\.\root\default:SystemRestore"))
                using (ManagementBaseObject a = c.GetMethodParameters("CreateRestorePoint"))
                {
                    a["Description"] = "Khub: before driver update"; a["RestorePointType"] = 10; a["EventType"] = 100;
                    using (ManagementBaseObject o = c.InvokeMethod("CreateRestorePoint", a, null)) return Convert.ToInt32(o["ReturnValue"]) == 0;
                }
            }
            catch { return false; }
        }
        /// The official page of the chip's maker, else of the PC's maker, else the device in Microsoft's own catalog
        public static string VendorPage(DriverItem d) { return VendorPage(d, Maker()); }
        internal static string VendorPage(DriverItem d, string maker)
        {
            string p = (d.Provider + " " + d.Name).ToLowerInvariant();
            if (p.Contains("nvidia")) return "https://www.nvidia.com/Download/index.aspx";
            if (p.Contains("advanced micro") || p.Contains("amd")) return "https://www.amd.com/en/support/download/drivers.html";
            if (p.Contains("intel")) return "https://www.intel.com/content/www/us/en/support/detect.html";
            // Never a web search: its first results are often fake driver sites that install adware
            foreach (string[] s in Makers) if (maker.IndexOf(s[0], StringComparison.OrdinalIgnoreCase) >= 0) return s[1];
            return "https://www.catalog.update.microsoft.com/Search.aspx?q=" + Uri.EscapeDataString(string.IsNullOrEmpty(d.Hw) ? d.Name : Catalog.Queries(d.Hw).Last());
        }
        /// Official support pages of PC and motherboard makers
        static readonly string[][] Makers = {
            new[] { "Lenovo", "https://pcsupport.lenovo.com/" }, new[] { "Hewlett", "https://support.hp.com/drivers" }, new[] { "HP", "https://support.hp.com/drivers" }, new[] { "Dell", "https://www.dell.com/support/home" }, new[] { "Alienware", "https://www.dell.com/support/home" },
            new[] { "ASUS", "https://www.asus.com/support/download-center/" }, new[] { "Acer", "https://www.acer.com/support" }, new[] { "Micro-Star", "https://www.msi.com/support/download" }, new[] { "Gigabyte", "https://www.gigabyte.com/Support" }, new[] { "ASRock", "https://www.asrock.com/support/index.asp" },
            new[] { "Samsung", "https://www.samsung.com/support/" }, new[] { "Toshiba", "https://support.dynabook.com/drivers" }, new[] { "Dynabook", "https://support.dynabook.com/drivers" }, new[] { "Huawei", "https://consumer.huawei.com/en/support/" } };
        /// Maker of the PC and of its motherboard
        static string Maker()
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS")) return k == null ? "" : k.GetValue("SystemManufacturer") + " " + k.GetValue("BaseBoardManufacturer");
        }
    }
}
