// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace VILauncher.Core
{
    /// <summary>A radio button bound to a string setting: checked when the setting equals the parameter.</summary>
    public sealed class EqConverter : IValueConverter
    {
        public object Convert(object value, Type t, object p, CultureInfo c) => string.Equals(value?.ToString(), p?.ToString());
        public object ConvertBack(object value, Type t, object p, CultureInfo c) => value is bool b && b ? p : Binding.DoNothing;
    }

    public sealed class BoolVis : IValueConverter
    {
        public bool Invert { get; set; }
        public object Convert(object value, Type t, object p, CultureInfo c) =>
            (value is bool b && b) ^ Invert ? Visibility.Visible : Visibility.Collapsed;
        public object ConvertBack(object value, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }

    /// <summary>Collapsed for null, an empty string or zero.</summary>
    public sealed class SomeVis : IValueConverter
    {
        public bool Invert { get; set; }
        public object Convert(object value, Type t, object p, CultureInfo c)
        {
            bool some = value != null && !(value is string s && s.Length == 0) && !(value is int i && i == 0);
            return some ^ Invert ? Visibility.Visible : Visibility.Collapsed;
        }
        public object ConvertBack(object value, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }

    /// <summary>A plate under a line of text (the Chip style): shown only while the text is, and
    /// has words: (the text, its visibility).</summary>
    public sealed class ChipVis : IMultiValueConverter
    {
        public object Convert(object[] v, Type t, object p, CultureInfo c) =>
            v.Length > 1 && v[0] is string s && s.Length > 0 && v[1] is Visibility vis && vis == Visibility.Visible
                ? Visibility.Visible : Visibility.Collapsed;
        public object[] ConvertBack(object value, Type[] t, object p, CultureInfo c) => null;
    }

    /// <summary>True for anything but null.</summary>
    public sealed class SomeBool : IValueConverter
    {
        public object Convert(object value, Type t, object p, CultureInfo c) => value != null;
        public object ConvertBack(object value, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }

    /// <summary>A height to the corner radius of a pill of that height: half of it, plus the
    /// parameter for a ring or glow drawn that much outside the pill.</summary>
    public sealed class PillRadius : IValueConverter
    {
        public object Convert(object value, Type t, object p, CultureInfo c)
        {
            var h = value is double d && d > 0 ? d : 0;
            var extra = p == null ? 0 : System.Convert.ToDouble(p, CultureInfo.InvariantCulture);
            return new CornerRadius(h / 2 + extra);
        }
        public object ConvertBack(object value, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }

    /// <summary>Nav.Round to Update's corners: round outside (30), nearly square inside (7)
    /// rounding up to 30 as it turns into Play; the parameter is added for a ring or glow.</summary>
    public sealed class SplitRadius : IValueConverter
    {
        public object Convert(object value, Type t, object p, CultureInfo c)
        {
            var round = value is double d ? Math.Max(0, Math.Min(1, d)) : 0;
            var extra = p == null ? 0 : System.Convert.ToDouble(p, CultureInfo.InvariantCulture);
            var inner = 7 + extra + 23 * round;
            return new CornerRadius(30 + extra, inner, inner, 30 + extra);
        }
        public object ConvertBack(object value, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }

    public sealed class MulConverter : IValueConverter
    {
        public object Convert(object value, Type t, object p, CultureInfo c) =>
            System.Convert.ToDouble(value, CultureInfo.InvariantCulture) * System.Convert.ToDouble(p, CultureInfo.InvariantCulture);
        public object ConvertBack(object value, Type t, object p, CultureInfo c) => Binding.DoNothing;
    }
}
