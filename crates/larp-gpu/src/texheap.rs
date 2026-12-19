//! Host textures for the textures the title places, cut from heaps that
//! stay.
//!
//! A committed texture is an allocation of the graphics kernel's on
//! Microsoft's runtime, and the title places textures by the thousand a
//! second while it streams: a capture of a drive had 171,774 of them in
//! 150 s at 0.31 ms each on the title's render thread, 72% of the time of
//! its long frames. A texture placed in a heap that
//! is there already asks the kernel for nothing.
//!
//! The heaps and their pieces are D3D12 Memory Allocator's (`d3d12ma/`,
//! built by `build.rs`), behind the functions here: heaps of [`BLOCK`]
//! bytes in two pools of the layer's, by what they may hold
//! (`d3d12ma/shim.cpp` has why the pools are the layer's and their heaps of
//! one size), and a piece taken back when the host destroys the texture
//! placed in it (the piece is the texture's private data).
//!
//! Whether a heap may be made for a texture is the budget's word
//! (`crate::cardmem::may_grow`): while the card's use with one more heap is
//! at or under the target, it may; from there a texture takes free space of
//! the heaps there are, which `crate::mips` holds free by dropping kept
//! textures. A texture that finds no room there has a heap made all the
//! same, counted: it is one the title shows. A texture larger than a heap
//! has a heap of its own, counted.
//!
//! A heap that empties is kept, up to a count (`keep_spares`, which
//! `crate::cardmem` sets by the card's room, `crate::cardmem::spare_blocks`),
//! and goes back to the driver only past it. A heap given back the moment
//! its last texture went was followed, seconds later, by a read of the
//! title's inside the range given back and a device removal; the title on
//! the console cuts its textures from ranges it owns, where a late read of
//! a texture gone finds old data and never faults. Kept heaps are counted
//! with the budget's line.
//!
//! A texture that takes 128 KiB or less at the default 64 KiB is placed
//! on 4 KiB instead where the host allows it and it then takes less
//! (`d3d12ma/shim.cpp` `on_4k`): the title streams tens of thousands of
//! textures smaller than 64 KiB, and at the default each takes that. They
//! have heaps of their own, so that their coming and going leaves the
//! larger textures' heaps whole spaces.
//! Counted with the budget's line (`crate::cardmem`).
//!
//! The layer lets a texture go only once the submissions that name
//! it have finished, so a piece is not taken again while the card may use
//! it. A piece holds what the texture before it held: the levels a
//! placement shows are uploaded before they are read
//! (`crate::texevents`).

use std::ffi::c_void;
use std::sync::OnceLock;
use std::sync::atomic::{AtomicU64, Ordering};

use windows::Win32::Graphics::Direct3D12::{D3D12_RESOURCE_DESC, D3D12_RESOURCE_STATES, ID3D12Resource};
use windows::Win32::Graphics::Dxgi::{CreateDXGIFactory2, DXGI_CREATE_FACTORY_FLAGS, IDXGIAdapter, IDXGIFactory4};
use windows::core::{HRESULT, Interface};

unsafe extern "C" {
    // Heap compaction (from upstream #5691, via VODKA 0.6.0; `d3d12ma/shim.cpp`).
    fn larp_d3d12ma_where(heaps: *mut c_void, texture: *mut c_void, heap: *mut u64, taken: *mut u64, size: *mut u64);
    fn larp_d3d12ma_sparse(heaps: *mut c_void, most: u64, sparse: *mut u64, cap: u64, count: *mut u64, free: *mut u64);
    fn larp_d3d12ma_relocate(
        heaps: *mut c_void,
        device: *mut c_void,
        old: *mut c_void,
        state: i32,
        texture: *mut *mut c_void,
        bytes: *mut u64,
    ) -> HRESULT;
    fn larp_d3d12ma_ahead(heaps: *mut c_void, index: u64, want: u64) -> u64;
    fn larp_d3d12ma_create(device: *mut c_void, adapter: *mut c_void, block: u64, heaps: *mut *mut c_void) -> HRESULT;
    fn larp_d3d12ma_info_cache(on: i32);
    fn larp_d3d12ma_texture(
        heaps: *mut c_void,
        device: *mut c_void,
        desc: *const D3D12_RESOURCE_DESC,
        state: i32,
        grow: i32,
        texture: *mut *mut c_void,
        bytes: *mut u64,
        how: *mut u32,
        saved: *mut u64,
    ) -> HRESULT;
    fn larp_d3d12ma_bytes(heaps: *mut c_void, all: *mut u64, taken: *mut u64);
    fn larp_d3d12ma_blocks(heaps: *mut c_void, count: *mut u64, bytes: *mut u64, spare: *mut u64);
    fn larp_d3d12ma_spares(heaps: *mut c_void, count: u64);
}

