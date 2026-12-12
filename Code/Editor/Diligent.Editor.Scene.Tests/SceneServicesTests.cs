using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Behavior;
using Diligent.Engine.Composition;
using Diligent.Graphics;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.Shell;
using Xunit;
using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.Scene.Tests;

/// The scene editor's services, registered without a page: the export's seams set (a scene's text
/// source transcoded to the binary wire, its references scanned), and an import that is not a
/// model passing the model-prefab listener by.
public class SceneServicesTests
{
    /// The behaviour class asset a test's entity runs, and the clips its properties name: real
    /// cooked record types of this engine, which the scan follows by guid whatever they are.
    private const string BehaviorAssetType = "Diligent.Behavior.Resource.BehaviorClassSource";
    private const string ClipAssetType = "Diligent.Audio.Resource.AudioClipSource";

    [Fact]
    public void TheExportsSeamsSetASceneTextSourceStagedAsTheBinaryWireItsReferencesScanned()
    {
        string dir = Scratch("scratch_scene_services_project");
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);

            EditorContext context = new EditorContext();
            using StubHost host = new StubHost();
            Assert.Null(context.SceneStreamStager);
            Assert.Null(context.SceneRefScanner);
            SceneServices.Register(context, host);
            Assert.NotNull(context.SceneStreamStager);
            Assert.NotNull(context.SceneRefScanner);

            Instance? level = project.SourceDb.RootGroup.CreateInstance("Level",
                typeof(SceneDocument).FullName!);
            Assert.NotNull(level);

            using (Diligent.Scenes.Scene authored = new Diligent.Scenes.Scene("authored"))
            {
                EngineSceneComposition.AddAllSceneManagers(authored);
                _ = authored.CreateEntity("Crate");
                Assert.True(SceneStorage.SaveScene(authored, level).IsOk);
            }

            byte[] text;
            IStream? stream = level.ReadData(SceneExportSupport.SceneStream);
            Assert.NotNull(stream);
            try
            {
                text = new byte[stream.Size()];
                _ = stream.Read(text);
            }
            finally
            {
                (stream as IDisposable)?.Dispose();
            }

            List<byte> wire = [];
            Assert.True(context.SceneStreamStager(level, wire));
            Assert.NotEmpty(wire);
            Assert.False(wire.ToArray().AsSpan().SequenceEqual(text),
                "transcoded, not the source as it is");

            List<Guid> resources = [];
            List<Guid> prefabs = [];
            Assert.True(context.SceneRefScanner(level, project.SourceDb, resources, prefabs));
            Assert.Empty(prefabs);

            // Not a model's import: the prefab listener lets it by, saying nothing.
            int notices = 0;
            context.OnNotice = (kind, message) => notices++;
            context.NotifyImported(level, null);
            Assert.Equal(0, notices);
            Assert.Equal(level, project.SourceDb.RootGroup.GetInstance("Level"));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// A behaviour property holding an asset is a reference a pruned export follows, though the
    /// scene never binds it: a behaviour's override and the Level's. An entity override names no
    /// asset, and an asset nothing names stays out.
    ///
    /// WHERE THE BEEF PUT A GUID in an entity-valued override to show the scan passes it by, the
    /// port's entity value is a handle of the scene's and could not name an asset if it tried; the
    /// override is still set, so the scan walks one.
    [Fact]
    public void APrunedExportReachesTheAssetsABehaviorsPropertiesName()
    {
        string dir = Scratch("scratch_scene_services_behavior_refs");
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);

            EditorContext context = new EditorContext();
            using StubHost host = new StubHost();
            SceneServices.Register(context, host);

