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
    internal partial class MainWindow
    {
        GameOverlay overlay; readonly FpsMonitor fps = new FpsMonitor(); Task fpsTask = Task.FromResult(0); bool benching; ManualResetEvent benchStop = new ManualResetEvent(false); GpuBench gpuBench;
        static readonly int[] OverRates = { 500, 200, 100 };

        void InitGame()
        {
            foreach (string[] keys in new string[][] { OverlayStyle.Values, OverlayStyle.Graphs }) foreach (string k in keys) { string n = "ov_" + k; CheckBox c = new CheckBox { Content = L.T("og_" + k), IsChecked = Opt(n, true), Margin = new Thickness(0, 0, 0, 10), Tag = k }; c.Click += delegate { Settings.Set(n, c.IsChecked == true ? 1 : 0); OverlayChanged(); }; F<Panel>(keys == OverlayStyle.Graphs ? "OGraphs" : "OItems").Children.Add(c); }
            Action<string, string, string, int, int> combo = (box, key, words, count, def) => { ComboBox c = Cmb(box); for (int i = 0; i < count; i++) c.Items.Add(L.T(words + i)); c.SelectedIndex = Math.Max(0, Math.Min(count - 1, Settings.Int(key, def))); c.SelectionChanged += delegate { Settings.Set(key, c.SelectedIndex); OverlayChanged(); }; };
            combo("OMode", "ov_mode", "om_", 2, 0); combo("OCorner", "ov_corner", "oc_", 4, 0); combo("OWhere", "ov_where", "op_", 3, 0); combo("ORate", "ov_rate", "or_", 3, 1);
            Slider sz = F<Slider>("OSize"), back = F<Slider>("OBack"); sz.Value = Settings.Int("ov_size", 15); sz.ValueChanged += delegate { Settings.Set("ov_size", (int)sz.Value); OverlayChanged(); }; back.Value = Settings.Int("ov_back", 80); back.ValueChanged += delegate { Settings.Set("ov_back", (int)back.Value); OverlayChanged(); };
            Btn("OToggle").Click += delegate { ToggleOverlay(); }; Btn("OAdmin").Click += delegate { Persist(); App.Restart(true); }; Show_("OAdminCard", !App.Admin); OverlayChanged(); OverlayState();
            Btn("BStart").Click += delegate { if (benching) { benchStop.Set(); if (gpuBench != null) gpuBench.Cancelled = true; } else RunBench(); }; ShowBench();
        }
        void OverlayState() { Btn("OToggle").Content = L.T(overlay != null ? "og_hide" : "og_show"); Txt("OState").Text = overlay == null ? L.T("a_idle") : L.T(fps.Running ? "og_on" : "og_nofps") + (fps.Error != 0 && App.Admin ? " (" + fps.Error + ")" : ""); }
        OverlayStyle ReadStyle() { return new OverlayStyle { Detailed = Cmb("OMode").SelectedIndex == 0, Corner = Cmb("OCorner").SelectedIndex, Where = Cmb("OWhere").SelectedIndex, Rate = OverRates[Cmb("ORate").SelectedIndex], Scale = F<Slider>("OSize").Value / 15, Back = (int)F<Slider>("OBack").Value, On = new HashSet<string>(OverlayStyle.Values.Concat(OverlayStyle.Graphs).Where(k => Opt("ov_" + k, true))) }; }
        void OverlayChanged()
        {
            OverlayStyle s = ReadStyle(); if (overlay != null) overlay.Style = s;
            foreach (CheckBox c in F<Panel>("OItems").Children) c.Visibility = s.Detailed || OverlayStyle.Simple.Contains((string)c.Tag) ? Visibility.Visible : Visibility.Collapsed; Show_("OGraphBox", s.Detailed);
            ContentControl box = F<ContentControl>("OPreview"); OverlayPanel o = box.Content as OverlayPanel; if (o == null) box.Content = o = new OverlayPanel { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            OverlayStyle small = ReadStyle(); small.Scale = Math.Min(small.Scale, 1.1); o.Update(small, OverlayData.Sample());
        }
        internal static bool OverlayOn;
        internal GameOverlay Overlay { get { return overlay; } }
        internal void ToggleOverlay()
        {
            if (overlay != null) { overlay.Close(); overlay = null; OverlayOn = false; Render.Normal(); fpsTask = fpsTask.ContinueWith(t => { if (!trackFps) fps.Stop(); }); OverlayState(); return; }
            OverlayOn = true; Render.Fast(); /* the moving panel costs a game less this way */ fps.Error = 0; if (App.Admin) fpsTask = fpsTask.ContinueWith(t => { fps.Start(); Window.Dispatcher.BeginInvoke((Action)OverlayState); }); // starting and stopping stay in order
            GameOverlay o = overlay = new GameOverlay(ReadStyle(), fps); o.Failed = e => Window.Dispatcher.BeginInvoke((Action)(() => { if (overlay == o) ToggleOverlay(); })); o.Start(); OverlayState();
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
        void StopGame() { if (overlay != null) ToggleOverlay(); fpsTask.Wait(4000); benchStop.Set(); if (gpuBench != null) gpuBench.Cancelled = true; }
    }
}
