# zlib.Net

What this binds, where it came from, and what it deliberately leaves out.

| | |
|---|---|
| upstream | [zlib](https://github.com/madler/zlib) v1.3.2, <https://zlib.net> |
| licence | zlib, the text beside the sources in `zlib/LICENSE` |
| native half | HERE, moved in when the Beef binding was deleted. `build-native.sh` builds `zlib-c` from the same C sources for every target, and this binding loads that library. |
| translated from | `zlib-Beef/src/zlib.bf`, in git history, declaration for declaration |

## The surface

Only what the engine reaches: raw inflate and CRC-32. That is what a zip archive needs, which is
the one consumer (`Diligent.Zip`).

- `z_zlibVersion`
- `z_inflateInit2_`, `z_inflate`, `z_inflateEnd`, and the `z_inflateInit2` macro zlib.h writes
- `z_crc32`
- `ZStream`, and the constants those five use

Not bound: deflate (nothing compresses yet), gzip files, the `gz*` file API, dictionaries, and
`inflateBack`. Each is a few declarations away when something wants it.

## Z_PREFIX

The library is built with `Z_PREFIX`, so every exported symbol is `z_` prefixed. That is not
decoration: a native library loaded beside the engine may carry a zlib of its own, and without the
prefix the dynamic loader can bind the engine's calls to that copy. The entry point names here are
the prefixed ones, which is why they read `z_crc32` rather than `crc32`.

## uLong is not a pointer, and CULong is not nuint

zlib's `uLong` is C's `unsigned long`: **32 bits on Windows and wasm, 64 bits on Linux64**. It
appears in `ZStream` four times and in `z_crc32`'s signature, so getting it wrong moves every
field after it.

The Beef said `c_ulong`. The counterpart here is `System.Runtime.InteropServices.CULong`, which
is the right answer for a reason worth writing down: its `Value` property is typed `nuint`, which
invites the assumption that it is pointer sized, and it is not. Measured on this machine
(Windows x64):

```
sizeof(CULong) = 4
sizeof(nuint)  = 8
```

So one `ZStream` declaration has the correct layout on every target with nothing conditionally
compiled, which a hand-rolled `uint` or `nuint` field could not manage. `ZStreamLayoutIsZlibs` in
the suite pins the size against the figures above so a future change to either cannot pass
quietly.

## inflateInit2 is a macro

`inflateInit2` does not exist in the library; zlib.h defines it over `inflateInit2_`, passing the
version string and `sizeof(z_stream)`. Both trees reimplement that macro rather than exporting a
shim, and the version is passed as a UTF-8 literal (`"1.3.2"u8`) because zlib only compares it,
so nothing needs marshalling or pinning.
