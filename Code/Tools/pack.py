#!/usr/bin/env python3
"""The engine's packages, into a local folder feed.

  python3 Code/Tools/pack.py [--feed <dir>] [--release]

Packs every library in Code/DiligentEngine.slnx (the engine, the official plugins, the bindings,
the editor's libraries and the meta-packages; executables are never packages) in Release, into
the feed folder, which defaults to Bin/packages. A project names that folder as a package source
in its NuGet.config and restores from it like any other feed.

THE VERSION. The number is the engine's (VersionPrefix in Code/Directory.Build.props). Between
releases it carries a prerelease label, dev.<N> with N the commit count of HEAD, so every commit
packs to a newer version than the one before it and a project restores the newest (with a UTC
time after it in a tree with uncommitted changes; engine_version.py says why).

--release packs the version a release of this source names (engine_version.release_version: the
plain number, or the number with the engine's label), and fails when a binding's library for any
platform it names is missing, which a pack on one machine always is: a release is packed by CI,
where every platform's libraries have been built.
"""
import argparse, os, subprocess, sys

import engine_version

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SOLUTION = os.path.join(ROOT, "Code", "DiligentEngine.slnx")


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--feed", default=os.path.join(ROOT, "Bin", "packages"))
    parser.add_argument("--release", action="store_true",
                        help="pack the release version, with every platform's native libraries")
    options = parser.parse_args()

    feed = os.path.abspath(options.feed)
    os.makedirs(feed, exist_ok=True)

    command = ["dotnet", "pack", SOLUTION, "-c", "Release", "-o", feed, "-m:4", "-nologo",
               "-v:minimal"]
    if options.release:
        suffix = engine_version.suffix()
        command += [f"-p:VersionSuffix={suffix}", "-p:DiligentPackRequiresEveryNative=true"]
        label = f"release {engine_version.release_version()}"
    else:
        suffix = engine_version.dev_suffix()
        command += [f"-p:VersionSuffix={suffix}"]
        label = suffix

    print(f"packing {label} into {feed}", flush=True)
    result = subprocess.run(command)
    if result.returncode != 0:
        sys.exit(result.returncode)


if __name__ == "__main__":
    main()
