#!/usr/bin/env python3
"""models.py: BattleSim's placeholder fighters, one prefab each (group Models), built from the
engine's primitives in art.py's materials, through the editor's MCP (prefab_write, each checked
with scene_validate first). The original's fighters were frames of a sprite sheet; these stand in
for them in 3D.

Each prefab's root stands at the fighter's feet, facing +Z, its parts children of it:
- Julius: a knight in steel over a blue tabard, a crimson cape, a sword and a round shield.
- Thor: a red tunic, bare arms, a ginger beard, a winged helmet, a cape and his hammer.
- SlimeBlue, SlimeGreen: a glossy blob with eyes (the player's blue, the enemy's green).
- Golem: stacked stone blocks with moss and ember eyes.
- Bat: a purple body on two wings, ears and red eyes (the original's fifth card; the title shows it).

Heights: Julius 1.9 m, Thor 2.0 m, a slime 0.8 m, the golem 2.3 m, the bat 1.6 m (flying).
Run after art.py. A re-run writes over the same prefabs, keeping their ids.
"""
import math, os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bsgen import Doc, assets


def quat_axis(axis, degrees):
    h = math.radians(degrees) / 2
    s = math.sin(h)
    return (axis[0] * s, axis[1] * s, axis[2] * s, math.cos(h))


def rx(d):
    return quat_axis((1, 0, 0), d)


def rz(d):
    return quat_axis((0, 0, 1), d)


class Model(Doc):
    """A prefab of primitive parts under one root."""

    def __init__(self, name, meshes, mats):
        super().__init__(name)
        self.meshes, self.mats = meshes, mats
        self.root = self.entity(name)

    def part(self, label, mesh, mat, pos, scale, rot=(0, 0, 0, 1)):
        e = self.entity(label, pos, rot, scale, parent=self.root)
        self.add(e, "mesh", mesh=self.meshes[mesh],
                 materials=["<string>%s</string>" % self.mats[mat]])
        return e

    def pair(self, label, mesh, mat, pos, scale, rot=(0, 0, 0, 1), mirror_rot=None):
        """A part and its mirror across x."""
        x, y, z = pos
        self.part(label + "L", mesh, mat, (-x, y, z), scale, mirror_rot or rot)
        self.part(label + "R", mesh, mat, (x, y, z), scale, rot)


def julius(m):
    m.pair("Leg", "Cylinder", "DarkSteel", (0.12, 0.4, 0.0), (0.22, 0.8, 0.22))
    m.pair("Boot", "Cube", "Leather", (0.12, 0.06, 0.04), (0.22, 0.12, 0.3))
    m.part("Tabard", "Cube", "RoyalBlue", (0.0, 1.08, 0.0), (0.5, 0.62, 0.3))
    m.part("Breastplate", "Cube", "Steel", (0.0, 1.24, 0.0), (0.54, 0.34, 0.33))
    m.part("Belt", "Cube", "Leather", (0.0, 0.84, 0.0), (0.53, 0.07, 0.32))
    m.part("Buckle", "Cube", "Gold", (0.0, 0.84, 0.165), (0.09, 0.07, 0.02))
    m.pair("Pauldron", "Sphere", "Steel", (0.32, 1.38, 0.0), (0.24, 0.2, 0.26))
    m.pair("Arm", "Cylinder", "Steel", (0.34, 1.1, 0.0), (0.15, 0.52, 0.15))
    m.part("Head", "Sphere", "Skin", (0.0, 1.58, 0.0), (0.3, 0.32, 0.3))
    m.part("Helmet", "Cylinder", "Steel", (0.0, 1.64, 0.0), (0.34, 0.26, 0.34))
    m.part("HelmetTop", "Sphere", "Steel", (0.0, 1.77, 0.0), (0.34, 0.16, 0.34))
    m.part("Visor", "Cube", "EyeBlack", (0.0, 1.62, 0.16), (0.26, 0.04, 0.04))
    m.part("Plume", "Cone", "Crimson", (0.0, 1.92, -0.03), (0.09, 0.26, 0.09))
    m.part("Cape", "Cube", "Crimson", (0.0, 1.02, -0.19), (0.5, 0.86, 0.04), rx(6))
    # The sword in the right hand (-x as it faces +Z), raised before it.
    m.part("Grip", "Cylinder", "Leather", (-0.36, 0.86, 0.16), (0.05, 0.18, 0.05))
    m.part("Guard", "Cube", "Gold", (-0.36, 0.96, 0.16), (0.24, 0.05, 0.06))
    m.part("Blade", "Cube", "Steel", (-0.36, 1.38, 0.16), (0.07, 0.8, 0.02))
    m.part("Pommel", "Sphere", "Gold", (-0.36, 0.76, 0.16), (0.07, 0.07, 0.07))
    # The shield on the left arm, its face forward.
    m.part("Shield", "Cylinder", "Crimson", (0.42, 1.05, 0.14), (0.5, 0.05, 0.5), rx(90))
    m.part("ShieldRim", "Torus", "Gold", (0.42, 1.05, 0.14), (0.25, 0.1, 0.25), rx(90))
    m.part("ShieldBoss", "Sphere", "Gold", (0.42, 1.05, 0.18), (0.12, 0.12, 0.08))


