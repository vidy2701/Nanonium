// Nanonium Launcher: the Dusk look, built in code (no XAML), so the whole launcher compiles with the
// .NET Framework's own csc.exe and runs on any Windows 10/11 PC without installing anything.
// Palette taken from a sunset gradient; display type is Bahnschrift Condensed Bold (ships with Windows),
// body text Segoe UI. Everything clickable is a Border, so nothing falls back to the grey Windows look.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Nanonium
{
    public static class Ui
    {
        public static readonly FontFamily Display = new FontFamily("Bahnschrift");
        public static readonly FontFamily Body = new FontFamily("Segoe UI");
        public static readonly Color Ink = Color.FromRgb(0x2A, 0x0E, 0x52);
        public static readonly Brush White = Brushes.White;
        public static readonly Brush Soft = new SolidColorBrush(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF));
        public static readonly Brush Faint = new SolidColorBrush(Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF));
        public static readonly Brush Rule = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
        public static readonly Brush Glass = new SolidColorBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF));
        public static readonly Brush InkBrush = new SolidColorBrush(Ink);
        public static readonly Brush Good = new SolidColorBrush(Color.FromRgb(0xB6, 0xF5, 0xC8));
        public static readonly Brush Warn = new SolidColorBrush(Color.FromRgb(0xFF, 0xD3, 0x8A));

        public static Brush Dusk(bool settings)
        {
            // 170 degrees, deep violet at the top to amber at the bottom; settings pages keep the warm band lower.
            var g = new LinearGradientBrush { StartPoint = new Point(0.42, 0), EndPoint = new Point(0.58, 1) };
            if (settings)
            {
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0x1E, 0x0A, 0x3E), 0.00));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0x2E, 0x10, 0x58), 0.32));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0x3B, 0x14, 0x6B), 0.58));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0x6A, 0x1D, 0x86), 0.76));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0xC9, 0x34, 0x9B), 0.87));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0xF3, 0x6A, 0x78), 0.94));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xB4, 0x58), 1.00));
            }
            else
            {
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0x22, 0x0B, 0x45), 0.00));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0x3B, 0x14, 0x6B), 0.30));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0x7B, 0x20, 0x8F), 0.55));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0xC9, 0x34, 0x9B), 0.70));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0xF3, 0x6A, 0x78), 0.80));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0x9B, 0x55), 0.90));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xB4, 0x58), 1.00));
            }
            return g;
        }

        public static TextBlock Text(string s, double size, Brush color, bool bold = false)
        {
            return new TextBlock { Text = s, FontFamily = Body, FontSize = size, Foreground = color, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
        }

        public static TextBlock Big(string s, double size, Brush color = null)
        {
            return new TextBlock
            {
                Text = s, FontFamily = Display, FontSize = size, Foreground = color ?? White,
                FontWeight = FontWeights.Bold, FontStretch = FontStretches.Condensed,
            };
        }

        // Tracked capitals, the small labels of the design.
        public static TextBlock Label(string s, Brush color = null, double size = 11.5)
        {
            var t = new TextBlock { FontFamily = Display, FontSize = size, Foreground = color ?? Soft, FontWeight = FontWeights.SemiBold };
            t.Text = string.Join(" ", s.ToUpperInvariant().ToCharArray().Select(c => c.ToString()));
            return t;
        }

        public static Border Line()
        {
            return new Border { Height = 1, Background = Rule, Margin = new Thickness(0, 8, 0, 8) };
        }

        public static Border Clickable(UIElement content, Action onClick, Brush background, Brush border, Thickness padding)
        {
            var b = new Border
            {
                Child = content, Background = background ?? Brushes.Transparent, BorderBrush = border ?? Brushes.Transparent,
                BorderThickness = new Thickness(border == null ? 0 : 1), Padding = padding, Cursor = Cursors.Hand,
                SnapsToDevicePixels = true,
            };
            b.MouseLeftButtonUp += (s, e) => { if (onClick != null) onClick(); };
            b.MouseEnter += (s, e) => { b.Opacity = 0.86; };
            b.MouseLeave += (s, e) => { b.Opacity = 1; };
            return b;
        }

        public static Border Button(string text, Action onClick, bool primary = false)
        {
            var t = primary ? Big(text, 30, InkBrush) : Label(text, White, 11.5);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            return Clickable(t, onClick, primary ? White : Glass, primary ? null : Rule, primary ? new Thickness(42, 10, 42, 10) : new Thickness(16, 9, 16, 9));
        }

        // A row of choices; the chosen one is white with dark text.
        public static Border Segments(IList<string> values, string current, Action<string> pick, double minWidth = 0)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var frame = new Border { Child = row, BorderBrush = Rule, BorderThickness = new Thickness(1), Padding = new Thickness(2), HorizontalAlignment = HorizontalAlignment.Right };
            var cells = new List<Border>();
            var texts = new List<TextBlock>();
            Action<string> paint = null;
            paint = v =>
            {
                for (int i = 0; i < values.Count; i++)
                {
                    bool on = values[i] == v;
                    cells[i].Background = on ? White : Brushes.Transparent;
                    texts[i].Foreground = on ? InkBrush : Soft;
                    texts[i].FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                }
            };
            foreach (var v in values)
            {
                string value = v;
                var t = new TextBlock { Text = Short(value), FontFamily = Body, FontSize = 12, Foreground = Soft, HorizontalAlignment = HorizontalAlignment.Center };
                var cell = new Border { Child = t, Padding = new Thickness(9, 3, 9, 3), Cursor = Cursors.Hand, Background = Brushes.Transparent, MinWidth = minWidth, ToolTip = value };
                cell.MouseLeftButtonUp += (s, e) => { paint(value); pick(value); };
                cells.Add(cell);
                texts.Add(t);
                row.Children.Add(cell);
            }
            paint(current);
            return frame;
        }

        // For long value lists: < value >.
        public static Border Stepper(IList<string> values, string current, Action<string> pick)
        {
            int index = Math.Max(0, values.IndexOf(current));
            var shown = new TextBlock { Text = current, FontFamily = Body, FontSize = 12.5, Foreground = White, MinWidth = 120, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            Action<int> move = d =>
            {
                index = (index + d + values.Count) % values.Count;
                shown.Text = values[index];
                pick(values[index]);
            };
            panel.Children.Add(Clickable(Text("‹", 16, Soft), () => move(-1), null, null, new Thickness(8, 0, 8, 2)));
            panel.Children.Add(shown);
            panel.Children.Add(Clickable(Text("›", 16, Soft), () => move(1), null, null, new Thickness(8, 0, 8, 2)));
            return new Border { Child = panel, BorderBrush = Rule, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(2) };
        }

        public static Border Check(bool on, Action<bool> changed)
        {
            var tick = new TextBlock { Text = "✓", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = InkBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var box = new Border { Width = 18, Height = 18, BorderBrush = White, BorderThickness = new Thickness(1.5), Child = tick, Cursor = Cursors.Hand };
            bool state = on;
            Action paint = () => { box.Background = state ? White : Brushes.Transparent; tick.Visibility = state ? Visibility.Visible : Visibility.Hidden; };
            paint();
            box.MouseLeftButtonUp += (s, e) => { state = !state; paint(); changed(state); };
            return box;
        }

        static string Short(string v)
        {
            switch (v)
            {
                case "default": return "Default";
                case "low": return "L";
                case "medium": return "M";
                case "high": return "H";
                case "ultra": return "U";
                case "very high": return "VH";
                case "off": return "Off";
                case "on": return "On";
                default: return v.Length > 0 ? char.ToUpper(v[0]) + v.Substring(1) : v;
            }
        }

        public static Border Panel(UIElement content)
        {
            return new Border { Child = content, Background = new SolidColorBrush(Color.FromArgb(0x55, 0x14, 0x06, 0x2C)), Padding = new Thickness(22, 18, 22, 18), CornerRadius = new CornerRadius(2) };
        }

        public static ScrollViewer Scroll(UIElement content)
        {
            return new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 10, 0) };
        }
    }
}
