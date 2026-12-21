# GlowDown design (frozen for version 1)

Text sketches of every surface, and the rules behind them. Changes after this point are tracked as issues or in the changelog. The style follows Windows 11: Dark, Light or System theme, high-contrast colours when Windows uses them, and every label at 7:1 contrast or better.

**Dark theme.** Midnight Ink uses a deep navy background, lighter blue control surfaces, warm white text, and slate blue borders. Selected controls use a brighter fill, a stronger outline and bold text, with check marks where applicable, so their state stays visible through the warmth filter.

## How GlowDown decides

The room decides, not the clock.

**Match room now** takes a camera reading and sets brightness, warmth and contrast together:

1. It reads the room's brightness and light colour, and subtracts the screen's own light using the model from Teach GlowDown.
2. It blends between the nearest **reference points** on a log scale. A reference point pairs a room reading with settings. The three main ones are the **Dark**, **Lamp** and **Lit** presets; nudges add more points between them.
3. Warmth follows the room's light colour when the room isn't dark (within the limits set in Settings). In the dark it uses the Dark point's warmth.
4. It fades to the result: **dimming takes about 1 s, brightening about 8 s**, because eyes adjust to more light slowly.

**Auto** repeats the match:
- when you come back after 5 min or more without input;
- after waking or unlocking;
- on a timer: every 10 min on mains power, every 30 min on battery.

It only re-matches when the reading moves past a margin. A change of 2x or more applies at once, and a smaller one only after the next reading agrees.

**Invert** and **HDR** are never switched on by a room reading. They stay manual or follow app rules.

### Brightness: hardware first

GlowDown combines hardware brightness with software dimming. GlowDown uses one brightness scale:

```
  Extra dim zone          Hardware brightness
  -50 % ........ 0 % ........................ 100 %
  colour filter            panel's own brightness
  (darker than the         (WMI)
  panel allows)
```

Below 0%, the panel stays at its lowest brightness and the colour filter darkens further. If GlowDown exits or crashes, only the part below 0% can be lost, so the screen never jumps from very dark to bright. On a clean exit GlowDown fades the filter out over 1 s.

The colour filter also applies warmth, contrast and invert.

### Contrast

Five steps, from less contrast to more: **Softer · Soft · Normal · Crisp · Crisper** (stored as 2, 1, 0, -1, -2).

| Step | What it does | For |
|---|---|---|
| Softer / Soft | White level 80 % / 90 %, colours 16 % / 8 % less saturated; blacks untouched | Big white pages (or Invert) glowing in a dark room |
| Normal | Nothing | — |
| Crisp / Crisper | Tone line steepened around a dark pivot (0.2): slope 1.1 / 1.2, so dark greys go towards black and light greys towards white; whites clip | Dim text on dark backgrounds |

The steps are spaced evenly by their effect on dim text: grey text (0.65) on dark grey (0.12) reads **4.8, 5.7, 6.8, 7.9 and 9.2 to 1** from Softer to Crisper, about 17 % per step either way. Soft scales text and background down together, so it changes the ratio less than its white-level change suggests; the Crisp slopes are set to match. The self-test checks the spacing.

In dim light the eye needs a larger contrast ratio to see the same edge, so the Dark point defaults to Crisp.

### Learning from nudges

- Adjusting brightness, warmth or contrast within 2 minutes of a match saves a reference point at that room reading.
- A point within about 15% (on the log scale) of an existing one replaces it rather than adding another.
- Brightness must only rise as the room gets brighter. A nudge that would break this also moves its neighbours. Warmth and contrast have no fixed direction.
- At most 12 points are kept. The oldest nudge point is dropped first; taught points are never dropped automatically.
- The indicator says "Learned: a bit dimmer at this light level · **Undo**". Undo is available for 10 s.
- Each point records whether HDR was on. Matching uses the points recorded with the current HDR state, and falls back to the others when there are none.

### Defaults before teaching

GlowDown starts with these preset defaults:

| Point | Room reading | Brightness | Warmth | Contrast |
|---|---|---|---|---|
| ☾ Dark | 2 or less | -20% (extra dim) | 3400 K | Crisp |
| 💡 Lamp | about 9 | 30% | room colour, at least 4000 K | Normal |
| ☀ Lit | about 90 | 60% | room colour | Normal |

## 1. First run

