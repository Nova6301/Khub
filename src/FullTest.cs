using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Khub
{
    /// Loads every part and names the one that is at fault: first one after the other, then all together.
    /// The step is written to the disk first, so that a PC that switches off in the middle still tells during which part it did.
    internal class FullTest : StressTest
    {
        internal class Part { public string Id, Fail; public StressTest Test; public long Bad; public double Max; public bool Hot, Blind, Done; public string Name { get { return L.T("st_" + Id); } } }
        public bool Together; public int Seconds = 480; public string Dir; public Action Before;
        internal Func<List<Part>> Make; internal Func<string, double> Heat = Temp; internal int Tick = 250, Rest = 4000; // the tests replace these
        public string Result = ""; public bool Clean; internal List<Part> Parts = new List<Part>(); internal long AllBad; internal List<string> AllWhere = new List<string>(); internal Part AllHot;
        static string Mark { get { return Path.Combine(Settings.Dir, "full-test.txt"); } }

        List<Part> Real()
        {
            return new List<Part> {
                new Part { Id = "cpu", Test = new CpuStress() }, new Part { Id = "ram", Test = new RamStress { Share = Together ? 0.7 : 0.9 } }, new Part { Id = "gpu", Test = new GpuStress() },
                new Part { Id = "vram", Test = new VramTest { Share = Together ? 0.7 : 0.9 } }, new Part { Id = "disk", Test = new DiskTest { Dir = Dir, Loop = true, Size = 1L << 30 } } };
        }
        static double Temp(string id) { return id == "cpu" ? SensorHub.CpuTempC : id == "gpu" || id == "vram" ? SensorHub.GpuTemp : 0; }
        static bool TooHot(string id, double t) { return id == "cpu" ? t >= 100 : (id == "gpu" || id == "vram") && (t >= 95 || SensorHub.GpuHot >= 108); }

        protected override void Run()
        {
            Result = ""; Clean = false; AllBad = 0; AllHot = null; AllWhere.Clear(); if (Before != null) Before(); Parts = (Make ?? Real)(); bool ended = false;
            try
            {
                if (!Together)
                {
                    int each = Math.Max(1, Seconds / 8);
                    for (int i = 0; i < Parts.Count && !Stopping; i++) { Step(new List<Part> { Parts[i] }, each, i, Parts.Count + 1, i * each); stop.WaitOne(Rest); }
                }
                List<Part> good = Parts.Where(p => p.Fail == null && p.Bad == 0 && !p.Hot && !p.Blind).ToList(); // a part that failed alone would only hide the others
                if (!Stopping && good.Count > 1) { int all = Together ? Seconds : Math.Max(1, Seconds * 3 / 8); Step(good, all, Together ? 0 : Parts.Count, Together ? 1 : Parts.Count + 1, Seconds - all); }
                ended = !Stopping;
            }
            finally { Clear(); }
            Progress = -1; Result = Report(ended); Info = Result; Clean = ended && Errors == 0 && AllHot == null && !Parts.Any(p => p.Hot || p.Blind || p.Fail != null);
        }
        /// Runs these parts at the same time and watches errors and heat
        void Step(List<Part> list, int seconds, int index, int count, int before)
        {
            bool all = list.Count > 1; string what = all ? L.T("ft_all") : list[0].Name; Save(all ? "all" : list[0].Id); Dictionary<Part, long> old = list.ToDictionary(p => p, p => 0L); Dictionary<Part, double> cool = list.ToDictionary(p => p, p => 0.0); /* when it was last cool enough */ HashSet<Part> seen = new HashSet<Part>();
            foreach (Part p in list) p.Test.Start(); System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew(), lost = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                while (!Stopping && w.Elapsed.TotalSeconds < seconds && list.Any(p => p.Test.Running))
                {
                    stop.WaitOne(Tick); List<string> heat = new List<string>();
                    foreach (Part p in list)
                    {
                        long e = p.Test.Errors; if (e > old[p]) { Error(e - old[p], p.Name); if (all) { AllBad += e - old[p]; if (!AllWhere.Contains(p.Name)) AllWhere.Add(p.Name); } else p.Bad = e; old[p] = e; }
                        double t = Heat(p.Id); if (t > 0) { seen.Add(p); p.Max = Math.Max(p.Max, t); heat.Add((p.Id == "cpu" ? L.T("st_cpu") : L.T("st_gpu")) + " " + t.ToString("0") + " °C"); }
                        double now = w.Elapsed.TotalSeconds; if (!TooHot(p.Id, t)) cool[p] = now; if (now - cool[p] >= 3) { p.Hot = true; if (all) AllHot = p; return; }
                    }
                    if (seen.Any(p => Heat(p.Id) <= 0)) { if (lost.Elapsed.TotalSeconds > 12) { foreach (Part p in seen.Where(p => Heat(p.Id) <= 0)) p.Blind = true; return; } } else lost.Restart(); // without a temperature nothing would stop an overheating part
                    double left = Math.Max(0, seconds - w.Elapsed.TotalSeconds); Progress = 100.0 * (before + Math.Min(seconds, w.Elapsed.TotalSeconds)) / Seconds;
                    Info = string.Format(L.T("ft_info"), index + 1, count, what, TimeSpan.FromSeconds(left).ToString(@"m\:ss")) + (heat.Count > 0 ? " · " + string.Join(" · ", heat.Distinct()) : "");
                }
                if (!all) list[0].Done = !Stopping;
            }
            finally { foreach (Part p in list) p.Test.Stop(); foreach (Part p in list) { p.Test.Wait(8000); if (p.Test.Fail != null) p.Fail = p.Test.Fail; } }
        }

        // ---- What it means ----
        internal string Report(bool ended)
        {
            StringBuilder b = new StringBuilder(); if (!ended) b.AppendLine(L.T("ft_stopped")); else b.AppendLine(Verdict());
            foreach (Part p in Parts)
            {
                string s = p.Fail != null ? L.T("st_failed") + " (" + p.Fail + ")" : p.Bad > 0 ? string.Format(L.T("st_err"), p.Bad.ToString("N0")) : p.Hot ? L.T("ft_hot") : p.Blind ? L.T("ft_blind") : p.Done || Together && ended ? AllWhere.Contains(p.Name) ? L.T("ft_onlyall") : L.T("st_ok") : L.T("ft_not");
                b.AppendLine("• " + p.Name + ": " + s + (p.Max > 0 ? " · " + string.Format(L.T("ft_max"), p.Max.ToString("0")) : ""));
            }
            return b.ToString().TrimEnd();
        }
        string Verdict()
        {
            List<Part> bad = Parts.Where(p => p.Bad > 0).ToList(); if (bad.Count > 0) return string.Format(L.T("ft_v_bad"), string.Join(", ", bad.Select(p => p.Name))) + " " + L.T("ft_t_" + bad[0].Id);
            Part hot = AllHot ?? Parts.FirstOrDefault(p => p.Hot); if (hot != null) return string.Format(L.T("ft_v_hot"), hot.Name);
            if (AllBad > 0) return string.Format(L.T(Together ? "ft_v_now" : "ft_v_all"), string.Join(", ", AllWhere)); if (Parts.Any(p => p.Blind)) return L.T("ft_v_blind"); if (Parts.All(p => p.Fail != null)) return L.T("st_failed");
            return L.T(Parts.Any(p => p.Fail != null) ? "ft_v_part" : "ft_v_ok");
        }

        // ---- A PC that switches off in the middle ----
        void Save(string step)
        {
            try
            {
                Directory.CreateDirectory(Settings.Dir); byte[] d = Encoding.UTF8.GetBytes(DateTime.UtcNow.ToString("o") + "\n" + step + "\n" + (Together ? "1" : "0") + "\n" + Dir);
                using (FileStream f = new FileStream(Mark, FileMode.Create, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough)) { f.Write(d, 0, d.Length); f.Flush(true); }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        static void Clear() { try { File.Delete(Mark); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        /// What the last full test left when the PC went off during it; null when it ended in a normal way
        internal static string Cut(DateTime booted)
        {
            try
            {
                if (!File.Exists(Mark)) return null; string[] l = File.ReadAllLines(Mark); Clear(); DateTime at; if (l.Length < 4 || !DateTime.TryParse(l[0], null, System.Globalization.DateTimeStyles.RoundtripKind, out at)) return null;
                if (Directory.Exists(l[3])) foreach (string f in Directory.GetFiles(l[3], "Khub-disk-test-*.tmp")) try { if (File.GetCreationTimeUtc(f) >= at.AddMinutes(-90)) File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                if (booted <= at) return null; // only Khub was closed, the PC went on
                if (l[1] == "all") return L.T(l[2] == "1" ? "ft_c_now" : "ft_c_all"); if (!new[] { "cpu", "ram", "gpu", "vram", "disk" }.Contains(l[1])) return null; return string.Format(L.T("ft_c_one"), L.T("st_" + l[1])) + " " + L.T("ft_t_" + l[1]);
            }
            catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        internal static DateTime Booted { get { return DateTime.UtcNow.AddMilliseconds(-(double)GetTickCount64()); } }
    }
}
