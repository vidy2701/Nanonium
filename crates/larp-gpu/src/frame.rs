//! Frame pacing: the title sets a frame interval and waits for each frame
//! to begin. Ours is a clock started by the first interval set, ticking
//! once per interval; the token is the frame number. Each event kind
//! (origin, vblank, flip) happens once per tick, so two waits for the same
//! kind never end on the same tick: the title polls the origin
//! with "token on time-out" (starting its next frame at once) and is paced
//! by a blocking wait for the flip before each present.
//!
//! shortcut: event offsets are ignored (every event is at the tick); tie
//! the clock to presentation if a title paces by them.
#![allow(clippy::not_unsafe_ptr_arg_deref)]

use std::sync::Mutex;
use std::sync::atomic::{AtomicU64, Ordering};
use std::time::{Duration, Instant};

use crate::object::{HRESULT, S_FALSE, S_OK, This};

/// What a wait returns when its time is up first.
const TIMEOUT: HRESULT = S_FALSE;
/// The frame-origin event: the one that starts frames and makes tokens.
const ORIGIN: u32 = 0;
/// Make the frame's token even if the wait times out (the title starts the
/// frame early).
const TOKEN_ON_TIMEOUT: u32 = 2;
const SIXTIETH: Duration = Duration::from_micros(16_667);

struct Clock {
    start: Instant,
    interval: Duration,
    /// The tick number at `start` (ticks go on across interval changes).
    first: u64,
}

struct FrameClock {
    clock: Option<Clock>,
    requested: Duration,
    rate: u32,
    /// The last frame's sample for the adaptive mip limits ([`mip_limits`]).
    mip_sample: Option<mip_limits::Sample>,
}

static CLOCK: Mutex<FrameClock> = Mutex::new(FrameClock {
    clock: None,
    requested: SIXTIETH,
    rate: 0,
    mip_sample: None,
});

/// `LARP_ADAPTIVE_MIP_LIMITS` (from VODKA 0.7.2).
#[path = "frame/mip_limits.rs"]
pub mod mip_limits;
/// `LARP_FRAME_PACING=smooth|static` (Nanonium 7.3, from larp-more-better 0.6.0).
#[path = "frame/pacer.rs"]
mod pacer;

/// The pacer that holds frames at the flip wait, and its explicit rate, read once.
fn frame_pacing() -> (pacer::Mode, Option<Duration>) {
    static V: std::sync::OnceLock<(pacer::Mode, Option<Duration>)> = std::sync::OnceLock::new();
    *V.get_or_init(|| {
        let mode = pacer::parse_mode(std::env::var("LARP_FRAME_PACING").ok().as_deref());
        let fps = pacer::parse_fps(std::env::var("LARP_FRAME_PACING_FPS").ok().as_deref());
        if mode != pacer::Mode::Grid {
            tracing::info!(?mode, interval = ?fps, "frame pacing: LARP_FRAME_PACING (held at the flip wait; interval: LARP_FRAME_PACING_FPS, else the cap)");
        }
        (mode, fps)
    })
}
static PACER: Mutex<pacer::Pacer> = Mutex::new(pacer::Pacer::new());
static FRAME: AtomicU64 = AtomicU64::new(0);
/// When the last frame began, for even pacing ([`even_pacing`]).
static LAST_BEGIN: Mutex<Option<Instant>> = Mutex::new(None);

/// `LARP_EVEN_PACING=1`: frames begin at least one interval apart, never
/// sooner to catch up (see [`wait`]). Off unless set. (Zelbrad/VIda-LARP 6426a77.)
fn even_pacing() -> bool {
    static ON: std::sync::OnceLock<bool> = std::sync::OnceLock::new();
    *ON.get_or_init(|| {
        let on = std::env::var("LARP_EVEN_PACING").is_ok_and(|v| v.trim() == "1");
        if on {
            tracing::info!("frame pacing: even (a frame begins at least one interval after the last, never sooner to catch up)");
        }
        on
    })
}

fn clock() -> std::sync::MutexGuard<'static, FrameClock> {
    CLOCK.lock().unwrap_or_else(|e| e.into_inner())
}

