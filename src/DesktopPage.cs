using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Khub
{
    /// The desktop in small: the real wallpaper with the real icons, which fly to their new places
    public class DeskView : FrameworkElement
    {
        DeskState d; Dictionary<DeskItem, Point> from = new Dictionary<DeskItem, Point>(), to = new Dictionary<DeskItem, Point>(); readonly Stopwatch w = new Stopwatch(); bool moving; ImageSource back0, back1; readonly Dictionary<string, FormattedText> text = new Dictionary<string, FormattedText>(); double textScale;
        const double Fly = 520, Spread = 260;
        public DeskView() { ClipToBounds = true; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); Unloaded += delegate { Stop(); }; }
        internal void Set(DeskState s) { d = s; Stop(); back0 = back1 = null; from = to = s.Items.Where(i => i.Here).ToDictionary(i => i, i => i.Pos); text.Clear(); InvalidateMeasure(); InvalidateVisual(); }
        internal void Go(DeskPlan plan)
        {
            Dictionary<DeskItem, Point> p = plan.To; back0 = back1; back1 = Back_(d, plan, (int)Math.Max(300, Math.Min(1600, (ActualWidth > 0 ? ActualWidth : 600) * 1.5)));
            from = to.Keys.ToDictionary(i => i, i => At(i)); to = p; Stop(); if (!SystemParameters.ClientAreaAnimation || MainWindow.TestMode || !IsVisible) { from = to; InvalidateVisual(); return; }
            w.Restart(); moving = true; CompositionTarget.Rendering += Tick;
        }
        void Stop() { if (!moving) return; moving = false; CompositionTarget.Rendering -= Tick; }
        void Tick(object s, EventArgs e) { if (w.ElapsedMilliseconds > Fly + Spread) { Stop(); from = to; } InvalidateVisual(); }
        Point At(DeskItem i)
        {
            Point b; if (!to.TryGetValue(i, out b)) return i.Pos; Point a; if (!moving || !from.TryGetValue(i, out a)) return b; double late = d.Screen.Width <= 0 ? 0 : Math.Min(1, Math.Max(0, (b.X - d.Screen.X) / d.Screen.Width)) * Spread, t = Math.Min(1, Math.Max(0, (w.ElapsedMilliseconds - late) / Fly)); t = 1 - Math.Pow(1 - t, 3); return new Point(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
        }
        protected override Size MeasureOverride(Size s) { if (d == null) return new Size(0, 0); double k = Math.Min(double.IsInfinity(s.Width) ? 600 / d.Screen.Width : s.Width / d.Screen.Width, double.IsInfinity(s.Height) ? 1e9 : s.Height / d.Screen.Height); return new Size(d.Screen.Width * k, d.Screen.Height * k); }
        protected override void OnRender(DrawingContext c) { if (d != null && ActualWidth > 0) Draw(c, d, ActualWidth, At, true, this, back0, back1, moving ? Math.Min(1, w.ElapsedMilliseconds / Fly) : 1); }
        /// Wallpaper and drawings as one picture, so that the flight stays light
        static ImageSource Back_(DeskState d, DeskPlan p, int width) { double k = width / d.Screen.Width; DrawingVisual v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality); using (DrawingContext c = v.RenderOpen()) { DeskPaint.Wall(c, d, p.Dim, k); DeskPaint.Boxes(c, d, p.Boxes, k, p.To); } RenderTargetBitmap b = new RenderTargetBitmap(width, (int)(d.Screen.Height * k), 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return b; }

        static readonly Brush Bar = Frozen(Color.FromArgb(200, 24, 26, 34)), Dot = Frozen(Color.FromArgb(150, 255, 255, 255)), Plain = Frozen(Color.FromArgb(200, 150, 160, 180)), Shade = Frozen(Color.FromArgb(170, 0, 0, 0)); static Brush Frozen(Color x) { SolidColorBrush b = new SolidColorBrush(x); b.Freeze(); return b; }
        static void Draw(DrawingContext c, DeskState d, double width, Func<DeskItem, Point> at, bool words, DeskView v, ImageSource b0, ImageSource b1, double mix)
        {
            double k = width / d.Screen.Width, h = d.Screen.Height * k, round = words ? 8 : 5; Rect all = new Rect(0, 0, width, h); c.PushClip(new RectangleGeometry(all, round, round)); c.DrawRectangle(new SolidColorBrush(d.Back), null, all);
            if (b0 != null && mix < 1) c.DrawImage(b0, all); if (b1 != null) { c.PushOpacity(mix); c.DrawImage(b1, all); c.Pop(); }
            Rect free = new Rect((d.Work.X - d.Screen.X) * k, (d.Work.Y - d.Screen.Y) * k, d.Work.Width * k, d.Work.Height * k); if (h - free.Bottom > 1) { c.DrawRectangle(Bar, null, new Rect(0, free.Bottom, width, h - free.Bottom)); double s = (h - free.Bottom) * .42; for (int i = 0; i < 7; i++) c.DrawRoundedRectangle(Dot, null, new Rect(width / 2 + (i - 3.5) * s * 1.7, free.Bottom + (h - free.Bottom - s) / 2, s, s), s * .25, s * .25); }
            double size = d.IconSize * k; foreach (DeskItem i in d.Items.Where(x => x.Here))
            {
                Point p = at(i); Rect r = new Rect((p.X - d.Screen.X) * k, (p.Y - d.Screen.Y) * k, size, size); if (i.Icon != null) { double zw = i.Icon.Width, zh = i.Icon.Height, z = size / Math.Max(1, Math.Max(zw, zh)); c.DrawImage(i.Icon, new Rect(r.X + (size - zw * z) / 2, r.Y + (size - zh * z) / 2, zw * z, zh * z)); } else c.DrawRoundedRectangle(Plain, null, r, size * .2, size * .2);
                if (!words || k < .22) continue; FormattedText t = v.Word(i.Title, k, d); double tx = r.X + size / 2 - t.MaxTextWidth / 2; c.PushOpacity(.75); t.SetForegroundBrush(Shade); c.DrawText(t, new Point(tx + .7, r.Bottom + 2.7 * k + .7)); c.Pop(); t.SetForegroundBrush(Brushes.White); c.DrawText(t, new Point(tx, r.Bottom + 2.7 * k));
            }
            c.Pop();
        }
        FormattedText Word(string s, double k, DeskState d)
        {
            if (Math.Abs(k - textScale) > 1e-6) { text.Clear(); textScale = k; } FormattedText t; if (text.TryGetValue(s, out t)) return t;
            t = new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), Math.Max(4.5, d.CX * .158 * k), Brushes.White, 1.0) { MaxTextWidth = Math.Max(8, d.CX * k * .96), MaxLineCount = 2, TextAlignment = TextAlignment.Center, Trimming = TextTrimming.CharacterEllipsis }; return text[s] = t;
        }
        internal static ImageSource Small(DeskState d, DeskPlan p_, int width)
        {
            Dictionary<DeskItem, Point> to = p_.To; ImageSource back = Back_(d, p_, width);
            int h = (int)(width * d.Screen.Height / d.Screen.Width); DrawingVisual v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality); using (DrawingContext c = v.RenderOpen()) Draw(c, d, width, i => { Point p; return to.TryGetValue(i, out p) ? p : i.Pos; }, false, null, null, back, 1); RenderTargetBitmap b = new RenderTargetBitmap(width, h, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return b;
        }
    }

    public class DeskCard { internal DeskPlan Plan; public string Tag { get { return L.T(Plan.Mine ? "dk_mine" : "dk_tip"); } } public ImageSource Picture { get; set; } public string Title { get; set; } public string TipVis { get; set; } }

    internal partial class MainWindow
    {
        DeskState desk; bool deskBusy, deskFill; int deskScreen = -1; bool deskAll;
        static string DeskPath { get { return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } }
        void InitDesk()
        {
            F<ListBox>("ZList").SelectionChanged += delegate { DeskCard c = F<ListBox>("ZList").SelectedItem as DeskCard; if (c != null) PickDesk(c); };
            Cmb("ZScreen").SelectionChanged += delegate { if (deskFill || Cmb("ZScreen").SelectedIndex < 0) return; deskScreen = Cmb("ZScreen").SelectedIndex; LoadDesk(); };
            F<CheckBox>("ZGather").Click += delegate { deskAll = F<CheckBox>("ZGather").IsChecked == true; LoadDesk(); };
            Btn("ZApply").Click += delegate { ApplyDesk(); }; Btn("ZEdit").Click += delegate { EditDesk(); }; F<DeskView>("ZView").MouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) EditDesk(); }; Btn("ZDel").Click += delegate { DeskCard c = F<ListBox>("ZList").SelectedItem as DeskCard; if (c == null || !c.Plan.Mine || !Ask(Fmt("dk_del_ask", c.Title))) return; try { DeskSaved.Delete(c.Plan); } catch (IOException) { } catch (UnauthorizedAccessException) { } LoadDesk(); }; Btn("ZUndo").Click += delegate { UndoDesk(); }; Btn("ZAgain").Click += delegate { LoadDesk(); }; Btn("ZTidy").Click += delegate { TidyDesk(); };
        }
        async void LoadDesk()
        {
            if (deskBusy) return; DeskBusy(true); Txt("ZCount").Text = L.T("loading"); DeskState d = null; List<DeskPlan> p = null; List<KeyValuePair<string, string>> loose = new List<KeyValuePair<string, string>>();
            try { d = await Duplicates.OnShellThread(() => { DeskState x = DeskShell.Read(true, deskScreen); if (deskAll) foreach (DeskItem i in x.Items) i.Here = true; return x; }); p = await Duplicates.OnShellThread(() => DeskSaved.All(d).Concat(DeskPlans.Make(d)).ToList()); loose = await Task.Run(() => Tidy.Plan(DeskPath)); }
            catch (COMException e) { CrashLog.Write(e, "desktop"); } catch (InvalidCastException e) { CrashLog.Write(e, "desktop"); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            DeskBusy(false); ShowDesk(d, p, loose.Count);
        }
        void DeskBusy(bool on) { deskBusy = on; Btn("ZAgain").IsEnabled = Btn("ZTidy").IsEnabled = Cmb("ZScreen").IsEnabled = F<CheckBox>("ZGather").IsEnabled = F<ListBox>("ZList").IsEnabled = !on; if (on) Btn("ZApply").IsEnabled = Btn("ZEdit").IsEnabled = Btn("ZUndo").IsEnabled = false; else Btn("ZUndo").IsEnabled = DeskUndo.Any; }
        internal void ShowDesk(DeskState d, List<DeskPlan> plans, int loose)
        {
            desk = d; bool ok = d != null && plans != null && plans.Count > 0; Show_("ZBody", ok); Show_("ZNone", !ok); Show_("ZTidyCard", loose > 0); if (loose > 0) Txt("ZTidyT").Text = Fmt("td_found", loose);
            if (d != null && d.PerScreen.Count > 1) { deskFill = true; Cmb("ZScreen").ItemsSource = d.PerScreen.Select((n, i) => Fmt("dk_scr", i + 1, n)).ToList(); Cmb("ZScreen").SelectedIndex = d.At; deskFill = false; } Show_("ZScreen", d != null && d.PerScreen.Count > 1);
            int away = d == null || d.PerScreen.Count < 2 ? 0 : d.PerScreen.Sum() - d.PerScreen[d.At]; Show_("ZGatherBox", away > 0); if (away > 0) F<CheckBox>("ZGather").Content = Fmt("dk_gather", away);
            if (!ok) { Txt("ZCount").Text = L.T("dk_sub"); Txt("ZNone").Text = L.T(d == null ? "dk_none" : d.Items.Any(i => i.Here) ? "dk_full" : "dk_empty"); return; }
            Func<DeskKind, string, string> part = (k, t) => { int n = d.Items.Count(i => i.Here && i.Kind == k); return n == 0 ? "" : n + " " + L.T(t); }; Txt("ZCount").Text = Fmt("dk_count", d.Items.Count(i => i.Here), string.Join(", ", new[] { part(DeskKind.Program, "dk_k1"), part(DeskKind.Game, "dk_k2"), part(DeskKind.Folder, "dk_k3"), part(DeskKind.File, "dk_k4") }.Where(x => x != "")));
            Dictionary<DeskItem, Point> now = d.Items.Where(i => i.Here).ToDictionary(i => i, i => i.Pos); F<DeskView>("ZView").Set(d); List<DeskCard> cards = plans.Select((p, i) => new DeskCard { Plan = p, Title = p.Title, TipVis = p.Mine || p == plans.FirstOrDefault(x => !x.Mine) ? "Visible" : "Collapsed", Picture = DeskView.Small(d, p, 400) }).ToList();
            DeskPlan as_ = new DeskPlan { Id = "now", Title = L.T("dk_now"), Why = L.T("dk_now_s"), To = now }; cards.Add(new DeskCard { Plan = as_, Title = L.T("dk_now"), TipVis = "Collapsed", Picture = DeskView.Small(d, as_, 400) }); ListBox l = F<ListBox>("ZList"); l.ItemsSource = cards; l.SelectedIndex = 0; l.ScrollIntoView(cards[0]);
        }
        void PickDesk(DeskCard c) { F<DeskView>("ZView").Go(c.Plan); Show_("ZDel", c.Plan.Mine); Btn("ZEdit").IsEnabled = !deskBusy; Txt("ZName").Text = c.Title; Txt("ZWhy").Text = c.Plan.Why + (desk.Guess && c.Plan.Id != "now" ? " " + L.T("dk_guess") : ""); Btn("ZApply").IsEnabled = !deskBusy && c.Plan.Id != "now"; }
        /// Everything the layout does not mention, such as icons on other screens, is told to stay where it is
        internal static void Fill(Dictionary<string, Point> to, DeskState now) { foreach (DeskItem i in now.Items) if (i.Name != "" && !to.ContainsKey(i.Name)) to[i.Name] = i.Pos; }
        void EditDesk()
        {
            DeskCard c = F<ListBox>("ZList").SelectedItem as DeskCard; if (c == null || desk == null || deskBusy) return; DeskEditor.End how; DeskPlan p = DeskEditor.Show(Window, desk, c.Plan, () => Ask(L.T("de_leave")), out how); if (p == null) return;
            p.Id = "mine"; try { DeskSaved.Save(desk, p); } catch (IOException e) { Warn(e.Message); return; } catch (UnauthorizedAccessException e) { Warn(e.Message); return; } p.Why = L.T("dk_mine_s"); if (how == DeskEditor.End.Apply) ApplyDesk(p); else LoadDesk();
        }
        void ApplyDesk() { DeskCard c = F<ListBox>("ZList").SelectedItem as DeskCard; if (c != null && c.Plan.Id != "now") ApplyDesk(c.Plan); }
        async void ApplyDesk(DeskPlan plan)
        {
            if (desk == null || deskBusy) return; bool draws = plan.Boxes.Count > 0 || plan.Dim > 0; if (draws && desk.Live && !(AutoStart.On && Opt("tray", false))) { if (!Ask(L.T("dk_live_ask"))) return; try { if (!AutoStart.On) AutoStart.Set(true); F<CheckBox>("PAuto").IsChecked = true; } catch (Exception e) { CrashLog.Write(e, "autostart"); } Settings.Set("tray", 1); F<CheckBox>("PTray").IsChecked = true; Settings.Save(); TrayState(); } if (draws && !desk.Live && (desk.Slides || Settings.Int("desk_wall", 0) == 0)) { if (!Ask((desk.Slides ? L.T("dk_slides") + "\n\n" : "") + L.T("dk_wall_ask"))) return; Settings.Set("desk_wall", 1); } if (desk.Auto && !Ask(L.T("dk_auto"))) return;
            Dictionary<string, Point> to = plan.To.Where(x => x.Key.Name != "").GroupBy(x => x.Key.Name).ToDictionary(g => g.Key, g => g.First().Value); DeskGrid grid = new DeskGrid(desk); bool snap = plan.To.Values.All(q => Math.Abs(Math.IEEERemainder(q.X - grid.X0, grid.CX)) < 2 && Math.Abs(Math.IEEERemainder(q.Y - grid.Y0, grid.CY)) < 2), ok = false; DeskBusy(true);
            try { ok = await Duplicates.OnShellThread(() => { DeskState now = DeskShell.Read(false, desk.At); DeskUndo.Keep(now); Fill(to, now); desk.WallFile = now.WallFile; desk.Monitor = now.Monitor; desk.Live = now.Live; DeskWall.Apply(desk, plan); DeskShell.Place(to, false, snap); return true; }); }
            catch (COMException e) { CrashLog.Write(e, "desktop"); } catch (IOException e) { CrashLog.Write(e, "desktop"); } catch (UnauthorizedAccessException e) { CrashLog.Write(e, "desktop"); } finally { DeskBusy(false); }
            if (!ok) { Warn(L.T("dk_fail")); return; } if (draws && desk.Live) { string mon = desk.Monitor; for (int i = 0; i < 30 && !DeskLayer.Up(mon); i++) await Task.Delay(100); if (!DeskLayer.Up(mon)) Warn(L.T("dk_live_fail")); } if (plan.Mine) LoadDesk(); else { Txt("ZWhy").Text = L.T("dk_done"); Btn("ZApply").IsEnabled = false; }
        }
        async void UndoDesk()
        {
            if (deskBusy) return; int left = 0; bool ok = false; DeskBusy(true); try { left = await Duplicates.OnShellThread(() => DeskUndo.Back()); ok = true; } catch (COMException e) { CrashLog.Write(e, "desktop"); } catch (IOException e) { CrashLog.Write(e, "desktop"); } catch (UnauthorizedAccessException e) { CrashLog.Write(e, "desktop"); } finally { DeskBusy(false); }
            if (!ok) Warn(L.T("hy_fail")); else if (left > 0) Warn(Fmt("td_left", left)); LoadDesk();
        }
        async void TidyDesk()
        {
            if (deskBusy) return; List<KeyValuePair<string, string>> p = Tidy.Plan(DeskPath); if (p.Count == 0) { LoadDesk(); return; }
            string list = string.Join("\n", p.GroupBy(x => Path.GetFileName(Path.GetDirectoryName(x.Value))).Select(g => g.Key + "  ←  " + string.Join(", ", g.Take(3).Select(x => Path.GetFileName(x.Key))) + (g.Count() > 3 ? " +" + (g.Count() - 3) : ""))); if (!Ask(Fmt("td_ask", p.Count) + "\n\n" + list)) return;
            DeskBusy(true); List<string> done = new List<string>(); try { done = await Duplicates.OnShellThread(() => { List<string> x = Tidy.Move(p); if (x.Count > 0) DeskUndo.KeepFiles(x); return x; }); } catch (IOException e) { CrashLog.Write(e, "desktop"); } finally { DeskBusy(false); }
            int n = done.Count(x => !x.StartsWith("+")); await Task.Delay(TestMode ? 0 : 700); LoadDesk(); Warn(Fmt("td_done", n) + (n < p.Count ? "\n\n" + Fmt("td_skip", p.Count - n) : ""));
        }
    }
}
