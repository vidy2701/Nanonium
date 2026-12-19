//! Nanonium 1.1: the busy-scene governor (`LARP_LOD_GOVERNOR=<fps>`, off by default).
//!
//! Dense streets are limited by how many things the title draws, not by resolution (RX 7800 XT at the marina
//! spot: object detail distance 0.75 drew 24% fewer objects for +8% fps and +9% on the 1% lows, with the same
//! picture at mid distance). Consoles hold their rate by lowering detail only while a scene is heavy; this does the
//! same with the object detail distance, which the title reads every frame (`larp_hle::settings::lod_scale_once`
//! writes it).
//!
//! Every two seconds: the card's work per frame is the frame's time less the time nothing of ours was queued on either
//! host queue (the card clock's idle count, [`idle`]). Above the target's budget the scale steps down; well under it,
//! back up, in small steps so a change is hard to see. `LARP_LOD_GOVERNOR_MIN` bounds it (default 0.75; measured:
//! 0.5 gave nothing more). Without the card clock (no idle count yet) it stays at full detail.

use std::sync::Mutex;
use std::sync::atomic::{AtomicU32, AtomicU64, Ordering};
use std::time::Instant;

/// Microseconds with nothing of ours queued on either host queue, since the last look.
static IDLE_US: AtomicU64 = AtomicU64::new(0);
/// Whether an idle stretch was ever counted (the card clock watches both queues).
static SEEN: AtomicU32 = AtomicU32::new(0);
/// Presents since the last look.
static FRAMES: AtomicU64 = AtomicU64::new(0);
/// The scale asked for, as f32 bits (0: the governor is off).
static SCALE: AtomicU32 = AtomicU32::new(0);
/// Nanonium 7.5, stage two: the grass and small-clutter scale, as f32 bits (0: off). Downtown at 8,000-11,000
/// draws the object detail floor (0.5) was not enough (play log 2026-12-19: 38-42 fps there with the governor at
/// its floor); the draw distance scale, which also trims grass and small objects, gave +8% at 50% with the same
/// picture. Only once the object detail is at its floor and the card is still over budget does this step down,
/// coarsely (each step is a settings change the title commits), and it comes back first when frames are light.
static CLUTTER: AtomicU32 = AtomicU32::new(0);

struct Config {
    budget_ms: f64,
    min: f32,
    max: f32,
    clutter_min: f32,
}

fn config() -> Option<&'static Config> {
    static C: std::sync::OnceLock<Option<Config>> = std::sync::OnceLock::new();
    C.get_or_init(|| {
        let fps: f64 = std::env::var("LARP_LOD_GOVERNOR").ok()?.trim().parse().ok()?;
        if !(20.0..=240.0).contains(&fps) {
            return None;
        }
        let min = std::env::var("LARP_LOD_GOVERNOR_MIN")
            .ok()
            .and_then(|v| v.trim().parse::<f32>().ok())
            .filter(|v| (0.25..=1.0).contains(v))
            .unwrap_or(0.75);
        let clutter_min = std::env::var("LARP_LOD_GOVERNOR_CLUTTER_MIN")
            .ok()
            .and_then(|v| v.trim().parse::<f32>().ok())
            .filter(|v| (0.25..=1.0).contains(v))
            // Off by default (7.6b): in play it flapped between 0.55 and 0.7 every few seconds, each a settings
            // change the title commits (18 in 16 minutes), and the player found fights laggy.
            .unwrap_or(1.0);
        let c = Config { budget_ms: 1000.0 / fps, min, max: 1.0, clutter_min };
        tracing::info!(
            "busy-scene governor (LARP_LOD_GOVERNOR={fps}): object detail distance between {min} and 1 by the card's \
             work a frame against {:.1} ms",
            c.budget_ms
        );
        SCALE.store(1.0f32.to_bits(), Ordering::Relaxed);
        CLUTTER.store(1.0f32.to_bits(), Ordering::Relaxed);
        tracing::info!(
            "busy-scene governor stage two: grass and small-clutter distance down to {clutter_min} once object detail \
             is at {min} and frames still miss (LARP_LOD_GOVERNOR_CLUTTER_MIN; 1 turns it off)"
        );
        Some(c)
    })
    .as_ref()
}

/// Whether the governor is on (the card clock then runs for it: `host::card_clock_needed`).
pub(crate) fn enabled() -> bool {
    config().is_some()
}

/// The card clock's idle stretch that just ended (`Host::card_sent`).
pub(crate) fn idle(us: u64) {
    IDLE_US.fetch_add(us, Ordering::Relaxed);
    SEEN.store(1, Ordering::Relaxed);
}

/// The object detail distance scale asked for now, `None` while the governor is off.
pub fn lod_scale() -> Option<f32> {
    config()?;
    match SCALE.load(Ordering::Relaxed) {
        0 => None,
        bits => Some(f32::from_bits(bits)),
    }
}

/// The grass and small-clutter scale asked for now, `None` while the governor is off
/// (`larp_hle::settings::asking` hands a change to the title).
pub fn clutter_scale() -> Option<f32> {
    config()?;
    match CLUTTER.load(Ordering::Relaxed) {
        0 => None,
        bits => Some(f32::from_bits(bits)),
    }
}

/// Stage two's rule: the next clutter scale, given the object detail scale after this window's step.
pub(crate) fn clutter_step(clutter: f32, scale: f32, work_ms: f64, budget_ms: f64, min: f32, clutter_min: f32) -> f32 {
    let load = work_ms / budget_ms;
    let next = if load > 0.98 && scale <= min {
        clutter - 0.15
    } else if load < 0.85 {
        clutter + 0.15
    } else {
        clutter
    };
    ((next.clamp(clutter_min, 1.0) * 20.0).round() / 20.0).clamp(clutter_min, 1.0)
}

