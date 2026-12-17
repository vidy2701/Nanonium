NANONIUM
========
An AMD/Radeon performance build of the larp compatibility layer, tuned on an RX 7800 XT.
Internal test build. The first public release will be Nanonium 1.0.

START HERE
  Play Nanonium.cmd                  Play. The tuned profile (background recompiles off, async compute on, frame-ahead on).
  Nanonium Launcher.exe              Same thing with a window: profiles, graphics settings, sessions, benchmark, backups.
  Prewarm shaders.cmd                Builds the shader cache without starting the game. Run once after a new build.
  Play Nanonium - Series S mode.cmd  Runs as an Xbox Series S. For testing only.
  Set game folder.cmd                Only if you move the game. Writes game-dir.txt.

FOLDERS
  bin\                The program (larp-nanonium.exe), its DLLs, launch and benchmark scripts, replacement shaders.
  cache\              Translated shaders and pipelines. Safe to delete; it rebuilds (first start is slower).
  data\7952987A\      YOUR SAVES AND SETTINGS. saves\, storage\, settings.ini. Back this up.
  logs\               play.log (frame rate every 5 s), prewarm.log, bench\ (benchmark results).
  launcher\           The launcher's own state (session history, cache check).
  tools\benchmark\    Benchmark, stress test, card timing, 7.1 vs 7.0 compare.

SETTINGS FILES
  options.ini                    Read at each launch: frame-rate target, stream budget, render scale.
  data\7952987A\settings.ini     The game's graphics settings and the layer's options. F10 in game edits it too.
  bin\settings.recommended.ini   Copied to data\7952987A\settings.ini only if that file is missing.
  controls.example.ini           Keyboard and mouse layout. Copy to controls.ini to use it.
  game-dir.txt                   Where the game files are.

BENCHMARK
  tools\benchmark\Benchmark - 3 runs.cmd loads your save at a fixed spot (clock and weather frozen), walks,
  turns the camera, records 35 s, closes the game, and repeats. Hands off keyboard and pad.
  Results: logs\bench\<label>\summary.txt.

BACKUPS
  ..\Saves\ holds save backups: Nanonium backups, the pristine save, and Old builds\ (saves and settings
  from every build that used to be in this folder).

CREDITS
  Built on larp (GPL) and the Sousa/LarpCity line of builds. Frame-ahead comes from GimzzyLarp.
  Anything taken from another build is credited in the source README.
