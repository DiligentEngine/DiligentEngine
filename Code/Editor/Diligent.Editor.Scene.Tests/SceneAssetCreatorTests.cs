using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Render;
using Diligent.Pipeline.Core;
using Diligent.Scenes;
using Diligent.Scenes.Pipeline;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Core.Math;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Scene.Tests;

/// The scene and prefab creators (Scenes.Pipeline) over a real project.
public class SceneAssetCreatorTests
{
    [Fact]
    public void CreateSceneInstanceMakesUniquelyNamedSceneDocuments()
    {
        SceneResources.RegisterAll();

        string dir = Scratch("scratch_editor_scene_test_project");
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);

            EditorContext ctx = new EditorContext();
            ctx.SetProject(project);

            // No group: nothing.
            Assert.Null(SceneCreators.CreateScene(null));

            AssetCreationContext creation = new AssetCreationContext(null,
                project.SourceDb.RootGroup, null);

            Instance? first = SceneCreators.CreateScene(creation.TargetOr("Scenes"));
            Assert.NotNull(first);
            Assert.Equal("Scene", first.Name);
            Assert.Equal("Scenes/Scene", first.GetPath());
            Assert.True(AssetTypeNames.Matches(first.TypeName, "SceneDocument"));

            // The primary object materialised and round trips.
            SceneDocument? doc = first.ReadObject() as SceneDocument;
            Assert.NotNull(doc);
            Assert.Equal("Scene", doc.Name);

            // A second create picks a unique name in the same group.
            Instance? second = SceneCreators.CreateScene(creation.TargetOr("Scenes"));
            Assert.NotNull(second);
            Assert.Equal("Scene.2", second.Name);
            Assert.NotEqual(first.Id, second.Id);

            // A prefab lands under Prefabs/ with one root entity in its payload.
            Instance? prefab = SceneCreators.CreatePrefab(creation.TargetOr("Prefabs"));
            Assert.NotNull(prefab);
            Assert.Equal("Prefabs/Prefab", prefab.GetPath());

            IStream? payload = prefab.ReadData("scene");
            Assert.NotNull(payload);

            using Diligent.Scenes.Scene level = new Diligent.Scenes.Scene("level");
            EntityHandle root = PrefabSpawn.Spawn(level, payload, prefab.Id);
            Assert.True(root.IsAssigned);
            Assert.Equal("Prefab", level.GetEntityName(root));
            Assert.Equal(1u, level.EntityCount);
            (payload as IDisposable)?.Dispose();
            ctx.SetProject(null);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    [Fact]
    public void ANewSceneInstanceIsSeededWithADirectionalSun()
    {
        SceneResources.RegisterAll();

        string dir = Scratch("scratch_newscene_seed_project");
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);

            EditorContext ctx = new EditorContext();
            ctx.SetProject(project);

            Instance? instance = SceneCreators.CreateScene(new AssetCreationContext(null,
                project.SourceDb.RootGroup, null).TargetOr("Scenes"));
            Assert.NotNull(instance);

            using Diligent.Scenes.Scene loaded = new Diligent.Scenes.Scene();
            LightComponentManager lights = loaded.AddSystem<LightComponentManager>();
            Assert.True(SceneStorage.LoadScene(instance, loaded).IsOk);

            EntityHandle sun = loaded.FindEntityByName("Sun");
            Assert.True(sun.IsAssigned);
            Assert.True(lights.HasComponent(sun));

            ref LightComponent light = ref lights.Edit(sun);
            Assert.Equal(LightType.Directional, light.Type);
            Assert.True(light.CastsShadows);

            // 40 degrees down, travelling toward +X and +Z, and strong enough that a first mesh's
            // shadow reads (the sky fills a weak sun's shadow in).
            Float3 forward = RotateVector(loaded.GetLocalTransform(sun).Rotation,
                new Float3(0, 0, -1));
            Assert.True(System.Math.Abs(forward.Y - -0.6428f) < 0.01f, "sin 40 degrees");
            Assert.True(forward.X > 0.5f);
            Assert.True(forward.Z > 0.5f);
            Assert.True(System.Math.Abs(light.Intensity - 4.0f) < 0.0001f);
            ctx.SetProject(null);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    private static string Scratch(string name)
    {
        string path = CorePath.Join(FileSystem.CurrentDirectory, name);
        _ = FileSystem.RemoveDirectoryRecursive(path);
        return path;
    }
}