/// Default top-tier heap size on 12+ GB cards (16/32/32/64/64 MiB pools).
pub(crate) const BLOCK: u64 = 64 << 20;
/// Top-tier heap size on <= 8 GiB DXGI local budget cards (8/16/16/32/32 MiB pools).
const BLOCK_LOW_VRAM: u64 = 32 << 20;
/// DXGI local budget threshold below which smaller pools are used.
/// Conservative by design: DXGI budget can sit below physical VRAM when other
/// processes share the adapter, which is exactly when tighter blocks help most.
const LOW_VRAM_BUDGET: u64 = 8 << 30;

static ACTIVE_BLOCK: OnceLock<u64> = OnceLock::new();

fn select_block_size(override_mb: Option<&str>, budget: Option<u64>) -> u64 {
    if let Some(raw) = override_mb
        && let Ok(mb) = raw.trim().parse::<u64>()
        && (8..=256).contains(&mb)
    {
        return mb << 20;
    }
    if budget.is_some_and(|b| b <= LOW_VRAM_BUDGET) {
        BLOCK_LOW_VRAM
    } else {
        BLOCK
    }
}

pub(crate) fn block_size(host: &crate::host::Host) -> u64 {
    *ACTIVE_BLOCK.get_or_init(|| {
        let env = std::env::var("LARP_TEX_BLOCK_MB").ok();
        let budget = host.video_memory().map(|[b, ..]| b);
        select_block_size(env.as_deref(), budget)
    })
}

/// The allocator and its pools (the shim's `Heaps`), kept for the run.
struct Allocator(*mut c_void);
// SAFETY: D3D12 Memory Allocator's allocator is made for use from any
// thread (its own locks).
unsafe impl Send for Allocator {}
// SAFETY: as above.
unsafe impl Sync for Allocator {}

static ALLOCATOR: OnceLock<Allocator> = OnceLock::new();

/// When the last make of [`ALLOCATOR`] failed, and how many have failed in a
/// row: makes are serialized here, and a failed one is tried again after
/// [`MAKE_REST`] instead of leaving the run without placed textures
/// (upstream #4950; dev used to keep the failure for the whole run).
static MAKING: std::sync::Mutex<Option<(std::time::Instant, u32)>> = std::sync::Mutex::new(None);
const MAKE_REST: std::time::Duration = std::time::Duration::from_secs(1);

/// Whether a make may run now, after `failed` (the last failure, if any).
fn may_make(failed: Option<std::time::Instant>, now: std::time::Instant) -> bool {
    failed.is_none_or(|at| now.saturating_duration_since(at) >= MAKE_REST)
}

/// How many empty heaps each pool keeps, as last said by [`keep_spares`];
/// the allocator takes it at its making, which may come after the first
/// word.
static SPARES: AtomicU64 = AtomicU64::new(crate::cardmem::SPARES_TIGHT as u64);

/// Whether the device's answers for a placed texture's description are kept
/// (`d3d12ma/shim.cpp`; `LARP_TEXTURE_ALLOC_INFO_CACHE=0` asks each time).
fn info_cache() -> bool {
    static ON: OnceLock<bool> = OnceLock::new();
    crate::perf_flags::env_bool(&ON, "LARP_TEXTURE_ALLOC_INFO_CACHE", "placed textures' allocation info asked once")
}

fn allocator(host: &crate::host::Host) -> Option<&'static Allocator> {
    if let Some(made) = ALLOCATOR.get() {
        return Some(made);
    }
    let mut making = MAKING.lock().unwrap_or_else(|e| e.into_inner());
    // (another thread made it while this one waited)
    if let Some(made) = ALLOCATOR.get() {
        return Some(made);
    }
    if !may_make(making.map(|(at, _)| at), std::time::Instant::now()) {
        return None;
    }
    let block = block_size(host);
    // SAFETY: plain queries and object creation; the allocator
    // holds the device and the adapter it is given.
    let made = unsafe {
        (|| -> windows::core::Result<Allocator> {
            let adapter: IDXGIAdapter = CreateDXGIFactory2::<IDXGIFactory4>(DXGI_CREATE_FACTORY_FLAGS(0))?
                .EnumAdapterByLuid(host.device.GetAdapterLuid())?;
            let mut allocator = std::ptr::null_mut();
            larp_d3d12ma_info_cache(i32::from(info_cache()));
            larp_d3d12ma_create(host.device.as_raw(), adapter.as_raw(), block, &mut allocator).ok()?;
            larp_d3d12ma_spares(allocator, SPARES.load(Ordering::Relaxed));
            Ok(Allocator(allocator))
        })()
    };
    match made {
        Ok(allocator) => {
            tracing::info!(
                "placed textures: host textures cut from D3D12 Memory Allocator's size-segregated pools \
                 (top block {} MB, med {} MB, tiny {} MB), a heap made while the card's budget allows",
                block >> 20,
                (block / 2) >> 20,
                (block / 4) >> 20
            );
            *making = None;
            Some(ALLOCATOR.get_or_init(|| allocator))
        }
        Err(e) => {
            let run = making.map_or(1, |(_, n)| n.saturating_add(1));
            *making = Some((std::time::Instant::now(), run));
            if run == 1 {
                tracing::error!(error = %e, "placed textures: no allocator for their host textures; tried again each second");
            } else {
                tracing::debug!(error = %e, run, "placed textures: the allocator's make failed again");
            }
            None
        }
    }
}

