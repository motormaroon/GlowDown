// GlowDown hardware probe: answers the questions the app's design depends on.
//
//   Probe.exe display   HDR state, brightness and whether the full-screen colour
//                       filter (Magnification API) is available. Changes nothing.
//   Probe.exe camera    Lists the camera's exposure and gain controls, measures the
//                       room with the camera's automatic exposure, then with the
//                       exposure locked at several values, and restores the
//                       camera's own settings afterwards.
//   Probe.exe light [n] Room light from the camera's own exposure metadata
//                       (n readings, 2 s apart), for comparing lamp on and off.
//   Probe.exe details   The camera's streams and formats, its extended controls,
//                       and the metadata it attaches to each frame.
//
// Results go to the console only. No image is saved; only average brightness.

using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using GlowDown;

static class Probe
{
    static int Main(string[] args)
    {
        string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "display";
        try
        {
            if (mode == "display") { Display.Report(); return 0; }
            if (mode == "camera") { return CameraProbe.Run(false); }
            if (mode == "light") { return RoomMeter.Run(args.Length > 1 ? int.Parse(args[1]) : 1); }
            if (mode == "light-old") { return CameraProbe.Run(true); }
            if (mode == "details") { return CameraDetails.Run(); }
            Console.WriteLine("Usage: Probe.exe display | camera | light | details");
            return 2;
        }
        catch (Exception e)
        {
            Console.WriteLine("ERROR: " + e.GetType().Name + ": " + e.Message);
            return 1;
        }
    }
}

// ---------------------------------------------------------------- display

static class Display
{
    public static void Report()
    {
        Console.WriteLine("== Display");
        foreach (var t in DisplayConfig.ActiveTargets())
        {
            Console.WriteLine("Target " + t.Id + ":");
            var info2 = DisplayConfig.GetColorInfo2(t);
            if (info2 != null) Console.WriteLine("  " + info2);
            var info1 = DisplayConfig.GetColorInfo1(t);
            if (info1 != null) Console.WriteLine("  " + info1);
        }

        try
        {
            using (var s = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness, Level FROM WmiMonitorBrightness"))
                foreach (ManagementObject o in s.Get())
                    Console.WriteLine("Brightness: " + o["CurrentBrightness"] + "% (" + ((byte[])o["Level"]).Length + " levels)");
        }
        catch (Exception e) { Console.WriteLine("Brightness: not available (" + e.Message + ")"); }

        // Applying the identity matrix shows whether the full-screen colour effect
        // is available, without changing what is on screen.
        bool init = Mag.MagInitialize();
        bool fx = init && Mag.MagSetFullscreenColorEffect(Mag.Identity());
        Console.WriteLine("Full-screen colour filter: " + (fx ? "available" : "NOT available (error " + Marshal.GetLastWin32Error() + ")"));
        if (init) Mag.MagUninitialize();
    }
}

static class Mag
{
    [DllImport("Magnification.dll", SetLastError = true)] public static extern bool MagInitialize();
    [DllImport("Magnification.dll", SetLastError = true)] public static extern bool MagUninitialize();
    [DllImport("Magnification.dll", SetLastError = true)] public static extern bool MagSetFullscreenColorEffect(float[] matrix);
    public static float[] Identity()
    {
        var m = new float[25];
        for (int i = 0; i < 5; i++) m[i * 5 + i] = 1f;
        return m;
    }
}

static class DisplayConfig
{
    public struct Target { public uint AdapterLow; public int AdapterHigh; public uint Id; }

