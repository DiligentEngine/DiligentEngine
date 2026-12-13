# stb_image.Net

What this binds, where it came from, and the two things worth knowing before using it.

| | |
|---|---|
| upstream | [stb_image](http://nothings.org/stb) v2.30 and stb_image_write v1.16, single header each |
| licence | public domain (or MIT); the text beside the sources in `stb_image/LICENSE` |
| native half | HERE, moved in when the Beef binding was deleted. `stb_image_stub.c` is the one translation unit that defines `STB_IMAGE_IMPLEMENTATION` and `STB_IMAGE_WRITE_IMPLEMENTATION`, and builds `stb_image` for every target. |
| translated from | `stb_image-Beef/src/stb_image.bf`, in git history and `stb_image_write.bf`, declaration for declaration |

## The surface

Everything the Beef declared, which is everything in both headers except the `FILE*` entry points
(the Beef had them commented out, since Beef has no `FILE`, and so does this).

- **Loaders**, three widths: `stbi_load*` (8 bit), `stbi_load_16*` (16 bit), `stbi_loadf*` (float),
  each from memory, from a path, or through I/O callbacks, plus `stbi_load_gif_from_memory`
- **Info without a decode**: `stbi_info*`, `stbi_is_16_bit*`, `stbi_is_hdr*`
- **Writers**: PNG, BMP, TGA, HDR and JPG, each to a path or through a callback
- **Behaviour**: the flip, unpremultiply and iPhone PNG switches, process wide and per thread
- **stb's own zlib**, which its PNG decoder uses
- `stbi_failure_reason` and `stbi_image_free`

## Every pointer a loader returns is stb's

`stbi_image_free` is the only way to give it back, and that holds for the 8, 16 and float loaders
alike. Nothing in this binding wraps that: a caller frees what it loaded, as a C caller does.

## The three knobs are GLOBAL VARIABLES, not functions

`stbi_write_png_compression_level`, `stbi_write_force_png_filter` and `stbi_write_tga_with_rle` are
stb globals. The Beef declared them `[CLink] public static extern int32` and read them as fields.

**C# has no counterpart**: `LibraryImport` binds functions, and an `extern` field is not a thing. So
each one resolves its export once through `NativeLibrary` (via this assembly, so a resolver or a
probing path applies to it as it would to a function) and is reached through a pointer, which is
what the Beef's declaration compiled to anyway. They are exposed as properties under stb's own
names.

This was **measured, not assumed**, because an unexported data symbol gives a null pointer and a
crash on first use rather than a load error: all three are exported from the built `stb_image`, and
each reads back as stb's documented default (**8**, **-1** and **1**) before anything writes to it.
Reading the defaults back proves both that the export resolved and that the address and width are
right, since a wrong one would give rubbish rather than those three numbers. A case pins it, so a
build that stops exporting them fails here instead of inside a cooker.

They are process wide and not thread local, as stb has them, which is why the suite is serialized.

## What the suite pins

A **round trip through the real library**, which is the strongest check available without shipping
fixture files: four texels written to a PNG by stb's own writer, loaded back by stb's own loader,
and compared byte for byte. That exercises the pointer shapes of both halves at once, and a wrong
signature shows as a crash or a mismatch rather than as nothing at all.

Then the parts of stb's contract that are easiest to get backwards:

- `desired_channels` converts while `channels_in_file` still reports what the **file** held
- a failed load returns null and leaves `x`, `y` and `channels_in_file` **unchanged**
- `stbi_info` reports the size with no decode
- the float loader converts an 8 bit image through stb's LDR to HDR path
- stb's own zlib inflates the same hand-built stored block the zlib binding's suite uses, so the
  two bindings are checked against the same known bytes rather than against each other

## stb's own text is not copied here

The Beef's `stb_image.bf` is 762 lines, most of it stb's revision history and contributor list
copied from the header. The parts a caller needs (the pixel layout, what `desired_channels` does,
what happens on failure, what the I/O callbacks must do) are kept as comments; the history, the
contributors and the licence stay in the vendored header beside this, which is where they are
maintained.