/// A host texture of `desc` (the host's layout) in `state`, placed in a
/// piece of a heap of the allocator's (module comment: whether one may be
/// made for it). `None`, said once, if the allocator or the host refuses
/// it.
#[track_caller]
pub(crate) fn texture(
    host: &crate::host::Host,
    desc: *const D3D12_RESOURCE_DESC,
    state: D3D12_RESOURCE_STATES,
) -> Option<ID3D12Resource> {
    let allocator = allocator(host)?;
    heaps_ahead();
    let mut texture = std::ptr::null_mut();
    let (mut bytes, mut how, mut saved) = (0u64, 0u32, 0u64);
    let grow = crate::cardmem::may_grow(block_size(host));
    let placing = std::time::Instant::now();
    // SAFETY: the allocator and the device are live; `desc` is a whole
    // description the caller holds; the out pointers are ours.
    let made = unsafe {
        larp_d3d12ma_texture(
            allocator.0,
            host.device.as_raw(),
            desc,
            state.0,
            grow.into(),
            &mut texture,
            &mut bytes,
            &mut how,
            &mut saved,
        )
    };
    let placed_us = placing.elapsed().as_micros() as u64;
    crate::hitch::add(crate::hitch::K::Placed, 1);
    crate::hitch::add(crate::hitch::K::PlacedUs, placed_us);
    crate::hitch::most(crate::hitch::K::PlacedMostUs, placed_us);
    if made.is_err() || texture.is_null() {
        static SAID: std::sync::Once = std::sync::Once::new();
        SAID.call_once(|| {
            tracing::error!(
                error = %windows::core::Error::from(made),
                bytes,
                "placed textures: a host texture could not be placed in a heap: none is made (said once)"
            );
        });
        return None;
    }
    match how & 3 {
        1 => crate::cardmem::add(crate::cardmem::PAST_TARGET, 1),
        2 => crate::cardmem::add(crate::cardmem::OWN_HEAP, 1),
        _ => {}
    }
    crate::cardmem::add(crate::cardmem::PLACED, 1);
    if how & 4 != 0 {
        crate::cardmem::add(crate::cardmem::PLACED_SMALL, 1);
        crate::cardmem::add(crate::cardmem::PLACED_SMALL_SAVED, saved);
    }
    crate::made::at("texture placed in a heap", bytes);
    // SAFETY: a reference the call gave us.
    Some(unsafe { ID3D12Resource::from_raw(texture) })
}

/// The bytes of the heaps on the card and, of them, those in pieces taken
/// (the allocator's own counts); `None` before the first texture. A piece
/// given back is free space of its heap, for the next texture: the heap
/// itself goes back to the system only when it is empty, so letting
/// textures go lowers the second figure and, as a rule, not the card's
/// memory in use.
pub(crate) fn bytes() -> Option<[u64; 2]> {
    let allocator = ALLOCATOR.get()?;
    let (mut heaps, mut taken) = (0u64, 0u64);
    // SAFETY: the allocator is live for the run; the out pointers are ours.
    unsafe { larp_d3d12ma_bytes(allocator.0, &mut heaps, &mut taken) };
    Some([heaps, taken])
}

/// The pools' heaps, their count and bytes, the bytes of all the
/// allocator's heaps (the rest are heaps of one texture), and how many of
/// the pools' heaps are empty and kept; `None` before the first texture. A
/// pass over the heaps: for a line, not a frame.
pub(crate) fn blocks() -> Option<[u64; 4]> {
    let allocator = ALLOCATOR.get()?;
    let (mut count, mut pooled, mut spare, mut all, mut taken) = (0u64, 0u64, 0u64, 0u64, 0u64);
    // SAFETY: the allocator is live for the run; the out pointers are ours.
    unsafe {
        larp_d3d12ma_blocks(allocator.0, &mut count, &mut pooled, &mut spare);
        larp_d3d12ma_bytes(allocator.0, &mut all, &mut taken);
    }
    Some([count, pooled, all, spare])
}

