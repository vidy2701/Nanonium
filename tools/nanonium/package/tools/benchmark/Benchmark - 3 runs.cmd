@echo off
rem 3 benchmark runs with the Play Nanonium profile at the save's start spot. Hands off keyboard and pad.
rem Results: logs\bench\nanonium\summary.txt
powershell -NoProfile -ExecutionPolicy Bypass -Command "& '%~dp0..\..\bin\bench.ps1' -At '-2364.97,-5529.35,3.17' -Label nanonium -Runs 3 -Set 'LARP_D3D12_BACKGROUND_OFF=1','LARP_ASYNC_COMPUTE=1','LARP_FRAME_AHEAD=1'"
pause
