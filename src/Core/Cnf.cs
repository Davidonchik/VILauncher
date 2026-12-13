// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace VILauncher.Core
{
    /// <summary>
    /// CNF ("larp"), the other engine the launcher runs the game on: the community fork at
    /// github.com/gamingwithhomie/larp, by its releases (a ready "Larp" folder in a zip: FULL the
    /// first time, UPDATE after that). Its folder is the launcher's own (cnf\ beside the Darner
    /// builds), laid out as the zip has it, so its own configure.cmd / series-s.cmd work in it too.
    /// Its settings are four files the launcher shows as one page: data\7952987A\settings.ini (the
    /// game's and the layer's, the same as its F10 menu writes), options.ini (what series-*.cmd
    /// start it with), controls.ini (mouse and keyboard) and vi-launcher.ini (the launcher's own
    /// choices for a start: console, controls, prompts).
    /// </summary>
    public static class Cnf
    {
        public const string Repo = "gamingwithhomie/larp";
        public const string TitleId = "7952987A";

        public static string Home => Path.Combine(Updater.DataDir, "cnf");
        public static string Bin => Path.Combine(Home, "bin");
        public static string Exe => Path.Combine(Bin, "larp.exe");
        public static string DataDir => Path.Combine(Home, "data");
        /// <summary>The cache: the shaders' translations, DirectStorage's and the images; our own.</summary>
        public static string CacheDir => Path.Combine(Home, "cache");

        /// <summary>The compiled pipelines: CNF-Larp's (the folder its own series-*.cmd and Americas
        /// Launcher use) where it has a list of them, so what was compiled there is not compiled
        /// again here (and the other way); else our cache's. Only these are shared: a larp of
        /// another version empties a DirectStorage cache it did not make.</summary>
        public static string PipelineDir => SharedPipelines ?? Path.Combine(CacheDir, "pipelines");

        /// <summary>%LOCALAPPDATA%\CNF-Larp\cache\pipelines when it has a pipeline list; else null.</summary>
        public static string SharedPipelines
        {
            get
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CNF-Larp", "cache", "pipelines");
                return File.Exists(Path.Combine(dir, "created-pipelines.bin")) ? dir : null;
            }
        }
        public static string LogDir => Path.Combine(Home, "logs");
        public static string TitleData => Path.Combine(DataDir, TitleId);
        public static string SettingsIni => Path.Combine(TitleData, "settings.ini");
        public static string OptionsIni => Path.Combine(Home, "options.ini");
        public static string ControlsIni => Path.Combine(Home, "controls.ini");
        public static string LauncherIni => Path.Combine(Home, "vi-launcher.ini");
        // ------------------------------------------------------------------ Darner on larp's code

        /// <summary>Darner from v2026.12.08.01 on is larp's code under Darner's names: darner.exe run
        /// "game" --execute, DARNER_ for LARP_, the same settings.ini. Its settings page and its start
        /// are CNF's, with Darner's program and folders. The window sets these for the engine picked;
        /// installing and building CNF go by CNF's own folders whatever they are.</summary>
        public static bool ForDarner { get; set; }
        public static string DarnerExe { get; set; } = "";
        static string P => ForDarner ? "DARNER_" : "LARP_";
        /// <summary>Where the F1 menu's mark and words are written for a start.</summary>
        public static string MenuFiles => UseHome;
        static string UseHome => ForDarner ? GameSettings.DarnerHome : Home;
        public static string UseDataDir => ForDarner ? GameSettings.DarnerData : DataDir;
        static string UseTitleData => Path.Combine(UseDataDir, TitleId);
        public static string UseSettingsIni => Path.Combine(UseTitleData, "settings.ini");
        static string UseOptionsIni => Path.Combine(UseHome, "options.ini");
        static string UseControlsIni => Path.Combine(UseHome, "controls.ini");
        static string UseLauncherIni => Path.Combine(UseHome, "vi-launcher.ini");
        public static string UseLogDir => Path.Combine(UseHome, "logs");
        /// <summary>The example controls.ini: the zip's for CNF; for Darner its source's (built here).</summary>
        static string UseExample => ForDarner ? Path.Combine(Updater.BuildDir, "docs", "controls.example.ini") : Path.Combine(Home, "controls.example.ini");

        static string VersionFile => Path.Combine(Home, "vi-launcher-release.txt");

        /// <summary>larp.exe and the replacement shaders it cannot start without.</summary>
        public static bool Installed => File.Exists(Exe) && Directory.Exists(Path.Combine(Bin, "shader-replace"));

        /// <summary>The release installed (the launcher writes its tag on each install).</summary>
        public static BuildInfo InstalledInfo()
        {
            var info = new BuildInfo();
            if (!File.Exists(Exe)) return info;
            try
            {
                var tag = File.Exists(VersionFile) ? File.ReadAllText(VersionFile).Trim() : "";
                if (IsTag(tag)) { info.Tag = info.Name = tag; info.Ours = true; }
            }
            catch { }
            return info;
        }

        // ------------------------------------------------------------------ releases

        static readonly Regex TagRx = new Regex(@"^v(\d+)\.(\d+)\.(\d+)(?:\.(\d+))?$");
        public static bool IsTag(string tag) => tag != null && TagRx.IsMatch(tag);

        /// <summary>Newer than (above 0), the same as or older than: v1.1.11 &gt; v1.1.9.</summary>
        public static int Compare(string a, string b)
        {
            var ma = TagRx.Match(a ?? "");
            var mb = TagRx.Match(b ?? "");
            if (!ma.Success || !mb.Success) return ma.Success ? 1 : mb.Success ? -1 : 0;
            for (int i = 1; i <= 4; i++)
            {
                long x = ma.Groups[i].Success ? long.Parse(ma.Groups[i].Value) : 0;
                long y = mb.Groups[i].Success ? long.Parse(mb.Groups[i].Value) : 0;
                if (x != y) return x.CompareTo(y);
            }
            return 0;
        }

        /// <summary>The newest stable release (GitHub leaves pre-releases such as the AMD test
        /// line out of releases/latest) with its Windows NVIDIA zips, or null offline.</summary>
        public static async Task<Release> Latest()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("VI-Launcher");
                    http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                    var json = await http.GetStringAsync("https://api.github.com/repos/" + Repo + "/releases/latest").ConfigureAwait(false);
                    var root = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json);
                    var r = new Release { Tag = Convert.ToString(root["tag_name"]) };
                    if (root.TryGetValue("published_at", out var p) && DateTime.TryParse(Convert.ToString(p), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var when)) r.Published = when;
                    if (root.TryGetValue("assets", out var a) && a is object[] assets)
                        foreach (Dictionary<string, object> asset in assets)
                        {
                            var name = Convert.ToString(asset["name"]);
                            var url = Convert.ToString(asset["browser_download_url"]);
                            var size = asset.TryGetValue("size", out var s) ? Convert.ToInt64(s) : 0;
                            var digest = asset.TryGetValue("digest", out var d) ? Convert.ToString(d) ?? "" : "";
                            var sha = digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest.Substring(7) : "";
                            // "-windows-nvidia-FULL.zip" up to v1.1.x, "-windows-FULL.zip" from v1.2.4 on
                            // (the AMD and Linux zips have "-amd-" and "-linux-" there: not these).
                            if (Regex.IsMatch(name, @"-windows(-nvidia)?-FULL\.zip$", RegexOptions.IgnoreCase)) { r.FullUrl = url; r.FullSha = sha; r.FullSize = size; }
                            else if (Regex.IsMatch(name, @"-windows(-nvidia)?-UPDATE\.zip$", RegexOptions.IgnoreCase)) { r.UpdateUrl = url; r.UpdateSha = sha; r.UpdateSize = size; }
                        }
                    return IsTag(r.Tag) && r.FullUrl != null ? r : null;
                }
            }
            catch { return null; }
        }

        // ------------------------------------------------------------------ installing

        /// <summary>The release put in place: its FULL zip the first time (or when the folder lost
        /// its shaders), its UPDATE zip over the folder after that. Downloaded beside the folder,
        /// checked against the SHA-256 GitHub gives for it, unpacked over the folder: the saves
        /// (data\), the shader cache (cache\), options.ini and controls.ini stay as they are. The
        /// first install brings the newest saves of Darner or an older Larp folder along (copied:
        /// the originals stay). Lines to <paramref name="say"/>: "STEP x", "PCT n", "LOG text",
        /// "ERR x". True when it is in place.</summary>
        public static async Task<bool> Install(Release r, string gameExe, Action<string> say, CancellationToken stop)
        {
            var full = !Installed || string.IsNullOrEmpty(r.UpdateUrl);
            var url = full ? r.FullUrl : r.UpdateUrl;
            var sha = full ? r.FullSha : r.UpdateSha;
            var size = full ? r.FullSize : r.UpdateSize;
            var downloads = Path.Combine(Updater.DataDir, "cnf-downloads");
            var zip = Path.Combine(downloads, Path.GetFileName(new Uri(url).LocalPath));
            try
            {
                Directory.CreateDirectory(downloads);
                // A zip already here from an earlier try, whole and as GitHub says: not again.
                if (!(File.Exists(zip) && sha.Length > 0 && Sha256(zip).Equals(sha, StringComparison.OrdinalIgnoreCase)))
                {
                    say("STEP cnfdownload");
                    if (!await Download(url, zip, size, say, stop).ConfigureAwait(false)) { say("ERR cnfdownload"); return false; }
                    if (sha.Length > 0 && !Sha256(zip).Equals(sha, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(zip); } catch { }
                        say("ERR cnfcheck");
                        return false;
                    }
                }
                say("STEP cnfunpack");
                var first = !File.Exists(Exe);
                await Task.Run(() => Unpack(zip, say), stop).ConfigureAwait(false);
                if (!File.Exists(Exe)) { say("ERR cnfunpack"); return false; }
                File.WriteAllText(VersionFile, r.Tag + "\r\n");
                if (!string.IsNullOrEmpty(gameExe)) WriteGameDir(gameExe);
                if (first)
                {
                    var from = MigrateSaves();
                    if (from != null) say("LOG saves: " + from);
                }
                // Older zips of it are of no more use.
                foreach (var old in Directory.GetFiles(downloads, "*.zip"))
                    if (!string.Equals(old, zip, StringComparison.OrdinalIgnoreCase)) try { File.Delete(old); } catch { }
                return true;
            }
            catch (OperationCanceledException) { return false; }
            catch (Exception e) { say("LOG " + e.Message); say("ERR cnfunpack"); return false; }
        }

        static async Task<bool> Download(string url, string to, long size, Action<string> say, CancellationToken stop)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("VI-Launcher");
                using (var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode) { say("LOG HTTP " + (int)resp.StatusCode); return false; }
                    var total = resp.Content.Headers.ContentLength ?? size;
                    using (var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var dst = File.Create(to + ".part"))
                    {
                        var buf = new byte[1 << 16];
                        long got = 0;
                        int n, shown = -1;
                        while ((n = await src.ReadAsync(buf, 0, buf.Length, stop).ConfigureAwait(false)) > 0)
                        {
                            await dst.WriteAsync(buf, 0, n, stop).ConfigureAwait(false);
                            got += n;
                            var pct = total > 0 ? (int)(got * 100 / total) : 0;
                            if (pct != shown) { shown = pct; say("PCT " + pct + " " + (got >> 20) + " " + (total >> 20)); }
                        }
                    }
                }
            }
            if (File.Exists(to)) File.Delete(to);
            File.Move(to + ".part", to);
            return true;
        }

        static string Sha256(string file)
        {
            using (var s = File.OpenRead(file))
            using (var h = SHA256.Create())
                return string.Concat(h.ComputeHash(s).Select(b => b.ToString("x2")));
        }

        /// <summary>The zip's Larp\ folder over <see cref="Home"/>. The player's own files that
        /// a FULL zip also brings (options.ini, controls.ini) are not written over.</summary>
        static void Unpack(string zip, Action<string> say)
        {
            Directory.CreateDirectory(Home);
            var home = Path.GetFullPath(Home).TrimEnd('\\') + "\\";
            using (var archive = ZipFile.OpenRead(zip))
                foreach (var e in archive.Entries)
                {
                    var name = e.FullName.Replace('/', '\\');
                    if (!name.StartsWith("Larp\\", StringComparison.OrdinalIgnoreCase)) continue;
                    var rest = name.Substring(5);
                    if (rest.Length == 0) continue;
                    var target = Path.GetFullPath(Path.Combine(Home, rest));
                    if (!target.StartsWith(home, StringComparison.OrdinalIgnoreCase)) continue;   // nothing outside the folder
                    if (name.EndsWith("\\")) { Directory.CreateDirectory(target); continue; }
                    var top = rest.Split('\\')[0];
                    if (top.Equals("data", StringComparison.OrdinalIgnoreCase) || top.Equals("cache", StringComparison.OrdinalIgnoreCase)) continue;
                    if ((rest.Equals("options.ini", StringComparison.OrdinalIgnoreCase) || rest.Equals("controls.ini", StringComparison.OrdinalIgnoreCase)) && File.Exists(target)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    e.ExtractToFile(target + ".new", true);
                    if (File.Exists(target)) File.Delete(target);
                    File.Move(target + ".new", target);
                }
        }

        /// <summary>game-dir.txt, as configure.cmd writes it: the package's own series-*.cmd read it.</summary>
        public static void WriteGameDir(string gameExe)
        {
            try
            {
                var dir = Path.GetDirectoryName(gameExe);
                if (Directory.Exists(Home) && !string.IsNullOrEmpty(dir))
                    File.WriteAllText(Path.Combine(Home, "game-dir.txt"), dir + "\r\n", new UTF8Encoding(false));
            }
            catch { }
        }

        /// <summary>The saves of the engine played last, into the new folder: both saves\ and
        /// storage\ (the game sees an empty profile with one of them alone). Only while this
        /// folder has none. The folder they came from, or null.</summary>
        public static string MigrateSaves()
        {
            try
            {
                var mine = Path.Combine(TitleData, "saves");
                if (Directory.Exists(mine) && Directory.EnumerateFiles(mine, "*", SearchOption.AllDirectories).Any()) return null;
                var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var places = new[]
                {
                    Path.Combine(local, "CNF-Larp", "data", TitleId),
                    Path.Combine(GameSettings.Home, "data", TitleId),
                    Path.Combine(local, "darner", "data", TitleId),
                    Path.Combine(local, "victory", "data", TitleId),
                };
                string best = null;
                var newest = DateTime.MinValue;
                foreach (var p in places.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var saves = Path.Combine(p, "saves");
                    if (!Directory.Exists(saves)) continue;
                    var files = Directory.EnumerateFiles(saves, "*", SearchOption.AllDirectories).ToList();
                    if (files.Count == 0) continue;
                    var when = files.Max(File.GetLastWriteTimeUtc);
                    if (when > newest) { newest = when; best = p; }
                }
                if (best == null) return null;
                foreach (var part in new[] { "saves", "storage" })
                    CopyTree(Path.Combine(best, part), Path.Combine(TitleData, part));
                return best;
            }
            catch { return null; }
        }

        static void CopyTree(string from, string to)
        {
            if (!Directory.Exists(from)) return;
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
            foreach (var d in Directory.GetDirectories(from)) CopyTree(d, Path.Combine(to, Path.GetFileName(d)));
        }

        // ------------------------------------------------------------------ pipelines made elsewhere

        /// <summary>One folder of compiled pipelines for both larps: an older one (Americas
        /// Launcher's) keeps them in pipelines\blobs, this one in
        /// pipelines\blobs-windows-v1-&lt;adapter&gt;-&lt;driver&gt;-plain (made by its first run here), with
        /// the same names and format. That folder's own files go into blobs (one copy of each: a
        /// duplicate is deleted) and the folder becomes a junction to blobs, so each larp reads
        /// what the other made and nothing is kept twice. A blob of another driver the host refuses
        /// and larp makes that pipeline anew. The count of blobs this larp now sees from the other.</summary>
        public static int AdoptLegacyBlobs() => AdoptLegacyBlobs(PipelineDir);

        public static int AdoptLegacyBlobs(string pipelines)
        {
            var got = 0;
            try
            {
                var legacy = Path.Combine(pipelines, "blobs");
                if (!Directory.Exists(legacy) || IsJunction(legacy)) return 0;
                var targets = Directory.GetDirectories(pipelines, "blobs-windows-v1-*-plain").Where(t => !IsJunction(t)).ToList();
                if (targets.Count == 0) return 0;
                // Junctions made here at all? Else nothing is moved: this larp keeps its own folder.
                var probe = Path.Combine(pipelines, "vi-launcher-junction-probe");
                if (Directory.Exists(probe)) Directory.Delete(probe);
                Junction(probe, legacy);
                var can = IsJunction(probe);
                if (Directory.Exists(probe)) Directory.Delete(probe);
                if (!can) return 0;
                foreach (var target in targets)
                {
                    foreach (var sub in Directory.GetDirectories(target))
                    {
                        var to = Path.Combine(legacy, Path.GetFileName(sub));
                        Directory.CreateDirectory(to);
                        foreach (var file in Directory.GetFiles(sub))
                        {
                            var dest = Path.Combine(to, Path.GetFileName(file));
                            if (Path.GetFileName(file).Contains(".") || File.Exists(dest)) File.Delete(file);
                            else File.Move(file, dest);   // the same volume: no copy
                        }
                    }
                    var before = Directory.EnumerateFiles(legacy, "*", SearchOption.AllDirectories).Count();
                    Directory.Delete(target, true);
                    Junction(target, legacy);
                    if (!IsJunction(target)) Directory.CreateDirectory(target);
                    else got += before;
                }
            }
            catch { }
            return got;
        }

        static void Junction(string link, string to)
        {
            using (var mk = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + to + "\"") { UseShellExecute = false, CreateNoWindow = true }))
                mk.WaitForExit(15000);
        }

        static bool IsJunction(string dir) =>
            Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0;

        // ------------------------------------------------------------------ our menu on it

        const string SourceUrl = "https://github.com/gamingwithhomie/larp.git";
        static string SourceDir => Path.Combine(Updater.DataDir, "cnf-source");
        static string BuildDir => Path.Combine(Updater.DataDir, "cnf-build");
        static string TargetDir => Path.Combine(Updater.DataDir, "cnf-target");
        static string MenuFile => Path.Combine(Home, "vi-launcher-menu.txt");
        /// <summary>"tag patch-hash" of a release our patch did not go onto: not tried again until
        /// a launcher with another patch (or another release) comes.</summary>
        static string MenuFailedFile => Path.Combine(Home, "vi-launcher-menu-failed.txt");
        /// <summary>larp.exe as the release brought it: run when ours could not be built.</summary>
        static string StockExe => Path.Combine(Bin, "larp-release.exe");

        /// <summary>Whether the larp.exe at <paramref name="exe"/> is one we built: it carries our
        /// menu's words ("vi.save_restart", in its locales); the release's does not.</summary>
        static bool HasOurMenuInside(string exe)
        {
            try
            {
                var bytes = File.ReadAllBytes(exe);
                var word = Encoding.ASCII.GetBytes("vi.save_restart");
                for (int i = 0, last = bytes.Length - word.Length; i <= last; i++)
                {
                    if (bytes[i] != word[0]) continue;
                    int j = 1;
                    while (j < word.Length && bytes[i + j] == word[j]) j++;
                    if (j == word.Length) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>The release's larp.exe has our F1 menu, built here for that release from the
        /// patch this launcher carries (a new patch is built again).</summary>
        public static bool HasMenu(string tag)
        {
            try { return File.Exists(Exe) && File.Exists(MenuFile) && File.ReadAllText(MenuFile).Trim() == MenuMark(tag); }
            catch { return false; }
        }

        /// <summary>Our patch did not go onto this release (with this launcher's patch): the
        /// release's own menu stays, and no Update is offered for it.</summary>
        public static bool MenuFailed(string tag)
        {
            try { return File.Exists(MenuFailedFile) && File.ReadAllText(MenuFailedFile).Trim() == MenuMark(tag); }
            catch { return false; }
        }

        /// <summary>"tag patch-hash": what vi-launcher-menu.txt says of the build.</summary>
        static string MenuMark(string tag)
        {
            using (var h = SHA256.Create())
                return tag + " " + string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes(Updater.Resource("larp-vi-ui.patch"))).Take(8).Select(b => b.ToString("x2")));
        }

        /// <summary>larp at <paramref name="tag"/> from its source with our F1 menu
        /// (patches\larp\vi-ui.patch), its larp.exe put in place of the release's. Lines to
        /// <paramref name="say"/> as Updater.BuildOurs says them. True when it is in place.</summary>
        public static async Task<bool> BuildMenu(string tag, Action<string> say, CancellationToken stop)
        {
            var git = Tools.Git();
            var cargo = Tools.Cargo();
            if (git == null || cargo == null) { say("ERR tools"); return false; }
            try
            {
                if (!File.Exists(Path.Combine(SourceDir, ".git", "HEAD")))
                {
                    say("STEP cnfclone");
                    Updater.TryDelete(SourceDir);
                    Directory.CreateDirectory(Updater.DataDir);
                    if (await Updater.Run(git, new[] { "clone", "--filter=blob:none", "--no-checkout", SourceUrl, SourceDir }, Updater.DataDir, null, say, stop) != 0) { say("ERR cnfclone"); return false; }
                }
                say("STEP cnffetch");
                if (await Updater.Run(git, new[] { "-C", SourceDir, "fetch", "--tags", "--force", SourceUrl }, SourceDir, null, say, stop) != 0) { say("ERR cnfclone"); return false; }

                say("STEP checkout");
                if (!File.Exists(Path.Combine(BuildDir, ".git")))
                {
                    Updater.TryDelete(BuildDir);
                    await Updater.Run(git, new[] { "-C", SourceDir, "worktree", "prune" }, SourceDir, null, say, stop);
                    if (await Updater.Run(git, new[] { "-C", SourceDir, "worktree", "add", "--detach", "--force", BuildDir, tag }, SourceDir, null, say, stop) != 0) { say("ERR checkout"); return false; }
                }
                else
                {
                    await Updater.Run(git, new[] { "-C", BuildDir, "reset", "--hard", "--quiet" }, BuildDir, null, say, stop);
                    await Updater.Run(git, new[] { "-C", BuildDir, "clean", "-fdq" }, BuildDir, null, say, stop);
                    if (await Updater.Run(git, new[] { "-C", BuildDir, "checkout", "--detach", "--force", tag }, BuildDir, null, say, stop) != 0) { say("ERR checkout"); return false; }
                }

                say("STEP cnfpatch");
                var text = Updater.Resource("larp-vi-ui.patch");
                var patchBase = Updater.Resource("larp-vi-ui-base.txt").Trim();
                var patch = Path.Combine(Path.GetTempPath(), "larp-vi-ui.patch");
                File.WriteAllText(patch, text, new UTF8Encoding(false));
                // A partial clone: the base release's files are fetched for the three-way apply.
                foreach (var file in Regex.Matches(text, @"^diff --git a/(\S+) b/", RegexOptions.Multiline).Cast<Match>().Select(m => m.Groups[1].Value).Distinct())
                    await Updater.Run(git, new[] { "-C", BuildDir, "cat-file", "-e", patchBase + ":" + file }, BuildDir, null, _ => { }, stop);
                if (await Updater.Run(git, new[] { "-C", BuildDir, "apply", "--3way", "--whitespace=nowarn", patch }, BuildDir, null, say, stop) != 0)
                {
                    try { File.WriteAllText(MenuFailedFile, MenuMark(tag) + "\r\n"); } catch { }
                    say("ERR cnfmenu");
                    return false;
                }
                await Updater.Run(git, new[] { "-C", BuildDir, "reset", "--quiet" }, BuildDir, null, say, stop);

                say("STEP build");
                var rustup = Proc.Which("rustup.exe", @"%USERPROFILE%\.cargo\bin\rustup.exe");
                if (rustup != null) await Updater.Run(rustup, new[] { "toolchain", "install" }, BuildDir, null, say, stop);
                var env = new Dictionary<string, string> { ["CARGO_TARGET_DIR"] = TargetDir };
                // The parts out of how many, and the last step, as Darner's build says them.
                var told = await Updater.Progress(cargo, "larp", BuildDir, env, say, stop);
                if (await Updater.Run(cargo, new[] { "build", "--release", "--locked", "-p", "larp", "--message-format", "json-render-diagnostics" }, BuildDir, env, told, stop, ProcessPriorityClass.BelowNormal) != 0)
                {
                    say("ERR build");
                    return false;
                }
                var built = Path.Combine(TargetDir, "release", "larp.exe");
                if (!File.Exists(built)) { say("ERR build"); return false; }
                // The release's own kept once, beside it; ours in its place.
                // Told by the exe itself, not by MenuFile: with that file gone, ours would be kept
                // as the release's and the release's own lost.
                if (!HasOurMenuInside(Exe)) File.Copy(Exe, StockExe, true);
                File.Copy(built, Exe + ".new", true);
                File.Delete(Exe);
                File.Move(Exe + ".new", Exe);
                File.WriteAllText(MenuFile, MenuMark(tag) + "\r\n");
                try { File.Delete(MenuFailedFile); } catch { }
                return true;
            }
            catch (OperationCanceledException) { return false; }
            catch (Exception e) { say("LOG " + e.Message); say("ERR build"); return false; }
        }

        // ------------------------------------------------------------------ starting it

        /// <summary>What bin\launch.ps1 does, without PowerShell: larp.exe run "game" --execute, with
        /// the folder's cache, data and libraries, the console picked, the stream budget, and the
        /// game's intro skipped unless asked for.</summary>
        public static ProcessStartInfo StartInfo(string gameExe, Dictionary<string, string> values)
        {
            string V(string key, string fallback) => values.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : fallback;
            EnsureControls();
            var args = new List<string> { "run", gameExe, "--execute" };
            if (V("vil:console", "series-x") == "series-s") args.AddRange(new[] { "--console", "series-s" });
            var budget = V("opt:stream_budget", "default");
            if (Regex.IsMatch(budget, @"^[1-9][0-9]{0,6}$")) args.AddRange(new[] { "--stream-budget", budget });
            args.Add("--");
            if (V("vil:intro", "0") != "1") args.Add("-skipToIIS");
            var psi = new ProcessStartInfo(ForDarner ? DarnerExe : Exe, string.Join(" ", args.Select(Proc.Quote)))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = UseHome,
            };
            var env = psi.EnvironmentVariables;
            if (ForDarner)
            {
                // Darner keeps its own folders (%LOCALAPPDATA%\darner, or those picked in its F1 or set
                // in Windows: kept), fetches NVIDIA's files there itself and carries its shaders.
                env[P + "CONTROLS_INI"] = UseControlsIni;
                foreach (var k in new[] { "FRAME_RATE", "DS_TRIGGERS", "PROMPTS", "TRAINER", "PERF_OVERLAY", "LANGUAGE", "CONTROLS", "HDR", "MFG_UNLOCKER" })
                    env.Remove(P + k);
                foreach (var k in env.Keys.Cast<string>().Where(k => k.StartsWith(P + "VI_", StringComparison.OrdinalIgnoreCase)).ToList()) env.Remove(k);
            }
            else
            {
                // Only these switches: none taken over from the launcher's own environment.
                foreach (var k in env.Keys.Cast<string>().Where(k => k.StartsWith(P, StringComparison.OrdinalIgnoreCase)).ToList())
                    env.Remove(k);
                env[P + "CACHE_DIR"] = CacheDir;
                env[P + "PIPELINE_CACHE_DIR"] = PipelineDir;
                env[P + "DATA_DIR"] = DataDir;
                env[P + "DLSS_PATH"] = Path.Combine(Bin, "dlss");
                env[P + "FSR_PATH"] = Path.Combine(Bin, "fsr");
                foreach (var d in new[] { CacheDir, PipelineDir, DataDir }) Directory.CreateDirectory(d);
            }
            env[P + "FRAME_RATE"] = V("opt:frame_rate", "60");
            env[P + "DS_TRIGGERS"] = "1";
            env[P + "PROMPTS"] = V("vil:prompts", "auto");
            env[P + "TRAINER"] = "1";
            // The performance panel (frame rate, frame times, VRAM) from the start; F9 hides it.
            env[P + "PERF_OVERLAY"] = "1";
            env["NO_COLOR"] = "1";
            // Our F1 menu: "Save and restart" ends larp with 75, the launcher starts it again.
            env[P + "VI_RESTART_EXIT"] = "1";
            // The F1 menu as Darner's was: the launcher's mark, and its words for the rows.
            var icon = CnfMenuWords.IconFile();
            if (icon.Length > 0) env[P + "VI_ICON"] = icon;
            var words = CnfMenuWords.Write(Loc.I.Lang == "ru");
            if (words.Length > 0) env[P + "VI_WORDS"] = words;
            // The game's window: the launcher's mark and the title without FPS digits.
            env[P + "VI_WINDOW_ICON"] = Icon.File();
            env[P + "VI_WINDOW_TITLE"] = "GTA VI";
            // The menu in the launcher's language, unless one is picked in settings.ini.
            if (V("opt:language", "default") == "default") env[P + "LANGUAGE"] = Loc.I.Lang == "ru" ? "ru" : "en";
            var controls = V("vil:controls", "auto");
            if (controls != "auto") env[P + "CONTROLS"] = controls;
            if (V("vil:hdr", "0") == "1") env[P + "HDR"] = "1";
            if (V("vil:mfg_unlocker", "0") == "1") env[P + "MFG_UNLOCKER"] = "1";
            Directory.CreateDirectory(UseLogDir);
            return psi;
        }

        // ------------------------------------------------------------------ settings

        /// <summary>The settings.ini larp writes with its defaults when there is none (made from
        /// its own text at v1.1.11): written by the launcher when a setting is changed before the
        /// first start, so the file has every option with its explanation from the start.</summary>
        static string Template()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("larp-settings.ini"))
            using (var r = new StreamReader(s, new UTF8Encoding(false)))
                return r.ReadToEnd();
        }

        /// <summary>A launcher option: its key in vi-launcher.ini, the default.</summary>
        static readonly (string Key, string Default)[] LauncherKeys =
        {
            ("console", "series-x"), ("controls", "auto"), ("prompts", "auto"), ("intro", "0"), ("hdr", "0"), ("mfg_unlocker", "0"),
        };
        static readonly (string Key, string Default)[] OptionKeys = { ("frame_rate", "60"), ("stream_budget", "default") };
        static readonly (string Key, string Default)[] ControlKeys =
        {
            ("sensitivity", "1.0"), ("invert_y", "0"), ("wheel_invert", "0"), ("vehicle_auto_center", "1"), ("keyboard_driving", "1"),
        };

        /// <summary>larp's own controls.ini defaults have the mouse buttons as gas and brake;
        /// the launcher writes the example with keyboard driving on (W and S), as Darner has it,
        /// when the file is not there yet. It is the title's file from then on.</summary>
        static void EnsureControls()
        {
            try
            {
                var example = UseExample;
                if (File.Exists(UseControlsIni) || !File.Exists(example)) return;
                var text = File.ReadAllText(example);
                text = Regex.Replace(text, @"(?m)^keyboard_driving\s*=\s*0\s*$", "keyboard_driving = 1");
                File.WriteAllText(UseControlsIni, text, new UTF8Encoding(false));
            }
            catch { }
        }

        /// <summary>Every value the page shows, by its name there: <c>larp:key</c> (settings.ini),
        /// <c>opt:key</c> (options.ini), <c>ctl:key</c> (controls.ini), <c>vil:key</c> (vi-launcher.ini).
        /// A key a file does not have is its default.</summary>
        public static Dictionary<string, string> Read()
        {
            var map = new Dictionary<string, string>();
            string text = null;
            try { if (File.Exists(UseSettingsIni)) text = File.ReadAllText(UseSettingsIni); } catch { }
            foreach (var (key, value) in Entries(text ?? Template()))
                // A value the same as what `default` means is shown as that one row.
                map["larp:" + key] = DefaultMeans.TryGetValue(key, out var d) && d.Same != null && string.Equals(value, d.Same, StringComparison.OrdinalIgnoreCase) ? "default" : value;
            void Simple(string prefix, string file, (string Key, string Default)[] keys)
            {
                string body = null;
                try { if (File.Exists(file)) body = File.ReadAllText(file); } catch { }
                var have = Entries(body ?? "").GroupBy(e => e.Key.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.Last().Value);
                foreach (var (k, d) in keys) map[prefix + k] = have.TryGetValue(k, out var v) && v.Length > 0 ? v.ToLowerInvariant() : d;
            }
            Simple("opt:", UseOptionsIni, OptionKeys);
            Simple("ctl:", UseControlsIni, ControlKeys);
            Simple("vil:", UseLauncherIni, LauncherKeys);
            // controls.ini writes "1.0" and the like: shown as the nearest of the steps.
            if (map.TryGetValue("ctl:sensitivity", out var sens) && double.TryParse(sens, NumberStyles.Float, CultureInfo.InvariantCulture, out var sv))
                map["ctl:sensitivity"] = Sensitivities.OrderBy(x => Math.Abs(double.Parse(x, CultureInfo.InvariantCulture) - sv)).First();
            return map;
        }

        static readonly string[] Sensitivities = { "0.25", "0.5", "0.75", "1.0", "1.25", "1.5", "2.0", "2.5", "3.0", "4.0" };

        /// <summary>The <c>key = value</c> lines of an ini, in order (an inline comment left out).</summary>
        static IEnumerable<(string Key, string Value)> Entries(string text)
        {
            foreach (var raw in text.TrimStart('﻿').Split('\n'))
            {
                var t = raw.Trim();
                if (t.Length == 0 || t[0] == ';' || t[0] == '#' || t[0] == '[') continue;
                var eq = t.IndexOf('=');
                if (eq <= 0) continue;
                var value = t.Substring(eq + 1);
                var cut = value.IndexOfAny(new[] { ';', '#' });
                if (cut >= 0) value = value.Substring(0, cut);
                yield return (t.Substring(0, eq).Trim(), value.Trim());
            }
        }

        /// <summary>Sets the values (null: back to the default) in their files, each line in place
        /// with every comment kept; a file not there yet is made (settings.ini from larp's own
        /// text, controls.ini from the package's example, so its keys are all there to see).</summary>
        public static void Write(IDictionary<string, string> changes)
        {
            foreach (var group in changes.GroupBy(kv => kv.Key.Substring(0, kv.Key.IndexOf(':') + 1)))
            {
                string file, seed;
                (string Key, string Default)[] defaults = null;
                switch (group.Key)
                {
                    case "larp:":
                        file = UseSettingsIni; seed = Template(); break;
                    case "opt:":
                        file = UseOptionsIni; seed = ""; defaults = OptionKeys; break;
                    case "ctl:":
                        file = UseControlsIni;
                        var example = UseExample;
                        seed = File.Exists(example) ? File.ReadAllText(example) : "";
                        defaults = ControlKeys; break;
                    case "vil:":
                        file = UseLauncherIni;
                        seed = "; VI-Launcher's choices for starting the game on CNF (larp). The launcher writes them.\r\n";
                        defaults = LauncherKeys; break;
                    default: continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                var text = File.Exists(file) ? File.ReadAllText(file) : seed;
                var lines = text.TrimStart('﻿').Replace("\r\n", "\n").Split('\n').ToList();
                if (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);
                foreach (var kv in group)
                {
                    var key = kv.Key.Substring(group.Key.Length);
                    var value = kv.Value ?? (group.Key == "larp:" ? "default" : defaults?.FirstOrDefault(d => d.Key == key).Default ?? "");
                    var at = lines.FindIndex(l =>
                    {
                        var t = l.Trim();
                        if (t.Length == 0 || t[0] == ';' || t[0] == '#' || t[0] == '[') return false;
                        var eq = t.IndexOf('=');
                        return eq > 0 && t.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase);
                    });
                    var line = key + " = " + value;
                    if (at >= 0) lines[at] = line;
                    else lines.Add(line);
                }
                var tmp = file + ".launcher.tmp";
                File.WriteAllText(tmp, string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(false));
                for (int tries = 0; ; tries++)
                    try
                    {
                        if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
                        break;
                    }
                    catch when (tries < 5) { Thread.Sleep(60); }
            }
        }

        /// <summary>Back to the defaults: settings.ini's options to `default`, the other files' keys
        /// to theirs (key bindings in controls.ini stay).</summary>
        public static Dictionary<string, string> Defaults(IEnumerable<string> vars) => vars.ToDictionary(v => v, v => (string)null);

        // ------------------------------------------------------------------ the page

        /// <summary>The page of settings: the rows the launcher knows by name, and every option of
        /// settings.ini as larp describes it (its "Values:" line), its names in Russian where the
        /// launcher has them.</summary>
        public static MenuCatalog Catalog()
        {
            var c = new MenuCatalog();
            // As the F1 menu has them: picture, display, controls, system; then the game's own
            // graphics settings larp has not tested, by what they change.
            const string Untested = "The game's own settings: larp has not tested them, so some may change nothing or look wrong. \"As in the game\" is the game's choice, shown in brackets after the first start.";
            const string UntestedRu = "Собственные настройки игры: larp их не проверял, часть может ничего не менять или выглядеть неправильно. «Как в игре» — выбор самой игры, после первого запуска он виден в скобках.";
            c.Tabs.Add(new MenuTab { Id = TabPicture, En = "Picture", Ru = "Картинка" });
            c.Tabs.Add(new MenuTab { Id = TabDisplay, En = "Display", Ru = "Экран" });
            c.Tabs.Add(new MenuTab { Id = TabControls, En = "Controls", Ru = "Управление" });
            c.Tabs.Add(new MenuTab { Id = TabSystem, En = "System", Ru = "Система" });
            c.Tabs.Add(new MenuTab { Id = TabShadows, En = "Shadows and light", Ru = "Тени и свет", NoteEn = Untested, NoteRu = UntestedRu });
            c.Tabs.Add(new MenuTab { Id = TabDetail, En = "Textures and detail", Ru = "Текстуры и детали", NoteEn = Untested, NoteRu = UntestedRu });
            c.Tabs.Add(new MenuTab { Id = TabEffects, En = "Water and effects", Ru = "Вода и эффекты", NoteEn = Untested, NoteRu = UntestedRu });
            c.Tabs.Add(new MenuTab { Id = TabOther, En = "Other graphics", Ru = "Прочая графика", NoteEn = Untested, NoteRu = UntestedRu });
            var title = TitleValues();

            // System: what a launch is made with.
            Add(c, TabSystem, "vil:console", "Console", "Консоль", false,
                V("series-x", "Series X (more detail)", "Series X (больше деталей)"), V("series-s", "Series S (faster)", "Series S (быстрее)"));
            Add(c, TabDisplay, "opt:frame_rate", "Frame-rate cap", "Ограничение кадров", false, V("30", "30"), V("40", "40"), V("60", "60"),
                // larp's own menu stops at 60; LARP_FRAME_RATE takes 1 to 1000. The game was made for 30/60:
                // above that its clock steps finer than it was tested with.
                V("90", "90 (experimental)", "90 (экспериментально)"), V("120", "120 (experimental)", "120 (экспериментально)"),
                V("144", "144 (experimental)", "144 (экспериментально)"), V("240", "240 (experimental)", "240 (экспериментально)"),
                V("540", "540 (experimental)", "540 (экспериментально)"));
            Add(c, TabSystem, "opt:stream_budget", "Video memory for textures", "Видеопамять под текстуры", false,
                new[] { V("default", "The game's own", "Как в игре") }.Concat(new[] { "1500", "2000", "2500", "3000", "3500", "4000", "5000" }.Select(n => V(n, n + " MB", n + " МБ"))).ToArray());
            Add(c, TabSystem, "vil:intro", "Intro videos", "Заставки при запуске", true, V("0", "Off", "Выкл"), V("1", "On", "Вкл"));
            Add(c, TabDisplay, "vil:hdr", "HDR10", "HDR10", true, V("0", "Off", "Выкл"), V("1", "On", "Вкл"));
            Add(c, TabPicture, "vil:mfg_unlocker", "MFG Unlocker (frame generation on RTX 30)", "MFG Unlocker (генерация кадров на RTX 30)", true, V("0", "Off", "Выкл"), V("1", "On", "Вкл"));

            // Controls.
            const int Controls = TabControls;
            Add(c, Controls, "vil:controls", "Mouse and keyboard", "Мышь и клавиатура", false,
                V("auto", "Auto (pad when one is in)", "Авто (геймпад, если подключён)"), V("mnk", "Always", "Всегда"), V("pad", "Off (gamepad only)", "Выкл (только геймпад)"));
            Add(c, Controls, "vil:prompts", "Button prompts", "Подсказки кнопок", false,
                V("auto", "Auto", "Авто"), V("keys", "Keyboard keys", "Клавиши клавиатуры"), V("xbox", "Xbox"), V("playstation", "PlayStation"));
            Add(c, Controls, "ctl:sensitivity", "Mouse sensitivity", "Чувствительность мыши", false, Sensitivities.Select(s => V(s, s)).ToArray());
            Add(c, Controls, "ctl:invert_y", "Invert mouse Y", "Инверсия мыши по вертикали", true, V("0", "Off", "Выкл"), V("1", "On", "Вкл"));
            Add(c, Controls, "ctl:wheel_invert", "Invert the wheel", "Инверсия колёсика", true, V("0", "Off", "Выкл"), V("1", "On", "Вкл"));
            Add(c, Controls, "ctl:vehicle_auto_center", "Vehicle camera centres itself", "Камера в машине возвращается за спину", true, V("0", "Off", "Выкл"), V("1", "On", "Вкл"));
            Add(c, Controls, "ctl:keyboard_driving", "Keyboard driving (W gas, S brake)", "Езда с клавиатуры (W газ, S тормоз)", true, V("0", "Off", "Выкл"), V("1", "On", "Вкл"));

            // settings.ini, as larp describes it.
            string section = null, label = null, valuesLine = null;
            foreach (var raw in Template().Replace("\r\n", "\n").Split('\n').Concat(ReadSettingsLines()))
            {
                var t = raw.Trim();
                if (t.StartsWith("[") && t.EndsWith("]")) { section = t.Trim('[', ']'); label = valuesLine = null; continue; }
                if (t.StartsWith("; Values:")) { valuesLine = t.Substring(9).Trim(); continue; }
                if (t.StartsWith("; ") && label == null && !t.StartsWith("; Values")) { label = t.Substring(2); continue; }
                if (t.Length == 0) { label = valuesLine = null; continue; }
                if (t.StartsWith(";")) continue;
                var eq = t.IndexOf('=');
                if (eq <= 0 || valuesLine == null || label == null) { label = valuesLine = null; continue; }
                var key = t.Substring(0, eq).Trim();
                var tab = section == "picture" ? (DisplayKeys.Contains(key) ? TabDisplay : TabPicture) : section == "untested" ? UntestedTab(key) : -1;
                if (tab >= 0 && !Hidden.Contains(key) && !c.Items.Any(i => i.Var == "larp:" + key))
                {
                    var values = ParseValues(valuesLine);
                    if (values.Count > 1)
                    {
                        var name = label.Split(new[] { ". " }, 2, StringSplitOptions.None)[0].TrimEnd('.');
                        var m = new MenuSetting { Var = "larp:" + key, Tab = tab, En = name, Ru = RuNames.TryGetValue(key, out var ru) ? ru : name, Live = true };
                        DefaultMeans.TryGetValue(key, out var meant);
                        // `default` takes the place of the value it equals, in larp's order.
                        if (meant.Same != null && values.Contains(meant.Same) && values.Remove("default"))
                            values[values.IndexOf(meant.Same)] = "default";
                        // The game's own value, as larp read it at its last start: "As in the game (High)".
                        var game = meant.Same == null && meant.En == null && title.TryGetValue(key, out var tv) ? tv : null;
                        foreach (var v in values)
                            m.Values.Add(v == "default"
                                ? new MenuValue
                                {
                                    Value = v,
                                    En = meant.En ?? (meant.Same != null ? ValueEn(meant.Same) : game != null ? "As in the game (" + ValueEn(game) + ")" : "As in the game"),
                                    Ru = meant.Ru ?? (meant.Same != null ? ValueRu(meant.Same) : game != null ? "Как в игре (" + ValueRu(game) + ")" : "Как в игре"),
                                }
                                : new MenuValue { Value = v, En = ValueEn(v), Ru = ValueRu(v) });
                        c.Items.Add(m);
                    }
                }
                label = valuesLine = null;
            }
            return c;
        }

        const int TabPicture = 0, TabDisplay = 1, TabControls = 2, TabSystem = 3, TabShadows = 4, TabDetail = 5, TabEffects = 6, TabOther = 7;

        /// <summary>settings.ini's [picture] options that go under Display, as in the F1 menu.</summary>
        static readonly HashSet<string> DisplayKeys = new HashSet<string>
        {
            "resolution", "sync_interval", "hud_placement", "hud_scale", "first_person", "gamma", "exposure",
        };

        /// <summary>The untested game settings' tab, by what the key names (as larp's own menu sorts them).</summary>
        static int UntestedTab(string key)
        {
            if (key.Contains("shadow") || key.StartsWith("rt_") || key.Contains("lighting") || key.Contains("illumination")) return TabShadows;
            if (key.Contains("water") || key.Contains("volumetric") || key.Contains("particle") || key.Contains("reflection")
                || key.Contains("mirror") || key.Contains("subsurface") || key.Contains("hair")) return TabEffects;
            if (key.Contains("texture") || key.Contains("lod") || key.Contains("mip") || key.Contains("tree") || key.Contains("grass")
                || key.Contains("decal") || key.Contains("pom") || key.Contains("tessellation") || key.Contains("bvh") || key.Contains("detail")) return TabDetail;
            return TabOther;
        }

        /// <summary>The game's own values beside settings.ini (vi-title-values.ini, which our larp
        /// writes when the game applies its settings): key to larp's value text.</summary>
        static Dictionary<string, string> TitleValues()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var file = Path.Combine(UseTitleData, "vi-title-values.ini");
                if (File.Exists(file))
                    foreach (var (k, v) in Entries(File.ReadAllText(file))) if (v.Length > 0) map[k] = v;
            }
            catch { }
            return map;
        }

        /// <summary>The installed settings.ini too: a newer larp may have options the launcher's copy of its text has not.</summary>
        static IEnumerable<string> ReadSettingsLines()
        {
            try { return File.Exists(UseSettingsIni) ? File.ReadAllText(UseSettingsIni).Replace("\r\n", "\n").Split('\n') : new string[0]; }
            catch { return new string[0]; }
        }

        /// <summary>Not on the page: the frame-rate cap is options.ini's (it wins, as series-*.cmd
        /// pass it), the language has no Russian, the folder is a path.</summary>
        static readonly HashSet<string> Hidden = new HashSet<string> { "frame_rate", "language", "pipeline_cache_dir" };

        static MenuValue V(string value, string en, string ru = null) => new MenuValue { Value = value, En = en, Ru = ru ?? en };

        static void Add(MenuCatalog c, int tab, string var, string en, string ru, bool toggle, params MenuValue[] values)
        {
            var m = new MenuSetting { Var = var, Tab = tab, En = en, Ru = ru, IsToggle = toggle, Live = false };
            m.Values.AddRange(values);
            c.Items.Add(m);
        }

        /// <summary>"default, off, 0.1, …" or "default, 0 to 30": the values, `default` first.</summary>
        static List<string> ParseValues(string line)
        {
            var cut = line.IndexOf(". ", StringComparison.Ordinal);
            var list = (cut >= 0 ? line.Substring(0, cut) : line.TrimEnd('.'));
            var values = new List<string>();
            foreach (var part in list.Split(','))
            {
                var p = part.Trim();
                var m = Regex.Match(p, @"^(-?\d+) to (-?\d+)$");
                if (m.Success)
                {
                    int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value);
                    for (int i = a; i <= b && values.Count < 64; i++) values.Add(i.ToString(CultureInfo.InvariantCulture));
                }
                else if (p.StartsWith("default")) { if (!values.Contains("default")) values.Insert(0, "default"); }
                else if (p.Length > 0 && !p.Contains("path")) values.Add(p);
            }
            return values;
        }

        internal static readonly Dictionary<string, (string En, string Ru)> ValueNames = new Dictionary<string, (string, string)>
        {
            ["default"] = ("As in the game", "Как в игре"),
            ["off"] = ("Off", "Выкл"),
            ["on"] = ("On", "Вкл"),
            ["boost"] = ("On + Boost", "Вкл + Boost"),
            ["low"] = ("Low", "Низкое"),
            ["medium"] = ("Medium", "Среднее"),
            ["high"] = ("High", "Высокое"),
            ["ultra"] = ("Ultra", "Ультра"),
            ["dlss"] = ("DLSS", "DLSS"),
            ["fsr"] = ("FSR", "FSR"),
            ["dittosr"] = ("DittoSR", "DittoSR"),
            ["ditto"] = ("DittoSR", "DittoSR"),
            ["mvfg"] = ("MVFG", "MVFG"),
            ["native"] = ("Native (DLAA)", "Родное (DLAA)"),
            ["ultra quality"] = ("Ultra quality", "Ультра качество"),
            ["quality"] = ("Quality", "Качество"),
            ["balanced"] = ("Balanced", "Баланс"),
            ["performance"] = ("Performance", "Производительность"),
            ["ultra performance"] = ("Ultra performance", "Макс. производительность"),
            ["full"] = ("Full", "Полная"),
            ["1 level down"] = ("1 level down", "На 1 уровень ниже"),
            ["2 levels down"] = ("2 levels down", "На 2 уровня ниже"),
            ["centered"] = ("Centred", "По центру"),
            ["screen edges"] = ("Screen edges", "По краям экрана"),
        };

        /// <summary>What settings.ini's `default` is, read in larp's code (settings.rs `ours`, dlss.rs
        /// `ask_upscaler`) and its notes: Same, the value it equals (shown in its place, that value's own
        /// row left out); else a label of its own. A key not here is the game's own value, unknown to us.</summary>
        static readonly Dictionary<string, (string Same, string En, string Ru)> DefaultMeans = new Dictionary<string, (string, string, string)>
        {
            ["resolution"] = ("1920x1080", null, null),
            ["upscaler"] = (null, "Auto (DLSS, else FSR)", "Авто (DLSS, иначе FSR)"),
            ["upscaler_mode"] = ("performance", null, null),
            ["upscaler_sharpening"] = ("off", null, null),
            ["hud_placement"] = ("centered", null, null),
            ["hud_scale"] = ("100%", null, null),
            ["exposure"] = ("0.0", null, null),
            ["frame_generation"] = ("off", null, null),
            ["frame_generator"] = (null, "Auto (DLSS, else FSR)", "Авто (DLSS, иначе FSR)"),
            ["reflex"] = ("on", null, null),
            ["texture_detail"] = ("full", null, null),
            ["nvapi_cvv"] = ("off", null, null),
            ["first_person"] = ("off", null, null),
            ["scaling_mode"] = ("2/3", null, null),
            ["taa"] = (null, "Auto (off with upscaler)", "Авто (выкл с апскейлером)"),
            ["motion_blur_limit"] = ("16", null, null),
            ["motion_blur_scale"] = ("1", null, null),
            ["gamma"] = ("15", null, null),
        };

        static string ValueEn(string v) => ValueNames.TryGetValue(v, out var n) ? n.En : v;
        static string ValueRu(string v) => ValueNames.TryGetValue(v, out var n) ? n.Ru : v;

        static readonly Dictionary<string, string> RuNames = new Dictionary<string, string>
        {
            ["resolution"] = "Разрешение",
            ["upscaler"] = "Апскейлер",
            ["upscaler_mode"] = "Режим апскейлера",
            ["upscaler_sharpening"] = "Резкость апскейлера",
            ["hud_placement"] = "Положение радара (ультраширокие)",
            ["hud_scale"] = "Размер радара",
            ["exposure"] = "Экспозиция (EV)",
            ["frame_generation"] = "Генерация кадров",
            ["frame_generator"] = "Чем генерировать кадры",
            ["reflex"] = "NVIDIA Reflex",
            ["texture_detail"] = "Детализация текстур",
            ["nvapi_cvv"] = "NVAPI CPU-Visible VRAM",
            ["first_person"] = "Вид от первого лица",
            ["scaling_mode"] = "Масштаб рендера (игры)",
            ["taa"] = "Временное сглаживание (TAA)",
            ["motion_blur"] = "Размытие в движении",
            ["motion_blur_limit"] = "Предел размытия",
            ["motion_blur_scale"] = "Сила размытия",
            ["gamma"] = "Гамма",
            ["sync_interval"] = "Интервал синхронизации",
            ["desired_fps"] = "Желаемые кадры в секунду",
            ["directional_shadow_quality"] = "Тени от солнца",
            ["global_illumination_quality"] = "Глобальное освещение",
            ["graphics_quality_preset"] = "Общий пресет графики",
            ["lighting_quality"] = "Освещение",
            ["local_shadow_quality"] = "Тени от ламп",
            ["mirror_quality"] = "Зеркала",
            ["particle_quality"] = "Частицы",
            ["reflection_quality"] = "Отражения",
            ["subsurface_scatter_quality"] = "Подповерхностное рассеивание",
            ["tessellation"] = "Тесселяция",
            ["texture_quality"] = "Качество текстур",
            ["volumetrics_quality"] = "Объёмные эффекты",
            ["water_quality"] = "Вода",
            ["async_compute_enabled"] = "Асинхронные вычисления",
            ["bvh_quality"] = "Качество BVH (трассировка)",
            ["damage_models_enabled"] = "Модели повреждений",
            ["decal_quality"] = "Декали",
            ["grass_lod"] = "Дальность травы",
            ["hair_simulation_quality"] = "Симуляция волос",
            ["lod_scale"] = "Дальность детализации (LOD)",
            ["texture_streaming_quality"] = "Подгрузка текстур",
            ["ped_max_texture_quality"] = "Текстуры людей",
            ["pom_quality"] = "Рельеф поверхностей (POM)",
            ["rt_directional_shadows"] = "RT-тени от солнца",
            ["rt_local_shadows"] = "RT-тени от ламп",
            ["shadow_soft_shadows"] = "Мягкие тени",
            ["shadow_grass_shadows"] = "Тени травы",
            ["shadow_long_shadows"] = "Длинные тени",
            ["shadow_particle_shadows"] = "Тени частиц",
            ["sharpen_intensity"] = "Резкость (игры)",
            ["tree_quality"] = "Деревья",
            ["vehicle_max_texture_quality"] = "Текстуры машин",
            ["volumetrics_lighting_quality"] = "Объёмный свет",
            ["water_reflection_ssr"] = "Отражения в воде (SSR)",
            ["weapon_max_texture_quality"] = "Текстуры оружия",
            ["vrs_enabled"] = "Переменная частота затенения (VRS)",
            ["manual_mip_bias"] = "Сдвиг MIP-уровней",
        };
    }
}
