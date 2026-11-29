// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Runtime.InteropServices;

namespace VILauncher.Core
{
    public enum PadButton { Up, Down, Left, Right, A, B, X, Y, LB, RB, Start, Back }

    /// <summary>
    /// The first connected XInput pad, read by polling. Directions repeat while held, like a
    /// keyboard: a first repeat after 380 ms, then every 110 ms.
    /// </summary>
    public sealed class Gamepad
    {
        [StructLayout(LayoutKind.Sequential)]
        struct XInputGamepad
        {
            public ushort Buttons;
            public byte LeftTrigger, RightTrigger;
            public short LX, LY, RX, RY;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct XInputState
        {
            public uint Packet;
            public XInputGamepad Pad;
        }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        static extern uint GetState14(uint user, out XInputState state);

        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
        static extern uint GetState910(uint user, out XInputState state);

        static bool useOld, none;

        static bool Read(uint user, out XInputState s)
        {
            s = default;
            if (none) return false;
            try { return (useOld ? GetState910(user, out s) : GetState14(user, out s)) == 0; }
            catch (DllNotFoundException)
            {
                if (useOld) { none = true; return false; }
                useOld = true;
                return Read(user, out s);
            }
            catch (EntryPointNotFoundException) { none = true; return false; }
        }

        public event Action<PadButton> Pressed;
        public bool Connected { get; private set; }

        int slot = -1;
        DateTime nextScan = DateTime.MinValue;
        ushort lastButtons;
        PadButton? held;
        DateTime heldSince, lastRepeat;

        const ushort DUp = 0x1, DDown = 0x2, DLeft = 0x4, DRight = 0x8, Start = 0x10, Back = 0x20,
            LB = 0x100, RB = 0x200, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;
        const short Dead = 16000;

        /// <summary>Call about 60 times a second.</summary>
        public void Poll()
        {
            if (slot < 0)
            {
                // Asking an empty slot is slow: look for a pad once a second only.
                if (DateTime.UtcNow < nextScan) return;
                nextScan = DateTime.UtcNow.AddSeconds(1.5);
                for (uint i = 0; i < 4; i++)
                    if (Read(i, out _)) { slot = (int)i; break; }
                if (slot < 0) { Connected = false; return; }
                lastButtons = 0xFFFF; // ignore whatever is already held
            }
            if (!Read((uint)slot, out var st)) { slot = -1; Connected = false; held = null; return; }
            Connected = true;

            var b = st.Pad.Buttons;
            if (lastButtons == 0xFFFF) { lastButtons = b; return; }
            var down = (ushort)(b & ~lastButtons);
            lastButtons = b;

            void Fire(ushort mask, PadButton btn) { if ((down & mask) != 0) Pressed?.Invoke(btn); }
            Fire(A, PadButton.A); Fire(B, PadButton.B); Fire(X, PadButton.X); Fire(Y, PadButton.Y);
            Fire(LB, PadButton.LB); Fire(RB, PadButton.RB); Fire(Start, PadButton.Start); Fire(Back, PadButton.Back);

            // Directions: D-pad or left stick, with repeat.
            PadButton? dir = null;
            if ((b & DUp) != 0 || st.Pad.LY > Dead) dir = PadButton.Up;
            else if ((b & DDown) != 0 || st.Pad.LY < -Dead) dir = PadButton.Down;
            else if ((b & DLeft) != 0 || st.Pad.LX < -Dead) dir = PadButton.Left;
            else if ((b & DRight) != 0 || st.Pad.LX > Dead) dir = PadButton.Right;

            var now = DateTime.UtcNow;
            if (dir != held)
            {
                held = dir;
                heldSince = lastRepeat = now;
                if (dir.HasValue) Pressed?.Invoke(dir.Value);
            }
            else if (dir.HasValue && (now - heldSince).TotalMilliseconds > 380 && (now - lastRepeat).TotalMilliseconds > 110)
            {
                lastRepeat = now;
                Pressed?.Invoke(dir.Value);
            }
        }
    }
}
