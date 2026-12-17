//! `LARP_FRAME_PACING=smooth|static` (Nanonium 7.3, ported from larp-more-better
//! 0.6.0, 58cf4da, GPL-3.0): how long the flip wait before each present holds a
//! frame, so frames reach the display at even gaps instead of as fast as each
//! one happens to finish.
//!
//! - `static`: a fixed interval (`LARP_FRAME_PACING_FPS`, else the active cap),
//!   phase-locked; a late frame re-anchors the schedule, so a hitch is never
//!   followed by a burst of frames sent at once to catch up.
//! - `smooth`: follows the real frame time with an EMA that rises fast on heavy
//!   frames and falls slowly on light ones, with a bounded change per frame;
//!   light frames are held up to the smoothed time, so frame-to-frame gaps vary
//!   less. Loading and pause hitches (over 250 ms) are ignored.
//!
//! Pure timing logic with no Windows calls, so it is tested on any host.

use std::time::{Duration, Instant};

/// Which pacer holds frames at the flip wait.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Mode {
    /// The clock's ticks only (the stock behaviour).
    Grid,
    Smooth,
    Static,
}

pub fn parse_mode(raw: Option<&str>) -> Mode {
    match raw.map(|v| v.trim().to_ascii_lowercase()).as_deref() {
        Some("smooth") => Mode::Smooth,
        Some("static") => Mode::Static,
        _ => Mode::Grid,
    }
}

/// `LARP_FRAME_PACING_FPS`: 10..=240 as a whole or decimal number; `auto`,
/// unset or anything else: none (the active cap is used).
pub fn parse_fps(raw: Option<&str>) -> Option<Duration> {
    let fps: f64 = raw?.trim().parse().ok()?;
    (10.0..=240.0).contains(&fps).then(|| Duration::from_secs_f64(1.0 / fps))
}

/// The shortest gap the pacer allows: the explicit target if slower than the cap.
fn floor(cap: Duration, explicit: Option<Duration>) -> Duration {
    explicit.map_or(cap, |e| e.max(cap)).max(Duration::from_millis(1))
}

#[derive(Default)]
pub struct Pacer {
    /// `static`: the next frame's deadline.
    deadline: Option<Instant>,
    /// `smooth`: when the last frame was released.
    last: Option<Instant>,
    /// `smooth`: the smoothed frame time, microseconds.
    target_us: f64,
}

impl Pacer {
    pub const fn new() -> Self {
        Self { deadline: None, last: None, target_us: 0.0 }
    }

    pub fn reset(&mut self) {
        *self = Self::new();
    }

    fn pace_static(&mut self, now: Instant, cap: Duration, explicit: Option<Duration>) -> Duration {
        let interval = floor(cap, explicit);
        match self.deadline {
            Some(deadline) if now < deadline => {
                self.deadline = Some(deadline + interval);
                deadline - now
            }
            // First frame, or late: re-anchor so a hitch never causes catch-up bursts.
            _ => {
                self.deadline = Some(now + interval);
                Duration::ZERO
            }
        }
    }

    fn pace_smooth(&mut self, now: Instant, cap: Duration, explicit: Option<Duration>) -> Duration {
        const HITCH: Duration = Duration::from_millis(250);
        const ALPHA_UP: f64 = 0.25;
        const ALPHA_DOWN: f64 = 0.08;
        const MAX_UP_US: f64 = 2_000.0;
        const MAX_DOWN_US: f64 = 500.0;

        let min_us = floor(cap, explicit).as_nanos() as f64 / 1_000.0;
        let max_us = 100_000f64.max(min_us);
        let Some(prev) = self.last else {
            self.target_us = min_us;
            self.last = Some(now);
            return Duration::ZERO;
        };
        let work = now.saturating_duration_since(prev);
        if work > HITCH {
            self.target_us = self.target_us.clamp(min_us, max_us);
            self.last = Some(now);
            return Duration::ZERO;
        }
        let work_us = work.as_nanos() as f64 / 1_000.0;
        if self.target_us < min_us {
            self.target_us = min_us;
        }
        let sample = work_us.clamp(min_us, max_us);
        let delta = if sample > self.target_us {
            ((sample - self.target_us) * ALPHA_UP).min(MAX_UP_US)
        } else {
            -((self.target_us - sample) * ALPHA_DOWN).min(MAX_DOWN_US)
        };
        self.target_us = (self.target_us + delta).clamp(min_us, max_us);
        let sleep = Duration::from_nanos(((self.target_us - work_us).max(0.0) * 1_000.0).round() as u64);
        self.last = Some(now + sleep);
        sleep
    }

