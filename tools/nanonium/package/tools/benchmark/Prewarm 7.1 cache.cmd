@echo off
rem Builds 7.1's own shader cache (cache-7.1\) before comparing, so run 1 is not a cold start.
echo LARP_CACHE_DIR=%~dp0..\..\cache-7.1> "%TEMP%\nanonium-71.env"
echo LARP_SHADER_REPLACE=%~dp0..\..\bin\shader-replace-7.1>> "%TEMP%\nanonium-71.env"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0..\..\bin\launch-nanonium.ps1" -Prewarm -Exe larp-nanonium-7.1.exe -EnvFile "%TEMP%\nanonium-71.env" -LogName prewarm-7.1.log
pause
