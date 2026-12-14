#!/usr/bin/env python3
"""quality.py: PaperKid's three render quality levels (Low, Medium, High), made through the
editor's MCP and listed in the project's settings, High the default.

WHY A SCRIPT AND NOT THE SEED: a project's levels are not scaffolded, so a project built again has
none until something authors them, and the game shipped three. No script held them, which is how
the port came to write its own and get two fields wrong; the values here are the game's, read back
off the project it was ported from.

THE ANTIALIASING CAME FROM THE POST BLOCK. On the engine the game was written for, the mode was a
field of the post process profile (`aaMode`, FXAA); here it is a render quality setting, which is
the better place for it, since a player picks a quality level and a profile is the scene's.

The numbers are the engine's quality enums: 0 off or lowest, 3 highest; antialiasing 0 is none and
1 is FXAA; environmentResolution 0 to 2 is small to large. FXAA at every level is what the game
asked for: the toon shading draws an inked edge where a surface turns away, and a hard edge is
what FXAA is for. No multisampling, which the game never asked for.
"""
import os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from mcp import call as mcp

# Lowest first, as a Settings screen would offer them.
LEVELS = [
    {"label": "Low", "msaaSamples": 1, "antialiasing": 1, "shadows": 1, "shadowDistanceMax": 0.0,
     "ambientOcclusion": 0, "reflections": 0, "globalIllumination": 0, "bloom": 1,
     "environmentResolution": 0},
    {"label": "Medium", "msaaSamples": 1, "antialiasing": 1, "shadows": 2,
     "shadowDistanceMax": 0.0, "ambientOcclusion": 2, "reflections": 2, "globalIllumination": 2,
     "bloom": 2, "environmentResolution": 1},
    {"label": "High", "msaaSamples": 1, "antialiasing": 1, "shadows": 3, "shadowDistanceMax": 0.0,
     "ambientOcclusion": 3, "reflections": 3, "globalIllumination": 3, "bloom": 3,
     "environmentResolution": 2},
]


def field(key, value):
    if isinstance(value, float):
        return '<f32 name="%s">%s</f32>' % (key, value)
    if isinstance(value, int):
        return '<u32 name="%s">%d</u32>' % (key, value)
    return '<string name="%s">%s</string>' % (key, value)


def main():
    made = {a["name"]: a["guid"] for a in mcp("asset_list", {})["assets"]
            if a["type"].rsplit(".", 1)[-1] == "RenderQualityAsset"}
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

    mcp("project_settings_set", {"qualityLevelIds": ids, "defaultQualityId": ids[-1]})
    print(mcp("asset_cook", {}))


if __name__ == "__main__":
    main()
