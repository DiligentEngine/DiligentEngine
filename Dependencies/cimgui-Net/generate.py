#!/usr/bin/env python3
"""Generates the C# cimgui binding from cimgui's own JSON definitions.

THE BEEF GENERATOR, RETARGETED, which is decision 23's shape again: the parsing is
`../cimgui-Beef/generate_bindings.py`'s, table for table and rule for rule, and only the
emitters differ. That matters because the parsing is where the knowledge is: which types are
C++ templates with no binding (ImPool, ImChunkStream, ImSpanAllocator), which structs cimgui
describes but does not define, which functions take a va_list and cannot be bound at all, and
which of ImGui's typedefs are integers rather than types of their own. A fresh parser would
have to learn all of it again and would learn it wrong in places nobody would notice until a
call corrupted something.

What the emitters change, and every one of these is a C# language fact rather than a choice:

- a `function R(A, B)` becomes `delegate* unmanaged[Cdecl]<A, B, R>`, the return LAST;
- a Beef `T[N]` field is inline storage and a C# array is a reference, so each fixed array
  becomes an [InlineArray] helper struct, one per element type and length;
- a C bitfield group becomes a private backing field with a property per member, packed from
  the low bit in declaration order as the C compiler packs them;
- an anonymous union becomes a nested struct with LayoutKind.Explicit and every field at
  offset 0;
- [CRepr] becomes [StructLayout(LayoutKind.Sequential)], and a Beef forward declaration
  becomes an empty struct, C# having no way to declare a type without defining it;
- [AllowDuplicates] goes: a C# enum allows duplicate values with no attribute at all;
- and the reserved word list is C#'s, escaped with @ as Beef escapes its own.

ONE DIVERGENCE THAT IS NOT MECHANICAL: a C `bool` is emitted as `byte`. C# `bool` is not
blittable across a P/Invoke without marshalling information, and a struct of them could not be
pointed at; a byte is what the C side has, and the engine's own wrapper is where a caller gets
real booleans. Every one of them is a 0 or a 1.

Usage: python generate.py        (writes src/cimgui.cs)
"""

import json
import os
import re

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))

# The vendored definitions are the BEEF side's, not copied: one dist, as the headers and
# prebuilt libraries are shared with every other binding here.
JSON_DIR = os.path.join(SCRIPT_DIR, "..", "cimgui-Beef", "cimgui", "generator", "output")
OUTPUT_FILE = os.path.join(SCRIPT_DIR, "src", "cimgui.cs")

LIBRARY_NAME = "cimgui"

# C type -> C# type. The Beef table's own entries, with Beef's names replaced by C#'s.
TYPE_MAP = {
    "int": "int",
    "unsigned int": "uint",
    "short": "short",
    "unsigned short": "ushort",
    "signed char": "sbyte",
    "unsigned char": "byte",
    "signed short": "short",
    "signed int": "int",
    "long long": "long",
    "signed long long": "long",
    "unsigned long long": "ulong",
    "float": "float",
    "double": "double",
    # See the note at the top: a C bool is a byte here.
    "bool": "byte",
    "void": "void",
    # UTF-8 bytes, which is what every ImGui string is.
    "char": "byte",
    "size_t": "nuint",
    "FILE*": "void*",
    "ImFileHandle": "void*",
    "va_list": "void*",
    # ImGui primitive typedefs
    "ImS8": "sbyte",
    "ImU8": "byte",
    "ImS16": "short",
    "ImU16": "ushort",
    "ImS32": "int",
    "ImU32": "uint",
    "ImS64": "long",
    "ImU64": "ulong",
    "ImGuiID": "uint",
    "ImDrawIdx": "ushort",
    "ImWchar16": "ushort",
    "ImWchar32": "uint",
    "ImWchar": "ushort",  # Default without WCHAR32
    "ImTextureID": "ulong",
    "ImGuiKeyChord": "int",
    "ImGuiSelectionUserData": "long",
    "ImFontAtlasRectId": "int",
    "ImPoolIdx": "int",
    "ImGuiTableColumnIdx": "short",
    "ImGuiTableDrawChannelIdx": "ushort",
    "ImGuiKeyRoutingIndex": "short",
    "ImBitArrayPtr": "uint*",
    "ImStbTexteditState": "STB_TexteditState",
    # C++ templates, opaque
    "T": "void",
    "T*": "void*",
    # ImGui's callback typedefs. The Beef emitted a typealias for each; C# has no type alias
    # that reaches a function pointer, so the pointer type itself is the mapping.
    "ImGuiContextHookCallback":
        "delegate* unmanaged[Cdecl]<ImGuiContext*, ImGuiContextHook*, void>",
    "ImGuiInputTextCallback":
        "delegate* unmanaged[Cdecl]<ImGuiInputTextCallbackData*, int>",
    "ImGuiSizeCallback":
        "delegate* unmanaged[Cdecl]<ImGuiSizeCallbackData*, void>",
    "ImGuiMemAllocFunc": "delegate* unmanaged[Cdecl]<nuint, void*, void*>",
    "ImGuiMemFreeFunc": "delegate* unmanaged[Cdecl]<void*, void*, void>",
    "ImDrawCallback": "delegate* unmanaged[Cdecl]<ImDrawList*, ImDrawCmd*, void>",
    "ImGuiErrorCallback": "delegate* unmanaged[Cdecl]<ImGuiContext*, void*, byte*, void>",
    "ImVector_const_charPtr": "ImVector_const_charPtr",
}

