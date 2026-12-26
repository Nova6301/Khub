using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Khub
{
    /// The disk's own SMART log and the health percentage derived from it.
    internal class SmartInfo
    {
        public double Health = -1;                      // -1: unknown
        public List<string> Reasons = new List<string>();
        public long Temp = -1, Hours = -1, Cycles = -1, Written = -1; // Written: bytes
        public long Realloc = -1, Pending = -1, Uncorrectable = -1, Crc = -1, Wear = -1, MediaErrors = -1, Unsafe = -1, Spare = -1;
        public bool Nvme; public string Model = "", Firmware = ""; public int Turns = -1; // Turns: 1 means no moving parts
    }

    internal static class Smart
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int inLen, byte[] output, int outLen, out int ret, IntPtr ov);

        public static SmartInfo Read(int disk, bool nvme, bool ssd)
        {
            try
            {
                // The NVMe log is a plain query; the ATA SMART command needs read/write access (administrator)
                using (SafeFileHandle h = CreateFile(@"\\.\PhysicalDrive" + disk, nvme ? 0u : 0xC0000000u, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (!h.IsInvalid) { SmartInfo r = nvme ? ReadNvme(h) : ReadAta(h, ssd); if (r != null) return r; }
                }
                if (!nvme) return null;
                using (SafeFileHandle h = CreateFile(@"\\.\PhysicalDrive" + disk, 0xC0000000u, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) return h.IsInvalid ? null : ReadNvme(h);
            }
            catch { return null; }
        }
        static void Put(byte[] b, int at, uint v) { BitConverter.GetBytes(v).CopyTo(b, at); }

        static SmartInfo ReadNvme(SafeFileHandle h)
        {
            byte[] b = new byte[8 + 40 + 512]; int n;
            Put(b, 0, 50); Put(b, 4, 0);               // StorageDeviceProtocolSpecificProperty
            Put(b, 8, 3); Put(b, 12, 2); Put(b, 16, 2); // NVMe, log page, health (02h)
            Put(b, 24, 40); Put(b, 28, 512);
            if (!DeviceIoControl(h, 0x2D1400, b, b.Length, b, b.Length, out n, IntPtr.Zero) || n < b.Length) return null;
            byte[] log = new byte[512]; Array.Copy(b, 48, log, 0, 512);
            return ParseNvme(log);
        }
        static SmartInfo ReadAta(SafeFileHandle h, bool ssd)
        {
            byte[] v = Ata(h, 0xD0); if (v != null) return Gather(Ata(h, 0xD1), v, new AtaLine(h, 0), ssd);
            /* USB cases and some controllers do not know the old way: the same questions packed into SCSI commands. Memory sticks and card readers are left alone, some of them freeze on commands they do not know. */
            if (!Fixed_(h)) return null; foreach (int way in new[] { 0, 1, 2 }) { AtaLine a = new AtaLine(h, way); v = a.Ask(0xB0, 0xD0, 1, 0); if (Sound(v)) return Gather(a.Ask(0xB0, 0xD1, 1, 0), v, a, ssd); } return null;
        }
        static SmartInfo Gather(byte[] limits, byte[] values, AtaLine a, bool ssd)
        {
            byte[] id = a.Ask(0xEC, 0, 1, 0); string model = Text(id, 27, 20), fw = Text(id, 23, 4); int turns = id == null ? -1 : BitConverter.ToUInt16(id, 217 * 2); SmartInfo s = ParseAta(values, limits, ssd || turns == 1, model); if (s == null) return null; s.Model = model; s.Firmware = fw; s.Turns = turns;
            if (ssd || turns == 1) { byte[] dir = a.Ask(0xB0, 0xD5, 1, 0); if (dir != null && BitConverter.ToUInt16(dir, 0) == 1 && BitConverter.ToUInt16(dir, 8) >= 2) { long w = Counted(a.Ask(0xB0, 0xD5, 2, 4)); if (w > 0) s.Written = w; } } return s;
        }
        /// All ways to one drive side by side, for the tests
        internal static List<string> Compare(int disk) { List<string> r = new List<string>(); using (SafeFileHandle h = CreateFile(@"\\.\PhysicalDrive" + disk, 0xC0000000u, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) { if (h.IsInvalid) { r.Add("cannot be opened"); return r; } r.Add("fixed " + Fixed_(h) + ", old way " + Sound(Ata(h, 0xD0))); for (int w = 0; w < 3; w++) { AtaLine a = new AtaLine(h, w); byte[] v = a.Ask(0xB0, 0xD0, 1, 0), dir = a.Ask(0xB0, 0xD5, 1, 0); r.Add("way " + w + ": " + Sound(v) + ", " + Text(a.Ask(0xEC, 0, 1, 0), 27, 20) + ", statistics " + (dir == null ? "no" : BitConverter.ToUInt16(dir, 8).ToString())); } } return r; }
        /// The bytes of a SMART answer add up to zero, and it is not empty
        internal static bool Sound(byte[] d) { if (d == null || d.Length < 512 || d.All(x => x == 0)) return false; int s = 0; for (int i = 0; i < 512; i++) s += d[i]; return (s & 255) == 0; }
        /// Texts of the drive come with every two letters changed round
        internal static string Text(byte[] id, int word, int words) { if (id == null) return ""; System.Text.StringBuilder s = new System.Text.StringBuilder(); for (int i = 0; i < words; i++) foreach (int k in new[] { 1, 0 }) { byte c = id[(word + i) * 2 + k]; if (c >= 32 && c < 127) s.Append((char)c); } return s.ToString().Trim(); }
        /// Bytes written, from the statistics every vendor counts in sectors. -1 when the drive does not keep them.
        internal static long Counted(byte[] d) { if (d == null || d.Length < 1024 || d[512 + 2] != 1) return -1; ulong v = BitConverter.ToUInt64(d, 512 + 24); return (v >> 62) != 3 ? -1 : (long)Math.Min(long.MaxValue / 1024, v & 0xFFFFFFFFFFFF) * 512; }
        static bool Fixed_(SafeFileHandle h) { byte[] i = new byte[12], o = new byte[1024]; int n; return DeviceIoControl(h, 0x2D1400, i, i.Length, o, o.Length, out n, IntPtr.Zero) && n >= 32 && o[10] == 0; }

        /// One way to ask an ATA drive something. Only questions: nothing here can change the drive.
        class AtaLine
        {
            readonly SafeFileHandle h; readonly int way; public AtaLine(SafeFileHandle h, int way) { this.h = h; this.way = way; }
            public byte[] Ask(byte cmd, byte feature, byte sectors, byte log)
            {
                byte mid = (byte)(cmd == 0xB0 ? 0x4F : 0), high = (byte)(cmd == 0xB0 ? 0xC2 : 0); int len = sectors * 512, n, at; byte[] b;
                if (way == 0) // ATA_PASS_THROUGH_EX
                {
                    at = 48; b = new byte[at + len]; b[0] = 48; b[2] = 3; Put(b, 8, (uint)len); Put(b, 12, 6); BitConverter.GetBytes((long)at).CopyTo(b, 24); new byte[] { feature, sectors, log, mid, high, 0xA0, cmd, 0 }.CopyTo(b, 40);
                    if (!DeviceIoControl(h, 0x4D02C, b, b.Length, b, b.Length, out n, IntPtr.Zero) || n < b.Length || (b[46] & 0x21) != 0) return null;
                }
                else // SCSI_PASS_THROUGH with an ATA command of 16 or 12 bytes in it
                {
                    at = 96; b = new byte[at + len]; byte[] c = way == 1 ? new byte[] { 0x85, 8, 0x0E, 0, feature, 0, sectors, 0, log, 0, mid, 0, high, 0xA0, cmd, 0 } : new byte[] { 0xA1, 8, 0x0E, feature, sectors, log, mid, high, 0xA0, cmd, 0, 0 };
                    b[0] = 56; b[6] = (byte)c.Length; b[7] = 32; b[8] = 1; Put(b, 12, (uint)len); Put(b, 16, 6); BitConverter.GetBytes((long)at).CopyTo(b, 24); Put(b, 32, 56); c.CopyTo(b, 36);
                    if (!DeviceIoControl(h, 0x4D004, b, b.Length, b, b.Length, out n, IntPtr.Zero) || n < b.Length || b[2] != 0) return null;
                }
                byte[] r = new byte[len]; Array.Copy(b, at, r, 0, len); return r;
            }
        }
        /// Attribute 241 counts sectors, GB or 32 MB, depending on the maker. -1 when that cannot be told: no number is better than a wrong one.
        internal static long Wrote(string model, long raw)
        {
            if (raw <= 0 || raw >= 1L << 40) return -1; const long sectors = 20000000; if (raw >= sectors) return raw * 512; Func<string, bool> of = p => System.Text.RegularExpressions.Regex.IsMatch(model ?? "", p, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (of("^(Samsung|Crucial|CT\\d|Micron|MTFD)")) return raw * 512; if (of("^(INTEL|SSDSC|KINGSTON SKC600|PLEXTOR)")) return raw << 25; if (of("^(KINGSTON|WDC? *WDS)")) return raw << 30; if (of("^(SK ?hynix|HFS\\d)")) return raw * 1000000000; return -1;
        }
        static byte[] Ata(SafeFileHandle h, byte feature)
        {
            byte[] i = new byte[33], o = new byte[16 + 512]; int n; Put(i, 0, 512);
            i[4] = feature; i[5] = 1; i[6] = 1; i[7] = 0x4F; i[8] = 0xC2; i[9] = 0xA0; i[10] = 0xB0;
            if (!DeviceIoControl(h, 0x7C088, i, i.Length, o, o.Length, out n, IntPtr.Zero) || n < o.Length) return null;
            byte[] r = new byte[512]; Array.Copy(o, 16, r, 0, 512); return r;
        }

        public static SmartInfo ParseNvme(byte[] d)
        {
            if (d.All(x => x == 0)) return null;
            SmartInfo s = new SmartInfo { Nvme = true, Temp = BitConverter.ToUInt16(d, 1) - 273, Spare = d[3], Wear = d[5] };
            s.Written = (long)Math.Min((double)long.MaxValue, BitConverter.ToUInt64(d, 48) * 512000.0); // unit: 1000 blocks of 512 bytes
            s.Cycles = BitConverter.ToInt64(d, 112); s.Hours = BitConverter.ToInt64(d, 128); s.Unsafe = BitConverter.ToInt64(d, 144); s.MediaErrors = BitConverter.ToInt64(d, 160);
            double h = Math.Max(0, 100 - s.Wear);
            if (s.Wear > 0) s.Reasons.Add(string.Format(L.T("why_wear"), s.Wear));
            if (s.MediaErrors > 0) { h *= 1 - Penalty(s.MediaErrors, 1, 60); s.Reasons.Add(string.Format(L.T("why_media"), s.MediaErrors)); }
            if (d[3] < d[4]) { h = Math.Min(h, 10); s.Reasons.Add(L.T("why_spare")); }
            if ((d[0] & 0x0C) != 0) { h = Math.Min(h, 5); s.Reasons.Add(L.T("why_crit")); }
            s.Health = h; return s;
        }
        public static SmartInfo ParseAta(byte[] d, byte[] thr, bool ssd, string model = "")
        {
            SmartInfo s = new SmartInfo(); Dictionary<int, long> raw = new Dictionary<int, long>(); Dictionary<int, int> val = new Dictionary<int, int>(); bool failing = false;
            Dictionary<int, int> limits = new Dictionary<int, int>();
            if (thr != null) for (int i = 2; i < 362; i += 12) if (thr[i] != 0) limits[thr[i]] = thr[i + 1];
            for (int i = 2; i < 362; i += 12)
            {
                int id = d[i]; if (id == 0) continue;
                long r = 0; for (int k = 5; k >= 0; k--) r = (r << 8) | d[i + 5 + k];
                raw[id] = r; val[id] = d[i + 3]; int lim;
                // Bit 0: failure predictor. At or below the threshold the disk considers itself failing
                if ((d[i + 1] & 1) != 0 && limits.TryGetValue(id, out lim) && lim > 0 && d[i + 3] <= lim) failing = true;
            }
            if (raw.Count == 0) return null;
            Func<int, long> get = id => { long r; return raw.TryGetValue(id, out r) ? r : -1; };
            // Some vendors put other counters in the high bytes; the low 32 bits (8 for temperature) matter
            Func<int, long> low = id => { long r = get(id); return r < 0 ? -1 : r & 0xFFFFFFFF; };
            s.Realloc = low(5); s.Pending = low(197); s.Uncorrectable = low(198); s.Crc = low(199); s.Hours = low(9); s.Cycles = low(12);
            long t = get(194) >= 0 ? get(194) : get(190); if (t >= 0) s.Temp = t & 0xFF;
            if (ssd) { bool micron = System.Text.RegularExpressions.Regex.IsMatch(model, "^(Crucial|CT\\d|Micron|MTFD)", System.Text.RegularExpressions.RegexOptions.IgnoreCase); s.Written = micron && get(246) > 0 && get(246) < 1L << 40 ? get(246) * 512 : Wrote(model, get(241)); }

            double h = 100;
            if (ssd)
                foreach (int id in model.StartsWith("Samsung", StringComparison.OrdinalIgnoreCase) ? new int[] { 177, 231, 233, 202 } : new int[] { 231, 233, 202, 177, 173, 169 })
                { int v; if (val.TryGetValue(id, out v) && (v > 0 || id == 202 && get(202) >= 100 && get(202) < 256) && v <= 100) { h = v; s.Wear = 100 - v; if (v < 100) s.Reasons.Add(string.Format(L.T("why_wear"), 100 - v)); break; } }
            if (s.Realloc > 0) { h *= 1 - Penalty(s.Realloc, ssd ? 0.2 : 0.6, 60); s.Reasons.Add(string.Format(L.T("why_realloc"), s.Realloc)); }
            long bad = Math.Max(s.Pending, s.Uncorrectable); // the same sectors appear in both counters
            if (bad > 0) { h *= 1 - Penalty(bad, 1.2, 70); s.Reasons.Add(string.Format(L.T("why_pending"), bad)); }
            if (!ssd && low(10) > 0) { h *= 1 - Penalty(low(10) & 0xFFFF, 3, 40); s.Reasons.Add(L.T("why_spin")); }
            if (failing) { h = Math.Min(h, 10); s.Reasons.Add(L.T("why_thr")); }
            s.Health = h; return s;
        }
        static double Penalty(long count, double each, double max) { return Math.Min(max, 1 + count * each) / 100; }
    }
}
