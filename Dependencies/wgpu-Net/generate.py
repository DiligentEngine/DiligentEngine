#!/usr/bin/env python3
"""Generate the C# bindings from the vendored webgpu.h / wgpu.h.

  generate.py                       # ../wgpu-Beef/dist/include/webgpu -> src/
  generate.py <header> <out.cs>     # one header
  generate.py --audit               # check what is committed against wgpu-Beef

A retargeting of wgpu-Beef/generate.py: the PARSING is that generator's, unchanged,
and what differs is the right-hand column below. The headers stay the source of
truth and are read from the Beef dependency's dist, which is the one copy of
wgpu-native in the repository, as SDL3-Net reads SDL3-Beef's.

What each C construct becomes:

  #define WGPU_X (v)                     -> public const uint WGPU_X = v;   (in WgpuConstants)
  typedef struct WGPUXImpl* WGPUX        -> public struct WGPUX; used as WGPUX*
  typedef enum WGPUX {..} WGPUX          -> public enum WGPUX : int {..}
  typedef WGPUFlags WGPUX                -> [Flags] public enum WGPUX : ulong {..}
  static const WGPUX WGPUX_Y = v         -> a member of that enum
  typedef struct WGPUX {..} WGPUX        -> [StructLayout(Sequential)] public unsafe struct WGPUX
  typedef R (*WGPUProcX)(a)              -> delegate* unmanaged[Cdecl]<a, R>, inlined at use
  WGPU_EXPORT R wgpuX(a)                 -> [LibraryImport] public static partial R wgpuX(a);

THE ONE HAZARD, and it is the same one Vulkan-Net carries. A struct's WGPU_X_INIT macro
comes across as FIELD INITIALISERS, and several fields default to a sentinel rather than
to zero: a colour attachment's depthSlice to UNDEFINED, a colour target's writeMask to
All, a sampler's maxAnisotropy to 1. A zeroed one is a different, usually invalid,
request. Beef ran a struct's field initialisers however the struct was obtained, so
`.()` could not go wrong. C# does NOT:

  WGPURenderPassColorAttachment good = new();      // depthSlice is UNDEFINED
  WGPURenderPassColorAttachment bad = default;     // depthSlice is 0, and wgpu rejects it

So every struct carrying a default gets an EXPLICIT parameterless constructor, which C#
requires before field initialisers are even legal, and `new` runs it while `default`
skips it. A caller says `new`, never `default`, and wgpu-Net.Tests sweeps the whole
binding to hold that down.

Five things differ from the Beef beyond spelling, each recorded in PROVENANCE.md:
an opaque handle is an empty struct reached through a pointer rather than a void*
typealias; a flag set is an enum rather than a typealias and loose constants; a
function-pointer typedef is inlined, C# having no name for one; `char` is `byte`,
because C# `char` is two bytes; and the entry points are [LibraryImport] rather than
[CLink].
"""
import os
import re
import sys

# The C spellings that carry no meaning across.
NOISE = [
    "WGPU_OBJECT_ATTRIBUTE", "WGPU_ENUM_ATTRIBUTE", "WGPU_STRUCTURE_ATTRIBUTE",
    "WGPU_FUNCTION_ATTRIBUTE", "WGPU_NULLABLE",
]

PRIMITIVES = {
    "uint8_t": "byte", "uint16_t": "ushort", "uint32_t": "uint", "uint64_t": "ulong",
    "int8_t": "sbyte", "int16_t": "short", "int32_t": "int", "int64_t": "long",
    "size_t": "nuint", "float": "float", "double": "double", "void": "void",
    # C# `char` is TWO bytes, so a C char is a byte here. Beef's char8 was one.
    "char": "byte", "int": "int", "unsigned": "uint", "bool": "byte",
    # The header's own scalar typedefs. C# cannot alias a scalar, so they are resolved
    # at generation time rather than emitted; WGPUFlags is only ever a flag enum's
    # underlying type, and WGPUBool is a uint32 the API never spells as bool.
    "WGPUFlags": "ulong", "WGPUBool": "uint",
}

# A nested struct default, carrying the type its INIT macro builds. It becomes
# `new <that type>()` in fields(), and is PRUNED where that type has no non-zero default
# of its own: the initialiser would change nothing, and an initialiser that changes
# nothing forces a constructor that does nothing, which makes "this struct has a default"
# untrue of it. Beef emitted `.()` unconditionally, which was equally harmless and
# equally uninformative.
NESTED = "\x00nested\x00"

# C# keywords a C parameter or field may be called.
KEYWORDS = {
    "base", "object", "string", "event", "ref", "out", "in", "params", "this", "class",
    "struct", "interface", "default", "operator", "lock", "fixed", "internal", "new",
}


