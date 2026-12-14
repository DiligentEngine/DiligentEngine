#!/usr/bin/env python3
"""setup.py <raw-dir>: a fresh project's first run, what the other tools build on: the plugins the
game needs, the fonts and the audio imported from <raw-dir> (the third-party files CREDITS.md
lists), the primitive meshes, the input map, the minimap's render texture (importui.py then
imports the screens), the Blender models, a navigation zone per block, the scenes the blocks are
written into, the project's startup settings and the export presets. Everything is made once and
found by name after, so a rerun changes nothing.

WHAT THE PORT CHANGED, each because this engine is not the one the game was written on:

  * THE PLUGINS ARE THE PROJECT'S, not the binary's. The cars and walkers are navigation agents
    and the effects are the particles plugin's, and a project enables what it uses. A plugin
    enabled while the editor is open is NOT loaded until the project is reopened, and its asset
    creators are not offered until it is, so this says so and a first run is: setup.py, reopen,
    setup.py again.
  * THE SCRIPT ASSETS ARE GONE. A script file WAS an asset there; here the gameplay is C# built
    into the game's assembly, and an entity names a behaviour CLASS asset, which behaviors.py
    makes from what the built assembly registers. The run behaviour is set there too, since that
    is where the class asset is made.
  * THE UI THEME IS GONE: the newsprint look is a GUI style sheet, importui.py's.
  * THE EXPORT TEMPLATES are this engine's, and a Windows preset joins the three the game shipped,
    since this is where it is built.
"""
import os, sys
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from pkgen import mcp, assets

RAW = sys.argv[1] if len(sys.argv) > 1 else None


def existing():
    return {(a["name"], a["type"]): a["guid"] for a in assets()}


def created(name, asset_type, creator, group=None):
    """The asset `name` of `asset_type`, made by `creator` the first time."""
    have = existing()
    if (name, asset_type) in have:
        return have[(name, asset_type)]
    args = {"creator": creator, "name": name}
    if group is not None:
        args["group"] = group
    guid = mcp("asset_create", args)["guid"]
    print("created", name, guid)
    return guid


def raw_file(file_name):
    """`file_name` under the raw directory, however deep: an imported model keeps its own folder
    (Models/Town/CarModel/CarModel.glb), so the raw tree is not flat."""
    for root, _, files in os.walk(RAW):
        if file_name in files:
            return os.path.join(root, file_name)
    raise SystemExit("%s is not under %s" % (file_name, RAW))


def imported(file_name, asset_type, group):
    name = os.path.splitext(file_name)[0]
    have = existing()
    if (name, asset_type) in have:
        return have[(name, asset_type)]
    if RAW is None:
        raise SystemExit("%s is not imported yet: run setup.py <raw-dir>" % file_name)
    guid = mcp("asset_import", {"source": raw_file(file_name), "group": group})["guid"]
    print("imported", file_name, guid)
    return guid


def edit_payload(guid, change):
    """Read the asset's envelope, let `change` edit its payload element, write it back."""
    root = ET.fromstring(mcp("asset_data_read", {"guid": guid})["xml"])
    payload = root.find("object[@name='payload']")
    body = payload.find("object")  # the stored object, inside the payload
    change(body if body is not None else payload)
    mcp("asset_data_write", {"guid": guid, "xml": ET.tostring(root, encoding="unicode")})


def set_fields(element, **values):
    for key, value in values.items():
        field = element.find("*[@name='%s']" % key)
        if field is None:
            raise SystemExit("no field %s" % key)
        field.text = ("true" if value else "false") if isinstance(value, bool) else str(value)


def plugins():
    """The plugins the game needs, enabled in the project. True when one was added, which means
    the editor has to reopen the project before their creators are offered."""
    have = {p["id"] for p in mcp("plugin_list", {})["plugins"]}
    added = False
    for name in ("navigation", "particles"):
        if name not in have:
            mcp("plugin_enable", {"id": name})
            print("enabled plugin", name)
            added = True
    return added


