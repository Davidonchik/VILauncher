// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace VILauncher.Core
{
    public sealed class ProcResult
    {
        public int Code;
        public string Out = "";
        public string Err = "";
        public bool Ok => Code == 0;
        /// <summary>The most useful line of output for a message.</summary>
        public string Message
        {
            get
            {
                var text = (Err ?? "").Trim();
                if (text.Length == 0) text = (Out ?? "").Trim();
                var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var fatal = lines.FirstOrDefault(l => l.StartsWith("fatal:", StringComparison.OrdinalIgnoreCase)
                                                   || l.StartsWith("error:", StringComparison.OrdinalIgnoreCase));
                return (fatal ?? lines.LastOrDefault() ?? ("exit " + Code)).Trim();
            }
        }
    }

    /// <summary>Runs console programs hidden, off the interface thread.</summary>
    public static class Proc
    {
        public static Task<ProcResult> Run(string file, IEnumerable<string> args, string dir = null,
            int timeoutMs = 0, IDictionary<string, string> env = null)
        {
            return Task.Run(() =>
            {
                var psi = new ProcessStartInfo
                {
                    FileName = file,
                    Arguments = string.Join(" ", args.Select(Quote)),
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    RedirectStandardInput = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                };
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) psi.WorkingDirectory = dir;
                if (env != null) foreach (var kv in env) psi.EnvironmentVariables[kv.Key] = kv.Value;

                var res = new ProcResult();
                Process p;
                try { p = Process.Start(psi); }
                catch (Exception e) { res.Code = -1; res.Err = e.Message; return res; }
                using (p)
                {
                    // Nothing may wait for an answer on the console: no input at all.
                    try { p.StandardInput.Close(); } catch { }
                    var outTask = p.StandardOutput.ReadToEndAsync();
                    var errTask = p.StandardError.ReadToEndAsync();
                    var done = timeoutMs > 0 ? p.WaitForExit(timeoutMs) : p.WaitForExitTrue();
                    if (!done)
                    {
                        try { p.Kill(); } catch { }
                        res.Code = -2;
                        res.Err = "timed out after " + (timeoutMs / 1000) + " s";
                        return res;
                    }
                    p.WaitForExit();
                    res.Code = p.ExitCode;
                    res.Out = outTask.Result;
                    res.Err = errTask.Result;
                }
                return res;
            });
        }

        static bool WaitForExitTrue(this Process p) { p.WaitForExit(); return true; }

        /// <summary>One argument as CommandLineToArgvW reads it back.</summary>
        public static string Quote(string a)
        {
            if (a == null) return "\"\"";
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
            var sb = new StringBuilder("\"");
            int slashes = 0;
            foreach (var ch in a)
            {
                if (ch == '\\') { slashes++; continue; }
                if (ch == '"') { sb.Append('\\', slashes * 2 + 1); sb.Append('"'); }
                else { sb.Append('\\', slashes); sb.Append(ch); }
                slashes = 0;
            }
            sb.Append('\\', slashes * 2);
            sb.Append('"');
            return sb.ToString();
        }

        /// <summary>A program on PATH, or null.</summary>
        public static string Which(string exe, params string[] alsoTry)
        {
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var d in path.Split(';'))
            {
                try
                {
                    if (d.Trim().Length == 0) continue;
                    var f = Path.Combine(d.Trim().Trim('"'), exe);
                    if (File.Exists(f)) return f;
                }
                catch { }
            }
            foreach (var f in alsoTry)
            {
                var full = Environment.ExpandEnvironmentVariables(f);
                if (File.Exists(full)) return full;
            }
            return null;
        }

        /// <summary>PATH again from the registry: installers change it for new processes only.</summary>
        public static void ReloadPath()
        {
            var m = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "";
            var u = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User) ?? "";
            Environment.SetEnvironmentVariable("PATH", m + ";" + u);
        }

        /// <summary>Opens a folder, file or link with the shell.</summary>
        public static void Open(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
        }
    }
}
