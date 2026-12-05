# Builds each native binding as a SHARED library, for the host that cannot link an archive.
#
# The Windows counterpart of build-shared.sh, which carries the full reasoning. In short: the
# editor runs on CoreCLR, which loads native code and cannot link it, so every binding it calls
# has to exist as a .dll. The archives the build-native scripts already produce stay as they are
# for the NativeAOT player, for wasm and for Android. See PORT_STATUS decision 17.
#
# The table is the manifest, and it is the same table as the shell script's: a dependency, the
# directory its CMake lives in, the target, the file that comes out, and any flags it needs. The
# C# bindings name the same files.
#
#   .\build-shared.ps1                 every dependency, Release
#   .\build-shared.ps1 zlib-Beef       one of them
#   .\build-shared.ps1 -WithDebug      Release and Debug both
#   .\build-shared.ps1 -Clean          remove the shared build trees
#
# Needs cmake and ninja on PATH, from a Developer Command Prompt or with the MSVC environment
# already set: these configure with Ninja, as the shell script does, so the output lands in one
# place rather than under a per-configuration folder.

[CmdletBinding()]
param(
    [string] $Only = "",
    [switch] $WithDebug,
    [switch] $Clean
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$bindings = @(
    @{ Dependency = "AngelScript-Beef";      Source = ".";                  Target = "angelscript_beef";     Output = "angelscript_beef" }
    @{ Dependency = "astcenc-Beef";          Source = ".";                  Target = "astcenc";              Output = "astcenc" }
    @{ Dependency = "bc7enc-Beef";           Source = "bc7enc-c";           Target = "bc7enc-c";             Output = "bc7enc-c" }
    @{ Dependency = "bcdec-Beef";            Source = "bcdec-c";            Target = "bcdec-c";              Output = "bcdec-c" }
    @{ Dependency = "cgltf-Beef";            Source = ".";                  Target = "cgltf_static";         Output = "cgltf" }
    @{ Dependency = "cimgui-Beef";           Source = ".";                  Target = "cimgui";               Output = "cimgui" }
    @{ Dependency = "harfbuzz-Beef";         Source = ".";                  Target = "harfbuzz_static";      Output = "harfbuzz" }
    @{ Dependency = "mbedtls-Beef";          Source = "mbedtls-c";          Target = "mbedtls-c";            Output = "mbedtls-c" }
    @{ Dependency = "meshoptimizer-Beef";    Source = ".";                  Target = "meshoptimizer_static"; Output = "meshoptimizer" }
    @{ Dependency = "miniaudio-Beef";        Source = ".";                  Target = "miniaudio_static";     Output = "miniaudio" }
    @{ Dependency = "msdfgen-Beef";          Source = "msdfgen-c";          Target = "msdfgen-c";            Output = "msdfgen-c" }
    @{ Dependency = "recastnavigation-Beef"; Source = "recastnavigation-c"; Target = "recastnavigation-c";   Output = "recastnavigation-c"; Flags = @("-DBUILD_COMBINED=ON", "-DBUILD_SHARED_LIBS=ON") }
    @{ Dependency = "sheenbidi-Beef";        Source = ".";                  Target = "sheenbidi_static";     Output = "sheenbidi" }
    @{ Dependency = "stb_image-Beef";        Source = ".";                  Target = "stb_image_static";     Output = "stb_image" }
    @{ Dependency = "stb_truetype-Beef";     Source = ".";                  Target = "stb_truetype_static";  Output = "stb_truetype" }
    @{ Dependency = "ufbx-Beef";             Source = ".";                  Target = "ufbx_static";          Output = "ufbx" }
    @{ Dependency = "zlib-Beef";             Source = "zlib-c";             Target = "zlib-c";               Output = "zlib-c" }
)

$configs = @("Release")
if ($WithDebug) { $configs = @("Release", "Debug") }

$failed = @()
$built = 0

foreach ($binding in $bindings)
{
    $dependency = $binding.Dependency
    if ($Only -ne "" -and $Only -ne $dependency) { continue }

    if (-not (Test-Path $dependency))
    {
        Write-Output "SKIP $dependency (no such directory)"
        continue
    }

    if ($Clean)
    {
        foreach ($tree in @("$dependency\build-shared-release", "$dependency\build-shared-debug"))
        {
            if (Test-Path $tree) { Remove-Item -Recurse -Force $tree }
        }

        Write-Output "Cleaned $dependency"
        continue
    }

    foreach ($config in $configs)
    {
        $tree = "$dependency\build-shared-$($config.ToLowerInvariant())"
        $distribution = "$dependency\dist\$config-Win64"

        Write-Output ""
        Write-Output "=== $dependency ($config, shared) ==="

        # The library type is OURS and not BUILD_SHARED_LIBS, deliberately: BUILD_SHARED_LIBS
        # reaches into a vendored subproject as well, and an upstream built shared would give
        # this dependency several libraries where it should have one.
        $arguments = @(
            "-S", "$dependency\$($binding.Source)",
            "-B", $tree,
            "-G", "Ninja",
            "-DCMAKE_BUILD_TYPE=$config",
            "-DDILIGENT_LIBRARY_TYPE=SHARED",
            "-DCMAKE_POSITION_INDEPENDENT_CODE=ON"
        )
        if ($binding.ContainsKey("Flags")) { $arguments += $binding.Flags }

        & cmake @arguments
        if ($LASTEXITCODE -ne 0)
        {
            $failed += "$dependency ($config, configure)"
            continue
        }

        & cmake --build $tree --target $binding.Target
        if ($LASTEXITCODE -ne 0)
        {
            $failed += "$dependency ($config, build)"
            continue
        }

        $produced = Get-ChildItem -Path $tree -Recurse -Filter "$($binding.Output).dll" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($null -eq $produced)
        {
            Write-Output "BUILT but no $($binding.Output).dll found under $tree"
            $failed += "$dependency ($config, no output)"
            continue
        }

        if (-not (Test-Path $distribution)) { New-Item -ItemType Directory -Force $distribution | Out-Null }

        Copy-Item $produced.FullName (Join-Path $distribution "$($binding.Output).dll") -Force

        # The import library goes beside it: nothing in C# needs one, but a native consumer in
        # the tree does, and leaving it behind in the build tree is how it gets lost.
        $importLibrary = Get-ChildItem -Path $tree -Recurse -Filter "$($binding.Output).lib" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($null -ne $importLibrary)
        {
            Copy-Item $importLibrary.FullName (Join-Path $distribution "$($binding.Output).dll.lib") -Force
        }

        Write-Output "Copied $($binding.Output).dll -> $distribution"
        $built++
    }
}

Write-Output ""
if ($failed.Count -gt 0)
{
    Write-Output "$built built, $($failed.Count) failed:"
    foreach ($one in $failed) { Write-Output "  $one" }
    exit 1
}

Write-Output "$built shared libraries built."
