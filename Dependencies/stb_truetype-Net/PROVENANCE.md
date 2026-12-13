# stb_truetype.Net

What this binds, where it came from, and the one layout that has to match the stub rather than
the upstream header.

| | |
|---|---|
| upstream | [stb_truetype](https://github.com/nothings/stb), v1.26, by Sean Barrett / RAD Game Tools |
| licence | MIT or public domain, the caller's choice; the text at the end of `stb_truetype/stb_truetype.h` |
| native half | HERE, moved in when the Beef binding was deleted. `stb_truetype-Beef (deleted; see git history)` is the one translation unit that defines `STB_TRUETYPE_IMPLEMENTATION`, and builds `stb_truetype` for every target. |
| translated from | `stb_truetype-Beef/src/stb_truetype.bf`, in git history, declaration for declaration |

## NO SECURITY GUARANTEE

Upstream says so in capitals at the top of the header, and it is worth repeating here: the
library does **no range checking** of the offsets it finds in a file, so a malicious font can make
it read arbitrary memory. It is for fonts the engine ships or a user chose, never for a font off a
network.

## The surface

Fifty-nine entry points and fifteen structs, which is the header's own public API: font loading,
the codepoint to glyph map, horizontal and vertical metrics, kerning, glyph outlines, glyph
bitmaps (plain, subpixel and prefiltered), the rasteriser, signed distance fields, the two
texture baking APIs, and finding a font by name in a collection.

`STBTT_POINT_SIZE` was a Beef mixin and is a method here. It is the sign flip the packing API
reads as "this size is a point size" rather than the full ascender to descender height.

## stbrp_rect's field order is the stub's, not stb_rect_pack's

This is the one thing in the file that cannot be read off the upstream header.

`stb_truetype.h` declares its **own fallback** `stbrp_rect` when `stb_rect_pack.h` is not
included, and the stub this binds is compiled without it. The fallback orders its fields

    x, y, id, w, h, was_packed

where `stb_rect_pack.h`'s own rect orders them

    id, w, h, x, y, was_packed

Both are six ints, so taking the layout from the wrong header gives a struct that **compiles,
marshals and packs nothing**, with no error anywhere. The Beef's binding carries the same comment,
and the two have to move together if the stub ever starts including `stb_rect_pack.h`.

## What the suite pins

A **real font**, which is the only way to check a font parser: the layouts either match the
library or they do not, and a synthetic file would only test the test. It is Inter, which the
editor already ships under the SIL Open Font Licence, used rather than vendored again so there is
one copy of a font in the repository.

Eight cases over the half of the surface the engine's font stack calls, chosen because a layout
wrong by one field gives numbers that look plausible:

- the font initialises, reports one font at offset nought, and a glyph count in the thousands;
- the metrics are consistent (a positive ascent, a negative descent, a box with extent) and
  **scale linearly** with the pixel height, which is what sizing text rests on;
- a glyph's box and its bitmap agree on the size, the render is neither blank nor solid, and the
  allocating form answers the same box as the measuring one;
- the packing API fills a one channel atlas, and 'A' has a box inside it and a quad that advances
  the pen with texture coordinates inside the atlas;
- kerning answers and the kerning table reads back at its stated length;
- a glyph's outline starts with a move and every vertex is one of the four kinds;
- a signed distance field has values both sides of its on-edge value, so it has an edge in it
  rather than coming out flat;
- and `STBTT_POINT_SIZE` is the sign flip.
