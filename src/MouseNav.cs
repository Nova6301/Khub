using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Khub
{
    /// Back and forward buttons walk through the opened pages, the middle button scrolls like in a browser.
    internal partial class MainWindow
    {
        readonly Stack<int> back = new Stack<int>(), forward = new Stack<int>(); int current = -1; bool walking;
        ScrollViewer rolling; Point rollFrom; double rollAt; DispatcherTimer rollTimer;

        void InitMouse()
        {
            // The mouse test handles its own buttons, so they never arrive here
            Window.MouseDown += (s, e) =>
            {
                if (e.ChangedButton == MouseButton.XButton1) { GoBack(); e.Handled = true; }
                else if (e.ChangedButton == MouseButton.XButton2) { GoForward(); e.Handled = true; }
                else if (e.ChangedButton == MouseButton.Middle) { ScrollViewer v = Scroller(e.OriginalSource as DependencyObject); if (v != null) { StartRoll(v, e.GetPosition(Window)); e.Handled = true; } }
            };
            Window.PreviewMouseDown += (s, e) => { if (rolling != null) { StopRoll(); e.Handled = true; } };
            Window.PreviewMouseUp += (s, e) => { if (rolling == null || e.ChangedButton != MouseButton.Middle) return; if (Math.Abs(e.GetPosition(Window).Y - rollFrom.Y) > 12) StopRoll(); };
            Window.PreviewMouseWheel += delegate { StopRoll(); }; Window.PreviewKeyDown += delegate { StopRoll(); }; Window.Deactivated += delegate { StopRoll(); };
            rollTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) }; rollTimer.Tick += delegate { Roll(Mouse.GetPosition(Window).Y - rollFrom.Y); };
        }
        void Remember(int page)
        {
            if (!walking && current >= 0 && current != page) { back.Push(current); forward.Clear(); } current = page;
        }
        internal void GoBack()
        {
            if (current == 7 && mapNode != null && mapNode.Parent != null) { MapUp(); return; } // inside the space map, back leaves the folder
            if (back.Count == 0) return; forward.Push(current); walking = true; try { Go(back.Pop()); } finally { walking = false; }
        }
        internal void GoForward() { if (forward.Count == 0) return; back.Push(current); walking = true; try { Go(forward.Pop()); } finally { walking = false; } }

        internal static ScrollViewer Scroller(DependencyObject d)
        {
            while (d != null) { ScrollViewer v = d as ScrollViewer; if (v != null && v.ScrollableHeight > 0) return v; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
            return null;
        }
        internal void StartRoll(ScrollViewer v, Point from) { rolling = v; rollFrom = from; rollAt = v.VerticalOffset; if (TestMode) return; rollTimer.Start(); Mouse.OverrideCursor = Cursors.ScrollNS; }
        internal void StopRoll() { if (rolling == null) return; rolling = null; rollTimer.Stop(); if (!TestMode) Mouse.OverrideCursor = null; }
        /// The further the mouse is from where the button was pressed, the faster it scrolls
        internal void Roll(double distance)
        {
            if (rolling == null) return; double far = Math.Abs(distance) - 10; if (far <= 0) return;
            double step = Math.Sign(distance) * far * 0.11; if (rolling.CanContentScroll) step /= 36; // lists count in rows
            rollAt = Math.Max(0, Math.Min(rolling.ScrollableHeight, rollAt + step)); rolling.ScrollToVerticalOffset(rollAt);
        }
    }
}
