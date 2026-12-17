// "Launch Larp.exe": a double-click start for the Larp package, beside configure.cmd and
// series-x.cmd in the Larp folder. It does what those do, without a console window:
//
//   - no game-dir.txt yet (or the folder in it has no game): asks for the game's folder
//     with a folder picker and writes game-dir.txt, as configure.cmd does;
//   - then runs bin\launch.ps1 (the same script series-x.cmd runs, so options.ini and
//     every LARP_* set there still apply) and waits for the game to end;
//   - if the game ends with an error, shows the end of logs\play.log.
//
// Arguments are handed on to launch.ps1: "Launch Larp.exe" -SeriesS, -Intro.
//
// Build (no SDK needed, the compiler ships with Windows):
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe
//     /out:"Launch Larp.exe" /r:System.Windows.Forms.dll Launcher.cs
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

static class Launcher
{
    const string Title = "Larp";

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    static int Run(string[] args)
    {
        string here = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        string launch = Path.Combine(here, "bin", "launch.ps1");
        if (!File.Exists(launch))
        {
            throw new Exception("bin\\launch.ps1 is not here.\n\nPut \"Launch Larp.exe\" in the Larp folder "
                + "(the one with series-x.cmd and the bin folder) and start it from there.");
        }

        string gameDirFile = Path.Combine(here, "game-dir.txt");
        if (GameIn(ReadGameDir(gameDirFile)) == null)
        {
            string picked = PickGameDir();
            if (picked == null) return 1;
            File.WriteAllText(gameDirFile, picked + "\r\n", new UTF8Encoding(false));
        }

        if (Process.GetProcessesByName("larp").Length > 0)
        {
            MessageBox.Show("Larp is already running.", Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        var passOn = string.Join(" ", args.Select(Quote));
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -ExecutionPolicy Bypass -File " + Quote(launch) + (passOn.Length > 0 ? " " + passOn : ""),
            WorkingDirectory = here,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using (var p = Process.Start(psi))
        {
            p.WaitForExit();
            if (p.ExitCode != 0)
            {
                string log = Path.Combine(here, "logs", "play.log");
                MessageBox.Show("The game ended with an error (exit " + p.ExitCode + ").\n\nEnd of " + log + ":\n\n"
                    + Tail(log, 12), Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return p.ExitCode;
        }
    }

    static string ReadGameDir(string file)
    {
        if (!File.Exists(file)) return null;
        string first = File.ReadAllLines(file).FirstOrDefault();
        return first == null ? null : first.Trim().Trim('\uFEFF').Trim('"');
    }

    /// The game's program in `dir` (the names launch.ps1 accepts), else null.
    static string GameIn(string dir)
    {
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
        foreach (var name in new[] { "game_scarlett_master.exe", "game.exe" })
        {
            string path = Path.Combine(dir, name);
            if (File.Exists(path)) return path;
        }
        return null;
    }

    static string PickGameDir()
    {
        while (true)
        {
            using (var dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Pick the game's folder: the one with game_scarlett_master.exe (or game.exe).";
                dialog.ShowNewFolderButton = false;
                if (dialog.ShowDialog() != DialogResult.OK) return null;
                if (GameIn(dialog.SelectedPath) != null) return Path.GetFullPath(dialog.SelectedPath);
                var again = MessageBox.Show("There is no game_scarlett_master.exe or game.exe in\n" + dialog.SelectedPath
                    + "\n\nPick another folder?", Title, MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning);
                if (again != DialogResult.Retry) return null;
            }
        }
    }

    static string Tail(string file, int lines)
    {
        try
        {
            if (!File.Exists(file)) return "(no log)";
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var r = new StreamReader(s))
            {
                var all = r.ReadToEnd().Split('\n');
                var text = string.Join("\n", all.Skip(Math.Max(0, all.Length - lines)));
                // The log is written with colour codes for a terminal.
                text = System.Text.RegularExpressions.Regex.Replace(text, "\x1b\\[[0-9;]*m", "");
                return text.Length > 1800 ? text.Substring(text.Length - 1800) : text;
            }
        }
        catch (Exception e)
        {
            return "(the log could not be read: " + e.Message + ")";
        }
    }

    static string Quote(string s)
    {
        return s.Length > 0 && s.IndexOfAny(new[] { ' ', '\t', '"' }) < 0 ? s : "\"" + s.Replace("\"", "\\\"") + "\"";
    }
}
