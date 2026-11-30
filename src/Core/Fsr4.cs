using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace VILauncher.Core
{
    /// <summary>FSR 4 (F1, frame generation type "fsr4") needs AMD's upscaler DLL, which victory.exe
    /// neither fetches nor offers to (its get-fsr brings only the FSR 3 loader and frame generation).
    /// Without it the game logs "not validly signed (0x80092003)" and keeps its own upscaler. This
    /// fetches it once from AMD's own GitHub (FidelityFX SDK), checks the SHA-256 of the copy tested,
    /// and puts it where victory.exe looks.</summary>
    public static class Fsr4
    {
        public const string Name = "amd_fidelityfx_upscaler_dx12.dll";
        const string Tag = "v2.4.0";
        const string Url = "https://raw.githubusercontent.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/" + Tag + "/Kits/FidelityFX/signedbin/" + Name;
        const string Sha256 = "AAD4FCCCCB29084A655F9A4F9F613BD22C8C03FB4A0F8840148CC6543B4CCACE";
        const long Size = 57664272;

        public static bool Chosen() =>
            GameSettings.Read().TryGetValue("VICTORY_MENU_FG_TYPE", out var t) && t == "fsr4";

        /// <summary>Where victory.exe looks: %LOCALAPPDATA%\victory\amd-fidelityfx when its FSR 3 files
        /// are there (it prefers that folder then), and always a fidelityfx folder beside victory.exe.</summary>
        static IEnumerable<string> Dirs(string victoryExe)
        {
            var amd = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "victory", "amd-fidelityfx");
            if (File.Exists(Path.Combine(amd, "amd_fidelityfx_loader_dx12.dll")) && File.Exists(Path.Combine(amd, "amd_fidelityfx_framegeneration_dx12.dll")))
                yield return amd;
            var beside = Path.GetDirectoryName(Path.GetFullPath(victoryExe));
            if (!string.IsNullOrEmpty(beside)) yield return Path.Combine(beside, "fidelityfx");
        }

        static bool Good(string file)
        {
            try
            {
                if (!File.Exists(file) || new FileInfo(file).Length != Size) return false;
                using (var s = File.OpenRead(file))
                using (var sha = SHA256.Create())
                    return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "") == Sha256;
            }
            catch { return false; }
        }

        public static List<string> Missing(string victoryExe) =>
            Dirs(victoryExe).Select(d => Path.Combine(d, Name)).Where(f => !Good(f)).ToList();

        /// <summary>Fetches the DLL where it is missing; false if it could not be (the game then
        /// starts with its own upscaler, as before).</summary>
        public static async Task<bool> Ensure(string victoryExe, Action<string> log)
        {
            var missing = Missing(victoryExe);
            if (missing.Count == 0) return true;
            try
            {
                var have = Dirs(victoryExe).Select(d => Path.Combine(d, Name)).FirstOrDefault(Good);
                if (have == null)
                {
                    log?.Invoke("FSR 4: " + Url);
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    byte[] bytes;
                    using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
                    {
                        http.DefaultRequestHeaders.UserAgent.ParseAdd("VI-Launcher");
                        bytes = await http.GetByteArrayAsync(Url).ConfigureAwait(false);
                    }
                    string hash;
                    using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
                    if (bytes.Length != Size || hash != Sha256)
                    {
                        log?.Invoke("FSR 4: SHA-256 " + hash + " is not the tested file; not kept");
                        return false;
                    }
                    have = missing[0];
                    Directory.CreateDirectory(Path.GetDirectoryName(have));
                    File.WriteAllBytes(have + ".part", bytes);
                    if (File.Exists(have)) File.Delete(have);
                    File.Move(have + ".part", have);
                }
                foreach (var to in missing.Where(f => !string.Equals(f, have, StringComparison.OrdinalIgnoreCase)))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    File.Copy(have, to, true);
                }
                log?.Invoke("FSR 4: " + string.Join(", ", missing));
                return true;
            }
            catch (Exception e)
            {
                log?.Invoke("FSR 4: " + e.Message);
                return false;
            }
        }
    }
}
