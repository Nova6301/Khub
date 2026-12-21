using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Khub
{
    /// One part of the 3D case: what it shows and how hot it is
    internal class CasePart
    {
        public string Id, Name = "", Glyph = ""; public double Temp = double.NaN; public List<Row> Rows = new List<Row>(); public Point3D Label;
        internal readonly List<GeometryModel3D> Heat = new List<GeometryModel3D>(); internal readonly List<ModelVisual3D> Hits = new List<ModelVisual3D>();
    }

    /// A generic PC case drawn in 3D. Parts take the colour of their temperature, the graphics card fans turn at their real speed.
    public class CaseView : Grid
    {
        readonly Viewport3D view = new Viewport3D { ClipToBounds = true }; readonly PerspectiveCamera cam = new PerspectiveCamera { FieldOfView = 38 }; readonly Canvas labels = new Canvas { IsHitTestVisible = false };
        internal readonly Dictionary<string, CasePart> Parts = new Dictionary<string, CasePart>(); readonly List<Tuple<AxisAngleRotation3D, string>> fans = new List<Tuple<AxisAngleRotation3D, string>>();
        double yaw = 34, pitch = 14, dist = 9, idle; Point? drag; DateTime last = DateTime.Now; bool moved; internal Action<CasePart> Picked; internal double GpuFanTurns = double.NaN; internal int RamSticks = 2, RamSlots = 4; internal bool Built;

        public CaseView()
        {
            view.Camera = cam; Children.Add(view); Children.Add(labels); Background = Brushes.Transparent; Cursor = Cursors.SizeAll; Place();
            MouseLeftButtonDown += (s, e) => { drag = e.GetPosition(this); moved = false; CaptureMouse(); };
            MouseMove += (s, e) => { if (drag == null) return; Point p = e.GetPosition(this); Vector d = p - drag.Value; if (d.Length > 3) moved = true; yaw -= d.X * 0.45; pitch = Math.Max(-12, Math.Min(70, pitch + d.Y * 0.35)); drag = p; idle = 0; Place(); };
            MouseLeftButtonUp += (s, e) => { ReleaseMouseCapture(); if (!moved) Pick(e.GetPosition(this)); drag = null; };
            MouseWheel += (s, e) => { dist = Math.Max(6, Math.Min(16, dist - e.Delta / 240.0)); Place(); };
            SizeChanged += delegate { Labels(); };
        }
        /// Builds the model once the slots are known
        internal void Build()
        {
            Built = true; Model3DGroup light = new Model3DGroup(); light.Children.Add(new AmbientLight(Color.FromRgb(96, 98, 112))); light.Children.Add(new DirectionalLight(Color.FromRgb(225, 225, 235), new Vector3D(-0.4, -0.7, -0.6))); light.Children.Add(new DirectionalLight(Color.FromRgb(90, 80, 140), new Vector3D(0.6, 0.3, 0.5)));
            view.Children.Add(new ModelVisual3D { Content = light });
            Color shell = Color.FromRgb(44, 48, 60), dark = Color.FromRgb(28, 31, 40), metal = Color.FromRgb(72, 77, 92), accent = Color.FromRgb(124, 104, 255);
            // shell: back wall, floor, top, front panel and the edges of the glass
            Add(null, Box(-2.15, -2.2, -1.05, 4.3, 0.06, 2.1), shell); Add(null, Box(-2.15, 2.14, -1.05, 4.3, 0.06, 2.1), shell); Add(null, Box(-2.15, -2.2, -1.05, 4.3, 4.4, 0.06), dark); Add(null, Box(2.09, -2.2, -1.05, 0.06, 4.4, 2.1), shell); Add(null, Box(-2.15, -2.2, -1.05, 0.06, 4.4, 2.1), shell);
            foreach (double y in new double[] { -2.2, 2.14 }) Add(null, Box(-2.15, y, 0.99, 4.3, 0.06, 0.06), metal); foreach (double x in new double[] { -2.15, 2.09 }) Add(null, Box(x, -2.2, 0.99, 0.06, 4.4, 0.06), metal);
            // board, power supply cover and the power supply
            Add(Part("board", "\uE964"), Box(-1.95, -1.0, -0.99, 3.0, 3.0, 0.06), Color.FromRgb(28, 32, 40)); Add(Part("psu", "\uE945"), Box(-2.09, -2.14, -0.99, 4.18, 0.78, 1.95), Color.FromRgb(30, 33, 42));
            // processor cooler with a fan facing the glass
            CasePart cpu = Part("cpu", "\uE950"); cpu.Label = new Point3D(-0.55, 1.45, 0.25); Add(cpu, Box(-1.0, 0.65, -0.93, 0.9, 0.9, 0.5), metal, true); Fan(cpu, new Point3D(-0.55, 1.1, -0.42), 0.4, new Vector3D(0, 0, 1), "cpu", accent);
            // memory sticks to the right of the processor
            CasePart ram = Part("ram", "\uE9D9"); ram.Label = new Point3D(0.45, 1.75, 0.0);
            for (int i = 0; i < RamSlots; i++) { double x = 0.12 + i * 0.13; Add(i < RamSticks ? ram : null, Box(x, 0.45, -0.93, 0.07, 1.25, i < RamSticks ? 0.36 : 0.06), i < RamSticks ? Color.FromRgb(46, 50, 62) : dark, i < RamSticks); if (i < RamSticks) Add(ram, Box(x, 1.7, -0.93, 0.07, 0.04, 0.36), accent, false, true); }
            // drive on the board
            CasePart ssd = Part("disk", "\uEDA2"); ssd.Label = new Point3D(1.65, -0.6, 0.6); Add(ssd, Box(-0.9, 0.12, -0.93, 0.85, 0.2, 0.04), Color.FromRgb(40, 44, 56), true);
            Add(ssd, Box(1.35, -1.32, -0.7, 0.6, 0.12, 0.85), Color.FromRgb(40, 44, 56), true); Add(ssd, Box(1.35, -1.17, -0.7, 0.6, 0.12, 0.85), Color.FromRgb(40, 44, 56), true);
            // graphics card, mounted upright so its fans face the glass
            CasePart gpu = Part("gpu", "\uE7F4"); gpu.Label = new Point3D(-0.35, -0.2, 0.9); Add(gpu, Box(-1.85, -1.25, 0.05, 2.75, 1.05, 0.42), Color.FromRgb(36, 39, 50), true); Add(gpu, Box(-1.85, -1.27, 0.0, 2.75, 1.09, 0.06), Color.FromRgb(70, 74, 88));
            Add(gpu, Box(-1.85, -1.25, 0.47, 2.75, 0.06, 0.03), accent, false, true); foreach (double x in new double[] { -1.35, -0.48, 0.39 }) Fan(gpu, new Point3D(x, -0.72, 0.49), 0.38, new Vector3D(0, 0, 1), "gpu", accent);
            // case fans: three in front, one at the back
            CasePart cf = Part("fans", "\uE9CA"); foreach (double y in new double[] { 1.45, 0.3, -0.85 }) Fan(cf, new Point3D(1.98, y, 0), 0.5, new Vector3D(-1, 0, 0), "case", accent); Fan(cf, new Point3D(-2.02, 1.35, -0.25), 0.48, new Vector3D(1, 0, 0), "case", accent);
            CompositionTarget.Rendering += Frame; Unloaded += delegate { CompositionTarget.Rendering -= Frame; }; Loaded += delegate { CompositionTarget.Rendering -= Frame; CompositionTarget.Rendering += Frame; };
        }
        CasePart Part(string id, string glyph) { CasePart p; if (!Parts.TryGetValue(id, out p)) Parts[id] = p = new CasePart { Id = id, Glyph = glyph }; return p; }
        static MaterialGroup Paint(Color c, bool glow)
        {
            MaterialGroup m = new MaterialGroup(); m.Children.Add(new DiffuseMaterial(new SolidColorBrush(c))); m.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(70, 70, 80)), 30));
            if (glow) m.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(150, c.R, c.G, c.B)))); return m;
        }
        void Add(CasePart part, MeshGeometry3D mesh, Color c, bool heat = false, bool glow = false)
        {
            GeometryModel3D g = new GeometryModel3D(mesh, Paint(c, glow)) { BackMaterial = Paint(c, false) }; ModelVisual3D v = new ModelVisual3D { Content = g }; view.Children.Add(v);
            if (part != null) { part.Hits.Add(v); if (heat) part.Heat.Add(g); }
        }
        static MeshGeometry3D Box(double x, double y, double z, double w, double h, double d)
        {
            MeshGeometry3D m = new MeshGeometry3D(); Point3D[] c = { new Point3D(x, y, z), new Point3D(x + w, y, z), new Point3D(x + w, y + h, z), new Point3D(x, y + h, z), new Point3D(x, y, z + d), new Point3D(x + w, y, z + d), new Point3D(x + w, y + h, z + d), new Point3D(x, y + h, z + d) };
            int[][] faces = { new int[] { 4, 5, 6, 7 }, new int[] { 1, 0, 3, 2 }, new int[] { 0, 4, 7, 3 }, new int[] { 5, 1, 2, 6 }, new int[] { 3, 7, 6, 2 }, new int[] { 0, 1, 5, 4 } };
            foreach (int[] f in faces) { int b = m.Positions.Count; foreach (int i in f) m.Positions.Add(c[i]); foreach (int i in new int[] { 0, 1, 2, 0, 2, 3 }) m.TriangleIndices.Add(b + i); } return m;
        }
        /// A fan in the plane across its axis: frame, hub and seven blades that turn
        void Fan(CasePart part, Point3D at, double r, Vector3D axis, string kind, Color rim)
        {
            Vector3D u = Vector3D.CrossProduct(axis, Math.Abs(axis.Y) > 0.9 ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0)); u.Normalize(); Vector3D w = Vector3D.CrossProduct(axis, u); w.Normalize();
            Func<double, double, Point3D> p = (a, k) => at + u * (Math.Cos(a) * k) + w * (Math.Sin(a) * k); MeshGeometry3D ring = new MeshGeometry3D(), hub = new MeshGeometry3D(), blades = new MeshGeometry3D(); const int seg = 36;
            for (int i = 0; i < seg; i++) { double a = i * 2 * Math.PI / seg, b = (i + 1) * 2 * Math.PI / seg; Quad(ring, p(a, r), p(b, r), p(b, r * 1.12), p(a, r * 1.12)); Quad(hub, at, p(a, r * 0.3), p(b, r * 0.3), at); }
            for (int i = 0; i < 7; i++) { double a = i * 2 * Math.PI / 7; Vector3D tilt = axis * 0.04; Quad(blades, p(a - 0.18, r * 0.3) + tilt, p(a + 0.3, r * 0.3) - tilt, p(a + 0.55, r * 0.98) - tilt, p(a - 0.05, r * 0.98) + tilt); }
            Add(part, ring, rim, false, true); Add(part, hub, Color.FromRgb(30, 32, 40)); AxisAngleRotation3D turn = new AxisAngleRotation3D(axis, 0); GeometryModel3D g = new GeometryModel3D(blades, Paint(Color.FromRgb(80, 84, 100), false)) { BackMaterial = Paint(Color.FromRgb(80, 84, 100), false), Transform = new RotateTransform3D(turn, at) };
            ModelVisual3D v = new ModelVisual3D { Content = g }; view.Children.Add(v); part.Hits.Add(v); fans.Add(Tuple.Create(turn, kind));
        }
        static void Quad(MeshGeometry3D m, Point3D a, Point3D b, Point3D c, Point3D d) { int i = m.Positions.Count; m.Positions.Add(a); m.Positions.Add(b); m.Positions.Add(c); m.Positions.Add(d); foreach (int k in new int[] { 0, 1, 2, 0, 2, 3 }) m.TriangleIndices.Add(i + k); }

        /// Blue when cool, green, orange, red when hot; grey when it is not measured
        internal static Color Heat(double t)
        {
            if (double.IsNaN(t) || t <= 0) return Color.FromRgb(62, 66, 80); double[] at = { 30, 50, 70, 88 }; Color[] c = { Color.FromRgb(70, 140, 255), Color.FromRgb(53, 200, 160), Color.FromRgb(240, 168, 60), Color.FromRgb(255, 80, 70) };
            if (t <= at[0]) return c[0]; for (int i = 1; i < at.Length; i++) if (t <= at[i]) { double k = (t - at[i - 1]) / (at[i] - at[i - 1]); return Color.FromRgb((byte)(c[i - 1].R + (c[i].R - c[i - 1].R) * k), (byte)(c[i - 1].G + (c[i].G - c[i - 1].G) * k), (byte)(c[i - 1].B + (c[i].B - c[i - 1].B) * k)); } return c[3];
        }
        internal void Show(string id, double temp)
        {
            CasePart p; if (!Parts.TryGetValue(id, out p)) return; p.Temp = temp; Color c = Heat(temp), b = Color.FromRgb((byte)(c.R * 0.55), (byte)(c.G * 0.55), (byte)(c.B * 0.55));
            foreach (GeometryModel3D g in p.Heat) { g.Material = Paint(b, false); ((MaterialGroup)g.Material).Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(70, c.R, c.G, c.B)))); }
        }
        void Place()
        {
            double y = yaw * Math.PI / 180, x = pitch * Math.PI / 180; Point3D at = new Point3D(dist * Math.Cos(x) * Math.Sin(y), dist * Math.Sin(x), dist * Math.Cos(x) * Math.Cos(y));
            cam.Position = at; cam.LookDirection = new Point3D(0, -0.1, 0) - at; cam.UpDirection = new Vector3D(0, 1, 0); Labels();
        }
        /// Screen position of a point, from the camera
        internal Point? Project(Point3D p)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 10 || h < 10) return null; Vector3D f = cam.LookDirection; f.Normalize(); Vector3D r = Vector3D.CrossProduct(f, cam.UpDirection); r.Normalize(); Vector3D u = Vector3D.CrossProduct(r, f);
            Vector3D d = p - cam.Position; double z = Vector3D.DotProduct(d, f); if (z < 0.1) return null; double s = 1 / Math.Tan(cam.FieldOfView * Math.PI / 360) / z; return new Point(w / 2 + Vector3D.DotProduct(d, r) * s * w / 2, h / 2 - Vector3D.DotProduct(d, u) * s * w / 2);
        }
        internal void Labels()
        {
            labels.Children.Clear(); foreach (CasePart p in Parts.Values.Where(x => x.Label != default(Point3D)))
            {
                Point? s = Project(p.Label); if (s == null) continue; Color c = Heat(p.Temp);
                Border b = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 3, 9, 4), Background = new SolidColorBrush(Color.FromArgb(225, 18, 20, 27)), BorderBrush = new SolidColorBrush(Color.FromArgb(200, c.R, c.G, c.B)), BorderThickness = new Thickness(1.2),
                    Child = new TextBlock { Text = p.Name + (double.IsNaN(p.Temp) ? "" : "  " + p.Temp.ToString("0") + "°"), Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.SemiBold } };
                b.Measure(new Size(400, 100)); Canvas.SetLeft(b, s.Value.X - b.DesiredSize.Width / 2); Canvas.SetTop(b, s.Value.Y - b.DesiredSize.Height / 2); labels.Children.Add(b);
            }
        }
        void Pick(Point at)
        {
            HitTestResult r = VisualTreeHelper.HitTest(view, at); RayMeshGeometry3DHitTestResult m = r as RayMeshGeometry3DHitTestResult; if (m == null) return;
            CasePart p = Parts.Values.FirstOrDefault(x => x.Hits.Contains(m.VisualHit as ModelVisual3D)); if (p != null && Picked != null) Picked(p);
        }
        /// Drawn only while visible, at most 30 times a second
        void Frame(object s, EventArgs e)
        {
            if (!IsVisible) { last = DateTime.Now; return; } double dt = (DateTime.Now - last).TotalSeconds; if (dt < 1 / 30.0) return; last = DateTime.Now; dt = Math.Min(dt, 0.2);
            idle += dt; if (idle > 6 && drag == null && SystemParameters.ClientAreaAnimation && !MainWindow.TestMode) { yaw += dt * 4; Place(); } // turns slowly by itself when left alone
            foreach (Tuple<AxisAngleRotation3D, string> f in fans) { double turns = f.Item2 == "gpu" ? GpuFanTurns : 0.6; if (double.IsNaN(turns)) turns = 0.6; f.Item1.Angle = (f.Item1.Angle + turns * 360 * dt) % 360; }
        }
    }

    internal partial class MainWindow
    {
        CaseView caseView; HwSample caseSample = new HwSample(); bool caseBusy; List<DiskItem> caseDisks; DateTime caseDisksAt; System.Windows.Threading.DispatcherTimer caseTimer; string casePick = "gpu";
        /// Made the first time the page opens
        async void LoadCase()
        {
            if (caseView == null)
            {
                caseView = new CaseView(); caseView.Picked = p => { casePick = p.Id; CaseInfo(); }; F<Border>("NView").Child = caseView;
                if (!Demo) { int used = 2, slots = 4; await Task.Run(() => { Bios b = Bios.Read(); if (b != null) { used = Math.Max(1, b.Modules().Count); slots = Math.Max(used, Math.Min(8, b.Slots)); } }); caseView.RamSticks = used; caseView.RamSlots = slots < 2 ? Math.Max(2, used) : slots; }
                caseView.Build(); string[] names = { "cpu", "cpu", "gpu", "s_gpu", "ram", "ram", "disk", "s_disk", "board", "s_board", "psu", "cs_psu", "fans", "cs_fans" }; for (int i = 0; i < names.Length; i += 2) caseView.Parts[names[i]].Name = L.T(names[i + 1]);
                caseTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) }; caseTimer.Tick += delegate { if (pages[24].IsVisible && !Window.IsActive && Window.WindowState == WindowState.Minimized) return; if (pages[24].IsVisible) CaseTick(); else caseTimer.Stop(); };
            }
            if (!Demo) { CaseTick(); caseTimer.Start(); }
        }
        async void CaseTick()
        {
            if (caseBusy || Demo) return; caseBusy = true;
            try
            {
                bool disks = caseDisks == null || (DateTime.Now - caseDisksAt).TotalSeconds > 60; HwSample s = null; List<DiskItem> d = caseDisks;
                await Task.Run(() => { s = SensorHub.Fast(caseSample, true); if (disks) d = SysInfo.Disks(); }); caseSample = s; if (disks) { caseDisks = d; caseDisksAt = DateTime.Now; }
                CaseValues(s, d);
            }
            catch (Exception e) { CrashLog.Write(e, "case"); }
            finally { caseBusy = false; }
        }
        static double Val(double v) { return double.IsNaN(v) || v <= 0 ? double.NaN : v; }
        internal void CaseValues(HwSample s, List<DiskItem> disks)
        {
            Func<double, string, string> u = (v, unit) => double.IsNaN(v) || v <= 0 ? "—" : (unit == "%" ? L.Pct(v.ToString("0")) : v.ToString("0") + " " + unit); Func<string, string, Row> row = (k, v) => new Row { Key = L.T(k), Value = v };
            double diskT = (disks ?? new List<DiskItem>()).Select(x => x.Rows.Where(r => r.Key == L.T("r_temp")).Select(r => { double t; return double.TryParse(r.Value.Split(' ')[0], out t) ? t : double.NaN; }).DefaultIfEmpty(double.NaN).First()).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Max();
            caseView.Show("cpu", Val(s.CpuTemp)); caseView.Show("gpu", Val(s.GpuTemp)); caseView.Show("disk", diskT); caseView.Show("ram", double.NaN);
            caseView.Parts["cpu"].Rows = new List<Row> { row("r_temp", u(s.CpuTemp, "°C")), row("sn_load", u(s.CpuLoad, "%")), row("sn_clock", u(s.CpuMhz, "MHz")), row("sn_pkg", u(s.CpuWatts, "W")) };
            caseView.Parts["gpu"].Rows = new List<Row> { row("r_temp", u(s.GpuTemp, "°C")), row("sn_hot", u(s.GpuHot, "°C")), row("sn_memtemp", u(s.VramTemp, "°C")), row("sn_load", u(s.GpuLoad, "%")), row("sn_clock", u(s.GpuMhz, "MHz")), row("sn_power", u(s.GpuWatts, "W")), row("sn_fan", s.FanPercent ? u(s.GpuFan, "%") : u(s.GpuFan, "RPM")) };
            caseView.Parts["ram"].Rows = new List<Row> { row("sn_load", u(s.RamLoad, "%")), row("sn_used", double.IsNaN(s.RamUsed) ? "—" : Util.Size((long)s.RamUsed)), row("cs_slots", caseView.RamSticks + " / " + caseView.RamSlots), row("r_temp", L.T("cs_nosensor")) };
            caseView.Parts["disk"].Rows = (disks ?? new List<DiskItem>()).Select(x => new Row { Key = x.Name, Value = x.Health + (x.Rows.Any(r => r.Key == L.T("r_temp")) ? " · " + x.Rows.First(r => r.Key == L.T("r_temp")).Value : "") }).ToList();
            foreach (string k in new string[] { "board", "psu" }) caseView.Parts[k].Rows = new List<Row> { row("r_temp", L.T("cs_nosensor")) };
            caseView.Parts["fans"].Rows = new List<Row> { row("cs_fanspeed", L.T("cs_nofan")) };
            // the card's fans turn at their real speed, slowed down so the eye can follow; zero when the card stops them
            caseView.GpuFanTurns = double.IsNaN(s.GpuFan) ? double.NaN : s.FanPercent ? s.GpuFan / 100 * 2.2 : s.GpuFan / 1000.0; caseView.Labels(); CaseInfo();
        }
        void CaseInfo()
        {
            CasePart p; if (caseView == null || !caseView.Parts.TryGetValue(casePick, out p)) return; Txt("NName").Text = p.Name; Txt("NGlyph").Text = p.Glyph; F<ItemsControl>("NRows").ItemsSource = p.Rows.ToList();
            Color c = CaseView.Heat(p.Temp); Txt("NHeat").Text = double.IsNaN(p.Temp) ? "" : p.Temp.ToString("0") + " °C"; Txt("NHeat").Foreground = new SolidColorBrush(c);
        }
    }
}
