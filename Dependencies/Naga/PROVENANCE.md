# naga-cli

naga-cli translates SPIR-V to WGSL in the web shader cook (`Diligent.Shaders`'s `WgslTranslator`).
It is matched to the WebGPU runtime the engine binds: wgpu-native v29 bundles naga 29.0.x, the WGSL
validator the native WebGPU backend links, so naga-cli on the 29.0 line emits WGSL that round-trips
through the engine's own runtime.

It runs at cook time only, from the editor and the tools that cook; no player ships it. The build
copies the host's binary beside each of those executables (`DiligentWgslTools` in
`Code/Directory.Build.targets`), where the shader pack cooker looks for it. Nobody installs Rust:
the binaries are prebuilt and checked in.

## The binaries

- `linux-x86_64/naga`: naga-cli 29.0.4, stripped, a static-pie musl build with no runtime library
  dependencies, so it runs on any distribution. Built with
  `rustup target add x86_64-unknown-linux-musl` and
  `cargo install naga-cli --version 29.0.4 --locked --target x86_64-unknown-linux-musl`
  (the musl toolchain, such as apt's `musl-tools`).
- `win-x64/naga.exe`: naga-cli 29.0.4, built with `cargo install naga-cli --version 29.0.4 --locked`
  (rustc 1.82 or later).
- No macOS build yet: build one on that host with the same command, kept on the 29.0 line.

`VERSION` holds the version.

## Licence

naga is dual licensed MIT OR Apache-2.0. `LICENSE.MIT` and `LICENSE.APACHE` are the files of the
wgpu repository's `v29.0.4` tag, where naga 29.0.4 lives. The editor carries the binary, so naga is
in `THIRD-PARTY-NOTICES.txt`.
