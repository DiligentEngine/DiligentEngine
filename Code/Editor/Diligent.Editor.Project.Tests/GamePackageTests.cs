using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Engine.Project;
using Diligent.Runtime;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// Add Native Code's scaffold: the game's package, the NativeSample shape with the game's name.
///
/// WHAT THE ASSERTIONS LOOK AT CHANGED WITH THE SCAFFOLD: a part's folder holds a `.csproj` and a
/// `.cs`, its project references the library of the service its host hands it, and its source
/// registers from a module initializer. The cases are the Beef's.
public sealed class GamePackageTests
{
    private const string RootName = "scratch_game_package";

    /// The package is Code/&lt;Game&gt; with its manifest and an Engine part named for the game, the
    /// project enables it and saves, and the project's build finds it.
    [Fact]
    public void TheGamesPackageIsScaffoldedEnabledAndSaved()
    {
        using Scratch scratch = new Scratch(RootName);
        Assert.True(FileSystem.CreateDirectory(scratch.Path));
        string dir = IoPath.Join(scratch.Path, "Native Game");
        Assert.True(EditorProject.Create(dir, "Native Game").IsOk);
        {
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            Assert.True(GamePackage.Scaffold(project, [PluginPartKind.Engine]).IsOk);
            EnabledPlugin? entry = project.Settings.FindPlugin("nativegame");
            Assert.NotNull(entry);
            Assert.Equal("Code/NativeGame", entry.Path);
            Assert.Empty(entry.Platforms);
        }

        string package = IoPath.Join(dir, "Code", "NativeGame");
        PluginManifest manifest = new PluginManifest();
        Assert.True(PluginManifest.Load(package, manifest).IsOk);
        Assert.Equal("nativegame", manifest.Id);
        Assert.Equal("Native Game", manifest.Name);
        Assert.Equal("0.1.0", manifest.Version);
        Assert.Equal($"{EngineVersion.Major}.{EngineVersion.Minor}", manifest.EngineVersion);
        Assert.Single(manifest.Parts);
        Assert.True(manifest.HasPart(PluginPartKind.Engine));

        // A new package supports every platform a game exports to, Android among them.
        foreach (ExportPlatform platform in ExportPlatform.All)
        {
            Assert.NotNull(manifest.FindPlatform(platform.Tag));
        }

        Assert.NotNull(manifest.FindPlatform("Android64"));

        string partProject = Read(IoPath.Join(package, "NativeGame.Engine",
            "NativeGame.Engine.csproj"));
        Assert.Contains("<AssemblyName>NativeGame.Engine</AssemblyName>", partProject,
            StringComparison.Ordinal);
        Assert.Contains("Diligent.Runtime", partProject, StringComparison.Ordinal);
        Assert.Contains("NativeGame.Engine.Plugin.xml", partProject, StringComparison.Ordinal);

        string source = Read(IoPath.Join(package, "NativeGame.Engine",
            "NativeGameEnginePart.cs"));
        Assert.Contains("namespace NativeGame;", source, StringComparison.Ordinal);
        Assert.Contains("class NativeGameEnginePart : PluginPart", source,
            StringComparison.Ordinal);
        Assert.Contains("public override string PluginId => \"nativegame\";", source,
            StringComparison.Ordinal);
        Assert.Contains("PluginRegistry.Register(new NativeGameEnginePart());", source,
            StringComparison.Ordinal);
        Assert.Contains("[ModuleInitializer]", source, StringComparison.Ordinal);
        Assert.DoesNotContain("@T@", source, StringComparison.Ordinal);

        // Saved: a reopened project enables it, and its build takes the package.
        using EditorProject? reopened = EditorProject.Open(dir);
        Assert.NotNull(reopened);
        Assert.NotNull(reopened.Settings.FindPlugin("nativegame"));
        List<ProjectPackage> packages = [];
        List<string> problems = [];
        ProjectPackages.Packages(dir, reopened.Settings, packages, problems);
        Assert.True((packages.Count == 1) && (problems.Count == 0),
            (problems.Count == 0) ? string.Empty : problems[0]);
        Assert.Single(packages[0].Parts);
    }

