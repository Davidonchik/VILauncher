// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VILauncher.Core;

namespace VILauncher
{
    /// <summary>
    /// One window, four tabs: Home (Play and a few quick settings), Game (every setting of the
    /// game's F1 menu), Settings (the launcher's own) and Log. The game's settings live in one file
    /// that the game's menu writes too, so both always show the same values.
    /// </summary>
    public partial class MainWindow : Window
    {
        // 2.0.1, or 2.0.1.3 for the third interface update on it (a new VIctory release).
        public static readonly string Version = Ver(Assembly.GetExecutingAssembly().GetName().Version);
        static string Ver(Version v) => v.Revision > 0 ? v.ToString(4) : v.ToString(3);

        public Config Cfg { get; }
        public ObservableCollection<LogEntry> LogEntries { get; } = new ObservableCollection<LogEntry>();
        public ObservableCollection<MenuTab> GameTabs { get; } = new ObservableCollection<MenuTab>();
        public ObservableCollection<MenuSetting> QuickItems { get; } = new ObservableCollection<MenuSetting>();

        /// <summary>On the home screen: the console's picture, DLSS, frame generation, mouse and keyboard.</summary>
        static readonly string[] QuickVars = { "VICTORY_MENU_CONSOLE", "VICTORY_MENU_DLSS", "VICTORY_MENU_FRAMEGEN", "VICTORY_MNK" };
        /// <summary>The same four on CNF (larp): its console, upscaler mode, frame generation, controls.</summary>
        static readonly string[] QuickVarsCnf = { "vil:console", "larp:upscaler_mode", "larp:frame_generation", "vil:controls" };

        // ------------------------------------------------------------------ the engine
        // The game runs on CNF (larp, by its releases: Core\Cnf.cs) or on Darner (built here with
        // our interface). Each has its own program, settings files and updates; the rest of the
        // window is the same for both.

        bool IsCnf => Cfg.IsCnf;
        /// <summary>The engine's program is in place.</summary>
        bool EngineReady => IsCnf ? Cnf.Installed : File.Exists(Cfg.VictoryExe);
        string EngineExe => IsCnf ? Cnf.Exe : Cfg.VictoryExe;
        string EngineName => IsCnf ? "CNF" : "Darner";
        /// <summary>Darner from v2026.12.08.01 on: larp's code under Darner's names (Updater.LarpBasedFrom).</summary>
        bool DarnerNew => !IsCnf && Updater.LarpBased(Cfg.VictoryExe);
        /// <summary>The engine is started and set as CNF is (larp's code): CNF, or the new Darner.
        /// Points Cnf's settings and start at the engine's program and folders.</summary>
        bool LarpLike
        {
            get
            {
                var darner = DarnerNew;
                Cnf.ForDarner = darner;
                Cnf.DarnerExe = Cfg.VictoryExe ?? "";
                return IsCnf || darner;
            }
        }
        string GameSettingsFile => LarpLike ? Cnf.UseSettingsIni : GameSettings.FilePath;
        Dictionary<string, string> ReadGameSettings() => LarpLike ? Cnf.Read() : GameSettings.Read();

        void WriteGameSettings(IDictionary<string, string> changes)
        {
            if (LarpLike) Cnf.Write(changes);
            else GameSettings.Write(changes);
        }

        /// <summary>The other engine picked in Settings: its program, settings and updates.</summary>
        async Task SwitchEngine()
        {
            if (run != null || warmup != null) return;
            writeTimer.Stop();
            FlushSettings();
            pending.Clear();
            latest = null;
            updError = updStep = "";
            skippedTag = null;
            WatchSettings();
            UpdateTexts();
            await LoadCatalog();
            await ApplyFirstRunDefaults();
            await ReadInstalled();
            Log(Loc.F("EngineNow", EngineName), LogLevel.Accent);
            if (!Shooting) await CheckUpdates(false);
        }

        /// <summary>A first start on CNF: what fits this PC, as Recommended gives it.</summary>
        static Dictionary<string, string> CnfPreset(HardwareProfile hw)
        {
            var rtx = hw.Nvidia && hw.RtxGen >= 20;
            var vram = hw.VramGb;
            var unknown = vram <= 0;
            var tiny = !unknown && vram <= 4;
            var veryTight = !unknown && vram <= 6;
            var tight = unknown || vram <= 8;
            var big = vram >= 12;
            var seriesX = rtx && hw.RtxGen >= 30 && vram >= 12;
            // "default" is what the title uses on its own: 1080p, full textures, reflex on,
            // first person off, frame generation off. The launcher's list has no explicit
            // values for those, so the preset names the default.
            var screen = hw.ScreenH >= 1440 ? "2560x1440" : hw.ScreenH >= 1080 ? "default" : "1280x720";
            // A small card on a large screen gets a smaller output window and a lower
            // render size; an 8 GB card at 1440p keeps the screen and renders 848x480.
            string res, mode;
            if (tiny)
            {
                res = hw.ScreenH >= 1440 ? "1280x720" : screen;
                mode = "balanced";
            }
            else if (veryTight)
            {
                res = hw.ScreenH >= 1440 ? "1664x936" : screen;
                mode = "balanced";
            }
            else if (tight)
            {
                res = screen;
                mode = screen == "2560x1440" ? "ultra performance" : "quality";
            }
            else
            {
                res = screen;
                mode = rtx && hw.RtxGen >= 30 ? "quality" : "balanced";
            }
            var lowEffects = !unknown && vram <= 8 && hw.ScreenH >= 1440;
            var highEffects = big;
            return new Dictionary<string, string>
            {
                ["vil:console"] = seriesX ? "series-x" : "series-s",
                ["opt:frame_rate"] = "60",
                ["opt:stream_budget"] = tiny ? "1500" : veryTight ? "2000" : tight ? "2500" : vram >= 16 ? "4000" : vram >= 12 ? "3500" : "default",
                ["larp:resolution"] = res,
                ["larp:upscaler"] = rtx ? "dlss" : "fsr",
                ["larp:upscaler_mode"] = mode,
                ["larp:upscaler_sharpening"] = tight ? "0.2" : "0.3",
                ["larp:frame_generation"] = hw.Nvidia && hw.RtxGen >= 40 ? "2x" : "default",
                ["larp:frame_generator"] = "default",
                ["larp:reflex"] = "default",
                ["larp:motion_blur"] = "off",
                ["larp:first_person"] = "default",
                ["larp:texture_detail"] = tiny ? "2 levels down" : veryTight ? "1 level down" : "default",
                ["larp:texture_streaming_quality"] = tiny || veryTight ? "low" : "default",
                ["larp:global_illumination_quality"] = highEffects ? "high" : lowEffects ? "low" : "default",
                ["larp:lighting_quality"] = highEffects ? "high" : lowEffects ? "low" : "default",
                ["larp:water_reflection_ssr"] = tight ? "off" : "default",
                ["larp:water_reflection_res_x"] = tiny ? "1024" : tight ? "2048" : "default",
                ["larp:water_reflection_res_y"] = tiny ? "512" : tight ? "1024" : "default",
                ["larp:lod_scale"] = tiny || veryTight ? "0.5" : "default",
                ["larp:small_cull_threshold"] = tiny || veryTight ? "2" : "default",
                ["vil:controls"] = "mnk",
                ["vil:prompts"] = "auto",
                ["ctl:keyboard_driving"] = "1",
            };
        }

        MenuCatalog catalog;
        int catalogLoads;
        readonly Dictionary<string, MenuSetting> byVar = new Dictionary<string, MenuSetting>();
        readonly Dictionary<string, string> pending = new Dictionary<string, string>();
        FileSystemWatcher watcher;

        GameRun run;
        bool restarting, changedWhileRunning, finding, reallyClose;
        bool gameShown, gameSeen;
        DateTime runStarted;
        DateTime? gameGoneSince, wrapperGoneSince;
        ShaderWarmup warmup;
        string warmLast = "", warmNote = "";
        bool warmFailed, prepStopLook, updateLook;
        readonly Stopwatch prepWatch = new Stopwatch();
        bool prepFrames;
        double prepTop = -1, prepTopW, prepTopH;
        readonly ConcurrentQueue<string> gameLines = new ConcurrentQueue<string>();

        readonly DispatcherTimer saveTimer, clockTimer, writeTimer, reloadTimer, windowTimer, logTimer;

        bool Shooting => App.ShotDir != null;

        public MainWindow()
        {
            Cfg = Config.Load();
            if (!File.Exists(Cfg.VictoryExe))
            {
                var found = Locate.Victory();
                if (found.Length > 0) Cfg.VictoryExe = found;
            }
            if (string.IsNullOrWhiteSpace(Cfg.VictoryExe) || !File.Exists(Cfg.VictoryExe))
                Cfg.VictoryExe = Updater.DefaultExe;
            Loc.I.Lang = Cfg.Lang;
            // Animations and the background slideshow are always on (no switch for them any more):
            // a config that had them off from before gets them back.
            Cfg.Animations = true;
            Cfg.Slideshow = true;
            Sfx.Enabled = Cfg.Sounds;

            InitializeComponent();
            DataContext = this;

            Icon = Core.Icon.WindowIcon();
            UpdateLogo();
            AboutLogo.Source = Core.Icon.Render(104);
            BootLogo.Source = Core.Icon.Render(296);
            LaunchLogo.Source = Core.Icon.Render(264);
            InitFrost();

            saveTimer = Timer(400, () => { if (!Shooting) Cfg.Save(); });
            clockTimer = Timer(5000, UpdateClock, repeat: true);
            writeTimer = Timer(250, FlushSettings);
            reloadTimer = Timer(300, ReloadSettings);
            windowTimer = Timer(500, WatchGameWindow, repeat: true);
            logTimer = Timer(200, FlushGameLines, repeat: true);

            Cfg.PropertyChanged += OnCfgChanged;
            Loaded += OnLoaded;
            SourceInitialized += (s, e) => Native.StyleWindow(new WindowInteropHelper(this).Handle);
            StateChanged += (s, e) => OnStateChanged();
            Closing += OnClosing;
            InitInput();
        }

