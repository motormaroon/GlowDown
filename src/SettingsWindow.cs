using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GlowDown
{
    // Settings (docs/ui.md, section 6): tabs on the left, changes apply at once, no OK button.
    sealed class SettingsWindow : Painted
    {
        public static readonly string[] Tabs = { "General", "Presets", "Room sensing", "Learning", "App rules", "Hotkeys", "Schedule", "About" };
        const int Width0 = 940, TabW = 190, MinHeight = 940;

        readonly Controller c;
        readonly Tray tray;
        readonly TextBox nameBox = new TextBox();
        readonly Timer previewTimer = new Timer { Interval = 10000 };
        string tab = "General";
        int selected;                  // preset being edited
        List<string> conflicts;
        Look beforePreview;
        Item pBright, pWarm, rangeMin, rangeMax;

        public SettingsWindow(Controller c, Theme t, Tray tray) : base(t)
        {
            this.c = c;
            this.tray = tray;
            Text = "GlowDown Settings";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Icon = Program.AppIcon;
            nameBox.BorderStyle = BorderStyle.FixedSingle;
            nameBox.Visible = false;
            nameBox.Leave += delegate { CommitName(); };
            nameBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { CommitName(); ActiveControl = null; e.SuppressKeyPress = true; } };
            Controls.Add(nameBox);
            previewTimer.Tick += delegate { EndPreview(); };
            c.Changed += OnChanged;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.TitleBar(this, t);
            UseScaleOf(Handle);
            Rebuild();
        }

        public void ShowTab(string name)
        {
            if (name != null && Array.IndexOf(Tabs, name) >= 0) tab = name;
            if (IsHandleCreated) Rebuild();
        }

        // Paints one tab into an image without showing the window (--render).
        public Bitmap SnapshotTab(string name, float atScale)
        {
            tab = name;
            return Snapshot(atScale);
        }

        void OnChanged()
        {
            if (IsDisposed || !IsHandleCreated || dragging >= 0) return;
            if (tab == "Learning" || tab == "Room sensing" || tab == "About") Rebuild();
            else if (tab == "Presets") SyncPreset();
        }

        // ------------------------------------------------------------ layout

        int x0, cw, y;

        protected override void Build()
        {
            int pad = S(20), w = S(Width0);
            x0 = pad + S(TabW) + S(28);
            cw = w - x0 - S(28);
            y = S(22);
            nameBox.Visible = false;
            appBox.Visible = false;

            int ty = S(20);
            foreach (string name in Tabs)
            {
                string n = name;
                Add(new Item { Kind = Kind.Row, Text = name, On = tab == name, R = new Rectangle(pad, ty, S(TabW), S(46)), Click = () => { CommitName(); CommitApp(); capturing = null; tab = n; focus = -1; Rebuild(); } });
                ty += S(50);
            }

            Add(new Item { Kind = Kind.Label, Heading = true, Text = tab, R = new Rectangle(x0, y, cw, S(34)) });
            y += S(46);
            switch (tab)
            {
                case "General": BuildGeneral(); break;
                case "Presets": BuildPresets(); break;
                case "Room sensing": BuildRoom(); break;
                case "Learning": BuildLearning(); break;
                case "App rules": BuildRules(); break;
                case "Hotkeys": BuildHotkeys(); break;
                case "Schedule": BuildSchedule(); break;
                case "About": BuildAbout(); break;
            }
            SetSliderTracks();
            ClientSize = new Size(w, Math.Max(tab == "About" ? 0 : S(MinHeight), Math.Max(y, ty) + S(24)));
        }

        Item Check(string text, bool on, Action<bool> set)
        {
            Item it = null;
            int h = TextHeight(text, font, cw - S(40));
            it = Add(new Item { Kind = Kind.Check, Text = text, On = on, Wrap = true, R = new Rectangle(x0, y, cw, Math.Max(S(34), h + S(6))), Click = () => set(it.On) });
            y += it.R.Height + S(8);
            return it;
        }

        Item Choice(string label, string[] options, int selectedIndex, Action<int> pick)
        {
            y += S(LineH) + S(4);
            var it = Add(new Item { Kind = Kind.Segments, Text = label, LabelAbove = true, Segments = options, Selected = selectedIndex, R = new Rectangle(x0, y, cw, S(42)), Pick = pick });
            y += S(42) + S(16);
            return it;
        }

        void Gap(int h) { y += S(h); }

        void Note(string text) { y = Paragraph(text, x0, y, cw, true) + S(12); }

        void Section(string text)
        {
            Gap(6);
            Add(new Item { Kind = Kind.Label, Heading = true, Text = text, R = new Rectangle(x0, y, cw, S(30)) });
            y += S(36);
        }

        // ------------------------------------------------------------ General

        void BuildGeneral()
        {
            Check(Startup.PointsElsewhere ? "Start with Windows (the entry now starts a copy in another folder; tick to use this one)" : "Start with Windows",
                Startup.IsOn && !Startup.PointsElsewhere, on => { Startup.Set(on); Rebuild(); });
            string[] themes = { "System", "Dark", "Light" };
            Choice("Theme", themes, Math.Max(0, Array.IndexOf(themes, c.S.Theme)), i =>
            {
                c.S.Theme = themes[i];
                c.SettingsChanged();
                tray.ThemeChanged();
                SetTheme(Theme.Resolve(c.S.Theme));
            });
            Check("Show what changed on screen (matches, presets)", c.S.ShowNotes, on => { c.S.ShowNotes = on; c.SettingsChanged(); });
            Note("Problems, and the \"Learned … Undo\" note, always show.");

            string[] starts = { "Normal", "Last", "Match" };
            Choice("When GlowDown starts", new[] { "Normal screen", "Last settings", "Match the room" }, Math.Max(0, Array.IndexOf(starts, c.S.StartupAction)),
                i => { c.S.StartupAction = starts[i]; c.SettingsChanged(); });
            Check("On exit, put back the brightness and HDR from before GlowDown started", c.S.RestoreOnExit, on => { c.S.RestoreOnExit = on; c.SettingsChanged(); });
            Note("Either way, exiting removes GlowDown's colour filter with a short fade, and the screen never jumps from very dark to bright.");

            Section("Full screen and idle");
            Check("Pause warmth, contrast and invert while an app is full screen (videos, games)", c.S.FullScreenPause, on => { c.S.FullScreenPause = on; c.RulesChanged(); });
            Check("Idle dim (OLED care): fade to a low level when there's no input, and come back at the next input", c.S.IdleDim, on => { c.S.IdleDim = on; c.SettingsChanged(); Rebuild(); });
            if (c.S.IdleDim)
            {
                // Side by side, so General fits a 1080p-class screen.
                int[] mins = { 2, 5, 10, 15 };
                int[] levels = { -30, -15, 0, 10 };
                int half = (cw - S(24)) / 2;
                y += S(LineH) + S(4);
                Add(new Item { Kind = Kind.Segments, Text = "After no input for", LabelAbove = true, Segments = new[] { "2", "5", "10", "15 min" },
                    Selected = Math.Max(0, Array.IndexOf(mins, c.S.IdleDimMinutes)), R = new Rectangle(x0, y, half, S(42)),
                    Pick = i => { c.S.IdleDimMinutes = mins[i]; c.SettingsChanged(); } });
                Add(new Item { Kind = Kind.Segments, Text = "Dim to", LabelAbove = true, Segments = new[] { "Dim 30", "Dim 15", "0 %", "10 %" },
                    Selected = Math.Max(0, Array.IndexOf(levels, c.S.IdleDimLevel)), R = new Rectangle(x0 + half + S(24), y, half, S(42)),
                    Pick = i => { c.S.IdleDimLevel = levels[i]; c.SettingsChanged(); } });
                y += S(42) + S(16);
                Note("Not while an app is full screen or asks to keep the display on (a playing video, a presentation).");
            }

            Section("Conflicts");
            if (conflicts == null) conflicts = Conflicts.Find();
            if (conflicts.Count == 0) y = Paragraph("None found: no Night light, Windows colour filters or Magnifier.", x0, y, cw, false) + S(10);
            foreach (string s in conflicts) y = Paragraph("• " + s, x0, y, cw, false) + S(8);
            Add(new Item { Kind = Kind.Button, Text = "Check again", R = new Rectangle(x0, y, S(170), S(42)), Click = () => { conflicts = null; Rebuild(); } });
            y += S(42) + S(10);
        }

        // ------------------------------------------------------------ About

        void BuildAbout()
        {
            y = Paragraph("GlowDown " + Program.Version + (Program.Portable ? " (portable: settings in GlowDown.ini next to the program)" : " (installed: settings in the registry)") + ".", x0, y, cw, false) + S(6);
            Note("Makes the screen easier on the eyes in a dark room. MIT License.");

            Section("Updates");
            y = Paragraph(c.UpdateStatus ?? ("Version " + Program.Version + (c.S.LastUpdateCheck == DateTime.MinValue ? "." : ". Last checked " + c.S.LastUpdateCheck.ToString("d MMM, HH:mm") + ".")), x0, y, cw, false) + S(10);
            Add(new Item { Kind = Kind.Button, Text = "Check for updates", Enabled = !c.UpdateBusy, R = new Rectangle(x0, y, S(230), S(42)), Click = () => c.CheckForUpdates(true) });
            if (Updates.IsNewer(c.LatestRelease))
                Add(new Item { Kind = Kind.Button, Primary = true, Enabled = !c.UpdateBusy, R = new Rectangle(x0 + S(242), y, S(300), S(42)),
                    Text = Program.Portable ? "Open the download page" : "Update to " + c.LatestRelease.Version, Click = () => c.InstallUpdate() });
            y += S(42) + S(14);
            Check("Check once a week", c.S.UpdateWeekly, on => { c.S.UpdateWeekly = on; c.SettingsChanged(); });
            Note("GlowDown only goes online for this: a request to GitHub for the latest release. " + (Program.Portable
                ? "This copy is portable, so updating opens the download page."
                : "Updating downloads the installer, checks it against the release's checksums, and restarts GlowDown."));


            Section("Privacy");
            Note("The camera is used for a few seconds per reading; only two numbers are kept (how bright, what colour). No picture is saved or sent. "
                + "The screen sample is the whole screen shrunk to 32 \u00D7 20 pixels, averaged to one number in memory and discarded. "
                + "The log holds times, readings and settings, and the app name when one of your app rules starts.");
            Add(new Item { Kind = Kind.Button, Text = "GitHub project", R = new Rectangle(x0, y, S(180), S(42)), Click = () => Updates.OpenPage(Updates.ProjectUrl) });
            Add(new Item { Kind = Kind.Button, Text = "Releases", R = new Rectangle(x0 + S(192), y, S(170), S(42)), Click = () => Updates.OpenPage(Updates.PageUrl) });
            Add(new Item { Kind = Kind.Button, Text = "Open the log", R = new Rectangle(x0 + S(374), y, S(180), S(42)), Click = () => Updates.OpenPage(Log.Path) });
            y += S(52);
        }

        // ------------------------------------------------------------ Presets

        Preset Sel { get { return c.S.Presets[Math.Max(0, Math.Min(selected, c.S.Presets.Count - 1))]; } }

        void BuildPresets()
        {
            int listW = S(250), gap = S(24), ex = x0 + listW + gap, ew = cw - listW - gap;
            int ly = y;
            for (int i = 0; i < c.S.Presets.Count; i++)
            {
                var p = c.S.Presets[i];
                int idx = i;
                string tag = p.Role == Role.None ? "" : "room " + Matcher.Show(p.Room);
                Add(new Item { Kind = Kind.Row, On = idx == selected, Cells = new[] { p.Name, tag }, CellWidths = new[] { 0.42f, 0.58f },
                    R = new Rectangle(x0, ly, listW, S(42)), Click = () => { CommitName(); selected = idx; Rebuild(); } });
                ly += S(44);
            }
            ly += S(10);
            int bw = (listW - S(8)) / 2;
            var sel = Sel;
            Add(new Item { Kind = Kind.Button, Text = "+ New", R = new Rectangle(x0, ly, bw, S(40)), Click = () => AddPreset(false) });
            Add(new Item { Kind = Kind.Button, Text = "Duplicate", R = new Rectangle(x0 + bw + S(8), ly, bw, S(40)), Click = () => AddPreset(true) });
            ly += S(46);
            Add(new Item { Kind = Kind.Button, Text = "Delete", Enabled = sel.Role == Role.None, R = new Rectangle(x0, ly, bw, S(40)), Click = DeletePreset });
            int sw = (bw - S(8)) / 2;
            Add(new Item { Kind = Kind.Button, Text = "↑", Enabled = selected > 0, R = new Rectangle(x0 + bw + S(8), ly, sw, S(40)), Click = () => MovePreset(-1) });
            Add(new Item { Kind = Kind.Button, Text = "↓", Enabled = selected < c.S.Presets.Count - 1, R = new Rectangle(x0 + bw + S(16) + sw, ly, sw, S(40)), Click = () => MovePreset(1) });
            ly += S(46);

            // Editor on the right.
            int saveX0 = x0, saveCw = cw;
            x0 = ex; cw = ew;
            Add(new Item { Kind = Kind.Label, Text = "Name", R = new Rectangle(x0, y, S(90), S(38)) });
            nameBox.Font = font;
            nameBox.BackColor = t.Selected;
            nameBox.ForeColor = t.Text;
            nameBox.Bounds = new Rectangle(x0 + S(100), y + S(2), cw - S(100), S(34));
            if (!nameBox.Focused) nameBox.Text = sel.Name;
            nameBox.Visible = true;
            y += S(48);
            if (sel.Role != Role.None)
            {
                y = Paragraph("Room reference point · room reading " + Matcher.Show(sel.Room) + (sel.RecordedHdr ? " (recorded with HDR on)" : "")
                    + ". Teach GlowDown measures it; matching blends between Dark, Lamp and Lit.", x0, y, cw, true) + S(12);
            }

            int rowH = S(42), lw = S(120);
            var look = sel.Look;
            pBright = Add(new Item
            {
                Kind = Kind.Slider, Text = "Brightness", R = new Rectangle(x0, y, cw, rowH), LabelWidth = lw,
                Min = ColorMath.MinBrightness, Max = ColorMath.MaxBrightness, Step = 1, Wheel = 5, ZoneEnd = 0, Value = look.Brightness,
                Format = Flyout.FormatBrightness, Changed = (v, final) => { Sel.Look.Brightness = v; if (final) Saved(); }
            });
            y += rowH + S(6);
            bool follows = look.Warmth <= 0;
            if (sel.Role != Role.Dark)
            {
                Check("Warmth follows the room's light colour", follows, on =>
                {
                    Sel.Look.Warmth = on ? 0 : Math.Round(Matcher.Warmth(c.S, new Look(), c.LastRoom ?? Sel.Room, c.LastReading != null ? c.LastReading.Kelvin : 0) / 50) * 50;
                    Saved();
                    Rebuild();
                });
            }
            pWarm = Add(new Item
            {
                Kind = Kind.Slider, Text = "Warmth", R = new Rectangle(x0, y, cw, rowH), WarmGradient = true, LabelWidth = lw, Enabled = !follows || sel.Role == Role.Dark,
                Min = 2700, Max = 6500, Step = 50, Wheel = 100, Value = follows ? 6500 : look.Warmth,
                Format = v => Sel.Look.Warmth <= 0 && Sel.Role != Role.Dark ? "room" : v.ToString("0") + " K",
                Changed = (v, final) => { Sel.Look.Warmth = v; if (final) Saved(); }
            });
            y += rowH + S(6);
            Choice("Contrast", Flyout.ContrastSegments, 2 - (int)Math.Round(ColorMath.Clamp(look.Contrast, -2, 2)), i => { Sel.Look.Contrast = 2 - i; Saved(); });
            if (sel.Role == Role.None)
                Check("Invert (dark pages become light, light pages dark)", look.Invert, on => { Sel.Look.Invert = on; Saved(); });
            Choice("HDR when applied", new[] { "Leave as is", "Off", "On" }, sel.HdrAction + 1, i => { Sel.HdrAction = i - 1; Saved(); });

            Add(new Item { Kind = Kind.Button, Text = previewTimer.Enabled ? "Previewing…" : "Preview for 10 s", R = new Rectangle(x0, y, S(200), S(42)), Click = Preview });
            Add(new Item { Kind = Kind.Button, Text = "Apply now", R = new Rectangle(x0 + S(210), y, S(160), S(42)), Click = () => c.ApplyPreset(Sel) });
            y += S(52);
            Note("Tip: right-click a preset button in the flyout to save what's on screen to it.");
            y = Math.Max(y, ly);
            x0 = saveX0; cw = saveCw;
            BuildWarmthRange();
        }

        void SyncPreset()
        {
            if (pBright == null || Busy(pBright) || Busy(pWarm)) return;
            pBright.Value = Sel.Look.Brightness;
            if (Sel.Look.Warmth > 0) pWarm.Value = Sel.Look.Warmth;
            Invalidate();
        }

        void Saved() { c.SettingsChanged(); Invalidate(); }

        void CommitName()
        {
            if (!nameBox.Visible || c.S.Presets.Count == 0) return;
            string n = nameBox.Text.Trim();
            if (n.Length == 0 || n == Sel.Name) { nameBox.Text = Sel.Name; return; }
            foreach (var p in c.S.Presets) if (p != Sel && string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase)) { nameBox.Text = Sel.Name; return; }
            Sel.Name = n.Length > 24 ? n.Substring(0, 24) : n;
            c.SettingsChanged();
            Rebuild();
        }

        void AddPreset(bool copy)
        {
            CommitName();
            var p = new Preset { Name = UniqueName(copy ? Sel.Name : "Preset"), Role = Role.None,
                Look = copy ? Sel.Look.Clone() : c.Target.Clone(), HdrAction = copy ? Sel.HdrAction : -1 };
            if (p.Look.Warmth <= 0) p.Look.Warmth = c.Target.Warmth;
            c.S.Presets.Insert(selected + 1, p);
            selected++;
            c.SettingsChanged();
            Rebuild();
        }

        string UniqueName(string stem)
        {
            for (int i = 2; ; i++)
            {
                string n = stem + " " + i;
                if (!c.S.Presets.Exists(p => string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase))) return n;
            }
        }

        void DeletePreset()
        {
            if (Sel.Role != Role.None) return;
            c.S.Presets.RemoveAt(selected);
            selected = Math.Max(0, selected - 1);
            c.SettingsChanged();
            Rebuild();
        }

        void MovePreset(int d)
        {
            int j = selected + d;
            if (j < 0 || j >= c.S.Presets.Count) return;
            var p = c.S.Presets[selected];
            c.S.Presets[selected] = c.S.Presets[j];
            c.S.Presets[j] = p;
            selected = j;
            c.SettingsChanged();
            Rebuild();
        }

        void Preview()
        {
            if (!previewTimer.Enabled) beforePreview = c.Target.Clone();
            var l = Sel.Look.Clone();
            if (l.Warmth <= 0) l.Warmth = Matcher.Warmth(c.S, l, c.LastRoom ?? Sel.Room, c.LastReading != null ? c.LastReading.Kelvin : 0);
            c.Preview(l);
            previewTimer.Stop();
            previewTimer.Start();
            Rebuild();
        }

        void EndPreview()
        {
            previewTimer.Stop();
            if (beforePreview != null) c.Reshow();
            beforePreview = null;
            if (!IsDisposed) Rebuild();
        }

        // ------------------------------------------------------------ Room sensing

        void BuildRoom()
        {
            Check("Use the camera to sense room light", c.S.CameraEnabled, on => { c.S.CameraEnabled = on; c.SettingsChanged(); Rebuild(); });
            Note("Only numbers are kept (how bright, what colour). No picture is saved or sent anywhere. The camera light comes on for a few seconds per reading.");
            if (!c.S.CameraEnabled) return;

            Section("Auto");
            int[] mains = { 0, 5, 10, 15, 30, 60 };
            int mi = !c.S.AutoEnabled ? 0 : Math.Max(1, Array.IndexOf(mains, c.S.AutoMinutesMains));
            Choice("Read the room every (on mains power)", new[] { "Off", "5 min", "10 min", "15 min", "30 min", "60 min" }, mi,
                i => { c.SetAutoInterval(mains[i]); Rebuild(); });
            Check("Also when I come back after being away", c.S.AutoOnReturn, on => { c.S.AutoOnReturn = on; c.SettingsChanged(); });
            Check("Also after waking or unlocking", c.S.AutoOnWake, on => { c.S.AutoOnWake = on; c.SettingsChanged(); });
            {
                int[] battery = { 15, 30, 60 };
                int[] away = { 3, 5, 10, 15 };
                int half = (cw - S(24)) / 2;
                y += S(LineH) + S(4);
                Add(new Item { Kind = Kind.Segments, Text = "On battery, at most every", LabelAbove = true, Segments = new[] { "15", "30", "60 min" },
                    Selected = Math.Max(0, Array.IndexOf(battery, c.S.AutoMinutesBattery)), R = new Rectangle(x0, y, half, S(42)),
                    Pick = i => { c.S.AutoMinutesBattery = battery[i]; c.SettingsChanged(); } });
                Add(new Item { Kind = Kind.Segments, Text = "Away means no input for", LabelAbove = true, Segments = new[] { "3", "5", "10", "15 min" },
                    Selected = Math.Max(0, Array.IndexOf(away, c.S.AwayMinutes)), R = new Rectangle(x0 + half + S(24), y, half, S(42)),
                    Pick = i => { c.S.AwayMinutes = away[i]; c.SettingsChanged(); } });
                y += S(42) + S(16);
            }
            Note("Auto never blacks out the screen, and skips a reading when another app is using the camera. A change you make by hand is kept until the room changes level.");

            Check("Match room now blacks out the screen while it reads (more accurate: removes the screen's own light)", c.S.BlankWhileMeasuring, on => { c.S.BlankWhileMeasuring = on; c.SettingsChanged(); });

            Section("What's on screen");
            Check("Take a tiny brightness sample of the screen (kept in memory only)", c.S.ScreenSample, on => { c.S.ScreenSample = on; c.SettingsChanged(); Rebuild(); });
            if (c.S.ScreenSample)
                Check("Tame white pages: in the dark, soften a mostly white screen", c.S.TameWhitePages, on => { c.S.TameWhitePages = on; c.SettingsChanged(); });
            Note("The sample is the whole screen shrunk to 32 × 20 pixels, averaged to one number and discarded. It tells Auto how much light the screen is giving off, and in the dark it notices white pages."
                + (c.ContentBrightness.HasValue ? " Now: " + Math.Round(c.ContentBrightness.Value * 100) + " % bright" + (c.WhiteTamed ? ", softened." : ".") : ""));

        }

        void BuildWarmthRange()
        {
            Section("Warmth that follows the room");
            int rowH = S(42), lw = S(140);
            rangeMin = Add(new Item
            {
                Kind = Kind.Slider, Text = "Warmest", R = new Rectangle(x0, y, cw, rowH), WarmGradient = true, LabelWidth = lw,
                Min = 2700, Max = 5000, Step = 100, Wheel = 100, Value = c.S.WarmthMin, Format = v => v.ToString("0") + " K",
                Changed = (v, final) => { if (final) { c.S.WarmthMin = (int)v; if (c.S.WarmthMax < v + 500) c.S.WarmthMax = (int)v + 500; c.SettingsChanged(); Rebuild(); } }
            });
            y += rowH + S(6);
            rangeMax = Add(new Item
            {
                Kind = Kind.Slider, Text = "Coolest", R = new Rectangle(x0, y, cw, rowH), WarmGradient = true, LabelWidth = lw,
                Min = 4000, Max = 6500, Step = 100, Wheel = 100, Value = c.S.WarmthMax, Format = v => v.ToString("0") + " K",
                Changed = (v, final) => { if (final) { c.S.WarmthMax = (int)v; if (c.S.WarmthMin > v - 500) c.S.WarmthMin = (int)v - 500; c.SettingsChanged(); Rebuild(); } }
            });
            y += rowH + S(6);
            Note("When a preset's warmth follows the room, GlowDown matches the light's colour within this range. In the dark it uses the Dark preset's warmth.");
        }

        // ------------------------------------------------------------ Learning

        void BuildLearning()
        {
            y = Paragraph("GlowDown matches the room by blending between these points. Dark, Lamp and Lit come from Teach GlowDown (or the defaults); the others were learned from changes you made within 2 minutes of a match.", x0, y, cw, false) + S(14);

            var widths = new[] { 0.16f, 0.2f, 0.2f, 0.18f, 0.26f };
            Add(new Item { Kind = Kind.Row, Heading = true, Cells = new[] { "Room", "Brightness", "Warmth", "Contrast", "From" }, CellWidths = widths, R = new Rectangle(x0, y, cw, S(34)) });
            y += S(36);
            var rows = new List<KeyValuePair<double, string[]>>();
            foreach (var p in c.S.Presets)
                if (p.Role != Role.None)
                    rows.Add(new KeyValuePair<double, string[]>(p.Room, Cells(p.Room, p.Look, p.Name + (p.RecordedHdr ? " (HDR)" : ""))));
            foreach (var l in c.S.Learned)
                rows.Add(new KeyValuePair<double, string[]>(l.Room, Cells(l.Room, l.Look, "Learned " + new DateTime(l.Stamp, DateTimeKind.Utc).ToLocalTime().ToString("d MMM") + (l.Hdr ? " (HDR)" : ""))));
            rows.Sort((a, b) => a.Key.CompareTo(b.Key));
            foreach (var r in rows)
            {
                Add(new Item { Kind = Kind.Row, Cells = r.Value, CellWidths = widths, R = new Rectangle(x0, y, cw, S(34)) });
                y += S(36);
            }
            y += S(14);

            int bw = S(220), gap = S(10);
            Add(new Item { Kind = Kind.Button, Primary = true, Text = "Teach GlowDown…", Enabled = c.S.CameraEnabled && !c.Measuring,
                R = new Rectangle(x0, y, bw, S(44)), Click = tray.OpenTeach });
            Add(new Item { Kind = Kind.Button, Text = "Forget learned levels", Enabled = c.S.Learned.Count > 0,
                R = new Rectangle(x0 + bw + gap, y, bw, S(44)), Click = c.ForgetNudges });
            Add(new Item { Kind = Kind.Button, Text = "Reset to defaults", R = new Rectangle(x0 + 2 * (bw + gap), y, S(190), S(44)), Click = ConfirmReset });
            y += S(44) + S(20);

            Section("Last 24 hours");
            Add(new Item { Kind = Kind.Custom, R = new Rectangle(x0, y, cw, S(170)), Draw = DrawHistory });
            y += S(170) + S(8);
            string room = c.LastReading == null ? "not read yet" : !c.LastReading.Ok ? c.LastReading.Problem
                : Matcher.Show(c.LastRoom ?? 0) + (c.LastReading.Blanked ? " (screen blacked out)" : "") + " · " + Flyout.Ago(c.LastReadingTime);
            Note("\u25CF Auto   \u25CB Match room now   \u00D7 no reading. Now: " + room + ". Screen's own light at 100 %: " + c.S.ScreenLightAt100.ToString("0.0") + (c.S.ScreenLightTaught ? " (measured)." : " (default until Teach measures it)."));
        }

        void DrawHistory(Graphics g, Rectangle r) { HistoryChart.Draw(g, r, t, font, small, scale, c.S.Presets, c.S.History, DateTime.UtcNow); }

        // ------------------------------------------------------------ App rules

        int selectedRule;
        readonly TextBox appBox = new TextBox();
        bool appBoxReady;

        void BuildRules()
        {
            Note("While an app is in front (or full screen), GlowDown does what its rule says, and undoes it when you leave. A rule starts after 3 s and ends 3 s after you leave, so Alt+Tab doesn't flip the screen back and forth.");
            var widths = new[] { 0.36f, 0.34f, 0.30f };
            Add(new Item { Kind = Kind.Row, Heading = true, Cells = new[] { "App", "Action", "While" }, CellWidths = widths, R = new Rectangle(x0, y, cw, S(38)) });
            y += S(40);
            var rules = c.S.Rules;
            if (selectedRule >= rules.Count) selectedRule = rules.Count - 1;
            for (int i = 0; i < rules.Count; i++)
            {
                int idx = i;
                var r = rules[i];
                Add(new Item { Kind = Kind.Row, On = i == selectedRule, Cells = new[] { r.App, Controller.RuleActionText(r.Action), r.FullScreenOnly ? "Full screen" : "In front" },
                    CellWidths = widths, R = new Rectangle(x0, y, cw, S(40)), Click = () => { CommitApp(); selectedRule = idx; Rebuild(); } });
                y += S(42);
            }
            if (rules.Count == 0) { y = Paragraph("No rules yet.", x0, y + S(4), cw, true) + S(8); }
            y += S(10);

            Item pick = null;
            pick = Add(new Item { Kind = Kind.Button, Text = "+ Add a running app ▾", R = new Rectangle(x0, y, S(260), S(42)),
                Click = () => ShowMenu(RunningAppsMenu(), PointToScreen(new Point(pick.R.X, pick.R.Bottom))) });
            Add(new Item { Kind = Kind.Button, Text = "+ Type a name", R = new Rectangle(x0 + S(270), y, S(180), S(42)), Click = () => AddRule("") });
            Add(new Item { Kind = Kind.Button, Text = "Delete", Enabled = selectedRule >= 0 && rules.Count > 0, R = new Rectangle(x0 + S(460), y, S(130), S(42)),
                Click = () => { if (selectedRule >= 0 && selectedRule < rules.Count) { rules.RemoveAt(selectedRule); selectedRule--; c.RulesChanged(); Rebuild(); } } });
            y += S(58);

            if (selectedRule < 0 || selectedRule >= rules.Count) { appBox.Visible = false; return; }
            var sel = rules[selectedRule];
            Section("Selected rule");
            Add(new Item { Kind = Kind.Label, Text = "App", R = new Rectangle(x0, y, S(120), S(38)) });
            if (!appBoxReady)
            {
                appBoxReady = true;
                appBox.BorderStyle = BorderStyle.FixedSingle;
                appBox.Leave += delegate { CommitApp(); };
                appBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { CommitApp(); ActiveControl = null; e.SuppressKeyPress = true; } };
                Controls.Add(appBox);
            }
            appBox.Font = font; appBox.BackColor = t.Selected; appBox.ForeColor = t.Text;
            appBox.Bounds = new Rectangle(x0 + S(130), y + S(2), S(300), S(34));
            if (!appBox.Focused) appBox.Text = sel.App;
            appBox.Visible = true;
            Add(new Item { Kind = Kind.Label, Dim = true, Text = "process name, without .exe", R = new Rectangle(x0 + S(442), y, cw - S(442), S(38)) });
            y += S(50);

            var actions = new List<string> { "Invert", "Normal", "HdrOn", "HdrOff" };
            foreach (var p in c.S.Presets) actions.Add("Preset:" + p.Name);
            Item act = null;
            act = Add(new Item { Kind = Kind.Button, Text = "Action: " + Controller.RuleActionText(sel.Action) + "  ▾", R = new Rectangle(x0, y, S(320), S(42)),
                Click = () =>
                {
                    var m = new ContextMenuStrip();
                    foreach (string a in actions)
                    {
                        string aa = a;
                        var item = new ToolStripMenuItem(Controller.RuleActionText(a) + (a.StartsWith("Preset:") ? " (preset)" : "")) { Checked = sel.Action == a };
                        item.Click += delegate { sel.Action = aa; c.RulesChanged(); Rebuild(); };
                        m.Items.Add(item);
                    }
                    ShowMenu(m, PointToScreen(new Point(act.R.X, act.R.Bottom)));
                } });
            y += S(54);
            Choice("While", new[] { "In front", "Full screen only" }, sel.FullScreenOnly ? 1 : 0, i => { sel.FullScreenOnly = i == 1; c.RulesChanged(); Rebuild(); });
            string now = c.ActiveRuleText;
            Note("HDR rules put HDR back as it was when the rule ends. " + (now != null ? "Active now: " + now + "." : ""));
        }

        void CommitApp()
        {
            if (!appBox.Visible || selectedRule < 0 || selectedRule >= c.S.Rules.Count) return;
            string n = appBox.Text.Trim();
            if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
            if (n.Length == 0 || n == c.S.Rules[selectedRule].App) { appBox.Text = c.S.Rules[selectedRule].App; return; }
            c.S.Rules[selectedRule].App = n;
            c.RulesChanged();
            Rebuild();
        }

        void AddRule(string app)
        {
            CommitApp();
            c.S.Rules.Add(new AppRule { App = app.Length > 0 ? app : "app", Action = "Invert" });
            selectedRule = c.S.Rules.Count - 1;
            c.RulesChanged();
            Rebuild();
            if (app.Length == 0) { appBox.Focus(); appBox.SelectAll(); }
        }

        // Apps with a visible window now (process names only).
        ContextMenuStrip RunningAppsMenu()
        {
            var m = new ContextMenuStrip();
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            int own = System.Diagnostics.Process.GetCurrentProcess().Id;
            foreach (var p in System.Diagnostics.Process.GetProcesses())
            {
                try { if (p.Id != own && p.MainWindowHandle != IntPtr.Zero && p.MainWindowTitle.Length > 0) names.Add(p.ProcessName); }
                catch (Exception) { }
                finally { p.Dispose(); }
            }
            foreach (string n in names)
            {
                string nn = n;
                m.Items.Add(new ToolStripMenuItem(n, null, delegate { AddRule(nn); }));
            }
            if (names.Count == 0) m.Items.Add(new ToolStripMenuItem("No app windows found") { Enabled = false });
            return m;
        }

        // ------------------------------------------------------------ Hotkeys

        string capturing;   // the action waiting for its new keys

        void BuildHotkeys()
        {
            Note("Click a shortcut, then press the new keys (with Ctrl or Alt). Backspace clears it, Esc cancels. ⚠ means another program already uses those keys. The panic key always works: it pauses GlowDown at once and returns the screen to normal, from anywhere.");
            int lw = S(260);
            foreach (string a in Settings.HotkeyActions)
            {
                string action = a, keys;
                c.S.Hotkeys.TryGetValue(a, out keys);
                bool taken = c.HotkeyConflicts.Contains(a);
                Add(new Item { Kind = Kind.Label, Text = Hotkeys.Labels[a], R = new Rectangle(x0, y, lw, S(42)) });
                Add(new Item { Kind = Kind.Button, On = capturing == a, Primary = capturing == a,
                    Text = capturing == a ? "Press keys…" : (string.IsNullOrEmpty(keys) ? "none" : (taken ? "⚠ " : "") + keys),
                    R = new Rectangle(x0 + lw, y, S(320), S(42)), Click = () => { capturing = capturing == action ? null : action; Rebuild(); } });
                y += S(48);
            }
            Add(new Item { Kind = Kind.Label, Text = "Panic: pause until resumed", R = new Rectangle(x0, y, lw, S(42)) });
            Add(new Item { Kind = Kind.Label, Text = Hotkeys.Panic + "  (fixed)", R = new Rectangle(x0 + lw + S(14), y, S(420), S(42)) });
            y += S(54);
            Add(new Item { Kind = Kind.Button, Text = "Restore defaults", R = new Rectangle(x0, y, S(200), S(42)),
                Click = () => { foreach (var kv in Settings.DefaultHotkeys()) c.S.Hotkeys[kv.Key] = kv.Value; c.SetHotkey("Match", c.S.Hotkeys["Match"]); capturing = null; Rebuild(); } });
            y += S(52);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetKeyState(int vk);

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (capturing != null)
            {
                Keys k = keyData & Keys.KeyCode;
                if (k == Keys.Escape && (keyData & Keys.Modifiers) == 0) { capturing = null; Rebuild(); return true; }
                if (k == Keys.Back && (keyData & Keys.Modifiers) == 0) { c.SetHotkey(capturing, ""); capturing = null; Rebuild(); return true; }
                bool win = (GetKeyState(0x5B) & 0x8000) != 0 || (GetKeyState(0x5C) & 0x8000) != 0;
                string text = Hotkeys.Format(keyData, win);
                if (text == null) return true; // a modifier alone, or no Ctrl/Alt yet: keep waiting
                if (text == Hotkeys.Panic) return true;
                foreach (var kv in new List<KeyValuePair<string, string>>(c.S.Hotkeys))
                    if (kv.Key != capturing && string.Equals(kv.Value, text, StringComparison.OrdinalIgnoreCase)) c.S.Hotkeys[kv.Key] = ""; // one action per combination
                c.SetHotkey(capturing, text);
                capturing = null;
                Rebuild();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ------------------------------------------------------------ Schedule

        void BuildSchedule()
        {
            Check("Use a schedule", c.S.ScheduleEnabled, on => { c.S.ScheduleEnabled = on; c.ScheduleChanged(); Rebuild(); });
            Note(c.S.CameraEnabled
                ? "Room sensing is on, so the schedule is ignored: the room decides, not the clock. It's for use without the camera."
                : "From each time, GlowDown applies that preset once; a change you make by hand stays until the next time.");
            var list = c.S.Schedule;
            list.Sort((a, b) => a.Minutes.CompareTo(b.Minutes));
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                int idx = i;
                Add(new Item { Kind = Kind.Label, Text = "From", R = new Rectangle(x0, y, S(70), S(42)) });
                Add(new Item { Kind = Kind.Button, Text = "−", R = new Rectangle(x0 + S(70), y, S(42), S(42)), Click = () => { e.Minutes = (e.Minutes + 1440 - 30) % 1440; c.ScheduleChanged(); Rebuild(); } });
                Add(new Item { Kind = Kind.Label, Text = (e.Minutes / 60).ToString("00") + ":" + (e.Minutes % 60).ToString("00"), R = new Rectangle(x0 + S(126), y, S(80), S(42)) });
                Add(new Item { Kind = Kind.Button, Text = "+", R = new Rectangle(x0 + S(200), y, S(42), S(42)), Click = () => { e.Minutes = (e.Minutes + 30) % 1440; c.ScheduleChanged(); Rebuild(); } });
                Item pb = null;
                pb = Add(new Item { Kind = Kind.Button, Text = (e.Preset.Length > 0 ? e.Preset : "choose") + "  ▾", R = new Rectangle(x0 + S(260), y, S(220), S(42)),
                    Click = () =>
                    {
                        var m = new ContextMenuStrip();
                        foreach (var p in c.S.Presets)
                        {
                            string n = p.Name;
                            m.Items.Add(new ToolStripMenuItem(n, null, delegate { e.Preset = n; c.ScheduleChanged(); Rebuild(); }) { Checked = e.Preset == n });
                        }
                        ShowMenu(m, PointToScreen(new Point(pb.R.X, pb.R.Bottom)));
                    } });
                Add(new Item { Kind = Kind.Button, Text = "Delete", R = new Rectangle(x0 + S(492), y, S(120), S(42)), Click = () => { list.RemoveAt(idx); c.ScheduleChanged(); Rebuild(); } });
                y += S(50);
            }
            Add(new Item { Kind = Kind.Button, Text = "+ Add a time", R = new Rectangle(x0, y + S(6), S(180), S(42)),
                Click = () =>
                {
                    int m = list.Count == 0 ? 7 * 60 : (list[list.Count - 1].Minutes + 120) % 1440;
                    list.Add(new ScheduleEntry { Minutes = m, Preset = c.S.Presets.Count > 0 ? c.S.Presets[0].Name : "" });
                    c.ScheduleChanged();
                    Rebuild();
                } });
            y += S(60);
        }

        static string[] Cells(double room, Look l, string from)
        {
            return new[] { Matcher.Show(room), Flyout.FormatBrightness(l.Brightness), l.Warmth > 0 ? Math.Round(l.Warmth) + " K" : "room",
                Look.ContrastName((int)Math.Round(l.Contrast)), from };
        }

        void ConfirmReset()
        {
            var r = MessageBox.Show(this, "Put Dark, Lamp and Lit back to their defaults, and forget the learned levels and the measured screen light?",
                "GlowDown", MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (r == DialogResult.OK) c.ResetLearning();
        }

        // ------------------------------------------------------------ input

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (nameBox.Focused) { CommitName(); ActiveControl = null; }
            if (appBox.Focused) { CommitApp(); ActiveControl = null; }
            base.OnMouseDown(e);
        }

        protected override void OnEscape()
        {
            if (nameBox.Focused) { nameBox.Text = Sel.Name; ActiveControl = null; return; }
            Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            CommitName();
            CommitApp();
            if (previewTimer.Enabled) EndPreview();
            c.Changed -= OnChanged;
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) previewTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
