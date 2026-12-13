# harfbuzz.Net

| | |
|---|---|
| upstream | [HarfBuzz](https://github.com/harfbuzz/harfbuzz) 14.5.1 |
| licence | "Old MIT" (`harfbuzz/COPYING`); the Universal Shaping Engine tables partly MIT (`harfbuzz/src/ms-use/COPYING`) |
| native half | HERE, moved in when the Beef binding was deleted. `build-native.sh` builds `harfbuzz` for every target |
| translated from | `harfbuzz-Beef/src/harfbuzz.bf`, in git history, declaration for declaration |

## Scope

HarfBuzz is a C API already, so this binds it directly with no wrapper in between, and declares
only what the engine's shaper calls: blobs, faces and fonts over a font file in memory, a buffer
of UTF-32 shaped with a direction, script and language, the glyphs and positions read back, and
the GSUB closure the bakers use to find the glyphs a font's substitutions reach. The rest of the
library is there to bind when it is needed.

Nothing above the font services sees these types: the engine's own `ITextShaper` is the interface,
and HarfBuzz one implementation of it.

## The opaque handles are typed

The Beef declared `hb_blob_t`, `hb_face_t`, `hb_font_t`, `hb_buffer_t`, `hb_set_t` and
`hb_unicode_funcs_t` as empty `[CRepr] struct`s and passed pointers to them, so the compiler kept
them apart. A raw `nint` everywhere would lose that, and passing a face where a font belongs is a
crash rather than an error, so each is a `readonly struct` over one `nint` with an `IsNull`. They
marshal as a pointer either way.

`hb_language_t` gets equality as well, because languages are **interned**: equal language tags are
the same pointer, so comparing handles is the correct and cheap test.

`HB_LANGUAGE_INVALID` is a property rather than a `const`, since a struct cannot be one. It is the
null handle, which is what HarfBuzz reads as "not set".

## What the suite pins

Ten cases against the real library, shaping real text with a real font: Inter, which the editor
already ships under the SIL Open Font Licence.

Shaping is the one thing here that cannot be checked any other way. The glyph ids and advances are
the font's and the library's business, so what is asserted is the **structure** a caller depends
on:

- `HB_TAG` spells OpenType tags big endian, checked against the four tag constants beside it;
- a font loads, reports a sensible units-per-em, hands back the same face it borrowed, resolves
  'A' through its cmap and refuses a private use codepoint;
- simple Latin shapes one glyph per character, in order, with clusters that index back into the
  input and advances that move the pen;
- the shaped glyphs are the font's **own** glyphs, checked one by one against `get_nominal_glyph`,
  which is what shows the shaper read the font this binding handed it;
- `guess_segment_properties` fills in a direction that was not set;
- Unicode answers a codepoint's script and that script's direction, Latin left to right and
  Hebrew right to left, and the tag round trips through the ISO 15924 conversion;
- languages are interned, equal tags giving one pointer and case folded with it;
- a right to left run comes back in **visual order**, the clusters descending, which is the case a
  shaper exists for and which a mishandled direction enum would silently give as left to right;
- the GSUB closure never loses a glyph it was seeded with, which is how a coverage baker learns to
  rasterise a ligature no codepoint in the text names;
- and the set operations union and subtract, on values no font comes near.

Two assertions are deliberately about the library rather than the font, and say so in place:
whether Inter has an fi ligature, or Hebrew glyphs at all, is the font's business, so the closure
case asserts the set never shrinks and the right to left case asserts the ORDER.
