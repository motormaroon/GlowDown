# Build plan

Each phase ends with a build, `--self-test`, a check on the real hardware and a commit. The design is in [ui.md](ui.md).

| Phase | Contents | Done when |
|---|---|---|
| **1. Core engine** | Settings (registry or INI), log, display control (hardware brightness, HDR, colour filter), the colour maths (extra dim, warmth, contrast, invert), the fader with uneven fade speeds, the room meter (with exposure settle detection and the black-out window), the matcher (log-scale blending, merging nudges, the "only rises with room light" rule), single instance, panic hotkey, a temporary tray menu, `--match`, `--pause`, `--exit`, `--self-test` | Match room now works from the tray and the command line on the target laptop, and exit and crash never leave the screen brighter than it was |
| **2. Everyday UI** | Theme, flyout, on-screen indicator with Undo, full tray menu, Auto (on return from away, on wake or unlock, on a timer, with the margin), learning from nudges | Daily use is possible without opening Settings |
| **3. Setup and settings** (built) | First run, Teach GlowDown (black and grey readings, the screen-light model), Settings window (all tabs), conflict checks (Night light, colour filters, Magnifier), right-click a preset button in the flyout or tray to **Save current settings as …** (saves on purpose, no 2-minute window, to the preset clicked) | A fresh install can be set up end to end |
| **4. Rules and extras** (built) | App rules with the 3 s delays, pausing the filter for full-screen apps, idle dim, hotkeys page, schedule, the in-memory screen sample | All features in ui.md are in |
| **5. Release** (0.1.0 released as a pre-release, repo still private) | Icon, README with screenshots, installer and portable zip, CI build and self-test, a privacy check of the whole history. An update check (manual, or weekly if turned on) followed in 0.2.0. Still to do: the final review before making the repository public | Ready to make the repository public |
