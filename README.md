# GlowDown

A Windows tray utility that makes a laptop screen easier on the eyes, especially an OLED screen in a dark room. It reads the room's light through the built-in camera and sets brightness, warmth and contrast to match. It can dim below the panel's lowest setting, invert bright apps, and switch HDR off for everyday use.

<p>
</p>

<img src="docs/images/flyout.png" width="300" alt="GlowDown flyout with sample settings">
<img src="docs/images/teach.png" width="420" alt="Teach GlowDown with an example room reading">

## What it does

- **Match room now.** One click (or Ctrl+Alt+M) reads the room through the camera and sets brightness, warmth and contrast for that light. The room decides, not the clock: a dark room in the daytime gets dark-room settings.
- **Auto.** Reads the room every few minutes, when you come back to the laptop, and after waking or unlocking. A change you make by hand is kept until the room's light really changes.
- **It learns.** Teach GlowDown walks through your dark, lamp-lit and fully lit room once. After that, any adjustment you make within 2 minutes of a match is remembered for that light level.
- **Extra dim** below the panel's 0 %, using a colour filter, for a dark room at night.
- **Warmth** from 6500 K down to 2700 K, and it can follow the colour of the room's light (warm under a warm bulb, neutral under white light).
- **Contrast** from Softer to Crisper: soften the glow of white pages, or make text stand out.
- **Invert** turns white apps dark while keeping colours recognisable.
- **HDR on or off** from the panel, a hotkey, a preset or an app rule.
- **App rules:** invert, a preset or HDR while a chosen app is in front or full screen, undone when you leave it.
- **Full-screen pause:** videos and games show true colours.
- **Idle dim** fades the screen after a few minutes without input, which helps protect an OLED panel.
- **Tame white pages:** in the dark, a mostly white screen gets softened.
- **Hotkeys** for everything, all changeable. **Ctrl+Alt+Shift+Backspace** always returns the screen to normal.
- **Reading history:** the last 24 hours of room readings on the Learning tab, and a note when the camera can't be read (shutter closed, camera busy).
- **Updates** from Settings > About: the installed copy downloads, verifies and installs the new version and restarts; a portable copy opens the download page.
- **Safe exit.** When GlowDown exits or crashes, the colour filter goes away, and the screen never jumps from very dark to bright.

## Privacy

- The camera is used only for a few seconds per reading. GlowDown keeps two numbers from it, how bright and what colour temperature. No picture is saved, shown or sent anywhere.
- The screen sample is the whole screen shrunk to 32 x 20 pixels and averaged to one number in memory, then discarded.
- GlowDown checks GitHub for updates when you open **Help > About GlowDown** from the tray, click **Check for updates**, or enable weekly checks. The About tab links to the project and its releases. An installed copy verifies the installer against the release's SHA256 checksums before running it. A portable copy opens the download page.
- You can turn off room sensing (Settings > Room sensing) and use presets, hotkeys and the schedule instead.

## Install

Get the latest release from the [Releases](../../releases) page. It needs 64-bit Windows 10 (1809) or later.

- **GlowDown-Setup-x.y.z.exe** installs for you alone, with no administrator prompt. It adds a Start menu entry and an uninstaller, and can start GlowDown when you sign in. Settings are kept in the registry under `HKCU\Software\GlowDown`.
- **GlowDown-x.y.z-portable.zip**: unzip anywhere and run `GlowDown.exe`. Settings and the log stay in that folder (`GlowDown.ini`, `GlowDown.log`).

The files aren't code-signed, so Windows SmartScreen may warn the first time: choose **More info**, then **Run anyway**. `SHA256SUMS.txt` has the checksums.

On first start, GlowDown offers a short setup and **Teach GlowDown** (about 3 minutes, with a lamp you can switch on and off).

## Using it

- **Left-click** the moon in the notification area for the panel, or right-click it for the menu. Drag the panel by its title to move it. Click **×** to close the panel and leave GlowDown running in the tray.
- **Reset screen**, beside **Pause**, clears GlowDown's display effects and restores the brightness and HDR settings captured before GlowDown started, when available. Click **Resume** to bring back the previous look.
- **Right-click a preset** to save the current settings into it.
- **Settings** (the gear) has General, Presets, Room sensing, Learning, App rules, Hotkeys, Schedule and About.
- **Dark** uses the Midnight Ink palette. Choose Dark, Light or System in **Settings > General**.

| Hotkey | Action |
|---|---|
| Ctrl+Alt+M | Match room now |
| Ctrl+Alt+P | Next preset |
| Ctrl+Alt+PageUp / PageDown | Brightness up / down |
| Ctrl+Alt+End / Home | Warmer / cooler |
| Ctrl+Alt+I | Invert on/off |
| Ctrl+Alt+H | HDR on/off |
| Ctrl+Alt+A | Auto on/off |
| Ctrl+Alt+Shift+Backspace | Panic: back to a normal screen until resumed (fixed) |

Command line, to a running copy: `GlowDown.exe --match`, `--pause`, `--resume`, `--show`, `--preset <name>`, `--check-updates`, `--exit`.

## Limits

- The colour filter covers every screen; hardware brightness applies to the laptop's own panel only.
- Windows' secure screens (UAC prompts, the lock screen) don't show the colour filter.
- Windows' own colour filters and Magnifier's invert use the same mechanism, so only one can be active. GlowDown detects this and says so.
- Some games in exclusive full screen may bypass the filter.

## Uninstall

Use **Settings > Apps** (installed copy) or delete the folder (portable copy). The installer keeps your settings for a later reinstall. To remove them, delete `HKCU\Software\GlowDown` and `%LOCALAPPDATA%\GlowDown`.

## Build

Uses the C# compiler that ships with Windows; there's no SDK to install.

```powershell
.\build.ps1                    # builds GlowDown.exe and runs its self-test
.\release.ps1                  # also builds the portable zip and the installer (needs Inno Setup 6)
.\installer\test-installer.ps1 # installs and uninstalls a test build of the installer
.\tools\make-icon.ps1          # redraws GlowDown.ico
.\tools\build-probe.ps1        # hardware probe: Probe.exe display | camera | light [n] | details
```

See [the UI design](docs/ui.md) for how GlowDown works.

## License

[MIT](LICENSE)
