// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Media;
using System.Reflection;

namespace VILauncher.Core
{
    public enum Sound { Move, Select, Back, Error, Launch, Boot, Toggle }

    /// <summary>
    /// The PlayStation 5's interface sounds, embedded in the exe: a tick for moving, a chime
    /// for confirming, a softer one for going back.
    /// </summary>
    public static class Sfx
    {
        static readonly SoundPlayer[] players = new SoundPlayer[Enum.GetValues(typeof(Sound)).Length];
        public static bool Enabled = true;

        public static void Init()
        {
            Load(Sound.Move, "sfx_move.wav");
            Load(Sound.Select, "sfx_select.wav");
            Load(Sound.Back, "sfx_back.wav");
            Load(Sound.Error, "sfx_error.wav");
            Load(Sound.Launch, "sfx_launch.wav");
            Load(Sound.Boot, "sfx_boot.wav");
            Load(Sound.Toggle, "sfx_toggle.wav");
        }

        static void Load(Sound sound, string name)
        {
            try
            {
                using var raw = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
                if (raw == null) return;
                var stream = new MemoryStream();
                raw.CopyTo(stream);
                stream.Position = 0;
                var player = new SoundPlayer(stream);
                player.Load();
                players[(int)sound] = player;
            }
            catch { }
        }

        public static void Play(Sound s)
        {
            if (!Enabled) return;
            try { players[(int)s]?.Play(); } catch { }
        }
    }
}