    const uint QDC_ONLY_ACTIVE_PATHS = 2;
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] byte[] paths, ref uint numModes, [Out] byte[] modes, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] packet);

    // DISPLAYCONFIG_PATH_INFO is 72 bytes; DISPLAYCONFIG_MODE_INFO is 64 bytes.
    // targetInfo starts at offset 20: adapterId (LUID, 8 bytes) then id.
    public static List<Target> ActiveTargets()
    {
        uint np, nm;
        Check(GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out np, out nm), "GetDisplayConfigBufferSizes");
        var paths = new byte[np * 72];
        var modes = new byte[nm * 64];
        Check(QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero), "QueryDisplayConfig");
        var list = new List<Target>();
        for (int i = 0; i < np; i++)
        {
            int o = i * 72 + 20;
            list.Add(new Target { AdapterLow = BitConverter.ToUInt32(paths, o), AdapterHigh = BitConverter.ToInt32(paths, o + 4), Id = BitConverter.ToUInt32(paths, o + 8) });
        }
        return list;
    }

    static byte[] Packet(int type, int size, Target t)
    {
        var p = new byte[size];
        BitConverter.GetBytes(type).CopyTo(p, 0);
        BitConverter.GetBytes(size).CopyTo(p, 4);
        BitConverter.GetBytes(t.AdapterLow).CopyTo(p, 8);
        BitConverter.GetBytes(t.AdapterHigh).CopyTo(p, 12);
        BitConverter.GetBytes(t.Id).CopyTo(p, 16);
        return p;
    }

    // DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO (9): the original API.
    public static string GetColorInfo1(Target t)
    {
        var p = Packet(9, 32, t);
        int r = DisplayConfigGetDeviceInfo(p);
        if (r != 0) return "Advanced colour info (v1): error " + r;
        uint v = BitConverter.ToUInt32(p, 20);
        return string.Format("v1: advanced colour supported={0} enabled={1} wideColorEnforced={2} forceDisabled={3}, {4} bits per channel",
            (v & 1) != 0, (v & 2) != 0, (v & 4) != 0, (v & 8) != 0, BitConverter.ToUInt32(p, 28));
    }

    // DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO_2 (15): Windows 11 24H2 and later.
    public static string GetColorInfo2(Target t)
    {
        var p = Packet(15, 36, t);
        int r = DisplayConfigGetDeviceInfo(p);
        if (r != 0) return "v2: not available (error " + r + ")";
        uint v = BitConverter.ToUInt32(p, 20);
        uint mode = BitConverter.ToUInt32(p, 32);
        string[] modes = { "SDR", "WCG (wide colour)", "HDR" };
        return string.Format("v2: HDR supported={0}, HDR on={1}, advanced colour active={2}, limited by policy={3}, wide colour on={4}, active mode={5}, {6} bits per channel",
            (v & 16) != 0, (v & 32) != 0, (v & 2) != 0, (v & 8) != 0, (v & 128) != 0,
            mode < 3 ? modes[mode] : mode.ToString(), BitConverter.ToUInt32(p, 28));
    }

    static void Check(int r, string what) { if (r != 0) throw new Exception(what + " failed: " + r); }
}

// ---------------------------------------------------------------- camera

static class CameraProbe
{
    const int Exposure = 4;      // CameraControl_Exposure: log2 of seconds (-6 = 1/64 s)
    const int Brightness = 0, Contrast = 1, Gain = 9, BacklightComp = 8;
    const int FlagAuto = 1, FlagManual = 2;

