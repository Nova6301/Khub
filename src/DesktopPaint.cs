using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Khub
{
    /// Something drawn behind the icons: a panel, a shelf, a ring. It becomes part of the wallpaper, nothing has to keep running.
    internal class DeskBox
    {
        public Rect R; public string Title = "", Style = "glass"; public double Hue = -1; // -1: the colour of the wallpaper
        public DeskBox Copy() { return new DeskBox { R = R, Title = Title, Style = Style, Hue = Hue }; }
        /// Panels keep their icons in rows; rings, lines and headings are only drawn
        public bool Holds { get { return Style != "orbit" && Style != "label" && Style != "rule" && Style != "metro" && Style != "band" && Style != "wave"; } }
        /// How much higher a band is on the right than on the left
        internal static double Rise(Rect r) { return Math.Min(r.Width * .115, r.Height * .8); }
        /// Whether something at q stands on it; a band is slanted, its corners belong to the ones next to it
        public bool Has(Point q) { if (!R.Contains(q)) return false; if (Style == "wave") return Math.Abs(q.Y - DeskPlans.Crest(R, q.X)) < R.Height * .1; if (Style != "band") return true; double u = R.Y + (R.Right - q.X) / R.Width * Rise(R); return q.Y >= u && q.Y <= u + R.Height - Rise(R); }
    }

    /// Sizes that belong together, from the icon size Windows uses
    internal class DeskMetric
    {
        public double Icon, CX, CY, S, Pad, Head; public DeskMetric(DeskState d) { Icon = d.IconSize; S = d.CX / 76; CX = Math.Round(d.CX + 10 * S); CY = Math.Round(d.CY + 4 * S); Pad = Math.Round(16 * S); Head = Math.Round(46 * S); }
        public double Top(DeskBox b) { return b.Style == "hive" ? Math.Round(34 * S) : b.Title == "" ? Pad : b.Style == "word" || b.Style == "outline" ? Math.Round(116 * S) : Head; }
        /// How far apart the icons stand; planks and cells need more room
        public double Col(DeskBox b) { return b.Style == "hive" ? Math.Round(116 * S) : b.Style == "wood" ? Math.Round(CX * 1.1) : CX; }
        public double Row(DeskBox b) { return b.Style == "hive" ? Math.Round(100.5 * S) : b.Style == "wood" ? Math.Round(CY * 1.25) : CY; }
        public Point Cell(DeskBox b, int c, int r) { return new Point(Math.Round(b.R.X + Pad + (c + (b.Style == "hive" && r % 2 == 1 ? .5 : 0)) * Col(b) + (Col(b) - Icon) / 2), Math.Round(b.R.Y + Top(b) + r * Row(b))); }
        public int Cols(DeskBox b) { return Math.Max(1, (int)Math.Floor((b.R.Width - 2 * Pad + 2) / Col(b) - (b.Style == "hive" ? .5 : 0))); }
        public Size Fit(int n, int cols, DeskBox b) { int r = Math.Max(1, (n + cols - 1) / cols); return new Size((cols + (b.Style == "hive" ? .5 : 0)) * Col(b) + 2 * Pad, r * Row(b) + Top(b) + (b.Style == "wood" ? 0 : b.Style == "hive" ? 26 * S : Pad * .5)); }
        public Size Fit(int n, int cols, bool title) { return new Size(cols * CX + 2 * Pad, Math.Max(1, (n + cols - 1) / cols) * CY + (title ? Head : Pad) + Pad * .5); }
    }

    internal static partial class DeskPaint
    {
        static Color Hsv(double h, double s, double l, double a = 1) { h = ((h % 360) + 360) % 360; double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2; double[] v = h < 60 ? new[] { c, x, 0 } : h < 120 ? new[] { x, c, 0 } : h < 180 ? new[] { 0, c, x } : h < 240 ? new[] { 0, x, c } : h < 300 ? new[] { x, 0, c } : new[] { c, 0, x }; return Color.FromArgb((byte)(a * 255), (byte)((v[0] + m) * 255), (byte)((v[1] + m) * 255), (byte)((v[2] + m) * 255)); }
        internal static Color Of(double hue, double accent, double l = .62, double a = 1) { return hue == -3 ? Color.FromArgb((byte)(a * 255), (byte)(l * 90), (byte)(l * 96), (byte)(l * 110)) : hue == -2 ? Color.FromArgb((byte)(a * 255), (byte)(l * 255 + 60 > 255 ? 255 : l * 255 + 60), (byte)(l * 255 + 60 > 255 ? 255 : l * 255 + 60), (byte)(l * 255 + 60 > 255 ? 255 : l * 255 + 60)) : Hsv(hue < 0 ? accent : hue, .85, l, a); } // -2: white, -3: nearly black
        static Brush B(Color c) { SolidColorBrush b = new SolidColorBrush(c); b.Freeze(); return b; }
        static Brush White(double a) { return B(Color.FromArgb((byte)(a * 255), 255, 255, 255)); }
        static Brush Black(double a) { return B(Color.FromArgb((byte)(a * 255), 6, 8, 14)); }

        /// A soft copy of the wallpaper for the glass, and its strongest colour
        public static void Prepare(DeskState d)
        {
            BitmapSource w = d.Wall as BitmapSource; double[] bins = new double[24]; if (w == null) { double h, s, l; DeskShell.Hsl(d.Back.R / 255.0, d.Back.G / 255.0, d.Back.B / 255.0, out h, out s, out l); d.Accent = s > .15 ? h : 215; return; }
            double k = 160.0 / w.PixelWidth; FormatConvertedBitmap f = new FormatConvertedBitmap(new TransformedBitmap(w, new ScaleTransform(k, k)), PixelFormats.Bgr32, null, 0); int pw = f.PixelWidth, ph = f.PixelHeight; byte[] p = new byte[pw * ph * 4]; f.CopyPixels(p, pw * 4, 0);
            for (int i = 0; i < p.Length; i += 4) { double h, s, l; DeskShell.Hsl(p[i + 2] / 255.0, p[i + 1] / 255.0, p[i] / 255.0, out h, out s, out l); bins[(int)(h / 15) % 24] += s * (1 - Math.Abs(2 * l - 1)); } d.Accent = bins.Max() < pw * ph * .02 ? 215 : Array.IndexOf(bins, bins.Max()) * 15 + 7.5;
            for (int n = 0; n < 3; n++) { Blur(p, pw, ph, 4, pw * 4, 4); Blur(p, ph, pw, pw * 4, 4, 4); } BitmapSource b = BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Bgr32, null, p, pw * 4); b.Freeze(); d.Soft = b;
        }
        static void Blur(byte[] p, int len, int lines, int step, int stride, int r) { int[] o = new int[len]; for (int y = 0; y < lines; y++) for (int ch = 0; ch < 3; ch++) { int at = y * stride + ch, sum = 0; for (int i = -r; i <= r; i++) sum += p[at + Math.Max(0, Math.Min(len - 1, i)) * step]; for (int x = 0; x < len; x++) { o[x] = sum / (2 * r + 1); sum += p[at + Math.Min(len - 1, x + r + 1) * step] - p[at + Math.Max(0, x - r) * step]; } for (int x = 0; x < len; x++) p[at + x * step] = (byte)o[x]; } }

        static void Cover(DrawingContext c, ImageSource i, Rect all) { double z = Math.Max(all.Width / i.Width, all.Height / i.Height); c.DrawImage(i, new Rect((all.Width - i.Width * z) / 2, (all.Height - i.Height * z) / 2, i.Width * z, i.Height * z)); }
        public static void Wall(DrawingContext c, DeskState d, double dim, double k)
        {
            Rect all = new Rect(0, 0, d.Screen.Width * k, d.Screen.Height * k); c.DrawRectangle(B(d.Back), null, all); if (d.Wall != null) Cover(c, d.Wall, all);
            Shadow(c, all, dim);
        }
        static void Shadow(DrawingContext c, Rect all, double dim)
        {
            if (dim > 0) { c.DrawRectangle(Black(dim), null, all); RadialGradientBrush v = new RadialGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb((byte)(dim * 255), 0, 0, 0)) { RadiusX = .75, RadiusY = .8 }; v.Freeze(); c.DrawRectangle(v, null, all); }
        }
        static FormattedText T(string s, double size, Brush b, bool bold = true) { return new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), Math.Max(1, size), b, 1.0) { Trimming = TextTrimming.CharacterEllipsis, MaxLineCount = 1 }; }
        static void Glow(DrawingContext c, Action<Pen> draw, Color col, double s, double power = 1) { foreach (double[] g in new[] { new[] { 22, .05 }, new[] { 14, .08 }, new[] { 8, .14 }, new[] { 4.5, .3 } }) { Pen p = new Pen(B(Color.FromArgb((byte)(Math.Min(1, g[1] * power) * 255), col.R, col.G, col.B)), g[0] * s); p.Freeze(); draw(p); } }

        /// Everything between wallpaper and icons. k: how many units one screen pixel is; at: where the icons are, for tiles.
        public static void Boxes(DrawingContext c, DeskState d, IEnumerable<DeskBox> boxes, double k, IEnumerable<KeyValuePair<DeskItem, Point>> icons)
        {
            DeskMetric m = new DeskMetric(d); double s = m.S * k; Rect all = new Rect(0, 0, d.Screen.Width * k, d.Screen.Height * k); List<KeyValuePair<DeskItem, Point>> list = icons == null ? new List<KeyValuePair<DeskItem, Point>>() : icons.ToList();
            foreach (DeskBox b in boxes)
            {
                Rect r = new Rect((b.R.X - d.Screen.X) * k, (b.R.Y - d.Screen.Y) * k, b.R.Width * k, b.R.Height * k); double round = Math.Min(b.Title == "" && b.R.Height < m.CY * 1.7 ? 30 : 18, 40) * s; Color col = Of(b.Hue, d.Accent), light = Of(b.Hue, d.Accent, .78); Brush title = White(.95);
                if (b.Style == "rule") { LinearGradientBrush g = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(0, 255, 255, 255), 0), new GradientStop(Color.FromArgb(110, 255, 255, 255), .5), new GradientStop(Color.FromArgb(0, 255, 255, 255), 1) }, 90); c.DrawRectangle(g, null, r); continue; }
                if (b.Style == "label") { FormattedText t = T(b.Title, 14.5 * s, title); c.DrawRoundedRectangle(B(col), null, new Rect(r.X, r.Y + r.Height / 2 - 7 * s, 3.5 * s, 14 * s), 1.7 * s, 1.7 * s); c.DrawText(t, new Point(r.X + 12 * s, r.Y + (r.Height - t.Height) / 2)); double x = r.X + 12 * s + t.Width + 12 * s; if (r.Right > x) c.DrawRectangle(White(.14), null, new Rect(x, r.Y + r.Height / 2, r.Right - x, Math.Max(.5, s))); continue; }
                if (b.Style == "orbit")
                {
                    Point o = new Point(r.X + r.Width / 2, r.Y + r.Height / 2); double q = r.Width / 2; Glow(c, p => c.DrawEllipse(null, p, o, q, q), col, s); c.DrawEllipse(null, new Pen(B(light), 1.6 * s), o, q, q); Pen thin = new Pen(White(.16), Math.Max(.5, s)); foreach (double f in new[] { .62, .4 }) c.DrawEllipse(null, new Pen(White(.13), Math.Max(.5, s)) { DashStyle = f > .5 ? new DashStyle(new double[] { 2, 9 }, 0) : DashStyles.Solid }, o, q * f, q * f);
                    RadialGradientBrush core = new RadialGradientBrush(Color.FromArgb(120, col.R, col.G, col.B), Color.FromArgb(0, col.R, col.G, col.B)); c.DrawEllipse(core, null, o, q * .55, q * .55); for (int i = 0; i < 60; i++) { double a = Math.PI * i / 30, u = i % 5 == 0 ? .905 : .93; c.DrawLine(thin, new Point(o.X + Math.Cos(a) * q * u, o.Y + Math.Sin(a) * q * u), new Point(o.X + Math.Cos(a) * q * .95, o.Y + Math.Sin(a) * q * .95)); } if (b.Title != "") { FormattedText t = T(b.Title, 26 * s, title); c.DrawText(t, new Point(o.X - t.Width / 2, o.Y - t.Height / 2)); } continue;
                }
                if (b.Style == "metro" || b.Style == "hive")
                {
                    List<KeyValuePair<DeskItem, Point>> on = list.Where(x => b.Has(new Point(x.Value.X + m.Icon / 2, x.Value.Y + m.Icon / 2))).Select(x => new KeyValuePair<DeskItem, Point>(x.Key, new Point((x.Value.X - d.Screen.X + m.Icon / 2) * k, (x.Value.Y - d.Screen.Y + m.Icon / 2) * k))).ToList(); if (b.Style == "metro") { Metro(c, b, r, m, k, col, on.Select(x => x.Value).ToList()); continue; } Hive(c, b, m, k, d.Accent, on);
                }
                if (b.Style == "retro" || b.Style == "retro0") { Retro(c, b, r, m, k, d.Accent); continue; } if (b.Style == "term") { Term(c, b, r, m, k, d.Accent); continue; } if (b.Style == "paper") { Paper(c, b, r, m, k, d.Accent); continue; } if (b.Style == "outline") { Outline(c, b, r, m, k, d.Accent); continue; }
                if (b.Style == "word") { Word(c, b, r, m, k); continue; } if (b.Style == "band") { Band(c, b, r, m, k, d.Accent); continue; } if (b.Style == "wave") { Wave(c, b, r, m, k, d.Accent); continue; } if (b.Style == "wood") Wood(c, b, r, m, k, d.Accent);
                if (b.Style == "glass" || b.Style == "dark" || b.Style == "shelf") for (int i = 5; i > 0; i--) { Rect sh = r; sh.Inflate(i * 3 * s, i * 3 * s); sh.Offset(0, 5 * s); c.DrawRoundedRectangle(Black(.045), null, sh, round + i * 3 * s, round + i * 3 * s); }
                if (b.Style == "glass" || b.Style == "shelf")
                {
                    c.PushClip(new RectangleGeometry(r, round, round)); if (d.Soft != null) Cover(c, d.Soft, all); c.DrawRectangle(B(Color.FromArgb((byte)((b.Style == "shelf" ? 150 : 92) + (d.Live ? 62 : 0)), 12, 15, 26)), null, r); c.DrawRectangle(new LinearGradientBrush(Color.FromArgb(44, 255, 255, 255), Color.FromArgb(6, 255, 255, 255), 90), null, r); if (b.Hue != -1) c.DrawRectangle(B(Color.FromArgb(34, col.R, col.G, col.B)), null, r); c.Pop();
                    c.DrawRoundedRectangle(null, new Pen(new LinearGradientBrush(Color.FromArgb(120, 255, 255, 255), Color.FromArgb(26, 255, 255, 255), 90), Math.Max(.5, 1.2 * s)), r, round, round);
                }
                if (b.Style == "shelf") // light from above and a board under every row
                {
                    int rows = Math.Max(1, (int)Math.Round((b.R.Height - m.Top(b) - m.Pad * .5) / m.CY)); c.PushClip(new RectangleGeometry(r, round, round)); for (int i = 0; i < rows; i++) { double y = r.Y + (m.Top(b) + (i + 1) * m.CY - 7 * m.S) * k; Rect beam = new Rect(r.X + 10 * s, y - m.CY * .82 * k, r.Width - 20 * s, m.CY * .82 * k); c.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, col.R, col.G, col.B), Color.FromArgb(70, col.R, col.G, col.B), 90), null, beam); Rect board = new Rect(r.X + 14 * s, y, r.Width - 28 * s, 3.2 * s); Glow(c, p => c.DrawLine(p, new Point(board.X, y + s), new Point(board.Right, y + s)), col, s * .8); c.DrawRoundedRectangle(B(light), null, board, 1.6 * s, 1.6 * s); } c.Pop();
                }
                if (b.Style == "dark") { c.DrawRoundedRectangle(B(Color.FromArgb(206, 15, 17, 25)), new Pen(White(.1), Math.Max(.5, s)), r, round, round); c.PushClip(new RectangleGeometry(r, round, round)); c.DrawRectangle(B(col), null, new Rect(r.X, r.Y, r.Width, 3 * s)); c.Pop(); }
                if (b.Style == "neon") { c.DrawRoundedRectangle(B(Color.FromArgb(150, 7, 8, 18)), null, r, round, round); Glow(c, p => c.DrawRoundedRectangle(null, p, r, round, round), col, s, 1.25); c.DrawRoundedRectangle(null, new Pen(B(light), 2 * s), r, round, round); title = B(light); }
                if (b.Style == "line") { double e = Math.Min(34 * s, Math.Min(r.Width, r.Height) / 3); Pen p = new Pen(B(light), 2.4 * s) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; c.DrawRoundedRectangle(Black(.24), null, r, 4 * s, 4 * s); foreach (int[] q in new[] { new[] { 0, 0 }, new[] { 1, 0 }, new[] { 0, 1 }, new[] { 1, 1 } }) { Point o = new Point(q[0] == 0 ? r.X : r.Right, q[1] == 0 ? r.Y : r.Bottom); c.DrawLine(p, o, new Point(o.X + (q[0] == 0 ? e : -e), o.Y)); c.DrawLine(p, o, new Point(o.X, o.Y + (q[1] == 0 ? e : -e))); } }
                if (b.Style == "tiles") foreach (KeyValuePair<DeskItem, Point> i in list.Where(x => b.R.Contains(new Point(x.Value.X + m.Icon / 2, x.Value.Y + m.Icon / 2))))
                {
                    double w = (m.CX - 6 * m.S) * k; Rect t = new Rect((i.Value.X - d.Screen.X + m.Icon / 2) * k - w / 2, (i.Value.Y - d.Screen.Y - 9 * m.S) * k, w, (m.CY - 5 * m.S) * k); double hue = b.Hue == -1 ? i.Key.Hue : b.Hue < 0 ? -1 : b.Hue + (i.Value.X - b.R.X) / b.R.Width * 40 - 20; Color a = hue < 0 ? Color.FromArgb(236, 58, 63, 77) : Hsv(hue, .55, .42, .86), z = hue < 0 ? Color.FromArgb(236, 30, 33, 42) : Hsv(hue + 18, .6, .24, .88);
                    Rect u = t; u.Offset(0, 3 * s); c.DrawRoundedRectangle(Black(.28), null, u, 13 * s, 13 * s); c.DrawRoundedRectangle(new LinearGradientBrush(a, z, 60), new Pen(White(.16), Math.Max(.5, s)), t, 13 * s, 13 * s);
                }
                if (b.Title != "" ) { FormattedText t = T(b.Style == "neon" || b.Style == "line" ? b.Title.ToUpper(CultureInfo.CurrentUICulture) : b.Title, (b.Style == "shelf" ? 18 : 15) * s, title); t.MaxTextWidth = Math.Max(4, r.Width - 2 * m.Pad * k); Point o = new Point(b.Style == "shelf" ? r.X + (r.Width - t.Width) / 2 : r.X + (m.Pad + 4 * m.S) * k, r.Y + (m.Head * k - t.Height) / 2 - s); if (b.Style == "tiles") { t.SetForegroundBrush(Black(.6)); c.DrawText(t, new Point(o.X + s, o.Y + s)); t.SetForegroundBrush(title); } c.DrawText(t, o); }
            }
        }
        /// Only what is drawn, see-through everywhere else, for the layer over a moving wallpaper
        public static BitmapSource Sheet(DeskState d, DeskPlan p) { DrawingVisual v = new DrawingVisual(); using (DrawingContext c = v.RenderOpen()) { Shadow(c, new Rect(0, 0, d.Screen.Width, d.Screen.Height), p.Dim); Boxes(c, d, p.Boxes, 1, p.To); } RenderTargetBitmap b = new RenderTargetBitmap((int)d.Screen.Width, (int)d.Screen.Height, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return b; }
        /// The finished wallpaper in the size of the screen
        public static BitmapSource Render(DeskState d, DeskPlan p)
        {
            int w = (int)d.Screen.Width, h = (int)d.Screen.Height; DrawingVisual v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality); using (DrawingContext c = v.RenderOpen()) { Wall(c, d, p.Dim, 1); Boxes(c, d, p.Boxes, 1, p.To); }
            RenderTargetBitmap b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(v); FormatConvertedBitmap f = new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0); f.Freeze(); return f;
        }
    }
}
