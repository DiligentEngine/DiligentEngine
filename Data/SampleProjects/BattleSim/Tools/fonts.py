#!/usr/bin/env python3
"""fonts.py [font.ttf]: the GUI's font, imported through the editor's MCP (group Fonts): Roboto
Regular from the engine's own fonts (Data/Engine/Fonts/roboto, Apache 2.0, its notice in
Licenses/) unless a file is named, cooked as a distance-field font (mode 1) so the large titles stay
sharp (the importer's default bakes bitmaps of 10 to 32 px, and a bigger size is drawn no bigger).
settings.py makes it the project's default UI font: without one a distribution draws no GUI text
at all (the player warns). A re-run re-imports over the same asset. (Lamplight's setup.py.)
"""
import os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from mcp import call as mcp

ROBOTO = os.path.join(HERE, "..", "..", "..", "Engine", "Fonts", "roboto", "Roboto-Regular.ttf")


def main():
    source = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else ROBOTO).replace("\\", "/")
    r = mcp("asset_import", {"source": source, "group": "Fonts"})
    xml = mcp("asset_data_read", {"guid": r["guid"]})["xml"]
    xml = re.sub(r'<i32 name="mode">\d+</i32>', '<i32 name="mode">1</i32>', xml)
    mcp("asset_data_write", {"guid": r["guid"], "xml": xml})
    print("Fonts/" + r["name"], r["guid"])


if __name__ == "__main__":
    main()
