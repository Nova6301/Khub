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
    internal class CatalogHit { public string Id = "", Title = "", Products = "", Version = "", Size = ""; public DateTime Date, Raw; }

    /// Newer drivers for every device, from the Microsoft Update Catalog: the same signed packages Windows Update has, also the ones it does not hand out by itself
    internal static class Catalog
    {
        internal static readonly List<string> Errors = new List<string>();
        /// Devices of the last scan that Microsoft did not answer for, mostly because too many questions came in a short time
        internal static int Unanswered;
        internal static bool Limited(string html) { return html.IndexOf("Too many search requests", StringComparison.OrdinalIgnoreCase) >= 0; }
        // Answers are kept while Khub is open, so that searching again goes on where Microsoft stopped answering
        static readonly Dictionary<string, KeyValuePair<DateTime, List<CatalogHit>>> known = new Dictionary<string, KeyValuePair<DateTime, List<CatalogHit>>>();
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
                DateTime.TryParseExact(c[4], "M/d/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out d); DateTime raw = d; if (d.Year < 2000) d = DateTime.MinValue; /* Intel writes 1968 for no date */ r.Add(new CatalogHit { Id = row.Substring(0, end), Title = c[1], Products = c[2], Date = d, Raw = raw, Version = c[5], Size = c[6].Split(' ').Take(2).Aggregate((a, b) => a + " " + b) });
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
        /// Chipset parts have one driver for every board, so the search by board is left out: fewer questions, same answer
        internal static List<string> Queries(string hw, string cls)
        {
            List<string> q = Queries(hw); if (q.Count > 1 && (q[0].EndsWith("SUBSYS_00000000", StringComparison.Ordinal) || "SYSTEM".Equals(cls, StringComparison.OrdinalIgnoreCase) && q[0].StartsWith("PCI\\VEN_8086", StringComparison.Ordinal))) q.RemoveAt(0); return q;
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
        /// Searches four devices at a time; each search takes about a second. Microsoft allows some 35 in a row, then Khub waits and goes on by itself, for about two minutes at most
        public static List<DriverUpdate> Scan(List<DriverItem> devices, Action<int, int> progress, CancellationToken stop)
        {
            List<DriverUpdate> r = new List<DriverUpdate>(); int done = 0, open = 0; object gate = known; bool one = false; DateTime pause = DateTime.MinValue, end = DateTime.MaxValue;
            Parallel.ForEach(devices, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = stop }, d =>
            {
                try
                {
                    CatalogHit best = null; bool answered = true;
                    foreach (string q in Queries(d.Hw, d.Class))
                    {
                        List<CatalogHit> hits = null; KeyValuePair<DateTime, List<CatalogHit>> had; lock (gate) { if (known.TryGetValue(q, out had) && DateTime.UtcNow - had.Key < TimeSpan.FromHours(6)) hits = had.Value; }
                        if (hits == null)
                        {
                            string page = null;
                            while (page == null && DateTime.UtcNow < end)
                            {
                                // After a pause a single question goes first; the others follow once it is answered
                                double wait; bool first = false; lock (gate) { wait = (pause - DateTime.UtcNow).TotalMilliseconds; if (wait <= 0 && pause != DateTime.MinValue) { if (one) wait = 500; else one = first = true; } } if (wait > 0) { if (stop.WaitHandle.WaitOne((int)wait + 1)) return; continue; }
                                try { page = Fetch(Site + "Search.aspx?q=" + Uri.EscapeDataString(q), null); } finally { if (first) lock (gate) one = false; }
                                bool no = Limited(page); lock (gate) { if (no) { pause = DateTime.UtcNow.AddSeconds(60); if (end == DateTime.MaxValue) end = DateTime.UtcNow.AddSeconds(125); progress(-1, devices.Count); } else if (first) pause = DateTime.MinValue; } if (no) page = null;
                            }
                            if (page == null) { answered = false; break; }
                            hits = Read(page); lock (gate) known[q] = new KeyValuePair<DateTime, List<CatalogHit>>(DateTime.UtcNow, hits);
                        }
                        best = Best(hits, Build); if (best != null) break;
                    }
                    if (!answered) lock (gate) open++;
                    if (best != null && Worth(best, d) && !WasKept(best.Id, d.Version))
                        lock (gate) r.Add(new DriverUpdate { Id = "catalog:" + best.Id, Hw = d.Hw, Missing = d.Version == "", Class = d.Class, Maker = d.Provider, OldVer = d.Version, OldDate = d.Date, NewVer = best.Version, NewDate = best.Date, Title = d.Name, Sub = (d.Version == "" ? L.T("drv_tag") + " · " : "") + L.T("cat_src") + " · " + best.Title, NewText = best.Version + " · " + (best.Date > DateTime.MinValue ? best.Date.ToString("dd.MM.yyyy") : "") + " · " + best.Size, OldText = d.Version == "" ? L.T("drv_tag") : d.Version + (d.Date > DateTime.MinValue ? " · " + d.DateText : "") });
                }
                catch (WebException e) { lock (gate) { open++; Errors.Add(d.Name + ": " + e.Message); } } catch (IOException e) { lock (gate) Errors.Add(d.Name + ": " + e.Message); } catch (Exception e) { lock (gate) Errors.Add(d.Name + ": " + e.GetType().Name + " " + e.Message); }
                lock (gate) { done++; progress(done, devices.Count); }
            });
            Unanswered = open; return r.OrderByDescending(x => x.Missing).ThenBy(x => x.Title).ToList();
        }

        /// Windows ranks a driver by its date before its version, so a higher number with an older date is always refused. Intel dates its name-only packages 1968 for this very reason. The catalog's date can be a day off.
        internal static bool Worth(CatalogHit h, DriverItem d)
        {
            if (d.Version == "") return true; if (Compare(h.Version, d.Version) <= 0) return false;
            return h.Raw == DateTime.MinValue || d.Raw == DateTime.MinValue || h.Raw.AddDays(2) >= d.Raw;
        }
        /// Packages Windows looked at and left out are not offered again while the same driver is installed
        internal static bool WasKept(string id, string installed) { return Settings.Get("drv_kept", "").Split(';').Contains(id + "@" + installed); }
        internal static void Keep(DriverUpdate u)
        {
            string k = u.Id.Substring("catalog:".Length) + "@" + u.OldVer; List<string> all = Settings.Get("drv_kept", "").Split(';').Where(x => x != "" && x != k).ToList(); all.Add(k); Settings.Set("drv_kept", string.Join(";", all.Skip(Math.Max(0, all.Count - 60))));
        }

        // ---- Installing ----
        /// What pnputil's exit code means. 259: no device took the driver, because the installed one ranks higher
        internal static DriverOutcome Outcome(int code) { return code == 0 || code == 3010 || code == 1641 ? DriverOutcome.Installed : code == 259 ? DriverOutcome.Kept : DriverOutcome.Failed; }
        /// Drivers of the PCI Express slots and the host bridge restart the slot the graphics card sits in; they are installed last
        internal static bool Restarts(DriverUpdate u) { return System.Text.RegularExpressions.Regex.IsMatch(u.Title ?? "", @"PCI Express|PEG\d|Root Port|Host Bridge|PCIe Controller", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); }
        internal static string LinkOf(string id)
        {
            string js = Fetch(Site + "DownloadDialog.aspx", "updateIDs=" + Uri.EscapeDataString("[{\"size\":0,\"languages\":\"\",\"uidInfo\":\"" + id + "\",\"updateID\":\"" + id + "\"}]"));
            Match m = Regex.Match(js, @"downloadInformation\[0\]\.files\[0\]\.url = '(https://[^']+)'"); if (!m.Success) throw new InvalidDataException(L.T("cat_nolink")); Uri u = new Uri(m.Groups[1].Value);
            if (!u.Host.EndsWith(".windowsupdate.com", StringComparison.OrdinalIgnoreCase) && !u.Host.EndsWith(".microsoft.com", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(L.T("cat_nolink")); return u.AbsoluteUri;
        }
        /// Downloads the package, checks that Microsoft signed it, unpacks it and lets Windows' own pnputil install it; pnputil installs it only if it fits the device and ranks above the current driver
        public static DriverOutcome Install(DriverUpdate u, out bool reboot)
        {
            reboot = false; string id = u.Id.Substring("catalog:".Length), dir = Path.Combine(GpuDriver.Folder, "catalog-" + id.Substring(0, 8)), cab = dir + ".cab"; Directory.CreateDirectory(GpuDriver.Folder);
            try
            {
                using (WebClient w = new WebClient()) { w.Headers[HttpRequestHeader.UserAgent] = Agent; w.DownloadFile(LinkOf(id), cab); }
                if (!GpuDriver.Signed(cab, "Microsoft")) throw new InvalidDataException(string.Format(L.T("gd_unsigned"), "Microsoft"));
                if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir); string sys = Environment.SystemDirectory;
                Run(Path.Combine(sys, "expand.exe"), "\"" + cab + "\" -F:* \"" + dir + "\""); if (!Directory.GetFiles(dir, "*.inf", SearchOption.AllDirectories).Any()) throw new InvalidDataException(L.T("cat_noinf"));
                string pnp = Path.Combine(sys, "pnputil.exe"); if (!File.Exists(pnp)) pnp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "sysnative", "pnputil.exe");
                int code = Run(pnp, "/add-driver \"" + Path.Combine(dir, "*.inf") + "\" /subdirs /install"); reboot = code == 3010 || code == 1641; DriverOutcome o = Outcome(code); if (o == DriverOutcome.Failed) throw new InvalidOperationException(string.Format(L.T("drv_code"), "0x" + code.ToString("X8"))); return o;
            }
            finally { try { File.Delete(cab); if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        static int Run(string exe, string args) { using (Process p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) { p.StandardOutput.ReadToEnd(); p.WaitForExit(300000); return p.ExitCode; } }
    }
}
