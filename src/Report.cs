using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;

namespace Khub
{
    /// Builds a self-contained report file with system info, disk health, sensors and test results.
    internal static class Report
    {
        public class Data { public List<Tile> Tiles; public List<Section> Sections; public List<DiskItem> Disks; public List<Sensor> Sensors; public List<HistoryItem> Tests; }
        static readonly string[] Private = { "r_serial", "r_mac", "r_ip", "r_gw", "r_dns", "r_pcname", "r_user", "r_ucode", "r_group" };

        static string Mask(string s)
        {
            s = CrashLog.Hide(s); string u = Environment.UserName; if (u.Length > 2) s = Regex.Replace(s, @"\b" + Regex.Escape(u) + @"\b", "user", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\b\d{1,3}(\.\d{1,3}){3}\b", m => m.Value.Split('.').All(x => int.Parse(x) < 256) && m.Value.StartsWith("1") && (m.Value.StartsWith("10.") || m.Value.StartsWith("192.168.") || m.Value.StartsWith("172.") || m.Value.StartsWith("169.254.")) ? "•••" : m.Value);
            return Regex.Replace(s, @"\b([0-9A-F]{2}[-:]){5}[0-9A-F]{2}\b", "•••", RegexOptions.IgnoreCase);
        }
        public static string Html(Data d, bool hide)
        {
            Func<string, string> e = s => WebUtility.HtmlEncode(hide ? Mask(s ?? "") : s ?? ""); HashSet<string> secret = new HashSet<string>(Private.Select(L.T)); StringBuilder b = new StringBuilder();
            b.Append("<!DOCTYPE html><html lang=\"" + (L.Lang == 0 ? "tr" : "en") + "\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>" + e(L.T("rp_title")) + "</title><style>*{box-sizing:border-box}body{font:14px/1.5 'Segoe UI',sans-serif;color:#1a1d26;background:#f4f5f9;margin:0}main{max-width:900px;margin:0 auto;padding:36px 24px}h1{font-size:26px;margin:0}h2{font-size:17px;margin:30px 0 10px;break-after:avoid}.sub{color:#5a6273;margin:4px 0 24px}.grid{display:grid;grid-template-columns:repeat(3,1fr);gap:10px}.card{background:#fff;border:1px solid #e0e4ec;border-radius:10px;padding:14px 16px;break-inside:avoid}.card small{color:#5a6273;display:block}.card b{display:block;font-size:15px}table{width:100%;border-collapse:collapse;background:#fff;border:1px solid #e0e4ec}td,th{text-align:left;padding:6px 12px;border-bottom:1px solid #ebedf3;vertical-align:top;overflow-wrap:anywhere}th{color:#5a6273;font-weight:600}tr{break-inside:avoid}td:first-child{width:34%;color:#5a6273}.s td:first-child,.s th:first-child{width:46%}.ok{color:#137a64;font-weight:600}.bad{color:#b3362d;font-weight:600}.foot{color:#5a6273;font-size:12px;margin-top:30px}@media print{body{background:#fff}main{padding:0}}@media(max-width:640px){.grid{grid-template-columns:1fr}}</style></head><body><main>");
            b.Append("<h1>" + e(L.T("rp_title")) + "</h1><p class=\"sub\">" + DateTime.Now.ToString("dd.MM.yyyy HH:mm") + " · Khub " + Update.Current.ToString(3) + (hide ? " · " + e(L.T("rp_hidden")) : "") + "</p><div class=\"grid\">");
            foreach (Tile t in d.Tiles) b.Append("<div class=\"card\"><small>" + e(t.Title) + "</small><b>" + e(t.Main) + "</b><small>" + e(t.Sub).Replace("\n", "<br>") + "</small></div>"); b.Append("</div>");
            b.Append("<h2>" + e(L.T("rp_tests")) + "</h2>"); if (d.Tests.Count == 0) b.Append("<p class=\"sub\">" + e(L.T("rp_notests")) + "</p>"); else { b.Append("<table>"); foreach (HistoryItem t in d.Tests) b.Append("<tr><td>" + e(t.WhenText) + "</td><td class=\"" + (t.Undo == "!" ? "bad" : "ok") + "\">" + e(t.Text) + "</td></tr>"); b.Append("</table>"); }
            if (d.Disks.Count > 0) { b.Append("<h2>" + e(L.T("n_disk")) + "</h2>"); foreach (DiskItem k in d.Disks) { b.Append("<table style=\"margin-bottom:10px\"><tr><th>" + e(k.Name) + "</th><th class=\"" + (k.Level > 0 ? "bad" : "ok") + "\">" + e(k.Health) + "</th></tr><tr><td></td><td>" + e(k.Sub) + "</td></tr>"); foreach (Row r in k.Rows) b.Append("<tr><td>" + e(r.Key) + "</td><td>" + e(r.Value) + "</td></tr>"); b.Append("</table>"); } }
            if (d.Sensors.Count > 0)
            {
                b.Append("<h2>" + e(L.T("n_sens")) + "</h2><table class=\"s\"><tr><th>" + e(L.T("sn_name")) + "</th><th>" + e(L.T("sn_now")) + "</th><th>" + e(L.T("sn_min")) + "</th><th>" + e(L.T("sn_max")) + "</th><th>" + e(L.T("sn_avg")) + "</th></tr>");
                foreach (IGrouping<string, Sensor> g in d.Sensors.Where(x => !x.Name.StartsWith(L.T("sn_thread"))).GroupBy(x => x.Group)) { b.Append("<tr><th colspan=\"5\">" + e(g.Key) + "</th></tr>"); foreach (Sensor s in g) b.Append("<tr><td>" + e(s.Title) + "</td><td>" + e(s.Now) + "</td><td>" + e(s.Min) + "</td><td>" + e(s.Max) + "</td><td>" + e(s.Avg) + "</td></tr>"); } b.Append("</table>");
            }
            foreach (Section s in d.Sections) { b.Append("<h2>" + e(s.Title) + "</h2><table>"); foreach (Row r in s.All) b.Append("<tr><td>" + e(r.Key) + "</td><td>" + (hide && secret.Contains(r.Key.Trim()) || hide && secret.Contains(r.Key) ? "•••" : e(r.Value)) + "</td></tr>"); b.Append("</table>"); }
            b.Append("<p class=\"foot\">" + e(L.T("smart_note")) + "</p></main></body></html>"); return b.ToString();
        }
        /// Edge ships with Windows and prints the page without opening a window.
        public static void Pdf(string html, string pdf)
        {
            string exe = new Environment.SpecialFolder[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }.Select(f => Path.Combine(Environment.GetFolderPath(f), @"Microsoft\Edge\Application\msedge.exe")).FirstOrDefault(File.Exists); if (exe == null) throw new FileNotFoundException(L.T("rp_noedge"));
            string dir = Path.Combine(Path.GetTempPath(), "KhubReport_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            try
            {
                string f = Path.Combine(dir, "report.html"), o = Path.Combine(dir, "report.pdf"); File.WriteAllText(f, html, new UTF8Encoding(true));
                using (Process p = Process.Start(new ProcessStartInfo(exe, "--headless --disable-gpu --no-first-run --no-pdf-header-footer --user-data-dir=\"" + dir + "\\profile\" --print-to-pdf=\"" + o + "\" \"" + new Uri(f).AbsoluteUri + "\"") { UseShellExecute = false, CreateNoWindow = true }))
                { Stopwatch s = Stopwatch.StartNew(); while (s.ElapsedMilliseconds < 30000 && !(p.HasExited && File.Exists(o))) { if (p.HasExited && s.ElapsedMilliseconds > 8000) break; System.Threading.Thread.Sleep(150); } if (!p.HasExited) p.Kill(); }
                if (!File.Exists(o)) throw new IOException(L.T("rp_pdffail")); File.Copy(o, pdf, true);
            }
            finally { for (int i = 0; i < 10; i++) try { Directory.Delete(dir, true); break; } catch { System.Threading.Thread.Sleep(200); } }
        }
    }

    internal partial class MainWindow
    {
        void InitReport() { foreach (string n in new string[] { "SReport", "TReport" }) Btn(n).Click += delegate { MakeReport(); }; }
        async void MakeReport()
        {
            Microsoft.Win32.SaveFileDialog d = new Microsoft.Win32.SaveFileDialog { Filter = "PDF|*.pdf|HTML|*.html", FileName = "khub-" + DateTime.Now.ToString("yyyyMMdd-HHmm") }; if (d.ShowDialog(Window) != true) return;
            bool hide = Ask(L.T("rp_hide")), pdf = d.FilterIndex == 1; foreach (string n in new string[] { "SReport", "TReport" }) { Btn(n).IsEnabled = false; Btn(n).Content = L.T("rp_busy"); }
            try
            {
                List<Sensor> s = sensors.ToList(); Report.Data data = await Task.Run(() => new Report.Data { Tiles = SysInfo.Summary(), Sections = SysInfo.Quick(), Disks = SysInfo.Disks(), Tests = History.Read().Where(h => h.Type == "test").Take(20).ToList() }); data.Sensors = s;
                string html = Report.Html(data, hide); await Task.Run(() => { if (pdf) Report.Pdf(html, d.FileName); else File.WriteAllText(d.FileName, html, new UTF8Encoding(true)); }); Process.Start(d.FileName);
            }
            catch (Exception e) { Warn(e.Message); }
            foreach (string n in new string[] { "SReport", "TReport" }) { Btn(n).IsEnabled = true; Btn(n).Content = L.T("rp_make"); }
        }
    }
}
