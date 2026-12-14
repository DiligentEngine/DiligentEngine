using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Engine.Project;
using Diligent.Runtime;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// A package of the project's (an entry with a path: its game code, a project-local plugin) and the
/// parts its manifest lists, as the project's build links them.
public sealed class ProjectPackage
{
    public string Id = string.Empty;

    /// The package's folder, absolute: Plugins/&lt;Name&gt; under the project.
    public string Directory = string.Empty;

    /// The folder's name, the prefix of each part's project ("NativeSample.Engine").
    public string Name = string.Empty;

    public List<PluginPartKind> Parts { get; } = [];
}

/// A project's own build: the editor and the player linked with the project's packages.
///
/// A game's own code is COMPILED IN, which the Beef explained by its runtime and which is just as
/// true here for the player: a player is NativeAOT and cannot load an assembly at all (the hot
/// reload spike measured it), so the stock editor and player link the engine's plugins and a
/// project with packages of its own builds &lt;Game&gt;Editor and &lt;Game&gt;Player, each a one-line Main
/// over the stock startup (EditorMain, DesktopPlayerMain) with the parts its role loads as
/// references. The player links only the engine's plugins the project enables, so a game carries
/// no code of a plugin it leaves off: no Jolt without physics. It needs an engine checkout: an
/// editor run from a distribution has no sources to build against, and the build is refused there.
///
/// THE TOOLCHAIN IS THE .NET ONE, which is this file's divergence from end to end:
///
/// A SOLUTION AND PROJECTS, not a workspace. The Beef generated a `BeefSpace.toml` that restated
/// the engine's own `[Projects]` with absolute paths and every `[Configs.*]` section, and then
/// filtered those configs so a sample's package was not left out of a shipping build. A .NET build
/// needs none of that: a `.slnx` lists the projects by path and each project's own `.csproj` says
/// what it references, so the generated solution holds the two executables, the packages' parts and
/// the two engine startup projects, and the configurations are the SDK's own (the engine's
/// `Directory.Build.props` applies to anything under `Code/`, and a generated project outside it
/// states what it needs).
///
/// `dotnet build` IN PLACE OF BeefBuild, found on PATH the same way, and asked for one project and
/// one configuration at a time so a failure names the project that failed.
///
/// WHERE THE EXECUTABLE LANDS is the artifacts layout
/// (`&lt;workspace&gt;/Bin/bin/&lt;Project&gt;/&lt;config&gt;/&lt;Project&gt;.exe`), lowercase config and no platform in
/// the path, which is `BuildLayout`'s own divergence followed through.
///
/// THE ENGINE IS REFERENCED BY PROJECT, not rebuilt: a `ProjectReference` into the checkout builds
/// what it needs of the engine and no more, where the Beef's workspace compiled the engine beside
/// the game every time.
public static class ProjectBuild
{
    /// The generated solution and projects, under the project.
    public const string BuildDir = ".cache/build";

    public const string EditorSuffix = "Editor";

    public const string PlayerSuffix = "Player";

    /// The project each executable's Main calls into, relative to the checkout's Code/.
    public const string EditorStartupProject = "Editor/Diligent.Editor.Main/Diligent.Editor.Main.csproj";

    public const string PlayerStartupProject =
        "Engine/Diligent.Engine.Player.DesktopMain/Diligent.Engine.Player.DesktopMain.csproj";

    /// The startup each Main calls.
    public const string EditorStartupCall = "Diligent.Editor.Main.EditorMain.Run";

    public const string PlayerStartupCall =
        "Diligent.Engine.Player.DesktopMain.DesktopPlayerMain.Run";

