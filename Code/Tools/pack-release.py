#!/usr/bin/env python3
"""The editor and the launcher of a release, packed for one platform.

  python3 Code/Tools/pack-release.py --rid <linux-x64|win-x64> [--out <dir>] [--only editor|launcher]
                                     [--version <version>] [--build-number <n>]

Publishes each in Release for the runtime given and zips it into the output folder (Bin/release
by default), named for the release's version and the platform:

  diligent-editor-<version>-<platform>.zip    the editor, self-contained, with the engine's data
                                              and the official plugins' files beside it
  editors-<platform>.json                     the index the launcher reads to offer that zip
  diligent-launcher-<version>-<platform>.zip  the launcher, NativeAOT, with the data its window
                                              reads

THE EDITOR'S FOLDER is what the launcher unpacks into <user-data>/Diligent/Editors/<version>/:
the published executable and its libraries, editor.json (what the editor is, which the launcher
and every editor read), and Data/ holding the engine's data (Branding, Editor, Engine, Templates),
the distribution marker, and each official plugin's Plugin.xml and Data/ under Plugins/<id>/,
where a binary with no checkout finds them (PluginPackages). Debug symbols and the assemblies'
documentation files are left out.

THE VERSION is the one a release of this source names (engine_version.release_version), unless
--version gives it; the engine's packages are packed at the same version, which editor.json names
so a game made for this editor restores them. The native libraries the bindings load must be in
place first (Dependencies/build-shared, fetch-prebuilt.py), as for any build.
"""
import argparse, datetime, hashlib, json, os, re, shutil, subprocess, sys, zipfile

import engine_version

ROOT = engine_version.ROOT
CODE = os.path.join(ROOT, "Code")
DATA = os.path.join(ROOT, "Data")
PLUGINS = os.path.join(CODE, "Plugins")

PLATFORMS = {"linux-x64": "Linux64", "win-x64": "Win64"}

# The engine's data a host reads. Samples, SampleProjects and Tests are the checkout's own.
EDITOR_DATA = ["Branding", "Editor", "Engine", "Templates"]
LAUNCHER_DATA = ["Branding", "Editor", "Engine"]
DATA_ROOT_MARKER = ".dataroot"
DISTRIBUTION_MARKER = ".distribution"
DISTRIBUTION_PLUGINS = "Plugins"


def run(command):
    print("+ " + " ".join(command), flush=True)
    result = subprocess.run(command)
    if result.returncode != 0:
        sys.exit(result.returncode)


def publish(project, rid, target, self_contained):
    command = ["dotnet", "publish", os.path.join(CODE, project), "-c", "Release", "-r", rid,
               "-o", target, "-m:4", "-nologo", "-v:minimal"]
    if self_contained:
        command.append("--self-contained")
    run(command)


def strip_symbols(folder):
    """Debug symbols, and the documentation file beside each assembly, out of a published folder."""
    for name in os.listdir(folder):
        path = os.path.join(folder, name)
        stem, extension = os.path.splitext(name)
        documentation = (extension == ".xml"
                         and os.path.exists(os.path.join(folder, stem + ".dll")))
        if extension in (".pdb", ".dbg") or documentation:
            os.remove(path)


def copy_data(target, folders):
    data = os.path.join(target, "Data")
    os.makedirs(data, exist_ok=True)
    shutil.copy2(os.path.join(DATA, DATA_ROOT_MARKER), data)
    for folder in folders:
        shutil.copytree(os.path.join(DATA, folder), os.path.join(data, folder))
    return data


def plugin_id(manifest):
    with open(manifest, encoding="utf-8") as file:
        found = re.search(r'<string name="id">([^<]+)</string>', file.read())
    if not found:
        sys.exit(f"no id in {manifest}")
    return found.group(1)


