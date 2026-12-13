# astcenc.Net

| | |
|---|---|
| upstream | [astc-encoder](https://github.com/ARM-software/astc-encoder), by ARM |
| licence | Apache 2.0 (`astcenc/LICENSE.txt`) |
| native half | HERE, moved in when the Beef binding was deleted. `build-native.sh` builds `astcenc` for every target |
| translated from | `astcenc-Beef/src/astcenc.bf`, in git history, declaration for declaration |

## NO WRAPPER, unlike the others here

`astcenc.h` is already an `extern "C"` surface with plain structs, so this binds it **directly**.
That is cheaper but it moves the risk: the struct layouts below mirror the header field for field
and in order, and a version bump that changes one has to be mirrored here too. There is no shim to
absorb it.

`AstcConfig` is the one to watch, at twenty seven fields. The diagnostics-only `trace_file_path`
tail is **absent**, because the vendored build does not define `ASTCENC_DIAGNOSTICS`; if that ever
changes, the field has to be added here or the struct ends one pointer short.

## SCOPE

The `astcenc_*.cpp` core. No command line front end, no test or benchmark harness. The build is
forced onto the **scalar ISA path** so one archive serves every architecture, which a cook time
encoder can afford.

## The two shapes a caller gets wrong

- **`AstcImage.Data` is an array of slice pointers**, one per Z layer, so a flat image passes the
  *address of a single pointer* rather than the pixels. Getting it wrong is an immediate crash.
- **The codec works on whole images, not blocks.** ASTC's block layout is the codec's business, so
  `dataOut` must already be the exact block count times sixteen bytes, and a `*_reset` is required
  between two images on one context.

## What the suite pins

Eight cases. Since the risk here is layout rather than behaviour, the cheapest proof is that
`astcenc_config_init` **writes** the config: the library fills in the profile and block size that
were passed, so reading them back out of the right offsets shows the struct lines up. A shifted
struct puts the block size where a tuning float lives, and the encode then fails or produces
nothing.

- config init writes back the profile, the block size, and tuning fields that are not nought;
- the profile argument reaches the library, LDR and sRGB being different;
- the error codes are the ones the enum names, checked by producing three of them: a 3x3 footprint
  is `BadBlockSize`, a quality above exhaustive is `BadQuality`, an undefined flag is `BadFlags`;
- every error code has its own name, read from the library rather than restated;
- a flat image round trips through encode and decode within a few levels, which is the one case a
  lossy codec must get nearly exactly;
- one context encodes two images with a reset between, and red and blue do not come out the same
  bytes, which is what shows the reset worked;
- a decode only context refuses to encode with `BadContext`, which is the flag reaching the
  library;
- and a normal map swizzle is accepted, which is where the swizzle enum's non-identity members
  earn their place.
