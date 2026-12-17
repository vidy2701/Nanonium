@echo off
rem Play Nanonium as an Xbox Series S: lower internal settings, for testing only.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bin\launch-nanonium.ps1" -SeriesS -BgOff -Async -Ahead %*
pause
