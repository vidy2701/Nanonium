@echo off
rem A/B: Nanonium 7.0 (bin\larp-nanonium.exe), 7.1 (bin\larp-nanonium-7.1.exe) and stock rc.4 with async on (bin\larp-stock.exe), same switches, 3 runs each.
rem 7.1 keeps its own shader cache (cache-7.1\) and replacement shaders (bin\shader-replace-7.1\) so the two never mix. Hands off keyboard and pad.
set C71=%~dp0..\..\cache-7.1
set S71=%~dp0..\..\bin\shader-replace-7.1
powershell -NoProfile -ExecutionPolicy Bypass -Command "& '%~dp0..\..\bin\bench.ps1' -At '-2364.97,-5529.35,3.17' -Label ab-7.0 -Runs 3 -Set 'LARP_D3D12_BACKGROUND_OFF=1','LARP_ASYNC_COMPUTE=1','LARP_FRAME_AHEAD=1'"
powershell -NoProfile -ExecutionPolicy Bypass -Command "& '%~dp0..\..\bin\bench.ps1' -At '-2364.97,-5529.35,3.17' -Exe larp-nanonium-7.1.exe -Label ab-7.1 -Runs 3 -Set 'LARP_D3D12_BACKGROUND_OFF=1','LARP_ASYNC_COMPUTE=1','LARP_FRAME_AHEAD=1','LARP_CACHE_DIR=%C71%','LARP_SHADER_REPLACE=%S71%'"
powershell -NoProfile -ExecutionPolicy Bypass -Command "& '%~dp0..\..\bin\bench.ps1' -At '-2364.97,-5529.35,3.17' -Exe larp-stock.exe -Label ab-stock-async -Runs 3 -Set 'LARP_D3D12_BACKGROUND_OFF=1','LARP_ASYNC_COMPUTE=1','LARP_FRAME_AHEAD=1','LARP_CACHE_DIR=%~dp0..\..\cache-stock','LARP_SHADER_REPLACE=%~dp0..\..\bin\shader-replace-stock'"
echo compare done
pause
