"""The engine's version as a release names it, for the packers (pack.py, pack-release.py).

THE NUMBER is VersionPrefix in Code/Directory.Build.props, which every assembly is stamped with;
THE LABEL is EngineVersion.Label in the engine's version file. What a release is follows from
the label:

    ""      a final release:     0.1.0
    "dev"   a build between:     0.1.0-dev.<N>, N the commit count of HEAD
    "beta"  a pre-release:       0.1.0-beta

A tree with changes git has not committed adds .<UTC time> to a dev version: NuGet caches a
package by its id and version forever, so two different packs under one version would leave every
machine that restored the first one still using it.
"""
import datetime, os, re, subprocess

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
BUILD_PROPS = os.path.join(ROOT, "Code", "Directory.Build.props")
VERSION_FILE = os.path.join(ROOT, "Code", "Engine", "Diligent.Engine.Project", "EngineVersion.cs")
DEV_LABEL = "dev"


def git(*args):
    return subprocess.run(["git", "-C", ROOT, *args], check=True, capture_output=True,
                          text=True).stdout.strip()


def _read(path):
    with open(path, encoding="utf-8") as file:
        return file.read()


def number():
    """VersionPrefix: "major.minor.patch"."""
    found = re.search(r"<VersionPrefix>([^<]+)</VersionPrefix>", _read(BUILD_PROPS))
    if not found:
        raise SystemExit(f"no VersionPrefix in {BUILD_PROPS}")
    return found.group(1).strip()


def label():
    """EngineVersion.Label: empty for a final release."""
    found = re.search(r'public const string Label = "([^"]*)";', _read(VERSION_FILE))
    if not found:
        raise SystemExit(f"no Label constant in {VERSION_FILE}")
    return found.group(1)


def dotnet():
    """The .NET a game targets ("11.0"), from the engine's TargetFramework."""
    found = re.search(r"<TargetFramework>net([^<]+)</TargetFramework>", _read(BUILD_PROPS))
    return found.group(1).strip() if found else ""


def dev_suffix():
    suffix = f"{DEV_LABEL}.{git('rev-list', '--count', 'HEAD')}"
    if git("status", "--porcelain", "--untracked-files=no"):
        suffix += "." + datetime.datetime.now(datetime.timezone.utc).strftime("%Y%m%d%H%M%S")
    return suffix


def suffix():
    """What follows the number in the version a release of this source packs at; empty for a
    final release."""
    name = label()
    return dev_suffix() if name == DEV_LABEL else name


def release_version():
    """The version a release of this source packs and tags at."""
    after = suffix()
    return f"{number()}-{after}" if after else number()