A short setup, shown once. Every page can be skipped.

```
┌ Welcome to GlowDown ──────────────────────────────────┐
│  1 of 3   Room sensing                                │
│                                                       │
│  GlowDown can use the camera to measure how bright    │
│  your room is. It reads a few frames, keeps only two  │
│  numbers (brightness and light colour), and never     │
│  saves or sends a picture. The camera light will      │
│  come on for a few seconds each time.                 │
│                                                       │
│        [ Use the camera ]    [ Not now ]              │
└───────────────────────────────────────────────────────┘
  2 of 3  HDR is on. For everyday reading it's easier on the eyes off.
          [ Turn HDR off ]  [ Leave it on ]      (shown only when HDR is on)
  3 of 3  Teach GlowDown your rooms now (about 3 minutes)?
          [ Teach now ]  [ Later: use the defaults ]
```

It also checks once for conflicts and says so: Windows Night light on, a Windows colour filter or Magnifier in use, or Lenovo's eye-care mode on.

## 2. Tray icon

```
  ^  [☾]  ENG  18:42        <- ☾ filled   = Auto in control
                               ☾ outline  = Manual
                               ☾ + dot    = Paused (screen back to normal)
```

- **Left-click:** the flyout. **Right-click:** the menu.
- **Tooltip:** `GlowDown · Matched between Dark and Lamp · 12% · 3600 K · checked 2 min ago`

## 3. Flyout (left-click)

```
┌──────────────────────────────────────────────┐
│ ⋮⋮ GlowDown        [Auto · 10 min ▾] [⚙] [×] │
├──────────────────────────────────────────────┤
│  ┌────────────────────────────────────────┐  │
│  │         ◎  Match room now              │  │
│  └────────────────────────────────────────┘  │
│  Room    Lamp · 8.0 · 5000 K · just now      │
│  Set     30 % · 4800 K · Normal              │
│  Auto    Every 10 min · next 19:42           │
├──────────────────────────────────────────────┤
│  [☾ Dark] [💡 Lamp] [☀ Lit] [📖 Reading] [+] │
│                                              │
│  Brightness ├─░░░░┼──────●──────────┤  30 %  │   <- ░ = extra dim zone
│  Warmth     ├─────────────●─────────┤ 4800 K │
│  Contrast                                    │
│  ( Softer | Soft | •Normal | Crisp | Crisper)│
│                                              │
│  [ Invert ]  [ HDR: Off ]                    │
├──────────────────────────────────────────────┤
│  [ Pause ▾ ]           [ Reset screen ]      │
└──────────────────────────────────────────────┘
```

- **Match room now** blacks out the screen for its 2–5 s reading (it can be turned off in Settings). The button shows `Reading the room…`. Any key or click cancels.
- **Auto ▾** opens a row of choices: Off, or a reading every 5, 10, 15, 30 or 60 minutes (on battery never more often than every 30). The **Auto** line says how often, when the next reading is due, and `holding your change` after a manual adjustment.
- **Sliders and contrast** change the screen live. Changing one while Auto is on holds your change until the room changes level. A change within 2 minutes of a match is learned.
- **Preset buttons:** Dark, Lamp and Lit are the three main reference points. Clicking one applies it. Right-clicking one offers **Save current settings as Dark** (or Lamp, …): it saves brightness, warmth and contrast to that preset on purpose, with no 2-minute window, and keeps the preset's room reading. Undo is offered for 10 s. Others, such as Reading, are plain favourites. A clicked preset stays until the next match.
- **Pause ▾:** 15 minutes, 1 hour, or until resumed. The screen returns to normal by fading, using the uneven fade speeds.
- **Reset screen** clears GlowDown's display effects immediately and restores brightness and HDR to the values captured before GlowDown started, when available. Click **Resume** to bring back the previous look, or choose a new look.
- The mouse wheel moves the slider under the pointer, and arrow keys move the focused control. Click **×**, press Esc, or click outside to dismiss the flyout. GlowDown stays in the tray.
- **Moving it:** drag the header (the ⋮⋮ grip and the title). It opens where it was left next time, kept fully on screen if monitors or scaling change. Double-click the header to put it back in the corner by the notification area. It stays above the taskbar and its overflow panel.

## 4. Tray menu (right-click)