/// Nanonium 7.5: empty heaps kept ready ahead in each pool for textures that are no targets
/// (`LARP_TEXTURE_HEAPS_AHEAD`, 0-8, default 0: off), made on a worker while the card has room, so a burst of
/// textures in a new area takes heaps that are there instead of making them on the placing thread. Pools 0, 2, 3
/// and 4 (`d3d12ma/shim.cpp`); render targets (pool 1) are made rarely and stay as they were.
fn heaps_ahead() -> u64 {
    static N: OnceLock<u64> = OnceLock::new();
    *N.get_or_init(|| {
        let n = std::env::var("LARP_TEXTURE_HEAPS_AHEAD").ok().and_then(|v| v.trim().parse::<u64>().ok()).unwrap_or(0).min(8);
        tracing::info!(
            "placed textures: {n} empty heaps kept ready ahead in each texture pool while the card has room \
             (LARP_TEXTURE_HEAPS_AHEAD; 0 is off)"
        );
        if n > 0 {
            let _ = std::thread::Builder::new().name("larp-heaps-ahead".into()).spawn(move || ahead_worker(n));
        }
        n
    })
}

fn ahead_worker(n: u64) {
    let mut made_total = 0u64;
    let mut last_said = std::time::Instant::now();
    loop {
        std::thread::sleep(std::time::Duration::from_millis(200));
        let Some(allocator) = ALLOCATOR.get() else { continue };
        // Only while the card is under its target (the spares are then kept: `crate::cardmem::spare_blocks`).
        if !crate::cardmem::figures().is_some_and(|f| f.used <= f.target()) {
            continue;
        }
        for index in [2u64, 0, 3, 4] {
            // SAFETY: the allocator is live for the run.
            let before = unsafe { larp_d3d12ma_ahead(allocator.0, index, n) };
            made_total += n.saturating_sub(before);
        }
        if last_said.elapsed().as_secs() >= 30 && made_total > 0 {
            tracing::info!("placed textures: heaps made ahead in the last 30 s, up to {made_total}");
            made_total = 0;
            last_said = std::time::Instant::now();
        }
    }
}

/// Says how many empty heaps each of the pools keeps; the empty ones past
/// it go back to the driver now, and the allocator gives back no heap of
/// the pools that empties while there are no more than that. The number is
/// `crate::cardmem::spare_blocks`'s. Said once a frame, and passed on to
/// the pools only when it changes: their locks are not taken every frame.
pub(crate) fn keep_spares(count: usize) {
    if SPARES.swap(count as u64, Ordering::Relaxed) == count as u64 {
        return;
    }
    let Some(allocator) = ALLOCATOR.get() else { return };
    // SAFETY: the allocator is live for the run.
    unsafe { larp_d3d12ma_spares(allocator.0, count as u64) };
}

#[cfg(test)]
mod search_tests {
    //! The allocator's search of one heap (`BlockMetadata_TLSF::
    //! CreateAllocationRequest`), on virtual blocks: no device.
    use std::ffi::c_void;
    use std::time::{Duration, Instant};

    unsafe extern "C" {
        fn larp_d3d12ma_test_heap(pieces: u32, piece: u64) -> *mut c_void;
        fn larp_d3d12ma_test_ask(heap: *mut c_void, bytes: u64, align: u64, rounds: u32) -> u32;
        fn larp_d3d12ma_test_heap_of(sizes: *const u64, count: u32, holes: u32) -> *mut c_void;
        fn larp_d3d12ma_test_place(heap: *mut c_void, bytes: u64, align: u64, flags: u32) -> u64;
        fn larp_d3d12ma_test_heap_free(heap: *mut c_void);
    }

    /// `ALLOCATION_FLAG_STRATEGY_MIN_MEMORY` and `_MIN_TIME`.
    const MIN_MEMORY: u32 = 0x0001_0000;
    const MIN_TIME: u32 = 0x0002_0000;

    const PIECE: u64 = 64 << 10;

    /// A heap of `pieces` 64 KiB pieces with every other one free.
    struct Fragmented(*mut c_void);

    impl Fragmented {
        fn new(pieces: u32) -> Self {
            // SAFETY: a plain function of the shim's; no device is used.
            let heap = unsafe { larp_d3d12ma_test_heap(pieces, PIECE) };
            assert!(!heap.is_null());
            Self(heap)
        }

