using System;
using System.Collections.Generic;
using System.Globalization;

namespace GlowDown
{
    // Turns a room reading into a look, and learns from the user's nudges.
    static class Matcher
    {
        // Below this net reading the room counts as dark: the camera's colour reading
        // then shows the screen's own light, not the room's.
        public const double DarkLevel = 3.0;
        // Readings below this sit on the camera's black floor, where its numbers aren't
        // reliable; they all count as this value.
        public const double Floor = 2.0;
        // Points closer than this on the log scale (about 15 %) are merged.
        public const double MergeDistance = 0.06;
        public const int MaxPoints = 12;

        public static double X(double room) { return Math.Log10(Math.Max(room, Floor)); }

        // The room's own light: the reading minus the screen's estimated share.
        // Content light (linear) of a typical screen, which the screen-light figure is for.
        // Teach's mid-grey patch (128) gives 0.216; a white page about 0.9, a dark app 0.02-0.05.
        public const double TypicalContent = 0.2, GreyPatch = 0.216;

        public static double NetRoom(Reading r, Settings s, Look applied) { return NetRoom(r, s, applied, null); }

        // content: the screen sample's light (linear 0..1), when known.
        public static double NetRoom(Reading r, Settings s, Look applied, double? content)
        {
            if (r.Blanked) return r.Scene;
            double what = content.HasValue ? ColorMath.Clamp(content.Value / TypicalContent, 0.15, 4.5) : 1;
            double hw = Math.Max(0, applied.Brightness) / 100.0;
            double screen = s.ScreenLightAt100 * (0.1 + 0.9 * hw)
                          * ColorMath.ExtraDimFactor(applied.Brightness) * ColorMath.WhiteLevel(applied.Contrast) * what;
            // Never take away more than 60 %: an overestimated screen share must not turn a
            // lamp-lit room into "dark". In a dark room the result is under the floor either way.
            return Math.Max(r.Scene - screen, r.Scene * 0.4);
        }

        sealed class Point
        {
            public double X;
            public Look Look;
            public string Name;
        }

        static List<Point> Points(Settings s, bool hdr)
        {
            var all = new List<Point>();
            var same = new List<Point>();
            foreach (var p in s.Presets)
            {
                if (p.Role == Role.None) continue;
                var pt = new Point { X = X(p.Room), Look = p.Look, Name = p.Name };
                all.Add(pt);
                if (p.RecordedHdr == hdr) same.Add(pt);
            }
            foreach (var l in s.Learned)
            {
                var pt = new Point { X = X(l.Room), Look = l.Look, Name = null };
                all.Add(pt);
                if (l.Hdr == hdr) same.Add(pt);
            }
            var list = same.Count > 0 ? same : all;
            list.Sort((a, b) => a.X.CompareTo(b.X));
            return list;
        }

        // The look for a room reading. Warmth is resolved to kelvin; invert is left off.
        public static Look Blend(Settings s, double room, double roomKelvin, bool hdr, out string where)
        {
            var pts = Points(s, hdr);
            double x = X(room);
            Point a, b; double t;
            if (x <= pts[0].X) { a = b = pts[0]; t = 0; }
            else if (x >= pts[pts.Count - 1].X) { a = b = pts[pts.Count - 1]; t = 0; }
            else
            {
                int i = 1;
                while (pts[i].X < x) i++;
                a = pts[i - 1]; b = pts[i];
                t = (x - a.X) / (b.X - a.X);
            }

            double ka = Warmth(s, a.Look, room, roomKelvin), kb = Warmth(s, b.Look, room, roomKelvin);
            double mired = 1e6 / ka + (1e6 / kb - 1e6 / ka) * t;
            var look = new Look
            {
                Brightness = a.Look.Brightness + (b.Look.Brightness - a.Look.Brightness) * t,
                Contrast = a.Look.Contrast + (b.Look.Contrast - a.Look.Contrast) * t,
                Warmth = 1e6 / mired,
                Invert = false,
            };
            where = Describe(a, b, t);
            return look;
        }

