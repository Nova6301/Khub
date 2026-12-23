using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Khub
{
    /// What the user chose; never changed after it is handed to the overlay thread
    internal class OverlayStyle
    {
        public bool Detailed = true; public double Scale = 1; public int Corner, Where, Back = 80, Rate = 200; public HashSet<string> On = new HashSet<string>();
        public static readonly string[] Values = { "fps", "low", "why", "gpu", "temp", "vram", "fan", "cpu", "core", "ctemp", "ram", "net", "watt", "clock", "time" }, Graphs = { "gft", "gfps", "ggpu", "gcpu", "gclk", "gtemp" }, Simple = { "fps", "low", "why", "cpu", "ctemp", "gpu", "temp", "ram", "watt" };
        public bool Has(string k) { return On.Contains(k); }
    }

    /// One reading of the hardware. Values this PC does not report stay NaN.
    internal class HwSample
    {
        public double T, CpuLoad = double.NaN, CpuTop = double.NaN, CpuMhz = double.NaN, CpuTemp = double.NaN, CoreTemp = double.NaN, CpuWatts = double.NaN, GpuLoad = double.NaN, GpuMhz = double.NaN, GpuTemp = double.NaN, GpuHot = double.NaN, GpuWatts = double.NaN, GpuFan = double.NaN, Vram = double.NaN, VramLoad = double.NaN, VramMhz = double.NaN, VramTemp = double.NaN, RamLoad = double.NaN, RamUsed = double.NaN, Down = double.NaN, Up = double.NaN; public bool FanPercent;
        public HwSample Copy() { return (HwSample)MemberwiseClone(); }
    }

    /// Everything one picture of the overlay needs
    internal class OverlayData
    {
        public FrameView Frames = new FrameView(); public HwSample[] Hardware = new HwSample[0]; public string Game = "", Why = "none"; public double Now; public DateTime Clock = DateTime.Now; public bool Still;
        public HwSample Last { get { return Hardware.Length > 0 ? Hardware[Hardware.Length - 1] : new HwSample(); } }
        public static double Time { get { return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency; } }
        /// Made-up values for the preview
        public static OverlayData Sample()
        {
            Random r = new Random(5); List<double> at = new List<double>(), rate = new List<double>(), rateAt = new List<double>(); double t = 0;
            while (t < 20) { t += 1 / (144 + 10 * Math.Sin(t * 0.9) + 14 * (r.NextDouble() - 0.5)) + (r.Next(420) == 0 ? 0.009 : 0); at.Add(t); }
            for (double x = 0.2; x < 20; x += 0.2) { rateAt.Add(x); rate.Add(144 + 10 * Math.Sin(x * 0.9) + 5 * (r.NextDouble() - 0.5)); }
            HwSample[] h = Enumerable.Range(0, 80).Select(i => new HwSample { T = i * 0.25, CpuLoad = 38 + 9 * Math.Sin(i / 7.0) + 5 * r.NextDouble(), CpuTop = 74, CpuMhz = 4850, CpuTemp = 64, CoreTemp = 71, CpuWatts = 78, GpuLoad = Math.Min(99, 93 + 5 * Math.Sin(i / 9.0) + 3 * r.NextDouble()), GpuMhz = 2480 + 60 * Math.Sin(i / 5.0) + 25 * r.NextDouble(), GpuTemp = 62 + 3 * Math.Sin(i / 25.0), GpuHot = 76, GpuWatts = 214, GpuFan = 1380, Vram = 8.4 * (1L << 30), VramLoad = 70, VramMhz = 2500, VramTemp = 72, RamLoad = 54, RamUsed = 17.3 * (1L << 30), Down = 1.4e6, Up = 1.2e5 }).ToArray();
            return new OverlayData { Frames = new FrameView { Fps = 144, Low = 112, Low01 = 87, Avg = 141, Ms = 6.9, Times = at.ToArray(), RateAt = rateAt.ToArray(), Rate = rate.ToArray(), Api = "DirectX" }, Hardware = h, Game = L.T("og_game"), Why = "gpu", Now = 20, Still = true, Clock = new DateTime(2026, 1, 1, 21, 45, 0) };
        }
    }

    /// Draws the overlay. Numbers and graphs are separate layers, so that the graphs can move smoothly while the numbers stay readable.
    internal class OverlayPanel : FrameworkElement
    {
        class Graph { public string Key; public Rect Area; public double Scale; }
        const double Span = 15, Delay = 0.4; // seconds shown; new points enter from the right edge instead of popping up
        static Brush B(byte a, byte r, byte g, byte b) { SolidColorBrush x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
        static readonly Brush White = B(255, 255, 255, 255), Dim = B(255, 158, 164, 178), Line = B(22, 255, 255, 255), Track = B(34, 255, 255, 255), Violet = B(255, 169, 158, 255), Teal = B(255, 74, 211, 178), Blue = B(255, 98, 172, 255), Amber = B(255, 240, 184, 92), Pink = B(255, 244, 128, 164), Red = B(255, 255, 107, 107);
        static readonly Typeface Normal = new Typeface("Segoe UI"), Bold = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        static readonly Pen Guide = Dash();
        static Pen Dash() { Pen p = new Pen(B(60, 255, 255, 255), 1) { DashStyle = new DashStyle(new double[] { 3, 4 }, 0) }; p.Freeze(); return p; }
        readonly DrawingVisual text = new DrawingVisual(), lines = new DrawingVisual(); List<Graph> graphs = new List<Graph>(); Size size; public int Texts; // values drawn last time
        public OverlayPanel() { AddVisualChild(text); AddVisualChild(lines); }
        protected override int VisualChildrenCount { get { return 2; } }
        protected override Visual GetVisualChild(int i) { return i == 0 ? text : lines; }
        protected override Size MeasureOverride(Size a) { return size; }

        static FormattedText T(string s, double px, Brush b, bool bold) { return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, bold ? Bold : Normal, px, b); }
        static bool Ok(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }
        static Brush Heat(double c, double limit) { return c >= limit ? Red : White; }

        public void Update(OverlayStyle s, OverlayData d)
        {
            double w, h; Texts = 0; List<Graph> old = graphs; graphs = new List<Graph>(); DrawingGroup g = new DrawingGroup();
            using (DrawingContext c = g.Open()) { if (s.Detailed) Detailed(c, s, d, out w, out h); else Simple(c, s, d, out w, out h); }
            foreach (Graph n in graphs) { Graph o = old.FirstOrDefault(x => x.Key == n.Key); if (o != null) n.Scale = o.Scale; }
            using (DrawingContext c = text.RenderOpen()) { c.PushTransform(new ScaleTransform(s.Scale, s.Scale)); c.DrawRoundedRectangle(B((byte)(255 * s.Back / 100), 11, 13, 18), null, new Rect(0, 0, w, h), 12, 12); c.DrawDrawing(g); c.Pop(); }
            lines.Transform = new ScaleTransform(s.Scale, s.Scale); Size z = new Size(Math.Ceiling(w * s.Scale), Math.Ceiling(h * s.Scale)); if (z != size) { size = z; InvalidateMeasure(); }
            Draw(d);
        }

        void Simple(DrawingContext c, OverlayStyle s, OverlayData d, out double w, out double h)
        {
            HwSample m = d.Last; double watts = (Ok(m.CpuWatts) ? m.CpuWatts : 0) + (Ok(m.GpuWatts) ? m.GpuWatts : 0); List<string[]> l = new List<string[]>();
            Action<string, double, string> add = (k, v, u) => { if (s.Has(k)) l.Add(new string[] { L.T("on_" + k), !Ok(v) || v <= 0 && u != "%" ? "—" : u == "%" ? L.Pct(v.ToString("0")) : v.ToString("0") + u }); };
            add("fps", d.Frames.Fps, ""); add("low", d.Frames.Low, ""); if (s.Has("why") && d.Why != "none") l.Add(new string[] { L.T("ov_why"), L.T("on_w_" + d.Why) }); add("cpu", m.CpuLoad, "%"); if (Ok(m.CpuTemp)) add("ctemp", m.CpuTemp, " °C"); add("gpu", m.GpuLoad, "%"); add("temp", m.GpuTemp, " °C"); add("ram", m.RamLoad, "%"); add("watt", watts, " W");
            double y = 8; w = 160;
            foreach (string[] r in l) { c.DrawText(T(r[0], 15, Violet, false), new Point(12, y)); FormattedText v = T(r[1], 15, White, true); c.DrawText(v, new Point(w - 12 - v.Width, y)); y += 20; Texts++; }
            h = y + 8;
        }

        void Detailed(DrawingContext c, OverlayStyle s, OverlayData d, out double w, out double h)
        {
            const double width = 336, pad = 14, right = width - pad, full = width - 2 * pad; w = width; double y = 12; FrameView f = d.Frames; HwSample m = d.Last;
            Action<string, double, Brush, double, double> end = (t, px, b, x, yy) => { FormattedText z = T(t, px, b, false); c.DrawText(z, new Point(x - z.Width, yy)); };
            // Number with a smaller unit, right aligned
            Action<double, string, string, double, double, Brush> val = (v, fmt, unit, x, yy, b) => { if (!Ok(v)) return; FormattedText n = T(v.ToString(fmt), 14, b, true), u = T(unit, 10.5, Dim, false); c.DrawText(u, new Point(x - u.Width, yy + 3.6)); c.DrawText(n, new Point(x - u.Width - 2 - n.Width, yy)); Texts++; };

            string clock = s.Has("time") ? d.Clock.ToString("HH:mm") : ""; if (f.Api != "") clock = f.Api + (clock == "" ? "" : "  ·  " + clock);
            FormattedText head = T(d.Game == "" ? "Khub" : d.Game, 12, Dim, true); head.MaxTextWidth = 170; head.MaxLineCount = 1; head.Trimming = TextTrimming.CharacterEllipsis;
            c.DrawEllipse(f.Fps > 0 ? Teal : Dim, null, new Point(pad + 3, y + 8.5), 3, 3); c.DrawText(head, new Point(pad + 12, y)); end(clock, 12, Dim, right, y); y += 22;
            if (s.Has("fps") || s.Has("low"))
            {
                if (s.Has("fps")) { FormattedText n = T(f.Fps > 0 ? f.Fps.ToString("0") : "—", 46, White, true), u = T("FPS", 13, Violet, true); c.DrawText(n, new Point(pad - 2, y - 10)); c.DrawText(u, new Point(pad + n.Width + 4, y + 26)); Texts++; }
                Action<string, double, string, string, double, double> stat = (k, v, fmt, unit, rx, yy) => { c.DrawText(T(L.T(k), 11, Dim, false), new Point(rx - 84, yy + 2)); if (v > 0) val(v, fmt, unit, rx, yy, White); else end("—", 13, Dim, rx, yy); };
                if (s.Has("low")) { stat("og_ms", f.Ms, "0.0", "ms", right - 94, y); stat("og_avg", f.Avg, "0", "", right, y); stat("og_low1", f.Low, "0", "", right - 94, y + 22); stat("og_low01", f.Low01, "0", "", right, y + 22); }
                y += 52;
            }
            if (s.Has("why") && d.Why != "none") { c.DrawText(T(L.T("ov_why"), 12, Dim, false), new Point(pad, y - 2)); end(L.T("gl_" + d.Why), 12.5, d.Why == "gpu" || d.Why == "cap" ? Teal : Amber, right, y - 2); y += 20; }
            if (s.Has("gft")) { graphs.Add(new Graph { Key = "gft", Area = new Rect(pad, y, full, 56) }); y += 62; }
            if (s.Has("gfps")) { graphs.Add(new Graph { Key = "gfps", Area = new Rect(pad, y, full, 56) }); y += 62; }
            y += 2;

            const double c1 = 124, c2 = 198, c3 = 254, c4 = right; bool clk = s.Has("clock"), watt = s.Has("watt");
            Action<string, Brush, double, double> row = (k, b, load, yy) =>
            {
                c.DrawText(T(L.T(k), 12.5, b, true), new Point(pad, yy + 1)); if (!Ok(load)) return;
                c.DrawRoundedRectangle(Track, null, new Rect(pad, yy + 21, full, 2.5), 1.2, 1.2); double p = Math.Max(0, Math.Min(100, load)); if (p > 1) c.DrawRoundedRectangle(b, null, new Rect(pad, yy + 21, full * p / 100, 2.5), 1.2, 1.2);
            };
            Action<double, double, double> gb = (bytes, x, yy) => val(bytes / (1L << 30), "0.0", "GB", x, yy, White);
            if (s.Has("gpu") || s.Has("temp")) { row("om_gpu", Teal, s.Has("gpu") ? m.GpuLoad : double.NaN, y); if (s.Has("gpu")) val(m.GpuLoad, "0", "%", c1, y, White); if (clk) val(m.GpuMhz, "0", "MHz", c2, y, White); if (s.Has("temp")) val(m.GpuTemp, "0", "°C", c3, y, Heat(m.GpuTemp, 85)); if (watt) val(m.GpuWatts, "0", "W", c4, y, White); y += 27; }
            if (s.Has("vram") && (Ok(m.Vram) || Ok(m.VramMhz))) { row("om_vram", Teal, m.VramLoad, y); val(m.VramLoad, "0", "%", c1, y, White); gb(m.Vram, c4, y); if (clk) val(m.VramMhz, "0", "MHz", c2, y, White); val(m.VramTemp, "0", "°C", c3, y, Heat(m.VramTemp, 95)); y += Ok(m.VramLoad) ? 27 : 21; }
            if (s.Has("fan") && (Ok(m.GpuHot) || Ok(m.GpuFan))) { row("om_fan", Teal, double.NaN, y); val(m.GpuHot, "0", "°C", c3, y, Heat(m.GpuHot, 100)); val(m.GpuFan, "0", m.FanPercent ? "%" : "RPM", c4, y, White); y += 21; }
            if (s.Has("cpu") || s.Has("ctemp") && Ok(m.CpuTemp)) { row("om_cpu", Blue, s.Has("cpu") ? m.CpuLoad : double.NaN, y); if (s.Has("cpu")) val(m.CpuLoad, "0", "%", c1, y, White); if (clk) val(m.CpuMhz, "0", "MHz", c2, y, White); if (s.Has("ctemp")) val(m.CpuTemp, "0", "°C", c3, y, Heat(m.CpuTemp, 90)); if (watt) val(m.CpuWatts, "0", "W", c4, y, White); y += 27; }
            if (s.Has("core") && Ok(m.CpuTop)) { row("om_core", Blue, double.NaN, y); val(m.CpuTop, "0", "%", c1, y, m.CpuTop >= 97 ? Amber : White); if (s.Has("ctemp")) val(m.CoreTemp, "0", "°C", c3, y, Heat(m.CoreTemp, 90)); y += 21; }
            if (s.Has("ram")) { row("om_ram", Amber, m.RamLoad, y); val(m.RamLoad, "0", "%", c1, y, White); gb(m.RamUsed, c2, y); y += 27; }
            if (s.Has("net") && Ok(m.Down)) { row("om_net", Pink, double.NaN, y); val(m.Down * 8 / 1e6, "0.0", "Mbps ↓", c2, y, White); val(m.Up * 8 / 1e6, "0.0", "Mbps ↑", c4, y, White); y += 21; }

            string[] small = new string[] { "ggpu", "gcpu", "gclk", "gtemp" }.Where(s.Has).ToArray(); if (small.Length > 0) y += 3; const double half = (full - 8) / 2;
            for (int i = 0; i < small.Length; i++) { bool left = i % 2 == 0, alone = left && i == small.Length - 1; graphs.Add(new Graph { Key = small[i], Area = new Rect(left ? pad : pad + half + 8, y, alone ? full : half, 48) }); if (!left || alone) y += 54; }
            h = y + 8;
        }

        /// Only the graphs; called about thirty times a second
        public void Draw(OverlayData d)
        {
            using (DrawingContext c = lines.RenderOpen()) foreach (Graph g in graphs) Draw(c, g, d);
        }
        /// The slowest frame of each column, so that no stutter gets lost. Columns are fixed in time, otherwise the line would shimmer while it moves.
        static List<Point> FrameTimes(double[] t, double from, double to, double step)
        {
            List<Point> p = new List<Point>(); long col = long.MinValue;
            for (int i = 1; i < t.Length; i++)
            {
                if (t[i] < from) continue; if (t[i] > to) break; double ms = (t[i] - t[i - 1]) * 1000; long k = (long)Math.Floor(t[i] / step);
                if (k != col) { p.Add(new Point((k + 0.5) * step, ms)); col = k; } else if (ms > p[p.Count - 1].Y) p[p.Count - 1] = new Point((k + 0.5) * step, ms);
            }
            return p;
        }
        static void Draw(DrawingContext c, Graph g, OverlayData d)
        {
            double end = d.Now - Delay, floor, now; Rect a = g.Area; string unit; Brush b; List<Point> p = new List<Point>(); HwSample m = d.Last; Func<HwSample, double> pick = null;
            switch (g.Key)
            {
                case "gft": unit = " ms"; b = Violet; floor = 12; now = d.Frames.Ms; p = FrameTimes(d.Frames.Times, end - Span - 1, end + 0.2, Span / (a.Width / 1.5)); break;
                case "gfps": unit = " FPS"; b = Teal; floor = 30; now = d.Frames.Fps; for (int i = 0; i < d.Frames.Rate.Length; i++) p.Add(new Point(d.Frames.RateAt[i], d.Frames.Rate[i])); break;
                case "ggpu": unit = "%"; b = Teal; floor = 100; now = m.GpuLoad; pick = x => x.GpuLoad; break;
                case "gcpu": unit = "%"; b = Blue; floor = 100; now = m.CpuLoad; pick = x => x.CpuLoad; break;
                case "gclk": unit = " MHz"; b = Violet; floor = 500; now = m.GpuMhz; pick = x => x.GpuMhz; break;
                default: unit = " °C"; b = Amber; floor = 90; now = m.GpuTemp; pick = x => x.GpuTemp; break;
            }
            if (pick != null) foreach (HwSample x in d.Hardware) { double v = pick(x); if (Ok(v)) p.Add(new Point(x.T, v)); }
            p.RemoveAll(x => x.X < end - Span - 1); double top = unit == "%" ? 100 : Math.Max(floor, p.Count > 0 ? p.Max(x => x.Y) * 1.15 : 0); g.Scale = g.Scale <= 0 || d.Still ? top : g.Scale + (top - g.Scale) * 0.12; // the scale glides too

            c.DrawRoundedRectangle(Line, null, a, 6, 6); double y0 = a.Bottom - 2, room = a.Height - 20, scale = g.Scale; c.PushClip(new RectangleGeometry(a, 6, 6));
            if (g.Key == "gft" && scale > 16.7) { double gy = y0 - 16.667 / scale * room; c.DrawLine(Guide, new Point(a.Left, gy), new Point(a.Right, gy)); } // 60 FPS
            if (p.Count > 1)
            {
                Point[] q = p.Select(z => new Point(a.Right - (end - z.X) / Span * a.Width, y0 - Math.Min(1.05, z.Y / scale) * room)).ToArray(); StreamGeometry line = new StreamGeometry(), fill = new StreamGeometry();
                using (StreamGeometryContext s = line.Open()) { s.BeginFigure(q[0], false, false); s.PolyLineTo(q.Skip(1).ToArray(), true, false); }
                using (StreamGeometryContext s = fill.Open()) { s.BeginFigure(new Point(q[0].X, a.Bottom), true, true); s.PolyLineTo(q, false, false); s.LineTo(new Point(q[q.Length - 1].X, a.Bottom), false, false); }
                c.PushOpacity(0.18); c.DrawGeometry(b, null, fill); c.Pop(); c.DrawGeometry(null, new Pen(b, 1.4) { LineJoin = PenLineJoin.Bevel }, line);
            }
            c.Pop(); c.DrawText(T(L.T("ot_" + g.Key), 10.5, Dim, false), new Point(a.Left + 7, a.Top + 2));
            if (Ok(now) && now > 0) { FormattedText v = T(unit == "%" ? L.Pct(now.ToString("0")) : now.ToString(g.Key == "gft" ? "0.0" : "0") + unit, 10.5, White, true); c.DrawText(v, new Point(a.Right - 7 - v.Width, a.Top + 2)); }
        }
    }

    /// The always-on-top window that lets clicks through. Has its own thread, so that work in Khub never makes it stutter.
    /// Windows shows no other window above a game in its full screen mode, not even one that is always on top.
    /// This asks such a game to leave that mode (Alt+Enter, as a player would) and stretches its window over the whole screen. Nothing is put into the game.
    internal class Borderless
    {
        [DllImport("gdi32.dll")] static extern byte D3DKMTCheckExclusiveOwnership();
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint f);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetLong(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetLong(IntPtr h, int i, IntPtr v);
        /// True while a game holds the screen in its full screen mode
        public static bool Alone() { try { if (D3DKMTCheckExclusiveOwnership() != 0) return true; } catch (EntryPointNotFoundException) { } int s; return SHQueryUserNotificationState(out s) == 0 && s == 3; }

        readonly Dictionary<IntPtr, int> tries = new Dictionary<IntPtr, int>(); IntPtr seen; double since, last = double.MinValue; public Func<bool> Taken = Alone; public Action<IntPtr, System.Drawing.Rectangle> Act;
        public Borderless() { Act = (w, b) => new Thread(() => { try { Free(w, b); } catch (Exception e) { CrashLog.Write(e, "borderless"); } }) { IsBackground = true }.Start(); }
        /// Acts once a game has held the screen for a second and a half. Twice per window at most: a game that insists on its mode is left alone.
        public void Look(IntPtr w, System.Drawing.Rectangle screen, double now)
        {
            if (!Taken()) { seen = IntPtr.Zero; return; } if (seen != w) { seen = w; since = now; return; }
            int n; tries.TryGetValue(w, out n); if (n >= 2 || now - since < 1.5 || now - last < 10) return; tries[w] = n + 1; last = now; Act(w, screen);
        }
        static bool Left(int ms) { for (int i = 0; i < ms; i += 50) { if (!Alone()) return true; Thread.Sleep(50); } return !Alone(); }
        public static bool Free(IntPtr w, System.Drawing.Rectangle b)
        {
            if (IsHungAppWindow(w) || Native.GetForegroundWindow() != w) return false;
            PostMessage(w, 0x104, new IntPtr(13), new IntPtr(0x201C0001)); PostMessage(w, 0x105, new IntPtr(13), new IntPtr(unchecked((int)0xE01C0001))); // Alt+Enter, for this window only
            if (!Left(1200)) { SetWindowPos(w, new IntPtr(-2), 0, 0, 0, 0, 0x4013); if (!Left(1000)) return false; }
            Thread.Sleep(400); if (IsIconic(w) || IsHungAppWindow(w)) return false;
            long st = GetLong(w, -16).ToInt64(); if ((st & 0xC40000) != 0) SetLong(w, -16, new IntPtr(st & ~0xC40000L)); // no title bar, no frame
            return SetWindowPos(w, IntPtr.Zero, b.Left, b.Top, b.Width, b.Height, 0x4034);
        }
    }

    internal class GameOverlay
    {
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetLong(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetLong(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint f);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect4 r);
        [StructLayout(LayoutKind.Sequential)] struct Rect4 { public int L, T, R, B; }
        public volatile OverlayStyle Style; public Action<Exception> Failed; public volatile int Frames, Numbers, Samples, Values; public double Width, Height; // counters are for the tests
        readonly FpsMonitor fps; readonly ManualResetEvent stop = new ManualResetEvent(false), ready = new ManualResetEvent(false); volatile HwSample[] hardware = new HwSample[0];
        Dispatcher ui; IntPtr h; OverlayPanel panel; System.Drawing.Rectangle gameScreen; readonly Borderless free = new Borderless(); int pid = -1, failed; string game = "", why = "none", whyNext = "none"; double whyAt; readonly int hz = GameWatch.Refresh();

        public GameOverlay(OverlayStyle s, FpsMonitor m) { Style = s; fps = m; }
        public void Start()
        {
            Thread t = new Thread(Run) { IsBackground = true, Name = "Overlay" }; t.SetApartmentState(ApartmentState.STA); t.Start(); ready.WaitOne(5000);
            new Thread(Sample) { IsBackground = true, Name = "Overlay sensors", Priority = ThreadPriority.BelowNormal }.Start();
        }
        public void Close() { stop.Set(); if (ui != null) ui.BeginInvokeShutdown(DispatcherPriority.Send); }
        void Fail(Exception e) { if (Interlocked.Exchange(ref failed, 1) != 0) return; CrashLog.Write(e, "overlay"); if (Failed != null) Failed(e); }

        void Run()
        {
            try
            {
                ui = Dispatcher.CurrentDispatcher; ui.UnhandledException += (o, e) => { e.Handled = true; Fail(e.Exception); }; panel = new OverlayPanel(); panel.Update(Style, Data());
                Window w = Glass(panel, x => h = x);
                w.SizeChanged += delegate { Width = w.ActualWidth; Height = w.ActualHeight; Place(); }; w.Show(); Place();
                OverlayStyle shown = null; double next = 0; DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) };
                t.Tick += delegate
                {
                    OverlayStyle s = Style; OverlayData d = Data(); Frames++;
                    if (s != shown || d.Now >= next) { shown = s; next = d.Now + s.Rate / 1000.0 - 0.015; panel.Update(s, d); Values = panel.Texts; Numbers++; Place(); } else if (s.Detailed) panel.Draw(d);
                };
                t.Start(); ready.Set(); Dispatcher.Run(); t.Stop(); h = IntPtr.Zero;
            }
            catch (Exception e) { Fail(e); }
            finally { ready.Set(); }
        }
        /// A see-through window on top that lets every click pass
        static Window Glass(OverlayPanel content, Action<IntPtr> made)
        {
            Window w = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false, ShowActivated = false, Focusable = false, IsHitTestVisible = false, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, Left = -20000, Title = "Khub overlay", Content = content };
            w.SourceInitialized += delegate { IntPtr x = new WindowInteropHelper(w).Handle; SetLong(x, -20, new IntPtr(GetLong(x, -20).ToInt64() | 0x20 | 0x80 | 0x8000000)); made(x); }; return w;
        }
        OverlayData Data()
        {
            uint p; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out p);
            if (p != pid) { pid = (int)p; try { using (Process x = Process.GetProcessById(pid)) game = x.ProcessName; } catch { game = ""; } }
            FrameView v = fps.View(pid); HwSample[] now = hardware; if (OverlayData.Time - whyAt > 1.5) { whyAt = OverlayData.Time; string w = v.Fps > 0 && now.Length >= 8 ? Limit.Find(now.Skip(Math.Max(0, now.Length - 20)).ToArray(), v.Fps, v.Low, hz) : "none"; if (w == whyNext) why = w; whyNext = w; } // twice the same answer before it changes
            return new OverlayData { Frames = v, Hardware = now, Game = game, Why = why, Now = OverlayData.Time };
        }
        void Sample()
        {
            try
            {
                List<HwSample> l = new List<HwSample>(); int n = 0;
                do { HwSample s = SensorHub.Fast(l.Count > 0 ? l[l.Count - 1] : new HwSample(), n++ % 4 == 0); l.Add(s); l.RemoveAll(x => s.T - x.T > 18); hardware = l.ToArray(); Samples = n; } while (!stop.WaitOne(250));
            }
            catch (Exception e) { Fail(e); }
        }
        /// The screen for the overlay: the one with the active window, or another one if the user wants that and there is one
        public static System.Drawing.Rectangle ScreenFor(int where, System.Drawing.Rectangle front, System.Drawing.Rectangle game, System.Drawing.Rectangle[] all)
        {
            if (where != 2) return front; System.Drawing.Rectangle other = all.FirstOrDefault(x => x != (all.Contains(game) ? game : front)); return other.IsEmpty ? front : other;
        }
        void Place()
        {
            if (h == IntPtr.Zero) return; if (MainWindow.TestMode) { Put(new System.Drawing.Rectangle(-9000, 0, 1280, 720)); return; }
            IntPtr f = Native.GetForegroundWindow(); int where = Style.Where; System.Drawing.Rectangle front = System.Windows.Forms.Screen.FromHandle(f).Bounds; Rect4 r;
            bool full = game != "explorer" && f != IntPtr.Zero && GetWindowRect(f, out r) && r.L <= front.Left && r.T <= front.Top && r.R >= front.Right && r.B >= front.Bottom;
            if (gameScreen.IsEmpty || full) gameScreen = front; // a click on the other screen must not send the overlay over the game
            if (where == 0 && full) free.Look(f, front, OverlayData.Time);
            Put(ScreenFor(where, front, gameScreen, where == 2 ? System.Windows.Forms.Screen.AllScreens.OrderByDescending(x => x.Primary).Select(x => x.Bounds).ToArray() : null));
        }
        /// Corner: 0 top left, 1 top right, 2 bottom left, 3 bottom right
        void Put(System.Drawing.Rectangle b)
        {
            int corner = Style.Corner; Rect4 r; GetWindowRect(h, out r); int w = r.R - r.L, t = r.B - r.T;
            SetWindowPos(h, new IntPtr(-1), (corner & 1) == 0 ? b.Left + 14 : b.Right - w - 14, corner < 2 ? b.Top + 14 : b.Bottom - t - 14, 0, 0, 0x11);
        }
    }
}
