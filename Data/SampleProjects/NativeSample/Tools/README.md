# NativeSample's authoring tools

NativeSample's content is built through the editor's MCP tools. The editor builds the project's
code as it opens it (the game's own plugin package in `Code/NativeSample/`, the parts its
`Plugin.xml` lists that the editor takes), so the Spin component, the game's behaviours and the
note asset type are there once it has opened. Start it on the project with the MCP server on:

```
Bin/bin/Diligent.Tools.Editor/debug/Diligent.Tools.Editor Data/SampleProjects/NativeSample --mcp
```

(port 7405, the one `mcp.py` uses unless `MCP_PORT` says otherwise), then run the script. None of
this is game content.

- `mcp.py`: a small MCP client (`python3 mcp.py http <tool> '<json args>'`, or `--list`).
- `scenegen.py`: scene XML built from the running editor's `component_schema`, so a component
  record starts from the engine's own defaults; the plugin's Spin component is in the schema while
  the plugin is loaded.
- `spinners.py`: the content. The Cube and Plane primitives, a note (Notes/Welcome, the Pipeline
  part's asset type), a behaviour class asset for each of the game's behaviours (Bobber, Showcase,
  NativeGame, each named like its class), and the scene Spinners (Scenes/Spinners), made the
  project's default: a floor, a row of five cubes that each spin at their own rate about their own
  axis, and a carousel whose hub turns four arms, each carrying a cube that spins as well, lit by a
  sun under the default sky. Every cube is the Cube primitive on the default material, told apart
  by its tint. Each cube of the row bobs as well (Bobber, its period its own), the scene's
  behaviour is Showcase and the project's run behaviour is NativeGame. A rerun writes the scene
  over itself and makes nothing twice.