            Group root = project.SourceDb.RootGroup;
            Instance? dropper = root.CreateInstance("Dropper", BehaviorAssetType);
            Instance? pickup = root.CreateInstance("Pickup", typeof(PrefabDocument).FullName!);
            Instance? theme = root.CreateInstance("Theme", ClipAssetType);
            Instance? unused = root.CreateInstance("Unused", ClipAssetType);
            Instance? level = root.CreateInstance("Level", typeof(SceneDocument).FullName!);
            Assert.NotNull(dropper);
            Assert.NotNull(pickup);
            Assert.NotNull(theme);
            Assert.NotNull(unused);
            Assert.NotNull(level);

            using (Diligent.Scenes.Scene authored = new Diligent.Scenes.Scene("authored"))
            {
                EngineSceneComposition.AddAllSceneManagers(authored);
                EntityHandle spawner = authored.CreateEntity("Spawner");
                BehaviorComponentManager behaviors =
                    authored.GetSystem<BehaviorComponentManager>()!;
                Assert.True(behaviors.AddBehavior(spawner, dropper.Id));

                AttachedBehavior behavior = behaviors.Get(spawner).Behaviors![0];
                behavior.SetOverride(BehaviorPropertyNames.HashOf("drop"),
                    BehaviorValue.FromAsset(pickup.Id));
                behavior.SetOverride(BehaviorPropertyNames.HashOf("target"),
                    BehaviorValue.FromEntity(spawner));
                LevelSettings(authored).SetOverride(BehaviorPropertyNames.HashOf("music"),
                    BehaviorValue.FromAsset(theme.Id));
                Assert.True(SceneStorage.SaveScene(authored, level).IsOk);
            }

