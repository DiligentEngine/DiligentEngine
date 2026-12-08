# wgpu-Net

C# bindings for wgpu-native, generated from the headers this repository already vendors.

| | |
|---|---|
| wgpu-native version | v29.0.1.1, `../wgpu-Beef/dist/VERSION` |
| headers | `../wgpu-Beef/dist/include/webgpu`, both of them |
| library | `wgpu_native.dll` on Windows and `libwgpu_native.so` on Linux, from `../wgpu-Beef/dist/lib`; a player ships it beside the executable |
| licence | MIT OR Apache-2.0, `LICENSE.MIT` and `LICENSE.APACHE` beside this file; credited in `../THIRD-PARTY-NOTICES.txt` under MIT |
| generator | `generate.py`, a retargeting of `../wgpu-Beef/generate.py`, whose docstring is the construct-by-construct table |
| as generated | two files: 114 structures, 70 enumerations, 8 flag sets, 23 opaque handles, 228 entry points, 13 constants, 214 function-pointer typedefs inlined, 0 declarations skipped |
| oracle | `../wgpu-Beef/src`, through `generate.py --audit` |

## Regenerating

```
cd Dependencies/wgpu-Net
python3 generate.py                 # ../wgpu-Beef/dist/include/webgpu -> src/
python3 generate.py --audit         # check what is committed against wgpu-Beef
```

Nothing in `src/` is written by hand. A wgpu-native bump is new headers in `wgpu-Beef/dist` and
a re-run. A generation audits itself afterwards and fails rather than publishing a binding with
a declaration missing.

The headers and the libraries are NOT copied here. There is one wgpu-native in the repository
and both trees read it, as `SDL3-Net` reads `SDL3-Beef`'s dist: a second 23 MB of prebuilt
binaries in git buys nothing while both trees are present.

## THE HAZARD: `new`, never `default`

A struct's `WGPU_X_INIT` macro comes across as field initialisers, and several fields default to
a sentinel rather than to zero. Beef ran a struct's field initialisers however the struct was
obtained, so `.()` could not go wrong. C# runs them only for `new`:

```csharp
WGPURenderPassColorAttachment good = new();      // depthSlice is WGPU_DEPTH_SLICE_UNDEFINED
WGPURenderPassColorAttachment bad = default;     // depthSlice is 0, and wgpu rejects it
```

So 46 structures carry an explicit parameterless constructor, which C# requires before field
initialisers are legal at all, and which is what `new` runs and `default` skips. A caller says
`new`. There is no compile error behind getting this wrong: it surfaces as a validation error
from inside wgpu, which is the worst place to find anything, so `wgpu-Net.Tests` sweeps every one
of the 46 and asserts that `new` and `default` really differ.

What the sentinels are, in the header's own words: a colour attachment's `depthSlice` is
UNDEFINED rather than slice 0, which on a 2D view is a validation error; a colour target's
`writeMask` is All rather than 0, which writes nothing; a sampler's `maxAnisotropy` is 1 rather
than the invalid 0 and its `lodMaxClamp` 32 rather than 0, which would clamp every sample to the
top mip; a multisample state's `count` is 1 rather than 0, which will not build a pipeline.

A NESTED default is spelled out, `= new WGPUMultisampleState()`, because a struct field carrying
no initialiser of its own is zero filled and the nested type's defaults would be silently lost.
That is how a pipeline descriptor ends up with `multisample.count` 0.

**The generator PRUNES a nested default whose own type defaults to nothing**, to a fixed point,
which the Beef did not: it emitted `.()` unconditionally. Four structures came out with a
constructor whose initialisers changed nothing (`WGPUBlendState`, `WGPUFutureWaitInfo`,
`WGPUTexelCopyTextureInfo`, `WGPUTextureComponentSwizzleDescriptor`), and the sweep found them,
which is the point of asserting that a default DOES something rather than only that it exists.
Without the prune, "this structure has a default" would be true of four structures of which it
is not.

## The five divergences from the Beef binding

### 1. An opaque handle is an empty struct reached through a pointer

Beef had `typealias WGPUDevice = void*`, so every handle was interchangeable with every other and
with any other pointer. Here each is `public struct WGPUDevice;` with nothing in it, used as
`WGPUDevice*`, which is the same address and a distinct type. This is `joltc-Net`'s shape, and
its reason: a shape cannot be passed where a body belongs.

