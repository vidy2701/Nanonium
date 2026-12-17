//! Frame warp (`LARP_FRAME_WARP=1`, off by default): the idea of NVIDIA's
//! Reflex 2 Frame Warp, on any card. When the frame is put on screen, the
//! scene plane is turned by the camera turn the title has not read yet, so a
//! turn shows a frame sooner (it reaches the picture with the next frame
//! otherwise). NVIDIA's own runtime (`nvngx_latewarp.dll`) is CUDA only;
//! this is a plain pixel-shader lookup in the present pass (`crate::planes`).
//! Ported from MrEikka/jaxe v2026.12.15.3 (`JAXE_FRAME_WARP`,
//! GPL-3.0-or-later).
//!
//! Rotation only, no depth: a turn of the camera moves every point of the
//! picture the same way whatever its distance, so it is exact for turns; the
//! camera's own movement is not predicted. What a turn uncovers at an edge is
//! filled by [`edge_mode`].
//!
//! Where the turn comes from:
//! - the mouse: `larp-hle`'s direct mouse camera (`mousehook`, with mouse
//!   and keyboard on) gives [`set_pending_source`] a function that returns
//!   the motion its look hook has not handed to the title yet, as the radians
//!   it will turn the camera by. Nothing moved, or the title not asking for
//!   the camera (menus, the map, cutscenes): no warp.
//! - a pad: the right stick as the host reads it ([`set_pad_right`]), times
//!   a turn speed ([`pad_dps`]) and the last frame's time. Only while the
//!   title asks for the camera where the mouse hook can say so.
//!
//! The interface: with the title's interface in its own plane (the Series S
//! preset) only the scene plane is warped. Drawn into the picture (Series X),
//! the picture without the interface (`crate::hudless`, captured while frame
//! warp is on) is turned instead and the interface, where the shown picture
//! differs from that copy, is kept where it is ([`set_hud_free`];
//! `LARP_FRAME_WARP_HUD=0` turns the whole picture, interface and all).
//!
//! The field of view is not read from the title: a wide one is assumed
//! (`LARP_FRAME_WARP_FOV`, vertical degrees, 70 by default). A narrower real
//! one (aiming) makes the warp smaller than the turn, never larger or the
//! wrong way.
//!
//! Off while frame generation runs (its frames are made from the unwarped
//! picture) unless `LARP_FRAME_WARP_WITH_FG=1`.

use std::sync::atomic::{AtomicU32, AtomicU64, Ordering::Relaxed};
use std::sync::{Mutex, OnceLock};

use windows::Win32::Graphics::Direct3D12::ID3D12Resource;

/// Camera turn not yet read by the title: (yaw right, pitch up), radians.
static PENDING: OnceLock<fn() -> (f32, f32)> = OnceLock::new();

/// The last turn the present applied, degrees (f32 bits), and when (ms since
/// start): the F9 panel's row.
static LAST_TURN: AtomicU32 = AtomicU32::new(0);
static LAST_AT_MS: AtomicU64 = AtomicU64::new(0);

/// When the turn the last warp used was read (ns since start; 0: none
/// waiting), and how long from then to the Present call (ms, f32 bits).
static SAMPLED_NS: AtomicU64 = AtomicU64::new(0);
static TURN_MS: AtomicU32 = AtomicU32::new(0);

fn since_start() -> std::time::Duration {
    static START: OnceLock<std::time::Instant> = OnceLock::new();
    START.get_or_init(std::time::Instant::now).elapsed()
}

fn now_ms() -> u64 {
    since_start().as_millis() as u64
}

fn now_ns() -> u64 {
    since_start().as_nanos() as u64 + 1
}

/// A number from the environment, within `range`, else `default`.
fn env_f32(name: &str, range: std::ops::RangeInclusive<f32>, default: f32) -> f32 {
    parse_f32(std::env::var(name).ok().as_deref(), range, default)
}

fn parse_f32(value: Option<&str>, range: std::ops::RangeInclusive<f32>, default: f32) -> f32 {
    value
        .and_then(|v| v.trim().trim_end_matches('%').parse::<f32>().ok())
        .filter(|v| range.contains(v))
        .unwrap_or(default)
}

