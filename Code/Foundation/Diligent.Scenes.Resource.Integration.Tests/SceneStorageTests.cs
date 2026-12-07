using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Scenes.Resource.Integration.Tests;

/// The storage entry points, across the content boundary they exist to cross.
///
/// The unit tests drive the serializer over a memory stream, which proves the format. What
/// they cannot prove is the rest of the trip: an instance materialising with the right
/// primary, a document type resolving out of the registry by its stored name, and the
/// world coming back out of a sidecar stream written on a previous run.
public class SceneStorageTests
{
    [Fact]
    public void ASavedSceneReloadsThroughTheDatabase()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_scene_storage");

        Guid sceneId;
        Guid heroId;
        Guid foeId;
        {
            using Scene scene = new Scene("arena");
            TagManager tags = scene.AddSystem<TagManager>();
            EntityHandle hero = scene.CreateEntity("hero");
            EntityHandle foe = scene.CreateEntity("foe");
            scene.SetParent(foe, hero);
            tags.Add(hero).Team = 1;
            tags.Add(foe).Team = 2;
            heroId = scene.GetEntityId(hero);
            foeId = scene.GetEntityId(foe);

            Instance? instance = fixture.Database.RootGroup.CreateInstance("level",
                SceneContentFixture.SceneTypeName);
            Assert.NotNull(instance);
            sceneId = instance.Id;
            Assert.True(SceneStorage.SaveScene(scene, instance).IsOk);
        }

        // A new database over the same files: everything below came off disk.
        ContentDatabase reopened = fixture.Reopen();
        Instance? reloaded = reopened.GetInstance(sceneId);
        Assert.NotNull(reloaded);

        ISerializable? document = reloaded.ReadObject();
        SceneDocument? scenePrimary = document as SceneDocument;
        Assert.NotNull(scenePrimary);
        Assert.Equal("arena", scenePrimary.Name);

        // The managers are injected FIRST, as a subsystem would: load deserializes into
        // them rather than creating them.
        using Scene loaded = new Scene();
        TagManager loadedTags = loaded.AddSystem<TagManager>();
        Assert.True(SceneStorage.LoadScene(reloaded, loaded).IsOk);