def strip_noise(text):
    for token in NOISE:
        text = text.replace(token, " ")
    return text


def escape(name):
    return "@" + name if name in KEYWORDS else name


def map_type(c_type, tables=None):
    """One C declarator's type to its C# spelling.

    `tables` is the generator, which knows the opaque handles (a C handle is ALREADY a
    pointer, so the empty struct standing for it takes a star) and the function-pointer
    typedefs (which C# cannot name, so they are inlined).
    """
    t = strip_noise(c_type)
    stars = t.count("*")
    t = t.replace("*", " ")
    # `const` carries nothing in C# here, and neither does `struct`/`enum`.
    words = [w for w in t.split() if w not in ("const", "struct", "enum", "volatile")]
    if not words:
        return "void" + "*" * stars
    base = words[-1] if len(words) > 1 and words[0] in ("unsigned", "signed") else words[0]
    if len(words) == 2 and words[0] == "unsigned":
        base = {"char": "byte", "short": "ushort", "int": "uint", "long": "ulong"}.get(
            words[1], "uint")
        return base + "*" * stars
    if tables is not None:
        if base in tables.fnptr_types:
            # C# has no name for a function-pointer type, so the type itself goes in. A
            # pointer TO one is just the one: both are a code address.
            return tables.function_pointer(base)
        if base in tables.handle_types:
            # `typedef struct WGPUDeviceImpl* WGPUDevice` means WGPUDevice is a pointer
            # already, and the empty struct standing for it is what is pointed AT.
            return base + "*" * (stars + 1)
        if base in tables.scalar_aliases:
            return tables.scalar_aliases[base] + "*" * stars
    base = PRIMITIVES.get(base, base)
    return base + "*" * stars


def split_params(param_text, tables=None, types_only=False):
    """C parameter list to C#, respecting nesting so a function pointer survives."""
    param_text = strip_noise(param_text).strip()
    if not param_text or param_text == "void":
        return ""

    parts, depth, current = [], 0, ""
    for ch in param_text:
        if ch in "([":
            depth += 1
        elif ch in ")]":
            depth -= 1
        if ch == "," and depth == 0:
            parts.append(current)
            current = ""
            continue
        current += ch
    parts.append(current)

    out = []
    for part in parts:
        part = part.strip()
        if not part:
            continue
        # An inline function-pointer parameter: R (*name)(args).
        fn = re.match(r"^(.*?)\(\s*\*\s*(\w*)\s*\)\s*\((.*)\)$", part, re.S)
        if fn:
            ret = map_type(fn.group(1), tables)
            inner = split_params(fn.group(3), tables, types_only=True)
            pointer = "delegate* unmanaged[Cdecl]<%s>" % (
                (inner + ", " if inner else "") + ret)
            out.append(pointer if types_only
                       else "%s %s" % (pointer, escape(fn.group(2) or "fn")))
            continue
        # An array parameter decays to a pointer.
        arr = re.match(r"^(.*?)(\w+)\s*\[\s*\d*\s*\]$", part, re.S)
        if arr:
            mapped = map_type(arr.group(1), tables) + "*"
            out.append(mapped if types_only else "%s %s" % (mapped, escape(arr.group(2))))
            continue
        tokens = part.split()
        if len(tokens) == 1:
            out.append(map_type(part, tables))
            continue
        name = tokens[-1].lstrip("*")
        c_type = part[: part.rfind(tokens[-1])] + "*" * tokens[-1].count("*")
        mapped = map_type(c_type, tables)
        out.append(mapped if types_only else "%s %s" % (mapped, escape(name)))
    return ", ".join(out)


def take_docs(lines, index):
    """The /** */ block immediately above `index`, verbatim, and where it began."""
    end = index - 1
    while end >= 0 and not lines[end].strip():
        end -= 1
    if end < 0 or not lines[end].strip().endswith("*/"):
        return [], index
    start = end
    while start >= 0 and not lines[start].strip().startswith("/**"):
        start -= 1
        if start >= 0 and lines[start].strip().endswith("*/") and start != end:
            return [], index
    if start < 0:
        return [], index
    return lines[start:end + 1], start


