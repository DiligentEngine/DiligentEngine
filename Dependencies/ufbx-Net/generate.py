#!/usr/bin/env python3
"""Generate the C# ufbx binding from the vendored Beef one.

  generate.py                        # ../ufbx-Beef/src -> src/
  generate.py <beef src dir> <out>
  generate.py --audit                # check, write nothing

Same arrangement as joltc-Net next door, and for the same reason: the Beef binding declares
243 structs, 60 enums and 203 functions over 3,798 lines, and a hand transcription of that is
an error waiting to happen whose symptom is one wrong field rather than a build break. The
generator audits itself on the way out, failing unless every declaration it was given appears
in what it wrote, and `--audit` re-runs that check without writing.

ufbx's Beef file is a DIFFERENT dialect from joltc's, which is why this is a second generator
rather than a flag on the first:

  [CRepr]                            on its own line, with `public struct` under it
  public struct X { .. }             rather than joltc's bare `struct`
  public ufbx_real x, y, z;          several fields to a line
  [Union] public using struct {..};  an ANONYMOUS union member, which C# has no spelling for

What each construct becomes:

  typealias ufbx_real = double       -> double, substituted inline (see below)
  public const T X = v;              -> public const T X = v;      (in UfbxConstants)
  public enum X : T { .. }           -> public enum X : T { .. }
  [CRepr] public struct X { .. }     -> [StructLayout(Sequential)] public unsafe struct X
  T[N] field                         -> an [InlineArray] type; a PARAMETER would be T*
  [Union] public using struct        -> a named nested [StructLayout(Explicit)] struct, or,
                                        where the union has one arm, that arm directly
  [CLink] extern R X(args);          -> [LibraryImport("ufbx")] public static partial R X(args)

Two facts worth stating because they are load bearing and were verified rather than assumed:

  ufbx_real is DOUBLE. ufbx.h defaults UFBX_REAL_TYPE to double and nothing in this
  dependency's build defines UFBX_REAL_IS_FLOAT, so every vector here is doubles. Getting
  this wrong halves or doubles the size of most structs in the file.

  bool is ONE byte, so it maps to `byte`. C#'s bool is not blittable and marshals as a four
  byte Win32 BOOL, which would shift every field after one.
"""

import io
import os
import re
import sys

PRIM = {
    "void": "void",
    "float": "float",
    "double": "double",
    "bool": "byte",
    "char8": "byte",
    "int8": "sbyte",
    "int16": "short",
    "int32": "int",
    "int64": "long",
    "uint8": "byte",
    "uint16": "ushort",
    "uint32": "uint",
    "uint64": "ulong",
    "int": "nint",
    "uint": "nuint",
}

RESERVED = {
    "base", "object", "string", "event", "lock", "params", "ref", "out", "in", "is",
    "as", "new", "default", "fixed", "internal", "override", "readonly", "virtual",
    "class", "struct", "delegate", "operator", "checked", "unchecked", "this", "where",
    "from", "select", "into", "double", "float", "int", "uint", "long", "short", "byte",
    "char", "bool", "void", "sizeof", "typeof", "null", "true", "false",
}

# The plain typealiases, filled before any type is resolved.
SIMPLE = {}

# (element type, count) for every fixed-size array FIELD seen.
INLINE_ARRAYS = {}


