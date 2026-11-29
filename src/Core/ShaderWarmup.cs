// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace VILauncher.Core
{
    /// <summary>
    /// `victory preload` in the launcher's own window: translates the title's shaders and makes
    /// the pipelines before Play, with its lines shown as they come. Stoppable; its progress is
    /// the same cache a later Play reads.
    /// </summary>
    public sealed class ShaderWarmup
    {
        public Process Process { get; private set; }
        public bool Stopped { get; private set; }
        public event Action<string> Line;
        public event Action<string> Error;
        public event Action<int> Exited;

        public bool Start(string victory, string game, int jobs)
        {
            var folder = Path.GetDirectoryName(game);
            if (string.IsNullOrEmpty(folder)) return false;
            var args = new StringBuilder("preload");
            if (jobs > 0) args.Append(" --jobs ").Append(jobs);
            args.Append(' ').Append(Q(folder));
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
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (s, e) => { if (e.Data != null) Line?.Invoke(e.Data); };
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) Error?.Invoke(Clean(e.Data)); };
            p.Exited += (s, e) => { int code; try { code = p.ExitCode; } catch { code = -1; } Exited?.Invoke(code); };
            if (!p.Start()) return false;
            try { p.StandardInput.Close(); } catch { }
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            Process = p;
            return true;
        }

        public void Stop()
        {
            Stopped = true;
            int id;
            try
            {
                if (Process == null || Process.HasExited) return;
                id = Process.Id;
            }
            catch { return; }
            try
            {
                using (System.Diagnostics.Process.Start(new ProcessStartInfo("taskkill", $"/PID {id} /T /F")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                })) { }
            }
            catch { }
            try { if (Process != null && !Process.HasExited) Process.Kill(); } catch { }
        }

        static string Q(string a) => "\"" + (a ?? "").Replace("\"", "\\\"") + "\"";
        static string Clean(string line) => Regex.Replace(line, @"\x1B\[[0-?]*[ -/]*[@-~]", "");
    }
}
