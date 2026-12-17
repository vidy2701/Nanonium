//! Opt-in offline LLVM DXIL mid-end optimization via `dxcompiler.dll`'s
//! `IDxcOptimizer` (`LARP_DXC_OPT=1`).
//!
//! Runs once per shader during translation / prewarm (0 ms runtime cost),
//! applying LLVM's `early-cse`, `instcombine`, `simplifycfg`, `licm`, `gvn`,
//! `adce`, `dce`, `dse` passes on top of `bitcode::opt`.
//!
//! `dxcompiler.dll` is looked for at `LARP_DXCOMPILER`, next to the running
//! executable, in the newest Windows 10 SDK `bin\<version>\x64\dxcompiler.dll`,
//! or on the standard DLL search path. If unavailable or if an individual
//! module fails, the caller keeps the unoptimized bitcode.

use std::sync::OnceLock;

/// Minimum bitcode size in bytes to optimize (`None`: disabled).
pub(crate) fn min_bytes() -> Option<usize> {
    static MIN: OnceLock<Option<usize>> = OnceLock::new();
    *MIN.get_or_init(|| parse_switch(std::env::var("LARP_DXC_OPT").ok().as_deref()))
}

fn parse_switch(value: Option<&str>) -> Option<usize> {
    let v = value?.trim().to_ascii_lowercase();
    match v.as_str() {
        "" | "0" | "off" | "false" | "no" => None,
        "1" | "on" | "true" | "yes" | "all" => Some(0),
        _ => v.parse::<usize>().ok().map(|kb| kb.saturating_mul(1024)),
    }
}

/// Optimizes raw DXIL LLVM bitcode in-process via `dxcompiler.dll` when
/// `LARP_DXC_OPT` is enabled and `bitcode.len() >= min_bytes`.
pub(crate) fn optimize_if_enabled(bitcode: &[u8]) -> Option<Vec<u8>> {
    let min = min_bytes()?;
    if bitcode.len() < min {
        return None;
    }
    optimize_bitcode(bitcode)
}

#[cfg(not(windows))]
pub(crate) fn optimize_bitcode(_bitcode: &[u8]) -> Option<Vec<u8>> {
    None
}

#[cfg(windows)]
pub(crate) fn optimize_bitcode(bitcode: &[u8]) -> Option<Vec<u8>> {
    win::optimize(bitcode)
}

#[cfg(windows)]
mod win {
    use std::cell::RefCell;
    use std::ffi::c_void;
    use std::path::PathBuf;
    use std::sync::OnceLock;

    use windows_sys::Win32::System::LibraryLoader::{GetProcAddress, LoadLibraryW};

    type Hresult = i32;
    type Object = *mut *const usize;

    #[repr(C)]
    struct Guid(u32, u16, u16, [u8; 8]);

    const CLSID_DXC_LIBRARY: Guid = Guid(
        0x6245_d6af,
        0x66e0,
        0x48fd,
        [0x80, 0xb4, 0x4d, 0x27, 0x17, 0x96, 0x74, 0x8c],
    );
    const IID_IDXC_LIBRARY: Guid = Guid(
        0xe520_4dc7,
        0xd18c,
        0x4c3c,
        [0xbd, 0xfb, 0x85, 0x16, 0x73, 0x98, 0x0f, 0xe7],
    );
    const CLSID_DXC_OPTIMIZER: Guid = Guid(
        0xae2c_d79f,
        0xcc22,
        0x453f,
        [0x9b, 0x6b, 0xb1, 0x24, 0xe7, 0xa5, 0x20, 0x4c],
    );
    const IID_IDXC_OPTIMIZER: Guid = Guid(
        0x2574_0e2e,
        0x9cba,
        0x401b,
        [0x91, 0x19, 0x4f, 0xb4, 0x2f, 0x39, 0xf2, 0x70],
    );

    type CreateInstance =
        unsafe extern "system" fn(*const Guid, *const Guid, *mut *mut c_void) -> Hresult;

