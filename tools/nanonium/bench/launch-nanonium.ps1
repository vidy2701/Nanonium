# Nanonium launch script. Starts the game with bin\larp-nanonium.exe and waits for it to end.
# Built from the larp 1.3.2 package's launch.ps1 (GPL; see README credits). Started by
# Play Nanonium.cmd (-BgOff -Async -Ahead), Play Nanonium - Series S.cmd, Prewarm shaders.cmd and the launcher.
# Shader cache: cache\. Replacement shaders: bin\shader-replace\. Saves and settings: data\7952987A\.
#
#   -BgOff    the D3D12 runtime's background shader recompiles off (LARP_D3D12_BACKGROUND_OFF)
#   -Async    the title's own async compute on (LARP_ASYNC_COMPUTE=1; the package turns it off), on a second queue
#   -RealQueue  that queue as a D3D12 compute queue (LARP_COMPUTE_QUEUE; default on Windows 25H2+, -NoRealQueue turns it off)
#   -Ahead    frame-ahead: CPU starts the next frame while the GPU finishes this one (LARP_FRAME_AHEAD)
#   -Exe x    another program in bin\ (bench.ps1); -EnvFile f: extra KEY=VALUE lines; -LogName n: logs\n
#
# The game's folder is read from game-dir.txt, the stream budget from options.ini. Logs: logs\play.log.
param([switch]$Intro, [switch]$SeriesS, [switch]$CpuSample, [switch]$Prewarm, [switch]$NoPrewarm, [switch]$BgOff, [switch]$Async, [switch]$RealQueue, [switch]$NoRealQueue, [switch]$Ahead, [switch]$Ports, [string]$Exe, [string]$EnvFile, [string]$LogName)
$ErrorActionPreference = 'Stop'
$bin = $PSScriptRoot
$here = Split-Path -Parent $bin
$larp = Join-Path $bin 'larp-nanonium.exe'
if ($Exe) { $larp = Join-Path $bin $Exe; if (-not (Test-Path -LiteralPath $larp)) { throw "no $larp" } }

$gameFile = Join-Path $here 'game-dir.txt'
if (-not (Test-Path $gameFile)) {
    Write-Host 'First start: Nanonium needs to know where your game files are.'
    & (Join-Path $bin 'configure.ps1')
    if (-not (Test-Path $gameFile)) { throw 'no game-dir.txt: run Set game folder.cmd' }
}
$gameDir = (Get-Content $gameFile -TotalCount 1).Trim().Trim('"')
$title = @('game_scarlett_master.exe', 'game.exe') |
    ForEach-Object { Join-Path $gameDir $_ } |
    Where-Object { Test-Path $_ } |
    Select-Object -First 1
if (-not $title) { throw "no game_scarlett_master.exe or game.exe in ${gameDir}: run Set game folder.cmd again" }

# options.ini: `key = value` lines, `;` starts a comment. A key left out keeps the value below.
$ini = Join-Path $here 'options.ini'
$opt = @{ stream_budget = 'default'; upscaler_scale = 'default' }
# The cap an older options.ini gave (60 when it named none): carried into settings.ini once, below.
$legacyRate = '60'
if (Test-Path $ini) {
    foreach ($line in Get-Content $ini) {
        $t = ($line -replace '[;#].*$', '').Trim()
        if (-not $t) { continue }
        $k, $v = $t -split '=', 2 | ForEach-Object { $_.Trim().ToLowerInvariant() }
        if ($null -ne $v -and $k -eq 'frame_rate') { if ($v -in '30', '40', '60') { $legacyRate = $v }; continue }
        if ($null -eq $v -or -not $opt.ContainsKey($k)) { throw "${ini}: not an option: $line" }
        $opt[$k] = $v
    }
}
if ($opt['stream_budget'] -notmatch '^(default|[1-9][0-9]{0,6})$') {
    throw "${ini}: stream_budget is default or a number of MB (as 2000), not $($opt['stream_budget'])"
}
if ($opt['upscaler_scale'] -ne 'default' -and $opt['upscaler_scale'] -notmatch '^(0?\.[0-9]+|1(\.0+)?)$') {
    throw "${ini}: upscaler_scale is default or a number in 0.33..1.0, not $($opt['upscaler_scale'])"
}

