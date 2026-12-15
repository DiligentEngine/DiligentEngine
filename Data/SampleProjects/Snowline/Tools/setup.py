#!/usr/bin/env python3
"""setup.py: a fresh project's first run, what the other tools build on, through the editor's MCP.
Run controls.py, look.py, importall.py (each course) and sounds.py first; then this:
- UI/Thumbs/<Course>: the title's course pictures (generated/Thumbs; thumbnails.py remakes them
  from the scenes once those exist).
- Code/Snowline/Snowline.Engine/<Name>.cs: the game's behaviour classes, written by render.py (a
  draft first: a behaviour naming an asset not made yet holds a nil id until the last run of
  render.py, after course.py).
  Their class ASSETS are behaviors.py's, made from what the built assembly registers, and so is
  the project's run behaviour: a script file WAS an asset, and a C# class is not.
- Scenes/Meadow, Forest, Ridge: the course scenes course.py writes into.
- UI/<Name>: the screens on the engine GUI (ui/*.xml, rendered with the thumbnails' ids, each checked
  with gui_validate) and their sheet (ui/SnowlineSheet.css), made the project's GUI sheet.
- The manifest: the start scene (Meadow); the run behaviour is behaviors.py's.
Everything is made once and found by name after, so a rerun changes nothing it made before (the
screens are written again: a changed one is imported over its asset).
"""
import os, subprocess, sys, tempfile
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from snowgen import mcp, assets

# `--project <dir>`: the copy of the game being built, for a rebuild into a fresh project. Passed
# on to render.py, which writes the behaviours' code there.
PROJECT = (["--project", sys.argv[sys.argv.index("--project") + 1]]
           if "--project" in sys.argv else [])

SCRIPTS = {"Snowline": "run"}
for behaviour in ("Avalanche", "Board", "Expire", "Finish", "FollowCamera", "Gap", "Gate", "Gem", "Ghost", "Kicker",
                  "PlayerGhost", "TrackMark"):
    SCRIPTS[behaviour] = "entity"
SCREENS = ("Title", "Hud", "Pause", "Finish", "Ending")
COURSES = ("Meadow", "Forest", "Ridge")


def have(name, asset_type):
    found = [a["guid"] for a in assets() if a["name"] == name and a["type"] == asset_type]
    return found[0] if found else None


for course in COURSES:
    if not have(course, "TextureAsset"):
        path = os.path.join(HERE, "generated", "Thumbs", course + ".png")
        print("thumbnail", course, mcp("asset_import", {"source": path, "group": "UI/Thumbs", "importer": "Texture"})["guid"])

# The behaviour classes themselves: drafted here so the prefabs and scenes find their properties.
# Their class assets are behaviors.py's, once the editor has built them.
subprocess.run([sys.executable, os.path.join(HERE, "render.py"), "--draft"] + PROJECT
               + list(SCRIPTS), check=True)

for course in COURSES:
    if not have(course, "SceneDocument"):
        print("scene", course, mcp("asset_create", {"creator": "Scene", "name": course, "group": "Scenes"})["guid"])

# The screens: rendered into a staging folder (the import copies each into Sources/), then imported.
staging = tempfile.mkdtemp(prefix="snowline-ui-")
subprocess.run([sys.executable, os.path.join(HERE, "render.py"), "--stage", staging] + ["ui/" + s for s in SCREENS],
               check=True)
def checked(path, kind):
    """`path`, checked as its cook will check it: a problem stops the setup."""
    check = mcp("gui_validate", {"source": open(path).read(), "kind": kind})
    if not check["valid"] or check["diagnostics"]:
        sys.exit("%s: %s" % (os.path.basename(path), check["diagnostics"]))
    return path


for screen in SCREENS:
    r = mcp("asset_import", {"source": checked(os.path.join(staging, screen + ".xml"), "document"), "group": "UI"})
    print("screen", screen, r["guid"])
sheet = mcp("asset_import", {"source": checked(os.path.join(HERE, "ui", "SnowlineSheet.css"), "sheet"), "group": "UI"})
print("sheet SnowlineSheet", sheet["guid"])

mcp("project_settings_set", {"defaultSceneId": have("Meadow", "SceneDocument"),
                             "guiStyleSheetIds": [sheet["guid"]]}) # the game's look, over the GUI's theme

# The export targets: the Linux desktop, the Steam Deck (its container built template), the Web
# (the page is index.html, so the export serves at its root) and Windows, where it is built. Each
# ships the credits. The templates are this engine's; the game shipped the first three.
for preset in (
        {"name": "Linux64 Desktop", "platform": "Linux64",
         "templateId": "diligent-linux64-release-0.1.0", "playerName": "Snowline",
         "outputSubdir": "Linux64", "additionalFiles": ["CREDITS.md"]},
        {"name": "Steam Deck", "platform": "Linux64",
         "templateId": "diligent-steamdeck-release-0.1.0", "playerName": "Snowline",
         "outputSubdir": "SteamDeck", "additionalFiles": ["CREDITS.md"]},
        {"name": "Web", "platform": "Web", "templateId": "diligent-web-release-0.1.0",
         "playerName": "index", "outputSubdir": "Web", "additionalFiles": ["CREDITS.md"]},
        {"name": "Windows Desktop", "platform": "Win64",
         "templateId": "diligent-win64-release-0.1.0", "playerName": "Snowline",
         "outputSubdir": "Windows64", "additionalFiles": ["CREDITS.md"]}):
    mcp("export_preset_set", preset)
print("export presets written")
print(mcp("asset_cook", {}))