# Types that are int-based flags or enums in the C API.
INT_FLAG_TYPES = {
    "ImGuiCol", "ImGuiCond", "ImGuiDataType", "ImGuiMouseButton",
    "ImGuiMouseCursor", "ImGuiStyleVar", "ImGuiTableBgTarget",
    "ImDrawFlags", "ImDrawListFlags", "ImDrawTextFlags", "ImFontFlags",
    "ImFontAtlasFlags", "ImGuiBackendFlags", "ImGuiButtonFlags",
    "ImGuiChildFlags", "ImGuiColorEditFlags", "ImGuiConfigFlags",
    "ImGuiComboFlags", "ImGuiDockNodeFlags", "ImGuiDragDropFlags",
    "ImGuiFocusedFlags", "ImGuiHoveredFlags", "ImGuiInputFlags",
    "ImGuiInputTextFlags", "ImGuiItemFlags", "ImGuiListClipperFlags",
    "ImGuiPopupFlags", "ImGuiMultiSelectFlags", "ImGuiSelectableFlags",
    "ImGuiSliderFlags", "ImGuiTabBarFlags", "ImGuiTabItemFlags",
    "ImGuiTableFlags", "ImGuiTableColumnFlags", "ImGuiTableRowFlags",
    "ImGuiTreeNodeFlags", "ImGuiViewportFlags", "ImGuiWindowFlags",
    "ImGuiDataAuthority", "ImGuiLayoutType", "ImGuiActivateFlags",
    "ImGuiDebugLogFlags", "ImGuiFocusRequestFlags", "ImGuiItemStatusFlags",
    "ImGuiOldColumnFlags", "ImGuiLogFlags", "ImGuiNavRenderCursorFlags",
    "ImGuiNavMoveFlags", "ImGuiNextItemDataFlags", "ImGuiNextWindowDataFlags",
    "ImGuiScrollFlags", "ImGuiSeparatorFlags", "ImGuiTextFlags",
    "ImGuiTooltipFlags", "ImGuiTypingSelectFlags", "ImGuiWindowBgClickFlags",
    "ImGuiWindowRefreshFlags",
}

# cimgui's own _c suffixed aliases, which are the same types.
C_SUFFIX_TYPES = {
    "ImVec2_c": "ImVec2",
    "ImVec4_c": "ImVec4",
    "ImRect_c": "ImRect",
    "ImColor_c": "ImColor",
    "ImTextureRef_c": "ImTextureRef",
    "ImVec2i_c": "ImVec2i",
}

# Described but not defined, so pointer only.
OPAQUE_STRUCTS = {
    "ImGuiContext",
    "ImBitArray", "ImChunkStream", "ImPool", "ImSpanAllocator",
}

# Written by hand in src/imgui.manual.cs, for the reasons that file gives.
MANUAL_STRUCTS = {
    "STB_TexteditState", "stbrp_node",
    "ImFontAtlasBuilder", "ImFontAtlasPostProcessData", "ImFontLoader",
    "ImGuiDockNodeSettings", "ImGuiDockRequest",
}

# C++ template members: these take a T and cannot be bound.
SKIP_FUNCTION_PREFIXES = (
    "ImBitArray_", "ImChunkStream_", "ImPool_", "ImSpanAllocator_",
    "ImStableVector_", "ImVector_", "ImSpan_",
)