def main():
    if plugins():
        raise SystemExit("plugins enabled: REOPEN the project in the editor, then run this again "
                         "(a plugin's asset creators are offered only once it is loaded)")

    # The fonts: the masthead (Lilita One), the headlines (Alfa Slab One), the HUD, buttons and
    # text (Oswald, the default UI font) and Roboto. Each one distance field (mode 1), so the large
    # type (the banner, the masthead) stays sharp.
    fonts = {"LilitaOne-Regular.ttf": "Lilita One", "AlfaSlabOne-Regular.ttf": "Alfa Slab One",
             "Oswald-SemiBold.ttf": "Oswald", "Roboto-Bold.ttf": None}
    for file_name, family in fonts.items():
        guid = imported(file_name, "FontAsset", "Fonts")
        fields = {"mode": 1}
        if family:
            fields["family"] = family
        edit_payload(guid, lambda body, f=fields: set_fields(body, **f))

    # The audio: the music streams; the effects decode whole.
    music = ["MusicTitle", "MusicBlockA", "MusicBlockB", "MusicBlockC", "MusicEnding"]
    effects = ["ClearedFanfare", "Click", "Congratulations", "Crash", "Delivered", "FailedJingle",
               "GameOverVoice", "HurryUp", "PaperLand", "Slider", "Throw", "Tick", "TimeOver"]
    for name in music:
        guid = imported(name + ".ogg", "AudioClipAsset", "Audio/Music")
        edit_payload(guid, lambda body: set_fields(body, stream=True))
    for name in effects:
        imported(name + ".ogg", "AudioClipAsset", "Audio")

    for primitive in ("Cube", "Plane", "Cylinder", "Sphere", "Cone"):
        created(primitive, "StaticMeshAsset", primitive)

    controls()

    # The minimap: what the block's top down camera draws and the HUD shows.
    edit_payload(created("Minimap", "RenderTextureAsset", "Render Texture", "Textures"),
                 lambda body: set_fields(body, width=256, height=256))

    # The screens are importui.py's (ui/*.xml on the engine GUI, over ui/PaperKidSheet.css), run
    # after this: the HUD's minimap is the Minimap texture above, by id.

    # The Blender models (Tools/blender/*.py write them into <raw-dir>): the kid on his bike, and
    # the town's houses, cars, street furniture, people and animals. Each lands in its own group,
    # Models/KidBike or Models/Town.
    imported("KidBike.glb", "ModelManifestAsset", "Models/KidBike")
    for model in ("HouseRed", "HouseBlue", "HouseCream", "Car", "CarOuter", "Bin", "Hydrant",
                  "TrafficCone", "Newspaper", "Pedestrian", "Dog", "Cat"):
        imported(model + "Model.glb", "ModelManifestAsset", "Models/Town")

    for block in range(1, 6):
        created("Block%dNav" % block, "NavigationZoneAsset", "Navigation Zone", "Navigation")
    for scene in ("Start", "Block1", "Block2", "Block3", "Block4", "Block5"):
        created(scene, "SceneDocument", "Scene")

    settings()
    presets()


# The controls: Move (WASD and the left stick), Throw (Space, the south face button) and Pause
# (Escape, Start). Codes are the engine's enums' values (Diligent.Shell KeyCode and GamepadButton,
# Diligent.Input StickCode and BindingSource).
KEY, GAMEPAD_BUTTON, GAMEPAD_STICK, COMPOSITE = 0, 4, 6, 7
BUTTON, AXIS2D = 0, 2
A, D, S, W = 1, 4, 19, 23
ESCAPE, SPACE = 62, 65
SOUTH, START = 0, 14
LEFT_STICK = 0

ACTIONS = [
    ("Move", AXIS2D, [dict(source=COMPOSITE, negX=A, posX=D, negY=S, posY=W),
                      dict(source=GAMEPAD_STICK, code=LEFT_STICK, invert=True)]),
    ("Throw", BUTTON, [dict(source=KEY, code=SPACE),
                       dict(source=GAMEPAD_BUTTON, code=SOUTH)]),
    ("Pause", BUTTON, [dict(source=KEY, code=ESCAPE),
                       dict(source=GAMEPAD_BUTTON, code=START)]),
]


def el(parent, tag, name=None, text=None, **attrs):
    e = ET.SubElement(parent, tag, **({"name": name} if name else {}), **attrs)
    if text is not None:
        e.text = text
    return e


