#!/usr/bin/env python3
"""settings.py: the project's startup settings, from what the project now holds, each asset named
by its type and name and its id looked up (a project built again mints new ids).

- the scene it opens in (Title) and the game's own object (the BattleSimGame run behaviour);
- the GUI's font: Roboto (fonts.py), for every screen and plate;
- a 1280 by 720 render target, letterboxed, the window opening at that size.
The GUI sheet is importui.py's line. Run this after scenes.py, behaviors.py and fonts.py.
(HeroWars' settings.py.)
"""
import os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from mcp import call as mcp

RENDER_WIDTH, RENDER_HEIGHT = 1280, 720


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
        "defaultSceneId": one("SceneDocument", "Title"),
        "runBehaviorId": one("BehaviorClassAsset", "BattleSimGame"),
        "defaultUiFontId": one("FontAsset", "Roboto-Regular"),
        "renderWidth": RENDER_WIDTH,
        "renderHeight": RENDER_HEIGHT,
        "renderFit": "Letterbox",
        "windowWidth": RENDER_WIDTH,
        "windowHeight": RENDER_HEIGHT,
    }
    mcp("project_settings_set", settings)
    for key, value in settings.items():
        print("%-18s %s" % (key, value))


if __name__ == "__main__":
    main()