# The exported DATA symbols, which the Beef declares as `[LinkName(..)] public static extern
# <type> <name>;`.
#
# They are NOT imported here, because the shipped ufbx.dll DOES NOT EXPORT THEM: `ufbx_abi_data`
# is a bare `extern` in the header and `ufbx_abi_data_def` expands to nothing in the source, so
# they are ordinary globals, and a Windows DLL exports only what is marked for export. A dump of
# the DLL's 206 exports finds none of these thirteen. So each is emitted as its VALUE, read out of
# ufbx/ufbx.c, with the line it came from; a `[LibraryImport]` of them would fail to bind at the
# first call.
#
# The audit below fails if the Beef declares a data symbol this table does not cover, so an
# upstream bump that adds one stops here instead of going quietly missing.
DATA = {
    "ufbx_source_version": ("uint", "(0 * 1000000u) + (21 * 1000u) + 2u",
        "ufbx.c:877, ufbx_pack_version(0, 21, 2)"),
    "ufbx_empty_string": ("ufbx_string", "default", "ufbx.c:30230"),
    "ufbx_empty_blob": ("ufbx_blob", "default", "ufbx.c:30231"),
    "ufbx_identity_matrix": ("ufbx_matrix",
        "new ufbx_matrix { m00 = 1, m11 = 1, m22 = 1 }", "ufbx.c:30232"),
    "ufbx_identity_transform": ("ufbx_transform",
        "new ufbx_transform { rotation = new ufbx_quat { w = 1 }, "
        "scale = new ufbx_vec3 { x = 1, y = 1, z = 1 } }", "ufbx.c:30233"),
    "ufbx_zero_vec2": ("ufbx_vec2", "default", "ufbx.c:30234"),
    "ufbx_zero_vec3": ("ufbx_vec3", "default", "ufbx.c:30235"),
    "ufbx_zero_vec4": ("ufbx_vec4", "default", "ufbx.c:30236"),
    "ufbx_identity_quat": ("ufbx_quat", "new ufbx_quat { w = 1 }", "ufbx.c:30237"),
    "ufbx_axes_right_handed_y_up": ("ufbx_coordinate_axes", "Axes(\"POSITIVE_X\", "
        "\"POSITIVE_Y\", \"POSITIVE_Z\")", "ufbx.c:30239"),
    "ufbx_axes_right_handed_z_up": ("ufbx_coordinate_axes", "Axes(\"POSITIVE_X\", "
        "\"POSITIVE_Z\", \"NEGATIVE_Y\")", "ufbx.c:30242"),
    "ufbx_axes_left_handed_y_up": ("ufbx_coordinate_axes", "Axes(\"POSITIVE_X\", "
        "\"POSITIVE_Y\", \"NEGATIVE_Z\")", "ufbx.c:30245"),
    "ufbx_axes_left_handed_z_up": ("ufbx_coordinate_axes", "Axes(\"POSITIVE_X\", "
        "\"POSITIVE_Z\", \"POSITIVE_Y\")", "ufbx.c:30248"),
}


def axes_expression(expr):
    """Turns the Axes("A", "B", "C") shorthand in DATA into the C# initializer."""
    if not expr.startswith("Axes("):
        return expr
    parts = [p.strip().strip('"') for p in expr[len("Axes("):-1].split(",")]
    return ("new ufbx_coordinate_axes { right = ufbx_coordinate_axis"
            ".UFBX_COORDINATE_AXIS_%s, up = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_%s, "
            "front = ufbx_coordinate_axis.UFBX_COORDINATE_AXIS_%s }" % tuple(parts))


def callback_signature(beef):
    """`function RET(T a, U b)` to a C# unmanaged function pointer type."""
    m = re.match(r"^function\s+([\w\.]+\**)\s*\((.*)\)$", beef.strip())
    if not m:
        return None
    ret, args = m.groups()
    parts = []
    for part in args.split(","):
        part = part.strip()
        if not part:
            continue
        pm = re.match(r"^([\w\.]+\**)\s+@?(\w+)$", part)
        if not pm:
            raise SystemExit("unparsed callback param: %r" % part)
        parts.append(csharp_type(pm.group(1)))
    parts.append(csharp_type(ret))
    return "delegate* unmanaged[Cdecl]<%s>" % ", ".join(parts)


def csharp_type(beef):
    beef = beef.strip()
    stars = ""
    while beef.endswith("*"):
        stars += "*"
        beef = beef[:-1].strip()
    if beef in SIMPLE:
        return SIMPLE[beef] + stars
    return PRIM.get(beef, beef) + stars


