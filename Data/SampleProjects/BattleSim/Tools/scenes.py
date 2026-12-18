#!/usr/bin/env python3
"""scenes.py: BattleSim's two scenes (group Scenes), written through the editor's MCP (bsgen.py
builds the XML from the running editor's component_schema), each checked with scene_validate.

The stage, the same in both: a flagstone arena (an oval of 13 by 9 m) in a meadow, ringed by a low
rim, with pillars, banners (the player's blue on the left, the enemy's red on the right) and two
braziers along its back, rocks and trees beyond it, a late afternoon sun (look.py's environment
profile), and the camera at the arena's front, raised, looking down at both teams.

The two teams face each other across it, as the original's two rows did (its Ally1-3 and
Enemy1-3 stand points; its fourth of each stood empty and is left out): the player's Julius, Thor
and Slime on the left, the enemy's Golem and two Slimes on the right.
- Battle: each fighter an entity with the Fighter behaviour (its card, team and row slot), its
  model under Model, its plate (a GUI billboard of FighterPlate) under Plate, its target ring
  under Ring and its turn marker (a gold ring) under Marker; the scene's behaviour is
  BattleManager.
- Title: the stage and the models alone (no Fighter, no plates), and the bat (the original's
  fifth card, which it never fielded) over the arena; the title screen covers it.

Run after art.py, models.py, look.py, behaviors.py and importui.py. A re-run writes over the same
scenes, keeping their ids.
"""
import math, os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bsgen import Doc, assets, mcp, yaw, pitch
import art, look, models

# (card, model prefab, row slot, position, plate size class, ring radius)
PLAYER = [
    ("Julius", "Julius", 0, (-2.8, 0.0, -2.2), "medium", 0.62),
    ("Thor", "Thor", 1, (-4.8, 0.0, 0.2), "medium", 0.66),
    ("Slime", "SlimeBlue", 2, (-2.6, 0.0, 2.4), "small", 0.62),
]
ENEMY = [
    ("Golem", "Golem", 0, (2.8, 0.0, -2.2), "large", 0.9),
    ("Slime", "SlimeGreen", 1, (4.8, 0.0, 0.2), "small", 0.62),
    ("Slime", "SlimeGreen", 2, (2.6, 0.0, 2.4), "small", 0.62),
]
FACING = {0: 62.0, 1: -62.0}  # the player's face +X (toward the enemy), turned a little to the camera
# The rows zigzag (the middle fighter wider out), so a front fighter's plate does not hide the one
# behind it.

CAMERA_POS = (0.0, 4.6, 9.6)
CAMERA_LOOK = (0.0, 0.9, 0.2)
FOV = math.radians(46.0)
DIRECTIONAL, POINT = 0, 1
RIM_STONES = 36


def qmul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (aw * bx + ax * bw + ay * bz - az * by,
            aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw,
            aw * bw - ax * bx - ay * by - az * bz)