        DispatcherTimer Timer(int ms, Action tick, bool repeat = false)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += (s, e) => { if (!repeat) t.Stop(); tick(); };
            return t;
        }

        static void Restart(DispatcherTimer t) { t.Stop(); t.Start(); }

        async void OnLoaded(object sender, RoutedEventArgs e)
        {
            Sfx.Init();
            UpdateClock();
            clockTimer.Start();
            logTimer.Start();
            StartAmbient();
            _ = LoadBackgrounds();
            if (Shooting) _ = BootFrames();
            var boot = RunBoot();
            Log(Loc.F("LogStart", Version), LogLevel.Accent);
            WatchSettings();
            await LoadCatalog();
            await ApplyFirstRunDefaults();
            UpdateTexts();
            // A newer launcher on GitHub: it is put in place before anything else (they come often).
            if (!Shooting && await UpdateSelf(await SelfUpdate.Check())) return;
            if (!Shooting)
            {
                InitUpdates();
                _ = CheckUpdates(false);
            }
            else _ = ReadInstalled();
            if (!File.Exists(Cfg.GameExe) && !Shooting) _ = FindGame(quiet: true);
            await boot;
            if (Shooting) await Shots();
            if (App.DemoTools != null) _ = EnsureTools();
        }

        /// <summary>A newer launcher: asked in a window with one button, Update (it cannot be put
        /// off: the launcher and the interface patch in it go together). Downloaded and started;
        /// this one closes. True when it did; after a failure, Retry or go on with this one.</summary>
        async Task<bool> UpdateSelf(SelfUpdate.Found found)
        {
            if (found == null) return false;
            Log(Loc.F("SelfUpdFound", found.Version, Version), LogLevel.Accent);
            await Ask(Loc.T("SelfUpdTitle"), Loc.F("SelfUpdText", Version, found.Tag.TrimStart('v')), new[] { Loc.T("SelfUpdButton") }, 0);
            while (true)
            {
                ShowLaunch(Loc.T("SelfUpdating"), Loc.F("SelfUpdatingNote", found.Tag.TrimStart('v')));
                string why = "";
                var ok = await SelfUpdate.Apply(found, line => why = line);
                if (ok)
                {
                    Log(Loc.F("SelfUpdDone", found.Tag), LogLevel.Good);
                    Application.Current.Shutdown();
                    return true;
                }
                HideLaunch();
                Log(Loc.T("SelfUpdFailed") + " " + why, LogLevel.Bad);
                if (await Ask(Loc.T("SelfUpdFailed"), why, new[] { Loc.T("SelfUpdRetry"), Loc.T("SelfUpdLater") }, 1) != 0) return false;
            }
        }

        async void OnClosing(object sender, CancelEventArgs e)
        {
            if (warmup != null) { try { warmup.Stop(); } catch { } }
            // The launcher reads the game's output: closing it would break the game's pipe.
            if (run != null && !reallyClose && !Shooting)
            {
                e.Cancel = true;
                var r = await Ask(Loc.T("RunningTitle"), Loc.T("RunningText"), new[] { Loc.T("Minimize"), Loc.T("CloseBoth") }, 0);
                if (r == 1) { reallyClose = true; run?.Stop(); Close(); }
                else WindowState = WindowState.Minimized;
                return;
            }
            saveTimer.Stop();
            writeTimer.Stop();
            updStop?.Cancel();
            if (!Shooting) { Cfg.Save(); FlushSettings(); }
            watcher?.Dispose();
        }

        // ------------------------------------------------------------------ launcher settings

        void OnCfgChanged(object sender, PropertyChangedEventArgs e)
        {
            Restart(saveTimer);
            switch (e.PropertyName)
            {
                case nameof(Config.Lang):
                    Loc.I.Lang = Cfg.Lang;
                    UpdateTexts();
                    break;
                case nameof(Config.Sounds):
                    Sfx.Enabled = Cfg.Sounds;
                    break;
                case nameof(Config.Animations):
                    StartAmbient();
                    break;
                case nameof(Config.Slideshow):
                    RestartSlideshow();
                    break;
                case nameof(Config.BackgroundDir):
                    _ = LoadBackgrounds();
                    break;
                case nameof(Config.VictoryExe):
                    UpdateState();
                    _ = LoadCatalog();
                    _ = ReadInstalled();
                    break;
                case nameof(Config.GameExe):
                    UpdateState();
                    break;
                case nameof(Config.Engine):
                    _ = SwitchEngine();
                    break;
            }
        }

        /// <summary>The heading wears the launcher's GTA VI mark.</summary>
        void UpdateLogo() => Logo.Source = Core.Icon.TopLogo();

        /// <summary>Texts set from code (bound texts follow the language by themselves).</summary>
        void UpdateTexts()
        {
            if (catalog != null)
            {
                foreach (var t in catalog.Tabs) t.RefreshTexts();
                foreach (var i in catalog.Items) i.RefreshTexts();
                // The tabs' names have new widths.
                if (GameTabPill != null) MoveGameTabPill(false);
            }
            VersionText.Text = Loc.F("VersionLine", Version);
            if (GameInfoText != null) GameInfoText.Text = Loc.T(IsCnf ? "GameInfoCnf" : "GameInfo");
            if (EngineTag != null) EngineTag.Text = IsCnf ? "CNF · LARP" : "DARNER";
            if (GrpUpdatesText != null) GrpUpdatesText.Text = Loc.T(IsCnf ? "GrpUpdatesCnf" : "GrpUpdates");
            if (RowLangText != null) RowLangText.Text = Loc.T(IsCnf ? "RowLangCnf" : "RowLang");
            if (OfficialRow != null) OfficialRow.Visibility = IsCnf ? Visibility.Collapsed : Visibility.Visible;
            UpdateState();
            UpdateUpdates();
        }

        void UpdateClock() => Clock.Text = DateTime.Now.ToString("HH:mm");

        string rowKey;

        /// <summary>What Play's row shows, as far as a change of it is worth a crossfade:
        /// Update | Skip, an update running, or anything else.</summary>
        string RowKey()
        {
            if (UpdateOffered()) return "offer";
            var victory = EngineReady;
            if ((updating || (checking && !victory)) && warmup == null && run == null) return "update";
            return "play";
        }

        /// <summary>Paths, the build line, the warning and the Play button. Play ⇄ Update | Skip ⇄
        /// an update running cross-fade instead of jumping.</summary>
        void UpdateState()
        {
            if (BtnPlay == null) return;
            if (PlayWrap.IsVisible && BtnPlay.ActualWidth > 0) playWidth = BtnPlay.ActualWidth;
            // Mid-morph the row is the animation's: what changed meanwhile is shown at its end.
            if (morphing) { morphPending = true; return; }
            var key = RowKey();
            var before = rowKey;
            rowKey = key;
            if (before == "offer" && key != "offer" && Motion && UpdateSplit.IsVisible) MorphFromOffer(UpdateStateNow);
            // Play ⇄ the update running: the one pill, its light and card fading around it.
            else if (Motion && PlayWrap.IsVisible && ((before == "play" && key == "update") || (before == "update" && key == "play")))
                MorphPlayUpdate(key == "update", UpdateStateNow);
            else if (before != null && before != key) CrossfadeRow(UpdateStateNow);
            else UpdateStateNow();
        }

