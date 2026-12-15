#!/usr/bin/env python3
"""render.py [--check | --draft] [<Name>...]: scripts/<Name>.cs.in with {{Asset}} placeholders ->
PaperKid's Code/PaperKid/PaperKid.Engine/<Name>.cs with the asset ids, then a build of the
game's Engine part.

With no names, every template. A placeholder whose asset does not exist yet is a nil id under
--check (nothing written) and --draft (written: a fresh project's first pass, so the kit's prefabs
find the behaviours' properties before the behaviours can name the prefabs).

WHAT THE PORT CHANGED. The game's classes were AngelScript and are C#, so a template is a `.cs.in`
and what it renders is a file the editor BUILDS rather than one it compiles on the way in: the check
at the end is `dotnet build` of Code/PaperKid/PaperKid.Engine/PaperKid.Engine.csproj, where the
Beef called `script_validate` over the MCP. The placeholder syntax is the game's own and is
unchanged, braced ids and all.

A NAME SEVERAL ASSETS ANSWER TO IS REFUSED rather than guessed at (each model brings a Walk clip):
such an asset is a behaviour property, set where the prefab or the scene is built. The port's own
pass over Sky Hopper found what guessing costs, a hero running with the skull's idle, so this
keeps the rule the Beef had.
"""
import glob, os, re, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from pkgen import assets, NIL

# The project written into: the one these tools sit in, or `--project <dir>` for a copy built
# elsewhere (a rebuild of the game into a fresh project is exactly that).
def code_root(argv):
    if "--project" in argv:
        return os.path.join(argv[argv.index("--project") + 1], "Code", "PaperKid",
                            "PaperKid.Engine")
    return os.path.join(os.path.dirname(HERE), "Code", "PaperKid", "PaperKid.Engine")

# By name; a prefab sharing a behaviour's name is written {{Prefab:Name}}, and an animation clip
# {{Clip:Name}} (the kid's Ride and Throw clips beside the throw's sound).
PREFIX = {"PrefabDocument": "Prefab:", "AnimationClipAsset": "Clip:"}


def main():
    check = "--check" in sys.argv
    draft = "--draft" in sys.argv
    code = code_root(sys.argv)
    project = os.path.join(code, "PaperKid.Engine.csproj")
    skip = {"--project"}
    names = [a for i, a in enumerate(sys.argv[1:], 1)
             if not a.startswith("--") and sys.argv[i - 1] not in skip]
    if not names:
        names = sorted(os.path.basename(p)[:-len(".cs.in")]
                       for p in glob.glob(os.path.join(HERE, "scripts", "*.cs.in")))

    ids, ambiguous = {}, set()
    for a in assets():
        key = PREFIX.get(a["type"], "") + a["name"]
        if key in ids:
            ambiguous.add(key)
        ids[key] = a["guid"]

    missing = []

    def resolve(match):
        key = match.group(1)
        if key in ambiguous:
            raise SystemExit("{{%s}} names more than one asset; make it a behaviour property" % key)
        if key not in ids:
            missing.append(key)
            if not (check or draft):
                raise SystemExit("{{%s}} names no asset; --draft writes a nil id for it" % key)
            return NIL
        return ids[key]

    for name in names:
        text = open(os.path.join(HERE, "scripts", name + ".cs.in"), encoding="utf-8").read()

        # A name starts with a word character, so "{{{Title}}}" (a GUI document, wanted braced)
        # keeps its outer braces: "{<id>}".
        text = re.sub(r"\{\{(\w[^{}]*)\}\}", resolve, text)
        if not check:
            with open(os.path.join(code, name + ".cs"), "w", encoding="utf-8",
                      newline="\n") as out:
                out.write(text)

    print("%s %d file(s)" % ("checked" if check else "wrote", len(names)))
    for key in sorted(set(missing)):
        print("   nil id:", key)

    if check:
        return 1 if missing else 0

    built = subprocess.run(["dotnet", "build", project, "--nologo",
                            "-p:UseSharedCompilation=false"],
                           capture_output=True, text=True)
    for line in built.stdout.splitlines():
        if ("error" in line) or ("Build succeeded" in line) or ("Warning(s)" in line):
            print("   ", line.strip())
    return built.returncode


if __name__ == "__main__":
    sys.exit(main())
