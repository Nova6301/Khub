using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Khub
{
    /// The newest graphics driver of the card's maker, next to the one installed
    internal class GpuOffer
    {
        public string Vendor = "", Gpu = "", Installed = "", Latest = "", Url = "", Referer, Signer = "", Error; public DateTime InstalledDate, LatestDate; public bool Newer, Helper; // Helper: the maker's own tool picks the driver
        public string File { get { return Url == "" ? "" : Uri.UnescapeDataString(Url.Substring(Url.LastIndexOf('/') + 1)); } }
    }

    /// Graphics drivers straight from AMD, NVIDIA or Intel. Only the maker's own servers are used and nothing runs unless the maker signed it.
    internal static class GpuDriver
    {
        const string Agent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Khub", AmdPage = "https://www.amd.com/en/support/download/drivers.html";
        static string Get(string url, string referer)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; using (WebClient w = new WebClient()) { w.Headers[HttpRequestHeader.UserAgent] = Agent; if (referer != null) w.Headers[HttpRequestHeader.Referer] = referer; w.Encoding = System.Text.Encoding.UTF8; return w.DownloadString(url); }
        }
        // ---- What is installed ----
        /// The real graphics card (PCI), not virtual display drivers
        public static GpuOffer Installed()
        {
            using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT Name,DriverVersion,DriverDate,PNPDeviceID FROM Win32_VideoController"))
                foreach (ManagementObject o in q.Get().Cast<ManagementObject>().OrderBy(x => Rank(Convert.ToString(x["PNPDeviceID"])))) // NVIDIA, then AMD, then Intel: a gaming card comes before the graphics inside the processor
                {
                    string id = Convert.ToString(o["PNPDeviceID"]).ToUpperInvariant(); string v = id.Contains("VEN_1002") ? "amd" : id.Contains("VEN_10DE") ? "nvidia" : id.Contains("VEN_8086") ? "intel" : null; if (v == null || !id.StartsWith("PCI\\")) continue;
                    DateTime d = DateTime.MinValue; try { d = ManagementDateTimeConverter.ToDateTime(Convert.ToString(o["DriverDate"])); } catch (FormatException) { } catch (ArgumentOutOfRangeException) { }
                    return new GpuOffer { Vendor = v, Gpu = Convert.ToString(o["Name"]), Installed = Convert.ToString(o["DriverVersion"]), InstalledDate = d };
                }
            return null;
        }
        internal static int Rank(string pnp) { string id = pnp.ToUpperInvariant(); return id.Contains("VEN_10DE") ? 0 : id.Contains("VEN_1002") ? 1 : id.Contains("VEN_8086") ? 2 : 3; }
        /// NVIDIA's own number: 32.0.15.6214 is 562.14
        internal static string NvidiaVersion(string windows) { string[] p = windows.Split('.'); if (p.Length < 4) return ""; string s = (p[2] + p[3]).PadLeft(5, '0'); s = s.Substring(s.Length - 5); return s.Substring(0, 3) + "." + s.Substring(3); }
        internal static int Compare(string a, string b) { double x, y; return double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out y) ? x.CompareTo(y) : 0; }

        // ---- What is new ----
        /// AMD's page links its "auto-detect" installer, named with the version and the release date (yymmdd)
        internal static bool ReadAmd(string html, GpuOffer o)
        {
            Match m = Regex.Match(html, @"https://drivers\.amd\.com/drivers/installer/[\w./-]+?/amd-software-adrenalin-edition-(\d+\.\d+\.\d+)-minimalsetup-(\d{6})_web\.exe"); if (!m.Success) return false; DateTime d;
            o.Url = m.Value; o.Referer = "https://www.amd.com/"; o.Latest = "Adrenalin " + m.Groups[1].Value; if (DateTime.TryParseExact(m.Groups[2].Value, "yyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) o.LatestDate = d;
            o.Newer = o.LatestDate > DateTime.MinValue && o.InstalledDate > DateTime.MinValue && o.InstalledDate < o.LatestDate.AddDays(-10); return true; // the driver inside is dated a few days before the release
        }
        /// NVIDIA's product list gives the series and product codes for the card's name
        internal static int[] NvidiaProduct(string xml, string gpu)
        {
            Func<string, string> clean = s => Regex.Replace(s.Replace("NVIDIA ", "").Trim(), @"\s+", " "); string want = clean(gpu);
            foreach (Match m in Regex.Matches(xml, @"<LookupValue ParentID=""(\d+)""><Name>([^<]+)</Name><Value>(\d+)</Value>")) if (clean(m.Groups[2].Value).Equals(want, StringComparison.OrdinalIgnoreCase)) return new int[] { int.Parse(m.Groups[1].Value), int.Parse(m.Groups[3].Value) };
            // Names Windows writes differently (Max-Q, OEM): one GeForce package serves every recent card, so a current card of the same kind gives the same driver
            if (!Regex.IsMatch(want, @"^GeForce (RTX|GTX 1[0-9]|GTX 9|MX)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
            return Regex.IsMatch(want, @"Laptop|Max-Q|Mobile|\bMX", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? new int[] { 129, 1006 } : new int[] { 127, 1015 };
        }
        internal static bool ReadNvidia(string json, GpuOffer o)
        {
            Func<string, string> f = k => { Match m = Regex.Match(json, "\"" + k + "\"\\s*:\\s*\"([^\"]*)\""); return m.Success ? Uri.UnescapeDataString(m.Groups[1].Value) : ""; }; string v = f("Version"), url = f("DownloadURL"); if (v == "" || !url.StartsWith("https://us.download.nvidia.com/")) return false;
            DateTime d; o.Latest = v; o.Url = url; if (DateTime.TryParseExact(f("ReleaseDateTime"), "ddd MMM dd, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) o.LatestDate = d; o.Newer = Compare(v, NvidiaVersion(o.Installed)) > 0; return true;
        }
        public static GpuOffer Check()
        {
            GpuOffer o = Installed(); if (o == null) return null;
            try
            {
                if (o.Vendor == "amd") { o.Signer = "Advanced Micro Devices"; if (!ReadAmd(Get(AmdPage, null), o)) o.Error = "AMD"; }
                else if (o.Vendor == "nvidia")
                {
                    o.Signer = "NVIDIA Corporation"; int[] p = NvidiaProduct(Get("https://www.nvidia.com/Download/API/lookupValueSearch.aspx?TypeID=3", null), o.Gpu); if (p == null) { o.Error = "NVIDIA"; return o; }
                    if (!ReadNvidia(Get("https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php?func=DriverManualLookup&psid=" + p[0] + "&pfid=" + p[1] + "&osID=57&languageCode=1033&beta=0&isWHQL=1&dltype=-1&dch=1&upCRD=0&qnf=0&sort1=0&numberOfResults=1", null), o)) o.Error = "NVIDIA";
                }
                else { o.Signer = "Intel Corporation"; o.Helper = true; o.Url = "https://dsadata.intel.com/installer"; } // Intel's assistant chooses the right driver itself
            }
            catch (WebException e) { o.Error = e.Message; }
            return o;
        }

        // ---- Download, check, run ----
        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)] static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, IntPtr data);
        /// True only if Windows accepts the file's signature and the certificate belongs to the given company
        public static bool Signed(string path, string company)
        {
            IntPtr name = Marshal.StringToHGlobalUni(path), file = Marshal.AllocHGlobal(32), data = Marshal.AllocHGlobal(88);
            try
            {
                for (int i = 0; i < 32; i += 8) Marshal.WriteInt64(file, i, 0); Marshal.WriteInt32(file, 0, 32); Marshal.WriteIntPtr(file, 8, name);
                for (int i = 0; i < 88; i += 8) Marshal.WriteInt64(data, i, 0); Marshal.WriteInt32(data, 0, 88); Marshal.WriteInt32(data, 24, 2); Marshal.WriteInt32(data, 28, 0); Marshal.WriteInt32(data, 32, 1); Marshal.WriteIntPtr(data, 40, file); // no UI, no revocation check, a file
                Guid verify = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); if (WinVerifyTrust(new IntPtr(-1), ref verify, data) != 0) return false;
                string who = System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(path).Subject; return Regex.IsMatch(who, @"(^|,\s*)(CN|O)=""?" + Regex.Escape(company) + @"(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
            catch (System.Security.Cryptography.CryptographicException) { return false; }
            finally { Marshal.FreeHGlobal(name); Marshal.FreeHGlobal(file); Marshal.FreeHGlobal(data); }
        }
        public static string Folder { get { return Path.Combine(Path.GetTempPath(), "Khub", "drivers"); } }
        /// Downloads into a folder of its own; a file that the maker did not sign is deleted at once
        public static string Download(GpuOffer o, Action<int> progress, CancellationToken stop)
        {
            Directory.CreateDirectory(Folder); foreach (string old in Directory.GetFiles(Folder)) try { System.IO.File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            string name = o.Helper ? "Intel-Driver-Support-Assistant.exe" : o.File; string path = Path.Combine(Folder, Path.GetFileName(name)); ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (WebClient w = new WebClient())
            {
                w.Headers[HttpRequestHeader.UserAgent] = Agent; if (o.Referer != null) w.Headers[HttpRequestHeader.Referer] = o.Referer; w.DownloadProgressChanged += (s, e) => progress(e.ProgressPercentage); stop.Register(w.CancelAsync);
                try { w.DownloadFileTaskAsync(new Uri(o.Url), path).Wait(); } catch (AggregateException e) { try { System.IO.File.Delete(path); } catch (IOException) { } if (stop.IsCancellationRequested) throw new OperationCanceledException(); throw e.InnerException; }
            }
            if (!Signed(path, o.Signer)) { try { System.IO.File.Delete(path); } catch (IOException) { } throw new InvalidDataException(string.Format(L.T("gd_unsigned"), o.Signer)); }
            return path;
        }
    }

    internal partial class MainWindow
    {
        GpuOffer gpuOffer; CancellationTokenSource gpuCts; Task gpuCheck = Task.FromResult(0);
        void InitGpuDriver() { Btn("GGpuGo").Click += delegate { if (gpuCts != null) gpuCts.Cancel(); else GpuDriverRun(false); }; }
        async Task CheckGpuDriver()
        {
            Txt("GGpuState").Text = L.T("gd_checking"); Btn("GGpuGo").IsEnabled = false; GpuOffer o = await Task.Run(() => { try { return GpuDriver.Check(); } catch (Exception) { return null; } }); ShowGpuOffer(o);
        }
        internal void ShowGpuOffer(GpuOffer o)
        {
            gpuOffer = o; Show_("GGpuCard", o != null); if (o == null) return; string vendor = o.Vendor == "amd" ? "AMD" : o.Vendor == "nvidia" ? "NVIDIA" : "Intel";
            Txt("GGpuName").Text = o.Gpu; Txt("GGpuNow").Text = Fmt("gd_now", o.Vendor == "nvidia" && GpuDriver.NvidiaVersion(o.Installed) != "" ? GpuDriver.NvidiaVersion(o.Installed) + " (" + o.Installed + ")" : o.Installed, o.InstalledDate > DateTime.MinValue ? o.InstalledDate.ToString("dd.MM.yyyy") : "—");
            Txt("GGpuNew").Text = o.Error != null ? Fmt("gd_err", vendor) : o.Helper ? L.T("gd_intel") : Fmt("gd_new", vendor, o.Latest, o.LatestDate > DateTime.MinValue ? o.LatestDate.ToString("dd.MM.yyyy") : "");
            Txt("GGpuState").Text = o.Error != null ? "" : o.Helper ? "" : L.T(o.Newer ? "gd_newer" : "gd_same"); Txt("GGpuState").Foreground = new System.Windows.Media.SolidColorBrush(o.Newer ? System.Windows.Media.Color.FromRgb(240, 168, 60) : System.Windows.Media.Color.FromRgb(53, 184, 159));
            Btn("GGpuGo").Content = L.T(o.Helper ? "gd_helper" : o.Newer ? "gd_go" : "gd_again"); Btn("GGpuGo").IsEnabled = o.Error == null && o.Url != "";
        }
        /// Downloads the maker's installer, checks its signature and starts it; the maker's own setup does the rest
        async Task<bool> GpuDriverRun(bool quiet)
        {
            GpuOffer o = gpuOffer; if (o == null || o.Url == "" || gpuCts != null) return false; if (!quiet && !Ask(Fmt(o.Helper ? "gd_ask_intel" : "gd_ask", o.Vendor == "amd" ? "AMD" : o.Vendor == "nvidia" ? "NVIDIA" : "Intel", o.Latest))) return false;
            CancellationTokenSource my = gpuCts = new CancellationTokenSource(); Btn("GGpuGo").Content = L.T("m_stop"); Show_("GGpuBar", true); string path = null, err = null;
            try { path = await Task.Run(() => GpuDriver.Download(o, p => Window.Dispatcher.BeginInvoke((Action)(() => { F<System.Windows.Controls.ProgressBar>("GGpuBar").Value = p; Txt("GGpuState").Text = Fmt("gd_loading", p); })), my.Token)); }
            catch (OperationCanceledException) { } catch (Exception e) { err = e.Message; }
            gpuCts = null; Show_("GGpuBar", false); ShowGpuOffer(o); if (err != null) { Warn(Fmt("drv_err", err)); return false; } if (path == null) return false;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true, Verb = App.Admin ? "" : "runas" }); History.Add("driver", o.Gpu + " · " + (o.Helper ? "Intel" : o.Latest), ""); Txt("GGpuState").Text = L.T("gd_started"); return true; }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }
    }
}
