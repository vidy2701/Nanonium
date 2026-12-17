//! Experimental single-plane AMD HDR HUDless replay. Never draw into the
//! title's actual targets a second time: copy the pre-UI intermediate and
//! replay the title's ACES pass into a private, correctly encoded HDR target.
use super::{HostList, State, This};
use std::cell::Cell;
use std::collections::HashMap;
use std::sync::{Arc, Mutex, OnceLock, Weak};
use windows::Win32::Graphics::Direct3D12::*;
use windows::Win32::Graphics::Dxgi::Common::{DXGI_FORMAT_R11G11B10_FLOAT, DXGI_FORMAT_R10G10B10A2_UNORM};
use windows::core::Interface;
use crate::resource::HostTexture;
use crate::barriers::{self, ACCESS_COPY_DEST, ACCESS_COPY_SOURCE, ACCESS_SHADER_RESOURCE, LAYOUT_COMMON, LAYOUT_RENDER_TARGET};

const UI: [&str; 2] = ["88f437208de70cbf", "6cf64d35bc433830"];
const ACES: [&str; 2] = ["8652ce3974dde3c4", "76cf21306691cd0c"];
const MAX_SOURCES: usize = 4;
static SOURCES: Mutex<Vec<(Weak<HostTexture>, ID3D12Resource)>> = Mutex::new(Vec::new());
static PAIRING: Mutex<Option<Pairing>> = Mutex::new(None);
#[derive(Default)]
struct Pairing { captures: HashMap<usize, u32> }
impl Pairing {
    fn capture(&mut self, source: usize) {
        let n = self.captures.entry(source).or_default();
        *n = n.saturating_add(1);
    }
    fn take(&mut self, source: usize) -> bool { self.captures.remove(&source) == Some(1) }
    fn boundary(&mut self) { self.captures.clear(); }
}
enum Event { Capture(usize), Replay(usize, u64) }
#[derive(Default)]
pub(crate) struct List(Mutex<Vec<Event>>);
impl List {
    fn push(&self, event: Event) { self.0.lock().unwrap_or_else(|e| e.into_inner()).push(event); }
    pub(crate) fn reset(&self) {
        for event in self.0.lock().unwrap_or_else(|e| e.into_inner()).drain(..) {
            if let Event::Replay(_, id) = event { crate::hudless::discard_hdr(id); }
        }
    }
    pub(crate) fn submitted(&self, queue: usize) {
        let mut events = self.0.lock().unwrap_or_else(|e| e.into_inner());
        if events.is_empty() { return; }
        let mut state = PAIRING.lock().unwrap_or_else(|e| e.into_inner());
        let state = state.get_or_insert_with(Default::default);
        for event in events.drain(..) {
            match event {
                Event::Capture(source) if queue == crate::queues::GRAPHICS => state.capture(source),
                Event::Capture(_) => (),
                Event::Replay(source, id) => {
                    if queue == crate::queues::GRAPHICS && state.take(source) {
                        crate::hudless::submitted(id);
                        static SAID: OnceLock<()> = OnceLock::new();
                        SAID.get_or_init(|| { tracing::info!("HUD V4: pre-UI capture and ACES replay paired on graphics queue"); });
                    } else { crate::hudless::discard_hdr(id); }
                }
            }
        }
    }
}
pub(crate) fn boundary() {
    if let Some(state) = PAIRING.lock().unwrap_or_else(|e| e.into_inner()).as_mut() { state.boundary(); }
}

