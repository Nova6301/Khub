using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Khub
{
    /// Kullanım: KhubTests.exe unit | input | shots <klasör>   (input fareyi birkaç saniye kullanır, tek başına çalıştırın)
    /// Gerçek kullanıcı dosyalarına dokunmaz; silme testleri geçici bir klasörde yapılır.
    internal static class Tests
    {
        static int fails;
        static void Ok(bool c, string name) { Console.WriteLine((c ? "OK   " : "FAIL ") + name); if (!c) fails++; }

        [STAThread]
        static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            string tmp = Path.Combine(Path.GetTempPath(), "khubtest_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(tmp);
            Settings.Dir = Path.Combine(tmp, "settings"); // gerçek ayarları bozma
            try
            {
                string mode = args.Length > 0 ? args[0] : "unit";
                if (mode == "unit") { CleanerTests(tmp); ParseTests(); SmartTests(); SpeedTest(tmp); MixTest(); MacroFile(tmp); UpdateTests(tmp); }
                else if (mode == "sound") SoundTest();
                else if (mode == "guard") GuardTest(args[1], tmp);
                else if (mode == "multi") MultiTest();
                else Ui(mode == "shots" ? args[1] : null);
            }
            finally { Directory.Delete(tmp, true); }
            Console.WriteLine(fails == 0 ? "TUM TESTLER GECTI" : fails + " TEST BASARISIZ");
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
            Ok(Directory.Exists(root + @"\link"), "junction kuruldu");

            Category c = new Category { Id = "temp", MinAgeHours = 24, PruneDirs = true }; c.Roots.Add(root); c.On = true;
            Cleaner.Scan(c, CancellationToken.None);
            Ok(c.Files.Count == 3 && c.Total == 8010, "tarama: yalniz eski dosyalar, junction disi (" + c.Files.Count + ", " + c.Total + ")");
            c.Files.First(f => f.Name == "keep.tmp").On = false; Ok(c.Selected == 8000, "secimi kaldirilan dosya toplamdan dustu");
            long freed = 0; int failed = 0;
            using (FileStream lk = new FileStream(root + @"\old.tmp", FileMode.Open, FileAccess.Read, FileShare.None)) Cleaner.Clean(c, ref freed, ref failed, delegate { });
            Ok(failed == 1 && freed == 3000, "kilitli dosya atlandi, salt okunur silindi"); Ok(!Directory.Exists(root + @"\sub"), "bos klasor kalkti");
            Cleaner.Clean(c, ref freed, ref failed, delegate { });
            Ok(!File.Exists(root + @"\old.tmp") && File.Exists(root + @"\new.tmp") && File.Exists(root + @"\keep.tmp"), "yeni ve secilmeyen dosya duruyor");
            Ok(File.Exists(outside + @"\precious.txt"), "junction arkasindaki dosya duruyor");
            List<FileItem> big = Cleaner.FindLarge(tmp, 50, CancellationToken.None, delegate { }); Ok(big.Count == 1 && big[0].Name == "new.tmp", "buyuk dosya bulma");
            Node map = SpaceMap.Scan(tmp, 0, CancellationToken.None, delegate { });
            Ok(map.Size == 100 + 10 + 10 && map.Files == 3, "yer haritasi: junction iki kez sayilmadi (" + map.Size + ", " + map.Files + ")");
            Ok(map.Kids[0].Name == "junk" && map.Kids[0].Path == root, "yer haritasi: sira ve yol");
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows), me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            foreach (string b in new string[] { "C:", win, win + @"\System32\x.dll", pf + @"\Foo", @"C:\Users", me, me + @"\AppData", me + @"\AppData\Local", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), me + @"\Downloads", @"C:\pagefile.sys", @"C:\$Recycle.Bin\S-1", @"C:\ProgramData\x" }) Ok(Protect.Blocked(b), "korunuyor: " + b.Replace(me, "~"));
            foreach (string a in new string[] { me + @"\Downloads\film.mkv", @"C:\OyunKlasoru", @"D:\yedek", me + @"\AppData\Local\BirOyun" }) Ok(!Protect.Blocked(a), "silinebilir: " + a.Replace(me, "~"));
            Node kid = map.Kids[0]; long before = map.Size; MainWindow.RemoveNode(kid); Ok(map.Size == before - kid.Size && !map.Kids.Contains(kid), "silinen oge toplamlardan dustu");
            Directory.Delete(root + @"\link");
        }
        static void ParseTests()
        {
            string e, a; Apps.Split("\"C:\\A b\\un.exe\" /x 1", out e, out a); Ok(e == @"C:\A b\un.exe" && a == "/x 1", "kaldirma komutu: tirnakli");
            Apps.Split(@"C:\Windows\System32\cmd.exe /c x", out e, out a); Ok(e.EndsWith("cmd.exe") && a == "/c x", "kaldirma komutu: tirnaksiz");
            Apps.Split("MsiExec.exe /I{ABC}", out e, out a); Ok(e == "MsiExec.exe" && a == "/I{ABC}", "kaldirma komutu: msi");
            Ok(MainWindow.SpeedOf(0) == 1 && MainWindow.SpeedOf(10) == 10 && MainWindow.SpeedOf(-10) == 0.1, "hiz olcegi");
        }
        static void Attr(byte[] d, int slot, byte id, byte flag, byte val, long raw)
        { int i = 2 + slot * 12; d[i] = id; d[i + 1] = flag; d[i + 3] = val; for (int k = 0; k < 6; k++) d[i + 5 + k] = (byte)(raw >> (8 * k)); }
        static void SmartTests()
        {
            byte[] d = new byte[512], t = new byte[512]; Attr(d, 0, 5, 1, 100, 0); Attr(d, 1, 9, 0, 80, 20000); Attr(d, 2, 194, 0, 60, 0x2D000F0023); Attr(d, 3, 197, 0, 100, 0); t[2] = 5; t[3] = 10;
            SmartInfo s = Smart.ParseAta(d, t, false); Ok(s.Health == 100 && s.Temp == 35 && s.Hours == 20000 && s.Reasons.Count == 0, "SMART: temiz HDD %100");
            Attr(d, 0, 5, 1, 100, 40); Attr(d, 3, 197, 0, 100, 8); s = Smart.ParseAta(d, t, false); Ok(s.Health > 60 && s.Health < 75 && s.Reasons.Count == 2, "SMART: 40 bozuk + 8 bekleyen sektor %" + s.Health.ToString("0"));
            Attr(d, 0, 5, 1, 9, 4000); Ok(Smart.ParseAta(d, t, false).Health <= 10, "SMART: esik asilinca en cok %10");
            byte[] n = new byte[512]; BitConverter.GetBytes((ushort)313).CopyTo(n, 1); n[3] = 100; n[4] = 10; n[5] = 7; n[48] = 200; n[128] = 50;
            s = Smart.ParseNvme(n); Ok(s.Health == 93 && s.Temp == 40 && s.Hours == 50 && s.Written == 102400000, "SMART: NVMe %7 asinma -> %93");
            foreach (int i in new int[] { 0, 1 }) foreach (bool nv in new bool[] { true, false }) { SmartInfo r = Smart.Read(i, nv, nv); Console.WriteLine("     disk " + i + (nv ? " nvme: " : " ata: ") + (r == null ? "okunamadi" : "%" + r.Health.ToString("0") + ", " + r.Temp + " C, " + r.Hours + " saat, " + string.Join("; ", r.Reasons))); }
        }
        static void UpdateTests(string tmp)
        {
            string a = "{\"tag_name\":\"v9.2.0\",\"assets\":[{\"name\":\"Khub.exe\",\"size\":5,\"digest\":\"sha256:AB\",\"browser_download_url\":\"URL\"}]}";
            Release r = Update.Parse(a.Replace("URL", "https://github.com/Nova6301/Khub/releases/download/v9.2.0/Khub.exe"), false); Ok(r != null && r.Version > Update.Current && r.Sha256 == "ab", "guncelleme: surum okundu");
            Ok(Update.Parse(a.Replace("URL", "https://example.com/Khub.exe"), false) == null, "guncelleme: yabanci adres reddedildi");
            Release live = Update.Latest(true); Ok(live != null, "guncelleme: GitHub'daki surum " + (live == null ? "yok" : live.Version.ToString(3)));
            string f = Update.Download(live, tmp + @"\upd", delegate { }); Ok(new FileInfo(f).Length == live.Size, "guncelleme: indirildi ve ozeti dogrulandi");
            live.Sha256 = new string('0', 64); bool threw = false; try { Update.Download(live, tmp + @"\upd", delegate { }); } catch (InvalidDataException) { threw = true; } Ok(threw && !File.Exists(f), "guncelleme: bozuk dosya reddedildi");
        }
        /// Gerçek exe: izlenen süreç ölünce ses geri alınmalı. Silme de burada: geri dönüşüm kutusuna küçük bir dosya bırakır.
        static void GuardTest(string exe, string tmp)
        {
            // Sesi değiştirmeden: taşıyıcı varsayılan olmadığı için yalnızca bekçinin uyanıp kaydı kapatması sınanır
            // Yalnızca geçici klasör: gerçek Khub açıkken onun kaydı bozulmasın
            string f = Path.Combine(Settings.Dir, "audio-restore.txt");
            string def = Audio.Default(0); AudioDevice c = Audio.Carrier(Audio.Outputs(), def); if (c == null) return;
            float v; bool m; IAudioEndpointVolume ev = Audio.Volume(c.Id); ev.GetMasterVolumeLevelScalar(out v); ev.GetMute(out m); Audio.SaveState(def, Audio.Default(1), c.Id, v, m);
            using (Process victim = Process.Start(new ProcessStartInfo("ping.exe", "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            using (Process g = Process.Start(Path.GetFullPath(exe), "--audio-guard " + victim.Id + " \"" + Settings.Dir + "\""))
            { Thread.Sleep(1000); bool waiting = !g.HasExited && File.Exists(f); victim.Kill(); Ok(waiting && g.WaitForExit(8000) && !File.Exists(f), "bekci: surec olunce calisti ve kaydi kapatti"); }
        }
        /// Aygıtsız: iki farklı çıkışın düzeyi, gecikmesi, saat farkı ve sınırlayıcısı
        static void MixTest()
        {
            const int R = 48000; float[] ring = new float[R * 8]; long wp = 0; SinkCore s1 = new SinkCore(8, R, 2, R), s2 = new SinkCore(8, R, 2, 44100); List<float> o1 = new List<float>(), o2 = new List<float>(); int start = 24000; double due1 = 0, due2 = 0;
            for (int step = 0; step < 300; step++) // 10 ms'lik adımlar
            {
                for (int i = 0; i < 480; i++, wp++) { int k = (int)(wp % R) * 8; Array.Clear(ring, k, 8); if (wp >= start) ring[k] = ring[k + 1] = (float)(0.1 * Math.Sin(2 * Math.PI * 1000 * wp / R)); }
                due1 += 480 * 1.0005; due2 += 441; int n1 = (int)due1, n2 = (int)due2; due1 -= n1; due2 -= n2; // birinci aygıtın saati on binde 5 hızlı
                float[] a = s1.Process(ring, R, wp, n1, 2, 0), b = s2.Process(ring, R, wp, n2, 2, 100); for (int i = 0; i < n1; i++) o1.Add(a[i * 2]); for (int i = 0; i < n2; i++) o2.Add(b[i * 2 + 1]);
            }
            Func<List<float>, int, double> rms = (l, r) => Math.Sqrt(l.Skip(r * 3 / 2).Average(v => (double)v * v)) * Math.Sqrt(2); double l1 = rms(o1, R), l2 = rms(o2, 44100);
            Ok(Math.Abs(l1 - 0.2) < 0.004 && Math.Abs(l2 - 0.2) < 0.004, "coklu ses: iki cikista da %200 (" + l1.ToString("0.000") + ", " + l2.ToString("0.000") + ")");
            double t1 = o1.FindIndex(v => Math.Abs(v) > 0.05) * 1000.0 / R, t2 = o2.FindIndex(v => Math.Abs(v) > 0.05) * 1000.0 / 44100; Ok(Math.Abs(t2 - t1 - 100) < 12, "coklu ses: 100 ms gecikme -> " + (t2 - t1).ToString("0") + " ms");
            int gaps = 0; for (int i = R * 3 / 2; i + 48 < o1.Count; i += 48) if (o1.Skip(i).Take(48).All(v => Math.Abs(v) < 0.02)) gaps++; Ok(gaps == 0, "coklu ses: saat farkinda kesinti yok");
            SinkCore s3 = new SinkCore(2, R, 2, R); float[] loud = new float[R * 2]; for (int i = 0; i < loud.Length; i++) loud[i] = (float)(0.9 * Math.Sin(i / 2 * 0.1)); s3.Process(loud, R, 0, 1, 5, 0); float[] c = s3.Process(loud, R, 4000, 900, 5, 0); Ok(c.Max(v => Math.Abs(v)) <= 0.971 && c.Max(v => Math.Abs(v)) > 0.5 && s3.Limited, "coklu ses: %500'de tasma yok");
            float[] m = new float[2]; Audio.Map(new float[] { 0.1f, 0.2f, 0, 0, 0, 0, 0, 0 }, 0, 8, m, 0, 2); Ok(m[0] == 0.1f && m[1] == 0.2f, "kanal esleme: 7.1 -> stereo");
        }
        /// Gerçek aygıtlar, duyulmadan: varsayılan çıkışa dokunmaz, denenen çıkışları test boyunca sessize alır.
        static void MultiTest()
        {
            string def = Audio.Default(0); List<AudioDevice> o = Audio.Outputs(); string com = Audio.Default(2); List<AudioDevice> free = o.Where(d => d.Id != def && d.Id != com && !d.Name.Contains("FxSound")).OrderByDescending(d => d.Name.Contains("High Definition")).ToList(); List<AudioDevice> outs = free.Take(3).ToList(); AudioDevice src = outs.Count == 3 ? outs[2] : null;
            if (src == null) { Console.WriteLine("     coklu cikis: uygun bos aygit yok, atlandi"); return; }
            List<AudioDevice> all = outs; List<bool> was = outs.Select(d => { bool m; Audio.Volume(d.Id).GetMute(out m); Audio.Volume(d.Id).SetMute(true, IntPtr.Zero); return m; }).ToList();
            try
            {
                all = outs; outs = all.Take(2).ToList(); double b1 = Tone(outs[0].Id, outs[0].Id, 0.006), b2 = Tone(outs[1].Id, outs[1].Id, 0.006); Booster b = new Booster { Gain = 3 };
                Ok(b.Start(outs.Select((d, i) => new OutputSpec { Id = d.Id, Name = d.Name, Delay = i * 60 }).ToList(), src.Id, false, false, false), "coklu cikis basladi: " + string.Join(" + ", outs.Select(d => d.Name)) + " " + b.Error);
                double l1 = 0, l2 = 0; Thread a = new Thread(() => { l1 = Tone(src.Id, outs[0].Id, 0.006); }); a.Start(); a.Join(); l2 = Tone(src.Id, outs[1].Id, 0.006); bool still = b.Running && b.Lost == null; b.Stop();
                Ok(still && Math.Abs(l1 / b1 - 3) < 0.25 && Math.Abs(l2 / b2 - 3) < 0.25, "iki cikista da %300 -> %" + (100 * l1 / b1).ToString("0") + " ve %" + (100 * l2 / b2).ToString("0")); outs = all; Ok(Audio.Default(0) == def, "varsayilan cikisa dokunulmadi");
            }
            finally { for (int i = 0; i < all.Count; i++) Audio.Volume(all[i].Id).SetMute(was[i], IntPtr.Zero); }
        }
        static void SpeedTest(string tmp)
        {
            string exe = Path.Combine(tmp, "khubdummy.exe"); File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), exe);
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            Ok(Speed.Protected(win + @"\explorer.exe", 1) && Speed.Protected(win + @"\System32\dwm.exe", 1) && Speed.Protected(null, 1) && Speed.Protected(@"C:\x\a.exe", 0) && !Speed.Protected(@"C:\x\a.exe", 1), "hizlandirici: Windows ve hizmetler korunuyor");
            using (Process p = Process.Start(new ProcessStartInfo(exe, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
            {
                Speed.Snapshot(); Thread.Sleep(1000); Stopwatch s = Stopwatch.StartNew(); List<ProcItem> l = Speed.Snapshot(); long took = s.ElapsedMilliseconds; ProcItem d = l.FirstOrDefault(x => x.Path.Equals(exe, StringComparison.OrdinalIgnoreCase));
                Ok(d != null && d.Ram > 0 && !d.Window, "hizlandirici: arka plan programi bulundu"); Ok(l.All(x => x.Cpu >= 0 && x.Cpu <= 100) && l.Sum(x => x.Cpu) <= 101 && Speed.GpuTotal >= 0 && Speed.GpuTotal <= 100, "hizlandirici: CPU/GPU degerleri gecerli (GPU %" + Speed.GpuTotal.ToString("0") + ", okuma " + took + " ms)");
                Ok(d != null && Speed.Close(d, false) == 0 && p.WaitForExit(2000), "hizlandirici: secilen program kapandi"); if (!p.HasExited) p.Kill();
                d.Path = @"C:\baska.exe"; d.Pids = new List<int> { Process.GetCurrentProcess().Id }; Speed.Close(d, true); Ok(true, "hizlandirici: numarasi baskasina gecmis islem kapatilmadi");
            }
            StartItem it = new StartItem { Name = "KhubTest", Key = "KhubTest", Approved = @"Software\KhubTest", on = true }; it.On = false;
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\KhubTest")) Ok(((byte[])k.GetValue("KhubTest"))[0] == 3 && !it.On, "acilis: kapatma kaydi dogru");
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\KhubTest"); Ok(Startup.List().Count > 0, "acilis listesi okundu (" + Startup.List().Count + ")");
        }
        /// Çok kısık bir 1 kHz tonu yükselticiden geçirip hedefte ölçer.
        static void SoundTest()
        {
            List<AudioDevice> o = Audio.Outputs(); string def0 = Audio.Default(0), def1 = Audio.Default(1); AudioDevice t = o.First(d => d.Id == def0), c = Audio.Carrier(o, def0);
            Console.WriteLine("     hedef: " + t.Name + " | tasiyici: " + (c == null ? "yok" : c.Name)); if (c == null) return;
            float v0, v1; bool m0, m1; IAudioEndpointVolume ev = Audio.Volume(c.Id); ev.GetMasterVolumeLevelScalar(out v0); ev.GetMute(out m0); float tv0, tv1; Audio.Volume(t.Id).GetMasterVolumeLevelScalar(out tv0);
            float db, cdb; Audio.Volume(t.Id).GetMasterVolumeLevel(out db); ev.GetMasterVolumeLevel(out cdb); double baseLvl = Tone(t.Id, t.Id, 0.006), cBase = Tone(c.Id, c.Id, 0.006);
            Console.WriteLine("     hedef duzeyi " + db.ToString("0.0") + " dB, dogrudan olcum " + baseLvl.ToString("0.00000") + " | tasiyici " + cdb.ToString("0.0") + " dB, sessiz " + m0 + ", olcum " + cBase.ToString("0.00000"));
            Booster b = new Booster();
            foreach (double g in new double[] { 1, 3, 5 })
            {
                b.Gain = g; bool ok = b.Start(new List<OutputSpec> { new OutputSpec { Id = t.Id, Name = t.Name } }, c.Id, true, true, false); if (!ok) { Ok(false, "yukseltici baslamadi: " + b.Error); return; }
                Ok(Audio.Default(0) == c.Id, "varsayilan cikis tasiyiciya gecti"); double lvl = Tone(c.Id, t.Id, 0.006); b.Stop();
                Ok(Math.Abs(lvl / baseLvl - g) < g * 0.08, "kazanc %" + g * 100 + " -> olculen %" + (lvl / baseLvl * 100).ToString("0"));
            }
            b.Gain = 5; b.Start(new List<OutputSpec> { new OutputSpec { Id = t.Id, Name = t.Name } }, c.Id, true, true, false); float nv; ev.GetMasterVolumeLevelScalar(out nv); ev.SetMasterVolumeLevelScalar(Math.Max(0, nv - 0.1f), IntPtr.Zero); Thread.Sleep(400); Audio.Volume(t.Id).GetMasterVolumeLevelScalar(out tv1);
            Ok(Math.Abs(tv1 - Math.Max(0, nv - 0.1f)) < 0.02, "ses tusu dinlenen cikisa yansidi"); Audio.Volume(t.Id).SetMasterVolumeLevelScalar(tv0, IntPtr.Zero); b.Stop();
            ev.GetMasterVolumeLevelScalar(out v1); ev.GetMute(out m1); Ok(Audio.Default(0) == def0 && Audio.Default(1) == def1 && Math.Abs(v0 - v1) < 0.01 && m0 == m1, "kapaninca her sey eski halinde");
            // Çökme güvencesi: durum dosyası varken Restore geri almalı
            Audio.SaveState(def0, def1, c.Id, v0, m0); Audio.SetDefault(c.Id, 0); Audio.SetDefault(c.Id, 1); Audio.Guard(-1); Ok(Audio.Default(0) == def0 && Audio.Default(1) == def1, "cokme sonrasi ses geri alindi");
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
        static void MacroFile(string tmp)
        {
            MacroEngine m = new MacroEngine(); m.Events.Add(new MacroEvent { T = 1.5, Type = Ev.Move, A = -5, B = 7 }); m.Events.Add(new MacroEvent { T = 20, Type = Ev.KeyDown, A = 65, B = 30 }); m.Duration = 50;
            string f = Path.Combine(tmp, "a.khub"); m.Save(f); MacroEngine n = new MacroEngine(); n.Load(f);
            Ok(n.Count == 2 && n.Events[0].A == -5 && n.Events[1].Type == Ev.KeyDown && n.Duration == 50, "makro kaydet/ac");
            File.WriteAllText(f, "bozuk"); bool threw = false; try { n.Load(f); } catch (InvalidDataException) { threw = true; } Ok(threw && n.Count == 2, "bozuk makro reddedildi");
        }

        static void Pump(int ms)
        {
            DispatcherFrame f = new DispatcherFrame(); DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f);
        }
        static bool PumpUntil(Func<bool> c, int ms) { Stopwatch s = Stopwatch.StartNew(); while (!c() && s.ElapsedMilliseconds < ms) Pump(50); return c(); }

        static void Ui(string shots)
        {
            App.LoadSettings(); L.Lang = 0; new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            // Girdi testleri için ayrı bir hedef pencere: tıklamalar yalnızca buraya gider
            if (shots == null) { MacroTest(); ClickerTest(); return; }
            Directory.CreateDirectory(shots); MainWindow.TestMode = true; MainWindow mw = new MainWindow("0"); mw.Window.Left = -5000; mw.Window.WindowStartupLocation = WindowStartupLocation.Manual; mw.Window.ShowInTaskbar = false; mw.Window.ShowActivated = false; mw.Window.Show();
            PumpUntil(() => ((Button)mw.Window.FindName("CScan")).IsEnabled, 25000); ((ListBox)mw.Window.FindName("CList")).SelectedIndex = 0;
            Pump(300); Shot(mw.Window, shots + @"\0.png");
            ListBox nav = (ListBox)mw.Window.FindName("Nav");
            for (int i = 1; i < 11; i++)
            {
                nav.SelectedIndex = i; // menü sırası
                if (i == 1) { Pump(4500); ((RadioButton)mw.Window.FindName("QTab2")).IsChecked = true; Pump(400); Shot(mw.Window, shots + @"\1-acilis.png"); ((RadioButton)mw.Window.FindName("QTab1")).IsChecked = true; }
                if (i == 2) { Pump(300); PumpUntil(() => ((ListView)mw.Window.FindName("XList")).ItemsSource != null, 90000); Console.WriteLine("     harita: " + ((TextBlock)mw.Window.FindName("XInfo")).Text); }
                if (i == 4) { Pump(1000); PumpUntil(() => ((TextBlock)mw.Window.FindName("AInfo")).Text.Contains("toplam"), 25000); }
                if (i == 5) { PumpUntil(() => ((Button)mw.Window.FindName("SCopy")).IsEnabled, 30000); Pump(2300); }
                if (i == 6) PumpUntil(() => ((Button)mw.Window.FindName("DRefresh")).IsEnabled, 30000);
                if (i == 7) { Pump(500); PumpUntil(() => ((Button)mw.Window.FindName("GScan")).IsEnabled, 45000); Console.WriteLine("     surucu: " + ((TextBlock)mw.Window.FindName("GInfo")).Text); }
                Pump(500); Shot(mw.Window, shots + "\\" + i + ".png");
                if (i == 5)
                {
                    List<Section> all = ((ItemsControl)mw.Window.FindName("SList")).Items.Cast<Section>().ToList();
                    foreach (Section s in all) Console.WriteLine("     " + s.Title + ": " + s.All.Count);
                    Ok(all.Count >= 12, "sistem bilgisi bolum sayisi " + all.Count);
                    ScrollViewer sv = (ScrollViewer)mw.Window.FindName("SScroll"); sv.ScrollToVerticalOffset(520); Pump(300); Shot(mw.Window, shots + @"\4-alt.png"); sv.ScrollToEnd(); Pump(300); Shot(mw.Window, shots + @"\4-son.png");
                    TextBox q = (TextBox)mw.Window.FindName("SSearch"); q.Text = "BIOS"; int hits = all.Count(s => s.Rows.Count > 0); q.Text = "";
                    Ok(hits > 0 && hits < all.Count && all.All(s => s.Rows.Count == s.All.Count), "sistem aramasi suzup geri aciyor");
                }
                if (i == 4) { ((ListBox)mw.Window.FindName("ADrives")).SelectedIndex = 1; Pump(300); Shot(mw.Window, shots + @"\3-disk.png"); }
            }
            mw.Window.Close();
        }
        static void Shot(Window w, string file)
        {
            FrameworkElement r = (FrameworkElement)w.Content; w.UpdateLayout();
            RenderTargetBitmap b = new RenderTargetBitmap((int)r.ActualWidth, (int)r.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            DrawingVisual v = new DrawingVisual(); using (DrawingContext c = v.RenderOpen()) { Rect rc = new Rect(0, 0, r.ActualWidth, r.ActualHeight); c.DrawRectangle(w.Background, null, rc); c.DrawRectangle(new VisualBrush(r), null, rc); }
            b.Render(v); PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (FileStream s = File.Create(file)) e.Save(s);
        }

        // Hedef pencere ayrı süreçte değil; tıklayıcı kendi penceresini atladığı için sınır testi de burada yapılır.
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void mouse_event(uint flags, int dx, int dy, uint data, IntPtr extra);
        /// Khub dışından gelen girdiyi kaydeder, sonra aynısını oynatır.
        static void RecordTest(Func<int> keys, Func<int> downs)
        {
            MacroEngine m = new MacroEngine(); m.IgnoreKeys.Add(0x78); m.StartRecording(); Pump(100);
            mouse_event(1, 12, 0, 0, IntPtr.Zero); Pump(60); mouse_event(2, 0, 0, 0, IntPtr.Zero); Pump(60); mouse_event(4, 0, 0, 0, IntPtr.Zero); Pump(60);
            keybd_event(0x47, 0x22, 0, IntPtr.Zero); Pump(60); keybd_event(0x47, 0x22, 2, IntPtr.Zero); Pump(60);
            keybd_event(0x78, 0x43, 0, IntPtr.Zero); keybd_event(0x78, 0x43, 2, IntPtr.Zero); Pump(60); m.StopRecording(false);
            string seq = string.Join(",", m.Events.Where(e => e.Type != Ev.Move).Select(e => e.Type.ToString()));
            Ok(m.Events.Any(e => e.Type == Ev.Move) && seq == "Down,Up,KeyDown,KeyUp", "kayit: " + seq + " (kisayol tusu haric)");
            int k = keys(), d = downs(); m.Play(2, 0); PumpUntil(() => !m.Playing, 5000); Pump(150);
            Ok(keys() - k == 2 && downs() - d == 2, "kaydedilen makro 2 kez oynatildi");
        }
        static void MacroTest()
        {
            MacroEngine m = new MacroEngine(); Native.Pt home; Native.GetCursorPos(out home);
            TextBox tb = new TextBox(); int downs = 0, keys = 0; Window w = new Window { Width = 400, Height = 300, Left = 200, Top = 200, Topmost = true, Content = tb, Title = "Khub test" };
            w.PreviewMouseLeftButtonDown += delegate { downs++; };
            // Metin değil tuş olayı sayılır: art arda tıklama çift tık olup yazıyı seçer
            w.PreviewKeyDown += delegate(object o, System.Windows.Input.KeyEventArgs e) { if (e.Key == System.Windows.Input.Key.G) keys++; }; w.Show(); w.Activate(); Pump(400);
            Point p = tb.PointToScreen(new Point(100, 100)); int x = (int)p.X, y = (int)p.Y;
            m.Events.Add(new MacroEvent { T = 0, Type = Ev.Move, A = x - 20, B = y });
            m.Events.Add(new MacroEvent { T = 100, Type = Ev.Down, A = x, B = y }); m.Events.Add(new MacroEvent { T = 150, Type = Ev.Up, A = x, B = y });
            int scan; bool ext; Native.ScanOf(0x47, out scan, out ext); // G
            m.Events.Add(new MacroEvent { T = 300, Type = Ev.KeyDown, A = 0x47, B = scan }); m.Events.Add(new MacroEvent { T = 350, Type = Ev.KeyUp, A = 0x47, B = scan }); m.Duration = 400;
            bool hooked = m.StartRecording(); Pump(200); Ok(hooked && m.Recording, "kayit kancasi kuruldu"); m.StopRecording(false);
            m.Events.Clear(); MacroEngine r = new MacroEngine();
            r.Events = new List<MacroEvent> { new MacroEvent { T = 0, Type = Ev.Move, A = x - 20, B = y }, new MacroEvent { T = 100, Type = Ev.Down, A = x, B = y }, new MacroEvent { T = 150, Type = Ev.Up, A = x, B = y },
                new MacroEvent { T = 300, Type = Ev.KeyDown, A = 0x47, B = scan }, new MacroEvent { T = 350, Type = Ev.KeyUp, A = 0x47, B = scan } }; r.Duration = 400;
            // Isınma: pencere odağı otursun, ölçüm sonra başlasın
            r.Play(1, 0); PumpUntil(() => !r.Playing, 5000); Pump(300); downs = keys = 0;
            for (int i = 0; i < 4; i++) { r.Play(3, 0); PumpUntil(() => !r.Playing, 5000); Pump(150); Ok(keys == 3 && downs == 3, "tekrar " + i + ": " + keys + " tus, " + downs + " tik"); downs = keys = 0; }
            Stopwatch s = Stopwatch.StartNew(); r.Play(3, 0); PumpUntil(() => !r.Playing, 5000); double t1 = s.ElapsedMilliseconds; Pump(150);
            Native.Pt c; Native.GetCursorPos(out c);
            Ok(downs == 3, "makro 3 kez tikladi (" + downs + ")"); Ok(keys == 3, "makro 3 kez tusa basti (" + keys + ")");
            Ok(Math.Abs(c.X - x) <= 1 && Math.Abs(c.Y - y) <= 1, "imlec dogru noktada"); Ok(Math.Abs(t1 - 1150) < 150, "1x sure ~1150 ms (" + t1 + ")");
            r.Speed = 2; s.Restart(); r.Play(3, 0); PumpUntil(() => !r.Playing, 5000); Ok(Math.Abs(s.ElapsedMilliseconds - 575) < 120, "2x sure ~575 ms (" + s.ElapsedMilliseconds + ")");
            r.Speed = 1; r.Play(0, 0); Pump(700); s.Restart(); r.StopPlaying(); Ok(!r.Playing && s.ElapsedMilliseconds < 100, "sonsuz tekrar aninda durdu");
            RecordTest(() => keys, () => downs);
            w.Close(); Native.MoveTo(home.X, home.Y);
        }
        static void ClickerTest()
        {
            // Fare kancası gönderilen tıklamaları sayar; tuş olarak zararsız F24 kullanılır
            int n = 0; Native.HookProc proc = delegate(int code, IntPtr w, IntPtr l)
            {
                if (code >= 0 && w.ToInt32() == 0x100) { Native.KbHook k = (Native.KbHook)System.Runtime.InteropServices.Marshal.PtrToStructure(l, typeof(Native.KbHook)); if (k.vk == 0x87) n++; }
                return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
            };
            IntPtr h = Native.SetWindowsHookEx(13, proc, Native.GetModuleHandle(null), 0); ClickerEngine e = new ClickerEngine();
            foreach (double cps in new double[] { 10, 50, 200 })
            {
                n = 0; e.Start(new ClickerOptions { Keyboard = true, Code = 0x87, Cps = cps }); Pump(2000); e.Stop(); Pump(100);
                Ok(Math.Abs(n / 2.0 - cps) <= cps * 0.06 + 0.5, cps + " CPS istendi, olculen " + (n / 2.0).ToString("0.0"));
            }
            n = 0; e.Start(new ClickerOptions { Keyboard = true, Code = 0x87, Cps = 50, Limit = 7 }); PumpUntil(() => !e.Running, 3000); Pump(100); Ok(n == 7, "tiklama siniri 7 (" + n + ")");
            n = 0; e.Start(new ClickerOptions { Keyboard = true, Code = 0x87, Cps = 50, HoldKey = 0x86 }); Pump(200); Ok(n == 0 && !e.Running, "basili tut kipi: tus basili degilken durur");
            Native.UnhookWindowsHookEx(h); GC.KeepAlive(proc);
        }
    }
}