class Generator:
    def __init__(self, text, prelude=""):
        """`text` is the header to emit; `prelude` is what it #includes.

        wgpu.h includes webgpu.h and uses its handles, its enums and its callbacks, so the
        TABLES have to see both while only wgpu.h's own declarations are emitted. Reading
        wgpu.h alone left WGPUInstance unknown, and an unknown name maps to itself: every
        entry point taking one took the empty struct BY VALUE rather than its address, one
        byte where a pointer belongs. It compiled, because the empty struct is a real type.
        """
        # Stripped ONCE, up front: the trailing attribute macros sit between a
        # type's closing brace and its name, so every declaration regex below
        # would otherwise have to spell them out.
        self.text = strip_noise(text)
        self.lines = self.text.split("\n")
        # What the tables are read from: this header and everything it includes.
        self.scope = strip_noise(prelude) + "\n" + self.text if prelude else self.text
        self.out = []
        # The flag TYPES this header declares, which are what it emits enums for.
        self.flag_types = set(re.findall(
            r"^typedef\s+WGPUFlags\s+(\w+)\s*;", self.text, re.M))

        # This header's own scalar typedefs, resolved at generation time: C# cannot alias
        # a scalar, so WGPUSubmissionIndex has to become the ulong it is rather than a
        # name nothing declares.
        self.scalar_aliases = {
            name: PRIMITIVES[c_type] for c_type, name in re.findall(
                r"^typedef\s+(uint\d+_t|int\d+_t|float|double)\s+(\w+)\s*;", self.scope, re.M)}

        # The opaque handles, which map_type turns into a pointer to an empty struct.
        self.handle_types = set(re.findall(
            r"^typedef\s+struct\s+\w+Impl\s*\*\s*(\w+)\s*;", self.scope, re.M))

        # The function-pointer typedefs, by name, since C# cannot name one and they are
        # inlined wherever they are used.
        self.fnptr_types = {}
        for m in re.finditer(r"^typedef\s+([^;()]*?)\(\s*\*(\w+)\s*\)\s*\(([^;]*?)\)\s*;",
                             self.scope, re.M | re.S):
            self.fnptr_types[m.group(2)] = (m.group(1), m.group(3))

        # Which enum each member belongs to, so an INIT default naming one can be
        # spelled the way C# needs it: the member alone does not resolve.
        self.enum_of_member = {}
        for m in re.finditer(r"^typedef\s+enum\s+(\w+)\s*\{(.*?)\}\s*\1\s*;",
                             self.scope, re.M | re.S):
            for line in m.group(2).split("\n"):
                e = re.match(r"\s*(\w+)\s*=\s*([^,]+)", line)
                if e:
                    self.enum_of_member[e.group(1)] = (m.group(1), e.group(2).strip())

        # Flag constants live in `static const WGPUFlagsType NAME = value;` lines. Each
        # becomes a member of that flag type's enum, so the owning type is wanted too.
        self.flag_value = {}
        self.flag_of_const = {}
        for owner, const, value in re.findall(
                r"^static\s+const\s+(WGPU\w+)\s+(\w+)\s*=\s*([^;]+);", self.scope, re.M):
            self.flag_value[const] = value.strip()
            self.flag_of_const[const] = owner

        self.struct_defaults = self.init_defaults()

    def function_pointer(self, name):
        """One function-pointer typedef as a C# function-pointer type."""
        ret_text, param_text = self.fnptr_types[name]
        ret = map_type(ret_text, self)
        params = split_params(param_text, self, types_only=True)
        return "delegate* unmanaged[Cdecl]<%s>" % ((params + ", " if params else "") + ret)

    def init_defaults(self):
        """The WGPU_*_INIT macros, as per-struct field defaults.

        The C header carries a designated-initialiser macro per struct, and a caller is
        MEANT to start from it: several fields default to a sentinel rather than to zero
        (depthSlice to UNDEFINED, a colour target's writeMask to All, maxAnisotropy to 1).
        A zero-initialised struct silently means something else: a depth slice of 0 on a
        2D view is a validation error, a write mask of 0 writes nothing. So the defaults
        come across as FIELD INITIALISERS, which the struct's explicit parameterless
        constructor then applies for `new`.

        `default` does NOT run them, which is the hazard the module docstring opens with.
        """
        # Which struct each INIT macro builds, so a nested default can name its type.
        self.init_macro_type = {}
        for m in re.finditer(
                r"#define\s+(WGPU_\w+_INIT)\s+_wgpu_MAKE_INIT_STRUCT\(\s*(\w+)\s*,",
                self.scope):
            self.init_macro_type[m.group(1)] = m.group(2)

        table = {}
        for m in re.finditer(
                r"#define\s+WGPU_\w+_INIT\s+_wgpu_MAKE_INIT_STRUCT\(\s*(\w+)\s*,\s*\{(.*?)\n\}\)",
                self.text, re.S):
            typ, body = m.group(1), m.group(2)
            fields = {}
            for line in body.split("\n"):
                f = re.search(r"/\*\.(\w+)=\*/\s*(.+?)\s*_wgpu_COMMA", line)
                if not f:
                    continue
                raw = f.group(2).strip()
                value = self.default_value(raw)
                if value is None:
                    continue
                if value == NESTED:
                    # Remember what it nests, for the prune below.
                    fields[f.group(1)] = (NESTED, self.init_macro_type.get(raw))
                else:
                    fields[f.group(1)] = value
            if fields:
                table[typ] = fields
        return self.prune(table)

    def prune(self, table):
        """Drop a nested default whose own type defaults to nothing.

        Run to a FIXED POINT, because a nested default can be dead only because the type
        it names became empty for the same reason: WGPUBlendState nests two
        WGPUBlendComponents, each of which nests nothing non-zero.
        """
        while True:
            alive = {typ for typ, fields in table.items() if fields}
            changed = False
            for typ in list(table):
                kept = {}
                for name, value in table[typ].items():
                    if isinstance(value, tuple):
                        target = value[1]
                        # Keep it only where the nested type really carries something.
                        if target is None or target not in alive:
                            changed = True
                            continue
                    kept[name] = value
                if len(kept) != len(table[typ]):
                    table[typ] = kept
            table = {typ: fields for typ, fields in table.items() if fields}
            if not changed:
                return table

    def default_value(self, value):
        """One INIT field's C value as C#, or None where it is already zero.

        Zero needs nothing: C# zero-initialises a struct's storage, and emitting it would
        only add noise and force a constructor for no reason.
        """
        if value in ("NULL", "0", "0.", "0.f", "0.0f", "false", "WGPU_FALSE"):
            return None
        # _wgpu_STRUCT_ZERO_INIT / _wgpu_ENUM_ZERO_INIT mean LITERAL ZERO, and the header
        # uses them deliberately where the nested struct's own defaults would be wrong: a
        # bind group layout entry zeroes all four binding kinds, so each reads as
        # BindingNotUsed rather than the Undefined its own INIT would give. They end in
        # _INIT, so they have to be caught before the nested rule below.
        if value.startswith("_wgpu_ENUM_ZERO_INIT") or value.startswith("_wgpu_STRUCT_ZERO_INIT"):
            return None
        if value.endswith("_INIT"):
            # A NESTED struct, spelled out rather than left implicit: C# zero fills a
            # struct field that carries no initialiser of its own instead of running that
            # struct's constructor. Without this a nested default is silently lost, which
            # is how a pipeline descriptor ends up with multisample.count 0 and will not
            # build. The field's own type finishes the spelling, in fields().
            return NESTED

        member = self.enum_of_member.get(value)
        if member:
            enum, literal = member
            if self.is_zero(literal):
                return None
            # A member spelled bare does not resolve in C#; qualify it.
            return "%s.%s" % (enum, value)

        if value in self.flag_value:
            if self.is_zero(self.flag_value[value]):
                return None
            # A flag constant is a member of its flag type's enum here.
            return "%s.%s" % (self.flag_of_const[value], value)

        if re.match(r"^WGPU_[A-Z0-9_]+$", value):
            return value  # a sentinel constant, emitted by defines()

        if self.is_zero(value):
            return None
        if re.match(r"^-?(?:0x[0-9A-Fa-f]+|\d+)$", value):
            return value
        # A C float literal: 32.f and 0.5 are both legal there, neither is in C#.
        f = re.match(r"^(-?\d*)\.(\d*)f?$", value)
        if f:
            return "%s.%sf" % (f.group(1) or "0", f.group(2) or "0")
        return None

    @staticmethod
    def is_zero(literal):
        try:
            return int(literal.strip().rstrip("uUlL"), 0) == 0
        except ValueError:
            return False

    def emit(self, s=""):
        self.out.append(s)

    def emit_docs(self, docs, indent=""):
        for line in docs:
            self.emit((indent + line.strip()) if indent else line.rstrip())

    # ---- the constructs ------------------------------------------------------------

    def scalar_typedefs(self):
        """Nothing: C# cannot alias a scalar, so these are resolved in PRIMITIVES."""
        if not self.scalar_aliases:
            return
        self.emit("// The header's scalar typedefs are resolved at generation time, C# having")
        self.emit("// no way to alias a scalar: %s." % ", ".join(
            "%s is %s" % (name, mapped)
            for name, mapped in sorted(self.scalar_aliases.items())))
        self.emit()

    def handles(self):
        """Opaque object handles.

        An empty struct reached through a pointer, as joltc-Net's are, rather than the
        Beef's `typealias WGPUX = void*`: there every handle was interchangeable with
        every other and with any other pointer, where these cannot be confused.
        """
        if not self.handle_types:
            return
        self.emit("// ---- the opaque handles --------------------------------------------")
        self.emit("//")
        self.emit("// Each is an empty struct used only through a pointer. The C declares")
        self.emit("// `typedef struct WGPUXImpl* WGPUX`, so WGPUX is already the pointer and")
        self.emit("// WGPUX* here is that same address; the Beef made each a void* typealias,")
        self.emit("// which let any handle stand for any other.")
        self.emit()
        for m in re.finditer(r"^typedef\s+struct\s+(\w+Impl)\s*\*\s*(\w+)\s*;", self.text, re.M):
            self.emit("/// Opaque. The C is `struct %s*`." % m.group(1))
            self.emit("public struct %s;" % m.group(2))
            self.emit()

    def defines(self):
        """#define constants, which are the sentinel values."""
        self.emit("/// The header's #define constants, which are its sentinel values.")
        self.emit("public static class WgpuConstants")
        self.emit("{")
        first = True
        for m in re.finditer(r"^#define\s+(WGPU_[A-Z0-9_]+)\s+(.+?)\s*$", self.text, re.M):
            name, value = m.group(1), m.group(2).strip()
            if not value or "MAKE_INIT" in value or value.startswith("_wgpu"):
                continue
            # An include guard is a #define with no value, or one whose "value" is
            # the next directive; neither is a constant.
            if value.startswith("#") or name.endswith("_H_") or name.endswith("_H"):
                continue
            # The C spellings, each of which also decides the constant's C# type.
            kind = "uint"
            if "SIZE_MAX" in value:
                kind = "nuint"
            elif "UINT64" in value or "ULL" in value:
                kind = "ulong"
            elif "NAN" in value or "FLT_" in value:
                kind = "float"
            value = re.sub(r"UINT(?:8|16|32|64)_C\s*\(([^)]*)\)", r"\1", value)
            value = (value.replace("UINT64_MAX", "ulong.MaxValue")
                          .replace("UINT32_MAX", "uint.MaxValue")
                          .replace("UINT16_MAX", "ushort.MaxValue")
                          .replace("SIZE_MAX", "nuint.MaxValue")
                          .replace("NAN", "float.NaN")
                          .rstrip("ULul"))
            value = value.strip()
            while value.startswith("(") and value.endswith(")"):
                value = value[1:-1].strip()
            if not first:
                self.emit()
            first = False
            docs, _ = take_docs(self.lines, self.text[: m.start()].count("\n"))
            self.emit_docs(docs, "    ")
            # nuint.MaxValue and float.NaN are not compile-time constants in C#, so those
            # two are static readonly. Everything else is a const, as the Beef had.
            if kind in ("nuint", "float") and ("MaxValue" in value or "NaN" in value):
                self.emit("    public static readonly %s %s = %s;" % (kind, name, value))
            else:
                self.emit("    public const %s %s = %s;" % (kind, name, value))
        self.emit("}")
        self.emit()

    def enums(self):
        for m in re.finditer(r"^typedef\s+enum\s+(\w+)\s*\{(.*?)\}\s*\1\s*;",
                             self.text, re.M | re.S):
            name, body = m.group(1), m.group(2)
            docs, _ = take_docs(self.lines, self.text[: m.start()].count("\n"))
            self.emit_docs(docs)
            self.emit("public enum %s : int" % name)
            self.emit("{")
            for line in body.split("\n"):
                e = re.match(r"\s*(\w+)\s*=\s*([^,]+)(,?)\s*$", line)
                if e:
                    self.emit("    %s = %s," % (e.group(1), e.group(2).strip()))
            self.emit("}")
            self.emit()

    def flags(self):
        """A flag set, as an enum rather than the Beef's typealias and loose constants.

        Beef had `typealias WGPUBufferUsage = WGPUFlags` with the values as free consts,
        so a field of that type was a bare uint64 and any constant fitted any field. An
        enum over the same ulong is the same 8 bytes and the same names, and the compiler
        knows which constants belong to it.
        """
        for name in sorted(self.flag_types):
            consts = re.findall(
                r"^static\s+const\s+%s\s+(\w+)\s*=\s*([^;]+);" % name, self.text, re.M)
            self.emit("[Flags]")
            self.emit("public enum %s : ulong" % name)
            self.emit("{")
            for cname, value in consts:
                self.emit("    %s = %s," % (cname, value.strip().rstrip("ULul")))
            self.emit("}")
            self.emit()

    def callbacks_and_procs(self):
        """Nothing is emitted: C# has no name for a function-pointer type.

        Each is inlined where it is used, by map_type, which is what Vulkan-Net does for
        a command rather than carrying a marshalled delegate.
        """
        # This header's OWN, not the included header's: the tables hold both so that a
        # type resolves, but the note describes the file it is written into.
        mine = re.findall(r"^typedef\s+[^;()]*?\(\s*\*(\w+)\s*\)\s*\(", self.text, re.M)
        if not mine:
            return
        self.emit("// The header's %d function-pointer typedefs (its callbacks and its proc"
                  % len(mine))
        self.emit("// table) are INLINED where they are used, as")
        self.emit("// `delegate* unmanaged[Cdecl]<..>`: C# has no name for a function-pointer")
        self.emit("// type, and a marshalled delegate would add a stub per call and would not")
        self.emit("// survive NativeAOT the way a raw address does.")
        self.emit()

    def structs(self):
        for m in re.finditer(r"^typedef\s+struct\s+(\w+)\s*\{(.*?)\n\}\s*\1\s*;",
                             self.text, re.M | re.S):
            name, body = m.group(1), m.group(2)
            docs, _ = take_docs(self.lines, self.text[: m.start()].count("\n"))
            self.emit_docs(docs)
            fields = self.fields(body, self.struct_defaults.get(name, {}))
            defaulted = any(" = " in field for field in fields)
            self.emit("[StructLayout(LayoutKind.Sequential)]")
            self.emit("public unsafe struct %s" % name)
            self.emit("{")
            if defaulted:
                # C# REQUIRES this before a struct's field initialisers are legal, and it
                # is what `new` runs and `default` skips. See the module docstring.
                self.emit("    /// Runs the field initialisers below, which are this")
                self.emit("    /// structure's INIT macro. `default` does NOT run them.")
                self.emit("    public %s()" % name)
                self.emit("    {")
                self.emit("    }")
                self.emit()
            for field in fields:
                self.emit("    " + field)
            self.emit("}")
            self.emit()

    def fields(self, body, defaults=None):
        out, pending = [], []
        defaults = defaults or {}
        lines = body.split("\n")
        i = -1
        while i + 1 < len(lines):
            i += 1
            raw = lines[i]
            line = raw.strip()
            if not line:
                continue
            # A nested anonymous union or struct: `union {` .. `} name;`. Beef spelled it
            # as an attribute on an inline anonymous struct; C# has no anonymous struct
            # TYPE, so the type is named after the field and laid out explicitly. One
            # appears in these headers, WGPUNativeDisplayHandle's `data`.
            if line in ("union", "struct", "union {", "struct {"):
                kind = line.split()[0]
                depth, j, inner = 0, i, []
                while j < len(lines):
                    depth += lines[j].count("{") - lines[j].count("}")
                    if lines[j].strip().startswith("}") and depth <= 0:
                        break
                    if j > i and "{" not in lines[j]:
                        inner.append(lines[j])
                    j += 1
                tail = re.match(r"^\}\s*(\w+)\s*;", lines[j].strip()) if j < len(lines) else None
                fname = tail.group(1) if tail else "value"
                type_name = fname[:1].upper() + fname[1:] + (
                    "Union" if kind == "union" else "Struct")
                out.extend(pending)
                pending = []
                members = self.fields("\n".join(inner), defaults)
                out.append("/// The C declares this as an anonymous `%s { .. } %s`. C#"
                           % (kind, fname))
                out.append("/// has no anonymous struct type, so it is named after the")
                if kind == "union":
                    out.append("/// field and every member sits at offset 0, which is what")
                    out.append("/// Beef's [Union] attribute said.")
                    out.append("[StructLayout(LayoutKind.Explicit)]")
                else:
                    out.append("/// field.")
                    out.append("[StructLayout(LayoutKind.Sequential)]")
                out.append("public unsafe struct %s" % type_name)
                out.append("{")
                for member in members:
                    if kind == "union" and member.startswith("public "):
                        out.append("    [FieldOffset(0)]")
                    out.append("    " + member)
                out.append("}")
                out.append("")
                out.append("public %s %s;" % (type_name, escape(fname)))
                i = j
                continue
            if line.startswith("/*") or line.startswith("*") or line.endswith("*/"):
                pending.append("    " + line if not raw.startswith("    ") else raw.rstrip())
                continue
            if not line.endswith(";"):
                continue
            decl = strip_noise(line[:-1]).strip()
            fn = re.match(r"^(.*?)\(\s*\*\s*(\w+)\s*\)\s*\((.*)\)$", decl, re.S)
            if fn:
                out.extend(pending)
                pending = []
                inner = split_params(fn.group(3), self, types_only=True)
                out.append("public delegate* unmanaged[Cdecl]<%s> %s;" % (
                    (inner + ", " if inner else "") + map_type(fn.group(1), self),
                    escape(fn.group(2))))
                continue
            arr = re.match(r"^(.*?)(\w+)\s*\[\s*(\d+)\s*\]$", decl, re.S)
            if arr:
                raise SystemExit(
                    "a fixed array field (%s[%s]) appeared in the headers: the C# emitter "
                    "needs the [InlineArray] form adding before this can be generated"
                    % (arr.group(2), arr.group(3)))
            tokens = decl.split()
            if len(tokens) < 2:
                pending = []
                continue
            fname = tokens[-1].lstrip("*")
            c_type = decl[: decl.rfind(tokens[-1])] + "*" * tokens[-1].count("*")
            out.extend(pending)
            pending = []
            mapped = map_type(c_type, self)
            default = defaults.get(fname)
            if isinstance(default, tuple):
                # A nested default that survived the prune: `new <the INIT macro's type>()`,
                # which runs that type's own initialisers where a bare field would be zero
                # filled.
                default = "new %s()" % (default[1] or mapped)
            out.append("public %s %s%s;" % (mapped, escape(fname),
                                            (" = " + default) if default else ""))
        return out

    def functions(self, with_library_name=True):
        found = [m for m in re.finditer(
            r"(?:^|\n)[ \t]*(?!typedef)([A-Za-z_][\w \t*]*?)[ \t]*(wgpu\w+)[ \t]*\((.*?)\)[ \t]*;",
            strip_noise(self.text).replace("WGPU_EXPORT", " "), re.S)
            if "(*" not in m.group(1)]
        if not found:
            return
        self.emit("// ---- the entry points ----------------------------------------------")
        self.emit()
        self.emit("public static unsafe partial class WgpuNative")
        self.emit("{")
        if with_library_name:
            self.emit("    /// wgpu_native.dll on Windows, libwgpu_native.so on Linux:")
            self.emit("    /// one name, which the runtime decorates per platform.")
            self.emit("    /// Declared once: this class is partial across both files.")
            self.emit('    internal const string LibraryName = "wgpu_native";')
        for m in found:
            ret = map_type(m.group(1), self)
            name, params = m.group(2), split_params(m.group(3), self)
            docs, _ = take_docs(self.lines, self.text[: m.start()].count("\n"))
            self.emit()
            self.emit_docs(docs, "    ")
            self.emit("    [LibraryImport(LibraryName)]")
            self.emit("    public static partial %s %s(%s);" % (ret, name, params))
        self.emit("}")

    def run(self, header_name, with_constants):
        self.emit("// GENERATED by generate.py from the vendored %s. Do not edit by hand:"
                  % header_name)
        self.emit("// a wgpu-native bump is a re-run, and a hand edit is lost by the next one.")
        self.emit()
        self.emit("using System;")
        self.emit("using System.Runtime.InteropServices;")
        self.emit()
        self.emit("// So a field initialiser can name a sentinel the way the header does.")
        self.emit("using static Wgpu.WgpuConstants;")
        self.emit()
        self.emit("namespace Wgpu;")
        self.emit()
        self.scalar_typedefs()
        self.handles()
        if with_constants:
            self.defines()
        self.enums()
        self.flags()
        self.callbacks_and_procs()
        self.structs()
        self.functions(with_constants)
        return "\n".join(self.out) + "\n"