    public static int Run(bool lightOnly)
    {
        MF.Check(MF.MFStartup(0x20070, 0), "MFStartup");
        try
        {
            var cam = Camera.OpenFirst();
            if (cam == null) { Console.WriteLine("No camera found (or it is switched off with the camera kill switch)."); return 3; }
            using (cam)
            {
                if (!lightOnly) Console.WriteLine("== Camera: " + cam.Name);
                var cc = cam.Source as IAMCameraControl;
                var amp = cam.Source as IAMVideoProcAmp;
                if (!lightOnly)
                {
                    Console.WriteLine("IAMCameraControl: " + (cc != null ? "yes" : "no") + ", IAMVideoProcAmp: " + (amp != null ? "yes" : "no"));
                    Console.WriteLine("Frame: " + cam.Width + "x" + cam.Height);
                }

                int expMin = 0, expMax = 0, expStep = 0, expDef = 0, expCaps = 0, expVal = 0, expFlags = 0;
                bool hasExp = cc != null && cc.GetRange(Exposure, out expMin, out expMax, out expStep, out expDef, out expCaps) == 0
                                         && cc.Get(Exposure, out expVal, out expFlags) == 0;
                int gMin = 0, gMax = 0, gStep = 0, gDef = 0, gCaps = 0, gVal = 0, gFlags = 0;
                bool hasGain = amp != null && amp.GetRange(Gain, out gMin, out gMax, out gStep, out gDef, out gCaps) == 0
                                           && amp.Get(Gain, out gVal, out gFlags) == 0;

                if (!lightOnly)
                {
                    Console.WriteLine(hasExp
                        ? string.Format("Exposure: range {0}..{1} step {2}, default {3}, can be {4}; now {5} ({6})", expMin, expMax, expStep, expDef, Caps(expCaps), expVal, Caps(expFlags))
                        : "Exposure: not controllable");
                    Console.WriteLine(hasGain
                        ? string.Format("Gain: range {0}..{1} step {2}, default {3}, can be {4}; now {5} ({6})", gMin, gMax, gStep, gDef, Caps(gCaps), gVal, Caps(gFlags))
                        : "Gain: not controllable");
                    if (amp != null)
                        foreach (var p in new[] { new KeyValuePair<string, int>("Brightness", Brightness), new KeyValuePair<string, int>("Contrast", Contrast), new KeyValuePair<string, int>("Backlight compensation", BacklightComp) })
                        {
                            int mn, mx, st, df, cp, v, fl;
                            if (amp.GetRange(p.Value, out mn, out mx, out st, out df, out cp) == 0 && amp.Get(p.Value, out v, out fl) == 0)
                                Console.WriteLine(string.Format("{0}: range {1}..{2}, default {3}, now {4} ({5})", p.Key, mn, mx, df, v, Caps(fl)));
                        }

                    Console.WriteLine();
                    Console.WriteLine("-- Automatic exposure (what the camera does by itself)");
                    cam.Discard(15);
                    Console.WriteLine("  " + cam.Measure(8));
                }

                if (lightOnly)
                {
                    // Locked exposure gives black frames on the target camera, so
                    // room readings use the camera's own automatic exposure.
                    cam.Discard(20);
                    Console.WriteLine("Room reading (automatic exposure): " + cam.Measure(10));
                    return 0;
                }

                if (!hasExp || (expCaps & FlagManual) == 0)
                {
                    Console.WriteLine("Exposure cannot be set by hand on this camera; a locked reading is not possible.");
                    return 0;
                }

                try
                {
                    if (hasGain && (gCaps & FlagManual) != 0) amp.Set(Gain, gDef, FlagManual);
                    Console.WriteLine("-- Locked exposure (gain fixed at " + (hasGain ? gDef.ToString() : "camera default") + ")");
                    for (int e = expMin; e <= expMax; e += Math.Max(1, expStep))
                    {
                        int hr = cc.Set(Exposure, e, FlagManual);
                        cam.Discard(8);
                        int got, gotFlags;
                        cc.Get(Exposure, out got, out gotFlags);
                        Console.WriteLine(string.Format("  exposure {0,3} (set hr=0x{1:X8}, reads back {2} {3}): {4}", e, hr, got, Caps(gotFlags), cam.Measure(5)));
                    }
                }
                finally
                {
                    // Give the camera its own settings back.
                    cc.Set(Exposure, expVal, expFlags);
                    if (hasGain) amp.Set(Gain, gVal, gFlags);
                }
                int rv, rf;
                cc.Get(Exposure, out rv, out rf);
                Console.WriteLine("Restored exposure: " + rv + " (" + Caps(rf) + ")");
            }
            return 0;
        }
        finally { MF.MFShutdown(); }
    }

    static string Caps(int f)
    {
        var s = new List<string>();
        if ((f & FlagAuto) != 0) s.Add("auto");
        if ((f & FlagManual) != 0) s.Add("manual");
        return s.Count == 0 ? "none" : string.Join("+", s.ToArray());
    }
}

sealed class Camera : IDisposable
{
    public string Name;
    public object Source;
    public int Width, Height;
    public IMFSourceReader reader;

