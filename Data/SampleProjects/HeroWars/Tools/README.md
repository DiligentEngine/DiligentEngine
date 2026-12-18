# HeroWars' authoring tools

HeroWars is built through the engine editor's MCP tools (open the project with
`Diligent.Tools.Editor <this project> --mcp`, which listens on 7405). These scripts drive them;
none of this is game content. To build the project again, in this order:

1. `importart.py <original>`: the art, sounds and font from a clone of the original project
   (`<original>` holds `GameAssets/` and `HeroWars/`); runs `atlas.py` for the explosion atlas
   (into `$HW_SCRATCH`, or `generated/`).
2. `controls.py`: the input map (Controls: Move, Fire, Start, Retry, Exit), the project's default.
3. `behaviors.py`: a behaviour class asset per class the game's code registers (build the code
   first: Project > Build and Reload Code, or `code_reload`).
4. `scenes.py`: the five prefabs and the three scenes (Start, Main, GameOver), built by `hwgen.py`
   from the running editor's `component_schema`.
5. `importui.py`: the screens (`ui/Start.xml`, `Hud.xml`, `GameOver.xml`) and their sheet
   (`ui/HeroWarsSheet.css`, its pictures filled in by name), the sheet made the project's.
6. `settings.py`: the start scene, the run behaviour, the UI font and the render size.
7. `codeids.py`: the asset ids the C# names, written into `Code/HeroWars/HeroWars.Engine/*.cs`;
   then `code_reload` again.

`mcp.py` is the MCP client the others use (`python3 mcp.py http <tool> '<json args>'`).
