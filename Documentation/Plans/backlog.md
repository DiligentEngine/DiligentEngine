# Backlog

> The work queue: what is in flight on a branch or owed before it can merge, then what waits.
> Update it in the same commit as the work; an item leaves when it is done (its commits are the
> record). Check it, and the status lines in `Specs/`, before saying what is queued.

## In flight

- **Owed on master:** the full battery after the performance pass merged (2026-12-23; it passed
  on its branch before that branch was rebased after code as files). It also covers 658e2aaa
  (Linux loads the SDL3 it carries, which every SDL host does; the launcher was run with it and
  the Projects and ProjectManager suites passed).

## Queued

- **No reflection in the editor and pipeline** (user 2026-12-20: the engine does not use C#
  reflection; the engine and player were cleared 2026-12-23, `PORT_STATUS.md` question 6). What
  is left carries a [RequiresUnreferencedCode] that names what it reaches: the editor's field
  walks (`FieldPropertySource`, `FieldJson`, `SceneReference`, `ComponentFieldAccess`, the MCP
  list writes), the type lookups by name and the importers' settings walk could move onto the
  generated accessors; loading a game's behavior assemblies reflects by nature. Deciding how to
  handle them is the user's.
- **Shipping** (`Specs/shipping.md`): S8 releases from CI, built 2026-12-21; the first release,
  v0.1.0-dev.837, is out. On Windows the launcher installed its editor and made a project, whose
  code did not restore: the engine's packages are on GitHub Packages, which asks every user for a
  token. Open, the user deciding: renaming the engine to Sedulous and publishing to nuget.org
  (the user owns the Sedulous account there; every package id needs the prefix, since eight
  binding ids are taken by others), or carrying the packages in the release as a local feed the
  launcher sets up. Then: test adding an unpacked editor from a folder; the spec's open questions
  1 and 4 (package granularity, Windows and macOS hosts) and S8's own "Not yet" list. Also left
  from S6: `android-app.sh` exports one game at a time; the Steam Deck route.
- **Web export documentation:** a web build turns reflection-based System.Text.Json off, so game
  code that calls `JsonSerializer` needs a source-generated `JsonSerializerContext` there (found by
  a game that crashed with JsonSerializerIsReflectionDisabled). No engine code is affected.

## Parked

- **A NullReferenceException in the mesh page** (`MeshEditorPage.cs`, `PointComponentAtMesh`, from
  `OnUpdate`), reported once and not reproduced in Debug or Release. Waits for a Debug stack trace;
  no guard until the cause is known.
