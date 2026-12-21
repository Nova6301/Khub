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
        // ---- Motion: several frame rates side by side, in the style of the well-known UFO test ----
        public int Pps = 960, Ufos = 3; public double ScreenHz; public long LastSkip = -100000;
        public static readonly int[] Speeds = { 120, 240, 480, 720, 960, 1440, 1920, 2880 };
        static readonly string[] Sprite = {
            "........kkkkkkkk........", "......kkbbbbbbbbkk......", ".....kbbbggggggbbbk.....", "....kbbbgwkggwkgbbbk....", "....kbbbggggggggbbbk....", "....kbbbbgGGGGgbbbbk....", "..kkkkkkkkkkkkkkkkkkkk..",
            ".krrrrrrrrrrrrrrrrrrrrk.", "krryrryrryrryrryrryrrrrk", "kRRRRRRRRRRRRRRRRRRRRRRk", ".kkRRRRRRRRRRRRRRRRRRkk.", "...kkkkkkkkkkkkkkkkkk...", "......kk........kk......", ".....kk..........kk....." };
        static BitmapSource ufo; BitmapSource stars; Size starSize;
        /// The saucer as pixel art, drawn here; one pixel of the picture is one block on screen
        internal static BitmapSource Ufo()
        {
            if (ufo != null) return ufo; Dictionary<char, int> pal = new Dictionary<char, int> { { 'k', unchecked((int)0xFF000000) }, { 'b', unchecked((int)0xFFA6DCFF) }, { 'g', unchecked((int)0xFF4FD34F) }, { 'G', unchecked((int)0xFF2E8B2E) }, { 'w', -1 }, { 'r', unchecked((int)0xFFE8302A) }, { 'R', unchecked((int)0xFFA51E1A) }, { 'y', unchecked((int)0xFFFFE04A) }, { '.', 0 } };
            int w = Sprite[0].Length, h = Sprite.Length; int[] p = new int[w * h]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) p[y * w + x] = pal[Sprite[y][x]];
            WriteableBitmap b = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null); b.WritePixels(new Int32Rect(0, 0, w, h), p, w * 4, 0); b.Freeze(); return ufo = b;
        }
        /// A fixed sky, made once for each size
        BitmapSource Sky(int w, int h)
        {
            w = Math.Max(1, w); h = Math.Max(1, h); if (stars != null && starSize == new Size(w, h)) return stars; Random r = new Random(7); DrawingVisual v = new DrawingVisual();
            using (DrawingContext c = v.RenderOpen())
            {
                c.DrawRectangle(B(6, 7, 14), null, new Rect(0, 0, w, h));
                for (int i = 0; i < 12; i++) { Color k = i % 3 == 0 ? Color.FromArgb(40, 120, 90, 200) : i % 3 == 1 ? Color.FromArgb(30, 200, 110, 70) : Color.FromArgb(28, 70, 120, 220); c.DrawEllipse(new RadialGradientBrush(k, Color.FromArgb(0, k.R, k.G, k.B)), null, new Point(r.NextDouble() * w, r.NextDouble() * h), 60 + r.NextDouble() * 120, 30 + r.NextDouble() * 50); }
                for (int i = 0, n = w * h / 140; i < n; i++)
                {
                    double t = r.NextDouble(); Color k = t < 0.15 ? Color.FromRgb(255, 190, 140) : t < 0.35 ? Color.FromRgb(170, 200, 255) : Color.FromRgb(255, 255, 255); byte a = (byte)(60 + r.Next(196)); double s = r.NextDouble() < 0.94 ? 0.5 + r.NextDouble() * 0.9 : 1.4 + r.NextDouble() * 1.6; Point at = new Point(r.NextDouble() * w, r.NextDouble() * h);
                    if (s > 1.6) c.DrawEllipse(new RadialGradientBrush(Color.FromArgb(120, k.R, k.G, k.B), Color.FromArgb(0, k.R, k.G, k.B)), null, at, s * 3, s * 3); c.DrawEllipse(new SolidColorBrush(Color.FromArgb(a, k.R, k.G, k.B)), null, at, s, s);
                }
            }
            RenderTargetBitmap b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); starSize = new Size(w, h); return stars = b;
        }
        /// Pixels per frame: whole pixels only, so every frame moves the same distance
        public int PerFrame { get { double hz = Hz > 20 ? Hz : ScreenHz > 20 ? ScreenHz : 60; return Math.Max(1, (int)Math.Round(Pps / hz)); } }
        public string Status { get { return Frame - LastSkip < Math.Max(60, Hz * 2) && Frame > 120 ? "skip" : Frame < 90 || Hz < 20 ? "wait" : ScreenHz > 0 && Math.Abs(Hz - ScreenHz) > ScreenHz * 0.04 ? "slow" : "ready"; } }
        void Motion(DrawingContext c, double w, double h)
        {
            double d = 1 / Dpi; int kind = Step % 3; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor); c.DrawRectangle(B(0, 0, 0), null, new Rect(0, 0, w, h)); if (w < 320 || h < 240) return; // the window is still being placed
            double rowH = Math.Max(24, Math.Floor(Math.Min(160, (h - 300) / 3))), gap = 14, top = Math.Max(70, (h - (rowH * 3 + gap * 2 + 190)) / 2); int s = Math.Max(2, (int)(rowH / d * 0.62 / Sprite.Length)), uw = Sprite[0].Length * s, uh = Sprite.Length * s; int ppf = PerFrame; double hz = Hz > 20 ? Hz : ScreenHz;
            c.DrawText(Fmt(L.T("dt_ufo"), 26, B(90, 230, 90), FontWeights.Bold), new Point(32, top - 52));
            for (int r = 0; r < 3; r++)
            {
                Rect row = new Rect(0, top + r * (rowH + gap), w, rowH); if (kind == 0) c.DrawImage(Sky((int)Math.Ceiling(w), (int)rowH), row); else c.DrawRectangle(kind == 1 ? B(0, 0, 0) : B(128, 128, 128), null, row);
                int div = 1 << r; long f = Frame / div * div; long wide = (long)(w / d) + uw, px = f * ppf;
                for (int k = 0; k < Ufos; k++) { long x = (px + k * wide / Ufos) % wide - uw; c.DrawImage(Ufo(), new Rect(x * d, row.Y + (rowH - uh * d) / 2, uw * d, uh * d)); }
                string label = hz > 0 ? (hz / div).ToString("0") + " fps" : "…"; c.DrawText(Fmt(label, 30, Brushes.Black, FontWeights.Bold), new Point(34, row.Y + 13)); c.DrawText(Fmt(label, 30, Brushes.White, FontWeights.Bold), new Point(32, row.Y + 11));
            }
            double y = top + rowH * 3 + gap * 2 + 24, bw = Math.Min(960, w - 64), x0 = (w - bw) / 2, cell = (bw - 30) / 4; string[][] box = { new string[] { L.T("dt_fr"), hz > 0 ? Hz.ToString("0") + " fps" : "…" }, new string[] { L.T("dt_rr"), ScreenHz > 0 ? ScreenHz.ToString("0") + " Hz" : "?" }, new string[] { L.T("dt_ppf"), ppf.ToString() }, new string[] { L.T("dt_pps"), (ppf * hz).ToString("0") } };
            for (int i = 0; i < 4; i++)
            {
                Rect b = new Rect(x0 + i * (cell + 10), y, cell, 52); c.DrawRoundedRectangle(B(48, 48, 52), null, b, 8, 8); FormattedText k = Fmt(box[i][0], 13, Brushes.White, FontWeights.SemiBold); k.MaxTextWidth = cell * 0.42; k.TextAlignment = TextAlignment.Right; c.DrawText(k, new Point(b.X + 8, b.Y + (52 - k.Height) / 2));
                FormattedText v = Fmt(box[i][1], 28, Brushes.White, FontWeights.Bold); v.MaxTextWidth = cell * 0.56; v.MaxLineCount = 1; c.DrawText(v, new Point(b.X + cell * 0.46 + 6, b.Y + (52 - v.Height) / 2));
            }
            string st = Status; Brush col = st == "ready" ? B(10, 140, 30) : st == "skip" ? B(200, 50, 40) : st == "slow" ? B(200, 120, 20) : B(90, 90, 96); Rect bar = new Rect(x0, y + 64, bw, 70); c.DrawRoundedRectangle(col, null, bar, 8, 8);
            FormattedText t = Fmt(L.T("dt_st_" + st) + (st == "skip" ? " · " + Skips : ""), 30, Brushes.White, FontWeights.Bold); c.DrawText(t, new Point(bar.X + (bw - t.Width) / 2, bar.Y + (70 - t.Height) / 2));
            FormattedText hint = Fmt(L.T("dt_ufo_keys"), 14, B(150, 150, 160), FontWeights.Normal); c.DrawText(hint, new Point((w - hint.Width) / 2, bar.Bottom + 14));
        }
        FormattedText Fmt(string s, double size, Brush b, FontWeight wt) { return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, wt, FontStretches.Normal), size, b, 1); }
        void Ghost(DrawingContext c, double w, double h)
        {
            byte[][] sets = { new byte[] { 0, 64, 128, 255 }, new byte[] { 30, 50, 90, 130 }, new byte[] { 255, 200, 150, 60 } }; byte[] bg = sets[Step % 3]; double d = 1 / Dpi, rh = h / 4;
            for (int r = 0; r < 4; r++)
            {
                c.DrawRectangle(G(bg[r]), null, new Rect(0, rh * r, w, rh + 1)); double s = Math.Min(rh * 0.5, 120), x = Frame * (double)Speed * d % (w + s * 4) - s * 2, y = rh * (r + 0.5) - s / 2;
                for (int k = 0; k < 3; k++) c.DrawRectangle(G(bg[(r + 1 + k) % 4]), null, new Rect(x + k * s * 1.25, y, s, s));
            }
            Text(c, string.Format(L.T("dt_motion"), Hz.ToString("0.0"), Speed, (Speed * Hz).ToString("0"), Skips), 24, 16, 17, B(118, 207, 255));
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
            DisplayCanvas cv = Current = new DisplayCanvas { Mode = mode, ScreenHz = on.Hz }; TextBlock hint = new TextBlock { Text = L.T("dt_hint") + (cv.Animated && mode != DisplayMode.Fixer ? "   " + L.T("dt_hint2") : mode == DisplayMode.Fixer ? "   " + L.T("dt_hint3") : ""), FontSize = 16, Foreground = Brushes.White };
            Border tip = new Border { Child = hint, Background = new SolidColorBrush(Color.FromArgb(215, 15, 17, 22)), CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 10, 18, 10), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 40), IsHitTestVisible = false };
            Grid g = new Grid { Background = Brushes.Black }; g.Children.Add(cv); g.Children.Add(tip); System.Drawing.Rectangle r = on.Bounds;
            Window w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Topmost = true, ShowInTaskbar = false, Content = g, Title = "Khub", ShowActivated = !MainWindow.TestMode, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Width = 400, Height = 300, FontFamily = owner.FontFamily, Cursor = mode == DisplayMode.Fixer ? Cursors.SizeAll : Cursors.None, UseLayoutRounding = true };
            Action<int> go = k => { cv.Step = (cv.Step + k + cv.Steps) % cv.Steps; cv.Skips = 0; cv.InvalidateVisual(); }; TimeSpan last = TimeSpan.Zero; Queue<double> dt = new Queue<double>(); double sum = 0; int warm = 0;
            EventHandler frame = (s, e) =>
            {
                TimeSpan now = ((RenderingEventArgs)e).RenderingTime; if (now == last) return; double d = (now - last).TotalSeconds; last = now; if (d > 1) return;
                double avg = dt.Count > 0 ? sum / dt.Count : d; if (++warm > 60 && d > avg * 1.6) { cv.Skips += (int)Math.Round(d / avg) - 1; cv.Frame += (int)Math.Round(d / avg) - 1; cv.LastSkip = cv.Frame; } else { dt.Enqueue(d); sum += d; if (dt.Count > 120) sum -= dt.Dequeue(); }
                cv.Hz = dt.Count / Math.Max(1e-6, sum); cv.Frame++; cv.InvalidateVisual();
            };
            w.SourceInitialized += delegate { SetWindowPos(new WindowInteropHelper(w).Handle, new IntPtr(-1), r.X, r.Y, r.Width, r.Height, 0x40); };
            w.Loaded += delegate { if (cv.Animated) CompositionTarget.Rendering += frame; if (!MainWindow.TestMode) w.Activate(); tip.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(500)) { BeginTime = TimeSpan.FromSeconds(4) }); };
            w.Closed += delegate { CompositionTarget.Rendering -= frame; };
            w.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) w.Close(); else if (e.Key == Key.Right || e.Key == Key.Space) go(1); else if (e.Key == Key.Left) go(-1); else if (e.Key == Key.Up || e.Key == Key.Down) { cv.Speed = Math.Max(2, Math.Min(64, cv.Speed + (e.Key == Key.Up ? 2 : -2))); int i = Array.IndexOf(DisplayCanvas.Speeds, cv.Pps) + (e.Key == Key.Up ? 1 : -1); cv.Pps = DisplayCanvas.Speeds[Math.Max(0, Math.Min(DisplayCanvas.Speeds.Length - 1, i))]; }
                else if (e.Key >= Key.D1 && e.Key <= Key.D5) cv.Ufos = e.Key - Key.D0; else if (e.Key >= Key.NumPad1 && e.Key <= Key.NumPad5) cv.Ufos = e.Key - Key.NumPad0;
            };
            w.MouseDown += (s, e) => { if (mode == DisplayMode.Fixer) { cv.Spot = e.GetPosition(cv); if (e.RightButton == MouseButtonState.Pressed) w.Close(); } else go(e.ChangedButton == MouseButton.Right ? -1 : 1); };
            w.MouseMove += (s, e) => { if (mode == DisplayMode.Fixer && e.LeftButton == MouseButtonState.Pressed) cv.Spot = e.GetPosition(cv); };
            Render.Fast(); try { w.ShowDialog(); } finally { if (!MainWindow.OverlayOn) Render.Normal(); } if (!MainWindow.TestMode) owner.Activate();
        }
    }
}
