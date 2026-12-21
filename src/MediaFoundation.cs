using System;
using System.Runtime.InteropServices;

namespace GlowDown
{
    // Media Foundation declarations for reading the camera. Shared by the app and tools\Probe.
    static class MF
    {
        public static readonly Guid DEVSOURCE_SOURCE_TYPE = new Guid("c60ac5fe-252a-478f-a0ef-bc8fa5f7cad3");
        public static readonly Guid DEVSOURCE_VIDCAP = new Guid("8ac3587a-4ae7-42d8-99e0-0a6013eef90f");
        public static readonly Guid DEVSOURCE_FRIENDLY_NAME = new Guid("60d0e559-52f8-4fa2-bbce-acdb34a8ec01");
        public static readonly Guid IID_IMFMediaSource = new Guid("279a808d-aec7-40c8-9c6b-a6b492c78a66");
        public static readonly Guid SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING = new Guid("0f81da2c-b537-4672-a8b2-a681b17307a3");
        public static readonly Guid MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        public static readonly Guid MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        public static readonly Guid MT_FRAME_SIZE = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        public static readonly Guid MediaType_Video = new Guid("73646976-0000-0010-8000-00AA00389B71");
        public static readonly Guid VideoFormat_RGB32 = new Guid("00000016-0000-0010-8000-00AA00389B71");
        public static readonly Guid VideoFormat_NV12 = new Guid("3231564E-0000-0010-8000-00AA00389B71");

        // Per-frame capture metadata and the values GlowDown reads from it.
        public static readonly Guid SampleCaptureMetadata = new Guid("2EBE23A8-FAF5-444A-A6A2-EB810880AB5D");
        public static readonly Guid MetaExposureTime = new Guid("16B9AE99-CD84-4063-879D-A28C7633729E"); // UINT64, 100 ns units
        public static readonly Guid MetaIsoSpeed = new Guid("E528A68F-B2E3-44FE-8B65-07BF4B5A13FF");     // UINT32
        public static readonly Guid MetaWhiteBalance = new Guid("C736FD77-0FB9-4E2E-97A2-FCD490739EE9"); // UINT32, kelvin on the target camera

        public const uint FIRST_VIDEO_STREAM = 0xFFFFFFFC;
        public const int VERSION = 0x20070;

        [DllImport("mfplat.dll")] public static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] public static extern int MFShutdown();
        [DllImport("mfplat.dll")] public static extern int MFCreateAttributes(out IMFAttributes attrs, int size);
        [DllImport("mfplat.dll")] public static extern int MFCreateMediaType(out IMFMediaType type);
        [DllImport("mf.dll")] public static extern int MFEnumDeviceSources(IMFAttributes attrs, out IntPtr activates, out uint count);
        [DllImport("mfreadwrite.dll")] public static extern int MFCreateSourceReaderFromMediaSource([MarshalAs(UnmanagedType.IUnknown)] object source, IMFAttributes attrs, out IMFSourceReader reader);