            List<Guid> reachable = Reachable(context, project, level.Id);
            Assert.Contains(level.Id, reachable);
            Assert.Contains(dropper.Id, reachable);
            Assert.Contains(pickup.Id, reachable);
            Assert.Contains(theme.Id, reachable);
            Assert.DoesNotContain(unused.Id, reachable);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// A placed prefab instance's own override is the scene's reference: the scan spawns the
    /// instances with their overrides before it collects, so an asset one placement names (here
    /// a behaviour property set on it alone) is reached, and the prefab's own content still is.
    [Fact]
    public void APrunedExportReachesTheAssetsAPlacedPrefabsOverridesName()
    {
        string dir = Scratch("scratch_scene_services_instance_refs");
        try
        {
            Assert.True(EditorProject.Create(dir, "P").IsOk);
            using EditorProject? project = EditorProject.Open(dir);
            Assert.NotNull(project);

            EditorContext context = new EditorContext();
            using StubHost host = new StubHost();
            SceneServices.Register(context, host);

            Group root = project.SourceDb.RootGroup;
            Instance? dropper = root.CreateInstance("Dropper", BehaviorAssetType);
            Instance? crate = root.CreateInstance("Crate", typeof(PrefabDocument).FullName!);
            Instance? inPrefab = root.CreateInstance("InPrefab", ClipAssetType);
            Instance? onPlacement = root.CreateInstance("OnPlacement", ClipAssetType);
            Instance? unused = root.CreateInstance("Unused", ClipAssetType);
            Instance? level = root.CreateInstance("Level", typeof(SceneDocument).FullName!);
            Assert.NotNull(dropper);
            Assert.NotNull(crate);
            Assert.NotNull(inPrefab);
            Assert.NotNull(onPlacement);
            Assert.NotNull(unused);
            Assert.NotNull(level);

            ulong drop = BehaviorPropertyNames.HashOf("drop");

            // The prefab: a body whose behaviour's own override names one asset.
            PrefabDocument doc = new PrefabDocument { Name = "Crate" };
            Assert.True(crate.WriteObject(doc).IsOk);
            using (Diligent.Scenes.Scene author = new Diligent.Scenes.Scene("Crate"))
            {
                EngineSceneComposition.AddAllSceneManagers(author);
                EntityHandle body = author.CreateEntity("Body");
                BehaviorComponentManager behaviors = author.GetSystem<BehaviorComponentManager>()!;
                Assert.True(behaviors.AddBehavior(body, dropper.Id));
                behaviors.Get(body).Behaviors![0].SetOverride(drop,
                    BehaviorValue.FromAsset(inPrefab.Id));

                MemoryStream payload = new MemoryStream();
                Assert.True(PrefabCapture.Capture(author, body, payload).IsOk);
                Assert.True(crate.WriteData(SceneExportSupport.SceneStream, payload.Bytes,
                    StreamEncoding.Text).IsOk);
            }

            // The scene: one placement of it, its override naming another asset.
            using (Diligent.Scenes.Scene authored = new Diligent.Scenes.Scene("authored"))
            {
                EngineSceneComposition.AddAllSceneManagers(authored);
                IStream? payload = crate.ReadData(SceneExportSupport.SceneStream);
                Assert.NotNull(payload);
                EntityHandle placed;
                try
                {
                    placed = PrefabSpawn.Spawn(authored, payload, crate.Id);
                }
                finally
                {
                    (payload as IDisposable)?.Dispose();
                }

                Assert.True(placed.IsAssigned);
                Assert.Equal(1, authored.PrefabInstanceCount);

                AttachedBehavior behavior =
                    authored.GetSystem<BehaviorComponentManager>()!.Get(placed).Behaviors![0];
                BehaviorPropertyOverride? inherited = behavior.FindOverride(drop);
                Assert.NotNull(inherited);
                Assert.Equal(inPrefab.Id, inherited.Value.AsAsset());
                behavior.SetOverride(drop, BehaviorValue.FromAsset(onPlacement.Id));
                Assert.True(SceneStorage.SaveScene(authored, level).IsOk);
            }

            // The scene's scan alone: the placement's asset, and the prefab it places.
            List<Guid> resources = [];
            List<Guid> prefabs = [];
            Assert.True(context.SceneRefScanner!(level, project.SourceDb, resources, prefabs));
            Assert.Equal(crate.Id, Assert.Single(prefabs));
            Assert.Contains(onPlacement.Id, resources);

            List<Guid> reachable = Reachable(context, project, level.Id);
            Assert.Contains(level.Id, reachable);
            Assert.Contains(crate.Id, reachable);
            Assert.Contains(dropper.Id, reachable);
            Assert.Contains(onPlacement.Id, reachable);
            Assert.Contains(inPrefab.Id, reachable);
            Assert.DoesNotContain(unused.Id, reachable);
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// The scene's level settings block, which the behaviour system owns.
    private static SceneBehaviorSettings LevelSettings(Diligent.Scenes.Scene scene) =>
        (SceneBehaviorSettings)scene.GetSystem<BehaviorSystem>()!.Settings!;

    /// What a pruned export would carry from one seed, through the context's own scanner.
    private static List<Guid> Reachable(EditorContext context, EditorProject project, Guid seedId)
    {
        void Adapter(Instance instance, ContentDatabase db, SceneReferences refs) =>
            context.SceneRefScanner!(instance, db, refs.Resources, refs.Prefabs);

        List<ExportRoot> seeds = [new ExportRoot { Id = seedId }];
        List<Guid> reachable = [];
        ExportDriver.ExpandReachableRoots(project, seeds, Adapter, reachable);
        return reachable;
    }

    private static string Scratch(string name)
    {
        string path = CorePath.Join(FileSystem.CurrentDirectory, name);
        _ = FileSystem.RemoveDirectoryRecursive(path);
        return path;
    }

    /// A headless host: the import listener only keeps it.
    private sealed class StubHost : IApplicationHost, IDisposable
    {
        public SubsystemManager Subsystems { get; } = new SubsystemManager();

        public IShell? Shell => null;

        public GraphicsDevice? Graphics => null;

        public RenderWindow? MainRenderWindow => null;

        public RenderWindow? OpenWindow(WindowSettings windowSettings,
            RenderWindowDesc renderDesc) => null;

        public void CloseWindow(RenderWindow? window)
        {
        }

        public void RequestExit(int code = 0)
        {
        }

        public void Dispose() => Subsystems.Dispose();
    }
}
