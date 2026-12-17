@echo off
call "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat" >nul
cd /d "%~dp0"
cl /nologo /O2 /MT /W4 /utf-8 /DLARPKEYS_TEST LarpKeys.c test.c /Fe:test.exe user32.lib kernel32.lib || exit /b 1
del LarpKeys.obj
cl /nologo /O2 /MT /W4 /utf-8 /LD LarpKeys.c /Fe:LarpKeys.dll user32.lib kernel32.lib || exit /b 1
