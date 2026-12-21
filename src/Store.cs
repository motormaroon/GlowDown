using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace GlowDown
{
    // Where settings live: the registry for an installed copy, GlowDown.ini
    // next to the exe for a portable one. Both are sections of key=value text.
    interface IStore
    {
        string Get(string section, string key);
        void Set(string section, string key, string value);
        List<string> Sections();
        void DeleteSection(string section);
        void Flush();
        string Describe();
    }

    sealed class IniStore : IStore
    {
        readonly string file;
        readonly List<string> order = new List<string>();
        readonly Dictionary<string, List<KeyValuePair<string, string>>> data =
            new Dictionary<string, List<KeyValuePair<string, string>>>(StringComparer.OrdinalIgnoreCase);
        bool dirty;

        public IniStore(string file)
        {
            this.file = file;
            if (File.Exists(file)) Parse(File.ReadAllLines(file, Encoding.UTF8));
        }

        // For tests: an INI held in memory.
        public static IniStore FromText(string text)
        {
            var s = new IniStore(null);
            s.Parse(text.Replace("\r\n", "\n").Split('\n'));
            return s;
        }

        void Parse(string[] lines)
        {
            string section = "General";
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                if (line[0] == '[' && line.EndsWith("]")) { section = line.Substring(1, line.Length - 2).Trim(); Ensure(section); continue; }
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string value = line.Substring(eq + 1);
                int comment = value.IndexOf(" ;");
                if (comment >= 0) value = value.Substring(0, comment);
                SetRaw(section, line.Substring(0, eq).Trim(), value.Trim());
            }
        }

        List<KeyValuePair<string, string>> Ensure(string section)
        {
            List<KeyValuePair<string, string>> list;
            if (!data.TryGetValue(section, out list))
            {
                list = new List<KeyValuePair<string, string>>();
                data[section] = list;
                order.Add(section);
            }
            return list;
        }

        void SetRaw(string section, string key, string value)
        {
            var list = Ensure(section);
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i].Key, key, StringComparison.OrdinalIgnoreCase)) { list[i] = new KeyValuePair<string, string>(key, value); return; }
            list.Add(new KeyValuePair<string, string>(key, value));
        }

        public string Get(string section, string key)
        {
            List<KeyValuePair<string, string>> list;
            if (!data.TryGetValue(section, out list)) return null;
            foreach (var kv in list) if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
            return null;
        }

        public void Set(string section, string key, string value)
        {
            if (Get(section, key) == value) return;
            SetRaw(section, key, value);
            dirty = true;
        }

        public List<string> Sections() { return new List<string>(order); }

        public void DeleteSection(string section)
        {
            if (!data.ContainsKey(section)) return;
            data.Remove(section);
            order.RemoveAll(s => string.Equals(s, section, StringComparison.OrdinalIgnoreCase));
            dirty = true;
        }

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("; GlowDown settings. This file makes this copy portable; keep it next to GlowDown.exe.");
            foreach (string section in order)
            {
                sb.AppendLine();
                sb.AppendLine("[" + section + "]");
                foreach (var kv in data[section]) sb.AppendLine(kv.Key + "=" + kv.Value);
            }
            return sb.ToString();
        }

        public void Flush()
        {
            if (!dirty || file == null) return;
            // Write a temporary file first, so a crash never leaves a half-written INI.
            string tmp = file + ".tmp";
            File.WriteAllText(tmp, ToText(), new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(tmp, file, null);
            else File.Move(tmp, file);
            dirty = false;
        }

        public string Describe() { return "portable (GlowDown.ini)"; }
    }

    sealed class RegistryStore : IStore
    {
        const string Root = @"Software\GlowDown";

        public string Get(string section, string key)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Root + "\\" + section))
                return k == null ? null : k.GetValue(key) as string;
        }

        public void Set(string section, string key, string value)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Root + "\\" + section))
                k.SetValue(key, value, RegistryValueKind.String);
        }

        public List<string> Sections()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Root))
                return k == null ? new List<string>() : new List<string>(k.GetSubKeyNames());
        }

        public void DeleteSection(string section)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Root, true))
                if (k != null) k.DeleteSubKeyTree(section, false);
        }

        public void Flush() { }

        public string Describe() { return "installed (registry)"; }
    }
}