/// Frame warp asked for (`LARP_FRAME_WARP=1`).
pub fn on() -> bool {
    static ON: OnceLock<bool> = OnceLock::new();
    *ON.get_or_init(|| {
        let on = std::env::var("LARP_FRAME_WARP").is_ok_and(|v| matches!(v.trim(), "1" | "on"));
        if on {
            tracing::info!("frame warp: the scene plane is turned by the camera turn not yet read (LARP_FRAME_WARP)");
        }
        on
    })
}

/// `LARP_FRAME_WARP_WITH_FG=1`: warp with frame generation on too (testing:
/// the generated frames then come from warped pictures, so a turn may show
/// seams between real and generated ones).
fn with_fg() -> bool {
    static ON: OnceLock<bool> = OnceLock::new();
    *ON.get_or_init(|| std::env::var("LARP_FRAME_WARP_WITH_FG").is_ok_and(|v| v.trim() == "1"))
}

/// Whether the interface is kept still where it is drawn into the picture
/// (`LARP_FRAME_WARP_HUD`, on with frame warp unless `0`): the picture
/// without it is captured for the warp (`crate::hudless::wanted`).
pub(crate) fn keeps_hud() -> bool {
    static ON: OnceLock<bool> = OnceLock::new();
    on() && *ON.get_or_init(|| !std::env::var("LARP_FRAME_WARP_HUD").is_ok_and(|v| matches!(v.trim(), "0" | "off")))
}

/// Whether this present warps: asked for, a source of turns, and no frame
/// generation in the way.
pub(crate) fn wanted() -> bool {
    on() && (PENDING.get().is_some() || pad_dps() > 0.0) && (!crate::xefg::requested() || with_fg())
}

/// F9 panel: `None` when frame warp is off; else the largest turn applied in
/// the last half second, degrees.
pub(crate) fn status() -> Option<f32> {
    if !on() {
        return None;
    }
    let recent = now_ms().saturating_sub(LAST_AT_MS.load(Relaxed)) < 500;
    Some(if recent { f32::from_bits(LAST_TURN.load(Relaxed)) } else { 0.0 })
}

/// F9 panel: milliseconds from the reading of the turn the warp showed to
/// the Present call (the camera turn's own delay before the display; the
/// frame's render time is not in it).
pub(crate) fn turn_ms() -> f32 {
    f32::from_bits(TURN_MS.load(Relaxed))
}

/// Called right after the swap chain's Present: the time from the warp's
/// reading of the turn to it.
pub(crate) fn presented() {
    let at = SAMPLED_NS.swap(0, Relaxed);
    if at != 0 {
        let ms = now_ns().saturating_sub(at) as f32 / 1e6;
        TURN_MS.store(ms.to_bits(), Relaxed);
    }
}

/// Largest warp, radians (`LARP_FRAME_WARP_MAX_DEG`, default 6): a bigger
/// pending turn is a jump not to show.
fn max_turn() -> f32 {
    static V: OnceLock<f32> = OnceLock::new();
    *V.get_or_init(|| env_f32("LARP_FRAME_WARP_MAX_DEG", 0.5..=20.0, 6.0).to_radians())
}

/// Share of the pending turn shown (`LARP_FRAME_WARP_STRENGTH`, percent,
/// default 100): lower keeps the edges calmer.
fn strength() -> f32 {
    static V: OnceLock<f32> = OnceLock::new();
    *V.get_or_init(|| env_f32("LARP_FRAME_WARP_STRENGTH", 10.0..=150.0, 100.0) / 100.0)
}

/// Zoom into the picture by this share (`LARP_FRAME_WARP_OVERSCAN`, percent,
/// default 0) so a turn's uncovered strip stays off screen.
fn overscan() -> f32 {
    static V: OnceLock<f32> = OnceLock::new();
    *V.get_or_init(|| env_f32("LARP_FRAME_WARP_OVERSCAN", 0.0..=15.0, 0.0) / 100.0)
}

/// What fills a turn's uncovered strip (`LARP_FRAME_WARP_EDGE`): `stretch`
/// the edge (0, the default), `mirror` (1), `black` (2), `fade` to black (3),
/// `inpaint` from a blur of the nearest edge (4).
fn edge_mode() -> u32 {
    static V: OnceLock<u32> = OnceLock::new();
    *V.get_or_init(|| parse_edge(std::env::var("LARP_FRAME_WARP_EDGE").ok().as_deref()))
}

