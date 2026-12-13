# Spike: a WebGPU device made in JavaScript

**Result: the triangle renders, and keeps rendering.** With no ASYNCIFY, no JSPI and no
`emscripten_sleep`, on .NET 11.0.1 and emscripten 6.0.3, in Chrome from localhost: a frame per
animation frame, past 1,300 frames with no abort and no "Destroyed texture used in a submit".

So BOTH halves hold, and the second was the one still in doubt: creation time futures are not the
only thing the engine waits on, and the per frame path re-acquires the canvas texture and submits
against it every frame.

## What it answers

The engine's browser samples cannot run. `WebGpuApi.PumpUntil` waits on creation time WebGPU
futures from inside wasm, every one of which resolves from a microtask that cannot run while wasm
spins, so the module needs to be able to unwind its stack. Nothing on this toolchain can unwind it
for Mono, and all four states were measured in a browser (see `PORT_STATUS.md`, the WebScene row):

| build | outcome |
| --- | --- |
| no suspend flag | aborts inside `_emscripten_sleep` at the first adapter request |
| `-s ASYNCIFY`, SDK defaults | does not link: binaryen's Flatten pass aborts on .NET 11's new wasm exception handling |
| `-s ASYNCIFY` with `WasmEnableExceptionHandling=false` | links, then Mono's startup fails, asyncify having wrapped every export in JS |
| `-s JSPI` | links, then "trying to suspend without WebAssembly.promising": only `main` is promising, .NET enters through `mono_wasm_invoke_jsexport` |

This spike takes the fifth option: **do not wait inside wasm at all.** JavaScript awaits
`requestAdapter` and `requestDevice`, hands the device over as
`Module.preinitializedWebGPUDevice`, and managed code takes it through emdawnwebgpu's own
`emscripten_webgpu_get_device()`, which imports that JS object into the C handle space. There is no
future to wait on, so the question of suspension never arises.

That is the same shape the user's Assiduous experiment used, and the reason its triangle rendered
while this engine's never has.

## Running it

```
dotnet publish Spikes/WebTriangleJsDevice/WebTriangleJsDevice.csproj -c Release -m:1
cd Spikes/WebTriangleJsDevice/bin/Release/net11.0/publish/wwwroot
python serve.py 8096          # scripts/../Diligent.Engine.Player.Web/serve.py does the MIME types
```

Then open `http://localhost:8096/`. WebGPU needs a secure context, so localhost or https.

## What it deliberately leaves out

- **The engine's RHI.** It links the wgpu binding and the emdawnwebgpu port alone, because the
  backend is what requests a device and pumps for it, and that is the thing under test.
- **AOT**, so Debug works and builds are minutes shorter. The engine's web shell needs AOT because
  it hands the browser function pointers the interpreter has no trampoline for; this registers no
  listeners.
- **Nothing heavier than a plain draw.** See the release note below: one submit per frame, no one
  shot work beside it, no resize and no reconfigure, which is where the engine's hazard lives.
- **Surface capability queries.** `BGRA8Unorm` is taken as read, and the canvas size is fixed at
  800x600 on both sides.

## How the loop is driven, and why it matters

`Init` and `Frame` are `[JSExport]`s, and `main.js` calls `Frame` from `requestAnimationFrame`.
The engine's `WebFrameLoop` goes the other way: it hands the browser a function POINTER through
`emscripten_set_main_loop`, and Mono's interpreter has no trampoline for that signature, which is
what forces AOT on every web host in this tree. Generated JSExport marshalling needs no pointer,
so this spike runs interpreted.

`runMain` is never called either, so no managed Main runs and nothing takes .NET's exit path. That
is what removes the `runtimeKeepalivePop` assert at its source rather than by turning assertions
off: the counter is never zeroed while an async pop is outstanding.

## Releasing, which was tested separately

`Frame` now releases all six objects on the frame boundary, the surface texture among them: the
pass, the command buffer, the encoder, the queue reference, the view and the texture. It ran past
1,800 frames with no "Destroyed texture used in a submit" and no abort.

THAT DOES NOT RETIRE THE ENGINE'S PATTERN, and the difference is worth stating. WebGpuSwapChain
hands the texture borrow to the queue and releases it from a work done callback, because on web
wgpuQueueSubmit validates and executes ASYNCHRONOUSLY, the browser draining the queue after the
animation frame callback returns. Its comment names what that protects: "the startup race that
silently killed the one shot IBL env bake, and every resize's reconfigure". This spike submits one
plain draw per frame and does neither, so what it shows is that a simple frame survives naive
release, not that the careful release is unnecessary.

Reading the result off a stale build was nearly the mistake here, as PORT_STATUS decision 25
already warns: the asset pipeline fingerprints the managed assembly, four of them had accumulated
from successive publishes, and the first grep for the release calls checked the wrong file and
came back zero. The run above is from a wiped `bin`/`obj`, one assembly in `_framework`, verified
to contain the four release imports before the page was opened.

## What it implies for the engine

A path in `WebGpuBackend` that ADOPTS a device rather than requesting one. On the web the adapter
and device come from JS; `CreateBackend` and `CreateDevice` then have nothing to pump, and
`PumpUntil`'s creation time use goes with them. What remains to check is the rest of the frame: a
buffer map and a work done callback still resolve from microtasks, so either they go the same way
(async on the JS side, as that shim's `fetchReadback` does) or the renderer stops waiting on them.
