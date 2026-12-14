#!/usr/bin/env python3
"""Generate the C# bindings from the vendored SDL3 headers.

  generate.py                       # ../SDL3-Beef/dist/SDL3-3.4.0/include/SDL3 -> src/
  generate.py <include dir> <out>

The headers are the source of truth, so an SDL bump is a re-run rather than a hand patch. That is
the whole reason this exists instead of a package reference: see PORT_STATUS decision 18.

The oracle is `../SDL3-Beef/src`, the hand written Beef binding of these same headers: the set of
functions and types it declares is what this has to declare too, and `--audit` prints the
difference. The 34 headers the Beef leaves out are left out here for the same reasons, listed in
SKIP below.

What each C construct becomes:

  #define SDL_X <literal>              -> public const T SDL_X = v;            (in class SDL)
  typedef struct SDL_X SDL_X;          -> readonly struct SDL_X  (a typed handle over nint)
  typedef enum SDL_X {..} SDL_X;       -> enum SDL_X : int {..}
  typedef UintN SDL_X;                 -> global using SDL_X = uintN;          (Aliases.cs)
  typedef struct SDL_X {..} SDL_X;     -> [StructLayout(Sequential)] struct SDL_X {..}
  typedef union SDL_X {..} SDL_X;      -> [StructLayout(Explicit)] struct SDL_X {..}, all at 0
  typedef R (SDLCALL *SDL_XFn)(a);     -> delegate* unmanaged[Cdecl]<a, R>, spelled where used
  extern SDL_DECLSPEC R SDLCALL f(a);  -> [LibraryImport("SDL3")] static partial R f(a);
  const char *                         -> byte*
  bool                                 -> bool with [MarshalAs(UnmanagedType.U1)]
  SDL_Window *                         -> SDL_Window  (an opaque type absorbs one star)
  T field[N]                           -> fixed T field[N], or an [InlineArray] when T is not
                                          a primitive

Three choices worth knowing about:

A typed handle, not `SDL_Window*`. The Beef declares an empty `[CRepr] struct SDL_Window` and
passes `SDL_Window*`, which would make every line of the consuming shell unsafe. A one-field
readonly struct is the same pointer to the ABI and ordinary safe code to hold, which is the shape
PortPlan's mapping table already called for.

A pointer, not a string. `const char *` comes across as `byte*` rather than as a marshalled
`string`, because a marshalled string allocates on every call and the engine's rule is that an
allocation is visible where it happens. The callers transcode when they want text.

The docs come across inside `/* */` and not `///`. SDL's comments are full of `\param`, `<` and
`>`, which C# would try to read as XML and reject with warnings as errors. They are kept verbatim
as ordinary comments instead, which is also what the Beef did with them.
"""

import io
import os
import re
import sys

# The headers the Beef binding leaves out, and this one with it: the GL, EGL, Metal and Vulkan
# passthrough headers (each one is another library's API, not SDL's), the test harness, and the
# headers that are only macros or only inline functions, which a binding has nothing to bind.
SKIP = {
    "SDL", "SDL_assert", "SDL_begin_code", "SDL_bits", "SDL_close_code", "SDL_copying",
    "SDL_egl", "SDL_endian", "SDL_intrin", "SDL_main_impl", "SDL_metal", "SDL_oldnames",
    "SDL_opengl", "SDL_opengl_glext", "SDL_opengles", "SDL_opengles2", "SDL_opengles2_gl2",
    "SDL_opengles2_gl2ext", "SDL_opengles2_gl2platform", "SDL_opengles2_khrplatform",
    "SDL_platform_defines", "SDL_revision", "SDL_test", "SDL_test_assert", "SDL_test_common",
    "SDL_test_compare", "SDL_test_crc32", "SDL_test_font", "SDL_test_fuzzer",
    "SDL_test_harness", "SDL_test_log", "SDL_test_md5", "SDL_test_memory", "SDL_vulkan",
}

# Declaration noise: the calling convention, the export marker, and the static analysis
# annotations. None of it carries meaning across.
NOISE_WORDS = [
    "SDL_DECLSPEC", "SDLCALL", "extern", "SDL_PRINTF_FORMAT_STRING", "SDL_SCANF_FORMAT_STRING",
    "SDL_ANALYZER_NORETURN", "SDL_MALLOC", "SDL_SCOPED_CAPABILITY", "SDL_FORCE_INLINE",
    "SDL_NORETURN", "SDL_RESTRICT",
]
NOISE_CALLS = re.compile(
    r"\bSDL_(?:PRINTF_VARARG_FUNCV|WPRINTF_VARARG_FUNCV|SCANF_VARARG_FUNCV"
    r"|PRINTF_VARARG_FUNC|WPRINTF_VARARG_FUNC|SCANF_VARARG_FUNC|ALLOC_SIZE2?"
    r"|IN_BYTECAP|IN_Z_CAP|INOUT_Z_CAP|OUT_BYTECAP|OUT_Z_CAP|OUT_CAP|ACQUIRE|ACQUIRE_SHARED"
    r"|RELEASE|RELEASE_SHARED|RELEASE_GENERIC|TRY_ACQUIRE|TRY_ACQUIRE_SHARED|REQUIRES"
    r"|REQUIRES_SHARED|EXCLUDES|ASSERT_CAPABILITY|ASSERT_SHARED_CAPABILITY|RETURN_CAPABILITY"
    r"|GUARDED_BY|PT_GUARDED_BY|NO_THREAD_SAFETY_ANALYSIS|CAPABILITY)\s*\([^()]*\)")

