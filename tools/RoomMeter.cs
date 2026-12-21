// Probe.exe light [n]: measures room light with the camera, using the exposure
// time and ISO the camera reports with every frame.
//
// Auto-exposure keeps the picture at a similar brightness whatever the room, so
// the picture alone says little. But the camera reports how it got there: a
// long exposure and a high ISO mean a dark room. Scene brightness is roughly
//     mean pixel value / (exposure time in seconds x ISO / 100)
// which stays comparable across rooms whatever auto-exposure chose.

using System;
using System.Runtime.InteropServices;
using GlowDown;
using System.Threading;

static class RoomMeter
{
    static readonly Guid CaptureMetadata = new Guid("2EBE23A8-FAF5-444A-A6A2-EB810880AB5D");
    static readonly Guid ExposureTime = new Guid("16B9AE99-CD84-4063-879D-A28C7633729E"); // UINT64, 100 ns units
    static readonly Guid IsoSpeed = new Guid("E528A68F-B2E3-44FE-8B65-07BF4B5A13FF");     // UINT32
    static readonly Guid WhiteBalance = new Guid("C736FD77-0FB9-4E2E-97A2-FCD490739EE9"); // UINT32, looks like kelvin
    static readonly Guid NV12 = new Guid("3231564E-0000-0010-8000-00AA00389B71");

    public static int Run(int readings)
    {
        MF.Check(MF.MFStartup(0x20070, 0), "MFStartup");
        try
        {
            for (int r = 0; r < readings; r++)
            {
                if (r > 0) Thread.Sleep(2000);
                Console.WriteLine(ReadOnce());
            }
            return 0;
        }
        finally { MF.MFShutdown(); }
    }

    // Opens the camera, lets auto-exposure settle, reads a few frames, closes it.
    static string ReadOnce()
    {
        var cam = Camera.OpenFirst(false);
        if (cam == null) return "No camera found.";
        using (cam)
        {
            int privacy, pf;
            var cc = cam.Source as IAMCameraControl;
            if (cc != null && cc.Get(8, out privacy, out pf) == 0 && privacy != 0) return "Camera privacy shutter is closed.";

            int w, h;
            if (!SelectSmallNv12(cam, out w, out h)) return "No NV12 format found.";

            var start = DateTime.UtcNow;
            double sumLuma = 0, sumScene = 0; long expo = 0; int iso = 0, wb = 0, n = 0, frames = 0;
            while (frames < 40 && (DateTime.UtcNow - start).TotalSeconds < 6)
            {
                uint st, fl; long ts; IMFSample s;
                if (cam.reader.ReadSample(MF.FIRST_VIDEO_STREAM, 0, out st, out fl, out ts, out s) < 0) break;
                if (s == null) continue;
                frames++;
                try
                {
                    if (frames <= 12) continue; // let auto-exposure settle
                    double luma = MeanY(s, w, h);
                    long e; int i, b;
                    if (!Metadata(s, out e, out i, out b) || e <= 0 || i <= 0) continue;
                    sumLuma += luma; sumScene += luma / (e / 1e7 * i / 100.0);
                    expo = e; iso = i; wb = b; n++;
                    if (n >= 6) break;
                }
                finally { Marshal.ReleaseComObject(s); }
            }
            double secs = (DateTime.UtcNow - start).TotalSeconds;
            if (n == 0) return "No frames with exposure metadata.";
            return string.Format("scene {0,8:F2}   (picture {1,5:F1}/255, exposure {2} ms, ISO {3}, white balance {4} K, {5:F1} s with the camera on)",
                sumScene / n, sumLuma / n, expo / 10000.0, iso, wb, secs);
        }
    }

    static bool SelectSmallNv12(Camera cam, out int w, out int h)
    {
        w = h = 0;
        Guid sub = MF.MT_SUBTYPE, fs = MF.MT_FRAME_SIZE;
        IMFMediaType best = null; long bestArea = long.MaxValue;
        for (uint i = 0; ; i++)
        {
            IMFMediaType t;
            if (cam.reader.GetNativeMediaType(MF.FIRST_VIDEO_STREAM, i, out t) < 0) break;
            Guid g; long size;
            t.GetGUID(ref sub, out g); t.GetUINT64(ref fs, out size);
            long area = (size >> 32) * (size & 0xFFFFFFFF);
            // Prefer the smallest NV12 size; for equal sizes the later (30 fps) entry wins.
            if (g == NV12 && area <= bestArea) { if (best != null) Marshal.ReleaseComObject(best); best = t; bestArea = area; w = (int)(size >> 32); h = (int)(size & 0xFFFFFFFF); }
            else Marshal.ReleaseComObject(t);
        }
        if (best == null) return false;
        MF.Check(cam.reader.SetCurrentMediaType(MF.FIRST_VIDEO_STREAM, IntPtr.Zero, best), "SetCurrentMediaType(NV12)");
        Marshal.ReleaseComObject(best);
        return true;
    }

    // Mean of the NV12 luma plane (the first w*h bytes), rescaled from video range 16..235 to 0..255.
    static double MeanY(IMFSample s, int w, int h)
    {
        IMFMediaBuffer buf;
        MF.Check(s.ConvertToContiguousBuffer(out buf), "ConvertToContiguousBuffer");
        IntPtr data; int max, len;
        MF.Check(buf.Lock(out data, out max, out len), "Lock");
        try
        {
            int count = Math.Min(w * h, len);
            var y = new byte[count];
            Marshal.Copy(data, y, 0, count);
            long sum = 0;
            for (int i = 0; i < count; i++) sum += y[i];
            double mean = (double)sum / count;
            return Math.Max(0, Math.Min(255, (mean - 16) * 255.0 / 219.0));
        }
        finally { buf.Unlock(); Marshal.ReleaseComObject(buf); }
    }

    static bool Metadata(IMFSample s, out long exposure, out int iso, out int wb)
    {
        exposure = 0; iso = 0; wb = 0;
        Guid key = CaptureMetadata, iid = typeof(IMFAttributes).GUID;
        object o;
        if (s.GetUnknown(ref key, ref iid, out o) < 0 || o == null) return false;
        var a = (IMFAttributes)o;
        try
        {
            Guid ek = ExposureTime, ik = IsoSpeed, wk = WhiteBalance;
            bool ok = a.GetUINT64(ref ek, out exposure) >= 0 & a.GetUINT32(ref ik, out iso) >= 0;
            a.GetUINT32(ref wk, out wb);
            return ok;
        }
        finally { Marshal.ReleaseComObject(a); }
    }
}