def copy_plugins(data):
    """Each official plugin's manifest and Data/ under Data/Plugins/<id>/."""
    ids = []
    for name in sorted(os.listdir(PLUGINS)):
        manifest = os.path.join(PLUGINS, name, "Plugin.xml")
        if not os.path.isfile(manifest):
            continue
        identifier = plugin_id(manifest)
        folder = os.path.join(data, DISTRIBUTION_PLUGINS, identifier)
        os.makedirs(folder)
        shutil.copy2(manifest, folder)
        plugin_data = os.path.join(PLUGINS, name, "Data")
        if os.path.isdir(plugin_data):
            shutil.copytree(plugin_data, os.path.join(folder, "Data"))
        ids.append(identifier)
    with open(os.path.join(data, DISTRIBUTION_MARKER), "w", encoding="utf-8") as file:
        file.write("An editor distribution: the official plugins' files are under Plugins/.\n")
    return ids


def zip_folder(folder, archive):
    """`folder`'s contents at the zip's root, each file's Unix mode kept (the launcher's unpack
    restores them, so the executables run)."""
    unpacked = 0
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as zipped:
        for directory, folders, files in os.walk(folder):
            folders.sort()
            for name in sorted(files):
                path = os.path.join(directory, name)
                zipped.write(path, os.path.relpath(path, folder).replace(os.sep, "/"))
                unpacked += os.path.getsize(path)
    return unpacked


def sha256(path):
    digest = hashlib.sha256()
    with open(path, "rb") as file:
        for block in iter(lambda: file.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest()


def write_json(path, value):
    with open(path, "w", encoding="utf-8", newline="\n") as file:
        json.dump(value, file, indent=2)
        file.write("\n")


def pack_editor(rid, platform, version, build_number, work, out):
    number = engine_version.number()
    label = engine_version.label()
    folder = os.path.join(work, "editor")
    publish(os.path.join("Tools", "Diligent.Tools.Editor"), rid, folder, True)
    strip_symbols(folder)
    data = copy_data(folder, EDITOR_DATA)
    ids = copy_plugins(data)
    print(f"plugins: {', '.join(ids)}", flush=True)

    write_json(os.path.join(folder, "editor.json"), {
        "version": number,
        "label": label,
        "display": version,
        "buildNumber": build_number,
        "platform": platform,
        "created": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "dotnet": engine_version.dotnet(),
        "packages": version,
    })

    archive = f"diligent-editor-{version}-{platform.lower()}.zip"
    path = os.path.join(out, archive)
    unpacked = zip_folder(folder, path)
    write_json(os.path.join(out, f"editors-{platform.lower()}.json"), {
        "version": number,
        "label": label,
        "display": version,
        "platform": platform,
        "archive": archive,
        "sha256": sha256(path),
        "size": os.path.getsize(path),
        "unpackedSize": unpacked,
    })
    print(f"{archive}: {os.path.getsize(path)} bytes, {unpacked} unpacked", flush=True)


def pack_launcher(rid, platform, version, work, out):
    folder = os.path.join(work, "launcher")
    publish(os.path.join("Tools", "Diligent.Tools.Launcher"), rid, folder, False)
    strip_symbols(folder)
    copy_data(folder, LAUNCHER_DATA)
    archive = f"diligent-launcher-{version}-{platform.lower()}.zip"
    path = os.path.join(out, archive)
    unpacked = zip_folder(folder, path)
    print(f"{archive}: {os.path.getsize(path)} bytes, {unpacked} unpacked", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--rid", required=True, choices=sorted(PLATFORMS))
    parser.add_argument("--out", default=os.path.join(ROOT, "Bin", "release"))
    parser.add_argument("--only", choices=["editor", "launcher"])
    parser.add_argument("--version", help="the release's version (default: this source's)")
    parser.add_argument("--build-number", type=int, default=0)
    options = parser.parse_args()

    platform = PLATFORMS[options.rid]
    version = options.version or engine_version.release_version()
    out = os.path.abspath(options.out)
    work = os.path.join(out, f"work-{options.rid}")
    if os.path.isdir(work):
        shutil.rmtree(work)
    os.makedirs(work)
    print(f"packing {version} for {platform} into {out}", flush=True)

    if options.only in (None, "editor"):
        pack_editor(options.rid, platform, version, options.build_number, work, out)
    if options.only in (None, "launcher"):
        pack_launcher(options.rid, platform, version, work, out)
    shutil.rmtree(work)


if __name__ == "__main__":
    main()