PRIMITIVES = {
    "Uint8": "byte", "Uint16": "ushort", "Uint32": "uint", "Uint64": "ulong",
    "Sint8": "sbyte", "Sint16": "short", "Sint32": "int", "Sint64": "long",
    "uint8_t": "byte", "uint16_t": "ushort", "uint32_t": "uint", "uint64_t": "ulong",
    "int8_t": "sbyte", "int16_t": "short", "int32_t": "int", "int64_t": "long",
    "size_t": "nuint", "ptrdiff_t": "nint", "intptr_t": "nint", "uintptr_t": "nuint",
    "wchar_t": "char", "float": "float", "double": "double", "void": "void", "bool": "bool",
    "char": "byte", "int": "int", "long": "nint", "short": "short", "unsigned": "uint",
    "va_list": "nint", "time_t": "long", "SDL_Time": "long",
    "__int8": "sbyte", "__int16": "short", "__int32": "int", "__int64": "long",
}

# A C# primitive may be a `fixed` buffer; anything else needs an [InlineArray] of its own.
FIXABLE = {
    "byte", "sbyte", "short", "ushort", "int", "uint", "long", "ulong", "float", "double",
    "char", "bool",
}

# The C# types that need no namespace in front of them.
BUILTINS = FIXABLE | {"nint", "nuint", "void", "object", "string", "decimal"}

CSHARP_KEYWORDS = set("""
abstract as base bool break byte case catch char checked class const continue decimal default
delegate do double else enum event explicit extern false finally fixed float for foreach goto if
implicit in int interface internal is lock long namespace new null object operator out override
params private protected public readonly ref return sbyte sealed short sizeof stackalloc static
string struct switch this throw true try typeof uint ulong unchecked unsafe ushort using virtual
void volatile while
""".split())


def strip_noise(text):
    text = NOISE_CALLS.sub(" ", text)
    for word in NOISE_WORDS:
        text = re.sub(r"\b%s\b" % word, " ", text)
    return text


def drop_comments(text):
    text = re.sub(r"/\*.*?\*/", " ", text, flags=re.S)
    return re.sub(r"//[^\n]*", " ", text)


def blank_comments(text):
    """Every comment replaced by as many characters as it had, so all offsets still hold.

    The declaration scan reads this rather than the raw text, because SDL's doc comments carry C
    examples and a `typedef struct {` inside one is not a declaration. Offsets have to survive so
    that the docs for a declaration can still be taken from the original.
    """
    def blank(match):
        return re.sub(r"[^\n]", " ", match.group(0))

    text = re.sub(r"/\*.*?\*/", blank, text, flags=re.S)
    return re.sub(r"//[^\n]*", blank, text)


class Binding:
    """Everything one run has learned, so a later header can use an earlier header's types."""

    def __init__(self):
        self.opaque = set()      # typed handles: one star is absorbed into the name
        self.aliases = {}        # typedef Uint32 SDL_X -> uint
        self.consts = {}         # SDL_X -> (type, value), for an array size that names one
        self.callbacks = {}      # SDL_XFn -> its delegate* spelling
        self.known = set()       # every type name this binding declares
        self.inline_arrays = {}  # (element, count) -> the generated wrapper's name
        # Names already written into class SDL. A define can arrive twice, from both branches of
        # a conditional the generator will not decide (_MSC_VER and the rest), and C# allows one.
        self.declared = set()

    def map_type(self, c_type):
        """One C declarator's type, as C#."""
        text = strip_noise(c_type)
        stars = text.count("*")
        words = [w for w in text.replace("*", " ").split()
                 if w not in ("const", "struct", "enum", "union", "volatile", "signed")]
        if not words:
            return "void" + "*" * stars

        if words[0] == "unsigned" and len(words) > 1:
            base = {"char": "byte", "short": "ushort", "int": "uint", "long": "nuint"}.get(
                words[1], "uint")
        else:
            base = PRIMITIVES.get(words[0], words[0])

        # An opaque handle is already pointer sized, so SDL_Window* is SDL_Window and
        # SDL_Window** is SDL_Window*.
        if words[0] in self.opaque and stars > 0:
            stars -= 1

        return base + "*" * stars


def take_docs(text, end):
    """The one comment block that ends just before `end`, verbatim, or ''.

    The LAST block, found from its closing `*/` back to the nearest `/*`: a C comment cannot
    nest, so that is exactly its start. Searching forwards instead would run the licence header
    and the category comment above it together into one block.
    """
    head = text[:end].rstrip()
    if not head.endswith("*/"):
        return ""

    start = head.rfind("/*")
    if start < 0:
        return ""

    block = head[start:]
    # SDL writes /** ... */, which C# reads as XML and rejects. One star keeps it a comment.
    return "/*" + block[3:] if block.startswith("/**") else block


def indent(text, spaces):
    pad = " " * spaces
    return "\n".join(pad + line if line.strip() else line for line in text.split("\n"))


def member_name(name):
    return "@" + name if name in CSHARP_KEYWORDS else name


# --- what a C value expression means -----------------------------------------------------------
#
# Enum members and defines carry arithmetic, not just literals, and a few of them call one of
# SDL's own macros. Values are worked out HERE and emitted as numbers, with the C text kept beside
# them as a comment: a number is checkable by eye against the header, where a translated
# expression only looks right.

# Read from the headers as they are read, so SDL's own arithmetic is SDL's: see read(). Only
# these two are written out by hand, because their bodies are token pasting (`c ## ULL`), which
# says nothing once the value is an integer anyway.
MACROS = {
    "SDL_UINT64_C": (["c"], "(c)"),
    "SDL_SINT64_C": (["c"], "(c)"),
}

HEADER_MACROS = {}

