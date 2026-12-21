using System;
using System.IO;
using System.Text;

namespace GlowDown
{
    // A small rolling log. It records what GlowDown did and the numbers it
    // measured; never device paths, serial numbers, user folders or pictures.
    static class Log
    {
        const long MaxBytes = 128 * 1024;
        static readonly object Gate = new object();
        static string path;

        public static string Path { get { return path; } }

        public static void Init(string file)
        {
            path = file;
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
                var info = new FileInfo(file);
                if (info.Exists && info.Length > MaxBytes)
                {
                    // Keep the newer half.
                    string text = File.ReadAllText(file);
                    int cut = text.IndexOf('\n', text.Length / 2);
                    File.WriteAllText(file, cut > 0 ? text.Substring(cut + 1) : "");
                }
            }
            catch { path = null; }
        }

        public static void Write(string message)
        {
            if (path == null) return;
            lock (Gate)
            {
                try { File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine, Encoding.UTF8); }
                catch { }
            }
        }

        public static void Error(string what, Exception e)
        {
            // Builds have no debug symbols, so the trace holds method names only, no file paths.
            string trace = e.StackTrace ?? "";
            var lines = trace.Split('\n');
            if (lines.Length > 6) trace = string.Join("\n", lines, 0, 6);
            Write(what + ": " + e.GetType().Name + ": " + e.Message + (trace.Length > 0 ? "\n" + trace.TrimEnd() : ""));
        }
    }
}
