using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Khub
{
    /// Base of all load tests: each one runs, stops and counts errors on its own.
    internal abstract class StressTest
    {
        public static bool Inject; // tests only: damages one value to prove that errors are found
        protected readonly ManualResetEvent stop = new ManualResetEvent(false); Thread main; readonly Stopwatch clock = new Stopwatch(); long errors; volatile string info = "", fail, where;
        static int running; /// True while any load test runs
        public static bool Any { get { return Thread.VolatileRead(ref running) > 0; } }
        public volatile bool Running; public bool Finished; public double Progress = -1;
        public long Errors { get { return Interlocked.Read(ref errors); } }
        public string Info { get { return info; } protected set { info = value; } }
        public string Fail { get { return fail; } protected set { fail = value; } }
        public string Where { get { return where; } }
        public TimeSpan Elapsed { get { return clock.Elapsed; } }
        protected bool Stopping { get { return stop.WaitOne(0); } }
        protected void Error(long n, string at) { Interlocked.Add(ref errors, n); if (at != null) where = at; }
        public void Start()
        {
            if (Running) return; stop.Reset(); Interlocked.Exchange(ref errors, 0); info = ""; fail = null; where = null; Finished = false; Progress = -1; clock.Restart(); Running = true; Interlocked.Increment(ref running);
            main = new Thread(delegate() { try { Run(); Finished = !Stopping && fail == null; } catch (OutOfMemoryException) { fail = L.T("st_nomem"); } catch (Exception e) { fail = e.Message; } finally { clock.Stop(); Running = false; Interlocked.Decrement(ref running); } });
            main.IsBackground = true; main.Start();
        }
        public void Stop() { stop.Set(); }
        public bool Wait(int ms) { return main == null || main.Join(ms); }
        protected abstract void Run();

        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern UIntPtr SetThreadAffinityMask(IntPtr t, UIntPtr mask);
        protected static void Pin(int core) { if (core < 64) SetThreadAffinityMask(GetCurrentThread(), new UIntPtr(1UL << core)); }
        protected void Parallel(int n, Action<int> work)
        {
            Thread[] t = Enumerable.Range(0, n).Select(i => new Thread(delegate() { try { work(i); } catch (Exception e) { Fail = e.Message; stop.Set(); } }) { IsBackground = true, Priority = ThreadPriority.Lowest }).ToArray();
            foreach (Thread x in t) x.Start(); foreach (Thread x in t) x.Join();
        }
        [DllImport("kernel32.dll", SetLastError = true)] protected static extern IntPtr VirtualAlloc(IntPtr a, UIntPtr size, uint type, uint protect);
        [DllImport("kernel32.dll")] protected static extern bool VirtualFree(IntPtr a, UIntPtr size, uint type);
        protected static IntPtr Alloc(long size) { IntPtr p = VirtualAlloc(IntPtr.Zero, new UIntPtr((ulong)size), 0x3000, 4); if (p == IntPtr.Zero) throw new OutOfMemoryException(); return p; }
        protected static void Free(IntPtr p) { if (p != IntPtr.Zero) VirtualFree(p, UIntPtr.Zero, 0x8000); }
    }

    /// Repeats a calculation with a known result on every thread. A different result means the CPU is unstable.
    internal class CpuStress : StressTest
    {
        public bool Light; // half of the threads, one on every core
        public bool OneByOne; // one core at a time, which boosts higher and finds the weak core
        protected override void Run()
        {
            ulong reference = Block(); if (Block() != reference) { Error(1, null); return; } int n = Environment.ProcessorCount; long blocks = 0; Stopwatch sw = Stopwatch.StartNew(); if (Inject) reference ^= 1;
            Action<int> check = core => { if (Block() != reference) Error(1, L.T("sn_thread") + " " + core); Interlocked.Increment(ref blocks); };
            if (OneByOne)
            {
                Parallel(1, x =>
                {
                    for (int c = 0; !Stopping; c = (c + 1) % n) { Pin(c); Stopwatch t = Stopwatch.StartNew(); Info = L.T("sn_thread") + " " + c + " / " + (n - 1); while (t.ElapsedMilliseconds < 6000 && !Stopping) check(c); }
                });
                return;
            }
            int use = Light ? Math.Max(1, n / 2) : n; Parallel(use, c => { Pin(Light && n > 1 ? c * 2 : c); while (!Stopping) { check(c); if (c == 0) Info = string.Format(L.T("st_cpu_info"), use, (Interlocked.Read(ref blocks) / Math.Max(0.1, sw.Elapsed.TotalSeconds)).ToString("N0")); } });
        }
        /// About 10 ms of floating point rotations in the L1 cache plus integer hashing
        public static void Work() { Block(); }
        static unsafe ulong Block()
        {
            const int N = 1024; double* x = stackalloc double[N]; double* y = stackalloc double[N]; for (int i = 0; i < N; i++) { x[i] = i * 0.001; y[i] = 1 - i * 0.0005; }
            const double c = 0.99995000041666526, s = 0.0099998333341666645; ulong h = 0x9E3779B97F4A7C15;
            for (int r = 0; r < 6000; r++)
            {
                for (int i = 0; i < N; i += 4)
                {
                    double a0 = x[i], a1 = x[i + 1], a2 = x[i + 2], a3 = x[i + 3], b0 = y[i], b1 = y[i + 1], b2 = y[i + 2], b3 = y[i + 3];
                    x[i] = a0 * c + b0 * s; x[i + 1] = a1 * c + b1 * s; x[i + 2] = a2 * c + b2 * s; x[i + 3] = a3 * c + b3 * s; y[i] = b0 * c - a0 * s; y[i + 1] = b1 * c - a1 * s; y[i + 2] = b2 * c - a2 * s; y[i + 3] = b3 * c - a3 * s;
                }
                h = (h ^ (ulong)r) * 0xFF51AFD7ED558CCD; h ^= h >> 33;
            }
            for (int i = 0; i < N; i++) { h = (h ^ (ulong)BitConverter.DoubleToInt64Bits(x[i])) * 0xC4CEB9FE1A85EC53; h ^= h >> 29; h += (ulong)BitConverter.DoubleToInt64Bits(y[i]); }
            return h;
        }
    }

    /// Fills free memory with patterns and reads them back.
    internal class RamStress : StressTest
    {
        public double Share = 0.7; public long MaxBytes = long.MaxValue;
        static ulong Pattern(int pass, ulong i)
        {
            switch (pass % 6)
            {
                case 0: return 0; case 1: return ulong.MaxValue; case 2: return (i & 1) == 0 ? 0xAAAAAAAAAAAAAAAA : 0x5555555555555555; case 3: return 1UL << (int)((i + (ulong)pass) & 63); case 4: return i * 8;
                default: ulong h = (i + (ulong)pass) * 0x9E3779B97F4A7C15; return h ^ (h >> 31);
            }
        }
        protected override unsafe void Run()
        {
            Native.MemStatus m = new Native.MemStatus(); m.len = (uint)Marshal.SizeOf(m); Native.GlobalMemoryStatusEx(ref m);
            long total = Math.Min(MaxBytes, Math.Min((long)(m.avail * Share), (long)m.avail - (768L << 20))); if (total < 64L << 20) throw new OutOfMemoryException();
            int n = Math.Min(8, Environment.ProcessorCount); long part = total / n & ~0xFFFFFL; IntPtr[] mem = new IntPtr[n]; long done = 0; Stopwatch sw = Stopwatch.StartNew(); int passes = 0; bool inject = Inject;
            try
            {
                for (int i = 0; i < n; i++) mem[i] = Alloc(part);
                for (int pass = 0; !Stopping; pass++)
                {
                    int ps = pass; foreach (bool write in new bool[] { true, false })
                    {
                        bool w = write; Parallel(n, t =>
                        {
                            ulong* p = (ulong*)mem[t]; long words = part / 8; const long Step = 131072; ulong b = (ulong)t << 40;
                            for (long at = 0; at < words && !Stopping; at += Step)
                            {
                                long end = Math.Min(words, at + Step);
                                if (w) for (long i = at; i < end; i++) p[i] = Pattern(ps, b + (ulong)i);
                                else { long bad = 0; for (long i = at; i < end; i++) if (p[i] != Pattern(ps, b + (ulong)i)) bad++; if (bad > 0) Error(bad, null); }
                                long d = Interlocked.Add(ref done, (end - at) * 8);
                                if (t == 0) { Info = string.Format(L.T("st_ram_info"), Util.Size(part * n), Util.Size((long)(d / Math.Max(0.1, sw.Elapsed.TotalSeconds))), passes); Progress = 100.0 * (at + Step) / words; }
                            }
                        });
                        if (w && inject) { ((byte*)mem[0])[12345] ^= 4; inject = false; }
                        if (Stopping) return;
                    }
                    passes++;
                }
            }
            finally { foreach (IntPtr p in mem) Free(p); }
        }
    }

    /// Speed and data check of a drive with a temporary file, past the Windows cache.
    internal class DiskTest : StressTest
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string n, uint a, uint s, IntPtr x, uint d, uint f, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, IntPtr b, int n, out int r, IntPtr o);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle h, IntPtr b, int n, out int r, IntPtr o);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFilePointerEx(SafeFileHandle h, long at, out long now, uint m);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint c, IntPtr i, int il, byte[] o, int ol, out int r, IntPtr ov);
        public string Dir; public long Size = 1L << 30; public int Surface = -1; public string SurfaceFile; // Surface: physical disk number
        public bool Loop; // reads the file again and again; it is written only once, to spare the drive
        public double SeqRead, SeqWrite, RndRead, RndWrite, RndReadQ; public long Slow;
        const int Big = 1 << 20;

        static SafeFileHandle Open(string p, bool write, bool create)
        {
            SafeFileHandle h = CreateFile(p, write ? 0xC0000000 : 0x80000000u, 3 | 4, IntPtr.Zero, create ? 2u : 3u, 0x20000000u | (write ? 0x80000000u : 0), IntPtr.Zero); if (h.IsInvalid) throw new Win32Exception(); return h;
        }
        static void Io(SafeFileHandle h, bool write, long at, IntPtr b, int n) { long x; int r; if (!SetFilePointerEx(h, at, out x, 0) || !(write ? WriteFile(h, b, n, out r, IntPtr.Zero) : ReadFile(h, b, n, out r, IntPtr.Zero)) || r != n) throw new Win32Exception(); }
        static unsafe void Fill(IntPtr b, int n, long at) { ulong* p = (ulong*)b; for (int i = 0; i < n / 8; i++) { ulong h = ((ulong)at + (ulong)i * 8) * 0x9E3779B97F4A7C15; p[i] = h ^ (h >> 29); } }
        static unsafe long Verify(IntPtr b, int n, long at) { ulong* p = (ulong*)b; long bad = 0; for (int i = 0; i < n / 8; i++) { ulong h = ((ulong)at + (ulong)i * 8) * 0x9E3779B97F4A7C15; if (p[i] != (h ^ (h >> 29))) bad++; } return bad; }

        protected override void Run()
        {
            if (Surface >= 0 || SurfaceFile != null) { Scan(); return; }
            if (Dir == null) throw new IOException(L.T("st_nospace")); SeqRead = SeqWrite = RndRead = RndWrite = RndReadQ = 0; if (new DriveInfo(Path.GetPathRoot(Dir)).AvailableFreeSpace < Size + (1L << 30)) throw new IOException(L.T("st_nospace"));
            string f = Path.Combine(Dir, "Khub-disk-test-" + Guid.NewGuid().ToString("N") + ".tmp"); IntPtr b = Alloc(Big);
            try
            {
                Stopwatch io = new Stopwatch(); Info = L.T("st_d_write");
                using (SafeFileHandle h = Open(f, true, true))
                {
                    for (long at = 0; at < Size; at += Big) { if (Stopping) return; Fill(b, Big, at); io.Start(); Io(h, true, at, b, Big); io.Stop(); Progress = 40.0 * at / Size; SeqWrite = (at + Big) / io.Elapsed.TotalSeconds; }
                    if (Inject) { Fill(b, 4096, 77 * 4096); Marshal.WriteByte(b, 9, (byte)(Marshal.ReadByte(b, 9) ^ 1)); Io(h, true, 77 * 4096, b, 4096); }
                }
                Info = L.T("st_d_read"); io.Reset();
                using (SafeFileHandle h = Open(f, false, false))
                    for (long at = 0; at < Size; at += Big) { if (Stopping) return; io.Start(); Io(h, false, at, b, Big); io.Stop(); long bad = Verify(b, Big, at); if (bad > 0) Error(bad, null); Progress = 40 + 40.0 * at / Size; SeqRead = (at + Big) / io.Elapsed.TotalSeconds; }
                if (Loop) using (SafeFileHandle h = Open(f, false, false))
                    for (long n = 0; ; n += Big) { if (Stopping) return; long at = n % Size; Io(h, false, at, b, Big); long bad = Verify(b, Big, at); if (bad > 0) Error(bad, null); Progress = -1; }
                Info = L.T("st_d_rnd"); RndRead = Random(f, 1, false); if (Stopping) return; Progress = 88; RndReadQ = Random(f, 16, false); if (Stopping) return; Progress = 94; RndWrite = Random(f, 1, true); Progress = 100; Info = L.T("st_d_done");
            }
            finally { Free(b); try { File.Delete(f); } catch { } }
        }
        /// 4 KB random access for three seconds, returns operations per second
        double Random(string f, int threads, bool write)
        {
            long ops = 0; Stopwatch sw = Stopwatch.StartNew();
            Parallel(threads, t =>
            {
                IntPtr b = Alloc(4096); Random r = new Random(t * 7919 + 1);
                try { using (SafeFileHandle h = Open(f, write, false)) while (sw.ElapsedMilliseconds < 3000 && !Stopping) { long at = (long)(r.NextDouble() * (Size / 4096 - 1)) * 4096; if (write) Fill(b, 4096, at); Io(h, write, at, b, 4096); Interlocked.Increment(ref ops); } }
                finally { Free(b); }
            });
            return ops / sw.Elapsed.TotalSeconds;
        }
        /// Reads the whole disk once. Never writes.
        void Scan()
        {
            Slow = 0; const int Step = 4 << 20; IntPtr b = Alloc(Step);
            try
            {
                using (SafeFileHandle h = Open(SurfaceFile ?? @"\\.\PhysicalDrive" + Surface, false, false))
                {
                    long size; if (SurfaceFile != null) size = new FileInfo(SurfaceFile).Length; else { byte[] o = new byte[8]; int r; if (!DeviceIoControl(h, 0x7405C, IntPtr.Zero, 0, o, 8, out r, IntPtr.Zero)) throw new Win32Exception(); size = BitConverter.ToInt64(o, 0); }
                    Stopwatch all = Stopwatch.StartNew(), one = new Stopwatch();
                    for (long at = 0; at < size && !Stopping; at += Step)
                    {
                        int n = (int)Math.Min(Step, size - at) & ~4095; if (n == 0) break; one.Restart();
                        try { Io(h, false, at, b, n); } catch (Win32Exception) { for (int k = 0; k < n; k += 65536) try { Io(h, false, at + k, b, Math.Min(65536, n - k)); } catch (Win32Exception) { Error(1, Util.Size(at + k)); } }
                        if (one.ElapsedMilliseconds > 500) Slow++;
                        double done = (at + n) / (double)size, sec = all.Elapsed.TotalSeconds; Progress = 100 * done; Info = string.Format(L.T("st_scan_info"), Util.Size(at + n), Util.Size(size), Util.Size((long)((at + n) / Math.Max(0.1, sec))), TimeSpan.FromSeconds(sec / done * (1 - done)).ToString(@"h\:mm\:ss"), Slow);
                    }
                }
            }
            finally { Free(b); }
        }
    }
}
