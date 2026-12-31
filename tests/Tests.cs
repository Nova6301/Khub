using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Management;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Khub
{
    /// Usage: KhubTests.exe unit | shots <folder> | guard <exe> | multi | input | sound | demo <folder>   (input and sound use the mouse and the speakers)
    /// Never touches real user files; delete tests run in a temporary folder.
    internal static partial class Tests
    {
        static int fails;
        static readonly bool Ci = Environment.GetEnvironmentVariable("KHUB_CI") == "1";
        static void Ok(bool c, string name) { Console.WriteLine((c ? "OK   " : "FAIL ") + name); if (!c) { fails++; if (Ci) Console.WriteLine("::error::" + name); } }
        static void Note(string s) { Console.WriteLine((Ci ? "::notice::" : "     ") + s); }

        [STAThread]
        static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            string tmp = Path.Combine(Path.GetTempPath(), "khubtest_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp);
            Settings.Dir = Path.Combine(tmp, "settings"); // leave the real settings alone
            try
            {
                string mode = args.Length > 0 ? args[0] : "unit";
                if (mode == "unit") { if (args.Length > 1) ReportCopy = args[1]; CleanerTests(tmp); PartTests(tmp); ParseTests(); SmartTests(); SpeedTest(tmp); MixTest(); BenchTests(); ExtraTests(tmp); MacroFile(tmp); PrefTests(tmp); UpdateTests(tmp); SafeUpdateTests(tmp); DriverRankTests(); DupFolderTests(tmp); LinkTests(tmp); WinTests(); DeskTests(tmp); FeedbackTests(); MatsTests(); Five(); }
                else if (mode == "sound") SoundTest();
                else if (mode == "bin") BinTest(args[1]);
                else if (mode == "links") { PartTests(tmp); LinkTests(tmp); LinkClicks(tmp); }
                else if (mode == "win") WinTests();
                else if (mode == "winpage") { L.Lang = args.Length > 2 ? 1 : 0; WinPage(args[1]); }
                else if (mode == "desk") { DeskTests(tmp); if (args.Length > 1) DeskReal(); }
                else if (mode == "deskpage") { L.Lang = args.Length > 2 && args[2] == "en" ? 1 : 0; DeskPage(args[1], args.Length > 2 && args[2] == "real"); }
                else if (mode == "dupreal") { ProgramParts.Tell = (p, top) => Note((top ? "TOP\t" : "OWN\t") + p); List<DupItem> l = Duplicates.Find(args.Skip(2), long.Parse(args[1]) * 1048576, CancellationToken.None, delegate { }).SelectMany(x => x).ToList(); Note(l.Count + " files in " + l.Select(x => x.Set).Distinct().Count() + " sets, nothing was changed"); foreach (DupItem x in l.OrderBy(x => x.Set)) Note(x.Set + "\t" + x.SizeText + "\t" + x.Path); }
                else if (mode == "linkreal") { ProgramParts p = new ProgramParts(); foreach (LinkRec r in File.ReadAllLines(args[1]).Select(LinkRec.Parse).Where(x => x != null)) { p.Above(r.Copy); Note((p.Owns(r.Copy) ? "program  " : "own      ") + (File.Exists(r.Copy) ? "real file there  " : "") + r.Copy); } }
                else if (mode == "sat") foreach (string x in Smart.Compare(int.Parse(args[1]))) Note(x);
                else if (mode == "deskart") DeskArt(args[1], args.Length > 2);
                else if (mode == "deskedit") EditTests(tmp, args.Length > 1 ? args[1] : null);
                else if (mode == "layer") LayerTest(args.Length > 2 ? args[2] : null, args.Length > 1 ? args[1] : "");
                else if (mode == "layeragain") LayerAgain();
                else if (mode == "glide") GlideTests();
                else if (mode == "off") OffLists(args.Length > 1 ? args[1] : null);
                else if (mode == "linkpage") { L.Lang = args.Length > 2 ? 1 : 0; LinkPage(args[1]); }
                else if (mode == "duppage") { MainWindow.TestMode = true; L.Lang = args.Length > 2 ? 1 : 0; Settings.Set("theme", Environment.GetEnvironmentVariable("KHUB_THEME") ?? Theme.Default); MainWindow mw = Open("1"); mw.Go(1); mw.SampleDups(); Pump(500); Note(mw.DupInfo); Shot(mw.Window, args[1] + ".png"); mw.DupFiles(true); Pump(500); Shot(mw.Window, args[1] + "-files.png"); mw.DupFiles(false); mw.Window.Width = 980; mw.Window.Height = 620; Pump(500); Shot(mw.Window, args[1] + "-small.png"); mw.Window.Close(); }
                else if (mode == "guard") GuardTest(args[1], tmp);
                else if (mode == "multi") MultiTest();
                else if (mode == "load") LoadTests(tmp);
                else if (mode == "mousepage") MousePage(args[1], args.Length > 2);
                else if (mode == "hold") { byte[] b = new byte[int.Parse(args[1]) << 20]; for (int i = 0; i < b.Length; i += 4096) b[i] = (byte)i; Console.WriteLine("ready"); Console.WriteLine("ready"); Console.Out.Flush(); Thread.Sleep(60000); GC.KeepAlive(b); }
                else if (mode == "relief") ReliefTests(tmp);
                else if (mode == "reliefreal") ReliefReal(int.Parse(args[1]));
                else if (mode == "reliefpage") ReliefPage(args[1]);
                else if (mode == "full") FullTests(args.Length > 1 ? args[1] : null);
                else if (mode == "freeze") Freeze(args.Length > 1 ? int.Parse(args[1]) : 20);
                else if (mode == "fullreal") FullReal(int.Parse(args[1]), args.Length > 2);
                else if (mode == "phone") { PhoneServer p = new PhoneServer(args[1]) { Data = () => "{\"game\":\"Sample Game\",\"time\":\"21:45\",\"admin\":true,\"fps\":" + (138 + DateTime.Now.Second % 9) + ",\"low\":104,\"gpu\":97,\"gpuT\":66,\"gpuMhz\":2496,\"gpuW\":214,\"cpu\":41,\"cpuT\":63,\"cpuMhz\":4850,\"cpuW\":78,\"vram\":70,\"ram\":54,\"why\":\"" + L.T("gl_gpu") + "\"}" }; Ok(p.Start(true) == null, "phone page for the browser"); Thread.Sleep(int.Parse(args[2]) * 1000); p.Stop(); }
                else if (mode == "gpuspeed") { GpuBench g = new GpuBench(); g.Run((args[1] == "full" ? System.Windows.Forms.Screen.PrimaryScreen.Bounds : new System.Drawing.Rectangle(int.Parse(args[1]), int.Parse(args[2]), 640, 360)), double.Parse(args[3]), false, null); Note("heavy scene, tearing " + g.Tearing + ": " + g.Fps.ToString("0.0") + " FPS, 1% low " + g.Low.ToString("0.0") + ", screen " + GameWatch.Refresh() + " Hz, " + g.Gpu + " " + g.Error); Ok(g.Fps > 0 && Math.Abs(g.Fps - GameWatch.Refresh()) > GameWatch.Refresh() * 0.03, "GPU benchmark is not held at the screen refresh rate"); }
                else if (mode == "signed") Ok(GpuDriver.Signed(args[1], args[2]), "signed by " + args[2] + ": " + Path.GetFileName(args[1]));
                else if (mode == "caseturn") { MainWindow.TestMode = true; MainWindow mw = Open("24"); mw.Go(24); Pump(3000); CaseView cv = Find<CaseView>(mw.Window).First(); int frames = 0; TimeSpan lastT = TimeSpan.Zero; EventHandler h = (s, e) => { TimeSpan r = ((System.Windows.Media.RenderingEventArgs)e).RenderingTime; if (r != lastT) { lastT = r; frames++; cv.Turn(1.5); } }; Process p = Process.GetCurrentProcess(); p.Refresh(); TimeSpan a = p.TotalProcessorTime; Stopwatch w = Stopwatch.StartNew(); System.Windows.Media.CompositionTarget.Rendering += h; Pump(5000); System.Windows.Media.CompositionTarget.Rendering -= h; p.Refresh(); double fps = frames / w.Elapsed.TotalSeconds, cpu = (p.TotalProcessorTime - a).TotalSeconds / w.Elapsed.TotalSeconds * 100; Note("turning the 3D case: " + fps.ToString("0") + " pictures a second, " + cpu.ToString("0") + "% of one core, mode " + System.Windows.Media.RenderOptions.ProcessRenderMode); Ok(fps >= 40, "3D case turns smoothly"); mw.Window.Close(); }
                else if (mode == "drvpage") { MainWindow.TestMode = true; MainWindow mw = Open("9"); mw.Go(9); Pump(3000); PumpUntil(() => ((Button)mw.Window.FindName("GScan")).IsEnabled, 150000); Note(((TextBlock)mw.Window.FindName("GInfo")).Text + " | " + ((TextBlock)mw.Window.FindName("GHead")).Text); Note("errors: " + string.Join(" / ", Catalog.Errors.Take(5))); List<DriverItem> ins = Drivers.Installed(); List<DriverItem> dv = Catalog.Devices(ins, new List<string[]>()); Note("culture " + System.Threading.Thread.CurrentThread.CurrentCulture.Name + ", devices " + dv.Count + ", first " + dv[0].Name + " " + dv[0].Hw + " v" + dv[0].Version); List<DriverUpdate> cu = Catalog.Scan(dv, delegate { }, CancellationToken.None); Note("direct scan here: " + cu.Count); DriverItem rt = dv.First(x => x.Name.Contains("Realtek")); foreach (string cn in new string[] { "tr-TR", "en-US" }) { System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo(cn); List<string> qs = Catalog.Queries(rt.Hw); Note(cn + " queries " + string.Join(" , ", qs)); } Shot(mw.Window, args[1]); mw.Window.Close(); }
                else if (mode == "catcheck") CatCheck(args[1], args[2]);
                else if (mode == "od8") { int caps; List<AmdFan.Feature> fl = AmdFan.Read(out caps); Note("caps 0x" + caps.ToString("X") + ", " + fl.Count + " features, fan curve: " + AmdFan.Can(fl)); for (int i = 0; i < fl.Count; i++) Note(i + ": id " + fl[i].Id + " default " + fl[i].Default + " min " + fl[i].Min + " max " + fl[i].Max + " now " + fl[i].Now); }
                else if (mode == "fantry") FanTry();
                else if (mode == "fanwatch") { for (int i = 0; i < 10; i++) { SensorHub.Fast(new HwSample(), true); Note((i * 5) + " s: " + SensorHub.GpuFan + " RPM, " + SensorHub.GpuTemp + " C"); Thread.Sleep(5000); } }
                else if (mode == "fanpage") FanPage(args[1]);
                else if (mode == "caseload") { MainWindow.TestMode = true; MainWindow mw = Open("24"); mw.Go(24); Pump(3000); Process p = Process.GetCurrentProcess(); p.Refresh(); TimeSpan a = p.TotalProcessorTime; Stopwatch w = Stopwatch.StartNew(); Pump(8000); p.Refresh(); double share = (p.TotalProcessorTime - a).TotalSeconds / w.Elapsed.TotalSeconds * 100; Note("3D page: " + share.ToString("0") + "% of one core, " + (share / Environment.ProcessorCount).ToString("0.0") + "% of the whole CPU"); Ok(share < 60, "3D page stays light"); mw.Window.Close(); }
                else if (mode == "fps") FpsTest();
                else if (mode == "net") NetTests();
                else if (mode == "temp") TempTest();
                else if (mode == "heat") { VramTest v = new VramTest { Share = 0.6 }; v.Start(); Thread.Sleep(int.Parse(args[1]) * 1000); v.Stop(); v.Wait(6000); Ok(v.Errors == 0, "video memory load: " + v.Info); }
                else if (mode == "mem") MemTest(args.Length > 1 ? args[1] : "");
                else if (mode == "demo") DemoShots(args[1]);
                else if (mode == "shots" || mode == "input") Ui(mode == "shots" ? args[1] : null);
                else Ok(false, "unknown test \"" + mode + "\": nothing was run");
            }
            finally { Directory.Delete(tmp, true); }
            Console.WriteLine(fails == 0 ? "ALL TESTS PASSED" : fails + " TESTS FAILED");
            return fails;
        }

        static void CleanerTests(string tmp)
        {
            string root = Path.Combine(tmp, "junk"), outside = Path.Combine(tmp, "outside");
            Directory.CreateDirectory(root + @"\sub"); Directory.CreateDirectory(outside);
            File.WriteAllBytes(root + @"\old.tmp", new byte[5000]); File.WriteAllBytes(root + @"\sub\ro.tmp", new byte[3000]);
            File.WriteAllBytes(root + @"\new.tmp", new byte[100]); File.WriteAllBytes(root + @"\keep.tmp", new byte[10]); File.WriteAllBytes(outside + @"\precious.txt", new byte[10]);
            DateTime old = DateTime.Now.AddDays(-5);
            foreach (string f in new string[] { @"\old.tmp", @"\sub\ro.tmp", @"\keep.tmp" }) { File.SetCreationTime(root + f, old); File.SetLastWriteTime(root + f, old); }
            File.SetCreationTime(outside + @"\precious.txt", old); File.SetLastWriteTime(outside + @"\precious.txt", old);
            File.SetAttributes(root + @"\sub\ro.tmp", FileAttributes.ReadOnly); Directory.SetCreationTime(root + @"\sub", old);
            using (Process p = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + root + "\\link\" \"" + outside + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) p.WaitForExit();
            Ok(Directory.Exists(root + @"\link"), "junction created");

            Category c = new Category { Id = "temp", MinAgeHours = 24, PruneDirs = true }; c.Roots.Add(root); c.On = true;
            Cleaner.Scan(c, CancellationToken.None);
            Ok(c.Files.Count == 3 && c.Total == 8010, "scan: old files only, junction skipped (" + c.Files.Count + ", " + c.Total + ")");
            c.Files.First(f => f.Name == "keep.tmp").On = false; Ok(c.Selected == 8000, "unticked file left the total");
            long freed = 0; int failed = 0;
            using (FileStream lk = new FileStream(root + @"\old.tmp", FileMode.Open, FileAccess.Read, FileShare.None)) Cleaner.Clean(c, ref freed, ref failed, delegate { });
            Ok(failed == 1 && freed == 3000, "locked file skipped, read-only file deleted"); Ok(!Directory.Exists(root + @"\sub"), "empty folder removed");
            Cleaner.Clean(c, ref freed, ref failed, delegate { });
            Ok(!File.Exists(root + @"\old.tmp") && File.Exists(root + @"\new.tmp") && File.Exists(root + @"\keep.tmp"), "new and unticked files kept");
            Ok(File.Exists(outside + @"\precious.txt"), "file behind the junction kept");
            string pack = root + @"\pack"; Directory.CreateDirectory(pack + @"\empty"); string run = pack + @"\worker.exe"; File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), run); File.WriteAllBytes(pack + @"\data.bin", new byte[400]); foreach (string f in new[] { run, pack + @"\data.bin" }) { File.SetCreationTime(f, old); File.SetLastWriteTime(f, old); } Directory.SetCreationTime(pack + @"\empty", old); Directory.SetCreationTime(pack, old);
            Category u = new Category { Id = "temp", MinAgeHours = 24, PruneDirs = true }; u.Roots.Add(root); u.On = true; using (Process p = Process.Start(new ProcessStartInfo(run, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            { Cleaner.Scan(u, CancellationToken.None); bool none = u.Files.All(f => !f.Path.StartsWith(pack)); Cleaner.Clean(u, ref freed, ref failed, delegate { }); Ok(none && File.Exists(pack + @"\data.bin") && Directory.Exists(pack + @"\empty"), "scan: the temporary folder of a running program stays whole"); p.Kill(); p.WaitForExit(); }
            for (int i = 0; i < 20 && Directory.Exists(pack); i++) { Thread.Sleep(100); Cleaner.Scan(u, CancellationToken.None); Cleaner.Clean(u, ref freed, ref failed, delegate { }); } Ok(!Directory.Exists(pack), "scan: once it has ended, its folder goes"); File.WriteAllBytes(root + @"\keep.tmp", new byte[10]);
            List<FileItem> big = Cleaner.FindLarge(tmp, 50, CancellationToken.None, delegate { }); Ok(big.Count == 1 && big[0].Name == "new.tmp", "large file search");
            Node map = SpaceMap.Scan(tmp, 0, CancellationToken.None, delegate { });
            Ok(map.Size == 100 + 10 + 10 && map.Files == 3, "space map: junction not counted twice (" + map.Size + ", " + map.Files + ")");
            Ok(map.Kids[0].Name == "junk" && map.Kids[0].Path == root, "space map: order and path");
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows), me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            foreach (string b in new string[] { "C:", win, win + @"\System32\x.dll", pf + @"\Foo", @"C:\Users", me, me + @"\AppData", me + @"\AppData\Local", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), me + @"\Downloads", @"C:\pagefile.sys", @"C:\$Recycle.Bin\S-1", @"C:\ProgramData\x" }) Ok(Protect.Blocked(b), "protected: " + b.Replace(me, "~"));
            foreach (string a in new string[] { me + @"\Downloads\film.mkv", @"C:\OyunKlasoru", @"D:\yedek", me + @"\AppData\Local\BirOyun" }) Ok(!Protect.Blocked(a), "deletable: " + a.Replace(me, "~"));
            Node kid = map.Kids[0]; long before = map.Size; MainWindow.RemoveNode(kid); Ok(map.Size == before - kid.Size && !map.Kids.Contains(kid), "deleted item left the totals");
            Directory.Delete(root + @"\link");
        }
        static void ParseTests()
        {
            string e, a; Apps.Split("\"C:\\A b\\un.exe\" /x 1", out e, out a); Ok(e == @"C:\A b\un.exe" && a == "/x 1", "uninstall command: quoted");
            Apps.Split(@"C:\Windows\System32\cmd.exe /c x", out e, out a); Ok(e.EndsWith("cmd.exe") && a == "/c x", "uninstall command: unquoted");
            Apps.Split("MsiExec.exe /I{ABC}", out e, out a); Ok(e == "MsiExec.exe" && a == "/I{ABC}", "uninstall command: msi");
            Ok(MainWindow.SpeedOf(0) == 1 && MainWindow.SpeedOf(10) == 10 && MainWindow.SpeedOf(-10) == 0.1, "speed scale");
        }
        static void Attr(byte[] d, int slot, byte id, byte flag, byte val, long raw)
        { int i = 2 + slot * 12; d[i] = id; d[i + 1] = flag; d[i + 3] = val; for (int k = 0; k < 6; k++) d[i + 5 + k] = (byte)(raw >> (8 * k)); }
        static void SmartTests()
        {
            byte[] d = new byte[512], t = new byte[512]; Attr(d, 0, 5, 1, 100, 0); Attr(d, 1, 9, 0, 80, 20000); Attr(d, 2, 194, 0, 60, 0x2D000F0023); Attr(d, 3, 197, 0, 100, 0); t[2] = 5; t[3] = 10;
            SmartInfo s = Smart.ParseAta(d, t, false); Ok(s.Health == 100 && s.Temp == 35 && s.Hours == 20000 && s.Reasons.Count == 0, "SMART: clean HDD %100");
            Attr(d, 0, 5, 1, 100, 40); Attr(d, 3, 197, 0, 100, 8); s = Smart.ParseAta(d, t, false); Ok(s.Health > 60 && s.Health < 75 && s.Reasons.Count == 2, "SMART: 40 bad + 8 pending sectors %" + s.Health.ToString("0"));
            Attr(d, 0, 5, 1, 9, 4000); Ok(Smart.ParseAta(d, t, false).Health <= 10, "SMART: threshold reached, at most %10");
            byte[] n = new byte[512]; BitConverter.GetBytes((ushort)313).CopyTo(n, 1); n[3] = 100; n[4] = 10; n[5] = 7; n[48] = 200; n[128] = 50;
            s = Smart.ParseNvme(n); Ok(s.Health == 93 && s.Temp == 40 && s.Hours == 50 && s.Written == 102400000, "SMART: NVMe %7 wear ->%93");
            // what a friend of the project sent on 2026-12-26: a drive that counts in GB, and one in a USB case
            Ok(Smart.Wrote("HS-SSD-C100 120G", 3000) == -1 && Smart.Wrote("KINGSTON SA400S37240G", 3000) == 3000L << 30 && Smart.Wrote("INTEL SSDSC2KW512G8", 3000) == 3000L << 25 && Smart.Wrote("Samsung SSD 860 EVO", 3000) == 1536000 && Smart.Wrote("X", 40000000) == 20480000000 && Smart.Wrote("", 0) == -1, "SMART: written data only in a unit that is known");
            byte[] c = new byte[512]; Attr(c, 0, 5, 0, 100, 0); Attr(c, 1, 9, 0, 100, 25468); Attr(c, 2, 173, 0, 25, 1120); Attr(c, 3, 202, 0, 25, 75); Attr(c, 4, 246, 0, 100, 200000000); s = Smart.ParseAta(c, null, true, "CT120BX500SSD1"); Ok(s.Health == 25 && s.Written == 102400000000 && s.Hours == 25468, "SMART: a worn Crucial BX500 shows %25"); Attr(c, 3, 202, 0, 0, 100); Ok(Smart.ParseAta(c, null, true, "CT120BX500SSD1").Health == 0, "SMART: used up completely is %0, not %100");
            int sum = 0; for (int i = 0; i < 511; i++) sum += c[i]; c[511] = (byte)(256 - (sum & 255)); Ok(Smart.Sound(c) && !Smart.Sound(new byte[512]) && !Smart.Sound(null), "SMART: a sound answer is told from an empty one"); c[3]++; Ok(!Smart.Sound(c), "SMART: a damaged answer is refused");
            byte[] idn = new byte[512]; string mn = "CT120BX500SSD1".PadRight(40); for (int i = 0; i < 40; i++) idn[54 + (i ^ 1)] = (byte)mn[i]; Ok(Smart.Text(idn, 27, 20) == "CT120BX500SSD1", "SMART: the name of the drive in a USB case"); byte[] st = new byte[1024]; st[514] = 1; BitConverter.GetBytes((3UL << 62) | 2000).CopyTo(st, 536); Ok(Smart.Counted(st) == 1024000, "SMART: drive statistics"); st[543] = 0x80; Ok(Smart.Counted(st) == -1, "SMART: statistics marked invalid are not used");
            foreach (int i in new int[] { 0, 1 }) foreach (bool nv in new bool[] { true, false }) { SmartInfo r = Smart.Read(i, nv, nv); Console.WriteLine("     disk " + i + (nv ? " nvme: " : " ata: ") + (r == null ? "unreadable" : "%" + r.Health.ToString("0") + ", " + r.Temp + " C, " + r.Hours + " hours," + string.Join("; ", r.Reasons))); }
        }
        static void UpdateTests(string tmp)
        {
            string a = "{\"tag_name\":\"v9.2.0\",\"assets\":[{\"name\":\"Khub.exe\",\"size\":5,\"digest\":\"sha256:AB\",\"browser_download_url\":\"URL\"}]}";
            Release r = Update.Parse(a.Replace("URL", "https://github.com/Nova6301/Khub/releases/download/v9.2.0/Khub.exe"), false); Ok(NetTest.Rate(1000, 200, 1, 3) == 3200 && NetTest.Rate(1000, 1000, 1, 0.8) == 10000 && NetTest.Rate(0, 0, 0, 0) == 0, "internet speed: silence after the last byte does not count"); Ok(r != null && r.Version > Update.Current && r.Sha256 == "ab", "update: version read");
            Ok(Update.Parse(a.Replace("URL", "https://example.com/Khub.exe"), false) == null, "update: foreign address rejected");
            string h = new string('a', 64), b = new string('b', 64); Release q = Update.FromSums(h + "  Khub-Setup.exe\n" + b + " *Khub.exe\n", new Version(9, 0, 0, 0), "v9.0.0", false); Ok(q.Sha256 == b && q.Url.EndsWith("/v9.0.0/Khub.exe") && Update.FromSums("x  Khub.exe", new Version(9, 0), "v9", false) == null, "update: checksum file read");
            Release live = Update.Latest(true); Ok(live != null && live.Version >= new Version(1, 7), "update: version on GitHub " + (live == null ? "none" : live.Version.ToString(3)) + ", without the API");
            live = new Release { Url = "https://github.com/Nova6301/Khub/releases/download/v1.7.0/Khub-Setup.exe", Sha256 = "2fe7f2d027e8e5d84b97f843610b3e2bb4f54c8ed8570f866cd11f099957234a" }; string f = Update.Download(live, tmp + @"\upd", delegate { }); Ok(File.Exists(f), "update: downloaded and hash verified");
            live.Sha256 = new string('0', 64); bool threw = false; try { Update.Download(live, tmp + @"\upd", delegate { }); } catch (InvalidDataException) { threw = true; } Ok(threw && !File.Exists(f), "update: corrupted file rejected");
        }
        /// Real exe: the guard must react when the watched process dies.
        static void GuardTest(string exe, string tmp)
        {
            // Without changing the sound: the carrier is not the default, so only the guard waking up is tested
            // Temporary folder only, so a running Khub keeps its own record
            string f = Path.Combine(Settings.Dir, "audio-restore.txt");
            string def = Audio.Default(0); AudioDevice c = Audio.Carrier(Audio.Outputs(), def); if (c == null) return;
            float v; bool m; IAudioEndpointVolume ev = Audio.Volume(c.Id); ev.GetMasterVolumeLevelScalar(out v); ev.GetMute(out m); Audio.SaveState(def, Audio.Default(1), c.Id, v, m);
            using (Process victim = Process.Start(new ProcessStartInfo("ping.exe", "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            using (Process g = Process.Start(Path.GetFullPath(exe), "--audio-guard " + victim.Id + " \"" + Settings.Dir + "\""))
            { Thread.Sleep(1000); bool waiting = !g.HasExited && File.Exists(f); victim.Kill(); Ok(waiting && g.WaitForExit(8000) && !File.Exists(f), "guard: reacted to the process exit and closed the record"); }
        }
        /// No devices: level, delay, clock drift and limiter of two different outputs
        static void MixTest()
        {
            const int R = 48000; float[] ring = new float[R * 8]; long wp = 0; SinkCore s1 = new SinkCore(8, R, 2, R), s2 = new SinkCore(8, R, 2, 44100); List<float> o1 = new List<float>(), o2 = new List<float>(); int start = 24000; double due1 = 0, due2 = 0;
            for (int step = 0; step < 300; step++) // 10 ms steps
            {
                for (int i = 0; i < 480; i++, wp++) { int k = (int)(wp % R) * 8; Array.Clear(ring, k, 8); if (wp >= start) ring[k] = ring[k + 1] = (float)(0.1 * Math.Sin(2 * Math.PI * 1000 * wp / R)); }
                due1 += 480 * 1.0005; due2 += 441; int n1 = (int)due1, n2 = (int)due2; due1 -= n1; due2 -= n2; // the first device's clock runs 0.05% fast
                float[] a = s1.Process(ring, R, wp, n1, 2, 0), b = s2.Process(ring, R, wp, n2, 2, 100); for (int i = 0; i < n1; i++) o1.Add(a[i * 2]); for (int i = 0; i < n2; i++) o2.Add(b[i * 2 + 1]);
            }
            Func<List<float>, int, double> rms = (l, r) => Math.Sqrt(l.Skip(r * 3 / 2).Average(v => (double)v * v)) * Math.Sqrt(2); double l1 = rms(o1, R), l2 = rms(o2, 44100);
            Ok(Math.Abs(l1 - 0.2) < 0.004 && Math.Abs(l2 - 0.2) < 0.004, "multi sound: 200% on both outputs (" + l1.ToString("0.000") + ", " + l2.ToString("0.000") + ")");
            double t1 = o1.FindIndex(v => Math.Abs(v) > 0.05) * 1000.0 / R, t2 = o2.FindIndex(v => Math.Abs(v) > 0.05) * 1000.0 / 44100; Ok(Math.Abs(t2 - t1 - 100) < 12, "multi sound: 100 ms delay -> " + (t2 - t1).ToString("0") + " ms");
            int gaps = 0; for (int i = R * 3 / 2; i + 48 < o1.Count; i += 48) if (o1.Skip(i).Take(48).All(v => Math.Abs(v) < 0.02)) gaps++; Ok(gaps == 0, "multi sound: no gaps with clock drift");
            SinkCore s3 = new SinkCore(2, R, 2, R); float[] loud = new float[R * 2]; for (int i = 0; i < loud.Length; i++) loud[i] = (float)(0.9 * Math.Sin(i / 2 * 0.1)); s3.Process(loud, R, 0, 1, 5, 0); float[] c = s3.Process(loud, R, 4000, 900, 5, 0); Ok(c.Max(v => Math.Abs(v)) <= 0.971 && c.Max(v => Math.Abs(v)) > 0.5 && s3.Limited, "multi sound: no clipping at 500%");
            // The capture stands still for 60 ms, then everything arrives at once: one drop, and the delay must not stay longer afterwards
            SinkCore s4 = new SinkCore(2, R, 2, R); long w4 = 0; List<float> o4 = new List<float>(); int owed = 0, on4 = R * 42 / 10;
            for (int step = 0; step < 500; step++)
            {
                owed += 480; if (step < 100 || step >= 106) { for (; owed > 0; owed--, w4++) { int k = (int)(w4 % R) * 2; ring[k] = ring[k + 1] = w4 > R * 4 && w4 < on4 ? 0 : (float)(0.1 * Math.Sin(2 * Math.PI * 500 * w4 / R)); } }
                float[] q = s4.Process(ring, R, w4, 480, 1, 0); for (int i = 0; i < 480; i++) o4.Add(q[i * 2]);
            }
            double lag4 = (o4.FindIndex(on4, v => Math.Abs(v) > 0.05) - on4) * 1000.0 / R; Ok(s4.Drops == 1 && lag4 > 0 && lag4 < 30, "multi sound: one drop after a stall, delay back to " + lag4.ToString("0") + " ms");
            float[] m = new float[2]; Audio.Map(new float[] { 0.1f, 0.2f, 0, 0, 0, 0, 0, 0 }, 0, 8, m, 0, 2); Ok(m[0] == 0.1f && m[1] == 0.2f, "channel mapping: 7.1 -> stereo");
        }
        /// Real devices, inaudible: leaves the default output alone and mutes the tested outputs meanwhile.
        static void MultiTest()
        {
            string def = Audio.Default(0); List<AudioDevice> o = Audio.Outputs(); string com = Audio.Default(2); List<AudioDevice> free = o.Where(d => d.Id != def && d.Id != com && !d.Name.Contains("FxSound")).OrderByDescending(d => d.Name.Contains("High Definition")).ToList(); List<AudioDevice> outs = free.Take(3).ToList(); AudioDevice src = outs.Count == 3 ? outs[2] : null;
            if (src == null) { Console.WriteLine("     multi output: no suitable spare devices, skipped"); return; }
            List<AudioDevice> all = outs; List<bool> was = outs.Select(d => { bool m; Audio.Volume(d.Id).GetMute(out m); Audio.Volume(d.Id).SetMute(true, IntPtr.Zero); return m; }).ToList();
            try
            {
                all = outs; outs = all.Take(2).ToList(); double b1 = Tone(outs[0].Id, outs[0].Id, 0.006), b2 = Tone(outs[1].Id, outs[1].Id, 0.006); Booster b = new Booster { Gain = 3 };
                Ok(b.Start(outs.Select((d, i) => new OutputSpec { Id = d.Id, Name = d.Name, Delay = i * 60 }).ToList(), src.Id, false, false, false), "multi output started: " + string.Join(" + ", outs.Select(d => d.Name)) + " " + b.Error);
                double l1 = 0, l2 = 0; Thread a = new Thread(() => { l1 = Tone(src.Id, outs[0].Id, 0.006); }); a.Start(); a.Join(); l2 = Tone(src.Id, outs[1].Id, 0.006); bool still = b.Running && b.Lost == null; b.Stop();
                Ok(still && Math.Abs(l1 / b1 - 3) < 0.25 && Math.Abs(l2 / b2 - 3) < 0.25, "300% on both outputs ->%" + (100 * l1 / b1).ToString("0") + " and %" + (100 * l2 / b2).ToString("0")); outs = all; Ok(Audio.Default(0) == def, "default output untouched");
            }
            finally { for (int i = 0; i < all.Count; i++) Audio.Volume(all[i].Id).SetMute(was[i], IntPtr.Zero); }
        }
        static void SpeedTest(string tmp)
        {
            string exe = Path.Combine(tmp, "khubdummy.exe"); File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), exe);
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            Ok(Speed.Protected(win + @"\explorer.exe", 1) && Speed.Protected(win + @"\System32\dwm.exe", 1) && Speed.Protected(null, 1) && Speed.Protected(@"C:\x\a.exe", 0) && !Speed.Protected(@"C:\x\a.exe", 1), "speed up: Windows and services protected");
            using (Process p = Process.Start(new ProcessStartInfo(exe, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            {
                Speed.Snapshot(); Thread.Sleep(1000); Stopwatch s = Stopwatch.StartNew(); List<ProcItem> l = Speed.Snapshot(); long took = s.ElapsedMilliseconds; ProcItem d = l.FirstOrDefault(x => x.Path.Equals(exe, StringComparison.OrdinalIgnoreCase));
                Ok(d != null && d.Ram > 0 && !d.Window, "speed up: background program found"); Ok(l.All(x => x.Cpu >= 0 && x.Cpu <= 100) && l.Sum(x => x.Cpu) <= 101 && Speed.GpuTotal >= 0 && Speed.GpuTotal <= 100, "speed up: CPU/GPU values valid (GPU %" + Speed.GpuTotal.ToString("0") + ", read in" + took + " ms)");
                Ok(d != null && Speed.Close(d, false) == 0 && p.WaitForExit(2000), "speed up: selected program closed"); if (!p.HasExited) p.Kill();
                d.Path = @"C:\baska.exe"; d.Pids = new List<int> { Process.GetCurrentProcess().Id }; Speed.Close(d, true); Ok(true, "speed up: reused process id left alone");
            }
            StartItem it = new StartItem { Name = "KhubTest", Key = "KhubTest", Approved = @"Software\KhubTest", on = true }; it.On = false;
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\KhubTest")) Ok(((byte[])k.GetValue("KhubTest"))[0] == 3 && !it.On, "startup: disable record correct");
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\KhubTest"); Ok(Startup.List().Count > 0, "startup list read (" + Startup.List().Count + ")");
        }
        /// Sends a very quiet 1 kHz tone through the booster and measures it at the target.
        static void SoundTest()
        {
            List<AudioDevice> o = Audio.Outputs(); string def0 = Audio.Default(0), def1 = Audio.Default(1); AudioDevice t = o.First(d => d.Id == def0), c = Audio.Carrier(o, def0);
            Console.WriteLine("     target: " + t.Name + " | carrier:" + (c == null ? "yok" : c.Name)); if (c == null) return;
            float v0, v1; bool m0, m1; IAudioEndpointVolume ev = Audio.Volume(c.Id); ev.GetMasterVolumeLevelScalar(out v0); ev.GetMute(out m0); float tv0, tv1; Audio.Volume(t.Id).GetMasterVolumeLevelScalar(out tv0);
            float db, cdb; Audio.Volume(t.Id).GetMasterVolumeLevel(out db); ev.GetMasterVolumeLevel(out cdb); double baseLvl = Tone(t.Id, t.Id, 0.006), cBase = Tone(c.Id, c.Id, 0.006);
            Console.WriteLine("     target level" + db.ToString("0.0") + " dB, direct measurement" + baseLvl.ToString("0.00000") + " | carrier" + cdb.ToString("0.0") + " dB, muted" + m0 + ", measured" + cBase.ToString("0.00000"));
            Booster b = new Booster();
            foreach (double g in new double[] { 1, 3, 5 })
            {
                b.Gain = g; bool ok = b.Start(new List<OutputSpec> { new OutputSpec { Id = t.Id, Name = t.Name } }, c.Id, true, true, false); if (!ok) { Ok(false, "booster did not start: " + b.Error); return; }
                Ok(Audio.Default(0) == c.Id, "default output moved to the carrier"); double lvl = Tone(c.Id, t.Id, 0.006); b.Stop();
                Ok(Math.Abs(lvl / baseLvl - g) < g * 0.08, "gain %" + g * 100 + " -> measured %" + (lvl / baseLvl * 100).ToString("0"));
            }
            b.Gain = 5; b.Start(new List<OutputSpec> { new OutputSpec { Id = t.Id, Name = t.Name } }, c.Id, true, true, false); float nv; ev.GetMasterVolumeLevelScalar(out nv); ev.SetMasterVolumeLevelScalar(Math.Max(0, nv - 0.1f), IntPtr.Zero); Thread.Sleep(400); Audio.Volume(t.Id).GetMasterVolumeLevelScalar(out tv1);
            Ok(Math.Abs(tv1 - Math.Max(0, nv - 0.1f)) < 0.02, "volume key reached the listening output"); Audio.Volume(t.Id).SetMasterVolumeLevelScalar(tv0, IntPtr.Zero); b.Stop();
            ev.GetMasterVolumeLevelScalar(out v1); ev.GetMute(out m1); Ok(Audio.Default(0) == def0 && Audio.Default(1) == def1 && Math.Abs(v0 - v1) < 0.01 && m0 == m1, "everything restored after stopping");
            // Crash safety: Restore must undo when the state file exists
            Audio.SaveState(def0, def1, c.Id, v0, m0); Audio.SetDefault(c.Id, 0); Audio.SetDefault(c.Id, 1); Audio.Guard(-1); Ok(Audio.Default(0) == def0 && Audio.Default(1) == def1, "sound restored after a crash");
        }
        static double Tone(string play, string listen, double amp)
        {
            int pn, pr, ln, lr; IAudioClient pc = Audio.Client(play, false, out pn, out pr), lc = Audio.Client(listen, true, out ln, out lr); IAudioRenderClient r = Audio.Service<IAudioRenderClient>(pc); IAudioCaptureClient cap = Audio.Service<IAudioCaptureClient>(lc);
            int size, pad, n, fl; long x, y, phase = 0; IntPtr p; pc.GetBufferSize(out size); pc.Start(); lc.Start(); Stopwatch s = Stopwatch.StartNew(); List<float> got = new List<float>();
            while (s.ElapsedMilliseconds < 1600)
            {
                pc.GetCurrentPadding(out pad); int w = size - pad; if (w > 0) { float[] b = new float[w * pn]; for (int i = 0; i < w; i++, phase++) b[i * pn] = b[i * pn + 1] = (float)(amp * Math.Sin(2 * Math.PI * 1000 * phase / pr)); r.GetBuffer(w, out p); System.Runtime.InteropServices.Marshal.Copy(b, 0, p, w * pn); r.ReleaseBuffer(w, 0); }
                cap.GetNextPacketSize(out n); while (n > 0) { cap.GetBuffer(out p, out n, out fl, out x, out y); float[] b = new float[n * ln]; if ((fl & 2) == 0) System.Runtime.InteropServices.Marshal.Copy(p, b, 0, n * ln); cap.ReleaseBuffer(n); if (s.ElapsedMilliseconds > 600) for (int i = 0; i < n; i++) got.Add(b[i * ln]); cap.GetNextPacketSize(out n); }
                Thread.Sleep(4);
            }
            pc.Stop(); lc.Stop(); List<double> a = new List<double>();
            for (int k = 0; k + 4800 <= got.Count; k += 4800) { double re = 0, im = 0; for (int i = 0; i < 4800; i++) { double w = 2 * Math.PI * 1000 * i / lr; re += got[k + i] * Math.Cos(w); im += got[k + i] * Math.Sin(w); } a.Add(2 * Math.Sqrt(re * re + im * im) / 4800); }
            a.Sort(); return a.Count == 0 ? 0 : a[a.Count / 2];
        }
        static void ExtraTests(string tmp)
        {
            string r = Path.Combine(tmp, "dups"); Directory.CreateDirectory(r + @"\b"); byte[] a = new byte[200000], c = new byte[200000]; new Random(5).NextBytes(a); Array.Copy(a, c, a.Length); c[199999] ^= 1; File.WriteAllBytes(r + @"\one.bin", a); File.WriteAllBytes(r + @"\b\two.bin", a); File.WriteAllBytes(r + @"\almost.bin", c); File.WriteAllBytes(r + @"\other.bin", new byte[1234]); File.SetCreationTime(r + @"\b\two.bin", DateTime.Now.AddDays(-9)); File.SetLastWriteTime(r + @"\b\two.bin", DateTime.Now.AddDays(-9));
            using (Process p = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /H \"" + r + "\\link.bin\" \"" + r + "\\one.bin\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) p.WaitForExit();
            List<List<DupItem>> d = Duplicates.Find(r, 1000, CancellationToken.None, delegate { }); Ok(d.Count == 1 && d[0].Count == 2 && d[0][0].Name == "two.bin" && d[0][0].First, "duplicates: one set, oldest first, hard link and near copy ignored");
            List<DupItem> all = d[0]; all[1].On = true; Ok(Duplicates.Safe(all).Count == 1, "duplicates: safe selection allowed"); all[0].On = true; Ok(Duplicates.Safe(all).Count == 0, "duplicates: never deletes the last copy"); all[0].On = false; File.WriteAllBytes(all[0].Path, c); Ok(Duplicates.Safe(all).Count == 0, "duplicates: changed file is noticed");
            string t = "Khub Test " + Guid.NewGuid().ToString("N").Substring(0, 8); foreach (int how in new int[] { 1, 2, 3 }) { AutoClean.Schedule(t, how); Ok(AutoClean.Exists(t), "schedule created: " + how); } AutoClean.Schedule(t, 0); Ok(!AutoClean.Exists(t), "schedule removed");
            string j = Path.Combine(tmp, "auto"); Directory.CreateDirectory(j); File.WriteAllBytes(j + @"\old.tmp", new byte[900]); File.SetCreationTime(j + @"\old.tmp", DateTime.Now.AddDays(-3)); File.SetLastWriteTime(j + @"\old.tmp", DateTime.Now.AddDays(-3)); File.WriteAllBytes(j + @"\new.tmp", new byte[10]); Category k = new Category { Id = "temp", MinAgeHours = 24 }; k.Roots.Add(j); Ok(AutoClean.Run(new List<Category> { k }) == 900 && File.Exists(j + @"\new.tmp") && History.Read()[0].Type == "auto", "scheduled cleanup: old file only, logged");
            Ok(AutoClean.Groups(false).All(g => !g.Bin && !g.NeedsAdmin) && AutoClean.Groups(true).Any(g => g.Bin), "scheduled cleanup: safe groups");
            double av, ji, lo; NetTest.Stats(new List<long> { 10, 14, 10, 14 }, 5, out av, out ji, out lo); Ok(av == 12 && ji == 4 && lo == 20, "ping math"); Ok(NetTest.Ping("me", "127.0.0.1", 3, CancellationToken.None).Loss == L.Pct(0), "ping works");
            Ok(CpuTemp.FromIntel(0x88330000, 100) == 49 && CpuTemp.FromAmd(0x49A00000) == 73.625 && CpuTemp.FromAmd(0x80080000) == 79, "cpu temperature math " + CpuTemp.FromIntel(0x88330000, 100) + " " + CpuTemp.FromAmd(0x49A00000) + " " + CpuTemp.FromAmd(0x80080000)); TempParts(); BiosTests(); HealthTests(); GameTests();
        }
        static void NetTests() { { List<DriverItem> ins = Drivers.Installed(); List<DriverItem> dv = Catalog.Devices(ins, new List<string[]>()); Stopwatch cw = Stopwatch.StartNew(); List<DriverUpdate> cu = Catalog.Scan(dv, delegate { }, CancellationToken.None); Note("all devices: " + dv.Count + " scanned in " + cw.Elapsed.TotalSeconds.ToString("0") + " s, newer drivers: " + string.Join("; ", cu.Select(x => x.Title + " " + x.OldText + " -> " + x.NewText))); Ok(dv.Count == 0 || cw.Elapsed.TotalSeconds < 120, "all devices scanned in time"); if (cu.Count > 0) { string link = Catalog.LinkOf(cu[0].Id.Substring(8)); Ok(link.StartsWith("https://") && link.Contains("windowsupdate.com"), "catalog download link from Microsoft: " + link.Substring(0, Math.Min(70, link.Length))); } } GpuOffer g = GpuDriver.Check(); if (g == null) Note("graphics driver from the maker: skipped, this machine has no graphics card"); else Ok(g.Error == null && g.Url.StartsWith("https://"), "graphics driver from the maker: " + (g == null ? "no card" : g.Gpu + " · installed " + g.Installed + " " + g.InstalledDate.ToShortDateString() + " · newest " + g.Latest + " " + g.LatestDate.ToShortDateString() + " · newer " + g.Newer + " " + g.Error)); long u; double d = NetTest.Speed(false, 3, 4, CancellationToken.None, delegate { }, out u); Ok(d > 1e6, "download " + NetTest.Mbps(d) + " Mbps, " + Util.Size(u)); d = NetTest.Speed(true, 3, 3, CancellationToken.None, delegate { }, out u); Ok(d > 1e5, "upload " + NetTest.Mbps(d) + " Mbps, " + Util.Size(u)); PingRow p = NetTest.Ping("c", "1.1.1.1", 5, CancellationToken.None); Note("ping " + p.Avg + ", jitter " + p.Jitter + ", loss " + p.Loss); }
        /// What Task Manager shows (private working set), all private memory, .NET objects, processor time
        static double Mem(string what)
        {
            Process p = Process.GetCurrentProcess(); double mine; using (PerformanceCounter c = new PerformanceCounter("Process V2", "Working Set - Private", p.ProcessName + ":" + p.Id, true)) try { mine = c.NextValue() / 1048576; } catch { mine = double.NaN; }
            Console.WriteLine("     " + what.PadRight(26) + mine.ToString("0").PadLeft(6) + " MB shown, " + (p.PrivateMemorySize64 / 1048576.0).ToString("0").PadLeft(5) + " private, " + (GC.GetTotalMemory(false) / 1048576.0).ToString("0.0").PadLeft(6) + " objects, " + p.Threads.Count + " threads, cpu " + p.TotalProcessorTime.TotalSeconds.ToString("0.0")); return mine;
        }
        static void MemTest(string how)
        {
            Mem("start");
            if (how.Contains("empty")) { Window w = new Window { Left = -5000, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false, Width = 1200, Height = 880 }; w.Show(); Pump(2000); Mem("empty window"); return; }
            MainWindow.TestMode = true; MainWindow mw = Open("11"); if (how.Contains("card")) Render.Fast(); Pump(600); Mem("window open"); Pump(9000); Mem("overview after 10 s");
            foreach (int p in new int[] { 0, 10, 7, 2, 3, 4, 9, 12, 13, 14, 15, 17, 8, 5, 6, 16 }) { mw.Go(p); if (p == 7) PumpUntil(() => ((ListView)mw.Window.FindName("XList")).ItemsSource != null, 30000); else Pump(p == 2 || p == 3 ? 5000 : 1200); Mem("page " + p); }
            mw.Go(11); Pump(6000); Mem("back on overview"); for (int i = 0; i < 2; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); } Pump(500); Mem("after a full collection"); mw.Window.Close();
        }
        /// Folding really moves: run with motion on, outside the normal test mode
        static void FoldMotion()
        {
            MainWindow.TestMode = false; Fold f = new Fold { Child = new System.Windows.Controls.Border { Height = 200 } }; StackPanel p = new StackPanel(); p.Children.Add(f); Window w = new Window { Left = -5000, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false, Width = 300, Height = 400, Content = p }; w.Show(); Pump(300);
            List<double> h = new List<double>(); f.IsOpen = false; for (int i = 0; i < 12; i++) { h.Add(f.ActualHeight); Pump(25); } bool shut = f.ActualHeight == 0 && f.Child.Visibility == Visibility.Collapsed; f.IsOpen = true; Pump(400); w.Close(); MainWindow.TestMode = true;
            int between = h.Count(x => x > 1 && x < 199); if (SystemParameters.ClientAreaAnimation) Ok(shut && f.ActualHeight == 200 && between >= 2, "folding moves smoothly: " + string.Join(" ", h.Select(x => x.ToString("0")))); else Ok(shut && f.ActualHeight == 200, "folding without motion, as set in Windows");
        }
        static void BiosTests()
        {
            // A made-up table: 2 modules of 4 slots, one of them larger than the old size field, text placeholders, a date
            List<byte> t = new List<byte>(); Action<byte[], string[]> add = (d, s) => { d[1] = (byte)d.Length; t.AddRange(d); foreach (string x in s) { t.AddRange(Encoding.UTF8.GetBytes(x)); t.Add(0); } t.Add(0); if (s.Length == 0) t.Add(0); };
            byte[] fw = new byte[26]; fw[4] = 1; fw[5] = 2; fw[8] = 3; add(fw, new string[] { "Maker", "1.23", "01/02/2025" });
            byte[] mb = new byte[15]; mb[0] = 2; mb[4] = 1; mb[5] = 2; mb[6] = 3; mb[7] = 4; add(mb, new string[] { "Maker", "Board", "Default string", "To Be Filled By O.E.M." });
            byte[] ar = new byte[23]; ar[0] = 16; ar[5] = 3; ar[10] = 8; ar[13] = 4; add(ar, new string[0]);
            byte[] m1 = new byte[92]; m1[0] = 17; m1[12] = 0xFF; m1[13] = 0x7F; BitConverter.GetBytes(48 * 1024).CopyTo(m1, 28); m1[18] = 34; BitConverter.GetBytes((ushort)6400).CopyTo(m1, 21); BitConverter.GetBytes((ushort)6000).CopyTo(m1, 32); m1[27] = 2; BitConverter.GetBytes((ushort)1100).CopyTo(m1, 38); m1[16] = 1; m1[26] = 2; add(m1, new string[] { "DIMM1", "PART-1" });
            byte[] m2 = new byte[40]; m2[0] = 17; m2[16] = 1; add(m2, new string[] { "DIMM2" }); byte[] m3 = new byte[40]; m3[0] = 17; BitConverter.GetBytes((ushort)16384).CopyTo(m3, 12); m3[18] = 35; add(m3, new string[0]); add(new byte[] { 127, 4, 0, 0 }, new string[0]);
            byte[] all = new byte[] { 0, 3, 6, 0 }.Concat(BitConverter.GetBytes(t.Count)).Concat(t).ToArray(); Bios b = Bios.Parse(all); List<Bios.Module> m = b.Modules();
            Ok(b.All.Count == 7 && b.Date == "02.01.2025" && b.First(2).Str(5) == "Board" && b.First(2).Str(6) == "" && b.First(2).Str(7) == "", "bios table: text, exact date, placeholders left out");
            Ok(m.Count == 2 && m[0].Size == 48L << 30 && m[0].Type == "DDR5" && m[0].Rated == 6400 && m[0].Speed == 6000 && m[0].Volts == 1.1 && m[0].Ranks == 2 && m[1].Size == 16L << 30 && m[1].Type == "LPDDR5" && b.Slots == 4 && b.MaxMemory == 128L << 30, "bios table: memory modules, empty slot, speeds");
            for (int cutAt = 8; cutAt < all.Length; cutAt += 7) { byte[] part = all.Take(cutAt).ToArray(); if (part.Length > 8) Bios.Parse(part).Modules(); } Ok(true, "bios table: damaged tables do not crash");
            Bios real = Bios.Read(); if (real == null) { Note("this PC gives no bios table"); return; }
            List<ManagementObject> w = new ManagementObjectSearcher("SELECT Capacity,ConfiguredClockSpeed,SMBIOSMemoryType FROM Win32_PhysicalMemory").Get().Cast<ManagementObject>().ToList(); List<Bios.Module> rm = real.Modules(); if (!Ci) Ok(rm.Count == w.Count && rm.Sum(x => x.Size) == w.Sum(x => Convert.ToInt64(x["Capacity"])) && rm[0].Speed == Convert.ToInt32(w[0]["ConfiguredClockSpeed"]), "bios on this PC agrees with Windows: " + rm.Count + " modules, " + Util.Size(rm.Sum(x => x.Size)) + " " + rm[0].Type + " " + rm[0].Speed);
            string cpu; double mhz = SysInfo.BaseMhz(out cpu); if (!Ci) for (int i = 0; i < 6; i++) { double x, y; Proof.Clock(mhz, out x, out y); Console.WriteLine("     clock: timed " + x.ToString("0") + ", Windows " + y.ToString("0") + ", " + ((y / x - 1) * 100).ToString("0.0") + "% " + Proof.Error); }
            List<Row> rows = new List<Row>(); SysInfo.Checks(rows); foreach (Row r in rows) Console.WriteLine("     check: " + r.Key + " = " + r.Value); if (!Ci) Ok(rows.Count == 8 && Bios.Socket(0x40) == "LGA1700" && Bios.Socket(0xFE) == "" && !rows.Any(r => r.Value.Contains("FARKLI") || r.Value.Contains("DIFFERENT")), "accuracy check finds no difference on this PC");
        }
        static void HealthTests()
        {
            // ---- memory, screen, drives
            Func<int, int, string, Bios.Module> m = (rated, now, part) => new Bios.Module { Size = 16L << 30, Type = "DDR4", Rated = rated, Speed = now, Part = part };
            Ok(Doctor.Printed("F4-3200C16-16GVK") == 3200 && Doctor.Printed("KF432C16BB/16") == 3200 && Doctor.Printed("CMK16GX4M2B3600C18") == 3600 && Doctor.Printed("KF560C36-16") == 6000 && Doctor.Printed("M378A1K43DB2-CTD") == 0 && Doctor.Printed("CT8G4DFS832A") == 0 && Doctor.Printed(null) == 0, "problem finder: speed from the part number, never guessed");
            Ok(Doctor.RamSpeed(new List<Bios.Module> { m(2133, 2133, "F4-3200C16-16GVK") }).Level == 2 && Doctor.RamSpeed(new List<Bios.Module> { m(3200, 3200, "F4-3200C16-16GVK") }).Level == 0 && Doctor.RamSpeed(new List<Bios.Module> { m(2666, 2666, "X") }).Level == 0 && Doctor.RamSpeed(new List<Bios.Module>()) == null, "problem finder: XMP off");
            Ok(Doctor.RamCount(new List<Bios.Module> { m(1, 1, "") }, 4).Level == 2 && Doctor.RamCount(new List<Bios.Module> { m(1, 1, "") }, 1).Level == 0 && Doctor.RamCount(new List<Bios.Module> { m(1, 1, ""), m(1, 1, "") }, 4).Level == 0, "problem finder: single module only if there is another slot");
            Ok(Doctor.Hz("S", 60, 144).Level == 2 && Doctor.Hz("S", 143, 144).Level == 0 && Doctor.Space("C:", 30, 100) == null && Doctor.Space("C:", 7, 100).Level == 2 && Doctor.Space("C:", 3, 100).Level == 3, "problem finder: refresh rate and drive space");
            // ---- crashes
            DateTime d = new DateTime(2026, 5, 1, 12, 0, 0); Ok(Crashes.GroupOf(0x116) == "gpu" && Crashes.GroupOf(0x1000007E) == "drv" && Crashes.GroupOf(0x1A) == "mem" && Crashes.GroupOf(0x124) == "hw" && Crashes.GroupOf(0xC000021A) == "sys" && Crashes.GroupOf(0xABCDE) == "other" && Crashes.Blue(d, 0x116).Detail == "0x116 VIDEO_TDR_FAILURE", "crashes: stop codes");
            List<CrashItem> c = Crashes.Merge(new List<CrashItem> { Crashes.Blue(d, 0x1A), Crashes.Blue(d.AddMinutes(1), 0x1A), Crashes.Other(d.AddMinutes(2), "power", ""), Crashes.Other(d.AddDays(1), "power", ""), Crashes.Other(d.AddDays(2), "hwfix", ""), Crashes.Other(d.AddDays(2).AddHours(1), "hwfix", ""), Crashes.Other(d.AddDays(3), "hwfix", "") }); Ok(c.Count == 3 && c.First(x => x.Kind == "blue").Count == 1 && c.First(x => x.Kind == "power").Count == 1 && c.First(x => x.Kind == "hwfix").Title.EndsWith("×3") && c.First(x => x.Kind == "hwfix").Since(d.AddDays(2.5)) == 1, "crashes: the same crash is listed once, equal ones together");
            Ok(Crashes.App("Game.exe", new List<string> { "atidxx64.dll", "atidxx64.dll", "ntdll.dll" }, d, 3).Todo == L.T("ct_do_gpu") && Crashes.App("Game.exe", new List<string> { "game.exe" }, d, 3).Why == L.T("cw_appself"), "crashes: programs");
            // ---- temperature history
            string was = Settings.Dir; Settings.Dir = Path.Combine(Path.GetTempPath(), "khubheat_" + Guid.NewGuid().ToString("N")); try
            {
                DateTime t = DateTime.UtcNow.Date.AddDays(-2).AddHours(10).AddMinutes(1); TempLog.Add(new TempPoint { At = t, Gpu = 50, GpuLoad = 10 }); TempLog.Add(new TempPoint { At = t.AddMinutes(4), Gpu = 70, GpuLoad = 90 }); TempLog.Add(new TempPoint { At = t.AddMinutes(12), Gpu = 60, Cpu = 40 }); TempLog.Add(new TempPoint { At = t }); TempLog.Flush(); List<TempPoint> r = TempLog.Read();
                Ok(r.Count == 2 && r[0].At == t.AddMinutes(-1) && r[0].Gpu == 60 && r[0].GpuMax == 70 && double.IsNaN(r[0].Cpu) && r[1].Cpu == 40, "temperature history: ten minutes become one line");
            }
            finally { if (Directory.Exists(Settings.Dir)) Directory.Delete(Settings.Dir, true); Settings.Dir = was; }
            DateTime n = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc); Func<double, double, List<TempPoint>> weeks = (then, now) => Enumerable.Range(0, 20).Select(i => new TempPoint { At = n.AddDays(-25).AddHours(i), Gpu = then, GpuLoad = 90 }).Concat(Enumerable.Range(0, 20).Select(i => new TempPoint { At = n.AddDays(-3).AddHours(i), Gpu = now, GpuLoad = 90 })).ToList();
            Ok(TempLog.Trend(weeks(62, 71), n) != null && TempLog.Trend(weeks(62, 65), n) == null && TempLog.Trend(weeks(62, 71).Take(22).ToList(), n) == null && TempLog.Trend(weeks(62, 71).Select(x => new TempPoint { At = x.At, Gpu = x.Gpu, GpuLoad = 5 }).ToList(), n) == null, "temperature history: warns only at the same load and with enough data");
            foreach (string s in new string[] { "57", "101", "–" }) using (System.Drawing.Bitmap b = TrayTemp.Draw(s, 57, false)) { int ink = 0, edge = 0; for (int x = 0; x < 32; x++) for (int y = 0; y < 32; y++) if (b.GetPixel(x, y).A > 80) { ink++; if (x == 0 || x == 31 || y == 0 || y == 31) edge++; } if (ReportCopy != null) b.Save(ReportCopy + s + ".png"); if (ink < 10 || edge > 4) Ok(false, "tray number does not fit: " + s + " " + ink + " " + edge); } Ok(true, "tray numbers fit the icon");
            List<CrashItem> real; List<Finding> f = Doctor.Run(delegate { }, out real); foreach (Finding x in f) Console.WriteLine("     doctor " + x.Level + ": " + x.Title + " = " + x.Text); foreach (CrashItem x in real) Console.WriteLine("     crash: " + x.WhenText + " " + x.Title + " " + x.Detail); Ok(f.Count >= 10 && f.All(x => x.Title[0] != '[' && x.Text[0] != '['), "problem finder on this PC: " + f.Count + " checks");
        }
        static void GameTests()
        {
            FrameLog l = new FrameLog(); double t = 100; for (int i = 0; i < 12000; i++) { t += i % 1000 == 500 ? 0.08 : 1 / 120.0; l.Add(t); if (i == 6000) t += 30; } // a loading pause in the middle
            Ok(Math.Abs(l.Avg - 119) < 1.5 && l.Low(0.01) > 55 && l.Low(0.01) < 75 && l.Stutters == 12 && l.Seconds < 103, "game report: average " + l.Avg.ToString("0.0") + ", 1% low " + l.Low(0.01).ToString("0.0") + ", " + l.Stutters + " stutters, pause left out");
            Func<double, double, double, double, double, List<HwSample>> s = (gpu, cpu, top, ram, vram) => Enumerable.Range(0, 5).Select(i => new HwSample { GpuLoad = gpu, CpuLoad = cpu, CpuTop = top, RamLoad = ram, VramLoad = vram, GpuTemp = 60 }).ToList();
            Ok(Limit.Find(s(98, 40, 70, 60, 60), 90, 80, 144) == "gpu" && Limit.Find(s(60, 50, 98, 60, 60), 90, 60, 144) == "cpu" && Limit.Find(s(55, 30, 60, 60, 60), 60, 58, 144) == "cap" && Limit.Find(s(60, 30, 60, 60, 60), 141, 130, 144) == "cap" && Limit.Find(s(98, 40, 70, 60, 98), 60, 40, 144) == "vram" && Limit.Find(s(70, 40, 70, 97, 60), 70, 40, 144) == "ram" && Limit.Find(s(60, 30, 50, 50, 50), 0, 0, 144) == "none" && Limit.Find(new List<HwSample>(), 60, 50, 60) == "none", "what slows me down: every case");
            List<HwSample> hot = s(98, 40, 70, 60, 60); foreach (HwSample x in hot) x.CpuTemp = 99; Ok(Limit.Find(hot, 90, 80, 144) == "heat", "what slows me down: heat comes first");
            GameRun r = new GameRun { When = new DateTime(2026, 5, 1, 20, 0, 0), Seconds = 4000, Name = "A\tB", Exe = "a.exe", Avg = 118.4, Low = 80, Low01 = 50, Stutters = 7, GpuTemp = 71, Hot = 84, GpuLoad = 95 }; r.Limits["gpu"] = 80; r.Limits["cpu"] = 20; GameRun b = GameRun.Parse(r.Line()); Ok(b.Name == "A B" && b.Avg == 118.4 && b.Stutters == 7 && b.Main == "gpu" && b.CpuText == "—" && GameRun.Parse("x") == null, "game report: saved and read");
            GameRun old = new GameRun { When = r.When.AddDays(-1), Exe = "a.exe", Avg = 100 }, other = new GameRun { When = r.When.AddHours(-1), Exe = "b.exe", Avg = 10 }; List<GameRun> all = GameRun.Link(new GameRun[] { old, r, other }); Ok(all[0] == r && r.Before == old && r.Change.Contains("18") && old.Change == "", "game report: compared with the last time of the same game");
            Ok(GameWatch.IsGame(@"D:\SteamLibrary\steamapps\common\X\x.exe", false, 40) && !GameWatch.IsGame(@"D:\SteamLibrary\steamapps\common\X\x.exe", false, 2) && GameWatch.IsGame(@"D:\Oyun\x.exe", true, 60) && !GameWatch.IsGame(@"D:\Oyun\x.exe", false, 60) && !GameWatch.IsGame(@"C:\Program Files\Google\Chrome\Application\chrome.exe", true, 80) && !GameWatch.IsGame(@"C:\Windows\explorer.exe", true, 80) && !GameWatch.IsGame(@"D:\SteamLibrary\steamapps\common\wallpaper_engine\wallpaper64.exe", true, 80), "games are told from films, browsers and wallpapers");
            Guid plan = GamePower.Active(); Ok(plan != Guid.Empty && GamePower.Has(plan), "power plan can be read"); Note("power plan " + plan + ", high performance plan here: " + GamePower.Has(GamePower.High)); if (Ci) { Settings.Set("gm_back", ""); bool on = GamePower.Begin(); Guid mid = GamePower.Active(); GamePower.End(); Ok(GamePower.Active() == plan, "game mode: plan raised (" + on + ", " + mid + ") and restored"); }
        }
        static void TempParts()
        {
            System.Reflection.Assembly a = typeof(CpuTemp).Assembly; using (Stream s = a.GetManifestResourceStream("PawnIO_setup.exe")) using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create()) Ok(s != null && BitConverter.ToString(h.ComputeHash(s)).Replace("-", "") == "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032", "temperature driver is inside Khub and unchanged");
            Ok(CpuTemp.Module(true).Length > 1000 && CpuTemp.Module(false).Length > 1000, "temperature modules are inside Khub");
        }
        static void TempTest()
        {
            Note("driver " + CpuTemp.DriverInstalled + ", admin " + App.Admin); if (Ci && App.Admin) { CpuTemp.Install(); Ok(CpuTemp.DriverInstalled, "driver installed by Khub itself"); } if (!App.Admin || !CpuTemp.DriverInstalled) return;
            List<double> t = CpuTemp.Read(); Note("active " + CpuTemp.Active + ", error " + CpuTemp.Error + ", values " + string.Join(" ", t)); Ok(CpuTemp.Active, "driver opened and module loaded"); if (Ci) Ok(t.Count == 0, "virtual machine without a sensor gives no temperature");
        }
        static void BenchTests()
        {
            System.Drawing.Rectangle ra = new System.Drawing.Rectangle(0, 0, 1920, 1080), rb = new System.Drawing.Rectangle(1920, 0, 1920, 1080); System.Drawing.Rectangle[] two = { ra, rb }, single = { ra };
            Ok(GameOverlay.ScreenFor(0, ra, ra, two) == ra && GameOverlay.ScreenFor(1, rb, ra, two) == rb && GameOverlay.ScreenFor(2, ra, ra, two) == rb && GameOverlay.ScreenFor(2, rb, ra, two) == rb && GameOverlay.ScreenFor(2, ra, ra, single) == ra, "overlay: stays on the game's screen unless another one is chosen");
            bool taken = true; int acts = 0; Borderless fr = new Borderless(); fr.Taken = () => taken; fr.Act = (gw, gb) => acts++; IntPtr g1 = new IntPtr(5); for (double t = 0; t < 1.4; t += 0.2) fr.Look(g1, ra, t); int a0 = acts; for (double t = 1.4; t < 60; t += 0.2) fr.Look(g1, ra, t); int a1 = acts;
            taken = false; fr.Look(new IntPtr(6), ra, 61); fr.Look(new IntPtr(6), ra, 90); Ok(a0 == 0 && a1 == 2 && acts == 2, "borderless: waits, tries a game twice at most, leaves windowed games alone");
            FrameStats s = new FrameStats(); for (int i = 0; i < 1200; i++) s.Add(i / 120.0 + (i % 100 == 50 ? 0.02 : 0)); FrameView fv = s.Read(); double f = fv.Fps, low = fv.Low; Ok(fv.Low01 <= low && Math.Abs(fv.Avg - 120) < 2 && fv.Rate.Length > 40, "fps math: average, 0.1% low and history"); Ok(Math.Abs(f - 120) < 6 && low > 30 && low < 40, "fps math: 120 FPS with stutters -> " + f.ToString("0") + " / 1% low " + low.ToString("0"));
            BenchResult r = new BenchResult { When = new DateTime(2026, 1, 2, 3, 4, 5), Single = 100.5, Multi = 900, Fps = 200, Low = 150, Gpu = "x\ty" }; r.Save(); BenchResult b = BenchResult.All()[0]; Ok(b.Single == 100.5 && b.CpuScore == 2202 && b.GpuScore == 10000 && b.Gpu == "x y", "benchmark result saved and read"); File.Delete(Path.Combine(Settings.Dir, "bench.txt"));
            using (ManualResetEvent stop = new ManualResetEvent(false)) { double one = Bench.Cpu(1, 700, stop), all = Bench.Cpu(Environment.ProcessorCount, 700, stop); Ok(one > 5 && all > one * 0.9, "cpu benchmark: one core " + one.ToString("0") + ", all " + all.ToString("0")); }
        }
        /// Needs administrator rights: counts the frames of a program that presents at a known rate.
        /// Downloads one catalog package for a device, checks its signature and contents, and deletes it. Installs nothing.
        static void CatCheck(string hw, string dir)
        {
            Directory.CreateDirectory(dir); CatalogHit best = null;
            try
            {
                foreach (string q in Catalog.Queries(hw)) { using (System.Net.WebClient w = new System.Net.WebClient { Encoding = Encoding.UTF8 }) best = Catalog.Best(Catalog.Read(w.DownloadString("https://www.catalog.update.microsoft.com/Search.aspx?q=" + Uri.EscapeDataString(q))), Environment.OSVersion.Version.Build); if (best != null) break; }
                Ok(best != null, "catalog has a package: " + (best == null ? "none" : best.Title + " " + best.Version + " " + best.Size)); if (best == null) return;
                string link = Catalog.LinkOf(best.Id), cab = Path.Combine(dir, "p.cab"); using (System.Net.WebClient w = new System.Net.WebClient()) w.DownloadFile(link, cab);
                Note("downloaded " + new FileInfo(cab).Length + " bytes from " + new Uri(link).Host); Ok(GpuDriver.Signed(cab, "Microsoft"), "package signed by Microsoft");
                string ex = Path.Combine(dir, "x"); Directory.CreateDirectory(ex);
                using (Process p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "expand.exe"), "\"" + cab + "\" -F:* \"" + ex + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) { p.StandardOutput.ReadToEnd(); p.WaitForExit(); }
                string[] infs = Directory.GetFiles(ex, "*.inf", SearchOption.AllDirectories); Note("inside: " + string.Join(", ", infs.Select(Path.GetFileName)) + " · " + Directory.GetFiles(ex, "*", SearchOption.AllDirectories).Length + " files");
                string chip = Catalog.Queries(hw).Last().Split('\\').Last(); Ok(infs.Any(x => File.ReadAllText(x).IndexOf(chip, StringComparison.OrdinalIgnoreCase) >= 0), "package unpacks and names this device (" + chip + ")");
            }
            finally { Directory.Delete(dir, true); }
        }
        /// Sets the card fan to a fixed speed for a few seconds and always puts the card's own settings back
        static void FanTry()
        {
            Func<double> rpm = () => { SensorHub.Fast(new HwSample(), true); return SensorHub.GpuFan; };
            int caps; List<AmdFan.Feature> before = AmdFan.Read(out caps); if (!AmdFan.Can(before)) { Note("no AMD fan curve here"); return; }
            Note("fan before " + rpm() + " RPM");
            try
            {
                bool set = AmdFan.Apply(FanCurve.Fixed(70)); Note("set to 70%: " + set);
                for (int i = 0; i < 6; i++) { Thread.Sleep(1000); Note("  " + (i + 1) + " s: " + rpm() + " RPM"); }
                FanCurve now = AmdFan.Current(); Ok(set && now != null && now.Speed.All(x => x == 70), "fan curve written: " + (now == null ? "none" : string.Join(" ", now.Speed)));
            }
            finally
            {
                bool back = AmdFan.Auto(); Thread.Sleep(1500); List<AmdFan.Feature> after = AmdFan.Read(out caps);
                Ok(back && Enumerable.Range(15, 14).All(i => after[i].Now == before[i].Now), "fan back to the card's own settings: " + string.Join(" ", Enumerable.Range(19, 10).Select(i => after[i].Now)) + ", zero rpm " + after[15].Now);
                for (int i = 0; i < 4; i++) { Thread.Sleep(1000); Note("  after " + (i + 1) + " s: " + rpm() + " RPM"); }
            }
        }
        /// Uses the fan page like a person would: fixed speed, then automatic. The card's own settings always come back at the end.
        static void FanPage(string shots)
        {
            MainWindow.TestMode = true; MainWindow mw = Open("27"); int caps; List<AmdFan.Feature> before = AmdFan.Read(out caps);
            try
            {
                mw.Go(27); PumpUntil(() => ((FrameworkElement)mw.Window.FindName("FnBox")).Visibility == Visibility.Visible || ((FrameworkElement)mw.Window.FindName("FnNone")).Visibility == Visibility.Visible, 10000); Pump(2500);
                ((RadioButton)mw.Window.FindName("FnM_fixed")).IsChecked = true; Pump(5000); FanCurve now = AmdFan.Current(); Shot(mw.Window, shots + @"\fan.png");
                Ok(now != null && now.Speed.Take(4).All(x => x == 60) && now.Speed[4] == 100, "fan page: fixed 60% written to the card: " + (now == null ? "none" : string.Join(" ", now.Speed)) + ", fan " + ((TextBlock)mw.Window.FindName("FnSpeed")).Text);
                ((RadioButton)mw.Window.FindName("FnM_auto")).IsChecked = true; Pump(2500); List<AmdFan.Feature> after = AmdFan.Read(out caps);
                Ok(Enumerable.Range(15, 14).All(i => after[i].Now == before[i].Now), "fan page: automatic gives the card its own settings back");
            }
            finally { AmdFan.Auto(); mw.Window.Close(); }
        }
        static void FpsTest()
        {
            if (!App.Admin) { Console.WriteLine("     fps capture skipped: needs administrator rights"); return; }
            D3D.AllowSoftware = true; FpsMonitor m = new FpsMonitor(); Ok(m.Start(), "event session started, error " + m.Error); FrameLog whole = new FrameLog(); m.Watch(Process.GetCurrentProcess().Id, whole); GpuBench g = new GpuBench { Light = true }; double best = 0, low = 0, lag = 0, seen = 0; Thread t = new Thread(() => g.Run(new System.Drawing.Rectangle(0, 0, 640, 360), 6, false, null)); t.Start();
            int me = Process.GetCurrentProcess().Id; while (t.IsAlive) { Thread.Sleep(70); FrameView v = m.View(me); if (v.Fps > 0) { best = v.Avg; low = v.Low; if (seen == 0) seen = OverlayData.Time; double since = OverlayData.Time - seen; if (since > 1 && since < 3.5) lag = Math.Max(lag, OverlayData.Time - v.Times[v.Times.Length - 1]); } } Note("renderer: " + g.Gpu + ", own count " + g.Fps.ToString("0.0") + " FPS, captured " + best.ToString("0.0") + ", 1% low " + g.Low.ToString("0.0") + " / " + low.ToString("0.0") + ", events " + m.Events + " " + g.Error); m.Stop();
            Ok(g.Error == null && g.Fps > 0 && Math.Abs(best - g.Fps) < Math.Max(2, g.Fps * 0.25), "captured FPS matches the real one"); Note("game report of the same run: " + whole.Avg.ToString("0.0") + " FPS, 1% low " + whole.Low(0.01).ToString("0.0") + ", " + whole.Frames + " frames"); Ok(whole.Frames > 100 && Math.Abs(whole.Avg - g.Fps) < Math.Max(2, g.Fps * 0.25), "game report counts the same frames"); Note("newest frame was at most " + (lag * 1000).ToString("0") + " ms old"); Ok(lag > 0 && lag < 0.7, "frames arrive without delay"); Ok(!m.Running, "event session stopped");
        }
        static void PrefTests(string tmp)
        {
            History.Clear(); History.Add("clean", "a\tb\nc", ""); History.Add("test", "CPU", "!"); List<HistoryItem> h = History.Read(); Ok(h.Count == 2 && h[0].Type == "test" && h[1].Text == "a b · c", "history: order and separators"); for (int i = 0; i < 510; i++) History.Add("close", "x" + i, ""); Ok(History.Read().Count == 500, "history: capped at 500");
            StartItem it = new StartItem { Name = "KhubTest", Key = "KhubTest", Approved = @"Software\KhubTest", on = true }; it.On = false; HistoryItem u = History.Read()[0]; bool undone = History.Undo(u); using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\KhubTest")) Ok(u.UndoVis == "Visible" && undone && ((byte[])k.GetValue("KhubTest"))[0] == 2, "history: startup change undone"); Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\KhubTest"); History.Clear();
            string me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); string f = CrashLog.Write(new InvalidOperationException("boom " + me + @"\x.txt"), "test"); string c = File.ReadAllText(f); Ok(c.Contains("boom %USERPROFILE%") && !c.Contains(me) && CrashLog.Count == 1, "crash log: written without the user name");
            DateTime n = new DateTime(2026, 1, 10); Ok(MainWindow.Due("seen_x", n, 7) && !MainWindow.Due("seen_x", n.AddDays(6), 7) && MainWindow.Due("seen_x", n.AddDays(8), 7), "alerts: once a week");
            Settings.Set("theme", "light"); string x = Theme.Apply(App.Resource("MainWindow.xaml")); Ok(!x.Contains("#202020") && !x.Contains("#323232") && !x.Contains("#4CC2FF") && x.Contains("x:Key=\"Text\" Color=\"#1B1B1B\""), "light theme replaces the palette");
            foreach (ThemeChoice tc in Theme.All) { Settings.Set("theme", tc.Id); string tx = Theme.Apply(App.Resource("MainWindow.xaml")); bool good = tc.Colours.Length == 22 && tx.Contains("x:Key=\"Text\" Color=\"" + tc.Colours[6] + "\"") && tx.Contains("x:Key=\"Accent\" Color=\"" + tc.Accent + "\"") && tx.Contains("RadialGradientBrush Center=\"0,0\"") == tc.Round && tx.Contains("<LinearGradientBrush x:Key=\"AccentGrad\"") == tc.Round && tx.Contains("CornerRadius=\"16\" Margin=\"0,4,10,10\"") == tc.Round; Ok(good, "theme " + tc.Id + ": colours and shapes in place"); }
            Settings.Set("theme", "dark"); bool oldDark = Theme.Now.Id == "classic"; Settings.Set("theme", "nosuch"); bool odd = Theme.Now.Id == "classic"; Settings.Set("theme", "light"); Ok(oldDark && odd && Theme.Default == "classic" && Theme.Bar == 0xF3F3F3, "themes: opens in the classic look, also with the old setting");
            List<TodoItem> td = MainWindow.Todo(8, 0, new DriveCard[] { new DriveCard { Letter = "C:", Percent = 93, Sub = "s" }, new DriveCard { Letter = "D:", Percent = 40 } }, 378L << 20, 0), none = MainWindow.Todo(0, 0, new DriveCard[0], 1000, 0), fresh = MainWindow.Todo(-1, -1, new DriveCard[0], 0, 0);
            Ok(td.Count == 3 && td[0].Page == 9 && td[0].First && !td[1].First && td[1].Page == 7 && td[2].Page == 0 && none.Count == 1 && none[0].Button == null && fresh.Count == 2 && fresh[0].Page == 21, "overview: only what needs doing, most important first"); Settings.Set("theme", "dark");
            Report.Data d = new Report.Data { Tiles = SysInfo.Summary(), Sections = SysInfo.Quick(), Disks = SysInfo.Disks(), Sensors = new List<Sensor>(), Tests = new List<HistoryItem> { new HistoryItem { When = n, Type = "test", Text = "CPU <b> ok" } } }; string a = Report.Html(d, true), b = Report.Html(d, false);
            List<string> ips = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Where(i => i.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up && i.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback).SelectMany(i => i.GetIPProperties().UnicastAddresses.Select(y => y.Address.ToString()).Concat(new string[] { BitConverter.ToString(i.GetPhysicalAddress().GetAddressBytes()) })).Where(y => y.Length > 4).ToList();
            Ok(ips.Count > 0 && ips.All(y => !a.Contains(y)) && ips.All(y => b.Contains(y)) && !a.Contains(Environment.UserName) && !a.Contains(">" + Environment.MachineName + "<") && a.Contains("&lt;b&gt;"), "report: addresses and names hidden, text escaped");
            string pdf = Path.Combine(tmp, "r.pdf"); Report.Pdf(a, pdf); Ok(File.Exists(pdf) && new FileInfo(pdf).Length > 10000 && File.ReadAllText(pdf).StartsWith("%PDF"), "report: PDF created (" + new FileInfo(pdf).Length / 1024 + " KB)"); if (ReportCopy != null) { File.Copy(pdf, ReportCopy, true); File.WriteAllText(ReportCopy + ".html", a); }
        }
        static string ReportCopy;
        static void MacroFile(string tmp)
        {
            MacroEngine m = new MacroEngine(); m.Events.Add(new MacroEvent { T = 1.5, Type = Ev.Move, A = -5, B = 7 }); m.Events.Add(new MacroEvent { T = 20, Type = Ev.KeyDown, A = 65, B = 30 }); m.Duration = 50;
            string f = Path.Combine(tmp, "a.khub"); m.Save(f); MacroEngine n = new MacroEngine(); n.Load(f);
            Ok(n.Count == 2 && n.Events[0].A == -5 && n.Events[1].Type == Ev.KeyDown && n.Duration == 50, "macro save/open");
            File.WriteAllText(f, "broken"); bool threw = false; try { n.Load(f); } catch (InvalidDataException) { threw = true; } Ok(threw && n.Count == 2, "broken macro rejected");
        }

        static void Pump(int ms)
        {
            DispatcherFrame f = new DispatcherFrame(); DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f);
        }
        static bool PumpUntil(Func<bool> c, int ms) { Stopwatch s = Stopwatch.StartNew(); while (!c() && s.ElapsedMilliseconds < ms) Pump(50); return c(); }

        static void Ui(string shots)
        {
            App.LoadSettings(); L.Lang = 0; Settings.Set("theme", Environment.GetEnvironmentVariable("KHUB_THEME") ?? Theme.Default); new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            // Input tests use their own target window, so clicks only land there
            if (shots == null) { MacroTest(); ClickerTest(); return; }
            Directory.CreateDirectory(shots); FoldMotion(); MainWindow.TestMode = true; MainWindow mw = Open("11"); Pump(400);
            ListBox nv = (ListBox)mw.Window.FindName("Nav"); List<NavFold> folds = Find<NavFold>(nv).Where(f => f.IsVisible).ToList(); List<string> order = nv.Items.Cast<NavItem>().Select(n => n.Group).Distinct().ToList(); Ok(folds.Count == 5 && order[1] == L.T("g_sys") && order[2] == L.T("g_tests") && order[order.Count - 2] == L.T("g_clean") && order.Last() == L.T("g_extra") && nv.Items.Cast<NavItem>().Where(n => n.Group == L.T("g_extra")).Count() == 5, "menu: system and tests first, then clean and speed, the extras last");
            Ok(folds[0].IsChecked == true && folds[1].IsChecked == true && folds[2].IsChecked == false && folds[3].IsChecked == false && folds[4].IsChecked == false, "menu: tools, clean and extras start folded");
            ListBoxItem test = (ListBoxItem)nv.ItemContainerGenerator.ContainerFromIndex(7); bool was = test.IsVisible; folds[1].IsChecked = false; Pump(200); bool now = test.IsVisible; Shot(mw.Window, shots + @"\menu-folded.png"); mw.Go(13); Pump(200); Ok(was && !now && test.IsVisible && folds[1].IsChecked == true && folds[1].Holds, "menu: groups fold, and unfold for a page opened from elsewhere");
            double wide = test.ActualWidth; foreach (NavFold f in folds) f.IsChecked = true; Pump(150); double all4 = test.ActualWidth; foreach (NavFold f in folds) f.IsChecked = f == folds[1]; Pump(150); Ok(wide == all4 && test.ActualWidth == wide, "menu: nothing moves sideways when groups fold (" + wide + ")"); folds[0].IsChecked = true;
            mw.Go(11); mw.Go(13); mw.Go(6); mw.GoBack(); bool b1 = Shown(mw, 13); mw.GoBack(); bool b2 = Shown(mw, 11); mw.GoForward(); mw.GoForward(); bool b3 = Shown(mw, 6); mw.GoForward(); Ok(b1 && b2 && b3 && Shown(mw, 6), "mouse: back and forward walk through the pages"); mw.Go(13); mw.GoForward(); Ok(Shown(mw, 13), "mouse: opening a page ends forward");
            mw.Go(6); Pump(200); ScrollViewer rs = MainWindow.Scroller(mw.Window.FindName("KPos") as DependencyObject); mw.Go(17); Pump(300); rs = MainWindow.Scroller(mw.Window.FindName("OGraphs") as DependencyObject); if (rs != null) { mw.StartRoll(rs, new Point(0, 0)); mw.Roll(5); double still = rs.VerticalOffset; for (int i = 0; i < 12; i++) { mw.Roll(120); Pump(20); } double down = rs.VerticalOffset; mw.StopRoll(); mw.Roll(120); Pump(50); Ok(still == 0 && down > 60 && rs.VerticalOffset == down, "mouse: middle button scrolls and stops (" + down.ToString("0") + ")"); } else Ok(false, "mouse: nothing to scroll");
            mw.Go(11);
            Pump(1500); PumpUntil(() => ((Button)mw.Window.FindName("CScan")).IsEnabled, 25000); Pump(2500); Shot(mw.Window, shots + @"\home.png");
            mw.Go(0); ((ListBox)mw.Window.FindName("CList")).SelectedIndex = 0; Pump(400); Shot(mw.Window, shots + @"\clean.png");
            mw.Go(10); Pump(2500); Shot(mw.Window, shots + @"\speed.png"); ((RadioButton)mw.Window.FindName("QTab2")).IsChecked = true; Pump(400); Shot(mw.Window, shots + @"\startup.png");
            mw.Go(7); Pump(300); PumpUntil(() => ((ListView)mw.Window.FindName("XList")).ItemsSource != null, 25000); Console.WriteLine("     map: " + ((TextBlock)mw.Window.FindName("XInfo")).Text); Pump(400); Shot(mw.Window, shots + @"\map.png");
            mw.Go(1); Pump(400); Shot(mw.Window, shots + @"\large.png");
            mw.Go(2); Pump(1000); PumpUntil(() => ((TextBlock)mw.Window.FindName("AInfo")).Text.Contains("toplam"), 25000); Pump(400); Shot(mw.Window, shots + @"\apps.png");
            mw.Go(3); PumpUntil(() => ((Button)mw.Window.FindName("SCopy")).IsEnabled, 30000); Pump(1500); Shot(mw.Window, shots + @"\system.png"); ((ScrollViewer)mw.Window.FindName("SScroll")).ScrollToVerticalOffset(760); Pump(300); Shot(mw.Window, shots + @"\system-2.png"); foreach (Section sc in ((ItemsControl)mw.Window.FindName("SList")).Items) sc.Open = sc.Title == L.T("s_check"); ((ScrollViewer)mw.Window.FindName("SScroll")).ScrollToVerticalOffset(700); Pump(300); Shot(mw.Window, shots + @"\system-check.png"); Section ck = ((ItemsControl)mw.Window.FindName("SList")).Items.Cast<Section>().First(x => x.Title == L.T("s_check")); Ok(ck.All.Count == 8, "accuracy check in the app has every line: " + ck.All.Count);
            List<Section> all = ((ItemsControl)mw.Window.FindName("SList")).Items.Cast<Section>().ToList(); Ok(all.Count >= 12, "system info section count " + all.Count);
            TextBox q = (TextBox)mw.Window.FindName("SSearch"); q.Text = "BIOS"; int hits = all.Count(s => s.Rows.Count > 0); q.Text = ""; Ok(hits > 0 && hits < all.Count && all.All(s => s.Rows.Count == s.All.Count), "system search filters and restores");
            mw.Go(4); Pump(300); PumpUntil(() => ((Button)mw.Window.FindName("DRefresh")).IsEnabled, 30000); Pump(400); Shot(mw.Window, shots + @"\disk.png");
            mw.Go(9); Pump(500); PumpUntil(() => ((Button)mw.Window.FindName("GScan")).IsEnabled, 45000); Console.WriteLine("     drivers: " + ((TextBlock)mw.Window.FindName("GInfo")).Text); Pump(300); Shot(mw.Window, shots + @"\drivers.png");
            mw.Go(8); Pump(500); Shot(mw.Window, shots + @"\sound.png"); mw.Go(5); Pump(400); Shot(mw.Window, shots + @"\macro.png"); mw.Go(6); Pump(400); Shot(mw.Window, shots + @"\clicker.png");
            mw.Go(12); Pump(4500); Shot(mw.Window, shots + @"\sensors.png"); ListView nl = (ListView)mw.Window.FindName("NList"); List<Sensor> ss = nl.Items.Cast<Sensor>().ToList(); Ok(ss.Count > 12 && ss.All(s => !s.IsThread), "sensor count " + ss.Count); Ok(ss.All(s => !string.IsNullOrEmpty(s.Note)), "every sensor is explained " + string.Join(", ", ss.Where(s => string.IsNullOrEmpty(s.Note)).Select(s => s.Group + "/" + s.Name)));
            ListBox nt = (ListBox)mw.Window.FindName("NThreads"); Ok(nt.Items.Count == Environment.ProcessorCount && !nt.IsVisible, "threads are folded: " + nt.Items.Count); ItemsControl nc = (ItemsControl)mw.Window.FindName("NCores"); Ok(nc.IsVisible && ((FrameworkElement)mw.Window.FindName("NThreadCard")).Parent is Slot && nc.Items.Count == CpuMap.Cores(Environment.ProcessorCount).Count && nc.Items.Cast<CoreTile>().Sum(c => c.Threads.Count) == Environment.ProcessorCount && nc.ActualHeight < 160, "cores are visible inside the processor group: " + nc.Items.Count + ", height " + nc.ActualHeight); ((System.Windows.Controls.Primitives.ToggleButton)mw.Window.FindName("NThreadOpen")).IsChecked = true; nt.SelectedIndex = 0; Pump(300); Ok(nt.IsVisible && ((FrameworkElement)mw.Window.FindName("NGraphCard")).IsVisible, "threads unfold and show a graph"); Shot(mw.Window, shots + @"\sensors-threads.png");
            nt.SelectedItem = null; ((System.Windows.Controls.Primitives.ToggleButton)mw.Window.FindName("NThreadOpen")).IsChecked = false; ((ScrollViewer)mw.Window.FindName("NScroll")).ScrollToVerticalOffset(420); Pump(300); Shot(mw.Window, shots + @"\sensors-2.png");
            Border nh = (Border)mw.Window.FindName("NHead"); Ok(nh.IsVisible, "column titles stay in view while scrolling"); ((ScrollViewer)mw.Window.FindName("NScroll")).ScrollToVerticalOffset(0); Pump(200); Ok(!nh.IsVisible, "no second column titles at the top"); Ok(ss.All(s => !SensorHub.IsDisk(s.Group)) && ss.Where(s => s.Unit == "MHz").All(s => s.Title != s.Name || s.Name.Contains("VRAM")), "disks are not on the sensors page, clocks say whose they are");
            mw.Go(4); Pump(300); ItemsControl dv = (ItemsControl)mw.Window.FindName("DLive"); Ok(!dv.IsVisible, "live disk values start folded"); ((System.Windows.Controls.Primitives.ToggleButton)mw.Window.FindName("DLiveOpen")).IsChecked = true; Pump(1500); Ok(dv.IsVisible && dv.Items.Count >= 3, "live disk values: " + dv.Items.Count); Shot(mw.Window, shots + @"\disk-live.png"); mw.Go(12);
            Spark sp = Find<Spark>((ItemsControl)mw.Window.FindName("NLive")).First(); int many = sp.Values.Length, at = Spark.Nearest(many, sp.ActualWidth, sp.ActualWidth); string shown = sp.TextAt(at), real = ((LiveValue)((ItemsControl)mw.Window.FindName("NLive")).Items[0]).Main; sp.Hover(sp.ActualWidth); Pump(100); Ok(at == many - 1 && shown == real, "graph shows the value under the mouse: " + shown + " = " + real); Ok(Spark.Nearest(60, 0, 590) == 0 && Spark.Nearest(60, 300, 590) == 30 && Spark.Nearest(10, 5, 590) == -1, "graph: nearest value"); sp.Hover(-1);
            nl.SelectedIndex = 0; mw.graphX = 60; mw.DrawGraph(); Pump(200); Ok(((Canvas)mw.Window.FindName("NGraph")).Children.OfType<System.Windows.Shapes.Ellipse>().Count() == 1, "sensor graph marks the value under the mouse"); FrameworkElement bub = Bubble.Build(mw.Window, "%43"); bub.Measure(new Size(300, 100)); bub.Arrange(new Rect(bub.DesiredSize)); RenderTargetBitmap bb = new RenderTargetBitmap(80, 40, 96, 96, PixelFormats.Pbgra32); bb.Render(bub); using (FileStream fs = File.Create(shots + @"\bubble.png")) { PngBitmapEncoder en = new PngBitmapEncoder(); en.Frames.Add(BitmapFrame.Create(bb)); en.Save(fs); } Shot(mw.Window, shots + @"\graph-hover.png"); mw.graphX = -1; nl.SelectedIndex = -1;
            Sensor vt = ss.FirstOrDefault(x => x.Id == "g_memtemp"), vr = ss.FirstOrDefault(x => x.Id == "g_vrm"), ed = ss.FirstOrDefault(x => x.Id == "g_temp"); if (!Ci && SensorHub.GpuHot > 0) Ok(vt != null && vt.Value > 15 && vt.Value < 110 && Math.Abs(vt.Value - ed.Value) < 30 && vr != null, "video memory temperature: " + (vt == null ? "missing" : vt.Now) + ", VRM " + (vr == null ? "missing" : vr.Now) + ", chip " + ed.Now);
            foreach (LiveValue lv in ((ItemsControl)mw.Window.FindName("NLive")).Items) Console.WriteLine("     live: " + lv.Title + " = " + lv.Main + " | " + lv.Sub);
            foreach (Tile tl in ((ItemsControl)mw.Window.FindName("STiles")).Items) if (tl.Title == L.T("s_os") || tl.Title == L.T("s_board")) Console.WriteLine("     tile: " + tl.Title + " = " + tl.Sub.Replace("\n", " / "));
            foreach (Sensor s in ss.Where(x => !x.Name.StartsWith("İş par"))) Console.WriteLine("     " + s.Group + " | " + s.Name + " = " + s.Now); Ok(ss.All(s => s.Unit != "%" || s.Value >= -0.01 && s.Value <= 130), "sensor percentages plausible");
            mw.Go(13); Pump(1500); Shot(mw.Window, shots + @"\stress.png"); Ok(((FrameworkElement)mw.Window.FindName("TCores")).IsVisible && ((FrameworkElement)mw.Window.FindName("TCoreCard")).Parent is Slot, "cores are visible in the CPU stress test"); mw.Go(14); Pump(400); Shot(mw.Window, shots + @"\display.png"); mw.Go(15); Pump(600); InputPage(mw, shots); mw.Go(16); Pump(400); Shot(mw.Window, shots + @"\settings.png"); ((RadioButton)mw.Window.FindName("PTab3")).IsChecked = true; Pump(300); Shot(mw.Window, shots + @"\about.png"); FeedbackPage(mw, shots); MatsPage(mw, shots); mw.Go(18); Pump(300); Shot(mw.Window, shots + @"\bench.png"); mw.ToggleOverlay(); GameOverlay ov = mw.Overlay; Pump(2000); TimeSpan c0 = Process.GetCurrentProcess().TotalProcessorTime; int f0 = ov.Frames, n0 = ov.Numbers; Pump(4000); double cost = (Process.GetCurrentProcess().TotalProcessorTime - c0).TotalMilliseconds / 40; Note("overlay: " + (ov.Frames - f0) / 4.0 + " pictures and " + (ov.Numbers - n0) / 4.0 + " number updates a second, " + ov.Samples + " samples, " + ov.Values + " values, " + ov.Width + "x" + ov.Height + ", " + cost.ToString("0.0") + "% of one core"); Ok(ov.Frames - f0 > 60 && ov.Numbers - n0 >= 14 && ov.Samples > 10 && ov.Values >= 6 && ov.Height > 200, "detailed overlay runs smoothly"); ComboBox om = (ComboBox)mw.Window.FindName("OMode"); om.SelectedIndex = 1; Pump(600); Ok(ov.Height > 60 && ov.Height < 220, "simple overlay is small: " + ov.Height); om.SelectedIndex = 0; mw.ToggleOverlay(); Ok(mw.Overlay == null, "overlay closes"); mw.Go(17); Pump(400); Shot(mw.Window, shots + @"\overlay.png"); mw.Go(20); Pump(300); Shot(mw.Window, shots + @"\net.png"); mw.Go(1); ((RadioButton)mw.Window.FindName("LTab2")).IsChecked = true; Pump(300); Shot(mw.Window, shots + @"\dup.png");
            mw.Go(21); Pump(500); PumpUntil(() => ((Button)mw.Window.FindName("JScan")).IsEnabled, 40000); Pump(300); Shot(mw.Window, shots + @"\doctor.png"); Ok(((ItemsControl)mw.Window.FindName("JGood")).Items.Count + ((ItemsControl)mw.Window.FindName("JList")).Items.Count >= 10, "problem finder page: " + ((TextBlock)mw.Window.FindName("JInfo")).Text); mw.Go(22); Pump(300); Shot(mw.Window, shots + @"\games.png"); mw.Go(23); Pump(300); Shot(mw.Window, shots + @"\history.png");
            mw.Go(24); Pump(2500); Shot(mw.Window, shots + @"\case.png"); CaseView cv = Find<CaseView>(mw.Window).FirstOrDefault(); Ok(cv != null && cv.Parts.Count >= 7 && cv.Project(cv.Parts["gpu"].Label) != null, "3D case: parts built and placed on screen");
            { CaseView lap = new CaseView { Laptop = true }; Window lw = new Window { Left = -5000, WindowStartupLocation = WindowStartupLocation.Manual, ShowInTaskbar = false, ShowActivated = false, Width = 900, Height = 700, Content = new Border { Background = new SolidColorBrush(Color.FromRgb(14, 16, 21)), Child = lap } }; lap.Build(); foreach (string id in new string[] { "cpu", "gpu", "battery" }) lap.Parts[id].Name = id; lap.Show("cpu", 72); lap.Show("gpu", 81); lap.Paint("battery", CaseView.Wear(73)); lw.Show(); Pump(1500); lap.Labels(); Pump(200); Shot(lw, shots + @"\\case-laptop.png"); Ok(lap.Parts.ContainsKey("battery") && !lap.Parts.ContainsKey("psu") && lap.Project(lap.Parts["battery"].Label) != null, "3D case: a laptop gets a laptop with a battery and no power supply"); lw.Close(); }
            mw.Go(25); Pump(300); Shot(mw.Window, shots + @"\phone.png"); mw.Go(26); PumpUntil(() => ((Image)mw.Window.FindName("ZImg")).Source != null, 30000); Pump(300); Shot(mw.Window, shots + @"\card.png"); Ok(((Image)mw.Window.FindName("ZImg")).Source != null, "PC card page: " + ((TextBlock)mw.Window.FindName("ZInfo")).Text);
            foreach (DisplayMode m in new DisplayMode[] { DisplayMode.Motion, DisplayMode.Fixer, DisplayMode.Pixels })
            {
                DispatcherTimer close = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(m == DisplayMode.Motion ? 2000 : 500) }; double ww = 0; close.Tick += delegate { close.Stop(); Window w = Window.GetWindow(DisplayWindow.Current); ww = w.ActualWidth; w.Close(); }; close.Start();
                DisplayWindow.Show(mw.Window, m, new ScreenItem { Bounds = new System.Drawing.Rectangle(-9000, 0, 1280, 720) }); DisplayCanvas c = DisplayWindow.Current; Ok(ww > 400 && (m == DisplayMode.Pixels || c.Frame > 5) && (m != DisplayMode.Motion || c.Hz > 20 && c.Hz < 600), "full screen window: " + m + ", " + c.Frame + " frames, " + c.Hz.ToString("0.0") + " Hz, skipped " + c.Skips);
            }
            foreach (DisplayMode m in Enum.GetValues(typeof(DisplayMode)))
            {
                DisplayCanvas c = new DisplayCanvas { Mode = m, Frame = 60, Hz = 144, Width = 960, Height = 540 }; c.Measure(new Size(960, 540)); c.Arrange(new Rect(0, 0, 960, 540)); RenderTargetBitmap b = new RenderTargetBitmap(960, 540, 96, 96, PixelFormats.Pbgra32);
                for (int s = 0; s < c.Steps; s++) { c.Step = s; c.InvalidateVisual(); c.UpdateLayout(); b.Clear(); b.Render(c); if (s == 0) using (FileStream f = File.Create(shots + "\\dt-" + m + ".png")) { PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); e.Save(f); } }
                if (m == DisplayMode.Pixels) { c.Step = 2; c.InvalidateVisual(); c.UpdateLayout(); b.Render(c); int[] p = new int[960 * 540]; b.CopyPixels(p, 960 * 4, 0); Ok(p.All(x => x == unchecked((int)0xFFFF0000)), "dead pixel screen is one solid colour"); }
            }
            mw.Window.Close();
        }
        static void Job(StressTest t, int ms, string name, bool expectError)
        {
            StressTest.Inject = expectError; t.Start(); Stopwatch s = Stopwatch.StartNew(); while (t.Running && s.ElapsedMilliseconds < ms) Thread.Sleep(50); string info = t.Info; long stopAt = s.ElapsedMilliseconds; t.Stop(); bool ended = t.Wait(6000); StressTest.Inject = false;
            Ok(ended && t.Fail == null && (t.Errors > 0) == expectError, name + (expectError ? ": planted error found" : ": no errors") + " (" + t.Errors + " errors, stopped in " + (s.ElapsedMilliseconds - stopAt) + " ms) " + info + " " + t.Fail);
        }
        static void LoadTests(string tmp)
        {
            Job(new CpuStress(), 2000, "cpu", false); Job(new CpuStress { OneByOne = true }, 1000, "cpu core by core", false); Job(new CpuStress(), 600, "cpu", true);
            Job(new RamStress { MaxBytes = 256 << 20 }, 2500, "ram", false); Job(new RamStress { MaxBytes = 128 << 20 }, 2500, "ram", true);
            bool gpu = Environment.GetEnvironmentVariable("KHUB_CI") != "1"; if (!gpu) Console.WriteLine("     GPU tests skipped: build servers have no graphics card");
            foreach (StressTest st in gpu ? new StressTest[] { new CpuStress(), new GpuStress() } : new StressTest[] { new CpuStress() }) { SensorHub.Poll(); st.Start(); Thread.Sleep(2600); SensorHub.Poll(); Thread.Sleep(900); SensorHub.Poll(); st.Stop(); st.Wait(5000); bool g = st is GpuStress; double load = g ? SensorHub.GpuLoad : SensorHub.CpuLoad; Ok(load > 85 && st.Errors == 0, (g ? "gpu" : "cpu") + " load while testing " + load.ToString("0") + "%, " + (g ? SensorHub.GpuWatts : SensorHub.CpuWatts).ToString("0") + " W"); }
            if (gpu) { GpuBench gb = new GpuBench { Snapshot = Path.GetFullPath("build/bench-frame.png") }; gb.Run(new System.Drawing.Rectangle(-9000, 0, 1280, 720), 3, false, null); Ok(gb.Error == null && gb.Fps > 20 && gb.Fps < 3000 && gb.Low > 0 && gb.Low <= gb.Fps, "gpu benchmark: " + gb.Fps.ToString("0") + " FPS, 1% low " + gb.Low.ToString("0") + ", " + gb.Frames + " frames " + gb.Error); }
            foreach (StressTest st in gpu ? new StressTest[] { new CpuStress { Light = true }, new GpuStress { Light = true } } : new StressTest[] { new CpuStress { Light = true } }) { SensorHub.Poll(); st.Start(); Thread.Sleep(2600); SensorHub.Poll(); bool g = st is GpuStress; double sum = 0; for (int i = 0; i < 20; i++) { Thread.Sleep(g ? 97 : 60); SensorHub.GpuTempOnly(); sum += SensorHub.GpuLoad; } SensorHub.Poll(); st.Stop(); st.Wait(5000); double load = g ? sum / 20 : SensorHub.CpuLoad; /* the driver reports single moments, so average them */ Note((g ? "gpu" : "cpu") + " light load " + load.ToString("0") + "%, " + st.Info); Ok(st.Errors == 0 && st.Fail == null && load > 15 && load < 90, (g ? "gpu" : "cpu") + " light test leaves room"); }
            if (gpu) { Job(new GpuStress(), 2500, "gpu", false); Job(new GpuStress(), 1500, "gpu", true); Job(new VramTest { MaxBytes = 600 << 20 }, 2000, "vram", false); VramTest vb = new VramTest { MaxBytes = 300 << 20 }; Job(vb, 1200, "vram", true); Ok(vb.Bad != null && vb.Bad.Code == "0x01" && vb.Bad.Offset == 4321L * 16 && vb.Where == vb.Bad.Text, "vram: the planted fault is shown with its code and place: " + (vb.Bad == null ? "none" : vb.Bad.Text)); }
            DiskTest d = new DiskTest { Dir = tmp, Size = 64 << 20 }; Job(d, 30000, "disk", false); Ok(d.Finished && d.SeqRead > 1e7 && d.SeqWrite > 1e6 && d.RndRead > 10 && Directory.GetFiles(tmp, "Khub-disk*").Length == 0, "disk results " + (d.SeqRead / 1e6).ToString("0") + "/" + (d.SeqWrite / 1e6).ToString("0") + " MB/s, " + d.RndRead.ToString("0") + "/" + d.RndReadQ.ToString("0") + "/" + d.RndWrite.ToString("0") + " IOPS, file removed");
            Job(new DiskTest { Dir = tmp, Size = 64 << 20 }, 30000, "disk", true); string f = Path.Combine(tmp, "surface.bin"); File.WriteAllBytes(f, new byte[20 << 20]); DiskTest sc = new DiskTest { SurfaceFile = f }; Job(sc, 10000, "surface scan", false); Ok(sc.Finished && sc.Progress > 99.9, "surface scan reached the end");
            KeyboardState k = new KeyboardState(); k.Key(30, true, 0); k.Key(31, true, 5); k.Key(30, false, 50); k.Key(30, true, 60); Ok(k.MaxDown == 2 && k.Bounces == 1 && k.Seen.Count == 2, "keyboard: simultaneous keys and bounce"); KeyTests(); InputTests();
            double peak = 0; for (long i = 0; i < 48000 * 12; i++) peak = Math.Max(peak, Math.Abs(TonePlayer.Sweep(i, 48000, 12))); Ok(peak <= 0.1001, "sweep stays quiet");
        }
        /// Automatic pressed while the card is still busy with the fixed speed, and a card that refuses at first; no real fan is touched
        static void FanSwitch(MainWindow mw)
        {
            List<string> sent = new List<string>(); int refuse = 0; Func<string, string, int, double, bool> real = GpuFanControl.Write; string kind = mw.fanKind;
            try
            {
                GpuFanControl.Write = (k, m, p, t) => { lock (sent) sent.Add(m); Thread.Sleep(150); return m != "auto" || refuse-- <= 0; }; mw.fanKind = "amd"; RadioButton full = (RadioButton)mw.Window.FindName("FnM_fixed"), auto = (RadioButton)mw.Window.FindName("FnM_auto");
                full.IsChecked = true; auto.IsChecked = true; Pump(700); Ok(string.Join(" ", sent) == "fixed auto" && Settings.Int("fan_set", 1) == 0, "fan: automatic is not lost while busy (" + string.Join(" ", sent) + ")");
                sent.Clear(); refuse = 2; full.IsChecked = true; Pump(400); auto.IsChecked = true; Pump(2200); Ok(string.Join(" ", sent) == "fixed auto auto auto" && Settings.Int("fan_set", 1) == 0, "fan: automatic is tried again when the card refuses (" + string.Join(" ", sent) + ")");
            }
            finally { GpuFanControl.Write = real; mw.fanKind = kind; }
        }
        static void InputTests()
        {
            Func<string, string, string, string> page = (prov, hw, maker) => Drivers.VendorPage(new DriverItem { Provider = prov, Name = "Audio", Hw = hw }, maker);
            Ok(page("NVIDIA", "", "LENOVO").Contains("nvidia.com") && page("Realtek", "", "LENOVO").Contains("lenovo.com") && page("Realtek", @"PCI\VEN_10EC&DEV_8168&SUBSYS_1&REV_1", "To be filled") == "https://www.catalog.update.microsoft.com/Search.aspx?q=PCI%5CVEN_10EC%26DEV_8168", "vendor page: only official sites");
            Ok(!System.IO.File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\src\Drivers.cs")).Contains("google"), "vendor page: never a web search");
            MouseState m = new MouseState(); m.Press(0, 100); m.Press(0, 400); m.Press(1, 410); Ok(m.Count[0] == 2 && m.Twice[0] == 0 && m.Twice[1] == 0 && m.Shortest == 300 && m.Cps(410) == 3, "mouse: normal clicks are not faults"); m.Press(0, 412); Ok(m.Twice[0] == 1 && m.Shortest == 12, "mouse: a click that arrives twice is counted"); m.Reset(); Ok(m.Count.Sum() == 0 && m.Cps(412) == 0, "mouse: reset");
            foreach (int hz in new[] { 125, 500, 1000, 8000 }) { PollRate p = new PollRate(); Random r = new Random(3); for (double t = 0; t < 3000; t += 1000.0 / hz) p.Add(50 + t + r.NextDouble() * 0.4); PollView v = p.Read(3040); Ok(v.Usual == hz && v.Steady > 97 && Math.Abs(v.Average - hz) < hz * 0.03, "polling rate " + hz + " -> " + v.Usual + " Hz, " + v.Steady.ToString("0") + "%"); }
            PollRate q = new PollRate(); for (int i = 0; i < 3000; i++) if (i % 1000 < 500 || i % 3 != 0) q.Add(i); PollView w = q.Read(3100); Ok(w.Usual == 1000 && w.Steady < 98 && q.Read(60000).Now == 0, "polling rate: drops lower the stability, stillness reads 0"); q.Reset(); Ok(q.Read(60001).Usual == 0, "polling rate: reset"); for (int i = 0; i < 3000; i++) if (i % 1000 < 500 || i % 4 == 0) q.Add(i); w = q.Read(3100); Ok(w.Usual == 1000 && w.Steady > 75, "polling rate: slow movement is not taken for drops (" + w.Steady.ToString("0") + "%)");
        }
        /// The three tabs with something going on in each
        static void InputPage(MainWindow mw, string shots)
        {
            MouseView v = (MouseView)mw.Window.FindName("IMouseView"); for (int i = 0; i < 9; i++) { mw.MousePress(0); mw.MouseRelease(0); Pump(70); } mw.MousePress(1); mw.MouseRelease(1); mw.MousePress(3); mw.MouseRelease(3); mw.MouseTurn(3); mw.MousePress(0); mw.MousePress(4); Pump(120); double a = v.Angle; Pump(300); Ok(a > 0 && v.Angle > a && v.Glow(0) > 0.9 && v.Glow(1) < 0.1, "mouse picture: held button is lit, wheel turns");
            double now, zero = mw.InputClock; Random r = new Random(5); for (now = zero - 9000; now < zero; now += 1) if (!(now > zero - 5200 && now < zero - 4300 && r.Next(10) > 5)) mw.Poll.Add(now); mw.PaintRate(); Pump(500); Shot(mw.Window, shots + @"\input.png");
            mw.MouseRelease(0); mw.MouseRelease(4); Pump(700); Ok(v.Glow(0) == 0 && v.Glow(4) == 0, "mouse picture: goes dark again"); mw.MousePress(2); mw.MouseTurn(-2); Pump(120); Shot(mw.Window, shots + @"\input-wheel.png"); mw.MouseRelease(2);
            TimeSpan u0 = Process.GetCurrentProcess().TotalProcessorTime; for (int i = 0; i < 20; i++) { mw.MouseTurn(1); mw.MousePress(i % 5); Pump(75); mw.MouseRelease(i % 5); Pump(75); } double use = (Process.GetCurrentProcess().TotalProcessorTime - u0).TotalMilliseconds / 30; Ok(use < 60, "mouse picture in motion: " + use.ToString("0") + "% of one core");
            ((RadioButton)mw.Window.FindName("ITab2")).IsChecked = true; long t = 0; foreach (int k in new[] { 0x1E, 0x1F, 0x20, 0x21, 0x10, 0x11, 0x12, 0x13, 0x39, 0x1C, 0x4E, 0x3B }) { mw.Keys.Key(k, true, t += 120, "K"); mw.Keys.Key(k, false, t += 70, "K"); } mw.Keys.Key(0x32, true, t += 100, "M"); mw.Keys.Key(0x32, false, t += 40, "M"); mw.Keys.Key(0x32, true, t += 9, "M"); mw.Keys.Key(0x32, false, t += 50, "M"); mw.Keys.Key(0x2A, true, t += 100, "Shift"); mw.Keys.Key(0x1D, true, t += 40, "Ctrl"); mw.PaintKeys(); Pump(400); Shot(mw.Window, shots + @"\keyboard.png");
            KeyboardView kv = (KeyboardView)mw.Window.FindName("IKeys"); ComboBox sh = (ComboBox)mw.Window.FindName("IShape"); int now0 = sh.SelectedIndex; sh.SelectedIndex = 0; int iso = kv.Count; bool isoKey = kv.Has(0x56); sh.SelectedIndex = 1; Ok(iso == 105 && isoKey && kv.Count == 104 && !kv.Has(0x56) && kv.Has(0x2B) && kv.Has(0x1C), "keyboard shapes: 105 and 104 keys"); Pump(200); Shot(mw.Window, shots + @"\keyboard-ansi.png"); sh.SelectedIndex = now0; mw.Keys.Reset(); mw.PaintKeys();
            ((RadioButton)mw.Window.FindName("ITab3")).IsChecked = true; Pump(300); HeadsetView hv = (HeadsetView)mw.Window.FindName("IHeadset"); FanSwitch(mw); ComboBox mics = (ComboBox)mw.Window.FindName("IMics"); List<AudioDevice> two = new List<AudioDevice> { new AudioDevice { Id = "a", Name = "Headset" }, new AudioDevice { Id = "b", Name = "Webcam" } }; mw.ShowMics(two, "a", "b"); bool pick = mics.Items.Count == 3 && mics.SelectedIndex == 2; mw.ShowMics(two, "a", "gone"); bool back = mics.SelectedIndex == 0 && mics.SelectedItem.ToString().EndsWith("Headset"); mw.ShowMics(new List<AudioDevice>(), null, "b"); Ok(pick && back && !mics.IsEnabled, "microphones: chosen, unplugged and none"); mw.ShowMics(two, "a", "b"); hv.Set(true, false, 0.7); Pump(500); Ok(hv.Side(true) > 0.95 && hv.Side(false) == 0, "headset picture: only the playing side is lit"); Shot(mw.Window, shots + @"\headset.png"); hv.Set(false, false, 0); ((RadioButton)mw.Window.FindName("ITab1")).IsChecked = true;
        }
        static void KeyTests()
        {
            KeyboardState k = new KeyboardState(); k.Key(16, true, 0, "Q"); k.Key(16, true, 30, "Q"); k.Key(16, true, 60, "Q"); Ok(k.Log.Count == 1, "key history: holding a key is one press"); k.Key(16, false, 80, "Q"); Ok(k.Log[0].Hold == 80, "key history: how long it was held");
            k.Key(16, true, 92, "Q"); k.Key(16, false, 130, "Q"); Ok(k.Log.Count == 2 && k.Log[1].Twice && k.Log[1].Gap == 12 && k.Faulty["Q"] == 1 && k.Log[1].Sub.Contains("12 ms"), "key history: one press that arrives twice is marked");
            k.Key(17, true, 140, "W"); k.Key(17, false, 200, "W"); k.Key(17, true, 290, "W"); Ok(!k.Log[3].Twice && k.Log[3].Gap == 90 && k.Faulty.Count == 1, "key history: a real double press is not a fault"); Ok(string.Join("", k.Log.Select(x => x.Name)) == "QQWW", "key history: order");
            for (int i = 0; i < 400; i++) { k.Key(18, true, 1000 + i * 200, "E"); k.Key(18, false, 1060 + i * 200, "E"); } Ok(k.Log.Count == 300, "key history: length is limited"); k.Reset(); Ok(k.Log.Count == 0 && k.Faulty.Count == 0, "key history: clear");
        }
        static IEnumerable<T> Find<T>(DependencyObject d) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) { DependencyObject c = VisualTreeHelper.GetChild(d, i); if (c is T) yield return (T)c; foreach (T x in Find<T>(c)) yield return x; } }
        static bool Shown(MainWindow mw, int page) { return ((FrameworkElement)mw.Window.FindName("P" + page)).Visibility == Visibility.Visible; }
        static MainWindow Open(string page)
        {
            MainWindow mw = new MainWindow(page); mw.Window.Left = -5000; mw.Window.WindowStartupLocation = WindowStartupLocation.Manual; mw.Window.ShowInTaskbar = false; mw.Window.ShowActivated = false; mw.Window.Show(); return mw;
        }
        static void Shot(Window w, string file)
        {
            FrameworkElement r = (FrameworkElement)w.Content; w.UpdateLayout();
            double z = MainWindow.Demo ? 1.5 : 1; RenderTargetBitmap b = new RenderTargetBitmap((int)(r.ActualWidth * z), (int)(r.ActualHeight * z), 96 * z, 96 * z, PixelFormats.Pbgra32);
            DrawingVisual v = new DrawingVisual(); using (DrawingContext c = v.RenderOpen()) { Rect rc = new Rect(0, 0, r.ActualWidth, r.ActualHeight); c.DrawRectangle(w.Background, null, rc); c.DrawRectangle(new VisualBrush(r) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = rc }, null, rc); }
            b.Render(v); PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (FileStream s = File.Create(file)) e.Save(s);
        }

        // Plays a small macro into a test window.
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, uint data, IntPtr extra);
        /// Records input that does not come from Khub, then plays it back.
        static void RecordTest(Func<int> keys, Func<int> downs)
        {
            MacroEngine m = new MacroEngine(); m.IgnoreKeys.Add(0x78); m.StartRecording(); Pump(100);
            mouse_event(1, 12, 0, 0, IntPtr.Zero); Pump(60); mouse_event(2, 0, 0, 0, IntPtr.Zero); Pump(60); mouse_event(4, 0, 0, 0, IntPtr.Zero); Pump(60);
            keybd_event(0x47, 0x22, 0, IntPtr.Zero); Pump(60); keybd_event(0x47, 0x22, 2, IntPtr.Zero); Pump(60);
            keybd_event(0x78, 0x43, 0, IntPtr.Zero); keybd_event(0x78, 0x43, 2, IntPtr.Zero); Pump(60); m.StopRecording(false);
            string seq = string.Join(",", m.Events.Where(e => e.Type != Ev.Move).Select(e => e.Type.ToString()));
            Ok(m.Events.Any(e => e.Type == Ev.Move) && seq == "Down,Up,KeyDown,KeyUp", "recording: " + seq + " (hotkey excluded)");
            int k = keys(), d = downs(); m.Play(2, 0); PumpUntil(() => !m.Playing, 5000); Pump(150);
            Ok(keys() - k == 2 && downs() - d == 2, "recorded macro played twice");
        }
        static void MacroTest()
        {
            MacroEngine m = new MacroEngine(); Native.Pt home; Native.GetCursorPos(out home);
            TextBox tb = new TextBox(); int downs = 0, keys = 0; Window w = new Window { Width = 400, Height = 300, Left = 200, Top = 200, Topmost = true, Content = tb, Title = "Khub test" };
            w.PreviewMouseLeftButtonDown += delegate { downs++; };
            // Count key events, not text: repeated clicks become double clicks and select the text
            w.PreviewKeyDown += delegate(object o, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.G) keys++; }; w.Show(); w.Activate(); Pump(400);
            Point p = tb.PointToScreen(new Point(100, 100)); int x = (int)p.X, y = (int)p.Y;
            m.Events.Add(new MacroEvent { T = 0, Type = Ev.Move, A = x - 20, B = y });
            m.Events.Add(new MacroEvent { T = 100, Type = Ev.Down, A = x, B = y }); m.Events.Add(new MacroEvent { T = 150, Type = Ev.Up, A = x, B = y });
            int scan; bool ext; Native.ScanOf(0x47, out scan, out ext); // G
            m.Events.Add(new MacroEvent { T = 300, Type = Ev.KeyDown, A = 0x47, B = scan }); m.Events.Add(new MacroEvent { T = 350, Type = Ev.KeyUp, A = 0x47, B = scan }); m.Duration = 400;
            bool hooked = m.StartRecording(); Pump(200); Ok(hooked && m.Recording, "recording hook installed"); m.StopRecording(false);
            m.Events.Clear(); MacroEngine r = new MacroEngine();
            r.Events = new List<MacroEvent> { new MacroEvent { T = 0, Type = Ev.Move, A = x - 20, B = y }, new MacroEvent { T = 100, Type = Ev.Down, A = x, B = y }, new MacroEvent { T = 150, Type = Ev.Up, A = x, B = y },
                new MacroEvent { T = 300, Type = Ev.KeyDown, A = 0x47, B = scan }, new MacroEvent { T = 350, Type = Ev.KeyUp, A = 0x47, B = scan } }; r.Duration = 400;
            // Warm-up: let the window focus settle before measuring
            r.Play(1, 0); PumpUntil(() => !r.Playing, 5000); Pump(300); downs = keys = 0;
            for (int i = 0; i < 4; i++) { r.Play(3, 0); PumpUntil(() => !r.Playing, 5000); Pump(150); Ok(keys == 3 && downs == 3, "repeat " + i + ": " + keys + " keys, " + downs + " clicks"); downs = keys = 0; }
            Stopwatch s = Stopwatch.StartNew(); r.Play(3, 0); PumpUntil(() => !r.Playing, 5000); double t1 = s.ElapsedMilliseconds; Pump(150);
            Native.Pt c; Native.GetCursorPos(out c);
            Ok(downs == 3, "macro clicked 3 times (" + downs + ")"); Ok(keys == 3, "macro pressed the key 3 times (" + keys + ")");
            Ok(Math.Abs(c.X - x) <= 1 && Math.Abs(c.Y - y) <= 1, "cursor at the right point"); Ok(Math.Abs(t1 - 1150) < 150, "1x duration ~1150 ms (" + t1 + ")");
            r.Speed = 2; s.Restart(); r.Play(3, 0); PumpUntil(() => !r.Playing, 5000); Ok(Math.Abs(s.ElapsedMilliseconds - 575) < 120, "2x duration ~575 ms (" + s.ElapsedMilliseconds + ")");
            r.Speed = 1; r.Play(0, 0); Pump(700); s.Restart(); r.StopPlaying(); Ok(!r.Playing && s.ElapsedMilliseconds < 100, "endless repeat stopped at once");
            RecordTest(() => keys, () => downs);
            w.Close(); Native.MoveTo(home.X, home.Y);
        }
        static void ClickerTest()
        {
            // A hook counts the presses; the harmless F24 key is used
            int n = 0; Native.HookProc proc = delegate(int code, IntPtr w, IntPtr l)
            {
                if (code >= 0 && w.ToInt32() == 0x100) { Native.KbHook k = (Native.KbHook)System.Runtime.InteropServices.Marshal.PtrToStructure(l, typeof(Native.KbHook)); if (k.vk == 0x87) n++; }
                return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
            };
            IntPtr h = Native.SetWindowsHookEx(13, proc, Native.GetModuleHandle(null), 0); ClickerEngine e = new ClickerEngine();
            foreach (double cps in new double[] { 10, 50, 200 })
            {
                n = 0; e.Start(new ClickerOptions { Keyboard = true, Code = 0x87, Cps = cps }); Pump(2000); e.Stop(); Pump(100);
                Ok(Math.Abs(n / 2.0 - cps) <= cps * 0.06 + 0.5, cps + " CPS requested, measured" + (n / 2.0).ToString("0.0"));
            }
            n = 0; e.Start(new ClickerOptions { Keyboard = true, Code = 0x87, Cps = 50, Limit = 7 }); PumpUntil(() => !e.Running, 3000); Pump(100); Ok(n == 7, "click limit 7 (" + n + ")");
            n = 0; e.Start(new ClickerOptions { Keyboard = true, Code = 0x87, Cps = 50, HoldKey = 0x86 }); Pump(200); Ok(n == 0 && !e.Running, "hold mode: stops when the key is not held");
            Native.UnhookWindowsHookEx(h); GC.KeepAlive(proc);
        }
    }
}
