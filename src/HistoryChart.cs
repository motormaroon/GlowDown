using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GlowDown
{
    // The Learning tab's 24-hour chart. Static, so it can also be drawn without a running
    // controller (GlowDown.exe --render-notes, with sample readings).
    static class HistoryChart
    {
        // Room readings over the last day on a log scale (eyes adapt that way too), with the
        // Dark, Lamp and Lit levels as lines. Filled dots: Auto; rings: Match room now;
        // small x along the bottom: readings that failed. Monochrome, like everything else.
        public static void Draw(Graphics g, Rectangle r, Theme t, Font font, Font small, float scale, List<Preset> presets, List<HistoryPoint> history, DateTime now)
        {
            Func<int, int> S = v => (int)Math.Round(v * scale);
            long end = now.Ticks, start = now.AddHours(-Settings.HistoryHours).Ticks;
            const double lo = 0.5, hi = 300;
            int labelW = S(58), axisH = S(26);
            var plot = new Rectangle(r.X + labelW, r.Y + S(6), r.Width - labelW - S(8), r.Height - axisH - S(6));
            Func<double, float> yOf = v => plot.Bottom - (float)((Math.Log10(Math.Max(lo, Math.Min(hi, v))) - Math.Log10(lo)) / (Math.Log10(hi) - Math.Log10(lo)) * plot.Height);
            Func<long, float> xOf = tk => plot.X + (float)((tk - start) / (double)(end - start) * plot.Width);
            var old = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var frame = new Pen(t.Line))
            using (var level = new Pen(t.Line) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash })
            using (var ink = new SolidBrush(t.Text))
            using (var ring = new Pen(t.Text, Math.Max(1.2f, 1.5f * scale)))
            using (var dim = new Pen(t.Dim, Math.Max(1.2f, 1.5f * scale)))
            {
                g.DrawRectangle(frame, plot);
                var flags = TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
                foreach (var p in presets)
                {
                    if (p.Role == Role.None) continue;
                    float py = yOf(p.Room);
                    g.DrawLine(level, plot.X, py, plot.Right, py);
                    TextRenderer.DrawText(g, p.Name, small, new Rectangle(r.X, (int)py - S(12), labelW - S(8), S(24)), t.Dim, flags);
                }
                // Hour marks every 6 hours, labelled in local time.
                var local = now.ToLocalTime();
                var mark = new DateTime(local.Year, local.Month, local.Day, local.Hour - local.Hour % 6, 0, 0, DateTimeKind.Local);
                for (int i = 0; i < 5; i++, mark = mark.AddHours(-6))
                {
                    long tk = mark.ToUniversalTime().Ticks;
                    if (tk < start) break;
                    float px = xOf(tk);
                    g.DrawLine(frame, px, plot.Bottom, px, plot.Bottom + S(5));
                    TextRenderer.DrawText(g, mark.ToString("HH:mm"), small, new Rectangle((int)px - S(40), plot.Bottom + S(4), S(80), axisH - S(4)), t.Dim,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.SingleLine);
                }
                int shown = 0;
                float d = Math.Max(5f, 7f * scale);
                foreach (var h in history)
                {
                    if (h.Stamp < start) continue;
                    float px = xOf(h.Stamp);
                    shown++;
                    if (h.Room < 0)
                    {
                        float k = d / 2, py = plot.Bottom - d;
                        g.DrawLine(dim, px - k, py - k, px + k, py + k);
                        g.DrawLine(dim, px - k, py + k, px + k, py - k);
                    }
                    else if (h.Auto) g.FillEllipse(ink, px - d / 2, yOf(h.Room) - d / 2, d, d);
                    else g.DrawEllipse(ring, px - d / 2, yOf(h.Room) - d / 2, d, d);
                }
                if (shown == 0)
                    TextRenderer.DrawText(g, "No readings in the last 24 hours.", font, plot, t.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
            g.SmoothingMode = old;
        }

        // Sample readings for offscreen checks: a dark evening, a lamp for an hour, a failed reading.
        public static List<HistoryPoint> Sample(DateTime now)
        {
            var list = new List<HistoryPoint>();
            var rnd = new Random(7);
            for (int m = 24 * 60; m > 0; m -= 10)
            {
                var at = now.AddMinutes(-m);
                double room = m > 14 * 60 ? 90 + rnd.NextDouble() * 30 : (m > 5 * 60 && m < 6 * 60 ? 8 + rnd.NextDouble() * 2 : 1 + rnd.NextDouble());
                list.Add(new HistoryPoint { Stamp = at.Ticks, Room = m == 200 ? -1 : room, Auto = m % 120 != 0, Brightness = 25 });
            }
            return list;
        }
    }
}
