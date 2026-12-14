# Working on the engine: notes for agents

How to build, test and change this engine without breaking it. While the port runs, the plan of
record is `PortPlan.md` at the root, a working document kept beside the repo rather than in it
(`.gitignore` holds it out). It outranks habit. A checkout without it is missing the port order,
not the rules: the rules are here.

## What is in the tree

The Beef engine, imported to be translated in place, and the C# engine it is becoming. What is
left in Beef is the LEDGER of what is not ported: a file goes in the commit that ports it.

- `Code/` holds both. The C# projects are the engine (Foundation, Engine, Player, Pipeline,
  Editor, Plugins, Samples, Tools and Integration, in `DiligentEngine.slnx` beside
  `Directory.Build.props` and `Directory.Packages.props`), and 286 `.bf` files remain of the
  4,691 the import brought: the scripting tree and the AngelScript plugin, which are dropped; the
  Navigation and Imgui plugins and the samples that need them, which are blocked on native
  dependencies nobody has decided on; and the recorded holds. `PORT_STATUS.md` says which is
  which, row by row.
- `Documentation/` holds the engine's designs and plans: a spec for work not yet built lives in
  `Documentation/Specs/`. Its README says what goes where.
- `Dependencies/` is the 27 Beef bindings over the native libraries, 212,397 lines, with each
  library's C sources and build scripts beside them.
- `Data/` is the engine data and the sample projects.

A `.bf` file is inert in a C# build, because the SDK globs `**/*.cs`. The Beef can sit in the
tree for the length of the port without affecting anything that builds.

## Build and test

```
dotnet build Code/DiligentEngine.slnx
dotnet test  Code/Foundation/Core.Tests
```

- .NET 11. One solution, `Code/DiligentEngine.slnx`, with a folder per collection.
  `UseArtifactsOutput` puts every project's output under `Bin/`; package versions live in
  `Directory.Packages.props` and nowhere else.
- The player is NativeAOT and the editor is CoreCLR. A change that works under CoreCLR is not
  known to work under AOT: publish the player before calling anything done.
- Tests are xunit v3, one `.Tests` project per module, and `Code/Integration/` holds the flows
  that cross collections. A module lands with its tests in the same commit.
- **Do not build or run unless asked.** The user builds and tests; hand over what to run.

## Porting a module

Bottom up, in the wave order `PortPlan.md` sets out. Never start a module whose dependencies are
not already ported.

1. **Import the Beef unchanged**, in a commit of its own, so the translation that follows is a
   readable diff rather than a new file.
2. **Read the Raptor module for its allocators.** Not for its comments, which the Beef kept, and
   not for its tests, which the Beef has more of. Read it to see where the `IAllocator` parameter
   goes, which types take an arena, and which of them Beef answered with `delete` instead.
3. **`git mv Thing.bf Thing.cs`**, then translate in place. Git detects the rename, so the review
   is the syntax change alone.
4. **Translate the tests the same way**, from `Sedulous.<Name>.Tests`. They are `.bf` too, so
   they are imported and renamed by the same rule, and they are the larger suite. Reach for
   Raptor's suite only where Sedulous has no counterpart.
5. **Keep the comments.** They are the reason the Beef is the source.
6. **No `.bf` left behind** in a ported module. `git ls-files "Code/**/*.bf"` is the port ledger
   and it only ever shrinks.
7. One commit per module, subject `Area: what it does`, body saying why.

## The two source trees

- **Sedulous** (`../SedulousEngine`) is the upstream this port follows, and the source: code,
  tests and comments all come from there. 284 production projects and 495k lines, 202 test
  projects and 306k lines. It tracks Raptor within about 35 commits.
- **Raptor** (`../Raptor`) is read for two things: the allocator threading, which Beef has none
  of because it is manually managed, at 963 production sites with `FrameAllocator`,
  `LinearAllocator`, `StackAllocator`, `PoolAllocator`, `TaggedAllocator` and
  `TrackingAllocator` behind it; and the 963 lines in 7 modules that have no Beef version, where
  it is the only source. It is still the semantic authority where the two disagree.
- `SedulousSync.md` carries the synced commit and the commits still to bring over.
- **Trust the log over a sync document.** Sedulous's own `RaptorSync.md` is three thousand
  commits behind the work it describes, because it stopped being updated while the porting
  continued. A sync ledger that is not maintained is worse than none, because it gets quoted.

## The native dependencies

These are not a translation job like the engine code. They are declarations over a C ABI that
both languages speak, so there are three separate pieces of work in the word "dependency":

- **The native half needs no port at all.** The same C builds, the same libraries, called from
  C# instead of Beef. What changes is the linkage: Beef statically links through `[CLink]`,
  CoreCLR cannot, so the editor needs shared libraries while a NativeAOT player can keep static
  archives through `DirectPInvoke`. That decision is made once, at stage 0, and applied to all
  24 `build-native` scripts.
- **The declarations are mechanical.** `[CLink] public static extern` becomes `[LibraryImport]`
  on a `static partial`; `[CRepr] struct` becomes `[StructLayout(LayoutKind.Sequential)]`; a
  `typealias` over `function` becomes `delegate* unmanaged<>`. The struct and enum bodies need a
  real pass for `uint32`, `char8*` and Beef's function and delegate split.