        void UpdateStateNow()
        {
            bool victory = EngineReady, game = File.Exists(Cfg.GameExe);
            SetMark(GameMark, game);

            // A new release: Update | Skip stand where Play does (Install, alone, with no victory.exe).
            var offered = UpdateOffered();
            var swapped = offered != (UpdateSplit.Visibility == Visibility.Visible);
            var hadFocus = swapped && (BtnPlay.IsKeyboardFocused || BtnUpdate.IsKeyboardFocusWithin || BtnSkip.IsKeyboardFocused);
            UpdateSplit.Visibility = offered ? Visibility.Visible : Visibility.Collapsed;
            PlayWrap.Visibility = offered ? Visibility.Collapsed : Visibility.Visible;
            if (offered)
            {
                UpdateMainText.Text = Loc.T(victory ? "UpdNow" : "UpdInstallShort");
                UpdateMainTag.Text = victory ? Loc.F("UpdTo", latest.Tag) : EngineName + " " + latest.Tag;
                BtnSkip.Visibility = victory ? Visibility.Visible : Visibility.Collapsed;
                // Install alone (nothing to skip to): a whole pill, Play's own shape.
                Nav.SetRound(BtnUpdate, victory ? 0 : 1);
                BtnUpdate.MinWidth = victory ? 230 : playWidth;
            }
            if (hadFocus && Nav.GetKeys(this)) FocusHome();

            if (victory)
            {
                // The release it is, and whether it carries our interface (else the file's date).
                var culture = new CultureInfo(Cfg.Lang == "ru" ? "ru-RU" : "en-US");
                BuildText.Text = IsCnf
                    ? Loc.F("BuildLineCnf", installed.Known ? installed.Tag : File.GetLastWriteTime(EngineExe).ToString("d MMMM yyyy", culture)) + CnfPipesReady()
                    : installed.Known
                    ? Loc.F("BuildLine", installed.Tag + (installed.Ours ? "  ·  " + Loc.T("UpdOurs") : ""))
                    : Loc.F("BuildLine", File.GetLastWriteTime(Cfg.VictoryExe).ToString("d MMMM yyyy", culture));
            }
            BuildText.Visibility = victory ? Visibility.Visible : Visibility.Collapsed;

            var busy = updating || readyExe != null || updateAfterGame || checking;
            string problem = null;
            if (!game) problem = Loc.T("MissingGame");
            // Not installed, and no release found to install: "press Install" would point at nothing.
            else if (!victory && !busy && !offered) problem = updError.Length > 0 ? updError : latest == null ? Loc.T(OfflineKey) : Loc.T(IsCnf ? "MissingCnf" : "MissingVictory");
            ProblemText.Text = problem ?? "";
            Problem.Visibility = problem != null && run == null ? Visibility.Visible : Visibility.Collapsed;

            if (run != null)
            {
                if (prepStopLook) PrepStopLook(false);
                PrepStopLayer.BeginAnimation(OpacityProperty, null);
                PrepStopLayer.Opacity = 0;
                PrepStopLayer.Visibility = Visibility.Collapsed;
                PlayText.BeginAnimation(OpacityProperty, null);
                PlayGlyph.BeginAnimation(OpacityProperty, null);
                BtnPlay.Style = (Style)FindResource("PlayButton");
                BtnPlay.IsEnabled = true;
                PlayGlyph.Visibility = Visibility.Collapsed;
                PlayText.Text = Loc.T(restarting ? "Restarting" : "StopShort");
                PrepPanel.Visibility = Visibility.Collapsed;
                PrepAgain.Visibility = Visibility.Collapsed;
                PrepLook(false);
                PrepStopLook(BtnPlay.IsMouseOver);
                if (CnfPreparing) CnfPrepPanel();
                return;
            }
            CnfTaskbar();
            // A first update (or a missing victory.exe) takes the same card and light as a
            // preload: the same ring runs while it downloads/builds, with the step beside it.
            var updateBusy = updating || (checking && !victory);
            if (updateBusy && warmup == null)
            {
                if (!updateLook)
                {
                    updateLook = true;
                    if (prepStopLook) PrepStopLook(false);
                    PrepStopLayer.BeginAnimation(OpacityProperty, null);
                    PrepStopLayer.Opacity = 0;
                    PrepStopLayer.Visibility = Visibility.Collapsed;
                    PlayText.BeginAnimation(OpacityProperty, null);
                    PlayGlyph.BeginAnimation(OpacityProperty, null);
                    BtnPlay.Style = (Style)FindResource("PlayButton");
                    PrepLook(true);
                }
                BtnPlay.IsEnabled = true;
                BtnPlay.ToolTip = Loc.T(IsCnf ? "UpdButtonHintCnf" : "UpdButtonHint");
                PlayGlyph.Visibility = Visibility.Collapsed;
                PlayText.Text = Loc.T("UpdButton");
                PrepPanel.Visibility = Visibility.Visible;
                PrepPanel.ToolTip = updStep.Length > 0 ? updStep : null;
                PrepStage.Text = Loc.T(installingTools ? "ToolsPanelTitle" : updating ? (IsCnf ? "UpdTitleCnf" : "UpdTitle") : "UpdCheckingTitle");
                PrepCount.Text = Compiling ? BuildStepText() : updStep.Length > 0 ? updStep : Loc.T("UpdPleaseWait");
                PrepEta.Text = UpdateEtaText();
                PrepEta.Visibility = Visibility.Visible;
                PrepElapsed.Text = Loc.T("UpdBackground");
                PrepElapsed.Visibility = Visibility.Visible;
                PrepAgain.Visibility = Visibility.Collapsed;
                // During the build itself: how far it is.
                PrepBar.Visibility = Compiling || Downloading ? Visibility.Visible : Visibility.Collapsed;
                if (Compiling) PrepBar.Value = BuildPercent();
                else if (Downloading) PrepBar.Value = dlPct;
                UpdateLine.Visibility = Visibility.Collapsed;
                return;
            }
            if (updateLook)
            {
                updateLook = false;
                PrepLook(false);
                PrepPanel.Visibility = Visibility.Collapsed;
                PrepAgain.Visibility = Visibility.Collapsed;
                PrepBar.Visibility = Visibility.Visible;
            }
            if (warmup != null)
            {
                BtnPlay.IsEnabled = true;
                PrepPanel.Visibility = Visibility.Visible;
                PrepAgain.Visibility = Visibility.Collapsed;
                PrepEta.Visibility = Visibility.Visible;
                PrepElapsed.Visibility = Visibility.Visible;
                PrepStopLook(BtnPlay.IsMouseOver);
                return;
            }
            if (offered)
            {
                PrepPanel.Visibility = Visibility.Collapsed;
                PrepAgain.Visibility = Visibility.Collapsed;
                return;
            }
            if (prepStopLook) PrepStopLook(false);
            PlayText.BeginAnimation(OpacityProperty, null);
            PlayGlyph.BeginAnimation(OpacityProperty, null);
            BtnPlay.ClearValue(FrameworkElement.ToolTipProperty);
            BtnPlay.IsEnabled = victory && game;
            PlayGlyph.Visibility = Visibility.Collapsed;
            PlayText.Text = Loc.T("Play");
            PrepLook(false);
            if (victory && game && WarmNeeded() && warmNote.Length > 0)
            {
                PrepPanel.Visibility = Visibility.Visible;
                PrepAgain.Content = Loc.T(warmFailed ? "WarmRetry" : "WarmResume");
                PrepAgain.Visibility = Visibility.Visible;
                PrepEta.Visibility = Visibility.Collapsed;
                PrepElapsed.Visibility = Visibility.Collapsed;
            }
            else
            {
                PrepPanel.Visibility = Visibility.Collapsed;
                PrepAgain.Visibility = Visibility.Collapsed;
                PrepEta.Visibility = Visibility.Visible;
                PrepElapsed.Visibility = Visibility.Visible;
            }
        }

