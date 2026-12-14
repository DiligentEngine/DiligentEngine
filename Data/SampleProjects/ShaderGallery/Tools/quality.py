#!/usr/bin/env python3
"""quality.py: the gallery's three render quality levels (High, Medium, Low), made through the
editor's MCP and listed in the project's settings, High the default.

WHY A SCRIPT RATHER THAN THE SEED: a project's levels are not scaffolded. The engine writes one,
Quality/Default, only when it upgrades a project saved before the levels existed, so a project made
today has none until something authors them, and the gallery shipped three. The values are the
gallery's own, kept here so the game is rebuilt from its tools rather than from its old data.

The numbers are the engine's quality enums: 0 off or lowest, 3 highest; antialiasing 0 is none and
1 is FXAA; environmentResolution 0 to 2 is small to large. The two upper levels ask for
multisampling and leave antialiasing off, which is what a hall of flat lit quads with long straight
edges wants; the lowest asks for FXAA instead, which costs no samples.

The multisampling was written as 1 at every level when this was first ported, and the shader
quads drew aliased for it. Nothing could report that: 1 is a valid sample count. It was found by
`Code/Tools/comparecontent.py`, which compares the rebuilt project's authored values against the
ones the game shipped with.
"""
import os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from scenegen import mcp, assets

LEVELS = [
    {"label": "High", "msaaSamples": 4, "antialiasing": 0, "shadows": 3, "shadowDistanceMax": 0.0,
     "ambientOcclusion": 3, "reflections": 3, "globalIllumination": 3, "bloom": 3,
     "environmentResolution": 2},
    {"label": "Medium", "msaaSamples": 2, "antialiasing": 0, "shadows": 2, "shadowDistanceMax": 0.0,
     "ambientOcclusion": 2, "reflections": 2, "globalIllumination": 2, "bloom": 2,
     "environmentResolution": 1},
    {"label": "Low", "msaaSamples": 1, "antialiasing": 1, "shadows": 1, "shadowDistanceMax": 0.0,
     "ambientOcclusion": 0, "reflections": 0, "globalIllumination": 0, "bloom": 1,
     "environmentResolution": 0},
]


def field(key, value):
    if isinstance(value, float):
        return '<f32 name="%s">%s</f32>' % (key, value)
    if isinstance(value, int):
        return '<u32 name="%s">%d</u32>' % (key, value)
    return '<string name="%s">%s</string>' % (key, value)


def main():
    made = {a["name"]: a["guid"] for a in assets() if a["type"] == "RenderQualityAsset"}
    ids = []
    for level in LEVELS:
        name = level["label"]
        guid = made.get(name)
        if guid is None:
            guid = mcp("asset_create", {"creator": "Render Quality", "name": name,
                                        "group": "Quality"})["guid"]

        # The envelope keeps its own head; only the payload's fields are written.
        xml = mcp("asset_data_read", {"guid": guid})["xml"]
        body = "".join(field(k, v) for k, v in level.items())
        start = xml.index('<string name="fileName"/>') + len('<string name="fileName"/>')
        end = xml.rindex("</object>\n\t</object>") if "</object>\n\t</object>" in xml \
            else xml.rindex("</object>")
        mcp("asset_data_write", {"guid": guid, "xml": xml[:start] + body + xml[end:]})
        ids.append(guid)
        print("quality", name, guid)

    mcp("project_settings_set", {"qualityLevelIds": ids, "defaultQualityId": ids[0]})
    print(mcp("asset_cook", {}))


if __name__ == "__main__":
    main()
