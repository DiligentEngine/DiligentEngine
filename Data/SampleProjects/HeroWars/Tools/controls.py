#!/usr/bin/env python3
"""controls.py: HeroWars' input map (Controls), written through the editor's MCP, and made the
project's default.

- Move: the arrow keys (the original's controls) or the left stick.
- Fire: Space held (the original's), or the pad's south button (A) or right shoulder.
- Start: the start screen's "press to start": Enter, Space, a left click, or the pad's south
  button or Start.
- Retry and Exit: the game over's buttons by key (a click on the buttons works too): Retry is Enter
  or the pad's south button or Start, Exit is Escape or the pad's east button. Not a click: one on
  Exit would be a Retry as well.

Codes are the engine's enums' values (Diligent.Shell KeyCode, MouseButton and GamepadButton,
Diligent.Input StickCode and BindingSource). Sky Hopper's controls.py is where this comes from.
"""
import os, sys
import xml.etree.ElementTree as ET
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mcp import call as mcp

KEY, MOUSE_BUTTON, GAMEPAD_BUTTON, GAMEPAD_STICK, COMPOSITE = 0, 1, 4, 6, 7
BUTTON, AXIS2D = 0, 2
RETURN, ESCAPE, SPACE = 61, 62, 65
RIGHT, LEFT, DOWN, UP = 88, 89, 90, 91
MOUSE_LEFT = 0
SOUTH, EAST, RIGHT_SHOULDER, START = 0, 1, 5, 14
LEFT_STICK = 0

ACTIONS = [
    ("Move", AXIS2D, [dict(source=COMPOSITE, negX=LEFT, posX=RIGHT, negY=DOWN, posY=UP),
                      dict(source=GAMEPAD_STICK, code=LEFT_STICK, invert=True)]),
    ("Fire", BUTTON, [dict(source=KEY, code=SPACE),
                      dict(source=GAMEPAD_BUTTON, code=SOUTH),
                      dict(source=GAMEPAD_BUTTON, code=RIGHT_SHOULDER)]),
    ("Start", BUTTON, [dict(source=KEY, code=RETURN),
                       dict(source=KEY, code=SPACE),
                       dict(source=MOUSE_BUTTON, code=MOUSE_LEFT),
                       dict(source=GAMEPAD_BUTTON, code=SOUTH),
                       dict(source=GAMEPAD_BUTTON, code=START)]),
    ("Retry", BUTTON, [dict(source=KEY, code=RETURN),
                       dict(source=GAMEPAD_BUTTON, code=SOUTH),
                       dict(source=GAMEPAD_BUTTON, code=START)]),
    ("Exit", BUTTON, [dict(source=KEY, code=ESCAPE),
                      dict(source=GAMEPAD_BUTTON, code=EAST)]),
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
    region = b.get("region", (0, 0, 1, 1))  # touch: x, y, width, height, normalized over the screen
    for k, v in zip(("regionX", "regionY", "regionW", "regionH"), region):
        el(parent, "f32", k, str(v))
    el(parent, "f32", "stickRadius", str(b.get("stickRadius", 0.15)))


def main():
    found = [a["guid"] for a in mcp("asset_list", {})["assets"]
             if a["type"].rsplit(".", 1)[-1] == "InputMapAsset" and a["name"] == "Controls"]
    guid = found[0] if found \
        else mcp("asset_create", {"creator": "Input Map", "name": "Controls"})["guid"]
    root = ET.fromstring(mcp("asset_data_read", {"guid": guid})["xml"])
    payload = root.find("object[@name='payload']")
    body = payload.find("object")  # the stored object, inside the payload

    # The sets are replaced whole, in place: a re-run leaves one Gameplay set, not two.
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
    mcp("project_settings_set", {"defaultInputMapId": guid})
    print("Controls", guid)


main()
