# SDL3-Net

C# bindings for SDL3, generated from the SDL3 headers this repository already vendors.

| | |
|---|---|
| SDL version | 3.4.0 |
| headers | `../SDL3-Beef/dist/SDL3-3.4.0/include/SDL3`, 52 of the 86 bound |
| upstream commit | `a962f40bbba175e9716557a25d5d7965f134a3d3` |
| library | `SDL3.dll` on Windows, from `../SDL3-Beef/dist/SDL3-3.4.0/lib/x64`; the system `libSDL3.so` on Linux |
| licence | zlib, `LICENSE` beside this file: the generated code is derived from SDL's headers, so it carries SDL's licence, and each generated file keeps the notice its header had |
| generator | `generate.py`, whose docstring is the construct-by-construct table |
| as generated | 1,255 functions, 1,033 constants, every type in those 52 headers, 0 declarations skipped |

## The two step struct form

Worth writing down because the generator got it wrong and the symptom was silent. SDL declares
most of its structures as `typedef struct X { ... } X;`, which the generator reads in one match.
Two are declared in TWO steps instead:

```c
struct SDL_Surface { ... };          /* the body */
typedef struct SDL_Surface SDL_Surface;   /* and the name, further down */
```

The body is not preceded by `typedef`, so the generator's record scan missed it, and the typedef
below then matched the OPAQUE HANDLE pattern, which is exactly what `typedef struct SDL_Window
SDL_Window;` looks like. `SDL_Surface` and `SDL_Texture` came out as one field handles: they
compiled, they passed to and from every function that takes one, and nothing could read a
surface's `w`. The shell's software present path is what found it.

The generator reads the bare `struct X { ... };` form now, and the opaque scan skips a name the
records already hold. Measured across the 44 handles it emits, those two are the only ones
affected: the other 42 really are opaque. Their functions now take `SDL_Surface*` and
`SDL_Texture*`, which is what the headers say and what the Beef binding had.

## A callback type cannot say `bool`

The other silent one, and this one did not even compile wrong: it compiled, and then the runtime
refused the program. C# `bool` is not blittable, and an `[UnmanagedCallersOnly]` method, which is
the only way to hand a native API a C# function, may use nothing that is not. The generator had
read SDL's event filter typedef straight across:

```c
typedef bool (SDLCALL *SDL_EventFilter)(void *userdata, SDL_Event *event);
```

as `delegate* unmanaged[Cdecl]<void*, SDL_Event*, bool>`, a type no managed method can satisfy.
The runtime says so as "Non-blittable parameter types are invalid for UnmanagedCallersOnly
methods", and it says it at whatever call first needs the method prepared, which in the shell was
`SDL_CreateWindow` several frames away from the callback.

SDL's bool is one byte, so the generator now says `byte` inside a function pointer type. A
P/Invoke signature keeps `bool`, since there it can carry `[MarshalAs(UnmanagedType.U1)]`
beside it, and a `bool*` is left alone because a pointer is blittable already. Measured across
the 49 callback types it emits, 14 named `bool` and were unusable before this; the shell's event
watch is the first one the engine installs.

## Regenerating

```
cd Dependencies/SDL3-Net
python generate.py
```

It writes `src/` and prints what it could not read and what the Beef binding declares that it
does not. Nothing in `src/` is written by hand, which is the point of generating it: an SDL bump
is a re-run and a diff to read, not a hand patch. The build is the first check and
`../SDL3-Net.Tests` is the second, since a wrong structure size or enum value compiles.

## Why this is not a package

`Dependencies/SDL3-Net` was the decision recorded as PORT_STATUS decision 18, taken against a
measured alternative rather than on taste. `SDL3-CS` 3.4.20 was evaluated: zlib licensed, SDL
3.4.x, every one of the 81 functions the Beef's SDL3 shell calls, and a published NativeAOT binary
of it drove this repository's own `SDL3.dll` with every check holding. What it does not keep is
the spelling: it drops the `SDL_` prefix from everything, so `SDL_Init(SDL_INIT_VIDEO)` becomes
`SDL.Init(SDL.InitFlags.Video)` and every line of the ported shell would read differently from the
Beef it was translated from, while the engine's largest binding would be a third party's to
version. Generating keeps the C's names, keeps the engine owning it, and keeps a bump mechanical.

## What the 34 unbound headers are

The OpenGL, OpenGL ES, EGL, Metal and Vulkan headers, each of which is another library's API that
SDL only passes through; the `SDL_test_*` harness; and the headers that hold nothing but macros or
inline functions (`SDL_begin_code`, `SDL_close_code`, `SDL_oldnames`, `SDL_platform_defines`,
`SDL_intrin`, `SDL_revision`, `SDL_copying`, `SDL_assert`, `SDL_bits`, `SDL_endian`,
`SDL_main_impl`). `SDL3-Beef` leaves out the same 34, for the same reasons.
