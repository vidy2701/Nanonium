# LarpKeys

A small mod (`mods\LarpKeys.dll`, loaded by larp's mods loader) for players who use Kerosene with mouse and keyboard.

- **F5 opens the Kerosene menu** (as F4 does) instead of larp's *force on-foot* switch. Pressed by habit while
  driving, force on-foot took the gas off `W` and put it back on the left mouse button.
- **F8 does nothing** instead of cycling the vehicle camera's auto-center (and saving it to `controls.ini`).
- **Auto-center off at every start**: rewrites only the `vehicle_auto_center = ...` line of `controls.ini` to `0`
  when it loads (byte for byte otherwise, written beside it and moved in place).

How: a `WH_GETMESSAGE` hook on the game window's thread turns the F5 / F8 key messages into `WM_NULL` before larp's
window procedure sees them; on a first F5 press (not a repeat, Alt not held, game in front) it sends F4 down and up.

`LarpKeys.ini` (beside the DLL):

```ini
[keys]
f5_opens_menu=1
f8_off=1
[camera]
auto_center_off_at_start=1
```

Build: `build.cmd` (MSVC x64). It also builds `test.exe`, which checks the hook on a test window: F5 and F8 are
swallowed, `W` passes, F5 fires once per press and never with Alt or on a repeat.