# A cast in a value expression, dropped because the value is an integer either way. Only C's own
# type names: `(SDL_Something)` is far more often a parenthesised constant than a cast, and
# reading one as the other ate SDL_VERSION's operands.
CAST = re.compile(r"\(\s*(?:const\s+)?(?:unsigned\s+|signed\s+)?"
                  r"(?:Uint8|Uint16|Uint32|Uint64|Sint8|Sint16|Sint32|Sint64|int|char|short|long"
                  r"|float|double|size_t)\s*\*?\s*\)")


def expand_macros(text, depth=0):
    """SDL's own value macros, expanded from the bodies the headers give them."""
    if depth > 8:
        return text

    macros = dict(HEADER_MACROS)
    macros.update(MACROS)

    for name, (params, body) in macros.items():
        if name not in text:
            continue
        for _ in range(64):
            match = re.search(r"\b%s\s*\(" % name, text)
            if match is None:
                break

            # Take the argument list by matching its parentheses, so a nested call survives.
            start = match.end() - 1
            depth_count, index = 0, start
            while index < len(text):
                if text[index] == "(":
                    depth_count += 1
                elif text[index] == ")":
                    depth_count -= 1
                    if depth_count == 0:
                        break
                index += 1

            arguments, current, depth_count = [], "", 0
            for character in text[start + 1:index]:
                if character == "(":
                    depth_count += 1
                elif character == ")":
                    depth_count -= 1
                if character == "," and depth_count == 0:
                    arguments.append(current)
                    current = ""
                    continue
                current += character
            arguments.append(current)

            expansion = body
            for parameter, argument in zip(params, arguments):
                expansion = re.sub(r"\b%s\b" % re.escape(parameter), "(%s)" % argument.strip(),
                                   expansion)
            text = text[:match.start()] + "(" + expansion + ")" + text[index + 1:]

    return text


def evaluate(expression, symbols):
    """The integer a C value expression means, or None when this cannot work it out."""
    text = expand_macros(drop_comments(expression)).strip()
    if not text:
        return None

    text = CAST.sub(" ", text)
    text = re.sub(r"\b(0[xX][0-9a-fA-F]+|\d+)[uUlL]+\b", r"\1", text)
    text = text.replace("~", "~").replace("&&", " and ").replace("||", " or ")

    # A character literal is its byte value.
    def character(match):
        body = match.group(1)
        if body.startswith("\\"):
            return str(ord({"n": "\n", "t": "\t", "r": "\r", "0": "\0", "\\": "\\",
                            "'": "'"}.get(body[1], body[1])))
        return str(ord(body))

    text = re.sub(r"'(\\.|[^'])'", character, text)

    for name in sorted(set(re.findall(r"\b[A-Za-z_]\w*\b", text)), key=len, reverse=True):
        if name in ("and", "or"):
            continue
        if name not in symbols:
            return None
        text = re.sub(r"\b%s\b" % re.escape(name), "(%d)" % symbols[name], text)

    # Hex digits and the x of 0x are allowed through: Python reads 0x1 as 1, and every
    # identifier was either substituted above or gave up there, so no name reaches here.
    if re.search(r"[^\dxXa-fA-F\s()+\-*/%<>|&^~=!]",
                 text.replace("and", "").replace("or", "")):
        return None

    try:
        value = eval(text, {"__builtins__": {}}, {})  # noqa: S307 - our own vendored headers
    except Exception:
        return None

    return value if isinstance(value, int) else None


def resolve_enum(members, symbols):
    """An enum's member values in order, with None for any that cannot be worked out yet.

    C's rule: a member with no value is the one before it plus one, and an explicit value moves
    the count on. A member that cannot be read yet loses the count, so the implicit members after
    it are unknown too until the next pass, while an explicit one sets the count going again.

    Partial answers matter: a member of an enum often names another member of the SAME enum
    (SDL_EVENT_DISPLAY_FIRST is SDL_EVENT_DISPLAY_ORIENTATION), and that name only reaches the
    symbol table once the members before it have been written into it.
    """
    values, running = [], -1
    for _, expression, _ in members:
        if expression is None:
            if running is None:
                values.append(None)
            else:
                running += 1
                values.append(running)
            continue

        value = evaluate(expression, symbols)
        running = value
        values.append(value)

    return values


def underlying(values):
    """The smallest of the four C# integer types that holds every value of an enum."""
    if not values:
        return "int"
    low, high = min(values), max(values)
    if low >= -2147483648 and high <= 2147483647:
        return "int"
    if low >= 0 and high <= 4294967295:
        return "uint"
    if low >= -9223372036854775808 and high <= 9223372036854775807:
        return "long"
    return "ulong"


# --- reading one header --------------------------------------------------------------------

# `const char *SDLCALL SDL_GetHint(...)` writes the star against SDLCALL with no space, so the
# space before it is optional. The audit against the Beef binding is what found that.
FUNCTION = re.compile(
    r"extern\s+SDL_DECLSPEC\s+(.+?)\s*SDLCALL\s+(\w+)\s*\(([^;{]*?)\)\s*;", re.S)
TYPEDEF_CALLBACK = re.compile(r"typedef\s+([^;{}]+?)\(\s*SDLCALL\s*\*\s*(\w+)\s*\)\s*\(([^;]*?)\)\s*;", re.S)
TYPEDEF_HANDLE = re.compile(r"typedef\s+(?:struct|union)\s+(\w+)\s*\*\s*(\w+)\s*;")
TYPEDEF_OPAQUE = re.compile(r"typedef\s+(?:struct|union)\s+(\w+)\s+(\w+)\s*;")
# `typedef void *SDL_EGLDisplay;` and `typedef SDL_AtomicInt SDL_TLSID;` are aliases too, so the
# base may carry stars and may be a type this binding declares rather than a primitive.
TYPEDEF_SCALAR = re.compile(r"typedef\s+((?:unsigned\s+|signed\s+)?\w+\s*\**)\s*(\w+)\s*;")
DEFINE = re.compile(r"^[ \t]*#[ \t]*define[ \t]+(\w+)(\([^)]*\))?[ \t]+(.+)$", re.M)


