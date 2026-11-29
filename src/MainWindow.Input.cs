// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VILauncher.Core;

namespace VILauncher
{
    /// <summary>
    /// Keyboard, mouse and gamepad. Arrows and the D-pad move focus to the nearest control in that
    /// direction, as on a console; Enter / A presses it, Esc / B goes back, LB / RB change the tab.
    /// The focus ring shows only while keys or the pad are in use.
    /// </summary>
    public partial class MainWindow
    {
        readonly Gamepad pad = new Gamepad();
        DispatcherTimer padTimer;

        void InitInput()
        {
            PreviewKeyDown += OnPreviewKeyDown;
            PreviewMouseDown += (s, e) => SetKeysMode(false);
            pad.Pressed += OnPad;
            padTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
            padTimer.Tick += (s, e) => pad.Poll();
            // The pad drives the launcher only while it is the active window: never during the game.
            Activated += (s, e) => { activatedAt = DateTime.UtcNow; padTimer.Start(); };
            Deactivated += (s, e) => padTimer.Stop();
        }

        DateTime activatedAt;

        /// <summary>A key or pad button still held from the window before (the game closing, an
        /// Alt+Tab): the first half second after the launcher comes forward does not count.</summary>
        bool JustActivated => (DateTime.UtcNow - activatedAt).TotalMilliseconds < 500;

        void SetKeysMode(bool on)
        {
            if (Nav.GetKeys(this) != on) Nav.SetKeys(this, on);
        }

        static bool IsArrow(Key k) => k == Key.Up || k == Key.Down || k == Key.Left || k == Key.Right;

        static FocusNavigationDirection Dir(Key k) =>
            k == Key.Up ? FocusNavigationDirection.Up : k == Key.Down ? FocusNavigationDirection.Down
            : k == Key.Left ? FocusNavigationDirection.Left : FocusNavigationDirection.Right;

        void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            // A held key repeats into the window: it drives the focus only once keys already do.
            if ((e.IsRepeat && !Nav.GetKeys(this)) || JustActivated) { e.Handled = IsArrow(key) || key == Key.Enter || key == Key.Space; return; }
            if (IsArrow(key) || key == Key.Tab || key == Key.Enter || key == Key.Escape || key == Key.Space)
                SetKeysMode(true);
            e.Handled = HandleKey(key, Keyboard.Modifiers, fromPad: false);
        }

        /// <summary>Shared by the keyboard and the pad. True when the key was used.</summary>
        bool HandleKey(Key key, ModifierKeys mods, bool fromPad)
        {
            bool ctrl = (mods & ModifierKeys.Control) != 0, shift = (mods & ModifierKeys.Shift) != 0;
            var focused = Keyboard.FocusedElement;

            if (DialogOpen)
            {
                if (key == Key.Escape) { CloseDialog(dialogCancel); return true; }
                if (IsArrow(key)) { if (Navigate(Dir(key), DialogCard)) Sfx.Play(Sound.Move); return true; }
                if (fromPad && key == Key.Enter) { ActivateFocused(); return true; }
                return key == Key.Tab;
            }
            // The game starting: only its Close the game is there to press.
            if (LaunchOpen)
            {
                // Only what is on the start screen takes keys: never Play behind it.
                var onLayer = focused is DependencyObject fd && LaunchLayer.IsAncestorOf(fd);
                if (IsArrow(key)) { Navigate(Dir(key), LaunchLayer); return true; }
                if (fromPad && key == Key.Enter) { if (onLayer) ActivateFocused(); return true; }
                if ((key == Key.Enter || key == Key.Space) && !onLayer) return true;
                return key == Key.Escape || key == Key.Tab;
            }

            if (ctrl && key == Key.Tab) { GoTab((page + (shift ? PageCount - 1 : 1)) % PageCount); return true; }
            if (ctrl && key >= Key.D1 && key <= Key.D4) { GoTab(key - Key.D1); return true; }
            if (key == Key.F11) { ToggleMax(); return true; }
            if (key == Key.Escape) return Back();

            if (key == Key.Enter && focused is TextBox tb)
            {
                tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                Navigate(FocusNavigationDirection.Down, null);
                return true;
            }

            if (IsArrow(key))
            {
                bool horizontal = key == Key.Left || key == Key.Right;
                if (focused is TextBox && horizontal && !fromPad) return false;
                // A value between arrows in the Game tab: left and right change it.
                if (horizontal && focused is Button b && b.DataContext is MenuSetting m && !m.IsToggle && !IsQuick(b))
                {
                    m.Step(key == Key.Left ? -1 : 1);
                    Sfx.Play(Sound.Toggle);
                    return true;
                }
                var moved = Navigate(Dir(key), null);
                if (moved) Sfx.Play(Sound.Move);
                return true;
            }
            return false;
        }

