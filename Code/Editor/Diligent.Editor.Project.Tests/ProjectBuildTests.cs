using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Diligent.Core.IO;
using Diligent.Engine.Project;
using Diligent.Runtime;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// A project's own build: the solution and projects it generates over an engine checkout, its
/// executables' projects, and its refusals.
///
/// WHAT THESE ASSERT CHANGED WITH THE TOOLCHAIN, and the row's note says why: the generated files
/// are a `.slnx` and two `.csproj` rather than a `BeefSpace.toml` and two `BeefProj.toml`, the
/// engine is referenced by project rather than restated project by project, and there are no
/// `[Configs.*]` sections to keep or filter. The cases themselves are the Beef's, one for one.
public sealed class ProjectBuildTests
{
    /// A project's name gives the executables' name: only its letters and digits, and a name that
    /// would not start with a letter gets "Game" in front.
    [Fact]
    public void TheGameNameIsTheProjectsLettersAndDigits()
    {
        Assert.Equal("SkyHopper", ProjectBuild.GameName("Sky Hopper"));
        Assert.Equal("Game2Fast", ProjectBuild.GameName("2 Fast!"));
        Assert.Equal("Game", ProjectBuild.GameName(string.Empty));
    }

    /// The build needs an engine checkout: a data root beside a Code folder with the startup
    /// projects in it. Anywhere else (a distribution's data root) is no checkout.
    [Fact]
    public void ACheckoutIsADataRootBesideTheEnginesCode()
    {
        using Bed bed = new Bed();
        Assert.True(ProjectBuild.FindCheckout(IoPath.Join(bed.Checkout, "Data"),
            out string found));
        Assert.Equal(bed.Checkout, found);
        Assert.True(ProjectBuild.FindCheckout($"{bed.Checkout}/Data/", out found),
            "a trailing slash too");
        Assert.True(ProjectBuild.FindCheckout($"{Bed.RootName}/checkout/Data", out found)
            && (found == bed.Checkout), "a relative data root, made absolute");
        Assert.False(ProjectBuild.FindCheckout(IoPath.Join(bed.ProjectDirectory, "Data"),
            out found));
        Assert.Empty(found);
        Assert.False(ProjectBuild.FindCheckout(string.Empty, out found));
    }

    /// The solution names the engine's startup projects by absolute path into the checkout, the
    /// package's parts and the two executables; the editor references every part, the player the
    /// Engine part alone, and each Main is one call into the stock startup.
    [Fact]
    public void TheSolutionNamesTheEngineByAbsolutePathAndEachExecutableItsRolesParts()
    {
        using Bed bed = new Bed();
        Assert.True(
            ProjectBuild.Generate(bed.ProjectDirectory, bed.Settings, bed.Checkout,
                out string error).IsOk, error);

        string solution = bed.Read("NativeGame.slnx");
        Assert.Contains("NativeGameEditor/NativeGameEditor.csproj", solution,
            StringComparison.Ordinal);
        Assert.Contains("NativeGamePlayer/NativeGamePlayer.csproj", solution,
            StringComparison.Ordinal);
        Assert.Contains(
            $"{bed.ProjectDirectory}/Plugins/NativeGame/NativeGame.Engine/NativeGame.Engine.csproj"
                .Replace('\\', '/'),
            solution.Replace('\\', '/'), StringComparison.Ordinal);
        Assert.Contains(
            $"{bed.ProjectDirectory}/Plugins/NativeGame/NativeGame.Editor/NativeGame.Editor.csproj"
                .Replace('\\', '/'),
            solution.Replace('\\', '/'), StringComparison.Ordinal);
        Assert.Contains("Diligent.Editor.Main", solution, StringComparison.Ordinal);
        Assert.Contains("Diligent.Engine.Player.DesktopMain", solution, StringComparison.Ordinal);
        Assert.DoesNotContain("SampleProjects", solution, StringComparison.Ordinal);

        string editor = bed.Read("NativeGameEditor/NativeGameEditor.csproj");
        Assert.Contains("<AssemblyName>NativeGameEditor</AssemblyName>", editor,
            StringComparison.Ordinal);
        Assert.Contains("Diligent.Editor.Main", editor, StringComparison.Ordinal);
        Assert.Contains("NativeGame.Engine.csproj", editor, StringComparison.Ordinal);
        Assert.Contains("NativeGame.Editor.csproj", editor, StringComparison.Ordinal);

        string player = bed.Read("NativeGamePlayer/NativeGamePlayer.csproj");
        Assert.Contains("Diligent.Engine.Player.DesktopMain", player, StringComparison.Ordinal);
        Assert.Contains("NativeGame.Engine.csproj", player, StringComparison.Ordinal);
        Assert.DoesNotContain("NativeGame.Editor.csproj", player, StringComparison.Ordinal);

        string program = bed.Read("NativeGameEditor/Program.cs");
        Assert.Contains("namespace NativeGameEditor;", program, StringComparison.Ordinal);
        Assert.Contains("=> Diligent.Editor.Main.EditorMain.Run(args);", program,
            StringComparison.Ordinal);
        Assert.Contains("DesktopPlayerMain.Run(args)", bed.Read("NativeGamePlayer/Program.cs"),
            StringComparison.Ordinal);

        string executable = ProjectBuild.ExecutablePath(bed.ProjectDirectory, "NativeGame", false,
            "Debug");
        Assert.StartsWith(
            IoPath.Join(ProjectBuild.Directory(bed.ProjectDirectory), "Bin", "bin",
                "NativeGamePlayer", "debug", "NativeGamePlayer"),
            executable, StringComparison.Ordinal);
    }

