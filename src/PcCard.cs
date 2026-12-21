using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Khub
{
    /// What goes on the card. Only parts and scores: no names, serial numbers or addresses.
    internal class CardData
    {
        public string Cpu = "", Gpu = "", Ram = "", Disk = "", Os = ""; public int CpuScore, GpuScore; public double Fps; public DateTime When;
        /// 1 to 99 on a log scale of both scores together; a 4090 class PC lands in the nineties, an office PC in the twenties
        public int Level { get { int t = CpuScore + GpuScore; return t <= 0 ? 0 : Math.Max(1, Math.Min(99, (int)Math.Round(15 * Math.Log(t / 500.0, 2)))); } }
        public int Tier { get { int l = Level; return l == 0 ? -1 : l < 25 ? 0 : l < 45 ? 1 : l < 60 ? 2 : l < 80 ? 3 : 4; } }
    }

    /// The card as a picture, the same in both themes
    internal static class PcCard
    {
        public const int W = 1080, H = 1440;
        static readonly Color[][] Tiers = { new Color[] { Color.FromRgb(205, 127, 70), Color.FromRgb(120, 64, 30) }, new Color[] { Color.FromRgb(215, 222, 235), Color.FromRgb(110, 120, 140) }, new Color[] { Color.FromRgb(255, 205, 80), Color.FromRgb(190, 120, 20) },
            new Color[] { Color.FromRgb(90, 230, 210), Color.FromRgb(40, 120, 170) }, new Color[] { Color.FromRgb(180, 150, 255), Color.FromRgb(80, 200, 255) } };
        static readonly Color None = Color.FromRgb(76, 194, 255);
        static FormattedText Text(string s, double size, Color c, FontWeight w) { return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, w, FontStretches.Normal), size, new SolidColorBrush(c), 1.0); }
        static FormattedText Fit(string s, double size, Color c, FontWeight w, double max) { FormattedText t = Text(s, size, c, w); t.MaxTextWidth = max; t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis; return t; }
        static FormattedText Icon(string g, double size, Color c) { return new FormattedText(g, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe Fluent Icons, Segoe MDL2 Assets"), size, new SolidColorBrush(c), 1.0); }
        static void Center(DrawingContext d, FormattedText t, double x, double y) { d.DrawText(t, new Point(x - t.Width / 2, y)); }

        public static BitmapSource Draw(CardData c)
        {
            DrawingVisual v = new DrawingVisual(); int tier = c.Tier; Color a = tier < 0 ? None : Tiers[tier][0], b = tier < 0 ? Color.FromRgb(11, 111, 184) : Tiers[tier][1]; Color text = Color.FromRgb(236, 238, 244), dim = Color.FromRgb(150, 158, 176);
            using (DrawingContext d = v.RenderOpen())
            {
                Rect all = new Rect(0, 0, W, H); d.DrawRoundedRectangle(new LinearGradientBrush(a, b, 45), null, all, 64, 64);
                Rect inner = new Rect(14, 14, W - 28, H - 28); d.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(24, 22, 40), Color.FromRgb(10, 11, 16), 90), null, inner, 52, 52);
                d.PushClip(new RectangleGeometry(inner, 52, 52)); d.DrawEllipse(new RadialGradientBrush(Color.FromArgb(90, a.R, a.G, a.B), Color.FromArgb(0, a.R, a.G, a.B)), null, new Point(W / 2, 470), 560, 460);
                Pen grid = new Pen(new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)), 2); for (int i = -H; i < W; i += 60) d.DrawLine(grid, new Point(i, H), new Point(i + H, 0)); d.Pop();
                // name of the app and the tier
                d.PushTransform(new TranslateTransform(78, 78)); d.PushTransform(new ScaleTransform(1.125, 1.125)); d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(11, 111, 184)), null, new Rect(1, 1, 62, 62), 14, 14); d.DrawGeometry(Brushes.White, null, Geometry.Parse("M17,14 H27 V50 H17 Z M30,32 L44,14 H56 L42,32 L56,50 H44 Z")); d.Pop(); d.Pop();
                d.DrawText(Text("Khub", 40, text, FontWeights.SemiBold), new Point(168, 86)); FormattedText badge = Text((tier < 0 ? L.T("pc_tier_none") : L.T("pc_tier" + tier)).ToUpper(L.Lang == 0 ? new CultureInfo("tr-TR") : CultureInfo.InvariantCulture), 30, Color.FromRgb(16, 16, 24), FontWeights.Bold);
                d.DrawRoundedRectangle(new LinearGradientBrush(a, b, 0), null, new Rect(W - 78 - badge.Width - 48, 84, badge.Width + 48, 60), 30, 30); d.DrawText(badge, new Point(W - 78 - badge.Width - 24, 96));
                // the level in a ring
                Point m = new Point(W / 2, 450); double r = 200, share = c.Level / 99.0; d.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 26), m, r, r);
                if (share > 0) { StreamGeometry g = new StreamGeometry(); double end = -Math.PI / 2 + Math.Min(0.9999, share) * 2 * Math.PI; using (StreamGeometryContext s = g.Open()) { s.BeginFigure(new Point(m.X, m.Y - r), false, false); s.ArcTo(new Point(m.X + r * Math.Cos(end), m.Y + r * Math.Sin(end)), new Size(r, r), 0, share > 0.5, SweepDirection.Clockwise, true, false); } d.DrawGeometry(null, new Pen(new LinearGradientBrush(a, b, 0), 26) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g); }
                FormattedText lv = Text(c.Level > 0 ? c.Level.ToString() : "?", 150, text, FontWeights.Bold); Center(d, lv, m.X, m.Y - lv.Height / 2 - 18); Center(d, Text(L.T("pc_level").ToUpper(L.Lang == 0 ? new CultureInfo("tr-TR") : CultureInfo.InvariantCulture), 28, dim, FontWeights.SemiBold), m.X, m.Y + 62);
                // the parts
                string[][] rows = { new string[] { "\uE950", L.T("cpu"), c.Cpu }, new string[] { "\uE7F4", L.T("s_gpu"), c.Gpu }, new string[] { "\uE9D9", L.T("ram"), c.Ram }, new string[] { "\uEDA2", L.T("s_disk"), c.Disk } }; double y = 735;
                foreach (string[] x in rows) { d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)), null, new Rect(78, y, W - 156, 92), 22, 22); d.DrawText(Icon(x[0], 34, a), new Point(108, y + 28)); d.DrawText(Text(x[1], 22, dim, FontWeights.SemiBold), new Point(170, y + 12)); d.DrawText(Fit(x[2] == "" ? "—" : x[2], 31, text, FontWeights.SemiBold, W - 156 - 120), new Point(170, y + 40)); y += 106; }
                // the scores
                string[][] st = { new string[] { L.T("pc_cpu"), c.CpuScore > 0 ? c.CpuScore.ToString("N0") : "—" }, new string[] { L.T("pc_gpu"), c.GpuScore > 0 ? c.GpuScore.ToString("N0") : "—" }, new string[] { L.T("pc_fps"), c.Fps > 0 ? c.Fps.ToString("0") : "—" } }; double cw = (W - 156 - 40) / 3.0;
                for (int i = 0; i < 3; i++) { double x = 78 + i * (cw + 20); d.DrawRoundedRectangle(new LinearGradientBrush(Color.FromArgb(46, a.R, a.G, a.B), Color.FromArgb(14, b.R, b.G, b.B), 90), new Pen(new SolidColorBrush(Color.FromArgb(70, a.R, a.G, a.B)), 2), new Rect(x, 1170, cw, 150), 24, 24); Center(d, Text(st[i][1], 54, text, FontWeights.Bold), x + cw / 2, 1188); Center(d, Text(st[i][0], 22, dim, FontWeights.SemiBold), x + cw / 2, 1268); }
                Center(d, Text((c.When > DateTime.MinValue ? c.When.ToString("d MMMM yyyy") + " · " : "") + "github.com/Nova6301/Khub", 21, dim, FontWeights.Normal), W / 2, 1356);
            }
            RenderTargetBitmap bmp = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32); bmp.Render(v); bmp.Freeze(); return bmp;
        }
        public static void Save(BitmapSource b, string path) { PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (FileStream f = File.Create(path)) e.Save(f); }
    }

    internal partial class MainWindow
    {
        CardData card; BitmapSource cardImage;
        void InitCard()
        {
            Btn("ZSave").Click += delegate
            {
                if (cardImage == null) return; Microsoft.Win32.SaveFileDialog s = new Microsoft.Win32.SaveFileDialog { FileName = "Khub-" + L.T("pc_file") + ".png", Filter = "PNG|*.png", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
                if (s.ShowDialog(Window) == true) try { PcCard.Save(cardImage, s.FileName); Reveal(s.FileName); } catch (IOException e) { Warn(e.Message); } catch (UnauthorizedAccessException e) { Warn(e.Message); }
            };
            Btn("ZCopy").Click += async delegate { if (cardImage == null) return; try { Clipboard.SetImage(cardImage); } catch (System.Runtime.InteropServices.COMException) { return; } Btn("ZCopy").Content = L.T("copied"); await Task.Delay(1500); Btn("ZCopy").Content = L.T("pc_copy"); };
            Btn("ZBench").Click += delegate { Go(18); };
        }
        async void LoadCard()
        {
            if (Demo) return; List<Tile> t = await Task.Run(() => SysInfo.Summary()); List<BenchResult> b = BenchResult.All(); Func<string, Tile> tile = k => t.FirstOrDefault(x => x.Title == L.T(k));
            BenchResult cpu = b.FirstOrDefault(x => x.Multi > 0), gpu = b.FirstOrDefault(x => x.Fps > 0); Func<Tile, string> main = x => x == null ? "" : x.Main;
            ShowCard(new CardData { Cpu = main(tile("cpu")), Gpu = main(tile("s_gpu")), Ram = main(tile("ram")), Disk = main(tile("s_disk")), CpuScore = cpu == null ? 0 : cpu.CpuScore, GpuScore = gpu == null ? 0 : gpu.GpuScore, Fps = gpu == null ? 0 : gpu.Fps, When = DateTime.Now });
        }
        internal void ShowCard(CardData c)
        {
            card = c; cardImage = PcCard.Draw(c); F<System.Windows.Controls.Image>("ZImg").Source = cardImage; bool scored = c.CpuScore > 0 && c.GpuScore > 0; Show_("ZNoScore", !scored);
            Txt("ZInfo").Text = c.Level == 0 ? L.T("pc_none") : Fmt("pc_info", c.Level, L.T("pc_tier" + c.Tier)) + (scored ? "" : " " + L.T("pc_half"));
        }
    }
}
