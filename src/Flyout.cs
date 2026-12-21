using System;
using System.Drawing;
using System.Windows.Forms;

namespace GlowDown
{
    // Opens on a left-click of the tray icon (docs/ui.md, section 3). Painted by hand (see Painted),
    // so it scales with the monitor and follows the theme exactly. Closes on Esc or a click outside.
    sealed class Flyout : Painted
    {
        const int Width0 = 450, LabelW = 122;
        readonly Controller c;
        bool pauseChoices, autoChoices, moving, pausedShown;
        Item match, autoPill, bright, warm, contrast, invert, hdr;
        string roomLine = "", setLine = "";
        int roomTop, sep1, sep2;

        public event Action OpenSettings;

        public Flyout(Controller c, Theme t) : base(t)
        {
            this.c = c;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;          // above the taskbar's overflow panel, which is topmost too
            c.Changed += OnChanged;
            Deactivate += delegate { if (!moving && !menuOpen) Close(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x80;          // WS_EX_TOOLWINDOW: no taskbar button, no Alt+Tab entry
                p.ClassStyle |= 0x20000;    // CS_DROPSHADOW
                return p;
            }
        }

        // Where it was last dragged to, or else the corner by the notification area. Always kept
        // fully on a screen, in case monitors or scaling changed since.
        public void ShowNear(Point cursor)
        {
            CreateHandle();
            Point? saved = c.S.FlyoutPosition;
            Screen screen = saved.HasValue ? Screen.FromPoint(saved.Value) : Screen.FromPoint(cursor);
            Rectangle area = screen.WorkingArea;
            Location = new Point(area.Left, area.Top);
            UseScaleOf(Handle);
            Rebuild();
            Point p = saved ?? DefaultPosition(area, cursor);
            Location = Clamp(p, area);
            Show();
            Activate();
        }

        Point DefaultPosition(Rectangle area, Point cursor)
        {
            int m = S(12);
            int y = cursor.Y < area.Top + area.Height / 2 ? area.Top + m : area.Bottom - Height - m; // taskbar at the top or bottom
            return new Point(area.Right - Width - m, y);
        }

        Point Clamp(Point p, Rectangle area)
        {
            return new Point(Math.Max(area.Left, Math.Min(p.X, area.Right - Width)), Math.Max(area.Top, Math.Min(p.Y, area.Bottom - Height)));
        }

        void RememberPosition()
        {
            c.S.FlyoutPosition = Location;
            c.Save();
        }

        // Double-clicking the header puts the flyout back in its default corner.
        void ResetPosition()
        {
            c.S.FlyoutPosition = null;
            c.Save();
            var area = Screen.FromControl(this).WorkingArea;
            Location = Clamp(DefaultPosition(area, Cursor.Position), area);
        }

        Rectangle Header { get { return new Rectangle(0, 0, autoPill.R.Left - S(8), S(54)); } }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        // ------------------------------------------------------------ layout

        protected override void Build()
        {
            int pad = S(16), w = S(Width0), inner = w - 2 * pad, y = S(12);

            int headerGap = S(8), buttonWidth = S(42), buttonHeight = S(38);
            int closeX = w - pad - buttonWidth, settingsX = closeX - headerGap - buttonWidth;
            Add(new Item { Kind = Kind.Button, Text = "×", R = new Rectangle(closeX, y, buttonWidth, buttonHeight), Click = Close });
            Add(new Item { Kind = Kind.Button, Text = "⚙", R = new Rectangle(settingsX, y, buttonWidth, buttonHeight), Click = Settings });
            int autoWidth = S(158);
            autoPill = Add(new Item { Kind = Kind.Toggle, NoCheck = true, R = new Rectangle(settingsX - headerGap - autoWidth, y, autoWidth, buttonHeight), Click = () => { autoChoices = !autoChoices; Rebuild(); } });
            y += S(50);

            // Auto ▾ opens a row of choices: off, or how often to read the room.
            if (autoChoices && c.S.CameraEnabled)
            {
                int n = Controller.AutoChoices.Length + 1, ag = S(6), aw = (inner - ag * (n - 1)) / n;
                for (int i = 0; i < n; i++)
                {
                    int minutes = i == 0 ? 0 : Controller.AutoChoices[i - 1];
                    bool chosen = minutes == 0 ? !c.S.AutoEnabled : c.S.AutoEnabled && c.S.AutoMinutesMains == minutes;
                    Add(new Item { Kind = Kind.Toggle, Text = minutes == 0 ? "Off" : minutes + " min", On = chosen, NoCheck = true,
                        R = new Rectangle(pad + i * (aw + ag), y, aw, S(40)), Click = () => { autoChoices = false; c.SetAutoInterval(minutes); Rebuild(); } });
                }
                y += S(40) + S(12);
            }

            match = Add(new Item { Kind = Kind.Button, Primary = true, R = new Rectangle(pad, y, inner, S(56)), Click = () => { c.MatchNow(c.S.BlankWhileMeasuring, "flyout"); } });
            y += S(56) + S(12);
            roomTop = y;
            y += 3 * S(LineH) + S(10);
            sep1 = y;
            y += S(12);

            // Presets: four per row. Right-click one to save the current settings to it.
            int perRow = 4, gap = S(6), chipW = (inner - gap * (perRow - 1)) / perRow, chipH = S(42);
            for (int i = 0; i < c.S.Presets.Count; i++)
            {
                var p = c.S.Presets[i];
                if (i > 0 && i % perRow == 0) y += chipH + gap;
                Item chip = null;
                chip = Add(new Item
                {
                    Kind = Kind.Toggle, Text = p.Name, R = new Rectangle(pad + (i % perRow) * (chipW + gap), y, chipW, chipH),
                    Click = () => c.ApplyPreset(p),
                    RightClick = () => ShowMenu(PresetMenu(c, p), PointToScreen(new Point(chip.R.X, chip.R.Bottom)))
                });
            }
            y += chipH + S(16);

            int labelW = S(LabelW), rowH = S(42);
            bright = Add(new Item
            {
                Kind = Kind.Slider, Text = "Brightness", R = new Rectangle(pad, y, inner, rowH), LabelWidth = labelW,
                Min = ColorMath.MinBrightness, Max = ColorMath.MaxBrightness, Step = 1, Wheel = 5, ZoneEnd = 0,
                Format = FormatBrightness,
                Changed = (v, final) => Change(l => { l.Brightness = v; return l; }, false, final)
            });
            y += rowH + S(8);
            warm = Add(new Item
            {
                Kind = Kind.Slider, Text = "Warmth", R = new Rectangle(pad, y, inner, rowH), WarmGradient = true, LabelWidth = labelW,
                Min = 2700, Max = 6500, Step = 50, Wheel = 100,
                Format = v => v.ToString("0") + " K",
                Changed = (v, final) => Change(l => { l.Warmth = v; return l; }, true, final)
            });
            y += rowH + S(8);
            // Left to right: less contrast to more. Segment i is contrast value 2 - i.
            y += S(LineH) + S(4);
            contrast = Add(new Item
            {
                Kind = Kind.Segments, Text = "Contrast", LabelAbove = true, R = new Rectangle(pad, y, inner, rowH),
                Segments = ContrastSegments,
                Pick = i => c.Nudge(l => { l.Contrast = 2 - i; return l; }, false)
            });
            y += rowH + S(14);

            int toggleW = (inner - gap) / 2;
            invert = Add(new Item { Kind = Kind.Toggle, Text = "Invert", R = new Rectangle(pad, y, toggleW, chipH), Click = () => c.SetInvert(!c.Target.Invert) });
            if (c.HdrState.HasValue)
                hdr = Add(new Item { Kind = Kind.Toggle, NoCheck = true, Text = "HDR", R = new Rectangle(pad + toggleW + gap, y, toggleW, chipH), Click = () => c.SetHdr(!c.HdrOn) });
            else hdr = null;
            y += chipH + S(12);
            sep2 = y;
            y += S(12);

            if (!c.Paused && pauseChoices)
            {
                int pw = (inner - 2 * gap) / 3;
                Add(new Item { Kind = Kind.Button, Text = "15 minutes", R = new Rectangle(pad, y, pw, chipH), Click = () => PauseFor(TimeSpan.FromMinutes(15)) });
                Add(new Item { Kind = Kind.Button, Text = "1 hour", R = new Rectangle(pad + pw + gap, y, pw, chipH), Click = () => PauseFor(TimeSpan.FromHours(1)) });
                Add(new Item { Kind = Kind.Button, Text = "Until resumed", R = new Rectangle(pad + 2 * (pw + gap), y, pw, chipH), Click = () => PauseFor(null) });
            }
            else
            {
                Add(new Item { Kind = Kind.Button, Text = c.Paused ? "Resume" : "Pause ▾", R = new Rectangle(pad, y, toggleW, chipH),
                    Click = c.Paused ? (Action)c.Resume : () => { pauseChoices = true; Rebuild(); } });
                Add(new Item { Kind = Kind.Button, Text = "Reset screen", R = new Rectangle(pad + toggleW + gap, y, toggleW, chipH), Click = c.ResetScreen });
            }
            y += chipH + S(14);

            SetSliderTracks();
            ClientSize = new Size(w, y);
            Sync();
        }

        public static readonly string[] ContrastSegments = { "Softer", "Soft", "Normal", "Crisp", "Crisper" };

        public static string FormatBrightness(double v) { return v < 0 ? "Dim " + (-v).ToString("0") : v.ToString("0") + " %"; }

        // The right-click menu of a preset button (the tray's Preset submenu offers the same).
        public static ContextMenuStrip PresetMenu(Controller c, Preset p)
        {
            var m = new ContextMenuStrip();
            m.Items.Add(new ToolStripMenuItem("Apply " + p.Name, null, delegate { c.ApplyPreset(p); }));
            m.Items.Add(new ToolStripMenuItem("Save current settings as " + p.Name, null, delegate { c.SaveToPreset(p); }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(new ToolStripMenuItem("Edit presets…", null, delegate { c.RequestSettings("Presets"); }));
            return m;
        }

        void Settings()
        {
            Close();
            var h = OpenSettings;
            if (h != null) h();
        }

        void PauseFor(TimeSpan? d)
        {
            pauseChoices = false;
            c.Pause(d, false);
        }

        // Copies the controller's state into the controls (not into one being dragged).
        void Sync()
        {
            var look = c.Target;
            autoPill.Text = !c.S.CameraEnabled ? "No camera" : (c.S.AutoEnabled ? "Auto · " + c.AutoMinutes + " min" : "Auto off") + " ▾";
            autoPill.On = c.S.AutoEnabled && c.S.CameraEnabled;
            autoPill.Enabled = c.S.CameraEnabled;
            match.Text = c.Measuring ? "Reading the room…" : "◎  Match room now";
            match.Enabled = !c.Measuring && c.S.CameraEnabled;
            if (!Busy(bright)) bright.Value = look.Brightness;
            if (!Busy(warm)) warm.Value = look.Warmth;
            contrast.Selected = 2 - (int)Math.Round(ColorMath.Clamp(look.Contrast, ColorMath.MinContrast, ColorMath.MaxContrast));
            invert.On = look.Invert;
            if (hdr != null) { bool? on = c.HdrState; hdr.On = on == true; hdr.Text = "HDR: " + (on == true ? "On" : "Off"); }
            foreach (var it in items)
                if (it.Kind == Kind.Toggle && !it.NoCheck && it != invert)
                    it.On = c.ActivePreset != null && it.Text == c.ActivePreset;

            if (c.LastReading == null) roomLine = c.S.CameraEnabled ? "Not read yet" : "Room sensing is off";
            else if (!c.LastReading.Ok) roomLine = c.LastReading.Problem;
            else roomLine = ShortWhere(c.LastWhere) + " · " + Matcher.Show(c.LastRoom ?? 0)
                + ((c.LastRoom ?? 0) >= Matcher.DarkLevel ? " · " + Math.Round(c.LastReading.Kelvin) + " K" : "") // in the dark it's only the screen's colour
                + " · " + Ago(c.LastReadingTime);
            setLine = c.Paused ? "Paused" + (c.PausedUntil.HasValue ? " until " + c.PausedUntil.Value.ToString("HH:mm") : "") + " · screen normal"
                    : (c.ActivePreset != null ? c.ActivePreset + " · " : "") + Controller.Short(look) + (look.Invert ? " · Inverted" : "");
        }

        // "between Lamp and Lit" -> "Lamp–Lit", to fit one line.
        static string ShortWhere(string where)
        {
            if (where == null) return "";
            if (!where.StartsWith("between ")) return where;
            return where.Substring(8).Replace(" and ", "–");
        }

        public static string Ago(DateTime? when)
        {
            if (!when.HasValue) return "";
            double m = (DateTime.Now - when.Value).TotalMinutes;
            return m < 1 ? "just now" : m < 60 ? Math.Floor(m) + " min ago" : when.Value.ToString("HH:mm");
        }

        void OnChanged()
        {
            if (IsDisposed || !IsHandleCreated) return;
            bool pausedNow = c.Paused;
            if (pausedNow != pausedShown) { pausedShown = pausedNow; pauseChoices = false; Rebuild(); return; }
            if (items.Count == 0) return;
            Sync();
            Invalidate();
        }

        void Change(Func<Look, Look> f, bool warmth, bool final)
        {
            if (final) { c.Nudge(f, warmth); return; }
            c.Preview(f(c.Target.Clone()));
        }

        // ------------------------------------------------------------ header: move by dragging

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging < 0) Cursor = Header.Contains(e.Location) ? Cursors.SizeAll : Cursors.Default;
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Header.Contains(e.Location)) ResetPosition();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Header.Contains(e.Location) && e.Clicks == 1)
            {
                // Let Windows move it, as if the header were a title bar.
                // The move loop runs inside SendMessage and returns when the button is released.
                Point before = Location;
                moving = true;
                ReleaseCapture();
                SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); // WM_NCLBUTTONDOWN, HTCAPTION
                moving = false;
                if (Location != before) RememberPosition();
                return;
            }
            base.OnMouseDown(e);
        }

        // ------------------------------------------------------------ painting

        protected override void PaintExtras(Graphics g)
        {
            int pad = S(16);
            using (var border = new Pen(t.Line)) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            // Grip: six dots that say "drag me here".
            using (var dot = new SolidBrush(t.Dim))
                for (int row = 0; row < 3; row++)
                    for (int col = 0; col < 2; col++)
                        g.FillEllipse(dot, pad + col * S(7), S(22) + row * S(7), S(4), S(4));
            int titleX = pad + S(22);
            Draw(g, "GlowDown", title, new Rectangle(titleX, S(12), Header.Right - titleX, S(38)), t.Text, TextFormatFlags.Left);

            int lw = S(66), lh = S(LineH);
            Draw(g, "Room", small, new Rectangle(pad, roomTop, lw, lh), t.Dim, TextFormatFlags.Left);
            Draw(g, roomLine, font, new Rectangle(pad + lw, roomTop, Width - 2 * pad - lw, lh), t.Text, TextFormatFlags.Left);
            Draw(g, "Set", small, new Rectangle(pad, roomTop + lh, lw, lh), t.Dim, TextFormatFlags.Left);
            Draw(g, setLine, font, new Rectangle(pad + lw, roomTop + lh, Width - 2 * pad - lw, lh), t.Text, TextFormatFlags.Left);
            Draw(g, "Auto", small, new Rectangle(pad, roomTop + 2 * lh, lw, lh), t.Dim, TextFormatFlags.Left);
            Draw(g, c.AutoStatus, font, new Rectangle(pad + lw, roomTop + 2 * lh, Width - 2 * pad - lw, lh), t.Text, TextFormatFlags.Left);
            using (var line = new Pen(t.Line))
            {
                g.DrawLine(line, pad, sep1, Width - pad, sep1);
                g.DrawLine(line, pad, sep2, Width - pad, sep2);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            c.Changed -= OnChanged;
            base.OnFormClosed(e);
        }
    }
}
