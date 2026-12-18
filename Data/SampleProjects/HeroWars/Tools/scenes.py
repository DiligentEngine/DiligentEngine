#!/usr/bin/env python3
"""scenes.py: HeroWars' prefabs and scenes, written through the editor's MCP (hwgen.py builds the
XML from the running editor's component_schema), each checked with scene_validate first.

The original's (HeroWars/Assets/Shared, Stride YAML), with the same layout and numbers:
- Prefabs (group Prefabs): EnemyShip, PlayerBullet, EnemyBullet, HealthUp and EnemyExplosion,
  each one entity with its sprite and its behaviour. A sprite's size is its picture's pixels over
  the original sheet's pixels a unit (200 for the ships, Stride's default 100 for the rest).
- Scenes (group Scenes):
  - Start: the camera alone; the start screen (HeroWarsGame) covers it.
  - Main: the camera (orthographic, 4.5 units high, at z 10, with the CameraShake), two tiles of
    the star field 4.5 apart scrolling down (SpaceBackground), the player at (0, -2) and the
    LevelManager. The original spawned its player from LevelManagerScript; here it is placed.
  - GameOver: the camera alone, under the game over screen.
Every scene draws the sprites as authored: a black sky, no bloom or ambient occlusion, and the
plain (Clamp) tonemap rather than AgX, which would grade the art.

Run after importart.py and behaviors.py. A re-run writes over the same assets, keeping their ids.
"""
import os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from hwgen import Doc, assets, mcp, settings

CAMERA_Z = 10.0
ORTHO_HEIGHT = 4.5
ASPECT = 4.0 / 3.0
BLACK = {"r": 0.0, "g": 0.0, "b": 0.0, "a": 1.0}
CLAMP, AGX = 0, 1
SKY_COLOR = 2
ORTHOGRAPHIC = 1

# Depths: the field far back, the ships at 0, their shots and the explosions just in front.
BACKGROUND_Z = -5.0


def find():
    by = {}
    for a in assets():
        by.setdefault(a["type"], {})[a["name"]] = a["guid"]
    return by


def look(doc):
    """The scene settings every scene shares: no sky, no grading, no bloom."""
    doc.settings.append(settings("environment", skyMode=SKY_COLOR, skyHorizon=BLACK, skyZenith=BLACK,
                                 skyGround=BLACK, skyBackgroundIntensity=0.0, ambientIntensity=0.0))
    doc.settings.append(settings("postprocess", tonemapOperator=CLAMP, bloomEnabled=False, aoMode=0))


def camera(doc, behaviors=None):
    e = doc.entity("Camera", (0.0, 0.0, CAMERA_Z))
    doc.add(e, "camera", projection=ORTHOGRAPHIC, orthoHeight=ORTHO_HEIGHT, aspect=ASPECT,
            nearZ=0.1, farZ=100.0, clearColor=BLACK)
    if behaviors:
        doc.script(e, *behaviors)
    return e


def sprite(doc, owner, texture, size, additive=False):
    doc.add(owner, "sprite", texture=texture, size={"x": size[0], "y": size[1]}, additive=additive)


def scene(name, by, build):
    guid = by.get("SceneDocument", {}).get(name)
    if guid is None:
        guid = mcp("asset_create", {"creator": "Scene", "name": name, "group": "Scenes"})["guid"]
    doc = Doc(name)
    look(doc)
    build(doc)
    doc.write(guid)
    print("Scenes/%-14s %s" % (name, guid))
    return guid


def prefab(name, by, build):
    doc = Doc(name)
    build(doc)
    guid = by.get("PrefabDocument", {}).get(name)
    guid = doc.write(guid, prefab=True, group="Prefabs")
    print("Prefabs/%-13s %s" % (name, guid))
    return guid


def main():
    by = find()
    tex = by["TextureAsset"]
    cls = by["BehaviorClassAsset"]

    def one(name, texture, size, behavior, additive=False):
        def build(d):
            e = d.entity(name)
            sprite(d, e, tex[texture], size, additive)
            d.script(e, (cls[behavior], {}))
        prefab(name, by, build)

    one("EnemyShip", "enemyBlack1", (93 / 200, 84 / 200), "EnemyShip")
    one("PlayerBullet", "laserBlue01", (9 / 100, 54 / 100), "Laser")
    one("EnemyBullet", "laserRed01", (9 / 100, 54 / 100), "EnemyBullet")
    one("HealthUp", "pill_green", (22 / 100, 21 / 100), "HealthUp")
    # The frames are RGB on black: drawn additive, the black adds nothing.
    one("EnemyExplosion", "ExplosionAtlas", (64 / 100, 64 / 100), "Explosion", additive=True)
    by = find()  # the prefabs made just now

    scene("Start", by, lambda d: camera(d))

    def main_scene(d):
        camera(d, [(cls["CameraShake"], {})])
        for i, y in enumerate((0.0, 4.5)):
            e = d.entity("Background%d" % (i + 1), (0.0, y, BACKGROUND_Z))
            sprite(d, e, tex["Free_Shmup_Sprites_Starfield"], (600 / 100, 451 / 100))
            d.script(e, (cls["SpaceBackground"], {}))
        player = d.entity("Player", (0.0, -2.0, 0.0))
        sprite(d, player, tex["playerShip1_green"], (99 / 200, 75 / 200))
        d.script(player, (cls["PlayerShip"], {}))
        manager = d.entity("LevelManager")
        d.script(manager, (cls["LevelManager"], {}))
    scene("Main", by, main_scene)

    scene("GameOver", by, lambda d: camera(d))
    print(mcp("asset_cook", {}))


if __name__ == "__main__":
    main()
