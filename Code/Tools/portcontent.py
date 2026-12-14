#!/usr/bin/env python3
"""portcontent.py: carries a Beef era project's AUTHORED content into a project this engine made.

WHY IT EXISTS. A sample game is rebuilt by running its own Tools scripts, which is how both
upstream trees made them, and that reproduces everything the scripts produce: the imports, the
screens, the generated levels, the controls. It does NOT reproduce what was authored by hand in
the editor, one entity or one curve at a time, because no script ever held it: a game's first
levels, its particle effects, its icons, its environment profile. Raptor rebuilt Sky Hopper's
levels 1 to 3 from Sedulous's summaries when it recreated the game, which invents content; this
carries the content over instead, and writes it through the engine's own tools so what lands is
this engine's format rather than a rewritten file.

WHAT HAS TO CHANGE on the way, each measured rather than assumed:

  * THE IDS. A project built again mints new ids for everything imported, so every reference in
    the old data names an asset that no longer exists. The map is by name and type, with the
    group's tail breaking ties (an imported model nests one folder deeper here than it did).
  * THE TYPE NAMES. An engine asset was `Sedulous.X` and is `Diligent.X`; its stable id is FNV-1a
    over that name, which both engines compute the same way, so the id follows the name. A
    PLUGIN's types never carried the prefix, so theirs are unchanged, which this checks rather
    than trusts.
  * THE ARRAYS. This engine writes every element of an array of objects inside <object>; the Beef
    wrote some arrays that way and others bare. An array that arrives bare is wrapped.
  * THE BEHAVIOUR OVERRIDES. The kinds are not the same numbers: a float was 1 and is 3, a bool
    was 3 and is 1, an entity was 7 and is 5, and the value's field is named for its type here
    (`float`, `bool`) rather than `number`. Carried over unmapped, every override would be read
    as the wrong type in silence.
"""
import io, json, os, re, sys
from collections import defaultdict


def fnv1a(text):
    """The stable type id: FNV-1a over the qualified name, as both engines compute it."""
    h = 0xCBF29CE484222325
    for ch in text:
        h ^= ord(ch) & 0xFF
        h = (h * 0x100000001B3) & 0xFFFFFFFFFFFFFFFF
    return h


def read_old_assets(project):
    """Every .xasset in the old project: its guid, type, name and group."""
    out = {}
    content = os.path.join(project, "Content")
    for root, _, names in os.walk(content):
        for name in sorted(names):
            if not name.endswith(".xasset"):
                continue
            path = os.path.join(root, name)
            text = io.open(path, encoding="utf-8").read()
            guid = re.search(r'<string name="guid">([^<]+)</string>', text)
            type_name = re.search(r'<string name="typeName">([^<]+)</string>', text)
            if not (guid and type_name):
                continue
            group = os.path.dirname(path)[len(content):].strip("\/").replace("\\", "/")
            out[guid.group(1)] = {
                "guid": guid.group(1),
                "type": type_name.group(1),
                "short": type_name.group(1).rsplit(".", 1)[-1],
                "name": os.path.splitext(name)[0],
                "group": group,
                "path": path,
                "text": text,
            }
    return out


def map_guids(old, new_assets):
    """Old guid to new guid, by name and type, the group's tail breaking ties."""
    buckets = defaultdict(list)
    for a in new_assets:
        buckets[(a["name"], a["type"].rsplit(".", 1)[-1])].append(a)

    mapped, unresolved = {}, []
    for guid, info in old.items():
        found = buckets.get((info["name"], info["short"]), [])
        if len(found) == 1:
            mapped[guid] = found[0]["guid"]
            continue
        if len(found) > 1:
            tail = info["group"].rsplit("/", 1)[-1]
            narrowed = [a for a in found if a["group"].rsplit("/", 1)[-1] == tail]
            if len(narrowed) == 1:
                mapped[guid] = narrowed[0]["guid"]
                continue
            narrowed = [a for a in found if a["group"].endswith(info["group"])]
            if len(narrowed) == 1:
                mapped[guid] = narrowed[0]["guid"]
                continue
        unresolved.append(info)
    return mapped, unresolved