#[inline]
pub(super) fn enabled() -> bool {
    static ON: OnceLock<bool> = OnceLock::new();
    *ON.get_or_init(|| std::env::var("LARP_HDR_HUDLESS_V4").is_ok_and(|v| v == "1"))
        && crate::hdr::hdr_active() && crate::dlssfg::running() == Some(crate::dlssfg::Generator::Fsr)
        && crate::hudless::wanted()
}
fn matches(p: &crate::pipeline::host::HostPipeline, hashes: [&str; 2]) -> bool {
    !p.compute && !p.mesh && hashes.iter().all(|h| p.stages.iter().any(|s| s.shader.hash == *h))
}
fn full(t: &ID3D12Resource, format: i32) -> bool {
    let d = unsafe { t.GetDesc() };
    d.Width >= 1280 && d.Height >= 720 && d.Format.0 == format
        && d.Dimension == D3D12_RESOURCE_DIMENSION_TEXTURE2D
        && d.DepthOrArraySize == 1 && d.MipLevels == 1 && d.SampleDesc.Count == 1
}
fn target(s: &State, format: i32) -> Option<Arc<HostTexture>> {
    if s.depth != 0 || s.target_views.len() != 1 || s.targets.len() != 1
        || s.target_views[0].resource as usize != s.targets[0] { return None; }
    let rt = crate::resource::host_copy_made(s.target_views[0].resource)?;
    full(&rt.texture, format).then_some(rt)
}
fn scratch(source: &Arc<HostTexture>, create: bool) -> Option<ID3D12Resource> {
    let mut entries = SOURCES.lock().unwrap_or_else(|e| e.into_inner());
    entries.retain(|(key, _)| key.strong_count() != 0);
    if let Some((_, tex)) = entries.iter().find(|(key, _)| key.ptr_eq(&Arc::downgrade(source))) {
        return Some(tex.clone());
    }
    if !create || entries.len() >= MAX_SOURCES { return None; }
    let mut desc = unsafe { source.texture.GetDesc() };
    desc.Flags = D3D12_RESOURCE_FLAG_NONE;
    desc.Alignment = 0;
    let tex = crate::dlssfg::texture(&desc, D3D12_RESOURCE_STATE_COMMON)?;
    entries.push((Arc::downgrade(source), tex.clone()));
    Some(tex)
}
pub(super) fn capture(s: &State, list: &HostList) {
    let Some(p) = crate::pipeline::host_pipeline(s.pipeline as This) else { return };
    if !matches(p, UI) { return; }
    let Some(rt) = target(s, DXGI_FORMAT_R11G11B10_FLOAT.0) else { return };
    let Some(copy) = scratch(&rt, true) else { return };
    // This target is already bound for a draw, as in postfx::record.
    let [to, back] = barriers::around(&rt.texture, barriers::WHOLE, LAYOUT_RENDER_TARGET, ACCESS_COPY_SOURCE);
    let [dst, rest] = barriers::around(&copy, barriers::WHOLE, LAYOUT_COMMON, ACCESS_COPY_DEST);
    barriers::record_textures(&list.list, &[to, dst]);
    unsafe { list.list.CopyResource(&copy, &rt.texture) };
    barriers::record_textures(&list.list, &[back, rest]);
    list.keep(&copy);
    list.hud_v4.push(Event::Capture(rt.texture.as_raw() as usize));
}

