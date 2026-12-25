using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Khub
{
    /// The places icons can stand on, the same ones Windows uses
    internal class DeskGrid
    {
        public double X0, Y0, CX, CY; public int C, R; public double Icon; public Rect Work;
        public DeskGrid(DeskState d)
        {
            Work = d.Work; Icon = d.IconSize; List<DeskItem> here = d.Items.Where(i => i.Here && d.Screen.Contains(new Point(i.Pos.X + d.IconSize / 2, i.Pos.Y + d.IconSize / 2))).ToList(); CX = Pitch(here.Select(i => i.Pos.X), d.CX); CY = Pitch(here.Select(i => i.Pos.Y), d.CY);
            X0 = Start(here.Select(i => i.Pos.X - Work.X), CX, Math.Max(0, (CX - Icon) / 2)) + Work.X; Y0 = Start(here.Select(i => i.Pos.Y - Work.Y), CY, 2) + Work.Y;
            C = Math.Max(1, (int)Math.Floor((Work.Right - X0 + (CX - Icon) / 2 + 1) / CX)); R = Math.Max(1, (int)Math.Floor((Work.Bottom - Y0 + 3) / CY));
        }
        /// Windows stretches the grid a little to fill the screen; the icons show by how much
        static double Pitch(IEnumerable<double> v, double least) { List<double> s = v.Select(x => Math.Round(x)).Distinct().OrderBy(x => x).ToList(); List<double> gaps = s.Zip(s.Skip(1), (a, b) => b - a).Where(x => x >= least - 1 && x < least * 1.6).ToList(); return gaps.Count < 2 ? least : gaps.GroupBy(x => x).OrderByDescending(g => g.Count()).First().Key; }
        static double Start(IEnumerable<double> v, double pitch, double normal) { var g = v.Where(x => x >= 0).Select(x => Math.Round(x % pitch)).GroupBy(x => x).OrderByDescending(x => x.Count()).FirstOrDefault(); return g != null && g.Count() > 2 && g.Key < pitch * .6 ? g.Key : normal; }
        /// The first place nobody stands on, outside these areas
        public Point? Free(IEnumerable<Point> taken, IEnumerable<Rect> not = null) { List<Point> t = taken.ToList(); List<Rect> n = not == null ? new List<Rect>() : not.ToList(); for (int c = 0; c < C; c++) for (int r = 0; r < R; r++) { Point p = At(c, r); Rect me = new Rect(p.X, p.Y, Icon, CY * .8); if (!t.Any(q => Math.Abs(q.X - p.X) < CX * .85 && Math.Abs(q.Y - p.Y) < CY * .85) && !n.Any(a => a.IntersectsWith(me))) return p; } return null; }
        public Point At(int c, int r) { return new Point(X0 + c * CX, Y0 + r * CY); }
    }
    internal class DeskPlan { public string Id, Title, Why; public Dictionary<DeskItem, Point> To = new Dictionary<DeskItem, Point>(); public bool Free, Mine; public List<DeskBox> Boxes = new List<DeskBox>(); public double Dim; public string File;
        public DeskPlan Copy() { return new DeskPlan { Id = Id, Title = Title, Why = Why, To = new Dictionary<DeskItem, Point>(To), Free = Free, Mine = Mine, Boxes = Boxes.Select(b => b.Copy()).ToList(), Dim = Dim, File = File }; } }

    internal static class DeskPlans
    {
        class Board
        {
            public readonly DeskGrid G; readonly bool[,] used; public readonly DeskPlan P; public Board(DeskGrid g, string id) { G = g; used = new bool[g.C, g.R]; P = new DeskPlan { Id = id, Title = L.T("dk_" + id), Why = L.T("dk_" + id + "_s") }; }
            public bool Ok(int c, int r) { return c >= 0 && r >= 0 && c < G.C && r < G.R && !used[c, r]; }
            public void Put(DeskItem i, int c, int r) { used[c, r] = true; P.To[i] = G.At(c, r); }
            /// One after the other on these places; what does not fit goes to the nearest free place
            public void Run(IEnumerable<DeskItem> l, IEnumerable<int[]> cells) { IEnumerator<int[]> e = cells.GetEnumerator(); int[] last = { 0, 0 }; foreach (DeskItem i in l) { int[] at = null; while (at == null && e.MoveNext()) if (Ok(e.Current[0], e.Current[1])) at = e.Current; if (at == null) at = Near(last); if (at == null) return; last = at; Put(i, at[0], at[1]); } }
            int[] Near(int[] p) { int[] b = null; int d = int.MaxValue; for (int c = 0; c < G.C; c++) for (int r = 0; r < G.R; r++) if (Ok(c, r)) { int x = Math.Abs(c - p[0]) * 3 + Math.Abs(r - p[1]) * 2; if (x < d) { d = x; b = new[] { c, r }; } } return b; }
        }
        static IEnumerable<int[]> Columns(int from, int step, int c, int r, int top = 0) { for (int i = from; i >= 0 && i < c; i += step) for (int k = top; k < r; k++) yield return new[] { i, k }; }
        static IEnumerable<int[]> Block(int c0, int r0, int w, int h) { for (int r = r0; r < r0 + h; r++) for (int c = c0; c < c0 + w; c++) yield return new[] { c, r }; }
        static List<DeskItem> Sort(IEnumerable<DeskItem> l) { return l.OrderBy(i => (int)i.Kind).ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ToList(); }
        /// Rows centred on the screen, the last one as well
        static IEnumerable<int[]> Centred(int n, int w, int c, int top) { for (int r = 0; r * w < n; r++) { int k = Math.Min(w, n - r * w); for (int i = 0; i < k; i++) yield return new[] { (c - k) / 2 + i, top + r }; } }

        /// How busy the picture is behind every place: 0 calm, 1 full of detail. Null without a picture.
        internal static double[,] Busy(DeskState d, DeskGrid g)
        {
            BitmapSource w = d.Wall as BitmapSource; if (w == null) return null; w = new FormatConvertedBitmap(w, PixelFormats.Gray8, null, 0); int pw = w.PixelWidth, ph = w.PixelHeight; byte[] p = new byte[pw * ph]; w.CopyPixels(p, pw, 0); return Busy(p, pw, ph, d, g);
        }
        internal static double[,] Busy(byte[] p, int pw, int ph, DeskState d, DeskGrid g)
        {
            double k = Math.Min(pw / d.Screen.Width, ph / d.Screen.Height), ox = (pw - d.Screen.Width * k) / 2, oy = (ph - d.Screen.Height * k) / 2; double[,] b = new double[g.C, g.R]; double top = 0;
            for (int c = 0; c < g.C; c++) for (int r = 0; r < g.R; r++)
            {
                Point a = g.At(c, r); int x0 = (int)(ox + (a.X - (g.CX - g.Icon) / 2 - d.Screen.X) * k), y0 = (int)(oy + (a.Y - d.Screen.Y) * k), x1 = (int)(x0 + g.CX * k), y1 = (int)(y0 + g.CY * k); double sum = 0; int n = 0;
                for (int y = Math.Max(0, y0); y < Math.Min(ph - 2, y1); y += 2) for (int x = Math.Max(0, x0); x < Math.Min(pw - 2, x1); x += 2) { int q = p[y * pw + x]; sum += Math.Abs(q - p[y * pw + x + 2]) + Math.Abs(q - p[(y + 2) * pw + x]); n++; } b[c, r] = n == 0 ? 0 : sum / n; top = Math.Max(top, b[c, r]);
            }
            if (top > 0) for (int c = 0; c < g.C; c++) for (int r = 0; r < g.R; r++) b[c, r] /= top; return b;
        }
        /// The calmest rectangle that holds this many icons
        internal static int[] Calm(double[,] b, int n)
        {
            int C = b.GetLength(0), R = b.GetLength(1); int[] best = null; double low = double.MaxValue;
            for (int w = 1; w <= C; w++)
            {
                int h = (n + w - 1) / w; if (h > R || (double)w / h > 7 || (double)h / w > 9) continue;
                for (int c = 0; c + w <= C; c++) for (int r = 0; r + h <= R; r++) { double s = 0, m = 0; for (int x = c; x < c + w; x++) for (int y = r; y < r + h; y++) { s += b[x, y]; m = Math.Max(m, b[x, y]); } double edge = Math.Min(c, C - c - w) + Math.Min(r, R - r - h), v = s / (w * h) * .8 + m * .2 + edge * .012 + (w * h - n) * .003; if (v < low) { low = v; best = new[] { c, r, w, h }; } }
            }
            return best;
        }
        static double Mean(double[,] b, int[] a) { double s = 0; for (int x = a[0]; x < a[0] + a[2]; x++) for (int y = a[1]; y < a[1] + a[3]; y++) s += b[x, y]; return s / (a[2] * a[3]); }
        static string Side(int[] a, int C, int R) { double x = (a[0] + a[2] / 2.0) / C, y = (a[1] + a[3] / 2.0) / R; string v = y < .38 ? "t" : y > .62 ? "b" : "m", h = x < .38 ? "l" : x > .62 ? "r" : "c"; return L.T("dk_at_" + v + h); }

        class Group { public string Title; public List<DeskItem> L; public double Hue; }
        static List<Group> Groups(List<DeskItem> all, bool four)
        {
            Func<DeskKind[], List<DeskItem>> of = k => all.Where(i => k.Contains(i.Kind)).ToList(); List<Group> g = new List<Group> { new Group { Title = L.T("dk_g1"), L = of(new[] { DeskKind.System, DeskKind.Program }), Hue = 195 }, new Group { Title = L.T("dk_g2"), L = of(new[] { DeskKind.Game }), Hue = 315 } };
            if (four) { g.Add(new Group { Title = L.T("dk_g3"), L = of(new[] { DeskKind.Folder }), Hue = 42 }); g.Add(new Group { Title = L.T("dk_g4"), L = of(new[] { DeskKind.File }), Hue = 140 }); } else g.Add(new Group { Title = L.T("dk_g5"), L = of(new[] { DeskKind.Folder, DeskKind.File }), Hue = 42 }); return g.Where(x => x.L.Count > 0).ToList();
        }
        static DeskPlan New(string id) { return new DeskPlan { Id = id, Title = L.T("dk_" + id), Why = L.T("dk_" + id + "_s"), Free = true }; }
        /// Icons row by row into a panel; a last row that is not full is centred when wanted
        internal static void Fill(DeskPlan p, DeskBox b, IList<DeskItem> l, DeskMetric m, bool centre = false) { int cols = m.Cols(b); for (int i = 0; i < l.Count; i++) { int r = i / cols, k = Math.Min(cols, l.Count - r * cols); Point at = m.Cell(b, i % cols, r); if (centre) at.X = Math.Round(at.X + (cols - k) * m.CX / 2); p.To[l[i]] = at; } }
        static DeskBox Add(DeskPlan p, IList<DeskItem> l, int cols, double x, double y, string style, string title, double hue, DeskMetric m, double tall = 0, bool centre = false) { Size z = m.Fit(l.Count, cols, title != ""); DeskBox b = new DeskBox { R = new Rect(Math.Round(x), Math.Round(y), z.Width, Math.Max(z.Height, tall)), Style = style, Title = title, Hue = hue }; p.Boxes.Add(b); Fill(p, b, l, m, centre); return b; }
        static double Busyness(double[,] b, DeskGrid g, Rect r) { if (b == null) return 0; double s = 0; int n = 0; for (int c = 0; c < g.C; c++) for (int k = 0; k < g.R; k++) { Point p = g.At(c, k); if (r.Contains(new Point(p.X + g.Icon / 2, p.Y + g.Icon / 2))) { s += b[c, k]; n++; } } return n == 0 ? 0 : s / n; }

        /// Designs that fit this desktop, the best one first
        public static List<DeskPlan> Make(DeskState d)
        {
            List<DeskPlan> r = new List<DeskPlan>(); DeskGrid g = new DeskGrid(d); List<DeskItem> all = Sort(d.Items.Where(i => i.Here)); int n = all.Count; if (n == 0 || n > g.C * g.R) return r; DeskMetric m = new DeskMetric(d); double[,] busy = d.Guess ? null : Busy(d, g); Rect w = d.Work; double gap = Math.Round(22 * m.S), edge = Math.Round(28 * m.S); List<DeskItem> games = all.Where(i => i.Kind == DeskKind.Game).ToList(), rest = all.Where(i => i.Kind != DeskKind.Game).ToList();
            foreach (DeskPlan p in new[] { Glass(all, m, w, gap, busy, g), Shelf(games, rest, m, w, gap), Side(all, m, w, edge, busy, g), Neon(all, m, w, edge), Tiles(all, m, w), Dock(all, m, w, edge), Orbit(all, g, d, m), Calm_(all, g, busy), Plain(all, g) }) if (p != null && p.To.Count == n && Inside(p, w, m)) r.Add(p);
            string first = games.Count * 2 >= n ? "shelf" : "glass"; return r.OrderBy(p => p.Id == first ? 0 : 1).ToList();
        }
        static bool Inside(DeskPlan p, Rect w, DeskMetric m) { Rect a = w; a.Inflate(1, 1); return p.Boxes.All(b => a.Contains(b.R)) && p.To.Values.All(q => a.Contains(q) && q.X + m.Icon <= a.Right && q.Y + m.Icon <= a.Bottom); }
        /// Panels side by side, all equally tall, where the picture is calmest
        static DeskPlan Glass(List<DeskItem> all, DeskMetric m, Rect w, double gap, double[,] busy, DeskGrid g)
        {
            List<Group> l = Groups(all, false); for (int rows = 2; rows * m.CY + m.Head + m.Pad < w.Height * .94; rows++)
            {
                int[] cols = l.Select(x => Math.Max(2, (x.L.Count + rows - 1) / rows)).ToArray(); double wide = cols.Sum(c => m.Fit(1, c, true).Width) + gap * (l.Count - 1), tall = m.Fit(rows, 1, true).Height; if (wide > w.Width * (rows < 5 ? .72 : .95)) continue;
                double px = w.X + (w.Width - wide) / 2, room = w.Height - tall; double y = new[] { room / 2, room * .12, room * .88 }.Select(o => w.Y + o).OrderBy(o => Busyness(busy, g, new Rect(px, o, wide, tall)) + (Math.Abs(o - w.Y - room / 2) < 1 ? -.06 : 0)).First(); DeskPlan p = New("glass"); for (int i = 0; i < l.Count; i++) { DeskBox b = Add(p, l[i].L, cols[i], px, y, "glass", l[i].Title, -1, m, tall); px += b.R.Width + gap; } return p;
            }
            return null;
        }
        /// Games on lit shelves, everything else in a glass bar at the bottom
        static DeskPlan Shelf(List<DeskItem> games, List<DeskItem> rest, DeskMetric m, Rect w, double gap)
        {
            if (games.Count < 3) return null; DeskPlan p = New("shelf"); p.Why = string.Format(p.Why, games.Count); p.Dim = .18; double floor = w.Bottom - gap; if (rest.Count > 0) { int most = (int)((w.Width * .92 - 2 * m.Pad) / m.CX), c = rest.Count <= most ? rest.Count : (rest.Count + (rest.Count + most - 1) / most - 1) / ((rest.Count + most - 1) / most); if (c < 1) return null; Size z = m.Fit(rest.Count, c, false); DeskBox bar = Add(p, rest, c, w.X + (w.Width - z.Width) / 2, floor - z.Height, "glass", "", -1, m, 0, true); floor = bar.R.Y - gap; }
            for (int rows = games.Count > 5 ? 2 : 1; rows < 9; rows++) { int c = (games.Count + rows - 1) / rows; Size z = m.Fit(games.Count, c, true); if (z.Width > w.Width * .66) continue; if (z.Height > floor - w.Y - gap) return null; Add(p, games, c, w.X + (w.Width - z.Width) / 2, w.Y + (floor - w.Y - z.Height) / 2, "shelf", L.T("dk_g2"), -1, m, 0, true); return p; } return null;
        }
        /// One tall glass panel on the calmer side, with a heading for every kind
        static DeskPlan Side(List<DeskItem> all, DeskMetric m, Rect w, double edge, double[,] busy, DeskGrid g)
        {
            List<Group> l = Groups(all, true); double head = Math.Round(34 * m.S); for (int cols = 3; cols <= 10; cols++)
            {
                double tall = l.Sum(x => head + ((x.L.Count + cols - 1) / cols) * m.CY) + 2 * m.Pad, wide = cols * m.CX + 2 * m.Pad; if (tall > w.Height - 2 * edge) continue; Rect a = new Rect(w.X + edge, w.Y + edge, wide, w.Height - 2 * edge), b = a; b.X = w.Right - edge - wide; if (Busyness(busy, g, b) < Busyness(busy, g, a)) a = b;
                DeskPlan p = New("side"); p.Boxes.Add(new DeskBox { R = a, Style = "glass" }); double y = a.Y + m.Pad + Math.Max(0, Math.Min(18 * m.S, (a.Height - tall) / (l.Count + 1))), more = Math.Min(26 * m.S, (a.Bottom - m.Pad - y - (tall - 2 * m.Pad)) / Math.Max(1, l.Count)); foreach (Group x in l) { p.Boxes.Add(new DeskBox { R = new Rect(a.X + m.Pad + 6 * m.S, Math.Round(y), a.Width - 2 * m.Pad - 12 * m.S, head - 8 * m.S), Style = "label", Title = x.Title, Hue = x.Hue }); y += head; for (int i = 0; i < x.L.Count; i++) p.To[x.L[i]] = new Point(Math.Round(a.X + m.Pad + i % cols * m.CX + (m.CX - m.Icon) / 2), Math.Round(y + i / cols * m.CY)); y += (x.L.Count + cols - 1) / cols * m.CY + Math.Max(0, more); } return p;
            }
            return null;
        }
        /// Glowing frames in the corners
        static DeskPlan Neon(List<DeskItem> all, DeskMetric m, Rect w, double edge)
        {
            List<Group> l = Groups(all, true); if (l.Count < 2) return null; DeskPlan p = New("neon"); p.Dim = .42; for (int i = 0; i < l.Count; i++)
            {
                int c = 0; Size z = new Size(); for (int k = Math.Max(3, (int)Math.Ceiling(Math.Sqrt(l[i].L.Count * 1.6))); k < 16; k++) { z = m.Fit(l[i].L.Count, k, true); if (z.Width > w.Width * .47) break; if (z.Height <= (w.Height - 3 * edge) / 2) { c = k; break; } } if (c == 0) return null;
                bool right = i % 2 == 1, low = i > 1; Add(p, l[i].L, c, right ? w.Right - edge - z.Width : w.X + edge, low ? w.Bottom - edge - z.Height : w.Y + edge, "neon", l[i].Title, l[i].Hue, m);
            } return p;
        }
        /// Every icon on its own tile in its own colour, the colours running diagonally
        static DeskPlan Tiles(List<DeskItem> all, DeskMetric m, Rect w)
        {
            int n = all.Count; if (n < 4) return null; int cols = Math.Max(3, (int)Math.Round(Math.Sqrt(n * 2.3))); Size z; while (true) { z = m.Fit(n, cols, false); if (z.Height <= w.Height * .9) break; cols++; if (cols > 60) return null; } if (z.Width > w.Width * .96) return null;
            DeskPlan p = New("tiles"); p.Dim = .16; DeskBox b = new DeskBox { R = new Rect(Math.Round(w.X + (w.Width - z.Width) / 2), Math.Round(w.Y + (w.Height - z.Height) / 2), z.Width, z.Height), Style = "tiles" }; p.Boxes.Add(b); int rows = (n + cols - 1) / cols; List<int[]> cells = new List<int[]>(); for (int i = 0; i < n; i++) cells.Add(new[] { i % cols, i / cols }); int last = n - (rows - 1) * cols; List<DeskItem> hue = all.OrderBy(i => i.Hue < 0 ? 1 : 0).ThenBy(i => i.Hue < 0 ? -i.Light : (i.Hue + 20) % 360).ThenBy(i => i.Light).ToList(); int at = 0;
            foreach (int[] c in cells.OrderBy(x => x[0] + x[1]).ThenBy(x => x[1])) { Point q = m.Cell(b, c[0], c[1]); if (c[1] == rows - 1) q.X = Math.Round(q.X + (cols - last) * m.CX / 2); p.To[hue[at++]] = q; } return p;
        }
        /// A glass bar at the bottom like on a Mac, with thin lines between the kinds
        static DeskPlan Dock(List<DeskItem> all, DeskMetric m, Rect w, double edge)
        {
            List<Group> l = Groups(all, false); double line = Math.Round(26 * m.S); for (int rows = 1; rows <= 4; rows++)
            {
                int[] cols = l.Select(x => (x.L.Count + rows - 1) / rows).ToArray(); double wide = cols.Sum() * m.CX + line * (l.Count - 1) + 2 * m.Pad, tall = rows * m.CY + m.Pad * 1.6; if (wide > w.Width * .95) continue; DeskPlan p = New("dock"); DeskBox b = new DeskBox { R = new Rect(Math.Round(w.X + (w.Width - wide) / 2), Math.Round(w.Bottom - edge * .7 - tall), wide, tall), Style = "glass" }; p.Boxes.Add(b); double px = b.R.X + m.Pad;
                for (int i = 0; i < l.Count; i++) { for (int k = 0; k < l[i].L.Count; k++) p.To[l[i].L[k]] = new Point(Math.Round(px + k % cols[i] * m.CX + (m.CX - m.Icon) / 2), Math.Round(b.R.Y + m.Pad + k / cols[i] * m.CY)); px += cols[i] * m.CX; if (i < l.Count - 1) p.Boxes.Add(new DeskBox { R = new Rect(Math.Round(px + line / 2), b.R.Y + m.Pad, Math.Max(1, 1.5 * m.S), tall - 2 * m.Pad), Style = "rule" }); px += line; } return p;
            } return null;
        }
        static DeskPlan Orbit(List<DeskItem> all, DeskGrid g, DeskState d, DeskMetric m)
        {
            DeskPlan p = Ring(all, g); if (p == null) return null; p.Dim = .34; Point o = new Point(g.Work.X + g.Work.Width / 2, g.Work.Y + g.Work.Height / 2 - g.CY * .42 + g.Icon / 2); foreach (double q in p.To.Values.Select(x => Math.Round((new Point(x.X + g.Icon / 2, x.Y + g.Icon / 2) - o).Length / 8) * 8).GroupBy(x => x).Where(x => x.Count() > 2).Select(x => x.Key).OrderByDescending(x => x).Aggregate(new List<double>(), (a, x) => { if (a.Count == 0 || a.Last() - x > 30) a.Add(x); return a; })) p.Boxes.Add(new DeskBox { R = new Rect(o.X - q, o.Y - q, 2 * q, 2 * q), Style = "orbit" }); return p;
        }
        static DeskPlan Calm_(List<DeskItem> all, DeskGrid g, double[,] busy)
        {
            if (busy == null) return null; int[] calm = Calm(busy, all.Count); if (calm == null) return null; Board b = new Board(g, "calm"); b.Run(all, calm[3] >= calm[2] ? Columns(calm[0], 1, calm[0] + calm[2], calm[1] + calm[3], calm[1]) : Block(calm[0], calm[1], calm[2], calm[3])); b.P.Why = string.Format(L.T("dk_calm_s"), Side(calm, g.C, g.R)); return b.P;
        }
        /// programs left, games right, folders and files between them at the bottom
        static DeskPlan Plain(List<DeskItem> all, DeskGrid g)
        {
            Func<DeskKind, List<DeskItem>> of = k => all.Where(i => i.Kind == k).ToList(); Board b = new Board(g, "groups"); b.Run(of(DeskKind.System).Concat(of(DeskKind.Program)), Columns(0, 1, g.C, g.R)); b.Run(of(DeskKind.Game), Columns(g.C - 1, -1, g.C, g.R)); List<DeskItem> own = of(DeskKind.Folder).Concat(of(DeskKind.File)).ToList(); int span = Math.Max(1, Math.Min(own.Count, (int)(g.C * .55))), rows = (own.Count + span - 1) / span; if (own.Count > 0) b.Run(own, Centred(own.Count, span, g.C, Math.Max(0, g.R - rows))); return b.P;
        }
        /// One or two circles around the middle of the screen
        static DeskPlan Ring(List<DeskItem> all, DeskGrid g)
        {
            int n = all.Count; if (n < 6) return null; double need = Math.Max(g.CX, g.CY) * 1.04, most = Math.Min(g.Work.Width, g.Work.Height) / 2 - g.CY * .62, cx = g.Work.X + g.Work.Width / 2 - g.Icon / 2, cy = g.Work.Y + g.Work.Height / 2 - g.CY * .42; int fits = (int)(2 * Math.PI * most / need), inner = 0; if (n > fits) { double r2 = most - g.CY * 1.12; inner = n - fits; if (r2 < g.CY || inner > (int)(2 * Math.PI * r2 / need)) return null; }
            DeskPlan p = new DeskPlan { Id = "ring", Title = L.T("dk_ring"), Why = L.T("dk_ring_s"), Free = true }; int outer = n - inner; double r1 = inner > 0 ? most : Math.Max(Math.Min(most, outer * need / (2 * Math.PI)), Math.Min(most, g.CY * 2.1));
            for (int i = 0; i < n; i++) { bool o = i < outer; int k = o ? i : i - outer, m = o ? outer : inner; double a = -Math.PI / 2 + 2 * Math.PI * k / m, q = o ? r1 : most - g.CY * 1.12; p.To[all[i]] = new Point(Math.Round(cx + Math.Cos(a) * q), Math.Round(cy + Math.Sin(a) * q)); } return p;
        }
    }
}
