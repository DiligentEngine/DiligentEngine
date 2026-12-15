using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Composition;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Resource;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Xunit;
using static Diligent.Core.Math;
using static Diligent.Xml.Serialization.XmlFormat;
using CorePath = Diligent.Core.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Scene.Tests;

/// The scene thumbnail generators' registration and staging protocol, against a resource manager
/// with nothing to give: what a missing asset looks like to a generator.
public class SceneThumbnailTests
{
    private static string Scratch() =>
        CorePath.Join(FileSystem.CurrentDirectory, "scratch_scene_thumb_tests");

    [Fact]
    public void RegistrationAddsEveryGenerator()
    {
        ThumbnailService service = new ThumbnailService();
        EditorContext context = new EditorContext();
        SceneThumbnailGenerators.Register(service, context);

        // The particle effect's comes with its plugin.
        Assert.Equal(6, service.SceneGeneratorCount);
    }

    [Fact]
    public void AMeshThatCannotBeBoundFailsAndUnstageParksTheDisplayEntity()
    {
        string dir = Scratch();
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        FileSystem.CreateDirectory(dir);
        try
        {
            NativeFileSystem mount = new NativeFileSystem(dir);
            ContentDatabase database = new ContentDatabase(mount, XmlSerializerFactory(),
                "asset");
            ResourceManager resources = new ResourceManager(database);

            using Diligent.Scenes.Scene stage = new Diligent.Scenes.Scene("stage");
            _ = stage.AddSystem<MeshComponentManager>();
            _ = stage.AddSystem<LightComponentManager>();

            MeshThumbnailGenerator generator = new MeshThumbnailGenerator();
            List<string> names = [];
            generator.AssetTypeNames(names);
            Assert.Equal(2, names.Count);
            Assert.Equal("StaticMeshAsset", names[0]);
            Assert.False(generator.NeedsPrivateScene);

            ThumbnailFraming framing = new ThumbnailFraming();
            Guid missing = new Guid(7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 7);
            Assert.Equal(ThumbnailStageStep.Failed,
                generator.Stage(missing, stage, resources, ref framing));

            // The display entity and its sun were made.
            Assert.Equal(2u, stage.EntityCount);
            generator.Unstage(stage);

            // Parked, not destroyed.
            stage.ForEachEntity(e => Assert.False(stage.IsActive(e)));

            // A stage without the managers cannot show anything.
            using Diligent.Scenes.Scene bare = new Diligent.Scenes.Scene("bare");
            Assert.Equal(ThumbnailStageStep.Failed,
                generator.Stage(missing, bare, resources, ref framing));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// A scene's thumbnail is taken as its page last showed it: the view the page saved is part of
    /// the hash naming the picture, and the stage is handed that view; with none saved, a
    /// perspective shot from above that holds the scene's bounds.
    [Fact]
    public void ASceneIsShownAsItsPageLastShowedItTheViewNamingItsThumbnail()
    {
        string dir = CorePath.Join(FileSystem.CurrentDirectory, "scratch_scene_thumb_view");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            SceneResources.RegisterAll();

            SettingsStore store = new SettingsStore();
            EditorContext context = new EditorContext();
            context.SetProject(project);
            context.ProjectEditorSettings = store;

            Instance? level = project.SourceDb.RootGroup.CreateInstance("Level",
                typeof(SceneDocument).FullName!);
            Assert.NotNull(level);
            {
                using Diligent.Scenes.Scene authored = new Diligent.Scenes.Scene("authored");
                EngineSceneComposition.AddAllSceneManagers(authored);
                _ = authored.CreateEntity("Crate");
                Assert.True(SceneStorage.SaveScene(authored, level).IsOk);
            }

            string resourceDir = CorePath.Join(dir, "resources");
            FileSystem.CreateDirectory(resourceDir);
            NativeFileSystem mount = new NativeFileSystem(resourceDir);
            ContentDatabase database = new ContentDatabase(mount, XmlSerializerFactory(),
                "asset");
            ResourceManager resources = new ResourceManager(database);

            SceneThumbnailGenerator generator = new SceneThumbnailGenerator(context);
            ulong unviewed = generator.ContentHash(level);
            Assert.NotEqual(0u, unviewed);
            Assert.Equal(unviewed, generator.ContentHash(level));
            {
                using Diligent.Scenes.Scene stage = new Diligent.Scenes.Scene("stage");
                EngineSceneComposition.AddAllSceneManagers(stage);

                // The crate measured far from the origin.
                _ = stage.AddSystem<FarBox>();

                ThumbnailFraming framing = new ThumbnailFraming();
                Assert.Equal(ThumbnailStageStep.Ready,
                    generator.Stage(level.Id, stage, resources, ref framing));

                // Never viewed: in perspective from above the middle, just far enough back to
                // hold it.
                Assert.True(framing.HasView);
                Float3 center = FarBox.Box.Center();
                float radius = Length(FarBox.Box.Extents());
                Assert.True(System.Math.Abs(Length(framing.Eye - center)
                    - (radius / System.MathF.Sin(0.5f * 1.0472f))) < 0.01f);
                Assert.True(framing.Eye.Y > center.Y, "from above");
                generator.Unstage(stage);
            }

            // Its page closes having looked from somewhere: a new view, a new thumbnail, rendered
            // through that view.
            SceneViewCamera camera = new SceneViewCamera
            {
                Position = new Float3(40.0f, 12.0f, -8.0f),
                Yaw = 1.2f,
                Pitch = -0.3f,
                FocusDistance = 12.0f,
            };

            Assert.True(SceneViewPrefs.SaveView(store, level.Id, camera, []));
            ulong viewed = generator.ContentHash(level);
            Assert.NotEqual(unviewed, viewed);
            {
                using Diligent.Scenes.Scene stage = new Diligent.Scenes.Scene("stage");
                EngineSceneComposition.AddAllSceneManagers(stage);
                ThumbnailFraming framing = new ThumbnailFraming();
                Assert.Equal(ThumbnailStageStep.Ready,
                    generator.Stage(level.Id, stage, resources, ref framing));
                Assert.True(framing.HasView);

                // Perspective: the eye is the camera's own position.
                Assert.True(System.Math.Abs(framing.Eye.X - 40.0f) < 0.001f);
                Assert.True(System.Math.Abs(framing.Eye.Z + 8.0f) < 0.001f);
                generator.Unstage(stage);
            }

            camera.Yaw = 0.4f;
            Assert.True(SceneViewPrefs.SaveView(store, level.Id, camera, []));
            Assert.NotEqual(viewed, generator.ContentHash(level));

            context.ProjectEditorSettings = null;
            context.SetProject(null);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// An uncooked project's first open (a downloaded sample): a scene's thumbnail drawn now would
    /// miss the meshes the cook has not made, and stay so. It asks the cook for them and waits
    /// instead; once they are cooked it stages. The thumbnail's file name follows them too (the
    /// service's tests).
    [Fact]
    public void WhatItShowsThatTheCookHasNotMadeIsAskedForAndTheThumbnailWaitsForIt()
    {
        string dir = CorePath.Join(FileSystem.CurrentDirectory, "scratch_scene_thumb_wait");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            SceneResources.RegisterAll();

            Instance? level = project.SourceDb.RootGroup.CreateInstance("Level",
                typeof(SceneDocument).FullName!);
            Assert.NotNull(level);
            {
                using Diligent.Scenes.Scene authored = new Diligent.Scenes.Scene("authored");
                EngineSceneComposition.AddAllSceneManagers(authored);
                _ = authored.CreateEntity("Crate");
                Assert.True(SceneStorage.SaveScene(authored, level).IsOk);
            }

            // What the scene shows (as the export's scan would find it) and the cook's state of it.
            Guid mesh = new Guid(0xABCD, 0, 0, 0, 0, 0, 0, 0, 0, 0x12, 0x34);
            int scans = 0;
            bool cooked = false;
            List<Guid> asked = [];
            SettingsStore store = new SettingsStore();
            EditorContext context = new EditorContext();
            context.SetProject(project);
            context.ProjectEditorSettings = store;
            context.SceneRefScanner = (instance, db, outResources, outPrefabs) =>
            {
                scans++;
                outResources.Add(mesh);
                return true;
            };

            context.AwaitsCook = id => (id == mesh) && !cooked;
            context.OnCookRequestedFor = roots => asked.AddRange(roots);

            ThumbnailService service = new ThumbnailService();
            SceneThumbnailGenerators.Register(service, context);
            service.Configure(CorePath.Join(dir, "thumbs"),
                id => (id == level.Id) ? level : null, context.Tasks, context.LightLane,
                id => 0, project.SourcesRoot());
            Assert.Null(service.Get(level.Id));

            SceneThumbnailJob job = service.TakeSceneJob();
            Assert.Equal(level.Id, job.Id);
            Assert.NotNull(job.Generator);

            List<Guid> shown = [];
            job.Generator.Dependencies(level, shown);
            Assert.Equal(mesh, Assert.Single(shown));

            ResourceManager resources = new ResourceManager(project.SourceDb);
            {
                using Diligent.Scenes.Scene stage = new Diligent.Scenes.Scene("stage");
                EngineSceneComposition.AddAllSceneManagers(stage);
                ThumbnailFraming framing = new ThumbnailFraming();
                Assert.Equal(ThumbnailStageStep.WaitingForCook,
                    job.Generator.Stage(job.Id, stage, resources, ref framing));
                Assert.Equal(mesh, Assert.Single(asked));
                job.Generator.Unstage(stage);
            }

            // The cook made it.
            cooked = true;
            asked.Clear();
            {
                // It stages now (whether this scene's crate draws is not the point): no wait, no
                // new ask.
                using Diligent.Scenes.Scene stage = new Diligent.Scenes.Scene("stage");
                EngineSceneComposition.AddAllSceneManagers(stage);
                ThumbnailFraming framing = new ThumbnailFraming();
                Assert.NotEqual(ThumbnailStageStep.WaitingForCook,
                    job.Generator.Stage(job.Id, stage, resources, ref framing));
                Assert.Empty(asked);
                job.Generator.Unstage(stage);
            }

            Assert.Equal(1, scans);
            service.Reset();

            context.ProjectEditorSettings = null;
            context.SetProject(null);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// A reference only a product names (a terrain naming its splat weights) is found by no scan of
    /// the document: it appears once the stage has bound the shown asset. The thumbnail asks the
    /// cook for it and waits, as for what it shows.
    [Fact]
    public void WhatAShownAssetsProductNamesThatTheCookHasNotMadeIsAskedForAndItWaits()
    {
        string dir = CorePath.Join(FileSystem.CurrentDirectory, "scratch_scene_thumb_revealed");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);
            SceneResources.RegisterAll();

            Instance? level = project.SourceDb.RootGroup.CreateInstance("Level",
                typeof(SceneDocument).FullName!);
            Assert.NotNull(level);
            {
                using Diligent.Scenes.Scene authored = new Diligent.Scenes.Scene("authored");
                EngineSceneComposition.AddAllSceneManagers(authored);
                _ = authored.CreateEntity("Crate");
                Assert.True(SceneStorage.SaveScene(authored, level).IsOk);
            }

            Guid terrain = new Guid(0xAB01, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01);
            Guid splat = new Guid(0xAB01, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x02);
            Assert.NotNull(project.SourceDb.RootGroup.CreateInstanceWithId(terrain, "Terrain",
                typeof(SceneDocument).FullName!));

            bool cooked = false;
            List<Guid> asked = [];
            SettingsStore store = new SettingsStore();
            EditorContext context = new EditorContext();
            context.SetProject(project);
            context.ProjectEditorSettings = store;
            context.SceneRefScanner = (instance, db, outResources, outPrefabs) =>
            {
                outResources.Add(terrain);
                return true;
            };
            context.AwaitsCook = id => (id == splat) && !cooked;
            context.OnCookRequestedFor = roots => asked.AddRange(roots);

            ThumbnailService service = new ThumbnailService();
            SceneThumbnailGenerators.Register(service, context);
            service.Configure(CorePath.Join(dir, "thumbs"),
                id => (id == level.Id) ? level : null, context.Tasks, context.LightLane,
                id => 0, project.SourcesRoot());
            Assert.Null(service.Get(level.Id));
            SceneThumbnailJob job = service.TakeSceneJob();
            Assert.NotNull(job.Generator);

            ResourceManager resources = new ResourceManager(project.SourceDb);
            resources.AddFactory(new ParentFactory(splat));

            // The terrain bound, as a scene holding it binds it when the stage resolves its
            // resources.
            _ = resources.Bind<SceneDocument>(terrain);
            {
                using Diligent.Scenes.Scene stage = new Diligent.Scenes.Scene("stage");
                EngineSceneComposition.AddAllSceneManagers(stage);
                ThumbnailFraming framing = new ThumbnailFraming();
                Assert.Equal(ThumbnailStageStep.WaitingForCook,
                    job.Generator.Stage(job.Id, stage, resources, ref framing));

                // The cook was asked for the splat, which no scan finds.
                Assert.Equal(splat, Assert.Single(asked));
                job.Generator.Unstage(stage);
            }

            // The cook made it.
            cooked = true;
            asked.Clear();
            {
                using Diligent.Scenes.Scene stage = new Diligent.Scenes.Scene("stage");
                EngineSceneComposition.AddAllSceneManagers(stage);
                ThumbnailFraming framing = new ThumbnailFraming();
                Assert.NotEqual(ThumbnailStageStep.WaitingForCook,
                    job.Generator.Stage(job.Id, stage, resources, ref framing));
                Assert.Empty(asked);
                job.Generator.Unstage(stage);
            }

            service.Reset();
            context.ProjectEditorSettings = null;
            context.SetProject(null);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// A shown asset whose product names another: building it binds the child, which the cook has
    /// not made.
    private sealed class ParentFactory : IResourceFactory
    {
        private readonly Guid m_child;

        public ParentFactory(Guid child) => m_child = child;

        public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<SceneDocument>();

        public Type CookedType => typeof(SceneDocument);

        public object? Create(ResourceManager manager, Instance instance)
        {
            _ = manager.Bind<SceneDocument>(m_child);
            return null;
        }
    }

    [Fact]
    public void APrefabWithNoProjectFails()
    {
        string dir = CorePath.Join(FileSystem.CurrentDirectory, "scratch_scene_thumb_prefab");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        FileSystem.CreateDirectory(dir);
        try
        {
            NativeFileSystem mount = new NativeFileSystem(dir);
            ContentDatabase database = new ContentDatabase(mount, XmlSerializerFactory(),
                "asset");
            ResourceManager resources = new ResourceManager(database);

            EditorContext context = new EditorContext();
            PrefabThumbnailGenerator generator = new PrefabThumbnailGenerator(context);
            Assert.True(generator.NeedsPrivateScene);

            using Diligent.Scenes.Scene stage = new Diligent.Scenes.Scene("stage");
            ThumbnailFraming framing = new ThumbnailFraming();
            Assert.Equal(ThumbnailStageStep.Failed, generator.Stage(
                new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1), stage, resources, ref framing));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// A product built for the test: a stage draws it whatever the record holds.
    private sealed class StubFactory<T> : IResourceFactory
        where T : class
    {
        private readonly Func<T> m_make;

        internal StubFactory(Func<T> make) => m_make = make;

        public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<T>();

        public Type CookedType => typeof(object);

        public object? Create(ResourceManager manager, Instance instance) => m_make();
    }

    /// What a mesh or material thumbnail draws is the product itself, which no reference names: it
    /// is held while it is staged, however long nothing else holds it, and released once unstaged.
    [Fact]
    public void WhatAThumbnailDrawsIsHeldWhileItIsStaged()
    {
        string dir = CorePath.Join(FileSystem.CurrentDirectory, "scratch_scene_thumb_hold");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        FileSystem.CreateDirectory(dir);
        try
        {
            NativeFileSystem mount = new NativeFileSystem(dir);
            ContentDatabase database = new ContentDatabase(mount, XmlSerializerFactory(),
                "asset");
            ResourceManager resources = new ResourceManager(database);
            resources.AddFactory(new StubFactory<StaticMesh>(() => new StaticMesh()));
            resources.AddFactory(new StubFactory<Material>(
                () => MaterialPresets.CreatePbr("StubMaterial")));
            resources.SetUnusedFrames(2);

            Guid meshId = database.RootGroup.CreateInstance("Mesh", "StubMesh")!.Id;
            Guid materialId = database.RootGroup.CreateInstance("Material", "StubMaterial")!.Id;

            void Check(ISceneThumbnailGenerator generator, Guid id)
            {
                using Diligent.Scenes.Scene stage = new Diligent.Scenes.Scene("stage");
                _ = stage.AddSystem<MeshComponentManager>();
                _ = stage.AddSystem<LightComponentManager>();
                ThumbnailFraming framing = new ThumbnailFraming();
                Assert.Equal(ThumbnailStageStep.Ready,
                    generator.Stage(id, stage, resources, ref framing));

                ResourceHandle? handle = resources.FindHandle(id);
                Assert.NotNull(handle);
                object? product = handle.Product;
                Assert.NotNull(product);

                // Staged again, as a page does while the picture is taken: still the one hold.
                Assert.Equal(ThumbnailStageStep.Ready,
                    generator.Stage(id, stage, resources, ref framing));
                for (int i = 0; i < 5; i++)
                {
                    resources.CollectGarbage();
                }

                Assert.Same(product, handle.Product);
                generator.Unstage(stage);
                for (int i = 0; i < 3; i++)
                {
                    resources.CollectGarbage();
                }

                Assert.Null(handle.Product);
            }

            Check(new MeshThumbnailGenerator(), meshId);
            Check(new MaterialThumbnailGenerator(), materialId);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }
}
