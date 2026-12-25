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
        public Point At(int c, int r) { return new Point(X0 + c * CX, Y0 + r * CY); }
    }
    internal class DeskPlan { public string Id, Title, Why; public Dictionary<DeskItem, Point> To = new Dictionary<DeskItem, Point>(); public bool Free; }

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

        /// Suggestions that fit this desktop, the best one first
        public static List<DeskPlan> Make(DeskState d)
        {
            List<DeskPlan> r = new List<DeskPlan>(); DeskGrid g = new DeskGrid(d); List<DeskItem> all = Sort(d.Items.Where(i => i.Here)); int n = all.Count; if (n == 0 || n > g.C * g.R) return r; Func<DeskKind, List<DeskItem>> of = k => all.Where(i => i.Kind == k).ToList(); List<DeskItem> games = of(DeskKind.Game), rest = all.Where(i => i.Kind != DeskKind.Game).ToList(); string first = "groups"; Board b;

            double[,] busy = Busy(d, g); int[] calm = busy == null ? null : Calm(busy, n);
            if (calm != null)
            {
                b = new Board(g, "calm"); bool tall = calm[3] >= calm[2]; b.Run(all, tall ? Columns(calm[0], 1, calm[0] + calm[2], calm[1] + calm[3], calm[1]) : Block(calm[0], calm[1], calm[2], calm[3])); b.P.Why = string.Format(L.T("dk_calm_s"), Side(calm, g.C, g.R)); r.Add(b.P);
                if (Mean(busy, calm) < .75 * Mean(busy, new[] { 0, 0, g.C, g.R })) first = "calm";
            }
            // programs left, games right, folders and files between them at the bottom
            b = new Board(g, "groups"); b.Run(of(DeskKind.System).Concat(of(DeskKind.Program)), Columns(0, 1, g.C, g.R)); b.Run(games, Columns(g.C - 1, -1, g.C, g.R)); List<DeskItem> own = of(DeskKind.Folder).Concat(of(DeskKind.File)).ToList(); int span = Math.Max(1, Math.Min(own.Count, (int)(g.C * .55))), rows = (own.Count + span - 1) / span; if (own.Count > 0) b.Run(own, Centred(own.Count, span, g.C, Math.Max(0, g.R - rows))); r.Add(b.P);
            if (games.Count >= 3) { b = new Board(g, "gamer"); int w = Math.Min(Math.Max(1, g.C - 6), (int)Math.Ceiling(Math.Sqrt(games.Count * 2.2))), h = (games.Count + w - 1) / w; b.Run(games, Centred(games.Count, w, g.C, Math.Max(0, (g.R - h) / 2))); b.Run(rest, Columns(0, 1, g.C, g.R)); b.P.Why = string.Format(L.T("dk_gamer_s"), games.Count); r.Add(b.P); if (first == "groups" && games.Count * 2 >= n) first = "gamer"; }
            b = new Board(g, "dock"); int dw = Math.Max(1, Math.Min(n, (int)(g.C * .7))), dr = (n + dw - 1) / dw; if (dr <= Math.Max(1, g.R / 2)) { List<int[]> cells = new List<int[]>(); for (int k = 0; k < dr; k++) { int m = k == 0 ? n - dw * (dr - 1) : dw; for (int i = 0; i < m; i++) cells.Add(new[] { (g.C - m) / 2 + i, g.R - dr + k }); } b.Run(all, cells); r.Add(b.P); }
            if (all.Count(i => i.Hue >= 0) >= 5)
            {
                b = new Board(g, "rainbow"); int h = Math.Max(1, Math.Min(g.R, (int)Math.Round(Math.Sqrt(n / 2.4)))), w = (n + h - 1) / h; while (w > g.C) { h++; w = (n + h - 1) / h; } int c0 = (g.C - w) / 2, r0 = Math.Max(0, (g.R - h) / 2);
                b.Run(all.OrderBy(i => i.Hue < 0 ? 1 : 0).ThenBy(i => i.Hue < 0 ? -i.Light : (i.Hue + 20) % 360).ThenBy(i => i.Light), Block(c0, r0, w, h).OrderBy(x => x[0] - c0 + x[1] - r0).ThenBy(x => x[1])); r.Add(b.P); // colours run diagonally
            }
            b = new Board(g, "wings"); List<DeskItem> left = new List<DeskItem>(), right = new List<DeskItem>(); for (int i = 0; i < n; i++) (i < (n + 1) / 2 ? left : right).Add(all[i]); int deep = Math.Min(g.R, Math.Max(3, (int)Math.Ceiling(Math.Sqrt(n / 2.0 * 2.2)))), t0 = Math.Max(0, (g.R - deep) / 2); b.Run(left, Columns(0, 1, g.C, t0 + deep, t0)); b.Run(right, Columns(g.C - 1, -1, g.C, t0 + deep, t0)); r.Add(b.P);
            DeskPlan ring = Ring(all, g); if (ring != null) r.Add(ring);
            b = new Board(g, "edge"); b.Run(all, Columns(0, 1, g.C, g.R)); r.Add(b.P);
            r = r.Where(p => p.To.Count == n).ToList(); return r.OrderBy(p => p.Id == first ? 0 : 1).ToList();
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
