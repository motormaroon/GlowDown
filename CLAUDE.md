# GlowDown

A Windows tray utility that makes an OLED laptop screen easier on the eyes in a dark room: presets for brightness, extra dimming, warmth, contrast and smart invert; hotkeys; a time-of-day schedule; room-light sensing through the webcam; per-app rules; HDR on/off.

GlowDown targets Windows 10 and 11. Available controls depend on the hardware.

This project is standalone. It may borrow patterns from sibling projects, but it never references their files, builds or settings.

## Privacy and hygiene: the repo will become public

- Never commit email addresses (except GitHub no-reply addresses), names, tokens, keys, local user or computer names, paths inside a user profile folder, device instance IDs or serial numbers.
- Commits use the GitHub no-reply address. `tools/check-hygiene.ps1` enforces this and scans staged files; it runs from `.githooks/pre-commit` (`git config core.hooksPath .githooks`). Never bypass it with `--no-verify`.
- Runtime output (logs, settings, probe results, self-test files) is git-ignored. Logs and diagnostics must not record device paths, serials or user folders; camera readings are numbers only, never images.
- Screenshots for docs are rendered offscreen or checked for personal content before committing.
- Before the repo goes public: run `tools/check-hygiene.ps1 -All` and review the whole git history, not just the latest tree.

## Build

Plain C# 5 compiled with the .NET Framework `csc.exe` that ships with Windows, so no SDK is needed (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`, `/langversion:5`). WinForms for the UI. No NuGet packages.

- `build.ps1` builds `GlowDown.exe` and runs `--self-test` (must pass). Exit the running copy first: `.\GlowDown.exe --exit`.
- `release.ps1` builds, then makes `dist\GlowDown-<version>-portable.zip` (with an empty `GlowDown.ini`, which is what makes a copy portable), `dist\GlowDown-Setup-<version>.exe` (Inno Setup 6, `installer\GlowDown.iss`, per-user) and `SHA256SUMS.txt`; `-Publish [-Prerelease]` creates the GitHub release. Pass `-InnoCompiler <path>` when ISCC.exe isn't installed in a standard place. The version lives only in `Program.Version`; `CHANGELOG.md` needs a `## <version>` section, which becomes the release notes.
- `installer\test-installer.ps1 -InnoCompiler <path>` installs and uninstalls a separately named test build (into `.installer-validation\`) and puts the start-up entry back as it was.
- `tools\make-icon.ps1` redraws `GlowDown.ico` (committed; `build.ps1` embeds it).
- `tools\build-probe.ps1` builds `tools\Probe.exe`, the hardware probe (`display`, `camera`, `light [n]`, `details`). It shares `src\MediaFoundation.cs`.
- For development, an empty `GlowDown.ini` next to the exe (git-ignored) keeps settings out of the registry.
- `GlowDown.exe --render <folder>` (to the running copy) paints the flyout, indicator, every Settings tab, the Teach steps and the first-run pages in both themes into PNGs offscreen (the preset name box is a real text box and doesn't appear). Use it for visual checks and docs instead of screen captures, which can pick up whatever else is on screen.
- `GlowDown.exe --render-notes <folder>` draws the on-screen notes and the history chart (sample readings), in its own process: use it while the user's installed copy is running (only one copy can run; tell the user before exiting theirs).
- `GlowDown.exe --sample` logs the screen sample and the app in front (a quick check of the context watcher).
- PowerShell doesn't wait for GUI programs: use `Start-Process .\GlowDown.exe -ArgumentList --exit -Wait`.

## Code layout

`src\`: `Program` (entry, single instance, command line, hotkeys), `Controller` (state and actions), `Matcher` (room -> look, learning, Auto margin), `Fader` (uneven fades, hardware brightness writer), `ColorMath` (the 5x5 filter matrix), `Display` (WMI brightness, HDR, colour filter), `RoomMeter` + `MediaFoundation` (camera), `Blackout`, `Settings` + `Store` (registry or INI), `Tray` (icon, menu, notices, opens the windows), `Painted` (base for hand-painted windows: items, input, painting), `Flyout` (left-click panel), `SettingsWindow`, `TeachWindow` (Teach.cs), `FirstRun`, `Conflicts` (also `Startup`: the Run entry), `Context` (the app in front with its 3 s gate, the in-memory screen sample, the white-page gate), `Hotkeys` (text <-> keys), `Indicator` (on-screen notes), `HistoryChart` (Learning tab chart), `Updates` (update check), `Theme` (colours, DPI, menus), `Log`, `SelfTest`. Design: `docs\ui.md`; phases: `docs\plan.md`.

## Implementation notes

- The full-screen colour filter (Magnification API `MagSetFullscreenColorEffect`) works without admin rights; it is the dimming, warmth and invert engine. The gamma ramp can't dim below about 50% without an admin-only registry change, and HDR mode bypasses it.
- Brightness: WMI `WmiMonitorBrightness`, 101 levels.
- HDR state is read and set through `DisplayConfigGetDeviceInfo` / `DisplayConfigSetDeviceInfo` (ADVANCED_COLOR_INFO_2 and SET_HDR_STATE on Windows 11 24H2+, older ADVANCED_COLOR_STATE before that).
- Camera: locked (manual) exposure yields black frames. Room light comes from auto-exposure plus the per-frame capture metadata (exposure time, ISO): scene = mean luma / (seconds x ISO / 100). See `tools/RoomMeter.cs`.