    /// It never overwrites the game's code: a project that already enables the id, or holds the
    /// folder, is refused and left as it was.
    [Fact]
    public void AnEnabledIdOrAnExistingFolderIsRefused()
    {
        using Scratch scratch = new Scratch(RootName + "_refused");
        Assert.True(FileSystem.CreateDirectory(scratch.Path));
        string dir = IoPath.Join(scratch.Path, "Game");
        // A native game: no script language, and no plugin to count.
        Assert.True(EditorProject.Create(dir, "Game", [], []).IsOk);
        using EditorProject? project = EditorProject.Open(dir);
        Assert.NotNull(project);
        Assert.True(GamePackage.Scaffold(project, [PluginPartKind.Engine]).IsOk);
        string source = IoPath.Join(dir, "Code", "Game", "Game.Engine", "GameEnginePart.cs");
        const string Edited = "// the game's own code\n";
        File.WriteAllText(source, Edited);
        Assert.Equal(ErrorCode.AlreadyExists,
            GamePackage.Scaffold(project, [PluginPartKind.Engine]).Error);

        EnabledPlugin? entry = project.Settings.FindPlugin("game");
        Assert.NotNull(entry);
        _ = project.Settings.Plugins.Remove(entry);
        Assert.Equal(ErrorCode.AlreadyExists,
            GamePackage.Scaffold(project, [PluginPartKind.Engine]).Error);
        Assert.Empty(project.Settings.Plugins);
        Assert.Equal(Edited, Read(source));
    }

    // THE BEEF'S FOURTH CASE IS NOT HERE, and the reason is decision 5's clean break rather than
    // anything about the scaffold. `NativeSampleEnablesItsOwnPackage` read
    // `Data/SampleProjects/NativeSample`'s own Plugin.xml and Project.xml, which the BEEF wrote:
    // their `dataVersions` envelope names the type by the Beef's id (17008328439509122599 for
    // `Sedulous.Runtime.PluginManifest`), and this engine hashes `Diligent.Runtime.PluginManifest`
    // instead, so the read is refused with NotSupported. MEASURED, not assumed: a probe over that
    // exact file answers `ok=False err=NotSupported`. The case comes back when the samples' data is
    // rewritten by this engine, which is the last block of the port.

    /// A package gains the parts asked for that it lacks, its manifest listing every part in load
    /// order; each part's project references the library of the service its host hands it, and its
    /// source finds that service; the project's build takes them all. Parts all there are refused.
    [Fact]
    public void APackageGainsThePartsItLacksInLoadOrderEachFindingItsService()
    {
        using Scratch scratch = new Scratch(RootName + "_parts");
        Assert.True(FileSystem.CreateDirectory(scratch.Path));
        string dir = IoPath.Join(scratch.Path, "Game");
        // A native game: no script language, and no plugin to count.
        Assert.True(EditorProject.Create(dir, "Game", [], []).IsOk);
        using EditorProject? project = EditorProject.Open(dir);
        Assert.NotNull(project);
        GamePackageInfo info = new GamePackageInfo();
        Assert.False(GamePackage.Find(project, info));
        Assert.Equal("Code/Game", info.Path);
        Assert.Equal("game", info.Id);
        Assert.True(GamePackage.Scaffold(project, [PluginPartKind.Engine]).IsOk);
        Assert.True(GamePackage.Scaffold(project,
            [PluginPartKind.Editor, PluginPartKind.Engine, PluginPartKind.Pipeline]).IsOk);
        Assert.True(GamePackage.Find(project, info));
        Assert.Equal(
            [PluginPartKind.Engine, PluginPartKind.Pipeline, PluginPartKind.Editor],
            info.Parts);
        Assert.Single(project.Settings.Plugins);

        PluginManifest manifest = new PluginManifest();
        Assert.True(PluginManifest.Load(IoPath.Join(dir, "Code", "Game"), manifest).IsOk);
        Assert.Equal("Engine", manifest.Parts[0].Kind);
        Assert.Equal("Pipeline", manifest.Parts[1].Kind);
        Assert.Equal("Editor", manifest.Parts[2].Kind);

        string pipelineProject = Read(IoPath.Join(dir, "Code", "Game", "Game.Pipeline",
            "Game.Pipeline.csproj"));
        Assert.Contains("<AssemblyName>Game.Pipeline</AssemblyName>", pipelineProject,
            StringComparison.Ordinal);
        Assert.Contains("Diligent.Pipeline.Importer", pipelineProject, StringComparison.Ordinal);
        string pipelineSource = Read(IoPath.Join(dir, "Code", "Game", "Game.Pipeline",
            "GamePipelinePart.cs"));
        Assert.Contains("using Diligent.Pipeline.Importer;", pipelineSource,
            StringComparison.Ordinal);
        Assert.Contains("context.Find<PipelinePluginServices>()", pipelineSource,
            StringComparison.Ordinal);
        Assert.Contains("public override PluginPartKind Kind => PluginPartKind.Pipeline;",
            pipelineSource, StringComparison.Ordinal);
        Assert.Contains("class GamePipelinePart", pipelineSource, StringComparison.Ordinal);

        string editorSource = Read(IoPath.Join(dir, "Code", "Game", "Game.Editor",
            "GameEditorPart.cs"));
        Assert.Contains("context.Find<EditorContext>()", editorSource, StringComparison.Ordinal);
        Assert.DoesNotContain("@", editorSource, StringComparison.Ordinal);
        Assert.Contains("Diligent.Editor.Core",
            Read(IoPath.Join(dir, "Code", "Game", "Game.Editor", "Game.Editor.csproj")),
            StringComparison.Ordinal);

        List<ProjectPackage> packages = [];
        List<string> problems = [];
        ProjectPackages.Packages(dir, project.Settings, packages, problems);
        Assert.Single(packages);
        Assert.Equal(3, packages[0].Parts.Count);
        Assert.Empty(problems);
        Assert.Equal(ErrorCode.AlreadyExists,
            GamePackage.Scaffold(project, [PluginPartKind.Pipeline, PluginPartKind.Editor]).Error);
    }

