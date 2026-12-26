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
        static DupItem Copy_(string p, long s, int set, bool first) { return new DupItem(p, s, new DateTime(2024, 3, 1), set) { First = first }; }
        static string Ticks(List<DupItem> l) { return string.Concat(l.Select(x => x.On ? "1" : "0")); }
        static void DupFolderTests(string tmp)
        {
            // set 1: archive + phone, set 2: archive + phone\old, set 3: twice in phone
            List<DupItem> l = new List<DupItem> { Copy_(@"D:\Arc\a.jpg", 100, 1, true), Copy_(@"D:\Phone\a.jpg", 100, 1, false), Copy_(@"D:\Arc\b.jpg", 50, 2, true), Copy_(@"D:\Phone\old\b.jpg", 50, 2, false), Copy_(@"D:\Phone\c.jpg", 10, 3, true), Copy_(@"D:\Phone\c (1).jpg", 10, 3, false) };
            List<DupFolder> t = DupFolders.Tree(l); DupFolder arc = t.First(x => x.Path == @"D:\Arc"), ph = t.First(x => x.Path == @"D:\Phone"), old = t.First(x => x.Path == @"D:\Phone\old");
            Ok(t.Count == 4 && t[0].Path == @"D:\" && t[1] == ph && t[2] == old && ph.Depth == 1 && old.Depth == 2 && old.Name == "old" && ph.Size == 160 && ph.Count == 4 && arc.Size == 150 && ph.Also.Contains(@"D:\Arc (1)"), "duplicates by folder: a tree, the largest saving first, with where the same files are");
            ph.Clean = true; DupFolders.Apply(l, t); Ok(Ticks(l) == "010101", "duplicates by folder: cleaning a folder selects its copies and leaves one of a pair that lies only there");
            old.Keep = true; DupFolders.Apply(l, t); Ok(Ticks(l) == "011001", "duplicates by folder: a folder further down decides for itself, and its copies elsewhere are selected");
            old.Reset(); Ok(old.Clean, "duplicates by folder: a folder shows the choice made above it"); old.Clean = false; DupFolders.Apply(l, t); Ok(!old.Clean && ph.Clean && Ticks(l) == "010001", "duplicates by folder: a folder inside a chosen one can be left out"); old.Clean = true; Ok(old.Rule == DupRule.None, "duplicates by folder: ticking it again follows the folder above"); arc.Clean = true; DupFolders.Apply(l, t); Ok(Ticks(l) == "010101" && l.GroupBy(x => x.Set).All(g => g.Any(x => !x.On)), "duplicates by folder: cleaning both sides still keeps one of each");
            ph.Reset(); arc.Reset(); arc.Keep = true; DupFolders.Apply(l, t); Ok(Ticks(l) == "010100", "duplicates by folder: keeping a folder selects its copies elsewhere, nothing else"); l[1].Hand = false; DupFolders.Apply(l, t); Ok(Ticks(l) == "000100", "duplicates by folder: a tick changed by hand is respected");
            arc.Clean = true; Ok(!arc.Keep && arc.Clean, "duplicates by folder: a folder has one choice at a time"); Ok(DupFolders.Program(Copy_(@"D:\x\A.DLL", 1, 1, true)) && !DupFolders.Program(l[0]), "duplicates: program files are noticed");

            // real files, moved away by a plain delete instead of the recycle bin
            string r = Path.Combine(tmp, "dupdir"), a = Path.Combine(r, "Arşiv İğne"), b = Path.Combine(r, "Yedek 写真 Ω"); Directory.CreateDirectory(a); Directory.CreateDirectory(b); byte[] one = new byte[90000], two = new byte[70000], three = new byte[60000]; new Random(7).NextBytes(one); new Random(8).NextBytes(two); new Random(9).NextBytes(three);
            foreach (string d in new string[] { a, b }) { File.WriteAllBytes(Path.Combine(d, "tatil şöleni.jpg"), one); File.WriteAllBytes(Path.Combine(d, "写真.png"), two); File.WriteAllBytes(Path.Combine(d, "locked.bin"), three); } File.WriteAllText(Path.Combine(b, "tatil şöleni.jpg.lnk"), "mine");
            foreach (string f in Directory.GetFiles(a)) File.SetLastWriteTime(f, DateTime.Now.AddDays(-30)); foreach (string f in Directory.GetFiles(a)) File.SetCreationTime(f, DateTime.Now.AddDays(-30));
            List<DupItem> found = Duplicates.Find(new string[] { a, b }, 1000, CancellationToken.None, delegate { }).SelectMany(x => x).ToList(); List<DupFolder> tree = DupFolders.Tree(found); tree.First(x => x.Path == b).Clean = true; DupFolders.Apply(found, tree);
            Ok(found.Count == 6 && found.Count(x => x.On) == 3 && found.Where(x => x.On).All(x => x.Folder == b), "duplicates: two places compared with each other, the chosen folder selected");
            Func<IEnumerable<string>, IntPtr, bool> bin = Duplicates.Bin; DupResult res;
            try { Duplicates.Bin = (p, h) => { foreach (string f in p) if (!f.EndsWith("locked.bin")) File.Delete(f); return true; }; res = Duplicates.OnShellThread(() => Duplicates.Remove(found, true, IntPtr.Zero, CancellationToken.None, delegate { })).Result; } finally { Duplicates.Bin = bin; }
            string l1 = Path.Combine(b, "tatil şöleni.jpg (2).lnk"), l2 = Path.Combine(b, "写真.png.lnk"); string g1 = "", g2 = ""; Duplicates.OnShellThread(() => { g1 = Shortcut.Target(l1); g2 = Shortcut.Target(l2); return 0; }).Wait();
            Ok(res.Gone.Count == 2 && res.Links == 2 && !File.Exists(Path.Combine(b, "写真.png")) && g1 == Path.Combine(a, "tatil şöleni.jpg") && g2 == Path.Combine(a, "写真.png") && File.ReadAllBytes(g1).SequenceEqual(one), "duplicates: shortcuts open the copy that stays, in any alphabet: " + g2);
            Ok(File.Exists(Path.Combine(b, "locked.bin")) && !File.Exists(Path.Combine(b, "locked.bin.lnk")) && File.ReadAllText(Path.Combine(b, "tatil şöleni.jpg.lnk")) == "mine", "duplicates: a file that cannot go gets no shortcut, existing files are not overwritten"); Ok(Directory.GetFiles(a).Length == 3, "duplicates: the folder that stays is untouched");
            CancellationTokenSource stop = new CancellationTokenSource(); stop.Cancel(); Ok(Duplicates.Remove(found, true, IntPtr.Zero, stop.Token, delegate { }).Gone.Count == 0 && Directory.GetFiles(b, "*.lnk").Length == 3, "duplicates: stopping before the move changes nothing");

            List<DupItem> many = new List<DupItem>(); for (int i = 0; i < 15000; i++) { many.Add(Copy_(@"D:\Foto\" + i % 40 + @"\" + i % 300 + @"\" + i + ".jpg", 4000000, i, true)); many.Add(Copy_(@"E:\Yedek\Foto\" + i % 40 + @"\" + i % 300 + @"\" + i + ".jpg", 4000000, i, false)); }
            Stopwatch w = Stopwatch.StartNew(); List<DupFolder> big = DupFolders.Tree(many); long t1 = w.ElapsedMilliseconds; w.Restart(); big.First(x => x.Path == @"E:\Yedek\Foto").Clean = true; DupFolders.Apply(many, big); Ok(many.Count(x => x.On) == 15000 && t1 < 5000 && w.ElapsedMilliseconds < 1500, "duplicates by folder: 30,000 files, " + big.Count + " folders in " + t1 + " ms, a click " + w.ElapsedMilliseconds + " ms");
        }
        /// Programs that lie outside Program Files keep all their files
        static void PartTests(string tmp)
        {
            string r = Path.Combine(tmp, "parts"); byte[] x = new byte[50000]; new Random(12).NextBytes(x); Action<string, bool> put = (p, same) => { string f = Path.Combine(r, p); Directory.CreateDirectory(Path.GetDirectoryName(f)); if (same) File.WriteAllBytes(f, x); else File.WriteAllText(f, p); };
            foreach (string p in new[] { @"Foto\a.jpg", @"Yedek\a.jpg", @"Yedek\kur.exe", @"Oyun\data\deep\names.json", @"Oyun\locales\tr.pak", @"Site\web\indir\Kur-Setup.exe", @"Git\depo\x.bin", @"Tek\alone.dll", @"Tek\near.dat", @"Tek\alt\resim.png", @".rust\lib\mod.rs", @"Kur\Setup.exe" }) put(p, true);
            foreach (string p in new[] { @"Oyun\oyun.exe", @"Oyun\motor.dll", @"Site\package.json", @"Git\depo\.git\HEAD", @"Tek\kucuk.dll" }) put(p, false);
            Func<string, string> list = root => string.Join(" ", Duplicates.Find(root, 1000, CancellationToken.None, delegate { }).SelectMany(q => q).Select(q => q.Path.Substring(r.Length + 1)).OrderBy(q => q, StringComparer.Ordinal)); string got = list(r); Ok(got == @"Foto\a.jpg Kur\Setup.exe Tek\alt\resim.png Yedek\a.jpg Yedek\kur.exe", "duplicates: parts of programs and projects are never offered, pictures and installers are: " + got);
            put(@"Riot Games\V\film.mp4", true); Ok(list(r) == got, "duplicates: game libraries are left out");
            string was = Path.Combine(r, @"Oyun\data\deep\names.json"), own = Path.Combine(r, @"Foto\b.jpg"), stay = Path.Combine(r, @"Yedek\a.jpg"); File.Delete(was); Func<List<LinkRec>> look = () => Sta(() => { foreach (string f in new[] { was, own }) if (!File.Exists(f + ".lnk")) Links.Add(new List<LinkRec> { new LinkRec { Link = Shortcut.Leave(f, stay), Copy = f, Target = stay, Size = 50000 } }); return Links.Check(); });
            List<LinkRec> seen = look(); LinkRec bad = seen.First(q => q.Copy == was); Ok(bad.Part && !seen.First(q => q.Copy == own).Part, "shortcuts: one inside a program is told from one among pictures"); Ok(Sta(() => Links.Restore(bad)) == null && File.ReadAllBytes(was).SequenceEqual(x), "shortcuts: it becomes the real file again"); Links.Forget(seen);
            put(@"Oyun\data\deep\names2.json", true); Ok(list(Path.Combine(r, @"Oyun\data\deep")) == "", "duplicates: also when the search starts inside a program");
        }
        /// The real recycle bin with one small pair
        static void BinTest(string dir)
        {
            Directory.CreateDirectory(dir + @"\a"); Directory.CreateDirectory(dir + @"\b"); byte[] x = new byte[5000]; new Random(3).NextBytes(x); File.WriteAllBytes(dir + @"\a\khub-bin-test.dat", x); File.WriteAllBytes(dir + @"\b\khub-bin-test.dat", x);
            List<DupItem> l = Duplicates.Find(dir, 1000, CancellationToken.None, delegate { }).SelectMany(s => s).ToList(); l[1].On = true; DupResult r = Duplicates.OnShellThread(() => Duplicates.Remove(l, true, IntPtr.Zero, CancellationToken.None, Note)).Result; Ok(r.Gone.Count == 1 && r.Links == 1 && File.Exists(l[1].Path + ".lnk") && File.Exists(l[0].Path), "recycle bin: one copy moved, its shortcut stays");
        }
    }
    internal partial class MainWindow
    {
        internal void SampleDups()
        {
            string p = L.T("du_all") == "All drives" ? "Photos" : "Fotoğraflar", b = p == "Photos" ? "Old backup" : "Eski yedek", m = p == "Photos" ? "Phone" : "Telefon"; List<DupItem> l = new List<DupItem>(); int set = 0; Random r = new Random(4); DateTime d = new DateTime(2023, 5, 4);
            Action<int, long, string[]> add = (n, size, dirs) => { for (int i = 0; i < n; i++) { set++; long s = (long)(size * (0.6 + r.NextDouble())); for (int k = 0; k < dirs.Length; k++) l.Add(new DupItem(dirs[k] + "\\IMG_" + (2000 + set) + (k > 0 && dirs[k] == dirs[0] ? " (1)" : "") + (size > 200 * MB ? ".mp4" : ".jpg"), s, d.AddDays(set % 700 + k * 40), set) { First = k == 0 }); } };
            add(96, 900 * MB, new[] { @"D:\" + p + @"\2023", @"E:\" + b + @"\2023" }); add(412, 12 * MB, new[] { @"D:\" + p + @"\2024", @"E:\" + b + @"\2024", @"D:\" + m }); add(38, 640 * MB, new[] { @"D:\" + p + @"\2024", @"D:\" + m + @"\DCIM" }); add(25, 9 * MB, new[] { @"D:\" + m, @"D:\" + m });
            F<RadioButton>("LTab2").IsChecked = true; Cmb("UWhere").SelectedItem = L.T("du_all"); F<CheckBox>("ULink").IsChecked = true; ShowDups(l); dupDirs.First(x => x.Path == @"E:\" + b).Clean = true;
        }
        internal string DupInfo { get { return Txt("UInfo").Text; } }
        internal void DupFiles(bool on) { F<RadioButton>(on ? "UByFile" : "UByDir").IsChecked = true; }
    }
}
