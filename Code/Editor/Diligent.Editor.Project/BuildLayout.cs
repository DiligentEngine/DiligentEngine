using System;
using System.Collections.Generic;
using Diligent.Core.IO;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// Where the build puts things, for the tools that ship them.
///
/// THE LAYOUT IS THE .NET ONE, which is the biggest single divergence in this module and the
/// reason this file is a rewrite rather than a translation. The Beef built into
/// `Code/build/{Config}_{Platform}/{Project}/`, one directory per executable with the shared
/// libraries `CopyToDependents` placed beside it. This engine builds through the SDK's artifacts
/// layout, `Bin/bin/{Project}/{config}/`, with the config LOWERCASE and the platform not in the
/// path at all unless a runtime identifier is published (`debug_net11.0_win-x64`). So the parse
/// reads the config off the LEAF and the platform off the runtime identifier when there is one,
/// where the Beef split the parent's name at an underscore.
///
/// WHAT A PLAYER IS ALSO CHANGED. A Beef player was one executable beside a handful of native
/// libraries; a .NET one is an executable, its managed assemblies, its runtime configuration and
/// the native libraries, all beside it. `CollectSharedLibraries` therefore answers everything the
/// player needs at runtime rather than the shared libraries alone, and what it leaves out is named
/// where it is left out.
public static class BuildLayout
{
    public const string PlayerBaseName = "Diligent.Engine.Player.Desktop";

    public const string WebPlayerBaseName = "Diligent.Engine.Player.Web";

    /// The template id prefix, renamed with the rest of the tree.
    public const string TemplateIdPrefix = "diligent";

    /// What built a template, written into its manifest. The Beef said "Beef".
    public const string CompilerName = ".NET";

    /// The engine's logo the web page's loading card shows, staged beside the page. It is a file in
    /// `Data/Branding`, so it keeps the name the data has.
    public const string WebLogoName = "sedulous-logo.svg";

    /// The licences of the third-party components a binary carries, which their notices must go
    /// with: beside every player and editor as they build, and so a sidecar of every template made
    /// from one.
    public const string ThirdPartyNotices = "THIRD-PARTY-NOTICES.txt";

    /// The platform tag of the web build.
    public const string WebPlatform = "Web";

    /// The platform tag of the Android build.
    public const string AndroidPlatform = "Android64";

    /// The Android build's runtime identifier, as the SDK names it. The Beef said
    /// `aarch64-linux-android33`, the NDK's triple with its API level last.
    public const string AndroidBuildPlatform = "android-arm64";

    /// The Android player's base name: the library the app's activity loads (SDL's, libmain.so).
    public const string AndroidPlayerBaseName = "main";

    /// Where an Android player's folder keeps the app's Gradle project, which its template
    /// carries: SDL's Java glue in its sdl-java/.
    public const string AndroidProjectFolder = "android";

    /// The web player's profiling build writes here, beside the shipping build's dist/.
    public const string WebProfileDist = "dist-profile";

    private static string? s_buildConfigName;

