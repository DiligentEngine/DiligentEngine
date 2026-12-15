#!/usr/bin/env python3
"""behaviors.py <project>: the gallery's camera behaviour, its lesson rows filled in from
lessons.py, written to <project>/Code/Gallery/Gallery.Engine/Behaviors.cs.

This takes the place of the script half of ui.py: the engine has no scripting, so the camera is a
C# behaviour class the editor builds and registers when the project opens. The template is
behaviors/Gallery.cs.in and `// WIRE` in it is replaced by one Row call per lesson, as the
script's {{WIRE}} and {{HANDLERS}} were.
"""
import os, sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from lessons import LESSONS, shader_file


def cs_text(s):
    return s.replace("\\", "\\\\").replace('"', '\\"')


def behaviour():
    template = open(os.path.join(HERE, "behaviors", "Gallery.cs.in"), encoding="utf-8").read()
    rows = "\n".join(
        '            Row(gui, "lesson-%d", %d, "%s", "%s", "Sources/Shaders/%s");'
        % (l["n"], l["n"], cs_text(l["title"]), cs_text(l["summary"]), shader_file(l))
        for l in LESSONS)
    # The first row keeps the template's indentation (the marker sits at it); the rest carry
    # their own, so a generated block reads as hand written.
    return template.replace("// WIRE", rows.lstrip())


if __name__ == "__main__":
    project = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "..")
    out = os.path.join(project, "Code", "Gallery", "Gallery.Engine")
    os.makedirs(out, exist_ok=True)
    path = os.path.join(out, "Behaviors.cs")
    open(path, "w", encoding="utf-8", newline="\n").write(behaviour())
    print("wrote %s (%d lessons)" % (path, len(LESSONS)))
