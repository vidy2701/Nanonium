# Larp Launcher

A launcher for the Windows package: one window, deep-blue theme, every option of the package in one place, and a
report of each session next to the PLAY button.

## What it does

- **PLAY** runs `bin\launch.ps1` as `series-x.cmd` does (Series X / S, intro, shader check before start), hides
  while the game runs and comes back when it ends.
- **Session report** beside PLAY: how long the session ran and the **median frame time** (ms and fps) while in the
  world, read from `logs\play.log` (`times between presents` lines, weighted by frames, only minutes the session
  watch counted in the world). The last sessions are listed on the Play page and kept in `logs\sessions.csv`.
- **Pages**
  - *Play*: game folder, console, intro, shader check, frame rate, stream budget, render scale, F9 panel at start.
  - *In-Game Settings*: every row of the game's own settings file (`data\7952987A\settings.ini`, the F10 menu's
    file), built from its comments, so new rows show up by themselves.
  - *Graphics*, *Performance*, *Stability*: the package's `LARP_*` switches with a line on what each does.
  - *Controls*: keyboard driving, auto-center, mouse, radio volume (`Alt` + wheel), photo mode zoom direction,
    the LarpKeys helper's keys.
  - *Mods*: Kerosene, LarpKeys and ViceHook on or off (renamed to `.off`), or no mods at all.
  - *Advanced*: every switch `launch.ps1` sets or names, editable, each with Reset, and "Reset every switch".
- Options are saved as they change, into the files the package already reads: `options.ini`, `controls.ini`,
  `game-dir.txt`, `mods\LarpKeys.ini`, the game's settings file, and **`bin\overrides.ini`** for switches that differ
  from `launch.ps1`. Without `overrides.ini` nothing changes.

## Files

| File | |
|---|---|
| `Larp Launcher.ps1` | The launcher (PowerShell 5.1 + WPF, no install). `-SelfTest [-WriteTest]` checks it against a package without opening a window. |
| `stub.c`, `stub.rc`, `larp.ico`, `build.cmd` | `Larp Launcher.exe`: starts the script without a console window (MSVC: run `build.cmd`). |
| `icon.ps1` | Draws `larp.ico`. |
| `launch-overrides.ps1.txt` | The block `bin\launch.ps1` needs, placed before `$logs = Join-Path $here 'logs'`: it reads `bin\overrides.ini` after the script's own switches, so `series-x.cmd` uses the launcher's choices too. |

## Package layout

```
Larp\Larp Launcher.exe
Larp\bin\launcher\Larp Launcher.ps1
Larp\bin\launcher\larp.ico
Larp\bin\launch.ps1            (with launch-overrides.ps1.txt inserted)
```
