using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Controls;

namespace Khub
{
    internal static partial class Tests
    {
        /// A part that does nothing but can count errors, fail or run
        class Mock : StressTest { public int ErrorsAt = -1; public string Bad; protected override void Run() { if (Bad != null) { Fail = Bad; return; } Stopwatch w = Stopwatch.StartNew(); bool did = false; while (!stop.WaitOne(10)) if (!did && ErrorsAt >= 0 && w.ElapsedMilliseconds > ErrorsAt) { did = true; Error(3, null); } } }
        static FullTest Play(bool together, Action<Dictionary<string, Mock>> set, Func<string, double> heat = null, int seconds = 4)
        {
            Dictionary<string, Mock> m = new[] { "cpu", "ram", "gpu", "vram", "disk" }.ToDictionary(x => x, x => new Mock()); if (set != null) set(m);
            FullTest t = new FullTest { Together = together, Seconds = seconds, Tick = 20, Rest = 5, Dir = Path.GetTempPath(), Heat = heat ?? (x => x == "cpu" ? 70 : x == "gpu" ? 65 : 0), Make = () => m.Select(k => new FullTest.Part { Id = k.Key, Test = k.Value }).ToList() }; t.Start(); return t;
        }
        static void FullTests(string shot)
        {
            string mark = Path.Combine(Settings.Dir, "full-test.txt"); Func<FullTest, string> head = f => f.Result.Split('\n')[0].Trim();
            FullTest fine = Play(false, null), ram = Play(false, m => m["ram"].ErrorsAt = 60), psu = Play(false, m => m["gpu"].ErrorsAt = 1500, null, 8), none = Play(true, m => m["vram"].Bad = "no memory");
            FullTest cut = Play(false, null, null, 40); Thread.Sleep(300); bool written = File.Exists(mark); cut.Stop(); foreach (FullTest f in new[] { fine, ram, psu, none, cut }) f.Wait(15000);
            Ok(fine.Clean && fine.Finished && head(fine) == L.T("ft_v_ok") && fine.Result.Contains("70 °C") && fine.Parts.All(p => p.Done), "full test: nothing found: " + head(fine));
            Ok(!ram.Clean && ram.Errors == 3 && head(ram).Contains(L.T("st_ram")) && ram.Where == L.T("st_ram") && ram.Parts.Count(p => p.Bad > 0) == 1, "full test: names the faulty part: " + head(ram));
            Ok(psu.AllBad == 3 && psu.Parts.All(p => p.Bad == 0) && head(psu).Contains(L.T("st_gpu")) && head(psu) != L.T("ft_v_ok"), "full test: errors only together: " + head(psu));
            Ok(none.Finished && head(none) == L.T("ft_v_part") && none.Result.Contains("no memory"), "full test: a part that cannot run is told"); Ok(written && !File.Exists(mark) && head(cut) == L.T("ft_stopped") && !cut.Clean, "full test: stopped by hand leaves no mark");
            // the safety stops need three and twelve seconds
            DateTime t0 = DateTime.UtcNow; FullTest hot = Play(false, null, x => x == "cpu" ? 101 : 60, 80), blind = Play(true, null, x => x == "gpu" ? ((DateTime.UtcNow - t0).TotalSeconds < 1 ? 60 : 0) : x == "cpu" ? 60 : 0, 40);
            Thread.Sleep(4500); Ok(hot.Parts[0].Hot && hot.Parts[1].Test.Running, "full test: too hot stops that part and goes on"); hot.Stop(); blind.Wait(20000); Ok(blind.Finished && head(blind) == L.T("ft_v_blind") && (DateTime.UtcNow - t0).TotalSeconds < 18, "full test: ends when the temperature is lost"); hot.Wait(5000);
            // the PC went off
            Directory.CreateDirectory(Settings.Dir); string dir = Path.Combine(Settings.Dir, "d"); Directory.CreateDirectory(dir); Action<string, string> left = (step, all) => File.WriteAllText(mark, DateTime.UtcNow.AddMinutes(-5).ToString("o") + "\n" + step + "\n" + all + "\n" + dir); string own = Path.Combine(dir, "Khub-disk-test-1.tmp"), other = Path.Combine(dir, "mine.tmp"); File.WriteAllText(own, ""); File.WriteAllText(other, "");
            left("gpu", "0"); string c = FullTest.Cut(DateTime.UtcNow); Ok(c != null && c.Contains(L.T("st_gpu")) && !File.Exists(mark) && !File.Exists(own) && File.Exists(other), "switched off: " + c); left("all", "0"); c = FullTest.Cut(DateTime.UtcNow); Ok(c == L.T("ft_c_all"), "switched off: " + c); left("all", "1"); Ok(FullTest.Cut(DateTime.UtcNow) == L.T("ft_c_now"), "switched off: all at once says nothing about single parts");
            left("cpu", "0"); Ok(FullTest.Cut(DateTime.UtcNow.AddHours(-3)) == null && !File.Exists(mark), "only Khub was closed: no false alarm"); File.WriteAllText(mark, "x"); Ok(FullTest.Cut(DateTime.UtcNow) == null, "damaged mark is ignored"); Ok(Math.Abs((FullTest.Booted - DateTime.UtcNow).TotalDays) < 400 && FullTest.Booted < DateTime.UtcNow, "start of Windows: " + FullTest.Booted.ToLocalTime());
            Lines(); DiskPages(shot);
        }
        /// A driver that hangs, throws and comes back
        static void Lines()
        {
            ManualResetEvent hang = new ManualResetEvent(true); int n = 40; bool fail = false; SensorHub.TestGpu = () => { hang.WaitOne(); if (fail) throw new InvalidOperationException("driver"); SensorHub.GpuTemp = ++n; return true; };
            try
            {
                SensorHub.Poll(); Ok(SensorHub.GpuTemp > 40, "readings: normal"); hang.Reset(); Stopwatch w = Stopwatch.StartNew(); double cpu = 0; int polls = 0; long worst = 0; while (w.ElapsedMilliseconds < 8000) { long a = w.ElapsedMilliseconds; List<object[]> r = SensorHub.Poll(); worst = Math.Max(worst, w.ElapsedMilliseconds - a); polls++; cpu = SensorHub.CpuLoad; Thread.Sleep(300); if (r.Count < 5) break; }
                Ok(SensorHub.GpuTemp == 0 && polls > 8 && worst < 4000 && !double.IsNaN(cpu) && SensorHub.RamLoad > 0, "readings: a hanging graphics driver holds up nothing else (" + polls + " readings, slowest " + worst + " ms), its old value is not shown"); w.Restart(); SensorHub.GpuTempOnly(); Ok(w.ElapsedMilliseconds < 200, "readings: no more waiting for it"); hang.Set(); Thread.Sleep(100); SensorHub.Poll(); Ok(SensorHub.GpuTemp > 40, "readings: the driver is back: " + SensorHub.GpuTemp);
                fail = true; Thread.Sleep(5200); SensorHub.Poll(); Ok(SensorHub.GpuTemp == 0 && SensorHub.RamLoad > 0, "readings: a source that throws loses only its own values"); fail = false; SensorHub.Poll(); Ok(SensorHub.GpuTemp > 40, "readings: works again");
            }
            finally { SensorHub.TestGpu = null; hang.Set(); }
        }
        /// System information and Disk health next to each other, with the real drives
        static void DiskPages(string shot)
        {
            MainWindow.TestMode = true; MainWindow.LiveDisks = true; MainWindow mw = Open("13"); mw.Go(3); Func<List<Row>> a = () => ((IEnumerable<Section>)((ItemsControl)mw.Window.FindName("SList")).ItemsSource ?? new Section[0]).SelectMany(x => x.All).Where(x => x.Disk >= 0).ToList(), b = () => ((IEnumerable<DiskItem>)((ItemsControl)mw.Window.FindName("DDisks")).ItemsSource ?? new DiskItem[0]).SelectMany(x => x.Rows).Where(x => x.Disk >= 0).ToList();
            PumpUntil(() => a().Count > 0 && ((Button)mw.Window.FindName("SCopy")).IsEnabled, 40000); mw.Go(4); PumpUntil(() => b().Count > 0, 30000); foreach (Row r in a()) r.Value = "1 °C"; Pump(2500); List<Row> x1 = a(), x2 = b(); Note(string.Join(", ", x1.Select(r => r.Disk + ": " + r.Value)) + " | " + string.Join(", ", x2.Select(r => r.Disk + ": " + r.Value)));
            if (x1.Count == 0 && x2.Count == 0) Note("no drive gives a temperature here"); else Ok(x1.Count == x2.Count && x1.All(r => r.Value != "1 °C" && x2.Any(q => q.Disk == r.Disk && q.Value == r.Value)), "drive temperature is the same on both pages and stays fresh");
            mw.Go(13); Pump(1200); if (shot != null) { ItemsControl t = (ItemsControl)mw.Window.FindName("TCards"); StressCard c = (StressCard)t.Items[0]; Shot(mw.Window, shot + @"\full.png"); FullTest f = Play(false, m => m["ram"].ErrorsAt = 60); f.Wait(15000); c.Before = f.Result; c.Refresh(); Pump(300); Shot(mw.Window, shot + @"\full-end.png"); } mw.Window.Close();
        }
        /// Real load on the graphics card while the values are read as the test page does
        static void Freeze(int seconds)
        {
            SensorHub.Poll(); foreach (StressTest st in new StressTest[] { new GpuStress(), new VramTest() }) { st.Start(); Stopwatch w = Stopwatch.StartNew(); List<string> seen = new List<string>(); long worst = 0; int n = 0; while (w.Elapsed.TotalSeconds < seconds) { long a = w.ElapsedMilliseconds; SensorHub.Poll(); worst = Math.Max(worst, w.ElapsedMilliseconds - a); n++; seen.Add(SensorHub.GpuTemp + "/" + SensorHub.GpuHot + "/" + SensorHub.GpuWatts.ToString("0")); Thread.Sleep(700); } st.Stop(); st.Wait(8000); Ok(st.Errors == 0 && st.Fail == null && seen.Distinct().Count() > 2, st.GetType().Name + ": " + n + " readings, slowest " + worst + " ms, " + st.Info + " " + st.Fail); Note(string.Join("  ", seen)); }
        }
        /// The mouse of the input test with every button, the wheel in both directions
        static void MousePage(string shots, bool en)
        {
            MainWindow.TestMode = true; L.Lang = en ? 1 : 0; Settings.Set("theme", Environment.GetEnvironmentVariable("KHUB_THEME") ?? Theme.Default); Directory.CreateDirectory(shots); MainWindow mw = Open("15"); mw.Go(15); Pump(900); MouseView v = (MouseView)mw.Window.FindName("IMouseView"); string t = Settings.Get("theme", ""); Shot(mw.Window, shots + @"\" + t + "-none.png");
            for (int b = 0; b < 5; b++) { mw.MousePress(b); Pump(350); bool one = Enumerable.Range(0, 5).All(k => k == b ? v.Glow(k) > 0.9 : v.Glow(k) < 0.05); Ok(one, "mouse picture: only button " + b + " is lit"); if (en || b == 0 || b > 2) Shot(mw.Window, shots + @"\" + t + "-" + b + ".png"); mw.MouseRelease(b); Pump(700); }
            double a = v.Angle; mw.MouseTurn(2); Pump(160); Shot(mw.Window, shots + @"\" + t + "-up.png"); Pump(500); Ok(v.Angle > a + 40, "wheel turns up"); a = v.Angle; mw.MouseTurn(-2); Pump(160); Shot(mw.Window, shots + @"\" + t + "-down.png"); Pump(500); Ok(v.Angle < a - 40, "wheel turns down"); mw.Window.Close();
        }
        /// The real full test, short
        static void FullReal(int seconds, bool together) { FullTest f = new FullTest { Seconds = seconds, Together = together, Dir = Path.GetTempPath() }; f.Start(); string last = ""; while (f.Running) { SensorHub.Poll(); if (f.Info != last) { last = f.Info; Note(last); } Thread.Sleep(1500); } Console.WriteLine(f.Result); Ok(f.Finished && f.Errors == 0, "full test ran"); }
    }
}
