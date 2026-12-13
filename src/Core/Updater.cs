// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace VILauncher.Core
{
    /// <summary>A release of Darner (once VIctory-NVIDIA) in its repository on git.gtahub.st.</summary>
    public sealed class Release
    {
        public string Tag;
        public string ExeUrl;
        public DateTime Published;
        /// <summary>CNF's zips (<see cref="Cnf"/>): the whole folder, and the update over one.</summary>
        public string FullUrl, FullSha = "", UpdateUrl, UpdateSha = "";
        public long FullSize, UpdateSize;
    }

    /// <summary>What a victory.exe is: the release it was built from, and whether it carries
    /// VI-Launcher's interface (built as <c>tag-vi</c>).</summary>
    public sealed class BuildInfo
    {
        public string Name = "";
        public string Tag = "";
        public bool Ours;
        public bool Known => Tag.Length > 0;
    }

    /// <summary>
    /// Darner (once VIctory-NVIDIA) by its releases only: the newest release's tag from git.gtahub.st (where the
    /// project is after its GitHub, Codeberg and codefloe repositories went, 2026-12-03), and that release
    /// built with VI-Launcher's interface (the patch in <c>patches\victory-nvidia</c>, carried in
    /// the exe) from a clone of its source, so the game's menu, window and restarts stay ours;
    /// else the release's own victory.exe.
    /// </summary>
    public static class Updater
    {
        /// <summary>The project on git.gtahub.st since its codefloe repository was gone (2026-12-03;
        /// on GitHub, Codeberg and codefloe before that): VIctory-NVIDIA until v2026.12.01.01-test, Darner
        /// from v2026.12.01.02. A clone of any of its names and places is the same project
        /// (<see cref="IsClone"/>).</summary>
        public const string Repo = "TrustNo1/Darner";
        static readonly string[] OldRepos = { "TrustNo1-Coder/Darner", "TrustNo1-Coder/VIctory-NVIDIA", "TrustNo1--Darner" };

        /// <summary>Where the releases and the source are asked for, in turn (host, repository):
        /// the author's repository on git.gtahub.st (Forgejo), with its own releases since
        /// v2026.12.03.01. A codefloe mirror there stood in until then and is no longer asked.</summary>
        static readonly string[][] Sources =
        {
            new[] { "https://git.gtahub.st/", Repo },
        };

        /// <summary>The source the last answer came from (<see cref="Latest"/>); the first before one.</summary>
        static string[] answered = Sources[0];
        static bool known;
        public static string Host => answered[0];
        public static string RepoUrl => answered[0] + answered[1] + ".git";

        /// <summary>The program a checkout builds: Darner's (apps\darner) or, before the rename,
        /// VIctory's (apps\victory).</summary>
        static string Program(string checkout) => Directory.Exists(Path.Combine(checkout, "apps", "darner")) ? "darner" : "victory";

        /// <summary>The launcher's own folder for builds (<c>VI_LAUNCHER_DATA</c>: another, for tests).</summary>
        internal static string DataDir => Data;
        static string Data => Environment.GetEnvironmentVariable("VI_LAUNCHER_DATA")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VI-Launcher");
        /// <summary>Where a build goes when no program was picked: the launcher's own folder.</summary>
        public static string DefaultExe => Path.Combine(Data, "darner", "darner.exe");
        /// <summary>The checkout a release is built in, and Cargo's output (kept: the next build reuses it).</summary>
        public static string BuildDir => Path.Combine(Data, "victory-build");
        public static string TargetDir => Path.Combine(Data, "victory-target");
        /// <summary>A clone made here when the PC has none.</summary>
        public static string OwnSource => Path.Combine(Data, "victory-src");

        /// <summary>The release the patch was made against.</summary>
        public static string PatchBase => Resource("vi-ui-base.txt").Trim();

        internal static string Resource(string name)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var r = new StreamReader(s, new UTF8Encoding(false)))
                return r.ReadToEnd();
        }

        // ------------------------------------------------------------------ what is there

        /// <summary>The newest release (not a draft or pre-release), or null offline.</summary>
        public static async Task<Release> Latest()
        {
            foreach (var source in Sources)
            {
                var r = await LatestAt(source).ConfigureAwait(false);
                if (r == null) continue;
                answered = source;
                known = true;
                return r;
            }
            return null;
        }

        static async Task<Release> LatestAt(string[] source)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("VI-Launcher");
                    http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
                    // Forgejo's API: the same fields as GitHub's for a release.
                    var json = await http.GetStringAsync(source[0] + "api/v1/repos/" + source[1] + "/releases/latest").ConfigureAwait(false);
                    var root = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
                    var r = new Release { Tag = Convert.ToString(root["tag_name"]) };
                    if (root.TryGetValue("published_at", out var p) && DateTime.TryParse(Convert.ToString(p), out var when)) r.Published = when;
                    if (root.TryGetValue("assets", out var a) && a is object[] assets)
                        foreach (Dictionary<string, object> asset in assets)
                            if (Regex.IsMatch(Convert.ToString(asset["name"]), @"^(darner|victory)\.exe$", RegexOptions.IgnoreCase))
                                r.ExeUrl = Convert.ToString(asset["browser_download_url"]);
                    return IsTag(r.Tag) ? r : null;
                }
            }
            catch { return null; }
        }

        // A release's tag; `-test` for a test release (v2026.12.01.01-test, the first on Codeberg).
        static readonly Regex TagRx = new Regex(@"^v(\d{4})\.(\d{1,2})\.(\d{1,2})\.(\d+)(?:-test)?$");
        // In the file the name runs into the next text (no ends between strings): only the forms
        // a build takes, the tag then `-vi` (ours, in either case) or `-N` (N commits after it).
        static readonly Regex BuildRx = new Regex(@"v20\d\d\.\d{1,2}\.\d{1,2}\.\d{1,2}(?:-test)?(?:-[vV][iI]|-\d+)?", RegexOptions.CultureInvariant);

        public static bool IsTag(string tag) => tag != null && TagRx.IsMatch(tag);

        /// <summary>Newer than (above 0), the same as or older than: release tags by their numbers.</summary>
        public static int Compare(string a, string b)
        {
            var ma = TagRx.Match(a ?? "");
            var mb = TagRx.Match(b ?? "");
            if (!ma.Success || !mb.Success) return ma.Success ? 1 : mb.Success ? -1 : 0;
            for (int i = 1; i <= 4; i++)
            {
                var c = long.Parse(ma.Groups[i].Value).CompareTo(long.Parse(mb.Groups[i].Value));
                if (c != 0) return c;
            }
            return 0;
        }

        /// <summary>The build a victory.exe names in its F3 panel (it is in the file as text):
        /// <c>v2026.11.29.01</c> a release's own, <c>-vi</c> one with our interface, <c>-N</c> one
        /// built N commits after the release.</summary>
        public static BuildInfo BuildOf(string exe)
        {
            var info = new BuildInfo();
            try
            {
                if (!File.Exists(exe)) return info;
                var text = Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(exe));
                // The newest name in it is the build's (a message may name an older one).
                var best = BuildRx.Matches(text).Cast<Match>().Select(m => m.Value)
                    .OrderByDescending(v => v, Comparer<string>.Create((x, y) => Compare(TagOf(x), TagOf(y)) != 0 ? Compare(TagOf(x), TagOf(y)) : x.Length.CompareTo(y.Length)))
                    .FirstOrDefault();
                if (best == null) return info;
                info.Name = best;
                info.Tag = TagOf(best);
                info.Ours = best.EndsWith("-vi", StringComparison.OrdinalIgnoreCase);
            }
            catch { }
            return info;
        }

        /// <summary>The first Darner release on larp's code (no `play`, `menu-items` or `--set` any more:
        /// started as `darner run "game" --execute`, with settings.ini), which the launcher starts as it
        /// does CNF.</summary>
        public const string LarpBasedFrom = "v2026.12.08.01";

        static string larpBasedOf; static DateTime larpBasedAt; static bool larpBased;

        /// <summary>The Darner in <paramref name="exe"/> is on larp's code (by the release it names;
        /// read again only when the file changes).</summary>
        public static bool LarpBased(string exe)
        {
            try
            {
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return false;
                var at = File.GetLastWriteTimeUtc(exe);
                if (exe == larpBasedOf && at == larpBasedAt) return larpBased;
                var b = BuildOf(exe);
                larpBased = b.Known && Compare(b.Tag, LarpBasedFrom) >= 0;
                larpBasedOf = exe; larpBasedAt = at;
                return larpBased;
            }
            catch { return false; }
        }

        /// <summary>The release a build is of: its name without `-vi` or `-N` (a `-test` stays:
        /// it is part of that release's tag).</summary>
        static string TagOf(string build) => Regex.Replace(build, @"-(?:[vV][iI]|\d+)$", "");

        public static bool CanBuild(string source) =>
            Tools.Git() != null && Tools.Cargo() != null && IsSource(source);

        public static bool IsSource(string dir) =>
            !string.IsNullOrEmpty(dir)
            && (Directory.Exists(Path.Combine(dir, ".git")) || File.Exists(Path.Combine(dir, ".git")))
            && (File.Exists(Path.Combine(dir, "crates", "darner-gpu", "Cargo.toml")) || File.Exists(Path.Combine(dir, "crates", "victory-gpu", "Cargo.toml")));

        /// <summary>A clone of VIctory-NVIDIA on this PC: the one set, beside the folder of
        /// victory.exe, or the launcher's own.</summary>
        public static string FindSource(string set, string victoryExe)
        {
            if (IsSource(set)) return set;
            var places = new List<string>();
            try
            {
                var home = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(victoryExe)));
                if (home != null && Directory.Exists(home)) places.AddRange(Directory.GetDirectories(home));
            }
            catch { }
            places.Add(OwnSource);
            // VIctory-NVIDIA's own (not another project's with the same crates), a clone (not a
            // worktree of one), one named for it first.
            return places
                .Where(p => IsSource(p) && IsClone(p))
                .OrderBy(p => Path.GetFileName(p).IndexOf("darner", StringComparison.OrdinalIgnoreCase) < 0
                    && Path.GetFileName(p).IndexOf("victory-nvidia", StringComparison.OrdinalIgnoreCase) < 0)
                .FirstOrDefault() ?? "";
        }

        /// <summary>A clone of VIctory-NVIDIA itself: its own .git, fetching from its repository.</summary>
        static bool IsClone(string dir)
        {
            try
            {
                var config = Path.Combine(dir, ".git", "config");
                // Its paths on GitHub, on Codeberg, on codefloe and on the mirror.
                var text = File.Exists(config) ? File.ReadAllText(config) : "";
                return new[] { Repo }.Concat(OldRepos).Any(r => text.IndexOf(r, StringComparison.OrdinalIgnoreCase) >= 0);
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ building a release

        /// <summary>The worktree at <paramref name="dir"/> belongs to the clone at <paramref name="source"/>
        /// (its .git file says "gitdir: &lt;source&gt;/.git/worktrees/…").</summary>
        static bool WorktreeOf(string dir, string source)
        {
            try
            {
                var line = File.ReadAllText(Path.Combine(dir, ".git")).Trim();
                if (!line.StartsWith("gitdir:")) return false;
                var gitdir = Path.GetFullPath(line.Substring(7).Trim());
                var own = Path.GetFullPath(Path.Combine(source, ".git")).TrimEnd('\\') + "\\";
                return gitdir.StartsWith(own, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>Builds release <paramref name="tag"/> with our interface. Every step is
        /// told to <paramref name="say"/>; the built exe's path, or null with the reason said.</summary>
        public static async Task<string> BuildOurs(string source, string tag, Action<string> say, CancellationToken stop)
        {
            var git = Tools.Git();
            var cargo = Tools.Cargo();
            if (git == null || cargo == null) { say("ERR tools"); return null; }
            // Built before any check had an answer: the source that answers now.
            if (!known) await Latest();
            if (!IsSource(source))
            {
                say("STEP clone");
                Directory.CreateDirectory(Data);
                if (await Run(git, new[] { "clone", "--filter=blob:none", RepoUrl, OwnSource }, Data, null, say, stop) != 0) { say("ERR clone"); return null; }
                source = OwnSource;
            }
            say("STEP fetch");
            // A clone made from GitHub, Codeberg or codefloe fetches from the source that answered. Its origin is pointed there too:
            // a partial clone (ours: --filter=blob:none) gets the files it lacks from its origin,
            // and those are gone.
            if (source == OwnSource) await Run(git, new[] { "-C", source, "remote", "set-url", "origin", RepoUrl }, source, null, say, stop);
            if (await Run(git, new[] { "-C", source, "fetch", "--tags", "--force", RepoUrl }, source, null, say, stop) != 0) { say("ERR fetch"); return null; }

            say("STEP checkout");
            // The build folder is a worktree of one clone: made from another (an earlier source),
            // it does not see the tags just fetched here, so it is made again from this one.
            if (File.Exists(Path.Combine(BuildDir, ".git")) && !WorktreeOf(BuildDir, source))
            {
                TryDelete(BuildDir);
                if (Directory.Exists(BuildDir)) { say("ERR checkout"); return null; }
            }
            if (!Directory.Exists(Path.Combine(BuildDir, ".git")) && !File.Exists(Path.Combine(BuildDir, ".git")))
            {
                if (Directory.Exists(BuildDir)) TryDelete(BuildDir);
                await Run(git, new[] { "-C", source, "worktree", "prune" }, source, null, say, stop);
                if (await Run(git, new[] { "-C", source, "worktree", "add", "--detach", "--force", BuildDir, tag }, source, null, say, stop) != 0) { say("ERR checkout"); return null; }
            }
            else
            {
                // The last patch out first: the checkout is ours, made for this.
                await Run(git, new[] { "-C", BuildDir, "reset", "--hard", "--quiet" }, BuildDir, null, say, stop);
                await Run(git, new[] { "-C", BuildDir, "clean", "-fdq" }, BuildDir, null, say, stop);
                if (await Run(git, new[] { "-C", BuildDir, "checkout", "--detach", "--force", tag }, BuildDir, null, say, stop) != 0) { say("ERR checkout"); return null; }
            }

            say("STEP patch");
            var patch = Path.Combine(Path.GetTempPath(), "vi-ui.patch");
            var text = Resource("vi-ui.patch");
            File.WriteAllText(patch, text, new UTF8Encoding(false));
            // The clone is partial (--filter=blob:none): the files of the release the patch was made
            // on are fetched only when read, and `apply --3way` does not fetch them ("repository
            // lacks the necessary blob to perform 3-way merge"). Read here, they are there for it.
            var files = Regex.Matches(text, @"^diff --git a/(\S+) b/", RegexOptions.Multiline).Cast<Match>().Select(m => m.Groups[1].Value).Distinct();
            foreach (var file in files)
                await Run(git, new[] { "-C", BuildDir, "cat-file", "-e", PatchBase + ":" + file }, BuildDir, null, _ => { }, stop);
            // Three-way: the patch names the files it was made against (the base release), so it
            // also lands on a later release whose changes are elsewhere.
            if (await Run(git, new[] { "-C", BuildDir, "apply", "--3way", "--whitespace=nowarn", patch }, BuildDir, null, say, stop) != 0)
            {
                say("ERR patch");
                return null;
            }
            await Run(git, new[] { "-C", BuildDir, "reset", "--quiet" }, BuildDir, null, say, stop);

            say("STEP build");
            // The Rust the release pins (rust-toolchain.toml): a fresh rustup does not fetch it
            // by itself.
            var rustup = Proc.Which("rustup.exe", @"%USERPROFILE%\.cargo\bin\rustup.exe");
            if (rustup != null) await Run(rustup, new[] { "toolchain", "install" }, BuildDir, null, say, stop);
            // The name the F3 panel shows (and BuildOf reads): Darner's switch, and VIctory's before it.
            var program = Program(BuildDir);
            var env = new Dictionary<string, string> { ["CARGO_TARGET_DIR"] = TargetDir, ["DARNER_BUILD_NAME"] = tag + "-vi", ["DARNER_BUILD"] = tag + "-vi", ["VICTORY_BUILD_NAME"] = tag + "-vi" };
            // How many parts the build has, for the progress shown: "PARTS n"; and the program's own
            // parts (victory-gpu, victory-hle…), once all are done the program itself is compiled.
            var told = await Progress(cargo, program, BuildDir, env, say, stop);
            if (await Run(cargo, new[] { "build", "--release", "--locked", "-p", program, "--message-format", "json-render-diagnostics" }, BuildDir, env, told, stop, ProcessPriorityClass.BelowNormal) != 0)
            {
                say("ERR build");
                return null;
            }
            var built = Path.Combine(TargetDir, "release", program + ".exe");
            var info = BuildOf(built);
            if (!info.Ours || info.Tag != tag) { say("ERR build"); return null; }
            return built;
        }

        /// <summary>The progress of a Cargo build of <paramref name="program"/> in <paramref name="dir"/>,
        /// for the panel beside Play (Darner's and CNF's alike): "PARTS n", the parts it has, said
        /// now; then, from Cargo's JSON messages passed to the action returned, "PART built"
        /// (compiled now) or "PART fresh" (from the last build) for each part done, and "LINK" once
        /// the program's own parts are done and only the program itself is left: the long last
        /// step (the whole program optimised as one). Other lines go to <paramref name="say"/>.</summary>
        internal static async Task<Action<string>> Progress(string cargo, string program, string dir, IDictionary<string, string> env, Action<string> say, CancellationToken stop)
        {
            var (parts, direct) = await Parts(cargo, program, dir, env, stop);
            if (parts > 0) say("PARTS " + parts);
            var waiting = new HashSet<string>(direct);
            var linking = false;
            return line =>
            {
                if (line.StartsWith("LOG {"))
                {
                    if (!line.Contains("\"reason\":\"compiler-artifact\"") || line.Contains("\"custom-build\"")) return;
                    say(line.Contains("\"fresh\":true") ? "PART fresh" : "PART built");
                    var name = Regex.Match(line, "\"target\":\\{[^}]*?\"name\":\"([^\"]+)\"").Groups[1].Value.Replace('_', '-');
                    lock (waiting)
                    {
                        if (waiting.Remove(name) && waiting.Count == 0 && !linking)
                        {
                            linking = true;
                            say("LINK");
                        }
                    }
                    return;
                }
                say(line);
            };
        }

        /// <summary>The packages the build of victory compiles (each about one part; 0 if
        /// <c>cargo tree</c> could not tell), and the program's own direct ones (by name).</summary>
        static async Task<(int, string[])> Parts(string cargo, string program, string dir, IDictionary<string, string> env, CancellationToken stop)
        {
            var seen = new HashSet<string>();
            var direct = new HashSet<string>();
            // --prefix depth: "1victory-gpu v0.1.0 (...)" for a direct one.
            var code = await Run(cargo, new[] { "tree", "--locked", "-p", program, "-e", "normal,build", "--prefix", "depth", "-f", "{p}" }, dir, env,
                line =>
                {
                    if (!line.StartsWith("LOG ")) return;
                    var m = Regex.Match(line.Substring(4).Trim(), @"^(\d+)([\w-]+) (v\S+)");
                    if (!m.Success) return;
                    lock (seen)
                    {
                        seen.Add(m.Groups[2].Value + " " + m.Groups[3].Value);
                        // As a target's name in Cargo's messages, with - for _ (serde_json).
                        if (m.Groups[1].Value == "1") direct.Add(m.Groups[2].Value.Replace('_', '-'));
                    }
                }, stop);
            return code == 0 ? (seen.Count, direct.ToArray()) : (0, new string[0]);
        }

        /// <summary>The release's own victory.exe, downloaded; null if it could not be.</summary>
        public static async Task<string> DownloadOfficial(Release release, Action<string> say)
        {
            if (string.IsNullOrEmpty(release?.ExeUrl)) return null;
            try
            {
                say("STEP download");
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var to = Path.Combine(Data, "victory-official", release.Tag, Path.GetFileName(new Uri(release.ExeUrl).LocalPath));
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("VI-Launcher");
                    var bytes = await http.GetByteArrayAsync(release.ExeUrl).ConfigureAwait(false);
                    if (bytes.Length < 1 << 20 || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z') { say("ERR download"); return null; }
                    File.WriteAllBytes(to + ".part", bytes);
                    if (File.Exists(to)) File.Delete(to);
                    File.Move(to + ".part", to);
                }
                return BuildOf(to).Tag == release.Tag ? to : null;
            }
            catch (Exception e) { say("LOG " + e.Message); say("ERR download"); return null; }
        }

        /// <summary>Puts <paramref name="built"/> in place of <paramref name="exe"/>; the old one
        /// stays beside it as victory-&lt;its build&gt;.exe (the two newest are kept).</summary>
        public static string Install(string built, string exe)
        {
            if (string.IsNullOrWhiteSpace(exe)) exe = DefaultExe;
            var dir = Path.GetDirectoryName(exe);
            Directory.CreateDirectory(dir);
            if (File.Exists(exe))
            {
                var old = BuildOf(exe);
                var keep = Path.Combine(dir, "victory-" + (old.Known ? old.Name : File.GetLastWriteTime(exe).ToString("yyyy.MM.dd-HHmm")) + ".exe");
                if (!File.Exists(keep)) File.Copy(exe, keep);
                foreach (var stale in Directory.GetFiles(dir, "victory-v20*.exe").OrderByDescending(File.GetLastWriteTimeUtc).Skip(2))
                    try { File.Delete(stale); } catch { }
            }
            // Darner is darner.exe: put beside victory.exe under its own name, which the launcher
            // runs from then on (the old one stays, as above).
            var named = Path.Combine(dir, Path.GetFileName(built));
            if (!string.Equals(named, exe, StringComparison.OrdinalIgnoreCase) && File.Exists(exe)) exe = named;
            File.Copy(built, exe + ".new", true);
            if (File.Exists(exe)) File.Replace(exe + ".new", exe, null);
            else File.Move(exe + ".new", exe);
            return exe;
        }

        internal static void TryDelete(string dir)
        {
            try { Directory.Delete(dir, true); } catch { }
        }

        /// <summary>A console program hidden, each line of its output to <paramref name="say"/>
        /// ("LOG ..."); its exit code (-1: it did not start, -2: stopped).</summary>
        internal static Task<int> Run(string file, IEnumerable<string> args, string dir, IDictionary<string, string> env,
            Action<string> say, CancellationToken stop, ProcessPriorityClass? priority = null)
        {
            return Task.Run(() =>
            {
                var psi = new ProcessStartInfo(file, string.Join(" ", args.Select(Proc.Quote)))
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    RedirectStandardInput = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                };
                if (Directory.Exists(dir)) psi.WorkingDirectory = dir;
                if (env != null) foreach (var kv in env) psi.EnvironmentVariables[kv.Key] = kv.Value;
                // No prompt for a password or the like: nothing would answer it.
                psi.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
                try
                {
                    using (var p = new Process { StartInfo = psi })
                    {
                        p.OutputDataReceived += (s, e) => { if (e.Data != null) say("LOG " + e.Data); };
                        p.ErrorDataReceived += (s, e) => { if (e.Data != null) say("LOG " + e.Data); };
                        if (!p.Start()) return -1;
                        try { p.StandardInput.Close(); } catch { }
                        if (priority.HasValue) try { p.PriorityClass = priority.Value; } catch { }
                        p.BeginOutputReadLine();
                        p.BeginErrorReadLine();
                        while (!p.WaitForExit(250))
                            if (stop.IsCancellationRequested)
                            {
                                try { p.Kill(); } catch { }
                                return -2;
                            }
                        p.WaitForExit();
                        return p.ExitCode;
                    }
                }
                catch (Exception e) { say("LOG " + e.Message); return -1; }
            });
        }
    }
}
