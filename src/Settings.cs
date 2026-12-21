using System;
using System.Collections.Generic;
using System.Globalization;

namespace GlowDown
{
    enum Role { None, Dark, Lamp, Lit }

    // What the screen should look like. Brightness runs from -50 to 100:
    // 0..100 is the panel's own brightness; below 0 the panel stays at its
    // lowest and the colour filter darkens further ("extra dim").
    sealed class Look
    {
        public double Brightness;   // -50 .. 100
        public double Warmth;       // kelvin; 0 = follow the room's light colour
        public double Contrast;     // -2 Crisper, -1 Crisp, 0 Normal, 1 Soft, 2 Softer (fractions while fading)
        public bool Invert;

        public Look Clone() { return (Look)MemberwiseClone(); }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0}% · {1} · {2}{3}",
                Brightness, Warmth <= 0 ? "room colour" : Math.Round(Warmth) + " K",
                ContrastName((int)Math.Round(Contrast)), Invert ? " · inverted" : "");
        }

        public static readonly string[] ContrastNames = { "Crisper", "Crisp", "Normal", "Soft", "Softer" };
        public static string ContrastName(int c) { return ContrastNames[Math.Max(-2, Math.Min(2, c)) + 2]; }
    }

    // A preset. Dark, Lamp and Lit carry a room reading and are the main
    // reference points for matching; other presets are plain favourites.
    sealed class Preset
    {
        public string Name;
        public Role Role;
        public double Room;         // reading this preset matches (Dark/Lamp/Lit only)
        public bool RecordedHdr;    // HDR state when the room reading was taken
        public Look Look = new Look();
        public int HdrAction = -1;  // -1 leave as is, 0 off, 1 on
    }

    // An app rule: while the app is in front (or full screen), do something; undone when it ends.
    sealed class AppRule
    {
        public string App = "";         // process name without .exe, any case
        public string Action = "Invert"; // "Preset:<name>", Invert, Normal, HdrOn, HdrOff
        public bool FullScreenOnly;
    }

    // A schedule entry: from this time of day, this preset (used only without the camera).
    sealed class ScheduleEntry
    {
        public int Minutes;             // minutes after midnight
        public string Preset = "";
    }

    // One room reading, kept for the Learning tab's 24-hour chart (numbers only).
    sealed class HistoryPoint
    {
        public long Stamp;          // UTC ticks
        public double Room = -1;    // net room light; -1 = no reading
        public int Brightness;      // what GlowDown set (or kept)
        public bool Auto;           // Auto's reading, not Match room now
    }

    // A reference point learned from a nudge.
    sealed class LearnedPoint
    {
        public double Room;
        public bool Hdr;
        public Look Look = new Look();
        public long Stamp;          // when it was learned (UTC ticks), to drop the oldest first
    }

    sealed class Settings
    {
        public string Theme = "System";
        public bool CameraEnabled = true;
        public bool AutoEnabled = true;
        public int AutoMinutesMains = 10, AutoMinutesBattery = 30, AwayMinutes = 5;
        public bool BlankWhileMeasuring = true;
        public bool AutoOnReturn = true, AutoOnWake = true;
        public bool ShowNotes = true;            // off: only problems and "Learned … Undo" notes appear
        public bool FullScreenPause = true;      // full-screen apps: no warmth, contrast or invert
        public bool IdleDim = true;
        public int IdleDimMinutes = 5;
        public int IdleDimLevel = -15;           // brightness while idle (below 0 = extra dim)
        public bool ScreenSample = true;         // a tiny in-memory brightness sample of the screen
        public bool TameWhitePages = true;       // in the dark, soften mostly-white screens
        public bool ScheduleEnabled = false;
        public List<AppRule> Rules = new List<AppRule>();
        public List<ScheduleEntry> Schedule = new List<ScheduleEntry>();
        public Dictionary<string, string> Hotkeys = DefaultHotkeys();

        // Action -> keys. The panic key (Ctrl+Alt+Shift+Backspace) is fixed and not listed.
        public static readonly string[] HotkeyActions = { "Match", "NextPreset", "BrightnessUp", "BrightnessDown", "Warmer", "Cooler", "Invert", "Hdr", "Auto", "Pause" };
        public static Dictionary<string, string> DefaultHotkeys()
        {
            return new Dictionary<string, string>
            {
                { "Match", "Ctrl+Alt+M" }, { "NextPreset", "Ctrl+Alt+P" },
                { "BrightnessUp", "Ctrl+Alt+PageUp" }, { "BrightnessDown", "Ctrl+Alt+PageDown" },
                { "Warmer", "Ctrl+Alt+End" }, { "Cooler", "Ctrl+Alt+Home" },
                { "Invert", "Ctrl+Alt+I" }, { "Hdr", "Ctrl+Alt+H" }, { "Auto", "Ctrl+Alt+A" }, { "Pause", "" },
            };
        }
        public string StartupAction = "Match";   // Normal, Last, Match
        public bool RestoreOnExit = false;
        public int WarmthMin = 3400, WarmthMax = 6500;
        public const double DefaultScreenLight = 3.8;
        public double ScreenLightAt100 = DefaultScreenLight;    // from the small-lamp baseline, until taught
        public bool ScreenLightTaught = false;
        public bool FirstRunDone = false;
        public bool UpdateWeekly = false;        // off: GlowDown only goes online when you click Check for updates
        public DateTime LastUpdateCheck = DateTime.MinValue;
        public string UpdateNotified = "";       // the version the weekly check last told you about
        public System.Drawing.Point? FlyoutPosition;   // where the user dragged the flyout (physical pixels)
        public Look Last = new Look { Brightness = 30, Warmth = 0, Contrast = 0 };

        public List<Preset> Presets = new List<Preset>();
        public List<LearnedPoint> Learned = new List<LearnedPoint>();
        public List<HistoryPoint> History = new List<HistoryPoint>();
        public const int HistoryHours = 24;

        // Values to put back after a crash or on request; null when nothing is pending.
        public int? RestoreBrightness;
        public int? RestoreHdr;

        public static Settings Defaults()
        {
            var s = new Settings();
            s.Presets.Add(new Preset { Name = "Dark", Role = Role.Dark, Room = 1.0, Look = new Look { Brightness = -20, Warmth = 3400, Contrast = -1 } });
            s.Presets.Add(new Preset { Name = "Lamp", Role = Role.Lamp, Room = 7, Look = new Look { Brightness = 30, Warmth = 0, Contrast = 0 } });
            s.Presets.Add(new Preset { Name = "Lit", Role = Role.Lit, Room = 90, Look = new Look { Brightness = 60, Warmth = 0, Contrast = 0 } });
            s.Presets.Add(new Preset { Name = "Reading", Role = Role.None, Look = new Look { Brightness = 20, Warmth = 4200, Contrast = 1, Invert = true } });
            return s;
        }

        public Preset ByRole(Role r)
        {
            foreach (var p in Presets) if (p.Role == r) return p;
            return null;
        }

        // ------------------------------------------------------------ load / save

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static Settings Load(IStore st)
        {
            var s = Defaults();
            if (st.Get("General", "Theme") == null && st.Sections().Count == 0) return s;

            s.Theme = Str(st, "General", "Theme", s.Theme);
            s.CameraEnabled = Bool(st, "General", "CameraEnabled", s.CameraEnabled);
            s.AutoEnabled = Bool(st, "General", "AutoEnabled", s.AutoEnabled);
            s.AutoMinutesMains = Int(st, "General", "AutoMinutesMains", s.AutoMinutesMains);
            s.AutoMinutesBattery = Int(st, "General", "AutoMinutesBattery", s.AutoMinutesBattery);
            s.AwayMinutes = Int(st, "General", "AwayMinutes", s.AwayMinutes);
            s.BlankWhileMeasuring = Bool(st, "General", "BlankWhileMeasuring", s.BlankWhileMeasuring);
            s.AutoOnReturn = Bool(st, "General", "AutoOnReturn", s.AutoOnReturn);
            s.AutoOnWake = Bool(st, "General", "AutoOnWake", s.AutoOnWake);
            s.ShowNotes = Bool(st, "General", "ShowNotes", s.ShowNotes);
            s.FullScreenPause = Bool(st, "General", "FullScreenPause", s.FullScreenPause);
            s.IdleDim = Bool(st, "General", "IdleDim", s.IdleDim);
            s.IdleDimMinutes = Int(st, "General", "IdleDimMinutes", s.IdleDimMinutes);
            s.IdleDimLevel = Int(st, "General", "IdleDimLevel", s.IdleDimLevel);
            s.ScreenSample = Bool(st, "General", "ScreenSample", s.ScreenSample);
            s.TameWhitePages = Bool(st, "General", "TameWhitePages", s.TameWhitePages);
            s.ScheduleEnabled = Bool(st, "General", "ScheduleEnabled", s.ScheduleEnabled);
            foreach (string a in HotkeyActions)
            {
                string keys = st.Get("Hotkeys", a);
                if (keys != null) s.Hotkeys[a] = keys;
            }
            s.StartupAction = Str(st, "General", "StartupAction", s.StartupAction);
            s.RestoreOnExit = Bool(st, "General", "RestoreOnExit", s.RestoreOnExit);
            s.WarmthMin = Int(st, "General", "WarmthMin", s.WarmthMin);
            s.WarmthMax = Int(st, "General", "WarmthMax", s.WarmthMax);
            s.FirstRunDone = Bool(st, "General", "FirstRunDone", s.FirstRunDone);
            s.UpdateWeekly = Bool(st, "Updates", "Weekly", s.UpdateWeekly);
            foreach (string part in (st.Get("History", "Points") ?? "").Split(';'))
            {
                string[] f = part.Split(',');
                long ticks; double room; int b;
                if (f.Length == 4 && long.TryParse(f[0], NumberStyles.Integer, Inv, out ticks) && double.TryParse(f[1], NumberStyles.Float, Inv, out room) && int.TryParse(f[2], NumberStyles.Integer, Inv, out b))
                    s.History.Add(new HistoryPoint { Stamp = ticks, Room = room, Brightness = b, Auto = f[3] == "a" });
            }
            s.UpdateNotified = Str(st, "Updates", "Notified", s.UpdateNotified);
            DateTime last;
            if (DateTime.TryParse(st.Get("Updates", "LastCheck") ?? "", Inv, DateTimeStyles.RoundtripKind, out last)) s.LastUpdateCheck = last;
            s.ScreenLightAt100 = Dbl(st, "Screen", "LightAt100", s.ScreenLightAt100);
            s.ScreenLightTaught = Bool(st, "Screen", "Taught", s.ScreenLightTaught);
            s.Last = ReadLook(st, "Last", s.Last);
            string pos = st.Get("Flyout", "Position");
            if (!string.IsNullOrEmpty(pos))
            {
                string[] xy = pos.Split(',');
                int px, py;
                if (xy.Length == 2 && int.TryParse(xy[0], NumberStyles.Integer, Inv, out px) && int.TryParse(xy[1], NumberStyles.Integer, Inv, out py))
                    s.FlyoutPosition = new System.Drawing.Point(px, py);
            }

            var presets = new List<Preset>();
            var learned = new List<LearnedPoint>();
            foreach (string sec in st.Sections())
            {
                if (sec.StartsWith("Preset.", StringComparison.OrdinalIgnoreCase))
                {
                    var p = new Preset();
                    p.Name = Str(st, sec, "Name", "Preset");
                    Role r;
                    p.Role = Enum.TryParse(Str(st, sec, "Role", "None"), true, out r) ? r : Role.None;
                    p.Room = Dbl(st, sec, "Room", 0);
                    p.RecordedHdr = Bool(st, sec, "RecordedHdr", false);
                    p.HdrAction = Int(st, sec, "HdrAction", -1);
                    p.Look = ReadLook(st, sec, new Look());
                    presets.Add(p);
                }
                else if (sec.StartsWith("Rule.", StringComparison.OrdinalIgnoreCase))
                {
                    var r = new AppRule { App = Str(st, sec, "App", ""), Action = Str(st, sec, "Action", "Invert"), FullScreenOnly = Bool(st, sec, "FullScreenOnly", false) };
                    if (r.App.Length > 0) s.Rules.Add(r);
                }
                else if (sec.StartsWith("Schedule.", StringComparison.OrdinalIgnoreCase))
                    s.Schedule.Add(new ScheduleEntry { Minutes = Int(st, sec, "Minutes", 0), Preset = Str(st, sec, "Preset", "") });
                else if (sec.StartsWith("Learned.", StringComparison.OrdinalIgnoreCase))
                {
                    var l = new LearnedPoint();
                    l.Room = Dbl(st, sec, "Room", 0);
                    l.Hdr = Bool(st, sec, "Hdr", false);
                    l.Stamp = (long)Dbl(st, sec, "Stamp", 0);
                    l.Look = ReadLook(st, sec, new Look());
                    learned.Add(l);
                }
            }
            if (presets.Count > 0)
            {
                // Dark, Lamp and Lit always exist.
                foreach (Role r in new[] { Role.Dark, Role.Lamp, Role.Lit })
                    if (!presets.Exists(p => p.Role == r)) presets.Add(s.ByRole(r));
                s.Presets = presets;
            }
            s.Learned = learned;

            string rb = st.Get("Restore", "Brightness"), rh = st.Get("Restore", "Hdr");
            int v;
            if (rb != null && int.TryParse(rb, NumberStyles.Integer, Inv, out v)) s.RestoreBrightness = v;
            if (rh != null && int.TryParse(rh, NumberStyles.Integer, Inv, out v)) s.RestoreHdr = v;
            return s;
        }

        public void Save(IStore st)
        {
            st.Set("General", "Theme", Theme);
            st.Set("General", "CameraEnabled", B(CameraEnabled));
            st.Set("General", "AutoEnabled", B(AutoEnabled));
            st.Set("General", "AutoMinutesMains", AutoMinutesMains.ToString(Inv));
            st.Set("General", "AutoMinutesBattery", AutoMinutesBattery.ToString(Inv));
            st.Set("General", "AwayMinutes", AwayMinutes.ToString(Inv));
            st.Set("General", "BlankWhileMeasuring", B(BlankWhileMeasuring));
            st.Set("General", "AutoOnReturn", B(AutoOnReturn));
            st.Set("General", "AutoOnWake", B(AutoOnWake));
            st.Set("General", "ShowNotes", B(ShowNotes));
            st.Set("General", "FullScreenPause", B(FullScreenPause));
            st.Set("General", "IdleDim", B(IdleDim));
            st.Set("General", "IdleDimMinutes", IdleDimMinutes.ToString(Inv));
            st.Set("General", "IdleDimLevel", IdleDimLevel.ToString(Inv));
            st.Set("General", "ScreenSample", B(ScreenSample));
            st.Set("General", "TameWhitePages", B(TameWhitePages));
            st.Set("General", "ScheduleEnabled", B(ScheduleEnabled));
            foreach (var kv in Hotkeys) st.Set("Hotkeys", kv.Key, kv.Value ?? "");
            st.Set("General", "StartupAction", StartupAction);
            st.Set("General", "RestoreOnExit", B(RestoreOnExit));
            st.Set("General", "WarmthMin", WarmthMin.ToString(Inv));
            st.Set("General", "WarmthMax", WarmthMax.ToString(Inv));
            st.Set("General", "FirstRunDone", B(FirstRunDone));
            st.Set("Updates", "Weekly", B(UpdateWeekly));
            var hist = new System.Text.StringBuilder();
            foreach (var h in History)
                hist.Append(hist.Length > 0 ? ";" : "").Append(h.Stamp.ToString(Inv)).Append(',').Append(h.Room.ToString("0.###", Inv))
                    .Append(',').Append(h.Brightness.ToString(Inv)).Append(',').Append(h.Auto ? "a" : "m");
            st.Set("History", "Points", hist.ToString());
            st.Set("Updates", "Notified", UpdateNotified);
            st.Set("Updates", "LastCheck", LastUpdateCheck == DateTime.MinValue ? "" : LastUpdateCheck.ToString("o", Inv));
            st.Set("Screen", "LightAt100", ScreenLightAt100.ToString("0.###", Inv));
            st.Set("Screen", "Taught", B(ScreenLightTaught));
            WriteLook(st, "Last", Last);
            st.Set("Flyout", "Position", FlyoutPosition.HasValue ? FlyoutPosition.Value.X.ToString(Inv) + "," + FlyoutPosition.Value.Y.ToString(Inv) : "");

            foreach (string sec in st.Sections())
                if (sec.StartsWith("Preset.", StringComparison.OrdinalIgnoreCase) || sec.StartsWith("Learned.", StringComparison.OrdinalIgnoreCase)
                    || sec.StartsWith("Rule.", StringComparison.OrdinalIgnoreCase) || sec.StartsWith("Schedule.", StringComparison.OrdinalIgnoreCase))
                    st.DeleteSection(sec);
            for (int i = 0; i < Rules.Count; i++)
            {
                string sec = "Rule." + (i + 1);
                st.Set(sec, "App", Rules[i].App);
                st.Set(sec, "Action", Rules[i].Action);
                st.Set(sec, "FullScreenOnly", B(Rules[i].FullScreenOnly));
            }
            for (int i = 0; i < Schedule.Count; i++)
            {
                string sec = "Schedule." + (i + 1);
                st.Set(sec, "Minutes", Schedule[i].Minutes.ToString(Inv));
                st.Set(sec, "Preset", Schedule[i].Preset);
            }
            for (int i = 0; i < Presets.Count; i++)
            {
                var p = Presets[i];
                string sec = "Preset." + (i + 1);
                st.Set(sec, "Name", p.Name);
                st.Set(sec, "Role", p.Role.ToString());
                if (p.Role != Role.None)
                {
                    st.Set(sec, "Room", p.Room.ToString("0.###", Inv));
                    st.Set(sec, "RecordedHdr", B(p.RecordedHdr));
                }
                st.Set(sec, "HdrAction", p.HdrAction.ToString(Inv));
                WriteLook(st, sec, p.Look);
            }
            for (int i = 0; i < Learned.Count; i++)
            {
                var l = Learned[i];
                string sec = "Learned." + (i + 1);
                st.Set(sec, "Room", l.Room.ToString("0.###", Inv));
                st.Set(sec, "Hdr", B(l.Hdr));
                st.Set(sec, "Stamp", l.Stamp.ToString(Inv));
                WriteLook(st, sec, l.Look);
            }

            if (RestoreBrightness.HasValue || RestoreHdr.HasValue)
            {
                if (RestoreBrightness.HasValue) st.Set("Restore", "Brightness", RestoreBrightness.Value.ToString(Inv));
                if (RestoreHdr.HasValue) st.Set("Restore", "Hdr", RestoreHdr.Value.ToString(Inv));
            }
            else st.DeleteSection("Restore");
            st.Flush();
        }

        static Look ReadLook(IStore st, string sec, Look fallback)
        {
            return new Look
            {
                Brightness = Dbl(st, sec, "Brightness", fallback.Brightness),
                Warmth = Dbl(st, sec, "Warmth", fallback.Warmth),
                Contrast = Dbl(st, sec, "Contrast", fallback.Contrast),
                Invert = Bool(st, sec, "Invert", fallback.Invert),
            };
        }

        static void WriteLook(IStore st, string sec, Look l)
        {
            st.Set(sec, "Brightness", l.Brightness.ToString("0.#", Inv));
            st.Set(sec, "Warmth", Math.Round(l.Warmth).ToString(Inv));
            st.Set(sec, "Contrast", Math.Round(l.Contrast).ToString(Inv));
            st.Set(sec, "Invert", B(l.Invert));
        }

        static string B(bool b) { return b ? "1" : "0"; }
        static string Str(IStore st, string s, string k, string d) { string v = st.Get(s, k); return v ?? d; }
        static bool Bool(IStore st, string s, string k, bool d) { string v = st.Get(s, k); return v == null ? d : v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); }
        static int Int(IStore st, string s, string k, int d) { int r; return int.TryParse(st.Get(s, k), NumberStyles.Integer, Inv, out r) ? r : d; }
        static double Dbl(IStore st, string s, string k, double d) { double r; return double.TryParse(st.Get(s, k), NumberStyles.Float, Inv, out r) ? r : d; }
    }
}
