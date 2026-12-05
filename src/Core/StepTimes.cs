// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace VILauncher.Core
{
    /// <summary>
    /// How long each step of the shader preparation took to reach each 2% the last time it ran to
    /// its end, and how many things it had: the time left of the next run of it. A step does the
    /// same work in the same order each time (Darner's pipeline library: the quick loading
    /// pipelines first, the slow ones last, 170 a second at first and 6 at the end), so the time
    /// that run took from here to its end, at this run's pace so far, says far better what is left
    /// than a rate does. Kept in prep-times.txt beside config.json.
    /// </summary>
    public static class StepTimes
    {
        /// <summary>The time at 0%, 2%, … 100% (51 points), and the count of the step.</summary>
        public sealed class Curve
        {
            public long Count;
            public double[] At = new double[Points];
        }

        const int Points = 51;
        static string FilePath => Path.Combine(Config.Dir, "prep-times.txt");

        /// <summary>The curves kept, by step name (empty when there are none).</summary>
        public static Dictionary<string, Curve> Load(string path = null)
        {
            var curves = new Dictionary<string, Curve>();
            try
            {
                foreach (var line in File.ReadAllLines(path ?? FilePath))
                {
                    var p = line.Split(' ');
                    if (p.Length != 2 + Points || !long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var count)) continue;
                    var c = new Curve { Count = count };
                    var ok = true;
                    for (int i = 0; i < Points && ok; i++)
                        ok = double.TryParse(p[2 + i], NumberStyles.Float, CultureInfo.InvariantCulture, out c.At[i]);
                    if (ok) curves[p[0]] = c;
                }
            }
            catch { }
            return curves;
        }

        public static void Save(Dictionary<string, Curve> curves, string path = null)
        {
            try
            {
                path = path ?? FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllLines(path, curves.Select(kv =>
                    kv.Key + " " + kv.Value.Count.ToString(CultureInfo.InvariantCulture) + " "
                    + string.Join(" ", kv.Value.At.Select(t => t.ToString("0.###", CultureInfo.InvariantCulture)))));
            }
            catch { }
        }

        /// <summary>A step's curve from its counts (seconds since it began, its share done), or null
        /// when it did not run to its end (98% or more) or took under 5 s (nothing to learn).</summary>
        public static Curve Record(IList<(double Seconds, double Percent)> trace, long count)
        {
            if (trace.Count == 0) return null;
            var last = trace[trace.Count - 1];
            if (last.Percent < 98 || last.Seconds < 5) return null;
            var points = new List<(double Seconds, double Percent)> { (0, 0) };
            foreach (var t in trace)
                if (t.Percent >= points[points.Count - 1].Percent && t.Seconds >= points[points.Count - 1].Seconds) points.Add(t);
            var curve = new Curve { Count = count };
            int j = 1;
            for (int i = 0; i < Points; i++)
            {
                var p = i * 2.0;
                while (j < points.Count - 1 && points[j].Percent < p) j++;
                var (a, b) = (points[j - 1], points[j]);
                curve.At[i] = b.Percent <= a.Percent || p >= b.Percent
                    ? b.Seconds
                    : a.Seconds + (b.Seconds - a.Seconds) * Math.Max(0, p - a.Percent) / (b.Percent - a.Percent);
            }
            // From the last count to the end: the pace of the last stretch.
            if (last.Percent < 100)
            {
                var k = Math.Max(1, (int)(last.Percent / 2) - 5);
                var pace = (curve.At[(int)(last.Percent / 2)] - curve.At[k]) / Math.Max(2, last.Percent - k * 2);
                for (int i = (int)(last.Percent / 2) + 1; i < Points; i++) curve.At[i] = last.Seconds + pace * (i * 2 - last.Percent);
            }
            return curve;
        }

        /// <summary>The time a curve took to reach <paramref name="percent"/>.</summary>
        public static double TimeAt(Curve c, double percent)
        {
            var x = Math.Max(0, Math.Min(100, percent)) / 2;
            var lo = (int)Math.Floor(x);
            if (lo >= Points - 1) return c.At[Points - 1];
            return c.At[lo] + (c.At[lo + 1] - c.At[lo]) * (x - lo);
        }

        /// <summary>Whether the curve is of the same work: a count within a fifth of this run's
        /// (none known: any).</summary>
        public static bool Fits(Curve c, long count) =>
            c != null && c.At[Points - 1] > 0 && (count <= 0 || c.Count <= 0 || Math.Abs(count - c.Count) <= c.Count / 5);

        /// <summary>The time left at <paramref name="percent"/> after <paramref name="seconds"/>:
        /// the curve's time from here to its end, times how much slower this run has been than the
        /// curve: from the start, and over the stretch since <paramref name="since"/> (a count of a
        /// minute or so ago) when there is one, the two halved (a tenth to ten times; as the
        /// curve's while it covers under 3 s).</summary>
        public static double Left(Curve c, double percent, double seconds, (double Seconds, double Percent)? since = null)
        {
            var here = TimeAt(c, percent);
            var rest = Math.Max(0, c.At[Points - 1] - here);
            double? whole = here >= 3 ? seconds / here : (double?)null;
            double? recent = null;
            if (since is var s && s.HasValue)
            {
                var curveSpan = here - TimeAt(c, s.Value.Percent);
                if (curveSpan >= 3) recent = (seconds - s.Value.Seconds) / curveSpan;
            }
            var pace = whole.HasValue && recent.HasValue ? (whole.Value + recent.Value) / 2 : whole ?? recent ?? 1;
            return rest * Math.Max(0.1, Math.Min(10, pace));
        }
    }
}
