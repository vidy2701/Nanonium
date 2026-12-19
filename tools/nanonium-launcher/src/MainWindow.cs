// Nanonium Launcher 1.0: the window and its pages.
// Home: PLAY, the last numbers, and what needs attention (a crash, an update). Tuning: profile, switches, pacing.
// Display / Graphics: settings.ini. Saves: the game's saved games and the launcher's copies. Versions: the
// installed release, file check and repair, updates and going back. Performance: benchmark and sessions.
// My PC: what this PC has and what that means. Help: problem report, folders, credits.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Nanonium
{
    public class MainWindow : Window
    {
        public const string LauncherVersion = "1.1";

        readonly Install install;
        readonly LauncherState state;
        GameSettings settings;
        Installed installed;
        Release latest;
        PcInfo pc;
        readonly Grid frame = new Grid();
        readonly ContentControl page = new ContentControl();
        readonly StackPanel nav = new StackPanel();
        readonly TextBlock status = Ui.Text("", 12, Ui.Soft);
        readonly TextBlock sideState = Ui.Text("", 11.5, Ui.Faint);
        readonly List<Tuple<string, string, Func<UIElement>>> pages = new List<Tuple<string, string, Func<UIElement>>>();
        string current = "Home";
        Process running;
        string runningWhat;
        DateTime runningSince;
        bool runningSafe;
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        public MainWindow()
        {
            install = Install.Find();
            state = new LauncherState(install);
            settings = new GameSettings(install.SettingsIni);
            installed = Updates.Find(install);
            try { pc = PcInfo.Read(install); } catch { }
            Title = "Nanonium";
            Width = 1320; Height = 840; MinWidth = 1120; MinHeight = 720;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = Ui.Body;
            Background = Ui.Base;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            StateChanged += (s, e) => frame.Margin = new Thickness(WindowState == WindowState.Maximized ? 7 : 0);
            var logo = Logo();
            if (logo != null) Icon = logo;

            var border = new Border { BorderBrush = Ui.Rule, BorderThickness = new Thickness(1), Child = frame };
            Content = border;
            frame.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(236) });
            frame.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            frame.Children.Add(Sidebar(logo));

            var main = new Grid();
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.Children.Add(TitleBar());
            page.Margin = new Thickness(40, 6, 26, 0);
            Grid.SetRow(page, 1); main.Children.Add(page);
            var foot = new Border { BorderBrush = Ui.Rule, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(40, 9, 26, 10), Child = status };
            Grid.SetRow(foot, 2); main.Children.Add(foot);
            Grid.SetColumn(main, 1);
            frame.Children.Add(main);

            pages.Add(Tuple.Create("Home", "\uE80F", (Func<UIElement>)HomePage));
            pages.Add(Tuple.Create("Tuning", "\uE9E9", (Func<UIElement>)TuningPage));
            pages.Add(Tuple.Create("Display", "\uE7F4", (Func<UIElement>)(() => SettingsPage("Display", r => r.Section == "picture", false))));
            pages.Add(Tuple.Create("Graphics", "\uE790", (Func<UIElement>)(() => SettingsPage("Graphics", r => r.Section != "picture", true))));
            pages.Add(Tuple.Create("Saves", "\uE74E", (Func<UIElement>)SavesPage));
            pages.Add(Tuple.Create("Versions", "\uE895", (Func<UIElement>)VersionsPage));
            pages.Add(Tuple.Create("Performance", "\uE9D9", (Func<UIElement>)PerformancePage));
            pages.Add(Tuple.Create("My PC", "\uE7F8", (Func<UIElement>)PcPage));
            pages.Add(Tuple.Create("Help", "\uE897", (Func<UIElement>)HelpPage));

            watch.Tick += (s, e) => Watch();
            watch.Start();

            if (!install.Valid)
                Say("No Nanonium install next to the launcher. Put Nanonium Launcher.exe in the Nanonium folder (beside Play Nanonium.cmd).", true);
            else if (!settings.Exists)
                Say("No settings.ini yet: start the game once with PLAY and it is written with the recommended settings.", false);
            else
                Say("Ready. " + VersionLabel + (Gpu.Length > 0 ? "  ·  " + Gpu : ""), false);
            Show("Home");
            CheckForUpdate(false);
        }

        static BitmapImage Logo()
        {
            try
            {
                var s = typeof(MainWindow).Assembly.GetManifestResourceStream("logo.png");
                if (s == null) return null;
                var b = new BitmapImage();
                b.BeginInit(); b.StreamSource = s; b.CacheOption = BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze();
                return b;
            }
            catch { return null; }
        }

        string Gpu { get { return pc != null && pc.Gpu.Length > 0 ? pc.Gpu : install.Gpu; } }

        string VersionLabel { get { return installed.Version.Length > 0 ? "Nanonium " + installed.Version : install.BuildName + " (own build)"; } }

        // ---------------------------------------------------------------- shell
        UIElement Sidebar(BitmapImage logo)
        {
            var side = new DockPanel { Background = Ui.Side };
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(22, 22, 0, 26) };
            if (logo != null) brand.Children.Add(new Image { Source = logo, Width = 40, Height = 40, Margin = new Thickness(0, 0, 12, 0) });
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Ui.Big("NANONIUM", 24));
            words.Children.Add(Ui.Label("Radeon build", Ui.Faint, 9.5));
            brand.Children.Add(words);
            WindowChrome.SetIsHitTestVisibleInChrome(brand, false);
            DockPanel.SetDock(brand, Dock.Top);
            side.Children.Add(brand);

            var bottom = new StackPanel { Margin = new Thickness(22, 0, 18, 20) };
            bottom.Children.Add(sideState);
            var gh = Ui.Clickable(Ui.Text("github.com/vidy2701/Nanonium", 11.5, Ui.Faint), () => Runner.Open("https://github.com/vidy2701/Nanonium"), null, null, new Thickness(0, 8, 0, 0), 0);
            bottom.Children.Add(gh);
            DockPanel.SetDock(bottom, Dock.Bottom);
            side.Children.Add(bottom);

            nav.Margin = new Thickness(12, 0, 12, 0);
            side.Children.Add(nav);
            return side;
        }

        UIElement TitleBar()
        {
            var g = new Grid { Background = Brushes.Transparent };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Func<string, Action, bool, Border> btn = (glyph, act, danger) =>
            {
                var b = new Border { Width = 46, Height = 44, Background = Brushes.Transparent, Child = Ui.Glyph(glyph, 10, Ui.Soft), Cursor = Cursors.Arrow };
                ((TextBlock)b.Child).HorizontalAlignment = HorizontalAlignment.Center;
                b.MouseEnter += (s, e) => b.Background = danger ? new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x3C)) : Ui.CardHi;
                b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
                b.MouseLeftButtonDown += (s, e) => e.Handled = true;
                // Handled here, so the bar's drag below does not take the mouse and swallow the click.
                b.MouseLeftButtonDown += (s, e) => e.Handled = true;
                b.MouseLeftButtonUp += (s, e) => act();
                return b;
            };
            // The caption is drawn by us (CaptionHeight 0), so the window buttons get plain clicks; dragging the
            // empty bar moves the window and a double-click maximizes.
            g.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2) { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; return; }
                try { DragMove(); } catch { }
            };
            buttons.Children.Add(btn("\uE921", () => WindowState = WindowState.Minimized, false));
            buttons.Children.Add(btn("\uE922", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized, false));
            buttons.Children.Add(btn("\uE8BB", Close, true));
            g.Children.Add(buttons);
            return g;
        }

        void PaintNav()
        {
            nav.Children.Clear();
            foreach (var p in pages)
            {
                string name = p.Item1;
                bool on = name == current;
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var bar = new Border { Background = on ? Ui.AccentDown : Brushes.Transparent, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 6, 0, 6) };
                row.Children.Add(bar);
                var content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 0) };
                var gl = Ui.Glyph(p.Item2, 15, on ? Ui.Pink : Ui.Faint);
                gl.Width = 22;
                content.Children.Add(gl);
                var t = Ui.Text(name, 13.5, on ? Ui.White : Ui.Soft, on);
                t.Margin = new Thickness(10, 0, 0, 0);
                t.VerticalAlignment = VerticalAlignment.Center;
                content.Children.Add(t);
                // A dot where something needs a look.
                if ((name == "Home" && state.LastCrash.Length > 0) || (name == "Versions" && UpdateWaiting))
                {
                    var dot = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = name == "Home" ? Ui.Warn : Ui.Orange, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    content.Children.Add(dot);
                }
                Grid.SetColumn(content, 1); row.Children.Add(content);
                var item = Ui.Clickable(row, () => Show(name), on ? Ui.CardHi : null, null, new Thickness(0, 9, 8, 9), 8);
                item.HorizontalAlignment = HorizontalAlignment.Stretch;
                item.Margin = new Thickness(0, 1, 0, 1);
                nav.Children.Add(item);
            }
            sideState.Text = VersionLabel + "\n" + (running != null ? (runningWhat == "game" ? "In game" : "Running: " + runningWhat) + " · " + ((int)(DateTime.Now - runningSince).TotalMinutes) + " min" : "Not running");
        }

        void Say(string text, bool warn)
        {
            status.Text = text;
            status.Foreground = warn ? Ui.Warn : Ui.Soft;
        }

        void Show(string name)
        {
            current = name;
            PaintNav();
            var p = pages.First(x => x.Item1 == name);
            try { page.Content = p.Item3(); }
            catch (Exception e) { page.Content = Ui.Page(name.ToUpperInvariant(), null, Ui.Text("This page could not be drawn: " + e.Message, 13, Ui.Bad)); }
        }

        void Refresh() { Show(current); }

        bool UpdateWaiting { get { return latest != null && latest.ZipUrl != null && Updates.Newer(latest.Tag, installed.Version) && installed.Version.Length > 0; } }

        static string F(double d) { return d.ToString("0.0", CultureInfo.InvariantCulture); }
        static string When(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "just now";
            if (d.TotalHours < 1) return ((int)d.TotalMinutes) + " min ago";
            if (t.Date == DateTime.Today) return "today " + t.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (t.Date == DateTime.Today.AddDays(-1)) return "yesterday " + t.ToString("HH:mm", CultureInfo.InvariantCulture);
            return t.ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
        }

        // ---------------------------------------------------------------- Home
        UIElement HomePage()
        {
            var s = new StackPanel { Margin = new Thickness(0, 0, 14, 24) };

            if (state.LastCrash.Length > 0)
                s.Children.Add(Ui.Banner("\uE7BA", Ui.Warn, "Your last session ended badly",
                    state.LastCrash + (state.LastCrashWhen.Length > 0 ? " (" + state.LastCrashWhen + ")" : "") + ". A safe start runs once with gentler settings and changes nothing of yours.",
                    Ui.Button("Safe start", () => Play(true), Ui.Kind.Primary),
                    Ui.Button("Make a report", () => Show("Help")),
                    Ui.Button("Dismiss", () => { state.LastCrash = ""; state.LastCrashWhen = ""; state.Save(); Refresh(); }, Ui.Kind.Ghost)));
            if (UpdateWaiting && latest.Tag != state.SkippedUpdate)
                s.Children.Add(Ui.Banner("\uE896", Ui.Orange, "Nanonium " + latest.Version + " is out",
                    (latest.Name.Length > 0 ? latest.Name + ". " : "") + "Your saves, settings and shader cache stay; the files it replaces are kept so you can go back.",
                    Ui.Button("See it", () => Show("Versions"), Ui.Kind.Primary),
                    Ui.Button("Not now", () => { state.SkippedUpdate = latest.Tag; state.Save(); Refresh(); }, Ui.Kind.Ghost)));

            // The hero: dusk, the name, PLAY.
            var hero = new StackPanel();
            hero.Children.Add(Ui.Label(VersionLabel + "  ·  " + (Gpu.Length > 0 ? Gpu : "Radeon"), new SolidColorBrush(Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF))));
            var name = Ui.Big("NANONIUM", 104);
            name.Margin = new Thickness(-4, 4, 0, -4);
            hero.Children.Add(name);
            hero.Children.Add(Ui.Text("Tuned on a real Radeon, measured run by run.", 16, new SolidColorBrush(Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF))));
            var playRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 28, 0, 0) };
            var play = Ui.PlayButton("PLAY", () => Play(false));
            play.Background = Ui.White;
            playRow.Children.Add(play);
            var chips = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 0, 0), MaxWidth = 560 };
            var cache = Cache.Describe(install, state);
            foreach (var c in new[]
            {
                state.ProfileLabel + " profile",
                state.SeriesS ? "Series S" : "Series X",
                state.FrameGen == "2x" ? "Frame gen 2x" : "Pacing " + (state.Pacing == "Cap" ? "even" : state.Pacing.ToLowerInvariant()),
                "Shaders " + (cache[0].StartsWith("Ready") ? "ready" : "need a warm-up"),
            })
            {
                var chip = new Border { Child = Ui.Text(c, 12, Ui.White, true), Background = new SolidColorBrush(Color.FromArgb(0x30, 0x0F, 0x05, 0x20)), CornerRadius = new CornerRadius(20), Padding = new Thickness(12, 4, 12, 5), Margin = new Thickness(0, 4, 8, 4) };
                chips.Children.Add(chip);
            }
            playRow.Children.Add(chips);
            hero.Children.Add(playRow);
            var heroGrid = new Grid();
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            heroGrid.Children.Add(hero);
            var mark = Logo();
            if (mark != null)
            {
                var img = new Image { Source = mark, Width = 190, Height = 190, Opacity = 0.92, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 0, 0) };
                img.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Color.FromRgb(0x10, 0x04, 0x1C), BlurRadius = 40, ShadowDepth = 0, Opacity = 0.6 };
                Grid.SetColumn(img, 1); heroGrid.Children.Add(img);
            }
            var heroCard = new Border { Background = Ui.Dusk(), CornerRadius = new CornerRadius(16), Padding = new Thickness(40, 30, 40, 34), Child = heroGrid };
            s.Children.Add(heroCard);
            s.Children.Add(Ui.Gap(16));

            // Numbers.
            var bench = Stats.BenchResults(install.Root).FirstOrDefault();
            var session = Sessions.Load(install).FirstOrDefault();
            Func<string, string, string, UIElement> statCard = (value, label, note) =>
            {
                var st = Ui.Stat(value, label);
                if (note != null) { var n = Ui.Text(note, 11.5, Ui.Faint); n.Margin = new Thickness(0, 6, 0, 0); st.Children.Add(n); }
                return Ui.Card_(st);
            };
            s.Children.Add(Ui.Columns(16,
                statCard(session != null ? F(session.AvgFps) : "–", "fps last session", session != null ? When(session.When) + ", " + F(session.Minutes) + " min in the world" : "Play once and the numbers show here"),
                statCard(session != null ? F(session.P99Ms) : "–", "ms p99 frame", session != null ? "Longest " + F(session.LongestMs) + " ms" : null),
                statCard(bench != null ? F(bench.AvgFps) : "–", "fps benchmark", bench != null ? bench.Label : "None yet: Performance page")));
            s.Children.Add(Ui.Gap(16));

            // Saves at a glance.
            var slots = SafeList(() => SaveLibrary.Slots(install));
            var copies = SafeList(() => SaveLibrary.Copies(install));
            var saves = new StackPanel();
            saves.Children.Add(Ui.Row(slots.Count > 0 ? slots[0].Title + ", saved " + When(slots[0].Modified) : "No saved games yet",
                copies.Count > 0 ? copies.Count + " copies kept, newest " + When(copies[0].Created) + ". A copy is made before every PLAY." : "A copy of your saves is made before every PLAY.",
                Ui.Button("Saves", () => Show("Saves"), Ui.Kind.Secondary, "\uE74E")));
            s.Children.Add(Ui.Section("Saves", saves));
            return Ui.Scroll(s);
        }

        static List<T> SafeList<T>(Func<List<T>> f) { try { return f(); } catch { return new List<T>(); } }

        // ---------------------------------------------------------------- Tuning
        UIElement TuningPage()
        {
            var left = new StackPanel();
            var names = Catalog.Profiles.Select(p => p.Name).ToList();
            var prof = new StackPanel();
            var seg = Ui.Segments(names, state.ProfileLabel, n => { state.ApplyProfile(n); state.Save(); Refresh(); });
            seg.HorizontalAlignment = HorizontalAlignment.Left;
            prof.Children.Add(seg);
            var about = Catalog.Profiles.FirstOrDefault(p => p.Name == state.ProfileLabel);
            var aboutText = Ui.Text(about != null ? about.About : "Your own mix of switches", 12.5, Ui.Faint);
            aboutText.Margin = new Thickness(0, 8, 0, 0);
            prof.Children.Add(aboutText);
            left.Children.Add(Ui.Section("Profile", prof));
            left.Children.Add(Ui.Gap(16));

            var sw = new StackPanel();
            bool first = true;
            foreach (var x in Catalog.Switches)
            {
                string id = x.Id;
                if (!first) sw.Children.Add(Ui.Line(4, 4));
                first = false;
                sw.Children.Add(Ui.Row(x.Title, x.Measured, Ui.Toggle(state.On.Contains(id), on =>
                {
                    if (on) state.On.Add(id); else state.On.Remove(id);
                    if (on && id == "LARP_COMPUTE_QUEUE") state.On.Add("Async");
                    if (!on && id == "Async") state.On.Remove("LARP_COMPUTE_QUEUE");
                    state.Save();
                    Refresh();
                })));
            }
            left.Children.Add(Ui.Section("Switches", sw, "Each was measured on an RX 7800 XT at the benchmark spot, 3 runs. The note says what it did."));

            var right = new StackPanel();
            var pace = new StackPanel();
            var ps = Ui.Segments(Catalog.Pacing, state.Pacing, v => { state.Pacing = v; state.Save(); Refresh(); });
            ps.HorizontalAlignment = HorizontalAlignment.Left;
            pace.Children.Add(ps);
            var paceText = Ui.Text(state.Pacing == "Off" ? "Frames shown as soon as they are ready (uneven gaps)."
                : state.Pacing == "Cap" ? "Even pacing at the game's frame-rate target. Pick a rate a little under what your card holds for the full effect."
                : "Frames held to an even " + state.Pacing + " fps. On an RX 7800 XT at 45: gaps vary a third as much, for 0.4 fps.", 12.5, Ui.Faint);
            paceText.Margin = new Thickness(0, 8, 0, 0);
            pace.Children.Add(paceText);
            right.Children.Add(Ui.Section("Frame pacing", pace));
            right.Children.Add(Ui.Gap(16));

            var smooth = new StackPanel();
            smooth.Children.Add(Ui.Row("Frame generation", "FSR makes one picture between each two: about 45 becomes about 90 on screen, inside FreeSync's range. The smoothest motion, for a little input lag. Pacing is left to FSR while it is on. F10 also switches it in game.",
                Ui.Segments(new[] { "Off", "2x" }, state.FrameGen, v => { state.FrameGen = v; state.Save(); Refresh(); })));
            smooth.Children.Add(Ui.Line(4, 4));
            var blur = settings.Find("motion_blur");
            bool blurOn = blur != null && blur.Value == "on";
            smooth.Children.Add(Ui.Row("Motion blur", "The game's own blur, made for 30 to 60 fps on console: pans look less steppy at 40 to 45 fps. Measured: no fps cost.",
                blur == null ? (UIElement)Ui.Pill("starts after first play", Ui.Faint) : Ui.Toggle(blurOn, on =>
                {
                    blur.Value = on ? "on" : "off";
                    if (SaveSettings()) Refresh();
                })));
            smooth.Children.Add(Ui.Line(4, 4));
            smooth.Children.Add(Ui.Row("Busy-scene governor", "Full detail while you hold 45 fps; only when a street gets heavy does it draw distant objects nearer in, then back; if a street is still too heavy it also trims grass and small clutter. Downtown: up to +8% fps with the same picture up close. Needs Nanonium 1.1 or newer.",
                Ui.Toggle(state.Governor, on => { state.Governor = on; state.Save(); })));
            smooth.Children.Add(Ui.Line(4, 4));
            smooth.Children.Add(Ui.Row("Record diagnostics", "Adds where you are every 5 s and the graphics card's time per pass to the session log, so a slow spot can be found and tested again.",
                Ui.Toggle(state.Diagnostics, on => { state.Diagnostics = on; state.Save(); })));
            right.Children.Add(Ui.Section("Smoothness", smooth, "Measure the result on the Performance page: Capture 60 s while you play."));
            right.Children.Add(Ui.Gap(16));

            var mode = new StackPanel();
            mode.Children.Add(Ui.Row("Console profile", "Series S uses less video memory and runs faster (48.0 vs 45.6 fps here), with a softer picture.",
                Ui.Segments(new[] { "Series X", "Series S" }, state.SeriesS ? "Series S" : "Series X", v => { state.SeriesS = v == "Series S"; state.Save(); })));
            mode.Children.Add(Ui.Line(4, 4));
            mode.Children.Add(Ui.Row("Skip the shader check at start", "Starts a little sooner. Leave off after an update.",
                Ui.Toggle(state.SkipPrewarm, on => { state.SkipPrewarm = on; state.Save(); })));
            right.Children.Add(Ui.Section("Start", mode));

            var g = Ui.Columns(16, left, right);
            g.ColumnDefinitions[0].Width = new GridLength(1.25, GridUnitType.Star);
            return Ui.Page("TUNING", "What PLAY starts with. Changes apply at the next start.", g);
        }

        // ---------------------------------------------------------------- Display / Graphics
        string filter = "";

        UIElement SettingsPage(string name, Func<SettingRow, bool> which, bool grouped)
        {
            var outer = new DockPanel { Margin = new Thickness(0, 0, 14, 0) };
            var head = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(Ui.Big(name.ToUpperInvariant(), 44));
            var search = new TextBox
            {
                Text = filter, Width = 240, Background = Ui.Card, Foreground = Ui.White, CaretBrush = Ui.White,
                BorderBrush = Ui.Rule, FontSize = 13, Padding = new Thickness(10, 6, 10, 6), VerticalAlignment = VerticalAlignment.Center,
            };
            var hint = Ui.Text("Search settings", 13, Ui.Faint);
            hint.IsHitTestVisible = false; hint.Margin = new Thickness(13, 0, 0, 0); hint.VerticalAlignment = VerticalAlignment.Center;
            hint.Visibility = filter.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            search.TextChanged += (s, e) => hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            Grid.SetColumn(search, 1); head.Children.Add(search);
            Grid.SetColumn(hint, 1); head.Children.Add(hint);
            var save = Ui.Button("Save changes", () => SaveSettings(), Ui.Kind.Primary, "\uE74E");
            save.Margin = new Thickness(12, 0, 0, 0); save.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(save, 2); head.Children.Add(save);
            DockPanel.SetDock(head, Dock.Top);
            outer.Children.Add(head);

            var note = Ui.Text(settings.Exists
                ? "Saved to data\\7952987A\\settings.ini. Most rows apply at once in the game, some at the next start (hover a row for its note). A backup of the file is kept the first time it is changed."
                : "No settings.ini yet: start the game once with PLAY.", 12.5, Ui.Faint);
            note.Margin = new Thickness(0, 0, 0, 16);
            DockPanel.SetDock(note, Dock.Top);
            outer.Children.Add(note);

            var columns = new WrapPanel { Orientation = Orientation.Horizontal };
            Action fill = () =>
            {
                columns.Children.Clear();
                var rows = settings.Rows.Where(which).Where(r => filter.Length == 0
                    || r.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                    || r.Key.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                var groups = grouped ? rows.GroupBy(r => Group(r.Key)).OrderBy(x => GroupOrder(x.Key)).ToList()
                    : rows.Select((r, n) => new { r, n }).GroupBy(x => Part(x.n), x => x.r).ToList();
                foreach (var grp in groups)
                {
                    var col = new StackPanel();
                    foreach (var r in grp) col.Children.Add(RowView(r));
                    var card = Ui.Section(grp.Key, col);
                    card.Width = 410;
                    card.Margin = new Thickness(0, 0, 16, 16);
                    columns.Children.Add(card);
                }
                if (rows.Count == 0) columns.Children.Add(Ui.Text("Nothing matches.", 13, Ui.Soft));
            };
            search.TextChanged += (s, e) => { filter = search.Text; fill(); };
            fill();
            outer.Children.Add(Ui.Scroll(columns));
            return outer;
        }

        static string Part(int n) { return n < 12 ? "Picture" : n < 24 ? "Picture, more" : "Picture, the rest"; }

        UIElement RowView(SettingRow r)
        {
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3), ToolTip = r.About + (r.About.Length > 0 ? "\n" : "") + "settings.ini: " + r.Key };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = Ui.Text(r.Name, 13, Ui.White);
            name.VerticalAlignment = VerticalAlignment.Center;
            name.Margin = new Thickness(0, 0, 10, 0);
            g.Children.Add(name);
            UIElement control;
            Action<string> pick = v => { r.Value = v; Say(settings.Rows.Count(x => x.Changed) + " unsaved change(s): Save changes, or PLAY saves them first.", false); };
            int chars = r.Values.Sum(v => Math.Min(v.Length, 9)) + r.Values.Length * 2;
            if (r.Values.Length >= 2 && r.Values.Length <= 6 && chars <= 30) control = Ui.Segments(r.Values, r.Value, pick);
            else if (r.Values.Length >= 2) control = Ui.Stepper(r.Values, r.Value, pick);
            else
            {
                var box = new TextBox { Text = r.Value, Width = 120, Background = Ui.Base, Foreground = Ui.White, CaretBrush = Ui.White, BorderBrush = Ui.Rule, FontSize = 12.5, Padding = new Thickness(6, 3, 6, 3) };
                box.TextChanged += (s, e) => pick(box.Text.Trim());
                control = box;
            }
            Grid.SetColumn(control, 1);
            g.Children.Add(control);
            return g;
        }

        static string Group(string key)
        {
            string k = key.ToLowerInvariant();
            if (k.StartsWith("rt_") || k.Contains("bvh") || k.Contains("ray") || k.Contains("reflection")) return "Ray tracing";
            if (k.Contains("shadow")) return "Shadows";
            if (k.Contains("gi") || k.Contains("light") || k.Contains("volumetric") || k.Contains("fog") || k.Contains("sky") || k.Contains("ao")) return "Lighting";
            if (k.Contains("texture") || k.Contains("tree") || k.Contains("lod") || k.Contains("distance") || k.Contains("imposter") || k.Contains("grass") || k.Contains("water") || k.Contains("particle") || k.Contains("stream")) return "World detail";
            if (k.Contains("hair") || k.Contains("skin") || k.Contains("subsurface") || k.Contains("fur") || k.Contains("ped")) return "Characters";
            if (k.Contains("blur") || k.Contains("grain") || k.Contains("vignette") || k.Contains("flare") || k.Contains("haze") || k.Contains("dof") || k.Contains("bloom") || k.Contains("exposure")) return "Post effects";
            if (k.Contains("fov") || k.Contains("camera") || k.Contains("first_person")) return "Camera";
            return "Other";
        }

        static int GroupOrder(string g)
        {
            var order = new[] { "Lighting", "Ray tracing", "Shadows", "World detail", "Post effects", "Characters", "Camera", "Other" };
            int i = Array.IndexOf(order, g);
            return i < 0 ? 99 : i;
        }

        bool SaveSettings()
        {
            if (running != null && runningWhat == "game") { Say("The game is running: close it before saving settings.", true); return false; }
            try
            {
                int n = settings.Save();
                Say(n == 0 ? "No changes to save." : n + " setting(s) saved to settings.ini.", false);
                return true;
            }
            catch (Exception e) { Say("Could not save settings.ini: " + e.Message, true); return false; }
        }

        // ---------------------------------------------------------------- Saves
        string copyName = "";

        bool GameRunning(string doing)
        {
            if (running != null && runningWhat == "game") { Say("Close the game before " + doing + ".", true); return true; }
            return false;
        }

        UIElement SavesPage()
        {
            var s = new StackPanel();
            var slots = SafeList(() => SaveLibrary.Slots(install));
            var now = new StackPanel();
            if (slots.Count == 0) now.Children.Add(Ui.Text("No saved games yet. They show here after the game saves for the first time.", 13, Ui.Faint));
            foreach (var x in slots)
            {
                var r = Ui.Row(x.Title, x.Name + " · " + When(x.Modified) + " · " + Math.Max(1, x.Bytes / 1024) + " KB", null);
                now.Children.Add(r);
            }
            now.Children.Add(Ui.Gap(10));
            var nameBox = new TextBox { Text = copyName, Width = 230, Background = Ui.Base, Foreground = Ui.White, CaretBrush = Ui.White, BorderBrush = Ui.Rule, FontSize = 13, Padding = new Thickness(8, 5, 8, 5), VerticalAlignment = VerticalAlignment.Center };
            nameBox.TextChanged += (o, e) => copyName = nameBox.Text;
            var nameHint = Ui.Text("Name this copy (optional)", 12.5, Ui.Faint);
            nameHint.IsHitTestVisible = false; nameHint.Margin = new Thickness(11, 0, 0, 0); nameHint.VerticalAlignment = VerticalAlignment.Center;
            nameHint.Visibility = copyName.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            nameBox.TextChanged += (o, e) => nameHint.Visibility = nameBox.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            var nameGrid = new Grid();
            nameGrid.Children.Add(nameBox); nameGrid.Children.Add(nameHint);
            now.Children.Add(Ui.Buttons(nameGrid,
                Ui.Button("Keep a copy now", () =>
                {
                    if (GameRunning("copying saves")) return;
                    try
                    {
                        var c = SaveLibrary.Keep(install, copyName.Trim().Length > 0 ? copyName.Trim() : "My copy", false);
                        copyName = "";
                        Say(c == null ? "No saved games to copy yet." : "Kept a copy: " + c.Name + ".", c == null);
                        Refresh();
                    }
                    catch (Exception e) { Say("Could not copy the saves: " + e.Message, true); }
                }, Ui.Kind.Primary, "\uE8C8"),
                Ui.Button("Open folder", () => { Directory.CreateDirectory(install.SavesDir); Runner.Open(install.SavesDir); }, Ui.Kind.Secondary, "\uE8B7")));
            s.Children.Add(Ui.Section("In the game now", now));
            s.Children.Add(Ui.Gap(16));

            var copies = SafeList(() => SaveLibrary.Copies(install));
            var list = new StackPanel();
            list.Children.Add(Ui.Buttons(
                Ui.Button("Import a zip…", () =>
                {
                    var d = new Microsoft.Win32.OpenFileDialog { Filter = "Zip files (*.zip)|*.zip", Title = "A zip with saved games of this game" };
                    if (d.ShowDialog(this) != true) return;
                    try { var c = SaveLibrary.Import(install, d.FileName); Say("Imported as a copy: " + c.Name + ". Press Use this to play it.", false); Refresh(); }
                    catch (Exception e) { Say("Could not import: " + e.Message, true); }
                }, Ui.Kind.Secondary, "\uE8B5"),
                Ui.Button("Open copies folder", () => { Directory.CreateDirectory(install.Library); Runner.Open(install.Library); }, Ui.Kind.Ghost, "\uE8B7")));
            list.Children.Add(Ui.Gap(8));
            if (copies.Count == 0) list.Children.Add(Ui.Text("No copies yet. One is made before every PLAY, and you can keep your own above.", 13, Ui.Faint));
            bool firstRow = true;
            foreach (var c in copies)
            {
                var copy = c;
                if (!firstRow) list.Children.Add(Ui.Line(2, 2));
                firstRow = false;
                var title = new StackPanel { Orientation = Orientation.Horizontal };
                title.Children.Add(Ui.Text(copy.Name, 13.5, Ui.White, true));
                var pill = Ui.Pill(copy.Automatic ? "automatic" : "yours", copy.Automatic ? Ui.Faint : Ui.Pink);
                pill.Margin = new Thickness(10, 0, 0, 0);
                title.Children.Add(pill);
                var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                left.Children.Add(title);
                left.Children.Add(Ui.Text(When(copy.Created) + " · " + copy.Slots + " saved game" + (copy.Slots == 1 ? "" : "s") + ", newest from " + When(copy.Newest), 12, Ui.Faint));
                var g = new Grid { Margin = new Thickness(0, 6, 0, 6) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(left);
                var acts = Ui.Buttons(
                    Ui.Button("Use this", () =>
                    {
                        if (GameRunning("changing saves")) return;
                        if (MessageBox.Show(this, "Play from \"" + copy.Name + "\" (" + When(copy.Created) + ")?\n\nWhat is in the game now is copied first, so you can come back to it.", "Nanonium", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                        try { SaveLibrary.Restore(install, copy); Say("Saves are now \"" + copy.Name + "\". What was there before is kept as an automatic copy.", false); Refresh(); }
                        catch (Exception e) { Say("Could not put the copy back: " + e.Message, true); }
                    }, Ui.Kind.Secondary, "\uE7A7"),
                    Ui.Button("Export", () =>
                    {
                        var d = new Microsoft.Win32.SaveFileDialog { Filter = "Zip files (*.zip)|*.zip", FileName = "Nanonium saves " + copy.Created.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture) + ".zip" };
                        if (d.ShowDialog(this) != true) return;
                        try { SaveLibrary.Export(copy, d.FileName); Say("Exported to " + d.FileName, false); }
                        catch (Exception e) { Say("Could not export: " + e.Message, true); }
                    }, Ui.Kind.Ghost, "\uE72D"),
                    Ui.Button("Delete", () =>
                    {
                        if (MessageBox.Show(this, "Delete the copy \"" + copy.Name + "\" (" + When(copy.Created) + ")? This cannot be undone.", "Nanonium", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
                        try { SaveLibrary.Delete(copy); Say("Deleted the copy.", false); Refresh(); }
                        catch (Exception e) { Say("Could not delete: " + e.Message, true); }
                    }, Ui.Kind.Danger, "\uE74D"));
                Grid.SetColumn(acts, 1); acts.VerticalAlignment = VerticalAlignment.Center;
                g.Children.Add(acts);
                list.Children.Add(g);
            }
            s.Children.Add(Ui.Section("Copies", list, "Automatic copies keep the newest 10; yours are kept until you delete them. Using a copy always copies what is in the game first."));
            return Ui.Page("SAVES", "Your saved games, and copies to go back to. Nothing here changes while the game runs.", s);
        }

        // ---------------------------------------------------------------- Versions
        List<FileState> fileCheck;
        string versionsNote;

        UIElement VersionsPage()
        {
            var s = new StackPanel();
            installed = Updates.Find(install);

            // Installed
            var inst = new StackPanel();
            var title = new StackPanel { Orientation = Orientation.Horizontal };
            title.Children.Add(Ui.Big(installed.Version.Length > 0 ? "Nanonium " + installed.Version : "Your own build", 34));
            Border pill;
            if (installed.Files == null) pill = Ui.Pill("not a release", Ui.Faint);
            else if (fileCheck == null) pill = Ui.Pill("files not checked yet", Ui.Faint);
            else if (fileCheck.Any(f => f.Problem != "changed by you")) pill = Ui.Pill(fileCheck.Count(f => f.Problem != "changed by you") + " file(s) damaged or missing", Ui.Bad);
            else pill = Ui.Pill("all files as released", Ui.Good);
            pill.Margin = new Thickness(14, 6, 0, 0);
            title.Children.Add(pill);
            inst.Children.Add(title);
            inst.Children.Add(Ui.Text(installed.Files == null
                ? "The files in bin are not a published release (" + install.BuildName + "), so there is nothing to check them against. That is normal for a build of your own."
                : "Every file of the release is listed with its SHA-256. Checking reads each one and compares.", 12.5, Ui.Faint));
            inst.Children.Add(Ui.Gap(12));
            if (installed.Files != null)
            {
                var acts = new List<UIElement> { Ui.Button("Check files", () => RunFileCheck(), Ui.Kind.Secondary, "\uE9D5") };
                if (fileCheck != null && fileCheck.Any(f => !f.Editable || f.Problem == "missing"))
                    acts.Add(Ui.Button("Repair", () => RunRepair(), Ui.Kind.Primary, "\uE90F"));
                inst.Children.Add(Ui.Buttons(acts.ToArray()));
                if (fileCheck != null)
                {
                    inst.Children.Add(Ui.Gap(8));
                    if (fileCheck.Count == 0) inst.Children.Add(Ui.Text("Every file matches the release.", 13, Ui.Good));
                    foreach (var f in fileCheck.Take(30))
                        inst.Children.Add(Ui.Pair(f.Problem, Ui.Text(f.Path + (f.Problem == "changed by you" ? " (kept; Repair leaves your edits alone)" : ""), 12.5, f.Problem == "changed by you" ? Ui.Soft : Ui.Bad), 130));
                    if (fileCheck.Count > 30) inst.Children.Add(Ui.Text("and " + (fileCheck.Count - 30) + " more.", 12.5, Ui.Faint));
                }
            }
            s.Children.Add(Ui.Section("Installed", inst));
            s.Children.Add(Ui.Gap(16));

            // Updates
            var up = new StackPanel();
            if (latest == null) up.Children.Add(Ui.Text("Not checked yet.", 13, Ui.Faint));
            else
            {
                bool newer = Updates.Newer(latest.Tag, installed.Version);
                bool release = installed.Version.Length > 0;
                up.Children.Add(Ui.Row((latest.Name.Length > 0 ? latest.Name : latest.Tag) + (release && !newer ? "  (you have it)" : ""),
                    "Published " + latest.Published.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture) + (latest.ZipBytes > 0 ? " · " + (latest.ZipBytes / (1024 * 1024)) + " MB" : ""),
                    !release ? (UIElement)Ui.Pill("newest release", Ui.Faint) : newer ? Ui.Pill("new", Ui.Orange) : Ui.Pill("up to date", Ui.Good)));
                if (latest.Notes.Length > 0)
                {
                    string plain = Plain(latest.Notes);
                    var notes = Ui.Text(plain.Length > 900 ? plain.Substring(0, 900) + "…" : plain, 12.5, Ui.Soft);
                    notes.Margin = new Thickness(0, 6, 0, 6);
                    up.Children.Add(new Border { Child = notes, Background = Ui.Base, CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 6, 0, 6) });
                }
            }
            up.Children.Add(Ui.Gap(6));
            var upActs = new List<UIElement> { Ui.Button("Check for updates", () => CheckForUpdate(true), Ui.Kind.Secondary, "\uE72C") };
            // Only over a release: a build of your own is never overwritten from here.
            if (latest != null && latest.ZipUrl != null && installed.Version.Length > 0 && Updates.Newer(latest.Tag, installed.Version))
                upActs.Add(Ui.Button("Download and install " + latest.Version, () => RunUpdate(), Ui.Kind.Primary, "\uE896"));
            if (latest != null && latest.Page.Length > 0) upActs.Add(Ui.Button("Release page", () => Runner.Open(latest.Page), Ui.Kind.Ghost, "\uE774"));
            up.Children.Add(Ui.Buttons(upActs.ToArray()));
            if (versionsNote != null) { var n = Ui.Text(versionsNote, 12.5, Ui.Soft); n.Margin = new Thickness(0, 10, 0, 0); up.Children.Add(n); }
            s.Children.Add(Ui.Section("Updates", up, "Checks GitHub only when you open the launcher or press the button. An update is checked against its SHA-256 before anything is written, keeps your saves, settings, shader cache and any script you changed (the new one goes beside it as .new), and keeps the files it replaces for Go back."));
            s.Children.Add(Ui.Gap(16));

            // Go back
            string prev = Updates.PreviousVersion(install);
            var back = new StackPanel();
            if (prev == null) back.Children.Add(Ui.Text("Nothing kept yet. After an update, the version before it can be put back here.", 13, Ui.Faint));
            else back.Children.Add(Ui.Row("Go back to " + (prev.StartsWith("your") ? prev : "Nanonium " + prev), "Puts back the files the last update replaced. You can go forward again the same way.",
                Ui.Button("Go back", () =>
                {
                    if (running != null) { Say("Close the game first.", true); return; }
                    if (MessageBox.Show(this, "Go back to " + prev + "? Saves, settings and the shader cache stay as they are.", "Nanonium", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
                    try { string to = Updates.GoBack(install); installed = Updates.Find(install); fileCheck = null; Say("Now on " + to + ".", false); RestartIfReplaced(); Refresh(); }
                    catch (Exception e) { Say("Could not go back: " + e.Message, true); }
                }, Ui.Kind.Secondary, "\uE7A7")));
            s.Children.Add(Ui.Section("Previous version", back));
            s.Children.Add(Ui.Gap(16));

            // Builds in bin
            var builds = new StackPanel();
            builds.Children.Add(Ui.Text("The game programs in bin. PLAY starts larp-nanonium.exe; Use copies another over it (the one in use is kept first).", 12.5, Ui.Faint));
            builds.Children.Add(Ui.Gap(6));
            foreach (var b in SafeList(() => Builds.List(install)))
            {
                var build = b;
                builds.Children.Add(Ui.Row(build.Name, build.When.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture), build.Active ? (UIElement)Ui.Pill("in use", Ui.Good) : Ui.Button("Use", () =>
                {
                    if (running != null) { Say("Close the game first.", true); return; }
                    try { string kept = Builds.Use(install, build.Path); Say("Now playing " + Path.GetFileName(build.Path) + (kept != null ? "; the one before is kept as " + Path.GetFileName(kept) : ""), false); installed = Updates.Find(install); Refresh(); }
                    catch (Exception e) { Say("Could not switch builds: " + e.Message, true); }
                })));
            }
            s.Children.Add(Ui.Section("Builds", builds));
            return Ui.Page("VERSIONS", null, s);
        }

        // Release notes without the Markdown: no tables, emphasis, code marks or heading hashes.
        static string Plain(string md)
        {
            var lines = new List<string>();
            foreach (var raw in md.Replace("\r", "").Split('\n'))
            {
                string l = raw.Trim();
                if (l.StartsWith("|") || l.StartsWith("<")) continue;
                l = l.TrimStart('#', ' ').Replace("**", "").Replace("`", "").Replace("__", "");
                l = System.Text.RegularExpressions.Regex.Replace(l, @"\[([^\]]+)\]\([^)]+\)", "$1");
                if (l.Length == 0 && (lines.Count == 0 || lines[lines.Count - 1].Length == 0)) continue;
                lines.Add(l);
            }
            return string.Join("\n", lines).Trim();
        }

        async void RunFileCheck()
        {
            if (installed.Files == null) return;
            Say("Checking files…", false);
            var inst = installed;
            try
            {
                fileCheck = await System.Threading.Tasks.Task.Run(() => Updates.CheckFiles(install, inst, (n, t) => { if (n % 25 == 0) Dispatcher.BeginInvoke(new Action(() => Say("Checking files: " + n + " of " + t, false))); }));
                int bad = fileCheck.Count(f => f.Problem != "changed by you");
                Say(bad == 0 ? "All files as released" + (fileCheck.Count > 0 ? " (" + fileCheck.Count + " changed by you, left alone)." : ".") : bad + " file(s) damaged or missing. Repair puts the release's own back.", bad > 0);
            }
            catch (Exception e) { Say("Could not check the files: " + e.Message, true); }
            if (current == "Versions") Refresh();
        }

        async void RunRepair()
        {
            if (running != null) { Say("Close the game first.", true); return; }
            if (fileCheck == null || installed.Tag.Length == 0) return;
            try
            {
                Say("Getting the " + installed.Version + " release to repair from…", false);
                var r = await Updates.ByTag(installed.Tag);
                string zip = await Updates.Download(install, r, (got, total) => Dispatcher.BeginInvoke(new Action(() => Say("Downloading " + r.ZipName + ": " + (got / (1024 * 1024)) + " of " + (total / (1024 * 1024)) + " MB", false))));
                var bad = fileCheck;
                int n = await System.Threading.Tasks.Task.Run(() => Updates.Repair(install, zip, bad));
                Say("Repaired " + n + " file(s) from the " + installed.Version + " release.", false);
                RunFileCheck();
            }
            catch (Exception e) { Say("Could not repair: " + e.Message + " You can also download the release zip yourself and unzip it over the folder.", true); }
        }

        async void CheckForUpdate(bool loud)
        {
            if (loud) Say("Checking GitHub for a new release…", false);
            try
            {
                latest = await Updates.Latest();
                bool newer = Updates.Newer(latest.Tag, installed.Version);
                if (loud) Say(newer ? latest.Name + " is out." : "You have the newest release (" + latest.Tag + ").", false);
                versionsNote = null;
            }
            catch (Exception e) { if (loud) Say("Could not reach GitHub: " + e.Message, true); }
            if (loud || UpdateWaiting) Refresh();
        }

        async void RunUpdate()
        {
            if (running != null) { Say("Close the game first.", true); return; }
            if (latest == null) return;
            var r = latest;
            if (MessageBox.Show(this, "Install " + (r.Name.Length > 0 ? r.Name : r.Tag) + "?\n\nIt downloads " + (r.ZipBytes / (1024 * 1024)) + " MB from GitHub and checks its SHA-256 before writing anything. Saves, settings and the shader cache stay; scripts you changed are kept (the new ones go beside them as .new); the files it replaces are kept so you can go back.", "Nanonium", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
            try
            {
                string zip = await Updates.Download(install, r, (got, total) => Dispatcher.BeginInvoke(new Action(() => Say("Downloading " + r.ZipName + ": " + (got / (1024 * 1024)) + " of " + (total / (1024 * 1024)) + " MB", false))));
                Say("Checked. Installing…", false);
                var res = await System.Threading.Tasks.Task.Run(() => Updates.InstallRelease(install, zip, r, t => Dispatcher.BeginInvoke(new Action(() => Say(t, false)))));
                installed = Updates.Find(install);
                fileCheck = null;
                versionsNote = "Installed " + res.To + " (" + res.Written + " files written; the " + res.From + " files it replaced are kept for Go back)."
                    + (res.KeptYours.Count > 0 ? " Kept your own " + string.Join(", ", res.KeptYours) + ": the release's versions are beside them as .new." : "");
                Say("Nanonium " + res.To + " installed.", false);
                if (res.LauncherReplaced) RestartIfReplaced();
                Refresh();
            }
            catch (Exception e) { Say("Update stopped: " + e.Message, true); }
        }

        // After a new launcher went in: offer to open it.
        void RestartIfReplaced()
        {
            string self = Process.GetCurrentProcess().MainModule.FileName;
            if (!File.Exists(self + ".old")) return;
            if (MessageBox.Show(this, "The launcher itself was updated. Open the new one now?", "Nanonium", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            try { Process.Start(new ProcessStartInfo(self) { UseShellExecute = true, WorkingDirectory = install.Root }); Application.Current.Shutdown(); }
            catch (Exception e) { Say("Could not open the new launcher: " + e.Message, true); }
        }

        // ---------------------------------------------------------------- Performance
        int benchRuns = 3;

        Process capture;
        string captureCsv;

        void StartCapture()
        {
            if (capture != null && !capture.HasExited) { Say("A capture is already recording.", true); return; }
            string pm = Capture.FindPresentMon(install);
            if (pm == null) { Say("PresentMon not found: put PresentMon-x64.exe in %USERPROFILE%\\Tools\\PresentMon or the install's tools folder.", true); return; }
            string game = Capture.RunningGame();
            if (game == null) { Say("Start the game first: the capture records the running game.", true); return; }
            try
            {
                capture = Capture.Start(install, pm, game, out captureCsv);
                capture.EnableRaisingEvents = true;
                capture.Exited += (o, e) => Dispatcher.BeginInvoke(new Action(() =>
                {
                    var r = File.Exists(captureCsv) ? Capture.Summarise(captureCsv) : null;
                    if (r == null) Say("The capture ended without frames. Was the game in front and running?", true);
                    else Say("Capture done: " + r.Verdict.ToLowerInvariant() + ", " + F(r.ShownFps) + " fps shown, 1% low " + F(r.Low1) + ".", false);
                    Refresh();
                }));
                Say("Recording 60 s of what reaches the screen. Keep playing; the result shows on the Performance page.", false);
            }
            catch (Exception e) { Say("Could not start PresentMon: " + e.Message, true); }
        }

        UIElement PerformancePage()
        {
            var s = new StackPanel();
            var cap = new StackPanel();
            cap.Children.Add(Ui.Text("Records 60 seconds of the running game with PresentMon: when each frame actually reached the screen. That, not the fps number, is what smoothness is. Start it from here while you play (alt-tab out, press, go back in).", 12.5, Ui.Soft));
            cap.Children.Add(Ui.Gap(10));
            bool recording = capture != null && !capture.HasExited;
            cap.Children.Add(recording ? (UIElement)Ui.Pill("recording…", Ui.Good) : Ui.Button("Capture 60 s", StartCapture, Ui.Kind.Primary, "\uE7C8"));
            var caps = Capture.Recent(install, 8);
            if (caps.Count > 0)
            {
                cap.Children.Add(Ui.Gap(10));
                foreach (var c in caps)
                {
                    var g = new Grid { Margin = new Thickness(0, 5, 0, 5), ToolTip = c.Mode + " · " + c.Frames + " frames · " + System.IO.Path.GetFileName(c.File) };
                    foreach (var w in new[] { 130.0, 110, 0, 90, 90, 110 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
                    var cells = new UIElement[]
                    {
                        Ui.Text(When(c.When), 12.5, Ui.Faint),
                        Ui.Text(c.Verdict, 13, c.Verdict == "Smooth" ? Ui.Good : c.Verdict == "Uneven" ? Ui.Bad : Ui.White, true),
                        Ui.Text(F(c.ShownFps) + " fps shown", 13.5, Ui.White, true),
                        Ui.Text("1% " + F(c.Low1), 12.5, Ui.Soft),
                        Ui.Text("0.1% " + F(c.Low01), 12.5, Ui.Soft),
                        Ui.Text("jumps " + c.JumpMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms", 12.5, Ui.Soft),
                    };
                    for (int k = 0; k < cells.Length; k++) { Grid.SetColumn(cells[k], k); g.Children.Add(cells[k]); }
                    cap.Children.Add(g);
                }
            }
            s.Children.Add(Ui.Section("What reaches your screen", cap, "Smooth: frames within about a millisecond of each other. Around 90 fps shown means frame generation is on."));
            s.Children.Add(Ui.Gap(16));
            var b = new StackPanel();
            b.Children.Add(Ui.Text("Starts the game with the current profile, loads your save at a fixed spot with the clock and weather frozen, walks forward and turns the camera on a script, records 35 seconds, closes the game, and repeats. Hands off the keyboard and pad while it runs; each run takes about a minute and a half once the cache is warm.", 12.5, Ui.Soft));
            b.Children.Add(Ui.Gap(12));
            b.Children.Add(Ui.Row("Runs", "3 or more for a number you can trust; runs of one profile usually land within 0.5 fps of each other.",
                Ui.Segments(new[] { "1", "3", "5" }, benchRuns.ToString(CultureInfo.InvariantCulture), v => benchRuns = int.Parse(v), 36)));
            b.Children.Add(Ui.Row("Profile", state.ProfileLabel + (state.SeriesS ? ", Series S" : ", Series X") + ": " + string.Join(", ", state.On.OrderBy(x => x)), null));
            b.Children.Add(Ui.Gap(8));
            b.Children.Add(Ui.Button("Start benchmark", StartBench, Ui.Kind.Primary, "\uE768"));
            s.Children.Add(Ui.Section("Benchmark", b));
            s.Children.Add(Ui.Gap(16));

            var res = new StackPanel();
            var benches = Stats.BenchResults(install.Root);
            if (benches.Count == 0) res.Children.Add(Ui.Text("None yet.", 13, Ui.Faint));
            foreach (var x in benches.Take(12)) res.Children.Add(StatRow(x.When, x.Label, x.AvgFps, x.P95Ms, x.P99Ms, x.Switches));
            s.Children.Add(Ui.Section("Benchmark results", res));
            s.Children.Add(Ui.Gap(16));

            var ses = new StackPanel();
            var list = Sessions.Load(install);
            if (list.Count == 0) ses.Children.Add(Ui.Text("None yet. Sessions are recorded when you start the game with PLAY. Menus and load screens are left out.", 13, Ui.Faint));
            foreach (var r in list.Take(30)) ses.Children.Add(StatRow(r.When, r.Label + " · " + F(r.Minutes) + " min", r.AvgFps, r.P95Ms, r.P99Ms, r.Build));
            s.Children.Add(Ui.Section("Play sessions", ses, "A benchmark is the only fair comparison between builds or switches: same spot, same walk, same weather."));
            return Ui.Page("PERFORMANCE", null, s);
        }

        UIElement StatRow(DateTime when, string label, double avg, double p95, double p99, string detail)
        {
            var g = new Grid { Margin = new Thickness(0, 5, 0, 5), ToolTip = string.IsNullOrEmpty(detail) ? null : detail };
            foreach (var w in new[] { 130.0, 0, 100, 100, 100 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            var cells = new UIElement[]
            {
                Ui.Text(When(when), 12.5, Ui.Faint),
                Ui.Text(label, 13, Ui.White, true),
                Ui.Text(F(avg) + " fps", 13.5, Ui.White, true),
                Ui.Text("p95 " + F(p95), 12.5, Ui.Soft),
                Ui.Text("p99 " + F(p99), 12.5, Ui.Soft),
            };
            for (int i = 0; i < cells.Length; i++) { Grid.SetColumn(cells[i], i); g.Children.Add(cells[i]); }
            return g;
        }

        void StartBench()
        {
            if (Busy()) return;
            if (!SaveSettings()) return;
            string label = state.ProfileLabel.ToLowerInvariant().Replace(' ', '-') + (state.SeriesS ? "-series-s" : "") + "-" + DateTime.Now.ToString("MMdd-HHmm", CultureInfo.InvariantCulture);
            try
            {
                Track(Runner.Bench(install, state, label, benchRuns), "benchmark");
                Say("Benchmark running (" + benchRuns + " runs, label " + label + "). Results show on this page when it ends.", false);
            }
            catch (Exception e) { Say("Could not start the benchmark: " + e.Message, true); }
        }

        // ---------------------------------------------------------------- My PC
        UIElement PcPage()
        {
            if (pc == null) pc = PcInfo.Read(install);
            var s = new StackPanel();
            var checks = new StackPanel();
            bool first = true;
            foreach (var c in pc.Checks())
            {
                if (!first) checks.Children.Add(Ui.Line(4, 4));
                first = false;
                var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var ic = Ui.Glyph(c.Level == 0 ? "\uE930" : c.Level == 1 ? "\uE7BA" : "\uE783", 16, c.Level == 0 ? Ui.Good : c.Level == 1 ? Ui.Warn : Ui.Bad);
                ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(0, 2, 0, 0);
                g.Children.Add(ic);
                var t = new StackPanel();
                t.Children.Add(Ui.Text(c.Title, 13.5, Ui.White, true));
                t.Children.Add(Ui.Text(c.Detail, 12.5, Ui.Soft));
                Grid.SetColumn(t, 1); g.Children.Add(t);
                checks.Children.Add(g);
            }
            s.Children.Add(Ui.Section("What this means for Nanonium", checks));
            s.Children.Add(Ui.Gap(16));

            var sug = new StackPanel();
            bool wantS = pc.SuggestSeriesS;
            sug.Children.Add(Ui.Row(wantS ? "Series S mode" : "Series X mode", wantS
                ? "Less video memory, softer picture, a few more fps. The safer start on this card."
                : "The full picture. This card has the memory for it.",
                state.SeriesS == wantS ? (UIElement)Ui.Pill("already set", Ui.Good)
                    : Ui.Button("Apply", () => { state.SeriesS = wantS; state.Save(); Say("Set to " + (wantS ? "Series S" : "Series X") + " mode.", false); Refresh(); }, Ui.Kind.Primary)));
            sug.Children.Add(Ui.Line(4, 4));
            sug.Children.Add(Ui.Row("Frame pacing at the game's target", "Even frame gaps. On by default; change it on Tuning.",
                state.Pacing == "Cap" ? (UIElement)Ui.Pill("already set", Ui.Good)
                    : Ui.Button("Apply", () => { state.Pacing = "Cap"; state.Save(); Say("Pacing set to the game's target.", false); Refresh(); }, Ui.Kind.Primary)));
            s.Children.Add(Ui.Section("Suggested", sug, "Nothing changes until you press Apply."));
            s.Children.Add(Ui.Gap(16));

            var hw = new StackPanel();
            hw.Children.Add(Ui.Pair("Graphics", Ui.Text(pc.Gpu + (pc.VramMB > 0 ? ", " + PcInfo.GB(pc.VramMB) : ""), 13, Ui.White)));
            hw.Children.Add(Ui.Pair("Driver", Ui.Text(pc.Driver + (pc.Adrenalin.Length > 0 ? " (Adrenalin " + pc.Adrenalin + ")" : ""), 13, Ui.White)));
            hw.Children.Add(Ui.Pair("Processor", Ui.Text(pc.Cpu + ", " + pc.Threads + " threads", 13, Ui.White)));
            hw.Children.Add(Ui.Pair("Memory", Ui.Text(PcInfo.GB(pc.RamMB), 13, Ui.White)));
            hw.Children.Add(Ui.Pair("Windows", Ui.Text(pc.WinName.Trim() + " (build " + pc.WinBuild + ")", 13, Ui.White)));
            hw.Children.Add(Ui.Pair("Screen", Ui.Text(pc.Screen, 13, Ui.White)));
            hw.Children.Add(Ui.Gap(8));
            hw.Children.Add(Ui.Buttons(
                Ui.Button("Copy for an issue", () => { try { Clipboard.SetText(pc.Summary()); Say("Copied this PC's summary.", false); } catch { } }, Ui.Kind.Secondary, "\uE8C8"),
                Ui.Button("Read again", () => { pc = null; Refresh(); }, Ui.Kind.Ghost, "\uE72C")));
            s.Children.Add(Ui.Section("This PC", hw));
            return Ui.Page("MY PC", "Read from Windows itself. Nothing is sent anywhere.", s);
        }

        // ---------------------------------------------------------------- Help
        string reportZip, reportSummary;

        UIElement HelpPage()
        {
            var s = new StackPanel();
            var rep = new StackPanel();
            rep.Children.Add(Ui.Text("One zip with the last session's logs, your settings, the launcher's switches and this PC's summary. Your Windows user name and PC name are taken out. Attach it to a new issue; the button fills in the summary for you.", 12.5, Ui.Soft));
            rep.Children.Add(Ui.Gap(12));
            var acts = new List<UIElement>
            {
                Ui.Button("Make a report", () =>
                {
                    try
                    {
                        if (pc == null) pc = PcInfo.Read(install);
                        string files = fileCheck == null ? null : (fileCheck.Count == 0 ? "all as released" : string.Join("\n", fileCheck.Select(f => f.Problem + ": " + f.Path)));
                        reportZip = Safety.MakeReport(install, state, pc, VersionLabel, files, out reportSummary);
                        Say("Report written: " + Path.GetFileName(reportZip), false);
                        Refresh();
                    }
                    catch (Exception e) { Say("Could not write the report: " + e.Message, true); }
                }, Ui.Kind.Primary, "\uEBE8"),
            };
            if (reportZip != null)
            {
                acts.Add(Ui.Button("Show the file", () => { try { Process.Start("explorer.exe", "/select,\"" + reportZip + "\""); } catch { } }, Ui.Kind.Secondary, "\uE8B7"));
                acts.Add(Ui.Button("Open a new issue", () => Runner.Open(Safety.IssueUrl(reportSummary)), Ui.Kind.Secondary, "\uE774"));
            }
            rep.Children.Add(Ui.Buttons(acts.ToArray()));
            if (reportSummary != null)
            {
                var pre = new TextBlock { Text = reportSummary, FontFamily = new FontFamily("Consolas"), FontSize = 12, Foreground = Ui.Soft, TextWrapping = TextWrapping.Wrap };
                rep.Children.Add(new Border { Child = pre, Background = Ui.Base, CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 12, 0, 0) });
            }
            s.Children.Add(Ui.Section("Problem report", rep));
            s.Children.Add(Ui.Gap(16));

            var safe = new StackPanel();
            safe.Children.Add(Ui.Row("Safe start", "One start with gentler settings: Series S, no real compute queue, no frame generation, FSR at performance, textures one level down, no pacing. Nothing of yours is changed and the next PLAY is normal.",
                Ui.Button("Safe start", () => Play(true), Ui.Kind.Secondary, "\uE83D")));
            s.Children.Add(Ui.Section("If the game will not run", safe));
            s.Children.Add(Ui.Gap(16));

            var folders = new WrapPanel();
            foreach (var f in new[] { Tuple.Create("Nanonium folder", install.Root), Tuple.Create("Logs", install.Logs), Tuple.Create("Saves and settings", install.Data), Tuple.Create("Save copies", install.Library), Tuple.Create("Benchmark results", Path.Combine(install.Logs, "bench")) })
            {
                var path = f.Item2;
                var b = Ui.Button(f.Item1, () => { Directory.CreateDirectory(path); Runner.Open(path); }, Ui.Kind.Secondary, "\uE8B7");
                b.Margin = new Thickness(0, 0, 8, 8);
                folders.Children.Add(b);
            }
            var shaders = new StackPanel();
            var c = Cache.Describe(install, state);
            shaders.Children.Add(Ui.Row("Shaders", c[0], Ui.Pill(c[0].StartsWith("Ready") ? "ready" : "warm-up", c[0].StartsWith("Ready") ? Ui.Good : Ui.Warn)));
            shaders.Children.Add(Ui.Row("Pipelines", c[1], Ui.Pill(c[1].StartsWith("Ready") ? "ready" : "first run", c[1].StartsWith("Ready") ? Ui.Good : Ui.Warn)));
            shaders.Children.Add(Ui.Gap(6));
            shaders.Children.Add(Ui.Button("Warm up shaders", () =>
            {
                if (Busy()) return;
                try { Track(Runner.Prewarm(install), "shader warm-up"); Say("Warming shaders into the cache (about a minute).", false); }
                catch (Exception e) { Say("Could not start the warm-up: " + e.Message, true); }
            }, Ui.Kind.Secondary, "\uE945"));
            s.Children.Add(Ui.Columns(16, Ui.Section("Shader cache", shaders), Ui.Section("Folders", folders)));
            s.Children.Add(Ui.Gap(16));

            var about = new StackPanel();
            about.Children.Add(Ui.Text("Nanonium Launcher " + LauncherVersion + " for " + VersionLabel + ". GPL-3.0, like the layer it runs.", 13, Ui.White, true));
            about.Children.Add(Ui.Text("Nanonium is a Radeon build of larp. The save copies, safe start and problem report follow ideas from VIctory Bogdy's launcher; the hardware page and diagnostic report from VIne-xmem's Xmemlauncher; cache status and save backups first from SousaTrashBIN's RDNA4 launcher (all GPL-3.0). No trainers, no online play, nothing that changes what you own.", 12.5, Ui.Soft));
            about.Children.Add(Ui.Gap(10));
            about.Children.Add(Ui.Buttons(
                Ui.Button("GitHub", () => Runner.Open("https://github.com/vidy2701/Nanonium"), Ui.Kind.Secondary, "\uE774"),
                Ui.Button("Report a benchmark", () => Runner.Open("https://github.com/vidy2701/Nanonium/issues/new?template=benchmark_result.yml"), Ui.Kind.Ghost, "\uE9D9")));
            s.Children.Add(Ui.Section("About", about));
            return Ui.Page("HELP", null, s);
        }

        // ---------------------------------------------------------------- running things
        bool Busy()
        {
            if (running == null) return false;
            Say("Already running: " + runningWhat + ". Wait for it to finish.", true);
            return true;
        }

        void Track(Process p, string what)
        {
            running = p; runningWhat = what; runningSince = DateTime.Now;
            PaintNav();
        }

        void Play(bool safe)
        {
            if (Busy()) return;
            if (!install.Valid) { Say("No Nanonium install found next to the launcher.", true); return; }
            if (settings.Rows.Any(r => r.Changed) && !SaveSettings()) return;
            if (!File.Exists(install.GameDirFile) && File.Exists(install.ConfigureScript))
            {
                try { Track(Runner.SetGameFolder(install), "setup"); Say("First start: paste your game's folder in the window that opened, then press PLAY again.", false); }
                catch (Exception e) { Say("Could not ask for the game folder: " + e.Message, true); }
                return;
            }
            string copied = "";
            try { var c = SaveLibrary.BeforePlay(install); if (c != null) copied = " Saves copied first."; }
            catch (Exception e) { Say("Could not copy the saves before playing (" + e.Message + "). Not starting, to be safe: free some disk space or check the Saves page.", true); return; }
            try
            {
                runningSafe = safe;
                Track(Runner.Play(install, state, safe), "game");
                Say((safe ? "Safe start" : "Starting " + VersionLabel + " (" + state.ProfileLabel + ")") + "." + copied + " The session's numbers are saved when the game closes.", false);
            }
            catch (Exception e) { Say("Could not start: " + e.Message, true); }
        }

        void Watch()
        {
            if (running == null) return;
            bool done;
            try { done = running.HasExited; } catch { done = true; }
            if (!done)
            {
                if ((DateTime.Now - runningSince).Seconds < 3) PaintNav();
                return;
            }
            string what = runningWhat;
            int code = 0;
            try { code = running.ExitCode; } catch { }
            running = null; runningWhat = null;
            if (what == "game")
            {
                var r = Sessions.Record(install, state, runningSince);
                string bad = null;
                try { bad = Safety.Diagnose(install, code); } catch { }
                if (bad != null)
                {
                    state.LastCrash = bad;
                    state.LastCrashWhen = DateTime.Now.ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
                    Say(bad + ". Home has a safe start and a problem report.", true);
                    current = "Home";
                }
                else
                {
                    state.LastCrash = ""; state.LastCrashWhen = "";
                    Say(r == null ? "Game closed. Not enough time in the world for numbers." : "Session: " + r.Summary + " over " + F(r.Minutes) + " min." + (runningSafe ? " (safe start)" : ""), false);
                    if (code == 0) Cache.MarkWarm(install);
                }
                state.Save();
                settings = new GameSettings(install.SettingsIni);
            }
            else if (what == "shader warm-up")
            {
                if (code == 0) Cache.MarkWarm(install);
                Say(code == 0 ? "Shader warm-up finished." : "Shader warm-up ended with code " + code + " (see logs\\prewarm.log).", code != 0);
            }
            else if (what == "setup")
            {
                bool ok = File.Exists(install.GameDirFile);
                Say(ok ? "Game folder saved. Press PLAY to start." : "No game folder was saved. Press PLAY to try again.", !ok);
            }
            else if (what == "benchmark")
            {
                var b = Stats.BenchResults(install.Root).FirstOrDefault();
                Say(b == null ? "Benchmark ended without results (see logs\\bench)." : "Benchmark " + b.Label + ": " + b.Summary, b == null);
            }
            Refresh();
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            var app = new Application();
            app.DispatcherUnhandledException += (s, e) =>
            {
                MessageBox.Show(e.Exception.Message, "Nanonium Launcher");
                e.Handled = true;
            };
            // A launcher left over from an update: removed once the new one runs.
            try { string old = Process.GetCurrentProcess().MainModule.FileName + ".old"; if (File.Exists(old)) File.Delete(old); } catch { }
            app.Run(new MainWindow());
        }
    }
}
