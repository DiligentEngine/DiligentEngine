#!/usr/bin/env python3
"""comparecontent.py <old project> <new project>: every authored value the rebuild did not carry.

WHY IT EXISTS. A sample game is rebuilt by running its own Tools scripts, and what no script holds
is carried over by `portcontent.py`. Neither reports what it MISSED. Sky Hopper landed sound, with
243 assets up to date, no dangling reference and a clean cook, and drew the engine's pale grey sky
for five levels, because its environment profile had been created and never written: every scene
named the profile, the profile held defaults, and A DEFAULT IS A VALID VALUE. No cook, no validate
and no health check can tell an unwritten field from a chosen one. Only the game it came from can.

So this reads both projects from disk, pairs their assets, and compares what is INSIDE them:

  * THE PAYLOAD of every AUTHORED .xasset, field by field, by the path the field sits at. The
    envelope is skipped (a guid, a type name and a stable type id are all expected to differ), and
    this engine's extra <object> around a payload and around each element of an array is
    normalised away, so a wrapped array and a bare one flatten alike.
  * THE IMPORT SETTINGS of an IMPORTED one, the `.importSettings.data` key and value file, which
    is how an importer was told to treat a source file and is the only part of an import a person
    authored. An imported asset's payload is its importer's output, and two engines' importers do
    not write the same bytes or even the same fields, so comparing those is noise: `--imported`
    asks for it anyway. An asset counts as imported when its group, or a group above it, holds an
    asset that names a source file, which is what makes a model's meshes and clips part of the
    import that made them.
  * THE STREAM beside it with --streams, the `.scene.data` or `.data` payload of a scene, a prefab
    or a curve. Off by default: a carried scene's entity ids are MINTED by the writer that landed
    it, so every id differs by design and the report is mostly that.

AN ID IS COMPARED BY WHAT IT NAMES, not by its digits. Every asset id is minted again by a rebuild,
so a field holding one is resolved through the same name and type map `portcontent.py` ports with:
the old id's asset and the new id's asset have to be the same asset. An id that names nothing in
the old project is not an asset reference (an entity, a behaviour class) and is left alone.

A DIFFERENCE THAT HAS BEEN LOOKED AT AND IS RIGHT goes in the new project's
`Tools/compare-accepted.txt`, one substring of the row per line with the reason above it. A row it
matches is counted as accepted rather than reported, so the gate keeps its meaning and every
accepted difference has its reason written down beside it.

Exit 1 when anything differs, so it can gate a port the way the test battery gates a change.
"""
import io, os, re, sys
import xml.etree.ElementTree as ElementTree

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from portcontent import read_old_assets, map_guids

GUID = re.compile(r"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$")
NIL = "00000000-0000-0000-0000-000000000000"

# The envelope: a new project mints its own guid, this engine's type name carries its namespace,
# and the stable type id is FNV-1a over that name, so all three differ by design.
ENVELOPE = {"guid", "typeName", "typeNamespace", "dataVersions"}

# A float written by two engines is not written to the same number of places (0.3492 and 0.349),
# so a difference has to be larger than the last place either one keeps.
TOLERANCE = 1e-3


def flatten(element, path="", out=None, seen=None):
    """Every leaf under `element` as path to text, an unnamed wrapper contributing nothing.

    A repeat at the same path takes an index, counted over the WHOLE path rather than among its
    parent's children, so an array whose elements are wrapped flattens to the same paths as one
    whose elements are bare.
    """
    out = {} if out is None else out
    seen = {} if seen is None else seen
    for child in element:
        name = child.get("name")
        here = path if name is None else (path + "/" + name if path else name)
        if len(child) > 0:
            flatten(child, here, out, seen)
            continue
        index = seen.get(here, 0)
        seen[here] = index + 1
        out[here if index == 0 else "%s#%d" % (here, index)] = (child.text or "").strip()
    return out


def payload_of(text):
    root = ElementTree.fromstring(text)
    for child in root:
        if child.get("name") == "payload":
            return flatten(child)
    return {}


def same_number(a, b):
    try:
        return abs(float(a) - float(b)) <= TOLERANCE
    except ValueError:
        return False


def same_id(old_value, new_value, guid_map, old_assets):
    """An id is the same when it names the same asset, whatever its digits."""
    if (old_value == NIL) or (new_value == NIL):
        return old_value == new_value, None
    if old_value not in old_assets:
        return True, None # not an asset reference: an entity, a class, something else
    wanted = guid_map.get(old_value)
    if wanted is None:
        info = old_assets[old_value]
        return False, "names %s %s which the rebuild does not have" % (
            info["short"], (info["group"] + "/" + info["name"]).strip("/"))
    return wanted == new_value, None


TYPE_ID = re.compile(r"^[0-9]{15,20}$")
TYPE_NAME = re.compile(r"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)+$")


def type_reference(old_value, new_value):
    """A stable type id on one side and the type's NAME on the other.

    Not a difference and not comparable either: this engine writes the name where the Beef wrote
    FNV-1a over its own qualified name, and the two names are not the same string, so no
    arithmetic here can pair them. Counted and set aside rather than reported as a loss.
    """
    return bool(TYPE_ID.match(old_value) and TYPE_NAME.match(new_value))