        public static void Check(int hr, string what) { if (hr < 0) throw new COMException(what + " failed", hr); }
    }

    // IMFAttributes has 30 methods. Interfaces derived from it repeat them as
    // placeholders (_aNN) so the vtable slots line up; only the named ones are called.
    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFAttributes
    {
        void _a00(); void _a01(); void _a02(); void _a03();
        [PreserveSig] int GetUINT32(ref Guid key, out int value);
        [PreserveSig] int GetUINT64(ref Guid key, out long value);
        void _a06(); void _a07(); void _a08(); void _a09(); void _a10(); void _a11(); void _a12(); void _a13(); void _a14();
        void _a15(); void _a16(); void _a17();
        [PreserveSig] int SetUINT32(ref Guid key, int value);
        void _a19(); void _a20();
        [PreserveSig] int SetGUID(ref Guid key, ref Guid value);
        void _a22(); void _a23(); void _a24(); void _a25(); void _a26();
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetItemByIndex(uint index, out Guid key, IntPtr propVariant);
        void _a29();
    }

    [ComImport, Guid("7FEE9E9A-4A89-47a6-899C-B6A53A70FB67"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFActivate
    {
        void _a00(); void _a01(); void _a02(); void _a03(); void _a04(); void _a05(); void _a06(); void _a07(); void _a08(); void _a09();
        [PreserveSig] int GetAllocatedString(ref Guid key, out IntPtr value, out int length);
        void _a11(); void _a12(); void _a13(); void _a14(); void _a15(); void _a16(); void _a17(); void _a18(); void _a19();
        void _a20(); void _a21(); void _a22(); void _a23(); void _a24(); void _a25(); void _a26(); void _a27(); void _a28(); void _a29();
        [PreserveSig] int ActivateObject(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        [PreserveSig] int ShutdownObject();
        [PreserveSig] int DetachObject();
    }

    [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaType
    {
        void _a00(); void _a01(); void _a02(); void _a03(); void _a04();
        [PreserveSig] int GetUINT64(ref Guid key, out long value);
        void _a06();
        [PreserveSig] int GetGUID(ref Guid key, out Guid value);
        void _a08(); void _a09(); void _a10(); void _a11(); void _a12(); void _a13(); void _a14();
        void _a15(); void _a16(); void _a17(); void _a18(); void _a19(); void _a20();
        [PreserveSig] int SetGUID(ref Guid key, ref Guid value);
        void _a22(); void _a23(); void _a24(); void _a25(); void _a26(); void _a27(); void _a28(); void _a29();
        void _t0(); void _t1(); void _t2(); void _t3(); void _t4();
    }

    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSample
    {
        void _a00(); void _a01(); void _a02(); void _a03(); void _a04(); void _a05(); void _a06(); void _a07(); void _a08(); void _a09();
        void _a10(); void _a11(); void _a12(); void _a13();
        [PreserveSig] int GetUnknown(ref Guid key, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object value);
        void _a15(); void _a16(); void _a17(); void _a18(); void _a19();
        void _a20(); void _a21(); void _a22(); void _a23(); void _a24(); void _a25(); void _a26();
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetItemByIndex(uint index, out Guid key, IntPtr propVariant);
        void _a29();
        void _s0(); void _s1(); void _s2(); void _s3(); void _s4(); void _s5(); void _s6(); void _s7();
        [PreserveSig] int ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
    }

    [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaBuffer
    {
        [PreserveSig] int Lock(out IntPtr data, out int maxLength, out int currentLength);
        [PreserveSig] int Unlock();
    }

    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSourceReader
    {
        void _r0(); void _r1();
        [PreserveSig] int GetNativeMediaType(uint stream, uint index, out IMFMediaType type);
        [PreserveSig] int GetCurrentMediaType(uint stream, out IMFMediaType type);
        [PreserveSig] int SetCurrentMediaType(uint stream, IntPtr reserved, IMFMediaType type);
        void _r5();
        [PreserveSig] int ReadSample(uint stream, uint control, out uint actualStream, out uint flags, out long timestamp, out IMFSample sample);
    }

    // IMFMediaSource derives from IMFMediaEventGenerator (4 methods), then has
    // GetCharacteristics, CreatePresentationDescriptor, Start, Stop, Pause, Shutdown.
    [ComImport, Guid("279a808d-aec7-40c8-9c6b-a6b492c78a66"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaSource
    {
        void _e0(); void _e1(); void _e2(); void _e3();
        void _m0(); void _m1(); void _m2(); void _m3(); void _m4();
        [PreserveSig] int Shutdown();
    }

    [ComImport, Guid("C6E13370-30AC-11d0-A18C-00A0C9118956"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAMCameraControl
    {
        [PreserveSig] int GetRange(int property, out int min, out int max, out int step, out int def, out int caps);
        [PreserveSig] int Set(int property, int value, int flags);
        [PreserveSig] int Get(int property, out int value, out int flags);
    }

    [ComImport, Guid("C6E13360-30AC-11d0-A18C-00A0C9118956"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAMVideoProcAmp
    {
        [PreserveSig] int GetRange(int property, out int min, out int max, out int step, out int def, out int caps);
        [PreserveSig] int Set(int property, int value, int flags);
        [PreserveSig] int Get(int property, out int value, out int flags);
    }
}
