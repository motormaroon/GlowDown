using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

namespace GlowDown
{
    // What's in front: the app's process name and whether its window fills the monitor.
    sealed class Foreground : IEquatable<Foreground>
    {
        public string App = "";     // process name without .exe; "" for the desktop and taskbar
        public bool FullScreen;

        public bool Equals(Foreground o) { return o != null && o.FullScreen == FullScreen && string.Equals(o.App, App, StringComparison.OrdinalIgnoreCase); }
        public override bool Equals(object o) { return Equals(o as Foreground); }
        public override int GetHashCode() { return App.ToLowerInvariant().GetHashCode() ^ (FullScreen ? 1 : 0); }
        public override string ToString() { return (App.Length == 0 ? "desktop" : App) + (FullScreen ? " (full screen)" : ""); }

        static readonly int OwnPid = Process.GetCurrentProcess().Id;

        // Reads the window in front now. Null for GlowDown's own windows, so they never end a rule.
        public static Foreground Now()
        {
            IntPtr h = GetForegroundWindow();
            var f = new Foreground();
            if (h == IntPtr.Zero) return f;
            var cls = new System.Text.StringBuilder(64);
            GetClassName(h, cls, cls.Capacity);
            string c = cls.ToString();
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return f;

            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == OwnPid) return null;
            try { using (var p = Process.GetProcessById((int)pid)) f.App = p.ProcessName; }
            catch (Exception) { f.App = ""; }

            RECT r;
            if (GetWindowRect(h, out r))
            {
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                IntPtr mon = MonitorFromWindow(h, 2); // MONITOR_DEFAULTTONEAREST
                if (GetMonitorInfo(mon, ref mi))
                    f.FullScreen = r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom;
            }
            return f;
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public int dwFlags; }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
    }

    // Debounces the foreground: a new state counts only after it has held for DelaySeconds,
    // so Alt+Tab past an app doesn't flip HDR or invert on and off.
    sealed class ForegroundGate
    {
        public const double DelaySeconds = 3;
        Foreground pending, active = new Foreground();
        DateTime pendingSince;

        public Foreground Active { get { return active; } }

        // Returns true when the active state changed.
        public bool Observe(Foreground now, DateTime at)
        {
            if (now == null) return false; // GlowDown's own windows: keep what's active
            if (!now.Equals(pending)) { pending = now; pendingSince = at; }
            if (pending.Equals(active) || (at - pendingSince).TotalSeconds < DelaySeconds) return false;
            active = pending;
            return true;
        }
    }

    // A tiny brightness sample of what's on screen, for the screen-light estimate and for
    // "Tame white pages". The screen is shrunk to 32 x 20 pixels in memory, averaged to one
    // number and thrown away; no picture is kept, saved or sent. Windows applies the colour
    // filter after this point, so the sample shows the content, not GlowDown's own dimming.
    static class ScreenSample
    {
        const int W = 32, H = 20;

        // Mean brightness of the content: [0] as seen (sRGB, 0..1), [1] as light (linear, 0..1).
        // Null if it couldn't be read.
        public static double[] Mean()
        {
            IntPtr screen = IntPtr.Zero, mem = IntPtr.Zero, bmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                Rectangle b = System.Windows.Forms.SystemInformation.VirtualScreen;
                screen = GetDC(IntPtr.Zero);
                mem = CreateCompatibleDC(screen);
                bmp = CreateCompatibleBitmap(screen, W, H);
                old = SelectObject(mem, bmp);
                SetStretchBltMode(mem, 4); // HALFTONE: averages instead of picking pixels
                if (!StretchBlt(mem, 0, 0, W, H, screen, b.Left, b.Top, b.Width, b.Height, 0x00CC0020)) return null; // SRCCOPY
                SelectObject(mem, old); old = IntPtr.Zero;
                using (var img = Image.FromHbitmap(bmp))
                using (var bm = new Bitmap(img))
                {
                    double seen = 0, light = 0;
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                        {
                            Color c = bm.GetPixel(x, y);
                            seen += (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
                            light += 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
                        }
                    return new[] { seen / (W * H), light / (W * H) };
                }
            }
            catch (Exception e) { Log.Error("Screen sample", e); return null; }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(mem, old);
                if (bmp != IntPtr.Zero) DeleteObject(bmp);
                if (mem != IntPtr.Zero) DeleteDC(mem);
                if (screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screen);
            }
        }

        public static double Lin(int v8)
        {
            double v = v8 / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, uint rop);
    }

    // "Tame white pages" with hysteresis: on above 0.70 for two samples, off below 0.55 for two.
    sealed class WhiteGate
    {
        public const double On = 0.70, Off = 0.55;
        int streak;
        public bool Active { get; private set; }

        public bool Observe(double mean)
        {
            bool wants = Active ? mean >= Off : mean > On;
            if (wants == Active) { streak = 0; return false; }
            if (++streak < 2) return false;
            streak = 0;
            Active = wants;
            return true;
        }

        public void Reset() { Active = false; streak = 0; }
    }
}
