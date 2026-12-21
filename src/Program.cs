using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace GlowDown
{
    static class Program
    {
        public const string Version = "0.3.2";
        public const string CommandWindowTitle = "GlowDown.Commands";
        const string MutexName = @"Local\GlowDown.SingleInstance";

        public static string ExeDir { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static bool Portable { get { return File.Exists(Path.Combine(ExeDir, "GlowDown.ini")); } }
        public static string ExePath { get { return System.Reflection.Assembly.GetExecutingAssembly().Location; } }

        // The window icon for Settings, Teach GlowDown and the first-run pages (set by the tray).
        public static System.Drawing.Icon AppIcon;

        [STAThread]
        static int Main(string[] args)
        {
            string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (cmd == "--self-test") return SelfTest.Run(Path.Combine(ExeDir, "GlowDown.self-test.txt"));
            if (cmd == "--render-notes" && args.Length > 1)
            {
                Theme.UsePerMonitorDpi();
                Tray.RenderNotes(args[1]);
                return 0;
            }

            bool created;
            using (var mutex = new Mutex(true, MutexName, out created))
            {
                if (!created) return Forward(args);
                if (cmd == "--exit") return 0; // nothing running

                Log.Init(Portable ? Path.Combine(ExeDir, "GlowDown.log")
                                  : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GlowDown", "GlowDown.log"));
                Theme.UsePerMonitorDpi();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += (s, e) => Log.Error("Unhandled", e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Error("Unhandled (fatal)", e.ExceptionObject as Exception ?? new Exception("unknown"));

                IStore store = Portable ? (IStore)new IniStore(Path.Combine(ExeDir, "GlowDown.ini")) : new RegistryStore();
                using (var controller = new Controller(store))
                using (var tray = new Tray(controller))
                using (var commands = new CommandWindow(controller, tray))
                {
                    try
                    {
                        controller.Start();
                        if (!controller.S.FirstRunDone) tray.OpenFirstRun();
                        commands.Run(args);
                        Application.Run();
                    }
                    finally { controller.Shutdown(); }
                }
                mutex.ReleaseMutex();
            }
            return 0;
        }

        // Another copy is running: hand it the command line, and for --exit wait until it has gone.
        static int Forward(string[] args)
        {
            IntPtr hwnd = Native.FindWindowEx(Native.HWND_MESSAGE, IntPtr.Zero, null, CommandWindowTitle);
            if (hwnd == IntPtr.Zero) return 1;
            string text = string.Join("\n", args);
            IntPtr mem = Marshal.StringToHGlobalUni(text);
            try
            {
                var cds = new Native.COPYDATASTRUCT { dwData = new IntPtr(0x474C4F57), cbData = (text.Length + 1) * 2, lpData = mem };
                Native.SendMessage(hwnd, Native.WM_COPYDATA, IntPtr.Zero, ref cds);
            }
            finally { Marshal.FreeHGlobal(mem); }

            if (args.Length > 0 && args[0].ToLowerInvariant() == "--exit")
            {
                for (int i = 0; i < 150; i++)
                {
                    Thread.Sleep(100);
                    bool created;
                    using (var m = new Mutex(false, MutexName, out created))
                    {
                        bool gone;
                        try { gone = m.WaitOne(0); }
                        catch (AbandonedMutexException) { gone = true; } // the other copy ended without releasing it
                        if (gone) { m.ReleaseMutex(); return 0; }
                    }
                }
                return 1;
            }
            return 0;
        }
    }

    // A hidden window that receives the command line of later copies and the global hotkeys.
    sealed class CommandWindow : NativeWindow, IDisposable
    {
        const int HotkeyPanic = 1, FirstAction = 10;
        readonly Controller c;
        readonly Tray tray;

        public CommandWindow(Controller c, Tray tray)
        {
            this.c = c;
            this.tray = tray;
            CreateHandle(new CreateParams { Caption = Program.CommandWindowTitle, Parent = Native.HWND_MESSAGE });
            Register(HotkeyPanic, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_SHIFT, (uint)Keys.Back, Hotkeys.Panic);
            RegisterActions();
            c.HotkeysChanged += RegisterActions;
        }

        bool Register(int id, uint mods, uint vk, string name)
        {
            if (Native.RegisterHotKey(Handle, id, mods | Native.MOD_NOREPEAT, vk)) return true;
            Log.Write("Hotkey " + name + " is already used by another program (error " + Marshal.GetLastWin32Error() + ")");
            return false;
        }

        // (Re)registers the configurable hotkeys; ones another program holds are noted for Settings.
        void RegisterActions()
        {
            c.HotkeyConflicts.Clear();
            for (int i = 0; i < Settings.HotkeyActions.Length; i++)
            {
                Native.UnregisterHotKey(Handle, FirstAction + i);
                string action = Settings.HotkeyActions[i], keys;
                uint mods, vk;
                if (!c.S.Hotkeys.TryGetValue(action, out keys) || !Hotkeys.Parse(keys, out mods, out vk)) continue;
                if (!Register(FirstAction + i, mods, vk, keys)) c.HotkeyConflicts.Add(action);
            }
        }

        public void Run(string[] args)
        {
            if (args.Length == 0) return;
            string cmd = args[0].ToLowerInvariant();
            if (cmd == "--match") c.MatchNow(c.S.BlankWhileMeasuring, "command line");
            else if (cmd == "--pause") c.Pause(null, false);
            else if (cmd == "--resume") c.Resume();
            else if (cmd == "--exit") Application.ExitThread();
            else if (cmd == "--show") tray.ShowFlyout();
            else if (cmd == "--check-updates") c.CheckForUpdates(true);
            else if (cmd == "--sample")
            {
                var m = ScreenSample.Mean();
                Log.Write(m == null ? "Screen sample: unavailable" : string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "Screen sample: {0:0.000} as seen, {1:0.000} as light{2}", m[0], m[1], c.Paused ? " (paused)" : ""));
                Log.Write("In front: " + (Foreground.Now() ?? new Foreground { App = "GlowDown" }) + "; active: " + c.ActiveRuleText + (c.FullScreenActive ? ", full screen" : "") + (c.IdleDimmed ? ", idle-dimmed" : ""));
            }
            else if (cmd == "--render" && args.Length > 1)
            {
                try { tray.Render(args[1]); } catch (Exception e) { Log.Error("Render", e); }
            }
            else if (cmd == "--preset" && args.Length > 1)
            {
                var p = c.S.Presets.Find(x => string.Equals(x.Name, args[1], StringComparison.OrdinalIgnoreCase));
                if (p != null) c.ApplyPreset(p); else Log.Write("No preset named \"" + args[1] + "\"");
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id == HotkeyPanic) c.Pause(null, true);
                else if (id >= FirstAction && id < FirstAction + Settings.HotkeyActions.Length) c.Hotkey(Settings.HotkeyActions[id - FirstAction]);
                return;
            }
            if (m.Msg == Native.WM_COPYDATA)
            {
                var cds = (Native.COPYDATASTRUCT)Marshal.PtrToStructure(m.LParam, typeof(Native.COPYDATASTRUCT));
                string text = Marshal.PtrToStringUni(cds.lpData) ?? "";
                string[] args = text.Length == 0 ? new string[0] : text.Split('\n');
                if (args.Length == 0) tray.ShowFlyout(); else Run(args);
                m.Result = new IntPtr(1);
                return;
            }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            c.HotkeysChanged -= RegisterActions;
            Native.UnregisterHotKey(Handle, HotkeyPanic);
            for (int i = 0; i < Settings.HotkeyActions.Length; i++) Native.UnregisterHotKey(Handle, FirstAction + i);
            DestroyHandle();
        }
    }
}