HERE = os.path.dirname(os.path.abspath(__file__))

# One copy of wgpu-native in the repository, as SDL3-Net reads SDL3-Beef's dist.
INCLUDE = os.path.join(HERE, "..", "wgpu-Beef", "dist", "include", "webgpu")

# webgpu.h is the standard W3C header; wgpu.h is wgpu-native's own extension header,
# none of which exists in a browser. The constants are webgpu.h's, and wgpu.h includes
# it, so only the first emits them.
HEADERS = [("webgpu.h", "webgpu.cs", True), ("wgpu.h", "wgpu.cs", False)]


# ---- the audit ---------------------------------------------------------------------
#
# wgpu-Beef/src is a binding of these same headers by the generator this one was
# retargeted from, so it is an oracle for the SET of declarations: a construct the
# emitter silently drops shows up as a name the Beef has and this does not. That is the
# check SDL3-Net makes against SDL3-Beef and ufbx-Net against ufbx-Beef, and ufbx is why
# it exists: a struct body pattern that stopped early shipped a type missing six fields,
# and nothing but a count caught it.
#
# It does NOT check layout or field order. The headers are the same text, so a parse that
# is wrong the same way in both passes; wgpu-Net.Tests calls the real library for that.

BEEF = os.path.join(HERE, "..", "wgpu-Beef", "src")

