// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace VILauncher.Core
{
    /// <summary>A value of a game setting, with its names.</summary>
    public sealed class MenuValue
    {
        public string Value, En, Ru;
        public string Name => Loc.I.Lang == "ru" ? Ru : En;
    }

    /// <summary>One setting of the game's F1 menu (VIctory-NVIDIA's menu.rs), as the launcher shows it.</summary>
    public sealed class MenuSetting : Observable
    {
        public string Var;
        public int Tab;
        public bool Opens;
        /// <summary>Properties, not fields: the XAML binds to them.</summary>
        public bool Live { get; set; }
        public bool IsToggle { get; set; }
        public string En, Ru;
        public List<MenuValue> Values = new List<MenuValue>();
        /// <summary>Shown only while another setting has a value (the picture of the console picked).</summary>
        public KeyValuePair<string, string>? Only;

        string value;
        bool inFile;
        public event Action<MenuSetting> Changed;

        public string Label => Loc.I.Lang == "ru" ? Ru : En;
        public bool InFile => inFile;

        /// <summary>The value in the settings file, else the first (what the game starts with).</summary>
        public string Value => value;

        public void Load(string fromFile)
        {
            inFile = fromFile != null;
            value = fromFile ?? (Values.Count > 0 ? Values[0].Value : "");
            Raise(nameof(Value)); Raise(nameof(ValueName)); Raise(nameof(IsOn)); Raise(nameof(InFile));
        }

        public string ValueName
        {
            get
            {
                var v = Values.FirstOrDefault(x => x.Value == value);
                if (v != null) return v.Name;
                return value.Length == 0 ? (Loc.I.Lang == "ru" ? "Не задано" : "Not set") : value;
            }
        }

        public bool IsOn
        {
            get => Values.FirstOrDefault(x => x.Value == value)?.En == "On";
            set
            {
                var target = Values.FirstOrDefault(x => x.En == (value ? "On" : "Off"));
                if (target != null) Set(target.Value);
            }
        }

        public void Set(string v)
        {
            if (v == value && inFile) return;
            value = v;
            inFile = true;
            Raise(nameof(Value)); Raise(nameof(ValueName)); Raise(nameof(IsOn)); Raise(nameof(InFile));
            Changed?.Invoke(this);
        }

        public void Step(int by)
        {
            if (Values.Count == 0) return;
            var i = Values.FindIndex(x => x.Value == value);
            var n = Values.Count;
            Set(Values[i < 0 ? (by > 0 ? 0 : n - 1) : ((i + by) % n + n) % n].Value);
        }

        public void RefreshTexts() { Raise(nameof(Label)); Raise(nameof(ValueName)); }
    }

    public sealed class MenuTab : Observable
    {
        public int Id;
        public string En, Ru;
        /// <summary>A line under the card's title (what the tab's settings are), or none.</summary>
        public string NoteEn, NoteRu;
        public string Title => Loc.I.Lang == "ru" ? Ru : En;
        public string Note => (Loc.I.Lang == "ru" ? NoteRu : NoteEn) ?? "";
        public bool HasNote => Note.Length > 0;
        public ObservableCollection<MenuSetting> Items { get; } = new ObservableCollection<MenuSetting>();

        bool selected;
        /// <summary>The tab shown on the Game page (one at a time, picked above the card).</summary>
        public bool Selected { get => selected; set => Set(ref selected, value); }

        public void RefreshTexts() { Raise(nameof(Title)); Raise(nameof(Note)); Raise(nameof(HasNote)); foreach (var i in Items) i.RefreshTexts(); }
    }

    /// <summary>The game's settings list: from <c>victory.exe menu-items</c>, so a newer build
    /// shows its own; the copy built into the launcher for a build that cannot print it.</summary>
    public sealed class MenuCatalog
    {
        public List<MenuTab> Tabs = new List<MenuTab>();
        public List<MenuSetting> Items = new List<MenuSetting>();
        public bool FromExe;

        public static async Task<MenuCatalog> Load(string victoryExe)
        {
            if (File.Exists(victoryExe))
            {
                var r = await Proc.Run(victoryExe, new[] { "menu-items" }, Path.GetDirectoryName(victoryExe), 10000);
                if (r.Ok)
                    try
                    {
                        var c = Parse(r.Out);
                        if (c.Items.Count > 0) { c.FromExe = true; return c; }
                    }
                    catch { }
            }
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("victory-menu.json"))
            using (var reader = new StreamReader(s, Encoding.UTF8))
                return Parse(reader.ReadToEnd());
        }

        static string S(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v != null ? Convert.ToString(v) : "";
        static bool B(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is bool b && b;

        static MenuCatalog Parse(string json)
        {
            var start = json.IndexOf('{');
            if (start > 0) json = json.Substring(start);
            var root = (Dictionary<string, object>)new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json);
            var c = new MenuCatalog();
            foreach (Dictionary<string, object> t in (object[])root["tabs"])
                c.Tabs.Add(new MenuTab { Id = Convert.ToInt32(t["id"]), En = S(t, "en"), Ru = S(t, "ru") });
            foreach (Dictionary<string, object> i in (object[])root["items"])
            {
                var m = new MenuSetting
                {
                    // Darner's DARNER_X is the launcher's VICTORY_X (GameSettings names it back).
                    Var = GameSettings.Ours(S(i, "var")), Tab = Convert.ToInt32(i["tab"]), Live = B(i, "live"), IsToggle = B(i, "toggle"),
                    Opens = B(i, "opens"), En = S(i, "en"), Ru = S(i, "ru"),
                };
                foreach (Dictionary<string, object> v in (object[])i["values"])
                    m.Values.Add(new MenuValue { Value = S(v, "value"), En = S(v, "en"), Ru = S(v, "ru") });
                if (i.TryGetValue("only", out var o) && o is Dictionary<string, object> only && only.Count == 1)
                {
                    var kv = only.First();
                    m.Only = new KeyValuePair<string, string>(GameSettings.Ours(kv.Key), Convert.ToString(kv.Value));
                }
                c.Items.Add(m);
            }
            return c;
        }
    }

    /// <summary>The game's settings file: <c>X=value</c> lines that <c>play</c> applies at every
    /// start and the F1 menu writes. Lines the launcher does not know are kept as they are.
    /// VIctory-NVIDIA was renamed Darner (v2026.12.01.02): its first start moves
    /// %LOCALAPPDATA%\victory to %LOCALAPPDATA%\darner and copies victory-settings.txt to
    /// darner-settings.txt once, with its names begun DARNER_ instead of VICTORY_. From then on
    /// that file is the one read. The launcher keeps the old names inside and writes the file's.</summary>
    public static class GameSettings
    {
        static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        /// <summary>The game has started as Darner on this PC (its folder is there).</summary>
        public static bool Darner => Directory.Exists(Path.Combine(Local, "darner"));

        /// <summary>The game's own folder: %LOCALAPPDATA%\darner, or \victory before the rename;
        /// or the Darner folder picked in F1 (SYSTEM, v2026.12.02.02) or set in Windows.</summary>
        public static string Home => Darner ? Picked("DARNER_HOME", Path.Combine(Local, "darner"), "MOVE_HOME_FROM") : Path.Combine(Local, "victory");

        /// <summary>Darner's folder from v2026.12.08.01 on (larp's code): %LOCALAPPDATA%\darner, or the
        /// one picked in its F1 or set in Windows.</summary>
        public static string DarnerHome => Picked("DARNER_HOME", Path.Combine(Local, "darner"), "MOVE_HOME_FROM");

        /// <summary>Its saves and settings.ini (data\7952987A): %LOCALAPPDATA%\darner\data unless picked.</summary>
        public static string DarnerData => Picked("DARNER_DATA_DIR", Path.Combine(Local, "darner", "data"), "MOVE_DATA_FROM");

        /// <summary>The shader cache: the folder picked in F1 or set in Windows, else Home\cache.</summary>
        public static string Cache => Darner ? Picked("DARNER_CACHE_DIR", Path.Combine(Home, "cache"), "MOVE_CACHE_FROM") : Path.Combine(Home, "cache");

        /// <summary>A folder as Darner's start puts it in use (darner_core::folders): a variable set
        /// in Windows wins, then %LOCALAPPDATA%\darner\folders.txt, which F1 writes. Until the next
        /// start has moved the files there, they are still in the folder the pick was made from
        /// (<paramref name="moveKey"/>), and that is the one the game reads.</summary>
        static string Picked(string key, string fallback, string moveKey)
        {
            var set = Environment.GetEnvironmentVariable(key, EnvironmentVariableTarget.User)
                ?? Environment.GetEnvironmentVariable(key, EnvironmentVariableTarget.Machine);
            if (!string.IsNullOrWhiteSpace(set)) return set.Trim();
            var lines = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                var file = Path.Combine(Local, "darner", "folders.txt");
                if (!File.Exists(file)) return fallback;
                foreach (var line in File.ReadAllLines(file))
                {
                    var eq = line.IndexOf('=');
                    if (eq <= 0 || line.TrimStart().StartsWith("#")) continue;
                    lines[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch { return fallback; }
            if (lines.TryGetValue(moveKey, out var from) && from.Length > 0) return from;
            return lines.TryGetValue(key, out var picked) && picked.Length > 0 ? picked : fallback;
        }

        public static string FilePath => Path.Combine(Home, Darner ? "darner-settings.txt" : "victory-settings.txt");

        /// <summary>A name as the launcher keeps it (VICTORY_X) from the file's (DARNER_X).</summary>
        public static string Ours(string name) =>
            name != null && name.StartsWith("DARNER_", StringComparison.Ordinal) ? "VICTORY_" + name.Substring(7) : name;

        /// <summary>A name as the file has it: DARNER_X once the game is Darner.</summary>
        public static string Theirs(string name) =>
            Darner && name != null && name.StartsWith("VICTORY_", StringComparison.Ordinal) ? "DARNER_" + name.Substring(8) : name;

        public static Dictionary<string, string> Read()
        {
            var map = new Dictionary<string, string>();
            try
            {
                if (!File.Exists(FilePath)) return map;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    var eq = line.IndexOf('=');
                    if (eq <= 0 || line.TrimStart().StartsWith("#")) continue;
                    var k = Ours(line.Substring(0, eq).Trim());
                    if (k.StartsWith("VICTORY_")) map[k] = line.Substring(eq + 1).Trim();
                }
            }
            catch { }
            return map;
        }

        /// <summary>Sets <paramref name="changes"/> (null: the key goes) and keeps every other line.</summary>
        public static void Write(IDictionary<string, string> changes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            var lines = File.Exists(FilePath) ? File.ReadAllLines(FilePath).ToList()
                : new List<string> { "# Saved by the F1 menu; applied over the play settings at every start (an empty value: unset)." };
            // Matched by the launcher's names, written with the file's.
            var left = changes.ToDictionary(kv => Ours(kv.Key), kv => kv.Value);
            for (int i = 0; i < lines.Count; i++)
            {
                var eq = lines[i].IndexOf('=');
                if (eq <= 0) continue;
                var k = Ours(lines[i].Substring(0, eq).Trim());
                if (!left.TryGetValue(k, out var v)) continue;
                left.Remove(k);
                if (v == null) { lines.RemoveAt(i); i--; }
                else lines[i] = Theirs(k) + "=" + v;
            }
            foreach (var kv in left) if (kv.Value != null) lines.Add(Theirs(kv.Key) + "=" + kv.Value);
            var tmp = FilePath + ".launcher.tmp";
            File.WriteAllText(tmp, string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(false));
            for (int tries = 0; ; tries++)
                try
                {
                    if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
                    break;
                }
                catch when (tries < 5) { Thread.Sleep(60); }
        }
    }

    /// <summary>Where victory.exe and the game are.</summary>
    public static class Locate
    {
        public const string GameName = "game_scarlett_master.exe";

        public static string Victory()
        {
            var here = AppDomain.CurrentDomain.BaseDirectory;
            foreach (var p in new[] { Path.Combine(here, "darner.exe"), Path.Combine(here, "victory.exe"), @"C:\GTA6-Port\darner.exe", @"D:\gta6-ports\victory-nvidia\victory.exe", @"C:\GTA6-Port\victory.exe" })
                if (File.Exists(p)) return p;
            return "";
        }

        /// <summary>The game: the usual places first, then the top three folder levels of each drive.</summary>
        public static Task<string> Game() => Task.Run(() =>
        {
            foreach (var p in new[] { @"C:\GTA6-Port\game\" + GameName, @"C:\XboxGames\Grand Theft Auto VI\Content\" + GameName })
                if (File.Exists(p)) return p;
            string found = null;
            void Walk(string dir, int depth)
            {
                if (found != null || depth < 0) return;
                try
                {
                    var f = Path.Combine(dir, GameName);
                    if (File.Exists(f)) { found = f; return; }
                    if (depth == 0) return;
                    foreach (var d in Directory.GetDirectories(dir))
                    {
                        var leaf = Path.GetFileName(d);
                        if (leaf.StartsWith("$") || leaf.Equals("Windows", StringComparison.OrdinalIgnoreCase)) continue;
                        Walk(d, depth - 1);
                    }
                }
                catch { }
            }
            foreach (var drive in DriveInfo.GetDrives())
                try { if (drive.DriveType == DriveType.Fixed && drive.IsReady) Walk(drive.RootDirectory.FullName, 3); } catch { }
            Walk(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), 3);
            return found ?? "";
        });
    }

    /// <summary>One run of the game: <c>victory.exe play</c> without a console window, its output
    /// line by line. Exit code 75 asks the launcher to start it again, 76 with a shader preload first,
    /// 77 with the shader cache cleared first (the F1 menu's SAVE AND RESTART, PRELOAD and CLEAR
    /// SHADER CACHE, with <c>VICTORY_RESTART_EXIT=1</c>).</summary>
    public sealed class GameRun
    {
        public const int Restart = 75, RestartPreload = 76, RestartClear = 77;

        public static bool IsRestart(int code) => code == Restart || code == RestartPreload || code == RestartClear;
        public Process Process { get; private set; }
        public event Action<string> Line;
        public event Action<int> Exited;

        public static string Q(string a) => "\"" + (a ?? "").Replace("\"", "\\\"") + "\"";

        /// <param name="motion">The F1 menu's motion, as the launcher's Animations (VICTORY_MENU_MOTION=0 without).</param>
        /// <param name="clear">The shaders and pipelines made so far deleted first (read by <c>victory play</c>
        /// from its own environment, for that start alone).</param>
        public bool Start(string victory, string game, string lang, string icon, string menuIcon, bool preload, bool motion, bool clear = false)
        {
            var args = new StringBuilder("play " + Q(game));
            if (preload) args.Append(" --preload");
            var sets = new List<string>
            {
                "VICTORY_UI_LANG=" + lang, "VICTORY_WINDOW_TITLE=GTA VI", "VICTORY_WINDOW_ICON=" + icon, "VICTORY_RESTART_EXIT=1",
                // The launcher prepares the shaders itself (ShaderWarmup, "darner preload"), which
                // records no finished preload for darner play: from v2026.12.03.01 on, play opened
                // its own preload window at every start after ours. Off, as before that release.
                "DARNER_FIRST_START_PRELOAD=0",
            };
            if (!string.IsNullOrEmpty(menuIcon)) sets.Add("VICTORY_MENU_ICON=" + menuIcon);
            if (!motion) sets.Add("VICTORY_MENU_MOTION=0");
            foreach (var set in sets)
                args.Append(" --set ").Append(Q(set));
            var psi = new ProcessStartInfo(victory, args.ToString())
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = Path.GetDirectoryName(victory),
            };
            psi.EnvironmentVariables.Remove("VICTORY_PRELOAD");
            psi.EnvironmentVariables.Remove("VICTORY_CLEAR_SHADERS");
            if (clear) psi.EnvironmentVariables["VICTORY_CLEAR_SHADERS"] = "1";
            // (Read from the environment too, where the cache has no pipelines yet.)
            psi.EnvironmentVariables["DARNER_FIRST_START_PRELOAD"] = "0";
            return Launch(psi);
        }

        /// <summary>The game on CNF (larp): larp.exe as its own launch.ps1 starts it, its output also
        /// written to its logs\play.log (anew each start, as launch.ps1 does) for its zip-logs.</summary>
        public bool StartCnf(string game, Dictionary<string, string> values)
        {
            var psi = Cnf.StartInfo(game, values);
            try { log = new StreamWriter(Path.Combine(Cnf.UseLogDir, "play.log"), false, new UTF8Encoding(false)) { AutoFlush = true }; }
            catch { log = null; }
            return Launch(psi);
        }

        StreamWriter log;
        readonly object logLock = new object();

        static readonly System.Text.RegularExpressions.Regex Ansi = new System.Text.RegularExpressions.Regex(@"\x1b\[[0-9;?]*[A-Za-z]");

        void Out(string line)
        {
            if (line == null) return;
            // CNF's log lines come coloured (tracing's ANSI codes): plain text for the log.
            if (line.IndexOf('\x1b') >= 0) line = Ansi.Replace(line, "");
            if (log != null) lock (logLock) try { log.WriteLine(line); } catch { }
            Line?.Invoke(line);
        }

        bool Launch(ProcessStartInfo psi)
        {
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (s, e) => Out(e.Data);
            p.ErrorDataReceived += (s, e) => Out(e.Data);
            p.Exited += (s, e) =>
            {
                int code; try { code = p.ExitCode; } catch { code = -1; }
                // The last lines come after Exited at times: give them a moment before closing the log.
                System.Threading.Thread.Sleep(200);
                lock (logLock) { try { log?.Dispose(); } catch { } log = null; }
                Exited?.Invoke(code);
            };
            // The game's window may come to the front over ours.
            Native.AllowSetForegroundWindow(-1);
            if (!p.Start()) return false;
            try { p.StandardInput.Close(); } catch { }
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            Process = p;
            return true;
        }

        public void Stop()
        {
            try { if (Process != null && !Process.HasExited) Process.Kill(); } catch { }
        }
    }
}
