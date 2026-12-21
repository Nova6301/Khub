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
        internal readonly List<GeometryModel3D> Heat = new List<GeometryModel3D>(); internal readonly List<GeometryModel3D> Hits = new List<GeometryModel3D>();
    }

    /// A generic PC case drawn in 3D. Parts take the colour of their temperature, the graphics card fans turn at their real speed.
    public class CaseView : Grid
    {
        readonly Viewport3D view = new Viewport3D { ClipToBounds = true }; readonly PerspectiveCamera cam = new PerspectiveCamera { FieldOfView = 38 }; readonly Canvas labels = new Canvas { IsHitTestVisible = false }; readonly Model3DGroup scene = new Model3DGroup(); readonly Dictionary<CasePart, Border> tags = new Dictionary<CasePart, Border>(); string tagText = "";
        internal readonly Dictionary<string, CasePart> Parts = new Dictionary<string, CasePart>(); readonly List<Tuple<AxisAngleRotation3D, string>> fans = new List<Tuple<AxisAngleRotation3D, string>>();
        double yaw = 34, pitch = 14, dist = 8.3, idle; Point? drag; DateTime last = DateTime.Now; bool moved; internal Action<CasePart> Picked; internal double GpuFanTurns = double.NaN; internal int RamSticks = 2, RamSlots = 4; internal bool Built;

        public CaseView()
        {
            view.Camera = cam; view.Children.Add(new ModelVisual3D { Content = scene }); Children.Add(view); Children.Add(labels); Background = Brushes.Transparent; Cursor = Cursors.SizeAll; Place();
            MouseLeftButtonDown += (s, e) => { drag = e.GetPosition(this); moved = false; CaptureMouse(); };
            MouseMove += (s, e) => { if (drag == null) return; Point p = e.GetPosition(this); Vector d = p - drag.Value; if (d.Length > 3) moved = true; yaw -= d.X * 0.45; pitch = Math.Max(-12, Math.Min(70, pitch + d.Y * 0.35)); drag = p; idle = 0; Place(); };
            MouseLeftButtonUp += (s, e) => { ReleaseMouseCapture(); if (!moved) Pick(e.GetPosition(this)); drag = null; };
            MouseWheel += (s, e) => { dist = Math.Max(6, Math.Min(16, dist - e.Delta / 240.0)); Place(); };
            SizeChanged += delegate { Labels(); };
        }
        /// Builds the model once the slots are known
        internal bool Laptop; Point3D target = new Point3D(0, -0.1, 0);
        internal CasePart P(string id) { return Part(id, ""); }
        internal void Turn(double degrees) { yaw += degrees; idle = 0; Place(); }
        internal void Build()
        {
            Built = true; Lights(); if (Laptop) { BuildLaptop(); return; }
            Color shell = Color.FromRgb(40, 43, 54), dark = Color.FromRgb(24, 26, 33), metal = Color.FromRgb(78, 82, 96), pcb = Color.FromRgb(22, 25, 31), steel = Color.FromRgb(120, 124, 136);
            // case: floor, roof with vents, back wall, front and rear panels, feet, the glass frame
            Add(null, Box(-2.15, -2.2, -1.05, 4.3, 0.06, 2.1), shell); Add(null, Box(-2.15, 2.14, -1.05, 4.3, 0.06, 2.1), shell); for (int i = 0; i < 12; i++) Add(null, Box(-1.9 + i * 0.32, 2.2, -0.9, 0.2, 0.012, 1.8), dark);
            Add(null, Box(-2.15, -2.2, -1.05, 4.3, 4.4, 0.06), dark); Add(null, Box(2.09, -2.2, -1.05, 0.06, 4.4, 2.1), shell); Add(null, Box(-2.15, -2.2, -1.05, 0.06, 4.4, 2.1), shell);
            foreach (double x in new double[] { -1.9, 1.7 }) foreach (double z in new double[] { -0.85, 0.65 }) Add(null, Box(x, -2.34, z, 0.25, 0.14, 0.2), dark);
            foreach (double y in new double[] { -2.2, 2.14 }) Add(null, Box(-2.15, y, 0.99, 4.3, 0.06, 0.06), metal); foreach (double x in new double[] { -2.15, 2.09 }) Add(null, Box(x, -2.2, 0.99, 0.06, 4.4, 0.06), metal);
            for (int i = 0; i < 16; i++) Glow(null, Box(2.11, -2.0 + i * 0.25, 0.93, 0.05, 0.22, 0.05), Rgb(i / 16.0)); // light strip down the front edge
            for (int i = 0; i < 7; i++) Add(null, Box(-2.16, 0.9 + i * 0.12, -0.6, 0.02, 0.05, 0.7), dark); // rear vents
            // the board: PCB, power stage heatsinks, I/O cover with light, slots, chipset
            CasePart board = Part("board", "\uE964"); Add(board, Box(-1.95, -1.0, -0.99, 3.0, 3.0, 0.05), pcb);
            Add(board, Box(-1.25, 1.72, -0.94, 1.4, 0.2, 0.16), metal); Add(board, Box(-1.5, 0.45, -0.94, 0.2, 1.47, 0.16), metal); for (int i = 0; i < 8; i++) Add(null, Box(-1.2 + i * 0.17, 1.92, -0.93, 0.06, 0.04, 0.14), steel);
            Add(board, Box(-1.95, 0.85, -0.94, 0.42, 1.1, 0.3), Color.FromRgb(34, 36, 46)); Glow(board, Box(-1.9, 0.95, -0.63, 0.05, 0.9, 0.01), Rgb(0.6));
            foreach (double y in new double[] { 0.25, -0.35 }) { Add(board, Box(-1.8, y, -0.94, 2.3, 0.08, 0.09), steel); Add(board, Box(-1.82, y - 0.01, -0.95, 2.34, 0.1, 0.02), metal); }
            Add(board, Box(0.35, -0.85, -0.94, 0.62, 0.45, 0.06), metal); Glow(board, Box(0.42, -0.6, -0.875, 0.48, 0.035, 0.01), Rgb(0.3)); Add(board, Box(0.92, 0.85, -0.94, 0.12, 0.6, 0.14), Color.FromRgb(40, 42, 52));
            // the processor: a liquid cooler's pump with a light ring, tubes, a radiator with two fans in the roof
            CasePart cpu = Part("cpu", "\uE950"); cpu.Label = new Point3D(-0.55, 1.1, 0.35); Add(cpu, Cylinder(new Point3D(-0.55, 1.1, -0.94), new Vector3D(0, 0, 0.3), 0.33, 40), Color.FromRgb(36, 38, 48), true);
            Glow(cpu, Cylinder(new Point3D(-0.55, 1.1, -0.64), new Vector3D(0, 0, 0.03), 0.34, 40), Rgb(0.0)); Add(cpu, Cylinder(new Point3D(-0.55, 1.1, -0.61), new Vector3D(0, 0, 0.02), 0.25, 40), Color.FromRgb(20, 20, 26), true);
            foreach (double x in new double[] { -0.78, -0.32 }) { Add(cpu, Cylinder(new Point3D(x, 1.32, -0.78), new Vector3D(0, 0.62, 0), 0.055, 14), Color.FromRgb(24, 25, 32)); Add(cpu, Cylinder(new Point3D(x, 1.92, -0.78), new Vector3D(0, 0, 0.25), 0.055, 14), Color.FromRgb(24, 25, 32)); }
            Add(cpu, Box(-1.75, 1.96, -0.8, 2.7, 0.14, 1.25), Color.FromRgb(26, 27, 34)); for (int i = 0; i < 26; i++) Add(null, Box(-1.72 + i * 0.104, 1.955, -0.78, 0.04, 0.005, 1.2), steel);
            CasePart cf = Part("fans", "\uE9CA"); foreach (double x in new double[] { -1.05, 0.25 }) Fan(cf, new Point3D(x, 1.86, -0.17), 0.52, new Vector3D(0, -1, 0), "case", (x + 1.05) / 4);
            // memory with light bars that run from stick to stick
            CasePart ram = Part("ram", "\uE9D9"); ram.Label = new Point3D(0.45, 1.78, 0.05);
            for (int i = 0; i < RamSlots; i++)
            {
                double x = 0.12 + i * 0.13; Add(null, Box(x - 0.01, 0.42, -0.95, 0.09, 1.3, 0.04), dark); if (i >= RamSticks) continue;
                Add(ram, Box(x, 0.45, -0.93, 0.07, 1.22, 0.34), Color.FromRgb(40, 42, 54), true); Add(ram, Box(x - 0.005, 0.55, -0.92, 0.08, 1.0, 0.3), Color.FromRgb(56, 58, 72)); for (int k = 0; k < 4; k++) Glow(ram, Box(x, 1.67, -0.93 + k * 0.085, 0.07, 0.07, 0.08), Rgb(i * 0.08 + k * 0.03));
            }
            // drives: a heatsink over the M.2 slot, an SSD on the power supply cover
            CasePart ssd = Part("disk", "\uEDA2"); ssd.Label = new Point3D(1.55, -1.2, 0.0); Add(ssd, Box(-1.6, -0.62, -0.94, 1.05, 0.18, 0.05), metal, true); Glow(ssd, Box(-1.55, -0.55, -0.885, 0.95, 0.02, 0.01), Rgb(0.45));
            Add(ssd, Box(1.2, -1.36, -0.65, 0.75, 0.05, 0.55), Color.FromRgb(42, 44, 56), true);
            // the graphics card upright: shroud, backplate, light bar and three fans
            CasePart gpu = Part("gpu", "\uE7F4"); gpu.Label = new Point3D(-0.35, -0.15, 0.95); Add(gpu, Box(-1.85, -1.25, 0.05, 2.75, 1.05, 0.42), Color.FromRgb(30, 32, 42), true); Add(gpu, Box(-1.87, -1.27, 0.0, 2.79, 1.09, 0.05), Color.FromRgb(62, 66, 80));
            Add(gpu, Box(-1.85, -1.25, 0.47, 2.75, 1.05, 0.02), Color.FromRgb(38, 40, 52)); for (int i = 0; i < 5; i++) Add(null, Box(-1.85 + i * 0.07, -1.25, 0.49, 0.03, 1.05, 0.01), steel);
            for (int i = 0; i < 12; i++) Glow(gpu, Box(-1.6 + i * 0.2, -0.22, 0.12, 0.17, 0.035, 0.3), Rgb(0.2 + i / 24.0)); Add(null, Box(-1.85, -0.35, -0.9, 0.08, 0.05, 0.95), dark); // riser cable to the slot
            foreach (double x in new double[] { -1.35, -0.48, 0.39 }) Fan(gpu, new Point3D(x, -0.72, 0.5), 0.38, new Vector3D(0, 0, 1), "gpu", (x + 1.35) / 3);
            for (int i = 0; i < 3; i++) Add(null, Cylinder(new Point3D(0.62 + i * 0.05, -0.2, 0.25), new Vector3D(0.3, -1.16, 0), 0.02, 8), Color.FromRgb(200, 200, 210)); // power cable
            for (int i = 0; i < 6; i++) Add(null, Cylinder(new Point3D(1.02, 1.0 + i * 0.07, -0.82), new Vector3D(0.95, 0, 0.6), 0.022, 8), Color.FromRgb(200, 200, 210)); // board cable to the grommet
            // the power supply cover with a light bar, a grille and the cable grommets
            CasePart psu = Part("psu", "\uE945"); Add(psu, Box(-2.09, -2.14, -0.99, 4.18, 0.78, 1.95), Color.FromRgb(26, 28, 36)); for (int i = 0; i < 9; i++) Add(null, Box(-1.9 + i * 0.12, -1.355, -0.6, 0.06, 0.005, 1.1), steel);
            for (int i = 0; i < 14; i++) Glow(psu, Box(-0.4 + i * 0.14, -1.8, 0.96, 0.12, 0.05, 0.01), Rgb(i / 14.0)); foreach (double y in new double[] { 0.9, -0.2 }) Add(null, Box(1.2, y, -0.99, 0.12, 0.45, 0.04), Color.FromRgb(10, 10, 14));
            // case fans: three in front, one at the back
            foreach (double y in new double[] { 1.45, 0.3, -0.85 }) Fan(cf, new Point3D(1.98, y, 0), 0.5, new Vector3D(-1, 0, 0), "case", 0.5 + y / 6); Fan(cf, new Point3D(-2.02, 1.35, -0.25), 0.48, new Vector3D(1, 0, 0), "case", 0.8);
            // tinted glass, drawn last so everything shows through
            GeometryModel3D glass = new GeometryModel3D(Box(-2.09, -2.14, 1.0, 4.18, 4.28, 0.02), new MaterialGroup { Children = { new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(22, 140, 160, 220))), new SpecularMaterial(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 60) } }); scene.Children.Add(glass);
            Start();
        }
        /// A laptop with its lid open; the deck is see-through so the parts inside show
        void BuildLaptop()
        {
            yaw = 18; pitch = 36; dist = 9.6; target = new Point3D(0, 0.0, -0.1); Color shell = Color.FromRgb(40, 43, 54), dark = Color.FromRgb(20, 21, 28), metal = Color.FromRgb(72, 77, 92), copper = Color.FromRgb(190, 120, 70);
            Add(null, Box(-2.2, -1.0, -1.5, 4.4, 0.05, 3.0), shell); foreach (double x in new double[] { -2.2, 2.15 }) Add(null, Box(x, -1.0, -1.5, 0.05, 0.25, 3.0), shell); Add(null, Box(-2.2, -1.0, -1.5, 4.4, 0.25, 0.05), shell); Add(null, Box(-2.2, -1.0, 1.45, 4.4, 0.25, 0.05), shell);
            for (int i = 0; i < 20; i++) Glow(null, Box(-1.9 + i * 0.19, -0.99, 1.5, 0.16, 0.03, 0.02), Rgb(i / 20.0)); // light strip along the front edge
            for (int i = 0; i < 10; i++) Add(null, Box(2.19, -0.95, -1.2 + i * 0.12, 0.02, 0.12, 0.06), dark); for (int i = 0; i < 18; i++) Glow(null, Box(-1.7 + i * 0.19, -0.95, -1.52, 0.15, 0.08, 0.02), Rgb(1 - i / 18.0)); // vents with light at the back
            Add(Part("board", "\uE964"), Box(-2.0, -0.95, -1.4, 4.0, 0.03, 1.7), Color.FromRgb(22, 34, 28));
            CasePart cpu = Part("cpu", "\uE950"), gpu = Part("gpu", "\uE7F4"), ram = Part("ram", "\uE9D9"), ssd = Part("disk", "\uEDA2"), bat = Part("battery", "\uE83F"), fans = Part("fans", "\uE9CA");
            cpu.Label = new Point3D(-0.35, -0.3, -0.75); gpu.Label = new Point3D(0.65, -0.3, -0.7); ram.Label = new Point3D(-1.05, -0.4, -0.05); ssd.Label = new Point3D(0.6, -0.45, 0.05); bat.Label = new Point3D(0, -0.45, 0.95);
            Add(cpu, Box(-0.65, -0.92, -1.0, 0.6, 0.08, 0.5), metal, true); Add(gpu, Box(0.3, -0.92, -1.0, 0.7, 0.08, 0.6), metal, true);
            foreach (double z in new double[] { -1.18, -1.05, -0.9 }) { Add(null, Cylinder(new Point3D(-1.55, -0.85, z), new Vector3D(1.25, 0, 0), 0.025, 10), copper); Add(null, Cylinder(new Point3D(0.6, -0.85, z), new Vector3D(1.0, 0, 0), 0.025, 10), copper); }
            for (int i = 0; i < Math.Min(2, Math.Max(1, RamSticks)); i++) { Add(ram, Box(-1.5, -0.92, -0.35 + i * 0.28, 0.75, 0.04, 0.22), Color.FromRgb(46, 50, 62), true); Glow(ram, Box(-1.5, -0.88, -0.35 + i * 0.28, 0.75, 0.01, 0.03), Rgb(0.1 * i)); }
            Add(ssd, Box(0.25, -0.92, -0.2, 0.75, 0.03, 0.2), Color.FromRgb(40, 44, 56), true); Add(bat, Box(-1.6, -0.95, 0.4, 3.2, 0.12, 0.95), Color.FromRgb(46, 50, 62), true); for (int i = 0; i < 4; i++) Add(null, Box(-1.55 + i * 0.8, -0.825, 0.45, 0.7, 0.005, 0.85), Color.FromRgb(30, 32, 42));
            foreach (double x in new double[] { -1.6, 1.6 }) Fan(fans, new Point3D(x, -0.85, -1.0), 0.36, new Vector3D(0, 1, 0), "case", x > 0 ? 0.5 : 0);
            // keys with a rainbow wave under them, and the touchpad
            for (int r = 0; r < 5; r++) for (int k = 0; k < 13; k++) Key(Box(-1.75 + k * 0.27, -0.76, -1.3 + r * 0.27, 0.22, 0.015, 0.22), Rgb(k / 13.0 + r * 0.02));
            Key(Box(-1.2, -0.76, 0.05, 2.4, 0.015, 0.2), Rgb(0.5)); Add(null, Box(-0.6, -0.76, 0.35, 1.2, 0.01, 0.8), Color.FromArgb(45, 120, 130, 160));
            // the lid with a hinge and a screen that shows a dashboard
            Add(null, Cylinder(new Point3D(-1.6, -0.78, -1.52), new Vector3D(3.2, 0, 0), 0.07, 16), dark);
            Transform3D lid = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), -14), new Point3D(0, -0.76, -1.5)); Add(null, Box(-2.2, -0.76, -1.6, 4.4, 2.9, 0.1), shell, false, false, lid);
            Glow(null, Box(-0.3, 0.5, -1.605, 0.6, 0.6, 0.005), Rgb(0.7), lid); // the logo on the back of the lid
            MeshGeometry3D face = new MeshGeometry3D { Positions = new Point3DCollection { new Point3D(-2.05, -0.6, -1.495), new Point3D(2.05, -0.6, -1.495), new Point3D(2.05, 2.0, -1.495), new Point3D(-2.05, 2.0, -1.495) }, TextureCoordinates = new PointCollection { new Point(0, 1), new Point(1, 1), new Point(1, 0), new Point(0, 0) }, TriangleIndices = new Int32Collection { 0, 1, 2, 0, 2, 3 } };
            MaterialGroup lit = new MaterialGroup { Children = { new DiffuseMaterial(Brushes.Black), new EmissiveMaterial(new ImageBrush(Screen())) } }; GeometryModel3D screen = new GeometryModel3D(face, lit) { BackMaterial = lit, Transform = lid }; scene.Children.Add(screen);
            GeometryModel3D deck = new GeometryModel3D(Box(-2.2, -0.8, -1.5, 4.4, 0.04, 3.0), new MaterialGroup { Children = { new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(36, 160, 170, 200))), new SpecularMaterial(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), 50) } }) { BackMaterial = new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(18, 160, 170, 200))) };
            scene.Children.Add(deck); Start();
        }
        /// What the laptop's screen shows: a small dashboard in Khub's colours
        static System.Windows.Media.Imaging.BitmapSource Screen()
        {
            DrawingVisual v = new DrawingVisual(); using (DrawingContext d = v.RenderOpen())
            {
                d.DrawRectangle(new LinearGradientBrush(Color.FromRgb(22, 18, 44), Color.FromRgb(8, 9, 14), 60), null, new Rect(0, 0, 820, 520)); d.DrawRectangle(new SolidColorBrush(Color.FromRgb(14, 15, 20)), null, new Rect(0, 0, 150, 520));
                for (int i = 0; i < 9; i++) d.DrawRoundedRectangle(new SolidColorBrush(i == 2 ? Color.FromRgb(60, 50, 140) : Color.FromRgb(30, 32, 42)), null, new Rect(16, 60 + i * 44, 118, 28), 8, 8);
                d.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(110, 92, 240), Color.FromRgb(154, 107, 247), 45), null, new Rect(16, 14, 32, 32), 8, 8);
                for (int i = 0; i < 3; i++) { Rect c = new Rect(170 + i * 214, 30, 200, 150); d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(26, 28, 38)), null, c, 14, 14); d.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromRgb(50, 54, 70)), 12), new Point(c.X + 140, c.Y + 75), 40, 40); d.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(154, 107, 247)), 12) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, new Point(c.X + 140, c.Y + 35), new Point(c.X + 178, c.Y + 62 + i * 14)); d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(200, 205, 220)), null, new Rect(c.X + 18, c.Y + 50, 60, 26), 6, 6); }
                Rect g = new Rect(170, 200, 628, 290); d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(26, 28, 38)), null, g, 14, 14); StreamGeometry s = new StreamGeometry(); using (StreamGeometryContext c = s.Open()) { c.BeginFigure(new Point(g.X + 20, g.Bottom - 60), false, false); for (int i = 1; i <= 40; i++) c.LineTo(new Point(g.X + 20 + i * 14.7, g.Bottom - 60 - 90 - 70 * Math.Sin(i / 5.0) * Math.Cos(i / 13.0)), true, true); }
                d.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(53, 208, 168)), 5) { LineJoin = PenLineJoin.Round }, s);
            }
            System.Windows.Media.Imaging.RenderTargetBitmap b = new System.Windows.Media.Imaging.RenderTargetBitmap(820, 520, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return b;
        }
        // ---- Light ----
        readonly List<Tuple<SolidColorBrush, double>> rgb = new List<Tuple<SolidColorBrush, double>>(); double hue, tint; PointLight inside; bool rgbOn = true;
        /// Rainbow lights that flow; off shows them in Khub's purple
        internal bool RgbOn { get { return rgbOn; } set { rgbOn = value; Colour(); } }
        SolidColorBrush Rgb(double phase) { SolidColorBrush b = new SolidColorBrush(Hsv(phase * 360)); rgb.Add(Tuple.Create(b, phase)); return b; }
        internal static Color Hsv(double h) { h = ((h % 360) + 360) % 360; double x = 1 - Math.Abs(h / 60 % 2 - 1); double[] c = h < 60 ? new double[] { 1, x, 0 } : h < 120 ? new double[] { x, 1, 0 } : h < 180 ? new double[] { 0, 1, x } : h < 240 ? new double[] { 0, x, 1 } : h < 300 ? new double[] { x, 0, 1 } : new double[] { 1, 0, x }; return Color.FromRgb((byte)(c[0] * 255), (byte)(c[1] * 255), (byte)(c[2] * 255)); }
        void Colour() { foreach (Tuple<SolidColorBrush, double> b in rgb) b.Item1.Color = rgbOn ? Hsv(hue + b.Item2 * 360) : Color.FromRgb(124, 104, 255); if (inside != null) { Color c = rgbOn ? Hsv(hue + 200) : Color.FromRgb(124, 104, 255); inside.Color = Color.FromRgb((byte)(c.R / 2), (byte)(c.G / 2), (byte)(c.B / 2)); } }
        void Lights()
        {
            Model3DGroup l = new Model3DGroup(); l.Children.Add(new AmbientLight(Color.FromRgb(96, 98, 114))); l.Children.Add(new DirectionalLight(Color.FromRgb(215, 215, 228), new Vector3D(-0.4, -0.7, -0.6))); l.Children.Add(new DirectionalLight(Color.FromRgb(70, 64, 110), new Vector3D(0.6, 0.3, 0.5)));
            inside = new PointLight(Color.FromRgb(40, 30, 80), new Point3D(0, 0.3, 0.2)) { Range = 5, ConstantAttenuation = 1, LinearAttenuation = 0.1 }; l.Children.Add(inside); scene.Children.Add(l);
        }
        /// A part that gives off light
        void Glow(CasePart part, MeshGeometry3D m, Brush b, Transform3D move = null)
        {
            GeometryModel3D g = new GeometryModel3D(m, new MaterialGroup { Children = { new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(16, 16, 20))), new EmissiveMaterial(b) } }) { Transform = move ?? Transform3D.Identity }; scene.Children.Add(g); GeometryModel3D v = g; if (part != null) part.Hits.Add(v);
        }
        /// A see-through key lit from below
        void Key(MeshGeometry3D m, SolidColorBrush b) { GeometryModel3D g = new GeometryModel3D(m, new MaterialGroup { Children = { new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(90, 30, 32, 40))), new EmissiveMaterial(b) { Color = Color.FromArgb(110, 255, 255, 255) } } }); scene.Children.Add(g); }
        static MeshGeometry3D Cylinder(Point3D a, Vector3D along, double r, int seg)
        {
            MeshGeometry3D m = new MeshGeometry3D(); Vector3D ax = along; ax.Normalize(); Vector3D u = Vector3D.CrossProduct(ax, Math.Abs(ax.Y) > 0.9 ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0)); u.Normalize(); Vector3D w = Vector3D.CrossProduct(ax, u);
            Func<double, Point3D> p = t => a + u * (Math.Cos(t) * r) + w * (Math.Sin(t) * r); Point3D b = a + along;
            for (int i = 0; i < seg; i++) { double t0 = i * 2 * Math.PI / seg, t1 = (i + 1) * 2 * Math.PI / seg; Quad(m, p(t0), p(t1), p(t1) + along, p(t0) + along); Quad(m, a, p(t1), p(t0), a); Quad(m, b, p(t0) + along, p(t1) + along, b); } return m;
        }
        void Start() { Colour(); Place(); CompositionTarget.Rendering += Frame; Unloaded += delegate { CompositionTarget.Rendering -= Frame; }; Loaded += delegate { CompositionTarget.Rendering -= Frame; CompositionTarget.Rendering += Frame; }; }
        /// Green when the battery holds most of its charge, orange when worn, red when it is time for a new one
        internal void Paint(string id, Color c) { CasePart p; if (!Parts.TryGetValue(id, out p)) return; Color b = Color.FromRgb((byte)(c.R * 0.55), (byte)(c.G * 0.55), (byte)(c.B * 0.55)); foreach (GeometryModel3D g in p.Heat) { MaterialGroup m = Paint(b, false); m.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(70, c.R, c.G, c.B)))); g.Material = m; } }
        internal static Color Wear(double health) { return double.IsNaN(health) ? Color.FromRgb(62, 66, 80) : health >= 80 ? Color.FromRgb(53, 200, 160) : health >= 60 ? Color.FromRgb(240, 168, 60) : Color.FromRgb(255, 80, 70); }
        CasePart Part(string id, string glyph) { CasePart p; if (!Parts.TryGetValue(id, out p)) Parts[id] = p = new CasePart { Id = id, Glyph = glyph }; return p; }
        static MaterialGroup Paint(Color c, bool glow)
        {
            MaterialGroup m = new MaterialGroup(); m.Children.Add(new DiffuseMaterial(new SolidColorBrush(c))); m.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(70, 70, 80)), 30));
            if (glow) m.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(150, c.R, c.G, c.B)))); return m;
        }
        void Add(CasePart part, MeshGeometry3D mesh, Color c, bool heat = false, bool glow = false, Transform3D move = null)
        {
            GeometryModel3D g = new GeometryModel3D(mesh, Paint(c, glow)) { BackMaterial = Paint(c, false), Transform = move ?? Transform3D.Identity }; scene.Children.Add(g); GeometryModel3D v = g;
            if (part != null) { part.Hits.Add(v); if (heat) part.Heat.Add(g); }
        }
        static MeshGeometry3D Box(double x, double y, double z, double w, double h, double d) { MeshGeometry3D m = BoxMesh(x, y, z, w, h, d); m.Freeze(); return m; }
        static MeshGeometry3D BoxMesh(double x, double y, double z, double w, double h, double d)
        {
            MeshGeometry3D m = new MeshGeometry3D(); Point3D[] c = { new Point3D(x, y, z), new Point3D(x + w, y, z), new Point3D(x + w, y + h, z), new Point3D(x, y + h, z), new Point3D(x, y, z + d), new Point3D(x + w, y, z + d), new Point3D(x + w, y + h, z + d), new Point3D(x, y + h, z + d) };
            int[][] faces = { new int[] { 4, 5, 6, 7 }, new int[] { 1, 0, 3, 2 }, new int[] { 0, 4, 7, 3 }, new int[] { 5, 1, 2, 6 }, new int[] { 3, 7, 6, 2 }, new int[] { 0, 1, 5, 4 } };
            foreach (int[] f in faces) { int b = m.Positions.Count; foreach (int i in f) m.Positions.Add(c[i]); foreach (int i in new int[] { 0, 1, 2, 0, 2, 3 }) m.TriangleIndices.Add(b + i); } return m;
        }
        /// A fan across its axis: a frame, a light ring, nine blades that turn and a hub
        void Fan(CasePart part, Point3D at, double r, Vector3D axis, string kind, double phase)
        {
            Vector3D u = Vector3D.CrossProduct(axis, Math.Abs(axis.Y) > 0.9 ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0)); u.Normalize(); Vector3D w = Vector3D.CrossProduct(axis, u); w.Normalize(); Vector3D n = axis; n.Normalize();
            Func<double, double, Point3D> p = (a, k) => at + u * (Math.Cos(a) * k) + w * (Math.Sin(a) * k); MeshGeometry3D frame = new MeshGeometry3D(), ring = new MeshGeometry3D(), hub = new MeshGeometry3D(), blades = new MeshGeometry3D(); const int seg = 40;
            for (int i = 0; i < seg; i++)
            {
                double a = i * 2 * Math.PI / seg, b = (i + 1) * 2 * Math.PI / seg; Quad(ring, p(a, r * 1.02), p(b, r * 1.02), p(b, r * 1.1), p(a, r * 1.1)); Quad(hub, at + n * 0.01, p(a, r * 0.3) + n * 0.01, p(b, r * 0.3) + n * 0.01, at + n * 0.01);
                Quad(frame, p(a, r * 1.1) - n * 0.02, p(b, r * 1.1) - n * 0.02, p(b, r * 1.2) - n * 0.02, p(a, r * 1.2) - n * 0.02);
            }
            for (int i = 0; i < 4; i++) { double a = i * Math.PI / 2 + Math.PI / 4; Quad(frame, p(a - 0.12, r * 1.2) - n * 0.02, p(a + 0.12, r * 1.2) - n * 0.02, p(a + 0.08, r * 1.55) - n * 0.02, p(a - 0.08, r * 1.55) - n * 0.02); } // square corners
            for (int i = 0; i < 9; i++) { double a = i * 2 * Math.PI / 9; Vector3D tilt = n * 0.035; Quad(blades, p(a - 0.15, r * 0.3) + tilt, p(a + 0.28, r * 0.3) - tilt, p(a + 0.5, r * 0.62) - tilt, p(a + 0.02, r * 0.62) + tilt); Quad(blades, p(a + 0.02, r * 0.62) + tilt, p(a + 0.5, r * 0.62) - tilt, p(a + 0.62, r * 0.99) - tilt, p(a + 0.12, r * 0.99) + tilt); }
            Add(part, frame, Color.FromRgb(24, 25, 32)); Glow(part, ring, Rgb(phase)); Add(part, hub, Color.FromRgb(28, 30, 38)); AxisAngleRotation3D turn = new AxisAngleRotation3D(axis, 0);
            MaterialGroup bm = new MaterialGroup { Children = { new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(215, 70, 74, 90))), new SpecularMaterial(new SolidColorBrush(Color.FromRgb(90, 90, 100)), 40) } }; GeometryModel3D g = new GeometryModel3D(blades, bm) { BackMaterial = bm, Transform = new RotateTransform3D(turn, at) };
            scene.Children.Add(g); GeometryModel3D v = g; part.Hits.Add(v); fans.Add(Tuple.Create(turn, kind));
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
            cam.Position = at; cam.LookDirection = target - at; cam.UpDirection = new Vector3D(0, 1, 0); Labels();
        }
        /// Screen position of a point, from the camera
        internal Point? Project(Point3D p)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 10 || h < 10) return null; Vector3D f = cam.LookDirection; f.Normalize(); Vector3D r = Vector3D.CrossProduct(f, cam.UpDirection); r.Normalize(); Vector3D u = Vector3D.CrossProduct(r, f);
            Vector3D d = p - cam.Position; double z = Vector3D.DotProduct(d, f); if (z < 0.1) return null; double s = 1 / Math.Tan(cam.FieldOfView * Math.PI / 360) / z; return new Point(w / 2 + Vector3D.DotProduct(d, r) * s * w / 2, h / 2 - Vector3D.DotProduct(d, u) * s * w / 2);
        }
        /// The name tags are made again only when their text changes; turning the model only moves them
        internal void Labels()
        {
            string now = string.Join("|", Parts.Values.Select(x => x.Name + x.Temp.ToString("0"))); if (now != tagText) { tagText = now; tags.Clear(); labels.Children.Clear(); }
            foreach (CasePart p in Parts.Values.Where(x => x.Label != default(Point3D)))
            {
                Point? s = Project(p.Label); Border old; if (tags.TryGetValue(p, out old)) { old.Visibility = s == null ? Visibility.Collapsed : Visibility.Visible; if (s != null) { Canvas.SetLeft(old, s.Value.X - old.DesiredSize.Width / 2); Canvas.SetTop(old, s.Value.Y - old.DesiredSize.Height / 2); } continue; } if (s == null) continue; Color c = Heat(p.Temp);
                Border b = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 3, 9, 4), Background = new SolidColorBrush(Color.FromArgb(225, 18, 20, 27)), BorderBrush = new SolidColorBrush(Color.FromArgb(200, c.R, c.G, c.B)), BorderThickness = new Thickness(1.2),
                    Child = new TextBlock { Text = p.Name + (double.IsNaN(p.Temp) ? "" : "  " + p.Temp.ToString("0") + "°"), Foreground = Brushes.White, FontSize = 12.5, FontWeight = FontWeights.SemiBold } };
                b.Measure(new Size(400, 100)); Canvas.SetLeft(b, s.Value.X - b.DesiredSize.Width / 2); Canvas.SetTop(b, s.Value.Y - b.DesiredSize.Height / 2); labels.Children.Add(b); tags[p] = b;
            }
        }
        void Pick(Point at)
        {
            HitTestResult r = VisualTreeHelper.HitTest(view, at); RayMeshGeometry3DHitTestResult m = r as RayMeshGeometry3DHitTestResult; if (m == null) return;
            CasePart p = Parts.Values.FirstOrDefault(x => x.Hits.Contains(m.ModelHit as GeometryModel3D)); if (p != null && Picked != null) Picked(p);
        }
        /// Drawn only while visible, at most 30 times a second
        void Frame(object s, EventArgs e)
        {
            if (!IsVisible) { last = DateTime.Now; return; } double dt = (DateTime.Now - last).TotalSeconds; if (dt < 1 / 30.0) return; last = DateTime.Now; dt = Math.Min(dt, 0.2);
            idle += dt; if (idle > 6 && drag == null && SystemParameters.ClientAreaAnimation && !MainWindow.TestMode) { yaw += dt * 4; Place(); } // turns slowly by itself when left alone
            foreach (Tuple<AxisAngleRotation3D, string> f in fans) { double turns = f.Item2 == "gpu" ? GpuFanTurns : 0.6; if (double.IsNaN(turns)) turns = 0.6; f.Item1.Angle = (f.Item1.Angle + turns * 360 * dt) % 360; }
            if (rgbOn && SystemParameters.ClientAreaAnimation) { hue = (hue + dt * 50) % 360; tint += dt; if (tint >= 1 / 15.0 && drag == null) { tint = 0; Colour(); } } // the colours flow around
        }
    }

    internal partial class MainWindow
    {
        CaseView caseView; HwSample caseSample = new HwSample(); bool caseBusy; List<DiskItem> caseDisks; BatteryInfo caseBattery; DateTime caseDisksAt; System.Windows.Threading.DispatcherTimer caseTimer; string casePick = "gpu";
        /// Made the first time the page opens
        async void LoadCase()
        {
            if (caseView == null)
            {
                caseView = new CaseView(); if (!Demo) caseView.Laptop = await Task.Run(() => Portable.Laptop); Txt("NSub").Text = L.T(caseView.Laptop ? "cs_sub_laptop" : "cs_sub"); caseView.Picked = p => { casePick = p.Id; CaseInfo(); }; F<Border>("NView").Child = caseView;
                if (!Demo) { int used = 2, slots = 4; await Task.Run(() => { Bios b = Bios.Read(); if (b != null) { used = Math.Max(1, b.Modules().Count); slots = Math.Max(used, Math.Min(8, b.Slots)); } }); caseView.RamSticks = used; caseView.RamSlots = slots < 2 ? Math.Max(2, used) : slots; }
                caseView.RgbOn = Opt("case_rgb", true); caseView.Build(); string[] names = { "cpu", "cpu", "gpu", "s_gpu", "ram", "ram", "disk", "s_disk", "board", "s_board", "psu", "cs_psu", "fans", "cs_fans", "battery", "bt_name" }; for (int i = 0; i < names.Length; i += 2) { CasePart p; if (caseView.Parts.TryGetValue(names[i], out p)) p.Name = L.T(names[i + 1]); }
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
                BatteryInfo bt = caseBattery; bool laptop = caseView.Laptop; await Task.Run(() => { s = SensorHub.Fast(caseSample, true); if (disks) { d = SysInfo.Disks(); if (laptop) bt = Portable.Battery(); } }); caseSample = s; if (disks) { caseDisks = d; caseDisksAt = DateTime.Now; caseBattery = bt; }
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
            caseView.P("cpu").Rows = new List<Row> { row("r_temp", u(s.CpuTemp, "°C")), row("sn_load", u(s.CpuLoad, "%")), row("sn_clock", u(s.CpuMhz, "MHz")), row("sn_pkg", u(s.CpuWatts, "W")) };
            caseView.P("gpu").Rows = new List<Row> { row("r_temp", u(s.GpuTemp, "°C")), row("sn_hot", u(s.GpuHot, "°C")), row("sn_memtemp", u(s.VramTemp, "°C")), row("sn_load", u(s.GpuLoad, "%")), row("sn_clock", u(s.GpuMhz, "MHz")), row("sn_power", u(s.GpuWatts, "W")), row("sn_fan", s.FanPercent ? u(s.GpuFan, "%") : u(s.GpuFan, "RPM")) };
            caseView.P("ram").Rows = new List<Row> { row("sn_load", u(s.RamLoad, "%")), row("sn_used", double.IsNaN(s.RamUsed) ? "—" : Util.Size((long)s.RamUsed)), row("cs_slots", caseView.RamSticks + " / " + caseView.RamSlots), row("r_temp", L.T("cs_nosensor")) };
            caseView.P("disk").Rows = (disks ?? new List<DiskItem>()).Select(x => new Row { Key = x.Name, Value = x.Health + (x.Rows.Any(r => r.Key == L.T("r_temp")) ? " · " + x.Rows.First(r => r.Key == L.T("r_temp")).Value : "") }).ToList();
            foreach (string k in new string[] { "board", "psu" }) caseView.P(k).Rows = new List<Row> { row("r_temp", L.T("cs_nosensor")) };
            caseView.P("fans").Rows = new List<Row> { row("cs_fanspeed", L.T("cs_nofan")) };
            if (caseView.Laptop) { BatteryInfo b = caseBattery; caseView.P("battery").Rows = b == null ? new List<Row>() : b.Rows(); caseView.Paint("battery", CaseView.Wear(b == null ? double.NaN : b.Health)); }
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
