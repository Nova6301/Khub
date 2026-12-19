using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Khub
{
    public class PingRow { public string Name { get; set; } public string Address { get; set; } public string Avg { get; set; } public string Jitter { get; set; } public string Loss { get; set; } public string Color { get; set; } }
    internal static class NetTest
    {
        const string Host = "https://speed.cloudflare.com/";
        /// Average and jitter in ms, loss in percent
        public static void Stats(List<long> ok, int sent, out double avg, out double jitter, out double loss) { avg = ok.Count == 0 ? 0 : ok.Average(); jitter = ok.Count < 2 ? 0 : ok.Skip(1).Zip(ok, (a, b) => (double)Math.Abs(a - b)).Average(); loss = sent == 0 ? 0 : 100.0 * (sent - ok.Count) / sent; }
        public static PingRow Ping(string name, string address, int count, CancellationToken ct)
        {
            List<long> ok = new List<long>(); int sent = 0; using (Ping p = new Ping()) for (int i = 0; i < count && !ct.IsCancellationRequested; i++) { sent++; try { PingReply r = p.Send(address, 1500); if (r.Status == IPStatus.Success) ok.Add(r.RoundtripTime); } catch (PingException) { } Thread.Sleep(100); }
            double a, j, l; Stats(ok, sent, out a, out j, out l); return new PingRow { Name = name, Address = address, Avg = ok.Count == 0 ? "—" : a.ToString("0") + " ms", Jitter = ok.Count < 2 ? "—" : j.ToString("0.0") + " ms", Loss = L.Pct(l.ToString("0")), Color = l >= 100 ? "#8D96A5" : l > 2 || a > 120 ? "#E5675F" : l > 0 || a > 60 ? "#E0A84A" : "#35B89F" };
        }
        public static string Gateway() { return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up).SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address).Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !a.Equals(IPAddress.Any)).Select(a => a.ToString()).FirstOrDefault(); }

        /// Measured up to the last byte: the server may stop answering very fast connections, and that silence is not their speed
        public static double Rate(long bytes, long start, double from, double last) { return last - from >= 0.3 && bytes > start ? (bytes - start) * 8 / (last - from) : last > 0 ? bytes * 8 / last : 0; }
        /// Bits per second over several connections; the first second is left out while the connections speed up.
        public static double Speed(bool up, double seconds, int lines, CancellationToken ct, Action<double> progress, out long used)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; ServicePointManager.DefaultConnectionLimit = Math.Max(32, ServicePointManager.DefaultConnectionLimit); ServicePointManager.Expect100Continue = false;
            long bytes = 0, last = 0; int failures = 0; string error = null; Stopwatch sw = Stopwatch.StartNew(); double warm = Math.Min(1.5, seconds / 3); Func<bool> go = () => sw.Elapsed.TotalSeconds < seconds && !ct.IsCancellationRequested; List<HttpWebRequest> open = new List<HttpWebRequest>(); byte[] noise = new byte[65536]; new Random(1).NextBytes(noise);
            Thread[] t = Enumerable.Range(0, lines).Select(i => new Thread(delegate()
            {
                byte[] b = new byte[65536]; const int Up = 25000000;
                while (go() && Volatile.Read(ref failures) < lines * 3)
                    try
                    {
                        HttpWebRequest r = (HttpWebRequest)WebRequest.Create(Host + (up ? "__up" : "__down?bytes=25000000")); r.UserAgent = "Khub"; r.Timeout = r.ReadWriteTimeout = 8000; r.Proxy = null; lock (open) open.Add(r);
                        if (up) { r.Method = "POST"; r.ContentType = "application/octet-stream"; r.AllowWriteStreamBuffering = false; r.ContentLength = Up; using (Stream s = r.GetRequestStream()) { int sent = 0; while (sent < Up && go()) { int n = Math.Min(noise.Length, Up - sent); s.Write(noise, 0, n); sent += n; Interlocked.Add(ref bytes, n); Interlocked.Exchange(ref last, sw.ElapsedMilliseconds); } if (sent < Up) { r.Abort(); return; } } using (r.GetResponse()) { } }
                        else using (WebResponse w = r.GetResponse()) using (Stream s = w.GetResponseStream()) { int n; while ((n = s.Read(b, 0, b.Length)) > 0) { Interlocked.Add(ref bytes, n); Interlocked.Exchange(ref last, sw.ElapsedMilliseconds); if (!go()) { r.Abort(); return; } } }
                    }
                    catch (Exception e) { if (!go()) return; error = e.Message; Interlocked.Increment(ref failures); Thread.Sleep(200); }
            }) { IsBackground = true }).ToArray();
            foreach (Thread x in t) x.Start(); long at = -1; double from = 0, result = 0;
            while (go() && t.Any(x => x.IsAlive)) { Thread.Sleep(100); double now = sw.Elapsed.TotalSeconds; if (at < 0 && now >= warm) { at = Interlocked.Read(ref bytes); from = now; } else if (at >= 0 && now > from) { result = Rate(Interlocked.Read(ref bytes), at, from, Interlocked.Read(ref last) / 1000.0); progress(result); } }
            if (result <= 0) result = Rate(Interlocked.Read(ref bytes), 0, 0, Interlocked.Read(ref last) / 1000.0);
            lock (open) foreach (HttpWebRequest r in open) r.Abort(); foreach (Thread x in t) x.Join(3000); used = Interlocked.Read(ref bytes); if (used == 0 && !ct.IsCancellationRequested) throw new WebException(error ?? L.T("upd_offline")); return result;
        }
        public static string Mbps(double bits) { return bits <= 0 ? "—" : (bits / 1e6).ToString(bits < 1e8 ? "0.0" : "0"); }
    }
    internal partial class MainWindow
    {
        CancellationTokenSource netCts;
        void InitNet() { Btn("WStart").Click += delegate { if (netCts != null) netCts.Cancel(); else RunNet(); }; }
        async void RunNet()
        {
            if (Settings.Int("nethint", 0) == 0) { if (!Ask(L.T("nt_ask"))) return; Settings.Set("nethint", 1); Settings.Save(); }
            CancellationTokenSource c = netCts = new CancellationTokenSource(); Btn("WStart").Content = L.T("m_stop"); Txt("WDown").Text = Txt("WUp").Text = Txt("WPing").Text = "—"; Txt("WPingS").Text = ""; F<System.Windows.Controls.ItemsControl>("WPings").ItemsSource = null; string err = null; double down = 0, up = 0; long a = 0, b = 0; List<PingRow> rows = new List<PingRow>();
            Func<string, Action<double>> show = n => v => Window.Dispatcher.BeginInvoke((Action)(() => Txt(n).Text = NetTest.Mbps(v)));
            try
            {
                Txt("WInfo").Text = L.T("nt_ping"); List<string[]> to = new List<string[]>(); string gw = await Task.Run(() => NetTest.Gateway()); if (gw != null) to.Add(new string[] { L.T("nt_router"), gw }); to.Add(new string[] { "Cloudflare", "1.1.1.1" }); to.Add(new string[] { "Google", "8.8.8.8" });
                rows = (await Task.WhenAll(to.Select(x => Task.Run(() => NetTest.Ping(x[0], x[1], 30, c.Token))))).ToList(); if (!c.IsCancellationRequested) { F<System.Windows.Controls.ItemsControl>("WPings").ItemsSource = rows; PingRow m = rows.First(x => x.Address == "1.1.1.1"); Txt("WPing").Text = m.Avg; Txt("WPingS").Text = Fmt("nt_pings", m.Jitter, m.Loss); }
                if (!c.IsCancellationRequested) { Txt("WInfo").Text = L.T("nt_down"); Task<PingRow> busy = Task.Run(() => NetTest.Ping("", "1.1.1.1", 45, c.Token)); down = await Task.Run(() => NetTest.Speed(false, 9, 6, c.Token, show("WDown"), out a)); PingRow l = await busy; Txt("WDown").Text = NetTest.Mbps(down); if (!c.IsCancellationRequested) { l.Name = L.T("nt_loaded"); rows.Add(l); F<System.Windows.Controls.ItemsControl>("WPings").ItemsSource = rows.ToList(); } }
                if (!c.IsCancellationRequested) { Txt("WInfo").Text = L.T("nt_up"); up = await Task.Run(() => NetTest.Speed(true, 7, 4, c.Token, show("WUp"), out b)); Txt("WUp").Text = NetTest.Mbps(up); }
            }
            catch (Exception e) { err = e.Message; }
            Txt("WInfo").Text = c.IsCancellationRequested ? L.T("nt_cancel") : err != null ? err : Fmt("nt_done", Util.Size(a + b)); if (err == null && !c.IsCancellationRequested) History.Add("test", L.T("n_net") + " · ↓ " + NetTest.Mbps(down) + " Mbps · ↑ " + NetTest.Mbps(up) + " Mbps · ping " + Txt("WPing").Text + " · " + L.T("nt_loss") + " " + rows.First(x => x.Address == "1.1.1.1").Loss, "");
            netCts = null; Btn("WStart").Content = L.T("a_start");
        }
    }
}
