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
