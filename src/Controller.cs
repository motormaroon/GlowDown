using System;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GlowDown
{
    // A message for the on-screen indicator.
    sealed class Note
    {
        public string Glyph = "☾";   // ☾
        public string Title;
        public string Detail;
        public bool Undo;
    }

    // The app's state and actions, independent of how they're shown.
    sealed class Controller : IDisposable
    {
        public const double LearnWindowMinutes = 2;

        public readonly Settings S;
        readonly IStore store;
        readonly Fader fader;
        readonly AutoGate gate = new AutoGate();
        readonly Control invoker = new Control();
        readonly System.Windows.Forms.Timer pauseTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer autoTimer = new System.Windows.Forms.Timer { Interval = 30000 };
        readonly System.Windows.Forms.Timer idleTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        readonly System.Windows.Forms.Timer contextTimer = new System.Windows.Forms.Timer { Interval = 500 };
        readonly ForegroundGate fgGate = new ForegroundGate();
        readonly WhiteGate whiteGate = new WhiteGate();

        // The look you chose (by matching, a preset or a slider). What's on screen is this plus the
        // layers in Shape: an app rule, full-screen pause, idle dim and Tame white pages.
        Look chosen = new Look { Brightness = 50, Warmth = 6500 };
        AppRule activeRule;
        bool? hdrBeforeRule;            // HDR state to put back when a rule that set it ends
        bool idleDimmed;
        DateTime lastSample = DateTime.MinValue;
        ScheduleEntry lastSchedule;
        public double? ContentBrightness { get; private set; }   // latest screen sample, as seen (0..1)
        public double? ContentLight { get; private set; }        // the same, as light (linear 0..1)
        public string ActiveRuleText { get { return activeRule == null ? null : activeRule.App + ": " + RuleActionText(activeRule.Action); } }
        public bool FullScreenActive { get { return fgGate.Active.FullScreen; } }
        public bool IdleDimmed { get { return idleDimmed; } }
        public bool WhiteTamed { get { return whiteGate.Active; } }
        public event Action HotkeysChanged;

        public bool Paused { get; private set; }
        public DateTime? PausedUntil { get; private set; }
        public bool Measuring { get; private set; }
        public Reading LastReading { get; private set; }
        public double? LastRoom { get; private set; }
        public string LastWhere { get; private set; }
        public DateTime? LastMatchTime { get; private set; }
        public DateTime? LastReadingTime { get; private set; }
        public string ActivePreset { get; private set; }   // null when the look came from a match or a nudge
        // The look was changed by hand since the last match: Auto waits until the room changes level.
        public bool AutoHeld { get; private set; }
        bool away;
        Look beforePause;
        bool screenReset;
        Matcher.Snapshot undo;
        DateTime undoAt;

        public event Action Changed;
        public event Action<string> SettingsRequested;   // the tab to open, or null
        public event Action<Note> Notice;

        public Controller(IStore store)
        {
            this.store = store;
            S = Settings.Load(store);
            invoker.CreateControl();

            int? hw = PanelBrightness.Get();
            bool? hdr = Hdr.IsOn();
            if (S.RestoreBrightness.HasValue || S.RestoreHdr.HasValue)
            {
                // Keep the values from before that session: they are the user's own.
                Log.Write("The last session did not end cleanly; its colour filter is gone, brightness and HDR stay as they are.");
            }
            else
            {
                // Remember the screen as GlowDown found it, until a clean exit.
                S.RestoreBrightness = hw;
                S.RestoreHdr = hdr.HasValue ? (hdr.Value ? 1 : 0) : (int?)null;
                Save();
            }

            fader = new Fader(hw ?? 50);
            chosen = new Look { Brightness = hw ?? 50, Warmth = 6500 };
            contextTimer.Tick += delegate { OnContextTimer(); };
            contextTimer.Start();
            fader.Settled += delegate { Raise(); };
            pauseTimer.Tick += delegate { pauseTimer.Stop(); Resume(); };
            autoTimer.Tick += delegate { OnAutoTimer(); };
            idleTimer.Tick += delegate { OnIdleTimer(); };
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            autoTimer.Start();
            idleTimer.Start();
            Log.Write("Started (" + store.Describe() + "); brightness " + (hw.HasValue ? hw + "%" : "unknown") + ", HDR " + (hdr.HasValue ? (hdr.Value ? "on" : "off") : "not supported"));
        }

        // The look you chose; the sliders show this, not the layers on top.
        public Look Target { get { return chosen.Clone(); } }
        // What's actually on screen (the fade's destination).
        public Look Shown { get { return fader.Target; } }
        public bool HdrOn { get { return Hdr.IsOn() == true; } }
        public bool? HdrState { get { return Hdr.IsOn(); } }
        // Auto is on and in control (not held by a manual change, not paused).
        public bool AutoInControl { get { return S.AutoEnabled && S.CameraEnabled && !AutoHeld && !Paused; } }

        // ------------------------------------------------------------ updates

        readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer { Interval = 6 * 3600 * 1000 };
        public Release LatestRelease { get; private set; }
        public string UpdateStatus { get; private set; }   // a line for Settings, or null
        public bool UpdateBusy { get; private set; }

        public void CheckForUpdates(bool manual)
        {
            if (UpdateBusy) return;
            UpdateBusy = true;
            UpdateStatus = "Checking\u2026";
            Raise();
            Updates.Check((r, error) =>
            {
                UpdateBusy = false;
                S.LastUpdateCheck = DateTime.Now;
                Save();
                if (error != null)
                {
                    UpdateStatus = error;
                    Log.Write("Update check: " + error);
                }
                else
                {
                    LatestRelease = r;
                    bool newer = Updates.IsNewer(r);
                    UpdateStatus = newer ? "GlowDown " + r.Version + " is available (you have " + Program.Version + ")." : "You have the latest version (" + Program.Version + ").";
                    Log.Write("Update check: latest " + r.Version + (newer ? ", newer" : ", up to date"));
                    if (newer && !manual && S.UpdateNotified != r.Version.ToString())
                    {
                        S.UpdateNotified = r.Version.ToString();
                        Save();
                        Say(new Note { Glyph = "\u2191", Title = "GlowDown " + r.Version + " is available", Detail = "Settings \u203A About to update" });
                    }
                }
                Raise();
            });
        }

        // Installed copy: download, verify, run the installer (which restarts GlowDown).
        // Portable copy: open the release page.
        public void InstallUpdate()
        {
            var r = LatestRelease;
            if (!Updates.IsNewer(r) || UpdateBusy) return;
            if (Program.Portable || r.SetupUrl == null) { Updates.OpenPage(r.Page); return; }
            UpdateBusy = true;
            UpdateStatus = "Downloading GlowDown " + r.Version + "\u2026";
            Raise();
            Updates.Download(r, (path, error) =>
            {
                UpdateBusy = false;
                if (path == null) { UpdateStatus = error; Log.Write("Update download: " + error); Raise(); return; }
                Log.Write("Update " + r.Version + " downloaded and verified; starting the installer");
                UpdateStatus = "Installing GlowDown " + r.Version + "\u2026";
                Raise();
                if (!Updates.RunInstaller(path)) { UpdateStatus = "The installer couldn't start."; Raise(); }
            });
        }

        void OnUpdateTimer()
        {
            if (S.UpdateWeekly && (DateTime.Now - S.LastUpdateCheck).TotalDays >= 7) CheckForUpdates(false);
        }

        public void Start()
        {
            updateTimer.Tick += delegate { OnUpdateTimer(); };
            updateTimer.Start();
            OnUpdateTimer();
            if (S.StartupAction == "Last") Apply(S.Last, false, false, null);
            else if (S.StartupAction == "Match" && S.CameraEnabled) MatchNow(false, "start-up");
            if (!S.CameraEnabled && S.ScheduleEnabled) CheckSchedule();
        }

        // ------------------------------------------------------------ schedule (only without the camera)

        // The entry in force now: the latest one at or before this time, else yesterday's last.
        public static ScheduleEntry Current(System.Collections.Generic.List<ScheduleEntry> list, int minutesNow)
        {
            ScheduleEntry best = null, latest = null;
            foreach (var e in list)
            {
                if (latest == null || e.Minutes > latest.Minutes) latest = e;
                if (e.Minutes <= minutesNow && (best == null || e.Minutes > best.Minutes)) best = e;
            }
            return best ?? latest;
        }

        // Applies an entry once when it comes into force; a change by hand then stays until the next one.
        void CheckSchedule()
        {
            if (screenReset) return;
            var e = Current(S.Schedule, DateTime.Now.Hour * 60 + DateTime.Now.Minute);
            if (e == null || e == lastSchedule) return;
            lastSchedule = e;
            var p = S.Presets.Find(x => x.Name == e.Preset);
            if (p == null) return;
            Log.Write("Schedule: " + p.Name + " from " + (e.Minutes / 60).ToString("00") + ":" + (e.Minutes % 60).ToString("00"));
            ApplyPreset(p);
        }

        public void ScheduleChanged()
        {
            lastSchedule = null;
            Save();
            if (!S.CameraEnabled && S.ScheduleEnabled) CheckSchedule();
            Raise();
        }

        // ------------------------------------------------------------ idle dim (OLED care)

        [System.Runtime.InteropServices.DllImport("powrprof.dll")]
        static extern uint CallNtPowerInformation(int level, IntPtr inBuf, int inLen, out uint state, int outLen);

        // An app (a video player, a browser playing video, a presentation) has asked to keep the display on.
        static bool DisplayRequired()
        {
            uint state;
            try { return CallNtPowerInformation(16, IntPtr.Zero, 0, out state, 4) == 0 && (state & 0x2) != 0; } // SystemExecutionState, ES_DISPLAY_REQUIRED
            catch (Exception) { return false; }
        }

        void CheckIdleDim()
        {
            uint idle = Native.IdleMilliseconds();
            if (!idleDimmed)
            {
                if (!S.IdleDim || Paused || idle < S.IdleDimMinutes * 60000u || chosen.Brightness <= S.IdleDimLevel) return;
                if (fgGate.Active.FullScreen || DisplayRequired()) return;
                idleDimmed = true;
                Log.Write("Idle: dimmed to " + Short(new Look { Brightness = S.IdleDimLevel, Warmth = chosen.Warmth }));
                Reshape(false);
            }
            else if (idle < 1500 || !S.IdleDim)
            {
                idleDimmed = false;
                Log.Write("Back from idle");
                Reshape(true);   // you're looking again: restore quickly
            }
        }

        void Raise() { var h = Changed; if (h != null) h(); }

        void Say(Note n)
        {
            if (!S.ShowNotes && n.Glyph != "!" && !n.Undo) { Log.Write(n.Title + (n.Detail != null ? " (" + n.Detail + ")" : "")); return; }
            Log.Write(n.Title + (n.Detail != null ? " (" + n.Detail + ")" : ""));
            var h = Notice;
            if (h != null) h(n);
        }

        void Say(string title) { Say(new Note { Title = title }); }

        public void Save()
        {
            try { S.Save(store); } catch (Exception e) { Log.Error("Saving settings", e); }
        }

        // ------------------------------------------------------------ matching

        // Reads the room and applies the matched look. blank: black out the screen while reading.
        // why starting with "auto" makes it an automatic reading, which only acts past the margin.
        public void MatchNow(bool blank, string why)
        {
            if (Measuring) return;
            if (!S.CameraEnabled) { Say("Room sensing is off"); return; }
            if (screenReset && why.StartsWith("auto")) return;
            LeaveScreenReset();
            Measuring = true;
            Raise();

            Blackout blackout = null;
            if (blank)
            {
                blackout = new Blackout();
                blackout.Show();
            }
            var b = blackout;
            var t = new Thread(() =>
            {
                Reading r;
                try { r = RoomMeter.Measure(() => b != null && b.Cancelled); }
                catch (Exception e) { r = new Reading { Problem = e.Message }; }
                r.Blanked = b != null && !b.Cancelled;
                try { invoker.BeginInvoke((Action)(() => Finish(r, b, why))); }
                catch (InvalidOperationException) { } // exiting
            });
            t.SetApartmentState(ApartmentState.MTA);
            t.IsBackground = true;
            t.Start();
        }

        void Finish(Reading r, Blackout blackout, string why)
        {
            if (blackout != null) blackout.Dispose();
            Measuring = false;
            LastReading = r;
            LastReadingTime = DateTime.Now;
            Log.Write("Reading (" + why + "): " + r);
            bool auto = why.StartsWith("auto");
            if (screenReset) { Raise(); return; }
            if (!r.Ok)
            {
                if (r.Problem != "cancelled") Record(-1, auto);
                // Match room now always says why; Auto says it once per kind of problem, so a
                // covered camera doesn't fail silently, but doesn't nag every 10 minutes either.
                if (!auto) Say(new Note { Glyph = "!", Title = "Couldn't read the room", Detail = r.Problem });
                else if (r.Problem != "cancelled" && r.Problem != warnedProblem)
                {
                    warnedProblem = r.Problem;
                    Say(new Note { Glyph = "!", Title = "Auto couldn't read the room", Detail = r.Problem + "; it will try again" });
                }
                Save();
                Raise();
                return;
            }
            warnedProblem = null;
            if (auto && Paused) { Raise(); return; }

            bool hdr = HdrOn;
            // What's on screen now, for the screen's share of the reading (sampled just now).
            if (S.ScreenSample && !r.Blanked)
            {
                var m = ScreenSample.Mean();
                if (m != null) { ContentBrightness = m[0]; ContentLight = m[1]; }
            }
            double room = Matcher.NetRoom(r, S, fader.Target, S.ScreenSample && !r.Blanked ? ContentLight : null);
            if (auto && !gate.ShouldApply(room))
            {
                Record(room, auto);
                Save();
                Log.Write("Room " + Matcher.Format(room) + ": not different enough to change.");
                Raise();
                return;
            }

            string where;
            var look = Matcher.Blend(S, room, r.Kelvin, hdr, out where);
            look.Invert = chosen.Invert;
            Record(room, auto, (int)Math.Round(look.Brightness));
            double? before = LastRoom;
            LastRoom = room;
            LastWhere = where;
            LastMatchTime = DateTime.Now;
            gate.Reset(room);
            AutoHeld = false;
            Apply(look, false, false, null);

            string change = before == null ? where
                : Matcher.X(room) > Matcher.X(before.Value) + 0.05 ? "Room got brighter · " + where
                : Matcher.X(room) < Matcher.X(before.Value) - 0.05 ? "Room got darker · " + where
                : where;
            Say(new Note { Title = "Matched · " + Short(look), Detail = change + " · room " + Matcher.Show(room) });
        }

        public static string Short(Look l)
        {
            return Math.Round(l.Brightness) + " % · " + Math.Round(l.Warmth) + " K · " + Look.ContrastName((int)Math.Round(l.Contrast));
        }

        // ------------------------------------------------------------ Auto

        public void SetAuto(bool on)
        {
            S.AutoEnabled = on;
            Save();
            AutoHeld = false;
            Log.Write("Auto " + (on ? "on" : "off"));
            if (on && !Paused) { gate.Forget(); MatchNow(false, "auto: turned on"); }
            Raise();
        }

        public static readonly int[] AutoChoices = { 5, 10, 15, 30, 60 };

        // 0 turns Auto off; any other value is the minutes between readings on mains power.
        // On battery readings are never more often than every 30 minutes, to save power.
        public void SetAutoInterval(int minutes)
        {
            if (minutes <= 0) { SetAuto(false); return; }
            S.AutoMinutesMains = minutes;
            Log.Write("Auto every " + minutes + " min");
            if (!S.AutoEnabled) SetAuto(true);
            else { Save(); Raise(); }
        }

        public bool OnBattery { get { return SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline; } }

        // When the timer will next read the room, or null when it won't (Auto off, paused, away).
        public DateTime? NextCheck
        {
            get
            {
                if (!S.AutoEnabled || !S.CameraEnabled || Paused || away) return null;
                DateTime due = (LastReadingTime ?? DateTime.Now).AddMinutes(AutoMinutes);
                return due < DateTime.Now ? DateTime.Now : due;
            }
        }

        // One line for the flyout and tooltip: how often, when next, and whether Auto is waiting.
        public string AutoStatus
        {
            get
            {
                if (!S.CameraEnabled) return "Room sensing is off";
                if (!S.AutoEnabled) return "Off \u00B7 Match room now reads once";
                if (Paused) return "Paused";
                string s = "Every " + AutoMinutes + " min" + (OnBattery && AutoMinutes != S.AutoMinutesMains ? " on battery" : "");
                if (away) return s + " \u00B7 resumes when you're back";
                DateTime? next = NextCheck;
                s += next.HasValue ? " \u00B7 next " + next.Value.ToString("HH:mm") : "";
                if (AutoHeld) s += " \u00B7 holding your change";
                return s;
            }
        }

        void TryAuto(string why)
        {
            if (!S.AutoEnabled || !S.CameraEnabled || Paused || Measuring) return;
            MatchNow(false, why);
        }

        public int AutoMinutes
        {
            get { return OnBattery ? Math.Max(S.AutoMinutesBattery, S.AutoMinutesMains) : S.AutoMinutesMains; }
        }

        void OnAutoTimer()
        {
            if (!S.CameraEnabled && S.ScheduleEnabled) CheckSchedule();
            if (away) return; // nobody is looking; the reading is taken on return instead
            DateTime last = LastReadingTime ?? DateTime.MinValue;
            if ((DateTime.Now - last).TotalMinutes >= AutoMinutes) TryAuto("auto: timer");
        }

        void OnIdleTimer()
        {
            uint idle = Native.IdleMilliseconds();
            if (!away && idle >= S.AwayMinutes * 60000u) { away = true; Log.Write("Away"); }
            else if (away && idle < 10000) { away = false; if (S.AutoOnReturn) TryAuto("auto: back"); }
        }

        void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionUnlock && S.AutoOnWake) Later(2000, "auto: unlock");
        }

        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume && S.AutoOnWake) Later(4000, "auto: wake");
        }

        // The camera and display need a moment after unlock or wake.
        void Later(int ms, string why)
        {
            var t = new System.Windows.Forms.Timer { Interval = ms };
            t.Tick += delegate { t.Stop(); t.Dispose(); away = false; TryAuto(why); };
            try { invoker.BeginInvoke((Action)t.Start); } catch (InvalidOperationException) { }
        }

        // ------------------------------------------------------------ looks

        void Apply(Look look, bool instant, bool manual, string preset)
        {
            LeaveScreenReset();
            if (Paused) { Paused = false; PausedUntil = null; pauseTimer.Stop(); }
            if (look.Warmth <= 0) look.Warmth = Matcher.Warmth(S, look, LastRoom ?? 0, LastReading != null ? LastReading.Kelvin : 0);
            ActivePreset = preset;
            chosen = look.Clone();
            fader.FadeTo(Shape(chosen), instant, manual);
            S.Last = look.Clone();
            Save();
            Raise();
        }

        public void ApplyPreset(Preset p)
        {
            LeaveScreenReset();
            var look = p.Look.Clone();
            look.Invert = p.Look.Invert;
            if (p.HdrAction >= 0) SetHdr(p.HdrAction == 1);
            AutoHeld = true;
            Apply(look, false, false, p.Name);
        }

        // Shows a look while a slider is being dragged, without saving or learning.
        // raw: exactly this look, without the layers (Teach GlowDown measures with it).
        public void Preview(Look look) { Preview(look, false); }

        public void Preview(Look look, bool raw)
        {
            LeaveScreenReset();
            if (Paused) { Paused = false; PausedUntil = null; pauseTimer.Stop(); }
            fader.FadeTo(raw ? look : Shape(look), true);
            Raise();
        }

        // Back to the chosen look with its layers (after a preview).
        public void Reshow()
        {
            if (Paused) return;
            fader.FadeTo(Shape(chosen), false, true);
            Raise();
        }

        // ------------------------------------------------------------ layers

        Look Shape(Look look)
        {
            var l = look.Clone();
            if (l.Warmth <= 0) l.Warmth = Matcher.Warmth(S, l, LastRoom ?? 0, LastReading != null ? LastReading.Kelvin : 0);
            if (activeRule != null)
            {
                string a = activeRule.Action;
                if (a == "Invert") l.Invert = true;
                else if (a == "Normal") { l.Warmth = 6500; l.Contrast = 0; l.Invert = false; l.Brightness = Math.Max(0, l.Brightness); }
                else if (a.StartsWith("Preset:"))
                {
                    var p = S.Presets.Find(x => x.Name == a.Substring(7));
                    if (p != null)
                    {
                        l = p.Look.Clone();
                        if (l.Warmth <= 0) l.Warmth = Matcher.Warmth(S, l, LastRoom ?? 0, LastReading != null ? LastReading.Kelvin : 0);
                    }
                }
            }
            else if (fgGate.Active.FullScreen && S.FullScreenPause)
            {
                // Videos and games: true colours. Brightness stays, so a dark room stays comfortable.
                l.Warmth = 6500; l.Contrast = 0; l.Invert = false;
                l.Brightness = Math.Max(0, l.Brightness);
            }
            else if (whiteGate.Active && S.TameWhitePages && !l.Invert) l.Contrast = Math.Max(l.Contrast, 1);
            if (idleDimmed) l.Brightness = Math.Min(l.Brightness, S.IdleDimLevel);
            return l;
        }

        // Re-applies the layers after one of them changed.
        void Reshape(bool quick)
        {
            if (Paused) { Raise(); return; }
            fader.FadeTo(Shape(chosen), false, quick);
            Raise();
        }

        public static string RuleActionText(string a)
        {
            if (a == null) return "";
            if (a.StartsWith("Preset:")) return a.Substring(7);
            switch (a)
            {
                case "Invert": return "Invert";
                case "Normal": return "Normal screen";
                case "HdrOn": return "HDR on";
                case "HdrOff": return "HDR off";
            }
            return a;
        }

        void OnContextTimer()
        {
            var now = DateTime.Now;
            CheckIdleDim();
            if (fgGate.Observe(Foreground.Now(), now)) OnForeground(fgGate.Active);

            // Screen sample: every 3 s while it matters (dark room, setting on), else every 30 s.
            if (S.ScreenSample && !Paused)
            {
                bool dark = (LastRoom ?? 0) < Matcher.DarkLevel;
                double every = dark && S.TameWhitePages ? 3 : 30;
                if ((now - lastSample).TotalSeconds >= every)
                {
                    lastSample = now;
                    var m = ScreenSample.Mean();
                    ContentBrightness = m == null ? (double?)null : m[0];
                    ContentLight = m == null ? (double?)null : m[1];
                    if (ContentBrightness.HasValue && S.TameWhitePages)
                    {
                        bool changed = dark ? whiteGate.Observe(ContentBrightness.Value) : false;
                        if (!dark && whiteGate.Active) { whiteGate.Reset(); changed = true; }
                        if (changed)
                        {
                            Log.Write(whiteGate.Active ? "Mostly white screen in the dark: softened" : "Screen no longer mostly white");
                            Reshape(false);
                        }
                    }
                }
            }
        }

        void OnForeground(Foreground f)
        {
            if (screenReset) return;
            AppRule rule = null;
            foreach (var r in S.Rules)
                if (string.Equals(r.App, f.App, StringComparison.OrdinalIgnoreCase) && (!r.FullScreenOnly || f.FullScreen)) { rule = r; break; }
            if (rule != activeRule)
            {
                // HDR: put back what the previous rule changed, then apply the new one.
                if (activeRule != null && hdrBeforeRule.HasValue && (rule == null || !rule.Action.StartsWith("Hdr")))
                {
                    SetHdr(hdrBeforeRule.Value);
                    hdrBeforeRule = null;
                }
                if (rule != null && rule.Action.StartsWith("Hdr"))
                {
                    bool want = rule.Action == "HdrOn";
                    if (!hdrBeforeRule.HasValue) hdrBeforeRule = HdrOn;
                    SetHdr(want);
                }
                Log.Write(rule == null ? "App rule ended" : "App rule: " + rule.App + " → " + RuleActionText(rule.Action) + (rule.FullScreenOnly ? " (full screen)" : ""));
                activeRule = rule;
            }
            else if (f.FullScreen && S.FullScreenPause) Log.Write("Full screen: warmth, contrast and invert paused");
            Reshape(false);
        }

        // ------------------------------------------------------------ hotkey actions

        public void Hotkey(string action)
        {
            switch (action)
            {
                case "Match": MatchNow(S.BlankWhileMeasuring, "hotkey"); return;
                case "NextPreset":
                    {
                        if (S.Presets.Count == 0) return;
                        int i = S.Presets.FindIndex(p => p.Name == ActivePreset);
                        var next = S.Presets[(i + 1) % S.Presets.Count];
                        ApplyPreset(next);
                        Say(new Note { Title = next.Name, Detail = Short(chosen) });
                        return;
                    }
                case "BrightnessUp": Step(l => { l.Brightness = Math.Min(ColorMath.MaxBrightness, Math.Round(l.Brightness / 5) * 5 + 5); return l; }, false); return;
                case "BrightnessDown": Step(l => { l.Brightness = Math.Max(ColorMath.MinBrightness, Math.Round(l.Brightness / 5) * 5 - 5); return l; }, false); return;
                case "Warmer": Step(l => { l.Warmth = Math.Max(2700, Math.Round(l.Warmth / 100) * 100 - 200); return l; }, true); return;
                case "Cooler": Step(l => { l.Warmth = Math.Min(6500, Math.Round(l.Warmth / 100) * 100 + 200); return l; }, true); return;
                case "Invert": SetInvert(!chosen.Invert); Say(new Note { Title = chosen.Invert ? "Invert on" : "Invert off" }); return;
                case "Hdr": SetHdr(!HdrOn); Say(new Note { Title = HdrOn ? "HDR on" : "HDR off" }); return;
                case "Auto": SetAuto(!S.AutoEnabled); Say(new Note { Title = S.AutoEnabled ? "Auto on" : "Auto off" }); return;
                case "Pause": if (Paused) Resume(); else Pause(null, false); return;
            }
        }

        void Step(Func<Look, Look> f, bool warmth)
        {
            bool learning = LastMatchTime.HasValue && (DateTime.Now - LastMatchTime.Value).TotalMinutes <= LearnWindowMinutes;
            Nudge(f, warmth);
            if (!learning) Say(new Note { Title = Short(chosen) });
        }

        public void SetHotkey(string action, string keys)
        {
            S.Hotkeys[action] = keys ?? "";
            Save();
            var h = HotkeysChanged;
            if (h != null) h();
        }

        // Filled in by the hotkey owner: actions whose keys another program already holds.
        public readonly System.Collections.Generic.HashSet<string> HotkeyConflicts = new System.Collections.Generic.HashSet<string>();

        public void RulesChanged()
        {
            Save();
            activeRule = null;
            OnForeground(fgGate.Active);
        }

        // A manual change. Within 2 minutes of a match it's learned for that light level.
        public void Nudge(Func<Look, Look> change, bool warmth)
        {
            var look = change(chosen.Clone());
            look.Brightness = ColorMath.Clamp(look.Brightness, ColorMath.MinBrightness, ColorMath.MaxBrightness);
            look.Contrast = ColorMath.Clamp(look.Contrast, ColorMath.MinContrast, ColorMath.MaxContrast);
            AutoHeld = true;
            Apply(look, false, true, null);

            if (LastMatchTime.HasValue && LastRoom.HasValue && (DateTime.Now - LastMatchTime.Value).TotalMinutes <= LearnWindowMinutes)
            {
                string where;
                var matched = Matcher.Blend(S, LastRoom.Value, LastReading != null ? LastReading.Kelvin : 0, HdrOn, out where);
                undo = Matcher.Take(S); undoAt = DateTime.Now;
                Matcher.Learn(S, LastRoom.Value, HdrOn, look, warmth);
                Save();
                Say(new Note { Glyph = "✓", Title = "Learned: " + Describe(matched, look) + " here", Detail = "room " + Matcher.Show(LastRoom.Value), Undo = true });
            }
        }

        static string Describe(Look from, Look to)
        {
            var parts = new System.Collections.Generic.List<string>();
            double db = to.Brightness - from.Brightness;
            if (Math.Abs(db) >= 1) parts.Add(Math.Abs(db) < 10 ? (db < 0 ? "a bit dimmer" : "a bit brighter") : (db < 0 ? "dimmer" : "brighter"));
            if (Math.Abs(to.Warmth - from.Warmth) >= 50) parts.Add(to.Warmth < from.Warmth ? "warmer" : "cooler");
            if (Math.Abs(to.Contrast - from.Contrast) >= 0.5) parts.Add(to.Contrast > from.Contrast ? "softer" : "crisper");
            return parts.Count == 0 ? "as it is" : string.Join(", ", parts);
        }

        // Right-click a preset: "Save current settings as …". Saved on purpose, no time window.
        // Warmth stays "follow the room" unless the warmth now differs from what that would give.
        public void SaveToPreset(Preset p)
        {
            var look = chosen.Clone();
            if (look.Warmth <= 0) look.Warmth = Matcher.Warmth(S, look, LastRoom ?? p.Room, LastReading != null ? LastReading.Kelvin : 0);
            double follow = Matcher.Warmth(S, p.Look, LastRoom ?? p.Room, LastReading != null ? LastReading.Kelvin : 0);
            bool warmth = p.Look.Warmth > 0 || Math.Abs(look.Warmth - follow) >= 50;
            undo = Matcher.Take(S); undoAt = DateTime.Now;
            Matcher.SaveTo(S, p, look, warmth);
            ActivePreset = p.Name;
            Save();
            Raise();
            Say(new Note { Glyph = "\u2713", Title = "Saved as " + p.Name, Detail = Short(p.Look.Warmth > 0 ? p.Look : look) + (p.Role != Role.None && p.Look.Warmth <= 0 ? " \u00B7 warmth follows the room" : ""), Undo = true });
        }

        public void RequestSettings(string tab)
        {
            var h = SettingsRequested;
            if (h != null) h(tab);
        }

        // Teach GlowDown holds the camera and Auto while it runs.
        public bool Teaching { get; private set; }
        public void BeginTeach() { Teaching = true; Measuring = true; Raise(); }
        public void EndTeach() { Teaching = false; Measuring = false; Raise(); }

        // One Teach GlowDown step: the room reading (screen black), the screen's own light
        // (grey minus black, at the look applied while measuring) and the look chosen.
        public string Taught(Preset p, Reading black, Reading grey, Look measuredAt, Look chosen)
        {
            double room = black.Scene;
            Matcher.Teach(S, p, room, HdrOn, chosen);
            string light = "";
            // In the dark the camera sits on its black floor, where small differences are distorted
            // at low readings, so the screen's own light is only taken from brighter steps.
            if (grey != null && grey.Ok && black.Scene >= Matcher.DarkLevel)
            {
                double? sl = Matcher.ScreenLight(black.Scene, grey.Scene, measuredAt);
                if (sl.HasValue)
                {
                    // Average with what earlier steps found, so one odd reading can't swing it far.
                    S.ScreenLightAt100 = S.ScreenLightTaught ? (S.ScreenLightAt100 + sl.Value) / 2 : sl.Value;
                    S.ScreenLightTaught = true;
                    light = ", screen light at 100 % " + S.ScreenLightAt100.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                }
            }
            undo = null;
            Save();
            Log.Write("Taught " + p.Name + ": room " + Matcher.Format(room) + light + ", " + chosen);
            Raise();
            return Matcher.Show(room);
        }

        public void ForgetNudges()
        {
            S.Learned.Clear();
            undo = null;
            Save();
            Raise();
            Say("Forgot the learned levels");
        }

        // Dark, Lamp and Lit back to their defaults; learned levels and the screen-light model cleared.
        public void ResetLearning()
        {
            var d = Settings.Defaults();
            foreach (Role r in new[] { Role.Dark, Role.Lamp, Role.Lit })
            {
                var p = S.ByRole(r); var q = d.ByRole(r);
                if (p == null || q == null) continue;
                p.Room = q.Room; p.RecordedHdr = false; p.Look = q.Look.Clone();
            }
            S.Learned.Clear();
            S.ScreenLightAt100 = Settings.DefaultScreenLight;
            S.ScreenLightTaught = false;
            undo = null;
            Save();
            Raise();
            Say("Reset Dark, Lamp and Lit to their defaults");
        }

        public void SettingsChanged() { Save(); Raise(); }

        string warnedProblem;   // the camera problem Auto last told you about

        // Adds a reading to the 24-hour history (saved with the settings, numbers only).
        void Record(double room, bool auto, int? brightness = null)
        {
            var now = DateTime.UtcNow;
            S.History.Add(new HistoryPoint { Stamp = now.Ticks, Room = room, Auto = auto, Brightness = brightness ?? (int)Math.Round(chosen.Brightness) });
            long cutoff = now.AddHours(-Settings.HistoryHours).Ticks;
            S.History.RemoveAll(h => h.Stamp < cutoff);
            while (S.History.Count > 400) S.History.RemoveAt(0);
        }

        // Puts a look on screen as a manual change, without learning from it.
        public void SetLook(Look look)
        {
            AutoHeld = true;
            Apply(look.Clone(), false, true, null);
        }

        // Undo stays in the tray menu for 15 minutes after something was learned or saved.
        public bool CanUndoLearn { get { return undo != null && (DateTime.Now - undoAt).TotalMinutes <= 15; } }

        public void UndoLearn()
        {
            if (undo == null) return;
            Matcher.Restore(S, undo);
            undo = null;
            Save();
            Say("Undone");
        }

        public void SetInvert(bool on)
        {
            var look = chosen.Clone();
            look.Invert = on;
            Apply(look, false, false, ActivePreset);
        }

        public void SetHdr(bool on)
        {
            if (HdrOn == on) return;
            if (!Hdr.Set(on)) { Say(new Note { Glyph = "!", Title = "Couldn't turn HDR " + (on ? "on" : "off") }); return; }
            Log.Write("HDR " + (on ? "on" : "off"));
            Raise();
        }

        // ------------------------------------------------------------ pause

        public void ResetScreen()
        {
            if (!Paused) beforePause = chosen.Clone();
            screenReset = true;
            Paused = true;
            PausedUntil = null;
            pauseTimer.Stop();
            activeRule = null;
            bool? hdr = S.RestoreHdr.HasValue ? S.RestoreHdr.Value == 1 : hdrBeforeRule;
            hdrBeforeRule = null;
            if (hdr.HasValue) SetHdr(hdr.Value);
            fader.FadeTo(new Look
            {
                Brightness = S.RestoreBrightness ?? (int)Math.Round(Math.Max(0, fader.Current.Brightness)),
                Warmth = 6500
            }, true);
            Log.Write("Reset screen to normal");
            Raise();
        }

        void LeaveScreenReset()
        {
            if (!screenReset) return;
            screenReset = false;
            OnForeground(fgGate.Active);
        }

        // Returns the screen to normal: no colour filter, panel brightness at least 0 %.
        public void Pause(TimeSpan? duration, bool instant)
        {
            if (screenReset) return;
            if (!Paused) beforePause = chosen.Clone();
            Paused = true;
            PausedUntil = duration.HasValue ? DateTime.Now + duration.Value : (DateTime?)null;
            pauseTimer.Stop();
            if (duration.HasValue) { pauseTimer.Interval = (int)duration.Value.TotalMilliseconds; pauseTimer.Start(); }
            var normal = new Look { Brightness = Math.Max(0, beforePause.Brightness), Warmth = 6500, Contrast = 0, Invert = false };
            fader.FadeTo(normal, instant);
            if (instant) Say(new Note { Glyph = "⏸", Title = "Paused: screen back to normal", Detail = "Resume from the tray icon" });
            else Log.Write("Paused" + (duration.HasValue ? " for " + duration.Value.TotalMinutes + " min" : ""));
            Raise();
        }

        public void Resume()
        {
            if (!Paused) return;
            LeaveScreenReset();
            Paused = false;
            PausedUntil = null;
            pauseTimer.Stop();
            fader.FadeTo(Shape(chosen), false);
            Log.Write("Resumed");
            Raise();
        }

        // ------------------------------------------------------------ exit

        public void Shutdown()
        {
            try
            {
                autoTimer.Stop();
                idleTimer.Stop();
                contextTimer.Stop();
                updateTimer.Stop();
                if (hdrBeforeRule.HasValue) Hdr.Set(hdrBeforeRule.Value);
                fader.FadeOutFilterBlocking();
                ColorFilter.Shutdown();
                if (S.RestoreOnExit)
                {
                    if (S.RestoreBrightness.HasValue) PanelBrightness.Set(S.RestoreBrightness.Value);
                    if (S.RestoreHdr.HasValue) Hdr.Set(S.RestoreHdr.Value == 1);
                }
                S.RestoreBrightness = null;
                S.RestoreHdr = null;
                Save();
                Log.Write("Exited cleanly");
            }
            catch (Exception e) { Log.Error("Exiting", e); }
        }

        public void Dispose()
        {
            SystemEvents.SessionSwitch -= OnSessionSwitch; // static events: unhook or leak
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            fader.Dispose();
            pauseTimer.Dispose();
            contextTimer.Dispose();
            updateTimer.Dispose();
            autoTimer.Dispose();
            idleTimer.Dispose();
            invoker.Dispose();
        }
    }
}
