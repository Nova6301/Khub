using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Controls;

namespace Khub
{
    static partial class Tests
    {
        static T Sta<T>(Func<T> f) { return Duplicates.OnShellThread(f).Result; }
        static LinkRec Rec_(string copy) { return Links.List().FirstOrDefault(x => x.Copy == copy); }
        static LinkRec Look(string copy) { return Sta(() => Links.Check()).FirstOrDefault(x => x.Copy == copy); }
        static void LinkTests(string tmp)
        {
            Links.Forget(Links.List()); Settings.Set("link_note", 1); string root = Path.Combine(tmp, "links"), a = Path.Combine(root, "Asıl 写真"), b = Path.Combine(root, "Yedek İğne"), c = Path.Combine(root, "Telefon"); foreach (string d in new[] { a, b, c }) Directory.CreateDirectory(d);
            byte[] one = new byte[90000], two = new byte[70000]; new Random(17).NextBytes(one); new Random(18).NextBytes(two); string v = Path.Combine(a, "video912.mp4"), v2 = Path.Combine(b, "video912.mp4"), v3 = Path.Combine(c, "kopya.mp4"), f = Path.Combine(a, "foto.jpg"), f2 = Path.Combine(b, "foto.jpg");
            foreach (string x in new[] { v, v2, v3 }) File.WriteAllBytes(x, one); foreach (string x in new[] { f, f2 }) File.WriteAllBytes(x, two); File.WriteAllText(f + ".md", "my own notes"); DateTime when = new DateTime(2020, 5, 6, 7, 8, 9); File.SetLastWriteTime(v, when);
            List<DupItem> found = Duplicates.Find(root, 1000, CancellationToken.None, delegate { }).SelectMany(x => x).ToList(); foreach (DupItem x in found) x.On = x.Folder != a; Func<IEnumerable<string>, IntPtr, bool> bin = Duplicates.Bin;
            Func<List<DupItem>, bool, DupResult> remove = (l, link) => { try { Duplicates.Bin = (p, h) => { foreach (string x in p) File.Delete(x); return true; }; return Sta(() => Duplicates.Remove(l, link, IntPtr.Zero, CancellationToken.None, delegate { })); } finally { Duplicates.Bin = bin; } };
            DupResult r = remove(found, true); LinkRec k = Rec_(v2); Ok(r.Links == 3 && Links.List().Count == 3 && k != null && k.Target == v && k.Link == v2 + ".lnk" && k.Hash.Length > 60 && k.Id.Contains(":") && k.Size == 90000, "shortcuts: every one left is recorded");
            string note = v + ".md"; Ok(File.Exists(note) && File.ReadAllText(note).Contains(v2 + ".lnk") && File.ReadAllText(note).Contains(v3 + ".lnk") && File.ReadAllText(f + ".md") == "my own notes", "shortcuts: a note next to the file names them, somebody's own .md stays");
            Ok(Links.Count(new[] { v }) == 2 && Links.Count(new[] { a }) == 3 && Links.Count(new[] { b, v2 }) == 0, "shortcuts: a file or folder that shortcuts open is noticed before deleting"); Ok(Sta(() => Links.Check()).All(x => x.State == LinkState.Fine), "shortcuts: all work");

            // moved and renamed on the same drive
            string moved = Path.Combine(root, "Yeni yer"); Directory.CreateDirectory(moved); string nv = Path.Combine(moved, "tatil filmi.mp4"); File.Move(v, nv); k = Look(v2); Ok(k.State == LinkState.Moved && k.Found == nv, "shortcuts: a file that was moved and renamed is found at once: " + k.Found);
            int n = Sta(() => Links.Repair(Links.List(), new string[0], CancellationToken.None, delegate { })); k = Look(v2); Ok(n == 2 && k.State == LinkState.Fine && k.Target == nv && Sta(() => Shortcut.Target(v2 + ".lnk")) == nv && Sta(() => Shortcut.Target(v3 + ".lnk")) == nv && Directory.GetFiles(b, "*khub-new*").Length == 0, "shortcuts: repair points them to the new place");
            Ok(!File.Exists(note) && File.ReadAllText(nv + ".md").Contains(v3 + ".lnk"), "shortcuts: the note moves along");

            // gone from its place, an identical file elsewhere (as after a move to another drive)
            string far = Path.Combine(root, "Başka disk"); Directory.CreateDirectory(far); string fv = Path.Combine(far, "x.mp4"); File.Copy(nv, fv); File.WriteAllBytes(Path.Combine(far, "aynı boy.mp4"), one.Reverse().ToArray()); File.Delete(nv); Ok(Look(v2).State == LinkState.Lost, "shortcuts: a deleted file shows as not found");
            n = Sta(() => Links.Repair(Links.List(), new[] { root }, CancellationToken.None, delegate { })); Ok(n == 2 && Look(v3).Target == fv, "shortcuts: a file on another drive is found by its content, not by size alone");
            CancellationTokenSource stop = new CancellationTokenSource(); stop.Cancel(); Ok(Sta(() => Links.Repair(Links.List(), new[] { root }, stop.Token, delegate { })) == 0, "shortcuts: a stopped search changes nothing");
            string rb = Path.Combine(root, "$Recycle.Bin"); Directory.CreateDirectory(rb); File.Move(f, Path.Combine(rb, "foto.jpg")); Ok(Look(f2).State == LinkState.Bin, "shortcuts: a file in the recycle bin is not taken as moved"); File.Move(Path.Combine(rb, "foto.jpg"), f); Ok(Look(f2).State == LinkState.Fine, "shortcuts: restoring it from the bin is enough");

            // real files again
            File.SetLastWriteTime(fv, when); LinkRec b3 = Look(v3); string why = Sta(() => Links.Restore(b3)); if (why == null) Links.Forget(new List<LinkRec> { b3 }); Ok(why == null && File.ReadAllBytes(v3).SequenceEqual(one) && File.GetLastWriteTime(v3) == when && !File.Exists(v3 + ".lnk") && Rec_(v3) == null && !File.ReadAllText(fv + ".md").Contains(v3), "shortcuts: turned back into the real file, date kept");
            File.WriteAllText(v2, "new file"); k = Look(v2); why = Sta(() => Links.Restore(k)); Ok(why != null && File.ReadAllText(v2) == "new file" && File.Exists(v2 + ".lnk"), "shortcuts: a file with the same name is never overwritten: " + why); File.Delete(v2);
            string sys = Path.Combine(root, "tuzak"); Process p1 = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + sys + "\" \"" + Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }); p1.WaitForExit();
            LinkRec bad = new LinkRec { Link = Path.Combine(sys, "khub-test.mp4.lnk"), Copy = Path.Combine(sys, "khub-test.mp4"), Target = fv, Size = 90000 }; Ok(Directory.Exists(sys) && Sta(() => Links.Restore(bad)) == L.T("lk_blocked") && !File.Exists(bad.Copy), "shortcuts: a detour into a Windows or program folder is refused"); Directory.Delete(sys);

