// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VILauncher.Core;

namespace VILauncher
{
    /// <summary>Animations, backgrounds, pages, toasts and the in-window dialog.</summary>
    public partial class MainWindow
    {
        static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        static readonly IEasingFunction EaseOutStrong = new QuinticEase { EasingMode = EasingMode.EaseOut };
        static readonly IEasingFunction EaseInOut = new SineEase { EasingMode = EasingMode.EaseInOut };
        static readonly IEasingFunction EaseBack = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 };

        bool Motion => Cfg.Animations;

        /// <summary>Animates a property of any animatable object; instant when animations are off.</summary>
        void Go(IAnimatable target, DependencyProperty prop, double to, double ms, double? from = null,
            IEasingFunction ease = null, double delay = 0, Action done = null)
        {
            if (!Motion) ms = Math.Min(ms, 1);
            // The glass follows whatever this moves, till it has stopped.
            WakeFrost((Motion ? delay : 0) + ms);
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(Math.Max(1, ms)))
            {
                EasingFunction = ease ?? EaseOut,
                BeginTime = TimeSpan.FromMilliseconds(Motion ? delay : 0),
                FillBehavior = FillBehavior.HoldEnd,
            };
            if (from.HasValue) a.From = from.Value;
            if (done != null) a.Completed += (s, e) => done();
            target.BeginAnimation(prop, a, HandoffBehavior.SnapshotAndReplace);
        }

        static TranslateTransform Shift(UIElement el)
        {
            if (el.RenderTransform is TranslateTransform t && !t.IsFrozen) return t;
            var n = new TranslateTransform();
            el.RenderTransform = n;
            return n;
        }

        /// <summary>Fade in while sliding from (dx, dy).</summary>
        void Enter(UIElement el, double dx, double dy, double ms = 520, double delay = 0)
        {
            var t = Shift(el);
            Go(el, OpacityProperty, 1, ms * 0.8, 0, EaseOut, delay);
            if (dx != 0) Go(t, TranslateTransform.XProperty, 0, ms, dx, EaseOutStrong, delay);
            if (dy != 0) Go(t, TranslateTransform.YProperty, 0, ms, dy, EaseOutStrong, delay);
        }

        // ------------------------------------------------------------------ boot

        async Task RunBoot()
        {
            if (!Motion)
            {
                Boot.Visibility = Visibility.Collapsed;
                FocusHome();
                return;
            }
            // Everything behind the boot screen waits, invisible, to come in afterwards.
            TopBar.Opacity = 0;
            foreach (UIElement el in HeroBox.Children) el.Opacity = 0;

            Sfx.Play(Sound.Boot);
            var logoScale = (ScaleTransform)BootLogo.RenderTransform;
            var haloScale = (ScaleTransform)BootHalo.RenderTransform;
            Go(BootLogo, OpacityProperty, 1, 600, 0, EaseOut, 150);
            Go(logoScale, ScaleTransform.ScaleXProperty, 1, 1100, 0.72, EaseBack, 150);
            Go(logoScale, ScaleTransform.ScaleYProperty, 1, 1100, 0.72, EaseBack, 150);
            Go(BootHalo, OpacityProperty, 1, 1200, 0, EaseOut, 250);
            // The glow grows at one speed, never slowing, from its start till the boot screen
            // has gone, by then wide enough to cover the whole window, corners too.
            const int haloFrom = 250, bootEnd = 1400 + 480;
            var corners = Math.Sqrt(Math.Pow(Math.Max(1, Boot.ActualWidth), 2) + Math.Pow(Math.Max(1, Boot.ActualHeight), 2));
            var full = Math.Max(1.2, corners * 1.15 / BootHalo.Width);
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                haloScale.BeginAnimation(p, new DoubleAnimation(0.5, full, TimeSpan.FromMilliseconds(bootEnd - haloFrom))
                { BeginTime = TimeSpan.FromMilliseconds(haloFrom) });

            await Task.Delay(1400);

            Go(logoScale, ScaleTransform.ScaleXProperty, 1.35, 480, null, EaseInOut);
            Go(logoScale, ScaleTransform.ScaleYProperty, 1.35, 480, null, EaseInOut);
            Go(Boot, OpacityProperty, 0, 480, 1, EaseInOut, 0, () => Boot.Visibility = Visibility.Collapsed);
            await Task.Delay(160);
            EnterHome();
        }

        /// <summary>The home screen coming in: the top bar from above, the rest one by one from the
        /// left, the quick settings from below. <paramref name="after"/>: ms to wait first.</summary>
        void EnterHome(double after = 0)
        {
            Enter(TopBar, 0, -24, 700, after);
            int i = 0;
            foreach (UIElement el in HeroBox.Children)
                if (el == Quick) Enter(el, 0, 40, 800, after + 120 + 70 * i++);
                else Enter(el, -44, 0, 820, after + 120 + 70 * i++);
            FocusHome();
        }

        // ------------------------------------------------------------------ ambient motion

        // The slow motions that never end: the blobs (no pictures) and the picture's zoom. They
        // move at 30 frames a second (as slow as they are, no eye tells) and stop while the
        // window is away (minimized, or hidden while the game plays) or they are not seen.
        readonly List<AnimationClock> blobClocks = new List<AnimationClock>();
        AnimationClock bgZoom;

        void StartAmbient()
        {
            foreach (var c in blobClocks) c.Controller?.Stop();
            blobClocks.Clear();
            var blobs = new[] { Blob1, Blob2, Blob3 };
            for (int i = 0; i < blobs.Length; i++)
            {
                var t = Shift(blobs[i]);
                if (!Motion)
                {
                    t.BeginAnimation(TranslateTransform.XProperty, null);
                    t.BeginAnimation(TranslateTransform.YProperty, null);
                    continue;
                }
                Ambient(t, TranslateTransform.XProperty, new DoubleAnimation(-90 + 40 * i, 120 - 30 * i, TimeSpan.FromSeconds(13 + i * 4))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = EaseInOut }, blobClocks);
                Ambient(t, TranslateTransform.YProperty, new DoubleAnimation(60 - 20 * i, -70 + 25 * i, TimeSpan.FromSeconds(11 + i * 3))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = EaseInOut }, blobClocks);
            }
            PauseAmbient();
        }

        static AnimationClock Ambient(IAnimatable target, DependencyProperty prop, DoubleAnimation a, List<AnimationClock> into = null)
        {
            Timeline.SetDesiredFrameRate(a, 30);
            var clock = a.CreateClock();
            target.ApplyAnimationClock(prop, clock);
            into?.Add(clock);
            return clock;
        }

        /// <summary>Stops the endless motions while nobody sees them, and starts them again.</summary>
        void PauseAmbient()
        {
            var away = WindowState == WindowState.Minimized || !IsVisible;
            void Set(AnimationClock c, bool pause)
            {
                if (c?.Controller == null) return;
                if (pause && !c.IsPaused) c.Controller.Pause();
                else if (!pause && c.IsPaused) c.Controller.Resume();
            }
            foreach (var c in blobClocks) Set(c, away || Aurora.Visibility != Visibility.Visible);
            Set(bgZoom, away);
        }

        // ------------------------------------------------------------------ backgrounds

        List<string> bgFiles = new List<string>();
        readonly Dictionary<string, BitmapSource> bgCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        string bgShown;
        bool bgOnA;
        int slideIndex;
        DispatcherTimer slideTimer;

        static readonly string[] PictureExt = { ".jpg", ".jpeg", ".png", ".bmp" };

        /// <summary>The slideshow the exe carries, written into the default backgrounds folder
        /// when it has no pictures (a new PC then has the gallery with nothing beside the exe).</summary>
        static void ExtractBackgrounds()
        {
            try
            {
                var folder = Config.DefaultBackgrounds;
                Directory.CreateDirectory(folder);
                if (Directory.EnumerateFiles(folder).Any(f => PictureExt.Contains(Path.GetExtension(f).ToLowerInvariant()))) return;
                var asm = typeof(MainWindow).Assembly;
                foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("bg_", StringComparison.Ordinal)))
                {
                    using (var raw = asm.GetManifestResourceStream(name))
                    {
                        if (raw == null) continue;
                        using (var file = File.Create(Path.Combine(folder, name.Substring(3))))
                            raw.CopyTo(file);
                    }
                }
            }
            catch { }
        }

        async Task LoadBackgrounds()
        {
            if (string.IsNullOrWhiteSpace(Cfg.BackgroundDir)) await Task.Run(ExtractBackgrounds);
            var folder = Cfg.BackgroundFolder;
            var files = await Task.Run(() =>
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    return Directory.GetFiles(folder)
                        .Where(f => PictureExt.Contains(Path.GetExtension(f).ToLowerInvariant()))
                        .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
                }
                catch { return new List<string>(); }
            });
            bgFiles = files;
            BgInfo.Text = folder + "   ·   " + files.Count;
            Aurora.Visibility = files.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            PauseAmbient();
            if (files.Count > 0)
            {
                slideIndex = new Random().Next(files.Count);
                ShowBackground(files[slideIndex], force: true);
            }
            else
            {
                BgA.Source = BgB.Source = null;
                bgShown = null;
            }
            RestartSlideshow();
        }

        static BitmapSource Decode(string path, int width)
        {
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bi.UriSource = new Uri(path);
                if (width > 0) bi.DecodePixelWidth = width;
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        async void ShowBackground(string file, bool force = false)
        {
            if (file == null || (!force && string.Equals(file, bgShown, StringComparison.OrdinalIgnoreCase))) return;
            bgShown = file;
            if (!bgCache.TryGetValue(file, out var img))
            {
                var w = (int)Math.Min(2560, Math.Max(1600, SystemParameters.PrimaryScreenWidth * 1.25));
                img = await Task.Run(() => Decode(file, w));
                if (img == null) return;
                // Two at most: the one shown and the one going (a decoded picture is ~15 MB);
                // one shown again is decoded again, off the window's thread.
                if (bgCache.Count >= 2) bgCache.Clear();
                bgCache[file] = img;
                if (!string.Equals(file, bgShown, StringComparison.OrdinalIgnoreCase)) return;   // moved on meanwhile
            }
            var show = bgOnA ? BgB : BgA;
            var hide = bgOnA ? BgA : BgB;
            bgOnA = !bgOnA;
            show.Source = img;
            Panel.SetZIndex(show, 1);
            Panel.SetZIndex(hide, 0);
            Go(show, OpacityProperty, 1, 1100, 0, EaseInOut);
            Go(hide, OpacityProperty, 0, 1400, null, EaseInOut, 200, () =>
            {
                // Gone: its picture and its zoom are let go.
                if (Panel.GetZIndex(hide) != 0 || hide.Opacity > 0.01) return;
                hide.Source = null;
                if (hide.RenderTransform is ScaleTransform old && !old.IsFrozen)
                {
                    old.ApplyAnimationClock(ScaleTransform.ScaleXProperty, null);
                    old.ApplyAnimationClock(ScaleTransform.ScaleYProperty, null);
                }
            });
            // a slow zoom while it is on screen
            var sc = show.RenderTransform as ScaleTransform;
            if (sc == null || sc.IsFrozen) { sc = new ScaleTransform(); show.RenderTransform = sc; }
            if (Motion)
            {
                var zoom = new DoubleAnimation(1.02, 1.12, TimeSpan.FromSeconds(28)) { EasingFunction = EaseInOut, AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
                bgZoom = Ambient(sc, ScaleTransform.ScaleXProperty, zoom);
                sc.ApplyAnimationClock(ScaleTransform.ScaleYProperty, bgZoom);
                PauseAmbient();
            }
            else
            {
                sc.ApplyAnimationClock(ScaleTransform.ScaleXProperty, null);
                sc.ApplyAnimationClock(ScaleTransform.ScaleYProperty, null);
                sc.ScaleX = sc.ScaleY = 1.02;
            }
        }

        void RestartSlideshow()
        {
            if (slideTimer == null)
            {
                slideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(14) };
                slideTimer.Tick += (s, e) =>
                {
                    if (bgFiles.Count < 2 || WindowState == WindowState.Minimized || !IsVisible) return;
                    slideIndex = (slideIndex + 1) % bgFiles.Count;
                    ShowBackground(bgFiles[slideIndex]);
                };
            }
            slideTimer.Stop();
            if (Cfg.Slideshow && bgFiles.Count > 1 && page == HomeTab) slideTimer.Start();
        }

        // ------------------------------------------------------------------ glass

        VisualBrush frostBrush;
        bool frostHooked;
        DateTime frostUntil;
        int frostQuiet;
        // What the glass was last cut to: its parts, their opacity, the scene's size, the update card's part.
        Rect[] frostRects = new Rect[0];
        double frostOpacity = -1, prepOpacity = -1;
        Rect frostView, prepRect;

        /// <summary>The picture behind the glass on the home screen, blurred: the scene drawn
        /// again under a blur and cut to the glass parts as they are (coming in, growing with the
        /// focus). The cut is looked at each frame only while something may move it
        /// (<see cref="WakeFrost"/>); held still, the window draws nothing more than it must.</summary>
        void InitFrost()
        {
            frostBrush = new VisualBrush(Scene) { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
            Frost.Fill = frostBrush;
            FrostPrep.Fill = frostBrush;
            FrostHost.Clip = Geometry.Empty;
            FrostPrepHost.Clip = Geometry.Empty;
            // Anything that moves or reshapes the cards: an animation (Go), the keys, the
            // mouse, the pad, a new layout, the window's size or state.
            PreviewMouseMove += (s, e) => WakeFrost(700);
            PreviewMouseDown += (s, e) => WakeFrost(700);
            PreviewMouseWheel += (s, e) => WakeFrost(700);
            PreviewKeyDown += (s, e) => WakeFrost(700);
            PreviewGotKeyboardFocus += (s, e) => WakeFrost(700);
            Root.LayoutUpdated += (s, e) => WakeFrost(300);
            SizeChanged += (s, e) => WakeFrost(500);
            IsVisibleChanged += (s, e) => { WakeFrost(500); PauseAmbient(); };
            WakeFrost(1000);
        }

        /// <summary>Has the glass followed the cards each frame for at least <paramref name="ms"/> more.</summary>
        void WakeFrost(double ms)
        {
            var until = DateTime.UtcNow.AddMilliseconds(ms + 100);
            if (until > frostUntil) frostUntil = until;
            frostQuiet = 0;
            if (frostHooked || frostBrush == null) return;
            frostHooked = true;
            CompositionTarget.Rendering += UpdateFrost;
        }

        /// <summary>The quick settings' cards: each one's template root, which grows with the focus.</summary>
        IEnumerable<FrameworkElement> GlassParts()
        {
            for (int i = 0; i < Quick.Items.Count; i++)
                if (Quick.ItemContainerGenerator.ContainerFromIndex(i) is ContentPresenter cp
                    && VisualTreeHelper.GetChildrenCount(cp) > 0 && VisualTreeHelper.GetChild(cp, 0) is Button b
                    && VisualTreeHelper.GetChildrenCount(b) > 0 && VisualTreeHelper.GetChild(b, 0) is FrameworkElement root)
                    yield return root;
        }

        void UpdateFrost(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized || !IsVisible || frostBrush == null)
            {
                if (DateTime.UtcNow > frostUntil) SleepFrost();
                return;
            }
            var view = new Rect(0, 0, Math.Max(1, Scene.ActualWidth), Math.Max(1, Scene.ActualHeight));
            var shown = PageHome.IsVisible && !LaunchOpen;
            var rects = new List<Rect>(4);
            var grown = new List<double>(4);
            if (shown)
                foreach (var part in GlassParts())
                {
                    if (!part.IsVisible || part.RenderSize.Width < 1) continue;
                    Rect r;
                    try { r = part.TransformToAncestor(Root).TransformBounds(new Rect(part.RenderSize)); }
                    catch (InvalidOperationException) { continue; }
                    rects.Add(r);
                    // The card's own corner, grown as the card is.
                    grown.Add(r.Width / Math.Max(1, part.ActualWidth));
                }
            // Fading in and out with the cards (and the page, and the shell, around them).
            var opacity = shown ? Quick.Opacity * PageHome.Opacity * Shell.Opacity : 0;

            // The update's card has a glass of its own, as clear as the card is.
            var prep = Rect.Empty;
            if (shown && PrepPanel.IsVisible && PrepPanel.RenderSize.Width >= 1)
            {
                try { prep = PrepPanel.TransformToAncestor(Root).TransformBounds(new Rect(PrepPanel.RenderSize)); }
                catch (InvalidOperationException) { }
            }
            var prepOp = shown ? PrepPanel.Opacity * ActionRow.Opacity * PageHome.Opacity * Shell.Opacity : 0;

            if (view == frostView && opacity == frostOpacity && prep == prepRect && prepOp == prepOpacity && rects.SequenceEqual(frostRects))
            {
                // Still for a few frames and nothing about to move: let the window rest.
                if (++frostQuiet > 8 && DateTime.UtcNow > frostUntil) SleepFrost();
                return;
            }
            frostQuiet = 0;
            frostView = view;
            frostOpacity = opacity;
            prepRect = prep;
            prepOpacity = prepOp;
            frostRects = rects.ToArray();

            frostBrush.Viewbox = view;
            var shapes = new GeometryGroup();
            for (int i = 0; i < frostRects.Length; i++)
                shapes.Children.Add(new RectangleGeometry(frostRects[i], 20 * grown[i], 20 * grown[i]));
            shapes.Freeze();
            FrostHost.Clip = shapes;
            FrostHost.Opacity = opacity;

            Geometry prepShape = Geometry.Empty;
            if (!prep.IsEmpty)
            {
                var k = prep.Width / Math.Max(1, PrepPanel.ActualWidth);
                prepShape = new RectangleGeometry(prep, 18 * k, 18 * k);
                prepShape.Freeze();
            }
            FrostPrepHost.Clip = prepShape;
            FrostPrepHost.Opacity = prepOp;
        }

        void SleepFrost()
        {
            if (!frostHooked) return;
            frostHooked = false;
            CompositionTarget.Rendering -= UpdateFrost;
        }

        /// <summary>Blurs the whole interface behind an overlay.</summary>
        void BlurShell(bool on)
        {
            if (on && Shell.Effect == null) Shell.Effect = new BlurEffect { Radius = 0, RenderingBias = RenderingBias.Performance };
            if (!(Shell.Effect is BlurEffect be)) return;
            Go(be, BlurEffect.RadiusProperty, on ? 18 : 0, on ? 380 : 260, null, EaseOut, 0, () =>
            {
                if (!on && Shell.Effect == be && be.Radius < 0.5) Shell.Effect = null;
            });
        }

        // ------------------------------------------------------------------ pages

        int page;
        const int PageCount = 4;
        const int HomeTab = 0, GameTab = 1, SettingsTab = 2, LogTab = 3;

        FrameworkElement[] Pages => new FrameworkElement[] { PageHome, PageGame, PageSettings, PageLog };

        void Tab_Checked(object sender, RoutedEventArgs e)
        {
            var index = sender == TabGame ? GameTab : sender == TabSettings ? SettingsTab : sender == TabLog ? LogTab : HomeTab;
            if (index == page || PageHome == null) return;
            var pages = Pages;
            var oldIndex = page;
            var old = pages[oldIndex];
            var p = pages[index];
            var dir = index > oldIndex ? 1 : -1;
            page = index;
            Sfx.Play(Sound.Select);

            // Anything left from an earlier, half-finished switch goes away at once; the page
            // leaving and the page arriving are the only two on screen for this cross-slide.
            for (int i = 0; i < pages.Length; i++)
                if (i != oldIndex && i != index)
                {
                    var q = pages[i];
                    q.BeginAnimation(OpacityProperty, null);
                    q.Visibility = Visibility.Collapsed;
                    q.Opacity = 1;
                    var qt = Shift(q);
                    qt.BeginAnimation(TranslateTransform.XProperty, null);
                    qt.X = 0;
                }

            old.Visibility = Visibility.Visible;
            p.Visibility = Visibility.Visible;
            Panel.SetZIndex(p, 1);
            Panel.SetZIndex(old, 0);

            // The old page slides away and fades; home comes back from the left, menus go out
            // to the right, so nothing disappears in a blink.
            var ot = Shift(old);
            var oldOpacity = old.Opacity;
            var oldX = ot.X;
            Go(old, OpacityProperty, 0, 420, oldOpacity, EaseOut, 0, () =>
            {
                if (page != oldIndex) old.Visibility = Visibility.Collapsed;
            });
            Go(ot, TranslateTransform.XProperty, -90 * dir, 420, oldX, EaseOutStrong);
            Enter(p, 90 * dir, 0, 460);

            // Menus blur and dim the picture, as on a console; home shows it clear.
            var menu = index != HomeTab;
            Go(MenuDim, OpacityProperty, menu ? 1 : 0, 450);
            if (Photo.Effect == null) Photo.Effect = new BlurEffect { Radius = 0, RenderingBias = RenderingBias.Performance };
            Go((BlurEffect)Photo.Effect, BlurEffect.RadiusProperty, menu ? 34 : 0, 500, null, EaseOut, 0,
                () => { if (!menu) Photo.Effect = null; });
            if (index == LogTab) _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => LogScroll.ScrollToEnd()));
            (p as ScrollViewer)?.ScrollToTop();
            RestartSlideshow();
        }

        void GoTab(int index)
        {
            var tab = index == GameTab ? TabGame : index == SettingsTab ? TabSettings : index == LogTab ? TabLog : TabHome;
            tab.IsChecked = true;
            if (index == HomeTab) FocusHome();
            else _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => tab.Focus()));
        }

        // ------------------------------------------------------------------ toasts

        void Toast(string text, LogLevel level)
        {
            var key = level == LogLevel.Good ? "Good" : level == LogLevel.Warn ? "Warn" : level == LogLevel.Bad ? "Bad" : level == LogLevel.Accent ? "Pink" : "PsCyan";
            var accent = (SolidColorBrush)FindResource(key);
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new Border
            {
                Width = 3, CornerRadius = new CornerRadius(2), Background = accent,
                Margin = new Thickness(0, 1, 0, 1), VerticalAlignment = VerticalAlignment.Stretch,
            });
            var tb = new TextBlock
            {
                Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 20,
                Foreground = Brushes.White, Margin = new Thickness(12, 0, 0, 0),
                FontFamily = (FontFamily)FindResource("TextFont"),
            };
            Grid.SetColumn(tb, 1);
            row.Children.Add(tb);
            var fill = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            fill.GradientStops.Add(new GradientStop(Color.FromArgb(0xC8, 0x1A, 0x1B, 0x2B), 0));
            fill.GradientStops.Add(new GradientStop(Color.FromArgb(0xA8, 0x0F, 0x10, 0x1A), 1));
            var card = new Border
            {
                Background = fill,
                BorderBrush = (Brush)FindResource("GlassEdge"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18),
                Padding = new Thickness(14, 10, 18, 10),
                Margin = new Thickness(0, 0, 0, 10),
                Child = row,
                Opacity = 0,
                Effect = new DropShadowEffect { BlurRadius = 36, ShadowDepth = 8, Opacity = 0.5 },
            };
            ToastHost.Children.Add(card);
            while (ToastHost.Children.Count > 3) ToastHost.Children.RemoveAt(0);
            Enter(card, 60, 0, 420);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                Go(card, OpacityProperty, 0, 350, null, EaseOut, 0, () => ToastHost.Children.Remove(card));
                Go(Shift(card), TranslateTransform.XProperty, 40, 350);
            };
            timer.Start();
        }

        // ------------------------------------------------------------------ the game starting

        bool LaunchOpen => LaunchLayer.Visibility == Visibility.Visible;

        ScaleTransform ShellScale => (ScaleTransform)Shell.RenderTransform;

        void Zoom(ScaleTransform t, double to, double ms, double? from = null, IEasingFunction ease = null)
        {
            Go(t, ScaleTransform.ScaleXProperty, to, ms, from, ease ?? EaseOutStrong);
            Go(t, ScaleTransform.ScaleYProperty, to, ms, from, ease ?? EaseOutStrong);
        }

        /// <summary>From Play until the game's window is up: the interface steps back, blurred,
        /// under the logo breathing and a bar running; Close the game stays at hand.</summary>
        void ShowLaunch(string text, string sub = null)
        {
            LaunchText.Text = text;
            LaunchSub.Text = sub ?? "";
            LaunchSub.Visibility = string.IsNullOrEmpty(sub) ? Visibility.Collapsed : Visibility.Visible;
            if (LaunchOpen && LaunchLayer.Opacity > 0.5) return;
            LaunchLayer.Visibility = Visibility.Visible;
            Go(LaunchLayer, OpacityProperty, 1, 380, LaunchLayer.Opacity);
            BlurShell(true);
            Zoom(ShellScale, 0.94, 650);
            Zoom((ScaleTransform)LaunchLogo.RenderTransform, 1, 750, 0.6, EaseBack);
            var bar = Shift(LaunchBar);
            if (Motion)
            {
                // The glow breathes while the game starts.
                var halo = (ScaleTransform)LaunchHalo.RenderTransform;
                var breathe = new DoubleAnimation(0.9, 1.12, TimeSpan.FromSeconds(1.3))
                { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = EaseInOut };
                halo.BeginAnimation(ScaleTransform.ScaleXProperty, breathe);
                halo.BeginAnimation(ScaleTransform.ScaleYProperty, breathe);
                bar.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-96, 260, TimeSpan.FromSeconds(1.2))
                { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = EaseInOut });
            }
            else bar.X = 82;
            // Close the game only when the start takes long (a hung start would leave nothing
            // else to press): it fades in after a while, and only then takes Enter and A.
            BtnLaunchStop.BeginAnimation(OpacityProperty, null);
            BtnLaunchStop.Opacity = 0;
            BtnLaunchStop.Visibility = Visibility.Hidden;
            launchStopTimer?.Stop();
            launchStopTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(LaunchStopAfter) };
            launchStopTimer.Tick += (s, e) =>
            {
                launchStopTimer.Stop();
                if (!LaunchOpen) return;
                BtnLaunchStop.Visibility = Visibility.Visible;
                Go(BtnLaunchStop, OpacityProperty, 1, 500, 0);
                BtnLaunchStop.Focus();
            };
            launchStopTimer.Start();
        }

        DispatcherTimer launchStopTimer;
        /// <summary>Seconds of the start screen before Close the game shows.</summary>
        const int LaunchStopAfter = 25;

        void HideLaunch(bool animate = true)
        {
            if (!LaunchOpen) return;
            void Done()
            {
                if (LaunchLayer.Opacity > 0.01) return;   // shown again meanwhile
                LaunchLayer.Visibility = Visibility.Collapsed;
                var halo = (ScaleTransform)LaunchHalo.RenderTransform;
                halo.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                halo.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                Shift(LaunchBar).BeginAnimation(TranslateTransform.XProperty, null);
            }
            if (!animate)
            {
                LaunchLayer.BeginAnimation(OpacityProperty, null);
                LaunchLayer.Opacity = 0;
                Done();
                if (Shell.Effect is BlurEffect be) { be.BeginAnimation(BlurEffect.RadiusProperty, null); Shell.Effect = null; }
                ShellScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                ShellScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                ShellScale.ScaleX = ShellScale.ScaleY = 1;
                return;
            }
            Go(LaunchLayer, OpacityProperty, 0, 320, null, EaseOut, 0, Done);
            if (!DialogOpen) BlurShell(false);
            Zoom(ShellScale, 1, 520);
        }

        /// <summary>The game's window is up: the launcher fades away and gets out of its way.</summary>
        void StepAside()
        {
            Go(Root, OpacityProperty, 0, 280, null, EaseOut, 120, () =>
            {
                Root.BeginAnimation(OpacityProperty, null);
                if (run == null) { Root.Opacity = 1; return; }
                WindowState = WindowState.Minimized;
                HideLaunch(animate: false);
                // Kept dark while away: Windows shows the last picture of the window as it puts
                // it back, and that is to be this dark one, not the home screen before it comes in.
                Root.Opacity = 0;
            });
        }

        /// <summary>Back from the game: the interface comes forward again.</summary>
        void ComeBack()
        {
            var wasAway = WindowState == WindowState.Minimized || Root.Opacity < 0.99;
            // Already on screen (the game closed from here, by Close the game, or before its
            // window came up): it stays as it is, only the start screen goes; no coming-in again.
            if (!wasAway)
            {
                HideLaunch(animate: true);
                if (dialogDone == null) BlurShell(false);
                Over(false);
                return;
            }
            HideLaunch(animate: false);
            if (dialogDone == null) BlurShell(false);
            if (page != HomeTab) GoTab(HomeTab);
            // As a console's home after a game: the parts come in one by one, once Windows has
            // put the window back (its own animation hides the first quarter second). Set before
            // the window is back, so its first picture is already this one.
            if (Motion)
            {
                // (The last coming-in still holds them at 1: let go of it first.)
                foreach (var el in new UIElement[] { TopBar }.Concat(HeroBox.Children.Cast<UIElement>()))
                {
                    el.BeginAnimation(OpacityProperty, null);
                    el.Opacity = 0;
                }
            }
            Root.BeginAnimation(OpacityProperty, null);
            Root.Opacity = 1;
            Shell.BeginAnimation(OpacityProperty, null);
            Shell.Opacity = 1;
            var minimized = WindowState == WindowState.Minimized;
            if (minimized) WindowState = WindowState.Normal;
            Over(false);
            Activate();
            Zoom(ShellScale, 1, 900, 1.04);
            EnterHome(minimized ? 230 : 0);
        }

        // ------------------------------------------------------------------ dialog

        TaskCompletionSource<int> dialogDone;
        int dialogCancel;
        IInputElement focusBeforeDialog;

        bool DialogOpen => DialogLayer.Visibility == Visibility.Visible && dialogDone != null;

        /// <summary>A question inside the window: the index of the pressed button; Esc, B or a click
        /// outside give <paramref name="cancel"/>. The first button is the highlighted one.</summary>
        Task<int> Ask(string title, string text, string[] buttons, int cancel)
        {
            dialogDone?.TrySetResult(dialogCancel);
            dialogDone = new TaskCompletionSource<int>();
            dialogCancel = cancel;
            focusBeforeDialog = Keyboard.FocusedElement;

            DialogTitle.Text = title;
            DialogText.Text = text;
            DialogText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

            DialogButtons.Children.Clear();
            for (int i = 0; i < buttons.Length; i++)
            {
                int n = i;
                var b = new Button
                {
                    Style = (Style)FindResource(i == 0 ? "PrimaryPill" : "PillButton"),
                    Content = buttons[i], Height = 44, Padding = new Thickness(24, 0, 24, 0), Margin = new Thickness(12, 0, 0, 0), MinWidth = 120,
                };
                b.Click += (s, e) => CloseDialog(n);
                DialogButtons.Children.Add(b);
            }

            DialogLayer.Visibility = Visibility.Visible;
            Go(DialogLayer, OpacityProperty, 1, 220, 0);
            BlurShell(true);
            var sc = (ScaleTransform)DialogCard.RenderTransform;
            Go(sc, ScaleTransform.ScaleXProperty, 1, 420, 0.92, EaseBack);
            Go(sc, ScaleTransform.ScaleYProperty, 1, 420, 0.92, EaseBack);
            Sfx.Play(Sound.Select);
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => Keyboard.Focus((IInputElement)DialogButtons.Children[0])));
            return dialogDone.Task;
        }

        void CloseDialog(int result)
        {
            if (!DialogOpen || dialogDone == null) return;
            var t = dialogDone;
            dialogDone = null;
            Sfx.Play(result == dialogCancel ? Sound.Back : Sound.Select);
            Go(DialogLayer, OpacityProperty, 0, 180, null, EaseOut, 0, () =>
            {
                if (dialogDone == null) DialogLayer.Visibility = Visibility.Collapsed;
            });
            if (!LaunchOpen) BlurShell(false);
            if (focusBeforeDialog is UIElement u && u.IsVisible) Keyboard.Focus(focusBeforeDialog);
            t.TrySetResult(result);
        }

        void DialogBackdrop_Click(object sender, MouseButtonEventArgs e) => CloseDialog(dialogCancel);

        // ------------------------------------------------------------------ window chrome

        void TopBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) { ToggleMax(); return; }
            try { DragMove(); } catch { }
        }

        void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void Max_Click(object sender, RoutedEventArgs e) => ToggleMax();
        void Close_Click(object sender, RoutedEventArgs e) => Close();

        void ToggleMax() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        void OnStateChanged()
        {
            // A maximized borderless window reaches past the screen by the resize border.
            Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            BtnMax.Content = WindowState == WindowState.Maximized ? "" : "";
            // Put back by hand while the game plays (it was left dark): it comes up as after a
            // game, the parts in one by one once Windows has put the window back.
            if (WindowState != WindowState.Minimized && Root.Opacity < 0.99 && !Root.HasAnimatedProperties)
                EnterFromAway();
            // The game takes the whole processor: the launcher in front of it gets more of it,
            // so its animations keep their frames; away again, it is an ordinary program.
            Over(run != null && WindowState != WindowState.Minimized);
            PauseAmbient();
        }

        /// <summary>The home screen coming forward from a minimized, dark window: each part
        /// let go of its last coming-in and hidden, the window shown, then the parts in.</summary>
        void EnterFromAway()
        {
            if (Motion)
                foreach (var el in new UIElement[] { TopBar }.Concat(HeroBox.Children.Cast<UIElement>()))
                {
                    el.BeginAnimation(OpacityProperty, null);
                    el.Opacity = 0;
                }
            Root.BeginAnimation(OpacityProperty, null);
            Root.Opacity = 1;
            Zoom(ShellScale, 1, 900, 1.04);
            EnterHome(230);
        }

        /// <summary>Above-normal priority while the launcher is shown over a running game.</summary>
        static void Over(bool on)
        {
            try
            {
                var want = on ? System.Diagnostics.ProcessPriorityClass.AboveNormal : System.Diagnostics.ProcessPriorityClass.Normal;
                using (var me = System.Diagnostics.Process.GetCurrentProcess())
                    if (me.PriorityClass != want) me.PriorityClass = want;
            }
            catch { }
        }

        // ------------------------------------------------------------------ Play's row

        /// <summary>Changes Play's row with <paramref name="apply"/> as a crossfade: a picture of
        /// what it showed shrinks a little and fades out where it was, while the new row rises
        /// into place and fades in.</summary>
        void CrossfadeRow(Action apply)
        {
            if (!Motion || !IsLoaded || !ActionRow.IsVisible || ActionRow.ActualWidth < 1)
            {
                apply();
                return;
            }
            // The picture takes some room around the row: Play's glow and ring reach outside it.
            const double pad = 24;
            var dpi = VisualTreeHelper.GetDpi(ActionRow);
            var w = ActionRow.ActualWidth + pad * 2;
            var h = ActionRow.ActualHeight + pad * 2;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
                dc.DrawRectangle(new VisualBrush(ActionRow) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
                    Viewbox = new Rect(-pad, -pad, w, h), ViewboxUnits = BrushMappingMode.Absolute }, null, new Rect(0, 0, w, h));
            var rtb = new RenderTargetBitmap((int)Math.Ceiling(w * dpi.DpiScaleX), (int)Math.Ceiling(h * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();

            ActionGhost.Source = rtb;
            // Negative on every side: the picture's room around the row takes no room in the
            // layout (it made the row 24 px taller for a moment and the heading above jumped).
            ActionGhost.Margin = new Thickness(-pad);
            ActionGhost.Visibility = Visibility.Visible;
            apply();

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            DoubleAnimation A(double from, double to, int ms, int delay = 0) =>
                new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease, BeginTime = TimeSpan.FromMilliseconds(delay) };

            // out: the old row fades and sinks back a little
            var gScale = (ScaleTransform)((TransformGroup)ActionGhost.RenderTransform).Children[0];
            var gMove = (TranslateTransform)((TransformGroup)ActionGhost.RenderTransform).Children[1];
            var fade = A(1, 0, 220);
            fade.Completed += (s, e) =>
            {
                if (ActionGhost.Source != rtb) return;   // a newer crossfade took over
                ActionGhost.Visibility = Visibility.Collapsed;
                ActionGhost.Source = null;
            };
            ActionGhost.BeginAnimation(OpacityProperty, fade);
            gScale.BeginAnimation(ScaleTransform.ScaleXProperty, A(1, 0.96, 260));
            gScale.BeginAnimation(ScaleTransform.ScaleYProperty, A(1, 0.96, 260));
            gMove.BeginAnimation(TranslateTransform.YProperty, A(0, -6, 260));

            // in: the new row rises into place a moment later
            var rScale = (ScaleTransform)((TransformGroup)ActionRow.RenderTransform).Children[0];
            var rMove = (TranslateTransform)((TransformGroup)ActionRow.RenderTransform).Children[1];
            ActionRow.Opacity = 0;
            ActionRow.BeginAnimation(OpacityProperty, A(0, 1, 300, 90));
            rScale.BeginAnimation(ScaleTransform.ScaleXProperty, A(0.97, 1, 360, 90));
            rScale.BeginAnimation(ScaleTransform.ScaleYProperty, A(0.97, 1, 360, 90));
            rMove.BeginAnimation(TranslateTransform.YProperty, A(10, 0, 360, 90));
        }

        bool morphing, morphPending;
        double playWidth = 258;

        /// <summary>Update | Skip turning into Play (Skip) or into the update running (Update):
        /// Skip folds into Update and fades, Update's inner corners round out and it takes
        /// Play's width while its words fade; then Play stands exactly there and its words, and
        /// the update's card beside it, come in.</summary>
        void MorphFromOffer(Action apply)
        {
            morphing = true;
            const int ms = 320;
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
            DoubleAnimation A(double from, double to, int dur, int delay = 0) =>
                new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(dur)) { EasingFunction = ease, BeginTime = TimeSpan.FromMilliseconds(delay) };

            var skipScale = new ScaleTransform();
            BtnSkip.RenderTransformOrigin = new Point(0, 0.5);
            BtnSkip.RenderTransform = skipScale;
            BtnSkip.BeginAnimation(WidthProperty, A(BtnSkip.ActualWidth, 0, ms));
            BtnSkip.BeginAnimation(MarginProperty, new ThicknessAnimation(BtnSkip.Margin, new Thickness(0), TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
            BtnSkip.BeginAnimation(OpacityProperty, A(1, 0, 180));
            skipScale.BeginAnimation(ScaleTransform.ScaleXProperty, A(1, 0.6, ms));

            var words = BtnUpdate.Content as UIElement;
            words?.BeginAnimation(OpacityProperty, A(1, 0, 160));
            BtnUpdate.BeginAnimation(WidthProperty, A(BtnUpdate.ActualWidth, playWidth, ms));
            BtnUpdate.BeginAnimation(Nav.RoundProperty, A(0, 1, ms));

            var done = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms + 10) };
            done.Tick += (s, e) =>
            {
                done.Stop();
                morphing = false;
                morphPending = false;
                rowKey = RowKey();
                apply();
                // back to rest for the next time Update | Skip is shown
                BtnSkip.BeginAnimation(WidthProperty, null);
                BtnSkip.BeginAnimation(MarginProperty, null);
                BtnSkip.BeginAnimation(OpacityProperty, null);
                skipScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                words?.BeginAnimation(OpacityProperty, null);
                BtnUpdate.BeginAnimation(WidthProperty, null);
                BtnUpdate.BeginAnimation(Nav.RoundProperty, null);
                if (rowKey == "offer") return;   // offered again meanwhile: shown as it is
                // Play now stands where Update was, the same white pill at Play's width: it takes
                // its own width, its words come in, then the light and the card beside it.
                GrowIn(playWidth);
            };
            done.Start();
        }

        /// <summary>Play's pill, just given its new look (Play, or the update running) while
        /// <paramref name="fromWidth"/> wide: it goes to its own width with its words fading in,
        /// and only then the light around it and the card beside it fade in, the card standing
        /// still where it is.</summary>
        void GrowIn(double fromWidth)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
            const int grow = 260;
            BtnPlay.ClearValue(WidthProperty);
            BtnPlay.UpdateLayout();
            var to = BtnPlay.ActualWidth;
            if (fromWidth > 0 && Math.Abs(to - fromWidth) > 0.5)
            {
                var a = new DoubleAnimation(fromWidth, to, TimeSpan.FromMilliseconds(grow)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
                BtnPlay.BeginAnimation(WidthProperty, a);
            }
            FadeIn(PlayContent, 120, 0);
            if (PrepLight.Visibility == Visibility.Visible) FadeIn(PrepLight, 320, grow);
            if (PrepPanel.Visibility == Visibility.Visible)
            {
                PrepPanel.RenderTransform = Transform.Identity;
                FadeIn(PrepPanel, 320, grow);
            }
        }

        /// <summary>Clear until <paramref name="delay"/>, then in over <paramref name="ms"/>, and
        /// left fully shown with no animation on it. (An animation waiting for its begin time
        /// shows the element as it is: hence the 0 set first.)</summary>
        static void FadeIn(UIElement el, int ms, int delay)
        {
            el.BeginAnimation(OpacityProperty, null);
            el.Opacity = 0;
            var a = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms))
            {
                BeginTime = TimeSpan.FromMilliseconds(delay),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            };
            fades[el] = a;
            a.Completed += (s, e) =>
            {
                // A later fade (or a stop of it) took the element over: leave it to that one.
                if (!fades.TryGetValue(el, out var last) || last != a) return;
                fades.Remove(el);
                el.BeginAnimation(OpacityProperty, null);
                el.Opacity = 1;
            };
            el.BeginAnimation(OpacityProperty, a);
        }

        static readonly Dictionary<UIElement, DoubleAnimation> fades = new Dictionary<UIElement, DoubleAnimation>();

        /// <summary>Play ⇄ the update running, in the one pill: on the way in Play's words fade
        /// and the update's take their place (then the light and the card come in); on the way
        /// back the light and the card fade first, then the words turn back to Play.</summary>
        void MorphPlayUpdate(bool toUpdate, Action apply)
        {
            morphing = true;
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
            int outMs = 0;
            if (!toUpdate)
            {
                // The light and the card go first, where they are.
                if (PrepLight.Visibility == Visibility.Visible)
                    PrepLight.BeginAnimation(OpacityProperty, new DoubleAnimation(PrepLight.Opacity, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
                if (PrepPanel.Visibility == Visibility.Visible)
                    PrepPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(PrepPanel.Opacity, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
                outMs = 240;
            }
            // The pill itself stays as it is: only its words swap, quickly, as it takes its new width.
            PlayContent.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(80)) { BeginTime = TimeSpan.FromMilliseconds(outMs) });
            var from = BtnPlay.ActualWidth;
            var done = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(outMs + 85) };
            done.Tick += (s, e) =>
            {
                done.Stop();
                morphing = false;
                morphPending = false;
                rowKey = RowKey();
                foreach (var el in new UIElement[] { PlayContent, PrepPanel, PrepLight })
                {
                    fades.Remove(el);
                    el.BeginAnimation(OpacityProperty, null);
                }
                PlayContent.Opacity = PrepPanel.Opacity = 1;
                apply();
                if (rowKey == "offer") return;
                GrowIn(from);
            };
            done.Start();
        }

        // ------------------------------------------------------------------ --shot

        /// <summary>Saves every page as a PNG in <see cref="App.ShotDir"/> and closes.</summary>
        void SaveFrame(string name)
        {
            Directory.CreateDirectory(App.ShotDir);
            UpdateLayout();
            var k = App.ShotScale;
            var rtb = new RenderTargetBitmap((int)(Root.ActualWidth * k), (int)(Root.ActualHeight * k), 96 * k, 96 * k, PixelFormats.Pbgra32);
            rtb.Render(Root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(Path.Combine(App.ShotDir, name + ".png"))) enc.Save(fs);
        }

        /// <summary>--shot: the boot and the home screen coming in, a frame every few tenths of a second.</summary>
        async Task BootFrames()
        {
            var start = DateTime.Now;
            foreach (var ms in new[] { 250, 700, 1150, 1550, 1800, 2050, 2400, 3000 })
            {
                var wait = ms - (DateTime.Now - start).TotalMilliseconds;
                if (wait > 0) await Task.Delay((int)wait);
                SaveFrame("boot-" + ms.ToString("D4"));
            }
        }

        async Task Shots()
        {
            async Task Save(string name)
            {
                await Task.Delay(900);
                SaveFrame(name);
            }
            // The focus ring shows for the design check; the sharp pictures (--scale) are for showing off.
            Nav.SetKeys(this, App.ShotScale == 1);
            await Task.Delay(1200);
            await Save("home");
            // A release newer than the one installed: Update | Skip in place of Play.
            latest = new Release { Tag = "v2099.01.01.01", Published = DateTime.UtcNow };
            UpdateState();
            await Save("update");
            // A first start, no victory.exe yet: Install alone, nothing to skip.
            var had = Cfg.VictoryExe;
            Cfg.VictoryExe = Path.Combine(Path.GetTempPath(), "no-victory", "victory.exe");
            UpdateState();
            await Save("install");
            Cfg.VictoryExe = had;
            // An update building: the parts compiled, then the last step.
            updating = true;
            parts = 530; partsDone = 312; partsBuilt = 220;
            partsStarted = DateTime.UtcNow.AddSeconds(-150);
            UpdateState();
            await Save("building");
            linkStarted = DateTime.UtcNow.AddSeconds(-40);
            partsDone = 529;
            UpdateState();
            await Save("linking");
            updating = false;
            parts = partsDone = partsBuilt = 0;
            partsStarted = linkStarted = default;
            latest = null;
            UpdateState();
            ShowLaunch(Loc.T("Starting"));
            await Save("launch");            HideLaunch(animate: false);
            foreach (var (tab, name) in new[] { (GameTab, "game"), (SettingsTab, "settings"), (LogTab, "log") })
            {
                GoTab(tab);
                await Save(name);
                // Each of the game's tabs, one card at a time.
                if (tab == GameTab)
                    for (int i = 1; i < GameTabs.Count; i++)
                    {
                        gameTab = GameTabs[i].Id;
                        foreach (var t in GameTabs) t.Selected = t.Id == gameTab;
                        MoveGameTabPill(false);
                        await Save("game-" + i);
                    }
            }
            GoTab(HomeTab);
            var ask = Ask(Loc.T("StopTitle"), Loc.T("StopText"), new[] { Loc.T("StopGame"), Loc.T("Cancel") }, 1);
            await Save("dialog");
            CloseDialog(1);
            // The window offering the build tools, all three missing.
            var tools = Ask(Loc.T("ToolsTitle"), Loc.F("ToolsText", "•  Git\n•  Rust\n•  Visual Studio Build Tools (C++)"),
                new[] { Loc.T("ToolsInstall"), Loc.T("Cancel") }, 1);
            await Save("tools");
            CloseDialog(1);
            Application.Current.Shutdown();
        }
    }
}
