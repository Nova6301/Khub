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
        public bool Can { get { return Test.Running || !AdminOnly || App.Admin; } }
        public string Button { get { return L.T(Test.Running ? "m_stop" : "a_start"); } }
        internal string Sample, SampleState; internal double SampleProgress = -1;
        public double Progress { get { return Sample != null ? Math.Max(0, SampleProgress) : Math.Max(0, Test.Progress); } }
        public string ProgVis { get { return (Sample != null ? SampleProgress : Test.Running ? Test.Progress : -1) >= 0 ? "Visible" : "Collapsed"; } }
        public string Info
        {
            get
            {
                if (Sample != null) return Sample; if (AdminOnly && !App.Admin) return L.T("need_admin"); if (Test.Fail != null) return Test.Fail;
                string e = Test.Elapsed.TotalSeconds < 0.5 ? "" : Test.Elapsed.ToString(@"hh\:mm\:ss") + " · "; DiskTest d = Test as DiskTest;
                return e + (Stopped != null && !Test.Running ? Stopped + " · " : "") + Test.Info + (d != null && d.SeqWrite > 0 ? "\n" + string.Format(L.T("st_d_res"), S(d.SeqRead), S(d.SeqWrite), O(d.RndRead), O(d.RndReadQ), O(d.RndWrite)) : "");
            }
        }
        public string InfoVis { get { return Info == "" ? "Collapsed" : "Visible"; } }
        static string S(double v) { return v <= 0 ? "—" : (v / 1e6).ToString("N0") + " MB/s"; }
        static string O(double v) { return v <= 0 ? "—" : v.ToString("N0") + " IOPS"; }
        public string State { get { if (SampleState != null) return SampleState; return Test.Errors > 0 ? string.Format(L.T("st_err"), Test.Errors.ToString("N0")) + (Test.Where == null ? "" : " · " + Test.Where) : Test.Fail != null ? L.T("st_failed") : Test.Elapsed.TotalSeconds < 0.5 ? "" : L.T(Test.Running ? "st_ok" : "st_okend"); } }
        public string Color { get { return Sample == null && (Test.Errors > 0 || Test.Fail != null) ? "#E5675F" : "#35B89F"; } }
        internal void Refresh() { foreach (string p in new string[] { "Idle", "Can", "Button", "Progress", "ProgVis", "Info", "InfoVis", "State", "Color" }) Raise(p); }
    }
    public class DisplayItem { public string Glyph { get; set; } public string Title { get; set; } public string Sub { get; set; } internal DisplayMode Mode; }

    internal partial class MainWindow
    {
        readonly ObservableCollection<Sensor> sensors = new ObservableCollection<Sensor>(); List<StressCard> stress; bool polling, warned; StreamWriter sensorLog; DateTime lastPoll;

        void InitTests()
        {
            // ---- Sensors ----
            ListView v = F<ListView>("NList"); ListCollectionView lv = new ListCollectionView(sensors); lv.GroupDescriptions.Add(new PropertyGroupDescription("Group")); v.ItemsSource = lv; Fill("NList", 0);
            v.SelectionChanged += delegate { DrawGraph(); }; Btn("NReset").Click += delegate { foreach (Sensor s in sensors) s.Reset(); }; Btn("NLog").Click += delegate { ToggleLog(); }; F<Canvas>("NGraph").SizeChanged += delegate { DrawGraph(); };
            // ---- Load tests ----
            List<DriveInfo> drives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable).ToList();
            stress = new List<StressCard> {
                new StressCard { Id = "cpu", Glyph = "\uE950", Test = new CpuStress(), Options = new List<string> { L.T("so_all"), L.T("so_one") }, Configure = c => ((CpuStress)c.Test).OneByOne = c.Sel == 1 },
                new StressCard { Id = "ram", Glyph = "\uE9D9", Test = new RamStress(), Sel = 1, Options = new int[] { 50, 70, 90 }.Select(p => Fmt("so_free", L.Pct(p))).ToList(), Configure = c => ((RamStress)c.Test).Share = new double[] { 0.5, 0.7, 0.9 }[c.Sel] },
                new StressCard { Id = "gpu", Glyph = "\uE7F4", Gpu = true, Test = new GpuStress(), Configure = c => { } },
                new StressCard { Id = "vram", Glyph = "\uE964", Gpu = true, Test = new VramTest(), Sel = 1, Options = new int[] { 50, 80, 95 }.Select(p => Fmt("so_free", L.Pct(p))).ToList(), Configure = c => ((VramTest)c.Test).Share = new double[] { 0.5, 0.8, 0.95 }[c.Sel] },
                new StressCard { Id = "disk", Glyph = "\uEDA2", Test = new DiskTest(), Options = drives.Select(d => d.Name).ToList(), Options2 = new List<string> { "256 MB", "1 GB", "4 GB" }, Sel2 = 1, Configure = c =>
                    { DiskTest d = (DiskTest)c.Test; string root = c.Options[c.Sel]; d.Dir = Environment.SystemDirectory.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? Path.GetTempPath() : root; d.Size = new long[] { 256L << 20, 1L << 30, 4L << 30 }[c.Sel2]; } },
                new StressCard { Id = "scan", Glyph = "\uE773", AdminOnly = true, Test = new DiskTest(), Options = SysInfo.DiskNames(), Configure = c => ((DiskTest)c.Test).Surface = int.Parse(c.Options[c.Sel].Split(' ')[0]) } };
            F<ItemsControl>("TCards").ItemsSource = stress;
            F<ItemsControl>("TCards").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => { Button b = e.OriginalSource as Button; StressCard c = b == null ? null : b.DataContext as StressCard; if (c != null) { if (c.Test.Running) c.Test.Stop(); else StartStress(c); } }));
            Btn("TPower").Click += delegate { StartStress(stress[0], stress[2]); }; Btn("TStop").Click += delegate { foreach (StressCard c in stress) c.Test.Stop(); };
            ComboBox t = Cmb("TLimit"); foreach (int m in new int[] { 5, 15, 30, 60 }) t.Items.Add(Fmt("st_min", m)); t.Items.Add(L.T("st_nolimit")); t.SelectedIndex = 1;
            // ---- Display ----
            F<ItemsControl>("YItems").ItemsSource = new DisplayItem[] { D("\uE71A", "pix", DisplayMode.Pixels), D("\uEC49", "mot", DisplayMode.Motion), D("\uE8B2", "gho", DisplayMode.Ghosting), D("\uE790", "gra", DisplayMode.Gradient), D("\uE7F7", "uni", DisplayMode.Uniformity), D("\uE793", "con", DisplayMode.Contrast), D("\uE8D2", "sha", DisplayMode.Sharpness), D("\uE90F", "fix", DisplayMode.Fixer) };
            F<ItemsControl>("YItems").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                Button b = e.OriginalSource as Button; DisplayItem i = b == null ? null : b.DataContext as DisplayItem; ScreenItem on = Cmb("YScreen").SelectedItem as ScreenItem; if (i == null || on == null || Demo) return;
                if (i.Mode == DisplayMode.Fixer && !Ask(L.T("dt_flash"))) return; DisplayWindow.Show(Window, i.Mode, on);
            }));
        }
        static DisplayItem D(string g, string id, DisplayMode m) { return new DisplayItem { Glyph = g, Title = L.T("dt_" + id), Sub = L.T("dd_" + id), Mode = m }; }
        void LoadScreens() { ComboBox c = Cmb("YScreen"); int was = Math.Max(0, c.SelectedIndex); c.ItemsSource = ScreenItem.All(); c.SelectedIndex = Math.Min(was, c.Items.Count - 1); }

        void StartStress(params StressCard[] list)
        {
            if (!warned) { if (!Ask(L.T("st_warn"))) return; warned = true; }
            foreach (StressCard c in list) if (!c.Test.Running && c.Can) { c.Configure(c); c.Stopped = null; c.Test.Start(); c.Refresh(); }
        }
        int cpuHot;
        void InitTemp() { Btn("NTemp").Click += delegate { SetupTemp(); }; TempState(); }
        void TempState() { bool on = CpuTemp.Active; Show_("NTemp", !on); Txt("NInfo").Text = L.T(on ? "sn_hint_on" : "sn_hint") + (CpuTemp.Error != null && App.Admin && !on ? " (" + CpuTemp.Error + ")" : ""); }
        /// Walks through what is missing: driver, module, administrator rights
        async void SetupTemp()
        {
            if (!CpuTemp.DriverInstalled) { if (Ask(L.T("ct_driver"))) Process_("https://pawnio.eu/"); return; }
            if (!CpuTemp.ModuleReady) { if (!Ask(L.T("ct_module"))) return; Btn("NTemp").IsEnabled = false; string err = null; try { await Task.Run(() => CpuTemp.Download()); } catch (Exception e) { err = e.Message; } Btn("NTemp").IsEnabled = true; if (err != null) { Warn(err); return; } }
            if (!App.Admin) { if (Ask(L.T("ct_admin"))) { Persist(); App.Restart(true); } return; }
            List<double> t = await Task.Run(() => CpuTemp.Read()); TempState(); if (t.Count == 0) Warn(Fmt("ct_fail", CpuTemp.Error ?? "?"));
        }
        bool StressRunning { get { return stress != null && stress.Any(c => c.Test.Running); } }
        void TestTick()
        {
            InputTick(); bool run = StressRunning;
            if ((pages[12].IsVisible || pages[13].IsVisible || run || sensorLog != null) && !Demo && !polling && (DateTime.UtcNow - lastPoll).TotalMilliseconds > 950) PollSensors();
            if (Demo || !(pages[13].IsVisible || run || stress.Any(c => c.Was)) || tick % 3 != 0) return;
            int[] limits = { 5, 15, 30, 60, int.MaxValue }; int limit = limits[Math.Max(0, Cmb("TLimit").SelectedIndex)];
            foreach (StressCard c in stress)
            {
                bool timed = c.Id != "disk" && c.Id != "scan"; if (c.Test.Running && timed && c.Test.Elapsed.TotalMinutes >= limit) { c.Stopped = L.T("st_time"); c.Test.Stop(); }
                if (c.Test.Running && c.Id == "cpu" && SensorHub.CpuTempC >= 100) { if (++cpuHot >= 8) { c.Stopped = L.T("st_hotcpu"); c.Test.Stop(); } } else if (c.Id == "cpu") cpuHot = 0;
                if (c.Test.Running && c.Gpu && (SensorHub.GpuHot >= 108 || SensorHub.GpuTemp >= 95)) { c.Stopped = L.T("st_hot"); c.Test.Stop(); }
                if (c.Was && !c.Test.Running && c.Test.Elapsed.TotalSeconds >= 5)
                { bool bad = c.Test.Errors > 0 || c.Test.Fail != null; History.Add("test", c.Title + (c.Options == null ? "" : " (" + c.Options[c.Sel] + ")") + " · " + c.State + " · " + c.Info, bad ? "!" : ""); if (!Window.IsActive) Notify(c.Title, c.State, () => Go(13)); }
                c.Was = c.Test.Running; c.Refresh();
            }
            Btn("TStop").IsEnabled = run;
        }
        async void PollSensors()
        {
            polling = true; lastPoll = DateTime.UtcNow;
            try
            {
                List<object[]> data = await Task.Run(() => SensorHub.Poll()); SensorHub.Apply(data, sensors); DrawGraph(); if (CpuTemp.Active && F<FrameworkElement>("NTemp").IsVisible) TempState(); ShowStrip(SensorHub.CpuLoad, SensorHub.CpuMhz, SensorHub.CpuWatts, SensorHub.RamLoad, SensorHub.GpuLoad, SensorHub.GpuTemp, SensorHub.GpuHot, SensorHub.GpuWatts);
                if (sensorLog != null) { if (sensorLog.BaseStream.Length == 0) { sensorLog.WriteLine("Time;" + string.Join(";", sensors.Select(s => (s.Group + " " + s.Name + " [" + s.Unit + "]").Replace(';', ',')))); } sensorLog.WriteLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ";" + string.Join(";", sensors.Select(s => s.Value.ToString("0.###")))); sensorLog.Flush(); }
            }
            catch (Exception e) { Txt("NInfo").Text = e.Message; }
            finally { polling = false; }
        }
        void ShowStrip(double cpu, double mhz, double w, double ram, double gpu, double temp, double hot, double gw)
        {
            Txt("TsCpu").Text = L.Pct(cpu.ToString("0")); Txt("TsCpuS").Text = (mhz > 0 ? (mhz / 1000).ToString("0.00") + " GHz" : "") + (w > 0 ? " · " + w.ToString("0") + " W" : "") + (SensorHub.CpuTempC > 0 ? " · " + SensorHub.CpuTempC.ToString("0") + " °C" : ""); Txt("TsRam").Text = L.Pct(ram.ToString("0")); string used; SysInfo.Ram(out used); Txt("TsRamS").Text = Demo ? "14.7 GB / 32.0 GB" : used;
            Txt("TsGpu").Text = double.IsNaN(gpu) ? "—" : L.Pct(gpu.ToString("0")); Txt("TsGpuS").Text = gw > 0 ? gw.ToString("0") + " W" : ""; Txt("TsTmp").Text = temp > 0 ? temp.ToString("0") + " °C" : "—"; Txt("TsTmpS").Text = hot > 0 ? L.T("sn_hot") + " " + hot.ToString("0") + " °C" : "";
        }
        void ToggleLog()
        {
            if (sensorLog != null) { sensorLog.Dispose(); sensorLog = null; Btn("NLog").Content = L.T("sn_log"); return; }
            Microsoft.Win32.SaveFileDialog d = new Microsoft.Win32.SaveFileDialog { Filter = "CSV|*.csv", FileName = "khub-sensors-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv" }; if (d.ShowDialog(Window) != true) return;
            try { sensorLog = new StreamWriter(d.FileName, false, new UTF8Encoding(true)); Btn("NLog").Content = L.T("sn_logstop"); } catch (Exception e) { Warn(e.Message); }
        }
        void DrawGraph()
        {
            Canvas c = F<Canvas>("NGraph"); Sensor s = F<ListView>("NList").SelectedItem as Sensor; c.Children.Clear(); F<FrameworkElement>("NGraphCard").Visibility = s == null ? Visibility.Collapsed : Visibility.Visible; if (s == null || s.History.Count < 2 || c.ActualWidth < 10) return;
            double lo = s.History.Min(), hi = s.History.Max(); if (s.Unit == "%") { lo = 0; hi = 100; } if (hi - lo < 1e-6) { hi += 1; lo -= 1; } int n = s.History.Count; double w = c.ActualWidth, h = c.ActualHeight;
            PointCollection p = new PointCollection(s.History.Select((v, i) => new Point(w * i / (n - 1), h - 4 - (h - 8) * (v - lo) / (hi - lo)))); PointCollection area = new PointCollection(p); area.Add(new Point(w, h)); area.Add(new Point(0, h));
            c.Children.Add(new System.Windows.Shapes.Polygon { Points = area, Fill = new SolidColorBrush(Color.FromArgb(50, 110, 92, 240)) }); c.Children.Add(new System.Windows.Shapes.Polyline { Points = p, Stroke = (Brush)Window.FindResource("AccentText"), StrokeThickness = 2 }); Txt("NGraphT").Text = s.Group + " · " + s.Name + "   " + s.Now;
        }
        void StopTests()
        {
            foreach (StressCard c in stress) c.Test.Stop(); foreach (StressCard c in stress) c.Test.Wait(3000); StopKeys(); mic.Stop(); TonePlayer.Stop(); RawMouse(false); if (sensorLog != null) { sensorLog.Dispose(); sensorLog = null; }
        }
    }
}