```
┌──────────────────────────────────┐
│  Match room now                  │
│  Auto: every 10 min           ▸  │──▸  Off / intervals / status / Teach GlowDown…
│  Presets                      ▸  │──▸  Dark / Lamp / Lit / Reading
│  Undo learned change             │     (while available)
│  ──────────────────────────────  │
│  Pause                        ▸  │──▸  15 minutes / 1 hour / Until I resume
│  Reset screen                    │
│  Display                      ▸  │──▸  Invert / HDR
│  ──────────────────────────────  │
│  Settings…                       │
│  About GlowDown…                 │
│  Exit                            │
└──────────────────────────────────┘
```

While paused, **Resume** replaces the **Pause** submenu. **Reset screen** works the same way as in the flyout. Auto is available when the camera is enabled, and HDR appears when supported. To save a look, right-click its preset in the flyout. **About GlowDown…** checks for updates and links to the log.

![GlowDown right-click tray menu in Midnight Ink](images/tray-menu.png)

**Exit** fades the colour filter out and leaves hardware brightness where it is. Brightness and HDR saved at start-up are put back only if the user chooses **Restore my original brightness and HDR on exit** in Settings (off by default).

## 5. On-screen indicator

About 1.5 s, or 10 s when it offers Undo. It makes no sound, leaves nothing in the notification centre, and appears in a slightly different place each time so that nothing burns into the panel.

```
        ┌───────────────────────────────────┐
        │  ☾  Matched · 12 % · 3600 K       │
        │     Room got darker               │
        └───────────────────────────────────┘

        ┌───────────────────────────────────┐
        │  ✓  Learned: a bit dimmer here    │
        │                         [ Undo ]  │
        └───────────────────────────────────┘
```

## 6. Settings window

One window with tabs on the left. Changes apply at once; there's no OK button.

**History and camera problems (0.3.0).** The Learning tab's "Now" section became **Last 24 hours**: room readings on a log scale with the Dark, Lamp and Lit levels as dashed lines; filled dots for Auto, rings for Match room now, x along the bottom for failed readings (`HistoryChart`, saved as numbers in the settings, at most 24 hours and 400 points). When Auto can't read the room, a "!" note says why once per kind of problem, until a reading works again; Match room now always says why. Problems are short phrases for the flyout; error codes go to the log only.

**Notes (0.2.1).** On-screen notes sit in the bottom-right corner by the tray (nudged a little each time, for the OLED), not in the middle of the screen. Every note has an x; a click anywhere on it closes it, and hovering keeps it up. A plain note stays 2.5 s, a "Learned" note 6 s; its Undo also stays in the tray menu ("Undo what was just learned") for 15 minutes. `GlowDown.exe --render-notes <folder>` draws the notes in its own process, so it works while another copy runs.

**About and updates.** The tray's **About GlowDown…** opens the themed About tab and checks for a newer published version, including prereleases. About shows the current version and check result and links to the GitHub project and Releases page. Weekly checks are optional. When it finds a newer version, an installed copy offers to download the installer, verify it against SHA256SUMS.txt, and run it. A portable copy offers to open the download page. If GitHub requires sign-in, open **Releases** in your browser.

![GlowDown About in Midnight Ink](images/settings-about.png)


**As built in phase 4**, the tabs are General, Presets, Room sensing, Learning, App rules, Hotkeys and Schedule (and About from 0.2.0), in a window of fixed height that fits a 1080p-class screen at 150 %. The warmth range ("follows the room between … and …") moved to the bottom of Presets; the panic-key note to Hotkeys.

**Layers.** The controller keeps the look you chose apart from what's on screen. On top of your choice, in this order: an app rule (Invert, Normal screen or a preset), or else full-screen pause (warmth, contrast and invert off; brightness stays), or else Tame white pages (at least Soft); then idle dim caps brightness. The sliders always show your choice. Teach GlowDown measures without the layers.

