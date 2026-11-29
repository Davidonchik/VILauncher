// SPDX-License-Identifier: GPL-3.0-or-later
using System.Windows;

namespace VILauncher.Core
{
    /// <summary>
    /// Nav.Keys (inherited): true while the keyboard or the pad drives the launcher. Templates
    /// draw the white focus ring only then, so a mouse click never leaves a ring behind.
    /// </summary>
    public static class Nav
    {
        public static readonly DependencyProperty KeysProperty = DependencyProperty.RegisterAttached(
            "Keys", typeof(bool), typeof(Nav),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

        public static bool GetKeys(DependencyObject d) => (bool)d.GetValue(KeysProperty);
        public static void SetKeys(DependencyObject d, bool value) => d.SetValue(KeysProperty, value);

        /// <summary>Nav.Round, 0 to 1: how far Update's square inner corners have rounded into
        /// Play's pill (animated as Skip folds into it).</summary>
        public static readonly DependencyProperty RoundProperty = DependencyProperty.RegisterAttached(
            "Round", typeof(double), typeof(Nav), new FrameworkPropertyMetadata(0.0));

        public static double GetRound(DependencyObject d) => (double)d.GetValue(RoundProperty);
        public static void SetRound(DependencyObject d, double value) => d.SetValue(RoundProperty, value);
    }
}
