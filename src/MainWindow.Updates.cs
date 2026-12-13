// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using VILauncher.Core;

namespace VILauncher
{
    /// <summary>
    /// VIctory-NVIDIA by its releases: the newest one is looked for at start and every three hours,
    /// built with our interface (<see cref="Updater"/>) while the game is closed, and put in place
    /// when it is; the release's own exe on request, for when ours cannot be built.
    /// </summary>
    public partial class MainWindow
    {
        Release latest;
        BuildInfo installed = new BuildInfo();
        bool checking, updating, updateAfterGame;
        /// <summary>The release Skip was pressed for: not offered again until the launcher starts anew.</summary>
        string skippedTag;
        string updStep = "", updError = "";
        /// <summary>A built (or downloaded) exe waiting for the game to close, and its release.</summary>
        string readyExe, readyTag;
        int compiled;
        DateTime updStarted, updBuildStarted;
        CancellationTokenSource updStop;
        DispatcherTimer updTimer;

        void InitUpdates()
        {
            updTimer = Timer(3 * 3600 * 1000, () => _ = CheckUpdates(false), repeat: true);
            updTimer.Start();
        }

        async Task ReadInstalled()
        {
            var exe = Cfg.VictoryExe;
            var cnf = IsCnf;
            var before = installed.Name;
            installed = await Task.Run(() => cnf ? Cnf.InstalledInfo() : Updater.BuildOf(exe));
            if (installed.Name != before)
            {
                warmNote = "";
                warmFailed = false;
            }
            UpdateUpdates();
            UpdateState();
        }

        /// <summary>The newest release is newer than the one installed (or the same one, built from
        /// source after it, without our interface): worth building.</summary>
        bool Wanted()
        {
            if (latest == null) return false;
            if (IsCnf) return !Cnf.Installed || !installed.Known || Cnf.Compare(latest.Tag, installed.Tag) > 0 || (!Cnf.HasMenu(installed.Tag) && !Cnf.MenuFailed(installed.Tag));
            if (!installed.Known) return true;
            var c = Updater.Compare(latest.Tag, installed.Tag);
            return c > 0 || (c == 0 && !installed.Ours && installed.Name != installed.Tag);
        }

        /// <summary>What "Update" offers: a newer release, or this one with our interface.</summary>
        bool Offered() => latest != null && (Wanted() || (!IsCnf && !installed.Ours));

        async Task CheckUpdates(bool asked)
        {
            if (checking || Shooting) return;
            checking = true;
            UpdateUpdates();
            await ReadInstalled();
            var cnf = IsCnf;
            var found = cnf ? await Cnf.Latest() : await Updater.Latest();
            checking = false;
            // The engine was changed meanwhile: this answer is the other one's.
            if (cnf != IsCnf) { UpdateUpdates(); return; }
            latest = found;
            if (latest == null)
            {
                if (asked) Toast(Loc.T(OfflineKey), LogLevel.Warn);
                UpdateUpdates();
                return;
            }
            // Nothing starts by itself: a new release puts Update and Skip in place of Play.
            UpdateUpdates();
            if (asked && !Wanted()) Toast(Loc.T("UpdUpToDate"), LogLevel.Good);
        }

        /// <summary>Home offers Update (and Skip) in place of Play: a release newer than the one
        /// installed, not skipped, with nothing else going on. Without a victory.exe at all it is
        /// offered anyway, as Install, and cannot be skipped.</summary>
        bool UpdateOffered()
        {
            if (latest == null || run != null || warmup != null || updating || checking || readyExe != null || updateAfterGame) return false;
            if (!EngineReady) return true;
            return Wanted() && latest.Tag != skippedTag;
        }