# The behaviour value kinds: the Beef's number to this engine's, with the field each one writes.
# BehaviorValueKind here is None, Bool, Int, Float, Text, Entity, Float3, Float4, Asset.
BEEF_KINDS = {
    1: ("float", 3, "f32"),
    2: ("int", 2, "i32"),
    3: ("bool", 1, "bool"),
    4: ("text", 4, "string"),
    7: ("entity", 5, "string"),
    8: ("asset", 8, "string"),
}


def port_overrides(text):
    """Rewrites every behaviour override: the kind's number, the value's field and its element.

    An override reads <u64 nameHash><u8 kind> then one value. The Beef wrote a float as kind 1 in
    <f64 name="number">, a bool as kind 3 in <bool name="boolean">, and an id as <string name="id">.
    """
    pattern = re.compile(
        r'<u64 name="nameHash">(\d+)</u64>\s*<u8 name="kind">(\d+)</u8>\s*'
        r'<(f64|bool|string|i32|f32) name="(number|boolean|id|int|float|text|asset|entity)">'
        r'([^<]*)</\3>')

    def one(m):
        name_hash, kind, _, _, value = m.group(1), int(m.group(2)), m.group(3), m.group(4), m.group(5)
        field, new_kind, element = BEEF_KINDS.get(kind, ("float", 3, "f32"))
        if element == "f32":
            value = repr(float(value)) if value else "0"
        return ('<u64 name="nameHash">%s</u64><u8 name="kind">%d</u8>'
                '<%s name="%s">%s</%s>' % (name_hash, new_kind, element, field, value, element))

    return pattern.sub(one, text)


def array_span(text, array_name):
    """Where `array_name`'s body begins and ends, or None.

    A SELF CLOSING ARRAY IS NOT AN OPENING: `<array name="overrides" count="0"/>` nests inside the
    very arrays this walks, and counting it as one sent the walk past the real close, which lost
    the wrapper's closing tag and produced a stream the engine refused.
    """
    opening = re.search(r'<array name="%s" count="(\d+)"(/?)>' % re.escape(array_name), text)
    if (opening is None) or opening.group(2):
        return None

    count = int(opening.group(1))
    start, depth, i = opening.end(), 1, opening.end()
    while i < len(text):
        if text.startswith("<array", i):
            close = text.find(">", i)
            if (close > 0) and (text[close - 1] != "/"):
                depth += 1
        elif text.startswith("</array>", i):
            depth -= 1
            if depth == 0:
                return start, i, count
        i += 1

    return None


def wrap_array(text, array_name, first_field):
    """Wraps the bare elements of `array_name` in <object>, as this engine's reader expects.

    The elements are found by their first field: one starts at each occurrence and ends where the
    next begins, or at the array's close.
    """
    span = array_span(text, array_name)
    if span is None:
        return text

    start, end, count = span
    body = text[start:end]
    if count == 0:
        return text

    marks = [m.start() for m in re.finditer(re.escape(first_field), body)]
    if (len(marks) != count) or ("<object>" in body[:marks[0]]):
        return text # already wrapped, or not the shape this knows

    pieces = []
    for index, mark in enumerate(marks):
        stop = marks[index + 1] if (index + 1) < len(marks) else len(body)
        pieces.append("<object>" + body[mark:stop].rstrip() + "</object>")

    return text[:start] + body[:marks[0]] + "".join(pieces) + text[end:]


