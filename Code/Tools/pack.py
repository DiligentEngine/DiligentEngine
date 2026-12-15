#!/usr/bin/env python3
"""The engine's packages, into a local folder feed.

  python3 Code/Tools/pack.py [--feed <dir>] [--release]

Packs every library in Code/DiligentEngine.slnx (the engine, the official plugins, the bindings,
the editor's libraries and the meta-packages; executables are never packages) in Release, into
the feed folder, which defaults to Bin/packages. A project names that folder as a package source
in its NuGet.config and restores from it like any other feed.

THE VERSION. The number is the engine's (VersionPrefix in Code/Directory.Build.props). Between
releases it carries a prerelease label, dev.<N> with N the commit count of HEAD, so every commit
packs to a newer version than the one before it and a project restores the newest. A tree with
changes git has not committed packs as dev.<N>.<UTC time>: NuGet caches a package by its id and
version forever, so two different packs under one version would leave every machine that had
restored the first one still using it.

--release packs the plain number, and fails when a binding's library for any platform it names is
missing, which a pack on one machine always is: a release is packed by CI, where every
platform's libraries have been built.
"""
import argparse, datetime, os, subprocess, sys

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SOLUTION = os.path.join(ROOT, "Code", "DiligentEngine.slnx")


def git(*args):
    return subprocess.run(["git", "-C", ROOT, *args], check=True, capture_output=True,
                          text=True).stdout.strip()


def dev_suffix():
    suffix = f"dev.{git('rev-list', '--count', 'HEAD')}"
    if git("status", "--porcelain", "--untracked-files=no"):
        suffix += "." + datetime.datetime.now(datetime.timezone.utc).strftime("%Y%m%d%H%M%S")
    return suffix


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
        command += ["-p:VersionSuffix=", "-p:DiligentPackRequiresEveryNative=true"]
        label = "release"
    else:
        suffix = dev_suffix()
        command += [f"-p:VersionSuffix={suffix}"]
        label = suffix

    print(f"packing {label} into {feed}", flush=True)
    result = subprocess.run(command)
    if result.returncode != 0:
        sys.exit(result.returncode)


if __name__ == "__main__":
    main()
