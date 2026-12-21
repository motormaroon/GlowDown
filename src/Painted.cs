using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GlowDown
{
    // A window whose controls GlowDown paints itself: the flyout, Settings, Teach GlowDown and the
    // first-run pages. Painting by hand keeps every surface to the same rules (docs/ui.md): neutral
    // colours only, state shown by fill, outline, weight and a check mark, semibold text that stays
    // legible when the screen is dimmed and warmed, and sharp drawing at any scaling.
    //
    // Mouse: click, drag sliders, the wheel moves the slider under the pointer, right-click opens an
    // item's own menu. Keys: Tab and Shift+Tab move, arrows and Page Up/Down change the focused
    // control, Space or Enter presses it, Esc closes.
    abstract class Painted : Form
    {
        protected enum Kind { Button, Toggle, Slider, Segments, Check, Label, Row, Custom }

        protected sealed class Item
        {
            public Kind Kind;
            public Rectangle R;
            public string Text;
            public bool On, Primary, Enabled = true, NoCheck;
            public Action Click;
            public Action RightClick;
            // labels
            public bool Wrap, Heading, Dim;
            // sliders
            public double Min, Max, Value, Step = 1, Wheel = 1;
            public double ZoneEnd = double.NaN;     // brightness: the extra-dim zone runs from Min to here
            public bool WarmGradient;
            public Func<double, string> Format;
            public Action<double, bool> Changed;   // value, final
            public Rectangle Track;
            public int LabelWidth;                  // sliders and side-labelled segments
            // segments
            public string[] Segments;
            public bool LabelAbove;                 // segments use the full width; the label sits on the line above
            public int Selected;
            public Action<int> Pick;
            // table rows
            public string[] Cells;
            public float[] CellWidths;              // fractions of the row's width
            // custom drawing (charts); never takes focus
            public Action<Graphics, Rectangle> Draw;

            public bool Focusable { get { return Enabled && Kind != Kind.Label && Kind != Kind.Custom; } }
        }

        protected Theme t;
        protected Font font, bold, title, small;
        protected float scale = 1;
        protected readonly List<Item> items = new List<Item>();
        protected int hot = -1, focus = -1, dragging = -1;
        protected bool keyboard, menuOpen;
        readonly Timer commit = new Timer { Interval = 600 };
        Item pendingCommit;
        protected const int LineH = 31;

        protected Painted(Theme theme)
        {
            t = theme;
            KeyPreview = true;
            DoubleBuffered = true;
            MaximizeBox = false;
            BackColor = t.Back;
            font = Theme.UiFont(13.5f, false);
            bold = Theme.UiFont(13.5f, true);
            title = Theme.UiFont(15f, true);
            small = Theme.UiFont(11.5f, false);
            commit.Tick += delegate { commit.Stop(); Commit(); };
        }

        // Lays out every item for the current scale and sets the client size.
        protected abstract void Build();

        // Anything drawn that isn't an item: headings, info lines, separators.
        protected virtual void PaintExtras(Graphics g) { }

        protected virtual void OnEscape() { Close(); }

        protected int S(double v) { return (int)Math.Round(v * scale); }

        protected Item Add(Item it) { items.Add(it); return it; }

        protected void Rebuild()
        {
            int keep = focus;
            items.Clear();
            Build();
            focus = Math.Min(keep, items.Count - 1);
            hot = -1;
            Invalidate();
        }

        protected void SetTheme(Theme theme)
        {
            t = theme;
            BackColor = t.Back;
            if (IsHandleCreated) Theme.TitleBar(this, t);
            Rebuild();
        }

        protected void UseScaleOf(IntPtr handle) { scale = Theme.Scale(handle); }

        // Paints the window into an image without showing it (for docs and checks: nothing else
        // on the screen can end up in the picture).
        public Bitmap Snapshot(float atScale)
        {
            scale = atScale;
            items.Clear();
            Build();
            var size = ClientSize;
            // No alpha channel: ClearType text renders cleanly only onto an opaque bitmap.
            var bmp = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            bmp.SetResolution(96 * atScale, 96 * atScale);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(t.Back);
                OnPaint(new PaintEventArgs(g, new Rectangle(Point.Empty, size)));
            }
            return bmp;
        }

        // Height that text needs when wrapped to a width.
        protected int TextHeight(string s, Font f, int width)
        {
            var size = TextRenderer.MeasureText(s ?? "", f, new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return size.Height;
        }

        // A wrapped paragraph at (x, y), full width; returns the y below it.
        protected int Paragraph(string s, int x, int y, int width, bool dim)
        {
            int h = TextHeight(s, font, width);
            Add(new Item { Kind = Kind.Label, Text = s, Wrap = true, Dim = dim, R = new Rectangle(x, y, width, h) });
            return y + h;
        }

        protected void SetSliderTracks()
        {
            foreach (var it in items)
                if (it.Kind == Kind.Slider)
                {
                    int lw = it.LabelWidth > 0 ? it.LabelWidth : S(122), vw = S(92);
                    it.Track = new Rectangle(it.R.X + lw + S(10), it.R.Y, it.R.Width - lw - vw - S(20), it.R.Height);
                }
        }

        // ------------------------------------------------------------ values

        protected void SetSlider(Item it, double v, bool final)
        {
            v = Math.Round(ColorMath.Clamp(v, it.Min, it.Max) / it.Step) * it.Step;
            bool moved = Math.Abs(v - it.Value) > 1e-9;
            it.Value = v;
            if (moved && it.Changed != null) it.Changed(v, false);
            if (final && it.Changed != null) it.Changed(v, true);
            Invalidate();
        }

        // Wheel and key changes count as final once they stop for a moment.
        void Later(Item it)
        {
            pendingCommit = it;
            commit.Stop();
            commit.Start();
        }

        void Commit()
        {
            var it = pendingCommit;
            pendingCommit = null;
            if (it != null && it.Changed != null) it.Changed(it.Value, true);
        }

        // A slider is being dragged or has an unfinished wheel change: don't overwrite its value.
        protected bool Busy(Item it) { return it != null && (dragging == items.IndexOf(it) || pendingCommit == it); }

        void Press(Item it, Point p)
        {
            if (!it.Enabled) return;
            if (it.Kind == Kind.Segments)
            {
                int i = SegmentAt(it, p);
                if (i >= 0 && i != it.Selected) { it.Selected = i; if (it.Pick != null) it.Pick(i); }
                Invalidate();
                return;
            }
            if (it.Kind == Kind.Check) it.On = !it.On;
            if (it.Click != null) it.Click();
            Invalidate();
        }

        Rectangle SegmentBox(Item it)
        {
            if (it.LabelAbove || string.IsNullOrEmpty(it.Text)) return it.R;
            int lw = it.LabelWidth > 0 ? it.LabelWidth : S(132);
            return new Rectangle(it.R.X + lw, it.R.Y, it.R.Width - lw, it.R.Height);
        }

        int SegmentAt(Item it, Point p)
        {
            var box = SegmentBox(it);
            if (!box.Contains(p)) return -1;
            return Math.Min(it.Segments.Length - 1, (p.X - box.X) * it.Segments.Length / box.Width);
        }

        double ValueAt(Item it, int x)
        {
            var tr = it.Track;
            double f = (x - tr.X) / (double)Math.Max(1, tr.Width);
            return it.Min + ColorMath.Clamp(f, 0, 1) * (it.Max - it.Min);
        }

        protected int Hit(Point p)
        {
            for (int i = 0; i < items.Count; i++) if (items[i].Kind != Kind.Label && items[i].R.Contains(p)) return i;
            return -1;
        }

        // Shows a themed menu for an item; the window stays open while it is up.
        protected void ShowMenu(ContextMenuStrip menu, Point screen)
        {
            Theme.Apply(menu, t);
            menuOpen = true;
            menu.Closed += delegate
            {
                menuOpen = false;
                if (!IsDisposed) BeginInvoke((Action)(() => { if (!IsDisposed) Activate(); }));
            };
            menu.Show(screen);
        }

        // ------------------------------------------------------------ input

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging >= 0) { SetSlider(items[dragging], ValueAt(items[dragging], e.X), false); return; }
            int h = Hit(e.Location);
            if (h != hot) { hot = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (hot >= 0 && dragging < 0) { hot = -1; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int h = Hit(e.Location);
            if (h < 0) return;
            var it = items[h];
            if (e.Button == MouseButtons.Right)
            {
                if (it.RightClick != null && it.Enabled) it.RightClick();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            keyboard = false;
            focus = h;
            if (it.Kind == Kind.Slider && it.Enabled)
            {
                dragging = h;
                Capture = true;
                SetSlider(it, ValueAt(it, e.X), false);
            }
            else Press(it, e.Location);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging < 0) return;
            var it = items[dragging];
            dragging = -1;
            Capture = false;
            SetSlider(it, ValueAt(it, e.X), true);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h < 0) h = focus;
            if (h < 0 || h >= items.Count || items[h].Kind != Kind.Slider || !items[h].Enabled) return;
            var it = items[h];
            SetSlider(it, it.Value + Math.Sign(e.Delta) * it.Wheel, false);
            Later(it);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            // A text box keeps its own keys, except Esc and Tab.
            if (ActiveControl is TextBox && k != Keys.Escape && k != Keys.Tab) return base.ProcessCmdKey(ref msg, keyData);
            if (k == Keys.Escape) { OnEscape(); return true; }
            if (k == Keys.Tab)
            {
                keyboard = true;
                int n = items.Count, dir = (keyData & Keys.Shift) != 0 ? -1 : 1;
                if (ActiveControl is TextBox) ActiveControl = null;
                for (int i = 0; i < n; i++)
                {
                    focus = ((focus < 0 ? (dir > 0 ? -1 : 0) : focus) + dir + n) % n;
                    if (items[focus].Focusable) break;
                }
                Invalidate();
                return true;
            }
            if (focus < 0 || focus >= items.Count) return base.ProcessCmdKey(ref msg, keyData);
            var it = items[focus];
            int step = k == Keys.Left || k == Keys.Down ? -1 : k == Keys.Right || k == Keys.Up ? 1 : 0;
            int big = k == Keys.PageDown ? -1 : k == Keys.PageUp ? 1 : 0;
            if (it.Kind == Kind.Slider && (step != 0 || big != 0))
            {
                keyboard = true;
                SetSlider(it, it.Value + step * it.Wheel + big * it.Wheel * 4, false);
                Later(it);
                return true;
            }
            if (it.Kind == Kind.Segments && step != 0)
            {
                keyboard = true;
                int i = Math.Max(0, Math.Min(it.Segments.Length - 1, it.Selected + step));
                if (i != it.Selected) { it.Selected = i; if (it.Pick != null) it.Pick(i); }
                Invalidate();
                return true;
            }
            if ((k == Keys.Space || k == Keys.Enter) && it.Kind != Kind.Slider)
            {
                keyboard = true;
                Press(it, Point.Empty);
                return true;
            }
            if (k == Keys.Apps && it.RightClick != null) { it.RightClick(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ------------------------------------------------------------ painting

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            PaintExtras(g);
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                bool isHot = i == hot && it.Enabled;
                switch (it.Kind)
                {
                    case Kind.Button:
                    case Kind.Toggle: PaintButton(g, it, isHot); break;
                    case Kind.Slider: PaintSlider(g, it, isHot || i == dragging); break;
                    case Kind.Segments: PaintSegments(g, it); break;
                    case Kind.Check: PaintCheck(g, it, isHot); break;
                    case Kind.Label: PaintLabel(g, it); break;
                    case Kind.Row: PaintRow(g, it, isHot); break;
                    case Kind.Custom: if (it.Draw != null) it.Draw(g, it.R); break;
                }
                if (keyboard && i == focus && it.Focusable)
                    using (var p = new Pen(t.Text, Math.Max(1, scale)) { DashStyle = DashStyle.Dot })
                        g.DrawRectangle(p, it.R.X - S(3), it.R.Y - S(3), it.R.Width + S(5), it.R.Height + S(5));
            }
        }

        // Plain buttons: thin outline, normal text. Selected toggles: a lighter fill, a 2 px outline,
        // bold text and a check mark, so on and off differ in four ways, none of them colour.
        // Primary buttons are outlined at 2 px but never filled: no glare.
        void PaintButton(Graphics g, Item it, bool isHot)
        {
            bool on = it.On && it.Enabled;
            Color back = on ? t.Selected : isHot ? t.Hover : t.Surface;
            using (var b = new SolidBrush(back)) g.FillRectangle(b, it.R);
            bool strong = on || it.Primary || isHot;
            Outline(g, it.R, strong && it.Enabled ? t.Text : t.Line, on || it.Primary ? 2 : 1);
            string text = it.Text;
            if (on && it.Kind == Kind.Toggle && !it.NoCheck) text = "✓ " + text;
            Draw(g, text, on || it.Primary ? bold : font, it.R, it.Enabled ? t.Text : t.Dim, TextFormatFlags.HorizontalCenter);
        }

        void PaintCheck(Graphics g, Item it, bool isHot)
        {
            int box = S(22), y = it.R.Y + (it.R.Height - box) / 2;
            var r = new Rectangle(it.R.X, y, box, box);
            using (var b = new SolidBrush(it.On ? t.Selected : isHot ? t.Hover : t.Surface)) g.FillRectangle(b, r);
            Outline(g, r, it.Enabled && (it.On || isHot) ? t.Text : t.Line, it.On ? 2 : 1);
            if (it.On) Draw(g, "✓", bold, r, it.Enabled ? t.Text : t.Dim, TextFormatFlags.HorizontalCenter);
            var tr = new Rectangle(r.Right + S(12), it.R.Y, it.R.Right - r.Right - S(12), it.R.Height);
            if (it.Wrap)
                TextRenderer.DrawText(g, it.Text, font, tr, it.Enabled ? t.Text : t.Dim, TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            else Draw(g, it.Text, font, tr, it.Enabled ? t.Text : t.Dim, TextFormatFlags.Left);
        }

        void PaintLabel(Graphics g, Item it)
        {
            Font f = it.Heading ? bold : font;
            Color c = it.Dim ? t.Dim : t.Text;
            if (it.Wrap) TextRenderer.DrawText(g, it.Text, f, it.R, c, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            else Draw(g, it.Text, f, it.R, c, TextFormatFlags.Left);
        }

        void PaintRow(Graphics g, Item it, bool isHot)
        {
            bool on = it.On;
            using (var b = new SolidBrush(on ? t.Selected : isHot ? t.Hover : t.Surface)) g.FillRectangle(b, it.R);
            if (on) Outline(g, it.R, t.Text, 2);
            else using (var p = new Pen(t.Line)) g.DrawLine(p, it.R.X, it.R.Bottom - 1, it.R.Right, it.R.Bottom - 1);
            string[] cells = it.Cells ?? new[] { it.Text };
            float[] widths = it.CellWidths ?? new[] { 1f };
            int x = it.R.X + S(10);
            for (int i = 0; i < cells.Length; i++)
            {
                int w = (int)((it.R.Width - S(20)) * widths[Math.Min(i, widths.Length - 1)]);
                Draw(g, cells[i], on || it.Heading ? bold : font, new Rectangle(x, it.R.Y, w - S(6), it.R.Height),
                    it.Heading || it.Dim ? t.Dim : t.Text, TextFormatFlags.Left);
                x += w;
            }
        }

        protected void Outline(Graphics g, Rectangle r, Color c, int px)
        {
            int w = Math.Max(1, (int)Math.Round(px * scale));
            using (var b = new SolidBrush(c))
            {
                g.FillRectangle(b, r.X, r.Y, r.Width, w);
                g.FillRectangle(b, r.X, r.Bottom - w, r.Width, w);
                g.FillRectangle(b, r.X, r.Y, w, r.Height);
                g.FillRectangle(b, r.Right - w, r.Y, w, r.Height);
            }
        }

        void PaintSlider(Graphics g, Item it, bool isHot)
        {
            bool dim = it.Value < 0 && !double.IsNaN(it.ZoneEnd);
            Color fore = it.Enabled ? t.Text : t.Dim;
            Draw(g, it.Text, font, new Rectangle(it.R.X, it.R.Y, it.Track.X - it.R.X, it.R.Height), fore, TextFormatFlags.Left);
            Draw(g, it.Format != null ? it.Format(it.Value) : it.Value.ToString("0"), dim ? bold : font,
                new Rectangle(it.Track.Right + S(10), it.R.Y, it.R.Right - it.Track.Right - S(10), it.R.Height), fore, TextFormatFlags.Right);

            var tr = it.Track;
            if (tr.Width < 2) return;
            int cy = tr.Y + tr.Height / 2, th = Math.Max(3, S(4));
            var bar = new Rectangle(tr.X, cy - th / 2, tr.Width, th);
            if (it.WarmGradient)
            {
                // A muted strip from warm to cool: it shows which way is which without shouting.
                using (var lg = new LinearGradientBrush(bar, Color.FromArgb(200, 150, 100), Color.FromArgb(200, 210, 225), 0f))
                    g.FillRectangle(lg, bar);
            }
            else
            {
                using (var b = new SolidBrush(t.Track)) g.FillRectangle(b, bar);
                int vx = X(it, it.Value);
                if (!double.IsNaN(it.ZoneEnd))
                {
                    // Extra dim zone: hatched, so it reads as "beyond the panel's own range".
                    int zx = X(it, it.ZoneEnd);
                    var zone = new Rectangle(tr.X, bar.Y - S(3), zx - tr.X, bar.Height + S(6));
                    using (var h = new HatchBrush(HatchStyle.WideUpwardDiagonal, t.Zone, t.Back)) g.FillRectangle(h, zone);
                    using (var b = new SolidBrush(t.Dim)) g.FillRectangle(b, zx, bar.Y - S(5), Math.Max(1, S(1)), bar.Height + S(10));
                    if (vx > zx) using (var b = new SolidBrush(t.Fill)) g.FillRectangle(b, new Rectangle(zx, bar.Y, vx - zx, bar.Height));
                }
                else if (vx > tr.X) using (var b = new SolidBrush(t.Fill)) g.FillRectangle(b, new Rectangle(tr.X, bar.Y, vx - tr.X, bar.Height));
            }
            if (!it.Enabled) return;
            int r = S(isHot ? 10 : 9), x = X(it, it.Value);
            using (var b = new SolidBrush(t.Text)) g.FillEllipse(b, x - r, cy - r, 2 * r, 2 * r);
            using (var p = new Pen(t.Back, Math.Max(1, scale * 2))) g.DrawEllipse(p, x - r, cy - r, 2 * r, 2 * r);
        }

        int X(Item it, double v)
        {
            return it.Track.X + (int)Math.Round((ColorMath.Clamp(v, it.Min, it.Max) - it.Min) / (it.Max - it.Min) * it.Track.Width);
        }

        void PaintSegments(Graphics g, Item it)
        {
            if (!string.IsNullOrEmpty(it.Text))
            {
                if (it.LabelAbove) Draw(g, it.Text, font, new Rectangle(it.R.X, it.R.Y - S(LineH) - S(4), it.R.Width, S(LineH)), t.Text, TextFormatFlags.Left);
                else Draw(g, it.Text, font, new Rectangle(it.R.X, it.R.Y, SegmentBox(it).X - it.R.X, it.R.Height), t.Text, TextFormatFlags.Left);
            }
            var box = SegmentBox(it);
            int n = it.Segments.Length;
            Rectangle chosen = Rectangle.Empty;
            for (int i = 0; i < n; i++)
            {
                int x0 = box.X + box.Width * i / n, x1 = box.X + box.Width * (i + 1) / n;
                var r = new Rectangle(x0, box.Y, x1 - x0, box.Height);
                bool sel = i == it.Selected;
                using (var b = new SolidBrush(sel ? t.Selected : t.Back)) g.FillRectangle(b, r);
                Outline(g, r, t.Line, 1);
                Draw(g, it.Segments[i], sel ? bold : font, r, sel ? t.Text : t.Dim, TextFormatFlags.HorizontalCenter);
                if (sel) chosen = r;
            }
            if (chosen != Rectangle.Empty) Outline(g, chosen, t.Text, 2);
        }

        protected static void Draw(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags align)
        {
            TextRenderer.DrawText(g, s ?? "", f, r, c, align | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (pendingCommit != null) { commit.Stop(); Commit(); }
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { commit.Dispose(); font.Dispose(); bold.Dispose(); title.Dispose(); small.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