def wrap_all(text, array_name, first_field):
    """Wraps the elements of EVERY array of this name, not only the first.

    A scene holds one `overrides` per attached behaviour, so missing one leaves a single element
    bare: the reader then fails with NotFound and names nothing, which is how the one unwrapped
    override among seventeen was found.
    """
    out, at = [], 0
    opening = re.compile(r'<array name="%s" count="(\d+)"(/?)>' % re.escape(array_name))
    while True:
        found = opening.search(text, at)
        if found is None:
            out.append(text[at:])
            return "".join(out)

        out.append(text[at:found.start()])
        if found.group(2) or (found.group(1) == "0"):
            out.append(found.group(0)) # self closing or empty: nothing to wrap
            at = found.end()
            continue

        span = array_span(text[found.start():], array_name)
        if span is None:
            out.append(found.group(0))
            at = found.end()
            continue

        piece_end = found.start() + span[1] + len("</array>")
        out.append(wrap_array(text[found.start():piece_end], array_name, first_field))
        at = piece_end


def port_payload(text, guid_map, class_map):
    """The body of an old asset or scene, as this engine reads it.

    `class_map` carries a script class's old id to the behaviour class asset that replaced it,
    which the plain guid map cannot know: the type changed with the scripting.
    """
    # The ids first, so an override's asset or entity id is already this project's.
    def swap(m):
        found = guid_map.get(m.group(1)) or class_map.get(m.group(1))
        return ">" + found + "<" if found else m.group(0)

    text = re.sub(r">([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-"
                  r"[0-9a-fA-F]{4}-[0-9a-fA-F]{12})<", swap, text)

    # Every array of objects the Beef wrote bare, each named by the field its element opens
    # with, then the kinds inside the overrides.
    # WHICH ARRAYS WRAP IS NOT A GUESS and not a property of arrays: it is which helper the
    # type's serializer uses. BehaviorSerialize.Objects opens an object per element
    # (BeginObject/EndObject), so `behaviors` and `overrides` arrive wrapped; SerializeObjectList
    # and the prefab record's own writer do not, so `bones`, `legs`, `members` and the prefab
    # instances stay bare. Wrapping those broke aim_ik and foot_ik, which read fine bare.
    for name, first in [("overrides", '<u64 name="nameHash">'),
                        ("behaviors", '<string name="class">')]:
        text = wrap_all(text, name, first)

    text = port_overrides(text)
    return text


def type_here(old_type):
    """The type name this engine knows, and whether its stable id moves with it."""
    return ("Diligent." + old_type[len("Sedulous."):]) if old_type.startswith("Sedulous.") \
        else old_type


def report_unmapped(unresolved):
    kinds = defaultdict(int)
    for info in unresolved:
        kinds[info["short"]] += 1
    for kind, count in sorted(kinds.items()):
        print("  unmapped %-28s %d" % (kind, count))


def mcp_client(port, token_dir=None):
    """The MCP client the sample projects' Tools use, loaded from one of them."""
    here = os.path.dirname(os.path.abspath(__file__))
    tools = os.path.join(here, "..", "..", "Data", "SampleProjects", "ShaderGallery", "Tools")
    sys.path.insert(0, os.path.normpath(tools))
    os.environ.setdefault("MCP_PORT", str(port))
    if token_dir:
        os.environ["MCP_TOKEN_DIR"] = token_dir
    import mcp
    return mcp


def port_assets(client, old, guid_map, class_map, wanted, group_of=None):
    """Creates each wanted old asset in the open project and writes its ported payload.

    `wanted` is a list of old asset records. The new asset is made by TYPE rather than by a
    creator's label, so a type with no New Asset entry still ports. Answers the new guids by the
    old ones, which the caller folds into the map for whatever references them.
    """
    made = {}
    for info in wanted:
        new_type = type_here(info["type"])
        group = group_of(info) if group_of else info["group"]
        created = client.call("asset_create", {"type": new_type, "name": info["name"],
                                               "group": group})
        made[info["guid"]] = created["guid"]
        print("made %-22s %-34s %s" % (info["short"], group + "/" + info["name"],
                                       created["guid"]))
    return made