    // convert: turn frames into to RGB32 for brightness measurements. Without it the
    // reader hands over the camera's own frames, with their metadata intact.
    public static Camera OpenFirst(bool convert = true)
    {
        IMFAttributes attrs;
        MF.Check(MF.MFCreateAttributes(out attrs, 1), "MFCreateAttributes");
        Guid key = MF.DEVSOURCE_SOURCE_TYPE, val = MF.DEVSOURCE_VIDCAP;
        attrs.SetGUID(ref key, ref val);
        IntPtr arr; uint count;
        MF.Check(MF.MFEnumDeviceSources(attrs, out arr, out count), "MFEnumDeviceSources");
        if (count == 0) return null;
        var acts = new IMFActivate[count];
        for (int i = 0; i < count; i++)
        {
            IntPtr p = Marshal.ReadIntPtr(arr, i * IntPtr.Size);
            acts[i] = (IMFActivate)Marshal.GetObjectForIUnknown(p);
            Marshal.Release(p);
        }
        Marshal.FreeCoTaskMem(arr);

        var cam = new Camera();
        IntPtr str; int len;
        Guid nameKey = MF.DEVSOURCE_FRIENDLY_NAME;
        if (acts[0].GetAllocatedString(ref nameKey, out str, out len) == 0) { cam.Name = Marshal.PtrToStringUni(str, len); Marshal.FreeCoTaskMem(str); }
        Guid iid = MF.IID_IMFMediaSource;
        object src;
        MF.Check(acts[0].ActivateObject(ref iid, out src), "ActivateObject");
        cam.Source = src;

        IMFAttributes ra;
        MF.Check(MF.MFCreateAttributes(out ra, 1), "MFCreateAttributes");
        Guid adv = MF.SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING;
        if (convert) ra.SetUINT32(ref adv, 1);
        MF.Check(MF.MFCreateSourceReaderFromMediaSource(src, ra, out cam.reader), "MFCreateSourceReaderFromMediaSource");
        if (!convert) return cam;

        IMFMediaType mt;
        MF.Check(MF.MFCreateMediaType(out mt), "MFCreateMediaType");
        Guid major = MF.MT_MAJOR_TYPE, video = MF.MediaType_Video, sub = MF.MT_SUBTYPE, rgb = MF.VideoFormat_RGB32;
        mt.SetGUID(ref major, ref video);
        mt.SetGUID(ref sub, ref rgb);
        MF.Check(cam.reader.SetCurrentMediaType(MF.FIRST_VIDEO_STREAM, IntPtr.Zero, mt), "SetCurrentMediaType(RGB32)");
        IMFMediaType cur;
        MF.Check(cam.reader.GetCurrentMediaType(MF.FIRST_VIDEO_STREAM, out cur), "GetCurrentMediaType");
        Guid fs = MF.MT_FRAME_SIZE;
        long size;
        cur.GetUINT64(ref fs, out size);
        cam.Width = (int)(size >> 32); cam.Height = (int)(size & 0xFFFFFFFF);
        return cam;
    }

    public void Discard(int frames) { for (int i = 0; i < frames; i++) ReadLuma(); }

    // Average luma of several frames, plus the darkest and brightest 5% of pixels in the last one.
    public string Measure(int frames)
    {
        double sum = 0; int n = 0; double p5 = 0, p95 = 0;
        for (int i = 0; i < frames; i++)
        {
            double mean;
            int[] hist;
            if (!ReadLuma(out mean, out hist)) continue;
            sum += mean; n++;
            p5 = Percentile(hist, 0.05); p95 = Percentile(hist, 0.95);
        }
        if (n == 0) return "no frames";
        return string.Format("mean luma {0,6:F1} / 255   (p5 {1,3:F0}, p95 {2,3:F0}, {3} frames)", sum / n, p5, p95, n);
    }

    bool ReadLuma() { double m; int[] h; return ReadLuma(out m, out h); }

    bool ReadLuma(out double mean, out int[] hist)
    {
        mean = 0; hist = null;
        uint stream, flags; long ts; IMFSample sample;
        MF.Check(reader.ReadSample(MF.FIRST_VIDEO_STREAM, 0, out stream, out flags, out ts, out sample), "ReadSample");
        if (sample == null) return false;
        IMFMediaBuffer buf;
        MF.Check(sample.ConvertToContiguousBuffer(out buf), "ConvertToContiguousBuffer");
        IntPtr data; int max, len;
        MF.Check(buf.Lock(out data, out max, out len), "Lock");
        try
        {
            hist = new int[256];
            long total = 0; int px = len / 4;
            var row = new byte[len];
            Marshal.Copy(data, row, 0, len);
            for (int i = 0; i < px; i++)
            {
                int b = row[i * 4], g = row[i * 4 + 1], r = row[i * 4 + 2];
                int y = (54 * r + 183 * g + 19 * b) >> 8; // Rec. 709 weights
                hist[y]++; total += y;
            }
            mean = px > 0 ? (double)total / px : 0;
        }
        finally
        {
            buf.Unlock();
            Marshal.ReleaseComObject(buf);
            Marshal.ReleaseComObject(sample);
        }
        return true;
    }

    static double Percentile(int[] hist, double q)
    {
        long total = 0; foreach (int c in hist) total += c;
        long target = (long)(total * q), acc = 0;
        for (int i = 0; i < 256; i++) { acc += hist[i]; if (acc > target) return i; }
        return 255;
    }

    public void Dispose()
    {
        if (reader != null) Marshal.ReleaseComObject(reader);
        var ms = Source as IMFMediaSource;
        if (ms != null) ms.Shutdown();
        if (Source != null) Marshal.ReleaseComObject(Source);
    }
}

// Media Foundation declarations are shared with the app: src\MediaFoundation.cs.
