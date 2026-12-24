using System;
using System.Linq;
using System.Text;

namespace Khub
{
    internal static partial class Tests
    {
        static string MatsText(string gpu, int mb, string names, Func<string, long[]> errors, string bits)
        {
            StringBuilder b = new StringBuilder("mats version 455.127.  Testing " + gpu + " with " + mb + " MB of memory starting with 0 MB.\r\nMemory Errors on\r\nRead    Error Count: 0\r\n\r\n=== MEMORY ERRORS BY SUBPARTITION ===\r\nSUBPART READ ERRORS WRITE ERRORS UNKNOWN ERRS\r\n------- ----------- ------------ ------------\r\n");
            foreach (char c in names) for (int h = 0; h < 2; h++) { long[] e = errors("" + c + h); b.Append("FBIO" + c + h + "  " + e[0] + "        " + e[1] + "            " + e[2] + "\r\n"); } return b.Append("\r\nFailing Bits: \r\n" + bits + "\r\n\r\n").ToString();
        }
        /// The numbers of a real report: every channel with about the same read errors, and six write errors on C1
        static string MatsAll()
        {
            string bits = ""; foreach (char c in "ABCD") for (int i = 0; i < 64; i++) bits += (i % 16 == 0 ? (bits == "" ? "   " : "\r\n") : "") + c + i.ToString("000") + " ";
            return MatsText("GA104", 512, "ABCD", n => new long[] { n[0] == 'A' || n[0] == 'C' ? 25204224 : 25207424, n == "C1" ? 6 : 0, 0 }, bits);
        }
        static void MatsTests()
        {
            L.Lang = 0; MatsReport r = MatsReport.Parse(MatsAll());
            Ok(r != null && r.Gpu == "GA104" && r.Tested == 512 && r.Version == "455.127" && r.Channels.Count == 8 && r.Read == 4L * 25204224 + 4L * 25207424 && r.Write == 6, "MATS: header and channels are read");
            Ok(r.Kind == "all" && r.Text.Contains("C1") && r.Channels.All(c => c.BadCount == 32), "MATS: the same errors everywhere are not blamed on one chip");
            string one = MatsText("GK104", 20, "ABCD", n => new long[] { 0, n == "C1" ? 15744 : 0, 0 }, "   C044 ") + "=== MEMORY ERRORS BY BIT ===\r\nP BIT READ ERRORS WRITE ERRORS UNKNOWN ERRS EXP. 1 EXP. 0 EXP. ?\r\n- --- ----------- ------------ ------------ ------ ------ ------\r\nC 044           0        15744            0      0  15744      0\r\n\r\n0001354c80 aaaaaaaa aaaabaaa aaaabaaa aaaabaaa 00001000 WC140 004d 034   C044\r\nError Code = 00000001 \r\n";
            r = MatsReport.Parse(one); MatsChannel ch = r.Channels.First(c => c.Name == "C1"); Ok(r.Kind == "one" && r.Title.Contains("C1") && ch.BadCount == 1 && ch.Lines[12].Count == 15744 && ch.Lines[12].Tip.StartsWith("C044") && r.Code == "00000001" && r.Channels.Count(c => c.Level > 0) == 1, "MATS: one bad bit is found on C1");
            r = MatsReport.Parse("mats version 367.38.  Testing GK104 with 10 MB of memory starting with 0 MB.\n  SUBPART     RANK0 RD ERR  RANK0 WR ERR   UNKNOWN ERR\nFBIOA[ 31:  0]            0             0             0\nFBIOA[ 63: 32]            0             0             0\nFBIOB[ 31:  0]            0        986733             0\nFBIOB[ 63: 32]            0       1018112             0\n\nRank 0 Failing bits:\n   B000 B001 B032 \n   B040 \n...\n");
            Ok(r.Kind == "pair" && r.Channels.Count == 4 && r.Channels[2].BadCount == 2 && r.Channels[3].BadCount == 2 && r.Channels[3].Lines[8].Bad, "MATS: the older layout is read as well");
            r = MatsReport.Parse(MatsText("GP102", 20, "ABCDEF", n => new long[] { 0, n == "D0" ? 1315264 : n == "E1" ? 1315680 : n == "A0" ? 3 : 0, 0 }, "   D000 E063 ")); Ok(r.Kind == "some" && r.Title.EndsWith("D0, E1") && r.Text.Contains("A0") && r.Channels[0].Level == 1, "MATS: several channels, and a few errors elsewhere");
            r = MatsReport.Parse(MatsText("GP107", 20, "AB", n => new long[3], "")); Ok(r.Kind == "clean" && r.Total == 0 && r.Channels.All(c => c.Level == 0), "MATS: a clean report");
            Ok(MatsReport.Parse(one + MatsText("GP107", 20, "AB", n => new long[3], "")).Gpu == "GP107" && MatsReport.Parse(one + "\nmats version 400.184.  Testing X1 with 5 MB").Gpu == "GK104", "MATS: the last complete run counts");
            Ok(MatsReport.Parse("") == null && MatsReport.Parse(null) == null && MatsReport.Parse("hello FBIO\nFBIOA0 x y z") == null && MatsReport.Parse(new string('A', 200000)) == null, "MATS: other text is refused");
            for (int l = 0; l < 2; l++) { L.Lang = l; foreach (string t in new[] { one, MatsAll() }) { r = MatsReport.Parse(t); Ok(!r.Title.Contains("mt_") && !r.Text.Contains("mt_") && !r.Text.Contains("{"), "MATS: texts, language " + l); } } L.Lang = 0;
        }
        static void MatsPage(MainWindow mw, string shots)
        {
            mw.Go(28); Pump(300); if (shots != null) Shot(mw.Window, shots + @"\mats-empty.png"); Ok(Shown(mw, 28) && !mw.ShowMats("nothing"), "MATS page opens and refuses other text");
            string one = MatsText("GA104", 512, "ABCD", n => new long[] { n == "C1" ? 48210 : 0, n == "C1" ? 912 : 0, 0 }, "   C032 C033 C034 C044 C045 C046 C047 C050 ");
            Ok(mw.ShowMats(MatsAll()), "MATS page shows a report"); Pump(300); if (shots != null) Shot(mw.Window, shots + @"\mats-all.png"); mw.ShowMats(one); Pump(300); if (shots != null) Shot(mw.Window, shots + @"\mats-one.png");
        }
    }
}
