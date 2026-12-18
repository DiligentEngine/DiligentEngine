#!/usr/bin/env python3
"""importart.py <original game folder>: the art, sounds and font HeroWars uses, imported through
the editor's MCP from the original Stride project (a clone of jayrulez/XenkoSpaceShooter, whose
root holds GameAssets/ and HeroWars/), then cooked.

What each original sprite sheet frame was (HeroWars/Assets/Shared/Sprites/*.sdsheet):
- Player: PlayerShips frame 1, playerShip1_green (99x75 px at 200 px a unit).
- EnemyShip: Enemies frame 0, enemyBlack1 (93x84 px at 200 px a unit).
- PlayerBullet: Lasers frame 0, laserBlue01; EnemyBullet: Lasers frame 32, laserRed01 (9x54 px at
  the default 100 px a unit).
- HealthUp: Powerups frame 4, pill_green (22x21 px at 100 px a unit).
- Background: StarField, Free_Shmup_Sprites_Starfield.png (600x451 px at 100 px a unit).
- EnemyExplosion: explosion/0..15.png, packed into one atlas by atlas.py (into the scratch folder
  given by $HW_SCRATCH, or Tools/generated/).
- The start screen's backdrop: Resources/background_galaxy.jpg; the game over buttons: Kenney's
  buttonGreen and buttonBlue.
Sounds: sfx_laser2 (the shot), sfx_shieldUp (a health pickup), explosion.mp3 (an enemy dying),
FishLampByUlrick-EvensSalies.mp3 (the music). Font: Kenney's kenvector_future.

Re-running re-imports over the same assets (their ids are kept).
"""
import os, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from mcp import call


def main():
    if len(sys.argv) < 2:
        raise SystemExit(__doc__)
    root = os.path.abspath(sys.argv[1])
    assets = os.path.join(root, "GameAssets")
    redux = os.path.join(assets, "SpaceShooterRedux")
    scratch = os.environ.get("HW_SCRATCH", os.path.join(HERE, "generated"))
    os.makedirs(scratch, exist_ok=True)
    atlas = os.path.join(scratch, "ExplosionAtlas.png")
    subprocess.check_call([sys.executable, "-I", os.path.join(HERE, "atlas.py"),
                           os.path.join(assets, "explosion"), atlas])

    imports = [
        ("Textures", os.path.join(redux, "PNG", "playerShip1_green.png"), None),
        ("Textures", os.path.join(redux, "PNG", "Enemies", "enemyBlack1.png"), None),
        ("Textures", os.path.join(redux, "PNG", "Lasers", "laserBlue01.png"), None),
        ("Textures", os.path.join(redux, "PNG", "Lasers", "laserRed01.png"), None),
        ("Textures", os.path.join(redux, "PNG", "Power-ups", "pill_green.png"), None),
        ("Textures", os.path.join(assets, "Free_Shmup_Sprites_Starfield.png"), None),
        ("Textures", atlas, None),
        ("UI", os.path.join(root, "HeroWars", "Resources", "background_galaxy.jpg"), None),
        ("UI", os.path.join(redux, "PNG", "UI", "buttonGreen.png"), None),
        ("UI", os.path.join(redux, "PNG", "UI", "buttonBlue.png"), None),
        ("Audio", os.path.join(redux, "Bonus", "sfx_laser2.ogg"), None),
        ("Audio", os.path.join(redux, "Bonus", "sfx_shieldUp.ogg"), None),
        ("Audio", os.path.join(assets, "explosion.mp3"), None),
        ("Audio", os.path.join(assets, "FishLampByUlrick-EvensSalies.mp3"), None),
        ("Fonts", os.path.join(redux, "Bonus", "kenvector_future.ttf"), None),
    ]
    for group, source, importer in imports:
        args = {"source": source, "group": group, "onConflict": "replace"}
        if importer:
            args["importer"] = importer
        r = call("asset_import", args)
        print("%-9s %-36s %s" % (group, r["name"], r["guid"]))
    print(call("asset_cook", {}))


if __name__ == "__main__":
    main()