/// Device method: a frame every `length` microseconds. The period is how
/// many intervals a frame may take to reach the display (pipeline depth),
/// not part of the rate.
pub(crate) extern "system" fn set_interval(
    _: This,
    _output: This,
    length: u32,
    _period: u32,
    _flags: u32,
) -> HRESULT {
    let interval = match length {
        0 => SIXTIETH,
        us => Duration::from_micros(u64::from(us)),
    };
    let mut state = clock();
    state.requested = interval;
    let selected = selected_interval(interval, state.rate);
    tracing::info!(?interval, ?selected, "frame interval: requested and selected");
    state.restart(selected);
    S_OK
}

/// Pace by the current settings cap after a live change (#3556). Keep Sousa's
/// handling of slower title sequences when using a cap above 60.
fn selected_interval(asked: Duration, rate: u32) -> Duration {
    match rate {
        1..=60 => Duration::from_secs(1) / rate,
        61..=1000 if asked <= SIXTIETH => asked.min(Duration::from_secs(1) / rate),
        _ => asked,
    }
}

impl FrameClock {
    fn restart(&mut self, interval: Duration) {
        let first = LAST.iter().map(|t| t.load(Ordering::Relaxed)).max().unwrap_or(0);
        self.clock = Some(Clock { start: Instant::now(), interval, first });
        // A new interval: the frame pacer starts its schedule over (lock order: clock, then pacer).
        PACER.lock().unwrap_or_else(|e| e.into_inner()).reset();
    }
}

/// The effective frame-rate cap in the title's settings block. Serializing cap
/// and device requests under the same lock prevents an old request undoing it.
pub fn setting_rate(rate: u32) {
    let mut state = clock();
    if state.rate == rate {
        return;
    }
    state.rate = rate;
    let selected = selected_interval(state.requested, rate);
    if state.clock.as_ref().is_some_and(|c| c.interval != selected) {
        tracing::info!(rate, ?selected, "frame interval: the settings' frame-rate cap changed");
        state.restart(selected);
    }
}

fn clock_interval() -> Duration {
    let state = clock();
    state.clock.as_ref().map_or_else(|| selected_interval(state.requested, state.rate), |c| c.interval)
}

/// Device method: events are scheduled at every tick.
pub(crate) extern "system" fn schedule(
    _: This,
    _kind: u32,
    _offset: u32,
    _list: *const u8,
    _flags: u32,
) -> HRESULT {
    S_OK
}

/// Frames begun so far (frame waits that ended).
pub fn current() -> u64 {
    FRAME.load(Ordering::Relaxed)
}

/// Per event kind (origin, vblank, flip and later kinds): the last tick a
/// wait for it ended on.
static LAST: [AtomicU64; 3] = [const { AtomicU64::new(0) }; 3];

fn last(kind: u32) -> &'static AtomicU64 {
    &LAST[(kind as usize).min(LAST.len() - 1)]
}

/// The next tick after now and after the last one a wait for `kind` ended
/// on (an event happens once per tick: a wait woken a little early must not
/// let the next one end on the same tick), and how long until it.
fn next_tick(kind: u32) -> (u64, Duration, Duration) {
    let mut state = clock();
    let interval = selected_interval(state.requested, state.rate);
    let c = state.clock.get_or_insert_with(|| Clock {
        start: Instant::now(),
        interval,
        first: 0,
    });
    let elapsed = c.start.elapsed().as_nanos();
    let interval = c.interval;
    let interval_ns = interval.as_nanos().max(1);
    let tick =
        (c.first + (elapsed / interval_ns + 1) as u64).max(last(kind).load(Ordering::Relaxed) + 1);
    let at = u128::from(tick - c.first) * interval_ns;
    (
        tick,
        Duration::from_nanos(at.saturating_sub(elapsed) as u64),
        interval,
    )
}

/// Thread-local high-resolution waitable timer (`CREATE_WAITABLE_TIMER_HIGH_RESOLUTION`),
/// falling back to `std::thread::sleep` if unsupported.
struct WaitTimer(windows_sys::Win32::Foundation::HANDLE);

