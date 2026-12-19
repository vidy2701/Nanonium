export XWIN=/opt/xwin
export CC_x86_64_pc_windows_msvc=clang-cl-18
export CXX_x86_64_pc_windows_msvc=clang-cl-18
export AR_x86_64_pc_windows_msvc=llvm-lib-18
export CARGO_TARGET_X86_64_PC_WINDOWS_MSVC_LINKER=lld-link
export CFLAGS_x86_64_pc_windows_msvc="--target=x86_64-pc-windows-msvc -Wno-unused-command-line-argument -fuse-ld=lld-link -D_ALLOW_COMPILER_AND_STL_VERSION_MISMATCH /imsvc$XWIN/crt/include /imsvc$XWIN/sdk/include/ucrt /imsvc$XWIN/sdk/include/um /imsvc$XWIN/sdk/include/shared"
export CXXFLAGS_x86_64_pc_windows_msvc="$CFLAGS_x86_64_pc_windows_msvc"
export RUSTFLAGS="-C target-cpu=x86-64-v3 -Lnative=$XWIN/crt/lib/x86_64 -Lnative=$XWIN/sdk/lib/um/x86_64 -Lnative=$XWIN/sdk/lib/ucrt/x86_64"
export DXC=/opt/dxc/bin/dxc
export LD_LIBRARY_PATH=/opt/dxc/lib:$LD_LIBRARY_PATH
export LARP_BUILD="Nanonium 1.1"
