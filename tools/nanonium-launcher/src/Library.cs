// Nanonium Launcher: the player's saved games and the launcher's copies of them.
// The game keeps them in data\7952987A\saves\<user>\<service>\<container>~<hash>: SARC and four digits are the
// story's saved games, Player is the profile, SettingsProfileSettings the game's own settings. Nothing here is
// deleted for good without a copy first: before each PLAY, and before any restore, the whole saves folder is
// copied to launcher\saves (automatic copies keep the newest 10; the player's own are always kept).
// Never while the game runs. The idea follows VIctory Bogdy's launcher (GPL-3.0).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Nanonium
{
    public class SaveSlot
    {
        public string Name;     // SARC0015
        public string Id;       // SARC0015~f3ad35e1a05a7da0
        public DateTime Modified;
        public long Bytes;
        public string Title { get { int n; return Name.StartsWith("SARC") && int.TryParse(Name.Substring(4), out n) ? "Saved game " + n : Name; } }
    }

    public class SaveCopy
    {
        public string Folder;
        public string Name;
        public bool Automatic;
        public DateTime Created;
        public int Slots;
        public DateTime Newest;
    }

    public static class SaveLibrary
    {
        const int AutomaticKept = 10;

        static bool IsContainer(string name)
        {
            int t = name.IndexOf('~');
            if (t <= 0) return false;
            string kind = name.Substring(0, t);
            return kind.StartsWith("SARC") || kind == "Player" || kind == "SettingsProfileSettings";
        }

        static IEnumerable<DirectoryInfo> Containers(string saves)
        {
            if (!Directory.Exists(saves)) return new DirectoryInfo[0];
            return new DirectoryInfo(saves).GetDirectories("*~*", SearchOption.AllDirectories).Where(d => IsContainer(d.Name));
        }

        static DateTime Newest(DirectoryInfo d)
        {
            var f = d.GetFiles("*", SearchOption.AllDirectories);
            return f.Length == 0 ? d.LastWriteTime : f.Max(x => x.LastWriteTime);
        }

        public static List<SaveSlot> Slots(Install i)
        {
            return Containers(i.SavesDir).Where(d => d.Name.StartsWith("SARC")).Select(d => new SaveSlot
            {
                Id = d.Name,
                Name = d.Name.Substring(0, d.Name.IndexOf('~')),
                Modified = Newest(d),
                Bytes = d.GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length),
            }).OrderByDescending(s => s.Modified).ToList();
        }

        public static List<SaveCopy> Copies(Install i)
        {
            var l = new List<SaveCopy>();
            if (!Directory.Exists(i.Library)) return l;
            foreach (var d in new DirectoryInfo(i.Library).GetDirectories())
            {
                var meta = Ini.Read(Path.Combine(d.FullName, "copy.ini"));
                string saves = Path.Combine(d.FullName, "saves");
                if (!Directory.Exists(saves)) continue;
                string v;
                DateTime created = d.CreationTime;
                if (meta.TryGetValue("created", out v)) DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.None, out created);
                var slots = Containers(saves).Where(c => c.Name.StartsWith("SARC")).ToList();
                l.Add(new SaveCopy
                {
                    Folder = d.FullName,
                    Name = meta.TryGetValue("name", out v) ? v : d.Name,
                    Automatic = meta.TryGetValue("automatic", out v) && v == "1",
                    Created = created,
                    Slots = slots.Count,
                    Newest = slots.Count == 0 ? created : slots.Max(s => Newest(s)),
                });
            }
            return l.OrderByDescending(c => c.Created).ToList();
        }

        static void CopyTree(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var d in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(to, d.Substring(from.Length).TrimStart('\\', '/')));
            foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
                File.Copy(f, Path.Combine(to, f.Substring(from.Length).TrimStart('\\', '/')), true);
        }

        // A copy of the game's saves folder now. Returns the copy, or null when there is nothing to copy.
        public static SaveCopy Keep(Install i, string name, bool automatic)
        {
            if (!Containers(i.SavesDir).Any()) return null;
            var now = DateTime.Now;
            string stem = Path.Combine(i.Library, (automatic ? "auto-" : "copy-") + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            string folder = stem;
            for (int n = 2; Directory.Exists(folder); n++) folder = stem + "-" + n;
            CopyTree(i.SavesDir, Path.Combine(folder, "saves"));
            Ini.Write(Path.Combine(folder, "copy.ini"), new Dictionary<string, string>
            {
                { "name", name },
                { "automatic", automatic ? "1" : "0" },
                { "created", now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) },
            }, "A copy of the game's saves folder made by the Nanonium Launcher.");
            if (automatic) Prune(i);
            return Copies(i).FirstOrDefault(c => c.Folder == folder);
        }

        static void Prune(Install i)
        {
            foreach (var c in Copies(i).Where(c => c.Automatic).Skip(AutomaticKept))
                try { Directory.Delete(c.Folder, true); } catch { }
        }

        // Before PLAY: a copy, unless the saves have not changed since the newest copy.
        public static SaveCopy BeforePlay(Install i)
        {
            var conts = Containers(i.SavesDir).ToList();
            if (conts.Count == 0) return null;
            DateTime newest = conts.Max(c => Newest(c));
            var last = Copies(i).FirstOrDefault();
            if (last != null && last.Created >= newest) return null;
            return Keep(i, "Before playing", true);
        }

        // Puts a copy back as the game's saves. What is there now is copied first.
        public static SaveCopy Restore(Install i, SaveCopy c)
        {
            var before = Keep(i, "Before going back to " + c.Name + " (" + c.Created.ToString("d MMM HH:mm", CultureInfo.InvariantCulture) + ")", true);
            string tmp = i.SavesDir + ".restoring";
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            CopyTree(Path.Combine(c.Folder, "saves"), tmp);
            if (Directory.Exists(i.SavesDir)) Directory.Delete(i.SavesDir, true);
            Directory.Move(tmp, i.SavesDir);
            return before;
        }

        public static void Delete(SaveCopy c) { Directory.Delete(c.Folder, true); }

        public static void Rename(SaveCopy c, string name)
        {
            string ini = Path.Combine(c.Folder, "copy.ini");
            var d = Ini.Read(ini);
            d["name"] = name;
            d["automatic"] = "0";
            Ini.Write(ini, d, "A copy of the game's saves folder made by the Nanonium Launcher.");
        }

        // A saves folder found inside `folder`: the folder three levels above a SARC container
        // (saves\<user>\<service>\SARC0000~hash), checked by the names in between.
        static string FindSavesRoot(string folder)
        {
            foreach (var d in new DirectoryInfo(folder).GetDirectories("SARC*~*", SearchOption.AllDirectories))
            {
                var service = d.Parent;
                var user = service == null ? null : service.Parent;
                var root = user == null ? null : user.Parent;
                if (root != null && user.Name.Length == 16 && user.Name.All(Uri.IsHexDigit)) return root.FullName;
            }
            return null;
        }

        // A zip or folder of someone's saves (a backup, another build's data folder) added as a copy of its own.
        public static SaveCopy Import(Install i, string path)
        {
            string tmp = null;
            try
            {
                string src = path;
                if (File.Exists(path))
                {
                    tmp = Path.Combine(Path.GetTempPath(), "nanonium-import-" + Guid.NewGuid().ToString("N"));
                    ZipFile.ExtractToDirectory(path, tmp);
                    src = tmp;
                }
                string root = FindSavesRoot(src);
                if (root == null) throw new Exception("no saved games of this game in there (folders named SARC0000~... under saves\\<user>\\...)");
                var now = DateTime.Now;
                string folder = Path.Combine(i.Library, "copy-" + now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
                CopyTree(root, Path.Combine(folder, "saves"));
                Ini.Write(Path.Combine(folder, "copy.ini"), new Dictionary<string, string>
                {
                    { "name", "Imported: " + Path.GetFileNameWithoutExtension(path.TrimEnd('\\')) },
                    { "automatic", "0" },
                    { "created", now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) },
                }, "A copy of the game's saves folder made by the Nanonium Launcher.");
                return Copies(i).FirstOrDefault(c => c.Folder == folder);
            }
            finally
            {
                if (tmp != null) try { Directory.Delete(tmp, true); } catch { }
            }
        }

        // A zip of a copy, to keep elsewhere or move to another PC.
        public static string Export(SaveCopy c, string zip)
        {
            if (File.Exists(zip)) File.Delete(zip);
            ZipFile.CreateFromDirectory(c.Folder, zip, CompressionLevel.Optimal, false);
            return zip;
        }
    }
}
