// Nanonium Launcher: versions. Which release is installed and whether its files are whole, the newest release
// on GitHub, installing it, and going back to the version before.
//
// Every release lists each of its files with a SHA-256 (files.sha256 in the zip; 1.0's list is built into the
// launcher). An update is only installed from a zip whose SHA-256 matches the release's SHA256SUMS.txt, and the
// files it replaces are kept in launcher\previous first, so "Go back" puts them back. A file the player changed
// (a script or .ini that no longer matches the list) is never overwritten: the new one is written beside it as
// <name>.new. Nothing is downloaded or installed without a press of a button.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Nanonium
{
    public class Manifest
    {
        public readonly Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static string Norm(string rel) { return rel.Replace('/', '\\').TrimStart('\\'); }

        public static Manifest Parse(string text)
        {
            var m = new Manifest();
            foreach (var line in text.Split('\n'))
            {
                string l = line.TrimEnd('\r');
                if (l.Length < 66 || l[64] != ' ') continue;
                string rel = l.Substring(64).TrimStart(' ', '*');
                m.Files[Norm(rel)] = l.Substring(0, 64).ToLowerInvariant();
            }
            return m;
        }

        public string Text()
        {
            var sb = new StringBuilder();
            foreach (var kv in Files.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.Append(kv.Value).Append("  ").Append(kv.Key.Replace('\\', '/')).Append('\n');
            return sb.ToString();
        }
    }

    public class Installed
    {
        public string Version = "";    // "1.0", or "" when the launcher cannot tell (a build of your own)
        public string Tag = "";        // "v1.0.0"
        public Manifest Files;         // null when unknown
    }

    public class Release
    {
        public string Tag, Name, Notes, ZipName, ZipUrl, SumsUrl, Page;
        public long ZipBytes;
        public DateTime Published;
        public string Version { get { return Updates.VersionOf(Tag); } }
    }

    public class FileState
    {
        public string Path;
        public string Problem;   // "missing", "damaged", "changed by you"
        public bool Editable;
    }

    public static class Updates
    {
        public const string Repo = "vidy2701/Nanonium";
        static readonly string[] EditableExt = { ".ps1", ".ini", ".cmd", ".txt", ".md" };
        static readonly string[] PlayerFiles = { "options.ini", "controls.ini", "game-dir.txt" };   // never written by an update

        public static bool Editable(string rel) { return EditableExt.Contains(Path.GetExtension(rel).ToLowerInvariant()); }

        public static string Sha(string file)
        {
            using (var sha = SHA256.Create())
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
        }

        static string Sha(Stream s)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        static Manifest Builtin(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) return null;
                using (var r = new StreamReader(s)) return Manifest.Parse(r.ReadToEnd());
            }
        }

        // "v1.2.0" -> "1.2"; "v1.2.3" -> "1.2.3".
        public static string VersionOf(string tag)
        {
            var parts = (tag ?? "").TrimStart('v', 'V').Split('.').Where(p => p.Length > 0).ToList();
            while (parts.Count > 2 && parts[parts.Count - 1] == "0") parts.RemoveAt(parts.Count - 1);
            return string.Join(".", parts);
        }

        static Version Parse(string v)
        {
            var parts = VersionOf(v).Split('.').Select(p => { int n; int.TryParse(new string(p.TakeWhile(char.IsDigit).ToArray()), out n); return n; }).ToList();
            while (parts.Count < 3) parts.Add(0);
            return new Version(parts[0], parts[1], parts[2]);
        }

        public static bool Newer(string tag, string than) { return than.Length == 0 || Parse(tag) > Parse(than); }

        public static Installed Find(Install i)
        {
            var r = new Installed();
            var d = Ini.Read(i.InstalledIni);
            string v;
            if (d.TryGetValue("version", out v)) r.Version = v;
            if (d.TryGetValue("tag", out v)) r.Tag = v;
            if (r.Version.Length > 0 && File.Exists(i.InstalledManifest)) { r.Files = Manifest.Parse(File.ReadAllText(i.InstalledManifest)); return r; }
            // No record: 1.0 as released, if its exe is the one in bin.
            var one = Builtin("nanonium-1.0.sha256");
            string exe;
            if (one != null && File.Exists(i.Exe) && one.Files.TryGetValue(@"bin\larp-nanonium.exe", out exe) && Sha(i.Exe) == exe)
            {
                r.Version = "1.0"; r.Tag = "v1.0.0"; r.Files = one;
            }
            return r;
        }

        static void Record(Install i, string version, string tag, Manifest m)
        {
            Directory.CreateDirectory(i.State);
            Ini.Write(i.InstalledIni, new Dictionary<string, string> { { "version", version }, { "tag", tag }, { "when", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) } },
                "The Nanonium release in this folder, written by the launcher when it installs one.");
            File.WriteAllText(i.InstalledManifest, m.Text(), new UTF8Encoding(false));
        }

        // Each listed file that is missing or not as released. The launcher itself is left out (it may be newer).
        public static List<FileState> CheckFiles(Install i, Installed inst, Action<int, int> progress)
        {
            var l = new List<FileState>();
            if (inst.Files == null) return l;
            int n = 0, total = inst.Files.Files.Count;
            foreach (var kv in inst.Files.Files)
            {
                if (progress != null) progress(++n, total);
                if (kv.Key.EndsWith("Nanonium Launcher.exe", StringComparison.OrdinalIgnoreCase)) continue;
                if (PlayerFiles.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)) continue;
                string f = Path.Combine(i.Root, kv.Key);
                bool editable = Editable(kv.Key);
                if (!File.Exists(f)) l.Add(new FileState { Path = kv.Key, Problem = "missing", Editable = editable });
                else if (Sha(f) != kv.Value) l.Add(new FileState { Path = kv.Key, Problem = editable ? "changed by you" : "damaged", Editable = editable });
            }
            return l;
        }

        // ------------------------------------------------------------------ GitHub
        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2
            var w = new WebClient { Encoding = Encoding.UTF8 };
            w.Headers[HttpRequestHeader.UserAgent] = "Nanonium-Launcher";
            w.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
            return w;
        }

        static Release FromJson(Dictionary<string, object> j)
        {
            var r = new Release
            {
                Tag = j["tag_name"] as string ?? "",
                Name = j.ContainsKey("name") ? j["name"] as string ?? "" : "",
                Notes = j.ContainsKey("body") ? j["body"] as string ?? "" : "",
                Page = j.ContainsKey("html_url") ? j["html_url"] as string ?? "" : "",
            };
            DateTime.TryParse(j.ContainsKey("published_at") ? j["published_at"] as string ?? "" : "", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out r.Published);
            var assets = j.ContainsKey("assets") ? j["assets"] as object[] : null;
            if (assets != null)
                foreach (Dictionary<string, object> a in assets.OfType<Dictionary<string, object>>())
                {
                    string name = a["name"] as string ?? "", url = a["browser_download_url"] as string ?? "";
                    if (name.StartsWith("Nanonium-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        r.ZipName = name; r.ZipUrl = url;
                        r.ZipBytes = Convert.ToInt64(a["size"], CultureInfo.InvariantCulture);
                    }
                    else if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) r.SumsUrl = url;
                }
            return r;
        }

        static Release Get(string path)
        {
            using (var w = Client())
            {
                string json = w.DownloadString("https://api.github.com/repos/" + Repo + "/" + path);
                return FromJson((Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json));
            }
        }

        public static Task<Release> Latest() { return Task.Run(() => Get("releases/latest")); }
        public static Task<Release> ByTag(string tag) { return Task.Run(() => Get("releases/tags/" + tag)); }

        // The release zip in launcher\downloads, checked against SHA256SUMS.txt. An earlier download that checks out is reused.
        public static async Task<string> Download(Install i, Release r, Action<long, long> progress)
        {
            if (string.IsNullOrEmpty(r.ZipUrl) || string.IsNullOrEmpty(r.SumsUrl)) throw new Exception("the release has no zip or no SHA256SUMS.txt");
            Directory.CreateDirectory(i.Downloads);
            string sums;
            using (var w = Client()) sums = await w.DownloadStringTaskAsync(r.SumsUrl);
            string want = sums.Split('\n').Select(l => l.Trim()).Where(l => l.EndsWith(r.ZipName, StringComparison.OrdinalIgnoreCase)).Select(l => l.Substring(0, Math.Min(64, l.Length)).ToLowerInvariant()).FirstOrDefault();
            if (want == null || want.Length != 64) throw new Exception("SHA256SUMS.txt does not list " + r.ZipName);
            string zip = Path.Combine(i.Downloads, r.ZipName);
            if (File.Exists(zip) && await Task.Run(() => Sha(zip)) == want) return zip;
            string part = zip + ".part";
            using (var w = Client())
            {
                w.DownloadProgressChanged += (s, e) => { if (progress != null) progress(e.BytesReceived, e.TotalBytesToReceive > 0 ? e.TotalBytesToReceive : r.ZipBytes); };
                await w.DownloadFileTaskAsync(new Uri(r.ZipUrl), part);
            }
            string got = await Task.Run(() => Sha(part));
            if (got != want) { File.Delete(part); throw new Exception("the download does not match its SHA-256 (got " + got.Substring(0, 12) + "…, want " + want.Substring(0, 12) + "…). Nothing was installed."); }
            if (File.Exists(zip)) File.Delete(zip);
            File.Move(part, zip);
            return zip;
        }

        // ------------------------------------------------------------------ installing
        public class Result
        {
            public string From, To;
            public List<string> KeptYours = new List<string>();
            public int Written;
            public bool LauncherReplaced;
        }

        // The zip's top folder ("Nanonium-1.1/"), if every entry sits in one.
        static string Prefix(ZipArchive z)
        {
            var first = z.Entries.Select(e => e.FullName).FirstOrDefault(n => n.Contains('/'));
            if (first == null) return "";
            string p = first.Substring(0, first.IndexOf('/') + 1);
            return z.Entries.All(e => e.FullName.StartsWith(p, StringComparison.Ordinal)) ? p : "";
        }

        static Manifest ZipManifest(ZipArchive z, string prefix)
        {
            var listed = z.GetEntry(prefix + "files.sha256");
            if (listed != null) using (var r = new StreamReader(listed.Open())) return Manifest.Parse(r.ReadToEnd());
            var m = new Manifest();
            foreach (var e in z.Entries.Where(e => e.Name.Length > 0))
                using (var s = e.Open()) m.Files[Manifest.Norm(e.FullName.Substring(prefix.Length))] = Sha(s);
            return m;
        }

        public static Result InstallRelease(Install i, string zipPath, Release r, Action<string> say)
        {
            var res = new Result();
            var inst = Find(i);
            res.From = inst.Version.Length > 0 ? inst.Version : "your build";
            res.To = r.Version;
            string prev = i.Previous;
            if (Directory.Exists(prev)) Directory.Delete(prev, true);
            Directory.CreateDirectory(prev);
            var added = new List<string>();
            string self = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            using (var z = ZipFile.OpenRead(zipPath))
            {
                string prefix = Prefix(z);
                var m = ZipManifest(z, prefix);
                var entries = z.Entries.Where(e => e.Name.Length > 0 && !e.FullName.EndsWith("files.sha256", StringComparison.OrdinalIgnoreCase)).ToList();
                int n = 0;
                foreach (var e in entries)
                {
                    string rel = Manifest.Norm(e.FullName.Substring(prefix.Length));
                    if (rel.Contains("..")) continue;
                    if (say != null && (++n % 20 == 0)) say("Installing " + r.Version + ": " + n + " of " + entries.Count + " files");
                    string target = Path.Combine(i.Root, rel);
                    bool exists = File.Exists(target);
                    if (exists && PlayerFiles.Contains(rel, StringComparer.OrdinalIgnoreCase)) continue;
                    string newSha;
                    using (var s = e.Open()) newSha = Sha(s);
                    string want;
                    if (m.Files.TryGetValue(rel, out want) && want != newSha) throw new Exception(rel + " in the zip does not match the release's file list. Nothing more was installed; Go back restores what was replaced.");
                    if (exists)
                    {
                        string cur = Sha(target);
                        if (cur == newSha) continue;
                        // A script or .ini of the player's: changed since its release (or no record of the release at all).
                        string pristine = null;
                        bool yours = Editable(rel) && (inst.Files == null || (inst.Files.Files.TryGetValue(rel, out pristine) && pristine != cur));
                        if (yours)
                        {
                            e.ExtractToFile(target + ".new", true);
                            res.KeptYours.Add(rel);
                            continue;
                        }
                        string keep = Path.Combine(prev, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(keep));
                        File.Copy(target, keep, true);
                        if (string.Equals(Path.GetFullPath(target), self, StringComparison.OrdinalIgnoreCase))
                        {
                            // The running launcher: Windows lets it be renamed, not overwritten.
                            string old = target + ".old";
                            if (File.Exists(old)) File.Delete(old);
                            File.Move(target, old);
                            res.LauncherReplaced = true;
                        }
                    }
                    else added.Add(rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    e.ExtractToFile(target, true);
                    res.Written++;
                }
                // Files of the old release that the new one no longer ships (a shader pack it dropped, say) would
                // keep loading if left behind: they go into previous too, so Go back brings them back.
                var removed = new List<string>();
                if (inst.Files != null)
                    foreach (var rel in inst.Files.Files.Keys.Where(k => !m.Files.ContainsKey(k)).ToList())
                    {
                        string target = Path.Combine(i.Root, rel);
                        if (!File.Exists(target) || PlayerFiles.Contains(rel, StringComparer.OrdinalIgnoreCase)) continue;
                        if (Editable(rel) && Sha(target) != inst.Files.Files[rel]) continue;   // changed by the player: left alone
                        string keep = Path.Combine(prev, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(keep));
                        if (File.Exists(keep)) File.Delete(keep);
                        File.Move(target, keep);
                        removed.Add(rel);
                    }
                File.WriteAllLines(Path.Combine(prev, "removed.txt"), removed);
                Ini.Write(Path.Combine(prev, "previous.ini"), new Dictionary<string, string> { { "version", inst.Version }, { "tag", inst.Tag }, { "replaced_by", r.Version } },
                    "The files the last update replaced, for Go back.");
                File.WriteAllLines(Path.Combine(prev, "added.txt"), added);
                if (inst.Files != null) File.WriteAllText(Path.Combine(prev, "installed.sha256"), inst.Files.Text());
                Record(i, r.Version, r.Tag, m);
            }
            return res;
        }

        public static string PreviousVersion(Install i)
        {
            var d = Ini.Read(Path.Combine(i.Previous, "previous.ini"));
            string v;
            if (!d.ContainsKey("replaced_by")) return null;
            return d.TryGetValue("version", out v) && v.Length > 0 ? v : "your build before";
        }

        // Swaps the files of the last update with the ones it replaced, so it can be undone the same way.
        public static string GoBack(Install i)
        {
            string prev = i.Previous;
            var meta = Ini.Read(Path.Combine(prev, "previous.ini"));
            if (!meta.ContainsKey("replaced_by")) throw new Exception("there is no earlier version kept");
            var cur = Find(i);
            string swap = prev + ".swap";
            if (Directory.Exists(swap)) Directory.Delete(swap, true);
            Directory.CreateDirectory(swap);
            string self = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            var skip = new[] { "previous.ini", "added.txt", "removed.txt", "installed.sha256" };
            foreach (var f in Directory.GetFiles(prev, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(prev.Length).TrimStart('\\');
                if (skip.Contains(rel, StringComparer.OrdinalIgnoreCase)) continue;
                string target = Path.Combine(i.Root, rel);
                if (File.Exists(target))
                {
                    string keep = Path.Combine(swap, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(keep));
                    File.Copy(target, keep, true);
                    if (string.Equals(Path.GetFullPath(target), self, StringComparison.OrdinalIgnoreCase))
                    {
                        string old = target + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(target, old);
                    }
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(f, target, true);
            }
            // Files the update added go into the swap, so going forward again puts them back.
            string addedList = Path.Combine(prev, "added.txt");
            if (File.Exists(addedList))
                foreach (var rel in File.ReadAllLines(addedList).Where(x => x.Length > 0))
                {
                    string target = Path.Combine(i.Root, rel);
                    if (!File.Exists(target)) continue;
                    string keep = Path.Combine(swap, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(keep));
                    File.Move(target, keep);
                }
            string backTo = meta.ContainsKey("version") ? meta["version"] : "";
            string backTag = meta.ContainsKey("tag") ? meta["tag"] : "";
            Ini.Write(Path.Combine(swap, "previous.ini"), new Dictionary<string, string> { { "version", cur.Version }, { "tag", cur.Tag }, { "replaced_by", backTo } }, "The files the last change of version replaced, for Go back.");
            // What the update removed is back now; going forward again takes it out again.
            string removedList = Path.Combine(prev, "removed.txt");
            File.WriteAllLines(Path.Combine(swap, "added.txt"), File.Exists(removedList) ? File.ReadAllLines(removedList).Where(x => x.Length > 0) : new string[0]);
            if (cur.Files != null) File.WriteAllText(Path.Combine(swap, "installed.sha256"), cur.Files.Text());
            string oldManifest = Path.Combine(prev, "installed.sha256");
            if (backTo.Length > 0 && File.Exists(oldManifest)) Record(i, backTo, backTag, Manifest.Parse(File.ReadAllText(oldManifest)));
            else { if (File.Exists(i.InstalledIni)) File.Delete(i.InstalledIni); if (File.Exists(i.InstalledManifest)) File.Delete(i.InstalledManifest); }
            Directory.Delete(prev, true);
            Directory.Move(swap, prev);
            return backTo.Length > 0 ? backTo : "your build before";
        }

        // Puts back the release's own copy of each damaged or missing file, from that release's zip.
        public static int Repair(Install i, string zipPath, IEnumerable<FileState> bad)
        {
            int n = 0;
            var inst = Find(i);
            using (var z = ZipFile.OpenRead(zipPath))
            {
                string prefix = Prefix(z);
                foreach (var b in bad.Where(x => !x.Editable || x.Problem == "missing"))
                {
                    var e = z.GetEntry(prefix + b.Path.Replace('\\', '/'));
                    if (e == null) continue;
                    string sha;
                    using (var s = e.Open()) sha = Sha(s);
                    string want;
                    if (inst.Files == null || !inst.Files.Files.TryGetValue(b.Path, out want) || want != sha) continue;
                    string target = Path.Combine(i.Root, b.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    e.ExtractToFile(target, true);
                    n++;
                }
            }
            return n;
        }
    }
}