// A private copy of the translated pixel shader's table, replacing just the
// observed scene SRV (table 0, dword 16). The title table and cached list are
// never changed. Scope to the exact translated shader and recording thread.
thread_local! { static OVERRIDE: Cell<Option<(usize, u32, bool)>> = const { Cell::new(None) }; }
pub(super) fn replacement(t: &crate::pipeline::Translated, slot: u8, len: usize) -> Option<u32> {
    OVERRIDE.with(|o| o.get().filter(|(ptr, _, _)| *ptr == std::ptr::from_ref(t) as usize && slot == 0 && len > 2).map(|(_, index, _)| index))
}
pub(super) fn replaced(t: &crate::pipeline::Translated) {
    OVERRIDE.with(|o| {
        if let Some((ptr, index, _)) = o.get() && ptr == std::ptr::from_ref(t) as usize {
            o.set(Some((ptr, index, true)));
        }
    });
}
struct ClearOverride;
impl Drop for ClearOverride { fn drop(&mut self) { OVERRIDE.with(|o| o.set(None)); } }
pub(super) fn replay(s: &mut State, list: &HostList, first: u32, first_instance: u32) {
    let Some(p) = crate::pipeline::host_pipeline(s.pipeline as This) else { return };
    if !matches(p, ACES) { return; }
    let Some(rt) = target(s, DXGI_FORMAT_R10G10B10A2_UNORM.0) else { return };
    let rt_desc = unsafe { rt.texture.GetDesc() };
    let [sc] = s.scissors.as_slice() else { return };
    let [vp] = s.viewports.as_slice() else { return };
    if sc.left != 0 || sc.top != 0 || sc.right as u64 != rt_desc.Width || sc.bottom as u32 != rt_desc.Height
        || vp.TopLeftX != 0.0 || vp.TopLeftY != 0.0 || vp.Width != rt_desc.Width as f32 || vp.Height != rt_desc.Height as f32 { return; }
    let Some(source) = s.table_texture(false, 0, 2).and_then(|r| crate::resource::host_copy_made(r as This)) else { return };
    let src_desc = unsafe { source.texture.GetDesc() };
    if !full(&source.texture, DXGI_FORMAT_R11G11B10_FLOAT.0)
        || src_desc.Width != rt_desc.Width || src_desc.Height != rt_desc.Height { return; }
    let Some(copy) = scratch(&source, false) else { return };
    let Some(stage) = p.stages.iter().find(|st| st.shader.stage == "pixel") else { return };
    let t = stage.translated();
    if !t.used.iter().any(|u| u.root == larp_shader::RootType::Table && u.kind == larp_shader::ResourceType::Srv && u.slot == 0 && u.table_offset_dwords == 16) { return; }
    // AMD host only, exact resource/PSO/viewport match.
    let Some(host) = crate::host::host().filter(|h| h.is_amd()) else { return };
    let heap = if s.heaps[0] != 0 { crate::descriptor::heap(s.heaps[0] as This) } else { return };
    let Some(h) = heap.host() else { return };
    let Some(index) = s.single(std::ptr::from_ref(heap) as usize, h) else { return };
    unsafe { host.device.CreateShaderResourceView(&copy, None, h.cpu(index)); }
    list.keep(&copy);
    OVERRIDE.with(|o| o.set(Some((std::ptr::from_ref(t) as usize, index, false))));
    let guard = ClearOverride;
    let ready = s.bind(list, p, false);
    let applied = OVERRIDE.with(|o| o.get().is_some_and(|(_, _, yes)| yes));
    drop(guard);
    if !ready || !applied { s.after_foreign(list); return; }
    let Some((id, output)) = crate::hudless::reserve_hdr(&rt.texture) else { s.after_foreign(list); return };
    let [read, rest] = barriers::around(&copy, barriers::WHOLE, LAYOUT_COMMON, ACCESS_SHADER_RESOURCE);
    barriers::record_textures(&list.list, &[read]);
    let to = crate::host::transition(&output, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE, D3D12_RESOURCE_STATE_RENDER_TARGET);
    let back = crate::host::transition(&output, D3D12_RESOURCE_STATE_RENDER_TARGET, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
    let rtv = host.rtv(0, Some(&output), s.target_views[0].desc().as_ref());
    unsafe {
        list.list.ResourceBarrier(&[to]);
        list.list.OMSetRenderTargets(1, Some(&rtv), false, None);
        crate::query::outside(list, || list.list.DrawInstanced(3, 1, first, first_instance));
        list.list.ResourceBarrier(&[back]);
    }
    barriers::record_textures(&list.list, &[rest]);
    list.keep(&output);
    // Even an unpaired submitted replay owns its output until this list is recycled.
    if let Some(lease) = crate::hudless::lease(&output) { list.hold(Box::new(lease)); }
    list.hud_v4.push(Event::Replay(source.texture.as_raw() as usize, id));
    s.after_foreign(list);
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test] fn hud_v4_pairing_requires_one_same_source() {
        let mut p = Pairing::default();
        p.capture(7); assert!(!p.take(8)); assert!(p.take(7)); assert!(!p.take(7));
        p.capture(7); p.capture(7); assert!(!p.take(7));
        p.capture(7); p.boundary(); assert!(!p.take(7));
    }
}
