# Spike: a WebGPU device made in JavaScript

**Result: the triangle renders.** With no ASYNCIFY, no JSPI and no `emscripten_sleep`, on
.NET 11.0.1 and emscripten 6.0.3, in Chrome from localhost.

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
- **A frame loop.** One frame is drawn from `Main`, which then returns. A loop needs a callback,
  which is a function pointer, which is the AOT question again.
- **Surface capability queries.** `BGRA8Unorm` is taken as read, and the canvas size is fixed at
  800x600 on both sides.

## What it implies for the engine

A path in `WebGpuBackend` that ADOPTS a device rather than requesting one. On the web the adapter
and device come from JS; `CreateBackend` and `CreateDevice` then have nothing to pump, and
`PumpUntil`'s creation time use goes with them. What remains to check is the rest of the frame: a
buffer map and a work done callback still resolve from microtasks, so either they go the same way
(async on the JS side, as that shim's `fetchReadback` does) or the renderer stops waiting on them.
