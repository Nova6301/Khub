using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Khub
{
    /// One result of the Microsoft Update Catalog
    internal class CatalogHit { public string Id = "", Title = "", Products = "", Version = "", Size = ""; public DateTime Date; }

    /// Newer drivers for every device, from the Microsoft Update Catalog: the same signed packages Windows Update has, also the ones it does not hand out by itself
    internal static class Catalog
    {
        internal static readonly List<string> Errors = new List<string>();
        const string Site = "https://www.catalog.update.microsoft.com/", Agent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Khub";
        static string Fetch(string url, string form)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; using (WebClient w = new WebClient()) { w.Headers[HttpRequestHeader.UserAgent] = Agent; w.Encoding = System.Text.Encoding.UTF8; if (form == null) return w.DownloadString(url); w.Headers[HttpRequestHeader.ContentType] = "application/x-www-form-urlencoded"; return w.UploadString(url, form); }
        }
        static string Text(string html) { return WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(html, "<[^>]+>", " "), @"\s+", " ")).Trim(); }
        internal static List<CatalogHit> Read(string html)
        {
            List<CatalogHit> r = new List<CatalogHit>();
            foreach (string row in html.Split(new string[] { "<tr id=\"" }, StringSplitOptions.None).Skip(1))
            {
                int end = row.IndexOf("_R", StringComparison.Ordinal); if (end < 30) continue; List<string> c = Regex.Matches(row, @"<td[^>]*>([\s\S]*?)</td>").Cast<Match>().Select(m => Text(m.Groups[1].Value)).ToList(); if (c.Count < 7) continue; DateTime d;
                DateTime.TryParseExact(c[4], "M/d/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out d); if (d.Year < 2000) d = DateTime.MinValue; /* Intel writes 1968 for no date */ r.Add(new CatalogHit { Id = row.Substring(0, end), Title = c[1], Products = c[2], Date = d, Version = c[5], Size = c[6].Split(' ').Take(2).Aggregate((a, b) => a + " " + b) });
            }
            return r;
        }
        static readonly Dictionary<string, int> Builds = new Dictionary<string, int> { { "1507", 10240 }, { "1511", 10586 }, { "1607", 14393 }, { "1703", 15063 }, { "1709", 16299 }, { "1803", 17134 }, { "1809", 17763 }, { "1903", 18362 }, { "1909", 18363 }, { "2004", 19041 }, { "Vibranium", 19041 }, { "20H2", 19042 }, { "21H1", 19043 }, { "Cobalt", 22000 }, { "Nickel", 22621 }, { "23H2", 22631 }, { "Germanium", 26100 }, { "24H2", 26100 }, { "25H2", 26200 } };
        /// The oldest Windows build a catalog entry is meant for; int.MaxValue for server-only or unknown products
        internal static int Needs(string products)
        {
            int best = int.MaxValue;
            foreach (Match m in Regex.Matches(products, @"Windows (10|11)( Client)?( S)?, (version )?(\w+) and later", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                string v = m.Groups[5].Value; bool eleven = m.Groups[1].Value == "11"; int b;
                if (v == "21H2") b = eleven ? 22000 : 19044; else if (v == "22H2") b = eleven ? 22621 : 19045; else if (!Builds.TryGetValue(v, out b)) continue; best = Math.Min(best, b);
            }
            if (best == int.MaxValue && Regex.IsMatch(products, @"^Windows 10 and later drivers|Windows 10 and later upgrade", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) best = 10240; return best;
        }
        internal static int Compare(string a, string b)
        {
            Func<string, long[]> p = s => s.Split('.').Select(x => { long n; return long.TryParse(x.Trim(), out n) ? n : 0; }).ToArray(); long[] x1 = p(a), y1 = p(b);
            for (int i = 0; i < Math.Max(x1.Length, y1.Length); i++) { long u = i < x1.Length ? x1[i] : 0, v = i < y1.Length ? y1[i] : 0; if (u != v) return u.CompareTo(v); } return 0;
        }
        /// The newest entry this Windows can take; ARM packages left out
        internal static CatalogHit Best(List<CatalogHit> hits, int build)
        {
            return hits.Where(h => Needs(h.Products) <= build && h.Title.IndexOf("ARM64", StringComparison.OrdinalIgnoreCase) < 0 && h.Version != "" && h.Version != "n/a").OrderByDescending(h => h.Version, Comparer<string>.Create(Compare)).ThenByDescending(h => Needs(h.Products)).FirstOrDefault();
        }
        /// What to search for: the device's exact ID first, then the same chip without the board maker's number
        internal static List<string> Queries(string hw)
        {
            List<string> q = new List<string>(); string id = Regex.Replace(hw.ToUpperInvariant(), @"&REV_\w+|&MI_\w+|&REV_\w+$", "");
            q.Add(id); string chip = Regex.Replace(id, @"&SUBSYS_\w+", ""); if (chip != id) q.Add(chip); return q;
        }
        static int Build { get { return Environment.OSVersion.Version.Build; } }

        /// Devices with a maker's driver, or none at all; Windows' own drivers and virtual devices are left alone
        internal static List<DriverItem> Devices(List<DriverItem> installed, List<string[]> missing)
        {
            Func<string, bool> real = h => Regex.IsMatch(h ?? "", @"^(PCI|USB|HDAUDIO|ACPI|HID|BTH|BTHENUM|DISPLAY|MONITOR)\\", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) && !h.StartsWith("PCI\\VEN_1002", StringComparison.OrdinalIgnoreCase) && !h.StartsWith("PCI\\VEN_10DE", StringComparison.OrdinalIgnoreCase); // graphics cards come from their maker
            List<DriverItem> r = installed.Where(d => real(d.Hw) && d.Provider != "" && d.Provider.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) < 0).GroupBy(d => d.Hw.ToUpperInvariant()).Select(g => g.First()).ToList();
            foreach (string[] m in missing) if (m.Length > 1 && real(m[1])) r.Add(new DriverItem { Name = m[0], Hw = m[1], Version = "", Provider = "" });
            return r;
        }
        /// Searches four devices at a time; each search takes about a second
        public static List<DriverUpdate> Scan(List<DriverItem> devices, Action<int, int> progress, CancellationToken stop)
        {
            List<DriverUpdate> r = new List<DriverUpdate>(); int done = 0; object gate = new object(); Dictionary<string, List<CatalogHit>> cache = new Dictionary<string, List<CatalogHit>>();
            Parallel.ForEach(devices, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = stop }, d =>
            {
                try
                {
                    CatalogHit best = null;
                    foreach (string q in Queries(d.Hw))
                    {
                        List<CatalogHit> hits; lock (gate) cache.TryGetValue(q, out hits);
                        if (hits == null) { hits = Read(Fetch(Site + "Search.aspx?q=" + Uri.EscapeDataString(q), null)); lock (gate) cache[q] = hits; }
                        best = Best(hits, Build); if (best != null) break;
                    }
                    if (best != null && (d.Version == "" || Compare(best.Version, d.Version) > 0))
                        lock (gate) r.Add(new DriverUpdate { Id = "catalog:" + best.Id, Hw = d.Hw, Missing = d.Version == "", Class = d.Class, Maker = d.Provider, OldVer = d.Version, OldDate = d.Date, NewVer = best.Version, NewDate = best.Date, Title = d.Name, Sub = (d.Version == "" ? L.T("drv_tag") + " · " : "") + L.T("cat_src") + " · " + best.Title, NewText = best.Version + " · " + (best.Date > DateTime.MinValue ? best.Date.ToString("dd.MM.yyyy") : "") + " · " + best.Size, OldText = d.Version == "" ? L.T("drv_tag") : d.Version + (d.Date > DateTime.MinValue ? " · " + d.DateText : "") });
                }
                catch (WebException e) { lock (gate) Errors.Add(d.Name + ": " + e.Message); } catch (IOException e) { lock (gate) Errors.Add(d.Name + ": " + e.Message); } catch (Exception e) { lock (gate) Errors.Add(d.Name + ": " + e.GetType().Name + " " + e.Message); }
                lock (gate) { done++; progress(done, devices.Count); }
            });
            return r.OrderByDescending(x => x.Missing).ThenBy(x => x.Title).ToList();
        }

        // ---- Installing ----
        /// Drivers of the PCI Express slots and the host bridge restart the slot the graphics card sits in; they are installed last
        internal static bool Restarts(DriverUpdate u) { return System.Text.RegularExpressions.Regex.IsMatch(u.Title ?? "", @"PCI Express|PEG\d|Root Port|Host Bridge|PCIe Controller", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); }
        internal static string LinkOf(string id)
        {
            string js = Fetch(Site + "DownloadDialog.aspx", "updateIDs=" + Uri.EscapeDataString("[{\"size\":0,\"languages\":\"\",\"uidInfo\":\"" + id + "\",\"updateID\":\"" + id + "\"}]"));
            Match m = Regex.Match(js, @"downloadInformation\[0\]\.files\[0\]\.url = '(https://[^']+)'"); if (!m.Success) throw new InvalidDataException(L.T("cat_nolink")); Uri u = new Uri(m.Groups[1].Value);
            if (!u.Host.EndsWith(".windowsupdate.com", StringComparison.OrdinalIgnoreCase) && !u.Host.EndsWith(".microsoft.com", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(L.T("cat_nolink")); return u.AbsoluteUri;
        }
        /// Downloads the package, checks that Microsoft signed it, unpacks it and lets Windows' own pnputil install it; pnputil installs it only if it fits the device and ranks above the current driver
        public static bool Install(DriverUpdate u, out bool reboot)
        {
            reboot = false; string id = u.Id.Substring("catalog:".Length), dir = Path.Combine(GpuDriver.Folder, "catalog-" + id.Substring(0, 8)), cab = dir + ".cab"; Directory.CreateDirectory(GpuDriver.Folder);
            try
            {
                using (WebClient w = new WebClient()) { w.Headers[HttpRequestHeader.UserAgent] = Agent; w.DownloadFile(LinkOf(id), cab); }
                if (!GpuDriver.Signed(cab, "Microsoft")) throw new InvalidDataException(string.Format(L.T("gd_unsigned"), "Microsoft"));
                if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir); string sys = Environment.SystemDirectory;
                Run(Path.Combine(sys, "expand.exe"), "\"" + cab + "\" -F:* \"" + dir + "\""); if (!Directory.GetFiles(dir, "*.inf", SearchOption.AllDirectories).Any()) throw new InvalidDataException(L.T("cat_noinf"));
                string pnp = Path.Combine(sys, "pnputil.exe"); if (!File.Exists(pnp)) pnp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "sysnative", "pnputil.exe");
                int code = Run(pnp, "/add-driver \"" + Path.Combine(dir, "*.inf") + "\" /subdirs /install"); reboot = code == 3010; return code == 0 || code == 3010;
            }
            finally { try { File.Delete(cab); if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        static int Run(string exe, string args) { using (Process p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) { p.StandardOutput.ReadToEnd(); p.WaitForExit(300000); return p.ExitCode; } }
    }
}
