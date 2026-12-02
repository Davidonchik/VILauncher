// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace VILauncher.Core
{
    /// <summary>
    /// The launcher's own updates, from its GitHub releases: at start the newest release is
    /// looked up, and when it is newer than this exe its VI-Launcher.exe is downloaded, checked
    /// against the SHA-256 GitHub gives for it, and put in this exe's place (this one is renamed
    /// to .old first: a running exe can be renamed, not overwritten), then started. The .old one
    /// goes at the next start. The same for an installed launcher and a portable one.
    /// </summary>
    public static class SelfUpdate
    {
        public const string Repo = "Davidonchik/VILauncher";
        const string Asset = "VI-Launcher.exe";

        public sealed class Found
        {
            public Version Version;
            public string Tag, Url, Sha256;
            public long Size;
        }

        /// <summary>This exe, where it runs from.</summary>
        public static string Exe => Process.GetCurrentProcess().MainModule.FileName;

        /// <summary>This exe's version, four parts (2.0.1 is 2.0.1.0).</summary>
        public static Version Current => Four(Assembly.GetExecutingAssembly().GetName().Version);

        static Version Four(Version v) => new Version(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build), Math.Max(0, v.Revision));

        /// <summary>The .old exe an update left: gone now that the new one runs.</summary>
        public static void CleanUp()
        {
            try
            {
                var old = Exe + ".old";
                if (File.Exists(old)) File.Delete(old);
            }
            catch { }
        }

        /// <summary>The newest release when it is newer than this exe and has the launcher's
        /// exe; null otherwise, or offline.</summary>
        public static async Task<Found> Check()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("VI-Launcher");
                    http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                    var json = await http.GetStringAsync("https://api.github.com/repos/" + Repo + "/releases/latest").ConfigureAwait(false);
                    var root = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
                    var tag = Convert.ToString(root["tag_name"]);
                    if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v)) return null;
                    var found = new Found { Version = Four(v), Tag = tag };
                    if (found.Version <= Current) return null;
                    if (root.TryGetValue("assets", out var a) && a is object[] assets)
                        foreach (Dictionary<string, object> asset in assets)
                        {
                            if (!string.Equals(Convert.ToString(asset["name"]), Asset, StringComparison.OrdinalIgnoreCase)) continue;
                            found.Url = Convert.ToString(asset["browser_download_url"]);
                            found.Size = Convert.ToInt64(asset["size"]);
                            // "sha256:…", given by GitHub for each asset.
                            if (asset.TryGetValue("digest", out var d) && d is string digest && digest.StartsWith("sha256:"))
                                found.Sha256 = digest.Substring(7);
                        }
                    return found.Url != null ? found : null;
                }
            }
            catch { return null; }
        }

        /// <summary>Downloads <paramref name="found"/>, puts it in this exe's place and starts it.
        /// True when the new one runs (this one is to close then); false with the reason said.</summary>
        public static async Task<bool> Apply(Found found, Action<string> say)
        {
            var exe = Exe;
            var fresh = exe + ".new";
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                byte[] bytes;
                using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("VI-Launcher");
                    bytes = await http.GetByteArrayAsync(found.Url).ConfigureAwait(false);
                }
                if (bytes.Length != found.Size || bytes.Length < 1 << 20 || bytes[0] != 'M' || bytes[1] != 'Z')
                {
                    say("the download is not the release's exe (" + bytes.Length + " bytes)");
                    return false;
                }
                using (var sha = SHA256.Create())
                {
                    var hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
                    if (found.Sha256 != null && !string.Equals(hash, found.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        say("the download's SHA-256 is not the one GitHub gives");
                        return false;
                    }
                }
                File.WriteAllBytes(fresh, bytes);
                var got = FileVersionInfo.GetVersionInfo(fresh);
                if (!Version.TryParse(got.FileVersion, out var v) || Four(v) < found.Version)
                {
                    say("the downloaded exe is version " + got.FileVersion + ", not " + found.Version);
                    File.Delete(fresh);
                    return false;
                }
                // This exe out of the way (renamed: it runs), the new one in its place.
                var old = exe + ".old";
                if (File.Exists(old)) File.Delete(old);
                File.Move(exe, old);
                try { File.Move(fresh, exe); }
                catch
                {
                    File.Move(old, exe);
                    throw;
                }
                // --updated: the new one waits for this one to close (one launcher at a time).
                Process.Start(new ProcessStartInfo(exe, "--updated") { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
                return true;
            }
            catch (Exception e)
            {
                say(e.Message);
                try { if (File.Exists(fresh)) File.Delete(fresh); } catch { }
                return false;
            }
        }
    }
}
