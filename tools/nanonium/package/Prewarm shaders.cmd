@echo off
rem Builds the shader cache (cache\) without starting the game. Run once after a new larp-nanonium.exe.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bin\launch-nanonium.ps1" -Prewarm %*
pause