def thor(m):
    m.pair("Leg", "Cylinder", "Leather", (0.15, 0.4, 0.0), (0.25, 0.8, 0.25))
    m.pair("Boot", "Cube", "DarkSteel", (0.15, 0.07, 0.05), (0.26, 0.14, 0.34))
    m.part("Tunic", "Cube", "ThorRed", (0.0, 1.12, 0.0), (0.62, 0.66, 0.36))
    m.pair("Disc", "Cylinder", "Steel", (0.15, 1.27, 0.18), (0.17, 0.04, 0.17), rx(90))
    m.part("Belt", "Cube", "Leather", (0.0, 0.84, 0.0), (0.64, 0.09, 0.38))
    m.part("Buckle", "Cube", "Gold", (0.0, 0.84, 0.19), (0.12, 0.09, 0.02))
    m.pair("Shoulder", "Sphere", "ThorRed", (0.36, 1.38, 0.0), (0.26, 0.24, 0.28))
    m.pair("Arm", "Cylinder", "Skin", (0.4, 1.1, 0.0), (0.19, 0.56, 0.19))
    m.pair("Bracer", "Cylinder", "Gold", (0.4, 0.92, 0.0), (0.21, 0.12, 0.21))
    m.part("Head", "Sphere", "Skin", (0.0, 1.64, 0.0), (0.33, 0.35, 0.33))
    m.part("Beard", "Cone", "Ginger", (0.0, 1.47, 0.1), (0.3, 0.34, 0.24), rx(180))
    m.pair("Eye", "Sphere", "EyeBlack", (0.07, 1.67, 0.155), (0.05, 0.05, 0.03))
    m.part("Helmet", "Sphere", "Steel", (0.0, 1.76, 0.0), (0.37, 0.22, 0.37))
    m.part("HelmetBand", "Torus", "Gold", (0.0, 1.73, 0.0), (0.18, 0.12, 0.18))
    m.part("WingL", "Cone", "White", (0.21, 1.86, -0.02), (0.08, 0.34, 0.14), rz(-55))
    m.part("WingR", "Cone", "White", (-0.21, 1.86, -0.02), (0.08, 0.34, 0.14), rz(55))
    m.part("Cape", "Cube", "Crimson", (0.0, 1.02, -0.21), (0.58, 0.96, 0.04), rx(6))
    # Mjolnir in the right hand (-x), its head up.
    m.part("Handle", "Cylinder", "Wood", (-0.42, 0.98, 0.2), (0.06, 0.62, 0.06))
    m.part("HammerHead", "Cube", "DarkSteel", (-0.42, 1.34, 0.2), (0.22, 0.22, 0.4))
    m.part("HammerBand", "Cube", "Gold", (-0.42, 1.34, 0.2), (0.235, 0.06, 0.41))


