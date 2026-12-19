// Nanonium Launcher: the install, the profiles and switches, and starting things.
// The launcher sits in the Nanonium folder (beside Play Nanonium.cmd) and drives bin\launch-nanonium.ps1,
// so what it starts is exactly what the .cmd files start. It adds nothing the scripts do not already do.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Nanonium
{
    public class Switch
    {
        public string Id;          // launcher name; for script switches the -Flag, else the LARP_ variable
        public string Title;
        public string Measured;    // what the bench said, shown under the title
        public bool ScriptFlag;    // a -Flag of launch-nanonium.ps1 (else written to the env file)
        public string EnvValue;    // value when on (env-file switches)
        public string[] OnLines;   // v0.3: several KEY=VALUE lines when on (else Id=EnvValue)
        public string[] OffLines;  // v0.3: lines written when off, so the env file (applied last) wins over the script
    }

    public class Profile
    {
        public string Name;
        public string About;
        public string[] On;
    }

    public class Install
    {
        public readonly string Root;
        public Install(string root) { Root = root; }

        public string Bin { get { return Path.Combine(Root, "bin"); } }
        public string GameDirFile { get { return Path.Combine(Root, "game-dir.txt"); } }
        public string ConfigureScript { get { return Path.Combine(Bin, "configure.ps1"); } }
        public string LaunchScript { get { return Path.Combine(Bin, "launch-nanonium.ps1"); } }
        public string BenchScript { get { return Path.Combine(Bin, "bench.ps1"); } }
        public string Exe { get { return Path.Combine(Bin, "larp-nanonium.exe"); } }
        public string Data { get { return Path.Combine(Root, "data", "7952987A"); } }
        public string SettingsIni { get { return Path.Combine(Data, "settings.ini"); } }
        public string Logs { get { return Path.Combine(Root, "logs"); } }
        public string Frames { get { return Path.Combine(Root, "logs", "frames"); } }
        public string State { get { return Path.Combine(Root, "launcher"); } }
        public string StateIni { get { return Path.Combine(State, "launcher.ini"); } }
        public string EnvFile { get { return Path.Combine(State, "switches.env"); } }
        public string SessionsCsv { get { return Path.Combine(State, "sessions.csv"); } }
        // The cache folder launch-nanonium.ps1 sets last (7.3 uses cache-7.1-off), else "cache".
        public string Cache
        {
            get
            {
                string name = "cache";
                try
                {
                    var rx = new System.Text.RegularExpressions.Regex(@"^\$env:LARP_CACHE_DIR\s*=\s*Join-Path\s+\$here\s+'([^']+)'");
                    foreach (var l in File.ReadAllLines(LaunchScript))
                    {
                        var m = rx.Match(l.Trim());
                        if (m.Success) name = m.Groups[1].Value;
                    }
                }
                catch { }
                return Path.Combine(Root, name);
            }
        }
        public string SavesDir { get { return Path.Combine(Data, "saves"); } }
        public string Library { get { return Path.Combine(State, "saves"); } }          // v1.0: the launcher's save copies
        public string Previous { get { return Path.Combine(State, "previous"); } }      // v1.0: the version before the last update
        public string Downloads { get { return Path.Combine(State, "downloads"); } }
        public string InstalledIni { get { return Path.Combine(State, "installed.ini"); } }
        public string InstalledManifest { get { return Path.Combine(State, "installed.sha256"); } }

        public bool Valid { get { return File.Exists(LaunchScript) && File.Exists(Exe); } }

        public static Install Find()
        {
            string here = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            foreach (var c in new[] { here, Path.GetDirectoryName(here) ?? here })
            {
                var i = new Install(c);
                if (i.Valid) return i;
            }
            return new Install(here);
        }

        // The build bin\larp-nanonium.exe names itself (its LARP_BUILD tag, "Nanonium 7.3 ..."), read from the exe
        // (kept until the exe changes); else the newest log's "build Nanonium x.y (" line.
        static string exeBuild, exeBuildStamp;
        public string BuildName
        {
            get
            {
                try
                {
                    if (File.Exists(Exe))
                    {
                        var fi = new FileInfo(Exe);
                        string stamp = fi.Length + "@" + fi.LastWriteTimeUtc.Ticks;
                        if (exeBuildStamp != stamp)
                        {
                            exeBuildStamp = stamp; exeBuild = null;
                            var bytes = File.ReadAllBytes(Exe);
                            var text = System.Text.Encoding.ASCII.GetString(bytes);
                            var mx = new System.Text.RegularExpressions.Regex(@"Nanonium [0-9]+\.[0-9]+").Match(text);
                            if (mx.Success) exeBuild = mx.Value;
                        }
                        if (exeBuild != null) return exeBuild;
                    }
                }
                catch { }
                try
                {
                    var rx = new System.Text.RegularExpressions.Regex(@"build (Nanonium [0-9]+\.[0-9]+) \(");
                    if (Directory.Exists(Logs))
                        foreach (var f in new DirectoryInfo(Logs).GetFiles("*.log", SearchOption.AllDirectories).OrderByDescending(x => x.LastWriteTime).Take(20))
                            using (var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                            using (var r = new StreamReader(fs))
                            {
                                for (int n = 0; n < 400; n++)
                                {
                                    string l = r.ReadLine();
                                    if (l == null) break;
                                    var m = rx.Match(l);
                                    if (m.Success) return m.Groups[1].Value;
                                }
                            }
                }
                catch { }
                return "Nanonium";
            }
        }

        public string Gpu
        {
            get
            {
                try
                {
                    using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                    {
                        if (k == null) return "";
                        foreach (var n in k.GetSubKeyNames())
                        {
                            if (!n.All(char.IsDigit)) continue;
                            using (var s = k.OpenSubKey(n))
                            {
                                var d = s == null ? null : s.GetValue("DriverDesc") as string;
                                if (d != null && (d.Contains("Radeon") || d.Contains("NVIDIA") || d.Contains("Arc"))) return d.Replace("AMD ", "");
                            }
                        }
                    }
                }
                catch { }
                return "";
            }
        }
    }

    public static class Catalog
    {
        // Measured on an RX 7800 XT at the bench spot, 1080p FSR balanced, 3 runs each unless said (2026-12-15;
        // compute queue, pacing and fixes re-measured 2026-12-17 on Windows 25H2 with the 7.3 build).
        public static readonly List<Switch> Switches = new List<Switch>
        {
            new Switch { Id = "Async", ScriptFlag = true, Title = "Async compute", Measured = "On. p99 31.2 to 28.1 ms, +1.6% avg" },
            new Switch { Id = "Ahead", ScriptFlag = true, Title = "Frame-ahead", Measured = "On. CPU starts the next frame early, +1.7% (1 run)" },
            new Switch { Id = "BgOff", ScriptFlag = true, Title = "Background compile off", Measured = "On. Fewer hitches after loads" },
            new Switch { Id = "LARP_COMPUTE_QUEUE", EnvValue = "1", OffLines = new[] { "LARP_COMPUTE_QUEUE=0" }, Title = "Real compute queue", Measured = "On. 45.9 vs 43.0 fps on 25H2 (needs async compute)" },
            new Switch { Id = "Fixes", Title = "Rendering fixes (rc.6)", Measured = "On. Shadow comparison, depth-bias and Radeon fault fixes. Same picture at the bench spot, 0 fps cost",
                OnLines = new[] { "LARP_AMD_CBV_SENTINEL=1", "LARP_D16_BIAS=1", "LARP_CMP_SAMPLER_FIX=1" },
                OffLines = new[] { "LARP_AMD_CBV_SENTINEL=0", "LARP_D16_BIAS=0", "LARP_CMP_SAMPLER_FIX=0" } },
            new Switch { Id = "LARP_GI_FAST", EnvValue = "1", Title = "Faster global illumination", Measured = "Fast tier. Fewer GI rays and steps" },
            new Switch { Id = "LARP_RT_REFL_RATE", EnvValue = "half", Title = "Half-rate RT reflections", Measured = "Fast tier. Reflections traced every other pixel" },
            new Switch { Id = "LARP_CSM_CACHE_FAR", EnvValue = "1", Title = "Cached far shadows", Measured = "Fast tier. Far shadow cascade reused" },
            new Switch { Id = "LARP_ANISOTROPY", EnvValue = "0", Title = "Game's own texture filtering", Measured = "Fast tier. +1.8%, ground blurrier at angles" },
        };

        public static readonly List<Profile> Profiles = new List<Profile>
        {
            new Profile { Name = "Full quality", About = "Every Nanonium change, Series X picture", On = new[] { "Async", "Ahead", "BgOff", "LARP_COMPUTE_QUEUE", "Fixes" } },
            new Profile { Name = "Fast", About = "Full quality plus the GPU trims", On = new[] { "Async", "Ahead", "BgOff", "LARP_COMPUTE_QUEUE", "Fixes", "LARP_GI_FAST", "LARP_RT_REFL_RATE", "LARP_CSM_CACHE_FAR", "LARP_ANISOTROPY" } },
            new Profile { Name = "Baseline", About = "No Nanonium switches, for comparing", On = new string[0] },
        };

        public static Switch Get(string id) { return Switches.First(s => s.Id == id); }

        // Frame pacing choices (v0.3): Off, or static at a rate. 45 measured: frame-to-frame change 1.5 to 0.45 ms, -0.4 fps.
        public static readonly string[] Pacing = { "Off", "Cap", "45", "42", "40" };   // Cap: even pacing at the game's frame-rate target
    }

    public class LauncherState
    {
        readonly Install install;
        public string Profile = "Full quality";
        public HashSet<string> On = new HashSet<string>(Catalog.Profiles[0].On);
        public bool SkipPrewarm;
        public bool SeriesS;
        public string BenchSpot = "-2364.97,-5529.35,3.17";
        public string Pacing = "Cap";
        public string FrameGen = "Off";    // 1.1: "Off" or "2x" (FSR frame generation; pacing is then left to FSR)
        public bool Diagnostics;           // 1.1: position every 5 s and the card's time per pass, in the session log
        public bool Governor;              // 1.1: busy-scene governor (object detail distance down to 0.5 only while frames miss 45)
        public string LastCrash = "";      // v1.0: why the last session ended badly ("" when it ended well)
        public string LastCrashWhen = "";
        public string SkippedUpdate = "";  // a release tag the player said not now to

        public LauncherState(Install i)
        {
            install = i;
            var d = Ini.Read(i.StateIni);
            string v;
            if (d.TryGetValue("profile", out v)) Profile = v;
            if (d.TryGetValue("switches", out v)) On = new HashSet<string>(v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()));
            if (d.TryGetValue("skip_prewarm", out v)) SkipPrewarm = v == "1";
            if (d.TryGetValue("series_s", out v)) SeriesS = v == "1";
            if (d.TryGetValue("bench_spot", out v)) BenchSpot = v;
            if (d.TryGetValue("pacing", out v) && Catalog.Pacing.Contains(v)) Pacing = v;
            if (d.TryGetValue("frame_gen", out v) && (v == "Off" || v == "2x")) FrameGen = v;
            if (d.TryGetValue("diagnostics", out v)) Diagnostics = v == "1";
            if (d.TryGetValue("governor", out v)) Governor = v == "1";
            if (d.TryGetValue("last_crash", out v)) LastCrash = v;
            if (d.TryGetValue("last_crash_when", out v)) LastCrashWhen = v;
            if (d.TryGetValue("skipped_update", out v)) SkippedUpdate = v;
            // From v0.2: the old -RealQueue flag becomes the env switch, and the measured 25H2 win is on.
            string ver;
            if (!d.TryGetValue("version", out ver) || ver != "3")
            {
                On.Remove("RealQueue");
                if (On.Contains("Async")) On.Add("LARP_COMPUTE_QUEUE");
                On.Add("Fixes");
            }
            On.RemoveWhere(x => !Catalog.Switches.Any(s => s.Id == x));
        }

        public void Save()
        {
            Ini.Write(install.StateIni, new Dictionary<string, string>
            {
                { "profile", Profile },
                { "switches", string.Join(",", On.OrderBy(x => x)) },
                { "skip_prewarm", SkipPrewarm ? "1" : "0" },
                { "series_s", SeriesS ? "1" : "0" },
                { "bench_spot", BenchSpot },
                { "pacing", Pacing },
                { "frame_gen", FrameGen },
                { "diagnostics", Diagnostics ? "1" : "0" },
                { "governor", Governor ? "1" : "0" },
                { "last_crash", LastCrash },
                { "last_crash_when", LastCrashWhen },
                { "skipped_update", SkippedUpdate },
                { "version", "3" },
            }, "Nanonium Launcher state. Safe to delete: the launcher starts again from Full quality.");
        }

        public void ApplyProfile(string name)
        {
            var p = Catalog.Profiles.FirstOrDefault(x => x.Name == name);
            if (p == null) return;
            Profile = p.Name;
            On = new HashSet<string>(p.On);
        }

        public string ProfileLabel
        {
            get
            {
                var p = Catalog.Profiles.FirstOrDefault(x => x.Name == Profile);
                return (p != null && new HashSet<string>(p.On).SetEquals(On)) ? Profile : "Custom";
            }
        }

        public string[] Flags { get { return Catalog.Switches.Where(s => s.ScriptFlag && On.Contains(s.Id)).Select(s => "-" + s.Id).ToArray(); } }

        public List<string> EnvLines
        {
            get
            {
                var l = new List<string>();
                foreach (var s in Catalog.Switches.Where(x => !x.ScriptFlag))
                {
                    if (On.Contains(s.Id)) l.AddRange(s.OnLines ?? new[] { s.Id + "=" + s.EnvValue });
                    else if (s.OffLines != null) l.AddRange(s.OffLines);
                }
                if (FrameGen == "2x")
                {
                    // FSR paces its own generated frames: our pacing would fight it.
                    l.Add("LARP_FRAME_GENERATION=2x"); l.Add("LARP_FRAME_GENERATOR=fsr"); l.Add("LARP_FRAME_PACING=off");
                }
                else
                {
                    l.Add("LARP_FRAME_GENERATION=off");
                    if (Pacing == "Off") l.Add("LARP_FRAME_PACING=off");
                    else if (Pacing == "Cap") l.Add("LARP_FRAME_PACING=static");
                    else { l.Add("LARP_FRAME_PACING=static"); l.Add("LARP_FRAME_PACING_FPS=" + Pacing); }
                }
                if (Diagnostics) { l.Add("LARP_WHERE=1"); l.Add("LARP_CARD_TIMES=1"); }
                if (Governor) { l.Add("LARP_LOD_GOVERNOR=45"); l.Add("LARP_LOD_GOVERNOR_MIN=0.5"); }
                return l;
            }
        }

        public void WriteEnvFile(bool safe = false)
        {
            Directory.CreateDirectory(install.State);
            var lines = new List<string> { safe ? "# Written by the Nanonium Launcher: a safe start after a crash, for this one start only."
                                                : "# Written by the Nanonium Launcher at each start: the switches of the chosen profile." };
            lines.AddRange(safe ? (IEnumerable<string>)Safety.SafeLines : EnvLines);
            File.WriteAllLines(install.EnvFile, lines, new UTF8Encoding(false));
        }

        // The variables bench.ps1 -Set needs for the same profile (script flags spelled as their variables).
        public List<string> BenchSet
        {
            get
            {
                var l = new List<string>();
                if (On.Contains("BgOff")) l.Add("LARP_D3D12_BACKGROUND_OFF=1");
                if (On.Contains("Async")) l.Add("LARP_ASYNC_COMPUTE=1");
                if (On.Contains("Ahead")) l.Add("LARP_FRAME_AHEAD=1");
                l.AddRange(EnvLines);
                return l;
            }
        }
    }

    public static class Runner
    {
        static string Quote(string s) { return "\"" + s + "\""; }

        // safe: one start with the gentle values of Safety.SafeLines, Series S and no script switches.
        public static Process Play(Install i, LauncherState st, bool safe = false)
        {
            st.WriteEnvFile(safe);
            var args = new List<string> { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Quote(i.LaunchScript) };
            if (!safe) args.AddRange(st.Flags);
            if (st.SkipPrewarm) args.Add("-NoPrewarm");
            if (st.SeriesS || safe) args.Add("-SeriesS");
            args.Add("-EnvFile"); args.Add(Quote(i.EnvFile));
            return Start(i, string.Join(" ", args), false);
        }

        // First run: asks for the game's folder in a console window of its own (writes game-dir.txt).
        public static Process SetGameFolder(Install i)
        {
            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File " + Quote(i.ConfigureScript))
            {
                WorkingDirectory = i.Root,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Normal,
            };
            return Process.Start(psi);
        }

        public static Process Prewarm(Install i)
        {
            return Start(i, "-NoProfile -ExecutionPolicy Bypass -File " + Quote(i.LaunchScript) + " -Prewarm", false);
        }

        public static Process Bench(Install i, LauncherState st, string label, int runs)
        {
            string set = string.Join(",", st.BenchSet.Select(x => "'" + x + "'"));
            string cmd = "& '" + i.BenchScript + "' -At '" + st.BenchSpot + "' -Label '" + label + "' -Runs " + runs.ToString(CultureInfo.InvariantCulture)
                + (st.SeriesS ? " -SeriesS" : "")
                + (set.Length > 0 ? " -Set " + set : "");
            return Start(i, "-NoProfile -ExecutionPolicy Bypass -Command \"" + cmd + "\"", false);
        }

        static Process Start(Install i, string args, bool hidden)
        {
            var psi = new ProcessStartInfo("powershell.exe", args)
            {
                WorkingDirectory = i.Root,
                UseShellExecute = false,
                CreateNoWindow = hidden,
                WindowStyle = ProcessWindowStyle.Minimized,
            };
            return Process.Start(psi);
        }

        public static void Open(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
        }
    }

    public static class Sessions
    {
        const string Header = "when,build,profile,switches,minutes,avg_fps,p95_ms,p99_ms,longest_ms,draws";

        // After a session: the numbers of logs\play.log, kept in launcher\sessions.csv with a copy of the log.
        public static RunStats Record(Install i, LauncherState st, DateTime started)
        {
            string log = Path.Combine(i.Logs, "play.log");
            if (!File.Exists(log) || File.GetLastWriteTime(log) < started) return null;
            var r = Stats.Read(log, null, 0, 0);
            if (r == null) return null;
            r.Label = st.ProfileLabel;
            r.Switches = string.Join(" ", st.On.OrderBy(x => x));
            Directory.CreateDirectory(i.State);
            string keep = Path.Combine(i.State, "sessions");
            Directory.CreateDirectory(keep);
            try { File.Copy(log, Path.Combine(keep, "play-" + started.ToString("yyyyMMdd-HHmmss") + ".log"), true); } catch { }
            bool fresh = !File.Exists(i.SessionsCsv);
            using (var w = new StreamWriter(i.SessionsCsv, true, new UTF8Encoding(false)))
            {
                if (fresh) w.WriteLine(Header);
                w.WriteLine(string.Join(",", new[]
                {
                    started.ToString("yyyy-MM-dd HH:mm"), r.Build, r.Label, r.Switches,
                    F(r.Minutes), F(r.AvgFps), F(r.P95Ms), F(r.P99Ms), F(r.LongestMs), F(r.Draws),
                }));
            }
            return r;
        }

        static string F(double d) { return d.ToString("0.0", CultureInfo.InvariantCulture); }

        public static List<RunStats> Load(Install i)
        {
            var l = new List<RunStats>();
            if (!File.Exists(i.SessionsCsv)) return l;
            foreach (var line in File.ReadAllLines(i.SessionsCsv).Skip(1))
            {
                var c = line.Split(',');
                if (c.Length < 10) continue;
                DateTime when;
                DateTime.TryParse(c[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out when);
                Func<string, double> d = s => { double x; double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out x); return x; };
                l.Add(new RunStats { When = when, Build = c[1], Label = c[2], Switches = c[3], Minutes = d(c[4]), AvgFps = d(c[5]), P95Ms = d(c[6]), P99Ms = d(c[7]), LongestMs = d(c[8]), Draws = d(c[9]) });
            }
            return l.OrderByDescending(x => x.When).ToList();
        }
    }

    public static class Cache
    {
        // Shaders: translated programs in cache\shaders. Pipelines: the catalog the game writes once it
        // has run to the world. A new larp-nanonium.exe (another size or time than at the last check) wants a re-warm.
        public static string[] Describe(Install i, LauncherState st)
        {
            string shaders = Path.Combine(i.Cache, "shaders");
            string pipes = Path.Combine(i.Cache, "pipelines", "created-pipelines.bin");
            bool sh = Directory.Exists(shaders) && Directory.EnumerateFileSystemEntries(shaders).Any();
            bool pp = File.Exists(pipes);
            var exe = new FileInfo(i.Exe);
            string id = exe.Exists ? exe.Length + "-" + exe.LastWriteTimeUtc.Ticks : "none";
            var d = Ini.Read(Path.Combine(i.State, "cache.ini"));
            string seen;
            // First look: a cache already there counts as this build's (the launcher cannot know older history).
            if (!d.ContainsKey("exe") && sh) { MarkWarm(i); d["exe"] = id; }
            bool sameExe = d.TryGetValue("exe", out seen) && seen == id;
            string s1 = !sh ? "Needs pre-warm (empty)" : sameExe ? "Ready" : "Re-warm recommended (new build)";
            string s2 = !pp ? "Builds on first run" : sameExe ? "Ready" : "Re-warm recommended (new build)";
            return new[] { s1, s2 };
        }

        public static void MarkWarm(Install i)
        {
            var exe = new FileInfo(i.Exe);
            Ini.Write(Path.Combine(i.State, "cache.ini"), new Dictionary<string, string>
            {
                { "exe", exe.Exists ? exe.Length + "-" + exe.LastWriteTimeUtc.Ticks : "none" },
                { "when", DateTime.Now.ToString("yyyy-MM-dd HH:mm") },
            }, null);
        }
    }

    // v0.3: the builds in bin (larp-nanonium*.exe) and switching which one PLAY starts.
    public class Build
    {
        public string Path;
        public string Name;
        public DateTime When;
        public bool Active;
    }

    public static class Builds
    {
        static string Hash(string f)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var fs = File.OpenRead(f))
                return BitConverter.ToString(sha.ComputeHash(fs));
        }

        public static List<Build> List(Install i)
        {
            var l = new List<Build>();
            try
            {
                string active = File.Exists(i.Exe) ? Hash(i.Exe) : "";
                bool found = false;
                foreach (var f in new DirectoryInfo(i.Bin).GetFiles("larp-nanonium*.exe").OrderByDescending(x => x.LastWriteTime))
                {
                    if (string.Equals(f.FullName, i.Exe, StringComparison.OrdinalIgnoreCase)) continue;
                    bool on = f.Length == new FileInfo(i.Exe).Length && Hash(f.FullName) == active;
                    found |= on;
                    l.Add(new Build { Path = f.FullName, Name = f.Name, When = f.LastWriteTime, Active = on });
                }
                if (!found && File.Exists(i.Exe))
                    l.Insert(0, new Build { Path = i.Exe, Name = "larp-nanonium.exe (not kept under another name)", When = File.GetLastWriteTime(i.Exe), Active = true });
            }
            catch { }
            return l;
        }

        // Copies `path` over larp-nanonium.exe. The one in use is kept first when no other file holds it.
        public static string Use(Install i, string path)
        {
            string kept = null;
            if (File.Exists(i.Exe) && !List(i).Any(b => b.Active && !string.Equals(b.Path, i.Exe, StringComparison.OrdinalIgnoreCase)))
            {
                kept = System.IO.Path.Combine(i.Bin, "larp-nanonium-kept-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".exe");
                File.Copy(i.Exe, kept, false);
            }
            File.Copy(path, i.Exe, true);
            return kept;
        }
    }
}
