#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace ThrustmasterT16000M
{
    // Windows Game Controllers (joy.cpl) sees the controller even if Unity's HID layout is incomplete.
    internal sealed class T16000MWinMM
    {
        const uint ReturnAll = 0xff;
        const uint HasZ = 1, HasR = 2, HasPov = 16;
        const uint RegistryString = 2;
        static readonly IntPtr CurrentUser = new IntPtr(unchecked((int)0x80000001));
        static readonly uint CapsSize = (uint)Marshal.SizeOf<Caps>();
        static readonly uint StateSize = (uint)Marshal.SizeOf<State>();

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Caps
        {
            public ushort vendor, product;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name;
            public uint xMin, xMax, yMin, yMax, zMin, zMax, buttons, periodMin, periodMax;
            public uint rMin, rMax, uMin, uMax, vMin, vMax, flags, maxAxes, axes, maxButtons;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string registryKey;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string oemDriver;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct State
        {
            public uint size, flags, x, y, z, r, u, v, buttons, buttonNumber, pov, reserved1, reserved2;
        }

        [DllImport("winmm.dll", ExactSpelling = true)]
        static extern uint joyGetNumDevs();

        [DllImport("winmm.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint joyGetDevCapsW(UIntPtr index, out Caps caps, uint size);

        [DllImport("winmm.dll", ExactSpelling = true)]
        static extern uint joyGetPosEx(uint index, ref State state);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int RegGetValueW(IntPtr key, string subkey, string value, uint flags,
            IntPtr type, StringBuilder data, ref uint size);

        uint? index;
        Caps controls;
        float nextScan;

        public string Name { get; private set; }
        public Vector2 Stick { get; private set; }
        public float Twist { get; private set; }
        public float Throttle { get; private set; }
        public Vector2 Hat { get; private set; }
        public uint Buttons { get; private set; }

        public bool Poll()
        {
            State state = new State { size = StateSize, flags = ReturnAll };
            if (!index.HasValue)
            {
                if (Time.unscaledTime < nextScan) return false;
                nextScan = Time.unscaledTime + 1f;
                if (!Find(ref state)) return false;
            }
            else if (joyGetPosEx(index.Value, ref state) != 0)
            {
                index = null;
                return false;
            }

            Stick = new Vector2(Signed(state.x, controls.xMin, controls.xMax), -Signed(state.y, controls.yMin, controls.yMax));
            Twist = (controls.flags & HasR) != 0 ? Signed(state.r, controls.rMin, controls.rMax) : 0f;
            Throttle = (controls.flags & HasZ) != 0 ? 1f - Fraction(state.z, controls.zMin, controls.zMax) : 0f;
            float angle = state.pov * (Mathf.Deg2Rad / 100f);
            Hat = (controls.flags & HasPov) != 0 && state.pov < 36000
                ? new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) : Vector2.zero;
            Buttons = state.buttons;
            return true;
        }

        bool Find(ref State state)
        {
            uint count = joyGetNumDevs();
            for (uint candidate = 0; candidate < count; candidate++)
            {
                if (joyGetPosEx(candidate, ref state) != 0 ||
                    joyGetDevCapsW(new UIntPtr(candidate), out Caps caps, CapsSize) != 0 ||
                    caps.xMax <= caps.xMin || caps.yMax <= caps.yMin || caps.buttons == 0)
                    continue;

                if (caps.vendor != T16000MInput.VendorId || caps.product != T16000MInput.ProductId)
                {
                    if (!T16000MManager.MatchesProduct(caps.name) && !HasThrustmasterOemKey(candidate, caps.registryKey))
                        continue;
                }

                index = candidate;
                controls = caps;
                Name = T16000MManager.MatchesProduct(caps.name) ? caps.name : "Thrustmaster T.16000M";
                return true;
            }
            return false;
        }

        static bool HasThrustmasterOemKey(uint candidate, string registryKey)
        {
            if (string.IsNullOrEmpty(registryKey)) return false;
            const string joystick = @"System\CurrentControlSet\Control\MediaResources\Joystick\";
            string path = joystick + registryKey + @"\CurrentJoystickSettings";
            var oemName = new StringBuilder(128);
            uint size = (uint)(oemName.Capacity * sizeof(char));
            return RegGetValueW(CurrentUser, path, $"Joystick{candidate + 1}OEMName",
                       RegistryString, IntPtr.Zero, oemName, ref size) == 0 &&
                   string.Equals(oemName.ToString(), "VID_044F&PID_B10A", StringComparison.OrdinalIgnoreCase);
        }

        static float Fraction(uint value, uint min, uint max) => Mathf.InverseLerp(min, max, value);
        static float Signed(uint value, uint min, uint max) => 2f * Fraction(value, min, max) - 1f;
    }
}
#endif