fn parse_edge(value: Option<&str>) -> u32 {
    match value.map(|v| v.trim().to_ascii_lowercase()).as_deref() {
        Some("1" | "mirror") => 1,
        Some("2" | "black") => 2,
        Some("3" | "fade") => 3,
        Some("4" | "inpaint") => 4,
        _ => 0,
    }
}

/// Smoothing of the shown turn (`LARP_FRAME_WARP_SMOOTH`, percent of the last
/// frame's turn kept, default 35): calms the shake from mouse reports
/// arriving unevenly between frames.
fn smooth() -> f32 {
    static V: OnceLock<f32> = OnceLock::new();
    *V.get_or_init(|| env_f32("LARP_FRAME_WARP_SMOOTH", 0.0..=90.0, 35.0) / 100.0)
}

/// Controller turn speed at full stick, degrees per second
/// (`LARP_FRAME_WARP_PAD_DPS`, default 200; 0: no pad warp). The title turns
/// the camera from the stick once a frame; the warp shows the turn of the
/// time from that read to the present (one frame), so a stick turn reaches
/// the screen a frame sooner, as a mouse turn does.
fn pad_dps() -> f32 {
    static V: OnceLock<f32> = OnceLock::new();
    *V.get_or_init(|| env_f32("LARP_FRAME_WARP_PAD_DPS", 0.0..=720.0, 200.0))
}

/// Gives the warp the title's pending mouse turn: (yaw right, pitch up),
/// radians.
pub fn set_pending_source(source: fn() -> (f32, f32)) {
    let _ = PENDING.set(source);
}

/// The right stick as the host pad reads it now (x right, y up, -1..1), set
/// by `larp-hle`'s pad poll; 0, 0 while the stick does not turn the camera.
static PAD_RIGHT: [AtomicU32; 2] = [const { AtomicU32::new(0) }; 2];

pub fn set_pad_right(x: f32, y: f32) {
    PAD_RIGHT[0].store(x.to_bits(), Relaxed);
    PAD_RIGHT[1].store(y.to_bits(), Relaxed);
}

/// A stick axis past its dead zone (0.24), rescaled to 0..1.
fn past_dead_zone(v: f32) -> f32 {
    if !v.is_finite() || v.abs() < 0.24 { 0.0 } else { (v.abs() - 0.24) / 0.76 * v.signum() }
}

/// The pad's pending turn: stick past its dead zone, on a squared response
/// curve, times speed, times the last frame's time.
fn pad_turn() -> (f32, f32) {
    let dps = pad_dps();
    if dps <= 0.0 {
        return (0.0, 0.0);
    }
    let x = past_dead_zone(f32::from_bits(PAD_RIGHT[0].load(Relaxed)));
    let y = past_dead_zone(f32::from_bits(PAD_RIGHT[1].load(Relaxed)));
    static LAST: AtomicU64 = AtomicU64::new(0);
    let now = now_ns();
    let prev = LAST.swap(now, Relaxed);
    if x == 0.0 && y == 0.0 {
        return (0.0, 0.0);
    }
    let dt = if prev == 0 { 0.016 } else { ((now - prev) as f32 / 1e9).clamp(0.004, 0.05) };
    let r = dps.to_radians() * dt;
    (x * x.abs() * r, y * y.abs() * r)
}

fn fov_tan_half() -> f32 {
    static T: OnceLock<f32> = OnceLock::new();
    *T.get_or_init(|| (env_f32("LARP_FRAME_WARP_FOV", 20.0..=120.0, 70.0).to_radians() * 0.5).tan())
}

/// The picture without the interface for the present being drawn
/// (`crate::hudless`), set by the host around the scene plane's draw: the
/// warp turns it and keeps the interface still.
static HUD_FREE: Mutex<Option<ID3D12Resource>> = Mutex::new(None);

pub(crate) fn set_hud_free(r: Option<ID3D12Resource>) {
    *HUD_FREE.lock().unwrap_or_else(|e| e.into_inner()) = r;
}

pub(crate) fn hud_free() -> Option<ID3D12Resource> {
    HUD_FREE.lock().unwrap_or_else(|e| e.into_inner()).clone()
}

/// A copy without the interface that `crate::dlssfg::present` took at this
/// present and frame generation did not use (with its lease on the copy's
/// ring texture), for the present's own pass: the shown texture's address,
/// the copy, the lease.
type Unused = (usize, ID3D12Resource, Option<std::sync::Arc<()>>);
static UNUSED: Mutex<Option<Unused>> = Mutex::new(None);

