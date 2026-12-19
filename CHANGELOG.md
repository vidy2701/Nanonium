# Changelog

Measurements are from the reference PC in the [README](README.md#the-numbers): RX 7800 XT, Ryzen 7 7800X3D, Windows 11 25H2, 1080p, Series X settings, no frame generation, 3 scripted runs per setup.

## Nanonium 1.1 (2026-12-19)

**Added**
- Busy-scene governor (`LARP_LOD_GOVERNOR=<fps>`, `LARP_LOD_GOVERNOR_MIN`; launcher switch, off by default): object detail distance follows the card's work per frame, measured from idle time on both host queues every 2 s, stepping down while over budget and back up after two light windows. Busiest downtown street, paced at 45, 3 runs each: 41.1 to 43.3 fps, 1% low 34.1 to 36.6, median frame-to-frame jump 1.34 to 0.84 ms.
- Black mission phone photos: a readback copy takes the texture's layout from this list's own earlier write of it (ported from Thanos larp 6.2's `layout_for_copy`). Awaiting confirmation in game.
- Launcher 1.1: frame generation (FSR 2x) and motion blur switches, diagnostics recording, PresentMon screen capture with a plain-words verdict, the build name read from the exe.
- Hitch lines name textures placed per frame, the time placing them and the longest placement. A log line per new kind of readback item.

**Changed**
- Shader translator: the legacy multiply's exact path tests `min(|a|,|b|) == 0`. Benchmark spot: 1% low 37.7 to 38.7, slowest moment 29.8 to 34.3 fps.
- Deeper pre-cleared memory stock for texture reads (128 KiB and up, 192 MiB).

**Tested and left off**
- Texture upload pacing (`LARP_MIP_FRAME_MB`), texture heaps made ahead (`LARP_TEXTURE_HEAPS_AHEAD`), and the governor's grass and clutter stage (`LARP_LOD_GOVERNOR_CLUTTER_MIN`): no gain, or worse, on the downtown benchmark. In the code for study, off unless set.

## Nanonium 1.0 (2026-12-17)

First public release, on the Sousa larp 1.3.2 (rc.6) base.

**Added**
- Real D3D12 compute queue for the game's compute work (`LARP_COMPUTE_QUEUE=1`): 43.0 to 45.9 fps, about 1.4 ms faster per frame at every draw count.
- Static and smooth frame pacing at the flip wait (`LARP_FRAME_PACING`, `LARP_FRAME_PACING_FPS`), ported from larp-more-better 0.6.0. Static at 45: median frame-to-frame change 1.51 to 0.45 ms, p99 25.3 to 24.2 ms, for 0.4 fps.
- Held graphics signals (`LARP_HOLD_SIGNALS=1`, off): experimental, no gain measured, kept for study. Per-call-site send counters in the log.
- Benchmark: `bench.ps1 -SeriesS`, `-DataDir`, `-Tries`, and real saves copied aside and restored after every run. `benchcompare.py` with frame-to-frame change columns.
- Nanonium launcher: compute queue and rendering fixes switches, frame pacing picker, builds list with one-click switching, Series S benchmarks.

**Kept on**
- The rc.6 rendering fixes (shadow comparison sampler, 16-bit depth bias, AMD constant-buffer sentinel), screenshot-checked: same picture, 0 fps cost.

**Tested and left off**
- Wave32 compute and mesh shaders, copies on the graphics queue, sending lists as prepared: noise or slower. Numbers in the README.

## Before 1.0

Private test builds on my own PC, on the 1.3.0, rc.7 and 1.3.2 bases. What survived from them (the barrier sanitiser, frame-ahead release, background compiles off, the AMD first-lane shader fix) is in 1.0.
