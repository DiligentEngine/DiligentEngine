# PaperKid

A small arcade paper-route game, built entirely through the engine's MCP tools, where every
missing or wrong tool or engine behaviour was fixed in the engine as part of the work. It is built
again here by its own authoring scripts (`Tools/`), ported to this engine's asset envelopes and
schema keys, with its thirteen gameplay classes written as C# behaviours the editor builds: the
projects of the engines it has lived on are not interchangeable.

![PaperKid, riding a block](../../../Documentation/Images/PaperKid-Play.png)

## The game

Ride a bike round a town block with a stack of papers and a countdown, and throw papers onto the
porches of the subscriber houses before time runs out. A soft auto-aim leans each throw toward
the nearest subscriber ahead. Cars and pedestrians move around the block on the navmesh, and bins,
hydrants and cones stand on the verges: hit any of them and you crash, losing speed and a few
seconds. Meet the block's quota to clear it; run out of time, or of papers, and you lose a life.

Five blocks on a difficulty ramp, from a 48 m ring road to an 80 m one, with more subscribers, a
higher quota, busier and faster traffic and less time for the distance. Three lives; a failed
block replays from the score you had when it started. A delivery scores 100 and a clear adds 5
for every second left. The HUD shows the time, deliveries, papers, score and lives, and a
minimap: a top-down render texture of the block with the subscribers (dimmed once delivered) and
the bike, turned to its heading. A title screen over a street going about its day (cars and
people crossing, a dog and a cat pottering on the lawn) with settings (master, music and effect
volumes, and the graphics level: Low, Medium or High), a pause menu, block cleared and failed
screens, and a Game over or route complete summary.

The feel: chiptune music on the menus and across the blocks, a sound for every throw, delivery
and crash, and a ticking clock in the last ten seconds; at fifteen, "Hurry up!" and the block's
music speeds up. A cleared block is celebrated before its screen: the clock stops, a banner drops
in, confetti bursts over the rider and the street eases into slow motion under a fanfare. A
delivery sparkles off the porch, a crash kicks up dust and a paper puffs where it lands. The
screens are printed newsprint: cream cards with an inked edge, slab-serif headlines and condensed
type for the HUD and text. The markers over the subscribers bob and their porch mats breathe, the
bike leans into turns and wobbles after a crash, the camera shakes on a crash, and a delivery's
points rise from the score. Near a subscriber, a throw is shown before it is made: a trail of
glowing dots along the paper's path and a ring spinning on the porch it is pulled toward.

Controls: WASD to ride and steer, Space to throw, Escape to pause; the arrows and Enter drive the
menus. A gamepad works throughout: the left stick to ride and steer, A (cross) to throw and
confirm, Start (Options) to pause. On a touch screen: a stick anywhere on the left half to ride and
steer, a button in the bottom-right corner to throw, a small one in the top-left to pause, and a
tap on the menus; they show once the screen is touched (`Tools/touch.py` binds them).

## Project layout

- `Project.xml`: the manifest: the start scene, the run behaviour, the input map, the GUI style
  sheet, the fonts, the quality levels and the render resolution (1280x720, letterboxed).
- `Code/PaperKid/`: the game's own plugin package, its manifest `Plugin.xml` enabled in
  `Project.xml`. Its Engine part, `PaperKid.Engine/`, holds the game's thirteen behaviour classes,
  one per file, which the editor builds and loads when the project opens. `Tools/render.py` writes
  them from the templates in `Tools/scripts`, filling in the asset ids they name. `PaperKid.slnx`
  with the `Directory.*` files is the solution around the package, built against the engine's source
  inside a checkout.
- `Sources/`: the raw sources: the UI markup and its sheet, the toon shader, the fonts, the sound
  effects, the music and the Blender models.
- `Content/`: the asset envelopes (`*.xasset`) and their sidecars: the five blocks and the title
  scene, the blockout kit's prefabs, each block's baked navmesh, the minimap's render texture, the
  audio clips, the markers' animation clips, the particle effects, the UI theme and the shared
  environment and post profiles every scene uses.
- `Tools/`: the authoring scripts that drove the editor's MCP tools to build the game (the first
  run's setup, the kit, the block generator, the behaviour templates with their asset ids, a
  closed-loop playtest). Not game content; `Tools/README.md` says what each does.
- `export_presets.xml`: the export targets (Linux desktop, Steam Deck, Web).
- `CREDITS.md` and `Licenses/`: the music (Juhani Junkala, CC0), the fanfare (celestialghost8,
  CC0), the sound effects (Kenney, CC0) and the fonts (OFL, and Apache 2.0). The kid on his
  bike, the houses, cars, street furniture, people and animals are modelled, rigged and animated
  in the project by Blender scripts (`Tools/blender/`); the road, kerbs and lawns are primitives.
- `Cooked/`, `.cache/`, `Editor/`, `Dist/`: generated, and gitignored; the tools rebuild them.

Open the project from the editor's project manager.
