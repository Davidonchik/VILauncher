// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace VILauncher.Core
{
    /// <summary>A program the build of VIctory-NVIDIA needs, and how winget puts it in place.</summary>
    public sealed class Tool
    {
        public string Name;
        public string[] Winget;
        /// <summary>Its publisher's download page, for a PC without winget.</summary>
        public string Page;
    }

    /// <summary>
    /// What building VIctory-NVIDIA with our interface needs on this PC (git, Rust, the Visual
    /// Studio Build Tools with C++), found where their installers put them, and put in place by
    /// winget from their own publishers when missing.
    /// </summary>
    public static class Tools
    {
        public static string Git() => Proc.Which("git.exe", @"%ProgramFiles%\Git\cmd\git.exe", @"%LOCALAPPDATA%\Programs\Git\cmd\git.exe");

        public static string Cargo() => Proc.Which("cargo.exe", @"%USERPROFILE%\.cargo\bin\cargo.exe");

        public static string Winget() => Proc.Which("winget.exe", @"%LOCALAPPDATA%\Microsoft\WindowsApps\winget.exe");

        /// <summary>A Visual Studio (Build Tools or any edition) with the C++ compiler and linker:
        /// what Rust's MSVC target links with.</summary>
        public static bool Msvc()
        {
            var vswhere = Environment.ExpandEnvironmentVariables(@"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe");
            if (!File.Exists(vswhere)) return false;
            try
            {
                var psi = new ProcessStartInfo(vswhere, "-products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath")
                {
                    UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true,
                };
                using (var p = Process.Start(psi))
                {
                    var text = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(15000);
                    return text.Trim().Length > 0;
                }
            }
            catch { return false; }
        }

        static readonly Tool GitTool = new Tool { Name = "Git", Winget = new[] { "Git.Git" }, Page = "https://git-scm.com/download/win" };
        static readonly Tool RustTool = new Tool { Name = "Rust", Winget = new[] { "Rustlang.Rustup" }, Page = "https://rustup.rs" };
        static readonly Tool MsvcTool = new Tool
        {
            Name = "Visual Studio Build Tools (C++)",
            Page = "https://visualstudio.microsoft.com/visual-cpp-build-tools/",
            Winget = new[] { "Microsoft.VisualStudio.2022.BuildTools", "--override",
                "--passive --wait --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended" },
        };

        /// <summary>All three, in the order they are put in place (the demo's "missing").</summary>
        public static List<Tool> All() => new List<Tool> { GitTool, RustTool, MsvcTool };

        /// <summary>What is missing, in the order it is put in place. Slow-ish (vswhere): off
        /// the interface thread.</summary>
        public static List<Tool> Missing()
        {
            var list = new List<Tool>();
            if (Git() == null) list.Add(GitTool);
            if (Cargo() == null) list.Add(RustTool);
            if (!Msvc()) list.Add(MsvcTool);
            return list;
        }

        /// <summary>One tool by winget, silently, its agreements accepted (the player agreed to
        /// that in the launcher's window). True when it is there afterwards.</summary>
        public static async Task<bool> Install(Tool tool, Action<string> log)
        {
            var winget = Winget();
            if (winget == null) return false;
            var args = new List<string> { "install", "--id", tool.Winget[0], "-e", "--source", "winget", "--silent",
                "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity" };
            args.AddRange(tool.Winget.Skip(1));
            var r = await Proc.Run(winget, args);
            log?.Invoke("winget " + tool.Winget[0] + ": exit " + r.Code + (r.Ok ? "" : " — " + r.Message));
            Proc.ReloadPath();
            return await Task.Run(() => tool == GitTool ? Git() != null : tool == RustTool ? Cargo() != null : Msvc());
        }
    }
}
