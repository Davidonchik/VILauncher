using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Shell;
using VILauncher.Core;

namespace VILauncher
{
    /// <summary>CNF (larp) makes the game's pipelines inside the game: at the start it queues every
    /// pipeline earlier runs listed and holds the game at its menu until they are made (its own bar
    /// across the top), and later makes new ones as they come. The launcher follows that from the
    /// game's output: "… are queued listed=N queued=Q quad_mask_variants=V" once, then every 5 s
    /// the frame line's "(N being made)", and "every queued one is made, the title gets its input"
    /// when the hold ends. Shown beside Play and on the taskbar button (the launcher is away while
    /// playing), and kept for the next time: how many there are and how long it took.</summary>
    public partial class MainWindow
    {
        static readonly Regex CnfQueued = new Regex(@"are queued\b.*?\bqueued=(\d+)(?:.*?\bquad_mask_variants=(\d+))?", RegexOptions.Compiled);
        static readonly Regex CnfBeingMade = new Regex(@"\((\d+) being made\)", RegexOptions.Compiled);

        /// <summary>This run's pipelines: queued at the start (with their variants), being made now.</summary>
        long cnfTotal, cnfLeft = -1;
        DateTime cnfBegan;
        bool cnfHeld, cnfDone;
        /// <summary>(time, left) of the last minute, for the pace.</summary>
        readonly List<(DateTime at, long left)> cnfSamples = new List<(DateTime, long)>();

        bool CnfPreparing => LarpLike && run != null && cnfHeld && !cnfDone && cnfTotal > 0;

        void CnfRunBegins()
        {
            cnfTotal = 0;
            cnfLeft = -1;
            cnfHeld = cnfDone = false;
            cnfSamples.Clear();
            CnfTaskbar();
        }

        /// <summary>One line of the game's output on CNF.</summary>
        void CnfGameLine(string line)
        {
            if (line.IndexOf("pipeline", StringComparison.Ordinal) < 0 && line.IndexOf("being made", StringComparison.Ordinal) < 0) return;
            var m = CnfQueued.Match(line);
            if (m.Success)
            {
                cnfTotal = long.Parse(m.Groups[1].Value) + (m.Groups[2].Success ? long.Parse(m.Groups[2].Value) : 0);
                cnfBegan = DateTime.UtcNow;
                cnfHeld = cnfTotal > 0;
                cnfDone = false;
                cnfLeft = cnfTotal;
                cnfSamples.Clear();
                if (cnfHeld) Log(Loc.F("CnfPipesQueued", cnfTotal.ToString("N0")), LogLevel.Accent);
                CnfShow();
                return;
            }
            if (line.Contains("every queued one is made"))
            {
                CnfFinished();
                return;
            }
            m = CnfBeingMade.Match(line);
            if (m.Success && cnfHeld && !cnfDone)
            {
                cnfLeft = long.Parse(m.Groups[1].Value);
                cnfTotal = Math.Max(cnfTotal, cnfLeft);
                var now = DateTime.UtcNow;
                cnfSamples.Add((now, cnfLeft));
                cnfSamples.RemoveAll(s => now - s.at > TimeSpan.FromSeconds(60));
                CnfShow();
            }
        }

        void CnfFinished()
        {
            if (!cnfHeld || cnfDone) return;
            cnfDone = true;
            var took = DateTime.UtcNow - cnfBegan;
            Log(Loc.F("CnfPipesDone", cnfTotal.ToString("N0"), PrepClock(took)), LogLevel.Good);
            CnfStats.Save(cnfTotal, took);
            CnfShow();
        }

        /// <summary>The pace of the last minute (pipelines a second), or null before there is one.</summary>
        double? CnfRate()
        {
            if (cnfSamples.Count < 2) return null;
            var (a, b) = (cnfSamples[0], cnfSamples[cnfSamples.Count - 1]);
            var secs = (b.at - a.at).TotalSeconds;
            if (secs < 4 || a.left <= b.left) return null;
            return (a.left - b.left) / secs;
        }

