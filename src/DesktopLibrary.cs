using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Khub
{
    /// The library: every way to arrange icons in many looks, sorted by kind
    internal static partial class DeskPlans
    {
        public static readonly string[] Kinds = { "all", "mine", "colour", "game", "fun", "calm", "glass" };
        /// name | layout | kind | colours of the panels one after the other (see DeskPaint.Of) | another style for the panels
        static readonly string[] Looks =
        {
            "hive_rainbow|hive|colour|-1", "band_flag|band|game|214,346,268", "metro|metro|fun|354,208,40,142", "word_white|word|calm|-2", "retro_teal|glass|fun|180|retro", "wave_aurora|wave|colour|192,292,24", "wood_walnut|wood|calm|28", "term_green|neon|game|140,200,48,320|term", "neon_all|neon|game|195,315,42,140",
            "shelf_blue|shelf|game|205", "paper_mix|glass|fun|44,340,200|paper", "outline_pink|word|game|325,190,48|outline", "tiles_rainbow|tiles|colour|-1", "ring_violet|ring|game|268", "band_sunset|band|colour|8,26,336", "hive_honey|hive|colour|42", "dark_cards|glass|calm|215,320,42|dark", "wood_white|wood|calm|-2",
            "neon_pink|neon|game|322", "word_gold|word|colour|44", "wave_lava|wave|colour|14,344,40", "metro_night|metro|calm|-2", "hive_ice|hive|calm|202", "retro_plum|side|fun|300|retro", "band_ocean|band|calm|196,212,228", "line_hud|neon|game|186|line", "wood_black|wood|calm|-3",
            "ring_cyan|ring|game|186", "tiles_night|tiles|calm|-3", "shelf_red|shelf|game|2", "term_amber|glass|fun|38|term", "outline_cyan|word|game|186|outline", "paper_kraft|glass|calm|30|paper", "wave_white|wave|calm|-2", "neon_green|neon|game|132", "band_night|band|calm|-3",
            "hive_rose|hive|colour|338", "word_colours|word|colour|190,330,46", "dock_dark|dock|calm|215|dark", "wood_blue|wood|colour|208", "ring_gold|ring|colour|44", "tiles_blue|tiles|calm|214", "shelf_green|shelf|game|135", "band_forest|band|calm|150,128,168", "metro_pastel|metro|colour|330,270,200,170", "line_red|neon|game|356|line",
            "hive_night|hive|calm|-3", "wave_sea|wave|calm|176,204,226", "neon_gold|neon|colour|44", "outline_white|word|calm|-2|outline", "wood_cherry|wood|colour|4", "side_dark|side|calm|-1|dark", "glass|glass|glass|-1", "shelf_glass|shelf|glass|-1|shelf", "side_glass|side|glass|-1", "dock_glass|dock|glass|-1",
        };
        public static int Count { get { return Looks.Length; } }

        /// Everything that fits this desktop. The two without drawings come last, they are for those who want nothing on their wallpaper.
        public static List<DeskPlan> Library(DeskState d)
        {
            List<DeskPlan> made = Make(d), r = new List<DeskPlan>();
            foreach (string look in Looks)
            {
                string[] f = look.Split('|'); DeskPlan b = made.FirstOrDefault(x => x.Id == f[1]); if (b == null) continue; DeskPlan p = b.Copy(); p.Id = f[0]; p.Cat = f[2]; p.Title = L.T("dl_" + f[0]); double[] hue = f[3].Split(',').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray(); int at = 0;
                foreach (DeskBox x in p.Boxes)
                {
                    if (x.Style == "label" || x.Style == "rule") { if (f[2] != "glass" && x.Style == "label" && hue[0] >= 0) x.Hue = hue[0]; continue; } bool bar = f[1] == "shelf" && x.Style == "glass"; if (bar) { if (f[2] != "glass") { x.Style = "dark"; x.Hue = hue[0]; } continue; }
                    x.Hue = hue[at++ % hue.Length]; if (f.Length > 4) { x.Style = f[4]; if (x.Title == "" && (f[4] == "retro" || f[4] == "term")) x.Style = "dark"; }
                }
                if (f[1] == "side" && f.Length > 4 && f[4] == "retro") p.Boxes[0].Style = "retro0"; if (f.Length > 4) p.Why = L.T("dls_" + f[4]); r.Add(p);
            }
            foreach (DeskPlan b in made.Where(x => x.Id == "calm" || x.Id == "groups")) { b.Cat = "calm"; r.Add(b); } return r;
        }
    }

    internal static partial class DeskPaint
    {
        static FormattedText Face(string s, string font, double size, Brush b, bool bold) { return new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(font), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), Math.Max(1, size), b, 1.0) { MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis }; }
        static void Lift(DrawingContext c, Rect r, double round, double s, double power = .05) { for (int i = 5; i > 0; i--) { Rect sh = r; sh.Inflate(i * 3 * s, i * 3 * s); sh.Offset(0, 5 * s); c.DrawRoundedRectangle(Black(power), null, sh, round + i * 3 * s, round + i * 3 * s); } }

        /// A window as it looked in the nineties
        static void Retro(DrawingContext c, DeskBox b, Rect r, DeskMetric m, double k, double accent)
        {
            double s = m.S * k, u = Math.Max(1, 2 * s); Color col = b.Hue == -2 ? Color.FromRgb(70, 74, 84) : b.Hue == -3 ? Color.FromRgb(24, 26, 32) : Hsv(b.Hue == -1 ? accent : b.Hue, .75, .24), bar = Hsv(b.Hue < 0 ? 236 : b.Hue + 58, .95, .26), bar2 = Hsv(b.Hue < 0 ? 206 : b.Hue + 30, .7, .55); Rect sh = r; sh.Offset(7 * s, 7 * s); c.DrawRectangle(Black(.45), null, sh);
            c.DrawRectangle(B(Color.FromRgb(192, 192, 192)), null, r); Bevel(c, r, u, true); if (b.Title == "") { Rect q = new Rect(r.X + 4 * u, r.Y + 4 * u, Math.Max(1, r.Width - 8 * u), Math.Max(1, r.Height - 8 * u)); c.DrawRectangle(B(col), null, q); Bevel(c, q, u, false); return; }
            double h = 26 * s; Rect t = new Rect(r.X + 3 * u, r.Y + 3 * u, Math.Max(1, r.Width - 6 * u), h), inn = new Rect(r.X + 3 * u, t.Bottom + 2 * u, t.Width, Math.Max(1, r.Bottom - t.Bottom - 5 * u)); c.DrawRectangle(Grad(bar, bar2, 0), null, t); FormattedText f = Face(b.Title, "Tahoma, Segoe UI", 14 * s, White(1), true); f.MaxTextWidth = Math.Max(4, t.Width - 80 * s); c.DrawText(f, new Point(t.X + 7 * s, t.Y + (h - f.Height) / 2));
            Pen ink = new Pen(Brushes.Black, 1.8 * s); for (int i = 0; i < 3; i++) { double w = 19 * s; Rect q = new Rect(t.Right - (i + 1) * (w + 1.5 * s) - (i > 0 ? 3 * s : 0) - 2 * s, t.Y + 4 * s, w, h - 8 * s); c.DrawRectangle(B(Color.FromRgb(192, 192, 192)), null, q); Bevel(c, q, u * .7, true); Point o = new Point(q.X + w / 2, q.Y + q.Height / 2); double e = 4 * s; if (i == 0) { c.DrawLine(ink, new Point(o.X - e, o.Y - e), new Point(o.X + e, o.Y + e)); c.DrawLine(ink, new Point(o.X + e, o.Y - e), new Point(o.X - e, o.Y + e)); } else if (i == 1) c.DrawRectangle(null, ink, new Rect(o.X - e, o.Y - e, 2 * e, 2 * e)); else c.DrawLine(ink, new Point(o.X - e, o.Y + e), new Point(o.X + e * .6, o.Y + e)); }
            c.DrawRectangle(B(col), null, inn); Bevel(c, inn, u, false);
        }
        static void Bevel(DrawingContext c, Rect r, double u, bool up) { Brush hi = B(up ? Colors.White : Color.FromRgb(90, 90, 90)), lo = B(up ? Color.FromRgb(80, 80, 80) : Colors.White); c.DrawRectangle(hi, null, new Rect(r.X, r.Y, r.Width, u)); c.DrawRectangle(hi, null, new Rect(r.X, r.Y, u, r.Height)); c.DrawRectangle(lo, null, new Rect(r.X, r.Bottom - u, r.Width, u)); c.DrawRectangle(lo, null, new Rect(r.Right - u, r.Y, u, r.Height)); }

        /// A command window
        static void Term(DrawingContext c, DeskBox b, Rect r, DeskMetric m, double k, double accent)
        {
            double s = m.S * k, round = 10 * s, h = 32 * s; Color col = b.Hue == -2 || b.Hue == -3 ? Color.FromRgb(225, 230, 238) : Hsv(b.Hue == -1 ? accent : b.Hue, .85, .64); Lift(c, r, round, s); c.DrawRoundedRectangle(B(Color.FromRgb(12, 15, 20)), null, r, round, round); c.PushClip(new RectangleGeometry(r, round, round)); if (b.Title != "") c.DrawRectangle(B(Color.FromRgb(32, 37, 46)), null, new Rect(r.X, r.Y, r.Width, h));
            for (double y = r.Y + (b.Title != "" ? h : 0); y < r.Bottom; y += 4 * s) c.DrawRectangle(White(.016), null, new Rect(r.X, y, r.Width, 1.6 * s)); if (b.Title != "") { int i = 0; foreach (Color x in new[] { Color.FromRgb(255, 95, 87), Color.FromRgb(254, 188, 46), Color.FromRgb(40, 200, 64) }) c.DrawEllipse(B(x), null, new Point(r.X + (18 + i++ * 19) * s, r.Y + h / 2), 6 * s, 6 * s); FormattedText f = Face("~/" + b.Title.ToLower(CultureInfo.CurrentUICulture).Replace(' ', '-') + " $", "Cascadia Mono, Consolas", 14.5 * s, B(col), true); f.MaxTextWidth = Math.Max(4, r.Width - 96 * s); c.DrawText(f, new Point(r.X + 78 * s, r.Y + (h - f.Height) / 2)); c.DrawRectangle(B(col), null, new Rect(r.X + 78 * s + f.Width + 7 * s, r.Y + h / 2 - 7 * s, 8 * s, 14 * s)); }
            c.Pop(); c.DrawRoundedRectangle(null, new Pen(B(A(col, .5)), 1.3 * s), r, round, round);
        }

        /// A sheet of coloured paper, held by a strip of tape
        static void Paper(DrawingContext c, DeskBox b, Rect r, DeskMetric m, double k, double accent)
        {
            double s = m.S * k, h = b.Hue == -1 ? accent : b.Hue; Color one = b.Hue == -2 ? Color.FromRgb(104, 108, 118) : b.Hue == -3 ? Color.FromRgb(38, 41, 49) : Hsv(h, .5, .42), two = b.Hue == -2 ? Color.FromRgb(84, 88, 98) : b.Hue == -3 ? Color.FromRgb(28, 30, 37) : Hsv(h - 6, .52, .34); Point o = new Point(r.X + r.Width / 2, r.Y + r.Height / 2); double turn = ((int)(b.R.X + b.R.Y) % 2 == 0 ? 1 : -1) * Math.Min(1.1, 300 * s / Math.Max(1, r.Width)), fold = 26 * s; c.PushTransform(new RotateTransform(turn, o.X, o.Y)); Lift(c, r, 2 * s, s, .055);
            c.DrawGeometry(Grad(one, two, 75), null, Shape(true, r.TopLeft, r.TopRight, new Point(r.Right, r.Bottom - fold), new Point(r.Right - fold, r.Bottom), r.BottomLeft)); c.DrawGeometry(Grad(A(Colors.White, .32), A(Colors.White, .1), 45), null, Shape(true, new Point(r.Right, r.Bottom - fold), new Point(r.Right - fold, r.Bottom), new Point(r.Right - fold, r.Bottom - fold)));
            Pen line = new Pen(White(.09), Math.Max(.5, s)); for (double y = r.Y + 44 * s; y < r.Bottom - 8 * s; y += 21 * s) c.DrawLine(line, new Point(r.X, y), new Point(r.Right - (y > r.Bottom - fold ? fold : 0), y)); c.PushTransform(new RotateTransform(-turn * 3, o.X, r.Y)); c.DrawRectangle(B(Color.FromArgb(150, 236, 226, 190)), null, new Rect(o.X - 46 * s, r.Y - 11 * s, 92 * s, 24 * s)); c.Pop();
            if (b.Title != "") { FormattedText f = Face(b.Title, "Segoe Print, Segoe UI", 17 * s, White(.96), true); f.MaxTextWidth = Math.Max(4, r.Width - 30 * s); c.DrawText(f, new Point(r.X + 18 * s, r.Y + 21 * s - f.Height / 2 + 2 * s)); } c.Pop();
        }

        /// Hollow letters of light
        static void Outline(DrawingContext c, DeskBox b, Rect r, DeskMetric m, double k, double accent)
        {
            if (b.Title == "") return; double s = m.S * k; Color col = b.Hue == -2 || b.Hue == -3 ? Colors.White : Hsv(b.Hue == -1 ? accent : b.Hue, 1, .66); FormattedText t = Big(b.Title, 100 * s, Brushes.White); double size = Math.Min(100 * s, 100 * s * (r.Width - 2 * m.Pad * k) / Math.Max(1, t.Width)); t = Big(b.Title, size, Brushes.White); Geometry g = t.BuildGeometry(new Point(r.X + m.Pad * k - size * .05, r.Y + 106 * s - t.Baseline)); g.Freeze();
            foreach (double[] x in new[] { new[] { 20, .06 }, new[] { 12, .11 }, new[] { 6.5, .22 } }) c.DrawGeometry(null, new Pen(B(A(col, x[1])), x[0] * s) { LineJoin = PenLineJoin.Round }, g); c.DrawGeometry(B(A(col, .1)), new Pen(B(A(col, 1)), 2.6 * s) { LineJoin = PenLineJoin.Round }, g);
        }
    }
}
