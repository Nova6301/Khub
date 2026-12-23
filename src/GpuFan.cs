using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Khub
{
    /// One fan curve: five points of temperature and fan speed in percent
    internal class FanCurve
    {
        public int[] Temp = new int[5], Speed = new int[5];
        public static FanCurve Fixed(int pct) { return new FanCurve { Temp = new int[] { 30, 45, 60, 75, 90 }, Speed = Enumerable.Repeat(pct, 5).ToArray() }; }
        /// The built-in modes: quiet stays slow longer, performance cools early
        public static FanCurve Mode(string m)
        {
            switch (m)
            {
                case "quiet": return new FanCurve { Temp = new int[] { 40, 55, 65, 75, 85 }, Speed = new int[] { 20, 25, 35, 55, 80 } };
                case "perf": return new FanCurve { Temp = new int[] { 30, 45, 55, 65, 75 }, Speed = new int[] { 35, 50, 65, 85, 100 } };
                default: return new FanCurve { Temp = new int[] { 35, 50, 60, 70, 80 }, Speed = new int[] { 25, 35, 50, 70, 90 } }; // balanced
            }
        }
        /// Keeps a curve inside what the card allows: rising temperatures and speeds, within limits
        public FanCurve Clamp(int tMin, int tMax, int sMin, int sMax)
        {
            FanCurve c = new FanCurve(); for (int i = 0; i < 5; i++) { c.Temp[i] = Math.Max(tMin, Math.Min(tMax, Temp[i])); c.Speed[i] = Math.Max(sMin, Math.Min(sMax, Speed[i])); if (i > 0) { c.Temp[i] = Math.Max(c.Temp[i], Math.Min(tMax, c.Temp[i - 1] + 1)); c.Speed[i] = Math.Max(c.Speed[i], c.Speed[i - 1]); } }
            return c;
        }
        /// Fan speed this curve asks for at a temperature
        public double At(double t) { if (t <= Temp[0]) return Speed[0]; for (int i = 1; i < 5; i++) if (t <= Temp[i]) return Speed[i - 1] + (Speed[i] - Speed[i - 1]) * (t - Temp[i - 1]) / Math.Max(1, Temp[i] - Temp[i - 1]); return Speed[4]; }
    }

    /// AMD Radeon fans through the driver's Overdrive 8, the same settings Adrenalin's fan tuning writes
    internal static class AmdFan
    {
        [DllImport("atiadlxx.dll")] static extern int ADL2_Overdrive8_Setting_Set(IntPtr ctx, int adapter, IntPtr set, IntPtr current);
        [DllImport("atiadlxx.dll")] static extern int ADL2_Overdrive8_Init_Setting_Get(IntPtr ctx, int adapter, IntPtr init);
        [DllImport("atiadlxx.dll")] static extern int ADL2_Overdrive8_Current_Setting_Get(IntPtr ctx, int adapter, IntPtr cur);
        public const int ZeroRpm = 15, CurveTemp1 = 19; // the curve: temperature n is 19 + 2n, speed n is 20 + 2n
        public class Feature { public int Id, Default, Min, Max, Now; }
        /// The driver's whole tuning table: for each setting its range, its default and what is set now
        public static List<Feature> Read(out int caps) { int c = 0; List<Feature> r = new List<Feature>(); DriverGuard.Run(() => { r = ReadNow(out c); return true; }, Adl.Reset); caps = c; return r; }
        static List<Feature> ReadNow(out int caps)
        {
            caps = 0; List<Feature> r = new List<Feature>(); IntPtr ctx; int adapter; if (!Adl.Handle(out ctx, out adapter)) return r; const int room = 128;
            IntPtr init = Marshal.AllocHGlobal(8 + room * 16), cur = Marshal.AllocHGlobal(4 + room * 4);
            try
            {
                for (int i = 0; i < 8 + room * 16; i += 4) Marshal.WriteInt32(init, i, 0); for (int i = 0; i < 4 + room * 4; i += 4) Marshal.WriteInt32(cur, i, 0); Marshal.WriteInt32(init, 0, room); Marshal.WriteInt32(cur, 0, room);
                if (ADL2_Overdrive8_Init_Setting_Get(ctx, adapter, init) != 0) return r; int n = Math.Min(room, Marshal.ReadInt32(init, 0)); caps = Marshal.ReadInt32(init, 4); Marshal.WriteInt32(cur, 0, n); bool now = ADL2_Overdrive8_Current_Setting_Get(ctx, adapter, cur) == 0;
                for (int i = 0; i < n; i++) { int at = 8 + i * 16; r.Add(new Feature { Id = Marshal.ReadInt32(init, at), Min = Marshal.ReadInt32(init, at + 4), Max = Marshal.ReadInt32(init, at + 8), Default = Marshal.ReadInt32(init, at + 12), Now = now ? Marshal.ReadInt32(cur, 4 + i * 4) : 0 }); }
            }
            catch (EntryPointNotFoundException) { } catch (DllNotFoundException) { }
            finally { Marshal.FreeHGlobal(init); Marshal.FreeHGlobal(cur); }
            return r;
        }
        /// True if this card takes a fan curve
        public static bool Can(List<Feature> f) { return f.Count > CurveTemp1 + 9 && Enumerable.Range(0, 10).All(i => f[CurveTemp1 + i].Max > f[CurveTemp1 + i].Min); }
        /// Writes the given features; reset puts them back to the card's own values
        static bool Set(Dictionary<int, int> values, bool reset, int count) { return DriverGuard.Run(() => SetNow(values, reset, count), Adl.Reset); }
        static bool SetNow(Dictionary<int, int> values, bool reset, int count)
        {
            IntPtr ctx; int adapter; if (!Adl.Handle(out ctx, out adapter)) return false; int size = 4 + count * 12; IntPtr set = Marshal.AllocHGlobal(size), cur = Marshal.AllocHGlobal(4 + count * 4);
            try
            {
                for (int i = 0; i < size; i += 4) Marshal.WriteInt32(set, i, 0); for (int i = 0; i < 4 + count * 4; i += 4) Marshal.WriteInt32(cur, i, 0); Marshal.WriteInt32(set, 0, count); Marshal.WriteInt32(cur, 0, count);
                foreach (KeyValuePair<int, int> v in values) { int at = 4 + v.Key * 12; Marshal.WriteInt32(set, at, v.Value); Marshal.WriteInt32(set, at + 4, 1); Marshal.WriteInt32(set, at + 8, reset ? 1 : 0); }
                return ADL2_Overdrive8_Setting_Set(ctx, adapter, set, cur) == 0;
            }
            finally { Marshal.FreeHGlobal(set); Marshal.FreeHGlobal(cur); }
        }
        public static bool Apply(FanCurve c)
        {
            int caps; List<Feature> f = Read(out caps); if (!Can(f)) return false; Feature t0 = f[CurveTemp1], s0 = f[CurveTemp1 + 1]; FanCurve k = c.Clamp(t0.Min, t0.Max, s0.Min, s0.Max);
            Dictionary<int, int> v = new Dictionary<int, int>(); for (int i = 0; i < 5; i++) { v[CurveTemp1 + 2 * i] = k.Temp[i]; v[CurveTemp1 + 1 + 2 * i] = k.Speed[i]; } if (f.Count > ZeroRpm && f[ZeroRpm].Max > f[ZeroRpm].Min) v[ZeroRpm] = 0; // a set speed must not stop the fan
            return Set(v, false, f.Count);
        }
        public static bool Auto()
        {
            int caps; List<Feature> f = Read(out caps); if (!Can(f)) return false; Dictionary<int, int> v = new Dictionary<int, int>(); for (int i = 0; i < 10; i++) v[CurveTemp1 + i] = f[CurveTemp1 + i].Default; if (f.Count > ZeroRpm) v[ZeroRpm] = f[ZeroRpm].Default; if (!Set(v, true, f.Count)) return false;
            // Some drivers accept the reset and still keep the curve: then the card's own values are written
            System.Threading.Thread.Sleep(600); List<Feature> now = Read(out caps); bool stuck = now.Count == f.Count && v.Any(k => k.Key != ZeroRpm && f[k.Key].Now != k.Value) && v.All(k => k.Key == ZeroRpm || now[k.Key].Now == f[k.Key].Now); return !stuck || Set(v, false, f.Count);
        }
        public static FanCurve Current()
        {
            int caps; List<Feature> f = Read(out caps); if (!Can(f)) return null; FanCurve c = new FanCurve(); for (int i = 0; i < 5; i++) { c.Temp[i] = f[CurveTemp1 + 2 * i].Now; c.Speed[i] = f[CurveTemp1 + 1 + 2 * i].Now; } return c;
        }
    }

    /// NVIDIA fans: the driver's fan cooler calls that MSI Afterburner also uses (RTX 30 series and newer).
    /// NVIDIA only takes a speed, so Khub follows the curve itself while it runs.
    internal static class NvFan
    {
        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr Query(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DInit();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DEnum([Out] IntPtr[] gpus, out int count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DControl(IntPtr gpu, IntPtr data);
        static DControl getControl, setControl; static IntPtr gpu; static bool tried, off; const int Items = 32, Item = 44, Size = 44 + Items * Item; // version, reserved, count, 8 reserved, then 32 coolers of id, level, mode and 8 reserved
        static T Get<T>(uint id) where T : class { IntPtr p = Query(id); return p == IntPtr.Zero ? null : (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T)); }
        internal static bool Ready()
        {
            if (tried) return !off; tried = true; off = true;
            try
            {
                DInit init = Get<DInit>(0x0150E828); DEnum en = Get<DEnum>(0xE5AC921F); getControl = Get<DControl>(0x814B209F); setControl = Get<DControl>(0xA58971A5); if (init == null || en == null || getControl == null || setControl == null || init() != 0) return false;
                IntPtr[] l = new IntPtr[64]; int n; if (en(l, out n) != 0 || n < 1) return false; gpu = l[0]; int c; if (Read(out c) == null || c < 1) return false; off = false; return true;
            }
            catch (DllNotFoundException) { return false; } catch (EntryPointNotFoundException) { return false; } catch (BadImageFormatException) { return false; }
        }
        static IntPtr Read(out int count)
        {
            count = 0; IntPtr b = Marshal.AllocHGlobal(Size); for (int i = 0; i < Size; i += 4) Marshal.WriteInt32(b, i, 0); Marshal.WriteInt32(b, 0, Size | (1 << 16));
            if (getControl(gpu, b) != 0) { Marshal.FreeHGlobal(b); return IntPtr.Zero; } count = Math.Min(Items, Marshal.ReadInt32(b, 8)); return b;
        }
        /// percent 0 hands the fans back to the card
        public static bool Set(int percent) { return DriverGuard.Run(() => SetNow(percent), () => { tried = false; off = false; }); }
        static bool SetNow(int percent)
        {
            if (!Ready()) return false; int n; IntPtr b = Read(out n); if (b == IntPtr.Zero) return false;
            try { for (int i = 0; i < n; i++) { int at = 44 + i * Item; Marshal.WriteInt32(b, at + 4, Math.Max(0, Math.Min(100, percent))); Marshal.WriteInt32(b, at + 8, percent > 0 ? 1 : 0); } if (setControl(gpu, b) != 0) return false; if (percent > 0) return true; } catch (AccessViolationException) { off = true; return false; } finally { Marshal.FreeHGlobal(b); }
            b = Read(out n); if (b == IntPtr.Zero) return true; // asked for automatic: did the card really take it?
            try { for (int i = 0; i < n; i++) if (Marshal.ReadInt32(b, 44 + i * Item + 8) != 0) return false; return true; }
            catch (AccessViolationException) { off = true; return false; }
            finally { Marshal.FreeHGlobal(b); }
        }
    }

    /// Fan modes for the graphics card, with the rules that keep it safe
    internal static class GpuFanControl
    {
        public static readonly string[] Modes = { "auto", "quiet", "balanced", "perf", "fixed" };
        /// Every curve ends at full speed by 85 °C, and a fixed speed is never below 30%
        public static FanCurve Curve(string mode, int pct)
        {
            FanCurve c = mode == "fixed" ? new FanCurve { Temp = new int[] { 30, 45, 60, 75, 85 }, Speed = new int[] { 0, 0, 0, 0, 100 } } : FanCurve.Mode(mode);
            if (mode == "fixed") { int p = Math.Max(30, Math.Min(100, pct)); for (int i = 0; i < 4; i++) c.Speed[i] = p; }
            c.Temp[4] = Math.Min(c.Temp[4], 85); c.Speed[4] = 100; return c;
        }
        public static string Kind { get { int caps; return AmdFan.Can(AmdFan.Read(out caps)) ? "amd" : NvFan.Ready() ? "nvidia" : null; } }
        /// AMD keeps the curve in the card; NVIDIA gets a speed now and again from Tick
        public static bool Apply(string kind, string mode, int pct, double temp) { lock (gate) return (!Closed || mode == "auto") && Write(kind, mode, pct, temp); }
        static readonly object gate = new object(); internal static volatile bool Closed; internal static Func<string, string, int, double, bool> Write = Real; // replaced in tests
        static bool Real(string kind, string mode, int pct, double temp)
        {
            if (kind == "amd") return mode == "auto" ? AmdFan.Auto() : AmdFan.Apply(Curve(mode, pct));
            if (kind == "nvidia") return mode == "auto" ? NvFan.Set(0) : double.IsNaN(temp) || temp <= 0 ? NvFan.Set(0) : NvFan.Set((int)Math.Round(Curve(mode, pct).At(temp)));
            return false;
        }
    }

    /// The fan curve with the card's temperature and fan speed now
    public class FanGraph : System.Windows.FrameworkElement
    {
        internal FanCurve Curve; internal double Temp = double.NaN, Speed = double.NaN; internal bool Auto;
        System.Windows.Media.FormattedText Text(string s) { return new System.Windows.Media.FormattedText(s, System.Globalization.CultureInfo.CurrentCulture, System.Windows.FlowDirection.LeftToRight, new System.Windows.Media.Typeface("Segoe UI"), 11, (System.Windows.Media.Brush)FindResource("Muted"), 1.0); }
        protected override void OnRender(System.Windows.Media.DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 80 || h < 60) return; const double l = 40, b = 22, t = 8; double pw = w - l - 10, ph = h - b - t; System.Windows.Media.Pen grid = new System.Windows.Media.Pen((System.Windows.Media.Brush)FindResource("Edge"), 1);
            Func<double, double> x = v => l + pw * (Math.Max(20, Math.Min(100, v)) - 20) / 80, y = v => t + ph * (1 - Math.Max(0, Math.Min(100, v)) / 100);
            for (int v = 0; v <= 100; v += 25) { d.DrawLine(grid, new System.Windows.Point(l, y(v)), new System.Windows.Point(w - 10, y(v))); System.Windows.Media.FormattedText k = Text(L.Pct(v)); d.DrawText(k, new System.Windows.Point(l - k.Width - 6, y(v) - k.Height / 2)); }
            for (int v = 20; v <= 100; v += 20) { System.Windows.Media.FormattedText k = Text(v + " °C"); d.DrawText(k, new System.Windows.Point(x(v) - k.Width / 2, h - k.Height)); }
            if (Curve != null && !Auto)
            {
                System.Windows.Media.Color a = ((System.Windows.Media.SolidColorBrush)FindResource("Accent")).Color; System.Windows.Media.StreamGeometry g = new System.Windows.Media.StreamGeometry(), area = new System.Windows.Media.StreamGeometry();
                using (System.Windows.Media.StreamGeometryContext s = g.Open()) { s.BeginFigure(new System.Windows.Point(x(20), y(Curve.Speed[0])), false, false); for (int i = 0; i < 5; i++) s.LineTo(new System.Windows.Point(x(Curve.Temp[i]), y(Curve.Speed[i])), true, true); s.LineTo(new System.Windows.Point(x(100), y(Curve.Speed[4])), true, true); }
                using (System.Windows.Media.StreamGeometryContext s = area.Open()) { s.BeginFigure(new System.Windows.Point(x(20), y(0)), true, true); s.LineTo(new System.Windows.Point(x(20), y(Curve.Speed[0])), false, false); for (int i = 0; i < 5; i++) s.LineTo(new System.Windows.Point(x(Curve.Temp[i]), y(Curve.Speed[i])), false, false); s.LineTo(new System.Windows.Point(x(100), y(Curve.Speed[4])), false, false); s.LineTo(new System.Windows.Point(x(100), y(0)), false, false); }
                d.DrawGeometry(new System.Windows.Media.LinearGradientBrush(System.Windows.Media.Color.FromArgb(80, a.R, a.G, a.B), System.Windows.Media.Color.FromArgb(0, a.R, a.G, a.B), 90), null, area); d.DrawGeometry(null, new System.Windows.Media.Pen((System.Windows.Media.Brush)FindResource("AccentText"), 2.2) { LineJoin = System.Windows.Media.PenLineJoin.Round }, g);
                for (int i = 0; i < 5; i++) d.DrawEllipse((System.Windows.Media.Brush)FindResource("Panel"), new System.Windows.Media.Pen((System.Windows.Media.Brush)FindResource("AccentText"), 2), new System.Windows.Point(x(Curve.Temp[i]), y(Curve.Speed[i])), 4, 4);
            }
            if (!double.IsNaN(Temp) && Temp > 0) { double sp = !double.IsNaN(Speed) ? Speed : Curve != null && !Auto ? Curve.At(Temp) : double.NaN; d.DrawLine(new System.Windows.Media.Pen((System.Windows.Media.Brush)FindResource("Muted"), 1) { DashStyle = System.Windows.Media.DashStyles.Dot }, new System.Windows.Point(x(Temp), t), new System.Windows.Point(x(Temp), t + ph)); if (!double.IsNaN(sp)) d.DrawEllipse(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(53, 208, 168)), null, new System.Windows.Point(x(Temp), y(sp)), 6, 6); }
        }
    }

    internal partial class MainWindow
    {
        internal string fanKind; bool fanReady, fanBusy, fanWant, fanFailed; System.Windows.Threading.DispatcherTimer fanTimer;
        string FanMode { get { string m = Settings.Get("fan_mode", "auto"); return GpuFanControl.Modes.Contains(m) ? m : "auto"; } }
        void InitFan()
        {
            foreach (string m in GpuFanControl.Modes) { string k = m; System.Windows.Controls.RadioButton r = F<System.Windows.Controls.RadioButton>("FnM_" + m); r.IsChecked = FanMode == m; r.Checked += delegate { if (!fanReady) return; Settings.Set("fan_mode", k); Settings.Save(); FanShow(); FanApply(); }; r.PreviewMouseLeftButtonUp += delegate { if (fanReady && r.IsChecked == true) FanApply(); }; } // pressing the chosen mode once more sends it again
            System.Windows.Controls.Slider s = F<System.Windows.Controls.Slider>("FnPct"); s.Value = Math.Max(30, Settings.Int("fan_pct", 60)); s.ValueChanged += delegate { Txt("FnPctT").Text = L.Pct(s.Value.ToString("0")); if (!fanReady) return; Settings.Set("fan_pct", (int)s.Value); FanShow(); }; s.PreviewMouseUp += delegate { Settings.Save(); FanApply(); }; s.PreviewKeyUp += delegate { Settings.Save(); FanApply(); };
            Txt("FnPctT").Text = L.Pct(s.Value.ToString("0")); Switch("FnBack", Opt("fan_back", true), v => Settings.Set("fan_back", v ? 1 : 0));
            fanTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; fanTimer.Tick += delegate { FanTick(); }; if (TestMode) { fanKind = GpuFanControl.Kind; fanReady = true; FanShow(); return; } // tests only look; a saved fan mode is not applied
            System.Threading.Tasks.Task.Run(() => GpuFanControl.Kind).ContinueWith(t => Window.Dispatcher.BeginInvoke((Action)(() => { fanKind = t.Result; fanReady = true; FanShow(); if (FanMode != "auto") { FanApply(); fanTimer.Start(); } else if (Settings.Get("fan_mode", null) != null && Settings.Int("fan_set", 1) != 0) FanApply(); }))); // the last run could not hand the fan back
        }
        void LoadFan() { if (!fanReady && !Demo) return; FanShow(); if (!TestMode) fanTimer.Start(); FanTick(); }
        void FanShow()
        {
            string m = FanMode; Show_("FnNone", fanReady && fanKind == null); Show_("FnBox", fanKind != null || Demo); Show_("FnPctBox", m == "fixed"); FanGraph g = F<FanGraph>("FnGraph"); g.Auto = m == "auto"; g.Curve = GpuFanControl.Curve(m, (int)F<System.Windows.Controls.Slider>("FnPct").Value); g.InvalidateVisual();
            Txt("FnModeT").Text = L.T("fn_d_" + m); Txt("FnKind").Text = fanKind == "nvidia" ? L.T("fn_nvidia") : fanKind == "amd" ? L.T("fn_amd") : "";
        }
        async void FanApply()
        {
            if (fanKind == null) return; fanWant = true; if (fanBusy) return; fanBusy = true; string m = FanMode; bool ok = false; // a wish that comes while the card is busy is carried out right after
            try
            {
                for (int again = 0; fanWant || !ok && m == "auto" && again < 3; again++)
                {
                    if (fanWant) again = 0; else await System.Threading.Tasks.Task.Delay(400); fanWant = false; m = FanMode; string k = m; int p = (int)F<System.Windows.Controls.Slider>("FnPct").Value; double t = SensorHub.GpuTemp;
                    if (k != "auto") { Settings.Set("fan_set", 1); Settings.Save(); } ok = await System.Threading.Tasks.Task.Run(() => GpuFanControl.Apply(fanKind, k, p, t));
                }
                if (ok && m == "auto") { Settings.Set("fan_set", 0); Settings.Save(); }
            }
            catch (Exception e) { CrashLog.Write(e, "fan"); } finally { fanBusy = false; }
            fanFailed = !ok; Txt("FnState").Text = ok ? "" : L.T("fn_fail"); if (m == "auto") { if (!pages[27].IsVisible) fanTimer.Stop(); } else fanTimer.Start();
        }
        /// Shows the values on the page; NVIDIA also gets its next speed here
        async void FanTick()
        {
            if (fanBusy || Demo) return; bool shown = pages[27].IsVisible; if (!shown && (FanMode == "auto" || fanKind != "nvidia")) { if (FanMode == "auto" || fanKind == "amd") fanTimer.Stop(); return; }
            fanBusy = true; HwSample s = null; try { s = await System.Threading.Tasks.Task.Run(() => SensorHub.Fast(new HwSample(), true)); if (fanKind == "nvidia" && FanMode != "auto") { string m = FanMode; int p = (int)F<System.Windows.Controls.Slider>("FnPct").Value; double t = s.GpuTemp; await System.Threading.Tasks.Task.Run(() => GpuFanControl.Apply("nvidia", m, p, t)); } } catch (Exception e) { CrashLog.Write(e, "fan"); } finally { fanBusy = false; }
            if (fanWant) FanApply(); if (s == null || !shown) return; FanGraph g = F<FanGraph>("FnGraph"); g.Temp = s.GpuTemp; g.Speed = s.FanPercent ? s.GpuFan : double.NaN; g.InvalidateVisual();
            Txt("FnTemp").Text = double.IsNaN(s.GpuTemp) ? "—" : s.GpuTemp.ToString("0") + " °C"; Txt("FnSpeed").Text = double.IsNaN(s.GpuFan) ? "—" : s.FanPercent ? L.Pct(s.GpuFan.ToString("0")) : s.GpuFan.ToString("0") + " RPM"; if (!fanFailed) Txt("FnState").Text = "";
        }
        /// The card gets its own settings back when Khub closes, unless the user wants the curve kept
        void StopFan() { if (fanTimer != null) fanTimer.Stop(); GpuFanControl.Closed = true; if (fanKind != null && FanMode != "auto" && (Opt("fan_back", true) || fanKind == "nvidia")) try { if (GpuFanControl.Apply(fanKind, "auto", 0, double.NaN)) { Settings.Set("fan_set", 0); Settings.Save(); } } catch (Exception) { } }
    }
}