BEEF_PATTERNS = {
    "handle": re.compile(r"^typealias\s+(\w+)\s*=\s*void\*\s*;", re.M),
    "enum": re.compile(r"^enum\s+(\w+)\s*:", re.M),
    "flags": re.compile(r"^typealias\s+(\w+)\s*=\s*WGPUFlags\s*;", re.M),
    "struct": re.compile(r"^\[CRepr\]\s*struct\s+(\w+)", re.M),
    "function": re.compile(r"\[CLink\]\s*public\s+static\s+extern\s+\S+\s+(\w+)\s*\(", re.M),
    "constant": re.compile(r"^\tpublic\s+const\s+\S+\s+(WGPU_\w+)\s*=", re.M),
    "callback": re.compile(r"^typealias\s+(\w+)\s*=\s*function\b", re.M),
}

# Note the loose return-type patterns: a C# function-pointer return type holds SPACES
# (delegate* unmanaged[Cdecl]<void>), and a \S+ there reported wgpuGetProcAddress missing
# when it had been emitted correctly.
CSHARP_PATTERNS = {
    "handle": re.compile(r"^public struct (\w+);", re.M),
    "enum": re.compile(r"^public enum (\w+) : int", re.M),
    "flags": re.compile(r"^public enum (\w+) : ulong", re.M),
    "struct": re.compile(r"^public unsafe struct (\w+)", re.M),
    "function": re.compile(r"^    public static partial .* (\w+)\(", re.M),
    "constant": re.compile(r"^    public (?:const|static readonly) \S+ (WGPU_\w+)\s*=", re.M),
}


