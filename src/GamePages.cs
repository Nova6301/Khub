using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Khub
{
    /// Small always-on-top text that lets clicks through
    internal class OverlayWindow
    {
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetLong(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetLong(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint f);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect4 r);
        [StructLayout(LayoutKind.Sequential)] struct Rect4 { public int L, T, R, B; }
        public readonly Window Window; public readonly StackPanel Rows = new StackPanel(); public int Corner; public double Size = 15; IntPtr h;
        public OverlayWindow()
        {
            Window = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false, ShowActivated = false, Focusable = false, IsHitTestVisible = false, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, Left = -20000, Title = "Khub overlay", FontFamily = new FontFamily("Segoe UI"),
                Content = new Border { Background = new SolidColorBrush(Color.FromArgb(175, 11, 13, 17)), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Child = Rows } };
            Window.SourceInitialized += delegate { h = new WindowInteropHelper(Window).Handle; SetLong(h, -20, new IntPtr(GetLong(h, -20).ToInt64() | 0x20 | 0x80 | 0x8000000)); }; Window.SizeChanged += delegate { Place(); };
        }
        public void Set(IEnumerable<string[]> lines)
        {
            List<string[]> l = lines.ToList(); while (Rows.Children.Count > l.Count) Rows.Children.RemoveAt(Rows.Children.Count - 1);
            for (int i = 0; i < l.Count; i++)
            {
                DockPanel d; if (i < Rows.Children.Count) d = (DockPanel)Rows.Children[i]; else { d = new DockPanel(); TextBlock v = new TextBlock { FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextAlignment = TextAlignment.Right }; DockPanel.SetDock(v, Dock.Right); d.Children.Add(v); d.Children.Add(new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(169, 158, 255)), Margin = new Thickness(0, 0, 18, 0) }); Rows.Children.Add(d); }
                ((TextBlock)d.Children[0]).Text = l[i][1]; ((TextBlock)d.Children[1]).Text = l[i][0]; foreach (TextBlock t in d.Children) t.FontSize = Size;
            }
        }
        /// Corner of the screen that holds the active window: 0 top left, 1 top right, 2 bottom left, 3 bottom right
        public void Place()
        {
            if (h == IntPtr.Zero) return; Rect4 r; GetWindowRect(h, out r); int w = r.R - r.L, t = r.B - r.T; System.Drawing.Rectangle b = MainWindow.TestMode ? new System.Drawing.Rectangle(-9000, 0, 1280, 720) : System.Windows.Forms.Screen.FromHandle(Native.GetForegroundWindow()).Bounds;
            SetWindowPos(h, new IntPtr(-1), (Corner & 1) == 0 ? b.Left + 14 : b.Right - w - 14, Corner < 2 ? b.Top + 14 : b.Bottom - t - 14, 0, 0, 0x11);
        }
    }

    internal partial class MainWindow
    {
        OverlayWindow overlay; readonly FpsMonitor fps = new FpsMonitor(); System.Windows.Threading.DispatcherTimer overTimer; bool overBusy, benching; ManualResetEvent benchStop = new ManualResetEvent(false); GpuBench gpuBench;
        static readonly string[] OverKeys = { "fps", "low", "cpu", "ctemp", "gpu", "temp", "ram", "watt" };

        void InitGame()
        {
            foreach (string k in OverKeys) { string n = "ov_" + k; CheckBox c = new CheckBox { Content = L.T("og_" + k), IsChecked = Opt(n, k != "watt"), Margin = new Thickness(0, 0, 0, 10) }; c.Click += delegate { Settings.Set(n, c.IsChecked == true ? 1 : 0); OverlayPreview(); }; F<Panel>("OItems").Children.Add(c); }
            ComboBox corner = Cmb("OCorner"); for (int i = 0; i < 4; i++) corner.Items.Add(L.T("oc_" + i)); corner.SelectedIndex = Math.Max(0, Math.Min(3, Settings.Int("ov_corner", 0))); corner.SelectionChanged += delegate { Settings.Set("ov_corner", corner.SelectedIndex); if (overlay != null) { overlay.Corner = corner.SelectedIndex; overlay.Place(); } };
            Slider sz = F<Slider>("OSize"); sz.Value = Settings.Int("ov_size", 15); sz.ValueChanged += delegate { Settings.Set("ov_size", (int)sz.Value); if (overlay != null) overlay.Size = sz.Value; OverlayPreview(); };
            Btn("OToggle").Click += delegate { ToggleOverlay(); }; Btn("OAdmin").Click += delegate { Persist(); App.Restart(true); }; Show_("OAdminCard", !App.Admin); OverlayPreview(); OverlayState();
            Btn("BStart").Click += delegate { if (benching) { benchStop.Set(); if (gpuBench != null) gpuBench.Cancelled = true; } else RunBench(); }; ShowBench();
        }
        void OverlayState() { Btn("OToggle").Content = L.T(overlay != null ? "og_hide" : "og_show"); Txt("OState").Text = overlay == null ? L.T("a_idle") : L.T(fps.Running ? "og_on" : "og_nofps") + (fps.Error != 0 && App.Admin ? " (" + fps.Error + ")" : ""); }
        List<string[]> OverlayLines(double f, double low, double cpu, double gpu, double temp, double ram, double watt)
        {
            List<string[]> l = new List<string[]>(); Action<string, string> add = (k, v) => { if (Opt("ov_" + k, k != "watt")) l.Add(new string[] { L.T("on_" + k), v }); };
            add("fps", f > 0 ? f.ToString("0") : "—"); add("low", low > 0 ? low.ToString("0") : "—"); add("cpu", L.Pct(cpu.ToString("0"))); if (CpuTemp.Active || overlay == null) add("ctemp", SensorHub.CpuTempC > 0 ? SensorHub.CpuTempC.ToString("0") + " °C" : overlay == null ? "58 °C" : "—"); add("gpu", double.IsNaN(gpu) ? "—" : L.Pct(gpu.ToString("0"))); add("temp", temp > 0 ? temp.ToString("0") + " °C" : "—"); add("ram", L.Pct(ram.ToString("0"))); add("watt", watt > 0 ? watt.ToString("0") + " W" : "—"); return l;
        }
        void OverlayPreview()
        {
            OverlayWindow o = new OverlayWindow { Size = F<Slider>("OSize").Value }; o.Set(OverlayLines(144, 112, 38, 91, 66, 54, 186)); UIElement c = (UIElement)o.Window.Content; o.Window.Content = null; ((FrameworkElement)c).HorizontalAlignment = HorizontalAlignment.Left; F<ContentControl>("OPreview").Content = c;
        }
        internal OverlayWindow Overlay { get { return overlay; } }
        internal void ToggleOverlay()
        {
            if (overlay != null) { overTimer.Stop(); overlay.Window.Close(); overlay = null; Task.Run(() => fps.Stop()); OverlayState(); return; }
            overlay = new OverlayWindow { Corner = Math.Max(0, Cmb("OCorner").SelectedIndex), Size = F<Slider>("OSize").Value }; overlay.Set(OverlayLines(0, 0, 0, 0, 0, 0, 0)); overlay.Window.Show(); overlay.Place(); fps.Error = 0; if (App.Admin) fps.Start();
            overTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) }; overTimer.Tick += delegate { OverlayTick(); }; overTimer.Start(); OverlayState(); OverlayTick();
        }
        async void OverlayTick()
        {
            if (overBusy || overlay == null) return; overBusy = true;
            try
            {
                if (!polling) await Task.Run(() => SensorHub.Poll(true)); if (overlay == null) return; uint pid; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid); double f, low; fps.Read((int)pid, out f, out low);
                overlay.Set(OverlayLines(f, low, SensorHub.CpuLoad, SensorHub.GpuLoad, SensorHub.GpuTemp, SensorHub.RamLoad, SensorHub.GpuWatts + SensorHub.CpuWatts)); overlay.Place();
            }
            catch (Exception e) { CrashLog.Write(e, "overlay"); ToggleOverlay(); }
            finally { overBusy = false; }
        }

        // ---- Benchmark ----
        void ShowBench()
        {
            List<BenchResult> l = BenchResult.All(); F<ListView>("BList").ItemsSource = l; BenchResult a = l.FirstOrDefault(x => x.Multi > 0), g = l.FirstOrDefault(x => x.Fps > 0), a2 = l.Where(x => x.Multi > 0).Skip(1).FirstOrDefault(), g2 = l.Where(x => x.Fps > 0).Skip(1).FirstOrDefault(); ShowScores(a, a2, g, g2);
        }
        static string Change(int now, int before) { if (before <= 0) return ""; double d = 100.0 * (now - before) / before; return Fmt("bn_change", (d >= 0 ? "+" : "−") + L.Pct(Math.Abs(d).ToString("0.0"))); }
        void ShowScores(BenchResult a, BenchResult a2, BenchResult g, BenchResult g2)
        {
            Txt("BCpu").Text = a == null ? "—" : a.CpuScore.ToString("N0"); Txt("BCpuS").Text = a == null ? L.T("bn_none") : Fmt("bn_cpu", a.Single.ToString("0"), a.Multi.ToString("N0")); Txt("BCpuD").Text = a == null || a2 == null ? "" : Change(a.CpuScore, a2.CpuScore);
            Txt("BGpu").Text = g == null ? "—" : g.GpuScore.ToString("N0"); Txt("BGpuS").Text = g == null ? L.T("bn_none") : Fmt("bn_gpu", g.Fps.ToString("0"), g.Low.ToString("0")); Txt("BGpuD").Text = g == null || g2 == null ? "" : Change(g.GpuScore, g2.GpuScore);
        }
        async void RunBench()
        {
            if (!Ask(L.T("bn_ask"))) return; benching = true; benchStop.Reset(); Btn("BStart").Content = L.T("m_stop"); BenchResult r = new BenchResult { When = DateTime.Now }; int what = Cmb("BWhat").SelectedIndex; Show_("BProg", true); string err = null;
            try
            {
                if (what != 2) { Txt("BInfo").Text = L.T("bn_single"); F<ProgressBar>("BProg").Value = 5; r.Single = await Task.Run(() => Bench.Cpu(1, 6000, benchStop)); if (!benchStop.WaitOne(0)) { Txt("BInfo").Text = L.T("bn_multi"); F<ProgressBar>("BProg").Value = 25; r.Multi = await Task.Run(() => Bench.Cpu(Environment.ProcessorCount, 8000, benchStop)); } }
                if (what != 1 && !benchStop.WaitOne(0))
                {
                    Txt("BInfo").Text = L.T("bn_gpurun"); System.Drawing.Rectangle b = System.Windows.Forms.Screen.FromHandle(hwnd).Bounds; GpuBench g = gpuBench = new GpuBench(); await Task.Run(() => g.Run(b, 20, true, p => Window.Dispatcher.BeginInvoke((Action)(() => F<ProgressBar>("BProg").Value = 50 + p / 2)))); err = g.Error; if (g.Cancelled) benchStop.Set(); else { r.Fps = g.Fps; r.Low = g.Low; r.Gpu = g.Gpu ?? ""; }
                }
                if (!benchStop.WaitOne(0) && (r.Multi > 0 || r.Fps > 0)) { r.Save(); History.Add("test", L.T("n_bench") + " · " + (r.Multi > 0 ? L.T("cpu") + " " + r.CpuText + " " : "") + (r.Fps > 0 ? L.T("s_gpu") + " " + r.GpuText + " (" + r.Fps.ToString("0") + " FPS)" : ""), ""); }
            }
            catch (Exception e) { err = e.Message; }
            gpuBench = null; benching = false; Show_("BProg", false); Btn("BStart").Content = L.T("a_start"); Txt("BInfo").Text = benchStop.WaitOne(0) ? L.T("bn_cancel") : L.T("bn_hint"); ShowBench(); if (err != null) Warn(err);
        }
        void StopGame() { if (overlay != null) ToggleOverlay(); fps.Stop(); benchStop.Set(); if (gpuBench != null) gpuBench.Cancelled = true; }
    }
}
