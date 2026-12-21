using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Khub
{
    /// A small read-only web page for phones on the same home network. It shows live values and accepts nothing else:
    /// only devices on the local network, only with the secret code in the address, only GET.
    internal class PhoneServer
    {
        public const int Port = 8765, Ports = 5; public int At = Port; TcpListener listen; Thread th; volatile bool running; readonly SemaphoreSlim slots = new SemaphoreSlim(8); readonly string page; byte[] secret;
        public Func<string> Data; public int Served; public volatile string LastPhone;
        public PhoneServer(string code) { secret = Encoding.ASCII.GetBytes(code); page = Fill(App.Resource("phone.html")); }
        /// Texts go into the page escaped: {{js:key}} as a script string, {{key}} as HTML
        internal static string Fill(string html)
        {
            html = System.Text.RegularExpressions.Regex.Replace(html, @"\{\{js:(\w+)\}\}", m => "\"" + string.Concat(L.T(m.Groups[1].Value).Select(c => c == '"' || c == '\\' ? "\\" + c : c < ' ' || c == '<' || c == '>' || c == '&' || c == '\'' ? "\\u" + ((int)c).ToString("x4") : c.ToString())) + "\"");
            return System.Text.RegularExpressions.Regex.Replace(html, @"\{\{(\w+)\}\}", m => WebUtility.HtmlEncode(L.T(m.Groups[1].Value)));
        }
        public bool Running { get { return running; } }
        public string Code { set { secret = Encoding.ASCII.GetBytes(value); } }
        /// loopback: tests only
        public string Start(bool loopback)
        {
            if (running) return null;
            string err = null; for (At = Port; At < Port + Ports; At++) try { listen = new TcpListener(loopback ? IPAddress.Loopback : IPAddress.Any, At); listen.Start(16); err = null; break; } catch (SocketException e) { err = e.Message; } /* another program may hold the first one */
            if (err != null) { At = Port; return err; }
            running = true; th = new Thread(Accept) { IsBackground = true, Name = "Phone" }; th.Start(); return null;
        }
        public void Stop() { running = false; try { if (listen != null) listen.Stop(); } catch (SocketException) { } if (th != null) th.Join(2000); }
        void Accept()
        {
            while (running)
            {
                TcpClient c; try { c = listen.AcceptTcpClient(); } catch (SocketException) { return; } catch (ObjectDisposedException) { return; } catch (InvalidOperationException) { return; }
                if (!slots.Wait(0)) { c.Close(); continue; }
                ThreadPool.QueueUserWorkItem(delegate { try { Serve(c); } catch (IOException) { } catch (SocketException) { } catch (ObjectDisposedException) { } catch (Exception e) { CrashLog.Write(e, "phone"); } finally { c.Close(); slots.Release(); } });
            }
        }
        /// Home networks only: private, link-local and loopback addresses
        internal static bool Local(IPAddress a)
        {
            if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4(); if (IPAddress.IsLoopback(a)) return true; if (a.AddressFamily == AddressFamily.InterNetworkV6) return a.IsIPv6LinkLocal || (a.GetAddressBytes()[0] & 0xFE) == 0xFC;
            byte[] b = a.GetAddressBytes(); return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
        }
        static bool Same(byte[] a, byte[] b) { if (a.Length != b.Length) return false; int d = 0; for (int i = 0; i < a.Length; i++) d |= a[i] ^ b[i]; return d == 0; }
        /// The page for /code, the values for /code/d, nothing else
        internal int Route(string line, out string type, out string body)
        {
            type = "text/plain; charset=utf-8"; body = "Not found"; string[] p = line.Split(' '); if (p.Length != 3 || !p[2].StartsWith("HTTP/1.")) { body = "Bad request"; return 400; }
            if (p[0] != "GET") { body = "Method not allowed"; return 405; }
            string path = p[1]; int q = path.IndexOf('?'); if (q >= 0) path = path.Substring(0, q); string[] part = path.Trim('/').Split('/'); if (part.Length > 2 || !Same(Encoding.ASCII.GetBytes(part[0]), secret)) return 404;
            if (part.Length == 1) { type = "text/html; charset=utf-8"; body = page; return 200; } if (part[1] != "d") return 404;
            type = "application/json; charset=utf-8"; body = Data == null ? "{}" : Data(); return 200;
        }
        void Serve(TcpClient c)
        {
            IPEndPoint from = (IPEndPoint)c.Client.RemoteEndPoint; if (!Local(from.Address)) return; c.ReceiveTimeout = c.SendTimeout = 5000; NetworkStream s = c.GetStream();
            byte[] buf = new byte[8192]; int n = 0; while (n < buf.Length) { int k = s.Read(buf, n, buf.Length - n); if (k <= 0) return; n += k; if (Encoding.ASCII.GetString(buf, 0, n).Contains("\r\n\r\n")) break; }
            string head = Encoding.ASCII.GetString(buf, 0, n); int end = head.IndexOf("\r\n", StringComparison.Ordinal); if (end < 0) return; string type, text; int code = Route(head.Substring(0, end), out type, out text);
            if (code == 200) { Served++; LastPhone = from.Address.ToString(); }
            byte[] body = Encoding.UTF8.GetBytes(text); string reason = code == 200 ? "OK" : code == 404 ? "Not Found" : code == 405 ? "Method Not Allowed" : "Bad Request";
            string h = "HTTP/1.1 " + code + " " + reason + "\r\nContent-Type: " + type + "\r\nContent-Length: " + body.Length + "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nX-Frame-Options: DENY\r\n" +
                "Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; img-src data:\r\nConnection: close\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(h); s.Write(hb, 0, hb.Length); s.Write(body, 0, body.Length);
        }

        public static string NewCode() { byte[] b = new byte[12]; using (RandomNumberGenerator r = RandomNumberGenerator.Create()) r.GetBytes(b); const string a = "abcdefghjkmnpqrstuvwxyz23456789"; return new string(b.Select(x => a[x % a.Length]).ToArray()) + new string(b.Take(4).Select(x => a[(x >> 3) % a.Length]).ToArray()); }
        /// The address of this PC on the home network: the adapter with a gateway, cable before wireless
        public static string Address()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces().Where(i => i.OperationalStatus == OperationalStatus.Up && i.NetworkInterfaceType != NetworkInterfaceType.Loopback && i.NetworkInterfaceType != NetworkInterfaceType.Tunnel && i.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                    .OrderBy(i => i.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? 0 : 1).SelectMany(i => i.GetIPProperties().UnicastAddresses).Select(u => u.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork && Local(a)).Select(a => a.ToString()).FirstOrDefault();
            }
            catch (NetworkInformationException) { return null; }
        }

        // ---- Windows Firewall: one rule for Khub, for the local network only ----
        const string Rule = "Khub phone panel";
        static string Exe { get { return System.Reflection.Assembly.GetExecutingAssembly().Location; } }
        /// True if the rule for this copy of Khub is there; read from the registry, which everyone may read
        public static bool Allowed()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules"))
                    return k != null && k.GetValueNames().Select(v => Convert.ToString(k.GetValue(v))).Any(v => v.Contains("|Name=" + Rule + "|") && v.Contains("|Action=Allow|") && v.Contains("|Active=TRUE|") && v.IndexOf("|App=" + Exe + "|", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            catch (System.Security.SecurityException) { return false; } catch (UnauthorizedAccessException) { return false; }
        }
        /// Asks Windows for administrator rights once. Old rules of Khub, also a "block" from an earlier Windows question, are replaced.
        public static bool Allow(bool on)
        {
            string e = Exe.Replace("\"", ""), del = "advfirewall firewall delete rule name=\"" + Rule + "\"", del2 = "advfirewall firewall delete rule name=all dir=in program=\"" + e + "\"";
            string add = "advfirewall firewall add rule name=\"" + Rule + "\" dir=in action=allow program=\"" + e + "\" protocol=TCP localport=" + Port + "-" + (Port + Ports - 1) + " remoteip=localsubnet profile=any";
            string cmd = "/c netsh " + del + " >nul & netsh " + del2 + " >nul" + (on ? " & netsh " + add : "");
            try { using (Process p = Process.Start(new ProcessStartInfo("cmd.exe", cmd) { Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden })) p.WaitForExit(20000); return Allowed() == on; }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }
    }

    internal partial class MainWindow
    {
        PhoneServer phone; HwSample phoneSample = new HwSample(); DateTime phoneAsked, phoneRead; readonly object phoneGate = new object();
        void InitPhone()
        {
            Txt("FSteps").Text = L.T("ph_steps");
            F<CheckBox>("FOn").Click += delegate { bool on = F<CheckBox>("FOn").IsChecked == true; Settings.Set("ph_on", on ? 1 : 0); Settings.Save(); if (on) PhoneOn(true); else PhoneOff(); };
            Btn("FWall").Click += async delegate { bool want = !PhoneServer.Allowed(); Btn("FWall").IsEnabled = false; await Task.Run(() => PhoneServer.Allow(want)); Btn("FWall").IsEnabled = true; PhoneState(); };
            Btn("FNew").Click += delegate { if (!Ask(L.T("ph_newask"))) return; Settings.Set("ph_code", PhoneServer.NewCode()); Settings.Save(); if (phone != null) phone.Code = Settings.Get("ph_code", ""); PhoneState(); };
            Btn("FCopy").Click += delegate { try { Clipboard.SetDataObject(PhoneUrl(), true); } catch (System.Runtime.InteropServices.COMException) { } };
            if (Settings.Get("ph_code", "").Length < 16) { Settings.Set("ph_code", PhoneServer.NewCode()); Settings.Save(); }
            F<CheckBox>("FOn").IsChecked = Opt("ph_on", false); if (!TestMode && Opt("ph_on", false)) PhoneOn(false); PhoneState();
        }
        string PhoneUrl() { string a = PhoneServer.Address(); return a == null ? "" : "http://" + a + ":" + (phone != null ? phone.At : PhoneServer.Port) + "/" + Settings.Get("ph_code", ""); }
        /// The first time, Windows Firewall is asked for the home network before anything listens
        async void PhoneOn(bool asked)
        {
            if (phone != null) return;
            if (asked && !PhoneServer.Allowed() && Ask(L.T("ph_wallask"))) await Task.Run(() => PhoneServer.Allow(true));
            phone = new PhoneServer(Settings.Get("ph_code", "")) { Data = PhoneJson }; string err = phone.Start(false); if (err != null) { phone = null; F<CheckBox>("FOn").IsChecked = false; Warn(Fmt("ph_fail", err)); }
            PhoneState();
        }
        void PhoneOff() { if (phone != null) phone.Stop(); phone = null; PhoneState(); }
        void PhoneState()
        {
            bool on = phone != null && phone.Running, wall = PhoneServer.Allowed(); string url = PhoneUrl();
            F<QrView>("FQr").Set(on ? url : ""); Txt("FUrl").Text = on ? (url == "" ? L.T("ph_nonet") : url) : L.T("ph_offtext"); Btn("FCopy").IsEnabled = on && url != "";
            Txt("FState").Text = !on ? L.T("ph_off") : phone.LastPhone != null ? L.T("ph_seen") : L.T("ph_wait"); Btn("FWall").Content = L.T(wall ? "ph_wall_off" : "ph_wall_on"); Txt("FWallT").Text = L.T(wall ? "ph_wall_yes" : "ph_wall_no");
        }
        /// Measured only while a phone is looking, at most once a second
        string PhoneJson()
        {
            HwSample s; lock (phoneGate) { phoneAsked = DateTime.UtcNow; if ((DateTime.UtcNow - phoneRead).TotalSeconds >= 0.9) { phoneRead = DateTime.UtcNow; phoneSample = SensorHub.Fast(phoneSample, true); } s = phoneSample; }
            GameWatch w = watchGames; int pid = w == null ? 0 : w.PlayingPid; string game = w == null ? null : w.Playing; FrameView f = pid > 0 && fps.Running ? fps.View(pid) : new FrameView();
            if (f.Fps <= 0 && overlay != null && fps.Running) { uint p; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out p); f = fps.View((int)p); }
            string why = f.Fps > 0 ? Limit.Find(new List<HwSample> { s }, f.Fps, f.Low, GameWatch.Refresh()) : "none";
            CultureInfo c = CultureInfo.InvariantCulture; Func<double, string> v = x => double.IsNaN(x) || x <= 0 ? "null" : x.ToString("0.#", c); Func<string, string> q = x => x == null ? "null" : "\"" + x.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ") + "\"";
            return "{\"game\":" + q(game) + ",\"time\":" + q(DateTime.Now.ToString("HH:mm")) + ",\"admin\":" + (App.Admin ? "true" : "false") + ",\"fps\":" + v(f.Fps) + ",\"low\":" + v(f.Low) + ",\"gpu\":" + v(s.GpuLoad) + ",\"gpuT\":" + v(s.GpuTemp) + ",\"gpuMhz\":" + v(s.GpuMhz) + ",\"gpuW\":" + v(s.GpuWatts) +
                ",\"cpu\":" + v(s.CpuLoad) + ",\"cpuT\":" + v(s.CpuTemp) + ",\"cpuMhz\":" + v(s.CpuMhz) + ",\"cpuW\":" + v(s.CpuWatts) + ",\"vram\":" + v(s.VramLoad) + ",\"ram\":" + v(s.RamLoad) + ",\"why\":" + q(why == "none" ? null : L.T("gl_" + why)) + "}";
        }
        void StopPhone() { if (phone != null) phone.Stop(); phone = null; }
    }
}
