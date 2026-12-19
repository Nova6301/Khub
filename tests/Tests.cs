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
                if (mode == "unit") { CleanerTests(tmp); ParseTests(); MacroFile(tmp); }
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
            Directory.Delete(root + @"\link");
        }
        static void ParseTests()
        {
            string e, a; Apps.Split("\"C:\\A b\\un.exe\" /x 1", out e, out a); Ok(e == @"C:\A b\un.exe" && a == "/x 1", "kaldirma komutu: tirnakli");
            Apps.Split(@"C:\Windows\System32\cmd.exe /c x", out e, out a); Ok(e.EndsWith("cmd.exe") && a == "/c x", "kaldirma komutu: tirnaksiz");
            Apps.Split("MsiExec.exe /I{ABC}", out e, out a); Ok(e == "MsiExec.exe" && a == "/I{ABC}", "kaldirma komutu: msi");
            Ok(MainWindow.SpeedOf(0) == 1 && MainWindow.SpeedOf(10) == 10 && MainWindow.SpeedOf(-10) == 0.1, "hiz olcegi");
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
            Directory.CreateDirectory(shots); MainWindow mw = new MainWindow("0"); mw.Window.Left = -5000; mw.Window.WindowStartupLocation = WindowStartupLocation.Manual; mw.Window.ShowInTaskbar = false; mw.Window.ShowActivated = false; mw.Window.Show();
            PumpUntil(() => ((Button)mw.Window.FindName("CScan")).IsEnabled, 25000); ((ListBox)mw.Window.FindName("CList")).SelectedIndex = 0;
            Pump(300); Shot(mw.Window, shots + @"\0.png");
            ListBox nav = (ListBox)mw.Window.FindName("Nav");
            for (int i = 1; i < 7; i++)
            {
                nav.SelectedIndex = i;
                if (i == 2) { Pump(1000); PumpUntil(() => ((TextBlock)mw.Window.FindName("AInfo")).Text.Contains("toplam"), 25000); }
                if (i == 3) { PumpUntil(() => ((Button)mw.Window.FindName("SCopy")).IsEnabled, 30000); Pump(2300); }
                if (i == 4) PumpUntil(() => ((Button)mw.Window.FindName("DRefresh")).IsEnabled, 30000);
                Pump(500); Shot(mw.Window, shots + "\\" + i + ".png");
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