        bool IsQuick(DependencyObject d) => Quick.IsAncestorOf(d);

        /// <summary>Esc / B: one step back.</summary>
        bool Back()
        {
            if (page != HomeTab) { GoTab(HomeTab); Sfx.Play(Sound.Back); return true; }
            var home = UpdateSplit.IsVisible ? (object)BtnUpdate : BtnPlay;
            if (Keyboard.FocusedElement != home) { FocusHome(); Sfx.Play(Sound.Back); return true; }
            return false;
        }

        void FocusHome()
        {
            if (page != HomeTab) return;
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (UpdateSplit.IsVisible) BtnUpdate.Focus();
                else if (BtnPlay.IsEnabled && BtnPlay.IsVisible) BtnPlay.Focus();
                else if (BtnFix.IsVisible) BtnFix.Focus();
            }));
        }

        // ------------------------------------------------------------------ gamepad

        void OnPad(PadButton b)
        {
            if (!IsActive || JustActivated) return;
            SetKeysMode(true);
            switch (b)
            {
                case PadButton.Up: HandleKey(Key.Up, ModifierKeys.None, true); break;
                case PadButton.Down: HandleKey(Key.Down, ModifierKeys.None, true); break;
                case PadButton.Left: HandleKey(Key.Left, ModifierKeys.None, true); break;
                case PadButton.Right: HandleKey(Key.Right, ModifierKeys.None, true); break;
                case PadButton.A:
                    if (DialogOpen) HandleKey(Key.Enter, ModifierKeys.None, true);
                    else ActivateFocused();
                    break;
                case PadButton.B: HandleKey(Key.Escape, ModifierKeys.None, true); break;
                case PadButton.LB: if (!DialogOpen && !LaunchOpen) GoTab((page + PageCount - 1) % PageCount); break;
                case PadButton.RB: if (!DialogOpen && !LaunchOpen) GoTab((page + 1) % PageCount); break;
                case PadButton.Start:
                    if (!DialogOpen && run == null)
                    {
                        GoTab(HomeTab);
                        if (UpdateSplit.IsVisible) UpdateMain_Click(BtnUpdate, null); else Play_Click(BtnPlay, null);
                    }
                    break;
            }
        }

        /// <summary>A / Enter on whatever has focus.</summary>
        void ActivateFocused()
        {
            switch (Keyboard.FocusedElement)
            {
                case RadioButton rb:
                    rb.IsChecked = true;
                    rb.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, rb));
                    break;
                case CheckBox cb:
                    cb.IsChecked = !(cb.IsChecked ?? false);
                    cb.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, cb));
                    break;
                case Button btn:
                    if (btn.IsEnabled) btn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, btn));
                    break;
                case TextBox _:
                    Navigate(FocusNavigationDirection.Down, null);
                    break;
                default:
                    if (page == HomeTab) FocusHome(); else Navigate(FocusNavigationDirection.Down, null);
                    break;
            }
        }

        // ------------------------------------------------------------------ spatial focus

        FrameworkElement ActivePage => Pages[page];

        /// <summary>Moves focus to the nearest focusable control in <paramref name="dir"/>.</summary>
        bool Navigate(FocusNavigationDirection dir, FrameworkElement scope)
        {
            var roots = scope != null ? new[] { scope } : new[] { TopBar, ActivePage };
            var all = new List<FrameworkElement>();
            foreach (var r in roots) Collect(r, all);
            if (all.Count == 0) return false;

            var from = Keyboard.FocusedElement as FrameworkElement;
            if (from == null || !roots.Any(r => r.IsAncestorOf(from)))
            {
                // Coming from nowhere: the first control of the page (not the tab bar).
                FocusOn(all.FirstOrDefault(c => !TopBar.IsAncestorOf(c)) ?? all[0]);
                return true;
            }
            Rect fr;
            try { fr = Bounds(from); } catch { return false; }
            var fc = new Point(fr.X + fr.Width / 2, fr.Y + fr.Height / 2);

            FrameworkElement best = null;
            double bestScore = double.MaxValue;
            foreach (var c in all)
            {
                if (c == from || c.IsAncestorOf(from) || from.IsAncestorOf(c)) continue;
                Rect cr;
                try { cr = Bounds(c); } catch { continue; }
                var cc = new Point(cr.X + cr.Width / 2, cr.Y + cr.Height / 2);
                double primary, cross;
                switch (dir)
                {
                    case FocusNavigationDirection.Down:
                        if (cc.Y <= fc.Y + 4 || cr.Bottom <= fr.Bottom) continue;
                        primary = Math.Max(0, cr.Top - fr.Bottom);
                        cross = Gap(fr.Left, fr.Right, cr.Left, cr.Right) + Math.Abs(cc.X - fc.X) * 0.12;
                        break;
                    case FocusNavigationDirection.Up:
                        if (cc.Y >= fc.Y - 4 || cr.Top >= fr.Top) continue;
                        primary = Math.Max(0, fr.Top - cr.Bottom);
                        cross = Gap(fr.Left, fr.Right, cr.Left, cr.Right) + Math.Abs(cc.X - fc.X) * 0.12;
                        break;
                    case FocusNavigationDirection.Right:
                        if (cc.X <= fc.X + 4 || cr.Right <= fr.Right) continue;
                        primary = Math.Max(0, cr.Left - fr.Right);
                        cross = Gap(fr.Top, fr.Bottom, cr.Top, cr.Bottom) * 1.5 + Math.Abs(cc.Y - fc.Y) * 0.25;
                        break;
                    default:
                        if (cc.X >= fc.X - 4 || cr.Left >= fr.Left) continue;
                        primary = Math.Max(0, fr.Left - cr.Right);
                        cross = Gap(fr.Top, fr.Bottom, cr.Top, cr.Bottom) * 1.5 + Math.Abs(cc.Y - fc.Y) * 0.25;
                        break;
                }
                var score = primary + cross * 2;
                if (score < bestScore) { bestScore = score; best = c; }
            }
            if (best == null) return false;
            FocusOn(best);
            return true;
        }

        static double Gap(double a1, double a2, double b1, double b2) => b2 < a1 ? a1 - b2 : b1 > a2 ? b1 - a2 : 0;

        Rect Bounds(FrameworkElement el) => el.TransformToAncestor(Root).TransformBounds(new Rect(el.RenderSize));

        void FocusOn(FrameworkElement el)
        {
            el.Focus();
            // Keep a little of what is around it in view, so the list scrolls before the end.
            el.BringIntoView(new Rect(-20, -60, el.ActualWidth + 40, el.ActualHeight + 120));
        }

        /// <summary>Controls a user can reach: visible, enabled and focusable.</summary>
        static void Collect(DependencyObject node, List<FrameworkElement> into)
        {
            if (node is UIElement u && (!u.IsVisible || u.Opacity < 0.05)) return;
            if (node is FrameworkElement fe && fe.Focusable && fe.IsEnabled && KeyboardNavigation.GetIsTabStop(fe)
                && (fe is ButtonBase || fe is TextBox))
            {
                into.Add(fe);
                return;   // nothing focusable inside these
            }
            var n = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < n; i++) Collect(VisualTreeHelper.GetChild(node, i), into);
        }
    }
}