def read(directory, suffix):
    text = ""
    for name in sorted(os.listdir(directory)):
        if name.endswith(suffix):
            with open(os.path.join(directory, name), encoding="utf-8") as handle:
                text += handle.read() + "\n"
    return text


def audit():
    """Every declaration the Beef binding has must be here, under the same name."""
    if not os.path.isdir(BEEF):
        print("audit SKIPPED: %s is gone, the Beef binding having been deleted" % BEEF)
        return True

    beef = read(BEEF, ".bf")
    csharp = read(os.path.join(HERE, "src"), ".cs")

    ok = True
    for kind, pattern in sorted(BEEF_PATTERNS.items()):
        theirs = set(pattern.findall(beef))
        if kind == "callback":
            # A function-pointer typedef has NO name in C#: each is inlined where it is
            # used. So the check is that the emitter saw them all, which it reports in
            # the note it writes rather than as declarations.
            counted = re.search(r"// The header's (\d+) function-pointer typedefs", csharp)
            seen = int(counted.group(1)) if counted else 0
            # Both headers emit their own note, so sum them.
            seen = sum(int(n) for n in re.findall(
                r"// The header's (\d+) function-pointer typedefs", csharp))
            print("audit: %-9s %4d in the Beef, %4d inlined here" % (kind, len(theirs), seen))
            if seen < len(theirs):
                print("  %d function-pointer typedef(s) were not seen" % (len(theirs) - seen))
                ok = False
            continue
        ours = set(CSHARP_PATTERNS[kind].findall(csharp))
        missing = sorted(theirs - ours)
        print("audit: %-9s %4d in the Beef, %4d here" % (kind, len(theirs), len(ours)))
        for name in missing:
            print("  MISSING %s" % name)
            ok = False

    # The flag CONSTANTS moved from loose consts to enum members, so they are counted
    # where they now live rather than against the constant pattern.
    flag_consts = set(re.findall(r"^\tpublic const WGPU\w+ (\w+)\s*=", beef, re.M))
    # Any value, not just a hex literal: the header writes several as shifts and as
    # combinations of other members, and a narrower pattern reported those missing when
    # they were emitted correctly.
    members = set(re.findall(r"^    (WGPU\w+) = .+,$", csharp, re.M))
    missing = sorted(flag_consts - members)
    print("audit: flag const %4d in the Beef, %4d as enum members here"
          % (len(flag_consts), len(flag_consts) - len(missing)))
    for name in missing:
        print("  MISSING %s" % name)
        ok = False

    return ok