def group_paths(fields):
    """The flattened fields by their path WITHOUT the repeat index, in document order."""
    out = {}
    for path, value in fields.items():
        out.setdefault(path.split("#", 1)[0], []).append(value)
    return out


def as_named(value, guid_map, old_assets):
    """An old value with its asset id mapped, so two arrays of ids compare by what they name."""
    if GUID.match(value) and (value in old_assets):
        return guid_map.get(value, value)
    return value


def compare_array(base, old_values, new_values, guid_map, old_assets):
    """An array compared as a BAG rather than by position.

    One element inserted or dropped shifts every element after it, and a positional comparison
    then reports the whole tail as changed: thirty rows for one missing property. What is worth
    reporting is which values are on one side and not the other.
    """
    old_bag = [as_named(v, guid_map, old_assets) for v in old_values]
    only_old = [v for v in old_bag if old_bag.count(v) > new_values.count(v)]
    only_new = [v for v in new_values if new_values.count(v) > old_bag.count(v)]
    if not (only_old or only_new):
        return [], only_old, only_new
    row = (base + " (array)",
           ", ".join(sorted(set(only_old))[:6]) or "(nothing extra)",
           ", ".join(sorted(set(only_new))[:6]) or "(nothing extra)")
    return [row], only_old, only_new


def compare_fields(old_fields, new_fields, guid_map, old_assets):
    """Three kinds of row: a value that differs, a field on one side only, a type reference."""
    differs, shape, types = [], [], []
    grouped_old, grouped_new = group_paths(old_fields), group_paths(new_fields)
    for base in sorted(set(grouped_old) | set(grouped_new)):
        if base.split("/", 1)[0] in ENVELOPE:
            continue
        old_values, new_values = grouped_old.get(base, []), grouped_new.get(base, [])
        if (len(old_values) > 1) or (len(new_values) > 1):
            if not old_values or not new_values:
                # The whole array is on one side: a key this engine renamed, keeps or does not,
                # which is its record shape rather than a value the rebuild dropped.
                shape.append((base + " (array)", "(absent)" if not old_values else "%d value(s)"
                              % len(old_values),
                              "(absent)" if not new_values else "%d value(s)" % len(new_values)))
                continue
            rows, only_old, only_new = compare_array(base, old_values, new_values, guid_map,
                                                     old_assets)

            # The test is on what DIFFERS, not on the whole array: an array of type references
            # pairs element for element where the names happen to agree, and the rest reads as a
            # bag of ids against a bag of names.
            into = types if (rows and only_old and only_new
                             and all(TYPE_ID.match(v) for v in only_old)
                             and all(TYPE_NAME.match(v) for v in only_new)) else differs
            into.extend(rows)
            continue

        path = base
        old_value = old_values[0] if old_values else None
        new_value = new_values[0] if new_values else None
        if old_value is None:
            shape.append((path, "(absent)", new_value))
            continue
        if new_value is None:
            shape.append((path, old_value, "(absent)"))
            continue
        if old_value == new_value:
            continue
        if GUID.match(old_value) or GUID.match(new_value):
            ok, why = same_id(old_value, new_value, guid_map, old_assets)
            if not ok:
                differs.append((path, why or old_value, new_value))
            continue
        if same_number(old_value, new_value):
            continue
        if type_reference(old_value, new_value):
            types.append((path, old_value, new_value))
            continue
        differs.append((path, old_value, new_value))
    return differs, shape, types


def import_settings(path):
    """The `.importSettings.data` beside an asset: one key and value per line."""
    beside = os.path.splitext(path)[0] + ".importSettings.data"
    if not os.path.isfile(beside):
        return None
    out = {}
    for line in io.open(beside, encoding="utf-8"):
        if "=" in line:
            key, value = line.split("=", 1)
            out[key.strip()] = value.strip()
    return out


def import_groups(assets):
    """Every group that an import wrote into, so its whole output can be told from authored data.

    A model import writes its meshes, its materials and its clips beside the asset that names the
    source file, and one folder deeper here than it did there, so the test is the group itself or
    any group above it.
    """
    return {info["group"] for info in assets.values()
            if re.search(r'<string name="source">\s*\S[^<]*</string>', info["text"])}


def imported(info, groups):
    group = info["group"]
    return any((group == root) or group.startswith(root + "/") for root in groups)


def stream(path):
    """The payload stream beside an asset: `<name>.scene.data`, or `<name>.data`."""
    stem = os.path.splitext(path)[0]
    for suffix in (".scene.data", ".data"):
        if os.path.isfile(stem + suffix):
            return io.open(stem + suffix, encoding="utf-8").read()
    return None


