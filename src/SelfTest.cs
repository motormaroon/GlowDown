using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GlowDown
{
    // Checks that need no hardware: colour maths, settings round trip, matching,
    // learning and the Auto margin. Writes the results next to the exe.
    static class SelfTest
    {
        static readonly StringBuilder Out = new StringBuilder();
        static int failed, passed;

        public static int Run(string file)
        {
            Out.AppendLine("GlowDown " + Program.Version + " self-test");
            Try("colour maths", ColorChecks);
            Try("settings", SettingsChecks);
            Try("matching", MatchChecks);
            Try("learning", LearnChecks);
            Try("auto margin", GateChecks);
            Try("context", ContextChecks);
            Try("updates", UpdateChecks);
            Out.AppendLine(string.Format("{0} passed, {1} failed", passed, failed));
            try { File.WriteAllText(file, Out.ToString()); } catch { }
            Console.Write(Out.ToString());
            return failed == 0 ? 0 : 1;
        }

        static void Try(string name, Action a)
        {
            Out.AppendLine("== " + name);
            try { a(); }
            catch (Exception e) { Check(false, "threw " + e.GetType().Name + ": " + e.Message); }
        }

        static void Check(bool ok, string what)
        {
            if (ok) passed++; else failed++;
            Out.AppendLine((ok ? "  ok    " : "  FAIL  ") + what);
        }

        // sRGB value to linear light, for contrast ratios.
        static double Lin(double v) { v = Math.Max(0, Math.Min(1, v)); return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }

        static bool Near(double a, double b, double tol) { return Math.Abs(a - b) <= tol; }

        static double[] Apply(float[] m, double r, double g, double b)
        {
            var v = new[] { r, g, b, 1, 1 };
            var o = new double[5];
            for (int c = 0; c < 5; c++) for (int k = 0; k < 5; k++) o[c] += v[k] * m[k * 5 + c];
            return o;
        }

        static void ColorChecks()
        {
            Check(ColorMath.IsIdentity(ColorMath.Build(40, 6500, 0, 0)), "a neutral look above 0 % is the identity matrix");
            Check(Near(ColorMath.ExtraDimFactor(-50), 0.25, 1e-9) && ColorMath.ExtraDimFactor(10) == 1, "extra dim: -50 % gives 0.25, positive values 1");
            double r, g, b;
            ColorMath.WarmthGains(3400, out r, out g, out b);
            Check(Near(r, 1, 1e-9) && r > g && g > b && b > 0.3, "3400 K keeps red, lowers green and more so blue");
            var white = Apply(ColorMath.Build(0, 6500, 0, 1), 1, 1, 1);
            Check(white[0] < 0.01 && white[1] < 0.01 && white[2] < 0.01, "invert turns white to black");
            var black = Apply(ColorMath.Build(0, 6500, 0, 1), 0, 0, 0);
            Check(black[0] > 0.99 && black[1] > 0.99 && black[2] > 0.99, "invert turns black to white");
            var soft = Apply(ColorMath.Build(0, 6500, 1, 0), 0, 0, 0);
            Check(soft[0] == 0 && soft[1] == 0 && soft[2] == 0, "soft contrast keeps black at 0 (no lifted blacks)");
            var softWhite = Apply(ColorMath.Build(0, 6500, 2, 0), 1, 1, 1);
            Check(Near(softWhite[0], 0.8, 1e-6), "softer contrast lowers white to 0.8");
            var text = Apply(ColorMath.Build(0, 6500, -1, 0), 0.65, 0.65, 0.65);
            var back = Apply(ColorMath.Build(0, 6500, -1, 0), 0.12, 0.12, 0.12);
            Check(text[0] > 0.68 && back[0] < 0.115, "crisp lifts grey text and darkens a dark background");
            var crispWhite = Apply(ColorMath.Build(0, 6500, -2, 0), 1, 1, 1);
            Check(crispWhite[0] >= 1 && crispWhite[1] >= 1 && crispWhite[2] >= 1, "crisper keeps white at full (it clips, never dims)");
            Check(Near(ColorMath.CrispSlope(-1), 1.1, 1e-9) && Near(ColorMath.CrispSlope(-2), 1.2, 1e-9) && ColorMath.CrispSlope(1) == 1, "crisp slopes are 1.1 and 1.2; soft has none");
            // The five contrast steps should feel evenly spaced: each step changes dim text's
            // contrast ratio (grey 0.65 on 0.12) by a similar factor.
            var ratios = new double[5];
            for (int i = 0; i < 5; i++)
            {
                var m = ColorMath.Build(0, 6500, 2 - i, 0);
                ratios[i] = (Lin(Apply(m, 0.65, 0.65, 0.65)[1]) + 0.05) / (Lin(Apply(m, 0.12, 0.12, 0.12)[1]) + 0.05);
            }
            double minStep = double.MaxValue, maxStep = 0;
            for (int i = 1; i < 5; i++) { double f = ratios[i] / ratios[i - 1]; minStep = Math.Min(minStep, f); maxStep = Math.Max(maxStep, f); }
            Check(minStep > 1.05 && maxStep / minStep < 1.25, "contrast steps are evenly spaced: "
                + string.Join(", ", Array.ConvertAll(ratios, x => x.ToString("0.0"))) + " to 1 from Softer to Crisper");
            Check(Look.ContrastName(-2) == "Crisper" && Look.ContrastName(0) == "Normal" && Look.ContrastName(2) == "Softer", "contrast names run Crisper to Softer");
            Check(ColorMath.Light(50, 0) > ColorMath.Light(0, 0) && ColorMath.Light(0, 0) > ColorMath.Light(-30, 0), "light output ranks brightness levels");
        }

        static void SettingsChecks()
        {
            var s = Settings.Defaults();
            s.Learned.Add(new LearnedPoint { Room = 3.5, Hdr = true, Stamp = 42, Look = new Look { Brightness = 12, Warmth = 3900, Contrast = 1 } });
            s.Theme = "Dark";
            s.RestoreBrightness = 43;
            s.FlyoutPosition = new System.Drawing.Point(1200, -40);
            var a = IniStore.FromText("");
            s.Save(a);
            var back = Settings.Load(IniStore.FromText(a.ToText()));
            Check(back.Theme == "Dark", "theme survives a round trip");
            Check(back.Presets.Count == 4 && back.ByRole(Role.Dark) != null && back.ByRole(Role.Lit).Room == 90, "presets survive a round trip");
            Check(back.Learned.Count == 1 && back.Learned[0].Hdr && back.Learned[0].Look.Warmth == 3900 && back.Learned[0].Stamp == 42, "learned points survive a round trip");
            Check(back.RestoreBrightness == 43 && !back.RestoreHdr.HasValue, "restore values survive a round trip");
            Check(back.FlyoutPosition == new System.Drawing.Point(1200, -40), "the flyout position survives a round trip");
            Check(!Settings.Defaults().FlyoutPosition.HasValue && !Settings.Load(IniStore.FromText("[Flyout]\nPosition=\n")).FlyoutPosition.HasValue, "no saved position means the default corner");
            Check(Near(back.ByRole(Role.Dark).Look.Brightness, -20, 1e-9), "negative brightness survives a round trip");
            var odd = Settings.Load(IniStore.FromText("[General]\nTheme=Light ; comment\n[Preset.1]\nName=Mine\nRole=None\nBrightness=5\n"));
            Check(odd.Theme == "Light" && odd.ByRole(Role.Dark) != null && odd.Presets.Exists(p => p.Name == "Mine"), "a partial INI keeps Dark, Lamp and Lit");
        }

        static void MatchChecks()
        {
            var s = Settings.Defaults();
            string where;
            var dark = Matcher.Blend(s, 0.1, 6200, false, out where);
            Check(Near(dark.Brightness, -20, 1e-9) && Near(dark.Warmth, 3400, 1), "a dark room gives the Dark look (" + where + ")");
            var lit = Matcher.Blend(s, 500, 6100, false, out where);
            Check(Near(lit.Brightness, 60, 1e-9) && Near(lit.Warmth, 6100, 1), "a very bright room gives the Lit look with the room's colour");
            double mid = Math.Sqrt(Matcher.Floor * 7);
            var between = Matcher.Blend(s, mid, 0, false, out where);
            Check(Near(between.Brightness, 5, 0.01), "halfway on the log scale between Dark and Lamp blends halfway (" + where + ")");
            var warm = Matcher.Blend(s, 80, 2900, false, out where);
            Check(Near(warm.Warmth, 3400, 1), "warm room light is clamped to the warmth limit");
            var r = new Reading { Ok = true, Scene = 8, Blanked = true };
            Check(Matcher.NetRoom(r, s, new Look { Brightness = 50 }) == 8, "a blacked-out reading is used as it is");
            Check(Matcher.X(0.4) == Matcher.X(1.9), "readings on the camera's black floor all count as dark");
            r.Blanked = false;
            Check(Matcher.NetRoom(r, s, new Look { Brightness = 100 }) < 8, "the screen's share is subtracted otherwise");
            s.ScreenLightAt100 = 50;
            Check(Near(Matcher.NetRoom(r, s, new Look { Brightness = 100 }), 3.2, 1e-9), "an overestimated screen share takes away at most 60 %");
            s.ScreenLightAt100 = Settings.DefaultScreenLight;
        }

        static void LearnChecks()
        {
            var s = Settings.Defaults();
            Matcher.Learn(s, 3.0, false, new Look { Brightness = 50, Contrast = 0 }, false);
            Check(s.Learned.Count == 1, "a nudge between presets adds a point");
            Check(s.ByRole(Role.Lamp).Look.Brightness >= 50 && s.ByRole(Role.Lit).Look.Brightness >= 50, "brighter rooms are raised to keep the order");
            Check(s.ByRole(Role.Dark).Look.Brightness <= 50, "darker rooms are never brighter than the nudge");
            Check(s.ByRole(Role.Dark).Look.Contrast == -1, "contrast elsewhere is left as it was");
            Matcher.Learn(s, 3.2, false, new Look { Brightness = 45, Contrast = 0 }, false);
            Check(s.Learned.Count == 1 && Near(s.Learned[0].Look.Brightness, 45, 1e-9), "a nudge close to a point replaces it");
            Matcher.Learn(s, 7.2, false, new Look { Brightness = 33, Contrast = 1 }, false);
            Check(s.Learned.Count == 1 && Near(s.ByRole(Role.Lamp).Look.Brightness, 33, 1e-9), "a nudge at a preset's reading updates the preset");
            var snap = Matcher.Take(s);
            Matcher.Learn(s, 20, false, new Look { Brightness = 70 }, false);
            Matcher.Restore(s, snap);
            Check(s.Learned.Count == 1 && Near(s.ByRole(Role.Lit).Look.Brightness, 60, 1e-9), "undo puts everything back");
            for (int i = 0; i < 30; i++) Matcher.Learn(s, 2.2 * Math.Pow(1.3, i), false, new Look { Brightness = i }, false);
            int taught = 0; foreach (var p in s.Presets) if (p.Role != Role.None) taught++;
            Check(taught + s.Learned.Count <= Matcher.MaxPoints, "at most " + Matcher.MaxPoints + " points are kept");
            var sorted = new List<KeyValuePair<double, double>>();
            foreach (var p in s.Presets) if (p.Role != Role.None) sorted.Add(new KeyValuePair<double, double>(p.Room, p.Look.Brightness));
            foreach (var l in s.Learned) sorted.Add(new KeyValuePair<double, double>(l.Room, l.Look.Brightness));
            sorted.Sort((x, y) => x.Key.CompareTo(y.Key));
            bool ordered = true;
            for (int i = 1; i < sorted.Count; i++) if (sorted[i].Value < sorted[i - 1].Value - 1e-9) ordered = false;
            Check(ordered, "after many nudges, brightness still rises with room light");

            // Phase 3: saving on purpose, teaching, the screen-light model.
            s = Settings.Defaults();
            var lamp = s.ByRole(Role.Lamp);
            Matcher.SaveTo(s, lamp, new Look { Brightness = 70, Warmth = 3000, Contrast = -1, Invert = true }, false);
            Check(Near(lamp.Room, 7, 1e-9) && Near(lamp.Look.Brightness, 70, 1e-9) && lamp.Look.Warmth == 0 && !lamp.Look.Invert,
                "save to a room preset keeps its room reading, keeps warmth following the room, never inverts");
            Check(s.ByRole(Role.Lit).Look.Brightness >= 70, "save to a room preset raises brighter points to keep the order");
            var reading = s.Presets.Find(p => p.Role == Role.None);
            Matcher.SaveTo(s, reading, new Look { Brightness = 12, Warmth = 3900, Contrast = 2, Invert = true }, true);
            Check(reading.Look.Invert && Near(reading.Look.Warmth, 3900, 1e-9), "save to a favourite takes the look as it is");
            s = Settings.Defaults();
            s.Learned.Add(new LearnedPoint { Room = 4.4, Look = new Look { Brightness = 5 } });
            s.Learned.Add(new LearnedPoint { Room = 20, Look = new Look { Brightness = 50 } });
            Matcher.Teach(s, s.ByRole(Role.Lamp), 4.5, false, new Look { Brightness = 20, Warmth = 0 });
            Check(Near(s.ByRole(Role.Lamp).Room, 4.5, 1e-9) && s.Learned.Count == 1, "teaching sets the room reading and drops learned points next to it");
            Check(Matcher.ScreenLight(0.5, 1.7, new Look { Brightness = 30 }) > 2.5 && Matcher.ScreenLight(0.5, 0.52, new Look { Brightness = 30 }) == null,
                "screen light comes from grey minus black, and a tiny difference is ignored");
        }

        static void ContextChecks()
        {
            var g = new ForegroundGate();
            var t0 = new DateTime(2026, 1, 1, 20, 0, 0);
            var vlc = new Foreground { App = "vlc", FullScreen = true };
            Check(!g.Observe(vlc, t0) && !g.Observe(vlc, t0.AddSeconds(2)), "a new app in front waits 3 s");
            Check(g.Observe(vlc, t0.AddSeconds(3.1)) && g.Active.App == "vlc", "and counts after 3 s");
            Check(!g.Observe(new Foreground { App = "explorer" }, t0.AddSeconds(4)) && !g.Observe(vlc, t0.AddSeconds(5)), "a quick Alt+Tab away and back changes nothing");
            Check(!g.Observe(null, t0.AddSeconds(20)) && g.Active.App == "vlc", "GlowDown's own windows keep what's active");

            var w = new WhiteGate();
            Check(!w.Observe(0.9) && w.Observe(0.9) && w.Active, "white pages: on after two bright samples");
            Check(!w.Observe(0.6) && !w.Observe(0.6) && w.Active, "and stays on between 0.55 and 0.70");
            Check(!w.Observe(0.3) && w.Observe(0.3) && !w.Active, "and goes off after two dark samples");

            uint mods, vk;
            Check(Hotkeys.Parse("Ctrl+Alt+PageUp", out mods, out vk) && mods == (Native.MOD_CONTROL | Native.MOD_ALT) && vk == (uint)System.Windows.Forms.Keys.PageUp, "hotkey text parses");
            Check(Hotkeys.Format(System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Alt | System.Windows.Forms.Keys.D5, false) == "Ctrl+Alt+5"
                && Hotkeys.Parse("Ctrl+Alt+5", out mods, out vk) && vk == (uint)System.Windows.Forms.Keys.D5, "hotkey text round trip");
            Check(Hotkeys.Format(System.Windows.Forms.Keys.Shift | System.Windows.Forms.Keys.A, false) == null && !Hotkeys.Parse("M", out mods, out vk), "plain typing is never a hotkey");
            foreach (var kv in Settings.DefaultHotkeys())
                if (kv.Value.Length > 0 && !Hotkeys.Parse(kv.Value, out mods, out vk)) Check(false, "default hotkey parses: " + kv.Value);

            var list = new List<ScheduleEntry> { new ScheduleEntry { Minutes = 7 * 60, Preset = "Lit" }, new ScheduleEntry { Minutes = 19 * 60, Preset = "Lamp" } };
            Check(Controller.Current(list, 12 * 60).Preset == "Lit" && Controller.Current(list, 20 * 60).Preset == "Lamp" && Controller.Current(list, 3 * 60).Preset == "Lamp",
                "schedule: the latest time before now, else yesterday's last");

            var s = Settings.Defaults();
            var r = new Reading { Ok = true, Scene = 10 };
            double typical = Matcher.NetRoom(r, s, new Look { Brightness = 100 }, Matcher.TypicalContent);
            Check(Near(typical, Matcher.NetRoom(r, s, new Look { Brightness = 100 }), 1e-9), "typical content gives the usual screen share");
            Check(Matcher.NetRoom(r, s, new Look { Brightness = 100 }, 0.9) < typical && Matcher.NetRoom(r, s, new Look { Brightness = 100 }, 0.02) > typical,
                "a white screen adds more of the reading, a dark one less");

            s.Rules.Add(new AppRule { App = "vlc", Action = "HdrOn", FullScreenOnly = true });
            s.Schedule.Add(new ScheduleEntry { Minutes = 425, Preset = "Lamp" });
            s.Hotkeys["Pause"] = "Ctrl+Alt+F9";
            s.History.Add(new HistoryPoint { Stamp = 638000000000000000L, Room = 1.5, Brightness = 25, Auto = true });
            s.History.Add(new HistoryPoint { Stamp = 638000000100000000L, Room = -1, Brightness = 25 });
            s.IdleDimLevel = 0;
            var a = IniStore.FromText("");
            s.Save(a);
            var back = Settings.Load(IniStore.FromText(a.ToText()));
            Check(back.Rules.Count == 1 && back.Rules[0].FullScreenOnly && back.Rules[0].Action == "HdrOn" && back.Schedule.Count == 1 && back.Schedule[0].Minutes == 425
                && back.Hotkeys["Pause"] == "Ctrl+Alt+F9" && back.IdleDimLevel == 0, "rules, schedule, hotkeys and idle dim survive a save and load");
            Check(back.History.Count == 2 && back.History[0].Auto && Near(back.History[0].Room, 1.5, 1e-9) && back.History[0].Brightness == 25
                && back.History[1].Room < 0 && !back.History[1].Auto, "the reading history survives a save and load");
        }

        static void UpdateChecks()
        {
            Check(Updates.ParseTag("v1.2.3").Equals(new Version(1, 2, 3)) && Updates.ParseTag("0.2").Equals(new Version(0, 2, 0))
                && Updates.ParseTag("v1.0.0-beta.2").Equals(new Version(1, 0, 0)) && Updates.ParseTag("latest") == null, "release tags parse");
            Check(Updates.Current.Equals(Updates.ParseTag(Program.Version)), "this version reads as " + Program.Version);

            string dir = Path.Combine(Path.GetTempPath(), "GlowDown-selftest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string setup = Path.Combine(dir, "GlowDown-Setup-99.0.0.exe");
                File.WriteAllBytes(setup, Encoding.ASCII.GetBytes("not really an installer"));
                string sums = Path.Combine(dir, "SHA256SUMS.txt");
                File.WriteAllText(sums, Updates.Sha256(setup) + "  GlowDown-Setup-99.0.0.exe\n0000000000000000000000000000000000000000000000000000000000000000  GlowDown-99.0.0-portable.zip\n");
                Func<string, string> url = f => new Uri(f).AbsoluteUri.Replace("\\", "\\\\").Replace("\"", "\\\"");
                string json = "{\"tag_name\":\"v99.0.0\",\"html_url\":\"https://example.org/r\",\"body\":\"notes\",\"assets\":["
                    + "{\"name\":\"GlowDown-99.0.0-portable.zip\",\"browser_download_url\":\"https://example.org/z\"},"
                    + "{\"name\":\"GlowDown-Setup-99.0.0.exe\",\"browser_download_url\":\"" + url(setup) + "\"},"
                    + "{\"name\":\"SHA256SUMS.txt\",\"browser_download_url\":\"" + url(sums) + "\"}]}";
                var r = Updates.Parse(json);
                Check(r != null && r.Version.Equals(new Version(99, 0, 0)) && r.SetupName == "GlowDown-Setup-99.0.0.exe" && r.ZipUrl != null && r.SumsUrl != null && Updates.IsNewer(r),
                    "a release's version and files are read, and it counts as newer");
                Check(Updates.Parse("{\"tag_name\":\"nightly\"}") == null && Updates.Parse("not json") == null, "unusable release information is refused");
                Check(!Updates.IsNewer(Updates.Parse("{\"tag_name\":\"v0.0.1\",\"assets\":[]}")), "an older release isn't offered");
                var newest = Updates.Newest("[{\"tag_name\":\"v99.0.0\",\"draft\":true},{\"tag_name\":\"v2.0.0\",\"prerelease\":true},{\"tag_name\":\"v1.0.0\"}]");
                Check(newest != null && newest.Version.Equals(new Version(2, 0, 0)) && Updates.Newest("[]") == null,
                    "update discovery includes published prereleases and skips drafts");

                string error;
                string got = Updates.DownloadVerified(r, Path.Combine(dir, "dl"), out error);
                Check(got != null && File.Exists(got) && error == null, "a download that matches its checksum is kept" + (error != null ? " (" + error + ")" : ""));
                File.WriteAllBytes(setup, Encoding.ASCII.GetBytes("tampered"));
                got = Updates.DownloadVerified(r, Path.Combine(dir, "dl"), out error);
                Check(got == null && error != null && !File.Exists(Path.Combine(dir, "dl", "GlowDown-Setup-99.0.0.exe")), "a download that doesn't match is refused and deleted");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        static void GateChecks()
        {
            var g = new AutoGate();
            Check(g.ShouldApply(5), "the first reading always applies");
            g.Reset(5);
            Check(g.ShouldApply(11), "a 2x change applies at once");
            Check(!g.ShouldApply(5.5), "a 10 % change is ignored");
            Check(!g.ShouldApply(6.6), "a 32 % change waits for the next reading");
            Check(g.ShouldApply(6.7), "and applies when the next reading agrees");
            g.Reset(5);
            Check(!g.ShouldApply(6.6) && !g.ShouldApply(3.8), "a change that reverses doesn't apply");
        }
    }
}
