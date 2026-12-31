using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace Khub
{
    internal static partial class Tests
    {
        [DllImport("kernel32.dll")] static extern bool GetProcessInformation(IntPtr p, int kind, ref ThrottleState t, int size); [StructLayout(LayoutKind.Sequential)] struct ThrottleState { public uint Version, Control, State; }
        /// The rules, then the real thing on a program of the test's own
        static void ReliefTests(string tmp)
        {
            Func<string, string, Relief.Item> it = (name, path) => new Relief.Item { Name = name, Path = path ?? @"C:\Program Files\X\" + name + ".exe", Ram = 200 << 20, Load = 0.1 };
            Relief.Item a = it("brave", null); a.Window = true; Ok(Relief.CanTrim(a, false) && !Relief.CanCalm(a) && !Relief.CanClose(a), "a waiting browser gives memory back, keeps its speed and stays open"); Ok(!Relief.CanTrim(a, true), "on a hard disk a program with a window keeps its memory");
            a.Front = true; Ok(!Relief.CanTrim(a, false), "the program in use is left alone"); a.Front = false; a.Sound = true; Ok(!Relief.CanTrim(a, false), "a program that plays sound is left alone"); a.Sound = false; a.Load = 5; Ok(!Relief.CanTrim(a, false), "a program that works is left alone");
            Ok(!Relief.CanTrim(it("game", @"D:\SteamLibrary\steamapps\common\Game\game.exe"), false) && !Relief.CanCalm(it("game", @"D:\SteamLibrary\steamapps\common\Game\game.exe")), "games are left alone"); foreach (string n in new[] { "obs64", "kadraj" }) Ok(!Relief.CanTrim(it(n, null), false) && !Relief.CanCalm(it(n, null)), "recorder is left alone: " + n);
            foreach (string n in new[] { "Discord", "node", "cmd", "RadeonSoftware", "TranslucentTB", "NVIDIA Share" }) Ok(!Relief.CanCalm(it(n, null)), "keeps its speed: " + n); Ok(Relief.CanCalm(it("steamwebhelper", null)) && !Relief.CanClose(it("steam", null)) && Relief.CanClose(it("WidgetBoard", null)), "launchers run slower but stay, widgets are closed");
            Ok(!Speed.Protected(@"C:\Program Files\X\a.exe", 1) && Speed.Protected(Environment.SystemDirectory + "\\svchost.exe", 1) && !Relief.Helpers.Any(h => h.Contains("update") || h == "launcher"), "Windows is never touched, updaters are never cut off");
            // a program of our own that holds memory and does nothing
            string exe = Path.Combine(tmp, "khold.exe"); File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location, exe); Process p = Process.Start(new ProcessStartInfo(exe, "hold 300") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }); p.StandardOutput.ReadLine(); p.StandardOutput.ReadLine();
            try
            {
                p.Refresh(); long before = p.WorkingSet64; Relief.Result r = Relief.Run(false, 0, x => x.Pid == p.Id); p.Refresh(); long after = p.WorkingSet64; ThrottleState t = new ThrottleState { Version = 1 }; GetProcessInformation(p.Handle, 4, ref t, 12);
                Ok(r.Trimmed == 1 && before > 250L << 20 && after < 60L << 20 && !p.HasExited, "a waiting program: " + Util.Size(before) + " -> " + Util.Size(after) + ", still running"); Ok(r.Calmed == 1 && (t.State & 1) == 1 && p.PriorityClass == ProcessPriorityClass.BelowNormal, "it runs in the energy saving way"); Ok(Relief.Run(false, 20, x => x.Pid == p.Id).Trimmed == 0, "not asked again at once");
                Relief.Undo(); p.Refresh(); t = new ThrottleState { Version = 1 }; GetProcessInformation(p.Handle, 4, ref t, 12); Ok((t.State & 1) == 0 && p.PriorityClass == ProcessPriorityClass.Normal && Relief.Calmed == 0, "everything is put back when Khub closes");
            }
            finally { try { p.Kill(); p.WaitForExit(3000); } catch { } }
            Stopwatch w = Stopwatch.StartNew(); TimeSpan c0 = Process.GetCurrentProcess().TotalProcessorTime; for (int i = 0; i < 20; i++) Relief.Watch(); Ok((Process.GetCurrentProcess().TotalProcessorTime - c0).TotalMilliseconds < 400, "the look every three seconds costs nothing");
            Relief.Result q = new Relief.Result { Before = 10L << 30, Total = 16L << 30 }; Ok(MainWindow.ReliefText(q, 8L << 30).Contains(L.T("rl_kept")) && MainWindow.ReliefText(q, q.Before).StartsWith(L.T("rl_none")), "text: " + MainWindow.ReliefText(q, 8L << 30));
        }
        /// What it brings on this PC. Nothing is closed.
        static void ReliefReal(int seconds)
        {
            Func<double> cpu = () => { SysInfo.Cpu(); Thread.Sleep(15000); return SysInfo.Cpu(); }; long total; double c0 = cpu(); Relief.Result r = Relief.Run(false, 0); Note("before " + Util.Size(r.Before) + ", trimmed " + r.Trimmed + ", calmed " + r.Calmed);
            Stopwatch w = Stopwatch.StartNew(); foreach (int s in new[] { 5, 20, seconds }) { Thread.Sleep(Math.Max(0, s * 1000 - (int)w.ElapsedMilliseconds)); Note(s + " s: " + Util.Size(Relief.Used(out total))); } double c1 = cpu(); Note("processor " + c0.ToString("0.0") + "% -> " + c1.ToString("0.0") + "%"); Relief.Undo(); Ok(true, "done");
        }
        static void ReliefPage(string to)
        {
            Directory.CreateDirectory(to); MainWindow.TestMode = true; Settings.Set("theme", Environment.GetEnvironmentVariable("KHUB_THEME") ?? Theme.Default); MainWindow mw = Open("11"); mw.Go(11); Pump(3500); Shot(mw.Window, to + @"\home.png"); mw.Go(10); Pump(2500); Shot(mw.Window, to + @"\speed.png");
            ((TextBlock)mw.Window.FindName("RlInfo")).Text = MainWindow.ReliefText(new Relief.Result { Before = 10650L << 20, Total = 16132L << 20, Calmed = 14 }, 8300L << 20); Pump(300); Shot(mw.Window, to + @"\speed-done.png"); mw.Window.Close();
        }
    }
}