CSHARP_KEYWORDS = {
    "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
    "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
    "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
    "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
    "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
    "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
    "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
    "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual",
    "void", "volatile", "while",
}

# Filled as the emitters find them: one [InlineArray] helper per element type and length, and
# one ImVector or ImSpan per element type, each emitted once.
generated_helper_types = set()
helper_lines = []

# Enum member name -> value, so a symbolic array length resolves to the number [InlineArray]
# needs.
enum_values = {}


def load_json(filename):
    with open(os.path.join(JSON_DIR, filename), "r", encoding="utf-8") as handle:
        return json.load(handle)


def strip_all_const(t):
    t = t.replace("const ", " ")
    t = re.sub(r"\bconst\b", "", t)
    return re.sub(r"\s+", " ", t).strip()


def split_params(params_str):
    """Splits a C parameter list on commas, respecting parentheses."""
    result = []
    depth = 0
    current = ""
    for ch in params_str:
        if ch == "(":
            depth += 1
            current += ch
        elif ch == ")":
            depth -= 1
            current += ch
        elif ch == "," and depth == 0:
            result.append(current)
            current = ""
        else:
            current += ch
    if current.strip():
        result.append(current)
    return result


def function_pointer(ret, params):
    """A C# unmanaged function pointer, whose return type comes LAST."""
    parts = [p for p in params if p != "void"]
    parts.append(ret)
    return "delegate* unmanaged[Cdecl]<" + ", ".join(parts) + ">"


def map_type(c_type):
    """Maps a C type string to a C# type string."""
    if not c_type:
        return "void"

    t = strip_all_const(c_type.strip())

    # An array of strings.
    if re.match(r"^char\s*\*\s*\[\s*\]$", t):
        return "byte**"

    # A function pointer: type (*)(params).
    fn_match = re.match(r"(.+?)\s*\(\*\)\s*\((.+)\)", t)
    if fn_match:
        ret = map_type(fn_match.group(1))
        params_str = fn_match.group(2)
        if params_str.strip() == "void":
            return function_pointer(ret, [])
        return function_pointer(ret, [map_fn_ptr_param(p.strip())
                                      for p in split_params(params_str) if p.strip()])

    if t.endswith("*"):
        inner = t[:-1].strip()
        if inner.endswith("*"):
            return map_type(inner) + "*"
        return map_type(inner) + "*"

    arr_match = re.match(r"(.+?)\[(\d+)\]", t)
    if arr_match:
        return inline_array(map_type(arr_match.group(1).strip()), int(arr_match.group(2)))

    if t in C_SUFFIX_TYPES:
        return C_SUFFIX_TYPES[t]

    if t in TYPE_MAP:
        return TYPE_MAP[t]

    if t in INT_FLAG_TYPES:
        return "int"

    if t.startswith("ImVector_") or t.startswith("ImSpan_"):
        return t

    return t


def map_fn_ptr_param(param_str):
    """A function pointer's parameter, which may carry a name, as a type alone."""
    param_str = strip_all_const(param_str).strip()
    if not param_str or param_str == "void":
        return "void"

    if "(*)" in param_str:
        return map_type(param_str)

    parts = param_str.rsplit(None, 1)
    if len(parts) == 2:
        type_candidate = parts[0].strip()
        name_candidate = parts[1].strip()
        if (re.match(r"^[a-zA-Z_]\w*$", name_candidate)
                and not name_candidate.startswith("Im")
                and name_candidate not in TYPE_MAP
                and name_candidate not in INT_FLAG_TYPES):
            return map_type(type_candidate)
        if type_candidate.endswith("*"):
            return map_type(type_candidate)

    return map_type(param_str)


def sanitize_name(name):
    return "@" + name if name in CSHARP_KEYWORDS else name


def type_token(mapped):
    """A mapped type as part of an identifier: pointers spelled out, nothing punctuated."""
    token = mapped.replace("*", "Ptr").replace(" ", "")
    return re.sub(r"[^A-Za-z0-9_]", "_", token)


