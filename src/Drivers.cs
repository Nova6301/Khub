using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using Microsoft.CSharp.RuntimeBinder;

namespace Khub
{
    public class DriverUpdate : Notify
    {
        public string Id, Hw = ""; public int Revision; public bool Missing;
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
        public string Hw;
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
    internal class InstallResult { public int Ok, Failed; public bool Reboot, RestorePoint; }

    /// Drivers only come from Microsoft's signed Windows Update catalog.
    internal static class Drivers
    {
        static dynamic Session() { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")); s.ClientApplicationID = "Khub"; return s; }
        static dynamic Found(dynamic session) { return session.CreateUpdateSearcher().Search("IsInstalled=0 and IsHidden=0 and Type='Driver'").Updates; }

        public static List<DriverItem> Installed()
        {
            List<DriverItem> r = new List<DriverItem>();
            using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT DeviceName,DriverProviderName,DriverVersion,DriverDate,HardWareID FROM Win32_PnPSignedDriver WHERE DeviceName IS NOT NULL"))
                foreach (ManagementObject o in q.Get())
                {
                    DateTime d = DateTime.MinValue; try { d = ManagementDateTimeConverter.ToDateTime(Convert.ToString(o["DriverDate"])); } catch { }
                    // 18.07.1968 (Intel) ve 21.06.2006 (Windows) are placeholders, not real dates
                    if (d.Year < 2000 || d.Date == new DateTime(2006, 6, 21)) d = DateTime.MinValue;
                    r.Add(new DriverItem { Name = Convert.ToString(o["DeviceName"]), Provider = Convert.ToString(o["DriverProviderName"]), Version = Convert.ToString(o["DriverVersion"]), Date = d, Hw = Convert.ToString(o["HardWareID"]) });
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
                dynamic u = list.Item(i); string hw = "", model = "", prov = ""; DateTime date = DateTime.MinValue; long size = 0;
                try { hw = (string)u.DriverHardwareID; model = (string)u.DriverModel; prov = (string)u.DriverProvider; date = (DateTime)u.DriverVerDate; size = Convert.ToInt64(u.MaxDownloadSize); } catch (RuntimeBinderException) { }
                DriverItem old = installed.FirstOrDefault(d => d.Hw.Equals(hw, StringComparison.OrdinalIgnoreCase)); bool gap = missing.Any(m => Fits(hw, m));
                r.Add(new DriverUpdate
                {
                    Missing = gap, Hw = hw,
                    Id = (string)u.Identity.UpdateID, Revision = (int)u.Identity.RevisionNumber, Title = model == "" ? (string)u.Title : model, Sub = (gap ? L.T("drv_tag") + " · " : "") + prov + " · " + (string)u.Title,
                    NewText = (date == DateTime.MinValue ? "" : date.ToString("dd.MM.yyyy")) + (size > 0 ? " · " + Util.Size(size) : ""), OldText = gap ? L.T("drv_tag") : old == null ? "—" : old.DateText + " · " + old.Version
                });
            }
            return r;
        }
        public static InstallResult Install(List<DriverUpdate> pick, Action<string> progress)
        {
            InstallResult res = new InstallResult(); progress(L.T("drv_point")); res.RestorePoint = RestorePoint();
            dynamic session = Session(); dynamic list = Found(session); int n = list.Count;
            for (int i = 0; i < n; i++)
            {
                dynamic u = list.Item(i); string id = (string)u.Identity.UpdateID; DriverUpdate want = pick.FirstOrDefault(p => p.Id == id); if (want == null) continue;
                // Installed one by one: a failure does not affect the others
                try
                {
                    progress(string.Format(L.T("drv_doing"), want.Title));
                    if (!(bool)u.EulaAccepted) u.AcceptEula();
                    dynamic one = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")); one.Add(u);
                    dynamic dl = session.CreateUpdateDownloader(); dl.Updates = one; if ((int)dl.Download().ResultCode != 2) { res.Failed++; continue; }
                    dynamic ins = session.CreateUpdateInstaller(); ins.Updates = one; dynamic r = ins.Install();
                    if ((int)r.ResultCode == 2) res.Ok++; else res.Failed++; if ((bool)r.RebootRequired) res.Reboot = true;
                }
                catch (Exception) { res.Failed++; }
            }
            return res;
        }
        static bool RestorePoint()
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
        /// The newest graphics drivers usually appear first on the vendor's site.
        public static string VendorPage(DriverItem d)
        {
            string p = (d.Provider + " " + d.Name).ToLowerInvariant();
            if (p.Contains("nvidia")) return "https://www.nvidia.com/Download/index.aspx";
            if (p.Contains("advanced micro") || p.Contains("amd")) return "https://www.amd.com/en/support/download/drivers.html";
            if (p.Contains("intel")) return "https://www.intel.com/content/www/us/en/support/detect.html";
            return "https://www.google.com/search?q=" + Uri.EscapeDataString(d.Provider + " " + d.Name + " driver");
        }
    }
}
