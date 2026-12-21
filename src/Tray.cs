using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GlowDown
{
    // The tray icon (docs/ui.md, sections 2 and 4): left-click opens the flyout, right-click the menu.
    // Notices from the controller appear as the on-screen indicator.
    sealed class Tray : IDisposable
    {
        enum IconState { Auto, Manual, Paused }

        readonly Controller c;
        readonly NotifyIcon icon = new NotifyIcon();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly Timer tooltipTimer = new Timer { Interval = 30000 };
        Flyout flyout;
        Indicator indicator;
        Icon current;
        IconState shown = (IconState)(-1);
        DateTime flyoutClosed;

        public Tray(Controller c)
        {
            this.c = c;
            icon.ContextMenuStrip = menu;
            menu.Opening += delegate { BuildMenu(); };
            icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ToggleFlyout(); };
            c.Changed += Refresh;
            c.Notice += ShowNote;
            tooltipTimer.Tick += delegate { Refresh(); }; // keeps "checked N min ago" current
            tooltipTimer.Start();
            SystemEvents.UserPreferenceChanged += OnPreferenceChanged;
            Program.AppIcon = DrawIcon(IconState.Auto, false);
            c.SettingsRequested += OpenSettings;
            Refresh();
            icon.Visible = true;
        }

        Theme Theme { get { return Theme.Resolve(c.S.Theme); } }

        void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            // Windows' light/dark switch arrives as a General change; redraw the icon for the new taskbar.
            if (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Color) { shown = (IconState)(-1); Refresh(); }
        }

        // ------------------------------------------------------------ flyout and indicator

        void ToggleFlyout()
        {
            // The click that closes the flyout (by deactivating it) arrives just after: don't reopen.
            if (flyout != null || (DateTime.Now - flyoutClosed).TotalMilliseconds < 300) return;
            OpenFlyout(Cursor.Position);
        }

        // From the command line (--show): above the notification area.
        public void ShowFlyout()
        {
            if (flyout != null) { flyout.Activate(); return; }
            var area = Screen.PrimaryScreen.WorkingArea;
            OpenFlyout(new Point(area.Right - 200, area.Bottom));
        }

        // --render <folder>: the flyout and two indicator notes in both themes, painted offscreen.
        public void Render(string folder)
        {
            System.IO.Directory.CreateDirectory(folder);
            float s = Theme.Scale(IntPtr.Zero);
            foreach (var name in new[] { "Dark", "Light" })
            {
                var th = Theme.Resolve(name);
                using (var f = new Flyout(c, th))
                using (var b = f.Snapshot(s)) b.Save(System.IO.Path.Combine(folder, "flyout-" + name.ToLowerInvariant() + ".png"));
            }
            RenderNotes(folder);
            foreach (var name in new[] { "Dark", "Light" })
            {
                var th = Theme.Resolve(name);
                string suffix = "-" + name.ToLowerInvariant() + ".png";
                using (var w = new SettingsWindow(c, th, this))
                    foreach (var tab in SettingsWindow.Tabs)
                        using (var b = w.SnapshotTab(tab, s)) b.Save(System.IO.Path.Combine(folder, "settings-" + tab.Replace(" ", "").ToLowerInvariant() + suffix));
                for (int i = 0; i < 3; i++)
                {
                    using (var w = new TeachWindow(c, th))
                    using (var b = w.SnapshotStep(i, s)) b.Save(System.IO.Path.Combine(folder, "teach-" + (i + 1) + suffix));
                    using (var w = new FirstRun(c, th, this))
                    using (var b = w.SnapshotPage(i, s)) b.Save(System.IO.Path.Combine(folder, "firstrun-" + (i + 1) + suffix));
                }
            }
            Log.Write("Rendered the flyout, indicator, settings, teach and first-run windows");
        }

        // The on-screen notes need no controller, so this also runs in its own process
        // (GlowDown.exe --render-notes <folder>) while another copy is running.
        public static void RenderNotes(string folder)
        {
            System.IO.Directory.CreateDirectory(folder);
            float s = Theme.Scale(IntPtr.Zero);
            var notes = new[]
            {
                new Note { Title = "Matched \u00B7 12 % \u00B7 3600 K \u00B7 Soft", Detail = "Room got darker \u00B7 between Dark and Lamp \u00B7 room 4.1" },
                new Note { Glyph = "\u2713", Title = "Learned: a bit dimmer here", Detail = "room 4.1", Undo = true },
                new Note { Title = "Paused" }
            };
            foreach (var name in new[] { "Dark", "Light" })
                for (int i = 0; i < notes.Length; i++)
                    using (var ind = new Indicator(notes[i], Theme.Resolve(name), delegate { }))
                    using (var b = ind.Snapshot(s)) b.Save(System.IO.Path.Combine(folder, "indicator-" + (i + 1) + "-" + name.ToLowerInvariant() + ".png"));
            // The history chart with sample readings, at the Learning tab's size.
            var presets = Settings.Defaults().Presets;
            var hist = HistoryChart.Sample(DateTime.UtcNow);
            foreach (var name in new[] { "Dark", "Light" })
            {
                var th = Theme.Resolve(name);
                int w = (int)(690 * s), h = (int)(170 * s);
                using (var bmp = new Bitmap(w, h))
                using (var g = Graphics.FromImage(bmp))
                using (var f = Theme.UiFont(13.5f, false))
                using (var sm = Theme.UiFont(10.5f, false))
                {
                    g.Clear(th.Back);
                    HistoryChart.Draw(g, new Rectangle(0, 0, w, h), th, f, sm, s, presets, hist, DateTime.UtcNow);
                    bmp.Save(System.IO.Path.Combine(folder, "history-" + name.ToLowerInvariant() + ".png"));
                }
            }
        }

        // ------------------------------------------------------------ windows

        SettingsWindow settings;
        TeachWindow teach;
        FirstRun firstRun;

        public void OpenSettings(string tab)
        {
            if (settings == null)
            {
                settings = new SettingsWindow(c, Theme, this);
                settings.FormClosed += (sender, e) => { if (settings == sender) settings = null; };
            }
            settings.ShowTab(tab);
            if (!settings.Visible) settings.Show();
            if (settings.WindowState == FormWindowState.Minimized) settings.WindowState = FormWindowState.Normal;
            // A hidden startup can suppress the first native show even when WinForms marks it visible.
            if (!Native.IsWindowVisible(settings.Handle)) Native.ShowWindow(settings.Handle, 9); // SW_RESTORE
            settings.Activate();
        }

        public void OpenTeach()
        {
            if (teach != null) { teach.Activate(); return; }
            if (c.Measuring)
            {
                // A reading is running (start-up, Auto): open once it's done.
                var wait = new Timer { Interval = 500 };
                int tries = 0;
                wait.Tick += delegate { if (!c.Measuring || ++tries > 30) { wait.Stop(); wait.Dispose(); if (!c.Measuring) OpenTeach(); } };
                wait.Start();
                return;
            }
            teach = new TeachWindow(c, Theme);
            teach.FormClosed += delegate { var f = teach; teach = null; f.BeginInvoke((Action)f.Dispose); };
            teach.Show();
            teach.Activate();
        }

        public void OpenFirstRun()
        {
            if (firstRun != null) { firstRun.Activate(); return; }
            firstRun = new FirstRun(c, Theme, this);
            firstRun.FormClosed += delegate { var f = firstRun; firstRun = null; f.BeginInvoke((Action)f.Dispose); };
            firstRun.Show();
            firstRun.Activate();
        }

        // The theme setting changed: the next window opened uses it, and the icon and menu follow.
        public void ThemeChanged()
        {
            shown = (IconState)(-1);
            Refresh();
        }

        void OpenFlyout(Point near)
        {
            flyout = new Flyout(c, Theme);
            flyout.OpenSettings += () => OpenSettings(null);
            flyout.FormClosed += (sender, e) =>
            {
                if (flyout != sender) return;
                flyoutClosed = DateTime.Now;
                flyout = null;
            };
            flyout.ShowNear(near);
        }

        public void ShowMenu()
        {
            // NotifyIcon has no public way to open its menu; this is the usual workaround.
            typeof(NotifyIcon).GetMethod("ShowContextMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(icon, null);
        }

        void ShowNote(Note n)
        {
            if (indicator != null) { indicator.Close(); indicator = null; }
            if (flyout != null && !n.Undo) return; // the flyout already shows it
            var ind = new Indicator(n, Theme, c.UndoLearn);
            ind.FormClosed += delegate { if (indicator == ind) indicator = null; ind.BeginInvoke((Action)ind.Dispose); };
            indicator = ind;
            ind.Popup();
        }

        // ------------------------------------------------------------ icon and tooltip

        void Refresh()
        {
            var state = c.Paused ? IconState.Paused : c.AutoInControl ? IconState.Auto : IconState.Manual;
            if (state != shown)
            {
                shown = state;
                var old = current;
                current = DrawIcon(state, TaskbarIsLight());
                icon.Icon = current;
                if (old != null) old.Dispose();
            }
            string text;
            if (c.Paused) text = "GlowDown · Paused" + (c.PausedUntil.HasValue ? " until " + c.PausedUntil.Value.ToString("HH:mm") : "");
            else if (c.Measuring) text = "GlowDown · Reading the room…";
            else
            {
                string source = c.ActivePreset ?? (c.LastWhere != null ? "Matched " + c.LastWhere : "Manual");
                text = "GlowDown · " + source + " · " + Controller.Short(c.Target);
                if (c.LastReadingTime.HasValue) text += " · checked " + Flyout.Ago(c.LastReadingTime);
            }
            icon.Text = text.Length > 63 ? text.Substring(0, 62) + "…" : text;
        }

        static bool TaskbarIsLight()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                    return v is int && (int)v != 0;
                }
            }
            catch { return false; }
        }

        // A crescent moon: filled while Auto is in control, outlined when manual, with a dot when paused.
        static Icon DrawIcon(IconState state, bool lightTaskbar)
        {
            int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
            Color ink = lightTaskbar ? Color.FromArgb(0x1A, 0x1A, 0x1A) : Color.FromArgb(0xF2, 0xF2, 0xF2);
            using (var bmp = new Bitmap(size, size))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    float u = size / 32f;
                    using (var moon = new GraphicsPath())
                    using (var bite = new GraphicsPath())
                    {
                        moon.AddEllipse(3 * u, 3 * u, 26 * u, 26 * u);
                        bite.AddEllipse(12 * u, -2 * u, 24 * u, 24 * u);
                        using (var region = new Region(moon))
                        {
                            region.Exclude(bite);
                            if (state == IconState.Auto)
                                using (var b = new SolidBrush(ink)) g.FillRegion(b, region);
                            else
                            {
                                // Outline: fill, then cut out a smaller copy of the crescent.
                                using (var inner = new GraphicsPath())
                                using (var innerBite = new GraphicsPath())
                                {
                                    inner.AddEllipse(6.5f * u, 6.5f * u, 19 * u, 19 * u);
                                    innerBite.AddEllipse(10 * u, -4 * u, 24 * u, 24 * u);
                                    using (var hole = new Region(inner))
                                    {
                                        hole.Exclude(innerBite);
                                        region.Exclude(hole);
                                    }
                                }
                                using (var b = new SolidBrush(ink)) g.FillRegion(b, region);
                            }
                        }
                    }
                    if (state == IconState.Paused)
                    {
                        // A dot with a clear ring around it, so it stands apart from the moon.
                        g.CompositingMode = CompositingMode.SourceCopy;
                        using (var clear = new SolidBrush(Color.Transparent)) g.FillEllipse(clear, 16 * u, 16 * u, 16 * u, 16 * u);
                        g.CompositingMode = CompositingMode.SourceOver;
                        using (var b = new SolidBrush(ink)) g.FillEllipse(b, 19 * u, 19 * u, 11 * u, 11 * u);
                    }
                }
                IntPtr h = bmp.GetHicon();
                var result = (Icon)Icon.FromHandle(h).Clone();
                DestroyIcon(h);
                return result;
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        // ------------------------------------------------------------ menu

        void BuildMenu()
        {
            menu.Items.Clear();
            Add(menu.Items, c.Measuring ? "Reading the room…" : "Match room now", () => c.MatchNow(c.S.BlankWhileMeasuring, "menu")).Enabled = !c.Measuring && c.S.CameraEnabled;
            menu.Items.Add(new ToolStripSeparator());

            var presets = Sub(menu.Items, "Preset: " + (c.ActivePreset ?? (c.LastWhere != null ? "Matched" : "Manual")));
            foreach (var p in c.S.Presets)
            {
                var pp = p;
                Add(presets, p.Name, () => c.ApplyPreset(pp)).Checked = c.ActivePreset == p.Name;
            }
            presets.Add(new ToolStripSeparator());
            var saveAs = new ToolStripMenuItem("Save current settings as");
            foreach (var p in c.S.Presets)
            {
                var pp = p;
                Add(saveAs.DropDownItems, p.Name, () => c.SaveToPreset(pp));
            }
            presets.Add(saveAs);

            if (c.S.CameraEnabled)
            {
                var auto = Sub(menu.Items, c.S.AutoEnabled ? "Auto: every " + c.AutoMinutes + " min" : "Auto: off");
                Add(auto, "Off", () => c.SetAutoInterval(0)).Checked = !c.S.AutoEnabled;
                foreach (int m in Controller.AutoChoices)
                {
                    int mm = m;
                    Add(auto, "Every " + m + " min", () => c.SetAutoInterval(mm)).Checked = c.S.AutoEnabled && c.S.AutoMinutesMains == m;
                }
                auto.Add(new ToolStripSeparator());
                auto.Add(new ToolStripMenuItem(c.AutoStatus) { Enabled = false });
            }
            Add(menu.Items, "Invert", () => c.SetInvert(!c.Target.Invert)).Checked = c.Target.Invert;
            bool? hdr = c.HdrState;
            if (hdr.HasValue)
            {
                var h = Sub(menu.Items, "HDR");
                Add(h, "Off", () => c.SetHdr(false)).Checked = !hdr.Value;
                Add(h, "On", () => c.SetHdr(true)).Checked = hdr.Value;
            }

            var pause = Sub(menu.Items, c.Paused ? "Paused" + (c.PausedUntil.HasValue ? " until " + c.PausedUntil.Value.ToString("HH:mm") : "") : "Pause");
            if (c.Paused) Add(pause, "Resume", c.Resume);
            Add(pause, "15 minutes", () => c.Pause(TimeSpan.FromMinutes(15), false));
            Add(pause, "1 hour", () => c.Pause(TimeSpan.FromHours(1), false));
            Add(pause, "Until I resume", () => c.Pause(null, false));

            menu.Items.Add(new ToolStripSeparator());
            if (c.CanUndoLearn) Add(menu.Items, "Undo what was just learned", c.UndoLearn);
            Add(menu.Items, "Teach GlowDown\u2026", OpenTeach).Enabled = c.S.CameraEnabled && !c.Measuring;
            Add(menu.Items, "Settings\u2026", () => OpenSettings(null));
            var help = Sub(menu.Items, "Help");
            if (Log.Path != null) Add(help, "Open log", () => Process.Start("notepad.exe", "\"" + Log.Path + "\""));
            Add(help, "About GlowDown…", () =>
            {
                OpenSettings("About");
                c.CheckForUpdates(true);
            });
            Add(menu.Items, "Exit", Application.ExitThread);
            Theme.Apply(menu, Theme);
        }

        static ToolStripMenuItem Add(ToolStripItemCollection items, string text, Action action)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += delegate { action(); };
            items.Add(item);
            return item;
        }

        static ToolStripItemCollection Sub(ToolStripItemCollection items, string text)
        {
            var item = new ToolStripMenuItem(text);
            items.Add(item);
            return item.DropDownItems;
        }

        public void Dispose()
        {
            SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
            tooltipTimer.Dispose();
            if (flyout != null) flyout.Dispose();
            if (settings != null) settings.Dispose();
            if (teach != null) teach.Dispose();
            if (firstRun != null) firstRun.Dispose();
            if (indicator != null) indicator.Dispose();
            icon.Visible = false;
            icon.Dispose();
            menu.Dispose();
            if (current != null) current.Dispose();
        }
    }
}