    /// An engine plugin's manifest in the checkout's Code/Plugins/&lt;folder&gt;: its Engine part, on
    /// this host's platform.
    private static void OfficialPlugin(Bed bed, string folder, string id)
    {
        PluginManifest manifest = new PluginManifest
        {
            Id = id,
            Name = id,
            Version = "0.1.0",
            EngineVersion = "0.1",
        };
        manifest.Parts.Add(new PluginManifestPart { Kind = "Engine" });
        manifest.Platforms.Add(new PluginPlatform { Platform = PluginHost.HostPlatform });
        Assert.True(manifest.Write().TryGetValue(out string? xml));
        Bed.Write(bed.Checkout, $"Code/Plugins/{folder}/Plugin.xml", xml!);
    }

    /// The player links the engine's plugins the project enables on this platform and no other,
    /// so a game that leaves physics off carries no Jolt; the editor's startup links them all.
    [Fact]
    public void ThePlayerLinksOnlyTheEnginesPluginsTheProjectEnablesHere()
    {
        using Bed bed = new Bed();
        OfficialPlugin(bed, "Physics", "physics");
        OfficialPlugin(bed, "PhysicsJolt", "physics_jolt");
        OfficialPlugin(bed, "Particles", "particles");
        OfficialPlugin(bed, "Terrain", "terrain");
        foreach (string id in (string[])["physics_jolt", "physics", "particles"])
        {
            bed.Settings.Plugins.Add(new EnabledPlugin { Id = id });
        }

        // Particles on another platform alone.
        bed.Settings.FindPlugin("particles")!.Platforms.Add(
            (PluginHost.HostPlatform == "Web") ? "Linux64" : "Web");
        Assert.True(
            ProjectBuild.Generate(bed.ProjectDirectory, bed.Settings, bed.Checkout,
                out string error).IsOk, error);

        string player = bed.Read("NativeGamePlayer/NativeGamePlayer.csproj");
        Assert.Contains("Physics.Engine.csproj", player, StringComparison.Ordinal);
        Assert.Contains("PhysicsJolt.Engine.csproj", player, StringComparison.Ordinal);

        // Enabled elsewhere, not here.
        Assert.DoesNotContain("Particles.Engine", player, StringComparison.Ordinal);

        // Not enabled.
        Assert.DoesNotContain("Terrain.Engine", player, StringComparison.Ordinal);

        // The project's own package either way.
        Assert.Contains("NativeGame.Engine.csproj", player, StringComparison.Ordinal);

        // A reference is not a link: the player's Main loads each part it links, so the parts
        // register, and only those.
        string program = bed.Read("NativeGamePlayer/Program.cs");
        Assert.Contains("Assembly.Load(\"Physics.Engine\")", program, StringComparison.Ordinal);
        Assert.Contains("Assembly.Load(\"PhysicsJolt.Engine\")", program,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Particles.Engine", program, StringComparison.Ordinal);
        Assert.Contains(ProjectBuild.PlayerStartupCall, program, StringComparison.Ordinal);

        // The editor's startup links every plugin.
        string editor = bed.Read("NativeGameEditor/NativeGameEditor.csproj");
        Assert.DoesNotContain("Physics.Engine", editor, StringComparison.Ordinal);

        // None enabled: the player links none of the engine's.
        List<string> parts = [];
        ProjectBuild.EnginePluginParts(bed.Checkout, new ProjectSettings(), parts);
        Assert.Empty(parts);
    }

    /// A project opened by a relative path (`--project Data/SampleProjects/NativeSample`) still
    /// names its packages' parts by absolute path: a generated project resolves a relative one
    /// against its own folder, under the project's .cache, where no part is.
    [Fact]
    public void AProjectOpenedByARelativePathNamesItsPartsByAbsolutePath()
    {
        using Bed bed = new Bed();
        string relative = IoPath.Join(Bed.RootName, "Native Game");
        Assert.True(ProjectBuild.Generate(relative, bed.Settings, bed.Checkout,
            out string error).IsOk, error);
        string solution = bed.Read("NativeGame.slnx").Replace('\\', '/');
        Assert.Contains(
            $"{bed.ProjectDirectory}/Plugins/NativeGame/NativeGame.Engine".Replace('\\', '/'),
            solution, StringComparison.Ordinal);
        Assert.DoesNotContain($"\"{Bed.RootName}/", solution, StringComparison.Ordinal);
    }

    /// A generate that changes nothing writes nothing, so the build after it has nothing to do; a
    /// change rewrites only what it changes.
    [Fact]
    public void AGenerateThatChangesNothingWritesNothing()
    {
        using Bed bed = new Bed();
        Assert.True(ProjectBuild.Generate(bed.ProjectDirectory, bed.Settings, bed.Checkout,
            out string error).IsOk, error);
        string solution = IoPath.Join(ProjectBuild.Directory(bed.ProjectDirectory),
            "NativeGame.slnx");
        Assert.True(FileSystem.TryStat(solution, out long size, out long ticks));
        string program = IoPath.Join(ProjectBuild.Directory(bed.ProjectDirectory),
            "NativeGamePlayer", "Program.cs");
        string text = bed.Read("NativeGamePlayer/Program.cs");

        // Past the file system's timestamp step, so a write would show.
        System.Threading.Thread.Sleep(50);
        Assert.True(ProjectBuild.Generate(bed.ProjectDirectory, bed.Settings, bed.Checkout,
            out error).IsOk, error);
        Assert.True(FileSystem.TryStat(solution, out long sizeAgain, out long ticksAgain)
            && (sizeAgain == size) && (ticksAgain == ticks));
        File.WriteAllText(program, "// changed by hand\n");
        Assert.True(ProjectBuild.Generate(bed.ProjectDirectory, bed.Settings, bed.Checkout,
            out error).IsOk, error);
        Assert.Equal(text, bed.Read("NativeGamePlayer/Program.cs"));
    }

    /// A package whose folder lacks a manifest of its id, or a part's project, refuses the build,
    /// saying which; an entry with no path (an engine plugin) is not a package.
    [Fact]
    public void APackageMissingItsManifestOrAPartsProjectRefusesTheBuild()
    {
        using Bed bed = new Bed();
        bed.Settings.Plugins.Add(new EnabledPlugin { Id = "imgui" });
        List<ProjectPackage> packages = [];
        List<string> problems = [];
        ProjectBuild.Packages(bed.ProjectDirectory, bed.Settings, packages, problems);
        Assert.True((packages.Count == 1) && (problems.Count == 0),
            "the engine plugin is not a package");
        Assert.Equal("NativeGame", packages[0].Name);
        Assert.Equal(2, packages[0].Parts.Count);

        _ = FileSystem.DeleteFile(IoPath.Join(bed.ProjectDirectory, "Plugins", "NativeGame",
            "NativeGame.Editor", "NativeGame.Editor.csproj"));
        Assert.Equal(Core.ErrorCode.InvalidArgument,
            ProjectBuild.Generate(bed.ProjectDirectory, bed.Settings, bed.Checkout,
                out string error).Error);
        Assert.Contains("its Editor part has no project", error, StringComparison.Ordinal);

        bed.Settings.Plugins[0].Id = "other";
        Assert.Equal(Core.ErrorCode.InvalidArgument,
            ProjectBuild.Generate(bed.ProjectDirectory, bed.Settings, bed.Checkout, out error)
                .Error);
        Assert.Contains("holds no Plugin.xml of that id", error, StringComparison.Ordinal);
        Assert.False(FileSystem.DirectoryExists(ProjectBuild.Directory(bed.ProjectDirectory)),
            "nothing written");
    }

    /// A preset's template config names the build it is made from: Release a ShippingRelease build,
    /// Profile a Release one; the player is built in Debug and in each config a preset for this host
    /// exports with, once each; a preset for another platform takes a template, not this build.
    [Fact]
    public void ThePlayerIsBuiltInDebugAndEachHostPresetsConfig()
    {
        Assert.Equal("ShippingRelease", ProjectBuild.BuildConfigFor(string.Empty));
        Assert.Equal("ShippingRelease", ProjectBuild.BuildConfigFor("Release"));
        Assert.Equal("Release", ProjectBuild.BuildConfigFor("Profile"));
        Assert.Equal("Debug", ProjectBuild.BuildConfigFor("Debug"));

        ExportPresetSet presets = new ExportPresetSet();
        foreach (string config in (string[])["", "Profile", "Release", "Debug"])
        {
            presets.Presets.Add(new ExportPreset
            {
                Platform = BuildLayout.HostPlatformName,
                Config = config,
            });
        }

        presets.Presets.Add(new ExportPreset { Platform = "Web", Config = "Profile" });
        List<string> configs = [];
        ProjectBuild.PlayerConfigs(presets, configs);
        Assert.Equal(["Debug", "ShippingRelease", "Release"], configs);
    }

    /// The SDK's driver is looked for on PATH alone: the first directory holding it, none for a path
    /// without it.
    [Fact]
    public void TheBuildDriverIsTheFirstOnThePath()
    {
        using Bed bed = new Bed();
        string first = IoPath.Join(bed.Root, "first");
        string second = IoPath.Join(bed.Root, "second");
        string file = BuildLayout.ExecutableName("dotnet");
        Bed.Write(second, file, string.Empty);
        Assert.True(FileSystem.CreateDirectory(first));
        string searchPath = OperatingSystem.IsWindows()
            ? $"{first};;{second}"
            : $"{first}::{second}";
        Assert.True(ProjectBuild.FindOnPath(searchPath, "dotnet", out string found));
        Assert.Equal(IoPath.Join(second, file), found);
        Bed.Write(first, file, string.Empty);
        Assert.True(ProjectBuild.FindOnPath(searchPath, "dotnet", out found)
            && (found == IoPath.Join(first, file)), found);
        Assert.False(ProjectBuild.FindOnPath(first, "Nothing", out found));
    }

    /// Build Project is refused outside an engine checkout and for a project with no package of its
    /// own, before anything runs.
    [Fact]
    public void BuildProjectNeedsACheckoutAndAPackage()
    {
        using Bed bed = new Bed();
        ExportPresetSet presets = new ExportPresetSet();
        Assert.Equal(Core.ErrorCode.NotSupported,
            ProjectBuild.Build(bed.ProjectDirectory, bed.Settings, presets, bed.ProjectDirectory,
                out string error).Error);
        Assert.Contains("needs an engine checkout", error, StringComparison.Ordinal);
        string dataRoot = IoPath.Join(bed.Checkout, "Data");
        bed.Settings.Plugins.Clear();
        Assert.False(ProjectBuild.HasPackages(bed.Settings));
        Assert.Equal(Core.ErrorCode.NotFound,
            ProjectBuild.Build(bed.ProjectDirectory, bed.Settings, presets, dataRoot, out error)
                .Error);
        Assert.Contains("no package of its own", error, StringComparison.Ordinal);
        Assert.False(FileSystem.DirectoryExists(ProjectBuild.Directory(bed.ProjectDirectory)),
            "nothing generated");
    }

    /// A build is finished when its executables are there: the editor in Debug first, then the
    /// player in each config, the first missing one named.
    [Fact]
    public void ABuildIsFinishedWhenItsExecutablesAreThere()
    {
        using Bed bed = new Bed();
        List<string> configs = ["Debug", "Release"];
        string editor = ProjectBuild.ExecutablePath(bed.ProjectDirectory, "NativeGame", true,
            "Debug");
        string debugPlayer = ProjectBuild.ExecutablePath(bed.ProjectDirectory, "NativeGame", false,
            "Debug");
        string releasePlayer = ProjectBuild.ExecutablePath(bed.ProjectDirectory, "NativeGame",
            false, "Release");
        Assert.True(ProjectBuild.FindUnbuilt(bed.ProjectDirectory, "NativeGame", configs,
            out string unbuilt) && (unbuilt == editor), unbuilt);
        Bed.WriteAbsolute(editor, "#!editor\n");
        Assert.True(ProjectBuild.FindUnbuilt(bed.ProjectDirectory, "NativeGame", configs,
            out unbuilt) && (unbuilt == debugPlayer), unbuilt);
        Bed.WriteAbsolute(debugPlayer, "#!player\n");
        Assert.True(ProjectBuild.FindUnbuilt(bed.ProjectDirectory, "NativeGame", configs,
            out unbuilt) && (unbuilt == releasePlayer), unbuilt);
        Bed.WriteAbsolute(releasePlayer, "#!player\n");
        Assert.False(ProjectBuild.FindUnbuilt(bed.ProjectDirectory, "NativeGame", configs,
            out unbuilt));
        Assert.Empty(unbuilt);
    }

    /// The project's player is fresh when built and newer than every file of its packages, a file in
    /// a part's folder included.
    [Fact]
    public void ThePlayerIsFreshWhenNewerThanEveryPackageFile()
    {
        using Bed bed = new Bed();
        Assert.Equal(Core.ErrorCode.NotFound,
            ProjectBuild.FreshPlayer(bed.ProjectDirectory, bed.Settings, "Debug",
                out string player).Error);
        System.Threading.Thread.Sleep(50);
        Bed.WriteAbsolute(player, "#!player\n");
        Assert.True(ProjectBuild.FreshPlayer(bed.ProjectDirectory, bed.Settings, "Debug",
            out player).IsOk);
        Assert.Equal(Core.ErrorCode.NotFound,
            ProjectBuild.FreshPlayer(bed.ProjectDirectory, bed.Settings, "Release", out player)
                .Error);
        System.Threading.Thread.Sleep(50);
        Bed.Write(bed.ProjectDirectory, "Plugins/NativeGame/NativeGame.Engine/Part.cs",
            "// changed\n");
        Assert.Equal(Core.ErrorCode.InvalidArgument,
            ProjectBuild.FreshPlayer(bed.ProjectDirectory, bed.Settings, "Debug", out player)
                .Error);
    }

    /// A checkout with the files the build reads (the startup projects and the engine's solution),
    /// and a project with one package of an Engine and an Editor part.
    private sealed class Bed : IDisposable
    {
        public Bed()
        {
            _ = FileSystem.RemoveDirectoryRecursive(RootName);
            Root = IoPath.Join(FileSystem.CurrentDirectory, RootName);
            Checkout = IoPath.Join(Root, "checkout");
            ProjectDirectory = IoPath.Join(Root, "Native Game");
            Write(Checkout, "Code/DiligentEngine.slnx", "<Solution>\n</Solution>\n");
            Write(Checkout, $"Code/{ProjectBuild.EditorStartupProject}", string.Empty);
            Write(Checkout, $"Code/{ProjectBuild.PlayerStartupProject}", string.Empty);
            Assert.True(FileSystem.CreateDirectory(IoPath.Join(Checkout, "Data")));

            Settings.Name = "Native Game";
            Settings.Plugins.Add(new EnabledPlugin
            {
                Id = "nativegame",
                Path = "Plugins/NativeGame",
            });
            PluginManifest manifest = new PluginManifest
            {
                Id = "nativegame",
                Name = "Native Game",
                Version = "0.1.0",
                EngineVersion = "0.1",
            };
            foreach (string kind in (string[])["Engine", "Editor"])
            {
                manifest.Parts.Add(new PluginManifestPart { Kind = kind });
            }

            Assert.True(manifest.Write().TryGetValue(out string? xml));
            Write(ProjectDirectory, "Plugins/NativeGame/Plugin.xml", xml!);
            Write(ProjectDirectory,
                "Plugins/NativeGame/NativeGame.Engine/NativeGame.Engine.csproj", string.Empty);
            Write(ProjectDirectory,
                "Plugins/NativeGame/NativeGame.Editor/NativeGame.Editor.csproj", string.Empty);
        }

        public static string RootName => "scratch_project_build";

        public string Root { get; }

        public string Checkout { get; }

        public string ProjectDirectory { get; }

        public ProjectSettings Settings { get; } = new ProjectSettings();

        public static void Write(string directory, string relative, string text) =>
            WriteAbsolute(IoPath.Join(directory, relative), text);

        public static void WriteAbsolute(string path, string text)
        {
            string? parent = IoPath.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(parent))
            {
                _ = System.IO.Directory.CreateDirectory(parent);
            }

            File.WriteAllText(path, text);
        }

        public string Read(string relative)
        {
            string path = IoPath.Join(ProjectBuild.Directory(ProjectDirectory), relative);
            Assert.True(File.Exists(path), path);
            return File.ReadAllText(path, Encoding.UTF8);
        }

        public void Dispose() => FileSystem.RemoveDirectoryRecursive(RootName);
    }
}