    /// The game's package is the project's package under Code/, whatever its id: a project named
    /// otherwise (renamed, or named as the Shader Gallery sample is, its package `gallery`) finds
    /// it there and adds a part to it rather than scaffolding a second package, and a local plugin
    /// under Plugins/ is never taken for it.
    [Fact]
    public void TheGamesPackageIsThePackageUnderCode()
    {
        using Scratch scratch = new Scratch(RootName + "_code");
        Assert.True(FileSystem.CreateDirectory(scratch.Path));
        string dir = IoPath.Join(scratch.Path, "Lantern Hall");
        Assert.True(EditorProject.Create(dir, "Lantern Hall", [], []).IsOk);
        using EditorProject? project = EditorProject.Open(dir);
        Assert.NotNull(project);

        WritePackage(dir, "Plugins/Weather", "weather");
        project.Settings.EnablePlugin("weather").Path = "Plugins/Weather";
        string package = WritePackage(dir, "Code/Lantern", "lantern");
        project.Settings.EnablePlugin("lantern").Path = "Code/Lantern";
        Assert.True(project.SaveSettings().IsOk);

        GamePackageInfo info = new GamePackageInfo();
        Assert.True(GamePackage.Find(project, info));
        Assert.Equal("lantern", info.Id);
        Assert.Equal("Code/Lantern", info.Path);
        Assert.Equal("Lantern", info.Name);
        Assert.Equal([PluginPartKind.Engine], info.Parts);

        Assert.True(GamePackage.Scaffold(project, [PluginPartKind.Editor]).IsOk);
        Assert.True(File.Exists(IoPath.Join(package, "Lantern.Editor", "Lantern.Editor.csproj")));
        Assert.Contains("public override string PluginId => \"lantern\";",
            Read(IoPath.Join(package, "Lantern.Editor", "LanternEditorPart.cs")),
            StringComparison.Ordinal);
        Assert.False(FileSystem.DirectoryExists(IoPath.Join(dir, "Code", "LanternHall")));
        Assert.True(GamePackage.Find(project, info));
        Assert.Equal([PluginPartKind.Engine, PluginPartKind.Editor], info.Parts);
        Assert.Equal(2, project.Settings.Plugins.Count);
    }

    /// A package at `path` under the project: its Plugin.xml of `id` and an Engine part's project.
    private static string WritePackage(string projectDirectory, string path, string id)
    {
        string package = IoPath.Join(projectDirectory, path);
        string name = IoPath.GetFileName(package);
        Assert.True(FileSystem.CreateDirectory(IoPath.Join(package, name + ".Engine")));
        Assert.True(FileSystem.WriteFile(IoPath.Join(package, name + ".Engine",
            name + ".Engine.csproj"), "<Project />"u8).IsOk);
        PluginManifest manifest = new PluginManifest { Id = id, Name = name };
        manifest.Parts.Add(new PluginManifestPart { Kind = "Engine" });
        Assert.True(manifest.Write().TryGetValue(out string? xml));
        Assert.True(FileSystem.WriteFile(IoPath.Join(package, PluginManifest.FileName),
            Encoding.UTF8.GetBytes(xml!)).IsOk);
        return package;
    }

    private static string Read(string path)
    {
        Assert.True(File.Exists(path), path);
        return File.ReadAllText(path, Encoding.UTF8);
    }

    /// A scratch folder under the working directory, gone at the end of the case.
    private sealed class Scratch : IDisposable
    {
        public Scratch(string name)
        {
            Path = IoPath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Path);
        }

        public string Path { get; }

        public void Dispose() => FileSystem.RemoveDirectoryRecursive(Path);
    }
}
