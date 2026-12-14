# Shipping: packages, the launcher, projects and players

**Status: APPROVED, 2026-12-14.** Nothing here is built yet. The phases at the end are the order
of work, and each one starts with what it has to measure.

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
  Project.xml                    the engine's manifest, as today
  Content/  Sources/             the project's data, as today
  MyGame.slnx
  Directory.Packages.props       the engine version, one property, for every project below
  Code/
    MyGame/MyGame.csproj         the game: behaviours, components, its own plugin parts
    MyGame.Player/               the player: a one-line Main per platform family
  Plugins/<Name>/<Name>.<Part>/  a plugin package of the project's own, ordinary projects
```

- **The engine version is pinned once,** in `Directory.Packages.props`. `Project.xml`'s
  `engineVersion` stays as the stamp the launcher reads without building anything, and the
  editor keeps the two in step.
- **A plugin package of the project's own** is a set of ordinary projects, one per part
  (Engine, Pipeline, Tooling, Editor), referenced by the game. Its manifest stays `Plugin.xml`.
- **Third-party code** is an ordinary `PackageReference` in the game's project.
- **In an engine checkout** one property (`DiligentFromSource`) swaps every engine
  `PackageReference` for a `ProjectReference` into the checkout's `Code/`, so the samples and the
  engine's own development build against source with no packing step.

### The editor runs a project's code

- **One build, one load.** The editor builds the game's project with `dotnet build` (the SDK on
  the path, as today) and loads its output into one collectible context: the game's assembly, the
  project's own plugin parts and the third-party assemblies they bring. The engine's and the
  official plugins' assemblies stay in the default context and are shared, as they are today.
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

- **The game is compiled into the player on every platform.** Each player project is a one-line
  `Main` over the engine's startup (`DesktopPlayerMain` today), referencing the game and the
  engine's player packages for its platform.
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

## Open questions

1. **Package granularity:** one package per assembly with meta-packages over them (proposed), or
   fewer, larger packages.
2. **The engine's data:** inside the editor's install (proposed, since only the editor cooks), or
   also as a package a headless build tool can restore.
3. **The editor's size** as a self-contained publish, and whether a framework-dependent build
   (the SDK is required anyway) is the better default.
4. **Windows and macOS:** the launcher and the editor on each, and which hosts export to which
   platforms.
