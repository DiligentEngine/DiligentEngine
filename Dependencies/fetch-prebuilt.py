#!/usr/bin/env python3
"""The native libraries the engine takes prebuilt, from their own releases, for one platform.

  python3 Dependencies/fetch-prebuilt.py linux-x64|win-x64

wgpu-native, DirectXShaderCompiler and (on Windows) SDL3 are not built here: their projects publish
release builds, and the bindings' projects name where in dist/ each library is found
(NativeRuntimeLibrary). This puts each one there, at the version its PROVENANCE.md records, so a
machine or a CI runner that has only the checkout can build and pack. Linux builds SDL3 from the
vendored source with the other shared libraries (build-shared.sh).

An archive is found by file name inside the download rather than by its folder, so a release that
moves its files about does not break the fetch, and a file already in place is left alone.
"""
import io, os, sys, tarfile, urllib.request, zipfile

HERE = os.path.dirname(os.path.abspath(__file__))

WGPU = "https://github.com/gfx-rs/wgpu-native/releases/download/v29.0.1.1/"
DXC = "https://github.com/microsoft/DirectXShaderCompiler/releases/download/v1.9.2602/"
SDL = "https://github.com/libsdl-org/SDL/releases/download/release-3.4.0/"

# platform: [(download url, {file name in the archive: destination under Dependencies})]
FILES = {
    "linux-x64": [
        (WGPU + "wgpu-linux-x86_64-release.zip",
         {"libwgpu_native.so": "wgpu-Net/dist/lib/linux-x64/libwgpu_native.so"}),
        (DXC + "linux_dxc_2026_02_20.x86_64.tar.gz",
         {"libdxcompiler.so": "Dxc-Net/dist/lib/linux-x64/libdxcompiler.so",
          "libdxil.so": "Dxc-Net/dist/lib/linux-x64/libdxil.so"}),
    ],
    "win-x64": [
        (WGPU + "wgpu-windows-x86_64-msvc-release.zip",
         {"wgpu_native.dll": "wgpu-Net/dist/lib/x64/wgpu_native.dll",
          "wgpu_native.dll.lib": "wgpu-Net/dist/lib/x64/wgpu_native.dll.lib"}),
        (DXC + "dxc_2026_02_20.zip",
         {"bin/x64/dxcompiler.dll": "Dxc-Net/dist/bin/x64/dxcompiler.dll",
          "bin/x64/dxil.dll": "Dxc-Net/dist/bin/x64/dxil.dll"}),
        (SDL + "SDL3-devel-3.4.0-VC.zip",
         {"lib/x64/SDL3.dll": "SDL3-Net/dist/SDL3-3.4.0/lib/x64/SDL3.dll"}),
    ],
}


def members(data, url):
    """(name, bytes) for every file in a zip or a tar.gz."""
    if url.endswith(".zip"):
        with zipfile.ZipFile(io.BytesIO(data)) as archive:
            for info in archive.infolist():
                if not info.is_dir():
                    yield info.filename, archive.read(info)
    else:
        with tarfile.open(fileobj=io.BytesIO(data), mode="r:gz") as archive:
            for info in archive.getmembers():
                if info.isfile():
                    yield info.name, archive.extractfile(info).read()


def main():
    if len(sys.argv) != 2 or sys.argv[1] not in FILES:
        sys.exit(f"usage: fetch-prebuilt.py {'|'.join(FILES)}")

    for url, wanted in FILES[sys.argv[1]]:
        missing = {k: v for k, v in wanted.items() if not os.path.exists(os.path.join(HERE, v))}
        if not missing:
            print(f"have {', '.join(wanted.values())}")
            continue
        print(f"fetching {url}", flush=True)
        with urllib.request.urlopen(url) as response:
            data = response.read()
        for name, content in members(data, url):
            # A suffix match on whole path segments: "bin/x64/dxil.dll" matches
            # "dxc/bin/x64/dxil.dll", never "arm64/dxil.dll".
            for suffix, destination in list(missing.items()):
                if name == suffix or name.endswith("/" + suffix):
                    path = os.path.join(HERE, destination)
                    os.makedirs(os.path.dirname(path), exist_ok=True)
                    with open(path, "wb") as out:
                        out.write(content)
                    print(f"  {name} -> {destination}")
                    del missing[suffix]
        if missing:
            sys.exit(f"{url} has no {', '.join(missing)}")


if __name__ == "__main__":
    main()