        static string Describe(Point a, Point b, double t)
        {
            Point near = t < 0.5 ? a : b;
            if (a == b || t < 0.1 || t > 0.9) return near.Name ?? "a learned level";
            if (a.Name != null && b.Name != null) return "between " + a.Name + " and " + b.Name;
            return "near " + (near.Name ?? "a learned level");
        }

        // A point's warmth in kelvin. "Follow the room" uses the camera's colour when the
        // room isn't dark (within the user's limits), and the Dark preset's warmth when it is.
        public static double Warmth(Settings s, Look look, double room, double roomKelvin)
        {
            if (look.Warmth > 0) return look.Warmth;
            if (room >= DarkLevel && roomKelvin > 0) return ColorMath.Clamp(roomKelvin, s.WarmthMin, s.WarmthMax);
            var dark = s.ByRole(Role.Dark);
            return dark != null && dark.Look.Warmth > 0 ? dark.Look.Warmth : s.WarmthMin;
        }

        // ------------------------------------------------------------ learning

        // A copy of everything Learn can change, for Undo.
        public sealed class Snapshot
        {
            internal List<Look> PresetLooks = new List<Look>();
            internal List<LearnedPoint> Learned = new List<LearnedPoint>();
        }

        public static Snapshot Take(Settings s)
        {
            var snap = new Snapshot();
            foreach (var p in s.Presets) snap.PresetLooks.Add(p.Look.Clone());
            foreach (var l in s.Learned) snap.Learned.Add(new LearnedPoint { Room = l.Room, Hdr = l.Hdr, Stamp = l.Stamp, Look = l.Look.Clone() });
            return snap;
        }

        public static void Restore(Settings s, Snapshot snap)
        {
            for (int i = 0; i < s.Presets.Count && i < snap.PresetLooks.Count; i++) s.Presets[i].Look = snap.PresetLooks[i];
            s.Learned = snap.Learned;
        }

        // Saves a look to a preset on purpose (right-click "Save current settings as …").
        // A room preset keeps its room reading; its neighbours move if brightness would
        // otherwise fall as the room gets brighter. Other presets take the look as it is.
        public static void SaveTo(Settings s, Preset p, Look wanted, bool warmthChanged)
        {
            if (p.Role == Role.None)
            {
                p.Look = wanted.Clone();
                return;
            }
            p.Look.Brightness = wanted.Brightness;
            p.Look.Contrast = Math.Round(wanted.Contrast);
            if (warmthChanged) p.Look.Warmth = wanted.Warmth;
            p.Look.Invert = false;
            KeepOrdered(s, p.RecordedHdr, X(p.Room), p.Look);
        }

        // Teach GlowDown: a room preset gets a measured room reading and the look chosen for it.
        // Learned points near the new reading are dropped: the taught point replaces them.
        public static void Teach(Settings s, Preset p, double room, bool hdr, Look look)
        {
            p.Room = Math.Max(room, 0.1);
            p.RecordedHdr = hdr;
            p.Look = look.Clone();
            p.Look.Contrast = Math.Round(p.Look.Contrast);
            p.Look.Invert = false;
            double x = X(p.Room);
            s.Learned.RemoveAll(l => l.Hdr == hdr && Math.Abs(X(l.Room) - x) < MergeDistance);
            KeepOrdered(s, hdr, x, p.Look);
        }

        // The screen's own light at 100 %, from a reading over a black screen and one over a
        // mid-grey screen at the given look. Null when the difference is too small to trust.
        public static double? ScreenLight(double black, double grey, Look applied)
        {
            double hw = Math.Max(0, applied.Brightness) / 100.0;
            double share = (0.1 + 0.9 * hw) * ColorMath.ExtraDimFactor(applied.Brightness) * ColorMath.WhiteLevel(applied.Contrast);
            double diff = grey - black;
            if (share < 0.05 || diff <= 0.05) return null;
            // Scaled from the grey patch to typical content, the figure NetRoom works with.
            return ColorMath.Clamp(diff / share * TypicalContent / GreyPatch, 0.3, 30);
        }

