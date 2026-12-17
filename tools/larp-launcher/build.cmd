@echo off
call "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat" >nul 2>nul
cd /d "%~dp0"
rc /nologo stub.rc || exit /b 1
cl /nologo /O2 /MT /W4 stub.c stub.res /Fe:"Larp Launcher.exe" /link /SUBSYSTEM:WINDOWS user32.lib kernel32.lib || exit /b 1
