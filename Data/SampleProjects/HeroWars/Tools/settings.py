#!/usr/bin/env python3
"""settings.py: the project's startup settings, from what the project now holds, each asset named
by its type and name and its id looked up (a project built again mints new ids).

- the scene it opens in (Start) and the game's own object (the HeroWarsGame run behaviour);
- the GUI's font: Kenney's kenvector future, for every screen;
- a 960 by 720 render target, letterboxed: the original's 4:3 (640x480) screen, whose orthographic
  camera showed 6 by 4.5 units, at one and a half times its size; the window opens at that size.
The input map is controls.py's line and the GUI sheet importui.py's. Run this after them.
"""
import os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from mcp import call as mcp

RENDER_WIDTH, RENDER_HEIGHT = 960, 720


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
        "defaultSceneId": one("SceneDocument", "Start"),
        "runBehaviorId": one("BehaviorClassAsset", "HeroWarsGame"),
        "defaultUiFontId": one("FontAsset", "kenvector_future"),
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
