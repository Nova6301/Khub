using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Khub
{
    static partial class Tests
    {
        static void WinTests()
        {
            Func<string, bool, KmsKind> j = (h, d) => WinState.Judge(h, d, "EV-PC");
            Ok(new[] { "kms.msguides.com", "KMS8.MSGuides.com.", "msguides.com:1688", "127.0.0.2", "localhost", "ev-pc", "kms.digiboy.ir" }.All(h => j(h, false) == KmsKind.Fake) && j("127.0.0.1", true) == KmsKind.Fake, "Windows status: fake servers are recognised");
            Ok(j("kms.okul.edu.tr", false) == KmsKind.Unknown && j("notmsguides.com", false) == KmsKind.Unknown && j("kms.sirket.local", true) == KmsKind.Work && j("EV-PC", true) == KmsKind.Work && j("", false) == KmsKind.None && j(null, true) == KmsKind.None, "Windows status: a school or company server is not called fake");
            Func<string, long, bool, WinState> w = (c, m, a) => new WinState { Read = true, Active = a, Channel = c, Minutes = m };
            Ok(w("OEM:DM", 0, true).TypeText == L.T("wa_oem") && w("Retail", 0, true).UntilText == L.T("wa_forever") && w("Volume:GVLK", 259200, true).UntilText.Contains("180") && w("Volume:MAK", 0, true).TypeText == L.T("wa_mak") && w("EVAL", 129600, true).UntilText == string.Format(L.T("wa_ends"), 90) && w("Retail", 0, false).UntilText == "—", "Windows status: type and validity");
            WinState f = w("Volume:GVLK", 1000, true); f.Hosts.Add("kms.okul.edu.tr"); f.Hosts.Add("127.0.0.1"); Ok(f.Kind == KmsKind.Fake && f.Host == "127.0.0.1" && f.Check().Level == 3 && f.Check().Page == 3 && w("Retail", 0, true).Check().Level == 0 && new WinState().Check() == null, "Windows status: the worst server counts, and nothing read means nothing claimed");
            Ok(WinState.Edition("[4.0] Professional OEM:DM") == "Windows Pro" && WinState.Edition("[4.0] CoreSingleLanguage OEM:DM") == "Windows Home Single Language" && WinState.Edition("") == "Windows" && WinState.Key("ABCDE-12345-ABCDE-12345-ABCDE") && !WinState.Key("x") && WinState.Hidden("ABCDE-12345-ABCDE-12345-ZZZZZ") == "•••••-•••••-•••••-•••••-ZZZZZ", "Windows status: edition and hidden key");
            System.Diagnostics.Stopwatch t = System.Diagnostics.Stopwatch.StartNew(); WinState me = WinState.Get(); if (Ci && !me.Read) Note("no licensing service here"); else Ok(me.Read && me.TypeText != "—", "Windows status: read from this PC in " + t.ElapsedMilliseconds + " ms: " + me.StateText + ", " + me.TypeText + ", " + me.UntilText + ", server " + me.Kind + ", stored key " + (me.Embedded != "" ? "yes" : "no"));
        }
        static void WinPage(string to)
        {
            MainWindow.TestMode = true; Settings.Set("theme", Environment.GetEnvironmentVariable("KHUB_THEME") ?? Theme.Default); MainWindow mw = Open("3"); mw.Go(3); Pump(5000); Action<string> shot = n => { Pump(400); ((FrameworkElement)mw.Window.FindName("WCard")).BringIntoView(); Pump(400); Shot(mw.Window, to + n); };
            shot("-real.png"); WinState w = new WinState { Read = true, Active = true, Channel = "Volume:GVLK", Minutes = 172 * 1440, Embedded = "ABCDE-12345-FGHJK-67890-XYZ12", EmbeddedFor = "Windows Home" }; w.Hosts.Add("kms.msguides.com"); mw.ShowWin(w); shot("-fake.png"); mw.Window.Width = 980; mw.Window.Height = 620; shot("-small.png");
            TextBlock key = (TextBlock)mw.Window.FindName("WKey"); string a = key.Text; ((Button)mw.Window.FindName("WShow")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Ok(!a.Contains("ABCDE") && key.Text == w.Embedded, "Windows status: the key is hidden until it is asked for"); mw.Window.Close();
        }
    }
}
