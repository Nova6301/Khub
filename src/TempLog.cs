using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Khub
{
    /// Ten minutes of temperatures; NaN where nothing was measured
    internal class TempPoint { public DateTime At; public double Cpu = double.NaN, CpuMax = double.NaN, Gpu = double.NaN, GpuMax = double.NaN, CpuLoad = double.NaN, GpuLoad = double.NaN; }

    /// Keeps the temperatures of the last 90 days, only on this PC and only while Khub is running
    internal static class TempLog
    {
        const int Minutes = 10, Days = 90; static readonly object gate = new object(); static readonly List<TempPoint> open = new List<TempPoint>(); static bool pruned;
        public static string File_ { get { return Path.Combine(Settings.Dir, "temps.txt"); } }
        static DateTime Slot(DateTime utc) { return new DateTime(utc.Ticks - utc.Ticks % TimeSpan.FromMinutes(Minutes).Ticks, DateTimeKind.Utc); }
        static string N(double v) { return double.IsNaN(v) ? "" : v.ToString("0.0", CultureInfo.InvariantCulture); }
        static double P(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
        static double Avg(IEnumerable<double> v) { return v.Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Average(); }
        static double Max(IEnumerable<double> v) { return v.Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Max(); }

        internal static TempPoint Sum(List<TempPoint> l) { return new TempPoint { At = Slot(l[0].At), Cpu = Avg(l.Select(x => x.Cpu)), CpuMax = Max(l.Select(x => x.Cpu)), Gpu = Avg(l.Select(x => x.Gpu)), GpuMax = Max(l.Select(x => x.Gpu)), CpuLoad = Avg(l.Select(x => x.CpuLoad)), GpuLoad = Avg(l.Select(x => x.GpuLoad)) }; }
        internal static string Line(TempPoint p) { return string.Join("\t", p.At.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture), N(p.Cpu), N(p.CpuMax), N(p.Gpu), N(p.GpuMax), N(p.CpuLoad), N(p.GpuLoad)); }
        internal static TempPoint Parse(string s) { string[] a = s.Split('\t'); DateTime t; if (a.Length < 7 || !DateTime.TryParseExact(a[0], "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t)) return null; return new TempPoint { At = t, Cpu = P(a[1]), CpuMax = P(a[2]), Gpu = P(a[3]), GpuMax = P(a[4]), CpuLoad = P(a[5]), GpuLoad = P(a[6]) }; }

        /// Called every few seconds; a finished ten minutes goes into the file as one line
        public static void Add(TempPoint p)
        {
            if (double.IsNaN(p.Cpu) && double.IsNaN(p.Gpu)) return;
            lock (gate) { if (open.Count > 0 && Slot(open[0].At) != Slot(p.At)) Flush(); open.Add(p); }
        }
        public static void Flush()
        {
            lock (gate)
            {
                if (open.Count == 0) return; string line = Line(Sum(open)); open.Clear();
                try
                {
                    Directory.CreateDirectory(Settings.Dir);
                    if (!pruned && File.Exists(File_)) { pruned = true; DateTime old = DateTime.UtcNow.AddDays(-Days); string[] all = File.ReadAllLines(File_), keep = all.Where(x => { TempPoint p = Parse(x); return p != null && p.At > old; }).ToArray(); if (keep.Length < all.Length) File.WriteAllLines(File_, keep); }
                    File.AppendAllText(File_, line + Environment.NewLine);
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        public static List<TempPoint> Read()
        {
            lock (gate) { List<TempPoint> r = new List<TempPoint>(); try { if (File.Exists(File_)) r = File.ReadAllLines(File_).Select(Parse).Where(x => x != null).ToList(); } catch (IOException) { } if (open.Count > 0) r.Add(Sum(open)); return r; }
        }
        /// Compares the last week with the weeks before at the same load. Null if it did not get clearly warmer or there is too little to compare.
        public static string Trend(List<TempPoint> l, DateTime now)
        {
            DateTime week = now.AddDays(-7), old = now.AddDays(-14); List<string> r = new List<string>();
            Action<string, Func<TempPoint, double>, Func<TempPoint, double>> part = (name, temp, load) =>
            {
                List<double> a = l.Where(x => x.At > week && load(x) >= 40 && !double.IsNaN(temp(x))).Select(temp).ToList(), b = l.Where(x => x.At < old && load(x) >= 40 && !double.IsNaN(temp(x))).Select(temp).ToList();
                if (a.Count >= 6 && b.Count >= 6 && a.Average() - b.Average() >= 6) r.Add(string.Format(L.T("th_warmer"), L.T(name), (a.Average() - b.Average()).ToString("0"), b.Average().ToString("0"), a.Average().ToString("0")));
            };
            part("cpu", x => x.Cpu, x => x.CpuLoad); part("s_gpu", x => x.Gpu, x => x.GpuLoad); return r.Count == 0 ? null : string.Join(" ", r) + " " + L.T("th_dust");
        }
    }

    /// Two temperature lines over time, with the values under the mouse
    public class HeatChart : FrameworkElement
    {
        internal List<TempPoint> Points = new List<TempPoint>(); internal DateTime From, To; double mouse = -1; const int Bins = 144;
        internal class Bin { public DateTime At; public double Cpu = double.NaN, Gpu = double.NaN, CpuMax = double.NaN, GpuMax = double.NaN; }
        internal Bin[] Values = new Bin[0];
        internal void Set(List<TempPoint> p, DateTime from, DateTime to)
        {
            Points = p; From = from; To = to; double step = (to - from).TotalMinutes / Bins; Values = Enumerable.Range(0, Bins).Select(i => new Bin { At = from.AddMinutes((i + 0.5) * step) }).ToArray();
            foreach (IGrouping<int, TempPoint> g in p.Where(x => x.At >= from && x.At < to).GroupBy(x => Math.Min(Bins - 1, (int)((x.At - from).TotalMinutes / step))))
            { Bin b = Values[g.Key]; Func<Func<TempPoint, double>, bool, double> f = (v, max) => { List<double> l = g.Select(v).Where(x => !double.IsNaN(x)).ToList(); return l.Count == 0 ? double.NaN : max ? l.Max() : l.Average(); }; b.Cpu = f(x => x.Cpu, false); b.Gpu = f(x => x.Gpu, false); b.CpuMax = f(x => x.CpuMax, true); b.GpuMax = f(x => x.GpuMax, true); }
            InvalidateVisual();
        }
        protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e) { mouse = e.GetPosition(this).X; InvalidateVisual(); }
        protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e) { mouse = -1; Bubble.Hide(); InvalidateVisual(); }
        FormattedText Text(string s) { return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, (Brush)FindResource("Muted"), 1.0); }
        internal static readonly Color CpuColor = Color.FromRgb(58, 160, 230), GpuColor = Color.FromRgb(255, 159, 90);
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); if (w < 60 || h < 60 || Values.Length == 0) return; const double left = 34, bottom = 20; double pw = w - left - 6, ph = h - bottom - 8;
            const double lo = 20, hi = 100; Func<double, double> y = v => 8 + ph * (1 - (Math.Max(lo, Math.Min(hi, v)) - lo) / (hi - lo)); Func<int, double> x = i => left + pw * (i + 0.5) / Bins; Pen grid = new Pen((Brush)FindResource("Edge"), 1);
            for (int v = 20; v <= 100; v += 20) { d.DrawLine(grid, new Point(left, y(v)), new Point(w - 6, y(v))); FormattedText t = Text(v + "°"); d.DrawText(t, new Point(left - t.Width - 7, y(v) - t.Height / 2)); }
            bool day = (To - From).TotalHours <= 25; for (int i = 0; i < 6; i++) { int b = Bins * i / 6 + Bins / 12; FormattedText t = Text(Values[b].At.ToLocalTime().ToString(day ? "HH:mm" : "d MMM")); d.DrawText(t, new Point(x(b) - t.Width / 2, h - t.Height)); }
            Action<Func<Bin, double>, Color> line = (f, c) =>
            {
                Pen p = new Pen(new SolidColorBrush(c), 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; StreamGeometry g = new StreamGeometry(); int last = -9;
                using (StreamGeometryContext s = g.Open()) for (int i = 0; i < Values.Length; i++) { double v = f(Values[i]); if (double.IsNaN(v)) continue; Point at = new Point(x(i), y(v)); if (i - last > 3) { s.BeginFigure(at, false, false); s.LineTo(new Point(at.X + 0.5, at.Y), true, true); } else s.LineTo(at, true, true); last = i; } // gaps stay gaps: the PC or Khub was off
                d.DrawGeometry(null, p, g);
            };
            line(b => b.Cpu, CpuColor); line(b => b.Gpu, GpuColor); if (mouse < left) { if (mouse >= 0) Bubble.Hide(); return; }
            int k = Math.Max(0, Math.Min(Bins - 1, (int)((mouse - left) / pw * Bins))); Bin n = Values[k]; if (double.IsNaN(n.Cpu) && double.IsNaN(n.Gpu)) { Bubble.Hide(); return; }
            d.DrawLine(new Pen((Brush)FindResource("Muted"), 1) { DashStyle = DashStyles.Dot }, new Point(x(k), 8), new Point(x(k), 8 + ph)); Bubble.Show(this, Label(n, day), new Point(x(k), 46));
        }
        internal static string Label(Bin b, bool day) { Func<string, double, double, string> f = (k, a, m) => double.IsNaN(a) ? "" : "\n" + L.T(k) + " " + a.ToString("0") + " °C" + (m > a + 1 ? " (" + L.T("sn_max").ToLower() + " " + m.ToString("0") + ")" : ""); return b.At.ToLocalTime().ToString(day ? "HH:mm" : "d MMM HH:mm") + f("cpu", b.Cpu, b.CpuMax) + f("s_gpu", b.Gpu, b.GpuMax); }
    }

    /// The temperature as a number next to the clock
    internal class TrayTemp : IDisposable
    {
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        readonly System.Windows.Forms.NotifyIcon icon = new System.Windows.Forms.NotifyIcon(); IntPtr handle; string shown = "";
        public TrayTemp(Action click) { icon.MouseClick += (s, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left) click(); }; }
        internal static System.Drawing.Bitmap Draw(string text, double temp, bool lightBar)
        {
            System.Drawing.Bitmap b = new System.Drawing.Bitmap(32, 32); System.Drawing.Color c = temp >= 90 ? System.Drawing.Color.FromArgb(255, 99, 88) : temp >= 80 ? System.Drawing.Color.FromArgb(240, 160, 50) : lightBar ? System.Drawing.Color.FromArgb(60, 40, 170) : System.Drawing.Color.White;
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(b)) using (System.Drawing.Font f = new System.Drawing.Font("Segoe UI", text.Length > 2 ? 17 : 23, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Pixel)) using (System.Drawing.SolidBrush s = new System.Drawing.SolidBrush(c))
            { g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; System.Drawing.SizeF z = g.MeasureString(text, f, 100, System.Drawing.StringFormat.GenericTypographic); g.DrawString(text, f, s, (32 - z.Width) / 2, (32 - z.Height) / 2, System.Drawing.StringFormat.GenericTypographic); }
            return b;
        }
        static bool LightBar { get { try { using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return Convert.ToInt32(k.GetValue("SystemUsesLightTheme", 0)) == 1; } catch { return false; } } }
        public void Show(double temp, string tip)
        {
            string t = temp > 0 ? temp.ToString("0") : "–"; icon.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            if (t != shown) { shown = t; IntPtr old = handle; using (System.Drawing.Bitmap b = Draw(t, temp, LightBar)) handle = b.GetHicon(); icon.Icon = System.Drawing.Icon.FromHandle(handle); if (old != IntPtr.Zero) DestroyIcon(old); } icon.Visible = true;
        }
        public void Dispose() { icon.Visible = false; icon.Dispose(); if (handle != IntPtr.Zero) DestroyIcon(handle); handle = IntPtr.Zero; }
    }

    internal partial class MainWindow
    {
        TrayTemp trayTemp; System.Windows.Threading.DispatcherTimer heatTimer; bool heatBusy; DateTime heatLogged; HeatChart chart;
        void InitHeat()
        {
            chart = F<HeatChart>("EChart"); foreach (string n in new string[] { "EDay", "EWeek", "EMonth" }) F<RadioButton>(n).Checked += delegate { LoadHeat(); };
            ComboBox c = Cmb("PTemp"); foreach (string k in new string[] { "tt_off", "tt_gpu", "tt_cpu" }) c.Items.Add(L.T(k)); c.SelectedIndex = Math.Max(0, Math.Min(2, Settings.Int("tr_temp", 0))); c.SelectionChanged += delegate { Settings.Set("tr_temp", c.SelectedIndex); Settings.Save(); if (c.SelectedIndex == 2 && !CpuTemp.Active) SetupTemp(); HeatTick(); };
            heatTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; heatTimer.Tick += delegate { HeatTick(); }; if (!TestMode) heatTimer.Start();
            Window.Closed += delegate { heatTimer.Stop(); TempLog.Flush(); if (trayTemp != null) trayTemp.Dispose(); trayTemp = null; };
        }
        async void HeatTick()
        {
            if (TestMode || heatBusy) return; int want = Settings.Int("tr_temp", 0); bool log = Opt("heatlog", true) && (DateTime.UtcNow - heatLogged).TotalSeconds >= 20; if (want == 0 && trayTemp != null) { trayTemp.Dispose(); trayTemp = null; } if (want == 0 && !log) return;
            heatBusy = true; try
            {
                double gpu = 0, cpu = 0, load = 0, gl = 0; await Task.Run(() => { gpu = SensorHub.GpuTempOnly(); gl = SensorHub.GpuLoad; List<double> t = SensorHub.CpuTemps(); cpu = t.Count > 0 ? t[0] : 0; load = CpuShare(); });
                if (log) { heatLogged = DateTime.UtcNow; TempLog.Add(new TempPoint { At = DateTime.UtcNow, Cpu = cpu > 0 ? cpu : double.NaN, Gpu = gpu > 0 ? gpu : double.NaN, CpuLoad = load, GpuLoad = gl }); }
                if (want > 0 && !Exiting) { if (trayTemp == null) trayTemp = new TrayTemp(() => { Reveal(); Go(12); }); trayTemp.Show(want == 1 ? gpu : cpu, "Khub · " + (cpu > 0 ? L.T("cpu") + " " + cpu.ToString("0") + " °C · " : "") + L.T("s_gpu") + " " + (gpu > 0 ? gpu.ToString("0") + " °C" : "–")); }
            }
            catch (Exception e) { CrashLog.Write(e, "heat"); }
            finally { heatBusy = false; }
        }
        // Own reading, because the meters measure between their own calls
        static long oldIdle, oldKernel, oldUser; static double CpuShare() { long i, k, u; Native.GetSystemTimes(out i, out k, out u); long di = i - oldIdle, dt = k - oldKernel + u - oldUser; bool first = oldKernel == 0; oldIdle = i; oldKernel = k; oldUser = u; return first || dt <= 0 ? double.NaN : Math.Max(0, Math.Min(100, 100.0 * (dt - di) / dt)); }
        void LoadHeat() { if (Demo) return; List<TempPoint> p = TempLog.Read(); ShowHeat(p, DateTime.UtcNow); }
        internal void ShowHeat(List<TempPoint> p, DateTime now)
        {
            int days = Checked("EWeek") ? 7 : Checked("EMonth") ? 30 : 1; DateTime from = now.AddDays(-days); chart.Set(p, from, now); List<TempPoint> l = p.Where(x => x.At >= from).ToList(); Show_("EEmpty", l.Count == 0);
            Func<Func<TempPoint, double>, bool, string> f = (v, max) => { List<double> a = l.Select(v).Where(x => !double.IsNaN(x)).ToList(); return a.Count == 0 ? "—" : (max ? a.Max() : a.Average()).ToString("0") + " °C"; };
            Txt("ECpuA").Text = f(x => x.Cpu, false); Txt("ECpuM").Text = Fmt("th_max", f(x => x.CpuMax, true)); Txt("EGpuA").Text = f(x => x.Gpu, false); Txt("EGpuM").Text = Fmt("th_max", f(x => x.GpuMax, true)); string t = TempLog.Trend(p, now); Txt("ETrend").Text = t ?? L.T(p.Count > 0 && p[0].At < now.AddDays(-15) ? "th_same" : "th_wait");
        }
    }
}