        /// How many of `rounds` requests for `bytes` the heap refuses.
        fn refused(&self, bytes: u64, rounds: u32) -> u32 {
            // SAFETY: the heap is live until drop.
            unsafe { larp_d3d12ma_test_ask(self.0, bytes, PIECE, rounds) }
        }

        /// What one refusal of two pieces' bytes takes: the least of
        /// several timed runs.
        fn refusal(&self, rounds: u32) -> Duration {
            let run = || {
                let from = Instant::now();
                assert_eq!(self.refused(2 * PIECE, rounds), rounds);
                from.elapsed() / rounds
            };
            (0..7).map(|_| run()).min().unwrap()
        }
    }

    impl Drop for Fragmented {
        fn drop(&mut self) {
            // SAFETY: made by `new`, freed once.
            unsafe { larp_d3d12ma_test_heap_free(self.0) }
        }
    }

    #[test]
    fn a_fragmented_heap_places_what_fits_and_refuses_what_does_not() {
        let heap = Fragmented::new(1024);
        assert_eq!(heap.refused(PIECE / 4, 64), 0);
        assert_eq!(heap.refused(PIECE, 64), 0);
        assert_eq!(heap.refused(PIECE + 1, 64), 64);
        assert_eq!(heap.refused(2 * PIECE, 64), 64);
        assert_eq!(heap.refused(PIECE, 64), 0, "a refusal leaves the heap as it was");
    }

    /// The search still goes on to the lists of larger pieces when the
    /// first one it finds does not fit: a 96 KiB hole at 64 KiB cannot
    /// hold 64 KiB on 256 KiB, the 128 KiB hole at 256 KiB can, and it is
    /// in a later list.
    #[test]
    fn a_piece_in_a_later_list_is_found_when_the_first_fails_alignment() {
        const K: u64 = 1 << 10;
        let sizes = [64 * K, 96 * K, 96 * K, 128 * K, 128 * K];
        // SAFETY: plain functions of the shim's; no device is used.
        let heap = Fragmented(unsafe { larp_d3d12ma_test_heap_of(sizes.as_ptr(), 5, 0b01010) });
        assert!(!heap.0.is_null());
        // SAFETY: the heap is live until drop.
        let place = |bytes, align, flags| unsafe { larp_d3d12ma_test_place(heap.0, bytes, align, flags) };
        assert_eq!(place(96 * K, 1, MIN_MEMORY), 64 * K, "the first hole is where the test means it to be");
        assert_eq!(place(128 * K, 1, MIN_MEMORY), 256 * K, "and the second");
        for (flags, name) in [(0, "default"), (MIN_TIME, "MIN_TIME"), (MIN_MEMORY, "MIN_MEMORY")] {
            assert_eq!(place(64 * K, 256 * K, flags), 256 * K, "{name}");
        }
        assert_eq!(place(64 * K, 512 * K, 0), u64::MAX, "no hole starts on 512 KiB");
    }

    /// The search gives the same answers as the released file's, so
    /// only its cost can be told apart: it must not walk every free
    /// piece of a heap to refuse. The assertion is on the ratio of two
    /// times measured here, each the least of seven runs: about 1 now,
    /// about 300 with the released file (113 us against 0.36 us).
    #[test]
    fn a_refusal_does_not_walk_the_free_pieces() {
        let (few, many) = (Fragmented::new(16), Fragmented::new(64 << 10));
        let (few, many) = (few.refusal(20_000), many.refusal(200));
        println!("a refusal by a heap of 8 free pieces {few:?}, of 32,768 free pieces {many:?}");
        assert!(many < few * 32, "8 free pieces {few:?}, 32,768 free pieces {many:?}");
    }
}

#[cfg(test)]
mod tests {
    use super::{BLOCK, BLOCK_LOW_VRAM, LOW_VRAM_BUDGET, select_block_size};

    const SMALL_MOST: u64 = 128 << 10;
    const MEDIUM_MOST: u64 = 1 << 20;
    const LARGE_MOST: u64 = 4 << 20;
    const XLARGE_MOST: u64 = 16 << 20;

    /// Mirrors `d3d12ma/shim.cpp` pool block sizing (`[med, rt, tiny, large, xlarge]`).
    fn pool_blocks(block: u64) -> [u64; 5] {
        let tiny = if block >= (16 << 20) { block / 4 } else { block };
        let med = if block >= (16 << 20) { block / 2 } else { block };
        [med, block, tiny, med, block]
    }

