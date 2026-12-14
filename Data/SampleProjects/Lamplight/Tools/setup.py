#!/usr/bin/env python3
"""setup.py: what a fresh project needs before the other tools, through the editor's MCP. A new
project has none of these from its seeded content or its settings.
- The plugins the game uses, enabled in the project: the guards are navigation agents, the rain is
  a particle effect, the thief is a physics character and every sound goes through the audio
  plugin. A plugin enabled while the editor is open is NOT loaded until the project is reopened,
  and its asset creators are not offered until it is, so a first run is: setup.py, reopen,
  setup.py again.
- Fonts/Roboto-Regular: the UI font, from Sources/Fonts/Roboto-Regular.ttf, cooked as a distance field
  (mode 1) so large type stays sharp, and made the project's default UI font.
- Meshes/Sphere: the primitive the pebble (prefabs.py) is drawn with.
- The export presets: the Linux desktop, the Steam Deck (its container built template), the Web and
  Windows, each shipping the credits.
Each is made once and found by name after, so a re-run changes nothing it made before.
"""
import os, sys
import xml.etree.ElementTree as ET
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from scenegen import mcp, assets


def have(name, asset_type):
    found = [a["guid"] for a in assets() if a["name"] == name and a["type"] == asset_type]
    return found[0] if found else None


PLUGINS = ("navigation", "particles", "physics", "physics_jolt", "audio", "audio_miniaudio")
enabled = {p["id"] for p in mcp("plugin_list", {})["plugins"]}
added = [name for name in PLUGINS if name not in enabled]
for name in added:
    mcp("plugin_enable", {"id": name})
    print("enabled plugin", name)
if added:
    raise SystemExit("plugins enabled: REOPEN the project in the editor, then run this again "
                     "(a plugin's asset creators are offered only once it is loaded)")

font = have("Roboto-Regular", "FontAsset")
if font is None:
    source = os.path.join(os.path.dirname(HERE), "Sources", "Fonts", "Roboto-Regular.ttf")
    font = mcp("asset_import", {"source": source, "group": "Fonts"})["guid"]
root = ET.fromstring(mcp("asset_data_read", {"guid": font})["xml"])
root.find("object[@name='payload']").find("object").find("*[@name='mode']").text = "1"  # distance field
mcp("asset_data_write", {"guid": font, "xml": ET.tostring(root, encoding="unicode")})
mcp("project_settings_set", {"defaultUiFontId": font})
print("Roboto-Regular", font)

if have("Sphere", "StaticMeshAsset") is None:
    print("Sphere", mcp("asset_create", {"creator": "Sphere", "name": "Sphere", "group": "Meshes"})["guid"])
for preset in (
        {"name": "Linux64 Desktop", "platform": "Linux64",
         "templateId": "diligent-linux64-release-0.1.0", "playerName": "Lamplight",
         "outputSubdir": "Linux64", "additionalFiles": ["CREDITS.md"]},
        {"name": "Steam Deck", "platform": "Linux64",
         "templateId": "diligent-steamdeck-release-0.1.0", "playerName": "Lamplight",
         "outputSubdir": "SteamDeck", "additionalFiles": ["CREDITS.md"]},
        {"name": "Web", "platform": "Web", "templateId": "diligent-web-release-0.1.0",
         "playerName": "index", "outputSubdir": "Web", "additionalFiles": ["CREDITS.md"]},
        {"name": "Windows Desktop", "platform": "Win64",
         "templateId": "diligent-win64-release-0.1.0", "playerName": "Lamplight",
         "outputSubdir": "Windows64", "additionalFiles": ["CREDITS.md"]}):
    mcp("export_preset_set", preset)
print("export presets written")
print(mcp("asset_cook", {}))
