# The gallery's tools

The scripts that build the Shader Gallery through the editor's MCP tools. They talk to a running
editor with the project open and its MCP server on (`Diligent.Tools.Editor
Data/SampleProjects/ShaderGallery --mcp`, which listens on 7405; `mcp.py` reads the token the
editor writes; `MCP_PORT` picks another port).

## In order

1. `textures.py`: the generated textures (the tiles, the dissolve's noise) and ambientCG's Rock030
   (downloaded once), into `generated/` (gitignored).
   `blender --background --factory-startup --python blender/exhibits.py -- generated/Exhibits`:
   the knot, the rock, the water and the flag; then `importmodels.py` imports them into Models.
2. `controls.py`: the input map (Controls), made the project's default.
3. `ui.py`: the lesson list on the engine GUI (`ui/Gallery.xml` over `ui/GallerySheet.css`),
   written from the lessons table; then `importscripts.py` checks it with `gui_validate`,
   imports both and makes the sheet the project's GUI sheet.
   `behaviors.py`: the camera, `../Code/Gallery/Gallery.Engine/Behaviors.cs` from
   `behaviors/Gallery.cs.in`, with one Row call per lesson filled in from the same table. THE
   CAMERA IS NOT A SCRIPT HERE: this engine has no scripting, so the class the AngelScript already
   declared (an EntityBehavior) is C# that the editor builds and registers when the project opens,
   and `Behaviors/Gallery` is the class asset the hall attaches. Its GUI document is a tunable the
   hall sets, where the script had its id substituted into the source before import.
4. `shaders.py`: each lesson's shader (`shaders/NN_Name.hlsl`, checked with `shader_validate`,
   imported into Shaders) and its material (Materials/<Name>, put on the shader with
   `material_set_shader`, its parameters and textures set), then a cook.
5. `quality.py`: the three render quality levels (High, Medium, Low) and the project's list of
   them, High the default. The two upper levels ask for multisampling; a level is not scaffolded,
   so a project built again has none until this runs.
6. `hall.py`: the hall's materials (Materials/Hall) and the hall (scene Hall), a plinth, exhibit
   and viewpoint per lesson (and a flagpole for the flag), made the project's default scene.

`lessons.py` is the table the others read: a lesson is a row there and its `.hlsl`. `scenegen.py`
(the scene document writer), `materialvalues.py` (a material's values, textures and modes by
property name) and `mcp.py` (the MCP client) are the helpers the others share.

## The port

These are Raptor's gallery tools, ported: `mcp.py`, `scenegen.py`, `controls.py` and
`importscripts.py` take the same changes as Lamplight's here (short asset type names, this engine's
input map and settings layout), `materialvalues.py` finds the material's fields one level deeper,
and `scripts/Gallery.as.in` is written in this engine's AngelScript API. `generated/` was filled
from Raptor's built copies (its `Sources/` textures and exhibits) rather than by running
`textures.py` and Blender again; either gives the same files.

`compare-accepted.txt` is the other half of `Code/Tools/comparecontent.py`, which checks this
project's authored values against the ones the gallery shipped with: a difference that has been
looked at and is right is listed there with its reason, and anything else is a finding. That is
how the quality levels' multisampling was found, written as one sample at every level and
reported by nothing, since one is a valid sample count.
