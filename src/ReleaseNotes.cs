using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Khub
{
    /// The changelog as it is on GitHub, shown inside Khub
    internal class NoteVersion
    {
        public string Version; public List<KeyValuePair<string, List<string>>> Parts = new List<KeyValuePair<string, List<string>>>();
        public static List<NoteVersion> Read(string md)
        {
            List<NoteVersion> r = new List<NoteVersion>();
            foreach (string l in md.Split('\n').Select(x => x.TrimEnd()))
            {
                if (l.StartsWith("## ")) r.Add(new NoteVersion { Version = l.Substring(3).Trim() });
                else if (l.StartsWith("### ") && r.Count > 0) r[r.Count - 1].Parts.Add(new KeyValuePair<string, List<string>>(l.Substring(4), new List<string>()));
                else if (l.StartsWith("- ") && r.Count > 0 && r[r.Count - 1].Parts.Count > 0) r[r.Count - 1].Parts.Last().Value.Add(l.Substring(2));
            }
            return r;
        }
        public static List<NoteVersion> All(int lang) { return Read(App.Resource(lang == 0 ? "notes-tr.md" : "notes-en.md")); }
    }

    internal static class NoteWindow
    {
        public static Window Make(Window owner)
        {
            Func<string, Brush> brush = k => (Brush)owner.FindResource(k); Style dim = (Style)owner.FindResource("Dim"); StackPanel p = new StackPanel { Margin = new Thickness(0, 0, 14, 0) }; string now = Update.Current.ToString(3); bool first = true;
            Window w = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = false,
                Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, Resources = owner.Resources, FontFamily = owner.FontFamily, FontSize = owner.FontSize, Foreground = owner.Foreground, UseLayoutRounding = true, Title = "Khub", ShowActivated = !MainWindow.TestMode };
            foreach (NoteVersion v in NoteVersion.All(L.Lang))
            {
                if (!first) p.Children.Add(new Border { Height = 1, Background = brush("Line"), Margin = new Thickness(0, 12, 0, 16) }); first = false;
                StackPanel head = new StackPanel { Orientation = Orientation.Horizontal }; head.Children.Add(new TextBlock { Text = v.Version, FontSize = 16, FontWeight = FontWeights.SemiBold }); if (v.Version == now) head.Children.Add(new TextBlock { Text = L.T("rn_this"), FontSize = 12, Foreground = brush("AccentText"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 2, 0, 0) }); p.Children.Add(head);
                foreach (KeyValuePair<string, List<string>> part in v.Parts)
                {
                    p.Children.Add(new TextBlock { Text = part.Key, Style = dim, FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 8, 0, 4) });
                    foreach (string line in part.Value)
                    {
                        DockPanel d = new DockPanel { Margin = new Thickness(0, 0, 0, 6) }; TextBlock dot = new TextBlock { Text = "•", Width = 16 }; DockPanel.SetDock(dot, Dock.Left); d.Children.Add(dot);
                        TextBlock t = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20 }; string[] bits = Regex.Split(line, @"\*\*"); for (int i = 0; i < bits.Length; i++) if (bits[i] != "") t.Inlines.Add(new Run(bits[i]) { FontWeight = i % 2 == 1 ? FontWeights.SemiBold : FontWeights.Normal }); d.Children.Add(t); p.Children.Add(d);
                    }
                }
            }
            Button ok = new Button { Content = L.T("dlg_ok"), MinWidth = 110, Style = (Style)owner.FindResource("Primary"), IsCancel = true, IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
            TextBlock title = new TextBlock { Text = L.T("rn_tab"), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 16) }; DockPanel body = new DockPanel(); DockPanel.SetDock(title, Dock.Top); DockPanel.SetDock(ok, Dock.Bottom); body.Children.Add(title); body.Children.Add(ok);
            body.Children.Add(new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = true, FocusVisualStyle = null });
            w.Content = new Border { Width = 660, Height = Math.Max(380, Math.Min(680, owner.ActualHeight - 90)), Padding = new Thickness(26, 24, 14, 24), CornerRadius = new CornerRadius(14), Background = brush("Panel"), BorderBrush = brush("Line"), BorderThickness = new Thickness(1), Child = body }; ok.Margin = new Thickness(0, 20, 12, 0);
            ok.Click += delegate { w.Close(); }; w.Loaded += delegate { ok.Focus(); }; Dialog.Hide(w); return w;
        }
        public static void Show(Window owner) { UIElement back = (UIElement)owner.Content; double old = back.Opacity; back.Opacity = 0.45; try { Make(owner).ShowDialog(); } finally { back.Opacity = old; } }
    }
}
