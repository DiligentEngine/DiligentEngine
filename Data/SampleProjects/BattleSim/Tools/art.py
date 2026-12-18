#!/usr/bin/env python3
"""art.py: BattleSim's placeholder art's raw stuff, written through the editor's MCP: the engine's
primitive meshes (group Meshes: Cube, Sphere, Cylinder, Cone, Torus, Plane) and a palette of PBR
materials (group Materials), each started from the engine's own new material (asset_create, then
asset_data_read) and its uniforms written by the offsets it lists (Lamplight's materials.py).
Colours are sRGB, as entered anywhere.

The original drew its fighters from a sprite sheet; here models.py builds each from these
primitives, and scenes.py the stage. A re-run rewrites the materials in place, keeping their ids.
"""
import os, struct, sys
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bsgen import mcp, assets

PRIMITIVES = ["Cube", "Sphere", "Cylinder", "Cone", "Torus", "Plane"]

# name: (base colour, roughness, metallic, emissive colour or None)
MATERIALS = {
    # Julius, the knight: steel plate over a royal blue tabard, a crimson cape and shield.
    "Steel": ((0.70, 0.73, 0.78), 0.35, 0.85, None),
    "DarkSteel": ((0.28, 0.30, 0.34), 0.5, 0.7, None),
    "Gold": ((0.95, 0.74, 0.28), 0.3, 0.9, None),
    "Skin": ((0.93, 0.74, 0.60), 0.7, 0.0, None),
    "RoyalBlue": ((0.16, 0.30, 0.78), 0.6, 0.0, None),
    "Crimson": ((0.74, 0.10, 0.12), 0.6, 0.0, None),
    "Leather": ((0.42, 0.27, 0.15), 0.8, 0.0, None),
    # Thor: a red tunic, bare arms, a ginger beard, a winged helmet and his hammer.
    "ThorRed": ((0.60, 0.14, 0.10), 0.65, 0.0, None),
    "Ginger": ((0.88, 0.45, 0.14), 0.8, 0.0, None),
    "Wood": ((0.50, 0.33, 0.18), 0.8, 0.0, None),
    "White": ((0.95, 0.95, 0.95), 0.4, 0.0, None),
    # The slimes: glossy blobs, the player's blue and the enemy's green (the original drew the two
    # from different frames).
    "SlimeBlue": ((0.22, 0.62, 0.98), 0.12, 0.0, None),
    "SlimeGreen": ((0.40, 0.86, 0.28), 0.12, 0.0, None),
    "EyeWhite": ((0.97, 0.97, 0.97), 0.3, 0.0, None),
    "EyeBlack": ((0.03, 0.03, 0.04), 0.2, 0.0, None),
    # The golem: stacked stone with moss, eyes of embers.
    "Stone": ((0.55, 0.52, 0.48), 0.9, 0.0, None),
    "StoneDark": ((0.36, 0.34, 0.32), 0.9, 0.0, None),
    "Moss": ((0.30, 0.50, 0.20), 0.95, 0.0, None),
    "Ember": ((1.0, 0.45, 0.10), 0.5, 0.0, (3.0, 1.2, 0.2)),
    # The bat (a card the original had but did not field: the title shows it).
    "BatPurple": ((0.36, 0.22, 0.48), 0.7, 0.0, None),
    "BatWing": ((0.20, 0.11, 0.28), 0.8, 0.0, None),
    # The stage.
    "Flagstone": ((0.62, 0.58, 0.52), 0.85, 0.0, None),
    "RimStone": ((0.42, 0.40, 0.37), 0.9, 0.0, None),
    "Grass": ((0.30, 0.52, 0.22), 0.95, 0.0, None),
    "Foliage": ((0.18, 0.42, 0.18), 0.9, 0.0, None),
    "Bark": ((0.36, 0.24, 0.14), 0.9, 0.0, None),
    "Flame": ((1.0, 0.55, 0.15), 0.5, 0.0, (8.0, 3.2, 0.6)),
    # The marks: the gold ring under the one acting, the red ring under a target.
    "MarkerGold": ((1.0, 0.82, 0.25), 0.4, 0.0, (1.4, 1.0, 0.2)),
    "TargetRing": ((1.0, 0.30, 0.18), 0.4, 0.0, (1.3, 0.3, 0.1)),
}


def primitives(listed):
    have = {a["name"]: a["guid"] for a in listed if a["type"] == "StaticMeshAsset"}
    out = {}
    for name in PRIMITIVES:
        out[name] = have.get(name) or mcp("asset_create", {"creator": name, "name": name,
                                                           "group": "Meshes"})["guid"]
    return out


def material(listed, name, colour, roughness, metallic, emissive):
    found = [a["guid"] for a in listed
             if a["type"] == "MaterialAsset" and a["name"] == name and a.get("group") == "Materials"]
    guid = found[0] if found else mcp("asset_create", {"creator": "PBR Material", "name": name,
                                                       "group": "Materials"})["guid"]
    root = ET.fromstring(mcp("asset_data_read", {"guid": guid})["xml"])
    payload = root.find("object[@name='payload']")
    names = [e.text for e in payload.find(".//array[@name='propertyNames']")]
    offsets = [int(e.text) for e in payload.find(".//array[@name='propertyOffsets']")]
    uniforms = payload.find(".//array[@name='uniformDefaults']")
    data = bytearray(int(e.text) for e in uniforms)

    def put(prop, values):
        at = offsets[names.index(prop)]
        data[at:at + 4 * len(values)] = struct.pack("<%df" % len(values), *values)

    put("BaseColor", (colour[0], colour[1], colour[2], 1.0))
    put("Roughness", (roughness,))
    put("Metallic", (metallic,))
    put("EmissiveColor", (emissive or (0.0, 0.0, 0.0)) + (1.0,))
    for e, b in zip(uniforms, data):
        e.text = str(b)
    mcp("asset_data_write", {"guid": guid, "xml": ET.tostring(root, encoding="unicode")})
    return guid


def build():
    """Every mesh's and material's guid by name, made or rewritten."""
    listed = assets()
    meshes = primitives(listed)
    mats = {name: material(listed, name, *spec) for name, spec in MATERIALS.items()}
    return meshes, mats


if __name__ == "__main__":
    meshes, mats = build()
    for name, guid in list(meshes.items()) + list(mats.items()):
        print("%-12s %s" % (name, guid))