def brace_block(text, open_index):
    """From the '{' at open_index to its matching '}', as a (body, end) pair."""
    depth, index = 0, open_index
    while index < len(text):
        if text[index] == "{":
            depth += 1
        elif text[index] == "}":
            depth -= 1
            if depth == 0:
                return text[open_index + 1:index], index
        index += 1
    return "", len(text) - 1


def split_top(text, separator):
    parts, depth, current = [], 0, ""
    for character in text:
        if character in "([{":
            depth += 1
        elif character in ")]}":
            depth -= 1
        if character == separator and depth == 0:
            parts.append(current)
            current = ""
            continue
        current += character
    parts.append(current)
    return parts


class Header:
    def __init__(self, name, text):
        self.name = name
        self.text = text
        self.consts = []     # (name, c_expression, docs)
        self.strings = []    # (name, literal, docs)
        self.enums = []      # (name, [(member, c_expression, docs)], docs)
        self.records = []    # (kind, name, [(c_type, name, array)], docs)
        self.opaque = []     # (name, docs), a pointer in C: SDL_Window* is SDL_Window here
        self.handles = []    # (name, docs), already a pointer in C: typedef struct X *Y
        self.aliases = []    # (name, c_type)
        self.callbacks = []  # (name, return, params)
        self.functions = []  # (name, return, params, docs)
        self.skipped = []    # (what, why)


def resolve_conditionals(text):
    """#if blocks taken where the condition can be read, kept whole where it cannot.

    A declaration can sit inside a conditional, and the two cases want opposite treatment. A
    condition this can work out, `#if SDL_BYTEORDER == SDL_LIL_ENDIAN` or `#if 0`, is DECIDED:
    the branch not taken is dropped, because keeping both would declare SDL_AUDIO_S16 and
    SDL_PIXELFORMAT_RGBA32 twice. A condition it cannot, `#ifdef SDL_PLATFORM_WINDOWS`, is KEPT
    WHOLE, both branches, because a binding wants every platform's entry points and a P/Invoke
    for a function this platform's library does not have costs nothing until it is called.

    The engine's platforms are all little endian, so SDL_BYTEORDER is SDL_LIL_ENDIAN here. A big
    endian target would want this line changed and the binding regenerated.
    """
    endian = {"SDL_LIL_ENDIAN": 1234, "SDL_BIG_ENDIAN": 4321, "SDL_BYTEORDER": 1234,
              "SDL_FLOATWORDORDER": 1234}

    lines = text.split("\n")
    out, stack = [], []  # stack of: None for undecided, True/False for the live branch
    for line in lines:
        stripped = line.strip()
        directive = re.match(r"#\s*(if|ifdef|ifndef|elif|else|endif)\b(.*)$", stripped)
        blank = re.sub(r"[^\n]", " ", line)

        if directive is None:
            out.append(blank if any(state is False for state in stack) else line)
            continue

        keyword, rest = directive.group(1), directive.group(2).strip()
        if keyword in ("if", "ifdef", "ifndef"):
            state = None
            if keyword == "if" and "defined" not in rest:
                value = evaluate(rest, endian)
                state = None if value is None else bool(value)
            stack.append(state)
        elif keyword in ("else", "elif"):
            if stack:
                stack[-1] = None if stack[-1] is None else not stack[-1]
        elif keyword == "endif" and stack:
            stack.pop()

        out.append(blank)

    return "\n".join(out)


def parse_fields(header, owner, body):
    """One struct or union body as (c_type, name, array) triples, or None when it cannot read it.

    An anonymous struct or union inside the body (SDL_GamepadBinding has two) is LIFTED to a type
    of its own beside the parent, named <parent>_<field>, and the field takes that type: C# has no
    anonymous members, and a sibling type reads better than a nested one.
    """
    body = drop_comments(body)

    while True:
        inner = re.search(r"\b(struct|union)\s*\{", body)
        if inner is None:
            break

        inner_body, inner_end = brace_block(body, inner.end() - 1)
        tail = re.match(r"\s*(\w+)\s*;", body[inner_end + 1:])
        if tail is None:
            header.skipped.append((owner, "an anonymous member with no name"))
            return None

        lifted = "%s_%s" % (owner, tail.group(1))
        lifted_fields = parse_fields(header, lifted, inner_body)
        if lifted_fields is None:
            return None

        header.records.append((inner.group(1), lifted, lifted_fields, ""))
        body = (body[:inner.start()] + "%s %s;" % (lifted, tail.group(1))
                + body[inner_end + 1 + tail.end():])

    fields = []
    for part in split_top(body, ";"):
        part = " ".join(part.split())
        if not part:
            continue
        if ":" in part:
            header.skipped.append((owner, "a bitfield, which has no C# counterpart"))
            return None

        # R (*name)(args): a function pointer field.
        pointer = re.match(r"^(.*?)\(\s*SDLCALL\s*\*\s*(\w+)\s*\)\s*\((.*)\)$", part)
        if pointer:
            fields.append(("@fn:" + pointer.group(1) + "|" + pointer.group(3),
                           pointer.group(2), None))
            continue

        array = re.match(r"^(.*?)(\w+)\s*\[\s*([\w ]*)\s*\]$", part)
        if array:
            fields.append((array.group(1), array.group(2), array.group(3).strip()))
            continue

        # One type, then one or more declarators: `int x, y;` declares BOTH, and reading it as
        # one field is a structure that is the wrong size with nothing to say about it. SDL_Rect
        # is written that way, and its size is what caught this.
        pieces = split_top(part, ",")
        first = pieces[0].split()
        if len(first) < 2 or any("[" in piece for piece in pieces):
            header.skipped.append((owner, "a field shape the generator does not read: " + part))
            return None

        c_type = " ".join(first[:-1])
        for declarator in [first[-1]] + [piece.strip() for piece in pieces[1:]]:
            if not declarator:
                continue
            fields.append((c_type + "*" * declarator.count("*"), declarator.lstrip("*"), None))

    return fields


