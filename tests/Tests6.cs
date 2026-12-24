using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace Khub
{
    internal static partial class Tests
    {
        /// A stand-in for the site on this PC: answers once and hands back what it was sent
        static string Answer(int code, out string got)
        {
            TcpListener l = new TcpListener(IPAddress.Loopback, 0); l.Start(); string seen = null;
            Thread t = new Thread(() =>
            {
                using (TcpClient c = l.AcceptTcpClient())
                {
                    c.ReceiveTimeout = 4000; NetworkStream s = c.GetStream(); byte[] b = new byte[65536]; int n = 0; string x = "";
                    while (true) { int k = s.Read(b, n, b.Length - n); if (k <= 0) break; n += k; x = Encoding.ASCII.GetString(b, 0, n); int h = x.IndexOf("\r\n\r\n"); if (h < 0) continue; string len = x.Split('\n').First(y => y.StartsWith("Content-Length:")); if (n >= h + 4 + int.Parse(len.Substring(15).Trim())) break; }
                    seen = x; byte[] r = Encoding.ASCII.GetBytes("HTTP/1.1 " + code + " X\r\nContent-Length: 2\r\nConnection: close\r\n" + (code == 302 ? "Location: http://127.0.0.1:1/\r\n" : "") + "\r\n{}"); s.Write(r, 0, r.Length);
                }
            }) { IsBackground = true }; t.Start();
            string result = Feedback.Send("http://127.0.0.1:" + ((IPEndPoint)l.LocalEndpoint).Port + "/", "Şu \"özellik\"\nolsa \\ iyi", "ali#1"); t.Join(5000); l.Stop(); got = seen ?? ""; return result;
        }
        static void FeedbackTests()
        {
            string got, x; string ok = Answer(200, out got);
            Ok(ok == null && got.StartsWith("POST / ") && got.Contains("application/json") && got.Contains("\"text\":\"\\u015eu \\\"\\u00f6zellik\\\"\\u000aolsa \\\\ iyi\",\"contact\":\"ali#1\",\"version\":\"" + Update.Current.ToString(3) + "\""), "suggestion: sent as safe JSON");
            Ok(!got.Contains(Environment.UserName) && !got.Contains(Environment.MachineName), "suggestion: nothing about the PC is sent");
            Ok(Answer(429, out x) == "fb_busy" && Answer(503, out x) == "fb_fail" && Answer(302, out x) == "fb_fail", "suggestion: refusals and redirects are not taken for success");
            Ok(Feedback.Send("http://127.0.0.1:1/", "deneme", "") == "fb_offline" && Feedback.Address.StartsWith("https://"), "suggestion: says when there is no connection");
        }
        static T Part<T>(Window w, string name) where T : FrameworkElement { return Find<T>((DependencyObject)w.Content).First(k => k.Name == name); }
        static void FeedbackPage(MainWindow mw, string shots)
        {
            Func<string, string, string> real = Feedback.Post; string sent = null, answer = "fb_offline"; Feedback.Post = (t, c) => { sent = t + "|" + c; return answer; };
            try
            {
                Window w = Feedback.Make(mw.Window); w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -5000; w.Show(); Pump(200); TextBox text = Part<TextBox>(w, "FbText"); Button send = Part<Button>(w, "FbSend"); Action click = () => send.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Ok(!send.IsEnabled, "suggestion window: nothing to send yet"); text.Text = "Sıcaklık göstergesinin rengini değiştirebilsek güzel olur.\nBir de fan için profil kaydetme."; Part<TextBox>(w, "FbContact").Text = "ornek_kullanici"; Pump(200); Ok(send.IsEnabled, "suggestion window: can be sent"); if (shots != null) Shot(w, shots + @"\feedback.png");
                click(); PumpUntil(() => text.IsEnabled && sent != null, 5000); Pump(100); Ok(sent.EndsWith("|ornek_kullanici") && text.Text.Length > 20 && send.IsEnabled, "suggestion window: the text stays when sending fails"); if (shots != null) Shot(w, shots + @"\feedback-error.png");
                w.Close(); w = Feedback.Make(mw.Window); w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -5000; w.Show(); Pump(200); text = Part<TextBox>(w, "FbText"); send = Part<Button>(w, "FbSend"); Ok(text.Text.Length > 20, "suggestion window: the text is still there after closing");
                answer = null; click(); PumpUntil(() => !text.IsVisible, 5000); Pump(100); Ok(!text.IsVisible && !send.IsVisible, "suggestion window: says thank you"); if (shots != null) Shot(w, shots + @"\feedback-done.png"); w.Close();
                double width = mw.Window.Width, height = mw.Window.Height; mw.Go(11); mw.Window.Width = 980; mw.Window.Height = 620; Pump(400); if (shots != null) Shot(mw.Window, shots + @"\small.png");
                Button site = (Button)mw.Window.FindName("SiteBtn"), idea = (Button)mw.Window.FindName("IdeaBtn"); double right = idea.TranslatePoint(new Point(idea.ActualWidth, 0), mw.Window).X, left = site.TranslatePoint(new Point(0, 0), mw.Window).X; Ok(right <= left, "bottom line fits the smallest window: " + right.ToString("0") + " / " + left.ToString("0"));
                mw.Window.Width = width; mw.Window.Height = height; Pump(300);
            }
            finally { Feedback.Post = real; }
        }
    }
}
