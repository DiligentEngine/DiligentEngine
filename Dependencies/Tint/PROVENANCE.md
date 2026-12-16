# Tint

Tint, Dawn's WGSL compiler, validates the WGSL naga writes in the web shader cook: Chrome's WebGPU
is Dawn, the strictest frontend, so a shader tint rejects fails the cook rather than the browser.

It runs at cook time only, from the editor and the tools that cook; no player ships it. The build
copies the host's binary beside each of those executables (`DiligentWgslTools` in
`Code/Directory.Build.targets`), where the shader pack cooker looks for it.

## The binaries

- `win-x64/tint.exe`: built from vcpkg's `dawn` port, version `20260219.200501`, with
  `vcpkg install "dawn[core,tint]:x64-windows-static"` (the exe lands in
  `installed/x64-windows-static/tools/dawn/`). The static triplet gives a standalone exe.
- `linux-x86_64/tint` (ELF x86-64, BuildID 42477a9cbbe766cf2455a0ea238bee180b936bcb) and
  `mac-arm64/tint`: PROVISIONAL, prebuilt binaries from another open-source project's tools,
  stripped and with no version (`tint --version` is not supported on them).

Any replacement must have the WGSL reader enabled: tint is used to parse naga's output, and a build
without the reader reports "Tint not built with the WGSL reader enabled" and fails every web cook.
Check a new binary with `tint --format wgsl <some.wgsl>`. The Linux and macOS binaries should be
replaced by a pinned build from Dawn's source (its `tint_cmd` target), so the validator has a
known version; the uniformity rule it enforces is stable across versions, so these still catch
what matters.

## Licence

Tint is part of Dawn, under the BSD 3-Clause licence. `LICENSE` is Dawn's, from its main branch on
2026-10-31, since the Linux and macOS binaries carry no version to match a tag to. The editor
carries the binary, so Tint is in `THIRD-PARTY-NOTICES.txt`.