def inline_array(elem, length):
    """The inline storage struct for this element type and length, emitted once.

    [InlineArray] for anything it will take, and FIELD BY FIELD for an array of pointers,
    which it will not: the attribute requires an element type that is valid as a type
    argument, and a pointer is not one. Those get an indexer of their own over the same
    sequential storage, so a caller indexes either kind the same way.
    """
    name = "ImArray_%s_%d" % (type_token(elem), length)
    if name in generated_helper_types:
        return name

    generated_helper_types.add(name)
    if "*" not in elem:
        helper_lines.append("/// %s[%d] as inline storage." % (elem, length))
        helper_lines.append("[InlineArray(%d)]" % length)
        helper_lines.append("public struct %s" % name)
        helper_lines.append("{")
        helper_lines.append("    private %s m_element;" % elem)
        helper_lines.append("}")
        helper_lines.append("")
        return name

    helper_lines.append("/// %s[%d] as inline storage. An [InlineArray] cannot hold a pointer,"
                        % (elem, length))
    helper_lines.append("/// so the elements are written out and the indexer walks them.")
    helper_lines.append("[StructLayout(LayoutKind.Sequential)]")
    helper_lines.append("public unsafe struct %s" % name)
    helper_lines.append("{")
    for index in range(length):
        helper_lines.append("    private %s m_e%d;" % (elem, index))
    helper_lines.append("")
    helper_lines.append("    public %s this[int index]" % elem)
    helper_lines.append("    {")
    helper_lines.append("        get => ((%s*)Unsafe.AsPointer(ref this))[index];" % elem)
    helper_lines.append("        set => ((%s*)Unsafe.AsPointer(ref this))[index] = value;"
                        % elem)
    helper_lines.append("    }")
    helper_lines.append("}")
    helper_lines.append("")
    return name


def array_length(raw, field):
    """An array's length as a number: the JSON's own, or an enum member's value."""
    size = field.get("size", raw)
    try:
        return int(str(size))
    except (TypeError, ValueError):
        pass

    text = str(raw).strip()
    if text in enum_values:
        return enum_values[text]

    # An expression over enum members, such as "ImGuiKey_COUNT+1".
    expression = re.sub(r"[A-Za-z_]\w*",
                        lambda m: str(enum_values.get(m.group(0), m.group(0))), text)
    try:
        return int(eval(expression, {"__builtins__": {}}, {}))  # noqa: S307
    except Exception:
        return None


def emit_imvector(name, elem_type):
    if name in generated_helper_types:
        return
    generated_helper_types.add(name)
    elem = map_type(elem_type)
    helper_lines.append("/// ImGui's own vector: a count, a capacity and the storage.")
    helper_lines.append("[StructLayout(LayoutKind.Sequential)]")
    helper_lines.append("public unsafe struct %s" % name)
    helper_lines.append("{")
    helper_lines.append("    public int Size;")
    helper_lines.append("    public int Capacity;")
    helper_lines.append("    public %s* Data;" % elem)
    helper_lines.append("}")
    helper_lines.append("")


def emit_imspan(name, elem_type):
    if name in generated_helper_types:
        return
    generated_helper_types.add(name)
    elem = map_type(elem_type)
    helper_lines.append("/// ImGui's own span: the two ends of a range it does not own.")
    helper_lines.append("[StructLayout(LayoutKind.Sequential)]")
    helper_lines.append("public unsafe struct %s" % name)
    helper_lines.append("{")
    helper_lines.append("    public %s* Data;" % elem)
    helper_lines.append("    public %s* DataEnd;" % elem)
    helper_lines.append("}")
    helper_lines.append("")


def base_vector_name(ftype):
    name = ftype.strip()
    while name.endswith("*"):
        name = name[:-1].strip()
    return name


def is_simple_expr(expr):
    return bool(re.match(r"^[\d\s\-|<>()xXa-fA-F]+$", expr))


def generate_enums(enums_data):
    lines = []
    private_enums = {}
    regular_enums = {}

    for enum_name, values in enums_data.items():
        if "Private_" in enum_name:
            base = enum_name.replace("Private_", "_")
            private_enums.setdefault(base, []).extend(values)
        else:
            regular_enums[enum_name] = values

    for enum_name, values in sorted(regular_enums.items()):
        name = enum_name.rstrip("_")
        all_values = list(values)
        if enum_name in private_enums:
            all_values.extend(private_enums[enum_name])

        # No [AllowDuplicates]: a C# enum takes duplicate values with no attribute, which
        # ImGui's own aliases (ImGuiMod_Shortcut and the like) rely on.
        lines.append("public enum %s : int" % name)
        lines.append("{")
        for v in all_values:
            member = v["name"]
            expr = v.get("value", str(v.get("calc_value", 0)))
            if is_simple_expr(expr):
                lines.append("    %s = %s," % (member, expr))
            else:
                lines.append("    %s = %d," % (member, v.get("calc_value", 0)))
        lines.append("}")
        lines.append("")

    return lines


