# ufbx.Net

| | |
|---|---|
| upstream | [ufbx](https://github.com/ufbx/ufbx), a single file FBX loader, by Samuli Raivio |
| licence | MIT or public domain, the caller's choice (`ufbx/LICENSE`) |
| native half | HERE, moved in when the Beef binding was deleted. `ufbx-Beef (deleted; see git history)` is the one translation unit that compiles `ufbx.c`, and builds `ufbx` for every target |
| translated from | `ufbx-Beef/src/ufbx.bf`, in git history, by `generate.py` beside this file |

## GENERATED, as joltc-Net is

Same reasoning as its neighbour and as SDL3-Net before it (decision 18): the Beef declares
**243 structs, 60 enums, 203 functions and 18 typealiases** over 3,798 lines, and a hand
transcription's symptom would be one wrong field, not a build break.

`generate.py` transliterates it and **audits itself on the way out**, failing unless every
declaration it was given appears in what it wrote. `generate.py --audit` re-runs that and writes
nothing. An ufbx bump is a re-run rather than a hand patch.

It is a **second generator** rather than a flag on joltc's, because the Beef files are written in
different dialects: ufbx puts `[CRepr]` on its own line above `public struct`, declares several
fields to a line (`public ufbx_real x, y, z;`), and uses anonymous unions, none of which joltc's
file does.

## ufbx_real IS DOUBLE

The fact to know before reading anything else. `ufbx.h` defaults `UFBX_REAL_TYPE` to `double`, and
**nothing in this dependency's build defines `UFBX_REAL_IS_FLOAT`** (the only mention anywhere is
an upstream test script, not the build). So every position, normal and matrix here is doubles.

Taking it for a float would halve the size of most structs in the file and make every scene read
through them nonsense, so the suite asserts the sizes rather than trusting the comment:
`ufbx_vec3` is 24 bytes, `ufbx_vec4` 32, `ufbx_matrix` 96.

A bare `bool` is **one** byte and maps to `byte`, for the reason it does everywhere else here:
C#'s `bool` is not blittable and marshals as a four byte Win32 BOOL, which would shift every field
after one.

## The anonymous unions

Four of them, all the same shape: `[Union] public using struct { ... };`, an anonymous member
whose arms the Beef and `ufbx.h` both read straight off the outer struct. C# has no anonymous
members, so each becomes a **named** nested `LayoutKind.Explicit` struct, `<Owner>Value`, reached
as `.value`. Which arm is live is the file's business, not this binding's.

One of the four (`ufbx_edge`) has a single arm, and a union of one arm is layout identical to that
arm, so it is emitted as the field directly rather than wrapped.

## Two shapes the generator has to split

**`T[N]`** is inline storage as a FIELD, so it becomes an `[InlineArray]`, one type per width, as
the matrices in `Core/Math` did. As a PARAMETER it decays to a pointer in C, so those take a `T*`.

**An inline array OF POINTERS** (`ufbx_anim_curve*[3]`) cannot be an `[InlineArray]` at all: C#
will not take a pointer as the element type. Those are stored as pointer sized `nint`, which is
the same bytes and the same count, and a caller casts an element to the pointer it wants. The
alternative was three separate fields, which has the same layout but cannot be indexed.

## What the suite pins

Eleven cases on an FBX 7400 **ASCII document the test writes itself**. ufbx parses ASCII as well
as binary, and a document written here beats borrowing one of ufbx's 904 vendored test assets:
those carry no licence statement of their own, and a document written here can put a
**distinctive** number in every field the suite reads. A translation of (1,2,3) and vertices at
(0,0,0), (2,0,0) and (0,3,0) are each a value that appears nowhere else, so a misaligned struct
reads a number that is in the document but in the wrong place.

- **`ufbx_real` is a double**, asserted as the sizes of the vector, matrix and string structs;
- the scene loads and its metadata reports version 7400 and that it was ASCII;
- a bad document and an empty buffer each come back as an error with a description, read through
  a `ufbx_string`'s pointer AND length, rather than as a crash;
- the node graph reads back with its names, its root, its parent link and its one child, and the
  name has had its `Model::` prefix stripped by ufbx;
- a node's local transform carries the document's translation, an identity scale and an identity
  quaternion (a zeroed struct would read as a degenerate scale, which is what a layout fault
  looks like), and the composed world matrix carries the translation in its last column;
- the mesh's three vertices are exactly the ones the document named, with its face covering all
  three indices and every vertex index in range;
- the vertex position ATTRIBUTE agrees with the vertex list, which is the same data reached
  through a second struct and its own indirection;
- the element list holds two nodes and one mesh, each with a type the enum names and an id that
  indexes the list;
- finding a node by name goes through the pointer-and-length form, and answers null for a name
  that is not there;
- the load options are read rather than ignored, checked by asking for a target unit the document
  does not state and seeing the scale ufbx recorded;
- and the constants are the header's, with `ufbx_is_thread_safe` answering one byte.