    /// Mirrors `d3d12ma/shim.cpp` `place()` routing (`None` = committed heap).
    fn route(size: u64, is_target: bool, on_small: bool, block: u64) -> Option<usize> {
        let committed_over = if is_target { block } else { block.min(XLARGE_MOST) };
        if size > committed_over {
            return None;
        }
        Some(if is_target {
            1
        } else if on_small {
            2
        } else if size <= MEDIUM_MOST {
            0
        } else if size <= LARGE_MOST {
            3
        } else {
            4
        })
    }

    #[test]
    fn block_size_transitions_at_8gib_dxgi_budget() {
        assert_eq!(select_block_size(None, Some(6 << 30)), BLOCK_LOW_VRAM);
        assert_eq!(select_block_size(None, Some(LOW_VRAM_BUDGET)), BLOCK_LOW_VRAM);
        assert_eq!(select_block_size(None, Some(LOW_VRAM_BUDGET + 1)), BLOCK);
        assert_eq!(select_block_size(None, Some(12 << 30)), BLOCK);
        assert_eq!(select_block_size(None, None), BLOCK);
    }

    #[test]
    fn block_size_override_validates_8_to_256_mib() {
        assert_eq!(select_block_size(Some("8"), Some(16 << 30)), 8 << 20);
        assert_eq!(select_block_size(Some("256"), Some(6 << 30)), 256 << 20);
        assert_eq!(select_block_size(Some("7"), Some(6 << 30)), BLOCK_LOW_VRAM);
        assert_eq!(select_block_size(Some("257"), Some(16 << 30)), BLOCK);
        assert_eq!(select_block_size(Some("bad"), Some(6 << 30)), BLOCK_LOW_VRAM);
    }

    #[test]
    fn pool_routing_and_block_fit_at_all_boundaries() {
        for block in [8 << 20, BLOCK_LOW_VRAM, BLOCK] {
            let blocks = pool_blocks(block);
            // 128 KiB boundary: 4 KiB-aligned small pool vs 64 KiB-aligned medium pool.
            assert_eq!(route(SMALL_MOST, false, true, block), Some(2));
            assert!(SMALL_MOST <= blocks[2]);
            assert_eq!(route(SMALL_MOST + 1, false, false, block), Some(0));
            // 1 MiB boundary: medium [0] vs large [3].
            assert_eq!(route(MEDIUM_MOST, false, false, block), Some(0));
            assert!(MEDIUM_MOST <= blocks[0]);
            assert_eq!(route(MEDIUM_MOST + 1, false, false, block), Some(3));
            // 4 MiB boundary: large [3] vs xlarge [4].
            assert_eq!(route(LARGE_MOST, false, false, block), Some(3));
            assert!(LARGE_MOST <= blocks[3]);
            assert_eq!(route(LARGE_MOST + 1, false, false, block), Some(4));
            // 16 MiB boundary (or block when block < 16 MiB): xlarge [4] vs committed.
            let non_rt_cap = block.min(XLARGE_MOST);
            assert_eq!(route(non_rt_cap, false, false, block), Some(4));
            assert!(non_rt_cap <= blocks[4]);
            assert_eq!(route(non_rt_cap + 1, false, false, block), None);
            // RT/DS targets route to pool [1] up to `block`, committed above.
            assert_eq!(route(block, true, false, block), Some(1));
            assert_eq!(route(block + 1, true, false, block), None);
        }
        assert_eq!(pool_blocks(BLOCK_LOW_VRAM), [16 << 20, 32 << 20, 8 << 20, 16 << 20, 32 << 20]);
        assert_eq!(pool_blocks(BLOCK), [32 << 20, 64 << 20, 16 << 20, 32 << 20, 64 << 20]);
    }
}

#[cfg(test)]
mod make_rest_tests {
    use super::{MAKE_REST, may_make};

    #[test]
    fn a_failed_make_rests_then_is_tried_again() {
        let t0 = std::time::Instant::now();
        assert!(may_make(None, t0));
        assert!(!may_make(Some(t0), t0));
        assert!(!may_make(Some(t0), t0 + MAKE_REST / 2));
        assert!(may_make(Some(t0), t0 + MAKE_REST));
    }
}

// ---------------------------------------------------------------------------
// Heap compaction (from upstream #5691, via VODKA 0.6.0; `crate::mips` `compact`).

/// The heap size of the pools: the block the allocator was made with, or the default before.
pub(crate) fn block() -> u64 {
    ACTIVE_BLOCK.get().copied().unwrap_or(BLOCK)
}

/// The heap `texture` was placed in, as a number (never 0); `None` for a texture with a heap of its own, or one not
/// placed here.
pub(crate) fn heap_of(texture: &ID3D12Resource) -> Option<u64> {
    let allocator = ALLOCATOR.get()?;
    let (mut heap, mut taken, mut size) = (0u64, 0u64, 0u64);
    // SAFETY: the allocator is live for the run, the texture is the caller's live reference; the out pointers are
    // ours.
    unsafe { larp_d3d12ma_where(allocator.0, texture.as_raw(), &mut heap, &mut taken, &mut size) };
    (heap != 0).then_some(heap)
}

