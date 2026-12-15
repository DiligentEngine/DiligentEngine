# Snowline's tools

The scripts that build Snowline through the editor's MCP tools. They talk to a running editor with
the project open and its MCP server on (`Diligent.Tools.Editor <this project> --mcp`, which
listens on 7405, the port `mcp.py` uses unless `MCP_PORT` says otherwise; it reads the token the
editor writes). None of this is game content. They are Snowline's own tools, ported to this
engine's asset envelopes and schema keys, with the scripting ones remade around behaviour classes;
the generators that make no engine data (`terrain.py`, `blender/`) are unchanged. Each script's own header says what it makes,
what it needs first and how to call it. Generated files land in `generated/` (gitignored); the
imported copies live in the project's `Sources/`.

## In order

1. **Models** (Blender 5, headless; the shared modelling kit is `blender/kit3d.py`):
   - `blender/props.py`: the pines and rocks, the gate poles and flags, the finish, the gems and
     the kicker, into `generated/Props`.
   - `blender/rider.py`: the rider on the board, rigged, with its clips, into `generated/Rider`.
2. **Project setup**: `controls.py` (the input map, made the project's default) and `look.py` (the
   environment and post profiles every course shares).
3. **Each course** (`Meadow`, `Forest`, `Ridge`):
   - `terrain.py <course>`: the heightfield, the splatmap, the layers' textures and the course line,
     from the course's table of rules (its bends, its groomed width, its forest, a shortcut, a gap).
   - `importall.py <course>`: imports those and the models, and makes the course's terrain asset.
4. **Sounds**: `sounds.py` (wind, the gem chime and the avalanche's rumble, generated; with
   `--kenney <dir> --music <dir>`, the Kenney sound effects and the two music tracks; with
   neither, what is already in `generated/Audio`).
5. **First run**: `setup.py`: the title's thumbnails, a draft of the behaviours' code
   (`render.py --draft`), the course scenes to write into, the screens on the engine GUI
   (`ui/*.xml`, checked with `gui_validate`, styled by `ui/SnowlineSheet.css`, the project's GUI
   sheet), the manifest's start scene and the export presets. Then `behaviors.py`: one behaviour
   class asset per class the game's code registers, and the project's run behaviour. It takes the
   place of importing a script: a script file WAS its own asset, and a C# class is not. The editor
   builds and loads the game's code when it OPENS the project, so reopen it between the draft and
   this. `quality.py` writes the three render quality levels, which is where this engine keeps the
   antialiasing the post profile used to carry.
6. **Shared assets**: `effects.py` (the track marks), `particles.py` (spray, powder, the gem's
   sparkle, the avalanche), `ghosts.py` (the ghosts' materials), `gems.py` (the sparkle prefab),
   `gates.py` (the gate and finish prefabs) and `graph.py` (the rider's animation graph).
7. **The scenes**: `course.py <course>` writes a course's scene: the terrain and its vegetation, the
   course line, the rider, the gates, the gems, the kickers, a gap, the medal ghosts, the player's
   ghost, an avalanche and the camera, each placed by the course's rules (`RULES`).
8. **The behaviours' asset ids**: `render.py` (every template in `scripts/`) fills each one's
   `{{Asset}}` placeholders with the ids now made, writes the project's
   `Code/Snowline/Snowline.Engine/<Name>.cs` and builds the game's Engine part; `render.py --check`
   reports without writing, and `--project <dir>` writes into another copy of the game. Reopen the
   project afterwards: a run started before the build is yesterday's assembly with yesterday's ids,
   and nothing says so.
9. **The title's pictures**: `thumbnails.py [course ...]`, a screenshot of each course's scene.

`snowgen.py` is the scene and prefab writer the rest use (every record starts from the running
editor's schema defaults; PaperKid's `pkgen.py`), and `mcp.py` the client they share.
`compare-accepted.txt` is the other half of `Code/Tools/comparecontent.py`, which checks this
project's authored values against the ones the game shipped with: a difference that has been
looked at and is right is listed there with its reason, and anything else is a finding.

## Playtests

`course.py <course> autopilot` makes the rider steer itself down the course line, for measuring a
course with `pie_run`; `spin=<stick>` and `grab` add a held spin and grab in the air. Regenerate
the scene without them before committing it.

To ride Forest or Ridge in a playtest the save needs a bronze on the course before. Keep a copy of
`Editor/Snowline.save.xml` and put it back afterwards; it holds the player's own times and ghosts.
