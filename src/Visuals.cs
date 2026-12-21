using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Khub
{
    /// Ring that fills with a percentage.
    public class Gauge : FrameworkElement
    {
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register("Value", typeof(double), typeof(Gauge), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public double Value { get { return (double)GetValue(ValueProperty); } set { SetValue(ValueProperty, value); } }
        public string Icon { get; set; }
        static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        public void Set(double v)
        {
            v = double.IsNaN(v) ? 0 : Math.Max(0, Math.Min(100, v)); if (MainWindow.TestMode || !SystemParameters.ClientAreaAnimation || !IsVisible) { BeginAnimation(ValueProperty, null); Value = v; return; }
            BeginAnimation(ValueProperty, new DoubleAnimation(v, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        protected override void OnRender(DrawingContext d)
        {
            double size = Math.Min(ActualWidth, ActualHeight), w = size / 10, r = (size - w) / 2; if (size < 8) return; Point c = new Point(ActualWidth / 2, ActualHeight / 2);
            d.DrawEllipse(null, new Pen((Brush)FindResource("Raised"), w), c, r, r); double v = Math.Min(99.99, Value);
            if (v > 0.5)
            {
                Func<double, Point> at = p => new Point(c.X + r * Math.Sin(p * Math.PI / 50), c.Y - r * Math.Cos(p * Math.PI / 50));
                StreamGeometry g = new StreamGeometry(); using (StreamGeometryContext s = g.Open()) { s.BeginFigure(at(0), false, false); s.ArcTo(at(v), new Size(r, r), 0, v > 50, SweepDirection.Clockwise, true, false); }
                d.DrawGeometry(null, new Pen((Brush)FindResource(v >= 90 ? "Danger" : "AccentGrad"), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
            }
            if (string.IsNullOrEmpty(Icon)) return;
            FormattedText t = new FormattedText(Icon, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Icons, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size * 0.3, (Brush)FindResource("AccentText"), 1.0); d.DrawText(t, new Point(c.X - t.Width / 2, c.Y - t.Height / 2));
        }
    }

    /// Small label next to the mouse with the value under it
    internal static class Bubble
    {
        static System.Windows.Controls.ToolTip tip; static System.Windows.Controls.TextBlock text;
        public static FrameworkElement Build(FrameworkElement on, string s)
        {
            text = new System.Windows.Controls.TextBlock { Text = s, Foreground = (Brush)on.FindResource("Text"), FontWeight = FontWeights.SemiBold, FontSize = 12.5 };
            return new System.Windows.Controls.Border { Background = (Brush)on.FindResource("Raised"), BorderBrush = (Brush)on.FindResource("Accent"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 4, 9, 5), Child = text };
        }
        public static void Show(FrameworkElement on, string s, Point at)
        {
            if (MainWindow.TestMode) return; // never on the screen of someone who is working
            if (tip == null) { tip = new System.Windows.Controls.ToolTip { Content = Build(on, s), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), HasDropShadow = false, Placement = System.Windows.Controls.Primitives.PlacementMode.Relative, IsHitTestVisible = false }; }
            if (tip.PlacementTarget != on) { tip.IsOpen = false; tip.PlacementTarget = on; }
            text.Text = s; tip.HorizontalOffset = at.X + 12; tip.VerticalOffset = at.Y - 34; tip.IsOpen = true;
        }
        public static void Hide() { if (tip != null) tip.IsOpen = false; }
    }

    /// Small line graph without axes.
    public class Spark : FrameworkElement
    {
        public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register("Values", typeof(double[]), typeof(Spark), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public double[] Values { get { return (double[])GetValue(ValuesProperty); } set { SetValue(ValuesProperty, value); } }
        public const int Length = 60; double mouse = -1;
        /// Real range behind 0 and 1, and the unit: for the value under the mouse
        public static readonly DependencyProperty LoProperty = DependencyProperty.Register("Lo", typeof(double), typeof(Spark), new PropertyMetadata(0.0)), HiProperty = DependencyProperty.Register("Hi", typeof(double), typeof(Spark), new PropertyMetadata(100.0)), UnitProperty = DependencyProperty.Register("Unit", typeof(string), typeof(Spark), new PropertyMetadata("%"));
        public double Lo { get { return (double)GetValue(LoProperty); } set { SetValue(LoProperty, value); } }
        public double Hi { get { return (double)GetValue(HiProperty); } set { SetValue(HiProperty, value); } }
        public string Unit { get { return (string)GetValue(UnitProperty); } set { SetValue(UnitProperty, value); } }
        /// Value nearest to a horizontal position, or -1 left of the first one
        internal static int Nearest(int count, double x, double w) { double step = w / (Length - 1), x0 = w - step * (count - 1); return count < 2 || x < x0 - step ? -1 : Math.Max(0, Math.Min(count - 1, (int)Math.Round((x - x0) / step))); }
        internal string TextAt(int i) { string v = (Lo + Values[i] * (Hi - Lo)).ToString("0"); return Unit == "%" ? L.Pct(v) : v + " " + Unit; }
        internal void Hover(double x) { mouse = x; InvalidateVisual(); }
        protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e) { Hover(e.GetPosition(this).X); }
        protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e) { Hover(-1); Bubble.Hide(); }
        /// Values are between 0 and 1; a short history starts at the right edge
        public void Push(double v) { List<double> l = new List<double>(Values ?? new double[0]); l.Add(Math.Max(0, Math.Min(1, v))); if (l.Count > Length) l.RemoveAt(0); Values = l.ToArray(); }
        protected override void OnRender(DrawingContext d)
        {
            double[] v = Values; double w = ActualWidth, h = ActualHeight; d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); if (v == null || v.Length < 2 || w < 8 || h < 4) return; double step = w / (Length - 1), x0 = w - step * (v.Length - 1);
            Func<int, Point> at = i => new Point(x0 + i * step, h - 2 - (h - 4) * v[i]); StreamGeometry line = new StreamGeometry(), area = new StreamGeometry();
            Action<StreamGeometryContext> curve = s => { for (int i = 1; i < v.Length; i++) { Point a = at(i - 1), b = at(i); double m = (a.X + b.X) / 2; s.BezierTo(new Point(m, a.Y), new Point(m, b.Y), b, true, true); } };
            using (StreamGeometryContext s = line.Open()) { s.BeginFigure(at(0), false, false); curve(s); }
            using (StreamGeometryContext s = area.Open()) { s.BeginFigure(new Point(x0, h), true, true); s.LineTo(at(0), false, false); curve(s); s.LineTo(new Point(w, h), false, false); }
            Color c = ((SolidColorBrush)FindResource("Accent")).Color; d.DrawGeometry(new LinearGradientBrush(Color.FromArgb(70, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 90), null, area);
            d.DrawGeometry(null, new Pen((Brush)FindResource("AccentText"), 1.4) { LineJoin = PenLineJoin.Round }, line);
            int k = mouse < 0 ? -1 : Nearest(v.Length, mouse, w); if (k < 0) { if (mouse >= 0) Bubble.Hide(); return; }
            Point p = at(k); d.DrawLine(new Pen((Brush)FindResource("Muted"), 1) { DashStyle = DashStyles.Dot }, new Point(p.X, 0), new Point(p.X, h)); d.DrawEllipse((Brush)FindResource("Text"), new Pen((Brush)FindResource("Accent"), 2), p, 3, 3); Bubble.Show(this, TextAt(k), p);
        }
    }

    /// Opens and closes its content with a short motion
    public class Fold : System.Windows.Controls.Decorator
    {
        public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register("IsOpen", typeof(bool), typeof(Fold), new PropertyMetadata(true, (d, e) => ((Fold)d).Move()));
        public bool IsOpen { get { return (bool)GetValue(IsOpenProperty); } set { SetValue(IsOpenProperty, value); } }
        static readonly DependencyProperty PartProperty = DependencyProperty.Register("Part", typeof(double), typeof(Fold), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsMeasure, (d, e) => { UIElement c = ((Fold)d).Child; if (c != null) c.Opacity = (double)e.NewValue; }));
        double Part { get { return (double)GetValue(PartProperty); } }
        bool ready;
        public Fold() { ClipToBounds = true; Loaded += delegate { Dispatcher.BeginInvoke((Action)(() => ready = true), System.Windows.Threading.DispatcherPriority.ContextIdle); }; } // no motion while a page is being built
        public override UIElement Child { get { return base.Child; } set { base.Child = value; if (value != null && !IsOpen) { value.Opacity = 0; value.Visibility = Visibility.Collapsed; } } }
        void Move()
        {
            double to = IsOpen ? 1 : 0; if (IsOpen && Child != null) Child.Visibility = Visibility.Visible;
            if (!ready || !IsVisible || MainWindow.TestMode || !SystemParameters.ClientAreaAnimation) { BeginAnimation(PartProperty, null); SetValue(PartProperty, to); Done(); return; }
            DoubleAnimation a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(IsOpen ? 220 : 180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } }; a.Completed += delegate { Done(); }; BeginAnimation(PartProperty, a);
        }
        void Done() { if (!IsOpen && Child != null) Child.Visibility = Visibility.Collapsed; }
        protected override Size MeasureOverride(Size s) { if (Child == null) return new Size(); Child.Measure(new Size(s.Width, double.PositiveInfinity)); return new Size(Child.DesiredSize.Width, Child.DesiredSize.Height * Part); }
        protected override Size ArrangeOverride(Size s) { if (Child != null) { double h = Child.DesiredSize.Height; Child.Arrange(new Rect(0, -(1 - Part) * Math.Min(30, h), s.Width, h)); } return s; }
    }

    /// Header of a menu group that folds it; the choice is kept
    public class NavFold : System.Windows.Controls.Primitives.ToggleButton
    {
        internal static readonly Dictionary<string, string> Keys = new Dictionary<string, string>(); static readonly List<NavFold> all = new List<NavFold>(); static string marked = ""; static bool quiet; bool ready;
        /// The open page is in this group
        public static readonly DependencyProperty HoldsProperty = DependencyProperty.Register("Holds", typeof(bool), typeof(NavFold), new PropertyMetadata(false));
        public bool Holds { get { return (bool)GetValue(HoldsProperty); } set { SetValue(HoldsProperty, value); } }
        string Group { get { System.Windows.Data.CollectionViewGroup g = DataContext as System.Windows.Data.CollectionViewGroup; return g == null ? "" : Convert.ToString(g.Name); } }
        string Key { get { string k; return Keys.TryGetValue(Group, out k) ? "menu_" + k : null; } }
        public NavFold()
        {
            IsChecked = true;
            Loaded += delegate { if (ready) return; all.Add(this); int rare = Key == "menu_g_tools" || Key == "menu_g_clean" || Key == "menu_g_extra" ? 1 : 0; /* folded until somebody opens them */ if (Key != null) IsChecked = Group == marked || (MainWindow.TestMode ? rare : Settings.Int(Key, rare)) == 0; Holds = Group == marked; ready = true; };
            RoutedEventHandler save = delegate { if (ready && !quiet && Key != null) { Settings.Set(Key, IsChecked == true ? 0 : 1); if (!MainWindow.TestMode) Settings.Save(); } }; Checked += save; Unchecked += save;
        }
        /// A page opened from elsewhere unfolds its group
        internal static void Mark(string group) { marked = group; quiet = true; try { foreach (NavFold f in all) { f.Holds = f.Group == group; if (f.Holds) f.IsChecked = true; } } finally { quiet = false; } }
    }

    /// Drawing with the graphics card loads its driver into Khub, about half of all memory. Normal pages look the same without it.
    internal static class Render
    {
        static bool Small { get { System.Drawing.Rectangle b = System.Windows.Forms.Screen.AllScreens.Select(s => s.Bounds).OrderByDescending(s => (long)s.Width * s.Height).First(); return (long)b.Width * b.Height <= 2560L * 1440; } } // larger windows scroll better with the card
        public static void Normal() { RenderOptions.ProcessRenderMode = Small ? System.Windows.Interop.RenderMode.SoftwareOnly : System.Windows.Interop.RenderMode.Default; }
        public static void Fast() { RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.Default; }
        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr min, IntPtr max);
        /// Gives memory back that finished work left behind
        public static void Trim(bool away)
        {
            System.Threading.Tasks.Task.Run(() =>
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce; GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                if (away) using (System.Diagnostics.Process p = System.Diagnostics.Process.GetCurrentProcess()) SetProcessWorkingSetSize(p.Handle, new IntPtr(-1), new IntPtr(-1)); // Windows brings back what is needed
            });
        }
    }

    /// One physical core with its threads
    public class CoreTile : Notify
    {
        internal List<ThreadTile> Threads = new List<ThreadTile>(); public string Name { get; set; }
        public double Value { get { return Threads.Count == 0 ? 0 : Threads.Max(t => t.Value); } } // one full thread already keeps the core busy
        public string Percent { get { return L.Pct(Value.ToString("0")); } }
        public string Detail { get { ThreadTile t = Threads.OrderByDescending(x => x.Clock == null ? 0 : x.Clock.Value).FirstOrDefault(); return t == null || t.Clock == null ? "" : (t.Clock.Value / 1000).ToString("0.0") + " GHz"; } }
        public string Heat { get { ThreadTile t = Threads.FirstOrDefault(x => x.Temp != null); return t == null ? "" : t.Temp.Value.ToString("0") + " °C"; } }
        public string HeatVis { get { return Heat == "" ? "Collapsed" : "Visible"; } }
        internal void Refresh() { foreach (string p in new string[] { "Value", "Percent", "Detail", "Heat", "HeatVis" }) Raise(p); }
    }

    /// Place inside a list where the processor's cores are shown: its sensor group, or its stress test
    public class Slot : System.Windows.Controls.ContentControl
    {
        internal static FrameworkElement Sensors, Stress;
        public Slot() { Focusable = false; Loaded += delegate { Fill(); }; }
        void Fill()
        {
            System.Windows.Data.CollectionViewGroup g = DataContext as System.Windows.Data.CollectionViewGroup; StressCard c = DataContext as StressCard;
            FrameworkElement e = g != null && SensorHub.IsCpu(g.Name as string) ? Sensors : c != null && c.Id == "cpu" ? Stress : null; if (e == null || Content == e) return;
            System.Windows.Controls.Panel p = e.Parent as System.Windows.Controls.Panel; Slot old = e.Parent as Slot; if (p != null) p.Children.Remove(e); if (old != null) old.Content = null; Content = e;
        }
    }

    /// Which threads belong to the same core
    internal static class CpuMap
    {
        [StructLayout(LayoutKind.Sequential)] struct Info { public UIntPtr Mask; public int Relation; public ulong A, B; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetLogicalProcessorInformation([Out] Info[] data, ref int bytes);
        /// Thread numbers of every core; each thread alone if Windows does not say
        public static List<int[]> Cores(int threads)
        {
            List<int[]> r = new List<int[]>();
            if (!MainWindow.Demo)
            {
                int bytes = 0, size = Marshal.SizeOf(typeof(Info)); GetLogicalProcessorInformation(null, ref bytes); Info[] d = new Info[bytes / size];
                if (d.Length > 0 && GetLogicalProcessorInformation(d, ref bytes)) r = d.Where(x => x.Relation == 0).Select(x => Enumerable.Range(0, 64).Where(i => (x.Mask.ToUInt64() >> i & 1) != 0).ToArray()).OrderBy(x => x.DefaultIfEmpty(0).First()).ToList();
            }
            else r = Enumerable.Range(0, threads / 2).Select(i => new int[] { i * 2, i * 2 + 1 }).ToList();
            return r.Sum(x => x.Length) == threads ? r : Enumerable.Range(0, threads).Select(i => new int[] { i }).ToList();
        }
    }
}
