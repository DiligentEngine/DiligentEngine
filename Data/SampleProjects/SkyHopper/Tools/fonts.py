#!/usr/bin/env python3
"""fonts.py: the GUI's two fonts as the game draws them, distance fields with the sheet's names.

WHY A SCRIPT: an imported font takes the importer's settings, and the two Sky Hopper draws with
need their own. Each is a distance field, one bake that stays sharp at every size, since the screens
draw from 14 pixel hints to an 84 pixel title; and Lilita One's family is the name the sheet asks
for ("Lilita One"), not its file's. Run this after the fonts are imported and before settings.py;
it cooks them after.
"""
import os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from mcp import call as mcp

DISTANCE_FIELD = 1

# Each font by its asset's name, and the family the sheet names it by.
FONTS = {
    "Roboto-Bold": "Roboto-Bold",
    "LilitaOne-Regular": "Lilita One",
}


def main():
    found = {a["name"]: a["guid"] for a in mcp("asset_list", {})["assets"]
             if a["type"].endswith(".FontAsset")}
    for name, family in FONTS.items():
        guid = found.get(name)
        if guid is None:
            raise SystemExit("no FontAsset named %s in this project" % name)
        xml = mcp("asset_data_read", {"guid": guid})["xml"]
        xml = re.sub(r'(<string name="family">)[^<]*(</string>)', r"\g<1>%s\g<2>" % family, xml, count=1)
        xml = re.sub(r'(<i32 name="mode">)\d+(</i32>)', r"\g<1>%d\g<2>" % DISTANCE_FIELD, xml, count=1)
        mcp("asset_data_write", {"guid": guid, "xml": xml})
        print("%-18s family %s, distance field" % (name, family))
    mcp("asset_cook", {})


if __name__ == "__main__":
    main()