        /// <summary>git, Rust and the Visual Studio Build Tools with C++ are there, or are put in
        /// place now after the player agreed in a window that lists what is missing. False when
        /// the player said no or an install failed (the reason is shown).</summary>
        async Task<bool> EnsureTools()
        {
            var demo = App.DemoTools;
            var missing = demo != null ? Tools.All() : await Task.Run(Tools.Missing);
            if (missing.Count == 0) return true;
            var list = string.Join("\n", missing.Select(t => "•  " + t.Name));
            // No winget (a stripped Windows, no App Installer): their download pages instead.
            if (demo == "nowinget" || (demo == null && Tools.Winget() == null))
            {
                if (await Ask(Loc.T("ToolsTitle"), Loc.F("ToolsManualText", list), new[] { Loc.T("ToolsOpenPages"), Loc.T("Cancel") }, 1) == 0 && demo == null)
                    foreach (var t in missing) Proc.Open(t.Page);
                updError = Loc.T("ToolsNoWinget");
                UpdateUpdates();
                return false;
            }
            if (await Ask(Loc.T("ToolsTitle"), Loc.F("ToolsText", list), new[] { Loc.T("ToolsInstall"), Loc.T("Cancel") }, 1) != 0)
                return false;
            // The window and the blur under it go first; Play's row changes on a still page.
            if (Motion) await Task.Delay(400);

            updating = installingTools = true;
            updError = "";
            updStarted = DateTime.UtcNow;
            updBuildStarted = default;
            for (int i = 0; i < missing.Count; i++)
            {
                updStep = Loc.F("ToolsInstalling", missing[i].Name, i + 1, missing.Count);
                Log(updStep, LogLevel.Accent);
                UpdateUpdates();
                // The demo only waits: nothing is downloaded or installed.
                var ok = demo != null
                    ? await Task.Delay(TimeSpan.FromSeconds(4)).ContinueWith(_ => true)
                    : await Tools.Install(missing[i], line => Dispatcher.BeginInvoke(new Action(() => Log(line))));
                if (!ok)
                {
                    updating = installingTools = false;
                    updStep = "";
                    updError = Loc.F("ToolsFailed", missing[i].Name);
                    Log(updError, LogLevel.Bad);
                    Toast(updError, LogLevel.Warn);
                    UpdateUpdates();
                    return false;
                }
            }
            Log(Loc.T("ToolsDone"), LogLevel.Good);
            if (demo != null)
            {
                // The demo stops here, as if the build began: back to Play.
                updating = installingTools = false;
                updStep = "";
                Toast(Loc.T("ToolsDone"), LogLevel.Good);
                UpdateUpdates();
                return false;
            }
            // The build goes on at once, with the row as it is: updating stays on till then.
            installingTools = false;
            updating = false;
            return true;
        }

        bool installingTools;

        void UpdateMain_Click(object sender, RoutedEventArgs e)
        {
            Sfx.Play(Sound.Toggle);
            _ = Update();
        }

        void UpdateSkip_Click(object sender, RoutedEventArgs e)
        {
            if (latest == null) return;
            skippedTag = latest.Tag;
            Sfx.Play(Sound.Back);
            Toast(Loc.F("UpdSkipped", latest.Tag), LogLevel.Info);
            UpdateState();
            FocusHome();
        }

