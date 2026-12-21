using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GlowDown
{
    // Black windows over every screen while the room is measured. An OLED's black
    // pixels are fully off, so this removes the screen's own light from the reading.
    // Any key or click cancels; it never stays up longer than MaxSeconds.
    sealed class Blackout : IDisposable
    {
        public const int MaxSeconds = 8;
        readonly List<Form> forms = new List<Form>();
        readonly Timer limit = new Timer { Interval = MaxSeconds * 1000 };
        volatile bool cancelled;
        readonly Color colour;

        public Blackout() : this(Color.Black) { }
        // Teach GlowDown also shows a mid-grey screen, to measure how much light the screen adds.
        public Blackout(Color colour) { this.colour = colour; }

        public bool Cancelled { get { return cancelled; } }
        public event Action Cancel;

        public void Show()
        {
            foreach (Screen screen in Screen.AllScreens)
            {
                var f = new BlackForm { Bounds = screen.Bounds, BackColor = colour };
                f.KeyDown += delegate { Abort(); };
                f.MouseDown += delegate { Abort(); };
                forms.Add(f);
                f.Show();
            }
            if (forms.Count > 0) forms[0].Activate();
            limit.Tick += delegate { Abort(); };
            limit.Start();
        }

        void Abort()
        {
            if (cancelled) return;
            cancelled = true;
            Close();
            var h = Cancel;
            if (h != null) h();
        }

        public void Close()
        {
            limit.Stop();
            foreach (var f in forms) { if (!f.IsDisposed) f.Close(); }
            forms.Clear();
        }

        public void Dispose() { Close(); limit.Dispose(); }

        sealed class BlackForm : Form
        {
            public BlackForm()
            {
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                BackColor = Color.Black;
                ShowInTaskbar = false;
                TopMost = true;
                KeyPreview = true;
                Cursor.Hide();
            }

            protected override void OnFormClosed(FormClosedEventArgs e)
            {
                Cursor.Show();
                base.OnFormClosed(e);
            }

            protected override CreateParams CreateParams
            {
                get
                {
                    var cp = base.CreateParams;
                    cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW: no Alt+Tab entry
                    return cp;
                }
            }
        }
    }
}
