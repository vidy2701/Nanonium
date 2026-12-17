#!/usr/bin/env bash
# One-time toolchain setup for a fresh Claude workspace (Linux) to cross-build larp.exe for Windows.
set -e
sudo apt-get update -qq && sudo apt-get install -y -qq clang-18 clang-tools-18 lld-18 llvm-18
command -v lld-link >/dev/null || sudo ln -sf /usr/bin/lld-link-18 /usr/bin/lld-link
rustup toolchain install 1.98.1 --profile minimal --target x86_64-pc-windows-msvc
cargo install xwin --version 0.10.0 --locked
xwin --accept-license splat --output /opt/xwin        # Windows SDK + CRT headers/libs
mkdir -p /opt/dxc && cd /opt/dxc
curl -L -o dxc.tgz https://github.com/microsoft/DirectXShaderCompiler/releases/download/v1.8.2505/linux_dxc_2025_05_24.x86_64.tar.gz
tar xzf dxc.tgz
echo "Done. Then: source tools/nanonium/xenv.sh && cargo build --release -p larp --target x86_64-pc-windows-msvc"
