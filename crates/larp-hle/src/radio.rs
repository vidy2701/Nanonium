//! Radio volume on Alt + mouse wheel while sitting in a vehicle.
//!
//! The title has no button or setting for the radio's volume, so the audio decoder
//! (`modules::apu`) turns down the streams the radio is taken to be: stereo streams by
//! default (`LARP_RADIO_STREAMS` = `stereo`, `mono` or `all`), and only while the
//! player sits in a vehicle. The volume (0 to 100 %, steps of 10) is kept in
//! `controls.ini` as `radio_volume`; 100 changes nothing.
//!
//! Research build: which streams are the radio is not known for certain. The decoder logs
//! streams that play longer than 20 s ("audio: a stream has played 20 s"), so a log of a
//! drive with the radio on shows them.

use std::sync::OnceLock;
use std::sync::atomic::{AtomicBool, AtomicU32, Ordering};

static PERCENT: AtomicU32 = AtomicU32::new(100);
static IN_VEHICLE: AtomicBool = AtomicBool::new(false);

/// One wheel notch.
pub const STEP: u32 = 10;

pub fn percent() -> u32 {
    PERCENT.load(Ordering::Relaxed)
}

pub fn set_percent(p: u32) {
    PERCENT.store(p.min(100), Ordering::Relaxed);
}

/// Set each input poll: whether the player sits in a vehicle (any seat).
pub fn set_in_vehicle(on: bool) {
    IN_VEHICLE.store(on, Ordering::Relaxed);
}

pub fn in_vehicle() -> bool {
    IN_VEHICLE.load(Ordering::Relaxed)
}

/// `LARP_RADIO_STREAMS`: bit 0 mono streams, bit 1 stereo streams.
fn streams() -> u8 {
    static ONCE: OnceLock<u8> = OnceLock::new();
    *ONCE.get_or_init(|| parse_streams(std::env::var("LARP_RADIO_STREAMS").ok().as_deref()))
}

fn parse_streams(v: Option<&str>) -> u8 {
    match v.map(|s| s.trim().to_ascii_lowercase()) {
        Some(s) if s == "mono" => 1,
        Some(s) if s == "all" || s == "both" => 3,
        _ => 2,
    }
}

/// The gain for a stream of `channels`: 1.0 unless the player is in a vehicle with the
/// radio turned down. Squared, so the steps sound even (50 % is about -12 dB).
pub fn gain(channels: usize) -> f32 {
    gain_from(
        PERCENT.load(Ordering::Relaxed),
        IN_VEHICLE.load(Ordering::Relaxed),
        streams(),
        channels,
    )
}

fn gain_from(percent: u32, in_vehicle: bool, streams: u8, channels: usize) -> f32 {
    if percent >= 100 || !in_vehicle {
        return 1.0;
    }
    let hit = match channels {
        1 => streams & 1 != 0,
        2 => streams & 2 != 0,
        _ => false,
    };
    if !hit {
        return 1.0;
    }
    let x = percent as f32 / 100.0;
    x * x
}

/// One wheel notch up (`dir` > 0) or down: the new volume.
pub fn step(dir: i32) -> u32 {
    let now = percent();
    let next = if dir > 0 {
        (now + STEP).min(100)
    } else {
        now.saturating_sub(STEP)
    };
    set_percent(next);
    next
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn full_volume_or_on_foot_changes_nothing() {
        assert_eq!(gain_from(100, true, 2, 2), 1.0);
        assert_eq!(gain_from(30, false, 2, 2), 1.0);
    }

    #[test]
    fn only_the_chosen_streams_are_turned_down() {
        assert_eq!(gain_from(50, true, 2, 2), 0.25);
        assert_eq!(gain_from(50, true, 2, 1), 1.0);
        assert_eq!(gain_from(50, true, 1, 1), 0.25);
        assert_eq!(gain_from(0, true, 3, 2), 0.0);
        assert_eq!(gain_from(0, true, 3, 6), 1.0);
    }

    #[test]
    fn streams_switch() {
        assert_eq!(parse_streams(None), 2);
        assert_eq!(parse_streams(Some("Mono")), 1);
        assert_eq!(parse_streams(Some("all")), 3);
        assert_eq!(parse_streams(Some("junk")), 2);
    }
}