impl WaitTimer {
    fn new() -> Option<Self> {
        use windows_sys::Win32::Foundation::INVALID_HANDLE_VALUE;
        use windows_sys::Win32::System::Threading::{
            CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, CreateWaitableTimerExW, TIMER_ALL_ACCESS,
        };
        // SAFETY: anonymous high-resolution timer with default security attributes.
        let handle = unsafe {
            CreateWaitableTimerExW(
                std::ptr::null(),
                std::ptr::null(),
                CREATE_WAITABLE_TIMER_HIGH_RESOLUTION,
                TIMER_ALL_ACCESS,
            )
        };
        (!handle.is_null() && handle != INVALID_HANDLE_VALUE).then_some(Self(handle))
    }

    fn wait(&self, duration: Duration) -> bool {
        use windows_sys::Win32::System::Threading::{INFINITE, SetWaitableTimer, WaitForSingleObject};
        // Negative 100 ns units = relative due time.
        let ticks = i64::try_from((duration.as_nanos() / 100).max(1)).unwrap_or(i64::MAX);
        let due = -ticks;
        // SAFETY: `self.0` is a valid waitable timer handle and `due` lives through the call.
        unsafe {
            if SetWaitableTimer(self.0, &due, 0, None, std::ptr::null(), 0) == 0 {
                return false;
            }
            WaitForSingleObject(self.0, INFINITE) == 0
        }
    }
}

impl Drop for WaitTimer {
    fn drop(&mut self) {
        // SAFETY: `self.0` is owned by this wrapper.
        unsafe { windows_sys::Win32::Foundation::CloseHandle(self.0) };
    }
}

/// Sleeps until `duration` has elapsed using a thread-local high-resolution waitable timer
/// plus a brief sub-0.5 ms spin tail so pacing is not quantized to 1–2 ms OS timer ticks.
fn pace_sleep(duration: Duration) {
    if duration.is_zero() {
        return;
    }
    const SPIN_TAIL: Duration = Duration::from_micros(350);
    let Some(deadline) = Instant::now().checked_add(duration) else {
        std::thread::sleep(duration);
        return;
    };
    let coarse = duration.saturating_sub(SPIN_TAIL);
    if !coarse.is_zero() {
        thread_local! {
            static TIMER: Option<WaitTimer> = WaitTimer::new();
        }
        let waited = TIMER.with(|t| t.as_ref().is_some_and(|timer| timer.wait(coarse)));
        if !waited {
            let fallback = duration.saturating_sub(Duration::from_millis(1));
            if !fallback.is_zero() {
                std::thread::sleep(fallback);
            }
        }
    }
    while Instant::now() < deadline {
        std::hint::spin_loop();
    }
}

/// `LARP_BACKGROUND_FPS=<5..60>`: while a window of another program has the
/// focus, the title's frames begin at most this often, so the card and the
/// processor rest while the player is alt-tabbed (the title is not paused:
/// its sound and world go on). Off unless set. From MrEikka/jaxe
/// v2026.12.15.3 (`JAXE_BACKGROUND_FPS`).
fn background_fps() -> Option<Duration> {
    static V: std::sync::OnceLock<Option<Duration>> = std::sync::OnceLock::new();
    *V.get_or_init(|| {
        let gap = parse_background_fps(std::env::var("LARP_BACKGROUND_FPS").ok().as_deref());
        if let Some(gap) = gap {
            tracing::info!(
                fps = (1.0 / gap.as_secs_f64()).round() as u32,
                "frames while another program has the focus: at most this many a second (LARP_BACKGROUND_FPS)"
            );
        }
        gap
    })
}

fn parse_background_fps(value: Option<&str>) -> Option<Duration> {
    let n: u32 = value?.trim().parse().ok()?;
    (5..=60).contains(&n).then(|| Duration::from_secs_f64(1.0 / f64::from(n)))
}