def generate(src, dst, with_constants=True, prelude_path=None):
    with open(src, encoding="utf-8") as handle:
        text = handle.read()
    prelude = ""
    if prelude_path:
        with open(prelude_path, encoding="utf-8") as handle:
            prelude = handle.read()
    out = Generator(text, prelude).run(os.path.basename(src), with_constants)
    with open(dst, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(out)
    print("%s -> %s (%d lines)" % (os.path.basename(src), os.path.relpath(dst, HERE),
                                   out.count("\n")))


def main():
    if len(sys.argv) == 2 and sys.argv[1] == "--audit":
        raise SystemExit(0 if audit() else 1)
    if len(sys.argv) == 3:
        generate(sys.argv[1], sys.argv[2])
        return
    if len(sys.argv) != 1:
        raise SystemExit(__doc__)
    if not os.path.isdir(INCLUDE):
        raise SystemExit("the vendored headers are not at %s" % INCLUDE)
    os.makedirs(os.path.join(HERE, "src"), exist_ok=True)
    for header, out, with_constants in HEADERS:
        # wgpu.h includes webgpu.h, so webgpu.h is its prelude: its types resolve while
        # only wgpu.h's own declarations are emitted.
        prelude = None if header == "webgpu.h" else os.path.join(INCLUDE, "webgpu.h")
        generate(os.path.join(INCLUDE, header), os.path.join(HERE, "src", out),
                 with_constants, prelude)
    raise SystemExit(0 if audit() else 1)


if __name__ == "__main__":
    main()
