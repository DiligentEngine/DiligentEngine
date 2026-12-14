#!/usr/bin/env python3
"""environment.py: Sky Hopper's environment profile, the sky the five levels are lit and drawn by.

WHY A SCRIPT RATHER THAN THE SEED: a profile is not scaffolded either, and a scene that names one
takes EVERYTHING from it. Each level's environment record carries `source` 1 and the profile's id,
so the inline values beside them are never read; a project built again gets a profile created with
the engine's defaults, and a game authored against a deeper blue draws the engine's pale grey sky
instead. Nothing reports it, because a default is a valid value.

The numbers are the game's own, carried from the profile the game shipped with: a sky bluer and
deeper than the engine's, a dimmer ambient so the toon colours keep their shading, half the image
based diffuse for the same reason, and a shadow distance cut to the size of a level so the cascades
are spent where the player is.
"""
import os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from mcp import call as mcp

NAME = "Sky Hopper Environment"
GROUP = "Profiles"
CREATOR = "Environment Profile"

SCALARS = {
    # A fifth of the engine's ambient: the sky is bright and the models are flat colour, so a
    # strong ambient flattens them into their own silhouettes.
    "ambientIntensity": 0.15,
    "skyIntensity": 2.0,
    "skyBackgroundIntensity": 1.0,
    "skyRotation": 0.0,
    "sunIntensity": 1.0,
    "sunAngularSize": 0.5,
    "turbidity": 3.0,
    "iblDiffuseIntensity": 0.4,
    "iblSpecularIntensity": 1.0,

    # The levels are a few islands across, not a landscape: 40 units of shadow spends the cascades
    # on the player and the platform under him.
    "shadowDistance": 40.0,
    "shadowCascadeSplit": 0.6,
    "shadowFadeDistance": 10.0,
}

COLORS = {
    "ambientColor": (0.3492, 0.3811, 0.4366, 1.0),
    "skyHorizon": (0.52, 0.72, 0.95, 1.0),
    "skyZenith": (0.22, 0.46, 0.88, 1.0),
    "skyGround": (0.6, 0.72, 0.9, 1.0),
}


def set_scalar(xml, name, value):
    pattern = r'(<f32 name="%s">)[^<]*(</f32>)' % re.escape(name)
    xml, count = re.subn(pattern, r"\g<1>%s\g<2>" % value, xml)
    if count != 1:
        raise SystemExit("%s: %d field(s) named it, expected one" % (name, count))
    return xml


def set_color(xml, name, rgba):
    pattern = r'(<object name="%s">)(.*?)(</object>)' % re.escape(name)
    match = re.search(pattern, xml, re.S)
    if match is None:
        raise SystemExit("%s: no such colour in the payload" % name)
    body = match.group(2)
    for channel, value in zip(("r", "g", "b", "a"), rgba):
        body = set_scalar(body, channel, value)
    return xml[:match.start(2)] + body + xml[match.end(2):]


def main():
    made = [a for a in mcp("asset_list", {})["assets"]
            if a["type"].rsplit(".", 1)[-1] == "EnvironmentProfileAsset" and a["name"] == NAME]
    guid = made[0]["guid"] if made \
        else mcp("asset_create", {"creator": CREATOR, "name": NAME, "group": GROUP})["guid"]

    xml = mcp("asset_data_read", {"guid": guid})["xml"]
    for name, value in SCALARS.items():
        xml = set_scalar(xml, name, value)
    for name, rgba in COLORS.items():
        xml = set_color(xml, name, rgba)

    mcp("asset_data_write", {"guid": guid, "xml": xml})
    print("environment", NAME, guid)
    print(mcp("asset_cook", {}))


if __name__ == "__main__":
    main()