    public static string HostPlatformName
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                return "Win64";
            }

            return OperatingSystem.IsMacOS() ? "macOS" : "Linux64";
        }
    }

    /// The build config this binary was made with: read off its own output directory,
    /// `bin/{Project}/{config}`, falling back to the compilation's own configuration for a
    /// relocated binary.
    public static string BuildConfigName
    {
        get
        {
            if (s_buildConfigName == null)
            {
                ParseBuildDirectory(FileSystem.ExecutableDirectory, out string config, out _);
                if (config.Length == 0)
                {
#if DEBUG
                    config = "Debug";
#elif DILIGENT_PROFILING
                    config = "Release";
#else
                    config = "ShippingRelease";
#endif
                }

                s_buildConfigName = config;
            }

            return s_buildConfigName;
        }
    }

    /// The executable's file name for a base name on the host.
    public static string ExecutableName(string baseName) =>
        OperatingSystem.IsWindows() ? baseName + ".exe" : baseName;

    /// The desktop player's directory beside a tool's: the artifacts layout puts every project's
    /// output under one `bin/`, so the player's is its sibling PROJECT folder with the same config
    /// leaf (`bin/Tools.Editor/debug` to `bin/{player}/debug`).
    public static string PlayerDirectoryBeside(string toolDirectory)
    {
        string trimmed = TrimSeparators(toolDirectory);
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        string leaf = IoPath.GetFileName(trimmed);
        string? projectDirectory = IoPath.GetDirectoryName(trimmed);
        string? binDirectory = (projectDirectory == null)
            ? null
            : IoPath.GetDirectoryName(projectDirectory);
        return (binDirectory == null) ? string.Empty : IoPath.Join(binDirectory, PlayerBaseName, leaf);
    }

    /// The config and platform read off an output directory, `bin/{Project}/{config}`: the leaf
    /// names the config, lowercase, and a published runtime identifier names the platform after it
    /// (`debug_net11.0_win-x64`). Both left empty for any other directory, so the caller's
    /// defaults survive.
    public static void ParseBuildDirectory(string directory, out string config, out string platform)
    {
        config = string.Empty;
        platform = string.Empty;
        string trimmed = TrimSeparators(directory);
        if (trimmed.Length == 0)
        {
            return;
        }

        string leaf = IoPath.GetFileName(trimmed);
        if (leaf.Length == 0)
        {
            return;
        }

        // `<config>` alone, or `<config>_<tfm>[_<rid>]` for a build with a target framework or a
        // runtime identifier in its path.
        string[] parts = leaf.Split('_');
        string named = ConfigurationFor(parts[0]);
        if (named.Length == 0)
        {
            return;
        }

        config = named;
        platform = (parts.Length > 2) ? PlatformForRuntimeIdentifier(parts[^1]) : HostPlatformName;
    }

    /// The config a template made from a `buildConfig` build is named by. The shipping build
    /// (ShippingRelease, no profiler) is what a game ships, so it is the Release template the
    /// presets name; a plain Release build carries the profiler, its overlay and its capture, and
    /// is the Profile template, to profile a game where it runs.
    public static string TemplateConfigFor(string buildConfig)
    {
        if (buildConfig == "ShippingRelease")
        {
            return "Release";
        }

        return (buildConfig == "Release") ? "Profile" : buildConfig;
    }

    /// What the player needs at runtime, beside it: its managed assemblies, its runtime
    /// configuration and the native libraries. The Beef collected the shared libraries alone,
    /// because a Beef executable carried its own managed half; a .NET one does not.
    ///
    /// The debug symbols and the XML documentation are left out on purpose: they are the engine's
    /// build products rather than the game's, and a dist is smaller without them.
    public static void CollectSharedLibraries(string directory, List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        List<string> found = [];
        _ = FileSystem.ListDirectory(directory, (name, isDirectory) =>
        {
            if (isDirectory)
            {
                return;
            }

            string entry = name.ToString();
            if (IsRuntimePart(entry))
            {
                found.Add(entry);
            }
        });

        found.Sort(StringComparer.Ordinal);
        outNames.AddRange(found);
    }

    /// An Android player's parts beside its library: every file of the app's Gradle project
    /// (relative to `directory`, under android/), and the notices.
    public static void CollectAndroidParts(string directory, List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        List<string> found = [];
        CollectTree(directory, AndroidProjectFolder, found);
        if (FileSystem.FileExists(IoPath.Join(directory, ThirdPartyNotices)))
        {
            found.Add(ThirdPartyNotices);
        }

        found.Sort(StringComparer.Ordinal);
        outNames.AddRange(found);
    }

    /// The web player's parts beside its page: the .js and .wasm, and anything else shipped in
    /// dist beside the page.
    public static void CollectWebParts(string directory, string pageName, List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        List<string> found = [];
        _ = FileSystem.ListDirectory(directory, (name, isDirectory) =>
        {
            if (isDirectory)
            {
                return;
            }

            string entry = name.ToString();
            if (entry == pageName)
            {
                return;
            }

            // serve.py and the engine's logo (the loading card's): what the build stages beside
            // the page, which an export ships.
            if (entry.EndsWith(".js", StringComparison.Ordinal)
                || entry.EndsWith(".wasm", StringComparison.Ordinal)
                || entry.EndsWith(".data", StringComparison.Ordinal)
                || (entry == "serve.py") || (entry == WebLogoName) || (entry == ThirdPartyNotices))
            {
                found.Add(entry);
            }
        });

        found.Sort(StringComparer.Ordinal);
        outNames.AddRange(found);
    }

    /// Every file under `root`/`relative`, named relative to `root` with '/' between.
    private static void CollectTree(string root, string relative, List<string> outNames)
    {
        List<string> folders = [];
        _ = FileSystem.ListDirectory(IoPath.Join(root, relative), (name, isDirectory) =>
        {
            string entry = $"{relative}/{name}";
            if (isDirectory)
            {
                folders.Add(entry);
            }
            else
            {
                outNames.Add(entry);
            }
        });

        foreach (string folder in folders)
        {
            CollectTree(root, folder, outNames);
        }
    }

    /// A runtime part of a built application: the managed assemblies and the native libraries it
    /// loads, plus the configuration files the host reads before any of them.
    private static bool IsRuntimePart(string name)
    {
        if (name.EndsWith(".pdb", StringComparison.Ordinal)
            || name.EndsWith(".xml", StringComparison.Ordinal))
        {
            return false;
        }

        return name.EndsWith(".dll", StringComparison.Ordinal)
            || name.EndsWith(".so", StringComparison.Ordinal)
            || name.Contains(".so.", StringComparison.Ordinal)
            || name.EndsWith(".dylib", StringComparison.Ordinal)
            || name.EndsWith(".json", StringComparison.Ordinal);
    }

    /// The engine's configuration name for a lowercase artifacts leaf; empty for anything that is
    /// not one of the three, so a directory that merely looks like a build directory is refused
    /// and the caller's defaults survive.
    private static string ConfigurationFor(string leaf)
    {
        if (leaf.Equals("debug", StringComparison.OrdinalIgnoreCase))
        {
            return "Debug";
        }

        if (leaf.Equals("release", StringComparison.OrdinalIgnoreCase))
        {
            return "Release";
        }

        return leaf.Equals("shippingrelease", StringComparison.OrdinalIgnoreCase)
            ? "ShippingRelease"
            : string.Empty;
    }

    /// The engine's platform tag for a runtime identifier; the host's for one it does not name.
    private static string PlatformForRuntimeIdentifier(string identifier)
    {
        if (identifier.StartsWith("win", StringComparison.Ordinal))
        {
            return "Win64";
        }

        if (identifier.StartsWith("osx", StringComparison.Ordinal))
        {
            return "macOS";
        }

        if (identifier.StartsWith("browser", StringComparison.Ordinal))
        {
            return WebPlatform;
        }

        if (identifier.StartsWith("android", StringComparison.Ordinal))
        {
            return AndroidPlatform;
        }

        return identifier.StartsWith("linux", StringComparison.Ordinal)
            ? "Linux64"
            : HostPlatformName;
    }

    private static string TrimSeparators(string path) =>
        string.IsNullOrEmpty(path) ? string.Empty : path.TrimEnd('/', '\\');
}