        /// <summary>The newest release built with our interface, then put in place (now, or when
        /// the game closes). Never while the game runs: a build takes the whole processor.</summary>
        async Task Update()
        {
            if (updating || latest == null || Shooting) return;
            if (IsCnf) { await UpdateCnf(); return; }
            if (string.IsNullOrWhiteSpace(Cfg.VictoryExe)) Cfg.VictoryExe = Updater.DefaultExe;
            if (run != null)
            {
                updateAfterGame = true;
                UpdateUpdates();
                return;
            }
            var tag = latest.Tag;
            // What the build needs, offered in a window and put in place by winget first.
            if (!await EnsureTools()) return;
            updating = true;
            compiled = 0;
            updStarted = DateTime.UtcNow;
            updBuildStarted = default;
            updError = "";
            updStop = new CancellationTokenSource();
            Log(Loc.F("UpdAvailable", tag), LogLevel.Accent);
            UpdateUpdates();
            var source = Updater.FindSource(Cfg.VictorySource, Cfg.VictoryExe);
            parts = partsDone = partsBuilt = 0;
            partsStarted = linkStarted = default;
            buildingCnf = false;
            // The time left counts down while Cargo says nothing (its last step is minutes long).
            if (updTick == null) updTick = Timer(1000, () => { if (updating) UpdateState(); }, repeat: true);
            updTick.Start();
            var built = await Updater.BuildOurs(source, tag, line => Dispatcher.BeginInvoke(new Action(() => OnUpdateLine(line, tag))), updStop.Token);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);   // the last lines first
            updTick.Stop();
            updating = false;
            if (built != null) RememberBuildTimes();
            if (built == null)
            {
                if (updError.Length == 0) updError = Loc.F("UpdErr_build", tag);
                Log(updError, LogLevel.Warn);
                Toast(updError, LogLevel.Warn);
                UpdateUpdates();
                return;
            }
            readyExe = built;
            readyTag = tag;
            InstallReady();
        }

