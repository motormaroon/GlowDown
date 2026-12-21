// Probe.exe details: what the camera can do beyond plain video.
// Prints formats, controls and per-frame metadata keys and values. Never saves
// or prints image data, device paths or serial numbers.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using GlowDown;

static class CameraDetails
{
    static readonly string[] CameraControlNames = {
        "Pan", "Tilt", "Roll", "Zoom", "Exposure", "Iris", "Focus", "Scan mode", "Privacy (shutter)",
        "Pan+tilt", "Pan relative", "Tilt relative", "Roll relative", "Zoom relative", "Exposure relative",
        "Iris relative", "Focus relative", "Pan+tilt relative", "Focal length", "Auto-exposure priority" };
    static readonly string[] ProcAmpNames = {
        "Brightness", "Contrast", "Hue", "Saturation", "Sharpness", "Gamma", "Colour enable", "White balance",
        "Backlight compensation", "Gain", "Digital multiplier", "Digital multiplier limit",
        "White balance component", "Powerline frequency" };
    // KSPROPERTY_CAMERACONTROL_EXTENDED_PROPERTY ids, from ksmedia.h.
    static readonly string[] ExtendedNames = {
        "Photo mode", "Photo frame rate", "Photo max frame rate", "Photo trigger time", "Warm start",
        "Max video fps for photo res", "Photo thumbnail", "Scene mode", "Torch", "Flash", "Optimization hint",
        "White balance mode", "Exposure mode", "Focus mode", "ISO", "Field of view", "EV compensation",
        "Camera angle offset", "Metadata", "Focus priority", "Focus state", "ROI config caps", "ROI ISP control",
        "Photo confirmation", "Zoom", "MCC", "ISO advanced", "Video stabilization", "Variable frame rate",
        "Face detection", "Video HDR", "Histogram", "Optical image stabilization", "Advanced photo", "Profile",
        "Face authentication mode", "Secure mode", "Temporal denoising", "IR torch", "Relative panel optimization",
        "Eye gaze correction", "Background segmentation", "Digital window", "Digital window config caps",
        "Frame rate throttle", "Field of view 2 config caps", "Field of view 2" };

    static readonly Dictionary<Guid, string> Known = new Dictionary<Guid, string> {
        { new Guid("2EBE23A8-FAF5-444A-A6A2-EB810880AB5D"), "MFSampleExtension_CaptureMetadata" },
        { new Guid("16B9AE99-CD84-4063-879D-A28C7633729E"), "Exposure time (100 ns units)" },
        { new Guid("E528A68F-B2E3-44FE-8B65-07BF4B5A13FF"), "ISO speed" },
        { new Guid("D198AA75-4B62-4345-ABF3-3C31FA12C299"), "Exposure compensation" },
        { new Guid("9CC3B54D-5ED3-4BAE-B388-7670AEF59E13"), "Frame illumination" },
        { new Guid("C736FD77-0FB9-4E2E-97A2-FCD490739EE9"), "White balance (looks like kelvin)" },
    };

    public static int Run()
    {
        MF.Check(MF.MFStartup(0x20070, 0), "MFStartup");
        try
        {
            var cam = Camera.OpenFirst(false);
            if (cam == null) { Console.WriteLine("No camera found."); return 3; }
            using (cam)
            {
                Console.WriteLine("== " + cam.Name);
                Formats(cam);
                Controls(cam);
                Extended(cam);
                Metadata(cam);
            }
            return 0;
        }
        finally { MF.MFShutdown(); }
    }

