#!/usr/bin/env python3
"""render.py [--check | --draft] [--project <dir>] [<Name> ...]: scripts/<Name>.cs.in, with
{{Type:Name}} placeholders -> Masquerade's Code/Masquerade/Masquerade.Engine/<Name>.cs with the
asset ids; the behaviours are then built (the game's Engine part).

With no names, every behaviour template. A placeholder whose asset does not exist yet is a nil id
under --check (nothing written) and --draft (written: a fresh project's first pass, so the prefabs
and scenes find the behaviours' properties before the game can name the scenes), and --project
<dir> writes the code into another copy of the game.

A placeholder is the asset's name prefixed by its kind: {{Scene:Palace}}, {{GUI:Hud}},
{{Audio:Waltz}}, {{Texture:PortraitGownRose}}. A behaviour names a screen or a picture as
"{{{GUI:Hud}}}": the id in braces, the form the GUI's screen stack and an Image take. The rest
take their assets as behaviour properties, which maps.py sets.

WHAT THE PORT CHANGED. The game's classes were AngelScript and are C#, so a template is a `.cs.in`
and what it renders is a file the editor BUILDS rather than one it compiles on the way in: the check
at the end is `dotnet build` of Code/Masquerade/Masquerade.Engine/Masquerade.Engine.csproj, where
importscripts.py filled the same placeholders into the scripts it imported.
"""
import glob, os, re, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from scenegen import assets, NIL

PREFIX = {"SceneDocument": "Scene:", "GuiDocumentAsset": "GUI:", "AudioClipAsset": "Audio:",
          "TextureAsset": "Texture:"}


def main():
    args = sys.argv[1:]
    check = "--check" in args
    draft = "--draft" in args
    root = args[args.index("--project") + 1] if "--project" in args else os.path.dirname(HERE)
    code = os.path.join(root, "Code", "Masquerade", "Masquerade.Engine")
    project = os.path.join(code, "Masquerade.Engine.csproj")

    flags = ("--check", "--draft", "--project")
    names = [a for i, a in enumerate(args)
             if a not in flags and not (i > 0 and args[i - 1] == "--project")]
    if not names:
        names = sorted(os.path.basename(p)[:-len(".cs.in")]
                       for p in glob.glob(os.path.join(HERE, "scripts", "*.cs.in")))

    ids, ambiguous = {}, set()
    for a in assets():
        if a["type"] not in PREFIX:
            continue
        key = PREFIX[a["type"]] + a["name"]
        if key in ids:
            ambiguous.add(key)
        ids[key] = a["guid"]

    missing = []

    def resolve(match):
        key = match.group(1)
        if key in ambiguous:
            raise SystemExit("{{%s}} names more than one asset" % key)
        if key not in ids:
            missing.append(key)
            if not (check or draft):
                raise SystemExit("{{%s}} names no asset; --draft writes a nil id for it" % key)
            return NIL
        return ids[key]

    for name in names:
        source = os.path.join(HERE, "scripts", name + ".cs.in")
        text = re.sub(r"\{\{([^{}]+)\}\}", resolve, open(source, encoding="utf-8").read())
        if check:
            continue
        with open(os.path.join(code, name + ".cs"), "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text)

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