- **Where a generator exists, port the generator, not its output.** `wgpu-Net/generate.py` and
  `cimgui-Net/generate_bindings.py` read the vendored headers, and moved into those folders with
  the rest of each dependency's native half when the Beef bindings were deleted. `Bulkan/src/Generated`
  comes from `SedulousWorks/Bulkan.Generator`, a fork of the C# generator `EvergineTeam/Vulkan.NET`,
  so for Vulkan the C# output already exists upstream. `Win32-Net/src/Generated` is output with no
  generator found. A library bump should stay a re-run rather than a hand patch.

**Bind on demand, in the module that needs it.** Every binding has exactly one production
consumer in Foundation or Pipeline, waves 1 and 2 need none at all, and eleven of the eighteen
the first pass needs are under 900 lines. The exceptions worth scheduling up front are the
linkage decision above, `SDL3` (65,905 lines, wanted by stage 0's window as well as by
`Shell.SDL3`) and `Bulkan`. The order, with each binding's first consumer and wave, is in
`PortPlan.md`.

**Vulkan is the first RHI backend, not WebGPU.** `RHI.Vulkan` (8,945 lines) and `RHI.WebGPU`
(7,306) sit in the same wave over the same dependencies, so this is a straight substitution:
`RHI.DX12` and `RHI.WebGPU` both move past the first pass, and `RHI.Validation` comes with
Vulkan because it is how the other two get checked when they land. Vulkan binds against the
system loader rather than a prebuilt native library, and `Bulkan` loads it dynamically through
`dlopen` and function pointers, which is what `NativeLibrary.Load` and
`delegate* unmanaged<>` already do in C#. Of `Bulkan`'s 47,102 lines under `src/`, 46,692 are the
seven files in `src/Generated/`, and none of them is written by hand here, because **Bulkan is a
fork of a C# binding**: `SedulousWorks/Bulkan.Generator` forked `EvergineTeam/Vulkan.NET` and
changed the emitter to suit Beef. **Fork Vulkan.NET into `Dependencies/Vulkan-Net/`** when wave 4
reaches it, generator included, rather than referencing the `Evergine.Bindings.Vulkan` package:
the fork owns the loader (`delegate* unmanaged<>`, because the player is NativeAOT), the vendored
`vk.xml`, and the generated `sType` struct defaults that `RHI.Vulkan` leans on at 141 sites. Both
sides keep the raw Vulkan names, which is what makes the backend a transliteration: `RHI.Vulkan`
calls 132 commands over 183 `Vk*` types as
`VulkanNative.vkCreateBuffer(...) != .VK_SUCCESS`, and a prefix-stripping binding such as
Silk.NET would turn all 8,945 of its lines into renames.

**Do not port** `Win32-Beef` (54,810 lines, used only by `RHI.DX12`), `cimgui` or
`recastnavigation` (Engine plugins), `AngelScript-Beef` (scripting, dropped), or `dr_libs`
(2,557 lines with no consumer anywhere in the tree). `Dependencies/Bulkan/BeefProj.toml` is
listed as a dependency of `Sedulous.Graphics.Gpu`, but no source file in that module uses it.

**The prebuilt archives are not tracked here.** Sedulous commits 271 files and 548MB under
`Dependencies/*/dist/`; this repo ignores them, because they are Beef-era static archives and
the C# side needs its own. `Dependencies/build-all-native.ps1 build` makes them.

## No scripting

Six Foundation and Pipeline modules go entirely, 6.2k of code and 4.1k of tests: `Script`,
`Script.Facades`, `Script.Resource`, `Script.Pipeline`, `Http.Script` and `Mcp.Script`, along
with the three VM plugins. It is dropped at the bottom rather than patched out at the top: three
ported modules lose a part rather than the whole, and `PortPlan.md` says which parts. In C# the
host language is the script language, so a node's script delegate is a C# delegate and the
facade has no caller.

## Change

- **Verify, don't guess.** Read the source, or run it, before relying on or stating a constant, a
  count or an API's behaviour.
- **Match the code around you**: PascalCase members, `m_` private fields, full names, comments
  that say why. No em or en dashes anywhere.
- **Thread the owner's allocator.** The frame path does not allocate on the managed heap, and the
  allocation tripwire fails a test the day that changes. It reads an allowlist of the same shape
  as Raptor's `Code/Foundation/Core.Tests/allocator-allowlist.txt`.
- **Do not read the source to find out whether something allocates.** Beef could: `new` was the
  heap and `scope` was the stack. C# cannot. `new` on a struct allocates nothing, `scope` has no
  counterpart, the allocations that matter happen with no `new` in sight (boxing, a capturing
  lambda, `params`, an iterator, LINQ, an interpolated string), and the JIT may stack-allocate a
  `new` that looks like a heap allocation. The markers here are `[NoAlloc]` with its analyzer and
  the runtime tripwire. On the frame path, construct through `arena.Alloc<T>()` so that a bare
  `new` inside a `[NoAlloc]` region is the thing that stands out.
- **Ask a type or a capability** instead of hard-coding a list of type names.
- **Keep the documents honest in the same commit.** A change a user would notice adds its line to
  `CHANGELOG.md` under Unreleased.
- **Commits**: one per piece of work, subject `Area: what it does` with a body saying why, and no
  `Co-Authored-By` or session trailer lines. Stage explicit paths. Push only when asked.
- **Third-party content**: check its licence before adding it. Nothing goes in that may not be
  published; keep the licence text beside it, and credit what requires it. A library that ships
  in a binary also joins `THIRD-PARTY-NOTICES.txt`, which every player, editor and export
  carries.
- **Visual checks belong to the user.** Hand over a build and list what to look at; do not claim
  something looks right.
- **No references to other engines** in commit messages or documents. Provenance facts about this
  engine's own two source trees are fine.
