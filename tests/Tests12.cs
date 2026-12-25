using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Khub
{
    static partial class Tests
    {
        internal static DeskState SampleDesk(int programs, int games, int folders, int files, int w = 1920, int h = 1080)
        {
            DeskState d = new DeskState { Screen = new Rect(0, 0, w, h), Work = new Rect(0, 0, w, h - 48), Snap = true, Back = Color.FromRgb(20, 28, 48) }; Random r = new Random(11); int n = 0; bool en = L.Lang == 1;
            string[] pn = en ? new[] { "Browser", "Music", "Chat", "Editor", "Mail", "Photos", "Notes", "Khub", "Paint", "Terminal", "Video", "Calendar" } : new[] { "Tarayıcı", "Müzik", "Sohbet", "Editör", "Posta", "Fotoğraflar", "Notlar", "Khub", "Çizim", "Terminal", "Video", "Takvim" }, gn = { "Sky Racer", "Castle", "Neon Run", "Deep Sea", "Farm Day", "Star Pilot", "Ice Quest", "Kart Cup", "Dune" }; List<Point> free = new List<Point>(); for (int c = 0; c < 24; c++) for (int q = 0; q < 9; q++) free.Add(new Point(14 + c * 76, 2 + q * 102));
            Action<DeskKind, string, double> add = (k, t, hue) => { int at = r.Next(free.Count); d.Items.Add(new DeskItem { Kind = k, Title = t, Name = "x:\\" + n++ + t, Pos = free[at], Hue = hue, Light = r.NextDouble(), Icon = Tile_(k, hue, n) }); free.RemoveAt(at); };
            add(DeskKind.System, en ? "Recycle Bin" : "Geri Dönüşüm", -1); for (int i = 0; i < programs; i++) add(DeskKind.Program, pn[i % pn.Length], i * 47 % 360); for (int i = 0; i < games; i++) add(DeskKind.Game, gn[i % gn.Length], (i * 71 + 20) % 360); for (int i = 0; i < folders; i++) add(DeskKind.Folder, (en ? "Project " : "Proje ") + (i + 1), 48); for (int i = 0; i < files; i++) add(DeskKind.File, "IMG_" + (2040 + i), i * 90 % 360); d.Wall = Scene(960, 960 * h / w); return d;
        }
        static ImageSource Tile_(DeskKind k, double hue, int seed)
        {
            Func<double, double, Color> col = (x, l) => { if (hue < 0) return Color.FromRgb((byte)(l * 255), (byte)(l * 255), (byte)(l * 255)); double c = (1 - Math.Abs(2 * l - 1)) * .75, y = c * (1 - Math.Abs(x / 60 % 2 - 1)), m = l - c / 2; double[] v = x < 60 ? new[] { c, y, 0 } : x < 120 ? new[] { y, c, 0 } : x < 180 ? new[] { 0, c, y } : x < 240 ? new[] { 0, y, c } : x < 300 ? new[] { y, 0, c } : new[] { c, 0, y }; return Color.FromRgb((byte)((v[0] + m) * 255), (byte)((v[1] + m) * 255), (byte)((v[2] + m) * 255)); };
            DrawingVisual d = new DrawingVisual(); using (DrawingContext c = d.RenderOpen()) { Brush b = new LinearGradientBrush(col(hue, .66), col(hue, .42), 90); if (k == DeskKind.Folder) { c.DrawRoundedRectangle(new SolidColorBrush(col(hue, .5)), null, new Rect(6, 16, 40, 20), 5, 5); c.DrawRoundedRectangle(b, null, new Rect(6, 24, 84, 60), 7, 7); } else { c.DrawRoundedRectangle(b, null, new Rect(4, 4, 88, 88), 20, 20); Brush o = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)); if (seed % 4 == 0) c.DrawEllipse(null, new Pen(o, 9), new Point(48, 48), 20, 20); else if (seed % 4 == 1) c.DrawGeometry(o, null, Geometry.Parse("M36,28 L70,48 L36,68Z")); else if (seed % 4 == 2) { c.DrawRoundedRectangle(o, null, new Rect(26, 30, 44, 9), 4, 4); c.DrawRoundedRectangle(o, null, new Rect(26, 46, 44, 9), 4, 4); c.DrawRoundedRectangle(o, null, new Rect(26, 62, 28, 9), 4, 4); } else c.DrawGeometry(o, null, Geometry.Parse("M48,24 L56,42 L74,44 L60,56 L65,74 L48,64 L31,74 L36,56 L22,44 L40,42Z")); } }
            RenderTargetBitmap t = new RenderTargetBitmap(96, 96, 96, 96, PixelFormats.Pbgra32); t.Render(d); t.Freeze(); return t;
        }
        /// Evening sky, calm on the left; a sun, stars and ridges on the right
        static BitmapSource Scene(int w, int h)
        {
            DrawingVisual v = new DrawingVisual(); Random r = new Random(5); using (DrawingContext c = v.RenderOpen())
            {
                c.DrawRectangle(new LinearGradientBrush(Color.FromRgb(22, 26, 66), Color.FromRgb(226, 118, 96), 90), null, new Rect(0, 0, w, h)); c.DrawEllipse(new SolidColorBrush(Color.FromRgb(255, 214, 150)), null, new Point(w * .72, h * .52), h * .17, h * .17); for (int i = 0; i < 90; i++) c.DrawEllipse(Brushes.White, null, new Point(w * (.5 + .5 * r.NextDouble()), h * .4 * r.NextDouble()), 1.1, 1.1);
                for (int l = 0; l < 4; l++) { StreamGeometry g = new StreamGeometry(); using (StreamGeometryContext k = g.Open()) { k.BeginFigure(new Point(w * .34, h), true, true); for (int i = 1; i <= 26; i++) k.LineTo(new Point(w * (.34 + .66 * i / 26), h * (1 - (.38 - l * .09) * Math.Min(1, i / 9.0) - .16 * Math.Min(1, i / 9.0) * r.NextDouble())), true, false); k.LineTo(new Point(w, h), true, false); } c.DrawGeometry(new SolidColorBrush(Color.FromRgb((byte)(120 - l * 26), (byte)(62 - l * 12), (byte)(104 - l * 18))), null, g); }
            }
            RenderTargetBitmap t = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); t.Render(v); t.Freeze(); return t;
        }
        static void DeskTests(string tmp)
        {
            foreach (int[] q in new[] { new[] { 11, 7, 3, 4, 1920, 1080 }, new[] { 40, 20, 12, 30, 1920, 1080 }, new[] { 1, 0, 0, 0, 1366, 768 }, new[] { 6, 0, 1, 2, 3440, 1440 }, new[] { 60, 40, 20, 60, 1920, 1080 } })
            {
                DeskState d = SampleDesk(q[0], q[1], q[2], q[3], q[4], q[5]); List<DeskPlan> p = DeskPlans.Make(d); DeskGrid g = new DeskGrid(d); string bad = "";
                foreach (DeskPlan x in p) { List<Point> v = x.To.Values.ToList(); if (v.Count != d.Items.Count) bad += x.Id + " count; "; if (v.Any(o => o.X < d.Work.X - 1 || o.Y < d.Work.Y - 1 || o.X + d.IconSize > d.Work.Right + 1 || o.Y + d.IconSize > d.Work.Bottom + 1)) bad += x.Id + " outside; "; for (int i = 0; i < v.Count; i++) for (int j = i + 1; j < v.Count; j++) if (Math.Abs(v[i].X - v[j].X) < d.IconSize && Math.Abs(v[i].Y - v[j].Y) < d.IconSize + 14) { bad += x.Id + " overlap; "; i = v.Count; break; } }
                Ok(bad == "" && p.Count >= 3 && p.Select(x => x.Title).Distinct().Count() == p.Count, "desktop: " + d.Items.Count + " icons on " + q[4] + "x" + q[5] + ", " + p.Count + " layouts, nothing on top of each other: " + string.Join(" ", p.Select(x => x.Id)) + " " + bad);
            }
            DeskState s = SampleDesk(11, 7, 3, 4); List<DeskPlan> l = DeskPlans.Make(s); DeskPlan calm = l.First(x => x.Id == "calm"), gr = l.First(x => x.Id == "groups"); Ok(l[0] == calm && calm.To.Values.Average(x => x.X) < 960, "desktop: the calm side of the wallpaper is found and suggested first"); Ok(gr.To.Where(x => x.Key.Kind == DeskKind.Program).Max(x => x.Value.X) < gr.To.Where(x => x.Key.Kind == DeskKind.Game).Min(x => x.Value.X), "desktop: programs left, games right");
            s.Wall = null; Ok(DeskPlans.Make(s).All(x => x.Id != "calm"), "desktop: no wallpaper, no claim about it"); s.Items[2].Here = false; Ok(DeskPlans.Make(s).All(x => !x.To.ContainsKey(s.Items[2])), "desktop: icons on the other screen are left alone"); s.Items.Clear(); Ok(DeskPlans.Make(s).Count == 0 && DeskPlans.Make(SampleDesk(150, 30, 20, 15, 1366, 768)).Count == 0 , "desktop: an empty or overfull desktop gets no layout");
            // second screen to the right and upright, icons on both
            DeskState two = SampleDesk(11, 7, 3, 4); Rect up = new Rect(1920, 200, 1080, 1920); two.Screen = up; two.Work = new Rect(1920, 200, 1080, 1872); two.PerScreen = new List<int> { 20, 6 }; two.At = 1; for (int i = 0; i < two.Items.Count; i++) { two.Items[i].Here = i >= 20; if (i >= 20) two.Items[i].Pos = new Point(1934 + (i - 20) * 76, 202); }
            Func<bool> inside = () => DeskPlans.Make(two).All(x => x.To.Values.All(q => q.X >= 1919 && q.X + 48 <= 3001 && q.Y >= 199 && q.Y + 48 <= 2073)); List<DeskPlan> tp = DeskPlans.Make(two); Ok(tp.Count >= 3 && tp.All(x => x.To.Count == 6) && inside(), "desktop: an upright second screen gets its own layouts, " + tp.Count); foreach (DeskItem i in two.Items) i.Here = true; tp = DeskPlans.Make(two); Ok(tp.Count >= 3 && tp.All(x => x.To.Count == 26) && inside(), "desktop: icons of all screens can be gathered on one");
            Dictionary<string, Point> tell = new Dictionary<string, Point> { { two.Items[25].Name, new Point(1, 2) } }; foreach (DeskItem i in two.Items) i.Here = false; MainWindow.Fill(tell, two); Ok(tell.Count == 26 && tell[two.Items[25].Name] == new Point(1, 2) && tell[two.Items[3].Name] == two.Items[3].Pos, "desktop: applying keeps the layout on any screen and leaves the rest in place");
            Ok(DeskShell.GamePath(@"D:\SteamLibrary\steamapps\common\X\x.exe") && DeskShell.GamePath(@"C:\Riot Games\V\v.exe") && !DeskShell.GamePath(@"C:\Program Files (x86)\Steam\steam.exe") && !DeskShell.GamePath(@"C:\Program Files\App\app.exe") && DeskShell.KindOf("::{645FF040}") == DeskKind.System, "desktop: games are told from programs");
            bool a, sn; Dictionary<string, Point> back = DeskUndo.Parse(new[] { "1\t0", "C:\\a b.lnk\t12.5\t-300", "junk", "x\ty\tz" }, out a, out sn); Ok(a && !sn && back.Count == 1 && back["C:\\a b.lnk"] == new Point(12.5, -300), "desktop: the saved picture of the desktop is read back, damaged lines are skipped");

            // loose files, in a temporary folder
            string desk = Path.Combine(tmp, "Masaüstü İ"); Directory.CreateDirectory(desk); Directory.CreateDirectory(Path.Combine(desk, "Proje")); Directory.CreateDirectory(Path.Combine(desk, L.T("td_doc"))); foreach (string f in new[] { "foto.JPG", "写真.png", "film.mp4", "ödev.docx", "a.pdf", "oyun.lnk", "kur.exe", "bilinmeyen.xyz", "gizli.png" }) File.WriteAllText(Path.Combine(desk, f), f); File.SetAttributes(Path.Combine(desk, "gizli.png"), FileAttributes.Hidden); File.WriteAllText(Path.Combine(desk, L.T("td_doc"), "a.pdf"), "older");
            List<KeyValuePair<string, string>> plan = Tidy.Plan(desk); List<string> done = Tidy.Move(plan); Func<string, string, bool> at = (k, f) => File.Exists(Path.Combine(desk, L.T(k), f)); Ok(plan.Count == 5 && at("td_pic", "foto.JPG") && at("td_pic", "写真.png") && at("td_vid", "film.mp4") && at("td_doc", "ödev.docx"), "loose files: go to folders by kind"); Ok(File.ReadAllText(Path.Combine(desk, L.T("td_doc"), "a.pdf")) == "older" && File.Exists(Path.Combine(desk, "a.pdf")) && new[] { "oyun.lnk", "kur.exe", "bilinmeyen.xyz", "gizli.png" }.All(f => File.Exists(Path.Combine(desk, f))), "loose files: nothing is overwritten; programs, unknown and hidden files stay");
            int left = Tidy.Undo(done.ToArray()); Ok(left == 0 && new[] { "foto.JPG", "写真.png", "film.mp4", "ödev.docx" }.All(f => File.ReadAllText(Path.Combine(desk, f)) == f) && !Directory.Exists(Path.Combine(desk, L.T("td_pic"))) && at("td_doc", "a.pdf") && Directory.Exists(Path.Combine(desk, "Proje")), "loose files: undo puts all back and removes only the folders it made");
        }
        /// Reads the real desktop and puts every icon where it already is
        static void DeskReal()
        {
            DeskState d = Sta(() => DeskShell.Read(true)); DeskGrid g = new DeskGrid(d); Note(d.Items.Count + " icons, " + d.Items.Count(i => i.Here) + " on screen " + (d.At + 1) + " of " + d.PerScreen.Count + ", " + d.Items.Count(i => i.Icon != null) + " pictures, wallpaper " + (d.Wall != null) + ", icon " + d.IconSize + ", spacing " + d.CX + "x" + d.CY + ", grid " + g.C + "x" + g.R + " from " + g.X0 + "," + g.Y0 + " step " + g.CX + "x" + g.CY + ", auto " + d.Auto + ", snap " + d.Snap + ", screen " + d.Screen + ", work " + d.Work); Note("kinds: " + string.Join(", ", d.Items.GroupBy(i => i.Kind).Select(x => x.Key + " " + x.Count())) + "; layouts: " + string.Join(" ", DeskPlans.Make(d).Select(p => p.Id)));
            if (d.Auto) { Note("auto arrange is on, not touched"); return; } int off = Sta(() => DeskShell.Place(d.Items.GroupBy(i => i.Name).ToDictionary(x => x.Key, x => x.First().Pos), false, d.Snap)); DeskState e = Sta(() => DeskShell.Read(false)); Ok(e.Items.Count == d.Items.Count && e.Items.All(i => d.Items.Any(j => j.Name == i.Name && (j.Pos - i.Pos).Length < 2)) && e.Snap == d.Snap, "desktop: every icon put where it was, none moved (" + off + ")");
        }
        /// The wheel on every page that scrolls, and how many pictures a second it reaches
        static void GlideTests()
        {
            MainWindow.TestMode = true; Settings.Set("theme", Theme.Default); MainWindow mw = Open("3"); mw.Go(3); PumpUntil(() => ((Button)mw.Window.FindName("SCopy")).IsEnabled, 40000); ScrollViewer v = (ScrollViewer)mw.Window.FindName("SScroll"); DependencyObject src = (DependencyObject)mw.Window.FindName("STiles");
            Ok(!Glide.Turn(src, 120) || v.VerticalOffset == 0, "scrolling: nothing happens above the top"); Glide.Stop(); Ok(Glide.Turn(src, -120), "scrolling: the wheel is taken"); double last = v.VerticalOffset, jump = 0; int moves = 0; for (int i = 0; i < 40; i++) { Glide.Step(1 / 60.0); mw.Window.UpdateLayout(); double d = v.VerticalOffset - last; last = v.VerticalOffset; if (d > 0) moves++; if (d < 0) jump = 999; jump = Math.Max(jump, d); }
            double want = Math.Min(SystemParameters.WheelScrollLines * 36.0, v.ViewportHeight * .9); Ok(moves > 8 && jump < want * .35 && Math.Abs(last - want) < 2, "scrolling: one notch glides " + last.ToString("0") + " points in " + moves + " small steps, the largest " + jump.ToString("0"));
            Glide.Turn(src, -120); Glide.Step(.03); double mid = v.VerticalOffset; Glide.Turn(src, 120); Glide.Step(.03); mw.Window.UpdateLayout(); Ok(v.VerticalOffset <= mid + 1, "scrolling: turning back answers at once"); Glide.Stop();
            foreach (bool card in new[] { false, true })
            {
                if (card) Render.Fast(); else Render.Normal(); Pump(500); v.ScrollToVerticalOffset(0); Pump(200); Glide.Frames = 0; System.Diagnostics.Process p = System.Diagnostics.Process.GetCurrentProcess(); p.Refresh(); TimeSpan cpu = p.TotalProcessorTime; long mem = p.PrivateMemorySize64; System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew(); int n = 0; while (w.ElapsedMilliseconds < 3000) { if (n * 120 < w.ElapsedMilliseconds) { Glide.Turn(src, n / 8 % 2 == 0 ? -120 : 120); n++; } Pump(5); }
                p.Refresh(); Note((card ? "graphics card: " : "without it: ") + (Glide.Frames / w.Elapsed.TotalSeconds).ToString("0") + " pictures a second, " + ((p.TotalProcessorTime - cpu).TotalSeconds / w.Elapsed.TotalSeconds * 100).ToString("0") + "% of one core, " + (p.PrivateMemorySize64 >> 20) + " MB"); Glide.Stop();
            }
            Render.Normal(); ListView list = (ListView)mw.Window.FindName("LFiles"); mw.Go(1); list.ItemsSource = Enumerable.Range(0, 3000).Select(i => new FileItem("C:\\x\\" + i + ".txt", i, DateTime.UtcNow, false)).ToList(); Pump(400); ScrollViewer lv = Find<ScrollViewer>(list).First(); Glide.Turn(Find<ListViewItem>(list).First(), -120); double b = 0; int small = 0; for (int i = 0; i < 40; i++) { Glide.Step(1 / 60.0); mw.Window.UpdateLayout(); if (lv.VerticalOffset - b > .5) small++; b = lv.VerticalOffset; } Ok(small > 8 && Math.Abs(b - want) < 3 && Find<ListViewItem>(list).Count() < 100, "scrolling: long lists glide as well and only draw what is seen (" + b.ToString("0") + ", " + Find<ListViewItem>(list).Count() + " of 3000 rows)");
            Glide.Stop(); ListBox z = (ListBox)mw.Window.FindName("Nav"); Ok(Find<ScrollViewer>(z).All(q => q.ScrollableHeight < 1 || VirtualizingPanel.GetScrollUnit(z) == ScrollUnit.Pixel), "scrolling: the menu too"); mw.Window.Close();
        }
        static void DeskPage(string to, bool real)
        {
            MainWindow.TestMode = true; Settings.Set("theme", Environment.GetEnvironmentVariable("KHUB_THEME") ?? Theme.Default); MainWindow mw = Open("29"); PumpUntil(() => ((FrameworkElement)mw.Window.FindName("ZBody")).IsVisible || ((FrameworkElement)mw.Window.FindName("ZNone")).IsVisible, 20000); if (real) { mw.Go(29); Pump(1500); Shot(mw.Window, to + "-real.png"); mw.Window.Close(); return; }
            DeskState d = SampleDesk(11, 7, 3, 4); List<DeskPlan> p = DeskPlans.Make(d); mw.Go(29); PumpUntil(() => ((Button)mw.Window.FindName("ZAgain")).IsEnabled, 20000); mw.ShowDesk(d, p, 14); ListBox l = (ListBox)mw.Window.FindName("ZList"); Pump(500); Shot(mw.Window, to + ".png");
            for (int i = 1; i < l.Items.Count; i++) { l.SelectedIndex = i; Pump(250); Shot(mw.Window, to + "-" + ((DeskCard)l.Items[i]).Plan.Id + ".png"); } l.SelectedIndex = 0; mw.Window.Width = 980; mw.Window.Height = 620; Pump(500); Shot(mw.Window, to + "-small.png"); mw.Window.Close();
        }
    }
}
