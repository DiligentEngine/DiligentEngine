# Port status

What is ported, what diverges from the two source trees, and what was decided along the way. The
plan of record is `PortPlan.md` at the root, which is a working document and not tracked; this
file is tracked, and it is what a fresh clone reads to find out where the port stands. The rules
are in `AGENTS.md`.

**Update this file in the same commit as the work it describes.** A module ticked here but not
ported, or ported but not ticked, is worse than no record at all.

## Where it stands

| | |
|---|---|
| stage | 1, the waves. Stage 0 is done, its Linux half included (2026-12-13) |
| current wave | WAVE 14, the rest of the `Engine` collection: 8 of its 17 rows are in (`Engine.Audio`, `Engine.Models`, `Engine.Spline`, `Engine.Net`, `Engine.Input`, `Engine.Sequence`, `Engine.Project`, and `Engine.Behavior` as a greenfield module by decision 34). Waves 7 to 13 are done, `Pipeline.Registration` with them; wave 2's `Core` and wave 8's `GUI.Gamekit` are the two recorded holds. Builds clean, 8,889 tests pass over 219 suites and 4 skip (two Linux-only file permission cases, one GPU case and the Linux-only notices check) with NOTHING failing, measured 2026-12-13 over the whole solution, every suite in the one run, with the scene cluster in it. MEASURE IT ON AN IDLE MACHINE: a run taken while a build was going had 34 failures over 12 suites, every one of them a fixture or timing case losing a race with the build (two of them verified green on their own, and all of them green in the clean run). The 8 cases in three Pipeline suites that failed in that run before were the serializable registry racing itself under parallel test classes, FIXED in the registry and recorded in the divergences; the earlier baseline, 7,585 over 179 suites on 2026-12-11, ran each suite from its own output directory and so never saw it (13 `Texture.Pipeline` cases and one `Engine.Render` case resolve fixture data against the working directory and fail if run from the repo root). ALL 30 RHI samples are ported and run clean on a real GPU: 30 on Vulkan, 30 on DX12 WITH THE DEBUG LAYER ON and not one validation message, and 28 on WebGPU, the other two being a recorded gap. The GUI sandbox's 20 image tests are the one OPEN defect, its two faults confirmed and recorded in the gaps |
| modules ported | 153 of 155 wave rows (the two holds are wave 2's `Core` and wave 8's `GUI.Gamekit`), the whole Editor block, its one greenfield row now partly in (the behaviour cook landed as Behavior.Pipeline; the editor side of it is what remains), the whole Terrain plugin, the `Integration` suites bar the samples it reads, the first six dev samples, plus the descriptor generator and the RHI samples |
| `.bf` files left to translate | 11 under `Code/`, and they are the recorded holds: Core's SIMD math and its suite, GUI.Gamekit's screen stack case, the two Integration suites that read a sample project, Integration.Mcp's sample projects case, and the CullBench study, which is a judgement rather than a port. THE SCRIPTING TREE AND THE ANGELSCRIPT PLUGIN ARE GONE, 163 files deleted rather than carried: the scripting decision dropped them and a ledger that still listed them read as work owed. The GUI sandbox's three went with them, its code page being the script half and the other two the editor mock. |
| imported from Sedulous at | `e0f49973`, 2026-12-05, `Samples: a web check that destroyed GPU resources outlive their work` |
| Raptor read at | `df0eb289`, 2026-12-03, master |

The ledger is git, not this table. Recount before editing the numbers above:

```
git ls-files "Code/**/*.bf" | wc -l      # left to translate
git ls-files "Code/**/*.cs" | wc -l      # translated

# Each wave's count and the total, which is the "modules ported" figure above. The CHECKBOXES
# are the authority, and these counters drift the moment a row is ticked without them, so
# RECOUNT rather than increment. The sample rows are their own section and not in this total.
awk '/^### Wave /{if(w)print w": "d" of "t; w=$2" "substr($3,1,length($3)-1); d=0; t=0; next}
     /^## /{if(w)print w": "d" of "t; w=""}
     w&&/^- \[[ x]\] `[^`]+` \(/{t++; T++; if($0~/^- \[x\]/){d++; D++}}
     END{if(w)print w": "d" of "t; print "ported: "D" of "T}' PORT_STATUS.md
```

The 206 `.bf` files under `Data/SampleProjects/` are a sample game's own plugin code, not
engine code, and are not in that count or in the waves below.

A module is ported when its own `.bf` files are gone, its tests are translated and green, and its
row below is ticked. Anything less is in progress. The waves below hold 139 rows; 137 is that
less the two RHI backends deferred out of wave 4.

## Stage 0: the ground

Nothing below this line is ported until these hold.

- [x] The repo, `Directory.Build.props`, `Directory.Packages.props`, `DiligentEngine.slnx`
- [x] `.editorconfig`, encoding the style the ported code already has rather than a new
      preference: Allman, 4 space indent, 100 columns, types written out instead of `var`, no
      `this.`, file scoped namespaces, and the naming read off the tree (`m_` instance fields,
      PascalCase for a const or a static readonly because it reads as a constant whatever its
      keyword, camelCase locals). `EnforceCodeStyleInBuild` was already on and warnings are
      errors, so a rule at `warning` there fails the build
- [x] The linkage decision: shared libraries for the CoreCLR editor against static archives
      through `DirectPInvoke` for the NativeAOT player, applied across all 24 `build-native`
      scripts. SURVEYED, and the survey is the whole of the problem: 17 of the 20 native
      dependencies ship a STATIC ARCHIVE ONLY, on every platform, desktop included, and 53MB of
      them on Win64 alone. `joltc` is the only one with a desktop shared library (`joltcd.dll`,
      `libjoltc.so`), `SDL3` and `BeefRT` are Android only. Beef links the archives into its own
      binary, so one binary is the whole engine; CoreCLR cannot do that, and an editor on CoreCLR
      can only load a shared library. So those 17 either gain a shared target each, or they go
      into ONE aggregate shared library that links them all and that every binding names. The
      NativeAOT player wants the archives either way, through `DirectPInvoke`, and wasm and
      Android have no shared libraries at all, so the archives stay whatever is decided. This is
      the user's call, and it was made: one shared library per dependency, decision 17. Each
      wrapper's CMake now takes `DILIGENT_LIBRARY_TYPE`, `STATIC` by default so nothing that
      links an archive changes, and `Dependencies/build-shared.sh` and `build-shared.ps1` pass
      `SHARED` over a table of the 17.

      BUILT on Win64, all 17, which with `joltc`'s own makes 18 shared libraries and 18MB against
      the 53MB of archives. One needed a real fix, and it is the fix the shape predicts:
      `mbedtls-c` left `BCryptGenRandom` unresolved, because an archive can leave a symbol for
      whoever links last and the Beef binary happened to supply it, where a DLL has no later
      link. It links `bcrypt` itself now, as upstream Mbed TLS does on Windows. The exports were
      checked rather than assumed: `zlib-c.dll` exports `z_crc32` and the rest under the `z_`
      prefix this zlib is built with, which is the prefix the Beef binding already names, so
      `WINDOWS_EXPORT_ALL_SYMBOLS` is doing what it was put there for. The STATIC default was
      rebuilt afterwards on the one wrapper that changed, and still produces its archive.

      LINUX, RUN 2026-12-13 on an Ubuntu box with an NVIDIA and an Intel GPU, .NET SDK 11.0.101:
      `build-shared.sh` builds all 16 of its table and `joltc-Net/build-native.sh` the 17th,
      wgpu-native and DXC are the Linux builds Sedulous vendors (the same v29.0.1.1 and
      1.9.2602), and SDL3 is the system's (3.4.2, the binding's headers being 3.4.0). The fix the
      shape predicted came for libm as it had for bcrypt: `ufbx`, `stb_truetype` and `stb_image`
      named no libm and left `sincos`, `pow` and the rest for whoever linked last. The whole
      solution builds with no warning; over the whole solution 8,915 cases passed, none failed and
      93 skipped, measured with nothing else running, except that the terrain probe suite hung in
      that run (see below) and passes its 22 on its own once serial. What Linux found, each fixed with its case:
      a dotfile missing from a directory listing (the framework calls a leading dot hidden),
      file locks taken with OFD locks because the runtime takes flock itself, a listener setting
      SO_REUSEADDR alone because the framework's ReuseAddress adds SO_REUSEPORT, DXC's wide
      strings at Linux's 32 bit wchar_t, the DX12 backend refusing rather than throwing off
      Windows, eight project references in the wrong case, and the WebGPU and terrain probe
      suites made serial (devices made from several classes at once deadlocked). The browser
      build publishes from Linux too, and WebScene STARTS in a browser, which nothing here
      recorded before: its
      data is embedded rather than preloaded, the P/Invoke table names each binding's module,
      and the shader compiler declines in a browser.
- [x] One native binding end to end: `Dependencies/SDL3-Net`, generated from the vendored SDL3
      3.4.0 headers by `generate.py`. 1,255 functions, 1,033 constants and every type in the 52
      headers the Beef binds, 0 declarations skipped, in 42,316 lines of generated C# from 1,067
      lines of generator. The eight cases in `SDL3-Net.Tests` open a window, rename it, read its
      size back, push an event through the queue and poll it out again, and check the structure
      sizes and the computed constants against what the library makes of them.

      The item said "a window on screen from a test", and that part is written down differently
      here on purpose: neither source tree does that. Sedulous forces `SDL_VIDEODRIVER=dummy`
      before any init through a `HeadlessDriver` its every fixture goes through, and Raptor's
      SDL3 shell tests do the same in as many words, so that a suite needs no display and never
      flashes a window at whoever is running it. These do it that way too. A window actually on
      screen is a visual check, and those are the user's
- [x] A function pointer loader proved under NativeAOT, which is `Core/Library/DynamicLibrary.cs`
      over `NativeLibrary`: `Load`, `Unload`, `Detach`, `IsLoaded` and `GetSymbol`, the members
      Raptor's `foundation::core::DynamicLibrary` has, since the Beef has none of this at all.
      Seven cases open a library the platform already has (`kernel32.dll`, or `libc.so.6` off
      Windows), fill a structure of `delegate* unmanaged<>` fields from its exports and call
      through them. What makes them a proof rather than a smoke test is that the answers are
      checked against what the runtime knows on its own: the process id the library reports has to
      be the process id `Environment.ProcessId` reports, which it can only be if the call reached
      the real function. The AOT half is the same checks from a published self-contained win-x64
      binary, 909KB, no AOT or trim warnings, eleven of eleven held, the dispatch table among
      them, and with it the missing file that fails `NotFound`, the missing symbol that resolves
      to 0, and the detached handle whose mapping outlives it. That probe is a scratchpad project
      rather than a tracked one, as the earlier Core probe was: a tracked one belongs beside the
      player, which has no project yet. The Vulkan binding itself is wave 4 work
- [x] The xunit v3 harness, `dotnet test` green over one trivial module, and well past it: 666
      tests over `Diligent.Core`, its generators and its analyzer
- [x] The allocation tripwire, which is `[NoAlloc]`, `[MayAlloc]` and `NoAllocAnalyzer`. These
      were two items, the tripwire and the attribute; they are one mechanism, because neither
      half of Raptor's transfers. Raptor scans file TEXT for `DefaultAllocator()` and pins the
      hits in `allocator-allowlist.txt`; C# has no ambient allocator to name, and the allocations
      that hurt are the ones with no syntax of their own, a box, a closure, an interpolated
      string, a LINQ enumerator, a params array. So the rule is an attribute and the check reads
      operations, and the exemption is `[MayAlloc("reason")]` on the member rather than a path in
      a pinned file: the analyzer knows which expression allocates and why, which a text scan
      never could, so there is nothing left for a list to add. A member that otherwise holds and
      allocates in one expression takes a `#pragma warning disable DLG1001` on that line instead,
      and the rest of the member stays checked. It reports the body's OWN allocations and does not
      follow calls, which is stated on the attribute: reporting a call into unmarked code would
      report most of the framework, and a warning that fires everywhere is one nobody reads
- [x] The generator project, `Diligent.Core.Generators`, and both of the generators the Beef's
      comptime attributes became: `[Serialized]` emits the Serialize body a type's fields
      describe, and `[SerializableRegistry]` emits the RegisterAll that names every serialized
      type the project declares. Five diagnostics, tracked in `AnalyzerReleases.Unshipped.md`
      (DLG0001 a type that is not partial, DLG0002 a base's private field it cannot name, DLG0003
      an auto-property that would silently not be stored, DLG0004 a value type a registry cannot
      construct, DLG0005 a registry class that is not partial). The snapshot tests over the
      generated TEXT are `Diligent.Core.Generators.Tests`, which compiles source with a generator
      attached and reads what came out, diagnostics and all. No `[ModuleInitializer]`, and that is
      deliberate: the Beef says in as many words that when the table is populated is the
      application's business and not Core's, and an initializer takes that choice away, along with
      the point of being able to run two tables with different registrations in one process
- [x] A NativeAOT publish: a probe exercising every `Diligent.Core` type published to a 1.1MB
      self-contained win-x64 binary and ran correctly, with no AOT or trim warnings. The SDL3
      half is closed too: a second probe links `SDL3.Net`, publishes to a 960KB win-x64 binary
      with no AOT or trim warnings, and opens a window headlessly from it, so `[LibraryImport]`
      over the generated binding is known to survive trimming and native compilation
- [x] The `AssemblyLoadContext` hot-reload spike (open question 3). It measured these, and
      every one of them shapes the module loader:

      A collectible context loads a module from a COPY of its file, calls it through a contract
      the HOST owns, and unloads in 2 collections. Load and first call 2ms, unload 1ms, on a
      module with one type. After the unload the file is replaceable, which is exactly what a
      rebuild in a running editor needs, and the reloaded build answers differently, so this is
      new code and not the same assembly handed back.

      The contract type has to live in the host's own context. A type loaded twice in two
      contexts is two different types, and the cast across them fails at run time with a message
      that reads like a lie. The loader returns null for that name so it resolves from the
      default context, which is the whole trick.

      The failure an engine actually hits is silent. One reference still held and the context
      NEVER goes away, whatever `Unload` was told, and the held object goes on working, so the
      old code stays live with nothing to say so. And while any context holding the assembly is
      alive, its file cannot be replaced or deleted (`UnauthorizedAccessException` on Windows),
      which is why loading a copy is a requirement and not a nicety.

      NativeAOT refuses, which is the finding that matters most. A collectible context still
      CONSTRUCTS there, so a loader would look fine until the first load: `LoadFromAssemblyPath`
      throws `PlatformNotSupportedException`. The trim analyzer says the same thing at build
      time, IL2026, because the method is `[RequiresUnreferencedCode]`, and under this engine's
      warnings-as-errors that fails the build. So the call cannot sit in a Foundation assembly
      the player also links: managed hot reload belongs to the EDITOR, on CoreCLR, and the player
      has none. That is also what Raptor does, where reload is native, through `DynamicLibrary`
      over versioned copies, and `Detach` exists precisely so the old module is leaked rather
      than unmapped under a live pointer.

      What remains is the decision the facts above are for, and that one is the user's: open
      question 3

## The order

Modules inside one wave are independent of each other, so the order within a wave is free. Line
counts are Raptor's, as the measured size of the job; the code that gets translated is Sedulous's.

DELETE THE BEEF SOURCE IN THE SAME COMMIT as the translation: the whole `Sedulous.<Module>`
directory, `BeefProj.toml` included. `Code/BeefSpace.toml` and the dependents' project files are
NOT edited, so the Beef workspace breaks progressively as the port advances and the dangling
references are expected. The one exception on disk is `Sedulous.Core`'s five SIMD files, which
decision 12 keeps on purpose. This was missed for four modules on 2026-12-07 (`Fonts.TrueType`,
both bakers and `Fonts.HarfBuzz`) and swept up in one commit afterwards; the step belongs in the
commit that lands the translation.

A row's test figure is from the survey and has been wrong twice, both times as a zero: `Image.Resource`
and `Input.Resource` were ticked COMPLETE with "0 tests" while their Beef suites sat on disk. Both
landed 2026-12-07, and the sweep that found them (every `Sedulous.*.Tests` whose library is gone)
turned up only three other suites, all genuinely blocked rather than missed: `Render.Backend.Tests`
on `Render`, `GUI.Fuzz.Tests` on `GUI`, and `VG.Backend.Tests` on the font bakers, `RHI.DX12` and
`RHI.WebGPU`. MEASURE a row's suite before ticking it, rather than reading the figure beside it.

ALL THREE ARE NOW DONE, the last of them on 2026-12-10. An unblocked blocked suite is the only
kind that can rot quietly, so each is named here with its state.
- [x] `Render.Backend.Tests` DONE 2026-12-08. 42 cases, the Beef's 42 name for name, which
  xunit runs as 102 ROWS: a case that looped over the three backends is a theory with a row
  each. 30 files and 9,291 lines against the Beef's 29 files and 7,275. All 102 pass on this
  machine with nothing skipped, so every probe really ran on Vulkan, WebGPU AND DX12.
  - THE SUITE IS SERIALISED, assembly wide, and that is the divergence that matters. The
    Beef ran its cases one after another; xunit runs test CLASSES in parallel, and two of
    these cannot bear it. `GpuProfileProbeTests` installs a PROCESS WIDE profiler
    (`GlobalProfiler.Init`) and then asserts that every GPU pass of frame k lies inside
    frame k's own CPU span: any other suite rendering beside it files its passes into that
    same lane, where they belong to no frame of the probe's own and read as passes outside
    their frame. Measured, not guessed: the three profile cases pass alone and 8 of 32
    passes land outside their frame when the suite runs in parallel. So
    `Parallelism.cs` carries `[assembly: CollectionBehavior(DisableTestParallelization =
    true)]`, as `RHI.DX12.Tests` does, which also keeps three backends' devices from being
    created at once. The suite takes about eight minutes that way.
  - `ShadowSystem.Initialize()` is STATIC in C# (it touches no state and returns Ok), so the
    two probes that call it name the type rather than the instance.
  - THE POINTER FIELDS ARE MEMORY NOW, which changed five probes' shape: `Transforms`,
    `SubmeshMaterials`, `Overrides`, `BoneMatrices` and `PreviousBoneMatrices` are
    `ReadOnlyMemory<T>` where the Beef took a raw pointer into a stack array, and
    `SubmeshMaterialCount`, `OverrideCount` and `BoneCount` are computed from the span's
    length rather than set beside it. Each probe hands over an array and the collector keeps
    it alive, so a pose written per frame still moves the mesh as the Beef's pointer did.
  - `ViewportKey` is an `object`, not an address, so each probe that keys a viewport makes
    `new object()` where the Beef took `&viewportKey`.
  - `SortKeys.BatchKey(object, object)` replaces
    `BatchKey(Internal.UnsafeCastToPtr(mesh), Internal.UnsafeCastToPtr(material))`.
  - A PREDICATE CANNOT TAKE A SPAN ACROSS A LAMBDA in C#, so `ReverseZProbeTests`'
    `CentreFraction` takes the image and the coordinates rather than the Beef's pixel
    pointer delegate.
  - One translation bug the suite caught on its own, worth recording because the trap is
    general: `new VertexSkinning()` is NOT the Beef's `VertexSkinning()`. C#'s default
    leaves every weight at zero, so each vertex collapses to the origin under any palette
    and the skinned bars drew nothing at all (the probe read a uniform wall and a stray of
    exactly 0). `VertexSkinning.Create()` is the Beef's meaning, all weight on joint zero,
    and the type's own doc comment says so.
- [x] `VG.Backend.Tests` DONE 2026-12-08. 15 cases, the Beef's 15 name for name, which
  xunit runs as 58 ROWS: a case that looped over the three backends, and sometimes over
  the blend spaces and sample counts too, is a theory with a row each. 6 files and 1,711
  lines against the Beef's 1,438. All 58 pass on this machine with nothing skipped, so
  every probe really ran on Vulkan, WebGPU AND DX12.
  - THE FAN OUT IS THE POINT, and the one divergence worth the name. The vector path is
    stencil heavy (a stencil then cover fill, a clip pushed as a stencil mask, a resolve
    over hard edges) and configured per backend, so one passing says nothing about the
    others. The Beef looped inside one case, which reported ONE result and named the
    backend only in a failure message; a theory row makes the backend part of the test
    NAME, so a WebGPU regression can no longer hide behind a Vulkan pass in the same
    case.
  - The fixture is `IDisposable` and every case holds it in a `using`, where the Beef had a
    destructor: a C# finalizer runs on a thread of its own at a time nobody chose, which
    is no place to tear a GPU device down.
  - The DX12 arm is a RUN TIME platform check. The Beef guarded the `using` itself out with
    `#if BF_PLATFORM_WINDOWS`, the namespace not existing there; the C# backend is one
    assembly with a platform floor, so the reference always compiles and the fixture
    answers NOT READY off Windows.
  - Two helper shapes changed because C# cannot express the Beef's: the per case local
    predicates (`Red`, `Dark` and the rest) are static helpers taking the image, since a C#
    local function cannot be shared between cases; and the scene recorder is an
    `Action<VGContext>` rather than a Beef delegate, with no `defer delete` on the paths it
    builds.
- [x] `GUI.Fuzz.Tests` DONE 2026-12-10. 10 cases, the Beef's 10, as 859 lines against the Beef's
  688. The five fuzz targets (the CSS parser and cascade, the markup loader, the keymap, the string
  table reader, and a page under a stream of input), the sandbox's own pages and string table as
  seeds, the fuzzer's finds under `Data/Tests/GUI/Fuzz/`, and the deterministic xorshift64* mutator
  whose numbers the suite pins exactly, so a failing mutation is replayed from its seed.
  GUI_FUZZ_RUNS still sets the mutations per seed (40 by default; the input target takes an eighth
  of that).
  - IT FUZZES CODE UNITS, NOT BYTES, and that is the divergence that matters. The Beef's text was
    a `String` of `char8`, so the mutator flipped bits in UTF-8 bytes and its token lists carried
    broken sequences by hand (`"ð"`, a lead byte with no tail; `"Ã"`, a stray one).
    Text is UTF-16 everywhere in this port, so the mutator works on code units and those tokens
    are LONE SURROGATES, which is what a broken sequence is in UTF-16. What the targets are asked
    to survive is unchanged: text no one would write, in the encoding the engine really reads.
  - A SEED FILE IS THE BEEF'S OWN ARTEFACT, AND ITS TYPE ID SAYS SO. A versioned payload carries
    the FNV hash of its type's QUALIFIED NAME, and the sandbox's string table and the fuzzer's
    find were written as `Sedulous.I18N.StringTable`, which is not what
    `Diligent.I18N.StringTable` hashes to: the envelope refuses them before the table is read at
    all, and the string table target would have stopped there for its every mutation. The suite
    RE-STAMPS the stored id as it reads a seed (`FuzzTargets.Restamp`), which is what the content
    migration will do to the files themselves and exactly what `PluginManifest`'s suite already
    does for the engine's own packages. Nothing registers a `SerializableRenames` entry: open
    question 5 decided a clean break. These two tables are the only files under `Data/` outside
    `SampleProjects/` that carry an envelope at all, which is why no earlier suite met this.
  - The mutator takes a `StringBuilder` where the Beef mutated a `String` in place, and the targets
    take the `string` it hands back; `ReadText` returns the file's text rather than appending its
    bytes to a caller's `String`, so a seed is decoded as the UTF-8 it is.

Neither of the first two was a "then" item that could wait for its own wave: they are the only
coverage of what a backend does under the RENDER and VG layers rather than on its own, and they
are the Beef's own cases, so unlike `RHI.DX12`'s suites they are parity to be measured. Both
landed before `GUI`, which is what remains.

The survey also MISSED TWO MODULES. `Runtime.SDL3`, 57 lines, had no row at all, and was found
when its dependency landed and nothing in the ledger named it; the sweep that followed found
`Graphics.Gpu`, 76 lines, missing too. Both are rows now, the first as `Runtime.Desktop`, which
is why the total is 138 and not 137.
      THE SWEEP ALSO LEFT A DUPLICATE, found 2026-12-08 while picking the next module: adding
      `Runtime.SDL3` under its new name gave `Runtime.Desktop` TWO rows, the ported one in wave 6
      and an unticked survey row in wave 7, so a finished module was counted twice and the
      denominator read 139. The stale row is gone and the total is 138. It was the only name with
      two rows, checked across every row in this file rather than spotted by eye. The nine script modules have no rows either, and that is
correct: the no scripting decision drops them rather than porting them.

### Wave 1: 1 of 1 (0 code, 0 tests)

A source-less CMake interface target in Raptor, carrying the warning and language policy. In C# that job belongs to `Directory.Build.props`, so it is done.

- [x] `Policy` (0 code, 0 tests)

### Wave 2: 0 of 1 (25,552 code, 11,216 tests)

- [ ] `Core` (25,552 code, 11,216 tests)

Done but for decision 12's hold. Every folder is translated, 486 tests pass, and the 6 `.bf`
files left in it are the five SIMD compute types and their test, kept on purpose so that decision
is reversible. The row stays unticked by that one thing, since a ported module has no `.bf` left.

Raptor's line count is an upper bound here, not an estimate. `Sedulous.Core` is 12,005 lines in
144 files, with 10,709 lines of tests in 80, because Beef's corlib supplied what Raptor's Core
had to write: Raptor's `Containers/` is 1,992 lines against 595, its `Text/` 1,648 against
nothing, its `RTTI/` 666 against nothing, its `Reflection/` 4,345 against 818. The BCL supplies
the same things here. Expect the same correction in other waves.

Started, in file order rather than as one commit:

- [x] the project, `Diligent.Core` and `Diligent.Core.Tests`
- [x] `ErrorCode`, and the `Result` type the error decision calls for (no Beef counterpart)
- [x] `Base`, `Hashing`, `StringHash`, `ByteSize` (was `ByteSizeText`)
- [x] `Random`, `SystemEntropy`, `Sha256`, `FixedStepper`, and `Math/GuidGeneration` with them
- [x] `SystemPaths`, which needed `IO/Path`'s join and so landed with `IO`
- [x] `Math`, all 31 files that are being ported, and their 21 test files. 30 of them are in
      `Math/`; `GuidGeneration` went to the root with `Random` and the rest of the generation
      code. `GuidScripting` went with scripting and the five SIMD files with decision 12, so the
      five `.bf` left in the folder are those, kept until the port is otherwise done in case the
      decision is revisited. Ported in five commits: the scalars, enums and colour; the packed
      vectors; the matrices and rotation; the geometry; the curves and fitting
- [x] `Containers`, all three files
- [x] `IO`, all 10 of the files that are being ported, and their 7 test files, in two commits:
      `Path`, `FileMode`, `IStream`, `MemoryStream`, `BinaryReader`, `BinaryWriter` and
      `BufferedStream` first, then the three that touch the host, `FileStream`,
      `FileRegionStream` and `FileSystem`, with `SystemPaths`. `SeekOrigin` was dropped for the
      framework's. Two tests are Linux only and skip elsewhere: the owner-only permission bits
      and the short read from a FIFO
- [x] `Logging`, all 15 files, and their 6 test files, in two commits: the contract and the
      frontend first, then the sinks. Two files have no Beef counterpart, `LogMessage`, the
      interpolated string handler decision 8 calls for, and `FileLoggerTests`, because
      `FileLogger` is on Core's own IO now and the Beef tested it nowhere
- [x] `System`, all 4 files and their 3 test files. They sit at the project root rather than
      under a `System/` folder, because the Beef put all four in the `Sedulous.Core` namespace
      and `Diligent.Core.System` would be a namespace fighting the framework's for every name
      inside it
- [x] `Threading`, all 7 of the files that are being ported, and their 3 test files, in two
      commits: the job system, then `TaskPool`. `Cancel` was dropped for the framework's
      cancellation token (decision 13)
- [x] `Memory`, all 4 files and their 2 test files, dropped rather than ported (decision 14)
- [x] `Serialization`, all 24 files and their 23 test files. The runtime half translated
      directly; the two comptime generators became the two Roslyn generators in
      `Diligent.Core.Generators`, and the test files that drive a generated body came with them.
      Three files were dropped rather than ported, `ForeignType`, `ForeignTypeSerialization` and
      `ForeignTypeTests`: the Beef put `[Serializable]` on an `extension`, which both carried the
      attribute to a type the project does not own and added the interface to it, and C# can do
      neither. It has exactly ONE user in the whole tree, that test, so nothing in the engine
      leans on it; if it is ever wanted, the generator can emit a static body and a registration
      for a named foreign type, which a caller invokes by name, because an interface cannot be
      added to a type you do not own
- [x] `Reflection`, all 15 of the files that are being ported, with one test file that has no
      Beef counterpart. The 12 files and 437 lines of script surface went with the no-scripting
      decision, and `IReflectedList` went with them for a reason of its own: its design is
      `extension List<T> : IReflectedList`, a retroactive interface implementation C# cannot
      express, and the capability it gave (a list's count, element type and element address, read
      from an object) splits in C# between `System.Collections.IList`, which `List<T>` already
      implements, and the descriptor generator, which can emit a typed accessor per list field.
      Its test and `ExtensionAttributeTests`, which pinned that a Beef extension's attribute
      reaches the extended type, went with their subjects

### Wave 3: 20 of 20 (33,102 code, 14,795 tests)

- [x] `Animation` (4,350 code, 2,482 tests; measured 3,955 code and 2,737 test lines).
      COMPLETE, 82 cases, the Beef's 80 plus two, in four layers: the DATA, the player, the state
      graph, then IK. First the vocabulary, the skeleton, the clip and the SAMPLER.
      Four divergences, three of them the collector's doing.
      AnimationPose is a READONLY REF STRUCT. It holds Spans over bones somebody else owns, and
      the Beef's comment could only ask a reader not to outlive them; a ref struct cannot be a
      field, boxed or captured, so the compiler refuses the one mistake. Nothing in the module
      stored a pose, so nothing is given up.
      The skeleton's name map stops owning its keys. The Beef copied every key because "a bone
      renamed after the map was built would leave a key hashed under the name it no longer has,
      and every lookup of it would miss"; a C# string is IMMUTABLE, so renaming a bone gives its
      Name a different string and the map holds the old one, going stale rather than broken, which
      is exactly what the copies bought. A case of its own pins that behaviour now that nothing
      implements it.
      A fired event's name was a StringView BORROWED for the call, so a handler that kept it
      copied it; a C# string is a reference and a handler may simply keep it.
      And `typealias BoneTransform = Transform` becomes a module global using in an Aliases.cs the
      tests LINK, as Diligent.Run's RunId is handled: a C# global using belongs to its assembly.
      EasingType.Count moves to the Easing class, since C# cannot put a const on an enum.
      AnimationTrack keeps its hand written STABLE insertion sort rather than taking List.Sort,
      which is unstable (two keys at one time could swap) and would pay for a quicksort over a
      clip that already arrives in time order.
      27 cases, the Beef's 26 plus the rename one.
      Then the PLAYER: the clock, the looping and the events, the pose overlay that lays a
      one-shot or a crossfade over the clip's pose, the modifier stack that runs between the
      sample and the palette, and root motion.
      Two divergences here. The event handler was OWNED and deleted on a set; a C# delegate is the
      collector's, and the set still REPLACES rather than adds, because one player drives one
      thing. And OneShotSettings is the eighth site of the `default` versus `new` trap: Speed,
      BlendIn and BlendOut all default non-zero, so a defaulted one would play at no speed with no
      blend, and it gets an explicit parameterless constructor.
      ModelPoseCache keeps its reused touched buffer as an array it grows rather than a List it
      resizes, which is the same sparing of an allocation per partial rebuild.
      18 more cases, the 19 of the Beef's that need no graph, less one: the Beef's
      NoneChangesNothingAndTheGraphPlayerRunsThemAfterItsLayers is two assertions in one case, so
      the half that needs no graph is here as NoneChangesNothing and the half that does lands with
      the graph. 45 in all so far.
      Then the STATE GRAPH: parameters, conditions and transitions, the two blend trees, the
      layers, and the player that runs a state machine per layer and combines them. Three
      behaviours carry it. A TRIGGER clears itself when a transition that tested it fires, and
      only then, so one set mid crossfade waits for the fade rather than being spent by the
      update that saw it. A fade is not interrupted unless its transition says it may be, and an
      interruptible one that gives way fades on from the pose of that moment rather than snapping.
      And only the BASE layer moves the character: an override or additive layer moves bones.
      Three divergences. AnimationGraphState loses its `ownsNode` flag and the second constructor
      that set it, which existed so a graph built in one place could delete what it made: the
      collector owns the node either way, so the Beef's AStateOwnsOrBorrowsItsNode becomes
      AStateHoldsItsNodeAndHowItIsPlayed, keeping the half that still has a subject.
      AnimationLayer.SetMask is an ordinary property, since there is nothing to delete.
      And IAnimationStateNode's RootMotion parameters are `fromNormalized` and `toNormalized`
      because CA1716 refuses `to` on an interface member (a reserved word in another CLS
      language), which also renames FireEvents' to the interface's own spelling, as CA1725 asks.
      A layer runtime's normalized times are PROPERTIES, so the player advances a local and writes
      it back where the Beef passed `ref runtime.CurrentTime` into a field.
      21 more cases: the Beef's 16 plus the 5 the earlier layers deferred, which sit together in
      AnimationGraphRootMotionTests because what they have in common is the graph player. 66 in
      all so far.
      Then INVERSE KINEMATICS, the module's densest file: a two bone chain, an aim shared over a
      spine, and a foot solve over both. Pure functions over a skeleton, a local pose and its model
      space matrices, with no physics and no scene; each writes local rotations and keeps the cache
      current from the highest bone it changed down, so bones above a chain never move.
      Four divergences. The fixed buffers in FootIkState and FootIkResult become Core's Buffer4,
      which is the same four floats inline; the per solve scratch (the poses a weight blend holds
      back, the per leg goals) is `stackalloc`, so nothing here allocates, as the Beef's comment
      promises. TwoBoneIkSettings, AimIkSettings and FootIkSettings are the ninth, tenth and
      eleventh sites of the `default` versus `new` trap and all three get explicit parameterless
      constructors: a defaulted AimIkSettings aims along no axis with no reach and no weight.
      CA1517 is suppressed over TurnInModel with its reason, as at Geometry's
      GenerateTangentsImpl: the analyzer reads the span as read only and the body writes a
      rotation through it, which is what the method is for. And SolveFootIk's easing is a local
      function RETURNING the eased value rather than the Beef's one taking `ref`, because a
      Buffer4 element cannot be passed by reference into a local function that also captures.
      16 cases, the Beef's 16 across three files, including the one that pins the cache's storage
      neither moving nor growing over twenty frames of solving: the Beef compared the span's Ptr,
      and the address of the first element says the same thing.
- [x] `Shaders` (3,916 code, 1,880 tests). The permutation flags and the one table that names
      their defines, the compile and cook option shapes, the properties and effect block parsers
      with the HLSL they generate, the variant model (a stage's declared mask, the
      canonicalization development and a shipped build apply identically, the power set the cook
      builds so every canonical request lands somewhere, and the drift lint that fails a stage
      branching on a flag it did not declare), the DXC compiler seam on the new binding, the
      engine's include handler, the WGSL translation through naga and tint, and the cooked pack
      with its cooker, plugin packages' shader folders cooked beside the engine's. 69 cases, the
      Beef's 69 file for file and case for case, and they run the
      whole path rather than the parsers alone: a properties block expanded and compiled with the
      author's line numbers kept, an effect served from disk and from a resolver, all 35 of the
      RHI samples' shaders cooked to SPIR-V in 64 compiles, a corpus cooked twice byte for byte
      the same, and the toon sample's two stages cooked to SPIR-V and WGSL in 24 variants with
      tint accepting every one
- [x] `RHI` (3,587 code, 0 tests). All 137 types: 42 enums, the descriptors, the 30 interfaces,
      the format tables, the submission tracker and the resource tables. The enums and the 68
      member TextureFormat were verified member for member against the Beef, names and explicit
      values in order, because the range predicates read off that order and a backend's tables
      and a cooked pipeline store the numbers. 34 cases, the Beef's 34, including the sweep over
      every format that proves each is sized one way or the other
- [x] `Xml` (3,057 code, 1,315 tests). The lexer, the parser, the document tree, the writer and
      the namespace rules. 98 cases, the Beef's 91 plus the result codes' own: the 40 FourCCs were
      diffed against the Beef value for value, since they travel in logs and in saved reports.
      Where the Beef scanned UTF-8 BYTES this scans UTF-16 chars, so the error COLUMN and the
      length a reader reports are in that unit; the rules themselves are written as predicates and
      read the same, and a test walks all 65,536 char values against them
- [x] `Net` (2,677 code, 2,390 tests; measured 2,986 code and 2,443 test lines). COMPLETE, 73
      cases, the Beef's 73 case for case, ported in five LAYERS each with its own tests, because
      it is the largest module in the port and one commit of it could not be verified in pieces.
      The BIT LAYER (BitWriter and
      BitReader, 285 lines), which every protocol above it encodes through, because bandwidth is
      the scarce resource in a game protocol: a bool costs one bit, a length one byte, and a
      position whatever precision it actually needs. The part worth having is what a BAD packet
      does. A read past the end sets a STICKY overflow flag and reads as nought rather than
      reading whatever is next in memory, and a byte count past what the buffer holds fails the
      reader outright, so a few bytes cannot ask a peer to size a 4 GB buffer. 7 cases, the Beef's
      7 case for case.
      Then the VOCABULARY and the SIM NETWORK: the endpoint, the peer and event types, the
      reliability and role enums, the datagram socket interface, and a deterministic in memory
      network that is LOSSY ON PURPOSE. That sim is the reliability layer's whole test harness,
      because a seeded generator plus a manual clock turns "works most of the time" into a
      repeatable failure, and one of its cases pins exactly that: the same seed delivers the same
      subset of a hundred datagrams. 3 more cases, the Beef's 3.
      Then the REAL SOCKETS: NetAddress, UdpSocket, TcpSocket, TcpListener and SocketInheritance,
      the only part of Net that touches the operating system. Four of the Beef's platform
      workarounds turned out to be unnecessary, each MEASURED rather than assumed: .NET's
      LocalEndPoint reports the port a zero bind chose, so the `getsockname` extern is gone; a
      socket's handle is already non-inheritable, so the close-on-exec marking is gone; a second
      UDP bind on a held port is already refused, so the no-SO_REUSEADDR invariant holds by
      itself; and a receive tells an EMPTY datagram (0) apart from none waiting (WouldBlock), so
      the Beef's bug of stopping a frame's receive loop on the first empty datagram cannot occur.
      The `WSAIoctl` extern for SIO_UDP_CONNRESET is gone too, since Socket.IOControl takes the
      code. 15 cases, 25 in the suite, and the suite is stable over 12 consecutive runs. ONE
      Beef case was DEFERRED here and is now LANDED, below.
      Then the RELIABLE TRANSPORT (1,140 lines, the bulk of the module): reliable UDP over the
      unreliable substrate, with a packet header and ack bits, ack-driven round trip estimation,
      reliable messages re-included in every packet until acked and released IN ORDER, sequenced
      unreliable with a stale one dropped, fragmentation and reassembly, keepalive and timeout,
      and a handshake whose challenge cookie means a server holds NOTHING for a request until the
      client answers from its own address. Congestion control is not implemented, as the Beef's
      comment says. Nearly every case is a bug that was once shipped, written as the invariant it
      broke: a spoofed request flood filling a server with peers, a Data packet of an earlier
      session at the same address read as this one's, a 20 ms resend floor flooding a quiet link
      before any round trip was measured, an unacked queue growing without end, ids running past
      where sixteen bit sequence comparison still works, fragments appended past MaxMessageBytes
      by a peer that ignores it, and unreliable messages past the first packet's worth dropped
      outright. 25 cases, the Beef's 25, over seeded loss, duplication and reorder with no
      sockets. The DEFERRED socket case landed with it: the transport handshakes and delivers over
      REAL sockets, where a packet arrives when it arrives rather than on the sim's synchronous
      clock.
      Last the LOOPBACK transport, the SESSION and the RPC table. The loopback is a second
      INetTransport for the layers above, and it treats a reliable channel as guaranteed on
      purpose: the real ack and resend behaviour is proved against the lossy datagram sim instead,
      so a replication test over the loopback is testing replication and not the transport. The
      session holds the roles, the peer registry, broadcast, and a server-authoritative clock
      whose syncs and welcomes ride a control channel the game NEVER sees, which one case pins
      directly. The RPC table hashes a name to the wire with FNV-1a and ignores a call this build
      does not know, so a peer running newer code cannot take a server down. 22 more cases, the
      Beef's 22, for 73 in the suite, stable over 10 consecutive runs
- [x] `Physics` (2,147 code, 1,657 tests; measured 2,407 code and 1,965 test lines). In two layers.
  - [x] the value types and the cooking seam: the five enums, the body, shape, joint and character
        descs, the world settings, the dense semantic-times-group layer folding, the refcounted
        process wide runtime and the shared job pool, and `ShapeCooking` over the `jcb_*` seam. 4
        cases, the Beef's own, which run against the LIBRARY rather than against anything of ours so
        a joltc or Jolt upgrade that moves the seam fails here.
        A cook now makes a `ShapeGeometry`, the hull's corners and faces or the mesh's vertices,
        triangles and slots in no backend's terms, with the backend's binary shape beside it as a
        CACHE named by the backend that made it; a world prepares a cooked shape once and shares it
        by handle, and the world comes from an `IPhysicsBackend` behind `IPhysicsWorld`
        (`PhysicsBackends`, Jolt the one registered), which also cooks hulls and meshes for the
        collision cook. The module holds no backend: Jolt's world, its cook, its runtime, its job
        pool and its backend are the `physics_jolt` plugin's Foundation part
        (`Plugins/PhysicsJolt/PhysicsJolt.Foundation`, the suite beside it as
        `PhysicsJolt.Foundation.Tests`), the only library that links Jolt, which links
        `Aliases.cs` as the module's other consumers do and lets the suite see its job pool. Its
        Engine part registers the backend, made the active one, and provides `physics.backend`
  - [x] `PhysicsWorld` (1,650 lines) and its world triangles: the layer tables the broad phase and
        the pair filter are driven by, bodies, the four queries, the per body pair contact
        bookkeeping, characters and the five joint kinds. Split across six partial declarations on
        the Beef's own section seams rather than one sixteen hundred line unit. 43 cases, the Beef's
        own, for 47 in the suite; 53 with the opaque body id, the neutral geometry, the shared cooked
        shape, the backend and the backendless triangles cases. The world triangles the navigation
        bake reads moved off the world into `PhysicsTriangles`, which tessellates and places each
        shape itself with no Jolt in it.
        Eight divergences, five of them the one root: a C# callback the backend calls cannot be an
        instance method. The filter and listener procedures are `[UnmanagedCallersOnly]` statics,
        and the world and each query's object ride the user word as a `GCHandle` where the Beef
        passed a raw object pointer. The Beef's dispatch tells a filter MODE (three small integers)
        from an object by size, which still holds because a GCHandle is an address in the runtime's
        handle table; that is the runtime's business rather than a documented promise, so
        `UserWord` CHECKS it, and a handle smaller than the last mode throws instead of being read
        as a mode and quietly passing every body. The three procedure tables are allocated off the
        unmanaged heap and never freed, because a C# static field of a struct type has no address
        that stays put for the process and the backend keeps the pointer rather than copying what
        it points at. `WithQueryShape`'s closure became `TryBuildQueryShape`, since a lambda cannot
        close over a pointer; the validation it exists for, a non positive dimension refused in
        front of the backend, stays in the one place. `FindPair` answers `ref ContactPair` tested
        with `Unsafe.IsNullRef` where the Beef returned a pointer from `TryGetRef`, because writing
        the pair back through a copy would lose every touch count the sleep bookkeeping turns on.
        The two collectors hold their result BY VALUE, the Beef having pointed them at stack
        locals. `ShapeDesc.Geometry` (a `ShapeGeometryView`), `.Cache` and `.HeightSamples` are
        `ReadOnlyMemory` rather than spans, a struct field not being able to be a span: borrowed and
        read only while the body is created, as before. And `JointId` and `CharacterId` are `global using` aliases in an
        `Aliases.cs` a consumer LINKS rather than copies, as the RHI's backends link its own, a C#
        alias being per assembly.
        Three more with the backend seam. `IPhysicsWorld` is `IDisposable`, the caller's to dispose
        where the Beef deleted it. `PhysicsBackends` LETS GO of a backend it drops where the Beef
        deleted it, a backend holding nothing a collector cannot take back. And the module's csproj
        (and `Physics.Jolt`'s) silences CA1716 for `IPhysicsWorld.Step`, the Beef's name and every physics library's, which
        the analyzer reserves as a VB keyword
- [x] `Profiler` (1,893 code, 1,094 tests). The capture store threads record into without a
      lock, the views' arithmetic over a source, the capture file format and the process wide
      frontend. Ported as `Diligent.Profiling` (decision 19: the type `Profiler` keeps its name).
      29 cases, the Beef's own count, its `[SkipCall]` case replaced by the `[Conditional]` one
      below. GUI's last dependency, scripting having gone
- [x] `Shell` (1,833 code, 0 tests)
- [x] `Model` (1,572 code, 62 tests; measured 1,061 code and 691 test lines, so the test count was
      out by an order of magnitude). The IMPORTER's representation of a model file: meshes,
      materials, bones, skins, animations and textures as the file authored them, deliberately
      apart from the engine's runtime form so the importer can carry what the runtime has no use
      for, such as the file's original up axis. A mesh here is UNTYPED, raw bytes plus a
      VertexElement list, because a model file decides its own vertex layout and the converter is
      what imposes one; everything that reads a position does so through a semantic lookup rather
      than assuming offset nought, and a case exists for exactly that. The refusals are the
      careful part: index data of the wrong width and vertex data that does not fit are REFUSED
      rather than truncated, since a partly written buffer draws garbage, and a joint index
      outside a remap keeps its value rather than silently binding to joint zero. 33 cases, the
      Beef's 33 case for case
- [x] `I18N` (1,286 code, 513 tests). Locale ids shaped as BCP 47, CLDR plural rules as data a
      table carries, the string table itself and the resolver over a chain of them, with
      pseudolocalization. 34 cases, the Beef's 21 recut (its shape case looped over a table of
      ids, which becomes `[Theory]` rows). One of GUI's three remaining dependencies
- [x] `Image` (1,239 code, 870 tests). The pixel formats, the `ImageData` family every
      consumer takes, the owning `Image` with its manipulation and procedural factories, the
      shelf packing atlas builder and the procedural normal maps. Ported as `Diligent.Imaging`
      under decision 19. 59 cases, the Beef's 54 plus five: the format table's own sweep over
      `Enum.GetValues`, which is what replaces the compile time exhaustiveness the Beef's
      switch had; the checkerboard's default colours, which a C# default argument cannot state
      outright; the copying constructor against `Adopt`, which is the mistake two constructors
      would have made; and two on the packer the Beef left unsaid, a source in another format
      and a null image
- [x] `Geometry` (1,091 code, 321 tests; measured 1,032 code and 729 test lines). The engine's
      runtime mesh: a static vertex stream, a format tagged index buffer, submeshes, bounds, the
      geometry operations over that stream, and the procedural primitives. The design point is
      that a SkinnedMesh IS-A StaticMesh with its static data byte identical and in the same
      place, so it passes anywhere a static mesh is expected and the static draw path just works.
      Two things are contracts rather than implementation: the 52 and 24 byte stream layouts, which
      a shader reads by offset, so the structs are sequential and the sizes AND every field offset
      are asserted; and the winding of every primitive, which is checked twice over on different
      assumptions, because a reversed sphere is invisible in every other measurement and shows up
      only as back face culling hiding the whole shell. 28 cases, the Beef's 28 case for case
- [x] `VFS` (1,056 code, 543 tests). The scheme mount table, the five capability interfaces, the
      native backend with its mapped top-level folder, the stat-sweep change source, and the
      layered mount a plugin package's Data/ is laid over the data root through. 43 cases, the
      Beef's 40 plus three for UnreadableFiles, which the Beef shipped untested and is the one
      thing standing between a file that could not be read and whatever would be written over it
- [x] `Json` (951 code, 201 tests)
- [x] `Settings` (721 code, 451 tests; the suite is actually 731 lines). A typed, versioned,
      backend agnostic store: one instance per section type, created on first access so an absent
      section reads as its declared defaults, and the CALLER picks the backend. The part worth
      having is the passthrough: a section whose type this build cannot create is kept VERBATIM
      and re-emitted by the next save, so running an older build once does not silently delete a
      newer file's settings, and a plugin's section registering after the file was read is still
      read when first asked for, under a former name too once its rename registers. 22 cases, the
      Beef's 22, every round trip run on BOTH backends
      because preserving a section means capturing raw bytes and a text and a positional backend
      do that very differently
- [x] `Heightfield` (672 code, 442 tests; measured 629 code and 639 test lines). A square grid of
      quantised heights and the sampling maths over it, the shared source of truth the terrain
      renderer, the physics collider and the navigation bake all read rather than asking the
      renderer. A side of 64k + 1 tiles into 64 quad chunks that share their edges; the ushort
      samples span a world Y range over an XZ footprint centred on the local origin. The part
      worth having is the per sample cut plane and the ONE rule every consumer applies to it, a
      triangle with a cut vertex is gone, so a hole cannot mean one thing to the eye and another
      to a foot: the ray march passes through a cut cell, and the brushes that work on a hole have
      their own query that takes the cut as surface. 36 cases, the Beef's 36 case for case,
      including the angled crossing inside a cut that a straight down ray cannot tell apart
- [x] `Spline` (382 code, 168 tests)
- [x] `Zip` (372 code, 185 tests). Reading a zip: the central directory from the end of the
      stream, an entry stored or deflated and checked against its CRC-32, and extraction that
      refuses the whole archive before writing anything when a name would land outside the folder.
      7 cases, the Beef's 7 case for case, against archives the system's own tools wrote
      (Data/Tests/Zip): Info-ZIP with deflated, stored and empty entries, one stored outright, and
      Python's zipfile for the escape, the damaged entry and the 1000 byte comment. Reading a real
      archive is the point: a hand-built one would only prove the reader agrees with itself
- [x] `Messaging` (215 code, 161 tests)
- [x] `Lod` (85 code, 60 tests)

### Wave 4: 26 of 26 (44,696 code, 18,114 tests)

Vulkan first, and the wave holds 28 modules. `RHI.DX12` (8,593 code, and NO tests of its own)
and `RHI.WebGPU` (6,718 code, 2,790 tests) were DEFERRED and are now in hand, their bindings
having landed under decisions 22 and 23: both landed 2026-12-08, so all three backends are in.
`RHI.Validation` comes with Vulkan, because it is how both get checked.

- [x] `RHI.Vulkan` (8,945 code, 822 tests). The backend: instance and adapters, the logical
      device and its queues, every resource, the descriptor layer, five kinds of pipeline, the
      command and pass encoders, render bundles, the transfer batch and the swap chain. 81 cases
      against the real driver on this machine, the Beef's 70 plus eleven, with 0 skipped: a
      compute shader reads what a transfer batch staged and returns it doubled, a mip chain is
      generated and every level ends in one layout, acceleration structures build at both
      levels, and a cleared target reads back pixel for pixel. The integration suites, which
      ask the GPU to render rather than only to create, add nine more: the readback substrate,
      and the eight swapchain cases against a real window now that `Shell.SDL3` can open one
- [x] `RenderGraph` (4,165 code, 2,456 tests). The frame's work declared as passes with their
      resource accesses, from which the graph builds the dependency edges, culls what nothing
      consumes, sorts what is left, pools the transient targets, inserts the barriers and records
      the pass bodies. 137 cases, the Beef's 137 file for file and case for case, and all but the
      execution and profiler suites need no device at all, which is what a compile that takes no
      encoder buys: culling propagated backward through a chain, a cycle refused rather than
      partly run, a reader of a range written in parts ordered after every part's writer, the
      subresource tracker diverging and collapsing back, one barrier per layer while the layers
      disagree and one again once they do not, and an imported target taking its final state right
      after its last pass rather than at the end of the graph
- [x] `Audio` (4,056 code, 1,695 tests; measured 3,735 code and 2,482 test lines). In two layers.
  - [x] the value types, the bus naming, the reverberator and the codec seam: the five enums, the
        bus settings, named buses and layout, the play parameters, the voice handle and status, the
        engine settings, `AudioBusNames` (the shared seam three readers use: applying a layout,
        validating a cooked one, and addressing a bus by string), `FreeverbState` (eight damped
        combs into four allpasses per channel, pure maths with no backend near it) and
        `AudioCodec` over miniaudio. 20 cases, the Beef's own. The codec and `AudioClipMetadata`
        have since moved upstream into `Audio.Codec`, a library of its own with no device (still
        namespace `Diligent.Audio`, so callers are unchanged), its suite `Audio.Codec.Tests` with
        them: 10 cases, the 8 moved plus one over each container a cooked clip keeps
        (`Data/Tests/Audio`, made by its `make-fixtures.sh`) and one over `AudioStreamDecoder`
        (a container a piece at a time, from memory or an owned stream, and a seek to a frame).
        miniaudio's wasm archive item moved with it, the lowest module that links it. The stream
        decoder hands miniaudio a GCHandle as its callbacks' user pointer where the Beef cast
        `this`, its callbacks `[UnmanagedCallersOnly]` statics, and holds its bytes as a
        `ReadOnlyMemory<byte>` where the Beef kept a span; it is IDisposable where the Beef had a
        destructor, and an owned stream that is IDisposable is disposed on close
  - [x] `AudioClip`, `SoundCue` and `AudioEngine` (2,588 lines), across seven partial declarations
        on the Beef's own section seams: the fixed voice pool with generation checked handles,
        priority stealing with a distance tie break and a bounded dying list, the recent play
        merge, the bus graph and its effect chains, named custom buses reconciled BY NAME across a
        layout rebuild (a kept bus updating in place, a removed one handing its voices back alive),
        run and scene groups with their lazily made children and the gains that flow down them,
        the music slot per run, and the headless pump that makes all of it deterministic without
        a device. 51 cases, the Beef's own, for 71 in the suite. Since reworked upstream: the
        mixer runs over an audio backend's output (`IAudioOutput`, a node graph of groups,
        filters, a delay, a DSP stage, a splitter and voices), `MiniaudioBackend` its first
        backend holding all of the mixer's miniaudio contact, `AudioBackends` the registry, and a
        streamed or compressed clip decoded ahead of its voice into an `AudioPcmStream` filled
        by a job on the global job system. The file system bridge, the resource manager and
        `AudioEngineSettings.FileSystem` are gone, and with them the stream name case: 68 in the
        suite, `AudioBackendTests` the Beef's 6 new cases. Since split upstream: the backend
        interface, the registry and the attenuation model are `Audio.Backend`, which a backend
        links with no library in it, and miniaudio is `Audio.Miniaudio`, registered by
        `MiniaudioAudioBackend.Register`. `Audio` links no audio library and opens only the active
        backend, with none registered no audio; the default application registers miniaudio when
        nothing has, and each suite that opens an engine itself registers it from a
        `[ModuleInitializer]` (`SuiteAudioBackend`), where the Beef used an `[AlwaysInclude]`
        static constructor: 70 in the suite. NOW THE AUDIO PLUGIN'S FOUNDATION PART
        (`Plugins/Audio/Audio.Foundation`, `Audio.Resource` folded into it under `Resource/`, the
        two suites one as `Audio.Foundation.Tests`, 82 cases), with the plugin's project settings
        (`AudioSettings`, the default bus layout); miniaudio is the `audio_miniaudio` plugin's
        Foundation part (`Plugins/AudioMiniaudio/AudioMiniaudio.Foundation`), and the default
        application registers no backend any more. `Audio.Backend` and `Audio.Codec` stay in the
        engine, namespaces unchanged
      Divergences. The backend's DSP stage and stream voice reach their managed object through a
      `GCHandle` the node holds, their callbacks `[UnmanagedCallersOnly]` statics, the shape the
      physics world needed for the same two reasons. `IAudioOutput` and `IAudioBackend` are
      INTERFACES where the Beef had abstract classes, as `IStream` is, and CA1716 renames four of
      the output's members: `SuspendDevice`, `ResumeDevice`, `StartNode`, `StopNode`, and
      `Connect`'s `source` and `target`. A decoded clip's frames are PINNED arrays rather than the
      Beef's lists, because the output holds them by reference and a managed array may move
      under it. The suite RUNS ONE CASE AT A TIME (`Parallelism.cs`): the backend registry and
      the global job system are process wide, as the Beef's were. `AudioClip` is IDisposable where the Beef had a
      destructor, so its ForgetClip hook runs on disposal; the engine also forgets every clip at
      shutdown, so a missed Dispose costs a registration held until then rather than a dangling
      read. The reverberator's `volatile float` fields become plain fields read and written through
      `Volatile`, C# forbidding a volatile float. `AudioBusNames.NameOf` grows a default arm
      answering the empty name, C# having no exhaustive switch over an enum
- [x] `Input` (3,636 code, 2,639 tests). Named actions over physical bindings: the map and its
      sets as pure data, the flat Binding record each source reads its own fields out of, the
      serialization and validation both halves of the asset path share, the rebind capture and the
      player's overrides, the names a HUD prompt and a rebind screen both render through, the input
      kind tracker, the scripted timeline a playtest is driven by, and the runtime that evaluates
      the lot once a frame. 92 cases, the Beef's 92 file for file and case for case, every device
      synthetic so none needs a window or a GPU: a diagonal normalised, a circular dead zone
      rescaled rather than clipped, a modifier group satisfied by either side, held suppression
      latching across a modal boundary in both directions, the four press shapes, a floating touch
      stick anchored on the finger and kept against a second one, and an edge seen exactly once in
      the first fixed step of a frame
- [x] `RHI.Validation` (2,807 code, 530 tests). The transparent layer over any backend: it
      forwards everything, changes no result, and reports what a backend would answer with
      undefined behaviour or a hang. Nineteen files for the Beef's nineteen: the wrappers from
      backend down to each encoder, the per handle tracking that names a stale or leaked resource
      by the label it was created with, and the log the rules are asserted through. 45 cases, the
      Beef's 45 file for file and case for case, over the Null backend because the layer must be
      transparent and what sits under it should do nothing interesting: a correct sequence reports
      NOTHING, storage on CPU visible memory refused because a DX12 upload heap cannot allow
      unordered access, a draw without a viewport refused where a bundle's is not, a statistics
      query that will not nest, the acquire, present and resize cycle, and a present forwarded the
      UNWRAPPED queue because a real backend casts it to its own type
- [x] `Materials` (2,572 code, 589 tests; measured 2,403 code and 1,331 test lines: the ledger's
      test figure was out by more than half). COMPLETE, 58 cases, the Beef's 55 plus three, in two
      layers.
      The VOCABULARY, the declared property model, the predefined vertex layouts and the PIPELINE
      KEY first. PipelineConfig is the seventh site of the `default` versus `new` trap and the
      worst so far, because it is a CACHE KEY: nine of its fields have a non-zero default, so a
      defaulted one is a different pipeline from the one the writer meant (no vertex layout, no
      culling, depth disabled, no colour target) and a cache would serve it. It gets an explicit
      parameterless constructor, as RHI's RenderBundleDesc has, and a case of its own asserting
      that `default` is NOT the constructed one.
      Then the MATERIAL, its instances, the builder, the presets and the SYSTEM that infers a bind
      group layout from a material's declarations. That inference is the module's whole idea: a new
      material with a custom shader declares what it has and the layout follows, so the renderer
      does not change.
      Seven divergences. `HashCode` is `ContentHash`, still a ulong because it is the pipeline
      cache's 64 bit key, with GetHashCode folded down from it; `[Commutable] operator==` becomes
      IEquatable with the four members C# expects. VertexLayouts hands back ReadOnlyMemory over
      static readonly arrays where the Beef returned a Span into a static fixed buffer: read only
      because nothing stopped a caller writing through the shared table, and Memory rather than
      Span because VertexBufferLayout STORES what it is given. A def's Name and the effect group's
      property names were VIEWS into the owner's storage, with the Beef warning that a def
      outliving its material dangles: a C# string is a reference the collector keeps alive, so
      both of the port's stable-backing lists are gone, and Clone's pointer comparison that
      re-pointed a copy's config at its own name storage is gone with them. The default texture
      OWNERS were SharedObject references with AddRef and Release; holding the reference is
      keeping the owner loaded, which is the THIRD site to retire the count and the third to need
      nothing in its place. MaterialInstance and MaterialSystem both told their sink or tore down
      their device state in a DESTRUCTOR, which a C# finalizer may not do (another thread, no
      ordering, no touching other managed objects), so both are IDisposable, as decision 14 set
      out. The presets' Float4 defaults move into OVERLOADS, because a C# optional parameter takes
      only a constant and the only Float4 constant is its zero value: a sentinel in the body would
      have made the Beef's opaque white and opaque black unreachable as explicit arguments.
      MaterialBuilder.Build still EMPTIES the builder, and a second call now throws rather than
      dereferencing null.
      The MaterialInstance note about what a reference counted material would have given a
      renderer is rewritten rather than copied: half of it (the material cannot be freed under the
      instance) is the collector's now, and half (the GPU side needs both the bind group and the
      uniform buffer detached before the product goes) is unchanged, because the collector has no
      opinion about GPU memory.
      Three cases beyond the Beef's: the `default` pipeline config, the depth stream keeping the
      full mesh layout's shader locations, and Build refusing a second call
- [x] `Shell.SDL3` (2,288 code, 719 tests). The desktop backend: the shell and its event pump,
      the window manager with its screens and capabilities, the window (native handles, software
      present, icons, geometry), the input manager and its keyboard, mouse, touch and gamepad
      devices, the scancode table, and the file dialogs. 30 cases, the Beef's 30 case for case,
      run headlessly through SDL's dummy video driver: synthetic events pushed at the real pump,
      so the mapping and the fold into each frame's snapshot are both covered. The suites found
      two real faults, one in the binding and one in the shell, both in the rows below
- [x] `Fonts` (2,041 code, 666 tests). The font, atlas, baker, parser, service and shaper
      seams, the value types layout is built out of, the cluster based helpers an editable text
      control asks of a laid out line, the process wide registries, the font cache and the scaled
      views that let one distance field bake serve a whole interface. 61 cases, the Beef's 42 plus
      nineteen, most of them on `ClusterTextShaper`: the Beef left its hit testing, caret
      placement, selection rectangles, bidi line and font itemisation to the TrueType backend's
      suite a module away, and they are both the most intricate arithmetic here and the part C#
      re-expressed in spans and list indices, so they are tested where they live. Text is UTF-16
      throughout, so the Beef's byte offsets are code unit offsets; clusters still count
      codepoints and nothing above this changes unit.
      One divergence in the suites: the TWO that read the process wide bidi resolver share an
      xunit collection. `BidiResolverFactory.Resolver` is one slot for the whole process, which a
      host installs at start up; the Beef ran its tests one at a time, so the suite that installs
      one and takes it out again could not be seen by the suite that asserts none is installed.
      xunit runs test CLASSES in parallel, and under a loaded full run they met.
- [x] `Content` (1,895 code, 1,608 tests). The content database: groups as directories, instances
      as envelopes, data streams as sidecars, the scan that reads headers alone, the refresh a
      watcher drives, and the layered view an editor reads its cooked products through. 40 cases,
      the Beef's 39 plus the fixed step's bounds. It found a defect in the ported Core:
      `MoveFile` could not move a DIRECTORY, where the Beef's one-line `File.Move` was the
      platform rename and moved either, so a content group's rename silently did nothing. Fixed
      in Core with a case of its own
- [x] `Mcp` (1,429 code, 820 tests; measured 1,678 code and 1,061 test lines). COMPLETE, 40
      cases, the Beef's 40 case for case, in two layers.
      The VOCABULARY, the schema builder and the PATH POLICY first. The policy is the security
      boundary of the whole MCP surface: every path argument used to be taken as given, so an
      agent could be led to write a screenshot over any file or import one from anywhere. It
      allows the open project, the folders the user approved for that project, the user data and
      temp folders, and the folders the user named, and nothing else; paths are compared by their
      text, so a link inside an allowed folder can still lead out of it, which the comment says
      rather than pretending otherwise.
      Then the SERVER: JSON-RPC 2.0, the MCP lifecycle, the tool and resource registry, and the
      schema validator. Three behaviours carry the file. A tool may answer NOT FINISHED and be
      re-entered with the same line every pump, each call keeping its own state across its
      re-entries and known by the transport's id, so two identical calls in flight from two
      agents do not share one; the observer hears such a call Started once, then Finished or
      Abandoned, under one serial. Changes to the tool table made by a running handler WAIT until
      it returns, because applying them in place deleted the running tool under its own handler
      (a project open loads plugins that register and unregister tools), while HasTool answers as
      the table will stand. And the validator refuses an UNDECLARED field at any depth, naming it
      by path and listing what the tool takes: a misspelt argument silently ignored is a call
      that does something other than what was asked.
      Four divergences, three from one root. Tool and Resource each carried a Context field,
      OWNED, because a Beef closure has no destructor and could not free what it captured; a C#
      lambda's captures are the collector's, so both fields are gone, and McpHostInfo's State
      class with them. A finished call's state was deleted, so a tool put its cleanup in its
      state's destructor; here the server disposes a state that is IDisposable and one holding
      only managed memory needs nothing. ToolOutcome loses its implicit conversion from bool,
      which let a handler that answers at once write `return true`: C# cannot add a conversion to
      an enum, so a handler names the case or calls ToolOutcomes.From(answered). And
      ITransport.ReadLine returns the line or null at end of stream, where the Beef filled a
      caller's String and returned a bool
- [x] `Http` (1,402 code, 639 tests; measured 1,420 code and 796 test lines). COMPLETE, 24
      cases, the Beef's 24 case for case, in two layers. The PARSER, an incremental HTTP/1.1 reader for a request or a
      response, which is the piece that has to survive whatever a peer sends. A STRICT SUBSET on
      purpose: a chunked REQUEST fails rather than being half supported, because a wrong body
      boundary is worse than a refusal. The cases are all about hostile or awkward input, and the
      hardest is the framing: the whole wire is parsed again a BYTE AT A TIME and three bytes at a
      time, which is what catches an accumulate-then-scan parser. A head past 16 KiB is refused so
      an unauthenticated peer cannot make a server buffer without bound; a Content-Length past the
      cap is refused from the header ALONE, before a body byte is buffered; an over-read past the
      declared length is dropped rather than kept; a 1xx interim response is passed over for the
      real one after it, where taking it as the answer once meant a server's 100 Continue ended
      the parse and the real response was never read; and Consumed reports what belongs to the
      message, so a WebSocket's first frames arriving with the upgrade's head can be handed on.
      17 cases, the Beef's 17.
      Then the SERVER, the CLIENT and the SSE stream, over real loopback sockets. The server is a
      PUMP model and single threaded by contract, so every case runs the client on a worker and
      pumps from the test thread. Two behaviours are the interesting ones. A handler may answer
      NOT YET (null), which keeps the request pending on its connection and asks the handler again
      every pump with the SAME request, kept sequence and all: what an MCP tool waiting on a
      background cook needs, and the case pins that it is counted answered once, when it finally
      answers. And a pending request that will never be answered is reported to an abandon
      handler, whether its peer left while waiting or the server stopped, so a host can release
      what it was holding. An event stream response writes the stream headers and hands the
      connection over rather than closing it. 7 cases, the Beef's 7, stable over 10 consecutive
      runs
- [x] `Shaders.System` (1,304 code, 952 tests). The layer above the stateless compiler: the
      variant cache that compiles on demand or serves prebuilt blobs, the pull seam a provider
      implements, the development file provider that doubles as the compiler's include resolver,
      and the host that makes the pack versus development decision once for every consumer. 28
      cases, the Beef's 28 file for file and case for case, over the Null backend's device so
      they need no GPU: a request canonicalized against the stage's declared mask the same way
      on both paths, a failed variant remembered until its source changes, a registered source
      beating the pack and an empty one served from it, hot reload through a real change source
      including an include edit that rebuilds everything, and the dist root whose only Shaders
      content is the pack entering pack mode while a stage file beside it goes back to
      development
- [x] `Shell.Web` (1,230 code, 0 tests; measured 2,187 code and 827 test lines). The browser
      shell: one HTML canvas as the window, and the DOM's own events behind the Shell
      interfaces, over emscripten's html5.h. 134 cases, NONE of them the Beef's, which had no
      suite at all; see the note on what they can reach.

      THE STRUCTS WERE CHECKED AGAINST THE EMSDK'S OWN html5.h, not transcribed from the Beef,
      because the browser writes them and hands over a pointer: every field, and
      EM_HTML5_SHORT/MEDIUM/LONG_STRING_LEN_BYTES at 32, 64 and 128, matches field for field,
      the deprecated `canvasX`/`canvasY`/`padding` of the mouse event included.

      EVERY C `bool` IS A `byte`. html5.h declares them as C's one byte `bool` and C#'s is not
      blittable: it marshals as a four byte Win32 BOOL by default, and `[UnmanagedCallersOnly]`
      refuses it outright, which is what all nine listeners are. `EM_BOOL` returns and the
      `useCapture` arguments go the same way, at the cost of `!= 0` at the read sites.

      THE LISTENERS REACH THE MANAGER THROUGH A GCHANDLE. The Beef passed
      `Internal.UnsafeCastToPtr(this)` as userData, which a tracing collector cannot be given:
      the browser keeps that pointer for the life of the listener, across any number of
      collections. One `GCHandle.Alloc` per manager, its IntPtr as the userData, and the handle
      is what Dispose frees, which is why the manager and the shell are `IDisposable` where the
      Beef had destructors.

      THE SELECTOR IS PINNED UNMANAGED MEMORY. `NativeWindow.Window` is the canvas CSS selector
      and the WebGPU backend keeps it, so a managed string's address will not do: the window
      copies it once into `NativeMemory` and every caller gets that same pointer, freed on
      Dispose.

      ONE DEFECT FIXED RATHER THAN CARRIED, and it would have killed the sample. `PollGamepads`
      now gates on `emscripten_sample_gamepad_data`'s own result. `emscripten_get_num_gamepads`
      reads `JSEvents.lastGamepadState`, which sampling creates; where sampling FAILS (a browser
      with no Gamepad API, or any host without `navigator.getGamepads`) that field stays
      undefined and the getter throws a JS TypeError that takes the WHOLE MODULE down. The Beef
      discarded the sample result and trusted the negative return its own comment documents,
      which emscripten does not give. Measured, under node: the module died with "Cannot read
      properties of undefined (reading 'length')".

      WHAT THE 134 CASES CAN REACH, and it is half the module. Every emscripten call is behind an
      `OperatingSystem.IsBrowser()` guard, the run time split this port uses in place of
      `#if BF_PLATFORM_WASM`, so a desktop run reaches none of them. What is covered is the pure
      logic: the DOM code to KeyCode table (the largest single piece, and the one where a
      mistake is SILENT), the per frame latches and their edges, the standard mapping's button
      and axis tables, the window bookkeeping, the refusals and the clipboard. What is NOT
      covered is every listener and poll, and the sample is what exercises those.

      A LINK CHECK STOOD IN for what tests cannot reach, and it found the constraint below. A
      throwaway browser-wasm app referencing this shell was published and run under node: 21 of
      the 25 declared entry points reached the generated pinvoke table and resolved, the four
      absent being the two the frame loop uses (they belong to `Runtime.Web`, which is not
      ported, so this shell declares but never calls them), `emscripten_set_canvas_element_size`
      behind an uncalled setter, and `emscripten_set_focus_callback_on_thread`, which the Beef
      declares and never registers either.

      A WEB BUILD MUST BE AOT COMPILED, which is the finding that matters most here and was not
      guessable. The listener registrations pass a FUNCTION POINTER, and Mono's interpreter has
      no interp-to-native trampoline for that signature: an interpreted build aborts inside the
      first registration with `aot-runtime-wasm.c <disabled>` and no managed exception to catch.
      With `-p:RunAOTCompilation=true` the same call is made and answers. Bisected shape by
      shape: a double return, an enum return with pointer arguments and double pointer arguments
      all work interpreted; the function pointer argument is the one that does not. The spike of
      decision 25 proved reverse P/Invoke with a two argument shape and so did not catch this.

      NODE CANNOT GO FURTHER THAN THAT. The registrations that remain read the DOM
      (`emscripten_set_pointerlockchange_callback_on_thread` reaches `document.body`), and node
      has neither `document` nor `window`, so it throws for the host rather than for anything the
      shell did. The DOM half wants a browser, which is what the sample is for.
- [x] `Image.DDS` (1,061 code, 500 tests). The DDS container under both header forms, the
      legacy FourCC one and the DX10 extension that NAMES the DXGI format: parsed as it stands
      keeping the payload bytes layer major, any level decoded to an Image through bcdec, and the
      DX10 form written. A header only read (`ReadDdsHeader`) costs 144 bytes rather than the
      file, which on a project of a few hundred textures is the difference between a few hundred
      bytes and gigabytes. 13 cases: the Beef's 12 case for case, plus one for the header only
      path, which the Beef declared and left uncovered
- [x] `RHI.Null` (1,019 code, 932 tests). The headless backend: real objects holding no GPU
      state, a buffer on real CPU memory that maps and round trips, a swap chain that cycles its
      index, and a queue that completes work as it is submitted. 44 cases, the Beef's own. Brought
      forward out of order because EVERY GPU side module's tests need it: VG.Renderer's three
      suites are written against it, and the backends, the validation layer and Render's will be
- [x] `Texture.Compression` (864 code, 428 tests; measured 757 code and 559 test lines, 936 and 665
      in C#). COMPLETE, 12 cases, the Beef's 12. The format POLICY (what a source is for plus what
      the target can decode gives a cooked format, with the small texture and authored None escapes,
      a normal map on BC7 rather than channel dropping BC5, and a packed mask kept off BC4 by the
      channel sniff) and the encoder dispatch: BC1 to BC7 through bc7enc block by block, with the
      block ROWS optionally fanned over the job system, ASTC through astcenc as a whole image, and
      BC6H through the engine's OWN mode 11 encoder, since nothing vendorable writes one.
      THREE DIVERGENCES. The BC6H encoder's fixed arrays are `[InlineArray]` structs and its bit
      writer takes the output span per write, where the Beef held a pointer; the block rows encode
      into an ARRAY that is copied into the output list once, because a List's storage cannot be
      written by several workers at a time through CollectionsMarshal and keep the Beef's guarantee
      that the fan out is byte identical; and the ASTC paths copy the source span into a pinned
      array, a ReadOnlySpan having no address to hand to the codec's slice pointer table.
      `[Scriptable]` and the static field reflection on the two enums are gone with the script
      surface, `Enum.GetNames` being what an import setting reads now.
      The module is `Diligent.Textures.Compression` under the `Texture` to `Textures` segment
      rename: it was first written as `Diligent.Texture.Compression`, which put the forbidden
      `Diligent.Texture` namespace back and would have shadowed the `Texture` type for everything
      under it. Renamed before the next module needed that type.
- [x] `Xml.Serialization` (802 code, 571 tests). The XML backend for Core's serializer contract,
      the first text one: typed tags, keyed fields, hex blobs and the unknown-section passthrough
      that lets a payload this build cannot instantiate survive a load and save. 24 cases, the
      Beef's 23 plus one for a file cut short, which the Beef's context handled and did not test
- [x] `Run` (583 code, 332 tests). A run's id, state machine, event bus, the services it holds by
      type (owned, borrowed, per session), the deferred mutations its scripts queue, and the
      registry that announces every transition. 10 cases, the Beef's 9 plus one for an unbalanced
      Leave, which the Beef asserted and a release build dropped
- [x] `Net.Tls` (547 code, 0 tests; measured 682 code lines). COMPLETE, and no tests, as the
      Beef has none: it is the SEAM a backend plugs into. A session is a byte engine that never
      touches a socket, so any transport carries it, two sessions wired together run a whole
      handshake headlessly, and a backend is only the crypto. With it the trust configuration
      and the two byte streams the HTTP and WebSocket clients are written against once, for
      http and https alike. `Net.Tls.MbedTLS` is the backend, and waits on the mbedtls binding.
      Four divergences.
      THE WINDOWS ROOT STORE IS READ THROUGH `X509Store`, which retires the Beef's three crypt32
      imports and its `CertContext` struct: the same trade the QueryPerformanceFrequency row
      records, .NET having the facility. The platform is asked at RUN TIME, as the host platform
      tag row sets out, with Android before Linux.
      `TlsSystemRoots.Load` ANSWERS where it looked rather than filling an optional string the
      caller owned.
      A session and both streams are IDISPOSABLE where the Beef's destructors freed what they
      owned: a backend's session holds native crypto state, and a stream owns its socket.
      A root in DER is a `byte[]` rather than a list of lists: nothing appends to one after the
      store hands it over.
- [x] `Shell.Null` (402 code, 366 tests; measured 493 code and 439 test lines). A shell with no
      operating system behind it, and the module seven other suites were waiting on. Headless does
      not mean inert, which is the whole point of it: window creation, the deferred destroy and
      flush, main window tracking by id so destroying it never promotes another into its place,
      the close handler's veto, an in memory clipboard that really round trips, devices that
      report nothing but always answer, and dialogs that call back at once with nothing rather
      than never answering. It is also the REFERENCE for what a real backend owes, so what its
      tests pin is every backend's contract. 19 cases, the Beef's 19 case for case
- [x] `VFS.Pak` (381 code, 293 tests; measured 384 code and 420 test lines). COMPLETE, 10
      cases, the Beef's 10. The archive format, the read only filesystem over one (including a
      pak lying inside a larger file, as a game's does in an Android APK), and the offline
      builder. Its own project so a compression codec never pulls into the core VFS.
      Three divergences. The format constants were a namespace scope `static {}` block, which C#
      has no counterpart for, so they are a static class as the rest of the port does it.
      `PendingEntry` was `IDisposable` to free the locator and bytes it owned, and is a plain
      record here. And the two IFileSystem members take `path` rather than `locator`, the
      interface naming it so, which CA1725 is right to insist on.
- [x] `Profiler.Capture` (373 code, 248 tests), as `Diligent.Profiling.Capture`. A capture of
      the next few seconds: arm the profiler, let the time run, wait GpuGraceFrames more for the
      last frames' GPU passes to arrive, then write the frames as a profile stream and as Chrome
      trace JSON beside it for Perfetto. 5 cases, the Beef's 5, and the strongest is that the
      Chrome JSON exported from a capture READ BACK off a stream is identical to the JSON from the
      live source, so the stream round trip loses nothing the export can see
- [x] `Texture` (325 code, 112 tests). The CPU side staging description, the pixel format to
      GPU format bridge, and the sampling, wrap and shape enumerations a cooked texture stores.
      19 cases, the Beef's 18 plus the format sweep below
- [x] `VFS.Zip` (244 code, 197 tests). The zip as a read-only VFS backend over one folder of
      it: a stored entry read IN PLACE as a region of the archive file, so a game's pak inside an
      APK is never copied whole, and a deflated one inflated on open. 2 cases, the Beef's 2: the
      backend's own surface against what the zip reader extracts, and the same folder mounted in a
      VirtualFileSystem answering as any other backend does
- [x] `RHI.TestSupport` (194 code, 0 tests). Device creation and colour target readback for
      the backends' render suites. NO tests of its own, as the Beef has none: it is the plumbing
      those suites are written in, and the Vulkan backend's are what exercise it
- [x] `Model.IO` (131 code, 0 tests; measured 131 code and 210 test lines, the row's nought
      tests being wrong: Sedulous carries a 182 line suite for it). COMPLETE, 8 cases, the Beef's
      8. The loader seam: a format specific loader registers itself and the registry dispatches
      by file extension, so a caller loads a model without naming a format.
      `Diligent.Models.IO` under decision 19's rename, which this module is what forced.
      Three divergences. `GetExtension` ANSWERS a slice of the path rather than appending to a
      string the caller owned: the answer is always a run of the path, so there is nothing to
      allocate.
      There is no `ModelData` alias. The Beef needed one because inside `Sedulous.Model.IO` the
      bare name `Model` resolved to the enclosing namespace; the rename retires that segment, so
      the type is named `Model` here as it is everywhere else.
      `SupportsExtension` takes a span, which is what GetExtension now answers with, and the
      parameter is `extension` rather than the Beef's `@extension`: it is not a C# keyword.

### Wave 5: 16 of 16, COMPLETE (18,731 code, 13,134 tests)

- [x] `VG` (6,426 code, 3,552 tests). Ported in four layers rather than as one commit, as
      `Core` was: the module is 44 files and 6,380 lines of Sedulous with 5,739 of tests, which is
      the largest in the port after Core. 271 cases, the Beef's 265 plus six.
  - [x] the value types: the eleven enums, the vertex layouts and their strides, the command and
        state records, the border and radius descriptors, the stroke style, the gradient stop,
        the text effects, the gradient spread and stop interpolation, and the Bezier maths
        (evaluation, length, adaptive flattening, the SVG endpoint arc conversion). 34 cases, the
        Beef's 31 plus the spread method's own sweep, which replaces the compile time
        exhaustiveness its switch had, and two on the box descriptors' value equality
  - [x] paths: the immutable path and its iterator, the builder, the flattener, the common
        shapes and the dash generator. 53 cases, the Beef's 51 plus the fill rule's own sweep and
        a path's instance id, which the tessellation cache keys on. `CachedPath` and `PathCache`
        went to the tessellation layer instead, since both call the tessellators
  - [x] fills and tessellation: the fill seam and its four implementations, the ear clipping
        triangulator with its hole bridging, the fill tessellator with its analytic fringe, the
        stroke tessellator with its joins, caps and dashing, and the tessellation cache. 75
        cases, the Beef's 74 plus the gradient tessellation mode's own sweep. `ClipPathManager`
        went to the context layer instead, since it emits into a `VGBatch`
  - [x] the context: the batch and its layer records, the clip path manager, and `VGContext`
        itself: 3,120 lines, the largest file in the port, kept as one file as the Beef has it.
        109 cases, the Beef's own, translated one for one
- [x] `Runtime` (2,229 code, 2,319 tests). The subsystem manager and its lifecycle, the plugin
      manifest and its checks, the project's entries and their settings, the loader's recording
      and the host that decides what a project enables; a dependency names a plugin or a slot,
      met by whichever plugin provides it (manifest version 2, version 1 still reads), and where
      a binary's plugin packages are (PluginPackages). 62 cases,
      the Beef's 56 plus the port's own: the part kinds parsed exactly, the host platform tag,
      and the ones that pin the clean break: a
      manifest the BEEF engine wrote is refused, and the engine's own packages' manifests read as
      they stand, each re-stamped with this build's envelope id as its plugin's rows landed (the
      Navigation.Pipeline row, where the one that was missed turned up)
- [x] `Resource` (1,753 code, 2,576 tests). The resource manager: handles, factories, dependency
      edges, the two stage asynchronous load, the graveyard, the unused sweep and the composition.
      74 cases, the Beef's 71. This is where decision 14's deferred question came due, and the
      answer is below: deterministic DISPOSAL for products, an explicit hold count on the one type
      that needs one, and a disposed handle reading as gone
- [x] `Net.WebSocket` (measured 1,673 code, 1,355 tests; 1,875 and 1,220 in C#). COMPLETE but
      for the TLS cases, ported in three layers as `Scene.Resource` went: the codec and the
      handshake, then the server gateway and the hybrid socket, then the client socket. WebSockets
      are how a browser build joins a game, since a browser cannot open a raw UDP socket, and the
      hybrid socket is the point of the whole module: one datagram socket carrying both native UDP
      peers and browser websocket peers, so the session, reliability and replication layers above
      cannot tell them apart and need no branch of their own.
      ALL 42 OF THE BEEF'S CASES, the TLS half of `WssTests` included since `Net.Tls.MbedTLS`
      landed the same day: a TLS client upgrading through the gateway and exchanging frames both
      ways, a plain client refused by a TLS gateway, a key that does not load leaving the gateway
      closed and saying why, a client joining over wss with the host's certificate trusted, and
      the three ways a wss join is refused. They live in `WssTests.cs` beside the suite that
      needs no backend.
      Layer one's divergences.
      SHA-1 AND BASE64 ARE .NET's, and the Beef's 147 hand rolled lines are gone. It rolled them
      on the grounds that both are tiny, fixed by the RFC, and that the accept value is an ECHO
      rather than a secret; none of that survives a platform shipping `SHA1.HashData` and
      `Convert.ToBase64String`, which are the same two functions. The accept value needs SHA-1
      and no other hash, so `CA5350` is suppressed on `ComputeAccept` with the Beef's own
      reasoning as the justification. Their two vector tests are KEPT, now over the .NET calls,
      because what they pin is which encoding a browser will accept: standard base64 with
      padding, never base64url.
      `ComputeAccept` and `Validate` ANSWER rather than fill: a returned string, and an
      `out string outKey`, where the Beef appended into caller owned `String`s.
      The frame parser's masking key is ONE `stackalloc` outside the decode loop, cleared each
      time round. Beef declared `uint8[4] key = default` per iteration; a span allocated per
      frame in an unbounded loop is a stack overflow a peer can provoke by sending enough frames
      in one read, which is what CA2014 names. Clearing it each time is what keeps an unmasked
      frame XORing against zeroes.
      Layer two's divergences.
      THE GATEWAY AND THE HYBRID SOCKET ARE DISPOSABLE. The Beef closed each client's stream in
      the gateway's destructor and let the listener's own destructor run; both hold a socket, and
      a gateway a test lets go without closing its listener leaves the port bound for the rest of
      the process. The hybrid socket disposes both halves for the same reason.
      The gateway's `Failure` is READONLY and its clients' streams are closed through one
      `Client.Close`, which the drop loop and Dispose both call: Beef had the stream's own
      destructor for that, and it ran whether the connection had been closed or not.
      `ReliableConfig.Create()`, not `default`, for the client cap. Beef's `ReliableConfig()`
      ran the struct's field initialisers; `default` would give a cap of nought, which the
      `Math.Max(count, 1)` in SetMaxClients would hide into a one client gateway. The same
      `default` versus `new` trap as everywhere else in the port.
      Layer three's divergences.
      THE BROWSER CLIENT IS `ClientWebSocket`, NOT A BINDING, for the reason the browser HTTP
      backend is .NET's HttpClient: the Beef declared its own slice of emscripten's websocket.js,
      six entry points and four event structs that had to match the emsdk field for field, and
      `ClientWebSocket` IS the browser's WebSocket on a browser build. Where .NET has the
      facility, the binding goes. The CONTRACT is kept, because that is what a session sees: open
      before the handshake completes, a send before it queues, received frames wait for a Receive,
      and a stray text frame is ignored.
      Its queues are LOCKED where the Beef's were not. Emscripten's callbacks ran on the browser's
      event loop, which is the frame runner's thread, so the Beef needed no lock; a task
      completion can land on any thread.
      `WebSocketClientSocket` IS ONE PUBLIC TYPE OVER TWO IMPLEMENTATIONS. Beef had one type with
      two `#if` halves and compiled one of them; this assembly ships both and picks on
      `OperatingSystem.IsBrowser()`, so the halves are an internal `IWebSocketClientTransport`
      behind the one type a caller names. The run time branch is the rule everywhere else in the
      port, and keeping one public type is what stops `Net.Manager` caring.
      The native half's received datagrams are BYTE ARRAYS, not pooled lists. The Beef nulled each
      slot before handing its payload on, because its list was not compacted until it drained and
      a destruct part way through would otherwise free an entry twice. There is nothing to free
      here, so the head index is all that is left of that dance.
- [x] `Fonts.TrueType` (1,644 code, 846 tests; measured 1,512 code and 1,742 test lines). The TrueType, OpenType and collection backend over `stb_truetype.Net`: the parser, the glyph index packer, the coverage atlas, the baker, the basic shaper and the font service. 66 cases, the Beef's own, against the Roboto the engine ships, because what is under test is the parsing of the name, glyph and kerning tables and a synthesised fixture would only have the shapes it was built with
- [x] `Graphics` (1,113 code, 491 tests; measured 842 code and 508 test lines), with
      `Graphics.Null` (29 lines, a row this ledger never had). The presentation layer over the
      RHI: the shared GPU created once for the whole application, one render window per shell
      window, and a frame's hand off to whatever draws into it. The HOST owns acquire, fence
      synchronisation, submit, present and the backbuffer's state transitions, and a consumer
      records content and nothing else, which is the split that lets a UI, a sample and a renderer
      share one presentation path. The behaviour worth having is all in the recovery: a swap chain
      out of date AT THE SAME SIZE is made again rather than failing every acquire forever, a
      rebuild that fails keeps the old chain and is tried again next frame, a present mode the
      device refuses leaves the window in the mode it had rather than dark, and a frame reports the
      BACKBUFFER's size rather than the window's, since a viewport outside the attachment drops the
      whole command buffer on WebGPU. 19 cases, the Beef's 19 case for case, all headless over the
      null RHI and the null shell
- [x] `Http.Client` (measured 1,121 code, 700 tests; 1,379 and 734 in C#). COMPLETE, 21 of the
      Beef's 23 cases. The game facing HTTP client: GET, POST and any method; bodies by
      Content-Length, chunked or until close, kept or streamed to a request's OnHead and OnBody;
      redirects within a limit, an https request never followed to http, and credentials dropped
      on a hop to another origin; a timeout over the whole request; cancel; a cap on the
      response's size; and a line break in a header, the method or the URL refused before
      anything is sent.
      22 OF THE BEEF'S 23 CASES, the https one included since `Net.Tls.MbedTLS` landed the same
      day: the client speaks TLS to a self-signed loopback server, sends the name in its Host
      header, and refuses both an https request redirected to http and a certificate it has no
      reason to trust. The one case not ported is the Beef's live internet fetch, which ran only
      under ENGINE_HTTP_LIVE; this port will not have it, because a suite that can reach the
      network on a whim fails on a build machine for reasons of its own.
      Five divergences.
      THE BROWSER BACKEND IS .NET's HttpClient, NOT A BINDING. The Beef declared its own slice of
      emscripten's fetch.h, 321 of the module's lines, two structs that had to match the emsdk
      field for field and a `#if BF_PLATFORM_WASM` around the lot. .NET's `System.Net.Http`
      HttpClient IS that fetch on a browser build, since the runtime's browser handler calls it,
      so the standing rule applies: where .NET has the facility, the P/Invoke goes (the
      `QueryPerformanceFrequency` precedent). The CONTRACT is what is kept, because that is what a
      game sees: Send returns at once, nothing is heard outside Pump, and a cancelled request is
      never heard from again.
      `HttpClients.Create` CHOOSES AT RUN TIME, on `OperatingSystem.IsBrowser()`, where the Beef
      chose at compile time on `BF_PLATFORM_WASM`. One build of this library serves every host,
      which is how every other platform branch in the port reads.
      NOTHING IS OWNED BY Send. The Beef took the request and the completion delegate and deleted
      both with the job; the rule left here is only the one it enforced by taking them, which is
      not to change a request that is in flight. The streamed callbacks are COPIED onto the
      caller's thread rather than nulled on the request, for the same reason.
      `NativeHttpClient` is `IDisposable`, and so is `IHttpClient`. The Beef ended its worker in a
      destructor; the thread needs ending explicitly here, or a client the application let go
      keeps connecting and reading.
      The Beef's `Exchange` kept one stream alive across a `defer delete` and read inside it;
      here the connect and the read loop are two methods, because a `using` over an interface the
      implementations dispose and the read loop's `out string` do not sit in one body. The
      RETIRED stream list goes too: it existed so deleting a stream could not free the delegate
      that was running, and dropping the reference is all that is needed.
- [x] `Pipeline.Core` (675 code, 0 tests; measured 619 code lines, 707 in C#). COMPLETE, and the
      Beef had no suite for it: every type here is a declaration or a two line accessor, and what
      exercises them is the importer's and the cook's own suites.
      The cook pipeline's vocabulary: an authoring `Asset` (its source file, typed as a
      `SourcePath`), what a build consumes beyond it (`AssetDependencies`), the context a builder
      cooks against, the export target and its capability flags, `IAssetBuilder` itself, the
      creator a File > New runs, and the two registries a host fills.
      THREE DIVERGENCES, all the collector's doing.
      THE REGISTRIES DO NOT DELETE what an unregister takes out: dropping the reference is all
      that is needed, and a builder holding anything disposable disposes it itself. Same for the
      creator's `Run`, which the Beef owned and deleted.
      `AssetSource.ReadText` ANSWERS the text where the Beef appended to a String the caller
      owned, since a C# string is immutable and every caller made a fresh one anyway.
      A `CookTarget`'s id is a `string` where the Beef held a borrowed `StringView` over a literal
      that outlived the cook.
- [x] `Net.Tls.MbedTLS` (measured 353 code, 485 tests; 609 and 591 in C#). COMPLETE, 12 cases,
      the Beef's 12. `Net.Tls.MbedTls` in C#, since the rest of the port writes an acronym past
      two letters as a word. The Mbed TLS backend of the TLS seam: TLS 1.2 and 1.3, the client
      checking the server's name and chain against its trust, the server presenting its chain,
      and the self-signed certificates a test and a LAN host serve. The ONLY project that
      references `mbedtls.Net`.
      THIS UNBLOCKED EVERY TLS CASE IN THE TREE. Seven were left unported for want of an
      `ITlsBackend`: `Net.WebSocket` is now 42 of 42, `Net.Manager` 14 of 14, and `Http.Client`
      22 of 23, the one left being the Beef's live internet fetch, which this port will not have
      (a suite that can reach the network on a whim fails on a build machine for reasons of its
      own). Each of those rows says so.
      Four divergences.
      NOTHING IS GUARDED BY A PLATFORM CHECK, where the Beef wrapped both files in
      `#if !BF_PLATFORM_WASM`. A web build does not REFERENCE the project, which is the same
      statement made once in the build rather than at the top of every file, and the browser does
      its own TLS.
      The session is `IDisposable` and frees the shim's session there, where the Beef's destructor
      did. The seam was already `IDisposable` for exactly this: the C# port anticipated a backend
      holding native crypto state, and this is the backend that does.
      `TlsCertificates.CreateSelfSigned` ANSWERS its two PEM blocks through `out` parameters,
      where the Beef appended into three caller owned strings.
      The ALPN names are PINNED for the one call that reads them. Beef handed the shim an array of
      `CStr()` pointers into strings it already held; C# has to keep each NUL-terminated copy from
      moving while the call runs, so each is a pinned handle and the array of pointers is native
      memory freed straight after.
- [x] `Materials.PipelineCache` (304 code, 236 tests; measured 301 code and 455 test lines).
      COMPLETE, 17 cases, the Beef's 17. The render side pipeline cache: a config, the layout it
      draws through and the target format it writes, mapped to a compiled pipeline, with reload
      handled by VERSION POLLING at the point of use rather than listener bookkeeping.
      Three divergences.
      The vertex buffer and colour target lists are ARRAYS. The Beef declared fixed sized ones on
      the stack and handed the descriptor pointers into them; a RHI descriptor's spans are
      ReadOnlyMemory here, which cannot be made from the stack, and the pipeline outlives the
      call that built it.
      An entry does NOT copy the shader's name. The Beef kept its own String because the config
      held a view into storage that may go; a C# string is a reference the collector keeps alive,
      so the config is stored as it came.
      The cache is DISPOSABLE where the Beef had a destructor: the pipelines are the device's,
      and a finalizer is the wrong place to hand them back.
- [x] `Fonts.Coverage` (293 code, 206 tests; measured 283 code and 425 test lines). A font and an
      atlas whose tables were baked ahead of time, with no rasteriser behind either: what lets a
      shipped game carry fonts without linking a font parser, and a `.font` resource load straight
      into something drawable. The two things worth knowing are both about what a WRONG
      translation would quietly do. The kerning key packs an ordered pair into one integer with
      the second codepoint masked through unsigned, because a negative one would sign extend
      across the whole key and collide with an unrelated pair; and a quad divides only the region
      SPAN by the bake's oversampling, since the offsets and the advance the packer recorded are
      logical, so dividing them too draws every glyph at the wrong place and dividing nothing
      draws it at twice its size over its neighbours. 19 cases, the Beef's 19 case for case
- [x] `Mcp.Reflection` (246 code, 132 tests; measured 252 code and 321 test lines). COMPLETE,
      11 cases, the Beef's 10 plus one.
      THE SUBSTRATE CHANGED, and the module is a different shape for it. The Beef read a global
      process-wide type table. Reading .NET's metadata instead was the obvious translation and is
      not available: every shipping library has IsAotCompatible, EnableAotAnalyzer and
      EnableTrimAnalyzer on with warnings as errors, and the runtime-reflection draft produced six
      hard errors (IL2026 on Assembly.GetTypes, IL2070 on GetFields/GetProperties/GetMethods,
      IL3000 twice on Assembly.Location). The attributes that silence those would not have made it
      work; they propagate the requirement to callers and let the build pass, and the tool would
      then report whatever survived trimming AS the type surface. An agent would write against a
      surface that does not exist and the failure would look like the agent being wrong rather
      than the tool lying.
      So the tools read the generated TypeCatalog, and the Beef's opt-in [Reflect] turns out to
      have been the right design all along rather than a limitation to translate away. See the
      descriptor generator row under Core.
      Four divergences. The catalog is the source rather than the runtime, which is the module.
      Member type names are C#'s as an agent would WRITE them, so `int` where the Beef reported
      `int32`, because whoever reads them is about to write C#. `properties` carries fields AND
      properties, since those are a C# type's data members, which makes the Beef's generic key
      name literally accurate. And the Beef's case asserting that no pointer, array or boxed
      wrapper is listed becomes a stronger one: a generated catalog cannot contain them, because a
      description exists only where a declaration carries the attribute, so the case asserts the
      listing is EXACTLY what was asked for. The eleventh case pins the opt-in itself: the test
      class is a public type in the same assembly carrying no attribute, and is not described
- [x] `Image.IO` (240 code, 359 tests). Loading and saving through stb_image, with a DDS
      sniffed by its MAGIC rather than its extension and sent to the DDS reader instead, so every
      image consumer reads one as its decoded level nought without knowing it did. A 16 bit path
      kept separate for heightmaps, where the ordinary load's eight bits read as terracing. 16
      cases, the Beef's 16 case for case, including the lossless PNG round trip through disk that
      is what actually proves the writer is wired to the reader. This row used to read "0 tests";
      the suite is 359 lines
- [x] `Core.Reflection` catalog and the DESCRIPTOR GENERATOR, stage one. NEW, no Beef
      counterpart: Beef had runtime reflection and needed none of this.
      [Reflect] on a type and one [ReflectCatalog] partial class per project, and the generator
      emits a TypeDescriptor per reflected type: its name, namespace, base, data members, methods
      and enum cases, as ordinary code the trimmer keeps because the code names it. Member type
      names come from the compiler's own minimally qualified display form, so a primitive is its
      C# keyword and a generic is spelled out, rather than from a keyword table of the
      generator's own that would have to be kept in step with the language. Scoped to the project
      as SerializableRegistryGenerator is, so a program's surface is the union of its projects'
      catalogs, which is also what lets a plugin contribute its own, and composed through the
      domains by decision 37. DLG0006 when the catalog class is not partial, and DLG0008 when a
      project has reflected types and NO catalog, which is a silent nothing: the attribute is a
      marker for a generator that emits into a catalog, and eight projects were in that state.
      15 generator cases, one of them asserting the emitted file verbatim, and 5 catalog cases.
      This is the generator decision 19 and open question 6 both point at. STAGE ONE IS NAMES AND
      TYPES, which is all the agent tools need. What it does not yet emit is ACCESSORS, the get
      and set per member that would let ReferenceIds walk a component's reference fields and
      ReferenceShape read an id by name without reflecting; open question 6 stays open for those
      two and now names what that stage has to solve, which is write-back through a boxed struct.
      Adding them is additive to MemberDescriptor
- [x] `Mcp.Http` (237 code, 415 tests; measured 208 code and 434 test lines). COMPLETE, 6 cases,
      the Beef's 6, over real loopback sockets and stable over 10 consecutive runs. The MCP
      streamable HTTP binding: POST /mcp carries one JSON-RPC message, GET /events is the event
      stream, and localhost plus a bearer token is the whole trust decision. The token is checked
      FIRST and on BOTH routes, so an unauthorised caller learns nothing about what the host
      serves, and an empty token is refused before the socket opens rather than after. The four
      refusals stay distinct (401, 405, 404, and 202 for a notification that has no JSON-RPC
      response of its own) because they mean four different things to a client.
      One divergence. The Beef took its OWN reference on each event stream with AddRef, since the
      HTTP server held one too and dropped it on its own schedule; holding the stream in the
      host's list IS that reference, so a sweep on either side leaves the other intact by
      construction. This is the second site to retire RefCounted and the second to need nothing
      in its place; see Http
- [x] `Fonts.DistanceField` (159 code, 80 tests; measured 146 code and 171 test lines).
      COMPLETE, 9 cases, the Beef's 9. The distance field atlas and nothing else: RGBA8 linear
      pixels and a region per glyph, with no msdfgen anywhere near it, which is the whole point of
      the split. One divergence: `SetPixels` drops the list it replaces rather than deleting it.
- [x] `Fonts.Bidi` (measured 64 code, 0 tests; 97 code and 121 test lines in C#). COMPLETE. The
      Unicode bidirectional algorithm behind `IBidiResolver`, over SheenBidi: a paragraph's levels
      from UTF-32, one per character as clusters count them, with the library's objects made and
      released per call so one resolver serves every shaper and thread. No SheenBidi type crosses
      the interface, and this is the only project that references `sheenbidi.Net`.
      Two divergences.
      IT HAS A SUITE, where the Beef had none. A module ported with no test is the gap this
      ledger has had to correct twice today, and what the resolver answers IS the whole of what
      the module contributes: a wrong level reorders a line on screen without failing anything
      else. Eight cases: the levels for mixed Latin and Arabic, `Auto` taking its direction from
      the first strong character both ways, a right-to-left paragraph of Latin, no codepoints at
      all, a reused `BidiLevels` replaced rather than appended to, and the install a shaper reads
      through. They share one xunit collection, because the resolver slot is process-wide.
      `SBLevel` and `SBStringEncoding` are ENUMS in the binding where the Beef had typealiases
      over `uint8` and `uint32` with loose constants beside them. The two Default levels are the
      reason: 0xFE and 0xFD mean "take the direction from the first strong character", which is a
      different answer from a plain 0 or 1, and an enum makes passing the wrong one harder.

### Wave 6: 25 of 25, COMPLETE (20,718 code, 10,610 tests)

Four test fixtures are set aside rather than ported: `Probe.Editor`, `Probe.Engine`, `Probe.Pipeline`, `ProbeBase.Engine`, 23 lines each, regenerated when `Runtime.Tests` lands.

- [x] `Scene` (4,325 code, 2,897 tests; measured 4,674 code and 3,604 test lines).
      COMPLETE, 100 cases, the Beef's 100, in two layers: what a scene IS, then what composes
      one. First the ENTITY TABLE, the transform hierarchy, the component pools and the per
      scene systems; then `SceneManager`, `SceneRegistry`, `SceneComposition`,
      `SceneModuleContributions`, `SceneModule`, `SerializableComponentManager` and
      `ResourceBindingComponentManager`.
      Eleven divergences, five of them the collector's doing.
      THE POINTERS BECOME REFERENCES. `ComponentManager<T>` handed out a `T*` into its sparse
      set pool, and `ComponentManagerBase` a `void*`. A C# pool is a managed array the collector
      may move, so there is no address to hand out: the typed face is `ref T` and absence is a
      NULL REF tested with `Unsafe.IsNullRef`, which is the pattern the framework itself uses for
      exactly this (`CollectionsMarshal.GetValueRefOrNullRef`). The untyped face cannot be a
      reference at all, since it has no type to be a reference to, so `GetComponentAddress` and
      `EditComponentAddress` become `GetComponentBoxed`, a boxed COPY, and `SetComponentBoxed`,
      which stores one back and marks as the Beef's write face did. A reflected read wants a box
      anyway.
      `List<T>[i].Field = x` DOES NOT COMPILE for a struct, the indexer giving a copy, and the
      Beef wrote exactly that throughout `Scene` because its own indexer gives a reference. One
      private `Tx(index)` returning `ref TransformData` is what every transform write goes
      through; nothing else in the type touches the list by index.
      DISPOSE IT, twice over (decision 14). `ComponentManager<T>` swept its pool in a destructor
      and `Scene` left the live scene list and cancelled its queued run mutations in one; both
      are `Dispose`, and a scene disposes its systems. The live scene list then holds WEAK
      references as a backstop, pruned on the walk `CollectLiveResourceIds` already makes, so a
      scene nobody disposed stops holding resources once it is collected rather than for the life
      of the process.
      `TypeKey<T>()` hashed a type NAME to a `uint64` to key the systems and to name one for
      removal. A `Dictionary<Type, SceneSystem>` on `typeof(T)` is what C# has, and it is
      AOT safe, so `RemoveSystem(uint64)` becomes `RemoveSystem(Type)`.
      `SkinningPaletteVersion` folded each source system's ADDRESS into its hash, to mark one
      coming or going. A C# object has no stable address; `RuntimeHelpers.GetHashCode` is the
      runtime's own identity hash and stands in for one.
      `SkinningPalette` carried a raw `Float4x4*` and a separate `BoneCount` that could disagree
      with it. `ReadOnlyMemory<Float4x4>` carries its own length, so `BoneCount` is derived.
      `EntityEvent` is a READONLY REF STRUCT, as `AnimationPose` is, over arguments the poster
      owns; `EntityEventArg`'s `StringView` field becomes `string` so the argument stays an
      ordinary struct that can live in that span.
      Two test divergences. `EachSceneHasItsOwnSerial` leaned on the stack reusing one address to
      show the serial is not the address; a C# scene has no address to reuse, so what is checked
      is that the counter only ever rises. `AnEntityReferenceIsReflectedByItsId` read the field's
      VALUE through Beef reflection: the generated catalog describes the type and carries no
      accessors yet, so the shape half (which is what picks an inspector's editor) is asserted
      against the catalog and the read half waits on open question 6.
      The manager teardown case gains an assertion rather than losing one: the Beef could only
      read the count before the scene went and leave the sweep to its leak checker, while a C#
      manager outlives the scene that held it, so the sweep itself is asserted.
      `Skin`, the resource-id fixture, drops its `[Reflect(.NonStaticFields)]`: the walk it
      exercises is the reflected one, and .NET reflects what is loaded.
      Four more in the composition layer.
      THE COMPTIME IDENTITY BECOMES A RUNTIME READ, and this is the deferred decision settled.
      `SerializableComponentManager` baked its component's `[SerializableComponent]` values in
      with Beef `[Comptime]`, for two stated reasons. The first was that its
      `Type.GetCustomAttribute` had to CONSTRUCT the attribute through `MethodInfo.Invoke`, which
      the wasm runtime could not dispatch, so the pool fatalled on the web over an attribute that
      was plainly there. MEASURED: reading the attribute off the type in the constructor passes
      the AOT and trim analyzers clean, since the trimmer keeps an attribute whose type is named
      in code. The second reason was cost and a COMPILE TIME catch for a component that forgot
      its attribute. The cost is one read per pool per scene, which is nothing; the catch is
      genuinely lost, and becomes a throw at first construction, which an engine start, a test
      run or a cook all reach immediately. A generator would restore it, as
      `ReflectCatalogGenerator` does for the type surface, and is the answer if a component ever
      ships without one; it is not worth the machinery today.
      `SceneModule` is a CLASS. The Beef's was a struct whose dependencies were a span of
      pointers to modules a caller might hold on the stack, and that span is the whole reason its
      composition copied each module by value and dropped it. A C# reference cannot dangle, so a
      composition holds the modules themselves, and `ACompositionOwnsItsModuleCopies` is renamed
      `ACompositionKeepsTheOrderItBuilt`: the bug it pinned, a dereferenced dead stack module,
      cannot be written here, and what is left to check is the order.
      A contribution is keyed by `Type` rather than by a `uint64` hash of a type name, which was
      what the Beef's reflection could produce; `Scene.RemoveSystem` takes the same.
      `SelfDestroyer` and `StopWitness`, the manager fixtures, drop their statics and their
      `int*`: `AddSystem` hands the system back, so the state is the instance's, and a counter
      shared by reference stands in for the pointer. The two suites that touch PROCESS WIDE state
      (the probes, and `SceneModuleContributions.Global`) share one xunit collection, because
      xunit runs test classes in parallel where the Beef ran them one at a time, and the clearing
      each test already does only means something if they do not overlap.
      `ComponentLookupBenchmark` is the port's FIRST benchmark, and sets the pattern: Beef's
      `[Test(Ignore=true)]` becomes xunit's `[Fact(Explicit = true)]`, which keeps it out of a
      normal run without reporting a skip, so a suite's skip count stays the signal it is.
      MEASURED: the battery reads 100 passed and 0 skipped with it present, and it runs and
      prints its six lines under `-explicit only`.
- [x] `VG.Renderer` (2,350 code, 950 tests). Ported in two layers: the renderer is one 2,006
      line file and `VGPassTargets` calls into it for its stencil format, so the value types
      landed first. 76 cases, the Beef's 45 recut (eleven looped over a table of modes, which
      become `[Theory]` rows) plus the 13 the value types never had.
  - [x] the value types: the slice, the stats, the target config, the scissor, the two uniform
        blocks, the render vertex, the pipeline and stencil role enumerations and the cached
        texture. 13 cases, all new: the Beef has no suite for them, because its field
        initialisers run for every way a struct can be had and C#'s run only for `new`
  - [x] the renderer: `VGRenderer`, 1,900 lines, and `VGPassTargets`. 63 cases over three
        suites, all against the null backend
- [x] `VG.SVG` (1,986 code, 814 tests). The reader over the SVG subset an icon uses, its
      colour, path and transform parsers, and the pass that draws a parsed document into a
      context. 151 cases, the Beef's 113 re-cut: eleven of its cases looped over a table of
      inputs, which become `[Theory]` rows so a failure names the input rather than printing it
      into a message
- [x] `Model.FBX` (1,494 code, 482 tests; measured 1,279 code and 921 test lines). The whole
      loader over ufbx: the load options that convert axes and units on the way IN, materials on
      both the PBR and the legacy Phong/Lambert branch with the classic-versus-PBR opacity and
      transmission rules, texture images from the file's own bytes or from a path resolved as
      recorded, beside the model, then up five parent levels, alpha mode detected by SCANNING the
      base colour texture, the triangulate-deduplicate-index mesh build with byte exact vertex
      welding behind a hash bucket, the heaviest four skin weights renormalised, nodes, skins, and
      animations BAKED by ufbx rather than read as curves. Five partial declarations on the Beef's
      own section seams. 25 cases, the Beef's own, OBJ fixtures for the geometry and material
      mapping and small ASCII FBX documents for what OBJ cannot express.
      Three divergences. The vertex and index buffers are built locally and copied in through
      SetVertexData and SetIndexData, as in the glTF loader, because C#'s ModelMesh hands out only
      read-only views. A ufbx string is DECODED rather than copied, the Beef's strings having been
      UTF-8 like ufbx's. And two Beef helpers have no counterpart: EqualsIgnoreCase is
      StringComparison.OrdinalIgnoreCase, and AppendCString was DEAD CODE in the Beef, defined and
      never called, which a method-by-method diff of the two is what established
- [x] `Pipeline.Importer` (1,438 code, 303 tests; measured 1,546 code and 787 test lines, 1,831
      and 889 in C#). COMPLETE, 18 cases, the Beef's 18. The import side: `IFileImporter` and its
      two phase prepare, the options a review dialog edits (their settings being the reflected
      fields of the subclass), the plan and its per resource entries, the path and clash rules
      every importer repeats (the lowercase extension it routes on, the copy into the sources
      tree, the ledger that tells two files of one name apart, the Code/ folder), the deferred
      bulk writes a worker flushes, the registries, and what a plugin's Pipeline part adds and
      takes away.
      FIVE DIVERGENCES.
      A PART'S SETTINGS ARE A PLAIN REFERENCE, the RefCounted retired with the collector as
      everywhere else; the plan's copies share one object and nothing counts.
      THE OPTIONS READ AND WRITE THEIR SETTINGS THROUGH `FieldInfo`, where the Beef walked raw
      member offsets, and `FindBoolSetting` hands back an `ImportSetting?` (the field and the
      object holding it, the options or settings added beside them) rather than a `bool*` into the
      object. Every member that reflects says so with `RequiresUnreferencedCode` (open question
      6), and `HasSettings` is a METHOD because that attribute may not sit on a property.
      THE PATH HELPERS TAKE AND ANSWER SPANS where a span will do and strings where the caller
      keeps the answer, rather than the Beef's views into the caller's own buffer: `CopyIntoSources`
      and `SourcesNameFor` ANSWER the name they chose, and `ClaimSingleAsset` takes an `out`.
      THE DEFERRED WRITE holds its envelope object and its lazy payload by reference, where the
      Beef owned both and freed them in a destructor.
      ITS SUITE'S ASSET IS `[Serialized]` AND `partial`, the port's generator mark, where the Beef
      wrote `[Serializable(0, true)]`, and the two classes that use it share a NON PARALLEL
      collection: its read counter is a static, and a case asserting "no asset was read" saw the
      other class's reads under xunit's parallel classes. The battery caught that, not the suite
      run on its own.
- [x] `Pipeline.Cook` (1,150 code, 779 tests; measured 1,322 code and 1,075 test lines, 1,554 and
      1,177 in C#). COMPLETE, 14 cases, the Beef's 14. The cook driver: the plan (what each source
      would cook to, from its recipe; the memos that keep a plan cheap, a file whose size and time
      have not moved keeping its hash unread, and a builder that says so keeping its scan), the
      ordered recipe fold, the dependency depth a level cooks at, the execution in its two halves
      (the main thread pre-creating products and sweeping orphans, the workers building), the
      persisted records, and the copy forward that carries an invariant product between targets.
      FOUR DIVERGENCES.
      THE DRIVER IS ONE PARTIAL CLASS across four files, where the Beef declared one class and
      three `extension`s of it, its scan dictionary among them.
      THE RECORD LISTS HOLD REFERENCES: the plan's pending memos move into a record by reference
      and the collector takes what is dropped, where the Beef deleted each list and its items.
      `CookOne` DROPS its asset object rather than deleting it, which is the same property: the
      item lets go as soon as its build finishes, so a large scene's cook does not hold every
      deserialised asset at once.
      ITS SUITE SHARES ONE NON PARALLEL COLLECTION. The stand in builders carry their switches as
      statics (a version to bump, a failure to arm, a scan count to read), because an IAssetBuilder
      is registered once; under xunit's parallel classes one case armed a failure another was
      measuring. The Beef's runner took one case at a time.
      And the write time a case pins to make a rewrite look untouched is set through .NET on EVERY
      platform, where the Beef called `utimes` and left Windows out, so the memo's second rule is
      measured everywhere now.
- [x] `Model.GLTF` (1,149 code, 264 tests; measured 959 code and 657 test lines). The whole
      loader over cgltf: materials with KHR unlit, specular-glossiness, emissive strength and
      transmission, MSFT_texture_dds preference, textures from a data URI, a file beside the
      document or a GLB buffer view, every primitive of a mesh merged into one buffer with a part
      each, the wide index path, nodes in both the matrix and the TRS spelling, skins, and
      animation channels including the cubic spline layout. Split across four partial
      declarations on the Beef's own section seams. 22 cases, the Beef's own, the two long JSON
      fixtures lifted VERBATIM so a behaviour difference cannot be a fixture difference.
      Three divergences. The Beef wrote through the mesh's own vertex and index storage; C#'s
      ModelMesh hands out read-only views and copies through SetVertexData and SetIndexData, so
      the buffers are built locally and copied in once per mesh. The per vertex scratch buffers
      are stackalloc'd ONCE for the whole mesh rather than inside the loops, which is what
      CA2014 is about and which the Beef's fixed-size locals got for free. And a C string from
      cgltf is DECODED rather than copied: the Beef's strings were UTF-8 like cgltf's, a C#
      string is UTF-16, and it goes through the UTF-8 encoder rather than `new string(sbyte*)`,
      which would read the bytes in the machine's ANSI codepage
- [x] `Animation.Resource` (981 code, 544 tests; measured 1,150 code and 707 test lines).
      COMPLETE, 15 cases, the Beef's 15. The cooked skeleton, clip and graph wires, their three
      factories, and the root motion cook.
      Four divergences.
      The root motion strip took `ref` into its key lists straight, the Beef's List indexer giving
      a reference. A C# indexer gives a copy, so the three key pools are taken as SPANS once,
      outside the loop, and written through those: the same shape the `Scene` transform writes
      take.
      `List.Set`, which the clip wire leaned on in fifteen places to replace a list's contents,
      has no C# counterpart. One private `Replace` helper clears and takes the other's items.
      A factory's "something else was stored under this type name" path collapses into the
      pattern match. The Beef read the record, tested it, and deleted it twice over on the two
      failure paths; `is not T record` says the same thing once, and the collector takes what it
      rejected.
      `AnimationGraphSource` builds its states with the two argument `AnimationGraphState`, the
      Beef passing `true` for an `ownsNode` flag that the Animation port already dropped (wave 3),
      and sets `AnimationLayer.Mask` as the property that port made of `SetMask`. Both were
      recorded there and are simply consumed here, which is what a ported dependency should feel
      like.
      The test fixture is DISPOSABLE where the Beef had a destructor removing its scratch
      directory: file work does not belong in a finalizer (decision 14).
- [x] `Runtime.Client` (measured 648 code, 688 tests; 844 and 743 in C#). COMPLETE, 17 cases,
      the Beef's 17. The generic host that drives exactly ONE application: infrastructure rather
      than a base class, loop agnostic with no run loop of its own (a shell layer drives Start,
      Tick and Stop, a blocking loop on the desktop and a callback in a browser), and multi
      window uniformly, the main window being simply windows[0]. Plus the embedding adapter that
      lets one application run unchanged inside an editor, the device counter publisher that
      hands a frame's draws, passes, binds and memory to the profiler, and the application seam
      itself. Headless is a supported way to run, not a degraded one, and every case but four
      exercises it.
      Five divergences.
      `HostPlatformName` AND THE BUILD STAMP ASK AT RUN TIME, where the Beef chose on its
      `BF_PLATFORM` defines. `OperatingSystem.IsAndroid()` is asked BEFORE Linux, which is the
      same ordering rule the rest of the port follows for a platform that answers to both.
      THE `#if !SHIPPING` GATES ARE GONE from the device counters and the capture check. There is
      no shipping define in this build, and both were already gated on a profiler being armed,
      which a shipping host does not do; the gate was belt and braces over the real condition.
      `ApplicationSettings.Create()` AND `RenderWindowDesc.Create()` where the Beef defaulted
      `ApplicationSettings` and `RenderWindowDesc` in interface properties. A C# default
      interface implementation can return a constructed value, which these do, but a struct
      PARAMETER could not: the `Create()` pair is the shape the port uses everywhere, and
      `ApplicationSettings` gained one for it. `default` would pace a fixed lane of nought
      seconds.
      The host is `IDisposable`, for its TASK POOL. The Beef's destructor freed the pool, the
      subsystem manager and the counter publisher; the pool's workers are threads, so a host let
      go without ending it leaves them running, and Dispose stops the host then releases the pool
      and the manager.
      `SetExitHandler` takes no ownership and makes no promise about keeping a delegate alive,
      where the Beef's comment required the caller to: a C# delegate keeps what it captured.
      The test shells are NOT disposed, because `NullShell` is not disposable; the Beef scoped
      them and its destructor ran. Nothing in them holds anything outside the process.
- [x] `Runtime.Desktop` (measured 57 code, 73 tests; 71 and 109 in C#). COMPLETE, 1 case, the
      Beef's 1. The desktop execution model: a blocking wall clock loop driving an application
      against a shell until either stops, with the delta clamped so a frame that took a second
      (a breakpoint, a window drag, a swap chain rebuild) is not handed to the simulation as a
      real second, and a rest after a tick that presented nothing, since the present is what
      paces the loop.
      THIS ROW DID NOT EXIST before 2026-12-07: the survey missed the module, as it missed two
      suites (see the note under The order). It is counted now, so the denominator is 138 rather
      than 137.
      Two divergences.
      RENAMED from `Runtime.SDL3` to `Runtime.Desktop`. It names no backend and references none:
      SDL3 was simply the shell the desktop entry point happened to build, and the Beef's own
      comment says the loop is windowing backend agnostic. The name now says what the module is,
      which is the execution model. Its sibling `Runtime.Web` keeps its name, being genuinely
      about the browser.
      The skipped case uses `Assert.Skip`. The Beef wrote a line to the console and returned,
      which reads as a pass; a skip shows in the run's tally. Its headless SDL driver is a COPY
      of the shell suite's, because that one is internal to its own project.
- [x] `Fonts.Resource` (694 code, 427 tests; measured 702 code and 693 test lines). The cooked font record, its device free factory, the runtime product and the service that resolves a family and a size over bound products. 17 cases, the Beef's 17. `ResourceFontService.Hold` takes a `ResourceHold` it owns, where the Beef took a reference on a shared one; `SharedObject` was not ported and C#'s hold has one owner. A base entry disposes its SHAPER alone, since `CachedFont.Font` and `.Atlas` are get-only here where the Beef nulled them before deleting
- [x] `Fonts.DistanceField.Baker` (638 code, 502 tests; measured 629 code and 837 test lines). The MTSDF baker over `msdfgen.Net` and `stb_truetype.Net`: the glyph outline to an msdfgen shape, the shelf packer that sizes the atlas to its cells, and the parallel field generation. 18 cases, the Beef's own, and they are ORIENTATION and WINDING tests above all: both mistakes produce an atlas full of plausible data that renders as garbage and neither shows in a dimension check
- [x] `Texture.Resource` (588 code, 371 tests; measured 633 code and 780 test lines). The cooked
      texture record, the live GPU product a material binds, and the factory between them. DEVICE
      BACKED, so it is the first factory here that cannot run headless: its tests stand it up on
      the null backend, because a device backed factory measured against a stand in would prove
      nothing about the part that needs a device. The pixels live in the instance's "data" stream
      rather than the record, since they are the heavy part and a database browsing a thousand
      textures wants a thousand headers. The arithmetic that decides how far into that payload to
      read is its own class with its own tests: a compressed level is measured by its BLOCK
      footprint, never per texel, and a truncated payload yields the levels it can satisfy and
      stops, because refusing gives a black texture with no clue why and reading past the end is a
      crash somewhere else entirely. 30 cases, the Beef's 30 case for case, the async pair among
      them: a decode on a worker and an upload on the main thread, landing on the same product the
      synchronous path does
- [x] `Fonts.HarfBuzz` (486 code, 510 tests; measured 452 code and 559 test lines). Real shaping behind `ITextShaper`: ligatures, Arabic joining, Indic reordering and marks from the font's own tables, with wrapping that measures in logical runs and reorders each line. 15 cases, the Beef's own. The blob is DUPLICATE rather than READONLY; see the divergences
- [x] `Shaders.Resource` (412 code, 190 tests; measured 374 code and 284 test lines). The cooked
      shader, the runtime handle, and the factory that registers the sources with the shared
      shader system. The handle holds NO variants of its own: they belong to the system, which is
      what lets two materials on one shader share compiled modules rather than each compiling its
      own. The build registers every program and then INVALIDATES the shader, which is what makes
      a reload observable rather than silently serving stale modules: variants compiled from the
      previous source are dropped and the version a pipeline cache watches moves. A surface shader
      carries its own depth and pick programs beside the main one, registered under the shader's
      name plus a suffix, and the handle says whether they replace the built-ins for every
      material or only for a masked one. 7 cases, the Beef's 7 case for case, four of them
      compiling through a real DXC and all four ran here, 0 skipped
- [x] `Audio.Resource` (407 code, 0 tests; measured 471 code and 513 test lines, the row's
      "0 tests" predating the suite). Three record and product pairs with their factories and the
      resource module: a clip, whose CONTAINER bytes stay in the instance's own data stream
      because a decoded sidecar would be an order of magnitude larger for no gain; a mixer layout,
      whose wire is flat parallel arrays over one shared effect pool that both the fixed four and
      the named buses index runs of; and a cue, whose variants point at clips BY ID so the bind is
      what records the cue-to-clip edge a reimport travels along. A streamed clip takes a
      re-openable source over the instance's data stream rather than any bytes, so the mount pages
      it as it plays. 12 cases, the Beef's own, including the one that plays a streamed clip right
      through the engine (decoded ahead of its voice since the backend rework).
      Two divergences, both the collector's doing: a factory no longer deletes the record it read,
      so a stored type that is not ours is a failed pattern match answering null, and the fixture
      is IDisposable rather than having a destructor. Every read is BOUNDED as the Beef's was,
      against the pool a run indexes and against the shortest of a parallel array's siblings, and
      three cases pin that rather than trusting it. Now in the audio plugin's Foundation part
      (`Plugins/Audio/Audio.Foundation/Resource`), its namespace unchanged, its suite in
      `Audio.Foundation.Tests`
- [x] `RHI.Capture` (401 code, 344 tests). The backbuffer to PNG capture: arm, copy the
      presented backbuffer inside the frame and put its state back so the host's own Present
      transition still holds, then once the GPU is done map the 256 byte aligned rows into a
      tight RGBA8 image, swizzle a BGRA surface, sRGB encode an RGBA16Float one, turn a
      pre-rotated frame back to the window's picture, and write the PNG. 5 cases, the Beef's 5,
      and the GPU one RAN rather than skipped: the Vulkan suites report 90 cases and 0 skips on
      this machine, and their fixture skips whenever there is no device, so the probe really
      cleared textures, copied, mapped, wrote PNGs and read them back. The Beef's GPU case
      probed WebGPU as well, which was a GAP until that backend landed 2026-12-08; the case is
      named `...OnVulkanAndWebGpu` again and BOTH halves run on this machine, checked by making
      each probe throw rather than trusting a pass that a silent skip would also give
- [x] `Geometry.Resource` (372 code, 239 tests; measured 354 code and 599 test lines).
      COMPLETE, 14 cases, the Beef's 14. The cooked static and skinned mesh wires with their
      validated LOD chain, and the two factories.
      Three divergences.
      Its TWO SUITES SHARE ONE xunit collection. The fixture registers the geometry types in the
      GLOBAL serializable registry, whose table is a plain dictionary because registration is a
      start up act on one thread; xunit runs test CLASSES in parallel, so two classes building a
      fixture at once were two threads inserting into it, which corrupted it and failed thirteen
      cases in a loaded full run. The Beef ran its tests one at a time and could not meet this.
      The blob copies are SPAN work rather than memcpy. The Beef copied bytes between a byte
      buffer and a typed one with Internal.MemCpy and a hand computed size; `StaticMesh.VertexData`
      is already a span of bytes here, so a capture is `AddRange`, and a fill is
      `MemoryMarshal.Cast`, which is the framework's own name for the reinterpret and cannot
      disagree with itself about the stride.
      A factory's type check collapses into one pattern match, as Animation.Resource's did, the
      Beef having deleted the record it rejected on two separate paths.
- [x] `Heightfield.Resource` (198 code, 181 tests; measured 195 code and 280 test lines).
      COMPLETE, 8 cases, the Beef's 8. The cooked grid's metadata, the two sidecar streams its
      samples and hole plane ride, and the factory that builds a runtime grid from all three,
      refusing an inconsistent cook with an EMPTY grid rather than a malformed one.
      Two divergences. The blob copies are SPAN work rather than memcpy, as Geometry.Resource's
      are: `MemoryMarshal.AsBytes` over the grid's samples is the framework's own name for the
      reinterpret and cannot disagree with itself about the stride.
      The factory's type check is the one pattern match, the Beef having deleted what it read on
      two separate paths.
- [x] `Physics.Resource` (184 code, 0 tests; measured 195 code and 196 test lines, the row's
      "0 tests" predating the suite). Two record and product pairs, their factories and the
      resource module: a collision shape, whose record is the neutral `ShapeGeometry` with the
      backend's binary shape beside it as a cache named by its backend (`[Serialized(2)]`), its
      outline drawn from the geometry so a gizmo need not restore the shape every frame, and a
      physical material's three numbers. PURELY CPU, as the Beef's was: the geometry and cache are
      handed to the world and built only when a body is made from them. It references `Physics`
      for the geometry type. 4 cases, the Beef's own,
      including the one that carries a cooked blob from the database straight into a live world
      and lands it on its own half extent.
      Two divergences, both the collector's doing: a factory no longer deletes the record it read,
      so a stored type that is not ours is simply a failed pattern match answering null, and the
      fixture is IDisposable rather than having a destructor, its scratch directory being file
      work a finalizer should not do. Now the physics plugin's Foundation part,
      `Plugins/Physics/Physics.Foundation`, its namespace unchanged
- [x] `Fonts.Coverage.Baker` (171 code, 145 tests; measured 169 code and 228 test lines). The tooling half of `Fonts.Coverage`: TrueType bytes to a pre-rasterized atlas, so a packaged game never links stb_truetype. 6 cases, the Beef's own. `BakedFontData` keeps `Detach` although nothing is freed here, because it still says which object owns the pair next
- [x] `Image.Resource` (126 code, 129 tests; measured 128 code and 129 test lines). COMPLETE,
      and `Imaging` under decision 19's rename.
      Two divergences. The pixels are a byte ARRAY rather than a list: `SetPixels` replaces them
      wholesale, so a list adds nothing, and Memory over the array is what `ImageDataRef` takes
      where the Beef handed it a raw pointer and a count, which keeps the storage reachable for
      as long as the view.
      They carry `[NotSerialized]`, the counterpart of the Beef keeping them private and off the
      wire: the header serializes and the pixels ride the instance's own stream, so browsing a
      thousand images reads a thousand headers. MEASURED: without it the generated body does not
      compile, the array needing a `ref` the generator does not pass.
- [x] `GUI.Resources` (117 code, 78 tests; measured 110 code and 79 test lines). COMPLETE, 2
      cases, the Beef's 2. The cooked document and style sheet, which are validated TEXT shipped
      as text, and their factories. One divergence: each factory's build is the pattern match
      alone, the Beef having read the record, deleted it on a defer and tested it after.
- [x] `VG.Resource` (97 code, 67 tests). The cooked vector image, its product and the factory
      between them, with the module an engine composition takes that factory from. 2 cases, the
      Beef's own. The first module whose stored type NAMES itself in a test: the instance is
      created as `Diligent.VG.Resource.VectorImageResource`, which is the clean break of decision
      5 written down rather than described
- [x] `Input.Resource` (78 code, 111 tests; measured 72 code and 111 test lines). COMPLETE. One
      divergence: the factory is the `as` cast alone, the Beef's delete-on-mismatch branch having
      nothing to do here.
      Its test suite landed LATER than the module, 2026-12-07: both these rows were first
      written as "0 tests" from the survey, and the two Beef suites were sitting on disk the
      whole time. Nothing about either module changed; what changed is that they are now
      covered. The authoring helper is where C# differs: `Interaction` and `ActionProcessors`
      are struct PROPERTIES, so the test assigns the whole value where the Beef wrote one field
      through the getter, which here would change a copy and nothing else.

### Wave 7: 17 of 17 (65,718 code, 42,641 tests)

- [x] `GUI` (50,835 code, 30,812 tests)
      COMPLETE as of 2026-12-10: every file of the module is ported, `Sedulous.GUI` is gone, and
      `Diligent.GUI.Tests` runs 1,517 cases green, which is all 567 of the Beef suite's and the
      port's own. The layer by layer account below is how it was done and stays as the record;
      the entries on the GUI test ledger, a node's end of life and the value description carry
      what came last.
      IT BEGAN with layer 0 of the module: the 16 Beef files that depend on nothing else inside
      it, as 17 C# files and 3,668 lines, with 50 cases from 6 of the Beef's suites. ONE
      ASSEMBLY, and it has to be: the module shares a single namespace across ten folders and
      those folders form a complete cycle, so what remains is one strongly connected cluster of
      roughly a hundred files. The csproj carries the argument.
      HOW THE ORDER WAS FOUND, and what the finding is worth. A regex over the sources, with
      comments and string literals stripped, condensed to a file graph and run to a fixed point:
      it says a dozen files compile before the cluster. It is a LOWER BOUND, not an answer,
      because a member may share a name with a type and no regex can tell them apart:
      Transformable reads as needing Node, which it names only in a comment, and as needing
      LayoutStyle, whose `Position` enum shares a name with Transformable's own property, when it
      needs neither. Three of the files in this layer (Rect, Transform2D, Transformable) were
      reported as blocked and are not, and the compiler, not the graph, is what found them: it
      asked for Transform2D, which asked for Rect. The graph settled the SHAPE, which is not in
      doubt; the build order came from building.
      The layer: Diagnostic, DebugOverlay, Thickness, Rect, Transform2D, Transformable,
      Reactive, MutationQueue, Clipboard, FrameStats, TextSegmentation, ParseUtil, CSSValues
      (which splits in two, its calc() grammar and colour helpers under CSSValuesDetail), Theme,
      InputFilter and RangeValue.
      Six divergences, each forced. TEXT IS UTF-16, so TextSegmentation's grapheme and word
      boundaries walk code units where the Beef walked UTF-8 bytes, and the place a caret may not
      stand is between a high and a low surrogate rather than on a continuation byte; this was
      not a choice but the rule `Fonts` already set, and it reuses TextUtil.DecodeCodepoint so
      GUI's offsets and Fonts' agree. InputFilter's predicate takes an `int` code point, because
      a C# `char` would hand a filter half a surrogate pair. Transform2D's composers return
      nothing where the Beef returned `ref this` to chain, as its own tests did: a struct method
      cannot return a reference to itself, and returning a Transform2D by value would have kept
      the chain's spelling and broken its meaning, so a chain became successive statements, which
      applies the same mutations in the same order. ColorArguments returns RANGES rather than the
      Beef's four StringViews, since a span's element may not be a ref struct, and ReadFour lost
      its delegate, since a C# delegate cannot take a span. Rect KEEPS the Beef's name beside
      Core's Rectangle, because they are not the same type: this one carries the edge accessors,
      the mirroring helpers and a union, and FromRectangle and ToRectangle are the seam. CA1716
      is off for the assembly, as it is for Fonts, RHI and VFS: `Property` is reserved because VB
      spells a keyword that way, and Property<T> read beside StringProperty, Computed and Effect
      is worth more than a renamed one.
      THE FOUR DESTRUCTORS, which is the decision with teeth. Reactive gave Observable, Observer,
      Effect and EffectScheduler a `~this`, because Beef links are raw pointers and a deleted
      object must unlink or leave a dangling one. The collector takes cycles, so most of that
      work has nothing to do here, and the port keeps exactly the two pieces that are NOT about
      memory: an Effect must leave its scheduler's queue, or a scheduler holding the last
      reference to a retired effect still runs it, and a retired EffectScheduler must release
      what is queued on it, or each effect keeps pointing at a scheduler that will never flush
      and IsQueued stays true, which stops the effect responding to changes at all. Both are
      IDisposable. Observable, Observer and Property are not: nothing runs them, and an observer
      that keeps a property alive is keeping something it may yet read. DetachAll stays public,
      and the Beef test that deleted a property to prove an effect kept no dangling source now
      asks for that unlink directly, which is the same event by the only means C# has. The
      fifth retirement of an ownership transfer in this port and the fifth to need nothing in its
      place; MutationQueue's Enqueue is the sixth.
      ONE CASE HELD BACK, named rather than dropped: CalcTests' third, that a transition between
      a calc() and a plain length blends each unit, needs StyleInterpolationDetail.MixLength from
      inside the cluster. CalcTests.bf stays on disk until it lands. The other six suites are
      ported whole and their Beef files are gone with them.
      Theme's stylesheet was lifted out of the Beef mechanically rather than retyped, its uniform
      leading indentation removed and nothing else, because 178 lines of CSS copied by hand is
      how a stray character gets into a sheet nobody reads closely.
      LAYER 1 is the LAYOUT RECORD (LayoutStyle.bf, 611 Beef lines and 106 members; 983 C# lines in
      four files, with 240 test lines), 8 cases. What a node asks of layout: the lengths and their units, the
      grid tracks and placements, the constraints a container measures a child with, the record
      itself, and the slot set that records which properties code has pinned against the sheet.
      The Beef held all of it in one file; the enums, the value types, the record and the slot
      machinery are four here and nothing else about them changed. cUnbounded and IsUnbounded sit
      on LayoutConstraints, which is the type that takes them, and the slot helpers under a
      StyleSlots class, since C# has no free functions; ChangedLayoutSlots became
      LayoutStyle.ChangedSlots, which reads two records and belongs with them.
      ITS TESTS ARE NOT PORTED, because the Beef has none for this file: every layout case there
      goes through a node and a scene, which are inside the cycle. These 8 check what answers on
      its own, and one of them exists because of a divergence that would otherwise go unnoticed.
      The Beef sized its slot name table BY THE SLOT COUNT, so its compiler refused a slot
      without a name; a C# array carries no such bound, and a slot added without one would throw
      when something asked for it, a long way from the change that caused it.
      TheSlotNameTableCoversEverySlot is that check moved from the compiler into the suite, and
      the same reasoning will apply to every other table the Beef sized by an enum.
      LAYER 2 is the two files the core DEPENDS ON from outside it (PopupPlacement.bf and
      ModelIndex.bf, 252 Beef lines; 337 C# lines with 225 test lines), 13 cases. Where a popup
      goes against an anchor, and the address of a cell in a model. Their tests are not ported
      either: the Beef checks placement through PopupTests, which builds a scene and real menus,
      and EventsTests calls PlacePopup but wants fourteen other cluster types. Placement is pure
      geometry and that is where a flip or a clamp goes wrong, so the flip, the shrink, the
      clamp, the gap, and the logical sides read in both directions are checked directly.
      LAYER 3 is the three files that stand clear of the core once the graph is read properly
      (Variant.bf, Commands.bf and ResourceProvider.bf, 655 Beef lines; 960 C# lines with 538
      test lines), 25 cases, 2 of them the Beef's. A cell's value and the order two of them sort
      in, a GUI's commands by id, and the seam a sheet loads an asset through. Only
      CommandSetTests was portable: the Beef reaches Variant through ModelTests and the provider
      through SheetsTests and StyleEngineTests, which build models and scenes and so sit in the
      cycle, so Variant's reading, rendering and comparison, and the provider's data: URL
      decoding, are checked directly instead.
      THREE DIVERGENCES HERE. The collector takes half of Variant away. Its text, keys and
      gradient were either BORROWED from the caller or OWNED by it; an `Object mOwned` recorded
      which; Dispose freed what it owned; and View() handed out a copy owning nothing, because a
      plain assignment of an owning Variant would otherwise make two owners of one string. A
      string is immutable here and the keys and the gradient are references the collector keeps,
      so IsOwner, View and Dispose are gone. Copy() STAYS, because it was never only about
      ownership: it is a snapshot, for a caller keeping a value past the next change of the model
      that gave it, and a Variant built from an array still aliases that array exactly as the
      Beef's borrowed one did. FromCurve takes the ARRAY rather than the Beef's span, because a
      span cannot be a field of a struct that lives in a model's list, and holding the caller's
      array is the same borrowing by another spelling.
      Second, a data: URL's payload is BYTES. The Beef percent decoded and base64 decoded
      straight into a String, which is a sequence of UTF-8 bytes there, so inline SVG markup came
      out correct with nothing said about it; the same code over a UTF-16 string would turn each
      byte into a character and mangle every non-ASCII one in the markup. So the decoding produces
      bytes and reads them as UTF-8 once at the end, which is what the Beef was doing implicitly,
      and a test covers it with an e acute written as %C3%A9 and a clef written as four bytes.
      Third, `IResourceProvider` is `ResourceProvider`. The Beef had to say in a comment that it
      is an abstract class and not an interface, because it keeps the inline SVGs it has parsed;
      in C# an I prefix would make that comment necessary at every encounter.
      THE MEASUREMENT CORRECTED, and it was mine to correct. I reported 88 files and 49,192 lines
      in the component holding Node, from a graph that read every capitalised word in a file as a
      reference to the type of that name. That overcounts in one systematic way: in
      `public EasingKind Kind = .Linear;` the word `Kind` names the MEMBER and collides with
      ColorPicker's `Kind` type, so Easing read as needing ColorPicker, and `String Text` made
      UndoStack need Text.bf. Counting a word as a type only where it is neither a declarator's
      name nor a member access, and tokenising the punctuation so that `(Foo a, Bar b)` keeps
      Bar, puts the component at 82 files and 47,427 lines of the 98 that were left, and lifts
      four files clear of it: the three of layer 3, and GuiReflect, which needs Variant. Twelve
      files and 3,911 lines still hang off the component and follow it (LayoutImpl,
      AccessibilityImpl, GUIClusterImpl, Bindings, DebugOverlayImpl, SvgDrawable,
      TextEditingKeys, StyleCheck, ImageDrawable, DragPreview, Tooltip, Disclosure).
      THE CONCLUSION DOES NOT CHANGE, only its size. Event has `Node Target` fields and Node's
      own signatures take MouseEvent, so neither compiles without the other, and every file in a
      cycle with Node is in the same position: there is no green build to be had between the
      first file of the component and the last, which rules out the file at a time approach the
      rest of this port has used. The way through is a DECLARATION PASS over the 82: every type
      and member with a body that throws, which compiles, and then the bodies filled file by
      file, each landing with its Beef suite as the types it needs become real. That keeps the
      build green and lets the suites come back in the order the cluster allows rather than all
      at the end. Measured rather than guessed this time, that pass writes 374 types and roughly
      5,150 members before the first cluster suite can run. BOTH FIGURES WERE WRONG ONCE AND ARE
      CORRECTED HERE: 461 counted a Beef `delegate void(Float2) Follow` as a type declaration,
      when the word after `delegate` is the delegate's RETURN type and the whole line declares
      a FIELD, so 87 members were being counted as types; and 4,770 counted member lines one
      tab in, which missed every nested type's own, of which there are 70. The member figure is
      still a floor, being a count of line shapes that does not see a member written with no
      access modifier at all.
      GUIREFLECT COMES BEFORE IT and is not part of it. `[GuiReflect]` is Beef COMPTIME, an
      IComptimeTypeApply attribute that generates a type's property table from its declaration at
      compile time, and 46 files in the module carry it or [GuiProperty]. It is not a scripting
      facility, whatever GuiScript's comment about [Scriptable] suggests: the tables are read by
      ElementTypes (the tag to type registry markup builds an element from), MarkupLoader,
      StyleApplier, Bindings, Tween, StyleSelector, AccessibilityImpl and Node, so the no
      scripting decision does not drop it. C# has no comptime, so it is a ROSLYN SOURCE
      GENERATOR, which is the user's decision and the one the engine is already built for:
      Diligent.Core.Generators holds ReflectCatalogGenerator, which does the same job for Core's
      own [Reflect] types, for the same reason the player's trimmer gives (generated code is code
      like any other, and the trimmer keeps what it names, where Assembly.GetTypes answers with
      whatever survived). Its scoping carries over too: a generator sees only its own project's
      syntax, so the GUI's table is per project, as SerializableRegistryGenerator's registry is,
      and Toolkit, Docking, Profiler.GUI, Code and Gamekit each get their own; a type's chain to
      the nearest reflected base still crosses assemblies, the base's table being a public static.
      LAYER 4 is GuiReflect's RECORDS and the loose value helpers the generated code needs
      (the hand written half of GuiReflect.bf, 870 Beef lines of which this is the part that is
      not comptime, plus three functions lifted out of DataModel.bf; 855 C# lines with 616 test
      lines), 18 cases. GuiReflect.bf is NOT deleted with this: its comptime half becomes the
      generator, and the file goes when that lands, as CalcTests.bf is being held for the same
      reason. DataModel.bf keeps VariantsEqual, the one of its helper group that needs Node.
      WHY THE HELPERS MOVED. Every generated setter converts what it is given to the property's
      type first, through the Beef's ConvertVariant, which lives in DataModel.bf inside the cycle.
      The generated setters cannot wait for the cycle, so NumberOf, FormatVariant and
      ConvertVariant come out of it and sit beside the tables as GuiValue.TryNumber, Format and
      TryCoerce. They are NOT named after a variant on purpose: the Beef's took a System.Variant,
      its any-value, and this module also has a Variant of its own, the value a model hands a view
      for a cell. They are not the same thing, so the Beef's names would say the wrong one. A
      loose value is an `object?` here, a boxed value or a reference, with none of the Beef's
      ownership.
      THE RECORDS ARE IMMUTABLE, which is the one structural change. The Beef built a table by
      mutation: GuiTypeInfo kept a private Add, GuiMemberInfo a protected Describe and SetRange,
      and the generated code reached them through [System.Friend]. C# has no friend access, and
      the generated code for Toolkit or Docking is in another assembly, so a mutating builder
      would have to be public and the records would then be writable by anyone. They take
      everything by constructor instead, which is what Core's TypeDescriptor does for the same
      reason, and is the right shape for a table many threads read; the generator emits one
      constructor call per type with its properties as a collection expression. GuiMemberMarks
      gathers the optional inspector metadata into one value so that a member carrying none of it
      is spelt `default`, and it reads its three strings through null coalescing getters because
      `default` runs no constructor.
      TWO SMALLER ONES. A value struct's field was read and written through a `void*` at the
      reader's own copy; unboxing copies in C#, so a setter taking the box by value would set a
      field on a copy and throw the result away, and GuiFieldSetter takes it by reference and puts
      the changed struct back. And GuiListInfo.ReleaseElement is gone with the rest of the
      ownership: an element a list lets go of is collected, where the Beef released a counted one
      and deleted any other.
      THE TABLES IN THE SUITE ARE BUILT BY HAND, and that is deliberate for now. The Beef's
      GuiReflectTests declares types carrying [GuiReflect] and checks what the comptime emitted,
      so it can only come back with the generator; building the same tables by hand checks the
      records and says exactly what the generator has to emit, which makes the suite the
      generator's specification as well as the records' test.
      LAYER 5 is the TABLE GENERATOR: GuiTableGenerator in
      Diligent.Core.Generators, 848 lines, with 13 cases over its emitted text in
      Diligent.Core.Generators.Tests (544 lines) and 11 over the tables it really builds in
      Diligent.GUI.Tests (417 lines), 10 of those 11 the Beef's. It emits, for each [GuiReflect]
      type, a lazily built StaticGuiType
      chained to the nearest reflected base's, an override of GuiType where an ancestor declares
      that virtual (Node is the root of that arrangement), a creator where one was asked for, and
      per [GuiProperty] property its names, type, flags, accessibility name, a get thunk and a set
      thunk, with what an inspector reads of it.
      STAGE ONE IS THE TABLE AND ITS PROPERTIES, and the line is drawn where the evidence put it
      rather than by guess: `Cases`, `Fields` and `ListInfo`, which are an enum's cases, a value
      struct's marked fields and a list's thunks, are read by nothing in Sedulous.GUI at all. The
      only readers in the whole tree are GUI.Toolkit's PropertySource and ReflectedSource, the
      inspector's two sources, and that module is not ported. What the module itself reads is
      FindCss, which the style applier and the markup loader call, and Find, and those work now.
      So the VALUE DESCRIPTION was stage two. It LANDED on 2026-12-10, ahead of GUI.Toolkit,
      because all the GUI satellites but scripting are being ported and the inspector needs it:
      the generator emits an enum's cases, a value struct's [GuiProperty] fields and a List's
      thunks, each recursive into what it holds to the Beef's depth of 6, and GuiReflect.bf and
      GuiReflectTests.bf are both retired. All ten of that suite's cases are ported, and one more
      the Beef did not have.
      THE PARTIAL REQUIREMENT is the one thing the Beef did not need. Its comptime injected a body
      into the type itself; a Roslyn generator can only add a declaration beside it, so a
      [GuiReflect] type must be partial, and DLG0007 says so when one is not. That is 25 types to
      mark across GUI and Toolkit when they land. A reflected type is also a top level, non
      generic class, which the emitted partial takes for granted; all 25 are, so there is no
      machinery for the other cases and one of them would fail to compile rather than be quietly
      skipped.
      [GuiReference] NEEDED NO NAME RESOLUTION. The Beef resolved the type name where the
      reflected type holding it is declared, so a name no type has fails the build. Writing
      `typeof(TheName)` into a generated file whose namespace is that type's namespace IS that,
      for nothing: the C# compiler does the resolving and an unresolvable name is an ordinary
      CS0246. No lookup code and no second diagnostic.
      THE TESTS SIT IN TWO PLACES on purpose. The generator's own suite reads the emitted TEXT, one
      case asserting a whole file verbatim as ReflectCatalogGeneratorTests does, because that is
      the only way to see a generator's output as a reviewer does. The BEHAVIOUR is checked in
      Diligent.GUI.Tests, which carries the generator as an analyzer of its own (an analyzer
      reference does not travel along a project reference) and declares [GuiReflect] types, so the
      tables under test are the ones really generated. Diligent.Core.Generators.Tests gained a
      reference to Diligent.GUI for its probe source; that is a TEST project pointing at a module
      above it, which is the only way it can run, and the alternative, a probe declaring its own
      copies of the attributes and records, would let the emitted code drift from the real
      GuiTypeInfo constructor with no test noticing, which is the one thing a generator exists to
      prevent. The generator itself still references nothing of the engine's.
      TWO THINGS THE TESTS CAUGHT. An attribute's enum argument arrives boxed as the enum's
      UNDERLYING type, so GuiPropertyFlags written `: byte` hands back a byte; reading it as one
      particular integer type made every flag come out as none, silently, and two ported cases
      failed on it. And the emitted text now uses line feeds rather than the host's newline,
      because every project here is built Deterministic and a generator whose output differs
      between a Windows build and a Linux one is not.
      HOW THE DECLARATION PASS WILL ACTUALLY GO, refined now that the shape of it has been
      measured. One commit of 47,000 lines is not reviewable and is not needed. The types and the
      members come apart: a SHELL is enough for a signature elsewhere to compile. So the pass is
      a shells file first, holding all 374 types as empty partials, with the 66 enums and the 7
      interfaces written whole because an enum cannot be partial and an interface shell is its
      whole declaration; 70 of the types are nested and go inside their container's shell, and one
      is generic (ElementTypes' `Element<T> where T : Node`), whose constraint a shell may omit
      because only one part of a partial need carry it. That file compiles on its own and is a
      few hundred lines. Then ONE COMMIT PER BEEF FILE adds that file's member signatures with bodies
      that throw, which compiles because every type it names already exists and no body resolves
      anything. The shells file shrinks as it goes and is deleted when the last signature lands.
      Then the bodies, file by file, each with its Beef suite as the types it needs become real.
      Always green, reviewable a file at a time, and the same destination.
      LAYER 6 is THE CYCLE'S ENUMS, 66 of them holding 527 cases, 992 C# lines into 28 files
      that are the start of their Beef file rather than a translation of it, so no .bf is
      deleted here; 101 test lines, 5 cases. It needed no shells after all, which is the thing worth recording: an enum's cases
      name nothing but the enum, so an enum compiles with none of the cycle around it, and a
      NESTED enum goes inside `partial class Container` in the container's OWN permanent file,
      where its members will go later. Nothing has to be moved afterwards and no scaffolding file
      was written. Shells are needed when member signatures start, not before.
      LIFTED BY SCRIPT, for the reason port_theme.py lifted 178 lines of CSS: 527 cases whose
      position is their value, where a slip is a wrong key code or a wrong style kind that nothing
      would notice until something behaved oddly. 65 came over mechanically; DialogRole did not,
      being the only one of the 66 that is more than its cases. A Beef enum may declare methods
      and a C# enum may not, so its Name and Named sit beside it in a static class, Name as an
      extension so `role.Name()` still reads about the way `role.Name` did.
      HOW THE LIFT WAS CHECKED, which matters more than the lift. A count written into a test
      cannot catch a case the lifter dropped, because the count would be wrong the same way and
      would agree with it. So the cases were read back out of the .bf and out of the .cs by two
      readers sharing no code and compared name for name in order: 65 enums, 527 cases, no
      difference. The checker earned its place at once by reporting KeyCode as 21 cases against
      the Beef's 118, and the investigation found the CHECKER at fault, not the lift: it read one
      case per line where the Beef writes the keyboard several to a line. The emitted file had all
      118. A failing check says something disagrees, not which side is wrong.
      WHAT THE COUNTS IN THE SUITE ARE FOR, then: the next edit, not this one. They say how many
      cases the six longest enums are supposed to have, those being where a case is most easily
      lost. The rest of the suite is the behaviour: DialogRole's round trip, the pinned values
      (TextEffectPart's 1, 2 and 4, which TextRuns masks a byte with, and KeyCode's Unknown at 0
      with the Shell bridge mapping platform codes onto the order after it), and NavOverride's
      Count sentinel, which the Beef sized an array by and which therefore has to be the number of
      real overrides.
      THREE SMALL DIVERGENCES. NavOverride's cases were spelt NavOverrideUp and so on inside an
      enum already called NavOverride; C# scopes a case under its type, so the prefix said it
      twice and CA1712 refuses it, leaving Up, Down, Left, Right, Next, Previous and Count. Two
      doc comments in StyleProperties named a CSS grammar with angle brackets, which a C# doc
      comment reads as XML; layer 7 handles that whole class of comment mechanically, so they are
      the Beef's words as a plain comment rather than reworded. And TextEffectPart is NOT marked [Flags] although its values are bits: the Beef keeps
      the mask in a separate byte field and casts the enum to it, so no combined value of the enum
      type ever exists.
      LAYER 7 is THE TYPE SKELETON: all 308 class, struct and interface declarations of the
      cycle, with empty bodies, in the same permanent files layer 6 put the enums in. No
      scaffolding file was written and none has to be unpicked, because a Beef file's types all
      belong in its one C# file, so the declaration a shell opens is the one its members will be
      added to. NO TESTS, and there is nothing to test: a declaration with an empty body has no
      behaviour. What stands in for them is two checkers, described below, and they check against
      the Beef rather than against a second reading of it by the same author.
      EVERY CLASS AND STRUCT IS `partial`, because 25 of them carry [GuiReflect] and the table
      generator emits the table as another part of the type. Interfaces are not: nothing is
      generated into one.
      NO BASE LISTS, deliberately. A shell derives from nothing, and each type's real base arrives
      with its members. Writing the bases now would compile today and stop compiling the moment a
      base gained its first abstract member while its derived types were still empty, which is
      exactly the order the signature pass runs in.
      THE MODIFIERS ARE MEASURED, not assumed: 210 top level types with no modifier, which this
      module makes public as the rest of the port does; 28 `internal static`; 7 `abstract`; 3
      `static`; 39 nested `private`, 20 nested `public`, 1 nested `protected`; no bare nested
      type; and one generic, `Element<T> where T : Node`.
      WHAT THE CHECKERS CAUGHT, which is the argument for writing them. The declarations are read
      out of the .bf and out of the .cs by readers sharing no code and compared on path, kind AND
      modifiers: 308 match. Two things failed first. Three enums that are `private` in the Beef
      (TextEditModel's RunKind, ContextPredicate's Op and Tween's Route) had been lifted as
      `public` in layer 6, which widens the module's surface without changing a line of
      behaviour, so nothing else would ever have noticed; the emitter reads the Beef's modifiers
      now and reproduces them. And the one generic lost its constraint, coming out as
      `Element<T> where T`, because the declaration was split at its first colon and a `where`
      clause contains one too.
      THE ACTION COLLISION, which is the find of this layer. Scene/Action.bf declares a class
      called Action, the undoable one, and inside the Diligent.GUI namespace that name now finds
      the class rather than System.Action's delegate: two already ported files stopped compiling,
      MutationQueue and Reactive, on `op()` and `fn()`. Eight uses are written out as
      System.Action, which is what the port already does with System.Math beside
      Diligent.Core.Math, and which also tells a reader that the short name here means something
      else. Checked rather than left to chance: Action is the ONLY name among the module's 467
      types that collides with a System one. One more is ahead, Diligent.GUI.Image against
      Diligent.Imaging.Image, which will want the same treatment when that widget lands.
      A DOC COMMENT WITH `<` OR `&` IN IT is emitted as a plain comment rather than a `///` one.
      A `///` comment is XML, and the Beef's quote a CSS grammar, a shortcut and a path; rewording
      each is not something a lift can do, and escaping to &lt; would leave the source harder to
      read than the Beef's. This way the words survive exactly and the only loss is that the line
      is not XML documentation. A bare `>` is ordinary XML text and keeps its `///`.
      THE BATTERY WAS SCOPED, and the scope was measured. Nothing outside Diligent.GUI changed
      here, and exactly two projects consume it: Diligent.GUI.Tests and, since layer 5,
      Diligent.Core.Generators.Tests. Both are green (126 and 60) and that is the whole of what
      this change can reach. Layer 5 was the opposite case and did want the full run: adding a
      generator to Diligent.Core.Generators puts it inside the compilation of the 34 projects that
      load that project as an analyzer.
      LAYER 8 CORRECTS THE MEASUREMENT A THIRD TIME, and this time it changes what the rest of
      the module costs. THE CYCLE IS 12 FILES AND 14,543 LINES, not 82 and 47,427. I had reported
      it twice too large, and the reason is the same both times: the graph counted a word as a
      reference to a type of that name wherever it appeared.
      Dropping a word that FOLLOWS another identifier fixed `public EasingKind Kind`, the
      declaration. It did nothing for `Kind == .Linear`, the USE, and a member read as an
      expression looks exactly like a type named the same. Easing stayed in the cycle on that one
      edge and nothing else. So a word counts now only where the code around it can mean nothing
      but a type: the next token is a dot, an identifier, a generic bracket, `[` or `?`, or the
      previous token is new, scope, as, is, typeof, append or a colon. A bare word followed by an
      operator, a comma or a semicolon is a VALUE, and that is the class the earlier rules let
      through. A CAST is the one type position this cannot see, `(Node)x` being the same shape as
      `f(Kind)`, so the rule now errs toward MISSING an edge, and the compiler is the judge of any
      file it calls free.
      WHAT THE MODULE ACTUALLY LOOKS LIKE, of the 95 files and 52,208 lines left:
        - the cycle holding Node, 12 files and 14,543 lines: Event, Node, EventDispatcher, Keymap,
          Navigation, StyleProperties, StyleValue, Image, Label, Menu, UINode, UIWidget;
        - four smaller cycles: Text with TextLayout and TextRuns (3 files, 3,193); MarkupLoader
          with ElementTypes, ItemView, ListView, TableView and TreeView (6 files, 4,153);
          CSSParser with StyleSheet (2 files, 1,944); Tween with TweenImpl (2 files, 1,168);
        - and 70 SINGLE FILE groups, 27,207 lines, in a topological order, each of which can be
          ported on its own with its Beef suite, which is how every other module in this port was
          done.
      So more than half of what is left is ordinary work, and the declaration pass is wanted only
      for five bounded groups, the largest of them 12 files. The shells of layer 7 are what make
      even those tractable, and they were not wasted: every type existing is what lets a file be
      ported without its neighbours.
      THE FIRST ONE OUT, as proof rather than argument: Drawing/PictureBaker.bf, 54 Beef lines for
      58 C# and 104 of tests, 4 cases, and the .bf deleted. It is a struct and an interface over
      ImageData, Rectangle and SVGDocument, all of them already ported, and the compiler agreed it
      needed nothing of the cycle. Its own Beef suites are not portable (DrawingTests,
      BorderImageTests and SvgDrawableTests each build a scene), so what is checked is the seam's
      shape: the 128 pixel limit the Beef pinned, a region carrying its page and rectangle, and a
      baker written against the interface answering nothing while it waits and out of its atlas
      once it has baked.
      LAYER 8'S FIGURE WAS WRONG TOO, and this is the fourth measurement of the same thing. The
      cycle is 65 FILES AND 36,611 LINES, with 29 files and 15,543 lines outside it. The run of
      figures is 88, 82, 12 and now 65, and each move has a cause worth keeping, because the
      lesson is about the method and not the number:
        - 88 counted every capitalised word, so a member sharing a name with a type made an edge;
        - 82 dropped a word after another identifier, which fixed the DECLARATION and not the USE;
        - 12 required a type POSITION, which fixed the use and then threw away every
          NAMESPACE QUALIFIED name: `Sedulous.GUI.Action` puts a dot before Action, and the rule
          skipped anything after a dot as a member access. The Beef writes 24 references to Action
          that way, 32 to ItemId, 22 to StyleSheet. Those are real edges and they were all gone.
        - 65 keeps the type position rule and follows a dotted chain back to its root, counting
          the name when the root is a namespace and not when it is a value.
      WHAT IS STILL MISSING, so the figure is read as a FLOOR: a cast, `(Node)x`, has the same
      shape as passing a member, `f(Kind)`, and a nested type reached through its owner,
      `Node.ElementRef`, roots at a type rather than a namespace. Both are invisible to the rule,
      so the cycle is at least 65 files.
      WHAT DOES NOT CHANGE, and the reason the work so far stands: the method is the topological
      order as a source of CANDIDATES and the compiler as the judge. PictureBaker was ported out
      of what 88 and 82 both called the cycle and the compiler agreed it needed nothing, which is
      the check that matters. The shells matter more under this figure, not less: 65 files cannot
      be ported one at a time, and every type already existing is what will let their signatures
      be written at all.
      WHAT IS PORTABLE NOW, measured and listed rather than estimated: DrawContext (164, nothing),
      Easing (335, nothing), Drawable (41, after DrawContext), Disclosure (38, after DrawContext),
      Motion (419, after Easing), the Text trio (3 files, 3,193, mutually cyclic, after
      DrawContext), UndoStack (101, after Text), TextEditModel (574, after UndoStack) and
      Accessibility (305, after Text). GuiReflect's 870 stand outside too but wait on the
      generator's stage two. The other twenty, StyleApplier and StyleManager and Tween among them,
      each name something in the cycle and follow it.
      THE DRAWING SEAM is the next three out of the 29: DrawContext, Drawable and the
      disclosure chevron, 243 Beef lines for 237 C# and 442 of tests, 14 cases, and the three .bf
      deleted. DrawContext is the renderer seam, every GUI draw routing through a VGContext rather
      than a global batch, with the clip, transform and opacity stacking, the culling test and the
      counting a frame reports. None of their Beef suites is portable (DrawingTests, CullingTests,
      ImageDrawableTests, ExpanderTests and TreeViewTests each build a scene or a widget), so the
      arithmetic a node's draw depends on every frame is checked directly instead: the 32 pixel
      visible margin, the clip grown by it, culling off making every node draw, a rect's device
      bounds under a scale and under a translation, and the device scale as the root of the area
      scale.
      ANOTHER SITE RETIRING RefCounted, the Beef having made a Drawable reference counted so each
      holder kept a reference and whoever made one released its own. The collector keeps what
      anyone holds, so the base class goes with the retain and release at every call site. Inside
      Drawable the type name Color has to be written in full, because its own property is called
      Color and that is what an unqualified one finds, which Core's GradientColorStop says of its
      field as well. Disclosure.bf was a `static {}` block holding one free function,
      DrawDisclosure, and is Disclosure.Draw: the same name said once instead of twice.
      WHAT THE CHEVRON'S SUITE LEARNED, which is worth more than the chevron. Its first write read
      the batch's vertices as the path's three points and compared them with the numbers the
      function computes. They do not match and should not: a filled path is tessellated with an
      anti-aliasing skirt, so a point at 6 comes back at 5.2197. The skirt is not what is under
      test, so the suite asserts what the chevron MEANS in relations that hold whatever the
      tessellator adds: which way it is longer, that it is centred on the axis it is symmetric
      about, that right to left mirrors it about the area's centre, and that it grows with the
      area up to its cap. A second expectation was wrong there too and the code was right: the cap
      binds from an area 10 ACROSS, not 20, because 10 times 0.4 is already the 4 it stops at.
      EASING, with the two splitters it needed taken out of StyleValue.bf: 335 Beef lines into
      Easing.cs and 118 into ParseUtil, with 291 test lines, 12 cases, 6 of them the Beef's whole
      EasingTests. Easing.bf is deleted; EasingTests.bf is KEPT, its last three lines reading a
      sheet's transition through ParseTransitionList, which is Motion's. StyleValue.bf is kept too
      and is now partly ported: SplitTopLevel and SplitFunction are not to be ported again with
      it.
      WHY THE SPLITTERS MOVED, which is the GuiValue move again: everything that parses a CSS
      value goes through them, they depend on nothing but ParseUtil's own trimming, and they live
      in a file inside the cycle. They take RANGES rather than the Beef's List<StringView> and out
      StringViews, for the reason CSSValues gives about its argument list: a span cannot be the
      element of a generic collection, and one handed back through `out` could outlive what it
      points at, so what comes back is WHERE each part is and the caller slices it.
      THE GRAPH WAS MISSING A WHOLE CLASS OF DEPENDENCY, which Easing found. A Beef `static {}`
      block holds functions that are visible across the namespace and are members of no type, so a
      call to one names no type at all: Easing calls SplitFunction and SplitTopLevel and read as
      free of the cycle while depending on a file inside it. The graph counts free function calls
      now, and that took three further corrections of its own, each a real fault:
        - a type's own method called without `this.` looks exactly like a free function call, so
          UndoStack's own Push made an edge to StyleProperties, which declares a free Push, and
          Accessibility's own Find made one to ElementTypes;
        - a free function name declared in TWO files resolved to whichever was found first, so
          Motion's call to its own AppendNumber read as a call into Keymap, which declares another;
        - a name declared in several files cannot be resolved by name at all, so that edge is left
          out rather than guessed.
      WHERE THE MEASUREMENT STANDS, and this is the last time a single figure gets quoted as
      though it were settled: 69 files with the rule as it now is, against 88, 82, 12 and 65
      before it. The first estimate was the closest. A regex over the sources is a CANDIDATE
      GENERATOR and not an oracle, and what it is good for is saying which file to try next; the
      compiler says whether the try was right. Easing is the case in point, the graph still
      showing its edge into StyleValue while the C# builds, because the splitters it wanted are
      out of there now.
      WHAT THE PORT GAINS BESIDES A FILE: all six Beef cases pass unchanged, including the Bezier
      sampled at 51 points along its own parametric curve and all thirty named curves checked at
      both ends. A port that gets that right on the first run is a port of the arithmetic, not a
      transcription of it.
      MOTION, which the splitters unblocked as intended: 419 Beef lines for 490 C# and 389 test
      lines, 13 cases. What `transition` and `animation` declare, the four and eight longhands
      each expands into so that every one cascades on its own, and the specs composed back out of
      those longhands with a shorter list repeating to the length of the property or name list.
      Motion.bf is deleted, and so is EASINGTESTS.BF: the check held back one commit ago reads a
      sheet's transition through ParseTransitionList, which is Motion's, so that suite is now
      ported whole, every case and every line of it.
      THE SPECS KEEP THEIR CLASSES AND LOSE THEIR OWNERSHIP. The Beef said a spec owns its text so
      it is a class, and a list of them owns its items, which the parsers add and the caller
      deletes. A spec is still a class, being a thing a style run holds on to, but nothing owns
      anything: a list of specs is a list of specs, and the nameless animation the Beef deleted at
      the end of ParseAnimationList is simply never added.
      THE FREE FUNCTIONS TOOK THE FILE'S NAME, which Easing's could not: no type in Motion.bf is
      called Motion, so the `static {}` block became `static class Motion` and reads as
      Motion.ParseTransitionList. Easing's had to be Easings, the struct having taken the name.
      ITS OWN SUITE IS NOT PORTABLE: TransitionTests' fourteen cases build a UIWidget against a
      StyleSheet and a StyleManager under a SceneRoot, four types in the cycle. What is checked
      instead is the text, which is where this goes wrong if it does: the parts taken in any order
      past the property, `all` and `ease` as the defaults a bare duration gets, the longhand text
      an easing writes back as (a steps function as `steps(4, jump-both)`, ease-out as
      `cubic-bezier(0, 0, 0.58, 1)`, a named curve by its name), the cycling of a short list, and
      an unparsable longhand item falling back to its initial value.
      TEXT RUNS, which turned out not to be part of a trio at all: 520 Beef lines for 715 C# and
      198 of tests, 9 cases, all nine the Beef's TextRunsTests, and both .bf deleted. Rich text as
      styled spans and inline icons, and the small markup that writes them, where a tag that is
      malformed or unknown is kept as text and reported rather than dropped.
      THE TRIO WAS TWO FILES AND A PHANTOM. The graph put Text, TextLayout and TextRuns in one
      cycle, so all three would have had to land together, 3,193 lines before anything could be
      checked. TextRuns' edge to Text was `Text.Set(other.Text)`, its own FIELD being called Text
      and Text.bf declaring a type of that name: a word followed by a dot counts as a type under
      the rule that catches `Sedulous.GUI.Action`, and a member access reads the same way. The
      compiler settled it: TextRuns builds alone. So it landed alone, with its suite, instead of
      waiting for 2,673 lines of its supposed neighbours.
      THE OFFSET IN A DIAGNOSTIC was in BYTES in the Beef and is in code units here, which is the
      UTF-16 rule Fonts set and TextSegmentation already follows. For markup that is all ASCII it
      is the same number, and either way it is an index the caller can slice the markup with.
      A RUN KEEPS ITS CLASS AND LOSES ITS OWNERSHIP, as Motion's specs did: the Beef said a run
      owns its strings and so needs a deep Set, and a document owns its runs and its diagnostics.
      Set is an assignment of fields now, and a document that lets go of its runs lets go of them.
      Effects is a VALUE, so where the Beef wrote through `style.Effects.OutlineWidth = ...` into
      the field, the changed copy has to go back.
      AND A COMMENT OF MINE WAS WRONG, which this file is what found. CSSValuesDetail's ReadFour
      said a delegate cannot take a span in C#, and that is not so: a NAMED delegate type may, and
      TextRuns' TextMarkupColorResolver is one. What cannot is a Func over a span, a ref struct
      being no valid generic argument. ReadFour's shape, taking `resolve` and a context rather
      than a delegate, is still the right one, sparing an allocation and an indirection per part
      where its two callers wanted exactly two readings, but it is a choice and the comment now
      says so.
      TEXT LAYOUT, the module's largest file: 1,939 Beef lines for 2,757 C# and 439 of tests, 17
      cases. The inline formatter, the caret and selection geometry, CSS's face matching, the bidi
      resolution and reordering, the three ellipses and the line builder. TextLayout.bf is KEPT:
      its own suites load Roboto through a TrueType font service and shape it with HarfBuzz, and
      TextLayoutTests also builds a Label and an EventDispatcher, so they come back with the
      fixtures that load a font. Nothing else covers what is here, so 17 cases cover what needs no
      font: the caret and selection geometry, which reads a layout's glyph runs whatever put them
      there and so is exercised exactly by layouts built by hand, and the weight and face matching,
      which is CSS's table lookup.
      FOUR PLACES WHERE THE BEEF COUNTED UTF-8 BYTES, each of which a transcription would have got
      wrong silently:
        - an icon stands for 3 in the plain text, which is U+FFFC's length in UTF-8 bytes and is
          ONE code unit. It is a named constant now, IconTextLength, because it is written in two
          places and every offset after an icon depends on it;
        - CodepointCount counted the bytes that are not UTF-8 continuation bytes; the same count
          over UTF-16 is the chars that are not the low half of a surrogate pair;
        - CodepointOffsets found a codepoint's start the same way, and finds it the same new way;
        - the bidi scan tested `(uint8)Text[i] >= 0xD6`, a UTF-8 LEAD BYTE of U+0590 or above, and
          UTF-16 says `Text[i] >= 0x0590` directly.
      AND ONE THAT WOULD HAVE BEEN WRONG THE OTHER WAY. A glyph's cluster is a CODEPOINT index,
      which was checked rather than assumed: ScaledFontView advances its cluster counter once per
      codepoint, separately from its walk over code units. So the Beef's codepoint offset table is
      still exactly what maps a cluster to a text offset, and only what it holds changes from bytes
      to code units. Had clusters been code unit indices, keeping that table would have mis-mapped
      every glyph past the basic plane.
      FIVE C# SHAPES. A piece holds its run's STRING and a range into it, where the Beef borrowed a
      StringView, because a piece lives in a list and a span cannot, and a string is a reference so
      it borrows as much as the Beef did. The Beef's `IFont[1 + cMaxFallbacks]` on the stack is a
      thread static buffer: C# cannot stackalloc an array of a managed type, and measuring runs per
      piece per line, so allocating one each time would make the layout litter. ResolvedRunFont's
      sized array of faces is an [InlineArray], as the rest of the port writes one. ForEachFaceStretch
      and ForEachFamily took a delegate per item and hand back lists, one of them because its caller
      accumulated into a variable a lambda cannot capture by reference. And a struct inside a List
      is written through CollectionsMarshal.AsSpan: the Beef's list indexer handed back a reference
      and C#'s hands back a copy, so `run.Glyphs[g].X += dx` moves nothing at all.
      TWO EXPECTATIONS OF MINE WERE WRONG, both in the suite and both the code being right: LineOf
      at a wrap gives the line the offset STARTS, not the one it ends, and stepping right from the
      start of a wrapped line stays on that line because it is already past the wrap.
      TEXT, what a widget measures and draws with: 734 Beef lines for 967 C# and 265 of tests, 11
      cases, all eleven the Beef's TextTests. Text.bf and TextTests.bf are deleted, and so is
      TEXTLAYOUT.BF, which should have gone with the last commit: its source was fully translated
      there, and the rule is that a .bf goes when its SOURCE does. Keeping one is for a file only
      PARTLY ported, as GuiReflect.bf and StyleValue.bf are; TextLayout's suites lagging is not
      that. Its two suites stay as .bf of their own, waiting on the fixtures.
      THE BEEF'S OWN ASSERTIONS VALIDATE TEXTLAYOUT, which is the point of this commit beyond the
      file. TextTests needs no font file at all: it declares a MockFont of six pixels per code unit
      and twelve of line height, so it came over whole, and its eleven cases drive LayOutText end
      to end. Wrapping at spaces with the broken space kept on the line, a word longer than its
      line taking its own, min-content at no width, CSS's half-leading from a set line height,
      letter spacing widening a measure, the clamp keeping the first lines and reporting itself,
      alignment within bounds both ways, white-space Pre keeping breaks where NoWrap collapses
      them, and the draw guards producing no geometry without a font. All eleven passed on the
      first run, over 2,757 lines of formatter written from the Beef without being able to run any
      of it.
      WHAT THE MOCK SHOWS about the C# Fonts surface: CachedFont declares its atlas non-nullable
      while the code that reads one checks it for null, FontDraws taking a font with no atlas at
      its word. A font with no atlas is a real state, so the declaration is what is out of step;
      the suite passes `null!` and says why rather than inventing an atlas.
      SIMPLELOWERCASE IS THE BEEF'S TABLE, not char.ToLowerInvariant, and that is deliberate: the
      framework's folding covers far more of Unicode, so swapping it in would change which item a
      keystroke finds, in scripts nothing has been tested against. Widening it is a decision of
      its own.
      THE EDITING MODEL: UndoStack (101 Beef lines for 126 C#) and TextEditModel (574 for 769),
      with EditingTests (9 cases) and TextEditingTests (9, plus one of mine), 466 lines of tests.
      Four .bf go: both sources and both suites. TextEditModelTests.bf stays, needing TextArea.
      OFFSETS ARE CODE UNITS here too, and Snap is where it shows: the Beef backed off a UTF-8
      continuation byte before testing the grapheme boundary, and this backs off the low half of a
      surrogate pair. The same rule in the other encoding, never stopping where a character cannot
      begin.
      THE NAME TABLE LOST ITS COMPILER. The Beef declared it `String[(int)TextEditCommand.Count]`,
      so a command added without a name did not compile. A C# collection expression carries no such
      bound: the same mistake would read past the end when something asked for that command's name.
      EveryCommandHasAName is that check moved from the compiler to the tests, and it asks more than
      the Beef's bound did: every command names itself, each name begins "text.", no two share a
      name, each finds its way back through FindCommand, and a name that is not the model's finds
      nothing. This is the SECOND time a sized-by-count Beef array has had to become a test, the
      style slot table being the first; it is a pattern of this port, not an incident.
      THE FILTER IS NO LONGER OWNED. The Beef's setter deleted the filter it held and took the new
      one; here the old one is simply let go of, and null still means a fresh permissive filter
      rather than none, as it did.
      WHAT THE SUITES VALIDATED beyond the model, all eighteen cases passing on the first run:
      Mnemonics over its hand-written case table (Latin-1, Latin Extended-A both parities, Greek,
      Cyrillic, and the three exceptions), StartsWithIgnoringCase, EachFamily's quoted and spaced
      family list, alike runs merging and spaces collapsing ACROSS runs, a mnemonic's underline
      becoming a run of its own with its decoration placed 0.12 of the pixel height below the
      baseline, LinkAt over a rich text and empty over a plain one, a font without a shaper taking
      no ellipsis while its glyphs still place carets, and a view's ITextLines driving page moves,
      Home and End and a goal column kept across two vertical moves.
      EACHFAMILY TAKES A LIST where the Beef called a delegate per family. The same families in the
      same order, without a closure per call; the ported case reads the list instead of appending
      in a callback.
      TEXTFIXTURES IS HALF PORTED, deliberately. Near and TestClipboard come over now, because these
      suites need them; Load, Shown, ShownInOrder and OneRun load a real font and come with the bidi
      suite, the first thing that needs one. TextFixtures.bf stays until then, and its two ported
      members must not be ported again.
      THE FONT FIXTURES AND THE BIDI SUITE. TextFixtures is whole now (82 Beef lines for 118) and
      BidiTextTests is over (363 for 494, 12 cases), so both .bf go and the half-port recorded just
      above is closed. Diligent.GUI.Tests now references Fonts.TrueType, Fonts.HarfBuzz, Fonts.Bidi
      and VFS: the MODULE depends on none of them, asking Fonts for an interface, and these are a
      host's choices that a test host makes too.
      EVERY OFFSET IN THE SUITE WAS RE-DERIVED, which is the UTF-16 rule reaching into the tests
      themselves rather than the code. The Beef's Arabic word spans eight UTF-8 bytes and four code
      units here, so its "bytes 0 to 8, a space, 9 to 17" became "0 to 4, a space, 5 to 9", and so
      on through all twelve cases. The STEP COUNTS did not move: a line's caret places are counted
      in places, not bytes, so seven stayed seven. That is the distinction worth keeping: the
      encoding changed what an offset means, never how many glyphs or letters there are.
      WHAT IT VALIDATES, all twelve passing on the first run, over DejaVu Sans Mono shaped by
      HarfBuzz with SheenBidi resolving levels: a right-to-left paragraph running from the right
      with its first word rightmost and each glyph read right to left; Latin inside it reading left
      to right to the Arabic's left; an Arabic word inside a left-to-right paragraph keeping its
      place; Start and End alignment following the paragraph, each wrapped right-to-left line
      starting on the right; a caret at a glyph's leading edge and a point finding the nearest edge
      the right way round; a right-to-left paragraph keeping its order with NO resolver installed;
      left-to-right text laying out glyph for glyph identically whether the resolver is installed or
      not; Right stepping through every caret place of a mixed line exactly once with x strictly
      increasing; a point's caret drawing where it was found at every glyph edge in the line; a
      range across directions coming back in two boxes and a whole one in a single box; the model
      moving across a view's caret places; and a clamped right-to-left paragraph putting its
      ellipsis at the LEFT, because that is where such a line ends.
      THAT LAST GROUP IS WHY THIS MATTERED. ResolveBidi, OrderLine, PlacePiece, the caret functions
      and Ellipsize were 2,757 lines written from the Beef with no way to run them; the mock-font
      suites could not reach any of it, since a mock font shapes nothing and reads one way. These
      twelve cases are the first to exercise them, and they found nothing to fix.
      FIVE FIXTURE MEMBERS SIT UNUSED for now: Roboto, RobotoBold, Shown, ShownInOrder and OneRun,
      which only TextLayoutTests.bf calls. It waits on Label and EventDispatcher, both in the cycle.
      They came over with the file because the fixture is one unit, and they are the Beef's.
      THE ACCESSIBILITY MODEL: 305 Beef lines for 369 C#, with 286 of tests, 8 cases, NONE of them
      the Beef's. Its AccessibilityTests and ItemAccessibilityTests, twelve cases between them,
      build a real scene out of Button, Label, SceneRoot, StyleManager, EventDispatcher and
      ItemView, every one in the cycle, so neither could come over. What landed is the half of the
      file that stands alone, and the suite covers exactly that half: the roles and their names,
      the leaf roles read whole, the action and state bits, an item's id against an element handle,
      and the deep copies a node, an update and a request make. The Beef's two suites come with the
      widgets they need.
      A THIRD SIZED-BY-COUNT ARRAY. sRoleNames was declared `String[(int)AccessRole.Count]`, so the
      Beef's compiler refused a role without a name; EveryRoleHasAName is that check moved to the
      tests, after the style slots and the text editing commands. It asks more than the bound did:
      every role names itself, each name is lower case, no two share a name, each finds its way
      back through AccessRoleNamed, and a name that is no role comes back None. THREE of these in
      one module is the clearest single cost of the language change in this port, and the pattern
      is now settled: a Beef array sized by an enum's Count becomes a test of the same name shape.
      THE DEEP COPIES ARE TESTED AS COPIES, not just as equal values. A node's four id lists and an
      update's node list are checked by moving the SOURCE on afterwards and reading the copy again,
      which is the property the Beef's `Set` existed for and the one a shallow assignment would
      quietly break. Set from itself is checked to change nothing, since the Beef guarded that.
      THE FREE FUNCTIONS went into a static class named Accessibility, the file's own name being
      free, as Easings and Motion went before them. cAccessItemIdBit became
      Accessibility.AccessItemIdBit.
      THE CYCLE IS NOT A CYCLE OF FILES. IT IS A CYCLE OF MEMBERS. This is the most useful thing
      measured since the cycle was first counted, and it changes the order of everything left.
      Event.bf names Node twenty times and the graph therefore put it inside the cycle, with the
      other sixty-odd files. But every one of those twenty is a FIELD OR PARAMETER TYPE: grepping
      for member access through a Node-typed expression in Event.bf returns nothing at all. The
      layer 7 skeleton pass already declared all 308 types, so `public partial class Node` exists
      and empty, which satisfies a type reference completely. Event.bf therefore compiled against
      it on the first build, 847 Beef lines for 1,055 C#, with Node still unported.
      WHAT THIS MEANS for the remaining 82: a file is portable when every member it CALLS is
      ported, not when every type it NAMES is. The skeletons broke every type-level edge months of
      work ago; what is left are member-level edges, which are far sparser. The cycle will come
      apart in many small pieces rather than one 69-file commit, and the test for each candidate is
      cheap: grep for member access through the cycle-typed expressions, then let the compiler
      rule.
      COPYVARIANT IS RETIRED, and the collector did it rather than a decision of mine. Its contract
      was "text copied, a value type copied, an object other than text shared by reference", which
      is exactly what assigning an object does in C#: a string and a boxed value are immutable, so
      sharing one IS owning a copy, and anything else was shared there too. DragPayload.Set
      assigns and means precisely what the Beef's deep copy meant, which the ported case proves by
      reassigning the source's Type afterwards. IsText and TextOf go the same way, `is string`
      being the whole of what they did, so neither was lifted out of DataModel.bf.
      WHAT THE BEEF CARRIED AS A VIEW, THIS CARRIES AS A STRING. An event lived for the length of a
      dispatch and its text was a StringView of the dispatcher's buffer, so a handler could not
      keep it. A C# string is immutable and the event holds a reference, so nothing here is valid
      only for the call. That is a widening of what a handler may do, not a narrowing, and it is
      recorded because a handler written against the Beef's rule will still be correct.
      THE SUITE CAME OVER IN PART, 5 of the Beef's 15 EventsTests cases. Three of the other ten are
      already covered: its two popup cases by PopupPlacementTests, which has thirteen of its own,
      and its model index case by ModelIndexTests, which asserts everything that one did. Seven
      wait on files still in Beef: four on Keymap, for KeyContextLayer, ContextPredicate and the
      chords, two on MediaQuery, and one on ActionManager. EventsTests.bf stays, and the five that
      came must not be ported again.
      A FOURTH NAME TABLE, and the weakest of them: sCursorNames was sized by a LITERAL 20 rather
      than by Cursor's count, so even the Beef's compiler would not have caught a cursor added
      without a name, and CursorName would have read past the end. The case I added covers every
      cursor both ways. The event name table is deliberately partial, PositionChanged having no
      scripting name, so what is asked of it is that no two entries collide and that every name it
      does carry goes both ways; the Beef's thirty-nine are still thirty-nine.
      DRAGREQUEST.PREVIEW LOST ITS REFERENCE COUNTING, the Beef's setter having added a reference to
      the node it took and released the one before. That is the collector's job, as everywhere else
      in this port.
      THE MODEL LAYER, the first fruit of the member-level finding: Model, ListModel,
      StringListModel, TableModel and TreeModel, 1,011 Beef lines for 1,234 C#, with 12 of
      ModelTests' 20 cases, 471 lines. Six .bf go. The member test said yes to all five before a
      line was written: every member access in the group is on ModelDrop, declared in Model.bf
      itself, or on TreeModel's OWN private nested Node, which the first cycle graph mistook for
      the widget. SortingProxyModel stays, its source portable but its suite needing TableView.
      `default` IS NOT THE BEEF'S `.()`, AND IT COST TEN FAILING TESTS. This is the sharpest
      language difference found since the port began, and it is worth stating exactly. A Beef
      struct's `.()` ALWAYS runs the constructor, so field initializers apply. C#'s `default`
      NEVER runs one: it zeroes the memory. ModelIndex declares `Row = -1` with an explicit
      parameterless constructor, so `default(ModelIndex)` has Row 0 and reads as VALID where the
      Beef's `ModelIndex()` is invalid. I wrote `default` at eleven places across the four model
      files, and ten of ModelTests' twelve cases failed at once: RowCount came back 0, because
      `RowCount(default)` asked for the rows under a VALID parent rather than the top level.
      THE SECOND HALF OF THE SAME MISTAKE was subtler and failed one case after the other ten were
      fixed: ModelDrop.Index had no initializer, where the Beef wrote `= .()`. A drop with no index
      means the end of the list; mine meant row 0, so a copied row landed in the wrong place. The
      field now says `= new ModelIndex()` and carries the reason.
      THE WHOLE MODULE WAS THEN AUDITED for the same error, since it is systematic rather than
      local. 28 structs declare an explicit parameterless constructor, which is the signal that
      `default` and `new T()` differ; of those, the ones with genuinely non-zero defaults include
      Transform2D (the IDENTITY matrix, so `default` would be all zeros), LayoutConstraints (Max is
      Unbounded), RangeValue (Max is 1), PopupPlacement (Shrink is true), LengthContext (16px
      roots), Easing, LaidOutBox (Color.White) and BorderShorthand. NOT ONE other site in
      Diligent.GUI or its tests pairs any of them with `default`, and no field of such a type is
      declared without an initializer. The error was confined to the five files written in this
      commit, and it is fixed.
      WHAT THE TESTS EARNED HERE. All ten of those failures were caught by the Beef's own
      assertions, written years before this port, on the first run of the suite. Nothing about the
      code looked wrong: it compiled clean, read naturally, and `default` is what a C# author would
      write. This is the clearest case so far for the rule that no code lands ahead of its tests.
      TWO MODEL CASES WERE ALREADY COVERED, as with EventsTests: ModelTests' eight Variant and
      ModelIndex cases are answered by VariantTests, which has fifteen where the Beef had six, and
      ModelIndexTests, which has two where it had one. So the file goes with twelve ported rather
      than twenty, and nothing in it is left behind.
      LISTMODEL'S SCRIPT SURFACE GOES BY THE NO-SCRIPTING DECISION, which is the whole of it: nine
      [Scriptable] sites (the type, the constructor, Add, Insert, Remove, Set, Get, Count and
      Clear) among the 605 that decision deletes engine-wide as they are met, and the RefCounted
      IScriptCounted base, ScriptCounted having left Core with ScriptableAttribute itself. NOTHING
      HERE IS PENDING: there is no Script module coming. I first wrote this up as a gap to be
      filled when one landed, which was wrong, and the user corrected it; the file's comment and
      this entry now say what the decision says. THE CLASS STAYS, because the decision removes the
      script surface and not the types that carried it: markup builds one by its tag through the
      GuiReflect table, which the ported case checks, and a view shows its Model like any other.
      WHAT THE COLLECTOR TOOK HERE: ListModel's RefCounted and IScriptCounted base, TableModel's
      per-cell Dispose and its DeleteRow, Variant.View in Cell, and StringListModel's two
      copy-before-free orderings. Variant.COPY STAYS in TableModel and is not ceremony: a cell may
      hold a ColorGradient, which is a class, so copying is what keeps two rows from sharing one
      gradient. One test that existed only because of views was kept anyway, a table cell set from
      its own value, because the behaviour it asserts is unchanged.
      MODELDROP IS A REF STRUCT, since its Ids is a borrowed span and C# allows a span field only
      there. That matches what the Beef said it was, a parameter object alive for the length of the
      ask, which is why it could borrow everything. If a widget ever needs to keep one past the
      call, that is the line to change.
      THE NO-SCRIPTING DECISION, EXECUTED INSIDE THE GUI, which should have happened when the
      module's file list was first counted rather than now. The decision table already says GUI
      loses its Script edge; what was still sitting in the unported list was the code itself.
      GuiScript.bf (383 lines, the GUI's script surface: GuiEvent and the node verbs that take a
      script's functions) and GuiFacade.bf (283, the `Gui` facade a host sets on a script runtime)
      are dropped, with ScriptVerbTests.bf (300) and TweenScriptTests.bf (136), both of which test
      script verbs through a fake delegate and the reference counting that went with the collector.
      Neither source could ever have compiled here: both open with `using Sedulous.Script`, and
      there is no such module in this tree.
      TWO DEAD C# SKELETONS WENT WITH THEM, GuiScript.cs and GuiFacade.cs, left by the layer 7
      declaration pass before this was noticed: GuiEvent, GuiScriptDetail, GuiFacade,
      GuiFacadeDetail and its KeyCapture, 25 lines declaring five types nothing referenced. The
      skeleton pass declared every type in the module by rule, which was right, and these are the
      ones the rule should not have reached.
      TWEEN STAYS, and so do its tests that are not about scripts. The decision takes its
      [Scriptable] sites and its script delegate, as it does everywhere, not the tweening.
      THE REMAINING COUNT IS 75 SOURCES AND 119 SUITES, down from 77 and 121: the second number
      that moved for a reason other than a translation.
      THE SWEEP THAT COUNT DESERVED, run before adding more work: no other whole file in the GUI
      is script-only. One source still imports Sedulous.Script, Tween.bf, and it stays, losing its
      [Scriptable] sites and its script delegate as everything does. Across the 119 suites the
      1,745 apparent script and reference-counting references are 1,737 ReleaseRef() and 8
      AddRef(), the node-lifetime idiom the collector removes rather than script surface, so those
      suites come over with their widgets. Only 5 are real script API, all TakeScriptWeak, in
      ElementTests; those assertions and Node.TakeScriptWeak itself go by the decision when those
      two files land. 75 and 119 is honest.
      MEDIAQUERY: 390 Beef lines for 572 C#, with 7 cases, 6 of them the Beef's. Four are
      MediaQueryTests' own and two are the EventsTests cases that were waiting on this file, so
      EventsTests.bf is down to five held cases and MediaQueryTests.bf to six, which need a
      StyleSheet, a CSSParser or a widget to resolve against.
      MEDIACONTEXT IS THE SECOND STRUCT THAT MUST BE MADE, NOT DEFAULTED, and the first one found
      by looking rather than by failing: Dpi is 96 and DarkScheme is true, so `default` describes a
      0 dpi light viewport no host has, and a prefers-color-scheme query would read the wrong way
      round. The seventh case is mine and pins exactly that, made against defaulted, so the trap
      the model layer fell into is now asserted somewhere rather than only written down.
      A LOCAL FUNCTION MAY NOT CAPTURE A SPAN. ParseResolution's two helpers closed over `text` in
      the Beef; C# refuses a captured parameter of ref-like type (CS9108), so each takes the span
      and both are `static`, which says nothing is captured at all. This is a near relative of the
      rule already recorded for delegates, and the first time it has bitten a local function.
      MY CANDIDATE CLASSIFIER WAS OPTIMISTIC TWICE, and both times reading the file corrected it.
      It scores a suite by the cycle TYPES it names, so it passed two MediaQueryTests cases that
      need StyleSheet and CSSParser, and earlier passed an EventsTests case needing
      KeyContextLayer. The list of types it checks is not the set of unported files, and keeping
      the two in step by hand does not work. What it is good for is ranking candidates; what
      settles them is reading the case, then the compiler. The same lesson the cycle graph taught,
      arriving again at the suite level.
      KEYMAP AND TEXTEDITINGKEYS: 1,022 Beef lines for 1,358 C#, with 10 cases, 9 of them the
      Beef's, 382 lines. Keymap is the largest file the member-level test has picked so far, and it
      passed clean: its only mention of Node is a comment, and the `node.A`, `node.Left` and
      `node.Kind` the member scan found are its OWN private PNode, the predicate parse tree. The
      first cycle graph counted this file too.
      TEXTEDITINGKEYS HAD NO SKELETON, and that was correct. The layer 7 pass walked the types each
      Beef file declares; this one declares none of its own beyond a detail struct, its surface
      being a free function and a constant in a static block. So it is the one GUI file written
      here from nothing rather than filled in.
      WHAT CAME WITH IT: 5 of KeymapTests' 17 cases and 4 of the 5 EventsTests cases still held, so
      EventsTests.bf is down to ONE, for ActionManager. The other 12 KeymapTests cases need its
      KeymapBed, a real scene of SceneRoot, UIWidget and Button.
      THE CLASSIFIER WAS OPTIMISTIC A THIRD TIME, and this is the last time I will note it as news
      rather than as the known property it now is: it passed 5 KeymapTests cases that reach a scene
      only through the KeymapBed fixture, naming none of the cycle types themselves. Scoring a case
      by the identifiers in its own body cannot see a fixture; the fix was to score against the
      FIXTURE NAME as well, which took the count from 10 to 5. Read the case.
      A PRIVATE NESTED ENUM CAME OUT TO NAMESPACE SCOPE. ContextPredicate.Op is used in the
      signatures of the class's own private methods, and CA1034 asks that nested types not be
      public while a private nested enum in those signatures reads worse than one beside the class.
      It is ContextPredicateOp, internal, and this is a shape worth watching for: the Beef nests
      freely where C# analysis pushes outward.
      THE TOKENS ARE RANGES, NOT VIEWS. The Beef's ContextPredicate held a List<StringView> into
      the text it was parsing and said so, valid only while Parse ran; here they are List<Range>
      and the text is passed down the parse functions. The same borrowing with nothing held.
      ANOTHER LOCAL FUNCTION HAD TO GO STATIC, Tokenize's two-character lookahead, which closed
      over the text span; and the ContextPredicate doc comment had to be demoted to plain comment
      lines, since `p && q` is not legal XML text. Both are already recorded rules, met again.
      THE KEY NAME TABLE'S TEST IS THE ONE I WROTE, and it asks something different from the other
      sized-array tests: Return is in the table TWICE on purpose, as "enter" and as "return", so
      the question is not that codes are unique but that NAMES are, that every name reads back, and
      that whichever spelling a binding uses, Return is shown and written one way. 58 names, two
      Returns.
      ACTION AND ACTIONS: 175 Beef lines for 182 C#, with 8 cases of mine, 247 lines. ActionManager
      (135 lines) did NOT come, and it is the clearest blocked file the member test has found: it
      reads Node's WasOutOfView and brackets BeginQuietInvalidation and EndQuietInvalidation around
      an action's update, three members of an unported file. So it waits on Node, and with it all
      six ActionTests cases and the one EventsTests action case, every one of which drives an
      ActionManager. EventsTests.bf therefore still holds its last case.
      THE WEAK HOLD SURVIVED THE COLLECTOR, and deciding that was the work in this file. The Beef's
      reason for WeakTarget was that an action whose target is gone must be "dropped rather than run
      on freed memory", which sounds exactly like something a GC retires. It is not: that is only
      half of what the hold does. The slot and generation in an element table answer whether the
      node is still IN THE GUI, which is a question about IDENTITY, and a live reference cannot
      answer it. An action kept past its GUI reads its target as gone, as it did before. What went
      is the AddRef and ReleaseRef on the table around it.
      WHICH IS ALSO WHY THIS FILE COULD PRECEDE NODE. Every use of ElementTable in Action.bf was
      either the type itself, which the skeleton declares, or an AddRef or ReleaseRef that the
      collector deletes. Nothing reached a member. The member-level test gives a sharper answer
      once the retired machinery is subtracted first, which is worth remembering for the files
      still to come: READ THE MEMBER ACCESSES THROUGH THE DECISIONS, not as the Beef wrote them.
      A BEEF `function` BECAME A NAMED DELEGATE. WeakTarget.Resolve was `function Node(WeakTarget)`,
      a raw pointer that cannot capture, chosen so the hold allocates nothing. WeakTargetResolver
      says the same thing and stays verifiable; a function pointer would have needed unsafe code
      for no benefit here, since the hold is made once per action.
      THREE OF THE BEEF'S ASSERTIONS HAD NO COUNTERPART, all reading RefCount: that the manager
      raises it to 2, that Clear drops it to 1, and that an action the manager alone holds sits at
      1. They asserted the ownership protocol the collector removed, so they are not ported and not
      replaced; the behaviour they guarded, an action outliving or not outliving its manager, is
      the collector's now.
      STYLEVALUE, which closes the partial recorded when Easing took its two splitters: 917 Beef
      lines for 1,312 C#, with 15 cases, 486 lines. THE PARTIAL IS CLOSED CORRECTLY: SplitTopLevel
      and SplitFunction are NOT re-ported; they live in ParseUtil, and every call site here indexes
      the value with the Range the lifted pair fills, where the Beef's filled a StringView list.
      ONLY FOUR OF THE 15 CASES ARE THE BEEF'S, and the reason is worth recording. Its own
      StyleValuesTests reaches these parsers through ParseStyleValue, which lives in
      StyleProperties.bf, or through BoxStyleTests, which builds a widget and a sheet; so of its 13
      cases, 4 came (three colour ones and the variables one), 4 are ALREADY covered here by
      LayoutStyleTests and MotionTests, and 5 wait on StyleProperties. Landing 917 lines of parser
      on four cases that touch one of its functions would not have been porting it, so the other
      11 are mine: angles in every unit, shadows in any token order, filters, text effect sizes
      riding as spread or blur, every transform function and its composition, the transform origin,
      stops settling to CSS positions, gradients' direction and shape, background layers, and side
      lists filling in the CSS way. All 15 passed on the first run.
      THREE COLOUR CASES WERE A REAL GAP, not a new file's tests: CSSValues.ParseColor landed long
      ago and its three Beef cases had never been ported, because the suite they sit in could not
      be reached then. Measuring before porting found them, and the same check found that four
      other cases were already answered more closely elsewhere. BOTH HALVES OF THAT ARE THE POINT:
      the question "which of this suite's cases are portable" has to be asked against what is
      ALREADY COVERED as well as against what is missing.
      THE `float[6]` BECAME AN INLINE ARRAY. TransformFunction.M was a Beef value array, so it sat
      in the struct; a C# `float[]` would have put a heap array in every transform function and
      made two of them share it on a copy. [InlineArray(6)] keeps it a value, which is what the
      Beef meant.
      A FOURTH, FIFTH AND SIXTH STRUCT THAT MUST BE MADE, NOT DEFAULTED, and this time they were
      caught by looking before writing rather than by failing: TransformFunction's M is the
      IDENTITY matrix, TransformOriginValue is 50% by 50%, and ShadowValue's colour is half-black.
      One of my cases asserts the first of those directly, made against defaulted, since a
      defaulted transform would compose to a zero matrix and collapse everything it touched.
      PARSESIDES IS GENERIC OVER A SPAN-TAKING DELEGATE, which took a named generic delegate:
      `SideParser<T>` where T is a struct. Func<ReadOnlySpan<char>, T?> is not expressible, a ref
      struct being no valid generic argument, and this is the third place that rule has shaped a
      signature.
      STYLEPROPERTIES: 708 Beef lines for 952 C#, with 5 cases, 4 of them the Beef's, which leaves
      StyleValuesTests.bf holding ONE, for StyleInterpolation. Of its 13 cases, 8 are now ported, 4
      were already answered by LayoutStyleTests and MotionTests, and that one waits.
      FINDSTYLEPROPERTY RETURNS A VALUE, NOT A POINTER. The Beef handed back a StylePropertySpec*
      into the static table so a caller could read its fields without copying; here it is a
      StylePropertySpec?, which copies four fields, two of them string references. The table is
      immutable, so nothing is lost but the aliasing, and the alternative was unsafe code in a path
      that runs once per declaration. The ported case reads it as a nullable, which is the only
      visible change.
      THE GENERIC OVER A VIEW COULD NOT COME. The Beef expanded a side list of raw text by calling
      `ParseSides<StringView>` with an identity parser, which C# cannot express twice over: a ref
      struct is no valid generic argument, and `StringView?` has no counterpart either. So the text
      case is its own function, StylePropertiesDetail.SideTexts, and StyleValues.ParseSides stays
      generic for the typed ones. This is the FOURTH place the ref-struct rule has shaped a
      signature, and the first where it split one function into two.
      A FIFTH SIZED-BY-HAND TABLE, 114 longhands, and its test asks more than the others have. The
      Beef's own case checks the count and four rows; mine adds that no two rows share a name, that
      no shorthand is also a longhand, and that EVERY SHORTHAND'S EXPANSION LANDS ON ROWS THE TABLE
      NAMES. That last one is the interesting half: a shorthand expanding onto a name the table
      does not carry would put a longhand into the cascade that nothing could ever apply, and
      neither the Beef's compiler nor its tests would have said so. All 22 shorthands expand onto
      real rows.
      THE LONGHAND LISTS NO LONGER OWN THEIR ITEMS, which the Beef said twice in its comments:
      ExpandStyleShorthand added `new StyleLonghand`s to a list the caller then had to delete, and
      ParseStyleValue handed background layers over to outValue.Layers. The collector takes both,
      and StyleValue.Set still copies each layer rather than the list, because the layers are
      classes and a shared one would be a live aliasing bug rather than an ownership one.
      STYLEINTERPOLATION, and STYLEVALUESTESTS.BF IS RETIRED: 353 Beef lines for 540 C#, with the
      last of that suite's 13 cases. The accounting over three commits: 9 ported, 4 already
      answered by LayoutStyleTests and MotionTests, 0 left. The first GUI SUITE to be fully
      accounted for rather than partly ported.
      A PROPERTY CANNOT BE AN `out` ARGUMENT, which is this file's one real friction. The Beef
      passed struct fields straight in as `out outValue.Length` and `out mixed.OffsetX`; the ported
      values carry properties, so eight of those read into a local and assign it back. Nothing
      changes but the names.
      ONE SHORT-CIRCUIT HAD TO GO. The origin case read `MixLength(X) && MixLength(Y)`, so a
      failing X left Y uncomputed, which C# refuses for an `out` local. Both are mixed now and the
      verdict is taken after; it makes no difference, since a false verdict replaces the whole
      value with the discrete one anyway. Worth recording because it is the first place the Beef's
      evaluation order could NOT be kept, and reasoning about why it did not matter was the work.
      LENGTHUNITCOUNT LIVES ON LENGTHVALUE here, not at namespace scope: an earlier commit had
      already moved the Beef's free constant onto the type, so this file calls it there. A small
      thing, but it is the kind of place where a port drifts if each file guesses.
      THE TWO PICTURE DRAWABLES: ImageDrawable (49 Beef lines for 62 C#) and SvgDrawable (132 for
      132), with 11 cases, 3 of them the Beef's. Its SvgDrawableTests has eleven cases that each
      reach MarkupFixtures, NodeFixtures, SceneFixtures or WidgetFixtures, so all eleven wait on
      the widget tree and the other eight here are mine.
      A ONE-PASS RANKING OF THE REMAINING 67 FILES was run first, by which unported types each one
      names, and it is worth recording that IT OVERSTATES COUPLING. Names like Kind, Source, Slot,
      Element and Image are nested types or fields in several files at once, so a file gets
      charged for naming a type it never touches: ImageDrawable was charged for `Image` when its
      Image is ImageData from the imaging module, and NodeBox for three such names while its only
      member access is on a VG stroke style. The ranking is a cheap first sort; the member test and
      then the compiler decide. That is the same lesson a third time, now at the whole-module
      level.
      THE OWNERSHIP FLAG WENT OUT OF SVGDRAWABLE. The Beef took its document either borrowed, from
      the resource provider, or owned, parsed from text, with an `owns` argument and a destructor
      that deleted the owned one; SVGDocument is a plain class with nothing native behind it, so
      the collector settles both cases and the flag had nothing left to say. FromText stays,
      because parsing is still a question.
      IMAGEDRAWABLE CARRIES ITS OWN TINT BESIDE THE BASE'S COLOUR, which the Beef's three cases
      never touch: Drawable has Color and Alpha, ImageDrawable adds Tint, and only Tint reaches
      what it draws. One of my cases pins which is which, because a widget reading the wrong one
      would be a quiet bug rather than a loud one.
      DEVICESCALE IS READ, NOT SET. The baker asks for a picture in DEVICE pixels, so the test that
      checks the scale is applied had to set the VG TRANSFORM rather than the context's scale: C#
      made it a read-only property derived from the transform, as the Beef computed it on demand.
      Worth noting because a test that wanted to set it would otherwise look like a missing setter.
      NODEBOX, AND THE DRAWING FOLDER IS EMPTY: 943 Beef lines for 1,350 C#, with all 15 of
      DrawingTests' cases, 726 lines. Sedulous.GUI/src/Drawing holds nothing now, the first
      DIRECTORY of the module to be finished.
      PUBLIC FIELDS, NOT PROPERTIES, and this file is where that had to be faced. A C# property
      returning a struct hands back a COPY, so `box.Skin.Image = img` and
      `box.TextEffects.OutlineWidth = 3` do not compile against properties, and both are what the
      Beef's own tests write. The data members of NodeBox and BorderImage are therefore public
      fields, as the Beef had them; CA1051 is already in the module's NoWarn, and in-place
      mutation of a nested value is part of this type's surface rather than an accident of it.
      Everywhere else in the port properties were right and the friction was absorbed with locals;
      here the callers decide.
      TWO MORE INLINE ARRAYS, for the same reason the transform matrix needed one: BorderLines is
      indexed by callers (`box.BorderLines[0] = Dashed`) and SideFloats carries a skin's slices and
      widths, and in both cases a `float[]` would have put a heap array inside a value type and had
      two copies share it. That is now four inline arrays in the port, each one a Beef value array.
      EVERY `delete path` WENT, which is most of what changed in the drawing itself: the Beef built
      each path through a PathBuilder, took a Path and deleted it after the draw. Path is a plain
      class here. The arithmetic is the Beef's line for line, which is why 943 lines of box
      drawing passed its 15 cases with one failure, and that failure was not arithmetic.
      THE ONE FAILURE WAS AN ENCODING, and the right answer was already written down. The Beef's
      case decodes base64 "+/+/" and reads back the bytes 0xFB, 0xFF and 0xBF, because its String
      IS a byte sequence. The ported ResourceProvider decodes to bytes and reads them as UTF-8, and
      its comment says why: a byte-per-character port would mangle every non-ASCII character in
      real markup. Those three bytes are not valid UTF-8, so they come back as one replacement
      character. Asserting on them would have been asserting the BEEF'S representation, so the
      ported case keeps what the case is for, that the two base64 alphabets agree, and adds what
      the Beef could not check: that a two-byte character survives both the percent and the base64
      path as ONE character. A test that had been "fixed" by expecting 0xFFFD would have hidden
      that.
      THE KNOT, MEASURED, and a staging plan for it. Everything left of the module is the widget
      tree and the four files at its centre, so before writing anything the knot was measured
      rather than guessed at, and it is far looser than its size says.
      THE SIZES: Node.bf 3,838, EventDispatcher.bf 3,702, StyleManager.bf 1,316, SceneRoot.bf 983,
      UINode.bf 498, UIWidget.bf 453, ActionManager.bf 135. That is 10,925 lines, which is not one
      commit.
      WHAT NODE ACTUALLY NEEDS FROM THE OTHERS IS SIX CALL SITES. A first grep said fifteen
      SceneRoot members, eleven EventDispatcher members and eight StyleManager members, and every
      one of those counts was wrong: it matched Node's OWN members of the same name, since Context,
      Id, Kind, Clear, Set, Slot, Count and Position all belong to both sides. Reading the sites
      gives: root.Context.Commands.NotifyChanged, manager.AddAction, dispatcher.FocusNode,
      dispatcher.RequestFocusAfterStyle, dispatcher.NotifySubtreeRemoved. The two `root.Transform`
      and `root.ConvertToNodeSpace` sites are NODE'S OWN members, reached by walking mParent to the
      top, and were nearly miscounted as SceneRoot's.
      WHY IT IS THAT LOOSE: Node declares ActionManager, GUIContext and EventDispatcher as VIRTUAL
      PROPERTIES that delegate to the parent and answer null at the top, which SceneRoot overrides.
      Node names the three types everywhere and calls into them almost nowhere. Its fields are
      primitives, Float2, Rect, Thickness, String, List<Node>, Observable, LengthValue and
      StyleSlotSet: all ported.
      WHAT STILL BLOCKS A ONE-COMMIT NODE: of the three dispatcher members, RequestFocusAfterStyle
      is one assignment, but NotifySubtreeRemoved reaches the popup stack, the hover path, the
      press path, the tip provider and the down node, so a "minimal" partial dispatcher would be
      most of a dispatcher. That is the real reason the knot stages rather than lands.
      ELEMENTTABLE IS THE FIRST STAGE OF NODE.BF: 72 Beef lines, with 5 cases of mine. It is the
      one type in that file that NAMES Node without reaching a member of it, so it came before the
      node. Its Close is kept though the collector took the reference counting, for the same reason
      Action's weak hold was kept: a handle into a GUI that has gone must read as GONE rather than
      resolve to a node still alive elsewhere, which is identity and not memory. A slot's
      generation starts at 1 so a zeroed reference never resolves, which makes Slot the seventh
      struct that must be made rather than defaulted; and Take writes a struct inside a List, which
      needed CollectionsMarshal.AsSpan, as TextRuns did.
      THE CASES WORK WITH THE NULL NODE, since no Node can be made yet, and that is not a gap: a
      slot does not hold its node for liveness, and what the table decides is whether a slot and
      generation still NAME what took them, which is answered without dereferencing anything.
      SORTINGPROXYMODEL: 166 Beef lines for 182 C#, with 7 of its 8 cases. The eighth wires a
      table view's header click to ToggleSort and waits on TableView. The model group is now
      complete: Model, ListModel, StringListModel, TableModel, TreeModel and the proxy.
      A DESTRUCTOR WENT, AND THE RETENTION TURNED ROUND. The Beef removed the proxy from its
      source's client list as it was destroyed, so the source never called into freed memory.
      Nothing dangles here, but the holding runs the other way: the SOURCE holds the proxy in its
      client list, so a proxy outlives its last view for as long as its source lives. Setting
      Source to null unhooks it, which is what the destructor amounted to. No IDisposable, since
      unhooking is already reachable and nothing else is held.
      AND ITS TEST WAS ADAPTED RATHER THAN COPIED, which is the part worth recording. The Beef's
      case scoped a proxy, let it die, then changed the source: without the destructor that would
      have reached freed memory. Ported literally the case would PASS WITHOUT TESTING ANYTHING,
      since nothing is destroyed. So it asserts the reachable equivalent instead: Source set to
      null resets the proxy's own views once, empties it, and the source's next change reaches its
      own client and not the proxy. A case that still passes for a reason that no longer exists is
      worse than no case, because it reads as cover.
      THE STABLE INSERTION SORT IS KEPT as the Beef wrote it rather than handed to List.Sort, which
      is NOT stable. Equal rows must keep their source order, and that is what makes a second sort
      on another column predictable.
      NODE'S NESTED VALUES, the second stage of Node.bf: ElementRef, UnstyledValues,
      TranslationArgument and StyleWriteScope, with 5 cases of mine. Everything else left in the
      module now depends on Node, which was measured first: every remaining small file is a widget
      over UIWidget or ButtonBase, and those wait on Node too. So the knot is the only way on, and
      it is being taken in stages rather than in one commit of 7,700 Beef lines.
      ZERO IS THE MEANINGFUL ANSWER for an ElementRef, which is why it is NOT an eighth
      made-rather-than-defaulted struct: a table hands out generations from 1, so a reference left
      zeroed names nothing, and that is exactly what a defaulted one should mean. The table's own
      Slot is the opposite case and must be made. Worth writing down together, because the two
      structs sit ten lines apart and the rule is reversed between them.
      IDISPOSABLE STAYS ON STYLEWRITESCOPE, where the Beef's destructors went everywhere else. Its
      Dispose restores the flag it FOUND rather than clearing it, so the scopes nest, and a
      collector cannot do that at the right moment. This is the distinction the port has been
      drawing all along: a Beef destructor that freed memory goes, one that restores state stays.
      A TEMPORARY SEAM, SAID OUT LOUD. A scope's effect is observable through the node's setters,
      since a pinned property is one a sheet then leaves alone, and not one of those setters has
      landed. Rather than land the scope untested, Node carries an internal IsStyleWriting for the
      suite to read, with a comment that it goes when the setters arrive and the suite can watch a
      property being pinned instead. The alternative was an untested type or a case that asserts
      nothing.
      THE TABLE'S CASES WERE STRENGTHENED, not churned. ElementTableTests was written against the
      null node, since Node.bf had not started; this stage makes Node instantiable, so the cases
      now assert IDENTITY where they could only assert null. The reused-slot case is the one that
      gained most: that a handle to the node which held a slot before does not resolve to the one
      holding it now can only be stated with two real nodes, and that is the case the generation
      exists for.
      DATAMODEL, AND ITS LIFT IS CLOSED: 283 Beef lines, with 6 cases, 5 of them the Beef's. The
      file was partly ported three commits into the GUI, when Variant's helpers were lifted into
      GuiValue to unblock other work; NodeOf and VariantsEqual stayed behind because they needed
      Node.ElementRef, which Node's second stage has now landed. So GuiValue takes those two,
      DataModel.bf is fully translated and goes, and the oldest open partial in the module is
      closed.
      MOST OF THE FILE'S COMMENT WENT WITH THE VARIANT. The Beef had to explain that a Variant is
      a bitwise value, so a copy shares an owned buffer; that text is COPIED into the model; that a
      read hands out a BORROWED VIEW; that a conversion returns one the caller disposes; and that a
      value wider than a pointer is a buffer whoever creates it disposes. None of it applies to an
      object reference: a string and a boxed value are immutable, so a read IS the value. Four
      paragraphs became one, and the class lost LetGoOf, Dispose, CopyVariant and an AddRef with it.
      TWO CASES WERE ADAPTED, AND BOTH WOULD OTHERWISE HAVE TESTED NOTHING. TheModelKeepsItsOwnCopy
      OfText made an owned String, gave it to the model, DISPOSED it and read the model again:
      there is nothing to dispose here, so what survives is the half that still means something,
      that text compares by value and setting the same text again is no change.
      ACopyOfAReadHoldsTheValueItself copied what Get returned because Get returned a view, and a
      wide value such as a Float4 would otherwise have been read through a pointer into storage the
      next Set overwrote; a read here IS the value, so the case asserts the behaviour it was
      protecting for the new reason: a value read before a Set still reads the same after it. This
      is the third time a Beef case has had to be adapted rather than copied because its mechanism
      retired, after the proxy's destructor and the data URL's bytes, and the rule is the same each
      time: a case that still passes for a reason that no longer exists reads as cover.
      TWO OF THE SEVEN WERE ALREADY COVERED, formatting and converting, by GuiValueTests, which has
      seven cases over those two functions where the Beef had two. The sixth case here is mine: a
      node value reading as no node once its node has gone, which the Beef tested only through a
      script handle and through bindings, and which the model's own half of is reachable now.
      NODE'S THIRD STAGE AND THE ACTION MANAGER: the parent link, the drawn frame and quiet
      invalidation, then ActionManager's 135 lines over them, with 11 cases of mine.
      A PRIVATE SETTER RATHER THAN A FIELD PLUS A SUPPRESSION. Two of the stage's three values have
      no writer yet: a parent is set by AddChild and RemoveChild, which wait on the stage that can
      tell a dispatcher a subtree is leaving, and the frame number is written by the draw pass. As
      the Beef's plain fields they were four build ERRORS here, CS0649 and IDE0044, and the analyzer
      was right that nothing assigned them. A property with a private setter is the C# shape for a
      value its own class writes, so it says what a field plus a pragma would have said, with no
      pragma to remember to remove. The Beef read mParent directly all over the class; the port
      reads Parent.
      A SECOND TEMPORARY SEAM, on the same terms as the first. What the quiet counter decides is
      read by the invalidation path, which has not landed, so nothing public can see that a bracket
      took effect; Node carries an internal QuietInvalidations for the suite, and it goes when that
      path arrives. The manager's quiet write is the behaviour that depends on it, and it is
      testable through it: an action that cannot bring an out-of-view target into view reads 1 from
      inside its own Update, and 0 once the tick is over.
      NO BEEF CASE REACHES THE MANAGER DIRECTLY. All seven of its references go through
      root.ActionManager, so they build a scene and come with SceneRoot; these 11 are mine, and
      ActionTests' own note, which said the manager was the one file of its group that could not
      come, was corrected in the same commit rather than left to read as still true.
      A CASE OF MINE WAS WRONG AND THE CODE WAS RIGHT, which is worth recording because it is the
      first time this way round in the module. The sub-millisecond case gave an action no target
      and expected a scaled tick; the scale is asked FOR A NODE, so an action with no target is
      never scaled and the full tick arrived. The Beef reads the same way. The fix gave the case a
      target and added the rule it uncovered as a case of its own: a pause meant to stop everything
      leaves a targetless action running, and the manager never even asks for the scale.
      THE CLUSTER CLOSES AND THE MODULE BUILDS, which is the first time Diligent.GUI has been
      green: 0 errors and 0 warnings at 53,804 C# lines, with TreatWarningsAsErrors on. What came
      in to close it, in dependency order as the compiler asked for it: ItemView whole (2,717 C#
      lines against the Beef's 2,237, in eight partials) with ItemRow and TemplateRowContent;
      TextEditBase in five partials and TextField; MarkupLoader with Inflate; AccessibilityImpl;
      Image, TreeView and TableView, which AccessibilityImpl demanded and which nothing else
      wanted yet; SceneRoot's frame, draw, scale and viewport; DebugOverlayImpl and
      Node.DrawLayoutOverlay; the resolved-style half of StyleSheet and the whole of StyleApplier
      in seven stages; Node's data bindings; and EventDispatcher's touch, gesture, pan, fling and
      pointer paths, which closed that file at 154 members.
      GUIREFLECT STAGE TWO WAS THE GATE, and it was far smaller than it looked. Node.GuiType is
      needed by four files at once (Bindings, MarkupLoader's style tier, StyleApplier and
      AccessibilityImpl), so nothing in the cluster could finish without it, and the count of
      [GuiProperty] sites across the module is 204. But the GENERATOR was already ported and had
      simply never been handed a type: annotating Node's 29 properties made it emit a 545-line
      table and that was the whole gate. The other 175 sites are per-widget work each widget
      brings with it. One member had to be hand-written, for a structural reason: the generator
      emits StaticGuiType for every reflected type but an OVERRIDE of GuiType only where a type
      has a reflected base to chain to, and Node is the root of that chain, so the virtual those
      overrides attach to is declared by hand, exactly as the Beef declares it at Node.bf:3813.
      TWO BUFFERS THE PORT DOES NOT KEEP, and they are the only divergences this stage added.
      Image.mPositionText and ItemView.mItemsText existed so that ObjectPositionName and ItemsText
      could return a StringView into a buffer the widget owned; a C# getter returns a string, so
      both build a local StringBuilder and return its contents, and the fields have no reason to
      exist. Nothing else reads either one. They are named here because the ledger's excision
      surfaced them as the last two members of two otherwise fully translated files, which is
      precisely what that pass is for.
      ONE PIECE OF REFERENCE COUNTING SURVIVES, and it survives because it is LOGIC rather than
      lifetime. CustomProperties is shared down the tree and copied on write: a sheet puts hundreds
      of tokens on :root and every element below inherits them, so copying that set per element
      would cost more than the whole cascade. The Beef made it a RefCounted and asked
      `RefCount > 1` to decide whether a write had to copy first. The collector removes the
      lifetime half, but the question "is anyone else looking at this set?" still has to be
      answered or a write would reach elements that never declared the property. So the count
      stays as a plain tally of sharers that frees nothing, named IsShared, Shared and Unshared
      for what it actually is. Every other AddRef and ReleaseRef in the module retired.
      A NULLABLE ANNOTATION THAT COULD NOT BE TRUE. TextEditModel.Filter was declared
      `InputFilter?` though its setter installs a fresh permissive filter for null, so the getter
      can never return one; every reader would have had to test for a case that cannot happen. C#
      cannot give a property a nullable setter and a non-nullable getter, so the property is
      InputFilter and null goes through a new SetFilter. SceneRoot.EventDispatcher was the same
      shape the other way: Node declares it nullable because a node reaches its dispatcher through
      its parent, but a ROOT owns one for its whole life, so the override narrows it.
      THE MODULE DELIBERATELY SHADOWS THREE NAMES, and each costs a qualification at its uses:
      Diligent.Core.Math beside System.Math (it carries the int and float overloads the Beef's
      bare Math.Min meant), Diligent.GUI.Image beside Diligent.Imaging.Image, and
      Diligent.GUI.Action, the animation action, beside System.Action. A file that needs System
      for Action, ArgumentNullException or ReadOnlySpan must qualify Math; and going the other way,
      writing System.ReadOnlySpan<char> to avoid a using does NOT bring in MemoryExtensions, so a
      span's Equals(string, StringComparison) silently binds to object.Equals instead.
      THE LEDGER WAS BROUGHT BACK INTO LINE, and this is a process note rather than a divergence.
      The rule is that a .bf goes in the same commit as its translation and a partial port keeps
      its file; across this stage that slipped, and 61 files claimed 39,187 unported lines while
      most of their members were done. Fifteen files are now retired whole and the ported members
      are excised from the 46 that remain, which stand at 12,333 lines: that is the honest figure
      for what is left. The excision found four faults in its own measurement before it was
      trusted, each of which would have corrupted the ledger one way or the other: a
      constructor-only file such as Panel.bf reported zero members and looked ported when its C#
      side was a five-line skeleton; a field whose type contains a space, as
      Dictionary<ItemId, uint32> does, was not matched at all; Beef's `delegate void() mFoo` field
      syntax parsed as the name `void`; and the naming conventions differ mechanically, mFoo to
      m_foo, cFoo to Foo, sFoo to s_foo OR Foo, so comparing raw names reported 1,714 members
      outstanding when the true figure was a third of that.
      A FILE THAT DOES NOT BUILD IS NOT PORTED, said here because the ledger pass tested it.
      StyleSelectorRule was written and its members excised from StyleSelector.bf before the file
      compiled; its own Parse and the StyleSelector it calls are unwritten. The file is parked and
      StyleSelector.bf restored to 627 lines rather than 457, because a ledger that claims as done
      something that does not compile is worse than one that is merely behind.
      SELECTOR MATCHING, 1,296 Beef lines into five C# files. StyleSelector.bf held six types and
      they split by what they are: the pseudo-class flags, the an+b pattern and the attribute test
      into StyleSelector.Values.cs; the specificity buckets, the pseudo-class names and the parsing
      and reading of a compound's parts into StyleSelector.Detail.cs; the compound itself into
      StyleSelectorRule.cs; the chain and its matching into StyleSelectorChain.cs; and the
      ancestor filter into AncestorFilter.cs.
      THE STATE PSEUDO-CLASSES ARE NODE'S STATE BITS, which the Beef already did and which is
      worth saying because it looks like a coincidence: `:hover` tests the same bit the node sets,
      so matching a state costs one mask and a new state cannot drift between two sets. The
      structural ones take the bits Node leaves free, 12 to 17 and 21, which is why their shifts
      look arbitrary and why both sets fit one uint32. That sharing is also why specificity counts
      the compound's pseudo-classes and its part's states SEPARATELY: summed together, a
      `::thumb:hover` that also asks `:hover` of the widget would be under-counted.
      THE FLAGS ARE REGROUPED, the one rename of the stage. The Beef's 25 free constants
      PseudoHover, PseudoFirstChild and the rest are members of a `Pseudo` static class here, so
      the call sites read Pseudo.Hover; cDynamicPseudoClasses is Pseudo.DynamicPseudoClasses. All
      25 were checked present under the new spelling before StyleSelector.bf was retired, because
      a rename is the one case where the ledger's own check cannot tell a port from a gap.
      A LOCAL FUNCTION MAY NOT CAPTURE A SPAN, which forced two helpers out of the method that
      used them: the compound parser's Enclosed and its Selectors take the fragment and the cursor
      as parameters where the Beef closed over them. Nothing about the parse changed; the state it
      reads is now passed rather than captured.
      SYSTEM'S Math.Max FOR A SPECIFICITY, not the engine's. Diligent.Core.Math carries int and
      float overloads and a specificity is a long, so the engine's would have narrowed it to float
      and lost the low bits of a selector with an id and several classes.
- [x] `Scene.Resource` (4,406 code, 3,346 tests; measured 5,630 code and 4,599 test lines).
      COMPLETE, 108 cases, the Beef's 108, in FOUR layers rather than the three first planned:
      the override machinery and the prefab resource came apart cleanly, and the resource brings
      the content database with it. The 5 integration cases are their own project, as the Beef's
      were, because they write files and reopen a database over them.
      Layer 1 was the SCENE STREAM (2,175 Beef code and 937 test lines; measured 2,605 code and
      1,007 test lines), 22 cases: whole scene serialization in one bidirectional pass, in both
      encodings, with the prefab delta records it writes and the passes that run after a read.
      Layer 2 is the PREFAB CORE (966 Beef code and 1,419 test lines; measured 1,168 code and
      1,525 test lines), 32 cases: capturing a subtree as a payload, spawning it with fresh or
      preassigned ids and a baseline per member, the two layers of a nested instance's
      customisation, respawning what a load parked, and the in memory snapshot entering play is
      built on. Layer 3 is the overrides, apply, rebuild, diff and the spawn system, with the
      prefab RESOURCE.
      Layer 3 is the OVERRIDE MACHINERY (943 Beef code and 914 test lines; measured 1,073 code
      and 839 test lines), 23 cases: asking what an instance has changed, which an inspector
      marks a field with and which saving asks too; applying an instance back to its prefab,
      under the members' source ids and without letting one instance's placement become template
      content; reverting one instance and carrying a template edit out to every instance of it,
      keeping what somebody deliberately changed; and the diff against a nested prefab's PURE
      template, which apply needs because a nested instance's baselines already have its owner's
      customisation folded in.
      Layer 4 is the PREFAB RESOURCE and the storage (787 Beef code and 1,211 test lines;
      measured 981 code and 1,377 test lines), 31 cases: a prefab loaded for spawning and the
      factory that reads its record, which transcodes a text source into the binary wire once as
      it loads when the host offers a composer and keeps it as text when a component has no
      manager here; the payload chain that refuses a prefab nesting itself; the scene and prefab
      save and load over a content instance; the module's registration; and the scene system a
      script's Spawn reaches.
      Ten divergences.
      `SceneStreamReader` keeps NO FIELDS but the encoding it detected. The Beef's owned the
      serializer and, for text, the parsed document behind it, because an XML serializer reads
      through the document and a caller that let it go would be reading freed nodes; here the
      serializer holds the document and the collector keeps both. The type stays rather than
      becoming a static call, because every caller wants both answers.
      PrefabEntityRefs REMAPS THROUGH A BOX, as Net.Replication's codec and PropertyAnimation's
      binder do. The Beef took the component's address out of the pool and added each field's
      offset to it, writing an EntityRef in place; a C# component has no address, so the walk
      reads and writes through `FieldInfo` and the box goes back through `SetComponentBoxed`. A
      nested VALUE level is stored into the level that holds it, innermost first, which is open
      question 6's write-back; a reference level and a list are shared, so they need nothing.
      Its list walk goes through `IList` rather than the Beef's `IReflectedList`, and a struct
      element is read, walked and written back for the same reason.
      The WARNING TEXT for an unknown component type lives in WarnOnce rather than at its two
      call sites. `GlobalLogger.Log` takes an interpolated string HANDLER, which has to be a
      literal where it is written, and the Beef passed the same sentence from both callers.
      A computed delta and a parked descriptor go into ONE LIST, in write order. The Beef kept
      two because the first were its to free and the second belonged to the scene; nothing here
      is freed by hand.
      The resolve tests bring a DATABASE they never read. The Beef built its manager as
      `ResourceManager(null)`, saying the pass only hands the manager through; the C# manager
      refuses a null database, since every other path through it reads one, so the tests build
      the smallest honest one: a scratch directory with nothing in it.
      A test fixture's settings block is a CLASS with fields, and the system's typed accessor is
      `Block`. The Beef held the block in a `Settings` field and handed out its address through
      `SettingsInstance`; the base's object valued member is itself `Settings`, and one type
      cannot hold both a field and an override of that name.
      A resolved PAYLOAD STREAM IS DISPOSED where the Beef deleted it. The Beef's
      `PrefabPayloadStream` told `PrefabPayloads` in its destructor that the spawn had finished
      with the prefab, which is how the open chain that refuses a prefab nesting itself is
      counted. C# has no deterministic destructor, so the spawn and the respawn pass dispose what
      the resolver handed them, in a `finally` where the Beef wrote `defer delete`, and the
      stream will implement IDisposable when it lands.
      `PrefabSpawn`'s private helpers take the concrete `Serializer` rather than the Beef's
      `ISerializer`: the reader hands one out, nothing else calls them, and the analyzer is right
      that an interface nobody needs there is an interface dispatch per field.
      `PrefabPayloadStream` IS IDISPOSABLE, which is the other half of the write up above. The
      Beef's destructor told `PrefabPayloads` that a spawn had finished with a prefab, which is
      how the open chain is counted; here every caller that the Beef wrote `defer delete` for
      disposes it instead, and a finalizer would be the wrong place because the count has to drop
      when the spawn ends rather than whenever a collection runs.
      `SceneStorage.SourceText` ANSWERS the text rather than filling a string the caller passed,
      as a `Result<string>`: the Beef's out-parameter string was a buffer it owned.
      `PrefabSpawnSystem.Spawn`'s rotation default is an OVERLOAD, not a parameter. The Beef
      defaulted it to the identity quaternion; a C# optional parameter takes a compile time
      constant and a struct is not one.
- [x] `Texture.Pipeline` (1,898 code, 1,761 tests; measured 1,626 code and 1,263 test lines, 1,947
      and 1,381 in C#), as `Diligent.Textures.Pipeline` under the segment rename. COMPLETE, 25
      cases, the Beef's 25. The texture's authoring side, and the largest pipeline module: the
      asset with its six profiles (each setting sampler, shape, usage and colour space together);
      the MIP CHAIN, which averages an sRGB image's colour in LINEAR space through per chain
      tables (a half black, half white checker averages to 188, not 128) and, for an alpha tested
      texture, weights colour by alpha, fills each clear texel from the level above, stops at four
      texels across and scales every level's alpha to keep level nought's coverage of the cutoff;
      the compression dispatch over the policy; the builder at version 7, with its image, DDS pass
      through (lossless when the format fits the usage and the file has the chain asked for),
      cubemap and embedded paths, and PlatformVariant so one source cooks BC for the desktop and
      ASTC for the mobile web; the render texture asset, which has no file at all; the importer,
      which presets by intent (an .hdr is an environment, a DDS names its own facts from its
      header alone, a face name with its five siblings beside it becomes ONE cube); and the usage
      inference over the texture packs' name tokens.
      THREE DIVERGENCES. `SourceUsage` is a using ALIAS where the Beef had a typealias, needed in
      every file that sees both this usage and the RHI's bind flags of the same name; the
      coverage histogram is a static method handed the span rather than the Beef's nested
      function, a span not being capturable; and `Imaging.Image` is written out in full wherever
      `Diligent.Image.DDS` or `.IO` is in scope, since those namespaces shadow the type.
      `[Scriptable]` on the render texture's format is gone with the script surface.
- [x] `Net.Replication` (1,707 code, 1,121 tests; measured 1,769 code and 1,117 test lines).
      COMPLETE, 21 cases, the Beef's 21. Server authoritative state replication: the full
      snapshot, the per peer delta against a baseline of what that peer was last sent, relevancy
      as SECURITY rather than bandwidth, and the interpolation buffer a client plays low rate
      updates back from.
      Six divergences.
      THE ADDRESSES BECOME BOXES, as PropertyAnimation's did and for the same reason: the Beef's
      codec read and wrote a component's storage directly at each field's offset, explicitly to
      keep its allocating Variant out of a per frame path. A C# component is a struct in a managed
      pool with no address, so the codec moves VALUES through `FieldInfo` and the caller stores
      the box back with `SetComponentBoxed`. The boxing this costs is exactly what open question
      6's generated accessors would remove, which is now the only thing left wanting from them.
      `FieldCodec.ReadValue` answers the decoded VALUE, or null for an unsupported type, where the
      Beef wrote into an address and answered a bool. That also gives for nothing what the Beef
      had to arrange with a hoisted scratch buffer: a field is set only once its read is known
      good, so an overflow cannot half write a live field.
      An interpolation sample is a BOXED COPY rather than a flat byte copy read back at offsets.
      `GetComponentBoxed` hands out a fresh box per call, which is what makes handing one to the
      timeline safe.
      `[Replicated]` drops `ReflectUser`: the Beef needed the mark to switch field reflection on
      for its containing type, and C# reflection is not opt in. What the player needs instead is
      for the fields to survive trimming, which an attribute cannot ask for on its user's behalf.
      `SampleInterpolation` is STATIC. It reads nothing of the model's own state, the buffer and
      the scene being handed in, and the analyzer is right that saying so beats implying a
      dependency that is not there.
      A registered spawn handler and relevance hook are no longer OWNED: the Beef deleted the
      delegate each replaced.
      The `Mood` test fixture's walk copies the component out rather than keeping a `Mood*` across
      it, a `ref` not being storable.
- [x] `Shaders.Pipeline` (1,076 code, 958 tests; measured 830 code and 752 test lines, 1,084 and
      977 in C#). COMPLETE, 23 cases, the Beef's 23. The custom shader's authoring side: the asset
      (one `.hlsl` holding both stages, each stage's entry point named), the CHECK, which is one
      definition of what a shader must satisfy and is shared by the cook, the editor's page and the
      MCP tools (the properties block expanded to its set-2 declarations with `#line` keeping the
      author's numbers, each stage's variant lattice read, a flag tested but undeclared refused,
      every variant compiled through DXC, and a surface shader assembled from the engine's
      templates into its forward, depth and pick programs); the builder at version 6, which refuses
      an engine shader's name and writes the expanded source, both lattices and the property table;
      the importer; and the three New Asset starters, lifted VERBATIM from the Beef.
      TWO DIVERGENCES. A diagnostic's `Format` RETURNS its text, where the Beef appended into a
      caller's String, and the check's expanded source is a string built once rather than a String
      written through.
      ITS SUITE TAKES A NON PARALLEL COLLECTION: the cook cases install a logger to read what the
      cook reported, and the global logger is process wide.
- [x] `Audio.Pipeline` (974 code, 1,005 tests; measured 848 code and 602 test lines, 1,007 and 720
      in C#). COMPLETE, 11 cases, the Beef's 11. The audio domain's authoring side: the clip, bus
      layout and sound cue assets; the clip cook, which passes the ORIGINAL container through
      untouched and re-encodes as a wave only when a destructive option asks (a downmix, a trimmed
      tail, a normalised peak), the numbers for both coming from AudioEdits so the import window's
      note and the cook agree; the mixer fold, which turns the flat authored fields into the wire's
      ordered effect chain and FAILS a parent cycle while an unknown parent only warns at apply;
      the cue's variant table, where an empty cue cooks to a valid empty product rather than
      poisoning a cook though its builder warns of it; and the importer, which probes before it stages and reads a wave's own
      sampler loop.
      No divergence beyond the port's own idioms: the lists reach the codec as spans of themselves,
      the trim shortens the sample list by RemoveRange where the Beef set its Count, and the
      importer's notes are composed with `string.Format` under the invariant culture, which is what
      makes "Cuts 0.49 s from the end" the same text on every machine. Now the audio plugin's
      Pipeline part (`Plugins/Audio/Audio.Pipeline`): `AudioPipelinePart` adds the three builders,
      the sound file importer and File > New's two creators as a tool loads the plugin, and
      registers the module's reflect catalog (the audio import options) in its Load, where
      `PipelineRegistration` registered it before.
- [x] `PropertyAnimation` (958 code, 739 tests; measured 1,291 code and 847 test lines).
      COMPLETE, 37 cases, the Beef's 37. A clip of property tracks, the dot joined path resolved
      against a reflected type, and the target sources that find what a track names on a scene.
      The first module to CONSUME the ported `Scene`, which it does unchanged.
      Four divergences.
      THE ADDRESSES BECOME OBJECTS, and this settles open question 6's write-back half (recorded
      there in full). The Beef walked raw `void*` offsets into a live component, pointer
      arithmetic for a value member and a pointer-follow for a reference one, reading and writing
      the leaf through a Variant over that address. A C# component has no address, so the instance
      is an object: a real one for a settings block, a BOX for a component, with the write storing
      each value-type level back up the chain and the caller storing the top box back through
      `SetComponentBoxed`.
      So the component path and the transform path become ONE SHAPE. The Beef already read,
      changed and wrote back for the transform, because `SetLocalTransform` is what marks the
      world matrix dirty; the component path now does the same, where it used to take an address
      out of the pool.
      `TrackTarget.Object` was a `void*` the source cast back and is simply the object, since it
      always was one; `Variant` has no counterpart at all, an `object` being what a reflected set
      takes.
      A registered source is no longer OWNED. The Beef deleted one on replacement, on withdrawal,
      and when it refused one for using a built in id; here a withdrawn source is dropped and a
      refused one is left to its caller.
      The test fixtures' settings block becomes a CLASS, as the scene port's own fixture did, and
      its profile copy copies values rather than taking the object, which a reference could
      otherwise let a later write reach back through.
- [x] `Geometry.Pipeline` (739 code, 841 tests; measured 630 code and 784 test lines, 812 and 854
      in C#). COMPLETE, 12 cases, the Beef's 12. The mesh's authoring side: the static and skinned
      assets, whose geometry ALWAYS travels in a binary sidecar (an imported scene once wrote a
      170 MB text envelope, and every project open parsed it to read three header fields); the
      storage that writes and checks envelope and sidecar together under the source type's own
      version scope; the cook time passes over meshoptimizer, a pure reorder plus dead vertex
      compaction and a generated halving chain; the two builders, which declare the sidecar as a
      source stream so a geometry only edit dirties the cook; and the primitive creators.
      TWO DIVERGENCES, both C# pointer handling. The reorder takes the vertex blob, the index
      buffer and the remap through `fixed` blocks over spans of the lists, where the Beef passed
      `.Ptr` directly, and the simplifier writes into an array that is then appended to the level's
      list, since a C# list cannot be resized to be written through.
      The suite compares a triangle as a `Float3[]` where the Beef used a `Float3[3]` fixed array,
      and a mismatched skinning stream is made by SETTING three binds rather than by resizing a
      list's count.
- [x] `Materials.Resource` (measured 630 code, 1052 tests; 764 and 1146 in C#). COMPLETE: the
      authored material record, the forward shader's contract, and the factory that builds a
      cooked source into a runtime material, resolving its shader and its texture slots and
      recording the dependency edges a reload travels. All 27 Beef cases are ported, as 28 xunit
      cases: the depth and pick program case was a Beef loop over two bools and is a `[Theory]`
      with one `[InlineData]` each, so it reports as two.
      Five divergences.
      A MATERIAL'S TEXTURE HOLD IS HANDED OVER rather than shared. Beef's `ResourceHold` was a
      `SharedObject`: the factory made one, handed the material a share and released its own, and
      the last share out called `Forget()` on the handle. C#'s has one owner, which is the
      material, and the handle WATCHES it weakly, so the material being collected is what gives
      the texture back. `AMaterialAndItsCopyHoldTheTextureTheyDrawWith` asserts the Beef's whole
      behaviour, the release once neither the material nor its copy draws with it included.
      THIS COST A FIX TO THE RESOURCE LAYER, which this module's test found: the hold was
      originally never given back at all, since nothing disposes a product, and the texture stayed
      pinned for the life of the manager. Open question 7 has the whole of it. The middle of that
      case is a method rather than a block, because a debug build keeps a local alive to the end
      of its method and the case could not otherwise observe its own subject.
      `MaterialFactory.ResolveShaderName` ANSWERS A RECORD. The Beef filled an out string and two
      `ref` parameters with the depth and pick names; a `private readonly record struct
      ShaderNames` carries the three out together, which is one return value instead of three
      bound-together outputs.
      `ForwardMaterialContract.IsComplete` takes an `out string missing` where the Beef took an
      optional caller owned `String` to append the first missing name to. There is no caller owned
      buffer to fill here, and an `out` is how C# answers "no, and here is why".
      `MaterialSource.MigrateWindLanes` reads and writes the uniform blob with
      `MemoryMarshal.Read`/`Write` where the Beef did pointer arithmetic into it, and truncates
      its parallel lists through a private `Truncate<T>` because C#'s `List<T>.Count` is not
      settable the way Beef's was.
      `MaterialEffectGroup.IsActive` is a METHOD here, taking the values span it reads the gate
      out of, so the Beef's `group.IsActive` over a material's own defaults is
      `group.IsActiveByDefault`. That was `Materials`' call, not this module's; it is noted
      because this module's tests are the first callers to meet it.
- [x] `Fonts.Pipeline` (533 code, 390 tests; measured 424 code and 413 test lines, 499 and 489 in
      C#). COMPLETE, 7 cases, the Beef's 7. The font's authoring side: the asset and its bake mode,
      the importer, and the builder at version 10, which bakes either a coverage RAMP (one entry
      per authored size, each with its own atlas) or ONE distance field atlas that scales, into the
      cooked record's flat parallel arrays plus the concatenated pixels and the font file itself.
      It installs HarfBuzz in its CONSTRUCTOR, not in Build, because the cook builds items on job
      workers and installing from each raced another worker's shaper lookup.
      TWO DIVERGENCES. The bake takes its font bytes as a SPAN of the list the read filled, where
      the Beef handed the list over and the font took ownership of it, and the appended pixels are
      copied byte by byte into the stream's list.
      `[Scriptable]` on the bake mode is gone with the script surface, and its script domain is the
      string `"pipeline"`, which is what TypeDomain takes here.
- [x] `Render.Api` (452 code, 0 tests; measured 676 code lines). COMPLETE, and no tests, as
      the Beef has none: it is a SEAM of interfaces and value types, naming only core, RHI and
      scene types so a tool can drive scene rendering or register an overlay without linking the
      renderer. The two tier overlay model lives here, with the per view and per window views an
      overlay draws through, the registry that keeps both sorted, and the debug view and post
      overrides an editor viewport renders with.
      Four divergences.
      THE OPTIONAL PARAMETERS THE BEEF DEFAULTED TO A CONSTRUCTED VALUE ARE NULLABLE. A C#
      optional parameter can only default a struct to `default`, and for three of these that is
      a different value: `TargetState`'s resource states come out Undefined rather than
      RenderTarget, `SceneSize`'s source rectangle shows a slice of no width rather than the
      whole image, and a handle's `default` reports itself invalid but is not EQUAL to Invalid.
      So null is what "not given" is said with and the implementation substitutes the
      constructed value; `ViewportRect` and `Rectangle` stay plain optionals, their zero being
      their default.
      The two per render overrides are NULLABLE VALUES rather than pointers, which is how the
      Beef let a caller leave them out.
      A view's scene key and a render's viewport key are OBJECTS where the Beef took `void*`: a
      C# scene or viewport has no address to hand out, and what the renderer wants of them is an
      identity, compared with ReferenceEquals.
      `OverlayRegistry` constrains its parameter to a reference type, so its identity compares
      are `ReferenceEquals` rather than the Beef's `===` on an interface.
- [x] `Heightfield.Pipeline` (368 code, 312 tests; measured 291 code and 282 test lines, 349 and
      334 in C#). COMPLETE, 7 cases, the Beef's 7. The heightfield's authoring side: the asset, the
      bilinear resample that fits an imported sixteen bit heightmap onto the grid, and the builder,
      which cooks the metadata object plus the heights and the holes streams. A file name means an
      imported heightmap; WITHOUT one the asset is authored in place and the sidecars are the
      truth, which is what a sculpt save writes, so an embedded asset declares both of them as
      source streams and a hole stroke re-cooks as surely as a sculpt. The size, the footprint and
      the height range are snapped defensively, since a hand edited asset must still cook a grid
      whose arithmetic is finite.
      TWO DIVERGENCES. The resample TAKES A SPAN of samples where the Beef took a `uint16*` with
      the dimensions beside it, and its clamped read is a STATIC local function handed that span: a
      ref-like parameter cannot be captured by a local function, which is the one thing the Beef's
      nested `Sample` did.
      The sidecar reads are two private methods rather than two blocks of `Build`, because each
      stream's lifetime is now a `finally` rather than a `defer`, and `IStream` is not
      `IDisposable`, so the dispose goes through an `as` cast.
- [x] `Animation.Pipeline` (320 code, 157 tests; measured 759 code and 232 test lines, 914 and 258
      in C#). COMPLETE, 3 cases, the Beef's 3. The animation domain's authoring side: the
      skeleton, clip and graph assets with their builders, the clip's baking root motion out of
      the pose and into its curve (resolving its root against the skeleton it names, read from the
      SOURCE database and declared as a read so a changed skeleton re-cooks the clip); the
      GraphDocument edit model, which loads the flat source into nested objects and stores it back
      around every snapshot, so the flat form is always what is saved and undone; the canvas
      layout, which rides on the ASSET so none of it reaches the runtime wire; and the New Asset
      creator with its seeded graph.
      ONE DIVERGENCE. DeleteState, RemoveLayer, RemoveParam and RemoveEntry drop what they remove
      instead of deleting it, which is the same property stated by the collector: the edit model
      owned its children in the Beef, and an index re-point is the whole of the operation here.
- [x] `Image.Pipeline` (204 code, 171 tests; measured 137 code and 131 test lines, 148 and 146 in
      C#). COMPLETE, 2 cases, the Beef's 2, as `Diligent.Imaging.Pipeline` under the `Image` to
      `Imaging` segment rename. The CPU image's authoring side: the asset with the colour space
      that says how to read its file, the builder that decodes the source into a header plus a
      pixel stream of its own (a decoded image being bulk by definition), and the importer, which
      claims the texture importer's extensions deliberately so the chooser can ask, and reads a
      radiance file as LINEAR.
      No divergence beyond the port's own idioms: the decoded bytes reach the loader as a span
      over the list rather than as a pointer and a count.
- [x] `VG.Pipeline` (196 code, 140 tests; measured 150 code and 128 test lines, 163 and 139 in
      C#). COMPLETE, 3 cases, the Beef's 3. The vector image's authoring side: the asset, which
      LINKS an `.svg` under Sources/ as a UI document or a script does; the builder, which loads
      the document on the way through so a file the renderer could not read fails the cook; the
      importer that stages a dropped file; and `ReadVectorImage`, what another cook (a UI theme's
      `@icon`) reads the SVG through, from the cooked product or, before the cook has run, the
      linked source.
      ONE DIVERGENCE. `ReadVectorImage` RETURNS the text as `Result<string>` where the Beef
      appended into a caller's `String`, which is what every other engine function that answers
      with text now does.
- [x] `Input.Pipeline` (180 code, 63 tests; measured 108 code and 37 test lines, 124 and 39 in
      C#). COMPLETE, 1 case, the Beef's 1. The input map's authoring side: the asset with the
      starter content a fresh map carries (one Gameplay set with Move, Look, Jump and Fire, their
      bindings left for the author), the builder that VALIDATES through the same check the
      editor's save uses before it cooks, and the New Asset creator.
      ONE DIVERGENCE. The cooked resource BORROWS the asset's map for the length of the write and
      is given its own back in a `finally`, where the Beef's `defer` restored it before the
      product's destructor ran. Copying the map would buy nothing, since the write only reads it.
- [x] `Runtime.Web` (97 code, 0 tests; measured 122 code and 118 test lines). The browser
      execution model: one frame per requestAnimationFrame, driven by the page. Sibling of
      `Runtime.Desktop` rather than a flag on it, because the loop is the thing that differs: a
      browser cannot own a blocking loop, since it has to return to the event loop to paint, to
      run timers, and to resolve the promises WebGPU is built on. 6 cases, none of them the
      Beef's, which had no suite.

      IT REFUSES BEFORE IT STARTS ANYTHING, which is the one divergence. The Beef started the
      application host and then checked the platform, so an off browser call there built a host
      and a graphics device before failing. Here the check comes first, so the refusal leaves
      nothing half started, and `PlatformNotSupportedException` carries the Beef's own message
      naming `DesktopRunner` as the fix. Two of the six cases exist for exactly that: one asks
      the application whether it was ever reached, which is the only way to see the difference,
      and one checks that a null argument is still reported as a null argument rather than as the
      wrong platform.

      WHAT THE SUITE CANNOT REACH is the loop, because the browser drives it: off browser there
      is nothing to drive, where `Runtime.Desktop`'s suite can count frames because its loop is
      its own. The loop is exercised by the WebTriangle sample.

      The two emscripten entry points live in `Shell.Web`'s `WebFrameLoop`, beside the shell's
      other twenty three imports, because that is where the header is bound; the POLICY of what a
      frame does is here. `Stopwatch.StartNew` for the Beef's `Stopwatch(true)`, and the host is
      disposed rather than deleted.

### Wave 8: 13 of 14 (58,892 code, 21,744 tests)

- [x] `Render` (27,224 code, 6,655 tests). DONE, ported in layers from the leaves up:
      141 Beef sources and 38 suites, too much for one pass, and the suites cut ACROSS the
      module (FrameArenaTests exercises ExtractedScene, SortKeyTests needs DrawItem), so a layer
      is the set of files whose own suites it can satisfy whole rather than the files that merely
      compile alone. Each layer lands with its complete suites and its Beef sources deleted;
      `Sedulous.Render` has not built since `Sedulous.RHI` went, eleven of its twelve
      dependencies being gone already, so a partial deletion costs nothing.
  - [x] the pure leaves: `SortMode`, `PassAffinity`, `CategoryInfo`, `RenderCategories`,
        `CategoryRegistry`, `PoseAssignment`, `PoseSelection`, `MeshLod`, `DebugFont`. 33 cases,
        the Beef's 33, over four suites.
        Four divergences.
        `CategoryInfo.Name` IS A STRING, not a borrowed view. The Beef held a `StringView` over a
        literal the registrant kept alive, and its own test scoped each generated name to the
        enclosing method to honour that; a C# string reference carries its own lifetime, so the
        registry no longer holds anything open on the caller's behalf.
        `DebugFont.FontData` IS STATIC READONLY, not a const: a C# const cannot be an array. It
        is never written after its initialiser, and the baker only reads it. The 95 glyph rows
        were lifted from the Beef mechanically and counted (760 bytes, 95 rows) rather than
        retyped.
        The font's constants are PascalCase (`CharWidth` for `cCharWidth`), under the house
        naming, so its suite names them that way too.
        `TryGetCharUV` takes a `char`, where the Beef took `char32`. The font covers printable
        ASCII only and the method refuses everything outside it, so the narrower type loses
        nothing and is what a C# caller already has.
        `MeshThresholds` returns `ReadOnlySpan<float>` over `CollectionsMarshal.AsSpan`, the same
        view over the list's own storage the Beef built from `List.Ptr`, sliced rather than
        copied.
  - [x] the GPU resource plumbing: `GpuBufferAlloc`, `GpuBufferPool`, `DynamicUniformRange`,
        `DynamicUniformRing`, `ViewUniformRing`, `GpuMesh`, `GpuMeshCache`, `BindGroupInputs`,
        `BindGroupCache`, `BindGroups`, `ViewSlots`. 26 cases, the Beef's 26, over three suites.
        `InstanceTable` and `GpuInstanceBuffer` wait for the extraction layer, their suite needing
        ExtractedScene and MeshRenderData; `MeshGpuData` waits for the push constant structs,
        MeshGpuLayoutTests pinning the whole module's GPU layout contract at once.
        Five divergences.
        THE BIND GROUP CACHE IS NOT GENERIC. The Beef took its slot count as a const generic
        parameter (`BindGroupCache<3>`, `BindGroupInputs<5>`), which C# has no equivalent of: a
        type parameter cannot size an inline array. So `BindGroupInputs` carries the count as a
        value beside storage for the largest the engine asks for (5; every instantiation across
        the tree is 1, 3 or 5), `Matches` compares it first, and `BindGroupCache` drops its
        parameter. Nothing is read past the count, so what is given up is the compile time
        separation between a three slot cache and a five slot one: a mismatch the Beef refused to
        compile is now a cache miss.
        `BindGroupInputs` also implements equality, which the Beef left to `Matches` alone; a C#
        struct used as a dictionary value wants it, and both sides answer through `Matches`.
        The pools and rings are DISPOSABLE where the Beef had destructors: they own device
        buffers, and a finalizer is the wrong place to reach back into a device. `RenderHarness`
        calls `Backend.Destroy()` on the way out, as MaterialSystemFixture does.
        `GpuMesh.BuildDepthStream` writes through `MemoryMarshal.Write` over a span of the list's
        own storage, where the Beef advanced a `uint8*` through it: no unsafe block, and it cannot
        run past the end.
        A MESH DIES WHEN IT IS COLLECTED, so the case for retiring a gone mesh's streams makes
        and drops it inside a `[MethodImpl(NoInlining)]` method of its own (a local would stay
        rooted in the calling frame) and then ASSERTS that the life token went dead before
        ticking. The whole case rests on the cache seeing a dead token, so a mesh that survived
        would have made it pass for the wrong reason. The Beef deleted the mesh outright.
        `Diligent.Core.Math` has only `float` and `int` overloads of `Max`, so the unsigned sites
        call `System.Math.Max` and those files do not import it, as the `Clamp` note records
        elsewhere.
        Both projects LINK the RHI's `Aliases.cs` and carry the `IDE0005` exemption, as
        VG.Renderer does and for the same reason.
  - [x] the extracted scene: `RenderData` with `EntityTag` and `RenderDataKind`,
        `MeshRenderData`, `SpriteRenderData`, `DrawItem`, `SortKeys`, `FrameArena`,
        `ExtractedScene`, and the value types the snapshot carries (`GpuLight`,
        `GpuLocalShadow`, `LocalShadowCaster`, `DecalInstance`, `ReflectionProbe`,
        `SkySnapshot` with `SkyMode`, `DirectionalShadow`, `SceneShadowSettings`,
        `ShadowCascades`, `AtlasTile`, `MaterialPropertyOverride`, `ProbeUpdateMode`,
        `RenderLimits`, `ShadowBiasDefaults`). 21 cases, the Beef's 21, over two suites.
        `DrawItemSorter` is ported ONLY as far as `RadixSortDrawItems`, which is what SortKeyTests
        covers; its mesh batch member key helpers (`MemberKey`, `MemberDepthBits`,
        `SortMemberKeys`, `SplitByWeight`) are covered by MeshSceneTests, which needs
        MeshRenderer, so the `.bf` stays until that layer takes the rest.
        Five divergences, and one finding.
        RENDER DATA IS NOT ARENA ALLOCATED. The Beef made every item in the snapshot's frame
        arena (`new:mArena T()`, through `FrameArena : ITypedAllocator`), so an item lived until
        the reset and was never freed individually. C# cannot place an object anywhere but the
        managed heap, so `ExtractedScene.Add<T>` is an ordinary `new` and the snapshot's own list
        is what keeps an item alive for the frame. Nothing is freed individually either way,
        which is the property the arena was there for. The arena KEEPS its other job, the raw byte
        copies behind `AddArray`, and loses its typed half: there is no C# allocator protocol to
        implement. This settles open question 4 for the C# side, whatever the Beef tree does.
        A BORROWED ARRAY IS `ReadOnlyMemory<T>`, not a pointer and a count. Two of
        MeshRenderData's four could not be pointers at all: `Material*` is a pointer to a managed
        reference, which C# has no way to express. So all four are memory, which borrows without
        copying and carries its own length, as the RHI's descriptors already do; the parallel
        count fields become computed properties over them. One effect worth noting: the Beef's
        skinned item test was `(BoneMatrices != null) && (BoneCount > 0)`, two facts that could
        disagree, and is now the one fact `BoneCount > 0`.
        `MaterialPropertyOverride.Name` is a string, not a borrowed `String` the owner frees.
        `ShadowCascades` holds its four fixed arrays as `[InlineArray]` structs, which is how C#
        keeps them in the struct rather than on the heap.
        THE STRIDE TRAP DOES NOT EXIST HERE. `AddArray` was measured by `strideof(T)` rather than
        `sizeof(T)` because the Beef's `sizeof` left a struct's tail padding out, and a copy
        measured by it dropped the last element's final bytes. C# has one size for a struct and
        it IS the stride, so the case that pinned it now pins the OUTCOME it protected instead:
        every element, the last included, keeps its trailing byte.
        FINDING: the four argument `SortKeys.BatchKey(mesh, material, submesh, count)` IS DEAD
        CODE in the Beef. Its comment claims a purpose (two instances of one mesh whose second
        slot differs must not fuse into one run) but a search of every `.bf` in the tree finds no
        caller: the only live call anywhere is the two argument form, in Render.Backend.Tests. It
        is dropped rather than ported, as `AppendCString` was in the FBX loader. The two argument
        form ports verbatim, pointers and all, since its own case feeds it two made up addresses
        and dereferences neither; a C# object has no stable address, so when that one real caller
        is ported it will want an identity based overload beside it.
  - [x] the shadow fitting and the overlays: `ShadowMath` and `SkyProjection`. 40 cases, the
        Beef's 40, over three suites, of which only ShadowMathTests needed new production code:
        LightRankingTests covers `ExtractedScene.RankLights` from the layer before, and
        OverlayRegistryTests exercises Render.Api's overlay registry, debug view and camera,
        which were ported with that module. They live in the RENDERER's suite because that is
        where the Beef keeps them; Render.Api still has no suite of its own, as its row says.
        Three divergences.
        `ComputeCascades` takes `AABB?` where the Beef took `AABB*`. The pointer was only ever a
        way to say "no receiver bounds", which is what null says here.
        `CasterShadowReachesView` walks `BoundingFrustum.PlaneCount` rather than asking the plane
        set for a length: Core holds the six planes as an `[InlineArray]`, which has an indexer
        but no `Length`.
        A NAN CHECK IS NAMED. The sky case ended `Test.Assert(moved.X == moved.X, "finite")`,
        relying on NaN not equalling itself; C# rejects a self comparison outright (CS1718), so it
        is `float.IsFinite`, which is the same question asked by name.
  - [x] the view and the renderer seam: `RenderView`, `RenderViewPool`, `ViewSettings`,
        `ViewPostConfig`, `RenderRecordContext`, `Renderer`, `RendererRegistry`, `ResolvedDraw`,
        `DrawEmitter`, `IblBinding`, `ClusterBinding`, `MultiMeshRenderData`, `TaaJitter`,
        `GpuCutoutPush`, `MeshSceneDepthPass`. 28 cases, the Beef's 28 of the 29 these two
        suites hold.
        THREE FILES LAND INCOMPLETE, each because MeshScene is not ported and each recorded in
        its own header. `Renderer` is missing UploadMeshScenes, ResolveMeshScene and
        ResolveMeshSceneDepth; `RenderView` is missing SetMeshScene and MeshSceneToDraw. All five
        are pass-throughs or virtual no-ops with no caller and no case in this layer, so they
        arrive with MeshScene rather than ahead of it, and both `.bf` files stay. RenderViewTests
        lands 17 of its 18 cases: TheFrameGatesCullingByItsSwitchAndTheViewsSetting drives the
        cull through a RenderFrame, so it waits for that, and its `.bf` stays too.
        `TaaJitter` was listed in the first layer's plan and never actually written; the compiler
        found it when its cases arrived here, which is where it belongs.
        Four divergences.
        A VIEW'S THREE OPAQUE SLOTS ARE OBJECTS. The Beef kept the per scene and per view debug
        draw lists and the scene key as `void*` to stay free of the debug module; a C# reference
        is just as opaque, nothing here reads one, and the holder casts it back. Its case handed
        in the addresses of three locals and now hands in three distinct objects, checked by
        identity. `ViewSettings.ViewportKey` goes the same way, as Render.Api's own already did.
        `RenderRecordContext` holds `ReadOnlyMemory<T>` for the lights and the mesh scene cascade
        bits, where the Beef held spans: a C# struct field cannot be a span, which is the same
        wall the RHI's descriptors met.
        `UploadLocalShadows` names its parameter `entries`, not the Beef's `shadows`: CA1716
        refuses a virtual member's parameter that collides with a reserved word in another .NET
        language, and the method's own documentation calls them entries.
        Both projects also link the render graph's `RGAliases.cs`, since `RGHandle` is a global
        using alias there as the RHI's handles are in theirs.
  - [x] the immediate mode debug drawing: `DebugDraw` with `DebugVertex`, `Debug2DCommand`,
        `Debug2DKind`, `Debug3DTextCommand` and `GridPlaneDesc`. 26 cases, the Beef's 26.
        Two divergences.
        `ScreenLineQuad` takes a `Span<Float2>` where the Beef took `ref Float2[4]`: a fixed size
        array is not a parameter type in C#, and a span says the same thing while accepting an
        array, a stack buffer or a slice. It checks the length rather than trusting it.
        The text methods take `ReadOnlySpan<char>` for the Beef's `StringView`, and a `string`
        converts to one implicitly, so every call site reads as it did.
        Nothing else moved: the packing (red in the LOW byte, against the colour's own order),
        the right aligned text encoding as -(margin + 1) and its resolve against the viewport,
        the shared character store both kinds of text index into, and the projective divide the
        frustum corners need all port as they stand.
  - [x] GPU picking: `PickSystem` with `PickRect`, `PickHit`, `PickResult` and
        `PickRecordDelegate`. 6 cases, the Beef's 6, covering the tag layout, the rect clamp,
        the projection crop, the readback decode and the whole request state machine on the Null
        device (declared, retired on the ring's round trip, taken once, expiry, cancel, and
        cancel of an in flight readback).
        Three divergences.
        The viewport key is an OBJECT, compared with ReferenceEquals, where the Beef keyed slots
        by `void*`: the same call already made for Render.Api's key, ViewSettings.ViewportKey
        and a view's debug slots.
        `DecodeTexels` takes a `ReadOnlySpan<byte>` rather than a `uint8*`, so the length is the
        caller's to state and the Beef's null check becomes an empty check; it reads each texel
        with MemoryMarshal instead of casting to `uint32*`. Its case passes `default` where the
        Beef passed null.
        A slot's buffer is freed through a local, since `IDevice.DestroyBuffer` takes a `ref`
        and C# cannot pass a field of a class by reference through one; the handle is written
        back after. `PickSystem` is disposable where the Beef had a destructor.
  - [x] the instance table: `MeshGpuData` (its six GPU layout structs), `GpuInstanceBuffer`,
        `InstanceTable` and `InstanceTableFrameStats`. 13 cases, the Beef's 13 of the 16 its
        suite holds; the other three drive a whole frame through a MeshRenderer and land with it.
        `MeshGpuData` ports WHOLE, so its `.bf` goes, but MeshGpuLayoutTests stays: that suite
        pins about twenty push constant and mirror types at once, so it needs the passes too.
        Four divergences.
        `Refresh` compares the matrix and the colour with `Equals` where the Beef did MemCmp
        through pointers: both carry structural equality here, which is the same comparison
        without the unsafe block. Its suite's own `Same` helper goes the same way.
        `MeshViewData.CascadeViewProj` is an `[InlineArray]`, as ShadowCascades' four are: a C#
        struct cannot hold a fixed array any other way, and the layout contract needs it inline.
        `GpuInstanceBuffer.StageRecords` cannot hand its records SPAN to a job, a ref struct not
        being allowed in a closure, so the pointer and length travel instead and the span is
        rebuilt inside. The staging ring is flushed in a `finally` where the Beef used `defer`.
        THE COPYING ENCODER IMPLEMENTS THE INTERFACE. The Beef derived from NullCommandEncoder
        and shadowed one method; the C# one is sealed, so the test encoder implements
        ICommandEncoder itself, every member but the buffer copy doing nothing. TransitionBuffer
        and TransitionTexture are the interface's own default implementations over Barrier, so a
        no-op Barrier covers them.
  - [x] the retained mesh scene: `MeshScene` with `MeshObjectHandle`, `MeshObjectDescription`,
        `MeshPose`, `MeshBatchView` and `MeshPlacement`, plus DrawItemSorter's four member key
        helpers (MemberKey, MemberDepthBits, SortMemberKeys, SplitByWeight), which completes that
        file, so its `.bf` goes too. 21 cases, the Beef's 21 of the 23 its suite holds; the other
        two drive a whole frame through a MeshRenderer and land with it.
        Five divergences.
        NOT DISPOSABLE, where the Beef had a destructor. All that destructor freed was the copied
        names of the kept material overrides; a C# string carries its own lifetime, so the copy is
        the array alone, FreeOverrides disappears and nothing has to be given back.
        A description's materials and overrides are `ReadOnlyMemory<T>` where the Beef held spans,
        as every other borrowed array in this port is, and a batch keeps its materials in an array
        of its own (made when the batch is) rather than the Beef's reused list, since that is what
        a batch view can carry.
        `MeshPose` holds its two palettes the same way, so an EMPTY palette stands where the Beef
        read a null `Float4x4*`.
        `SetTransforms` cannot hand its placements SPAN to a job, as GpuInstanceBuffer's staging
        cannot, so the pointer and length travel instead. Its parallel half writes each object's
        sphere, box, caster flag, record and changed mark through SPANS rather than the list
        indexer: that setter also bumps a version counter the whole list shares, which Beef's List
        had nothing of, and two jobs would race on it. Each job still writes its own slot alone.
        `MemberDepthBits` reads the depth's bits with SingleToUInt32Bits where the Beef cast a
        pointer: the same reinterpretation without the unsafe block.
        The two suites that bracket the global job system (this one and InstanceTableTests) now
        share an xunit COLLECTION, so they run one after another: that pool is one per process,
        and otherwise one class's Shutdown could take it from under the other's jobs.
        Renderer's three MeshScene methods and RenderView's two members still wait, their notes
        amended: MeshScene no longer blocks them, but the only cases that read them need
        MeshRenderer and RenderFrame.
  - [x] the mesh renderer: `MeshRenderer` (4,262 Beef lines, about 130 methods) in NINE
        PARTIALS, as AudioEngine went in eight: the frame contract and the rings, the instance
        table, the retained mesh scenes, the skinning pool, the instanced sets, the resolve, the
        pipelines, the material instances and the bind groups. With it `MultiMeshSet`, `GpuProbe`
        and `RenderFormats`, which it names, and the test fixture every frame suite is built on.
        14 cases: MultiMeshLifecycleTests WHOLE (9), and the last of MeshSceneTests (2) and
        InstanceTableTests (3), so both of those suites and their `.bf` files are complete.
        `Renderer` gains the three MeshScene methods and the Beef file for it goes.
        PipelineEntry stays BEHIND: nothing here names it (the passes and SpriteRenderer do), so
        it lands with them rather than ahead of its cases. MeshGpuLayoutTests still waits on the
        push constant types the passes bring.
        Eight divergences.
        THREE DICTIONARIES KEYED BY AN ADDRESS IN THE BEEF become keyed by the thing itself: the
        bone palettes and the per scene light uploads by their `ReadOnlyMemory<T>`, whose own
        equality is exactly the Beef's question (the same object, index and length), and the
        level of detail hysteresis by a (view, item) pair, since an identity hash would let two
        views share one entry. InstShareKey goes the same way, a (view, run head) tuple, and the
        Beef's FNV mixing of the two addresses disappears with it.
        An override instance is a STRUCT the dictionary takes back by copy, where the Beef held a
        pointer into the dictionary's own storage and wrote through it.
        `GroupMeshScene` hands its draws a DELEGATE TYPE of its own: a span is a ref struct, which
        C# allows as a delegate's parameter but not as a type argument, so no Action could carry
        the slots and objects. Its chunk jobs write through spans taken inside the job rather than
        through the lists' indexers, as MeshScene's own parallel half does.
        `EnsureMultiMeshSet` is four methods (the set, the offsets, the groups, the whole), the
        one Beef function having run past two hundred lines of nesting.
        The instance group of the table and of each retained mesh scene is made in ONE place:
        identical in the Beef bar the buffer, and the C# Describe being nullable would have given
        each copy its own null check.
        `MakeLayout` and `EnsureRingBindGroup` are DROPPED: neither has a caller in the Beef
        either, and an unused private member is a build error here.
        `EnsureRamp` checks that both offset layouts are one size with a debug assertion where
        the Beef asserted it at compile time, C# having no static assertion over a type's size.
        The fixture finds the shaders with `DataRoot.FindDataRoot` (the marker file) where the
        Beef walked up for the folder, and hands out a renderer already initialised, so a case
        that cannot be run returns as the Beef's early return did.
  - [x] the passes' GPU LAYOUT structs, which MeshGpuLayoutTests pins and nothing else here
        needs: `TonemapPush`, `FxaaPush`, `ExposurePush`, `DebugGeomPush` and
        `DebugScreenPush`, `GpuSpriteView`, `DebugBlitPush`, `ProbePrefilterPush`, `IblPush`,
        `SpriteInstance`, `DecalUniforms`, `SsrPush` and `SsrResolvePush`, and the four SSGI
        pushes. 11 cases, the suite WHOLE, so it and twelve `.bf` files go.
        Two divergences.
        `SsgiResolvePush.ViewToWorld` is an `[InlineArray]`, as the cascade matrices are: a C#
        struct cannot hold a fixed array any other way and the layout contract needs the three
        rows inline.
        A FIELD'S OFFSET is measured from the struct's own storage, as Diligent.Core.Tests
        does, where the Beef wrote `offsetof`: C# has no such operator, and what the cases are
        pinning is the managed layout, which is what a copy to the GPU writes. Every size and
        every offset came out the Beef's on the first run.
        Still behind: the remaining passes' own push and parameter blocks go with their passes,
        no case here naming them.
  - [x] the sprite renderer: `SpriteRenderer` and `SpritePipelineEntry`. 1 case, the suite
        WHOLE. It needs only the fixture and its own renderer, so it lands well before
        RenderFrame; the case drives twelve runs of one view through it and the sprite shader is
        really compiled, the draws being counted.
        Three divergences.
        DISPOSABLE where the Beef had a destructor, as every renderer in this port is.
        `EnsurePipeline` works through a SPAN of its cache rather than the list's indexer, which
        would copy the struct out and write the change back to a copy; the span is taken again
        after the pipeline is built, the list having possibly grown.
        Shutdown destroys each texture group through a COPY of its handle where the Beef
        destroyed through the iterator's ref: the dictionary is cleared straight after.
        Both ShaderStage enums are in scope (the RHI's and the shader system's), so each use is
        qualified, as PipelineStateCache already does. PipelineEntry stays behind still: the
        sprite cache has its own entry type, and the passes are PipelineEntry's callers.
  - [x] the IMAGE BASED LIGHTING system, `IBLSystem` and its per scene `IblContext`. 3 cases,
        the suite WHOLE. It needs only the fixture and itself, so it lands before RenderFrame;
        the cases really compile the nine environment shaders and count the prefilter passes a
        frame declares, which is how the bake-once behaviour is pinned.
        Four divergences.
        DISPOSABLE where the Beef had a destructor, as everything owning device resources in
        this port is.
        `ShBytes` and `MaxLod` are STATIC where the Beef had them on the instance: neither
        reads a field, and an instance member that could be static is a build error here.
        The context's two per level arrays are `[InlineArray]` structs, as the Beef's
        `T[cEnvMips]` fixed arrays were; a handle zeroed as an element is invalid, which is the
        Beef's `.Invalid` default, and an element is still passed by `ref` to the destroys.
        The two programmatic sources copy through a SPAN of exactly the floats or bytes wanted
        where the Beef memcpied a byte count: the copy is then bounds checked at both ends.
        The graph type is written `Diligent.RenderGraph.RenderGraph`, as PickSystem and
        PickingTests already write it: inside `Diligent.Render` the bare name finds the
        namespace rather than the class.
        The suite's steady state case disposes each of its thirty two frame graphs as its
        iteration ends, where the Beef's `scope::` held them all to the end of the method:
        none is compiled, so nothing turns on it.
  - [x] the REFLECTION PROBES: `ReflectionProbeSystem` with `ProbeCapture`,
        `ProbeCaptureTask` and `ProbeRange`. 5 cases, the suite WHOLE, and the last of the
        three systems that need only the fixture, so the passes and RenderFrame are all that
        is left of the module. The cases compile the blit and convolution shaders for real
        and pin the slot reuse: a probe keeps its slice across frames by key, a slot comes
        back when its probe is gone, and a resolution change remakes both arrays and
        recaptures every probe once.
        Five divergences.
        DISPOSABLE where the Beef had a destructor; the constructor rejects a null device, so
        the tear down needs no guard against one where the Beef checked.
        The SIX fixed arrays are `[InlineArray]` structs, as MultiMeshSet's are: a C# class
        field holds a fixed array no other way, and six heap arrays per system would be six
        allocations where the Beef had none.
        `Assign` takes a `ReadOnlySpan`, this port's shape for a borrowed array, where the
        Beef took a `Span`: it reads the probes and writes none of them.
        `TransformSignature`'s mixin is a LOCAL FUNCTION, which closes over the running hash
        by reference as the mixin did, and the FNV multiply is explicitly `unchecked`, as
        every other FNV site in this port writes it.
        The convolution pass takes a COPY of its face index per iteration: a C# lambda
        captures the loop variable itself, which by execute time holds six, where the Beef's
        closure copied the value for itself.
  - [x] the four suites that need NO RenderFrame, found by checking the remaining ones case by
        case: WindTests (10), MotionTests (1), TransparentPassTests (1) and FrameBytesTests
        (1). 13 cases and NO production code at all: every member they name (the mesh
        renderer's pipeline and depth-like choices, the effect gates, the cut-out threshold,
        the snapshot's clock, the frame byte counters) landed with the mesh renderer in layer
        10. They waited only because the module's queue was walked from the leaves up.
        Two divergences.
        The collection `GlobalJobs` is now `SharedGlobals`, "the process wide render state",
        and MultiMeshLifecycleTests joins it with FrameBytesTests. The global profiler is one
        per process and a frame's record takes the LAST value set for a counter, so a renderer
        finishing a frame in a class running beside the armed one would publish its own bytes
        over the counters under test. The Beef's runner was single threaded and had neither
        hazard; this is the same answer the job system already needed.
        The materials, meshes and effect tables these cases make are left to the GC where the
        Beef deleted each: none of Material, StaticMesh or ShaderEffect is disposable here.
        Still behind, and all that is left of the module: ReplaceInFlightTests (5 cases), which
        needs ShadowSystem and SkyPass but not RenderFrame; then RenderFrameTests (17),
        RenderPostChainTests (8), RenderShadowCompositionTests (7), DepthPrepassParityTests
  - [x] the SHADOW MAPS and the SKY: `ShadowSystem`, `SkyPass` and `SkyUniform`, which are
        between them all ReplaceInFlightTests needs. 5 cases, the suite WHOLE, and the last
        one that needs no RenderFrame. Three of the five cases were already covered by code
        in hand (the uniform ring, the bind group cache, the groups of destroyed views); the
        other two are what brought these two files forward. The sky case really compiles the
        sky shader, runs three frames of two views at different sample counts through a real
        graph, and counts both the pipeline binds and the RHI's own stale use log.
        Five divergences.
        DISPOSABLE where each had a destructor, as everything owning device resources is.
        `ShadowSystem.Format`, `CascadeCount`, `AtlasTileCapacity` and `Initialize` are
        STATIC: none reads a field, and an instance member that could be static is a build
        error here. Initialize does nothing in the Beef either, the textures appearing on
        first use, so a caller writes `ShadowSystem.Initialize()`.
        The twelve per slot arrays are `[InlineArray]` structs, as the Beef's
        `T[cMaxFramesInFlight]` fixed arrays were.
        The create failure paths destroy through the handles they were given where the Beef
        copied each into a `doomed` local first: its `let` bindings were immutable and a
        destroy takes a `ref`.
        The sky's uniform is written by assigning THROUGH A TYPED POINTER where the Beef
        memcpied a byte count, and the pass's pipeline cache is iterated and destroyed
        through a span of its list: a foreach over a List hands out no ref.
  - [x] RENDERFRAME and the fourteen remaining passes, which land together because none of
        the passes has a suite of its own: `ForwardPass`, `ClusterSystem`, `AoPass`,
        `DecalPass`, `SkyPass` (earlier), `SsrPass`, `SsgiPass`, `BloomPass`, `ExposurePass`,
        `TonemapPass`, `TaaPass`, `FxaaPass`, `MsaaResolvePass`, `DebugDrawPass`,
        `DebugBlitPass`, and the twenty five leaf types beside them. 37 cases over six
        suites, all WHOLE: RenderFrameTests (17), RenderPostChainTests (8),
        RenderShadowCompositionTests (7), DepthPrepassParityTests (3), ShadowClampTests (1)
        and RenderViewTests' deferred culling case. The module is DONE.
        RenderFrame itself is in FIVE PARTIALS, as the mesh renderer is: the state and
        configuration, the depth and shadow recording bodies, the per scene shadow
        composition, the frame composition with the atlas and the probe capture, and the per
        view chain.
        Seven divergences.
        DISPOSABLE throughout where each had a destructor.
        `RenderView` gained SetMeshScene and MeshSceneToDraw, held back since layer 9 for
        want of a case: the forward pass is the first caller, reading the retained meshes a
        view draws in batches so it leaves their items out.
        `ExtractedScene` gained `LightsMemory`. The record context holds the lights as
        `ReadOnlyMemory` because the mesh renderer's upload cache keys on their IDENTITY,
        this port's answer to the Beef keying on the list's backing pointer; C# can make no
        memory over a List, so the scene keeps an array it refills when they change. Each
        scene owns its own, which is what tells two scenes' lights apart within a frame.
        `SortKeys` gained the two IDENTITY overloads of BatchKey its own note predicted: the
        runtime's identity hash stands in for the address the Beef shifted, and the submesh
        aware form (unported until now, having had no caller) came with them.
        The cascade masks live in REUSABLE ARRAYS, the record context holding them as memory
        too, so a steady frame allocates none where a per pass copy would allocate four times
        a view a frame.
        `AddView` takes its three opaque handles as OBJECTS where the Beef took `void*`, and
        the view debug draw casts them with `as`: a wrong one answers null rather than
        reading another type's bytes.
        Three `stackalloc`s sit OUTSIDE their loops (the cascade slices and margins, the
        debug quad's corners): a Beef stack array in a loop body reuses one slot, where a C#
        stackalloc allocates again each turn, which the analyser rejects outright.
- [x] `GUI.Toolkit` (15,299 code, 7,378 tests; measured 17,186 code and 8,359 test lines).
      COMPLETE, 183 cases, the Beef's 183, as 21,899 code and 9,559 test lines. The editor
      widgets whole: the toolkit SHEET, and the tool button, tool bar and status bar over it; the
      PROPERTY SOURCE seam with the in-memory bag behind it; the EDITORS, one per kind and hint
      (bool, number, slider, string, enum, flags, a Float2/3/4's fields, a colour with its popup,
      an HDR colour's colour and its stops, and a list); the PROPERTY GRID itself, a source's
      paths as rows with categories, groups, a filter, a split handle, its context menu and every
      edit going back through the source; the TIME AXIS the timeline views share, the CURVE source
      and view, the GRADIENT view, the DOPESHEET, and the curve and gradient property editors; the
      GRAPH source and the graph VIEW, 2,852 Beef lines of it in four halves (its parts, its
      layout, its input and its drawing) with the node picker beside it; the BREADCRUMB BAR; and
      the REFLECTED SOURCE, 2,528 Beef lines reading a `[GuiReflect]` type's generated table as
      rows, in three halves (its rows, its values, and the source itself).
      A POINTER INTO A LIST BECAME A LIST AND AN INDEX. The Beef's `PropertyBag.Slot` handed back
      a `Variant*` into one of its lists, which C# cannot do for a List, so a Slot here is the
      list and the index: reading and writing go through it exactly where the Beef dereferenced.
      It is the one place in the module where the shape of a private helper changed.
      THREE NAMES CHANGED, each because C# keeps the word or hides the member.
      `IPropertyReferenceShape.Is` is `IsReference`; `IGraphSource.Relink`'s `to` parameter is
      `moved`; and `GraphNodePicker`'s `cWidth` is `PickerWidth`, because a `Width` of its own
      would hide `Node.Width`. A fourth name went away: `PropertyGridDetail.ReadValue` existed in
      the Beef only to reach the free `ReadPropertyValue` past the grid's own member of that name,
      and the free function is `Toolkit.ReadPropertyValue` here, which no member hides.
      `CurveHitKind` stands beside `CurveHit` rather than inside it: C# cannot name a nested enum
      before the struct is complete.
      `ItemView.CreateContent` NOW RETURNS `Node?`, which is a change in GUI, not here. The grid's
      rows come from its factory alone, so it has no default content to make, and the pool already
      assigned the result to a `Node?`. The alternative was a row carrying a content node the grid
      would throw away at once.
      TIME AXIS COUNTS NO REFERENCES. It was `RefCounted` in the Beef and each view took a
      reference of its own; here it is an ordinary object the views join and leave, and whoever
      made it keeps it alive.
      A STRING PROPERTY GOES THROUGH ITS SETTER. The Beef's reflected source wrote text into the
      `String` object a property already held, because a setter would have taken the variant's own
      instance; a C# string is immutable, so the text is written like any other value.
      ONE CHECK IS LEFT OUT, and it is the only one in the suite. The Beef's breadcrumb bar kept
      its segments while the path field's own context menu was open, by asking the field for it;
      the GUI's text editing has no context menu ported yet (`TextEditBase` says so), so focus
      leaving the field always ends the edit. The check comes back with that menu.
      THE SUITE RUNS SEQUENTIALLY, as the GUI's own does: `ElementTypes` is process-wide and every
      markup case registers the GUI's and the toolkit's elements before inflating one, so
      `AssemblyInfo.cs` sets `CollectionPerAssembly`. A race found this, not a reading: the status
      bar's markup case passed alone and failed once the time axis suite ran beside it.
      THE TABLE GENERATOR IS ATTACHED TO THE TEST PROJECT TOO, as it is to `GUI.Tests`, because an
      analyzer reference does not travel along a project reference and the reflected source's suite
      declares `[GuiReflect]` types of its own. Its `TestReferenceShape` takes a BOX where the Beef
      took a `void*`: one cast served both `TestRef<T>` instantiations there because they are laid
      out alike, and a C# box is typed, so it unboxes each in turn.
- [x] `GUI.Code` (5,816 code, 2,235 tests; measured 6,617 code and 2,222 test lines). COMPLETE,
      77 cases, the Beef's 77, as 8,934 code and 2,756 test lines. The code editor whole: a
      DOCUMENT of lines each with its hash, positions on characters' boundaries, anchors carried
      through every edit by their bias, and undo as transactions of edits with the selections
      before and after, typing merged within 300 ms on a clock its host advances; a LANGUAGE as a
      value its owners supply or read from XML (contexts of rules, words, pairs, long brackets,
      what indents and what outdents, how it folds), with the line-at-a-time tokenizer whose state
      carries a comment or a long bracket on; the default SHEET over the theme's tokens; the FIND
      BAR; the language SERVICE seam and the fuzzy-matched completion list; and the EDITOR itself,
      4,150 Beef lines of it: lines shaped and kept, several carets, the keymap's text commands at
      each, auto-closed pairs, comments toggled, lines moved and duplicated, occurrences, folding
      by brackets or indentation or regions or the host's ranges, soft wrap, whitespace by VS
      Code's choices, the gutter's numbers, markers and chevrons, diagnostics with their waves and
      tooltips, and a context menu that shows each command's keys.
      SEVENTH OF THIS RUN, and the biggest single file the port has met. Six divergences.
      COLUMNS ARE UTF-16 CODE UNITS, not the Beef's UTF-8 bytes. Fonts settled that for the whole
      GUI and TextSegmentation already walks surrogate pairs where the Beef walked continuation
      bytes; the document, the tokenizer and the editor follow it, `IsNameByte` is `IsNameChar`,
      and `ByteColumn` is `ColumnOfShown`. The one case that MEASURED the encoding, the Beef's `é`
      as two bytes, is written with an emoji here, two UTF-16 code units, which asks the same
      question of the same boundaries.
      `FOLDRANGES` IS A READ-ONLY LIST WITH `SetFoldRanges` BESIDE IT, where the Beef had a single
      property whose getter and setter were both `Span`; C# cannot write that.
      THE EDIT AND MOVE CALLBACKS ARE NAMED DELEGATES (`EditAt`, `MoveAt`), and the Beef's comment
      about passing the selection `in` to work around its own codegen went with them: C# needs no
      such care and takes it by value.
      The free functions and constants are the `Coding` static class (`CodeTokenName`,
      `CodeFuzzyMatch`, `CodeSheetCSS`, `BindCodeEditorKeys`, `RegisterCodeElements`, the command
      names), and the test namespace is `Diligent.GUI.CodeTests`, as Docking's is `DockingTests`.
      The language suite's shared builders (`CLike`, `Runs`, `CheckRuns`) live in a
      `LanguageFixtures` class rather than on the test class, because xUnit refuses a public
      method there that is not a case; the unit suite calls them as the Beef did.
      Every case passed on its first run. The five SANDBOX DEFINITIONS (AngelScript, Luau, HLSL,
      XML, CSS) and the dialogue plugin's read from `Data/Editor/Code` and tokenize to the Beef's
      exact expected runs, which checks the tokenizer, the optional-field reader and the XML
      backend together.
- [x] `Profiler.GUI` (3,708 code, 1,033 tests; measured 3,799 code and 1,083 test lines).
      COMPLETE, 27 cases, the Beef's 27 (one since, the kept frame totals), as 4,985 code and
      1,259 test lines, ported as `Diligent.Profiling.GUI` (decision 19 again: the child keeps the
      parent's name, as `Profiler.Capture` did). The profiler's views: the FOCUS a page holds once (the source, the
      frames chosen, the name chosen, the span marked) with the questions its views ask of the
      frames; the WIDGET base they share (the focus joined while set, a name's hue of eight so a
      scope keeps its colour across frames and lanes); the FRAME STRIP and the counters' plots on
      one frame axis, with the columns that share a pixel showing the longest frame in them; the
      TIMELINE, a lane per thread and the GPU's with their scopes by depth, the narrow ones gathered
      into hatched blocks that keep their count; the SCOPE TABLE, the call tree of the frames chosen
      or a flat list sorted by any heading, cut to a marked span; the SCOPE DETAIL, the name chosen
      apart with its callers, its children and its calls' spread; the in-game OVERLAY, one
      translucent panel in a corner that takes no pointer; and the views' SHEET over the theme's
      tokens.
      THE REFCOUNTED SHARED STATE IS ORDINARY. `ProfileFocus` and `FrameAxis` were both `RefCounted`
      and each view took a reference of its own; here they are objects the views join and leave, as
      the toolkit's `TimeAxis` is, and whoever made them keeps them alive. Nothing else about the
      sharing changed: a view still leaves when its focus or axis is replaced.
      TWO CONSTANTS WERE RENAMED, for the reason `GraphNodePicker.PickerWidth` was: the overlay's
      `cPadding` and `cMargin` are `PanelPadding` and `PanelMargin`, because `Padding` and `Margin`
      of its own would hide `Node`'s. Its `cPanelWidth` keeps its name, which hides nothing. The
      Beef's `static { }` block is `ProfilerViews` (the sheet and the element registration), not
      `Profiling`, which is the namespace the store lives in; and `ScopeDetail.Summary.Bins` is
      `BinCounts`, since `Bins` is the count of them on the view.
      THE TEXT IS RETURNED, NOT APPENDED. `DescribeFrame`, `CellText`, `RangeText` and the
      overlay's stat lines took a `String` the caller owned and appended to it; each hands its text
      back here, as the port does throughout, and the timeline's `mTip` field went with that change.
      A LIST ELEMENT IS READ, ADDED INTO AND WRITTEN BACK in the scope table's flat rows, where the
      Beef took the address of the element with `&mRows[found]`.
      The suite needs no `CollectionPerAssembly`: no case here registers an element type, so the
      five suites run beside each other as xunit's default has them.
- [x] `Sequence` (measured 1,279 code, 944 tests; 1,744 and 1,070 in C#). COMPLETE, 29 cases,
      the Beef's 29 (three came upstream with the kept track: a track whose kind is not loaded
      is read as a `KeptSequenceTrack` and written back as it came). `Sequencing` under decision 19's rename, since the namespace would otherwise
      collide with the `Sequence` type in it. A timeline that drives several entities at once:
      tracks of keys bound by name to the sequence's cast, markers some of which hold the
      playhead until the game says go on, the property and event track kinds with their editing
      surface (channels, moves, inserts, deletes), and the play that runs one on a scene, which is
      what both the editor's preview and the game's player go through so a sequence looks the same
      in both. Holds come from markers AND from runners, and the earlier wins.
      Six divergences.
      `[RequiresUnreferencedCode]` RUNS THE WHOLE WAY DOWN, from `SequencePlay.Play`, `Advance`,
      `Seek`, `Pose` and `Stop` through `SequenceTrack.Begin` and `SequenceTrackRunner.Evaluate`
      and `Release`. A property track resolves and writes its target by reflection, and the
      annotation must match on EVERY override, so even the event track and the test probes, which
      reflect over nothing, carry it to satisfy IL2046. It is open question 6's constraint at its
      most visible: a game that drives a sequence is a game that reflects.
      A LIST OF STRUCTS HANDS BACK A COPY, so `MoveKeys` writes the whole key back where the Beef
      wrote through the element (`Property.QuatKeys[i].Time = ...` would change nothing). The same
      trap as everywhere else; here it would have silently unsorted a channel.
      The runners are NOT OWNED. Beef's play deleted each runner, and deliberately deleted them
      without releasing them when the play itself was destroyed, since the scene might be going
      with it. Dropping the references is the whole of that here, which also means the Beef's
      "destroying a play releases nothing" case has no counterpart: a play that is merely let go
      cannot be observed at a chosen moment. Its case keeps the Abandon half, which is what a
      scene teardown actually calls, and says so.
      `GetKeyChannelName` and `GetSection` ANSWER rather than fill: a returned string, and an
      `out string label`, where the Beef appended into a caller's `String`.
      `SequenceTrackRunner.Evaluate` NAMES ITS PARAMETER `sequenceStep`, because `step` is a
      reserved word in another .NET language and CA1716 refuses it on a virtual member.
      The settings fixture's block is a CLASS OF FIELDS. A class because `SceneSystem.Settings` is
      an object where the Beef's was a `void*`, as the scene port's own fixture already had it;
      FIELDS because `PropertyBindingResolver` walks `FieldInfo`, so a block of properties is a
      block with nothing to key. Found by four failing cases, and worth stating: a settings block
      a game writes with properties will not animate.
      The suite RUNS ONE CASE AT A TIME (`Parallelism.cs`): the track kinds are one process wide
      list, and the kept track's cases register a kind and take it back while other classes read
      the list. The Beef ran its cases in turn.
- [x] `GUI.Inspector` (1,169 code, 317 tests; measured 1,404 code and 549 test lines, the row's
      figures predating the accessibility pane and the style editing). COMPLETE, 22 cases, the
      Beef's 22, as 1,887 code and 618 test lines. Two halves: the QUERIES, what the inspector asks
      of a GUI over the core's public API alone (the tree in document order with depths and labels,
      a node described down to its reflected properties, commands and listeners, the nodes a
      selector matches, a property set through the path markup uses, what a screen reader is told
      and what in a GUI it would trip on), and the INSPECTOR itself, built from the GUI's own
      widgets in a root of its own on the inspected GUI's context: the tree live, the details with
      states that can be forced, the box, the styles grouped by rule with sheet and line and
      editable in place, the reflected properties edited as markup sets them, the accessibility
      pane, picking that walks out through what holds the node under the pointer, and the frames
      graph.
      FOURTH OF THIS RUN, and the one GUI.Testing waits behind.
      Four divergences.
      The free functions are a STATIC CLASS, `Queries`, where the Beef wrote a `static {}` block,
      as every other Beef free function in this port became one; its records hold strings where
      the Beef's owned `String` fields, and each keeps its `Set`, which a caller reusing one still
      wants.
      THE TREE'S SIGNATURE HASHES AN IDENTITY HASH, not an address. The Beef hashed
      `Internal.UnsafeCastToPtr(node)` with each node's children generation to tell whether the
      shape moved; a managed runtime has `RuntimeHelpers.GetHashCode`, which answers the same
      question for the same reason (a different node is a different number) and needs no pointer.
      The inspector is IDisposable, and what it disposes is its ROOT. The Beef's destructor emptied
      the root first so the list views went before the model they read, then released the root and
      deleted the model; here the root holds what belongs to the GUI (its element slots, its
      bindings) and the model goes with the collector, so the order nobody has to keep is gone.
      `GetRootRef` goes with the reference counting, and the node selected is held through its
      element reference alone with no table reference counted. The case that watched a selected
      node go disposes it, as the element lifetime cases do.
      A reflected property's text comes from `GuiValue.TryCoerce` rather than ConvertVariant, which
      answers "has it text" and "what is it" in one call where the Beef asked twice.
- [x] `Net.Manager` (measured 539 code, 655 tests; 649 and 675 in C#). COMPLETE but for one TLS
      case. The networked ENDPOINT a running game holds: a live session and RPC table over a
      datagram socket, with the replication of one scene attached, driven as two halves on their
      own lanes (transport every frame so connections stay alive while a scene is paused,
      replication on the fixed lane so a paused simulation produces no deltas). Plus the owning
      factories (`HostServer`, `JoinServer`, which take a bare host over UDP or a ws:// and
      wss:// address over the gateway), the declarative startup and the runtime bundle.
      ALL 14 OF THE BEEF'S CASES, the wss join included since `Net.Tls.MbedTLS` landed the same
      day: the host serves its own certificate, the client trusts that one and no other, and the
      session and its RPCs run over it unchanged. Every replication wiring case is ported too, so
      the end to end path (a server assigned entity's state reaching a client's scene with no
      manual wiring) is checked.
      Four divergences.
      `BrowserPageIsSecure` REPLACES A JS CALL. The Beef read `location.protocol` through
      `emscripten_run_script_int` to decide whether a bare host is joined over wss:// or ws://,
      since a browser refuses ws:// from an https page. There is no counterpart: calling into the
      page needs `JSImport`, which compiles only for the browser target framework, and this
      library is one assembly for every host. So it is a static the web shell SETS at startup,
      defaulting to true because a shipped game is served over https. FIRST OF ITS KIND in the
      port, and the shape to follow for the next browser fact the engine needs.
      `NetworkStartup.Create()` AND A `ReliableConfig?` PARAMETER. Beef defaulted both structs in
      signatures to a constructed value; C# can only default a struct parameter to `default`,
      whose `ReliableConfig` keeps alive never, times out at once and resends nothing. So the
      factories take `ReliableConfig?` and substitute `ReliableConfig.Create()`, and the startup
      struct carries a `Create()` beside its parameterless constructor.
      `UpdateTransport`, `UpdateReplication` and `Update` carry `[RequiresUnreferencedCode]`,
      because the replication calls under them reflect over components. The attribute propagates
      to every caller, which is open question 6's constraint made visible at the one place a game
      actually drives the network.
      Dispose releases THE SOCKET ALONE. The Beef's destructor deleted the session, the
      interpolation, the replication and the RPC table in a stated order, because the session
      borrowed the socket; only the socket holds anything the collector cannot take back, so it
      is all that is released, and it goes after DisconnectAll for the same reason the Beef's
      did. `SetPlayerEvents` likewise takes no ownership, so one handler may serve two endpoints.
- [x] `GUI.Shell` (800 code, 851 tests; measured 802 code and 1,061 test lines, the row's test
      figure being short by the fixtures). COMPLETE, 31 cases, the Beef's 30 and one more. The
      platform input bridge, which is the ONE place that knows both the GUI's abstract Inject*
      API and the platform input layer: shell events translated into dispatcher injections, the
      enums mapped explicitly rather than by value, window positions carried into content space
      through a ContentFit, a polled InputSurface driven each frame, the cursor and the platform
      text input reconciled after every dispatch, OS file drops grouped by where they landed, the
      pad's buttons and sticks, and the keymap filled from the game's own input map. With it
      `ShellClipboard`, the adapter that gives the GUI core's IClipboard seam the OS clipboard.
      FIRST SATELLITE OF THE GUI MODULE after Gamekit and VFS, and the one the other eight wait
      behind: Hosting depends on it, Docking and Viewport on Hosting.
      Five divergences.
      The five `Compiler.Assert` statements are gone, and the facts are a TEST. The Beef asserted
      inside the key mapper that each run of keys (F13 to F24, the punctuation, the locks, the
      keypad, the modifier keys) is as long on both sides, so a key added to one enum broke the
      BUILD rather than the map. C# has no comptime assert, so the same five facts are checked in
      BridgeTests, as Core's layout facts are, which is the divergence already recorded for
      `Core/Math`'s compile-time assertions.
      An event's text is DECODED. It arrives as null terminated UTF-8 bytes in a fixed buffer
      (`Diligent.Shell.EventText`), which the Beef handed on as a StringView because its GUI read
      bytes throughout; the port's GUI reads chars, so the bridge decodes into a span on the
      stack, and a keystroke allocates nothing.
      What the window was last told about the text input area is a TUPLE, where the Beef kept five
      ints and compared them in a loop: C# compares a tuple by value, so the loop goes.
      `DispatchFileDrops` takes an `IReadOnlyList<DroppedFile>` where the Beef took a
      `Span<DroppedFile>`, because the C# `DroppedFile` is a class and `IShell.DrainDroppedFiles`
      fills a `List<DroppedFile>`; and `InputMapCommand` holds strings where the Beef held views,
      a C# struct being unable to hold a span. The Beef's note that the caller must keep the text
      alive goes with it.
      `BindFromInputMap` is `Keymaps.BindFromInputMap`, the Beef's `static {}` block having no
      counterpart, as every other free function in this port became a static class. The mock input
      manager in the tests answers an empty touch device where the Beef's answered null, the C#
      interface not being nullable there, which polls as no fingers do.
      ONE CASE IS RENAMED, and it is the only one: the Beef's
      `TouchEventsTapAButtonPlacedWithTheWindowsSizeSDLsMouseCopiesAreDropped` says SDL, which
      was its only shell. The port has three (SDL3, Web, Null) and the Web one synthesises the
      same mouse copies, so the case and the bridge's comments say THE PLATFORM, and the case is
      `TouchEventsTapAButtonPlacedWithTheWindowsSizeTheMouseCopiesAreDropped`. The other
      twenty nine keep their names exactly.
- [ ] `GUI.Gamekit` (647 code, 656 tests)
- [x] `Materials.Pipeline` (474 code, 448 tests; measured 336 code and 516 test lines, 448 and 631
      in C#). COMPLETE, 9 cases, the Beef's 9. The material's authoring side: the asset, whose
      source IS the runtime source so writing it out IS the cook; the builder, at version 4; the
      New Asset creators, one per built-in shading; and `MaterialShaderLayout`, which lays a
      material out by a custom shader's cooked property table (the shader's order, offsets and
      defaults, the authored values carried over by name, type and size, what no longer fits
      dropped with a warning), moves a material between shaders, and keeps the effect groups the
      new shader's vertex variants still declare.
      TWO DIVERGENCES, both the same thing: a packed uniform blob is a `List<byte>` and C# has no
      `MemCpy` into it. A default is written through `BinaryPrimitives` into the list, a carried
      value is copied byte by byte, and the suite's helper reads and writes a named uniform through
      `MemoryMarshal` over a span of the list, where the Beef cast into its buffer.
      The suite's stored sample material is READ AS TRACKED and its two type identifiers
      substituted: the file names `Sedulous.Materials.Pipeline.MaterialAsset` and carries the
      Beef's two envelope hashes, and the case replaces them with the port's own `StableTypeId`
      values rather than rewriting content the migration will.
- [x] `Physics.Pipeline` (433 code, 303 tests; measured 297 code and 215 test lines, 335 and 259
      in C#). COMPLETE, 3 cases, the Beef's 3. The physics domain's authoring side: the physical
      material and collision shape assets, the material's builder, the shape's, which cooks a mesh
      into a convex hull or into a triangle mesh carrying a material slot per face and draws the
      debug outline from the cooked GEOMETRY's triangles (so it describes what the engine has, not
      what went in), and the New Asset creators. The builder is at Version 2, the record having
      become geometry and cache. The ACTIVE backend cooks (`IPhysicsBackend.CookConvexHull` and
      `CookTriangleMesh`), its id hashed into the builder's `EnvironmentHash` so changing backends
      recooks every shape, the backend a backend plugin registers. Now the physics plugin's
      Pipeline part (`Plugins/Physics/Physics.Pipeline`): `PhysicsPipelinePart` adds the two
      builders, File > New's two creators and physics' part of a model import as a tool loads the
      plugin, and registers the module's reflect catalog (the collision settings an import shows)
      in its Load, where `PipelineRegistration` registered it before; the loader takes it back.
      4 cases with the part's. The shape names its mesh by identity as a hash chained read,
      and accepts either the mesh's cooked product or the asset that embeds the same source,
      because which one a database resolves to is what differs between an editor cook and a
      headless one.
      TWO DIVERGENCES. The positions are read as a span of vertices over the blob rather than
      memcpy'd one field at a time, and `[Scriptable]` on the cook kind is gone with the script
      surface, its domain now the string TypeDomain takes.
      ITS SUITE TAKES A NON PARALLEL COLLECTION of its own, because a case creates a real Jolt
      world and Jolt's allocator and registries are process wide. That is the fourth suite in this
      port to need one.
- [x] `Model.Resource` (384 code, 0 tests; measured 509 code and 361 test lines, the row's
      nought tests being wrong: Sedulous carries a 342 line suite for it). COMPLETE, 7 cases,
      the Beef's 7. The cooked manifest, which owns NOTHING: every mesh, material, texture,
      skeleton and clip is its own cooked resource referenced by id, so two models sharing a
      material share one copy. With it the runtime model holding each leaf as a proxy, the
      factory that resolves them synchronously because those binds ARE the dependency edges, and
      the placement rules a model prefab puts a skinned mesh and a bone attachment by.
      `Diligent.Models.Resource` under decision 19's rename, and this module is what met the
      `Texture` collision the decision's table now also records.
      Three divergences.
      A texture hold is HANDED OVER rather than shared. The Beef's `ResourceHold` was a shared
      object and the factory released its own share once the mesh had taken one; the C# hold has
      a single owner, which is the mesh, and the handle WATCHES it weakly, so the mesh being
      collected gives the texture back. That weak watch is open question 7's answer, fixed
      2026-12-07 after `Materials.Resource` found the hold was never given back at all.
      `ModelPlacement` takes its nodes as a LIST rather than a span. The walk is one body shared
      by two overloads through a delegate that reads a node's parent, as the Beef's was, and a C#
      lambda cannot capture a span; every caller holds a list anyway.
      The factory's type check is the one pattern match, the Beef having deleted what it read on
      two separate paths.
- [x] `PropertyAnimation.Resource` (305 code, 191 tests; measured 338 code and 314 test lines).
      COMPLETE, 8 cases, the Beef's 8. The cooked clip's flat parallel array wire, described by
      hand rather than generated so the asset's legacy reader has somewhere to live, and its
      factory.
      Two divergences. The factory's type check is the pattern match alone, as the other resource
      layers' are. And a test that sets a key's tangent mode goes through
      `CollectionsMarshal.AsSpan`: `Keys[0].TangentMode = x` over a C# list writes to a copy and
      is lost, the same trap the scene's transform writes hit.
- [x] `GUI.VFS` (128 code, 97 tests). COMPLETE, 8 cases, the Beef's 8. The GUI's resource
      provider over a VFS filesystem, so the module itself depends on no filesystem. The entry
      "GUI.VFS: the first satellite" below holds its three divergences; the row went unticked when
      it landed and is ticked here.

### Wave 9: 6 of 6 (7,551 code, 5,612 tests)

- [x] `ModelImporter` (3,654 code, 3,200 tests; measured 3,552 code and 3,447 test lines, 4,452 and
      3,788 in C#). COMPLETE, 63 cases, the Beef's 63. The largest pipeline module there is: a
      dropped model file fans out as its own asset per mesh, material, texture, skeleton and clip,
      in a subgroup named after the file, with a MANIFEST naming them all and the node hierarchy
      the file described (hierarchy preserving: a node becomes an entity rather than everything
      merged into one mesh). Beside it the DIRECT cook (ModelCook), the same fan out straight into
      a database for a tool or a test, cancellable between textures, clips and meshes.
      What has reasoning in it: re-import REUSES a same named instance of the same type, so
      identities survive and placed references follow the new content; a folded level of detail
      (`Foo_LOD1` into `Foo`) still HOLDS its manifest slot, since a node names its mesh by model
      index; the authored level chain is appended into one blob and one index buffer, a mismatched
      level refused whole; tangents are generated for a mesh whose loader declared the element and
      filled it with the default; the skeleton's joints are the skin's, then the bones they hang
      from, then the nodes between a joint and the skeleton, then the node an unskinned mesh hangs
      under, each appended so no vertex's joint index moves; a base colour tested at several
      cutoffs becomes an asset per cutoff over one file; a separate metal and rough pair bakes
      once per pair; a DDS stays on disk as a file backed asset so its blocks pass through the
      cook; and a .gltf's sidecars are copied with their relative paths, one that climbs out of
      the model's folder refused.
      FOUR DIVERGENCES. `Models.Model` is written out in full throughout, since `Diligent.Model`
      (the GLTF and FBX loaders' segment) shadows the type exactly as `Diligent.Image` shadows
      `Imaging.Image`. The Beef's `CancelToken` is the framework's `CancellationToken`, as decision
      11 settled, and the cases that meant no cancellation pass the test's own token (xUnit asks
      for it). A deferred texture write PRODUCES its pixels on the worker where the Beef pointed a
      view at the prepared model's bytes, a span not being holdable in a field; nothing is copied
      while the fan out runs either way. `ClipImportSettings` is a plain class, its `RefCounted`
      base gone with the collector, and the review entry simply holds it.
      ONE FIX IN A PORTED MODULE: `AnimationChannel.Keyframes` is a `Span` again, as the Beef's
      was. The C# port had narrowed it to `ReadOnlySpan`, and the import frame scales and turns a
      root channel's keys IN PLACE.
- [x] `GUI.Hosting` (2,453 code, 1,297 tests; measured 2,652 code and 1,607 test lines, the
      row's figures predating the hosted content and the atlas). COMPLETE, 31 cases, the Beef's
      31, as 3,658 code and 1,946 test lines. The GUI on the runtime's multi window graphics host:
      one GUIContext and one style manager for the application, a SceneRoot per RenderWindow with
      that window's VG context, renderer and multisampled pass targets stashed on the window as
      its payload, and panes, further roots over regions of a window each with an input surface
      and bridge of its own. With it four more pieces: the GPU picture baker (a picture asked for
      is queued, baked on the frame's encoder, registered with every window's renderer, and small
      ones go into an atlas of shelf packed pages), the shelf packer itself, a root drawn offscreen
      into a picture read back in the call, and a root drawn into a pass its caller opened (an
      engine's overlays, a renderer per kind of pass).
      SECOND OF THIS RUN OF SATELLITES, after Shell, and the one Docking and Viewport wait
      behind.
      Six divergences.
      The window payload is IDisposable, which is how the window frees it. The Beef's RenderWindow
      OWNED the payload and deleted it after the GPU was done; the C# RenderWindow disposes a
      payload that is disposable, so the canvas, the renderer and the pass targets still go with
      the window and in that order, and a payload replaced while frames are in flight still keeps
      its GPU objects until the device is done with them.
      Everything with a device object behind it became IDisposable rather than destructored: the
      host, the baker, the pass renderer, the offscreen target and the shader library. The host's
      Dispose does what its destructor did, in the same order (contents unbound, windows
      forgotten, the baker released), and the routers go with it.
      THE DELEGATES ARE NOT OWNED. The Beef deleted the pointer filter, the overlay, the drop
      observer, each window listener and the window opener's two closures as they were replaced or
      as the host went; a C# delegate replaced is simply dropped, so every Set* is an assignment
      and the listener list holds no delete.
      A pane holds its root, not a reference count. The Beef's pane took a reference in AddPane and
      released it as the pane went, and the detach case counted that release; here the pane holds
      the root and the case asks the sentence instead, that the host no longer holds it, with the
      renderer forgetting its bakes as the other half.
      `new WindowSettings()` is `WindowSettings.Create()` in the tests, and `RenderWindowDesc` the
      same: the Beef's `.()` ran its field initializers and C#'s defaulted struct is the zero,
      which is a window of no size. The port had already recorded that divergence for the shell;
      this is where a test first fell over it, a second window whose frame was never valid.
      `GuiOffscreen` reaches the host as the ASSEMBLY'S OWN rather than as a friend: the Beef's
      `internal` fields (the device, the shaders, the fonts, the baker's readiness, the clear
      colour) are internal properties on GuiHost, which is the same visibility written in C#'s
      terms.
- [x] `GUI.Testing` (581 code, 319 tests; measured 677 code and 465 test lines). COMPLETE, 15
      cases, the Beef's 15, as 848 code and 499 test lines. What a game's own tests drive a GUI
      with: FINDERS that name nodes by selector or by the text they show, within another finder's
      match, hidden ones only when asked, each naming itself in a failure; a TESTER that drives one
      root as a user would on a fixed clock, a frame after every action (click, right click, double
      click, hover, leave, wheel, tap, swipe, pinch, rotate, two finger pan, drag, type, a key
      chord, a held direction, a pad button, files dropped), aiming at the middle of what it found
      and failing when something lies over it, with the tree dumped into the message; and
      COMPAREIMAGES, the image tests' match, every channel within a tolerance on all but a small
      share of the pixels, with a picture of where they differ.
      FIFTH OF THIS RUN, and it closes the pair Inspector began: the finders go through the
      inspector's Query and its Label, which is why it waited.
      Four divergences.
      A FINDER HOLDS STRINGS, where the Beef's held views of the patterns it was made from and
      said so ("the text it was made from must outlive it"). A C# struct cannot hold a span, so
      the promise is no longer the caller's to keep; the steps live in an array the struct carries,
      and `Within` and `IncludingHidden` copy it rather than mutating, which is what a readonly
      struct gives for nothing.
      The free functions are static classes: `Aiming` (TextOf and AimAt) and `Pictures`
      (CompareImages), where the Beef wrote two `static {}` blocks.
      `Diligent.Imaging.Image` is written out in the comparison's signature, as the Beef wrote
      `Sedulous.Image.Image`: the GUI has an Image widget of its own and this namespace sits inside
      the GUI's. The compiler found it, as the Beef's author did.
      The failure handler and the capture are not owned, a C# delegate replaced being simply
      dropped where the Beef deleted the last.
- [x] `GUI.Pipeline` (393 code, 338 tests; measured 370 code and 515 test lines, 435 and 576 in
      C#). COMPLETE, 9 cases, the Beef's 9. The GUI's sources, cooked: the document (`.xml`) and
      style sheet (`.css`) assets, each LINKING a file in the sources tree; the builders, which
      VALIDATE before they write (a document through the markup loader with every element type the
      tools register, a sheet through the CSS parser and its property name check), so markup that
      does not parse fails the cook while an unknown element, attribute or property is a warning
      with its line; the guids a source names, recorded as the product's runtime references when
      they are assets and warned of when they are not; the importer; and the two starters.
      ONE DIVERGENCE: the registration lock is a `lock` over an object where the Beef held a
      Monitor, and the creators' helper takes an `Asset` rather than being generic over one, since
      an Asset already is ISerializable here.
      ITS SUITE TAKES A NON PARALLEL COLLECTION. The element types register once per process and
      the concurrent case measures THAT first registration, which is why the Beef named its class
      to sort first; a collection says the same thing without depending on a name.
- [x] `Sequence.Resource` (measured 255 code, 251 tests; 320 and 297 in C#). COMPLETE, 6 cases,
      the Beef's 6. `Sequencing.Resource`, under its library's rename. The cooked sequence, its
      factory, and the NESTED track kind: another sequence played inside one over a section of its
      timeline, on the same cast (each of its names filled by the outer play's entity of that
      name), looping over the section or holding at its end, its events reaching the outer
      listener, and a sequence refused from playing inside itself directly or through another.
      Two divergences, and the first is a change to `Sequence` ITSELF, made here because this is
      the module that needed it.
      `SequenceTrackRunner` IS NOW `IDisposable`, and `SequencePlay` disposes each runner
      wherever the Beef deleted one (ClearRunners, and a rebind's replacement). The nested
      runner is the first that holds something outside the scene, a `ResourceHold` on the
      sequence it plays, and the Beef gave that back in a DESTRUCTOR which also ran when the play
      was destroyed without releasing. Without a Dispose that pair had nowhere to go: CA1001 said
      so, and the alternative was to leave a hold outstanding on every nested play, which is open
      question 7's leak reproduced on purpose. A release does NOT give the hold back, because a
      released runner may be stepped again; only the play letting go of it ends it. The base's
      Dispose does nothing, and nothing in the engine has an unmanaged handle to free here, so
      there is no finalizer and no `Dispose(bool)`; `GC.SuppressFinalize` is there for the
      derived type that might one day introduce one.
      The factory HANDS THE SEQUENCE OVER rather than swapping it. Beef's `Swap!` left the source
      holding an empty sequence for its own destructor to delete; the product takes the reference
      and the source is given a fresh one, so nothing reads a moved sequence.
- [x] `PropertyAnimation.Pipeline` (146 code, 193 tests; measured 118 code and 206 test lines, 135
      and 239 in C#). COMPLETE, 3 cases, the Beef's 3. The property clip's authoring side: the
      asset, whose source is the cooked wire and which describes ITSELF for its legacy reader
      (version 0 kept every target under `trackComponent`, before a track's target had a source);
      the builder, at version 4; and the New Asset creator.
      ONE DIVERGENCE, in the suite. The version 0 FIXTURE is the Beef's own file, kept as its
      bytes, and the case adapts the two fields that name the asset's type, as it already adapted
      the stored instance id: the stored `typeName` and the envelope's type hash are the Beef's,
      and a C# type's name hashes to something else. The fixture is also read from BESIDE THE
      SUITE'S ASSEMBLY, which the build copies it to, where the Beef walked up from the working
      directory looking for its project folder: a Beef suite ran from the workspace root, a C#
      suite runs from its own output directory.

### Wave 10: 3 of 3 (4,837 code, 3,346 tests)

- [x] `GUI.Docking` (4,283 code, 2,867 tests; measured 4,893 code and 3,282 test lines). COMPLETE,
      77 cases, the Beef's 77, as 6,517 code and 3,975 test lines. Docking whole: the LAYOUT as
      plain data (surfaces, splits with a share each, stacks of panels by id, a central stack kept
      when empty, a closed panel's place remembered) with every operation either doing what it says
      or refusing with its reason and changing nothing, normalized after each; the DOCUMENT that
      reads and writes it under a version; the CONTROLLER that holds the layout and the registered
      panels, makes each panel's content once and keeps it, closes by policy (Hide, Rebuild,
      Destroy), asks a panel before closing it, and follows the active panel; the DOCKSPACE that
      shows one surface as Splitters and TabViews kept by node id, with the drops (a strip's tab
      place, a stack's middle, its edge band, the surface's edge), the preview run on a copy, the
      torn tab, the Move to menu, the directional keys and docking's sheet and commands; the
      DOCKAREA that puts the floating surfaces over the main one as windows in the page or, given
      an IDockWindows, as OS windows; and DOCKHOSTWINDOWS, that host on GUI.Hosting.
      SIXTH OF THIS RUN, and the largest satellite so far. Six divergences.
      THE PANEL ID COPIES ARE GONE, and they ran through every operation of the layout: the Beef
      copied each StringView it was handed before changing anything, because the caller's view
      could be of a string the layout was about to delete. A C# string cannot be let go under its
      holder, so those copies and the comments explaining them went with them.
      A WIDGET THE SPACE LETS GO IS DROPPED, NOT DISPOSED. The Beef released a reference, and a
      panel's CONTENT, which the controller owns and lends to a page, survived because the
      controller held one too. Dispose here cascades into children, so disposing a page would end
      content the controller still owns; the space removes the widget from its parent and drops its
      reference, which is this GUI's own rule that removal is not death.
      DOCKSPACE.STOPSHOWING IS NEW, and it is what the Beef's destructor did. A float whose surface
      goes had its space destroyed there and then, which took it out of the controller's views; the
      area now says so explicitly. It KEEPS its controller, because a move that empties a float
      asks the space it has just taken out of the views where the panel landed, and the Beef's
      space, alive until the edit returned, could still answer. The port found this the hard way:
      nulling the controller there took two area cases down with a null reference.
      THE ADDREF GUARDS ARE GONE. The Beef took a reference to itself around every edit that could
      empty the floating surface a space or area shows and so end it mid-call; a C# local reference
      already keeps it alive for the call.
      REGISTER NO LONGER TAKES OWNERSHIP of a description it refuses (the Beef deleted it), and the
      free functions and consts of two `static {}` blocks are the `Docking` static class:
      `NoDock`, the stack flags, `AxisOf`, `IsBefore`, `ApplyDrop`, `PanelsOf`, `DockingSheetCSS`,
      `DefineDockingCommands` and the two drag types. Its test namespace is `DockingTests` rather
      than `Docking.Tests`, since a namespace of that name would shadow the class.
      TABBAR.DRAGGEDTAB IS REACHED AS AN INTERNAL, through `InternalsVisibleTo` on Diligent.GUI
      for this project, which is what the Beef's `using internal Sedulous.GUI` said.
      The suite's text assertions on the saved layout (`<u32 name="version">1</u32>`, the node
      counter at 8) hold unchanged, so the XML the document writes is the Beef's byte for byte.
- [x] `GUI.Viewport` (427 code, 243 tests; measured 439 code and 375 test lines). COMPLETE, 12
      cases, the Beef's 12, as 613 code and 446 test lines. The Viewport widget: content drawn
      into a colour target and depth of its own, hosted through GUI.Hosting's IHostedContent, so
      the host binds it to the renderer of whichever window its node is in, sizes its targets to
      the node's device pixels (or a fixed resolution), records its drawing on that window's frame
      before the GUI samples the colour target, and places its input surface over the node. With
      what a game in a panel needs: the colour target's sRGB twin view, the resolution the content
      draws at inside the targets with the pointer mapped into it, hosted text input, and a clear
      once drawing from outside stops.
      THIRD OF THIS RUN, and the first thing to use the hosted content seam Hosting brought over,
      which is why it went before the larger satellites.
      Three divergences.
      The Beef's destructor is an OVERRIDE OF THE NODE'S OWN DISPOSAL, not a Dispose of its own.
      Node became disposable when the port answered a node's end of life; a viewport's targets are
      the one thing here the collector cannot take back, so `Dispose(bool)` leaves the host and
      releases them, and a viewport disposed by hand or by the tree it hangs in does both. The
      case that watched a released viewport leave its host (ASan read a freed one in the Beef)
      disposes it instead.
      The two handlers are NOT OWNED. The Beef's OnRender and OnResized setters deleted the last
      delegate unless it was the same one; a C# delegate replaced is simply dropped, so both are
      plain properties and the "same one: kept, not deleted" guard goes with the ownership.
      `TextureViewHandle` has no null, so where the Beef said a missing twin view was null the port
      says invalid, and `ColorAlternateView` is documented that way: the alternate view's absence
      is the invalid handle, which is what the test asserts.
- [x] `Sequence.Pipeline` (127 code, 236 tests; measured 96 code and 197 test lines, 115 and 220
      in C#). COMPLETE, 5 cases, the Beef's 5. The sequence's authoring side: the asset, whose
      source IS the cooked form and which describes ITSELF rather than carrying the generator's
      mark, because its legacy reader has to tell a version 0 record (a property track's target
      under `component`) by the missing envelope; the builder that writes the source through
      unchanged; and the New Asset creator. No divergence beyond the port's own idioms: the
      registration's `GlobalSerializableRegistry` reads `.Current`, and `BeginVersionedPayload`
      and its close are `VersionedPayload.Begin` and `.End`.

### Wave 11: 1 of 1, COMPLETE (276 code, 276 tests)

- [x] `Pipeline.Registration` (276 code, 276 tests; measured 276 code and 276 test lines, 206 and
      188 in C#). COMPLETE, 7 cases, the Beef's 7. The pipeline's one fan in point, and the held
      line went in with `Engine.Audio` the same day: every builder, importer, New Asset creator and
      type registration the engine ships, with the audio's sequence tracks among them. The section
      below says what the no-scripting decision took out and what it did to the counts. Physics'
      two builders, two creators, its model import part and its reflect catalog are its plugin's
      now, and audio's three builders, its importer, two creators, its types, its sequence track
      and its reflect catalog its plugin's (21 builders and 24 creators besides the GUI's two, and
      8 importers).

### Wave 12: 5 of 5, COMPLETE (14,610 code, 9,578 tests)

Not Foundation or Pipeline, but the five Engine modules that close them: `Render.Pipeline` and `Scene.Pipeline` reach up into these, and inverting that edge would be a redesign of the domain split rather than a port.

- [x] `Engine.Render` (7,154 code, 4,634 tests; measured 6,067 code and 5,492 test lines),
      COMPLETE, 121 cases, the Beef's 121. The application level renderer: the scene's render
      components (mesh, instanced mesh and its members, camera, light, decal, sprite,
      reflection probe), the environment and post settings blocks with their profiles and the
      quality levels, extraction into the renderer's snapshot, the retained mesh scene's feeder,
      the camera cut and fade sequence tracks, and the subsystem that owns the frame, the
      renderer registry, the per scene snapshots, the pick system and the two overlay tiers.
      SEVEN DIVERGENCES, all forced by the language except where it says otherwise.
      THE SETTINGS BLOCKS ARE CLASSES (decision 32), and copying one is `CopyTo` where the Beef
      assigned a struct.
      THE BORROWED ARRAYS ARE `ReadOnlyMemory<T>` (decision 33): a pose pool, a material cache,
      the composed transforms, tints and clips. `ComponentFieldsTests` asks the same question it
      asked of the Beef's pointers.
      THE ARENA'S TYPED HALF IS GONE, so the parallel extract makes each item with `new` and the
      worker's list holds it until the merge; nothing is freed individually either way, which is
      the property the arena was there for. Recorded when `Render` landed, and this is the first
      consumer of it.
      THE VIEW'S HISTORY KEY MIXES THE HANDLE'S `Key`, not its hash code: a C# handle hashes to
      its key truncated to 32 bits, so the FIRST view a pool hands out hashed to nought and keyed
      its history as the window's target does. The Beef's own test (`ATargetViewKeysItsHistory`)
      is what found it, which is the argument for porting the tests with the code.
      `ShadowSystem.Initialize` IS STATIC in the port, so the bring up calls it on the type; the
      call stays where the Beef had it so the shape of `OnInit` reads as it did.
      `RenderFrame.SetSceneOverlays` NOW TAKES AN `IReadOnlyList`, which is what
      `OverlayRegistry.LiveItems` hands out; the Beef's registry handed out its `List` itself.
      One line of `Diligent.Render`, in this commit.
      THE SUBSYSTEM IS `IDisposable`: it owns the frame, the passes and the shader host, and the
      Beef freed them in a destructor. Shutdown does the ordered teardown either way.
- [x] `Engine.Animation` (3,850 code, 2,680 tests; measured 3,713 code and 2,931 test lines),
      COMPLETE, 62 cases, the Beef's 62. Animation as the scene sees it: the skeletal animation
      and animation graph components with their players, one-shots and clip events, root motion in
      its four modes, instanced skinning's pose pools, bone attachment, the property animator, the
      three inverse kinematics kinds and the shared manager behind them, the posed meshes drawing
      borrows, the clip sequence track, and the subsystem that posts the animation's entity events
      and draws the IK solves.
      SIX DIVERGENCES, all forced by the language except the last two.
      THE PLAYERS' SKINNING MATRICES BECAME ARRAYS, in `Diligent.Animation`: a scene's
      `SkinningPalette` borrows `ReadOnlyMemory<Float4x4>` (decision 33) and a `List` cannot be
      borrowed that way, so `AnimationPlayer` and `AnimationGraphPlayer` hold `Float4x4[]` and
      expose `EvaluatedSkinningMemory` and `PrevSkinningMemory` beside the spans they already
      handed out. The producer half of the decision; two files of `Diligent.Animation`, in this
      commit, their suites green.
      A COMPONENT'S OWN `Serialize` HIDES THE STATIC ONE, so the component bodies call
      `Serializing.Serialize(ar, "key", ref field)` by name, as the render components do.
      THE IK LOOKUP HANDS BACK A STRING, where the Beef appended to a `String` the caller owned:
      `Resolve` says what failed through an `out string`.
      THE MANAGERS USE THE BASE'S `Scene`, which `SceneSystem` already holds and sets before
      `OnSceneCreate`; the Beef kept a field of its own in each manager and the port's base says
      a system need not.
      THE PROPERTY ANIMATOR'S FRAME PATH SUPPRESSES IL2026 at one boundary. Writing a reflected
      property IS what the feature does (open question 6), and `Tick` and `BuildBindings` say so
      with `RequiresUnreferencedCode`; `OnUpdate` cannot, since the base's `OnUpdate` carries no
      such attribute, so the suppression sits there with the reason.
      ITS SUITE'S LAST CASE READS THE FIELD, not a reflected list: the Beef's
      `ItsClipsReflectAsAListOfClipReferences` went through `IReflectedList` and a member offset,
      neither of which the port has (that pair went with their subjects when `Core` landed). The
      shape it checks, a list whose element is a bound reference to a clip and an element's id, is
      the same and is what a reader of this component goes through.
- [x] `Engine.Physics` (3,177 code, 2,035 tests; measured 2,779 code and 2,355 test lines),
      COMPLETE, 61 cases. Physics as the scene sees it: the rigid body, collider,
      joint and character components, the per scene world that builds them at the scene's start and
      reconciles them against the active edges, the fixed step (the teleport check, the kinematic
      follow, the held forces, the live motors, the character recipe), the render frame's
      interpolation, the queries a game asks of space, the static capsules a vegetation system
      contributes, the static geometry the navigation bake reads, the contacts posted as entity
      events, the body wireframes, and the subsystem that drives each scene's interpolation. What
      the active backend lacks (`PhysicsUnsupported`) is said and left out, never half made.
      SIX DIVERGENCES, two of them in `Diligent.Physics.Resource`.
      A COOKED SHAPE'S GEOMETRY AND CACHE ARE ARRAYS (`ShapeGeometry`'s points, indices and
      slots, `CollisionShape.Cache`), so a body's `ShapeDesc.Geometry` and `.Cache` BORROW them
      (`ReadOnlyMemory`, decision 33) instead of copying them every time a body is described; the
      factory assigns them once.
      THE BODY BUFFERS HOLD ARRAYS for the same reason: a heightfield's world heights and a holed
      field's rim (`RimPoints` and `RimIndices`, its geometry) are what a `ShapeDesc` points at
      while the body is made.
      THE SETTINGS BLOCK IS A CLASS (decision 32) and serializes its two lists through Core's own
      list serializers, which have the wire shape the Beef hand wrote. The system's typed accessor
      for it is `PhysicsSettings`, since `Settings` is the base's own `object` seam.
      THE SYSTEM IS `IDisposable`: it owns the world, and the Beef freed it in a destructor. A stop
      still drops the world before then, and a scene disposes every system that is.
      THE SUITE SHARES ONE NON PARALLEL COLLECTION, as the foundation's physics suite does: Jolt's
      allocator is process wide, and two worlds standing up at once free its temp allocator out of
      order, which ABORTS the process rather than failing a case.
      THE SUITE SILENCES IDE0005: it links the physics `Aliases.cs`, which declares the module's
      whole handle vocabulary, and an alias it does not name is not an unused using.
      And one trap worth naming, caught by the ported tests. `BodyId`'s invalid value is all ones
      (`ulong.MaxValue`, the id being an opaque 64-bit handle), so `default(BodyId)` is BODY
      NOUGHT, not "no body": a joint with no target resolved to
      whichever body held slot nought, and `= default` on a removed component's handle left it
      naming a live body. Only `new BodyId()` is the invalid handle. `JointId` and `CharacterId`
      are generation based, where `default` IS invalid, which is what made the slip easy.
      NOW THE PHYSICS PLUGIN'S ENGINE PART (`Plugins/Physics/Physics.Engine`, the suite beside it,
      63 cases with the part's two): `PhysicsEnginePart` adds the five managers as scene
      contributions, the physics domain (its resources and catalog, no scene content) and the
      subsystem, and a scene's world no longer falls back to registering Jolt. The heightfield's
      resource is the composition's own domain. The script surface the Beef's part published is
      gone with the scripting. The stock hosts link the two plugins' parts as they link the other
      official plugins' (each host's `LinkedPlugins`, the editor every part, the tools all but the
      Editor one, the player the Engine ones), since a C# part registers only as its assembly
      loads; the tests and the playground run the parts' module constructors by name, as
      `Integration.Plugins` does
- [x] `Engine.Scene` (228 code, 229 tests; measured 198 code and 236 test lines), as
      `Diligent.Engine.Scenes` by decision 19. COMPLETE, 5 cases, the Beef's 5. The application
      level scene driver: it owns the registry, fans the composition and the three observer
      stages into every registered manager, and bridges the subsystem manager's plain floats to
      the scene's FrameTime, which is what keeps Scenes free of Runtime. It owns no scenes: an
      owner registers its own manager. With it `SceneContributionRecorder`, which takes a
      plugin's scene contributions back out on unload.
      FIVE DIVERGENCES, four of them forced.
      THE LIVE INSTALL HOOK IS THE HOST'S, which is the one that is a choice (the user's call,
      2026-12-11). The Beef wired `SceneResolve.ResolveAllUnresolvedRecords` into the
      contribution registry here; that resolve remaps a prefab override's entity references by
      reflection and carries `[RequiresUnreferencedCode]`, which cannot be propagated onto
      `OnRegister` because `OnRegister` is an override, and this tree holds every library the
      NativeAOT player can reach to the trim analyzer. So `SceneSubsystem` exposes
      `LiveInstallHook` and carries it down while registered, settable in either order as the
      composition is, and the composition root supplies the reflecting call. A HOST THAT LEAVES
      IT NULL gets no record resolution for a contribution installed into a LIVE scene, which is
      the cost; `Engine.Composition` and `Engine.DefaultApp` are where it gets wired when they
      land. The two rejected answers were turning the trim analyzer off for this library and
      suppressing IL2026, the second of which would have asserted a safety that is not there.
      THE RECORDER MINTS ITS OWN IDS. `IRegistrationRecorder` round trips `ulong` ids it treats
      as opaque, while this port keys a contribution by `Type` (the divergence recorded under the
      `Scene` row, since `Scene.RemoveSystem` takes the same). So the recorder keeps a
      `Dictionary<ulong, Type>` and a counter, where the Beef passed the registry's own hash
      straight back to `Remove`. Runtime never looks inside the number, so what it means is the
      recorder's business.
      `new FrameTime()`, NEVER `default`. FrameTime sets its three scales and its fixed step in a
      constructor, and a C# default struct runs no field initialiser, so a defaulted frame time
      would freeze every scene at a zero scale with no step. The fourth time this trap has been
      recorded in the port, after LayoutConstraints, FrameRange and VertexSkinning.
      THE FIXTURE'S COUNTERS ARE `ReadyCount` AND `DestroyedCount`, where the Beef has `Ready`
      and `Destroyed`: `Subsystem.Ready()` is the method that calls `OnReady`, so a member named
      `Ready` hides it (CS0108).
      FOUR OWNED DELEGATE FIELDS BECOME CLOSURES, the installer, the uninstaller, the live scene
      sink and the recorder's observer: a manager and the registry borrow what they are handed,
      and a C# closure is the collector's, so the Beef's `~ delete _` on each has nothing to do.
- [x] `Engine.Domain` (201 code, 0 tests; measured 40 code lines). COMPLETE. One divergence,
      and it is `SceneModule` becoming a class (recorded under `Scene`) paying off: the Beef kept
      the scene facet by value and handed out a POINTER into itself, safe only because a domain
      module lives for the process. The facet is now the module or null.

### Wave 13: 3 of 3 (1,031 code, 845 tests)

Unblocked by wave 12.

- [x] `Scene.Pipeline` (612 code, 636 tests; measured 429 code and 562 test lines, 563 and 648 in
      C#), as `Diligent.Scenes.Pipeline` under the `Scene` to `Scenes` rename. COMPLETE, 8 cases,
      the Beef's 8. A model manifest as a PREFAB or a standalone SCENE beside it: the node tree
      under one root, a mesh component per meshed node binding only the materials its own
      submeshes index, a cooked collider where the import made one with a static body on the root
      to hang them off, and, for a rigged model, ONE skeletal animator on the root feeding every
      skinned mesh (its idle clip by name, else its first, else none, which plays the rig's rest
      pose). A skinned mesh moves to the skeleton's parent node at identity, since a skin draws in
      its skeleton's space and the format says to ignore the mesh node's own transform; an
      unskinned mesh under a bone (a weapon in a hand) gets a bone attachment on the nearest bone
      node above it. Plus the New Asset creators: a scene seeded with a directional sun strong
      enough to cast a visible shadow, and a prefab with one root entity.
      TWO DIVERGENCES, both from the component model. A component is a STRUCT with `ref` access
      (decision 21), so every `Add` here is `ref`, and `Materials` and `MeshEntities` are
      nullable lists the caller seeds with `??= []`; the Beef's `Get(...) == null` test for an
      attachment is `Has(...)`. The Beef's `ModelPrefabResult` had an explicit constructor to
      zero itself, which `default` does here.
      THE SUITE MOVES: the Beef kept `ModelPrefabTests` in `Editor.Scene.Tests`, which is where
      the ledger counted its 636 lines; it is this module's own suite here, since nothing in it
      is the editor's.
- [x] `Render.Pipeline` (343 code, 209 tests; measured 251 code and 228 test lines, 310 and 234 in
      C#). COMPLETE, 5 cases, the Beef's 5. The render domain's authoring side: the environment and
      post process profile assets and the render quality level, each describing ITSELF so the
      settings block's own serializer writes the values and a field added to a block reaches its
      profile; the three builders, which cook to their records by a copy and declare the sky and
      grading textures as RUNTIME references (their product must exist, but their edits never
      re-cook the profile); and the New Asset creators, under Profiles/ and Quality/.
      ONE DIVERGENCE, which is decision 32 landing on this module. The settings asset hands out its
      values as the settings OBJECT (`ValuesObject`) where the Beef handed out their ADDRESS
      (`ValuesAddress`, a `void*`), because a C# settings block is a class; `SetValues` and
      `CopyValuesInto` take `object` and copy through the block's own CopyTo, so the source and
      profile a block keeps are preserved exactly as the Beef's field by field restore did.
- [x] `Graphics.Gpu` (measured 76 code, 0 tests; measured 106 code and 188 test lines). Turning
      a `GraphicsDeviceDesc` into a live device on a real backend: the one place that names every
      backend at once, which is why it is a module of its own rather than a function in
      `Graphics`. 9 cases, none of them the Beef's, which had no suite; 8 pass here and 1 skips.
      It selects between the backends, which is why it waited for them; ALL THREE landed
      2026-12-08.

      THE PLATFORM SPLITS ARE AT RUN TIME, which is the divergence. Beef compiled whole backends
      out with `#if BF_PLATFORM_WINDOWS` and `#if !BF_PLATFORM_ANDROID`, so those namespaces did
      not exist off those platforms. Here every backend is one assembly that is always
      referenced, and the refusal is a check: `RHI.DX12` carries an assembly wide
      `SupportedOSPlatform("windows10.0.17763.0")`, so its arm is guarded by the matching
      `OperatingSystem` call, which is also what satisfies CA1416. The messages say what the
      compiled out arms said. A browser is NOT refused on the WebGPU arm, only Android, because a
      browser reaches WebGPU through emdawnwebgpu rather than through wgpu-native.

      An unknown `BackendType` now names the value it was given, where the Beef fell through to a
      bare error: the enum can grow, and the next value added arrives here first.

      VERIFIED BY SELECTION, not by inspection: the suite asks each named backend for a device and
      asserts one comes back, which is the whole contract (everything above this talks to
      `GraphicsDevice` and never to Vulkan). On this machine Vulkan, DX12 and WebGPU all produced
      devices through it, and the validated arms disposed twice without a double free, which is
      what a borrowed inner backend gets wrong. The one skip is the DX12 off Windows refusal,
      which cannot be provoked on a machine that meets the floor; a backend present but without a
      driver skips with its error code rather than passing.
      THIS ROW DID NOT EXIST before 2026-12-07 either: the sweep that found `Runtime.SDL3` had no
      row found this one too, and these were the only two. The nine script modules also have no
      rows, which is correct, since the no scripting decision drops them rather than porting them.
      Put in wave 13 because that is where its blockers leave it, not because the survey said so.

### Wave 14: the rest of the Engine collection

Decision 28's block 1, the part of it waves 12 and 13 did not need. The rows are measured on disk
(`.bf` lines, code and the sibling suite), and they are listed unticked so the counters show the
block rather than hiding it: a row appears here when the survey finds it, as wave 13's did.

`Engine.Script.Facades` (560) and `Engine.ScriptSurface.AngelScript` have NO rows, by the no
scripting decision, and `Engine.GameScript.Tests` goes with them. `Engine.Behavior` came back as a GREENFIELD
module by decision 34, and its row below says what that means.

- [x] `Engine.Audio` (2,275 code, 1,265 tests; measured 2,275 code and 1,265 test lines, 2,727 and
      1,374 in C#). COMPLETE, 32 cases, the Beef's 32. The application level audio: the scene's
      source, listener and reverb zone components with the per scene runtime that owns the scene's
      VOICE GROUP (so pausing or stopping one scene's sound falls out of the engine's own graph
      rather than a list of voices), the sound sequence track, the user's mixer state, and the
      subsystem that owns the ONE engine, pushes the winning listeners, groups what each RUN plays
      and carries the engine global one shots. It applies the project's mix as a run starts (the
      default bus layout through the application's `ApplicationResources`, then the user's
      volumes from its `ApplicationUserSettings`) and puts the volumes back at its own shutdown.
      Its own suite runs a REAL headless engine, so the
      whole voice state machine is measured rather than mocked.
      THREE DIVERGENCES. The script facade is a PLAIN SERVICE: the Beef declared `AudioFacade`
      `[ServiceFacade("Audio")]` with every member `[Scriptable]`, and since the host language IS
      the script language the same surface is registered through the subsystem's service table,
      which is what its five run cases drive. RENAMED `RunAudio` by decision 35, with the
      subsystem's `ServiceAudio` and `RunAudioCount`: it stays because it BINDS the run and the
      resource manager, not because anything scripts. A component is a struct with `ref` access
      (decision 21), so the source manager no longer creates and frees a bus NAME per component
      (the Beef did, a struct in a packed pool owning no heap data); it is a `string`. And
      `SoundCue.InstanceId`, which keys the cue one shot state, is reached through an
      `InternalsVisibleTo` on `Diligent.Audio` (`Audio.Foundation` now), where the Beef wrote
      `using internal`.
      ONE FIX THE PORTED SUITE FOUND: `SetClip` guarded its rebind with "only when there is a
      manager", which left a direct override in place, and the Beef's unconditional `Rebind` clears
      it. `SetClipSwapsTheIdentityAndLeavesThePlayingVoiceAlone` failed on exactly that.
      NOW THE AUDIO PLUGIN'S ENGINE PART (`Plugins/Audio/Audio.Engine`, the suite beside it, 36
      cases with the part's two and the run audio case moved from `Engine.DefaultApp`):
      `AudioEnginePart` adds the four managers as scene contributions, the audio domain (its
      resources, its sequence track and its catalog, no scene content) and the subsystem with the
      plugin's bus layout, and `AudioSettings` the registry is `AudioEngineSerializables`. What a
      game's audio ids resolve through falls back to the application's `ApplicationResources`. The
      subsystem gains a parameterless constructor, which `AddSubsystem` needs where the Beef's
      optional argument served. The `audio_miniaudio` plugin's Engine part registers the backend
      and provides `audio.backend`. The script surface the Beef's part published is gone with the
      scripting. The stock hosts link the parts in their `LinkedPlugins`, as for physics
- [x] `Engine.Behavior` (2,690 code, 2,673 tests): NOT A TRANSLATION. Decision 30 excluded the
      module and decision 34 replaced it with a GREENFIELD one, the user's call, because the sample
      games need behaviours and the Beef's suite stands on a script backend this port does not
      have. What landed is three projects and 43 cases, all written (the Beef's `NativeBehaviorTests`
      is the seed its lifecycle cases grew from):
      `Diligent.Behavior` (Foundation, 7 cases) is the contract a game's own assembly references:
      the three bases, the fault, the service lookup, the declared messages and properties, the
      value they carry, and the class REGISTRY a host makes an object through. Nothing in it loads
      an assembly, because the hot reload spike measured that `LoadFromAssemblyPath` is
      `[RequiresUnreferencedCode]` and throws under NativeAOT, so that call cannot sit in an
      assembly the player links.
      `Diligent.Behavior.Resource` (Foundation) is the class ASSET: the name of a class in the
      game's assembly, what it derives from, and the author's side of its tunables. Its data
      version is 1 and the port's own: the Beef's record carried script text, includes, harvested
      handler names, a coroutine flag and a language id, none of which exists here, so a project's
      behaviour assets are reproduced rather than migrated.
      `Diligent.Engine.Behavior` (36 cases) is the runtime: an entity's ordered behaviours and the
      scene's Level, the host they share, the deferred messages, the bus events, and the replicated
      properties that travel with a networked entity. The Beef's SEMANTICS are kept, which is what
      makes this a port of a design rather than a new one: the throttled update banking the
      accumulated delta, the enable and disable edges, an inactive entity freezing its behaviours
      without starting them again, a fault disabling exactly one behaviour, the drain capped
      against a send loop, and a host torn down when nothing pins it so every play starts fresh.
      WHAT THE PORT DROPPED, all of it the script object model: `Invoke(name, Span<ScriptValue>)`
      dispatch (a hook is an override), the `ScriptValue` marshalling and `NativeBehaviorTypes`
      (402 lines decision 29 had measured as having to come), the harvested handler list (a
      behaviour SUBSCRIBES, so the gate the Beef got from the cook is had by construction), the
      coroutine machinery (a game uses the language's own and stops it in its destroy), and the
      language dimension (there is one language).
      ONE HOOK IS NEW, and the written suite is what found it: properties are declared by the
      object, so there is nowhere to put an authored value until it has spoken. `OnConfigure` runs
      as the object is made, before the values are applied, and `OnStart` then sees them in place,
      which is the order the Beef had for free. The same suite caught the run host handing back its
      random generator BY VALUE, a struct, so every draw read the same number.
      LAYER B IS NOT HERE and is not blocking: the cook that produces a class asset from a game's
      code, and the editor's collectible context that loads its assembly, land with the tooling
      block. Until then a game's classes are registered by hand or by a project reference, which is
      what the NativeAOT player will require at export anyway.
      THE BEEF MODULE'S `.bf` FILES ARE GONE with this commit, as every other ported row's are, so
      the counters need no exception read into them. They were kept on disk while decision 30 held
      the module out, and the hold is what ended; what the greenfield module does not carry (the
      script half, the coroutines, the debugger hooks) is readable in the Sedulous tree at the
      imported commit, which is where anything not yet carried is read from.
- [x] `Engine.Composition` (518 code, 725 tests; measured 518 code and 725 test lines, 540 and 492
      in C#). COMPLETE, 7 cases of the Beef's 13; the six that go are the script surface's and the
      thunk's. THE ONE LIST OF DOMAINS in the tree, and every facet answered from it: the scene
      content (the SceneComposition and the headless AddAllSceneManagers), the resource modules
      deduplicated with their factory descriptions and type registration, and the factories a
      host's services allow. Plus what a plugin's Engine part adds through it (a domain, a scene
      manager, a run service) and the export support every exporting host needs.
      THE THIRD FACET IS GONE: the Beef generated `EngineScriptSurface` here, the comptime closure
      of this root, and a host that ran game scripts populated from it; `EnginePluginServices` also
      put a plugin's own script types on every surface the process binds against. A native
      behaviour calls the engine, so neither remains. `EngineThunkTests` drove a scene entirely
      through that surface, which is why it goes too.
      THE COUNTS, MEASURED rather than carried over: 10 domains (8 with scene content, the
      heightfield's a domain of its own now that physics is a plugin, and audio's its plugin's),
      19 resource modules and 23 factory descriptions, of which 21 are created for a host that
      provides nothing. The Beef had 19 modules and 24 descriptions: the module count is the same
      because `behavior` stands where the scripting's module stood, and the description count is
      one lower because the script project assembly's factory went with it.
      ONE REAL DEFECT THE TRIPWIRE CAUGHT, in another module: `NetworkComponent` and
      `NetworkedTransform` had lost their `[Description]` in the Net.Replication port, so the Add
      Component picker would have shown two components with nothing under them. The Beef's own
      sentences are back on both, which is what the case exists to notice.
      Two smaller divergences. `FactoryDescriptions` hands back the descriptions themselves where
      the Beef handed back POINTERS into the modules: a description is a class here, so the list
      carries the same objects and a caller can still compare identity. And `AddSceneManager` is
      static, since it reaches only the global contributions; a plugin's part still calls it
      through the service it found.
- [x] `Engine.DefaultApp` (1,678 code, 1,237 tests; measured 1,678 code and 1,237 test lines, 1,986
      and 1,347 in C#). COMPLETE, 25 cases, the Beef's 25 (its run audio case is the audio
      plugin's now). THE BATTERIES INCLUDED APPLICATION: it registers every standard subsystem
      (audio is a plugin's), resolves and mounts the data root once, owns the primary
      run and any extra ones, makes the resource manager and registers the factory set the
      composition describes, hosts the process's plugins, draws each run's scenes into the window's
      safe area (fitted, turned and pre-rotated as the game asks) and the window space overlays
      over them, and carries the profiler, the screenshots and `--measure`.
      THE SCRIPT LIFECYCLE IT OWNED IS GONE. The Beef populated the runtime script surface here,
      registered it with the process's surfaces so plugins could add to it, handed every new script
      runtime a bind of it and logged what would not bind, offered a `SavesFacade` for scripts
      outside every run, and pointed `DebugFacade.Renderer` at the render subsystem. What remains
      is the wiring that was never about a language: each run's scene loader, its exit request, its
      profiler overlay request and its activation policy, and the behaviour tick. The behaviour
      subsystem finds a run's host itself, so there is no per-runtime configurator to install.
      THREE RENAMES. `QualityLevels` the helper is `QualityChoice`, because the run's object it
      fills is `QualityLevels` now (the Beef's `RenderQualityFacade`) and two types of one name,
      one holding the levels and one settling the choice, would read as the same thing.
      `WireInstanceScripting` is `WireInstanceRun`. And the Beef's two user settings registrars,
      one per section, are one for the library: a Beef comptime registrar walked the namespace it
      was declared in, so grouping them was impossible there.
      FOUR DIVERGENCES of the port's usual kinds. `ProfilerOverlayHost` is `IDisposable` where the
      Beef had a destructor, and the app disposes it in `OnShutdown` for the reason the Beef's
      comment gives: its widgets hold the GUI's element tables, and the app's own teardown would
      release tables the GUI had already freed. `Configure` and `OnStartup` carry an IL2026
      SUPPRESSION rather than the annotation, since `IApplication` declares none (open question 6).
      The measure report's numbers are formatted through the invariant culture, so a report written
      on a machine with a comma decimal separator still compares line against line. And the
      `--measure` guard that compiled itself out of a ShippingRelease build goes: the C# tree has
      no such configuration, and the profiler being absent is what makes a measure do nothing.
      ONE TEST FIXTURE DIVERGENCE: the cases that measured the FACTORY SET built their manager as
      `ResourceManager(null)`, and the C# manager refuses a null database, so they bring the
      smallest honest one, a directory with nothing in it (`EmptyProject`). The probe product a
      plugin's factory makes counts its disposal rather than its destructor, which is the same
      observation made deterministically.
      THE DATA MOUNT IS LAYERED (plugin packages lay their Data/ over the root), and the layered
      mount does not own its base: the Beef's took the owned mount's place and deleted it, while
      here the app keeps the mount it owns (`m_dataMount`, disposed as before) under the layers
      it hands out (`m_dataLayers`), so an Android host's disposable APK mount is still disposed.
- [x] `Engine.GUI` (3,789 code, 2,470 tests; measured 3,789 code and 2,470 test lines, 4,027 and
      2,357 in C#). COMPLETE, 43 cases of the Beef's 47; the four that go are the script surface's.
      EVERY GAME'S INTERFACE on `Diligent.GUI`: one context and style manager for the application,
      the built-in theme under the game's sheets (each an @import of its guid, re-read when a cook
      changes one), the fonts; a SCREEN TIER outside any scene, so it survives a scene swap, and a
      SCENE TIER per scene drawn wherever that scene renders; the canvas, billboard and world panel
      components kept in line with their trees every frame; the input into ONE root a frame; and
      both tiers drawn through the engine's overlay passes.
      The GAME'S SCREEN is the part with the most arithmetic and it came over whole: the tier lays
      out at the game's render resolution and draws into the rectangle that size is fitted into,
      inside the window's safe area, turned when the game's orientation is not the target's, and
      turned AGAIN onto a target the window draws pre-rotated into, so the screens land upright on
      a phone's display; the pointer is mapped back through the same fit. With run screens on (the
      editor) each run has a tier of its own, drawn for its tab, and a tier goes with its run's
      session.
      THE REFERENCE COUNTING IS GONE, which is the biggest change by volume. The Beef's GUI counted
      references, so a tier held its root, its stack and its billboard layer as counted references
      released in reverse, a component held its own half of its tree, its host and its texture root,
      and all three component pools overrode OnComponentDestroyed for the sole purpose of letting
      that half go when a component was simply removed. The C# GUI counts nothing: the fields are
      plain, the three overrides are gone with the comment that says why, and `Add` constructs a
      fresh component rather than reusing a removed one's fields. What survives is the part that was
      never about memory: the subsystem's sweep of the hosts and texture roots no component claims,
      the screens cleared by hand so a screen's leaving hooks run while its tier is whole, and the
      render state's teardown, which WAITS FOR THE GPU before destroying a texture the scene may
      still be sampling. The input bridges needed deleting in the Beef because each borrows its
      root's dispatcher; here they are dropped with their tier.
      THE SCRIPT FACADES GO (decision 35, and the scripting exclusion). The Beef offered a
      `GuiFacade` on the application's services and one per run, each resolving `Gui.Root()` to that
      run's screen tier, and its components named their trees through a `Root()` method the script
      surface could see. Native code asks the subsystem for the root or the stack it wants
      (`ScreenRootFor`, `ScreensFor`, each taking the run), which is the same binding with no object
      in between, and a component's `Root` field is simply a field. `EndRunScripts`,
      `RunScriptFacadeCount`, `ScriptFacadeFor`, `OfferRunFacade` and `WithdrawRunFacades` go with
      them; the per-run TIERS and their lifecycle stay.
      ONE FIXTURE DIVERGENCE, and it is the port being stricter: the Beef's font cases made a
      product whose entry carried a pixel height and NO TABLES, because its ResourceFontService
      added whatever entry a product had. The C# service skips an entry with no font or atlas, so
      the fixture bakes the built-in face under the asked for family. And the owners case counted
      references on a SharedObject stand-in; a hold here is one object its handle counts, so the
      same question is asked of `ResourceHandle.Holds`: it stands while the service lives and while
      a retired service keeps it, and is given back when the GUI disposes both.
      The suite shares one non-parallel collection: the GUI installs PROCESS WIDE state as it starts
      (the element registries by tag, the HarfBuzz shaper, the bidi algorithm), and the Beef ran
      serially.
- [x] `Engine.Input` (509 code, 523 tests; measured 509 code and 523 test lines, 530 and 580 in
      C#). COMPLETE, 12 cases, the Beef's 12. The runtime hookup: the subsystem owns the action
      runtime, the input kind tracker and the DEVICE SOURCE SEAM, and evaluates its own actions and
      every run's as the frame BEGINS (order -620: after the GUI marks what it takes, before
      physics and the scenes, whose fixed steps run in their own BeginFrame), so what a scene reads
      is this frame's input. The seam is the play in editor story: the player hands over the
      shell's devices and an editor's game tab its viewport's gated facades, so the same map
      evaluates either way, with a per surface SCENE BINDING that rides the override (clearing the
      provider clears it) and a guarded clear so a closing tab cannot drop a different still open
      tab's source. Plus the fitted source, which maps a window's mouse and fingers into a game's
      render space, turn included, so a letterboxed or turned present reads in the game's own
      frame, and the fit's bars map outside the image rather than swallowing the point.
      TWO DIVERGENCES. The facade is a PLAIN SERVICE, as `Engine.Audio`'s is: `[ServiceFacade]` and
      `[Scriptable]` go, since the host language is the script language, and `Describe` returns a
      STRING rather than a view into a buffer it kept, so its "valid until the next call" rule goes
      with it. RENAMED `RunInput` by decision 35, with the subsystem's `ServiceInput`: it stays
      because it BINDS the run's runtime, that run's bindings and the input kind tracker. And the scene binding is an `object`, where the Beef compared an opaque
      `void*`: a reference compares the same way and keeps the module free of `Scene` just as
      well.
- [x] `Engine.Model` (136 code, 0 tests; measured 136 code lines and no suite, 184 code and 437
      test lines in C#), as `Diligent.Engine.Models` under the `Model` to `Models` rename.
      COMPLETE, 8 cases, NONE of them the Beef's, which shipped no suite for this module. A cooked
      model put into a scene as entities, outside any project's prefabs, which is what a host that
      cooks a model file at run time does with it: the node hierarchy under one root, a mesh
      component per meshed node binding only the materials its own submeshes index, a skinned mesh
      reparented into its skeleton's space at identity, ONE skeletal animator on the root feeding
      every skinned mesh (the first clip, or the rest pose when the caller asks for no animation),
      and one bone attachment per bone for the unskinned meshes under it. The cases were written
      against what the Beef file does, and they measure it through REAL resolved resources: the
      stage cooks the meshes, the materials, the skeleton and the clip into a scratch database and
      binds the manifest, because the behaviour here is a walk over a resolved model.
      ONE DIVERGENCE IT FORCED, outside the module: `MeshComponent.SetMaterials` now takes a span
      of NULLABLE materials. The Beef's `Span<Material>` held nulls happily, and this is the one
      caller that passes them, for a slot the manifest names and nothing resolves; the slot binds
      an empty reference rather than shifting the ones after it, so a submesh keeps its own slot.
      The port had narrowed the signature to non-null elements, and nothing had caught it because
      every other caller passes real materials.
- [x] `Engine.Net` (118 code, 252 tests; measured 118 code and 252 test lines, 143 and 310 in C#).
      COMPLETE, 5 cases, the Beef's 5. The engine half of networking, which is deliberately two
      halves: the scene module that ships foundation's replication managers WITH the fixed lane
      driver, so the two cannot be installed apart, and the once per context subsystem that owns
      the TRANSPORT PUMP and drives every run's endpoint through that run's network controller,
      re-read each frame so no endpoint is held across frames. Replication rides the per scene
      fixed lane, deterministic and in lockstep with physics; transport pumps per frame in
      PostUpdate, so a server's sends flush on the same frame whatever order the subsystems sort
      in. The cases prove the split both ways: a round trip driven by the fixed lane, and a live
      connection that carries nothing while that lane is paused.
      ONE DIVERGENCE: both ticks carry an `UnconditionalSuppressMessage` for IL2026. Replication
      reads and writes components by REFLECTION, which is what the feature is (open question 6),
      and neither `SceneSystem.OnFixedUpdate` nor `Subsystem.PostUpdate` is annotated, so the
      trimming boundary stops at these two overrides and says why, as
      `PropertyAnimatorComponentManager.OnUpdate` already did.
- [x] `Engine.Player` (776 code, 0 tests; measured 776 code lines, 926 in C#). COMPLETE, no
      suite either side. THE GENERIC GAME RUNNER, a project with no native game code at all: it
      opens whichever layout the project directory is (a staged DISTRIBUTION wins where both are
      present, because a staged one can sit inside the tree it was built from), binds everything the
      project asked the engine for (its input map, its quality level, its present mode, its mixer
      and the per user volumes, which the audio plugin applies as the run starts through the
      `ApplicationUserSettings` service the player offers, its GUI fonts and sheets, its render
      resolution and orientation),
      launches the run behaviour BEFORE the scene so a game's own code can own boot, and shows the
      boot splash with the scene loading behind it.
      THE SCRIPT CLASS IS A BEHAVIOUR CLASS: the manifest's `RunBehaviorId` binds a cooked
      `BehaviorClass` from the greenfield module, where the Beef bound a script class. Nothing else
      about the launch changes.
      THE LOGO IS AN EMBEDDED RESOURCE. The Beef read `Data/Branding/sedulous-logo.svg` at COMPTIME
      with `Compiler.ReadText`, so a game needed no file of it; C# has no comptime read, so the file
      is an embedded resource of this assembly, read out once on first use. Compiled in either way.
      `QualityLevels` the helper is `QualityChoice` here, and the two user settings registrars are
      one (both by DefaultApp's rename). The databases and the pak are let go by the collector
      rather than by hand; the one deterministic release left is the MOUNT A HOST GAVE (an Android
      app's over its APK), which the application disposes.
- [x] `Engine.Player.Android` (94 code, 0 tests; measured 94 code lines, 119 in C#). COMPLETE.
      The Android entry: `--apk`, `--files` and `--cache` from the activity, the game and the
      engine's data read in place from the APK (the paks stored uncompressed, so a pak is a region
      of the file rather than an inflate into memory), and the user's data and temporary files
      pointed at the app's own storage, which an app has no HOME or XDG_DATA_HOME for.
      THE APK SCAFFOLDING CAME ACROSS AS IT STANDS: the gradle app, the activity and the native
      entry (`native/AndroidMain.c`) now sit in this project, and the native entry still calls
      `BeefMain`. What a .NET Android build names its entry point depends on how that build is done
      (a NativeAOT shared library exporting its own main, or the Android workload's own activity),
      which is not decided, and the file says so where it is. The logcat forwarding in it is worth
      keeping either way. OPEN: the Android build itself.
- [x] `Engine.Player.Desktop` (19 code, 0 tests; measured 19 code lines, 18 in C#). COMPLETE.
      The desktop executable: one call to the boot in DesktopMain, as the Beef's was, after naming
      the official plugins' Engine parts it links (`LinkedPlugins`), which the boot library does
      not, so a project's own player links only what its project enables. Its entry
      point carries the IL2026 SUPPRESSION rather than propagating it, since nothing is above it:
      open question 6 stops at a `Main`.
- [x] `Engine.Player.DesktopMain` (237 code, 0 tests; measured 237 code lines, 288 in C#).
      COMPLETE. The desktop BOOT, in a library so the stock player and a project's own build boot
      the same way: `--version` and `--plugins` before any startup work, the command line, the
      manifest read before the window exists so the window is made in the mode it starts in, the
      shell and the device, and the run. Every number parsed through the invariant culture, so a
      `--exit-after` or `--profile-capture` means the same thing on a machine whose decimal
      separator is a comma.
- [x] `Engine.Player.Web` (326 code, 0 tests; measured 326 code lines, 443 in C#). COMPLETE.
      The browser entry: a canvas for the window, WebGPU for the device (the only backend a browser
      has, its validation off because wgpu validates unconditionally there), the frame loop the
      browser owns, and the DIST pulled in before the app boots, which is this module's real work.
      A desktop player is launched inside a game's directory; a browser starts with an empty
      filesystem, so player.xml, the content pak and the engine's data root are fetched into the
      same layout a desktop dist stages, so the ONE discovery walk finds `Data/.dataroot` in a
      browser exactly as it does on disk. The content variant probe stands: a throwaway backend
      reads the adapter's texture compression families and the chosen pak is fetched AS
      `Content.pak`, so the loader opens the name it always opens.
      THE EMSCRIPTEN CALLS FOLLOW Shell.Web's CONVENTION: `[LibraryImport("*")]` for a symbol the
      wasm module exports, and an `OperatingSystem.IsBrowser()` guard at every call site in place of
      Beef's `#if BF_PLATFORM_WASM`, since .NET resolves an import at its first call.
      THE JS LIBRARY AND THE PAGE CAME WITH IT: `player.js`, `shell.html` and `serve.py` are this
      project's now, and the JS exports are renamed `diligent_*` to match the imports, with the
      input trace variable renamed to match. The page's `sedulous-logo.svg` is an ASSET name in the
      shared Data tree and is left alone.
- [x] `Engine.Project` (1,057 code, 1,297 tests; measured 1,057 code and 1,297 test lines, 1,186
      and 1,235 in C#). COMPLETE, 32 cases; the Beef has 32, one of them its `ZzCleanup`, a test
      named to sort last so the scratch directory did not survive the run, which is a FIXTURE here,
      since xunit orders nothing. The shared, committed part of a project: the Project.xml payload, which is
      also the distribution manifest under another name, its wire shape pinned field by field
      (every version from 9 still reads, with the old UI's theme and loading document, a native
      module path, and a startup script that is now the run behavior all passed by), the folder
      layout, the plugin entries a project enables or keeps while they are off, what a project
      could enable, and what a settings editor and the MCP tools read off the settings, the loaded
      plugins' settings among them (`SettingFields.ForEachPluginAsset`).
      THREE DIVERGENCES. The engine's own IDENTITY is this tree's: the product name is
      `DiligentEngine` and the release repository `jayrulez/DiligentEngine`, because the constant
      says which engine authored a project and where its releases are, and this is not that engine.
      `SettingFields.Address`, which handed out a pointer into a record from a field's offset, does
      NOT come: `GetValue` and `SetValue` are the same read and write without the arithmetic, and
      the case that wrote a width through the address writes the field. And the languages table
      (`LanguagesBecamePlugins`) is EMPTY rather than removed: the Beef's one entry was AngelScript,
      which this engine does not have, and the table stays because what asks it is the editor's
      project open, which still has the question. Data version 16 is kept for the same reason: a
      project written at 16 must still read here. Version 17 is physics', as the Beef's: a project
      of 9 to 16 reads with `physics` and `physics_jolt` enabled, and a new project enables both
      (`EditorProject.NewProjectPlugins`). Version 18 is audio's: a project of 9 to 17 reads with
      `audio` and `audio_miniaudio` enabled and its default bus layout moved into the audio
      plugin's settings, and a new project enables them too.
- [x] `Engine.Run` (2,876 code, 1,771 tests; measured 2,876 code and 1,771 test lines, 2,642 and
      1,893 in C#). COMPLETE, 46 cases, the Beef's 46. ONE RUNNING GAME as an object: its scene
      group and that group's event bus, its own action runtime and the source it reads (which is
      what isolates input across surfaces), its saves, its networking, its HTTP, its time scale,
      and the run behaviour that orchestrates boot and level flow. It IS its run, through
      `RunBase`, so everything it owns is reached through the run and its scenes share one bus
      object rather than relaying.
      The load orchestration is the part worth naming: a synchronous load, a streaming one whose
      scene stays INACTIVE until it is whole, and a ticket registry over them where a successful
      activation RETIRES its entry (an unknown ticket then reads terminal safe, so a caller
      polling in a loop cannot hang), a level load replaces the scene it lands over, and a load in
      flight is dropped before its scene can be destroyed under it.
      THE FACADES ARE GONE OR RENAMED, by decision 35, which is the shape this module introduced:
      `SavesFacade` folded into `RunSaves` as the store accessors, `NetFacade` into
      `NetworkController` (the handler table, the join and leave handlers and the relevance radius
      belong to the object that outlives endpoints), `HttpFacade` arrives as `RunHttp`, and the
      run's two option mediators are `QualityLevels` and `DisplayOptions`. The Beef's `NetFacade`
      cases now read against the controller and measure the same behaviour, which is the fold
      working rather than a rewrite.
      FOUR DIVERGENCES. The run behaviour is a `RunBehavior` from the greenfield behaviour module
      (decision 34), so its hooks are overrides and its bus events are deliveries to what it
      subscribed to; the script DEBUGGER goes with the scripting, so every `IsDebugPaused` gate
      goes and a host that wants to hold a run holds it with the run's own pause. `SaveStore` holds
      its saves through a `WeakReference` where the Beef went through the script weak table, for
      the reason that table existed: a store handed to something that outlives the run must not
      keep the run's saves alive. The teardown moved from a destructor into `Dispose`, before the
      base's, so the services registered on the run are still there while the behaviour stops. And
      `RunSaves.Flush` keeps the Beef's answer for a run with no folder (nothing to write, so
      true); the facade's extra guard reads `HasSaves && Flush()`.
      TWO FAULTS THE PORTED CASES CAUGHT, both mine. `new ReliableConfig()` is ALL ZEROS, where the
      Beef's default constructed config carried its field initialisers: a zero timeout and a zero
      packet budget meant no handshake ever completed, and the type's own comment says `Create` is
      where the defaults live, so the calls pass null and the transport fills them in. And the
      three cases that open real sockets failed TOGETHER while each passed alone: they wait for a
      peer in bounded millisecond loops, and xunit runs classes in parallel, so they starved each
      other. They share a non-parallel collection now, and the suite went from 32 seconds with
      three failures to 0.6 seconds with none.
- [x] `Engine.Sequence` (726 code, 367 tests; measured 726 code and 367 test lines, 756 and 379 in
      C#), as `Diligent.Engine.Sequencing` under the `Sequence` to `Sequencing` rename. COMPLETE,
      9 cases, the Beef's 9. A scene's player of sequences: every play running in the scene,
      stepped in the order they started right after the behaviors (order -99), each holding its
      sequence loaded while it runs; what a play reports goes to its OWNER as entity events, or,
      with no owner, out on the RUN'S BUS as a notice naming its play (so every scene in the run
      can hear it), and an event track bound to an actor posts to that actor. Plus the play handle
      a caller keeps, the component that plays a sequence from an entity with the cast picked in
      the inspector (started and stepped in the same frame, stopped when its entity is disabled or
      destroyed, forgotten again when the scene stops so the next run autoplays), and the finish
      named for a caller.
      THREE DIVERGENCES. The notice carries plain STRINGS: the Beef interned its name and value
      for the life of the process because they were views a script might keep past its handler, and
      a C# string is already the keeper's, so the whole `SequenceText` table goes. The play handle
      holds a WEAK REFERENCE to the scene where the Beef went through the script weak table, which
      the no-scripting decision takes; it is the same guarantee, and the handle stays a value a
      caller can keep. And the Beef abandoned its plays in the system's DESTRUCTOR, which the port
      has not got: the system is `IDisposable` and the scene disposes its systems at its own
      teardown, which is where that work belongs. Everything that reaches a sequence track carries
      `RequiresUnreferencedCode` or, on an override whose base has none, a suppression, as the
      property animator already did.
- [x] `Engine.Spline` (390 code, 213 tests; measured 390 code and 213 test lines, 388 and 215 in
      C#). COMPLETE, 5 cases, the Beef's 5. An authorable curve as scene DATA with no subsystem
      behind it, the queries that answer in WORLD space (sample at a parameter, at a DISTANCE
      through the arc length table, and the closest point to a world position, the query point
      going into curve space and the sample coming back out), the bare component's seed at its
      first Initialize, and the follower that advances along another entity's spline at a constant
      speed, aligning to the tangent, stopping at an open end and wrapping on a loop or a closed
      curve.
      ONE DIVERGENCE: the component's curve is a plain managed reference. The Beef's manager made
      the curve AND deleted it, because a component is a struct in a packed pool that cannot own
      heap data and the pool copies it on every swap remove; a managed reference rides those copies,
      so the create hook still makes the curve (a component without one is no spline) and the
      destroy hook only lets it go.

## The RHI samples

Thirty samples over one framework, each a small program that drives the RHI directly: the
reference for what the abstraction can actually do, and the way a backend change gets looked at on
a screen rather than only in a suite.

- [x] `Samples.Framework` (750 code, 0 tests). The base every sample derives from: a window, a
      backend, a device, a queue and a swap chain, with event pumping, timing, polled resize and
      screenshots. VERIFIED by running Sample001 rather than only building it: a real Vulkan
      device (an RTX 3060 on this machine), the swap chain negotiating FIFO and R8G8B8A8_SRGB, 8
      frames rendered and a clean exit 0 through the real shutdown path, which is what
      `--frames=N` exists for.
- [x] `Samples.RHI.Sample001_Triangle` (204 code). A coloured triangle from a vertex buffer: the
      smallest thing that exercises compile, upload, pipeline, pass, submit and present.
- [x] `Sample002_Textures` (280 code). A textured quad: the binding model every later sample
      builds on.
- [x] `Sample003_UniformBuffers` (297 code). A rotating cube: a uniform buffer for the matrix,
      push constants for a tint, a depth buffer.
- [x] `Sample004_Compute` (339 code). A point grid animated by compute and drawn as geometry out
      of the same buffer, so the barriers between the two passes are the sample.
- [x] `Sample005_BindGroups` (362 code). Two bind groups, the per object one with a DYNAMIC
      OFFSET so sixteen draws share one buffer and one group.
- [x] `Sample006_Blending` (228 code). Two pipelines from one pair of shaders: blending is
      pipeline state, not shader code.
- [x] `Sample007_Instancing` (258 code). Sixty four quads from one draw, the geometry and the
      per instance data in separate vertex buffers with different step modes.
- [x] `Sample008_DepthBuffer` (255 code). Three overlapping quads where depth decides what shows,
      with the depth target built by hand since that is the subject.
- [x] `Sample009_Mipmaps` (389 code). A receding checkerboard floor, its mip chain GENERATED on
      the GPU and every level transitioned to shader read in one barrier.
- [x] `Sample010_MSAA` (228 code). Four sample rendering resolved as the pass ENDS, with the
      pipeline's sample count matched to the attachment's.
- [x] `Sample011_MRT` (366 code). Two outputs from one fragment shader, then a composite pass
      that reads both back, which is what proves they were written.
- [x] `Sample012_Wireframe` (325 code). Wireframe as a FILL MODE, asked for as a device feature
      and checked as well as requested; depth tested but not written, since the edges overlap.
- [x] `Sample013_BorderSampler` (365 code). Three border colours over the same geometry, with
      texture coordinates running outside the texture so the border is most of each quad.
- [x] `Sample014_Blit` (232 code). A small target scaled up by a COPY: no pipeline, no shader, no
      pass, and the back buffer never a render target.
- [x] `Sample015_Queries` (267 code). GPU timestamps around a pass, resolved into a mappable
      buffer and read a frame LATE, after the fence for that frame.
- [x] `Sample016_Readback` (315 code). A 16x16 target copied back and counted. It does not just
      run: a triangle covering half of clip space reads back as exactly 128 of 256 pixels, 50%,
      with the interpolated centre colour, so the whole path is VERIFIED by a number.
- [x] `Sample017_MultiQueue` (406 code). Compute on a dedicated queue feeding graphics through a
      fence, the wait on the GPU rather than the CPU. Reports "Using a dedicated compute queue" on
      this machine, so the two queue path really ran.
- [x] `Sample020_MeshShaders` (184 code). A triangle emitted entirely by a mesh shader at shader
      model 6.5: no vertex buffer, no vertex shader, and the pass extension rather than its base
      interface.
- [x] `Sample018_Bindless` (361 code). Four textures in ONE unbounded array indexed by a push
      constant, the bind group created empty and filled by index, nothing rebound between draws.
- [x] `Sample019_BatchUpload` (353 code). One batch of vertices, indices and a texture submitted
      ASYNCHRONOUSLY, the frame loop polling the fence rather than stalling. Reports both
      "submitted asynchronously" and "completed, so rendering is enabled" here, so the poll works.
- [x] `Sample021_RayTracing` (497 code) and `Sample028_ProceduralRT` (463 code). Hardware ray
      tracing end to end, triangles and then AABBs with an INTERSECTION shader. Both report their
      own facts: the acceleration structures' device addresses, and a shader binding table strided
      to the driver's REAL alignment (handleSize 32, baseAlignment 64, so stride 64 and 192 bytes
      total on this machine).
- [x] `Sample022_StencilOutline`, `Sample023_CubeMap`, `Sample024_OcclusionQuery`,
      `Sample025_MultiDrawIndirect`, `Sample026_DynamicOffsets`, `Sample027_3DTexture`,
      `Sample029_ResolveTexture`, `Sample030_RenderBundles`.

**ALL THIRTY are across, and the sweep is clean: every one builds, runs on this machine's RTX
3060, exits 0 through the real teardown, and produces ZERO Vulkan validation errors.** Four of
them check themselves with a number rather than a picture: Sample016's readback counts 128 of 256
pixels (50%), Sample024's occlusion query reports 55296 pixels for the clear quad and 0 for the
hidden one, Sample017 confirms a dedicated compute queue, and Sample019 shows its async upload
fence completing.

### The browser sample

- [x] `Samples.WebTriangle` (239 code, 0 tests; measured 303 code lines plus a 110 line page, a
      74 line boot script and a 27 line module anchor). The only sample that is not one of the thirty: a canvas shell, a
      WebGPU device on it, and one WGSL triangle, built as a BROWSER APP rather than a console
      one. It is the integration test for the web tier, since it is the only thing that puts
      `Shell.Web`, `RHI.WebGPU` and the emdawnwebgpu port together.

      WHAT IS PROVEN: it builds, it links with 54 wgpu entry points in the generated P/Invoke
      table, it publishes to a 1.77 MB brotli site (7.71 MB raw, 16 files, of which the engine's
      own four assemblies and the wgpu binding are about 150 KB; the rest is the AOT'd Mono
      runtime and CoreLib), it serves with the right MIME types, and the page and its 6.3 MB
      module load from another device over the LAN.

      AND IT STILL DOES, re-measured 2026-12-13. An earlier note here said it no longer linked;
      that was a `dotnet build` rather than a `dotnet publish`, and only a publish trims. Both
      work now: decision 38 has why they differed and the twenty five extension stubs that make
      an untrimmed build link too.

      WHAT IS NOT PROVEN: that a triangle appears. It has never been run in a browser that
      exposes WebGPU. `navigator.gpu` is declared `[SecureContext]`, so it exists only on https
      or a loopback origin, and every attempt so far has been over http to a LAN address from a
      phone, where it is correctly absent. The row is ticked for the port of the sample, NOT for
      a verified frame; a screenshot on a loopback origin is what would settle it, and that is
      the user's to take.

      THE wgpu_native.c ANCHOR IS THE FINDING HERE, and nothing about it is guessable. It has
      since MOVED TO THE BINDING (`Dependencies/wgpu-Net/native/wgpu_native.c`), which is what the
      last paragraph of this note said it was waiting for, and it carries the browser's missing
      extensions with it; decision 38. The reasoning below is unchanged and is why the file
      exists. wgpu.Net
      declares every entry point as `[LibraryImport("wgpu_native")]`, which resolves to
      wgpu-native's shared library on a desktop; a browser has no such library, because WebGPU
      comes from navigator.gpu through emdawnwebgpu, LINKED INTO the module. Mono's wasm build
      decides which P/Invoke modules to put in its table from the FILE NAMES of the native files
      being linked (`_WasmPInvokeModules` is `%(_WasmNativeFileForLinking.FileName)`, in
      WasmApp.Common.targets' _GenerateManagedToNative). With no native file called wgpu_native,
      no such module is tabled, every wgpu import is dropped, and the published bundle contains
      NO wgpu symbol at all: the backend would fail at its first call with nothing in the build
      to say why. So the sample carries a C file that exists to be NAMED, contributing nothing,
      and the port satisfies the symbols its name admits. It belongs with the binding rather than
      with one sample, once a second web host wants it.

      THE PUBLISH CONFIGURATION is three more things that had to be found; decision 25 has them
      and the csproj repeats each beside the property it explains. `UseMonoRuntime` because .NET
      11's browser-wasm defaults to a CoreCLR flavour that cannot relink at all;
      `RunAOTCompilation` because the shell's listener registrations pass a function pointer and
      Mono's interpreter has no trampoline for that signature; and the emcc port flags as
      PROPERTIES rather than items, which MSBuild drops silently.

      A DEBUG WEB BUILD DOES NOT EXIST. The WebAssembly SDK refuses outright with "AOT is not
      supported in debug configuration (Configuration=Release required)", and AOT is not optional
      here, so the two constraints collide. `RunAOTCompilation` is left unconditional on purpose:
      a Debug publish then fails immediately with that message, rather than producing a site that
      loads and dies inside the first listener registration with no managed exception to catch.
      Do not "fix" it by conditioning AOT on Release.

      THE EMSCRIPTEN CACHE IS NOT UNDER Bin with the rest of the output, and that is deliberate.
      It has to be writable, because fetching the port writes into cache/ports and the SDK ships
      its cache under Program Files; and it has to be ON THE SAME DRIVE AS THE SDK, because
      building a port calls `os.path.relpath` between emscripten's own sources and the port's
      build directory, which on Windows raises "path is on mount 'C:', start on mount 'D:'" for a
      checkout on any drive but the system one. It points at LOCALAPPDATA, which is on the system
      drive where Program Files is.

      NOT REGISTERED IN THE SOLUTION, alone among the thirty three samples, and on purpose. It is
      a browser-wasm project, so a solution that names it cannot be built at all without the
      `wasm-tools` workload and its emscripten, and `WasmBuildNative` relinks natively on an
      ordinary build rather than only on publish. Putting it in would make every full build and
      every battery of the engine depend on roughly a gigabyte of extra tooling to compile one
      sample. It is built and published by name instead. The inconsistency is deliberate; it is
      recorded here so it is not read as an oversight and quietly "fixed".

      The frame loop is `WebFrameLoop` in `Shell.Web`, a stand in for `Runtime.Web`, which is not
      ported. The Beef sample reached `EmscriptenHtml5` directly, which is public there; here that
      class is internal and a host gets those two entry points instead of twenty five raw ones.

### The two backend arms, to port later

`SampleApp.CreateBackend` has three arms in the Beef: Vulkan, D3D12 (Windows only) and WebGPU
(everywhere but Android). All three landed 2026-12-08, so all three arms are live and none
reports a backend missing from this tree.

They do NOT fall back to Vulkan: a sample that looked like it ran on D3D12 while running on
Vulkan is worse than one that refuses. Each arm is a single CreateBackend call once its backend
lands, and the C# comment beside it says exactly what the Beef's arm did.

### What the screenshot flags do in these samples: nothing

`SampleApp` carries the whole `--screenshot` path, and NONE of the thirty samples calls
`CaptureBackbuffer`. Measured, not assumed: `grep -l CaptureBackbuffer` over all thirty Beef
samples returns none. So the flags parse and arm and never fire here. Carried across as it
stands, because the framework is also the base for anything else built on it, but worth knowing
before someone passes `--screenshot` to a sample and waits for a file.

## The Engine collection's integration suites

Two test-only projects under `Engine/` that the wave rows never named, each one of the "unblocked
blocked suite" cases the order's own note warns rots quietly: both libraries are ported now, so
both suites are owed.

- [x] `Engine.DefaultApp.Integration.Tests` (0 code, 279 tests; measured 279 test lines, 326 in
      C#). COMPLETE, 8 cases, the Beef's 8. The net spawn resolver's BODY against a real content
      database and the resource manager that loads its prefabs (a stored prefab resolving into a
      live entity with its subtree, two spawns not aliasing, a prefab nothing has loaded arriving in
      its own frame, and the three failure paths that must each produce NO entity), and which
      databases a scene's spawns load through (the cooked over the sources, a database alone being
      no source). Its fixture gains a `StorePrefab`, which the Beef repeated in both files.
- [x] `Engine.Integration.Tests` (0 code, 577 tests; measured 577 test lines, 453 in C#). COMPLETE,
      5 cases, the Beef's 5. What crosses two domains: a real animation's one-shot ending and a
      clip's authored event reaching an entity's behaviours, a real Jolt collision and trigger
      reaching them, and root motion walking a real character into a wall.
      THE TWO FIXTURES ARE ONE. The Beef's `ContactWorld` and `AnimationWorld` each registered the
      AngelScript backend, populated the script surface, handed every runtime a bind of it, then
      COMPILED and HARVESTED a class per case and read the results back through
      `runtime.GetProperty`; what differed between the two was only which domain's subsystem they
      added. A behaviour is a type in this assembly now, so one fixture takes the domain as an
      argument, registers the behaviour and reads its fields.
      THE SUITE RUNS SERIAL, assembly wide: Jolt's allocator is process wide and two worlds
      standing up at once free its temp allocator out of order, which ABORTS the process. Measured,
      not assumed: the four domain event cases passed, and adding the root motion case in a second
      class aborted the run with "TempAllocator: Freeing in the wrong order" before one result was
      reported. The engine's own physics suites use a collection for the same reason.

ONE GAP IN THE BEHAVIOUR MODULE, found by the contact case and closed with it (decision 36 below).
A domain's entity event may carry SEVERAL values, and physics posts a contact with the other
entity, the point, the normal and the speed; `BehaviorSystem.OnEntityEvent` delivered only the
first, so a native behaviour could know THAT it was hit and nothing about how hard or where. The
Beef's script path passed every argument, so this was a loss against the engine being ported rather
than a simplification. `BehaviorArgs` carries them now, `SubscribeArgs` is the handler that wants
them, and the one value `Subscribe` is unchanged and still the common form.

ONE FLAKE FOUND AND FIXED in `Engine.Run.Tests`, which is worth the words because the mechanism is
general. `AContributedServiceIsInEveryRun...` failed in the full battery and in a loaded run, and
passed three runs out of three idle. `RunServiceContributions.Global` keeps the live runs in a plain
list: a run adds itself as it is made, and `Add` walks that list to install a contribution into
every run already alive. A real host does both on its main thread, so the engine needs no lock;
xunit runs test CLASSES in parallel, and a class constructing an ApplicationRun while another adds
a contribution races on that list, which showed as a LOST ADD (the service missing from a run that
was alive before the contribution). The suite is serial assembly wide now, which also covers its
socket cases and its scratch folders, and it passed five runs out of five including under load.

## Block 6, the Editor: 28 of 57 rows (150,043 lines over 703 files, plus the one greenfield row)

The Editor collection, measured 2026-12-11: 56 directories, 703 `.bf` files, 150,043 lines. The
first row is the one everything else in the collection depends on, and the one that unblocked three
of the Tools: `Editor.Core` names it in its own dependencies, and `Tools.Cook`, `Tools.Export` and
`Tools.Mcp` each open a project through it (all three are in, out of the blocks' order).

THE DOMAIN PAGES FOLLOW `Editor.App`, smallest first, each one asset type's page and what comes
with it (its thumbnail generator, its preview factory): they depend on `Editor.App`, `Editor.Core`
and their own pipeline module, all of which are in, so the order among them is free.

WHAT THE REMAINING ROWS WAIT ON, measured by reading every `using Sedulous.Editor.*` in the Beef
sources (2026-12-12). Every row free of the collection's unported ones is now in, `Editor.Scene`'s
two panels with them. `Editor.Scene` (18,979, the collection's largest) is in as well, so WHAT IS
THE SCENE CLUSTER IS IN: `Render` (640), `Play` (3,287) and `Main` (318, which links all of
them), and with `Main` the executable, `Tools.Editor`. WHAT IS LEFT OF THIS BLOCK is the
greenfield `Editor.Behavior` row below, the editor half of the behaviour contract.

`Editor.Script` (936) IS DROPPED, not deferred: it is the script asset's page, its API browser and
its language service, all of them against `Sedulous.Script` and `Script.Pipeline`, which the no
scripting decision does not port. The script MCP tools and the script creators went the same way.

- [x] `Editor.Project` (7,945 code, 0 tests; measured 7,945 code lines across 52 files, 10,012 in
      C#). COMPLETE as a library, its suites owed (see below). The editor's HEADLESS project half:
      what a project is to the editor over and above the Project.xml the engine reads. The registry
      of known projects and the manager's open decision, the cook service with its badges and its
      three phase worker, the Content/ watcher, the build of a project's own code, and the whole
      export driver from the reachable closure to the dist a player runs. No UI, so a tool (the
      cooker, the exporter, the MCP host) drives the same code the editor's panels do.

      THE BUILD LAYOUT IS A REWRITE, not a translation, and it is the largest single divergence in
      the row. The Beef built into `Code/build/<Config>_<Platform>/<Project>/`, one directory per
      executable with the shared libraries placed beside it; this engine builds through the SDK's
      artifacts layout, `Bin/bin/<Project>/<config>/`, with the config LOWERCASE and the platform
      absent from the path unless a runtime identifier is published. So `ParseBuildDirectory` reads
      the config off the LEAF and the platform off the runtime identifier, where the Beef split the
      parent's name at an underscore, and `PluginPackages.PackagesRootOf` (in `Runtime`) walks
      four folders up to the checkout and joins its Code/Plugins, `Bin` being a sibling of `Code`
      rather than a folder inside it (the walk it replaced stopped one folder short, at `Bin`).
      WHAT A PLAYER IS also changed:
      `CollectSharedLibraries` answers everything the player needs at runtime (its managed
      assemblies, its runtime configuration, the native libraries) where the Beef collected the
      shared libraries alone, because a Beef executable carried its own managed half and a .NET one
      does not. The symbols and the XML documentation are left out by name.

      THE PROJECT'S OWN BUILD IS THE .NET TOOLCHAIN, end to end. `dotnet build` in place of
      BeefBuild, found on PATH the same way; a generated `.slnx` and two `.csproj` in place of a
      generated `BeefSpace.toml` and two `BeefProj.toml`; and the engine REFERENCED BY PROJECT
      rather than restated. The Beef's workspace had to copy the engine's whole `[Projects]` table
      with absolute paths and every `[Configs.*]` section, then filter those configs so a sample's
      package was not left out of a shipping build; a .NET solution names only what it builds
      directly and each project's references bring the rest, so `WorkspaceText`'s filtering has
      nothing to filter and is gone with it. WHAT DID NOT CHANGE is the premise: a game's own code
      is COMPILED IN, which the Beef explained by its runtime and which holds here for the player
      because NativeAOT cannot load an assembly at all (the hot reload spike measured exactly
      that). What the editor does about reloading one is open question 3 and no business of this
      row's.

      WHAT A SCAFFOLDED PACKAGE LOOKS LIKE follows from the language. `GamePackage` writes a
      `.csproj` and a `.cs` where the Beef wrote a `BeefProj.toml` and a `.bf`; the package's
      Plugin.xml is an EMBEDDED RESOURCE the part reads out on first use, where the Beef read it at
      comptime with `Compiler.ReadText`; and the part registers itself from a `[ModuleInitializer]`
      where the Beef used `static this()` with `[AlwaysInclude]`. `PluginPart.ManifestXml` and
      `PluginRegistry` both carry comments prescribing those two, from their own rows.

      THE SCRIPTING TOOK THREE THINGS WITH IT, each recorded where it was. `EditorProject`'s
      `EnableLanguagesInUse` keeps its loop over `ProjectSettings.LanguagesBecamePlugins`, which is
      EMPTY in this engine, and drops the scan of every source instance for a `ScriptClassAsset`
      and its `Language`; there is no such asset here and no language field to read.
      `ExportPlugins` loses `AbsentPluginTypes` and `CheckScriptsOn`, which asked every script
      surface which types a plugin contributed and then re-checked every script with them hidden: a
      behaviour is C# and names a plugin's types at compile time, so its assembly would not build
      without the plugin and the question is the compiler's. `CodeTooling` loses the per language
      declarations (AngelScript's `as.predefined`, generated from the API its checks used) and keeps
      its write-when-it-differs, leave-what-the-user-edited ledger, which is language neutral; its
      VS Code pair now recommends the C# extension, since that is what a game is written in.

      SEVEN SMALLER ONES. The Beef's `extension EditorProject` is another PART of the class
      (`EditorProject.Files.cs`), C# having no retroactive extension; `ContentWatcher`'s
      `RemovedRecord.Former` is a live reference where the Beef kept a FREED pointer for identity
      comparison, and the baseline a sweep compares with (`ContentWatcher.Snapshot`) keeps a HOLD
      count where the Beef reference counted it, the watcher copying it while a sweep holds it; the cook service's worker is a `Task` rather than a thread object it owns, with
      the same `Interlocked` hand off flags; `ExportHook` and `LogReferenceRecognizer` are
      delegates of their own rather than typealiases nested in their services; `ExportPreset`'s
      Android package FIELD is `AndroidPackaging`, because C# resolves a member's name before a
      type's and a field named for its enum hides it; and three of `ProjectManagerController`'s
      members are static, CA1822 being right that they read no store.

      THE TEMPLATE ID PREFIX IS `diligent` and the compiler name `.NET`, renamed with the tree. The
      Gradle properties an Android export passes KEEP their `-Psedulous` names: the app project that
      reads them is a file in `Data`, carried by every template already built from it, and renaming
      the properties here would stop those templates building. They are renamed when that project
      is.

      ITS SUITES ARE ACROSS AS `Editor.Project.Tests`, beside the library, all 121 cases of them
      (measured 2026-12-11): `ProjectBuildTests` (11), `ProjectRegistryTests` (13),
      `ExportTemplateTests` (21), `ContentWatcherTests` (9), `ProjectFilePlacementTests` (5),
      `EditorProjectTests` (9), `EditorLogBufferTests` (8), `GamePackageTests` (3),
      `CodeToolingTests` (3), `McpFoldersTests` (3), `EditorCookServiceTests` (4),
      `ToolPluginsTests` (1) and the two that are what the script languages left behind. The Beef
      kept every one of them in `Sedulous.Editor.Core.Tests`, which also holds the editor
      context's; they live beside what they test now and Editor.Core keeps its own.

      WHAT THE SUITES ASSERT DIFFERENTLY, each where it stands: the build's generated files are a
      `.slnx` and two `.csproj` (`ProjectBuildTests`; the project's player references the Engine
      part's `.csproj` of each official plugin the project enables on the host's platform,
      `ProjectBuild.EnginePluginParts`, where the Beef named the part's Beef project, and its
      generated `Program` loads each of those parts' assemblies by name, since a reference alone
      registers nothing here; the stock player, `Engine.Player.Desktop`, links every official
      plugin's Engine part and the boot in DesktopMain links none, as the Beef's do), a
      build directory is
      `bin/<Project>/<config>` lowercase (`ExportTemplateTests`), a host template's sidecars are
      the managed assemblies and the native libraries with the symbols and the documentation left
      out, a scaffolded part is C# with an embedded manifest and a module initializer
      (`GamePackageTests`), the cook service cooks a QUALITY asset where the Beef cooked an
      AngelScript class, the file placement declares its own `CodeAsset` and code importer because
      this engine has no script assets to use, and the Android export's stand-in Gradle wrapper is
      a `.bat` on Windows (the Beef's case was Linux only, and the export runs on both).

      SIX OF THE BEEF'S CASES ARE NOT TRANSLATED, each for a reason written at the place it was:
      three are `EditorSettingsStore` and `EditorExportSettings`, Editor.Core's own, and they go
      with that row; one is the editor's Android SDK and JDK standing in for the environment's,
      which is `ExportToolEnvironment`, also Editor.Core's; one read `NativeSample`'s own
      Plugin.xml and Project.xml, which the BEEF wrote and whose type ids this engine does not
      know, so the read is refused (measured: `ok=False err=NotSupported`) until the samples' data
      is rewritten, the last block of the port; and one cooked a script whose language plugin was
      absent, which is how an asset came to be SKIPPED rather than failed, a state nothing in this
      engine reaches yet. `EditorProjectLanguageTests`' three cases become two that pin the
      question answering EMPTY, since `LanguagesBecamePlugins` is empty here.

      `ExportDriverTests` IS IN, the Beef's largest at 1,268 lines: 27 of its 29 cases, split
      into the driver's own (`ExportDriverTests`, 20) and the three that cook shaders
      (`ExportDriverShaderTests`), which is where the row's time goes. The whole export runs end
      to end in them: a dist pak the player loads back with its scene and mesh resolving through
      the factories, the closure pruned and reported, a scene to prefab to asset chain kept, the
      desktop pak byte identical with a sibling target database present, the variants per
      platform, the plugins' hooks over the staged dist, a preset's display and quality
      overrides, the web path with its two paks and a WGSL only pack, and a surface shader's
      depth and pick programs shipped as bytecode with no HLSL in the pak.

      TWO OF ITS CASES ARE THE SCRIPTING'S: a script in a language the project does not enable on
      the platform being refused (the check `ExportPlugins` lost), and a startup SCRIPT asset
      cooking into the dist pak, which has no counterpart because a run behaviour is a
      `BehaviorClass` here and nothing in the pipeline builds one.

      THE WEB CASE FOUND A DEPLOYMENT FACT worth writing down: the WGSL cook runs the vendored
      naga and tint, and `ShaderPackCooker.ConfigureTools` looks for them BESIDE THE RUNNING
      BINARY. The editor's and the export tool's builds copy them in; a test binary has to do the
      same, so the case vendors them beside itself before exporting, where the Beef's printed SKIP
      and returned. It is the same requirement for `Tools.Export` when that row lands.

      THE SUITE IS 121 CASES over 14 files, and 250 seconds, almost all of it the shader corpus
      cooked once per export.

      WHAT THE BEEF DID NOT PUT HERE, for the record:
      `Sedulous.Editor.Project` has no sibling test project, and the ~6,000 test lines that cover
      it live in `Sedulous.Editor.Core.Tests` (`ExportDriverTests` 1,268 lines, `ExportTemplateTests`
      947, `ProjectRegistryTests` 717, `ContentWatcherTests` 414, `ProjectFilePlacementTests` 374,
      `ProjectBuildTests` 351, `ExportAndroidTests` 349, and the CodeTooling, McpFolders,
      GamePackage, EditorProject, EditorProjectLanguage, EditorCookService, EditorLogBuffer and
      ToolPlugins tests). They come across as `Diligent.Editor.Project.Tests`, the next piece of
      work, leaving `Editor.Core`'s own (the context, the actions, the command stack, the resources,
      the search filter, the thumbnails and the settings) for that row. The Beef directory is
      deleted with this commit, as the order requires, since the library itself is wholly
      translated.
- [x] `Editor.Core` (4,490 code, 2,972 tests; measured 4,490 code lines across 40 files, 5,013 in
      C# over 14, and 2,972 test lines in C# over 11 files at 3,776). COMPLETE, 88 cases: the 85
      the Beef kept for this half plus the 4 the `Editor.Project` row held back for it, less the
      game audio preference's, which moved to `Editor.Audio` with the preference. The editor
      FACING half, the one every page, panel and plugin is handed: the context with its open pages
      and its seams, the page and import preview registries with their nearest type dispatch, the
      action registry and the shortcuts, the undo stack, the editor's own resources and the type
      icons, the thumbnail service with its CPU and GPU lanes, and the user level settings
      sections. No widgets, which is why a headless host can hold a context and run its actions.

      FOUR TYPES ARE GONE, each because the collector is the thing they existed for.
      `OwnedThumbnailDrawable` was an `ImageDrawable` subclass whose only job was to own its
      pixels, so the service could drop a map entry while the UI still drew it; `ImageDrawable`
      here holds its `ImageData` by reference and is sealed, so a drawable handed out keeps its
      image alive by itself. `EditorResources`' two SET ASIDE lists kept a replaced image or SVG
      allocated while the GUI still borrowed it; dropping it from the map is the whole of the set
      aside now. The thumbnail service keeps its RETIRED generator lists, which are not about
      memory: a load still running must not publish what a generator a plugin took away drew.

      THE OTHER DIVERGENCES. `Selection<T>` is constrained `notnull` and compares through the
      default equality comparer, not `IEquatable<T>`: that reading of the Beef's `where bool :
      operator T == T` would rule out the content `Instance`, which is the type the editor's own
      asset selection holds. `IEditorPageFactory.PrimaryType` is NULLABLE, as the Beef's was, so
      the registry can refuse a composition root's mistake. `EditorPageRegistry.FindTypeByFullName`
      asks each loaded assembly for the name instead of walking the Beef's whole type table (and
      carries `[RequiresUnreferencedCode]`, as do the three lookups that call it and
      `EditorIcons.ForTypeName`). `IPlaybackPage.Stop` is `StopPlayback`, CA1716 refusing a virtual
      member named for another language's reserved word. `ExportToolEnvironment.Apply` puts a
      variable back to UNSET with a null rather than the Beef's empty string, which it passed
      because its setenv faulted on a null; an empty ANDROID_HOME is not the same as none.
      `EditorSerializables` drops the Beef's six RENAMES, which rescued payloads written before
      those types moved from Editor.Core to the project half: decision 5 means no payload of the
      Beef's reads here at all, so a rename would be carrying a lie. `ShortcutOverrideEntry` DOES
      keep its version 1 reader (the old UI module's key code and modifier bits), as the other
      rows' legacy readers were kept, and a case writes that layout by hand through the real store
      to prove it reads.

      THE SUITE IS `Editor.Core.Tests`, 89 cases over 11 files and under a second:
      `EditorCommandStackTests` (22), `EditorContextTests` (22), `ThumbnailServiceTests` (16),
      `EditorActionsTests` (9), `EditorResourcesTests` (8), `SettingsSectionTests` (5),
      `EditorSettingsStoreTests` (4), `AuthoredResourceNotifyTests` (2) and `SearchFilterTests`
      (1). It runs SERIAL assembly wide: one case registers a section type in the global
      serializable registry and takes it out again, as a plugin's load and unload do.

      WHAT THE CASES ASSERT DIFFERENTLY. The commands hold the number they add to rather than an
      `int32*` into a local, which is the same aliasing without a pointer; the thumbnail fixture
      makes its known record through `Group.CreateInstanceWithId` rather than constructing an
      `Instance`, whose constructor is internal here, and hands the database the XML factory where
      the Beef passed null; the fixture does NOT sweep its cache folder, since two fixtures over
      one folder are how the disk cache's second session is checked; and the removed generator case
      asserts the behaviour that mattered (the load runs to the end, nothing is published, the type
      falls back to its icon) rather than watching a destructor set a flag. The four cases the
      `Editor.Project` row held back are `EditorSettingsStoreTests`, over this half's types.

      The Beef `Sedulous.Editor.Core` and `Sedulous.Editor.Core.Tests` directories are both deleted
      with this commit: every file in each is translated, the project half's suites having landed
      in the two commits before it.
- [x] `Editor.Camera` (320 code, 429 tests; measured 320 code lines in one file, 392 in C#, and 429
      test lines over 3, 517 in C#). COMPLETE, 15 cases, the Beef's 15. The scene page's fly camera,
      one per page: a position with yaw and pitch so the horizon stays level, the right button and
      Tab flying it with WASD and QE, Alt with the left button orbiting the pivot ahead, the middle
      button panning, the wheel dollying toward the pivot, the framing glide, and the axis views
      with their automatic orthographic. It knows the shell's mouse and keyboard and nothing of the
      editor, which is why it is a library of its own: a preview stage and the scene page both
      drive one.
      NO DIVERGENCE beyond the port's own idioms. `Math.Tan` and its like come through
      `using static Diligent.Core.Math`, as every ported body that does arithmetic does, since
      `using System` would make `Math` ambiguous; the stub mouse and keyboard implement the shell's
      interfaces as the Beef's did.
- [x] `Editor.ViewportTools` (346 code, 214 tests; measured 346 code lines over 9 files, 395 in one
      C# file, and 214 test lines over 4, 246 in C#). COMPLETE, 6 cases, the Beef's 6. The modal
      tool framework of a 3D viewport: the tool interface with its availability and its palette
      category, one frame of viewport input as a plain struct (so a case scripts a whole gesture
      without a viewport), the host context a tool is created with, the manager that owns a host's
      tools and routes to the active one with its default fallback, the palette grouping, and the
      global provider registry a domain editor contributes through. UI free: the hosting page draws
      the palette and the tools themselves live in the domain libraries.
      TWO DIVERGENCES, both the port's usual. The nine Beef files are one `ViewportTools.cs`, since
      each held an interface or a small struct and C# needs no file per type; and the tool
      interface's optional members (`Category`, `Icon`, `UnavailableReason`) are default interface
      implementations where the Beef used its default property bodies, which is the same contract.
- [x] `Editor.ModelPreview` (1,005 code, 421 tests; measured 1,005 code lines over 2 files, 1,314
      in C# over 3, and 421 test lines, 513 in C#). COMPLETE, 9 cases, the Beef's 9. A model file
      opened for viewing WITHOUT a project, which is what the import window shows: the file read
      through the glTF and FBX loaders, its stats counted (meshes, vertices, triangles, bones,
      clips, and every material with its texture slots), the loose texture rule that gives a
      material with no colour texture an image beside the model named like it or like the model, the
      cook into its own content database in a folder named by the file's path, size, time and the
      cache version, the record beside those files, the bind through a resource manager with the
      engine's factories (over frames on a task pool, or at once), the part lookup by the name the
      import's plan gives it, and the animation bar's clip playback.
      FOUR DIVERGENCES. `ModelCache` IS NOT REFERENCE COUNTED: the Beef counted it so a cook running
      on a worker kept it alive when the OpenModel that made it went first, and the worker's own
      reference does that here. `OpenModel` is `IDisposable`, since it owns the resource manager and
      the factory set and CA1001 is right to say so; `Dispose` is the Beef's destructor, which
      called `Close`. `ClipPlayback` takes the animator as a `ref` with `Unsafe.IsNullRef` where the
      Beef held a `SkeletalAnimationComponent*` and compared it with null. And the cook-cancelled
      case holds the cache in a local where the Beef took a reference on it, which is the same
      thing said in C#.
- [x] `Editor.Preview` (635 code, 0 tests; measured 635 code lines over 3 files, 762 in C# over 2).
      COMPLETE as the Beef had it, which is WITHOUT A SUITE: both halves are GPU and host bound (a
      hosted viewport, a device's offscreen target and its readback), and the Beef tested neither.
      The shared 3D-preview substrate every asset page holds, and the GPU half of asset thumbnails:
      the viewport with its own scene (simulation off), an editor camera flown as the scene view's
      is and F framing; and the stage that turns the thumbnail service's queued scene jobs into
      128x128 pixels, an ortho camera framed from the generator's bounds, a 4x supersampled
      RGBA16Float target box-downscaled in linear light, and a copy-to-buffer readback retired by
      frame-ring round trip.
      FOUR DIVERGENCES. `ViewportKey` is the preview itself, where the Beef passed its address: the
      renderer keys views by an opaque object here. `Downscale` takes the mapping as a
      `ReadOnlySpan<byte>` rather than a raw pointer, the span being the readback buffer's own size,
      and the one `unsafe` block in the row is the helper that makes it from what `IDevice.Map`
      answers. A failed job hands the service an EMPTY image where the Beef passed null, since the
      service never reads a failed result's pixels and its parameter says the published path always
      has them. And both types are `IDisposable`, each owning a `SceneManager`, where the Beef's
      destructors called Shutdown.
- [x] `Editor.Spline` (483 code, 209 tests; measured 483 code lines over 4 files, 569 in one C#
      file, and 209 test lines, 225 in C#). COMPLETE, 5 cases, the Beef's 5. The spline viewport
      tool: a point or, on the selected point, a tangent handle dragged (Shift breaks the pair),
      Ctrl-click on a segment to insert, Ctrl-click off a curve with no segment to place the first
      points on the camera-facing plane, Delete or X over a point to remove, each edit one command
      holding the whole point table, and the provider that adds it to every viewport.
      ONE DIVERGENCE OF SUBSTANCE: the component is reached by `ref` with `Unsafe.IsNullRef` where
      the Beef held a `SplineComponent*`, and the tool's lookup answers the CURVE rather than the
      component, since a C# body cannot keep a ref in a field and the curve is a reference anyway;
      the test rig reads the live points through that same curve. The four Beef files are one, as
      the viewport tools' nine were.

- [x] `Editor.Mcp` (7,591 code, 0 tests; measured 7,591 code lines over 42 files, 9,150 over 27 C#
      files). COMPLETE, no suite, as the Beef module had none: its tests are the
      `Integration.Mcp` row, which checks the surface end to end and is still to come. THE ENGINE
      TOOL SURFACE every MCP host serves, listed once in `EngineTools` so the headless host and the
      editor host cannot drift: the asset tools (list, info, import, cook, uses, creators, create,
      delete, rename, data read and write), the scene and prefab read, write and validate, the
      sequence read and edit, project_info and project_settings_set, project_health,
      project_export, the export presets, the plugin tools (list, enable, disable, settings,
      scaffold), the play in editor saves (list, read, write, delete), gui_validate,
      shader_validate, material_set_shader, behavior_list, the log tools, the `docs://` and
      `project://` resources and the generated scene format reference (`docs://generated/*` and
      component_schema), with `InlineProjectOperations` running the cook, import and export on the
      calling thread for the headless host.
      FIVE DIVERGENCES. **Four tools are gone with the no scripting decision**, so
      `EngineToolCount` is 43 where the Beef's `cEngineToolCount` was 47: `script_api` and
      `script_declarations` (the script surface, whose Beef module `Mcp.Script` is not ported),
      `script_validate` and `script_create`. **`native_behavior_list` became `behavior_list`**: the
      Beef harvested every `[NativeBehavior]` type, its `[BehaviorProperty]` fields and its
      `On<Name>` handlers off the type table; by decision 34 a behaviour here is a C# class that
      SAYS what it offers (`BehaviorRegistry` a factory, `BehaviorProperties` a getter and a setter
      per tunable), because the player is NativeAOT and a type named only by a string does not
      survive the trimmer, so the tool answers the registry's class names and the three kinds.
      **`RawFieldAccess` is gone**: it reached a reflected field by address plus size, which is how
      a Beef component lived; `ReflectedFields` and `SequenceTools.SetUnder` walk BOXED values
      instead, taking a struct out of its field or list, changing it and putting it back, which is
      what writing through an address gave for free. **`IProjectOperations`' call parameter is
      `toolCall`**, since CA1716 refuses an interface member's parameter named for VB's `Call`, and
      its `Cook`, `Import` and `Export` carry `[RequiresUnreferencedCode]`, which the Beef had no
      need of: the trimming annotation propagates to the tools that call them rather than being
      suppressed at the boundary. **`plugin_scaffold` writes the port's package**: the same
      `GamePackage.Scaffold` call, whose parts carry a .csproj where the Beef's carried
      `BeefProj.toml`. The 42 Beef files are 27 C# ones: the four validate tools are two
      files, and the delete, rename and creation helpers sit beside the asset tools they belong to.
- [x] `Editor.App` (30,513 code, 0 tests; measured 30,513 code lines over 84 files, 38,350 over 76
      C# files). COMPLETE, WITH ITS SUITE: the Beef's `Editor.App.Tests` (66 files, 24,228 lines,
      measured) is 73 C# files and 27,816 lines, and 430 cases pass. THE EDITOR ITSELF: `EditorApplication` keeps the
      lifecycle and nothing else, and every part it starts is its own file, as the Beef had them:
      the window and its GUI (`EditorWindow`, the look read from the user's settings and applied
      live), the dock and its panels (`EditorDock`, `AssetsView`, `LogView`, `ProfilerPanel`,
      `McpPanel`), the pages in it (`EditorPages`, `AssetObjectPage`, `CodeAssetPage`,
      `TextFilePage`), the menu bar, the keys and the palette from the action registry, the open
      project (`EditorSession`) and the project manager over the window while none is
      (`ProjectManagerMode`, `ProjectManagerView`, with the release's samples downloaded over
      https), the dialogs (Project Settings, Preferences, Export, Export Templates, Import, Create
      Asset, the name prompt, Add Native Code), asset creation, import and the asset verbs, the
      MCP service and its panel, the splash drawn on the CPU before there is a device, and the
      editor-wide actions.

      `FieldPropertySource` IS THE ROW'S REDESIGN. The Beef read a value AT AN ADDRESS: a resolver
      handed back a pointer, a path walked fields by `MemberOffset`, and a write landed where the
      value lived (a component inside its manager's pool, an asset an editor page holds). C# has
      no such address, so the source walks BOXED VALUES: a path is a chain of steps (a field, a
      list's element, a float's part, an `[InspectorProperty]` accessor), a read gets each step's
      value with `FieldInfo.GetValue`, and a write sets the leaf and then PUTS EACH CONTAINER BACK
      up the chain, so a value type nested in a value type lands where it came from. The
      resolver's contract says so: a class comes back as itself, a value type as the box the owner
      keeps and writes back where the value lives. `RawFieldAccess` is gone with the addresses, as
      it is in `Editor.Mcp`. Two smaller divergences follow from it: a type registered as a curve
      or a gradient (`RegisterCurveType`, `RegisterGradientType`) must keep its keys and stops in
      ARRAY fields whose `Length` is the most it holds, since C# has no fixed-size array field;
      and `Enum.GetValuesAsUnderlyingType` reads an enum's cases, which `Enum.GetValues(Type)`
      would do at the cost of IL3050.

      WHAT THE BEEF'S DESTRUCTORS DID is now called in order. The Beef counted references and let
      each part go in a declaration order chosen for it; here the GUI tree owns its nodes, so each
      view that the tree outlives has a `Detach` (the list's model and its listeners given back,
      an open dialog closed) and the application calls them in the order shutdown needs. Where a
      type holds a window, a menu or a grid that the tree owns, CA1001 is suppressed with that
      reason rather than claiming an ownership the type does not have; where it owns a real
      resource (`EditorDock`'s controller, `EditorMcpService`'s host, `SampleDownload`'s part
      file) it is `IDisposable` and its teardown is `Dispose`.

      TWO THINGS THE BEEF DID ARE GONE. The "Prepare script checks" job at project open went with
      the no scripting decision (`ScriptLanguageCooks` is not ported), so a project opens without
      it; and `LeakProbe.Update` went with Beef's own allocator, which the collector replaces.
      `EditorSplash` names its window with `EngineVersion.ProductName` where the Beef hard-coded
      the engine's name, and still reads `Branding/sedulous-*`, which is what the data tree holds.
      The editor's reflection paths carry `[RequiresUnreferencedCode]` from the leaf to the
      lifecycle, suppressed only at the two boundaries that cannot carry it: `IApplication`'s
      `OnStartup` and `OnUpdate`, and `IPropertySource`'s overrides in `FieldPropertySource`. The
      84 Beef files are 76 C# ones: a handful of one-type files sit beside the file they belong to
      (the import and export dialogs' editors with their dialogs).

      THE SUITE FOUND FOUR DEFECTS in the library it was written against, each fixed where it was
      rather than worked around in a case, and each with the comment saying which suite found it:
      `FieldPropertySource` wrote a float field as a boxed `double`, because a conditional over
      the two unified to `double` and the field then refused the write (a `float` field is boxed
      as `float` now); `McpActivity` numbered its entries FROM ZERO while the panel keeps the id
      of the entry it shows and takes 0 for "none shown yet", so entry 0's detail was never
      written (from one now); the recent projects list compared paths as spelled, so the same
      project reached through `Diligent.Core.IO.Path.Join` (which writes `/`) and through
      `System.IO.Path.Join` (which writes `\` on Windows) made two entries (`ProjectRegistry`
      has a `RegistryKeyOf`, the normalised key, and the entry still STORES the path as given);
      and `ElementTypes.RegisterGuiElements` set its "registered" flag BEFORE it filled the
      element list, so a second thread took an element set with half the widgets in it and markup
      naming one of the rest built nothing (the flag is set after the list is filled, under a
      `Lock`, and `Register`, `Unregister`, `Find` and `ForEach` are serialized with it, the last
      over a snapshot). The first three are plain translation slips; the last is the same class of
      race as the serializable registry's and is recorded with it among the divergences.

      THE SUITE'S OWN DIVERGENCES, all from the port rather than the tests: `NewProjectLanguages`
      is empty here (no scripting), so the launcher's language check boxes start unchecked and the
      session's seed says two status lines where the Beef's said three (the third was AngelScript
      not loading); the sample download case packs its zip from a project scaffolded IN THE TEST,
      since `Data/Tests/Zip/sample.zip` holds data version 10 against this engine's 16 and the
      manager would read the unpacked folder as no project; the three cases that asserted a
      reference count dropping (`Picker`, `AssetPickerWindow`, the preferences dialog going while
      open) close the GUI the root lives in, or detach, instead, which is what empties the weak
      `Element<T>` the port holds a root through; `PickerTests.RowMiddle` asserts the row's own
      bounds where the Beef walked the popups' hit test, which is private here, and the clicks
      that follow are what show the pointer reaches it; and the version 1 store fixture in
      `LayoutStoreTests` carries THIS engine's open-pages type id, since that section's id is
      hashed from its qualified name and the port's namespace changes it (the dock layout's is a
      literal constant, so it is the Beef's). The 66 Beef files are 73 C# ones: the fixtures are
      shared ones of their own (`GuiFixtures`, `MarkupFixtures`, `TestPaths`, `MenuRows`,
      `McpCalls`, `DockBeds`, `PagesBed`, `LauncherBed`, `EditorSheet`, `LoopbackFiles`,
      `TestClipboard`), where the Beef reached across its test files for them.
- [x] `Editor.Generic` (864 code, 452 tests; measured 864 code lines over 8 files and 452 test
      lines, 1,197 over 8 C# files and 470 over 3, 9 cases). COMPLETE. THE FALLBACK PAGE every
      asset without a dedicated one opens in, and the reason the editor has no hard "No editor
      registered" failure: it is registered against `object`, which the page registry's
      nearest-base dispatch puts last. The form is SERIALIZE DRIVEN, because an asset's fields
      exist only in its `Serialize`: a scanning serializer runs the object's own Serialize in write
      mode and records every value as an ordinal field list, and an edit replays Serialize in read
      mode feeding those values back with one field patched. A version-gated field scans and
      replays naturally, since the envelope carries the version; a patch that flips a branch
      changes the shape, which the re-scan sees and the grid rebuilds for.

      The Beef's scan read through `void*` (its `Scalar(void*, ScalarKind)`); the port's serializer
      surface passes the value's own bytes, so the widening and narrowing read and write a
      `Span<byte>` through `MemoryMarshal`, exactly as `SchemaRecorder` does. The replay's blob
      write copies through `CollectionsMarshal.AsSpan` where the Beef used `MemCpy`. Nothing else
      changed: the labels, the "key[i]" naming inside an unkeyed array, the version envelope's
      entries left structural, and the undo coalescing per field label and ordinal are the Beef's.
- [x] `Editor.Image` (137 code, 217 tests; measured 137 code lines over 4 files and 217 test lines,
      139 over 4 C# files and 224 over 1, 5 cases). COMPLETE. The image asset's page on the image
      pages' markup: the decoded source in the inspector's picture, which zooms, pans, shows a
      channel and reads the pixel under the pointer, beside the asset's own fields and what its
      source says (its size, its format), read only. Everything an asset page does is
      `AssetObjectPage`'s, already ported with `Editor.App`.
- [x] `Editor.Heightfield` (344 code, 240 tests; measured 344 code lines over 4 files and 240 test
      lines, 409 over 4 C# files and 251 over 2, 7 cases). COMPLETE. The heightfield's page on the
      same markup, with the 16-bit source normalised from its own lowest sample to its highest, so
      a low relief shows where the high byte alone was one flat grey, and the readout saying the
      height under the pointer in metres by the asset's Y range; its facts follow an edit of that
      range. With it the thumbnail generator, which box filters the source image or the embedded
      `heights` stream to the tile and normalises the same way.

      ONE SIGNATURE DIVERGENCE, which its suite reads: the Beef's `Metres` appended into a caller's
      String, so a test could write `Metres(x, .. scope .())`. Here `Metres` takes the
      `StringBuilder` it appends to and `MetresText` answers the string, because a C# caller that
      wants the value wants a string back. The samples are read through
      `MemoryMarshal.Cast<byte, ushort>` where the Beef cast the pixel pointer.
- [x] `Editor.Physics` (365 code, 198 tests; measured 365 code lines over 5 files and 198 test
      lines, 441 over 5 C# files and 198 over 2, 6 cases). COMPLETE. The collision shape's page on
      the preview pages' markup: the cooked collider's outline drawn as debug lines in the preview,
      beside the asset's fields, with the thumbnail generator that stages that outline as a lit
      mesh. The page lets its retained product go in OnClose where the Beef's destructor did, since
      a C# page has no destructor to run before the shader system goes.
      It also holds what physics adds to the scene editor (`PhysicsSceneEditor.Register`, through
      the gizmo providers and inspector extras): the collider, character and joint gizmos, the
      collision groups section and physics' notes, moved out of `Editor.Scene`, which no longer
      references physics; 9 gizmo cases moved with them from `Editor.Scene`'s suite, for 15. Being
      under `Diligent.Editor`, a `Scene` here would be the editor's namespace, so the scene type is
      written `Diligent.Scenes.Scene`. Now the physics plugin's Editor part
      (`Plugins/Physics/Physics.Editor`): `PhysicsEditorPart` adds the page with its thumbnails and
      the scene editor's additions as the editor loads the plugin, and takes both back, so
      `Editor.Main` registers neither
- [x] `Editor.Shaders` (315 code, 167 tests; measured 315 code lines over 1 file and 167 test
      lines, 397 over 2 C# files and 187 over 1, 2 cases). COMPLETE. A custom shader's HLSL on the
      code pages' base, checked a moment after each edit through `ShaderCheck` against the engine's
      Shaders/ folder, its errors on their lines; beside it a sphere drawn with the code being
      edited, its material laid out by the properties block exactly as a cooked material is, under
      a shader name private to the page so a scene keeps the last cooked shader. ITS SUITE RUNS THE
      REAL COMPILER: dxcompiler.dll ships beside the tests, so the lesson shader
      (SampleProjects/ShaderGallery/Sources/Shaders/01_UnlitColour.hlsl) compiles, reads as an
      unlit surface shader with one property, and a broken edit leaves the preview stale, as the
      Beef's case asked. The Beef split the page, its factory and its registration across one file;
      here the page is its own file and the two small types share another.
- [x] `Editor.GUI` (422 code, 271 tests; measured 422 code lines over 5 files and 271 test lines,
      528 over 5 C# files and 293 over 2, 5 cases). COMPLETE. The engine GUI's document and sheet
      pages: the markup or the CSS checked as the cook checks it (the loader's and the parser's
      diagnostics, on their lines), with a live preview the RUNTIME GuiSubsystem draws into a
      viewport of the page, so what shows is what the game will show. A sheet is previewed over
      markup of the page's own, kept per sheet in the project's editor settings and never an edit
      of the asset. A preview root is simply dropped here, where the Beef released a reference: the
      GUI tree owns its nodes (wave 8's decision).
- [x] `Editor.Texture` (560 code, 333 tests; measured 560 code lines over 6 files and 333 test
      lines, 679 over 6 C# files and 397 over 2, 10 cases). COMPLETE. The texture's page: its
      source or its embedded pixels in the picture, the import settings beside it with the seven
      presets on the bar (each one undo step however many settings it moves), Usage setting the
      colour space in the same step, and "cooks to" reading the real compression policy for desktop
      and mobile. With it the thumbnail generator, which letterboxes and checkers what has alpha.
      The Beef's preset was a struct holding a function pointer; here it is a small sealed class
      holding an `Action<TextureAsset>`, since C# has no function pointer to a managed method.
- [x] `Editor.Fonts` (638 code, 305 tests; measured 638 code lines over 9 files and 305 test
      lines, 761 over 9 C# files and 336 over 2, 7 cases). COMPLETE. The font's page: the atlas
      baked OFF the frame on the task pool's light lane (a distance field over the whole codepoint
      range would hitch the editor), latest request winning and the old atlas on screen until its
      replacement is ready, with the raster ramp's sizes as one validated row. With it the
      thumbnail generator, which rasterises "Ag" at 72px.

      ONE DIVERGENCE: THE BEEF'S IN PLACE BAKE IS GONE. It baked synchronously when the context had
      no job service, which a test relied on; here `EditorContext` always owns its task pool, so
      the page always submits and the suite drains the pool (`Tasks.Finish()`) before it looks.
- [x] `Editor.Input` (1,148 code, 563 tests; measured 1,148 code lines over 6 files and 563 test
      lines, 1,454 over 6 C# files and 719 over 1, 15 cases). COMPLETE. The input map's page: the
      sets and their actions a tree beside the grid, the chosen set's rows reflected from its
      fields and named by the page (`InputMapRows`, a pure function of the set, so its cases need
      no page), a binding's input captured by pressing it, every edit one undo step, and a map the
      game could not read said over the rows with Save refusing it.

      THE SUITE FOUND A DEFECT IN `Input` ITSELF, and it is fixed in the same commit. `ActionSet`
      and `InputAction` had been ported with their data as AUTO PROPERTIES, where the Beef declared
      fields and `Binding`, `Interaction` and `ActionProcessors` were ported as fields. The grid
      reflects FIELDS (`FieldPropertySource`), so every row of a set read empty and every edit went
      nowhere: no page had exercised those two types until this one. They are fields again, in the
      Beef's order, which is the order the rows are shown in (`InputAction`'s own comment says so).
      `Input`'s 92 cases pass unchanged, since a field and a property read and write the same in
      C# source.
- [x] `Editor.Materials` (1,638 code, 817 tests; measured 1,638 code lines over 14 files and 817
      test lines, 2,117 over 11 C# files and 864 over 5, 19 cases). COMPLETE. The material's page:
      the material on a preview shape lit by a sun, beside rows laid out from its shader's table
      (the built-in or the shader asset, the pipeline state, each declared value by its type, each
      texture slot, then a section per effect group the material carries). Every edit is a WHOLE
      SOURCE SNAPSHOT step: the serialized source before and after, which is small and makes undo
      exact whatever the layout, with consecutive edits of one row merged; a gesture's previews are
      written live so the viewport reads them, and become one step when it commits.

      ONE DIVERGENCE: a uniform is read and written through `CollectionsMarshal.AsSpan` over the
      source's value list, because a `List<T>` of structs hands out COPIES in C# and the Beef's
      `ref` into the list has no plain equivalent. The callers read the same; nothing else changed.
- [x] `Editor.PropertyAnimation` (1,841 code, 668 tests; measured 1,841 code lines over 9 files and
      668 test lines, 2,370 over 9 C# files and 761 over 3, 10 cases). COMPLETE. The panel the scene
      page hosts: a clip document with its own history and unsaved mark (a clip is its own asset,
      not the scene's), the clip as the toolkit's dopesheet and curve view see it, the preview that
      poses an entity and puts back every value it wrote, and the transport's clock. Its keys are
      the clip's while it holds the focus, so an undo there never reaches the scene.

      ONE DIVERGENCE: the Beef added `CopyTo` and `Clone` to the runtime's clip and track with an
      `extension` from the editor's assembly. C# has no such thing across assemblies, so they are
      EXTENSION METHODS in the runtime's namespace: every call site reads the same, and nothing in
      the runtime grew a member for the editor's sake.
- [x] `Editor.Sequence` (1,825 code, 670 tests; measured 1,825 code lines over 4 files and 670 test
      lines, 2,319 over 4 C# files and 781 over 3, 14 cases). COMPLETE. The sequence panel: a
      document whose every undo step is the sequence as BYTES (its tracks are objects it owns, so a
      step holding them would watch them change under it), the sequence as the dopesheet and curve
      view see it whatever its track kinds (each kind says what it holds, so a kind a plugin adds
      edits with no change here), the markers on the ruler, the inspector over the chosen track's
      fields, and the preview that poses the scene through the game's own play.

      THE SUITE FOUND THE SAME DEFECT CLASS AS `Editor.Input`'s, now across `Sequencing`, and it is
      fixed in the same commit. `SequenceTrack`'s Name, Binding and Muted, `NestedSequenceTrack`'s
      Start, Length and Loop, `EventSequenceTrack`'s Keys with `SequenceEventKey`'s Time, Name and
      Value, `PropertySequenceTrack`'s Property, and the Sections lists of the animation, audio and
      render sequences with the render one's Amount had all been ported as PROPERTIES where the Beef
      declared FIELDS. The inspector reflects fields (`FieldPropertySource`), so a chosen track
      showed no rows and no edit of one could be made: no suite had inspected those types until this
      one. They are fields again, and the cases of `Sequencing`, `Sequencing.Resource`,
      `Engine.Animation`, `Engine.Audio` and `Engine.Render` pass unchanged.

      ONE PORT-LOCAL NOTE: the namespace `Diligent.Editor.Sequence` shadows the type
      `Diligent.Sequencing.Sequence` inside it, so these four files alias the type
      (`using SequenceData = Diligent.Sequencing.Sequence;`). The namespace is the Beef's, kept.
- [x] `Editor.Audio` (2,284 code, 990 tests; measured 2,284 code lines over 12 files and 990 test
      lines, 2,996 over 9 C# files and 1,145 over 5, 23 cases). COMPLETE. Three pages, a
      preview and the game audio preference (given to the Game tabs' host's audio, so the Game tab
      names no audio): the clip page (its peak waveform with the kit's transport, auditioned through an
      audio engine so what is heard is what the game plays), the sound cue page (its variants a
      list, each a clip and a weight, with how it picks and its ranges), the bus layout page (the
      mixer's buses a tree, the rules that keep it one tree kept apart in `BusLayoutModel`, a pure
      function of the asset, so its cases need no page), and the import window's sound preview (read
      off the frame, the cook's settings shown on the waveform as they change). With them the clip
      thumbnail generator. No audio engine stands in a test, so every page's suite checks that it
      says so and plays nothing. Now the audio plugin's Editor part (`Plugins/Audio/Audio.Editor`):
      `AudioEditorPart` registers all of it as the editor loads the plugin and takes it back
      (`AudioEditor.Unregister`), so `Editor.Main` registers none of it.

      ONE RENAME, the port's own, already recorded under `Editor.Core`: `IPlaybackPage.Stop` is
      `StopPlayback` here, because CA1716 refuses an interface member named for a reserved word of
      another language and that rule is a build error in this solution. The transport's other calls
      keep their names.

      THE FULL BATTERY FOUND A SECOND PARALLEL TEST FAULT while these rows went in, of the same
      shape as `Scenes.Tests`': `Editor.App.Tests`' two suites that read what was LOGGED each
      install their own process-wide logger (`GlobalLogger.Init`), and run in parallel they steal
      each other's lines, so a case asserts on a log it no longer owns (`APortInUseIsReported` and
      `ReportResourceMemoryLogsTheContextsResourcesOrSaysThereAreNone`, measured failing together
      in the whole-solution run and passing alone). The two now share one xunit collection
      (`GlobalLoggerCollection`, `DisableParallelization`), which serialises those two and leaves
      the assembly's other 428 cases running in parallel; all 430 pass.
- [x] `Editor.Animation` (3,960 code, 1,456 tests; measured 3,960 code lines over 18 files and
      1,456 test lines, 5,235 over 8 C# files and 1,540 over 4, 26 cases). COMPLETE. Three pages
      over one preview rig: the clip page (the cooked clip played on a skeleton with a skinned mesh
      over it, both picked on the preview's bar and kept per clip with the project, its events the
      ruler's markers and one dragged a single undo step), the graph page (the layers and parameters
      lists, the chosen layer on the graph view with the state it plays lit, and the grid showing
      whatever is chosen: a layer, a parameter, a state or a transition), and the skeleton page (a
      viewer: its bones a tree with a search, its bind pose drawn, the chosen bone apart).
      `AnimationGraphStates` is the graph view's source over one layer, and `AnimationGraphEdits`
      the structural edits the page's lists share, each a pure function of the asset.

      ONE DIVERGENCE: the rig's `AnimationPreviewPose` hands the renderer the skinning matrices as
      an ARRAY, where the Beef gave a pointer into its list, because a `SkinningPalette` is a
      `ReadOnlyMemory<Float4x4>` here and a span cannot be stored in one. The preview copies the
      frame's palette into it; nothing else changed.

      THE PREVIEW PREFERENCES' FOUR RENAMES ARE GONE, as the material page's two were: they rescued
      a settings file written before these pages moved out of Editor.Scene, and decision 5's clean
      break means no such payload reads here. The case that exercised them is gone with them.
- [x] `Editor.Geometry` (1,589 code, 636 tests; measured 1,589 code lines over 9 files and 636 test
      lines, 2,040 over 5 C# files and 730 over 3, 13 cases). COMPLETE. The mesh viewer (the cooked
      product on a preview entity, following a re-cook by product identity, its stats read-only
      rows, with the material it is shown in and the LOD level it draws on the preview's bar), and
      the import window's preview of a model file: the model live in a viewport with its clips and
      its skeleton, the facts the file gives, and a part of it shown alone (a mesh by itself, a
      material on a sphere, a texture's picture in place of the model, a clip playing). It draws the
      model AS THE IMPORT WILL MAKE IT: a material left out draws the default, and a texture left
      out is dropped on a copy of each material that uses it, the bound materials untouched.

      ONE PORT-LOCAL CHANGE OUTSIDE THE ROW: `ModelImporter.ImportedNames` is PUBLIC now, where the
      port had made it internal. The preview names a plan's parts by those same rules to find the
      part the user picked, so the names stay one function rather than two that must agree; the
      Beef's was reachable from the editor too.

      The mesh preference's two renames are gone for the same reason as the animation pages' four.

- [x] `Editor.Scene` (18,979 code, 9,452 tests; measured 18,979 code lines over 120 files and
      9,452 test lines over 37, 24,406 over 118 C# files and 11,038 over 37, 186 cases).
      COMPLETE, the collection's largest row. The scene and prefab editor: every edit an undoable
      command over the scene (the entity verbs, the component and settings verbs, the clipboard and
      the prefab instances), the viewport with its gizmos, its tools and its overlays, the
      hierarchy, the inspector, the HUD, the bar, the two bottom panels, the camera preview, the
      thumbnail generators, the scene actions, the export seams, and the page that holds them all.
      With it the module's MCP surface: the live tools (the selection, Simulate, entity_inspect,
      component_set, the viewport's camera, framing, screenshots and a playtest of the view) and
      the eight editing tools an agent builds a level with, each call one locked undo step.

      ADDRESSES ARE GONE, which is the port's one deep change here. The Beef read and wrote a
      component through its address (`GetComponentAddress`, `RawFieldAccess`); the port boxes the
      component, writes the field by reflection and stores it back (`ComponentFieldAccess`), or
      takes it by reference from its manager. For the same reason a pointer to a page's field is
      an accessor pair (`SceneHudServices.Post`/`SetPost`, `QualityLevel`/`SetQualityLevel`), a
      viewport's debug list and picks are keyed by the widget object rather than its address, and
      `LiveScene` is a nullable scene where the Beef held a `ScenePtr`.

      FOUR FILES HAVE NO COUNTERPART, each a fold rather than a loss: `SetResourceRefCommand` into
      `SetReferenceCommand` (the port's reference shape needs no generic argument),
      `PropertyCondition` into the field source's own reading of a `[VisibleWhen]` spec, and
      `SlotTarget` into that source's paths; `ComponentFieldAccess` is the one file with no Beef
      original, standing where `RawFieldAccess` did. Behaviours are the port's own
      `BehaviorValue`/`BehaviorPropertyDescriptor` rather than the Beef's script values, so the
      inspector's behaviour rows and `entity_inspect` read what is authored, and the Beef's reads
      of a running script's properties and its script-clock advance have no counterpart.

      THE SUITE FOUND A PORT DEFECT OUTSIDE THE ROW: `NetworkComponent`'s Id, Authority and Owner
      had lost their `[ReadOnly]`, so the inspector and `component_set` would have taken a write
      replication owns. Fixed in `Net.Replication` in its own commit.

      Each page case takes a scratch folder of its own, where the Beef's suite shared one name:
      xunit runs a class's cases in parallel and two beds in one folder would be one project. A
      page is not disposable here, so `OnClose` both ends a Simulate session and closes the page's
      run, where the Beef ended the session at `OnClose` and dropped the run in its destructor.

- [x] `Editor.Render` (640 code, 377 tests; measured 640 code lines over 5 files and 377 test
      lines in one, 785 over 5 C# files and 353 in one, 8 cases). COMPLETE. The page every
      previewed settings asset opens in: a render profile (an Environment Profile, a Post Process
      Profile), whose values the preview scene's own block takes, or a quality level (a Render
      Quality), which the preview is drawn at instead. Its rows are the values' fields with the
      block's own left out ([SceneOnly]: its source and its profile reference, which are a
      scene's), each edit the whole asset before and after as one undo step, and a gesture's
      previews reach the preview as they go. The preview is the built-in scene (a ground, spheres
      of a few materials, a cube and a sun, all built at run time and owned by the page) or one of
      the project's scenes, loaded through Editor.Scene's own loader and seen from where that
      scene's page left its camera; the choice is remembered per profile.

      THE PREVIEW PREFERENCES' TWO RENAMES ARE GONE, as the material page's were: they rescued a
      settings file written before this page moved out of Editor.Scene, and decision 5's clean
      break means no such payload reads here. The case that exercised them is gone with them,
      which is why the suite has eight cases against the Beef's nine.

      The values source hands the inner field source a nullable object where the Beef handed the
      values' address, and the page's teardown is Detach and OnClose where the Beef had a
      destructor: the grid lets go of the rows, the preview's entities let go of the page's meshes
      and materials, and the pane goes with its scene.

- [x] `Editor.Play` (3,287 code, 1,583 tests; measured 3,287 code lines over 14 files and 1,583
      test lines over 3, 3,871 over 11 C# files and 1,759 over 3, 21 cases). COMPLETE. Play in
      editor: the Game tab, which plays the project's default scene through its OWN application
      run inside the editor, with the run behavior, the default input map and bus layout, the
      resolution it draws at and the quality level it plays at. The tab is the player's behaviour
      in process: its viewport owns the game's input while it has the focus (the mouse on hover,
      the keys and the event stream on focus, so a field elsewhere in the editor types without the
      game reading it), Shift+F1 gives the keyboard back, the game's screen tier draws over the
      scene through the viewport's encoded view as in the player, and the run's sound, screens and
      pause follow the tab. Several tabs run side by side, each its own instance (a host and a
      client), and the resolution dropdown offers the project's size, each export preset that
      draws or is held differently, the user's preview sizes and the panel, with a phone preview
      that turns a landscape game as a phone does.

      And the PIE tools, which is how an agent plays the game: pie_start (the cook, then the first
      frame), pie_stop, pie_state, pie_list, pie_resolution, pie_quality, pie_screenshot and
      pie_run, the playtest primitive that plays a device level input timeline into one instance
      for a stretch of run time and answers with its probe samples, its screenshots and whether an
      `until` condition ended it early.

      THREE FILES HAVE NO COUNTERPART, all of them the script debugger: `DebuggerPanel` (Continue,
      Step Into, Step Over, Break, the call stack and the locals), `GameDebugListener` and
      `GameEditorPageDebug` (the editor's breakpoints mirrored onto the run, a break freezing the
      simulation, the hover probe reading a paused local). A behaviour is C# here and the debugger
      is the one attached to the editor's own process, so there is nothing for them to drive. What
      took their place is the declared tunable: pie_run's `runBehavior` and `sceneBehavior` probes
      read one through the run (BehaviorProperties), where the Beef read a script value through the
      script object model, and a `<ClassName>.<tunable>` entity probe matches the instance's type
      name. The Beef's two debugger assertions in `GamePageTests` went with them, and so did the
      resolution section's serializable rename and its case, as the profile page's two did.

      TWO NAMES DIFFER FOR THE ANALYZERS: `IPieInstancePage.StopRun`, since CA1716 refuses a
      virtual or interface member named `Stop` (the thumbnail stage's `StopPlayback` is the
      precedent) while the page's own method keeps the name, and `SelectPhonePreview(bool shown)`.
      A pie_run's state implements IDisposable where the Beef put that cleanup in a destructor: the
      port's MCP server disposes a dropped call's state, so an abandoned run still hands the tab's
      input back.

- [x] `Editor.Main` (318 code, 118 tests; measured 318 code lines over 3 files and the Editor
      collection's own 118 test lines over 3, 417 over 3 C# files and 129 over 3, 3 cases). The
      editor's STARTUP and its ASSEMBLY POINT, which is why it is last: the shell, the splash, the
      graphics device and EditorApplication, with every per subsystem editor module registered on
      the app's context (the editor core and app libraries never link the engine subsystems, so
      something has to tie them together, and this is it). A library rather than the executable's
      own, so the stock editor and a project's own build run the same editor.

      THE EMBEDDED SPLASH FACE IS READ, NOT BAKED: the Beef's `Compiler.ReadBinary` put the font in
      the executable at compile time, which C# has no counterpart for, so the file is read from the
      data root at startup and a splash that cannot find it comes up without text rather than with
      a baked face.

      THE SCRIPT PAGE'S REGISTRATION IS GONE with `Editor.Script`, and so is the script surface it
      was given; everything else a domain registers is here in the Beef's order, with the model
      file's import preview beside the mesh page's registration. The two thumbnail generator
      tripwires (three from an image, six staged in a scene: the collision shape's is the physics
      plugin's, the audio clip's the audio plugin's) carry over as they were.

      THE COLLECTION'S OWN SUITE comes with it (`Sedulous.Editor.Tests`, which had no module of its
      own): the asset pipeline base the editor stands on, an asset's source path and settings round
      tripping, its sources read through the VFS mount, and the builder registry routing by asset
      type with the dependency hooks surfacing.

      `Editor.Script` AND ITS SUITE ARE GONE FROM THE TREE with this row: 1,591 lines over 14
      files, dropped rather than deferred (the row above says why), and leaving them on disk read
      as work still owed.

- [~] `Editor.Behavior` (no Beef counterpart: GREENFIELD, the editor half of decision 34). THE
      COOK IS IN, as `Pipeline/Diligent.Behavior.Pipeline` rather than under `Editor/`: the
      constraint decision 34 measured is that LoadFromAssemblyPath cannot sit in an assembly the
      PLAYER links, and the player links no pipeline assembly either, while cooking must work
      headlessly through Tools.Cook and asset_cook and the layering runs editor to pipeline rather
      than back. All three things the decision owed are there: `dotnet build` over a game's project
      with its diagnostics at their source line, the classes described out of the built assembly in
      a collectible context whose unload is verified, and `BehaviorClassAsset` cooking to the
      `BehaviorClassSource` that behavior_add reads. Registered centrally, 25 cases, three of them
      cooking a real class out of a real project and three registering one into a live registry.

      FOUR THINGS SETTLED BY MEASUREMENT rather than by argument, each now a comment where it
      lives. A behaviour's tunables are DECLARED BY AN INSTANCE (decision 34 made them bindings
      with a getter and a setter so the player never reflects), so there is no metadata to read and
      the describer constructs each class and asks it; a default is simply what a fresh instance's
      getter answers. The engine's assemblies must be SHARED with the game's context, or a game's
      EntityBehavior is a different type from the editor's, every kind answers None and the
      describer reports an assembly with no behaviours rather than an error. The recipe CANNOT BE
      FILE DEPENDENCIES, SourcePath being mount relative by construction (an absolute path
      normalises to empty, ".." is rejected) while a game's Code folder is a sibling of the Sources
      mount: a scan that tried produced two dependencies with empty names, so the staleness travels
      in EnvironmentHash, which IAssetBuilder documents for exactly this. And MSBuild puts the
      ORIGIN where a file goes when no file is to blame, so a diagnostic reading "MSBUILD : error
      MSB1009" must not have the editor offering to open a file called MSBUILD.

      RUNNING ONE IS NOT COOKING ONE, which a running editor said and no amount of reading the
      code had. With the class cooked and nothing loaded, the editor answered "no behavior class
      'Turret' is registered in this build" and disabled the slot, and its behavior_list reported
      zero classes. The describer loads an assembly, reads what its classes declare and UNLOADS,
      because a cook only needs to know; running a behaviour needs the type to stay. So
      `BehaviorAssemblyHost` keeps the assembly and registers a factory per class under one source
      token, and the editor calls `BehaviorProjectHost` on project open: the single .csproj under
      the project's Code folder built into the cook's own output directory, its classes registered
      into the shared registry, taken back out when the project closes so a reopen registers the
      next build's. A project with no code says nothing, that being the ordinary case; code that
      does not compile reports every diagnostic at its source line and puts the fault in the status
      bar. The registry needed no change at all, having been built for this: it documents Forget as
      "the editor unloading a game's assembly" and a repeat registration as "what a rebuilt game
      assembly does".

      AND THE ASSEMBLY LOADS FROM BYTES, which the authoring loop forced and which nothing but
      using it would have found. Loading by path keeps the file open, so the editor locked a game's
      Game.dll and the author's next `dotnet build` failed with MSB3021, "Unable to copy file ...
      because it is being used by another process". The symbols load alongside when present, so a
      stack from a game's behaviour names its file and line. A case opens the file for writing with
      no sharing while the host holds it, which is what the compiler does when it replaces it.

      Verified by running it rather than by reasoning about it: a game's own class, authored outside
      the engine, built by the editor on open, registered, instantiated, and spinning the cube it
      was attached to, with behavior_list over the editor's MCP answering count 1 where before the
      wiring it answered zero.

      WHAT IS STILL OWED, and why the row is not closed. A PAGE for a class asset, so its fields
      are not merely the generic field grid, and a rebuild command calling
      `BehaviorProjectCache.Forget` with the host's reload, so an author refreshes a class without
      restarting the editor (the creator is in, and the New Asset menu offers one). `DeclaredIn` is
      filled only when the asset carries it, nothing yet reading a project's sources to learn which
      file declares a class, so a message names Turret.cs by convention rather than by fact;
      Raptor's ListCSharpClasses is the precedent. A tunable declared in Start rather than in the
      constructor stays invisible to the inspector, Start wanting a scene and an entity that
      describing a class does not have. And there is NO GAME FACING REFERENCE SET: the verification
      project had to name `Diligent.Core` and `Diligent.Scenes` by hand before a behaviour could
      move a transform, where Raptor's games reference one runtime assembly. That is a decision to
      take before games are written against this, not a defect in the module.

      The row as the decision named it, for what the module replaced: the Beef's editor side script
      module was `Editor.Script` (the script asset's page, its API browser, its language service),
      which is dropped with the scripting. What takes its place is the editor half of the behaviour
      contract, and all three things decision 34 named are now in, with a fourth the decision's text
      implied and only running it exposed: the cook that produces a class asset from a game's own C#
      project, `dotnet build` over that project with its errors at their source line, the loader in
      a collectible context, and the REGISTRATION that makes a loaded class a makeable one. A game's
      behaviours no longer have to be built into a host assembly by hand. The rest of the editor was
      ready for it: `Engine.Behavior` is in, the class asset and its factory are in Foundation, and
      the scene editor's behaviour rows, its MCP editing tools and the export's scan all read a
      cooked class already.

## Block 4, the Tools

Eight files and 1,607 lines by decision 28's table, and they were NOT all reachable before the
editor, which is that table's one mistake: FOUR of the seven tools open a project through
`Editor.Project` (7,945 lines, 52 files, block 6), so only the two that need nothing of it could
land in the block's own turn. Recorded rather than reordered: the blocks are the user's call. THREE
OF THOSE FOUR ARE IN NOW, out of order, because `Editor.Project` and `Editor.Mcp` landed with the
editor: the cooker, the exporter and the headless MCP host. `Tools.Editor` is the one left, and it
waits on `Editor.Main`.

- [x] `Tools.ShaderPack` (119 code, 0 tests; measured 119 code lines, 135 in C#). COMPLETE. The
      engine shader corpus cooked into a pack: a shader directory enumerated, every stage and
      variant compiled to the requested backend blobs, the pack written, and a PARTIALLY filled one
      refused, which is the behaviour a shipped build depends on. `--entries` cooks the RHI samples'
      shaders, which name their entry points in their own comments, and each `--plugin <dir>`
      cooks a plugin package's shader folder beside the engine's. Its formats are an array rather
      than a list, which is what `ShaderCookOptions` takes; nothing else changed.
- [ ] `Tools.CullBench` (759 code, 0 tests). NOT TRANSLATED, and this is a judgement rather than a
      block: the tool is a BEEF CODEGEN STUDY. Its twenty-four variants exist to localise what one
      language's compiler charges for a thing (`[Inline]`, an `in` parameter against by value, an
      operator against the arithmetic written out, Beef's `float4` against scalars, a 64 byte struct
      into a call), and Beef's `float4` is decision 12's hold, so the SIMD half could not be
      translated even in principle. A C# counterpart would ask C#'s own questions over
      `Vector128`/`Vector256`, `in` and `readonly struct`, and would be new work measuring a new
      compiler, not a translation. The cull scan itself is already covered by `Render`'s suites.
      SAY SO if a C# cull benchmark is wanted: it is a small piece of new work, not a port.
- [x] `Tools.Cook` (163 code, 87 tests; measured 163 code lines, 220 in C#, and 87 test lines over
      1 case, 109 in C#). COMPLETE, and the block above is gone: `Editor.Project` is in. The command
      line cooker: the project opened, `PipelineRegistration` run for every type and builder, the
      plugins the project enables loaded through `ToolPlugins`, then the host plan printed and
      executed, and with `--target <id>` a per target database cooked into a SIBLING `Cooked-<id>/`
      with the platform invariant products carried forward. `--dry-run` prints the plan alone.
      MEASURED END TO END, not only by the case: run over a project the MCP host scaffolded and
      seeded, it cooked all 8 assets with 0 failures and exited 0. Two divergences, both the port's
      own: `PipelineRegistration.Teardown` does not exist (it released the Beef's script surface),
      so the tool simply ends; and the `[RequiresUnreferencedCode]` the cook's surface asks of its
      callers cannot sit on an entry point (IL2123), so it sits on the body `Main` calls and `Main`
      carries the suppression with the reason, as `Tools.Export` and `Tools.Mcp` do.

      ITS ONE CASE DROPS A GUI DOCUMENT where the Beef's dropped an AngelScript class: the Beef
      imported `Mover.as`, cooked it and read a `BehaviorClassSource` back with its harvested
      properties. Scripting is not ported, so there is no `.as` importer and no such product; a
      `.xml` is the same shape of case (one importer claims the extension, the import stages and
      links the file, the builder cooks it to a product the runtime loads) and the markup is
      validated by the same cook path, so a tag the element set does not know fails the cook, which
      is how the first draft of the case failed honestly before its markup was right.
- [x] `Tools.Export` (313 code, 0 tests; measured 313 code lines, 413 in C#). COMPLETE. The command
      line exporter, through the SAME `ExportDriver` entry point the editor's Export menu and the
      MCP host use: a preset or `--all`, `--content-only --platform <name>` for an Android app's
      assets, and the template subcommands (`--template list|import|create`, the created bundle
      carrying its icon and the linked plugins' packages). MEASURED END TO END: over the seeded
      scratch project it staged a Win64 dist from the host template, 11 assets packed, 140 files
      staged and the 450-variant shader pack, and `--template list` found the host build. WHETHER
      THE EXPORTED GAME RUNS IS THE USER'S CHECK, as every visual one is.
- [x] `Tools.Mcp` (155 code, 0 tests; measured 155 code lines over 2 files, 204 in C# over 2).
      COMPLETE. The headless MCP server over stdio: the log capture installed FIRST so `log_read`
      sees the whole run, the stderr mirror beside it (stdout is the wire), the pipeline composition
      root, the path policy (the standard folders, the folder it started in, the data root and each
      `--allow-path`), then the engine surface from `EngineTools` plus this host's own
      `project_create` and `project_open` and `host_info`. MEASURED ON THE WIRE, not by a suite, as
      the Beef had none: an `initialize` answers as `engine-mcp 0.1.0-dev`, `tools/list` serves 46
      tools (the 43 of `EngineToolCount`, `host_info`, and the two project tools), and a
      `project_create` + `project_open` + `project_info` + `asset_list` run scaffolded a project,
      opened it and listed its 8 seeded assets. A path outside the allowed folders is refused by
      name, which is the gate `Editor.App.Tests` covers for the editor's host. THE SCRIPT TOOLS ARE
      GONE with the scripting decision: `script_api` over the pipeline script surface, and
      `script_validate` and `script_create` beside it, have nothing to serve here. The Beef's
      `StderrLogger` overrode `LogMessage`; the port's `BaseLogger` calls its subclass through
      `WriteFormatted` with the line already built, so that is what this one overrides.
- [x] `Tools.Editor` (11 code, 0 tests; measured 11 code lines in one file, 10 in one C# file).
      COMPLETE: one call to `EditorMain.Run`, as the player's desktop entry is one call to its
      boot, now that `Editor.Main` is in.

## Block 7, the plugins: 7 of 21 rows (57,246 lines over 365 files; 5 rows blocked, 3 dropped)

The packages beside the engine: a plugin is the PROJECT'S code, linked as its four parts (the
foundation its every part shares, the engine part, the cook and the editor part), carrying its own
`Plugin.xml`. The host they load into is in: `PluginRegistry`, `PluginPart`, `PluginHost` and
`EnabledPlugin` landed with `Foundation.Runtime`, and `Integration.Plugins` checks a package reads
and cooks, so a ported plugin has somewhere to be.

A PLUGIN'S ASSEMBLIES KEEP THE PLUGIN'S NAME, not the engine's: `Dialogue.Foundation` with the
namespace `Dialogue`, as the Beef's projects were named, because a package's namespace is what a
game's own code names. The engine's `Diligent.` prefix would say the engine ships them.

TWO PLUGINS WERE BLOCKED on a dependency the port had not taken, and DECISION 39 SETTLED BOTH:
native Recast and native cimgui, bound as the other twenty dependencies are. Both bindings are in
(`recastnavigation-Net` and `cimgui-Net`, in the native bindings table), so neither plugin is
blocked any longer:

- `Navigation` (6,730 over 62 files) is Recast and Detour's: the mesh, the builder, the query and
  the crowd are the wrapper's, and the binding they need exists now. ITS FOUNDATION IS IN (the
  row below), and so are its Engine, Pipeline and Editor rows: the plugin is DONE, and the dev
  samples and the WebScene trio that waited on it are queued.
- `Imgui` (1,001 over 5 files) is DONE, with its binding: see the row below. It is the debug
  overlay rather than anything a game ships, and nine dev samples drive their knobs through it.

`AngelScript` (6,979 over 25 files) is NOT a hold but a DROP, with the scripting decision: it is
the language plugin, and the port has no script surface for it to provide.

THE THIRTEEN PORTABLE ROWS are Dialogue's five (7,902 over 23 files), Particles' four (10,676 over
105) and Terrain's four (23,958 over 145), smallest plugin first; each row's own `.Tests` sibling
counts with it, as every other block's does. Imgui's one row is in as well, which makes fourteen,
and Navigation's four make eighteen; the three dropped are AngelScript's.

- [x] `Navigation.Foundation` (1,654 code, 1,098 tests; measured 1,654 code lines over 18 files
      and 1,098 test lines over 7, 2,459 over 18 C# files and 1,357 over 7, 27 cases). COMPLETE,
      with decision 39's Recast binding under it: THE PART THAT IS THE WRAPPER. The bake (a
      triangle soup and an agent profile in, a tiled navmesh blob out), the blob format with its
      row major tile records, the loaded mesh, the queries over it, and the crowd that steers on
      it.

      FOUR DIVERGENCES, each forced by the language. The spans cannot cross a lambda, a `ref
      struct` not being capturable, so the parallel tiled bake PINS the geometry once and hands
      its workers pointers into it, which is sound because the input is read only to every tile
      and is what keeps the per tile determinism the suite checks. `Result<void, ErrorCode>` is
      the port's plain `Result`, as in the swap chain. The agent handle's `typealias` is a
      `global using` in an `Aliases.cs` the consumers LINK, since a global using stops at the
      assembly that declares it, exactly as the RHI's handles do. And the cooked zone's blob is
      a FIELD rather than an auto property, which DLG0003 says out loud: a generated serializer
      body walks fields, and a property's value would quietly not be stored.

      The 27 cases are the Beef's, and the heavy ones are heavy on purpose: the bake is byte
      identical across runs AND across the parallel flag, one tile regenerated alone is byte
      identical to the one the full bake produced, a patched blob equals a full rebake of the
      same edited geometry, a 17 by 17 grid (289 tiles, more than the 256 a fixed 14 poly bits
      allowed) loads and paths, a tile claiming more polys than its grid's refs address is
      refused by both a load and a partial rebake, two agents crossing head on both arrive
      without passing through each other, and a cooked zone binds through a real manager and
      answers queries. Bounds clip the grid to the region baked, which is what keeps a level's
      2000 unit ground plane from making a grid a hundred tiles a side.

- [x] `Navigation.Engine` (1,250 code, 995 tests; measured 1,250 code lines over 13 files and 995
      test lines over 5, 1,433 over 14 C# files and 1,123 over 4, 17 cases). COMPLETE: the
      runtime half. A zone component (its bake profile and the cooked navmesh it loads), an agent
      component whose order methods write INTENT the tick consumes, the per scene system that
      builds one crowd and one query per zone and steers every agent through it, the debug
      overlay over the LIVE navmesh, and the subsystem that watches the scenes for it.

      FOUR DIVERGENCES. The scene settings block is a CLASS, by decision 32, so the settings seam
      hands it over as an object and a property write lands in the live one; the Beef's
      `[Reflect(.Type | .NonStaticFields)]` is a plain `[Reflect]`, the generated catalog
      describing every public member. The catalog itself is a FILE THE PORT ADDS
      (`NavigationReflection.cs`, the fourteenth C# file against thirteen Beef ones), carried into
      whatever host loaded the plugin by the domain's reflection facet (decision 37), which a host
      cannot do for itself since it was built before the plugin. The script surface is GONE with
      the scripting, as every other plugin's is, and so is its 46 line suite: the four remaining
      test files are the Beef's four others. And the subsystem's watched scene count is reached
      through `InternalsVisibleTo` where the Beef said `using internal Navigation`.

      A component is reached by `ref` through its manager rather than held as a pointer across
      updates, which is what the suite's helpers do (`Agents(scene).Edit(entity)` to write,
      `.Get(entity)` to read). ONE BUG THE PORT INTRODUCED AND THE SUITE CAUGHT: the run helper
      took `EntityHandle until = default` for "no agent to watch", and `default` on a struct skips
      its parameterless constructor, so the sentinel read as entity nought and eight cases threw
      on a component that was not there; it is nullable now.

      The 17 cases are the Beef's: a crossing, a re-bake reloaded mid run (the use after free
      ASan reported without the rebuild), a scaled zone placed rigidly, live speed and an arrival
      ring, the warnings an agent or zone that cannot navigate writes, a zone's agent limit, two
      legacy records, a warp, a velocity drive, avoidance on and off and turned off live, a late
      agent joining the crowd a destroyed one left, a freed slot before a rebuild, and a target
      off the navmesh that finishes as failed. The Pipeline part's load case lives here too,
      following terrain's: a Cook host loads a plugin's Engine part beside its Pipeline one.

- [x] `Navigation.Pipeline` (194 code, 182 tests; measured 194 code lines over 6 files and 182
      test lines over 2, 282 over 6 C# files and 162 over 2, 3 cases). COMPLETE: the authoring
      half. The zone asset, whose baked navmesh travels in a `navmesh` SIDECAR rather than inline
      (the envelope can be text, and a navmesh in it would be megabytes every project open
      parses), the storage that keeps envelope and sidecar in step, the cook that turns the two
      into the product the runtime binds, and File > New's zone, which is written through the
      storage so a zone cooked before it is ever baked has the stream the builder's scan names.

      ONE DIVERGENCE: a sidecar stream is released by hand in a `finally` rather than with
      `using`, because `IStream` answers where `System.IO.Stream` throws and so is not an
      `IDisposable` itself. The 3 cases are the Beef's 3, the chain case among them: a bake into
      an asset, cooked into a product, bound through the factory and pathed across, in one case on
      purpose, since a blob that survives the cook but arrives unreadable is a zone nothing can
      walk and only the query at the end says which.

      ONE FINDING, and it was the plugin's manifest rather than any of this: `Plugin.xml` carried
      the BEEF's stable id for the manifest type in its `dataVersions`, the port's own id being a
      hash of the port's name, so `PluginManifest.Read` refused it and a host answered Internal
      before any part of the plugin ran. The ported plugins' manifests were all corrected as they
      landed; IMGUI'S WAS NOT, and nothing in its suite would have said so, so the navigation
      suite is what found it. Both ids are corrected here, and Imgui.Engine.Tests gains the one
      case the port adds over the Beef's six: its shipped manifest reads and names its parts.

- [x] `Navigation.Editor` (509 code, 837 tests; measured 509 code lines over 8 files and 837 test
      lines over 3, 720 over 8 C# files and 985 over 3, 15 cases). COMPLETE, and with it the
      WHOLE navigation plugin: the Bake Navigation flow (the scene's static geometry inside a
      zone's box, from every system that answers AsStaticGeometrySource and never a render mesh,
      collected into zone local space, baked, and written into the zone asset's sidecar), the
      partial rebake that patches only the tiles an edited region touches, the Preferences toggle
      for the parallel bake, the zone's extents gizmo, the inspector's Bake Navigation action and
      the `navigation_bake` MCP tool on a scene page.

      TWO DIVERGENCES. `DescribeBake` RETURNS a string where the Beef appended into one the
      caller owned, which is what the rest of the port does with text. And a component is read
      through `Unsafe.IsNullRef` on the `ref` its manager answers with, where the Beef compared a
      pointer against null: the editor paths ask for a zone by entity, and an entity that has no
      zone is the case each of them turns on.

      The 15 cases are the Beef's 15: ten over the bake (a slab collected and a loadable asset
      written, a zone sharing a scaled entity with its ground, a bake that makes nothing keeping
      the last navmesh, a ground wider than the zone bounded to the zone's box, only static solid
      bodies baked while a car, a lift, a trigger and a bare mesh are not, terrain contributing
      its surface, a ramp walked, a cliff splitting the mesh, the message asking for a cook, and a
      zero cell size refused with the reason) and five over the editor surface (the gizmo, the
      inspector action, the preference section, the Preferences tab, and the tool from no project
      through no asset and a wrong entity to a baked zone and a refusal while the page
      simulates). The Beef's headless scene page is copied into the suite as the Beef copied it:
      a private harness is not a published type.

      THE INTEGRATION CASE THIS ROW UNBLOCKED LANDS WITH IT: `Integration.Plugins`' navigation
      editor session (120 Beef lines, 172 C# over 1 file, 1 case), where opening a project that
      enables the plugin adds the Navigation tab, the gizmo, the Bake action, the tool and the
      run's subsystem, and closing it takes each back. Its parts are linked by running their
      module constructors, as the dialogue plugin's are: a C# part registers from a
      `[ModuleInitializer]`, which has not run for an assembly nothing in the suite has touched.

- [x] `Imgui.Engine` (918 code, 84 tests; measured 918 code lines over 4 files and 84 test lines
      over 1, 1,069 over 4 C# files and 132 over 2, 7 cases). COMPLETE, with decision 39's cimgui
      binding under it: the debug interface as a subsystem, and a Dear ImGui renderer on the
      engine's own RHI rather than one of the stock backends. Where the application has a render
      subsystem the interface is one of its screen overlays, drawn over the game's screens and
      turned with the window on a pre-rotated swapchain; an application without one calls Render
      after its scene, which draws onto the frame's target in a pass of its own that LOADS what is
      already there. Self contained on purpose, with its own shader host, so that an overlay used
      to debug the renderer does not depend on the renderer's shaders.

      THREE DIVERGENCES, each forced rather than chosen. The web's re-record window for the font
      copy is a RUN TIME `OperatingSystem.IsBrowser()` where the Beef had `#if BF_PLATFORM_WASM`,
      as the rest of the port does. The part is `IDisposable` and disposes the subsystem it owns,
      which is what CA1001 asks of a type holding one and what the Beef's destructor did. And
      `frame.Window.Swap` is checked for null beside the window itself, the C# swap chain being
      nullable where the Beef's field could not say that a device loss had taken it.

      A C bool is a BYTE through the binding (cimgui.Net's own divergence), so the input feed hands
      each held key and button over as 0 or 1. Six of the 7 cases are the Beef's 6, and they are
      the half of the renderer that needs no GPU: the projection a window pixel takes to clip
      space under each of the four turns, and the scissor a clip rectangle becomes on a target it
      may hang off the edge of. What a device would add is the upload and the pipeline, which the
      nine playground samples exercise. The seventh is the port's own, over the manifest this
      package ships: see the Navigation.Pipeline row's finding.

- [x] `Dialogue.Foundation` (483 code, 237 tests; measured 483 code lines over 3 files and 237 test
      lines over 2, 504 over 3 C# files and 321 over 2, 8 cases). COMPLETE. The dialogue plugin's
      own types, shared by its every part: a conversation's compiled steps (fifteen kinds, a
      command's arguments among them), the cast its lines' speakers come from (a speaker's moods,
      portraits, clips, voice and the level entity that plays them), and the plugin's project
      settings, twelve rows in Project Settings.

      THE COOKED RECORDS ARE GENERATOR SERIALIZED, as every cooked record in the port is: the
      Beef wrote each `Serialize` body by hand with its own keys, and here `[Serialized(1)]` over
      fields has the generator write it. That is a DIFFERENT WIRE from the Beef's and deliberately
      so, version 1 being the port's own as `BehaviorClassSource`'s is: a project's dialogue is
      cooked from its text, so it is reproduced rather than migrated.

      THE STEP'S KIND IS STILL CLAMPED ON READ. The Beef's hand written body did it inline, and
      the port does it in `AfterRead`, with a case of its own: a step whose kind byte is not one of
      ours reads as `End`, so a file from a newer cook stops rather than running a statement this
      engine does not know.

      A list that serializes is a FIELD, not an auto property: the generator walks fields, and its
      DLG0003 says so rather than silently dropping the value. The settings keep their hand written
      body, since a plugin's entry is read through `EnabledPlugin.ReadSettings` over `ISerializable`
      and the Beef's keys are what a project file already holds.

- [x] `Dialogue.Pipeline` (2,416 code, 1,452 tests; measured 2,416 code lines over 4 files and
      1,452 test lines over 5, 3,206 over 4 C# files and 1,038 over 4, 26 cases). COMPLETE but for
      the runner's cases, which are Dialogue.Engine's (below). THE DIALOGUE FORMAT AND THE COOK:
      the parser (a conversation's lines, choices and ifs compiled to a flat step list with its
      jumps resolved, the built-in statements, and a declared command matched against its form),
      the checks the parser cannot make (every speaker, mood, clip, flag, asset, action, entity and
      jump against the project), the three asset types the project authors with their builders, the
      `.dialogue` importer, File > New's creators, and the part that registers all of it.

      THE FORM MATCHER IS THE HEART of it: an argument takes the FEWEST words that let the rest of
      the form match, so `give item Apple 3` reads the count and `give item Brass Key` does not, and
      a quoted word is never a form's literal word. Ported as it was, backtracking and all.

      A PARSE ERROR IS A STRING OUT, not a `String` filled in: `ParseCommandForm(text, form, out
      string error)` where the Beef took a caller's buffer, and `IDialogueAssets` answers a name
      and a type instead of appending to one, since a C# string is a value and the buffer bought
      nothing. The level reader keeps its identity contract: the SAME list object for a level it has
      already loaded, which a case checks, because that is how the cook knows it loaded once.

      `IDialogueAssets.TypeOf` IS `AssetTypeOf` here: CA1716 refuses an interface member named for
      a reserved word, since a caller in another language cannot spell the override. The reader
      delegate answers `Result<string>` rather than a bool and a buffer.

      THE MANIFEST IS AN EMBEDDED RESOURCE. The Beef read `../Plugin.xml` at compile time
      (`Compiler.ReadText`), which C# has no counterpart for, so the part embeds the package's own
      file and reads it on first use: one file still, the package's, rather than a copy of its text
      in the code. The naming follows what the game package generator already emits,
      `<Plugin>.<Kind>.Plugin.xml`. The part registers from a `[ModuleInitializer]`, as every C#
      part does, with CA2255 suppressed where `PluginRegistry` says why.

      THE RUNNER'S SUITE STAYS BEHIND: `DialogueRunnerTests` (496 lines) is in this project in the
      Beef because the parser it compiles its conversations with is here, but what it tests is the
      engine part's runner. It is left in the tree against the `Dialogue.Engine` row rather than
      ported into a project that cannot run it.

- [x] `Dialogue.Engine` (2,171 code, 496 tests; measured 2,171 code lines over 6 files and the
      runner's 496 test lines, 2,690 over 5 C# files and 526 in one, 9 cases). COMPLETE. The
      plugin's RUNTIME: the runner that plays one conversation at a time (a line until it is
      advanced, a choice until an answer is chosen, a `wait` for its time, staging and commands
      told to wait, a command that leaves ending it with its place kept), the run's own host for it
      (the files and casts loaded and held, the flags and the resume record in the run's save, the
      staging in the scene, `{Action}` filled from the player's bindings, and the notices on the
      run's bus), the plugin's stock dialogue box, and the sequence track that shows lines on a
      timeline.

      THE SCRIPT FACADE IS DROPPED, and with it the whole script surface this part published:
      `DialogueFacade` (75 lines, the `Dialogue` service a script called), the idle facade a script
      outside every run found, and `AddScriptTypes`. A behaviour reaches the runner as a run
      service (`run.Get<DialogueRunService>()`), so there is nothing to wrap. The notices are plain
      classes: no `[ScriptPayload]`, no weak slot, and the bus no longer owns and frees the payload
      it delivered, since the collector does.

      THE STAGING GOES STRAIGHT TO WHAT THE FACADES WRAPPED, which is this row's one real piece of
      new code: `AnimationFacade` and `AudioFacade` are gone with the scripting, so a one-shot goes
      through the scene's animation managers (the graph's when the entity has a graph, else the
      skeletal animator's, which is the dispatch the facade did, kept in one `OneShots` helper) and
      a sound through the run's `RunAudio`. A weak reference to a scene is a
      `WeakReference<Scene>`, where the Beef took a script weak handle.

      The box's typing counts CODE POINTS, which in UTF-16 means every char that is not a low
      surrogate, where the Beef counted UTF-8 lead bytes; `DialogueStockBox.Request` is the top
      level `DialogueBoxRequest`, since a public nested type is what CA1034 refuses. The host's
      destructor becomes `Detach`, called when the run stops, and it releases the resource holds
      the run took as well.

      THE RUNNER'S SUITE CAME ACROSS WITH THIS ROW, out of the Beef's Pipeline.Tests project and
      into `Dialogue.Engine.Tests` where what it tests lives, referencing the cook for the parser
      alone: nine cases over the lines, choices, branches, flags under the settings' prefix, the
      waits and staging, a command that waits and one that leaves, jumps within a file and into
      another, resume after a load and after a patch to the conversation, a second play refused, a
      stop, a host that answers at once, a line shown on its own, and a file replaced mid
      conversation.

- [x] `Dialogue.Tooling` (308 code, 0 tests; measured 308 code lines in one file, 420 in one C#
      file). COMPLETE. The plugin's two AGENT TOOLS, which every MCP host serves while the plugin
      is loaded: `dialogue_validate` runs the cook's checks over one dialogue file or every one in
      the open project without cooking, each problem with its line and severity, and
      `dialogue_read` gives a file's conversations as the cook reads them (the lines with their
      ids, the choices and their answers, the commands with their arguments, the jumps, and the
      flags each conversation reads and writes). Writing stays the text's, then validate.

      The tools come across as they were, on `McpPluginServices.AddTools` and the port's
      `ToolOutcome` handlers; the source reader answers a `Result<string>` as the cook's does, and
      the `asset` argument goes through `McpTools.ArgString`. The engine tool count is untouched:
      a plugin's tools are not the engine's.
- [x] `Dialogue.Editor` (835 code, 0 tests; measured 835 code lines over 2 files, 992 over 2 C#
      files). COMPLETE. The plugin's three PAGES: the dialogue file's text page, which colours the
      text as dialogue, checks it as the cook checks it a moment after each edit (the problems in
      the list and on their lines), outlines its conversations and PLAYS one in the open scene
      page's Simulate through a runner of its own in the stock box, with a pane saying what the
      conversation waits on; and the cast's and the dialogue assets' pages, each a list of items
      beside a grid that shows the chosen item's fields from reflection, with an add, a remove and
      a search.

      The item rows go through `FieldPropertySource`'s OBJECT resolver, where the Beef handed it a
      pointer to the item (`Internal.UnsafeCastToPtr`): the port's source takes the live object and
      applies a change to it, which is the same edit without an address. A page's destructor
      becomes `Detach`, and the preview's teardown calls the run host's own `Detach` where the Beef
      deleted the service. The pages reach the preview's host through `HostServices`, since `Host`
      is the runner's own protected hook here.

      THE WHOLE DIALOGUE PLUGIN IS IN with this row, and no `.bf` is left under
      `Code/Plugins/Dialogue`: its foundation, its cook, its runtime, its tools and its editor,
      7,902 Beef lines over 23 files as 9,697 C# lines over 22 files, with 43 cases over the
      format, the checks, the levels and the runner. What the plugin DROPPED with the scripting is
      recorded in its rows: the script facade and the script surface.

- [x] `Particles.Foundation` (3,675 code, 1,916 tests; measured 3,675 code lines over 64 files
      and 1,916 test lines over 9, 4,342 over 65 C# files and 2,154 over 9, 79 cases). COMPLETE.
      The particles plugin's own types: the value types (ranges sampled by ONE factor, the eight
      key curves over Core's keys and gradients, the emission shapes, the flipbook grid, the trail
      settings and the sub-emitter link), the structure of arrays the state lives in, the modules
      (seven initializers, twelve behaviours and the analytic collision), the emitter's timing,
      the system's per frame loop, an effect of systems with its instance, and the cooked effect
      with its polymorphic wire.

      A CURVE'S KEYS ARE AN INLINE ARRAY (`Buffer8<CurveKey>`, Core's own), where the Beef wrote a
      fixed sized array field: the curve stays a VALUE, which is the reason its comment gives for
      the fixed cap, and the keys travel as a span rather than through a pointer to the field. The
      collision behaviour's shapes are `Buffer4<T>` the same way, and its constructor sets each
      element to its own default, since an inline array leaves them zeroed and a zeroed plane has
      no normal.

      THE UPDATE CONTEXT IS A REF STRUCT WITH A REF FIELD, where the Beef held a `Random*`: every
      module in one update draws from the system's one generator, so a system with a seed replays
      exactly, and nothing copies it. The context is made per update and passed down, never
      stored, which is what lets it be a ref struct at all; `HasRng` stands where the Beef could
      read a null pointer.

      A CPU STREAM HANDS OUT SPANS, not a pointer: `Data` for the whole array and `Slice(count)`
      for the live prefix, with the indexer by reference as before. The sub-emitter's
      deterministic probability gate reads the position's bits through `BitConverter`, where the
      Beef took the address of a local float.

      The lists the trail state needs are grown by a `Resize` helper, since C#'s List has none,
      and the module registry names `CollisionBehavior` by hand for the same reason the Beef did:
      it describes itself rather than carrying the attribute the generator reads.

      A DEFECT FOUND LATER AND FIXED: THE 18 `[Reflect]` TYPES HAD NO MARKING AT ALL. The Beef
      marked the effect, its systems, the emitter and its shape, the curves and the ranges, the
      sub-emitter link and the seven modes, and the port dropped every one of those attributes,
      so none of them reached a generated catalog and the plugin had none to collect them. The
      editor's rows and the agent tools read the compile time surface, not the runtime's
      metadata, because the player is NativeAOT and its trimmer answers only for what some code
      names: a particles plugin in a player would have described nothing. The attributes are back
      on all 18, `ParticlesReflection` is the plugin's `[ReflectCatalog]` (which is why 64 C#
      files became 65), and the Foundation's suite checks that every marked type reaches the
      catalog, that a system's authored members and its methods come with it, and that a mode's
      cases arrive by name.

- [x] `Particles.Pipeline` (263 code, 356 tests; measured 263 code lines over 5 files and 356
      test lines over 2, 340 over 5 C# files and 372 over 1, 6 cases). COMPLETE but for its part's
      one case (below). The authored effect asset (a DISTINCT type from the cooked resource, with
      its own envelope at version 1 and a legacy reader for the layout before it), the builder
      that bakes one into the other by cloning its polymorphic modules through a serializer and
      resolving each system's edit time texture PATH into the cooked texture's identity, File >
      New's creator with the default fountain, and the part that registers all of it.

      EVERY PLUGIN'S `Plugin.xml` NEEDED ITS MANIFEST TYPE ID REHASHED, which this row found: the
      package manifests on disk carry the id of the Beef's `Sedulous.Runtime.PluginManifest`
      (17008328439509122599), and the port's manifest is `Diligent.Runtime.PluginManifest`
      (13266092865125265507), so `PluginManifest.Read` REFUSED every one of them and no host could
      have loaded a plugin at all. Each package is rehashed with its own rows, which by the
      Navigation.Editor row leaves only AngelScript's (dropped with the scripting) and
      `NativeSample`'s, a sample's own package. IMGUI'S WAS MISSED when its row landed and the
      navigation rows found it, which is why `Imgui.Engine.Tests` now has a case over the file it
      ships. It is the one place a type id reaches a SOURCE file rather than cooked content, which
      is why open question 5 did not cover it.

      THE PART'S OWN CASE WAITS FOR `Particles.Engine`: a Cook host loads a plugin's Engine part
      as well as its Pipeline one (HostRole.Loads), and the manifest lists an Engine part, so a
      load of the plugin is refused until that part is in the build. The ported case is held for
      the Engine row rather than committed red; what it checks (the builder and the creator
      arriving and leaving with the plugin) is unchanged.

- [x] `Particles.Engine` (2,082 code, 592 tests; measured 2,082 code lines over 15 files and 592
      test lines over 4, 2,486 over 14 C# files and 666 over 4, 13 cases, the Beef's 11 plus the
      Pipeline part's held one and its own layout check). COMPLETE. THE PLUGIN AT RUNTIME: the
      component and its manager, the renderer, the subsystem that registers it, the domain and
      the part. The manager simulates each attached effect in `PostTransform` (so a prefab
      spawned and placed this frame bursts where its entity IS, not at the origin), CLONES the
      cooked effect per component rather than sharing live particle state, holds what it
      attached until the component goes, drives playback per entity (play, stop, pause,
      restart), takes its camera from the scene's primary one, and extracts billboards, trails,
      meshes and a light per particle into the frame's `ExtractedScene`, decoding each authored
      sRGB colour as it leaves the simulation. The renderer mirrors `SpriteRenderer`: three bind
      group layouts (the view's dynamic block, texture and sampler, the scene depth for soft
      particles, sampled `UnfilterableFloat`), a billboard pipeline over 3 groups and a trail
      one over 2, a pipeline cache per blend mode, the quad and identity trail index buffers, a
      generated soft dot for an effect naming no texture, and rings sized from the frame's own
      SUM so a heavy frame grows them once.

      FOUR DIVERGENCES, all mechanical. The manager's visitor takes `ref` and the owner where
      the Beef took a pointer, so the suite reaches a component through its entity rather than
      holding it. `AddSceneManager` is static (the composition's row records why), so the part
      calls `EnginePluginServices.AddSceneManager` through the service it found rather than on
      it. The scratch the extraction borrows comes from array pools and is handed over as
      `ReadOnlyMemory<T>`, the seam the render data already took. And THE SCRIPT SURFACE IS GONE
      with the scripting: the Beef published a `scene.Particles` facade and the component to
      every script surface, and its case went with it; a behaviour reaches the manager as a
      scene system instead. `ParticlesFacade.bf` is removed unported for that reason, which is
      why 15 Beef files became 14.

      THE PIPELINE PART'S HELD CASE LANDS HERE, in `ParticlesEnginePartTests`, since a Cook host
      loads the Engine part beside the Pipeline one: both parts' arrive-and-leave cases now run
      in the one assembly, and the Pipeline row's note is answered.

- [x] `Particles.Editor` (1,263 code, 529 tests; measured 1,263 code lines over 5 files and 529
      test lines over 1, 1,663 over 5 C# files and 546 over 1, 11 cases, the Beef's 11). COMPLETE,
      and the particles plugin with it. THE EFFECT'S PAGE: the systems a tree (each its emitter,
      its initializers, its behaviours and its sub-emitters), the chosen system's rows read off
      its fields, the live preview beside them, and the thumbnails. A row's value is its own undo
      step so the running preview keeps going, while a list's change or a system added or removed
      is the whole asset's; the preview simulates the authored effect itself, starts again only
      when the modules or the systems change (the count the suite measures), and binds a clone of
      the references for drawing alone. The part adds the page and the thumbnail generator where
      the editor offers its services, and takes both out again.

      TWO REAL DEFECTS THIS ROW FOUND AND FIXED, both in work already landed.
      A PARTICLE CURVE HAD NO WORKING ROW AT ALL. `FieldPropertySource` reads a curve's or a
      gradient's fixed-size part as a `T[]` field (its own suite says so), which is what the
      Beef's `CurveKey[8]` became in the ported editor's test types. But a particle curve is a
      VALUE that must copy with its keys, so `ParticleCurveFloat` keeps them in a `Buffer8`
      inline array, where reflection sees one field: the first element. Reading gave no keys,
      MaxCount came back nought and a write did nothing. The buffers now answer for the whole of
      their storage through `IInlineBuffer<T>` (Capacity, ToArray, Fill, worked on a BOXED value,
      which is all reflection hands back), and the field source reads and writes a part through
      an array or a buffer, whichever it finds. Cases for both: `FixedListTests` for the buffers,
      and the field source's own suite over a curve and a gradient kept inline.
      AND THREE OF A SYSTEM'S AUTHORED MEMBERS HAD NO ROW. `Emitter`, `MaterialRefs` and
      `SubEmitters` were ported as get-only properties where the Beef had fields; the field source
      walks fields, so the emitter's rows, the material slots and the sub-emitter list were all
      missing from the page (the page's paths name them). They are fields again, which is what the
      Beef had, and the Foundation's reflection case now checks all three rather than reading
      MaterialRefs as a property.

      THE SOURCE FOLDER IS FLATTENED: the Beef kept three of these five files under
      `src/Particles/` and two beside it, the subfolder being the namespace the project already
      has, so all five sit at the project's root here. And `Stop` is `StopPlayback`, as every
      other playback page's is (CA1716 refuses the Beef's name on an interface member).

### Block 8: `Plugins/Terrain` - COMPLETE

The engine's official terrain package, and the largest plugin: 21,956 lines over 145 files. Every
row of it is ported, the Foundation through the Editor, and no Beef source of it is left.

- [x] `Terrain.Foundation` (2,657 code, 2,471 tests; measured 2,657 code lines over 24 files and
      2,471 test lines over 9, 3,142 over 24 C# files and 2,591 over 9, 80 cases, the Beef's 80).
      COMPLETE. THE MODEL, all of it pure: the cooked terrain and the runtime one, with the
      factory that resolves a terrain's heightfield, splat weights and textures through the SAME
      manager so a reload cascades and an uncooked sub resource leaves its reference unbound
      rather than failing the terrain; the chunk grid over a heightfield, 64 quads a chunk with
      the edges shared, each chunk's own Y range and its hole flags; the quadtree over that grid,
      which culls identically through a bare node span so the renderer works from a frame arena
      copy; the shared 65 by 65 chunk mesh with its skirt twin and a strided index buffer per
      level, plus the holed chunk's own indices under the two hole rules; the top four splat
      weights and their paint, erase and smooth brushes; the painted vegetation mask and its
      brushes; and the deterministic per chunk scatter with the distance fade, the prop stamp and
      the chunk touch mapping.

      FIVE DIVERGENCES, all mechanical. The quadtree node's four child slots are a `Buffer4`
      inline array, which keeps the node the plain VALUE its own comment requires: a C# array
      field would put them on the heap and share them between copies. The tree reads each node
      back out of its list after recursing, since a node is a value in that list and the child's
      build appends to it. The brushes' kernel is a VALUE a caller loops over, `BrushKernel`,
      where the Beef's VisitBrush took a callback: a brush body holds spans into the raster, and
      a span cannot be captured by a lambda; the mask's brushes use that same kernel, which the
      Beef's own comment said they were built on. `EraseInstancesInDisc` trims with RemoveRange
      where the Beef set `instances.Count`. And a cooked record's identity is `StableTypeId`, the
      generator's, rather than a hand written `TypeId`.

- [x] `Terrain.Pipeline` (1,095 code, 1,201 tests; measured 1,095 code lines over 15 files and
      1,201 test lines over 6, 1,271 over 15 C# files and 1,267 over 6, 20 cases of the Beef's 21,
      the part's own load held below). COMPLETE but for that one case. THE AUTHORING SIDE: the
      terrain, splatmap and vegetation mask assets, their three cooks, the two image importers
      and File > New's three creators, with the part that registers all of it.
      The terrain's cook passes its references through and bakes its paint palette into the
      slice major, mip chained arrays the renderer samples: one per map, built ON DEMAND so a
      terrain whose layers all lack normals carries no normal array, each layer that supplies
      none still getting the neutral slice so a sample is uniform, the albedo's mips averaged in
      LINEAR space, and a sidecar whose map the author removed DELETED rather than left to load
      forever. The palette decodes its albedos through the SOURCE database, which is the fix
      recorded in the builder's version history: resolving them against the cooked view casts to
      the wrong type and silently whites out every slice.

      THE PART'S LOAD CASE WAITS FOR `Terrain.Engine`, exactly as the particles plugin's did: a
      Cook host loads a plugin's Engine part beside its Pipeline one, and the manifest lists one,
      so the load is refused until that part is in the build. The ported case will land in the
      Engine part's suite rather than being committed red; what it checks (the three builders,
      the two importers and the three creators arriving and leaving with the plugin) is
      unchanged.

      TWO DIVERGENCES. `TerrainPaletteCook.CookArray` builds the blob in an array and hands it
      over at the end, where the Beef sized the output list and wrote into its pointer. And the
      palette's default texels are `byte[]` read as spans rather than the Beef's `uint8[4]`
      values, since C# has no fixed-size array field to pass by value.

- [x] `Terrain.Engine` (4,735 code, 2,473 tests; measured 4,735 code lines over 26 files and
      2,473 test lines over 7, 6,060 over 27 C# files and 2,743 over 7, 44 cases, the Beef's 44
      less its script surface case plus the Pipeline part's held one). COMPLETE. THE PLUGIN AT
      RUNTIME: the terrain component and its manager, the chunked geo mipmap renderer, the four
      GPU caches under it (height, holes, splat and palette) with the holed chunk mesh cache, the
      vegetation layers with their scatter cache and their capsules, the two subsystems that
      register the drawing, the two domains and the part.
      The manager composes a terrain per frame and extracts the chunk grid, the quadtree nodes
      and the holed meshes a view may need, hands physics the heightfield as static geometry, and
      drops a terrain's GPU caches when its component goes. The renderer uploads ONE 65 by 65
      grid and one index buffer per level, then places and height displaces every chunk in the
      vertex shader from a per chunk uniform and the height texture: resolving holds the camera,
      so it replays the foundation's own chunk extract (the same tested cull and coverage level
      selection the CPU path uses) and emits one indexed draw per visible chunk, with a depth
      prepass, the four shadow cascades and a pick pass sharing the view slot. The vegetation
      manager grows a chunk's scatter under a build budget, keeps an invalidated set drawing what
      it had until its rebuild's turn comes, scopes a regrow to the region or footprint a brush
      reports, buckets an authored prop layer by position, and hands physics a capsule per solid
      instance.

      SIX DIVERGENCES, all mechanical. The extraction copies the chunks, the nodes and the holed
      meshes into per frame pooled arrays handed over as `ReadOnlyMemory<T>` where the Beef put
      them in the frame arena: the render data's borrowed-array seam, which keeps the Beef's
      invariant that a resolve never reads the scene's own lists. The fixed-size array fields are
      inline buffers, as everywhere else in the port: the holed mesh's three per level arrays
      (`Buffer8`), the view block's four cascade matrices (`Buffer4<Float4x4>`) and the render
      data's level thresholds (`Buffer8<float>`). `AddSceneManager` is static, so the part calls
      `EnginePluginServices.AddSceneManager` through the service it found rather than on it. A
      chunk set's instances and a layer cache's materials reach the render data through copying
      `WorldMemory` and `MaterialsMemory` properties, since there is no `CollectionsMarshal.AsMemory`
      to borrow a list as one. The renderer's two pipeline handles are `internal` with
      `InternalsVisibleTo`, which is the port's answer to the Beef's `[Friend]` and what lets the
      suite check that a draw bound a pipeline at all. And `TerrainReflection` is a new file, the
      plugin's one `[ReflectCatalog]` partial, which is why 26 Beef files became 27.

      THE SCRIPT SURFACE IS GONE with the scripting: `TerrainEnginePart.bf` also published the
      terrain component to the process's script surfaces through a `TerrainScriptSurface`, and
      that type and the case that checked it leave with the scripting. A behaviour reaches the
      manager as a scene system instead.

      THE PIPELINE PART'S HELD CASE LANDS HERE, in `TerrainEnginePartTests`, since a Cook host
      loads the Engine part beside the Pipeline one: the three builders, the two importers and
      File > New's three creators arrive and leave with the plugin in the one assembly, and the
      Pipeline row's note is answered. The package's `Plugin.xml` IS REHASHED to the port's
      manifest type id with this row, as the Dialogue and Particles packages were with theirs.

- [x] `Terrain.Engine.Backend.Tests` (2,170 tests; measured 2,170 test lines over 11 files, 2,606
      over 11 C# files, 22 cases from the Beef's 16, the three backend loops split into theories).
      COMPLETE. THE TERRAIN ON A REAL DEVICE, the sibling of `Render.Backend.Tests` and
      `VG.Backend.Tests`: a lit dome covers the view and shades, the scene's own sun is what
      shades it, a ridge casts a cascaded shadow onto the ground and receives it on every
      backend, every backend matches the Vulkan reference, a cut at the dome's centre shows the
      clear colour with the hole mask shaping its rim under Vulkan's validation layers, six
      palette layers render as distinct stripes, painting the weights re-uploads and changes the
      pixel, an unpainted terrain keeps its ramp rather than a white stand in, a base normal map
      makes flat ground directional and plus green leans toward minus Z, a coverage mask reveals
      the base and the layer painted beneath, height blending breaks a fifty fifty tie, and the
      per layer array normal and ORM ride the chunk frame. The vegetation probe closes it: splat
      driven grass draws on the painted half only, thins through the fade prefix and vanishes
      beyond it.

      THE DEFECT IT FOUND, AND IT IS THE REASON THIS SUITE EXISTS: THE TERRAIN WROTE NO COLOUR AT
      ALL. `TerrainRenderer` built its colour targets as `new ColorTargetState[5]` and then
      assigned each `Format`, which is what the Beef wrote; but a C# struct's field initializers
      live in its PARAMETERLESS CONSTRUCTOR, and `new T[n]` never runs it. Every element came out
      zeroed, so `WriteMask` was `None` rather than `All` and the terrain rasterized into all five
      gbuffer targets while writing no channel of any of them: the depth prepass still ran, the
      draws were still recorded, no backend complained, and the frame came back exactly the clear
      colour. The pick pipeline's single target had the same hole, so a click would never have
      picked terrain either. Both are constructed element by element now, and the array is a
      collection expression of `new ColorTargetState { Format = ... }`. The null device suite
      could not have caught it, which is the whole argument for these probes.

      FOUR DIVERGENCES. The backend loops are `[Theory]` cases with one `InlineData` per backend,
      so a box with two of the three reports which one failed rather than skipping inside one
      case. The two fixtures and `ProbeTextures` are `IDisposable` held in `using`, where the
      Beef had destructors. DX12 is refused at RUN TIME by `OperatingSystem.IsWindows...`, the
      port's backend being one assembly with a platform floor rather than a namespace that does
      not exist off Windows. And the Beef's last case, which checked that a `ProbeTextures` never
      given a device still freed its lists (a Beef destructor that returned early skipped the
      fields' deletes), stands here as a case that disposing an unused one twice is a no op.

- [x] `Terrain.Editor` (4,445 code, 2,711 tests; measured 4,445 code lines over 32 files and 2,711
      test lines over 15, 5,628 over 32 C# files and 3,138 over 15, 60 cases, the Beef's 60).
      COMPLETE, AND THE TERRAIN PLUGIN WITH IT. THE AUTHORING TOOLS: five viewport brushes with
      their panels, two asset pages and the splatmap's thumbnails. Sculpt raises, lowers, smooths
      or flattens the shared heightfield (Ctrl+click picks the flatten height); Paint Layers
      stamps a palette layer into the top four weights, erases back to the base or smooths a
      seam, spacing its stamps along the drag unless airbrushing; Cut Holes cuts and fills a hard
      edged disc over the hole plane, its pick taking a cut as surface so a fill lands inside one;
      Paint Vegetation paints a mask plane and tells the manager the footprint it touched, so only
      the chunks under the brush regrow; Paint Props stamps the pure scatter's instances through
      the scene's physics world and erases what stands under the disc, cut ground included. Each
      stroke is ONE undo step over the touched region and ONE registered asset edit, which the
      page's save writes back: an imported heightfield, splatmap or mask becomes embedded (the
      file name cleared, the sidecars the truth) and its dimensions follow the painted raster.
      The Terrain page reads the asset's parallel palette lists as rows of its own, a layer's
      place being its weight channel (added and removed, never reordered; a removal remaps the
      live weights), and offers New Splat Weights at three sizes beside the terrain; the
      Vegetation Mask page, which no Beef editor had before it, shows one density plane at a time
      with the pointer's density read out.

      SEVEN DIVERGENCES. A `VegetationPick` keeps the MANAGER AND THE OWNER where the Beef kept a
      borrowed `TerrainVegetationComponent*`, and a user asks for the component again through
      them, to read with `Get` or to write with `Edit`: that is the port's answer for a component
      that is a value its manager owns, and it is what the Beef's own comment about not holding
      the pointer across frames was asking for. The stroke commands HOLD their reference without
      retaining it: a Beef command forgot its retain in a destructor, a C# command has no
      deterministic teardown, and the collector keeps what the reference points at reachable while
      the command sits on the stack. A brush's blocked query and a stroke's regrow notice are
      `Func` and `Action` rather than owned delegates. The two pick helpers take the hole rule as
      a flag through one `QueryRay` helper, since the analyzer asks for an `out` to be inlined and
      a ternary over two calls cannot be. The mask page carries `[SuppressMessage(CA1001)]`, as
      the ported animation graph page does for the same reason: its plane choice is a GUI node the
      bar owns, and a page is closed through OnClose rather than disposed. The page reads the
      asset through reflection, so the suites that open one carry
      `[RequiresUnreferencedCode]`, which the editor is never trimmed under. And the test fixtures
      are `IDisposable` held in `using`, as every other ported bed is.

## Block 9, `Integration`: 4 of 7 rows, and most of two more (9,719 lines over 39 files; 1 row dropped)

The suites whose stories cross the collections, which is why they are here rather than in any one
module's bed: each joins what two or more collections agree about, and neither side can see the
join alone. They run last, after what they check.

`Integration.GuiScript` (929 over 4 files, 11 cases) is DROPPED with the scripting: it is the GUI
driven from script, and there is no script host to drive it.

- [x] `Integration.Composition` (0 code, 106 tests; measured 106 test lines over 2 files, 134 over
      2 C# files, 2 cases, the Beef's 2). COMPLETE. The engine's resource factories joined to the
      pipeline's builders: every cooked form a factory description names is a registered
      serializable that some builder produces, which is the runtime to asset link the scene
      format's references ride on, and behaviours update before every system of a composed scene.
      THREE DIVERGENCES. The counts are the port's, not the Beef's: 28 descriptions and 29 cooked
      forms where the Beef had 29 and 30, the missing one being the script project assembly's,
      which goes with the scripting. A description SAYS whether it reads an authored record
      (`ResourceFactoryDesc.AuthoredRecord`), so nothing is constructed to find out, where the
      Beef made every factory that needed no service and asked it. And ONE cooked form has no
      builder, which the case states by name rather than tolerating silently:
      `BehaviorClassSource`, cooked from a game's own C# project, is the greenfield
      `Editor.Behavior` row, so when that cook lands the exception goes with it. There is no
      teardown either, since registration here is idempotent and global.
- [x] `Integration.Shaders` (0 code, 390 tests; measured 390 test lines in one file, 567 in one C#
      file, 2 cases, the Beef's 2). COMPLETE. The surface equivalence probe: a built in material
      rebuilt as an AUTHORED SURFACE renders the same frame on a real device, wind and shadow
      included, and a masked surface's shadow runs its cut out under validation. It crosses the
      shader system, the material system, the surface cook and the renderers, and it is the one
      suite that can say the two paths agree, since each half alone only says it drew something.
- [x] `Integration.ShaderBlocks` (0 code, 873 tests; measured 873 test lines over 2 files, 1,338
      over 2 C# files, 5 cases, the Beef's 5). COMPLETE. Every engine constant block read out of
      what DXC actually compiled, member by member, against the C# mirror the renderers upload:
      58 block and stage pairs over the view, the instances, the lights, the probes, the decals,
      the sky, the IBL, the clusters, the whole post chain, the sprites, the particles, the terrain
      and the vector graphics, plus the built in materials against what `MaterialBuilder` laid out,
      the wind effect against the table the cook recorded, and the renderers' mirror sizes. ONE
      DIVERGENCE: THE OFFSETS ARE ASKED OF THE RUNTIME, where the Beef wrote `offsetof` at compile
      time. C# has no such operator, and `Marshal.OffsetOf` over a `nameof`ed field asks the same
      question with the field name still checked by the compiler, so a renamed field breaks the
      build rather than the run. The reader itself is the Beef's: the SPIR-V debug names and
      member offsets, read straight out of the blob.
- [x] `Integration.TextureCompression` (0 code, 605 tests; measured 605 test lines over 5 files,
      738 over 5 C# files, 6 cases from the Beef's 2). COMPLETE. Block compressed textures end to
      end: encoded by the compressor, uploaded through the runtime's block aware layout, sampled
      by a real shader on a real device and read back, in BC1, BC5, BC7, BC6H and ASTC where the
      device has it, plus the padded row pitch case the Beef port found. TWO DIVERGENCES. A THEORY
      PER BACKEND where the Beef looped over Vulkan, WebGPU and DX12 inside one case, so a box
      with two of them reports which one failed; that is why six cases stand for the Beef's two.
      And the fixture is the terrain probe bed's, which already answers for the three backends and
      skips with a reason where a device or the shader root is missing.
- [~] `Integration.Plugins` (0 code, 2,755 tests over 7 files, 31 cases). THE DIALOGUE HALF IS
      IN: 1,530 of those lines over 4 files, as 1,636 over 6 C# files, 12 cases from the Beef's
      14. The plugin linked as the engine's hosts link it, with its four parts and its manifest's
      checks; a project that enables it loading it, its settings read into its type, its domain in
      the composition, a runner in every run whose flags live in the run's save, and all of it
      taken out again as it unloads; the runner staging a conversation in a run's scene (the fade
      claimed and let go, a sequence bound to the cast's entity or to what the game bound, a
      sequence's line track holding until it is advanced, the stock box on a real GUI); its assets
      cooked through the standalone MCP host's tools, with its own `dialogue_validate` and
      `dialogue_read`, its settings read and set over the wire, and File > New's three creators;
      and its pages in an editor session, the cast's list editing, the text page's problems,
      outline and preview. Beside it, `PluginDataTests` (2 cases, the Beef's 2): the official
      packages' Data/ clash with nothing, and a host lays each linked plugin's from its checkout.

      FOUR DIVERGENCES, and a defect this suite found. A part registers from a
      `[ModuleInitializer]`, which the runtime runs before the first use of its assembly, so a
      suite that reads `PluginRegistry.Parts` asks for each part's module constructor by name
      (`PluginParts.Link`) where a Beef part registered because the executable held the code. The
      two beds and the four classes are one xunit COLLECTION, since the plugin registry, the
      composition and the sequence track kinds are global and the Beef ran its cases one at a
      time. `DialogueStore` takes its scratch folder from its caller, so classes running in
      parallel do not read each other's files. The script halves are gone with the scripting: the
      Beef's `DialogueScriptTests` (2 cases) drove the same runner from an AngelScript behaviour
      through the `Dialogue` facade, and its conversation text is all that stays, since two of the
      runner's cases play it.

      THE DEFECT: `DialogueRunService` was not disposable, so a run that REMOVED it (a plugin
      unloading mid conversation) left the host's claim on the scene's fade held and the screen
      black with no one to lift it. A Beef run deleted an owned service and the host's destructor
      let go; the C# run disposes one, so the service now implements `IDisposable` and disposes to
      the same `Detach` a stop makes. `ProjectOwner` grew a `Close` beside its `Open` for the same
      reason: the headless host's process ends with its project open, and a caller that outlives
      one (this suite, which then removes the folder) had no way to let go.

      WHAT IS LEFT is the rest of the row: `NativeSampleTests` and `NativeBehaviorCookTests`
      (1,105 lines, 2 cases) need the NativeSample sample project's own plugin package, which is a
      sample's code and lands with the samples. `NavigationEditorTests` (120 lines, 1 case) is IN,
      with the Navigation.Editor row that unblocked it.
- [~] `Integration.Mcp` (0 code, 4,916 tests over 22 files, 61 cases). ALL BUT THE SAMPLE
      PROJECTS: 4,486 of those lines over 19 files, as 5,126 over 20 C# files, 53 cases from the
      Beef's 61, one skipping off Linux. The tools an agent drives, over real projects on disk:
      create, open and inspect; the asset tools (list, info, import with its claimant ruling and
      its options, create, cook, rename, delete with its source file, uses and the project's
      health, a loaded plugin's settings counting in the last three); the data envelope read and written back only when it loads; the project's settings
      with their pickers' types; the scene tools (author, validate, write, read back byte for
      byte, the prefab rules and the live resources); the sequence tools authoring a cutscene; the
      saves an agent sets up for a playtest; the log tools as the correlation loop, with the known
      issues register; the plugin tools (list, settings, enable, disable, scaffold, and a Tooling
      part's own tool served by every server); the export presets and a REAL dist; the shader and
      GUI validators; the material's shader row; the scene format reference, its generated schema,
      its example through the real reader and the determinism contract; and the path policy that
      keeps a tool inside the folders its host allows.

      THE SCRIPT TOOLS ARE GONE with the scripting: `ScriptToolsTests` (2 cases),
      `ProjectCreateLanguagesTests` (1, project_create's script languages) and ProjectFlow's two
      `script_api` cases have no tool and no surface to read. The Beef's script import and cook
      case is a TEXTURE's here, since nothing in the port is code yet (the behaviour class cook is
      the greenfield `Editor.Behavior` row), and the half of it about a script landing in the
      project's Code/ folder went with it.

      FOUR DIVERGENCES. ONE CLASS AT A TIME in the assembly
      (`DisableTestParallelization`), where xunit runs classes in parallel: these cases drive
      process wide state the Beef's runner never ran two of at once, and `scene_validate` itself
      swaps the global logger while it captures a scene's lines, so a parallel class saw its log
      lines vanish. No teardown of the pipeline's types, as the other ported suites have it. The
      physics block's `groupNames` has no element type and is listed UNREFLECTED, because the
      port's group names are a read only property rather than a field and the schema joins a key
      to a field. And the Android preset's packaging is `androidPackaging`, the port's field name.

      TWO FINDINGS, both about the generated reflection catalog. The input codes an input map
      stores as numbers (`KeyCode`, `MouseButton`, `GamepadButton`, `GamepadAxis`, `StickCode`,
      `MouseAxisCode`, `BindingSource`) carried NO `[Reflect]`, so `type_info` could not name a
      single case and an agent editing bindings through `asset_data_write` had nothing to read the
      numbers against: the Beef carried `[Reflect(.StaticFields)]` on these very enums for that
      reason, and the port's note that C# reflection needs no attribute is wrong for a catalog
      that is opt in. They carry it now, with a `ShellReflection` and an `InputReflection` catalog
      for them. The second was that NOTHING COMPOSED THE CATALOGS IN A HOST, and it is FIXED
      (2026-12-13): each module had its `[ReflectCatalog]` partial saying "a host registers this
      alongside every other module's", no editor, player or tool did, and `type_list` answered
      with an empty array on a live host while `type_info` said "no such type" about every type
      in the tree. A host now describes 70 types, measured through `EngineTools.Register` by
      `TheEngineToolsDescribeTheEngineSTypes`, and this suite's input code case composes them
      the way a host does rather than naming the two catalogs it asks about, which is what hid
      the gap in the first place. Decision 37 has the design and what else it turned up.

      WHAT IS LEFT is `SampleProjectTests` (215 lines, 3 cases): it reads PaperKid, the Shader
      Gallery and Masquerade at the current data versions and cooks them, and every one of those
      samples is authored with AngelScript assets and cooked behaviour classes, so it waits on the
      content migration and on the behaviour cook.
- [-] `Integration.GuiScript` (929 over 4 files, 11 cases). DROPPED with the scripting, as above.

## Block 10, the dev samples: 8 of 21 rows (12,779 lines over 60 files; 9 rows blocked)

The programs a developer runs to look at one part of the engine working: a window, a frame loop
and content. The RHI's own 30 samples and their framework are in already (the RHI samples section
above), and so is the GUI sandbox; these are the rest of `Code/Samples`.

NINE ROWS WAITED ON THE IMGUI PLUGIN, and it is in (decision 39, with its cimgui binding):
`Samples.AnimStressTest`, `AnimatedCrowd`, `AudioPlayground`, `InputActions`, `ParticleFX`,
`PhysicsPlayground`, `RenderStressTest`, `Sandbox` and `TerrainPlayground` each drive their knobs
through an `ImguiSubsystem` overlay their application loads as a plugin. The overlay is what each
of them is FOR, so dropping it was never the answer. ALL NINE ARE IN (the rows below), the
Navigation plugin `AnimatedCrowd` needed besides with them.

THE PANELS GO THROUGH `ImguiUi`, A FILE THE PORT ADDS to `Imgui.Engine`: the binding is the C API
as it stands, so every label is a NUL terminated `byte*`, which Beef passed a `StringView` to and
C# cannot. The marshalling lives there once, on the stack for a short label, rather than in each
of nine panels, with the widgets the samples call (text, dimmed and coloured text, a button, a
check box, the two sliders, a separator and the same line) wrapped over it and everything else
still reachable as the C API through `CImGuiNative`. Its three cases are the port's own, over the
encoder: a label, a multibyte label measured in bytes, and a buffer too small refused rather than
written without its terminator.

- [x] `Samples.AudioPlayground` (386 code, 0 tests; measured 386 code lines over 3 files, 441
      over 3 C# files). COMPLETE: the audio stack from a component to a speaker, a looping bed on
      the music bus, four spatial emitters at four pitches of one clip (which is what proves the
      resampler), a reverb zone flown through, and one shots fired through a cue with pitch
      jitter. Its panel reads the live voice count and the four bus volumes.

- [x] `Samples.RenderStressTest` (819 code, 0 tests; measured 819 code lines over 3 files, 1,001
      over 3 C# files). COMPLETE: the renderer's worst case, a spiral grid of spheres the camera
      sees all of, with unique materials to defeat batching, a per frame bob to defeat static
      caching and a MultiMesh mode that collapses the grid into one instanced set. The matrix
      element access is `M[3][0]` where the Beef wrote the same, the port's Float4x4 keeping its
      row array.

- [x] `Samples.AnimStressTest` (664 code, 0 tests; measured 664 code lines over 3 files, 784 over
      3 C# files). COMPLETE: a skinning benchmark, a square grid of one character with a player
      each over one shared skeleton, mesh and clip set, each given a random clip, a jittered
      speed and a random start so the crowd never moves in lockstep. Its `CookedModel` is the
      CustomShader row's, as the Beef duplicated it per sample.

- [x] `Samples.InputActions` (515 code, 0 tests; measured 515 code lines over 4 files, 576 over 4
      C# files). COMPLETE: named actions over keyboard, pad and touch, an exclusive menu set that
      suppresses gameplay, the smoothing processors, the engine time scale, and rebinding captured
      from the next input and saved as an overlay in the user settings file. The touch regions are
      drawn through the C API's own foreground draw list, which takes no strings.

- [x] `Samples.PhysicsPlayground` (696 code, 0 tests; measured 696 code lines over 4 files, 824
      over 4 C# files). COMPLETE: the physics stack with a scene on it, a crate wall, a cooked
      ramp whose per triangle material slots a crosshair ray reports, a hull boulder (the only
      cooked shape allowed to move), a kinematic sweeper, a motorised hinge, a character, a
      trigger and raycast shoving, with all three GUI tiers riding along so that a click the UI
      consumed is shown not to reach the world.

- [x] `Samples.TerrainPlayground` (487 code, 0 tests; measured 487 code lines over 4 files, 589
      over 4 C# files). COMPLETE: a heightfield built in code and wrapped in a resource with no
      cook behind it, drawn by the chunked terrain renderer, with four generated shapes, a cut
      hole, an orbiting shadow caster and procedural grass on the splat painted half. Its
      heightfield type is aliased (`HeightfieldGrid`), the port's namespace and class sharing the
      name `Heightfield`.

- [x] `Samples.ParticleFX` (1,223 code, 0 tests; measured 1,223 code lines over 4 files, 1,420
      over 4 C# files). COMPLETE: sixteen systems on a 4x4 grid, each cell a mode (billboard,
      mesh twice over for the material comparison, light, trail, collision, local space, flipbook,
      stretched and horizontal billboards, sub emitters), the generated blast atlas, and the
      authoring pipeline running live in front of it (an asset authored in code, baked into a
      database and bound back through a manager). The `Place` helper's tune takes the ENTITY where
      the Beef passed the component's address: a `ref` to a pooled component cannot cross a
      lambda.

- [x] `Samples.AnimatedCrowd` (977 code, 0 tests; measured 977 code lines over 6 files, 1,170
      over 6 C# files). COMPLETE: the crowd as INSTANCED SETS rather than entities, one set per
      clip group over one shared pose pool, with the five pose policies (hashed, wave, columns,
      clusters and a ring scheme authored in the sample), per instance tints colour coding the
      clips, and the parts optionally merged into one mesh so a character is one set. Its
      `PoseIndices` is an ARRAY where the Beef held a list, which is what the render data borrows,
      and its `Tints` list is created on demand, the port's component having it nullable.

- [x] `Samples.Sandbox` (1,636 code, 0 tests; measured 1,636 code lines over 7 files, 2,054 over
      7 C# files). COMPLETE, and with it every dev sample but the WebScene trio: the running dev
      harness, as much of the renderer as fits in one scene and drawn SPLIT SCREEN through an
      offscreen target (two views into one texture, each into its own viewport slice, blitted to
      the backbuffer, which is the shape an editor viewport has). Two cube grids that spin, one
      sharing a material so it collapses to one instanced draw and one with a material each; a
      metallic roughness row for the probe reflections; blended, masked and cooked content; a
      light field for the clustered culling with a shadow casting spot and point beside it; two
      overlapping reflection probes; three models cooked at startup, one running an animation
      graph built from its own clips; sprites in every orientation, a floor decal, a campfire,
      and a panel over the post chain, the sky modes, the key light and the probes.

      THREE DIVERGENCES. The input router's two surfaces take the capture flags through
      `ImguiUi.HasContext`/`ReadCapture` rather than reading `igGetIO_Nil` in the sample, which
      keeps the one unsafe pointer read in the facade. `Image` is qualified (`Imaging.Image`),
      the port's namespace and class sharing the name as the heightfield's do. And the content
      stack is `IDisposable`, disposing the manager whose products the scene points at, where the
      Beef's destructors ran in declaration order.

      ONE FINDING, from the integration suite rather than the sample: `Integration.Plugins`'
      navigation editor case walked the GLOBAL scene contributions while building its
      composition, and the dialogue cases load and unload a plugin in parallel with it, so the
      list was modified mid walk ("Collection was modified"). Every case that loads a plugin now
      shares one xunit collection, which is what the dialogue cases' own comment said their
      collection was for.

- [x] `Samples.Common` (182 code, 0 tests; measured 182 code lines over 2 files, 217 over 2 C#
      files). COMPLETE: the free fly camera every 3D sample flies with, and the data root for the
      few samples that run outside an application. The camera is the GUI sandbox's own copy moved
      here, which is where the Beef had it, and the sandbox reads it from the library now.
- [x] `Samples.HelloWindow` (78 code, 0 tests; measured 78 code lines over 2 files, 76 over 2 C#
      files). COMPLETE: the smallest application there is, a window and a cleared backbuffer,
      which is the PATH rather than any feature.
- [x] `Samples.MultiWindow` (86 code, 0 tests; measured 86 code lines over 2 files, 92 over 2 C#
      files). COMPLETE: two OS windows on ONE device, each clearing to its own colour, which is
      the host's per window render loop and the runtime window creation a detached panel uses.
- [x] `Samples.NetEcho` (95 code, 0 tests; measured 95 code lines in one file, 100 in one C#
      file). COMPLETE: the network stack over REAL localhost sockets, a reliable client and server
      echoing three lines. It says so itself and answers with an exit code; run here, all three
      round tripped.
- [x] `Samples.RHI.Smoketest` (624 code, 0 tests; measured 624 code lines in one file, 770 in one
      C# file). COMPLETE: one of everything the RHI offers, created, printed and destroyed, on
      every backend. ONE DIVERGENCE: DX12 is linked everywhere and refused at run time off
      Windows (and below Windows 10 1809, which the platform analyzer makes a caller state), where
      the Beef compiled the backend out. Run here it is clean on all four: Vulkan with its
      validation layers on and not one message, WebGPU on wgpu-native 29.0.1.1 with SPIR-V
      ingestion, DX12 with the debug layer on, and the null backend.
- [x] `Samples.VGSandbox` (1,218 code, 0 tests; measured 1,218 code lines over 4 files, 1,324
      over 4 C# files). COMPLETE: the whole vector graphics stack end to end in the style of
      NanoVG's demo, a scene drawn into a VGContext, through the VGRenderer, into a four sample
      pass with a stencil that resolves into the swap chain. TWO DIVERGENCES. A sample that wants
      a window of its own size says so through the framework's new `SetWindowSize` (the Beef
      assigned `mWidth` in its constructor, which a property with a private setter cannot take).
      And its content walk is the shared library's `SampleContent`, since that already finds the
      data root the way every sample does, so the sandbox adds only the font's path to it.
- [x] `Samples.CustomShader` (547 code, 0 tests; measured 547 code lines over 3 files, 600 over
      3 C# files). COMPLETE: a LOW-LEVEL custom shader end to end, a toon shader (one file, VSMain
      and PSMain) registered with the render subsystem's shader system and materials built in code
      whose properties lay out its set-2 block, with the instanced ring, the masked cube, the
      sun's cascades and a point light's cube shadow, TAA over the moving pieces, the engine's PBR
      beside it, and the glTF Fox cooked at startup and drawn skinned in toon. Run here with
      `--screenshot`: the frame carries the five toon spheres, the instanced ring, the torus, the
      PBR sphere, the masked cube and the Fox, and the picture is for the user to look at.
- [x] `Samples.WebLifetimeCheck` (353 code, 0 tests; measured 353 code lines in one file, 404 in
      one C# file, plus the page and boot script the WebTriangle sample's are copied from).
      COMPLETE AS A PORT, and it links: see the finding below, which once said otherwise. In a browser, GPU
      resources destroyed while submitted work still uses them must stay alive for that work, and
      this draws a full screen sample of a texture, view, sampler, uniform buffer and bind group
      made each frame and destroyed either before the submit (even frames) or after it (odd),
      reporting its frame count. ONE DIVERGENCE: the frame loop is the shell's own
      `WebFrameLoop.Run`, where the Beef called `emscripten_set_main_loop_arg` itself; the port
      declares those imports inside `Shell.Web` and hands a plain delegate out.

      THE WEB LINK IS FIXED, 2026-12-13, and the finding that stood here was half wrong. Both
      samples PUBLISH and always did; what failed was `dotnet build`, which does not trim, so
      every one of wgpu.Net's 228 entry points reached Mono's P/Invoke table and the 25 that are
      WGPU-NATIVE EXTENSIONS had nothing to resolve against (`wgpuDevicePoll`,
      `wgpuInstanceEnumerateAdapters`, `wgpuGenerateReport`, `wgpuGetVersion`,
      `wgpuQueueSubmitForIndex`, `wgpuQueueGetTimestampPeriod`, the pipeline statistics queries,
      the two multi draw indirect counts, the three immediates setters, the log callback and
      level, the trusted and SPIR-V shader module creates, the texture clear, the graphics
      debugger capture pair and the three Metal getters). The binding defines them now, in the
      module anchor that moved to `Dependencies/wgpu-Net/native/wgpu_native.c` and that both
      samples reference, each stub aborting under its own name rather than answering. Measured
      four ways, `build` and `publish` for both samples, all green; decision 38 has how the set
      of 25 was computed and why reading it off the link gives twenty.
- [x] `Samples.WebScene` (54), `Samples.WebScene.App` (885) and `Samples.WebScene.Web` (51) are IN,
      as 62, 1,035 and 60 C# lines. `Code/Samples` IS DONE, the GUI sandbox's three held files having been deleted with the scripting tree. The shared scene is the
      full renderer exercise: an analytic sky baked to IBL, a sun with cascades beside a cached
      spot and an orbiting point, a roughness by metallic grid, a glossy floor for SSR, a spinning
      cube for TAA, a chrome sphere in a parallax probe, a 256 instance ring, a decal and three
      sprites off one procedural texture, a fountain and spark trails, debug draw with an FPS
      readout, game UI in all three tiers, and an inline baked navmesh six crowd agents cross and
      avoid each other on. The desktop entry runs it on a real window, where `--webgpu` is the
      browser comparison a debugger can attach to.

      TWO DIVERGENCES. The screen tier badge is DISPOSED rather than released, the port's node
      counting no references (its own comment says Dispose is the deterministic half the Beef's
      last ReleaseRef gave). And the floor's metallic and roughness are constants, since the Beef
      drove them from a panel this scene does not have.

      HOW THE BROWSER ENTRY GETS THE ENGINE'S DATA, since the scene uses the full renderer and
      a browser has no filesystem to walk: emcc's `--preload-file <staged>@Data`, through
      `EmccExtraLDFlags`, which `BrowserWasmApp.targets` appends verbatim to the link. That is the
      Beef's own mechanism and the rule the port already wrote down, in WebDist's comment: a
      SAMPLE bakes its data in because it knows at link time exactly what it needs, while the
      player fetches instead, being one generic binary that runs whichever game is served beside
      it. Both land the same layout, so the one data root walk finds `Data/.dataroot` in a browser
      exactly as it does on disk.

      The package carries three files, staged by a target in the project before the link reads
      them: the marker and Roboto-Regular copied from the engine's data root, and the cooked WGSL
      pack. The pack is a DESKTOP product by necessity, `Diligent.Tools.ShaderPack` needing DXC,
      naga and tint, and it is WGSL only, nothing compiling shaders at run time in a browser and
      SPIR-V being dead weight there. The Beef's committed `webdata/Data/Shaders/shaders.dpak` is
      NOT reusable: it is pack version 2 and the port reads version 4.

## After the first pass

142 modules and 226k lines. DECISION 28 FIXES THE ORDER: the rest of `Engine` and then
`Tools`, which closes the run up to the editor and makes the upstream pass eligible, then
`Editor`, then the plugins, then `Integration`, and the samples last. Plus the two deferred
backends, both done. `Engine.Behavior` is HELD OUT of all of it by decision 30, and the four
in-scope modules that reach into it land without that seam.

- [x] `RHI.DX12` (8,593, and NO TESTS of its own). DONE 2026-12-08, Vulkan having proven the
      abstraction and `RHI.Validation` being able to check it. 40 Beef sources, all of them
      wrapped in `#if BF_PLATFORM_WINDOWS`, landed as 47 files and 10,905 lines against 12 test
      files and 2,589. It is the only module in the port with no Beef suite to satisfy, so
      EVERY one of its 45 cases is new and the WebGPU backend's suites are the template:
      decision 24 says why that and not a translation of the Vulkan suites, and what the
      absence of a second opinion costs.
  - [x] THE PROJECT AND THE CONVERSION TABLES. `DxConversions`, which is 23 mappings, the
        three-way depth format split (typeless on the resource, typed on each view), the sRGB
        typeless families and the descriptor range types. 12 cases, all new, which sweep every
        mapping over every declared value AND one outside the enumeration, then pin what the
        file's own comments claim: that an ASTC format is refused rather than rounded to BC,
        that an sRGB twin and its UNORM twin share one typeless family, that the DXGI direction
        is deliberately NOT a bijection, that each of the eight filter combinations has its own
        enumerator and a comparison twin, and that `IsSamplerBinding` agrees exactly with which
        bindings map to the SAMPLER range type, since those two disagreeing stages a bind
        group's descriptors into the wrong heap. ONE divergence, and it is forced:
        `DxConversions` is INTERNAL where `WebGpuConversions` is public, because the types it
        returns are internal (CsWin32 emits every declaration that way, decision 22) and a
        public signature over an internal type does not compile. The binding and the backend
        each name `Diligent.RHI.DX12.Tests` so the cases can still spell `DXGI_FORMAT`.
  - [x] THE BACKEND. The remaining 39 sources, and 33 cases over six suites, every one of
        them against this machine's real adapter rather than WARP: a clear round trips to the
        CPU pixel for pixel, a fullscreen triangle DRAWS through a real root signature and
        reads back the colour its constant buffer held (which is the one case that exercises
        the whole descriptor path at once, from the layout's table offsets through the
        signature's serialisation to the per draw staging), a transfer batch's buffer and
        texture uploads read back with their rows padded to 256, and the barrier coalescing is
        checked WITH THE DEBUG LAYER ON.
    - THE DEBUG LAYER is what makes the barrier cases evidence rather than a crash test. A
      wrong transition before state is undefined behaviour that usually does not fault, so
      `BarrierTests` creates its device with validation, swaps the global logger for a ring,
      and fails if the layer said anything. That caught a real one: creating a texture whose
      format has no DXGI spelling handed `UNKNOWN` to `CreateCommittedResource`, which fails
      either way but as an invalid call the layer reports. It is refused in `DxTexture` now,
      before D3D12 is called at all. The Beef has the same hole.
    - TEN divergences, all forced by the language rather than chosen:
    - `DxPipelineLayout` builds ONE flat list of descriptor ranges with a (start, count) window
      per table and copies it into unmanaged memory before the root parameters point into it.
      The Beef gave each table a `scope::` list and handed D3D12 its `.Ptr`; a C# list has no
      stable address at all, and there is no bounded number of `fixed` blocks to nest, one per
      group.
    - `DxScratch` is that same problem generalised, and it is new: a state object is a tree of
      pointers into export names and bytecode that must ALL be alive and fixed until
      `CreateStateObject` returns. It is a bump allocator whose lifetime is the call, which is
      exactly what `scope` was. Its `AlignOf` is measured rather than guessed, because C# has no
      `alignof` and `DxMeshPipeline`'s subobject stream is parsed by D3D12 at those offsets;
      `ScratchTests` pins it against `DXGI_SAMPLE_DESC`, which is 8 bytes long and 4 aligned and
      so is the case a size based guess gets wrong.
    - EVERY type is `internal`, where `RHI.Vulkan` and `RHI.WebGPU` are public, because their
      signatures name CsWin32's internal declarations. `DxRhi.CreateBackend` is the one public
      thing, naming no Win32 type.
    - `DxDevice` is a `partial` over two files, and `DxCommandEncoder` over three: the Beef's
      are 1,348 and 1,046 lines of unrelated subjects.
    - `Describe` answers a nullable value rather than a pointer into the object, so no resource
      keeps a `DescPtr`; `GetLabel` returns a string; `GetQueue` is non-nullable and falls back
      to graphics. All three are `IDevice`'s C# shape, taken with Vulkan.
    - `GetShaderGroupHandles` looks its pipeline up in the tables. The Beef cast the HANDLE to
      the implementation type, which is a different kind of value; the Vulkan port corrected
      the same line.
    - `WriteTexture` CLAMPS its row copies to the caller's span. The Beef read `BytesPerRow` per
      row whatever the span's length, so a short one walked off the end of it.
    - A struct inline array has `AsSpan` but no indexer unless its element is primitive, so
      `pso.BlendState.RenderTarget[i]` becomes `.AsSpan()[i]`; Beef fixed arrays are
      `[InlineArray]`; a `Monitor` is a plain object under `lock`; and the free functions are
      closures rather than a static function and a `void*` context.
    - A sampler table is compared as BYTES (`MemoryMarshal.AsBytes`), which is the Beef's
      `MemCmp`: the default equality for a struct goes through reflection, and this one holds a
      fixed float array.
    - IN THE SUITES: the assembly runs SERIAL, which is not a convenience. D3D12's debug layer
      is enabled for the process and only before any device is made, so enabling it while
      another suite holds a device left that device undefined, and it showed as an unrelated
      readback buffer failing to create. The WebGPU suites could get away with a collection per
      hazard; this one could not.
    - BEYOND THE SUITES: all 30 RHI samples run on `--dx12`, every one of them with the
      DEBUG LAYER ON and not one validation message between them. That is what covers the paths
      the cases above do not reach: Sample021 and Sample028 build acceleration structures and
      create ray tracing state objects (so `DxScratch` really does keep a tree of
      pointers alive across `CreateStateObject`), Sample020 goes through the mesh
      pipeline's subobject stream (so `AlignOf` is right, where being wrong shifts every
      later subobject), Sample017 opens a dedicated compute queue, and Sample018 binds a
      bindless table. The two samples that PANIC on WebGPU over the `PointSize`
      builtin run clean here, that annotation being Vulkan's and ignored on this path.
- [x] `RHI.WebGPU` (6,718, 2,790 tests). DONE 2026-12-08. It did not wait on `Shell.Web` and
      `Runtime.Web` after all: a headless device needs no surface, and 44 of its 45 cases never
      make one. 40 Beef sources and 17 suites, landed as 41 files and 8,099 lines against 21
      test files and 4,046. It did NOT layer the way `Render` did: 16 of the 17 suites name
      `WebGpuBackend`, which reaches the whole module, so the split is the one `RHI.Vulkan`
      took, which is what can be checked without a device and then the backend. 54 cases, the
      Beef's 45 suite for suite and case for case, plus 9 `ConversionTests` it never had.
  - [x] THE PROJECT AND THE CONVERSION TABLES. `WebGpuBackendInfo` (the version word, which
        is a wgpu-native extension and absent from a browser) and `WebGpuConversions` (27
        mappings, the register space shift table and the blit allowlist). 12 cases over two
        suites: `BindingTests`, the Beef's own 3, which call the real library rather than
        inspecting declarations; and `ConversionTests`, 9 the Beef NEVER HAD, because every
        one of its WebGPU cases needs a live adapter and so a wrong mapping showed up as a
        failed creation downstream. They sweep each mapping over every declared value AND one
        outside the enumeration, which is what the C# `_` arms exist for and the Beef's
        exhaustive switches did not need. Three divergences. `NativeVersionString` RETURNS a
        string where Beef appended into the caller's; `ToWgpuStringView` takes UTF-8 bytes the
        caller owns, a Beef `StringView` already being UTF-8 where a C# string is UTF-16; and
        the Android exclusion is on the PROJECT rather than `#if !BF_PLATFORM_ANDROID` in
        each of the 40 files.
  - [x] THE BACKEND. The remaining 38 sources and 42 cases over 15 suites, all against this
        machine's real adapter: a cube draw through shifted bindings reads back exactly its
        eighth of red, push constants reach compute and fragment through the forced uniform
        emulation, a persistent map proves writes through a held pointer land on the GPU and
        that three redundant flushes are elided while the GPU still holds the right bytes, and
        the sky pass survives a far plane draw into two targets against read only depth.
        TEN divergences, all forced by the language or the runtime rather than chosen:
    - A held pointer must not move, so a mapped buffer's shadow is unmanaged
      (`NativeMemory.AllocZeroed`) rather than a managed array.
    - Every wgpu callback is `[UnmanagedCallersOnly]` with a `GCHandle` for its state. TWO are
      a deliberate SAFETY divergence: `WebGpuTransferBatch`'s desktop drain and
      `WebGpuBackend`'s browser adapter request passed the addresses of STACK LOCALS to
      callbacks that outlive the frame, which is undefined the moment one is late. Both are
      heap records now, with an orphan flag so a callback arriving after a timeout releases
      what it was handed instead of writing through a dead frame.
    - `WebGpuRenderPipeline` builds ONE flattened attribute array with a window per buffer.
      The Beef kept a list per buffer and a comment promising never to resize it; a C# list
      that reallocates would move attributes a descriptor already points at.
    - `OperatingSystem.IsBrowser()` at runtime where the Beef had `#if BF_PLATFORM_WASM`, so
      one build carries both paths and `NativeOnly` guards all 11 wgpu-native extensions.
    - `GetQueue` is non-nullable and falls back to graphics for an index it has not got,
      matching `VulkanDevice`. The Beef's case asserted `== null` for one, so it asserts
      `Assert.Same` now.
    - `Label` is an `IDisposable` holding UTF-8 bytes and counts BYTES, a Beef `StringView`
      being UTF-8 already where a C# string is UTF-16.
    - Beef fixed arrays are `[InlineArray(N)]`, and `Internal.MemCmp` and `MemCpy` are
      `Span.SequenceEqual` and `CopyTo`.
    - `Result<void, ErrorCode>` collapses to plain `Result` in the swap chain.
    - 16 `Destroy*` parameters are renamed from the Beef's uniform `x` to the interface's own
      names, and `CreateSurface` to `windowHandle` and `displayHandle`, because CA1725 is an
      error in this tree.
    - IN THE SUITES: xunit runs test classes in PARALLEL, and `WebGpuDiagnostics` counts
      uncaptured errors PROCESS WIDE. `ScissorTests` read one error it had not caused and
      failed. The four suites that read the count or deliberately provoke a refusal now share
      a collection; Beef's runner was single threaded and needed none of this. Two helpers are
      shared where the Beef repeated them per suite (`RawDevice`, because a Beef lambda cannot
      capture and its version had nowhere else to live, and `UploadChain`).
- [ ] **The content migration.** Every stored payload in the tree (`Data/`, the sample projects,
      each package's `Plugin.xml`) names its type as the Beef engine did, and this build refuses
      those by design (open question 5). They are re-written once the pipeline is ported: whatever
      re-cooks content stamps the current envelope, and until then a test that wants to read one
      re-stamps a copy and says so. Nothing is edited by hand.

## The native bindings

Bound on demand, in the module that needs each one. `PortPlan.md` carries the reasoning; this is
the state.

| binding | lines | first consumer | wave | state |
|---|---|---|---|---|
| `Dxc-Beef` | 1,899 | `Shaders` | 3 | DONE, by hand: `Dependencies/Dxc-Net`, decision 20 |
| `joltc-Beef` | 3,194 | `Physics` | 3 | DONE, GENERATED: `Dependencies/joltc-Net`, by `generate.py` beside it, which audits itself (every one of the 1,209 functions, 118 opaque handles, 70 structs, 29 enums and 29 aliases is checked present). 11 cases against the real library, running a simulation, because a wrong layout fails as a body that never moves rather than at the call. Second generated binding after SDL3, decision 18's reasoning. The first pass read only `JoltC.bf` and so dropped the eight `jcb_*` entry points and the `jcb_blob` handle in `JoltCShapeCooking.bf`; the generator reads EVERY `.bf` now and audits against the same text it parsed |
| `zlib-Beef` | 78 | `Zip` | 3 | DONE, by hand: `Dependencies/zlib-Net`, 5 cases against the real library |
| `SDL3-Beef` | 65,905 | `Shell.SDL3` | 4 | DONE, generated: `Dependencies/SDL3-Net`, decision 18 |
| `Bulkan` | 51,014 | `RHI.Vulkan` | 4 | DONE, forked: `Dependencies/Vulkan-Net`, decision 6 |
| `Win32-Beef` | 54,810 | `RHI.DX12` | 4 | DONE, GENERATED: `Dependencies/Win32-Net`, decision 22. By CsWin32 over the Win32 metadata, which is what `Win32Gen-Beef2` read to write the Beef, so the declarations line up and the backend will transliterate. 138 curated symbols, 431 files, 75,112 lines, no documentation prose (that text is Microsoft's own; see PROVENANCE.md, which is also where the licence sits). 15 cases against the real Direct3D 12 on WARP, so no GPU is needed. `src/Support.cs` is hand written beside the generated half, as `Win32-Beef/src/Support.bf` is: the d3d12.h helper constructors are C++ inline code, not metadata, and the backend calls them at 80 sites. THREE divergences the backend will feel, all in PROVENANCE.md. The one that mattered was that a COM method returned void and THREW where the Beef returned an HRESULT it tested at 64 sites; the generation now REWRITES the output so 587 methods return their HRESULT under their own name, 614 convenience overloads that have a value to return keeping the throw. `D3DCompile` was ADDED to NativeMethods.txt for the backend: its internal blit pipeline compiles three lines of HLSL at run time rather than cooking a backend private shader, and the regeneration that added it changed nothing else, which is the generator being deterministic |
| `wgpu-Beef` | 5,495 | `RHI.WebGPU` | 4 | DONE, GENERATED: `Dependencies/wgpu-Net`, decision 23. By retargeting the Beef's own `generate.py`, so the parsing is the same and only the emitters differ: 114 structures, 70 enumerations, 8 flag sets, 23 handles, 228 entry points, 0 skipped, audited against `wgpu-Beef/src` as SDL3-Net is against SDL3-Beef. The headers and the 23 MB of prebuilt libraries are NOT copied; both trees read the one dist. 10 cases against the real library, which load it, create an instance from a null descriptor and from a filled one, and SWEEP all 46 default bearing structures. FIVE divergences, in PROVENANCE.md, and the hazard is Vulkan-Net's: `new` runs a struct's field initialisers and `default` does not, so a zeroed descriptor is a different and usually invalid request. The generator also PRUNES a nested default whose own type defaults to nothing, which the Beef emitted unconditionally; the sweep is what found the four |
| `miniaudio-Beef` | 256 | `Audio` | 4 | DONE, by hand: `Dependencies/miniaudio-Net`, 7 cases against the real library through a no-device engine |
| `astcenc-Beef` | 300 | `Texture.Compression` | 4 | DONE, by hand: `Dependencies/astcenc-Net`, 8 cases against the real library. NO shim: astcenc.h is already extern "C", so the 27 field config struct is mirrored directly and `astcenc_config_init` writing it back is what proves the layout |
| `bc7enc-Beef` | 195 | `Texture.Compression` | 4 | DONE, by hand: `Dependencies/bc7enc-Net`, 10 round trip cases against the real library. The Beef's comment on `unpack_bc1`'s return was BACKWARDS; corrected, see the divergences |
| `bcdec-Beef` | 177 | `Image.DDS` | 4 | DONE, by hand: `Dependencies/bcdec-Net`, 4 cases against the D3D11.3 spec |
| `stb_truetype-Beef` | 1,242 | `Fonts.TrueType` | 5 | DONE, by hand: `Dependencies/stb_truetype-Net`, 8 cases against a real font. The 2,483 this row used to read counted `recovery/`, an editor backup of the same file, as `stb_image`'s once did |
| `stb_image-Beef` | 806 | `Image.IO` | 5 | DONE, by hand: `Dependencies/stb_image-Net`, 7 cases against the real library. The 1,568 this row used to read counted `recovery/`, an editor backup of the same file |
| `sheenbidi-Beef` | 131 | `Fonts.Bidi` | 5 | DONE, by hand: `Dependencies/sheenbidi-Net`, 5 cases against the real library |
| `mbedtls-Beef` | 130 | `Net.Tls.MbedTLS` | 5 | DONE, by hand: `Dependencies/mbedtls-Net`, 7 cases against the real library, a TLS 1.3 handshake over buffers included |
| `ufbx-Beef` | 3,798 | `Model.FBX` | 6 | DONE, GENERATED: `Dependencies/ufbx-Net`, by `generate.py` beside it, which audits itself (all 243 structs, 60 enums, 203 functions and 18 aliases checked present). 11 cases against the real library on an FBX document the test writes in ASCII. `ufbx_real` is DOUBLE, verified against `ufbx.h` and the build and asserted as the struct sizes. The 7,736 this row read counted `recovery/` and the dependency's own Beef test program. 13 exported DATA symbols were missing and are now emitted as VALUES: ufbx declares them `ufbx_abi_data` (a bare extern) and defines them with `ufbx_abi_data_def` (which expands to nothing), so they are ordinary globals and the shipped DLL exports only its 206 functions, which a dump of its export table confirms. The generator's audit could not see them at all, its function pattern requiring a `(`; it covers the category now and fails on an uncovered one. A SECOND bug, worse: the struct body pattern stopped at the brace closing an anonymous union, so ufbx_material_map shipped as its union alone (6 fields gone, 32 bytes where ufbx says 56) and ufbx_shader_texture_input lost 9. That struct sits by value in arrays of 20 and 56, so every material map past the first read at the wrong offset. The audit now walks the .bf with a BRACE COUNTER independently of the parse, because a field audit driven by the parse passed while both sides were truncated together |
| `cgltf-Beef` | 832 | `Model.GLTF` | 6 | DONE, by hand: `Dependencies/cgltf-Net`, 12 cases against the real library on a document the test writes. 37 functions, 49 structs and 17 enums, each checked present and in field order against the Beef before the first build. The accessor readers do NO bounds check on their index; see the divergences. The 865 this row read counted the dependency's own Beef test program |
| `msdfgen-Beef` | 228 | `Fonts.DistanceField.Baker` | 6 | DONE, by hand: `Dependencies/msdfgen-Net`, 13 cases against the real library on outlines built by hand. No fresh shim was needed: the dependency already builds `msdfgen-c`. The winding that decides inside from outside, and the range being in shape units rather than pixels, are both pinned by tests, since the library reports neither. The 319 this row read counted the dependency's own Beef test program |
| `harfbuzz-Beef` | 219 | `Fonts.HarfBuzz` | 6 | DONE, by hand: `Dependencies/harfbuzz-Net`, 10 cases against the real library, shaping real text with a real font. The opaque handles are typed `readonly struct`s rather than `nint`, keeping what the Beef's empty `[CRepr] struct`s gave. The 319 this row read was the binding's 219 plus the dependency's own 100 line Beef test program, which is not ported: the C# binding has its own suite |
| `meshoptimizer-Beef` | 301 | `Geometry.Pipeline` | 7 | DONE, by hand: `Dependencies/meshoptimizer-Net`, 8 cases against the real library on a generated grid mesh. Declares ONLY what the trimmed vendoring defines, since anything else links fine and fails on first call. The 366 this row read was the binding's 301 plus the dependency's own 65 line Beef test program, which is not ported: the C# binding has its own suite |
| `recastnavigation-Beef` | 2,013 | `Navigation.Foundation` | plugins | DONE, by hand: `Dependencies/recastnavigation-Net`, decision 39. Five files for the wrapper's five tiers, 11 cases against the real library that BUILD a navigation mesh from a floor's two triangles, walk a path across it, steer a crowd agent along it and take an obstacle into a tile cache. Five divergences in PROVENANCE.md, and the one that matters is the bitfields: `rcSpan`, `rcCompactCell` and `rcCompactSpan` pack 13, 13 and 6 bits (and 24 and 8, twice) into one word, C# has no bitfields, and the suite proves the packing against the LIBRARY'S own view of it rather than against itself (`rcSetCon` writes, `rcGetCon` reads, the managed properties see the same bits). ONE FINDING, the wrapper's and not the port's: `rcContextC` overrides none of rcContext's virtual timing or logging methods, so every timer entry point is reachable and inert and `getAccumulatedTime` answers -1 whatever is done to it. The Beef binding has the same surface and never said so |
| `cimgui-Beef` | 8,715 | `Imgui.Engine` | plugins | DONE, GENERATED: `Dependencies/cimgui-Net`, decision 39, by retargeting the Beef's own `generate_bindings.py` as decision 23 did for wgpu: same parsing, different emitters, because the parsing is where the knowledge of ImGui's templates, va_list functions and integer typedefs lives. 1,543 entry points, 77 enumerations and 230 structures in 9,069 lines, AUDITED against the Beef binding name for name: the entry point sets are IDENTICAL, the enumeration sets are identical, 195 structures are shared, one is renamed (`ImVector_char8` to `ImVector_char`, the element type being `char` either way) and 34 are the inline array helpers Beef needs none of. Two divergences worth knowing: a C `bool` is a `byte`, C# `bool` not being blittable across a P/Invoke, and a SIGNED bitfield member sign extends as C does, which the suite checks at both ends of its range. 8 cases, all about layout, reading values back ACROSS structures where two generated layouts and the library's have to agree. TWO THINGS A HOST MUST KNOW, both found by writing those cases: a frame NEVER COMES BACK unless the IO declares `ImGuiBackendFlags_RendererHasTextures`, because 1.92's legacy path locks the atlas and preloads every glyph range for a backend that will hand it one texture (the Imgui plugin sets that flag deliberately and says why, so what is new here is that the legacy path HANGS rather than failing); and a window is HIDDEN on the frame it is created, having no size yet, so the first frame's draw data is empty and a host reading one frame reads it as nothing drawn |

None are outstanding.

Decision 21 had both deferred backend bindings arriving WITH their backend. That is no longer so:
the user's call, 2026-12-08, was to land both bindings first and then the two backends, so that
a backend port is a port and not a port plus an argument about its binding. Both are done,
under decisions 22 and 23, and `RHI.DX12` and `RHI.WebGPU` are now unblocked.

Not ported at all, and why: `AngelScript-Beef` (341) with the scripting decision, and `dr_libs`
(2,557), which no project in the tree depends on. `cimgui` and `recastnavigation` were on this
list until decision 39 settled how they were to be bound; both are in the table above now.

## Divergences from the source trees

Every place the C# deliberately differs from Sedulous and Raptor. A divergence not written down
here gets rediscovered as a bug.

| what | where | why |
|---|---|---|
| HarfBuzz takes its own copy of a font file | `Fonts.HarfBuzz/HarfBuzzTextShaper.cs` | the Beef made its blob `HB_MEMORY_MODE_READONLY`, which has HarfBuzz keep the caller's pointer and read through it on every shape. An `IFont` hands its file over as a span whose storage the shaper cannot see: the engine's own font keeps it in unmanaged memory, but a font with a `byte[]` behind it is free to move and HarfBuzz would read where it used to be. The blob is `DUPLICATE` here, one copy per distinct font file, which is the price of not depending on that. The cache is still keyed by the file's address and length so a font and the scaled views over it share one HarfBuzz font, and that pointer is only ever compared |
| A font's bytes and its parsed info live in UNMANAGED memory | `Fonts.TrueType/TrueTypeFont.cs` | `stbtt_fontinfo` keeps a raw pointer into the font file's bytes and every metric read afterwards reads that buffer, so the Beef's `List<uint8>` field was enough: Beef does not move it. The collector is free to move a `byte[]`, and a pointer taken with `fixed` over a field is pinned only for that block, so returning one out of it is exactly the dangling pointer the ownership comment warns about. Both the bytes and the `stbtt_fontinfo` are `NativeMemory` allocations freed together, info first since it points into the bytes, which is what makes the font `IDisposable` and `CachedFont` already drives that |
| joltc's two job callback FIELDS lose a star | `Dependencies/joltc-Net/src/JoltC.cs` | the C typedefs are FUNCTION types, so `typedef void JPH_JobFunction(void*)` makes C's `JPH_JobFunction*` one function pointer. Beef's `function` is already a pointer, so the Beef writing `JPH_QueueJobCallback*` and `JPH_QueueJobsCallback*` for `JPH_JobSystemConfig`'s two fields is one level of indirection too many. Both are eight bytes, so it never showed as a layout fault, but assigning it as the Beef declares hands Jolt the address of a slot HOLDING the pointer, which Jolt then calls as code. The Beef drops the star correctly for parameters and kept it on these two fields; the C# has one pointer in both places. Verified against the vendored `joltc.h` |
| cgltf's accessor readers are documented as unchecked | `Dependencies/cgltf-Net/src/Cgltf.cs` | `cgltf_accessor_read_float`, `_read_uint` and `_read_index` compute `offset + stride * index` and read, with NO check of `index` against the accessor's `count`: an index past the end is an out of bounds read of the buffer that still returns 1, so a loader has to bound the index itself. The Beef binding did not say so. Verified by reading the vendored `cgltf.h`, not assumed, after a test asserting the opposite failed. `cgltf_accessor_unpack_floats` is the one call that does the bound, clamping to what is available, and the suite pins that instead: demonstrating the unchecked read would mean performing it |
| `unpack_bc1`'s return is documented the other way round | `Dependencies/bc7enc-Net/src/Bc7Enc.cs` | the Beef binding's comment said "zero when the block used the three colour mode", and that is BACKWARDS. `rgbcx.h` says "Returns true if the block uses 3 color punchthrough alpha mode" and `bc7enc-c` passes that straight through, so ONE means three colour punchthrough alpha and zero is an ordinary four colour block. A cook following the old comment would read transparency exactly where there was none. Settled by test, not by reading: encoding with the three colour mode forbidden gives zero. The comment is corrected here and the Beef's is left as it is, since the Beef binding still builds the native library and its text is not what either tree compiles |
| A fixed-size array field becomes an inline array | `Core/Math/Float3x3.cs`, `Float4x4.cs`, `BoundingFrustum.cs` | Beef's `float[3][3]`, `float[4][4]`, `Plane[6]` and `Float3[8]` are inline storage; C#'s counterpart is `[InlineArray]`, one struct per dimension, so `M[row][col]`, `Planes[i]` and `Corners[i]` read exactly as the Beef's call sites write them (668 for the matrices alone) and the bytes stay contiguous at 36, 64, 96 and 96. The matrices keep their two-argument `M[row, col]` indexer as the public way in. An inline array also converts straight to a span, which is how `BoundingSphereFromFrustum` passes the corners where the Beef had to copy them to a local and take its address |
| A List's elements are mutated through a span | `Core/Math/Curve.cs` and its test, `Messaging/EventBus.cs`, `Spline/SplineCurve.cs` and its test | Beef's `List<T>` indexer hands back a REFERENCE, so `curve.Keys[0].TangentMode = .Flat` edits the key in the list. C#'s hands back a copy, and the compiler refuses the field assignment outright rather than silently dropping it, so an in-place edit goes through `CollectionsMarshal.AsSpan(list)`. Whole-element assignment, `Keys[0] = key`, works either way. This will recur wherever the engine holds structs in a List |
| A container that owned memory loses its destructor | `Core/Math/Curve.cs`, `Imaging/ImageAtlasBuilder.cs`, `AtlasEntry.cs`, `Fonts/FontCacheKey.cs` | Beef's `List<CurveKey> mKeys = new .() ~ delete _` freed its list when the curve died. The collector owns it here, so `Curve` has no finalizer and nothing to dispose: it holds no unmanaged resource. Types that do get `IDisposable`, as `HandlePool` has |
| Beef's `var t;` parameter aliasing disappears | `Core/Math/Easings.cs` | a Beef parameter is immutable, so sixteen of the easings opened with `var t;` to alias it into a mutable local. A C# parameter is already a mutable local, so those lines are gone and the bodies read as the textbook forms |
| A fixed-size array PARAMETER becomes a span | `Core/Math/BoundingVolumes.cs` | `GetCorners(AABB, ref Float3[8])` becomes `GetCorners(in AABB, Span<Float3>)`, so a caller can pass a stackalloc, an inline array or a slice. The length moves from the type to a `Debug.Assert`, which is what a fixed-size array parameter gave for free, and callers say `stackalloc Float3[8]` where the Beef declared `Float3[8] c = ?`. `BoundingSphere.FromPoints` likewise takes a `ReadOnlySpan` where the Beef took a `Span`, since it only reads |
| Matrices are taken by `in` | `Core/Math/Float3x3.cs`, `Float4x4.cs`, `Quaternion.cs`, `Transform.cs`, `Projection.cs` | Raptor takes `const Float4x4&` everywhere and the Beef's own comment says large matrices are taken by `in` although its signatures do not. 64 bytes per call is worth the reference, and the read-only members are marked `readonly` so there is no defensive copy |
| `float* Data` becomes a span | `Core/Math/Float4x4.cs` | the Beef handed out a raw pointer to its sixteen floats for GPU upload. `AsSpan` and `AsReadOnlySpan` carry the length, so a copy cannot run off the end, and they need no pinning because the matrix is a value the caller holds. Its three Beef callers are two sample uploads and the glTF loader's copy in, both directions a span covers |
| `Inverse`'s scratch array is a stackalloc | `Core/Math/Float4x4.cs` | Beef's `float[16]` local is stack storage there and would be a heap array in C#. `stackalloc float[16]` keeps the allocation count at zero, which matters because this runs per visible object |
| The SIMD compute types are not ported | `Core/Math/Float4Simd`, `Vector2/3/4`, `Matrix4`, `SimdMathTests` (562 lines), against Raptor's `Simd`, `SimdVector`, `SimdMatrix`, `SimdConfig` (630) | decision 12. Nothing outside that group and its own test uses them in either tree, and the Beef ones are built on language level `float4` and `ShuffleVector` that C# has no counterpart for, so this would be a rewrite of dead code |
| Compound assignment is derived, not declared | `Core/Math/Float2.cs`, `Float3.cs`, `Float4.cs` | Beef does not derive `+=` from `+`, so each type declared four mutating compound operators beside its four binary ones. C# derives them, with the same result for a value type and one copy of the arithmetic to keep correct. C# 14 would allow declaring them, but only an in-place mutation of a large value would earn that |
| Equality takes four members where the Beef took one | `Core/Math/*.cs` | Beef's `[Commutable] operator==` gave `!=` and `Equals` for free. C# warns unless `==`, `!=`, `Equals(T)`, `Equals(object)` and `GetHashCode` are all present and agree, so each value type spells out all five. `IEquatable<T>` as well, which keeps a boxing conversion out of a generic comparison |
| `SeekOrigin` is the framework's | `Core/IO/*.cs` | the Beef declared its own, `Begin`, `Current` and `End`; `System.IO.SeekOrigin` is those three names in that order with those values. A second one would mean converting at every boundary with the framework, `System.IO.FileStream` underneath `FileStream` included, for no behaviour of its own. Each file that needs it says `using SeekOrigin = System.IO.SeekOrigin;`, so a reader sees which one it is, and `SeekOrigin.bf` is deleted rather than translated |
| `IStream` is an interface, and its typed conveniences extension methods | `Core/IO/IStream.cs` | the Beef's own comment says it is an abstract CLASS only because a Beef extension on an interface resolves when the static type IS the interface, which would have put `ReadValue` and `WriteValue` out of reach through a stream held as its own type. A C# extension method on an interface resolves through any implementer, so the name is honest and nothing is lost. It is deliberately not `System.IO.Stream`: that contract throws where this one answers, a -1 seek and an `IsValid` flag against an exception. An adapter can come when a framework consumer needs one |
| A path query returns a span of its input | `Core/IO/Path.cs`, and its test | the Beef filled a string the caller owned, because a Beef view has to represent "empty" somehow and a null view compares equal to "" only where the comparison null-checks first, which is what made those tests fail on Windows and pass on Linux. A C# span has no such hazard: a default span and an empty span are one thing to `IsEmpty`, to `SequenceEqual` and to a length. So `Filename`, `Extension`, `Stem` and `Parent` return the slice, which also drops a `scope String` from every call site. The two that BUILD a path keep a destination: `TryJoin` and `TryNormalizeLexically` fill a caller's span, and `Join` and `NormalizeLexically` beside them return a string |
| Namespace-scope functions with a name prefix become a static class | `Core/IO/Path.cs`, `FileSystem.cs` | Beef's anonymous `static {}` at namespace scope is what C# has a static class for, and the prefix each name carried was standing in for the class: `PathJoin` is `Path.Join`. The class shares its name with `System.IO.Path` and means something else, as the Beef's did; inside `Diligent.Core.IO` ours wins, and outside it both are spelled out |
| `where T : struct` becomes `where T : unmanaged` | `Core/IO/IStream.cs`, `BinaryReader.cs`, `BinaryWriter.cs` | the Beef's comment calls `struct` the strongest thing it could say about "trivially copyable", and it still admitted a struct holding a reference, which would have gone to the stream as a pointer. C# can say what was meant |
| A destructor that did work becomes `Dispose` | `Core/IO/BufferedStream.cs`, `FileRegionStream.cs`, and their tests | Beef's `~this()` flushed the buffer when the stream was deleted, which is where its tests relied on a `scope` stream ending. Nothing here runs at a known time, so the flush is `Dispose`'s and the tests say `using`. No finalizer: it would run after the borrowed stream may already be gone, and writing into that is worse than not writing |
| A string on the wire is transcoded | `Core/IO/BinaryWriter.cs`, `BinaryReader.cs` | the format is unchanged, a `uint` count of UTF-8 bytes then the bytes, because a file written by one tree has to be readable by the other. What changed is that the Beef's string was already UTF-8 and went out by memcpy, while a C# string is UTF-16: the writer encodes into a stack buffer or a rented one, and the reader decodes out of it. `ReadString` hands back a `string` rather than filling one, so the Beef's "a failed read leaves nothing behind, not a fragment" comes free. A count past `int.MaxValue` is refused as well, which the Beef never had to: its `int` is the machine's word |
| An exhaustive enum switch gains a default arm | `Core/IO/MemoryStream.cs` | Beef insists a switch over an enum covers it, so its `SeekOrigin` switch had no default and could not have one. C# admits a value that is none of the three, and a seek that cannot be made sense of is refused with -1 rather than guessed at as `Begin` |
| `MemoryStream` holds an array and a length | `Core/IO/MemoryStream.cs` | the Beef held a `List<uint8>` and drove its capacity by hand, because its `Reserve` allocates exactly what it is asked for and exact growth would make byte-at-a-time serialization quadratic. That is an array with a length and geometric growth, which is what this is; nothing in the Beef's list was being used |
| Normalising reads a drive prefix on every platform | `Core/IO/Path.cs`, and its test | the Beef read one only under a Windows conditional, while `PathIsAbsolute` next door reads one everywhere with the stated reason that a path authored on Windows has to mean the same thing here. That reason holds for normalising too, so "C:/../x" is "C:/x" on a POSIX host rather than "x". One behaviour is also one behaviour to test |
| Host-facing paths are strings, not spans | `Core/IO/FileStream.cs`, `FileSystem.cs`, and their tests | decision 8 turns a `StringView` into a `ReadOnlySpan<char>`, and these are the exception it allows for: every framework file API takes a `string`, so a span parameter would only hide a `ToString` per call. A string makes that the caller's, where it can be hoisted or avoided, and `Path.Join` hands one over ready |
| A throwing framework call becomes the answering contract at the edge | `Core/IO/FileStream.cs`, `FileSystem.cs` | the Beef's corlib answered with a `Result` and Core turned that into transferred counts, a -1 seek and an `IsValid` flag. The framework throws instead, so every call that can fail is wrapped once, here, with a filter naming the exceptions that are the file system saying no (`IOException`, `UnauthorizedAccessException`, `ArgumentException`, `NotSupportedException`). A file that will not open is a stream that is not valid, because a constructor cannot answer. Nothing above Core.IO sees an exception from a file |
| Four platform imports go, four stay | `Core/IO/FileStream.cs`, `FileSystem.cs` | gone, each for a framework call that is exactly it: `fsync` and `FlushFileBuffers` for `Flush(flushToDisk: true)`, `fchmod` for `File.SetUnixFileMode`, `GetFileAttributesW` and `readlink` for `FileSystemInfo.LinkTarget`, `CreateSymbolicLinkW` and `symlink` for `File`/`Directory.CreateSymbolicLink`. Staying, because the framework has no equivalent: `LockFileEx`/`UnlockFileEx` and `flock` (FileStream.Lock is Windows only), `CreateFileW` with `SetFileInformationByHandle` for the POSIX-semantics rename, and `GetFinalPathNameByHandleW` with `realpath` for resolving links. `MoveFileExW` goes too, since `File.Move` with overwrite IS it. The Beef's `FILE_RENAME_INFO` struct becomes the ABI's offsets written out, which is also what keeps the record reflection-free for the AOT player, and OVERLAPPED stays the engine's own blittable declaration rather than `NativeOverlapped`, whose handle fields the interop generator will not marshal without turning runtime marshalling off for the whole assembly |
| `ListDirectory` goes through `FileSystemEnumerable` | `Core/IO/FileSystem.cs` | the Beef's contract is that the name is only valid during the call, and the framework's one route that keeps it so is the `ref FileSystemEntry` a `FileSystemEnumerable` transform is handed: its `FileName` is a span into the platform's own buffer, where `Directory.EnumerateFileSystemEntries` would allocate a string per entry. The entry is addressable only inside the transform, so the callback runs there and the enumeration yields nothing anyone looks at. It also leaves the self and parent links out, which the Beef skipped by name |
| `FileStat` is one stat, and is `TryStat` | `Core/IO/FileSystem.cs`, and its test | the Beef walked the parent directory looking for the entry, because that was the one place its corlib gave size and modification time together. A `FileInfo` gives both from one stat, and its `Exists` is false for a directory as well as for something absent, which is both of the cases the walk was ruling out. The name follows the C# rule for a bool with an `out`, as `TryResolveLinks` does for `PathResolveLinks` |
| `DeleteFile` is idempotent | `Core/IO/FileSystem.cs` | the framework treats an absent file as deleted where the Beef's primitive reported the failure. Every caller in Core wants the file gone, and none reads the answer to find out whether it had been there |
| The host's own folders are asked for by name | `Core/IO/FileSystem.cs`, `Core/SystemPaths.cs` | `AppContext.BaseDirectory` for the executable's folder, which is the folder holding the application's files in every hosting mode where the process path names the shared host instead; `SpecialFolder.UserProfile` for the home folder, which is $HOME and %USERPROFILE% each on its own platform; and `SpecialFolder.LocalApplicationData` for the user data root, which is XDG_DATA_HOME or ~/.local/share and LOCALAPPDATA, so the Beef's conditional ladder is one call and a missing LOCALAPPDATA no longer loses the folder. Android keeps its fallback to the temp folder |
| `UserDataDirectoryName` is "Diligent" | `Core/SystemPaths.cs` | the Beef said "Sedulous". It is the one string in the port that decides where a player's saves and settings land on disk, so it is the engine's own name rather than something inherited. Open question 6 |
| A log message is an interpolated string handler | `Core/Logging/LogMessage.cs` (new), `ILogger.cs`, `LoggerExtensions.cs`, and their tests | the Beef passed a format string and `params Object[]` to every logger so an implementation could check the level before paying to format, which cost the boxing of every argument whether the line was wanted or not. Decision 8 names the interpolated string handler as the counterpart of that pattern, and it does the same job better: the compiler asks the handler, before evaluating a single hole, whether to build at all, so a filtered call pays nothing and never even reaches for its arguments, which is what the probe in the tests now counts. An emitted line is built in a pooled buffer and handed on as a span, so it allocates nothing either. The cost is that Beef's `{}` holes become C# `{value}` ones at every call site, which the `{}` to `{0}` rewrite would have cost anyway |
| The level-named frontend carries its level as a TYPE | `Core/Logging/LogMessage.cs`, `LoggerExtensions.cs` | a handler learns its arguments from the method's parameters, and its constructor is the only place that runs before the holes are evaluated. `LogTrace` has no level parameter to point at, so the level arrives as `LogMessage<TraceLevel>` and a `static abstract` tag interface hands it over. One generic handler, six one-line tags, and `LogWarning($"...")` stays as short as the Beef's |
| `ILogger.Log` is `Write`, and takes the finished line | `Core/Logging/ILogger.cs`, `BaseLogger.cs` | the member no longer formats anything, because the handler did that before the call, so the name says what is left: write this line. `BaseLogger.LogMessage`, the abstract one a sink implements, is `WriteFormatted` for the same reason, and because `LogMessage` is now the handler's name. `IsEnabled` moves onto the interface, since the handler asks it through there and that is the one place that knows whether a composite's own level has already said no |
| Ownership flags are gone | `Core/Logging/BaseLogger.cs`, `GlobalLogger.cs` | the Beef paired a formatter with an owns flag, and a global logger with another, because something had to delete them. The collector does that here: a formatter is a property whose null restores the default, and the global's two-way shape survives as one rule instead of a flag, `Shutdown` disposing what is installed if it holds anything and `Detach` handing it back without |
| `Compiler.ProjectName` has no counterpart | `Core/Logging/BaseLogger.cs` | a Beef logger's name defaulted to the project that constructed it, resolved at the call site by the compiler. C# has nothing that names the calling project at compile time, and the reflection that would name the calling assembly is not something the AOT player can rely on, so the name is a parameter the constructor requires rather than one it guesses wrong |
| The formatter walks its template once | `Core/Logging/DefaultLogFormatter.cs`, `ILogFormatter.cs` | the Beef appended the template and ran three `Replace` passes over it, each of which had to turn the message into a string of its own. This appends each run of literal text and substitutes each placeholder where it stands, with the same result, the default template's doubled brackets included. The line is built in a thread-static StringBuilder, so a logger called from any thread allocates one buffer per thread and none per line. `ILogFormatter.Format` the PROPERTY is `Template`, because C# will not have a property and a method of one name on one type |
| A retained log record is read without being copied out | `Core/Logging/RingLogger.cs`, `LogRecord.cs`, and their tests | the Beef copied the text into a string the caller owned, because a record is a value type and a view into one would have pointed into whichever copy the caller held. `CollectionsMarshal.AsSpan` takes the span from the List's own storage, which is not a copy, so `GetMessage` hands one out and says only that the next write may move on. The record's inline array is 256 CHARACTERS rather than 256 UTF-8 bytes, so it is 520 bytes rather than 264, and a truncation can halve a surrogate pair where the Beef's halved a multi-byte sequence. `Unsafe.SkipInit` is Beef's `LogRecord record = ?`, and keeps the 512-byte clear per line that the Beef's comment went out of its way to avoid |
| A composite owns what it is given | `Core/Logging/CompositeLogger.cs`, and its test | the Beef's `Add` took an owns flag so that something could delete a child. One rule replaces it: adding hands the logger over, `Remove` takes it back, and `Dispose` disposes the children that hold anything, which is the chain the Beef had when a global logger owned a composite that owned a file logger |
| `FileLogger` is on Core's own IO | `Core/Logging/FileLogger.cs`, and its new test | the Beef built it on corlib's FileStream and its comment said that was the one thing here that would change when Core's IO landed. `FileMode.Append` is its OpenOrCreate-and-seek-to-the-end, and the line is encoded to UTF-8 on the way out, where the Beef's string was already UTF-8 and went out as it stood |
| `DebugLogger` writes through Trace | `Core/Logging/DebugLogger.cs` | C#'s `Debug.WriteLine` is compiled out of a build without DEBUG defined, and a debugger logger is still wanted in a release build that is being debugged. Trace's default listener is the same OutputDebugString this was reaching for |
| The zone offset is the framework's | `Core/WallClock.cs`, and its test | the Beef read it from the platform and said why: its corlib's TimeZoneInfo.Local is UTC off Windows, because the tz file reader is a stub. This framework reads the system's zone database on every platform, so `FileTimeToSystemTime`, `SystemTimeToTzSpecificLocalTime`, `SystemTimeToFileTime` and `localtime_r` are gone and the function is one call. `CivilTimeOf` stays the arithmetic it was: handing it to DateTime would be shorter and would throw outside the years 1 to 9999, where this answers for any Unix time at all |
| `Process` is on the framework's, and its arguments go whole | `Core/Process.cs`, and its test | `System.Diagnostics.Process` is the platform calls one layer down, as Core.IO is on the framework's file APIs; what Core owns is the three-way exit code, the output bounded to its last 16 MiB, and a timeout that kills what it started. ArgumentList passes each argument whole, so the command line the Beef had to build and quote by hand is gone, except for the one case that needs it. The two pipes are still drained concurrently, for the reason the Beef's comment gives at length. `LaunchDetached` is LESS detached: forking a process with a managed runtime in it is not something the runtime supports, and ProcessStartInfo has no creation flags, so the double fork, the setsid and the new process group are gone and what survives is that nothing waits on the child. Its PATH search is written out, since `SearchPathW` is Windows only, and a `.cmd` or `.bat` still goes through cmd.exe with a command line built by hand, because cmd parses its own |
| A crash note hangs on an unhandled exception | `Core/CrashNoteScope.cs`, and its test | the Beef registered a crash WRITER with its runtime, which ran on the crashing thread however it died, a hard fault included. This runtime has no such hook, so the note is printed by an unhandled exception handler, which covers a managed crash and NOT a native fault in a plugin, which is the case the facility was made for. `WriteNote` is the writer itself, separately callable, so a crash reporter can hand it the note without an exception. The scope is a `ref struct` used with `using`, which is Beef's `scope`, and the notes go in one buffer per thread rather than in each scope, since a C# scope cannot hand out a pointer into itself |
| The job system is the engine's own, not Task | `Core/Threading/JobSystem.cs`, and its test | the framework's thread pool and Task give neither caller participation (a thread that waits runs jobs itself, which is what keeps a zero-worker pool correct and the main thread unblocked under WASM) nor a stable slot per worker to index per-worker scratch with, and both decide for themselves how many threads to run. The frame owns those three things, so the pool stays the engine's. What the framework does supply is the parts underneath: `Environment.ProcessorCount` for the core count the Beef had to ask the platform for, `lock` for its Monitor, and a `SemaphoreSlim` for its latching WaitEvent, which counts the wakes rather than latching one, so a worker may wake to find another took the job and looks again |
| Reference counting and delegate ownership go | `Core/Threading/JobItem.cs`, `Counter.cs`, `JobSystem.cs` | the Beef's pool OWNED each job's delegate and deleted it once it had run, and its destructor freed what was still queued. The collector owns delegates here, so none of that is written, and a pool destroyed with work in it leaks nothing. `Counter` loses more than that: `Wait` ended with a fence that took the counter's lock, so a caller destroying the counter the moment Wait returned could not free it underneath the thread that had just driven the count to zero inside that lock. Nothing can free it now, so the fence is gone. Its three fields are `internal` where the Beef reached them with `[Friend]` |
| A thread's name is the framework's | `Core/Threading/ThreadNames.cs`, and its test | the Beef kept the first 31 bytes in a fixed per-thread buffer, so that naming a thread allocated nothing. `Thread.CurrentThread.Name` allocates the one string, which happens once per thread, and in exchange the name is what a debugger's thread list and an external profiler show as well. The 31-byte cut goes with the buffer |
| A test never asserts inside a job | `Core.Tests/Threading/JobSystemTests.cs` | the Beef's bodies asserted on worker threads, and could. An exception on a worker thread here is nobody's to catch and takes the process with it, so a body records what it saw and the assertion is made on the thread that waited. The classes that install job hooks, which are process-wide, share an xunit collection, because classes otherwise run in parallel and one class's hooks would count another's jobs |
| A task handle is not reference counted | `Core/Threading/TaskPool.cs`, and its test | the Beef's pool held one reference until the Pump that handed the handle back, and whoever kept it longer took another. The collector keeps what anyone holds, so AddRef and ReleaseRef go from the type and from every call site, and a handle kept past its Pump is simply still valid. What survives of the Beef's deleting each delegate on the thread that used it is that the work and the completion are each let go of as soon as they have run, so what they captured is not held until the next Pump. `TaskHandle` carries a CA1001 suppression with its reason: its cancellation source has no single owner to dispose it, holds nothing to release, and disposing it would make `Token` throw for a caller still holding the handle |
| A scalar moves as a span, not a `void*` | `Core/Serialization/ISerializer.cs`, `Serializer.cs`, `Serialize.cs` | the Beef moved bytes through a `void*` and a kind. A managed pointer into a field cannot be handed out as an unmanaged one without pinning it first, so these take a `Span<byte>`, which also carries the length: a backend can check that what it was given is the width the kind names. `Blob` likewise loses its separate size. `Text` takes a `ref string`, because a C# string is immutable and reading has to replace the one it was handed rather than fill it |
| The `Serialize` free functions are a class called `Serializing` | `Core/Serialization/Serialize.cs` | the Beef declared them at namespace scope, so a body said `Serialize(ar, ref value)` with no qualifier. A C# class cannot hold a member of its own name, so the class is `Serializing` and a body says `using static Diligent.Core.Serialization.Serializing;`, which leaves every call site in the engine reading exactly as the Beef's did. `SerializeValue` and `SerializeEnum` keep their separate names for the same reason, although the Beef's reason for them (its overload set resolving where a generic body was compiled) is not C#'s; what IS the same is that the generic dispatcher has to cast to a concrete type before calling, or it binds straight back to itself. `SerializeList` for objects is `SerializeObjectList`, since C# cannot tell two generic overloads apart by their constraints |
| `ScalarKind.Size` is an extension method | `Core/Serialization/ScalarKind.cs` | a Beef enum carries members and a C# enum does not, so `kind.Size` is `kind.Size()` |
| A version chain is read through locals | `Core/Serialization/VersionedPayload.cs` | the Beef took the address of a list element's field and read straight into it. `SerializedDataVersion` is readonly here, which is the better shape for a value nothing else mutates, so the loop reads into a local pair and writes the entry back. The envelope on the wire is unchanged, which its schema test pins |
| A renamed type's test is new | `Core.Tests/Serialization/VersionedPayloadTests.cs`, `SerializableRenames.cs` | `SerializableRenames` is what lets a payload saved under a type's former name still read, and the Beef tested it nowhere. It has a case now, which needed one new member, `Clear`, so the test does not leak a rename into another. Its two tables are plain dictionaries built eagerly where the Beef built them lazily, because C# runs a static initialiser before the first access and Beef does not promise that order |
| `Serializing.Serialize` is spelled out inside a serializable type | `Core.Tests/Serialization/HandWrittenSample.cs`, `StaleVersionSample.cs` | a type implementing `ISerializable` has its own member called Serialize, and a member wins over a `using static` import, so a body calling the free function has to name the class. The Beef named its namespace at exactly those sites for exactly that reason, and a generated body will do the same |
| Reference counting is the collector's job | `Core/Memory` (dropped), and every type that held a count | decision 14. What the count was for was memory, and the collector owns that; the weak half is `WeakReference<T>`. What survives is the other thing a destructor did: a type whose death does something gets `IDisposable` and an owner that disposes it, which is why `FileLogger`, `FileStream`, `BufferedStream`, `FileRegionStream`, `JobSystem`, `TaskPool` and `CompositeLogger` are disposable and `Curve`, `CancelToken` and `TaskHandle` are not |
| An attribute is a sealed class, and `ReflectUser` has no counterpart | `Core/Reflection/*.cs` | a Beef attribute is a struct and a C# one must derive from `System.Attribute`, so all fifteen are sealed classes. The bigger difference is what `[AttributeUsage(..., .ReflectAttribute, ReflectUser = .Type | .NonStaticFields)]` did: Beef's reflection is opt in, so the attribute carried the opt-in with it and declaring a component WAS asking for its fields to be findable. C# reflection is not opt in, so nothing is needed to SEE them under CoreCLR; what the player needs is for them to survive trimming and AOT, and an attribute cannot ask for that on its user's behalf. The descriptor generator is what roots them, which is one more reason it is a stage 0 item. It EXISTS as of 2026-12-06 (`Core.Generators/ReflectCatalogGenerator.cs`): [Reflect] names a type and the generated descriptor keeps it. Stage one describes; the accessors a component's field walk needs are open question 6 |
| `SerializableComponent`'s identity is `StoredTypeId` | `Core/Reflection/SerializableComponentAttribute.cs` | `System.Attribute` already has a `TypeId`, and it means which attribute instance this is for a duplicate check. Hiding a framework member whose meaning is unrelated is worse than a longer name |
| The inspector marks share names with `System.ComponentModel`'s | `Core/Reflection/*.cs` | `DisplayName`, `Description`, `Category` and `ReadOnly` all exist there, and these are the engine's own anyway: the set has to be uniform, and `Range`'s step and `References` have nothing there to be. Nothing is ambiguous unless a file imports that namespace, which engine code has no reason to |
| `[Serializable]` is `[Serialized]` | `Core/Serialization/SerializedAttribute.cs`, and 286 sites to come | `System.SerializableAttribute` exists and `using System;` is in every file, so `[Serializable(3)]` would be an ambiguous NAME at every one of those sites, before any overload resolution. The Beef had no such clash. Everything else about it is unchanged, including the three arguments and their defaults |
| A serialized type must be `partial`, and its generated body is an EXPLICIT implementation | `Core.Generators/SerializeGenerator.cs`, and every serialized type | Beef's comptime added members to any type and added the interface to it; a C# generator adds them to another part of the same declaration, so there has to be one, and it says so (DLG0001) rather than silently emitting nothing. The body is `void ISerializable.Serialize(...)`, as the Beef's was, and for the reason the Beef only hinted at: a type whose base also carries the attribute would otherwise declare a public Serialize that HIDES the base's, where what a derived body is is the whole chain's. The cost, which the Beef's comment names, is that a direct call cannot reach it, so a serializable FIELD moves through the free function |
| The generated type id is `StableTypeId` | `Core.Generators/SerializeGenerator.cs` | the Beef emitted a `TypeId` const. `TypeId` is the name of the runtime helper class that computes it, and a member of that name inside a type would shadow the class for every other line in that type. The generator carries its own copy of the FNV hash, because it cannot reference Core, and a test asserts the two agree: a disagreement would not break a build, it would orphan every asset already written |
| A generated body walks FIELDS, so a property is a silent hole | `Core.Generators/SerializeGenerator.cs`, `NotSerializedAttribute.cs` | the Beef walked fields too, and Beef's data types are fields, so it never had to say so. C# habit reaches for an auto-property, which the walk cannot see and which would be data that is quietly not stored: the exact class of bug the rest of this design goes out of its way to prevent. The generator warns (DLG0003), and `[NotSerialized]` now applies to a property as the way to say it was meant to be left out. A base's PRIVATE field is the same kind of hole from the other side, and is an error (DLG0002), where the Beef's walk would have emitted a name that does not compile |
| No scripting | `Script`, `Script.Facades`, `Script.Resource`, `Script.Pipeline`, `Http.Script`, `Mcp.Script`, and the three VM plugins | the host language is the script language. 6,247 code and 4,114 tests dropped at the bottom rather than patched out at the top |
| `GUI` loses its `Script` edge | `Scene/GuiScript.cppm` (136 lines), `ScriptDelegate` on a node, in `Tween` and in `Toast` | the facade has no caller and a node's script delegate is a C# delegate. `GUIReflectionImpl` is not script code and becomes generated descriptors |
| `Net.Manager` RPC dispatch | `ScriptRpcHandler`, `ScriptRpcKind`, `ScriptBinding` | a delegate table, smaller than what it replaces |
| Registration rows dropped | `Net.Replication`, `Pipeline.Registration` | one script root type, a facade name, the script cook's row |
| Vulkan is the first RHI backend | wave 4 | runs on every desktop and on Android, binds the system loader rather than a prebuilt library. `RHI.DX12` and `RHI.WebGPU` deferred |
| Allocators are threaded from the C++, not the Beef | everywhere `IAllocator` appears in Raptor, 963 production sites | Beef is manually managed and answers ownership with `delete` and `scope`. C# has a GC, so Raptor's allocator parameter is the structure that keeps the frame path off the managed heap |
| The prebuilt native archives are not tracked | `Dependencies/*/dist/` | Sedulous commits 271 files and 548MB of Beef-era static archives. The C# side builds its own, and CoreCLR wants shared libraries |
| `Policy` has no module | wave 1 | a source-less CMake interface target in Raptor; in C# the job is `Directory.Build.props` |
| `Core/Memory` is not ported | `RefControl`, `WeakRef`, `SharedObject`, `LeakProbe`, 255 lines | manual reference counting is what a GC is, and `LeakProbe` is a Beef leak-check harness with no counterpart. `WeakReference<T>` covers the one case that remains |
| Core carries script surface that goes | `Core/Reflection` (12 files, 437 lines) and `Math/GuidScripting.bf` (32) | the no-scripting decision reaches into Core: `ScriptWeakTable`, `ScriptWeak`, `ScriptableAttribute`, `ScriptNameAttribute`, `ScriptMemberPolicy`, `ScriptDomains`, `ScriptCounted`, `SceneFacadeAttribute` and four more. Engine-wide the same decision deletes 605 `[Scriptable]` attribute sites as they are met |
| `Round` must name its midpoint mode | `Core/Math/Math.cs` | the framework's default is banker's rounding, so a literal `MathF.Round(x)` sends 2.5 to 2 and silently disagrees with both source trees wherever a tie lands. Raptor calls `std::round` and Beef's extern `Round` lands on `roundf`, both half away from zero, so this passes `MidpointRounding.AwayFromZero`. The Beef's own test for it is why this was caught |
| Scalar trig is single precision | `Core/Math/Math.cs` | the Beef computed in double and narrowed, because its corlib has no float trig. Raptor calls `std::sqrt(f32)` and `std::sin(f32)`, so `MathF` is the closer of the two to the C++ as well as the faster. A last bit may differ from Sedulous for the same input |
| Beef's namespace-scope `static {}` blocks become one partial class | `Core/Math/*.cs` | Beef spells free functions as an anonymous static block per file, so a caller writes `Clamp(x, 0, 1)` unqualified. `static partial class Math` is the counterpart: each file adds its own overloads, so `Lerp(Color, Color, float)` stays in the same overload set as `Lerp(float, float, float)`, and a caller writes `using static Diligent.Core.Math;`. It shadows `System.Math` inside the engine, with the same outside-the-namespace caveat as `Random` |
| A struct constant becomes a static readonly field | `Core/Math/Color.cs`, `Color32.cs` | C# allows `const` only for the primitives, so `Color.White` and the rest are `static readonly`, as the framework's own colour types have them |
| `new T()` and `default(T)` differ on every type with field initialisers | `Core/Math/Color.cs`, `Color32.cs`, `Quaternion.cs`, `Transform.cs` | Beef's field initialisers applied to every way of making a value. C# runs the parameterless constructor for `new T()` and skips it for `default(T)`, so the zeroed form is a transparent colour, a quaternion that is not a rotation, and a transform whose zero scale collapses what it is applied to. Each is pinned by a test, and `Transform` keeps the Beef's own warning about it: there the trap was a `const Transform` folded without its initialisers, which C# cannot write at all |
| No compile-time assertions | `Core/Math/MathTests.cs`, `Float2Tests.cs`, `Float3Tests.cs`, `Float4Tests.cs` | Beef's `Compiler.Assert` in a never-called method stopped the BUILD when a constant was wrong or a struct's layout moved. C# has no comptime assert, so those facts are checked at run time with the rest. The layout cases keep their force: `Unsafe.SizeOf<T>()` and `Unsafe.ByteOffset` through the tests' `Layout` helper, which needs no field name string and nothing the trimmer can lose, where `offsetof` was a keyword |
| `HandlePool.Get` hands back a reference, not a pointer | `Core/Containers/HandlePool.cs` | the Beef returned `T*` into a slot. A `ref T` is what the collector tracks, so the value may be a managed type and the slot still never moves out from under it. Absence is `Unsafe.NullRef<T>()`, which `Unsafe.IsNullRef` tests, and a `TryGet` is there for callers that want a copy. The test's pointer-identity assertion becomes `Unsafe.AreSame`, which asks the same question |
| A `HandlePool` is disposable | `Core/Containers/HandlePool.cs` | the Beef freed its pages in a destructor. The pages are the collector's here, so what Dispose is for is the pool id, of which there are 255 per handle type. A pool never disposed holds its id until the process ends, where Beef's scope exit released it |
| Ordered atomics become `Volatile` | `Core/Containers/HandlePool.cs` | Beef spells the ordering on the operation (`Interlocked.Store(ref x, v, .Release)`). C# has `Volatile.Write` and `Volatile.Read` for release and acquire, and a plain read for relaxed |
| `HandleLabels` describers close over their owner | `Core/Containers/HandleLabels.cs` | the Beef paired a function pointer with a `void* context`, because a Beef function pointer carries no state. A C# delegate closes over its owner, so the context parameter is gone. Its debugger entry point is `[UnmanagedCallersOnly]` rather than `[Export, CLink]`: a real exported symbol in the NativeAOT player, not exported under CoreCLR, where a debugger calls the managed `Describe` instead |
| `FixedList`'s capacity is a type, not a constant | `Core/Containers/FixedList.cs` | the first language gap in the port. Beef has const generic parameters, so `FixedList<ColorAttachment, const 8>` sizes an inline array from a compile time integer; C# has none. The capacity arrives as an `[InlineArray]` buffer type instead (`Buffer2` to `Buffer32`) and the list reads its length back from `sizeof(TBuffer) / sizeof(T)`. Both real uses in the engine are behind an alias, so no call site gets longer |
| `FixedList` has one equality, not three | `Core/Containers/FixedList.cs` | Beef selected an implementation by constraint: pairwise `Equals` for a value type, REFERENCE IDENTITY for a class, a mixed hash for anything hashable. C# cannot overload by constraint. The pairwise one through `EqualityComparer<T>.Default` is kept; the identity one had no caller, since `ColorAttachment` is a struct and the only list of a reference type was in a test |
| `FixedList` throws where Beef asserted | `Core/Containers/FixedList.cs` | `Runtime.Assert` compiles out of a release build; an overrun of a bound that cannot legitimately be exceeded should not become silent memory corruption, so it is an exception |
| `Sha256` is the framework's, not hand written | `Core/Sha256.cs` | the Beef implemented the compression function itself because Beef has no crypto library. `IncrementalHash` and `SHA256.HashData` are hardware accelerated and audited. The type's shape is kept so its callers read the same; the one change a caller sees is that it now holds an unmanaged object and is disposable |
| `SystemEntropy` is the framework's, not two P/Invokes | `Core/SystemEntropy.cs` | the Beef called `getentropy` and `BCryptGenRandom` directly, with platform ifdefs and 256 byte chunking. `RandomNumberGenerator.Fill` is a wrapper over the same two OS calls. The `bool` signature is kept, with the framework's exception caught, because its callers were written against it |
| `Random` is NOT the framework's | `Core/Random.cs` | PCG32 is ported exactly, constants and output function included. `System.Random` promises nothing across versions or platforms, and content generated from a seed has to come out the same next year. It keeps the Beef's name and shadows the framework's: free inside the engine, where enclosing-namespace lookup wins, but a file outside `Diligent.*` with both `using System;` and `using Diligent.Core;` gets CS0104 and must alias or qualify. Game code and samples are that case |
| `Guid.Generate` becomes `GuidGeneration.Generate` | `Core/GuidGeneration.cs` | the Beef was an `extension Guid`, so these read as static members of Guid. C# cannot add a static member to another type, so they are named on a class of their own. C# 14 extension members could restore the original call shape later |
| `HashText` transcodes rather than casting | `Core/Hashing.cs` | Beef's `String` is UTF-8, so its loop hashed each `char8` as a byte. A C# `char` is a UTF-16 code unit, so the literal translation agrees for ASCII and silently disagrees for everything else, which would change saved type ids without failing a test. Runes are decoded and encoded one at a time instead, and the non-ASCII case is now a test |
| Append-to-a-caller's-String becomes a formattable value | `Core/ByteSize.cs`, and the pattern for the other 676 `AppendF` sites | Beef wrote text without allocating by appending into a caller's `String`. The C# counterpart is `ISpanFormattable`, which an interpolated string handler calls straight into its buffer |
| Heap allocation is not visible in the source | everywhere | Beef's `new` means the heap and `scope` means the stack, 9,001 and 18,243 sites across Foundation and Pipeline, so a grep audits it. C# has neither: `new` on a struct allocates nothing, the 1,338 `= .()` literals become `new()`, allocation happens with no `new` at all (boxing, capturing lambdas, `params`, iterators, LINQ), and the JIT may stack-allocate a `new`. Replaced by `[NoAlloc]` with an analyzer, the runtime tripwire, and constructing through `arena.Alloc<T>()` on the frame path |
| A type neither source tree's managed half has, `DynamicLibrary` | `Core/Library/DynamicLibrary.cs`, and its tests | Sedulous never opens a library and has nothing of the kind, not one `BfpDynLib` call: Beef links every native dependency into its own binary, so there is nothing to open. CoreCLR cannot link native code at all, which is decision 17, so the host has to load it, and the callers are Raptor's two: a plugin, and an API whose entry points come from a driver rather than from a link, which is Vulkan. The shape is Raptor's member for member, with two differences the language forces. `GetSymbol` hands back a bare `nint` where Raptor's `GetSymbol<T>` hands back the typed pointer, because a C# type argument may not be a function pointer type, so the cast stays at the call site; and there is no constructor taking a path, because a constructor cannot return a `Result` and `new DynamicLibrary(path)` would read as though it had worked. No finalizer either, for the reason Raptor's `Detach` gives: a library its owner forgot stays mapped, which costs address space and nothing else, where a finalizer would be free to unmap it under a function pointer still in use |
| The binding's functions live on a class, not in the namespace | `Dependencies/SDL3-Net/src/*.cs` | Beef declares `[CLink] public static extern` at namespace scope, so a call reads `SDL_Init(...)` after `using SDL3;`. C# has no function in a namespace, so every function and constant goes on `public static partial class SDL` and a consumer writes `using SDL3;` with `using static SDL3.SDL;`, which gets the Beef's call shape back exactly. The types stay at namespace level, as the Beef has them |
| An opaque SDL type is a typed handle, not a pointer | `Dependencies/SDL3-Net/src/*.cs` | the Beef declares an empty `[CRepr] struct SDL_Window` and passes `SDL_Window*`, which would make every line of the consuming shell `unsafe`. A one field `readonly struct` over `nint` is the same thing to the ABI, is ordinary safe code to hold and compare, and is what PortPlan's own mapping table called for. A C `SDL_Window*` is therefore `SDL_Window` here and `SDL_Window**` is `SDL_Window*`: the opaque type absorbs one star |
| `const char *` is `byte*`, not a marshalled string | `Dependencies/SDL3-Net/src/*.cs` | a `string` parameter allocates on every call, and the engine's rule is that an allocation is visible where it happens. The callers transcode, which is also what the Beef did with its UTF-8 `char8*` |
| A variadic function is declared without its ellipsis | `Dependencies/SDL3-Net/src/*.cs`, 16 functions led by `SDL_SetError` and the nine `SDL_Log*` | C# cannot declare the arguments after a C format string, and dropping these functions would drop how a backend reports an error. The fixed parameters are declared and the caller formats first, which is what a C caller does when it has nothing to substitute, so the ABI holds. Each one says so in a comment above it |
| An enum member is a number, with the C expression beside it | `Dependencies/SDL3-Net/src/*.cs` | SDL computes many of them through its own macros: `SDL_PIXELFORMAT_RGBA8888` is one `SDL_DEFINE_PIXELFORMAT` over four members of three other enums, and C# cannot call a macro. The generator works the value out and emits the number with the C text in a comment, so the result is checkable by eye against the header. A test checks several of them against what the library itself makes of the same thing |
| The binding's doc comments are `/* */`, not `///` | `Dependencies/SDL3-Net/src/*.cs` | SDL's comments are full of `\param`, `<` and `>`; C# would read them as XML and reject them, with warnings as errors. They cross over verbatim as ordinary comments instead, which is what the Beef did with them too, and the project generates no documentation file |
| The generated binding is little endian | `Dependencies/SDL3-Net/generate.py` | SDL declares `SDL_AUDIO_S16` and `SDL_PIXELFORMAT_RGBA32` inside `#if SDL_BYTEORDER == SDL_LIL_ENDIAN`, so a generator that kept both branches would declare each twice. The generator decides that one conditional, since every platform this engine targets is little endian, and keeps both branches of any conditional it cannot decide (`#ifdef SDL_PLATFORM_WINDOWS`), because a binding wants every platform's entry points and a P/Invoke for a function this platform's library lacks costs nothing until it is called |
| `SDL_AppInit`, `SDL_AppIterate`, `SDL_AppEvent`, `SDL_AppQuit` and `SDL_main` are absent | `Dependencies/SDL3-Net/src/SDL_main.cs` | the Beef declares all five, but they are not SDL's to export: the APPLICATION implements them and SDL calls them, which is why the header marks them `SDLMAIN_DECLSPEC` rather than `SDL_DECLSPEC`. An import of a symbol the library does not have would fail at the first call. The player will export them with `[UnmanagedCallersOnly]` when it uses the callback entry points, and that is its code, not the binding's |
| A module's free functions are called through `using static` | `Code/Foundation/Diligent.Lod/LodMath.cs`, and every module after it | Beef's `using Sedulous.Core;` brings in that namespace's free functions, so `TransformPoint(center, view)` and `Pow(2, -bias)` read unqualified. C# has no free function, and Core put them on `public static partial class Math`, so a module that wants the Beef's call shape writes `using static Diligent.Core.Math;` beside its `using Diligent.Core;`. Where the two collide, the file says which it means, as `Core.Tests` already does with `Math.Determinant` |
| A Beef span over a fixed buffer becomes a collection expression | `Code/Foundation/Diligent.Lod.Tests/LodMathTests.cs` | the Beef's tests built a `Span<float>` through a `float[3]*` and a helper, because the storage had to outlive the call. A C# collection expression into a `ReadOnlySpan<float>` is compiled to readonly data in the assembly, so the helper has nothing left to do and the literal sits where it is read |
| `Span<T>` in a signature becomes `ReadOnlySpan<T>` where nothing writes | `Code/Foundation/Diligent.Lod/LodMath.cs` | Beef has one span type, so a read-only parameter is still `Span<float>`. C# has both, and a threshold table is read. The call sites are unchanged, since an array and a collection expression both convert |
| An event payload is an `object?`, not a `Variant` | `Messaging/PendingEvent.cs`, `EventBus.cs` | `Variant` is Beef's CORLIB type, not Sedulous's, so there is nothing in Core to port: the C# counterpart of a payload that may be anything is a reference. What goes with it is the ownership. The Beef's bus OWNED each payload and disposed it once delivered, so `PendingEvent` was `IDisposable` and a dropped queue had to walk itself freeing them; here the collector owns the payload, `PendingEvent` is a readonly struct with nothing to dispose, and dropping the queue is `Clear()`. A value payload boxes on publish, which the Beef's `Variant.Create` did too |
| `Unsubscribe` loses its `deleteCallback` argument | `Messaging/EventBus.cs`, `EventSubscriber.cs` | the Beef's bus could TAKE a callback and delete it as the entry left, after it had returned if it was the one running, for an owner that frees its handlers mid drain. A delegate is collected when nothing holds it, so there is nothing to hand over and nothing to time: the argument, the `DeleteCallback` field and `DeleteHandedOver` are all gone, and the bus's own list is what keeps a subscribed callback alive. The `Dead` flag stays, because it is not about memory: it is what stops a handler hearing anything more while the list is frozen for the drain |
| A `scope` collection inside a per frame method becomes a field | `Messaging/EventBus.cs` | Beef's `scope List<PendingEvent>()` inside `Drain` cost nothing, since a scoped list dies with the call. A C# list is a heap object, and `Drain` runs every frame, so the batch is a field cleared per pass instead. Safe because a drain cannot reenter, which the method already guarantees for its own reasons |
| A file that imports both `System` and `Diligent.Core` aliases `Math` | `Spline/SplineCurve.cs`, and every module that needs a span and Core's maths | the two namespaces both have a `Math`, so the bare name is CS0104 as soon as a file wants `Span<T>` and `Float3` together. `using Math = Diligent.Core.Math;` says which, in the file that needs it, the way `Core.Tests` already aliases `Path`. `using static` does not answer this one: `SplineCurve` has a `Length` property of its own, and a member always wins over an imported name, so `Math.Length` has to be written out anyway. This is the same collision as decision 16's `Random`, and it will recur in any module that does maths on spans |
| A struct that serializes itself declares the method and not the interface | `Spline/SplinePoint.cs` | the generator's self-serializing path emits `field.Serialize(ar)` straight onto the field, so the method alone is the whole contract, and the Beef declared no interface either. Implementing `ISerializable` would box the point on every write, which is what DLG0004 exists to refuse |
| The JSON parser counts characters where the Beef counted bytes | `Json/JsonParser.cs`, `JsonParseResult.cs`, and their tests | a Beef String IS UTF-8, so the parser worked in bytes and a reported position was a byte offset; a C# string is UTF-16. They agree over every delimiter JSON has, so the only visible difference is a position inside a string literal that carries non-ASCII text before the fault, and the length a decoded escape reports: U+00E9 is one char here and was two bytes there, U+1F600 is a surrogate pair here and was four bytes there. The two tests that counted those bytes check the codepoint AND the UTF-8 byte count now, so what they were pinning down is still pinned down |
| A value's text goes into a StringBuilder, through Write and ToJson | `Json/JsonValue.cs` | Beef's `ToString(String outText, bool pretty)` appends into a caller's string, which is how Beef writes text without allocating. The counterpart is a StringBuilder, and the name is Write: an overload of ToString that takes arguments reads as the framework's formatting and is not it. `ToJson()` is there for the caller that wants just the one string, and `ToString()` is `ToJson()` |
| A Beef struct's field initialisers have no counterpart for `default` | `Shell/WindowSettings.cs`, `TouchPoint.cs`, `Screen.cs` | Beef runs a struct's field initialisers for `WindowSettings()` and not for a defaulted one, and C# is the same, so the Beef's defaults are not something a `default` carries. Where the defaults are the whole point, as a 1280 by 720 resizable window titled Shell, there is a `Create()` that writes them; where one field had a non-zero default (a touch's pressure of 1, a screen's scale of 1) the field says so and every producer sets it. A reader who assumes `default` means the Beef's defaults is the bug this row exists to prevent |
| An enum's methods become extension methods | `Shell/KeyModifiers.cs` | Beef declares methods and operators on an enum; C# can declare neither. `[Flags]` gives the bitwise operators the Beef wrote out, and `HasAny`, which is the one that matters because it is what "is a shift held" actually asks, is an extension method, so a call site reads exactly as it did |
| A dialog's callback takes an array, not a span | `Shell/IDialogService.cs` | the Beef handed the callback a `Span<String>` valid for the call. A span is a ref struct, so it cannot be a delegate's type argument at all: the paths arrive as a `string[]` the callback may keep. The Beef also CONSUMED the callback, deleting it once the dialog answered; the collector owns it here |
| A native handle is an `nint`, and borrowed pixels are `ReadOnlyMemory<byte>` | `Shell/NativeWindow.cs`, `WindowIconImage.cs` | the Beef passed `void*` for a window handle and `uint8*` for icon pixels. A backend holds and compares an `nint` in safe code and casts at the one call that needs a pointer, and memory with a length cannot be handed over as a pointer nobody knows the size of |
| `InputRouter` is IDisposable where the Beef had a destructor | `Shell/InputRouter.cs` | its destructor existed for one thing: a pointer lock is state on the REAL mouse, so a router that goes away holding one has to give it back. Nothing else in it needs releasing, and a finalizer would run too late to matter |
| A descriptor holds `ReadOnlyMemory<T>`, except the barrier group | `RHI/*Desc.cs`, `VertexState.cs`, `FragmentState.cs`, `BarrierGroup.cs` | the Beef held `Span<T>` in a dozen descriptors, which C# cannot do without making each a ref struct, and a ref struct then cannot be `Nullable<T>` (RenderPipelineDesc has `FragmentState?`) nor STORED, which the capture and validation layers do with every descriptor they see. So those hold memory. `BarrierGroup` is the exception and keeps spans: it is neither nullable nor stored, and it is built once per transition on the frame path, where `ICommandEncoder.TransitionTexture` puts one barrier on the stack and hands it over. With memory that convenience would allocate every call |
| `Describe` answers a nullable descriptor, not a pointer | `RHI/IDevice.cs` | the Beef returned `BufferDesc*` into the device's own table, null for a stale handle. Every caller only reads it, and a pointer into a live table is a lifetime nobody can check, so it is a `BufferDesc?`: the same two answers, one of which the compiler now enforces you handle |
| `GetLabel` returns the label rather than appending it | `RHI/IDevice.cs`, `Lifetime.cs`, `Fonts/IFont.cs`, `IFontService.cs` | the Beef appended into a caller's String, which is how Beef avoids an allocation. A label is read on a debugging path, by a report or a debugger, so a string costs nothing that matters there and the fifteen overloads read as questions instead of out parameters |
| The handle typealiases are global using aliases, which stop at the assembly | `RHI/Aliases.cs` | `typealias BufferHandle = Handle<BufferTag>` is visible across the Beef's namespace; a C# using alias belongs to the file, and a global one to the assembly. So the binding declares them globally for its own files, and a consumer that wants the short names declares them too: the RHI's tests LINK `Aliases.cs` rather than keep a second copy, and the backends will do the same. A consumer that does not sees `Handle<BufferTag>`, which is the same type |
| `FixedList` is sized by a buffer type, not a const generic argument | `RHI/Aliases.cs` | Beef wrote `FixedList<ColorAttachment, const RhiLimits.MaxColorAttachments>`; C# has no const generic parameter, so Core's FixedList takes the inline BUFFER type and `Buffer8` is the eight that limit asks for. The limit is still the one place the number lives, and a test checks the capacity against it |
| A free function pointer with a context becomes a closure | `RHI/Lifetime.cs` | the Beef's `SubmissionTracker` took `function void(void* context, Object held)` plus the context, because a Beef function pointer carries no state. A C# delegate closes over its owner, so the context parameter is gone, exactly as Core's HandleLabels describers already dropped theirs |
| `ResourceTable` is IDisposable; `Interlocked.Sub` has no counterpart | `RHI/Lifetime.cs`, `DeviceCounters.cs` | the table owns a HandlePool and a global label registration, so it is disposable where the Beef had a destructor, and CA1001 says the same thing. And Beef's `Interlocked.Sub` on a `uint64` becomes an add of the two's complement, which is the same instruction either way |
| The lexer scans UTF-16 chars, not UTF-8 bytes | `Xml/XmlLexer.cs`, `XmlDocument.cs` | a Beef String is UTF-8 and a C# string is UTF-16, so every length the lexer reports and the error COLUMN the document reports are in chars. The RULES are unchanged because the Beef wrote them as predicates rather than byte tables: "everything above 0x7F is accepted wholesale, being part of a character this scan does not decode" says the same thing in either unit, and the test that walked all 256 byte values now walks all 65,536 char values. Where the Beef skipped a UTF-8 continuation byte when counting a column, this skips a low surrogate, and a character reference above the BMP becomes a surrogate PAIR where the Beef wrote four bytes |
| `XmlDocument.Parse` takes a string, not a view | `Xml/XmlDocument.cs` | the line counter holds the text being parsed in a FIELD, so it can count it once however many nodes ask their line, and a C# field cannot be a `ReadOnlySpan<char>`. The parser itself still threads `ref ReadOnlySpan<char>` exactly as the Beef threaded `ref StringView`, and the failure position is still derived from what is left rather than carried down |
| A node's children are an `IEnumerable<XmlNode>`, not a custom enumerator | `Xml/XmlNode.cs` | Beef's `XmlNodeChildren` was a struct with a `GetNext`, holding the live sibling chain and warned against being held across a change to it. A C# iterator says the same thing in the language: it walks the chain lazily, and changing the chain under it is the caller's mistake either way |
| Attaching an attached node throws where the Beef asserted | `Xml/XmlNode.cs` | Beef's `Debug.Assert` compiles out of a release build, so a node attached in two places shipped as a sibling chain that loops or loses its tail. These throw, for the same reason Core's `FixedList` bounds do, and a test pins it |
| `ReadName`'s out parameter cannot leave the caller's string alone | `Xml/XmlLexer.cs` | the Beef's overload wrote into a caller's String and touched nothing on a failure. A C# `out string` must be assigned on every path, so a failure reads empty. Nothing in the Beef relied on the old value, and the test now states which it is |
| `ToXml` lives on `XmlFragment`, a static class | `Xml/XmlToXml.cs` | the Beef put it in a nameless `static {}`, a free function. C# has none, so a caller brings it in with `using static`, as Core's Math free functions already do |
| `Describe` is an extension method, and needs a fallback arm | `Xml/XmlResult.cs` | Beef declares a property on an enum; C# cannot, so `result.Describe()` reads the same at the call site. The Beef's switch covered every case it declares and had no default, where C# needs one because the underlying type carries values the enum does not name: a member added without its text lands there, which `XmlResultTests` is the tripwire for |
| The document's factory methods stay instance methods | `Xml/XmlDocument.cs` | CA1822 would have made all eight static, since none touches instance data today. A node is created THROUGH its document in the Beef and in every DOM, and the day one of them consults the document (an id table, a name pool) every call site already reads correctly. Suppressed over the block, with that reason beside it |
| `DirEntry` and the mount point are plain structs, not IDisposable | `VFS/DirEntry.cs`, `VirtualFileSystem.cs` | both OWNED a Beef String, so a list of entries was disposed rather than cleared and a mount point had a Dispose that freed its scheme. A C# string is collected, so both are readonly structs and a caller just clears the list. The ownership that still MATTERS is kept: a stream from Open is the caller's to dispose, and a mounted backend is still not owned by the table |
| The change source cannot mutate a dictionary value in place | `VFS/NativeChangeSource.cs` | Beef cleared each entry's Seen flag through a `ref` over the dictionary. A C# dictionary hands out copies of a struct value, so the keys are collected first and each value is written back. Same sweep, one allocation per poll, and the alternative (a class entry, or `CollectionsMarshal`) would trade that for a less obvious invariant |
| `OnWritten` is a property, not an owned delegate | `VFS/NativeFileSystem.cs` | Beef declared `public delegate void(StringView) OnWritten ~ delete _`, so the mount owned the closure and freed it. A C# delegate is collected, and the contract that matters (told after the attempt, on the thread that wrote, once per path a write touched) is unchanged and still pinned by its test |
| `FileStat` is `TryStat`, and the directory helpers are `FileSystem.*` | `VFS/NativeFileSystem.cs`, `DataRoot.cs` | the Beef called free functions out of `Sedulous.Core.IO`; Core's C# half already gathers them on a static `FileSystem` class with the Try naming the framework uses, so the VFS calls them there rather than reintroducing a second spelling |
| Capability defaults are default interface methods | `VFS/IWritableFileSystem.cs` | Beef gave the three optional writes bodies on the interface that return NotSupported. C# default interface members are the same thing, so a backend that can honestly do none of them still implements the interface by writing only Save and Delete |
| The scalar helpers take the value's BYTES, not a `void*` | `Xml.Serialization/XmlSerializer.cs` | Core's C# contract is `Scalar(Span<byte>, ScalarKind)` where the Beef's was `Scalar(void*, ScalarKind)`, so each kind is read out of the span and written back into it with `MemoryMarshal`, in the machine's own order as a dereference was. Core's SchemaRecorder, the other backend that turns a scalar into text, already does exactly this |
| A float's shortest round-tripping form comes from the runtime, not a format string | `Xml.Serialization/XmlSerializer.cs` | the Beef leaned on its own `ToString`, with a note that a toolchain older than August 2026 read its own output back lossily. .NET has written the shortest round-trippable form since Core 3.0, so the invariant-culture default is the same promise with no caveat, and the round-trip tests compare BITS to hold it |
| The read scope is written back after the cursor moves | `Xml.Serialization/XmlSerializer.cs` | Beef's `Locate` took a `ref` into the stack and advanced the cursor in place. A C# List hands out a copy of a struct, so Locate assigns the scope back. Same single-pass forward search, which is what keeps an array of keyed objects from reading every element as the first |
| One document field instead of two | `Xml.Serialization/XmlSerializer.cs` | the Beef kept an owned document for write mode and a borrowed one for read mode, deleting the first with the serializer. The collector owns either, so there is one field and read mode simply does not create one |
| `XmlSerializerFactory` lives on `XmlFormat`, and the factory is not owned | `Xml.Serialization/XmlSerializerFactory.cs` | the Beef's free function returned an owned delegate the caller deleted, and each context with it. A C# delegate and its contexts are collected, so the factory is just returned; it sits on a static class a caller brings in with `using static`, as Core's Math free functions do |
| An owned service is DISPOSED where Beef deleted it, and a run is IDisposable | `Run/RunBase.cs`, `RunRegistry.cs` | the ownership split is the point of Add against Register, so it is kept: the run disposes what it owns, in reverse order of registration, and leaves a borrowed one alone. Beef's destructor called Dispose; C# has none to lean on, so RunBase and RunRegistry are IDisposable and their owner disposes them. The tests pin the same moments the Beef's destructor notes did |
| `RunId` is a global using alias | `Run/Aliases.cs` | `typealias RunId = uint64` is visible across the Beef's namespace; a C# global using belongs to its assembly, so the module declares it and the tests LINK that file, as the RHI's tests already do |
| `RunMutations.Leave` throws where Beef asserted | `Run/RunMutations.cs` | `Runtime.Assert` compiles out of a release build. An unbalanced Leave means the next Flush runs work inside the walk it was deferred out of, which is the one thing this type exists to prevent, so it is an exception, as Core's FixedList bounds are |
| The visitor and announcement delegates are plain `Action<T>` | `Run/RunRegistry.cs`, `IRun.cs` | Beef's `delegate void(IRun)` scoped at each call site is a C# `Action<IRun>` the collector owns. The copy each announcement walks is kept, because the reason for it is unchanged: a listener may unsubscribe while it is being told |
| A part registers from a module initializer, not a static constructor | `Runtime/PluginRegistry.cs` | Beef's `[AlwaysInclude]` plus a static constructor guaranteed every linked part registered itself at startup. A C# static constructor runs only when its type is first touched, which for a part nothing names is never, so a part uses `[ModuleInitializer]`, which runs as the assembly loads. The registry also gained a Clear, because a C# test can stand up its own set and must put the registry back |
| `ManifestXml` is text the part supplies, not a compile-time file read | `Runtime/PluginPart.cs` | Beef's `Compiler.ReadText` read the package's Plugin.xml at COMPILE time. C# has no comptime, so a part supplies the text itself (an embedded resource, a generated constant, a raw string) and what the host does with it is unchanged. The tests embed the engine's own manifest through the csproj, which fails the build on a moved file exactly as the Beef's did |
| The registry statics are on `GlobalSerializableRegistry.Current` | `Runtime/PluginLoader.cs` | the Beef called `GlobalSerializableRegistry.Register/Unregister/SetRegistrationObserver` at namespace scope; Core's C# half already gathers them on the one instance that accessor hands out, so the loader goes through `Current` rather than reintroducing a second spelling |
| A manifest's reader and writer answer a value, not an out parameter | `Runtime/PluginManifest.cs` | `Write(String outXml)` becomes `Result<string>`, as the port's other append-into-a-caller's-string methods have. Read keeps its out parameter, because the caller supplies the object it wants filled |
| The host platform tag is decided at run time | `Runtime/PluginHost.cs` | Beef chose it with `#if BF_PLATFORM_*` at compile time; .NET asks `OperatingSystem.Is*`, which answers the same for a build that runs where it was built and the right thing for a portable one. Android is tested BEFORE Linux, since a .NET Android build is also a Linux one, which is the same ordering trap Raptor's `__linux__` has |
| `internal` where the Beef used `[Friend]` | `Content/Group.cs`, `Instance.cs`, `ContentDatabase.cs` | Beef reached a private member from a declared friend (`group.[Friend]AddChildGroup`). The three types are one module, so `internal` says the same thing: the database and the scanner reach them, nothing outside does |
| The tree holds its nodes rather than owning them | `Content/ContentDatabase.cs` | Beef's database deleted every group and instance with itself, and Delete freed the node. The collector does that, so Delete unlinks and drops the index entry; what still MATTERS is that nothing else prunes those lists, and a deleted group's node is simply unreachable where the Beef's was dangling |
| `Core.MoveFile` moves a directory too | `Core/IO/FileSystem.cs` | the Beef's `MoveFile` was one line of `System.IO.File.Move`, which is the platform rename and moves a directory as happily as a file; .NET splits the two and `File.Move` refuses a directory. So the C# one asks and uses `Directory.Move` for that case. Found by Content's group rename, which is a directory move and had been silently doing nothing |
| A product is RELEASED by disposal, on the graveyard's schedule | `Resource/ResourceHandle.cs`, `ResourceManager.cs` | decision 14 said Core would carry no generic answer to deterministic release and that Resource was where it came due. It comes due here because the graveyard exists to free a product's GPU objects a known number of frames after nothing can be drawing with them: a collector cannot promise that. So a handle disposes its product when it is replaced or let go, the graveyard disposes what ages out, and the manager disposes its handles. The tests that counted Beef destructor calls count disposals, at the same moments |
| `ResourceHandle` carries a HOLD count, and nothing else does | `Resource/ResourceHandle.cs`, `Proxy.cs`, `ResourceHold.cs` | Beef read "does anything outside the cache hold this?" off its weak reference count, and Purge, PurgeUnreferenced, the unused sweep and the Unreferenced column all ask it. A collector cannot answer, so the one type that needs a count has one: Retain and Forget move it, and it counts HOLDERS alone where the Beef's control block counted the cache as one (cache-only is zero here, one there). It is bookkeeping, never lifetime |
| A DISPOSED handle reads as gone | `Resource/ResourceHandle.cs`, `Proxy.cs` | "a holder that outlives the manager is told rather than dangling" was true in the Beef the moment the manager released its handles. A weak reference alone would answer null only at the next collection, so a disposed handle is reported as gone at once and the contract keeps its timing |
| `ReferenceShape` and `ReferenceIds` take values, not addresses, and say they need reflection | `Resource/ReferenceShape.cs`, `ReferenceIds.cs` | Beef reached a component field by OFFSET inside a pool; C# reflection has no such address, so these take the value boxed and the caller writes the box back, which it had to do anyway for a struct field. And reading a field by name off a type nothing names statically is what trimming and NativeAOT cannot see, so every such entry point is [RequiresUnreferencedCode]. A scene answers the manager through ReferenceIds IN THE PLAYER, so this is a real constraint rather than an editor-only one: open question 6 |
| `ResourceFactoryDesc` is a class, and the set holds descriptions rather than pointers | `Resource/ResourceComposition.cs` | Beef made it a struct and kept raw pointers into each module's static array so the skipped list could tell two descriptions apart. A C# class is already that identity, so Skipped holds the descriptions. The field-order hazard its Beef destructor had (the skipped list freed before the factories that clear it) has no counterpart |
| `ResourceHold` is IDisposable with one owner | `Resource/ResourceHold.cs` | Beef made it a SharedObject so several owners could share one hold and the last out released it. Every call site has one owner, and a second owner can hold a second hold: the count that mattered is the handle's, and the handle still has it |
| The namespace is `Diligent.Imaging`, not `Diligent.Image` | all of `Imaging/` | decision 19. C# forbids a type sharing its namespace's leaf when the consumer lives under the same root, so a namespace `Diligent.Image` would make the simple name `Image` unreachable from every other `Diligent.*` module. The TYPE keeps its name, the segment is renamed, and no use site changes |
| A borrowed view holds `Memory<byte>` rather than a pointer and a length | `Imaging/ImageDataRef.cs` | the Beef held `uint8* mPixels` and `int mLength` side by side and built a span from the pair on every read. Memory IS that pair, with the length attached to the data rather than kept beside it, so a view cannot be built with a length that does not match. Writable, not read only, because the Beef's `PixelData` is writable and the atlas builder writes through one |
| A switch throws on a value that was never declared | `Imaging/PixelFormat.cs`, `VG/ColorUtils.cs` | the Beef's switch was exhaustive with no default arm, and the compiler enforced that: a format added without a size broke the build. A C# switch expression always needs a final arm, because an enum variable may hold a value no member declares, so the arm throws rather than inventing a plausible size, and `EveryDeclaredFormatIsSizedAndCounted` sweeps `Enum.GetValues` for what the compiler used to say |
| `HalfToFloat` is the framework's conversion, not the Beef's bit arithmetic | `Imaging/PixelFormat.cs` | the Beef wrote 30 lines of sign, exponent and mantissa re-basing because it had no half float type. `BitConverter.UInt16BitsToHalf` and the widening to float ARE that arithmetic, and `HalfToFloatDecodesEveryClassOfValue` pins the agreement on every class the hand written version named: normals, subnormals, both zeros with their sign, both infinities, NaN and the largest finite half |
| Adopting a pixel buffer is a named factory, not a second constructor | `Imaging/OwnedImageData.cs` | the Beef overloaded on `Span<uint8>` to copy and `List<uint8>` to take ownership, which read clearly at the call site. A C# array converts implicitly to a span, so the same pair would let overload resolution pick ADOPTION, silently, for a caller who wrote what reads as a copy. `Adopt` says it, and a test pins that the constructor still copies an array |
| A `Color32` default argument becomes nullable | `Imaging/Image.cs` | `CreateCheckerboard` defaulted its two colours to `Color32.White` and `Color32.Black`. A C# default argument must be a compile time constant and a `Color32` constant cannot be written, so the parameters are `Color32?` and null means the Beef's own default. A caller that passes a colour is unchanged, and a test pins what the defaults are |
| Core gains `Result<TValue, TError>`, the general form | `Core/Result.cs` and its tests, `Fonts` throughout | Beef's `Result<T, E>` is built into the language; `Result` and `Result<T>` here cover the 403 places whose reason is an `ErrorCode`, which is all the port had met. Three modules state a reason of their own, because their failures call for different responses rather than differing in degree: `FontLoadResult` (43 sites), `ModelLoadResult` (1), and Http's `String` (4). One generic type carries all of them, tested once in Core rather than reinvented three times. There is no void form, since a `Result<TError>` would read as `Result<T>` with its parameter meaning the opposite thing |
| A Result whose value is an INTERFACE cannot use the implicit conversion | `Fonts/FontAtlasBakerFactory.cs`, and every `Result<ISomething, E>` to come | C# forbids a user defined conversion whose source or target is an interface, so `return atlas;` does not compile where `return 0.0f;` and `return FontLoadResult.FileNotFound;` do. Those sites say `Result<IFontAtlas, FontLoadResult>.Ok(atlas)`, which is what the Beef's `.Ok(atlas)` said anyway |
| `ShapeTextWrapped` returns the height it measured | `Fonts/ITextShaper.cs` | the Beef returned `Result<void, FontLoadResult>` and handed the height back through an out parameter beside it, because its Result had no value slot to use. There is no void form of a Result with its own reason and no need for one: the height is what this worked out, so it is what the Result carries |
| The font and atlas seams are interfaces | all of `Fonts/I*.cs` | the Beef wrote `abstract class IFont`, `IFontAtlas`, `IFontParser`, `IFontAtlasBaker`, `IFontAtlasCache`, `IFontService` and `ITextShaper`, by its own comment so that `CachedFont`'s delete could dispatch through a destructor. Disposal dispatches through `IDisposable` here, so the names are honest, as `Core.IO.IStream`'s already is; the three `virtual` members with bodies (`BackendTypeId`, `Mode`, `DistanceFieldRange`) are default interface members, as VFS's capability defaults are |
| Text is UTF-16, so offsets count code units and not bytes | `Fonts/TextUtil.cs`, `ClusterTextShaper.cs` and their tests | the Beef's strings are UTF-8 and shaping wanted the BYTE index beside the codepoint, so `FontRun` carried `ByteStart` and `ByteEnd` and `DecodeWithOffsets` produced byte offsets. They are `OffsetStart`, `OffsetEnd` and code unit offsets here. CLUSTERS are unchanged: they count codepoints, which is the unit text editing works in and the unit hit testing and caret placement answer in, so nothing above this changes. The decoder is `Rune.DecodeFromUtf16` rather than hand written bit arithmetic, and the malformed cases it refuses are the ones a `string` can actually hold: the Beef's overlong form, UTF-8 surrogate half and value past U+10FFFF cannot be written into one |
| A struct holding a borrowed span is a `ref struct` | `Fonts/ShapeRequest.cs`, `VG/PathSegment.cs` | its fields are a borrowed string view and a borrowed span of fonts, and C# will not put a span in an ordinary struct. Nothing stored a request in the Beef either, its spans being just as borrowed, so the restriction states what was already true |
| A struct's field initialisers become an explicit parameterless constructor | `Fonts/GlyphPosition.cs`, `HitTestResult.cs`, `FontMetrics.cs`, `TextDecorationMetrics.cs`, `FontLoadOptions.cs`, `VG/VGCommand.cs`, `VGState.cs`, `VGVertex.cs`, `StrokeStyle.cs`, `GradientStop.cs`, `TextEffects.cs` | Beef runs a struct's field initialisers for `.()`; C# runs no constructor for `default`, so a value that means something other than all zeroes has to say so in a constructor and be asked for with `new`. It matters: a zero `ClusterLength` puts `ClusterEnd` on the cluster's own first character and a caret never advances past it, a zero `Scale` collapses every glyph, and default `FontLoadOptions` would bake a zero sized atlas of nothing. This recurs for every struct in the tree with an initialiser |
| The shaper creator is a delegate, not a function pointer | `Fonts/TextShaperFactory.cs` | Beef's `typealias Creator = function ITextShaper()` is a raw function pointer, which compares by address. `Func<ITextShaper>` compares by target and method, so the same static method registered twice is recognised as the same creator, which is what Register and Unregister are asking |
| A registry that owned what it held DISPOSES it | `Fonts/FontParserFactory.cs`, `FontAtlasBakerFactory.cs` | the Beef's `Shutdown` deleted the parsers and bakers it still held, and a parser wraps a native rasteriser's state, so the release has to happen at a known time rather than at a collection. Unregister still hands ownership back and Shutdown still must not touch what was taken out, which is what the Beef said about a double free and what a test now pins by counting disposals |
| A constant is renamed where the convention's name would shadow Core's | `VG/CurveUtils.cs` | the convention takes Beef's `cFoo` to `Foo`, which would make this file's `cEpsilon` an `Epsilon` shadowing the one `using static Diligent.Core.Math` brings in. Core's is 1e-6f and this is 1e-4f, so a use of the wrong one would be silent; it is `CurveEpsilon` |
| A `List`'s elements are mutated through a span, again | `VG/VGContext.cs` | the row above, met at scale: the context edits vertices it has already appended (the transform, the opacity), rewrites a command's layer when a backdrop blur moves what was drawn, and extends the open command's index count to batch a box or a picture with the one before it. All of those are `CollectionsMarshal.AsSpan`, and the two that take a `ref` to the last command say so |
| A layer's stacks are swapped aside, not copied | `VG/VGContext.cs` | Beef's `Swap!(save.ClipPaths, mClipPaths)` traded the lists, which is what gives a layer's content a clip and opacity stack of its own and hands the enclosing ones back at the pop. C# says the same with a tuple assignment, which is why those four fields are not readonly |
| A glyph walk's text and positions are copied for the pass delegate | `VG/VGContext.cs` | the Beef passed a closure over its `StringView` and `Span<GlyphPosition>` to the per pass emitter, which runs the walk once for the shadow, once for the glow, once for the outline and once for the glyphs. A C# lambda cannot capture a span at all, so the text and the positions are copied once per draw. The alternative was four separate walks or a ref struct enumerator per pass, and neither reads as the Beef does |
| `VGContext` stays one file | `VG/VGContext.cs` | 3,120 lines, the largest file in the port, where the house style would reach for partial declarations. It is one class in the Beef and one class in Raptor, the drawing surface a caller holds, and splitting it would put the pixel snapping, the clip replay and the stencil phases in different files from the calls that use them |
| A scan helper returns `bool` with an `out`, not a `Result` | `VG.SVG/SVGPathParser.cs`, `SVGTransformParser.cs` | the Beef wrapped `ScanNumber`'s bool in `Result<float, ErrorCode>` purely so `Try!` could early-return from it, then threw the error code away. Without that macro the wrapper buys nothing, and `ScanNumber` itself already has the shape. The flag reader keeps an `out` for its value, since a zero flag and a failure are both `false` |
| The named colour table is static | `VG.SVG/SVGColorParser.cs` | Beef's `scope` had nowhere else to put a literal table, so thirty entries were built on the stack per colour parsed. It holds no state, so it is `static readonly` and a document's hundred colours read one table |
| The attribute map's repeated key assigns | `VG.SVG/SVGAttributes.cs` | both take the LAST value, as a browser does. The Beef had to find the string it owned and overwrite it in place to avoid leaking the key; C# assigns over the entry |
| Collapsed inner text is returned, not appended | `VG.SVG/SVGLoader.cs` | the Beef appended into the element's owned `String`; C# builds it in a `StringBuilder` and hands back the `string`. The one caller passed an empty target, so the accumulating form was never used |
| `TextureData` is a `ref struct` | `Texture/TextureData.cs` | its pixels are a borrowed span, which the Beef said in a comment and C# can enforce: the description cannot outlive the buffer by being parked in a field or a list. Nothing held one, so nothing lost by it |
| The exhaustive format switch has a throwing arm and a sweep | `Texture/TextureFormatUtils.cs`, `Texture.Tests/TextureFormatUtilsTests.cs` | Beef's switch over `PixelFormat` had NO default, so adding a pixel format failed to compile here rather than silently becoming RGBA8. A C# switch expression cannot refuse at compile time, so the arm throws naming the format and a test sweeps every `PixelFormat` in both colour spaces. This is the pattern decided for Core's exhaustive switches, met here on one whose compile-time refusal was the point |
| The renderer COMPILES the RHI's alias file | `VG.Renderer/Diligent.VG.Renderer.csproj` | the handle names are `global using` aliases, which belong to their assembly, so a consumer that wants the short names declares them too. It links `RHI/Aliases.cs` rather than keeping a second copy, as the RHI's own tests do, and carries the same `IDE0005` exemption: an alias the renderer does not use is not an unused using of its own |
| `PipelineKind.Count` is a constant beside the enum | `VG.Renderer/PipelineKind.cs` | Beef declared the constant INSIDE the enum; a C# enum holds nothing but its members, so it is `PipelineKinds.Count` in a static class beside it, and a test checks it against `Enum.GetValues` |
| `float[2]` in an upload block is `Float2` | `VG.Renderer/VGBlurUniforms.cs`, `VGRenderVertex.cs` | the same two floats to the ABI, reading as the vector each one is. `VGRenderVertex` stays its own type although it is now byte for byte `VGVertex`: it is the layout the vertex declaration describes, so a change to `VGVertex` or to the maths types under it shows up as a size mismatch the suite catches rather than a silently reinterpreted buffer |
| A destructor's work moves to Destroy or Dispose | `RHI.Null/NullDevice.cs`, `NullBackend.cs`, `NullAdapter.cs`, `NullSwapChain.cs`, `NullCommandPool.cs` | the Beef freed its tables, its devices and its swap chain images from destructors that `delete` ran. A C# finalizer must not touch a shared tracker or table (it runs on another thread, in any order), so each one's teardown is an explicit call the owner above it makes: the backend's `Destroy` releases the adapter's devices, `DestroySwapChain` takes a chain's images back out of the device's tables, and `DestroyCommandPool` ends the pool's recordings |
| The free functions are closures, not a function pointer and a context | `RHI/Null/NullDevice.cs` | Beef passed `=> FreeBuffer` with `Internal.UnsafeCastToPtr(this)` beside it, because its function pointers cannot capture. A C# `Action<object>` closes over the device, so `ResourceTable` needs no context parameter and the counters are reached directly |
| A mapped buffer's bytes are PINNED | `RHI.Null/NullBuffer.cs` | the Beef's `List<uint8>` was already at a fixed address; a C# array is not, and `Map` hands out a pointer the caller holds across other work. The array is pinned for the buffer's life through a `GCHandle` the free function releases |
| `DescPtr` has no counterpart | `RHI.Null/Null*.cs` | the Beef's `IDevice.Describe` returned a pointer INTO the object, so each held type exposed one. The C# one returns a nullable struct, so `Describe` is `table.Get(handle)?.Desc` and the pointer disappears |
| The debugger label test calls `Describe`, not `DebugHandleLabel` | `RHI.Null.Tests/BufferLifetimeTests.cs` | Core's `DebugHandleLabel` is `[UnmanagedCallersOnly]` here, a real exported symbol for a native debugger and not callable from managed code at all. `HandleLabels.Describe` is what it answers with, so that is what the case asks |
| The texture cache HOLDS its key | `VG.Renderer/VGRenderer.cs`, `VG.Renderer.Tests/VGRenderDispatchTests.cs` | the Beef keyed on the image's raw ADDRESS, never dereferenced, so a deleted image and a new one the allocator put at the same address were one key and the stored instance id told them apart. A C# `Dictionary<ImageData, CachedTexture>` with `ReferenceEqualityComparer` keys by identity as that did, but it holds the image, so a cached one is never collected and nothing is ever placed where it was. Two of the Beef's cases are therefore unreachable and are replaced by one that states the C# contract, that two distinct images never share an entry. The id check stays, for the one case left: an external key re-registered under a new identity. The eviction contract is unchanged and is what keeps the cache from growing without bound, since an entry's GPU objects must be destroyed explicitly whatever holds the key |
| `VGTargetConfig` reaches Initialize as a nullable | `VG.Renderer/VGRenderer.cs` | a C# default parameter must be a compile time constant, and `new VGTargetConfig()` is not one: its field initialisers run. Null means the plain pass, which is what the struct's own defaults say |
| A resolved text is a `string`, and the scratch buffer goes | `I18N/Localization.cs` | the Beef returned a `StringView` and had to keep a buffer alive for a pseudolocalized one, with a "valid until the next call" contract and a comment about the text possibly being a view of that very buffer. A C# string is immutable and owned by whoever holds it, so the buffer, the aliasing hazard and the contract all go |
| `Format` returns its text rather than appending | `I18N/Localization.cs` | the Beef appended into a caller's String and took `params Span<Object>`; C# returns the string and takes `params object?[]`. The bool special case stays for the same reason the Beef had it, that both languages spell a bool capitalised and a translation should not, and every other argument formats INVARIANTLY so a number reads the same whatever the host's culture |
| Pseudolocalization counts a letter per UTF-16 code point | `I18N/Localization.cs` | the Beef counted a letter per UTF-8 lead byte, skipping continuation bytes, to pad by the text's length in characters. The C# form skips a surrogate pair's second half, which is the same count |
| The direction and category names are looked up by array | `I18N/StringTable.cs`, `PluralRule.cs` | Beef declared the name tables and the name-to-value lookups INSIDE the enums; a C# enum holds nothing but its members, so `PluralCategory.Name()` is an extension on `PluralCategories` and the direction names are a static array beside the table, as `PipelineKinds.Count` was |
| `[Conditional]` stands in for `[SkipCall]`, and does not reach a `using` | `Profiling/GlobalProfiler.cs`, `ProfileScopeToken.cs`, `Profiling.Tests/ConditionalCallTests.cs` | Beef's `[SkipCall]` removed the call at the CALL SITE, arguments and all, on a method that RETURNS a value too, so an uninstrumented build dropped a whole `using (ProfileScope(name))` statement. `[Conditional]` does the same for a void method, which the frame hooks are, but may not be applied to one that returns a value nor to an interface implementation, which rules out both halves of the scope form. So a scope costs ONE BRANCH in a shipping build rather than nothing: `ProfileScope` hands back a token whose `m_began` is false, and `Dispose` falls through on its first test. `DILIGENT_PROFILING` in `Directory.Build.props` is the Beef's `#if !SHIPPING`, and the suite pins that an undefined symbol really does omit the call and its arguments |
| One clock, not two | `Profiling/ProfileClock.cs` | the Beef declared `QueryPerformanceCounter` and `QueryPerformanceFrequency` itself on Windows, because its `Stopwatch` counted from its own first call there and the profiler needs an ABSOLUTE count a GPU timestamp can land on. .NET's `Stopwatch.GetTimestamp` IS QueryPerformanceCounter on Windows and CLOCK_MONOTONIC on POSIX, so the platform split and both P/Invokes go |
| The global profiler takes no ownership | `Profiling/GlobalProfiler.cs` | `InitGlobalProfiler(profiler, owns)` existed so `Shutdown` could `delete` what it had been handed. The collector owns it here and it holds no unmanaged resource, so `Init` takes the profiler alone, and the case that checked the delete checks instead that installing replaces and the previous one keeps working |
| A ring's counters are plain fields | `Profiling/Profiler.cs` | Beef declared `volatile int64 Written` and also passed it to `Interlocked`; C# forbids `volatile` on a field an `Interlocked` call takes by `ref`, so the fields are plain and every read and write goes through `Volatile` or `Interlocked` explicitly. The memory ordering is the same, said at the use rather than at the declaration |
| A captured pixel is a span, and the readback's `defer`s are nested `finally`s | `RHI.TestSupport/CapturedImage.cs`, `RhiTestSupport.cs` | `At` handed back a `uint8*` and a probe read four bytes off it; a `Span<byte>` of four is the same bytes with the length attached. `CountWhere`'s predicate is a named delegate because a `Func` cannot take a span. The readback stacked five `defer`s to unwind a buffer, a pool, a fence and an encoder in order; C# nests a `try`/`finally` per owned thing, which keeps the one ordering that matters: the encoder is released only after the device has gone idle |
| An exhaustive switch gains a `_` arm, and it is Raptor's own fallback | `RHI.Vulkan/VulkanConversions.cs`, `BindingShifts.cs` | Beef's switch over an enumeration covered every declared value and needed no default. A C# switch EXPRESSION must answer for a value outside the enumeration too (CS8509), so each of the twelve mappings and `BindingShifts.Apply` ends in a `_` arm. What it answers is not invented: Raptor writes the same switches with a `return` after them, and those are the values taken, so a load op not understood is CLEAR rather than LOAD, a present mode is FIFO, and a binding type is left unshifted. A case reads them, since nothing else can |
| A failed Vulkan call is reported through `RhiLog` | `RHI.Vulkan/VulkanConversions.cs` | the Beef wrote the line straight to standard error. Raptor sends it to `LogErrorf`, and the C# RHI already has `RhiLog` for exactly this, so `ReportVkFailure` uses it: the once-per-site case can then read what was said instead of leaving it on the console, and it checks that the line names the call and the VkResult |
| `StageAccess` and `BindingShifts` lose their zero initialisers and their explicit constructor | `RHI.Vulkan/StageAccess.cs`, `BindingShifts.cs` | both structs gave every field `= 0` and declared `public this() {}` to make Beef run them. Zero is what C# gives an unassigned struct field anyway, so `default` and `new` agree and there is nothing left for an initialiser to do. Deliberately NOT true of the generated Vulkan structures, whose `sType` initialiser is non-zero: there the two disagree, which is what the sweep below holds down |
| The generated structures are swept, which the Beef never had to do | `RHI.Vulkan.Tests/GeneratedStructureTests.cs` | Beef ran a struct's field initialisers however it was obtained, so `default` and `new` could not differ and no test was needed. In C# `default` skips them, and for a Vulkan structure that means a zero `sType` the driver rejects, found as a validation error rather than a compile error. Three cases over the whole binding: every one of the 1,303 structures carrying an `sType` has the explicit parameterless constructor that runs its initialiser (bar eight named ones, which have no legal value to default to), `new` really assigns and `default` really does not, and a dozen named structures get the exact value spelled out. Part of decision 6's acceptance test, over the whole binding rather than the types the backend names today |
| The binding expands a fixed length array of STRUCTURES into numbered fields | `Dependencies/Vulkan-Net/src/InlineArrays.cs`, `RHI.Vulkan/VulkanAdapter.cs`, `VulkanCommandEncoder.cs`, `VulkanTransferBatch.cs` | a C# `fixed` buffer may only hold a primitive, so this generator emits `memoryTypes_0` through `memoryTypes_31` where Bulkan emitted an array and the Beef wrote `memoryTypes[i]`. Where the index is a CONSTANT the numbered field is what it means and reads better (`maxComputeWorkGroupSize_0`, `srcOffsets_1`); where it is a variable, a loop over the device's memory types or heaps, the fork's handwritten half hands back the span over them, the fields being laid out contiguously. Added per structure as the engine needs one, not for all 1,303, and a method rather than a property because the span aliases the structure's storage and must not be taken on a temporary. An array of a PRIMITIVE is a real `fixed` buffer and needs none of this |
| The calibration entry point is CHOSEN, not resolved | `RHI.Vulkan/VulkanAdapter.cs`, `VulkanDevice.cs` | the Beef asked `vkGetInstanceProcAddr` (and `vkGetDeviceProcAddr`) for the KHR name and fell back to the EXT one, keeping whichever came back non null, because the LOADER answers for anything it knows and calling a KHR trampoline on an EXT-only ICD ends the process. The binding here has both entry points resolved already, so the same care is taken by choosing between two generated functions from the extension the adapter's list actually had. The hazard the Beef's comment names is unchanged; what changes is that there is no pointer left to test |
| The entry point names are owned UTF-8, and the string shapes are marshalled | `RHI.Vulkan/VulkanStrings.cs` and its callers | Beef took a `StringView` over a structure's fixed char array in place, and its list of string literals was already the array of pointers Vulkan reads. A C# string is UTF-16 and managed, so an adapter's name is read to its terminator and an extension list is converted and held in unmanaged blocks for the length of the create call. Startup only: the instance's lists, an adapter's name, a pipeline's entry points. Nothing in the recording path marshals a string |
| A `void*` result becomes a span, and the six counters are counted | `RHI.Vulkan/VulkanDevice.cs` | `DecodePipelineStatistics` took a bare pointer and read six `uint64`s off it. The RHI's C# signature takes a `ReadOnlySpan<byte>`, so a result shorter than the six counters answers zeros instead of reading past the end, which the pointer form could not tell |
| QueryPerformanceFrequency is `Stopwatch.Frequency` | `RHI.Vulkan/VulkanDevice.cs` | the Beef imported it from kernel32 under a platform `#if`. `Stopwatch.Frequency` IS that counter's frequency on Windows, so the import and the conditional compilation both go and the split arithmetic that avoids overflow stays. The platform test is `OperatingSystem.IsWindows()`, as the host platform tag row sets out |
| An out parameter goes through a local | `RHI.Vulkan/*.cs`, throughout | every `vkCreate*` writes through a pointer, and the Beef passed `&mBuffer` directly. C# cannot take the address of a field of a class without pinning it, so each one is created into a local and assigned to the field after. `&local` on an unassigned local is legal and warning free, which was measured rather than assumed, so the shape stays as close to the Beef's as the language allows |
| The MAX_ENUM sentinel is named by the backend | `RHI.Vulkan/VulkanBindGroupLayout.cs` | the generator skips the registry's MAX_ENUM values, and `ToVkDescriptorType` needs one meaning no descriptor type at all for the `_` arm C# requires. Declared as the number Vulkan gives it. A binding type from outside the enumeration then FAILS the layout rather than being created as descriptor type zero, which is SAMPLER: a sampler bound where a shader reads a buffer |
| The device is `IDisposable`, and the pool, the queues and the swap chain are cleaned up by their owner | `RHI.Vulkan/VulkanDevice.cs`, `VulkanQueue.cs`, `VulkanCommandPool.cs` | the Beef freed a queue's timeline semaphore and a pool's command buffers from destructors. A C# finalizer must not call into a device from another thread, so each one's teardown is an explicit call its owner makes, as the RHI.Null destructor row already sets out: the device cleans up its queues and disposes its tables, and `Dispose` is Destroy by another name for a caller that reaches for `using` |
| The API version macros are the fork's own | `Dependencies/Vulkan-Net/src/ApiVersion.cs` | `VK_MAKE_API_VERSION` and `VK_API_VERSION_1_3` are C macros, not registry enumerants, so upstream's generator does not emit them and its one sample writes the bit shifts out by hand. Bulkan declares them in its handwritten half, so the fork does too and the backend's instance setup reads as the Beef's did |
| A shared device is a FIXTURE, and `ZzTearDown` goes | `RHI.Vulkan.Tests/VulkanFixture.cs` and every suite | the Beef shared one backend and device per file through a static `Ready()` with a `sTried` flag, and tore them down in a fake test named to sort last, which was the only hook its runner gave. xunit owns a fixture's lifetime, so the teardown is `Dispose` and the fake test disappears: four of them, one per file that had one. The `sTried` flag goes too, a fixture being constructed once by definition. Three fixtures rather than one, because the suites want different devices: a plain one, one asking for every feature the adapter reported, and one with a compute queue. The suites run in a non parallel collection, since they share a driver and a process wide validation error count |
| A busy wait is in THIS Stopwatch's ticks | `RHI.Vulkan.Tests/VulkanQueryTests.cs` | the Beef added a flat 200,000 to `Stopwatch.GetTimestamp()` for a 200 ms wait, its Stopwatch counting microseconds. .NET's counts at `Stopwatch.Frequency`, 10 MHz on Windows, so the same literal waited 20 ms and the case failed on its own 199 ms floor. Caught by running it. Derived from the frequency now, which is right on either platform |
| The embedded SPIR-V was carried over by SCRIPT | `RHI.Vulkan.Tests/TestShaders.cs` | 708 hex words across four shaders, transcribed by hand, is 708 chances to mistype one, and a mangled blob fails as a driver rejection rather than as anything that points at the typo. Extracted from the Beef file by a script that checked each array against its declared length. The words are stored as `uint[]` as the Beef stored them, and converted to bytes ONCE per shader, since `ShaderModuleDesc` takes a `ReadOnlyMemory<byte>` and a fresh array per pipeline would be garbage per pipeline |
| `PixelPredicate` takes a READ ONLY span | `RHI.TestSupport/CapturedImage.cs` | ported as `Span<byte>` with no consumer to say otherwise. Its first one is the readback smoke test, whose predicate only reads, and the analyzer said so (CA1517). Changed rather than suppressed: a predicate that cannot write is the honest signature, and `CountWhere` hands it a `Span` that converts |
| The integration swap chain tests open a VISIBLE window | `RHI.Vulkan.Integration.Tests/SwapChainFixture.cs` | the Beef's suite was written against a real window for the reason it wrote down: a chain negotiates against a surface's capabilities and there is no surface without one. Unlike the shell's own suites it cannot use SDL's dummy video driver, because that driver has no surface for Vulkan to create, so running these briefly puts a 320x240 window on the screen. Carried across as it was, rather than faked against a headless surface, which would test something else. The Beef's statics, lazy `Ready()` and `ZzTearDown` become one `IDisposable` fixture, as the unit suites' did, and the suite joins a collection that does not run in parallel so it does not open a window while the readback case drives a device of its own |
| A described handle is nullable, so a case reads `!.Value` | `RHI.Vulkan.Integration.Tests/VulkanSwapChainTests.cs` | `IDevice.Describe` answers `TextureDesc?` rather than the Beef's `TextureDesc`, which is the existing shape row about a handle the device does not know describing as null rather than as zeroes. Where the Beef wrote `sDevice.Describe(texture).Width` four times over, this takes the description once into a local and asserts on it: the same four assertions, and the nullable read stated once |
| `DxcCreateInstance` is a plain `[LibraryImport]`, and `DxcLibrary.bf` is gone | `Dependencies/Dxc-Net/src/Dxc.cs` | the Beef resolved dxcompiler with a hand written `dlopen` on every platform but Windows, 76 lines with a guard flag, because a static link put an undefined symbol in every object that referenced it and a wasm link then failed on a symbol no browser has, for a path a browser never takes. .NET resolves a p/invoke on first call, so a build that never compiles a shader never looks for the library: the whole file collapses into one declaration, and `Dxc.CreateInstance` catches the `DllNotFoundException` to turn a missing compiler into a failing HRESULT, which is the graceful miss the Beef file existed for |
| A DXC callback is a `[GeneratedComClass]`, not a vtable laid out by hand | `Dependencies/Dxc-Net/src/IDxcIncludeHandler.cs`, and the `Shaders` module when it lands | the Beef's `EngineIncludeHandler` wrote DXC's vtable itself, with static functions taking the instance back as their first argument and a reference count it kept by hand, because a Beef object cannot be given a vtable. The attribute does all of it here. Unlike the SDL and Vulkan callbacks, which stay `[UnmanagedCallersOnly]` plus a `GCHandle`, this one is a COM interface with an IID, which is exactly what the COM source generators are for: see decision 20 |
| A suite's scratch directory is under the build tree | `Shaders.Tests/ShaderEffectCompileTests.cs`, `ShaderPackCookerTests.cs`, `WgslCookTests.cs` | the Beef wrote its corpora and intermediates under the system temp path. These use a relative directory, which is where the port's other suites already put theirs and what the engine's own convention asks for: scratch data lands under the build tree the tests run in, so a run cleans up after itself and two checkouts do not share one folder |
| The DXC load race keeps the race and drops the reset | `Shaders.Tests/DxcLoadRaceTests.cs` | the Beef's case was Linux only and reached into the binding for `DxcLibrary.Forget()`, resetting its hand written `dlopen` so the resolve ran again with every worker asking. There is no such code to reset: the library is a `[LibraryImport]` the runtime resolves once, on first call, under its own lock. So the thing the file existed to protect is kept, eight compilers built at once and every one of them usable, and it runs on every platform rather than one |
| The WGSL gate runs on Windows, because the suite picks the platform's tools | `Shaders.Tests/WgslCookTests.cs` | the Beef named `Bin/Naga/bin/linux-x86_64/naga` and `Bin/Tint/bin/linux-x86_64/tint` outright, so its WGSL half SKIPPED on Windows although `Bin/Naga` and `Bin/Tint` carry a win-x64 build. The folder is chosen by platform here, and the whole suite runs with nothing skipped: naga translating, the binding shifts surviving into the WGSL, the long float literals shortened for Safari, and tint rejecting the uniformity violation naga only warns about. naga has no macOS build, so a Mac still has no WGSL half and says so |
| Every DXC string is a pointer at the platform's width, not a marshalled string | `Dependencies/Dxc-Net/src/DxcWide.cs` | dxcapi.h spells them all `LPCWSTR`. On Windows that is 16 bits, which is what `UnmanagedType.LPWStr` means; on Linux DXC's adapter header makes it `wchar_t`, which is 32. A `MarshalAs` would have been right on one platform and arrived on the other as half a string of interleaved nulls, which is the kind of fault that compiles, passes on the machine it was written on, and fails on the lane nobody ran yet. The Beef said the same thing where it converted by hand. So each one is an `nint` through `DxcWide`, the suite asserts the width and reads a character back out of a block at it, and the Linux width follows DXC's header and the Beef pending that lane |
| `DxcDefine` holds pointers, not strings | `Dependencies/Dxc-Net/src/DxcTypes.cs` | the C struct is two `LPCWSTR`. A C# struct holding a `[MarshalAs(LPWStr)] string` is a MANAGED type, and a managed type has no address, so `DxcDefine*` does not compile (CS8500) and an array of them could not be passed at all. Both fields are `nint`, which the caller fills with `Marshal.StringToCoTaskMemUni` and frees; nothing in the engine calls `BuildArguments`, which is the only method that takes them |
| SDL's user data is a `GCHandle`, and its callbacks are `[UnmanagedCallersOnly]` | `Shell.SDL3/SDL3Shell.cs`, `SDL3DialogService.cs`, `PendingDialog.cs` | Beef passed `Internal.UnsafeCastToPtr(this)` as SDL's `void* userdata` and cast a `function` for the callback. Neither is available over a managed heap: the object's address is not stable and a managed delegate is not a native entry point. So each owner allocates a `GCHandle` to itself, hands SDL the handle, and the trampoline resolves it back, and each callback is `[UnmanagedCallersOnly]`. It therefore cannot throw across the boundary, which is why the event watch and the dialog trampoline only look things up and copy |
| A dialog's strings are unmanaged for the dialog's life | `Shell.SDL3/PendingDialog.cs` | SDL keeps the pointers it is handed rather than copying them, and the dialog is asynchronous, so the filter names and the default path must outlive the Show that started it. Beef kept Beef `String`s and handed out `CStr()`. Here each one is an unmanaged block the pending dialog allocates and frees, since a pinned managed string would have to stay pinned across an arbitrary wait |
| The window flags and the key modifiers are plain integers | `Shell.SDL3/SDL3WindowManager.cs`, `SDL3KeyMap.cs`, and the project's linked `Aliases.cs` | the binding declares `SDL_WindowFlags` and `SDL_Keymod` as `global using` aliases for `ulong` and `ushort`, and the bits as `SDL.SDL_WINDOW_*` and `SDL.SDL_KMOD_*` constants rather than enum members. A `global using` stops at the assembly that declares it, so the project links the binding's `Aliases.cs` the way Diligent.RHI's consumers link its own, and a signature that meant `SDL_Keymod` says `ushort` |
| `PassBackToPlatform` is not ported, and says so | `Shell.SDL3/SDL3Shell.cs` | the Beef reached Android's `Activity.moveTaskToBack` through a HAND LAID OUT JNI function table, indexing jni.h's `JNINativeInterface` by ordinal with padding fields between the entries it wanted. A .NET Android build reaches Java through its own interop, and there is no Android build of this engine yet (open question 1). Left as nothing, which is what the interface's own default does and what the method means on a desktop, with the reason written where the body was rather than a table that looks like it works |
| A span property is over an array, not over the list | `Shell.SDL3/SDL3WindowManager.cs`, `SDL3InputManager.cs` | Beef handed back `.(mLive.Ptr, mLive.Count)`, a span straight over its list's storage. A C# `List` gives no such span that survives an Add, and these lists are added to while a caller holds the span (the pump pushes events). The array is taken per read, which is a copy the Beef did not make: these are read once per frame by the host, not in a loop |
| The shell, its windows, its queues and its pads are closed by their owner | `Shell.SDL3/SDL3Shell.cs`, `SDL3Window.cs`, `SDL3Gamepad.cs`, `SDL3Mouse.cs` | the Beef freed the SDL window, the gamepad handle and the cached cursors from destructors, in an order that had to put them all before `SDL_Quit`. A C# finalizer must not call into SDL from another thread, so each one is an explicit `Destroy` or `Close` its owner makes and the shell is `IDisposable`: the same rule as the RHI's destructor row, and the ordering it protects is the same one |
| A native callback returns a BYTE where C returns `bool` | `Shell.SDL3/SDL3Shell.cs`, and the binding's `generate.py` | C# `bool` is not blittable and an `[UnmanagedCallersOnly]` method may not use a type that is not: the runtime refuses to prepare one, saying "Non-blittable parameter types are invalid for UnmanagedCallersOnly methods", and it says it at the FIRST unrelated call that happens to need the method prepared, which here was `SDL_CreateWindow`. The generated binding spelled SDL's event filter type `delegate* unmanaged[Cdecl]<void*, SDL_Event*, bool>`, which no managed method can satisfy, so the event watch could not be installed at all. SDL's bool is one byte: the generator now says `byte` inside a function pointer, where a P/Invoke signature can still say `bool` and carry `[MarshalAs(UnmanagedType.U1)]` beside it. Measured across the 49 callback types it emits, 14 named `bool` and were unusable. Found by running the suites, not by the build |
| A fixture is one per case, in a collection that does not run in parallel | `Shell.SDL3.Tests/ShellFixture.cs` | Beef's `scope ShellFixture()` built a shell per case and deleted it at the end of the scope, which is also one `SDL_Init` and one `SDL_Quit` per case. xunit runs collections in parallel by default and two of those overlapping is not something SDL supports, so the fixture is `IDisposable` behind a `using` and every shell suite joins one `[CollectionDefinition("Shell", DisableParallelization = true)]`: the same remedy as the Vulkan suites' collection, for the same reason |
| The headless driver is set through the environment | `Shell.SDL3.Tests/HeadlessDriver.cs` | carried across as the Beef wrote it, including the reason: SDL reads its video driver from the environment during `SDL_Init`, so a hint set beforehand does not reach that decision, and the variable is overwritten rather than defaulted so that a developer whose session names a real driver does not still get a window on screen. `SDL_setenv_unsafe` takes two UTF-8 pointers, which is the one piece that differs: the strings are marshalled to unmanaged blocks and freed |
| `ClearColor.Black` cannot be a default argument, and `default` is NOT Black | `RenderGraph/PassBuilder.cs`, `RenderGraph.Tests/RGTypeTests.cs` | Beef defaulted `SetColorTarget`'s clearValue to `.Black`. A C# default argument has to be a constant, and `default(ClearColor)` is not that value: the struct's `A` initialises to 1, which only `new` runs, so a zeroed one clears to TRANSPARENT black. The parameter is `ClearColor?` with `?? ClearColor.Black` behind it. The subresource parameters DO default to `default`, which is correct for that struct alone because every field of `RGSubresourceRange` initialises to nought, and a case pins that `default(RGSubresourceRange).IsAll` |
| The graph, the transient pool and the GPU profiler are IDisposable; the barrier solver is not | `RenderGraph/RenderGraph.cs`, `TransientTexturePool.cs`, `GraphProfiler.cs`, `BarrierSolver.cs` | the first three hold device objects (pooled textures, the deferred deletions, query sets and readbacks) that have to go back while the device is alive, so each one's teardown is explicit and the graph disposes the pool as the Beef's destructor reached it through the pool's own. The solver needed none: the Beef deleted its per texture trackers and here the dictionary dropping them is all there is to do. A graph MUST be disposed for another reason too, which the suites rely on: `HandlePool` holds one of 255 pool ids per handle type and only `Dispose` gives it back |
| `RGHandle`'s typealias is a linked `global using` in a file of its own | `RenderGraph/RGAliases.cs`, `RenderGraph.Tests/Diligent.RenderGraph.Tests.csproj` | a `global using` stops at the assembly that declares it, so a consumer links the file, as the RHI's consumers link `Aliases.cs`. Its own file rather than `RGHandle.cs`, which declares the tag: a linked file that also declared a type would define it twice |
| `Resources`, `Passes` and `ExecutionOrder` are ReadOnlySpan over the lists' storage | `RenderGraph/RenderGraph.cs` | the Beef handed out `Span<T>` built from `Ptr` and `Count`; `CollectionsMarshal.AsSpan` is the counterpart, and read only because nothing writes through them. The resource span's element type is NULLABLE, `RenderGraphResource?`, because a recycled slot really does hold nothing and every reader already tested for it |
| `RenderGraphConfig` is published as `Config` | `RenderGraph/RenderGraph.cs` | both source trees STORE it and read only `FrameBufferCount`, in the constructor. A private field nothing reads is a build error under this tree's analyzers, and a consumer asking how many slots the graph buffers over wants it anyway |
| `ReleaseTransient` takes a NULLABLE device | `RenderGraph/RenderGraphResource.cs`, `RenderGraph.Tests/RGResourceTests.cs` | the Beef's case hands it null to check that a resource the graph does not own returns before it touches either, which a C# argument check would have thrown on first. The parameter is `IDevice?` and the early return tests both, so the case carries across as written |
| One test support file the Beef did not have | `RenderGraph.Tests/NullDevice.cs` | the Beef stood a backend, a device and its textures up inline in each case with `defer delete`. That is one `using` here, and it remembers the textures and views so a case does not unwind them by hand. `RecordingEncoder`, the Beef's own support file, carries across one for one; its `BeginRenderPass` THROWS without an Inner encoder where the Beef answered null, since the interface here says a pass |
| The profiler suite is serialized against the rest | `RenderGraph.Tests/RGProfilerTests.cs` | it installs the PROCESS WIDE global profiler, which `RenderGraph.Execute` reads to decide whether to measure, so it sits in a collection that does not run in parallel. The Beef's runner was single threaded and needed nothing said |
| `ValidationCallback` is a delegate declaration, not a typealias | `RHI.Validation/ValidationCallback.cs` | the Beef aliased a delegate type; C# has the declaration itself, so the file holds the delegate. `ValidationLog` also HOLDS the callback, where the Beef made the caller keep it alive: a process global diagnostic channel that could outlive its own callback was a footgun with nothing to gain |
| The fifteen DestroyX bodies become one generic helper | `RHI.Validation/ValidatedDevice.cs` | the Beef wrote the same three lines fifteen times (untrack, report if it was not there, forward, invalidate). Here `DestroyHandle` takes the inner device's own destroy as a `DestroyAction<TTag>` delegate, so each one still names its own method and kind in the message and the rule lives in one place |
| `TrackedHandles` keeps its destroyed labels in a plain ring | `RHI.Validation/TrackedHandles.cs` | the Beef's ring held `(handle, String)` and deleted the label it evicted; the strings are the collector's here, so the ring is the array and the cursor alone. `LabelOf` RETURNS the label rather than appending to an out String, which is what the C# string makes natural |
| The suites share one collection that does not run in parallel | `RHI.Validation.Tests/ValidationFixture.cs` | every case installs the PROCESS GLOBAL validation callback, which is how the rules are asserted at all, so two suites at once would each capture the other's messages. `CapturedMessages` is IDisposable rather than destructor driven for the same reason: WHEN the callback comes off is the point and cannot be left to the collector |
| A null `ISurface`, `IFence` or backend is passed as `null!` in the suites | `RHI.Validation.Tests/*.cs` | the layer's job is to catch exactly these, so the cases have to hand it one. The parameters are non nullable because every honest caller has a value, and the null forgiving operator is the test saying it is breaking the contract on purpose |
| `ActionState` and the kind tracker's listener Entry are CLASSES | `Input/ActionRuntime.cs`, `InputKind.cs` | the Beef held both as structs it reached by `ref`. The evaluation mutates an action's state through several helpers, and a struct in a List is a copy, so every write would have been lost; the listener's Removed flag is written while the list is being walked, which is the same problem. Nothing else about them changed |
| A loop counter cannot be cast to an enum, so the control name parser walks the members | `Input/ScriptedInputSource.cs` | Beef's `(T)i` was a compile-time conversion. The C# counterpart would be `(T)(object)i`, which boxes an `int` while KeyCode, MouseButton, GamepadButton and GamepadAxis are all `uint` backed: the unbox throws, which two cases caught. `Enum.GetValues<T>()` gives the same set, and the one member it adds is each enum's Count sentinel, skipped by name. Enum.TryParse was NOT used: it would also accept a number, where the Beef accepted only a case name |
| `ForEachPad`'s delegate becomes a `PadAt` helper and the caller's loop | `Input/ActionRuntime.cs` | the Beef passed a `scope` closure per binding per frame. Binding evaluation is the hottest path in the module, and a helper returning the pad or null keeps the allocation off it while reading the same |
| `Validate`'s optional error becomes an overload | `Input/InputMapValidation.cs` | the Beef took a nullable `String` a caller could leave off. A C# `out` cannot be omitted, so there are two: one that reports the first problem and one that only answers the verdict, which is what its case asks for |
| `InputKind.Name` is an extension METHOD | `Input/InputKind.cs`, `Input.Tests/InputKindTests.cs` | the Beef put the property on the enum itself; a C# enum holds nothing but its members. The call sites read `.Name()` rather than `.Name` |
| ScriptedInput is a playtest TIMELINE, not the scripting surface | `Input/ScriptedInputSource.cs`, `ScriptedInputJson.cs` | worth saying because the name invites the opposite conclusion: these drive a recorded device level timeline for a playtest nobody plays by hand, so the no-scripting decision does not reach them. What it does remove from this module is 20 `[Scriptable]` attribute sites |
| `uLong` is CULong, and CULong is NOT nuint | `Dependencies/zlib-Net/src/Zlib.cs`, `zlib-Net.Tests/BindingTests.cs` | zlib's uLong is C's unsigned long: 32 bits on Windows and wasm, 64 on Linux64, appearing four times in ZStream and in z_crc32's signature, so getting it wrong moves every field after it. The Beef said `c_ulong`; the counterpart is `System.Runtime.InteropServices.CULong`, whose `Value` property is typed `nuint` and so invites the assumption that it is pointer sized. It is not: MEASURED on this machine, `sizeof(CULong)` is 4 where `sizeof(nuint)` is 8. One declaration therefore has the right layout on every target with nothing conditionally compiled, and a case pins the figures so a change to either cannot pass quietly |
| The Beef's bare `static` blocks become named static classes | `Zip/Zip.cs`, and the bindings | Beef declares functions and constants at namespace scope inside `static { }`, so `Crc32(...)` and `MAX_WBITS` are callable after a `using`. C# has no function in a namespace: `Zip.Crc32` and `Zlib.MAX_WBITS` are the counterpart, and a consumer that wants the Beef's call shape back adds `using static`. The RHI.Validation and Input ports did the same where the Beef used one |
| A zip entry's name is read as UTF-8 | `Zip/Zip.cs` | the format says the stored bytes are CP437, or UTF-8 when the entry's flag says so. The Beef read the bytes straight into its String, which is UTF-8; this does the same explicitly, because it is what every tool the engine downloads an archive from writes and the alternative is a code page table for names nothing produces |
| `ZipFileSystem` is IDisposable | `VFS.Zip/ZipFileSystem.cs` | the Beef freed the archive's FileStream from a destructor. It holds that file open for the backend's whole life, which is the point of reading a stored entry in place, so when it closes is the owner's business rather than the collector's |
| `FourCC` stays a method, and the comparisons stay an `if` chain | `Image.DDS/Dds.cs` | the first port of this file turned the Beef's `FourCC('D','X','T','1')` calls into precomputed hex constants, because a C# `switch` label must be a compile-time constant and a `const` cannot call a method. Reverted: nothing here needs a compile-time value, both uses are runtime comparisons, and the constants asked a reader to trust twelve hand-worked numbers instead of reading the four characters. The Beef's own shape, a static helper and an `if` chain, carries across exactly |
| `Math` is qualified where the engine has its own | `Image.DDS/DdsDecode.cs`, `Dds.cs` | `Diligent.Core.Math` and `System.Math` are both in scope, so a bare `Math.Clamp` is CS0104. The clamp is `Core.Math.Clamp`, which is the one the Beef called, and the `uint` max is `uint.Max`, since the engine's Math has no unsigned overload |
| The decode splits into DecodeHdr and DecodeLdr | `Image.DDS/DdsDecode.cs` | the Beef held both in one function because its `scope` lambdas and `defer` close over the one frame. In C# the pointer into `Image.PixelData` has to come from a `fixed` block, and one function with two `fixed` regions around two switch statements nests far enough to hide the control flow. The two halves take the span pointer as an argument instead; the branch between them, and every case inside, is the Beef's |
| A block decoder is a named delegate | `Image.DDS/DdsDecode.cs` | the Beef passed `delegate void(uint8* block, uint8* tile)` inline with `scope` and `scope [&]`. C# names it `DecodeBlock` once, and the captures that the Beef spelled `[&]` (a format's `isSigned`) are ordinary closures. The lambdas allocate where the Beef's `scope` did not, which is a per level cost of one delegate, not per block |
| A 13th case covers the header only read | `Image.DDS.Tests/DdsTests.cs` | `ReadDdsHeader` and `IsDdsFile` are the reason the module splits a header parse out of `LoadDds` at all, and the Beef's 12 cases never called either. The case writes a real file, reads its facts back, and pins the two refusals (a missing file, and one shorter than magic plus header). Counted as an addition rather than parity |
| stb's three write knobs are properties over their exported addresses | `Dependencies/stb_image-Net/src/StbImageWrite.cs` | `stbi_write_png_compression_level`, `stbi_write_force_png_filter` and `stbi_write_tga_with_rle` are stb GLOBAL VARIABLES. The Beef declared them `[CLink] public static extern int32` and read them as fields; C# has no counterpart, since `LibraryImport` binds functions and an `extern` field is not a thing. Each resolves its export once through `NativeLibrary` (via this assembly, so a resolver or a probing path applies as it would to a function) and is reached through a pointer, which is what the Beef's declaration compiled to. MEASURED, because an unexported data symbol gives a null pointer and a crash on first use rather than a load error: all three are exported, and each reads back as stb's documented default (8, -1, 1) before anything writes to it, which also proves the address and width are right. A case pins it |
| stb's revision history and contributor list are not copied | `Dependencies/stb_image-Net/src/StbImage.cs` | the Beef's `stb_image.bf` is 762 lines, most of it stb's history and contributors copied out of the header. The parts a CALLER needs are kept as comments (the pixel layout, what `desired_channels` does, what happens on failure, what the I/O callbacks must do); the history, the contributors and the licence stay in the vendored header beside it, which is where they are maintained |
| `LastFailureReason` returns the string | `Image.IO/ImageIO.cs` | the Beef appended into a caller's `String` to keep the allocation at the call site. The C# returns a `string`, which is what every other engine function that answers with text now does, and the only caller is an error path |
| A path becomes null terminated UTF-8 bytes explicitly | `Image.IO/ImageIO.cs` | a Beef `String` is already null terminated, so `scope String(path)` could be handed straight to stb's `char8*`. A C# `string` is UTF-16 and not terminated, so `Terminated` makes the bytes. Kept as bytes rather than a marshalled string so the allocation is visible where it happens, which is the rule the SDL3 binding set |
| The screenshot destructor is gone | `RHI.Capture/ScreenshotCapture.cs` | the Beef's `~this` only cleared its recorded flag, because there is no device in a destructor to release the readback buffer with, and it said so in a comment. The owning application calls `Release(device)` in its shutdown either way, so the destructor told a reader nothing and has no C# counterpart worth writing. `Release` carries the comment instead |
| The log goes through GlobalLogger's interpolated handler | `RHI.Capture/ScreenshotCapture.cs` | the Beef wrote `GlobalLog(.Error, scope $"...")`, which formats the string and then decides whether anything wanted it. `GlobalLogger.Log` takes an `[InterpolatedStringHandlerArgument]`, so nothing in the message is evaluated when no logger is installed or the level is filtered. Strictly better than the Beef at the same call shape, and the reason no call here uses `string.Create` |
| A consumer of the RHI's handles links `Aliases.cs` and suppresses IDE0005 | `RHI.Capture/*.csproj` | a `global using` is per project, so the handle aliases do not reach a consumer through a ProjectReference. RenderGraph and RHI.Validation already link the one file that declares them and suppress IDE0005, because it declares fifteen handles and no consumer uses all of them. Matched rather than restated: a second declaration of the same alias is the thing most likely to drift |
| THE GUI SANDBOX'S 20 IMAGE TESTS ALL DIFFER, and the cause is PLACEMENT, still being found | `Samples.GUISandbox`, `Data/Tests/GUI/Images` | OPEN, 2026-12-10, and the references are NOT to be re-approved while it is. Measured on this machine: all 20 pictures differ from the Beef's references by 7,964 to 10,799 of 691,200 pixels. It is NOT the backend (the port's DX12 and Vulkan pictures are byte identical, 0 pixels and a largest channel difference of 0), NOT the blend or the glyph coverage (the sidebar's total ink matches within 0.3%, so the ink is displaced rather than lost), and NOT the distance field path (the Lilita page titles differ by 0 pixels). The Beef REPRODUCES its own references: run on a Linux box at the same commit, all 20 of its image tests pass, each at most 156 pixels past the tolerance, so the difference is this port's. Two faults, both vertical: the header's children sit exactly 1 px high, and shifting the reference down one row makes the header match PIXEL FOR PIXEL, both its fonts; and every sidebar nav row with `vertical-align: middle` sits exactly 0.5 px high, while the `bottom` aligned headings match exactly. The port's own numbers at 960x720, scale 1: the nav label's box is 14 tall for a 15 px line, so `Text.Origin`'s middle term is -0.5 and the baseline lands on a half pixel; the header takes its 1 px bottom border off a 60 px panel and then places a 58 px child at 0.000 rather than centring it. `Origin`, the per line height, `FontMetrics`, `ScaledFontView`, `TrueTypeGlyphPacker`, the atlas region to quad maths, the flex cross sizing and the blend state are all line for line identical to the Beef, so the divergence is a VALUE upstream: a box one pixel shorter. WHAT IS OUTSTANDING: the Beef's own geometry for the same widgets, asked of the Linux session (its nav label's `size.Y`, its header's `Chrome.Bottom`, its `.app-title` label's `screenY`), which says which box is right. The probe that produced the port's numbers was temporary and is reverted. CONFIRMED 2026-12-11 against the Beef's own probe, run on the Linux box in the same configuration, which pins BOTH faults to a box height and nothing else: its nav label is 161x15 at screenY 96 with measured 15 and baselineAt 11.875, where the port's is 161x14 at the same screenY 96 with the same measured 15 and baselineAt 11.375, so the label's BOX is 15 in the Beef and 14 in the port and Origin's middle term is 0 against -0.5; the row, the chrome (9/9 on 30), the font and the metrics are identical. The port SHRINKS the label to its button's content box measured with an 8 px inset (30 - 8 - 8 = 14) where the Beef gives it its measured 15 at the same 8 px offset and lets it overflow by one at the bottom, which is a flex CROSS SIZING difference: the port resolves the text part as stretched and the Beef does not, although `items[n].Stretch = (Align == Stretch) && crossSize.IsAuto` reads the same in both trees, so what differs is what Align or Height.IsAuto resolves to for a button's text part. In the header the Beef's two labels are 58 tall at screenY 1 and the port's at 0: the Beef centres 58 in the full 60 and does not deduct the 1 px bottom border, the port deducts it and places the child at the start of a 59 px box. Those two are the whole of the 20 pictures' difference. MEASURED AGAIN 2026-12-11, HEADLESS, and it does NOT support the cross sizing reading: a `Button` with a `.nav` sheet rule over the built-in theme resolves `flex-direction: row` and `align-items: center` in the port, both the values `ButtonBase`'s constructor sets, after a sheet applies and after four frames with its transition running. With Center and a 15 px measured label in a 14 px content box the flex path (which is line for line the Beef's, re-diffed today along with `SelfAlign`, the item setup, the line stretch, `Place`, `Chrome`, `ContentBounds`, `LayoutChildren`, `EditLayoutStyle`, the `LayoutStyle` setter, `CaptureUnstyledValues`, `ShareTextStyle`, `TakeFreeLayoutFields` and `ApplyLayoutKeywords`) gives a 15 px box at a half pixel offset, NOT a 14 px box at the content top: so either the full sandbox resolves something the harness does not, or the 14 comes from the label's own measure rather than from stretching. The harness is known not to reproduce the sandbox exactly: its button's chrome came out 9 px (the theme's `--space-l`) where the sandbox's is 8. The single line case was also measured: a 58 px child in a 59 px content box with `align-items: center` lands at 0 in the port BECAUSE A ONE LINE CONTAINER DOES NOT STRETCH ITS LINE, and that rule is identical in both trees (`lines.Count > 1`), so the Beef cannot be centring 58 in 60 by the path the earlier note inferred either. NEXT, and it needs the Beef's own probe rather than more reading: in the SANDBOX, the nav button's resolved `flex-direction`, `align-items` and chrome, the nav label's `MeasureContent` result and its flex item's cross, and the header panel's size, chrome and line cross, from BOTH trees in the same configuration. The references are not to be re-approved meanwhile |
| `AudioEngine.Forget` walks another engine's voice lists unlocked | `Audio/AudioEngine.cs` | FOUND BY THE BATTERY 2026-12-08, while landing `VG.Backend.Tests`, and NOT caused by it: an `ArgumentOutOfRangeException` out of `Forget` at the backwards walk over `m_dyingVoices`, reached from `AudioClip.Dispose`. The mechanism is plain from the code rather than guessed: `Engines` is a STATIC list every engine registers in, and `AudioEngine.ForgetClip` is static too and calls `Forget` on EVERY engine in the process, which mutates that engine's `m_voices` and `m_dyingVoices` with no per engine lock (the only lock in the file guards the engine LIST). xunit runs test classes in parallel, so one class disposing a clip reaches into another class's live engine and indexes a list that class is shrinking. It is intermittent, and the VG suite only changed the interleaving by adding 58 GPU rows that take 40 seconds. NOT A PORT DIVERGENCE: the Beef has the same static registry and the same unlocked `Forget`. It is also not confined to tests, which is why it is recorded rather than worked around: any application with two engines, or one engine and a clip released on a loader thread, hits it. The fix is a per engine lock taken by `Forget` and by the engine's own mutators of those two lists, which is a locking decision in shipped audio code and so the user's to take rather than a line to slip into a VG commit |
| The serializable registry is THREAD SAFE, where the Beef's was a plain dictionary | `Core/Serialization/SerializableRegistry.cs` | FOUND BY THE BATTERY 2026-12-12, while landing `Editor.App`, and NOT caused by it: eight cases in `Audio.Pipeline.Tests` (6), `Textures.Pipeline.Tests` (1) and `Animation.Pipeline.Tests` (1) failed with `InvalidOperationException: Operations that change non-concurrent collections must have exclusive access`, every one of them inside `Register`'s `Dictionary` insert, reached from a generated `RegisterAll` in a fixture or a setup. The mechanism is plain from the code: a module's `RegisterAll` runs wherever that module is first needed, and xunit runs a suite's test CLASSES in parallel, so two of them inserted into one plain `Dictionary` at once. Each of the three suites PASSED when run alone, which is why the earlier baseline, measured with each suite run from its own output directory, never saw it. FIXED here rather than worked around in the suites, because it is not a test problem: a loader thread and the main thread registering at once is the ordinary use of a process-wide table, and the Beef only ever registered from one thread. The table is a `ConcurrentDictionary`, so `Create` and `IsRegistered` keep the lock-free read a deserialization wants, and the four mutators take a `Lock` as well, which puts the registration observer's calls in insert order (a plugin host's recorder therefore needs no lock of its own) and keeps a `Clear` from interleaving with a `Register`. `ManyThreadsRegisteringAtOnceLeaveOneEntryPerId` is the case: writers on threads of their own, let go together by a barrier, each inserting ids no other writer has so the table resizes under all of them, a shared block after it for the held-id path, and a reader on the lock-free path throughout. It is written to CONTEND because a gentler version of it passed on the broken registry; on that registry it does not come back at all, the reader spinning in a bucket chain that points at itself |
| The rename tables are thread safe too | `Core/Serialization/SerializableRenames.cs` | the same shape as the registry above and hardened with it, on purpose rather than because a case failed: two static plain dictionaries, written by whoever declares a rename, which is a module's startup and so not one thread any more. The file's own comment said "registered once at startup, before anything loads", which was true of the Beef and is not a guarantee C# gives, since a static initialiser runs on whichever thread touches the type first. Both tables are concurrent and the two mutators take a gate, so a rename's two halves (by id and by name) go in together and a `Clear` cannot land between them. `RenamesRegisteredFromManyThreadsAllReadBack` is the case, written like the registry's and in `VersionedPayloadTests` rather than a class of its own BECAUSE the table is process wide and that class clears it: the cases of one class run one at a time, so neither can clear what the other is asserting on. It does not come back either on the plain tables |
| The GUI's element registry is thread safe, and sets its flag last | `GUI/Scene/ElementTypes.cs` | FOUND BY `Editor.App.Tests` 2026-12-12, the same class of race as the two above and a worse one: `RegisterGuiElements` set `s_guiElementsRegistered` BEFORE it built and registered the widget list, so a second thread that saw the flag early took an element set holding whatever had been added by then, and markup naming one of the rest built NOTHING, with no error to read. The Beef registered from one thread, and its element table was a plain dictionary like the registry's. Here the flag is set only after the list is filled, inside the same `Lock` the mutators take, and `Register`, `Unregister` and `Find` are serialized with it; `ForEach` iterates a snapshot, so a factory that registers while being enumerated cannot fault the walk. No case contends it on purpose: the suites that showed it are the ordinary markup ones, which fail outright with a widget missing, and a contending case would have to race a process-wide registration the other suites also use |
| A point list sample cannot build its pipeline on WebGPU | `Data/Samples/RHI/Sample004_Compute/Render.hlsl`, `Sample017_MultiQueue` | these two are the only samples drawing `PointList`, and their vertex shader declares `[[vk::builtin("PointSize")]]`, which VULKAN REQUIRES for a point list and WGSL has no equivalent for at all: a WebGPU point is always one pixel. naga refuses the builtin ("Unsupported builtin PointSize"), so `wgpuDeviceCreateRenderPipeline` hands back a pipeline that is INVALID rather than null, the backend cannot tell, and the failure surfaces two calls later as a wgpu PANIC out of submit. The other 28 samples run clean on WebGPU, and the six needing ray tracing, mesh shaders, bindless, wireframe or border sampling skip gracefully by naming the capability. NOT a port defect: the Beef has no PointSize handling in its WebGPU backend either, and this turned up only because the samples were run on WebGPU, which the Beef's own verification never did. Two separate fixes, and WHERE the first belongs is a decision, not a detail: the builtin has to go from the shader, the cooker or the ingestion path; and a pipeline wgpu reports invalid should fail at creation rather than panicking later, which is the same misattribution `SkyDrawTests` documents |
| The samples' Android data branch has no counterpart yet | `Samples.Framework/SampleApp.cs` | the Beef's `Run` had a `BF_PLATFORM_ANDROID` branch mounting the app's APK in place (`--apk`, through a `ZipFileSystem` over `assets/Data`) instead of resolving a data root. There is no Android host in this tree, so the branch has nothing to compile against; `VFS.Zip` is ported and ready for it, and the comment in `Run` says what the branch did |
| A sample's fields are properties on the base | `Samples.Framework/SampleApp.cs` | the Beef exposed `mShell`, `mDevice`, `mWidth` and the rest as `protected` fields a sample assigned at will. They are `protected` properties with private setters here, so a sample reads the device and the swap chain but cannot reseat them behind the framework's back, which is what the Beef's teardown assumed anyway |
| `DepthBuffer`'s handles are properties, so destroy takes a local | `Samples.Framework/DepthBuffer.cs` | the Beef's `Texture` and `View` were public fields passed straight to `DestroyTexture(ref ...)`. A C# property cannot be passed by `ref`, so each destroy copies to a local, passes that, and writes it back. The same three lines either way, and the handles stay read-only to a sample |
| A desc struct is built with `new`, NEVER `default` | every sample, `RHI.Capture.Tests/ScreenshotTests.cs` | the second time this trap has been paid for in this port, after `ClearColor` in RenderGraph, and this time RUNNING the samples is what found it. The RHI's desc structs carry field initialisers and a parameterless constructor; C# runs those only for `new`, so `RenderPipelineDesc desc = default` zeroes them. `PrimitiveTopology.PointList` is 0, so Sample002, which never sets Topology because the Beef's `RenderPipelineDesc()` already said TriangleList, asked the GPU for a POINT LIST and Vulkan's validation layer said so: "PointSize is not written to, but Pipeline topology is set to VK_PRIMITIVE_TOPOLOGY_POINT_LIST". `Multisample.SampleCount` was 0 rather than 1 by the same route. Nine sites corrected; a C struct in a binding (`SDL_VirtualJoystickDesc`) stays `default`, since zeroed is what C means there |
| A Beef value array in a struct becomes an InlineArray | `Sample007_Instancing/Program.cs` | the Beef's `InstanceData` held `float[2] Offset` and `float[4] Color`, which are VALUE arrays inside the struct and give it the 24 byte layout the pipeline declares as its instance stride. A C# `float[]` is a reference, which would make the struct hold two pointers and the stride wrong in a way nothing would report. `[InlineArray(2)]` and `[InlineArray(4)]` nested structs are the counterpart, and `sizeof(InstanceData)` still feeds the stride as the Beef's did |
| `default` is NEVER used for an RHI desc or layout entry | every sample, `RHI.Capture.Tests` | the trap that cost the most in this port, paid three times: `ClearColor` in RenderGraph, `RenderPipelineDesc` in Sample002, and `BindGroupLayoutEntry` in Sample023. C# runs a struct's field initialisers only for `new`; Beef's `.()` runs them too, so a Beef `.()` translates to `new X()` and NEVER to `default`. Each failure was silent at compile time and would have rendered wrong: a POINT LIST where a triangle list was meant, `Multisample.SampleCount` of 0, a descriptor count of 0. All three were caught by RUNNING the samples under Vulkan's validation layer, not by building or by the suites, which is the argument for the sweep. The Beef's own Sample021 comments warn about the same thing for its array literals |
| `Sedulous.Profiler.Capture` is `Diligent.Profiling.Capture` | `Diligent.Profiling.Capture/` | it follows `Sedulous.Profiler`, which was already ported as `Diligent.Profiling`, so the child keeps the parent's name rather than reviving the old one. Nothing else moved |
| `WriteCaptureFiles` returns the path | `Profiling.Capture/CaptureRecorder.cs` | the Beef appended into a caller's `String` and used an empty result to mean failure. The C# returns a `string`, empty on failure, which both callers already treated as the answer; same contract, one fewer out parameter |
| A Beef `Event<>` becomes a C# `event` | `Settings/Settings.cs` | the first of these in the port. Beef's `Event<delegate void(StringView)>` is a struct that OWNS its subscriber list and has to be disposed, which is what `~ _.Dispose()` on the field was for. A C# `event Action<string>?` is the language's own: subscribers attach with `+=`, nothing owns a list to free, and the destructor line has no counterpart. `MarkChanged` raises it with `?.Invoke`, which also covers the no-subscriber case the Beef's call did implicitly |
| A generated serializable's id is `StableTypeId` | `Settings.Tests/*.cs` | the Beef's `[Serializable]` comptime gave each type a `TypeId` static, and its tests said `SectionX.TypeId`. The C# generator emits `StableTypeId` (a `const ulong`), so the tests say `SectionX.StableTypeId`. The VALUE is the same FNV-1a hash of the qualified name, which `TypeId.Of` computes and a Core test checks the two against each other |
| Two namespaces in one file means BLOCK namespaces | `Settings.Tests/MovedSections.cs` | the rename case needs the same type name in two namespaces, which the Beef wrote as two `namespace { }` blocks beside the test class. C# refuses a file that mixes a file-scoped namespace with any other, so the two moved types live in their own file with block namespaces and the test class keeps the file-scoped form the rest of the tree uses |
| `SettingAttribute` drops the Beef's reflection flags | `Settings/SettingAttribute.cs` | the Beef wrote `[AttributeUsage(.Field, .ReflectAttribute, ReflectUser = .Type | .NonStaticFields)]`, which is how Beef opts a type into reflection at all. C# reflection is not opt-in, so those flags have no counterpart and the usage is the ordinary `AttributeTargets.Field`. Keeping the fields reachable under trimming is the descriptor generator's job, as decision 19 already set out; that generator landed 2026-12-06 |
| A `Span` over a `List` comes from `CollectionsMarshal` | `Heightfield/Heightfield.cs` | the Beef wrote `Span<uint16>(mSamples.Ptr, mSamples.Count)`, reaching into the list's buffer, and the consumers WRITE through it: a test fills the field by assigning through the span, and so will the importer. `CollectionsMarshal.AsSpan` is the same window onto the same buffer. A `ToArray` would copy and the writes would land nowhere, which nothing would report |
| A Beef by-reference `for` over a span becomes an indexed loop | `Heightfield.Tests/*.cs` | the Beef wrote `for (var stored in ref field.Samples) stored = sample`, which binds each element by reference and assigns through it. C# cannot bind a `foreach` variable by reference, so the tests index the span. It is the same memory either way; what would not work is `foreach (ushort stored in ...)`, which copies and silently fills nothing |
| A Beef local value array stays on the stack | `Heightfield/Heightfield.cs` | the slab clip's `float[3](origin.X, origin.Y, origin.Z)` and its three siblings are Beef STACK value arrays, which is what lets the clip loop over the three axes instead of writing each out. `float[]` in C# is a heap array, so four allocations would land in every ray query; `Span<float> originAxes = [...]` keeps them where the Beef had them |
| A default interface member is reached only through the interface | `Fonts.Coverage.Tests/BakedFontAtlasTests.cs` | `IFontAtlas.Mode` and `DistanceFieldRange` have default implementations, which an atlas that is plain coverage does not restate. The Beef's `atlas.Mode` read the abstract class's own default through the instance; C# refuses that on the concrete type, so the case reads them through an `IFontAtlas` view. Worth a row because the compiler error names the member, not the reason, and the instinct is to add an override that says nothing |
| `List.Resize` has no C# counterpart | `Fonts.Coverage.Tests/BakedFontAtlasTests.cs` | the Beef's `List.Resize(n)` grows a list to n zeroed elements. C# `Capacity` is not a count: setting it leaves `Count` at zero, so every index afterwards throws and the atlas reports no pixels. A small helper adds the elements, and the tests use it wherever the Beef resized |
| `SetPixels` takes the buffer by assignment, with no delete | `Fonts.Coverage/BakedFontAtlas.cs` | the Beef deleted the list it was holding before taking the new one, and a test existed for that delete. The dropped list is collected here, so the replacement is the assignment alone; what still holds, and what the comment says, is that the CALLER must not keep writing through the list it handed over. The test that proved the take compares the span's first element against the caller's with `Unsafe.AreSame`, which is the Beef's pointer comparison |
| A Beef destructor that frees GPU handles becomes IDisposable | `Texture.Resource/Texture.cs` | the Beef's `~this` destroyed the view, the sampler and the texture, in that order, through the device it was built on. A collector cannot promise when, and the order matters because a backend that validates objects to a view outliving its texture. `IResourceFactory` already states that the handle disposes what a factory built, so the product implements `IDisposable` and keeps the Beef's order |
| `IStream` is not `IDisposable`, so a stream is released by test | `Texture.Resource/TextureFactory.cs` | the Beef's `defer delete stream` freed the read stream on every path. `IStream` declares no disposal, while an implementation holding a file handle has it, so the read is wrapped in try/finally with `(stream as IDisposable)?.Dispose()`, which is how the rest of the tree releases one. A `using` does not compile against the interface |
| `Diligent.Resource.ResourceState` is named in full in these tests | `Texture.Resource.Tests/TextureFactoryTests.cs` | `Diligent.RHI` declares its own `ResourceState`, a GPU barrier state, and a test of a device backed factory has both namespaces in scope. The Beef had one. The resource lifecycle one is spelled out rather than aliased, so a reader is not left wondering which of the two a bare `Ready` belongs to |
| The clear for a render texture is an array, not a memset | `Texture.Resource/TextureFactory.cs` | the Beef resized a list and called `Internal.MemSet` to zero it, which is the transparent black a render texture starts at so that sampling it before its camera has drawn is defined. A new C# array is already zeroed, so the memset has nothing to do |
| A Beef `StringView` into a record becomes the record's own string | `Shaders.Resource/ShaderProgram.cs` | the Beef's ShaderProgram held views into the ShaderSource it came from, so a program borrowed its source's buffers and could not outlive them, and the factory had to keep the source alive across the registration. A C# string is immutable and shared by reference, so these ARE the source's strings with nothing copied and no lifetime to respect |
| `StripSources` replaces list entries rather than clearing strings | `Shaders.Resource/ShaderSource.cs` | the Beef cleared each `String` IN PLACE, which every view into it then saw at once. A C# string cannot be cleared, so the list entries are replaced. The difference is visible only to a ShaderProgram handed out BEFORE the strip, which keeps the source it was built with; no caller strips across a live program, and the comment says so |
| `ShaderSystem` lives in `Diligent.Shaders`, not `Diligent.Shaders.System` | `Shaders.Resource/*.cs` | the assembly is Diligent.Shaders.System and the namespace is Diligent.Shaders, which is what keeps `using Diligent.Shaders.System;` from colliding with `System` inside a `Diligent.Shaders.*` namespace. Code under Diligent.Shaders.Resource needs no using at all: the parent namespace is already in scope. Worth a row because the error, that `System` does not exist in `Diligent.Shaders`, reads like a missing reference |
| A Beef test that printed SKIP becomes `Assert.Skip` | `Shaders.Resource.Tests/ShaderFactoryTests.cs` | four cases need a DXC runtime beside the binary. The Beef wrote the line to the console and returned, which its runner counted as a PASS, so a machine without DXC reported seven passing cases having compiled nothing. `Assert.Skip` tells the runner. All four ran on this machine and the suite reports 0 skips, which is how that is now checkable |
| A null window's native handle is its id, not a pointer to itself | `Shell.Null/NullWindow.cs` | the Beef put `Internal.UnsafeCastToPtr(this)` in `NativeWindow.Window`, and a test took the surface away and checked the handle went null. Nothing ever dereferences it, so what the pointer supplied was a value that is distinct per window and never zero: the id is that, without pinning a managed object or handing out an address |
| `SetScreens` copies nothing, because a C# string cannot be mutated behind it | `Shell.Null/NullWindowManager.cs` | the Beef's Screen BORROWED a `String` for its name, so the manager copied each one and a case proved it by mutating the string it had handed over. A C# `Screen` struct holds an immutable `string`, so the struct copy is already safe and that mutation has no counterpart to write |
| The last text input area is a named record, not an unnamed tuple | `Shell.Null/NullWindow.cs` | the Beef held `(int32 x, int32 y, int32 width, int32 height, int32 caretX)` and read it positionally. A C# tuple would work the same way; a `readonly record struct TextInputArea` spells the five out at every use and compares in one assertion |
| A headless shell's default settings are `Create()`, never `default` | `Shell.Null/NullShell.cs` | the Beef's `NullShell(WindowSettings settings = .())` ran the struct's field initialisers, so the default shell got a 1280 by 720 window titled Shell, which a case asserts. A C# default parameter cannot call `Create()`, and `default` would zero every field: no title and no size, with the case failing on the title and nothing else saying why. The parameter is nullable and null means `WindowSettings.Create()`. The fourth time this trap has been paid for in the port |
| `GraphicsDeviceDesc` and `RenderWindowDesc` get a `Create()` | `Graphics/GraphicsDeviceDesc.cs`, `RenderWindowDesc.cs` | both Beef structs carried field initialisers that a `.()` ran, and a defaulted one here is not them: the device desc would ask for ZERO frames in flight, which divides by zero on the first AdvanceFrame, and the window desc for a zero buffer swap chain. `Create()` is where the defaults live, as WindowSettings.Create already is. Fifth and sixth time this trap has been paid for |
| The validation default tests `DEBUG`, not `RELEASE` | `Graphics/GraphicsDeviceDesc.cs` | the Beef wrote `#if RELEASE` for a validation default that is off in an optimized build. C# defines DEBUG for a debug build and nothing for release, so the test is inverted rather than renamed. The first preprocessor conditional in the port, and its case tests the same way |
| `PresentModes.Named` is a read-only span over a private array | `Graphics/RenderWindowDesc.cs` | the Beef exposed a `NamedPresentMode[3]` field, which is a value array: a caller reading it got a copy. A C# array field hands out the reference, so any caller could rewrite the table every executable's settings parse through. The array is private and the property is a `ReadOnlySpan` of it |
| The web backend's one frame clamp is a note, not code | `Graphics/GraphicsDevice.cs` | the Beef clamped frames in flight to ONE under `BF_PLATFORM_WASM`, because a browser surface hands out a single reused texture while submit validates asynchronously: more than one frame in flight drops submits and silently produces nothing from a one shot bake. The reasoning is recorded at the clamp site. `RHI.WebGPU` landed 2026-12-08, so there IS a backend to clamp for now, but still no way to run the case that would prove it: the clamp only matters on a browser surface, and `Shell.Web` and `Runtime.Web` are not ported. It stays a note until a web host can exercise it |
| `[CRepr]` becomes `[StructLayout(LayoutKind.Sequential)]` | `Geometry/StaticMeshVertex.cs`, `VertexSkinning.cs` | both are GPU layout contracts uploaded verbatim and read by a shader that knows where each attribute sits, which is what the Beef's `[CRepr]` guaranteed against its packer reordering fields. The tests measure the result rather than trusting it: `Marshal.SizeOf` for the 52 and 24 byte strides, `Marshal.OffsetOf` for all five vertex fields and both skinning fields |
| C# has no `alignof`, so the alignment is MEASURED | `Geometry.Tests/GeometryTests.cs` | the Beef asserted `alignof(StaticMeshVertex) == 4`, which is the difference between a packed stream and a SIMD aligned one whose stride would be padded to 64. A probe struct of a byte followed by the vertex puts it at the vertex's alignment, and `Marshal.OffsetOf` reads that back as 4. The size assertion alone would catch the padding, but not the intent |
| A Beef `Float3[3]` becomes three named fields | `Geometry/MeshRaycast.cs` | the hit's three corners were a value array, read by index in NearestCorner's loop. Core's inline array sizes are 2, 4, 8 and 16, so a Buffer4 would leave a fourth element a reader has to know to ignore. The three are named, and a `Corner(int)` accessor serves the loop |
| `StaticMeshLife` needs no SharedObject | `Geometry/StaticMeshLife.cs` | the Beef derived it from SharedObject so several owners could share one token and the last out released it, and a holder called Retain and Forget. A `WeakReference` to a plain object stops resolving once the mesh is collected, which is the whole question a GPU cache asks, so the token is an empty sealed class. SharedObject was never ported; ResourceHold made the same call for the same reason |
| CA1517 is suppressed over the tangent span, with the reason | `Geometry/StaticMesh.cs` | the analyzer reads `GenerateTangentsImpl`'s `Span<StaticMeshVertex>` as read-only and asks for a ReadOnlySpan. It is wrong: the final loop writes `vertices[i].Tangent` through the span's ref returning indexer, which a ReadOnlySpan refuses outright, and writing the tangents back is what the method is FOR. Suppressed at the signature rather than project wide, so the next one of these is still reported |
| `[Scriptable]` is dropped | `Model/Enums.cs` | the Beef's `[Scriptable(.AllPublic)]` on TextureWrap opted the type into its reflection tables. C# reflection is not opt in, so there is nothing to annotate and nothing to replace it with. Diligent.Input's InteractionKind recorded the same for `[Reflect]` |
| The Model enums live in one file | `Model/Enums.cs` | the Beef gave each of its fourteen small enums its own `.bf`, which is its convention. One file of enums reads as one table of what the importer can say, and a reader looking for AlphaMode does not have to know it is its own file. The types and their values are unchanged, and the values are STORED, so none was reordered |
| An importer's measured test count was out by ten times | `PORT_STATUS.md` | the ledger said Model had 62 test lines against 1,572 of code, which read as a module barely covered. It is 691 test lines against 1,061, and 33 cases. Worth a row because the number was the one an estimate of remaining work leaned on |
### The styling cluster: the sheet, the parser, and an audit of the ledger itself

`StyleRule`, `StyleSelector`, `StyleSheet` and `CSSParser` are ported and their `.bf` files
retired, which closes everything in the styling cluster below `StyleManager`.

**The sheet.** A rule is filed in the index under its subject compound's key: its id, else its
FIRST class, else its tag, and a subject with none of those is tried on every element. The first
class rather than all of them is deliberate: `.a.b` is filed once, under `a`, so an element
carrying only `b` never sees it, which is correct because the rule needs both. The index is built
lazily and invalidated by anything that touches the rules, which is why `AddRule`, `MutableRule`,
`ResolveSprites` and `PrependImported` all clear the flag rather than trying to patch it.

The cascade runs low to high and simply overwrites, so `!important` is enforced by
`ResolvedStyle`'s setter rather than by the cascade: the sort puts the winner last, and the setter
refuses to let a later normal value overwrite an earlier important one. Custom properties go
first, all of them, before any declaration is read, because a `var()` anywhere may name a token
declared by a lower-specificity rule or inherited from an ancestor. `currentColor` settles between
those two passes: it needs this cascade's winning `color`, and every other declaration may read
it. The match sort is an insertion sort and must stay stable, since two rules of equal origin and
specificity are ordered by their place in the sheet and a sort that reordered equals would stop a
sheet's last word winning. `PrependImported` moves rather than copies, because an `@import` comes
first in source order and the importing sheet now owns those rules.

**The parser.** Parts travel as `Range` values into the whole source rather than as detached
views. The Beef passed `StringView` slices and recovered a part's position by subtracting its
pointer from the whole source's, to report the line a skipped rule sat on; a C# span cannot be
located inside its parent, so every part is a range into `Source.Whole` and all indices are
absolute. That removes the relative-to-absolute step the Beef needed rather than adding one.

Comments are blanked, not removed, and their line breaks kept, so a rule's place in the cleaned
text is its place in the file and the line an inspector reports is the real one. A quoted string
is whole and a `;` inside parentheses does not end a declaration, both for one real case:
`url(data:image/svg+xml;base64,...)`. A stray closing brace is consumed and the rules after it are
still read, rather than dropping the rest of the file, and a selector that can match nothing is
still added and only reported, because it is a typo rather than a syntax error and dropping it
would stop an inspector showing the author the rule they wrote. A keyframe offset is always read
as a percentage: `from` and `to` by name, everything else divided by a hundred whether it carried
a `%` or not.

`FindChar` is not ported, being the Beef's hand-rolled search where C# has `IndexOf`, and
`StyleSheet.DeleteEntries` goes with the rest of the reference counting.

**The command cluster.** `Node.Command`, `HasCommand`, `OnBoundCommandState`,
`OnBoundCommandText`, `RunBoundCommand`, `ActivateAsClick`, `MotionSettled`, `AdvanceEntrance` and
`BindCommand` land together, since all of them turn on `BindCommand`. A bound control follows its
command through two effects rather than one: the first follows the command's state (the id, the
GUI, where focus is, the enabled and checked flags), the second what the control shows (label,
icon, and the keys that run it). They are split because the second reads the keymap and the
context stack, which the first has no reason to re-run for, and an effect re-runs whole. The
bindings are made once, on the first command set, and then follow the id through its own signal;
re-binding per id would leak an effect per assignment. Availability is asked of the root's context
rather than of the command, because it means whether a handler sits on the focus path. Both
callbacks run untracked, since they reach a subclass that may read anything and a read inside the
effect would make that a dependency.

An entrance takes its next step through the mutation queue, not in place, because `MotionSettled`
is called from inside the style pass's walk or an animation's tick, and advancing there would
restyle a node mid-walk; the phase is re-checked when the step runs. That deferred step is the one
place in the file where the Beef's reference counting survives, the node being destroyable between
the enqueue and the drain. `MotionSettled` does nothing while the style is dirty, because a
transition of the state before this one may have ended first, so the pass has not yet shown the
state whose motion would settle it.

**The ledger audit, and four faults in my own excision.** Porting that cluster turned up
`Node.Command` missing from both the port and the ledger: the excision had taken it out on a
global name match, `Command` being a name that occurs in the module many times over. That is a
silent loss of work, so the ledger was audited whole, every surviving `.bf` compared against the
reference tree for members excised although nothing ported them. The audit found, and this commit
restores:

- six `StyleManager` fields (`mRootFontSize`, `mOwners`, `mAnimations`, `mSweepAt`,
  `mImportsExpanded`, `mFontFacesLoaded`), two `Tween` fields (`mDataType`, `mWhole`), and
  `Window`'s `LetGo`, in files whose C# side is still a skeleton;
- five whole nested types, `StyleManager.AncestorStateRead`, `MenuBar.BarEntry`,
  `Splitter.PaneState`, `ToastHost.Incoming` and `TextArea.ShownLines`, dropped not member by
  member but as a cascade: the tool removes a type once it has no members left, and every one of
  their fields had been wrongly excised first.

So the tool had four faults, each of which the ledger now shows: a global name match where the
check had to be per file; no reading of Beef's delegate-field syntax; the empty-type cascade on
top of the first fault; and no structural check after the edit. The repair is `verify.py`, which
compares one `.bf` against the named `.cs` files that ported it, and a string-aware brace balance
over the whole ledger, which now reports all 42 files sound.

Five of the audit's remaining findings are deliberate and stay excised: `Node.PinWhileLive` and
`EventDispatcherDetail.Hold`, being reference counting a garbage collector makes unnecessary;
`EventDispatcherDetail.ClearVariants`, with the rest of the `System.Variant` plumbing that
`GuiValue` replaces; `Node.mDrawnFrame`, whose `DrawnFrame` is ported over a different backing;
and `EventDispatcher.mGestureIds`, a `uint64[2]` that became the named pair `m_gestureIdA` and
`m_gestureIdB`. The rest were locals inside excised bodies, which the audit's parser cannot tell
from members and which are correctly gone.

One lesson about the audit itself: it reported three delegate fields as lost that were present all
along, because its parser reads no better than the excision tool's did. Restoring them made
duplicates, caught by reading the files rather than the tool's summary. A tool's report is
evidence, not a result.

### StyleManager, and a gap it uncovered: nothing frees a node's element slot

`StyleManager` is ported and `StyleManager.bf` retired, which closes the styling cluster. The one
structural change is in how it keys its caches, and it removes machinery rather than adding it.

**The caches are keyed by the node, where the Beef keyed by its address.** A raw address may be
reused by a later widget, so the Beef kept an `Owner` record per address (a serial, plus the
widget's slot and generation in its GUI's element table) and checked it on every touch; `IsOwn` and
`Claim` existed for that, and `ApplyMotion` began by asking whether the entries at this address
were even its own. A reference cannot be reused, so `Owner`, `KeyOf`, `IsOwn` and `Claim` are all
gone and that question cannot arise. Four of the verifier's five unported members are exactly that
record's fields, and the fifth is `ReleaseRef`.

The sweep stays, for the other reason it existed: bounded growth. A dictionary keyed by node holds
its widgets alive, so entries for destroyed widgets must still be dropped, and the handle that says
whether a widget is gone is `Element<Node>`, which the port keeps for precisely this kind of
identity question.

**And that is where the gap is. Nothing in the port ever calls `ElementTable.Free`.** The Beef
freed the slot in `Node`'s destructor, along with releasing the table and detaching the children; C#
has no deterministic destructor, and no explicit teardown has been ported to stand in for it. The
consequence is not a leak of memory but a loss of an ANSWER: `Node.Weak.cs` says a weak hold "reads
as gone once the node is destroyed", and at present it never does. Everything built on that reads a
removed node as still present:

- `StyleManager.SweepGone` can never drop an entry, so the per-widget caches grow for the life of
  the manager. The Beef's own suite has a case for this, two thousand rows made, styled and
  destroyed with nobody calling `Forget`, asserting the cache stays under 600.
- `Element<T>` and an action's weak target cannot report their node gone, which is the whole
  purpose of the slot and generation.
- `StyleAnimation` holds its widget through `Element<UINode>` so that a destroyed widget ends the
  animation; it would instead run on.

This is a decision for the `Node` port rather than this cluster, since what should free the slot is
an explicit teardown the Beef did not need, and where it is called from is a question about the
tree's ownership. It is recorded here rather than worked around, and `Forget` remains the one way a
caller can drop a widget's entries today.

The three suites that depend on a node being destroyed keep their `.bf` for it:
`TransitionTests.bf` keeps `AWidgetDestroyedMidMoveEndsItsAnimation` and
`DestroyedWidgetsEntriesDoNotPileUp`. That second case also has a half that has no meaning in the
port at all, a widget landing at a destroyed one's address, and it should not be ported when the
rest of it is.

**CLOSED**, in the entry below on a node's end of life: the table holds its nodes weakly and
`Node.Dispose` frees the slot, so `SweepGone` sweeps, `Element<T>` reports a node gone, and all
three suites' cases are ported. The address halves stayed unported, as this said they should, each
asking instead the sentence that half was guarding.

**What the restyle pass costs is the point of most of the file**, and the comments name what each
guard cost before it existed. A state read through an ancestor reaches the subtree only where a rule
reads it that way: a hover moves through every ancestor of the pointer, so restyling each one's
subtree for any rule's ancestor hover restyled whole pages at every mouse move. A rearrangement
restyles the children, not their subtrees, unless a rule reads siblings through a compound with a
step below it: restyling every child's subtree made each popup or tooltip joining the root restyle
the whole page, which measured a second in Debug. `LearnRelations` is what makes those guards
possible, asking the sheets once which states any rule reads through an ancestor or a sibling;
without it each guard would have to assume the worst.

Two smaller notes. `InlineStyleSpan` was added to `UINode` because the cascade and the trace take a
span and `InlineStyle` is an `IReadOnlyList`; a restyle reaches it per widget per frame, so it goes
through `CollectionsMarshal` rather than copying. And `MarkViewportReaders` is static here, which
the analyzer asked for and which is correct: it reads the node, not the manager.

### The styling cluster's tests

The Beef's test ledger is itself a ledger, and its cases are ported rather than invented, because
they test what I would not have thought to check. Sixty-eight cases are in and passing, in nine
files: `CSSParserTests` (10), `StyleSelectorTests` (15 of 19), `CssCascadeTests` (8),
`StyleSheetTests` (8), `AtRuleTests` (4, gathered from three suites), `KeyframesTests` (9 of 11, as
ten tests), `TransitionTests` (12 of 14), with `StyleFixtures` and `SceneFixtures` under them.

Several are regression tests with the bug in the name, and all of them passed first run: `@media`
nested a hundred thousand deep and `:not()` nested as deep, both of which ran the stack out;
`:nth-child(4294967297)` wrapping to 1 and matching the first child; a part's `:hover` sharing
specificity bits with `:first-of-type`; a rotation through matrices going the short way round, 170
degrees to -170 passing 180 rather than 0.

Two of them pin reasoning this port had to do on its own.
`RulesFoundThroughDifferentKeysStillTieBySourceOrder` has the element list `.b` before `.a`, so
`.b`'s rule is FOUND first while `.a` came first in the sheet, which is exactly the stable-sort
property `SortMatches` was written for. `EachKeyKindFindsItsRulesAndARuleAddedAfterAResolveIsSeen`
covers all four index key kinds and then adds a rule after a resolve, pinning the lazy index
invalidation.

Both fixtures lost something in the port, in the same way: the Beef's `StyleFixtures.Widget` handed
back a widget the caller had to release, `Row` released its parent and every child in a destructor,
and `SceneFixtures.NewScene` released its own reference to the context because the root's kept it.
The collector does all of that, so every `defer ReleaseRef()` disappeared from the suites.

### Tween, and the Styling directory emptied

Tween and TweenImpl are ported and both .bf files retired, which leaves no .bf at all under
Styling. Eighteen of TweenTests' twenty-one cases came with them and pass.

TWEEN TAKES ONE OF THREE ROUTES AND DECIDES WHICH AT ITS FIRST FRAME, not when it is made, because
the answer depends on the node it resolves to and on what the sheets know. A property a sheet names
on a node a sheet styles goes through the animated layer, as CSS animation origin composes over the
cascade; any other name is a reflected property through its accessors; a data value has no node at
all. The case worth naming is the fourth: a property CODE set is not the style route even where a
sheet names it, because code value is the node own, which the style pass leaves alone, so the tween
moves it as code would and going through the layer would write a value the pass then ignored.

THE OWNER MARK IS WHAT MAKES CANCEL AND REPLACE SAFE. Every tween takes a number no other has had,
writes it beside its value in the layer or the data model, and checks on every frame that the mark
is still its own; one whose property was taken stops rather than fighting for it. Cancel removes
the mark so the sheet has the property back, Replace only stops so the tween that took it starts
from the value showing. The counter is per library, so two binaries cannot hand out the same mark.

THE OVERRUN IS WHAT MAKES A SEQUENCE EXACT. A step that ends mid-frame reports the time it did not
need and the next step starts with that, so ten short tweens in a row do not drift by ten frames.
A parallel group reports the LEAST of its steps overruns, the time past the end of the step that
finished last. The repeat loop is guarded at 64 turns, since a group of zero-length steps repeating
without end would otherwise spin inside one frame.

What the port drops: the System.Variant plumbing, which GuiValue replaces, so Mix and Distance
switch on the boxed value type and CopyVariant has no counterpart at all; and the script half,
EaseScript, OnFinishedScript, AddScript, AddGroupScript and CallScript, each the native verb with
a ScriptDelegate in place of a callback. The reference counting goes with the collector, and with
it the comments about who releases what; what survives is the ORDER, a tween shaped before it runs
and RunAction starting it, which is when it takes its property.

The four cases left behind are blocked on two things already recorded: a node being DESTROYED,
which nothing can do while no element slot is ever freed, and Slider, still a skeleton.
TweenTests.bf keeps APausedGUIsTweensStandStillADestroyedNodeTakesItsTweensWithIt, whose pause half
is ported under its own name, ATweenKeptPastItsGUIFindsNoTargetAndTouchesNoFreedTable,
AReflectedPropertyMovesThroughItsAccessorsAsCodes and ASpringMovesAReflectedPropertyAndRunsAsAGroupsStep.

One repair to the ledger belongs here too. The member restore of the previous entry put three
things back twice: it restored five nested types whole and then restored fields into them that the
types already carried, so AncestorStateRead.Compound, MenuBar.BarEntry two fields, Splitter.Pane
and TextArea.mArea each appeared once too often. A count of every declaration against the
reference now runs over the whole ledger, since the excision only ever removes and a ledger count
above the reference can only be a fault in a tool that put something back. It reports no
over-counts, and the three duplicates are gone.

### The button family, the dispatcher's keyboard half, and three container widgets

Nine more files retired: Panel, ListView and ScrollView (constructors only), the whole button
family (ButtonBase, Button, CheckBox, Radio, ToggleSwitch), and EventDispatcher. Eighteen test
cases came with them.

**One widget with flags, not a widget per kind.** An icon button has an icon, a toggle button
`toggle`, a repeat button `repeat`, and CheckBox, Radio and ToggleSwitch are the same core with an
indicator part. A sheet's `button { ... }` therefore reaches all of them, which separate classes
would not. The parts are tagged `text` and `icon` rather than `label` and `image` for the same
reason in reverse: a sheet's labels are not a button's text.

**ApplyChecked is the quiet path and ChangeCheckedByUser is the loud one**, and every entry point
picks one deliberately: a change the user makes reports `change` and the toggled callback, a state
set from code reports nothing but to bindings. KeepsChecked is what makes a radio a radio, and it
is true when the group forbids none, when SetKeepsChecked says so, or simply when the button has a
group `name`, so a named button is exclusive with no group object existing at all. A choice from
indeterminate goes to CHECKED rather than toggling, which is what a tri-state check box does.

A detail the drawing had to keep: **checked draws a tick, not a filled square**, so checked never
reads as the mixed state's bar, and the test pins it by asserting the two states draw DIFFERENT
vertex counts rather than merely more than the empty box. The switch's knob sits at the inline end
rather than the right, so a right-to-left GUI moves it the other way.

**The dispatcher's keyboard half is an order, and the order is the whole of the file.** A key
capture outranks everything, because a shortcut editor must see the raw key. A modifier pressed
during a capture is REMEMBERED and becomes the stroke only if released before another key goes
down, which is how `Shift` alone binds while `Shift+S` still binds as a pair. Then a drag, reading
Escape as cancel and, for a pointer drag, watching only the MODIFIERS, since those turn a copy into
a move. Then a focus that captures every key, so a game in an editor's panel gets its WASD and only
Shift+F1 frees it. Then the focused widget and its ancestors, so a field's Ctrl+A beats a global
one. Then Tab, negotiated rather than claimed: a widget that captures Tab keeps a bare Tab and
Ctrl+Tab traverses instead, and a captured Tab reports handled even when the widget did nothing, so
it never falls through to navigation. Then the keymap, with the modifier key's own code stripped
from the stroke so Left Shift is `leftshift` and not `shift+leftshift`. Then access keys, searched
inside the open menu rather than the whole GUI. Navigation is last, and only with no modifiers.

A pad's buttons enter as keys: South activates as Return does, and East becomes Escape so a
widget's own Escape handling works rather than being read as a `back` command.

Two of EventDispatcher's last members are pure reference counting, SetGestureTarget and
SetDragPreview, each an AddRef, a ReleaseRef and an assignment. The port already assigns both
fields directly, so the collector leaves nothing of them.

**Two more members had been wrongly excised**, both caught by the compiler rather than by a check:
ListView.CreateContent and ListView.BindContent, taken out on a global name match because TableView
declares the same two. That is the fault already recorded, and it is worth noting that the compiler
catches this class of loss whenever the member is an override of an abstract one, and catches
nothing when it is not. The per-file verifier remains the only check that does not depend on luck.

One tooling note: the member verifier reported sixty-four of EventDispatcher's members missing when
handed only the files I guessed at, and ten when handed every EventDispatcher*.cs. Eight of those
ten live on Node rather than on the dispatcher. The lesson is the same one as before, which is that
a tool's report is evidence rather than a result, and that this verifier's answer is only as good as
the file list it is given.

### The ledger was wrong about most of the remaining widgets, and why both audits missed it

Porting TextArea turned up eight of its members gone from the ledger with nothing of TextArea in
the port at all. That prompted a third audit, and the answer is much worse than the two before it
found: roughly four thousand lines of Beef had been excised from widgets the port has not begun.
Every one of those files has been restored from the reference tree, and the ledger has gone from
5,660 lines to 8,654 as a result. The figure went UP because the earlier figures were lying.

**Why the first audit missed it.** It asked whether an excised member's name appears anywhere in
the port. `MeasureContent`, `BaselineAt`, `OnDraw`, `OnKeyDown` and `CollectStyleParts` appear on
most widgets, so every widget's copy of them vouched for every other widget's. That is the same
global-name fault as the excision itself, reproduced in the tool written to find it.

**Why the second audit was no better.** Pairing each `.bf` with the `.cs` files named after it
fixed that, and promptly condemned thirteen members of `GUIClusterImpl` which are ported perfectly
well into `Node.Context.cs`, `Node.Routing.cs` and `Node.Cluster.cs`. The convention it relied on,
that `X.bf` is ported by `X*.cs`, does not hold for a file that is an extension of another type.

**The question that settles it.** Does the port declare ANY member of this type? A widget whose
`.cs` is a bare `public partial class X { }` has nothing ported, so every member missing from its
ledger file is missing, full stop, and the file is restored whole. Seventeen files answered that
way: ColorPicker, ComboBox, EditableLabel, Expander, NumberField, ProgressBar, RangeWidget,
ScrollBar, Separator, Slider, Splitter, TabBar, TabView, Toast, Window and StyleCheck, with
ListBox and MessageBox restored after inspection since their ports hold only static helpers.
Neither earlier audit asked it, because both were built to compare members rather than to ask
whether the work had been done.

Seven members remain excised and every one is a recorded divergence: `Node`'s AddRef, ReleaseRef,
RefCount and PinWhileLive, which are reference counting; `Node.mDrawnFrame`, whose `DrawnFrame` is
ported over a different backing; and `GuiReflect`'s mTag and mType, backing fields that became
properties.

`GUIClusterImpl.bf` was retired rather than restored, its seventeen members having been ported into
`Node.Context.cs`, `Node.Routing.cs`, `Node.Cluster.cs`, `Node.Misc.cs` and `UINode.cs`, with its
detail class's one static becoming `UINodeDetail.NoPartStyle`.

Two files now over-report slightly, ListBox by its two static split and join helpers and MessageBox
by its enums and role helpers, all of which are genuinely ported. That is the safe direction: a
ledger that claims more is left than there is will be corrected by the per-file verifier when the
file is ported, where one that claims less loses work silently.

**What this says about the process.** The excision tool and three audits have now each been wrong
in the same way, by trusting a name to identify a member. The only check that has never given a
false answer is reading the file. The per-file verifier remains the gate before retiring anything,
and the honest summary of the whole episode is that a ledger is a claim about work, and a claim
about work cannot be checked by matching strings.

### Menu, the button family, and the widgets they unblocked

Menu is ported, and with it MenuBar, UIWidget's context menu, TextEditBase's edit menu and
TextArea. Menu.bf was 991 lines and its 146 members all verified.

**A submenu is a popup of its item, and that one decision gives the whole chain for free.** Open,
it is the item's child, so the menus holding it are its ancestors and the popup stack's nesting
rules do the rest: a press inside any open menu closes only the menus deeper than it, opening
another item's submenu closes the open one, and closing a menu closes what it holds. Nothing in
Menu tracks a chain.

**The safe area is why a submenu does not flicker shut.** Heading for an open submenu, the pointer
crosses other rows, and each of those hovers would close it; so a hover is deferred while the
pointer is inside the triangle from where it was to the submenu's near edge, and if it rests there
instead, the row under it takes over. The apex is where the menu LAST saw the pointer, because the
hover arrives before the move does.

**A row is lit by focus, and the pointer moves the focus.** The keys and the pointer therefore
share one highlight; two rows lit at once was ambiguous about what Return would do. A row that
cannot take focus gives it back to the menu, which lights nothing.

A menu sizes itself through `Arrange` rather than `Size`, because a popup that fits its content
measures again every pass and setting `Size` would pin it, holding a stale height when a font
arrives. Its keys are bindings in the menu key context rather than hard-coded, and an open menu
PROPAGATES the inline arrows up to a menu bar, which is how Left and Right move between menus.

On the button side, one widget with flags rather than a widget per kind: a sheet's `button { ... }`
reaches the toggle, the icon button and the repeat button alike, and CheckBox, Radio and
ToggleSwitch are the same core with an indicator. `ApplyChecked` is the quiet path and
`ChangeCheckedByUser` the loud one, and `KeepsChecked` is what makes a radio a radio: true when its
group forbids none, when SetKeepsChecked says so, or simply when the button has a group `name`, so
a named button is exclusive with no group object existing.

Menu's `Activate` needed no hold on its ancestors, where the Beef took a reference to every one.
The ORDER still matters, the action running before the event routes through them, but the Beef had
to hold them because closing the menu deleted them and the route would have walked freed memory;
here the collector frees nothing the route can reach, and a node taken out of the tree simply has a
null parent, so the route is shorter rather than unsafe.

## Decisions taken

Dated, with the reason, so none of them gets re-litigated from memory.

1. **2026-12-05. Port Sedulous, read Raptor for the allocators.** Sedulous is current to within
   about 35 commits, its suite is the larger one (202 projects and 306k lines against 190 and
   254k), and it kept the comments (measured by comment share, denser than the C++ in `Core`,
   `Render` and `Scene`). The C++ is read for the allocator threading and for the 963 lines in 7
   modules with no Beef version.
2. **2026-12-05. Translate in place.** The Beef is imported unchanged in its own commit, then
   `git mv Thing.bf Thing.cs` and edited, so the translation is a readable diff and git sees the
   rename. `git ls-files "Code/**/*.bf"` is the ledger.
3. **2026-12-05. Bottom up by dependency wave, Foundation and Pipeline first**, not in vertical
   runnable slices, with checkpoints inside the order instead.
4. **2026-12-05. Close the two collections rather than defer their two upward edges.** Five
   Engine modules (14,610 code) come in as wave 12 so `Render.Pipeline` and `Scene.Pipeline` can
   land, and wave 8's renderer gets a scene to render.
5. **2026-12-05. Vulkan first, not WebGPU.** Same wave, same dependencies, so it is a
   substitution. The 51k-line `Bulkan` binding looked like the cost, and is not: Bulkan is a fork
   of `EvergineTeam/Vulkan.NET`, a C# binding on NuGet as `Evergine.Bindings.Vulkan`, so the C#
   half of those 46,692 generated lines already exists. Both keep the raw Vulkan names, which
   makes the 8,945-line backend a transliteration rather than the rename a prefix-stripping
   binding would force. Saves the `wgpu-native` prebuilt and 1,249 lines of backend tests, and
   needs no second backend for Android.
6. **2026-12-05. The Vulkan binding is a fork of `EvergineTeam/Vulkan.NET`, not a reference to
   its package.** Bulkan is a fork of the same project, so the C# output already exists; the fork
   goes to `Dependencies/Vulkan-Net/` with its generator, at wave 4 rather than now. Forking
   rather than referencing owns the three things that matter: a `delegate* unmanaged<>` loader
   for the NativeAOT player, a vendored `vk.xml` so a spec bump is a deliberate commit, and the
   generated `sType` struct defaults, which `RHI.Vulkan` leans on at 141 sites across 91 types
   and whose absence would be a runtime validation failure rather than a compile error. The
   fork's fluent setters are used at zero sites and need not be emitted. Keep it minimal and
   rebased: its value is that upstream regenerates from `vk.xml`. Acceptance test is a probe
   naming all 132 commands and 183 types the backend calls.

   *Landed 2026-12-06.* `Dependencies/Vulkan-Net/PROVENANCE.md` carries the provenance and the
   figures: 862 commands as function pointers, 1,295 structures with an `sType` default and the
   explicit parameterless constructor C# needs to run it, 0 marshalled delegates. One measured
   correction to the wording above: "the C# half already exists" is true of the raw names, which
   is what made the transliteration cheap, but understates the fork. Upstream emits NEITHER
   `sType` defaults NOR function pointers; Bulkan emits both. So the two generator changes are
   the fork, not a detail of it. Six platform gated structures keep a bare `sType` because
   upstream emits the structure without that platform's `VkStructureType` members; the backend
   does not touch them. The acceptance probe is still owed, and lands with `RHI.Vulkan`.
7. **2026-12-05. The math types are the engine's own.** All 3,833 lines of `Core/Math` are
   ported rather than aliased onto System.Numerics: exact control over layout and convention,
   byte-for-byte parity with Raptor's asset format, and no BCL behaviour to discover. The cost
   accepted is that SIMD has to be hand-written with `Vector128<T>` where it matters rather than
   arriving free with `Vector3`.
8. **2026-12-05. `StringView` becomes `ReadOnlySpan<char>`**, at 5,016 sites, and the
   allocation-avoiding `(..., String outText)` append pattern becomes `Span<char>` with
   `TryFormat` or an interpolated string handler, at the 677 `AppendF` sites. The frame path
   stays allocation free, which is the property those signatures existed for. Where a span
   cannot go (a field, an `async` method) the site takes a `string` instead.
9. **2026-12-05. Errors are a `Result` struct in Core**, not exceptions and not bare `Try`
   methods. It translates one to one from the Beef's 629 `Result<...>` sites, allocates nothing,
   and keeps failure in the signature. Beef's two shapes collapse into one: a bare
   `Result<void>` becomes a `Result` carrying `ErrorCode.Unknown`. `Try!` becomes an early
   return by hand at 64 sites, and C# will not warn on an ignored `Result`, which is work for
   the analyzer.
10. **2026-12-05. Projects and namespaces are `Diligent.<Module>`.** `Code/Foundation/
    Diligent.Core`, assembly and root namespace `Diligent.Core`, and a module is
    `Diligent.RHI.Vulkan` or `Diligent.Engine.Render`. Subfolder namespaces follow the Beef:
    `Diligent.Core` at the root, `Diligent.Core.IO` under `IO`.
11. **2026-12-05. Bind the native dependencies on demand**, in the module that needs each, with
   the linkage decision, `SDL3` and `Bulkan` settled up front because stage 0 and wave 4 cannot
   wait for them.
14. **2026-12-05. `Core/Memory` is dropped, not ported.** `RefControl`, `SharedObject`,
    `WeakRef` and `LeakProbe`, 255 lines, with their 178 lines of tests. The first three are a
    strong and weak reference counting pair whose whole job is lifetime, which is the collector's
    here, and whose weak half is `WeakReference<T>`: `TryGetTarget` is exactly `WeakRef.Lock`.
    Read in the tree before deciding: `SharedObject` has 9 users, and what their destruction frees
    is managed memory (`StaticMeshLife` is an EMPTY SharedObject, a lifetime token held only so a
    weak reference can ask whether its mesh is still there; `ResourceHandle`'s destructor deletes
    its product and its callback). `WeakRef<T>` has 4 real users, all of them asking that same
    question, and the only behaviour that changes is WHEN the answer turns false: at the next
    collection rather than at the last Release, which for a cache that evicts entries whose
    source is gone means evicting a little later. `LeakProbe` looks up LeakSanitizer's
    `__lsan_do_recoverable_leak_check` through dlsym; native leak checking belongs with the
    native dependencies and the sanitizer lanes, and the managed side's concern is the stage 0
    allocation tripwire, which is a different question.

    WHAT IS NOT FREE, and is the reason this is written down rather than assumed: dropping the
    count does not answer deterministic RELEASE. Where a type's destruction does something (a GPU
    resource, a native handle, a file), the type becomes `IDisposable` and an owner disposes it;
    `FileLogger` and `FileStream` are that already. And where such a thing has MANY owners, which
    is what reference counting was for, the answer is the handle pool `Containers` already
    carries (an id that outlives nothing) or a count on that one type. `Resource` and `RHI` are
    where that question comes due, in wave 3; this decision says only that Core will not be
    carrying a generic answer to it.
13. **2026-12-05. Cooperative cancelling is the framework's `CancellationToken`.** `Cancel.bf`
    (47 lines) is deleted rather than translated. It is the same design as
    `CancellationTokenSource` and `CancellationToken`, with two things it could not have: a token
    is a struct there, so there is nothing to reference count and nothing to keep alive past its
    source, and `CancellationToken.None` is the "nothing to cancel" the Beef spelled as a null
    token, which cannot be mistaken for a token nobody checked. It also hands straight to every
    framework API that takes one, which the engine's own would have needed an adapter for. 31
    sites in 8 files translate as `CancelToken.Requested(token)` to `token.IsCancellationRequested`.
    What stays in Core is `ErrorCode.Cancelled`, which is what cancelled work returns.
12. **2026-12-05. The SIMD compute types are dropped, not ported.** `Float4Simd`, `Vector2`,
    `Vector3`, `Vector4`, `Matrix4` and `SimdMathTests`, 562 lines. Verified in both trees: in
    Sedulous nothing outside those five files and their test names any of them, and in Raptor
    `Simd.cppm`, `SimdVector.cppm` and `SimdMatrix.cppm` are imported only by each other and by
    `Core.Tests/SimdMathTests.cpp`. They are an unused fast path, and in C# they would be a
    rewrite rather than a translation: the Beef ones are built on its language level `float4` and
    `ShuffleVector`, whose C# counterpart is `Vector128<float>` with `Vector128.Shuffle`, and the
    BCL's own `System.Numerics.Vector4` and `Matrix4x4` are already hardware accelerated, so a
    hand-written mirror would have to earn its place against them. When a profile names a hot
    loop, that loop gets `Vector128<T>` where the measurement says to, and the packed `Float*`
    types stay what everything stores. The `.bf` files stay in the tree until the port is
    otherwise done, so the decision is reversible by translating them then.
15. **2026-12-05. The user data directory is named "Diligent".**
    `SystemPaths.UserDataDirectoryName`, where the Beef said "Sedulous". It names the per-user
    folder holding saves, settings, caches and shader blobs, so a player sees it, and it was
    settled now because nothing has written a folder under either name yet. Open question 6 is
    closed.
16. **2026-12-05. `Core.Random` keeps its name.** It collides with `System.Random` only in a file
    that imports both namespaces and writes the bare name, and that is narrower than it looks:
    inside `Diligent.Core` and in anything under it, such as `Diligent.Core.Tests`, the enclosing
    namespace wins over a using and the engine's type is what `Random` means. The one test file
    that had the ambiguity turned out not to need the import at all. A module elsewhere that hits
    it writes `using Random = Diligent.Core.Random;`, which is one line at the one site rather
    than a name the whole engine carries to avoid a papercut.

17. **2026-12-05. One shared library per dependency.** The editor runs on CoreCLR, which loads
    native code and cannot link it, so each of the 17 archive-only bindings becomes its own
    `.dll`/`.so` named after the dependency, which is what a `[LibraryImport]` names. The user
    chose this over one aggregate native library and over giving up CoreCLR for the editor: a
    library per binding is the .NET norm, and each can be replaced or versioned on its own.

    HOW: each wrapper's CMake takes `DILIGENT_LIBRARY_TYPE`, `STATIC` by default, so the Beef
    build, the archives in every `dist/`, the NativeAOT player, wasm and Android are all
    unchanged. `Dependencies/build-shared.sh` and `build-shared.ps1` pass `SHARED` over one table
    naming each dependency, its CMake directory, its target and the file that comes out; that
    table is also the manifest the C# bindings agree with, so the set of native libraries is
    written down once.

    NOT `BUILD_SHARED_LIBS`, which reaches into a vendored subproject as well: an upstream built
    shared would give a dependency several libraries where it should have one. Where a binding
    wraps several archives, AngelScript over upstream angelscript, `msdfgen-c` over
    `msdfgen-core`, `recastnavigation-c` over five, the wrapper is the one shared library and the
    upstream goes inside it statically, which is what `joltc` already does with Jolt.
    `recastnavigation-c` needed no edit: it already had a combined target and the export defines
    behind its own options.

    Windows exports come from `WINDOWS_EXPORT_ALL_SYMBOLS`, since these are C APIs with no `.def`
    file and nothing in the sources is marked for export. It is set unconditionally because it
    does nothing to a static build.

18. **2026-12-05. SDL3 is bound by generating from the headers, not by a package.** The user's
    call, and the one PortPlan deferred to stage 0 so that it could be taken against a measured
    alternative rather than on taste.

    WHAT WAS MEASURED. `Silk.NET.SDL` is out: the published 2.x line binds SDL **2**, and the
    SDL3 bindings are in the 3.0 rewrite, which is still in preview. `SDL3-CS` 3.4.20 measured
    well: zlib licensed like SDL itself, generated rather than hand written, version matched to
    the vendored 3.4.0, managed assembly separate from its native packages, and every one of the
    81 distinct SDL functions the Beef's `Sedulous.Shell.SDL3` actually calls is in it, which is
    the check PortPlan asks for instead of taking advertised coverage. A probe published to a
    NativeAOT binary drove this repository's own vendored `SDL3.dll` with all 16 checks holding,
    headless on the dummy driver.

    WHY IT WAS STILL NOT TAKEN. It drops the `SDL_` prefix from everything, so the Beef's
    `SDL_Init(.SDL_INIT_VIDEO)` would become `SDL.Init(SDL.InitFlags.Video)` and the module that
    consumes
    it would stop reading as a translation of the Beef it came from, against the rule the whole
    port is held to. And the engine's window, input and audio entry points would be one
    maintainer's package to version, where generating keeps a bump mechanical and the binding
    ours.

    WHAT IT COST. 1,067 lines of `generate.py` for 42,316 lines of generated C#, against the
    Beef's 47,969 hand written. The generator's docstring is the construct-by-construct table,
    the same shape `wgpu-Beef/generate.py` and `cimgui-Beef/generate_bindings.py` already have in
    this tree, which is what PortPlan means by retargeting a generator being an edit to the
    right-hand column.

    WHAT THE ORACLE WAS. `SDL3-Beef/src` is a hand written binding of these same headers, so the
    generator's `--audit` compares what it declares against what the Beef declares. That is what
    found `const char *SDLCALL SDL_GetHint(...)`, where SDL writes the star against the calling
    convention with no space and the obvious regex misses the function entirely. The compiler
    found the rest, and the tests found what compiles and is still wrong: `SDL_WindowFlags` had
    come out 32 bits wide, because the alias chain had followed `Uint64` through the
    `typedef unsigned int Uint64` that SDL declares for a compiler without `stdint.h`, which
    would have truncated every window flag above bit 31; and `SDL_Rect` had lost its `x`, because
    `int x, y;` declares two fields and the generator was reading one.

19. **2026-12-06. A module whose primary type shares its name takes a renamed namespace.** C#
    forbids a type sharing its namespace's leaf when the consumer lives under the same root: with
    a namespace `Diligent.Image`, the simple name `Image` written inside `Diligent.Fonts`
    resolves to that NAMESPACE, because `Diligent` has a member of that name, and the `using`
    never gets a look in. The error is CS0118, "Image is a namespace but is used like a type".
    Beef has no such rule, which is why `Sedulous.Image.Image` was fine.

    All three escapes were tried and none works. A `global using Image = Diligent.Image.Image;`
    loses, because a global alias lives in the global namespace, below `Diligent`. A per-file
    `using Image = ...` loses too, because with a file scoped namespace the alias sits in the
    compilation unit rather than in the namespace declaration, so it is reached after `Diligent`
    as well. Only a renamed namespace compiles, and qualifying at the use site is the
    alternative: 1,676 bare uses across 513 files, `Scene` alone being 1,057 of them.

    So the NAMESPACE is renamed and every type keeps the name the Beef gave it, which leaves all
    1,676 use sites reading as they do in the Beef. The segment is retired engine wide rather
    than on the one module: `Diligent.Image` must not exist as a namespace AT ALL, or `Diligent`
    has a member named `Image` again and the collision comes straight back through
    `Image.DDS`, `Image.IO`, `Image.Resource` or `Image.Pipeline`. 63 namespaces carry one of
    these segments, the editor's `Editor.Image` and the engine collection's `Engine.Scene` among
    them, and each is renamed by substituting the segment. The project folder and the assembly
    follow the namespace; the module keeps its Beef name in the wave rows above, so a row still
    maps one to one onto a Beef module.

    | Beef segment | the type that collides | C# segment |
    |---|---|---|
    | `Image` | `Image` | `Imaging` |
    | `Scene` | `Scene` | `Scenes` | (applied 2026-12-07, Core's two component attributes included)
    | `Model` | `Model` | `Models` | (applied 2026-12-07, before `Model.IO` could bring the collision back)
    | `Settings` | `Settings` | `Configuration` |
    | `Heightfield` | `Heightfield` | `Heightfields` |
    | `RenderGraph` | `RenderGraph` | `RenderGraphs` |
    | `Profiler` | `Profiler` | `Profiling` |
    | `Sequence` | `Sequence` | `Sequencing` |
    | `Inspector` | `Inspector` | `Inspection` |
    | `Texture` | `Texture` | `Textures` | (applied 2026-12-07, met while porting `Model.Resource`)

    The same rule covers the incidental cases as the port meets them, and this table grows a row
    when it does. The survey already names three: a type `Resource` in `Mcp` against the
    namespace `Diligent.Resource`, a type `Run` in the editor's play tools against
    `Diligent.Run`, and a type `Pipeline` in `Render` against `Render.Pipeline`. Each is the
    same collision seen from a different direction, and each is answered by renaming the
    namespace rather than the type.

    `Texture` is the first the port met rather than surveyed, and it is worth recording how: the
    type lives in `Texture.Resource`, not in `Texture`, so nothing inside its own module ever hit
    it. It fired the moment `Model.Resource` wrote the bare name `Texture` from a module away,
    which is exactly the shape the decision describes.

20. **2026-12-06. DXC is bound by hand, as source generated COM, and only where the engine
    reaches.** dxcapi.h is a COM header: nine interfaces of function pointers, not the flat
    export list a generator reads, so nothing generates one and SDL3's answer does not apply
    here. The binding is `Dependencies/Dxc-Net`, 7 files, written against the Beef binding's own
    structs, which carry every IID and every vtable in order. dxcapi.h itself is not vendored,
    only the built libraries.

    `[GeneratedComInterface]` for the interfaces the engine calls and `[GeneratedComClass]` for
    the one it implements. The Beef laid both sides out by hand, and for its include handler
    that meant writing the vtable itself: three IUnknown slots and a `LoadSource`, static
    functions taking the instance back as their first argument, and a reference count it
    maintained. Here the attributes are the whole of it, the runtime owns the counting and the
    `QueryInterface`, and it is the interop NativeAOT supports, which open question 6 needs
    anyway. Measured before any of it was written: a probe compiled a shader through a managed
    include handler and read the SPIR-V back.

    Nine interfaces are bound, each COMPLETE, the rest of the header not at all. Complete
    because a COM interface is a vtable: a method left out of the middle does not fail to
    compile, it moves every method after it up a slot and the wrong function is called.
    `IDxcUtils` is the case that settles it, since the engine wants
    `CreateDefaultIncludeHandler`, the seventh of thirteen. Not the rest, because the linker,
    the validator, the optimizer, the container builder, reflection and the PDB utilities are
    vtables that would have to be RIGHT rather than declarations that have to compile, and
    nothing asks for them: the Beef declared 25 interfaces and the engine called 9.

21. **2026-12-07. One backend deep before three backends wide: Foundation, Engine and Pipeline
    on Vulkan, THEN DX12 and WebGPU, then the editor.** The user's call, and it settles what the
    earlier notes left ambiguous. `RHI.DX12` and `RHI.WebGPU` are DEFERRED, not declined: the
    engine goes vertical on one backend so that the abstraction is proven by something that
    actually runs, and the other two arrive together once the three collections below the editor
    are closed. `Win32-Beef` and `wgpu-Beef` come in with their backend and not before.

    What this changes in practice: a flat "not ported" against either backend in this document
    is wrong, and the places that said it have been corrected to say deferred. Anything the port
    skips BECAUSE one of them is missing is a GAP with a date to come back, not a decision, and
    `RHI.Capture.Tests`' Vulkan-only probe and `GraphicsDevice`'s unenforced web frame clamp are
    both already written that way. `VG.Backend.Tests` is the same shape: the Beef selects
    between DX12 and WebGPU in it, so it waits for a backend it can probe rather than for a
    decision.

    `Dependencies/Dxc-Net.Tests`, 15 cases against the vendored dxcompiler, is what makes that
    more than an assertion, and each case reaches the LAST method of the interface it uses,
    because the last one is where a shifted slot shows. Three things it measured that the
    header does not say are in `Dxc-Net/PROVENANCE.md`: `DXC_OUT_OBJECT` is 1 and
    `DXC_OUT_ERRORS` is 2 and getting them backwards is silent, a text blob comes back one byte
    longer than its text with a null in it, and a compile that REJECTS a shader returns `S_OK`
    with the rejection in the result's status.

22. **2026-12-08. The Win32 binding is generated by CsWin32 and vendored, declarations only.**
    The user's call, taken ahead of the DX12 backend so that the backend port is a port.

    WHAT WAS MEASURED. `Win32-Beef` is 54,810 lines in 32 files, generated by `Win32Gen-Beef2`
    from the Win32 metadata, and `Sedulous.RHI.DX12` is the ONLY module in the tree that
    depends on it (windowing goes through SDL3). It names 429 symbols. `Microsoft.Windows.CsWin32`
    reads the SAME metadata, which is the whole argument for it: the generated names and shapes
    line up with the Beef's, so the backend transliterates. 137 curated symbols come out as 427
    files and 74,564 lines, warning free.

    WHY NOT A LIBRARY. Vortice.Windows and Silk.NET.Direct3D12 are prettified, which is the
    same objection decision 18 made to `SDL3-CS` dropping the `SDL_` prefix: the module would
    stop reading as a translation of the Beef it came from. Worse here than there, because
    DX12 has NO tests of its own in the Beef, and a rewrite of an untested backend is how
    silent breakage gets in.

    WHY NOT A PACKAGE REFERENCE ON THE BACKEND, which is how CsWin32 is meant to be used. The
    same reason as every other binding here: the version is ours, a bump is a commit in this
    repository, the committed output is what review can read, and the engine's own build never
    runs a code generator. `EmitCompilerGeneratedFiles` is what makes that possible, and the
    emitted files were checked to compile with the package nowhere in sight before this was
    taken.

    THE LICENCE, which is why this says "declarations only". CsWin32 is MIT, but the metadata
    it reads ships under the Windows SDK licence, and the doc comments it writes into the output
    come from `Microsoft.Windows.SDK.Win32Docs` and ARE the Microsoft documentation: 26,150
    lines of it, 8,764 links to learn.microsoft.com. Clearing the `ProjectionDocs` item drops
    all of it and leaves 74,564 lines of names, signatures, field offsets and vtable order. The
    SDK licence text is vendored beside the binding and carried in THIRD-PARTY-NOTICES.txt,
    neither of which `Win32-Beef` ever did.

    NO EXCEPTIONS, decided 2026-12-08 after the binding landed. The user's call. CsWin32
    emits a COM method that throws on failure, and the Beef backend tests FAILED(hr) at 48
    sites while leaving ~550 other calls unchecked, so exceptions are not the error model
    this backend is written in anywhere. Wrappers for the 26 checked methods were spiked and
    proved (E_NOINTERFACE came back rather than being raised) and then DROPPED: they would
    have left the other calls throwing and every call site carrying a suffix. Instead the
    generation rewrites the emitted files, so a method returns its HRESULT under its OWN
    name and the backend transliterates. 585 rewritten; the 614 convenience overloads that
    return a value keep throwing, and the backend does not call them. The cost is that an
    ignored return is now silent where a throw was loud, which is what the Beef did too.

    WHAT THE ORACLE WAS. `Win32-Beef` is a second binding of the same metadata, so `generate.py
    --audit` checks every symbol the Beef backend names against what this one declares, as
    SDL3-Net's audit does. It found four: `D3D12SerializeRootSignature`, missing from the curated
    list; and three that are not in the metadata at all but in `Win32-Beef/src/Support.bf`,
    a HAND WRITTEN file beside the generated output that this binding had to grow a counterpart
    to. The audit cannot check LAYOUT, both bindings reading the same metadata, so 13 cases
    drive the real Direct3D 12 on the WARP software adapter instead.

23. **2026-12-08. The wgpu binding is the Beef's own generator, retargeted to C#.**
    The user's call, taken with decision 22 and ahead of the WebGPU backend.

    WHAT IT COST. `wgpu-Beef/generate.py` is 456 lines parsing the vendored v29.0.1.1
    headers; the C# generator is that file with the emitters and the type map replaced, the
    parsing untouched. This is what PortPlan means by retargeting a generator being an edit
    to the right-hand column, and it is the fourth generated binding after SDL3, joltc and
    ufbx.

    WHY NOT A COMMUNITY BINDING. The same objection as decisions 18 and 22, and a sharper one
    here: the header's INIT macros are the only record of which fields default to a SENTINEL
    rather than to zero, and a binding that drops them hands wgpu a valid-looking request that
    means something else. Generating from the headers keeps them.

    THE HAZARD IT INHERITS, which is decision 6's. Beef ran a struct's field initialisers
    however the struct was obtained; C# runs them for `new` and not for `default`. 46
    structures carry one, and `wgpu-Net.Tests` sweeps every one rather than trusting it, which
    is the same acceptance test the Vulkan fork has over its 1,303.

    WHAT THE ORACLE FOUND, and this is why the audit is not optional. Reading one header at a
    time left `WGPUInstance` unknown while emitting `wgpu.cs`, and an unknown name maps to
    itself: every `wgpu.h` entry point took the empty handle struct BY VALUE, one byte where
    an address belongs. It compiled, the struct being a real type. `webgpu.h` is the prelude
    for `wgpu.h` now. The audit also reported two FALSE absences, both its own patterns being
    too narrow for a return type holding spaces and for a flag written as a shift.

24. **2026-12-08. The DX12 suites are written against the WebGPU suites, not translated
    from the Vulkan ones.** Mine, the Beef having left nothing to copy: `Sedulous.RHI.DX12` is
    the one module in the whole port with NO test project beside it, so there is no parity to
    measure and the only question was what to write instead.

    WHY THE WEBGPU SUITES. They were written against this same RHI contract by this same port,
    one layer earlier, and they are the newest reading of what a backend owes: a cube draw read
    back pixel for pixel, a persistent map, a far plane draw into two targets, a scissor past
    the target's edge. Each is a claim about the RHI rather than about wgpu, so each has a DX12
    counterpart worth asserting. The Vulkan suites are the older sibling and are 81 cases over
    a wider surface, much of it Vulkan's own.

    WHAT THIS DOES NOT CLAIM. These cases are not parity with anything, and the ledger must
    never report them as such: a count beside this module is a count of what was written, not
    of what was matched. That is the opposite of every other row, which is why it is a decision
    rather than a note.

    WHAT IT COSTS. A gap in these suites is a gap nothing else will catch, where elsewhere the
    Beef's own cases are a second opinion. The answer is the same one `ConversionTests` takes
    everywhere: sweep an enumeration rather than name a few values, and assert what the
    production file's own comments claim, so a comment and its code cannot drift apart
    silently.

25. **2026-12-08. The browser target is MONO WASM, not NativeAOT-LLVM, and the spike proved
    the two mechanisms it stands on.** `Samples.WebTriangle` needs no Engine layer at all: its
    dependencies are `Core`, `RHI`, `RHI.WebGPU`, `Shell` and `Shell.Web`, five of which are
    already ported, so `Shell.Web` (1,230 code lines, no tests) is the only missing piece and
    the sample is 239 lines. What was NOT obvious is which compiler could build it.

    NATIVEAOT-LLVM CANNOT, and this is measured rather than read: the `dotnet-experimental`
    feed carries 294 versions of `Microsoft.DotNet.ILCompiler.LLVM` across majors 6, 7, 8, 9
    and 10 only, the newest being `10.0.0-alpha.1.24531.4`. There is no 11.x, and this tree is
    `net11.0` on SDK `11.0.100`. Community reports put official browser NativeAOT in .NET 12.

    SO THE TARGET IS THE MONO FLAVOUR, through the `wasm-tools` workload, and a throwaway
    spike answered the two questions that decide whether the port can run at all rather than
    merely compile. Both were answered by EXECUTION under node, not by a successful build.
    - REVERSE P/INVOKE WORKS. Native C called a managed `[UnmanagedCallersOnly]` static
      through a wasm function pointer and received the argument intact; and emscripten's own
      `emscripten_set_main_loop_arg` drove a managed callback three times with its `userData`
      intact, `emscripten_cancel_main_loop` stopping it. That is the mechanism Shell.Web's
      frame loop needs and the shape all nine of the WebGPU backend's callbacks use
      (`OnAdapterRequested`, `OnDeviceRequested`, `OnDeviceLost`, `OnMapped`,
      `OnUncapturedError`, `OnWorkDone`, `OnDrained`, `OnSignalled`, `OnTextureConsumed`).
    - EMDAWNWEBGPU LINKS. `wgpuCreateInstance` resolved through the port and returned a non
      null handle. The A/B is what makes this worth anything: with the port absent the link
      failed with `undefined symbol: wgpuCreateInstance`, and with it present the same managed
      code links and runs.

    WHAT IS STILL UNPROVEN, and it is the larger risk of the two left: the DOM event
    registrations (`emscripten_set_keydown_callback_on_thread` and the thirteen others
    Shell.Web uses) answered `EMSCRIPTEN_RESULT_UNKNOWN_TARGET` under node, which has no
    `window`. That is an artefact of the host rather than a marshalling failure, and the same
    `em_callback` machinery is proven by the main loop, but it wants a browser to confirm. And
    ASYNCIFY is untouched: the Beef build carries `-s ASYNCIFY` with a 1 MB asyncify stack
    because the engine blocks on WebGPU's async requests, and whether that survives over Mono's
    runtime and GC is the open question.

    THE BUILD RECIPE, every line of it found the hard way and none of it guessable:
    - `UseMonoRuntime=true` is REQUIRED. .NET 11's browser-wasm defaults to a CoreCLR flavour
      whose runtime pack ships no `native/src`, so emscripten cannot relink it and neither a
      C shim nor a port can join the module. The Mono pack is `11.0.1` on nuget.org.
    - `WasmBuildNative=true`, and a `NativeFileReference` per C file.
    - `EmccExtraCFlags` and `EmccExtraLDFlags` are PROPERTIES, not items. Declared as items
      they are silently dropped, the port never loads, and the only symptom is an undefined
      symbol that looks like the port being unavailable.
    - `WasmCachePath` must point somewhere WRITABLE. The SDK's emscripten cache lives under
      `Program Files`, and a port fetch writes to `cache/ports`, so the default fails with
      `PermissionError: [WinError 5]`. Setting `EM_CACHE` does not help, because the targets
      set `EM_CACHE` from `WasmCachePath` and override it.
    - Build with `-m:1` the first time, or parallel emcc processes race on the cold cache and
      fail with `[WinError 32]`.
    - The project must use the `Microsoft.NET.Sdk.WebAssembly` SDK (what `dotnet new
      wasmbrowser` gives). A hand rolled csproj with a RID produces no boot manifest, and the
      runtime refuses to start with "Expect to have one dotnetwasm asset in resources".
    - The static web asset pipeline CACHES the fingerprinted assembly: a changed Program.cs
      can publish a stale `.wasm`. Delete `obj` and `bin` when the output must be trusted,
      which is how a spike result nearly got read off code that was never built.
    - To run the bundle under node rather than a browser, node needs
      `--experimental-wasm-exnref`: the module is built with `-wasm-use-legacy-eh=0`, so it
      uses the new exception handling proposal.

26. **2026-12-08. Render.Tests is serialised, because its shared collection covered a third of
    what needed it.** Found by the battery rather than by reading: one run in six failed
    `FrameBytesTests.AFramePublishesTheBytesItWroteForTheGpuWhileTheProfilerRecords` with
    "Expected: 0, Actual: -1", and the same case passed five times out of five alone. The -1 is
    that suite's own Counter helper reporting a counter ABSENT rather than zero, so
    `profiler.LatestFrame` had handed back a frame belonging to another class's renderer.

    THE EXISTING GUARD WAS RIGHT AND TOO SMALL. `SharedGlobals` was built for exactly this, and
    its comment says why: the profiler is process wide and a frame's record takes the LAST value
    set for a counter. Five classes joined it. But FIFTEEN classes in the suite construct a
    `MeshRenderer` or a `RenderFrame`, so ten could still render beside an armed profiler.

    Serialising the assembly is the fix rather than adding ten more `[Collection]` attributes:
    that would serialise almost the whole suite anyway and would be one more thing to remember
    the next time a class renders a frame. `RHI.DX12.Tests` and `Render.Backend.Tests` already
    carry the same line. Verified over eight consecutive runs, still two seconds.

    WHAT THIS SAYS ABOUT THE EARLIER BATTERIES: the single unidentified failure in the first
    battery of 2026-12-08, the one whose line a `tail` cut off and which did not reproduce on the
    rerun, was almost certainly this. An intermittent that clears on a rerun is the kind a clean
    battery hides, which is why it is recorded rather than only fixed.

27. **2026-12-10. `Engine.Behavior` stays out for now, the user's call.** SUPERSEDED THE SAME
    DAY by decision 29, which puts it back in scope, native only. Kept for the measurements.
    The original call: The module and its
    suite are held: 16 files and 2,690 code lines, 16 files and 2,673 test lines, left on disk as
    decision 12's SIMD files are, so the hold is reversible and the row is simply not taken.

    WHAT IT COSTS, measured rather than assumed. Sixteen projects name
    `Sedulous.Engine.Behavior`. Four of them are in the scope that now runs up to the editor, and
    each lands with its behavior facing seam left out, the way the no-scripting decision leaves
    its attribute sites out: `Engine.Composition` (2 references in 1 file), `Engine.DefaultApp`
    (7 in 1), `Engine.Run` (32 in 1) and `Engine.Integration.Tests` (38 in 3). The types they
    reach for are `Behavior`, `BehaviorFault`, `BehaviorSystem`, `BehaviorRunHost`,
    `BehaviorClass`, `BehaviorSubsystem`, `BehaviorRunning` and `BehaviorProperty`. A file whose
    behavior half is held keeps a trimmed `.bf` beside its translation, as `CodePage.bf` does for
    the script half of the GUI sandbox's code page.

    The other twelve are in later phases and cost nothing now: `Editor.Mcp`, `Editor.Play`,
    `Editor.Scene` and its tests, `Engine.GameScript.Tests`, `Engine.Script.Facades`,
    `Integration.Composition`, `Integration.Plugins` and the Dialogue plugin's engine half.

    SO THE RUN UP TO THE EDITOR IS 83,004 LINES in 640 files rather than 88,367 in 672.

28. **2026-12-10. The order of the rest, the user's call: everything up to the editor, then the
    editor, then the plugins, and the samples last.** The upstream integration pass waits until
    the run up to the editor is done rather than being taken when convenient.

    THE ORDER, with what is left in each block measured on disk and the scripting satellites and
    `Engine.Behavior` (decision 27) excluded:

    | # | block | lines | files |
    |---|---|---|---|
    | 1 | `Engine`, less `Engine.Behavior` (decision 30), wave 12 first, then the rest | 52,506 | 348 |
    | 2 | `Pipeline`: the cook spine, the per-asset pipelines, `ModelImporter`, `Registration`, and wave 13's two rows, which needed `Engine` anyway | 28,304 | 277 |
    | 3 | the content migration (open question 5), once `Registration` cooks | - | - |
    | 4 | `Tools` | 1,607 | 8 |
    | 5 | the upstream integration pass, eligible from here | - | - |
    | 6 | `Editor` | 149,014 | 690 |
    | 7 | `Plugins`: Terrain 23,958, Particles 10,676, Navigation 6,730, Dialogue 7,902 | 49,266 | 335 |
    | 8 | `Integration`, which crosses the collections and so follows what it checks | 7,777 | 31 |
    | 9 | `Samples` | 12,779 | 60 |

    `Integration` is not the user's word but follows from the blocks: `Integration.Mcp` (4,916)
    needs the editor's MCP host, `Integration.Plugins` (2,755) needs the plugin packages, and
    `Integration.Composition` (106) is held with `Engine.Behavior`, so the collection lands after
    the plugins and before the samples. SAY SO rather than assume it if the user's order meant
    otherwise.

    `Foundation`'s remaining 587 lines are decision 12's five SIMD files and two test files, so
    the foundation is closed but for that hold and is not a block of its own.

29. **2026-12-10. `Engine.Behavior` IS in scope, native only, no scripting, the user's call,
    superseding decision 27 the same day.** SUPERSEDED IN TURN by decision 30, once the measuring
    below showed what the suite stands on. Kept because decision 30 rests on those measurements.
    The call it recorded: Native behaviours are a game writing its logic in the
    engine's own language; the script half of the module is not ported.

    WHAT COMES IN. Twelve of the module's sixteen files, 2,171 of its 2,690 lines. Out: 519 lines
    in `ScriptBehaviorClasses` (359), `ScriptProperties` (63), `ScriptPayloads` (58) and
    `PendingScriptMessage` (39). The seam is NOT at file boundaries, so the rest is ported with
    its script paths excised, as the no-scripting decision excises its attribute sites:
    `BehaviorSystem` carries 80 script references in 849 lines, `BehaviorRunHost` 33 in 148,
    `NativeBehaviors` 19 in 453, `BehaviorSubsystem` 15 in 163.

    THE NATIVE PATH IS EXPRESSED IN THE SCRIPT OBJECT MODEL, which is why this is not a simple
    subtraction. A native behaviour answers the system through the same interface a script backend
    would: `Invoke(name, Span<ScriptValue>, ref ScriptValue)`, `GetProperty` and `SetProperty`
    over `ScriptValue`, and `ToNative`/`FromNative` marshalling to typed slots.
    `NativeBehaviors.bf`'s own comment is that this works "with no runtime". So the VALUE AND
    OBJECT CONTRACT comes with the module, and only that: `ScriptValue` (256 lines),
    `ScriptValueKind` (41) and `NativeBehaviorTypes` (105) from `Sedulous.Script`, 402 lines, plus
    `BehaviorClass` from `Script.Resource` (39 use sites). No runtime, no backend, no binding.
    `IScriptDebugger` (61 lines, 5 use sites) is ported as an interface or the debug hook is cut.

    WEAK REFERENCES COME BACK AS THE BCL'S. The no-scripting decision removed `ScriptWeakTable`,
    `ScriptWeak` and the rest of that Core surface; a native behaviour holds its scene and entity
    through `ScriptWeakRef` (2 sites) and `Scene.TakeScriptWeak`. C# has `WeakReference<T>`, which
    is what that table existed to provide, so the port uses it rather than restoring the table.

    THE TEST HALF IS A PROBLEM, STATED HERE RATHER THAN SOLVED. The Beef's suite is sixteen files
    and 2,673 lines, and it is written against the SCRIPT path: its fixture `ScriptPlayScene`
    (223 lines) calls `AngelScriptBackend.Register()` and `EnsureRuntime`, and every suite but one
    goes through it. `BehaviorLifecycleTests` alone is 648 lines with 88 script references.
    `NativeBehaviorTests` (152 lines) is the only one shaped natively. So of 2,673 test lines, 152
    translate as they stand, 799 are script suites that are out with the scripting decision, and
    1,722 are cases about native behaviour reached only through an AngelScript fixture. Porting
    the null backend does not help: `NullScriptRuntime` binds a surface and writes it out as text,
    it does not make classes. The standing rule is that test cases are ported from the Beef and
    never invented, and this is the first row where that rule and the scope collide. AWAITING THE
    USER'S CALL; decision 24 is the precedent for writing a suite rather than translating one.

30. **2026-12-10. `Engine.Behavior` is EXCLUDED, the user's call, superseding decision 29 the
    same day.** The reason is the test half decision 29 measured: the Beef's suite stands on the
    AngelScript backend, which is out of scope, so a native-only port of the module could not land
    with ported tests. This port does not land code ahead of its tests and does not invent cases,
    so excluding the module keeps both rules rather than bending one.

    WHAT IT COSTS, unchanged from 27: 16 files and 2,690 code lines, 16 files and 2,673 test
    lines, left on disk so the hold is reversible. The four in-scope modules that reach into it
    land without that seam, each keeping a trimmed `.bf` where a file's behaviour half is held:
    `Engine.Run` (32 references in 1 file), `Engine.Integration.Tests` (38 in 3),
    `Engine.DefaultApp` (7 in 1) and `Engine.Composition` (2 in 1). The twelve other dependents
    are out of scope already or in later phases. The run up to the editor is 83,004 lines in 640
    files.

    WHAT WOULD REOPEN IT: a scripting backend in the port, since the suite's fixture needs one to
    make classes, or a ruling that the behaviour suite may be WRITTEN rather than translated, as
    decision 24 allowed for the DX12 suites where no Beef suite existed. Neither is on the table
    now, and this entry exists so the question is not re-derived from scratch later.

31. **2026-12-10. `Engine` before `Pipeline`, the user's call, amending decision 28.** Checked
    before accepting it: NOTHING in `Engine` depends on an unported pipeline module. The only
    pipeline-looking dependency in all of `Code/Engine` is `Engine.Render`'s on
    `Materials.PipelineCache`, which is a Foundation module and is already ported. So the swap is
    dependency clean.

    TWO CONSEQUENCES, both improvements. Wave 13's `Scene.Pipeline` and `Render.Pipeline` depend
    on `Engine.Render`, `Engine.Animation` and `Engine.Physics`, which is why they sat last in the
    wave order; with `Engine` first they are no longer blocked and join the pipeline block. And
    wave 12 exists to unblock them (decision 4), so the collection that decision closed now lands
    in one run rather than across two blocks.

    WHAT IT COSTS: NOTHING, which was measured on 2026-12-11 after the decision and corrects
    what this entry first said. It claimed that an `Engine` suite reading a payload the Beef wrote
    would re-stamp a copy as `Runtime.Tests`, `GUI.Fuzz.Tests` and the sandbox do, and bounded that
    at eleven test files. Checked instead of assumed: NOT ONE test file under `Code/Engine` reads
    shipped content (nothing names `Data/` or `SampleProjects`). Every Engine suite builds its own
    stack per fixture, a scratch `NativeFileSystem` mount with a `ContentDatabase` and a
    `ResourceManager` over it, and writes its payloads with the CURRENT serializer, so they carry
    this build's type ids already. `Engine.Render.Tests` is the pattern: its `CookStatic` is
    `instance.WriteObject(source)` over a `StaticMeshSource` built in memory, and its sixteen
    dependencies include `RHI.Null` and no pipeline at all.

    NOR DOES ANY ENGINE MODULE NEED A PIPELINE. The only `Pipeline` string in all of `Code/Engine`
    is `Engine.Render`'s dependency on `Materials.PipelineCache`, which is a Foundation module and
    was ported in wave 6. So the content migration is free to stay behind `Engine`, and the eleven
    files the first version of this entry pointed at were counted by a grep that matched the word
    `Cooked` in a comment and `Data/` inside unrelated paths.

32. **2026-12-11. A scene's settings BLOCK is a class, not a struct.** The Beef held the
    environment and post process blocks as structs and handed out `&mEnvironment`, which is what
    an inspector wrote a field through and what `Effective` answered with (the scene's own block,
    or its profile's). The C# settings seam is `object? Settings`, settled when `Scenes` landed:
    a struct there would box, and a write would land in the box and be dropped. So the blocks are
    classes, `Effective` answers the object, and copying one is `CopyTo`, which is what assigning
    the Beef's struct did. `RenderQualitySettings` was already a class in the Beef, with a
    `CopyTo` of its own, so the three now read alike.

    The precedent is not new: the scene port's own fixture and `Sequencing`'s settings track
    fixture both made this call for the same reason. This entry is where it becomes the rule for
    every settings block the port meets, `Engine.Animation`'s and `Engine.Physics`' included.

33. **2026-12-11. A component's BORROWED array is `ReadOnlyMemory<T>`, and a list it mutates
    keeps a version gated array beside it.** The Beef's render components held `Float4x4*` pose
    pools and handed the renderer `list.Ptr` for the material cache, the composed transforms, the
    tints, the pose indices and the clips. The renderer's own data already took the port's
    decision here: every borrowed array on `MeshRenderData` and `MultiMeshRenderData` is a
    `ReadOnlyMemory<T>`, because a C# struct cannot hold a `Span` and a `List` cannot produce one
    without copying.

    So, in the components: a cache the extract rebuilds anyway IS an array (the material cache,
    the composed world transforms and linear tints, the draw lists), remade only when its length
    changes, which costs nothing in the steady state; the two AUTHORED lists the renderer borrows
    directly (the pose indices and the instance clips) are arrays too, serialized through a
    scratch list so the stored shape is the Beef's; and the one list that must stay a list,
    because its mutators add and remove (the material property overrides), keeps an array beside
    it rebuilt when `MaterialOverrideVersion` moves, which every mutator bumps. Nothing in the
    hot path allocates per frame, which is what the Beef's pointers bought.
34. **2026-12-11. `Engine.Behavior` comes back as a GREENFIELD, native only module, with a
    WRITTEN suite, the user's call, superseding decision 30.** The reason is the samples: a game's
    logic has nowhere to live without it, and delaying it would have landed `Engine.Run`,
    `Engine.Composition` and `Engine.DefaultApp` with a held seam each and reopened all three
    later.

    WHAT THE USER GRANTED, which no other row has: the suite may be WRITTEN rather than translated.
    Decision 24 is the precedent (the DX12 suites, where no Beef suite existed), and the reason is
    decision 29's measurement: of 2,673 Beef test lines, 152 are natively shaped and the rest reach
    native behaviour through an AngelScript fixture. `NativeBehaviorTests` is the seed the
    lifecycle cases grew from, and every other case is the port's own. The rule that still holds is
    the one that matters: no code landed ahead of its tests.

    THE SPLIT IS FORCED, not chosen. The hot reload spike (stage 0) measured that
    `LoadFromAssemblyPath` is `[RequiresUnreferencedCode]` and throws `PlatformNotSupportedException`
    under NativeAOT, which under this engine's warnings-as-errors cannot sit in an assembly the
    player links. So the CONTRACT is Foundation (`Diligent.Behavior`), which the player, the editor
    and the game's own assembly all reference, and the LOADER belongs to an editor side assembly
    that does not exist yet. The class asset is `Diligent.Behavior.Resource`, by the port's own
    `Diligent.X` / `Diligent.X.Resource` convention, so the cook and the editor read a class
    without the engine's behaviour system.

    THE THREE DESIGN CALLS, each because the host language is the script language:

    - A hook is an OVERRIDE, not a named handler. The Beef dispatched through the script object
      model because a script backend and a native class had to answer the same calls.
    - What a behaviour listens for is DECLARED, not harvested. The Beef's cook read the source for
      `on<Name>` handlers and the engine gated delivery on that list; the native path matched
      method names by reflection, which the player cannot do at all. A subscription gives the same
      gate by construction and costs a game nothing it was not writing anyway.
    - A tunable is DECLARED too, with a getter and a setter, for the same reason: the inspector,
      the authored overrides and the replication all read one list and none of them reflects.
      `[BehaviorProperty]` as generated sugar can come later without changing the contract.

    WHAT IS STILL OWED (Layer B, with the tooling block): the cook that produces a class asset from
    a game's project, `dotnet build` over that project with its errors reported at their source
    line, and the editor's collectible context so a rebuild reloads. Raptor's own C# plugin is the
    worked precedent for all three, and the player's half is static linking, which the
    `PluginRegistry` pattern already does.

    WHY `HoldoutAS` STILL DOES NOT JOIN, which this decision does not change: it was written to
    find out whether C# gameplay lagged, and the lag turned out to be the GUI restyling after every
    click, fixed upstream. The fix arrives with the upstream pass, and the sample does not need to
    be ported to carry its answer. Every other sample game is in scope.

35. **2026-12-11. The FACADES go, except where one binds context or owns state, the user's
    call.** A facade existed to present a stable SCRIPTABLE surface: `[ServiceFacade("Audio")]`
    with every member `[Scriptable]`. With the scripting gone that reason is gone, so each one has
    to justify itself on other grounds, and the test applied is whether it OWNS STATE, BINDS
    CONTEXT, or NARROWS a surface a game should not have whole. Pure forwarding does not survive
    it.

    WHAT WENT. `SavesFacade` forwarded `Global()` and `OpenSlot(name)` to `RunSaves`, which is
    already the object a game wants; it folds in. `NetFacade` held the message handler table "so
    every endpoint the controller opens gets them", the join and leave handlers and the relevance
    radius, and the thing that genuinely outlives endpoints is `NetworkController`, which already
    has the endpoint opened event: that state folds into the controller, so the type does not come.

    WHAT STAYED, renamed for what it is rather than for what a script called it:
    `AudioFacade` is `RunAudio`, `InputFacade` is `RunInput`, `HttpFacade` is `RunHttp`,
    `DisplayFacade` is `DisplayOptions`, `RenderQualityFacade` is `QualityLevels`.
    The first three BIND CONTEXT: `RunAudio` carries the run and the resource manager, so a game
    plays a clip by asset id and the voice lands in its own run's group rather than reading
    `audio.PlayOneShot(clip, bus, audio.RunGroupFor(myRun))`; `RunInput` carries the run's action
    runtime, that run's player bindings and the subsystem's input kind tracker, which is what makes
    `Describe` name the control for the device in hand. The last two OWN STATE and are not wrappers
    at all: the offered present modes or quality levels, the current choice, and the host's callback
    for what choosing does.

    The subsystems' members are renamed with them (`AudioSubsystem.ServiceAudio` and
    `RunAudioCount`, `InputSubsystem.ServiceInput`), and the per run SERVICE REGISTRATION is
    untouched: finding a run's own surface by type is what keeps instance A's input and bus volumes
    out of instance B, and that was never a scripting concern.

    DONE AS ONE PASS, deliberately. Two of the renamed types were in closed rows (`Engine.Audio`,
    `Engine.Input`) whose suites drive them by name, and the alternative was a mixed convention
    where new modules named one thing and landed ones another. The cases' substance is unchanged:
    43 of them still pass, 31 audio and 12 input.

36. **2026-12-11. A behaviour message carries EVERY value its event had, not only the first.**
    Found by the contact case of `Engine.Integration.Tests` while translating it, and closed with
    it rather than recorded as a gap.

    `BehaviorSystem.OnEntityEvent` took a domain's entity event and queued it with
    `ValueOf(entityEvent.Args[0])`: the first value and nothing else. Physics posts a contact with
    FOUR (the other entity, the point, the normal and the speed), and the Beef's script path passed
    all four into the handler, so a behaviour that heard only the first knew that it was hit and
    nothing about how hard or where. That is a loss against the engine being ported, not a
    simplification of it, and the suite exists to prove the four cross the boundary intact.

    WHAT WAS ADDED, and it is additive: `BehaviorArgs`, a readonly struct over the values with a
    `First`, a `Count` and an indexer that answers None past the end, so a handler reading an
    argument a sender did not pass gets nothing rather than a fault; `BehaviorMessages.SubscribeArgs`
    for a handler that wants them all; and `Deliver(name, BehaviorArgs)` beside the one value form,
    which a `Send` still uses. The single value `Subscribe(name, Action<BehaviorValue>)` is
    unchanged and remains the common form, since most messages carry one value.

    NAMED APART RATHER THAN OVERLOADED, which the compiler decided: a lambda cannot choose between
    `Action<BehaviorValue>` and `Action<BehaviorArgs>`, so an overload would have broken every
    existing `Subscribe(name, v => ...)` on an ambiguity. Measured: it did, in both behaviour
    suites, before the rename.

    THE QUEUE CARRIES THE ARRAY. A pending message holds the values it was given and hands them to
    the handler as `BehaviorArgs`; a send with one value allocates nothing, as before. The 43
    behaviour cases and the 46 run cases pass unchanged, and the contact case reads all four
    arguments through real Jolt contacts.

37. **2026-12-13. A reflect catalog is a DOMAIN FACET, so the composition root composes it and a
    plugin brings its own.** The open finding was that nothing composed the generated catalogs in
    any host: every module declared its `[ReflectCatalog]` partial, every one of them said "a
    host registers this alongside every other module's", and no host did, so a connected agent
    asking `type_list` got an empty array and `type_info` said "no such type" about every type in
    the engine.

    WHY THE DOMAIN AND NOT THE HOST. `DomainModule` said "Reflection is the runtime's, so a domain
    declares no reflection registrar", which was true of Beef and is false here: there reflection
    was a language feature over a process wide table, and here a catalog is generated per project
    and someone has to call its `RegisterAll`, because the player is NativeAOT and
    `Assembly.GetTypes` answers with the trimmer's survivors rather than with what was written. So
    the facet joins the two a domain already declares (scene content, resource libraries), and the
    root composes it like the others: `EngineComposition.RegisterReflectionCatalogs`, which the
    MCP tool surface calls in `EngineTools.Register`, the one list both hosts come through. A list
    in each host would have had to name every module's catalog and could not have named a
    PLUGIN's at all, a plugin arriving after the host was built; on the domain, a plugin's types
    are described from the moment its domain joins (`AddPluginDomain`) in whatever host loaded it.

    AND THEY GO WHEN THE PLUGIN GOES, through the mechanism the tree already had for this.
    `TypeCatalog` gains a `Remove` and a REGISTRATION OBSERVER, the same pair
    `SerializableRegistry` offers, and `PluginLoader` arms the catalog's observer across a part's
    `Load` beside the registry's, records the full names, and reverses them in `ReverseRecorded`
    with everything else the part did. A tool still answering `type_info` about a disabled
    plugin's types would be describing a surface the host no longer has, which is the comfortable
    lie the reflection module exists to avoid.

    THE FIRST CUT DID THIS AT THE COMPOSITION ROOT, by noting the delta a plugin domain's catalog
    added and removing it when the domain came out. It worked, and it was the wrong place twice
    over: a second mechanism for a job `PluginLoader` already does for serializables, and a
    narrower one, since it could only catch what a DOMAIN's catalog added rather than whatever
    the part registered. The observer catches both and the root books nothing, so
    `RemovePluginDomain` now leaves the descriptions alone, which is right while the plugin is
    still loaded. Raptor does it the same way, and said so first: its `TypeRegistry` has an
    `Unregister` and a `SetRegistrationObserver` that its own plugin loader installs, with the
    reason written on it ("a registry entry pointing into an unloaded module is a dangling
    read"); this port has no such pointer to dangle, but it has the same lie to avoid.

    AND THE COMPOSITION IS RAPTOR'S, arrived at from this tree's own structure and then checked
    against it. `Engine.Domain/Domain.cppm` carries `registerReflection` beside `installScene`,
    `registerScriptFacade` and `resources`; `CompositionImpl.cpp`'s
    `RegisterAllSceneComponentReflection` registers the one type no domain owns
    (`scene::RegisterEntityRefReflection`) and then walks every domain's; and `AddPluginDomain`
    calls a joining domain's registrar at once. All four are what this does. ONE DIFFERENCE,
    deliberate: Raptor's registrar rides on the SCENE module (`SceneModule{id, installScene,
    registerReflection}`, and `HasScene` is true if either is set), so a domain that only
    reflects counts as a scene owner. Here it is a facet of its own with its own `HasReflection`,
    because the input domain reflects the shell's key codes and has no scene content at all.

    WHAT IT TURNED UP, and this is the larger half: EIGHT PROJECTS carried `[Reflect]` types with
    NO CATALOG IN THE PROJECT, so the attribute did nothing at all and ten types were described
    nowhere, however composed. `ModelImportOptions`, `TextureImportOptions`, `AudioImportOptions`
    and `ImportOptions` itself, the `Asset` envelope every authored thing is stored in, the GUI's
    three scene components, the audio sequence track and section, and the nested sequence track:
    the import options alone are what an agent reads before writing an importer setting. A
    generator sees one project, and these eight declared no catalog for it to emit into. They have
    one now, and `Engine.GUI` also gained the generator reference without which its catalog could
    not be generated at all (a generator is not transitive through a project reference, which is
    the trap `Core.Generators` has been caught by twice).

    SO THE GAP IS A TRIPWIRE NOW: DLG0008, a warning on a `[Reflect]` type in a project with no
    `[ReflectCatalog]`, naming every one of them rather than the first, and silent when the
    project has a catalog or when its catalog is broken in the way DLG0006 already reports. Two
    test fixtures carried the attribute with no catalog and no need of one (`AnimFog` and
    `CrateOptions`); theirs is dropped, being decoration.

    MEASURED: a host describes 70 types where it described none, over 9 of the 11 domains (net
    and spline have no reflected types), the pipeline's five catalogs, and `Engine.Project`'s,
    which belongs to no domain and the tool surface registers itself.

38. **2026-12-13. The wgpu binding carries the browser's missing extensions, and the web link was
    never broken in the way it was written down.** The recorded finding said the web link had
    stopped working for both browser samples, `WebTriangle` among them "which the row above
    records as building", with twenty undefined wgpu symbols. Re-measured today, and the claim was
    wrong: `dotnet publish` of both samples links and publishes clean, as it did when that row was
    written. What fails is `dotnet build`.

    THE DIFFERENCE IS TRIMMING, and it is worth understanding because it will come back. Mono's
    wasm build generates its P/Invoke table from the assemblies AS THEY ARE AFTER TRIMMING, and
    the generator does not care who calls what: an import that survives into the assembly is
    tabled, and a tabled import is a symbol `wasm-ld` must resolve. A publish trims, so ILLink
    removes the calls behind `WebGpuApi.NativeOnly`'s `OperatingSystem.IsBrowser()` guard and the
    imports go with them. A plain build does not trim, so all 228 wgpu entry points are tabled,
    and the 25 that are wgpu-native EXTENSIONS have nothing to resolve against: emdawnwebgpu
    implements the standard header, not wgpu-native's additions.

    TWENTY FIVE, not the twenty the finding recorded. Reading the set off a failing link is the
    wrong way and is how twenty was arrived at: `wasm-ld` stops reporting after twenty, so the
    error list is a sample. The set is a difference, taken over the two things that decide it:
    every wgpu entry point in the generated `pinvoke-table.h` (228) less everything the port
    actually defines, which is the symbols in its archive plus the names its JS library
    implements (203 together). Stubbing the twenty the link named left five more behind, which is
    the experiment that settled it. The port's own `webgpu.h` is not the authority either: it
    DECLARES the immediates this port build does not implement, so a header comparison answers
    three short.

    THE FIX IS IN THE BINDING, where the sample's module anchor should have been once a second web
    host existed: `Dependencies/wgpu-Net/native/wgpu_native.c`, which both samples now reference
    instead of keeping a copy each. Its name is still what makes Mono table a `wgpu_native`
    P/Invoke module at all (`_WasmPInvokeModules` is taken from the native files' FILE NAMES), and
    it now also defines the 25 extensions, each ABORTING with its own name rather than returning a
    plausible value: a call arriving there is the `IsBrowser` guard having failed, and a silent
    zero would turn that into a rendering puzzle elsewhere. The signatures are copied from the
    generated table's own declarations, because a definition whose signature differs from the
    table's is a wasm signature mismatch rather than a resolution.

    MEASURED, all four ways: `build` and `publish`, for `WebTriangle` and `WebLifetimeCheck`, all
    green. What is still NOT proven is a frame in a browser, which needs a loopback origin and is
    the user's to look at.

39. **2026-12-13. Navigation binds NATIVE RECAST and the overlays bind NATIVE CIMGUI, the
    user's call: "Native recast, like our other deps. Same for cimgui".** Both plugins were
    blocked on a dependency nobody had decided on, which was the last thing in the way of the
    remaining `.bf` under `Code/` that is not dropped or held.

    SO THEY GO THE WAY THE OTHER TWENTY DEPENDENCIES GO. `Dependencies/recastnavigation-Beef` and
    `Dependencies/cimgui-Beef` already vendor the sources, carry the C wrappers and build on every
    target, and their shared libraries are built here (`recastnavigation-c.dll` combined, and
    `cimgui.dll`), so what is owed is the C# half: `recastnavigation-Net` and `cimgui-Net` beside
    the seventeen bindings that exist, each with its `PROVENANCE.md` and its suite against the
    real library, then the plugins themselves. No DotRecast and no managed imgui: a managed
    reimplementation of either would be a second thing to keep in step with the engine's own
    C wrapper, and the whole point of the dependency table is that both trees read one dist.

40. **2026-12-13. ONE FOLDER PER NATIVE DEPENDENCY, and wasm archives are tracked. The user's
    call: "We have both the beef and net bindings, and net consumes artifacts from the beef
    bindings. we want only the net bindings now", then "What about just tracking the wasm ones?"**
    Both halves of every dependency lived apart: `X-Beef` held the vendored sources, the CMake, the
    build scripts and the `dist` output, while `X-Net` held the C# binding and reached across for a
    `.dll`. Twenty one pairs, and the csproj comments said as much: "One copy in the repo while both
    trees are here."

    SO THE NATIVE HALF MOVED IN AND THE BEEF BINDINGS WENT: 6,306 files moved, 340 Beef-only files
    deleted (`BeefProj.toml`, `BeefSpace.toml`, `src/*.bf`, the Beef test projects), all 24 `-Beef`
    folders gone, 19 projects repointed from `..\X-Beef\dist\` to their own `dist\`, and
    `build-all-native`, `build-shared` and `Code/Tools/android-app.sh` pointed at `*-Net`. Three
    orphans went with them: AngelScript (dropped with the scripting) and dr_libs and stb_vorbis,
    untracked leftovers nothing referenced. Dxc's provenance described a prebuilt distribution
    rather than a binding, so it merged into the binding's own; wgpu's licences were identical
    copies and its `generate.py` generated Beef, so that pair went with the folder.

    WASM ARCHIVES ARE TRACKED, EVERY OTHER PLATFORM IS NOT, which reverses the rule in `.gitignore`
    for one platform and says why there. A desktop or Android artifact is built by the machine that
    needs it and loaded at run time; a wasm archive is LINKED INTO a browser host, there is no
    loader in a browser to find one with, and producing one wants the emscripten toolchain rather
    than a C compiler. 22 archives and 16MB against 544MB for every platform (168MB of that is
    .pdb), and a fresh clone can now link a web host without rebuilding any dependency. It also
    gives `build-all-native.sh status` something true to read for wasm, that subcommand having been
    written to compare committed archives against the commit that last touched a library's sources.

41. **2026-12-13. A BROWSER HOST LINKS THE NATIVES ITS REFERENCES IMPLY, the user's question:
    "how would native linking work in plugin scenarios? we don't want to link native plugins into
    apps that don't need it", then "can building Navigation.Engine not cause it's consuming app to
    link the native libs?"** The first cut was one props file listing all 22 archives, imported by
    every web host, which is the plugin problem exactly: a host with no navigation carried Detour.

    SO THE DECLARATION SITS WITH THE CALLER AND THE CLOSURE IS COLLECTED. Sixteen modules declare
    their own `WasmNativeArchive` items, each naming only what it P/Invokes, and
    `Code/Directory.Build.targets` walks a host's `ProjectReference` graph with a `Returns` target
    to gather the transitive set into `NativeFileReference` before
    `_PrepareForBrowserWasmBuildNative` reads it. No host lists another module's libraries, and a
    host that never references Navigation.Engine links no Recast. The SDK does none of this:
    `@(NativeFileReference)` is read from the project being built and nothing flows across a
    project reference, which is why the collection is explicit.

    WHAT IS STILL OWED is a tripwire. Referencing a module without its natives still BUILDS and
    fails as a DllNotFoundException inside a browser, which is what "Error: miniaudio" was; a test
    that walks each web host's reference graph against the declarations would catch it in the
    battery instead. The zlib duplicate rule travels with its archive now: Mono's runtime pack
    links its own libz.a and ours is pulled in by the generated pinvoke table, both defining
    zlib's internal `z_errmsg`, so `-Wl,--allow-multiple-definition` is declared beside
    Diligent.Zip's archive with the reasoning, rather than centrally.

## Open questions

Still open, from `PortPlan.md`, and each one blocks something eventually:

1. **Android timing.** Does the first pass keep the Android path alive, or is it picked up later?
2. **The GUI toolkit.** Port the 76k-line toolkit, or host an existing .NET shell? Wanted during
   waves 3 to 6, because `GUI` is wave 7.
3. **Hot reload.** The spike is DONE, and its measurements are in the stage 0 list above. What
   is left is the decision they were for: whether a module is loaded into a collectible context
   per module so the editor can reload it, with the discipline that buys (no reference may
   outlive the module, a module is loaded from a copy, the contract assemblies live in the host),
   or whether the editor restarts to pick up a rebuild and the loader stays simple. The player
   has no choice to make: NativeAOT cannot load an assembly at all, so whatever the editor does
   is the editor's alone.
4. **Raptor's allocator strategy into Sedulous first?** Beef supports custom allocators and
   Sedulous already did it once for the renderer (`FrameArena : ITypedAllocator`, 120 lines, 11
   `new:arena` sites). The middle path on the table is generalising `FrameArena` into
   `Sedulous.Core`, since `Core` is wave 2 either way.
5. **Byte-for-byte data versions? DECIDED, 2026-12-05: a clean break.** A stored payload's
   version envelope carries the hash of its type's QUALIFIED NAME, so every file the Beef engine
   wrote names `Sedulous.*` and this build's types name `Diligent.*`: the envelope refuses such a
   file rather than guessing, which is what it is for. Core ships a mechanism that would keep
   them readable (`SerializableRenames.Register(formerName, currentName)`, one line per moved
   type, registered at startup), and the Runtime port demonstrated it works over the engine's own
   `Code/Plugins/*/Plugin.xml`. The decision is NOT to use it: the content is re-cooked once the
   pipeline is ported, and nothing registers a rename. What that leaves is the migration item
   below; the field layout question (whether a re-cooked file is byte-for-byte what Raptor
   writes) is still only answerable by comparing cooked output.
   WHAT THE DECISION COSTS, SO FAR: two suites re-stamp a stored id in memory to read the Beef's
   own files, `Runtime.Tests` for the engine's packages' `Plugin.xml` and `GUI.Fuzz.Tests` for the
   sandbox's string table, and each says in its case that the migration will do it to the file.
   Everything else under `Data/` that carries an envelope is a sample project's, and no ported
   code reads one yet.
6. **Runtime reflection under NativeAOT: the accessors.** NARROWED, 2026-12-06. The generator
   this called for EXISTS now, as `ReflectCatalogGenerator`, and the agent tools no longer
   reflect at all. What is left is the half that needs more than names. `ReferenceIds` walks a
   component's fields to answer "which resource ids does this hold", and a SCENE asks it in the
   PLAYER, which is the AOT-published host; `ReferenceShape` reads and writes a reference's `Id`
   by name for the inspector. Both are still marked [RequiresUnreferencedCode], so the constraint
   stays visible, and both want a GET and a SET per member rather than a description of it.
   The thing that stage has to solve is write-back through a boxed struct: a component is a value
   type, so an accessor taking `object` would set a field on a copy nobody keeps. The likely shape
   is a generated accessor per field typed to its declaring type, which is what the generator can
   emit and reflection cannot. Additive to `MemberDescriptor`, and nothing emitted today changes.
   Wanted before the player is published AOT, so before the first shipped build rather than
   before the next module. Found porting Resource, 2026-12-06; the first half landed with
   Mcp.Reflection the same day.
   THE WRITE-BACK IS SOLVED, 2026-12-07, by `PropertyAnimation`, which is the module that had to
   do it rather than describe it: `PropertyBindingResolver` walks a dot joined path over a live
   component and writes its leaf. The shape, which a generated accessor would keep: descend the
   chain collecting each level's box, set the leaf on the innermost, then walk back UP storing
   each VALUE-type level into the level that holds it, because setting a field on a box mutates
   that box and nothing else. A reference level needs no store, being shared. The top box is
   mutated in place, so a caller holding a boxed component stores it back where it came from
   (`SetComponentBoxed`), and a settings block, being an object, needs nothing further. So what
   remains for the accessors is the COST and the trimming, not the semantics: the walk above is
   correct today and is what they would have to reproduce.

7. **Who gives a resource hold back? ANSWERED, 2026-12-07: the handle counts LIVING holds.**
   Found porting `Materials.Resource` and fixed the same day. Beef's `ResourceHold` was a
   `SharedObject`, so a holder's share went when the holder was deleted and the last share out
   called `Forget()` on the handle. C#'s has one owner, and the two holders that exist are
   products nothing disposes: a `Material` holding the texture it draws with, and a model's mesh
   holding its albedo. Neither is disposable, so the hold was never given back, the handle's hold
   count never came down, and `ResourceManager.Purge` kept that texture for the life of the
   manager once every material that drew with it was gone. That was a leak the port introduced.
   WHAT IT IS NOW: `ResourceHandle` answers `Holds` in two halves, because its two kinds of
   holder end differently. A stored proxy is retained and forgotten by its owner, a balanced pair
   someone actually writes, so those stay a count. A `ResourceHold` is WATCHED WEAKLY and counted
   while it lives, so the collector taking its owner is what gives it back, which is precisely
   the Beef's last share out and precisely the call `StaticMeshLife` already made for the mesh
   upload cache. Disposing still gives one back AT ONCE, so a holder that knows when it is
   finished (a sequence runner released by its play) says so and the rest need not.
   The two shapes NOT taken, and why. Making the products disposable would put `IDisposable` on
   types a game holds casually and on every copy a `Clone()` makes, and would have the manager
   disposing products a game still has a reference to. A finalizer on the hold would reproduce
   the Beef exactly, but it would call into a handle from the finalizer thread, against a count
   that is not interlocked.
   What it costs: `Holds` is no longer O(1), since it compacts its watched list as it counts, and
   it is main thread only, which is what `Retain` and `Forget` already assumed. A CYCLE still
   pins both ends, two products each holding the other's handle keeping each other reachable, as
   it did in the Beef, where a reference count could not have answered it either. Nothing in the
   engine does that.
   `Diligent.Resource.Tests/ResourceHoldTests.cs` is the mechanism's own suite, and
   `Materials.Resource`'s case now asserts the Beef's whole behaviour: the texture released once
   neither the material nor its copy draws with it.

### The range family: RangeWidget, Separator, ProgressBar, ScrollBar and Slider

The five smallest remaining widgets are ported, and they went in the order their inheritance
forced: RangeWidget first, since a progress bar, a scroll bar, a slider and a number field are all
one of them, then the three controls over it, with Separator alongside because it belongs to the
same spacing vocabulary. `RangeValue` was already ported, so the work was the widget half.

**A value set from code reports nothing; the user's changes report twice.** `Apply` is the quiet
path and `ChangeByUser` the loud one, exactly as the button family's `ApplyChecked` and
`ChangeCheckedByUser` are, and every entry point picks one deliberately. The user's change reports
`input` as it goes and `change` when it is committed, which for a drag is the release, so a drag of
a hundred pixels reports a hundred inputs and one change. `Commit` compares against the value last
committed rather than against a flag, so a drag that ends where it began reports nothing at all.

**The page is protected, and each control decides whether to expose it.** A scroll bar means its
visible part by it, so it publishes `page` and turns `PageShown` on, which is what makes the value
stop short of the maximum by a page; a slider and a number field mean a page key's step by it and
publish it without that; a progress bar has one and hides it. One field, three meanings, and the
base class is not the place that chooses.

**Beef mutated a copy of the range and assigned it back, and C# must too.** `RangeValue` is a
struct, so `var r = mRange; r.Min = value; Edit(r)` is the Beef's idiom and `m_range.Min = value`
would be the mistake: `Edit` is what constrains the value against the new bounds and decides
whether the value moved, and writing the field directly skips all of it. The port keeps the copy.

**A separator takes its orientation from its parent, not from a property.** `SeparatorDetail.InRow`
reads the parent's flex direction, so one element is a vertical rule in a toolbar and a horizontal
one in a menu, and `AlignSelf = Stretch` with `Shrink = 0` is what makes it run the whole way
across even in a row that centres its items. It draws nothing when a sheet gave it a background,
because then the background IS the line.

**The slider's focus ring is round the thumb, not round the track.** The part that moves is the
part that is marked, which is why `focus` is a part of its own with a ring and a glow built from
the ring's colour; a border round the whole control would say nothing about where the value is.
Its `HandleRadius` takes the sheet's `slider::thumb { width }` when there is one and the slider's
own thickness otherwise, and never more than the slider is across, so a sheet cannot make a thumb
that hangs outside its track.

**The scroll bar's thumb drags from where it was grabbed.** `mGrabOffset` is the distance from the
thumb's start to the press, and the drag keeps that point under the cursor, so a grab near the
thumb's bottom edge does not jerk the thumb's centre to the pointer. A press anywhere else on the
track pages toward it by one page instead and starts no drag at all.

Both controls answer `OwnsPressDrag` with true, which is what keeps a drag inside them rather than
offering it to whatever holds them, and both commit on `OnPointerCancel` as well as on the release,
so a drag the dispatcher takes away still reports the value it reached.

### The scrolling suite, which is also the scroll bar's

ScrollTests was the suite the scrolling machinery landed without, and it is ported whole: all
thirty two cases. Twenty six of them are about any node that scrolls, which was ported earlier, and
six are the scroll bar's; they live together because the Beef put them together, and the scroll
view's own bars are not ScrollBar widgets but the node's, drawn and hit-tested by Node.Scroll.

Three of its cases are worth naming. **A widget that takes every press still lets its bars be
dragged**, which was a real bug: the bars were handled only when the widget left the event
unhandled, so a code editor placing its caret on every press left its own scrollbars undraggable,
their hover unlit and the text cursor sitting over them. **The pan slop is in DIPs, not pixels**, so
the same twelve pixel wobble of a finger is a tap on a display of scale two and a pan at scale one.
**A fling is caught by a new finger** rather than fought with, and the catch neither clicks the row
under it nor leaves the fling running.

`WidgetFixtures` is ported with it, which is where `UseSheet`, `DrawnVertices`, `DrawnGeometry`,
`MakeImage` and `CountingDrawable` live; the slider and progress bar suites use its `DrawnVertices`
rather than each keeping a copy, as the Beef had it.

SeparatorTests keeps one case of its three: the one that sets a thickness and a size from markup,
which waits on the markup loader. Its other two, both slider cases, both progress bar cases and the
whole scrolling suite are ported, and those four files are retired.

### Expander, EditableLabel, ListBox, ComboBox, NumberField and Splitter

Six more widgets, with 40 test cases ported between them and 4 held back on the markup loader.

**A List indexer setter bumps the list's version, and that was a real bug in Menu.** EditableLabel's
context-menu case failed on the first run with `Collection was modified; enumeration operation may
not execute`, from `Menu.OnChildrenChanged`. The Beef compacts its rows in place with
`for (let row in mRows) { ... mRows[kept++] = row; }`, which is legal there; in C# the indexer
setter increments `_version`, so the very next step of the foreach throws. The loop is an index loop
now, with a comment saying why. Nothing else in the module compacts a list under a foreach, which I
checked rather than assumed. **This is what the test cases are for**: the menu had been ported,
reviewed and left passing 470 tests, and the bug sat in a path no case reached until the editable
label pressed the right button over its field.

**PaneState had to become a class.** The Beef's `List<T>` indexer gives back a REFERENCE, so
`mPanes[i].Weight = w` writes into the list; C#'s gives a copy, and the same line would compile and
do nothing. Splitter's share arithmetic is written that way throughout, so the state is a class and
the Beef's lines say what they said. This is the second place the port has met that difference and
the first where silence would have been the wrong answer.

**ExpressionParser is a ref struct.** The Beef holds the text as a StringView field, a borrow of the
caller's string; a C# struct may not hold a span unless it is a ref struct, which is the same
promise said in the type system. The number field's arithmetic (numbers, the four operators, unary
minus, parentheses) then parses the caller's span with nothing copied, and its depth cap at 64
still refuses a million nested parentheses rather than overflowing the stack.

**A pane's minimum is its sheet's, never its content's**, which is the decision that makes the
splitter predictable: a tab whose label grows wraps or clips where it stands rather than shoving its
neighbours, because only the user moves a handle. When even the minimums do not fit, each pane takes
its own and what passes the end is clipped (`overflow: hidden` on the splitter), never squeezed.

**A handle is a widget, read as a separator.** Its `value` is the share of the room before it, 0 to
100, which is what a screen reader announces and what a key or a drag changes; `Min` and `Max` are
reflected instance properties for the same reason, which is why they carry a CA1822 suppression
rather than becoming static: a static property is not a reflected member, and making them static to
please the analyzer would quietly empty the accessibility report.

**The combo box's dropdown is a ListBox opened as a popup**, the combo box's own child while open,
so the popup stack's rules give dismissal (an outside press, Escape), focus (the list takes it, the
box gets it back) and placement (below, or above where there is more room) with nothing of its own.
`FitContent` is what keeps it measured each pass rather than pinned, so its rows plus a sheet's
padding and border are its height and it never scrolls when it does not need to.

**An expander is exclusive by NAME, within one GUI.** `CloseNamed` walks the root node's tree, so
two windows' `faq` groups never meet, and a content factory runs on the first open alone, which is
how a heavy panel stays unbuilt until it is wanted.

**EditableLabel's field reaches past the label's box.** Its content box lies on the label's, its
padding and border outside, because a field placed over the whole box would leave a label one line
tall no room for what is typed. Multiline, it edits in a TextArea and the label's box follows the
lines as they are typed, since `MeasureContent` asks the area how tall its text is while it edits.

`WidgetFixtures` came over with the scrolling suite and the rest of this batch uses it: `UseSheet`,
`DrawnVertices`, `DrawnGeometry`, `MakeImage` and `CountingDrawable`, so no suite keeps a copy.

The ledger is 10 files and 5,091 lines, down from 8,654: `TabBar` and `TabView`, `Toast`, `Window`,
`MessageBox`, `ColorPicker`, `GuiReflect`, `Node`, `StyleCheck` and `ElementTypes`.

### Twenty three ported types had lost [GuiReflect], and a localization test found it

The message box's localization case failed: after the language changed to one its table has, the OK
button still read "OK". The cause was not the message box. `ButtonBase.Text` carries
`[GuiProperty("", Translatable, "name")]`, but ButtonBase itself had lost its `[GuiReflect]`, so the
source generator emitted no GUI table for it, so `GuiType.Find("text")` found nothing and
`BindTranslation` returned false, silently, as its contract says it may.

**A missing attribute compiles, and almost everything passes.** The type simply has no reflected
properties: a sheet cannot set them, markup cannot bind an attribute to them, a data binding cannot
find them, the inspector shows none, and every call that looks one up answers "no such property"
rather than failing. Nothing in the module asserts that a type HAS a table, so 607 tests went green
over it.

A check written for the question (`reflectcheck.py`: every `[GuiReflect]` type of the reference
against its ported class) found **twenty six** of the fifty nine missing it, and three of those are
still stubs (ColorPicker, ColorSwatch, ToastHost) whose attribute goes on with their port. The
remaining twenty three are restored with the reference's own argument, `(true)` where the type has a
creator markup may instantiate: UINode, UIWidget, MarkupChildHost, Panel, Label, RichText,
ButtonBase, ButtonIndicator, Button, CheckBox, RadioButton, ToggleSwitch, TextEditBase, TextField,
TextArea, ScrollView, ItemView, ListView, Menu, MenuItem, MenuSeparator, MenuBar and DragPreview.

UINode and UIWidget are the two that matter most, since between them they hold the text style, the
box, the classes and the identity every sheet selector and every markup attribute reaches. Every
widget ported in this session carries the attribute because each was written against the reference
line by line; the gap is in the widgets ported earlier, where the class declaration was written from
the ledger's member list rather than from the file's head.

**What this says about the process.** `verify.py` compares MEMBERS, and an attribute on the type is
not a member, so the per-file verifier cleared every one of these files honestly and wrongly. The
lesson is the same one the ledger audit taught in a different shape: a check answers the question it
asks, and "are all the members there" is not "is the type the same type". The new check is kept in
the scratchpad and run after each widget.

### Window, MessageBox, TabBar and TabView

Four more widgets, 49 test cases ported, one held back on the markup loader and one trimmed to its
non-markup part.

**A tab's drag is a tab's, and a tab reorder is a press.** A strip with no `group` reorders by the
widget's own press (`OwnsPressDrag` true, a midpoint test per move); a strip WITH a group hands the
press to the dispatcher, so the same gesture becomes a real `gui/tab` drag that another strip of the
group can take. One tab, two code paths, chosen by whether the bar has a group, and the tests cover
both.

**A dragged tab is a weak reference, not a pointer.** The payload carries the tab's `ElementRef`,
which resolves while the tab lives and answers null once it does not, so a drag whose source went
away mid-flight cannot be dropped onto anything.

**EventDispatcher had lost its DragPreview accessor**, which the Beef has and the tab suite reads to
check that a torn tab's ghost is its own size and held where the press took it. Added back.

**A window's move is incremental deltas, not an absolute offset.** DragHandle reports each move's
delta in world space and the window adds it, which is what keeps a drag that leaves the handle
tracking, and it is why the handle keeps its own dragging flag rather than reading the node's
pressed state. Its `OnReleased` fires once, at the release, and only when something moved, so a
press that moves nothing reports no rearrangement.

**A modal window is a popup, and that is the whole of its modality.** `OpenModal` opens it as a
manual modal popup, so the inertness below it, the backdrop, the focus trap and the focus coming
back are the popup stack's, not the window's. A window asked to open inside itself walks its
would-be owner's ancestors and refuses, which is the test that keeps the tree from looping.

**MessageBox's roles are what make Return safe.** Each button has a role and a class of its name:
the primary one takes focus when the dialog opens, the cancel one is what `back` and the close
button answer, and a destructive one is never focused on its own, so Return alone cannot delete
anything. With no primary, the focus goes to the last button that destroys nothing; with no cancel,
`back` answers as the first.

A dialog refused by the dispatcher's modal interceptor (an unattended run) never shows and answers
as its cancel would, so a script waiting on an answer gets one either way.

### The widgets are all ported, and the module's ledger is one file

ColorPicker, Toast, ElementTypes' RegisterGuiElements, StyleCheck and Node close the module. The
ledger is down to `Core/GuiReflect.bf` alone, and the GUI suite stands at 628 cases.

**ToHsv, FromHsv and FormatHexColor are ColorHsvs's**, as DrawCross is TabBarDetail's and
DialogRole's Name is DialogRoles': a Beef `static { }` block of free functions becomes a static
class named for what the functions are about. The picker keeps the hue through a grey, which is the
one piece of state the conversion needs: a black or a grey has no hue to read back, so dragging into
the corner and out again would otherwise come back red.

**A toast host's clock asks for no frames.** Its tick runs for as long as the host does, so a
`TickAction` that asked for frames would make the window redraw forever with nothing on it; what the
host DOES (a card shown, a card removed) invalidates as any change does. The suite checks exactly
that: four frames with nothing posted ask for no frame, a post from another thread asks for one, and
once the card has gone the asking stops.

**Posts cross threads and widgets do not.** A post from another thread leaves a copy of the request
under a lock and waits for the host's own frame; a widget for its content comes from a function the
host calls THERE, on the GUI's thread, which the test pins by comparing thread ids. ToastHostDetail
went with reference counting (its one member swapped a reference in a field), and ToastRequest's own
script counting went with scripting, along with the two `[Scriptable]` post aliases that only gave a
script a shorter way to call Post.

**Node.bf is retired with four members deliberately absent**: AddRef, ReleaseRef, ReleaseLastRef and
PinWhileLive, the reference counting the collector replaces. Everything else in that file is ported,
which the per-file verifier says over all thirty one `Node.*.cs` halves at once, and the three
script-only members (ElementChildCount, Destroy, Off) were argued out in `Node.ByName.cs`'s own
header rather than here.

**GuiReflect.bf stays, and it is the only file left.** Its runtime records are ported; its comptime
EMITTER is ported into `Diligent.Core.Generators/GuiTableGenerator.cs`, which is a mechanism
translation rather than a port of lines. What remains in the ledger is the value description: an
enum's cases, a value struct's fields and a list's count, element and change thunks. Those three are
read by GUI.Toolkit's inspector sources alone, and that module is not ported, so they wait for it.
The generator's own header says the same thing, and the two should go on agreeing. (It waited until
2026-12-10, when the satellites made it needed: the entry on the value description below retires
the file.)

### A flaky test, found by running the suite rather than by reading it

`ElementTests` passed alone and failed in the full run, once. ElementTypes is a PROCESS-WIDE
registry; xunit runs test classes in parallel; so one suite registering and unregistering a widget
while another walks the registry is a race. The Beef's tests ran in sequence and could not meet it.

Both suites that touch the registry now share one xunit collection, which serialises them, and the
suite ran five times over to confirm it. The finding is worth recording for its shape rather than
its size: **the port inherits the Beef's test cases but not the Beef's test runner**, and a case
that was deterministic there can be a race here without a line of its logic changing. Anything else
the port grows that reads or writes process-wide state wants the same treatment.

### A correction: the markup loader was ported all along

Nine cases ported earlier in this session say they are "held back on the markup loader". That is
wrong, and the entries above are wrong where they say it. `Markup/MarkupLoader.bf` was ported long
ago, into `MarkupLoader.cs` and `MarkupLoader.Inflate.cs`, and its ledger file was retired with it.
What was missing was `MarkupFixtures`, the TEST fixture those cases call: four small helpers, one of
which wraps the loader in two lines.

I did not check. The suites I was porting each ended with a case calling `MarkupFixtures.Load`, that
name was not in the port, and I wrote down the loader rather than the fixture. It is the same
mistake in shape as the ledger audit's: **a name that is absent is not a feature that is absent**,
and the question "what exactly is missing" has to be asked of the thing itself.

The fixture is ported, and with it the nine cases: a separator's and a spacer's attributes, an
expander's, a number field's range and form, a splitter read from markup and its handle read out of
the access tree, a tab view's and a tab bar's attributes, a page's tab classes, a toast host placed
in a panel, and the markup loader's own diagnostics (an unparsable document is an error with its
line; an unknown element and an unknown attribute are warnings, each naming its own line). The
shorthand case has its markup tail back too. Eight ledger test files are retired with them.

One case is split in two where the Beef had one. `APagesClassesForItsTab...` sets classes on a page
with no markup and then reads the same from markup; in C# the second half needs the registry and a
loader of its own, and running both halves in one method made the first half's assertions depend on
what the second half registered. Two cases, both named for what they check.

### The whole GUI suite now runs sequentially

The per-class collection added an entry above lasted one commit. Once seven more suites began
loading markup, every one of them called `RegisterGuiElements`, and a diagnostics case that walks
the registry failed in the full run and passed alone: the same race, one suite wider.

`[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]` replaces it. The list of
suites that touch process-wide state would have had to grow with every markup case ported, and a
case that forgot the attribute would have put the flake back with nothing to warn anyone. One
collection for the assembly cannot be forgotten. The suite went from one second to two.

### GUI.VFS: the first satellite

`Sedulous.GUI.VFS` is ported as `Diligent.GUI.VFS`, a library of its own as the Beef had it, so the
GUI module still depends on no filesystem: an application links it and hands the provider to a
StyleManager. All eight of its cases came with it, and two new projects joined the solution.

**A lookup that failed is not remembered**, for an image or an SVG alike. That is the Beef's
behaviour and it is deliberate: a file may arrive after a sheet first asked for it (a cook writing
it, a hot reload), so asking again tries again, and only a success is kept. Two of the eight cases
pin exactly that, one per kind.

**Its two little record classes became dictionaries.** The Beef kept a list of `Entry` (a path and
an image) and one of `SvgEntry`, walking each comparing paths; a dictionary keyed by the path is the
same lookup by the same exact match and does not slow down as a sheet names more assets. The types
go with the lists.

**LoadText reads UTF-8 bytes as UTF-8.** The Beef appended the file's bytes straight into a String,
whose contents are UTF-8 there, so a sheet with a non-ASCII character in it came out right without
anything being said. A C# string is UTF-16, so the same code would mangle every such character; the
decoding is explicit here. This is the fourth place the UTF-16 rule has done real work.

### Thirty five reflected properties had lost [GuiProperty], and a gamekit case found it

The gamekit's `{{name}}` would not bind to a label. The gamekit was not the problem: **Label carried
none of its five `[GuiProperty]` marks**, so `GuiType.Find("text")` found nothing and the loader
wrote the template through as literal text.

This is the `[GuiReflect]` finding one level down, and it reads the same way to every caller: a type
may be reflected and still have no reflected PROPERTIES, in which case a sheet cannot set them,
markup cannot reach them, a binding cannot find them, the inspector shows none, and every lookup
answers "no such property" rather than failing. A check at member level (`propcheck.py`) found
**35 missing across five types**:

| type | missing |
| --- | --- |
| UIWidget | 15 of 15: Id, Tooltip, every aria name, every drag attribute, context-menu |
| ItemView | 9 of 9: items, selected, row-height, cell-width and the rest |
| Label | 5 of 5: text, rich, text-overflow, line-clamp, color |
| TextEditBase | 5 of 5: text, placeholder, read-only, max-length, input-filter |
| TextField | 1 of 1: password |

All 35 are restored with the reference's own CSS names and flags, and the check reports clean.

**The checker made the same mistake it exists to catch.** Its first version cleared a member when
the name appeared on ANY type, so `Label.Text` was vouched for by `ButtonBase.Text` and came back
clean. Per type only now, and the comment in the file says why. That is three times this session
that a name has been mistaken for a thing: the ledger's members, the markup loader, and this.

**What let it sit:** the suites that would have caught it are not ported. TextFieldTests (35 cases),
WidgetBaseTests (33), MenuTests (30) and ItemViewTests (22) all set these properties from markup or
a sheet. The GUI module's own test ledger is 87 files and about 880 cases, against 636 ported, and
that gap is where bugs like this live. The next work is those suites, before any more satellites.

### Pipeline.Registration: the composition root, with the audio tracks pending

`Sedulous.Pipeline.Registration` is ported as `Diligent.Pipeline.Registration`, with all 7 of its
cases. The module is the pipeline's one fan in point: every builder, importer, New Asset creator
and type registration the engine ships, in one library, so the cooker, the export packager, the
editor and the headless host keep no list of their own. Its constants are tripwires the suite
asserts against, and they are MEASURED here rather than carried over, because the port changes what
there is to register.

**The script half is gone**, by the port's own decision (the "No scripting" row): the host language
IS the script language, so there is no `ScriptSurface` to make, publish and tear down, no per
language cook to stand up, and no script asset to build, import or create. That is what moves the
counts: builders 30 to 27 (the script assembly, script class and native behavior builders go),
importers 11 to 9 (the script file and script assembly importers go), and creators from "28 plus
the GUI's two plus three per language plus a project creator each" to a fixed 29. `Teardown` goes
with the surface it released, and the case that asserted the cooks stood behind it keeps its other
half under the name `RegisterPipelineTypesRunsTheWholeSet`.

**The creator count is 27 plus the GUI's two, and the materials domain is why it is not 25.** Its
creators come from the runtime's built-in shadings, one each, so the literal count of
`Register(new AssetCreator(...))` calls in the tree is two short of what registers. The suite found
it: 29 against an asserted 27.

**THE ONE MISSING REGISTRATION WENT IN THE SAME DAY.** The Beef registered three sequence track
families, the renderer's, the animation module's and the audio module's, and `Engine.Audio` was not
ported when this module landed, so `AudioSequenceTracks.Register()` had nothing to call and a cooked
sequence holding a sound track would have failed on that one track. `Engine.Audio` landed hours
later and the line is in, with the module's own project reference beside it; the suite's seven cases
pass unchanged.

THE OLD NOTE, kept because the counts it explains are still the counts: the Beef registered three
sequence
track families, the renderer's, the animation module's and the audio module's; `Engine.Audio` is
not ported, so `AudioSequenceTracks.Register()` has nothing to call. A cooked sequence holding a
sound track would read every other track and fail on that one. The line goes in, and this row
ticks, when `Engine.Audio` lands.

### GUI.Gamekit: screens and prompts

`Sedulous.GUI.Gamekit` is ported as `Diligent.GUI.Gamekit`, with 26 of its 27 cases.

THE BEEF DIRECTORY IS GONE, swept with `GUI.VFS`'s and `GUI.VFS.Tests`'s on 2026-12-11: all three
had lost their `.bf` files when they landed and kept a `BeefProj.toml` and an empty `src/`, which
the order's own rule says goes with the sources. The row above stays unticked, since what holds it
open is the one case below and not a file on disk.

**A screen's stack is set through an internal**, where the Beef reached in with `[Friend]`: which
stack a screen is on, whether it is covered, and the three flags the stack reads while it settles
are the stack's business and not a screen's public surface.

**Settle walks a pinned copy and stops when the stack changes under it**, which is the Beef's and is
load bearing: a `screenhidden` handler may pop screens, and the regression case pops three from
under the walk. The Beef held a reference to each screen in the copy; here the copy keeps them
reachable, so only the stop condition is needed.

**The one case held back drops a stack's last reference** and reads its screens off it. It is not a
translation gap: every other path is ported, and the Beef did that work in the list's destructor.
It is the family PORT_STATUS already records with the element-slot gap, and here the premise cannot
occur at all, because a pushed screen's `Parent` IS a reference to its stack: while the test holds
the screen, the stack is reachable, so "its last reference went" never happens. The deterministic
half of what the case wants is `Clear()`, which takes every screen off and leaves each on no stack
at once.

**InputKind is two types**, Diligent.GUI's and Diligent.Input's, and the prompt sits in the GUI's
namespace, so a kind read off a BINDING is written out in full. The fifth name this port has had to
disambiguate, after Math, Image, Action and Position.

**A prompt shows its binding to the SHEET, not a glyph table in code**: `binding` ("pad-south") and
`kind` ("pad") are reflected properties a selector reads, so a game's sheet draws its own glyphs and
the text label is the fallback. One of the seven cases is exactly that, through
`prompt[binding="pad-south"]`, and it only passes because the attribute selector reads a reflected
property, which is the surface the finding above had broken.

### The test suites first, and the first five found three missing overrides

The GUI module built, passed and reported clean against every check I had. Then the ported suites
went in, and the item view turned out to be missing **three overrides**:

| override | what was gone |
| --- | --- |
| `OnContextMenu` | a right-press over a row no longer selected that row before the menu opened |
| `OnActivate` | Return or the pad's South over the current row did nothing |
| `OnDragRequested` | a drag off a row carried no payload at all, so no row could be dragged out |

All three are in now, translated from the Beef, and the suite passes. `OnDragRequested` is the one
to sit with: the view's whole drag-out path was absent, and every other drag test in the module
passed, because they drag from other widgets. **A missing override fails silently and completely:**
the base class answers, the compiler is content, and nothing reads as wrong until something asks
the widget to do that one thing.

**My own checker had vouched for one of them.** `verify.py` asked whether each reference member's
name appeared in the port, as a SUBSTRING, so `OnActivate` was cleared by `OnActivated` and
`ActivateItem` sitting nearby. It matches whole identifiers now, and a module-wide sweep of every
reference file against every identifier in the ported module (`sweep.py`) reports nothing else of
the kind: what it lists is the deliberate absences (reference counting, the script bridge, the UTF-8
helpers) and the renames this port made on purpose (`WidgetStateChecked` to `WidgetStates.Checked`,
`ParseMnemonic` to `Mnemonic.Parse`, `DrawTabCross` to `TabBarDetail.DrawCross`).

**Five suites are ported, 184 cases**, each from the Beef and none invented: TextField (35),
LayoutEngine (41), WidgetBase (33), Menu (30), ItemView (22), StyleManager (23 of 24). The GUI
module's test ledger is down from 921 cases to 737, and `Diligent.GUI.Tests` runs 820 cases green.

**Three of the five needed no engine change at all.** The layout engine's 41 cases, the widget
base's 33 and the menu's 30 passed first time, which is the evidence that those layers were ported
faithfully. The value of the suites is not that everything is broken; it is that nothing else can
tell you which parts are not.

**Offsets are code units, and three TextField cases say so.** The module's header already recorded
the UTF-16 rule; these are the first cases to carry a number that changes with it, so each says in
its comment what the Beef read and why this reads differently: `"a" + e acute` leaves the caret at
2 where the Beef said 3, stepping over `e acute` and the euro sign reaches 2 rather than 5, and a
password's bullet is one code unit wide, so 6px a character where the Beef's UTF-8 bullet was three
bytes and so 18. The behaviour under test (whole characters, grapheme boundaries, a caret that never
splits a cluster) is unchanged.

**The dispatcher's text input surface was missing too**, found by two of the TextField cases:
`WantsTextInput`, `IsTextInputSecret` and `GetTextInputArea`, which is what a host asks to place an
IME's candidates and to know whether to mask what it shows. The EventDispatcher ledger was retired
long ago as complete; this is the second time a member of it has turned up missing (`DragPreview`
was the first), and both times a ported case was what noticed.

**One case is held back, with its reason.** The style manager's twenty fourth puts a new widget at a
freed widget's ADDRESS and checks it inherits none of the old one's style entries. The port keys
those entries by the node object (`Dictionary<Node, ...>`), so a live node is never the same key as
a collected one and the bug the case guards against cannot be written here. That is the third of
this family, beside the element-slot gap and the screen stack's last reference.

**`PoolOf` and `Pool` are internal**, where the Beef's test reached in with `[Friend]`: a case reads
a row pool to say whether a recycled row went back to it.

### `default` is not a struct's constructor, and a tree view showed the wrong tree

The drag and drop suite failed six of its twenty eight cases. Four of them had one cause, and it is
the sharpest thing the suites have found:

```csharp
FlattenLevel(default, 0);           // the port, and wrong
FlattenLevel(new ModelIndex(), 0);  // the Beef's `ModelIndex()`
```

`ModelIndex` is a struct whose fields say `Row = -1` and `InternalId = -1`, and `IsValid` is
`Row >= 0`. **A `default` struct skips its field initializers**, so `default(ModelIndex)` is row 0
with internal id 0 and reads as VALID. The tree view flattened its rows from that index, which the
model read as its FIRST NODE, so **every TreeView showed the first node's children as the whole
tree**, and a drag resting on a closed node found nothing to open. Four sites had it: the flatten
walk, the editing index, and twice in the drop path, where a drop with no item read as a drop onto
row 0.

**The port already knew.** `ModelDrop`'s own comment says, in the file this bug sat in:

> Invalid by default, which is the end of the top level. The Beef wrote `= .()` here, and that runs
> ModelIndex's constructor: without this, C# would zero the row and the drop would read as landing
> on row 0.

and twenty lines later the code wrote `ModelDrop drop = default;`, which skipped that constructor.
Knowing a trap and writing the comment is not the same as being caught by it. **A test is.**

This is a whole CLASS of C# porting error, not one slip: any Beef `.()` on a struct with field
initializers becomes `new T()` and never `default`. The module holds no other instance (I checked
every `default` against the struct's initializers), and the sites now say why in a comment.

### Two more, found the same way

**A source that follows the drag itself got a preview anyway.** The Beef:

```beef
if ((mDragPreview == null) && (mDragFollow == null))
    mDragPreview = source.CreateDragPreview(mDragPayload);
```

the port: `m_dragPreview ??= source.CreateDragPreview(m_dragPayload);`. The `??=` is a faithful
translation of the first half of that condition and a silent loss of the second, so a dock panel
dragging itself showed a ghost of itself beside the pointer.

**A file drop delivered no paths.** The dispatcher filled the payload with `List<string>`, which is
what a C# host has, and `DroppedPaths` asked `payload.Value is not List<object?>`, which is what the
Beef's `List<Variant>` became. The two halves of one path, each reasonable, and nothing between them
to notice: every OS file drop reached a target with an empty list. `DroppedPaths` reads both now.

### The suites since

Five more, all from the Beef and none invented: **DragDrop (28), TreeView (14), TableView (13),
Popup (20 of 21), Keyboard (21), Sheets (18)**. With the earlier six that is eleven suites and about
300 cases; `Diligent.GUI.Tests` runs **934 green**, and the ledger is down from 921 cases to 623.

**Where a Beef case drops a reference to make something go, the port removes it from its tree**, and
says so in the case: that is the event the dispatcher listens for either way. Two drag cases do it
(a root gone mid-drag goes through `GUIContext.RemoveRoot`, which is what calls `ForgetRoot`), and
both pass.

**Two more cases are held back**, each recorded with the element-slot gap: the style manager's
address-reuse case (entries are keyed by the node object here, so a freed widget's address cannot be
inherited) and the popup suite's cycle case (a popup that returns home to its own root, which a
collector frees whether or not the reference is strong).

**A verified absence:** the popup suite's last case also asked this of a script's `Popup`. The port
has no scripting, so the case keeps its code half and says in its own comment what it no longer
asks.

### Three more, and the same C# trap a second time

**`Close()` did nothing.** The Beef's `Node.Close()` enqueues the node's removal on the GUI's
mutation queue, so a node can ask to leave its tree from inside a handler; with no queue it leaves
at once. The port's was `public void Close() => m_closed = true;` and **nothing anywhere read
`m_closed`**. A flag, a doc comment that described a removal, and no removal. The node-tree suite's
queue case is what asked.

**Four behaviours were missing from `RouteKeystroke`**, the path every unhandled keystroke takes:

| missing | what it costs |
| --- | --- |
| the chord break-off | `ctrl-k` then an unrelated key ran NOTHING, where the Beef runs `ctrl-k`'s own binding and then the second key |
| the empty-command check | a key unbound in this context read as a match, so it stopped rather than going on to navigation |
| the focus-path handler walk | a `menu.*` key on a bar with no menu open was swallowed instead of passing on |
| the disabled-command rule | a disabled command with a handler no longer took its key |

The whole tail of the Beef's method was absent and the port's read as a complete, tidy function. Two
keymap cases found the first; the rest came with reading the reference beside it.

**`CommandEvent`'s field initializers never ran**, which is `default(ModelIndex)` again in another
shape. A C# struct runs its field initializers only from a constructor it declares, and
`CommandEvent` declared only `CommandEvent(string)`, so `new CommandEvent { Id = "go" }` left
`Phase` at zero, which is Capture. **Every bubble command handler sat out an event made that way.**
The engine's own `RunCommand` sets every field by hand and so never noticed; a NodeTests case did on
its first run. It declares `public CommandEvent()` now.

**A sweep for the rest of that class of bug** (`structinit.py`: every struct in the module with
field initializers, and whether it declares `public T()`) reports these two and nothing else. Both
are fixed, and the rule is in each one's comment: **a Beef `.()` on a struct with field initializers
is `new T()` in C#, never `default`, and the struct must declare `public T()` for either to mean
anything.**

### Seven more suites

**Keymap (12 of 17, the other five already ported), Navigation (17), Routing (17), EventDispatcher
(16), StyleApplier (17), IncrementalFrame (17), Sheets (18), Node (17 of 18), NodeTree (19 of 21).**
With the earlier eleven that is eighteen suites and about 480 cases ported this session;
`Diligent.GUI.Tests` runs **1066 green**, and the GUI test ledger is down from 921 cases to 486.

**Four cases are held back now**, each for the element-lifetime family: the style manager's
address reuse, the popup's return-home cycle, the node suite's freed parent, and the node tree's
reference count. A fifth, the node tree's weak-reference case, is held for the element-slot gap
itself.

**One case keeps its divergence in its own body rather than being held.** The node tree's action
case ends by taking a node out of its tree: the Beef's node was then freed and its action went with
it, while here an action's weak target still resolves, because nothing frees a table slot. The case
says that in a comment and then checks what the port does promise, which is that
`RemoveAllActionsFromTarget` drops it. A held-back case records a question the port cannot answer;
this one the port answers differently, and the difference is worth having in the test rather than in
a list.

### Direction, theme and the six suites after them

**Direction (15), Theme (15), TextEditModel (13), Effects (12), PopupWidgets (12), TextArea (5),
TextWidgets (12).** The GUI test ledger is down to 419 cases of 567, and `Diligent.GUI.Tests` runs
**1150 green**.

**Two more missing overrides, found by the direction suite.** A right-to-left locale mirrored
nothing, because `SceneRoot` never overrode `ContextRightToLeft`: the base returns false, so every
node below it laid out left to right whatever the localization said. And a menu bar's buttons stayed
left-aligned in an RTL locale, because `MenuBar` had neither `OnLayout` (which mirrors the bar's
buttons) nor `OnSizeChange` (which relays out after a resize). Both are the same shape as the three
`ItemView` overrides: a missing `override` compiles, runs and answers wrongly through the base, and
nothing but a test for the behaviour itself can see it. `sweep.py` now reports a Beef override whose
C# counterpart is absent for a whole module at a time, and it reports none left in Diligent.GUI.

**Where the mock font's pixels move.** The font in these suites measures a CHARACTER at 6px where
the Beef's measured a UTF-8 BYTE. For ASCII text nothing changes, and most cases carry the Beef's
numbers unaltered. Three places are not ASCII: the password mask (a bullet, three bytes in the Beef
and so 18px wide, one code unit and 6px here), an `e` acute in a field being clicked past, and the
caret offsets the text-edit model reports. Each such number is recomputed in code units with a
comment saying what the Beef read and that the behaviour under test is unchanged. This is the same
rule the `TextEditModel.cs` header states, reaching the tests.

### The GUI test ledger closed, but for two roots

**Thirty-nine more suites.** PopupWidgets (12), TextWidgets (12), TextArea (5), Command (7), Dispatch
(11), SimpleWidgets (11), Tooltip (11), TextLayout (15), MediaQuery (6 appended), TweenAction (7),
ListView (10), Leave (9), Enter (8), Mirror (9), StyleEngine (9), Binding (8), SceneRoot (8),
SortingProxyModel (1 appended), StyleCore (8), NodeDraw (7), BoxStyle (7), Buttons (11), Markup (11),
ImageWidget (10), MenuBar (10), ItemViews (8), Translation (8), MarkupLoader (8), BorderImage (7),
Culling (7), Widget (6), LabelButton (6), Context (6), Back (6), FontSelection (6), FontFallback (5),
Gesture (6), OverflowWrap (6), ColorFunction (3), BackgroundLayer (3), Damage (3), Calc (1 appended),
InputKind (5), AutoDirection (4), FrameStats (4), Inheritance (5), PopupKeyboard (4), Import (1),
Service (1), NamedEvent (1), Inert (2), FontFace (2), StyleSelector (4 appended), Tween (3 appended),
Button (1 appended), DebugOverlay (6), AccessibilityTree (6), ItemAccessibility (6), MarkupCoverage
(5), Element (2 appended).

`Diligent.GUI.Tests` runs **1501 green**, and the ledger is down from 567 cases to **sixteen**, all
of them held for one of two roots:

- **The element-slot gap**, which nothing in the port closes: a node is never freed, so a weak
  reference still resolves, a slot is never reused under a new generation, and nothing counts
  references. Twelve cases wait on it: ElementTests' four, NodeTree's two, Transition's two, and one
  each in NodeTests, PopupTests, StyleManagerTests and TweenTests.
- **The value description the table generator does not emit**: an enum's cases, a value struct's
  marked fields and a list's thunks, read only by GUI.Toolkit's inspector. GuiReflectTests' four
  wait on it.

**Where a case met that gap in its tail rather than its whole point, the divergence is in the case.**
Five do now, each saying what the Beef read and what the port promises instead: the tween action's
target leaving the tree, a queued binding whose node is detached, a tween of a node out of its tree,
a part-built widget's reference count, and a menu bar's hold over its cleared menus. A held-back case
records a question the port cannot answer; these the port answers differently, and the difference is
worth having in the test.

**A twelfth real engine bug, and the fourth missing override.** `SceneRoot` never overrode
`FrameStats`, so `Node.FrameStats` walked to a root and got `Parent?.FrameStats`, which is null
there: every style pass under every root wrote its `StyleMs` and `Restyled` into nothing, silently.
The frame-stats suite's first case found it on its first run. The Beef's SceneRoot has
`public override FrameStats => mFrameStats`; the port has it now.

**Two suites were renamed to tell the truth.** `TextLayoutTests.cs` and `AccessibilityTests.cs` held
hand-written cases standing in for Beef suites that could not come over yet. Both of those suites
are ported now, so the stand-ins became `TextGeometryTests` (the caret and selection arithmetic over
layouts built by hand) and kept `AccessibilityTests` for the model alone, with the Beef's two
accessibility suites landing as `AccessibilityTreeTests` and `ItemAccessibilityTests`. Each file says
which is which, so neither set is ever ported twice.

**What the markup cases were waiting for was a fixture, not the loader.** Several suites said a case
was "held back on the markup loader"; the loader was ported all along and `MarkupFixtures` was not.
With it in place, eleven suites' markup cases came over with no engine change at all.
### A node's end of life, the value description, and the last sixteen GUI cases

The two roots the GUI ledger was held on are closed, and `Diligent.GUI.Tests` runs **1517 green**
with **nothing held back**: every one of the Beef GUI suite's 567 cases is ported, and
`Code/Foundation/Sedulous.GUI.Tests` is gone. `Sedulous.GUI` itself is gone with it:
`GuiReflect.bf` was the last file kept in the module, held for the value description, and nothing
of it is unported now.

**A node's end of life, which the port had never answered.** The Beef freed a node when its last
reference went, and `Node.~this()` freed its element slot. The port retired reference counting,
and nothing took that job over: `ElementTable.Free` was **dead code**, the slots held their nodes
**strongly**, and so

- `Element<T>` could never report a node gone, nor an `ElementRef` resolve to null,
- a slot was never reused, so a generation never advanced,
- `StyleManager.SweepGone` swept nothing, and its cache grew with every widget ever styled,
- every node that ever took a reference was pinned for the life of its GUI.

The type's own header said the slots were weak. They were not. Twelve cases waited on this.

**Identity is answered by the collector, and the deterministic end by `IDisposable`.** Two halves,
because they are two questions:

- `ElementTable` holds each node in a `WeakReference`, and `Take` reclaims the slots of nodes the
  collector has taken before it grows the table (`ReclaimCollected`, which nulls the dead target,
  bumps the generation and pushes the slot on the free list). A node nobody holds reads as gone
  without anyone saying so, which is what a collected language promises and what the comment
  claimed.
- `Node.Dispose` is the deterministic end, in `Core/Node.Lifetime.cs`: it detaches from its parent
  (so the dispatcher drops hover, press, focus and popups), disposes its children, clears its
  bindings (the scheduler holds those, not the node), drops its actions from the manager and frees
  its element slot. `SceneRoot` adds its dispatcher and leaves its context; `GUIContext.Dispose`
  disposes its roots, then closes the table; `EventDispatcher` became disposable for the one Node
  it owns, the drag layer, which it also disposes at the end of a drag.

**Removal is not death, and Dispose is not wired into `RemoveChild` or `Close`.** Reparenting and a
combo box reopening its dropdown both depend on a node surviving its removal, which the Beef got
from the refcount staying above zero. The caller says which it means, and the node-tree case says
both halves of that sentence.

**Three of the five in-case divergences are gone**, now that the port has the verb they were
missing: the tween action's target, the queued binding and the pausing tween all assert what the
Beef asserted, through `Dispose` where it dropped the last reference. Two remain, both about a
count the port does not keep: a part-built widget's reference count, and a menu bar's hold over its
cleared menus.

**Where a case turned on a widget landing at a freed widget's ADDRESS** (StyleManager's twenty
fourth, half of Transition's sweep case), the premise cannot arise: entries are keyed by the node
itself, and a reference is not reusable. Each asks instead the sentence that half was guarding, and
says so in the case. The popup case is the same shape from the other side: it guarded against a
cycle through the root, and a cycle is collected here, so it asks what the weak record still buys,
which is the identity of a home that has gone.

**The table generator's value description.** `GuiTableGenerator` emitted the table and its
properties and nothing of what a value is beyond its type. It emits all three now, recursive to
the Beef's `cMostDepth` of 6:

- an **enum's** cases, by name and value, in declared order;
- a **value struct's** `[GuiProperty]` fields, with their marks and their own value description;
- a **List's** count, element read and write, insert, remove and move thunks, its most, its
  element's own description, its element table for a list of reflected objects, and the tables of
  the types a `[GuiList]` names.

One difference runs through all of it: the Beef passed `System.Variant` and read a struct through a
`void*` to a copy, so a field setter wrote through the pointer. Here a value is `object?` and a
struct arrives **boxed**, so a field setter unboxes, writes the field and boxes back into the same
`ref object` (which is why `GuiFieldSetter` takes one), and a list of values coerces through
`GuiValue.TryCoerce`. A string field needs no special case: the Beef's `String` was mutable and had
to be written in place, and C#'s is not. `new T()` and `default(T)` are distinguished as the Beef
distinguished them, so a struct DECLARING a constructor taking nothing has its field initializers
run when a list makes an element.

The generator's own suite gained four cases over the emitted text, which is where the port's own
decisions are checked rather than the Beef's: an enum's cases and nothing at all for a value that
is only its type, a struct field written through its box and an object field not written at all, a
list's most beside its element type with `default(T)` or `new T()` as the element's type is made,
and a list of objects taking what an add made with the tables it can make.

With it emitted, `GuiReflectTests`' last four cases came over, the `AnnotatedKnob` fixture went back
to the Beef's shape (`KnobMode`, `KnobDetent`, `Stops`, `Children`, `Detent`, `Detents`, `Modes`,
where the port had stood a plain `float Span`), and `AMembersAttributesRideInItsRecord` got back the
line it had dropped: a value that is only its type carries nothing more.
### The first two GUI satellites after VFS and Gamekit: Shell and Hosting

With the GUI module itself complete, the satellites go in dependency order, and these two are the
bottom of it: `GUI.Shell` is the platform input bridge, `GUI.Hosting` the host on the graphics
device, and Hosting depends on Shell as Docking and Viewport depend on Hosting. Both are ported
whole, their `.bf` gone, their suites green (31 cases each, the Beef's 30 and 31), and the two new
projects and their two test projects are in the solution.

**Nothing in the engine turned out to be broken this time.** The GUI module's port found twelve
real bugs, each silent to the compiler; these two found none. Every case passed on its first run
once it compiled, which is what a faithful translation of a layer whose dependencies are all
already ported and tested should look like, and it is worth recording that the number is
sometimes nought.

**What the port did trip over was its own earlier divergence.** `new WindowSettings()` is not the
Beef's `WindowSettings()`: a C# struct's field initializers do not run for a defaulted value, so
the port had added `WindowSettings.Create()` and recorded it. A hosting case asked for a second
window with `new WindowSettings()`, got a window of no size, and failed on a frame that was never
valid. The lesson is in the row: a defaulted struct is the zero, and a port of Beef test code must
read every `.()` as a call to `Create()` where the struct declares one.

**And one ambiguity the engine already knew about.** `ShaderStage` is two different enums, the
RHI's and the shader system's, so `VgShaderLibrary` writes out the one `GetVariant` takes. The
shader system's own header says the same thing about the same pair; the fifth name this port has
had to disambiguate is now a sixth place that spells one out.

**The hosting module is five pieces, not one.** The Beef's eight files became nine C# ones: the
window host (split into the host, its windows, its frame and its input, as the engine splits a
type that large), the window payload, the GPU picture baker, the shelf packer it places pictures
with, the offscreen target, the pass renderer, the hosted content seam and the shader set. The
atlas, the retired multisampled targets and the hosted contents are the parts with the most
behaviour per line, and the suites cover each: a full atlas packed anew round the pictures asked
for lately, targets that follow the backbuffer rather than the window and are freed only when the
frames in flight are done, and content bound to the renderer of whichever window its node is in.
### The GUI sandbox, begun: the parts that need no unported satellite

`Samples.GUISandbox` is the GUI's own sandbox, 7,147 Beef lines across 13 files, and it names eight
of the nine GUI satellites. Three of its files need none of what is still Beef, so they are ported
now and the rest of the sample waits:

- **NarrateBridge** (85 lines): the bridge the narrate flag speaks through, a screen reader read
  aloud to the console, with the sweep's counting logger beside it.
- **SpinningCube** (290): a cube drawn through RAW RHI into a viewport's offscreen targets, which
  is the one contract it exists to exercise: a UI panel hands out a colour target, a depth target
  and an encoder, and something outside the UI draws into them.
- **StressPage** (288): the worst case the GUI's performance work is measured on, built at a load
  from 1 to 20: four hundred rows a load, text in four sizes with rich runs, every box effect, a
  hundred and fifty animations, a list and a table of 100,000 rows, five hundred levels of nesting,
  and the generated rules the cascade matches against.

`Diligent.Samples.GUISandbox` was a LIBRARY at this point, not the program: the spine
(`GUISandboxApp`, `Program`, `SandboxChecks`, `SandboxHosts`) waited on GUI.Docking, GUI.Code and
GUI.Toolkit, and on the scripting satellites that are out of scope. (It became the executable on
2026-12-10, without the scripts: the entry at the end of this log.)

**The editor mock is not wanted**, so `MockTypes` stays in Beef with the Docking and Toolkit panes
it feeds, as do `EditorMock`, `LampSource`, `ReflectedCamera`, `SandboxToolkit` and `CodePage`.

Two divergences in what came over. `SweepLog` takes a FINISHED MESSAGE: the Beef's `ILogger.Log`
took a format and its arguments, and the port's `Write` takes the text, which is all a logger that
only counts ever needed. And the stress page's models are not deleted by hand: the Beef's
destructor deleted the list and table models after the views that read them, and here the collector
takes them once those views have gone, so the comment about the order is all that remains of it.

### GUI.Docking, the largest satellite, and the one place a C# lifetime rule bit

`GUI.Docking` is 4,893 Beef code lines and 3,282 test lines across seven files and eight test
files, and it is docking WHOLE: the layout as data, its serialized document, the controller over
it, the widget that shows one surface, the area that puts the floating surfaces over the main one,
and the bridge that opens those floats as OS windows on the GUI's host. It is ported whole, its
`.bf` gone, and all 77 cases of the Beef suite pass.

**The order was the module's own note, and it paid.** DockLayout first, with its 13 cases (one of
them 4,000 random operations against the invariants under five seeds, twenty thousand operations in
all): a layer of pure data, verified before a single widget existed. Then the document, whose six
cases passed on the first run INCLUDING their assertions on the saved text itself
(`<u32 name="version">1</u32>`, and the node counter reading 8), which says the XML this port
writes is the Beef's byte for byte and that the layout numbers its nodes in the same order. Then
the controller, the space with its 14 cases, the drops with 13, the keyboard with 7, the area with
21 and the host windows with 3.

**One failure, and it was the port's own lifetime model.** The Beef destroyed a float's dock space
the moment its surface went, and that destructor took the space out of the controller's views. C#
has no such moment, and disposing the space instead would cascade Dispose into its pages and end
the panel CONTENT the controller owns and lends out, so the area calls a new `StopShowing()`. The
first version of that call also cleared the space's controller, which looked tidy and took two area
cases down with a null reference: a move that empties a float asks the space it has just removed
from the views where the panel landed. The Beef's space, alive until the edit returned, could
answer; so this one keeps its controller and only leaves the views. The rule the whole satellite
settled on is in the row: a widget the space lets go is removed from its parent and dropped, never
disposed, because removal is not death in this GUI.

**Nothing in the engine was broken by it.** As with Shell and Hosting, every case passed on its
first run but the one above, which was a divergence of the port rather than a bug in the engine or
the Beef. The GUI's widget layer carried the whole satellite without a change: splitters, tab
bars with their torn tabs and list grips, menus with their sub-menus and disabled rows, drag
payloads, keyboard drags and the CSS tokens the bands read all behaved as the Beef's tests expect.

**The visibility the Beef had to ask for, C# had to be told.** `TabBar.DraggedTab` is internal to
the GUI module, which the Beef reached with `using internal Sedulous.GUI`; here Diligent.GUI gained
an `InternalsVisibleTo` for Diligent.GUI.Docking, which is the same statement in C#'s terms. And
the test namespace is `DockingTests`, not `Docking.Tests`, because the module's free functions and
constants live in a static class called `Docking` and a namespace of that name would shadow it.

### GUI.Code: the code editor, and the encoding question it settles

`GUI.Code` is 6,617 Beef code lines and 2,222 test lines, and one of its seven files, `CodeEditor`,
is 4,150 lines on its own: the largest single file this port has translated. It is ported whole,
its `.bf` gone, and all 77 cases of the Beef suite pass, every one on its first run.

**The encoding is the interesting part.** The Beef's document counts columns in UTF-8 BYTES, and
the code is full of that: `(b & 0xC0) == 0x80` to step off a continuation byte, `IsNameByte`,
`ByteColumn`, a comment that `é` is two bytes. This port decided long ago, when Fonts came over,
that text is UTF-16 and TextSegmentation's offsets are code units; the document, the tokenizer and
the editor now say the same thing in that unit, and the one case that measured the encoding is
written with an emoji, which is two UTF-16 code units where `é` is one. Nothing else in the suite
noticed, which is the point: every other case asks about boundaries, not about bytes.

**The sandbox's language definitions are the strongest check in the satellite.** Five of them
(AngelScript, Luau, HLSL, XML, CSS) plus the dialogue plugin's are read from `Data/Editor/Code` by
the engine's XML serializer and tokenized against the Beef's exact expected runs, down to
`punctuation:); punctuation:}` in a CSS `var()` call. That one case exercises the optional-field
reader, the rule matcher, the context stack, the long-bracket levels and the word tables at once,
and it passed without a change.

**Nothing in the engine was broken by it.** As with Shell, Hosting and Docking, the failures were
all mine and all at compile time: a `Placement` struct returned by value, a popup callback, a
`uint.MaxValue` cast that C# refuses as a constant, and a document search half I had simply not
written yet. The GUI carried the rest: rich text markup for the token colours, the tab-stop
layout, the keymap's text commands, popups that keep the focus where it was, and the clipboard.

### GUI.Toolkit: the inspector, the timeline and the node graph, and `default` a third time

`GUI.Toolkit` is 17,186 Beef code lines and 8,359 test lines, the largest satellite by both
measures, and it came over whole: twenty source files to twenty eight, sixteen test suites to
sixteen, and all 183 cases of the Beef suite green. Two of its files are of the size the code
editor was: `GraphView` at 2,852 Beef lines and `ReflectedSource` at 2,528, and each is split here,
the graph view into its parts, layout, input and drawing and the reflected source into its rows,
its values and the source itself.

**The registration cycle decided the order.** The property grid registers the default editors in
its constructor, and those defaults include the curve and the gradient editors, which stand on the
curve view, the gradient view and the time axis. So the curve family was ported before the grid was
closed, with one missing symbol as the only error between them, rather than stubbing an editor and
coming back to it.

**The reflected source is the module's point, and the generator had already done its half.** The
value description landed days before this, and the suite that reads it is this one: an application's
reflected type as rows, each of its kind with the attributes an inspector reads, a Quaternion shown
as Euler degrees, a value struct and a node a property holds as groups of their own rows, lists of
values and of objects with an add by type, an HDR colour as a colour and its stops, references by
their Guid through a shape the application supplies, and every commit told as one change its text
format writes and `Restore` reads back. All 23 of its cases passed on their first run, which is the
strongest word yet on the generated tables.

**`default` is not a struct's constructor, a third time, and the graph view is where it bit.** The
layout asked each node widget to measure itself with `widget.Measure(default)`, which looks like the
Beef's `LayoutConstraints()` and is not: `LayoutConstraints` carries its `Unbounded` maximum and its
negative percent base as FIELD INITIALISERS, and a C# default struct runs none of them, so every
node measured into no room at all. Four cases found it, all in the graph view and all of them
geometric: a right-to-left node's output column eight pixels past its own right edge, a box
selection that selected nothing, and a link and a relink that were never made. One word fixed all
four, and the same `default` in the breadcrumb bar's path measurement went with it, before a
case had reached it. The trap is recorded twice above already; it is worth saying that it does not announce itself
as a layout bug.

**The breadcrumb bar leaves one check behind**, the only one in the module: the Beef kept the
segments while the path field's own context menu was open, and the GUI's text editing has no context
menu ported yet. Everything else that looked like a gap was mine, and all at compile time: a slider
field read by its own callbacks before it was built, an `OnDrawAbove` that was not public, and a
handful of names the GUI had moved since the Beef (`TextHAlign`, `PartStyle`, `ModelIndex.Make`,
`Events.KeyModCtrl`, `CoreMath.ToYawPitchRoll`).

### Profiling.GUI: the profiler's views, and a module that needed nothing fixed

`Profiler.GUI` is 3,799 Beef code lines and 1,083 test lines, and it came over as
`Diligent.Profiling.GUI`: nine source files to nine, five test files to five, all 26 cases of the
Beef suite green, and every one of them green on its first run of the suite. Nothing in the GUI, in
`Diligent.Profiling` or in the generator had to change to take it, which is the first satellite
that can be said of.

**What the port had to decide was shared state, again.** `ProfileFocus` and `FrameAxis` were
`RefCounted` and each view took a reference of its own. The toolkit's `TimeAxis` had already
settled this: they are ordinary objects the views join and leave. The views are unchanged in how
they use them, and the suites, which make a focus and an axis and hand them to several views, read
the same as the Beef's.

**The `Padding` trap caught the overlay.** `ProfilerOverlay` declared `cPadding` and `cMargin`, and
a C# constant of either name on a `Node` hides the layout property of that name rather than
colliding with it, so the compiler reports it and the port renames them `PanelPadding` and
`PanelMargin`. The same reading had already renamed the node picker's width in the toolkit. A
constant whose name a base class also uses is worth looking for when a widget comes over.

**The histogram's `Bins` had to give up its name.** `ScopeDetail.Summary` held `Bins` (the counts)
beside a `cBins` constant (how many), which C# cannot have in one type: the counts are `BinCounts`
and the constant keeps `Bins`, which is what the view and its test case talk about.

### The GUI sandbox, finished without scripting: a window to look at the GUI in

`Samples.GUISandbox`'s spine is ported, so the port has its first windowed C# application: the
seven files that came over whole are 5,240 Beef lines (`GUISandboxApp` 1,371, `SandboxToolkit`
1,018, `LampSource` 1,095, `SandboxChecks` 693, `SandboxHosts` 602, `ReflectedCamera` 296 and
`Program` 165), and `CodePage`'s editor half came with them; the sample is 7,926 C# lines over
twelve files, the three that came over earlier included. It builds, it runs, and its own checks run with it. Until now every
line of the GUI, the toolkit, docking, the code editor and the inspector had been proved by xunit
alone, which asserts geometry and state and never opens a window.

**WHAT IT LEAVES OUT, which is the user's own decision carried through.** The pages' AngelScript
(`pages/<id>.as`) does not run, the game menu (`Data/Samples/UI/showcase`, a script's screen
through the gamekit) is not built, and the editor mock stays in Beef. So `--showcase`,
`--menu-call`, `--editor-mock` and its `--mock-*` flags are gone, the sweep ends with the pages
rather than opening the menu, and the game-menu page's button answers with a toast that says where
its screen went. `CodePage.bf` keeps its script half, trimmed, as the Gamekit's one held-back case
does: the check that compiles the script, the compiler's messages as diagnostics, and the
completion and hover over the API a backend binds. Everything else is here, the checks included.

**THE TWO CHECKS THAT ANSWER WITHOUT A HUMAN BOTH PASS.** `--mirror-audit` lays every page out left
to right and then right to left and asks where each widget stands: 1,155 widgets, 0 misplaced.
`--sweep` shows each page, hovers, clicks and right-clicks every widget of it and walks each page
by Tab, the arrows and the pad, with a logger beside the application's that fails the run on any
warning: 701 steps, exit 0. That is the whole GUI, the toolkit's grids, graphs, clip and bars, the
dock space, the code editors and the inspector, driven by real input in a real window on DX12 with
the debug layer on.

**THE IMAGE TESTS DRAW, AND ALL TWENTY DIFFER FROM THE BEEF'S PICTURES.** Every page drew offscreen
at 960x720 on a fixed clock and was compared with its reference in `Data/Tests/GUI/Images`: 20
pictures, 20 failures, each differing in 1.2% to 1.6% of its pixels (7,964 to 10,799 of 691,200)
with a largest channel difference of about 204. The differences are not spread evenly: in the
viewport page's diff, 3,149 of 7,976 red pixels lie in the top 40 rows and 5,331 in the left 160
columns, which is the shell's header and its sidebar, and the rest sit on text. Both are on every
page, which is why every page differs by about the same amount. So this reads as TEXT being
rasterised a little differently from the Beef's run rather than as any page being wrong, and the
pictures are at `build/gui-images/` with a diff beside each one. The references are pictures the
Beef engine drew: whether they are re-approved (`--approve-images`) is the user's call after
looking, and nothing here has been re-approved.

**NOTHING IN THE ENGINE HAD TO CHANGE TO RUN IT**, which is the stronger half of the result. The
failures were all mine and all at compile time: `Action` and `MouseButton` and `KeyCode` each
ambiguous between two namespaces the sandbox uses at once, a command handler that takes `ref
CommandEvent`, `Image` being a namespace as well as a widget, `Node.GetChildAt` handing back a
`Node?`, and a helper of mine that an over-eager regex made call itself. Two findings came out of
running it: the string table under `Data/` is the Beef's own artefact, so the sandbox re-stamps its
type id as it reads, exactly as GUI.Fuzz.Tests does and for the reason open question 5 gives; and
`Samples.Common`'s `FlyCamera` was not ported at the time, so the sandbox carried its own copy
for the Viewport page; the library is in now (Block 10) and the sandbox reads the camera from it.


## Two engine faults a browser found

Neither is the web's fault and neither was the port's translation: both had been waiting for a
host that exercised them.

**ConsoleLogger could not write in a browser.** `WriteFormatted` reads and sets
`Console.ForegroundColor`, which throws PlatformNotSupportedException on browser-wasm, so the
FIRST log line any web host wrote took down whatever was logging. It surfaced as
"Arg_PlatformNotSupported" out of `WebGpuBackend.EnumerateNow`, which made it look like a graphics
fault. The browser samples had never installed a logger before, so `Current` was null and nothing
wrote; the moment WebScene installed one, the engine could not report anything at all, including
the line that would have said the device was adopted. Colour is skipped in a browser now, whose
devtools console colours by level itself.

**A missing native library aborted startup.** `AudioEngine` already degrades to headless when
there is no playback DEVICE, but a browser build with no miniaudio linked has no BACKEND: the
first call throws DllNotFoundException("miniaudio"), which headless does not help with, since it
still creates a native engine. `AudioSubsystem.OnInit` let it escape and the host died. The
engine now treats no backend as its own state: logged once, silent, handles valid, which is what
the headless path already promises callers. The library itself is linked now (decision 41), so
this is the guard rather than the fix, and it covers every other dependency a host forgets.

## The browser hosts, and what it took to run one

Moved here from the summary table, where a run of replacements had appended it to a
cell. The order is the order it was found in.

A RACE THE BATTERY FOUND IN THE EDITOR'S PROPERTY SOURCE, and it is the port's own: the two
LAZY caches behind a property read, `Creatable` and `TypesByName`, were plain Dictionaries
written during the read by whichever thread built a grid. Two suites building pages at once
corrupted one, and the throw landed in an unrelated page's constructor
(`Diligent.Editor.Audio.Tests.SoundCuePageTests`, "Operations that change non-concurrent
collections must have exclusive access"). Both are now ConcurrentDictionary; the three
registries beside them stay plain, being filled once at startup by the thread that registers.
A case reads one cold type from eight threads behind a barrier, so they all miss and insert
together: with the fix reverted it throws that same exception at that same line on every run.

ASYNCIFY OVER MONO IS ANSWERED, AND THE ANSWER IS NO, not with the toolchain as it stands.
The browser entry compiles and links: every object, the emdawnwebgpu port and the whole Mono
runtime reach the link, and it dies in the step AFTER, where emcc hands the module to
binaryen. `wasm-opt --asyncify --pass-arg=asyncify-asserts` over `dotnet.native.wasm` exits
3221226505, which is 0xC0000409, Windows fail fast on a stack cookie: wasm-opt itself crashes
instrumenting a module that size, rather than reporting anything about the module. Nothing in
the engine's code is implicated, and the flag is not optional either, `YieldToEventLoop`
calling `emscripten_sleep` being the only way a WebGPU future resolves on the web.

      The ways out, none of them tried yet beyond the first: a Release link, whose rsp drops the
      asserts pass and so gives binaryen much less to do; `-sJSPI` (emscripten 6.0.3 here, where
      ASYNCIFY=2 is deprecated in its favour), which suspends through the browser's promise
      integration and runs no whole module transform at all, but wants its suspending exports
      named and a Chrome new enough to ship it; or `ASYNCIFY_ONLY`, naming the frames that can be
      on the stack at a yield, which is the engine's whole app to RHI depth and so the last
      resort. The WGSL pack itself is fine and the staging target works.

      A DEV TREE GAP FOUND COOKING THAT PACK: `ShaderPackCooker.ConfigureTools` looks for naga and
      tint BESIDE THE EXECUTABLE, which an export stages and a `dotnet run` does not, so the cook
      failed on all 95 files with "no naga binary was configured". Copying the vendored
      `Bin/Naga/bin/win-x64/naga.exe` and `Bin/Tint/bin/win-x64/tint.exe` next to the tool's
      output cooked it: 225 variants, 2.9 MB, header DSPK version 4. Worth a fallback to the
      vendored paths when nothing sits beside the executable.

      AND THE TREE DID NOT BUILD IN RELEASE AT ALL, which is what the first of those found:
      `RenderSubsystem.RetainedMeshes.Syncs` and `.Warned` are debug diagnostics whose only writes
      sit under `#if DEBUG`, while the fields themselves were declared unconditionally, so a
      Release build has two fields nothing assigns and this tree compiles warnings as errors. The
      fields and the checker that reads them now live under the same guard as the call site, and
      that ONE site was the whole blocker: the solution builds clean in Release now, and Debug is
      untouched (Engine.Render.Tests 121 pass).

      THE BROWSER ENTRY LINKS AND ITS SITE SERVES. Three more things had to be found to get
      there, none of them guessable and each now in the project's own comments:

      - `-sJSPI`, NOT the Beef's ASYNCIFY, and the Beef's `ASYNCIFY_STACK_SIZE` with it.
      - AOT HAPPENS ON PUBLISH, AND PUBLISH REFUSES DEBUG ("AOT is not supported in debug
        configuration"). RunAOTCompilation is load bearing here (decision 25: the interpreter has
        no trampoline for the function pointers Shell.Web hands the browser), so a Debug build
        links but cannot run, and `dotnet publish -c Release` is the only usable artefact for any
        of the browser samples.
      - THE PRELOADED PACKAGE IS NOT A STATIC WEB ASSET. emcc emits `dotnet.native.data` beside
        the module and the generated loader fetches it through `locateFile` under that exact name,
        while the asset pipeline knows nothing about the file: the first publish served a page
        that would boot, find no package and fail to open `Data/.dataroot`. Two copy targets put
        it at `_framework/dotnet.native.data` for build and for publish, and a plain copy at that,
        since fingerprinting it would break the name the loader asks for.

      Served from the publish folder it answers: index 200, the package 200 at 3,125,501 bytes
      (the 2.97 MB pack, the 159 KB font and the marker), the module 200.

      AND THEN IT DOES NOT RUN, neither this scene nor the triangle, and the reason is not in the
      engine's code. The engine blocks on WebGPU futures (WebGpuApi.PumpUntil calls
      YieldToEventLoop, which calls emscripten_sleep, because every future on the web resolves
      from a microtask and a microtask cannot run while wasm spins), so the module needs a
      SUSPEND MECHANISM. On .NET 11 all four states were measured in a browser, each failing for
      its own reason:

      - NO FLAG: links, and the page aborts inside `_emscripten_sleep` the moment the adapter is
        requested. That is the stub emscripten links when nothing provides suspension.
      - ASYNCIFY, defaults: does not link. .NET 11 compiles with the NEW wasm exception handling,
        and binaryen's Flatten pass, which asyncify requires, does not handle those instructions:
        wasm-opt dies "unexpected expr type / UNREACHABLE executed at src/passes/Flatten.cpp:231",
        exit 0xC0000409. Reproduced by hand on a module built with nothing but the defaults.
      - ASYNCIFY with `WasmEnableExceptionHandling=false`: LINKS, that switch dropping the new EH
        and the AOT compiler's flag with it, and then Mono's own startup fails. Asyncify
        instruments every wasm export with a JS wrapper (`instrumentWasmExports(wasmExports)` runs
        before `assignWasmExports` in the generated loader), so .NET's cwrap reports "argument
        count mismatch for mono_wasm_load_runtime" and `WebAssembly.Table.set()` then refuses a
        JS function where a Wasm function object is required.
      - JSPI: links, and throws "trying to suspend without WebAssembly.promising". emscripten
        wraps only the exports matching /^(main|__main_argc_argv)$/ while .NET enters managed code
        through `mono_wasm_invoke_jsexport`. Naming that in JSPI_EXPORTS would hand its
        synchronous caller in dotnet.runtime.js a Promise and break the interop protocol, and
        there is no JSPI support anywhere in .NET 11's wasm packs.

      WHY THE BEEF'S WEB BUILD WORKED AND THIS ONE DOES NOT, which is the whole of it: the Beef
      compiled straight to wasm with NO MANAGED RUNTIME in the module, so asyncify instrumenting
      every export cost it nothing, nothing ever reading those exports back out. Mono does read
      them back out, and installs them in function tables. This is a consequence of the port's
      move from Beef-to-wasm to .NET-to-wasm, not a regression in ported code, and it would have
      surfaced on whichever web sample ran first.

      THE DECEMBER ARTEFACT ITSELF ABORTS, which is what finally settles it. That build was made
      HERE and copied to the Linux box, which only ever served it; re-served from it over HTTPS, a
      secure context, with its loader patched by hand, it aborts in `_emscripten_sleep`, the same
      native loader file by content hash as a no-flag build here. So the triangle has NEVER
      rendered: the build was always going to abort once it reached the runtime, and in December
      it never did, main.js's navigator.gpu guard turning it back because the only way it was ever
      viewed was plain http to a LAN address. The abort is the no-suspend stub rather than the
      binaryen Flatten crash, so it is a property of the build and not of the machine serving it.

      AND A SPIKE HAS NOW PROVED THE WAY OUT, `Spikes/WebTriangleJsDevice`: a triangle renders in
      Chrome, from localhost, on this same 11.0.1 pack, with NO ASYNCIFY, NO JSPI and no
      emscripten_sleep anywhere in the module (`instrumentWasmExports` appears zero times in its
      native loader). JavaScript awaits requestAdapter and requestDevice and passes the device as
      `Module.preinitializedWebGPUDevice`; managed code takes it through emdawnwebgpu's own
      `emscripten_webgpu_get_device()`, which imports that JS object into the C handle space. There
      is no future to wait on, so suspension never arises.

      AND THE PER FRAME PATH HOLDS TOO, which was the half still in doubt: the spike now runs a
      frame per animation frame, past 1,300 frames, re-acquiring the canvas texture and submitting
      against it each time, with no abort and no "Destroyed texture used in a submit". Its loop is
      driven from JAVASCRIPT through [JSExport]s rather than by handing the browser a function
      pointer, which is the other thing worth taking: `emscripten_set_main_loop` is why every web
      host in this tree must AOT, the interpreter having no trampoline for that signature, and
      generated JSExport marshalling needs none, so the spike runs interpreted. It never calls
      runMain either, so no managed Main runs, nothing takes .NET's exit path, and the
      runtimeKeepalivePop assert below cannot arise.

      RELEASING WAS TESTED SEPARATELY, and the answer is narrower than it looks: with all six
      objects released on the frame boundary, the surface texture among them, it ran past 1,800
      frames with no "Destroyed texture used in a submit". That does NOT retire WebGpuSwapChain's
      work done release. The engine's comment names what that protects, "the startup race that
      silently killed the one shot IBL env bake, and every resize's reconfigure", and the spike
      submits one plain draw per frame and does neither. A simple frame survives naive release; a
      frame carrying one shot work or a reconfigure is the untested case.

      Two faults found along the way were the spike's own and both are recorded in it: exiting
      from Main with async work outstanding trips `runtimeKeepalivePop` under ASSERTIONS, and
      `wgpuSurfacePresent` ABORTS on the web rather than no-opping, which the engine's
      WebGpuSwapChain already knew and skips. The release run was also nearly read off a stale
      build, exactly as decision 25 warns: four fingerprinted assemblies had accumulated in the
      publish folder and the first grep checked the wrong one. It was redone from a wiped tree
      with the release imports verified in the single served assembly first.

      THE FIRST LAYER OF THE FIX IS IN, RHI.WebGPU only: `WebGpuApi.TryGetPreinitializedDevice`
      asks emdawnwebgpu for the device the page made, `WebGpuAdapter` grows an ADOPTED mode that
      stands in front of such a device (no WGPUAdapter object exists for one, so its info, limits
      and features come from `wgpuDeviceGetAdapterInfo`, `wgpuDeviceGetLimits` and
      `wgpuDeviceGetFeatures`), and `CreateDevice` hands that device over instead of requesting
      one, which is what removes the pump. The backend adopts on web when a device is there and
      says plainly what the page must do when it is not, rather than leaving the abort to speak.
      The host side and the frame loop are the layers after it. A desktop suite can only check the
      off-browser half, which two cases do; the browser half is what the spike proves.

      TWO THINGS LEFT OPEN BY THAT LAYER, both recorded where they live: an adopted device
      installs no device lost route and no uncaptured error callback, both being set at creation
      and this one created in JavaScript, so the page sets them on the GPUDevice it awaited; and
      the adapter handle is null, so `WebGpuSwapChain.PreferredBaseFormat` cannot query surface
      capabilities and falls back to the engine default. The right answer for the second is to ask
      the page for `navigator.gpu.getPreferredCanvasFormat()`.

      WHAT GETS IT RUNNING, AND THERE IS A WORKING REFERENCE FOR IT. An older SDK is NOT the
      answer: 11.0.1 is the pack on both machines. It was a DIFFERENT PROJECT, the user's Assiduous experiment, and its browser backend
      is built the other way round: `webgpu-shim.js` holds the WebGPU objects in index addressed
      tables with C# holding indices, and its `initialize()` AWAITS `navigator.gpu.requestAdapter`
      and `requestDevice` IN JAVASCRIPT, handing managed code a device that is already live. Its
      README says as much, that "the browser backend binds navigator.gpu directly rather than
      loading a WebGPU implementation". Nothing inside wasm ever waits there, so it needs no
      asyncify, no JSPI and no emscripten_sleep, and a readback goes the same way (`fetchReadback`
      is async on the JS side).

      This port does the opposite: wgpu.Net and the emdawnwebgpu port put a C implementation
      INSIDE the module and PumpUntil waits on its futures from managed code. So the fix is to
      move the waiting to JavaScript: resolve the adapter and the device there during
      initialisation, keep buffer map and work done async on that side too, and the synchronous
      pump has nothing left to wait for. That is an engine change to the web tier rather than a
      port translation, which is why it is not made here. The projects are left on ASYNCIFY with
      the exception switch, which is the furthest the current architecture gets.

      TWO LOADER BUGS FIXED ALONG THE WAY, in all three browser samples' main.js: the .NET 11
      loader has no `withConsoleForwarding`, so the call threw before the runtime was ever asked
      to start, and the preloaded package is fetched from the DOCUMENT root rather than
      `_framework`, a withModuleConfig locateFile not redirecting it, so it is published in both
      places.

      AND NONE OF THIS IS NEW BREAKAGE, which the triangle's own commit (bcf38072) settles: "it
      has never run in a browser that exposes WebGPU, because navigator.gpu is [SecureContext] and
      every attempt so far has been over http to a LAN address". `dotnet.create()` sits in the
      ELSE branch of main.js's `if (!('gpu' in navigator))`, so over plain http to a LAN address
      the page printed its diagnosis and never started the runtime: what was proven then was that
      the page, the module and the MIME types are right, not that anything ran. The loader bug sat
      in the branch that never executed, and the suspend wall behind it. Running from localhost,
      which IS a secure context, is the first time this engine has started a runtime in a browser
      at all, and it surfaced all three at once.

      THE NEXT MOVE IS THE CONTENT MIGRATION AND THE BEHAVIOUR CLASS COOK, which are the two open
      questions rather than translations: `Code/Samples` is done, the scripting tree is deleted, and
      what is left under `Code/` is the eleven recorded holds.
## Re-authoring the sample games, and what it has found

The games are not migrated, they are AUTHORED AGAIN through the MCP tools, which is how Sedulous
and Raptor made them in the first place: each game's `Tools/` holds the scripts that build it, and
the data is their output. The user's call, and the better one, because it exercises the MCP surface
and the whole cook rather than rewriting stored bytes. (A migration was measured first and would
have worked: this engine's stable type id is byte for byte the Beef's function, FNV-1a over the
qualified name, so every new id is computable from the new name. The tooling is the reason to
re-author, not the ids.)

Of the thirty three MCP tools the authoring scripts call, ONE is missing: `script_validate`, which
goes with the scripting. `particle_effect` reads like a tool in a grep and is a component name.

**The Shader Gallery is in**, authored into a project this engine created: eleven shaders validated
and cooked with their materials, the hall, the input map, the GUI document and the camera. Fifty
one assets cooked, no failures, `project_health` sound, and it plays in the editor. `controls.py`
and `shaders.py` ran UNCHANGED. What had to change was the camera: its AngelScript class was
already an EntityBehavior, so it became a C# behaviour generated from the same `lessons.py` table,
and `importscripts.py` lost its script half.

Four faults it found, none of which reading would have:

- **A game's exception ended the editor.** `BehaviorSystem.Invoke` called into a game's code with
  nothing around it, so only a behaviour that faulted politely was contained. Fixed, with a case.
- **The GUI was reachable from nothing a game has.** Audio and input offer a run scoped facade and
  the GUI offered none, so a game could be driven and heard but could not touch its interface. See
  `RunGui`, which is also why two Game tabs cannot push onto one another's screens.
- **The scene generator's value kinds were the Beef's.** It wrote a bool as kind 3, which is Float
  here, and a float as 1, which is Bool: every override would have been read as the wrong type in
  silence. The wire names differ too, and each element of an array of objects needs its `<object>`
  wrapper, which the Beef's generator did not write.
- **`FromYawPitchRoll` is on `Diligent.Core.Math`, not on `Quaternion`**, which carries
  `FromAxisAngle`, and `Math` must be qualified because `System.Math` is in scope. A game meets
  this in its first behaviour that turns something.

### One observation left open, so it is not rediscovered as new

THE GALLERY'S CAPTION SHOWED ONCE AS AN EMPTY CARD. `gallery-caption` is hidden at OnStart until a
lesson is picked, and in the first play after the editor crash above it was drawn empty at the foot
of the view. It has not appeared in five runs since, including a capture taken with the Game tab
behind and no delay at all, and the state was measured rather than assumed: the read back says
`visible=False` on every frame, the capture is live (`pie_list` reports frame 9 at 0.41 s), and
`Node.Draw` guards on the flag. A one frame flash was tested for and is not it.

Sedulous and Raptor are no help here, in the sense that matters: `Visible` carries the identical
contract in all three ("not drawn and takes no input, keeps its place in the layout"; `Displayed`
takes it out), and Raptor's gallery hides the caption with the same line and the same comment. So
the port is faithful and this is not a known fault upstream.

What the one bad run had that none since has: the editor had just torn down a PIE instance through
an unhandled exception. If it returns, the case to write is a document pushed and a node hidden in
the same tick, in the GUI suite.

**Sky Hopper is in**, the second game and the first with authored content no script holds. Its
five levels, five particle effects and five FX prefabs were carried over by
`Code/Tools/portcontent.py`, written through this engine's own scene and prefab writers;
everything a script made was made again by running that script. 243 assets, none failing to cook,
`project_health` sound, and it plays in the editor.

WHAT RAN UNCHANGED: `importui.py`, `touch.py` and `ik.py`, start to finish. The nine screens and
the sheet checked with `gui_validate` and imported; the touch bindings written over the input map;
the hero's foot and aim IK set through `component_set` on every level.

WHAT THE PORT ADDED to its `Tools/`, each for a reason that is not a port artefact: `behaviors.py`
(one behaviour class asset per class the game's code registers, where a script file WAS its own
asset), `controls.py` and `quality.py` (an input map's actions and a project's quality levels are
not scaffolded, so a project built again has neither; the gallery has both for the same reason),
`settings.py` (the startup settings name assets by id, which a rebuild mints again),
`codeids.py` (every asset id the game's code names, written from what the project now holds) and
`environment.py` (the profile the levels are lit and drawn by).
`skygen.py` and `levels.py` were ported rather than copied: the generator wrote the Beef's
override kinds and field names, and `levels.py` named Level 3 by the id it had.

THE PORTED GENERATOR WAS CHECKED AGAINST ITS OUTPUT, not assumed: running `levels.py` over the
carried levels 4 and 5 writes the same scenes, down to the entity ids, 28 and 31 entities and 99
and 124 prefab instances. What differs is inert. A generated instance carries no member map and a
derived `rootLive` where a saved one carries the live ids the engine minted, and two top level
instances differ in `placement`, which only a NESTED instance reads.

Nine faults it found, none of which reading would have:

- **The scene's behaviour settings were written under no name at all.** `BehaviorSystem` overrode
  `SettingsType`, `Settings`, `SerializeSettings`, `ResolveResources` and both collectors, and not
  `SettingsId`: the record went out keyed by the empty string, which nothing claims on the way back
  in. Every scene this engine wrote carried a nameless block AND, for a carried over scene, the
  `sceneBehavior` block it could not match, warning once per load. It also meant
  `component_schema("sceneBehavior")` found nothing, so the generator could not ask for the block's
  shape. One line, with a case that the block is addressable by the id a stored scene names it by.
- **An authored entity reference lost its kind coming in and its guid going out.**
  `BehaviorValueIo.Serialize` read the guid under `entity` and rebuilt the value with `FromAsset`,
  so an entity reference came back as an ASSET reference: it was collected as one (five dangling
  references and a project that was not sound), and it was written out again under `asset`, where
  nothing could tell it had ever been an entity. The write half was worse: the local it serialised
  was never filled from the value, so an Entity value saved from the MCP's `behavior_set` stored
  `Guid.Empty`. The Beef kept one `Id` field and a `Kind` beside it, which is what the fix restores
  (`FromEntityId`).
- **`default(EntityHandle)` is entity NOUGHT, not the invalid handle**, because the handle's
  invalidity lives in its parameterless constructor (`Index = InvalidIndex`) and a struct's default
  runs no constructor. `BehaviorValue` defaulted its handle field that way, so every bool and every
  number answered `AsEntity()` with a handle to whatever entity nought is. Found by a test that
  failed for the wrong reason.
- **A prefab instance's member map named the old project's entities, and nothing noticed.** The
  first pass carried `src` over verbatim; the prefabs here mint their own ids, so all 452 instances
  across the five levels pointed at nothing. `scene_validate` passes and the scenes read, because a
  member map is a map rather than a reference the reader resolves. Checked for rather than reported.
- **The old prefab ids are not unique across prefabs.** The Beef's prefab writer seeded every
  prefab's scene the same way, so EVERY old prefab's root is the same guid: a `src` means something
  only inside the instance that names its prefab, and the remap is built per prefab and applied per
  instance. A global substitution would have crossed them.
- **A collision shape comes only from the importer.** `Generate collision` is what cooks the shape
  AND puts the collider and the static body on the generated prefab, and a re-import regenerates
  that prefab with fresh entity ids: the ten platform models have to be imported before the levels
  are written, not after.
- **A re-import is decided by the import ledger, not by the bytes.** Handed the same file from a
  different path, the importer sees another file claiming the name and refuses; handed the path the
  ledger records as that asset's origin, it re-imports and every id survives.
- **A NAME IS NOT A KEY.** The script that writes the asset ids into the game's code looked each
  one up by type and name, and three models bring a clip named `Idle`: the hero's, the crab's and
  the skull's. The last read won, so the hero's idle constant held the SKULL'S clip, an asset that
  exists and is of the right type, which is why nothing downstream could report it. It now names
  the group where a name is not the project's alone, and refuses an ambiguous one rather than
  guessing.
- **The editor builds and loads a game's code ONCE, at project open.** Measured twice: with the
  project open, rewriting the ids in `Code/*.cs` left `asset_cook` with nothing planned and a fresh
  play still bound the old ids, and `StartLives` changed from 3 to 7 still drew three hearts.
  `LoadGameBehaviors` has one call site, the open, and `BehaviorLoadContext` is collectible
  PRECISELY so a rebuild can replace it, with `UnloadGameBehaviors` already beside it. Upstream
  never meets this because a script file WAS an asset: editing one dirtied an asset and the cook
  rebuilt it. A C# file is not an asset, and nothing watches it. Left open rather than patched: an
  unload while a play is running would pull the types out from under it, so what triggers the
  rebuild is a design question, not a missing line.

### What a rebuilt project breaks that nothing reports

A GAME NAMES ITS ASSETS BY GUID, in two places that no cook, no validate and no `project_health`
looks at, because neither is engine data:

- **The game's own code.** Thirty seven constants across six files name a screen, a level, a music
  track, a sound, an effect or one of the hero's clips. Fourteen were written by the port's first
  pass; the other twenty three still named the old project's assets, so the game would have played
  in silence, thrown no effects and left the hero in his rest pose, with nothing in any log. Found
  by taking every guid in `Code/*.cs` and asking the project whether it has it. `Tools/codeids.py`
  now writes all thirty seven from the project, each named there by type and name, and by group
  where the name alone is ambiguous.
- **A GUI document's images.** `<Image src="{guid}">` is the only form the GUI's resource provider
  resolves (a path or a name resolves nothing), so twelve references in `Tools/ui/*.xml` named
  icons that no longer exist. Rewritten from the project's own icons before the screens are
  imported.
- **A PROFILE LEFT AT ITS DEFAULTS, which is engine data and passes every check.** Each level's
  environment record carries `source` 1 and the profile's id, so the inline values beside them are
  never read and the profile is the whole sky. The rebuilt project created the profile and never
  wrote its payload, so the game drew the engine's pale grey sky (`SkyHorizon` 0.748, 0.798, 0.854)
  in place of its own deeper blue, with a brighter ambient, two and a half times the image based
  diffuse and seven times the shadow distance. `project_health` is sound and the cook is clean,
  because a default IS a valid value: nothing can tell an unwritten profile from a chosen one.
  THE USER SAW IT, which is the point worth keeping: the checks here answer whether the data reads,
  not whether it is the game's. `Tools/environment.py` now writes all eighteen fields, and they
  match the profile the game shipped with field for field.

All three are the same problem as the screens' ids, and the reason upstream never meets it: its project
already holds those assets, so a re-import writes over the same asset and no id moves. A project
built from nothing mints every id again.

### Measuring what a rebuild lost, instead of waiting to see it

The sky was found by looking at the game. `Code/Tools/comparecontent.py` is the pass that finds the
next one by measurement: it reads both projects from disk, pairs their assets by name and type the
way `portcontent.py` maps them, and compares what is INSIDE them.

WHAT IT COMPARES, and what it deliberately does not. The payload of every AUTHORED asset, field by
field. The import settings of an IMPORTED one, since an imported payload is its importer's output
and two engines' importers do not write the same fields, let alone the same bytes; an asset counts
as imported when its group or a group above it holds an asset naming a source file, which is what
makes a model's meshes and clips part of the import that made them. The streams beside them with
`--streams`, off by default because a carried scene's entity ids are minted by the writer that
landed it.

AN ID IS COMPARED BY WHAT IT NAMES, not by its digits, through the same map. An array is compared
as a BAG rather than by position, because one property inserted upstream shifts every element after
it and a positional report is thirty rows about one. Three things are counted rather than reported:
a field on one side only (this engine's record shape), a stable type id against a type NAME (not
pairable at all, since the names that hash to those ids are the Beef's), and a difference the
project has reviewed and keeps, which goes in its `Tools/compare-accepted.txt` with its reason.

IT FOUND ONE ON ITS SECOND TARGET. The Shader Gallery's quality levels asked for one multisample at
every level, where the gallery shipped four at High and two at Medium: the hall is flat lit quads
with long straight edges, and they drew aliased. Nothing could report it, because one is a valid
sample count. Sky Hopper's own levels were already right, which is the other half of the result.
Both games now pass with no value differing, the gallery with eighteen accepted rows: its material
keeps the hall's wind as an effect of three properties where the Beef's kept three properties in
the material's own table.

## PaperKid is in, the third game and the first that reaches into a plugin

An arcade paper round: five blocks on a difficulty ramp, navmesh traffic and pedestrians, a
minimap rendered to a texture, seven screens, four particle effects, Blender built models, and
THIRTEEN gameplay classes where Sky Hopper had ten. 203 assets, none failing to cook,
`project_health` sound, and `Tools/drive.py`, its own closed loop playtest, clears Block 1.

WHAT RAN UNCHANGED, which is the measure of how much of this engine already matches: `fx.py`
(the four particle effects, curves and all), `importui.py` (seven screens and the sheet, every one
`gui_validate` clean), `touch.py`, `toon.py` (the game's own low level shader, validated and put
on all 87 materials), `kit.py` and `block.py` once the generator was ported, and `drive.py` but
for the one probe below. The GUI markup, the shader and the particle schema needed nothing.

WHAT THE PORT CHANGED: `pkgen.py` took the behaviour value kinds and the wrapped arrays Sky
Hopper's generator took, and kept the two things that port dropped because that game had no use
for them (a prefab instance's component overrides, and a model prefab's clip animator moving the
entity it hangs under). `render.py` writes `Code/<Name>.cs` from `scripts/<Name>.cs.in` and checks
it by BUILDING the game's project, where it wrote AngelScript and called `script_validate`;
`behaviors.py` and `quality.py` joined the tools for the reasons the other games needed them.

### The faults, and the one that cost the game

- **A NAME IS NOT A KEY, and this time the game did not work.** `kit.py` kept one map of every
  asset by name. The game has a behaviour class called Paper and the imported models bring TWO
  MATERIALS called Paper, so the last read won and the newspaper prefab's Behavior component named
  a material. A behaviour whose class is a material never instantiates: no paper ever landed, no
  delivery ever registered, and the cook, `scene_validate` and `project_health` all passed. It
  took measuring a thrown paper through `pie_run` probes, then `entity_inspect` showing
  `className: null`, to find it. Behaviour classes are now looked up BY TYPE, and an ambiguous
  name is refused rather than guessed at (`pkgen.behavior_classes`). This is the third time this
  shape of fault has appeared in the port and the first time it stopped the game.
- **A GAME'S CODE CAN NEED A PLUGIN'S ASSEMBLY.** The cars and the walkers are navigation agents,
  so `PaperKid.csproj` names `Navigation.Engine` beside the nineteen engine assemblies. There is
  no game facing way to ask for a plugin, so it is named the same crude way an engine assembly is,
  with a comment saying so. The project also has to ENABLE the plugins it uses, and a plugin
  enabled while the editor is open is not loaded until the project is reopened: its asset creators
  are not offered until then, so `setup.py` stops and says to reopen.
- **The antialiasing was a post process field and is a render quality setting here.** The game's
  look is two shared profiles, and `aaMode` (FXAA) was one of their fields; this engine puts the
  mode in the quality levels, which is the better place for it, since a player picks a level and a
  profile is the scene's.
- **A property animation track names a SOURCE as well as a target**, and each key a tangent mode:
  `trackSource` is "component" (an entity's component or its transform, what every track was
  before targets had sources), where the Beef named only the component.
- **A rebuilt project landed over an old one must sweep what is generated.** `Cooked/` survived
  the landing, and on a case insensitive filesystem the old game's `hud.rasset` and `pause.rasset`
  collided with the new `Hud` and `Pause`: three screens failed to cook. The cook said only
  FAILED, the log said nothing more, and `project_health` reported the project sound with
  `failedCooks: 0` while three assets would not cook. The sweep is the fix; the silence is worth
  a tool fix later.
- **The comparison pass earned its place again.** It caught the quality levels: the game shipped
  Medium and High with reflections and global illumination at 2 and 3, and the port's own
  `quality.py` had written 0 for both, reasoning from the post profile rather than from the game.
  Nothing else differed: the five blocks, the kit's nineteen prefabs, the effects, the clips, the
  input map and the settings all match the project they were built from, and the nine accepted
  rows are a curve key's tangent mode, written as its own script asks rather than as the stored
  bytes have it.

## Snowline is in, the fourth game and the one that uses the most of the engine

A snowboard time trial on generated terrain: three courses with their heightfields, splatmaps and
vegetation, splines the ghosts and the avalanche ride, an animation graph driven by parameters,
decals for the board's track, physics joints on the gate flags, and THIRTEEN gameplay classes of
84 KB, where PaperKid had 59 and Sky Hopper 36. 142 assets, none failing to cook,
`project_health` sound, and a run plays end to end: the clock, the gates with their penalties, the
gems, the tricks and the combo, the finish card's tally and its medal, the save and the ghost.

WHAT RAN UNCHANGED, which is now the interesting measure: `terrain.py` (and it writes the SAME
BYTES: the heightfield and splatmap it generates are byte for byte the ones the game shipped, so
the generator is deterministic across the port), `importall.py` (three courses of heightfield,
splatmap, four layer textures, the terrain asset, the vegetation mask, the rider and nine props),
`sounds.py`, `controls.py`, `particles.py`, `ghosts.py`, `gates.py`, `graph.py` and `course.py`
once the generator was ported. The GUI markup, the animation graph, the terrain and the particle
schema needed nothing.

WHAT THE PORT CHANGED: `snowgen.py` took the ported generator's body and kept its own id namespace
and its three instance override helpers; `render.py` writes `Code/<Name>.cs` and builds the game's
project, keeping the game's own `{{Scene:X}}`, `{{GUI:X}}` and `{{Texture:X}}` placeholder forms;
`behaviors.py` and `quality.py` joined for the reasons the other games needed them; and three
tools that looked up a `ScriptClassAsset` now look up a `BehaviorClassAsset`.

### What it found

- **THE ENGINE'S SURFACE IS WIDER THAN THE PORT HAD TOUCHED, and all of it was there.** The board
  alone needed the character's Drive and ground normal, the spline system (closest point, sample at
  distance, length), the particles plugin's component manager, a prefab spawn with a rotation,
  `NearestOverlap` against a collision group, the animation graph's float and bool parameters and
  `IkScene.SetTarget`; the game's orchestrator needed the screen stack, the save store, the run
  bus, the real delta time a HUD timer needs while the world is stopped, and the GUI's classes and
  tween chain. Nothing was missing and nothing needed a new engine tool.
- **This game's code reaches into a plugin too**, the particles one, where PaperKid's reached into
  navigation. Two games in a row have now named a plugin assembly the crude way, which is the case
  for a game facing reference set rather than an argument about one.
- **A waiver matched the padding, not the difference.** `comparecontent.py` prints its rows in
  columns, so how many spaces fall between an asset's name and its field depends on the longest
  name in that run: a reviewed difference on `GhostGold` went unmatched where the same difference
  on `GhostSilver` matched. Both sides are compared with their whitespace collapsed now.
- **The comparison gate passed on everything else.** Three course scenes, the kit of prefabs, the
  effects, the ghosts' materials, the animation graph, the input map and the sounds all match the
  project they were built from. The 32 accepted rows are the two families the other games accept:
  a curve key's tangent mode, written as its own script asks rather than as the stored bytes have
  it, and the wind this engine holds as a material effect.