# Only these switches: none taken over from the shell this is started in.
Get-ChildItem env:LARP_* | ForEach-Object { Remove-Item "env:$($_.Name)" }
$env:LARP_CACHE_DIR = Join-Path $here 'cache'
$env:LARP_DATA_DIR = Join-Path $here 'data'
$env:LARP_SHADER_REPLACE = Join-Path $bin 'shader-replace'
if ($opt['upscaler_scale'] -ne 'default') { $env:LARP_UPSCALER_SCALE = $opt['upscaler_scale'] }
$env:LARP_DLSS_PATH = Join-Path $bin 'dlss'
$env:LARP_FSR_PATH = Join-Path $bin 'fsr'
$env:LARP_DS_TRIGGERS = '1'
$env:LARP_PROMPTS = 'auto'
$env:LARP_PROMPT_MOUSE_ICONS = '1'   # mouse icons in button prompts for mouse and keyboard
# Every pipeline the game has drawn before is made at the menu (longer menu load, no freeze
# at world entry while they are loaded one by one).
$env:LARP_PRELOAD_HOT_MAX = 'all'
# Leave off: '1' DEFERS cached compute pipelines to their first dispatch (fewer made at the menu, more hitching in play).
# $env:LARP_DEFER_CACHED_COMPUTE = '1'
# --- cnf-extras ports (all off unless set here) ---
# Views of per-frame memory named by a ring, not a shape kept for the run: no shape-table exhaustion
# around minute 8. A line a minute says the counts (gone / gone_verify / differ must stay 0).
$env:LARP_VIEW_SHAPES = '1'
# 128 MiB upload and card heaps made ahead on a worker, so none is made on demand in play.
$env:LARP_HEAP_AHEAD = '1'
# Small title buffer copies made ahead on a worker at view-write time (cnf-extras).
$env:LARP_BUFFER_AHEAD = '1'
# Heap and placed-buffer creations timed; each of 20 ms+ said in the log (report only).
# $env:LARP_HOST_STALL = 'report'
# Guard on the title's 16-bit record-set overflow (checks the game's bytes first; refuses on another build).
# $env:LARP_RECSET_GUARD = '1'          # off: avoid per-frame diagnostic overhead
$env:LARP_HOOK_CATCH = '1'
# Card waits in 1 s slices: a removed device or a 30 s wait ends the run with a reason instead of hanging.
$env:LARP_CARD_WAIT = '1'
# antilag2-fg test build: Anti-Lag 2 on, also while FSR frame generation runs (AMD SDK end-of-frame and frame-type signals).
$env:LARP_ANTILAG2 = '0'                # explicitly off (overrides settings.ini; AMD driver UpdateAntiLagState() slept 168-171 ms every ~20s with FSR 4.0.2 FG on RX 9070 XT)
# Anti-Lag 2's frame-generation signals while FSR frame generation runs (AMD SDK end-of-frame and frame-type markers).
# $env:LARP_ANTILAG2_FG = '1'           # off: FSR 4.0 swap chain handles FG pacing cleanly without 170 ms sleeps
# FSR frame generation presented by AMD's own frame-generation swap chain, which paces the generated frames.
$env:LARP_FSR_FG_PROXY = '1'
# FSR 4's frame generation (4.0.2) on that swap chain: fewer shadow, particle and edge artifacts than 3.1.
# Cards whose runtime refuses it fall back to FSR 3.1's frame generation by themselves.
$env:LARP_FSR_FG_VERSION = '4.0.2'   # '3.1.6' = older and softer in motion, but the car and screen-edge fixes work there (no smear behind a driven car)
# RC 3: AMD's 4.0 presenter = driver-assisted frame pacing (Adrenalin 26.10.1+, borderless/exclusive fullscreen, VSync off,
# inside the VRR range; bench: frame pacing 0.13 ms vs 1.17 ms on 3.1). A device removal was once reported on RDNA 4:
# if the GPU crashes with frame generation on, comment this line out (back to 3.1).
$env:LARP_FSR_FG_SWAPCHAIN_VERSION = '4.0'
$env:LARP_FSR_FG_UI = '1'            # RC 3: the HUD goes to AMD's FG swap chain as its own UI texture, sharp over every real and generated frame
# Intel XeSS (F10 upscaler; LARP_XESS_FG=2 for its frame generation): put Intel's libxess*.dll and libxell.dll in bin\xess.
$xess = Join-Path $bin 'xess'
if (Test-Path -LiteralPath (Join-Path $xess 'libxess.dll')) { $env:LARP_XESS_PATH = $xess }
# A submission's lists sent in groups as each is prepared (about 0.5 ms earlier on the GPU).
# $env:LARP_SEND_AS_PREPARED = '1'   # RC 7: off by default (RGP profiling showed ~1.9 ms/frame between-lists submission gaps on RDNA 4)
# The game's 30 s watchdog fed while one of LARP's own waits is open (never for the game's own hangs).
$env:LARP_FEED_ON_STALL = '1'
# Render and recording threads raised to the job pools' priority (the core-reserve half needs a hybrid CPU).
$env:LARP_RECORD_SIDE = '1'
$env:LARP_RECORD_SIDE_PARTS = 'priority'
# Disable mip-drain cap so world textures stream in at full speed.
$env:LARP_MIPS_BUDGET_MS = '0'
# -CpuSample (launch-nanonium.ps1 -CpuSample): where the processor time goes, by function and thread,
# for 60 s starting 3 min after launch (be in the world, at a spot that runs slow, by then).
# Summary in the log; counts in logs\cpu-sample-fp16.txt.
if ($CpuSample) {
    $env:LARP_CARD_TIMES = '1'
    $env:LARP_CPU_SAMPLE = '250'
    $env:LARP_CPU_SAMPLE_FROM = '180'
    $env:LARP_CPU_SAMPLE_SECONDS = '60'
    $env:LARP_CPU_SAMPLE_OUT = Join-Path (Join-Path $here 'logs') 'cpu-sample.txt'
}
# Optional A/B switches (off by default unless noted):
$env:LARP_FEED_DIRECT = '1'       # #1931 direct-write fed heap over GPU_UPLOAD (needs SAM/ReBAR; falls back to copies without)
$env:LARP_UNIFORM_LOADS = '1'       # #1001 AMD scalar compute loads (shader-cache change)
# $env:LARP_RESIDENCY_PRIORITY = '0'# #1450 WDDM residency priorities (on by default; Low sysmem tier omitted)
# $env:LARP_FG_CAR_FIX = '0'        # #1784 FSR 4.0.2 FG car disocclusion fix (on by default; also _CAR_SHADOW, _EDGE_FIX)
# $env:LARP_MFG_UNLOCKER = '1'
# $env:LARP_HDR = '1'               # #2046/#2051 HDR10 output (also toggleable in F10)
# Nanonium: no World page (cheats and spawns), no trainer, no owned add-ons.
# $env:LARP_MIP_BIAS = 'auto-soft'  # v1.3.0: off. The game's own upscaler texture bias now reaches the card by itself (frontier 6d88d32);
#                                      an extra bias here would add to it (shimmering textures).
# $env:LARP_MEM_LOG = '1'           # #2073 10s VRAM breakdown + DXGI budget overrun logging
# v1.2.4 opt-in ports (off until tested on more cards; each is one switch):
# $env:LARP_MESH_EXACT = '1'         # exact mesh shader vertex/primitive counts (shader-cache change)
$env:LARP_F16_NATIVE = 'hw-rne'      # RC 6: native SM 6.2 fptrunc + exact RNE fixup (jaxe port; shader-cache change; '1' = software bit-exact, 'hw' = raw fptrunc)
# The card decides two switches below: RX 6000 (RDNA 2) is not yet confirmed with LARP_KILLS_GO_ON,
# and LARP_CASTABLE_FORMATS is for RDNA 4 (RX 9000) only.
$gpuNames = try { (Get-CimInstance Win32_VideoController -ErrorAction Stop | ForEach-Object Name) -join '; ' } catch { '' }
$rdna2 = $gpuNames -match 'RX 6\d{3}'
$rdna4 = $gpuNames -match 'RX 9\d{3}'
if (-not $rdna2) { $env:LARP_KILLS_GO_ON = 'all' }  # PR #3535: no dark stair-stepped outlines above tree canopies (#3027; shader-cache change)
$env:LARP_FEED_MERGE = '1'          # fed-heap uploads planned as disjoint spans before copy-queue submission
$env:LARP_BCPACK_AVX2 = '1'         # AVX2 texture-decoder arithmetic
# CPU-aware worker sizing: <=12 logical cores (6C/12T) use 6 DStorage + 6 recording threads to avoid oversubscription; >12 keep 8 + 8.
$logicalCores = [Environment]::ProcessorCount
if ($logicalCores -le 12) {
    $env:LARP_DSTORAGE_WORKERS = '6'
    $env:LARP_SUBRENDER_WORKERS = '6'
} else {
    $env:LARP_DSTORAGE_WORKERS = '8'
}
$env:LARP_JOIN_WAKE = '1'           # wake job workers when the main thread waits on a task graph (20-40 ms frame jumps)
# $env:LARP_RANGE_LOCK = '1'          # redundant: hooks::range_allocator already hooks 0xbc0380 (+ 0xad52db -1 guard) unconditionally at startup
$env:LARP_VIEW_FINISH_GUARD = '1'   # fixes an endless view-finish probe that ends in the 30 s watchdog
# $env:LARP_FILES_BUFFERED = '1'      # RC 7: off by default (on 32 GB RAM, buffered reads + prefetch caused page-fault aiming stutters)
# --- performance defaults (tuned on RX 9070 XT 16 GB / Ryzen 5 7500F / 32 GB / NVMe / 2560x1440 144 Hz) ---
# Below-4K monitor: the game outputs at the monitor's size instead of 3840x2160 scaled down, render size kept
# (2560x1440 -> render 1920x1088). Does nothing when options.ini's upscaler_scale or a resolution is set.
$env:LARP_MATCH_MONITOR = '1'
$env:LARP_DSTORAGE_IO = 'handles'   # a file handle per DirectStorage worker: reads side by side on NVMe (was only set for -CpuSample)
$env:LARP_COPY_SLAB = '1'           # buffer copies placed in 64 MiB heaps: no 30-190 ms hitches from committed-buffer creation on AMD
$env:LARP_KEEP_WORLD_LOAD = '1'     # keep the pipelines made during the world load (no ~1.6 s frame at world entry)
$env:LARP_EVEN_PACING = '1'         # no catch-up frames after a slow one (frame generation shows those as judder)
$env:LARP_AUDIO_LOCK = '1'          # APU heap pages kept resident (no audio misses after long sessions; 32 GB RAM)
# --- v1.3.0 (EXPERIMENTAL build: 1% / 0.1% lows can be worse than v1.2.4-amd-full-4; see the release notes) ---
$env:LARP_PIPELINE_SKIP_MS = '1500'   # a draw is dropped (up to 1.5 s) while its new pipeline is made, instead of a freeze
$env:LARP_HITCH_MS = '40'             # every frame of 40 ms+ logged with what the layer did in it ('hitch:' in logs\play.log); attach play.log to stutter reports
# On by themselves; '0' turns each off (try these first if you get more stutter than v1.2.4-amd-full-4):
# $env:LARP_SHADOW_WAIT = '0'         # shadow draws wait for their pipeline instead of being skipped (fixes far-shadow flicker on AMD)
# $env:LARP_TILES_AFTER_COPIES = '0'  # texture tile mappings wait for the copies before them (fixes a tile/copy race)
# $env:LARP_HITCH_STACKS_MS = '150'   # diagnostic: every thread's stack for a frame still running past 150 ms (large log)
# $env:LARP_WEATHER_VERIFIED = '1'    # upstream 1.3.1's weather fix (also F10 > World > Weather fix); not together with LARP_WEATHER_FIX
# --- v1.3.0 RC 2 (EXPERIMENTAL): ports from GimzzyLarp, jaxe, harp, larp-winner and victory-bogdy. Each line can be
#     commented out on its own; if something looks wrong, turn them off one at a time and tell us which one it was.
# $env:LARP_MESH_EXACT = '1'          # RC 6: commented out for RDNA 4 (jaxe: caused under-bridge shadow flicker on RX 9070 XT; uncomment on RX 6000 / gun-shop crashes)
$env:LARP_TITLE_PRIO_CLAMP = '1'      # the game's threads at above normal at most (priority inversion; fewer 50 ms+ frames)
$env:LARP_PRIORITY_BOOST = 'keep'     # the game's call turning Windows' priority boost off is answered and not passed on
$env:LARP_TEXTURE_AT_CACHE = '1'      # per-thread cache for texture lookups (less lock contention on the recording threads)
$env:LARP_COPY_MEMO = '1'             # per-list memo for buffer-copy lookups while binding
$env:LARP_KEEP_USED = '1'             # pipelines drawn in earlier runs made at the menu and kept (first run only writes the list)
# $env:LARP_WAIT_SPIN_US = '50'         # off: spinning on every wait hurts 6-core CPUs by competing with the game's 14 job workers
$env:LARP_ANISOTROPY = '16'           # the game's anisotropic samplers (2x-8x) at 16x at least: sharper roads and ground at angles
$env:LARP_RT_FAST_TRACE = 'blas'      # RC 8: PREFER_FAST_TRACE on static BLAS only (per-frame TLAS keeps fast-build)
# $env:LARP_RT_STRUCT_CACHE = '1'       # off: 0 reuses observed in 100 min of play; removes log churn and any stale-BLAS risk
$env:LARP_ALIAS_SHARE = '1'           # RC 7: on (safe with #6026 pooled RT discard->read clear; saves ~650 MB VRAM & ~760 MB RAM on 16 GB cards)
$env:LARP_STREAM_AUTO = '1'           # streaming pool starts at the floor and grows only when full and the card has room (cards of 10 GB+)
$env:LARP_STREAM_FLOOR_MB = '3600'    # the floor (2000 left ground and trees missing)
$env:LARP_LOAD_RESET = '1'            # a frame reset 5 s after a load (cures post-load shadow/light flicker; one short hitch)
# 32 GB of RAM or more: preload 2 GB of file reads into the Windows file cache (dialed back from 6 GB in RC 7 to prevent RAM starvation / page-fault aiming stutters).
$ramGb = try { [math]::Round((Get-CimInstance Win32_ComputerSystem -ErrorAction Stop).TotalPhysicalMemory / 1GB) } catch { 0 }
if ($ramGb -ge 30) { $env:LARP_DSTORAGE_PREFETCH_MB = '2048' }
# $env:LARP_QUAD_PREWARM = '1'        # prewarm also makes every fade-in variant (re-run bin\prewarm.ps1; costs RAM)
# $env:LARP_VIGNETTE = 'off'; $env:LARP_NO_VIGNETTE = '1'  # no vignette (taste)
# LARP_AMD_LEAVE_OUT is on by itself on AMD (3 draws the driver loses the device at are left out); '=off' draws them
# $env:LARP_OWNED_SLAB = '0'          # only if the GPU freezes right after the world loads
# On by themselves in this build; '0' turns each off:
$env:LARP_ASYNC_COMPUTE = '0'         # RC 8/9 proven win: async compute off (+14% 1%/0.1% lows on RX 9070 XT, 1.6 ms CPU preparing, 0.5 ms jitter)
# $env:LARP_RECORD_ORDER = '0'        # recording tasks taken as queued instead of longest first
# $env:LARP_OPT_FENCE_WAIT = '0'      # the game's fence spin back instead of WaitOnAddress
# --- v1.3.0 RC 3 (EXPERIMENTAL): defaults from the 2026-12-10 bench on an RX 9070 XT. Each line can be commented out.
# $env:LARP_RDNA_FLOAT = '0xf'          # off: use built-in rdna::EXACT (0xd) for 1:1 Series X bit-exact float math
# $env:LARP_SHARPENING = '0.4'          # off: FSR 4.1.2 is natively sharp without RCAS ringing; unlocked for F10 menu
# RC 4: DirectStorage workers at normal priority on 8 cores or more (streaming keeps up there); on 6 cores or fewer
# (12 logical processors or fewer) below normal, so the game's render threads win over decompression bursts (MiniXS v2.2.1).
$env:LARP_DSTORAGE_PRIORITY = if ([Environment]::ProcessorCount -le 12) { '-1' } else { '0' }
$env:LARP_AUDIO_OFFLOAD = '1'         # Opus decode and convolution reverb on their own threads, off the game's mixer thread
$env:LARP_WEATHER_VERIFIED = '1'      # upstream 1.3.1's verified weather fix (also F10 > Weather fix); not with LARP_WEATHER_FIX
$env:LARP_NO_AIM_VIGNETTE = '1'       # no vignette / exposure re-meter when aiming or moving fast (fixes the aim stutter)
# Experimental (each one alone can be commented out if something looks wrong):
$env:LARP_CASTABLE_FORMATS = 'auto' # RDNA 4 DCC (native AGS detection): written sRGB textures typed + castable instead of typeless (falls back if the driver refuses)
$env:LARP_DESCRIPTOR_STRIPES = '1'  # up to 1,024 hashed descriptor-slot locks instead of 64 (8 recording threads)
$env:LARP_MEMORY_ORPHANS = '1'      # free host copies of buffers the game freed after 8 idle frames (less card memory held)
# $env:LARP_WEATHER_FIX = '1'        # dynamic weather and season fixes (sov87; with it, LARP_WEATHER_VERIFIED gives way)
# $env:LARP_NO_VIGNETTE = '1'; $env:LARP_NO_LENS_FLARE = '1'   # (LARP_NO_AIM_VIGNETTE is on in the RC 3 block)
# $env:LARP_LUMASHARPEN = '0.5'      # 0..3; $env:LARP_VIBRANCE = '0.2' # -1..1
# --- v1.3.2 RC 3: opt-in switches, all OFF unless you uncomment them. Which suit your card and CPU: see the
#     release notes (git.gtahub.st/sousanamain/larp/releases/tag/v1.3.2-rc.3). Each can be undone on its own.
# $env:LARP_FAST_FP = 'safe'         # RX 6000 / RX 7000 (RDNA 2/3): fast float math, NaN/Inf kept. Never 'full' on these. Pixels can change: compare screenshots; run prewarm.cmd after changing
# $env:LARP_FAST_FP = 'full'         # RX 9000 (RDNA 4): full fast float math (vodka-rdna's RX 9000 default). Same caveats; no gain measured at a GPU-bound 1440p here
# $env:LARP_RT_FAST_BUILD = 'tlas'   # ray tracing on, any RDNA: per-frame top levels built for speed (less GPU build time, same picture); works with LARP_RT_FAST_TRACE=blas above
# $env:LARP_RAGE_OPT = '1'           # CPU-bound PCs only (low fps while the GPU is not busy, e.g. 6-core CPUs): game-code CPU patches, experimental, retail game build only
# (LARP_FEED_DIRECT=1 above is the same switch as LARP_HEAP_DIRECT: it needs Windows 11 24H2 + Resizable BAR/SAM and falls back to copies by itself.)
# --- v1.3.2 RC 4: new opt-in switches, all OFF unless you uncomment them. What each does and which cards they suit:
#     the release notes (git.gtahub.st/sousanamain/larp/releases/tag/v1.3.2-rc.4). Each can be undone on its own.
# $env:LARP_RT_REFIT_LEASE = '1'         # any card, ray tracing on: vehicles keep their ray-traced shadows/reflections (refits the layer can't make in place are built in a range of its own). From OP-lite
# $env:LARP_ASTRA_RETICLE_RELAY = '1'    # RX 9000 only: draws the scope/zoom reticle AMD's crash workaround leaves out, without the mesh stage. From the RC7 reticle patch
# $env:LARP_WATER_DISTURBER_ORDER = '1'  # any card: foam/ripples on small water no longer drop out or double. One device removal seen in its author's testing: 'probe' only logs
# $env:LARP_STREAM_POOL_12G = '1'        # 16 GB+ cards: streaming pool ceiling raised past Series X's 6,236 MB (from LMB 0.5.0). Only helps with LARP_STREAM_AUTO/FLOOR above commented out
# HDR (F10 'hdr' row or LARP_HDR=1) behind an HDMI switch/capture/adapter that reports its own EDID: give the TV's measured values.
# $env:LARP_HDR_MAX_NITS = '600'; $env:LARP_HDR_FULL_FRAME_NITS = '400'; $env:LARP_HDR_MIN_NITS = '0.05'
# On by default in RC 4 ('0' turns each off): LARP_FAST_BCPACK (faster texture decoder), LARP_BOUNDED_LOOPS (full fog marches;
# shader-cache change), LARP_PLACE_AT_RESET (no slowdown after an F10 upscaler change), LARP_DROP_UNBUILT_RT (Radeon hang guard).
# AMD FSR Ray Regeneration 1.2.0 (RX 9000 / RDNA 4, bin\fsr\amd_fidelityfx_denoiser_dx12.dll):
# Off by default in RC 6 (opt-in). Set $env:LARP_FSR_RR = 'auto' (or '1') to enable on RDNA 4.
$env:LARP_FSR_RR = '0'
# $env:LARP_FSR_RR = 'auto'              # uncomment to enable AMD FSR Ray Regeneration on RDNA 4 (native AGS detection)
# $env:LARP_FSR_RR_SPLIT = '1'           # A/B split: left half = game's own reflections, right half = AMD RR
# $env:LARP_FSR_RR_SHARP = '1'           # sharper denoiser overrides (off by default: standard AMD defaults)
# $env:LARP_FSR_RR_ROUGH_SCALE = '0.5'   # 0.1..1: lower = narrower filter on glossy paint and glass
# $env:LARP_FSR_RR_STABILITY = '0.5'     # 0..1 history in motion: 0 = no trailing/blurrier, 1 (default) = sharper
$env:LARP_FSR_RR_BYPASS_TR = '1'         # 1 (default): fused LDS upsample + bypass past the game's reflection temporal pass; 0 = game's pass
# --- v1.3.0 RC 5 (EXPERIMENTAL): automatic FSR reactive mask generation & full-core preload ---
# Pipeline compile workers = every logical core instead of AMD's cap of 8 (faster menu/prewarm compiles; comment out to go back).
$env:LARP_PRELOAD_THREADS = 'max'
# Captures pre-alpha scene colour and runs AMD's GenerateReactiveMask before FSR upscaling to reduce
# ghosting on rain, particles, glass, and vehicle lights. Set to '0' to disable.
$env:LARP_FSR_REACTIVE = '0'            # pure FSR 4.1.2 ML without synthetic pre-alpha reactive mask (set '1' to enable)
$env:LARP_FSR_REACTIVE_THRESHOLD = '0'       # 0 = continuous 0..1 mask (default, better for FSR 4 ML), 1 = binary threshold
$env:LARP_FSR_REACTIVE_SCALE = '0.4'         # 0..4 (RC 8: tuned for FSR 4 continuous mode; 0.8 stripped temporal stability on night lights)
# $env:LARP_FSR_REACTIVE_CUTOFF = '0.2'      # 0..1 (default 0.2)
# $env:LARP_FSR_REACTIVE_BINARY = '0.9'      # 0..1 (default 0.9, used only when THRESHOLD=1)
# --- v1.3.0 RC 6 (EXPERIMENTAL): AMD AGS SDK + Jaxe perf/graphics ports ---
# RC 4: depth of field is now the F10 / settings.ini 'depth_of_field' row (off by default, zero cost; applies at the next
# start). Setting LARP_DOF here would pin the row: uncomment only to force it.
# $env:LARP_DOF = 'off'
# 0.5 ms Windows timer tick via NtSetTimerResolution for tighter audio mixer sleeps and frame-pacing wakes (500..1000 us).
$env:LARP_TIMER_RES_US = '500'
# Nanonium 7.3: frame pacing held at the flip wait (from larp-more-better 0.6.0). smooth: follows the real frame time,
# holding light frames so gaps vary less; static: fixed rate (LARP_FRAME_PACING_FPS, else the cap), re-anchored on
# late frames. Measured 2026-12-17 (RX 7800 XT, 25H2, compute queue on, 3 runs each; off measured twice): off 45.0/45.7 fps,
# frame-to-frame change median 1.51/1.68 ms, 95th 4.03/4.19, p99 25.3/24.9; static at 45: 44.6 fps, 0.45 / 2.02 ms, p99 24.2;
# smooth: no change (GPU-bound: holding early frames only shortens the next gap). Static 45 on by default; a drive check next.
if (-not $env:LARP_FRAME_PACING) { $env:LARP_FRAME_PACING = 'static' }
# The rate: the game's frame-rate target (options.ini frame_rate) unless LARP_FRAME_PACING_FPS is set. On a card
# that runs below the target the pacer only stops catch-up bursts; set the rate a little under what your card holds
# (the launcher's Frame pacing row, or LARP_FRAME_PACING_FPS) for the full effect. 45 suits an RX 7800 XT.
# rc.6 rendering fixes (shadow comparison sampler, 16-bit depth bias, AMD CBV sentinel): screenshot-checked 2026-12-17,
# same picture at the bench spot and 0 fps cost, so they stay at their on defaults (set each to '0' for the old behaviour).
# --- v1.3.0 RC 7 (EXPERIMENTAL): RDNA 4 Wave32 + Agility SDK 1.621.0 + aiming/streaming stutter fixes ---
# Native SM 6.6 Wave32 mesh shaders (cuts mesh VGPR pressure and doubles occupancy on RDNA 4; shader-cache change).
if ($rdna4) { $env:LARP_MESH_WAVE32 = '1' }   # Nanonium: RX 9000 only; wave64 measured +1.3% on an RX 7800 XT (38.8 vs 38.3 fps, 3 runs each)
# Route small/heap buffer copies onto the graphics queue to eliminate 44-58 ms cross-queue SDMA/WDDM fence stalls.
# Nanonium: on RX 9000 only. Measured 2026-12-15 on an RX 7800 XT: on, the fed heap's ~13,000 copies a frame
# cost 6 ms of the graphics queue (31.8 fps); off, they run on the copy queue beside it (35.6 fps, p99 37.9 -> 32.9 ms).
if ($rdna4) { $env:LARP_COPY_ON_GRAPHICS = '1' } else { $env:LARP_COPY_ON_GRAPHICS = '0' }
# --- v1.3.1: 64-Shader RT Tables + Hybrid GI + Clean FSR 4.1.2 + Flat Frame Pacing ---
# Native SM 6.6 [WaveSize(32)] on wave-independent compute shaders (8/12 top compute passes -> Wave32 on RDNA 4; shader-cache change).
if ($rdna4) { $env:LARP_COMPUTE_WAVE32 = '1' }   # Nanonium: RX 9000 only; wave64 measured +1.3% on an RX 7800 XT (38.8 vs 38.3 fps, 3 runs each)
# Tier 1 VRS off by default (1x2 smears fine hair strands even with discard/blend guard).
# $env:LARP_VRS = '1x2'
# Pivot-only RT TLAS culling off by default (1:1 Series X reflections & GI; avoids culling large nearby buildings/roads).
# $env:LARP_RT_TLAS_CULL_M = '150'
# Real D3D12_COMMAND_LIST_TYPE_COMPUTE host queue (opt-in; off by default in favor of LARP_ASYNC_COMPUTE=0 + LARP_COPY_ON_GRAPHICS=1).
# $env:LARP_REAL_COMPUTE_QUEUE = '1'
# Hybrid GI medium preset (opt-in; off by default for 1:1 Series X 32,768-ray / 24-step indoor GI lighting).
# $env:LARP_GI_FAST = '1'

