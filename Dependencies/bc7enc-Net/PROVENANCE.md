# bc7enc.Net

| | |
|---|---|
| upstream | [bc7enc_rdo](https://github.com/richgel999/bc7enc_rdo), by Rich Geldreich |
| licence | see `bc7enc/LICENSE`. Attribution is requested but not required |
| native half | HERE, moved in when the Beef binding was deleted. `bc7enc-c/` is the C shim, and builds `bc7enc-c` for every target |
| translated from | `bc7enc-Beef/src/bc7enc.bf`, in git history, declaration for declaration |

## Why there is a shim at all

`bc7enc.h` declares C functions but hands them a struct with member functions, and `rgbcx` and
`bc7decomp` are C++ namespaces with defaulted arguments. None of that crosses a C ABI, so
`bc7enc-c/` re-declares the surface a cook needs with plain arguments, and this binds that.

The defaults are the part worth knowing: `rgbcx`'s encoders default `stride` to **4**, for an
RGBA8 source. The shim has no defaults, so every argument is explicit at the call.

## SCOPE

The encoder and decoder core only. No ISPC path, no rate distortion optimisation, no command line
tool, no lodepng, and none of the committed binaries. Encoding is a cook time job, never a frame
time one, so the scalar path is the whole story.

## A corrected comment: unpack_bc1's return

The Beef binding's comment said

> Zero when the block used the three colour mode

and that is **backwards**. `rgbcx.h` says, above the declaration:

> Returns true if the block uses 3 color punchthrough alpha mode.

and `bc7enc-c` passes that straight through as 1 or 0. So **one** means the block used three
colour punchthrough alpha, and zero is an ordinary four colour block. A cook following the old
comment would conclude a block carried transparency exactly when it did not.

Settled by test rather than by reading: encoding with the three colour mode **forbidden**
(`allowThreeColor = 0`) and unpacking gives zero. Recorded in `PORT_STATUS.md` under the
divergences, since the Beef comment is wrong rather than merely different.

## What the suite pins

Ten cases, all round trips, because that is the right shape for a lossy codec: asserting exact
bytes out of an encoder would pin internals upstream is free to change, while asserting that what
comes back resembles what went in is the property a cook rests on, and a binding whose block sizes
or argument order were wrong fails it at once.

- `bc7encc_init` is idempotent, and the max level comes from the library;
- BC1 round trips a flat block at both settings of the three colour flag, and with it forbidden
  the block comes back four colour, which is the flag reaching the library;
- BC3 keeps colour and alpha, its two halves being a BC1 block and a BC4 block;
- BC4 round trips a ramp at **two different strides**, tightly packed and spread through RGBA8,
  which is what proves `stride` is the source pixel stride in bytes;
- BC5 keeps two channels, which is how a tangent space normal map is stored;
- BC7 round trips at uber level 0 and 4;
- and a two colour block keeps its two colours, which is the case BC1's three colour mode and
  BC7's partitions exist for and which a wrong argument order would smear.

One tolerance is worth its comment: the BC4 ramp allows **20** and cannot be tighter, because BC4
stores two endpoints and interpolates six values between them, so a sixteen step ramp is quantised
onto eight levels about 36 apart. A tolerance of 12 fails on a correct binding.
