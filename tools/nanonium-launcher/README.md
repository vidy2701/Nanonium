# Nanonium Launcher

One window for playing, tuning and measuring Nanonium (v0.3: compute queue, frame pacing, rc.6 fixes switch, build switching). Put `Nanonium Launcher.exe` in the Nanonium folder,
beside `series-x-Nanonium.cmd`. It drives `bin\launch-nanonium.ps1`, so PLAY starts exactly what the .cmd files start.

- **Play:** profile (Full quality, Fast, Baseline or your own mix), the switches with what each measured, PLAY.
- **Display / Graphics:** every row of `data\7952987A\settings.ini` the build reads, grouped, searchable. Saving
  changes only the value lines and keeps a one-time backup of the file.
- **Sessions:** the numbers of every play session started from here and every benchmark (menus and load screens left out).
- **Benchmark:** the scripted run (`bin\bench.ps1`) with the current profile, 1, 3 or 5 runs.
- **Tools:** shader cache state and pre-warm, save backups and restore, folders.

No trainers, no World page, nothing that changes what you own.

Build on Windows: `powershell -File build.ps1` (uses the .NET Framework's own csc.exe). From Linux:
`./build-linux.sh` (mono mcs against the .NET Framework 4.8 reference assemblies). Output in `build/`, not committed.
Parts of the idea (cache status from the game's log, save backups) follow SousaTrashBIN's RDNA4 launcher (GPL-3.0).