def binding(parent, b):
    """One binding, every field (arrays of structs are written flat)."""
    el(parent, "u8", "source", str(b["source"]))
    el(parent, "u32", "code", str(b.get("code", 0)))
    el(parent, "u32", "modifiers", "0")
    el(parent, "i32", "device", "-1")
    el(parent, "f32", "deadZone", "0.15")
    el(parent, "f32", "scale", "1")
    el(parent, "bool", "invert", "true" if b.get("invert") else "false")
    el(parent, "bool", "normalize", "true")
    for k in ("negX", "posX", "negY", "posY"):
        el(parent, "u32", k, str(b.get(k, 0)))
    region = b.get("region", (0, 0, 1, 1))  # touch: x, y, width, height, over the screen
    for k, v in zip(("regionX", "regionY", "regionW", "regionH"), region):
        el(parent, "f32", k, str(v))
    el(parent, "f32", "stickRadius", str(b.get("stickRadius", 0.15)))


def controls():
    """The input map, its sets replaced whole so a rerun leaves one Gameplay set, not two. The
    touch bindings are touch.py's, added over these."""
    guid = created("Controls", "InputMapAsset", "Input Map")
    root = ET.fromstring(mcp("asset_data_read", {"guid": guid})["xml"])
    body = root.find("object[@name='payload']").find("object")
    old = body.find("array[@name='sets']")
    index = list(body).index(old)
    body.remove(old)
    sets = ET.Element("array", name="sets", count="1")
    body.insert(index, sets)
    el(sets, "string", "name", "Gameplay")
    el(sets, "i32", "priority", "0")
    actions = el(sets, "array", "actions", count=str(len(ACTIONS)))
    for name, kind, bindings in ACTIONS:
        el(actions, "string", "name", name)
        el(actions, "u8", "kind", str(kind))
        for k, v in (("sensitivity", "0"), ("gravity", "0")):
            el(actions, "f32", k, v)
        el(actions, "bool", "snap", "false")
        el(actions, "f32", "responseExponent", "1")
        el(actions, "bool", "timeScale", "false")
        el(actions, "u8", "interaction", "0")
        el(actions, "f32", "interactionSeconds", "0.3")
        b = el(actions, "array", "bindings", count=str(len(bindings)))
        for each in bindings:
            binding(b, each)

    mcp("asset_data_write", {"guid": guid, "xml": ET.tostring(root, encoding="unicode")})
    print("Controls", guid)


def settings():
    """The manifest: the title's scene first, the controls, Oswald for the HUD and text with the
    masthead's, the headlines' and Roboto beside it, and a 1280x720 frame, letterboxed. The run
    behaviour is behaviors.py's, since that is what makes its class asset."""
    have = existing()
    mcp("project_settings_set", {
        "defaultSceneId": have[("Start", "SceneDocument")],
        "defaultInputMapId": have[("Controls", "InputMapAsset")],
        "defaultUiFontId": have[("Oswald-SemiBold", "FontAsset")],
        "uiFontIds": [have[("LilitaOne-Regular", "FontAsset")],
                      have[("AlfaSlabOne-Regular", "FontAsset")],
                      have[("Roboto-Bold", "FontAsset")]],
        "renderWidth": 1280, "renderHeight": 720, "renderFit": "Letterbox"})
    print("settings written")


def presets():
    """The export targets: the Linux desktop, the Steam Deck (a 1280x800 frame, fullscreen), the
    Web (the page is index.html, so the export serves at its root) and Windows, where it is built.
    Each ships the credits."""
    mcp("export_preset_set", {"name": "Linux64 Desktop", "platform": "Linux64",
                              "templateId": "diligent-linux64-release-0.1.0",
                              "playerName": "PaperKid", "outputSubdir": "Linux64",
                              "additionalFiles": ["CREDITS.md"]})
    mcp("export_preset_set", {"name": "Steam Deck", "platform": "Linux64",
                              "templateId": "diligent-steamdeck-release-0.1.0",
                              "playerName": "PaperKid", "outputSubdir": "SteamDeck",
                              "additionalFiles": ["CREDITS.md"], "overridesRender": True,
                              "renderWidth": 1280, "renderHeight": 800, "overridesWindow": True,
                              "windowMode": "Fullscreen", "windowResizable": False})
    mcp("export_preset_set", {"name": "Web", "platform": "Web",
                              "templateId": "diligent-web-release-0.1.0",
                              "playerName": "index", "outputSubdir": "Web",
                              "additionalFiles": ["CREDITS.md"]})
    mcp("export_preset_set", {"name": "Windows Desktop", "platform": "Win64",
                              "templateId": "diligent-win64-release-0.1.0",
                              "playerName": "PaperKid", "outputSubdir": "Windows64",
                              "additionalFiles": ["CREDITS.md"]})
    print("export presets written")


if __name__ == "__main__":
    main()
