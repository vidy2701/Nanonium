@echo off
rem Play Nanonium (Series X mode). The tuned profile: background recompiles off, the game's async compute on, frame-ahead on.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bin\launch-nanonium.ps1" -BgOff -Async -Ahead %*
pause
