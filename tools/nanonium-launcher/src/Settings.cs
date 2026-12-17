// Nanonium Launcher: the game's settings.ini, read and written in place.
// Each option in the file is a block of `;` comment lines followed by `key = value`. The first comment line
// is "<Name>. <what it does>", and a later one starts "Values: a, b, c." This reads every option that way,
// so every row the build knows about shows up in the launcher, and writes a change by replacing only the
// value on its own line, keeping every comment.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Nanonium
{
    public class SettingRow
    {
        public string Section;
        public string Key;
        public string Name;
        public string About;
        public string[] Values;
        public string Value;
        public string Original;
        public int Line;
        public bool Changed { get { return Value != Original; } }
    }

    public class GameSettings
    {
        public readonly string Path;
        List<string> lines = new List<string>();
        public readonly List<SettingRow> Rows = new List<SettingRow>();

        // Rows the launcher never shows: cheats, spawns and anything that changes what the player owns.
        static readonly string[] Hidden = { "owned", "trainer", "spawn", "invincib", "wanted", "god_mode", "money" };

        public GameSettings(string path)
        {
            Path = path;
            if (File.Exists(path)) lines = File.ReadAllLines(path).ToList();
            Parse();
        }

        public bool Exists { get { return File.Exists(Path); } }

        void Parse()
        {
            string section = "";
            var comments = new List<string>();
            var keyLine = new Regex(@"^\s*([A-Za-z0-9_]+)\s*=\s*(.*?)\s*$");
            for (int i = 0; i < lines.Count; i++)
            {
                string l = lines[i].Trim();
                if (l.StartsWith("[") && l.EndsWith("]")) { section = l.Trim('[', ']'); comments.Clear(); continue; }
                if (l.StartsWith(";")) { comments.Add(l.TrimStart(';').Trim()); continue; }
                if (l.Length == 0) { comments.Clear(); continue; }
                var m = keyLine.Match(lines[i]);
                if (!m.Success) { comments.Clear(); continue; }
                var row = new SettingRow { Section = section, Key = m.Groups[1].Value, Value = m.Groups[2].Value, Line = i };
                row.Original = row.Value;
                string first = comments.Count > 0 ? comments[0] : "";
                int dot = first.IndexOf(". ", StringComparison.Ordinal);
                row.Name = dot > 0 ? first.Substring(0, dot) : Pretty(row.Key);
                row.About = dot > 0 ? first.Substring(dot + 2) : first;
                string values = comments.FirstOrDefault(c => c.StartsWith("Values:", StringComparison.Ordinal));
                row.Values = values == null ? new string[0] : ParseValues(values);
                comments.Clear();
                if (Hidden.Any(h => row.Key.IndexOf(h, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                Rows.Add(row);
            }
        }

        static string[] ParseValues(string line)
        {
            // "Values: default, off, 2x, 3x. Takes effect at once." -> up to the first ". " after the list.
            string body = line.Substring("Values:".Length).Trim();
            int end = body.IndexOf(". ", StringComparison.Ordinal);
            if (end >= 0) body = body.Substring(0, end);
            body = body.TrimEnd('.');
            var parts = body.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            // Ranges written as "0.5 to 2" stay free text; only real lists become choices.
            // A range ("0 to 30") or a single value is typed, not picked.
            if (parts.Count < 2 || parts.Any(x => x.Contains(" to "))) return new string[0];
            return parts.ToArray();
        }

        public static string Pretty(string key)
        {
            string s = key.Replace('_', ' ');
            return s.Length == 0 ? s : char.ToUpper(s[0]) + s.Substring(1);
        }

        public SettingRow Find(string key)
        {
            return Rows.FirstOrDefault(r => r.Key == key);
        }

        public int Save()
        {
            var changed = Rows.Where(r => r.Changed).ToList();
            if (changed.Count == 0) return 0;
            foreach (var r in changed)
            {
                string old = lines[r.Line];
                int eq = old.IndexOf('=');
                lines[r.Line] = old.Substring(0, eq + 1) + " " + r.Value;
                r.Original = r.Value;
            }
            string backup = Path + ".nanonium-backup";
            if (File.Exists(Path) && !File.Exists(backup)) File.Copy(Path, backup);
            File.WriteAllLines(Path, lines, new UTF8Encoding(false));
            return changed.Count;
        }
    }

    // A small `key = value` file of the launcher's own (profile, switches, paths).
    public static class Ini
    {
        public static Dictionary<string, string> Read(string path)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path)) return d;
            foreach (var line in File.ReadAllLines(path))
            {
                string t = line.Trim();
                if (t.Length == 0 || t.StartsWith(";") || t.StartsWith("#")) continue;
                int eq = t.IndexOf('=');
                if (eq <= 0) continue;
                d[t.Substring(0, eq).Trim()] = t.Substring(eq + 1).Trim();
            }
            return d;
        }

        public static void Write(string path, Dictionary<string, string> values, string header)
        {
            var sb = new StringBuilder();
            if (header != null) sb.AppendLine("; " + header);
            foreach (var kv in values.OrderBy(k => k.Key)) sb.AppendLine(kv.Key + " = " + kv.Value);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }
    }
}