        /// <summary>CNF's release put in place: its zip downloaded, checked and unpacked (no build:
        /// a minute or two). Never while the game runs: larp.exe is in use then.</summary>
        async Task UpdateCnf()
        {
            if (run != null)
            {
                updateAfterGame = true;
                UpdateUpdates();
                return;
            }
            if (CnfGameRunning())
            {
                Toast(Loc.T("CnfGameRunning"), LogLevel.Warn);
                return;
            }
            var release = latest;
            var tag = release.Tag;
            updating = true;
            dlPct = -1;
            updStarted = dlStarted = DateTime.UtcNow;
            updBuildStarted = default;
            updError = "";
            updStop = new CancellationTokenSource();
            Log(Loc.F("UpdStep_cnfdownload", tag), LogLevel.Accent);
            UpdateUpdates();
            if (updTick == null) updTick = Timer(1000, () => { if (updating) UpdateState(); }, repeat: true);
            updTick.Start();
            // The release is there already, only without our menu: not downloaded again.
            var have = Cnf.Installed && Cnf.InstalledInfo().Tag == tag;
            var ok = have || await Cnf.Install(release, Cfg.GameExe, line => Dispatcher.BeginInvoke(new Action(() => OnUpdateLine(line, tag))), updStop.Token);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);   // the last lines first
            updTick.Stop();
            updating = false;
            dlPct = -1;
            if (!ok)
            {
                if (updError.Length == 0) updError = Loc.F("UpdErr_cnfdownload", tag);
                Log(updError, LogLevel.Warn);
                Toast(updError, LogLevel.Warn);
                UpdateUpdates();
                return;
            }
            updStep = "";
            if (!have) Log(Loc.F("UpdDoneCnf", tag), LogLevel.Good);
            await ReadInstalled();
            // Our F1 menu: larp built from its source with our patch (the release's larp.exe runs
            // meanwhile, and stays when it cannot be built).
            await BuildCnfMenu(tag);
            if (!have || Cnf.HasMenu(tag)) Toast(Loc.F(Cnf.HasMenu(tag) ? "UpdDoneCnfMenu" : "UpdDoneCnf", tag), LogLevel.Good);
            await ReadInstalled();
            UpdateUpdates();
            // A release may bring options of its own in settings.ini.
            await ReloadCatalog();
        }

        /// <summary>Whether a larp.exe (the game, whatever started it) is running: larp.exe is
        /// in use then, and a build cannot put its own in place.</summary>
        static bool CnfGameRunning()
        {
            try { return Process.GetProcessesByName("larp").Length > 0; } catch { return false; }
        }

        /// <summary>larp with our F1 menu, built for <paramref name="tag"/> and put in place of the
        /// release's larp.exe. Not while the game runs (larp.exe is in use then).</summary>
        async Task BuildCnfMenu(string tag)
        {
            if (run != null || CnfGameRunning() || Cnf.HasMenu(tag)) return;
            if (!await EnsureTools()) return;
            updating = true;
            compiled = 0;
            updStarted = DateTime.UtcNow;
            updBuildStarted = default;
            updError = "";
            updStop = new CancellationTokenSource();
            parts = partsDone = partsBuilt = 0;
            partsStarted = linkStarted = default;
            buildingCnf = true;
            UpdateUpdates();
            if (updTick == null) updTick = Timer(1000, () => { if (updating) UpdateState(); }, repeat: true);
            updTick.Start();
            var ok = await Cnf.BuildMenu(tag, line => Dispatcher.BeginInvoke(new Action(() => OnUpdateLine(line, tag))), updStop.Token);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
            updTick.Stop();
            updating = false;
            updStep = "";
            if (ok) RememberBuildTimes();
            if (ok)
            {
                Log(Loc.F("UpdDoneCnfMenu", tag), LogLevel.Good);
                return;
            }
            if (updError.Length == 0) updError = Loc.F("UpdErr_build", tag);
            Log(updError, LogLevel.Warn);
            Toast(updError, LogLevel.Warn);
            UpdateUpdates();
        }

        /// <summary>CNF's zip coming down: how far (0-100; -1: not downloading), and since when.</summary>
        int dlPct = -1;
        DateTime dlStarted;
        bool Downloading => updating && dlPct >= 0;

        void OnUpdateLine(string line, string tag)
        {
            if (line.StartsWith("PCT "))
            {
                var p = line.Split(' ');
                if (p.Length >= 4 && int.TryParse(p[1], out var pct))
                {
                    if (dlPct < 0) dlStarted = DateTime.UtcNow;
                    dlPct = pct;
                    updStep = Loc.F("UpdDownloadingCnf", tag, p[2], p[3]);
                }
                return;
            }
            if (line.StartsWith("STEP "))
            {
                var step = line.Substring(5);
                updStep = Loc.F("UpdStep_" + step, tag);
                if (step == "build")
                {
                    updBuildStarted = DateTime.UtcNow;
                    compiled = 0;
                }
                Log(updStep);
            }
            else if (line.StartsWith("ERR "))
            {
                updError = Loc.F("UpdErr_" + line.Substring(4), tag);
            }
            else if (line.StartsWith("PARTS "))
            {
                int.TryParse(line.Substring(6), out parts);
                // The last build's count where there is one: Cargo builds some packages twice.
                if (KnownParts > 0 && Math.Abs(KnownParts - parts) < parts / 2) parts = KnownParts;
                partsStarted = DateTime.UtcNow;
            }
            else if (line == "PART fresh" || line == "PART built")
            {
                partsDone++;
                if (line == "PART built") partsBuilt++;
                if (partsStarted == default) partsStarted = DateTime.UtcNow;
                // More parts than counted: the count grows with them (the program stays last).
                if (parts > 0 && partsDone >= parts) parts = partsDone + 1;
                // Not on each part: the panel's text is set every second.
                return;
            }
            else if (line == "LINK")
            {
                linkStarted = DateTime.UtcNow;
                Log(Loc.T(buildingCnf ? "UpdLinkingCnf" : "UpdLinking"));
            }
            else if (line.StartsWith("LOG "))
            {
                var text = line.Substring(4).Trim();
                if (text.StartsWith("Compiling ")) updStep = Loc.F("UpdBuilding", tag, ++compiled);
                else if (text.StartsWith("error") || text.StartsWith("fatal") || text.Contains("CONFLICT") || text.StartsWith("U ")) Log(text, LogLevel.Bad);
            }
            UpdateUpdates();
        }

        // ------------------------------------------------------------------ the time a build has left

        /// <summary>The parts of the build (its packages), those done (fresh from the last build or
        /// compiled now) and those compiled now; when they began, and when the last step began:
        /// the program optimised as one (fat LTO), minutes on one core with nothing said.</summary>
        int parts, partsDone, partsBuilt;
        DateTime partsStarted, linkStarted;
        DispatcherTimer updTick;

        /// <summary>The steps' lengths on a PC not measured yet: on a Ryzen 7 5800X a first build
        /// (v2026.12.01.01-test) compiled its 96 parts in 75 s and took 270 s over the last step.</summary>
        const double DefaultLinkSeconds = 270, DefaultSecondsPerPart = 0.8;

        /// <summary>The same for CNF's larp (thin LTO: a much shorter last step), measured on the
        /// Ryzen 7 5800X: a clean build of v1.1.12 with our menu compiled its 86 parts in 53 s and
        /// took 160 s over the last step.</summary>
        const double CnfDefaultLinkSeconds = 160, CnfDefaultSecondsPerPart = 0.65;

        /// <summary>The build going on is CNF's larp, not Darner's: its own times, kept apart.</summary>
        bool buildingCnf;

        int KnownParts
        {
            get => buildingCnf ? Cfg.CnfBuildParts : Cfg.BuildParts;
            set { if (buildingCnf) Cfg.CnfBuildParts = value; else Cfg.BuildParts = value; }
        }
        double KnownLinkSeconds
        {
            get => buildingCnf ? Cfg.CnfBuildLinkSeconds : Cfg.BuildLinkSeconds;
            set { if (buildingCnf) Cfg.CnfBuildLinkSeconds = value; else Cfg.BuildLinkSeconds = value; }
        }
        double KnownSecondsPerPart
        {
            get => buildingCnf ? Cfg.CnfBuildSecondsPerPart : Cfg.BuildSecondsPerPart;
            set { if (buildingCnf) Cfg.CnfBuildSecondsPerPart = value; else Cfg.BuildSecondsPerPart = value; }
        }

        bool Compiling => updating && parts > 0 && partsStarted != default;

        /// <summary>The build's seconds left: the parts not done at the rate this build compiles
        /// them (this PC's last build's until a few are done), then the last step as long as it
        /// took here last time.</summary>
        double BuildSecondsLeft()
        {
            var now = DateTime.UtcNow;
            var link = KnownLinkSeconds > 0 ? KnownLinkSeconds : buildingCnf ? CnfDefaultLinkSeconds : DefaultLinkSeconds;
            if (linkStarted != default)
            {
                // Longer than last time: a little more each second, not a "5 s" that never ends.
                var spent = (now - linkStarted).TotalSeconds;
                return Math.Max(link - spent, 10 + 0.1 * spent);
            }
            var measured = partsBuilt >= 8 ? (now - partsStarted).TotalSeconds / partsBuilt : 0;
            var known = KnownSecondsPerPart > 0 ? KnownSecondsPerPart : buildingCnf ? CnfDefaultSecondsPerPart : DefaultSecondsPerPart;
            var perPart = measured > 0 ? (measured + known) / 2 : known;
            // The program itself is the last part: its time is the last step's.
            var left = Math.Max(0, parts - partsDone - 1);
            return left * perPart + link;
        }

        /// <summary>This build's times, for the next: kept only for a build that compiled enough
        /// to say something, and ended in the last step.</summary>
        void RememberBuildTimes()
        {
            if (partsDone > 0) KnownParts = partsDone;
            if (linkStarted == default) { Restart(saveTimer); return; }
            var now = DateTime.UtcNow;
            KnownLinkSeconds = Math.Round((now - linkStarted).TotalSeconds);
            if (partsBuilt >= 8 && partsStarted != default)
                KnownSecondsPerPart = Math.Round((linkStarted - partsStarted).TotalSeconds / partsBuilt, 2);
            Restart(saveTimer);
        }

        static string Seconds(double s) =>
            s >= 90 ? Loc.F("UpdEta", (int)Math.Ceiling(s / 60)) : Loc.F("UpdEtaSeconds", Math.Max(5, (int)(Math.Ceiling(s / 5) * 5)));

        /// <summary>The exe waiting, put in place while the game is closed.</summary>
        void InstallReady()
        {
            if (readyExe == null) return;
            if (string.IsNullOrWhiteSpace(Cfg.VictoryExe)) Cfg.VictoryExe = Updater.DefaultExe;
            if (run != null)
            {
                UpdateUpdates();
                return;
            }
            var tag = readyTag;
            // Darner's darner.exe goes beside victory.exe: the launcher runs it from then on.
            try { Cfg.VictoryExe = Updater.Install(readyExe, Cfg.VictoryExe); }
            catch (Exception e)
            {
                updError = e.Message;
                Log(e.Message, LogLevel.Bad);
                UpdateUpdates();
                return;
            }
            readyExe = readyTag = null;
            updStep = "";
            Log(Loc.F("UpdDone", tag), LogLevel.Good);
            Toast(Loc.F("UpdDone", tag), LogLevel.Good);
            UpdateUpdates();
            _ = ReadInstalled();
            // A release may bring settings of its own; and a first build just finished.
            _ = ReloadCatalog();
        }

        /// <summary>The game closed: what waited for it.</summary>
        void UpdatesAfterGame()
        {
            // CNF wrote the game's own values at its start: "As in the game (High)" from now on.
            if (LarpLike) _ = LoadCatalog();
            if (readyExe != null) InstallReady();
            else if (updateAfterGame)
            {
                updateAfterGame = false;
                _ = Update();
            }
        }

        async Task ReloadCatalog()
        {
            await LoadCatalog();
            await ApplyFirstRunDefaults();
        }

        /// <summary>What the panel beside Play says of the build: the parts done, or the last step.</summary>
        string BuildStepText() =>
            linkStarted != default ? Loc.T(buildingCnf ? "UpdLinkingCnf" : "UpdLinking")
            : Loc.F("UpdParts", Math.Min(partsDone, parts), parts);

        /// <summary>How far the build is, 0 to 100, by time: elapsed over elapsed and left.</summary>
        double BuildPercent()
        {
            var elapsed = (DateTime.UtcNow - partsStarted).TotalSeconds;
            var left = BuildSecondsLeft();
            return Math.Min(99, 100 * elapsed / Math.Max(1, elapsed + left));
        }

        /// <summary>The time left for the panel beside Play: during the build counted from its
        /// parts and this PC's last build (<see cref="BuildSecondsLeft"/>); before it, rough: the
        /// clone/patch is about a minute.</summary>
        string UpdateEtaText()
        {
            if (!updating) return Loc.F("UpdEta", 1);
            if (Downloading)
            {
                var spent = (DateTime.UtcNow - dlStarted).TotalSeconds;
                return dlPct >= 2 && spent >= 2 ? Seconds(Math.Max(5, spent * (100 - dlPct) / dlPct)) : Loc.F("UpdEta", 1);
            }
            if (Compiling) return Seconds(BuildSecondsLeft());
            var build = updBuildStarted != default;
            var began = build ? updBuildStarted : updStarted;
            if (began == default) return Loc.F("UpdEta", 2);
            var elapsed = Math.Max(0, (DateTime.UtcNow - began).TotalSeconds);
            // Before the parts are counted: Darner's build is about seven minutes, larp's two.
            var budget = build ? (buildingCnf ? 150 : 420) : 90;
            var left = Math.Max(45, budget - elapsed);
            var minutes = Math.Min(10, Math.Max(1, (int)Math.Ceiling(left / 60)));
            return Loc.F("UpdEta", minutes);
        }

        /// <summary>"Could not check the releases", naming the engine whose releases were checked.</summary>
        string OfflineKey => IsCnf ? "UpdOfflineCnf" : "UpdOffline";

        void UpdateUpdates()
        {
            if (UpdInstalled == null) return;
            UpdInstalled.Text = IsCnf
                ? (installed.Known ? Loc.F("UpdInstalled", "CNF " + installed.Tag) + (Cnf.MenuFailed(installed.Tag) ? "  ·  " + Loc.T("UpdCnfOwnMenu") : "") :Loc.T(Cnf.Installed ? "UpdUnknown" : "MissingCnf"))
                : installed.Known
                ? Loc.F("UpdInstalled", installed.Tag) + "  ·  " + Loc.T(installed.Ours ? "UpdOurs" : installed.Name == installed.Tag ? "UpdOfficialBuild" : "UpdDevBuild")
                : Loc.T("UpdUnknown");
            var date = latest == null ? "" : latest.Published.ToLocalTime().ToString(Cfg.Lang == "ru" ? "d MMMM" : "MMMM d", new System.Globalization.CultureInfo(Cfg.Lang == "ru" ? "ru-RU" : "en-US"));
            UpdLatest.Text = checking ? Loc.T("UpdChecking")
                : latest == null ? Loc.T(OfflineKey)
                : Wanted() ? Loc.F("UpdLatest", latest.Tag, date)
                : Loc.T("UpdUpToDate") + "  ·  " + Loc.F("UpdLatest", latest.Tag, date);
            string status = updating ? updStep
                : readyExe != null ? Loc.F("UpdWaiting", readyTag)
                : updateAfterGame && latest != null ? Loc.F("UpdAvailable", latest.Tag)
                : updError;
            var bad = !updating && readyExe == null && status == updError && status.Length > 0;
            UpdStatus.Text = status;
            UpdStatus.Visibility = status.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdStatus.Foreground = (System.Windows.Media.Brush)FindResource(bad ? "Warn" : "PsCyan");
            // Under the build line on Home: a failure or a wait only. The steps of an update or of
            // the tools' install are on the card beside Play, and a line coming and going here
            // moved the heading above it.
            UpdateLine.Text = updating ? "" : status;
            UpdateLine.Foreground = UpdStatus.Foreground;
            UpdateLine.Visibility = !updating && status.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            BtnUpdNow.IsEnabled = !updating && Offered();
            BtnUpdCheck.IsEnabled = !checking && !updating;
            BtnUpdOfficial.IsEnabled = !updating && !IsCnf;
            UpdateState();
        }

        void UpdCheck_Click(object sender, RoutedEventArgs e) => _ = CheckUpdates(true);

        async void UpdNow_Click(object sender, RoutedEventArgs e)
        {
            if (latest == null) await CheckUpdates(true);
            if (Offered()) await Update();
        }

        async void UpdOfficial_Click(object sender, RoutedEventArgs e)
        {
            if (await Ask(Loc.T("OfficialTitle"), Loc.T("OfficialText"), new[] { Loc.T("Install"), Loc.T("Cancel") }, 1) != 0) return;
            if (latest == null) latest = await Updater.Latest();
            if (latest == null)
            {
                Toast(Loc.T("UpdOffline"), LogLevel.Warn);
                return;
            }
            var tag = latest.Tag;
            updating = true;
            updStarted = DateTime.UtcNow;
            updBuildStarted = default;
            compiled = 0;
            updError = "";
            UpdateUpdates();
            var got = await Updater.DownloadOfficial(latest, line => Dispatcher.BeginInvoke(new Action(() => OnUpdateLine(line, tag))));
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
            updating = false;
            if (got == null)
            {
                if (updError.Length == 0) updError = Loc.F("UpdErr_download", tag);
                Toast(updError, LogLevel.Warn);
                UpdateUpdates();
                return;
            }
            readyExe = got;
            readyTag = tag;
            InstallReady();
        }
    }
}
