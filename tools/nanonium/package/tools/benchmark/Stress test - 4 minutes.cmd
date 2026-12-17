@echo off
rem One long run: 2 minutes walking, 2 minutes turning. Watch logs\bench\stress for VRAM over time and hitches.
powershell -NoProfile -ExecutionPolicy Bypass -Command "& '%~dp0..\..\bin\bench.ps1' -At '-2364.97,-5529.35,3.17' -Label stress -Runs 1 -Walk 120 -Spin 120 -Set 'LARP_D3D12_BACKGROUND_OFF=1','LARP_ASYNC_COMPUTE=1','LARP_FRAME_AHEAD=1'"
pause