/// Keeps a copy without the interface of `shown` that frame generation
/// passed over, for [`take_unused`]. Only while the interface is kept.
pub(crate) fn keep_unused(shown: usize, copy: Option<ID3D12Resource>, lease: Option<std::sync::Arc<()>>) {
    let kept = copy.filter(|_| keeps_hud() && wanted()).map(|c| (shown, c, lease));
    *UNUSED.lock().unwrap_or_else(|e| e.into_inner()) = kept;
}

/// The copy [`keep_unused`] kept for `shown`, if any.
pub(crate) fn take_unused(shown: usize) -> Option<(ID3D12Resource, Option<std::sync::Arc<()>>)> {
    let mut unused = UNUSED.lock().unwrap_or_else(|e| e.into_inner());
    match unused.take() {
        Some((at, copy, lease)) if at == shown => Some((copy, lease)),
        _ => None,
    }
}

/// The rotation of the camera that sees the screen now, relative to the one
/// the picture was drawn with, as rows (camera space: +x right, +y up,
/// looking down -z). Yaw about up, then pitch about the turned right axis.
fn rotation(yaw_right: f32, pitch_up: f32) -> [[f32; 3]; 3] {
    let (sy, cy) = yaw_right.sin_cos();
    let (sp, cp) = pitch_up.sin_cos();
    let ry = [[cy, 0.0, -sy], [0.0, 1.0, 0.0], [sy, 0.0, cy]];
    let rx = [[1.0, 0.0, 0.0], [0.0, cp, -sp], [0.0, sp, cp]];
    let mut r = [[0.0f32; 3]; 3];
    for (i, row) in r.iter_mut().enumerate() {
        for (j, v) in row.iter_mut().enumerate() {
            *v = (0..3).map(|k| ry[i][k] * rx[k][j]).sum();
        }
    }
    r
}

/// The present pass's warp constants for a picture of `size`, as the
/// shader's four float4s: each row of the rotation with tan(half horizontal
/// FOV), tan(half vertical FOV) and 1.0 (warp on) in their w; then the zoom
/// factor, the edge mode, and 1.0 where the picture without the interface is
/// bound (`hud`). `None`: no warp. With no pending turn the rotation is the
/// identity (the overscan zoom stays, so the picture does not jump in size).
pub(crate) fn constants(size: [u32; 2], hud: bool) -> Option<[u32; 16]> {
    if !wanted() || size[0] == 0 || size[1] == 0 {
        return None;
    }
    let (my, mp) = PENDING.get().map_or((0.0, 0.0), |f| f());
    let (py, pp) = pad_turn();
    SAMPLED_NS.store(now_ns(), Relaxed);
    let (yaw, pitch) = (my + py, mp + pp);
    let (yaw, pitch) = if yaw.is_finite() && pitch.is_finite() { (yaw, pitch) } else { (0.0, 0.0) };
    static SMOOTHED: [AtomicU32; 2] = [const { AtomicU32::new(0) }; 2];
    let k = smooth();
    let prev = |i: usize| f32::from_bits(SMOOTHED[i].load(Relaxed));
    let (yaw, pitch) = (prev(0) * k + yaw * (1.0 - k), prev(1) * k + pitch * (1.0 - k));
    SMOOTHED[0].store(yaw.to_bits(), Relaxed);
    SMOOTHED[1].store(pitch.to_bits(), Relaxed);
    let (m, s) = (max_turn(), strength());
    let (yaw, pitch) = ((yaw * s).clamp(-m, m), (pitch * s).clamp(-m, m));
    LAST_TURN.store(yaw.hypot(pitch).to_degrees().to_bits(), Relaxed);
    LAST_AT_MS.store(now_ms(), Relaxed);
    let ty = fov_tan_half();
    let tx = ty * size[0] as f32 / size[1] as f32;
    Some(pack(rotation(yaw, pitch), [tx, ty, 1.0], 1.0 / (1.0 + overscan()), edge_mode(), hud))
}

