# joltc.Net

| | |
|---|---|
| upstream | [joltc](https://github.com/amerkoleci/joltc), the C API over [Jolt Physics](https://github.com/jrouwe/JoltPhysics) |
| licence | MIT (`joltc/LICENSE`) |
| native half | HERE, moved in when the Beef binding was deleted. `build-native.sh` builds `joltc` for every target |
| translated from | `joltc-Beef/src/JoltC.bf`, in git history, by `generate.py` beside this file |

## GENERATED, and why

This is the second generated binding after `SDL3-Net` (decision 18), and for the same reason:
size. The Beef binding declares **1,201 functions, 117 opaque forward declarations, 70 structs
with a layout, 29 enums and 29 typealiases**. Typing that by hand is a transcription error waiting
to happen, and the error would not be a build break: it would be one wrong field in one struct,
found months later as a body that will not move.

So `generate.py` transliterates it, and **audits itself on the way out**: every declaration the
Beef makes must appear in what was just written, or it exits non-zero. `generate.py --audit`
re-runs that check and writes nothing. A joltc bump is a re-run, not a hand patch.

Unlike SDL3-Net, the oracle here is the **Beef binding** rather than the C headers, because the
Beef is already a careful read of `joltc.h` and its choices (which of the 1,201 to expose, how the
inheritance between shape types is spelled) are the ones to keep.

## The mappings that carry the weight

**`bool` is one byte, `JPH_Bool` is four.** `joltc.h` uses both: `JPH_Bool` is a `uint32_t`
typedef, and a bare C++ `bool` appears 207 times. The Beef mirrored that, its own `bool` being a
byte. C#'s `bool` is not blittable and marshals as a four byte Win32 BOOL, so a bare `bool` is a
**`byte`** here and `JPH_Bool` stays a **`uint`**. Making those the same width would shift every
field after one in a struct, silently.

**Every typealias is substituted inline.** A C# `global using` is per assembly and is **not
visible to a project that references this one**, so an alias would leave `Physics` unable to name
the types in these signatures. The Beef's typealiases were transparent anyway, so substituting
changes nothing about what the signatures mean. What each one stood for is listed in the generated
file's header, since a reader with `joltc.h` open will look for the names.

**A callback alias loses one star.** The C typedefs are **function types**:
`typedef void JPH_JobFunction(void* arg);`. So C's `JPH_JobFunction*` is one function pointer,
which is what the generated `delegate* unmanaged[Cdecl]<void*, void>` is.

Beef's `function` is already a pointer, so the Beef writing `JPH_QueueJobCallback*` for
`JPH_JobSystemConfig.queueJob` is **one level of indirection too many**. Both are eight bytes, so
it never showed up as a layout fault, but assigning it as the Beef declares hands Jolt the address
of a slot holding the function pointer, which Jolt then calls as code. The Beef gets this right
for parameters (it drops the star there) and wrong for those two fields; the C# has one pointer in
both places. Recorded in `PORT_STATUS.md` under the divergences.

**`T[N]` is two different things.** A struct FIELD is inline storage and becomes an
`[InlineArray]`, one type per width, as the matrices in `Core/Math` did. A PARAMETER decays to a
pointer in C, which is what the header writes (`float rotation[2]`), so those take a `T*`. Two of
the four in the Beef are fields and two are parameters.

Two array fields are sized by an **enum member** rather than a literal
(`float[(int)JPH_SixDOFConstraintAxis._JPH_SixDOFConstraintAxis_Num]`). The generator walks the
enum the way C does to resolve them, rather than having the number written in, so an upstream
change to the enum moves the array with it.

**Private Beef fields become public.** The Beef left a few struct fields private, which reads
fine but means nothing can check them. Same decision as cgltf's three.

## What the suite pins

Since the binding is generated, what needs proving is not that 1,201 declarations were typed out.
The audit proves they are all present. What needs proving is that the shapes the generator
**chose** are right, and the honest way to show that is to run a simulation: a wrong layout or a
`bool` of the wrong width does not fail at the call, it fails as a body that never moves.

Ten cases, under one xunit collection because `JPH_Init` and `JPH_Shutdown` are process wide:

- the constants are the header's, `JPH_M_PI` included;
- shapes report their own geometry: a sphere's radius, its volume against 4/3 pi r cubed, a box's
  half extent read back field for field, and the shape type and sub type enums;
- a box's local bounds come back as an `JPH_AABox`, which is two vectors deep;
- **a body falls under gravity and lands on the floor**: built from the layer tables up, dropped
  from ten metres, measurably lower after a quarter second, resting at exactly one radius above a
  floor whose top is at zero, and asleep afterwards, which only happens if the contact resolved;
- gravity is read back, replaced with a sideways one, and the body follows it along X and not Y,
  which is the vector having gone in the right way round rather than merely been accepted;
- a velocity set on a body comes back and moves it about as far as a second at that speed;
- a quaternion set on a body comes back, four floats where the vectors are three, which is the
  case that catches a struct read one field short;
- a ray cast hits a body at the fraction the geometry predicts and misses empty space;
- **the object layer filter decides what collides**: the same ball on a layer that does not
  collide with the floor falls straight through it;
- and `JPH_PhysicsSettings`, thirty-odd fields of mixed int, float and byte-wide bool, round
  trips: read, change one field in the middle, write, read again, with the fields either side
  unmoved.