    unsafe fn method<F: Copy>(obj: Object, slot: usize) -> F {
        // SAFETY: caller names a valid COM vtable slot on `obj`.
        unsafe { std::mem::transmute_copy(&*(*obj).add(slot)) }
    }

    unsafe fn release(obj: Object) {
        if !obj.is_null() {
            // SAFETY: slot 2 of every COM interface is IUnknown::Release.
            unsafe { method::<unsafe extern "system" fn(Object) -> u32>(obj, 2)(obj) };
        }
    }

    fn default_path() -> Option<PathBuf> {
        if let Some(p) = std::env::var_os("LARP_DXCOMPILER") {
            let pb = PathBuf::from(p);
            if pb.exists() {
                return Some(pb);
            }
        }
        if let Ok(exe) = std::env::current_exe()
            && let Some(dir) = exe.parent()
        {
            let beside = dir.join("dxcompiler.dll");
            if beside.exists() {
                return Some(beside);
            }
        }
        let kits = PathBuf::from(r"C:\Program Files (x86)\Windows Kits\10\bin");
        let mut versions: Vec<PathBuf> = std::fs::read_dir(&kits)
            .ok()?
            .filter_map(Result::ok)
            .map(|e| e.path().join(r"x64\dxcompiler.dll"))
            .filter(|p| p.exists())
            .collect();
        versions.sort();
        versions.pop()
    }

    fn create_fn() -> Option<CreateInstance> {
        static FN: OnceLock<Option<CreateInstance>> = OnceLock::new();
        *FN.get_or_init(|| {
            let path = default_path();
            let wide: Vec<u16> = path
                .as_deref()
                .map_or_else(|| "dxcompiler.dll".into(), |p| p.as_os_str().to_owned())
                .to_string_lossy()
                .encode_utf16()
                .chain([0])
                .collect();
            // SAFETY: Win32 DLL load and DxcCreateInstance symbol lookup.
            unsafe {
                let module = LoadLibraryW(wide.as_ptr());
                if module.is_null() {
                    return None;
                }
                let sym = GetProcAddress(module, c"DxcCreateInstance".as_ptr().cast())?;
                Some(std::mem::transmute::<_, CreateInstance>(sym))
            }
        })
    }

    /// Pre-encoded UTF-16 option strings for `IDxcOptimizer::RunOptimizer`.
    struct PassOpts {
        _storage: Vec<Vec<u16>>,
        ptrs: Vec<*const u16>,
    }

    // SAFETY: `ptrs` point into `_storage`, never mutated after construction.
    unsafe impl Send for PassOpts {}
    unsafe impl Sync for PassOpts {}

