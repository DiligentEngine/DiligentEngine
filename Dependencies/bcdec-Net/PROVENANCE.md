# bcdec.Net

What this binds, where it came from, and why a second BCn decoder exists at all.

| | |
|---|---|
| upstream | [bcdec](https://github.com/iOrange/bcdec), single header |
| licence | MIT or Unlicense, the caller's choice; the text beside the sources in `bcdec/LICENSE` |
| native half | HERE, moved in when the Beef binding was deleted. `bcdec-c` is the one translation unit that defines `BCDEC_IMPLEMENTATION`, and builds `bcdec-c` for every target. |
| translated from | `bcdec-Beef/src/Bcdec.bf`, in git history, declaration for declaration |

## Why a second decoder

`bc7enc` already decodes BC1 through BC7. It has **no BC6H at all**, in either direction.

BC6H is the HDR format, so without it the engine's own BC6H encoder would have nothing independent
to be measured against. A decoder written alongside an encoder is not a witness: a shared
misreading of the format passes a self check and fails on a GPU. That is the whole reason this
library is vendored, and it is what `BindingTests` exercises.

## The surface

The header's own plain C declarations, all ten of them. There is nothing to wrap.

- `bcdec_bc1`, `bcdec_bc2`, `bcdec_bc3`, `bcdec_bc7`
- `bcdec_bc4`, `bcdec_bc5`, and their `_float` forms
- `bcdec_bc6h_float`, `bcdec_bc6h_half`

## destinationPitch means two different things

bcdec's own convention, not a choice made here:

- **bytes** per output row for the integer entry points
- **floats** per row for the float ones

The suite passes what the Beef's probe passed and the decode comes out right, so the convention is
confirmed rather than inferred from the header.

## BCDEC_BC4BC5_PRECISE moves with these declarations

`bcdec-c` is built with that define, which is why `bcdec_bc4` and `bcdec_bc5` take an `isSigned`
flag and why the `_float` forms exist. Without it the header declares three argument unsigned only
versions of those two and no float ones at all. **The define and these declarations have to move
together**: changing one without the other gives a signature mismatch the loader cannot see.

The `_float` forms are the only lossless way to read a signed block back, because the byte entry
points fold minus one through one into nought through 255.

## What the suite pins

A BC6H block built bit by bit, mode 11 with every interpolation weight at zero, so every texel
decodes to the first endpoint and the expected half bit pattern follows straight from the D3D11.3
specification's unquantize and finish steps.

The comparison is on half **bit patterns**, not floats: an approximate comparison leaves a
tolerance for a wrong shift to hide in. One case then checks the float entry point agrees with the
half one, since that is what a caller measuring encoder error actually uses, and one decodes a BC1
block so a missing integer export is caught here rather than in the first consumer.
