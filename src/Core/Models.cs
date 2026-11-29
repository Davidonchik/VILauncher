// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Windows.Media;

namespace VILauncher.Core
{
    public enum LogLevel { Info, Good, Warn, Bad, Accent }

    /// <summary>A line of the Log tab.</summary>
    public sealed class LogEntry
    {
        static readonly Brush[] Brushes = { Frozen("#B3FFFFFF"), Frozen("#4ADE80"), Frozen("#FBBF24"), Frozen("#F87171"), Frozen("#FF5FAE") };

        static Brush Frozen(string c)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c));
            b.Freeze();
            return b;
        }

        public LogEntry(string text, LogLevel level)
        {
            Time = DateTime.Now.ToString("HH:mm:ss");
            Text = text;
            Level = level;
        }

        public string Time { get; }
        public string Text { get; }
        public LogLevel Level { get; }
        public Brush Brush => Brushes[(int)Level];
    }
}