fn pack(r: [[f32; 3]; 3], w: [f32; 3], zoom: f32, edge: u32, hud: bool) -> [u32; 16] {
    let mut out = [0u32; 16];
    for (i, row) in r.iter().enumerate() {
        out[i * 4] = row[0].to_bits();
        out[i * 4 + 1] = row[1].to_bits();
        out[i * 4 + 2] = row[2].to_bits();
        out[i * 4 + 3] = w[i].to_bits();
    }
    out[12] = zoom.to_bits();
    out[13] = (edge as f32).to_bits();
    out[14] = if hud { 1.0f32 } else { 0.0 }.to_bits();
    out
}

#[cfg(test)]
mod tests {
    use super::{pack, parse_edge, parse_f32, past_dead_zone, rotation};

    /// Where the screen point at `uv` of the turned camera was in the
    /// picture (the shader's lookup, `crate::planes` `warped`).
    fn lookup(r: [[f32; 3]; 3], tx: f32, ty: f32, uv: [f32; 2]) -> [f32; 2] {
        let d = [(uv[0] * 2.0 - 1.0) * tx, (1.0 - uv[1] * 2.0) * ty, -1.0];
        let o: Vec<f32> = r.iter().map(|row| row[0] * d[0] + row[1] * d[1] + row[2] * d[2]).collect();
        let (x, y) = (o[0] / -o[2] / tx, o[1] / -o[2] / ty);
        [(x + 1.0) * 0.5, (1.0 - y) * 0.5]
    }

    #[test]
    fn turning_right_shows_what_was_right_of_centre_and_up_what_was_above() {
        let c = lookup(rotation(0.05, 0.0), 1.0, 0.7, [0.5, 0.5]);
        assert!(c[0] > 0.5 && (c[1] - 0.5).abs() < 1e-5, "{c:?}");
        let c = lookup(rotation(0.0, 0.05), 1.0, 0.7, [0.5, 0.5]);
        assert!(c[1] < 0.5 && (c[0] - 0.5).abs() < 1e-5, "{c:?}");
        let c = lookup(rotation(0.0, 0.0), 1.0, 0.7, [0.3, 0.8]);
        assert!((c[0] - 0.3).abs() < 1e-6 && (c[1] - 0.8).abs() < 1e-6);
    }

    #[test]
    fn constants_follow_the_shader_layout() {
        let c = pack(rotation(0.0, 0.0), [1.5, 0.7, 1.0], 0.9, 3, true);
        let f = |i: usize| f32::from_bits(c[i]);
        // Identity rows, the tangents and "on" in w.
        assert_eq!([f(0), f(1), f(2), f(3)], [1.0, 0.0, 0.0, 1.5]);
        assert_eq!([f(4), f(5), f(6), f(7)], [0.0, 1.0, 0.0, 0.7]);
        assert_eq!([f(8), f(9), f(10), f(11)], [0.0, 0.0, 1.0, 1.0]);
        assert_eq!([f(12), f(13), f(14), f(15)], [0.9, 3.0, 1.0, 0.0]);
        assert_eq!(f32::from_bits(pack(rotation(0.0, 0.0), [1.0; 3], 1.0, 0, false)[14]), 0.0);
    }

    #[test]
    fn switches_parse_within_their_ranges() {
        assert_eq!(parse_edge(None), 0);
        assert_eq!(parse_edge(Some(" Mirror ")), 1);
        assert_eq!(parse_edge(Some("2")), 2);
        assert_eq!(parse_edge(Some("fade")), 3);
        assert_eq!(parse_edge(Some("inpaint")), 4);
        assert_eq!(parse_edge(Some("other")), 0);
        assert_eq!(parse_f32(Some("8"), 0.5..=20.0, 6.0), 8.0);
        assert_eq!(parse_f32(Some("80%"), 10.0..=150.0, 100.0), 80.0);
        assert_eq!(parse_f32(Some("40"), 0.5..=20.0, 6.0), 6.0);
        assert_eq!(parse_f32(Some("x"), 0.5..=20.0, 6.0), 6.0);
    }

    #[test]
    fn the_stick_turns_nothing_inside_its_dead_zone() {
        assert_eq!(past_dead_zone(0.2), 0.0);
        assert_eq!(past_dead_zone(-0.2), 0.0);
        assert_eq!(past_dead_zone(f32::NAN), 0.0);
        assert!((past_dead_zone(1.0) - 1.0).abs() < 1e-6);
        assert!((past_dead_zone(-1.0) + 1.0).abs() < 1e-6);
    }
}
