using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Khub
{
    /// The desktop in its real size, to be arranged by hand. Only positions and drawings change here, never files.
    internal class DeskEdit : FrameworkElement
    {
        public readonly DeskState D; public DeskPlan P; public readonly DeskMetric M; readonly DeskGrid g; public readonly HashSet<DeskItem> Sel = new HashSet<DeskItem>(); public DeskBox Box; public bool Snap = true; public Action Changed = delegate { };
        readonly Stack<DeskPlan> undo = new Stack<DeskPlan>(), redo = new Stack<DeskPlan>(); readonly DrawingVisual wall = new DrawingVisual(), boxes = new DrawingVisual(), icons = new DrawingVisual(), over = new DrawingVisual(); readonly DrawingVisual[] layers; readonly Dictionary<DeskItem, FormattedText> words = new Dictionary<DeskItem, FormattedText>(); double drawn;
        string mode = ""; Point start; DeskItem lead; DeskPlan before; Rect box0; int grip; Rect rubber; List<DeskItem> inside = new List<DeskItem>(); double? guideX, guideY; HashSet<DeskItem> sel0 = new HashSet<DeskItem>();
        public DeskEdit(DeskState d, DeskPlan p) { D = d; P = p.Copy(); dim0 = P.Dim; M = new DeskMetric(d); g = new DeskGrid(d); layers = new[] { wall, boxes, icons, over }; foreach (DrawingVisual v in layers) { RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality); AddVisualChild(v); } Focusable = true; FocusVisualStyle = null; ClipToBounds = true; SizeChanged += delegate { All(); }; }
        protected override int VisualChildrenCount { get { return 4; } } protected override Visual GetVisualChild(int i) { return layers[i]; }
        protected override void OnRender(DrawingContext c) { c.DrawRectangle(Brushes.Black, null, new Rect(RenderSize)); } // so that the mouse is felt everywhere
        double K { get { return ActualWidth / D.Screen.Width; } } Point In(Point q) { return new Point(q.X / K + D.Screen.X, q.Y / K + D.Screen.Y); } Rect Out(Rect r) { return new Rect((r.X - D.Screen.X) * K, (r.Y - D.Screen.Y) * K, r.Width * K, r.Height * K); }
        Rect Icon(DeskItem i) { Point q = P.To[i]; return new Rect(q.X, q.Y, M.Icon, M.Icon); } static Point Mid(Rect r) { return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }
        public bool CanUndo { get { return undo.Count > 0; } } public bool CanRedo { get { return redo.Count > 0; } } readonly double dim0; public bool Dirty { get { return undo.Count > 0 || Math.Abs(P.Dim - dim0) > .001; } }

        void All() { if (ActualWidth < 1) return; using (DrawingContext c = wall.RenderOpen()) DeskPaint.Wall(c, D, P.Dim, K); Boxes_(); Icons_(); Over(); }
        void Boxes_() { if (ActualWidth < 1) return; using (DrawingContext c = boxes.RenderOpen()) DeskPaint.Boxes(c, D, P.Boxes, K, P.To); }
        void Icons_()
        {
            if (ActualWidth < 1) return; double k = K, size = M.Icon * k; if (Math.Abs(drawn - k) > 1e-6) { words.Clear(); drawn = k; }
            using (DrawingContext c = icons.RenderOpen()) foreach (KeyValuePair<DeskItem, Point> x in P.To)
            {
                Rect r = Out(new Rect(x.Value.X, x.Value.Y, M.Icon, M.Icon)); if (Sel.Contains(x.Key)) { Rect s = Out(Cell(x.Value)); c.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(70, 90, 170, 255)), new Pen(new SolidColorBrush(Color.FromArgb(190, 130, 195, 255)), 1), s, 6, 6); }
                if (x.Key.Icon != null) { double w = x.Key.Icon.Width, h = x.Key.Icon.Height, z = size / Math.Max(1, Math.Max(w, h)); c.DrawImage(x.Key.Icon, new Rect(r.X + (size - w * z) / 2, r.Y + (size - h * z) / 2, w * z, h * z)); }
                FormattedText t; if (!words.TryGetValue(x.Key, out t)) words[x.Key] = t = new FormattedText(x.Key.Title, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), Math.Max(4, 12 * M.S * k), Brushes.White, 1.0) { MaxTextWidth = Math.Max(8, D.CX * .96 * k), MaxLineCount = 2, TextAlignment = TextAlignment.Center, Trimming = TextTrimming.CharacterEllipsis };
                Point o = new Point(r.X + size / 2 - t.MaxTextWidth / 2, r.Bottom + 3 * M.S * k); c.PushOpacity(.7); t.SetForegroundBrush(Brushes.Black); c.DrawText(t, new Point(o.X + 1, o.Y + 1)); c.Pop(); t.SetForegroundBrush(Brushes.White); c.DrawText(t, o);
            }
        }
        Rect Cell(Point q) { return new Rect(q.X + M.Icon / 2 - D.CX / 2, q.Y - 5 * M.S, D.CX, D.CY); }
        static readonly Pen Line = Fz(new Pen(new SolidColorBrush(Color.FromArgb(230, 110, 190, 255)), 1.5)), Dash = Fz(new Pen(new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)), 1.3) { DashStyle = new DashStyle(new double[] { 4, 3 }, 0) }), Guide = Fz(new Pen(new SolidColorBrush(Color.FromRgb(255, 92, 170)), 1)); static Pen Fz(Pen p) { p.Freeze(); return p; }
        Point[] Grips(Rect r) { return new[] { new Point(r.Right, r.Bottom), new Point(r.Right, r.Y + r.Height / 2), new Point(r.X + r.Width / 2, r.Bottom), new Point(r.X, r.Y), new Point(r.X, r.Y + r.Height / 2), new Point(r.X + r.Width / 2, r.Y) }; }
        void Over()
        {
            if (ActualWidth < 1) return; using (DrawingContext c = over.RenderOpen())
            {
                if (Box != null) { Rect r = Out(Box.R); c.DrawRoundedRectangle(null, Dash, r, 10, 10); foreach (Point q in Grips(r)) c.DrawEllipse(Brushes.White, Line, q, 5, 5); }
                if (mode == "icons" && Snap && lead != null) { Point q = Near(P.To[lead], lead); c.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), Dash, Out(Cell(q)), 8, 8); }
                if (guideX != null) c.DrawLine(Guide, new Point((guideX.Value - D.Screen.X) * K, 0), new Point((guideX.Value - D.Screen.X) * K, ActualHeight)); if (guideY != null) c.DrawLine(Guide, new Point(0, (guideY.Value - D.Screen.Y) * K), new Point(ActualWidth, (guideY.Value - D.Screen.Y) * K));
                if (mode == "rubber") c.DrawRectangle(new SolidColorBrush(Color.FromArgb(45, 90, 170, 255)), Line, Out(rubber));
                List<Point> v = P.To.Values.ToList(); if (mode == "") foreach (Point q in v.Where(a => v.Count(b => Math.Abs(a.X - b.X) < M.Icon * .8 && Math.Abs(a.Y - b.Y) < M.Icon * .8) > 1)) c.DrawRoundedRectangle(null, new Pen(Brushes.OrangeRed, 1.5), Out(Cell(q)), 6, 6); // two icons on one place
            }
        }
        void Fresh() { Boxes_(); Icons_(); Over(); Changed(); }
        /// Remembers how it was, then changes it
        public void Do(Action a) { DeskPlan b = P.Copy(); a(); undo.Push(b); redo.Clear(); Fresh(); }
        public void Undo() { Swap(undo, redo); } public void Redo() { Swap(redo, undo); }
        void Swap(Stack<DeskPlan> from, Stack<DeskPlan> to) { if (from.Count == 0) return; int at = Box == null ? -1 : P.Boxes.IndexOf(Box); to.Push(P.Copy()); P = from.Pop(); Box = at >= 0 && at < P.Boxes.Count ? P.Boxes[at] : null; All(); Changed(); }

        public List<DeskItem> Inside(DeskBox b) { return P.To.Where(x => b.Has(new Point(x.Value.X + M.Icon / 2, x.Value.Y + M.Icon / 2))).OrderBy(x => Math.Round((x.Value.Y - b.R.Y) / M.Row(b))).ThenBy(x => x.Value.X).Select(x => x.Key).ToList(); }
        DeskBox Under(Point q) { return P.Boxes.Where(b => b.Has(q)).OrderBy(b => b.R.Width * b.R.Height).FirstOrDefault(b => b.Style != "rule"); }
        int Rows(DeskBox b) { return Math.Max(1, (int)Math.Floor((b.R.Height - M.Top(b) + M.Row(b) * .25) / M.Row(b))); }
        bool Busy(Point q, DeskItem me, ICollection<DeskItem> but) { return P.To.Any(x => x.Key != me && (but == null || !but.Contains(x.Key)) && Math.Abs(x.Value.X - q.X) < M.Icon * .8 && Math.Abs(x.Value.Y - q.Y) < D.CY * .6); }
        /// The place an icon would snap to: a cell of the panel it is over, else the grid of the desktop
        IEnumerable<Point> Places(Point q)
        {
            DeskBox b = P.Boxes.Where(x => x.Holds && x.R.Contains(new Point(q.X + M.Icon / 2, q.Y + M.Icon / 2))).OrderBy(x => x.R.Width * x.R.Height).FirstOrDefault(); List<Point> l = new List<Point>(); if (b != null) { int c = M.Cols(b), r = Rows(b); for (int y = 0; y < r; y++) for (int x = 0; x < c; x++) l.Add(M.Cell(b, x, y)); } else for (int x = 0; x < g.C; x++) for (int y = 0; y < g.R; y++) l.Add(g.At(x, y)); return l.OrderBy(a => (a - q).Length);
        }
        Point Near(Point q, DeskItem me) { return Places(q).First(); }
        Point Clamp(Point q) { return new Point(Math.Max(D.Work.X, Math.Min(D.Work.Right - M.Icon, q.X)), Math.Max(D.Work.Y, Math.Min(D.Work.Bottom - D.CY + 6 * M.S, q.Y))); }
        /// Lays icons down; on the grid each takes the nearest free place
        internal void Drop(IEnumerable<DeskItem> l) { HashSet<DeskItem> open = new HashSet<DeskItem>(l); foreach (DeskItem i in l.OrderBy(x => P.To[x].Y).ThenBy(x => P.To[x].X).ToList()) { Point q = Clamp(P.To[i]); if (Snap) { List<Point> a = Places(q).ToList(); q = a.Where(x => !Busy(x, i, open)).Select(x => (Point?)x).FirstOrDefault() ?? g.Free(P.To.Where(x => x.Key != i).Select(x => x.Value)) ?? q; } P.To[i] = q; open.Remove(i); } }
        Rect Keep(Rect r) { r.Width = Math.Min(r.Width, D.Work.Width); r.Height = Math.Min(r.Height, D.Work.Height); r.X = Math.Max(D.Work.X, Math.Min(D.Work.Right - r.Width, r.X)); r.Y = Math.Max(D.Work.Y, Math.Min(D.Work.Bottom - r.Height, r.Y)); return r; }
        void Reflow(DeskBox b, List<DeskItem> l) { if (!b.Holds || l.Count == 0) return; double need = M.Fit(l.Count, M.Cols(b), b).Height; if (b.R.Height < need) b.R = Keep(new Rect(b.R.X, b.R.Y, b.R.Width, need)); DeskPlans.Fill(P, b, l, M); }

        // ---------- tools ----------
        public void Add() { Do(() => { List<DeskItem> l = Sel.OrderBy(i => P.To[i].Y).ThenBy(i => P.To[i].X).ToList(); int c = l.Count == 0 ? 4 : Math.Max(2, (int)Math.Ceiling(Math.Sqrt(l.Count * 1.6))); Size z = M.Fit(Math.Max(l.Count, l.Count == 0 ? 8 : 1), c, true); Point o = l.Count == 0 ? Mid(D.Work) : new Point(l.Average(i => P.To[i].X) + M.Icon / 2, l.Average(i => P.To[i].Y) + M.Icon / 2); Box = new DeskBox { R = Keep(new Rect(Math.Round(o.X - z.Width / 2), Math.Round(o.Y - z.Height / 2), z.Width, z.Height)), Title = L.T("de_new"), Style = P.Boxes.Where(b => b.Holds).Select(b => b.Style).FirstOrDefault() ?? "glass" }; P.Boxes.Add(Box); if (l.Count > 0) { Reflow(Box, l); Others(l); } }); }
        /// Icons that happen to lie where a panel was put make room
        void Others(List<DeskItem> mine) { List<DeskItem> l = Inside(Box).Except(mine).ToList(); HashSet<DeskItem> open = new HashSet<DeskItem>(l); foreach (DeskItem i in l) { Point? q = g.Free(P.To.Where(x => !open.Contains(x.Key)).Select(x => x.Value), P.Boxes.Where(b => b.Holds).Select(b => b.R)); if (q != null) P.To[i] = q.Value; open.Remove(i); } }
        public void Remove() { if (Box == null) return; DeskBox b = Box; Do(() => { P.Boxes.Remove(b); if (b.Holds) P.Boxes.RemoveAll(x => (x.Style == "label" || x.Style == "rule") && b.R.Contains(x.R)); Box = null; }); }
        public void Look(Action<DeskBox> a) { if (Box == null) return; List<DeskItem> l = Inside(Box); double head = M.Top(Box), row = M.Row(Box), col = M.Col(Box); Do(() => { a(Box); if (head != M.Top(Box) || row != M.Row(Box) || col != M.Col(Box)) Reflow(Box, l); }); }
        public void Dim(double v) { P.Dim = v; All(); }
        public void Shape(string s)
        {
            List<DeskItem> l = Sel.OrderBy(i => s == "col" ? P.To[i].Y : P.To[i].X + P.To[i].Y * 3).ToList(); int n = l.Count; if (n < 2) return; Point o = new Point(l.Average(i => P.To[i].X), l.Average(i => P.To[i].Y));
            Do(() =>
            {
                if (s == "ring") { double r = Math.Max(M.CY * 1.2, n * M.CY * 1.04 / (2 * Math.PI)); r = Math.Min(r, D.Work.Height / 2 - M.CY * .6); o.X = Math.Max(D.Work.X + r, Math.Min(D.Work.Right - r - M.Icon, o.X)); o.Y = Math.Max(D.Work.Y + r, Math.Min(D.Work.Bottom - r - M.CY, o.Y)); for (int i = 0; i < n; i++) P.To[l[i]] = new Point(Math.Round(o.X + Math.Cos(-Math.PI / 2 + 2 * Math.PI * i / n) * r), Math.Round(o.Y + Math.Sin(-Math.PI / 2 + 2 * Math.PI * i / n) * r)); return; }
                double cx = Snap ? g.CX : M.CX, cy = Snap ? g.CY : M.CY; int c = s == "row" ? Math.Min(n, (int)(D.Work.Width / cx)) : s == "col" ? Math.Max(1, (n + g.R - 1) / g.R) : (int)Math.Ceiling(Math.Sqrt(n * 1.6)), h = (n + c - 1) / c; Point a = new Point(Math.Max(g.X0, Math.Min(D.Work.Right - c * cx, o.X - (c - 1) * cx / 2)), Math.Max(g.Y0, Math.Min(D.Work.Bottom - h * cy, o.Y - (h - 1) * cy / 2))); if (Snap) a = g.At((int)Math.Round((a.X - g.X0) / cx), (int)Math.Round((a.Y - g.Y0) / cy)); for (int i = 0; i < n; i++) P.To[l[i]] = new Point(a.X + i % c * cx, a.Y + i / c * cy); if (Snap) Drop(l);
            });
        }
        public void Sort() { DeskBox b = Box; if (b == null || !b.Holds) return; List<DeskItem> l = Inside(b).OrderBy(i => (int)i.Kind).ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ToList(); Do(() => Reflow(b, l)); }
        public void Pick(IEnumerable<DeskItem> l) { Sel.Clear(); foreach (DeskItem i in l) Sel.Add(i); Fresh(); }

        // ---------- mouse and keys ----------
        DeskItem Hit(Point q) { return P.To.Reverse().Where(x => Cell(x.Value).Contains(q) && Math.Abs(q.X - x.Value.X - M.Icon / 2) < M.Icon * .62).Select(x => x.Key).FirstOrDefault(); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); if (CaptureMouse()) Down(In(e.GetPosition(this)), (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { Point q = In(e.GetPosition(this)); if (mode != "") Move(q); else { int k = Grip(q); Cursor = k == 0 || k == 3 ? Cursors.SizeNWSE : k == 1 || k == 4 ? Cursors.SizeWE : k > 0 ? Cursors.SizeNS : Hit(q) != null ? Cursors.Hand : Under(q) != null ? Cursors.SizeAll : Cursors.Arrow; } }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); Up(); }
        int Grip(Point q) { if (Box == null) return -1; Point[] a = Grips(Box.R); for (int i = 0; i < a.Length; i++) if ((a[i] - q).Length < 11 / Math.Max(.2, K)) return i; return -1; }
        internal void Down(Point q, bool more)
        {
            start = q; before = P.Copy(); guideX = guideY = null; grip = Grip(q); if (grip >= 0) { mode = "size"; box0 = Box.R; inside = Box.Holds ? Inside(Box) : new List<DeskItem>(); return; }
            DeskItem i = Hit(q); if (i != null) { if (more) { if (!Sel.Remove(i)) Sel.Add(i); Fresh(); return; } if (!Sel.Contains(i)) { Sel.Clear(); Sel.Add(i); } lead = i; Box = null; mode = "icons"; Fresh(); return; }
            DeskBox b = Under(q); if (b != null) { Sel.Clear(); Box = b; box0 = b.R; inside = Inside(b); mode = "box"; Fresh(); return; } Box = null; sel0 = more ? new HashSet<DeskItem>(Sel) : new HashSet<DeskItem>(); Sel.Clear(); Sel.UnionWith(sel0); mode = "rubber"; rubber = new Rect(q, q); Fresh();
        }
        internal void Move(Point q)
        {
            Vector v = q - start; if (mode != "rubber" && v.Length < 3 && !P.To.Any(x => before.To[x.Key] != x.Value) && Box == null) return; guideX = guideY = null;
            if (mode == "icons") { if (!Snap) { Point a = before.To[lead] + v; foreach (KeyValuePair<DeskItem, Point> o in before.To.Where(x => !Sel.Contains(x.Key))) { if (guideX == null && Math.Abs(o.Value.X - a.X) < 6) { v.X += o.Value.X - a.X; guideX = o.Value.X + M.Icon / 2; } if (guideY == null && Math.Abs(o.Value.Y - a.Y) < 6) { v.Y += o.Value.Y - a.Y; guideY = o.Value.Y + M.Icon / 2; } } } foreach (DeskItem i in Sel) P.To[i] = before.To[i] + v; if (P.Boxes.Any(b => b.Style == "tiles" || b.Style == "hive" || b.Style == "metro")) Boxes_(); Icons_(); Over(); }
            else if (mode == "box")
            {
                Rect r = box0; r.Offset(v); r = Keep(r); Point c = Mid(r), w = Mid(D.Work); if (Math.Abs(c.X - w.X) < 9) { r.X += w.X - c.X; guideX = w.X; } if (Math.Abs(c.Y - w.Y) < 9) { r.Y += w.Y - c.Y; guideY = w.Y; }
                foreach (DeskBox o in P.Boxes.Where(x => x != Box && x.Holds && !box0.Contains(x.R))) { if (guideY == null && Math.Abs(o.R.Y - r.Y) < 8) { r.Y = o.R.Y; guideY = r.Y; } if (guideX == null && Math.Abs(o.R.X - r.X) < 8) { r.X = o.R.X; guideX = r.X; } } r.X = Math.Round(r.X); r.Y = Math.Round(r.Y); v = new Vector(r.X - box0.X, r.Y - box0.Y); int at = P.Boxes.IndexOf(Box); Box.R = r; foreach (DeskItem i in inside) P.To[i] = before.To[i] + v;
                for (int i = 0; i < P.Boxes.Count; i++) if (i != at && !P.Boxes[i].Holds && Box.Holds && box0.Contains(before.Boxes[i].R)) { Rect x = before.Boxes[i].R; x.Offset(v); P.Boxes[i].R = x; } Boxes_(); Icons_(); Over(); // headings and lines on a panel go with it
            }
            else if (mode == "size")
            {
                Rect r = box0; double minW = M.Fit(1, 1, Box).Width, minH = Box.Holds ? M.Top(Box) + M.CY * .6 : 20; if (Box.Style == "orbit") { double s = Math.Max(120, box0.Width + 2 * (grip == 3 || grip > 3 ? -Math.Min(v.X, v.Y) : Math.Max(v.X, v.Y))); r = new Rect(Mid(box0).X - s / 2, Mid(box0).Y - s / 2, s, s); }
                else { double l = r.X, t = r.Y, R = r.Right, b = r.Bottom; if (grip == 0 || grip == 1) R = Math.Max(l + minW, R + v.X); if (grip == 0 || grip == 2) b = Math.Max(t + minH, b + v.Y); if (grip == 3 || grip == 4) l = Math.Min(R - minW, l + v.X); if (grip == 3 || grip == 5) t = Math.Min(b - minH, t + v.Y); r = new Rect(new Point(Math.Max(l, D.Work.X), Math.Max(t, D.Work.Y)), new Point(Math.Min(R, D.Work.Right), Math.Min(b, D.Work.Bottom))); if (Snap && Box.Holds) { double c = M.Fit(1, (int)Math.Max(1, Math.Round((r.Width - 2 * M.Pad) / M.Col(Box) - (Box.Style == "hive" ? .5 : 0))), Box).Width; if (grip == 3 || grip == 4) r.X = r.Right - c; r.Width = c; if (r.Right > D.Work.Right) r.Width -= M.Col(Box); } }
                Box.R = new Rect(Math.Round(r.X), Math.Round(r.Y), Math.Round(Math.Max(minW, r.Width)), Math.Round(r.Height)); Reflow(Box, inside); Boxes_(); Icons_(); Over();
            }
            else if (mode == "rubber") { rubber = new Rect(start, q); Sel.Clear(); Sel.UnionWith(sel0); foreach (DeskItem i in P.To.Keys) if (rubber.IntersectsWith(Icon(i))) Sel.Add(i); Icons_(); Over(); }
        }
        internal void Up()
        {
            string was = mode; mode = ""; guideX = guideY = null; if (was == "" || before == null) { Over(); return; } bool moved = P.To.Any(x => before.To[x.Key] != x.Value) || P.Boxes.Where((b, i) => i >= before.Boxes.Count || before.Boxes[i].R != b.R).Any();
            if (was == "icons" && moved) { DeskItem o = null; if (Snap && Sel.Count == 1) { Point q = Near(P.To[lead], lead); o = P.To.Where(x => x.Key != lead && Math.Abs(x.Value.X - q.X) < 6 && Math.Abs(x.Value.Y - q.Y) < 6).Select(x => x.Key).FirstOrDefault(); if (o != null) { P.To[lead] = P.To[o]; P.To[o] = before.To[lead]; } } if (o == null) Drop(Sel.ToList()); } // onto another icon: they change places
            if (moved) { undo.Push(before); redo.Clear(); } before = null; lead = null; Fresh();
        }
        protected override void OnLostMouseCapture(MouseEventArgs e) { if (mode != "") Up(); }
        internal bool Press(Key k, bool ctrl)
        {
            if (ctrl && k == Key.Z) Undo(); else if (ctrl && k == Key.Y) Redo(); else if (ctrl && k == Key.A) Pick(P.To.Keys.ToList()); else if (k == Key.Delete && Box != null) Remove(); else if (k == Key.Escape && (Sel.Count > 0 || Box != null)) { Sel.Clear(); Box = null; Fresh(); }
            else if (k == Key.Left || k == Key.Right || k == Key.Up || k == Key.Down) { int x = k == Key.Left ? -1 : k == Key.Right ? 1 : 0, y = k == Key.Up ? -1 : k == Key.Down ? 1 : 0; if (Sel.Count > 0) Do(() => { foreach (DeskItem i in Sel) P.To[i] = Clamp(P.To[i] + new Vector(x * (Snap ? g.CX : 1), y * (Snap ? g.CY : 1))); }); else if (Box != null) { List<DeskItem> l = Inside(Box); Rect a = Box.R, b = a; b.Offset(x * 4, y * 4); b = Keep(b); Do(() => { foreach (DeskBox q in P.Boxes.Where(q => q != Box && !q.Holds && a.Contains(q.R))) { Rect z = q.R; z.Offset(b.X - a.X, b.Y - a.Y); q.R = z; } Box.R = b; foreach (DeskItem i in l) P.To[i] += new Vector(b.X - a.X, b.Y - a.Y); }); } else return false; }
            else return false; return true;
        }
        protected override void OnKeyDown(KeyEventArgs e) { if (Press(e.Key, (Keyboard.Modifiers & ModifierKeys.Control) != 0)) e.Handled = true; }
    }

    /// The editor window over the whole screen
    internal static class DeskEditor
    {
        static readonly string[] Kinds = { "word", "outline", "wood", "hive", "tiles", "shelf", "neon", "line", "term", "retro", "paper", "dark", "glass" };
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint f);
        public enum End { Cancel, Save, Apply }
        internal static Window Make(Window owner, DeskState d, DeskPlan p, out DeskEdit edit, Action<End> done)
        {
            Func<string, object> res = k => owner.FindResource(k); DeskEdit e = edit = new DeskEdit(d, p); Grid all = new Grid(); all.Children.Add(e); Window w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Owner = owner, WindowStartupLocation = WindowStartupLocation.Manual, Left = owner.Left, Top = owner.Top, Width = 800, Height = 600, Resources = owner.Resources, FontFamily = owner.FontFamily, FontSize = owner.FontSize, Foreground = owner.Foreground, Background = Brushes.Black, UseLayoutRounding = true, Title = "Khub", ShowActivated = !MainWindow.TestMode, Content = all };
            if (MainWindow.TestMode) { w.Left = -9000; w.Top = 100; w.Width = d.Screen.Width; w.Height = d.Screen.Height; } else w.SourceInitialized += delegate { IntPtr h = new WindowInteropHelper(w).Handle; SetWindowPos(h, IntPtr.Zero, (int)(d.Screen.X + d.Origin.X), (int)(d.Screen.Y + d.Origin.Y), (int)d.Screen.Width, (int)d.Screen.Height, 0x14); SetWindowPos(h, IntPtr.Zero, (int)(d.Screen.X + d.Origin.X), (int)(d.Screen.Y + d.Origin.Y), (int)d.Screen.Width, (int)d.Screen.Height, 0x14); }; // twice: the first move can change the scale of the window
            Func<string, string, string, Action, Button> tool = (n, glyph, tip, act) => { Button b = new Button { Name = n, Content = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16 }, ToolTip = L.T(tip), Width = 38, Height = 36, Padding = new Thickness(0), Margin = new Thickness(2, 0, 2, 0), Focusable = false }; System.Windows.Automation.AutomationProperties.SetName(b, L.T(tip)); b.Click += delegate { act(); }; return b; };
            Func<Border> gap = () => new Border { Width = 1, Height = 22, Background = (Brush)res("Line"), Margin = new Thickness(8, 0, 8, 0) }; Func<UIElement, Border> bar = x => new Border { Child = x, Padding = new Thickness(8), CornerRadius = new CornerRadius(12), Background = (Brush)res("Panel"), BorderBrush = (Brush)res("Line"), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = .5 } };
            StackPanel top = new StackPanel { Orientation = Orientation.Horizontal }; TextBlock grip = new TextBlock { Text = "\uE76F", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 16, Foreground = (Brush)res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0), Cursor = Cursors.SizeAll, ToolTip = L.T("de_bar"), Background = Brushes.Transparent }; top.Children.Add(grip);
            TextBox name = new TextBox { Name = "DeName", Text = p.Mine ? p.Title : string.Format(L.T("de_mine"), DeskSaved.Next()), Width = 150, MaxLength = 40, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center }; top.Children.Add(name); top.Children.Add(gap());
            Button undo = tool("DeUndo", "\uE7A7", "de_undo", e.Undo), redo = tool("DeRedo", "\uE7A6", "de_redo", e.Redo); top.Children.Add(undo); top.Children.Add(redo); top.Children.Add(gap()); Button add = new Button { Name = "DeAdd", Content = L.T("de_add"), Height = 36, Padding = new Thickness(14, 0, 14, 0), ToolTip = L.T("de_add_t"), Focusable = false, Margin = new Thickness(2, 0, 2, 0) }; add.Click += delegate { e.Add(); }; top.Children.Add(add); top.Children.Add(gap());
            Button[] shapes = { tool("DeRow", "\uE76F", "de_row", () => e.Shape("row")), tool("DeCol", "\uE784", "de_col", () => e.Shape("col")), tool("DeBlock", "\uE80A", "de_block", () => e.Shape("block")), tool("DeRing", "\uEA3A", "de_ring", () => e.Shape("ring")) }; foreach (Button b in shapes) top.Children.Add(b); top.Children.Add(gap());
            CheckBox snap = new CheckBox { Name = "DeSnap", Content = L.T("de_snap"), ToolTip = L.T("de_snap_t"), IsChecked = true, Style = (Style)res("Switch"), Focusable = false, Margin = new Thickness(4, 0, 4, 0) }; snap.Click += delegate { e.Snap = snap.IsChecked == true; }; top.Children.Add(snap); top.Children.Add(gap());
            Button no = new Button { Name = "DeNo", Content = L.T("dlg_no"), Height = 36, Focusable = false, Margin = new Thickness(2, 0, 2, 0) }, save = new Button { Name = "DeSave", Content = L.T("de_save"), Height = 36, Focusable = false, Margin = new Thickness(4, 0, 4, 0) }, use = new Button { Name = "DeUse", Content = L.T("de_use"), Height = 36, Focusable = false, Style = (Style)res("Primary"), Margin = new Thickness(2, 0, 2, 0) }; foreach (Button b in new[] { no, save, use }) top.Children.Add(b);
            Border tb = bar(top); tb.VerticalAlignment = VerticalAlignment.Top; tb.Margin = new Thickness(0, 18, 0, 0); TranslateTransform shift = new TranslateTransform(); tb.RenderTransform = shift; Point from = new Point(); grip.MouseLeftButtonDown += (s, a) => { from = a.GetPosition(all) - new Vector(shift.X, shift.Y); grip.CaptureMouse(); a.Handled = true; }; grip.MouseMove += (s, a) => { if (!grip.IsMouseCaptured) return; Point q = a.GetPosition(all); shift.X = q.X - from.X; shift.Y = Math.Max(-10, Math.Min(all.ActualHeight - tb.ActualHeight - 30, q.Y - from.Y)); }; grip.MouseLeftButtonUp += delegate { grip.ReleaseMouseCapture(); };

            // what a selected panel looks like
            StackPanel look = new StackPanel { Orientation = Orientation.Horizontal }; TextBox title = new TextBox { Name = "DeTitle", Width = 160, MaxLength = 40, VerticalAlignment = VerticalAlignment.Center, ToolTip = L.T("de_title") }; look.Children.Add(title); look.Children.Add(gap()); ComboBox kind = new ComboBox { Name = "DeKind", Width = 150, VerticalAlignment = VerticalAlignment.Center, ItemsSource = Kinds.Select(x => L.T("de_s_" + x)).ToList() }; look.Children.Add(kind); look.Children.Add(gap());
            Dictionary<double, Border> dots = new Dictionary<double, Border>(); foreach (double h in new double[] { -1, -2, -3, 0, 28, 48, 140, 185, 215, 270, 320 }) { double z = h; Border b = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Margin = new Thickness(2, 0, 2, 0), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, ToolTip = h == -1 ? L.T("de_auto") : null, Background = Brushes.Transparent, Child = new Border { Margin = new Thickness(2), CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(DeskPaint.Of(h, d.Accent)) } }; b.MouseLeftButtonDown += (s, a) => { e.Look(x => x.Hue = z); a.Handled = true; }; dots[h] = b; look.Children.Add(b); } look.Children.Add(gap()); Button sort = tool("DeSort", "\uE8CB", "de_sort", e.Sort), del = tool("DeDel", "\uE74D", "de_del", e.Remove); look.Children.Add(sort); look.Children.Add(del);
            Border lb = bar(look); lb.Name = "DeLook"; lb.VerticalAlignment = VerticalAlignment.Top; lb.Margin = new Thickness(0, 8, 0, 0); StackPanel both = new StackPanel { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center, RenderTransform = shift }; tb.RenderTransform = null; both.Children.Add(tb); both.Children.Add(lb); all.Children.Add(both);
            StackPanel dimRow = new StackPanel { Orientation = Orientation.Horizontal }; TextBlock hint = new TextBlock { Text = L.T("de_hint"), Foreground = (Brush)res("Muted"), VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 }; dimRow.Children.Add(hint); dimRow.Children.Add(gap()); dimRow.Children.Add(new TextBlock { Text = L.T("de_dim"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }); Slider dim = new Slider { Name = "DeDim", Width = 120, Minimum = 0, Maximum = 70, Value = p.Dim * 100, VerticalAlignment = VerticalAlignment.Center, Focusable = false }; dim.ValueChanged += delegate { e.Dim(dim.Value / 100); }; dimRow.Children.Add(dim); Border hb = bar(dimRow); hb.VerticalAlignment = VerticalAlignment.Bottom; hb.Padding = new Thickness(14, 9, 14, 9); hb.Margin = new Thickness(0, 0, 0, Math.Max(12, (d.Screen.Bottom - d.Work.Bottom) + 12)); all.Children.Add(hb);

            bool quiet = false; Action fresh = delegate { quiet = true; undo.IsEnabled = e.CanUndo; redo.IsEnabled = e.CanRedo; foreach (Button b in shapes) b.IsEnabled = e.Sel.Count > 1; DeskBox x = e.Box; lb.Visibility = x == null || x.Style == "rule" ? Visibility.Collapsed : Visibility.Visible; if (x != null) { if (title.Text != x.Title) title.Text = x.Title; kind.Visibility = x.Holds ? Visibility.Visible : Visibility.Collapsed; kind.SelectedIndex = Array.IndexOf(Kinds, x.Style); foreach (KeyValuePair<double, Border> o in dots) o.Value.BorderBrush = o.Key == x.Hue ? (Brush)res("Text") : Brushes.Transparent; sort.IsEnabled = x.Holds; } if (Math.Abs(dim.Value - e.P.Dim * 100) > .5) dim.Value = e.P.Dim * 100; quiet = false; };
            kind.SelectionChanged += delegate { if (!quiet && e.Box != null && kind.SelectedIndex >= 0 && e.Box.Style != Kinds[kind.SelectedIndex]) { e.Look(x => x.Style = Kinds[kind.SelectedIndex]); e.Focus(); } }; e.Changed = fresh; title.TextChanged += delegate { if (!quiet && e.Box != null && title.Text != e.Box.Title) e.Look(x => x.Title = title.Text); }; title.KeyDown += (s, a) => { if (a.Key == Key.Enter || a.Key == Key.Escape) { e.Focus(); a.Handled = true; } }; name.KeyDown += (s, a) => { if (a.Key == Key.Enter || a.Key == Key.Escape) { e.Focus(); a.Handled = true; } };
            Action<End> end = x => { e.P.Title = name.Text.Trim() == "" ? L.T("n_desk") : name.Text.Trim(); done(x); }; no.Click += delegate { end(End.Cancel); }; save.Click += delegate { end(End.Save); }; use.Click += delegate { end(End.Apply); }; w.KeyDown += (s, a) => { if (a.Key == Key.Escape && !a.Handled) { a.Handled = true; end(End.Cancel); } }; w.Loaded += delegate { e.Focus(); fresh(); }; return w;
        }
        /// The finished design, or null when it was given up
        public static DeskPlan Show(Window owner, DeskState d, DeskPlan p, Func<bool> sure, out End how)
        {
            End r = End.Cancel; DeskEdit e = null; Window w = null; w = Make(owner, d, p, out e, x => { if (x == End.Cancel && e.Dirty && !sure()) return; r = x; w.Close(); }); Render.Fast(); try { w.ShowDialog(); } finally { if (!MainWindow.OverlayOn) Render.Normal(); } how = r; return r == End.Cancel ? null : e.P;
        }
    }

    /// Designs the user made, by the names of the icons
    internal static class DeskSaved
    {
        static string Dir { get { return Path.Combine(Settings.Dir, "desktop", "mine"); } } static readonly CultureInfo C = CultureInfo.InvariantCulture;
        static List<string> Files() { return Directory.Exists(Dir) ? Directory.GetFiles(Dir, "*.desk").OrderByDescending(x => x, StringComparer.Ordinal).ToList() : new List<string>(); } public static int Next() { return Files().Count + 1; }
        internal static string[] Write(DeskState d, DeskPlan p) { Func<double, string> n = v => Math.Round(v, 1).ToString(C); return new[] { "khub-desk\t1\t" + n(d.Screen.Width) + "\t" + n(d.Screen.Height) + "\t" + p.Dim.ToString(C) + "\t" + p.Title.Replace('\t', ' ') }.Concat(p.Boxes.Select(b => "box\t" + n(b.R.X - d.Screen.X) + "\t" + n(b.R.Y - d.Screen.Y) + "\t" + n(b.R.Width) + "\t" + n(b.R.Height) + "\t" + b.Style + "\t" + b.Hue.ToString(C) + "\t" + b.Title.Replace('\t', ' '))).Concat(p.To.Where(x => x.Key.Name != "").Select(x => "icon\t" + n(x.Value.X - d.Screen.X) + "\t" + n(x.Value.Y - d.Screen.Y) + "\t" + x.Key.Name)).ToArray(); }
        /// Null when damaged. Icons that came later take free places; on another screen size everything is scaled.
        internal static DeskPlan Read(string[] l, DeskState d)
        {
            if (l.Length == 0) return null; string[] h = l[0].Split('\t'); Func<string, double> n = s => { double v; return double.TryParse(s, NumberStyles.Float, C, out v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : 0; }; if (h.Length < 6 || h[0] != "khub-desk" || n(h[2]) < 100 || n(h[3]) < 100) return null; double kx = d.Screen.Width / n(h[2]), ky = d.Screen.Height / n(h[3]); DeskPlan p = new DeskPlan { Id = "mine", Title = h[5], Why = L.T("dk_mine_s"), Mine = true, Free = true, Dim = Math.Max(0, Math.Min(.7, n(h[4]))) };
            Dictionary<string, DeskItem> by = d.Items.Where(i => i.Here && i.Name != "").GroupBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase); string[] known = { "glass", "dark", "neon", "line", "shelf", "tiles", "orbit", "label", "rule", "word", "wood", "hive", "metro", "band", "wave", "retro", "retro0", "term", "paper", "outline" };
            foreach (string[] f in l.Skip(1).Select(x => x.Split('\t'))) { DeskItem i; if (f[0] == "box" && f.Length == 8 && known.Contains(f[5]) && n(f[3]) > 0 && n(f[4]) > 0 && p.Boxes.Count < 100) p.Boxes.Add(new DeskBox { R = new Rect(d.Screen.X + n(f[1]) * kx, d.Screen.Y + n(f[2]) * ky, n(f[3]) * kx, n(f[4]) * ky), Style = f[5], Hue = n(f[6]), Title = f[7] }); else if (f[0] == "icon" && f.Length == 4 && by.TryGetValue(f[3], out i)) p.To[i] = new Point(Math.Max(d.Work.X, Math.Min(d.Work.Right - d.IconSize, d.Screen.X + n(f[1]) * kx)), Math.Max(d.Work.Y, Math.Min(d.Work.Bottom - d.IconSize, d.Screen.Y + n(f[2]) * ky))); }
            DeskGrid g2 = new DeskGrid(d); foreach (DeskItem i in d.Items.Where(x => x.Here && !p.To.ContainsKey(x))) p.To[i] = g2.Free(p.To.Values, p.Boxes.Where(b => b.Holds).Select(b => b.R)) ?? g2.Free(p.To.Values) ?? i.Pos; return p;
        }
        public static List<DeskPlan> All(DeskState d) { List<DeskPlan> r = new List<DeskPlan>(); foreach (string f in Files()) try { DeskPlan p = Read(File.ReadAllLines(f), d); if (p != null) { p.File = f; r.Add(p); } } catch (IOException) { } catch (UnauthorizedAccessException) { } return r; }
        public static void Save(DeskState d, DeskPlan p) { Directory.CreateDirectory(Dir); if (p.File == null || !p.Mine) p.File = Path.Combine(Dir, DateTime.UtcNow.Ticks.ToString("D20") + ".desk"); p.Mine = true; File.WriteAllLines(p.File, Write(d, p)); }
        public static void Delete(DeskPlan p) { if (p.Mine && p.File != null && File.Exists(p.File)) File.Delete(p.File); }
    }
}