    static void Formats(Camera cam)
    {
        Console.WriteLine("-- Streams and formats");
        Guid sub = MF.MT_SUBTYPE, fs = MF.MT_FRAME_SIZE, fr = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        for (uint s = 0; s < 8; s++)
        {
            var seen = new SortedSet<string>();
            for (uint i = 0; ; i++)
            {
                IMFMediaType t;
                if (cam.reader.GetNativeMediaType(s, i, out t) < 0) break;
                Guid g; long size = 0, rate = 0;
                t.GetGUID(ref sub, out g);
                t.GetUINT64(ref fs, out size);
                t.GetUINT64(ref fr, out rate);
                long num = rate >> 32, den = rate & 0xFFFFFFFF;
                seen.Add(string.Format("{0,-5} {1,4}x{2,-4} {3,5:F1} fps", FourCC(g), size >> 32, size & 0xFFFFFFFF, den == 0 ? 0 : (double)num / den));
                Marshal.ReleaseComObject(t);
            }
            if (seen.Count == 0) { if (s > 0) break; continue; }
            Console.WriteLine("Stream " + s + ": " + seen.Count + " formats");
            foreach (var f in seen) Console.WriteLine("  " + f);
        }
    }

    static string FourCC(Guid g)
    {
        var b = BitConverter.GetBytes(BitConverter.ToUInt32(g.ToByteArray(), 0));
        if (b[0] >= 0x20 && b[0] < 0x7F) return System.Text.Encoding.ASCII.GetString(b).Trim();
        if (g == MF.VideoFormat_RGB32) return "RGB32";
        return g.ToString();
    }

    static void Controls(Camera cam)
    {
        Console.WriteLine("-- Camera controls (min..max, default, current, modes)");
        var cc = cam.Source as IAMCameraControl;
        var amp = cam.Source as IAMVideoProcAmp;
        for (int i = 0; i < CameraControlNames.Length && cc != null; i++)
        {
            int mn, mx, st, df, caps, v, fl;
            if (cc.GetRange(i, out mn, out mx, out st, out df, out caps) != 0) continue;
            string cur = cc.Get(i, out v, out fl) == 0 ? v + " " + Modes(fl) : "?";
            Console.WriteLine(string.Format("  {0,-24} {1}..{2} step {3}, default {4}, now {5}, can be {6}", CameraControlNames[i], mn, mx, st, df, cur, Modes(caps)));
        }
        Console.WriteLine("-- Image controls");
        for (int i = 0; i < ProcAmpNames.Length && amp != null; i++)
        {
            int mn, mx, st, df, caps, v, fl;
            if (amp.GetRange(i, out mn, out mx, out st, out df, out caps) != 0) continue;
            string cur = amp.Get(i, out v, out fl) == 0 ? v + " " + Modes(fl) : "?";
            Console.WriteLine(string.Format("  {0,-24} {1}..{2} step {3}, default {4}, now {5}, can be {6}", ProcAmpNames[i], mn, mx, st, df, cur, Modes(caps)));
        }
    }

    static string Modes(int f) { return (f & 3) == 3 ? "auto+manual" : (f & 1) != 0 ? "auto" : (f & 2) != 0 ? "manual" : "-"; }

    static void Extended(Camera cam)
    {
        Console.WriteLine("-- Extended controls (Windows camera features)");
        IMFExtendedCameraController ctl = cam.Source as IMFExtendedCameraController;
        if (ctl == null)
        {
            object o;
            Guid none = Guid.Empty, iid = typeof(IMFExtendedCameraController).GUID;
            if (MFGetService(cam.Source, ref none, ref iid, out o) == 0) ctl = o as IMFExtendedCameraController;
        }
        if (ctl == null) { Console.WriteLine("  Not available (no IMFExtendedCameraController)"); return; }
        int found = 0;
        foreach (uint stream in new uint[] { 0xFFFFFFFF, 0 })
            for (ulong id = 0; id < 64; id++)
            {
                IMFExtendedCameraControl c;
                if (ctl.GetExtendedCameraControl(stream, id, out c) < 0 || c == null) continue;
                found++;
                string name = id < (ulong)ExtendedNames.Length ? ExtendedNames[id] : "Property " + id;
                Console.WriteLine(string.Format("  [{0}] {1,-32} caps 0x{2:X}, flags 0x{3:X}", stream == 0 ? "video stream" : "device", name, c.GetCapabilities(), c.GetFlags()));
                Marshal.ReleaseComObject(c);
            }
        if (found == 0) Console.WriteLine("  None reported");
    }