For the backend this means one token per site: `WGPUDevice device` becomes `WGPUDevice* device`.

**This is where the generator's worst bug was**, and it compiled. `wgpu.h` includes `webgpu.h`
and uses its handles, but the generator read one header at a time, so `WGPUInstance` was an
unknown name while emitting `wgpu.cs`, and an unknown name maps to itself: every `wgpu.h` entry
point taking an instance took the EMPTY STRUCT BY VALUE, one byte where an eight byte address
belongs. Nothing complained, because the empty struct is a real type. `webgpu.h` is now the
prelude for `wgpu.h`: its declarations fill the tables while only `wgpu.h`'s own are emitted.

### 2. A flag set is an enum, not a typealias and loose constants

Beef had `typealias WGPUBufferUsage = WGPUFlags` with the values as free `const`s, so a field of
that type was a bare `uint64` and any flag constant fitted any field. Here each is a
`[Flags] enum : ulong` holding the same names: the same eight bytes, so the ABI is unchanged, and
the compiler knows which constants belong to which field. The tests assert the width.

### 3. A function-pointer typedef has no name

C# cannot name a function-pointer type, so each of the 214 is INLINED where it is used, as
`delegate* unmanaged[Cdecl]<..>`. That is what `Vulkan-Net` does for a Vulkan command, and for
the same two reasons: a marshalled delegate costs a stub per call, and a raw address is what
NativeAOT needs.

### 4. `char` is `byte`

C# `char` is two bytes. Beef's `char8` was one, like C's. Every `char*` in the headers is a
`byte*` here, and a caller converting a string owns the bytes.

### 5. The entry points are `[LibraryImport]`

Rather than Beef's `[CLink]`. Source generated, so there is no runtime marshalling stub and
NativeAOT keeps them, which is `joltc-Net`'s shape. `WgpuNative` is partial across both files and
declares `LibraryName` once.

## Smaller notes

- The one anonymous union in these headers, `WGPUNativeDisplayHandle.data`, becomes a NAMED
  nested type, `DataUnion`, laid out with `LayoutKind.Explicit` and every member at offset 0.
  C# has no anonymous struct type; Beef spelled it `[Union] public struct { .. } data;`.
- `WGPUFlags`, `WGPUBool` and `WGPUSubmissionIndex` are resolved at generation time (to `ulong`,
  `uint` and `ulong`), C# having no way to alias a scalar.
- `nuint.MaxValue` and `float.NaN` are not compile-time constants in C#, so the constants that
  need them are `static readonly` where the rest are `const`.
- `wgpu.h` is wgpu-native's own extension header and NONE of it exists in a browser. A backend
  that wants to run on both resolves those entry points dynamically and null guards every call,
  or compiles them out of the wasm build, which is what the Beef backend's `NativeOnly` split
  does.
- The generator STOPS rather than dropping a field it cannot spell: a fixed-size array field
  would need the `[InlineArray]` form added first. These headers have none, and a silently
  missing field moves every field after it.

## What the audit proves, and what it cannot

`generate.py --audit` holds the output against `wgpu-Beef/src`, a binding of the same headers by
the generator this one was retargeted from: every handle, enum, flag set, structure, entry point
and constant it declares must be here under the same name. All of them are. That is the check
`SDL3-Net` makes against `SDL3-Beef`, and `ufbx-Net` is why it exists at all: a struct body
pattern that stopped early shipped a type missing six fields, and only a count caught it.

It reported two false absences here, both worth writing down because the lesson runs the other
way too. `wgpuGetProcAddress` was called missing when it had been emitted correctly, its return
type being a function pointer and so containing spaces, which the audit's own pattern did not
allow; and eighteen flag constants likewise, the header writing them as shifts rather than hex. A
pattern that is too narrow reports a false absence, and one that is too wide reports nothing at
all.

It cannot check layout or field order, both generators parsing the same header text, so a parse
that is wrong the same way passes twice. `wgpu-Net.Tests` calls the real library for that: the
version, an instance created from a null descriptor and from one the test fills, the union's
overlap, the flag widths, the handle sizes and the whole default sweep.
