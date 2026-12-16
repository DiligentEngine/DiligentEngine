"""Transliterate the Beef joltc binding to C#.

Mechanical, because the Beef file is: 1,201 extern declarations, 96 opaque forward
declarations, 68 layout structs, 29 enums and 26 typealiases, with no inline arrays, no
unions and no nested structs. Every declaration is checked present afterwards by
verify_joltc.py, which is the point of doing it this way rather than by hand.

Run: python -I gen_joltc.py <beef-src-dir> <out-dir>
"""

import io
import os
import re
import sys

# Beef's primitive spelling to C#'s.
#
# `bool` is THE dangerous one. joltc.h uses BOTH `JPH_Bool` (a uint32_t typedef, four
# bytes) and a bare C++ `bool` (one byte), 207 times between them, and the Beef mirrors
# that because its own `bool` is one byte too. C#'s `bool` is not blittable and marshals
# as a four byte Win32 BOOL by default, so a bare `bool` becomes `byte` here: one byte,
# blittable, and it keeps every struct usable through a raw pointer.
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

# The plain typealiases, name to the C# type it stands for, filled by main() before any
# type is resolved. Module level because a function pointer's parameter list needs them too
# and callback_signature is reached through resolve().
SIMPLE = {}

# (element type, count) for every fixed-size array FIELD seen, filled while parsing.
INLINE_ARRAYS = {}

# Enum member to its integer value, filled by Source.enums(), which runs before the
# structs are parsed. Some array fields are sized by an enum member rather than a
# literal: `float[(int)JPH_SixDOFConstraintAxis._JPH_SixDOFConstraintAxis_Num]`. The
# bound is computed from the enum rather than written in by hand, so an upstream change
# to the enum moves the array with it.
ENUM_VALUES = {}


def enum_value(expression):
    """`(int)Enum._Member` or a literal to an integer, using the parsed enums."""
    expression = expression.strip()
    if expression.isdigit():
        return int(expression)
    m = re.match(r"^\(int\)\s*(\w+)\s*\.\s*(\w+)$", expression)
    if m and m.group(2) in ENUM_VALUES:
        return ENUM_VALUES[m.group(2)]
    raise SystemExit("cannot resolve array bound %r" % expression)

RESERVED = {
    "base", "object", "string", "event", "lock", "params", "ref", "out", "in", "is",
    "as", "new", "default", "fixed", "internal", "override", "readonly", "virtual",
    "class", "struct", "delegate", "operator", "checked", "unchecked", "this",
}


def csharp_type(beef):
    """One Beef type expression to C#. Keeps pointer depth; maps the leaf name."""
    beef = beef.strip()
    stars = ""
    while beef.endswith("*"):
        stars += "*"
        beef = beef[:-1].strip()
    return PRIM.get(beef, beef) + stars


def ident(name):
    return "@" + name if name in RESERVED else name


def join_continuations(text):
    """One declaration per line, by joining lines with unbalanced parentheses.

    The Beef file wraps long argument lists, in typealiases, struct fields and extern
    declarations alike. Joining on paren depth handles all three at once and leaves the
    braces alone, so the struct bodies still start and end on their own lines.
    """
    out = []
    depth = 0
    for line in text.split("\n"):
        if depth > 0 and out:
            out[-1] = out[-1].rstrip() + " " + line.strip()
        else:
            out.append(line)
        # Only THIS line's contribution: counting the accumulated text again would
        # double count the parens already seen and never return to depth nought.
        #
        # Comments go before the parens are counted: a doc comment saying
        # "the GetSupport() function" is balanced, but one with a stray bracket is not,
        # and an unbalanced count here swallows every declaration after it.
        code = line
        code = re.sub(r"/\*.*?\*/", "", code)
        code = re.sub(r"//.*$", "", code)
        depth += code.count("(") - code.count(")")
        if depth < 0:
            depth = 0
    return "\n".join(out)