def read(name, raw):
    """One header, into the records above. Order inside a kind is the header's order."""
    header = Header(name, raw)
    # Same length as the original, so take_docs can still read `raw` at the same offsets. The
    # annotation macros are blanked here and not later, because SDL writes them AFTER the
    # declaration's closing parenthesis: `SDL_SetError(const char *fmt, ...)
    # SDL_PRINTF_VARARG_FUNC(1);`, and the parameter list cannot be found around one.
    text = resolve_conditionals(blank_comments(raw))
    text = NOISE_CALLS.sub(lambda m: " " * len(m.group(0)), text)
    claimed = []  # spans a later pass must not read again

    def claim(start, end):
        claimed.append((start, end))

    def is_claimed(position):
        return any(start <= position < end for start, end in claimed)

    # Enums, structs and unions first, so their bodies are not mistaken for anything else.
    for match in re.finditer(r"typedef\s+(enum|struct|union)\s*(\w*)\s*\{", text):
        body, end = brace_block(text, match.end() - 1)
        tail = re.match(r"\s*(\w+)\s*;", text[end + 1:])
        if tail is None:
            header.skipped.append((match.group(2) or "anonymous " + match.group(1),
                                   "no typedef name after the body"))
            claim(match.start(), end + 1)
            continue

        name_ = tail.group(1)
        docs = take_docs(raw, match.start())
        claim(match.start(), end + 1 + tail.end())

        if match.group(1) == "enum":
            members = []
            for part in split_top(drop_comments(body), ","):
                part = part.strip()
                if not part:
                    continue
                pieces = part.split("=", 1)
                members.append((pieces[0].strip(),
                                pieces[1].strip() if len(pieces) > 1 else None, ""))
            header.enums.append((name_, members, docs))
            continue

        fields = parse_fields(header, name_, body)
        if fields is None:
            continue

        header.records.append((match.group(1), name_, fields, docs))

    # The TWO STEP form: `struct SDL_Surface { ... };` and then
    # `typedef struct SDL_Surface SDL_Surface;` further down. The loop above only matches a
    # body the typedef itself carries, so without this the body is never read and the typedef
    # below is taken for an opaque handle: SDL_Surface and SDL_Texture are fully defined
    # structures that came out as handles, and nothing could read a surface's width.
    for match in re.finditer(r"^(struct|union)\s+(\w+)\s*\n?\s*\{", text, re.M):
        if is_claimed(match.start()):
            continue
        body, end = brace_block(text, text.index("{", match.start()))
        name_ = match.group(2)
        docs = take_docs(raw, match.start())
        claim(match.start(), end + 1)
        fields = parse_fields(header, name_, body)
        if fields is None:
            continue
        header.records.append((match.group(1), name_, fields, docs))

    for match in TYPEDEF_CALLBACK.finditer(text):
        if is_claimed(match.start()):
            continue
        header.callbacks.append((match.group(2), match.group(1), match.group(3)))
        claim(match.start(), match.end())

    # `typedef struct SDL_iconv_data_t *SDL_iconv_t;` is already a pointer, so this name stands
    # for the handle itself and absorbs no star. Scanned before the plain opaque form, which
    # would otherwise not match it at all and leave the type undeclared.
    for match in TYPEDEF_HANDLE.finditer(text):
        if is_claimed(match.start()):
            continue
        header.handles.append((match.group(2), take_docs(raw, match.start())))
        claim(match.start(), match.end())

    for match in TYPEDEF_OPAQUE.finditer(text):
        if is_claimed(match.start()):
            continue
        # `typedef struct X X;` after a body this header already read names that structure,
        # not a handle: declaring it again would hide the fields behind an opaque struct.
        if any(record[1] == match.group(2) for record in header.records):
            continue
        header.opaque.append((match.group(2), take_docs(raw, match.start())))
        claim(match.start(), match.end())

    for match in TYPEDEF_SCALAR.finditer(text):
        if is_claimed(match.start()):
            continue
        base = match.group(1).split()[-1]
        if base in ("struct", "union", "enum"):
            continue
        header.aliases.append((match.group(2), match.group(1)))
        claim(match.start(), match.end())

    for match in FUNCTION.finditer(text):
        header.functions.append((match.group(2), match.group(1), match.group(3),
                                 take_docs(raw, match.start())))
        claim(match.start(), match.end())

    # Defines last: the ones inside an enum body or a function-like macro are already claimed.
    joined = re.sub(r"\\\n", " ", text)
    for match in DEFINE.finditer(joined):
        name_, parameters, value = match.group(1), match.group(2), match.group(3).strip()
        if parameters is not None:
            # A function-like macro: kept so that a value which calls it can be worked out from
            # the body the header gives, rather than from one written out here.
            if name_ not in HEADER_MACROS:
                HEADER_MACROS[name_] = (
                    [p.strip() for p in parameters[1:-1].split(",") if p.strip()],
                    drop_comments(value).strip())
            continue
        if name_.endswith("_h_") or value.startswith("/*"):
            continue
        value = drop_comments(value).strip()
        if not value:
            continue
        string = re.match(r'^"(.*)"$', value)
        if string:
            header.strings.append((name_, string.group(1), ""))
            continue
        header.consts.append((name_, value, ""))

    return header


