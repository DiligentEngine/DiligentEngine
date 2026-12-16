using System;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Geometry.Pipeline;
using Diligent.Pipeline.Core;
using Diligent.Resource;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Xunit;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project.Tests;

/// A project with a cube mesh a scene references, an unreferenced one beside it, the scene as the
/// default, a mesh builder, a host template made of a stand in player, and the scanner the pruning
/// needs. The scratch directories are removed with the fixture.
public sealed class ExportProjectFixture : IDisposable
{
    public ExportProjectFixture(string name)
    {
        string cwd = FileSystem.CurrentDirectory;
        ProjectDirectory = IoPath.Join(cwd, $"{name}_proj");
        ToolDirectory = IoPath.Join(cwd, $"{name}_tool");
        OutRoot = IoPath.Join(cwd, $"{name}_out");
        _ = FileSystem.RemoveDirectoryRecursive(ProjectDirectory);
        _ = FileSystem.RemoveDirectoryRecursive(ToolDirectory);
        _ = FileSystem.RemoveDirectoryRecursive(OutRoot);
        GeometryResources.RegisterAll();
        SceneResources.RegisterAll();
        GeometryPipeline.RegisterAll();

        // No language and no plugin: the fake template has none.
        Assert.True(EditorProject.Create(ProjectDirectory, "Export", [], []).IsOk);
        EditorProject? project = EditorProject.Open(ProjectDirectory);
        Assert.NotNull(project);
        Project = project;
        Group? meshes = Project.SourceDb.RootGroup.CreateGroup("Meshes");
        Assert.NotNull(meshes);
        ReferencedMeshId = AuthorMesh(meshes, "Referenced");
        UnreferencedMeshId = AuthorMesh(meshes, "Unreferenced");
        Group? scenes = Project.SourceDb.RootGroup.CreateGroup("Scenes");
        Assert.NotNull(scenes);
        Instance? sceneInstance = scenes.CreateInstance("Main", McpDocumentNames.SceneDocumentName);
        Assert.NotNull(sceneInstance);
        SceneId = sceneInstance.Id;
        {
            using Scene scene = new Scene("Main");
            _ = scene.AddSystem<MeshComponentManager>();
            EntityHandle e = scene.CreateEntity("Box");
            scene.GetSystem<MeshComponentManager>()!.Add(e).Mesh.SetId(ReferencedMeshId);
            Assert.True(SceneStorage.SaveScene(scene, sceneInstance).IsOk);
        }

        Project.Settings.DefaultSceneId = SceneId;
        Project.Settings.DefaultScene = "Scenes/Main";
        Assert.True(Project.SaveSettings().IsOk);
        _ = Builders.Register(new StaticMeshAssetBuilder());

        // The host template: a stand in player in the tool directory, with a sidecar.
        Assert.True(FileSystem.CreateDirectory(ToolDirectory));
        System.IO.File.WriteAllText(
            IoPath.Join(ToolDirectory, BuildLayout.ExecutableName(BuildLayout.PlayerBaseName)),
            "#!player\n");
        System.IO.File.WriteAllText(IoPath.Join(ToolDirectory, "libfoo.so"), "so\n");
        Templates.Refresh(string.Empty, ToolDirectory);
    }

    public string ProjectDirectory { get; }

    public string ToolDirectory { get; }

    public string OutRoot { get; }

    public EditorProject Project { get; }

    public BuilderRegistry Builders { get; } = new BuilderRegistry();

    public TemplateRegistry Templates { get; } = new TemplateRegistry();

    /// What publishes the player of every export but an Android app's: a stand-in that writes one.
    public StandInPublisher Publisher { get; } = new StandInPublisher();

    public Guid ReferencedMeshId { get; }

    public Guid UnreferencedMeshId { get; }

    public Guid SceneId { get; }

    public static SceneReferenceScanner Scanner => Scan;

    /// The engine data root the shader cook reads, found the way every executable does.
    public static string DataRootPath()
    {
        string path = DataRoot.FindDataRoot();
        Assert.False(string.IsNullOrEmpty(path), "the Data/.dataroot walk from the test binary");
        return path;
    }

    public static ExportPreset HostPreset(string name, string subdir) => new ExportPreset
    {
        Name = name,
        Platform = BuildLayout.HostPlatformName,
        OutputSubdir = subdir,
    };

    public static Guid AuthorMesh(Group group, string name)
    {
        ArgumentNullException.ThrowIfNull(group);
        Instance? instance = group.CreateInstance(name, typeof(StaticMeshAsset).FullName!);
        Assert.NotNull(instance);
        StaticMesh cube = Primitives.Cube(2.0f);
        StaticMeshAsset asset = new StaticMeshAsset();
        MeshImporter.Import(cube, asset);
        Assert.True(MeshAssetStorage.WriteStatic(instance, asset).IsOk);
        return instance.Id;
    }

    public void Dispose()
    {
        Project.Dispose();
        _ = FileSystem.RemoveDirectoryRecursive(ProjectDirectory);
        _ = FileSystem.RemoveDirectoryRecursive(ToolDirectory);
        _ = FileSystem.RemoveDirectoryRecursive(OutRoot);
    }

    /// The pruning scanner: the scene loaded over the mesh manager, its Refs collected through a
    /// factory less resource manager, plus its pending prefabs.
    private static void Scan(Instance instance, ContentDatabase database,
        SceneReferences outReferences)
    {
        using Scene scene = new Scene();
        _ = scene.AddSystem<MeshComponentManager>();
        if (SceneStorage.LoadScene(instance, scene).IsError)
        {
            return;
        }

        using ResourceManager collector = new ResourceManager(database);
        SceneResolve.ResolveSceneResources(scene, collector);
        collector.CollectUnresolved(outReferences.Resources);
        scene.ForEachPendingPrefabInstance(pending =>
            outReferences.Prefabs.Add(pending.PrefabId));
    }
}

/// Writes a player the way a publish lays one out: the executable, a library, a symbol file and
/// the shader compiler, or refuses.
public sealed class StandInPublisher : IPlayerPublisher
{
    public string Refusal = string.Empty;

    public string PlayerName = string.Empty;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("As the interface.")]
    public bool Publish(EditorProject project, ExportPreset preset, string dataRoot,
        string playerName, string outDirectory, out string refusal)
    {
        refusal = Refusal;
        PlayerName = playerName;
        if (Refusal.Length != 0)
        {
            return false;
        }

        // A browser build's publish: the site in wwwroot/, and the build's own files beside it.
        if (preset.Platform == PlayerProject.WebPlatform)
        {
            System.IO.Directory.CreateDirectory(IoPath.Join(outDirectory, "wwwroot",
                "_framework"));
            foreach (string file in new[] { "wwwroot/index.html", "wwwroot/main.js",
                "wwwroot/_framework/dotnet.native.wasm", "web.config" })
            {
                System.IO.File.WriteAllText(IoPath.Join(outDirectory, file), "published");
            }

            return true;
        }

        System.IO.Directory.CreateDirectory(IoPath.Join(outDirectory, "runtimes"));
        foreach (string file in new[] { playerName, "libbar.so", playerName + ".pdb",
            "libdxcompiler.so", "runtimes/extra.json" })
        {
            System.IO.File.WriteAllText(IoPath.Join(outDirectory, file), "published");
        }

        return true;
    }
}