class Source:
    def __init__(self, text):
        self.text = join_continuations(text.replace("\r\n", "\n"))

    def constants(self):
        """The leading `static { public const ... }` block."""
        out = []
        for m in re.finditer(
            r"^[ \t]*public const (\w+) (\w+) = \(([^;]+)\);(?:[ \t]*//(.*))?$",
            self.text, re.M,
        ):
            beef_type, name, value, comment = m.groups()
            value = value.strip()
            # Beef writes `~0U`; C# wants `~0u`, and an int32 const of 2048 is just 2048.
            value = re.sub(r"\bU\b", "u", value)
            value = value.replace("~0u", "~0u")
            out.append((csharp_type(beef_type), name, value,
                        (comment or "").strip()))
        return out

    def typealiases(self):
        out = []
        for m in re.finditer(r"^[ \t]*(?:\[[^\]]*\]\s*)?typealias\s+(\w+)\s*=\s*([^;]+);", self.text, re.M):
            out.append((m.group(1), m.group(2).strip()))
        return out

    def opaque(self):
        return re.findall(r"^[ \t]*\[CRepr\]\s*struct\s+(\w+)\s*;", self.text, re.M)

    def enums(self):
        """(name, [(member, value_or_None, trailing_comment)]), with the doc comment above."""
        out = []
        for m in re.finditer(
            r"((?:^[ \t]*///[^\n]*\n)*)^[ \t]*(?:\[AllowDuplicates\]\n)?enum\s+(\w+)\s*:\s*\w+\s*\n[ \t]*\{\n(.*?)^[ \t]*\}",
            self.text, re.M | re.S,
        ):
            doc, name, body = m.groups()
            members = []
            for line in body.split("\n"):
                line = line.strip()
                if not line or line.startswith("//"):
                    continue
                cm = re.match(r"^(\w+)\s*(?:=\s*([^,/]+?))?\s*,?\s*(?:///?(.*))?$", line)
                if cm:
                    members.append((cm.group(1),
                                    (cm.group(2) or "").strip() or None,
                                    (cm.group(3) or "").strip()))
            # Walk the members the way C does, so a member sized off another one
            # resolves: an explicit value sets the counter, a bare member follows on.
            counter = 0
            for member, value, _ in members:
                if value is not None:
                    resolved = value.strip()
                    if resolved.isdigit():
                        counter = int(resolved)
                    elif re.match(r"^0[xX][0-9a-fA-F]+$", resolved):
                        counter = int(resolved, 16)
                    else:
                        # `JPH_X_TranslationZ + 1`, which is the only shape used.
                        em = re.match(r"^(\w+)\s*\+\s*(\d+)$", resolved)
                        if em and em.group(1) in ENUM_VALUES:
                            counter = ENUM_VALUES[em.group(1)] + int(em.group(2))
                        else:
                            counter = None
                if counter is not None:
                    ENUM_VALUES[member] = counter
                    counter += 1
            out.append((name, members, doc))
        return out

    def structs(self):
        """(name, [(type, field, trailing_comment)], doc) for the ones with a body."""
        out = []
        for m in re.finditer(
            r"((?:^[ \t]*///[^\n]*\n)*)^([ \t]*)\[CRepr\]\s*struct\s+(\w+)\s*\n[ \t]*\{\n(.*?)^\2\}",
            self.text, re.M | re.S,
        ):
            # The closing brace is the STRUCT'S, matched at the indentation its [CRepr]
            # sits at. A bare indent-then-brace also matches the one closing an anonymous
            # union block, and every field after such a block is then cut off. joltc has
            # no union today, so nothing was lost here; ufbx did, and lost fifteen fields
            # across two structs before this was found.
            doc, _indent, name, body = m.groups()
            fields = []
            # A field can span lines, which the multi-argument function pointers in the
            # `*_Procs` tables do. Accumulate until the statement terminates.
            # Comments come off FIRST, then termination is tested, because a field whose
            # line ends in a /// comment does not end in a semicolon and would otherwise
            # swallow the field after it.
            logical = []
            pending = ""
            pending_comment = ""
            for line in body.split("\n"):
                piece = line.strip()
                if not piece or piece.startswith("//"):
                    continue

                # The C header's default, /* = JPH_ActiveEdgeMode_... */, is not part of
                # the type: C# has no field defaults here.
                piece = re.sub(r"/\*.*?\*/", " ", piece)

                comment = ""
                cut = piece.find("//")
                if cut >= 0:
                    comment = piece[cut:].lstrip("/").lstrip("<").strip()
                    piece = piece[:cut]
                piece = piece.strip()
                if comment:
                    pending_comment = comment
                if not piece:
                    continue

                pending = (pending + " " + piece).strip() if pending else piece
                if pending.endswith(";"):
                    logical.append((pending, pending_comment))
                    pending = ""
                    pending_comment = ""
            if pending:
                raise SystemExit("unterminated field in %s: %r" % (name, pending))

            for raw, raw_comment in logical:
                # "public" is optional: the Beef left some fields private, which reads
                # fine but means nothing can check them. They are public in the C#, as
                # cgltf's three were, because the layout is what matters here.
                #
                # A fixed-size array FIELD is inline storage and needs an [InlineArray]
                # type; a fixed-size array PARAMETER decays to a pointer, below.
                am = re.match(
                    r"^(?:public\s+)?([\w\.]+)\[([^\]]+)\]\s+@?(\w+)\s*;$",
                    raw)
                if am:
                    element = am.group(1)
                    count = enum_value(am.group(2))
                    field = am.group(3)
                    INLINE_ARRAYS[(element, count)] = True
                    fields.append(("Inline%sx%d" % (element, count), field, raw_comment))
                    continue
                # An inline function pointer field: the `*_Procs` tables are how a game
                # hands Jolt its own filters and listeners. Stored raw and converted at
                # emit time, where the alias map is in hand.
                pm = re.match(
                    r"^(?:public\s+)?(function\s+[\w\.\*]+\s*\(.*\))\s+@?(\w+)\s*;$",
                    raw)
                if pm:
                    fields.append((pm.group(1), pm.group(2), raw_comment))
                    continue
                fm = re.match(r"^(?:public\s+)?([\w\.]+\**)\s+@?(\w+)\s*;$", raw)
                if fm:
                    fields.append((fm.group(1), fm.group(2), raw_comment))
                else:
                    raise SystemExit("unparsed struct field in %s: %r" % (name, raw))
            out.append((name, fields, doc))
        return out

    def functions(self):
        """(ret, name, [(type, param)], doc). Continuation lines are joined first."""
        joined = re.sub(r"\n\s+", " ", self.text)
        out = []
        for m in re.finditer(
            r"\[CLink\]\s*public static extern\s+([\w\.]+\**)\s+(\w+)\s*\((.*?)\)\s*;",
            joined,
        ):
            ret, name, args = m.groups()
            params = []
            args = re.sub(r"/\*.*?\*/", " ", args)
            if args.strip() and args.strip() != "void":
                for part in split_args(args):
                    part = part.strip()
                    if not part:
                        continue
                    am = re.match(r"^([\w\.]+)\[(\d+)\]\s+@?(\w+)$", part)
                    if am:
                        # The header writes `float rotation[2]`, which decays to a
                        # pointer: the length lives in the documentation, not the type.
                        params.append((am.group(1) + "*", am.group(3)))
                        continue
                    pm = re.match(r"^([\w\.]+\**)\s+@?(\w+)$", part)
                    if not pm:
                        raise SystemExit("unparsed param in %s: %r" % (name, part))
                    params.append((pm.group(1), pm.group(2)))
            out.append((ret, name, params))
        return out


