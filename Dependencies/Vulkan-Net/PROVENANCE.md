# Vulkan-Net

C# bindings for Vulkan: a fork of `EvergineTeam/Vulkan.NET`, generated from a vendored `vk.xml`.

| | |
|---|---|
| upstream | `https://github.com/EvergineTeam/Vulkan.NET` |
| upstream commit | `17bc3fbd6dd43a8da868bb8ba33765acf169d76e` |
| licence | MIT, `LICENSE` beside this file; credited in `../THIRD-PARTY-NOTICES.txt` |
| spec | `KhronosRegistry/vk.xml`, vendored, so a spec bump is a deliberate commit |
| generator | `Generator/`, upstream's own with the two changes below |
| generated | `src/Generated/`, written by the generator and by nothing else |
| as generated | 862 commands as function pointers, 1,295 structures with an `sType` default and the constructor that runs it, 0 marshalled delegates |
| library | the system `vulkan-1.dll` on Windows, `libvulkan.so.1` on Linux; loaded by name at run time |

The namespace stays `Evergine.Bindings.Vulkan` and the command class stays `VulkanNative`, both
upstream's. Keeping them is what makes a rebase a rebase, and it costs the engine one `using`
line: Beef's `using Bulkan;` becomes `using Evergine.Bindings.Vulkan;` and the backend's 269
`VulkanNative.` call sites are unchanged.

## Regenerating

```
cd Dependencies/Vulkan-Net
dotnet run --project Generator/VulkanGen.csproj KhronosRegistry/vk.xml src/Generated
```

Nothing in `src/Generated/` is written by hand. A spec bump is a new `vk.xml` and a re-run.

## What the fork changes, and why

Upstream is a faithful binding of the spec and nothing more. Two things the engine needs are
outside that remit, which is why this is a fork rather than a package reference. Both were
measured against `Dependencies/Bulkan`, the Beef binding the Vulkan backend was written against,
so that the backend transliterates rather than being redesigned.

### 1. `sType` defaults on the structures that have one

`vk.xml` marks the one legal value of a member with `values="VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO"`.
Upstream's generator never reads that attribute, so its `VkImageCreateInfo.sType` is an
uninitialised field and every caller sets it by hand. Bulkan emits it, and the backend leans on
that at 141 sites across 91 types.

The fork reads the attribute (`Member.FixedValue`) and emits the initialiser, on 1,295 of the
generated structures.

Not on all of them, and the exception is an asymmetry in upstream the change exposed: the
generator emits a platform gated STRUCTURE (`VkNativeBufferANDROID`, `VkNativeBufferOHOS` and
four more) but not that platform's `VkStructureType` MEMBERS, so an initialiser naming one would
not compile. Upstream never noticed, having emitted no initialisers at all. So the emitter checks
that the enum actually declares the value, and those six keep a bare `sType` exactly as upstream
left them. The backend does not touch them.

**A C# hazard this introduces, which Beef did not have.** A struct with a field initialiser needs
an explicit parameterless constructor in C#, and `default(T)` does **not** run it:

```csharp
VkImageCreateInfo good = new VkImageCreateInfo();   // sType is VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO
VkImageCreateInfo bad = default;                    // sType is 0, and the driver rejects it
```

Beef ran field initialisers however the struct was obtained, so this could not happen there. Here
it fails inside the driver as a validation error rather than at compile time, which is the worst
place to find it. The backend must say `new`, never `default`, for any structure with an `sType`,
and `Diligent.RHI.Vulkan.Tests` carries a sweep over every generated structure that holds the
rule down.

### 2. Function pointers rather than marshalled delegates

Upstream emits, per command, a `[UnmanagedFunctionPointer]` delegate type, a static field of it,
and a wrapper that invokes it. That works under CoreCLR and costs a marshalling stub per call.

Bulkan emits Beef `function` pointers, which are raw addresses with no stub. The fork emits the
C# counterpart:

```csharp
private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceFeatures*, void>
    vkGetPhysicalDeviceFeatures_ptr;
```

This is what the NativeAOT player needs, and it is why `NativeLibrary.LoadFunction<T>` could not
be reused: a function pointer type cannot be a generic type argument in C#, so the generated
loader casts from `LoadFunctionPointer`'s `IntPtr` instead.

**A failure mode this changes.** An unloaded delegate was null and throwing a catchable
`NullReferenceException`; an unloaded function pointer is null and faults. Upstream wrote a
`Debug.WriteLine` and carried on, which a release build never sees. Bulkan's loader reported each
missing command as an error, so the fork keeps a `NativeLibrary.Missing` list: a caller reads it
after `LoadFunctionPointers` and learns what the driver does not offer, instead of finding out at
the call.

### The loader runs TWICE, and that is not a fork change

Worth writing down because it is not obvious and because getting it wrong is a hard fault
rather than an exception. `vulkan-1.dll` exports only the core entry points: measured on a
Windows machine, 597 of the 862 commands are NOT in its export table, including every
`VK_EXT_debug_utils` call, all of ray tracing and mesh shaders, calibrated timestamps, and the
Xlib, Wayland and Android surface constructors. An extension entry point comes from
`vkGetInstanceProcAddr`, which needs an instance, which does not exist when the static
constructor runs.

So `LoadFunctionPointers` takes an optional instance, and it is called twice: once from the
static constructor, where it resolves what the library exports, and again by the backend right
after `vkCreateInstance`, where `NativeLibrary.LoadFunctionPointer` falls through to
`vkGetInstanceProcAddr` for everything the first pass missed. That second call is what Beef's
`LoadInstanceFunctions(instance, flags)` and `LoadPostInstanceFunctions(instance)` did, so the
backend's two calls become one. On the same machine the count falls from 597 to 79, the
remainder being another platform's extensions and video encode, none of which the engine calls.

A backend that forgets the second call gets a null pointer for `vkCmdBeginDebugUtilsLabelEXT`,
which the render graph calls once per pass on EVERY path including the shipping one.

The one fork change here: `Missing` is cleared at the top of each pass, so the list describes
the pass that just ran. Accumulating would leave it naming 597 commands that are loaded and
callable, which is worse than not having the list.

### What the fork does NOT take

Upstream's fluent setters are used at zero sites in the backend and are not emitted. The
`HelloTriangle` and `KHRRTXHelloTriangle` samples are not vendored.

## Why this is not a package reference

PORT_STATUS decision 6. `Evergine.Bindings.Vulkan` is on NuGet, and a reference would be smaller
to carry. It is not taken because the three things above are generator changes, not consumer
changes: there is no way to add `sType` defaults, function pointers or a missing-command list from
outside the generated code. Forking also owns the spec version, so a Vulkan bump is a commit in
this repository and not a transitive surprise.

The value of a fork over a copy is that upstream still regenerates from `vk.xml`. Keep it minimal
and rebased: the two changes above are deliberately small and sit where upstream would accept
them.
