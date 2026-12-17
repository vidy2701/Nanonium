# Contributing to Nanonium

Nanonium takes changes that make a Radeon run the game faster or smoother, and can prove it.

## The easiest way to help: benchmark results

Run **Launcher > Benchmark > 3 runs** on your card and open a [Benchmark result](https://github.com/vidy2701/Nanonium/issues/new?template=benchmark_result.yml) issue. RX 6000 and RX 9000 numbers are the most useful right now, because I only own an RX 7800 XT.

## Code changes

1. **One change per pull request**, behind its own `LARP_*` switch, off by default until it measures better.
2. **Measure it.** Before and after on your card, 3 scripted runs each, with average fps, p99 and frame-to-frame change (`tools/nanonium/bench/benchcompare.py` prints all three). Say which GPU, driver and Windows build.
3. **If it costs fps, smoothness or stability, it doesn't land.** That includes "neutral but more complex".
4. **Run the tests:** `cargo test --workspace` and a release build (`cargo build --release -p larp`).
5. **Never commit game files, dumps, binaries or copyrighted assets.** Exes go in Releases, built from a tagged commit.
6. **Changes under `crates/larp-shader/` or `shaders/` rebuild everyone's shader cache.** Say so in the pull request.

## Where things are

| Path | What |
|---|---|
| `crates/larp-gpu/src/frame/pacer.rs` | Frame pacing (static and smooth) |
| `crates/larp-gpu/src/host.rs` | Queues, submission, the compute queue |
| `tools/nanonium/bench/` | Benchmark script, comparison tool, launch script |
| `tools/nanonium-launcher/` | The Windows launcher (C#, .NET Framework) |
| `tools/nanonium/package/` | Files that go in the release zip |

Nanonium is GPL-3.0-or-later. By contributing you agree your change is released under the same licence.