def split_args(text):
    """Split on commas that are not inside parentheses or angle brackets."""
    depth = 0
    current = ""
    for ch in text:
        if ch in "(<":
            depth += 1
        elif ch in ")>":
            depth -= 1
        if ch == "," and depth == 0:
            yield current
            current = ""
        else:
            current += ch
    yield current


def callback_signature(beef, aliases):
    """`function RET(T a, U b)` to a C# unmanaged function pointer type."""
    m = re.match(r"^function\s+([\w\.]+\**)\s*\((.*)\)$", beef.strip())
    if not m:
        return None
    ret, args = m.groups()
    parts = []
    for part in split_args(args):
        part = part.strip()
        if not part:
            continue
        pm = re.match(r"^([\w\.]+\**)\s+@?(\w+)$", part)
        if not pm:
            raise SystemExit("unparsed callback param: %r" % part)
        parts.append(resolve(pm.group(1), aliases, SIMPLE))
    parts.append(resolve(ret, aliases, SIMPLE))
    return "delegate* unmanaged[Cdecl]<%s>" % ", ".join(parts)


def resolve(beef, aliases, simple=None):
    """A type, resolving an alias to what it stands for.

    EVERY alias is substituted inline rather than declared as a C# `using` alias, because a
    `global using` is per assembly and is NOT visible to a project that references this one.
    The Beef's typealiases are transparent, so substituting them changes nothing about what
    the signatures mean, and it is the difference between a consumer being able to name these
    types and not. A plain alias keeps its pointer depth (`JPH_RVec3*` is `JPH_Vec3*`); a
    callback alias loses one star, for the reason below.

    A callback alias with a star loses it. In C these typedefs are FUNCTION types, so
    `JPH_JobFunction*` is one function pointer; Beef's `function` is already a pointer, so
    the Beef's star is one level of indirection too many. Same width either way, which is
    why it never showed up as a layout fault, but assigning it as the Beef declares hands
    Jolt the address of a slot holding the pointer, which it then calls as code.
    """
    if beef.strip().startswith("function"):
        return callback_signature(beef, aliases)
    bare = beef.rstrip("*")
    stars = beef[len(bare):]
    if bare in aliases:
        # A callback alias: the C typedef is a FUNCTION type, so one pointer is the
        # callable and the Beef's star was one level too many.
        return aliases[bare]
    if simple and bare in simple:
        return simple[bare] + stars
    return csharp_type(beef)


