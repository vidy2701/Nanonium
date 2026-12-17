# What LarpCity added (up to v1.1.11 / v1.1.11-amd)

"Cache: NONE" means you can update without clearing your shader cache.

## Release history

### v1.1.11 (stable for Windows NVIDIA and Linux/Proton; cache: none from `v1.1.7` to `v1.1.10`)

- Hot drawn-pipeline residency (`drawn-pipelines.txt`). LarpCity records only the graphics pipelines that real draws use, with no lock contention on the hot path, and saves the list every 20 s and on exit. From your second launch on it keeps that subset in memory, which removes first-use hitches while driving on 16 to 32 GB PCs without needing 64 GB of RAM. It has a built-in 4 GiB Windows commit-headroom guard against running out of memory. `LARP_PRELOAD=1` skips it, and `LARP_KEEP_DRAWN_PIPELINES=0` turns it off.

### v1.1.11-amd (AMD Radeon pre-release test)

Includes everything from `v1.1.9`, `v1.1.10` and `v1.1.11` (`#819` float null UAV, `drawn-pipelines.txt`, the +12% FPS speedups, direct mouse camera, Series S 4K UI cap, and the automatic TAA bypass with FSR, since reverted), plus:

- Pixel-shader `WaveReadLaneFirst` heap-index scalarization (#906, `LARP_HEAP_FIRST_LANE=1` on Windows AMD). It targets the remaining `0x887A0006` low-VA view-heap page faults on RDNA 2, 3 and 4 (`#151`, `#636`, `#430`) and leaves compute shaders alone.
- Survival of `amdxc64.dll` compiler crashes (#669, `LARP_COMPILER_GUARD=1`). It catches parallel compiler access violations (`#208`) on worker threads, records the bad keys in `warm-bad.txt`, replaces the worker, and caps AMD workers at 8 by default.
- Opt-in AMD Radeon Anti-Lag 2 (#671, `F10 -> antilag2` or `LARP_ANTILAG2=1`).
- A Windows-only `LARP_NO_LIVE_QUADS` gate (#1039), which fixes `#1087` rainbow glass and glow on RDNA 4 under Linux/Proton.

### v1.1.10 (cache: none)

- Direct 1:1 mouse camera is on by default for keyboard and mouse. `LARP_MOUSE_CAMERA=stick` (or `0`/`off`) brings back right-stick emulation.
- Series S 4K UI overlay swapchain cap (#1071).
- Series X shorthand sub-4K presets and a virtual-HUD UI pool fix (#1024).
- Automatic game TAA bypass with DLSS/FSR/DittoSR (#518, `LARP_KEEP_GAME_TAA=1` to opt out). This was later reverted: under DLSS, FSR and DittoSR the title runs its FidelityFX path instead of TAA2, so there is no second temporal pass to bypass. `taa` at `default` now keeps the title's own value, and `LARP_KEEP_GAME_TAA` is gone.
- Series S mode 7 to 6 TAA2 fallback, and automatic detection of the `dlss\` and `fsr\` folders (#444).
- Built-in RTX 40/50 MFG Unlocker from `2x` to `6x` (#640).
- F10 switch between Streamline and larp frame-generation pacing (#503).
- Opt-in warmed graphics pipeline residency for PCs with 64 GB+ of RAM (#915, `LARP_KEEP_GRAPHICS_PIPELINES=1`).
- Bounded parallel DXC builds (#531).
- 14 CPU, memory and stability fixes merged by maintainers: `#768`, `#778`, `#805`, `#809`, `#911`, `#914`, `#934`, `#939`, `#940`, `#1095`, `#1096`, `#1106`, `#1111`, `#1127`.

### v1.1.9 (cache: none)

- Measured on an RTX 3070 Ti, A/B: median FPS up 12% (`20.9 → 23.4`), p95 frame time down 20% (`60.3 → 48.0 ms`), p99 down 21% (`66.6 → 52.7 ms`), and the longest spike down 41% (`714.5 → 420.6 ms`). This came from uploading buffers once per submission, AVX2 shadow diffing, a lock-free `RangeSet`, and reusing DirectStorage scratch memory (`#926`, `#899`, `#820`, `#811`, `#827`, `#868`, `#866`).
- Fix for the RTX 5090 / Blackwell crash on entering the world (#819): typed null UAVs now match float channel formats.
- Less VRAM pressure on 8 to 12 GB cards (#887, and #641 with `LARP_KEPT_MIPS_MB=512`).
- Stale DLSS history reset (`#590`) and opt-in `LARP_REFLEX_SLEEP=0` (`#871`, `#770`).

### v1.1.8 (cache: none)

Fixed the progressive host RAM leak (`#795`, `#826`), removed the stutter every 5 seconds (`#464`, `#497`), fixed audio stutter and crackle (`#515`, `#860` `LARP_AUDIO_LOCK=1`), added automatic GPU selection on hybrid-GPU laptops (`#852`), fixed the DualSense R2 stuck trigger (`#875`) and 240 Hz+ DSC borderless (`#804`), added native `5120×1440` (`#508`) and a reversible F10 performance preset (`#824`), and fixed Linux/SteamOS/Proton issues (`#755`, `#738`, `#720`, `#498`). `v1.1.8-amd` brought the live-quads breakthrough (`#353`, `#430`).

### v1.1.7

- Windows PSO blobs scoped by driver, adapter and PIX (`#376`).
- Fix for the NVIDIA 616.x `ptxas` leak that used 40 to 139 GB (`#249`, `#452`).
- RAM-aware 9 or 12 pipeline workers (about 8% faster cold compile) and a blob-writer flush on exit.
- Configurable `LARP_PIPELINE_CACHE_DIR` / `pipeline_cache_dir` (`#512`).
- MFG Unlocker picks the Streamline backend automatically (`#492`, `#438`, `#473`).
- `memory:` diagnostics every minute (`#468`), Agility SDK loader (`#139`), crash stack-dump and watchdog switches (`#140`), full mouse button mapping, and an optional `.bat` that adds a Defender exclusion for the cache.

### v1.1.3 to v1.1.6

`#335` BRDF/LUT drop fix, `#240` d16 integer view fix, `#227` dual-heap (1M + 2M) replacement shaders on all channels, `#153` vehicle auto-center and handbrake, `#296` live ultrawide HUD placement and scale, `#247` AMD loop register reduction, `#320`/`#301`/`#306` cross-page shader, readback and hot-path performance, `#309` `LARP_SKIP_INTRO`/`LARP_SKIP_BINK`, `#211` frame-82 audio lock fix, BC7 texture decode fix, native `3440×1440`, a tabbed `F10` menu with a live Controls editor, and fixes for black ground tiles and save safety.

### v1.0.6 to v1.1.2

FULL ready-to-run zips, frame generation that leaves the UI and HUD out, MVFG frame generation on any GPU, Streamline FG, DittoSR, direct 1:1 mouse camera and world-map mouse, first-person view (`F7`), wave64 stall-guard retry, Wine/Proton fixes, the phone-call Opus/XMA2 audio fix, custom resolutions (`1440p`/`1080p`/`936p`/`720p`), the water mosaic fix, aspect-ratio pillarboxing, and the UI in 9 languages.

## Built-in features

- The UI comes in 11 languages: English, Deutsch, Français, Español, Italiano, Polski, Português (Brasil), Русский, Türkçe, 简体中文 and 繁體中文. Pick one with `--lang`, `LARP_LANGUAGE`, or the `F10` Language menu.
- Full mouse and keyboard support, with a live `F10 → Controls` editor (`LARP_CONTROLS=auto|mnk|pad`): Raw Input mouse look, direct 1:1 camera, world-map mouse, bindings for every mouse button, a keyboard driving toggle, and a custom `controls.ini`.
- Native DualSense, DualSense Edge and DualShock 4 over USB and Bluetooth, with rumble, lightbar (`LARP_DS_LIGHTBAR`), adaptive triggers that turn on when a DualSense is detected (`LARP_DS_TRIGGERS=0` turns them off), optional trigger rumble mirroring (`LARP_DS_TRIGGER_RUMBLE=1`), and PlayStation or PC key prompts (`LARP_PROMPTS=auto|playstation|keys|xbox`).
- Upscalers and frame generation: DLSS, FSR, DittoSR, MVFG, NVIDIA Streamline FG (`LARP_FG_BACKEND=streamline`, or chosen automatically when `LARP_MFG_UNLOCKER=1` is set and the Streamline files are present), Reflex, HDR10 (`LARP_HDR=1`), a live Exposure slider, and `LARP_MFG_UNLOCKER=1`. You choose the multiplier in the MFG Unlocker menu (Backspace by default) as well as in `F10`. Setup is in [setup-and-quickstart.md](setup-and-quickstart.md#6-mfg-unlocker-and-streamline-dlss-frame-generation).
- Tools: `larp nv-profile` sets the NVIDIA shader heap without Profile Inspector, `larp zip-logs` packs your logs with personal info removed, a startup advisor checks your hardware and driver, a `mods\` folder loads DLL/ASI mods, and `LARP_TRAINER=1` turns on the trainer.
