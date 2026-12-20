using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Khub
{
    public enum DisplayMode { Pixels, Motion, Ghosting, Gradient, Uniformity, Contrast, Sharpness, Fixer }

    /// Draws one display test. Needs no window, so it can be rendered offscreen.
    public class DisplayCanvas : FrameworkElement
    {
        static readonly Color[] Solid = { Colors.Black, Colors.White, Colors.Red, Color.FromRgb(0, 255, 0), Colors.Blue, Colors.Cyan, Colors.Magenta, Colors.Yellow };
        static readonly byte[] Greys = { 13, 26, 64, 128, 191, 255 };
        public DisplayMode Mode; public int Step; public long Frame; public int Speed = 8; public double Hz; public int Skips; public Point Spot = new Point(300, 300);
        readonly WriteableBitmap noise = new WriteableBitmap(64, 64, 96, 96, PixelFormats.Bgr32, null); readonly Random rnd = new Random(); readonly int[] px = new int[64 * 64];
        public int Steps { get { return Mode == DisplayMode.Pixels ? Solid.Length : Mode == DisplayMode.Uniformity ? Greys.Length : Mode == DisplayMode.Gradient ? 5 : Mode == DisplayMode.Contrast || Mode == DisplayMode.Sharpness ? 2 : Mode == DisplayMode.Motion || Mode == DisplayMode.Ghosting ? 3 : 1; } }
        public bool Animated { get { return Mode == DisplayMode.Motion || Mode == DisplayMode.Ghosting || Mode == DisplayMode.Fixer; } }
        static Brush B(byte r, byte g, byte b) { SolidColorBrush x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
        static Brush G(byte v) { return B(v, v, v); }
        double Dpi { get { PresentationSource s = PresentationSource.FromVisual(this); return s == null ? 1 : s.CompositionTarget.TransformToDevice.M11; } }
        void Text(DrawingContext c, string t, double x, double y, double size, Brush b)
        { c.DrawText(new FormattedText(t, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, b, 1), new Point(x, y)); }

        protected override void OnRender(DrawingContext c)
        {
            double w = ActualWidth, h = ActualHeight; Rect all = new Rect(0, 0, w, h); if (w < 1) return;
            switch (Mode)
            {
                case DisplayMode.Pixels: { Color k = Solid[Step % Solid.Length]; c.DrawRectangle(B(k.R, k.G, k.B), null, all); break; }
                case DisplayMode.Uniformity: c.DrawRectangle(G(Greys[Step % Greys.Length]), null, all); break;
                case DisplayMode.Gradient: Gradient(c, w, h); break;
                case DisplayMode.Contrast: Contrast(c, w, h); break;
                case DisplayMode.Sharpness: Sharp(c, w, h); break;
                case DisplayMode.Motion: Motion(c, w, h); break;
                case DisplayMode.Ghosting: Ghost(c, w, h); break;
                case DisplayMode.Fixer:
                    c.DrawRectangle(Brushes.Black, null, all); for (int i = 0; i < px.Length; i++) { int r = rnd.Next(8); px[i] = ((r & 1) * 0xFF0000) | ((r >> 1 & 1) * 0xFF00) | ((r >> 2 & 1) * 0xFF); }
                    noise.WritePixels(new Int32Rect(0, 0, 64, 64), px, 256, 0); c.DrawImage(noise, new Rect(Spot.X - 110, Spot.Y - 110, 220, 220)); break;
            }
        }
        void Gradient(DrawingContext c, double w, double h)
        {
            Color[] to = { Colors.White, Colors.Red, Color.FromRgb(0, 255, 0), Colors.Blue };
            if (Step % 5 == 0) for (int i = 0; i < 4; i++) c.DrawRectangle(new LinearGradientBrush(Colors.Black, to[i], 0), null, new Rect(0, h / 4 * i, w, h / 4 + 1)); else c.DrawRectangle(new LinearGradientBrush(Colors.Black, to[Step % 5 - 1], 0), null, new Rect(0, 0, w, h));
        }
        void Contrast(DrawingContext c, double w, double h)
        {
            bool dark = Step % 2 == 0; c.DrawRectangle(G((byte)(dark ? 0 : 255)), null, new Rect(0, 0, w, h)); double s = Math.Min(w / 6.5, h / 4);
            for (int i = 0; i < 15; i++) { int v = i + 1; double x = w / 2 + (i % 5 - 2.5) * s * 1.1, y = h / 2 + (i / 5 - 1.5) * s * 1.1; c.DrawRectangle(G((byte)(dark ? v : 255 - v)), null, new Rect(x, y, s, s)); Text(c, (dark ? v : 255 - v).ToString(), x + 6, y + 4, 13, G((byte)(dark ? 70 : 185))); }
        }
        void Sharp(DrawingContext c, double w, double h)
        {
            double d = 1 / Dpi; bool dark = Step % 2 == 1; Brush bg = G((byte)(dark ? 0 : 255)), fg = G((byte)(dark ? 255 : 0)); c.DrawRectangle(bg, null, new Rect(0, 0, w, h)); double q = Math.Min(w / 4.6, h / 2.6);
            for (int k = 0; k < 4; k++)
            {
                double x0 = Math.Round((w / 2 + (k - 2) * q * 1.12) / d) * d, y0 = Math.Round(h * 0.1 / d) * d; int n = (int)(q / d / 2); StreamGeometry g = new StreamGeometry();
                using (StreamGeometryContext o = g.Open()) for (int i = 0; i < n; i++)
                { Rect r = k == 0 ? new Rect(x0 + i * 2 * d, y0, d, q) : k == 1 ? new Rect(x0, y0 + i * 2 * d, q, d) : k == 2 ? new Rect(x0 + i * 4 * d, y0, 2 * d, q) : new Rect(x0, y0 + i * 4 * d, q, 2 * d); if (k > 1 && i * 2 >= n) break; o.BeginFigure(r.TopLeft, true, true); o.LineTo(r.TopRight, false, false); o.LineTo(r.BottomRight, false, false); o.LineTo(r.BottomLeft, false, false); }
                g.Freeze(); c.DrawGeometry(fg, null, g);
            }
            double ty = h * 0.1 + q + 30; foreach (double size in new double[] { 8, 9, 10, 11, 12, 14, 16, 20, 26 }) { Text(c, size + " px  The quick brown fox jumps over the lazy dog  0123456789", w * 0.08, ty, size, fg); ty += size * 1.75; }
        }
        static readonly Brush[] MotionBg = { B(20, 22, 28), B(120, 124, 132), B(225, 228, 234) };
        void Motion(DrawingContext c, double w, double h)
        {
            double d = 1 / Dpi; Brush bg = MotionBg[Step % 3], fg = Step % 3 == 2 ? Brushes.Black : Brushes.White; c.DrawRectangle(bg, null, new Rect(0, 0, w, h)); int rows = 3; double rh = (h - 120) / rows; Pen line = new Pen(G((byte)(Step % 3 == 2 ? 190 : 60)), 1);
            for (int r = 0; r < rows; r++)
            {
                int div = 1 << r; double y = 70 + rh * r; long f = Frame / div * div; double px_ = f * (double)Speed * d;
                for (double x = -(px_ % 160); x < w; x += 160) c.DrawLine(line, new Point(x, y + rh - 14), new Point(x, y + 14)); // moving grid
                double s = Math.Min(rh * 0.42, 90), span = w + s * 4; Saucer(c, px_ % span - s * 2, y + rh / 2, s);
                Text(c, (Hz / div).ToString("0") + " FPS", 24, y + 8, 18, fg);
            }
            Text(c, string.Format(L.T("dt_motion"), Hz.ToString("0.0"), Speed, (Speed * Hz).ToString("0"), Skips), 24, 22, 18, Skips > 0 ? B(229, 103, 95) : fg);
        }
        static void Saucer(DrawingContext c, double x, double y, double s)
        {
            c.DrawEllipse(B(150, 215, 255), new Pen(Brushes.Black, 1.5), new Point(x, y - s * 0.16), s * 0.42, s * 0.42); c.DrawEllipse(B(110, 92, 240), new Pen(Brushes.Black, 2), new Point(x, y + s * 0.08), s, s * 0.3); c.DrawEllipse(B(169, 158, 255), null, new Point(x, y), s * 0.66, s * 0.12);
            for (int i = -2; i <= 2; i++) c.DrawEllipse(i % 2 == 0 ? B(255, 214, 90) : B(255, 90, 90), new Pen(Brushes.Black, 1), new Point(x + i * s * 0.34, y + s * (0.22 - 0.02 * i * i)), s * 0.07, s * 0.07); c.DrawEllipse(Brushes.Black, null, new Point(x - s * 0.13, y - s * 0.28), s * 0.04, s * 0.06); c.DrawEllipse(Brushes.Black, null, new Point(x + s * 0.13, y - s * 0.28), s * 0.04, s * 0.06);
        }
        void Ghost(DrawingContext c, double w, double h)
        {
            byte[][] sets = { new byte[] { 0, 64, 128, 255 }, new byte[] { 30, 50, 90, 130 }, new byte[] { 255, 200, 150, 60 } }; byte[] bg = sets[Step % 3]; double d = 1 / Dpi, rh = h / 4;
            for (int r = 0; r < 4; r++)
            {
                c.DrawRectangle(G(bg[r]), null, new Rect(0, rh * r, w, rh + 1)); double s = Math.Min(rh * 0.5, 120), x = Frame * (double)Speed * d % (w + s * 4) - s * 2, y = rh * (r + 0.5) - s / 2;
                for (int k = 0; k < 3; k++) c.DrawRectangle(G(bg[(r + 1 + k) % 4]), null, new Rect(x + k * s * 1.25, y, s, s));
            }
            Text(c, string.Format(L.T("dt_motion"), Hz.ToString("0.0"), Speed, (Speed * Hz).ToString("0"), Skips), 24, 16, 17, B(169, 158, 255));
        }
    }

    internal class ScreenItem
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string dev, int mode, byte[] dm);
        public System.Windows.Forms.Screen Screen; public int Hz, Number; public System.Drawing.Rectangle Bounds;
        public override string ToString() { return string.Format(L.T("dt_screen"), Number, Screen.Bounds.Width + " × " + Screen.Bounds.Height, Hz) + (Screen.Primary ? " · " + L.T("def") : ""); }
        public static List<ScreenItem> All()
        {
            return System.Windows.Forms.Screen.AllScreens.Select((s, i) => { byte[] d = new byte[220]; d[68] = 220; int hz = EnumDisplaySettings(s.DeviceName, -1, d) ? BitConverter.ToInt32(d, 184) : 0; return new ScreenItem { Screen = s, Bounds = s.Bounds, Hz = hz, Number = i + 1 }; }).ToList();
        }
    }

    /// Full screen host: arrows or clicks change the pattern, Esc leaves.
    internal static class DisplayWindow
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint f);
        public static DisplayCanvas Current; // for tests
        public static void Show(Window owner, DisplayMode mode, ScreenItem on)
        {
            DisplayCanvas cv = Current = new DisplayCanvas { Mode = mode }; TextBlock hint = new TextBlock { Text = L.T("dt_hint") + (cv.Animated && mode != DisplayMode.Fixer ? "   " + L.T("dt_hint2") : mode == DisplayMode.Fixer ? "   " + L.T("dt_hint3") : ""), FontSize = 16, Foreground = Brushes.White };
            Border tip = new Border { Child = hint, Background = new SolidColorBrush(Color.FromArgb(215, 15, 17, 22)), CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 10, 18, 10), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 40), IsHitTestVisible = false };
            Grid g = new Grid { Background = Brushes.Black }; g.Children.Add(cv); g.Children.Add(tip); System.Drawing.Rectangle r = on.Bounds;
            Window w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Topmost = true, ShowInTaskbar = false, Content = g, Title = "Khub", ShowActivated = !MainWindow.TestMode, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Width = 400, Height = 300, FontFamily = owner.FontFamily, Cursor = mode == DisplayMode.Fixer ? Cursors.SizeAll : Cursors.None, UseLayoutRounding = true };
            Action<int> go = k => { cv.Step = (cv.Step + k + cv.Steps) % cv.Steps; cv.Skips = 0; cv.InvalidateVisual(); }; TimeSpan last = TimeSpan.Zero; Queue<double> dt = new Queue<double>(); double sum = 0; int warm = 0;
            EventHandler frame = (s, e) =>
            {
                TimeSpan now = ((RenderingEventArgs)e).RenderingTime; if (now == last) return; double d = (now - last).TotalSeconds; last = now; if (d > 1) return;
                double avg = dt.Count > 0 ? sum / dt.Count : d; if (++warm > 60 && d > avg * 1.6) { cv.Skips += (int)Math.Round(d / avg) - 1; cv.Frame += (int)Math.Round(d / avg) - 1; } else { dt.Enqueue(d); sum += d; if (dt.Count > 120) sum -= dt.Dequeue(); }
                cv.Hz = dt.Count / Math.Max(1e-6, sum); cv.Frame++; cv.InvalidateVisual();
            };
            w.SourceInitialized += delegate { SetWindowPos(new WindowInteropHelper(w).Handle, new IntPtr(-1), r.X, r.Y, r.Width, r.Height, 0x40); };
            w.Loaded += delegate { if (cv.Animated) CompositionTarget.Rendering += frame; if (!MainWindow.TestMode) w.Activate(); tip.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(500)) { BeginTime = TimeSpan.FromSeconds(4) }); };
            w.Closed += delegate { CompositionTarget.Rendering -= frame; };
            w.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) w.Close(); else if (e.Key == Key.Right || e.Key == Key.Space) go(1); else if (e.Key == Key.Left) go(-1); else if (e.Key == Key.Up) cv.Speed = Math.Min(64, cv.Speed + 2); else if (e.Key == Key.Down) cv.Speed = Math.Max(2, cv.Speed - 2);
            };
            w.MouseDown += (s, e) => { if (mode == DisplayMode.Fixer) { cv.Spot = e.GetPosition(cv); if (e.RightButton == MouseButtonState.Pressed) w.Close(); } else go(e.ChangedButton == MouseButton.Right ? -1 : 1); };
            w.MouseMove += (s, e) => { if (mode == DisplayMode.Fixer && e.LeftButton == MouseButtonState.Pressed) cv.Spot = e.GetPosition(cv); };
            Render.Fast(); try { w.ShowDialog(); } finally { if (!MainWindow.OverlayOn) Render.Normal(); } if (!MainWindow.TestMode) owner.Activate();
        }
    }
}