def double_precision_only(cpp_path):
    """The functions joltc.cpp defines only under JPH_DOUBLE_PRECISION.

    This build of Jolt leaves double precision off (its CMake option's default, which nothing
    here changes), so they are in no library: the Beef declares them anyway, and a declaration of a
    function no archive defines is harmless where the import is trimmed away and fails the link
    where it is not (a browser build that does not trim, the WebScene sample's Debug build, could
    not link). Read off the C source rather than listed, so a joltc bump keeps them in step.
    """
    names = set()
    depth = 0
    opened = None
    for line in io.open(cpp_path, encoding="utf-8"):
        stripped = line.strip()
        if stripped.startswith("#if"):
            depth += 1
            if opened is None and "JPH_DOUBLE_PRECISION" in stripped:
                opened = depth
        elif stripped.startswith("#endif"):
            if opened == depth:
                opened = None
            depth -= 1
        elif opened is not None:
            found = re.match(r"^[A-Za-z_][\w\s\*]*\b(JPH_\w+)\s*\(", line)
            if found:
                names.add(found.group(1))
    return names


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    audit = "--audit" in sys.argv
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    src_dir = args[0] if args else os.path.join(here, "..", "joltc-Beef", "src")
    out_dir = args[1] if len(args) > 1 else os.path.join(here, "src")
    # EVERY .bf in the source directory. joltc-Beef has two: JoltC.bf over joltc.h, and
    # JoltCShapeCooking.bf over the shape cooking seam joltc itself does not expose.
    # Reading only the first dropped eight jcb_* entry points and the jcb_blob handle.
    names = sorted(n for n in os.listdir(src_dir) if n.endswith(".bf"))
    if not names:
        raise SystemExit("no .bf files in " + src_dir)
    text = "\n".join(
        io.open(os.path.join(src_dir, n), encoding="utf-8").read() for n in names)
    source = Source(text)

    tas = source.typealiases()
    callbacks = {}
    simple = []
    simple_map = {}
    for name, value in tas:
        fp = callback_signature(value, callbacks)
        if fp:
            callbacks[name] = fp
        else:
            simple.append((name, value))
            # Chained aliases resolve through what is already known, so JPH_RVec3 ends up
            # as JPH_Vec3 rather than as a name no consumer can see.
            target = value.strip()
            simple_map[name] = simple_map.get(target, PRIM.get(target, target))
            SIMPLE[name] = simple_map[name]

    lines = []
    w = lines.append

    w("// GENERATED from every .bf in ../joltc-Beef/src by generate.py beside this project,")
    w("// which checks on its way out that every Beef declaration arrived (`generate.py --audit`")
    w("// re-runs that check and writes nothing). Do NOT edit by hand: fix the generator and")
    w("// run it again, so the next joltc bump is one command rather than a hand patch.")
    w("//")
    w("// joltc - the C API for Jolt Physics.")
    w("//")
    w("// Source: https://github.com/amerkoleci/joltc over https://github.com/jrouwe/JoltPhysics")
    w("// License: MIT (joltc/LICENSE)")
    w("//")
    w("// THE ONE MAPPING TO KNOW: joltc.h uses both `JPH_Bool`, a uint32_t typedef that is four")
    w("// bytes, and a bare C++ `bool`, which is one. The Beef mirrored that because its own")
    w("// `bool` is a byte. C#'s `bool` is not blittable and marshals as a four byte Win32 BOOL,")
    w("// so a bare `bool` is a `byte` here and `JPH_Bool` stays a `uint`. Getting those two the")
    w("// same width would shift every field after one in a struct.")
    w("")
    # The aliases are gone from the signatures, so what they stood for is recorded here:
    # a reader with joltc.h open will look for these names, and the audit counts them.
    w("// THE BEEF'S TYPEALIASES, substituted inline because a C# `global using` is per")
    w("// assembly and a project referencing this one cannot see it. They were transparent in")
    w("// the Beef too, so nothing about the signatures changed; only the names are gone:")
    w("//")
    for name, value in sorted(simple):
        w("//   %-24s %s" % (name, simple_map[name]))
    w("//")
    w("// and the callbacks, each one unmanaged function pointer:")
    w("//")
    for name in sorted(callbacks):
        w("//   %s" % name)
    w("")
    w("using System.Runtime.CompilerServices;")
    w("using System.Runtime.InteropServices;")
    w("")
    w("namespace JoltC;")
    w("")

    # ---- constants
    w("public static class JoltCConstants")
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

    # ---- opaque handles
    w("// ---- the opaque handles -------------------------------------------------------------")
    w("//")
    w("// Each is an empty struct used only through a pointer, exactly as the Beef's forward")
    w("// declarations were, so a shape cannot be passed where a body belongs.")
    w("")
    for name in source.opaque():
        w("/// Opaque.")
        w("public struct %s;" % name)
        w("")

    # ---- enums
    w("// ---- enums -------------------------------------------------------------------------")
    w("")
    for name, members, doc in source.enums():
        for d in doc.strip().split("\n"):
            if d.strip():
                w("/" + d.strip().lstrip("/").rjust(len(d.strip().lstrip("/")) + 2, "/")
                  if False else d.strip())
        w("public enum %s" % name)
        w("{")
        for member, value, comment in members:
            text_line = "    %s%s," % (member, " = %s" % value if value else "")
            if comment:
                text_line += "  // %s" % comment
            w(text_line)
        w("}")
        w("")

    # ---- layout structs. Parsed FIRST, so the inline arrays they need are known before
    # the wrapper types are emitted above them.
    struct_list = source.structs()

    if INLINE_ARRAYS:
        w("// ---- inline arrays -----------------------------------------------------------------")
        w("//")
        w("// Beef's `T[N]` FIELD is inline storage, and C#'s counterpart is an [InlineArray], one")
        w("// type per width. Same reasoning as the matrices in Core/Math, recorded in the")
        w("// divergences: the bytes stay contiguous and `field[i]` reads as the Beef wrote it.")
        w("//")
        w("// A `T[N]` PARAMETER is a different thing and is not here: in C it decays to a")
        w("// pointer, which is what the header writes and what those signatures take.")
        w("")
        for element, count in sorted(INLINE_ARRAYS):
            w("[InlineArray(%d)]" % count)
            w("public struct Inline%sx%d" % (element, count))
            w("{")
            w("    private %s m_element0;" % csharp_type(element))
            w("}")
            w("")

    w("// ---- the structs that carry a layout ------------------------------------------------")
    w("")
    for name, fields, doc in struct_list:
        for d in doc.strip().split("\n"):
            if d.strip():
                w(d.strip())
        w("[StructLayout(LayoutKind.Sequential)]")
        w("public unsafe struct %s" % name)
        w("{")
        for i, (beef_type, field, comment) in enumerate(fields):
            if comment:
                if i:
                    w("")
                w("    /// %s" % comment)
            w("    public %s %s;" % (resolve(beef_type, callbacks, simple_map), ident(field)))
        w("}")
        w("")

    # ---- functions
    w("// ---- the entry points --------------------------------------------------------------")
    w("")
    w("public static unsafe partial class JoltCNative")
    w("{")
    w('    private const string LibraryName = "joltc";')
    not_built = double_precision_only(os.path.join(here, "joltc", "src", "joltc.cpp"))
    for ret, name, params in source.functions():
        if name in not_built:
            continue
        w("")
        args = ", ".join("%s %s" % (resolve(t, callbacks, simple_map), ident(p)) for t, p in params)
        w("    [LibraryImport(LibraryName)]")
        decl = "    public static partial %s %s(%s);" % (
            resolve(ret, callbacks, simple_map), name, args)
        w(decl)
    w("}")

    if not audit:
        os.makedirs(out_dir, exist_ok=True)
        io.open(os.path.join(out_dir, "JoltC.cs"), "w", encoding="utf-8",
                newline="\n").write("\n".join(lines) + "\n")

    # NO alias file. A `global using` is per assembly and invisible to a project that
    # references this one, so every alias is substituted inline above instead. What they
    # stood for is recorded in the generated file's header, since the names are gone from
    # the signatures and a reader of joltc.h will look for them.
    g = ["// (no aliases: they are substituted inline, see the header of JoltC.cs)"]

    # Every declaration the Beef makes has to appear in what was just built. This is the
    # point of generating rather than typing: the check is mechanical too.
    # The SAME text the generator read, so the audit cannot miss a file the parse saw.
    beef = text.replace("\r\n", "\n")
    produced = "\n".join(lines) + "\n" + "\n".join(g)
    missing = []
    for pattern, kind in (
        (r"^[ \t]*\[CRepr\]\s*struct\s+(\w+)\s*;", "opaque"),
        (r"^[ \t]*\[CRepr\]\s*struct\s+(\w+)\s*$", "struct"),
        (r"^[ \t]*enum\s+(\w+)\s*:", "enum"),
        (r"^[ \t]*(?:\[[^\]]*\]\s*)?typealias\s+(\w+)\s*=", "alias"),
        (r"\[CLink\]\s*public static extern\s+[\w\.\*]+\s+(\w+)\s*\(", "function"),
    ):
        for found in re.findall(pattern, beef, re.M):
            if found in not_built:
                continue
            if not re.search(r"\b%s\b" % re.escape(found), produced):
                missing.append("%s %s" % (kind, found))

    # Every struct's FIELDS, read out of the BEEF INDEPENDENTLY of the parse above.
    #
    # Not driven by source.structs(): a field audit that shares the parse agrees with a
    # parser bug instead of catching it, which is what happened in the ufbx generator. A
    # brace counter cannot be fooled by indentation. Same lesson as this generator's own
    # first bug, where the audit read one of two source files and so reported the other's
    # entry points present.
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

    audited_structs = 0
    audited_fields = 0
    beef_lines = beef.split(chr(10))
    at = 0
    while at < len(beef_lines):
        head = beef_lines[at].strip()
        at += 1
        # joltc writes `[CRepr] struct Name` on ONE line; a forward declaration ends in a
        # semicolon and has no body. The first attempt at this scan looked for a line
        # starting with "struct" and so examined nothing at all, which is why the
        # counters below are printed: a silent zero is the failure mode of an audit.
        if head.startswith("[CRepr]"):
            head = head[len("[CRepr]"):].strip()
        if not head.startswith("struct ") or head.endswith(";") or "(" in head:
            continue
        struct_name = head[len("struct "):].strip()
        if not struct_name or not struct_name.replace("_", "").isalnum():
            continue
        while at < len(beef_lines) and "{" not in beef_lines[at]:
            at += 1
        depth = 0
        found = []
        while at < len(beef_lines):
            line = beef_lines[at]
            at += 1
            depth += line.count("{") - line.count("}")
            stripped = line.strip()
            if (stripped.startswith("public ") and stripped.endswith(";")
                    and "(" not in stripped):
                parts = stripped[len("public "):-1].split(None, 1)
                if len(parts) == 2:
                    for piece in parts[1].split(","):
                        piece = piece.strip().lstrip("@")
                        if piece and piece.replace("_", "").isalnum():
                            found.append(piece)
            if depth <= 0:
                break
        own = produced_structs.get(struct_name)
        if not found or own is None:
            continue
        declared = set()
        for line in own:
            if line.startswith("public ") and line.endswith(";"):
                declared.add(line[:-1].rsplit(" ", 1)[-1].lstrip("@"))
        audited_structs += 1
        audited_fields += len(found)
        for field_name in found:
            if field_name not in declared:
                missing.append("field %s.%s" % (struct_name, field_name))

    if missing:
        print("MISSING from the generated binding (%d):" % len(missing))
        for item in missing[:40]:
            print("  " + item)
        raise SystemExit(1)

    print("audited, wrote nothing" if audit else "wrote JoltC.cs")
    print("  constants %d, opaque %d, enums %d, structs %d, functions %d, aliases %d (%d callbacks)"
          % (len(source.constants()), len(source.opaque()), len(source.enums()),
             len(source.structs()), len(source.functions()), len(simple), len(callbacks)))
    print("  every Beef declaration is present, and the %d fields of %d structs"
          % (audited_fields, audited_structs))


def alias_target(value):
    mapped = PRIM.get(value.strip())
    if mapped:
        return {"sbyte": "System.SByte", "short": "System.Int16", "int": "System.Int32",
                "long": "System.Int64", "byte": "System.Byte", "ushort": "System.UInt16",
                "uint": "System.UInt32", "ulong": "System.UInt64",
                "float": "System.Single", "double": "System.Double"}.get(mapped, mapped)
    return "JoltC." + value.strip()


if __name__ == "__main__":
    main()
