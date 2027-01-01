# zstd-Net

C# bindings for [Zstandard](https://github.com/facebook/zstd) 1.6.0: one-shot compression and
decompression over reusable contexts, for the engine's pak archives (`Diligent.Vfs.Pak`).

- **License:** BSD, chosen of zstd's BSD OR GPL-2.0: see `zstd/LICENSE`. What is vendored
  (release 1.6.0, the archive's SHA-256
  `2ba599ae2a257976278e7e71e998433a387bfd18aa7b78678229fd5d84f5e9b8`), and how to update it, is
  `zstd/README.vendored.md`.

## No wrapper

zstd's interface is plain C over opaque contexts, so `src/Zstd.cs` binds it directly. The surface
grows with what the engine needs; PROVENANCE.md lists it.

## Building the native library

The editor and the tests load `dist/Release-Linux64/libzstd-c.so`, which `../build-shared.sh
zstd-Net` builds. The players link an archive:

```
./build-native.sh wasm
./build-native.sh android
```

Each drops `libzstd-c.a` in `dist/Release-wasm32` or `dist/Release-Android64`. On Windows,
`build-native.ps1` builds `zstd-c.lib`, and `../build-shared.ps1 zstd-Net` the DLL.