- **App rules:** a rule starts after the app has been in front (or full screen) for 3 s and ends 3 s after you leave; GlowDown's own windows don't end it. HDR rules put HDR back as it was when the rule ends, and on exit.
- **Full screen** means the window covers its whole monitor (a maximized window stops at the taskbar, so it doesn't count; with an auto-hiding taskbar it may).
- **Idle dim:** after 2/5/10/15 min without input, brightness goes to Dim 30, Dim 15, 0 % or 10 %, and comes back quickly at the next input. Not while an app is full screen or holds the display on (Windows' "display required" request, made by playing video and presentations).
- **Screen sample:** the whole screen shrunk to 32 x 20 in memory, averaged and discarded, every 3 s in the dark (for Tame white pages), else every 30 s and at each reading. Windows applies GlowDown's colour filter after the point where the sample is taken. The screen's share of a reading scales with the sample's light against typical content (0.2 linear, close to Teach's grey patch).
- **Tame white pages:** in the dark, a screen more than 70 % bright for two samples gets at least Soft; it ends below 55 % for two samples.
- **Hotkeys:** all configurable except the panic key; keys need Ctrl, Alt or Win; a combination is moved, not duplicated, when given to another action. Brightness steps are 5, warmth steps 200 K; within 2 minutes of a match they are learned like any nudge.
- **Schedule:** used only when room sensing is off. Each time applies its preset once; a change by hand stays until the next time.

As built in phase 3 the tabs are **General**, **Presets**, **Room sensing** and **Learning** (the learned-points table, Teach GlowDown, Forget learned levels, Reset to defaults, and the current reading and screen-light model, split out of Room sensing so each tab fits a 1080p-class screen). Schedule, App rules and Hotkeys arrive in phase 4. Also as built:

- Room sensing adds "Away means no input for 3/5/10/15 min" and on/off for the come-back and wake/unlock triggers.
- General has "Show what changed on screen"; problems and the "Learned … Undo" note always show.
- Presets: any preset can follow the room's light colour (except Dark, which defines the dark warmth); Invert is offered only for favourites, since room points never invert.
- Teach GlowDown reads twice per step: screen black (the room's own light) and screen mid-grey (128). The difference, divided by the share of light the screen gives at the brightness used, is the screen's own light at 100 %; later steps average with earlier ones. A step warns if its reading isn't clearly above the previous step's. Teach un-pauses and puts the measured look on screen before reading, so the share it divides by is what is displayed. The screen's own light is taken only from steps whose room reading is at least 3: in the dark the camera sits on its black floor and the difference is distorted. Auto never takes away more than 60 % of a reading as screen light, so an overestimate can't turn a lamp-lit room into "dark". Closing after teaching matches the room; cancelling puts back the look from before.

### 6a. General

```
┌ GlowDown Settings ────────────────────────────────────────────────┐
│ ▌General       │  Start with Windows          [✓]                 │
│  Presets       │  Theme                       [ System     ▾ ]    │
│  Room sensing  │  Show changes on screen      [✓]                 │
│  Schedule      │                                                  │
│  App rules     │  When GlowDown starts                            │
│  Hotkeys       │    ( ) Normal screen                             │
│                │    ( ) The last settings                         │
│                │    (●) Match the room                            │
│                │                                                  │
│                │  On exit  [ ] Restore my original brightness     │
│                │               and HDR                            │
│                │                                                  │
│                │  Full screen video and games                     │
│                │    [✓] Pause warmth, contrast and invert while   │
│                │        an app is full screen                     │
│                │                                                  │
│                │  Idle dim (OLED care)                            │
│                │    [✓] After [ 5 min ▾] without input, dim to    │
│                │        [ -20 % ▾]; restore at the next input     │
│                │                                                  │
│                │  Safety: Ctrl+Alt+Shift+Backspace pauses         │
│                │  GlowDown at once and returns the screen to      │
│                │  normal.                                         │
│                │  Conflicts: none found          [ Check again ]  │
└────────────────┴──────────────────────────────────────────────────┘
```

### 6b. Presets

```
┌ GlowDown Settings ────────────────────────────────────────────────┐
│  General       │  ┌───────────────────┐                           │
│ ▌Presets       │  │ ☾ Dark   room 1.5 │  Name   [ Dark          ] │
│  Room sensing  │  │ 💡 Lamp  room 8.0 │                           │
│  Schedule      │  │ ☀ Lit   room 93  │  Brightness ├░┼─●────┤ -20%│
│  App rules     │  │ 📖 Reading        │  Warmth     ├──●─────┤3400K│
│  Hotkeys       │  └───────────────────┘  Contrast  (Normal|Soft|•Softer)
│                │  [+ New] [Duplicate]    Invert      [ ]          │
│                │  [Delete] [↑] [↓]       HDR   [ Leave as is ▾ ]  │
│                │                                                  │
│                │  Dark, Lamp and Lit are the room reference       │
│                │  points: they can be renamed and edited but not  │
│                │  deleted. Their room readings come from Teach    │
│                │  GlowDown.                                       │
│                │  [ Preview ]  shows this preset for 10 s         │
└────────────────┴──────────────────────────────────────────────────┘
```

### 6c. Room sensing

```
┌ GlowDown Settings ────────────────────────────────────────────────┐
│  General       │  [✓] Use the camera to sense room light          │
│  Presets       │                                                  │
│ ▌Room sensing  │  Auto matches                                    │
│  Schedule      │    [✓] when I come back after [ 5 min ▾] away    │
│  App rules     │    [✓] after waking or unlocking                 │
│  Hotkeys       │    [✓] every [ 10 min ▾] on mains power,         │
│                │              [ 30 min ▾] on battery              │
│                │    Skips when another app uses the camera or     │
│                │    the privacy shutter is closed.                │
│                │                                                  │
│                │  [✓] Black out the screen while Match room now   │
│                │      reads (more accurate; Auto never does)      │
│                │                                                  │
│                │  What GlowDown has learned                       │
│                │  ┌─────────────────────────────────────────────┐ │
│                │  │ Room   Brightness  Warmth   Contrast  From  │ │
│                │  │  1.5      -20 %    3400 K   Softer    Dark  │ │
│                │  │  4.0        5 %    3800 K   Soft      Nudge │ │
│                │  │  8.0       30 %    room     Soft      Lamp  │ │
│                │  │ 80.0       60 %    room     Normal    Lit   │ │
│                │  └─────────────────────────────────────────────┘ │
│                │  [ Teach GlowDown… ] [ Forget nudges ] [ Reset ] │
│                │                                                  │
│                │  Room now: 8.0 (screen's own light removed: 1.5) │
│                │  Warmth follows the room between [3400] and      │
│                │  [6500] K; in the dark the Dark preset's warmth. │
│                │  [✓] Account for what's on screen (a tiny        │
│                │      brightness sample, kept in memory only)     │
│                │                                                  │
│                │  Only numbers are kept. No picture is saved or   │
│                │  sent anywhere.                                  │
└────────────────┴──────────────────────────────────────────────────┘
```

**Teach GlowDown…** has three steps: Dark, Lamp and Lit. Any step can be skipped.

```
┌ Teach GlowDown ───────────────────────────────────────┐
│  Step 1 of 3: Your darkest setup                      │
│                                                       │
│  Set the room the way it usually is when it's dark,   │
│  sit where you usually sit, then click Measure.       │
│  The screen goes black for a few seconds, then shows  │
│  a grey patch for 2 s.                                │
│                                                       │
│  Room light:  1.5     Screen's own light:  +4.0 at 100%│
│                                         [ Measure ]   │
│                                                       │
│  Now adjust until the screen feels comfortable:       │
│    Brightness ├░┼─●──────┤  -20 %                     │
│    Warmth     ├──●───────┤  3400 K                    │
│    Contrast   ( Normal | Soft | •Softer )             │
│                                                       │
│            [ Save and next ]   [ Skip ]   [ Cancel ]  │
└───────────────────────────────────────────────────────┘
```

Why it blacks out the screen: an OLED's black pixels are fully off, so a black screen removes the screen's own light completely. Each step takes two readings:

1. **Black screen:** the room's own light.
2. **Mid-grey patch at the current brightness, for 2 s:** how much the screen adds at your distance. Grey is used because white would glare in a dark room.

That gives the screen-light model: (grey - black) x brightness x content brightness. Auto subtracts this estimate instead of blacking out the screen. The black screen closes on any key or click, after the reading, or after 8 s at most.

### 6d. Schedule

Off by default. It's only for use without a camera.

```
│  [ ] Use a schedule (ignored while room sensing is on)           │
│  From [07:00] [ ☀ Lit ▾]   From [19:00] [ 💡 Lamp ▾]   [+ Add]   │
```

### 6e. App rules

```
┌ GlowDown Settings ────────────────────────────────────────────────┐
│ ▌App rules     │  ┌──────────────────────────────────────────────┐│
│                │  │ App               Action          While      ││
│                │  │ vlc.exe           HDR on          Full screen││
│                │  │ EXCEL.EXE         Invert          In front   ││
│                │  └──────────────────────────────────────────────┘│
│                │  [+ Add…] [Pick a running app…] [Edit] [Delete]  │
│                │                                                  │
│                │  Actions: a preset, Invert, HDR on, HDR off, or  │
│                │  Normal screen. A rule starts after the app has  │
│                │  been in front (or full screen) for 3 s and ends │
│                │  3 s after you leave it; then the previous state │
│                │  comes back.                                     │
└────────────────┴──────────────────────────────────────────────────┘
```

### 6f. Hotkeys

| Action | Default |
|---|---|
| Match room now | Ctrl+Alt+M |
| Next preset | Ctrl+Alt+P |
| Brightness up / down | Ctrl+Alt+PgUp / PgDn |
| Warmer / cooler | Ctrl+Alt+End / Home |
| Invert on/off | Ctrl+Alt+I |
| HDR on/off | Ctrl+Alt+H |
| Auto on/off | Ctrl+Alt+A |
| Pause / resume | (none) |
| **Panic: pause until resumed** | **Ctrl+Alt+Shift+Backspace** (fixed, always on) |

Click a box and press the new keys. A ⚠ marks a combination that another program already uses.

## 7. Where settings are stored

A file named `GlowDown.ini` next to `GlowDown.exe` makes a copy portable.

| | Installed copy | Portable copy (zip) |
|---|---|---|
| Program | `%LOCALAPPDATA%\Programs\GlowDown` (no admin) | Any folder |
| Settings | Registry: `HKCU\Software\GlowDown` | `GlowDown.ini` next to the exe |
| Log | `%LOCALAPPDATA%\GlowDown\GlowDown.log` | `GlowDown.log` next to the exe |
| Start with Windows | `HKCU\...\Run`, value `GlowDown` | The same (Windows only reads startup entries from the registry); turn it off before moving the folder |
| Uninstall | Keeps the settings for a later install | Delete the folder |

Both go through one settings interface. Lists use numbered sections in the INI and numbered subkeys in the registry:

```ini
[General]
Theme=System
AutoEnabled=1
AutoMinutesMains=10
AutoMinutesBattery=30
BlankWhileMeasuring=1

[Screen]                  ; screen-light model from Teach GlowDown
LightAt100=4.0

[Preset.1]                ; Dark, Lamp and Lit are presets with a room reading
Name=Dark
Room=1.5
Hdr=0
Brightness=-20
Warmth=3400
Contrast=Softer

[Learned.1]               ; a nudge point
Room=4.0
Hdr=0
Brightness=5
Warmth=3800
Contrast=Soft

[AppRule.1]
Process=vlc.exe
Action=HdrOn
While=FullScreen

[Restore]                 ; written before changing the screen, cleared on a clean exit
Brightness=43
Hdr=1
```

**After a crash** the colour filter is gone, but hardware brightness and HDR stay as GlowDown left them. That's safe, because the hardware part is never darker than what the user chose. If `[Restore]` is still there at the next start, GlowDown logs that the last session didn't end cleanly, then matches the room as usual.

**Privacy:** settings hold only numbers, preset names and the program names used in app rules.

## 8. Command line

| Command | What it does |
|---|---|
| `GlowDown.exe` | Starts, or opens the flyout of the copy already running |
| `GlowDown.exe --show` | Opens the flyout (for a shortcut or a launcher key) |
| `GlowDown.exe --match` | Reads the room and applies the matched settings |
| `GlowDown.exe --preset "Dark"` | Applies a preset |
| `GlowDown.exe --pause` / `--resume` | Pauses or resumes |
| `GlowDown.exe --exit` | Closes the running copy |
| `GlowDown.exe --self-test` / `--status` | Built-in checks and a hardware report |

## 9. Known limits

- **External monitors:** the colour filter applies to every screen; hardware brightness only to the laptop's.
- **Windows' secure screens** (UAC prompts, the lock screen) skip the colour filter. Hardware brightness still applies there.
- **Exclusive full-screen games** may bypass the colour filter. To be tested.
- **Magnifier and Windows' own colour filters** share the same mechanism, so only one can be active at a time. GlowDown detects this and says so.

## Later (not in version 1)

- **Room history:** a graph of the last 24 hours of readings.
- **Tame white pages:** in the dark, lower the white level a little when the screen is mostly white.
- **External monitor brightness** over DDC/CI.