/// One step of the rule: the next scale from the card's work a frame (`work_ms`) against the budget.
pub(crate) fn step(scale: f32, work_ms: f64, budget_ms: f64, min: f32, max: f32) -> f32 {
    let load = work_ms / budget_ms;
    let next = if load > 1.08 {
        scale - 0.10
    } else if load > 0.98 {
        scale - 0.05
    } else if load < 0.85 {
        scale + 0.025
    } else {
        scale
    };
    // Steps of 0.025 exactly, so the title sees few distinct values.
    ((next.clamp(min, max) * 40.0).round() / 40.0).clamp(min, max)
}

/// At each present: once a second, the next scale.
pub(crate) fn presented() {
    let Some(c) = config() else { return };
    FRAMES.fetch_add(1, Ordering::Relaxed);
    static LAST: Mutex<Option<Instant>> = Mutex::new(None);
    let mut last = LAST.lock().unwrap_or_else(|e| e.into_inner());
    let now = Instant::now();
    let Some(then) = *last else {
        *last = Some(now);
        IDLE_US.store(0, Ordering::Relaxed);
        FRAMES.store(0, Ordering::Relaxed);
        return;
    };
    let window_ms = now.duration_since(then).as_secs_f64() * 1000.0;
    if window_ms < 2000.0 {
        return;
    }
    *last = Some(now);
    let frames = FRAMES.swap(0, Ordering::Relaxed) as f64;
    let idle_ms = IDLE_US.swap(0, Ordering::Relaxed) as f64 / 1000.0;
    if frames < 5.0 || SEEN.load(Ordering::Relaxed) == 0 {
        return;
    }
    let work_ms = ((window_ms - idle_ms) / frames).max(0.0);
    let was = f32::from_bits(SCALE.load(Ordering::Relaxed));
    let mut next = step(was, work_ms, c.budget_ms, c.min, c.max);
    // Stage two, at most every third window (6 s): down only from the object floor; back up before the object
    // detail does (the object scale holds while clutter is below full).
    static CLUTTER_WAIT: AtomicU32 = AtomicU32::new(0);
    static CLUTTER_LIGHT: AtomicU32 = AtomicU32::new(0);
    let clutter_was = f32::from_bits(CLUTTER.load(Ordering::Relaxed));
    if clutter_was < 1.0 && next > was {
        next = was;
    }
    if CLUTTER_WAIT.load(Ordering::Relaxed) > 0 {
        CLUTTER_WAIT.fetch_sub(1, Ordering::Relaxed);
    } else {
        let mut clutter = clutter_step(clutter_was, next, work_ms, c.budget_ms, c.min, c.clutter_min);
        if clutter > clutter_was {
            if CLUTTER_LIGHT.fetch_add(1, Ordering::Relaxed) < 1 {
                clutter = clutter_was;
            }
        } else {
            CLUTTER_LIGHT.store(0, Ordering::Relaxed);
        }
        if clutter != clutter_was {
            CLUTTER.store(clutter.to_bits(), Ordering::Relaxed);
            CLUTTER_WAIT.store(2, Ordering::Relaxed);
            CLUTTER_LIGHT.store(0, Ordering::Relaxed);
            tracing::info!(
                "busy-scene governor: grass and small-clutter distance {clutter_was} -> {clutter} (the card's work \
                 {work_ms:.1} ms a frame against {:.1}, object detail {next})",
                c.budget_ms
            );
        }
    }
    // Up only after two light windows in a row: a scene change or a pause (the card idles while the world is
    // stopped) is not headroom.
    static LIGHT: AtomicU32 = AtomicU32::new(0);
    if next > was {
        if LIGHT.fetch_add(1, Ordering::Relaxed) < 1 {
            next = was;
        }
    } else {
        LIGHT.store(0, Ordering::Relaxed);
    }
    if next != was {
        SCALE.store(next.to_bits(), Ordering::Relaxed);
        static SAID: AtomicU64 = AtomicU64::new(0);
        if SAID.fetch_add(1, Ordering::Relaxed) < 4000 {
            tracing::info!(
                "busy-scene governor: object detail distance {was} -> {next} (the card's work {work_ms:.1} ms a frame \
                 against {:.1}, {frames:.0} frames in 2 s)",
                c.budget_ms
            );
        }
    }
}

#[cfg(test)]
mod tests {
    use super::step;

    #[test]
    fn steps_down_when_heavy_and_up_slowly_when_light() {
        let b = 1000.0 / 45.0;
        assert_eq!(step(1.0, b * 1.2, b, 0.75, 1.0), 0.9);
        assert_eq!(step(1.0, b * 1.0, b, 0.75, 1.0), 0.95);
        assert_eq!(step(0.9, b * 0.9, b, 0.75, 1.0), 0.9);
        assert_eq!(step(0.9, b * 0.7, b, 0.75, 1.0), 0.925);
        assert_eq!(step(0.8, b * 1.5, b, 0.75, 1.0), 0.75);
        assert_eq!(step(1.0, b * 0.5, b, 0.75, 1.0), 1.0);
    }

    #[test]
    fn clutter_steps_only_from_the_object_floor() {
        use super::clutter_step;
        let b = 1000.0 / 45.0;
        assert_eq!(clutter_step(1.0, 0.6, b * 1.1, b, 0.5, 0.55), 1.0);
        assert_eq!(clutter_step(1.0, 0.5, b * 1.1, b, 0.5, 0.55), 0.85);
        assert_eq!(clutter_step(0.55, 0.5, b * 1.3, b, 0.5, 0.55), 0.55);
        assert_eq!(clutter_step(0.7, 0.5, b * 0.8, b, 0.5, 0.55), 0.85);
    }
}