            // the file the shortcuts open is itself removed as a copy later
            found = Duplicates.Find(root, 1000, CancellationToken.None, delegate { }).SelectMany(x => x).ToList(); foreach (DupItem x in found) x.On = x.Path == fv; r = remove(found, false); Ok(r.Gone.Count == 1 && !File.Exists(fv) && Look(v2).Target == v3 && Look(v2).State == LinkState.Fine, "shortcuts: they follow to the copy that stays");
            // notes that were changed by hand, and switching them off
            string vn = v3 + ".md"; Ok(File.Exists(vn) && !File.Exists(fv + ".md"), "shortcuts: the note follows too"); File.AppendAllText(vn, "mine"); Settings.Set("link_note", 0); Links.NotesChanged(); Ok(File.Exists(vn), "shortcuts: a note changed by hand is not deleted"); File.Delete(vn); Settings.Set("link_note", 1); Links.NotesChanged(); Ok(File.Exists(vn), "shortcuts: switching notes on writes them"); Settings.Set("link_note", 0); Links.NotesChanged(); Ok(!File.Exists(vn), "shortcuts: switching them off takes them away");
            // a shortcut deleted or changed by hand
            File.Delete(f2 + ".lnk"); Ok(Look(f2) == null && Links.List().Count == 1, "shortcuts: one that was deleted leaves the list");
            // shortcuts of 6.6.0, which kept no record
            Links.Forget(Links.List()); File.WriteAllText(Path.Combine(b, "bozuk.mp4.lnk"), "x"); Sta(() => Shortcut.Leave(Path.Combine(b, "Oyun"), Path.Combine(Environment.SystemDirectory, "notepad.exe"))); List<LinkRec> old = Sta(() => Links.Search(new[] { root }, CancellationToken.None, delegate { })); Ok(old.Count == 1 && old[0].Copy == v2 && old[0].Target == v3, "shortcuts: older ones are found, other shortcuts are left out (" + old.Count + ")"); Links.Add(old); Ok(Look(v2).State == LinkState.Fine, "shortcuts: and can be used like the rest");
            Ok(LinkRec.Parse("rubbish") == null && LinkRec.Parse("a.exe\tb\tc\t1\t\t\t1") == null && LinkRec.Parse(Rec_(v2).Line()).Target == v3, "shortcuts: a damaged record is skipped"); string file = File.ReadAllText(Path.Combine(Settings.Dir, "links.txt")); Ok(file.Split('\n').Length == 2, "shortcuts: the record is saved");
            Links.Forget(Links.List());

