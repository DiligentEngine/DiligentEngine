# Shipping: packages, the launcher, projects and players

**Status: IN PROGRESS.** S0 to S6 are done (2026-12-14 to 2026-12-17), and the sections after
the phases say what each found and built. S7, the launcher, is planned below (approved
2026-12-20); S8 follows it. The phases are the order of work, and each one starts with what it has
to measure.

How the engine reaches the people who use it, and how their projects reach the engine: what is
released, what a new project is, how the editor runs a project's own code and plugins, and how a
game is exported. The engine is C# on .NET, and the design leans on that: the SDK builds
projects, NuGet carries versions, and the runtime loads and unloads assemblies, so none of it has
to be the engine's own machinery.

## Decisions taken

- **D1. The engine ships as NuGet packages,** on a local folder feed and GitHub Packages.
  The public nuget.org feed is attractive and can come later.
- **D2. A launcher with a window** installs editor versions and manages projects.
- **D3. A project's code and plugins reload in the running editor,** live where that is
  feasible.
- **D4. The web and Android players follow the desktop player's pattern,** ideally.

## Where the engine is today

- A game's code is `Code/<Game>.csproj` beside its data, referencing the engine's assemblies by
  `HintPath` into an engine checkout's `Bin/`. It only builds inside a checkout.
- The editor builds that project with `dotnet build` when the project opens and loads the
  assembly into a collectible context (`BehaviorLoadContext`), sharing the engine's assemblies
  with the default context so the types stay one. It loads once: a changed behaviour needs the
  project reopened.
- Plugin parts are compiled into each host by project reference and register from a module
  initializer (`PluginRegistry`, `LinkedPlugins`). A project's own plugin package can reach a
  host only through `ProjectBuild`, which generates a per-project editor and player and needs a
  checkout to build them. The loader already records what a part registers and reverses it when
  the plugin unloads (`PluginLoader`, `IRegistrationRecorder`).
- Players: the desktop player is NativeAOT; the web player is Mono compiled ahead of time and
  relinked by emscripten; the Android player's entry is ported, but its build is not decided and
  it has never been tested, so it is probably incomplete. None of them can load an assembly at run
  time, so a game's code has to be compiled in.
- Export copies a prebuilt player from an export template, which only serves a project with no
  code of its own.
- The editor has its own project manager view (recent projects, create, open).

## The model

### What is released

- **The engine as packages.** Every engine and official plugin assembly a game or a host
  references is packed as a NuGet package at the engine's version (`EngineVersion`: `0.1.0`,
  with prerelease labels such as `0.1.0-dev.N` for builds between releases). A package that wraps
  a native library carries it under `runtimes/<rid>/native/`. A small set of meta-packages gives a
  game one reference per role (`Diligent.Game`, `Diligent.Player.Desktop` and so on) rather than
  twenty.
- **The editor as one prebuilt application per platform,** published self-contained (not
  NativeAOT, since it loads assemblies) with the engine's and the official plugins' data beside
  it. A project never builds an editor.
- **The launcher** is released beside the editor and installs everything else.
- **The feeds.** A local folder feed first, for development, offline use and the first
  releases; GitHub Packages beside it. GitHub Packages asks for a token even to read a public
  package, which the launcher has to handle (it stores one, or mirrors a release into the local
  feed); this is checked in phase S1. The public nuget.org feed can come later without changing
  anything a project holds, since a project names packages and versions, not a feed.

### The launcher

A window on the engine's own GUI, built NativeAOT, since it never loads game code. It:

- installs and removes editor versions, from GitHub releases with their checksums, into
  `<user-data>/Diligent/Editors/<version>/`;
- keeps the package feed configured: GitHub Packages with the user's token, or the local folder;
- checks the .NET SDK and the workloads an export needs (`wasm-tools` for the web, the Android
  one), and says what to install;
- lists projects and creates new ones from the templates;
- opens a project in the editor of its version, offering an upgrade when that version is not
  installed or is older than the newest one.

The editor's own project manager view moves into the launcher; the editor then always opens on a
project.

### What a project is

A new project is a normal .NET solution, from a template the launcher applies (and `dotnet new`
can apply too):

```
MyGame/
  Project.xml                    the engine's manifest, as today; it enables the game's package
  Content/  Sources/             the project's data, as today
  MyGame.slnx
  Directory.Packages.props       the engine version, one property, for every project below
  Code/MyGame/
    Plugin.xml                   the game is the project's own plugin package
    MyGame.Engine/               behaviours, components, the run behaviour: every host
    MyGame.Editor/               optional, as are MyGame.Pipeline/ and MyGame.Tooling/
  Plugins/<Name>/<Name>.<Part>/  another plugin package of the project's own, the same shape
```

- **The engine version is pinned once,** in `Directory.Packages.props`. `Project.xml`'s
  `engineVersion` stays as the stamp the launcher reads without building anything, and the
  editor keeps the two in step.
- **The game is a plugin package,** the project's own: its code is a set of ordinary projects,
  one per part (Engine, Pipeline, Tooling, Editor), and its manifest is `Plugin.xml`, as an
  official plugin's are. A game needs only its Engine part; its editor-only code (inspectors,
  editor actions) goes in its Editor part, its asset types in its Pipeline part. Every host loads
  the parts its role takes, so no editor code reaches the player.
- **There is no player project.** Export generates it (see Players and export).
- **Third-party code** is an ordinary `PackageReference` in the part that uses it.
- **In an engine checkout** one property (`DiligentFromSource`) swaps every engine
  `PackageReference` for a `ProjectReference` into the checkout's `Code/`, so the samples and the
  engine's own development build against source with no packing step.

### The editor runs a project's code

- **Build the role's parts, load them together.** The editor finds the parts it takes in the
  project's own packages (each enabled package with a path, its `Plugin.xml`), builds each with
  `dotnet build` (the SDK on the path, as today), and loads them into one collectible context with
  the third-party assemblies they bring. The engine's and the official plugins' assemblies stay in
  the default context and are shared, as they are today. Behaviour classes are found in the
  loaded parts.
- **Parts register from the context.** A part's module initializer runs as its assembly loads,
  so a part loaded into the project's context registers the same way a linked one does. The
  registry learns which context a part came from, so an unload can take exactly those parts out.
