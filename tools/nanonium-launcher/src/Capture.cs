// Capture.cs: 60 seconds of PresentMon on the running game, and a summary of what reached the screen.
// PresentMon (Intel, MIT) is not shipped: the launcher looks for it under %USERPROFILE%\Tools\PresentMon
// and the install's tools\ folder. It runs without admin for members of Windows' Performance Log Users group.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Nanonium
{
    public class FrameSummary
    {
        public string File;
        public DateTime When;
        public string Game;
        public int Frames;
        public double ShownFps;      // frames that reached the screen, a second
        public double Low1;          // 1% low: the 99th percentile time between shown frames, as fps
        public double Low01;         // 0.1% low
        public double JumpMs;        // mean change from one shown frame's time to the next (unevenness)
        public double AnimErrMs;     // mean |animation error|: how far motion on screen strays from even
        public string Mode;          // how Windows presented it (Independent Flip is the right path for FreeSync)

        // A plain-words verdict, measured against what an RX 7800 XT gave at the marina spot (jump ~0.5 ms).
        public string Verdict
        {
            get
            {
                if (JumpMs <= 0.8 && Low1 >= 0.85 * ShownFps) return "Smooth";
                if (JumpMs <= 1.5) return "Mostly smooth";
                return "Uneven";
            }
        }
    }

    public static class Capture
    {
        public static string FindPresentMon(Install i)
        {
            var dirs = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Tools", "PresentMon"),
                Path.Combine(i.Root, "tools"),
                Path.Combine(i.Root, "tools", "PresentMon"),
            };
            foreach (var d in dirs)
            {
                if (!Directory.Exists(d)) continue;
                var f = Directory.GetFiles(d, "PresentMon*.exe").OrderByDescending(x => x).FirstOrDefault();
                if (f != null) return f;
            }
            return null;
        }

        public static string RunningGame()
        {
            var p = Process.GetProcesses().FirstOrDefault(x =>
            {
                try { return x.ProcessName.StartsWith("larp", StringComparison.OrdinalIgnoreCase); } catch { return false; }
            });
            return p == null ? null : p.ProcessName + ".exe";
        }

        // Starts the 60 s recording; the CSV lands in logs\frames. Returns the process (exits when done).
        public static Process Start(Install i, string presentMon, string game, out string csv)
        {
            Directory.CreateDirectory(i.Frames);
            csv = Path.Combine(i.Frames, "capture-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".csv");
            var psi = new ProcessStartInfo(presentMon,
                "--process_name " + game + " --output_file \"" + csv + "\" --timed 60 --terminate_after_timed --no_console_stats --stop_existing_session --session_name nanonium")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            return Process.Start(psi);
        }

        public static List<FrameSummary> Recent(Install i, int max)
        {
            var l = new List<FrameSummary>();
            if (!Directory.Exists(i.Frames)) return l;
            foreach (var f in Directory.GetFiles(i.Frames, "capture-*.csv").OrderByDescending(x => x).Take(max))
            {
                var s = Summarise(f);
                if (s != null) l.Add(s);
            }
            return l;
        }

        public static FrameSummary Summarise(string path)
        {
            try
            {
                var lines = File.ReadAllLines(path);
                if (lines.Length < 50) return null;
                var head = lines[0].TrimStart('\uFEFF').Split(',');
                int iDisp = Array.IndexOf(head, "MsBetweenDisplayChange"), iAnim = Array.IndexOf(head, "MsAnimationError");
                int iMode = Array.IndexOf(head, "PresentMode"), iApp = Array.IndexOf(head, "Application");
                if (iDisp < 0) return null;
                var disp = new List<double>();
                var anim = new List<double>();
                var modes = new Dictionary<string, int>();
                string game = "";
                foreach (var line in lines.Skip(1))
                {
                    var c = line.Split(',');
                    if (c.Length <= iDisp) continue;
                    double v;
                    if (double.TryParse(c[iDisp], NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v > 0) disp.Add(v);
                    if (iAnim >= 0 && c.Length > iAnim && double.TryParse(c[iAnim], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) anim.Add(Math.Abs(v));
                    if (iMode >= 0 && c.Length > iMode) { int n; modes.TryGetValue(c[iMode], out n); modes[c[iMode]] = n + 1; }
                    if (iApp >= 0 && c.Length > iApp && game == "") game = c[iApp];
                }
                if (disp.Count < 50) return null;
                var sorted = disp.OrderBy(x => x).ToList();
                Func<double, double> pct = q => sorted[Math.Min(sorted.Count - 1, (int)(q * sorted.Count))];
                double jump = 0;
                for (int k = 1; k < disp.Count; k++) jump += Math.Abs(disp[k] - disp[k - 1]);
                return new FrameSummary
                {
                    File = path,
                    When = File.GetLastWriteTime(path),
                    Game = game,
                    Frames = disp.Count,
                    ShownFps = 1000.0 / disp.Average(),
                    Low1 = 1000.0 / pct(0.99),
                    Low01 = 1000.0 / pct(0.999),
                    JumpMs = jump / (disp.Count - 1),
                    AnimErrMs = anim.Count > 0 ? anim.Average() : 0,
                    Mode = modes.Count > 0 ? modes.OrderByDescending(x => x.Value).First().Key : "",
                };
            }
            catch { return null; }
        }
    }
}