/// The heaps of the pools for textures that are no targets that hold at most `most_milli` thousandths of their size,
/// those that hold least first (at most `cap`), and the free bytes of the other heaps of those pools.
pub(crate) fn sparse(most_milli: u64, cap: usize) -> Option<(Vec<u64>, u64)> {
    let allocator = ALLOCATOR.get()?;
    let mut heaps = vec![0u64; cap];
    let (mut count, mut free) = (0u64, 0u64);
    // SAFETY: the allocator is live for the run; `heaps` has room for `cap` numbers; the out pointers are ours.
    unsafe { larp_d3d12ma_sparse(allocator.0, most_milli, heaps.as_mut_ptr(), cap as u64, &mut count, &mut free) };
    heaps.truncate(count as usize);
    Some((heaps, free))
}

/// A texture like `old` (its description, in the copy-destination state), placed in the free space of a heap that
/// holds at least what `old`'s heap holds: no heap is made for it. `None` where there is no such room, or `old` was
/// not placed in a pool's heap. `old` is left as it is: the caller copies it into the new texture and lets it go,
/// and its heap empties with the last.
pub(crate) fn relocate(host: &crate::host::Host, old: &ID3D12Resource) -> Option<(ID3D12Resource, u64)> {
    use windows::Win32::Graphics::Direct3D12::D3D12_RESOURCE_STATE_COPY_DEST;
    let allocator = ALLOCATOR.get()?;
    let mut texture = std::ptr::null_mut();
    let mut bytes = 0u64;
    // SAFETY: the allocator, the device and `old` are live; the out pointers are ours.
    let made = unsafe {
        larp_d3d12ma_relocate(
            allocator.0,
            host.device.as_raw(),
            old.as_raw(),
            D3D12_RESOURCE_STATE_COPY_DEST.0,
            &mut texture,
            &mut bytes,
        )
    };
    if made.is_err() || texture.is_null() {
        return None;
    }
    // SAFETY: a reference the call gave us.
    Some((unsafe { ID3D12Resource::from_raw(texture) }, bytes))
}

/// Whether the pools' heaps hold enough free space for their textures to be moved together: `heaps` bytes of heaps,
/// `taken` of them in pieces. Past [`COMPACT_SLACK_BLOCKS`] heaps' worth and a quarter of the heaps, the free space
/// is stranded in heaps that hold a few textures each. With the card past its target (`card_over`) the quarter is
/// not waited for.
pub(crate) fn compaction_wanted(heaps: u64, taken: u64, block: u64, card_over: bool) -> bool {
    let free = heaps.saturating_sub(taken);
    block != 0 && free >= block * COMPACT_SLACK_BLOCKS && (card_over || free * 4 >= heaps)
}

/// [`compaction_wanted`]'s free space, in heaps.
const COMPACT_SLACK_BLOCKS: u64 = 3;

#[cfg(test)]
mod compaction_tests {
    use super::*;

    #[test]
    fn compaction_waits_for_stranded_space() {
        const B: u64 = 32 << 20;
        // Full heaps, or one heap's worth free: nothing to gain.
        assert!(!compaction_wanted(20 * B, 20 * B, B, false));
        assert!(!compaction_wanted(20 * B, 19 * B, B, false));
        // A drive on a 6 GB card: 37 heaps holding 16 heaps' worth.
        assert!(compaction_wanted(37 * B, 16 * B, B, false));
        // Three heaps free of forty: under a quarter.
        assert!(!compaction_wanted(40 * B, 37 * B, B, false));
        // No heaps, or an allocator not made.
        assert!(!compaction_wanted(0, 0, B, false));
        assert!(!compaction_wanted(10 * B, 0, 0, false));
    }

    #[test]
    fn past_the_cards_target_the_slack_alone_decides() {
        const B: u64 = 32 << 20;
        let (heaps, taken) = (31 * B, 31 * B - (182 << 20));
        assert!(!compaction_wanted(heaps, taken, B, false));
        assert!(compaction_wanted(heaps, taken, B, true));
        assert!(!compaction_wanted(40 * B, 38 * B, B, true));
        assert!(!compaction_wanted(10 * B, 0, 0, true));
    }

    unsafe extern "C" {
        fn larp_d3d12ma_fail_growths(count: i32);
    }

