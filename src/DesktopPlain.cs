using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Khub
{
    /// Designs that only move the icons. Nothing is drawn, the wallpaper stays as it is.
    internal static partial class DeskPlans
    {
        static DeskPlan Bare(string id, DeskPlan from) { if (from == null) return null; DeskPlan p = New(id); p.To = new Dictionary<DeskItem, Point>(from.To); return p; }
        static DeskPlan Cells(string id, DeskGrid g, IEnumerable<DeskItem> l, IEnumerable<int[]> cells) { Board b = new Board(g, id); b.Run(l, cells); return b.P; }

        public static List<DeskPlan> Simple(DeskState d, List<DeskPlan> made)
        {
            List<DeskPlan> r = new List<DeskPlan>(); DeskGrid g = new DeskGrid(d); List<DeskItem> all = Sort(d.Items.Where(i => i.Here)); int n = all.Count, C = g.C, R = g.R; if (n == 0 || n > C * R) return r; DeskMetric m = new DeskMetric(d); Func<string, DeskPlan> of = k => made.FirstOrDefault(x => x.Id == k);
            int wide = Math.Max(1, Math.Min(n, (int)(C * .8))), low = (n + wide - 1) / wide, mid = Math.Max(1, Math.Min(C, (int)Math.Round(Math.Sqrt(n * 1.9)))); while (mid < C && (n + mid - 1) / mid > R) mid++; int deep = (n + mid - 1) / mid;
            DeskPlan[] list =
            {
                of("calm"), Cells("p_left", g, all, Columns(0, 1, C, R)), Bare("p_ring", of("ring")), Cells("p_bottom", g, all, Centred(n, wide, C, Math.Max(0, R - low))), Heart(all, g), Corners(all, g), Bare("p_wave", of("wave")), Cells("p_middle", g, all, Centred(n, mid, C, (R - deep) / 2)), Frame(all, g),
                of("groups"), Pyramid(all, g), Cells("p_right", g, all, Columns(C - 1, -1, C, R)), Line("p_smile", all, g, t => .5 - 2 * (t - .5) * (t - .5)), Bare("p_hive", of("hive")), Cells("p_top", g, all, Centred(n, wide, C, 0)), Cells("p_colour", g, ByHue(all), Columns(0, 1, C, R)),
                Diamond(all, g), Line("p_stairs", all, g, t => t), Sides(all, g), Airy(all, g), Cells("p_abc", g, all.OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase), Columns(0, 1, C, R)),
            };
            foreach (DeskPlan p in list) if (p != null && p.To.Count == n && Inside(p, d.Work, m) && Clear(p, g)) { p.Cat = "plain"; r.Add(p); } return r;
        }
        /// No icon may lie on the name of another
        static bool Clear(DeskPlan p, DeskGrid g) { List<Point> v = p.To.Values.ToList(); for (int i = 0; i < v.Count; i++) for (int k = i + 1; k < v.Count; k++) if (Math.Abs(v[i].X - v[k].X) < g.CX * .92 && Math.Abs(v[i].Y - v[k].Y) < g.CY * .84) return false; return true; }

        /// Every kind in a corner of its own
        static DeskPlan Corners(List<DeskItem> all, DeskGrid g)
        {
            List<Group> l = Groups(all, true); if (l.Count < 2) return null; Board b = new Board(g, "p_corners"); for (int i = 0; i < l.Count; i++)
            {
                int n = l[i].L.Count, w = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(n * 1.5))), h = (n + w - 1) / w; while (h > g.R / 2 && w < g.C / 2) { w++; h = (n + w - 1) / w; } if (h > g.R / 2 || w > g.C / 2) return null; bool right = i % 2 == 1, down = i > 1;
                b.Run(l[i].L, Enumerable.Range(0, n).Select(k => new[] { right ? g.C - 1 - k % w : k % w, down ? g.R - 1 - k / w : k / w }));
            } return b.P;
        }
        /// Along the edge of the screen, evenly
        static DeskPlan Frame(List<DeskItem> all, DeskGrid g)
        {
            List<int[]> e = new List<int[]>(); for (int c = 0; c < g.C; c++) e.Add(new[] { c, 0 }); for (int r = 1; r < g.R; r++) e.Add(new[] { g.C - 1, r }); for (int c = g.C - 2; c >= 0; c--) e.Add(new[] { c, g.R - 1 }); for (int r = g.R - 2; r > 0; r--) e.Add(new[] { 0, r });
            int n = all.Count; if (n < 8 || n > e.Count) return null; return Cells("p_frame", g, all, Enumerable.Range(0, n).Select(i => e[(int)((long)i * e.Count / n)]));
        }
        /// Half on the left, half on the right, the middle stays free
        static DeskPlan Sides(List<DeskItem> all, DeskGrid g) { int half = (all.Count + 1) / 2; if (all.Count < 4 || (half + g.R - 1) / g.R > g.C / 3) return null; Board b = new Board(g, "p_sides"); b.Run(all.Take(half), Columns(0, 1, g.C, g.R)); b.Run(all.Skip(half), Columns(g.C - 1, -1, g.C, g.R)); return b.P; }
        /// Every second place, with air around every icon
        static DeskPlan Airy(List<DeskItem> all, DeskGrid g)
        {
            int n = all.Count, C = (g.C + 1) / 2, R = (g.R + 1) / 2; if (n < 2 || n > C * R) return null; int w = Math.Min(C, Math.Max(2, (int)Math.Ceiling(Math.Sqrt(n * 1.9)))); while ((n + w - 1) / w > R) w++; int h = (n + w - 1) / w, x = (g.C - (2 * w - 1)) / 2, y = (g.R - (2 * h - 1)) / 2; return Cells("p_airy", g, all, Enumerable.Range(0, n).Select(i => new[] { x + i % w * 2, y + i / w * 2 }));
        }
        /// The places nearest to the middle, counted in steps, make a diamond
        static DeskPlan Diamond(List<DeskItem> all, DeskGrid g) { int n = all.Count; if (n < 5) return null; double cx = (g.C - 1) / 2, cy = (g.R - 1) / 2; List<int[]> l = Block(0, 0, g.C, g.R).OrderBy(q => Math.Abs(q[0] - cx) + Math.Abs(q[1] - cy)).ThenBy(q => Math.Abs(q[0] - cx)).Take(n).OrderBy(q => q[1]).ThenBy(q => q[0]).ToList(); return Cells("p_diamond", g, all, l); }
        /// One, three, five … what is left over widens the lower rows
        static DeskPlan Pyramid(List<DeskItem> all, DeskGrid g)
        {
            int n = all.Count, rows = (int)Math.Floor(Math.Sqrt(n)), over = n - rows * rows; if (n < 4 || rows > g.R) return null; DeskPlan p = New("p_pyramid"); double cx = g.Work.X + g.Work.Width / 2 - g.Icon / 2, y = g.Work.Y + (g.Work.Height - rows * g.CY) / 2; int at = 0;
            for (int r = 0; r < rows; r++) { int up = rows - 1 - r, k = 2 * r + 1 + over / rows + (up < over % rows ? 1 : 0); for (int i = 0; i < k; i++) p.To[all[at++]] = new Point(Math.Round(cx + (i - (k - 1) / 2.0) * g.CX), Math.Round(y + r * g.CY)); } return p;
        }
        /// Along a line from left to right; f says how far down it is, 0 to 1
        static DeskPlan Line(string id, List<DeskItem> all, DeskGrid g, Func<double, double> f)
        {
            int n = all.Count, per = (int)(g.Work.Width * .94 / (g.CX * 1.04)); if (n < 5 || per < 4) return null; int rows = (n + per - 1) / per; double ry = g.CY * 1.12, room = g.Work.Height - rows * ry; if (room < g.CY * 1.5) return null; double tall = Math.Min(room, g.Work.Height * .62), top = g.Work.Y + (g.Work.Height - tall - rows * ry) / 2; DeskPlan p = New(id); int at = 0;
            for (int r = 0; r < rows; r++) { int k = (n - at + rows - r - 1) / (rows - r); double step = Math.Min(g.CX * 1.5, g.Work.Width * .94 / k), x0 = g.Work.X + (g.Work.Width - step * (k - 1)) / 2; for (int i = 0; i < k; i++) p.To[all[at++]] = new Point(Math.Round(x0 + i * step - g.Icon / 2), Math.Round(top + r * ry + tall * f(k == 1 ? .5 : i / (k - 1.0)))); } return p;
        }
        /// The outline of a heart, as small as the icons allow
        static DeskPlan Heart(List<DeskItem> all, DeskGrid g)
        {
            int n = all.Count; if (n < 10) return null; double cx = g.Work.X + g.Work.Width / 2, cy = g.Work.Y + (g.Work.Height - g.CY * .25) / 2, most = (g.Work.Height - g.CY * 1.05) / 29; DeskPlan p = null; foreach (double fat in new[] { 1.22, 1.5, 1.8 }) for (double s = most * .55; s <= most * 1.001; s += most * .05)
            {
                List<Point> c = new List<Point>(); List<double> len = new List<double>(); double L = 0; for (int i = 0; i <= 720; i++) { double t = Math.PI + 2 * Math.PI * i / 720, x = 16 * Math.Pow(Math.Sin(t), 3) * fat, y = -(13 * Math.Cos(t) - 5 * Math.Cos(2 * t) - 2 * Math.Cos(3 * t) - Math.Cos(4 * t)) - 2.5; Point q = new Point(cx + x * s, cy + y * s); if (i > 0) { Vector v = q - c[i - 1]; L += Math.Max(Math.Abs(v.X) / g.CX, Math.Abs(v.Y) / g.CY) * .5 + Math.Sqrt(v.X * v.X / g.CX / g.CX + v.Y * v.Y / g.CY / g.CY) * .5; } c.Add(q); len.Add(L); }
                if (L / n < 1) continue; p = New("p_heart"); int at = 0; for (int i = 0; i < n; i++) { while (at < 720 && len[at] < L * i / n) at++; p.To[all[i]] = new Point(Math.Round(c[at].X - g.Icon / 2), Math.Round(c[at].Y - g.Icon / 2)); } if (Clear(p, g)) return p;
            }
            /* too many for the outline: a full heart, from the middle outwards */
            double mx = (g.C - 1) / 2, my = (g.R - 1) / 2 + .35; if (g.R < 7) return null; Func<int[], double> size = q => { for (double z = .4; z < 40; z += .1) { double x = (q[0] - mx) * g.CX / g.CY / z / 1.12, y = (my - q[1]) / z + .12, a = x * x + y * y - 1; if (a * a * a - x * x * y * y * y <= 0) return z; } return 99; };
            return Cells("p_heart", g, all, Block(0, 0, g.C, g.R).Select(q => new { q, z = size(q) }).OrderBy(q => q.z).ThenBy(q => Math.Abs(q.q[0] - mx)).Take(n).Select(q => q.q).OrderBy(q => q[1]).ThenBy(q => q[0]));
        }
    }
}
