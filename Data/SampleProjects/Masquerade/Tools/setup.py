#!/usr/bin/env python3
"""setup.py: what a fresh project needs before the other tools, through the editor's MCP: the
plugins the game uses that a new project does not have, enabled in the project. Every guest and
hunter is a navigation agent; physics and audio are a new project's already. A plugin enabled while
the editor is open is NOT loaded until the project is reopened, and its asset creators are not
offered until it is, so a first run is: setup.py, reopen, then the other tools.
"""
import os, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from scenegen import mcp

PLUGINS = ("navigation", "physics", "physics_jolt", "audio", "audio_miniaudio")
enabled = {p["id"] for p in mcp("plugin_list", {})["plugins"]}
added = [name for name in PLUGINS if name not in enabled]
for name in added:
    mcp("plugin_enable", {"id": name})
    print("enabled plugin", name)
if added:
    raise SystemExit("plugins enabled: REOPEN the project in the editor before the other tools "
                     "(a plugin's asset creators are offered only once it is loaded)")
print("the plugins are in")