# --- writing C# ----------------------------------------------------------------------------

LIBRARY = "SDL3"


class Variadic(Exception):
    pass


def const_type(value, text):
    """The type a define gets. The header's own intent first, then the value's range."""
    if "UINT64_C" in text or re.search(r"[uU][lL][lL]\b", text):
        return "ulong" if value >= 0 else "long"
    if "SINT64_C" in text or re.search(r"\b\d+[lL][lL]\b", text):
        return "long"
    if re.search(r"\b(?:0[xX][0-9a-fA-F]+|\d+)[uU]\b", text) and 0 <= value <= 4294967295:
        return "uint"
    if -2147483648 <= value <= 2147483647:
        return "int"
    if 0 <= value <= 4294967295:
        return "uint"
    if -9223372036854775808 <= value <= 9223372036854775807:
        return "long"
    return "ulong"


def render_type(binding, c_type):
    """A type as C#, with a callback typedef becoming the function pointer it stands for.

    A star stays a star: `SDL_EventFilter *` is a pointer to a function pointer, which SDL uses
    to hand one back (SDL_GetEventFilter), and C# writes that as `delegate* unmanaged[Cdecl]<..>*`.
    """
    text = strip_noise(c_type).strip()
    bare = text.replace("*", "").replace("const", "").strip()
    if bare in binding.callbacks:
        return binding.callbacks[bare] + "*" * text.count("*")
    return binding.map_type(text)


def blittable(spelling):
    """A function pointer argument, made blittable.

    C# `bool` is NOT blittable, and an [UnmanagedCallersOnly] method may not use a type that
    is not: a callback type spelled with `bool` cannot be implemented in C# at all, which
    the runtime says as "Non-blittable parameter types are invalid for UnmanagedCallersOnly
    methods" the first time one is prepared. SDL's bool is one byte, so a function pointer
    says `byte` where a P/Invoke signature can say `bool` and carry
    [MarshalAs(UnmanagedType.U1)] beside it. A POINTER to one is blittable already and is
    left alone.
    """
    return "byte" if spelling == "bool" else spelling


def render_params(binding, text):
    """A C parameter list as (type, name, is_bool) triples."""
    text = drop_comments(strip_noise(text)).strip()
    if not text or text == "void":
        return []

    out = []
    for index, part in enumerate(split_top(text, ",")):
        part = " ".join(part.split())
        if not part:
            continue
        if part == "...":
            # C# cannot declare the arguments after a C format string. The fixed parameters are
            # declared and the rest is the caller's to format first; emit_signature says so at
            # the declaration. Calling a variadic C function with none of its variadic arguments
            # is what a C caller does too, so the ABI holds.
            continue

        pointer = re.match(r"^(.*?)\(\s*SDLCALL\s*\*\s*(\w*)\s*\)\s*\((.*)\)$", part)
        if pointer:
            inner = render_params(binding, pointer.group(3))
            arguments = ([blittable(t) for t, _, _ in inner]
                         + [blittable(render_type(binding, pointer.group(1)))])
            out.append(("delegate* unmanaged[Cdecl]<%s>" % ", ".join(arguments),
                        pointer.group(2) or "callback", False))
            continue

        array = re.match(r"^(.*?)(\w+)\s*\[\s*\w*\s*\]$", part)
        if array:
            out.append((render_type(binding, array.group(1)) + "*", array.group(2), False))
            continue

        words = part.split()
        if len(words) == 1 or words[-1].strip("*") in ("", "const"):
            out.append((render_type(binding, part), "arg%d" % index, part.strip() == "bool"))
            continue

        name = words[-1].lstrip("*")
        c_type = " ".join(words[:-1]) + "*" * words[-1].count("*")
        rendered = render_type(binding, c_type)
        out.append((rendered, name, rendered == "bool"))

    return out


def emit_signature(binding, name, c_return, c_params):
    returns = render_type(binding, c_return)
    params = render_params(binding, c_params)
    lines = []
    if "..." in c_params:
        lines.append(
            "    /* Variadic in C. The arguments after the format string cannot be declared in\n"
            "       C#, so the caller formats the text first and passes it as the format. */")
    lines.extend(["    [LibraryImport(LibraryName)]",
                  "    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]"])
    if returns == "bool":
        lines.append("    [return: MarshalAs(UnmanagedType.U1)]")

    rendered = []
    for type_, parameter, is_bool in params:
        prefix = "[MarshalAs(UnmanagedType.U1)] " if is_bool else ""
        rendered.append("%s%s %s" % (prefix, type_, member_name(parameter)))

    lines.append("    public static partial %s %s(%s);" % (returns, name, ", ".join(rendered)))
    return "\n".join(lines)