def accepted_rows(*projects):
    """The differences this game has reviewed and keeps, one substring of a row per line.

    Looked for in EACH project given, the rebuild first: the list is the game's, and it lives with
    the game's tools, which a rebuild into a fresh directory does not carry.
    """
    for project in projects:
        path = os.path.join(project, "Tools", "compare-accepted.txt")
        if not os.path.isfile(path):
            continue
        out = []
        for line in io.open(path, encoding="utf-8"):
            line = line.split("#", 1)[0].strip()
            if line:
                out.append(line)
        return out
    return []


def named(info):
    return "%-24s %s" % (info["short"], (info["group"] + "/" + info["name"]).strip("/"))


def report(title, rows):
    print("%s: %s" % (title, "none" if not rows else len(rows)))
    for row in rows:
        print("  " + row)


def main():
    if len(sys.argv) < 3:
        raise SystemExit(__doc__.splitlines()[0])
    old_project, new_project = sys.argv[1], sys.argv[2]
    streams = "--streams" in sys.argv[3:]
    payloads_of_imports = "--imported" in sys.argv[3:]

    old_assets = read_old_assets(old_project)
    new_assets = read_old_assets(new_project)
    guid_map, unresolved = map_guids(old_assets, list(new_assets.values()))
    old_imports, new_imports = import_groups(old_assets), import_groups(new_assets)

    order = lambda info: (info["short"], info["group"], info["name"])

    # An asset of a kind the rebuild has NOWHERE is not a loss, it is a kind that went away: a
    # script class became a behaviour class, and nothing can pair the two. One the rebuild has
    # elsewhere and not here is a loss, and fails.
    kinds_here = {info["short"] for info in new_assets.values()}
    missing = [named(info) for info in sorted(unresolved, key=order)
               if info["short"] in kinds_here]
    gone = [named(info) for info in sorted(unresolved, key=order)
            if info["short"] not in kinds_here]

    carried = set(guid_map.values())
    added = [named(info) for guid, info in sorted(new_assets.items(), key=lambda kv: order(kv[1]))
             if guid not in carried]

    differing, shaped, typed, authored, imports = [], [], [], 0, 0
    for old_guid, new_guid in sorted(guid_map.items()):
        old_info, new_info = old_assets[old_guid], new_assets[new_guid]
        where = named(old_info).strip()

        rows = ([], [], [])

        def add(found, prefix=""):
            for bucket, into in zip(found, rows):
                into.extend((prefix + path, was, now) for path, was, now in bucket)

        if imported(old_info, old_imports) or imported(new_info, new_imports):
            imports += 1
            if payloads_of_imports:
                add(compare_fields(payload_of(old_info["text"]), payload_of(new_info["text"]),
                                   guid_map, old_assets))
        else:
            authored += 1
            add(compare_fields(payload_of(old_info["text"]), payload_of(new_info["text"]),
                               guid_map, old_assets))

        old_settings = import_settings(old_info["path"])
        new_settings = import_settings(new_info["path"])
        if (old_settings is not None) and (new_settings is not None):
            add(compare_fields(old_settings, new_settings, guid_map, old_assets),
                "importSettings/")
        elif old_settings is not None:
            rows[0].append(("importSettings", "(present)", "(absent)"))

        if streams:
            old_stream, new_stream = stream(old_info["path"]), stream(new_info["path"])
            if (old_stream is not None) and (new_stream is not None):
                add(compare_fields(flatten(ElementTree.fromstring(old_stream)),
                                   flatten(ElementTree.fromstring(new_stream)),
                                   guid_map, old_assets), "stream/")

        for bucket, into in zip(rows, (differing, shaped, typed)):
            for path, was, now in bucket:
                into.append("%-46s %-30s was %-26s now %s" % (where, path, was, now))

    # Matched with the whitespace collapsed on both sides: a row is padded into columns, so how
    # many spaces fall between an asset's name and its field is a property of the longest name in
    # the run, not of the difference.
    waivers = [" ".join(w.split()) for w in accepted_rows(new_project, old_project)]
    flat = {row: " ".join(row.split()) for row in differing}
    accepted = [row for row in differing if any(w in flat[row] for w in waivers)]
    differing = [row for row in differing if row not in accepted]

    print("paired %d asset(s) of %d in the old project, %d in the new: %d authored, %d imported"
          % (authored + imports, len(old_assets), len(new_assets), authored, imports))
    report("not in the rebuild", missing)
    report("of a kind the rebuild does not have", gone)
    report("new in the rebuild", added)
    report("VALUES THAT DIFFER", differing)
    print("differences this project accepts: %d%s"
          % (len(accepted), " (--all lists them)" if accepted else ""))

    # Neither is a loss, and both are loud, so they are counted rather than listed: a field on one
    # side only is this engine's record shape (a renamed key, one it does not keep, one it adds),
    # and a type reference cannot be paired at all.
    print("fields on one side only: %d%s" % (len(shaped), " (--all lists them)" if shaped else ""))
    print("type references, not comparable: %d%s"
          % (len(typed), " (--all lists them)" if typed else ""))
    if "--all" in sys.argv[3:]:
        for row in accepted + shaped + typed:
            print("  " + row)

    return 1 if (missing or differing) else 0


if __name__ == "__main__":
    sys.exit(main())
