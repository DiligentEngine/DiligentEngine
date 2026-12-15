# PaperKid's authoring tools

PaperKid is built through the engine editor's MCP tools (open the project with
`Diligent.Tools.Editor <this project> --mcp`, which listens on 7405, the port `mcp.py` uses unless
`MCP_PORT` says otherwise). These scripts drive them; none of this is game content. They are
PaperKid's own tools, ported to this engine's asset envelopes and schema keys, with the scripting
ones remade around behaviour classes.

- `mcp.py`: a small MCP client (`python3 mcp.py http <tool> '<json args>'`, or `--list`).
- `pkgen.py`: scene and prefab XML built from the running editor's `component_schema`, so a
  component record starts from the engine's own defaults; `assets()` lists the project's assets
  by short type name.
- `setup.py <raw-dir>`: a fresh project's first run, what the rest builds on: the plugins the
  game needs (navigation and particles, which a project enables and a reopened editor loads), the
  fonts and the audio imported from `<raw-dir>` (the files `CREDITS.md` lists), the Blender
  scripts' models (`KidBike.glb` into `Models/KidBike`, the town's `<Name>Model.glb` into
  `Models/Town`), the primitive meshes, the input map, the minimap's render texture, a navigation
  zone per block, the scenes the blocks are written into, the manifest's settings and the export
  presets. A rerun finds everything by name and changes nothing.
- `behaviors.py`: one behaviour class asset per class the game's code registers (group
  `Behaviors`), which an entity's Behavior component names, and the project's run behaviour. It
  takes the place of importing a script: a script file WAS its own asset, and a C# class is not.
- `quality.py`: the three render quality levels (Low, Medium, High) and the project's list of
  them. The game's antialiasing is one of their fields here, where it was the post profile's.
- `kit.py`: the blockout kit's prefabs (houses, road, kerb, cars, pedestrian, junk, newspaper,
  delivery zone, the throw's guides, the effects' prefabs); writes `kit.json` (prefab name ->
  guid).
- `block.py`: the five blocks (one generator, `town()`, sized by the ring road's distance from
  the middle; the `BLOCKS` table is the difficulty ramp) and the Start scene. `block.py Block3`
  writes just that one. Bake a block's navigation after writing it (`page_open` the block, then
  `navigation_bake`). The look (`ENVIRONMENT`, `POST`) is written to two shared profiles,
  `Profiles/PaperKid Environment` and `Profiles/PaperKid Post`, which every scene's settings name;
  `asset_cook` after changing it.
- `fx.py`: the particle effects (Confetti, Sparkle, Dust, Puff) and the soft round sprite they
  use, written through `asset_data_write` from the engine's own new effect; `kit.py` wraps each in
  an `Fx*` prefab (the effect plus `Fx`, which removes it once the burst has played), and the
  scripts spawn those where things happen.
- `anim.py`: the property-animation clips (the marker's bob, the porch mat's pulse) and the
  throw guides' glowing unlit material, written through `asset_data_write`; `kit.py` puts them on
  the delivery zone's pieces and the AimDot and TargetRing prefabs.
- `touch.py`: the touch controls in the input map (Controls): a floating stick on the left half,
  Throw in the bottom-right corner, Pause small in the top-left. It replaces only the map's touch
  bindings, so it can run again after a change.
- `ui/*.xml` + `ui/PaperKidSheet.css` + `importui.py`: the screens on the engine GUI (Title, Hud,
  Cleared, Failed, GameOver, Pause, Settings) and the sheet that gives them the morning edition's
  look, the project's GUI sheet; `importui.py` checks each with `gui_validate`, imports them and
  cooks. The game script names the screens by id (`"{{{Title}}}"`, a braced id), so run
  `render.py PaperKidGame` after their first import.
- `scripts/*.cs.in` + `render.py`: the game's thirteen behaviour classes with `{{AssetName}}`
  placeholders (a prefab sharing a class's name is `{{Prefab:Name}}`, an animation clip
  `{{Clip:Name}}`); `render.py [<Name>...]` fills in the asset ids, writes the project's
  `Code/PaperKid/PaperKid.Engine/<Name>.cs` and builds
  `Code/PaperKid/PaperKid.Engine/PaperKid.Engine.csproj`. `--check` resolves without writing,
  `--draft` writes a nil id for an asset not made yet, and `--project <dir>` writes into another
  copy of the game. A name several assets answer to (each model's Walk clip) is refused: such an
  asset is a behaviour property, set where the prefab or the scene is built.
- `blender/kit3d.py`: the modelling kit the Blender scripts share (bevelled boxes, tubes, spheres
  and tori with palette materials, parts rigid on bones, a two-bone IK solve, static export, a
  preview studio).
- `blender/town.py`: the houses, the cars and the street furniture (bin, hydrant, cone, newspaper),
  each written as `<Name>Model.glb` and imported as `Models/Town/<Name>Model`; `kit.py` keeps each
  prefab's colliders and behaviours and shows its model in place of the blockout's primitives.
- `blender/pedestrian.py`: the pedestrian, rigged with a Walk clip (two 0.65 m steps a second),
  imported as `Models/Town/PedestrianModel`; `Pedestrian` turns the figure toward where it walks
  and plays Walk at its pace.
- `blender/animals.py`: the dog and the cat, from one four-legged builder and their proportions,
  each with Walk, Idle, Sit, LieDown and its own clip (Sniff, Groom), every clip starting and ending
  in the same standing pose; imported as `Models/Town/DogModel` and `Models/Town/CatModel`. The Walk
  carries its root one stride forward a loop, and its clip asset extracts that as root motion
  (horizontal): the model's animator moves the pet (Entity mode, aimed at the Pet entity by
  `block.py` through `pkgen.root_motion_entity`). On the
  title backdrop `Pet` steers each about its lawn and picks what it does at each spot, and
  `Stroller` sends the cars and the walkers across (`block.py`'s `start()`).
- `blender/kid_bike.py`: the kid on his bike, modelled, rigged and animated in Blender (the
  Ride and Throw clips) and written as `KidBike.glb`; run it with Blender in the background
  (`blender --background --factory-startup --python blender/kid_bike.py -- <out dir> [preview]`),
  import the .glb as `Models/KidBike`, and `block.py` places its prefab on the Bike entity.
  `Bike` plays Ride at the bike's speed and Throw on a throw.
- `drive.py`: a closed-loop playtest of Block1 over `pie_run` (laps the ring, throws at each zone
  once); start PIE and New game first.
- `look.py`: measures the 3D image of the title and the start of Block1 (brightness, crushed and
  clipped pixels), for tuning the shared look by numbers.

- `compare-accepted.txt`: the differences `Code/Tools/comparecontent.py` reports between this
  project and the one it was ported from that have been looked at and are right, each with its
  reason. Anything else that pass reports is a finding.

A fresh build, in order: the Blender scripts, writing their `.glb` files into `<raw-dir>`, then
`setup.py <raw-dir>` (and again, once the editor has reopened with the plugins), `render.py
--draft` (so the kit's prefabs find the behaviours' properties), `behaviors.py`, `fx.py`,
`anim.py`, `toon.py`, `kit.py`, `importui.py`, `render.py` again (now with every id), `block.py`,
`quality.py`, `touch.py`, then bake each block's navigation and cook.

THE EDITOR BUILDS AND LOADS THE GAME'S CODE WHEN IT OPENS THE PROJECT, once: after `render.py`
writes new ids into `Code/PaperKid/PaperKid.Engine/`, reopen the project before playing, or the run
is yesterday's assembly with yesterday's ids and nothing says so.
