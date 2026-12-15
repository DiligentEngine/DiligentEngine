#!/usr/bin/env python3
"""codeids.py [project]: writes the asset ids the game's code names into
<project>/Code/SkyHopper/SkyHopper.Engine/*.cs (the project this folder sits in by default).

WHY THE PORT NEEDS THIS AND THE SCRIPT DID NOT. The AngelScript held every asset it used as a guid
constant, and importui.py and the rest kept those ids, because the project already had those
assets: a re-import writes over the same asset and its id does not move. A project built again from
nothing mints new ids for all of them, so the ids a game's code names have to be written from what
the project now holds. Each constant below names its asset the way an author does, by type and
name; nothing here is a guid.

Run it last, after the screens are imported and the levels, effects and FX prefabs exist. It is
safe to run again: it only replaces the value inside each constant it knows, and it says so when a
constant or an asset is missing rather than writing a nil.
"""
import os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from mcp import call

# <file>: {<constant>: (<asset type>, <asset name>)}. The screens are string constants
# ("{guid}"); the rest are `new Guid("...")`. Both are rewritten in place.
IDS = {
    "PlatformerGame.cs": {
        "HudDoc": ("GuiDocumentAsset", "Hud"),
        "TitleDoc": ("GuiDocumentAsset", "Title"),
        "IntroDoc": ("GuiDocumentAsset", "Intro"),
        "PauseDoc": ("GuiDocumentAsset", "Pause"),
        "ClearDoc": ("GuiDocumentAsset", "LevelClear"),
        "VictoryDoc": ("GuiDocumentAsset", "Victory"),
        "FadeDoc": ("GuiDocumentAsset", "Fade"),
        "SettingsDoc": ("GuiDocumentAsset", "Settings"),
        "GameOverDoc": ("GuiDocumentAsset", "GameOver"),
        "Level1": ("SceneDocument", "Level1"),
        "Level2": ("SceneDocument", "Level2"),
        "Level3": ("SceneDocument", "Level3"),
        "Level4": ("SceneDocument", "Level4"),
        "Level5": ("SceneDocument", "Level5"),
        "MenuMusic": ("AudioClipAsset", "Music-IntroTheme"),
        "Level1Music": ("AudioClipAsset", "Music-GrasslandsTheme"),
        "Level2Music": ("AudioClipAsset", "Music-Stage1"),
        "Level3Music": ("AudioClipAsset", "Music-Stage2"),
        "ButtonSound": ("AudioClipAsset", "button-maximize_007"),
        "ClearJingle": ("AudioClipAsset", "jingles_NES13"),
        "VictoryJingle": ("AudioClipAsset", "jingles_NES00"),
        "Chime": ("AudioClipAsset", "powerUp7"),
    },
    "PlayerController.cs": {
        # Three models bring a clip named Idle (the hero, the crab, the skull), so this one
        # names its group as well. Run and Jump_Idle are the hero's alone.
        "IdleClip": ("AnimationClipAsset", "Idle", "Models/Character/Character/Character"),
        "RunClip": ("AnimationClipAsset", "Run"),
        "JumpClip": ("AnimationClipAsset", "Jump_Idle"),
        "Dust": ("PrefabDocument", "FxDust"),
        "Poof": ("PrefabDocument", "FxPoof"),
        "JumpSound": ("AudioClipAsset", "phaseJump1"),
        "HurtSound": ("AudioClipAsset", "phaserDown2"),
        "FallSound": ("AudioClipAsset", "zapThreeToneDown"),
    },
    "Coin.cs": {
        "CoinSparkle": ("PrefabDocument", "FxCoinSparkle"),
        "CoinSound": ("AudioClipAsset", "powerUp7"),
    },
    "Pickup.cs": {
        "TakenSparkle": ("PrefabDocument", "FxCoinSparkle"),
        "TakenSound": ("AudioClipAsset", "powerUp7"),
    },
    "Enemy.cs": {
        "StompStars": ("PrefabDocument", "FxStompStars"),
        "SquashSound": ("AudioClipAsset", "impactSoft_heavy_000"),
    },
    "Goal.cs": {
        "Confetti": ("PrefabDocument", "FxConfetti"),
    },
}

# An entry is (type, name) where the name is the project's alone, or (type, name, group) where it
# is not. A name that matches more than one asset is NEVER guessed at: it is reported and left
# alone, because the wrong guid of the right type is the fault this script exists to prevent and
# nothing downstream would report it.
GUID_FORM = r'(%s\s*=\s*new Guid\(")[0-9a-fA-F-]+("\);)'
TEXT_FORM = r'(private const string %s = ")\{[0-9a-fA-F-]+\}(";)'


def main():
    found = {}
    for a in call("asset_list", {})["assets"]:
        kind = a["type"].rsplit(".", 1)[-1]
        found.setdefault(kind, {}).setdefault(a["name"], []).append((a.get("group", ""), a["guid"]))

    project = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "..")
    written, missing = 0, []
    for name, table in IDS.items():
        path = os.path.join(project, "Code", "SkyHopper", "SkyHopper.Engine", name)
        text = open(path, encoding="utf-8").read()
        for constant, entry in table.items():
            kind, asset, group = (entry + (None,))[:3]
            hits = found.get(kind, {}).get(asset, [])
            if group is not None:
                hits = [h for h in hits if h[0] == group]
            if not hits:
                missing.append("%s: no %s named %s%s"
                               % (constant, kind, asset,
                                  "" if group is None else " in " + group))
                continue
            if len(hits) > 1:
                missing.append("%s: %d assets are a %s named %s (%s): name the group"
                               % (constant, len(hits), kind, asset,
                                  ", ".join(h[0] for h in hits)))
                continue
            guid = hits[0][1]
            text, count = re.subn(GUID_FORM % re.escape(constant),
                                  r"\g<1>%s\g<2>" % guid, text)
            if count == 0:
                text, count = re.subn(TEXT_FORM % re.escape(constant),
                                      r"\g<1>{%s}\g<2>" % guid, text)
            if count == 0:
                missing.append("%s: no such constant in %s" % (constant, name))
                continue
            written += count

        open(path, "w", encoding="utf-8", newline="\n").write(text)

    print("wrote %d id(s) into Code/SkyHopper/SkyHopper.Engine/" % written)
    for line in missing:
        print("  left alone:", line)
    if missing:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