    /// How long to hold this frame, never more than `limit` (the wait's time-out),
    /// keeping the pacer's anchor on what is actually slept.
    pub fn pace(&mut self, mode: Mode, now: Instant, cap: Duration, explicit: Option<Duration>, limit: Duration) -> Duration {
        let raw = match mode {
            Mode::Static => self.pace_static(now, cap, explicit),
            Mode::Smooth => self.pace_smooth(now, cap, explicit),
            Mode::Grid => return Duration::ZERO,
        };
        if raw <= limit {
            return raw;
        }
        match mode {
            Mode::Static => self.deadline = Some(now + limit + floor(cap, explicit)),
            Mode::Smooth => self.last = Some(now + limit),
            Mode::Grid => {}
        }
        limit
    }

    #[cfg(test)]
    fn target_us(&self) -> f64 {
        self.target_us
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn parses_modes_and_fps() {
        assert_eq!(parse_mode(None), Mode::Grid);
        assert_eq!(parse_mode(Some(" Smooth ")), Mode::Smooth);
        assert_eq!(parse_mode(Some("static")), Mode::Static);
        assert_eq!(parse_mode(Some("cap")), Mode::Grid);
        assert_eq!(parse_fps(Some("auto")), None);
        assert_eq!(parse_fps(Some("9")), None);
        assert_eq!(parse_fps(Some("45")).map(|d| d.as_micros()), Some(22_222));
        assert_eq!(parse_fps(Some("44.5")).map(|d| d.as_micros()), Some(22_471));
    }

    #[test]
    fn static_pacer_holds_early_frames_and_re_anchors_late_ones() {
        let mut p = Pacer::new();
        let t0 = Instant::now();
        let cap = Duration::from_micros(16_667);
        let at45 = parse_fps(Some("45"));
        let i = at45.unwrap();
        assert_eq!(p.pace_static(t0, cap, at45), Duration::ZERO);
        // Early: held to the deadline.
        assert_eq!(p.pace_static(t0 + Duration::from_millis(15), cap, at45), t0 + i - (t0 + Duration::from_millis(15)));
        // Late (a 60 ms hitch): released at once and re-anchored, no catch-up burst after.
        let late = t0 + Duration::from_millis(100);
        assert_eq!(p.pace_static(late, cap, at45), Duration::ZERO);
        assert_eq!(p.pace_static(late + Duration::from_millis(5), cap, at45), i - Duration::from_millis(5));
    }

    #[test]
    fn smooth_pacer_pads_light_frames_with_bounded_slew_and_ignores_hitches() {
        let mut p = Pacer::new();
        let mut now = Instant::now();
        let cap = Duration::from_micros(16_667);
        assert_eq!(p.pace_smooth(now, cap, None), Duration::ZERO);
        let mut padded = false;
        let mut prev = p.target_us();
        for i in 0..16 {
            let work = if i % 2 == 0 { 20 } else { 25 };
            now += Duration::from_millis(work);
            let wait = p.pace_smooth(now, cap, None);
            let step = p.target_us() - prev;
            assert!((-500.01..=2_000.01).contains(&step), "step out of bounds: {step}");
            padded |= work == 20 && !wait.is_zero();
            now += wait;
            prev = p.target_us();
        }
        assert!(padded, "light frames should be held");
        let settled = p.target_us();
        assert!((20_000.0..=25_000.0).contains(&settled), "settled at {settled}");
        now += Duration::from_millis(500);
        assert_eq!(p.pace_smooth(now, cap, None), Duration::ZERO);
        assert!((p.target_us() - settled).abs() < 1.0);
    }

    #[test]
    fn a_wait_is_never_longer_than_its_time_out() {
        let mut p = Pacer::new();
        let t0 = Instant::now();
        let cap = Duration::from_millis(30);
        let limit = Duration::from_millis(10);
        assert_eq!(p.pace(Mode::Static, t0, cap, None, limit), Duration::ZERO);
        assert_eq!(p.pace(Mode::Static, t0 + Duration::from_millis(1), cap, None, limit), limit);
        assert_eq!(p.pace(Mode::Grid, t0, cap, None, limit), Duration::ZERO);
    }
}