def ident(name):
    return "@" + name if name in RESERVED else name


def inline_name(element, count):
    return "Inline%sx%d" % (element.replace("*", "Ptr").replace(".", ""), count)


def join_continuations(text):
    """One declaration per line, by joining lines with unbalanced parentheses."""
    out = []
    depth = 0
    for line in text.split("\n"):
        if depth > 0 and out:
            out[-1] = out[-1].rstrip() + " " + line.strip()
        else:
            out.append(line)
        code = re.sub(r"/\*.*?\*/", "", line)
        code = re.sub(r"//.*$", "", code)
        depth += code.count("(") - code.count(")")
        if depth < 0:
            depth = 0
    return "\n".join(out)


def split_fields(body, owner):
    """A struct body to [(kind, payload)] in order.

    kind is "field" for (type, name, comment) or "union" for (name, [(type, name)]).
    """
    out = []
    lines = body.split("\n")
    i = 0
    while i < len(lines):
        raw = lines[i].strip()
        i += 1
        if not raw or raw.startswith("//"):
            continue

        # An ANONYMOUS union member. C# has no anonymous members, so it is named: the
        # Beef let its arms be read straight off the outer struct, and a reader of
        # ufbx.h expects that, so the name is noted in a comment at the call.
        if "[Union]" in raw or raw.startswith("public using struct"):
            while i < len(lines) and "{" not in lines[i] and "using struct" not in raw:
                raw = lines[i].strip()
                i += 1
            while i < len(lines) and "{" not in lines[i - 1]:
                i += 1
            arms = []
            while i < len(lines):
                arm = lines[i].strip()
                i += 1
                if arm.startswith("}"):
                    break
                if not arm or arm.startswith("//"):
                    continue
                for kind, payload in split_fields(arm, owner):
                    if kind == "field":
                        arms.append(payload)
            out.append(("union", arms))
            continue

        raw = re.sub(r"/\*.*?\*/", " ", raw)
        comment = ""
        cut = raw.find("//")
        if cut >= 0:
            comment = raw[cut:].lstrip("/").lstrip("<").strip()
            raw = raw[:cut]
        raw = raw.strip()
        if not raw:
            continue
        if not raw.endswith(";"):
            raise SystemExit("unterminated field in %s: %r" % (owner, raw))
        raw = raw[:-1].strip()

        m = re.match(r"^(?:public\s+)?([\w\.]+\**(?:\[[^\]]+\])?)\s+(.+)$", raw)
        if not m:
            raise SystemExit("unparsed field in %s: %r" % (owner, raw))
        type_text, names = m.group(1), m.group(2)

        # `public ufbx_real x, y, z;` is three fields of one type.
        for name in [n.strip() for n in names.split(",")]:
            if not re.match(r"^@?\w+$", name):
                raise SystemExit("unparsed field name in %s: %r" % (owner, name))
            name = name.lstrip("@")
            am = re.match(r"^([\w\.]+\**)\[([^\]]+)\]$", type_text)
            if am:
                element, count = am.group(1), int(am.group(2))
                INLINE_ARRAYS[(element, count)] = True
                out.append(("field", (inline_name(element, count), name, comment)))
            else:
                out.append(("field", (type_text, name, comment)))
            comment = ""
    return out


