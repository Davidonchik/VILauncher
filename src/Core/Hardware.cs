// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace VILauncher.Core
{
    /// <summary>The graphics card, its memory and the screen, for a starting preset that fits
    /// the PC rather than one copy of the game's settings for everyone.</summary>
    public sealed class HardwareProfile
    {
        public string Gpu = "";
        public int VramGb;
        public int ScreenW = 1920, ScreenH = 1080;
        public int RamGb;
        public int Cores;
        public bool Nvidia, Amd, Intel;
        public int RtxGen;

        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);

        public static HardwareProfile Detect()
        {
            var h = new HardwareProfile();
            try
            {
                var bestScore = -1;
                using (var searcher = new ManagementObjectSearcher("SELECT Name, AdapterRAM FROM Win32_VideoController"))
                using (var found = searcher.Get())
                    foreach (ManagementObject mo in found)
                    {
                        var name = Convert.ToString(mo["Name"]) ?? "";
                        if (name.Length == 0 || name.Contains("Microsoft Basic") || name.Contains("Remote")) continue;
                        var score = name.Contains("NVIDIA") || name.Contains("GeForce") || name.Contains("RTX") || name.Contains("GTX") ? 3
                            : name.Contains("AMD") || name.Contains("Radeon") ? 2
                            : name.Contains("Intel") || name.Contains("Arc") ? 1 : 0;
                        if (score <= bestScore) continue;
                        bestScore = score;
                        h.Gpu = name.Trim();
                        try { h.VramGb = (int)Math.Round(Convert.ToUInt64(mo["AdapterRAM"]) / 1073741824.0); } catch { }
                    }
            }
            catch { }

            h.Nvidia = h.Gpu.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0
                || h.Gpu.IndexOf("GeForce", StringComparison.OrdinalIgnoreCase) >= 0
                || h.Gpu.IndexOf("RTX", StringComparison.OrdinalIgnoreCase) >= 0
                || h.Gpu.IndexOf("GTX", StringComparison.OrdinalIgnoreCase) >= 0;
            h.Amd = h.Gpu.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || h.Gpu.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0;
            h.Intel = h.Gpu.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0 || h.Gpu.IndexOf("Arc", StringComparison.OrdinalIgnoreCase) >= 0;
            var gen = Regex.Match(h.Gpu, @"RTX\s*(50|40|30|20)", RegexOptions.IgnoreCase);
            if (gen.Success) h.RtxGen = int.Parse(gen.Groups[1].Value);

            var byName = FromName(h.Gpu);
            if (byName > h.VramGb) h.VramGb = byName;
            var byRegistry = FromRegistry(h.Gpu);
            if (byRegistry > h.VramGb) h.VramGb = byRegistry;

            try { h.ScreenW = GetSystemMetrics(0); h.ScreenH = GetSystemMetrics(1); } catch { }
            if (h.ScreenW < 640 || h.ScreenH < 480) { h.ScreenW = 1920; h.ScreenH = 1080; }
            h.Cores = Environment.ProcessorCount;
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem"))
                using (var found = searcher.Get())
                    foreach (ManagementObject mo in found)
                    {
                        h.RamGb = (int)Math.Round(Convert.ToUInt64(mo["TotalPhysicalMemory"]) / 1073741824.0);
                        break;
                    }
            }
            catch { }
            return h;
        }

        /// <summary>A card's memory as its name says: WMI caps AdapterRAM at 4 GB on many cards.</summary>
        static int FromName(string name)
        {
            var m = Regex.Match(name, @"(?:RTX|GTX|RX|Arc)\s*([A-Z]?)(\d{3,4})", RegexOptions.IgnoreCase);
            if (!m.Success) return 0;
            var model = m.Groups[1].Value + m.Groups[2].Value;
            if (model.StartsWith("5090")) return 32;
            if (model.StartsWith("5080")) return 16;
            if (model.StartsWith("5070")) return 12;
            if (model.StartsWith("5060")) return 8;
            if (model.StartsWith("4090")) return 24;
            if (model.StartsWith("4080")) return 16;
            if (model.StartsWith("4070")) return 12;
            if (model.StartsWith("4060")) return 8;
            if (model.StartsWith("3090")) return 24;
            if (model.StartsWith("3080")) return 10;
            if (model.StartsWith("3070")) return 8;
            if (model.StartsWith("3060")) return 12;
            if (model.StartsWith("2080")) return 8;
            if (model.StartsWith("2070")) return 8;
            if (model.StartsWith("2060")) return 6;
            if (model.StartsWith("1660")) return 6;
            if (model.StartsWith("1650")) return 4;
            if (model.StartsWith("1080")) return 8;
            if (model.StartsWith("1070")) return 8;
            if (model.StartsWith("1060")) return 6;
            if (model.StartsWith("7900")) return 24;
            if (model.StartsWith("7800")) return 16;
            if (model.StartsWith("7700")) return 12;
            if (model.StartsWith("7600")) return 8;
            if (model.StartsWith("6900")) return 16;
            if (model.StartsWith("6800")) return 16;
            if (model.StartsWith("6700")) return 12;
            if (model.StartsWith("6600")) return 8;
            if (model.StartsWith("A770")) return 16;
            if (model.StartsWith("A750")) return 8;
            if (model.StartsWith("A580")) return 8;
            return 0;
        }

        /// <summary>The 64-bit size Windows records for the card, when the driver keeps it.</summary>
        static int FromRegistry(string gpu)
        {
            try
            {
                using (var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls == null) return 0;
                    foreach (var sub in cls.GetSubKeyNames())
                    {
                        using (var key = cls.OpenSubKey(sub))
                        {
                            if (key == null) continue;
                            var desc = key.GetValue("DriverDesc") as string;
                            if (desc == null || !desc.Equals(gpu, StringComparison.OrdinalIgnoreCase)) continue;
                            using (var info = key.OpenSubKey("HardwareInformation"))
                            {
                                var qw = info?.GetValue("qwMemorySize");
                                if (qw is long bytes && bytes > 0) return (int)Math.Round(bytes / 1073741824.0);
                            }
                        }
                    }
                }
            }
            catch { }
            return 0;
        }
    }

    /// <summary>A starting set of the game's F1 switches chosen for one PC: DLSS where it can
    /// run, frame generation on RTX 40/50, Series S at 720p when the card or screen is small,
    /// Series X at 1440p/4K when both are big.</summary>
    public sealed class RecommendedPreset
    {
        public readonly Dictionary<string, string> Values = new Dictionary<string, string>();
        public string Summary = "";

        public static RecommendedPreset Build(HardwareProfile hw)
        {
            var p = new RecommendedPreset();
            void Set(string key, string value) => p.Values[key] = value;

            Set("VICTORY_MNK", "1");
            Set("VICTORY_MOUSE_CAPTURE", "1");
            Set("VICTORY_FULLSCREEN", "1");
            Set("VICTORY_MENU_FG_TYPE", "auto");
            Set("VICTORY_DLSS_PRESET", "");
            Set("VICTORY_MFG_UNLOCKER", "");
            Set("VICTORY_FORCE_MFG_RTX40", "");
            Set("VICTORY_AMBIENT", "1");
            Set("VICTORY_SHADOW_LIFT", "0");
            Set("VICTORY_PROBE_NEUTRAL", "0.3");
            Set("VICTORY_AMBIENT_SPECULAR", "1");
            Set("VICTORY_AMBIENT_AIR", "1.5");
            Set("VICTORY_BVH_BUILDER", "");
            Set("VICTORY_WATER_LIGHT", "0");

            var rtx = hw.Nvidia && hw.RtxGen >= 20;
            var seriesX = rtx && hw.RtxGen >= 30 && hw.VramGb >= 12 && hw.ScreenH >= 1440;
            if (seriesX)
            {
                Set("VICTORY_MENU_CONSOLE", "series-x");
                Set("VICTORY_MENU_RES", hw.ScreenH >= 2160 ? "4k" : "1440");
            }
            else
            {
                Set("VICTORY_MENU_CONSOLE", "series-s");
                Set("VICTORY_MENU_S_RES", "720");
            }

            Set("VICTORY_MENU_DLSS", rtx ? (hw.RtxGen >= 30 ? "quality" : "balanced") : "off");
            Set("VICTORY_MENU_FRAMEGEN", hw.Nvidia && hw.RtxGen >= 40 ? "2" : "0");

            p.Summary = (hw.Gpu.Length > 0 ? hw.Gpu : (hw.Amd ? "AMD GPU" : hw.Intel ? "Intel GPU" : "GPU"))
                + " · " + hw.ScreenW + "×" + hw.ScreenH
                + (hw.VramGb > 0 ? " · " + hw.VramGb + " GB" : "");
            return p;
        }
    }
}
