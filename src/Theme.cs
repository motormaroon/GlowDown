using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GlowDown
{
    // State is distinguished by weight and outline as well as colour so it remains
    // legible through GlowDown's warmth filter.
    sealed class Theme
    {
        public readonly Color Back, Text, Dim, Line, Selected, Hover, HoverText, Track, Fill, Zone;
        public readonly Color Surface;
        public readonly bool IsDark;

        Theme(bool dark, Color back, Color text, Color dim, Color line, Color selected, Color hover, Color hoverText, Color track, Color fill, Color zone, Color? surface = null)
        {
            IsDark = dark; Back = back; Text = text; Dim = dim; Line = line; Selected = selected;
            Hover = hover; HoverText = hoverText; Track = track; Fill = fill; Zone = zone;
            Surface = surface ?? back;
        }

        static Color C(int rgb) { return Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }

        // Midnight Ink: blue-black canvas, ink-blue controls and warm white text.
        public static readonly Theme Dark = new Theme(true,
            C(0x0D111B), C(0xF8F4EA), C(0xC7D7EF), C(0x627895), C(0x2B3B55), C(0x1B2639), C(0xFFFAF1),
            C(0x394B67), C(0xB5CCFF), C(0x627895), C(0x141C2A));

        // Black on white 21:1; dim #4D4D4D on white 8.5:1; black on the selected #E6E6E6 17:1.
        public static readonly Theme Light = new Theme(false,
            C(0xFFFFFF), C(0x000000), C(0x4D4D4D), C(0x8C8C8C), C(0xE6E6E6), C(0xF0F0F0), C(0x000000),
            C(0xC8C8C8), C(0x404040), C(0xA0A0A0));

        // ------------------------------------------------------------ fonts

        // Semibold throughout: when the screen is dimmed and warmed, regular-weight strokes fade
        // into the black while semibold ones stay solid. Segoe UI Variable Text (Windows 11) is
        // tuned for screen text and tells 1, l and I apart; Segoe UI Semibold is the fallback.
        // Strong text (titles, selected states) uses the same family's Bold.
        static string regular, strong;

        public static Font UiFont(float points, bool bold)
        {
            if (regular == null)
            {
                var installed = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var fonts = new System.Drawing.Text.InstalledFontCollection())
                    foreach (var f in fonts.Families) installed.Add(f.Name);
                bool variable = installed.Contains("Segoe UI Variable Text Semibold") && installed.Contains("Segoe UI Variable Text");
                regular = variable ? "Segoe UI Variable Text Semibold" : installed.Contains("Segoe UI Semibold") ? "Segoe UI Semibold" : "Segoe UI";
                strong = variable ? "Segoe UI Variable Text" : "Segoe UI";
            }
            return bold ? new Font(strong, points, FontStyle.Bold) : new Font(regular, points);
        }

        // "Dark", "Light" or "System" (follows Windows' taskbar colour mode).
        public static Theme Resolve(string choice)
        {
            if (SystemInformation.HighContrast)
                return new Theme(false, SystemColors.Window, SystemColors.WindowText, SystemColors.GrayText, SystemColors.WindowText,
                    SystemColors.Highlight, SystemColors.Highlight, SystemColors.HighlightText,
                    SystemColors.GrayText, SystemColors.WindowText, SystemColors.GrayText);
            if (string.Equals(choice, "Dark", StringComparison.OrdinalIgnoreCase)) return Dark;
            if (string.Equals(choice, "Light", StringComparison.OrdinalIgnoreCase)) return Light;
            return SystemUsesLight() ? Light : Dark;
        }

        static bool SystemUsesLight()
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

        // ------------------------------------------------------------ DPI and title bars

        [DllImport("user32.dll", SetLastError = true)] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetDpiForSystem();
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        // Sharp drawing at each monitor's own scaling (Windows 10 1703 and later).
        public static void UsePerMonitorDpi()
        {
            try
            {
                if (!SetProcessDpiAwarenessContext(new IntPtr(-4)))
                    Log.Write("Per-monitor DPI not set (error " + Marshal.GetLastWin32Error() + ")");
            }
            catch (EntryPointNotFoundException) { }
        }

        public static float Scale(IntPtr hwnd)
        {
            try
            {
                uint dpi = hwnd != IntPtr.Zero ? GetDpiForWindow(hwnd) : GetDpiForSystem();
                return (dpi == 0 ? 96 : dpi) / 96f;
            }
            catch (EntryPointNotFoundException) { return 1; }
        }

        public static void TitleBar(Form f, Theme t)
        {
            int dark = t.IsDark ? 1 : 0;
            if (DwmSetWindowAttribute(f.Handle, 20, ref dark, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref dark, 4);
        }

        // ------------------------------------------------------------ menus

        static Font menuFont;

        public static void Apply(ContextMenuStrip menu, Theme t)
        {
            if (menuFont == null) menuFont = UiFont(12f, false);
            menu.Font = menuFont;
            var r = new MenuRenderer(t);
            menu.Renderer = r;
            ApplyTo(menu.Items, r);
        }

        // Each submenu is its own window and keeps the renderer it first opened with: set them all.
        static void ApplyTo(ToolStripItemCollection items, ToolStripRenderer r)
        {
            foreach (ToolStripItem item in items)
            {
                var m = item as ToolStripMenuItem;
                if (m == null || !m.HasDropDownItems) continue;
                m.DropDown.Renderer = r;
                ApplyTo(m.DropDownItems, r);
            }
        }

        sealed class MenuRenderer : ToolStripProfessionalRenderer
        {
            readonly Theme t;
            public MenuRenderer(Theme t) : base(new MenuColors(t)) { this.t = t; RoundedEdges = false; }

            Color TextFor(ToolStripItem item)
            {
                if (item == null) return t.Text;
                if (!item.Enabled) return t.Dim;
                return item.Selected ? t.HoverText : t.Text;
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                if (!e.Item.Enabled)
                {
                    // The stock renderer ignores TextColor for disabled items.
                    TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, t.Dim, e.TextFormat);
                    return;
                }
                e.TextColor = TextFor(e.Item);
                base.OnRenderItemText(e);
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = TextFor(e.Item); base.OnRenderArrow(e); }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                TextRenderer.DrawText(e.Graphics, "✓", e.Item.Font, e.ImageRectangle, TextFor(e.Item),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }

        sealed class MenuColors : ProfessionalColorTable
        {
            readonly Theme t;
            public MenuColors(Theme t) { this.t = t; UseSystemColors = false; }
            public override Color ToolStripDropDownBackground { get { return t.Back; } }
            public override Color ImageMarginGradientBegin { get { return t.Back; } }
            public override Color ImageMarginGradientMiddle { get { return t.Back; } }
            public override Color ImageMarginGradientEnd { get { return t.Back; } }
            public override Color MenuBorder { get { return t.Line; } }
            public override Color MenuItemBorder { get { return t.Hover; } }
            public override Color MenuItemSelected { get { return t.Hover; } }
            public override Color MenuItemSelectedGradientBegin { get { return t.Hover; } }
            public override Color MenuItemSelectedGradientEnd { get { return t.Hover; } }
            public override Color MenuItemPressedGradientBegin { get { return t.Hover; } }
            public override Color MenuItemPressedGradientMiddle { get { return t.Hover; } }
            public override Color MenuItemPressedGradientEnd { get { return t.Hover; } }
            public override Color SeparatorDark { get { return t.Line; } }
            public override Color SeparatorLight { get { return t.Back; } }
        }
    }
}
