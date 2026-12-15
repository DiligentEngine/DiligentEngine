#!/usr/bin/env python3
"""importui.py [name ...]: the game's screens on the engine GUI and the guards' meter (ui/*.xml and
its sheet ui/LamplightSheet.css, group UI, each checked with gui_validate first) imported through
the editor's MCP, the sheet made the project's GUI sheet, then cooked. With names, only those
(Hud, Title, ...). A re-run re-imports over the same assets, keeping their ids. An asset is named
by its file, so a sheet and a document may not share a name.

WHAT THE PORT CHANGED. This was importscripts.py, and it imported the game's AngelScript too, one
asset per file, filling each script's {{Type:Name}} ids on the way in. The game's classes are C#
now: render.py writes them into Code/Lamplight/Lamplight.Engine/ and builds them, and behaviors.py
makes the class assets the scenes name. The screens go first all the same, so the game's code can
name them.
"""
import os, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from scenegen import mcp

only = set(sys.argv[1:])
sheets = []
for ext in (".xml", ".css"):
    for f in sorted(os.listdir(os.path.join(HERE, "ui"))):
        name, e = os.path.splitext(f)
        if e != ext or (only and name not in only):
            continue
        source = os.path.join(HERE, "ui", f)
        # Checked as its cook will check it: a problem stops the import.
        check = mcp("gui_validate", {"source": open(source).read(), "kind": "document" if ext == ".xml" else "sheet"})
        if not check["valid"] or check["diagnostics"]:
            sys.exit("%s: %s" % (f, check["diagnostics"]))
        r = mcp("asset_import", {"source": source, "group": "UI"})
        print("UI/" + name, r["guid"])
        if ext == ".css":
            sheets.append(r["guid"])
if sheets:
    mcp("project_settings_set", {"guiStyleSheetIds": sheets}) # the game's look, over the GUI's theme
print(mcp("asset_cook", {}))
