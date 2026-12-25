using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Khub
{
    /// The wheel glides instead of jumping, in every window and list. The nearest area that can still move does; at its end the one around it goes on.
    internal static class Glide
    {
        class Run { public double To, At; }
        const double Soft = 0.075; // seconds until about two thirds of the way are done
        static readonly Dictionary<ScrollViewer, Run> runs = new Dictionary<ScrollViewer, Run>(); static readonly Stopwatch clock = new Stopwatch(); static bool on; static TimeSpan frame;
        internal static int Frames;

        public static void Init()
        {
            EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler((s, e) => { if (Turn(e.OriginalSource as DependencyObject, e.Delta)) e.Handled = true; }));
            EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseDownEvent, new MouseButtonEventHandler((s, e) => Stop())); EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewKeyDownEvent, new KeyEventHandler((s, e) => Stop()));
        }
        /// These use the wheel themselves
        static bool Own(DependencyObject d) { FrameworkElement f = d as FrameworkElement; return d is CaseView || f != null && f.Name == "IMouse"; }
        static DependencyObject Up(DependencyObject d) { return d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); }
        static ScrollViewer Target(DependencyObject d, int delta, out bool own)
        {
            own = false; ScrollViewer any = null; for (; d != null; d = Up(d))
            {
                if (Own(d)) { own = true; return null; } ScrollViewer v = d as ScrollViewer; if (v == null || v.ScrollableHeight < 1 || v.ComputedVerticalScrollBarVisibility != Visibility.Visible && v.VerticalScrollBarVisibility != ScrollBarVisibility.Hidden) continue;
                if (any == null) any = v; Run r; double at = runs.TryGetValue(v, out r) ? r.To : v.VerticalOffset; if (delta > 0 ? at > .5 : at < v.ScrollableHeight - .5) return v;
            }
            return any;
        }
        /// True when the wheel was used here
        internal static bool Turn(DependencyObject from, int delta)
        {
            if (delta == 0 || (Keyboard.Modifiers & ModifierKeys.Control) != 0) return false; bool own; ScrollViewer v = Target(from, delta, out own); if (own || v == null) return false;
            int lines = SystemParameters.WheelScrollLines; double step = lines < 0 ? v.ViewportHeight * .9 : Math.Min(lines * 36.0, v.ViewportHeight * .9), way = -delta / 120.0 * step;
            Run r; if (!runs.TryGetValue(v, out r)) runs[v] = r = new Run { At = v.VerticalOffset, To = v.VerticalOffset }; if ((r.To - r.At) * way < 0) r.To = r.At; // turning back answers at once
            r.To = Math.Max(0, Math.Min(v.ScrollableHeight, r.To + way)); if (!SystemParameters.ClientAreaAnimation) { v.ScrollToVerticalOffset(r.To); runs.Remove(v); return true; }
            if (!on) { on = true; clock.Restart(); frame = TimeSpan.MinValue; CompositionTarget.Rendering += Tick; } return true;
        }
        static void Tick(object s, EventArgs e) { TimeSpan now = ((RenderingEventArgs)e).RenderingTime; if (now == frame) return; frame = now; double dt = Math.Min(.05, clock.Elapsed.TotalSeconds); clock.Restart(); Frames++; Step(dt); }
        internal static void Step(double dt)
        {
            foreach (ScrollViewer v in runs.Keys.ToList())
            {
                Run r = runs[v]; r.To = Math.Min(r.To, v.ScrollableHeight); r.At += (r.To - r.At) * (1 - Math.Exp(-dt / Soft)); bool there = Math.Abs(r.To - r.At) < .6; if (there) r.At = r.To; v.ScrollToVerticalOffset(Math.Round(r.At)); if (there || !v.IsVisible) runs.Remove(v);
            }
            if (runs.Count == 0) Stop();
        }
        public static void Stop() { runs.Clear(); if (!on) return; on = false; CompositionTarget.Rendering -= Tick; }
    }
}
