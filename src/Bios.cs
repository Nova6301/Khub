using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Khub
{
    /// The table the BIOS hands to Windows (SMBIOS), read directly and only read. A field the BIOS does not fill in stays empty instead of being guessed.
    internal class Bios
    {
        public class Entry
        {
            public int Type; public byte[] Data; public List<string> Text = new List<string>();
            public int Byte(int at) { return at < Data.Length ? Data[at] : 0; }
            public int Word(int at) { return at + 1 < Data.Length ? BitConverter.ToUInt16(Data, at) : 0; }
            public long Long(int at) { return at + 3 < Data.Length ? BitConverter.ToUInt32(Data, at) : 0; }
            public string Str(int at) { int n = Byte(at); return n < 1 || n > Text.Count ? "" : Real(Text[n - 1]); }
        }
        public class Module { public string Slot, Maker, Part, Type; public long Size; public int Rated, Speed, Ranks; public double Volts; }

        public readonly List<Entry> All = new List<Entry>(); public string Version = "";
        public Entry First(int type) { return All.FirstOrDefault(e => e.Type == type); }

        [DllImport("kernel32.dll", SetLastError = true)] static extern uint GetSystemFirmwareTable(uint provider, uint id, byte[] data, uint size);
        static Bios cached; static bool tried; static readonly object gate = new object();
        /// Null if the BIOS gives no usable table
        public static Bios Read()
        {
            lock (gate)
            {
                if (tried) return cached; tried = true;
                try { uint n = GetSystemFirmwareTable(0x52534D42, 0, null, 0); if (n < 16) return null; byte[] b = new byte[n]; if (GetSystemFirmwareTable(0x52534D42, 0, b, n) != n) return null; Bios t = Parse(b); return cached = t.All.Count > 3 ? t : null; }
                catch { return null; }
            }
        }
        public static Bios Parse(byte[] b)
        {
            Bios r = new Bios { Version = b[1] + "." + b[2] }; int i = 8, end = Math.Min(b.Length, 8 + BitConverter.ToInt32(b, 4));
            while (i + 4 <= end)
            {
                int len = b[i + 1]; if (len < 4 || i + len > end) break; // damaged table: keep what was read so far
                Entry e = new Entry { Type = b[i], Data = new byte[len] }; Array.Copy(b, i, e.Data, 0, len); int s = i + len;
                while (s < end && b[s] != 0) { int z = Array.IndexOf(b, (byte)0, s); if (z < 0) z = end; e.Text.Add(Encoding.UTF8.GetString(b, s, z - s).Trim()); s = z + 1; }
                r.All.Add(e); if (e.Type == 127) break; i = e.Text.Count == 0 ? s + 2 : s + 1;
            }
            return r;
        }
        static readonly string[] Empty = { "to be filled by o.e.m.", "default string", "not specified", "not available", "n/a", "none", "unknown", "undefined", "oem", "o.e.m.", "system manufacturer", "system product name", "system version", "system serial number", "invalid", "empty", "9876543210", "0123456789", "123456789" };
        /// Board makers leave placeholders in fields they did not fill in; these are not information
        public static string Real(string s) { s = (s ?? "").Trim(); return s == "" || Empty.Contains(s.ToLowerInvariant()) || s.All(c => c == '0' || c == ' ') && s.Length > 3 || s.All(c => c == 'F' || c == 'x') ? "" : s; }

        public static string MemType(long t) { switch (t) { case 18: return "DDR"; case 19: case 20: return "DDR2"; case 24: return "DDR3"; case 26: return "DDR4"; case 27: return "LPDDR"; case 28: return "LPDDR2"; case 29: return "LPDDR3"; case 30: return "LPDDR4"; case 32: return "HBM"; case 33: return "HBM2"; case 34: return "DDR5"; case 35: return "LPDDR5"; case 36: return "HBM3"; } return ""; }
        static int Speed(Entry e, int at, int wide) { int v = e.Word(at); return v == 0xFFFF ? (int)(e.Long(wide) & 0x7FFFFFFF) : v; }
        /// Every slot that has a module; sizes in bytes
        public List<Module> Modules()
        {
            List<Module> r = new List<Module>();
            foreach (Entry e in All.Where(x => x.Type == 17))
            {
                int s = e.Word(12); long size = s == 0 || s == 0xFFFF ? 0 : s == 0x7FFF ? (e.Long(28) & 0x7FFFFFFF) << 20 : (s & 0x8000) != 0 ? (long)(s & 0x7FFF) << 10 : (long)s << 20; if (size == 0) continue;
                r.Add(new Module { Slot = e.Str(16), Maker = e.Str(23), Part = e.Str(26), Type = MemType(e.Byte(18)), Size = size, Rated = Speed(e, 21, 84), Speed = Speed(e, 32, 88), Ranks = e.Byte(27) & 15, Volts = e.Word(38) / 1000.0 });
            }
            return r;
        }
        /// Slots on the board and the most memory it takes, in bytes
        public int Slots { get { return All.Where(e => e.Type == 16 && e.Byte(5) == 3).Sum(e => e.Word(13)); } }
        public long MaxMemory { get { return All.Where(e => e.Type == 16 && e.Byte(5) == 3).Sum(e => { long k = e.Long(7); return k == 0x80000000L ? e.Data.Length >= 23 ? BitConverter.ToInt64(e.Data, 15) : 0 : k << 10; }); } }
        public Entry Cpu { get { return All.FirstOrDefault(e => e.Type == 4 && (e.Byte(24) & 0x40) != 0); } }
        /// The socket has its own code; the text next to it is often just a label on the board. Only codes that are certain, otherwise empty.
        public static string Socket(int code) { switch (code) { case 0x2D: return "LGA1150"; case 0x31: return "AM4"; case 0x32: return "LGA1151"; case 0x37: return "SP3"; case 0x39: return "LGA2066"; case 0x3E: return "LGA1200"; case 0x40: return "LGA1700"; case 0x49: return "AM5"; } return ""; }
        public int CpuCount(int at, int wide) { return All.Where(e => e.Type == 4 && (e.Byte(24) & 0x40) != 0).Sum(e => e.Byte(at) == 255 ? e.Word(wide) : e.Byte(at)); }
        /// Cache of a level in bytes, all parts added up
        public long Cache(int level) { return All.Where(e => e.Type == 7 && (e.Word(5) & 7) + 1 == level && (e.Word(5) & 0x80) != 0).Sum(e => { int s = e.Word(9); if (s == 0xFFFF) { long w = e.Long(23); return (w & 0x7FFFFFFF) * ((w & 0x80000000L) != 0 ? 65536L : 1024L); } return (s & 0x7FFF) * ((s & 0x8000) != 0 ? 65536L : 1024L); }); }
        /// Release date exactly as written in the BIOS, independent of the time zone
        public string Date { get { Entry e = First(0); DateTime d; return e != null && DateTime.TryParseExact(e.Str(8), new string[] { "MM/dd/yyyy", "MM/dd/yy" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : ""; } }
    }

    /// Second opinions: the processor itself instead of what the BIOS or Windows says about it
    internal static class Proof
    {
        [StructLayout(LayoutKind.Sequential)] struct Info { public UIntPtr Mask; public int Relation, Gap; public byte Level, Assoc; public ushort Line; public uint Size; public int Kind; public uint Rest; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetLogicalProcessorInformation([Out] Info[] data, ref int bytes);
        static Info[] Layout() { int bytes = 0, size = Marshal.SizeOf(typeof(Info)); GetLogicalProcessorInformation(null, ref bytes); Info[] d = new Info[bytes / size]; return d.Length > 0 && GetLogicalProcessorInformation(d, ref bytes) ? d : new Info[0]; }
        public static int Cores() { return Layout().Count(x => x.Relation == 0); }
        public static long Cache(int level) { return Layout().Where(x => x.Relation == 2 && x.Level == level).Sum(x => (long)x.Size); }

        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern UIntPtr SetThreadAffinityMask(IntPtr t, UIntPtr m);
        static ulong sink; public static string Error;
        /// Real speed of one core, timed with multiplications that wait for each other: 3 cycles each on every current Intel and AMD processor.
        /// The Windows counter is read over the same time. Both in MHz, 0 if not available.
        public static void Clock(double baseMhz, out double timed, out double counted)
        {
            timed = counted = 0; Error = null; double a = 0, b = 0;
            Thread t = new Thread(delegate()
            {
                int core = Math.Min(2, Environment.ProcessorCount - 1); UIntPtr old = SetThreadAffinityMask(GetCurrentThread(), new UIntPtr(1UL << core));
                try
                {
                    Turn(20000000); using (PerformanceCounter c = new PerformanceCounter("Processor Information", "% Processor Performance", "0," + core, true))
                    {
                        c.NextValue(); Stopwatch all = Stopwatch.StartNew(); List<double> got = new List<double>();
                        while (all.ElapsedMilliseconds < 400) { const int N = 150000; Stopwatch s = Stopwatch.StartNew(); Turn(N); got.Add(N * 24.0 / s.Elapsed.TotalSeconds / 1e6); }
                        b = c.NextValue() / 100 * baseMhz; got.Sort(); a = got[got.Count * 9 / 10]; // other programs on the same core only make single rounds slower
                    }
                }
                catch (Exception e) { Error = e.Message; }
                finally { if (old != UIntPtr.Zero) SetThreadAffinityMask(GetCurrentThread(), old); }
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal }; t.Start(); t.Join(20000); timed = a; counted = b;
        }
        static void Turn(int n) { ulong x = sink | 3, y = 0x9E3779B97F4A7C15 ^ (ulong)n; for (int i = 0; i < n; i++) { x *= y; x *= y; x *= y; x *= y; x *= y; x *= y; x *= y; x *= y; } sink = x; }
    }
}
