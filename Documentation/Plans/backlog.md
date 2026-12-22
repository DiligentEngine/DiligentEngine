# Backlog

> The work queue: what is in flight on a branch or owed before it can merge, then what waits.
> Update it in the same commit as the work; an item leaves when it is done (its commits are the
> record). Check it, and the status lines in `Specs/`, before saying what is queued.

## In flight

- **`code-as-files`**: code is files, named where it is used by its full type name; the
  behaviour class asset goes, and the Code browser is shown like Content, Code first
  (`Specs/code-as-files.md`, approved 2026-12-21; pushed). Built: classes named and
  described from their own registration; scenes, prefabs and the project name a class by its
  type, and the editor migrates a project's class assets when the game's code loads; the
  inspector and project settings pick a class from the game's of the slot's kind; a class the
  game does not declare, or of the wrong kind, is reported with the nearest names when the code
  loads, before an export, by scene_validate and by project_health; behavior_list gives each
  class's kind and properties. The class asset type, its creator, cook and product are gone; an
  old project's class assets are read as text by the migration. The samples are migrated and
  their authoring scripts name classes by type. The Assets panel browses Code and Plugins as it
  does Content, Code first. The full battery passed on it 2026-12-22 (230 projects, 9234
  tests, 75 skipped, none failed). Each sample's scripts that name a class were run in an
  editor on a copy of the sample 2026-12-22: every class reference they wrote matches the
  committed data.
- **`performance-pass`** (18 commits, pushed): the draw and editor speed work from
  `Specs/performance-pass.md`. Rebased onto master and force-pushed 2026-12-21; the full
  battery passed on it (230 projects, 9391 tests, 95 skipped, none failed).
- **Owed on master:** the full battery after 658e2aaa (Linux loads the SDL3 it carries, which
  every SDL host does; the launcher was run with it and the Projects and ProjectManager suites
  passed).

## Queued

- **No reflection in the engine** (user 2026-12-20: the engine does not use C# reflection; it does
  not hold under NativeAOT, whose trimmer strips what a reflected walk finds). Move what is left
  onto the generated field accessors and registries, and drop the `RequiresUnreferencedCode`
  annotations that go with it:
  - Shipped code: `SettingFields.cs` (`GetFields`, `GetCustomAttribute` over a settings type),
    `ReferenceShape.cs` and `SerializableComponentManager.cs` (`GetCustomAttribute` on a type),
    and the "by reflection" annotations on `NetworkManager` (replication deltas),
    `DefaultApplication`, `ApplicationRun.Scenes` and `SceneExportSupport` (resolve, prefab spawn):
    check each against today's code, since some may predate the generated accessors.
  - The editor: the field walks behind the inspector, the asset pages and the MCP tools
    (`FieldPropertySource`, `ReflectedFields`, `FieldJson`, `ComponentFieldAccess`, the plugin
    editor pages of Particles, Dialogue, Terrain, Physics and Audio, among others).
  The animatable property walk (Add Track) was moved onto the accessors on 2026-12-20.
- **Shipping** (`Specs/shipping.md`): S8 releases from CI, built 2026-12-21; the first release,
  v0.1.0-dev.837, is out. On Windows the launcher installed its editor and made a project, whose
  code did not restore: the engine's packages are on GitHub Packages, which asks every user for a
  token. Open, the user deciding: renaming the engine to Sedulous and publishing to nuget.org
  (the user owns the Sedulous account there; every package id needs the prefix, since eight
  binding ids are taken by others), or carrying the packages in the release as a local feed the
  launcher sets up. Then: test adding an unpacked editor from a folder; the spec's open questions
  1 and 4 (package granularity, Windows and macOS hosts) and S8's own "Not yet" list. Merging
  `performance-pass` waits until the release works end to end. Also left from S6:
  `android-app.sh` exports one game at a time; the Steam Deck route.
- **Web export documentation:** a web build turns reflection-based System.Text.Json off, so game
  code that calls `JsonSerializer` needs a source-generated `JsonSerializerContext` there (found by
  a game that crashed with JsonSerializerIsReflectionDisabled). No engine code is affected.

## Parked

- **A NullReferenceException in the mesh page** (`MeshEditorPage.cs`, `PointComponentAtMesh`, from
  `OnUpdate`), reported once and not reproduced in Debug or Release. Waits for a Debug stack trace;
  no guard until the cause is known.