# --- Nanonium switches ---
if ($BgOff) { $env:LARP_D3D12_BACKGROUND_OFF = '1' }   # no background shader recompiles on the game's cores
# -Async: the title's own async compute on (the package sets LARP_ASYNC_COMPUTE=0 above, which turns the title's
# compute queues off at start, so its compute ran inside the graphics lists and a compute queue got nothing),
# Measured 2026-12-15 (RX 7800 XT, 3 runs each): on a second graphics-type queue 38.3 fps / p99 28.1 ms; on a real
# compute queue (-RealQueue, LARP_COMPUTE_QUEUE) 36.8 / 32.5; title async off 37.7 / 31.2.
if ($Async) { $env:LARP_ASYNC_COMPUTE = '1' }
# Re-measured 2026-12-17 on Windows 25H2 (build 26200), driver 26.12.1, 3 runs each: second graphics-type queue
# 43.0 fps / p99 25.2 ms; real compute queue 45.7 / 25.5 (-1.3 ms a frame in every draw-count bucket). The 23H2
# loss above no longer holds once upload heaps remove the copy-queue traffic, so it is on by default from 25H2.
$win25h2 = [Environment]::OSVersion.Version.Build -ge 26200
if ($RealQueue -or ($win25h2 -and -not $NoRealQueue)) { $env:LARP_COMPUTE_QUEUE = '1' }   # title compute on a D3D12 compute queue
if ($Ahead) { $env:LARP_FRAME_AHEAD = '1' }            # the render thread's frame-end wait returns one frame early (CPU and GPU overlap)
# Extra KEY=VALUE lines (bench.ps1 A/B runs), applied last so they win.
if ($EnvFile) {
    foreach ($line in Get-Content -LiteralPath $EnvFile) {
        $t = $line.Trim()
        if (-not $t -or $t.StartsWith('#')) { continue }
        $k, $v = $t -split '=', 2
        if ($k -notmatch '^LARP_[A-Z0-9_]+$') { throw "${EnvFile}: not a LARP_ switch: $line" }
        Set-Item -Path "env:$($k.Trim())" -Value $v.Trim()
    }
}
$tag = 'Nanonium' + $(if ($BgOff) { ' -BgOff' } else { '' }) + $(if ($Async) { ' -Async' } else { '' }) + $(if ($Ahead) { ' -Ahead' } else { '' })
Write-Host "build: $tag ($([IO.Path]::GetFileName($larp)))"

