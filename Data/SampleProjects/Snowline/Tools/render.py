#!/usr/bin/env python3
"""render.py [--check | --draft] [--project <dir>] <Name> | ui/<Name>...: scripts/<Name>.cs.in, or a
screen ui/<Name>.xml (the engine GUI's), with {{Asset}} placeholders -> Snowline's
Code/Snowline/Snowline.Engine/<Name>.cs or Sources/<Name>.xml with the asset ids; the behaviours
are then built (the game's Engine part).

With no names, every behaviour template. A placeholder whose asset does not exist yet is a nil id
under --check (nothing written) and --draft (written: a fresh project's first pass, so the prefabs
and scenes find the behaviours' properties before the behaviours can name them). --stage <dir>
writes there instead of Sources/ (a screen, which asset_import then copies in), and --project <dir>
writes the code into another copy of the game.

A placeholder is the asset's name, prefixed by its kind where names are shared (a course's scene,
its thumbnail and its terrain textures; the Finish screen and the Finish prefab):
{{Scene:Meadow}}, {{GUI:Finish}}, {{Texture:Meadow}}, {{Prefab:GemSparkle}}; a sound is its bare
name, {{Pop}}. A behaviour names a screen as "{{{GUI:Hud}}}": the id in braces, the form the GUI's
screen stack takes.

WHAT THE PORT CHANGED. The game's classes were AngelScript and are C#, so a template is a `.cs.in`
and what it renders is a file the editor BUILDS rather than one it compiles on the way in: the check
at the end is `dotnet build` of Code/Snowline/Snowline.Engine/Snowline.Engine.csproj, where this
called `script_validate` over the MCP. The placeholder syntax is the game's own and is unchanged.
"""
import glob, os, re, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from snowgen import assets, NIL

SOURCES = os.path.join(os.path.dirname(HERE), "Sources")

# By name, prefixed by kind where names are shared.
PREFIX = {"PrefabDocument": "Prefab:", "AnimationClipAsset": "Clip:", "SceneDocument": "Scene:",
          "GuiDocumentAsset": "GUI:", "TextureAsset": "Texture:"}


def project_file(root, file_name):
    """The project's copy of `file_name` under `root`, in its group's folder; `root` itself for one
    not imported yet."""
    found = [os.path.join(d, file_name) for d, _, files in os.walk(root) if file_name in files]
    return found[0] if found else os.path.join(root, file_name)


def main():
    args = sys.argv[1:]
    check = "--check" in args
    draft = "--draft" in args
    stage = args[args.index("--stage") + 1] if "--stage" in args else None
    root = args[args.index("--project") + 1] if "--project" in args else os.path.dirname(HERE)
    code = os.path.join(root, "Code", "Snowline", "Snowline.Engine")
    project = os.path.join(code, "Snowline.Engine.csproj")

    flags = ("--check", "--draft", "--stage", "--project")
    names = [a for i, a in enumerate(args)
             if a not in flags and not (i > 0 and args[i - 1] in ("--stage", "--project"))]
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

    built_any = False
    for name in names:
        # A screen is named ui/<Name>: Finish is a behaviour and a screen both.
        ui = name.startswith("ui/")
        if ui:
            name = name[3:]
        source = os.path.join(HERE, "ui" if ui else "scripts",
                              name + (".xml" if ui else ".cs.in"))
        text = re.sub(r"\{\{([^{}]+)\}\}", resolve, open(source, encoding="utf-8").read())
        if check:
            continue

        if ui:
            out = os.path.join(stage, name + ".xml") if stage \
                else project_file(SOURCES, name + ".xml")
        else:
            out = os.path.join(code, name + ".cs")
            built_any = True
        with open(out, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text)

    print("%s %d file(s)" % ("checked" if check else "wrote", len(names)))
    for key in sorted(set(missing)):
        print("   nil id:", key)

    if check or not built_any:
        return 1 if (check and missing) else 0

    built = subprocess.run(["dotnet", "build", project, "--nologo",
                            "-p:UseSharedCompilation=false"],
                           capture_output=True, text=True)
    for line in built.stdout.splitlines():
        if ("error" in line) or ("Build succeeded" in line) or ("Warning(s)" in line):
            print("   ", line.strip())
    return built.returncode


if __name__ == "__main__":
    sys.exit(main())