class Stage:
    def __init__(self, doc, meshes, mats):
        self.d, self.meshes, self.mats = doc, meshes, mats

    def mesh(self, name, mesh, mat, pos, scale, rot=(0, 0, 0, 1), parent=None):
        e = self.d.entity(name, pos, rot, scale, parent=parent)
        self.d.add(e, "mesh", mesh=self.meshes[mesh], materials=["<string>%s</string>" % self.mats[mat]])
        return e

    def build(self):
        d = self.d
        # The camera, pitched down at the middle of the arena.
        dy = CAMERA_POS[1] - CAMERA_LOOK[1]
        dz = CAMERA_POS[2] - CAMERA_LOOK[2]
        cam = d.entity("Camera", CAMERA_POS, pitch(-math.degrees(math.atan2(dy, dz))))
        d.add(cam, "camera", fovYRadians=FOV, aspect=16.0 / 9.0, nearZ=0.1, farZ=200.0)
        # The sun: from the front left, low enough for long shadows.
        sun = d.entity("Sun", (0.0, 10.0, 0.0), qmul(yaw(-140.0), pitch(-48.0)))
        d.add(sun, "light", type=DIRECTIONAL, color={"r": 1.0, "g": 0.93, "b": 0.82, "a": 1.0},
              intensity=4.0, castsShadows=True)

        # The ground and the arena.
        self.mesh("Meadow", "Plane", "Grass", (0.0, -0.06, 0.0), (90.0, 1.0, 90.0))
        self.mesh("Arena", "Cylinder", "Flagstone", (0.0, -0.1, 0.0), (13.0, 0.2, 9.0))
        # The rim: a ring of low kerb stones around the oval, each turned along it.
        for i in range(RIM_STONES):
            a = 2.0 * math.pi * i / RIM_STONES
            x, z = 6.5 * math.cos(a), 4.5 * math.sin(a)
            tangent = math.degrees(math.atan2(-6.5 * math.sin(a), 4.5 * math.cos(a)))
            self.mesh("Kerb%d" % (i + 1), "Cube", "RimStone", (x, 0.08, z), (0.18, 0.2, 1.25),
                      yaw(tangent))
        self.mesh("Midline", "Cube", "RimStone", (0.0, 0.004, 0.0), (0.12, 0.01, 7.6))

        # Pillars along the back, a banner on each of the middle two.
        for i, (x, z) in enumerate([(-6.2, -3.2), (-2.4, -4.9), (2.4, -4.9), (6.2, -3.2)]):
            self.mesh("Pillar%d" % (i + 1), "Cylinder", "Flagstone", (x, 1.6, z), (0.6, 3.2, 0.6))
            self.mesh("PillarBase%d" % (i + 1), "Cube", "RimStone", (x, 0.12, z), (0.85, 0.24, 0.85))
            self.mesh("PillarCap%d" % (i + 1), "Cube", "RimStone", (x, 3.26, z), (0.85, 0.2, 0.85))
        for x, colour in ((-2.4, "RoyalBlue"), (2.4, "Crimson")):
            self.mesh("Banner" + colour, "Cube", colour, (x, 2.1, -4.55), (0.9, 1.7, 0.04))
            self.mesh("BannerTrim" + colour, "Cube", "Gold", (x, 2.98, -4.55), (1.0, 0.08, 0.06))

        # Two braziers, lit.
        for i, x in enumerate((-4.6, 4.6)):
            self.mesh("Brazier%d" % (i + 1), "Cylinder", "DarkSteel", (x, 0.45, -4.3), (0.16, 0.9, 0.16))
            self.mesh("BrazierBowl%d" % (i + 1), "Cone", "DarkSteel", (x, 0.98, -4.3), (0.6, 0.3, 0.6),
                      (1.0, 0.0, 0.0, 0.0))
            self.mesh("BrazierFire%d" % (i + 1), "Sphere", "Flame", (x, 1.12, -4.3), (0.38, 0.28, 0.38))
            fire = d.entity("BrazierLight%d" % (i + 1), (x, 1.5, -4.3))
            d.add(fire, "light", type=POINT, color={"r": 1.0, "g": 0.6, "b": 0.25, "a": 1.0},
                  intensity=6.0, range=6.0)

        # Rocks and trees beyond the rim.
        for i, (x, z, s) in enumerate([(-8.5, -1.0, 0.9), (8.8, 0.8, 1.1), (-7.6, 4.6, 0.7),
                                       (9.4, -4.4, 1.3), (-9.6, -5.2, 1.2), (7.4, 5.4, 0.6)]):
            self.mesh("Rock%d" % (i + 1), "Sphere", "RimStone", (x, 0.2 * s, z), (1.4 * s, 0.8 * s, 1.1 * s),
                      yaw(i * 47.0))
        for i, (x, z, s) in enumerate([(-11.0, -8.0, 1.2), (-6.5, -9.5, 1.0), (0.5, -11.0, 1.3),
                                       (7.0, -9.0, 1.1), (12.0, -6.5, 1.25), (-14.0, -2.0, 1.0),
                                       (14.0, 1.5, 0.9)]):
            self.mesh("Trunk%d" % (i + 1), "Cylinder", "Bark", (x, 0.9 * s, z), (0.35 * s, 1.8 * s, 0.35 * s))
            self.mesh("Crown%d" % (i + 1), "Cone", "Foliage", (x, 2.9 * s, z), (2.0 * s, 3.0 * s, 2.0 * s))
            self.mesh("CrownTop%d" % (i + 1), "Cone", "Foliage", (x, 4.1 * s, z), (1.4 * s, 2.0 * s, 1.4 * s))


def fighter(d, stage, prefabs, cls, plate, team, entry, battle):
    card, model, slot, pos, size, ring = entry
    name = ("Ally" if team == 0 else "Enemy") + str(slot + 1)
    root = d.entity(name, pos)
    body = d.entity("Model", (0.0, 0.0, 0.0), parent=root)
    d.instance(prefabs[model], rot=yaw(FACING[team]), parent=body)
    if not battle:
        return
    d.script(root, (cls["Fighter"], {"card": card, "team": team, "slot": slot, "size": size}))
    p = d.entity("Plate", (0.0, 0.0, 0.0), parent=root)
    d.add(p, "gui.Billboard", document=plate, offset={"x": 0.0, "y": 0.0, "z": 0.0},
          orientation=1, scaleMode=1, referenceDistance=10.0, minScale=0.4, maxScale=1.6,
          scalerMode=1, referenceResolution={"x": 1280.0, "y": 720.0})
    stage.mesh("Ring", "Torus", "TargetRing", (0.0, 0.03, 0.0), (ring, 0.25, ring), parent=root)
    stage.mesh("Marker", "Torus", "MarkerGold", (0.0, 0.035, 0.0), (ring * 1.12, 0.2, ring * 1.12),
               parent=root)


def main():
    meshes, mats = art.build()
    prefabs = models.build(meshes, mats)
    environment = look.profile()
    listed = assets()
    by = {}
    for a in listed:
        by.setdefault(a["type"], {})[a["name"]] = a["guid"]
    cls = by["BehaviorClassAsset"]
    plate = by["GuiDocumentAsset"]["FighterPlate"]

    for name, battle in (("Title", False), ("Battle", True)):
        guid = by.get("SceneDocument", {}).get(name)
        if guid is None:
            guid = mcp("asset_create", {"creator": "Scene", "name": name, "group": "Scenes"})["guid"]
        d = Doc(name)
        look.look(d, environment)
        stage = Stage(d, meshes, mats)
        stage.build()
        for team, row in ((0, PLAYER), (1, ENEMY)):
            for entry in row:
                fighter(d, stage, prefabs, cls, plate, team, entry, battle)
        if battle:
            d.level_script(cls["BattleManager"])
        else:
            bat = d.entity("Bat", (0.0, 1.0, -1.4))
            d.instance(prefabs["Bat"], rot=yaw(0.0), parent=bat)
        d.write(guid)
        print("Scenes/%-8s %s" % (name, guid))
    print(mcp("asset_cook", {}))


if __name__ == "__main__":
    main()