    static void Metadata(Camera cam)
    {
        Console.WriteLine("-- Per-frame metadata (after 15 frames)");
        IMFSample last = null;
        for (int i = 0; i < 20; i++)
        {
            uint st, fl; long ts; IMFSample s;
            if (cam.reader.ReadSample(MF.FIRST_VIDEO_STREAM, 0, out st, out fl, out ts, out s) < 0) break;
            if (s == null) continue;
            if (last != null) Marshal.ReleaseComObject(last);
            last = s;
        }
        if (last == null) { Console.WriteLine("  No frames"); return; }
        DumpAttributes(last.GetCount, last.GetItemByIndex, "  ");
        Marshal.ReleaseComObject(last);
    }

    delegate int CountFn(out uint n);
    delegate int ItemFn(uint i, out Guid key, IntPtr pv);

    static void DumpAttributes(CountFn count, ItemFn item, string indent)
    {
        uint n;
        if (count(out n) < 0) return;
        if (n == 0) Console.WriteLine(indent + "(none)");
        IntPtr pv = Marshal.AllocCoTaskMem(32);
        try
        {
            for (uint i = 0; i < n; i++)
            {
                for (int b = 0; b < 32; b++) Marshal.WriteByte(pv, b, 0);
                Guid key;
                if (item(i, out key, pv) < 0) continue;
                string name;
                if (!Known.TryGetValue(key, out name)) name = key.ToString();
                ushort vt = (ushort)Marshal.ReadInt16(pv);
                IntPtr data = pv + 8;
                string val;
                switch (vt)
                {
                    case 19: val = ((uint)Marshal.ReadInt32(data)).ToString(); break;             // VT_UI4
                    case 21: val = Marshal.ReadInt64(data).ToString(); break;                       // VT_UI8
                    case 5: val = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(data)).ToString("G6"); break; // VT_R8
                    case 72: val = ((Guid)Marshal.PtrToStructure(Marshal.ReadIntPtr(data), typeof(Guid))).ToString(); break; // VT_CLSID
                    case 31: val = "\"" + Marshal.PtrToStringUni(Marshal.ReadIntPtr(data)) + "\""; break; // VT_LPWSTR
                    case 0x1011: val = "blob, " + Marshal.ReadInt32(data) + " bytes"; break;        // VT_VECTOR|VT_UI1
                    case 13: val = "object:"; break;                                                // VT_UNKNOWN
                    default: val = "type " + vt; break;
                }
                Console.WriteLine(indent + name + " = " + val);
                if (vt == 13)
                {
                    var inner = Marshal.GetObjectForIUnknown(Marshal.ReadIntPtr(data)) as IMFAttributes;
                    if (inner != null) { DumpAttributes(inner.GetCount, inner.GetItemByIndex, indent + "    "); Marshal.ReleaseComObject(inner); }
                }
                PropVariantClear(pv);
            }
        }
        finally { Marshal.FreeCoTaskMem(pv); }
    }

    [DllImport("ole32.dll")] static extern int PropVariantClear(IntPtr pv);
    [DllImport("mf.dll")] static extern int MFGetService([MarshalAs(UnmanagedType.IUnknown)] object o, ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object result);
}

[ComImport, Guid("b91ebfee-ca03-4af4-8a82-a31752f4a0fc"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMFExtendedCameraController
{
    [PreserveSig] int GetExtendedCameraControl(uint streamIndex, ulong propertyId, out IMFExtendedCameraControl control);
}

[ComImport, Guid("38e33520-fca1-4845-a27a-68b7c6ab3789"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMFExtendedCameraControl
{
    [PreserveSig] ulong GetCapabilities();
    [PreserveSig] int SetFlags(ulong flags);
    [PreserveSig] ulong GetFlags();
}
