# Dxc-Net

C# bindings for the DirectX Shader Compiler's COM interface, over the dxcompiler this
repository already vendors.

| | |
|---|---|
| DXC version | v1.9.2602; the Linux library reports `LLVM 3.7-v1.9.2602-7-gd355aa836` |
| declared from | `../Dxc-Beef/src/`, the Beef binding of the same dxcapi.h: it carries every IID and every vtable in order. dxcapi.h ITSELF is not vendored, only the built libraries, which is why the suite checks each interface against the real library rather than a reader checking it against a header |
| library | `dxcompiler.dll` on Windows and `libdxcompiler.so` on Linux, both from `../Dxc-Beef/dist`, copied beside whatever loads this |
| licence | the LLVM Release License (University of Illinois/NCSA), `../Dxc-Beef/LICENSE.TXT`, with `ThirdPartyNotices.txt` beside it: this binding is derived from dxcapi.h, so it carries DXC's licence. Both files already go into the third-party notices, and a game's player never carries DXC itself |
| written | by hand, 7 files. dxcapi.h is a COM header and nothing generates one |

## What is bound

Nine interfaces, every method of each, in the header's order:

| | |
|---|---|
| `IDxcBlob`, `IDxcBlobEncoding`, `IDxcBlobUtf8`, `IDxcBlobWide` | the memory DXC hands back |
| `IDxcIncludeHandler` | the one interface the engine is on both sides of |
| `IDxcOperationResult`, `IDxcResult` | a compile's answer |
| `IDxcCompiler3` | the compiler |
| `IDxcUtils` | blobs, files, the default include handler, container parts |

Plus `DxcCreateInstance`, the CLSIDs, `DxcBuffer`, `DxcDefine`, `DXC_CP` and `DXC_OUT_KIND`.

The rest of dxcapi.h is not bound: the linker, the validator, the assembler, the optimizer, the
container builder and reflection, the PDB utilities, the version info interfaces. Nothing in the
engine asks for them, and each is a vtable that has to be right rather than a declaration that
has to compile. The Beef binding declared 25 interfaces and the engine called 9 of them.

## Every method, even the unused ones

A COM interface is a vtable, and a method left out of the middle of one does not fail to
compile: it moves every method after it up a slot and the wrong function is called. `IDxcUtils`
is the clear case, since the engine wants `CreateDefaultIncludeHandler`, which is the seventh of
thirteen. So each bound interface declares all of its methods, and where a parameter is an
interface this binding does not declare, such as `IMalloc`, `IStream` or `IDxcCompilerArgs`, it
is an `nint` and says so: that keeps the slot without binding a type nothing uses.

`../Dxc-Net.Tests` is what makes this more than an assertion. It reaches the last method of each
interface it uses, because the last one is where a shifted slot shows.

## No hand laid vtables, on either side

The Beef declared each interface as a struct holding a pointer to a vtable struct of function
pointers, and for the handler it IMPLEMENTS it laid that vtable out itself: three IUnknown slots
and a `LoadSource`, filled with static functions that take the instance back as their first
argument, with a reference count it maintained by hand.

Here `[GeneratedComInterface]` generates the consuming stubs and `[GeneratedComClass]` makes a
managed object into something with a vtable DXC can call. The reference counting, the
`QueryInterface` and the lifetime are the runtime's. It is also the interop that NativeAOT
supports, which the engine needs eventually either way.

## The three things measuring said and the header did not

**`DXC_OUT_OBJECT` is 1 and `DXC_OUT_ERRORS` is 2.** Backwards is silent: the object asked for
as text is an empty string and a clean compile's errors are an empty blob, so both look like
success. Asking for an output through an interface it does not implement returns `E_NOINTERFACE`,
which is an ordinary answer and has to be read rather than thrown, which is why `GetOutput` is
`PreserveSig`.

**A text blob is terminated.** `CreateBlob` with a text code page returns a buffer ONE BYTE
longer than the bytes handed in, and that byte is a null. `GetBufferSize` is therefore the
length of the buffer and not the length of the text, which matters to anything that hashes or
compares what it gets back.

**A compile that rejects a shader returns `S_OK`.** The rejection is in the result's own status,
so `Compile` is `PreserveSig` too: throwing on its HRESULT would turn a diagnostic meant for
whoever wrote the shader into an exception, and make a genuine failure to run look the same.

## Loading

`DxcCreateInstance` is an ordinary `[LibraryImport]`, resolved by the runtime on the FIRST CALL.
The Beef needed a hand written `dlopen` path for this (`DxcLibrary.bf`, 76 lines): a static link
to the symbol made a wasm build fail on a symbol no browser has, for a path a browser never
takes, since shaders arrive cooked there. .NET resolves a p/invoke lazily, so a build that never
compiles a shader never looks for dxcompiler, and `Dxc.CreateInstance` turns the miss into a
failing HRESULT rather than an exception: a machine with no shader compiler is a thing a host
reports and carries on from.

dxcompiler loads `dxil.dll` by name, from its own folder, to sign a DXIL container. Without it a
DXIL compile still succeeds but the container is unsigned, which a driver refuses; SPIR-V output
does not involve it. Both are copied to the output on Windows.
