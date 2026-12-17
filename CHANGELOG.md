# Changelog

Measurements are from the reference PC in the [README](README.md#the-numbers): RX 7800 XT, Ryzen 7 7800X3D, Windows 11 25H2, 1080p, Series X settings, no frame generation, 3 scripted runs per setup.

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
