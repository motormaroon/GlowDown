using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace GlowDown
{
    sealed class Reading
    {
        public bool Ok;
        public string Problem;      // why there is no reading, short enough for the flyout
        public string Code;         // an error code for the log, if any
        public double Scene;        // raw scene brightness, screen light included
        public double Kelvin;       // the camera's white balance (0 = unknown)
        public double ExposureMs;
        public int Iso;
        public double Picture;      // mean luma, 0..255
        public bool Settled;        // auto-exposure had stopped changing
        public double Seconds;      // how long the camera was on
        public bool Blanked;        // taken with the screen blacked out

        public override string ToString()
        {
            if (!Ok) return "no reading: " + Problem + (Code != null ? " (" + Code + ")" : "");
            return string.Format(CultureInfo.InvariantCulture,
                "scene {0:0.00}, {1:0} K, picture {2:0}/255, {3:0.#} ms, ISO {4}, {5}{6}, camera on {7:0.0} s",
                Scene, Kelvin, Picture, ExposureMs, Iso, Settled ? "settled" : "not settled", Blanked ? ", screen blacked out" : "", Seconds);
        }
    }

    // Measures room light with the camera. Auto-exposure keeps the picture at a
    // similar brightness in any room, so the reading divides the picture's mean
    // brightness by the exposure time and ISO the camera reports with each frame:
    //     scene = mean luma / (seconds x ISO / 100)
    // Only these numbers leave this class; frames are discarded as soon as they are read.
    static class RoomMeter
    {
        const int Privacy = 8; // KSPROPERTY_CAMERACONTROL_PRIVACY

        // Blocking; call it from a background (MTA) thread.
        public static Reading Measure(Func<bool> cancelled)
        {
            var sw = Stopwatch.StartNew();
            var r = new Reading();
            int hr = MF.MFStartup(MF.VERSION, 0);
            if (hr < 0) { r.Problem = "Media Foundation unavailable"; return r; }
            object source = null;
            IMFSourceReader reader = null;
            try
            {
                if (!Open(out source, out reader, r)) return r;
                int w, h;
                if (!UseSmallNv12(reader, out w, out h)) { r.Problem = "the camera has no NV12 format"; return r; }
                Read(reader, w, h, r, cancelled);
            }
            catch (COMException e)
            {
                r.Ok = false;
                r.Problem = "camera busy (another app may be using it)";
                r.Code = "0x" + e.ErrorCode.ToString("X8");
            }
            finally
            {
                if (reader != null) Marshal.ReleaseComObject(reader);
                var ms = source as IMFMediaSource;
                if (ms != null) ms.Shutdown();
                if (source != null) Marshal.ReleaseComObject(source);
                MF.MFShutdown();
                r.Seconds = sw.Elapsed.TotalSeconds;
            }
            return r;
        }

        static bool Open(out object source, out IMFSourceReader reader, Reading r)
        {
            source = null; reader = null;
            IMFAttributes attrs;
            MF.Check(MF.MFCreateAttributes(out attrs, 1), "MFCreateAttributes");
            Guid key = MF.DEVSOURCE_SOURCE_TYPE, val = MF.DEVSOURCE_VIDCAP;
            attrs.SetGUID(ref key, ref val);
            IntPtr arr; uint count;
            MF.Check(MF.MFEnumDeviceSources(attrs, out arr, out count), "MFEnumDeviceSources");
            if (count == 0) { Marshal.FreeCoTaskMem(arr); r.Problem = "no camera found, or it's switched off"; return false; }

            // Use the first camera; release the others.
            IMFActivate first = null;
            for (int i = 0; i < count; i++)
            {
                IntPtr p = Marshal.ReadIntPtr(arr, i * IntPtr.Size);
                if (i == 0) first = (IMFActivate)Marshal.GetObjectForIUnknown(p);
                Marshal.Release(p);
            }
            Marshal.FreeCoTaskMem(arr);

            Guid iid = MF.IID_IMFMediaSource;
            MF.Check(first.ActivateObject(ref iid, out source), "ActivateObject");
            Marshal.ReleaseComObject(first);

            var cc = source as IAMCameraControl;
            int priv, flags;
            if (cc != null && cc.Get(Privacy, out priv, out flags) == 0 && priv != 0) { r.Problem = "the camera's privacy shutter is closed"; return false; }

            MF.Check(MF.MFCreateSourceReaderFromMediaSource(source, null, out reader), "MFCreateSourceReaderFromMediaSource");
            return true;
        }

        // The smallest NV12 size is plenty for an average and keeps the work tiny.
        static bool UseSmallNv12(IMFSourceReader reader, out int w, out int h)
        {
            w = h = 0;
            Guid sub = MF.MT_SUBTYPE, fs = MF.MT_FRAME_SIZE;
            IMFMediaType best = null; long bestArea = long.MaxValue;
            for (uint i = 0; ; i++)
            {
                IMFMediaType t;
                if (reader.GetNativeMediaType(MF.FIRST_VIDEO_STREAM, i, out t) < 0) break;
                Guid g; long size;
                t.GetGUID(ref sub, out g); t.GetUINT64(ref fs, out size);
                long area = (size >> 32) * (size & 0xFFFFFFFF);
                // For equal sizes the later entry (30 fps on the target camera) wins.
                if (g == MF.VideoFormat_NV12 && area <= bestArea)
                {
                    if (best != null) Marshal.ReleaseComObject(best);
                    best = t; bestArea = area; w = (int)(size >> 32); h = (int)(size & 0xFFFFFFFF);
                }
                else Marshal.ReleaseComObject(t);
            }
            if (best == null) return false;
            MF.Check(reader.SetCurrentMediaType(MF.FIRST_VIDEO_STREAM, IntPtr.Zero, best), "SetCurrentMediaType");
            Marshal.ReleaseComObject(best);
            return true;
        }

        // Reads frames until auto-exposure stops changing, then averages a few.
        static void Read(IMFSourceReader reader, int w, int h, Reading r, Func<bool> cancelled)
        {
            const int Average = 3;
            var limit = Stopwatch.StartNew();
            long lastExp = -1; int lastIso = -1, lastKelvin = -1, steady = 0, frames = 0;
            double lastLuma = -1, sumScene = 0, sumLuma = 0, sumKelvin = 0;
            int n = 0;
            while (limit.Elapsed.TotalSeconds < 7)
            {
                if (cancelled != null && cancelled()) { r.Problem = "cancelled"; return; }
                uint st, fl; long ts; IMFSample s;
                MF.Check(reader.ReadSample(MF.FIRST_VIDEO_STREAM, 0, out st, out fl, out ts, out s), "ReadSample");
                if (s == null) continue;
                try
                {
                    frames++;
                    long exp; int iso, kelvin;
                    if (!Metadata(s, out exp, out iso, out kelvin) || exp <= 0 || iso <= 0) continue;
                    double luma = MeanLuma(s, w, h);

                    if (n == 0)
                    {
                        // Wait for exposure, ISO and white balance to hold still for 3 frames, with the
                        // picture steady too. White balance settles more slowly than exposure.
                        bool same = exp == lastExp && iso == lastIso && lastLuma >= 0 && Math.Abs(luma - lastLuma) <= Math.Max(2, lastLuma * 0.04)
                                    && Math.Abs(kelvin - lastKelvin) <= 40;
                        steady = same ? steady + 1 : 0;
                        lastExp = exp; lastIso = iso; lastKelvin = kelvin; lastLuma = luma;
                        if (frames < 3 || steady < 2) continue;
                        r.Settled = true;
                    }
                    sumScene += luma / (exp / 1e7 * iso / 100.0);
                    sumLuma += luma; sumKelvin += kelvin; n++;
                    r.ExposureMs = exp / 1e4; r.Iso = iso;
                    if (n >= Average) break;
                }
                finally { Marshal.ReleaseComObject(s); }
            }
            if (n == 0 && lastExp > 0)
            {
                // Never settled: use the last frame rather than nothing.
                sumScene = lastLuma / (lastExp / 1e7 * lastIso / 100.0); sumLuma = lastLuma; sumKelvin = lastKelvin; n = 1;
                r.ExposureMs = lastExp / 1e4; r.Iso = lastIso;
            }
            if (n == 0) { r.Problem = "no frames with exposure data"; return; }
            r.Ok = true;
            r.Scene = sumScene / n;
            r.Picture = sumLuma / n;
            r.Kelvin = sumKelvin / n;
        }

        // Mean of the NV12 luma plane, rescaled from video range 16..235 to 0..255.
        static double MeanLuma(IMFSample s, int w, int h)
        {
            IMFMediaBuffer buf;
            MF.Check(s.ConvertToContiguousBuffer(out buf), "ConvertToContiguousBuffer");
            IntPtr data; int max, len;
            try
            {
                MF.Check(buf.Lock(out data, out max, out len), "Lock");
                try
                {
                    int count = Math.Min(w * h, len);
                    var y = new byte[count];
                    Marshal.Copy(data, y, 0, count);
                    long sum = 0;
                    for (int i = 0; i < count; i++) sum += y[i];
                    Array.Clear(y, 0, y.Length);
                    double mean = count > 0 ? (double)sum / count : 0;
                    return ColorMath.Clamp((mean - 16) * 255.0 / 219.0, 0, 255);
                }
                finally { buf.Unlock(); }
            }
            finally { Marshal.ReleaseComObject(buf); }
        }

        static bool Metadata(IMFSample s, out long exposure, out int iso, out int kelvin)
        {
            exposure = 0; iso = 0; kelvin = 0;
            Guid key = MF.SampleCaptureMetadata, iid = typeof(IMFAttributes).GUID;
            object o;
            if (s.GetUnknown(ref key, ref iid, out o) < 0 || o == null) return false;
            var a = (IMFAttributes)o;
            try
            {
                Guid ek = MF.MetaExposureTime, ik = MF.MetaIsoSpeed, wk = MF.MetaWhiteBalance;
                bool ok = a.GetUINT64(ref ek, out exposure) >= 0;
                ok &= a.GetUINT32(ref ik, out iso) >= 0;
                a.GetUINT32(ref wk, out kelvin);
                return ok;
            }
            finally { Marshal.ReleaseComObject(a); }
        }
    }
}
