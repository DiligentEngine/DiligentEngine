#!/usr/bin/env python3
"""behaviors.py: a behaviour class asset per class the game's code registers (group Behaviors).

WHAT THIS TAKES THE PLACE OF. The Beef game's gameplay was AngelScript under Content/Scripts, and
each file WAS an asset: importing the script made it. Here the gameplay is C# in
Code/Masquerade/Masquerade.Engine/, the Engine part of the game's own package, one class per file,
built into the part's assembly the editor loads, and an entity's Behavior component names a class
ASSET rather than a file. Nothing creates those assets by itself, so this does: it asks the host
which classes the game registers (`behavior_list`, which answers from the built assembly) and makes
the one asset each needs.

Run it after the project opens and its code builds; it is safe to run again, writing over the
assets it already made and leaving their ids alone.
"""
import os, sys
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from mcp import call as mcp

# Empty: the class is built by the project's game project, which its solution names.
PROJECT = ""
RUN_CLASS = "Masquerade"


def main():
    classes = mcp("behavior_list", {})["classes"]
    if not classes:
        raise SystemExit("the host registers no behaviour classes: open the project and let its "
                         "code build first")

    made = {a["name"]: a["guid"] for a in mcp("asset_list", {})["assets"]
            if a["type"].rsplit(".", 1)[-1] == "BehaviorClassAsset"}
    for name in classes:
        guid = made.get(name)
        if guid is None:
            guid = mcp("asset_create", {"creator": "Behavior Class", "name": name,
                                        "group": "Behaviors"})["guid"]

        root = ET.fromstring(mcp("asset_data_read", {"guid": guid})["xml"])
        body = root.find("object[@name='payload']").find("object")
        for field, value in (("className", name), ("projectPath", PROJECT),
                             ("declaredIn", name + ".cs")):
            element = body.find("string[@name='%s']" % field)
            if element is None:
                element = ET.SubElement(body, "string", name=field)
            element.text = value
        mcp("asset_data_write", {"guid": guid, "xml": ET.tostring(root, encoding="unicode")})
        print("%-18s %s" % (name, guid))
        if name == RUN_CLASS:
            # THE RUN BEHAVIOUR IS SET HERE and not in setup.py, because this is what makes the
            # class asset the manifest has to name: a project built again has no such asset until
            # its code is built and this has run.
            mcp("project_settings_set", {"runBehaviorId": guid})
            print("   the project's run behaviour")


if __name__ == "__main__":
    main()
