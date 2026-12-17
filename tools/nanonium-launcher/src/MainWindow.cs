// Nanonium Launcher: the window and its pages.
// Play: profile, switches, cache state, PLAY. Display: the [picture] rows of settings.ini. Graphics: every other
// row the build reads, grouped. Sessions: numbers of each play session and each benchmark. Benchmark: the
// scripted run. Tools: pre-warm, save backups, folders.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Nanonium
{
    public class MainWindow : Window
    {
        readonly Install install;
        readonly LauncherState state;
        GameSettings settings;
        readonly Grid root = new Grid();
        readonly ContentControl page = new ContentControl();
        readonly StackPanel tabs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock status = Ui.Text("", 12, Ui.White);
        readonly Dictionary<string, Func<UIElement>> pages = new Dictionary<string, Func<UIElement>>();
        string current = "Play";
        Process running;
        string runningWhat;
        DateTime runningSince;
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        public MainWindow()
        {
            install = Install.Find();
            state = new LauncherState(install);
            settings = new GameSettings(install.SettingsIni);
            Title = "Nanonium";
            Width = 1280; Height = 820; MinWidth = 1100; MinHeight = 720;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = Ui.Body;
            Content = root;

            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var top = new Grid { Margin = new Thickness(48, 28, 48, 8) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var brand = Ui.Big("NANONIUM", 30);
            brand.Margin = new Thickness(0, 0, 36, 0);
            top.Children.Add(brand);
            Grid.SetColumn(tabs, 1); top.Children.Add(tabs);
            var play = Ui.Button("PLAY", Play, true);
            play.Padding = new Thickness(30, 4, 30, 4);
            ((TextBlock)play.Child).FontSize = 22;
            Grid.SetColumn(play, 2); top.Children.Add(play);
            root.Children.Add(top);

            page.Margin = new Thickness(48, 8, 48, 8);
            Grid.SetRow(page, 1); root.Children.Add(page);

            var foot = new Border { Background = new SolidColorBrush(Color.FromArgb(0x66, 0x14, 0x06, 0x2C)), Padding = new Thickness(48, 10, 48, 12) };
            foot.Child = status;
            Grid.SetRow(foot, 2); root.Children.Add(foot);

            pages["Play"] = PlayPage;
            pages["Display"] = () => SettingsPage("Display", r => r.Section == "picture", false);
            pages["Graphics"] = () => SettingsPage("Graphics", r => r.Section != "picture", true);
            pages["Sessions"] = SessionsPage;
            pages["Benchmark"] = BenchPage;
            pages["Tools"] = ToolsPage;

            watch.Tick += (s, e) => Watch();
            watch.Start();

            if (!install.Valid)
                Say("No Nanonium install next to the launcher. Put Nanonium Launcher.exe in the Nanonium folder (beside Play Nanonium.cmd).", true);
            else if (!settings.Exists)
                Say("No settings.ini yet: start the game once with PLAY and it is written with the recommended settings.", false);
            else
                Say(install.BuildName + "  ·  " + install.Gpu + "  ·  settings in data\\7952987A\\settings.ini", false);
            Show("Play");
        }

        void Say(string text, bool warn)
        {
            status.Text = text;
            status.Foreground = warn ? Ui.Warn : Ui.White;
        }

        void Show(string name)
        {
            current = name;
            tabs.Children.Clear();
            foreach (var p in pages.Keys)
            {
                string n = p;
                var label = Ui.Label(n, n == current ? Ui.White : Ui.Faint, 12);
                var under = new Border { Height = 2, Background = n == current ? Ui.White : Brushes.Transparent, Margin = new Thickness(0, 5, 0, 0) };
                var stack = new StackPanel();
                stack.Children.Add(label); stack.Children.Add(under);
                tabs.Children.Add(Ui.Clickable(stack, () => Show(n), null, null, new Thickness(0, 6, 26, 0)));
            }
            root.Background = Ui.Dusk(true);
            page.Content = pages[name]();
        }

        // ---------------------------------------------------------------- Play
        UIElement PlayPage()
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var left = new StackPanel { Margin = new Thickness(0, 10, 40, 0) };
            left.Children.Add(Ui.Label(install.BuildName));
            var title = Ui.Big("NANONIUM", 128);
            title.Margin = new Thickness(-4, 8, 0, 0);
            left.Children.Add(title);
            left.Children.Add(Ui.Text("Real frames. No frame generation. Built for Radeon.", 17, Ui.Soft));

            // The numbers: newest benchmark of this profile if there is one, else the newest session.
            var bench = Stats.BenchResults(install.Root).FirstOrDefault();
            var session = Sessions.Load(install).FirstOrDefault();
            var stats = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 34, 0, 0) };
            Func<string, string, UIElement> stat = (value, label) =>
            {
                var s = new StackPanel { Margin = new Thickness(0, 0, 54, 0) };
                s.Children.Add(Ui.Big(value, 52));
                s.Children.Add(Ui.Label(label));
                return s;
            };
            if (bench != null)
            {
                stats.Children.Add(stat(F(bench.AvgFps), "fps average"));
                stats.Children.Add(stat(F(bench.P99Ms), "ms p99 frame"));
            }
            if (session != null) stats.Children.Add(stat(F(session.AvgFps), "fps last session"));
            if (bench == null && session == null) stats.Children.Add(stat("—", "no runs yet: play or benchmark"));
            left.Children.Add(stats);
            if (bench != null)
            {
                var src = Ui.Text("Benchmark: " + bench.Label + ", " + bench.When.ToString("d MMM HH:mm", CultureInfo.InvariantCulture), 12, Ui.Faint);
                src.Margin = new Thickness(0, 8, 0, 0);
                left.Children.Add(src);
            }

            var playRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 38, 0, 0) };
            playRow.Children.Add(Ui.Button("PLAY", Play, true));
            var info = new StackPanel { Margin = new Thickness(20, 4, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(Ui.Text(state.ProfileLabel + " profile", 14, Ui.White, true));
            var cache = Cache.Describe(install, state);
            info.Children.Add(Ui.Text((state.SeriesS ? "Series S" : "Series X") + " · " + state.On.Count + " switches on · shaders " + cache[0].ToLowerInvariant(), 13, Ui.Soft));
            playRow.Children.Add(info);
            left.Children.Add(playRow);
            g.Children.Add(left);

            var right = new StackPanel { Margin = new Thickness(0, 30, 0, 0) };
            right.Children.Add(Ui.Label("Profile"));
            right.Children.Add(new Border { Height = 8 });
            var names = Catalog.Profiles.Select(p => p.Name).ToList();
            var seg = Ui.Segments(names, state.ProfileLabel, n => { state.ApplyProfile(n); state.Save(); Show("Play"); });
            seg.HorizontalAlignment = HorizontalAlignment.Left;
            right.Children.Add(seg);
            var about = Catalog.Profiles.FirstOrDefault(p => p.Name == state.ProfileLabel);
            var aboutText = Ui.Text(about != null ? about.About : "Your own mix of switches", 12, Ui.Faint);
            aboutText.Margin = new Thickness(0, 6, 0, 18);
            right.Children.Add(aboutText);

            right.Children.Add(Ui.Label("Switches"));
            right.Children.Add(Ui.Line());
            foreach (var sw in Catalog.Switches)
            {
                string id = sw.Id;
                var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var txt = new StackPanel();
                txt.Children.Add(Ui.Text(sw.Title, 14, Ui.White, true));
                txt.Children.Add(Ui.Text(sw.Measured, 12, Ui.Faint));
                row.Children.Add(txt);
                var chk = Ui.Check(state.On.Contains(id), on =>
                {
                    if (on) state.On.Add(id); else state.On.Remove(id);
                    if (on && id == "LARP_COMPUTE_QUEUE") state.On.Add("Async");
                    if (!on && id == "Async") state.On.Remove("LARP_COMPUTE_QUEUE");
                    state.Save();
                    Show("Play");
                });
                chk.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(chk, 1); row.Children.Add(chk);
                right.Children.Add(row);
                right.Children.Add(new Border { Height = 1, Background = Ui.Rule, Margin = new Thickness(0, 6, 0, 6) });
            }

            right.Children.Add(Ui.Label("Frame pacing"));
            right.Children.Add(new Border { Height = 8 });
            var pace = Ui.Segments(Catalog.Pacing, state.Pacing, v => { state.Pacing = v; state.Save(); Show("Play"); });
            pace.HorizontalAlignment = HorizontalAlignment.Left;
            right.Children.Add(pace);
            var paceText = Ui.Text(state.Pacing == "Off" ? "Frames shown as soon as they are ready (uneven gaps)"
                : state.Pacing == "Cap" ? "Even pacing at the game's frame-rate target. Pick a rate a little under what your card holds for the full effect"
                : "Frames held to an even " + state.Pacing + " fps. On an RX 7800 XT at 45: gaps vary a third as much, -0.4 fps", 12, Ui.Faint);
            paceText.Margin = new Thickness(0, 6, 0, 14);
            right.Children.Add(paceText);

            var opts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            opts.Children.Add(Ui.Segments(new[] { "Series X", "Series S" }, state.SeriesS ? "Series S" : "Series X", v => { state.SeriesS = v == "Series S"; state.Save(); }));
            var skip = Ui.Check(state.SkipPrewarm, on => { state.SkipPrewarm = on; state.Save(); });
            skip.Margin = new Thickness(24, 0, 8, 0); skip.VerticalAlignment = VerticalAlignment.Center;
            opts.Children.Add(skip);
            var skipText = Ui.Text("Skip the pre-warm check at start", 12.5, Ui.Soft);
            skipText.VerticalAlignment = VerticalAlignment.Center;
            opts.Children.Add(skipText);
            right.Children.Add(opts);

            right.Margin = new Thickness(0);
            var panel = Ui.Panel(right);
            panel.Margin = new Thickness(0, 18, 0, 0);
            panel.VerticalAlignment = VerticalAlignment.Top;
            var scroll = Ui.Scroll(panel);
            Grid.SetColumn(scroll, 1);
            g.Children.Add(scroll);
            return g;
        }

        static string F(double d) { return d.ToString("0.0", CultureInfo.InvariantCulture); }

        // ---------------------------------------------------------------- Display / Graphics
        string filter = "";

        UIElement SettingsPage(string name, Func<SettingRow, bool> which, bool grouped)
        {
            var outer = new DockPanel();
            var head = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(Ui.Big(name.ToUpperInvariant(), 64));
            var search = new TextBox
            {
                Text = filter, Width = 220, Background = Ui.Glass, Foreground = Ui.White, CaretBrush = Ui.White,
                BorderBrush = Ui.Rule, FontSize = 13, Padding = new Thickness(8, 5, 8, 5), VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "Search the rows",
            };
            var hint = Ui.Text("Search rows", 13, Ui.Faint);
            hint.IsHitTestVisible = false; hint.Margin = new Thickness(10, 0, 0, 0); hint.VerticalAlignment = VerticalAlignment.Center;
            hint.Visibility = filter.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            search.TextChanged += (s, e) => hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            Grid.SetColumn(search, 1); head.Children.Add(search);
            Grid.SetColumn(hint, 1); head.Children.Add(hint);
            var save = Ui.Button("Save changes", () => SaveSettings());
            save.Margin = new Thickness(14, 0, 0, 0); save.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(save, 2); head.Children.Add(save);
            DockPanel.SetDock(head, Dock.Top);
            outer.Children.Add(head);

            var note = Ui.Text(settings.Exists
                ? "Saved to data\\7952987A\\settings.ini. Most rows apply at once in the game, some at the next start (each row's note says). A backup of the file is kept the first time it is changed."
                : "No settings.ini yet: start the game once with PLAY.", 12, Ui.Faint);
            note.Margin = new Thickness(0, 0, 0, 10);
            DockPanel.SetDock(note, Dock.Top);
            outer.Children.Add(note);

            var columns = new WrapPanel { Orientation = Orientation.Horizontal };
            Action fill = null;
            fill = () =>
            {
                columns.Children.Clear();
                var rows = settings.Rows.Where(which).Where(r => filter.Length == 0
                    || r.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                    || r.Key.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                // Display rows split into columns of 12; Graphics rows grouped by what they change.
                var groups = grouped ? rows.GroupBy(r => Group(r.Key)).OrderBy(x => GroupOrder(x.Key)).ToList()
                    : rows.Select((r, n) => new { r, n }).GroupBy(x => n2(x.n), x => x.r).ToList();
                foreach (var grp in groups)
                {
                    var col = new StackPanel { Width = 370, Margin = new Thickness(0, 0, 34, 22) };
                    col.Children.Add(Ui.Label(grp.Key));
                    col.Children.Add(Ui.Line());
                    foreach (var r in grp) col.Children.Add(RowView(r));
                    columns.Children.Add(col);
                }
                if (rows.Count == 0) columns.Children.Add(Ui.Text("Nothing matches.", 13, Ui.Soft));
            };
            search.TextChanged += (s, e) => { filter = search.Text; fill(); };
            fill();
            outer.Children.Add(Ui.Scroll(columns));
            return outer;
        }

        static string n2(int n) { return n < 12 ? "Picture" : n < 24 ? "Picture, more" : "Picture, the rest"; }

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
            if (r.Values.Length >= 2 && r.Values.Length <= 6 && chars <= 34) control = Ui.Segments(r.Values, r.Value, pick);
            else if (r.Values.Length >= 2) control = Ui.Stepper(r.Values, r.Value, pick);
            else
            {
                var box = new TextBox { Text = r.Value, Width = 120, Background = Ui.Glass, Foreground = Ui.White, CaretBrush = Ui.White, BorderBrush = Ui.Rule, FontSize = 12.5, Padding = new Thickness(6, 2, 6, 2) };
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

        // ---------------------------------------------------------------- Sessions
        UIElement SessionsPage()
        {
            var s = new StackPanel();
            s.Children.Add(Ui.Big("SESSIONS", 64));
            s.Children.Add(Ui.Text("Every play session started from here, and every benchmark. Numbers leave out menus and load screens. A benchmark is the only fair comparison between builds or switches: same spot, same walk, same weather.", 13, Ui.Soft));
            s.Children.Add(new Border { Height = 16 });

            s.Children.Add(Ui.Label("Benchmarks"));
            s.Children.Add(Ui.Line());
            var benches = Stats.BenchResults(install.Root);
            if (benches.Count == 0) s.Children.Add(Ui.Text("None yet. Run one from the Benchmark page.", 13, Ui.Faint));
            foreach (var b in benches) s.Children.Add(StatRow(b.When, b.Label, b.AvgFps, b.P95Ms, b.P99Ms, b.Switches));

            s.Children.Add(new Border { Height = 20 });
            s.Children.Add(Ui.Label("Play sessions"));
            s.Children.Add(Ui.Line());
            var list = Sessions.Load(install);
            if (list.Count == 0) s.Children.Add(Ui.Text("None yet. Sessions are recorded when you start the game with PLAY.", 13, Ui.Faint));
            foreach (var r in list) s.Children.Add(StatRow(r.When, r.Label + " · " + F(r.Minutes) + " min", r.AvgFps, r.P95Ms, r.P99Ms, r.Build + " " + r.Switches));
            return Ui.Scroll(s);
        }

        UIElement StatRow(DateTime when, string label, double avg, double p95, double p99, string detail)
        {
            var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            foreach (var w in new[] { 150.0, 330, 110, 110, 110 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var cells = new[]
            {
                Ui.Text(when.ToString("d MMM HH:mm", CultureInfo.InvariantCulture), 13, Ui.Soft),
                Ui.Text(label, 13, Ui.White, true),
                Ui.Text(F(avg) + " fps", 14, Ui.White, true),
                Ui.Text("p95 " + F(p95) + " ms", 13, Ui.Soft),
                Ui.Text("p99 " + F(p99) + " ms", 13, Ui.Soft),
                Ui.Text(detail ?? "", 11.5, Ui.Faint),
            };
            for (int i = 0; i < cells.Length; i++) { Grid.SetColumn(cells[i], i); g.Children.Add(cells[i]); }
            return g;
        }

        // ---------------------------------------------------------------- Benchmark
        int benchRuns = 3;

        UIElement BenchPage()
        {
            var s = new StackPanel { MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
            s.Children.Add(Ui.Big("BENCHMARK", 64));
            s.Children.Add(Ui.Text("Starts the game with the current profile, loads your save at a fixed spot with the clock and weather frozen, walks forward and turns the camera on a script, records 35 seconds, closes the game, and repeats. Hands off the keyboard and pad while it runs. Each run takes about a minute and a half once the cache is warm.", 13.5, Ui.Soft));
            s.Children.Add(new Border { Height = 18 });

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Ui.Text("Runs", 14, Ui.White, true));
            var runs = Ui.Segments(new[] { "1", "3", "5" }, benchRuns.ToString(CultureInfo.InvariantCulture), v => benchRuns = int.Parse(v), 34);
            runs.Margin = new Thickness(14, 0, 30, 0);
            row.Children.Add(runs);
            row.Children.Add(Ui.Text("Profile: " + state.ProfileLabel + " (" + string.Join(", ", state.On.OrderBy(x => x)) + ")", 13, Ui.Soft));
            s.Children.Add(row);
            s.Children.Add(new Border { Height = 10 });
            s.Children.Add(Ui.Text("Spot: " + state.BenchSpot + " (where the save loads in). 3 runs or more for a number you can trust; runs of one profile usually land within 0.5 fps of each other.", 12, Ui.Faint));
            s.Children.Add(new Border { Height = 18 });
            var go = Ui.Button("START BENCHMARK", StartBench, true);
            ((TextBlock)go.Child).FontSize = 24;
            go.HorizontalAlignment = HorizontalAlignment.Left;
            s.Children.Add(go);
            s.Children.Add(new Border { Height = 26 });
            s.Children.Add(Ui.Label("Latest results"));
            s.Children.Add(Ui.Line());
            foreach (var b in Stats.BenchResults(install.Root).Take(6)) s.Children.Add(StatRow(b.When, b.Label, b.AvgFps, b.P95Ms, b.P99Ms, ""));
            return Ui.Scroll(s);
        }

        void StartBench()
        {
            if (Busy()) return;
            if (!SaveSettings()) return;
            string label = state.ProfileLabel.ToLowerInvariant().Replace(' ', '-') + (state.SeriesS ? "-series-s" : "") + "-" + DateTime.Now.ToString("MMdd-HHmm");
            try
            {
                Track(Runner.Bench(install, state, label, benchRuns), "bench");
                Say("Benchmark running (" + benchRuns + " runs, label " + label + "). Results appear in Sessions when it ends.", false);
            }
            catch (Exception e) { Say("Could not start the benchmark: " + e.Message, true); }
        }

        // ---------------------------------------------------------------- Tools
        UIElement ToolsPage()
        {
            var s = new StackPanel { MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
            s.Children.Add(Ui.Big("TOOLS", 64));

            s.Children.Add(Ui.Label("Shader cache"));
            s.Children.Add(Ui.Line());
            var c = Cache.Describe(install, state);
            s.Children.Add(Status("Shaders", c[0]));
            s.Children.Add(Status("Pipelines", c[1]));
            var warm = Ui.Button("Pre-warm shaders", () =>
            {
                if (Busy()) return;
                try { Track(Runner.Prewarm(install), "prewarm"); Say("Pre-warming shaders into the shader cache (about a minute).", false); }
                catch (Exception e) { Say("Could not start the pre-warm: " + e.Message, true); }
            });
            warm.HorizontalAlignment = HorizontalAlignment.Left; warm.Margin = new Thickness(0, 10, 0, 24);
            s.Children.Add(warm);

            s.Children.Add(Ui.Label("Builds"));
            s.Children.Add(Ui.Line());
            s.Children.Add(Ui.Text("The exes in bin. PLAY starts larp-nanonium.exe; 'Use' copies a build over it (the one in use is kept first if it is not already in the list).", 12.5, Ui.Faint));
            foreach (var b in Builds.List(install))
            {
                var build = b;
                var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(Ui.Text(build.Name + "   " + build.When.ToString("d MMM HH:mm", CultureInfo.InvariantCulture) + (build.Active ? "   in use" : ""), 13, build.Active ? Ui.Good : Ui.Soft));
                if (!build.Active)
                {
                    var use = Ui.Button("Use", () =>
                    {
                        if (running != null) { Say("Close the game first.", true); return; }
                        try { string kept = Builds.Use(install, build.Path); Say("Now playing " + Path.GetFileName(build.Path) + (kept != null ? "; the one before is kept as " + Path.GetFileName(kept) : ""), false); Show("Tools"); }
                        catch (Exception e) { Say("Could not switch builds: " + e.Message, true); }
                    });
                    Grid.SetColumn(use, 1); row.Children.Add(use);
                }
                s.Children.Add(row);
            }
            s.Children.Add(new Border { Height = 24 });

            s.Children.Add(Ui.Label("Saves"));
            s.Children.Add(Ui.Line());
            s.Children.Add(Ui.Text("Backups are zips of data\\7952987A (saves and settings) in the Saves folder beside the Nanonium folder. Restoring backs up what is there first.", 12.5, Ui.Faint));
            var back = Ui.Button("Back up saves now", () =>
            {
                if (running != null && runningWhat == "game") { Say("Close the game before backing up saves.", true); return; }
                try { string z = Saves.Backup(install); Say("Saved " + Path.GetFileName(z), false); Show("Tools"); }
                catch (Exception e) { Say("Backup failed: " + e.Message, true); }
            });
            back.HorizontalAlignment = HorizontalAlignment.Left; back.Margin = new Thickness(0, 10, 0, 10);
            s.Children.Add(back);
            foreach (var zip in Saves.List(install).Take(8))
            {
                string z = zip;
                var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(Ui.Text(Path.GetFileName(z), 13, Ui.Soft));
                var restore = Ui.Button("Restore", () =>
                {
                    if (running != null) { Say("Close the game first.", true); return; }
                    if (MessageBox.Show("Put back " + Path.GetFileName(z) + "? Your current saves are backed up first.", "Nanonium", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
                    try { string before = Saves.Restore(install, z); Say("Restored. The saves from before are in " + Path.GetFileName(before), false); settings = new GameSettings(install.SettingsIni); Show("Tools"); }
                    catch (Exception e) { Say("Restore failed: " + e.Message, true); }
                });
                Grid.SetColumn(restore, 1); row.Children.Add(restore);
                s.Children.Add(row);
            }

            s.Children.Add(new Border { Height = 24 });
            s.Children.Add(Ui.Label("Folders"));
            s.Children.Add(Ui.Line());
            var folders = new WrapPanel();
            foreach (var f in new[] { Tuple.Create("Nanonium folder", install.Root), Tuple.Create("Logs", install.Logs), Tuple.Create("Saves and settings", install.Data), Tuple.Create("Save backups", install.SavesBackups), Tuple.Create("Benchmark results", Path.Combine(install.Logs, "bench")) })
            {
                var path = f.Item2;
                var b = Ui.Button(f.Item1, () => { Directory.CreateDirectory(path); Runner.Open(path); });
                b.Margin = new Thickness(0, 0, 10, 10);
                folders.Children.Add(b);
            }
            s.Children.Add(folders);
            return Ui.Scroll(s);
        }

        UIElement Status(string what, string text)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            var w = Ui.Text(what, 13.5, Ui.White, true); w.Width = 110;
            row.Children.Add(w);
            row.Children.Add(Ui.Text(text, 13.5, text.StartsWith("Ready") ? Ui.Good : Ui.Warn));
            return row;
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
        }

        void Play()
        {
            if (Busy()) return;
            if (!install.Valid) { Say("No Nanonium install found next to the launcher.", true); return; }
            if (settings.Rows.Any(r => r.Changed) && !SaveSettings()) return;
            if (!File.Exists(install.GameDirFile) && File.Exists(install.ConfigureScript))
            {
                try { Track(Runner.SetGameFolder(install), "setup"); Say("First start: type or paste your game's folder in the window that opened, then press PLAY again.", false); }
                catch (Exception e) { Say("Could not ask for the game folder: " + e.Message, true); }
                return;
            }
            try
            {
                Track(Runner.Play(install, state), "game");
                Say("Starting " + install.BuildName + " (" + state.ProfileLabel + "). The session's numbers are saved when the game closes.", false);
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
                var mins = (DateTime.Now - runningSince).TotalMinutes;
                Title = "Nanonium · " + (runningWhat == "game" ? "in game" : runningWhat) + " " + mins.ToString("0", CultureInfo.InvariantCulture) + " min";
                return;
            }
            string what = runningWhat;
            int code = 0;
            try { code = running.ExitCode; } catch { }
            running = null; runningWhat = null; Title = "Nanonium";
            if (what == "game")
            {
                var r = Sessions.Record(install, state, runningSince);
                Say(r == null ? "Game closed. Not enough in-world time in the log for numbers." : "Session: " + r.Summary + " over " + F(r.Minutes) + " min.", false);
                if (code == 0) Cache.MarkWarm(install);
                settings = new GameSettings(install.SettingsIni);
            }
            else if (what == "prewarm")
            {
                if (code == 0) Cache.MarkWarm(install);
                Say(code == 0 ? "Pre-warm finished." : "Pre-warm ended with code " + code + " (see logs\\prewarm.log).", code != 0);
            }
            else if (what == "setup")
            {
                bool ok = File.Exists(install.GameDirFile);
                Say(ok ? "Game folder saved. Press PLAY to start." : "No game folder was saved. Press PLAY to try again.", !ok);
            }
            else if (what == "bench")
            {
                var b = Stats.BenchResults(install.Root).FirstOrDefault();
                Say(b == null ? "Benchmark ended without results (see logs\\bench)." : "Benchmark: " + b.Label + ": " + b.Summary, b == null);
            }
            Show(current);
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
            app.Run(new MainWindow());
        }
    }
}
