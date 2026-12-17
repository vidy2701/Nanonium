//! `LARP_D3D12_BACKGROUND_OFF=1` (Nanonium; off by default so the v4 baseline
//! is unchanged): the D3D12 runtime's background processing (the driver
//! compiling shaders again on its "D3D Background Thread"s for minutes after
//! pipelines were made or loaded) is switched off for the run with
//! `ID3D12Device6::SetBackgroundProcessingMode`. Ported from DropItLikeItsHot
//! 1.3 `background.rs` (GPL-3.0-or-later), itself from dsvk/bandaid and
//! Darner's `DARNER_D3D12_BACKGROUND`.

use windows::Win32::Graphics::Direct3D12::{
    D3D12_BACKGROUND_PROCESSING_MODE_DISABLE_BACKGROUND_WORK, D3D12_MEASUREMENTS_ACTION_KEEP_ALL, ID3D12Device,
    ID3D12Device6,
};
use windows::core::Interface;

/// Called once the host device is made.
pub(crate) fn at_device(device: &ID3D12Device) {
    if !larp_core::switch::on("LARP_D3D12_BACKGROUND_OFF") {
        return;
    }
    let Ok(device6) = device.cast::<ID3D12Device6>() else {
        tracing::warn!("LARP_D3D12_BACKGROUND_OFF: the device has no ID3D12Device6; background work left as it is");
        return;
    };
    // SAFETY: a plain device setting; no event or out value.
    let set = unsafe {
        device6.SetBackgroundProcessingMode(
            D3D12_BACKGROUND_PROCESSING_MODE_DISABLE_BACKGROUND_WORK,
            D3D12_MEASUREMENTS_ACTION_KEEP_ALL,
            None,
            None,
        )
    };
    tracing::info!(ok = set.is_ok(), "the runtime's background shader work is switched off (LARP_D3D12_BACKGROUND_OFF=1)");
}