SIGNED_TYPES = {"sbyte", "short", "int", "long"}


def bitfield_properties(members, backing, field, indent="    "):
    """A C bitfield group as a backing field and a property per member.

    Packed from the low bit in declaration order, which is what the C compiler does for these
    on every platform the engine builds for. C# has no bitfields, so this is the only honest
    translation, and it is the one shape where being wrong is silent.

    `field` is the backing field's name, NUMBERED per group: a structure may hold more than one
    bitfield group (ImGuiWindow holds two), and they are separate words.

    A SIGNED member SIGN EXTENDS, as C does: `int TargetIndex : 20` holding -1 reads as -1 and
    not as 0xfffff. The trick is the usual one, a left shift that puts the member's top bit in
    the word's top bit and an arithmetic right shift back, and it is the reason this emitter
    cares what the member's type is at all. Two of cimgui's bitfields are signed
    (ImFontAtlasRectEntry.TargetIndex and ImGuiTableColumnSettings.IsEnabled) and the handful
    typed as ImGui's own int flags are signed too.
    """
    lines = []
    offset = 0
    width = 64 if backing == "ulong" else 32
    wide = "long" if width == 64 else "int"
    unsigned_wide = "ulong" if width == 64 else "uint"
    for member_name, bits, member_type in members:
        mask = (1 << bits) - 1
        lines.append("%s/// %d bits at %d of %s." % (indent, bits, offset, field))
        lines.append("%spublic %s %s" % (indent, member_type, sanitize_name(member_name)))
        lines.append("%s{" % indent)
        if member_type in SIGNED_TYPES:
            lines.append("%s    get => (%s)((%s)((%s)%s << %d) >> %d);"
                         % (indent, member_type, wide, unsigned_wide, field,
                            width - offset - bits, width - bits))
        elif offset == 0:
            lines.append("%s    get => (%s)(%s & 0x%x);"
                         % (indent, member_type, field, mask))
        else:
            lines.append("%s    get => (%s)((%s >> %d) & 0x%x);"
                         % (indent, member_type, field, offset, mask))

        if offset == 0:
            lines.append("%s    set => %s = (%s)((%s & ~(%s)0x%x)"
                         % (indent, field, backing, field, backing, mask))
            lines.append("%s        | (%s)(((%s)value) & 0x%x));"
                         % (indent, backing, unsigned_wide, mask))
        else:
            lines.append("%s    set => %s = (%s)((%s & ~(%s)(0x%xUL << %d))"
                         % (indent, field, backing, field, backing, mask, offset))
            lines.append("%s        | (%s)((((%s)value) & 0x%x) << %d));"
                         % (indent, backing, unsigned_wide, mask, offset))

        lines.append("%s}" % indent)
        lines.append("")
        offset += bits

    return lines