        // Records that at this room reading the user wants this look. Returns a description.
        public static string Learn(Settings s, double room, bool hdr, Look wanted, bool warmthChanged)
        {
            double x = X(room);
            Look target = null;
            string what;

            Preset nearPreset = null; double best = MergeDistance;
            foreach (var p in s.Presets)
                if (p.Role != Role.None && p.RecordedHdr == hdr && Math.Abs(X(p.Room) - x) < best) { best = Math.Abs(X(p.Room) - x); nearPreset = p; }
            if (nearPreset != null) { target = nearPreset.Look; what = "updated " + nearPreset.Name; }
            else
            {
                LearnedPoint near = null; best = MergeDistance;
                foreach (var l in s.Learned)
                    if (l.Hdr == hdr && Math.Abs(X(l.Room) - x) < best) { best = Math.Abs(X(l.Room) - x); near = l; }
                if (near == null)
                {
                    near = new LearnedPoint { Room = room, Hdr = hdr };
                    s.Learned.Add(near);
                    what = "new level";
                }
                else what = "updated a learned level";
                near.Room = room;
                near.Stamp = DateTime.UtcNow.Ticks;
                target = near.Look;
            }

            double oldWarmth = target.Warmth;
            target.Brightness = wanted.Brightness;
            target.Contrast = Math.Round(wanted.Contrast);
            target.Warmth = warmthChanged ? wanted.Warmth : oldWarmth;
            target.Invert = false;

            KeepOrdered(s, hdr, x, target);
            Trim(s);
            return what;
        }

        // Darker rooms never get a brighter screen than brighter rooms. Contrast has no fixed
        // direction: a dark room may want Crisp (dim text needs it) and a lit one Normal.
        internal static void KeepOrdered(Settings s, bool hdr, double x, Look anchor)
        {
            Action<double, Look> fix = (px, look) =>
            {
                if (look == anchor) return;
                if (px < x)
                {
                    look.Brightness = Math.Min(look.Brightness, anchor.Brightness);
                }
                else if (px > x)
                {
                    look.Brightness = Math.Max(look.Brightness, anchor.Brightness);
                }
            };
            foreach (var p in s.Presets) if (p.Role != Role.None && p.RecordedHdr == hdr) fix(X(p.Room), p.Look);
            foreach (var l in s.Learned) if (l.Hdr == hdr) fix(X(l.Room), l.Look);
        }

        static void Trim(Settings s)
        {
            int taught = 0;
            foreach (var p in s.Presets) if (p.Role != Role.None) taught++;
            while (taught + s.Learned.Count > MaxPoints && s.Learned.Count > 0)
            {
                int oldest = 0;
                for (int i = 1; i < s.Learned.Count; i++) if (s.Learned[i].Stamp < s.Learned[oldest].Stamp) oldest = i;
                s.Learned.RemoveAt(oldest);
            }
        }

        // For people: everything on the camera's black floor reads the same, so say so.
        public static string Show(double room) { return room < Floor ? "under " + Floor.ToString("0", CultureInfo.InvariantCulture) : Format(room); }

        public static string Format(double room) { return room.ToString(room < 10 ? "0.0" : "0", CultureInfo.InvariantCulture); }
    }

    // Decides whether an automatic reading is different enough to act on.
    // A change of 2x or more acts at once; a smaller one (over about 26 %) acts only
    // when the next reading moves the same way; anything smaller is ignored.
    sealed class AutoGate
    {
        public const double Big = 0.301, Small = 0.1; // log10(2), log10(1.26)
        double? lastX;
        int pending;

        public void Reset(double room) { lastX = Matcher.X(room); pending = 0; }
        public void Forget() { lastX = null; pending = 0; }

        public bool ShouldApply(double room)
        {
            double x = Matcher.X(room);
            if (lastX == null) return true;
            double dx = x - lastX.Value;
            int sign = Math.Sign(dx);
            if (Math.Abs(dx) >= Big) return true;
            if (Math.Abs(dx) >= Small)
            {
                if (pending == sign) return true;
                pending = sign;
                return false;
            }
            pending = 0;
            return false;
        }
    }
}