- **Reload, live where feasible (D3).** On a change to the project's code: build; if it fails,
  report and keep running the old code. If it succeeds:
  1. stop any play in editor;
  2. keep each open page's state as the editor already can (its scene serialized, its selection,
     its camera);
  3. unload the project's plugins (the loader reverses what it recorded) and drop the editor's
     caches of the project's types (inspectors, behaviour descriptions, the serializable
     registry's entries);
  4. unload the context and confirm it is gone (a weak reference to it, collected);
  5. load the new build, enable the plugins again, and restore the pages.

  If step 4 does not complete (something still holds a type of the old context), the reload
  falls back to reopening the project, and says why. Whether live reload holds up is the first
  thing phase S0 measures.

### What starts a reload

- **An external editor.** The editor watches the project's code: `Code/` and `Plugins/`, their
  `.cs` and `.csproj` files and each package's `Plugin.xml`, the way it already watches
  `Content/` and `Sources/` for assets. A save starts a build after a short pause, so saving
  several files is one build.
- **The editor's own code editor.** A save there takes the same path, through the hook the editor
  already has for opening a game's code.
- **By hand.** A Build and Reload action (in the menu, with a shortcut) and an MCP tool, so an
  agent that has just written code can reload and see the result, as it can cook today.
- **During play in the editor,** a change waits: the editor builds in the background and reloads
  when play stops, saying that a reload is pending, rather than taking types away from a running
  game.
- **A failed build** reports its errors at their source lines, in the console and the code
  editor, and the editor keeps running the last build that succeeded.
- **A preference** chooses between reloading on save and reloading only when asked.

### Players and export

