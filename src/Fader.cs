using System;
using System.Diagnostics;
using System.Threading;

namespace GlowDown
{
    // Moves the screen from its current look to a target look.
    // Getting darker takes about 1 s; getting brighter about 8 s, because eyes
    // that have adapted to the dark take time to adjust to more light.
    sealed class Fader : IDisposable
    {
        public const double DimSeconds = 1.0, BrightenSeconds = 8.0, ManualSeconds = 0.25;

        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 33 };
        readonly HardwareWriter writer = new HardwareWriter();
        readonly Stopwatch clock = new Stopwatch();

        // Current and target values. Warmth is in kelvin (6500 = neutral); invert is 0..1.
        double curB, curK = 6500, curC, curI;
        double fromB, fromK, fromC, fromI;
        double toB, toK = 6500, toC, toI;
        double seconds;

        public event Action Settled;

        public Fader(int startBrightness)
        {
            curB = toB = startBrightness;
            writer.Known = startBrightness;
            timer.Tick += delegate { Step(); };
        }

        public Look Current
        {
            get { return new Look { Brightness = curB, Warmth = curK, Contrast = curC, Invert = curI >= 0.5 }; }
        }

        public Look Target
        {
            get { return new Look { Brightness = toB, Warmth = toK, Contrast = toC, Invert = toI >= 0.5 }; }
        }

        public bool Moving { get { return timer.Enabled; } }

        // Starts a fade to the look. Warmth 0 (follow the room) must be resolved by the caller.
        public void FadeTo(Look target, bool instant) { FadeTo(target, instant, false); }

        // manual: the user moved a control themselves, so follow quickly in either direction.
        public void FadeTo(Look target, bool instant, bool manual)
        {
            fromB = curB; fromK = curK; fromC = curC; fromI = curI;
            toB = ColorMath.Clamp(target.Brightness, ColorMath.MinBrightness, ColorMath.MaxBrightness);
            toK = target.Warmth <= 0 ? 6500 : ColorMath.Clamp(target.Warmth, 1900, 6500);
            toC = ColorMath.Clamp(target.Contrast, ColorMath.MinContrast, ColorMath.MaxContrast);
            toI = target.Invert ? 1 : 0;

            bool brighter = ColorMath.Light(toB, toC) > ColorMath.Light(fromB, fromC) * 1.02 || (toI != fromI);
            seconds = instant ? 0 : brighter ? BrightenSeconds : DimSeconds;
            // An invert-only change is quicker: the screen flips anyway.
            if (manual && !instant) seconds = ManualSeconds;
            if (!instant && Math.Abs(toB - fromB) < 0.5 && Math.Abs(toC - fromC) < 0.01 && Math.Abs(toK - fromK) < 1) seconds = 0.6;
            clock.Restart();
            if (seconds <= 0) { Set(1); Finish(); return; }
            timer.Start();
        }

        void Step()
        {
            double t = clock.Elapsed.TotalSeconds / seconds;
            if (t >= 1) { Set(1); Finish(); return; }
            Set(Ease(t));
        }

        void Finish()
        {
            timer.Stop();
            writer.Flush();
            var h = Settled;
            if (h != null) h();
        }

        static double Ease(double t) { return t * t * (3 - 2 * t); } // smoothstep

        void Set(double t)
        {
            curB = fromB + (toB - fromB) * t;
            // Warmth moves evenly in mireds (1e6 / K), which is how the eye sees colour shifts.
            double fm = 1e6 / fromK, tm = 1e6 / toK;
            curK = 1e6 / (fm + (tm - fm) * t);
            curC = fromC + (toC - fromC) * t;
            curI = fromI + (toI - fromI) * t;
            Apply();
        }

        void Apply()
        {
            ColorFilter.Apply(ColorMath.Build(curB, curK, curC, curI));
            writer.Request((int)Math.Round(Math.Max(0, curB)));
        }

        // Used when exiting: removes the colour filter over about 1 s without the
        // message loop, leaving hardware brightness where it is.
        public void FadeOutFilterBlocking()
        {
            timer.Stop();
            double b0 = curB, k0 = curK, c0 = curC, i0 = curI;
            var sw = Stopwatch.StartNew();
            while (true)
            {
                double t = Math.Min(1, sw.Elapsed.TotalSeconds / DimSeconds);
                double e = Ease(t);
                curB = b0 < 0 ? b0 * (1 - e) : b0;
                curK = 1e6 / (1e6 / k0 + (1e6 / 6500 - 1e6 / k0) * e);
                curC = c0 * (1 - e);
                curI = i0 * (1 - e);
                ColorFilter.Apply(ColorMath.Build(curB, curK, curC, curI));
                if (t >= 1) break;
                Thread.Sleep(30);
            }
            writer.Flush();
        }

        public void Dispose()
        {
            timer.Dispose();
            writer.Dispose();
        }
    }

    // Writes the panel brightness on its own thread. WMI calls can take tens of
    // milliseconds, so the fade only ever sends the newest value.
    sealed class HardwareWriter : IDisposable
    {
        readonly object gate = new object();
        readonly Thread thread;
        int pending = -1;
        bool stop;
        public int Known = -1;

        public HardwareWriter()
        {
            thread = new Thread(Run) { IsBackground = true, Name = "Brightness writer" };
            thread.Start();
        }

        public void Request(int percent)
        {
            lock (gate)
            {
                if (percent == Known && pending < 0) return;
                pending = percent;
                Monitor.Pulse(gate);
            }
        }

        // Waits (up to 2 s) until the newest value has been written.
        public void Flush()
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 2000)
            {
                lock (gate) if (pending < 0) return;
                Thread.Sleep(10);
            }
        }

        void Run()
        {
            while (true)
            {
                int value;
                lock (gate)
                {
                    while (pending < 0 && !stop) Monitor.Wait(gate);
                    if (stop) return;
                    value = pending;
                }
                if (value != Known && PanelBrightness.Set(value)) Known = value;
                lock (gate) if (pending == value) pending = -1;
            }
        }

        public void Dispose()
        {
            lock (gate) { stop = true; Monitor.Pulse(gate); }
        }
    }
}
