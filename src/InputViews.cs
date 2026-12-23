using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Khub
{
    /// Counts the presses of the five mouse buttons. Order: left, right, middle, back (rear side button), forward (front side button)
    internal class MouseState
    {
        public const int TwiceMs = 60; // a finger does not press this fast; a worn switch does
        public readonly int[] Count = new int[5], Twice = new int[5]; public readonly bool[] Down = new bool[5]; readonly double[] last = Enumerable.Repeat(-1.0, 5).ToArray(); readonly Queue<double> clicks = new Queue<double>();
        public double Shortest = double.MaxValue; public int BestCps, WheelUp, WheelDown;
        public void Press(int b, double ms)
        {
            Count[b]++; Down[b] = true; if (last[b] >= 0) { double d = ms - last[b]; if (d < TwiceMs) Twice[b]++; if (d < Shortest) Shortest = d; } last[b] = ms; clicks.Enqueue(ms); BestCps = Math.Max(BestCps, Cps(ms));
        }
        public int Cps(double ms) { while (clicks.Count > 0 && ms - clicks.Peek() > 1000) clicks.Dequeue(); return clicks.Count; }
        public void Reset() { for (int i = 0; i < 5; i++) { Count[i] = Twice[i] = 0; Down[i] = false; last[i] = -1; } clicks.Clear(); Shortest = double.MaxValue; BestCps = WheelUp = WheelDown = 0; }
    }

    /// How often the mouse reports its position, from the times of its reports
    internal class PollRate
    {
        public const int Slot = 100, Length = 100; static readonly int[] Usual = { 125, 250, 500, 1000, 2000, 4000, 8000 };
        readonly object gate = new object(); readonly Queue<int> slots = new Queue<int>(); long slot = -1; int count;
        void Roll(double ms) { long s = (long)(ms / Slot); if (slot < 0) slot = s; for (int i = 0; slot < s; slot++, i++) { if (i > Length) { slot = s; break; } slots.Enqueue(count * 1000 / Slot); count = 0; if (slots.Count > Length) slots.Dequeue(); } }
        public void Add(double ms) { lock (gate) { Roll(ms); count++; } }
        public void Reset() { lock (gate) { slots.Clear(); slot = -1; count = 0; } }
        public PollView Read(double ms)
        {
            int[] a; lock (gate) { if (slot >= 0) Roll(ms); a = slots.ToArray(); } PollView v = new PollView { Hz = a, Now = a.Length > 0 ? a[a.Length - 1] : 0, Best = a.Length > 0 ? a.Max() : 0 };
            int[] inner = Enumerable.Range(1, Math.Max(0, a.Length - 2)).Where(i => a[i - 1] > 0 && a[i] > 0 && a[i + 1] > 0).Select(i => a[i]).OrderBy(x => x).ToArray(); if (inner.Length < 4) return v; // the first and last moment of a movement are cut off
            double top = inner[(int)((inner.Length - 1) * 0.9)]; v.Usual = Usual.OrderBy(u => Math.Abs(Math.Log(u / top))).First(); v.Average = inner.Average(); v.Steady = 100 * inner.Where(x => x >= v.Usual * 0.4).DefaultIfEmpty(0).Average(x => Math.Min(1, x / (double)v.Usual)); return v;
        }
    }
    internal class PollView { public int[] Hz = new int[0]; public int Now, Best, Usual; public double Average, Steady; }

    /// Receives every report of the mouse on a thread of its own, so that drawing does not disturb the measurement
    internal class RawMouse
    {
        [StructLayout(LayoutKind.Sequential)] struct Device { public ushort page, usage; public uint flags; public IntPtr h; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(Device[] d, uint n, uint size);
        [DllImport("user32.dll")] static extern int GetRawInputData(IntPtr h, uint what, byte[] data, ref uint size, uint header);
        class Sink : System.Windows.Forms.NativeWindow
        {
            public Action Moved; readonly byte[] b = new byte[64];
            protected override void WndProc(ref System.Windows.Forms.Message m)
            {
                if (m.Msg == 0xFF) { uint n = 64; int got = GetRawInputData(m.LParam, 0x10000003, b, ref n, 24); if (got >= 44 && BitConverter.ToInt32(b, 0) == 0 && (BitConverter.ToInt32(b, 36) != 0 || BitConverter.ToInt32(b, 40) != 0)) Moved(); }
                base.WndProc(ref m);
            }
        }
        Thread th; System.Windows.Forms.ApplicationContext loop; readonly ManualResetEvent ready = new ManualResetEvent(false);
        public bool On { get { return th != null; } }
        static void Register(uint flags, IntPtr h) { RegisterRawInputDevices(new[] { new Device { page = 1, usage = 2, flags = flags, h = h } }, 1, (uint)Marshal.SizeOf(typeof(Device))); }
        public void Start(Action moved)
        {
            if (th != null) return; ready.Reset();
            th = new Thread(() =>
            {
                Sink s = new Sink { Moved = moved }; s.CreateHandle(new System.Windows.Forms.CreateParams { Parent = new IntPtr(-3) }); loop = new System.Windows.Forms.ApplicationContext(); Register(0x100, s.Handle); ready.Set();
                try { System.Windows.Forms.Application.Run(loop); } finally { Register(1, IntPtr.Zero); s.DestroyHandle(); }
            }) { IsBackground = true, Name = "Mouse rate", Priority = ThreadPriority.AboveNormal }; th.SetApartmentState(ApartmentState.STA); th.Start(); ready.WaitOne(2000);
        }
        public void Stop() { if (th == null) return; if (loop != null) loop.ExitThread(); th.Join(1000); th = null; loop = null; }
    }

    /// Shared parts of the drawn devices
    internal static class Ink
    {
        static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        public static Color Hex(string c) { return (Color)ColorConverter.ConvertFromString(c); }
        public static Color Accent { get { return Hex(Theme.Accent); } }
        public static Color Mix(Color a, Color b, double t) { return Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }
        public static Color Fade(Color c, double a) { return Color.FromArgb((byte)(255 * Math.Max(0, Math.Min(1, a))), c.R, c.G, c.B); }
        public static Brush Solid(Color c) { SolidColorBrush b = new SolidColorBrush(c); b.Freeze(); return b; }
        public static Pen Line(Color c, double w) { Pen p = new Pen(Solid(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }
        public static Brush Down(Color a, Color b, double angle = 90) { LinearGradientBrush g = new LinearGradientBrush(a, b, angle); g.Freeze(); return g; }
        public static Brush Spot(Color c, double x, double y, double r) { RadialGradientBrush g = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B)) { MappingMode = BrushMappingMode.Absolute, Center = new Point(x, y), GradientOrigin = new Point(x, y), RadiusX = r, RadiusY = r }; g.Freeze(); return g; }
        public static FormattedText Text(string s, double size, Color c)
        {
#pragma warning disable 618
            return new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, Solid(c));
#pragma warning restore 618
        }
        /// Moves a value towards its goal; true while it is still on its way
        public static bool Ease(ref double v, double to, double dt, double speed) { double d = to - v; if (Math.Abs(d) < 0.004) { bool was = v != to; v = to; return was; } v += d * Math.Min(1, dt * speed); return true; }
    }

    /// The mouse: a picture rendered from a 3D model (tools/MouseRender.cs). Its buttons light up and sink while they are held, its wheel turns with the real one
    public class MouseView : FrameworkElement
    {
        const int Frames = 10; const double Scale = 0.5, Rib = 7.5, CutX = 20, CutY = 18, W = 436, H = 348; // half of the picture's size; the ribs of the wheel are 7.5 degrees apart
        static readonly Rect WheelAt = new Rect(107.5, 142.5, 105, 100);
        class Layer { public BitmapSource Lit, Halo; public Rect At, HaloAt; }
        static BitmapSource whole; static readonly Layer[] lit = new Layer[5]; static readonly BitmapSource[] wheels = new BitmapSource[Frames], wheelsLit = new BitmapSource[Frames]; static BitmapSource wheelHalo; static Rect wheelHaloAt; static string made;

        readonly VisualCollection kids; readonly DrawingVisual body = new DrawingVisual(), wheel = new DrawingVisual(), hint = new DrawingVisual(); readonly DrawingVisual[] part = new DrawingVisual[5];
        readonly double[] glow = new double[5]; readonly bool[] down = new bool[5]; double angle, goal, turning; int way;
        public MouseView()
        {
            kids = new VisualCollection(this); kids.Add(body); for (int i = 0; i < 5; i++) { part[i] = new DrawingVisual { Opacity = 0 }; if (i != 2) kids.Add(part[i]); } kids.Add(wheel); kids.Add(hint); IsHitTestVisible = false; foreach (DrawingVisual v in kids) { v.Offset = new Vector(-CutX, -CutY); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality); }
            IsVisibleChanged += delegate { if (IsVisible) Draw(); };
        }
        protected override int VisualChildrenCount { get { return kids.Count; } }
        protected override Visual GetVisualChild(int i) { return kids[i]; }
        protected override Size MeasureOverride(Size s) { return new Size(W, H); }
        public double Angle { get { return angle; } }
        public double Glow(int b) { return glow[b]; }
        public void Set(int b, bool on) { if (on && !down[b]) glow[b] = Math.Max(glow[b], 0.55); down[b] = on; }
        public void Turn(double notches) { goal += notches * 24; way = notches > 0 ? 1 : -1; turning = 1; }
        /// One moment of the motion; false when everything is still
        public bool Step(double dt)
        {
            bool any = false; for (int i = 0; i < 5; i++) if (Ink.Ease(ref glow[i], down[i] ? 1 : 0, dt, down[i] ? 22 : 9)) { any = true; if (i != 2) part[i].Opacity = glow[i]; }
            bool roll = Ink.Ease(ref angle, goal, dt, 14), late = Ink.Ease(ref turning, 0, dt, roll ? 0.5 : 4); if (any || roll) DrawWheel(); if (late) DrawHint(); return any || roll || late;
        }

        static BitmapSource Load(string name) { using (System.IO.Stream s = typeof(MouseView).Assembly.GetManifestResourceStream(name)) { BitmapSource b = new FormatConvertedBitmap(BitmapFrame.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad), PixelFormats.Bgra32, null, 0); b = new WriteableBitmap(b); b.Freeze(); return b; } }
        static BitmapSource Picture(byte[] px, int w, int h) { BitmapSource b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4); b.Freeze(); return b; }
        /// A grey value of the bright picture in the colour of the theme
        static void Tint(byte[] o, int i, int v, double cover, Color a) { double l = v / 255.0, k = 0.20 + 1.15 * l, w = Math.Max(0, l - 0.62) * 0.9; o[i] = (byte)Math.Min(255, a.B * k + 255 * w); o[i + 1] = (byte)Math.Min(255, a.G * k + 255 * w); o[i + 2] = (byte)Math.Min(255, a.R * k + 255 * w); o[i + 3] = (byte)(255 * cover); }
        /// Soft light around a shape, a quarter of the size
        static BitmapSource Halo(Func<int, int, double> cover, int x0, int y0, int w, int h, Color a, out Rect at)
        {
            const int Q = 4, M = 9; int qw = w / Q + 2 * M, qh = h / Q + 2 * M; double[] v = new double[qw * qh]; for (int y = 0; y < h / Q; y++) for (int x = 0; x < w / Q; x++) v[(y + M) * qw + x + M] = cover(x0 + x * Q, y0 + y * Q);
            for (int pass = 0; pass < 6; pass++) { double[] n = new double[v.Length]; int d = pass % 2 == 0 ? 1 : qw; for (int k = 3 * d; k < v.Length - 3 * d; k++) { double t = 0; for (int e = -3; e <= 3; e++) t += v[k + e * d]; n[k] = t / 7; } v = n; }
            byte[] o = new byte[v.Length * 4]; for (int k = 0; k < v.Length; k++) { o[k * 4] = a.B; o[k * 4 + 1] = a.G; o[k * 4 + 2] = a.R; o[k * 4 + 3] = (byte)(255 * Math.Min(0.6, v[k] * 0.9)); }
            at = new Rect((x0 - M * Q) * Scale, (y0 - M * Q) * Scale, qw * Q * Scale, qh * Q * Scale); return Picture(o, qw, qh);
        }
        /// Cuts the bright picture into one coloured layer for each button; done once, when the page is first opened
        static void Make()
        {
            if (made == Theme.Accent) return; Color a = Ink.Accent; whole = Load("mouse-base.png"); BitmapSource l = Load("mouse-lit.png"), st = Load("mouse-wheel.png"); int w = l.PixelWidth, h = l.PixelHeight; byte[] p = new byte[w * h * 4], g = new byte[w * h * 4]; l.CopyPixels(p, w * 4, 0); whole.CopyPixels(g, w * 4, 0); for (int k = 0; k < p.Length; k += 4) p[k + 2] = (byte)Math.Min(255, p[k + 2] * (0.62 + 1.25 * g[k] / 255.0)); // the light on the body gives the lit buttons their depth
            foreach (int b in new[] { 0, 1, 3, 4 }) // red: brightness, green: part * 40, blue: how much of the pixel it covers
            {
                int id = (b < 2 ? b + 1 : b + 1) * 40, x0 = w, y0 = h, x1 = 0, y1 = 0; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (p[(y * w + x) * 4 + 1] == id && p[(y * w + x) * 4] > 0) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
                int cw = x1 - x0 + 1, ch = y1 - y0 + 1; byte[] o = new byte[cw * ch * 4]; for (int y = 0; y < ch; y++) for (int x = 0; x < cw; x++) { int k = ((y + y0) * w + x + x0) * 4; if (p[k + 1] == id) Tint(o, (y * cw + x) * 4, p[k + 2], p[k] / 255.0, a); }
                Layer n = lit[b] = new Layer { Lit = Picture(o, cw, ch), At = new Rect(x0 * Scale, y0 * Scale, cw * Scale, ch * Scale) }; n.Halo = Halo((x, y) => { int k = (y * w + x) * 4; return p[k + 1] == id ? p[k] / 255.0 : 0; }, x0, y0, cw, ch, a, out n.HaloAt);
            }
            int fw = st.PixelWidth / Frames, fh = st.PixelHeight / 2; for (int i = 0; i < Frames; i++)
            {
                byte[] q = new byte[fw * fh * 4]; st.CopyPixels(new Int32Rect(i * fw, 0, fw, fh), q, fw * 4, 0); wheels[i] = Picture(q, fw, fh); q = new byte[fw * fh * 4]; st.CopyPixels(new Int32Rect(i * fw, fh, fw, fh), q, fw * 4, 0); for (int k = 0; k < q.Length; k += 4) Tint(q, k, q[k], q[k + 3] / 255.0, a); wheelsLit[i] = Picture(q, fw, fh);
                if (i == 0) wheelHalo = Halo((x, y) => q[((y - 285) * fw + x - 215) * 4 + 3] / 255.0, 215, 285, fw, fh, a, out wheelHaloAt);
            }
            made = Theme.Accent;
        }
        void Draw()
        {
            Make(); using (DrawingContext c = body.RenderOpen()) c.DrawImage(whole, new Rect(0, 0, whole.PixelWidth * Scale, whole.PixelHeight * Scale));
            foreach (int b in new[] { 0, 1, 3, 4 }) { using (DrawingContext c = part[b].RenderOpen()) { c.DrawImage(lit[b].Halo, lit[b].HaloAt); c.DrawImage(lit[b].Lit, lit[b].At); } part[b].Opacity = glow[b]; } DrawWheel(); DrawHint();
        }
        void DrawWheel()
        {
            if (made == null) return; double t = -angle / Rib; t -= Math.Floor(t); int i = (int)(t * Frames) % Frames; double g = glow[2];
            using (DrawingContext c = wheel.RenderOpen()) { if (g > 0.01) { c.PushOpacity(g); c.DrawImage(wheelHalo, wheelHaloAt); c.Pop(); } c.DrawImage(wheels[i], WheelAt); if (g > 0.01) { c.PushOpacity(g); c.DrawImage(wheelsLit[i], WheelAt); c.Pop(); } }
        }
        /// Arrow beside the wheel, in the direction it was turned
        void DrawHint()
        {
            using (DrawingContext c = hint.RenderOpen())
            {
                if (turning < 0.02 || way == 0) return; Matrix m = new Matrix(); m.Rotate(232); m.Translate(159, 192); c.PushTransform(new MatrixTransform(m)); double s = -way; Pen p = Ink.Line(Ink.Fade(Ink.Mix(Ink.Accent, Colors.White, 0.35), turning), 3.6);
                for (int i = 0; i < 2; i++) { double y = s * (78 + i * 11 + 8 * (1 - turning)); c.DrawLine(p, new Point(-9, y - s * 8), new Point(0, y)); c.DrawLine(p, new Point(0, y), new Point(9, y - s * 8)); } c.Pop();
            }
        }
    }

    /// The keyboard: caps sink and light up while they are held, tested keys stay coloured, faulty ones turn red
    public class KeyboardView : FrameworkElement
    {
        class Cap { public int Code; public Rect At; public Geometry Shape; public string Name; public double Push; public bool Down, Seen, Bad; public int Count; public DrawingVisual Visual = new DrawingVisual(); }
        const double U = 44, Pad = 14; readonly VisualCollection kids; readonly DrawingVisual plate = new DrawingVisual(); readonly Dictionary<int, Cap> caps = new Dictionary<int, Cap>(); double w, h;
        public KeyboardView() { kids = new VisualCollection(this); kids.Add(plate); IsHitTestVisible = false; }
        protected override int VisualChildrenCount { get { return kids.Count; } }
        protected override Visual GetVisualChild(int i) { return kids[i]; }
        protected override Size MeasureOverride(Size s) { return new Size(w, h); }
        public int Count { get { return caps.Count; } }
        public bool Has(int code) { return caps.ContainsKey(code); }
        /// rows: scan code (100 and up = extended) : width : height, "_" = gap. The key 1C may have the shape of a European Enter.
        public void Build(string[] rows, Func<int, string> name)
        {
            foreach (Cap c in caps.Values) kids.Remove(c.Visual); caps.Clear(); w = 0;
            for (int r = 0; r < rows.Length; r++)
            {
                double x = Pad, y = Pad + r * U + (r > 0 ? 10 : 0);
                foreach (string t in rows[r].Split(' '))
                {
                    if (t[0] == '_') { x += double.Parse(t.Substring(1), CultureInfo.InvariantCulture) * U; continue; }
                    string[] p = t.Split(':'); int code = Convert.ToInt32(p[0], 16); double kw = double.Parse(p[1], CultureInfo.InvariantCulture) * U; bool iso = p.Length > 2 && p[2] == "iso"; double tall = p.Length > 2 && !iso ? double.Parse(p[2], CultureInfo.InvariantCulture) : iso ? 2 : 1;
                    Cap k = new Cap { Code = code, Name = name(code), At = new Rect(x + 2, y + 2, kw - 4, U * tall - 4) };
                    if (iso) { Rect a = k.At, up = new Rect(a.X, a.Y, a.Width, U - 4), low = new Rect(a.X + U / 4, a.Y, a.Width - U / 4, a.Height); k.Shape = Geometry.Combine(new RectangleGeometry(up, 7, 7), new RectangleGeometry(low, 7, 7), GeometryCombineMode.Union, null); } else k.Shape = new RectangleGeometry(k.At, 7, 7);
                    k.Shape.Freeze(); caps[code] = k; kids.Add(k.Visual); x += kw;
                }
                w = Math.Max(w, x + Pad);
            }
            h = Pad * 2 + rows.Length * U + 10; using (DrawingContext c = plate.RenderOpen()) { Color e = Ink.Hex(Theme.Now.Colours[1]); c.DrawRoundedRectangle(Ink.Solid(e), Ink.Line(Ink.Hex(Theme.Now.Colours[4]), 1), new Rect(0.5, 0.5, w - 1, h - 1), 12, 12); }
            foreach (Cap c in caps.Values) Draw(c); InvalidateMeasure();
        }
        internal void Show(KeyboardState s) { foreach (Cap c in caps.Values) { bool d = s.Down.Contains(c.Code), seen = s.Seen.Contains(c.Code), bad = s.Bad.Contains(c.Code); int n; s.Count.TryGetValue(c.Code, out n); if (d && !c.Down) c.Push = Math.Max(c.Push, 0.6); if (d == c.Down && seen == c.Seen && bad == c.Bad && n == c.Count) continue; c.Down = d; c.Seen = seen; c.Bad = bad; c.Count = n; Draw(c); } }
        public bool Step(double dt) { bool any = false; foreach (Cap c in caps.Values) if (Ink.Ease(ref c.Push, c.Down ? 1 : 0, dt, c.Down ? 30 : 11)) { any = true; Draw(c); } return any; }
        void Draw(Cap k)
        {
            bool light = Theme.Light; Color key = Ink.Hex(Theme.Now.Colours[3]), a = Ink.Accent, text = Ink.Hex(Theme.Now.Colours[6]), good = light ? Color.FromRgb(150, 217, 200) : Color.FromRgb(31, 98, 85), bad = Color.FromRgb(214, 74, 66);
            Color face = k.Bad ? Ink.Mix(key, bad, 0.55) : k.Seen ? good : key; face = Ink.Mix(face, a, k.Push); double sink = 3 * k.Push;
            using (DrawingContext c = k.Visual.RenderOpen())
            {
                c.PushTransform(new TranslateTransform(0, 3)); c.DrawGeometry(Ink.Solid(Ink.Mix(face, Colors.Black, light ? 0.28 : 0.5)), null, k.Shape); c.Pop(); if (k.Push > 0.02) c.DrawGeometry(null, Ink.Line(Ink.Fade(a, 0.35 * k.Push), 7), k.Shape);
                c.PushTransform(new TranslateTransform(0, sink)); c.DrawGeometry(Ink.Down(Ink.Mix(face, Colors.White, light ? 0.45 : 0.10), face), Ink.Line(Ink.Fade(light ? Colors.Black : Colors.White, 0.12), 1), k.Shape);
                bool tall = k.At.Height > U * 1.5; Color ink = Ink.Mix(text, Ink.Hex(Theme.Now.Colours[10]), k.Push); FormattedText t = Ink.Text(k.Name, k.Name.Length > 3 ? 10.5 : 14, ink); double shift = k.Code == 0x1C && tall ? U / 8 : 0; c.DrawText(t, new Point(k.At.X + shift + (k.At.Width - t.Width) / 2, k.At.Y + (k.At.Height - t.Height) / 2));
                if (k.Count > 1) { FormattedText n = Ink.Text(k.Count > 999 ? "999+" : k.Count.ToString(), 8.5, Ink.Fade(ink, 0.7)); c.DrawText(n, new Point(k.At.Right - n.Width - 4, k.At.Bottom - n.Height - 1)); } c.Pop();
            }
        }
    }

    /// Round scale with the present polling rate
    public class RateGauge : FrameworkElement
    {
        double shown, goal; int top = 1000; public void Set(int hz, int max) { goal = hz; if (max != top) { top = max; InvalidateVisual(); } }
        public bool Step(double dt) { double was = shown; if (Math.Abs(goal - shown) < 1) shown = goal; else shown += (goal - shown) * Math.Min(1, dt * 12); if (was == shown) return false; InvalidateVisual(); return true; }
        static Geometry Arc(Point o, double r, double from, double to) { Func<double, Point> p = a => new Point(o.X + r * Math.Cos(a * Math.PI / 180), o.Y + r * Math.Sin(a * Math.PI / 180)); StreamGeometry g = new StreamGeometry(); using (StreamGeometryContext c = g.Open()) { c.BeginFigure(p(from), false, false); c.ArcTo(p(to), new Size(r, r), 0, to - from > 180, SweepDirection.Clockwise, true, false); } g.Freeze(); return g; }
        protected override void OnRender(DrawingContext c)
        {
            double w = ActualWidth, h = ActualHeight, r = Math.Min(w / 2, h / 1.8) - 10; if (r < 20) return; Point o = new Point(w / 2, r + 10); Color text = Ink.Hex(Theme.Now.Colours[6]), dim = Ink.Hex(Theme.Now.Colours[7]), a = Ink.Accent;
            c.DrawGeometry(null, Ink.Line(Ink.Hex(Theme.Now.Colours[3]), 11), Arc(o, r, 140, 400)); double part = Math.Max(0, Math.Min(1, shown / top)); if (part > 0.004) { c.DrawGeometry(null, Ink.Line(Ink.Fade(a, 0.22), 19), Arc(o, r, 140, 140 + 260 * part)); c.DrawGeometry(null, Ink.Line(a, 11), Arc(o, r, 140, 140 + 260 * part)); }
            for (int i = 0; i <= 20; i++) { double t = (140 + 13 * i) * Math.PI / 180, q = i % 5 == 0 ? 20 : 16; c.DrawLine(Ink.Line(Ink.Fade(dim, i % 5 == 0 ? 0.8 : 0.35), 1.4), new Point(o.X + (r - 11) * Math.Cos(t), o.Y + (r - 11) * Math.Sin(t)), new Point(o.X + (r - q) * Math.Cos(t), o.Y + (r - q) * Math.Sin(t))); }
            FormattedText n = Ink.Text(shown.ToString("0"), r * 0.46, text), u = Ink.Text("Hz", 13, Ink.Hex(Theme.Now.Colours[9])); c.DrawText(n, new Point(o.X - n.Width / 2, o.Y - n.Height * 0.62)); c.DrawText(u, new Point(o.X - u.Width / 2, o.Y + n.Height * 0.34));
            FormattedText m = Ink.Text(top.ToString(), 11, dim); c.DrawText(m, new Point(o.X + r * 0.77 - m.Width / 2, o.Y + r * 0.64 + 14)); m = Ink.Text("0", 11, dim); c.DrawText(m, new Point(o.X - r * 0.77 - m.Width / 2, o.Y + r * 0.64 + 14));
        }
    }

    /// The polling rate of the last ten seconds, with the usual rate as a dashed line
    public class RateGraph : FrameworkElement
    {
        int[] hz = new int[0]; int usual, top = 1000; internal void Set(PollView v, int max) { hz = v.Hz; usual = v.Usual; top = max; InvalidateVisual(); }
        protected override void OnRender(DrawingContext c)
        {
            double w = ActualWidth, h = ActualHeight, l = 40; if (w < 80 || h < 40) return; Color dim = Ink.Hex(Theme.Now.Colours[7]), a = Ink.Accent; double max = top * 1.08; Func<double, double> y = v => h - 6 - (h - 14) * Math.Min(1, v / max);
            for (int i = 0; i <= 4; i++) { double v = top * i / 4.0; c.DrawLine(Ink.Line(Ink.Fade(dim, 0.16), 1), new Point(l, y(v)), new Point(w, y(v))); FormattedText t = Ink.Text(v.ToString("0"), 10.5, dim); c.DrawText(t, new Point(l - 8 - t.Width, y(v) - t.Height / 2)); }
            if (hz.Length > 1)
            {
                double step = (w - l) / (PollRate.Length - 1), x0 = w - step * (hz.Length - 1); StreamGeometry line = new StreamGeometry(), area = new StreamGeometry(); using (StreamGeometryContext s = line.Open()) { s.BeginFigure(new Point(x0, y(hz[0])), false, false); for (int i = 1; i < hz.Length; i++) s.LineTo(new Point(x0 + i * step, y(hz[i])), true, true); }
                using (StreamGeometryContext s = area.Open()) { s.BeginFigure(new Point(x0, y(0)), true, true); for (int i = 0; i < hz.Length; i++) s.LineTo(new Point(x0 + i * step, y(hz[i])), false, false); s.LineTo(new Point(w, y(0)), false, false); }
                c.DrawGeometry(Ink.Down(Ink.Fade(a, 0.38), Ink.Fade(a, 0.02)), null, area); c.DrawGeometry(null, Ink.Line(a, 1.8), line);
            }
            if (usual > 0) c.DrawLine(new Pen(Ink.Solid(Ink.Hex(Theme.Now.Colours[6])), 1.2) { DashStyle = new DashStyle(new double[] { 4, 4 }, 0) }, new Point(l, y(usual)), new Point(w, y(usual)));
        }
    }

    /// A headset: the side that plays lights up and sends out rings, the microphone lights up with the voice
    public class HeadsetView : FrameworkElement
    {
        const double W = 380, H = 270; static Geometry G(string s) { Geometry g = Geometry.Parse(s); g.Freeze(); return g; }
        static readonly Geometry Band = G("M92,150 C84,20 296,20 288,150"), Pad = G("M112,92 C134,38 246,38 268,92"), Boom = G("M84,212 C92,250 128,258 160,252");
        readonly VisualCollection kids; readonly DrawingVisual body = new DrawingVisual(), live = new DrawingVisual(); double left, right, mic, micGoal, phase; bool playL, playR;
        public HeadsetView() { kids = new VisualCollection(this); kids.Add(body); kids.Add(live); IsHitTestVisible = false; DrawBody(); DrawLive(); }
        protected override int VisualChildrenCount { get { return kids.Count; } }
        protected override Visual GetVisualChild(int i) { return kids[i]; }
        protected override Size MeasureOverride(Size s) { return new Size(W, H); }
        public void Set(bool l, bool r, double voice) { playL = l; playR = r; micGoal = voice; }
        public double Side(bool l) { return l ? left : right; }
        public bool Step(double dt)
        {
            bool m = Ink.Ease(ref left, playL ? 1 : 0, dt, 10) | Ink.Ease(ref right, playR ? 1 : 0, dt, 10) | Ink.Ease(ref mic, micGoal, dt, 16); if (left > 0 || right > 0) { phase = (phase + dt * 0.9) % 1; m = true; } if (m) DrawLive(); return m;
        }
        void DrawBody()
        {
            using (DrawingContext c = body.RenderOpen())
            {
                c.PushTransform(new ScaleTransform(1, 0.12, 190, 258)); c.DrawEllipse(Ink.Spot(Color.FromArgb(Theme.Light ? (byte)80 : (byte)150, 0, 0, 0), 190, 258, 150), null, new Point(190, 258), 150, 150); c.Pop();
                c.DrawGeometry(null, Ink.Line(Color.FromRgb(10, 10, 12), 21), Band); c.DrawGeometry(null, Ink.Line(Color.FromRgb(58, 60, 67), 17), Band); c.PushTransform(new TranslateTransform(0, -4)); c.DrawGeometry(null, Ink.Line(Color.FromArgb(80, 255, 255, 255), 2), Band); c.Pop();
                c.DrawGeometry(null, Ink.Line(Color.FromRgb(24, 25, 28), 13), Pad); c.DrawGeometry(null, Ink.Line(Color.FromRgb(12, 12, 14), 7), Boom); c.DrawGeometry(null, Ink.Line(Color.FromRgb(64, 66, 74), 4), Boom);
                for (int k = 0; k < 2; k++)
                {
                    if (k == 1) c.PushTransform(new ScaleTransform(-1, 1, 190, 0)); c.DrawRoundedRectangle(Ink.Down(Color.FromRgb(40, 41, 46), Color.FromRgb(16, 16, 19)), Ink.Line(Color.FromRgb(8, 8, 10), 1.5), new Rect(104, 126, 27, 96), 13, 22); // cushion
                    c.DrawRoundedRectangle(Ink.Down(Color.FromRgb(92, 95, 103), Color.FromRgb(26, 27, 31), 60), Ink.Line(Color.FromRgb(8, 8, 10), 1.5), new Rect(62, 118, 50, 112), 24, 34); c.DrawRoundedRectangle(null, Ink.Line(Color.FromArgb(60, 255, 255, 255), 1.4), new Rect(65, 121, 44, 106), 21, 31); if (k == 1) c.Pop();
                }
            }
        }
        void DrawLive()
        {
            Color a = Ink.Accent; using (DrawingContext c = live.RenderOpen())
            {
                for (int k = 0; k < 2; k++)
                {
                    double g = k == 0 ? left : right, x = k == 0 ? 87 : 293, dir = k == 0 ? -1 : 1; Rect ring = new Rect(x - 13, 146, 26, 56);
                    if (g > 0.01) { c.DrawEllipse(Ink.Spot(Ink.Fade(a, 0.55 * g), x, 174, 74), null, new Point(x, 174), 74, 74); for (int i = 0; i < 3; i++) { double p = (phase + i / 3.0) % 1, r = 32 + 46 * p; StreamGeometry s = new StreamGeometry(); using (StreamGeometryContext q = s.Open()) { q.BeginFigure(new Point(x + dir * r * 0.72, 174 - r * 0.72), false, false); q.ArcTo(new Point(x + dir * r * 0.72, 174 + r * 0.72), new Size(r, r), 0, false, dir > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false); } c.DrawGeometry(null, Ink.Line(Ink.Fade(a, g * (1 - p) * 0.95), 3.2), s); } }
                    c.DrawRoundedRectangle(Ink.Solid(Ink.Mix(Color.FromRgb(20, 21, 24), a, g)), Ink.Line(Ink.Mix(Color.FromRgb(74, 77, 86), Ink.Mix(a, Colors.White, 0.4), g), 2), ring, 13, 15); FormattedText t = Ink.Text(k == 0 ? "L" : "R", 17, Ink.Mix(Color.FromRgb(190, 194, 205), Colors.White, g)); c.DrawText(t, new Point(x - t.Width / 2, 174 - t.Height / 2));
                }
                if (mic > 0.02) c.DrawEllipse(Ink.Spot(Ink.Fade(a, 0.7 * mic), 164, 251, 20 + 26 * mic), null, new Point(164, 251), 20 + 26 * mic, 20 + 26 * mic); c.DrawRoundedRectangle(Ink.Solid(Ink.Mix(Color.FromRgb(36, 37, 42), a, mic)), Ink.Line(Color.FromRgb(90, 94, 104), 1.4), new Rect(150, 243, 30, 16), 8, 8);
            }
        }
    }

    /// A sound wave: a calm moving one for a speaker, or the real one of the microphone
    public class WaveView : FrameworkElement
    {
        double level, goal, phase; float[] real; public void Play(bool on) { goal = on ? 1 : 0; } internal void Real(float[] v) { real = v; InvalidateVisual(); }
        public bool Step(double dt) { bool m = Ink.Ease(ref level, goal, dt, 8); if (level > 0) { phase += dt * 7; m = true; } if (m) InvalidateVisual(); return m; }
        protected override void OnRender(DrawingContext c)
        {
            double w = ActualWidth, h = ActualHeight, mid = h / 2; if (w < 20 || h < 10) return; Color a = Ink.Accent, dim = Ink.Hex(Theme.Now.Colours[7]);
            for (int k = real == null ? 2 : 0; k >= 0; k--)
            {
                StreamGeometry g = new StreamGeometry(); using (StreamGeometryContext s = g.Open()) for (int i = 0; i <= 120; i++)
                {
                    double x = w * i / 120, v; if (real != null) v = real.Length == 0 ? 0 : Math.Max(-1, Math.Min(1, real[Math.Min(real.Length - 1, i * real.Length / 121)])) * 0.95; else v = Math.Sin(i * 0.19 * (1 + k * 0.25) - phase * (1 - k * 0.2) + k) * Math.Sin(Math.PI * i / 120) * (0.10 + 0.78 * level) * (1 - k * 0.27);
                    Point p = new Point(x, mid - v * (mid - 3)); if (i == 0) s.BeginFigure(p, false, false); else s.LineTo(p, true, true);
                }
                g.Freeze(); c.DrawGeometry(null, Ink.Line(real != null ? a : Ink.Fade(Ink.Mix(dim, a, level), k == 0 ? 0.95 : 0.35 / k), k == 0 ? 2 : 1.4), g);
            }
        }
    }
}
