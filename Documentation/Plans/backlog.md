# Backlog

> The work queue: what is in flight on a branch or owed before it can merge, then what waits.
> Update it in the same commit as the work; an item leaves when it is done (its commits are the
> record). Check it, and the status lines in `Specs/`, before saying what is queued.

## In flight

- **`performance-pass`** (18 commits, pushed): the draw and editor speed work from
  `Specs/performance-pass.md`. Owed: a rebase onto master, the full battery, a force-push.
- **Owed on master:** the full battery after 9483846a (pie_run text entries and add_track field
  resolution were tested by their own suites only).

## Queued

- **A NaN position poisons a node's layout for good** (user 2026-12-20): a game that writes NaN
  to a node's `Position` once (a projection before the screen has a size) leaves the node and its
  children at NaN width ever after. `Arrange` (`Layout/Node.Measure.cs`) sizes with
  `MathF.Max(0, ...)`, which keeps a NaN where C++'s `Max` returned 0. Fix: treat a non-finite
  position as unset in the `Position` setter, and keep a NaN out of the arranged size. Test: one
  NaN write, then a sane layout on the next pass.

- **The Code node** in the Assets panel (`Specs/code-node.md`, approved 2026-12-15, not built).
  Open: whether it also lists the project's plugin packages under `Plugins/`.
- **Shipping** (`Specs/shipping.md`): S7 the launcher (its plan approved 2026-12-20, six steps,
  the first a measurement), then S8 releases from CI; the spec's open questions 1, 3 and 4
  (package granularity, a self-contained or framework-dependent editor, Windows and macOS hosts). Also left from S6: `android-app.sh` exports
  one game at a time; the Steam Deck route.
- **Web export documentation:** a web build turns reflection-based System.Text.Json off, so game
  code that calls `JsonSerializer` needs a source-generated `JsonSerializerContext` there (found by
  a game that crashed with JsonSerializerIsReflectionDisabled). No engine code is affected.

## Parked

- **A NullReferenceException in the mesh page** (`MeshEditorPage.cs`, `PointComponentAtMesh`, from
  `OnUpdate`), reported once and not reproduced in Debug or Release. Waits for a Debug stack trace;
  no guard until the cause is known.