- **The game is compiled into the player on every platform.** Export generates the player
  project: a one-line `Main` over the engine's startup (`DesktopPlayerMain` today), referencing the
  Engine parts of the packages the project enables (the game's, the project's other packages',
  the official plugins') and the engine's player packages for its platform. Nothing keeps a player
  project in step with the enabled plugins by hand.
- **Export is the cook, then `dotnet publish` of the player:** NativeAOT for the desktop, Mono
  ahead of time for the web (the properties the web player needs come from its package, not the
  game's project), and the Android route phase S6 decides. The player links only the official
  plugins the project enables, as `ProjectBuild` already arranges.
- **Export templates and `ProjectBuild` retire:** a project that builds its own player needs
  neither.
- **Exporting needs the .NET SDK and the platform's workload** on the exporting machine; the
  launcher checks for them.

## Phases

- **S0. Measure before building.** Three spikes, each answered with numbers:
  - pack a handful of engine assemblies to a local feed and build a sample game against them;
  - load a plugin part into a collectible context, register it, unload it, and see whether the
    context actually goes;
  - publish the web player with a game compiled in from packages.
- **S1. The packages.** Pack every engine and official plugin assembly, the meta-packages, the
  version scheme and the local feed; a GitHub Packages push from CI, and its token question.
- **S2. The project template.** The solution layout, `Directory.Packages.props`,
  `DiligentFromSource`, and every sample moved onto it.
- **S3. The editor loads a project's code and plugin parts** from one collectible context. The
  NativeSample port lands here, as the template's plugin package.
- **S4. Live reload,** with the fallback to reopening, and what starts one: the watch on the
  project's code, the code editor's save, the action and its MCP tool, the wait during play and
  the preference.
- **S5. Export by `dotnet publish`** for the desktop and the web; export templates and
  `ProjectBuild` retire.
- **S6. The Android player, made to work.** It has never been built or run, so this phase
  starts from that: decide the build route by measuring both (a NativeAOT shared library with its
  own entry, or the platform workload's activity), then bring the player up on a device and fix
  what the first run finds, before it joins the export.
- **S7. The launcher.**
- **S8. Releases:** the editor's per-platform builds, the launcher, the packages on the local
  feed and GitHub Packages, and the release notes, from CI. Publishing to nuget.org is a later
  step.

## S0: what was measured, 2026-12-14

The three spikes, on Linux with the .NET 11 SDK, from a Debug build of master.

1. **A game from packages works, and quickly.** `dotnet pack` of the solution makes 288 packages
   (52 MB) in 25 s, from the version every project already carries (`0.1.0`, `-dev` in Debug).
   Lamplight's code, with its 22 engine references turned into package references and a local
   folder feed, restores from a cold cache in 1.7 s (a closure of 105 packages, 118 MB) and builds
   in 1.9 s. The stock editor, built from the checkout, opened that project, built it, registered
   its 15 behaviour classes and played the Gardens: the engine's types are one identity whether a
   game reaches them by package or by checkout.
   - **Native libraries are not packed right.** Two bindings carry their `.so` as content files
     for Linux alone (`miniaudio.Net`, `recastnavigation.Net`), and the rest carry none (`joltc`,
     `SDL3`). S1 moves every binding to `runtimes/<rid>/native/`, for each platform.
2. **Unloading works when nothing outside the context holds a type of it.** A plugin part in its
   own assembly, loaded into a collectible context and enabled and disabled through the real
   `PluginHost` (a subsystem, a serializable type and a type description), leaves the context
   collected after two GC passes, the loader reversing its serializable registration, and twenty
   cycles showed no growth (`Spikes/PluginUnload`). Three findings for S3 and S4:
   - loading an assembly runs nothing in it, so the editor runs each module's initializer itself
     (`RuntimeHelpers.RunModuleConstructor`), which is what registers its parts;
   - `PluginRegistry` keeps every part it is given, so a context's parts have to come back out of
     it, or the context never goes;
   - a static cache keyed by `Type` pins the context: one pass of the part's component through
     `ReferenceIds` kept it alive. Six such dictionaries exist (`ReferenceIds`,
     `FieldPropertySource`, `FieldCodec`, `HandlePool`), and S4 makes each weak or clears it.
3. **A web game compiles in from packages and runs.** WebScene's browser entry, its four engine
   project references and its shared app turned into package references, publishes with Mono
   compiled ahead of time and emscripten's link in about 100 s, to a 44 MB `wwwroot`, and runs
   once the native code below is supplied. Two findings:
   - **the web player project is not a browser build yet:** `Diligent.Player.Web` is a plain
     project with none of the browser settings, and only the WebScene sample builds for a
     browser today. S5 moves those settings into the web player's package;
   - **native code for the browser does not travel in packages, and the build does not say so.**
     Eleven modules declare a static wasm archive (`WasmNativeArchive`: fonts, images, models,
     audio codecs, zip, TLS and more), which `Code/Directory.Build.targets` gathers across the
     project references for emscripten's link, and the browser build also compiles
     `wgpu_native.c` from `Dependencies/`. A game from packages has neither the items nor the
     targets, so the link succeeded without them and the page failed at run time, on the
     built-in font's `stb_truetype`. Adding the archives alone was not enough: the SDK names a
     linked archive's P/Invoke module after its file (`libstb_truetype`) while the binding
     imports `stb_truetype`, which the engine's targets also supply (`_WasmPInvokeModules`).
     With the fourteen archives of the game's closure and their ten module names added by hand,
     the page runs in the browser (the user's check). S1 carries each archive in its package with
     the `buildTransitive` targets that hand it to the link and name its module.

## S1: what was built, 2026-12-14

- **A binding's native library is declared once per platform** (`NativeRuntimeLibrary`, with its
  `RuntimeIdentifier`). A build copies the one for its own platform beside the output, as before;
  a pack carries every one that exists at `runtimes/<rid>/native/`. A desktop app built from the
  feed with `Diligent.Game` and `PhysicsJolt.Engine` alone gets sixteen libraries there and loads
  them. A pack on one machine has that machine's libraries and names the missing ones; a release
  pack fails on one.
- **A module's wasm archives travel in its package,** under `native/browser-wasm/`, with a
  generated `buildTransitive` targets file that adds each to a browser host's link with the
  module name its binding imports. The S0 web game, rebuilt from a fresh feed with nothing native
  added by hand, linked the same fourteen archives and module names and runs in the browser (the
  user's check). `wgpu_native.c` stays with the browser settings in S5, since it compiles against
  the emdawnwebgpu port the host links.
- **What is packed:** every library in the solution, 231 packages. An executable (a tool, a
  player, an integration suite) is an application rather than a reference, and a sample's library
  exists for its sample; neither is packed.
- **One meta-package for now, `Diligent.Game`:** the eighteen engine assemblies the sample games
  compile against. A plugin is one reference already, its engine part bringing its foundation, so
  it needs none; the players' meta-packages come with S5.
- **The version.** `Code/Tools/pack.py` packs Release into a folder feed (`Bin/packages`) as
  `0.1.0-dev.<commit count>`, with the UTC time added when the tree has uncommitted changes, since
  NuGet caches a version forever; `--release` packs the plain number. A test holds the package
  version and `EngineVersion` to one number.
- **CI** (`.github/workflows/packages.yml`) builds the native libraries on a Linux and a Windows
  runner, cached on a hash of their sources and build scripts, fetches the prebuilt ones (wgpu-native,
  DXC, SDL3 on Windows: `Dependencies/fetch-prebuilt.py`), and packs. A push to master packs; a tag
  `v<version>` packs the release and pushes it to the org's GitHub Packages feed, as does a run by
  hand with `push` set. Its first green run took nine minutes with nothing cached (the
  Linux and Windows libraries in about three each, then the pack in four) and packed 231 packages
  with both platforms' libraries in every binding.
- **The repository moved** to the DiligentEngine organisation and is public, so the feed is the
  organisation's from its first package and no project's NuGet.config changes later. Reading a
  GitHub Packages feed still takes a token, public or not; the launcher's answer to that is S7's.
- **Not yet:** Android's native libraries (S6), macOS (no build of it exists), and a Linux build
  that runs on an older glibc than the runner's.

## S2: what was built, 2026-12-15

S3 changed the layout this built: the game became the project's own plugin package and the player
project went (see S3 below). What follows is S2 as built.

- **The template** is `Data/Templates/Game`: `MyGame.slnx`, `Directory.Packages.props` with the
  engine version (`DiligentVersion`), `Directory.Build.props` that finds a checkout above the
  project and turns `DiligentFromSource` on, `Code/MyGame/MyGame.csproj` naming `Diligent.Game`, and
  `Code/MyGame.Player/` with a one-line `Main` over `DesktopPlayerMain`. `dotnet new install
  Data/Templates/Game` makes it `dotnet new diligent-game -n <Game>`, with `--engineVersion`. A
  game made with it outside the checkout restores from the local feed and builds; the same game
  inside it builds from source, the first time in 18 s, and its player starts.
- **`DiligentFromSource`** is `Code/Packages/Diligent.FromSource.targets`. Each engine package a
  project names becomes a reference to the checkout's project of that name (an id matches its
  project's name, ignoring case); a third party's package stays a package. A library copies
  nothing of the engine's beside its output, since the editor's load context would take an engine
  assembly from there and hold two of its types; an executable, the player, carries the engine. An
  output folder given to the game's build (`dotnet build -o`, which the editor's build uses) stays
  the game's: passed on, it built the whole engine into it.
- **The editor and the cook find the game by its solution:** `<Game>.slnx` at the root names
  `Code/<Game>/<Game>.csproj`. A project without a solution keeps the single project under `Code/`.
- **Every sample with code is on it:** Lamplight, Masquerade, PaperKid, the Shader Gallery, Sky
  Hopper and Snowline, each naming `Diligent.Game` and its plugins by package. Their 58 behaviour
  class assets no longer store a project path. Each opens in the editor, registers all its classes
  and cooks with no failures.
- **Not yet:**
  - the editor's new project does not apply the template, and a `dotnet new` game has no
    `Project.xml` (S7's launcher creates projects);
  - a template player does not run its plugins' module initializers, as the stock player's
    `LinkedPlugins` does (S5);
  - the engine's data is not in a package, so a player built from packages needs `--data-root`
    (open question 2).

## S3: what was built so far, 2026-12-15

- **The game is the project's own plugin package** (decided while building this phase): its code
  is `Code/<Game>/`, a `Plugin.xml` and its parts, the Engine part (`<Game>.Engine`) holding the
  behaviours, components and run behaviour, and `Project.xml` enables it as it enables any
  package of the project's own. There is no game project and no player project: export generates
  the player (S5). The template and all seven samples are on this layout. A part class sits in the
  global namespace, since a namespace named after the game collides with a class of that name.
- **The editor loads the project's code by role.** `ProjectPackages` walks the enabled packages'
  manifests and names the part projects a role takes (a player only Engine parts); the editor
  builds those it takes and loads them into one collectible context, with what each one's
  `.deps.json` lists that the editor does not carry, from bytes, and runs every module's
  initializer, so each part registers as an official plugin's does. Behaviour classes are found
  in the loaded parts. The cook builds a class with no project of its own from the game's Engine
  part, named by the solution.
- **The plugin registry never pins a collectible context:** a part registered from one is
  forgotten as it unloads (its Unloading event). Without this the cook's describe of a game's
  classes, which runs the part's initializer, left every describe context loaded, warned "did
  not unload" and spent up to ten forced collections on each.
- **The engine's generators travel with `Diligent.Core`** under `analyzers/dotnet/cs`, and the
  engine's project references pass analyzers on when packed, so a game reaching Core through
  `Diligent.Game` gets them; a source build adds the generator project.
- **NativeSample is C#:** its package's four parts (the Spin component and its manager, the note
  asset with its builder and creator, the `nativesample_notes` tool, the notes action) and its
  three behaviours in the Engine part. Its data moved to the current formats.
- **Every host loads a project's code the same way** (`ProjectCode`): the command-line cook and
  MCP host build and load the parts their role takes before enabling plugins, so a project's own
  builders cook its assets and its tools are served headless.
- **The editor opens without waiting for the code.** It enables the plugins it links, builds the
  project's code off the frame, then loads it, enables the project's own packages beside the
  others (the plugin host loads more plugins later and unloads a named set), lays in their content
  and data, and refreshes the open pages, so a scene's components of the project's own resolve.
  The cook waits for the code. NativeSample serves MCP after 3 s and has its package at 19 s.
- **The build:** all of a role's parts in one `dotnet build`; diagnostics from a file logger read
  after the build exits, never by waiting on its output, which reused MSBuild nodes hold open (a
  finished build had held the editor until its timeout); no MSBuild server, which kept building
  after its client was gone; a cancelled build (the project closing) is stopped. A build where
  nothing changed takes 8 to 20 s inside a checkout, where it checks the engine's projects; the
  first after an engine change takes a minute or two.
- **Not yet:** the player generated at export (S5).

## S4: what was built, 2026-12-15

- **Build and Reload Code** (the action, and the `code_reload` MCP tool, which answers once the
  reload has ended) builds the project's code off the frame; a build that fails keeps the old
  code and logs its errors at their source lines. One that builds stops every game run, captures
  every live scene, clears the undo history (a step holds the old code's types and values),
  unloads the project's own packages and their code, checks the old context gone, loads the new
  and restores the scenes. Unsaved edits survive and the page stays dirty.
- **The check waits for the old code to go** for up to 60 frames, checking every 3. Code still
  held after that loads the new code beside the old and says so; the old stays in memory until
  the project closes. A reload never reopens the project: that stopped the MCP host with it, and
  `code_reload`'s agent never heard back. On NativeSample every reload now unloads.
- **What held the old code,** each found with a dump: a scene that kept the records it read
  before the code loaded beside the live components (a restore read the saved values back over an
  edit), so the editor now resolves a scene's records when a package's manager joins it; the mesh
  renderer's view groupings and the render frame's pooled views, which kept the last frame's view
  and scene (a stopped game's) alive, and now let go each frame; and a menu bar, styles and caches
  keyed by type (S3's findings).
- **What starts a reload:** a watch on `Code/` and `Plugins/` (their `.cs`, `.csproj` and
  `Plugin.xml`; `bin/` and `obj/` not walked), swept every second on the editor's watch lane,
  a burst of saves settling into one build after a second of quiet. The built-in code editor
  saves to disk, so the watch covers it. A change during play builds at once and goes in when
  play stops; the action and the tool stop play. A request while a build runs gets the next
  build. The preference (Preferences > Code, Reload code on save, on by default) turns the watch's
  reloads off; a change is then said once.
- **One build at a time** in a process: the cook describing a game's classes and the editor's
  build wrote the same engine outputs at once, and one failed. A cook's workers describing one
  project's classes wait for the first build and take its description (a game of ten classes had
  built ten times).
- **What a run kept after it stopped,** found on the other samples: the engine GUI never disposed
  a run's screens, so its style manager held every node a run showed and the handlers on them,
  with the game's behaviours; and the run's network controller kept the message handlers a game
  registered. A run's screens are now disposed with its tier, and its handlers go with its
  networking when its game stops. Two reloads no longer overlap: one asked while another is
  between unloading and finishing waits for it.
- **Checked on every sample** (NativeSample, Lamplight, Masquerade, PaperKid, the Shader Gallery,
  Sky Hopper, Snowline): the tool, an outside save and its revert, and a save during play held
  until play stops, each reload unloading the old code; on NativeSample also an edit with its
  entity selected kept across a reload. A reload takes about 10 s inside a checkout.
- **Not yet:**
  - Reload on save turned off (a change said once, not reloaded) is checked only by a unit test,
    not in a running editor.
  - The built-in code editor's save reaches a reload through the watch on the project's code, with
    no hook of its own; a save from it has not been tried.
  - Each reload's build makes the cook sweep its sources again (about 32 files on NativeSample,
    the code folder's build output among them); it cooks nothing, but the sweep is wasted.
  - The MCP host has refused a client whose token hash differed from the file's while the file
    was unchanged; the refusal now logs both hashes, and the cause is not found.

## S5: the plan, approved 2026-12-15

What export does today: every surface (the editor, `project_export`, the command-line tool) calls
`ExportDriver`, which cooks, stages the paks and the shader pack, and copies a player binary from
an export template or from the project's own player (`ProjectBuild`, Project > Build Project). Since
S3 every game is its own package, so every game export needs the own player, which only works on
the host platform and copies its executable alone. No player is published, and none is NativeAOT:
the libraries are marked AOT-compatible, nothing more. `Diligent.Player.Web` is not a browser
build; only the WebScene samples carry the browser settings, and nothing builds a web dist.

The steps:

1. **A generated player per export (desktop):** a project under `.cache/export/<platform>/` with
   a one-line `Main`, the Engine parts the project enables (its game's, its other packages', the
   official plugins') and the desktop player; the engine by project inside a checkout, by package
   outside. Export runs `dotnet publish` off the frame, with the code build's log file and cancel.
2. **Export stages the publish output,** all of it, in place of a template's player; the editor,
   the MCP tool and the command line keep their surface.
3. **NativeAOT for Release exports;** Debug exports stay framework-dependent, so a test export takes
   seconds. The first AOT publish measures what the engine's reflection and trimming warnings
   cost, reported before anything is fixed broadly.
4. **The web player becomes a browser build:** the browser settings, `wgpu_native.c` and the JS
   library move into `Diligent.Player.Web`; the generator makes a web player, and the publish
   produces `wwwroot`. The WebScene samples reuse it.
5. **Templates and `ProjectBuild` retire:** the template registry and dialog,
   `Tools.Export --template`, Build Project and Open With This Build, and `ExportKind`. Android
   keeps its template path until S6 decides its build route.
6. **The players' packages** (the desktop boot `Diligent.Player.DesktopMain`, `Diligent.Player.Web`)
   on the local feed, and a project outside the checkout exports from the feed alone.

### S5: built so far, 2026-12-16

- **Steps 1 to 3 are built.** An export on a desktop platform, on that platform, generates the
  game's player (`PlayerProject`, under `.cache/export/<platform>/`) and publishes it before the
  cook, then stages everything the publish made in place of a template's player: no shader
  compiler, no symbols unless asked. A Debug preset is framework-dependent, any other NativeAOT.
- **Nothing registered a game's behaviour classes in a player before:** only the editor found them,
  by looking through the code it loaded, so no exported game ran its behaviours. The generated
  Main registers each class by its type, from the cook's description of the game's code.
- **NativeAOT needed three things:** `PublishAot` set in the generated project (on the command line
  it reached the engine's netstandard source generator and failed the publish); each part's
  assembly a trimming root; and parts loaded by name only under the JIT, since NativeAOT runs every
  module's initializer at startup and cannot load an assembly by name.
- **Every sample exports for Linux64 with a NativeAOT player** of 11 to 12 MB, in 36 to 114 s, and
  each starts its run behaviour and scene with nothing in its log; how each looks and plays is
  the user's check. A preset naming a template the machine lacks no longer refuses a published
  export.
- **The third-party notices ship with every player,** from the player library; the stock player's
  build had not carried them.
- **Step 4 is built: the web player is a browser build.** `Diligent.Player.Web` is a boot library
  like the desktop's; the browser settings, `wgpu_native.c`, the gathering of the references'
  native archives and the JS library are its `browser/` props and targets, which the generated web
  player and the web samples import. An export to the web publishes from any desktop (always
  Release: the browser needs Mono compiled ahead of time) and stages the publish's `wwwroot` as
  the dist, its page `index.html`.
- **The page waits, not the player:** nothing in wasm can wait on the browser, so `main.js` does
  every wait before Main. It requests the device with the features and limits the backend would
  ask for, mounts the user data directory (`XDG_DATA_HOME`, which the engine's rule already reads)
  over IndexedDB and loads it, and fetches the dist, the BC or ASTC pak by the device's features.
  The player's old fetches and wait loops relied on ASYNCIFY, which does not link here.
- **PaperKid exports to the web** in about 4 minutes from a cold publish (a 23 MB native module,
  90 MB of dist with the compressed copies), and runs in a phone's browser over HTTPS (the user's
  check, 2026-12-16).
- **naga and tint are vendored** under `Dependencies/Naga` and `Dependencies/Tint` (they had never
  been committed), and the build copies the host's pair beside each executable that cooks (the
  editor, the export, cook, shader pack and MCP tools), where the WGSL cook looks for them.
- **Step 5 is built: templates and `ProjectBuild` retire.** Every desktop and web export publishes
  its player; a template is read only to build an Android app, until S6 decides that route. Gone:
  the Export Templates window and its action, `Tools.Export --template` (list, import, create),
  the host template, creating, importing and removing a bundle, Build Project and Open With This
  Build, and the preset's export kind (presets move to version 2 and older files still read; a
  template is an Android preset's field alone). What the player generator still needs of
  `ProjectBuild` is `EngineCheckout`'s. The Export dialog shows each preset by its platform and
  says how its player is made, or that another desktop's is published there.
- **Step 6 is built: a project outside the checkout exports from the feed.** The generated player
  names the engine as the game does: its startup and the official plugins' Engine parts by
  package at the project's `DiligentVersion`, the project's own parts by path. Inside a checkout
  the project's `DiligentFromSource` turns those into the checkout's projects, so one generator
  serves both; build settings written beside the player continue to the project's own and supply
  the template's default for a project made without it (the editor's new project, the MCP tool's).
  `Diligent.Player.Web`'s package carries the browser build as its build files, with `player.js`,
  the page, the logo and `wgpu_native.c`, and the browser targets copy the page into the build, so
  the generator no longer writes it; `Diligent.Player` carries the third-party notices and a
  `buildTransitive` targets file that places them beside every player. PaperKid, copied out of the
  checkout with a `NuGet.config` naming the local feed, exports for Linux64 (a NativeAOT player
  that starts its run behaviour and scene, nothing in its log) and for the web, every engine
  assembly restored from the feed; the web dist is not yet run in a browser.
- **A NativeAOT player read nothing by reflection** (found 2026-12-16, the user's playtest of an
  exported PaperKid): no prefab instance's entity references were remapped, so nothing animated;
  a scene held none of its resources, so its meshes were purged some seconds in; and property
  tracks found no fields and switched themselves off. None of it logged anything. Two generators
  now write what those walks read, for every engine project and every game: reference walks for
  each type holding a `Ref<T>` or an `EntityRef`, and field accessors for each component, each
  `[Reflect]` type and the structs they hold (PORT_STATUS, open question 6). Checked by profile
  capture, since no window can be seen from here: bones upload as in a JIT player, the scene
  still draws its meshes at 25 s, and Block1 logs no track warnings. With these fixes all six
  sample games, exported for Linux64 with NativeAOT players, were played and approved by the
  user on 2026-12-16 (Lamplight, Masquerade, PaperKid, the Shader Gallery, Sky Hopper,
  Snowline), each with nothing in its log.
- **A published player is named after its game** when its preset names none; the stock player's
  name was the default while templates supplied the player.
- **Not yet:**
  - the Export dialog's new card and rows are not yet seen by the user;
  - the tool that exports is still a checkout's: the official plugins' manifests are read from its
    `Code/Plugins`, which an editor distribution has elsewhere (S8);
  - a first web publish (no `wwwroot/` in the generated player yet) also ships an unfingerprinted
    `main.js`, identical to the fingerprinted one and referenced by nothing; a second does not.
    To revisit (the user's request, 2026-12-16): giving the page items the SDK's own metadata,
    naming them by full path, removing them from Content after the static web assets take them,
    and naming them at evaluation as linked items each left it there or made it worse;
  - the samples' Steam Deck presets named the Deck's template, built for its older glibc; a
    published Linux player links this machine's, so the Deck needs its own route;
  - an Android export refuses every game, its own package being one a template cannot carry
    (S6; built 2026-12-17, below);
  - no test publishes a real web player; the generator and the staging have unit tests, and the
    export was run by hand;
  - a game part outside the checkout does not pass its own references' native archives to the
    link (the engine's reach them through the web player).

## S6: built, 2026-12-17

- **The route is a NativeAOT shared library** for `linux-bionic-arm64`, `libmain.so`, which SDL's
  Java activity loads and enters through `SDL_main`. The native entry (`native/AndroidMain.c`)
  sends stdout and stderr to logcat and calls the managed `DiligentMain` the generated player
  exports. The user chose it over the platform workload's activity.
- **Every Android export publishes the game's own player,** as the desktop and the web do; the
  prebuilt Android player and its template are no longer shipped. `PlayerProject` writes an
  Android project (a library whose `Main` is entered from `DiligentMain`), and
  `Diligent.Player.Android` is now the library it is built on: its package carries the build
  files that link NativeAOT for the phone with the NDK, the native entry, the app's Gradle project
  and SDL's Java glue. The publish puts the Gradle project beside the library and the export
  builds the APK from it. Publishing needs a Linux host and an NDK (`ANDROID_NDK_HOME`, or the
  newest under the SDK's `ndk/`).
- **The native libraries are linked into the library:** each binding names its Android archive
  (`AndroidNativeArchive`), a closure target gathers them over project references, SDL's whole,
  and the packages carry them under `native/android-arm64/`. The 17 archives are tracked like the
  wasm ones. Five bindings have no Android build and are the editor's alone (the distance field
  baker, FBX, glTF, geometry processing, texture compression).
- **What the first runs on a Pixel 6 found:** the `linux-bionic` runtime is .NET's Linux build,
  so `OperatingSystem.IsAndroid()` is false there and the engine asks `RunningSystem.IsAndroid`;
  and its cryptography is OpenSSL, which a phone lacks, so the engine's entropy reads
  `arc4random_buf` there. Sky Hopper, exported from its Android preset, starts its run behaviour
  and its first level, and the user played a level on the phone.
- **Export templates are gone,** the last reader of them being the Android export: the registry and
  the manifest, the Export dialog's template row and its card, the Preferences' templates folder,
  the MCP preset tools' `template` and `templates`, and the export's checks of a template's
  plugins. A preset of version 2 or before and an editor settings file of version 1 still read,
  their template fields dropped. `BeefRT-Android` went with them.
- **The suites run on a phone** (2026-12-18): `Code/Tools/android-tests.sh` publishes each suite
  compiled ahead of time for linux-bionic-arm64, built as the player is (the shared
  `Diligent.Android.props` and `.targets` beside the player's own: NativeAOT with the NDK, the
  native archives linked in), and runs it over adb from `/data/local/tmp/diligent-tests` with the
  engine's data beside it. The suites are on xunit 4, the first that compiles a suite ahead of
  time. xunit names its tests with the platform's SHA-256, which is OpenSSL's on this runtime, so
  the runs alone load an OpenSSL the script builds with the NDK from openssl.org's source. The
  seven default suites (Core, Json, Messaging, VFS, VFS.Zip, Content, Scenes) pass on the phone;
  the first run found the Core tests asking `OperatingSystem.IsAndroid()` and the zip suite with
  no zlib linked in. The Beef test scripts went.
- **Not yet:** `Code/Tools/android-app.sh` exports one game at a time.

## S7: the plan, approved 2026-12-20

The launcher is today's project manager, taken out of the editor into a program of its own, with
two pages it lacks: the editor versions, and what a project's build and exports need.

### What is reused

The manager the editor shows with no project open already has most of the launcher's first page:
the recent projects as a list or a grid of their pictures, their menu, New Project's checks
(`ProjectManagerController.CheckNewProject`, `FolderNameFor`), the open gate for a project another
engine version saved (`DecideOpen`, the backup it offers), and the Samples tab, which reads a
release's `samples.json` and downloads each sample checked against its SHA-256
(`SampleDownloads`). These move, with their markup (`ProjectManager.xml`, `NewProject.xml`), into
a library the launcher links; they are not rewritten.

### The program

- **`Diligent.Tools.Launcher`,** one window on the engine's GUI, NativeAOT. It links the
  manager's library, the GUI, the shell, the HTTP client and the zip reader, and nothing of the
  pipeline or the editor.
- **Its pages,** one per tab: Projects and Samples (as today), Editors and Setup (below).
- **Its data** (its markup, the GUI's fonts and sheets) is a folder beside it, as the editor's is.
- **Command line:** `--open <project>`, `--page <name>`, `--release-files <url or folder>` (the
  release files read from a folder or a loopback server instead of GitHub, as the Samples tab's
  tests do today), `--screenshot <png>`, `--version`.

### The editors

- **A registry the launcher and every editor share:** `<user-data>/Diligent/editors.xml`, the
  editor versions this user has and how each was listed: installed by the launcher (into
  `<user-data>/Diligent/Editors/<version with its label>/`, which Remove deletes), a folder the user added (an
  editor unpacked by hand, which Remove only unlists), or a checkout's build (likewise). It also
  records the launcher that ran last. Every change reads the file, changes it and writes it whole
  through a temporary file, so two programs changing it lose nothing but a true race.
- **The Editors page:** each listed editor with its version, how it was listed, its folder and the
  projects that open with it; Show in Folder, and Remove, which asks first and names those
  projects. Add Folder lists a checkout or an unpacked editor. Below them, the versions the
  releases offer for this platform, each with Install, its progress and Cancel while it installs.
- **What a release offers** is read from an index in the release (`editors-<platform>.json`:
  version, archive, SHA-256, size), which S8 writes. A download is hashed as it arrives, kept
  under a temporary name, and checked before it is unpacked; failed or cancelled, it leaves
  nothing.

### Setup

What a project's build and exports need besides an editor, a line each with its state and what to
do about it: the .NET SDK and its version against the one the editor names, the `wasm-tools`
workload for the web, the Android NDK (`ANDROID_NDK_HOME`, or the newest under the SDK's `ndk/`),
and the package feed (the local folder, or GitHub Packages with the user's token, which the
launcher stores). The launcher says what to install; it does not install the SDK itself.

### Opening a project

- **The editor a project opens in** is the one of its `engineVersion` (`Project.xml`). With none
  of that version listed, the launcher offers to install it, or to open it in the newest one listed,
  through the open gate as today (an older project backed up first, or not, and restamped).
- **The launcher starts the editor** with the project and `--launcher <its path>`, and stays open.
- **The editor always has a project.** Close Project, and an editor started with no project, start
  the launcher (the one `--launcher` named; else the registry's last; else the one beside the
  editor's install) and the editor exits. The editor's own manager view goes.
- **New Project applies the template** of the editor version picked (closing what S2 left: the
  editor's New Project made a bare layout). It asks for no language: the game's code is C#.

### Steps

1. **Measure:** which of the manager's types tie it to the editor and the pipeline (done; below).
2. **`Diligent.Editor.Projects`,** the headless half: the recent list, the open gate, New
   Project's check, the controller and a project scaffold `EditorProject.Create` wraps, out of
   `Diligent.Editor.Project` (which brings the cook and the pipelines). The types keep their
   namespace, so their callers change only their references and the saved recent list needs no
   rename.
3. **`Diligent.Editor.Look`,** the editor's look: its resources, the accents, `EditorUiSettings`
   (a new namespace, with a rename so saved settings still read) and a host that sets the GUI up
   on a window with the fonts, the sheet and the user's theme overrides. `EditorWindow` keeps the
   frame, the status bar and the toasts.
4. **`Diligent.Editor.ProjectManager`:** the view, the samples and a download any release file
   reuses (a sample, an editor), out of `Diligent.Editor.App`, with the manager's behaviour apart
   from the editor's session; the editor's manager mode becomes a thin adapter over it.
5. **`Diligent.Tools.Launcher`,** the program: its window, the recent list in a file of its own
   (`projects.xml`, which the launcher and the editors of any version share without one rewriting
   the other's settings; the first start takes the list from `editor.settings.xml`), and the size,
   start time and trimming warnings of its NativeAOT build.
6. **The editors:** the registry, the Editors page, the release index, install and remove. The
   Samples tab's download becomes one any release file reuses (a sample, an editor) here, where
   a second kind of file first needs it.
7. **Setup.**
8. **Opening:** the editor of a project's version, the handoff both ways, and the editor without
   its manager mode.
9. **New Project from the template.**

### Measured, 2026-12-20

Compiling the manager (its view, controller, registry and samples) and the editor's window with
the Foundation libraries alone named every tie to the editor and the pipeline, each a small type
filed beside heavy ones:

- the recent projects' settings (`RecentProjectsSettings`) in `ProjectFiles.cs`, beside the export
  presets and the log; the open gate's types and `EngineVersionRelation` in the project library's
  `SmallTypes.cs`, beside the cook's; New Project's check in `ExportResult.cs`;
- the window's look (`EditorUiSettings`, `EditorWindowSettings`) in `EditorSettingsSections.cs`,
  whose only heavy tie is two play helpers over `EditorContext`; `NoticeKind` in the editor core's
  `SmallTypes.cs`; the window itself (`EditorWindow`, `EditorResources`, `EditorStatusBar`) needs
  nothing else of the editor;
- `ScriptLanguageChoice`, a list that is always empty here, and `EditorProject.Create`, which the
  template replaces (step 6) and which the editor hands the manager until then.

The view needs nothing of the editor. The size, start time and trimming warnings of a NativeAOT
build are measured on the launcher itself (step 5): a spike would need copies of every type above.

### Built, 2026-12-20

Steps 2 to 5 are built. The launcher (`Diligent.Tools.Launcher`, over `LauncherProgram` in the
manager's library) shows the editor's look over the project manager, the recent list in
`<user-data>/Diligent/projects.xml`; the editor reads and writes the list there too. Open and New
Project start an editor (step 8, below); the launcher stays open. `--open`, `--page`
(projects, samples, editors or setup), `--release-files`, `--screenshot`, `--screenshot-after`, `--screenshot-exit` and `--exit-after`
are read. New Project asks for no language: a game's code is C#, in the project's own solution.

Its NativeAOT build (`PublishAot`, Release, linux-x64, measured 2026-12-20):

- **No trimming or AOT warnings.** The publish takes 37 s.
- **The executable is 6.6 MB;** the folder, without symbols and docs, 49 MB, of which the shader
  compiler (`libdxcompiler.so`, 31 MB) and the WebGPU backend (`libwgpu_native.so`, 9 MB) come with
  the GPU device. In a checkout the launcher compiles the GUI's shaders from their sources, as the
  editor does; a launcher that ships reads a cooked pack (`shaders.dpak`) and needs no compiler, so
  leaving it out of the launcher's publish is a follow-up.
- **From start to its first frame written as a screenshot and exit: 1.5 to 1.6 s** (three runs,
  Vulkan, validation off, over the checkout's data, so with the GUI's shaders from their sources).

Step 6 is built. An editor says what it is from its folder: a packed editor carries `editor.json`
at its root (version, label, display, build number, platform, created; the packer of S8 writes it)
with `Diligent.Tools.Editor` beside it; a checkout's version is read from `EngineVersion.cs`, and
its editor is the one built in it, debug first. `editors.xml` lists each editor's root, whether
the launcher installed it, and the launcher that ran last; the launcher records itself there as it
starts and lists the checkout it runs from. A project opens with the editor of its stamp that can
run: a packed one before a checkout, then a final release before a pre-release before a dev build,
then the higher build number (`EditorRegistry.Pick`). The Editors tab (the launcher's alone) reads
GitHub's list of the repository's releases and each release's `editors-<platform>.json`
(`editors-linux64.json`: version, label, display, platform, archive, sha256, size,
unpackedSize); with `--release-files` the folder's `releases.json` stands for the list and its
files for every release's. The download is the Samples tab's, made general (`ReleaseDownload`),
and an unpacked zip keeps its files' Unix modes, so the editor and its tools run.

Step 7 is built. The Setup tab runs the dotnet on the PATH, as a build would, off the frame:
`--list-sdks` against the .NET the listed editors build games for (the newest an editor names:
editor.json's `dotnet`, which S8's packer writes, or a checkout's `<TargetFramework>`), then
`workload list` for `wasm-tools` and `nuget list source` for the feeds. The Android line reads the
SDK the editor's export preferences name, else `ANDROID_HOME`, and finds the NDK as the export does
(both moved to `Diligent.Editor.Projects`, the preferences' section with the rename registered). The
feed is ready with an enabled folder source, or the organisation's GitHub Packages source with
credentials in the user's NuGet configuration. Store Token adds or updates that source through
`dotnet nuget` with the user's name and token (in clear text off Windows, where NuGet cannot
encrypt it); Add Feed Folder... adds a folder source. Each line that is not ready says what to do,
with a command to copy where one does it.

Step 8 is built. A project opens in the editor of its stamp (`EditorRegistry.PickFrom`); with none
of that version listed, the launcher asks: Show Editors, or Open in the newest listed
(`EditorRegistry.NewestFrom`), which then goes through the open gate decided for that editor's
version (`ProjectManagerController.DecideOpen` with the editor's version), an older project's
backup offered and the editor asked to stamp it. The editor stamps it (`--restamp`), since the
launcher cannot stamp a version other than its own. The launcher starts the editor with
`--project` and `--launcher <its path>`; each editor finds its own data. A project's badge compares its stamp with
the editor it opens in (`EditorRegistry.RelationFrom`), not with the launcher's version. The
editor always has a project: with none given it starts the launcher in its place before any window
comes up, and Close Project (always offered) and a project that does not open start the launcher
and exit (`LauncherLocation.Find`: the `--launcher` one, else the registry's last, else one at the
install's root or built in it). With no launcher to go to, Close Project keeps the project and
says so. The editor's manager mode, its `--release-files` and host_info's `screen` are gone.

Step 9 is built. New Project asks for a name, a location and the editor it is made for (the
listed editors, the newest first; the row hides when none is listed), and no script language: a
game's code is C#. The launcher applies that editor's game template
(`Data/Templates/Game`, through `ProjectTemplate.Apply`, as `dotnet new` would): the game's name
in the code and the file names, its lowercase form as the package id, the editor's version as the
package version, the manifest named and stamped for that editor, the project's folders made. A
folder holding a file the template would write is refused, and nothing is written. The launcher
records the project and starts the editor with `--project` and `--seed`, which seeds a project
that has no default scene yet. The package version is the one a packed editor's `editor.json`
names under `packages` (a dev release's `0.1.0-dev.<N>`), else its version. A checkout's editor
names none: a project inside the checkout builds the engine from source and does not need one,
and one outside it has its `DiligentVersion` set by hand.

### Not in S7

The launcher updating itself; installing the .NET SDK; nuget.org; macOS (open question 4).

## S8: built so far, 2026-12-21

- **A release comes from the `release` branch.** A push there runs `.github/workflows/release.yml`
  on the commit pushed. Its version is the one the source names (`Code/Tools/engine_version.py`):
  with the engine's label `dev` the pre-release `v<number>-dev.<commit count>`, with no label the
  final `v<number>`, with another label the pre-release `v<number>-<label>`. A version already
  tagged is refused. Run by hand, the workflow builds everything and publishes only when asked:
  a dry run.
- **What it publishes:** the engine's packages at that version, pushed to the org's GitHub
  Packages feed first; then a GitHub release tagged `v<version>` holding, for Linux64 and Win64,
  `diligent-editor-<version>-<platform>.zip` with its index `editors-<platform>.json` (what the
  Editors tab reads) and `diligent-launcher-<version>-<platform>.zip`. The packages workflow
  packs on every push to master and no longer releases on a tag. The native libraries are built
  by one reusable workflow (`natives.yml`) that both call.
- **The packer,** `Code/Tools/pack-release.py`, is the same in CI and on a desktop. The editor is
  published self-contained (open question 3, decided 2026-12-21: it runs with no .NET runtime
  installed, and a preview runtime moving on does not break it), with the engine's data
  (Branding, Editor, Engine, Templates), the distribution marker, each official plugin's
  `Plugin.xml` and `Data/` under `Data/Plugins/<id>/`, and `editor.json`, which names the version
  its packages were packed at (`packages`). The launcher is NativeAOT with Branding, Editor and
  Engine. Debug symbols and documentation files are left out; the zips keep their files' modes.
- **Linux carries its own SDL3,** built shared from the vendored source with the other native
  libraries, since some distributions do not package SDL3 (Ubuntu before 25.04).
- **Measured on Linux, 2026-12-21:** the editor publishes in 400 s; its zip is 76 MB, 186 MB
  unpacked. The launcher publishes in 28 s; its zip is 24 MB, 65 MB unpacked. The unpacked editor,
  outside any checkout, finds its data and the plugins' files, makes a project, seeds it and cooks
  it with nothing in its log.
- **Not yet:** a release run on CI, and the Windows build of either; installing an editor from a
  release through the launcher, and adding an unpacked one from a folder; release notes beyond
  what the workflow writes; the launcher carries DXC (31 MB) it may not need; the binaries'
  `EngineVersion` still says `0.1.0-dev`, so an editor's About shows that, while its folder and
  editor.json say the release's version.

## Found playtesting the exports, for later

What playing the exported games turned up, and where each stands:

- **The web export built from the feed ran in a browser** (the user's check, 2026-12-16): PaperKid
  outside the checkout, exported from the local feed alone, a Release build compiled ahead of time.
- **The Steam Deck route** (above, under Not yet), later.
- **Behaviour properties are declared like a component's** (the user's request, done 2026-12-17):
  a field marked `[BehaviorProperty]` is the property, with the attributes a component's field takes
  (`Range`, `Description`, `DisplayName`, `VisibleWhen`, `ReadOnly`, `Hidden`, `AsColor`,
  `References`), an enum by its names and a `Ref<T>` the engine binds before the start. What reads
  and writes the field is generated (`BehaviorPropertyGenerator`), and how it shows is cooked into
  the class. `Properties.Bind` stays for a value that is not one field. `Category` does nothing on
  one yet: the property grid groups only its top rows, and a behaviour's are under the behaviour.
- **The settings menu's graphics setting did nothing** (PaperKid, NativeAOT export, the user's
  check, 2026-12-16; fixed 2026-12-17): the game never bound the slider to the run's quality
  levels. It does now, as Sky Hopper does: the slider starts at the level played at, a step
  switches at once and the label follows it. The slider still has no marks.

## Open questions

1. **Package granularity:** one package per assembly with meta-packages over them (proposed), or
   fewer, larger packages.
2. ~~The engine's data~~ **Decided 2026-12-20: inside the editor's install,** since only the
   editor cooks. A player built from packages outside an editor still needs `--data-root`.
3. ~~The editor's size~~ **Decided 2026-12-21: self-contained** (76 MB zipped, 186 MB unpacked
   on Linux), so it runs with no .NET runtime installed and a preview runtime moving on does not
   break it.
4. **Windows and macOS:** the launcher and the editor on each, and which hosts export to which
   platforms.