class Source:
    def __init__(self, text):
        self.text = join_continuations(text.replace("\r\n", "\n"))

    def typealiases(self):
        return re.findall(
            r"^[ \t]*(?:\[[^\]]*\]\s*)?(?:public\s+)?typealias\s+(\w+)\s*=\s*([^;]+);",
            self.text, re.M)

    def constants(self):
        out = []
        for m in re.finditer(
            r"^[ \t]*public const (\w+) (\w+) = ([^;]+);(?:[ \t]*//(.*))?$",
            self.text, re.M,
        ):
            beef_type, name, value, comment = m.groups()
            value = value.strip()
            # `~(uint32)0` is C# `~0u`.
            value = re.sub(r"~\(uint32\)0", "~0u", value)
            value = re.sub(r"\(uint32\)", "(uint)", value)
            out.append((csharp_type(beef_type), name, value, (comment or "").strip()))
        return out

    def enums(self):
        out = []
        for m in re.finditer(
            r"((?:^[ \t]*///[^\n]*\n)*)^[ \t]*public enum\s+(\w+)\s*:\s*(\w+)\s*\n[ \t]*\{\n(.*?)^[ \t]*\}",
            self.text, re.M | re.S,
        ):
            doc, name, base, body = m.groups()
            members = []
            for line in body.split("\n"):
                line = re.sub(r"/\*.*?\*/", " ", line).strip()
                if not line or line.startswith("//"):
                    continue
                comment = ""
                cut = line.find("//")
                if cut >= 0:
                    comment = line[cut:].lstrip("/").lstrip("<").strip()
                    line = line[:cut]
                line = line.strip().rstrip(",").strip()
                if not line:
                    continue
                cm = re.match(r"^(\w+)\s*(?:=\s*(.+))?$", line)
                if cm:
                    members.append((cm.group(1), (cm.group(2) or "").strip() or None,
                                    comment))
            out.append((name, csharp_type(base), members, doc))
        return out

    def structs(self):
        out = []
        # The closing brace has to be the STRUCT'S, matched at the indentation its
        # [CRepr] sits at. A bare `^[ 	]*\}` also matches the `};` that closes an
        # anonymous union block, which is indented one level deeper, and a struct with
        # fields AFTER such a block had every one of them silently cut off:
        # ufbx_material_map lost six, texture and has_value among them, and
        # ufbx_shader_texture_input lost nine.
        for m in re.finditer(
            r"((?:^[ \t]*///[^\n]*\n)*)^([ \t]*)\[CRepr\][ \t]*\n[ \t]*public struct\s+(\w+)\s*\n[ \t]*\{\n(.*?)^\2\}",
            self.text, re.M | re.S,
        ):
            doc, _indent, name, body = m.groups()
            out.append((name, split_fields(body, name), doc))
        return out

    def functions(self):
        out = []
        for m in re.finditer(
            r"\[CLink\]\s*public static extern\s+([\w\.]+\**)\s+(\w+)\s*\((.*?)\)\s*;",
            self.text,
        ):
            ret, name, args = m.groups()
            args = re.sub(r"/\*.*?\*/", " ", args)
            params = []
            if args.strip() and args.strip() != "void":
                for part in args.split(","):
                    part = part.strip()
                    if not part:
                        continue
                    am = re.match(r"^([\w\.]+)\[(\d+)\]\s+@?(\w+)$", part)
                    if am:
                        # In C a fixed-size array parameter decays to a pointer.
                        params.append((am.group(1) + "*", am.group(3)))
                        continue
                    pm = re.match(r"^([\w\.]+\**)\s+@?(\w+)$", part)
                    if not pm:
                        raise SystemExit("unparsed param in %s: %r" % (name, part))
                    params.append((pm.group(1), pm.group(2)))
            out.append((ret, name, params))
        return out


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    audit = "--audit" in sys.argv
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    src_dir = args[0] if args else os.path.join(here, "..", "ufbx-Beef", "src")
    out_dir = args[1] if len(args) > 1 else os.path.join(here, "src")

    text = io.open(os.path.join(src_dir, "ufbx.bf"), encoding="utf-8").read()
    source = Source(text)

    for name, value in source.typealiases():
        target = value.strip()
        fp = callback_signature(target)
        SIMPLE[name] = fp if fp else SIMPLE.get(target, PRIM.get(target, target))

    # Parsed before anything is emitted, so the inline arrays and unions are known.
    struct_list = source.structs()
    enum_list = source.enums()

    lines = []
    w = lines.append

    w("// GENERATED from ../ufbx-Beef/src/ufbx.bf by generate.py beside this project, which")
    w("// checks on its way out that every Beef declaration arrived (`generate.py --audit`")
    w("// re-runs that check and writes nothing). Do NOT edit by hand: fix the generator and")
    w("// run it again, so the next ufbx bump is one command rather than a hand patch.")
    w("//")
    w("// ufbx - a single file FBX loader.")
    w("//")
    w("// Source: https://github.com/ufbx/ufbx")
    w("// License: MIT (ufbx/LICENSE)")
    w("//")
    w("// ufbx_real IS DOUBLE, and that is the fact to know before reading anything else here.")
    w("// ufbx.h defaults UFBX_REAL_TYPE to double, and nothing in this dependency's build")
    w("// defines UFBX_REAL_IS_FLOAT, so every position, normal and matrix in this file is")
    w("// doubles. Taking it for float would halve the size of most structs in the file.")
    w("//")
    w("// A bare `bool` is ONE byte, so it maps to `byte`: C#'s bool is not blittable and")
    w("// marshals as a four byte Win32 BOOL, which would shift every field after one.")
    w("//")
    w("// The Beef's typealiases are substituted inline, because a C# `global using` is per")
    w("// assembly and a project referencing this one cannot see it:")
    w("//")
    for name in sorted(SIMPLE):
        w("//   %-16s %s" % (name, SIMPLE[name]))
    w("")
    w("using System.Runtime.CompilerServices;")
    w("using System.Runtime.InteropServices;")
    w("")
    w("namespace Ufbx;")
    w("")

    w("public static class UfbxConstants")
    w("{")
    first = True
    for cs_type, name, value, comment in source.constants():
        if not first:
            w("")
        first = False
        if comment:
            w("    /// %s" % comment)
        w("    public const %s %s = %s;" % (cs_type, name, value))
    w("}")
    w("")

    if INLINE_ARRAYS:
        w("// ---- inline arrays -----------------------------------------------------------------")
        w("//")
        w("// Beef's `T[N]` field is inline storage, and C#'s counterpart is an [InlineArray], one")
        w("// type per width. Same reasoning as the matrices in Core/Math, in the divergences.")
        w("")
        for element, count in sorted(INLINE_ARRAYS):
            cs = csharp_type(element)
            w("[InlineArray(%d)]" % count)
            if cs.endswith("*"):
                # C# will not take a pointer as an [InlineArray] element type, so an array
                # OF POINTERS is stored as pointer sized integers. Same bytes, same count;
                # a caller casts an element to the pointer it wants. The alternative was N
                # separate fields, which has the same layout but cannot be indexed.
                w("/// %d pointers to %s, as nint because C# will not make an inline array of"
                  % (count, element))
                w("/// a pointer type. Cast an element to %s to use it." % element)
                w("public struct %s" % inline_name(element, count))
                w("{")
                w("    private nint m_element0;")
            else:
                w("public struct %s" % inline_name(element, count))
                w("{")
                w("    private %s m_element0;" % cs)
            w("}")
            w("")

    w("// ---- enums -------------------------------------------------------------------------")
    w("")
    for name, base, members, doc in enum_list:
        for d in doc.strip().split("\n"):
            if d.strip():
                w(d.strip())
        w("public enum %s : %s" % (name, base))
        w("{")
        for member, value, comment in members:
            line = "    %s%s," % (member, " = %s" % value if value else "")
            if comment:
                line += "  // %s" % comment
            w(line)
        w("}")
        w("")

    w("// ---- the structs -------------------------------------------------------------------")
    w("")
    for name, members, doc in struct_list:
        unions = [payload for kind, payload in members if kind == "union"]
        for index, arms in enumerate(unions):
            if len(arms) < 2:
                continue
            w("/// The anonymous union inside `%s`. C# has no anonymous members, so it is" % name)
            w("/// named: in the Beef and in ufbx.h its arms are read straight off the outer")
            w("/// struct. Which arm is live is the FILE's business, not this binding's.")
            w("[StructLayout(LayoutKind.Explicit)]")
            w("public struct %sValue" % name)
            w("{")
            for i, (arm_type, arm_name, arm_comment) in enumerate(arms):
                if i:
                    w("")
                if arm_comment:
                    w("    /// %s" % arm_comment)
                w("    [FieldOffset(0)]")
                w("    public %s %s;" % (csharp_type(arm_type), ident(arm_name)))
            w("}")
            w("")

        for d in doc.strip().split("\n"):
            if d.strip():
                w(d.strip())
        w("[StructLayout(LayoutKind.Sequential)]")
        w("public unsafe struct %s" % name)
        w("{")
        emitted = False
        for kind, payload in members:
            if kind == "union":
                arms = payload
                if len(arms) < 2:
                    # A union with one arm IS that arm, so it is emitted directly.
                    if arms:
                        arm_type, arm_name, arm_comment = arms[0]
                        if emitted:
                            w("")
                        w("    /// The Beef's one-arm anonymous union, which is layout identical")
                        w("    /// to the arm itself.%s" %
                          (" " + arm_comment if arm_comment else ""))
                        w("    public %s %s;" % (csharp_type(arm_type), ident(arm_name)))
                        emitted = True
                    continue
                if emitted:
                    w("")
                w("    /// The anonymous union; see %sValue." % name)
                w("    public %sValue value;" % name)
                emitted = True
                continue

            field_type, field_name, field_comment = payload
            if field_comment:
                if emitted:
                    w("")
                w("    /// %s" % field_comment)
            w("    public %s %s;" % (csharp_type(field_type), ident(field_name)))
            emitted = True
        w("}")
        w("")

    w("// ---- the entry points --------------------------------------------------------------")
    w("")
    w("public static unsafe partial class UfbxNative")
    w("{")
    w('    private const string LibraryName = "ufbx";')
    for ret, name, params in source.functions():
        w("")
        args = ", ".join("%s %s" % (csharp_type(t), ident(p)) for t, p in params)
        w("    [LibraryImport(LibraryName)]")
        w("    public static partial %s %s(%s);" % (csharp_type(ret), name, args))

    w("")
    w("    // ---- the exported data ---------------------------------------------------------")
    w("    //")
    w("    // VALUES, not imports: the shipped ufbx.dll does not export these symbols (see")
    w("    // DATA in generate.py), so each is the initializer from ufbx/ufbx.c at the line")
    w("    // named. Properties rather than static fields, so there is no static")
    w("    // initialisation order to get wrong.")
    for data_name in sorted(DATA):
        kind, expr, where = DATA[data_name]
        w("")
        w("    /// %s" % where)
        w("    public static %s %s => %s;" % (kind, data_name, axes_expression(expr)))
    w("}")

    produced = "\n".join(lines) + "\n"
    if not audit:
        os.makedirs(out_dir, exist_ok=True)
        io.open(os.path.join(out_dir, "Ufbx.cs"), "w", encoding="utf-8",
                newline="\n").write(produced)

    beef = io.open(os.path.join(src_dir, "ufbx.bf"), encoding="utf-8").read()
    beef = beef.replace("\r\n", "\n")
    missing = []
    for pattern, kind in (
        (r"^[ \t]*\[CRepr\][ \t]*\n[ \t]*public struct\s+(\w+)", "struct"),
        (r"^[ \t]*public enum\s+(\w+)\s*:", "enum"),
        (r"^[ \t]*(?:\[[^\]]*\]\s*)?(?:public\s+)?typealias\s+(\w+)\s*=", "alias"),
        (r"^[ \t]*public const \w+ (\w+) =", "const"),
        (r"\[CLink\]\s*public static extern\s+[\w\.\*]+\s+(\w+)\s*\(", "function"),
        # DATA, which the pattern above cannot see: it requires a '(' and a data declaration
        # has none. This is how thirteen exported globals went missing once.
        (r'\[LinkName\("[^"]+"\)\]\s*public static extern\s+[\w\.\*]+\s+(\w+)\s*;',
         "data"),
    ):
        for found in re.findall(pattern, beef, re.M):
            if not re.search(r"\b%s\b" % re.escape(found), produced):
                missing.append("%s %s" % (kind, found))

    # The produced file split into struct blocks, by the lines this script wrote.
    produced_structs = {}
    current = None
    for line in produced.split(chr(10)):
        if line.startswith("public ") and " struct " in line:
            current = line.rsplit(" ", 1)[-1].strip()
            produced_structs[current] = []
        elif line == "}":
            current = None
        elif current is not None:
            produced_structs[current].append(line.strip())

    # Every struct's FIELDS, read out of the BEEF INDEPENDENTLY of the parse above.
    #
    # Two bugs taught this. ufbx_material_map shipped with only its union, because the body
    # pattern stopped at the brace closing an anonymous union block and cut off the six
    # fields after it, texture and has_value among them; a struct used by value inside
    # another (and that one sits in arrays of 20 and 56) mis-sizes everything around it.
    # Then a field audit driven by struct_list PASSED anyway, because the parse and the
    # emission both came from the same truncated read and agreed with each other.
    #
    # So this walks the .bf with a BRACE COUNTER, which cannot be fooled by indentation, and
    # compares what it finds to the produced text. A parser bug is then a failure here rather
    # than a pair of wrongs that cancel. It is the same lesson as joltc's audit reading one of
    # two source files: an audit has to read the source, not the thing it is auditing.
    # Counted and printed: a scan that silently examines nothing is the failure
    # mode of an audit, and the joltc copy of this did exactly that at first.
    audited_structs = 0
    audited_fields = 0
    lines = beef.split(chr(10))
    index = 0
    while index < len(lines):
        head = lines[index].strip()
        index += 1
        if not head.startswith("public struct "):
            continue
        struct_name = head[len("public struct "):].strip()
        if not struct_name or not struct_name.replace("_", "").isalnum():
            continue
        while index < len(lines) and "{" not in lines[index]:
            index += 1
        depth = 0
        found_fields = []
        while index < len(lines):
            line = lines[index]
            index += 1
            depth += line.count("{") - line.count("}")
            stripped = line.strip()
            if stripped.startswith("public ") and stripped.endswith(";") and "(" not in stripped:
                decl = stripped[len("public "):-1]
                parts = decl.split(None, 1)
                if len(parts) == 2:
                    for piece in parts[1].split(","):
                        piece = piece.strip().lstrip("@")
                        if piece and piece.replace("_", "").isalnum():
                            found_fields.append(piece)
            if depth <= 0:
                break
        if not found_fields:
            continue
        own = produced_structs.get(struct_name)
        if own is None:
            missing.append("struct body %s" % struct_name)
            continue
        # A union arm lands in the companion <Name>Value struct, so both are searched.
        declared = set()
        for group in (own, produced_structs.get(struct_name + "Value", [])):
            for line in group:
                if line.startswith("public ") and line.endswith(";"):
                    declared.add(line[:-1].rsplit(" ", 1)[-1])
        audited_structs += 1
        audited_fields += len(found_fields)
        for field_name in found_fields:
            if ident(field_name) not in declared:
                missing.append("field %s.%s" % (struct_name, field_name))

    if missing:
        print("MISSING from the generated binding (%d):" % len(missing))
        for item in missing[:40]:
            print("  " + item)
        raise SystemExit(1)

    print("audited, wrote nothing" if audit else "wrote Ufbx.cs")
    print("  constants %d, enums %d, structs %d, functions %d, aliases %d, data %d"
          % (len(source.constants()), len(enum_list), len(struct_list),
             len(source.functions()), len(SIMPLE), len(DATA)))
    print("  every Beef declaration is present, and the %d fields of %d structs"
          % (audited_fields, audited_structs))


if __name__ == "__main__":
    main()