def generate_structs(structs_data):
    lines = []

    for struct_name, fields in sorted(structs_data.items()):
        if struct_name in OPAQUE_STRUCTS or struct_name in MANUAL_STRUCTS:
            continue

        name = C_SUFFIX_TYPES.get(struct_name, struct_name)

        for f in fields:
            ftype = f.get("type", "")
            base_ftype = base_vector_name(ftype)
            if base_ftype.startswith("ImVector_"):
                emit_imvector(base_ftype, f.get("template_type", "void"))
            if ftype.startswith("ImSpan_"):
                emit_imspan(ftype, f.get("template_type", "void"))

        body = []
        groups = 0
        unions = 0
        i = 0
        while i < len(fields):
            f = fields[i]
            fname = f["name"]
            ftype = f.get("type", "void")

            if "bitfield" in f:
                members = []
                total_bits = 0
                while i < len(fields) and "bitfield" in fields[i]:
                    bf = fields[i]
                    bits = int(bf["bitfield"])
                    members.append((bf["name"], bits, map_type(bf.get("type", "unsigned int"))))
                    total_bits += bits
                    i += 1

                backing = ("byte" if total_bits <= 8 else
                           "ushort" if total_bits <= 16 else
                           "uint" if total_bits <= 32 else "ulong")
                field = "m_bits%d" % groups
                groups += 1
                body.append("    /// %d bits over %d members, as the C bitfield packs them."
                            % (total_bits, len(members)))
                body.append("    private %s %s;" % (backing, field))
                body.append("")
                body.extend(bitfield_properties(members, backing, field))
                continue

            i += 1

            arr_match = re.match(r"(\w+)\[(.+)\]", fname)
            if arr_match:
                actual_name = arr_match.group(1)
                length = array_length(arr_match.group(2), f)
                elem = map_type(ftype)
                if length is None:
                    body.append("    // SKIPPED %s: the length %s is not a constant."
                                % (actual_name, arr_match.group(2)))
                    continue

                body.append("    public %s %s;"
                            % (inline_array(elem, length), sanitize_name(actual_name)))
                continue

            if fname == "" and ftype.startswith("union {"):
                union_body = ftype[len("union {"):]
                if union_body.endswith("}"):
                    union_body = union_body[:-1]
                members = [m.strip() for m in union_body.split(";") if m.strip()]
                # The nested type and the field cannot share a name in C#, so the type is
                # suffixed: UnionNData holding the members, UnionN the field of it.
                union_name = "Union%d" % unions
                unions += 1
                body.append("    /// An anonymous union: every member at offset 0, which is what")
                body.append("    /// LayoutKind.Explicit says in C#.")
                body.append("    [StructLayout(LayoutKind.Explicit)]")
                body.append("    public unsafe struct %sData" % union_name)
                body.append("    {")
                for member in members:
                    arr_m = re.match(r"(.+?)\s+(\w+)\[(\d+)\]$", member)
                    if arr_m:
                        mtype = inline_array(map_type(arr_m.group(1).strip()),
                                             int(arr_m.group(3)))
                        body.append("        [FieldOffset(0)] public %s %s;"
                                    % (mtype, sanitize_name(arr_m.group(2))))
                        continue
                    ptr_m = re.match(r"(.+?\*+)\s+(\w+)$", member)
                    if ptr_m:
                        body.append("        [FieldOffset(0)] public %s %s;"
                                    % (map_type(ptr_m.group(1).strip()),
                                       sanitize_name(ptr_m.group(2))))
                        continue
                    simple_m = re.match(r"(\S+)\s+(\w+)$", member)
                    if simple_m:
                        body.append("        [FieldOffset(0)] public %s %s;"
                                    % (map_type(simple_m.group(1).strip()),
                                       sanitize_name(simple_m.group(2))))
                body.append("    }")
                body.append("")
                body.append("    public %sData %s;" % (union_name, union_name))
                continue

            body.append("    public %s %s;" % (map_type(ftype), sanitize_name(fname)))

        lines.append("[StructLayout(LayoutKind.Sequential)]")
        lines.append("public unsafe struct %s" % name)
        lines.append("{")
        lines.extend(body)
        lines.append("}")
        lines.append("")

    return lines


def should_skip_function(func_name):
    return any(func_name.startswith(prefix) for prefix in SKIP_FUNCTION_PREFIXES)


def generate_functions(defs_data):
    lines = []
    count = 0

    for func_name, overloads in sorted(defs_data.items()):
        for overload in overloads:
            ov_name = overload.get("ov_cimguiname", func_name)
            if should_skip_function(ov_name):
                continue

            args_t = overload.get("argsT", [])

            # A va_list cannot be bound at all, here or in the Beef.
            if any(a.get("type", "") == "va_list" for a in args_t):
                continue

            ret_type_raw = overload.get("ret", "void")
            if (any(a.get("type", "") in ("T*", "T", "ImChunkStream_T*") for a in args_t)
                    or ret_type_raw in ("T*", "T")):
                continue

            ret_type = ret_type_raw
            if overload.get("constructor"):
                ret_type = "%s*" % overload.get("stname", "")

            params = []
            for arg in args_t:
                arg_type = arg.get("type", "void")
                arg_name = arg.get("name", "")
                if not arg_name or arg_type == "...":
                    continue

                mapped = map_type(arg_type)

                # A C array parameter decays to a pointer, so an inline array helper here
                # would be the wrong shape AND a copy.
                if mapped.startswith("ImArray_"):
                    elem = re.match(r"ImArray_(.+)_\d+$", mapped).group(1)
                    mapped = elem.replace("Ptr", "*") + "*"

                params.append("%s %s" % (mapped, sanitize_name(arg_name)))

            lines.append("    [LibraryImport(LibraryName)]")
            lines.append("    public static partial %s %s(%s);"
                         % (map_type(ret_type), ov_name, ", ".join(params)))
            lines.append("")
            count += 1

    return lines, count