        double CnfPercent() => cnfTotal > 0 && cnfLeft >= 0 ? Math.Max(0, Math.Min(100, (cnfTotal - cnfLeft) * 100.0 / cnfTotal)) : 0;

        /// <summary>Beside Play (UpdateState) and on the taskbar button.</summary>
        void CnfShow()
        {
            CnfTaskbar();
            UpdateState();
        }

        /// <summary>The Play row while the game makes its pipelines (from UpdateStateNow, run set).</summary>
        void CnfPrepPanel()
        {
            PrepPanel.Visibility = Visibility.Visible;
            PrepAgain.Visibility = Visibility.Collapsed;
            PrepBar.Visibility = Visibility.Visible;
            PrepBar.Value = CnfPercent();
            PrepStage.Text = Loc.T("CnfPipesStage");
            var made = Math.Max(0, cnfTotal - Math.Max(0, cnfLeft));
            var rate = CnfRate();
            PrepCount.Text = Loc.F("PrepPipesN", made.ToString("N0"), cnfTotal.ToString("N0"))
                + (rate is double r ? "  ·  " + Loc.F("PrepRate", r.ToString("N0")) : "");
            PrepEta.Visibility = Visibility.Visible;
            PrepEta.Text = rate is double v && v > 0 && cnfLeft > 0
                ? Loc.F("PrepEta", PrepClock(TimeSpan.FromSeconds(Math.Min(cnfLeft / v, 99 * 3600))))
                : CnfStats.Load() is (long, TimeSpan last) && last.TotalSeconds > 0
                    ? Loc.F("CnfPipesLast", PrepClock(last))
                    : Loc.T("PrepEtaSoon");
            PrepElapsed.Visibility = Visibility.Visible;
            PrepElapsed.Text = Loc.F("PrepElapsed", PrepClock(DateTime.UtcNow - cnfBegan));
        }

        void CnfTaskbar()
        {
            if (TaskbarItemInfo == null) TaskbarItemInfo = new TaskbarItemInfo();
            if (CnfPreparing)
            {
                TaskbarItemInfo.ProgressState = TaskbarItemProgressState.Normal;
                TaskbarItemInfo.ProgressValue = CnfPercent() / 100;
                TaskbarItemInfo.Description = Loc.T("CnfPipesStage") + " " + CnfPercent().ToString("0") + "%";
            }
            else
            {
                TaskbarItemInfo.ProgressState = TaskbarItemProgressState.None;
                TaskbarItemInfo.Description = null;
            }
        }

        /// <summary>The pipelines CNF had ready at the end of its last hold, and how long it took:
        /// shown on the home line ("… · 88,541 pipelines ready").</summary>
        static class CnfStats
        {
            static string File => Path.Combine(Updater.DataDir, "cnf-pipelines.txt");

            public static void Save(long count, TimeSpan took)
            {
                try
                {
                    Directory.CreateDirectory(Updater.DataDir);
                    System.IO.File.WriteAllText(File, count.ToString(CultureInfo.InvariantCulture) + " "
                        + ((long)took.TotalSeconds).ToString(CultureInfo.InvariantCulture) + " "
                        + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                }
                catch { }
            }

            public static (long count, TimeSpan took)? Load()
            {
                try
                {
                    var p = System.IO.File.ReadAllText(File).Split(' ');
                    return (long.Parse(p[0], CultureInfo.InvariantCulture), TimeSpan.FromSeconds(long.Parse(p[1], CultureInfo.InvariantCulture)));
                }
                catch { return null; }
            }

            public static void Clear() { try { System.IO.File.Delete(File); } catch { } }
        }

        /// <summary>The home line's addition on CNF: the pipelines ready from the last run.</summary>
        static string CnfPipesReady() =>
            CnfStats.Load() is (long n, TimeSpan _) && n > 0 ? "  ·  " + Loc.F("CnfPipesReady", n.ToString("N0")) : "";
    }
}