        Assert.Equal("arena", loaded.Name);
        Assert.Equal(2u, loaded.EntityCount);
        EntityHandle hero2 = loaded.FindEntity(heroId);
        EntityHandle foe2 = loaded.FindEntity(foeId);
        Assert.True(hero2.IsAssigned && foe2.IsAssigned, "both entities kept their ids");
        Assert.Equal(hero2, loaded.GetParent(foe2));
        Assert.True(loadedTags.Has(hero2) && loadedTags.Has(foe2));
        Assert.Equal(1, loadedTags.Get(hero2).Team);
        Assert.Equal(2, loadedTags.Get(foe2).Team);
    }

    /// The prefab twin, and the reference that outlives the session: a scene stores an
    /// instance as a record, and resolving it re-reads the template's stream from the
    /// database.
    [Fact]
    public void ASavedPrefabRespawnsIntoAReloadedScene()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_prefab_storage");

        Guid prefabId;
        Guid sceneId;
        {
            using Scene template = new Scene("turret");
            TagManager tags = template.AddSystem<TagManager>();
            EntityHandle root = template.CreateEntity("Turret");
            EntityHandle barrel = template.CreateEntity("Barrel");
            template.SetParent(barrel, root);
            tags.Add(root).Team = 7;

            Instance? instance = fixture.Database.RootGroup.CreateInstance("turret",
                SceneContentFixture.PrefabTypeName);
            Assert.NotNull(instance);
            prefabId = instance.Id;
            Assert.True(SceneStorage.SavePrefab(template, instance).IsOk);
        }

        {
            // A level that spawns one, saved with the instance as a REFERENCE.
            using Scene level = new Scene("level");
            _ = level.AddSystem<TagManager>();
            Instance? stored = fixture.Database.GetInstance(prefabId);
            Assert.NotNull(stored);
            IStream? payload = stored.ReadData("scene");
            Assert.NotNull(payload);
            try
            {
                Assert.True(PrefabSpawn.Spawn(level, payload, prefabId).IsAssigned);
            }
            finally
            {
                (payload as IDisposable)?.Dispose();
            }

            Instance? instance = fixture.Database.RootGroup.CreateInstance("level",
                SceneContentFixture.SceneTypeName);
            Assert.NotNull(instance);
            sceneId = instance.Id;
            Assert.True(SceneStorage.SaveScene(level, instance).IsOk);
        }

        ContentDatabase reopened = fixture.Reopen();
        using Scene loaded = new Scene();
        _ = loaded.AddSystem<TagManager>();
        Instance? sceneInstance = reopened.GetInstance(sceneId);
        Assert.NotNull(sceneInstance);
        Assert.True(SceneStorage.LoadScene(sceneInstance, loaded).IsOk, "the level loaded");

        // Referenced: the members are NOT in the stream, so before resolving there is a
        // record and no subtree.
        Assert.Equal(1, loaded.PendingPrefabInstanceCount);
        Assert.Equal(0u, loaded.EntityCount);

        // The resolve pass disposes each stream it is handed.
        ScenePrefabs.ResolveScenePrefabs(loaded, id =>
        {
            Instance? instance = reopened.GetInstance(id);
            return instance?.ReadData("scene");
        });

        Assert.Equal(1, loaded.PrefabInstanceCount);
        Assert.Equal(2u, loaded.EntityCount);
        Assert.True(loaded.FindEntityByName("Turret").IsAssigned);
        Assert.True(loaded.FindEntityByName("Barrel").IsAssigned);
    }

    /// A prefab is a SINGLE ROOTED subtree, and the gate runs before any write: a refused
    /// save leaves nothing behind for the next scan to find.
    [Fact]
    public void SavePrefabRefusesAMultiRootSceneAndWritesNothing()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_prefab_multiroot");

        using Scene scene = new Scene("prefab");
        _ = scene.CreateEntity("A");
        _ = scene.CreateEntity("B");

        Instance? instance = fixture.Database.RootGroup.CreateInstance("broken",
            SceneContentFixture.PrefabTypeName);
        Assert.NotNull(instance);
        Guid id = instance.Id;
        Result refused = SceneStorage.SavePrefab(scene, instance);
        Assert.True(refused.IsError);
        Assert.Equal(ErrorCode.InvalidArgument, refused.Error);

        Assert.Null(instance.OpenEnvelope());
        Assert.Null(fixture.Reopen().GetInstance(id));
    }

    /// A prefab whose edit scene contains an instance of ITSELF would reference itself
    /// forever, so that save is refused too.
    [Fact]
    public void SavePrefabRefusesASceneHoldingAnInstanceOfItself()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_prefab_selfref");

        Instance? instance = fixture.Database.RootGroup.CreateInstance("lamp",
            SceneContentFixture.PrefabTypeName);
        Assert.NotNull(instance);

        using Scene template = new Scene("lamp");
        _ = template.CreateEntity("Lamp");
        Assert.True(SceneStorage.SavePrefab(template, instance).IsOk);

        // Reopen the same prefab for editing and drop a copy of itself inside it.
        using Scene editing = new Scene("lamp");
        IStream? payload = instance.ReadData("scene");
        Assert.NotNull(payload);
        try
        {
            Assert.True(PrefabSpawn.Spawn(editing, payload, instance.Id).IsAssigned);
        }
        finally
        {
            (payload as IDisposable)?.Dispose();
        }

        Result refused = SceneStorage.SavePrefab(editing, instance);
        Assert.True(refused.IsError);
        Assert.Equal(ErrorCode.InvalidArgument, refused.Error);
    }

    /// An instance whose primary exists but whose scene stream does not. A missing world
    /// is NotFound rather than an empty scene, so a caller can tell the two apart.
    [Fact]
    public void LoadingAnInstanceWithNoSceneStreamIsNotFound()
    {
        using SceneContentFixture fixture = new SceneContentFixture("scratch_scene_nostream");

        Instance? instance = fixture.Database.RootGroup.CreateInstance("empty",
            SceneContentFixture.SceneTypeName);
        Assert.NotNull(instance);
        SceneDocument document = new SceneDocument { Name = "empty" };
        Assert.True(instance.WriteObject(document).IsOk);

        using Scene scene = new Scene();
        Result loaded = SceneStorage.LoadScene(instance, scene);
        Assert.True(loaded.IsError);
        Assert.Equal(ErrorCode.NotFound, loaded.Error);
    }
}