/// Whether a window of this process has the focus, looked at most every
/// quarter second.
fn focused() -> bool {
    use std::sync::atomic::AtomicBool;
    static AT: AtomicU64 = AtomicU64::new(0);
    static ON: AtomicBool = AtomicBool::new(true);
    static T0: std::sync::OnceLock<Instant> = std::sync::OnceLock::new();
    let now = T0.get_or_init(Instant::now).elapsed().as_millis() as u64 + 1;
    let at = AT.load(Ordering::Relaxed);
    if at == 0 || now.saturating_sub(at) >= 250 {
        AT.store(now, Ordering::Relaxed);
        #[cfg(windows)]
        {
            use windows::Win32::UI::WindowsAndMessaging::{GetForegroundWindow, GetWindowThreadProcessId};
            let mut pid = 0u32;
            // SAFETY: plain queries of the desktop's foreground window and its process.
            let ours = unsafe {
                let window = GetForegroundWindow();
                !window.is_invalid()
                    && GetWindowThreadProcessId(window, Some(&mut pid)) != 0
                    && pid == std::process::id()
            };
            ON.store(ours, Ordering::Relaxed);
        }
    }
    ON.load(Ordering::Relaxed)
}

/// Holds the frame about to begin, while another program has the focus,
/// until [`background_fps`]'s interval since the last one has passed (a
/// quarter second at most per wait, so the focus coming back is seen soon).
fn background_hold() {
    static PREV: Mutex<Option<Instant>> = Mutex::new(None);
    let Some(gap) = background_fps() else { return };
    let mut prev = PREV.lock().unwrap_or_else(|e| e.into_inner());
    if !focused()
        && let Some(p) = *prev
    {
        let left = (p + gap).saturating_duration_since(Instant::now());
        if !left.is_zero() {
            pace_sleep(left.min(Duration::from_millis(250)));
        }
    }
    *prev = Some(Instant::now());
}

/// Device method: blocks until the next tick (or the time-out); an origin
/// wait then hands out the new frame's token. Other events keep the token
/// the title passes. Ticks are absolute (start plus whole intervals), so
/// lateness never accumulates.
pub(crate) extern "system" fn wait(
    _: This,
    kind: u32,
    timeout_ms: u32,
    _list: *const u8,
    flags: u32,
    token: *mut u64,
) -> HRESULT {
    larp_tracy::title_thread_name("title: waits for frame events");
    let _zones = crate::submitzones::enter(crate::submitzones::Place::FrameWait);
    let origin = kind == ORIGIN;
    let (mut tick, mut wait, interval) = next_tick(kind);
    let limit = Duration::from_millis(u64::from(timeout_ms));
    // A poll: its time is up before the clock's next tick can come.
    let _timed = crate::framewaits::call(if limit < interval {
        crate::framewaits::Call::EventPoll
    } else {
        crate::framewaits::Call::EventWait
    });
    // A blocking wait for an event that has happened since the last wait
    // for it ended (a frame took longer than a tick) ends at once, on the
    // tick that passed: sleeping on to the next one cost 17 ms of every
    // 730 ms frame (one run: "2.0 frame waits sleeping 16.8 ms"). Polls (a
    // time-out shorter than a tick) answer as before.
    let even = origin && even_pacing() && limit >= clock_interval();
    let (pacing, pacing_fps) = frame_pacing();
    if !origin && pacing != pacer::Mode::Grid && limit >= interval {
        // `LARP_FRAME_PACING`: the blocking wait for the flip before a present holds the
        // frame so presents come at even gaps (see `frame/pacer.rs`). The clock is read
        // before the pacer is locked (lock order: clock, then pacer).
        let cap = clock_interval();
        let now = Instant::now();
        wait = PACER.lock().unwrap_or_else(|e| e.into_inner()).pace(pacing, now, cap, pacing_fps, limit);
    } else if even {
        // Even pacing (`LARP_EVEN_PACING=1`): a frame begins one interval after the last one
        // began, or at once if it is late, but never sooner. On the grid a late frame is
        // followed by one begun at once to catch up (presents 14 ms apart after 45 ms ones at a
        // 33 ms cap), which frame generation shows as a judder.
        let begun = *LAST_BEGIN.lock().unwrap_or_else(|e| e.into_inner());
        let now = Instant::now();
        wait = begun.map_or(Duration::ZERO, |b| (b + clock_interval()).saturating_duration_since(now));
    } else if limit >= wait
        && tick > last(kind).load(Ordering::Relaxed) + 1
    {
        tick -= 1;
        wait = Duration::ZERO;
    }
    crate::framewaits::slept(wait.min(limit).as_micros() as u64);
    let hr = if wait > limit {
        pace_sleep(limit);
        TIMEOUT
    } else {
        pace_sleep(wait);
        last(kind).fetch_max(tick, Ordering::Relaxed);
        if even {
            // The begin kept on the even schedule when on time (the sleep's few hundred
            // microseconds over do not add up), moved to now when late.
            let now = Instant::now();
            let mut begun = LAST_BEGIN.lock().unwrap_or_else(|e| e.into_inner());
            let target = begun.map_or(now, |b| b + clock_interval());
            *begun = Some(if now.saturating_duration_since(target) < Duration::from_millis(2) { target } else { now });
        }
        S_OK
    };
    #[cfg(feature = "diagnostics")]
    {
        use crate::copystat::{C, add};
        add(C::PaceWaits, 1);
        add(C::PaceUs, wait.min(limit).as_micros() as u64);
    }
    if origin && hr == S_OK {
        background_hold();
    }
    // A frame begun on a time-out takes no tick: its flip still does.
    if origin && (hr == S_OK || flags & TOKEN_ON_TIMEOUT != 0) {
        // Tokens count frames (consecutive), not ticks.
        let frame = FRAME.fetch_add(1, Ordering::Relaxed) + 1;
        // The title's frame as it begins one: the origin event's new token.
        larp_tracy::frame_mark_named!("title frame (origin event)");
        crate::host::tick();
        mip_limits::frame();
        crate::stall::start();
        crate::cpusample::start();
        crate::reflex::submit_begin();
        if !token.is_null() {
            // SAFETY: checked non-null; the title passes its token.
            unsafe { token.write(frame) };
        }
    }
    #[cfg(feature = "diagnostics")]
    tracing::trace!(
        kind,
        timeout_ms,
        flags,
        hr,
        tick,
        wait_us = wait.as_micros() as u64,
        frame = current(),
        "frame wait: returned"
    );
    hr
}

