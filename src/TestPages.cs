using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace Khub
{
    /// One card on the Stress tests page
    public class StressCard : Notify
    {
        internal StressTest Test; internal string Id; internal bool Gpu, AdminOnly; internal Action<StressCard> Configure; internal string Stopped; internal bool Was;
        public string Glyph { get; set; }
        public string Title { get { return L.T("st_" + Id); } }
        public string Desc { get { return L.T("sd_" + Id); } }
        public List<string> Options { get; set; }
        public List<string> Options2 { get; set; }
        public int Sel { get; set; }
        public int Sel2 { get; set; }
        public string OptVis { get { return Options == null ? "Collapsed" : "Visible"; } }
        public string Opt2Vis { get { return Options2 == null ? "Collapsed" : "Visible"; } }
        public bool Idle { get { return !Test.Running; } }
        internal static bool Full; // the full test uses every part itself
        public bool Can { get { return Test.Running || (!AdminOnly || App.Admin) && !Full; } }
        public string Button { get { return L.T(Test.Running ? "m_stop" : "a_start"); } }
        internal string Before, Sample, SampleState; internal double SampleProgress = -1;
        public double Progress { get { return Sample != null ? Math.Max(0, SampleProgress) : Math.Max(0, Test.Progress); } }
        public string ProgVis { get { return (Sample != null ? SampleProgress : Test.Running ? Test.Progress : -1) >= 0 ? "Visible" : "Collapsed"; } }
        public string Info
        {
            get
            {
                if (Sample != null) return Sample; if (AdminOnly && !App.Admin) return L.T("need_admin"); if (Test.Fail != null) return Test.Fail; if (Before != null && !Test.Running && Test.Info == "") return Before;
                string e = Test.Elapsed.TotalSeconds < 0.5 ? "" : Test.Elapsed.ToString(@"hh\:mm\:ss") + " · "; DiskTest d = Test as DiskTest;
                return e + (Stopped != null && !Test.Running ? Stopped + " · " : "") + Test.Info + (d != null && d.SeqWrite > 0 ? "\n" + string.Format(L.T("st_d_res"), S(d.SeqRead), S(d.SeqWrite), O(d.RndRead), O(d.RndReadQ), O(d.RndWrite)) : "");
            }
        }
        public string InfoVis { get { return Info == "" ? "Collapsed" : "Visible"; } }
        static string S(double v) { return v <= 0 ? "—" : (v / 1e6).ToString("N0") + " MB/s"; }
        static string O(double v) { return v <= 0 ? "—" : v.ToString("N0") + " IOPS"; }
        public string State { get { if (SampleState != null) return SampleState; FullTest f = Test as FullTest; if (f != null && !f.Running && !f.Clean && f.Errors == 0) return ""; return Test.Errors > 0 ? string.Format(L.T("st_err"), Test.Errors.ToString("N0")) + (Test.Where == null ? "" : " · " + Test.Where) : Test.Fail != null ? L.T("st_failed") : Test.Elapsed.TotalSeconds < 0.5 ? "" : L.T(Test.Running ? "st_ok" : "st_okend"); } }
        public string Color { get { return Sample == null && (Test.Errors > 0 || Test.Fail != null) ? "#E5675F" : "#35B89F"; } }
        internal void Refresh() { foreach (string p in new string[] { "Idle", "Can", "Button", "Progress", "ProgVis", "Info", "InfoVis", "State", "Color" }) Raise(p); }
    }
    public class DisplayItem { public string Glyph { get; set; } public string Title { get; set; } public string Sub { get; set; } internal DisplayMode Mode; }

    internal partial class MainWindow
    {
        readonly ObservableCollection<Sensor> sensors = new ObservableCollection<Sensor>(); readonly ObservableCollection<ThreadTile> threads = new ObservableCollection<ThreadTile>(); readonly List<CoreTile> coreTiles = new List<CoreTile>(); readonly List<LiveValue> live = new List<LiveValue>(); List<StressCard> stress; bool polling, warned; StreamWriter sensorLog; DateTime lastPoll;

        void InitTests()
        {
            // ---- Sensors ----
            ListView v = F<ListView>("NList"); ListCollectionView lv = new ListCollectionView(sensors); lv.Filter = x => !((Sensor)x).IsThread && !SensorHub.IsDisk(((Sensor)x).Group); lv.GroupDescriptions.Add(new PropertyGroupDescription("Group")); v.ItemsSource = lv;
            ListBox tl = F<ListBox>("NThreads"); tl.ItemsSource = threads; ScrollViewer page = F<ScrollViewer>("NScroll"); // the page scrolls as a whole
            tl.SelectionChanged += delegate { if (tl.SelectedItem != null) v.SelectedItem = null; DrawGraph(); }; v.SelectionChanged += delegate { if (v.SelectedItem != null) tl.SelectedItem = null; };
            foreach (string k in new string[] { "cpu", "lv_ctemp", "s_gpu", "st_gputemp", "ram", "lv_vram", "sn_hot", "sn_memtemp" }) { bool heat = k == "lv_ctemp" || k == "st_gputemp" || k == "sn_hot" || k == "sn_memtemp"; live.Add(new LiveValue { Title = L.T(k), Lo = heat ? 20 : 0, Hi = heat ? 110 : 100 }); }
            foreach (string n in new string[] { "NLive", "TLive" }) { ItemsControl c = F<ItemsControl>(n); c.ItemsSource = live; c.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(delegate { SetupTemp(); })); }
            // The name column, which also holds the explanation, takes the space that is left
            v.SizeChanged += delegate { Txt("NHead0").Width = ((GridView)v.View).Columns[0].Width = Math.Max(250, v.ActualWidth - 366); };
            page.ScrollChanged += delegate { Show_("NHead", v.IsVisible && v.TranslatePoint(new Point(0, 0), page).Y < -4); };
            Slot.Sensors = F<FrameworkElement>("NThreadCard"); Slot.Stress = F<FrameworkElement>("TCoreCard"); ToggleButton open = F<ToggleButton>("NThreadOpen"); open.Checked += delegate { F<Fold>("NThreadBody").IsOpen = true; }; open.Unchecked += delegate { F<Fold>("NThreadBody").IsOpen = false; tl.SelectedItem = null; };
            ListCollectionView dl = new ListCollectionView(sensors); dl.Filter = x => SensorHub.IsDisk(((Sensor)x).Group); dl.GroupDescriptions.Add(new PropertyGroupDescription("Group")); F<ItemsControl>("DLive").ItemsSource = dl;
            ToggleButton dopen = F<ToggleButton>("DLiveOpen"); dopen.Checked += delegate { F<Fold>("DLiveBody").IsOpen = true; }; dopen.Unchecked += delegate { F<Fold>("DLiveBody").IsOpen = false; };
            ShowLive();
            v.SelectionChanged += delegate { DrawGraph(); }; Btn("NReset").Click += delegate { foreach (Sensor s in sensors) s.Reset(); }; Btn("NLog").Click += delegate { ToggleLog(); }; F<Canvas>("NGraph").SizeChanged += delegate { DrawGraph(); }; F<Canvas>("NGraph").MouseMove += (s, e) => { graphX = e.GetPosition((Canvas)s).X; DrawGraph(); }; F<Canvas>("NGraph").MouseLeave += delegate { graphX = -1; Bubble.Hide(); DrawGraph(); };
            // ---- Load tests ----
            List<DriveInfo> drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable).ToList();
            string system = drives.Any(d => Environment.SystemDirectory.StartsWith(d.Name, StringComparison.OrdinalIgnoreCase)) ? Path.GetTempPath() : null;
            stress = new List<StressCard> {
                new StressCard { Id = "all", Glyph = "\uE9D9", Test = new FullTest(), Options = new List<string> { L.T("ft_step"), L.T("ft_now") }, Options2 = new List<string> { Fmt("st_min", 8), Fmt("st_min", 20), Fmt("st_min", 48) }, Configure = c =>
                    { FullTest t0 = (FullTest)c.Test; t0.Together = c.Sel == 1; t0.Seconds = new[] { 8, 20, 48 }[c.Sel2] * 60; t0.Dir = system; List<StressTest> others = stress.Where(x => x != c).Select(x => x.Test).ToList(); foreach (StressTest x in others) x.Stop(); t0.Before = () => { foreach (StressTest x in others) x.Wait(8000); }; } },
                new StressCard { Id = "cpu", Glyph = "\uE950", Test = new CpuStress(), Sel = 1, Options = new List<string> { L.T("so_light"), L.T("so_heavy"), L.T("so_one") }, Configure = c => { CpuStress x = (CpuStress)c.Test; x.Light = c.Sel == 0; x.OneByOne = c.Sel == 2; } },
                new StressCard { Id = "gpu", Glyph = "\uE7F4", Gpu = true, Test = new GpuStress(), Sel = 1, Options = LightHeavy(), Configure = c => ((GpuStress)c.Test).Light = c.Sel == 0 },
                new StressCard { Id = "ram", Glyph = "\uE9D9", Test = new RamStress(), Sel = 1, Options = LightHeavy(), Configure = c => ((RamStress)c.Test).Share = c.Sel == 0 ? 0.3 : 0.95 },
                new StressCard { Id = "vram", Glyph = "\uE964", Gpu = true, Test = new VramTest(), Sel = 1, Options = LightHeavy(), Configure = c => ((VramTest)c.Test).Share = c.Sel == 0 ? 0.3 : 0.97 },
                new StressCard { Id = "disk", Glyph = "\uEDA2", Test = new DiskTest(), Options = drives.Select(d => d.Name).ToList(), Options2 = new List<string> { "256 MB", "1 GB", "4 GB" }, Sel2 = 1, Configure = c =>
                    { DiskTest d = (DiskTest)c.Test; string root = c.Options[c.Sel]; d.Dir = Environment.SystemDirectory.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? Path.GetTempPath() : root; d.Size = new long[] { 256L << 20, 1L << 30, 4L << 30 }[c.Sel2]; } },
                new StressCard { Id = "scan", Glyph = "\uE773", AdminOnly = true, Test = new DiskTest(), Options = SysInfo.DiskNames(), Configure = c => ((DiskTest)c.Test).Surface = int.Parse(c.Options[c.Sel].Split(' ')[0]) } };
            F<ItemsControl>("TCards").ItemsSource = stress;
            F<ItemsControl>("TCards").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => { Button b = e.OriginalSource as Button; StressCard c = b == null ? null : b.DataContext as StressCard; if (c != null) { if (c.Test.Running) c.Test.Stop(); else StartStress(c); } }));
            if (!TestMode && !Demo) { string cut = FullTest.Cut(FullTest.Booted); if (cut != null) { stress[0].Before = cut; History.Add("test", stress[0].Title + " · " + cut, "!"); Window.Dispatcher.BeginInvoke((Action)(() => Notify(stress[0].Title, cut, () => Go(13))), System.Windows.Threading.DispatcherPriority.ApplicationIdle); } }
            Btn("TPower").Click += delegate { StartStress(stress.Where(c => c.Id == "cpu" || c.Id == "gpu").ToArray()); }; Btn("TStop").Click += delegate { foreach (StressCard c in stress) c.Test.Stop(); };
            ComboBox t = Cmb("TLimit"); foreach (int m in new int[] { 5, 15, 30, 60 }) t.Items.Add(Fmt("st_min", m)); t.Items.Add(L.T("st_nolimit")); t.SelectedIndex = 1;
            // ---- Display ----
            F<ItemsControl>("YItems").ItemsSource = new DisplayItem[] { D("\uE71A", "pix", DisplayMode.Pixels), D("\uEC49", "mot", DisplayMode.Motion), D("\uE8B2", "gho", DisplayMode.Ghosting), D("\uE790", "gra", DisplayMode.Gradient), D("\uE7F7", "uni", DisplayMode.Uniformity), D("\uE793", "con", DisplayMode.Contrast), D("\uE8D2", "sha", DisplayMode.Sharpness), D("\uE90F", "fix", DisplayMode.Fixer) };
            F<ItemsControl>("YItems").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                Button b = e.OriginalSource as Button; DisplayItem i = b == null ? null : b.DataContext as DisplayItem; ScreenItem on = Cmb("YScreen").SelectedItem as ScreenItem; if (i == null || on == null || Demo) return;
                if (i.Mode == DisplayMode.Fixer && !Ask(L.T("dt_flash"))) return; DisplayWindow.Show(Window, i.Mode, on);
            }));
        }
        static List<string> LightHeavy() { return new List<string> { L.T("so_light"), L.T("so_heavy") }; }
        static DisplayItem D(string g, string id, DisplayMode m) { return new DisplayItem { Glyph = g, Title = L.T("dt_" + id), Sub = L.T("dd_" + id), Mode = m }; }
        void LoadScreens() { ComboBox c = Cmb("YScreen"); int was = Math.Max(0, c.SelectedIndex); c.ItemsSource = ScreenItem.All(); c.SelectedIndex = Math.Min(was, c.Items.Count - 1); }

        void StartStress(params StressCard[] list)
        {
            if (!warned) { if (!Ask(L.T("st_warn"))) return; warned = true; }
            foreach (StressCard c in list) if (!c.Test.Running && c.Can) { c.Configure(c); c.Before = null; gpuSeen = cpuSeen = false; c.Stopped = null; c.Test.Start(); c.Refresh(); }
        }
        int cpuHot; bool gpuSeen, cpuSeen;
        void InitTemp() { Btn("NTemp").Click += delegate { SetupTemp(); }; TempState(); }
        void TempState() { bool on = CpuTemp.Active || Demo; Show_("NTemp", !on); Txt("NInfo").Text = L.T("sn_hint") + (CpuTemp.Error != null && App.Admin && !on ? " (" + CpuTemp.Error + ")" : ""); }
        bool tempBusy;
        /// Asks once, then does the rest: administrator rights, driver and module
        public async void SetupTemp(bool agreed = false)
        {
            if (tempBusy) return; if (!CpuTemp.DriverInstalled && !agreed && !Ask(L.T("ct_ask"))) return;
            if (!App.Admin) { Persist(); App.Restart(true, "--cputemp"); return; }
            tempBusy = true; Btn("NTemp").IsEnabled = false; ShowLive(); string err = null; List<double> t = new List<double>();
            try { t = await Task.Run(() => { CpuTemp.Install(); return CpuTemp.Read(); }); } catch (Exception e) { err = e.Message; }
            tempBusy = false; Btn("NTemp").IsEnabled = true; TempState(); ShowLive(); if (t.Count == 0) Warn(Fmt("ct_fail", err ?? CpuTemp.Error ?? "?"));
        }
        bool StressRunning { get { return stress != null && stress.Any(c => c.Test.Running); } }
        void TestTick()
        {
            InputTick(); bool run = StressRunning; DiskHeat();
            if ((pages[12].IsVisible || pages[13].IsVisible || pages[4].IsVisible && Checked("DLiveOpen") || run || sensorLog != null) && !Demo && !polling && (DateTime.UtcNow - lastPoll).TotalMilliseconds > 950) PollSensors();
            if (Demo || !(pages[13].IsVisible || run || stress.Any(c => c.Was)) || tick % 3 != 0) return;
            int[] limits = { 5, 15, 30, 60, int.MaxValue }; int limit = limits[Math.Max(0, Cmb("TLimit").SelectedIndex)];
            bool full = stress[0].Test.Running; if (full != StressCard.Full) { StressCard.Full = full; foreach (StressCard c in stress) c.Refresh(); } Btn("TPower").IsEnabled = !full;
            if (SensorHub.GpuTemp > 0) gpuSeen = true; if (SensorHub.CpuTempC > 0) cpuSeen = true;
            foreach (StressCard c in stress)
            {
                bool timed = c.Id != "all" && c.Id != "disk" && c.Id != "scan"; if (c.Test.Running && timed && c.Test.Elapsed.TotalMinutes >= limit) { c.Stopped = L.T("st_time"); c.Test.Stop(); }
                if (c.Test.Running && c.Id == "cpu" && SensorHub.CpuTempC >= 100) { if (++cpuHot >= 8) { c.Stopped = L.T("st_hotcpu"); c.Test.Stop(); } } else if (c.Id == "cpu") cpuHot = 0;
                if (c.Test.Running && c.Gpu && (SensorHub.GpuHot >= 108 || SensorHub.GpuTemp >= 95)) { c.Stopped = L.T("st_hot"); c.Test.Stop(); }
                if (c.Test.Running && c.Test.Elapsed.TotalSeconds > 15 && !SensorHub.Hold && (c.Gpu && gpuSeen && Gone(SensorHub.GpuAge, ref gpuGone) || c.Id == "cpu" && cpuSeen && Gone(SensorHub.CpuAge, ref cpuGone))) { c.Stopped = L.T("ft_blind"); c.Test.Stop(); }
                if (c.Was && !c.Test.Running && c.Test.Elapsed.TotalSeconds >= 5)
                { FullTest f = c.Test as FullTest; bool bad = c.Test.Errors > 0 || c.Test.Fail != null || f != null && f.Finished && !f.Clean; History.Add("test", c.Title + (c.Options == null ? "" : " (" + c.Options[c.Sel] + ")") + " · " + c.State + " · " + c.Info, bad ? "!" : ""); if (!Window.IsActive) Notify(c.Title, f != null ? c.Info : c.State, () => Go(13)); }
                c.Was = c.Test.Running; c.Refresh();
            }
            Btn("TStop").IsEnabled = run;
        }
        DateTime gpuGone = DateTime.MaxValue, cpuGone = DateTime.MaxValue;
        /// A temperature that was there and has not come for 12 seconds: nothing would stop an overheating part any more
        static bool Gone(double age, ref DateTime since) { if (age < 12) { since = DateTime.MaxValue; return false; } if (since == DateTime.MaxValue) since = DateTime.UtcNow; return (DateTime.UtcNow - since).TotalSeconds > 12; }
        /// System information and Disk health show the same fresh temperature
        void DiskHeat()
        {
            if (Demo || TestMode && !LiveDisks || tick % 7 != 0 || !(pages[3].IsVisible || pages[4].IsVisible)) return; SensorHub.RefreshDisks(10);
            IEnumerable<Row> rows = (sections ?? new List<Section>()).SelectMany(s => s.All).Concat(((IEnumerable<DiskItem>)F<ItemsControl>("DDisks").ItemsSource ?? new DiskItem[0]).SelectMany(d => d.Rows));
            foreach (Row r in rows.Where(r => r.Disk >= 0)) { double t = SensorHub.DiskTemp(r.Disk); if (t > 0) r.Value = t.ToString("0") + " °C"; }
        }
        internal static bool LiveDisks; // tests only
        async void PollSensors()
        {
            polling = true; lastPoll = DateTime.UtcNow;
            try
            {
                List<object[]> data = await Task.Run(() => SensorHub.Poll()); SensorHub.Apply(data, sensors); ShowThreads(); PushLive(); DrawGraph(); if (CpuTemp.Active && F<FrameworkElement>("NTemp").IsVisible) TempState(); ShowLive();
                if (sensorLog != null) { if (sensorLog.BaseStream.Length == 0) { sensorLog.WriteLine("Time;" + string.Join(";", sensors.Select(s => (s.Group + " " + s.Name + " [" + s.Unit + "]").Replace(';', ',')))); } sensorLog.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ";" + string.Join(";", sensors.Select(s => s.Value.ToString("0.###")))); sensorLog.Flush(); }
            }
            catch (Exception e) { Txt("NInfo").Text = e.Message; }
            finally { polling = false; }
        }
        void PushLive()
        {
            double[] v = { SensorHub.CpuLoad, SensorHub.CpuTempC, SensorHub.GpuLoad, SensorHub.GpuTemp, SensorHub.RamLoad, SensorHub.VramTotal > 0 ? 100 * SensorHub.VramUsed / SensorHub.VramTotal : double.NaN, SensorHub.GpuHot, SensorHub.GpuMemTemp }; for (int i = 0; i < v.Length; i++) live[i].Push(v[i]);
        }
        void ShowLive()
        {
            Brush text = (Brush)Window.FindResource("Text"); Brush[] heat = { text, new SolidColorBrush(Theme.Light ? Color.FromRgb(176, 112, 16) : Color.FromRgb(224, 168, 74)), new SolidColorBrush(Color.FromRgb(229, 103, 95)) };
            Func<double, string> pct = x => double.IsNaN(x) ? "—" : L.Pct(x.ToString("0")), ghz = x => x >= 1000 ? (x / 1000).ToString("0.00") + " GHz" : x > 0 ? x.ToString("0") + " MHz" : "", w = x => x > 0 ? x.ToString("0") + " W" : ""; Func<string, string, string> join = (a, b) => a == "" ? b : b == "" ? a : a + " · " + b;
            Action<int, double, string, double, double> temp = (i, x, sub, warm, hot) => { bool ok = x > 0; live[i].Set(ok ? x.ToString("0") + " °C" : "—", ok ? sub : L.T(i == 7 && SensorHub.GpuTemp > 0 ? "lv_nodrv" : "lv_none"), heat[!ok || x < warm ? 0 : x < hot ? 1 : 2]); };
            bool first = SensorHub.RamLoad <= 0; string used; SysInfo.Ram(out used); if (Demo) used = "14.7 GB / 32.0 GB";
            live[0].Set(first ? "—" : pct(SensorHub.CpuLoad), join(ghz(SensorHub.CpuMhz), w(SensorHub.CpuWatts)), text); live[2].Set(first ? "—" : pct(SensorHub.GpuLoad), join(ghz(SensorHub.GpuMhz), w(SensorHub.GpuWatts)), text); live[4].Set(first ? "—" : pct(SensorHub.RamLoad), used, text);
            live[5].Set(SensorHub.VramTotal > 0 && SensorHub.VramUsed > 0 ? pct(Math.Min(100, 100 * SensorHub.VramUsed / SensorHub.VramTotal)) : "—", SensorHub.VramUsed > 0 ? Util.Size((long)SensorHub.VramUsed) + (SensorHub.VramTotal > 0 ? " / " + Util.Size((long)SensorHub.VramTotal) : "") : "", text);
            if (SensorHub.CpuTempC > 0) temp(1, SensorHub.CpuTempC, SensorHub.CpuCoreC > 0 ? Fmt("lv_core", SensorHub.CpuCoreC.ToString("0")) : "", 85, 95); else live[1].Set("—", tempBusy ? L.T("ct_busy") : "", text, !CpuTemp.Active && !tempBusy);
            temp(3, SensorHub.GpuTemp, L.T("lv_gavg"), 80, 90); temp(6, SensorHub.GpuHot, L.T("lv_ghot"), 95, 105); temp(7, SensorHub.GpuMemTemp, L.T("lv_gmem"), 90, 100);
        }
        void ShowThreads()
        {
            string clock = " " + L.T("sn_clock").ToLower(); List<Sensor> all = sensors.Where(x => x.IsThread).ToList(); Show_("NThreadCard", all.Count > 0); if (all.Count == 0) return;
            foreach (Sensor s in all.Where(x => x.Unit == "%"))
            {
                ThreadTile t = threads.FirstOrDefault(x => x.Name == s.Name); if (t == null) threads.Add(t = new ThreadTile { Name = s.Name, Load = s });
                if (t.Clock == null) t.Clock = all.FirstOrDefault(x => x.Name == s.Name + clock); if (t.Temp == null) t.Temp = all.FirstOrDefault(x => x.Name == s.Name + " °C"); t.Refresh();
            }
            if (coreTiles.Sum(c => c.Threads.Count) != threads.Count)
            {
                coreTiles.Clear(); int n = 0; foreach (int[] c in CpuMap.Cores(threads.Count)) coreTiles.Add(new CoreTile { Name = Fmt("sn_core", ++n), Threads = c.Where(i => i < threads.Count).Select(i => threads[i]).ToList() });
                int wide = n <= 8 ? Math.Max(4, n) : n <= 12 ? 6 : 8; foreach (string k in new string[] { "NCores", "TCores" }) { ItemsControl c = F<ItemsControl>(k); c.Tag = wide; c.ItemsSource = null; c.ItemsSource = coreTiles; } Show_("TCoreCard", true);
            }
            foreach (CoreTile c in coreTiles) c.Refresh(); CoreTile top = coreTiles.OrderByDescending(x => x.Value).First(); Txt("NThreadT").Text = Txt("TCoreT").Text = Fmt("sn_cores", coreTiles.Count, top.Name, top.Percent);
        }
        void ToggleLog()
        {
            if (sensorLog != null) { sensorLog.Dispose(); sensorLog = null; Btn("NLog").Content = L.T("sn_log"); return; }
            Microsoft.Win32.SaveFileDialog d = new Microsoft.Win32.SaveFileDialog { Filter = "CSV|*.csv", FileName = "khub-sensors-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv" }; if (d.ShowDialog(Window) != true) return;
            try { sensorLog = new StreamWriter(d.FileName, false, new UTF8Encoding(true)); Btn("NLog").Content = L.T("sn_logstop"); } catch (Exception e) { Warn(e.Message); }
        }
        internal double graphX = -1;
        internal void DrawGraph()
        {
            Canvas c = F<Canvas>("NGraph"); ThreadTile tile = F<ListBox>("NThreads").SelectedItem as ThreadTile; Sensor s = tile != null ? tile.Load : F<ListView>("NList").SelectedItem as Sensor; c.Children.Clear(); F<FrameworkElement>("NGraphCard").Visibility = s == null ? Visibility.Collapsed : Visibility.Visible; if (s == null || s.History.Count < 2 || c.ActualWidth < 10) return;
            double lo = s.History.Min(), hi = s.History.Max(); if (s.Unit == "%") { lo = 0; hi = 100; } if (hi - lo < 1e-6) { hi += 1; lo -= 1; } int n = s.History.Count; double w = c.ActualWidth, h = c.ActualHeight;
            PointCollection p = new PointCollection(s.History.Select((v, i) => new Point(w * i / (n - 1), h - 4 - (h - 8) * (v - lo) / (hi - lo)))); PointCollection area = new PointCollection(p); area.Add(new Point(w, h)); area.Add(new Point(0, h));
            c.Children.Add(new System.Windows.Shapes.Polygon { Points = area, Opacity = 0.2, Fill = (Brush)Window.FindResource("Accent") }); c.Children.Add(new System.Windows.Shapes.Polyline { Points = p, Stroke = (Brush)Window.FindResource("AccentText"), StrokeThickness = 2 }); Txt("NGraphT").Text = s.Title + "   " + s.Now;
            if (graphX < 0) return; int i0 = Math.Max(0, Math.Min(n - 1, (int)Math.Round(graphX / w * (n - 1)))); Point at = p[i0]; c.Children.Add(new System.Windows.Shapes.Line { X1 = at.X, X2 = at.X, Y1 = 0, Y2 = h, Stroke = (Brush)Window.FindResource("Muted"), StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 2, 3 }, IsHitTestVisible = false });
            System.Windows.Shapes.Ellipse dot = new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = (Brush)Window.FindResource("Text"), Stroke = (Brush)Window.FindResource("Accent"), StrokeThickness = 2, IsHitTestVisible = false }; Canvas.SetLeft(dot, at.X - 4.5); Canvas.SetTop(dot, at.Y - 4.5); c.Children.Add(dot); Bubble.Show(c, s.Text(s.History[i0]), at);
        }
        void StopTests()
        {
            foreach (StressCard c in stress) c.Test.Stop(); foreach (StressCard c in stress) c.Test.Wait(3000); StopKeys(); mic.Stop(); TonePlayer.Stop(); raw.Stop(); if (sensorLog != null) { sensorLog.Dispose(); sensorLog = null; }
        }
    }
}
