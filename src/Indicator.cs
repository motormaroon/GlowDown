using System;
using System.Drawing;
using System.Windows.Forms;

namespace GlowDown
{
    // A small on-screen note in the corner by the tray. It never takes focus, makes no sound,
    // leaves nothing in the notification centre, and lands in a slightly different place each time
    // so nothing sits lit in one spot on the OLED. A click anywhere (or on x) closes it; hovering
    // keeps it up. A learned note's Undo is also in the tray menu after the note has gone.
    sealed class Indicator : Form
    {
        const int WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        static readonly Random Jitter = new Random();
        static readonly Font TitleFont = Theme.UiFont(14f, false);
        static readonly Font DetailFont = Theme.UiFont(12f, false);
        readonly Timer hide = new Timer();
        readonly Note note;
        readonly Theme theme;
        readonly Action undo;
        Rectangle undoBox, closeBox;
        bool undoHot, closeHot;
        float scale = 1;

        public Indicator(Note note, Theme theme, Action undo)
        {
            this.note = note;
            this.theme = theme;
            this.undo = undo;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            BackColor = theme.Back;
            Font = TitleFont;
            hide.Interval = note.Undo ? 6000 : 2500;
            hide.Tick += delegate { hide.Stop(); Close(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return p;
            }
        }

        public void Popup()
        {
            CreateHandle();
            scale = Theme.Scale(Handle);
            int w = (int)(450 * scale), h = (int)((note.Detail != null || note.Undo ? 88 : 54) * scale);
            // Bottom right, by the tray icon, nudged a little each time.
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int dx = Jitter.Next(0, 41), dy = Jitter.Next(0, 25);
            Bounds = new Rectangle(area.Right - w - (int)((16 + dx) * scale), area.Bottom - h - (int)((16 + dy) * scale), w, h);
            PlaceButtons(w, h);
            Show();
            hide.Start();
        }

        public Bitmap Snapshot(float atScale)
        {
            scale = atScale;
            int w = (int)(450 * scale), h = (int)((note.Detail != null || note.Undo ? 88 : 54) * scale);
            Size = new Size(w, h);
            PlaceButtons(w, h);
            var bmp = new Bitmap(w, h);
            bmp.SetResolution(96 * atScale, 96 * atScale);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(theme.Back);
                OnPaint(new PaintEventArgs(g, new Rectangle(0, 0, w, h)));
            }
            return bmp;
        }

        void PlaceButtons(int w, int h)
        {
            int bw = (int)(88 * scale), bh = (int)(36 * scale), cs = (int)(34 * scale), m = (int)(10 * scale);
            undoBox = note.Undo ? new Rectangle(w - bw - (int)(12 * scale), h - bh - m, bw, bh) : Rectangle.Empty;
            closeBox = new Rectangle(w - cs - (int)(6 * scale), note.Undo ? m : (h - cs) / 2, cs, cs);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int pad = (int)(16 * scale), glyphW = (int)(30 * scale);
            using (var border = new Pen(theme.Line)) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            int line = (int)(33 * scale), top = (int)(10 * scale);
            TextRenderer.DrawText(g, note.Glyph, Font, new Rectangle(pad, top, glyphW, line), theme.Text, flags);
            int right = closeBox.Left - pad / 4;
            TextRenderer.DrawText(g, note.Title, Font, new Rectangle(pad + glyphW, top, right - pad - glyphW, line), theme.Text, flags);
            if (note.Detail != null)
                TextRenderer.DrawText(g, note.Detail, DetailFont, new Rectangle(pad + glyphW, top + line, right - pad - glyphW, line), theme.Dim, flags);
            // Close: an x drawn with lines, so it looks the same in every font.
            {
                if (closeHot) using (var b = new SolidBrush(theme.Selected)) g.FillRectangle(b, closeBox);
                float k = closeBox.Width * 0.3f, cx = closeBox.Left + closeBox.Width / 2f, cy = closeBox.Top + closeBox.Height / 2f;
                var old = g.SmoothingMode;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var p = new Pen(closeHot ? theme.Text : theme.Dim, Math.Max(1.5f, 2f * scale)))
                {
                    g.DrawLine(p, cx - k / 1.4f, cy - k / 1.4f, cx + k / 1.4f, cy + k / 1.4f);
                    g.DrawLine(p, cx - k / 1.4f, cy + k / 1.4f, cx + k / 1.4f, cy - k / 1.4f);
                }
                g.SmoothingMode = old;
            }
            if (note.Undo)
            {
                using (var b = new SolidBrush(undoHot ? theme.Selected : theme.Back)) g.FillRectangle(b, undoBox);
                int w = Math.Max(1, (int)Math.Round((undoHot ? 2 : 1) * scale));
                using (var p = new Pen(undoHot ? theme.Text : theme.Line, w) { Alignment = System.Drawing.Drawing2D.PenAlignment.Inset })
                    g.DrawRectangle(p, undoBox);
                TextRenderer.DrawText(g, "Undo", Font, undoBox, theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hot = undoBox.Contains(e.Location), ch = closeBox.Contains(e.Location);
            if (hot != undoHot || ch != closeHot) { undoHot = hot; closeHot = ch; Invalidate(); }
            hide.Stop(); // stays while the pointer is on it
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (undoHot || closeHot) { undoHot = closeHot = false; Invalidate(); }
            hide.Start();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (undoBox.Contains(e.Location)) undo();
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) hide.Dispose();
            base.Dispose(disposing);
        }
    }
}