/// Device method: no statistics are kept. The GDK reports unavailable records with S_FALSE.
pub(crate) extern "system" fn statistics(
    _: This,
    _token: u64,
    _kinds: u32,
    count: *mut u32,
    _out: *mut u8,
) -> HRESULT {
    if !count.is_null() {
        // SAFETY: checked non-null.
        unsafe { count.write(0) };
    }
    S_FALSE
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn missing_frame_statistics_are_unavailable_and_leave_output_untouched() {
        let mut count = 1;
        let mut out = [0xa5; 64];
        let status = statistics(std::ptr::null(), 1, 0x11100, &mut count, out.as_mut_ptr());
        assert_eq!(status, S_FALSE);
        assert_eq!(count, 0);
        assert_eq!(out, [0xa5; 64]);
    }

    #[test]
    fn live_cap_wins_over_the_previous_device_interval() {
        let seconds = Duration::from_secs(1);
        assert_eq!(selected_interval(seconds / 60, 30), seconds / 30);
        assert_eq!(selected_interval(seconds / 30, 60), seconds / 60);
        assert_eq!(selected_interval(seconds / 30, 40), seconds / 40);
        assert_eq!(selected_interval(seconds / 30, 120), seconds / 30);
        assert_eq!(selected_interval(SIXTIETH, 120), seconds / 120);
        assert_eq!(selected_interval(seconds / 30, 0), seconds / 30);
    }

    #[test]
    fn background_fps_takes_5_to_60_and_nothing_else() {
        assert_eq!(parse_background_fps(None), None);
        assert_eq!(parse_background_fps(Some("")), None);
        assert_eq!(parse_background_fps(Some("4")), None);
        assert_eq!(parse_background_fps(Some("61")), None);
        assert_eq!(parse_background_fps(Some("x")), None);
        assert_eq!(parse_background_fps(Some(" 5 ")), Some(Duration::from_millis(200)));
        assert_eq!(parse_background_fps(Some("15")).map(|d| d.as_micros()), Some(66_666));
        assert_eq!(parse_background_fps(Some("60")).map(|d| d.as_micros()), Some(16_666));
    }

    #[test]
    fn pace_sleep_handles_zero_and_short_duration() {
        pace_sleep(Duration::ZERO);
        let start = Instant::now();
        pace_sleep(Duration::from_millis(1));
        assert!(start.elapsed() >= Duration::from_micros(900));
    }
}
