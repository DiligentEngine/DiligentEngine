# HeroWars

A remake of HeroWars, a 2D vertical space shooter first made in 2020 with the Stride (Xenko)
engine ([jayrulez/XenkoSpaceShooter](https://github.com/jayrulez/XenkoSpaceShooter)), built
through the engine editor's MCP tools as the other samples are. Its gameplay is nine behaviour
classes and a run behaviour, C# in `Code/HeroWars/HeroWars.Engine/`.

## The game

A start screen (the galaxy, "Click or press Enter to start" blinking), then the main scene: an
orthographic view 6 by 4.5 units over a scrolling star field. The player's ship starts at the
bottom; the arrow keys fly it at 5 units a second inside the screen, and Space held fires a laser
every 0.17 s. Enemy ships come every second (the first after 3 s) from the top, drifting down and
sideways and firing bullets down; a green pill falls every 10 s. A laser kills an enemy (an
explosion, a point); an enemy bullet or ship hitting the player costs one of its 10 hit points
and shakes the screen; a pill gives one back. At none left: the game over screen with the score
and the high score (saved), Retry and Exit. The music loops at a quarter volume.

Controls: arrows (or the left stick) to fly, Space (or A) to fire; Enter, Space, a click, A or
Start to start; Enter or A to retry, Escape or B to exit, or click the buttons.

## Changes from the original

- The player flies diagonally too (the original took one arrow at a time).
- A hit shakes the screen for half a second: the original set a shake up but left it empty.
- Enemy bullets and pills leave the screen before they go (the original removed them at the
  screen's bottom edge, half still showing).
- The explosion frames (RGB on black) are drawn additive, so their black does not show.
- The game over screen shows the score and the high score; the high score is kept in the game's
  save rather than a score.txt beside it.
- The text is Kenney's kenvector future rather than Stride's default font.
- Collisions are box overlap checks in code with the original colliders' sizes, not physics.

## Project layout

- `Project.xml`: the start scene, the run behaviour (HeroWarsGame), the input map, the GUI
  sheet and font, and the render target (960x720, letterboxed: the original's 4:3).
- `Code/HeroWars/`: the game's plugin package; `HeroWars.Engine/` holds the behaviours.
- `Sources/`, `Content/`: the imported sources and their asset envelopes.
- `Tools/`: the authoring scripts (see `Tools/README.md`).
- `export_presets.xml`: the Windows Desktop export.
- `CREDITS.md` and `Licenses/`: Kenney's art is CC0; some of the original's assets have no known
  licence (listed in CREDITS.md).
