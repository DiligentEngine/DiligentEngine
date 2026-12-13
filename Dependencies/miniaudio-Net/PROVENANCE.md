# miniaudio.Net

What this binds, where it came from, and why no miniaudio type appears in it.

| | |
|---|---|
| upstream | [miniaudio](https://github.com/mackron/miniaudio), single header, with `stb_vorbis` beside it for Ogg |
| licence | MIT-0 or public domain, the caller's choice; the text beside the sources in `miniaudio/LICENSE` |
| native half | HERE, moved in when the Beef binding was deleted. `miniaudio_beef.c` is the handle surface, and builds `miniaudio` for every target. |
| translated from | `miniaudio-Beef/src/miniaudio.bf`, in git history, declaration for declaration |

## Why a handle surface rather than a direct binding

miniaudio's own API is **config struct heavy**: nearly every object is created by filling a large
nested configuration and handing it a caller-allocated instance. Mirroring a dozen of those
layouts exactly, and keeping them exact across releases and build options, is not something a
hand-written binding can promise, and drift between the two is **silent memory corruption rather
than a compile error**.

So `miniaudio_beef.c` owns every allocation and only opaque pointers and scalars cross. Six
handle types, four enums, one callback struct, and about seventy entry points.

A result of nought is success, which is miniaudio's own convention.

## The no-device engine is why the suite needs no sound card

`mab_engine_create` takes a `noDevice` flag. Such an engine opens no audio device at all and is
pumped by hand through `mab_engine_read_pcm_frames`, so the mixer's output can be **looked at** on
a build machine with no hardware, and a test never depends on a device being present or quiet.
That is what the suite here drives, and what the engine's own audio tests will.

## Two things the library does that a caller gets wrong

Both were found by writing this suite, and both are pinned by it.

- **An engine with nothing playing reads NO frames.** It succeeds and reports nought read, rather
  than filling the buffer with silence, because its node graph has nothing to pull from. A caller
  that assumed a full buffer of zeroes would mix whatever was in that memory.
- **The major version is nought**, because miniaudio is 0.11.x. A check for `major > 0` is a
  statement about the library's numbering, not about the binding.

## The callbacks are unmanaged function pointers

`mab_vfs_callbacks` and the custom node's processing are `delegate* unmanaged[Cdecl]<...>`, where
the Beef had `function` pointers. The managed implementations therefore carry
`[UnmanagedCallersOnly]` and **capture nothing**.

That is not a restriction the binding adds. miniaudio calls the VFS bridge from **its own job
threads**, which page a streamed voice in, and calls the custom node on the **audio thread**,
where the processing must neither allocate nor block because everything else waiting on the mixer
is waiting on it. A callback under those rules could never have been a closure.

## What the suite pins

The Beef shipped no probe for this dependency, so these are what one would have had to prove
anyway: the library linked and reports its version; a no-device engine comes up at the format it
was asked for; a voice registered from decoded frames plays and its samples reach the mixer's
output with its cursor moving; a group turned down to nothing silences the voice routed through
it, which is what a submix is; every effect node comes up, attaches to the endpoint and goes; a
custom node's processing runs on the pump; and the standalone decoder reads back the ramp from a
WAV built here byte by byte, so what it should decode to follows from the file rather than from a
fixture nobody can read.