        void Play_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (warmup != null || run != null) PrepStopLook(true);
        }

        void Play_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (prepStopLook) PrepStopLook(false);
        }

        /// <summary>Under the pointer the pill turns red with the stop square, fading in over
        /// whatever was under it (the loading light, or "Playing"); away from it, it fades back.</summary>
        void PrepStopLook(bool on)
        {
            if (BtnPlay == null || prepStopLook == on) return;
            prepStopLook = on;
            void ScaleLight(double to)
            {
                if (!(PrepLight.RenderTransform is ScaleTransform s)) return;
                var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                s.BeginAnimation(ScaleTransform.ScaleXProperty,
                    new DoubleAnimation(s.ScaleX, to, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
                s.BeginAnimation(ScaleTransform.ScaleYProperty,
                    new DoubleAnimation(s.ScaleY, to, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            }
            if (on)
            {
                if (BtnPlay.Style != (Style)FindResource("PrepPlainButton"))
                    BtnPlay.Style = (Style)FindResource("PrepPlainButton");
                ScaleLight(0.95);
                PrepLight.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(PrepLight.Opacity, 0, TimeSpan.FromMilliseconds(180))
                    {
                        EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                    });
                PrepStopLayer.Visibility = Visibility.Visible;
                var from = PrepStopLayer.Opacity;
                PrepStopLayer.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(170))
                    {
                        EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                    });
                PlayText.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(90)));
                BtnPlay.ToolTip = Loc.T(run != null ? "StopGameHint" : "WarmStopHint");
            }
            else
            {
                PlayText.BeginAnimation(OpacityProperty, null);
                if (warmup != null)
                {
                    ScaleLight(1);
                    PrepLight.BeginAnimation(OpacityProperty,
                        new DoubleAnimation(PrepLight.Opacity, 1, TimeSpan.FromMilliseconds(180))
                        {
                            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                        });
                }
                var fade = new DoubleAnimation(PrepStopLayer.Opacity, 0, TimeSpan.FromMilliseconds(180))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                };
                fade.Completed += (s, e) =>
                {
                    if (prepStopLook) return;
                    PrepStopLayer.BeginAnimation(OpacityProperty, null);
                    PrepStopLayer.Opacity = 0;
                    PrepStopLayer.Visibility = Visibility.Collapsed;
                    BtnPlay.Style = (Style)FindResource("PlayButton");
                };
                PrepStopLayer.BeginAnimation(OpacityProperty, fade);
                if (warmup != null) BtnPlay.ToolTip = Loc.T("WarmStopHint");
                else BtnPlay.ClearValue(FrameworkElement.ToolTipProperty);
            }
        }

        void SetMark(TextBlock mark, bool ok)
        {
            mark.Text = ok ? "" : "";
            mark.Foreground = (System.Windows.Media.Brush)FindResource(ok ? "Good" : "Bad");
        }

        // ------------------------------------------------------------------ game settings

        async Task LoadCatalog()
        {
            var load = ++catalogLoads;
            var c = LarpLike ? Cnf.Catalog() : await MenuCatalog.Load(Cfg.VictoryExe);
            if (load != catalogLoads) return;   // a newer load started meanwhile
            foreach (var s in byVar.Values) s.Changed -= OnSettingChanged;
            byVar.Clear();
            foreach (var s in c.Items)
            {
                if (byVar.ContainsKey(s.Var)) continue;
                byVar[s.Var] = s;
                s.Changed += OnSettingChanged;
            }
            catalog = c;
            LoadValues(ReadGameSettings());
            GameTabs.Clear();
            ArrangeTabs();
            QuickItems.Clear();
            foreach (var v in LarpLike ? QuickVarsCnf : QuickVars)
                if (byVar.TryGetValue(v, out var s)) QuickItems.Add(s);
        }

        void LoadValues(Dictionary<string, string> file)
        {
            foreach (var s in byVar.Values)
                s.Load(file.TryGetValue(s.Var, out var v) ? v : null);
        }

        bool Shown(MenuSetting s)
        {
            if (s.Opens) return false;   // the key bindings: only in the game, where the keys are
            if (s.Only is KeyValuePair<string, string> only)
                return byVar.TryGetValue(only.Key, out var other) && other.Value == only.Value;
            return true;
        }

        /// <summary>The Game tab's cards and rows, changed in place so focus stays where it is.</summary>
        void ArrangeTabs()
        {
            if (catalog == null) return;
            var tabs = new List<MenuTab>();
            foreach (var t in catalog.Tabs)
            {
                var items = catalog.Items.Where(i => i.Tab == t.Id && byVar.TryGetValue(i.Var, out var s) && s == i && Shown(i)).ToList();
                Sync(t.Items, items);
                if (items.Count > 0) tabs.Add(t);
            }
            // One tab at a time: the one picked last (by its number, kept across reloads), else the first.
            if (!tabs.Any(t => t.Id == gameTab) && tabs.Count > 0) gameTab = tabs[0].Id;
            foreach (var t in catalog.Tabs) t.Selected = t.Id == gameTab;
            Sync(GameTabs, tabs);
            MoveGameTabPill(false);
        }

        int gameTab = -1;

        void GameTab_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is MenuTab t)
            {
                var changed = gameTab != t.Id;
                gameTab = t.Id;
                foreach (var other in GameTabs) other.Selected = other == t;
                if (changed)
                {
                    MoveGameTabPill(true);
                    ShowGameCard(t);
                }
            }
            Sfx.Play(Sound.Toggle);
        }

        void GameTabStrip_SizeChanged(object sender, SizeChangedEventArgs e) => MoveGameTabPill(false);

        /// <summary>The white pill under the picked tab: sliding there (its width too), or put there
        /// at once (a new list, a new size, the language changed).</summary>
        void MoveGameTabPill(bool animate)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var tab = GameTabs.FirstOrDefault(t => t.Selected);
                var holder = tab == null ? null : GameTabStrip.ItemContainerGenerator.ContainerFromItem(tab) as FrameworkElement;
                if (holder == null || !holder.IsVisible || holder.ActualWidth <= 0)
                {
                    GameTabPill.Opacity = 0;
                    return;
                }
                var at = holder.TransformToAncestor(GameTabArea).Transform(new Point(0, 0));
                var first = GameTabPill.Opacity == 0;
                var ms = animate && !first && !Shooting ? 320 : 1;
                Go(GameTabPill, Canvas.LeftProperty, at.X, ms, ease: EaseOutStrong);
                Go(GameTabPill, Canvas.TopProperty, at.Y, ms, ease: EaseOutStrong);
                Go(GameTabPill, WidthProperty, holder.ActualWidth, ms, ease: EaseOutStrong);
                GameTabPill.Height = holder.ActualHeight;
                GameTabPill.Opacity = 1;
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        /// <summary>The picked tab's card comes in: from a little lower, fading in.</summary>
        void ShowGameCard(MenuTab tab)
        {
            if (Shooting) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!(GameCards.ItemContainerGenerator.ContainerFromItem(tab) is ContentPresenter cp)) return;
                if (VisualTreeHelper.GetChildrenCount(cp) == 0 || !(VisualTreeHelper.GetChild(cp, 0) is FrameworkElement card)) return;
                var shift = Shift(card);
                Go(card, OpacityProperty, 1, 260, from: 0, ease: EaseOut);
                Go(shift, TranslateTransform.YProperty, 0, 380, from: 16, ease: EaseOutStrong);
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        static void Sync<T>(ObservableCollection<T> have, List<T> want)
        {
            for (int i = have.Count - 1; i >= 0; i--)
                if (!want.Contains(have[i])) have.RemoveAt(i);
            for (int i = 0; i < want.Count; i++)
                if (i >= have.Count || !Equals(have[i], want[i])) have.Insert(i, want[i]);
        }

        void OnSettingChanged(MenuSetting s)
        {
            pending[s.Var] = s.Value;
            // Mouse and keyboard work only with the cursor captured.
            if (s.Var == "VICTORY_MNK" && s.IsOn && byVar.TryGetValue("VICTORY_MOUSE_CAPTURE", out var capture) && !capture.IsOn)
                capture.IsOn = true;
            if (catalog != null && catalog.Items.Any(i => i.Only?.Key == s.Var)) ArrangeTabs();
            Restart(writeTimer);
            if (run != null && !changedWhileRunning)
            {
                changedWhileRunning = true;
                Toast(Loc.T("ChangedNote"), LogLevel.Info);
            }
        }

        void FlushSettings()
        {
            if (pending.Count == 0 || Shooting) return;
            try
            {
                WriteGameSettings(pending);
                pending.Clear();
            }
            catch (Exception ex)
            {
                // The game may be writing it this moment: try again shortly.
                Log(ex.Message, LogLevel.Warn);
                Restart(writeTimer);
            }
        }

        /// <summary>The game's menu saved: show what it wrote.</summary>
        void ReloadSettings()
        {
            if (catalog == null) return;
            if (pending.Count > 0) { Restart(reloadTimer); return; }
            LoadValues(ReadGameSettings());
            ArrangeTabs();
        }

        void WatchSettings()
        {
            watcher?.Dispose();
            watcher = null;
            try
            {
                var dir = Path.GetDirectoryName(GameSettingsFile);
                Directory.CreateDirectory(dir);
                var name = Path.GetFileName(GameSettingsFile);
                bool Ours(string n) => string.Equals(n, name, StringComparison.OrdinalIgnoreCase);
                void Poke() => Dispatcher.BeginInvoke(new Action(() => Restart(reloadTimer)));
                watcher = new FileSystemWatcher(dir)
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                    IncludeSubdirectories = false,
                };
                watcher.Changed += (s, e) => { if (Ours(e.Name)) Poke(); };
                watcher.Created += (s, e) => { if (Ours(e.Name)) Poke(); };
                watcher.Deleted += (s, e) => { if (Ours(e.Name)) Poke(); };
                watcher.Renamed += (s, e) => { if (Ours(e.Name) || Ours(e.OldName)) Poke(); };
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Log(ex.Message, LogLevel.Warn); }
        }

        /// <summary>The first start turns the game's mouse and keyboard on, unless the file says otherwise.</summary>
        /// <summary>The first start fills in a preset for this PC's card and screen, but only
        /// when the game's settings file is new: a file already there is the player's own.</summary>
        async Task ApplyFirstRunDefaults()
        {
            if (LarpLike)
            {
                // CNF: once, unless the player already has a settings.ini of their own.
                if (Cfg.CnfDefaultsApplied || catalog == null || Shooting) return;
                Cfg.CnfDefaultsApplied = true;
                Cfg.Save();
                if (File.Exists(Cnf.UseSettingsIni)) return;
                var hwc = await Task.Run(() => HardwareProfile.Detect());
                ApplyValues(CnfPreset(hwc));
                return;
            }
            if (Cfg.GameDefaultsApplied || catalog == null || Shooting) return;
            Cfg.GameDefaultsApplied = true;
            Cfg.Save();
            var file = GameSettings.Read();
            if (file.Count == 0)
            {
                var hw = await Task.Run(() => HardwareProfile.Detect());
                ApplyPreset(RecommendedPreset.Build(hw), false);
                return;
            }
            if (!file.ContainsKey("VICTORY_MNK") && byVar.TryGetValue("VICTORY_MNK", out var mnk)) mnk.IsOn = true;
        }

        void ApplyPreset(RecommendedPreset preset, bool notify)
        {
            ApplyValues(preset.Values);
            if (notify) Toast(Loc.F("RecApplied", preset.Summary), LogLevel.Good);
        }

        void ApplyValues(IDictionary<string, string> values)
        {
            foreach (var kv in values)
            {
                if (!byVar.TryGetValue(kv.Key, out var setting)) continue;
                if (!setting.Values.Any(v => v.Value == kv.Value)) continue;
                setting.Set(kv.Value);
            }
            FlushSettings();
        }

        async void Recommend_Click(object sender, RoutedEventArgs e)
        {
            var hw = await Task.Run(() => HardwareProfile.Detect());
            var preset = RecommendedPreset.Build(hw);
            if (LarpLike) ApplyValues(CnfPreset(hw));
            else ApplyValues(preset.Values);
            Toast(Loc.F("RecApplied", preset.Summary), LogLevel.Good);
        }

        void Toggle_Click(object sender, RoutedEventArgs e) => Sfx.Play(Sound.Toggle);

        void Step(object sender, int by)
        {
            if ((sender as FrameworkElement)?.DataContext is MenuSetting s)
            {
                s.Step(by);
                Sfx.Play(Sound.Toggle);
            }
        }

        void StepPrev_Click(object sender, RoutedEventArgs e) => Step(sender, -1);
        void StepNext_Click(object sender, RoutedEventArgs e) => Step(sender, 1);
        void Quick_Click(object sender, RoutedEventArgs e) => Step(sender, 1);

        async void ResetGame_Click(object sender, RoutedEventArgs e)
        {
            if (catalog == null) return;
            if (await Ask(Loc.T("ResetAllTitle"), Loc.T("ResetAllText"), new[] { Loc.T("ResetAll"), Loc.T("Cancel") }, 1) != 0) return;
            writeTimer.Stop();
            pending.Clear();
            if (Shooting) return;
            try { WriteGameSettings(byVar.Keys.ToDictionary(k => k, k => (string)null)); }
            catch (Exception ex) { Toast(ex.Message, LogLevel.Bad); }
            LoadValues(ReadGameSettings());
            ArrangeTabs();
        }

        void OpenGameFile_Click(object sender, RoutedEventArgs e)
        {
            FlushSettings();
            // CNF: its folder (settings.ini sits two folders down, beside the saves; options.ini and controls.ini here).
            if (IsCnf) { Directory.CreateDirectory(Cnf.Home); Proc.Open(Cnf.Home); return; }
            Proc.Open(File.Exists(GameSettings.FilePath) ? GameSettings.FilePath : Path.GetDirectoryName(GameSettings.FilePath));
        }

        // ------------------------------------------------------------------ the game

        void StartWarm()
        {
            var w = new ShaderWarmup();
            w.Line += line => Dispatcher.BeginInvoke(new Action(() => OnWarmLine(line)));
            w.Error += line => Dispatcher.BeginInvoke(new Action(() => Log(line, LogLevel.Info)));
            w.Exited += code => Dispatcher.BeginInvoke(new Action(() => OnWarmExit(w, code)));
            warmup = w;
            warmNote = warmLast = "";
            warmFailed = false;
            PlayText.Text = "0%";
            PlayGlyph.Visibility = Visibility.Collapsed;
            PrepPanel.Visibility = Visibility.Visible;
            PrepPanel.ToolTip = null;
            PrepStage.Text = Loc.T("PrepStarting");
            PrepCount.Text = "";
            PrepEta.Text = Loc.T("PrepEtaSoon");
            PrepElapsed.Text = Loc.F("PrepElapsed", "0:00");
            PrepBegin();
            PrepEta.Visibility = Visibility.Visible;
            PrepElapsed.Visibility = Visibility.Visible;
            PrepAgain.Visibility = Visibility.Collapsed;
            PrepBar.Value = 0;
            PrepLook(true);
            BtnPlay.IsEnabled = true;
            BtnPlay.ToolTip = Loc.T("WarmStopHint");
            PrepStopLook(BtnPlay.IsMouseOver);
            Log(Loc.T("WarmRunning"), LogLevel.Accent);
            if (!w.Start(Cfg.VictoryExe, Cfg.GameExe, Math.Max(1, Environment.ProcessorCount / 2)))
            {
                warmup = null;
                warmFailed = true;
                warmNote = Loc.T("WarmFailedPlay");
                PrepStage.Text = Loc.T("WarmFailed");
                PrepLook(false);
                UpdateState();
                Toast(Loc.T("WarmFailed"), LogLevel.Bad);
            }
        }

        void PrepAgain_Click(object sender, RoutedEventArgs e)
        {
            if (warmup == null) StartWarm();
        }

        void StopWarm()
        {
            if (warmup == null) return;
            try { warmup.Stop(); } catch { }
        }

        /// <summary>The light around Play while shaders are prepared: one glowing dash that runs
        /// around the pill, stretching and shrinking as it goes.</summary>
        void PrepLook(bool on)
        {
            if (on)
            {
                PrepLight.BeginAnimation(OpacityProperty, null);
                PrepLight.Visibility = Visibility.Visible;
                PrepLight.Opacity = 1;
                if (PrepLight.RenderTransform is ScaleTransform s)
                {
                    s.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    s.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    s.ScaleX = s.ScaleY = 1;
                }
                PrepHalo.Visibility = Visibility.Visible;
                PrepGlow.Visibility = Visibility.Visible;
                if (!prepFrames)
                {
                    CompositionTarget.Rendering += PrepFrame;
                    prepFrames = true;
                }
                prepWatch.Restart();
                PrepTick();
            }
            else
            {
                if (prepFrames)
                {
                    CompositionTarget.Rendering -= PrepFrame;
                    prepFrames = false;
                }
                PrepLight.BeginAnimation(OpacityProperty, null);
                PrepLight.Visibility = Visibility.Collapsed;
                PrepLight.Opacity = 0;
                if (PrepLight.RenderTransform is ScaleTransform s)
                {
                    s.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    s.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                    s.ScaleX = s.ScaleY = 1;
                }
                PrepGlow.Visibility = Visibility.Collapsed;
                PrepHalo.Visibility = Visibility.Collapsed;
                PrepGlow.Opacity = 0.9;
                PrepGlow.StrokeDashOffset = 0;
                PrepHalo.Opacity = 0;
            }
        }

        void PrepFrame(object sender, EventArgs e) => PrepTick();

        void PrepTick()
        {
            if (PrepLight.Visibility != Visibility.Visible) return;
            var t = prepWatch.Elapsed.TotalSeconds;
            var w = PrepGlow.ActualWidth > 1 ? PrepGlow.ActualWidth : 270;
            var h = PrepGlow.ActualHeight > 1 ? PrepGlow.ActualHeight : 72;
            const double r = 36;
            var perimeter = 2 * (w - 2 * r) + 2 * (h - 2 * r) + 2 * Math.PI * r;
            var cycle = Math.Max(1, perimeter / Math.Max(1, PrepGlow.StrokeThickness));
            var u = (t % 2.4) / 2.4;
            var head = 1.3 * u * u * u - 3.3 * u * u + 3.0 * u;
            var tail = 0.0;
            const double chaseAt = 0.5;
            if (u > chaseAt)
            {
                var s = (u - chaseAt) / (1 - chaseAt);
                tail = 0.35 * s + 0.65 * s * s;
            }
            var len = Math.Max(0, head - tail);
            var dash = Math.Max(0.01, len * cycle);
            PrepGlow.StrokeDashArray = new DoubleCollection { dash, Math.Max(1, cycle - dash) };
            PrepGlow.StrokeDashOffset = -(((PrepTopCenter(w, h) + tail) % 1.0) * cycle);
            var glow = 0.5 + 0.5 * Math.Sin(t * 2.8);
            PrepGlow.Opacity = 0.62 + 0.38 * glow;
            PrepHalo.Opacity = 0.14 + 0.24 * glow;
        }

        /// <summary>The top centre of the pill as a fraction of its edge, where a run begins.</summary>
        double PrepTopCenter(double w, double h)
        {
            if (prepTop >= 0 && Math.Abs(prepTopW - w) < 0.5 && Math.Abs(prepTopH - h) < 0.5) return prepTop;
            var geo = PathGeometry.CreateFromGeometry(new RectangleGeometry(new Rect(0, 0, w, h), 36, 36));
            var best = 0.0;
            var nearest = double.MaxValue;
            for (int i = 0; i <= 1000; i++)
            {
                var f = i / 1000.0;
                geo.GetPointAtFractionLength(f, out var p, out _);
                var d = Math.Abs(p.X - w / 2) + Math.Abs(p.Y);
                if (d < nearest) { nearest = d; best = f; }
            }
            prepTop = best;
            prepTopW = w;
            prepTopH = h;
            return best;
        }

        /// <summary>The steps of `darner preload` (Darner's main.rs, Command::Preload), as its lines
        /// tell them: the shaders translated, the pipelines made, then the loading and slow ones put
        /// into the pipeline library, and the library saved.</summary>
        enum PrepStep { Starting, Shaders, Pipelines, Library, Saving }

        /// <summary>The step now; when this preload began (the time spent shown, one clock for all
        /// of it); when the step began (its rate and time left); the tick that keeps both going
        /// between Darner's lines; the things of the step to make, those done, the lines
        /// warm-done.txt had when the pipelines began, and the round of a retry.</summary>
        PrepStep prepStep;
        DateTime warmClock, stepClock;
        DispatcherTimer prepTick;
        long prepAll, prepDone, prepBaseline;
        string prepRound = "";

        /// <summary>A new preload: its clock starts and the tick with it.</summary>
        void PrepBegin()
        {
            prepStep = PrepStep.Starting;
            warmClock = stepClock = DateTime.UtcNow;
            prepAll = prepDone = prepBaseline = 0;
            prepRound = "";
            etaShown = -1;
            prepSamples.Clear();
            stepTrace.Clear();
            shaderFiles = 0;
            prepCurves = StepTimes.Load();
            if (prepTick == null) prepTick = Timer(1000, PrepTickSecond, repeat: true);
            prepTick.Start();
        }

        /// <summary>How each step went the last time it ran to its end (StepTimes), and how this
        /// one goes: seconds since it began and its share done at each count. The files of the
        /// shaders are the count their curve is kept with (the same files each time).</summary>
        Dictionary<string, StepTimes.Curve> prepCurves = new Dictionary<string, StepTimes.Curve>();
        readonly List<(double Seconds, double Percent)> stepTrace = new List<(double, double)>();
        long shaderFiles;

        static string StepKey(PrepStep step) =>
            step == PrepStep.Shaders ? "shaders" : step == PrepStep.Pipelines ? "pipelines" : step == PrepStep.Library ? "library" : null;

        long StepCount => prepStep == PrepStep.Shaders ? shaderFiles : prepAll;

        /// <summary>The step now ends: if it ran to its end, its curve is kept for the next time.</summary>
        void KeepStep()
        {
            var key = StepKey(prepStep);
            var curve = key == null ? null : StepTimes.Record(stepTrace, StepCount);
            stepTrace.Clear();
            if (curve == null) return;
            prepCurves[key] = curve;
            StepTimes.Save(prepCurves);
        }

        /// <summary>The curve of the last run of this step, if it was of the same work.</summary>
        StepTimes.Curve StepCurve()
        {
            var key = StepKey(prepStep);
            return key != null && prepCurves.TryGetValue(key, out var c) && StepTimes.Fits(c, StepCount) ? c : null;
        }

        /// <summary>The step <paramref name="step"/> begins (nothing if it runs already).</summary>
        void Step(PrepStep step)
        {
            if (step == prepStep) return;
            KeepStep();
            prepStep = step;
            // The shaders begin with the process: their clock is the preload's.
            stepClock = step == PrepStep.Shaders ? warmClock : DateTime.UtcNow;
            prepAll = prepDone = 0;
            prepRound = "";
            etaShown = -1;
            prepSamples.Clear();
            PrepStage.Text = StepTitle(step);
            PrepBar.Value = 0;
            PlayText.Text = "0%";
            PrepEta.Text = Loc.T(step == PrepStep.Saving ? "PrepAlmost" : "PrepEtaSoon");
        }

        static string StepTitle(PrepStep step)
        {
            switch (step)
            {
                case PrepStep.Shaders: return Loc.F("PrepStepOf", Loc.T("PrepShaders"), 1);
                case PrepStep.Pipelines: return Loc.F("PrepStepOf", Loc.T("PrepPipelines"), 2);
                case PrepStep.Library: return Loc.F("PrepStepOf", Loc.T("PrepLibrary"), 3);
                case PrepStep.Saving: return Loc.F("PrepStepOf", Loc.T("PrepSaving"), 3);
                default: return Loc.T("PrepStarting");
            }
        }

        double StepSeconds => (DateTime.UtcNow - stepClock).TotalSeconds;

        void OnWarmLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            warmLast = line;
            PrepPanel.ToolTip = line;
            Log(line, LogLevel.Info);
            line = line.Trim();

            Match m;
            // 1. Shaders: "25000 shaders in the cache, file 812 of 2410 (33 %, 41 % of bytes), 173 s".
            if ((m = Regex.Match(line, @"^(\d+) shaders in the cache, file (\d+) of (\d+) \((\d+) %, (\d+) % of bytes\), (\d+) s")).Success)
            {
                Step(PrepStep.Shaders);
                var shaders = long.Parse(m.Groups[1].Value);
                var file = int.Parse(m.Groups[2].Value);
                var files = int.Parse(m.Groups[3].Value);
                // By the bytes read: the files are of very different sizes.
                var percent = double.Parse(m.Groups[5].Value);
                shaderFiles = files;
                Sample(shaders, percent);
                PrepCount.Text = Loc.F("PrepFile", file, files) + " · " + Loc.F("PrepShadersN", shaders.ToString("N0")) + RateText();
                ShowPrep(percent);
                return;
            }
            // The shaders' last line: "N shaders in the cache (A new, B from the cache), F do not
            // translate, S s" (before v2026.12.04: without the brackets).
            if ((m = Regex.Match(line, @"^(\d+) shaders in the cache(?: \([^)]*\))?, (\d+) do not translate, (\d+) s")).Success)
            {
                Step(PrepStep.Shaders);
                var shaders = long.Parse(m.Groups[1].Value);
                var failed = long.Parse(m.Groups[2].Value);
                Sample(shaders, 100);
                PrepCount.Text = Loc.F("PrepShadersN", shaders.ToString("N0")) + (failed > 0 ? " · " + Loc.F("PrepNotTranslated", failed.ToString("N0")) : "");
                ShowPrep(100);
                PrepEta.Text = Loc.T("PrepNextPipelines");
                return;
            }
            // 2. Pipelines: "K pipelines known, ... N to make, J processes".
            if ((m = Regex.Match(line, @"(\d+) pipelines known,.*?(\d+) to make")).Success)
            {
                Step(PrepStep.Pipelines);
                prepAll = long.Parse(m.Groups[2].Value);
                // Darner says how far it is only every 200 pipelines: those it marks done, one
                // line each in warm-done.txt, are counted here every second too.
                prepBaseline = DoneLines();
                if (prepAll == 0)
                {
                    PrepCount.Text = Loc.T("PrepNoneNew");
                    ShowPrep(100);
                }
                else ShowPipes();
                return;
            }
            if ((m = Regex.Match(line, @"^(\d+) of (\d+), (\d+) s$")).Success)
            {
                Step(PrepStep.Pipelines);
                prepAll = Math.Max(prepAll, long.Parse(m.Groups[2].Value));
                prepDone = Math.Max(prepDone, long.Parse(m.Groups[1].Value));
                ShowPipes();
                return;
            }
            // A round again for those whose process ended early: "...; making them again, round 2 of 5".
            if ((m = Regex.Match(line, @"making them again, round (\d+) of (\d+)")).Success)
            {
                prepRound = Loc.F("PrepRound", m.Groups[1].Value, m.Groups[2].Value);
                if (prepStep == PrepStep.Pipelines) ShowPipes();
                return;
            }
            // The pipelines' last line: "N made in S s (...)".
            if (prepStep == PrepStep.Pipelines && Regex.IsMatch(line, @"^\d+ made in \d+ s"))
            {
                prepDone = prepAll;
                prepRound = "";
                if (prepAll > 0) ShowPipes();
                PrepEta.Text = Loc.T("PrepNextLibrary");
                return;
            }
            // 3. The pipeline library: "into the pipeline library: N pipelines (loading and slow
            // ones), T threads", or with DARNER_WARM_SHARED "host pipeline library: making N pipelines".
            if ((m = Regex.Match(line, @"^(?:into the pipeline library: |host pipeline library: making )(\d+) pipelines")).Success)
            {
                Step(PrepStep.Library);
                prepAll = long.Parse(m.Groups[1].Value);
                if (prepAll == 0)
                {
                    PrepCount.Text = Loc.T("PrepNoneNew");
                    ShowPrep(100);
                }
                else ShowLibrary();
                return;
            }
            if (line == "opening the pipeline library")
            {
                Step(PrepStep.Library);
                PrepCount.Text = Loc.T("PrepOpening");
                return;
            }
            if ((m = Regex.Match(line, @"^(\d+) of (\d+) in the library, (\d+) s$")).Success)
            {
                Step(PrepStep.Library);
                prepAll = Math.Max(prepAll, long.Parse(m.Groups[2].Value));
                prepDone = Math.Max(prepDone, long.Parse(m.Groups[1].Value));
                ShowLibrary();
                return;
            }
            // Saving it: the whole file, written at once (no count to show while it is written).
            if (line == "saving the pipeline library")
            {
                // All of them are in: the library's end, for its curve.
                if (prepStep == PrepStep.Library && prepAll > 0) Sample(prepAll, 100);
                Step(PrepStep.Saving);
                PrepCount.Text = Loc.T("PrepSavingNote");
                ShowPrep(100);
                PrepEta.Text = Loc.T("PrepAlmost");
                return;
            }
            // "M of N in the pipeline library in S s", or "host pipeline library: M of N stored and marked, S s".
            if ((m = Regex.Match(line, @"^(\d+) of (\d+) in the pipeline library in \d+ s|^host pipeline library: (\d+) of (\d+) stored")).Success)
            {
                if (prepStep == PrepStep.Library && prepAll > 0) Sample(prepAll, 100);
                PrepCount.Text = Loc.F("PrepLibN", (m.Groups[1].Success ? m.Groups[1] : m.Groups[3]).Value, (m.Groups[2].Success ? m.Groups[2] : m.Groups[4]).Value);
                ShowPrep(100);
                PrepEta.Text = Loc.T("PrepAlmost");
                return;
            }
        }

        /// <summary>Where the preload marks each pipeline made (Darner's warm.rs: `warm-done.txt`
        /// beside the shader cache), in the default cache folder.</summary>
        static string DoneFile => Path.Combine(GameSettings.Cache, "pipelines", "warm-done.txt");

        /// <summary>The lines in warm-done.txt (0 if it is not there), read while Darner writes it.</summary>
        static long DoneLines()
        {
            try
            {
                using (var s = new FileStream(DoneFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var buf = new byte[1 << 16];
                    long n = 0;
                    int got;
                    while ((got = s.Read(buf, 0, buf.Length)) > 0)
                        for (int i = 0; i < got; i++) if (buf[i] == (byte)'\n') n++;
                    return n;
                }
            }
            catch { return 0; }
        }

        /// <summary>Once a second while the preload runs: the time spent, the time left counting
        /// down, and the pipelines marked done since Darner's last line.</summary>
        void PrepTickSecond()
        {
            if (warmup == null) { prepTick.Stop(); return; }
            if (prepStep == PrepStep.Pipelines && prepAll > 0)
            {
                var made = Math.Min(prepAll, Math.Max(0, DoneLines() - prepBaseline));
                if (made > prepDone)
                {
                    prepDone = made;
                    ShowPipes();
                    return;
                }
            }
            ShowElapsed();
            // With no new count this run falls behind the last one, and the rate of the window
            // falls, as the time goes: the time left follows.
            if (etaShown >= 0 && PrepBar.Value < 100 && Estimate(PrepBar.Value) is double left)
                Eta(left);
            if (etaShown >= 0) PrepEta.Text = Loc.F("PrepEta", PrepClock(TimeSpan.FromSeconds(EtaNow())));
        }

        void ShowElapsed() =>
            PrepElapsed.Text = Loc.F("PrepElapsed", PrepClock(TimeSpan.FromSeconds(Math.Max(0, (DateTime.UtcNow - warmClock).TotalSeconds))));

        /// <summary>The time left as shown, and when it was set: it counts down second by second
        /// and moves toward each new estimate a part of the way, so a burst of pipelines (they are
        /// marked done in batches) or a slow stretch does not make it jump. -1: none yet.</summary>
        double etaShown = -1;
        DateTime etaAt;

        /// <summary>The time left shown now: the last one, less the time since.</summary>
        double EtaNow() => Math.Max(0, etaShown - (DateTime.UtcNow - etaAt).TotalSeconds);

        /// <summary>Takes a new estimate of the time left (<paramref name="raw"/> seconds).</summary>
        void Eta(double raw)
        {
            var now = DateTime.UtcNow;
            if (etaShown < 0) etaShown = raw;
            else
            {
                var counted = EtaNow();
                // A fifth of the way to the new estimate each time; all of it when it is far off
                // (more than half again, or less than half), such as at the start.
                etaShown = raw > counted * 1.5 || raw < counted * 0.5 ? raw : counted + 0.2 * (raw - counted);
            }
            etaAt = now;
        }

        /// <summary>The step's counts of the last half minute or so (when each came, what was done,
        /// its share). Its rate and time left are taken over them, as it goes now, not as it went
        /// from the step's start: the library makes the quick loading pipelines first and the slow
        /// ones last (2026-12-05: 170 a second at first, 6 at the end, and "~0:11 left" four
        /// minutes before the end by the average).</summary>
        readonly List<(DateTime At, double Done, double Percent)> prepSamples = new List<(DateTime, double, double)>();
        const double RateWindow = 30;

        /// <summary>A new count of the step.</summary>
        void Sample(double done, double percent)
        {
            var now = DateTime.UtcNow;
            prepSamples.Add((now, done, percent));
            stepTrace.Add((StepSeconds, percent));
            // The newest one older than the window stays, as the start of it.
            while (prepSamples.Count > 2 && (now - prepSamples[1].At).TotalSeconds >= RateWindow) prepSamples.RemoveAt(0);
        }

        /// <summary>Done a second and share a second over the window, up to now (a stretch with no
        /// new count lowers them as it goes on); none until there are counts 3 s apart.</summary>
        (double PerSecond, double PercentPerSecond)? Rates()
        {
            if (prepSamples.Count < 2) return null;
            var now = DateTime.UtcNow;
            var last = prepSamples[prepSamples.Count - 1];
            (double, double)? Over(int from)
            {
                var first = prepSamples[from];
                if ((last.At - first.At).TotalSeconds < 3) return null;
                var seconds = (now - first.At).TotalSeconds;
                return ((last.Done - first.Done) / seconds, (last.Percent - first.Percent) / seconds);
            }
            var whole = Over(0);
            // And over the last 10 s or so: when the step slows down (the library's slow pipelines
            // after the quick ones, 263 a second, then 5) the half minute keeps the quick ones for
            // that long ("~0:05 left" with four minutes to go). The last seconds count only when
            // they are under half the half minute's pace: a slowing down, not a gap between batches.
            var from = prepSamples.Count - 2;
            while (from > 0 && (now - prepSamples[from].At).TotalSeconds < 10) from--;
            var recent = Over(from);
            if (whole == null) return recent;
            if (recent == null) return whole;
            return recent.Value.Item2 < whole.Value.Item2 / 2 ? recent : whole;
        }

        string RateText() => Rates() is var r && r.HasValue && r.Value.PerSecond > 0
            ? " · " + Loc.F("PrepRate", r.Value.PerSecond.ToString(r.Value.PerSecond < 10 ? "0.0" : "0"))
            : "";

        /// <summary>Step 2: the pipelines made of those to make.</summary>
        void ShowPipes()
        {
            var percent = prepAll > 0 ? prepDone * 100.0 / prepAll : 0;
            Sample(prepDone, percent);
            PrepCount.Text = Loc.F("PrepPipesN", prepDone.ToString("N0"), prepAll.ToString("N0"))
                + RateText() + (prepRound.Length > 0 ? " · " + prepRound : "");
            ShowPrep(percent);
        }

        /// <summary>Step 3: the pipelines put into the library of those to put there.</summary>
        void ShowLibrary()
        {
            var percent = prepAll > 0 ? prepDone * 100.0 / prepAll : 0;
            Sample(prepDone, percent);
            PrepCount.Text = Loc.F("PrepLibN", prepDone.ToString("N0"), prepAll.ToString("N0")) + RateText();
            ShowPrep(percent);
        }

        /// <summary>The step's time left at <paramref name="percent"/>: by how the last run of it
        /// went from here to its end, at this run's pace (StepTimes); the first time, by the rate
        /// of the last half minute. Null when neither says yet.</summary>
        double? Estimate(double percent)
        {
            if (StepCurve() is StepTimes.Curve c)
            {
                // This run's pace over its last minute or so beside its pace from the start.
                (double, double)? since = null;
                for (int i = stepTrace.Count - 1; i >= 0; i--)
                    if (StepSeconds - stepTrace[i].Seconds >= 60) { since = stepTrace[i]; break; }
                return StepTimes.Left(c, percent, StepSeconds, since);
            }
            return Rates() is var r && r.HasValue && r.Value.PercentPerSecond > 0
                ? (100 - percent) / r.Value.PercentPerSecond
                : (double?)null;
        }

        /// <summary>The step's share done: the bar, the percent on Play, the time spent and the
        /// step's time left (by its rate of the last half minute; the caller took the count).</summary>
        void ShowPrep(double percent)
        {
            percent = Math.Max(0, Math.Min(100, percent));
            PlayText.Text = percent.ToString("0") + "%";
            PrepBar.Value = percent;
            ShowElapsed();
            if (percent >= 100)
            {
                etaShown = -1;
                PrepEta.Text = Loc.T("PrepAlmost");
            }
            else if (Estimate(percent) is double left)
            {
                Eta(left);
                PrepEta.Text = Loc.F("PrepEta", PrepClock(TimeSpan.FromSeconds(EtaNow())));
            }
            else if (etaShown < 0)
            {
                PrepEta.Text = Loc.T("PrepEtaSoon");
            }
        }

        static string PrepClock(TimeSpan t)
        {
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}";
            return $"{t.Minutes}:{t.Seconds:00}";
        }

        void OnWarmExit(ShaderWarmup w, int code)
        {
            if (w != warmup) return;
            warmup = null;
            // The last step ran to its end: its curve is kept (a stopped one is not).
            if (code == 0 && !w.Stopped) KeepStep();
            else stepTrace.Clear();
            PrepStopLook(false);
            PrepLook(false);
            void Prepared(bool ok)
            {
                PrepStage.Text = Loc.T(ok ? "PrepPaused" : "PrepFailed");
                PrepEta.Visibility = Visibility.Collapsed;
                PrepElapsed.Visibility = Visibility.Collapsed;
                PrepAgain.Visibility = Visibility.Visible;
            }
            if (w.Stopped)
            {
                warmFailed = false;
                warmNote = Loc.T("WarmStoppedPlay");
                Prepared(true);
                Log(warmNote, LogLevel.Warn);
            }
            else if (code == 0)
            {
                MarkWarm();
                warmFailed = false;
                warmNote = "";
                PrepPanel.Visibility = Visibility.Collapsed;
                PrepAgain.Visibility = Visibility.Collapsed;
                Log(Loc.T("WarmReady"), LogLevel.Good);
                Toast(Loc.T("WarmReady"), LogLevel.Good);
            }
            else
            {
                warmFailed = true;
                warmNote = Loc.T("WarmFailedPlay");
                Prepared(false);
                Log(warmLast.Length > 0 ? warmLast : Loc.F("WarmFailed") + " (" + code + ")", LogLevel.Bad);
                Toast(Loc.T("WarmFailed"), LogLevel.Bad);
            }
            UpdateState();
        }

        /// <summary>The build was installed but its shaders/pipelines were not prepared here.</summary>
        bool WarmNeeded()
        {
            // CNF prepares its pipelines itself, at the top of its window before the game takes input.
            if (LarpLike || !installed.Known) return false;
            var marker = WarmMarker();
            return marker == null || !File.Exists(marker);
        }

        /// <summary>The mark of "prepared for this build"; null until the build is known.</summary>
        string WarmMarker()
        {
            if (!installed.Known) return null;
            var safe = new string(installed.Name.Select(c => char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_' ? c : '_').ToArray());
            return safe.Length == 0 ? null : Path.Combine(Config.Dir, "warmed", safe);
        }

        void MarkWarm()
        {
            var marker = WarmMarker();
            if (marker == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(marker));
                File.WriteAllText(marker, installed.Name + "\r\n" + DateTime.Now.ToString("o") + "\r\n");
            }
            catch { }
        }

        void Play_Click(object sender, RoutedEventArgs e)
        {
            // --demo-tools: Play shows the build tools' window again, never the game.
            if (App.DemoTools != null && run == null && !updating) { _ = EnsureTools(); return; }
            if (fetchingFsr) return;
            if (updating || (checking && !EngineReady))
            {
                Toast(Loc.T("UpdWait"), LogLevel.Info);
                return;
            }
            if (warmup != null)
            {
                StopWarm();
                return;
            }
            if (run != null)
            {
                if (!WrapperExited(run)) { _ = StopGame(); return; }
                EndRun(run);
            }
            if (!EngineReady || !File.Exists(Cfg.GameExe))
            {
                Sfx.Play(Sound.Error);
                Fix_Click(sender, e);
                return;
            }
            if (WarmNeeded() && warmNote.Length == 0)
            {
                StartWarm();
                return;
            }
            writeTimer.Stop();
            FlushSettings();
            changedWhileRunning = false;
            StartGame(preload: false);
        }

        bool fetchingFsr;

        async void StartGame(bool preload, bool clear = false)
        {
            // FSR 4 chosen in F1: AMD's upscaler DLL first (victory.exe does not fetch it).
            if (!LarpLike && Fsr4.Chosen() && Fsr4.Missing(Cfg.VictoryExe).Count > 0)
            {
                fetchingFsr = true;
                if (WindowState != WindowState.Minimized) ShowLaunch(Loc.T("FsrFetch"), Loc.T("FsrFetchNote"));
                var ok = await Fsr4.Ensure(Cfg.VictoryExe, line => Dispatcher.BeginInvoke(new Action(() => Log(line, LogLevel.Info))));
                fetchingFsr = false;
                if (!ok)
                {
                    Log(Loc.T("FsrFailed"), LogLevel.Warn);
                    Toast(Loc.T("FsrFailed"), LogLevel.Warn);
                }
            }
            var r = new GameRun();
            r.Line += line => gameLines.Enqueue(line);
            r.Exited += code => Dispatcher.BeginInvoke(new Action(() => OnGameExit(r, code)));
            runStarted = DateTime.UtcNow;
            CnfRunBegins();
            gameShown = gameSeen = false;
            gameGoneSince = wrapperGoneSince = null;
            Log(Loc.F("LogLaunch", Cfg.GameExe + (preload ? "  (preload)" : clear ? "  (clear shaders)" : "")), LogLevel.Accent);
            // On screen (not away while the game plays): the start is shown until its window is up.
            if (WindowState != WindowState.Minimized)
                ShowLaunch(Loc.T(restarting ? "Restarting" : "Starting"), preload ? Loc.T("PreloadNote") : clear ? Loc.T("ClearNote") : null);
            try
            {
                if (IsCnf)
                {
                    // Its own series-*.cmd read the game's folder from here: kept the same as ours.
                    Cnf.WriteGameDir(Cfg.GameExe);
                    // What Americas Launcher's larp compiled, where this one reads it.
                    var adopted = await Task.Run(() => Cnf.AdoptLegacyBlobs());
                    if (adopted > 0) Log(Loc.F("CnfBlobsAdopted", adopted), LogLevel.Good);
                    if (!r.StartCnf(Cfg.GameExe, Cnf.Read())) throw new Exception("larp.exe");
                }
                else if (LarpLike)
                {
                    // The new Darner: started as CNF is (darner run "game" --execute).
                    if (!r.StartCnf(Cfg.GameExe, Cnf.Read())) throw new Exception("darner.exe");
                }
                else if (!r.Start(Cfg.VictoryExe, Cfg.GameExe, Cfg.Lang, Core.Icon.File(), Core.Icon.MenuFile(), preload, Cfg.Animations, clear)) throw new Exception("victory.exe");
            }
            catch (Exception ex)
            {
                run = null;
                restarting = false;
                gameShown = gameSeen = false;
                gameGoneSince = wrapperGoneSince = null;
                HideLaunch();
                Log(Loc.F("LaunchFailed", ex.Message), LogLevel.Bad);
                Toast(Loc.F("LaunchFailed", ex.Message), LogLevel.Bad);
                UpdateState();
                return;
            }
            run = r;
            restarting = false;
            Sfx.Play(Sound.Launch);
            UpdateState();
            windowTimer.Start();
        }

        /// <summary>Once the game's window is up: bring it forward and get out of its way. Keeps
        /// watching: if the game is ended outside the launcher, the run is let go (and a stuck
        /// victory.exe stopped), so Play works again.</summary>
        void WatchGameWindow()
        {
            var r = run;
            var p = r?.Process;
            if (p == null) { windowTimer.Stop(); return; }
            try
            {
                p.Refresh();
                if (p.HasExited)
                {
                    // Let the Exited event deliver its code first (76 is "preload and start
                    // again"): only a wrapper that stays gone without it is a stale run.
                    if (!wrapperGoneSince.HasValue) wrapperGoneSince = DateTime.UtcNow;
                    else if (DateTime.UtcNow - wrapperGoneSince.Value >= TimeSpan.FromSeconds(2)) EndRun(r);
                    return;
                }
                wrapperGoneSince = null;
                var hwnd = p.MainWindowHandle;
                if (!gameShown && hwnd != IntPtr.Zero)
                {
                    gameShown = true;
                    Native.SetForegroundWindow(hwnd);
                    LaunchText.Text = Loc.T("Playing");
                    if (Cfg.HideWhilePlaying && !Shooting) StepAside();
                    else HideLaunch();
                }
                var alive = GameProcessRunning();
                if (!gameSeen && alive)
                {
                    gameSeen = true;
                    gameGoneSince = null;
                }
                else if (gameSeen && !alive)
                {
                    // Give the wrapper its moment to exit (a menu restart exits with 75-77).
                    if (!gameGoneSince.HasValue) gameGoneSince = DateTime.UtcNow;
                    else if (DateTime.UtcNow - gameGoneSince.Value >= TimeSpan.FromSeconds(2)) EndRun(r);
                }
                else if (gameSeen)
                {
                    gameGoneSince = null;
                }
            }
            catch { windowTimer.Stop(); }
        }

        /// <summary>The game is gone while victory.exe still runs: let go of the run and stop the
        /// wrapper, so the launcher can start the game again.</summary>
        void EndRun(GameRun r)
        {
            if (r == null || r != run) return;
            run = null;
            restarting = false;
            gameShown = gameSeen = false;
            gameGoneSince = wrapperGoneSince = null;
            windowTimer.Stop();
            FlushGameLines();
            Log(Loc.T("GameGone"), LogLevel.Warn);
            try { r.Stop(); } catch { }
            UpdateState();
            ComeBack();
            UpdatesAfterGame();
        }

        /// <summary>The game process in the config is running: one started with this run (or, when
        /// its start time cannot be read, the one whose file is that path).</summary>
        bool GameProcessRunning()
        {
            try
            {
                var name = Path.GetFileNameWithoutExtension(Cfg.GameExe);
                if (string.IsNullOrEmpty(name)) return false;
                foreach (var p in Process.GetProcessesByName(name))
                {
                    try
                    {
                        try
                        {
                            if (p.StartTime.ToUniversalTime() >= runStarted.AddSeconds(-5)) return true;
                        }
                        catch
                        {
                            if (string.Equals(p.MainModule?.FileName, Cfg.GameExe, StringComparison.OrdinalIgnoreCase)) return true;
                        }
                    }
                    finally { p.Dispose(); }
                }
            }
            catch { return true; }   // cannot look: do not end a run on a guess
            return false;
        }

        /// <summary>Whether the wrapper process is gone (a stale run to let go before Play).</summary>
        static bool WrapperExited(GameRun r)
        {
            try
            {
                var p = r?.Process;
                if (p == null) return true;
                p.Refresh();
                return p.HasExited;
            }
            catch { return true; }
        }

        async void OnGameExit(GameRun r, int code)
        {
            if (r != run) return;
            windowTimer.Stop();
            FlushGameLines();
            Log(Loc.F("LogExited", code), code == 0 || GameRun.IsRestart(code) ? LogLevel.Info : LogLevel.Warn);
            // SAVE AND RESTART (and PRELOAD, CLEAR SHADER CACHE) in the game's menu: start it again.
            if (GameRun.IsRestart(code) && !reallyClose)
            {
                restarting = true;
                Log(Loc.T("Restarting"), LogLevel.Accent);
                UpdateState();
                await Task.Delay(400);
                if (run != r) return;
                FlushSettings();
                ComeBack();
                StartGame(preload: code == GameRun.RestartPreload, clear: code == GameRun.RestartClear);
                return;
            }
            run = null;
            restarting = false;
            gameShown = gameSeen = false;
            gameGoneSince = wrapperGoneSince = null;
            UpdateState();
            ComeBack();
            UpdatesAfterGame();
        }

        async Task StopGame()
        {
            if (run == null) return;
            if (await Ask(Loc.T("StopTitle"), Loc.T("StopText"), new[] { Loc.T("StopGame"), Loc.T("Cancel") }, 1) == 0)
                run?.Stop();
        }

        async void StopGame_Click(object sender, RoutedEventArgs e) => await StopGame();

        // ------------------------------------------------------------------ paths

        async void Fix_Click(object sender, RoutedEventArgs e)
        {
            // No victory.exe (or larp.exe): the launcher gets one itself (the newest release).
            if (!EngineReady)
            {
                if (latest == null) await CheckUpdates(true);
                if (latest != null) await Update();
                return;
            }
            if (File.Exists(Cfg.GameExe)) return;
            await FindGame(quiet: false);
            if (!File.Exists(Cfg.GameExe)) BrowseGame_Click(sender, e);
        }

        string PickExe(string current, string name)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = name + "|" + name + "|*.exe|*.exe",
                FileName = name.Split(';')[0],
                CheckFileExists = true,
            };
            try
            {
                var dir = Path.GetDirectoryName(current);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) dlg.InitialDirectory = dir;
            }
            catch { }
            return dlg.ShowDialog(this) == true ? dlg.FileName : null;
        }

        void BrowseVictory_Click(object sender, RoutedEventArgs e)
        {
            var p = PickExe(Cfg.VictoryExe, "darner.exe;victory.exe");
            if (p != null) Cfg.VictoryExe = p;
        }

        void BrowseGame_Click(object sender, RoutedEventArgs e)
        {
            var p = PickExe(Cfg.GameExe, Locate.GameName);
            if (p != null) Cfg.GameExe = p;
        }

        void FindGame_Click(object sender, RoutedEventArgs e) => _ = FindGame(quiet: false);

        async Task FindGame(bool quiet)
        {
            if (finding) return;
            finding = true;
            BtnFind.IsEnabled = false;
            Log(Loc.T("Searching"));
            if (!quiet) Toast(Loc.T("Searching"), LogLevel.Info);
            var path = await Locate.Game();
            finding = false;
            BtnFind.IsEnabled = true;
            if (path.Length > 0)
            {
                Cfg.GameExe = path;
                Log(Loc.F("GameFound", path), LogLevel.Good);
                if (!quiet) Toast(Loc.F("GameFound", path), LogLevel.Good);
            }
            else
            {
                Log(Loc.T("GameNotFound"), LogLevel.Warn);
                if (!quiet) Toast(Loc.T("GameNotFound"), LogLevel.Warn);
            }
        }

        void OpenBg_Click(object sender, RoutedEventArgs e)
        {
            try { Directory.CreateDirectory(Cfg.BackgroundFolder); } catch { }
            Proc.Open(Cfg.BackgroundFolder);
        }

        void OpenConfig_Click(object sender, RoutedEventArgs e)
        {
            Cfg.Save();
            Proc.Open(Config.FilePath);
        }

        // ------------------------------------------------------------------ log

        public void Log(string text, LogLevel level = LogLevel.Info)
        {
            LogEntries.Add(new LogEntry(text, level));
            while (LogEntries.Count > 500) LogEntries.RemoveAt(0);
            if (PageLog.Visibility == Visibility.Visible && LogScroll.VerticalOffset >= LogScroll.ScrollableHeight - 40)
                LogScroll.ScrollToEnd();
        }

        /// <summary>The game's output, a batch at a time.</summary>
        void FlushGameLines()
        {
            for (int n = 0; n < 300 && gameLines.TryDequeue(out var line); n++)
            {
                if (LarpLike) CnfGameLine(line);
                var l = line.ToLowerInvariant();
                Log(line, l.Contains("panic") || l.Contains("error") ? LogLevel.Bad : l.Contains("warn") ? LogLevel.Warn : LogLevel.Info);
            }
        }

        public void ReportCrash(Exception ex)
        {
            Log(ex.GetType().Name + ": " + ex.Message, LogLevel.Bad);
            Toast(ex.Message, LogLevel.Bad);
        }

        void CopyLog_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(string.Join("\r\n", LogEntries.Select(l => l.Time + "  " + l.Text)));
                Toast(Loc.T("Copied"), LogLevel.Good);
            }
            catch { }
        }

        void ClearLog_Click(object sender, RoutedEventArgs e) => LogEntries.Clear();

        void OpenGameLogs_Click(object sender, RoutedEventArgs e)
        {
            if (LarpLike) { Directory.CreateDirectory(Cnf.UseLogDir); Proc.Open(Cnf.UseLogDir); return; }
            var dir = Path.Combine(Path.GetDirectoryName(GameSettings.FilePath), "logs");
            Proc.Open(Directory.Exists(dir) ? dir : Path.GetDirectoryName(GameSettings.FilePath));
        }
    }
}
