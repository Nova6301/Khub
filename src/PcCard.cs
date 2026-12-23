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

    /// The card as a picture, the same in both themes: a plain data sheet with one colour, that of the tier
    internal static class PcCard
    {
        public const int W = 1080, H = 1440; const double L0 = 84, R0 = W - 84;
        static readonly Color[] Tiers = { Color.FromRgb(196, 132, 88), Color.FromRgb(186, 192, 200), Color.FromRgb(214, 170, 78), Color.FromRgb(142, 186, 184), Color.FromRgb(166, 206, 232) };
        static readonly int[] Starts = { 1, 25, 45, 60, 80 }; // first level of each tier
        static readonly Color Ink = Color.FromRgb(240, 240, 238), Dim = Color.FromRgb(148, 150, 152), Line = Color.FromRgb(52, 54, 57), Idle = Color.FromRgb(72, 75, 79);
        static readonly FontFamily Words = new FontFamily("Segoe UI"), Digits = new FontFamily("Bahnschrift, Segoe UI");
        static FormattedText Text(string s, double size, Color c, FontWeight w, FontFamily f = null) { return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(f ?? Words, FontStyles.Normal, w, FontStretches.Normal), size, new SolidColorBrush(c), 1.0); }
        static FormattedText Fit(string s, double size, Color c, FontWeight w, double max) { FormattedText t = Text(s, size, c, w); t.MaxTextWidth = max; t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis; return t; }
        /// Text standing on a line, so that different sizes share one baseline
        static void On(DrawingContext d, FormattedText t, double x, double baseline) { d.DrawText(t, new Point(x, baseline - t.Baseline)); }
        static void Rule(DrawingContext d, double y) { d.DrawRectangle(new SolidColorBrush(Line), null, new Rect(L0, y, R0 - L0, 2)); }

        public static BitmapSource Draw(CardData c)
        {
            DrawingVisual v = new DrawingVisual(); int tier = c.Tier, level = c.Level; Color a = tier < 0 ? Dim : Tiers[tier];
            using (DrawingContext d = v.RenderOpen())
            {
                d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(20, 21, 23)), new Pen(new SolidColorBrush(Line), 2), new Rect(1, 1, W - 2, H - 2), 24, 24);
                // name of the app and the day
                d.PushTransform(new TranslateTransform(L0, 78)); d.PushTransform(new ScaleTransform(0.875, 0.875)); d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(11, 111, 184)), null, new Rect(0, 0, 64, 64), 12, 12); d.DrawGeometry(Brushes.White, null, Geometry.Parse("M17,14 H27 V50 H17 Z M30,32 L44,14 H56 L42,32 L56,50 H44 Z")); d.Pop(); d.Pop();
                On(d, Text("Khub", 36, Ink, FontWeights.SemiBold), L0 + 76, 119); if (c.When > DateTime.MinValue) { FormattedText day = Text(c.When.ToString("d MMMM yyyy"), 26, Dim, FontWeights.Normal); On(d, day, R0 - day.Width, 118); } Rule(d, 172);
                // the level and its tier on one line
                On(d, Text(L.T("pc_level"), 28, Dim, FontWeights.Normal), L0, 238); FormattedText n = level > 0 ? Text(level.ToString(), 300, Ink, FontWeights.SemiBold, Digits) : Text("?", 300, Idle, FontWeights.SemiBold, Digits); On(d, n, L0 - 14, 500);
                FormattedText name = Text(tier < 0 ? L.T("pc_tier_none") : L.T("pc_tier" + tier), 68, a, FontWeights.SemiBold); On(d, name, R0 - name.Width, 500);
                // a ruler from 1 to 99: one mark for each level, longer where a tier begins
                double step = (R0 - L0 - 4) / 98; for (int i = 1; i <= 99; i++) { bool start = Starts.Contains(i), on = i <= level; double h = i == level ? 62 : start ? 46 : 28; d.DrawRectangle(new SolidColorBrush(on ? a : Idle), null, new Rect(L0 + (i - 1) * step, 618 - h, 4, h)); }
                for (int i = 0; i < 5; i++) On(d, Text(L.T("pc_tier" + i), 22, i == tier ? Ink : Dim, i == tier ? FontWeights.SemiBold : FontWeights.Normal), L0 + (Starts[i] - 1) * step, 656);
                // the parts
                string[][] rows = { new string[] { L.T("cpu"), c.Cpu }, new string[] { L.T("s_gpu"), c.Gpu }, new string[] { L.T("ram"), c.Ram }, new string[] { L.T("s_disk"), c.Disk } }; double y = 728;
                foreach (string[] x in rows) { Rule(d, y); On(d, Text(x[0], 27, Dim, FontWeights.Normal), L0, y + 59); On(d, Fit(x[1] == "" ? "—" : x[1], 32, Ink, FontWeights.SemiBold, R0 - 330), 330, y + 60); y += 96; } Rule(d, y);
                // the scores
                string[][] st = { new string[] { L.T("pc_cpu"), c.CpuScore > 0 ? c.CpuScore.ToString("N0") : "—" }, new string[] { L.T("pc_gpu"), c.GpuScore > 0 ? c.GpuScore.ToString("N0") : "—" }, new string[] { L.T("pc_fps"), c.Fps > 0 ? c.Fps.ToString("0") : "—" } }; double cw = (R0 - L0) / 3;
                for (int i = 0; i < 3; i++) { double x = L0 + i * cw + (i > 0 ? 32 : 0); if (i > 0) d.DrawRectangle(new SolidColorBrush(Line), null, new Rect(L0 + i * cw, y + 42, 2, 112)); On(d, Text(st[i][1], 68, Ink, FontWeights.SemiBold, Digits), x - 3, y + 96); On(d, Text(st[i][0], 25, Dim, FontWeights.Normal), x, y + 148); }
                Rule(d, y + 194); On(d, Text("github.com/Nova6301/Khub", 23, Dim, FontWeights.Normal), L0, 1371);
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
