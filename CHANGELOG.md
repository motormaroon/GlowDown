# Changelog

## 0.3.4

- Reorganized the tray menu. **Reset screen** and **About GlowDown** are available directly, and **Resume** replaces **Pause** while paused. **Auto** contains **Teach GlowDown**, **Display** contains Invert and HDR, and **Presets** lists the looks you can apply.

## 0.3.3

- The GitHub project link, Releases link, and update check now use `motormaroon/GlowDown` directly.

## 0.3.2

- **Midnight Ink** replaces the black Dark theme with a deep navy background, slate-blue controls, and warm white text.
- **Help > About GlowDown** now opens the themed About tab from the tray, even after a hidden startup. It checks for newer published versions, including prereleases, and links to the GitHub project and Releases page. If GitHub requires sign-in, use the Releases link to check in your browser.

## 0.3.1

- **Reset screen** beside **Pause** clears GlowDown's display effects and restores the brightness and HDR settings captured before GlowDown started, when available. Click **Resume** to bring back the previous look.
- The **×** in the flyout header dismisses the flyout and leaves GlowDown running in the tray.

## 0.3.0

- **Reading history:** Settings > Learning shows the last 24 hours of room readings against the Dark, Lamp and Lit levels (filled dots for Auto, rings for Match room now, x for a reading that failed). Numbers only, kept with the settings.
- **Camera problems are no longer silent:** when Auto can't read the room (privacy shutter closed, camera busy in another app, no camera), a note says why, once per kind of problem until a reading works again. The flyout's Room line shows it too, in shorter words.
- Release notes now come from this changelog.

## 0.2.1

- On-screen notes sit in the bottom-right corner by the tray instead of the middle of the screen.
- Every note has an x, and a click anywhere on it closes it; hovering keeps it up. Learned notes last 6 s, others 2.5 s.
- "Undo what was just learned" stays in the tray menu for 15 minutes.

## 0.2.0

- **Check for updates** in a new Settings > About tab, or once a week if you turn that on (off by default). An installed copy downloads the new installer, checks it against the release's SHA256 checksums and installs it; a portable copy opens the download page.
- About also has a privacy summary and buttons for the log and the release page.

## 0.1.0

First release.

- Match room now and Auto: room light from the built-in camera sets brightness, warmth and contrast.
- Teach GlowDown (dark, lamp, lit) and learning from adjustments made within 2 minutes of a match.
- Extra dim below the panel's 0 %, warmth, a five-step contrast scale (Softer to Crisper), invert, HDR on/off.
- App rules, full-screen pause, idle dim, Tame white pages, a schedule for use without the camera, and configurable hotkeys.
- Installer (per user, no administrator prompt) and portable zip.
