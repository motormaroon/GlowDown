using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace GlowDown
{
    // Teach GlowDown (docs/ui.md, 6c): three steps, Dark, Lamp and Lit. Each step reads the room
    // with the screen black (an OLED's black pixels are off, so that's the room's own light), then
    // with a mid-grey screen (the difference is how much light the screen adds at your distance),
    // then lets you set what feels comfortable at that light level. Any step can be skipped.
    sealed class TeachWindow : Painted
    {
        const int Width0 = 600;
        static readonly Role[] Steps = { Role.Dark, Role.Lamp, Role.Lit };
        static readonly string[] Titles = { "Your darkest setup", "With your usual lamp on", "With the room fully lit" };
        static readonly string[] Hints =
        {
            "Set the room the way it usually is when it's dark, sit where you usually sit, then click Measure.",
            "Switch on the lamp you usually use in the evening, sit where you usually sit, then click Measure.",
            "Switch on the main room light (or open the curtains in daytime), then click Measure.",
        };

        readonly Controller c;
        readonly Look before;
        int step;                       // 0..2, 3 = done
        Reading black, grey;
        Look measuredAt, chosen;
        bool followRoom, busy;
        string status = "", warn = "";
        readonly string[] results = new string[3];
        Item bright, warm, follow, contrast;

        public TeachWindow(Controller c, Theme t) : base(t)
        {
            this.c = c;
            before = c.Target.Clone();
            Text = "Teach GlowDown";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Icon = Program.AppIcon;
        }

        bool began;

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            began = true;
            c.BeginTeach();
        }

        // --render: a step after measuring, with made-up readings, painted offscreen.
        public Bitmap SnapshotStep(int n, float atScale)
        {
            step = n;
            black = new Reading { Ok = true, Scene = n == 0 ? 0.6 : n == 1 ? 8.9 : 91, Kelvin = 6100 };
            grey = new Reading { Ok = true, Scene = black.Scene + 1.2, Kelvin = 6100 };
            measuredAt = new Look { Brightness = 30, Warmth = 4500 };
            chosen = Matcher.Blend(c.S, black.Scene, black.Kelvin, false, out status);
            status = "";
            followRoom = n != 0;
            return Snapshot(atScale);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.TitleBar(this, t);
            UseScaleOf(Handle);
            Rebuild();
        }

        Preset Current { get { return step < 3 ? c.S.ByRole(Steps[step]) : null; } }

        protected override void Build()
        {
            int pad = S(24), w = S(Width0), inner = w - 2 * pad, y = S(20);
            if (step >= 3) { BuildDone(pad, inner, w, y); return; }

            Add(new Item { Kind = Kind.Label, Dim = true, Text = "Step " + (step + 1) + " of 3", R = new Rectangle(pad, y, inner, S(26)) });
            y += S(28);
            Add(new Item { Kind = Kind.Label, Heading = true, Text = Current.Name + ": " + Titles[step], R = new Rectangle(pad, y, inner, S(32)) });
            y += S(40);
            y = Paragraph(Hints[step] + " The screen goes black for a few seconds, then grey for a few seconds. Any key or click cancels.", pad, y, inner, false) + S(16);

            string room = black == null ? "—" : Matcher.Show(black.Scene);
            string light = black == null || grey == null ? "—" : LightText();
            Add(new Item { Kind = Kind.Label, Text = "Room light:  " + room + "      Screen's own light:  " + light, R = new Rectangle(pad, y, inner, S(30)) });
            y += S(34);
            if (status.Length > 0) { y = Paragraph(status, pad, y, inner, true) + S(6); }
            Add(new Item { Kind = Kind.Button, Primary = black == null, Text = busy ? "Measuring…" : black == null ? "Measure" : "Measure again", Enabled = !busy,
                R = new Rectangle(w - pad - S(200), y, S(200), S(46)), Click = Measure });
            y += S(46) + S(18);

            if (chosen != null)
            {
                if (warn.Length > 0) y = Paragraph(warn, pad, y, inner, false) + S(10);
                Add(new Item { Kind = Kind.Label, Text = "Now adjust until the screen feels comfortable:", R = new Rectangle(pad, y, inner, S(30)) });
                y += S(36);
                int rowH = S(42), lw = S(130);
                bright = Add(new Item
                {
                    Kind = Kind.Slider, Text = "Brightness", R = new Rectangle(pad, y, inner, rowH), LabelWidth = lw,
                    Min = ColorMath.MinBrightness, Max = ColorMath.MaxBrightness, Step = 1, Wheel = 5, ZoneEnd = 0, Value = chosen.Brightness,
                    Format = Flyout.FormatBrightness, Changed = (v, final) => { chosen.Brightness = v; ShowChosen(); }
                });
                y += rowH + S(6);
                if (Steps[step] != Role.Dark)
                {
                    follow = Add(new Item { Kind = Kind.Check, On = followRoom, Text = "Warmth follows the room's light colour", R = new Rectangle(pad, y, inner, S(34)),
                        Click = () => { followRoom = follow.On; ShowChosen(); Rebuild(); } });
                    y += S(40);
                }
                else follow = null;
                warm = Add(new Item
                {
                    Kind = Kind.Slider, Text = "Warmth", R = new Rectangle(pad, y, inner, rowH), WarmGradient = true, LabelWidth = lw, Enabled = !followRoom || follow == null,
                    Min = 2700, Max = 6500, Step = 50, Wheel = 100, Value = chosen.Warmth,
                    Format = v => (!followRoom || follow == null) ? v.ToString("0") + " K" : "room",
                    Changed = (v, final) => { chosen.Warmth = v; ShowChosen(); }
                });
                y += rowH + S(6);
                y += S(LineH) + S(4);
                contrast = Add(new Item
                {
                    Kind = Kind.Segments, Text = "Contrast", LabelAbove = true, R = new Rectangle(pad, y, inner, rowH),
                    Segments = Flyout.ContrastSegments, Selected = 2 - (int)Math.Round(chosen.Contrast),
                    Pick = i => { chosen.Contrast = 2 - i; ShowChosen(); }
                });
                y += rowH + S(20);
            }

            int bw = S(150), gap = S(10);
            Add(new Item { Kind = Kind.Button, Text = "Cancel", R = new Rectangle(w - pad - bw, y, bw, S(44)), Click = Close, Enabled = !busy });
            Add(new Item { Kind = Kind.Button, Text = "Skip", R = new Rectangle(w - pad - 2 * bw - gap, y, bw, S(44)), Click = Next, Enabled = !busy });
            Add(new Item { Kind = Kind.Button, Primary = chosen != null, Text = "Save and next", R = new Rectangle(w - pad - 3 * bw - 2 * gap, y, bw, S(44)),
                Click = SaveStep, Enabled = chosen != null && !busy });
            y += S(44) + S(22);
            SetSliderTracks();
            ClientSize = new Size(w, y);
        }

        void BuildDone(int pad, int inner, int w, int y)
        {
            Add(new Item { Kind = Kind.Label, Heading = true, Text = "Done", R = new Rectangle(pad, y, inner, S(32)) });
            y += S(42);
            for (int i = 0; i < 3; i++)
            {
                var p = c.S.ByRole(Steps[i]);
                Add(new Item { Kind = Kind.Label, Text = p.Name + ":  " + (results[i] ?? "skipped, kept as it was"), R = new Rectangle(pad, y, inner, S(30)) });
                y += S(32);
            }
            Add(new Item { Kind = Kind.Label, Text = "Screen's own light at 100 %:  " + c.S.ScreenLightAt100.ToString("0.0") + (c.S.ScreenLightTaught ? "" : " (default)"),
                R = new Rectangle(pad, y, inner, S(30)) });
            y += S(40);
            y = Paragraph("Match room now and Auto use these from now on. A nudge within 2 minutes of a match still fine-tunes them, and you can run this again any time from Settings › Room sensing.", pad, y, inner, true) + S(20);
            Add(new Item { Kind = Kind.Button, Primary = true, Text = "Close", R = new Rectangle(w - pad - S(150), y, S(150), S(44)), Click = Close });
            y += S(44) + S(22);
            ClientSize = new Size(w, y);
        }

        string LightText()
        {
            if (black.Scene < Matcher.DarkLevel) return "from the Lamp step";
            double? sl = Matcher.ScreenLight(black.Scene, grey.Scene, measuredAt);
            return sl.HasValue ? "+" + (grey.Scene - black.Scene).ToString("0.0") + " now, " + sl.Value.ToString("0.0") + " at 100 %" : "too small to measure";
        }

        void ShowChosen()
        {
            var l = chosen.Clone();
            if (followRoom && follow != null) l.Warmth = Matcher.Warmth(c.S, new Look(), Math.Max(black.Scene, Matcher.DarkLevel), black.Kelvin > 0 ? black.Kelvin : grey.Kelvin);
            c.Preview(l, true);
        }

        // Black screen, then grey screen, each with its own camera reading on a background thread.
        void Measure()
        {
            busy = true;
            status = "";
            Rebuild();
            // Measure with a known look on screen: un-pause and show it at once. The grey-minus-black
            // difference is divided by the light share of this look, so it must be what's displayed.
            measuredAt = (chosen ?? c.Target).Clone();
            if (measuredAt.Warmth <= 0) measuredAt.Warmth = c.Target.Warmth > 0 ? c.Target.Warmth : 5000;
            c.Preview(measuredAt, true);
            ReadWith(Color.Black, b =>
            {
                if (b == null) { Fail("Cancelled. Click Measure to try again."); return; }
                if (!b.Ok) { Fail("Couldn't read the room: " + b.Problem); return; }
                ReadWith(Color.FromArgb(128, 128, 128), g =>
                {
                    busy = false;
                    black = b;
                    grey = g != null && g.Ok ? g : null;
                    if (grey == null) status = "The grey reading didn't work, so the screen's own light keeps its earlier value.";
                    StartChoosing();
                    Rebuild();
                });
            });
        }

        void Fail(string why)
        {
            busy = false;
            status = why;
            Rebuild();
        }

        void ReadWith(Color colour, Action<Reading> done)
        {
            var cover = new Blackout(colour);
            cover.Show();
            var t = new Thread(() =>
            {
                Reading r;
                try { r = RoomMeter.Measure(() => cover.Cancelled); }
                catch (Exception e) { r = new Reading { Problem = e.Message }; }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        bool cancelled = cover.Cancelled;
                        cover.Dispose();
                        Activate();
                        done(cancelled ? null : r);
                    }));
                }
                catch (InvalidOperationException) { cover.Dispose(); } // window closed meanwhile
            });
            t.SetApartmentState(ApartmentState.MTA);
            t.IsBackground = true;
            t.Start();
        }

        // Start from what GlowDown would choose at this light level now.
        void StartChoosing()
        {
            string where;
            double room = black.Scene;
            var p = Current;
            chosen = Matcher.Blend(c.S, room, black.Kelvin, c.HdrOn, out where);
            followRoom = Steps[step] != Role.Dark && p.Look.Warmth <= 0;
            if (chosen.Warmth <= 0) chosen.Warmth = 4500;
            warn = "";
            for (int i = 0; i < step; i++)
            {
                var prev = c.S.ByRole(Steps[i]);
                if (results[i] != null && room < prev.Room * 1.26)
                    warn = "This reading (" + Matcher.Show(room) + ") is close to or below " + prev.Name + " (" + Matcher.Show(prev.Room) + "). Is the light on? Saving it anyway works, but GlowDown can then hardly tell the two apart.";
            }
            ShowChosen();
        }

        void SaveStep()
        {
            var p = Current;
            var look = chosen.Clone();
            if (followRoom && follow != null) look.Warmth = 0;
            results[step] = "room " + c.Taught(p, black, grey, measuredAt, look) + ", " + Controller.Short(look.Warmth > 0 ? look : chosen) + (look.Warmth <= 0 ? " (warmth follows the room)" : "");
            Next();
        }

        void Next()
        {
            step++;
            black = grey = null;
            chosen = null;
            status = warn = "";
            focus = -1;
            Rebuild();
            CenterOnScreen();
        }

        void CenterOnScreen()
        {
            var area = Screen.FromControl(this).WorkingArea;
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + Math.Max(0, (area.Height - Height) / 2));
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy) { e.Cancel = true; return; }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (!began) { base.OnFormClosed(e); return; }
            c.EndTeach();
            // Back to the screen as it was, unless something was taught: then match the room.
            bool taught = results[0] != null || results[1] != null || results[2] != null;
            if (taught) c.MatchNow(false, "after teaching");
            else c.SetLook(before);
            base.OnFormClosed(e);
        }
    }
}
