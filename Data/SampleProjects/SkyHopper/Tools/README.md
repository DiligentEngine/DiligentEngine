# Sky Hopper's authoring tools

Sky Hopper is built through the engine editor's MCP tools (open the project with
`Diligent.Tools.Editor <this project> --mcp`, which listens on 7405, the port `mcp.py` uses unless
`MCP_PORT` says otherwise). These scripts drive them; none of this is game content.

- `mcp.py`: a small MCP client (`python3 mcp.py http <tool> '<json args>'`, or `--list`).
- `behaviors.py`: one behaviour class asset per class the game's code registers (group
  `Behaviors`), which an entity's Behavior component and the project's run behaviour name. It
  takes the place of importing a script: a script file WAS its own asset, and a C# class is not.
- `controls.py`: the input map (Controls), its five actions and their key and pad bindings, made
  the project's default. `touch.py` adds the touch bindings over it.
- `quality.py`: the three render quality levels (Low, Medium, High) and the project's list of
  them, High the default.
- `environment.py`: the environment profile the five levels are lit and drawn by (Profiles), the
  sky among it. Each level's environment record names the profile and takes everything from it, so
  a project built again draws the engine's default sky until this runs.
- `fonts.py`: the GUI's two fonts as the game draws them: Roboto-Bold and Lilita One as distance
  fields, sharp from the 14 pixel hints to the 84 pixel title, and Lilita One under the family the
  sheet names. Run it after importing the fonts and before `settings.py`.
- `settings.py`: the project's startup settings, looked up by name: the first scene, the run
  behaviour, the GUI's fonts, and the 1280x720 letterboxed render target.
- `codeids.py`: every asset id the game's code names, written into
  `Code/SkyHopper/SkyHopper.Engine/*.cs`: the screens, the levels, the music and sounds, the effects
  and the hero's clips. A project built again mints new ids, so the ids the code names are written
  from what it now holds; each constant names its asset by type and name there, and nothing in the
  script is a guid.
- `skygen.py`: scene and prefab XML built from the running editor's `component_schema`, so a
  component record starts from the engine's own defaults (PaperKid's generator, with Sky
  Hopper's id namespace, and bool and string script property overrides).
- `levels.py`: levels 4 and 5 (Bee Meadow, Cloud Fortress) from pieces: grass islands with their
  tiles turned to face out, single cubes, crates, bricks, rock platforms, bridges, and coins,
  enemies, bees, saws, spiky balls, hearts, gems and the flag. The sun, player, camera and scene
  settings come from Level3, so every level looks and plays alike. `levels.py Level4` writes one;
  a rewrite keeps the level's asset. The measures a route has to respect are in its docstring.
- `importui.py`: the game's screens on the engine GUI. `ui/` holds them: Title, Intro, Hud, Pause,
  Settings, LevelClear, GameOver, Victory and Fade (`.xml`), styled by `SkyHopperSheet.css`, the
  project's GUI sheet; the icons are the project's vector images (UI/Icons), shown by `<Image
  src="{guid}">`. It checks each with `gui_validate`, imports them into UI, makes the sheet the
  project's GUI sheet and cooks. A re-import keeps their ids, which
  `Code/SkyHopper/SkyHopper.Engine/PlatformerGame.cs` pushes the screens by (`codeids.py` writes
  them there).
- `ik.py`: the hero's inverse kinematics in every level: foot IK (the rig's detached feet met by
  the shins, the pelvis Body) and an aim of the head (Neck, Head) on the Player, which drive the
  Character model's animator below it. PlayerController turns the feet off in the air; Coin
  points the head at the nearest coin within reach.
- `touch.py`: the touch controls in the input map (Controls): a floating stick on the left half,
  Jump in the bottom-right corner, Pause small in the top-left. It replaces only the map's touch
  bindings, so it can run again after a change.

- `appicon.py`: the app icon, `Branding/AppIcon.png` (512 pixels: the HUD's star on a cloud in
  a dusk sky), which the Android preset's `androidIcon` names. It draws an SVG and renders it
  with librsvg through ctypes.

Levels 1 to 3 were built earlier through the editor's tools, one entity at a time; their hearts
and gems were placed afterwards through `scene_read` and `scene_write`. No script holds them, and
none holds the particle effects or the FX prefabs either, so those five levels, five effects and
five prefabs were carried over as data by `Code/Tools/portcontent.py`, written through this
engine's own scene and prefab writers. Running `levels.py` writes levels 4 and 5 again from their
generator, which is where they came from in the first place.
