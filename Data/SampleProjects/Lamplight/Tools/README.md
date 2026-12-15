# Lamplight's tools

The scripts that build Lamplight through the editor's MCP tools. They talk to a running editor with
the project open and its MCP server on (`Diligent.Tools.Editor <this project> --mcp`, which
listens on 7405, the port `mcp.py` uses unless `MCP_PORT` says otherwise; it reads the token the
editor writes). None of this is game content. They are Lamplight's own tools, ported to this
engine's asset envelopes and schema keys, with the scripting ones remade around behaviour classes;
the generators that make no engine data (`blender/`) are unchanged. Each script's own header says
what it makes, what it needs first and how to call it. Generated files land in `generated/`
(gitignored); the imported copies live in the project's `Sources/`.

## In order

1. **Models** (Blender 5, headless; the shared modelling kit is `blender/kit3d.py`):
   - `blender/manor.py`: the manor kit on its 2 m grid (wall, doorway, door, corner post, floor)
     and the furniture (table, oil lamp), into `generated/Manor`.
   - `blender/grounds.py`: the grounds kit (hedge and its corner, the garden wall and its piers,
     an iron gate, a lantern post, grass, gravel, flagstone and cobble tiles, a hay bale, a
     trough), into `generated/Grounds`; `blender/loot.py`: the purse, candlestick, key and
     ledger, into `generated/Loot`.
   - `blender/thief.py`: the thief, rigged, with its clips (Idle, Walk, Sneak, Run, Crouch), into
     `generated/Thief`; `blender/guard.py`: the guard with his lantern (Idle, Walk, Run, Look),
     into `generated/Guard`. Both stand on `blender/figure.py`'s shared rig and gaits.
   - `importmodels.py`: imports them, the kits into `Models/Manor` and `Models/Grounds`, the loot
     into `Models/Loot`, the thief and the guard into `Models`, a group per model. Without
     Blender, copy the built models from `Sources/` into `generated/<Folder>/` by those groups.
2. **Project setup**: `setup.py` (the plugins the game uses, the UI font, made the default, the
   Sphere primitive and the export presets; it stops after enabling the plugins, so reopen the
   project and run it again), `controls.py` (the input map, made the project's default), `look.py`
   (the night environment and the post profile every level shares), `materials.py` (the put-out
   lamp's and the pebble's), `surfaces.py` (what floors are made of, as physical materials),
   `sounds.py` (footsteps on each surface, the loot's jingle and chime, the rain, all generated) and
   `effects.py` (the rain). `graph.py` writes the thief's and the guard's animation graphs.
3. **The game's code**: `quality.py` writes the three render quality levels, which is where this
   engine keeps the antialiasing; `importui.py` imports the screens on the engine GUI and the
   guards' meter (`ui/*.xml`, each checked with `gui_validate`, styled by `ui/LamplightSheet.css`,
   the project's GUI sheet). `render.py --draft` (with `--project <dir>` for a fresh copy of the
   game, which needs the game's package, `Code/Lamplight/`, copied in first) writes the behaviours'
   code into `Code/Lamplight/Lamplight.Engine/` from the templates in `scripts/` (a draft: the
   scenes it names are not made yet, so they are nil ids until the last run of render.py) and builds
   it. The editor builds and loads the game's code when it OPENS the project, so reopen it here;
   then `behaviors.py` makes one behaviour class asset per class the code registers, and the
   project's run behaviour (`Lamplight`: the title, HUD, pause, results and saves). It takes the
   place of importing a script: a script file WAS its own asset, and a C# class is not. The classes:
   the thief (`Thief`, `Footsteps`, `LightMeter`), the guard (`Guard`, whose meter is the
   `GuardMeter` screen), the quarter-turn camera (`CameraRig`), the wall that fades out of the
   camera's way (`CutawayWall`), lamps (`Lamp`) and torches (`Flicker`), doors and gates (`Door`),
   the pebble (`Pebble`), loot and targets (`Loot`), the exit (`Exit`), checkpoints (`Checkpoint`)
   and the upper floor's bell (`Alarm`). Then `prefabs.py` writes the prefabs that use them (the
   pebble).
4. **The levels**: `level.py` writes each level's scene from its table in `levels.py` (the
   Gardens, the Stable Yard, the Ground Floor, the Cellars, the Upper Floor, and the test Room):
   ground, wall runs and their openings, props, lamps, guards and their rounds, loot, the target,
   the exit, checkpoints, rain; it bakes each level's navigation, and makes the first level the
   project's default scene.
5. **The behaviours' asset ids**: `render.py` fills each template's `{{Type:Name}}` placeholders
   with the ids now made, writes the project's `Code/Lamplight/Lamplight.Engine/<Name>.cs` and
   builds the game's Engine part; `render.py --check` reports without writing, and `--project <dir>`
   writes into another copy of the game. Reopen the project afterwards: a run started before the
   build is yesterday's assembly with yesterday's ids, and nothing says so.

`scenegen.py` (the scene document writer) and `mcp.py` (the MCP client) are the helpers the others
share. `compare-accepted.txt` is the other half of `Code/Tools/comparecontent.py`, which checks this
project's authored values against the ones the game shipped with: a difference that has been
looked at and is right is listed there with its reason, and anything else is a finding.
