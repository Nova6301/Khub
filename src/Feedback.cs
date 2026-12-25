using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Khub
{
    /// Suggestions written in Khub go to the project's own site, which passes them on to the developer. Only what the user typed, the Khub version and the language are sent.
    internal static class Feedback
    {
        public const string Site = "https://klydo-hub.vercel.app", Address = Site + "/api/feedback", Discord = "https://discord.gg/CAdk8z7t2j"; public const int Min = 5, Max = 1500, ContactMax = 80;
        internal static Func<string, string, string> Post = (text, contact) => Send(Address, text, contact); // tests put something else here

        public static string Json(string s)
        {
            StringBuilder b = new StringBuilder("\""); foreach (char c in s ?? "") if (c == '"' || c == '\\') b.Append('\\').Append(c); else if (c < 32 || c > 126) b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c);
            return b.Append('"').ToString();
        }
        public static string Body(string text, string contact) { return "{\"text\":" + Json(text) + ",\"contact\":" + Json(contact) + ",\"version\":" + Json(Update.Current.ToString(3)) + ",\"lang\":" + Json(L.Lang == 0 ? "tr" : "en") + "}"; }
        /// Null when it arrived, otherwise the key of the text that says why not
        public static string Send(string address, string text, string contact)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; HttpWebRequest q = (HttpWebRequest)WebRequest.Create(address);
                q.Method = "POST"; q.ContentType = "application/json"; q.UserAgent = "Khub"; q.AllowAutoRedirect = false; q.Timeout = q.ReadWriteTimeout = 15000; q.ServicePoint.Expect100Continue = false;
                byte[] data = Encoding.ASCII.GetBytes(Body(text, contact)); q.ContentLength = data.Length; using (Stream s = q.GetRequestStream()) s.Write(data, 0, data.Length);
                using (HttpWebResponse r = (HttpWebResponse)q.GetResponse()) return r.StatusCode == HttpStatusCode.OK ? null : "fb_fail";
            }
            catch (WebException e) { HttpWebResponse r = e.Response as HttpWebResponse; if (r == null) return "fb_offline"; using (r) return (int)r.StatusCode == 429 ? "fb_busy" : "fb_fail"; }
            catch (Exception) { return "fb_fail"; }
        }

        static string draft = "", draftContact = ""; // kept when the window is closed without sending
        public static Window Make(Window owner)
        {
            Func<string, Brush> brush = k => (Brush)owner.FindResource(k); Func<string, string, TextBlock> label = (t, style) => new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Style = (Style)owner.FindResource(style) };
            Window w = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = false,
                Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, Resources = owner.Resources, FontFamily = owner.FontFamily, FontSize = owner.FontSize, Foreground = owner.Foreground, UseLayoutRounding = true, Title = "Khub", ShowActivated = !MainWindow.TestMode };
            TextBox text = new TextBox { Name = "FbText", Text = draft, MaxLength = Max, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 150, Padding = new Thickness(10, 8, 6, 8), VerticalContentAlignment = VerticalAlignment.Stretch, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            TextBox contact = new TextBox { Name = "FbContact", Text = draftContact, MaxLength = ContactMax };
            TextBlock count = label("", "Dim"), state = label("", "Dim"); count.FontSize = 12; count.HorizontalAlignment = HorizontalAlignment.Right; count.Margin = new Thickness(0, 4, 0, 0); state.VerticalAlignment = VerticalAlignment.Center; state.Margin = new Thickness(0, 0, 12, 0);
            Button send = new Button { Name = "FbSend", Content = L.T("fb_send"), MinWidth = 110, Style = (Style)owner.FindResource("Primary") }, no = new Button { Content = L.T("dlg_no"), MinWidth = 110, Margin = new Thickness(0, 0, 10, 0), IsCancel = true };
            System.Windows.Automation.AutomationProperties.SetName(text, L.T("fb_title")); System.Windows.Automation.AutomationProperties.SetName(contact, L.T("fb_contact"));
            Action fresh = delegate { count.Text = text.Text.Length + " / " + Max; send.IsEnabled = text.IsEnabled && text.Text.Trim().Length >= Min; }; text.TextChanged += delegate { fresh(); }; fresh();
            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal }; buttons.Children.Add(no); buttons.Children.Add(send);
            DockPanel foot = new DockPanel { Margin = new Thickness(0, 20, 0, 0) }; DockPanel.SetDock(buttons, Dock.Right); foot.Children.Add(buttons); foot.Children.Add(state);
            TextBlock head = label(L.T("fb_title"), "H2"), sub = label(L.T("fb_sub"), "Dim"), ask = label(L.T("fb_contact"), "Lbl"), note = label(L.T("fb_note"), "Dim"); head.FontSize = 18; head.Margin = new Thickness(0, 0, 0, 4); sub.Margin = new Thickness(0, 0, 0, 14); ask.Margin = new Thickness(0, 4, 0, 6); note.FontSize = 12; note.Margin = new Thickness(0, 10, 0, 0);
            StackPanel body = new StackPanel(); foreach (UIElement x in new UIElement[] { head, sub, text, count, ask, contact, note, foot }) body.Children.Add(x);
            bool sent = false;
            send.Click += async delegate
            {
                string t = text.Text.Trim(), c = contact.Text.Trim(); text.IsEnabled = contact.IsEnabled = send.IsEnabled = false; state.Text = L.T("fb_sending");
                string error = await Task.Run(() => Post(t, c)); if (error != null) { text.IsEnabled = contact.IsEnabled = true; state.Text = L.T(error); fresh(); return; }
                sent = true; draft = ""; draftContact = c; head.Text = L.T("fb_done"); sub.Text = L.T("fb_done_s"); sub.Margin = new Thickness(0); foreach (UIElement x in new UIElement[] { text, count, ask, contact, note, send, state }) x.Visibility = Visibility.Collapsed; no.Content = L.T("dlg_ok"); no.Margin = new Thickness(0); no.Focus();
            };
            w.Closed += delegate { if (!sent) { draft = text.Text; draftContact = contact.Text; } };
            w.Content = new Border { Width = 520, Padding = new Thickness(26), CornerRadius = new CornerRadius(14), Background = brush("Panel"), BorderBrush = brush("Line"), BorderThickness = new Thickness(1), Child = body };
            w.Loaded += delegate { text.Focus(); text.CaretIndex = text.Text.Length; }; Dialog.Hide(w); return w;
        }
        public static void Show(Window owner)
        {
            UIElement back = (UIElement)owner.Content; double old = back.Opacity; back.Opacity = 0.45; try { Make(owner).ShowDialog(); } finally { back.Opacity = old; }
        }
    }

    internal partial class MainWindow
    {
        void InitFoot() { Btn("SiteBtn").Click += delegate { Process_(Feedback.Site); }; Btn("DiscordBtn").Click += delegate { Process_(Feedback.Discord); }; Btn("IdeaBtn").Click += delegate { Feedback.Show(Window); }; Btn("NotesBtn").Click += delegate { NoteWindow.Show(Window); }; SizeChangedEventHandler fit = delegate { Show_("BetaText", Window.ActualWidth >= 1040); }; Window.SizeChanged += fit; }
    }
}
