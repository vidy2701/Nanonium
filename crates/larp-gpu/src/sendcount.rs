//! Nanonium 7.2 counting build: how often the graphics queue is handed work,
//! signals and waits, per call site, so the idle gaps between submissions
//! (`LARP_CARD_TIMES`: "a submission sent and not begun") can be traced to
//! what splits them. Counting only: no behaviour changes. One line per meter
//! window, beside "times between presents".

use std::sync::atomic::{AtomicU64, Ordering::Relaxed};

/// Call sites, in the order of [`COUNTS`].
pub(crate) const SITES: [&str; 18] = [
    "send:title lists (scoped)",       // 0  execute_scoped, graphics
    "send:recorded lists A",           // 1  host.rs closed lists (recorder)
    "send:recorded lists B",           // 2  host.rs closed lists (this thread)
    "send:upload list",                // 3  single upload/texture list
    "send:readback under lock",        // 4  read-back with fence + event
    "send:fetch relay",                // 5  lists behind the fetch relay
    "send:buffer copy under lock",     // 6  buffer list waited under the submission lock
    "send:graphics after compute",     // 7  execute_or_queue_graphics
    "send:pre-submission flush",       // 8  flush_pre_graphics (coalesced pre lists)
    "send:own (present path)",         // 9  run_own
    "signal:clock",                    // 10 clock fences
    "signal:readback",                 // 11
    "signal:fetch relay",              // 12
    "signal:submission",               // 13 the submission's own fence
    "signal:tiles",                    // 14
    "signal:own",                      // 15
    "wait:other queue",                // 16 waits on the compute queue's fence
    "wait:copy queue",                 // 17
];

static COUNTS: [AtomicU64; 18] = [const { AtomicU64::new(0) }; 18];

#[inline]
pub(crate) fn hit(site: usize) {
    COUNTS[site].fetch_add(1, Relaxed);
}

/// Counts only when `queue` is the graphics queue (shared code paths).
#[inline]
pub(crate) fn hit_on(site: usize, queue: usize) {
    if queue == crate::queues::GRAPHICS {
        hit(site);
    }
}

/// Logs the counts per frame since the last call and clears them.
pub(crate) fn log(frames: usize) {
    if frames == 0 {
        return;
    }
    let f = frames as f64;
    let mut parts = Vec::new();
    let (mut sends, mut signals, mut waits) = (0.0, 0.0, 0.0);
    for (i, c) in COUNTS.iter().enumerate() {
        let n = c.swap(0, Relaxed) as f64 / f;
        if SITES[i].starts_with("send:") {
            sends += n;
        } else if SITES[i].starts_with("signal:") {
            signals += n;
        } else {
            waits += n;
        }
        if n >= 0.05 {
            parts.push(format!("{} {:.1}", SITES[i], n));
        }
    }
    tracing::info!(
        "graphics queue per frame (Nanonium sendcount): ExecuteCommandLists {sends:.1}, signals {signals:.1}, waits {waits:.1}; {}",
        parts.join(", ")
    );
    log_hold(f);
}

// ---------------------------------------------------------------- Nanonium 7.2 V1: held graphics signals
// (`LARP_HOLD_SIGNALS=1`, off by default). Counted per meter window and logged with the line above.

/// Why a held Signal was issued instead of dropped, in the order of [`FLUSHED`].
pub(crate) const FLUSH_WHY: [&str; 8] = [
    "wait for the other queue",       // 0 Host::order
    "wait for the copy queue",        // 1 Host::behind_copies
    "frame-ahead barrier",            // 2
    "copy queue waits on graphics",   // 3
    "other graphics-queue operation", // 4 any graphics send or signal that is not a title submission's
    "relay CPU wait",                 // 5 the relay thread waits on the held value
    "compute waits on the fetch",     // 6
    "other",                          // 7
];
pub(crate) const FLUSH_RELAY: usize = 5;

static HELD: AtomicU64 = AtomicU64::new(0);
static MERGED: AtomicU64 = AtomicU64::new(0);
static COVERED: AtomicU64 = AtomicU64::new(0);
static FLUSHED: [AtomicU64; 8] = [const { AtomicU64::new(0) }; 8];
static FLUSH_MAX_US: AtomicU64 = AtomicU64::new(0);
static FLUSH_SLOW: AtomicU64 = AtomicU64::new(0);

/// A title submission's Signal held back.
pub(crate) fn held() {
    HELD.fetch_add(1, Relaxed);
}
/// A held Signal dropped: the next title submission's Signal covers it.
pub(crate) fn merged() {
    MERGED.fetch_add(1, Relaxed);
}
/// A held Signal dropped: another (non-held) Signal of the graphics fence covers it.
pub(crate) fn covered() {
    COVERED.fetch_add(1, Relaxed);
}
/// A held Signal issued, for `why`, the flush having taken `took`.
pub(crate) fn flushed(why: usize, took: std::time::Duration) {
    FLUSHED[why.min(7)].fetch_add(1, Relaxed);
    let us = took.as_micros() as u64;
    FLUSH_MAX_US.fetch_max(us, Relaxed);
    if us > 500 {
        FLUSH_SLOW.fetch_add(1, Relaxed);
        tracing::warn!(us, why = FLUSH_WHY[why.min(7)], "held graphics signal: a flush took over 0.5 ms");
    }
}

/// The hold line, per frame, when anything was held in the window.
fn log_hold(f: f64) {
    let held = HELD.swap(0, Relaxed) as f64;
    let merged = MERGED.swap(0, Relaxed) as f64;
    let covered = COVERED.swap(0, Relaxed) as f64;
    let flushed: Vec<f64> = FLUSHED.iter().map(|c| c.swap(0, Relaxed) as f64).collect();
    let max = FLUSH_MAX_US.swap(0, Relaxed);
    let slow = FLUSH_SLOW.swap(0, Relaxed);
    if held == 0.0 {
        return;
    }
    let total: f64 = flushed.iter().sum();
    let mut why = Vec::new();
    for (i, n) in flushed.iter().enumerate() {
        if *n > 0.0 {
            why.push(format!("{} {:.1}", FLUSH_WHY[i], n / f));
        }
    }
    tracing::info!(
        "held graphics signals per frame (LARP_HOLD_SIGNALS): held {:.1}, dropped as covered by the next submission {:.1} ({:.0}% of held), dropped as covered by another signal {:.1}, issued {:.1}: {}; longest flush {} us, flushes over 0.5 ms {}",
        held / f,
        merged / f,
        100.0 * merged / held,
        covered / f,
        total / f,
        why.join(", "),
        max,
        slow
    );
}
