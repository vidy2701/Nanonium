// Nanonium Launcher: noticing a session that ended badly, a gentler start after one, and a problem report.
// The safe start changes nothing of the player's: the gentle values go in the switches file of that one start
// (variables win over settings.ini), and the next PLAY is normal again. The report is one zip with the logs,
// settings and this PC's summary, the Windows user and PC names taken out, for a GitHub issue.
// Both ideas follow VIctory Bogdy's launcher and VIne-xmem's Xmemlauncher (GPL-3.0).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Nanonium
{
    public static class Safety
    {
        // One start: no real compute queue, no frame generation, FSR at performance, textures one level down,
        // no pacing. The rendering fixes stay on (they fix faults). Series S is added by the runner.
        public static readonly string[] SafeLines =
        {
            "LARP_COMPUTE_QUEUE=0",
            "LARP_FRAME_GENERATION=off",
            "LARP_UPSCALER=fsr",
            "LARP_UPSCALER_SCALE=performance",
            "LARP_TEXTURE_DETAIL=1",
            "LARP_FRAME_PACING=off",
        };

        static readonly string[][] Marks =
        {
            new[] { "DXGI_ERROR_DEVICE_HUNG", "The graphics card stopped answering (device hung)" },
            new[] { "DXGI_ERROR_DEVICE_REMOVED", "The graphics driver reset (device removed)" },
            new[] { "device removed", "The graphics driver reset (device removed)" },
            new[] { "panicked", "The layer stopped on an error (panic)" },
            new[] { "unhandled exception", "The game stopped on an unhandled exception" },
            new[] { "stall: no frame begun", "The game froze (no new frame)" },
            new[] { "out of memory", "The PC ran out of memory" },
        };

        static List<string> Tail(string path, int lines)
        {
            var q = new Queue<string>();
            if (!File.Exists(path)) return q.ToList();
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs))
            {
                string l;
                while ((l = r.ReadLine()) != null) { q.Enqueue(l); if (q.Count > lines) q.Dequeue(); }
            }
            return q.ToList();
        }

        // Why the last session ended badly, or null when it ended well. Reads the end of play.log (and its .err).
        public static string Diagnose(Install i, int exitCode)
        {
            string log = Path.Combine(i.Logs, "play.log");
            var tail = Tail(log, 600);
            tail.AddRange(Tail(log + ".err", 300));
            bool ended = tail.Any(l => l.Contains("title: ending"));
            foreach (var m in Marks)
                if (tail.Any(l => l.IndexOf(m[0], StringComparison.OrdinalIgnoreCase) >= 0 && l.IndexOf("WARN", StringComparison.Ordinal) < 0))
                    return m[1];
            if (exitCode != 0 && !ended) return "The game closed unexpectedly (exit code " + exitCode + ")";
            return null;
        }

        // ------------------------------------------------------------------ problem report
        static string Redact(string s)
        {
            foreach (var who in new[] { Environment.UserName, Environment.MachineName })
                if (!string.IsNullOrEmpty(who) && who.Length > 1)
                    s = Regex.Replace(s, Regex.Escape(who), who == Environment.UserName ? "<user>" : "<pc>", RegexOptions.IgnoreCase);
            return s;
        }

        static void AddText(ZipArchive z, string name, string text)
        {
            var e = z.CreateEntry(name, CompressionLevel.Optimal);
            using (var w = new StreamWriter(e.Open(), new UTF8Encoding(false))) w.Write(Redact(text));
        }

        static string ReadShared(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var r = new StreamReader(fs)) return r.ReadToEnd();
        }

        static void AddFile(ZipArchive z, string name, string path, long maxBytes = 24L * 1024 * 1024)
        {
            if (!File.Exists(path)) return;
            string text = ReadShared(path);
            if (text.Length > maxBytes) text = "[first part left out: the file was " + text.Length + " characters]\n" + text.Substring(text.Length - (int)maxBytes);
            AddText(z, name, text);
        }

        public static string Summary(Install i, LauncherState st, PcInfo pc, string version)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Nanonium problem report, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            sb.AppendLine("Version    " + version + " (" + i.BuildName + ")");
            sb.AppendLine("Profile    " + st.ProfileLabel + ", " + (st.SeriesS ? "Series S" : "Series X") + ", pacing " + st.Pacing);
            sb.AppendLine("Switches   " + string.Join(" ", st.On.OrderBy(x => x)));
            sb.AppendLine("Last end   " + (st.LastCrash.Length > 0 ? st.LastCrash + " (" + st.LastCrashWhen + ")" : "normal"));
            sb.Append(pc.Summary());
            var last = Sessions.Load(i).FirstOrDefault();
            if (last != null) sb.AppendLine("Session    " + last.Summary + ", " + last.Minutes.ToString("0.0", CultureInfo.InvariantCulture) + " min (" + last.When.ToString("d MMM HH:mm", CultureInfo.InvariantCulture) + ")");
            return Redact(sb.ToString());
        }

        // The zip in logs\, and the summary text for the issue.
        public static string MakeReport(Install i, LauncherState st, PcInfo pc, string version, string filesCheck, out string summary)
        {
            summary = Summary(i, st, pc, version);
            Directory.CreateDirectory(i.Logs);
            string zip = Path.Combine(i.Logs, "nanonium-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip");
            using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                AddText(z, "summary.txt", summary + (filesCheck != null ? "\nFile check\n" + filesCheck : ""));
                AddFile(z, "logs/play.log", Path.Combine(i.Logs, "play.log"));
                AddFile(z, "logs/play.log.err", Path.Combine(i.Logs, "play.log.err"));
                AddFile(z, "logs/prewarm.log", Path.Combine(i.Logs, "prewarm.log"), 2L * 1024 * 1024);
                foreach (var c in new[] { Path.Combine(i.Logs, "crashes.log"), Path.Combine(i.Root, "crashes.log"), Path.Combine(i.Bin, "crashes.log") })
                    AddFile(z, "logs/crashes.log", c);
                AddFile(z, "settings.ini", i.SettingsIni);
                AddFile(z, "options.ini", Path.Combine(i.Root, "options.ini"));
                AddFile(z, "launcher/launcher.ini", i.StateIni);
                AddFile(z, "launcher/switches.env", i.EnvFile);
                AddFile(z, "launcher/sessions.csv", i.SessionsCsv);
            }
            return zip;
        }

        public static string IssueUrl(string summary)
        {
            string body = "**What happened**\n\n(tell us what you were doing and what you saw)\n\n**From the launcher**\n\n```\n" + summary + "```\n\nThe report zip from the launcher is attached.";
            if (body.Length > 5000) body = body.Substring(0, 5000);
            return "https://github.com/vidy2701/Nanonium/issues/new?title=" + Uri.EscapeDataString("[problem] ") + "&body=" + Uri.EscapeDataString(body);
        }
    }
}