def slime(m, colour):
    m.part("Body", "Sphere", colour, (0.0, 0.33, 0.0), (0.88, 0.66, 0.88))
    m.part("Drop", "Cone", colour, (0.0, 0.7, -0.02), (0.3, 0.3, 0.3))
    m.pair("Eye", "Sphere", "EyeWhite", (0.16, 0.44, 0.33), (0.17, 0.2, 0.1))
    m.pair("Pupil", "Sphere", "EyeBlack", (0.16, 0.44, 0.38), (0.08, 0.1, 0.05))
    m.part("Mouth", "Cube", "EyeBlack", (0.0, 0.3, 0.41), (0.16, 0.03, 0.03))


def golem(m):
    m.pair("Leg", "Cube", "StoneDark", (0.26, 0.38, 0.0), (0.38, 0.76, 0.4))
    m.part("Hips", "Cube", "StoneDark", (0.0, 0.8, 0.0), (0.8, 0.2, 0.5))
    m.part("Torso", "Cube", "Stone", (0.0, 1.3, 0.0), (1.05, 0.85, 0.62))
    m.part("Moss", "Cube", "Moss", (-0.18, 1.73, 0.0), (0.55, 0.06, 0.64))
    m.part("Chest", "Cube", "StoneDark", (0.16, 1.22, 0.31), (0.3, 0.3, 0.04))
    m.part("Head", "Cube", "Stone", (0.0, 1.95, 0.06), (0.46, 0.42, 0.44))
    m.part("Brow", "Cube", "StoneDark", (0.0, 2.08, 0.27), (0.48, 0.08, 0.06))
    m.pair("Eye", "Cube", "Ember", (0.11, 1.98, 0.28), (0.1, 0.07, 0.04))
    m.pair("Shoulder", "Sphere", "StoneDark", (0.62, 1.68, 0.0), (0.42, 0.38, 0.42))
    m.pair("Arm", "Cube", "StoneDark", (0.7, 1.2, 0.02), (0.32, 0.8, 0.34))
    m.pair("Fist", "Cube", "Stone", (0.72, 0.68, 0.08), (0.42, 0.38, 0.42))


def bat(m):
    m.part("Body", "Sphere", "BatPurple", (0.0, 1.25, 0.0), (0.42, 0.48, 0.4))
    m.part("Belly", "Sphere", "BatWing", (0.0, 1.2, 0.08), (0.3, 0.34, 0.28))
    m.pair("Ear", "Cone", "BatPurple", (0.11, 1.53, 0.0), (0.1, 0.22, 0.08))
    m.pair("Eye", "Sphere", "Ember", (0.09, 1.33, 0.17), (0.08, 0.08, 0.05))
    m.pair("Fang", "Cone", "White", (0.04, 1.16, 0.18), (0.03, 0.06, 0.03), rx(180))
    m.part("WingL", "Cube", "BatWing", (0.5, 1.3, -0.02), (0.62, 0.03, 0.36), rz(20))
    m.part("WingR", "Cube", "BatWing", (-0.5, 1.3, -0.02), (0.62, 0.03, 0.36), rz(-20))
    m.pair("WingTip", "Cone", "BatWing", (0.86, 1.43, -0.02), (0.14, 0.3, 0.1), rz(-70),
           mirror_rot=rz(70))
    m.pair("Foot", "Cylinder", "BatWing", (0.07, 0.98, 0.0), (0.04, 0.12, 0.04))


MODELS = {
    "Julius": julius,
    "Thor": thor,
    "SlimeBlue": lambda m: slime(m, "SlimeBlue"),
    "SlimeGreen": lambda m: slime(m, "SlimeGreen"),
    "Golem": golem,
    "Bat": bat,
}


def build(meshes, mats):
    have = {a["name"]: a["guid"] for a in assets()
            if a["type"] == "PrefabDocument" and a.get("group") == "Models"}
    out = {}
    for name, make in MODELS.items():
        m = Model(name, meshes, mats)
        make(m)
        out[name] = m.write(have.get(name), prefab=True, group="Models")
        print("Models/%-11s %s" % (name, out[name]))
    return out


if __name__ == "__main__":
    import art
    build(*art.build())
