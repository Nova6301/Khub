using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Khub
{
    /// One look of the app: a colour for each place, and whether it has the round, glowing shapes of the classic Khub
    public class ThemeChoice
    {
        public string Id { get; set; } internal bool Light, Round; internal string[] Colours;
        public string Name { get { return L.T("tm_" + Id); } }
        // for the small preview in Settings
        public string Side { get { return Colours[0]; } } public string Page { get { return Colours[1]; } } public string Card { get { return Colours[2]; } } public string Edge { get { return Colours[4]; } } public string Line { get { return Colours[7]; } } public string Accent { get { return Colours[8]; } }
    }

    /// The XAML is written in the Windows look; the other themes replace its colours when the window is built.
    internal static class Theme
    {
        // window, page, card, button, line, card edge, text, quiet text, accent, accent text, text on accent,
        // hover, selection, icon tile, menu text, menu group, list highlight, scroll bar, switch off, box border, menu hover, menu selection
        static readonly string[] Base = "#202020 #272727 #323232 #3D3D3D #4A4A4A #1D1D1D #F3F3F3 #BEBEBE #4CC2FF #76CFFF #062231 #383838 #2C4552 #3E3E3E #D6D6D6 #9E9E9E #4D4D4D #5D5D5D #6B6B6B #8C8C8C #2A2A2A #2F2F2F".Split(' ');
        static ThemeChoice T(string id, bool light, bool round, string colours) { return new ThemeChoice { Id = id, Light = light, Round = round, Colours = colours.Split(' ') }; }
        public const string Default = "classic";
        public static readonly ThemeChoice[] All = {
            T("classic", false, true, "#0B0D11 #0F1116 #171A21 #232834 #2D3341 #222733 #E9EBF1 #9AA2B3 #6E5CF0 #A99EFF #FFFFFF #1E222C #26233F #2A2650 #C3C8D4 #7C8496 #343A4A #3C4355 #3A4152 #667183 #171A21 #26233F"),
            T("classiclight", true, true, "#FBFBFD #F4F5F9 #FFFFFF #EBEDF3 #D3D8E2 #E0E4EC #1A1D26 #5A6273 #6E5CF0 #5544D4 #FFFFFF #F1F2F8 #E6E2FF #E8E4FF #3A4050 #677083 #DDE1EA #B4BBC9 #AEB5C4 #858DA0 #EFF0F6 #E6E2FF"),
            T("win", false, false, string.Join(" ", Base)),
            T("light", true, false, "#F3F3F3 #F9F9F9 #FFFFFF #F1F1F1 #CFCFCF #E3E3E3 #1B1B1B #5C5C5C #0067C0 #005A9E #FFFFFF #F3F3F3 #DCEBF7 #EDEDED #333333 #686868 #E6E6E6 #B0B0B0 #8A8A8A #858585 #EBEBEB #E6E6E6"),
            T("amber", false, false, "#101312 #141817 #1B201E #262C29 #343C38 #262C29 #DFE5E1 #97A39D #FFB454 #FFC67D #17150F #202624 #3A3020 #2A2F2C #C4CCC7 #7F8B85 #343C38 #434C47 #4B5550 #6F7B75 #171B19 #1F2623"),
            T("green", true, false, "#F0F2EC #F6F7F4 #FFFFFF #EAEEE7 #CBD3C9 #DDE1DA #17211C #56625B #0F5C43 #0F5C43 #FFFFFF #F0F4EE #DCEBE2 #E3EDE6 #2C3831 #5F6B64 #DFE5DD #B2BDB4 #98A49B #84918A #E7EBE3 #DDE6DE") };

        /// What is saved; "dark" is what versions before 6 called the classic look
        public static string Saved { get { string t = Settings.Get("theme", Default); return t == "dark" ? "classic" : t == "system" || All.Any(x => x.Id == t) ? t : Default; } }
        static bool WindowsLight { get { try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return Convert.ToInt32(k.GetValue("AppsUseLightTheme", 0)) == 1; } catch { return false; } } }
        public static ThemeChoice Now { get { string t = Saved; if (t == "system") t = WindowsLight ? "light" : "win"; return All.First(x => x.Id == t); } }
        public static bool Light { get { return Now.Light; } }
        public static string Accent { get { return Now.Colours[8]; } }
        /// The window colour as Windows wants it for the title bar: blue, green, red
        public static int Bar { get { int c = Convert.ToInt32(Now.Colours[0].Substring(1), 16); return (c & 0xFF) << 16 | c & 0xFF00 | c >> 16; } }

        static readonly string[] Shapes = {
            "<!-- glow -->", "<Border Height=\"300\" VerticalAlignment=\"Top\" CornerRadius=\"15,15,0,0\" IsHitTestVisible=\"False\"><Border.Background><RadialGradientBrush Center=\"0,0\" GradientOrigin=\"0,0\" RadiusX=\"0.75\" RadiusY=\"1\"><GradientStop Color=\"#306E5CF0\" Offset=\"0\"/><GradientStop Color=\"#146E5CF0\" Offset=\"0.5\"/><GradientStop Color=\"#006E5CF0\" Offset=\"1\"/></RadialGradientBrush></Border.Background></Border>",
            "<SolidColorBrush x:Key=\"AccentGrad\" Color=\"#4CC2FF\"/>", "<LinearGradientBrush x:Key=\"AccentGrad\" StartPoint=\"0,0\" EndPoint=\"1,1\"><GradientStop Color=\"#6E5CF0\" Offset=\"0\"/><GradientStop Color=\"#9A6BF7\" Offset=\"1\"/></LinearGradientBrush>",
            "BorderThickness=\"1,1,0,0\" CornerRadius=\"9,0,0,0\" Margin=\"0\"", "BorderThickness=\"1\" CornerRadius=\"16\" Margin=\"0,4,10,10\"",
            "Property=\"CornerRadius\" Value=\"6\"", "Property=\"CornerRadius\" Value=\"14\"" };
        public static string Apply(string xaml)
        {
            ThemeChoice t = Now; Dictionary<string, string> map = new Dictionary<string, string>(); for (int i = 0; i < Base.Length; i++) map[Base[i]] = t.Colours[i];
            xaml = Regex.Replace(xaml, "#[0-9A-F]{6}\\b", m => { string v; return map.TryGetValue(m.Value, out v) ? v : m.Value; }); if (!t.Round) return xaml;
            xaml = Regex.Replace(xaml, "CornerRadius=\"([456])\"", m => "CornerRadius=\"" + (m.Groups[1].Value == "6" ? "10" : m.Groups[1].Value == "5" ? "9" : "7") + "\"");
            for (int i = 0; i < Shapes.Length; i += 2) xaml = xaml.Replace(Shapes[i].Replace("#4CC2FF", t.Colours[8]), Shapes[i + 1]); return xaml;
        }
    }
}