            // speed with many
            string many = Path.Combine(tmp, "manylinks"); Directory.CreateDirectory(many); List<LinkRec> l5 = new List<LinkRec>(); File.WriteAllBytes(Path.Combine(many, "t.jpg"), two); Sta(() => { for (int i = 0; i < 1000; i++) { string cp = Path.Combine(many, i + ".jpg"); l5.Add(new LinkRec { Copy = cp, Link = Shortcut.Leave(cp, Path.Combine(many, "t.jpg")), Target = Path.Combine(many, "t.jpg"), Size = 70000 }); } return 0; }); Stopwatch w = Stopwatch.StartNew(); Links.Add(l5); long t1 = w.ElapsedMilliseconds; w.Restart(); int fine = Sta(() => Links.Check()).Count(x => x.State == LinkState.Fine); Ok(fine == 1000 && w.ElapsedMilliseconds < 6000, "shortcuts: 1,000 recorded in " + t1 + " ms, looked at in " + w.ElapsedMilliseconds + " ms"); Links.Forget(Links.List());

            // release notes
            List<NoteVersion> tr = NoteVersion.All(0), en = NoteVersion.All(1); Ok(en.Count > 20 && en[0].Version == Update.Current.ToString(3) && tr.Select(x => x.Version).SequenceEqual(en.Select(x => x.Version)), "release notes: both languages have every version, this one first (" + en.Count + ")");
            string odd = string.Join(", ", en.Zip(tr, (x, y) => x.Parts.Select(q => q.Value.Count).SequenceEqual(y.Parts.Select(q => q.Value.Count)) ? "" : x.Version).Where(x => x != "")); Ok(odd == "", "release notes: the same number of lines in both languages " + odd);
        }
        /// Presses the real buttons and answers the questions, with files in a temporary folder
        static void LinkClicks(string tmp)
        {
            MainWindow.TestMode = true; string root = Path.Combine(tmp, "clicks"), a = Path.Combine(root, "a"), b = Path.Combine(root, "b"); Directory.CreateDirectory(a); Directory.CreateDirectory(b); byte[] x = new byte[50000]; new Random(5).NextBytes(x); string f = Path.Combine(a, "film.mp4"), g = Path.Combine(b, "film.mp4"), to = Path.Combine(a, "yeni ad.mp4"); File.WriteAllBytes(f, x);
            Links.Add(new[] { new LinkRec { Link = Sta(() => Shortcut.Leave(g, f)), Copy = g, Target = f, Size = 50000 } }); File.Move(f, to);
            MainWindow mw = Open("1"); mw.Go(1); System.Windows.Window w = mw.Window; Func<string, Button> btn = n => (Button)w.FindName(n); ListView list = (ListView)w.FindName("KList"); List<string> said = new List<string>(); int seen = 0;
            System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) }; t.Tick += delegate { foreach (System.Windows.Window d in w.OwnedWindows.Cast<System.Windows.Window>()) if (d.IsVisible && d.Left > -2500) seen++; foreach (System.Windows.Window d in w.OwnedWindows.Cast<System.Windows.Window>().Where(q => q.IsVisible).ToList()) { said.Add(Find<TextBlock>(d).First().Text); Find<Button>(d).Last().RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); } }; t.Start();
            Action<string> press = n => btn(n).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            ((RadioButton)w.FindName("LTab3")).IsChecked = true; Ok(PumpUntil(() => list.Items.Count == 1 && btn("KFix").IsEnabled, 5000) && !btn("KBack").IsEnabled, "shortcuts page: a broken one is shown, only Repair can be pressed");
            press("KFix"); PumpUntil(() => said.Count == 1, 8000); Ok(said.Count == 1 && Sta(() => Shortcut.Target(g + ".lnk")) == to && !btn("KFix").IsEnabled, "shortcuts page: Repair: " + string.Join(" / ", said));
            press("KAll"); Ok(btn("KBack").IsEnabled, "shortcuts page: Select all"); press("KBack"); PumpUntil(() => said.Count == 3, 8000); Ok(said.Count == 3 && File.Exists(g) && File.ReadAllBytes(g).SequenceEqual(x) && !File.Exists(g + ".lnk") && list.Items.Count == 0 && ((TextBlock)w.FindName("KEmpty")).IsVisible, "shortcuts page: Turn into real files: " + said.Last()); said.Clear(); press("NotesBtn"); Ok(said.Count == 1 && said[0] == L.T("rn_tab"), "release notes open from the bottom line and close again"); Ok(seen == 0, "test windows stay off the screens"); t.Stop(); w.Close();
        }
        /// While Khub works some lists are switched off; none may change its background then
        static void OffLists(string shot)
        {
            MainWindow.TestMode = true; Settings.Set("theme", Environment.GetEnvironmentVariable("KHUB_THEME") ?? Theme.Default); MainWindow mw = Open("0"); mw.Go(0); Pump(2500); string[] names = { "Nav", "CList", "CFiles", "LFiles", "UDirs", "UFiles", "KList", "ADrives", "AList", "QList", "QStart", "XDrives", "XList", "GList", "MList", "HDrives", "PThemes" }; List<string> bad = new List<string>();
            foreach (string n in names) { ListBox l = mw.Window.FindName(n) as ListBox; if (l == null) { bad.Add(n + " missing"); continue; } l.IsEnabled = false; l.ApplyTemplate(); Border b = System.Windows.Media.VisualTreeHelper.GetChildrenCount(l) == 0 ? null : System.Windows.Media.VisualTreeHelper.GetChild(l, 0) as Border; System.Windows.Media.SolidColorBrush c = b == null ? null : b.Background as System.Windows.Media.SolidColorBrush; if (b == null || c != null && c.Color.A > 0) bad.Add(n); }
            Ok(bad.Count == 0, "lists keep their background while switched off " + string.Join(", ", bad)); Pump(300); if (shot != null) Shot(mw.Window, shot + "-off.png"); mw.Window.Close();
        }
        static void LinkPage(string to)
        {
            MainWindow.TestMode = true; Settings.Set("theme", Environment.GetEnvironmentVariable("KHUB_THEME") ?? Theme.Default); MainWindow mw = Open("1"); mw.Go(1); mw.SampleLinks(); Pump(600); Shot(mw.Window, to + ".png"); mw.Window.Width = 980; mw.Window.Height = 620; Pump(500); Shot(mw.Window, to + "-small.png");
            mw.ShowLinks(new List<LinkRec>()); Pump(300); Shot(mw.Window, to + "-empty.png"); mw.Window.Width = 1240; mw.Window.Height = 780; Pump(500); Shot(mw.Window, to + "-foot.png"); System.Windows.Window nw = NoteWindow.Make(mw.Window); nw.Show(); Pump(600); Shot(nw, to + "-notes.png"); nw.Close(); mw.Window.Close();
        }
    }
    internal partial class MainWindow
    {
        internal void SampleLinks()
        {
            bool en = L.Lang == 1; string p = en ? "Photos" : "Fotoğraflar", b = en ? "Old backup" : "Eski yedek", m = en ? "Phone" : "Telefon"; F<RadioButton>("LTab3").IsChecked = true; List<LinkRec> l = new List<LinkRec>();
            Action<string, string, LinkState, long, string> add = (c, t, s, z, f) => l.Add(new LinkRec { Copy = c, Link = c + ".lnk", Target = t, State = s, Size = z, Found = f });
            add(@"E:\" + b + @"\2023\video912.mp4", @"D:\" + p + @"\2023\video912.mp4", LinkState.Fine, 734 * MB, ""); add(@"D:\" + m + @"\DCIM\video912.mp4", @"D:\" + p + @"\2023\video912.mp4", LinkState.Fine, 734 * MB, ""); add(@"E:\" + b + @"\IMG_2044.jpg", @"D:\" + p + @"\IMG_2044.jpg", LinkState.Moved, 6 * MB, @"D:\" + p + @"\2024\IMG_2044.jpg"); add(@"D:\" + m + @"\IMG_2101.jpg", @"D:\" + p + @"\IMG_2101.jpg", LinkState.Bin, 5 * MB, ""); add(@"D:\" + m + @"\IMG_2150.jpg", @"D:\" + p + @"\IMG_2150.jpg", LinkState.Lost, 4 * MB, ""); add(@"E:\" + b + @"\sunum.pptx", @"F:\sunum.pptx", LinkState.Offline, 18 * MB, ""); foreach (string n in new[] { "engine.dll", @"data\names.json" }) l.Add(new LinkRec { Copy = @"D:\Mods\Menu\" + n, Link = @"D:\Mods\Menu\" + n + ".lnk", Target = @"D:\" + m + @"\" + Path.GetFileName(n), State = LinkState.Fine, Size = 2 * MB, Part = true });
            Pump_(); ShowLinks(l);
        }
        static void Pump_() { System.Windows.Threading.DispatcherFrame f = new System.Windows.Threading.DispatcherFrame(); System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); System.Windows.Threading.Dispatcher.PushFrame(f); }
    }
}
