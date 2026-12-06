// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace VILauncher.Core
{
    /// <summary>The launcher's own settings, in %APPDATA%\VI-Launcher\config.json. The game's are in
    /// %LOCALAPPDATA%\victory\victory-settings.txt (<see cref="GameSettings"/>).</summary>
    [DataContract]
    public sealed class Config : Observable
    {
        public static readonly string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VI-Launcher");
        public static readonly string FilePath = Path.Combine(Dir, "config.json");
        public static readonly string DefaultBackgrounds = Path.Combine(Dir, "backgrounds");

        string victoryExe, gameExe, lang, backgroundDir, victorySource, engine;
        bool sounds, animations, slideshow, hideWhilePlaying, gameDefaults;

        public Config() => Defaults();

        [OnDeserializing]
        void OnDeserializing(StreamingContext _) => Defaults();

        void Defaults()
        {
            victoryExe = ""; gameExe = ""; backgroundDir = ""; victorySource = ""; engine = "cnf";
            var two = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            lang = two == "ru" || two == "uk" || two == "be" ? "ru" : "en";
            sounds = false; animations = true; slideshow = true; hideWhilePlaying = true;
        }

        /// <summary>VIctory-NVIDIA's victory.exe.</summary>
        [DataMember(Order = 1)] public string VictoryExe { get => victoryExe; set => Set(ref victoryExe, value ?? ""); }
        /// <summary>The game's game_scarlett_master.exe.</summary>
        [DataMember(Order = 2)] public string GameExe { get => gameExe; set => Set(ref gameExe, value ?? ""); }
        [DataMember(Order = 3)] public string Lang { get => lang; set => Set(ref lang, value == "en" ? "en" : "ru"); }
        [DataMember(Order = 4)] public bool HideWhilePlaying { get => hideWhilePlaying; set => Set(ref hideWhilePlaying, value); }
        [DataMember(Order = 5)] public bool Sounds { get => sounds; set => Set(ref sounds, value); }
        [DataMember(Order = 6)] public bool Animations { get => animations; set => Set(ref animations, value); }
        [DataMember(Order = 7)] public bool Slideshow { get => slideshow; set => Set(ref slideshow, value); }
        [DataMember(Order = 8)] public string BackgroundDir { get => backgroundDir; set => Set(ref backgroundDir, value ?? ""); }
        /// <summary>The first start turned the game's mouse and keyboard on (once).</summary>
        [DataMember(Order = 9)] public bool GameDefaultsApplied { get => gameDefaults; set => Set(ref gameDefaults, value); }
        /// <summary>A clone of VIctory-NVIDIA's source to build the releases from (empty: found, or made).</summary>
        [DataMember(Order = 11)] public string VictorySource { get => victorySource; set => Set(ref victorySource, value ?? ""); }
        /// <summary>How long the last build took on this PC, for the time left shown during the
        /// next: seconds a part compiled took, and the last step (the program optimised as one).
        /// 0: not measured yet.</summary>
        [DataMember(Order = 12)] public double BuildSecondsPerPart { get => buildPerPart; set => Set(ref buildPerPart, value); }
        [DataMember(Order = 13)] public double BuildLinkSeconds { get => buildLink; set => Set(ref buildLink, value); }
        /// <summary>The parts the last build had (Cargo counts some twice, as a build tool and for
        /// the program): what the next one is shown out of.</summary>
        [DataMember(Order = 14)] public int BuildParts { get => buildParts; set => Set(ref buildParts, value); }
        /// <summary>What runs the game: "cnf" (CNF, larp: <see cref="Cnf"/>) or "darner".</summary>
        [DataMember(Order = 15)] public string Engine { get => engine; set => Set(ref engine, value == "darner" ? "darner" : "cnf"); }
        /// <summary>The first start on CNF filled in a preset for this PC (once).</summary>
        [DataMember(Order = 16)] public bool CnfDefaultsApplied { get => cnfDefaults; set => Set(ref cnfDefaults, value); }
        bool cnfDefaults;
        /// <summary>The same as <see cref="BuildSecondsPerPart"/>, <see cref="BuildLinkSeconds"/> and
        /// <see cref="BuildParts"/>, for the build of CNF's larp with our F1 menu.</summary>
        [DataMember(Order = 17)] public double CnfBuildSecondsPerPart { get => cnfBuildPerPart; set => Set(ref cnfBuildPerPart, value); }
        [DataMember(Order = 18)] public double CnfBuildLinkSeconds { get => cnfBuildLink; set => Set(ref cnfBuildLink, value); }
        [DataMember(Order = 19)] public int CnfBuildParts { get => cnfBuildParts; set => Set(ref cnfBuildParts, value); }
        double cnfBuildPerPart, cnfBuildLink;
        int cnfBuildParts;
        public bool IsCnf => engine != "darner";
        double buildPerPart, buildLink;
        int buildParts;

        public string BackgroundFolder => string.IsNullOrWhiteSpace(BackgroundDir) ? DefaultBackgrounds : BackgroundDir;

        public static Config Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    using (var ms = new MemoryStream(new UTF8Encoding(false).GetBytes(File.ReadAllText(FilePath))))
                        if (new DataContractJsonSerializer(typeof(Config)).ReadObject(ms) is Config cfg) return cfg;
            }
            catch { }
            return new Config();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var tmp = FilePath + ".tmp";
                using (var fs = File.Create(tmp))
                using (var w = JsonReaderWriterFactory.CreateJsonWriter(fs, new UTF8Encoding(false), false, true, "  "))
                {
                    new DataContractJsonSerializer(typeof(Config)).WriteObject(w, this);
                    w.Flush();
                }
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            catch { }
        }
    }
}