def emit_header(binding, header, symbols):
    """One header's C#, or None when there is nothing in it to emit."""
    types, body = [], []

    for name, docs in header.opaque + header.handles:
        if docs:
            types.append(docs)
        types.append(
            "/* An opaque SDL handle. A pointer in C, so a one field readonly struct here: the\n"
            "   same thing to the ABI, and ordinary safe code to hold.\n"
            "\n"
            "   CS0649 is off over the field because nothing in C# ever assigns it: the value\n"
            "   comes back from the library through the ABI. */\n"
            "#pragma warning disable CS0649\n"
            "public readonly struct %s : System.IEquatable<%s>\n"
            "{\n"
            "    private readonly nint m_handle;\n"
            "#pragma warning restore CS0649\n\n"
            "    public bool IsNull => m_handle == 0;\n\n"
            "    public bool Equals(%s other) => m_handle == other.m_handle;\n"
            "    public override bool Equals(object? obj) => obj is %s other && Equals(other);\n"
            "    public override int GetHashCode() => m_handle.GetHashCode();\n"
            "    public static bool operator ==(%s a, %s b) => a.Equals(b);\n"
            "    public static bool operator !=(%s a, %s b) => !a.Equals(b);\n"
            "}" % ((name,) * 8))

    for name, members, docs in header.enums:
        values = resolve_enum(members, symbols)
        if any(value is None for value in values):
            unknown = [member for (member, _, _), value in zip(members, values)
                       if value is None]
            header.skipped.append((name, "cannot work out " + ", ".join(unknown[:3])))
            continue

        rendered = []
        for (member, expression, _), value in zip(members, values):
            note = "" if expression is None else "  /* %s */" % " ".join(expression.split())
            rendered.append("    %s = %d,%s" % (member, value, note))

        if docs:
            types.append(docs)
        kind = underlying(values)
        types.append("public enum %s%s\n{\n%s\n}" % (
            name, "" if kind == "int" else " : " + kind, "\n".join(rendered)))

    for kind, name, fields, docs in header.records:
        lines, broken = [], False
        for c_type, field, array in fields:
            if c_type.startswith("@fn:"):
                returns, parameters = c_type[4:].split("|", 1)
                inner = render_params(binding, parameters)
                arguments = ([blittable(t) for t, _, _ in inner]
                              + [blittable(render_type(binding, returns))])
                lines.append("    public delegate* unmanaged[Cdecl]<%s> %s;" % (
                    ", ".join(arguments), member_name(field)))
                continue

            rendered = render_type(binding, c_type)
            if array is None:
                lines.append("    public %s %s;" % (rendered, member_name(field)))
                continue

            count = array if array.isdigit() else str(symbols.get(array, ""))
            if not count:
                broken = True
                break

            if rendered in FIXABLE:
                lines.append("    public fixed %s %s[%s];" % (rendered, member_name(field),
                                                              count))
                continue

            wrapper = binding.inline_arrays.get((rendered, count))
            if wrapper is None:
                wrapper = "%sArray%s" % (rendered, count)
                binding.inline_arrays[(rendered, count)] = wrapper
                types.append(
                    "/* %s %s[%s] in C: an inline array, since a C# `fixed` buffer only holds a\n"
                    "   primitive. */\n"
                    "[InlineArray(%s)]\npublic struct %s\n{\n    private %s m_element;\n}"
                    % (rendered, field, count, count, wrapper, rendered))
            lines.append("    public %s %s;" % (wrapper, member_name(field)))

        if broken:
            header.skipped.append((name, "an array length the generator cannot work out"))
            continue

        if docs:
            types.append(docs)
        layout = "Explicit" if kind == "union" else "Sequential"
        if kind == "union":
            lines = [line.replace("    public ", "    [FieldOffset(0)] public ")
                     for line in lines]
        types.append("[StructLayout(LayoutKind.%s)]\npublic unsafe struct %s\n{\n%s\n}" % (
            layout, name, "\n".join(lines)))

    for name, value, _ in header.strings:
        if name in CSHARP_KEYWORDS or name in binding.declared:
            continue
        binding.declared.add(name)
        body.append('    public const string %s = "%s";' % (name, value))

    for name, expression, _ in header.consts:
        # `#define true 1` is SDL's own C89 comfort, not API: every name SDL exports is prefixed.
        # The value still goes into the symbol table above, where an expression may want it.
        if name in CSHARP_KEYWORDS or name in binding.declared:
            continue
        value = symbols.get(name)
        if value is None:
            continue
        binding.declared.add(name)
        body.append("    public const %s %s = %s;  /* %s */" % (
            const_type(value, expression), name,
            hex(value) if "0x" in expression.lower() and value >= 0 else value,
            " ".join(expression.split())))

    for name, c_return, c_params, docs in header.functions:
        try:
            signature = emit_signature(binding, name, c_return, c_params)
        except Variadic:
            header.skipped.append((name, "variadic: C# cannot declare a C varargs import"))
            continue
        if docs:
            body.append(indent(docs, 4))
        body.append(signature)

    if not types and not body:
        return None

    out = ["// Generated from SDL3's %s.h by generate.py. Do not edit: edit the generator." % (
        header.name.replace("SDL_", "SDL_", 1)),
        "",
        "using System.Runtime.CompilerServices;",
        "using System.Runtime.InteropServices;",
        "",
        "namespace SDL3;",
        ""]
    out.extend(types)
    if body:
        out.append("")
        out.append("public static unsafe partial class SDL")
        out.append("{")
        out.append("\n\n".join(body))
        out.append("}")

    return "\n".join(out) + "\n"


# --- the run -------------------------------------------------------------------------------

