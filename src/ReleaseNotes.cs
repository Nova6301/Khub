using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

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

    internal partial class MainWindow
    {
        void LoadNotes()
        {
            StackPanel p = F<StackPanel>("PNotes"); if (p.Children.Count > 0) return; string now = Update.Current.ToString(3);
            foreach (NoteVersion v in NoteVersion.All(L.Lang))
            {
                StackPanel s = new StackPanel(); StackPanel head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 2) }; head.Children.Add(new TextBlock { Text = v.Version, FontSize = 18, FontWeight = FontWeights.SemiBold });
                if (v.Version == now) { TextBlock t = new TextBlock { Text = L.T("rn_this"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 2, 0, 0) }; t.SetResourceReference(TextBlock.ForegroundProperty, "AccentText"); head.Children.Add(t); } s.Children.Add(head);
                foreach (KeyValuePair<string, List<string>> part in v.Parts)
                {
                    s.Children.Add(new TextBlock { Text = part.Key, Style = (Style)Window.FindResource("Dim"), FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 4) });
                    foreach (string line in part.Value)
                    {
                        DockPanel d = new DockPanel { Margin = new Thickness(0, 0, 0, 6), MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Left }; TextBlock dot = new TextBlock { Text = "•", Width = 16 }; DockPanel.SetDock(dot, Dock.Left); d.Children.Add(dot);
                        TextBlock t = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 20 }; string[] bits = Regex.Split(line, @"\*\*"); for (int i = 0; i < bits.Length; i++) if (bits[i] != "") t.Inlines.Add(new Run(bits[i]) { FontWeight = i % 2 == 1 ? FontWeights.SemiBold : FontWeights.Normal }); d.Children.Add(t); s.Children.Add(d);
                    }
                }
                p.Children.Add(new Border { Style = (Style)Window.FindResource("Card"), Padding = new Thickness(18, 14, 18, 10), Margin = new Thickness(0, 0, 0, 10), Child = s });
            }
        }
    }
}
