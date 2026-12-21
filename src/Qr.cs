using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace Khub
{
    /// Makes QR codes for short texts (up to 106 bytes), error correction level M, ISO 18004
    internal static class Qr
    {
        // Per version: data bytes, correction bytes per block, blocks (all blocks of these versions have the same size)
        static readonly int[][] Sizes = { null, new int[] { 16, 10, 1 }, new int[] { 28, 16, 1 }, new int[] { 44, 26, 1 }, new int[] { 64, 18, 2 }, new int[] { 86, 24, 2 }, new int[] { 108, 16, 4 } };
        static readonly byte[] Exp = new byte[512], Log = new byte[256];
        static Qr() { int x = 1; for (int i = 0; i < 255; i++) { Exp[i] = Exp[i + 255] = (byte)x; Log[x] = (byte)i; x <<= 1; if (x > 255) x ^= 0x11D; } }
        static byte Mul(int a, int b) { return a == 0 || b == 0 ? (byte)0 : Exp[Log[a] + Log[b]]; }
        /// Reed-Solomon remainder
        internal static byte[] Correction(byte[] data, int n)
        {
            byte[] g = { 1 }; for (int i = 0; i < n; i++) { byte[] h = new byte[g.Length + 1]; for (int k = 0; k < g.Length; k++) { h[k] ^= g[k]; h[k + 1] ^= Mul(g[k], Exp[i]); } g = h; }
            byte[] r = new byte[data.Length + n]; data.CopyTo(r, 0); for (int i = 0; i < data.Length; i++) { byte f = r[i]; if (f != 0) for (int k = 0; k < g.Length; k++) r[i + k] ^= Mul(g[k], f); } return r.Skip(data.Length).ToArray();
        }
        internal static int Format(int mask) { int d = mask, r = d << 10; for (int i = 14; i >= 10; i--) if ((r >> i & 1) != 0) r ^= 0x537 << (i - 10); return (d << 10 | r) ^ 0x5412; } // level M is 00
        static bool Mask(int m, int y, int x) { switch (m) { case 0: return (y + x) % 2 == 0; case 1: return y % 2 == 0; case 2: return x % 3 == 0; case 3: return (y + x) % 3 == 0; case 4: return (y / 2 + x / 3) % 2 == 0; case 5: return y * x % 2 + y * x % 3 == 0; case 6: return (y * x % 2 + y * x % 3) % 2 == 0; default: return ((y + x) % 2 + y * x % 3) % 2 == 0; } }

        /// [row, column], true is dark; without the white margin
        public static bool[,] Make(string text)
        {
            byte[] b = Encoding.UTF8.GetBytes(text); int v = Enumerable.Range(1, 6).FirstOrDefault(i => Sizes[i][0] - 2 >= b.Length); if (v == 0) throw new ArgumentException("QR: text too long"); int[] z = Sizes[v];
            List<bool> bits = new List<bool>(); Action<int, int> put = (value, count) => { for (int i = count - 1; i >= 0; i--) bits.Add((value >> i & 1) != 0); }; put(4, 4); put(b.Length, 8); foreach (byte x in b) put(x, 8); put(0, Math.Min(4, z[0] * 8 - bits.Count)); while (bits.Count % 8 != 0) bits.Add(false); for (int i = 0; bits.Count < z[0] * 8; i++) put(i % 2 == 0 ? 0xEC : 0x11, 8);
            byte[] data = new byte[z[0]]; for (int i = 0; i < bits.Count; i++) if (bits[i]) data[i / 8] |= (byte)(0x80 >> i % 8);
            int per = z[0] / z[2]; List<byte[]> blocks = Enumerable.Range(0, z[2]).Select(i => data.Skip(i * per).Take(per).ToArray()).ToList(), fix = blocks.Select(x => Correction(x, z[1])).ToList(); List<byte> all = new List<byte>(); for (int i = 0; i < per; i++) foreach (byte[] x in blocks) all.Add(x[i]); for (int i = 0; i < z[1]; i++) foreach (byte[] x in fix) all.Add(x[i]);
            int n = 17 + 4 * v; bool[,] m = new bool[n, n], used = new bool[n, n]; Action<int, int, bool> set = (y, x, on) => { m[y, x] = on; used[y, x] = true; };
            foreach (int[] c in new int[][] { new int[] { 3, 3 }, new int[] { 3, n - 4 }, new int[] { n - 4, 3 } }) for (int y = -4; y <= 4; y++) for (int x = -4; x <= 4; x++) { int yy = c[0] + y, xx = c[1] + x, d = Math.Max(Math.Abs(y), Math.Abs(x)); if (yy >= 0 && xx >= 0 && yy < n && xx < n) set(yy, xx, d != 2 && d != 4); }
            for (int i = 8; i < n - 8; i++) { set(6, i, i % 2 == 0); set(i, 6, i % 2 == 0); }
            if (v > 1) for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) set(n - 7 + y, n - 7 + x, Math.Max(Math.Abs(y), Math.Abs(x)) != 1);
            for (int i = 0; i < 9; i++) { used[8, i] = used[i, 8] = true; if (i < 8) used[8, n - 1 - i] = used[n - 1 - i, 8] = true; } m[n - 8, 8] = true;
            int at = 0; bool up = true; for (int right = n - 1; right > 0; right -= 2) { if (right == 6) right--; for (int k = 0; k < n; k++) { int y = up ? n - 1 - k : k; for (int x = right; x > right - 2; x--) if (!used[y, x]) { m[y, x] = at < all.Count * 8 && (all[at / 8] >> (7 - at % 8) & 1) != 0; at++; } } up = !up; }
            bool[,] best = null; int low = int.MaxValue;
            for (int k = 0; k < 8; k++)
            {
                bool[,] t = (bool[,])m.Clone(); for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (!used[y, x] && Mask(k, y, x)) t[y, x] = !t[y, x]; int f = Format(k);
                for (int i = 0; i < 15; i++) { bool on = (f >> i & 1) != 0; if (i < 6) t[i, 8] = on; else if (i < 8) t[i + 1, 8] = on; else if (i == 8) t[8, 7] = on; else t[8, 14 - i] = on; if (i < 8) t[8, n - 1 - i] = on; else t[n - 15 + i, 8] = on; } t[n - 8, 8] = true;
                int p = Penalty(t, n); if (p < low) { low = p; best = t; }
            }
            return best;
        }
        static int Penalty(bool[,] t, int n)
        {
            int p = 0, dark = 0; for (int way = 0; way < 2; way++) for (int a = 0; a < n; a++) { int run = 0; StringBuilder line = new StringBuilder(); for (int b = 0; b < n; b++) { bool on = way == 0 ? t[a, b] : t[b, a]; line.Append(on ? '1' : '0'); run = b > 0 && line[b] == line[b - 1] ? run + 1 : 1; if (run == 5) p += 3; else if (run > 5) p++; } string s = line.ToString(); foreach (string q in new string[] { "10111010000", "00001011101" }) for (int i = s.IndexOf(q, StringComparison.Ordinal); i >= 0; i = s.IndexOf(q, i + 1, StringComparison.Ordinal)) p += 40; }
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { if (t[y, x]) dark++; if (y > 0 && x > 0 && t[y, x] == t[y - 1, x] && t[y, x] == t[y, x - 1] && t[y, x] == t[y - 1, x - 1]) p += 3; } return p + 10 * (int)(Math.Abs(dark * 20 - n * n * 10) / (double)(n * n));
        }
    }

    /// Black on white in both themes, so that every camera reads it
    public class QrView : FrameworkElement
    {
        bool[,] code; internal string Shown = "";
        internal void Set(string text) { if (text == Shown) return; Shown = text; code = text == "" ? null : Qr.Make(text); InvalidateVisual(); }
        protected override void OnRender(DrawingContext d)
        {
            double w = Math.Min(ActualWidth, ActualHeight); d.DrawRoundedRectangle(code == null ? (Brush)FindResource("Raised") : Brushes.White, null, new Rect(0, 0, w, w), 14, 14); if (code == null) return;
            int n = code.GetLength(0); double s = Math.Floor(w / (n + 8)), o = Math.Floor((w - s * n) / 2); StreamGeometry g = new StreamGeometry(); RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
            using (StreamGeometryContext c = g.Open()) for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { if (!code[y, x]) continue; int e = x; while (e + 1 < n && code[y, e + 1]) e++; double l = o + x * s, r = o + (e + 1) * s, t = o + y * s; c.BeginFigure(new Point(l, t), true, true); c.PolyLineTo(new Point[] { new Point(r, t), new Point(r, t + s), new Point(l, t + s) }, false, false); x = e; }
            d.DrawGeometry(Brushes.Black, null, g);
        }
    }
}