def audit(beef_dir, emitted):
    """The Beef binding of these same headers is the oracle: what does it name that we do not?"""
    declared = set()
    if not os.path.isdir(beef_dir):
        return None

    for name in sorted(os.listdir(beef_dir)):
        if not name.endswith(".bf"):
            continue
        text = io.open(os.path.join(beef_dir, name), encoding="utf-8", errors="replace").read()
        declared.update(re.findall(r"extern\s+[\w\s*]*?\b(SDL_\w+|SDLK?_\w+)\s*\(", text))

    return sorted(declared - emitted)


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    include = sys.argv[1] if len(sys.argv) > 1 else os.path.join(
        here, "..", "SDL3-Beef", "dist", "SDL3-3.4.0", "include", "SDL3")
    out_dir = sys.argv[2] if len(sys.argv) > 2 else os.path.join(here, "src")

    headers = []
    for name in sorted(os.listdir(include)):
        if not name.endswith(".h") or name[:-2] in SKIP:
            continue
        text = io.open(os.path.join(include, name), encoding="utf-8", errors="replace").read()
        headers.append(read(name[:-2], text))

    binding = Binding()
    for header in headers:
        for name, _ in header.opaque:
            binding.opaque.add(name)
        for name, _ in header.handles:
            binding.known.add(name)
        for name, c_type in header.aliases:
            binding.aliases[name] = c_type
        for _, name, _, _ in header.records:
            binding.known.add(name)
        for name, _, _ in header.enums:
            binding.known.add(name)

    # A callback typedef's spelling needs the opaque set, so it is built once that is whole.
    for header in headers:
        for name, c_return, c_params in header.callbacks:
            try:
                inner = render_params(binding, c_params)
            except Variadic:
                continue
            arguments = ([blittable(t) for t, _, _ in inner]
                         + [blittable(render_type(binding, c_return))])
            binding.callbacks[name] = "delegate* unmanaged[Cdecl]<%s>" % ", ".join(arguments)

    # Constants, including every enum member, worked out together: one may name another, and a
    # header may name one declared later.
    symbols, pending = {}, []
    for header in headers:
        for name, expression, _ in header.consts:
            pending.append((name, expression))

    enums = [(name, members) for header in headers for name, members, _ in header.enums]

    for _ in range(12):
        progress, left = False, []
        for name, expression in pending:
            value = evaluate(expression, symbols)
            if value is None:
                left.append((name, expression))
            else:
                symbols[name] = value
                progress = True
        pending = left

        for _, members in enums:
            for (member, _, _), value in zip(members, resolve_enum(members, symbols)):
                if value is not None and symbols.get(member) != value:
                    symbols[member] = value
                    progress = True

        if not progress:
            break

    if not os.path.isdir(out_dir):
        os.makedirs(out_dir)

    written_aliases = set()
    aliases = ["// Generated by generate.py. Do not edit: edit the generator.",
               "//",
               "// A C typedef of an integer is an alias, not a new type, which is what the C#",
               "// alias says too. They are global so that every generated file sees them; a",
               "// consumer outside this assembly sees the underlying type in a signature.",
               ""]
    for header in headers:
        for name, c_type in header.aliases:
            # An alias of an alias is not legal C#, so the chain is followed here to whatever it
            # finally stands for: SDL_TLSID is SDL_AtomicInt, SDL_Keycode is uint.
            seen, base = set(), c_type
            while True:
                bare = base.replace("*", "").strip()
                # A name this generator maps itself ends the chain. SDL_WindowFlags is Uint64,
                # and following Uint64 through the `typedef unsigned int Uint64` that an #if for
                # a compiler without stdint.h also declares would make it 32 bits wide and
                # truncate every window flag above bit 31.
                if bare in PRIMITIVES or bare not in binding.aliases or bare in seen:
                    break
                seen.add(bare)
                base = binding.aliases[bare] + "*" * base.count("*")

            rendered = binding.map_type(base)
            # A name this generator maps on its own (Uint64, size_t) must not also become an
            # alias: the branch of a conditional an alias would be read from can be the wrong
            # one, and nothing refers to it anyway.
            if rendered == name or name in written_aliases or name in PRIMITIVES:
                continue
            written_aliases.add(name)
            unsafe = "unsafe " if "*" in rendered else ""

            # A using alias is read in the global namespace, not inside namespace SDL3, so a
            # type this binding declares has to be named in full: SDL_TLSID is SDL_AtomicInt.
            element = rendered.replace("*", "").strip()
            if element not in BUILTINS:
                rendered = "SDL3." + rendered

            aliases.append("global using %s%s = %s;" % (unsafe, name, rendered))
    io.open(os.path.join(out_dir, "Aliases.cs"), "w", encoding="utf-8", newline="\n").write(
        "\n".join(aliases) + "\n")

    io.open(os.path.join(out_dir, "SDL.cs"), "w", encoding="utf-8", newline="\n").write(
        "// Generated by generate.py. Do not edit: edit the generator.\n"
        "\n"
        "namespace SDL3;\n"
        "\n"
        "/* Every SDL function and constant, one partial file per header, as the C has them: a\n"
        "   consumer writes `using SDL3;` and `using static SDL3.SDL;` and then reads the same\n"
        "   way the Beef and the C do, SDL_Init(SDL_INIT_VIDEO).\n"
        "\n"
        "   The name is what the platform loader resolves: SDL3.dll beside the binary on\n"
        "   Windows, libSDL3.so on Linux. */\n"
        "public static unsafe partial class SDL\n"
        "{\n"
        "    private const string LibraryName = \"%s\";\n"
        "}\n" % LIBRARY)

    written, emitted, skipped = 0, set(), []
    for header in headers:
        text = emit_header(binding, header, symbols)
        for name, _, _, _ in header.functions:
            emitted.add(name)
        skipped.extend((header.name, what, why) for what, why in header.skipped)
        if text is None:
            continue
        io.open(os.path.join(out_dir, header.name + ".cs"), "w", encoding="utf-8",
                newline="\n").write(text)
        written += 1

    print("%d headers read, %d files written, %d functions, %d constants" % (
        len(headers), written, len(emitted), len(symbols)))
    print("%d declarations skipped:" % len(skipped))
    for where, what, why in skipped:
        print("  %-22s %-34s %s" % (where, what, why))

    missing = audit(os.path.join(here, "..", "SDL3-Beef", "src"), emitted)
    if missing is None:
        return
    print("%d functions the Beef binding declares and this does not:" % len(missing))
    for name in missing:
        print("  " + name)


if __name__ == "__main__":
    main()
