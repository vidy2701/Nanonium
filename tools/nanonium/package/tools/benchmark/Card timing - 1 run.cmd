@echo off
rem One run with per-list GPU timing (LARP_CARD_TIMES) for finding where the frame goes. Slightly slower than a normal run.
powershell -NoProfile -ExecutionPolicy Bypass -Command "& '%~dp0..\..\bin\bench.ps1' -At '-2364.97,-5529.35,3.17' -Label card-timing -Runs 1 -CardTimes -Set 'LARP_D3D12_BACKGROUND_OFF=1','LARP_ASYNC_COMPUTE=1','LARP_FRAME_AHEAD=1'"
pause
