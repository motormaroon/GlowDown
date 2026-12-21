using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;

namespace GlowDown
{
    // The laptop panel's own brightness, through WMI (no admin rights needed).
    static class PanelBrightness
    {
        public static int? Get()
        {
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                    foreach (ManagementObject o in s.Get())
                        return Convert.ToInt32(o["CurrentBrightness"]);
            }
            catch (Exception e) { Log.Error("Reading brightness", e); }
            return null;
        }

        public static bool Set(int percent)
        {
            percent = Math.Max(0, Math.Min(100, percent));
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods"))
                    foreach (ManagementObject o in s.Get())
                    {
                        o.InvokeMethod("WmiSetBrightness", new object[] { (uint)0, (byte)percent });
                        return true;
                    }
            }
            catch (Exception e) { Log.Error("Setting brightness", e); }
            return false;
        }
    }

    // Windows HDR on or off, through the display configuration API.
    static class Hdr
    {
        const uint QDC_ONLY_ACTIVE_PATHS = 2;
        const int GET_ADVANCED_COLOR_INFO = 9, SET_ADVANCED_COLOR_STATE = 10;
        const int GET_ADVANCED_COLOR_INFO_2 = 15, SET_HDR_STATE = 16; // Windows 11 24H2 and later

        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] byte[] paths, ref uint numModes, [Out] byte[] modes, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] packet);
        [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(byte[] packet);

        struct Target { public uint Low; public int High; public uint Id; }

        // The internal panel is the first active target that supports HDR.
        static Target? HdrTarget()
        {
            uint np, nm;
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out np, out nm) != 0) return null;
            var paths = new byte[np * 72];
            var modes = new byte[nm * 64];
            if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return null;
            for (int i = 0; i < np; i++)
            {
                int o = i * 72 + 20; // targetInfo: adapter LUID, then id
                var t = new Target { Low = BitConverter.ToUInt32(paths, o), High = BitConverter.ToInt32(paths, o + 4), Id = BitConverter.ToUInt32(paths, o + 8) };
                bool supported, on;
                if (Query(t, out supported, out on) && supported) return t;
            }
            return null;
        }

        static byte[] Packet(int type, int size, Target t)
        {
            var p = new byte[size];
            BitConverter.GetBytes(type).CopyTo(p, 0);
            BitConverter.GetBytes(size).CopyTo(p, 4);
            BitConverter.GetBytes(t.Low).CopyTo(p, 8);
            BitConverter.GetBytes(t.High).CopyTo(p, 12);
            BitConverter.GetBytes(t.Id).CopyTo(p, 16);
            return p;
        }

        static bool Query(Target t, out bool supported, out bool on)
        {
            var p2 = Packet(GET_ADVANCED_COLOR_INFO_2, 36, t);
            if (DisplayConfigGetDeviceInfo(p2) == 0)
            {
                uint v = BitConverter.ToUInt32(p2, 20);
                supported = (v & 16) != 0;  // highDynamicRangeSupported
                on = (v & 32) != 0;         // highDynamicRangeUserEnabled
                return true;
            }
            var p1 = Packet(GET_ADVANCED_COLOR_INFO, 32, t);
            if (DisplayConfigGetDeviceInfo(p1) == 0)
            {
                uint v = BitConverter.ToUInt32(p1, 20);
                supported = (v & 1) != 0;
                on = (v & 2) != 0;
                return true;
            }
            supported = on = false;
            return false;
        }

        // null when no display supports HDR.
        public static bool? IsOn()
        {
            try
            {
                var t = HdrTarget();
                if (t == null) return null;
                bool s, on;
                return Query(t.Value, out s, out on) ? on : (bool?)null;
            }
            catch (Exception e) { Log.Error("Reading HDR state", e); return null; }
        }

        public static bool Set(bool on)
        {
            try
            {
                var t = HdrTarget();
                if (t == null) return false;
                var p = Packet(SET_HDR_STATE, 24, t.Value);
                BitConverter.GetBytes(on ? 1u : 0u).CopyTo(p, 20);
                int r = DisplayConfigSetDeviceInfo(p);
                if (r != 0)
                {
                    p = Packet(SET_ADVANCED_COLOR_STATE, 24, t.Value);
                    BitConverter.GetBytes(on ? 1u : 0u).CopyTo(p, 20);
                    r = DisplayConfigSetDeviceInfo(p);
                }
                Log.Write("HDR " + (on ? "on" : "off") + (r == 0 ? "" : " failed (" + r + ")"));
                return r == 0;
            }
            catch (Exception e) { Log.Error("Setting HDR", e); return false; }
        }
    }

    // The full-screen colour filter (Magnification API). Windows removes it by
    // itself when this process ends, so a crash can never leave it behind.
    static class ColorFilter
    {
        [DllImport("Magnification.dll", SetLastError = true)] static extern bool MagInitialize();
        [DllImport("Magnification.dll", SetLastError = true)] static extern bool MagUninitialize();
        [DllImport("Magnification.dll", SetLastError = true)] static extern bool MagSetFullscreenColorEffect(float[] matrix);

        static bool initialized;
        static bool identity = true;

        public static bool Available { get { return Init(); } }

        static bool Init()
        {
            if (!initialized) initialized = MagInitialize();
            return initialized;
        }

        public static bool Apply(float[] matrix)
        {
            if (!Init()) return false;
            bool isIdentity = ColorMath.IsIdentity(matrix);
            if (isIdentity && identity) return true;
            bool ok = MagSetFullscreenColorEffect(matrix);
            if (!ok) Log.Write("Colour filter refused (error " + Marshal.GetLastWin32Error() + ")");
            identity = isIdentity;
            return ok;
        }

        public static void Shutdown()
        {
            if (!initialized) return;
            MagSetFullscreenColorEffect(ColorMath.Identity());
            MagUninitialize();
            initialized = false;
            identity = true;
        }
    }
}
