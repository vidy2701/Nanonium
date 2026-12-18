// Nanonium Launcher: the Night look (v1.0), built in code (no XAML), so the whole launcher compiles with the
// .NET Framework's own csc.exe and runs on any Windows 10/11 PC without installing anything.
// A near-black violet base, the icon's sunset pink-to-orange as the one accent, Bahnschrift for display type
// (ships with Windows) and Segoe UI for text. Everything clickable is a Border, so nothing falls back to the
// grey Windows look.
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
        public static readonly FontFamily Glyphs = new FontFamily("Segoe MDL2 Assets");

        static SolidColorBrush B(uint rgb) { var b = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)); b.Freeze(); return b; }

        public static readonly Brush Base = B(0x0F0A18);
        public static readonly Brush Side = B(0x140D20);
        public static readonly Brush Card = B(0x1B1329);
        public static readonly Brush CardHi = B(0x251B37);
        public static readonly Brush Rule = B(0x2E2443);
        public static readonly Brush White = B(0xF4EFFA);
        public static readonly Brush Soft = B(0xBDB2CF);
        public static readonly Brush Faint = B(0x82779A);
        public static readonly Brush Pink = B(0xEF4F8A);
        public static readonly Brush Orange = B(0xF28A3A);
        public static readonly Brush Good = B(0x7FE3A6);
        public static readonly Brush Warn = B(0xFFC66E);
        public static readonly Brush Bad = B(0xFF6F7D);
        public static readonly Brush Ink = B(0x1A0B22);
        public static readonly Brush Glass = Freeze(new SolidColorBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF)));

        static Brush Freeze(Brush b) { b.Freeze(); return b; }

        // The accent: the icon's sunset, left to right.
        public static readonly Brush Accent = Freeze(new LinearGradientBrush(Color.FromRgb(0xEF, 0x4F, 0x8A), Color.FromRgb(0xF2, 0x8A, 0x3A), 0));
        public static readonly Brush AccentDown = Freeze(new LinearGradientBrush(Color.FromRgb(0xEF, 0x4F, 0x8A), Color.FromRgb(0xF2, 0x8A, 0x3A), 90));

        // The home hero: dusk at the top fading into the night base, kept from the 0.x launcher.
        public static Brush Dusk()
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0x24, 0x0C, 0x42), 0.00));
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0x43, 0x13, 0x63), 0.40));
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0x86, 0x22, 0x7C), 0.70));
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0xC0, 0x3A, 0x6E), 0.88));
            g.GradientStops.Add(new GradientStop(Color.FromRgb(0xD9, 0x5E, 0x4E), 1.00));
            g.Freeze();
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
        public static TextBlock Label(string s, Brush color = null, double size = 11)
        {
            var t = new TextBlock { FontFamily = Display, FontSize = size, Foreground = color ?? Faint, FontWeight = FontWeights.SemiBold };
            t.Text = string.Join(" ", s.ToUpperInvariant().ToCharArray().Select(c => c.ToString()));
            return t;
        }

        public static TextBlock Glyph(string code, double size, Brush color)
        {
            return new TextBlock { Text = code, FontFamily = Glyphs, FontSize = size, Foreground = color, VerticalAlignment = VerticalAlignment.Center };
        }

        public static Border Line(double top = 10, double bottom = 10)
        {
            return new Border { Height = 1, Background = Rule, Margin = new Thickness(0, top, 0, bottom) };
        }

        public static Border Gap(double h) { return new Border { Height = h }; }

        public static Border Clickable(UIElement content, Action onClick, Brush background, Brush border, Thickness padding, double radius = 8)
        {
            var b = new Border
            {
                Child = content, Background = background ?? Brushes.Transparent, BorderBrush = border ?? Brushes.Transparent,
                BorderThickness = new Thickness(border == null ? 0 : 1), Padding = padding, Cursor = Cursors.Hand,
                SnapsToDevicePixels = true, CornerRadius = new CornerRadius(radius),
            };
            b.MouseLeftButtonUp += (s, e) => { if (onClick != null) onClick(); };
            b.MouseEnter += (s, e) => { b.Opacity = 0.85; };
            b.MouseLeave += (s, e) => { b.Opacity = 1; };
            return b;
        }

        public enum Kind { Primary, Secondary, Ghost, Danger }

        public static Border Button(string text, Action onClick, Kind kind = Kind.Secondary, string glyph = null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            Brush fg = kind == Kind.Primary ? Ink : kind == Kind.Danger ? Bad : White;
            if (glyph != null)
            {
                var g = Glyph(glyph, 13, fg);
                g.Margin = new Thickness(0, 0, 8, 0);
                row.Children.Add(g);
            }
            var t = Text(text, 13, fg, true);
            t.TextWrapping = TextWrapping.NoWrap;
            row.Children.Add(t);
            Brush bg = kind == Kind.Primary ? Accent : kind == Kind.Ghost ? null : CardHi;
            Brush bd = kind == Kind.Primary ? null : Rule;
            var b = Clickable(row, onClick, bg, bd, new Thickness(16, 8, 16, 8));
            b.HorizontalAlignment = HorizontalAlignment.Left;
            return b;
        }

        // The big PLAY: gradient, condensed capitals.
        public static Border PlayButton(string text, Action onClick, double size = 34)
        {
            var t = Big(text, size, Ink);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            var b = Clickable(t, onClick, Accent, null, new Thickness(46, 8, 46, 10), 10);
            b.HorizontalAlignment = HorizontalAlignment.Left;
            b.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Color.FromRgb(0xEF, 0x4F, 0x8A), BlurRadius = 28, ShadowDepth = 0, Opacity = 0.45 };
            return b;
        }

        public static Border Card_(UIElement content, Thickness? padding = null, Brush background = null)
        {
            return new Border
            {
                Child = content, Background = background ?? Card, BorderBrush = Rule, BorderThickness = new Thickness(1),
                Padding = padding ?? new Thickness(22, 18, 22, 18), CornerRadius = new CornerRadius(12), SnapsToDevicePixels = true,
            };
        }

        // A card with a label on top.
        public static Border Section(string label, UIElement content, string note = null)
        {
            var s = new StackPanel();
            s.Children.Add(Label(label));
            if (note != null) { var n = Text(note, 12, Faint); n.Margin = new Thickness(0, 6, 0, 0); s.Children.Add(n); }
            s.Children.Add(Gap(12));
            s.Children.Add(content);
            return Card_(s);
        }

        // A small coloured tag: "Ready", "In use", "Damaged".
        public static Border Pill(string text, Brush color)
        {
            var t = Text(text, 11.5, color, true);
            t.TextWrapping = TextWrapping.NoWrap;
            var bg = color.Clone();
            bg.Opacity = 0.14;
            return new Border { Child = t, Background = bg, CornerRadius = new CornerRadius(20), Padding = new Thickness(10, 2, 10, 3), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        }

        // A strip across the top of a page: a note with buttons ("last run crashed", "update ready").
        public static Border Banner(string glyph, Brush color, string title, string text, params UIElement[] actions)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var ic = Glyph(glyph, 20, color);
            ic.Margin = new Thickness(0, 0, 16, 0);
            g.Children.Add(ic);
            var txt = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            txt.Children.Add(Text(title, 14, White, true));
            if (!string.IsNullOrEmpty(text)) txt.Children.Add(Text(text, 12.5, Soft));
            Grid.SetColumn(txt, 1); g.Children.Add(txt);
            var act = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            foreach (var a in actions) { var fe = a as FrameworkElement; if (fe != null) fe.Margin = new Thickness(8, 0, 0, 0); act.Children.Add(a); }
            Grid.SetColumn(act, 2); g.Children.Add(act);
            var tint = color.Clone();
            tint.Opacity = 0.10;
            return new Border { Child = g, Background = tint, BorderBrush = color, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 14, 18, 14), Margin = new Thickness(0, 0, 0, 14) };
        }

        // A row of choices; the chosen one wears the accent.
        public static Border Segments(IList<string> values, string current, Action<string> pick, double minWidth = 0)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var frame = new Border { Child = row, Background = Base, BorderBrush = Rule, BorderThickness = new Thickness(1), Padding = new Thickness(3), CornerRadius = new CornerRadius(9), HorizontalAlignment = HorizontalAlignment.Right };
            var cells = new List<Border>();
            var texts = new List<TextBlock>();
            Action<string> paint = v =>
            {
                for (int i = 0; i < values.Count; i++)
                {
                    bool on = values[i] == v;
                    cells[i].Background = on ? Accent : Brushes.Transparent;
                    texts[i].Foreground = on ? Ink : Soft;
                    texts[i].FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
                }
            };
            foreach (var v in values)
            {
                string value = v;
                var t = new TextBlock { Text = Short(value), FontFamily = Body, FontSize = 12, Foreground = Soft, HorizontalAlignment = HorizontalAlignment.Center };
                var cell = new Border { Child = t, Padding = new Thickness(10, 3, 10, 4), Cursor = Cursors.Hand, Background = Brushes.Transparent, MinWidth = minWidth, ToolTip = value, CornerRadius = new CornerRadius(6) };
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
            panel.Children.Add(Clickable(Glyph("\uE76B", 11, Soft), () => move(-1), null, null, new Thickness(9, 4, 9, 4), 6));
            panel.Children.Add(shown);
            panel.Children.Add(Clickable(Glyph("\uE76C", 11, Soft), () => move(1), null, null, new Thickness(9, 4, 9, 4), 6));
            return new Border { Child = panel, Background = Base, BorderBrush = Rule, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(2), CornerRadius = new CornerRadius(9) };
        }

        // An on/off switch: a pill with a knob.
        public static Border Toggle(bool on, Action<bool> changed)
        {
            var knob = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = White, VerticalAlignment = VerticalAlignment.Center };
            var track = new Border { Width = 40, Height = 22, CornerRadius = new CornerRadius(11), Padding = new Thickness(3), Child = knob, Cursor = Cursors.Hand, BorderThickness = new Thickness(1) };
            bool state = on;
            Action paint = () =>
            {
                track.Background = state ? Accent : Base;
                track.BorderBrush = state ? Brushes.Transparent : Rule;
                knob.HorizontalAlignment = state ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                knob.Background = state ? White : Faint;
            };
            paint();
            track.MouseLeftButtonUp += (s, e) => { state = !state; paint(); changed(state); };
            return track;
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

        // A label and value pair in a two-column list.
        public static Grid Pair(string name, UIElement value, double nameWidth = 170)
        {
            var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(nameWidth) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var n = Text(name, 13, Faint);
            n.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(n);
            Grid.SetColumn(value, 1);
            g.Children.Add(value);
            return g;
        }

        // A row: title and note on the left, whatever controls on the right.
        public static Grid Row(string title, string note, UIElement right)
        {
            var g = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var s = new StackPanel { Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            s.Children.Add(Text(title, 13.5, White, true));
            if (!string.IsNullOrEmpty(note)) s.Children.Add(Text(note, 12, Faint));
            g.Children.Add(s);
            if (right != null)
            {
                var fe = right as FrameworkElement;
                if (fe != null) fe.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(right, 1);
                g.Children.Add(right);
            }
            return g;
        }

        public static StackPanel Buttons(params UIElement[] items)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            for (int i = 0; i < items.Length; i++)
            {
                var fe = items[i] as FrameworkElement;
                if (fe != null && i > 0) fe.Margin = new Thickness(8, 0, 0, 0);
                p.Children.Add(items[i]);
            }
            return p;
        }

        // A page: big title, a line under it, then the content, scrolling.
        public static UIElement Page(string title, string intro, UIElement body)
        {
            var s = new StackPanel { Margin = new Thickness(0, 0, 14, 24) };
            s.Children.Add(Big(title, 44));
            if (intro != null) { var t = Text(intro, 13.5, Soft); t.Margin = new Thickness(0, 4, 0, 0); t.MaxWidth = 900; t.HorizontalAlignment = HorizontalAlignment.Left; s.Children.Add(t); }
            s.Children.Add(Gap(20));
            s.Children.Add(body);
            return Scroll(s);
        }

        public static ScrollViewer Scroll(UIElement content)
        {
            return new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        }

        // Cards side by side, sharing the width.
        public static Grid Columns(double gap, params UIElement[] items)
        {
            var g = new Grid();
            for (int i = 0; i < items.Length; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var fe = items[i] as FrameworkElement;
                if (fe != null) fe.Margin = new Thickness(i == 0 ? 0 : gap / 2, 0, i == items.Length - 1 ? 0 : gap / 2, 0);
                Grid.SetColumn(items[i], i);
                g.Children.Add(items[i]);
            }
            return g;
        }

        // A number with its label under it.
        public static StackPanel Stat(string value, string label, Brush color = null)
        {
            var s = new StackPanel();
            s.Children.Add(Big(value, 40, color ?? White));
            s.Children.Add(Label(label));
            return s;
        }
    }
}
