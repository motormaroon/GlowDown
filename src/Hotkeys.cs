using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace GlowDown
{
    // Hotkeys as text ("Ctrl+Alt+M") <-> modifiers and a virtual key.
    static class Hotkeys
    {
        public const string Panic = "Ctrl+Alt+Shift+Backspace";

        public static readonly Dictionary<string, string> Labels = new Dictionary<string, string>
        {
            { "Match", "Match room now" }, { "NextPreset", "Next preset" },
            { "BrightnessUp", "Brightness up" }, { "BrightnessDown", "Brightness down" },
            { "Warmer", "Warmer" }, { "Cooler", "Cooler" },
            { "Invert", "Invert on/off" }, { "Hdr", "HDR on/off" }, { "Auto", "Auto on/off" }, { "Pause", "Pause / resume" },
        };

        static readonly Dictionary<Keys, string> Names = new Dictionary<Keys, string>
        {
            { Keys.PageUp, "PageUp" }, { Keys.PageDown, "PageDown" }, { Keys.Back, "Backspace" }, { Keys.Return, "Enter" },
            { Keys.Oemcomma, "," }, { Keys.OemPeriod, "." }, { Keys.OemMinus, "-" }, { Keys.Oemplus, "=" },
        };

        public static string KeyName(Keys k)
        {
            string n;
            if (Names.TryGetValue(k, out n)) return n;
            if (k >= Keys.D0 && k <= Keys.D9) return ((char)('0' + (k - Keys.D0))).ToString();
            return k.ToString();
        }

        // Text for a key press (with modifiers), or null if it isn't a usable hotkey: it needs
        // Ctrl or Alt (or the Windows key) so ordinary typing is never taken.
        public static string Format(Keys keyData, bool win)
        {
            Keys k = keyData & Keys.KeyCode;
            if (k == Keys.ControlKey || k == Keys.ShiftKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin || k == Keys.None) return null;
            bool ctrl = (keyData & Keys.Control) != 0, alt = (keyData & Keys.Alt) != 0, shift = (keyData & Keys.Shift) != 0;
            if (!ctrl && !alt && !win) return null;
            var parts = new List<string>();
            if (ctrl) parts.Add("Ctrl");
            if (alt) parts.Add("Alt");
            if (shift) parts.Add("Shift");
            if (win) parts.Add("Win");
            parts.Add(KeyName(k));
            return string.Join("+", parts);
        }

        public static bool Parse(string text, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Split('+');
            for (int i = 0; i < parts.Length - 1; i++)
            {
                switch (parts[i].Trim().ToLowerInvariant())
                {
                    case "ctrl": mods |= Native.MOD_CONTROL; break;
                    case "alt": mods |= Native.MOD_ALT; break;
                    case "shift": mods |= Native.MOD_SHIFT; break;
                    case "win": mods |= 0x8; break;
                    default: return false;
                }
            }
            string key = parts[parts.Length - 1].Trim();
            foreach (var kv in Names) if (string.Equals(kv.Value, key, StringComparison.OrdinalIgnoreCase)) { vk = (uint)kv.Key; return mods != 0; }
            if (key.Length == 1 && key[0] >= '0' && key[0] <= '9') { vk = (uint)(Keys.D0 + (key[0] - '0')); return mods != 0; }
            Keys k;
            if (!Enum.TryParse(key, true, out k)) return false;
            vk = (uint)k;
            return mods != 0;
        }
    }
}