$logs = Join-Path $here 'logs'
New-Item -ItemType Directory -Force $env:LARP_CACHE_DIR, $env:LARP_DATA_DIR, $logs | Out-Null

function Invoke-LarpPrewarm {
    $prewarmLog = Join-Path $logs 'prewarm.log'
    $archive = Join-Path $gameDir 'shaders.rpf'
    $prewarmArgs = @('prewarm')
    if (Test-Path -LiteralPath $archive) {
        $prewarmArgs += @('--scan', "`"$archive`"")
    }
    Write-Host "Prewarming shaders & pipelines into $env:LARP_CACHE_DIR (pass -NoPrewarm to skip)..."
    $warm = Start-Process -FilePath $larp -ArgumentList $prewarmArgs `
        -WorkingDirectory $here -NoNewWindow -Wait -PassThru `
        -RedirectStandardOutput $prewarmLog -RedirectStandardError "$prewarmLog.err"
    if (Test-Path -LiteralPath "$prewarmLog.err") {
        Get-Content -LiteralPath "$prewarmLog.err" | Add-Content -LiteralPath $prewarmLog
        Remove-Item -LiteralPath "$prewarmLog.err" -Force
    }
    if (Test-Path -LiteralPath $prewarmLog) {
        Get-Content -LiteralPath $prewarmLog |
            Where-Object { $_ -match '^(shaders|pipelines)\s' } |
            ForEach-Object { Write-Host $_ }
    }
    return $warm.ExitCode
}

if ($Prewarm) {
    $code = Invoke-LarpPrewarm
    Write-Host "prewarm exit $code (full log: $(Join-Path $logs 'prewarm.log'))"
    exit $code
}

if (-not $NoPrewarm) {
    $prewarmCode = Invoke-LarpPrewarm
    if ($prewarmCode -ne 0) {
        Write-Host "warning: prewarm exited with code $prewarmCode (see logs\prewarm.log); continuing launch..." -ForegroundColor Yellow
    }
}
# First launch: the package's recommended settings (every graphics setting the title's own). An existing
# settings.ini is never replaced; one with tree or imposter quality raised gets a warning (upstream #2973).
$settingsDir = Join-Path $env:LARP_DATA_DIR '7952987A'
$settings = Join-Path $settingsDir 'settings.ini'
$recommended = Join-Path $bin 'settings.recommended.ini'
if (-not (Test-Path -LiteralPath $settings)) {
    if (Test-Path -LiteralPath $recommended) {
        New-Item -ItemType Directory -Force $settingsDir | Out-Null
        Copy-Item -LiteralPath $recommended -Destination $settings
        Write-Host 'settings: recommended settings written to data\7952987A\settings.ini'
    }
} elseif (Select-String -LiteralPath $settings -Pattern '^\s*(tree_quality|imposter_quality)\s*=\s*(high|ultra)\s*$' -Quiet) {
    Write-Host 'warning: tree or imposter quality is raised in data\7952987A\settings.ini; trees can vanish while they load. Set both to default (F10).' -ForegroundColor Yellow
}
# The frame-rate cap is set in F10 (settings.ini) now. Once, an install with no cap of its own there gets
# the one options.ini gave it, so an update keeps the player's cap instead of the title's 30.
$capMoved = Join-Path $settingsDir '.frame-rate-from-options'
if ((Test-Path -LiteralPath $settings) -and -not (Test-Path -LiteralPath $capMoved)) {
    try {
        $text = [IO.File]::ReadAllText($settings)
        $was = $text
        $default = [regex]'(?mi)^(\s*frame_rate\s*=\s*)default(\s*)$'
        if ($default.IsMatch($text)) {
            $text = $default.Replace($text, "`${1}$legacyRate`$2", 1)
        } elseif ($text -notmatch '(?mi)^\s*frame_rate\s*=') {
            $text = ([regex]'(?mi)^\[picture\]\r?\n').Replace($text, "`$0frame_rate = $legacyRate`r`n", 1)
        }
        if ($text -ne $was) {
            [IO.File]::WriteAllText($settings, $text, (New-Object Text.UTF8Encoding $false))
            Write-Host "settings: frame-rate cap $legacyRate carried over from options.ini; change it in F10 from now on"
        }
        New-Item -ItemType File -Force $capMoved | Out-Null
    } catch {
        # Never block the game: this run keeps the cap options.ini gave, as before.
        Write-Host "warning: could not carry the frame-rate cap into settings.ini ($($_.Exception.Message)); using $legacyRate for this run" -ForegroundColor Yellow
        $env:LARP_FRAME_RATE = $legacyRate
    }
}
$log = Join-Path $logs $(if ($LogName) { $LogName } else { 'play.log' })
Set-Location $here
$args_ = @('run', "`"$title`"", '--execute')
if ($SeriesS) { $args_ += @('--console', 'series-s') }
if ($opt['stream_budget'] -ne 'default') { $args_ += @('--stream-budget', $opt['stream_budget']) }
$args_ += '--'
if (-not $Intro) { $args_ += '-skipToIIS' }
Write-Host "game: $title, as an Xbox Series $(if ($SeriesS) { 'S' } else { 'X' })"
Write-Host "options.ini: stream budget $($opt['stream_budget']), upscaler scale $($opt['upscaler_scale']) (frame-rate cap in F10)"
Write-Host "log:  $log"
$p = Start-Process -FilePath $larp -ArgumentList $args_ -NoNewWindow -PassThru `
    -RedirectStandardOutput $log -RedirectStandardError "$log.err"
$null = $p.Handle
$p.WaitForExit()
Get-Content "$log.err" | Add-Content $log
Remove-Item -LiteralPath "$log.err"
Write-Host "exit $($p.ExitCode)"
exit $p.ExitCode



