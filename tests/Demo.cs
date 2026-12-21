using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Khub
{
    /// Screenshots for the README: English UI with made-up sample data, nothing is read from the PC.
    internal static partial class Tests
    {
        static void DemoShots(string dir)
        {
            bool tr = Environment.GetEnvironmentVariable("KHUB_LANG") == "tr"; L.Lang = tr ? 0 : 1; Settings.Set("theme", Environment.GetEnvironmentVariable("KHUB_THEME") ?? Theme.Default); new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo(tr ? "tr-TR" : "en-US");
            Directory.CreateDirectory(dir); MainWindow.TestMode = MainWindow.Demo = true; MainWindow mw = Open("11"); mw.Sample();
            foreach (KeyValuePair<string, int> p in new Dictionary<string, int> { { "overview", 11 }, { "cleanup", 0 }, { "speed-up", 10 }, { "space-usage", 7 }, { "apps", 2 }, { "system-info", 3 }, { "disk-health", 4 }, { "sensors", 12 }, { "stress-tests", 13 }, { "display-tests", 14 }, { "input-tests", 15 }, { "sound", 8 }, { "macro", 5 }, { "auto-clicker", 6 }, { "settings", 16 }, { "game-overlay", 17 }, { "benchmark", 18 }, { "internet-test", 20 }, { "problem-finder", 21 }, { "game-reports", 22 }, { "temperature-history", 23 }, { "3d-case", 24 }, { "phone-panel", 25 }, { "pc-card", 26 }, { "drivers", 9 }, { "fan-control", 27 } })
            { mw.Go(p.Value); Pump(450); Shot(mw.Window, Path.Combine(dir, p.Key + ".png")); }
            DisplayCanvas ufo = new DisplayCanvas { Mode = DisplayMode.Motion, Frame = 474, Hz = 165, ScreenHz = 165, Width = 1600, Height = 900 }; ufo.Measure(new Size(1600, 900)); ufo.Arrange(new Rect(0, 0, 1600, 900)); System.Windows.Media.Imaging.RenderTargetBitmap rb = new System.Windows.Media.Imaging.RenderTargetBitmap(1600, 900, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); rb.Render(ufo); System.Windows.Media.Imaging.PngBitmapEncoder pe = new System.Windows.Media.Imaging.PngBitmapEncoder(); pe.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rb)); using (FileStream fo = File.Create(Path.Combine(dir, "motion-test.png"))) pe.Save(fo);
            OverlayPanel op = new OverlayPanel(); op.Update(new OverlayStyle { Back = 100, On = new HashSet<string>(OverlayStyle.Values.Concat(OverlayStyle.Graphs)) }, OverlayData.Sample()); op.Measure(new Size(2000, 2000)); op.Arrange(new Rect(op.DesiredSize)); rb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)op.DesiredSize.Width * 2, (int)op.DesiredSize.Height * 2, 192, 192, System.Windows.Media.PixelFormats.Pbgra32); rb.Render(op); pe = new System.Windows.Media.Imaging.PngBitmapEncoder(); pe.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rb)); using (FileStream fo = File.Create(Path.Combine(dir, "overlay-panel.png"))) pe.Save(fo);
            System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            t.Tick += delegate { t.Stop(); Window d = mw.Window.OwnedWindows[0]; Shot(d, Path.Combine(dir, "dialog.png")); d.Close(); }; t.Start();
            Ok(!Dialog.Show(mw.Window, Fmt("clean_ask", "4.8 GB"), true), "dialog: closing it means no"); mw.Window.Close();
        }
        static string Fmt(string k, params object[] a) { return string.Format(L.T(k), a); }
    }

    internal partial class MainWindow
    {
        const long GB = 1L << 30, MB = 1L << 20;
        static Row R(string k, string v) { return new Row { Key = L.T(k), Value = v }; }
        static DriveCard Card(string l, string label, long used, long total, string extra)
        { return new DriveCard { Letter = l, Title = Fmt("drive_t", l) + "  " + label, Used = used * GB, Percent = 100.0 * used / total, Sub = Fmt("drive_free", Util.Size((total - used) * GB), Util.Size(total * GB)), Extra = extra }; }
        static AppItem App_(string n, string pub, string loc, double gb, bool store) { return new AppItem { Name = n, Publisher = pub, Location = loc, Size = (long)(gb * GB), Package = store ? "x" : null, Share = gb / 84 * 100 }; }
        static ProcItem Proc(string n, string why, double cpu, double ram, double gpu, bool on) { return new ProcItem { Name = n, Path = @"C:\Program Files\" + n, Why = L.T(why), Cpu = cpu, Ram = (long)(ram * MB), Gpu = gpu, Suggested = on, On = on, Icon = Icons.ForFile("x.com", false) }; }
        static Node N(string n, double gb, int files, params Node[] kids) { Node x = new Node { Name = n, Size = (long)(gb * GB), Files = files, IsDir = !n.Contains("."), Kids = kids.ToList() }; foreach (Node k in kids) k.Parent = x; return x; }

        /// The Drivers and Fan pages with made-up devices
        void SampleDrivers()
        {
            Func<string, string, string, string, string, DateTime, DateTime, DriverUpdate> u = (n, c, m, a, b, d1, d2) => new DriverUpdate { Id = "x", Title = n, Class = c, Maker = m, OldVer = a, NewVer = b, OldDate = d1, NewDate = d2, On = true };
            updates = new List<DriverUpdate> { u("Realtek PCIe GbE Family Controller", "NET", "Realtek", "10.54", "10.74", new DateTime(2021, 11, 11), new DateTime(2024, 11, 27)), u("Intel(R) Management Engine Interface", "SYSTEM", "Intel", "2406.5", "2603.9", new DateTime(2024, 8, 2), new DateTime(2026, 1, 12)), u("Realtek High Definition Audio", "MEDIA", "Realtek", "6.0.9", "6.0.10", new DateTime(2023, 3, 14), new DateTime(2025, 9, 30)), u("Intel(R) Wireless Bluetooth(R)", "BLUETOOTH", "Intel", "22.1", "23.4", new DateTime(2023, 6, 5), new DateTime(2026, 2, 18)), u("Intel(R) SMBus", "SYSTEM", "Intel", "10.1.46.3", "10.1.46.5", DateTime.MinValue, DateTime.MinValue) };
            F<ItemsControl>("GUpd").ItemsSource = updates; Show_("GUpdCard", true); Txt("GUpdT").Text = Fmt("drv_old_t", updates.Count); Txt("GOkT").Text = Fmt("drv_ok_t", 31); DriverHead(updates.Count); Txt("GInfo").Text = Fmt("cat_done", 36) + " " + Fmt("drv_found", updates.Count); Btn("GInstall").IsEnabled = true;
            ShowGpuOffer(new GpuOffer { Vendor = "amd", Gpu = "Graphics Card 12 GB", Installed = "32.0.21045", InstalledDate = new DateTime(2026, 12, 10), Latest = "Adrenalin 26.12.1", LatestDate = new DateTime(2026, 12, 14), Url = "https://x/y.exe" });
            Settings.Set("fan_mode", "balanced"); F<System.Windows.Controls.RadioButton>("FnM_balanced").IsChecked = true; fanKind = "amd"; fanReady = true; FanShow(); FanGraph g = F<FanGraph>("FnGraph"); g.Temp = 64; g.InvalidateVisual(); Txt("FnTemp").Text = "64 °C"; Txt("FnSpeed").Text = "1380 RPM";
        }
        public void Sample()
        {
            SampleDrivers();
            homeCpu = "8-Core Processor"; homeGpu = "Graphics Card 12 GB"; for (int i = 0; i < 59; i++) { F<Spark>("HCpuS0").Push(0.22 + 0.1 * Math.Sin(i / 4.0) + 0.06 * Math.Sin(i * 1.7)); F<Spark>("HRamS0").Push(0.45 + 0.02 * Math.Sin(i / 9.0)); F<Spark>("HGpuS0").Push(0.3 + 0.14 * Math.Sin(i / 6.0)); }
            Meters(18, 46, "14.7 GB / 32.0 GB", 31);
            List<DiskItem> disks = new List<DiskItem> {
                new DiskItem { Name = "Sample NVMe 1TB", Sub = "NVMe SSD · 1.0 TB · C:", Health = L.Pct(97) + " · " + L.T("h_ok"), Color = "#35B89F", Note = L.T("smart_note"), Rows = new List<Row> { R("r_why", Fmt("why_wear", 3)), R("r_temp", "41 °C"), R("r_hours", "3,280 hours (136 days)"), R("r_written", "12.4 TB"), R("r_media", "0"), R("r_spare", L.Pct(100)) } },
                new DiskItem { Name = "Sample HDD 2TB", Sub = "HDD · SATA · 1.8 TB · D:", Health = L.Pct(74) + " · " + L.T("h_warn"), Color = "#E0A84A", Note = L.T("smart_note"), Rows = new List<Row> { R("r_why", Fmt("why_realloc", 24)), R("r_temp", "36 °C"), R("r_hours", "18,940 hours (789 days)"), R("r_realloc", "24"), R("r_pending", "0") } } };
            F<ItemsControl>("HDisks").ItemsSource = disks; F<ItemsControl>("DDisks").ItemsSource = disks; Txt("DInfo").Visibility = Visibility.Collapsed;
            F<ListBox>("HDrives").ItemsSource = new List<DriveCard> { Card("C:", "System", 870, 931, null), Card("D:", "Games", 1480, 1863, null) };
            ShowTodo(Todo(8, 0, new DriveCard[] { Card("C:", "System", 870, 931, null) }, (long)(4.8 * GB), 3));

            string[] ids = { "temp", "bin", "chrome", "edge", "discord", "wer", "shader", "thumb", "update" }; double[] mb = { 1840, 620, 1310, 480, 270, 96, 540, 38, 910 }; string tmp = @"C:\Users\User\AppData\Local\Temp";
            cats = ids.Select((id, i) => { Category c = new Category { Id = id, Bin = id == "bin", BinSize = 620 * MB, BinCount = 42 }; c.Files.Add(new FileItem(tmp + @"\setup_cache.tmp", (long)(mb[i] * MB), DateTime.UtcNow, true)); for (int k = 1; k < 30 + i * 47; k++) c.Files.Add(new FileItem("x", 0, DateTime.UtcNow, true)); c.On = id != "bin" && id != "shader" && id != "thumb"; return c; }).ToList();
            string[] f = { "installer_4821.tmp", "video_render.tmp", "archive_part1.tmp", "download.partial", "app_update.msi", "old_logs.zip", "preview.cache", "setup.log" }; long[] fs = { 640, 412, 288, 190, 124, 88, 61, 37 };
            cats[0].Files = f.Select((n, i) => new FileItem(tmp + "\\" + n, fs[i] * MB, DateTime.UtcNow, true)).ToList();
            F<ListBox>("CList").ItemsSource = cats; F<ListBox>("CList").SelectedIndex = 0; Btn("CScan").Content = L.T("rescan"); UpdateClean(); Txt("CWhere").Text = tmp; Txt("CWhere").Visibility = Visibility.Visible;

            foreach (ProcItem p in new ProcItem[] { Proc("Web Browser", "sp_open", 3.1, 1480, 4.2, false), Proc("Game Launcher", "sp_launcher", 0.6, 512, 0.3, true), Proc("Chat", "sp_open", 1.2, 430, 1.1, false), Proc("Photo Editor", "sp_open", 5.4, 396, 12.5, false), Proc("Launcher Helper", "sp_launcher", 0.2, 214, 0, true), Proc("Music Player", "sp_back", 0.9, 188, 0, false), Proc("Update Service", "sp_updater", 0.1, 74, 0, true), Proc("Cloud Sync", "sp_back", 0.4, 66, 0, false) }) procs.Add(p);
            SpeedButtons();

            F<ListBox>("XDrives").ItemsSource = new List<DriveCard> { Card("C:", "System", 612, 931, null), Card("D:", "Games", 1480, 1863, null) };
            Node root = N("C:", 612, 842310, N("Games", 236, 48211), N("Users", 188, 301442), N("Program Files", 74, 92110), N("Windows", 38, 214380), N("Videos", 31, 412), N("ProgramData", 19, 40212), N("pagefile.sys", 16, 1), N("Program Files (x86)", 10, 21098)); ShowNode(root, null);

            appCards = new List<DriveCard> { new DriveCard { Title = L.T("all_drives"), Sub = L.T("all_drives_sub"), Extra = Fmt("card_apps", 64, "412 GB") }, Card("C:", "System", 612, 931, Fmt("card_apps", 51, "168 GB")), Card("D:", "Games", 1480, 1863, Fmt("card_apps", 13, "244 GB")) };
            F<ListBox>("ADrives").ItemsSource = appCards; F<ListBox>("ADrives").SelectedIndex = 0;
            F<ListView>("AList").ItemsSource = new List<AppItem> { App_("Sky Racer", "", @"D:\Games\Sky Racer", 84, false), App_("Castle Builder", "", @"D:\Games\Castle Builder", 52.3, false), App_("Photo Studio", "", @"C:\Program Files\Photo Studio", 8.6, false), App_("Video Editor", "", @"C:\Program Files\Video Editor", 5.1, false), App_("Web Browser", "", @"C:\Program Files\Web Browser", 1.2, false), App_("Music Player", "", @"C:\Users\User\AppData\Local\Music Player", 0.7, false), App_("Notes", "", @"C:\Program Files\WindowsApps\Notes", 0.2, true) };
            Txt("AInfo").Text = Fmt("apps_done", 64, "412 GB");

            F<ProgressBar>("SCpu").Value = 18; Txt("SCpuT").Text = L.Pct(18); F<ProgressBar>("SRam").Value = 46; Txt("SRamT").Text = "14.7 GB / 32.0 GB"; Txt("SUp").Text = Fmt("uptime_f", 0, 5, 12);
            string[] g = { "\uE950", "\uE7F4", "\uE9D9", "\uE964", "\uEDA2", "\uE770" }, tt = { "cpu", "s_gpu", "ram", "s_board", "s_disk", "s_os" }, mm = { "8-Core Processor", "Graphics Card 12 GB", "32.0 GB DDR5", "B650 Mainboard", "NVMe SSD 1.0 TB + HDD 1.8 TB", "Windows 11 Pro" }, ss = { "8 cores, 16 threads", "12.0 GB · Driver 32.0.1", "2 modules, 6000 MT/s", "BIOS 1.20\nUEFI", "Healthy, Warning", "25H2 · 26200 · 64-bit\nUEFI · GPT · Secure Boot on" };
            F<ItemsControl>("STiles").ItemsSource = g.Select((x, i) => new Tile { Glyph = x, Title = L.T(tt[i]), Main = mm[i], Sub = ss[i] }).ToList();
            Section os = new Section { Title = L.T("s_os"), Open = true }; os.All.AddRange(new Row[] { R("r_os", "Microsoft Windows 11 Pro 25H2"), R("r_build", "26200 · 64-bit"), R("r_bootmode", "UEFI · GPT · Secure Boot on"), R("r_installed", "14.02.2026"), R("r_pcname", "DESKTOP-SAMPLE") }); Section cpu = new Section { Title = L.T("cpu") }; cpu.All.Add(R("r_model", "8-Core Processor"));
            F<ItemsControl>("SList").ItemsSource = new List<Section> { os, cpu }; Txt("SMore").Visibility = Visibility.Collapsed; Btn("SCopy").IsEnabled = true;
            F<ItemsControl>("DVols").ItemsSource = new List<Volume>();

            outs = new string[] { "Wireless Headset", "Desk Speakers", "Monitor (HDMI)" }.Select((n, i) => new OutRow(new AudioDevice { Id = "demo" + i, Name = n }, i < 2, i == 1 ? 80 : 0)).ToList(); foreach (OutRow o in outs) o.Sample(o.Name.StartsWith("W") ? 72 : 55);
            F<ItemsControl>("VOuts").ItemsSource = outs; AudioDevice via = outs[2].Device; Cmb("VVia").ItemsSource = new AudioDevice[] { via }; Cmb("VVia").SelectedItem = via; SoundState();

            string c0 = "8-Core Processor", g0 = "Graphics Card 12 GB"; Action<string, string, string, double, double> sn = (gr, nm, un, v, sp) => { Sensor s = new Sensor { Group = gr, Name = nm, Unit = un, IsThread = nm.StartsWith(L.T("sn_thread")), Note = SensorHub.Note(gr, nm), Id = SensorHub.IdOf(gr, nm) }; Random rn = new Random(nm.Length * 7 + gr.Length); for (int i = 0; i < 90; i++) s.Add(Math.Max(0, v + sp * Math.Sin(i / 9.0) + sp * 0.4 * (rn.NextDouble() - 0.5))); sensors.Add(s); };
            SensorHub.Kind(c0, "c"); SensorHub.Kind(g0, "g"); SensorHub.Kind(L.T("ram"), "m"); sn(c0, L.T("sn_load"), "%", 46, 22); sn(c0, L.T("r_temp"), "°C", 66, 4); sn(g0, L.T("sn_load"), "%", 71, 24); sn(g0, L.T("r_temp"), "°C", 61, 6); sn(g0, L.T("sn_hot"), "°C", 74, 8); sn(g0, L.T("sn_memtemp"), "°C", 72, 4); sn(g0, L.T("sn_vrampct"), "%", 70, 3);
            for (int i = 0; i < 16; i++) { string th = L.T("sn_thread") + " " + i; sn(c0, th, "%", 30 + i * 37 % 60, 8); sn(c0, th + " " + L.T("sn_clock").ToLower(), "MHz", 4300 + i * 53 % 400, 60); sn(c0, th + " °C", "°C", 58 + i * 7 % 12, 2); }
            sn(c0, L.T("sn_clock"), "MHz", 4650, 260); sn(c0, L.T("sn_pkg"), "W", 72, 24); sn(c0, L.T("sn_limit"), "%", 100, 0); sn(L.T("ram"), L.T("sn_load"), "%", 46, 3); sn(L.T("ram"), L.T("sn_used"), "B", 14.7 * GB, GB / 2);
            sn(g0, L.T("sn_clock"), "MHz", 2480, 120); sn(g0, L.T("sn_power"), "W", 164, 40); sn(g0, L.T("sn_fan"), "RPM", 1240, 160); ShowThreads(); SensorHub.CpuLoad = 98; SensorHub.CpuMhz = 4700; SensorHub.CpuWatts = 121; SensorHub.CpuTempC = 78; SensorHub.CpuCoreC = 82; SensorHub.RamLoad = 46; SensorHub.GpuLoad = 99; SensorHub.GpuMhz = 2510; SensorHub.GpuTemp = 67; SensorHub.GpuHot = 82; SensorHub.GpuMemTemp = 74; SensorHub.GpuWatts = 212; SensorHub.VramUsed = 8.4 * GB; SensorHub.VramTotal = 12.0 * GB; ShowLive(); for (int i = 0; i < 60; i++) for (int k = 0; k < live.Count; k++) live[k].Push((k % 2 == 1 || k == 6 ? 66 : 80) + 9 * Math.Sin(i / (5.0 + k)) + 2 * Math.Sin(i * 1.3 + k));
            string[] inf = { "00:04:12 · 16 threads · 2,140 blocks/s", "00:04:12 · Graphics Card 12 GB · 128 batches/s", "00:04:12 · Testing 11.2 GB · 24.6 GB/s · 5 passes done", "", "00:00:31 · Completed\nSequential read 6,820 MB/s, write 5,410 MB/s · 4K random read 18,200 IOPS (queue 16: 412,000 IOPS), write 96,400 IOPS", "" };
            for (int i = 0; i < stress.Count; i++) { stress[i].Sample = inf[i]; stress[i].SampleState = inf[i] == "" ? "" : L.T(i == 4 ? "st_okend" : "st_ok"); if (stress[i].Id == "ram") stress[i].SampleProgress = 62; if (stress[i].Id == "disk") stress[i].Options = new List<string> { "C:\\" }; if (stress[i].Id == "scan") stress[i].Options = new List<string> { "0  Sample HDD 2TB" }; stress[i].Refresh(); }
            F<ItemsControl>("TCards").Items.Refresh(); Cmb("YScreen").ItemsSource = new string[] { Fmt("dt_screen", 1, "2560 × 1440", 165) }; Cmb("YScreen").SelectedIndex = 0; foreach (int k in new int[] { 1, 2, 3, 4, 5, 0x10, 0x11, 0x12, 0x13, 0x1E, 0x1F, 0x20, 0x21, 0x2A, 0x1D, 0x39 }) keys.Seen.Add(k); keys.Down.Add(0x11); keys.Down.Add(0x1E); keys.Down.Add(0x2A); keys.MaxDown = 6; keys.Bounces = 1; foreach (string q in "K H U B Q Q W A S D".Split(' ')) { bool two = q == "Q" && keys.Log.Count == 5; keys.Log.Add(new KeyPress { Name = q, Gap = two ? 14 : -1, Hold = 70, Twice = two }); } keys.Faulty["Q"] = 1; keys.Last = "W  (VK 87, SC 11)"; PaintKeys();
            Txt("IMouseT").Text = "Left button: 24   Right button: 3   Middle button: 1   Side button 1: 2   Side button 2: 1\n" + Fmt("it_minfo", 12, 7, 9, 994, 1000) + "\n" + Fmt("it_mshort", 96); F<ProgressBar>("IMicBar").Value = 58;

            Finding f1 = Doctor.RamSpeed(new List<Bios.Module> { new Bios.Module { Rated = 4800, Speed = 4800, Part = "KF560C36-16" }, new Bios.Module { Rated = 4800, Speed = 4800, Part = "KF560C36-16" } }), f2 = Doctor.Hz("Screen 2", 60, 144), f3 = Doctor.Space("D:", 42 * GB, 931 * GB); Func<string, string, Finding> fine = (k, v) => new Finding { Title = L.T("dr_" + k), Text = v };
            ShowDoctor(new List<Finding> { f3, f1, f2, fine("ram", "2 modules installed"), fine("disk", L.T("dr_disk_ok")), fine("mem", "46% full"), fine("power", L.T("dr_power_ok")), fine("dev", L.T("dr_dev_ok")), fine("gheat", "54 °C"), fine("cheat", "49 °C"), fine("up", L.T("dr_up_ok")) }, new List<CrashItem> { Crashes.Blue(new DateTime(2026, 12, 11, 22, 41, 0), 0x116), Crashes.Other(new DateTime(2026, 12, 2, 18, 5, 0), "power", "") });
            Func<int, string, string, double, double, double, int, double, double, string, int, GameRun> game = (day, n, x, avg, low, low01, st, gt, ct, lim, sec) => { GameRun q = new GameRun { When = new DateTime(2026, 12, day, 21, 10, 0), Name = n, Exe = x, Avg = avg, Low = low, Low01 = low01, Stutters = st, GpuTemp = gt, Hot = gt + 14, CpuTemp = ct, Seconds = sec }; q.Limits[lim] = 84; q.Limits["none"] = 16; return q; };
            ShowGames(GameRun.Link(new GameRun[] { game(18, "Sky Racer", "sky.exe", 142, 104, 71, 9, 67, 71, "gpu", 5240), game(17, "Castle Builder", "castle.exe", 88, 51, 30, 46, 58, 78, "cpu", 8100), game(15, "Sky Racer", "sky.exe", 128, 92, 60, 21, 69, 72, "gpu", 3300) }));
            GameRun sky = ((List<GameRun>)F<ItemsControl>("UList").ItemsSource)[0]; sky.Causes = new List<Suspect> { new Suspect { Kind = "disk", Name = "Windows Update", Count = 6, All = 9 }, new Suspect { Kind = "cpu", Name = "Cloud Sync", Count = 2, All = 9 }, new Suspect { Kind = "self", Count = 1, All = 9 } };
            sky.Hitches = new List<Hitch> { new Hitch { When = new DateTime(2026, 12, 18, 21, 43, 12), Ms = 184, Kind = "disk", Name = "Windows Update" }, new Hitch { When = new DateTime(2026, 12, 18, 22, 5, 40), Ms = 96, Kind = "cpu", Name = "Cloud Sync" } }; ShowGames(((List<GameRun>)F<ItemsControl>("UList").ItemsSource).ToList());
            LoadCase(); CaseValues(new HwSample { CpuTemp = 64, CpuLoad = 38, CpuMhz = 4850, CpuWatts = 78, GpuTemp = 71, GpuHot = 84, VramTemp = 76, GpuLoad = 97, GpuMhz = 2496, GpuWatts = 214, GpuFan = 1380, RamLoad = 54, RamUsed = 17.3 * GB }, disks); casePick = "gpu"; CaseInfo();
            F<CheckBox>("FOn").IsChecked = true; F<QrView>("FQr").Set("http://192.168.1.20:8765/k7mx2qp9wd4hc3ta"); Txt("FUrl").Text = "http://192.168.1.20:8765/k7mx2qp9wd4hc3ta"; Txt("FState").Text = L.T("ph_seen"); Btn("FWall").Content = L.T("ph_wall_off"); Txt("FWallT").Text = L.T("ph_wall_yes");
            ShowCard(new CardData { Cpu = "8-Core Processor", Gpu = "Graphics Card 12 GB", Ram = "32.0 GB DDR5", Disk = "NVMe SSD 1.0 TB + HDD 1.8 TB", CpuScore = 4708, GpuScore = 11200, Fps = 224, When = new DateTime(2026, 12, 18) });
            DateTime hn = new DateTime(2026, 12, 18, 21, 0, 0, DateTimeKind.Utc); Random hr = new Random(3); ShowHeat(Enumerable.Range(0, 144 * 20).Where(i => i % 144 < 54 || i % 144 > 92).Select(i => { double play = i % 144 > 100 ? 1 : 0.25 + 0.15 * Math.Sin(i / 9.0); return new TempPoint { At = hn.AddMinutes(-10 * i), Cpu = 40 + 28 * play + 3 * hr.NextDouble(), CpuMax = 46 + 32 * play, Gpu = 38 + 30 * play + 2 * hr.NextDouble(), GpuMax = 42 + 33 * play, CpuLoad = 80 * play, GpuLoad = 95 * play }; }).Reverse().ToList(), hn);
            BenchResult b1 = new BenchResult { When = new DateTime(2026, 12, 18, 20, 14, 0), Single = 212, Multi = 1930, Fps = 224, Low = 181, Gpu = "Graphics Card 12 GB" }, b2 = new BenchResult { When = new DateTime(2026, 11, 30, 18, 2, 0), Single = 208, Multi = 1874, Fps = 209, Low = 160, Gpu = "Graphics Card 12 GB" }, b3 = new BenchResult { When = new DateTime(2026, 10, 12, 21, 40, 0), Single = 207, Multi = 1880, Fps = 198, Low = 149, Gpu = "Graphics Card 12 GB" };
            F<ListView>("BList").ItemsSource = new List<BenchResult> { b1, b2, b3 }; ShowScores(b1, b2, b1, b2);
            Txt("WDown").Text = "486"; Txt("WUp").Text = "92.4"; Txt("WPing").Text = "11 ms"; Txt("WPingS").Text = Fmt("nt_pings", "0.8 ms", "0%"); Txt("WInfo").Text = Fmt("nt_done", "612 MB"); F<ItemsControl>("WPings").ItemsSource = new List<PingRow> { new PingRow { Name = L.T("nt_router"), Address = "192.168.1.1", Avg = "1 ms", Jitter = "0.2 ms", Loss = "0%", Color = "#35B89F" }, new PingRow { Name = "Cloudflare", Address = "1.1.1.1", Avg = "11 ms", Jitter = "0.8 ms", Loss = "0%", Color = "#35B89F" }, new PingRow { Name = "Google", Address = "8.8.8.8", Avg = "14 ms", Jitter = "1.1 ms", Loss = "0%", Color = "#35B89F" }, new PingRow { Name = L.T("nt_loaded"), Address = "1.1.1.1", Avg = "74 ms", Jitter = "9.6 ms", Loss = "0%", Color = "#E0A84A" } };
            double t = 0; Action<double, Ev, int, int, int> e = (dt, ty, a, b, c) => { t += dt; macro.Events.Add(new MacroEvent { T = t, Type = ty, A = a, B = b, C = c }); };
            e(0, Ev.Move, 640, 360, 0); e(180, Ev.Move, 812, 402, 0); e(95, Ev.Down, 812, 402, 0); e(70, Ev.Up, 812, 402, 0); foreach (int vk in new int[] { 0x4B, 0x48, 0x55, 0x42 }) { int sc; bool ex; Native.ScanOf(vk, out sc, out ex); e(140, Ev.KeyDown, vk, sc, 0); e(60, Ev.KeyUp, vk, sc, 0); } e(420, Ev.Wheel, 812, 402, -120); e(300, Ev.Down, 960, 540, 1); e(80, Ev.Up, 960, 540, 1);
            macro.Duration = t + 200; F<CheckBox>("MInf").IsChecked = false; Box("MRepeat").Text = "25"; F<Slider>("MSpeed").Value = 3; RefreshMacro(); Box("KCps").Text = "20";
        }
    }
}