def write_payloads(client, old, guid_map, class_map, made):
    """Writes each made asset's payload: the old one, translated, under the new envelope's head."""
    written = 0
    for old_guid, new_guid in made.items():
        info = old[old_guid]
        fresh = client.call("asset_data_read", {"guid": new_guid})["xml"]

        # The envelope's head is THIS engine's (its guid, type name and data versions); only the
        # payload's body travels.
        body = info["text"]
        body = body[body.index('<object name="payload">'):body.rindex("</root>")]
        body = port_payload(body, guid_map, class_map)

        # The old payload's own dataVersions head goes: the fresh one states this engine's.
        head = fresh[:fresh.index('<object name="payload">')]
        candidate = head + body + "</root>\n"
        try:
            client.call("asset_data_write", {"guid": new_guid, "xml": candidate})
            written += 1
        except SystemExit as e:
            print("REFUSED %-30s %s" % (info["name"], str(e)[:160]))
    print("wrote %d of %d payloads" % (written, len(made)))
    return written


class StdioClient:
    """The headless host over one pipe: the same `call` the sample Tools use, without an editor.

    A port runs against Tools.Mcp rather than a running editor on purpose: it writes a great many
    assets, and the editor would be a second writer over the same files.
    """

    def __init__(self, executable, project):
        import subprocess
        self.process = subprocess.Popen([executable], stdin=subprocess.PIPE,
                                        stdout=subprocess.PIPE, text=True, encoding="utf-8")
        self.next_id = 0
        self.rpc("initialize", {"protocolVersion": "2025-06-18", "capabilities": {},
                                "clientInfo": {"name": "portcontent", "version": "1"}})
        self.call("project_open", {"directory": project})

    def rpc(self, method, params):
        self.next_id += 1
        ident = self.next_id
        self.process.stdin.write(json.dumps({"jsonrpc": "2.0", "id": ident, "method": method,
                                             "params": params}) + "\n")
        self.process.stdin.flush()
        while True:
            line = self.process.stdout.readline()
            if not line:
                raise SystemExit("the host closed")
            message = json.loads(line)
            if message.get("id") == ident:
                return message

    def call(self, tool, args):
        message = self.rpc("tools/call", {"name": tool, "arguments": args})
        if "error" in message:
            raise SystemExit("%s failed: %s" % (tool, json.dumps(message["error"])[:400]))
        result = message["result"]
        text = "".join(part.get("text", "") for part in result.get("content", []))
        if result.get("isError"):
            raise SystemExit("%s failed: %s" % (tool, text[:400]))
        try:
            return json.loads(text)
        except ValueError:
            return {"text": text}

    def close(self):
        self.process.stdin.close()
        self.process.wait(timeout=60)


def stream_of(info):
    """The .scene.data beside an asset's envelope: a scene's or a prefab's body."""
    path = os.path.splitext(info["path"])[0] + ".scene.data"
    return io.open(path, encoding="utf-8").read() if os.path.exists(path) else None


def port_streams(client, old, guid_map, class_map, wanted, tool, group_of=None):
    """Writes each wanted scene or prefab through its own tool, which validates before it writes.

    The stream travels; the asset is made by the write itself, so nothing has to be created first.
    """
    made, refused = {}, []
    for info in wanted:
        stream = stream_of(info)
        if stream is None:
            refused.append((info["name"], "no .scene.data beside the envelope"))
            continue

        body = port_payload(stream, guid_map, class_map)
        group = group_of(info) if group_of else info["group"]
        try:
            written = client.call(tool, {"name": info["name"], "group": group, "xml": body})
            made[info["guid"]] = written["guid"]
            print("wrote %-8s %-34s %s" % (tool.split("_")[0], group + "/" + info["name"],
                                           written["guid"]))
        except SystemExit as e:
            refused.append((info["name"], str(e)[:200]))

    for name, why in refused:
        print("REFUSED %-28s %s" % (name, why))
    return made
