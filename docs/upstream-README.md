> **Note:** this is the upstream LarpCity README, kept for reference and credits. Its release links, badges and support channels belong to LarpCity, not Nanonium. See the [Nanonium README](../README.md).

# LarpCity for AMD / RDNA 4

[![Upstream](https://img.shields.io/badge/upstream-larpcity%2Flarp-blue.svg)](https://github.com/larpcity/larp)
[![Latest Release](https://img.shields.io/badge/release-v1.3.1-brightgreen.svg)](https://git.gtahub.st/sousanamain/larp/releases/tag/v1.3.1)
[![License: GPL-3.0-or-later](https://img.shields.io/badge/license-GPL--3.0--or--later-blue.svg)](../LICENSE)

This lets you play an Xbox Series game on a Windows PC, using game files you already own. It's a fork of [LarpCity](https://github.com/larpcity/larp) (`larp`), which is itself based on [VIctory](https://github.com/Marvisak/VIctory). This fork is tuned for AMD Radeon graphics cards, especially RDNA 4 (the RX 9000 series).

There are no game files in here. You need your own copy of the game. This project is not made, approved, or supported by the game's developer or publisher.

Stuck? Ask in the [GTA VI Modding Fluxer server](https://fluxer.gg/MuJHg9H3).

## What you need

- Windows 10 or 11, 64-bit.
- Your own unpacked copy of the game: a folder that has `game_scarlett_master.exe` and a bunch of `.rpf` files in it.
- An AMD Radeon card. NVIDIA and Linux/Proton users should use the [upstream LarpCity releases](https://github.com/larpcity/larp/releases/latest) instead. The steps are the same, plus one extra NVIDIA step below.

## Install it

1. Go to [Releases](https://git.gtahub.st/sousanamain/larp/releases/tag/v1.3.1) and download `larp-v1.3.1-windows-AMD-FULL.zip`.
   - First time? Get the FULL zip. It has everything; you don't need any other package.
   - Already have a working `Larp\` folder? You can get the smaller `UPDATE` zip instead and unzip it over your folder. It only replaces `bin\larp.exe` and keeps your saves, settings, and shader cache.
2. Unzip it anywhere. You'll get a `Larp\` folder with `configure.cmd`, `series-s.cmd`, `series-x.cmd`, and a `bin\` folder inside.
3. Double-click `configure.cmd` and pick your game folder (the one with `game_scarlett_master.exe`).
4. On a laptop, or a PC with graphics built into the CPU: open Windows Settings > System > Display > Graphics, add `Larp\bin\larp.exe`, and set it to **High Performance**. Otherwise the game may run on the weak built-in graphics.
5. Start the game:
   - `series-s.cmd` if your graphics card has 8 to 12 GB of VRAM.
   - `series-x.cmd` if it has 16 GB or more.

**The first launch takes a while.** A counter at the top of the window shows shaders being compiled. Keyboard, mouse, and controller do nothing until it hits 100%. That's on purpose; just wait.

### Extra step for NVIDIA cards only

You do this once.

1. In File Explorer, hold Shift, right-click the folder that has `configure.cmd`, and pick **Copy as path**.
2. Open **Windows PowerShell as Administrator**.
3. Type `cd -LiteralPath ` (with the space at the end), paste the path, and press Enter.
4. Run:
   ```powershell
   .\bin\larp.exe nv-profile --mb 2048
   ```
   Use `--mb 1024` instead if your card has 8 to 10 GB of VRAM. Running `.\bin\larp.exe nv-profile` with nothing after it shows the current setting.

## Optional: the launcher app

If you'd rather click buttons than edit files, [JinShinNori](https://github.com/JinShinNori/sousatrashbin-rdna4-launcher) made a Windows launcher for these AMD builds ([download](https://github.com/JinShinNori/sousatrashbin-rdna4-launcher/releases/latest)). It's a separate project (GPL-3.0) and doesn't include the game or Larp itself.

It lets you change graphics, upscaler (FSR, XeSS), frame generation, and controls in one window instead of editing `launch.ps1`. It can also pre-warm shaders and pipelines in one click, and shows when you need to do that again. It handles save export, import and backups, repairs the Agility SDK and SDL3, and can install trainers.

To use it, install the FULL package first (see above). Then unzip the launcher anywhere, set **Launcher Location** to your `Larp\` folder, and click **Load**. Only tick its *Ultimate Edition* option if you own that edition; it just tells Larp which add-on you have (`LARP_OWNED`).

## Something went wrong?

Find your problem below. If it isn't here, see [Troubleshooting](troubleshooting-and-crashes.md) for the full list.

| What you see | What to do |
|---|---|
| Keyboard, mouse or controller does nothing at startup | Wait for the compile counter at the top to finish. For DualSense and other controllers, also close Steam and DS4Windows so they don't grab the controller. |
| `Error: no replacement shaders: none of these folders exists` | You ran `larp.exe` on its own. It has to stay in `Larp\bin\`, next to the `shader-replace\`, `dlss\` and `fsr\` folders. Start the game with `series-s.cmd` or `series-x.cmd`. |
| Crash with `exit -1073741819` (`0xC0000005`) on an RX 9060 XT, 9070 or 9070 XT | If the crash is in `amdxc64.dll` while shaders compile, download the newest Windows AMD package, delete the `Larp\cache` folder, and start again. See [release channels](releases.md#channels). |
| Crash with `exit -2005270523` (`0x887A0005`) after the loading screen | The graphics card dropped out. On 8 to 12 GB cards, use `series-s.cmd` and set `stream_budget = 2500` in `options.ini`. On NVIDIA, also do the [NVIDIA step](#extra-step-for-nvidia-cards-only) (`& "C:\path\to\Larp\bin\larp.exe" nv-profile --mb 2048`, or `1024`, from an Admin PowerShell). |
| Crash with `exit -1073740791` (`WaterTarget: no host copy`) | Wrong graphics card, or out of VRAM. Set `Larp\bin\larp.exe` to **High Performance** in Windows Graphics settings (step 4 above), use `series-s.cmd`, and set `stream_budget = 2000` in `options.ini`. |
| Crash with `exit -2147483645` after the title screen, `+0x3e42541` in `crashes.log` | A game file is missing. Check that `<game_dir>\data\ttdb\graphics\ttdb_graphics.ttpf` exists and is `34,411,776` bytes. Incomplete game dumps sometimes leave out the `graphics\` folder. |
| Crash with `exit -2147483645` at `System Init`, Frame 0, `+0x247af2d` | Your custom resolution. Fixed in [v4 and later](https://github.com/larpcity/larp/releases/latest): `2560x1440`, `1920x1080`, `1664x936` and `1280x720` now work (legacy UI layout plus 2 MiB-aligned UI pool sizing). On older builds, delete the `resolution = ...` line from `settings.ini`. |
| No voice during phone calls | Fixed in [`v2026.12.05-enhanced-v5`](https://github.com/larpcity/larp/releases/latest) and later (Opus decoding and PCM sample-rate conversion in `xapu.dll`, XMA2 overlap carry and resume in `acphal.dll`). Update `Larp\bin\larp.exe`. |
| Where is `controls.ini`? | You don't need one. To change keys, copy [`docs/controls.example.ini`](controls.example.ini) to `Larp\controls.ini` and edit it. |
| How do I bring over my Darner saves? | Copy both the `saves\` and `storage\` folders into `Larp\data\7952987A\` ([guide](setup-and-quickstart.md#4-migrating-game-saves-darner--victory--foxhound--larp)). |

## Reporting a bug

Run this in PowerShell (change the path to where your `Larp` folder is):

```powershell
& "C:\path\to\Larp\bin\larp.exe" zip-logs
```

It makes a zip in `Larp\logs\` named `larp-logs-*.zip`, with your Windows username removed. Post it in [GitHub Issues](https://github.com/larpcity/larp/issues) or on the [Fluxer server](https://fluxer.gg/MuJHg9H3), and say which graphics card, driver version, CPU, and RAM you have, and whether you used `series-s` or `series-x`.

## More guides

| Guide | What's in it |
|---|---|
| [Which download do I need?](releases.md) | Stable vs AMD channels, FULL vs UPDATE zips, updating without recompiling shaders, checking SHA-256 |
| [Setup and save transfers](setup-and-quickstart.md) | The `Larp\` folder layout, `nv-profile`, `series-s` vs `series-x`, the laptop fix, moving saves, AmericasLauncher, [MFG Unlocker and Streamline](setup-and-quickstart.md#6-mfg-unlocker-and-streamline-dlss-frame-generation) |
| [Troubleshooting and crashes](troubleshooting-and-crashes.md) | Every exit code and crash offset we know about |
| [Controls and controllers](controls-and-input.md) | Mouse capture, default keys, [`controls.example.ini`](controls.example.ini), DualSense over USB and Bluetooth, the `mods\` folder |
| [FAQ](faq.md) | Why RAM use and FPS are better (UMA), ray tracing and resolution defaults, the 8 GB crash after 5 to 10 minutes, the Profile Inspector `victory.exe` mistake, building from source |
| [Command-line and environment variables](environment-variables.md) | Every `larp.exe` command and `LARP_*` setting |
| [What LarpCity added](changelog.md) | Release history up to v1.1.11 and the built-in features |

## Best graphics settings on AMD

Leave the game's own graphics settings at `default` (in `data\7952987A\settings.ini`, or the untested section of the F10 menu). Those are the Series X values the game was tuned for. Going higher runs paths the console never runs and takes GPU time away from frame generation.

- Keep tree quality and imposter quality at `default`. Above the console's Medium, trees pop out for a moment while the close-up version loads, instead of fading in (upstream [#2973](https://github.com/larpcity/larp/issues/2973); seen on an RX 9070 XT and gone with the defaults).
- Keep `taa = default`. With FSR, DLSS or DittoSR the game uses its FidelityFX path instead of its own TAA, so this setting does nothing there anyway.
- Upscaler: FSR Quality with sharpening 0.3, or Ultra Quality with 0.2. Native resolution costs about 15 to 20% of your frame rate for slightly sharper images. Sharpening above 0.4 puts halos on power lines and grain on plants.

## Advanced settings

Everything in this section is set with environment variables before launch. If you don't know what that means, you can skip it. The [environment variables guide](environment-variables.md) has the full list. If your launcher clears `LARP_*` variables, set these in its config block after the reset.

### FSR 4 frame generation

`LARP_FSR_FG_PROXY=1` sends FSR frame generation through AMD's own frame-generation swap chain, which handles frame pacing. With that on, `LARP_FSR_FG_VERSION=4.0.2` picks FSR 4 frame generation. If your card's runtime refuses that version, Larp falls back to FSR 3.1 frame generation on its own.

The swap chain stays on AMD's 3.1 presenter by default; `LARP_FSR_FG_SWAPCHAIN_VERSION=4.0` asks for the 4.0 one. Larp's car and screen-edge fixes (`LARP_FG_CAR_FIX`) only work with FSR 3.1 frame generation.

The release launcher (`bin\launch.ps1`) already turns on the AMD swap chain, FSR 4 frame generation, and the Anti-Lag 2 frame-generation signals (`LARP_ANTILAG2_FG=1`).

### Intel XeSS

Put Intel's XeSS SDK DLLs in `bin\xess`, or straight into `bin` next to the program. `LARP_XESS_PATH` points somewhere else if you need it. Pick **XeSS** as the upscaler in F10, or set `LARP_UPSCALER=xess`. Upscaling uses `libxess.dll`.

For XeSS frame generation, put `libxess_fg.dll` and `libxell.dll` there too and set `LARP_XESS_FG=2`. Values 2 to 4 ask for that multiplier, up to what your card allows. Once its swap chain starts, XeSS FG takes over presenting frames. It needs an external upscaler dispatch and a frame without the HUD. XeLL cuts latency while the Intel swap chain is active. If XeSS FG fails to start, the game presents frames the normal way.

### Button prompts

`LARP_PROMPTS=auto` shows keyboard, PlayStation or Xbox prompts depending on what you last used, checked when the game loads its icon movie. `playstation`, `keys` and `xbox` lock in one style.

### Diagnostic switches

Off by default. Only useful when chasing a bug.

| Setting | What it does |
| --- | --- |
| `LARP_DETILE_DEFER=0` | Detiles streamed textures on the thread that places them, before the game can draw them, instead of on the detile thread. |
| `LARP_VANISH_LOG=1` | Every 5 s, logs texture slots set to null after a release, views that resolved to no texture, and textures read with missing levels. |

### Experimental AMD options

These are new GPU paths. They're off unless you turn them on, and they still need in-game testing on AMD.

| Setting | What it does |
| --- | --- |
| `LARP_MESH_EXACT=1` | Uses the game's vertex and primitive counts for mesh shaders that have a recognized allocation request and a single host wave. Other shaders keep their declared counts. |
| `LARP_F16_NATIVE=1` | Uses a shorter, bit-exact narrowing in the emulated f32-to-f16 path. |
| `LARP_FEED_MERGE=1` | Plans fed-heap uploads as separate spans before submitting them to the copy queue. |
| `LARP_BCPACK_AVX2=1` | Batches texture-decoder math on CPUs with AVX2. |
| `LARP_JOIN_WAKE=report` or `1` | Reports task-graph stalls, or turns on the worker wakeup. |
| `LARP_RANGE_LOCK=report` or `1` | Reports overlapping allocator calls, or turns on the lock. |
| `LARP_VIEW_FINISH_GUARD=report` or `1` | Reports out-of-range view-finish accesses, or turns on the guard. |
| `LARP_FILES_BUFFERED=1` | Opens the game's read-only files with caching. DirectStorage keeps its own flags. |
| `LARP_WEATHER_FIX=1` | Turns on the dynamic weather and season fixes for the supported game build. |
| `LARP_NO_VIGNETTE=1`, `LARP_NO_AIM_VIGNETTE=1`, `LARP_NO_LENS_FLARE=1` | Turn off the matching composite, camera, or lens effect. |
| `LARP_LUMASHARPEN`, `LARP_VIBRANCE` | Luma sharpening from 0 to 3, and vibrance from -1 to 1. Both start at 0. |

## The original code

This repository keeps both LarpCity (the version this README is about) and the untouched original `larp` release by CNF (`1c2a608`).

| Version | Where | Source zip |
|---|---|---|
| LarpCity (use this one) | [`main`](https://github.com/larpcity/larp/tree/main) branch, [latest release](https://github.com/larpcity/larp/releases/latest) | [Download](https://github.com/larpcity/larp/archive/refs/heads/main.zip) |
| Original `larp` by CNF (`1c2a608`) | [`stock-original`](https://github.com/larpcity/larp/tree/stock-original) branch and `v1c2a608-stock-original` tag (archive only, not on the Releases page) | [Download](https://github.com/larpcity/larp/archive/refs/tags/v1c2a608-stock-original.zip) |

## Building it yourself

You need Windows 10 or 11 (x64), Rust (`stable`), the Visual Studio 2022 C++ Build Tools, and the Windows 10/11 SDK (for `dxc.exe`).

```powershell
$env:RUSTUP_TOOLCHAIN = 'stable'
cargo test --workspace
cargo build --release -p larp
# Then copy target\release\larp.exe into your Larp\bin\ folder!
```

[CONTRIBUTING.md](../CONTRIBUTING.md) covers PR rules, CI checks, and how to join the triage and reviewer team.

## Credits and license

### Projects this builds on

- CNF's original `larp` (commit `1c2a608`, `GPL-3.0-or-later`), kept untouched on the [`stock-original`](https://github.com/larpcity/larp/tree/stock-original) branch.
- [VIctory](https://github.com/Marvisak/VIctory) by Marvisak and contributors (`GPL-3.0-or-later`).
- [Darner](https://github.com/tyr0nsur/Darner) and contributors (`GPL-3.0-or-later`): DualSense HID, button prompts, `nv-profile`, HDR10, exposure, AMD `amdxc64` fixes, phone audio, direct mouse camera, and Z-ROX controller hold.
- [XCL](https://github.com/ivall/xcl) by ivall and contributors (`GPL-2.0-only`), used as a behavior reference.
- Thanos Larp v5.5.1 (GPL-3.0): the XeSS integrations, the fixed-function draw-state cache, and the live prompt approach.
- GIMZZY (GimzzyLarp V4.0.4 modifications, Copyright (C) 2026 GIMZZY, GPL-3.0-or-later). Its ports keep credit to sov87 for dynamic weather, VIctory-xmem for the allocator lock, Darner and ZiZc3 for the effects, and Foxhound and DropItLikeItsHot for BCPack SIMD work.

### People

Thanks to everyone who sent PRs, debugged, captured DRED/RGD dumps, and tested on their hardware:

- Core reviewers, GPU, shaders, memory and stability: `@vanya890`, `@ZerefDragnee1l`, `@Kal0s-design`, `@weidana678-star`, `@snakeed`, `@erdtreefaithful`, `@yyc160`, `@kadiratesdev`, `@ambrosia-works`, `@Lakanya`, `@smacket-dev`, `@prikhi`, `@SteamEngineAmur`, `@ExzoTikStyle`, `@unluckiestly`, `@mikakod`, `@az1111mb`, `@HolyRoses`, `@DriifterSelf`, `@Logan1h`, `@iws322112`, `@rtho782`, `@kirksw`, `@talfour`, `@Sans0001010`, `@owsware`, `@Bud-Open`, and Mitto (the `drawn-pipelines.txt` hot-PSO residency design).
- AMD RDNA debugging, the live-quads breakthrough, and community forks: `@Dyll-Dot`, `@Skilletz-ttv`, `@Spo7ty`, `@iceboerg00` (`larp-amd`), `@Bov3rs` (`larp-amd`), `@Zelbrad` (`VIda-LARP`), `@StormicK` (`larp-amd-linux`), `@MrStuffnStuff` ([`MrStuffnStuff/larp-amd-linux`](https://github.com/MrStuffnStuff/larp-amd-linux)).
- Linux, SteamOS and Proton: `@cadae`, `@r32601366`.
- Controls, input, ultrawide, UI and translations: `@greedtv92`, `@IndianStalker`, `@Kassadd`, `@860776819`, `@Logard0`, `@Lynat1k`, `@Wraithstalker90`, `@H-Bole`, `@Magn-coder`, `@SheppardX`, `@Omnicrash`, `@compl3xity1337`.
- Fluxer moderators: Xinsys (`Xinsys#6772`) and NotPecunia (`9soqko#7988`).

Licensed under GPL-3.0-or-later. See [LICENSE](../LICENSE).
