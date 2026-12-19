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

    /// Small line graph without axes.
    public class Spark : FrameworkElement
    {
        public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register("Values", typeof(double[]), typeof(Spark), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public double[] Values { get { return (double[])GetValue(ValuesProperty); } set { SetValue(ValuesProperty, value); } }
        public const int Length = 60;
        /// Values are between 0 and 1; a short history starts at the right edge
        public void Push(double v) { List<double> l = new List<double>(Values ?? new double[0]); l.Add(Math.Max(0, Math.Min(1, v))); if (l.Count > Length) l.RemoveAt(0); Values = l.ToArray(); }
        protected override void OnRender(DrawingContext d)
        {
            double[] v = Values; double w = ActualWidth, h = ActualHeight; if (v == null || v.Length < 2 || w < 8 || h < 4) return; double step = w / (Length - 1), x0 = w - step * (v.Length - 1);
            Func<int, Point> at = i => new Point(x0 + i * step, h - 2 - (h - 4) * v[i]); StreamGeometry line = new StreamGeometry(), area = new StreamGeometry();
            Action<StreamGeometryContext> curve = s => { for (int i = 1; i < v.Length; i++) { Point a = at(i - 1), b = at(i); double m = (a.X + b.X) / 2; s.BezierTo(new Point(m, a.Y), new Point(m, b.Y), b, true, true); } };
            using (StreamGeometryContext s = line.Open()) { s.BeginFigure(at(0), false, false); curve(s); }
            using (StreamGeometryContext s = area.Open()) { s.BeginFigure(new Point(x0, h), true, true); s.LineTo(at(0), false, false); curve(s); s.LineTo(new Point(w, h), false, false); }
            Color c = ((SolidColorBrush)FindResource("Accent")).Color; d.DrawGeometry(new LinearGradientBrush(Color.FromArgb(70, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 90), null, area);
            d.DrawGeometry(null, new Pen((Brush)FindResource("AccentText"), 1.4) { LineJoin = PenLineJoin.Round }, line);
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
