# msdfgen.Net

| | |
|---|---|
| upstream | [msdfgen](https://github.com/Chlumsky/msdfgen) 1.12.0, by Viktor Chlumsky |
| licence | MIT (`msdfgen/LICENSE.txt`) |
| native half | HERE, moved in when the Beef binding was deleted. `msdfgen-c/` is the C wrapper, and builds `msdfgen-c` for every target |
| translated from | `msdfgen-Beef/src/msdfgen.bf`, in git history, declaration for declaration |

## Why there is a wrapper

msdfgen is C++ and ships no C API at this version, so `msdfgen-c/` wraps the core surface a font
atlas baker needs and this binds that. The ledger's row said the shim would likely be written
fresh; it did not need to be, the dependency already builds `msdfgen-c`.

## SCOPE

`msdfgen-core`. The `ext/` half (FreeType, TinyXML, PNG, SVG) is neither built nor wrapped: a
caller has its own font loading and image IO, and pulling those in would bring three dependencies
with them. So **a caller supplies the outline itself**, as contours of edges.

## The handles are typed

The Beef had `typealias msdf_Shape = void*` and the same for contours and bitmaps, so all three
were one type. Each is a `readonly struct` over an `nint` here, because handing a contour to a
call that wants a bitmap is a crash rather than an error.

## The two traps, both pinned by tests

Neither is reported by the library, and both produce a plausible-looking wrong answer.

**Winding decides inside from outside.** In a Y up space an outer contour is **clockwise** and a
hole is counter clockwise, which is the direction TrueType outlines already come in. Wound the
other way a shape becomes its own cutout: the field inverts, the interior goes negative, and a
glyph renders as a hole in a filled cell. `msdf_contour_winding` is how to check and
`msdf_shape_orient_contours` is how to fix input whose winding cannot be trusted. The suite
generates the same square wound each way and asserts the centre's sign flips.

**The range is in SHAPE units, not pixels.** A caller wanting N pixels of spread divides N by the
scale it is projecting with. Passing pixels straight in is the usual cause of a field that looks
flat or clips at the glyph edge. `msdf_Transform`'s constructor takes a range **width** and
halves it into the symmetric bounds msdfgen stores, which is the other factor-of-two a caller
would get wrong; a `default` transform is all zeroes and degenerate, not an identity.

A `default` `msdf_Config` is likewise zeroed, meaning no overlap support and no error correction.
`msdf_Config.Default` reads msdfgen's own defaults from the library, since they are its numbers to
change and not ours.

## What the suite pins

Thirteen cases, on outlines built by hand: no font is needed, because a shape is contours of
edges, and a square makes a distance field checkable by arithmetic rather than by eye.

- the library's defaults are read from it and differ from a zeroed struct;
- the transform's range is symmetric about zero, and a default transform is degenerate;
- a shape reports its contour and edge counts, its Y axis flag, its validity and its bounds;
- **winding decides inside from outside**, the centre's sign flipping with it;
- a contour's winding is readable, reversible, and restored by `orient_contours`;
- a bitmap reports its size, and refuses 0, 2 and 5 channels while allowing 1, 3 and 4, rather
  than allocating something no generator accepts;
- all four generators fill their own channel count and refuse the wrong one **without touching
  it**, checked by writing a sentinel first;
- a null config means the library's defaults;
- quadratic and cubic edges are accepted, counted, and push the bounds past the straight edges';
- and all three edge colourings leave a shape every generator still accepts.

The multi-channel assertions take the **median** of the three colour channels, which is the whole
point of an MSDF: at a corner two channels disagree and the median picks the right side.
