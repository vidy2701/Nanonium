// Nanonium Launcher: frame-time numbers from the game's own log.
// Every 5 s the layer writes "<fps> fps, <ms> ms/frame (...), <n> draws/frame" and
// "times between presents over N frames: ... 95th percentile X, 99th Y, longest Z". A session's numbers are
// the frame-weighted average of those windows; menus and load screens (under 6,000 draws a frame) are left
// out, the same rule as tools/nanonium/bench/benchlog.py.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nanonium
{
    public class RunStats
    {
        public string Label;
        public string Source;
        public DateTime When;
        public double AvgFps;
        public double P95Ms;
        public double P99Ms;
        public double LongestMs;
        public double Draws;
        public int Windows;
        public double Minutes;
        public string Build;
        public string Switches;

        public string Summary
        {
            get
            {
                return AvgFps.ToString("0.0", CultureInfo.InvariantCulture) + " fps avg, p95 " + P95Ms.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms, p99 " + P99Ms.ToString("0.0", CultureInfo.InvariantCulture) + " ms";
            }
        }
    }

    public static class Stats
    {
        static readonly Regex Ansi = new Regex(@"\x1b\[[0-9;]*m");
        static readonly Regex Stamp = new Regex(@"^(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)");
        static readonly Regex Fps = new Regex(@"\s([0-9.]+) fps, ([0-9.]+) ms/frame .*?(\d+) draws/frame");
        static readonly Regex Presents = new Regex(@"times between presents over (\d+) frames: shortest ([0-9.]+) ms, median ([0-9.]+), 95th percentile ([0-9.]+), 99th ([0-9.]+), longest ([0-9.]+)");
        static readonly Regex Build = new Regex(@"build (Nanonium [0-9.]+)");
        public const int MinDraws = 6000;

        static double D(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }

        static DateTime? Time(string line)
        {
            var m = Stamp.Match(line);
            if (!m.Success) return null;
            DateTime t;
            if (DateTime.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out t)) return t;
            return null;
        }

        static IEnumerable<string> Lines(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs))
            {
                string l;
                while ((l = r.ReadLine()) != null) yield return Ansi.Replace(l, "");
            }
        }

        // The whole log (a play session), or the window from `anchor` + settle for `record` seconds (a bench run).
        public static RunStats Read(string path, string anchor, double settle, double record)
        {
            var lines = Lines(path).ToList();
            DateTime? t0 = null;
            if (anchor != null)
            {
                foreach (var l in lines) if (l.Contains(anchor)) { t0 = Time(l); if (t0 != null) break; }
                if (t0 == null) return null;
            }
            double frames = 0, secs = 0;
            double p95 = 0, p99 = 0, wn = 0, longest = 0, draws = 0;
            int windows = 0;
            bool lastWindowScene = false;
            string build = null;
            DateTime? first = null, last = null;
            foreach (var l in lines)
            {
                if (build == null) { var b = Build.Match(l); if (b.Success) build = b.Groups[1].Value; }
                var t = Time(l);
                if (t == null) continue;
                if (t0 != null)
                {
                    double d = (t.Value - t0.Value).TotalSeconds;
                    if (d < settle + 5 || d > settle + record) continue;
                }
                var m = Fps.Match(l);
                if (m.Success)
                {
                    double fps = D(m.Groups[1].Value), ms = D(m.Groups[2].Value);
                    int dr = int.Parse(m.Groups[3].Value);
                    lastWindowScene = dr >= MinDraws;
                    if (!lastWindowScene) continue;
                    double n = fps * 5;
                    frames += n; secs += n * ms / 1000; draws += dr; windows++;
                    if (first == null) first = t; last = t;
                    continue;
                }
                var p = Presents.Match(l);
                if (p.Success && lastWindowScene)
                {
                    double n = D(p.Groups[1].Value);
                    p95 += D(p.Groups[4].Value) * n; p99 += D(p.Groups[5].Value) * n; wn += n;
                    longest = Math.Max(longest, D(p.Groups[6].Value));
                }
            }
            if (secs <= 0) return null;
            return new RunStats
            {
                Source = path,
                When = File.GetLastWriteTime(path),
                AvgFps = frames / secs,
                P95Ms = wn > 0 ? p95 / wn : 0,
                P99Ms = wn > 0 ? p99 / wn : 0,
                LongestMs = longest,
                Draws = draws / windows,
                Windows = windows,
                Minutes = first != null ? (last.Value - first.Value).TotalMinutes : 0,
                Build = build ?? "",
            };
        }

        // Every bench label under logs\bench: the mean of its runs.
        public static List<RunStats> BenchResults(string root)
        {
            var list = new List<RunStats>();
            string dir = Path.Combine(root, "logs", "bench");
            if (!Directory.Exists(dir)) return list;
            foreach (var label in Directory.GetDirectories(dir))
            {
                var runs = Directory.GetFiles(label, "run*.err.log").Select(f => Read(f, "bench: spot taken", 10, 35)).Where(r => r != null).ToList();
                if (runs.Count == 0) continue;
                string env = Path.Combine(label, "env.txt");
                var skip = new[] { "LARP_INPUT", "LARP_BENCH", "LARP_SCREENSHOT", "LARP_FRAME_RATE", "LARP_FRAME_GENERATION", "LARP_CARD_TIMES" };
                string sw = File.Exists(env) ? string.Join("  ", File.ReadAllLines(env).Where(x => x.StartsWith("LARP_") && !skip.Any(k => x.StartsWith(k))).Select(x => x.Substring(5))) : "";
                list.Add(new RunStats
                {
                    Label = Path.GetFileName(label) + " (" + runs.Count + " runs)",
                    Source = label,
                    When = runs.Max(r => r.When),
                    AvgFps = runs.Average(r => r.AvgFps),
                    P95Ms = runs.Average(r => r.P95Ms),
                    P99Ms = runs.Average(r => r.P99Ms),
                    LongestMs = runs.Max(r => r.LongestMs),
                    Draws = runs.Average(r => r.Draws),
                    Windows = runs.Sum(r => r.Windows),
                    Build = runs[0].Build,
                    Switches = sw,
                });
            }
            return list.OrderByDescending(r => r.When).ToList();
        }
    }
}
