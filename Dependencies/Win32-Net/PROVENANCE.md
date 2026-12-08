# Win32-Net

C# bindings for Win32 and Direct3D 12, generated from the Win32 metadata by CsWin32.

| | |
|---|---|
| generator | `Microsoft.Windows.CsWin32` 0.3.371, MIT, referenced only by `Generator/Win32Gen.csproj` |
| metadata | `Microsoft.Windows.SDK.Win32Metadata`, which CsWin32 brings; the Windows SDK licence, `LICENSE.WindowsSDK` beside this file |
| asked for | `Generator/NativeMethods.txt`, 137 symbols: the 429 the Beef backend names, less the enum members, plus their closure |
| as generated | 427 files, 74,564 lines, 0 warnings, 0 declarations skipped |
| hand written | `src/Support.cs`, the counterpart of `Win32-Beef/src/Support.bf` |
| library | the system `d3d12.dll`, `dxgi.dll` and `kernel32.dll`; nothing is vendored and nothing ships |
| consumer | `Diligent.RHI.DX12` alone, which is the only module in the tree that names Win32 at all |

## Regenerating

```
cd Dependencies/Win32-Net
python3 generate.py                 # Generator/ -> src/Generated/
python3 generate.py --audit         # check what is committed, write nothing
```

Nothing in `src/Generated/` is written by hand. The generator refuses to publish if CsWin32
answered any symbol with a warning, so a name that has gone from the metadata fails the
regeneration rather than appearing as a missing name when the backend is next compiled.

`src/Support.cs` IS written by hand, as `Win32-Beef/src/Support.bf` is, and the generator never
touches it.

## No documentation comments, and why that is the licence boundary

CsWin32 writes the Microsoft documentation into the output as XML doc comments, from
`Microsoft.Windows.SDK.Win32Docs`: 26,150 lines of it, with 8,764 links to learn.microsoft.com.
That text is the documentation itself and is not ours to redistribute, so
`Generator/Win32Gen.csproj` clears the `ProjectionDocs` item and the output carries none of it.
74,564 lines with the prose gone, against 98,722 with it.

The declarations that remain are the API's own shape: names, signatures, field offsets and
vtable order, derived from metadata under the Windows SDK licence, whose text is beside this
file. `Win32-Beef` in this tree is the same declarations from the same metadata through a
different generator, and carries no licence text at all; this one says where it came from.

Clearing the item has to happen BEFORE `AssembleCsWin32InputPaths`, which is the target that
lifts `ProjectionDocs` into the `CsWin32InputDocPaths` property a source generator can see.
Clearing it later leaves the property already assembled and the prose comes out anyway.

## Why the output is vendored rather than generated into the consumer

CsWin32 is built to generate into the assembly that consumes it, and a `PackageReference` on
`Diligent.RHI.DX12` would have been smaller to carry than 427 committed files. Vendoring is
taken for the same reason as every other binding here: the version is ours, a bump is a commit
in this repository rather than a transitive surprise, and the committed output is the thing
code review can read. It also means the engine's own build never runs a code generator.

## The three places this differs from Win32-Beef, each of which the backend will feel

### 1. Every declaration is INTERNAL, and the binding names its consumers

Not a setting. CsWin32 emits `internal` because it expects to generate into the consuming
assembly, where that is right. This is an assembly of its own, as `Win32-Beef` is a library of
its own, so `Win32.Net.csproj` carries `InternalsVisibleTo` for `Diligent.RHI.DX12` and
`Win32.Net.Tests`.

The alternative was rewriting 74,564 lines of machine output from `internal` to `public` on
every regeneration, which is a patch to maintain against a tool that already does the job.

### 2. A COM method returns void and THROWS; the Beef returned an HRESULT

This is the one that changes the backend, and it changes it at 64 sites.

CsWin32's instance methods call through the vtable and then `ThrowOnFailure()`:

```csharp
public unsafe void CreateFence(ulong InitialValue, D3D12_FENCE_FLAGS Flags,
    Guid* riid, void** ppFence)
{
    ((delegate* unmanaged[Stdcall]<...>)lpVtbl[36])(..., riid, ppFence).ThrowOnFailure();
}
```

The Beef backend tests `FAILED(hr)` at 48 sites and `SUCCEEDED(hr)` at 16, and turns a failure
into the port's `Result`. It cannot do that through these methods, because the HRESULT never
reaches it. A FREE function is unaffected and still returns its HRESULT, which is why
`D3D12CreateDevice`, `CreateDXGIFactory2` and `D3D12SerializeRootSignature` read as the Beef
does.

Three ways out, and the choice belongs to the backend port, where the call sites are known:
call through the generated `Vtbl` struct, whose fields are typed function pointers returning
HRESULT; wrap the methods the backend checks in HRESULT-returning helpers in `src/Support.cs`;
or let the exception propagate and catch it at the boundary. Nothing is added here ahead of
that decision: a convenience no one calls is a convenience whose mistakes nothing finds.

### 3. An anonymous union is NESTED, where Beef flattened it

Beef put `[Union]` on the structure, so `D3D12_RESOURCE_BARRIER.Transition` sat directly on it.
The metadata declares an anonymous union and CsWin32 emits it as one, so the same field is
`barrier.Anonymous.Transition`. `D3D12_RESOURCE_BARRIER`, `D3D12_TEXTURE_COPY_LOCATION` and
`D3D12_ROOT_PARAMETER` are the three the backend touches, and `src/Support.cs` gives each the
constructors `Support.bf` gave it, so the nesting stays out of the backend's call sites.

## Smaller divergences

- **`CreateEventW` is `CreateEvent`.** CsWin32 drops the `W` from a Unicode entry point.
  `Support.bf` writes `CreateEvent` too; the backend writes `CreateEventW` at its three sites.
  `CreateEvent` also has a `SafeHandle` overload, and a bare `null` first argument picks it: a
  caller wanting a `HANDLE` passes `(SECURITY_ATTRIBUTES*)null`.
- **`D3D12_RECT` does not exist.** It is `RECT`, which d3d12.h says in a comment and
  `Support.bf` said with a `typealias`. C# cannot export a type alias across assemblies, so the
  consumer writes its own `global using D3D12_RECT = Windows.Win32.Foundation.RECT;`.
- **`SUCCEEDED` and `FAILED` are not declared.** `HRESULT` carries `Succeeded` and `Failed`.
- **`WaitForSingleObject` returns `WAIT_EVENT`**, not a `uint`.
- **`Support.bf` is not carried whole.** `FOURCC`, `AutoResetEvent`, `HRESULT_FROM_WIN32`, the
  `WIN32_ERROR` conversion, `ID3D12GraphicsCommandList.ResourceBarrierTransition` and the
  version 1.1 descriptor range constructor are all left out: the DX12 backend names none of
  them.

## What the tests prove, and what they cannot

`generate.py --audit` compares what the Beef backend NAMES against what this binding DECLARES,
using `Win32-Beef` as an oracle the way `SDL3-Net` uses `SDL3-Beef`. It cannot check layout:
both bindings read the same metadata, so they agree or they are both wrong.

So `Win32-Net.Tests` drives the real Direct3D 12 on the WARP software adapter, which needs no
GPU: a device, a committed buffer mapped and written through, a Texture2D the device sizes
itself, a descriptor heap's handle stride, a root signature serialised through the borrowed
array pointers, a fence waited on through the event entry points, and a command list that
records a transition barrier and closes. A structure of the wrong size is a refused creation
there, which is the only place it shows.
