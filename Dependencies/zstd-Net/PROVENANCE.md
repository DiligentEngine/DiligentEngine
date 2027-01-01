# zstd.Net

What this binds, where it came from, and what it deliberately leaves out.

| | |
|---|---|
| upstream | [Zstandard](https://github.com/facebook/zstd) v1.6.0 |
| licence | BSD, chosen of BSD OR GPL-2.0; the text beside the sources in `zstd/LICENSE` |
| native half | HERE. `zstd-c/` builds `zstd-c` from the vendored C sources for every target, and this binding loads that library. |

## The surface

Only what a pak reaches: it compresses and decompresses each entry's blocks whole, in memory.

- `ZSTD_versionNumber`, `ZSTD_minCLevel`, `ZSTD_maxCLevel`
- `ZSTD_compressBound`, `ZSTD_isError`, `ZSTD_getErrorName`
- `ZSTD_createCCtx`, `ZSTD_freeCCtx`, `ZSTD_compressCCtx`
- `ZSTD_createDCtx`, `ZSTD_freeDCtx`, `ZSTD_decompressDCtx`

Not bound: streaming, dictionaries (and the dictionary builder, not vendored), advanced
parameters, and the multithreaded compressor (not built). Each is a few declarations away when
something wants it.

## size_t is nuint

Every size zstd takes or returns is `size_t`, pointer sized on every target, so `nuint` is its
exact counterpart. An error is a size_t too: `ZSTD_isError` tells them apart, and it returns C's
`unsigned`, bound as `uint`.

## Hidden symbols in an archive, exported from a shared library

Linked STATIC into a player, the library's symbols are hidden, so another zstd in the process (a
graphics driver's, a browser runtime's) is never bound in place of it. The shared library the
editor loads must export its symbols to be called at all; a library loaded on its own cannot be
confused with another copy.