    /// The shim's counts of its heaps grow a map and a list, which throw where memory is short: the shim answers a
    /// failure and gives the allocator's piece back, and nothing is thrown across to Rust. A texture placed is counted
    /// in its heap, and found sparse there; a relocation into a heap no fuller is refused. On WARP.
    #[test]
    fn the_shims_heap_counts_survive_failed_growths_and_follow_the_pieces() {
        use windows::Win32::Foundation::E_OUTOFMEMORY;
        use windows::Win32::Graphics::Direct3D::D3D_FEATURE_LEVEL_11_0;
        use windows::Win32::Graphics::Direct3D12::*;
        use windows::Win32::Graphics::Dxgi::Common::{DXGI_FORMAT_R8G8B8A8_UNORM, DXGI_SAMPLE_DESC};
        use windows::Win32::Graphics::Dxgi::CreateDXGIFactory1;
        // SAFETY: plain DXGI and D3D12 calls; the shim's on a device and allocator made here, with pointers to live
        // locals.
        unsafe {
            let Ok(adapter) = CreateDXGIFactory1::<IDXGIFactory4>().and_then(|f| f.EnumWarpAdapter::<IDXGIAdapter>()) else {
                eprintln!("no WARP adapter: skipped");
                return;
            };
            let mut device: Option<ID3D12Device> = None;
            if D3D12CreateDevice(&adapter, D3D_FEATURE_LEVEL_11_0, &mut device).is_err() {
                eprintln!("no WARP device: skipped");
                return;
            }
            let device = device.expect("device");
            let mut heaps = std::ptr::null_mut();
            larp_d3d12ma_create(device.as_raw(), adapter.as_raw(), 32 << 20, &mut heaps).ok().expect("allocator");
            let desc = D3D12_RESOURCE_DESC {
                Dimension: D3D12_RESOURCE_DIMENSION_TEXTURE2D,
                Width: 256,
                Height: 256,
                DepthOrArraySize: 1,
                MipLevels: 1,
                Format: DXGI_FORMAT_R8G8B8A8_UNORM,
                SampleDesc: DXGI_SAMPLE_DESC { Count: 1, Quality: 0 },
                ..Default::default()
            };
            let place = |texture: &mut *mut c_void| {
                let (mut bytes, mut how, mut saved) = (0, 0, 0);
                larp_d3d12ma_texture(heaps, device.as_raw(), &desc, D3D12_RESOURCE_STATE_COMMON.0, 1, texture, &mut bytes, &mut how, &mut saved)
            };
            let taken = || {
                let (mut all, mut taken) = (0, 0);
                larp_d3d12ma_bytes(heaps, &mut all, &mut taken);
                taken
            };

            // The piece's count cannot grow: an answer, and the allocator's piece is given back. (256 KiB: too large
            // for the 4 KiB placement, so one try.)
            larp_d3d12ma_fail_growths(1);
            let mut texture = std::ptr::null_mut();
            assert_eq!(place(&mut texture), E_OUTOFMEMORY);
            assert!(texture.is_null());
            assert_eq!(taken(), 0, "the allocator's piece is given back");

            larp_d3d12ma_fail_growths(0);
            place(&mut texture).ok().expect("placed once memory is there");
            let texture = ID3D12Resource::from_raw(texture);
            assert!(taken() > 0);
            let (mut heap, mut held, mut size) = (0, 0, 0);
            larp_d3d12ma_where(heaps, texture.as_raw(), &mut heap, &mut held, &mut size);
            assert!(heap != 0 && held > 0 && size >= held, "counted in its heap");

            // The sparse heaps' list cannot grow: none is found, nothing is free; then the texture's heap is.
            let (mut sparse, mut count, mut free) = ([0u64; 4], 7, 7);
            larp_d3d12ma_fail_growths(1);
            larp_d3d12ma_sparse(heaps, 1000, sparse.as_mut_ptr(), 4, &mut count, &mut free);
            assert_eq!((count, free), (0, 0));
            // Once the list can grow: the texture's heap is the pool's only one, so there is no fuller heap of its
            // pool to move into and none is offered (VODKA 0.7.2's per-pool rule).
            larp_d3d12ma_sparse(heaps, 1000, sparse.as_mut_ptr(), 4, &mut count, &mut free);
            assert_eq!((count, free), (0, 0));

            // One heap only: there is no fuller one to move it into.
            let (mut moved, mut bytes) = (std::ptr::null_mut(), 0);
            assert!(larp_d3d12ma_relocate(heaps, device.as_raw(), texture.as_raw(), D3D12_RESOURCE_STATE_COPY_DEST.0, &mut moved, &mut bytes).is_err());
            assert!(moved.is_null() && bytes == 0);

            drop(texture);
            assert_eq!(taken(), 0);
        }
    }
}