    fn pass_opts() -> &'static PassOpts {
        static OPTS: OnceLock<PassOpts> = OnceLock::new();
        OPTS.get_or_init(|| {
            let names = [
                "-hlsl-passes-resume",
                "-early-cse",
                "-instcombine",
                "-simplifycfg",
                "-licm",
                "-gvn",
                "-instcombine",
                "-simplifycfg",
                "-adce",
                "-dce",
                "-dse",
                "-hlsl-dxil-cleanup-addrspacecast",
            ];
            let storage: Vec<Vec<u16>> = names
                .iter()
                .map(|s| s.encode_utf16().chain([0]).collect())
                .collect();
            let ptrs: Vec<*const u16> = storage.iter().map(|v| v.as_ptr()).collect();
            PassOpts {
                _storage: storage,
                ptrs,
            }
        })
    }

    struct ThreadDxc {
        library: Object,
        optimizer: Object,
    }

    impl Drop for ThreadDxc {
        fn drop(&mut self) {
            // SAFETY: releasing owned COM interfaces.
            unsafe {
                release(self.optimizer);
                release(self.library);
            }
        }
    }

    thread_local! {
        static THREAD_DXC: RefCell<Option<Option<ThreadDxc>>> = const { RefCell::new(None) };
    }

    fn init_thread() -> Option<ThreadDxc> {
        let create = create_fn()?;
        // SAFETY: creating thread-local IDxcLibrary and IDxcOptimizer instances.
        unsafe {
            let mut lib: *mut c_void = std::ptr::null_mut();
            if create(&CLSID_DXC_LIBRARY, &IID_IDXC_LIBRARY, &mut lib) < 0 || lib.is_null() {
                return None;
            }
            let mut opt: *mut c_void = std::ptr::null_mut();
            if create(&CLSID_DXC_OPTIMIZER, &IID_IDXC_OPTIMIZER, &mut opt) < 0 || opt.is_null() {
                release(lib.cast());
                return None;
            }
            Some(ThreadDxc {
                library: lib.cast(),
                optimizer: opt.cast(),
            })
        }
    }

    pub(super) fn optimize(bitcode: &[u8]) -> Option<Vec<u8>> {
        if bitcode.len() < 4 || &bitcode[..4] != b"BC\xc0\xde" {
            return None;
        }
        let len = u32::try_from(bitcode.len()).ok()?;
        let opts = pass_opts();
        THREAD_DXC.with(|cell| {
            let mut slot = cell.borrow_mut();
            let dxc = slot.get_or_insert_with(init_thread).as_ref()?;
            // SAFETY: valid COM calls on thread-local IDxcLibrary & IDxcOptimizer:
            // - IDxcLibrary::CreateBlobWithEncodingOnHeapCopy is vtable slot 7
            // - IDxcOptimizer::RunOptimizer is vtable slot 5
            // - IDxcBlob::GetBufferPointer is slot 3, GetBufferSize is slot 4
            unsafe {
                let create_blob: unsafe extern "system" fn(
                    Object,
                    *const c_void,
                    u32,
                    u32,
                    *mut Object,
                ) -> Hresult = method(dxc.library, 7);
                let mut in_blob: Object = std::ptr::null_mut();
                if create_blob(
                    dxc.library,
                    bitcode.as_ptr().cast(),
                    len,
                    0,
                    &mut in_blob,
                ) < 0
                    || in_blob.is_null()
                {
                    return None;
                }

                let run_opt: unsafe extern "system" fn(
                    Object,
                    Object,
                    *const *const u16,
                    u32,
                    *mut Object,
                    *mut Object,
                ) -> Hresult = method(dxc.optimizer, 5);
                let mut out_mod: Object = std::ptr::null_mut();
                let mut out_txt: Object = std::ptr::null_mut();
                let hr = run_opt(
                    dxc.optimizer,
                    in_blob,
                    opts.ptrs.as_ptr(),
                    opts.ptrs.len() as u32,
                    &mut out_mod,
                    &mut out_txt,
                );
                release(in_blob);
                release(out_txt);

                if hr < 0 || out_mod.is_null() {
                    release(out_mod);
                    return None;
                }

                let get_ptr: unsafe extern "system" fn(Object) -> *const u8 = method(out_mod, 3);
                let get_len: unsafe extern "system" fn(Object) -> usize = method(out_mod, 4);
                let ptr = get_ptr(out_mod);
                let out_len = get_len(out_mod);
                let out = if !ptr.is_null() && out_len >= 4 {
                    let mut v = std::slice::from_raw_parts(ptr, out_len).to_vec();
                    // DXIL container requires 4-byte-aligned bitcode payload.
                    while !v.len().is_multiple_of(4) {
                        v.push(0);
                    }
                    Some(v)
                } else {
                    None
                };
                release(out_mod);
                out
            }
        })
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn parse_switch_handles_bool_and_kb_thresholds() {
        assert_eq!(parse_switch(None), None);
        assert_eq!(parse_switch(Some("")), None);
        assert_eq!(parse_switch(Some("0")), None);
        assert_eq!(parse_switch(Some("off")), None);
        assert_eq!(parse_switch(Some("1")), Some(0));
        assert_eq!(parse_switch(Some("true")), Some(0));
        assert_eq!(parse_switch(Some("64")), Some(65536));
    }
}
