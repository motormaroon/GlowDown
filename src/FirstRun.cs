using System;
using System.Drawing;
using System.Windows.Forms;

namespace GlowDown
{
    // A short setup, shown once (docs/ui.md, section 1). Every page can be skipped; closing the
    // window counts as done, and everything here is in Settings later.
    sealed class FirstRun : Painted
    {
        const int Width0 = 600;
        readonly Controller c;
        readonly Tray tray;
        int page;
        bool teachAfter;

        public FirstRun(Controller c, Theme t, Tray tray) : base(t)
        {
            this.c = c;
            this.tray = tray;
            Text = "Welcome to GlowDown";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            Icon = Program.AppIcon;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.TitleBar(this, t);
            UseScaleOf(Handle);
            Rebuild();
        }

        // Paints one page into an image without showing the window (--render).
        public Bitmap SnapshotPage(int n, float atScale)
        {
            page = n;
            return Snapshot(atScale);
        }

        protected override void Build()
        {
            int pad = S(28), w = S(Width0), inner = w - 2 * pad, y = S(22);
            string[] titles = { "Room sensing", "Teach GlowDown", "Everyday use" };
            Add(new Item { Kind = Kind.Label, Dim = true, Text = (page + 1) + " of 3", R = new Rectangle(pad, y, inner, S(26)) });
            y += S(28);
            Add(new Item { Kind = Kind.Label, Heading = true, Text = titles[page], R = new Rectangle(pad, y, inner, S(32)) });
            y += S(44);

            if (page == 0)
            {
                y = Paragraph("GlowDown can use the camera to measure how bright your room is, so the screen matches it: dimmer and warmer in the dark, brighter when the lights are on.", pad, y, inner, false) + S(12);
                y = Paragraph("It reads a few frames, keeps only two numbers (how bright, what colour) and never saves or sends a picture. The camera light comes on for a few seconds per reading.", pad, y, inner, false) + S(18);
                Item cam = null;
                cam = Add(new Item { Kind = Kind.Check, Text = "Use the camera to sense room light", On = c.S.CameraEnabled, R = new Rectangle(pad, y, inner, S(36)),
                    Click = () => { c.S.CameraEnabled = cam.On; c.SettingsChanged(); } });
                y += S(48);
            }
            else if (page == 1)
            {
                if (c.S.CameraEnabled)
                {
                    y = Paragraph("GlowDown starts with settings for a dark room, a small lamp and a lit room. Teaching it your own takes about 3 minutes: for each, set the light, sit as usual, let it measure, then adjust until the screen feels right.", pad, y, inner, false) + S(12);
                    y = Paragraph("You can do this now or any time later from the tray menu.", pad, y, inner, true) + S(18);
                    Item teach = null;
                    teach = Add(new Item { Kind = Kind.Check, Text = "Teach GlowDown when this setup closes", On = teachAfter, R = new Rectangle(pad, y, inner, S(36)),
                        Click = () => teachAfter = teach.On });
                    y += S(48);
                }
                else
                {
                    y = Paragraph("Without the camera, pick a preset from the flyout (left-click the moon in the notification area) or set brightness, warmth and contrast yourself. You can turn the camera on later in Settings › Room sensing.", pad, y, inner, false) + S(18);
                }
            }
            else
            {
                Item start = null;
                start = Add(new Item { Kind = Kind.Check, Text = "Start GlowDown with Windows", On = Startup.IsOn, R = new Rectangle(pad, y, inner, S(36)),
                    Click = () => Startup.Set(start.On) });
                y += S(50);
                y = Paragraph("Left-click the moon in the notification area for the controls; right-click it for the menu.", pad, y, inner, false) + S(10);
                y = Paragraph("Ctrl+Alt+M matches the room now.", pad, y, inner, false) + S(10);
                y = Paragraph("Ctrl+Alt+Shift+Backspace puts the screen back to normal at once, from anywhere.", pad, y, inner, false) + S(10);
                y = Paragraph("Right-click a preset button to save what's on screen to it.", pad, y, inner, false) + S(18);
            }

            int bw = S(150), gap = S(10);
            bool last = page == 2;
            Add(new Item { Kind = Kind.Button, Primary = true, Text = last ? "Finish" : "Next", R = new Rectangle(w - pad - bw, y, bw, S(44)), Click = last ? (Action)Close : NextPage });
            if (page > 0) Add(new Item { Kind = Kind.Button, Text = "Back", R = new Rectangle(w - pad - 2 * bw - gap, y, bw, S(44)), Click = () => { page--; focus = -1; Rebuild(); } });
            if (!last) Add(new Item { Kind = Kind.Button, Text = "Skip setup", R = new Rectangle(pad, y, bw, S(44)), Click = Close });
            y += S(44) + S(24);
            ClientSize = new Size(w, y);
        }

        void NextPage()
        {
            page++;
            focus = -1;
            Rebuild();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            c.S.FirstRunDone = true;
            c.SettingsChanged();
            base.OnFormClosed(e);
            if (teachAfter && c.S.CameraEnabled) tray.OpenTeach();
        }
    }
}
