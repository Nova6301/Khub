using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace Khub
{
    /// One of the 32 data lines of a channel
    public class MatsBit { public string Tip { get; set; } public string Color { get; set; } internal bool Bad; internal long Count; }

    /// One 32-bit memory channel as MATS names it, such as C1
    public class MatsChannel
    {
        public string Name { get; set; } internal long Read, Write, Unknown; internal int Level; // 0 clean, 1 a few errors, 2 most of the errors
        internal long Total { get { return Read + Write + Unknown; } }
        internal readonly MatsBit[] Lines = Enumerable.Range(0, 32).Select(i => new MatsBit()).ToArray();
        internal int First { get { return Name[1] == '1' ? 32 : 0; } } // MATS counts 0-31 for the first half of a partition and 32-63 for the second
        internal int BadCount { get { return Lines.Count(b => b.Bad); } }
        public MatsBit[] Bits { get { return Lines; } }
        public string Color { get { return Level == 0 ? "#35B89F" : Level == 1 ? "#E0A84A" : "#E5675F"; } }
        public string Head { get { return Total == 0 ? L.T("mt_ok") : string.Format(L.T("mt_errors"), Total.ToString("N0")); } }
        public string ReadText { get { return Read.ToString("N0"); } } public string WriteText { get { return Write.ToString("N0"); } } public string UnknownText { get { return Unknown.ToString("N0"); } }
        public string BitText { get { int n = BadCount; return n == 0 ? (Total == 0 ? L.T("mt_nobits") : L.T("mt_bitsunknown")) : n == 32 ? L.T("mt_allbits") : string.Format(L.T("mt_bits"), string.Join(", ", Enumerable.Range(0, 32).Where(i => Lines[i].Bad).Take(6).Select(i => Name[0] + (First + i).ToString("000"))) + (n > 6 ? " +" + (n - 6) : "")); } }
    }

    /// Reads the text report of MATS, the memory test that repair shops use for NVIDIA cards. Khub neither contains nor runs MATS.
    internal class MatsReport
    {
        public string Version = "", Gpu = "", Code = "", Kind = ""; public int Tested; public readonly List<MatsChannel> Channels = new List<MatsChannel>(); public long Read, Write, Unknown; public long Total { get { return Read + Write + Unknown; } }
        static readonly Regex Start = new Regex(@"^mats version (\S+?)\.?\s+Testing (\S+) with (\d+) MB", RegexOptions.IgnoreCase), Row = new Regex(@"^FBIO([A-Z])(?:([01])|\[\s*(\d+)\s*:\s*(\d+)\s*\])((?:\s+\d+){3,})$"),
            Codes = new Regex(@"^(?:[A-Z]\d{3}\s*)+$"), One = new Regex(@"([A-Z])(\d{3})"), ByBit = new Regex(@"^([A-Z]) (\d{3})\s+(\d+)\s+(\d+)\s+(\d+)(?:\s|$)"), End = new Regex(@"^Error Code = (\w+)", RegexOptions.IgnoreCase);

        /// Null when the text holds no MATS result. A file with several runs gives the last one.
        public static MatsReport Parse(string text)
        {
            MatsReport r = new MatsReport(), done = null; bool list = false;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string s = raw.Trim(); if (s.Length == 0) continue; Match m = Start.Match(s);
                if (m.Success) { if (r.Channels.Count > 0) done = r; r = new MatsReport { Version = m.Groups[1].Value, Gpu = m.Groups[2].Value }; int.TryParse(m.Groups[3].Value, out r.Tested); list = false; continue; }
                m = Row.Match(s);
                if (m.Success)
                {
                    int half = m.Groups[2].Success ? m.Groups[2].Value[0] - '0' : Math.Min(Num(m.Groups[3].Value), Num(m.Groups[4].Value)) >= 32 ? 1 : 0;
                    long[] n = m.Groups[5].Value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(Num).ToArray(); MatsChannel c = r.Channel(m.Groups[1].Value[0], half, true);
                    c.Read = c.Write = 0; for (int i = 0; i + 1 < n.Length; i += 2) { c.Read += n[i]; c.Write += n[i + 1]; } c.Unknown = n.Length % 2 == 1 ? n[n.Length - 1] : 0; list = false; continue; // read and write for each rank, then unknown
                }
                if (s.IndexOf("failing bits", StringComparison.OrdinalIgnoreCase) >= 0) { list = true; s = s.Substring(s.IndexOf(':') + 1).Trim(); if (s.Length == 0) continue; }
                if (list) { if (Codes.IsMatch(s)) { foreach (Match b in One.Matches(s)) r.Bit(b.Groups[1].Value[0], (int)Num(b.Groups[2].Value), 0); continue; } list = false; }
                m = ByBit.Match(s); if (m.Success) { long k = Num(m.Groups[3].Value) + Num(m.Groups[4].Value) + Num(m.Groups[5].Value); if (k > 0) r.Bit(m.Groups[1].Value[0], (int)Num(m.Groups[2].Value), k); continue; }
                m = End.Match(s); if (m.Success) r.Code = m.Groups[1].Value;
            }
            if (r.Channels.Count == 0) r = done; if (r != null) r.Judge(); return r;
        }
        static long Num(string s) { long v; return long.TryParse(s, out v) ? v : 0; }
        MatsChannel Channel(char part, int half, bool add) { string n = "" + part + half; MatsChannel c = Channels.FirstOrDefault(x => x.Name == n); if (c == null && add) Channels.Add(c = new MatsChannel { Name = n }); return c; }
        void Bit(char part, int bit, long count) { if (bit > 63) return; MatsChannel c = Channel(part, bit / 32, false); if (c == null) return; MatsBit b = c.Lines[bit % 32]; b.Bad = true; b.Count = Math.Max(b.Count, count); }

        internal List<MatsChannel> Main { get { return Channels.Where(c => c.Level == 2).ToList(); } }
        void Judge()
        {
            Read = Channels.Sum(c => c.Read); Write = Channels.Sum(c => c.Write); Unknown = Channels.Sum(c => c.Unknown); long max = Channels.Max(c => c.Total);
            foreach (MatsChannel c in Channels)
            {
                c.Level = c.Total == 0 ? 0 : c.Total >= max / 10.0 ? 2 : 1;
                for (int i = 0; i < 32; i++) { MatsBit b = c.Lines[i]; b.Color = b.Bad ? "#E5675F" : c.Total == 0 || c.BadCount > 0 ? "#35B89F" : "#8D96A5"; b.Tip = c.Name[0] + (c.First + i).ToString("000") + (b.Count > 0 ? ": " + b.Count.ToString("N0") : ""); }
            }
            List<MatsChannel> m = Main; Kind = m.Count == 0 ? "clean" : m.Count == Channels.Count && m.Count >= 4 ? "all" : m.Count == 1 ? "one" : m.Count == 2 && m[0].Name[0] == m[1].Name[0] ? "pair" : "some";
        }
        static string Names(IEnumerable<MatsChannel> c) { return string.Join(", ", c.Select(x => x.Name)); }
        public string Title { get { return string.Format(L.T("mt_t_" + Kind), Names(Main)); } }
        /// What the pattern looks like; the report alone cannot prove which part is broken
        public string Text
        {
            get
            {
                List<string> l = new List<string> { L.T("mt_s_" + Kind) }; List<MatsChannel> m = Main, few = Channels.Where(c => c.Level == 1).ToList(), write = Channels.Where(c => c.Write > 0).ToList();
                if (Kind == "one" && m[0].BadCount == 1) l.Add(L.T("mt_onebit")); if (Kind == "one" && m[0].BadCount == 32) l.Add(L.T("mt_fullchip"));
                if (few.Count > 0) l.Add(string.Format(L.T("mt_few"), Names(few))); if (Read > 0 && write.Count > 0 && write.Count < Channels.Count(c => c.Read > 0)) l.Add(string.Format(L.T("mt_writeonly"), Names(write), write.Sum(c => c.Write).ToString("N0")));
                return string.Join(" ", l);
            }
        }
        public string Info { get { return string.Join(" · ", new[] { Gpu, Tested > 0 ? string.Format(L.T("mt_tested"), Tested) : "", Version == "" ? "" : "MATS " + Version, Code == "" ? "" : string.Format(L.T("mt_code"), Code) }.Where(x => x != "")); } }
    }

    internal partial class MainWindow
    {
        const long MatsMax = 32L << 20;
        void InitMats()
        {
            Txt("MtHow").Text = L.T("mt_how"); // line breaks would be lost in the XAML
            Btn("MtOpen").Click += delegate
            {
                Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog { Filter = L.T("mt_filter") + "|*.txt;*.log|*.*|*.*" }; if (d.ShowDialog(Window) != true) return;
                try { if (new FileInfo(d.FileName).Length > MatsMax) { Warn(L.T("mt_big")); return; } using (FileStream s = new FileStream(d.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (StreamReader r = new StreamReader(s, Encoding.UTF8, true)) ShowMats(r.ReadToEnd()); }
                catch (Exception e) { Warn(e.Message); }
            };
            Btn("MtPaste").Click += delegate { string t = ""; try { t = Clipboard.GetText(); } catch (System.Runtime.InteropServices.COMException) { } ShowMats(t); };
        }
        internal bool ShowMats(string text)
        {
            MatsReport r = MatsReport.Parse(text); if (r == null) { if (!TestMode) Warn(L.T("mt_none")); return false; }
            Show_("MtHelp", false); Show_("MtBox", true); Txt("MtTitle").Text = r.Title; Txt("MtText").Text = r.Text; Txt("MtInfo").Text = r.Info; Txt("MtRead").Text = r.Read.ToString("N0"); Txt("MtWrite").Text = r.Write.ToString("N0"); Txt("MtUnknown").Text = r.Unknown.ToString("N0");
            F<Border>("MtMark").Background = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(r.Total == 0 ? "#35B89F" : "#E5675F"); F<ItemsControl>("MtList").ItemsSource = r.Channels; return true;
        }
    }
}