    /// The name the project's build gives its executables and their namespace: the project's name
    /// with only its letters and digits ("Sky Hopper" gives SkyHopper), "Game" in front of one that
    /// would not start with a letter.
    public static string GameName(string projectName)
    {
        ArgumentNullException.ThrowIfNull(projectName);
        StringBuilder name = new StringBuilder(projectName.Length);
        foreach (char c in projectName)
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                _ = name.Append(c);
            }
        }

        if ((name.Length == 0) || !char.IsAsciiLetter(name[0]))
        {
            _ = name.Insert(0, "Game");
        }

        return name.ToString();
    }

    /// The engine checkout an editor's data root is in (&lt;checkout&gt;/Data, beside &lt;checkout&gt;/Code
    /// with the startup projects in it). False for a data root that is in no checkout.
    public static bool FindCheckout(string dataRoot, out string checkout)
    {
        checkout = string.Empty;
        if (string.IsNullOrEmpty(dataRoot))
        {
            return false;
        }

        // Absolute whatever the editor was started with (`--data-root Data`): the generated projects
        // name the engine's by this path, from a folder of their own.
        string trimmed = IoPath.GetFullPath(dataRoot).TrimEnd('/', '\\');
        if (trimmed.Length == 0)
        {
            return false;
        }

        string? parent = IoPath.GetDirectoryName(trimmed);
        if (string.IsNullOrEmpty(parent))
        {
            return false;
        }

        string code = IoPath.Join(parent, "Code");
        if (!FileSystem.FileExists(IoPath.Join(code, "DiligentEngine.slnx"))
            || !FileSystem.FileExists(IoPath.Join(code, EditorStartupProject))
            || !FileSystem.FileExists(IoPath.Join(code, PlayerStartupProject)))
        {
            return false;
        }

        checkout = parent;
        return true;
    }

    /// The generated build's directory.
    public static string Directory(string projectDirectory) =>
        IoPath.Join(projectDirectory, BuildDir);

    /// Where the build puts the project's editor (or its player) for `config` on this host:
    /// &lt;workspace&gt;/Bin/bin/&lt;Game&gt;Editor/&lt;config&gt;/&lt;Game&gt;Editor.
    public static string ExecutablePath(string projectDirectory, string gameName, bool editor,
        string config)
    {
        string project = $"{gameName}{(editor ? EditorSuffix : PlayerSuffix)}";
        string workspace = Directory(projectDirectory);
        return IoPath.Join(workspace, "Bin", "bin", project, config.ToLowerInvariant(),
            BuildLayout.ExecutableName(project));
    }

    /// The project's packages: each entry with a path, its manifest read from the folder. A folder
    /// without a manifest of the entry's id, or a part the manifest lists without its project, is a
    /// problem in `outProblems`, and the package is left out.
    public static void Packages(string projectDirectory, ProjectSettings settings,
        List<ProjectPackage> outPackages, List<string> outProblems)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(outPackages);
        ArgumentNullException.ThrowIfNull(outProblems);
        foreach (EnabledPlugin entry in settings.Plugins)
        {
            if (entry.Path.Length == 0)
            {
                continue;
            }

            // Absolute whatever the project was opened by: the generated projects name each part by
            // this path, and resolve a relative one against their own folder, not the project's.
            string directory = IoPath.GetFullPath(IoPath.Join(projectDirectory, entry.Path));
            PluginManifest manifest = new PluginManifest();
            if (PluginManifest.Load(directory, manifest).IsError || (manifest.Id != entry.Id))
            {
                outProblems.Add(string.Format(CultureInfo.InvariantCulture,
                    "plugin '{0}': '{1}' holds no Plugin.xml of that id", entry.Id, entry.Path));
                continue;
            }

            ProjectPackage package = new ProjectPackage
            {
                Id = entry.Id,
                Directory = directory,
                Name = IoPath.GetFileName(directory),
            };
            bool complete = true;
            foreach (PluginManifestPart part in manifest.Parts)
            {
                if (!PluginPartKinds.Parse(part.Kind).TryGetValue(out PluginPartKind kind))
                {
                    outProblems.Add(string.Format(CultureInfo.InvariantCulture,
                        "plugin '{0}': its manifest lists a part of no kind '{1}'", entry.Id,
                        part.Kind));
                    complete = false;
                    continue;
                }

                string partProject = IoPath.Join(directory, $"{package.Name}.{part.Kind}",
                    $"{package.Name}.{part.Kind}.csproj");
                if (!FileSystem.FileExists(partProject))
                {
                    outProblems.Add(string.Format(CultureInfo.InvariantCulture,
                        "plugin '{0}': its {1} part has no project ({2}.{1}/{2}.{1}.csproj)",
                        entry.Id, part.Kind, package.Name));
                    complete = false;
                    continue;
                }

                package.Parts.Add(kind);
            }

            if (complete)
            {
                outPackages.Add(package);
            }
        }
    }

    /// Writes the project's build under `projectDir`: its solution (the two engine startup projects
    /// by absolute path into `checkout`, the packages' parts, the two executables) and
    /// &lt;Game&gt;Editor and &lt;Game&gt;Player. A file whose content is unchanged is left alone, so a build
    /// after a generate that changed nothing rebuilds nothing. Refused, with why in `error`, for a
    /// problem with a package or a checkout it cannot read.
    public static Result Generate(string projectDirectory, ProjectSettings settings, string checkout,
        out string error)
    {
        error = string.Empty;
        List<ProjectPackage> packages = [];
        List<string> problems = [];
        Packages(projectDirectory, settings, packages, problems);
        if (problems.Count > 0)
        {
            error = problems[0];
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        string code = IoPath.Join(checkout, "Code");
        if (!FileSystem.FileExists(IoPath.Join(code, EditorStartupProject))
            || !FileSystem.FileExists(IoPath.Join(code, PlayerStartupProject)))
        {
            error = $"no engine startup projects in '{checkout}/Code'";
            return Result.Fail(ErrorCode.NotFound);
        }

        string game = GameName(settings.Name);
        string workspace = Directory(projectDirectory);
        string solution = SolutionText(code, game, packages);
        string editorProject = ExecutableProject(code, game, true, packages);
        List<string> engineParts = [];
        EnginePluginParts(checkout, settings, engineParts);
        string playerProject = ExecutableProject(code, game, false, packages, engineParts);
        string editorDirectory = IoPath.Join(workspace, $"{game}{EditorSuffix}");
        string playerDirectory = IoPath.Join(workspace, $"{game}{PlayerSuffix}");
        if (!WriteIfChanged(IoPath.Join(workspace, $"{game}.slnx"), solution)
            || !WriteIfChanged(IoPath.Join(editorDirectory, $"{game}{EditorSuffix}.csproj"),
                editorProject)
            || !WriteIfChanged(IoPath.Join(editorDirectory, "Program.cs"),
                ProgramText(game, true))
            || !WriteIfChanged(IoPath.Join(playerDirectory, $"{game}{PlayerSuffix}.csproj"),
                playerProject)
            || !WriteIfChanged(IoPath.Join(playerDirectory, "Program.cs"),
                ProgramText(game, false, engineParts)))
        {
            error = $"could not write the build in '{workspace}'";
            return Result.Fail(ErrorCode.Internal);
        }

        return Result.Ok;
    }

    /// The solution: the two executables, the packages' parts, and the engine startup projects by
    /// absolute path into the checkout.
    ///
    /// The Beef restated the engine's whole workspace here, project by project and config by
    /// config, because a Beef workspace names every project it builds. A .NET solution names only
    /// what it builds directly, and each project's references bring the rest in, so this is the
    /// list it is.
    public static string SolutionText(string code, string game, List<ProjectPackage> packages)
    {
        ArgumentNullException.ThrowIfNull(packages);
        StringBuilder text = new StringBuilder();
        _ = text.Append("<Solution>\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "  <Project Path=\"{0}{1}/{0}{1}.csproj\" />\n", game, EditorSuffix);
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "  <Project Path=\"{0}{1}/{0}{1}.csproj\" />\n", game, PlayerSuffix);
        foreach (ProjectPackage package in packages)
        {
            foreach (PluginPartKind kind in package.Parts)
            {
                _ = text.AppendFormat(CultureInfo.InvariantCulture,
                    "  <Project Path=\"{0}\" />\n",
                    Slashed(IoPath.Join(package.Directory, $"{package.Name}.{kind}",
                        $"{package.Name}.{kind}.csproj")));
            }
        }

        _ = text.AppendFormat(CultureInfo.InvariantCulture, "  <Project Path=\"{0}\" />\n",
            Slashed(IoPath.Join(code, EditorStartupProject)));
        _ = text.AppendFormat(CultureInfo.InvariantCulture, "  <Project Path=\"{0}\" />\n",
            Slashed(IoPath.Join(code, PlayerStartupProject)));
        _ = text.Append("</Solution>\n");
        return text.ToString();
    }

    /// The Engine parts' projects of the engine's own plugins (the checkout's Code/Plugins) that
    /// `settings` enables on this host's platform, by absolute path, sorted, appended: what the
    /// project's player links beside the stock startup. A project's own package is not one of them.
    public static void EnginePluginParts(string checkout, ProjectSettings settings,
        List<string> outParts)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(outParts);
        string plugins = IoPath.Join(checkout, "Code", "Plugins");
        if (!FileSystem.DirectoryExists(plugins))
        {
            return;
        }

        List<string> folders = [];
        _ = FileSystem.ListDirectory(plugins, (name, isDirectory) =>
        {
            string folder = name.ToString();
            if (isDirectory && (folder != ".") && (folder != ".."))
            {
                folders.Add(folder);
            }
        });

        List<string> found = [];
        foreach (string folder in folders)
        {
            PluginManifest manifest = new PluginManifest();
            if (PluginManifest.Load(IoPath.Join(plugins, folder), manifest).IsError)
            {
                continue;
            }

            EnabledPlugin? entry = settings.FindPlugin(manifest.Id);
            if ((entry == null) || (entry.Path.Length > 0)
                || !manifest.HasPart(PluginPartKind.Engine))
            {
                continue;
            }

            if ((entry.Platforms.Count > 0) && !entry.Platforms.Contains(PluginHost.HostPlatform))
            {
                continue;
            }

            if (manifest.FindPlatform(PluginHost.HostPlatform) == null)
            {
                continue;
            }

            found.Add(IoPath.Join(plugins, folder, $"{folder}.Engine", $"{folder}.Engine.csproj"));
        }

        found.Sort(StringComparer.Ordinal);
        outParts.AddRange(found);
    }

    /// An executable's project: the stock startup, the engine's plugin parts it links
    /// (`engineParts`: the player's, those the project enables; the stock editor startup links them
    /// all) and every part of the project's packages its role loads, each referenced by path, with
    /// the build's output under the generated folder's own Bin.
    public static string ExecutableProject(string code, string game, bool editor,
        List<ProjectPackage> packages, List<string>? engineParts = null)
    {
        ArgumentNullException.ThrowIfNull(packages);
        string name = $"{game}{(editor ? EditorSuffix : PlayerSuffix)}";
        StringBuilder text = new StringBuilder();
        _ = text.Append("<Project Sdk=\"Microsoft.NET.Sdk\">\n\n");
        _ = text.Append("  <PropertyGroup>\n");
        _ = text.Append("    <TargetFramework>net11.0</TargetFramework>\n");
        _ = text.Append("    <OutputType>Exe</OutputType>\n");
        _ = text.Append("    <Nullable>enable</Nullable>\n");
        _ = text.Append("    <ImplicitUsings>disable</ImplicitUsings>\n");
        _ = text.Append("    <InvariantGlobalization>true</InvariantGlobalization>\n");
        _ = text.Append("    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>\n");
        _ = text.Append("    <UseArtifactsOutput>true</UseArtifactsOutput>\n");
        _ = text.Append(
            "    <ArtifactsPath>$(MSBuildThisFileDirectory)..\\Bin</ArtifactsPath>\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "    <RootNamespace>{0}</RootNamespace>\n", name);
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "    <AssemblyName>{0}</AssemblyName>\n", name);
        _ = text.Append("  </PropertyGroup>\n\n");
        _ = text.Append("  <ItemGroup>\n");
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "    <ProjectReference Include=\"{0}\" />\n",
            IoPath.Join(code, editor ? EditorStartupProject : PlayerStartupProject));
        foreach (string part in engineParts ?? [])
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture,
                "    <ProjectReference Include=\"{0}\" />\n", part);
        }

        HostRole role = editor ? HostRole.Editor : HostRole.Player;
        foreach (ProjectPackage package in packages)
        {
            foreach (PluginPartKind kind in package.Parts)
            {
                if (role.Loads(kind))
                {
                    _ = text.AppendFormat(CultureInfo.InvariantCulture,
                        "    <ProjectReference Include=\"{0}\" />\n",
                        IoPath.Join(package.Directory, $"{package.Name}.{kind}",
                            $"{package.Name}.{kind}.csproj"));
                }
            }
        }

        _ = text.Append("  </ItemGroup>\n\n");
        _ = text.Append("</Project>\n");
        return text.ToString();
    }

    /// The executable's Main: one call into the stock startup, after loading the engine plugin parts
    /// the player links (`engineParts`, their projects' paths as EnginePluginParts gives them).
    ///
    /// A reference alone is not a link here: a part registers itself from a module initializer,
    /// which runs when its assembly loads, and .NET loads an assembly only when something uses it.
    /// The stock hosts name their parts' types (LinkedPlugins); a generated player knows only the
    /// projects, so it loads each by its assembly name, which is its project's.
    public static string ProgramText(string game, bool editor, List<string>? engineParts = null)
    {
        string call = editor ? EditorStartupCall : PlayerStartupCall;
        string name = $"{game}{(editor ? EditorSuffix : PlayerSuffix)}";
        StringBuilder text = new StringBuilder();
        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "namespace {0};\n\ninternal static class Program\n{{\n", name);
        if ((engineParts == null) || (engineParts.Count == 0))
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture,
                "    private static int Main(string[] args) => {0}(args);\n}}\n", call);
            return text.ToString();
        }

        _ = text.Append("    private static int Main(string[] args)\n    {\n");
        foreach (string part in engineParts)
        {
            _ = text.AppendFormat(CultureInfo.InvariantCulture,
                "        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(System.Reflection.Assembly.Load(\"{0}\").ManifestModule.ModuleHandle);\n",
                IoPath.GetFileNameWithoutExtension(part));
        }

        _ = text.AppendFormat(CultureInfo.InvariantCulture,
            "        return {0}(args);\n    }}\n}}\n", call);
        return text.ToString();
    }

    /// The build config a preset's template config names: a Release template is a ShippingRelease
    /// build and a Profile one a Release build (BuildLayout.TemplateConfigFor, inverted); Debug is
    /// itself.
    public static string BuildConfigFor(string presetConfig)
    {
        if (string.IsNullOrEmpty(presetConfig) || (presetConfig == "Release"))
        {
            return "ShippingRelease";
        }

        return (presetConfig == "Profile") ? "Release" : presetConfig;
    }

    /// The configs Build Project makes the player in: Debug, then each one a preset for this host
    /// exports with, once each in the order the presets name them. The editor is built in Debug.
    public static void PlayerConfigs(ExportPresetSet presets, List<string> outConfigs)
    {
        ArgumentNullException.ThrowIfNull(presets);
        ArgumentNullException.ThrowIfNull(outConfigs);
        outConfigs.Add("Debug");
        foreach (ExportPreset preset in presets.Presets)
        {
            if (preset.Platform != BuildLayout.HostPlatformName)
            {
                continue;
            }

            string config = BuildConfigFor(preset.Config);
            if (!outConfigs.Contains(config))
            {
                outConfigs.Add(config);
            }
        }
    }

    /// Whether the project enables a package of its own (an entry with a path).
    public static bool HasPackages(ProjectSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        foreach (EnabledPlugin entry in settings.Plugins)
        {
            if (entry.Path.Length > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// The first `name` (with the host's executable suffix) in the directories of `searchPath`, a
    /// PATH value. False when none holds it.
    public static bool FindOnPath(string searchPath, string name, out string path)
    {
        path = string.Empty;
        if (string.IsNullOrEmpty(searchPath))
        {
            return false;
        }

        string file = BuildLayout.ExecutableName(name);
        char separator = OperatingSystem.IsWindows() ? ';' : ':';
        foreach (string directory in searchPath.Split(separator))
        {
            if (directory.Length == 0)
            {
                continue;
            }

            string candidate = IoPath.Join(directory, file);
            if (FileSystem.FileExists(candidate))
            {
                path = candidate;
                return true;
            }
        }

        return false;
    }

    /// The .NET SDK's driver, found on PATH only, where the Beef looked for BeefBuild.
    public static bool FindDotnet(out string path) =>
        FindOnPath(Environment.GetEnvironmentVariable("PATH") ?? string.Empty, "dotnet", out path);

    /// The project's player for `config`, when it is built and newer than every file of the
    /// project's packages: what an export of a project with packages ships. NotFound for a player
    /// never built, InvalidArgument for one older than a file of a package.
    public static Result FreshPlayer(string projectDirectory, ProjectSettings settings,
        string config, out string path)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string game = GameName(settings.Name);
        path = ExecutablePath(projectDirectory, game, false, config);
        if (!FileSystem.TryStat(path, out _, out long built))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        foreach (EnabledPlugin entry in settings.Plugins)
        {
            if (entry.Path.Length == 0)
            {
                continue;
            }

            if (NewestFile(IoPath.Join(projectDirectory, entry.Path)) > built)
            {
                return Result.Fail(ErrorCode.InvalidArgument);
            }
        }

        return Result.Ok;
    }

    /// The first executable a build of `game` should have made and has not, in `path`: the editor in
    /// Debug, then the player in each of `playerConfigs`. False when all are there.
    public static bool FindUnbuilt(string projectDirectory, string game, List<string> playerConfigs,
        out string path)
    {
        ArgumentNullException.ThrowIfNull(playerConfigs);
        path = ExecutablePath(projectDirectory, game, true, "Debug");
        if (!FileSystem.FileExists(path))
        {
            return true;
        }

        foreach (string config in playerConfigs)
        {
            path = ExecutablePath(projectDirectory, game, false, config);
            if (!FileSystem.FileExists(path))
            {
                return true;
            }
        }

        path = string.Empty;
        return false;
    }

    /// Build Project: generates the solution, then runs the SDK over it once per executable and
    /// config (the editor in Debug, the player in PlayerConfigs), one at a time, each run's output
    /// to the log. Refused, with why in `error`, outside an engine checkout (`dataRoot` is in none),
    /// for a project with no package of its own, without `dotnet` on PATH, at the first run that
    /// fails, or when a run said it built and an executable is not there. Blocking: run it on the
    /// build lane.
    ///
    /// Each step is logged, and the end is the line "Build Project: built": it runs for minutes,
    /// and someone reading the log, or a caller driving the editor over MCP, has nothing else to
    /// tell a running build from a finished one.
    public static Result Build(string projectDirectory, ProjectSettings settings,
        ExportPresetSet presets, string dataRoot, out string error)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!FindCheckout(dataRoot, out string checkout))
        {
            error = $"a project's build needs an engine checkout, and '{dataRoot}' is in none";
            return Result.Fail(ErrorCode.NotSupported);
        }

        if (!HasPackages(settings))
        {
            error = "the project has no package of its own (Add Native Code makes one)";
            return Result.Fail(ErrorCode.NotFound);
        }

        if (!FindDotnet(out string dotnet))
        {
            error = "dotnet is not on PATH";
            return Result.Fail(ErrorCode.NotFound);
        }

        Result generated = Generate(projectDirectory, settings, checkout, out error);
        if (generated.IsError)
        {
            return generated;
        }

        string game = GameName(settings.Name);
        List<string> configs = [];
        PlayerConfigs(presets, configs);
        string workspace = Directory(projectDirectory);
        GlobalLogger.Log(LogLevel.Information,
            $"Build Project: generated the build in '{workspace}'");
        Result editorBuilt = RunBuild(dotnet,
            IoPath.Join(workspace, $"{game}{EditorSuffix}", $"{game}{EditorSuffix}.csproj"),
            $"{game}{EditorSuffix}", "Debug", out error);
        if (editorBuilt.IsError)
        {
            return editorBuilt;
        }

        foreach (string config in configs)
        {
            Result playerBuilt = RunBuild(dotnet,
                IoPath.Join(workspace, $"{game}{PlayerSuffix}", $"{game}{PlayerSuffix}.csproj"),
                $"{game}{PlayerSuffix}", config, out error);
            if (playerBuilt.IsError)
            {
                return playerBuilt;
            }
        }

        // The build's exit alone is not the word on it: a run can end well with nothing built (a
        // project it did not find), so the executables themselves are checked.
        if (FindUnbuilt(projectDirectory, game, configs, out string unbuilt))
        {
            error = $"the build ended without building '{unbuilt}'";
            return Result.Fail(ErrorCode.NotFound);
        }

        GlobalLogger.Log(LogLevel.Information,
            $"Build Project: built - Project > Open With This Build runs it");
        return Result.Ok;
    }

    /// One build run over one project and config, its output to the log line by line.
    private static Result RunBuild(string dotnet, string projectFile, string project, string config,
        out string error)
    {
        error = string.Empty;
        GlobalLogger.Log(LogLevel.Information, $"Build Project: {project} ({config})");
        ProcessResult result = new ProcessResult();
        Process.Run(dotnet, ["build", projectFile, "-c", config, "--nologo"], result);
        foreach (string line in result.Output.Split('\n'))
        {
            if (line.Trim().Length > 0)
            {
                GlobalLogger.Log(LogLevel.Information, $"Build Project: {line}");
            }
        }

        if (result.ExitCode != 0)
        {
            error = $"the build failed building {project} ({config}), exit {result.ExitCode}";
            return Result.Fail(ErrorCode.Internal);
        }

        return Result.Ok;
    }

    /// The newest modification time of any file under `directory`, nought for none.
    private static long NewestFile(string directory)
    {
        long newest = 0;
        List<string> names = [];
        List<string> directories = [];
        _ = FileSystem.ListDirectory(directory, (name, isDirectory) =>
        {
            if (isDirectory)
            {
                directories.Add(name.ToString());
            }
            else
            {
                names.Add(name.ToString());
            }
        });

        foreach (string name in names)
        {
            if (FileSystem.TryStat(IoPath.Join(directory, name), out _, out long ticks)
                && (ticks > newest))
            {
                newest = ticks;
            }
        }

        foreach (string sub in directories)
        {
            newest = System.Math.Max(newest, NewestFile(IoPath.Join(directory, sub)));
        }

        return newest;
    }

    /// A path with forward slashes, as a solution takes one on every host.
    private static string Slashed(string path) => path.Replace('\\', '/');

    /// Writes `text` unless the file holds it already, making the folders on the way.
    private static bool WriteIfChanged(string path, string text)
    {
        List<byte> existing = [];
        if (FileSystem.ReadFile(path, existing).IsOk
            && (Encoding.UTF8.GetString(existing.ToArray()) == text))
        {
            return true;
        }

        string? parent = IoPath.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(parent) && !MakeDirectories(parent))
        {
            return false;
        }

        return FileSystem.WriteFile(path, Encoding.UTF8.GetBytes(text)).IsOk;
    }

    private static bool MakeDirectories(string directory)
    {
        if (string.IsNullOrEmpty(directory) || FileSystem.DirectoryExists(directory))
        {
            return true;
        }

        string? parent = IoPath.GetDirectoryName(directory);
        if (!string.IsNullOrEmpty(parent) && !MakeDirectories(parent))
        {
            return false;
        }

        return FileSystem.CreateDirectory(directory) || FileSystem.DirectoryExists(directory);
    }
}
