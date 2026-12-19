<div align="center">

<img src="docs/nanonium/icon.png" alt="Nanonium" width="120">

# Nanonium

A Radeon build of larp. 45.9 fps at full Series X quality on an RX 7800 XT, with no frame generation.

[![License: GPL-3.0-or-later](https://img.shields.io/badge/license-GPL--3.0--or--later-blue.svg)](LICENSE)
![Version](https://img.shields.io/badge/Nanonium-1.1-7B208F)
![Platform](https://img.shields.io/badge/Windows-10%2F11%20x64-0078D6)

</div>

Nanonium is my build of [larp](https://github.com/larpcity/larp), the compatibility layer that runs an Xbox Series title on Windows from your own files. I play on an RX 7800 XT, so that's the card it's tuned on, and the changes help AMD cards the most.

Plenty of builds quote their numbers with frame generation on. Every number here is frames the card actually rendered. Most of the work was dull: profile where a Radeon loses time, change one thing, run the benchmark three times, keep it or bin it. Most ideas got binned. The ones that survived are in this build, and the ones that didn't are listed further down so you can skip them.

> [!IMPORTANT]
> No game files, code or assets are included. You need your own legally obtained copy of the game. Nanonium is an independent project and has nothing to do with the game's developer or publisher, or with Microsoft.

## The numbers

<div align="center">

| | Average fps | p99 frame | Frame-to-frame change |
|---|:---:|:---:|:---:|
| Base switches | 43.0 | 25.2 ms | 0.50 ms |
| **Nanonium 1.0** | **45.9** | 25.0 ms | 1.44 ms |
| **Nanonium 1.0, paced at 45** | 44.6 | **24.2 ms** | **0.45 ms** |

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/nanonium/chart-dark.svg">
  <img src="docs/nanonium/chart-light.svg" alt="Average fps: base switches 43.0, Nanonium 1.0 unpaced 45.9, paced at 45 44.6. Median frame-to-frame change: 0.50 ms, 1.44 ms, 0.45 ms." width="820">
</picture>

</div>

The compute queue takes about 1.4 ms off every frame, quiet street or busy one. With pacing on, frames reach your screen at a steady rate: the median change from one frame to the next drops from 1.44 ms to 0.45 ms, the worst 5% from 4.02 ms to 2.02 ms, and the slowest 1% of frames get a millisecond quicker. You feel that most on camera pans. The card sits at 98% load at its full 2,550 MHz with power to spare, so this is close to what it can do at these settings.

### In real play

The numbers above come from a fixed spot. Here is an hour of normal play on the same PC with the build as I run it (paced at 45), from the game's own frame log and Adrenalin's sensor log. About 24 minutes of it was out in the world; the rest was menus and pauses, which I left out.

| Scene (draws per frame) | Time | Average fps | p99 frame | Frame-to-frame change |
|---|:---:|:---:|:---:|:---:|
| Light (1,500 to 4,000) | 7.3 min | 45.5 | 23.1 ms | 0.16 ms |
| Medium (4,000 to 6,000) | 6.2 min | 45.2 | 26.1 ms | 0.34 ms |
| Busy (6,000 to 8,000) | 6.3 min | 44.4 | 26.8 ms | 0.73 ms |
| Heaviest (8,000+) | 4.6 min | 42.0 | 29.4 ms | 1.41 ms |

It holds 45 in most of the city, and 78% of the time overall. In the heaviest streets the card drops to about 42, below the pacing rate, so frames get less even there. That's exactly what the automatic pacing rate on the roadmap is for. Nine frames over 50 ms in 24 minutes, one over 100 ms (while the world was loading in), no errors. The card peaked at 81 °C hot spot and 209 W.

I also ran a stress session: 13 minutes of deliberate chaos around the city, the kind of play that loads the frame hardest. It averaged 43.2 fps, with 62% of the time at 44 or above and scenes peaking at 13,700 draws per frame. The worst 5 seconds dropped to 29 fps. There were 20 frames over 50 ms and 5 over 100 ms, the longest a 2.3 second stall, so hitches under heavy action are the first thing on the 1.1 list. No errors.

Rig: Ryzen 7 7800X3D, Radeon RX 7800 XT 16 GB, 32 GB DDR5-6000, Windows 11 25H2 (build 26200), Adrenalin 26.12.1, 1080p, Series X profile, every graphics setting at its Series X default, frame generation off.

## New in 1.1

- **Busy-scene governor** (launcher: Tuning, Smoothness; off until you switch it on). Full detail while your frames hold 45 fps. When a street gets too heavy, it draws distant objects a little nearer in, a step at a time, then brings them back. In the busiest downtown street I could find (3 runs each, paced at 45): **41.1 to 43.3 fps, 1% lows 34.1 to 36.6, frame-to-frame jumps 1.34 to 0.84 ms**. Screenshots of that street at full and reduced distance look the same up close. It aims at 45 fps, so switch it on only if your card holds about 45 in most places.
- **Shader translator fix** for a multiply the game's compute shaders use a lot: fewer instructions in the two heaviest shaders. At the benchmark spot the 1% low went 37.7 to 38.7 and the slowest moment 29.8 to 34.3 fps.
- **Black phone photos** taken for missions: a fix ported from Thanos larp 6.2, which copies the photo only once the game has finished drawing it. Not yet confirmed in game on my PC; tell me in an issue if a mission photo still comes out black. Photos already saved black stay black.
- **Launcher 1.1**: frame generation and motion blur switches, a 60-second "what reaches your screen" capture (needs PresentMon), and the save copies, file repair and verified updates from launcher 1.0.
- Better hitch logs: each long frame now says how many textures were created in it and how long that took.

> [!WARNING]
> **Nanonium will never ask you to paste a command into PowerShell, Command Prompt or the Run box (Win+R).** People have been posting fake "fixes" like that under issues in larp-family repos, written to match your exact GPU and error, that install malware. Fixes only ever come as releases on this page. The launcher downloads updates only from this repo's Releases and checks their SHA-256. If you see a comment like that here, don't run it, and report it.

## Install

1. **Download** `Nanonium-1.1.zip` from [Releases](https://github.com/vidy2701/Nanonium/releases).
2. **Unzip it** anywhere you like (right-click → Extract All), keeping the folders as they are.
3. **Open `Nanonium Launcher.exe`.** Windows may say "Windows protected your PC", because the exe isn't code-signed. Click **More info → Run anyway**.
4. **Press PLAY.** The first time, a window asks where your game is. Open your game folder (the one with `game_scarlett_master.exe`) in File Explorer, click the address bar, copy the path, paste it into the window and press Enter.
5. **Press PLAY again.** The first start builds your shader cache, which takes a few minutes. After that it starts quickly.

Your saves and settings live in `data\7952987A` inside the Nanonium folder, so back that up. To check the download, run `certutil -hashfile Nanonium-1.1.zip SHA256` in a command prompt and compare it with `SHA256SUMS.txt`. Everything in the zip is built from the `v1.1.0` tag, plus the third-party runtime files listed in `THIRD-PARTY-NOTICES.txt`.

Rather build it yourself? See [Build from source](#build-from-source).

## Built for Radeon

The Xbox Series X and S run on AMD graphics, and Nanonium sits on the AMD-focused line of larp builds, so a Radeon gets the most out of it.

| Your card | Status |
|---|---|
| RX 7000 (RDNA 3) | Tuned and measured on an RX 7800 XT |
| RX 9000 (RDNA 4) | Should run. Its own wave32 and copy-queue paths switch on automatically. Not tested by me yet |
| RX 6000 (RDNA 2) | Should run. Not tested by me yet |
| NVIDIA / Intel | The layer runs, but nothing here was tuned for them |

Use the Series X profile with 16 GB of VRAM; 8 to 12 GB cards are better off with Series S. Windows 11 25H2 with Smart Access Memory (Resizable BAR) on matters more than you'd think: on 23H2 the same build ran about 3.5 fps slower, and the compute queue win only showed up after the move to 25H2.

**Got a Radeon? Send your numbers.** Run the benchmark in the launcher (3 runs), then open an issue with your card, driver, Windows build and the result. Every card added to this table makes the build better for the next person.

## What's inside

### A real compute queue

The game's compute work runs on its own D3D12 compute queue next to graphics, so the GPU overlaps the two instead of queueing compute behind everything else. Graphics-queue waits drop from 24 to 21 per frame. On Windows 23H2 the same change was slower (36.8 vs 38.3 fps). On 25H2, GPU upload heaps remove the per-frame copy traffic, and it became the biggest single gain in the build. Anything you ruled out on older Windows is worth testing again.

### Static frame pacing

`LARP_FRAME_PACING=static` holds each frame at the flip wait so presents land at an even rate. When a frame runs late, the schedule restarts from it instead of rushing the next few frames out to catch up, so a hitch stays one hitch. Ported from larp-more-better 0.6.0, with unit tests.

### Frame-ahead release

The render thread used to wait at the end of every frame for the previous one to finish completely. Now it only waits until it's actually safe to carry on. A `verify` mode checks that point before it's ever trusted.

### No background recompiles

Windows' D3D12 runtime keeps recompiling shaders in the background for minutes after a load, on the same CPU cores the game needs. Nanonium switches that off for the session.

### A barrier sanitiser

Barriers recorded on a compute list get rewritten to what a compute queue accepts, instead of being dropped. Dropped barriers are how you get flicker and device removals.

### Rendering fixes kept on

The shadow comparison sampler fix, the 16-bit depth bias fix and the AMD constant-buffer sentinel. I checked them against screenshots with them off: same picture, 0 fps cost, and one fewer way for a Radeon to fault.

### Proper measuring tools

A scripted benchmark (`tools/nanonium/bench/bench.ps1`) that loads a save at a fixed spot, freezes the clock and weather, walks and turns the camera the same way every time, and records 35 seconds. `benchcompare.py` compares runs by p99, frame-to-frame change and milliseconds per frame at equal draw counts, so a busy scene is only ever compared with a busy scene.

## What didn't work (so you can skip it)

| Idea | Result on an RX 7800 XT |
|---|---|
| Holding back and merging graphics-queue signals | Works, no gain. The gaps are real dependencies, not overhead |
| Wave32 compute or mesh shaders | 45.2 / 46.1 fps vs 45.9. Noise |
| Copies on the graphics queue | 38.0 fps. A big loss |
| Sending lists as they're prepared | No change |
| VRAM overclock (+5%, fast timings) | No change |
| Reflections / GI / RT shadows at low | +0.2 / +1.4 / +0.5 fps |
| Series S mode | 48.0 fps. Only +2.4 |
| Rewriting the heaviest shaders | Not worth it. About 1,400 pipelines a frame and the biggest is 3.6% of it |
| Pacing texture uploads to cut arrival hitches | 7 to 10 hitches per downtown arrival. Worse |
| Texture memory blocks made ahead | No change in hitches |
| Texture detail one level down | Burst data 1,900 to 650 MB, hitches 7.3 vs 7.7. The count of objects matters, not their size |
| Governor also trimming grass and clutter | No fps gain, and it changed settings mid-fight. Off |

The last three rows tell the real story. On this card the frame is limited by the sheer amount of geometry and compute the game pushes, not by resolution or ray tracing. Dropping to Series S, which cuts resolution and settings hard, buys 2.4 fps. So I kept every setting at Series X and went after smoothness instead.

## Switches

| Switch | Values | My setting | What it does |
|---|---|---|---|
| `LARP_ASYNC_COMPUTE` | `1` | on | The game's own async compute |
| `LARP_COMPUTE_QUEUE` | `1` | on | That compute on a real D3D12 compute queue |
| `LARP_FRAME_PACING` | `static`, `smooth` | `static` | Even frame delivery at the flip wait |
| `LARP_FRAME_PACING_FPS` | 10 to 240 | `45` | The rate for `static` (else the game's cap) |
| `LARP_FRAME_AHEAD` | `report`, `verify`, `1` | `1` | Releases the frame-end wait at the safe point |
| `LARP_D3D12_BACKGROUND_OFF` | `1` | on | No background shader recompiles |
| `LARP_HOLD_SIGNALS` | `1` | off | Experimental: held graphics signals, for anyone studying submission |

`smooth` pacing follows your real frame time instead of a fixed rate. On a GPU-bound card it does nothing, because holding back a quick frame only shortens the gap after it. On a card with headroom it may suit you better. Every upstream switch is listed in [docs/environment-variables.md](docs/environment-variables.md).

## The launcher

`tools/nanonium-launcher` builds a small Windows launcher. It needs no install, just the .NET Framework that ships with Windows. Release 1.1 ships launcher 1.1.

- **Home**: PLAY, your last session's numbers, and anything that needs a look (a crash, an update)
- **Tuning**: profiles, every switch as a toggle with what it measured, frame pacing, Series X or S, and Smoothness (frame generation, motion blur, the busy-scene governor, diagnostics recording)
- **Display and Graphics**: every row of the game's settings file, grouped and searchable
- **Saves**: a copy of your saves before every PLAY (the newest 10 kept), your own named copies, one-click restore that copies what's there first, zip import and export
- **Versions**: checks every file against the release's SHA-256 and repairs damaged ones; installs a new release from GitHub only after checking its SHA-256, keeps any script you changed (the new one goes beside it as `.new`), and keeps the replaced files so **Go back** undoes the update
- **Performance**: the scripted benchmark, every play session's numbers, and a 60-second capture of what reaches your screen
- **My PC**: your card, video memory, RAM, Windows build and AVX2, what each means for Nanonium, and suggestions that change nothing until you press Apply
- **Help**: a problem report zip with your Windows user and PC names taken out, a pre-filled GitHub issue, and a one-time **safe start** after a crash that changes nothing of yours

## Build from source

The Rust toolchain is pinned in [`rust-toolchain.toml`](rust-toolchain.toml).

On Windows, with the Visual Studio 2022 C++ build tools and the Windows SDK:

```powershell
cargo build --release -p larp
```

I build on Linux and cross-compile. The scripts are in `tools/nanonium`:

```bash
bash tools/nanonium/setup.sh     # clang-18, lld, Rust + MSVC target, Windows SDK, DXC
source tools/nanonium/xenv.sh    # cross-compile environment and build name
cargo build --release -p larp --target x86_64-pc-windows-msvc
```

The launcher: `tools/nanonium-launcher/build.ps1` on Windows, or `build-linux.sh` with mono.

## How I test

- **One change at a time**, behind its own switch, off until it proves itself.
- **3 scripted runs per setup**, same spot, same clock, same weather, same camera path.
- **Compared at equal load.** Every 5-second window is bucketed by draws per frame, so a quiet moment never flatters a change.
- **A control at both ends** of a long session, to catch drift. On the 1.0 pacing test the two controls landed 0.7 fps apart; everything I call a win clears that.
- **Profiler captures in separate runs**, so the profiler never skews an fps number.
- **If it costs fps, smoothness or stability, it goes.** Revert first, then think.

Numbers are from one rig. Your card will land somewhere else, so run the benchmark in the launcher and trust your own results over mine.

## Roadmap

### Done in 1.1
- The busy-scene governor, the translator fix, launcher 1.1 and the photo fix (above).
- Hitch hunting, first round: arriving in a new area makes thousands of GPU objects in a few seconds and the card waits on Windows and the driver to set them up. Three fixes tested and dropped (table above).

### 1.2: next
- The governor aims at your own frame-rate cap instead of a fixed 45.
- Arrival hitches, second round: reusing textures of the same shape instead of making new ones.
- A driving benchmark, so streaming hitches are judged on a drive, not only at a fixed spot.
- Busy-city CPU paths from other forks, kept only if the downtown benchmark says so.
- Automatic button prompts that follow your controller.

### Later: more Radeon cards
- RX 6000 and RX 9000 results from people running it (send yours), and fixes for whatever they turn up.
- RX 9000 paths checked on real hardware. The wave32 and copy-queue switches turn on for RDNA 4 automatically, but haven't been measured by me.

### Releases you can check
- Releases built by GitHub Actions from the tag, so anyone can see the exe came from this source, with checksums produced in the same run.
- Signed releases, if SignPath Foundation accepts the project (it signs open-source builds made by GitHub Actions).

Not planned: frame generation as a headline number, trainers or cheat menus, multiplayer, and anything that unlocks content you don't own.

## Credits

Nanonium is built on GPL-3.0-or-later work. Each port is credited in the code where it lands.

The base layer:

- [VIctory](https://github.com/Marvisak/VIctory) by Marvisak and contributors, the original compatibility layer
- CNF's original `larp`
- [LarpCity](https://github.com/larpcity/larp) and its maintainers and contributors
- Sousa larp, the AMD-focused LarpCity line that Nanonium sits on

Code I've ported in:

- CNF-KittyGasm 2.1, the design for the compute barrier sanitiser
- GimzzyLarp, frame-ahead release
- DropItLikeItsHot 1.3 (after dsvk/bandaid and Darner), background processing off
- [VODKA](https://github.com/skuza-oss/vodka) 0.5.1, the compute-queue design that Nanonium adapted and fixed
- larp-amd 4.7.3, the AMD first-lane fix (it reaches Nanonium through the 1.3.2 base)
- larpslop, fold-sends (in earlier private builds; upstream's coalesced sends do this now)
- bandaid, libdeflate inflate (in earlier private builds)
- larp-more-better 0.6.0, the static and smooth frame pacers
- Thanos larp 6.2 (Thanontos and TheDoc), the phone photo fix

I've also read through vodka-rdna, VODKA 0.6 and 0.7, larp-amd, GhostX, jaxe, Thanos larp and larp-refined. Their changelogs and numbers shaped what I tried next.

Upstream's full contributor list is in [docs/upstream-README.md](docs/upstream-README.md).

## License

GNU General Public License v3.0 or later, same as everything Nanonium builds on. See [LICENSE](LICENSE). The source for every build is in this repo, and if you redistribute a Nanonium build, you have to make its source available under the same licence.
