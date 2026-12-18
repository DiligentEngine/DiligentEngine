#!/usr/bin/env python3
"""look.py: BattleSim's environment profile (BattleSim Environment, group Profiles), the sky and the
ambient both scenes are lit by, and the post settings they carry inline.

A scene's environment record names the profile (source 1) and takes everything from it, so a
project built again draws the engine's default sky until this runs (Sky Hopper's environment.py,
Lamplight's look.py). The numbers: a warm late afternoon over the arena, a clear procedural sky,
a little ambient so the shadow sides of the fighters keep their colour, and shadows spent on the
stage alone (it is twenty metres across).
"""
import os, sys
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bsgen import mcp, assets, num, settings

NAME = "BattleSim Environment"

ENVIRONMENT = dict(
    skyMode=0, ambientColor={"r": 0.45, "g": 0.47, "b": 0.55, "a": 1.0}, ambientIntensity=0.25,
    skyIntensity=1.4, skyBackgroundIntensity=1.0, skyRotation=0.0,
    skyHorizon={"r": 0.78, "g": 0.74, "b": 0.66, "a": 1.0},
    skyZenith={"r": 0.28, "g": 0.48, "b": 0.82, "a": 1.0},
    skyGround={"r": 0.45, "g": 0.42, "b": 0.36, "a": 1.0},
    sunIntensity=1.0, sunAngularSize=0.6, turbidity=3.5,
    iblDiffuseIntensity=0.6, iblSpecularIntensity=0.8,
    shadowDistance=35.0, shadowCascadeSplit=0.6, shadowFadeDistance=8.0)

# Inline in each scene: AgX, a touch of bloom for the embers and the marks, ambient occlusion.
POST = dict(exposureEV=0.0, tonemapOperator=1, bloomEnabled=True, bloomThreshold=1.0,
            bloomKnee=0.6, bloomIntensity=0.06, aoMode=1, aoStrength=0.6, aoRadius=0.5)


def profile():
    """The profile's guid, made the first time and its fields rewritten each time."""
    found = [a["guid"] for a in assets()
             if a["type"] == "EnvironmentProfileAsset" and a["name"] == NAME]
    guid = found[0] if found else mcp("asset_create", {"creator": "Environment Profile", "name": NAME,
                                                       "group": "Profiles"})["guid"]
    root = ET.fromstring(mcp("asset_data_read", {"guid": guid})["xml"])
    payload = root.find("object[@name='payload']").find("object")
    for key, value in ENVIRONMENT.items():
        field = payload.find("*[@name='%s']" % key)
        if field is None:
            raise SystemExit("%s has no field %s" % (NAME, key))
        if isinstance(value, dict):
            for channel, v in value.items():
                field.find("*[@name='%s']" % channel).text = num(float(v))
        else:
            field.text = num(value)
    mcp("asset_data_write", {"guid": guid, "xml": ET.tostring(root, encoding="unicode")})
    return guid


def look(doc, environment):
    """A scene's settings: the shared environment profile, and the post inline."""
    doc.settings.append(settings("environment", source=1, profile=environment))
    doc.settings.append(settings("postprocess", **POST))


if __name__ == "__main__":
    print(NAME, profile())
