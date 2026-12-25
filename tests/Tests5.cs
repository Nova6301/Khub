using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Windows;

namespace Khub
{
    /// Tests for 5.0: QR codes, the phone panel, stutter causes and the PC card
    internal static partial class Tests
    {
        static void Five()
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("tr-TR"); // the app runs in Turkish: dotted and dotless i must not break anything
            QrTests(); PhoneTests(); CulpritTests();
            bool reset = false; bool got = DriverGuard.Run(() => { Marshal.ReadInt32(new IntPtr(16)); return true; }, () => reset = true); Ok(!got && reset, "graphics driver fault: a bad read is caught, the session is reset, Khub keeps running");
            SensorHub.Hold = true; bool held = Adl.Read("", delegate { }) || Nvml.Read("", delegate { }); SensorHub.Hold = false; Ok(!held, "graphics driver: nothing is read while drivers are installed");
            Ok(Catalog.Restarts(new DriverUpdate { Title = "Intel(R) PEG10 - 460D" }) && Catalog.Restarts(new DriverUpdate { Title = "Intel(R) PCI Express Root Port #4 - 7A3B" }) && !Catalog.Restarts(new DriverUpdate { Title = "Intel(R) SMBus - 7A23" }), "drivers of the graphics card's slot go last");
            Ok(GpuFanControl.Modes.Where(m => m != "auto").All(m => { FanCurve cv = GpuFanControl.Curve(m, 40); return cv.Temp[4] <= 85 && cv.Speed[4] == 100 && cv.At(90) == 100; }) && GpuFanControl.Curve("fixed", 10).Speed[0] == 30 && GpuFanControl.Curve("fixed", 60).At(50) == 60, "fan: every mode reaches full speed by 85 °C, a fixed speed is never below 30%");
            FanCurve fc = new FanCurve { Temp = new int[] { 20, 20, 90, 95, 200 }, Speed = new int[] { 10, 50, 40, 100, 120 } }.Clamp(25, 100, 20, 100); Ok(fc.Temp[0] == 25 && fc.Temp[1] == 26 && fc.Speed[0] == 20 && fc.Speed[2] == 50 && fc.Temp[4] == 100 && fc.Speed[4] == 100 && FanCurve.Mode("quiet").At(60) == 30, "fan: curves kept rising and inside the card's limits");
            int[] nt = new int[32]; nt[0] = 52 * 256; nt[1] = 64 * 256 + 128; nt[9] = 70 * 256; double nh, nm; NvApi.Pick(nt, out nh, out nm); double eh, em; NvApi.Pick(new int[32], out eh, out em);
            Ok(nh == 64.5 && nm == 70 && double.IsNaN(eh) && double.IsNaN(em), "NVIDIA: hot spot and memory temperature from the driver's sensors, empty slots left out");
            double h2, m2; bool any = NvApi.Thermal(out h2, out m2); Note("NVIDIA sensors on this PC: " + (any ? "hot spot " + h2 + ", memory " + m2 : "none (no NVIDIA card)"));
            string page = "<tr id=\"aaaaaaaa-1111-2222-3333-444444444444_R0\"><td>x</td><td><a>Realtek Driver Update (10.79.50.1003)</a></td><td>Windows 11 Client, version 24H2 and later, Servicing Drivers</td><td>Drivers (Networking)</td><td>10/2/2025</td><td>10.79.50.1003</td><td><span>584 KB</span> 598115</td></tr><tr id=\"bbbbbbbb-1111-2222-3333-444444444444_R1\"><td>x</td><td>Realtek Driver Update (10.80.1.1)</td><td>Windows Server 2025 and later, Servicing Drivers</td><td>Drivers</td><td>11/2/2025</td><td>10.80.1.1</td><td>600 KB</td></tr><tr id=\"cccccccc-1111-2222-3333-444444444444_R2\"><td>x</td><td>Realtek Driver Update (10.74.1128.2024)</td><td>Windows 10, version 1809 and later, Servicing Drivers</td><td>Drivers</td><td>11/27/2024</td><td>10.74.1128.2024</td><td>550 KB</td></tr>";
            List<CatalogHit> hits = Catalog.Read(page); CatalogHit best = Catalog.Best(hits, 26100), old = Catalog.Best(hits, 19045);
            Ok(hits.Count == 3 && hits[0].Date == new DateTime(2025, 10, 2) && hits[0].Size == "584 KB" && best.Version == "10.79.50.1003" && old.Version == "10.74.1128.2024", "all devices: catalog read, the newest entry this Windows can take, server-only entries left out: " + hits.Count + " " + string.Join(";", hits.Select(h => h.Version + "/" + h.Date.ToString("yyyy-MM-dd") + "/" + h.Size + "/" + Catalog.Needs(h.Products))) + " best " + (best == null ? "-" : best.Version) + " old " + (old == null ? "-" : old.Version));
            Ok(Catalog.Needs("Windows 10, Vibranium and later, Servicing Drivers") == 19041 && Catalog.Needs("Windows 11 Client S, version 25H2 and later") == 26200 && Catalog.Needs("Windows 10, version 22H2 and later") == 19045 && Catalog.Compare("10.54.1111.2021", "10.79.50.1003") < 0 && Catalog.Compare("2.0", "2.0.0") == 0, "all devices: Windows versions and driver versions compared");
            List<string> qs = Catalog.Queries(@"PCI\VEN_10EC&DEV_8168&SUBSYS_7E021462&REV_15"); Ok(qs.Count == 2 && qs[0] == @"PCI\VEN_10EC&DEV_8168&SUBSYS_7E021462" && qs[1] == @"PCI\VEN_10EC&DEV_8168" && Catalog.Queries(@"USB\VID_1B1C&PID_0A55&REV_0000&MI_00")[0] == @"USB\VID_1B1C&PID_0A55", "all devices: searched by the exact device first, then by its chip");
            List<DriverItem> devs = Catalog.Devices(new List<DriverItem> { new DriverItem { Name = "LAN", Provider = "Realtek", Version = "1", Hw = @"PCI\VEN_10EC&DEV_8168" }, new DriverItem { Name = "Card", Provider = "AMD", Version = "1", Hw = @"PCI\VEN_1002&DEV_73DF" }, new DriverItem { Name = "Inbox", Provider = "Microsoft", Version = "1", Hw = @"PCI\VEN_8086&DEV_1" }, new DriverItem { Name = "Soft", Provider = "X", Version = "1", Hw = @"SWC\X" } }, new List<string[]> { new string[] { "Wifi", @"PCI\VEN_8086&DEV_2" } });
            Ok(devs.Count == 2 && devs.Any(x => x.Name == "LAN") && devs.Any(x => x.Name == "Wifi" && x.Version == ""), "all devices: makers' drivers and devices without one, not Windows' own, software or graphics cards");
            Ok(Portable.IsLaptop(new int[] { 10 }, true) && Portable.IsLaptop(new int[] { 31 }, true) && !Portable.IsLaptop(new int[] { 3 }, true) && !Portable.IsLaptop(new int[] { 10 }, false) && Portable.IsLaptop(new int[] { 2 }, true) && !Portable.IsLaptop(new int[] { 35 }, true), "laptop or desktop: case type and a real battery, a desktop on a UPS stays a desktop");
            Note("this PC is a " + (Portable.Laptop ? "laptop" : "desktop") + (Portable.Battery() == null ? "" : ", battery " + Portable.Battery().HealthText));
            BatteryInfo bi = new BatteryInfo { Design = 56000, Full = 41000, Cycles = 312, Charge = 77, Charging = true }; Ok(Math.Round(bi.Health) == 73 && bi.Level == 0 && bi.Verdict == L.T("bt_ok") && bi.Rows().Count == 5 && new BatteryInfo { Design = 50000, Full = 20000 }.Level == 3 && double.IsNaN(new BatteryInfo().Health), "battery health: full charge against new, with a plain verdict");
            NavItem ni = new NavItem { Page = 25 }; bool before = ni.IsNew; ni.Seen(); NavItem other = new NavItem { Page = 99 }; Ok(before && !ni.IsNew && ni.NewVis == "Collapsed" && !other.IsNew, "menu: the New label shows until the page is opened once");
            Ok(GpuDriver.NvidiaVersion("32.0.15.6214") == "562.14" && GpuDriver.NvidiaVersion("31.0.15.3699") == "536.99" && GpuDriver.Compare("621.47", "562.14") > 0, "graphics driver: NVIDIA version numbers");
            GpuOffer am = new GpuOffer { InstalledDate = new DateTime(2026, 12, 10) }; Ok(GpuDriver.ReadAmd("<a href=\"https://drivers.amd.com/drivers/installer/26.20/whql/amd-software-adrenalin-edition-26.12.1-minimalsetup-261214_web.exe\">", am) && am.Latest == "Adrenalin 26.12.1" && am.LatestDate == new DateTime(2026, 12, 14) && !am.Newer && am.File.EndsWith("_web.exe"), "graphics driver: AMD release read from its page, a driver from a few days earlier counts as current");
            am.InstalledDate = new DateTime(2026, 10, 1); GpuDriver.ReadAmd("https://drivers.amd.com/drivers/installer/26.20/whql/amd-software-adrenalin-edition-26.12.1-minimalsetup-261214_web.exe", am); Ok(am.Newer, "graphics driver: an AMD driver from October is old");
            string xml = "<LookupValue ParentID=\"127\"><Name>NVIDIA GeForce RTX 4070 Ti</Name><Value>1001</Value></LookupValue><LookupValue ParentID=\"127\"><Name>NVIDIA GeForce RTX 4070</Name><Value>1015</Value></LookupValue><LookupValue ParentID=\"129\"><Name>GeForce RTX 4070 Laptop GPU</Name><Value>1006</Value></LookupValue>";
            int[] p1 = GpuDriver.NvidiaProduct(xml, "NVIDIA GeForce RTX 4070"), p2 = GpuDriver.NvidiaProduct(xml, "NVIDIA GeForce RTX 4070 Laptop GPU"); Ok(p1 != null && p1[0] == 127 && p1[1] == 1015 && p2 != null && p2[1] == 1006 && GpuDriver.NvidiaProduct(xml, "NVIDIA Quadro K9999") == null, "graphics driver: NVIDIA card name matched to its product");
            int[] q1 = GpuDriver.NvidiaProduct(xml, "NVIDIA GeForce GTX 1650 with Max-Q Design"), q2 = GpuDriver.NvidiaProduct(xml, "NVIDIA GeForce RTX 9999"); Ok(q1 != null && q1[0] == 129 && q2 != null && q2[0] == 127, "graphics driver: unknown GeForce names use the laptop or desktop package");
            Ok(new string[] { @"PCI\VEN_8086&DEV_46A6", @"PCI\VEN_1002&DEV_1681", @"PCI\VEN_10DE&DEV_28E0" }.OrderBy(GpuDriver.Rank).First().Contains("10DE"), "graphics driver: on a laptop with two graphics, the NVIDIA card is chosen");
            GpuOffer nv = new GpuOffer { Installed = "32.0.15.6214" }; Ok(GpuDriver.ReadNvidia("{ \"Version\" : \"621.47\", \"ReleaseDateTime\" : \"Tue Dec 01, 2026\", \"DownloadURL\" : \"https://us.download.nvidia.com/Windows/621.47/621.47-desktop-win10-win11-64bit-international-dch-whql.exe\" }", nv) && nv.Newer && nv.LatestDate == new DateTime(2026, 12, 1) && !GpuDriver.ReadNvidia("{ \"Version\" : \"1\", \"DownloadURL\" : \"https://evil.example/x.exe\" }", new GpuOffer()), "graphics driver: NVIDIA answer read, only NVIDIA's download server accepted");
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows); Ok(GpuDriver.Signed(win + @"\explorer.exe", "Microsoft") && !GpuDriver.Signed(win + @"\explorer.exe", "NVIDIA Corporation") && !GpuDriver.Signed(typeof(GpuDriver).Assembly.Location, "Microsoft"), "graphics driver: only files signed by the maker are run");
            bool drawn = true; foreach (Size z in new Size[] { new Size(1, 1), new Size(400, 300), new Size(200, 900), new Size(2560, 1440) }) try { DisplayCanvas u = new DisplayCanvas { Mode = DisplayMode.Motion, Hz = 180, ScreenHz = 180, Frame = 300 }; u.Measure(z); u.Arrange(new Rect(z)); System.Windows.Media.Imaging.RenderTargetBitmap rb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)z.Width, (int)z.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); rb.Render(u); } catch (Exception e) { drawn = false; Note(z + ": " + e.Message); }
            Ok(drawn, "UFO test draws at every window size"); DisplayCanvas q = new DisplayCanvas { Hz = 180, Pps = 960 }; Ok(q.PerFrame == 5 && DisplayCanvas.Ufo().PixelWidth == 24, "UFO test: whole pixels per frame, sprite rows all the same width");
            VramFault vf = VramTest.Describe(3u * 16777216u + 100u, 0xD0u << 8, 2u); Ok(vf.Code == "0xD0" && vf.Offset == 3L * (256L << 20) + 1600 && vf.Text.Contains("12, 14, 15"), "vram: fault code from the bad bits: " + vf.Text);
            Ok(AutoStart.TaskXml("PC\\user", @"C:\A & B\Khub.exe").Contains("<Command>C:\\A &amp; B\\Khub.exe</Command>") && AutoStart.TaskXml("u", "x").Contains("<DisallowStartIfOnBatteries>false") && AutoStart.TaskXml("u", "x").Contains("<ExecutionTimeLimit>PT0S") && AutoStart.TaskXml("u", "x").Contains("HighestAvailable"), "start task: runs on battery, never stopped, as administrator");
            D3D.AllowSoftware = true; GpuBench gb = new GpuBench { Light = true }; gb.Run(new System.Drawing.Rectangle(-4000, -4000, 320, 180), 2, false, null); Ok(gb.Error == null && gb.Fps > 0 && !gb.Cancelled, "benchmark: a finished GPU run is not taken as cancelled (" + gb.Fps.ToString("0") + " FPS " + gb.Error + ")"); Note("benchmark frames unlimited by the screen (tearing): " + gb.Tearing);
            CardData c = new CardData(); Ok(c.Level == 0 && c.Tier == -1, "card: no level without scores");
            c.CpuScore = 4700; c.GpuScore = 11200; int high = c.Level; c.CpuScore = 1200; c.GpuScore = 600; int office = c.Level; c.CpuScore = 9000; c.GpuScore = 35000; int top = c.Level;
            Ok(high > 60 && high < 85 && office > 15 && office < 35 && top > 90 && top <= 99, "card: levels " + office + " / " + high + " / " + top);
            System.Windows.Media.Imaging.BitmapSource b = PcCard.Draw(new CardData { Cpu = "8-Core Processor", Gpu = "Graphics Card", Ram = "32 GB", Disk = "SSD", CpuScore = 4700, GpuScore = 11200, Fps = 224 }); Ok(b.PixelWidth == PcCard.W && b.PixelHeight == PcCard.H, "card: picture drawn " + b.PixelWidth + "x" + b.PixelHeight);
        }

        /// Reads a code back the way a scanner does: format bits, mask, zigzag, blocks, Reed-Solomon check, text
        static string QrRead(bool[,] m)
        {
            int n = m.GetLength(0), v = (n - 17) / 4, f = 0; for (int i = 0; i < 15; i++) { bool on = i < 6 ? m[i, 8] : i < 8 ? m[i + 1, 8] : i == 8 ? m[8, 7] : m[8, 14 - i]; if (on) f |= 1 << i; }
            int mask = -1; for (int k = 0; k < 8; k++) if (Qr.Format(k) == f) mask = k; if (mask < 0) return "bad format " + f;
            bool[,] fn = new bool[n, n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { bool finder = (y < 9 && x < 9) || (y < 9 && x >= n - 8) || (y >= n - 8 && x < 9); bool timing = y == 6 || x == 6; bool align = v > 1 && Math.Abs(y - (n - 7)) <= 2 && Math.Abs(x - (n - 7)) <= 2; fn[y, x] = finder || timing || align; }
            List<bool> bits = new List<bool>(); bool up = true;
            for (int right = n - 1; right > 0; right -= 2) { if (right == 6) right--; for (int k = 0; k < n; k++) { int y = up ? n - 1 - k : k; for (int x = right; x > right - 2; x--) if (!fn[y, x]) { bool d = m[y, x]; bool flip = mask == 0 ? (y + x) % 2 == 0 : mask == 1 ? y % 2 == 0 : mask == 2 ? x % 3 == 0 : mask == 3 ? (y + x) % 3 == 0 : mask == 4 ? (y / 2 + x / 3) % 2 == 0 : mask == 5 ? y * x % 2 + y * x % 3 == 0 : mask == 6 ? (y * x % 2 + y * x % 3) % 2 == 0 : ((y + x) % 2 + y * x % 3) % 2 == 0; bits.Add(d ^ flip); } } up = !up; }
            int[][] sizes = { null, new int[] { 16, 10, 1 }, new int[] { 28, 16, 1 }, new int[] { 44, 26, 1 }, new int[] { 64, 18, 2 }, new int[] { 86, 24, 2 }, new int[] { 108, 16, 4 } }; int[] z = sizes[v]; int per = z[0] / z[2], total = z[0] + z[1] * z[2];
            byte[] cw = new byte[total]; for (int i = 0; i < total * 8; i++) if (bits[i]) cw[i / 8] |= (byte)(0x80 >> i % 8);
            byte[] data = new byte[z[0]]; for (int b = 0; b < z[2]; b++) { byte[] d = new byte[per], e = new byte[z[1]]; for (int i = 0; i < per; i++) d[i] = cw[i * z[2] + b]; for (int i = 0; i < z[1]; i++) e[i] = cw[z[0] + i * z[2] + b]; if (!Qr.Correction(d, z[1]).SequenceEqual(e)) return "bad block " + b; d.CopyTo(data, b * per); }
            Func<int, int, int> take = (at, len) => { int r = 0; for (int i = 0; i < len; i++) r = r << 1 | (data[(at + i) / 8] >> (7 - (at + i) % 8) & 1); return r; };
            if (take(0, 4) != 4) return "not bytes"; int count = take(4, 8); return Encoding.UTF8.GetString(Enumerable.Range(0, count).Select(i => (byte)take(12 + i * 8, 8)).ToArray());
        }
        static void QrTests()
        {
            byte[] hello = { 32, 91, 11, 120, 209, 114, 220, 77, 67, 64, 236, 17, 236, 17, 236, 17 }; Ok(Qr.Correction(hello, 10).SequenceEqual(new byte[] { 196, 35, 39, 119, 235, 215, 231, 226, 93, 23 }), "QR: error correction matches the standard's example");
            Ok(Qr.Format(0) == Convert.ToInt32("101010000010010", 2) && Qr.Format(1) == Convert.ToInt32("101000100100101", 2) && Qr.Format(2) == Convert.ToInt32("101111001111100", 2), "QR: format bits match the standard's table");
            bool all = true; string bad = ""; foreach (string s in new string[] { "x", "http://192.168.1.34:8765/abcdefghjkmnpqrs", "http://172.16.200.201:8765/k7mx2qp9abcdefgh", new string('a', 100) }) { bool[,] m = Qr.Make(s); string back = QrRead(m); if (back != s) { all = false; bad += s.Length + ":" + back + " "; } }
            Ok(all, "QR: codes read back with every check " + bad); Ok(Qr.Make("http://192.168.100.200:8765/abcdefghjkmnpqrs").GetLength(0) <= 33, "QR: a phone address fits a small code");
        }
        static int port = PhoneServer.Port;
        static string Get(string path, string method = "GET")
        {
            using (TcpClient c = new TcpClient("127.0.0.1", port)) { c.ReceiveTimeout = 4000; NetworkStream s = c.GetStream(); byte[] q = Encoding.ASCII.GetBytes(method + " " + path + " HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\n"); s.Write(q, 0, q.Length); using (StreamReader r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd(); }
        }
        static void PhoneTests()
        {
            string code = PhoneServer.NewCode(); Ok(code.Length == 16 && code != PhoneServer.NewCode(), "phone: secret codes are long and new each time");
            Ok(PhoneServer.Local(IPAddress.Parse("192.168.1.5")) && PhoneServer.Local(IPAddress.Parse("10.0.0.2")) && PhoneServer.Local(IPAddress.Parse("172.20.1.1")) && PhoneServer.Local(IPAddress.Parse("127.0.0.1")) && !PhoneServer.Local(IPAddress.Parse("8.8.8.8")) && !PhoneServer.Local(IPAddress.Parse("172.32.0.1")) && !PhoneServer.Local(IPAddress.Parse("100.64.0.1")), "phone: only home network addresses are served");
            PhoneServer p = new PhoneServer(code) { Data = () => "{\"fps\":144}" }; TcpListener taken = new TcpListener(IPAddress.Loopback, PhoneServer.Port); bool held = false; try { taken.Start(); held = true; } catch (SocketException) { } /* the first port in use by someone else */
            string err = p.Start(true); port = p.At; if (held) taken.Stop(); Ok(err == null && (!held || p.At > PhoneServer.Port), "phone: listens, on port " + p.At + (held ? " because the first one is taken" : "") + " " + err); if (err != null) return;
            try
            {
                string page = Get("/" + code), data = Get("/" + code + "/d"), wrong = Get("/" + code.Substring(1) + "x"), none = Get("/"), post = Get("/" + code + "/d", "POST"), other = Get("/" + code + "/../x");
                Ok(page.StartsWith("HTTP/1.1 200") && page.Contains("<title>Khub</title>") && !page.Contains("{{") && page.Contains("Content-Security-Policy"), "phone: the page opens with the code");
                L.Lang = 0; string js = PhoneServer.Fill("var a={{js:ph_admin}};<b>{{ph_sub}}</b>"); Ok(js.Contains("Khub\\u0027\u0131") && !js.Contains("'") && js.StartsWith("var a=\"FPS"), "phone: texts with apostrophes are safe in the page: " + js.Substring(0, 40));
                Ok(data.StartsWith("HTTP/1.1 200") && data.EndsWith("{\"fps\":144}") && data.Contains("application/json"), "phone: values as JSON");
                Ok(wrong.StartsWith("HTTP/1.1 404") && none.StartsWith("HTTP/1.1 404") && other.StartsWith("HTTP/1.1 404") && !wrong.Contains("144"), "phone: nothing without the right code");
                Ok(post.StartsWith("HTTP/1.1 405"), "phone: only reading is allowed");
                MainWindow.TestMode = true; HwSample s = new HwSample { CpuLoad = 40, GpuLoad = 97, GpuTemp = 64 }; Ok(Limit.Find(new List<HwSample> { s }, 120, 100, 144) == "gpu", "phone: limit from one reading");
            }
            finally { p.Stop(); }
            bool closed; try { Get("/" + code); closed = false; } catch (SocketException) { closed = true; } catch (IOException) { closed = true; } Ok(closed, "phone: stops listening when turned off");
        }
        static void CulpritTests()
        {
            List<ProcUse.Item> now = ProcUse.Read(); Ok(now.Count > 20 && now.Any(x => x.Name.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) || x.Name.Equals("svchost.exe", StringComparison.OrdinalIgnoreCase)) && now.Sum(x => x.Cpu) > 0, "stutter causes: all programs read in one call (" + now.Count + ")");
            Dictionary<int, long[]> d = ProcUse.Drives(); Note("drives with timings: " + d.Count); System.Threading.Thread.Sleep(200); double busy = ProcUse.Busy(d, ProcUse.Drives()); Ok(busy >= 0 && busy <= 100, "stutter causes: disk busy " + busy.ToString("0") + "%");
            // Made-up game: a program spikes the CPU at one stutter; another program is always busy and must not be blamed
            FrameLog l = new FrameLog(); Suspects s = new Suspects(1000, l); int threads = Environment.ProcessorCount; double big = Math.Max(1, threads * 0.12) * 3;
            Func<double, double, Dictionary<string, double[]>, Suspects.Step> step = (from, to, use) => { Suspects.Step x = new Suspects.Step { From = from, To = to, Disk = 20 }; foreach (KeyValuePair<string, double[]> u in use) x.Use[u.Key] = u.Value; return x; };
            for (int i = 0; i < 200; i++) s.Add(step(i * 0.4, i * 0.4 + 0.4, new Dictionary<string, double[]> { { "busy.exe", new double[] { big, 0 } }, { "idle.exe", new double[] { 0.1, 0 } } }));
            s.Add(step(80, 80.4, new Dictionary<string, double[]> { { "busy.exe", new double[] { big, 0 } }, { "TiWorker.exe", new double[] { big, 0 } } }));
            Hitch h = s.Judge(80.3, 0.12, DateTime.Now); Ok(h.Name == "TiWorker.exe" && h.Kind == "cpu" && h.Ms == 120, "stutter causes: the program that suddenly got busy is found");
            s.Add(step(80.4, 80.8, new Dictionary<string, double[]> { { "busy.exe", new double[] { big, 0 } } })); Hitch h2 = s.Judge(80.7, 0.05, DateTime.Now); Ok(h2.Kind == "self", "stutter causes: a program that is always busy is not blamed");
            s.Add(step(81, 81.4, new Dictionary<string, double[]> { { "busy.exe", new double[] { big, 0 } }, { "MsMpEng.exe", new double[] { 0.2, 80 } } })); s.Recent().Last().Disk = 95; Hitch h3 = s.Judge(81.3, 0.2, DateTime.Now); Ok(h3.Name == "MsMpEng.exe" && h3.Kind == "disk", "stutter causes: disk use with a busy drive");
            GameRun r = new GameRun { When = DateTime.Now, Name = "G", Exe = "g.exe" }; s.Finish(r); Ok(r.Causes.Count >= 2 && r.Causes[0].Name == "Windows Update" && r.Causes.Any(x => x.Name == "Windows Defender") && r.Hitches.Count == 3, "stutter causes: summed up with friendly names: " + string.Join(", ", r.Causes.Select(x => x.Share + " " + x.Text)));
            GameRun back = GameRun.Parse(r.Line()); Ok(back.Causes.Count == r.Causes.Count && back.Causes[0].Text == r.Causes[0].Text && back.Hitches.Count == 3 && back.Hitches[0].Ms == r.Hitches[0].Ms && back.CauseVis == "Visible", "stutter causes: saved with the report");
            Ok(GameRun.Parse(string.Join("\t", "2026-05-01T20:00:00", "100", "Old", "o.exe", "60", "50", "40", "3", "70", "60", "0", "0", "20", "90", "gpu:80")).Causes.Count == 0, "stutter causes: reports of 4.0 still open");
            FrameLog f = new FrameLog(); double t = 10; for (int i = 0; i < 3000; i++) { t += i % 500 == 250 ? 0.1 : 1 / 100.0; f.Add(t); } List<double[]> hs = f.Hitches(double.MaxValue); Ok(hs.Count == f.Stutters && hs.Count == 6 && Math.Abs(hs[0][1] - 0.1) < 1e-6 && f.Hitches(double.MaxValue).Count == 0, "stutter causes: every stutter is handed over once");
        }
    }
}
