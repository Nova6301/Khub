using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Khub
{
    /// Designs without see-through panels: big words, a metro map, planks, slanted bands, a honeycomb and a wave.
    /// Lines and cells are drawn from where the icons stand, so they follow when an icon is moved in the editor.
    internal static partial class DeskPlans
    {
        const double Slope = .115; // how steep a band is
        static readonly double[] Lines = { 354, 208, 40, 142 }; // colours that are easy to tell apart

        static DeskBox Put(DeskPlan p, IList<DeskItem> l, int cols, double x, double y, string style, string title, double hue, DeskMetric m, bool centre = false)
        {
            DeskBox b = new DeskBox { Style = style, Title = title, Hue = hue }; Size z = m.Fit(l.Count, cols, b);
            b.R = new Rect(Math.Round(x), Math.Round(y), z.Width, z.Height); p.Boxes.Add(b); Fill(p, b, l, m, centre); return b;
        }

        /// Every kind under its own huge word, like a poster
        static DeskPlan Words(List<DeskItem> all, DeskMetric m, Rect w)
        {
            List<Group> l = Groups(all, false); DeskPlan p = New("word"); p.Dim = .3; DeskBox t = new DeskBox { Style = "word", Title = "x" }; int most = (int)((w.Width * .9 - 2 * m.Pad) / m.CX); if (most < 1) return null;
            int[] cols = l.Select(g => Math.Max(Math.Min(4, most), g.L.Count <= most ? g.L.Count : (int)Math.Ceiling(g.L.Count / Math.Ceiling(g.L.Count / (double)most)))).ToArray(); double gap = 14 * m.S, tall = l.Select((g, i) => m.Fit(g.L.Count, cols[i], t).Height).Sum() + gap * (l.Count - 1); if (tall > w.Height * .97) return null;
            double more = Math.Min(40 * m.S, (w.Height - tall) / (l.Count + 1)), x = w.X + w.Width * .05, y = w.Y + (w.Height - tall - more * (l.Count - 1)) / 2;
            for (int i = 0; i < l.Count; i++) y = Put(p, l[i].L, cols[i], x, y, "word", l[i].Title, -2, m).R.Bottom + gap + more; return p;
        }

        /// Long planks on the wall, each a little to the other side than the one above
        static DeskPlan Planks(List<DeskItem> all, DeskMetric m, Rect w)
        {
            List<Group> l = Groups(all, false); DeskPlan p = New("wood"); p.Dim = .1; DeskBox t = new DeskBox { Style = "wood" }; int most = (int)((w.Width * .86 - 2 * m.Pad) / m.Col(t)); if (most < 1) return null; List<List<DeskItem>> rows = new List<List<DeskItem>>();
            foreach (Group g in l) { int n = g.L.Count, r = (n + most - 1) / most, at = 0; for (int i = 0; i < r; i++) { int k = (n - at + r - i - 1) / (r - i); rows.Add(g.L.GetRange(at, k)); at += k; } }
            double one = m.Fit(1, 1, t).Height, step = Math.Min(one * 1.5, w.Height * .92 / rows.Count); if (step < one * .92) return null; double y = w.Y + (w.Height - step * rows.Count) / 2 + (step - one) / 2, wide = rows.Max(r => m.Fit(r.Count, r.Count, t).Width), left = w.X + (w.Width - Math.Min(w.Width * .9, wide * 1.18)) / 2, right = w.X + w.Width - (left - w.X);
            for (int i = 0; i < rows.Count; i++) { double z = m.Fit(rows[i].Count, rows[i].Count, t).Width; Put(p, rows[i], rows[i].Count, i % 2 == 0 ? left : right - z, y + i * step, "wood", "", 28, m); } return p;
        }

        /// Every kind is a line, every icon a station
        static DeskPlan Metro(List<DeskItem> all, DeskMetric m, Rect w)
        {
            List<Group> l = Groups(all, true); if (l.Count < 2 || all.Count < 5) return null; DeskPlan p = New("metro"); p.Dim = .46; double badge = 150 * m.S, room = w.Width * .92 - badge - m.CX; int per = (int)(room / (m.CX * 1.25)) + 1; if (per < 3) return null;
            int[] rows = l.Select(g => (g.L.Count + per - 1) / per).ToArray(); double ry = Math.Min(m.CY * 2.1, (w.Height * .95) / rows.Sum()); if (ry < m.CY * 1.12) return null; double[] step = l.Select(g => Math.Min(m.CX * 1.75, room / Math.Max(1, Math.Min(per, g.L.Count) - 1))).ToArray();
            double jog = rows.Any(r => r > 1) ? 0 : Math.Max(0, Math.Min(m.CY * .55, Math.Min(step.Min() - m.CX * .95, (ry - m.CY * 1.1) / 2))); double top = w.Y + (w.Height - ry * rows.Sum()) / 2 + (ry - m.CY) / 2; int at = 0;
            for (int i = 0; i < l.Count; i++)
            {
                bool back = i % 2 == 1; int n = l[i].L.Count; double x0 = back ? w.Right - w.Width * .04 - badge - m.Icon / 2 : w.X + w.Width * .04 + badge + m.Icon / 2, lo = double.MaxValue, hi = double.MinValue, ylo = double.MaxValue, yhi = double.MinValue;
                for (int k = 0; k < n; k++)
                {
                    int r = k / per, c = k % per; if (r % 2 == 1) c = per - 1 - c; double x = x0 + (back ? -1 : 1) * c * step[i], f = (x - w.X) / w.Width, y = top + (at + r) * ry + jog * (f < .22 ? 0 : f < .42 ? 1 : f < .66 ? -1 : 0);
                    p.To[l[i].L[k]] = new Point(Math.Round(x - m.Icon / 2), Math.Round(y)); lo = Math.Min(lo, x); hi = Math.Max(hi, x); ylo = Math.Min(ylo, y); yhi = Math.Max(yhi, y);
                }
                double a = Math.Max(w.X, lo - (back ? m.CX * .55 : badge)), b = Math.Min(w.Right, hi + (back ? badge : m.CX * .55)), c0 = Math.Max(w.Y, ylo - 10 * m.S), c1 = Math.Min(w.Bottom, yhi + m.CY * .92); p.Boxes.Add(new DeskBox { R = new Rect(Math.Round(a), Math.Round(c0), Math.Round(b - a), Math.Round(c1 - c0)), Style = "metro", Title = l[i].Title, Hue = Lines[i % 4] }); at += rows[i];
            } return p;
        }

        /// Solid colour across the whole screen, slanted, the icons climb along
        static DeskPlan Bands(List<DeskItem> all, DeskMetric m, Rect w)
        {
            List<Group> l = Groups(all, false); if (l.Count < 2) return null; DeskPlan p = New("band"); p.Dim = .2; double rise = Slope * w.Width, word = 330 * m.S, gap = 16 * m.S; int per = (int)((w.Width * .97 - word) / m.CX); if (per < 3) return null; int[] rows = l.Select(g => (g.L.Count + per - 1) / per).ToArray(); double pad = 22 * m.S, tall = rows.Sum(r => r * m.CY + 2 * pad) + gap * (l.Count - 1); if (tall + rise > w.Height) return null;
            double y = w.Y + (w.Height - tall - rise) / 2; for (int i = 0; i < l.Count; i++)
            {
                double thick = rows[i] * m.CY + 2 * pad; DeskBox b = new DeskBox { R = new Rect(w.X, Math.Round(y), w.Width, Math.Round(thick + rise)), Style = "band", Title = l[i].Title, Hue = new[] { 214, 346, 268 }[i % 3] }; p.Boxes.Add(b);
                double step = Math.Min(m.CX * 1.42, (w.Width * .97 - word) / Math.Min(per, l.Max(g => g.L.Count))); for (int k = 0; k < l[i].L.Count; k++) { double x = w.X + word + k % per * step + (m.CX - m.Icon) / 2, up = (w.Right - x - m.Icon / 2) * Slope; p.To[l[i].L[k]] = new Point(Math.Round(x), Math.Round(y + up + pad + 4 * m.S + k / per * m.CY)); } y += thick + gap;
            } return p;
        }

        /// Six-sided cells, the colours of the icons running across
        static DeskPlan Hive(List<DeskItem> all, DeskMetric m, Rect w)
        {
            int n = all.Count; if (n < 5) return null; DeskBox b = new DeskBox { Style = "hive" }; int cols = Math.Max(3, (int)Math.Round(Math.Sqrt(n * 1.7))); Size z; while (true) { z = m.Fit(n, cols, b); if (z.Height <= w.Height * .94) break; if (++cols > 60) return null; } if (z.Width > w.Width * .97) return null;
            DeskPlan p = New("hive"); p.Dim = .3; b.R = new Rect(Math.Round(w.X + (w.Width - z.Width) / 2), Math.Round(w.Y + (w.Height - z.Height) / 2), z.Width, z.Height); p.Boxes.Add(b); int rows = (n + cols - 1) / cols, last = n - (rows - 1) * cols, off = (cols - last) / 2; List<int[]> cells = new List<int[]>(); for (int i = 0; i < n; i++) cells.Add(new[] { i % cols + (i / cols == rows - 1 ? off : 0), i / cols });
            List<DeskItem> hue = ByHue(all); int at = 0; foreach (int[] c in cells.OrderBy(x => x[0] * 2 + x[1] % 2 + x[1]).ThenBy(x => x[1])) p.To[hue[at++]] = m.Cell(b, c[0], c[1]); return p;
        }
        static List<DeskItem> ByHue(List<DeskItem> all) { return all.OrderBy(i => i.Hue < 0 ? 1 : 0).ThenBy(i => i.Hue < 0 ? -i.Light : (i.Hue + 20) % 360).ThenBy(i => i.Light).ToList(); }

        /// The middle of the wave at x
        internal static double Crest(Rect r, double x) { double t = (x - r.X) / r.Width; return r.Y + r.Height * .5 + r.Height * .2 * Math.Sin(2 * Math.PI * (t * 1.08 + .08)); }
        /// All icons ride one wave of light from edge to edge
        static DeskPlan Wave(List<DeskItem> all, DeskMetric m, Rect w)
        {
            int n = all.Count; if (n < 5) return null; int per = (int)(w.Width * .92 / (m.CX * 1.12)); if (per < 3) return null; int rows = (n + per - 1) / per; double ry = m.CY * 1.3, amp = Math.Min(m.CY * 1.5, Math.Min(.2 * (w.Height - (rows - 1) * ry), (w.Height - rows * ry - m.CY * .3) / 2)); if (amp < m.CY * .5) return null; double tall = amp / .2;
            DeskPlan p = New("wave"); p.Dim = .34; int at = 0;
            for (int i = 0; i < rows; i++) { Rect r = new Rect(w.X, Math.Floor(w.Y + (w.Height - tall - (rows - 1) * ry) / 2 + i * ry), w.Width, Math.Floor(tall)); p.Boxes.Add(new DeskBox { R = r, Style = "wave", Hue = new[] { 192, 292, 24 }[i % 3] }); int k = (n - at + rows - i - 1) / (rows - i); double step = Math.Min(m.CX * 1.5, w.Width * .92 / k), x0 = w.X + (w.Width - step * (k - 1)) / 2; for (int c = 0; c < k; c++) { double x = x0 + c * step; p.To[all[at++]] = new Point(Math.Round(x - m.Icon / 2), Math.Round(Crest(r, x) - m.Icon / 2)); } } return p;
        }
    }

    internal static partial class DeskPaint
    {
        static Brush Grad(Color a, Color b, double angle) { LinearGradientBrush g = new LinearGradientBrush(a, b, angle); g.Freeze(); return g; }
        static Color A(Color c, double a) { return Color.FromArgb((byte)(Math.Max(0, Math.Min(1, a)) * 255), c.R, c.G, c.B); }
        static Geometry Shape(bool closed, params Point[] p) { StreamGeometry g = new StreamGeometry(); using (StreamGeometryContext c = g.Open()) { c.BeginFigure(p[0], closed, closed); c.PolyLineTo(p.Skip(1).ToList(), true, true); } g.Freeze(); return g; }
        static FormattedText Big(string s, double size, Brush b, bool slant = false) { return new FormattedText(s.ToUpper(CultureInfo.CurrentUICulture), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Black, Arial Black, Segoe UI"), slant ? FontStyles.Italic : FontStyles.Normal, FontWeights.Black, FontStretches.Normal), Math.Max(1, size), b, 1.0) { MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis }; }

        static void Word(DrawingContext c, DeskBox b, Rect r, DeskMetric m, double k)
        {
            if (b.Title == "") return; double s = m.S * k; Color col = Of(b.Hue, 0, .8); double wide = r.Width - 2 * m.Pad * k, high = 100 * s; FormattedText t = Big(b.Title, 100 * s, B(b.Hue == -2 ? Colors.White : col));
            t.SetFontSize(Math.Max(1, Math.Min(100 * s * wide / Math.Max(1, t.Width), 100 * s))); double size = Math.Min(100 * s * wide / Math.Max(1, Big(b.Title, 100 * s, Brushes.White).Width), 100 * s); Point o = new Point(r.X + m.Pad * k - size * .05, r.Y + high - t.Baseline + 6 * s);
            t.SetForegroundBrush(Black(.35)); c.DrawText(t, new Point(o.X + 2 * s, o.Y + 4 * s)); t.SetForegroundBrush(B(b.Hue == -2 ? Colors.White : col)); c.DrawText(t, o);
        }

        static void Wood(DrawingContext c, DeskBox b, Rect r, DeskMetric m, double k, double accent)
        {
            double s = m.S * k; int rows = Math.Max(1, (int)Math.Round((b.R.Height - m.Top(b)) / m.Row(b))); Color baseC = b.Hue == -2 ? Color.FromRgb(120, 124, 134) : b.Hue == -3 ? Color.FromRgb(44, 46, 52) : Hsv(b.Hue == -1 ? accent : b.Hue, b.Hue == 28 ? .46 : .5, .33), dark = b.Hue == -2 ? Color.FromRgb(70, 73, 82) : b.Hue == -3 ? Color.FromRgb(22, 23, 27) : Hsv(b.Hue == -1 ? accent : b.Hue, .5, .2), light = b.Hue == -2 ? Color.FromRgb(170, 174, 184) : b.Hue == -3 ? Color.FromRgb(110, 114, 126) : Hsv(b.Hue == -1 ? accent : b.Hue, .42, .52);
            for (int i = 0; i < rows; i++)
            {
                double y = r.Y + (m.Top(b) + i * m.Row(b) + m.Icon - 2 * m.S) * k, h = 40 * s, back = 15 * s, inset = 17 * s; Rect f = new Rect(r.X, y, r.Width, h);
                for (int q = 6; q > 0; q--) c.DrawRoundedRectangle(Black(.06), null, new Rect(f.X + 10 * s - q * s, f.Y + 10 * s, f.Width - 20 * s + 2 * q * s, h - 4 * s + q * 5 * s), 8 * s, 8 * s); // shadow on the wall
                c.DrawGeometry(Grad(dark, baseC, 90), null, Shape(true, new Point(f.X + inset, y - back), new Point(f.Right - inset, y - back), new Point(f.Right, y), new Point(f.X, y))); // the top, seen from slightly above
                c.PushClip(new RectangleGeometry(f, 3 * s, 3 * s)); c.DrawRectangle(Grad(baseC, dark, 90), null, f); Random rnd = new Random((int)b.R.X * 31 + (int)b.R.Y + i);
                for (int g = 0; g < 11; g++) { double gy = y + h * (g + rnd.NextDouble()) / 11; StreamGeometry line = new StreamGeometry(); using (StreamGeometryContext z = line.Open()) { z.BeginFigure(new Point(f.X, gy), false, false); double x = f.X; while (x < f.Right) { double d = (90 + rnd.NextDouble() * 160) * s, u = gy + (rnd.NextDouble() - .5) * 5 * s; z.BezierTo(new Point(x + d * .33, gy), new Point(x + d * .66, u), new Point(x + d, u), true, true); gy = u; x += d; } } line.Freeze(); c.DrawGeometry(null, new Pen(B(A(g % 3 == 0 ? light : Colors.Black, g % 3 == 0 ? .2 : .16)), (.6 + rnd.NextDouble() * 1.3) * s), line); }
                c.DrawRectangle(B(A(light, .85)), null, new Rect(f.X, y, f.Width, 1.6 * s)); c.DrawRectangle(Black(.35), null, new Rect(f.X, f.Bottom - 2 * s, f.Width, 2 * s)); c.Pop();
            }
        }

        /// Horizontal or upright, with a slanted piece in the middle, like on a metro map
        static List<Point> Track(List<Point> st, Rect r, double cx)
        {
            List<Point> l = new List<Point>(); double mid = r.X + r.Width / 2; for (int i = 0; i < st.Count; i++)
            {
                Point p = st[i]; l.Add(p); if (i == st.Count - 1) break; Point q = st[i + 1]; double dx = q.X - p.X, dy = q.Y - p.Y, ax = Math.Abs(dx), ay = Math.Abs(dy); if (ay < .5 || ax < .5 && ay < .5) continue;
                if (ax < cx * .6) { double side = (p.X > mid ? 1 : -1) * cx * .62, cut = Math.Min(cx * .3, ay / 3), far = (p.X > mid ? Math.Max(p.X, q.X) : Math.Min(p.X, q.X)) + side, v = Math.Sign(dy) * cut, u = Math.Sign(side) * cut; l.Add(new Point(far - u, p.Y)); l.Add(new Point(far, p.Y + v)); l.Add(new Point(far, q.Y - v)); l.Add(new Point(far - u, q.Y)); continue; } // a turn goes round the names
                if (ax >= ay) { double a = (ax - ay) / 2 * Math.Sign(dx); l.Add(new Point(p.X + a, p.Y)); l.Add(new Point(q.X - a, q.Y)); } else { double a = (ay - ax) / 2 * Math.Sign(dy); l.Add(new Point(p.X, p.Y + a)); l.Add(new Point(q.X, q.Y - a)); }
            } return l;
        }
        static void Metro(DrawingContext c, DeskBox b, Rect r, DeskMetric m, double k, Color col, List<Point> at)
        {
            double s = m.S * k; if (at.Count == 0) return; bool left = at.Min(p => p.X) - r.X >= r.Right - at.Max(p => p.X); List<Point> rest = at.ToList(), st = new List<Point>(); Point now = rest.OrderBy(p => (left ? p.X : -p.X) + (p.Y - r.Y) * 3).First(); while (true) { st.Add(now); rest.Remove(now); if (rest.Count == 0) break; Point z = now; now = rest.OrderBy(p => (p - z).Length).First(); }
            FormattedText t = T(b.Title == "" ? " " : b.Title, 16 * s, White(1)); double bw = t.Width + 26 * s, bh = 32 * s, bx = left ? r.X : r.Right - bw; Rect badge = new Rect(bx, st[0].Y - bh / 2, bw, bh); List<Point> way = Track(st, r, m.CX * k); if (b.Title != "") way.Insert(0, new Point(left ? badge.Right - 4 * s : badge.X + 4 * s, st[0].Y));
            Geometry g = way.Count > 1 ? Shape(false, way.ToArray()) : null; Color deep = b.Hue == -2 ? Color.FromRgb(210, 214, 222) : b.Hue == -3 ? Color.FromRgb(52, 56, 66) : Hsv(b.Hue < 0 ? 215 : b.Hue, .82, .52); Func<Color, double, Pen> pen = (q, w) => new Pen(B(q), w) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; if (g != null) { c.PushTransform(new TranslateTransform(0, 3 * s)); c.DrawGeometry(null, pen(Color.FromArgb(90, 0, 0, 0), 17 * s), g); c.Pop(); c.DrawGeometry(null, pen(deep, 13 * s), g); }
            double half = m.Icon / 2 * k + 2 * s; foreach (Point p in st) { Rect z = new Rect(p.X - half - 3 * s, p.Y - half - 5 * s, 2 * half + 6 * s, 2 * half + 5 * s), o = z; o.Inflate(4 * s, 4 * s); o.Height -= 3 * s; Rect dark = o; dark.Inflate(3 * s, 3 * s); c.DrawRoundedRectangle(Black(.3), null, dark, 18 * s, 18 * s); c.DrawRoundedRectangle(B(deep), null, o, 15 * s, 15 * s); c.DrawRoundedRectangle(B(Color.FromRgb(247, 248, 251)), null, z, 11 * s, 11 * s); } // no larger, or it would lie under the names
            if (b.Title != "") { c.DrawRoundedRectangle(B(deep), null, badge, 7 * s, 7 * s); if (b.Hue == -2) t.SetForegroundBrush(Black(.9)); c.DrawText(t, new Point(badge.X + 13 * s, badge.Y + (bh - t.Height) / 2)); }
        }

        static void Band(DrawingContext c, DeskBox b, Rect r, DeskMetric m, double k, double accent)
        {
            double s = m.S * k, rise = DeskBox.Rise(b.R) * k, th = r.Height - rise; double hue = b.Hue == -1 ? accent : b.Hue; Color one = b.Hue == -3 ? Color.FromRgb(40, 43, 52) : b.Hue == -2 ? Color.FromRgb(92, 98, 112) : Hsv(hue, .74, .46), two = b.Hue == -3 ? Color.FromRgb(20, 22, 28) : b.Hue == -2 ? Color.FromRgb(62, 67, 79) : Hsv(hue + 24, .78, .3); Func<double, double, Geometry> strip = (a, z) => Shape(true, new Point(r.X, r.Y + rise + a), new Point(r.Right, r.Y + a), new Point(r.Right, r.Y + z), new Point(r.X, r.Y + rise + z));
            for (int i = 6; i > 0; i--) c.DrawGeometry(Black(.05), null, strip(4 * s, th + i * 3.4 * s)); Geometry all = strip(0, th); c.DrawGeometry(Grad(one, two, 0), null, all); c.PushClip(all);
            for (int i = 0; i < 7; i++) { double x = r.Right - (60 + i * 64) * s, w = (30 - i * 4) * s; c.DrawGeometry(White(.075 - i * .009), null, Shape(true, new Point(x, r.Y - 9), new Point(x + w, r.Y - 9), new Point(x + w - r.Height * .5, r.Bottom), new Point(x - r.Height * .5, r.Bottom))); } // speed stripes
            c.DrawGeometry(White(.32), null, strip(0, 2.5 * s)); c.DrawGeometry(Black(.28), null, strip(th - 5 * s, th)); c.Pop();
            if (b.Title == "") return; FormattedText t = Big(b.Title, 46 * s, White(1), true); double most = 268 * s; if (t.Width > most) t.SetFontSize(46 * s * most / t.Width); double angle = -Math.Atan2(rise, r.Width) * 180 / Math.PI; Point o = new Point(r.X + 34 * s, r.Y + rise - 34 * s * rise / r.Width + th / 2); c.PushTransform(new RotateTransform(angle, o.X, o.Y)); t.SetForegroundBrush(Black(.3)); c.DrawText(t, new Point(o.X + 2 * s, o.Y - t.Height / 2 + 3 * s)); t.SetForegroundBrush(White(1)); c.DrawText(t, new Point(o.X, o.Y - t.Height / 2)); c.Pop();
        }

        static Geometry Hex(Point o, double a) { return Shape(true, Enumerable.Range(0, 6).Select(i => new Point(o.X + a * Math.Sin(Math.PI * i / 3), o.Y - a * Math.Cos(Math.PI * i / 3))).ToArray()); }
        static void Hive(DrawingContext c, DeskBox b, DeskMetric m, double k, double accent, List<KeyValuePair<DeskItem, Point>> at)
        {
            double s = m.S * k, w = m.Col(b) * k, h = m.Row(b) * k, a = w / Math.Sqrt(3); List<Point> mid = at.Select(x => new Point(x.Value.X, x.Value.Y + 15 * s)).ToList(), empty = new List<Point>();
            foreach (Point p in mid) foreach (Vector v in new[] { new Vector(w, 0), new Vector(-w, 0), new Vector(w / 2, h), new Vector(-w / 2, h), new Vector(w / 2, -h), new Vector(-w / 2, -h) }) { Point q = p + v; if (!mid.Concat(empty).Any(x => (x - q).Length < w * .7)) empty.Add(q); }
            Pen thin = new Pen(White(.2), Math.Max(.5, 1.3 * s)); foreach (Point q in empty) c.DrawGeometry(White(.035), thin, Hex(q, a - 5 * s));
            for (int i = 0; i < at.Count; i++) { double hue = b.Hue >= 0 ? b.Hue + (mid[i].X - (b.R.X + b.R.Width / 2) * k) / Math.Max(1, b.R.Width * k) * 16 : b.Hue == -1 ? at[i].Key.Hue : -1; Color x = hue < 0 || b.Hue == -2 ? Color.FromRgb(82, 88, 104) : Hsv(hue, .62, .47), y = hue < 0 || b.Hue == -2 ? Color.FromRgb(42, 46, 58) : Hsv(hue + 22, .7, .25), e = hue < 0 || b.Hue == -2 ? Color.FromRgb(170, 178, 196) : Hsv(hue, .8, .72); Point o = mid[i]; c.DrawGeometry(Black(.35), null, Hex(new Point(o.X, o.Y + 5 * s), a - 2 * s)); c.DrawGeometry(Grad(x, y, 90), new Pen(Grad(A(e, .95), A(e, .15), 90), 1.8 * s) { LineJoin = PenLineJoin.Round }, Hex(o, a - 4 * s)); }
        }

        static void Wave(DrawingContext c, DeskBox b, Rect r, DeskMetric m, double k, double accent)
        {
            double s = m.S * k, hue = b.Hue < 0 ? accent : b.Hue; const int N = 26; for (int i = 0; i < N; i++)
            {
                double t = i / (N - 1.0) * 2 - 1; StreamGeometry g = new StreamGeometry(); using (StreamGeometryContext z = g.Open()) { List<Point> l = new List<Point>(); for (int q = 0; q <= 160; q++) { double f = q / 160.0, x = b.R.X + b.R.Width * f, open = 10 + 46 * Math.Pow(Math.Sin(Math.PI * (f * 1.7 + .12)), 2), y = DeskPlans.Crest(b.R, x) + m.S * open * t + m.S * 12 * Math.Sin(2 * Math.PI * f * 2.3 + t * 2.4); l.Add(new Point(r.X + r.Width * f, r.Y + (y - b.R.Y) * k)); } z.BeginFigure(l[0], false, false); z.PolyLineTo(l.Skip(1).ToList(), true, true); } g.Freeze();
                Color one = b.Hue == -2 || b.Hue == -3 ? Colors.White : Hsv(hue + t * 34, .9, .68), two = b.Hue == -2 || b.Hue == -3 ? Colors.White : Hsv(hue + 60 + t * 34, .9, .7); double a = .3 + .65 * (1 - Math.Abs(t)); LinearGradientBrush w = new LinearGradientBrush(new GradientStopCollection { new GradientStop(A(one, a), 0), new GradientStop(A(two, a), .55), new GradientStop(A(one, a), 1) }, 0); w.Freeze(); if (i % 11 == 5) c.DrawGeometry(null, new Pen(new LinearGradientBrush(A(one, .2), A(two, .2), 0), 16 * s), g); c.DrawGeometry(null, new Pen(w, 1.5 * s) { LineJoin = PenLineJoin.Round }, g);
            }
        }
    }
}
