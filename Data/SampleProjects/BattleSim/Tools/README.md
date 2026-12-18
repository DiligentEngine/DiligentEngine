# BattleSim's authoring tools

BattleSim is built through the engine editor's MCP tools (open the project with
`Diligent.Tools.Editor <this project> --mcp`, which listens on 7405). These scripts drive them;
none of this is game content. To build the project again, in this order:

1. Build the code (Project > Build and Reload Code, or `code_reload`), then `behaviors.py`: a
   behaviour class asset per class the game's code registers (Fighter, BattleManager,
   BattleSimGame).
2. `importui.py`: the screens (`ui/Title.xml`, `Hud.xml`, `Win.xml`, `Lose.xml`), the fighters'
   plate (`ui/FighterPlate.xml`, a billboard's document) and their sheet
   (`ui/BattleSimSheet.css`), each checked with `gui_validate`; the sheet made the project's.
3. `scenes.py`: everything 3D, in one go, from the running editor's `component_schema`
   (`bsgen.py`):
   - `art.py`: the primitive meshes (Meshes) and the material palette (Materials);
   - `models.py`: the fighters' models, a prefab each (Models: Julius, Thor, SlimeBlue,
     SlimeGreen, Golem, Bat), built from the primitives;
   - `look.py`: the environment profile (Profiles/BattleSim Environment) and the post settings;
   - the two scenes, Title and Battle (Scenes), the stage and the six fighters.
   Each of the first three also runs alone.
4. `fonts.py`: the UI font (Roboto, from the engine's fonts), then `settings.py`: the start
   scene, the run behaviour, the UI font and the render size.
5. `codeids.py`: the asset ids the C# names (the screens and the Battle scene), written into
   `Code/BattleSim/BattleSim.Engine/*.cs`; then `code_reload` again.

Every script is safe to run again: it writes over what it made, keeping the ids.

`mcp.py` is the MCP client the others use (`python3 mcp.py http <tool> '<json args>'`).

A playtest drives the Battle scene's tunables through `pie_run` probes: the BattleManager scene
behaviour's `phaseNumber` (0 starting, 1 the player choosing, 2 the AI waiting, 3 a skill playing,
4 over), `actorName`, `turns`, `playerHp` and `enemyHp`, and the run behaviour's `phaseNumber`
(0 title, 1 battle, 2 result), `result`, `wins` and `losses`. At 1280x720 the title's Fight! is
at (506, 413), a result screen's Play again at (506, 449), the skill buttons at y 672 (x 318, 533,
746, 961) and the enemies' bodies at (818, 291), (1033, 400) and (906, 492).