def main():
    enums_and_structs = load_json("structs_and_enums.json")
    definitions = load_json("definitions.json")

    enums_data = enums_and_structs.get("enums", {})
    structs_data = enums_and_structs.get("structs", {})

    for values in enums_data.values():
        for v in values:
            enum_values[v["name"]] = v.get("calc_value", 0)

    print("%d enums, %d structs, %d function groups"
          % (len(enums_data), len(structs_data), len(definitions)))

    enum_lines = generate_enums(enums_data)

    # The structs first, because they are what fills the helper list, and the helpers have to
    # be emitted before anything names them... in C# order does not matter, but a reader's does.
    struct_lines = generate_structs(structs_data)
    function_lines, function_count = generate_functions(definitions)

    out = []
    out.append("// <auto-generated/>")
    out.append("//")
    out.append("// The cimgui binding, generated by generate.py from cimgui's own JSON")
    out.append("// definitions (Dear ImGui 1.92.6 docking). DO NOT EDIT: regenerate instead.")
    out.append("//")
    out.append("// What the generator decided and why is in generate.py's own comment, and the")
    out.append("// divergences from the Beef binding are in PROVENANCE.md. The short of it: a C")
    out.append("// bool is a byte here, a fixed array is an [InlineArray] helper, a bitfield is")
    out.append("// a backing field with properties over it, and a function pointer puts its")
    out.append("// return type last.")
    out.append("")
    out.append("using System;")
    out.append("using System.Runtime.CompilerServices;")
    out.append("using System.Runtime.InteropServices;")
    out.append("")
    out.append("namespace CImGui;")
    out.append("")
    out.append("// ---- Opaque types -----------------------------------------------------------")
    out.append("//")
    out.append("// Described by cimgui and not defined, so they are reached through pointers")
    out.append("// alone. C# has no forward declaration, so each is an empty struct.")
    out.append("")
    for opaque in sorted(OPAQUE_STRUCTS):
        out.append("public struct %s" % opaque)
        out.append("{")
        out.append("}")
        out.append("")

    out.append("// ---- Callback types ---------------------------------------------------------")
    out.append("")
    out.append("/// What an input text callback is: it reads and writes the callback data and")
    out.append("/// answers 0 unless it means to reject the edit.")
    out.append("public unsafe delegate int ImGuiInputTextCallbackDelegate("
               "ImGuiInputTextCallbackData* data);")
    out.append("")
    out.append("// ---- Enums ------------------------------------------------------------------")
    out.append("")
    out.extend(enum_lines)

    out.append("// ---- Helper types -----------------------------------------------------------")
    out.append("//")
    out.append("// The vectors, spans and inline arrays the structures below are made of, each")
    out.append("// emitted once however many structures hold one.")
    out.append("")
    out.append("/// ImGui's own vector of strings, which appears in parameters alone.")
    out.append("[StructLayout(LayoutKind.Sequential)]")
    out.append("public unsafe struct ImVector_const_charPtr")
    out.append("{")
    out.append("    public int Size;")
    out.append("    public int Capacity;")
    out.append("    public byte** Data;")
    out.append("}")
    out.append("")
    out.extend(helper_lines)

    out.append("// ---- Structures -------------------------------------------------------------")
    out.append("")
    out.extend(struct_lines)

    out.append("// ---- Entry points -----------------------------------------------------------")
    out.append("")
    out.append("/// cimgui's flat C surface over Dear ImGui.")
    out.append("public static unsafe partial class CImGuiNative")
    out.append("{")
    out.append('    public const string LibraryName = "%s";' % LIBRARY_NAME)
    out.append("")
    out.extend(function_lines)
    out.append("}")
    out.append("")

    content = "\n".join(out)
    os.makedirs(os.path.dirname(OUTPUT_FILE), exist_ok=True)
    with open(OUTPUT_FILE, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(content)

    print("%s: %d lines, %d entry points, %d helper types"
          % (OUTPUT_FILE, content.count("\n"), function_count, len(generated_helper_types)))


if __name__ == "__main__":
    main()
