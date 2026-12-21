using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Win32;

namespace GlowDown
{
    // "Start with Windows": a value under HKCU\...\Run. Windows only reads startup entries from
    // the registry, so a portable copy uses it too (turn it off before moving the folder).
    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "GlowDown";

        public static bool IsOn
        {
            get
            {
                try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(Name) != null; }
                catch (Exception) { return false; }
            }
        }

        // The entry exists but starts a copy somewhere else (for example an older folder).
        public static bool PointsElsewhere
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    {
                        string v = k == null ? null : k.GetValue(Name) as string;
                        return v != null && !string.Equals(v.Trim().Trim('"'), Program.ExePath, StringComparison.OrdinalIgnoreCase);
                    }
                }
                catch (Exception) { return false; }
            }
        }

        public static bool Set(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(Name, "\"" + Program.ExePath + "\"");
                    else if (k.GetValue(Name) != null) k.DeleteValue(Name);
                }
                Log.Write("Start with Windows: " + (on ? "on" : "off"));
                return true;
            }
            catch (Exception e) { Log.Error("Start with Windows", e); return false; }
        }
    }

    // Other things that change the screen's colours and would fight GlowDown's colour filter.
    static class Conflicts
    {
        public static List<string> Find()
        {
            var found = new List<string>();
            try
            {
                if (NightLightOn() == true)
                    found.Add("Night light is on. It warms the screen too, so warmth adds up twice. Turn it off in Settings › Display, and let GlowDown handle warmth.");
            }
            catch (Exception e) { Log.Error("Night light check", e); }
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\ColorFiltering"))
                    if (k != null && Convert.ToInt32(k.GetValue("Active", 0)) == 1)
                        found.Add("Windows colour filters are on. They use the same mechanism as GlowDown, so only one of them works at a time. Turn them off in Settings › Accessibility › Colour filters.");
            }
            catch (Exception e) { Log.Error("Colour filter check", e); }
            try
            {
                var p = Process.GetProcessesByName("Magnify");
                if (p.Length > 0)
                    found.Add("Magnifier is running. While it runs, GlowDown's colour filter may not apply. Close it with Win+Esc.");
                foreach (var x in p) x.Dispose();
            }
            catch (Exception e) { Log.Error("Magnifier check", e); }
            return found;
        }

        // Night light's state lives in a binary blob; byte 18 is 0x15 while it is on.
        static bool? NightLightOn()
        {
            const string key = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\"
                + @"default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";
            using (var k = Registry.CurrentUser.OpenSubKey(key))
            {
                var data = k == null ? null : k.GetValue("Data") as byte[];
                if (data == null || data.Length < 19) return null;
                return data[18] == 0x15;
            }
        }
    }
}
