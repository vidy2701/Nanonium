@echo off
rem Writes the game's folder (the one with game_scarlett_master.exe) to game-dir.txt.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bin\configure.ps1" %*
pause
