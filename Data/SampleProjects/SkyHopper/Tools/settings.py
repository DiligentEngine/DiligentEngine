#!/usr/bin/env python3
"""settings.py: the project's startup settings, from what the project now holds.

WHY A SCRIPT: the settings name assets by id (the run behaviour, a class, by its type name), and a project built again mints new ids, so what a
game starts with cannot be carried in the project file. Each line below names an asset the way an
author does, by name, and this looks the id up.

- the scene it opens in (Level1) and the game's own object (the PlatformerGame run behaviour);
- the fonts the GUI draws with: Roboto-Bold for the body, Lilita One for the game's display face,
  which the sheet asks for by family;
- a 1280 by 720 render target, letterboxed, so the HUD and the screens keep their layout on a
  window of any shape.
The input map is controls.py's line and the quality levels are quality.py's; the GUI sheet is
importui.py's. Run this after them.
"""
import os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from mcp import call as mcp

RENDER_WIDTH, RENDER_HEIGHT = 1280, 720
LETTERBOX = "Letterbox"


def main():
    found = {}
    for a in mcp("asset_list", {})["assets"]:
        found.setdefault(a["type"].rsplit(".", 1)[-1], {})[a["name"]] = a["guid"]

    def one(kind, name):
        guid = found.get(kind, {}).get(name)
        if guid is None:
            raise SystemExit("no %s named %s in this project" % (kind, name))
        return guid

    settings = {
        "defaultSceneId": one("SceneDocument", "Level1"),
        "runBehaviorClass": "PlatformerGame",  # by its full type name, which is its own
        "defaultUiFontId": one("FontAsset", "Roboto-Bold"),
        "uiFontIds": [one("FontAsset", "LilitaOne-Regular")],
        "renderWidth": RENDER_WIDTH,
        "renderHeight": RENDER_HEIGHT,
        "renderFit": LETTERBOX,
    }
    mcp("project_settings_set", settings)
    for key, value in settings.items():
        print("%-18s %s" % (key, value))


if __name__ == "__main__":
    main()
