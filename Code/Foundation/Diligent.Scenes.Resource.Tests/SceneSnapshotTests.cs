using System;
using System.Runtime.CompilerServices;
using Diligent.Core.Serialization;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// Snapshot, run, restore: what entering play in an editor is built on.
public class SceneSnapshotTests
{
    private static Guid PrefabId => new Guid(0xABCD, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

    /// A snapshot (Simulate, a snapshot command's undo) is binary, whatever the
    /// scene was read from: records kept unresolved survive its round trip, once each, and
    /// resolve when their plugin has arrived by the time it is restored.
    private static void SnapshotKeepsUnresolved(bool text)
    {
        using Scene source = new Scene();
        HealthManager sourceManager = source.AddSystem<HealthManager>();
        WorldSystem sourceWorld = source.AddSystem<WorldSystem>();
        sourceWorld.Block.Gravity = -4.25f;
        sourceManager.Add(source.CreateEntity("Hero")).Value = 64.0f;

        // Read where neither the manager nor the system is (their plugin not loaded).
        using Scene bare = new Scene();
        if (text)
        {
            XmlSerializer writer = new XmlSerializer();
            SceneSerializer.SerializeScene(writer, source, ScenePrefabMode.Referenced, true,
                SceneStreamEncoding.Text);
            Assert.True(writer.IsOk);

            XmlDocument document = new XmlDocument();
            Assert.Equal(XmlResult.Ok, document.Parse(writer.GetOutput()));
            SceneSerializer.SerializeScene(new XmlSerializer(document), bare,
                ScenePrefabMode.Referenced, true, SceneStreamEncoding.Text);
        }
        else
        {
            Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
            SceneSerializer.SerializeScene(new BinarySerializer(buffer, SerializeMode.Write),
                source, ScenePrefabMode.Referenced, true, SceneStreamEncoding.Binary);
            _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
            SceneSerializer.SerializeScene(new BinarySerializer(buffer, SerializeMode.Read), bare,
                ScenePrefabMode.Referenced, true, SceneStreamEncoding.Binary);
        }

        Assert.Equal(1, bare.UnresolvedComponents.Length);
        Assert.Equal(1, bare.UnresolvedSettingsRecords.Length);

        SceneSnapshot? snapshot = SceneSnapshot.Capture(bare);
        Assert.NotNull(snapshot);
        Assert.Equal(1, bare.UnresolvedComponents.Length);
        Assert.Equal(1, bare.UnresolvedSettingsRecords.Length);

        // Restored with the plugin still absent: kept, once each, in their encoding.
        Assert.True(snapshot.Restore(bare).IsOk);
        Assert.Equal(1, bare.UnresolvedComponents.Length);
        Assert.Equal("test.Health", bare.UnresolvedComponents[0].TypeId);
        Assert.Equal(text, bare.UnresolvedComponents[0].Text);
        Assert.Equal(1, bare.UnresolvedSettingsRecords.Length);

        // The plugin arrives between capture and restore (a reload): the records resolve.
        HealthManager manager = bare.AddSystem<HealthManager>();
        WorldSystem world = bare.AddSystem<WorldSystem>();
        Assert.True(snapshot.Restore(bare).IsOk);
        Assert.True(bare.UnresolvedComponents.IsEmpty);
        Assert.True(bare.UnresolvedSettingsRecords.IsEmpty);
        EntityHandle hero = bare.FindEntityByName("Hero");
        Assert.True(hero.IsAssigned);
        Assert.False(Unsafe.IsNullRef(in manager.Get(hero)));
        Assert.Equal(64.0f, manager.Get(hero).Value);
        Assert.Equal(-4.25f, world.Block.Gravity);
    }

    /// A plugin's code reloaded under an open scene, as the editor does it: the scene was read
    /// before the plugin's manager existed, its records resolved when the manager came, a value
    /// was then edited; the scene is captured, the manager goes with the old code and the new
    /// code's comes, and the restore keeps the EDITED value, not the one the file was read with.
    [Fact]
    public void AnEditKeptAcrossThePluginsManagerBeingReplaced()
    {
        using Scene source = new Scene();
        HealthManager sourceManager = source.AddSystem<HealthManager>();
        sourceManager.Add(source.CreateEntity("Hero")).Value = 64.0f;
        XmlSerializer writer = new XmlSerializer();
        SceneSerializer.SerializeScene(writer, source, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Text);
        XmlDocument document = new XmlDocument();
        Assert.Equal(XmlResult.Ok, document.Parse(writer.GetOutput()));

        using Scene scene = new Scene();
        SceneSerializer.SerializeScene(new XmlSerializer(document), scene,
            ScenePrefabMode.Referenced, true, SceneStreamEncoding.Text);
        HealthManager first = scene.AddSystem<HealthManager>();
        SceneResolve.ResolveUnresolvedComponents(scene, first);
        EntityHandle hero = scene.FindEntityByName("Hero");
        first.Edit(hero).Value = 99.0f;

        SceneSnapshot? snapshot = SceneSnapshot.Capture(scene);
        Assert.NotNull(snapshot);
        scene.RemoveSystem<HealthManager>();
        HealthManager second = scene.AddSystem<HealthManager>();
        Assert.True(snapshot.Restore(scene).IsOk);

        hero = scene.FindEntityByName("Hero");
        Assert.Equal(99.0f, second.Get(hero).Value);
    }

    [Fact]
    public void ASnapshotKeepsATextScenesUnresolvedRecordsAndResolvesThemOnceThePluginIsBack() =>
        SnapshotKeepsUnresolved(true);

    [Fact]
    public void ASnapshotKeepsABinaryScenesUnresolvedRecordsOnceAndResolvesThemOnceThePluginIsBack() =>
        SnapshotKeepsUnresolved(false);

    [Fact]
    public void ASnapshotRestoresTheSceneItCaptured()
    {
        using Scene scene = new Scene();
        scene.SetName("world");
        HealthManager manager = scene.AddSystem<HealthManager>();
        WorldSystem world = scene.AddSystem<WorldSystem>();
        world.Block.Gravity = -2.5f;

        EntityHandle player = scene.CreateEntity("Player");
        EntityHandle weapon = scene.CreateEntity("Weapon");
        scene.SetParent(weapon, player);
        manager.Add(player).Value = 88.0f;
        Guid playerId = scene.GetEntityId(player);

        SceneSnapshot? snapshot = SceneSnapshot.Capture(scene);
        Assert.NotNull(snapshot);

        // Play: things move, die and are born.
        manager.Edit(player).Value = 1.0f;
        scene.DestroyEntity(weapon);
        _ = scene.CreateEntity("Bullet");
        world.Block.Gravity = 0.0f;

        Assert.True(snapshot.Restore(scene).IsOk);

        Assert.Equal(2u, scene.EntityCount);
        EntityHandle restored = scene.FindEntity(playerId);
        Assert.True(restored.IsAssigned, "and it came back under the SAME id");

        // Rebuilt, so a handle taken before names nothing: what outlives a restore is the id.
        Assert.False(scene.IsValid(player));
        Assert.Equal(88.0f, manager.Get(restored).Value);
        Assert.True(scene.FindEntityByPath("Player/Weapon").IsAssigned);
        Assert.Equal(EntityHandle.Invalid, scene.FindEntityByName("Bullet"));
        Assert.Equal(-2.5f, world.Block.Gravity);
    }

    /// Restoring goes back INTO the same scene object, so anything holding it stays valid.
    [Fact]
    public void RestoringReusesTheSameSceneObject()
    {
        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        _ = scene.CreateEntity("A");

        SceneSnapshot? snapshot = SceneSnapshot.Capture(scene);
        Assert.NotNull(snapshot);

        HealthManager? manager = scene.GetSystem<HealthManager>();
        _ = scene.CreateEntity("B");
        Assert.True(snapshot.Restore(scene).IsOk);

        Assert.Same(manager, scene.GetSystem<HealthManager>());
        Assert.Equal(1u, scene.EntityCount);
    }

    /// A snapshot is SELF CONTAINED: a scene with prefab instances restores with no payload
    /// to resolve, because expanded mode wrote the members flat and the state beside them.
    /// A snapshot that needed the project would be no protection against the project
    /// changing while the game runs.
    [Fact]
    public void ASnapshotWithPrefabInstancesRestoresWithoutAResolver()
    {
        using Scene template = new Scene();
        HealthManager templateManager = template.AddSystem<HealthManager>();
        EntityHandle root = template.CreateEntity("Turret");
        template.SetParent(template.CreateEntity("Barrel"), root);
        templateManager.Add(root).Value = 200.0f;

        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        Assert.True(PrefabCapture.Capture(template, root, payload, SceneStreamEncoding.Binary)
            .IsOk);
        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        manager.Edit(spawned).Value = 33.0f;
        Guid spawnedId = scene.GetEntityId(spawned);

        SceneSnapshot? snapshot = SceneSnapshot.Capture(scene);
        Assert.NotNull(snapshot);

        // Play wrecks it.
        scene.DestroyEntity(spawned);
        Assert.Equal(0u, scene.EntityCount);

        Assert.True(snapshot.Restore(scene).IsOk);

        Assert.Equal(2u, scene.EntityCount);
        EntityHandle restored = scene.FindEntity(spawnedId);
        Assert.True(restored.IsAssigned);
        Assert.Equal(33.0f, manager.Get(restored).Value);

        // The instance bookkeeping came back too, so a later save still writes it as a
        // reference rather than as loose entities.
        Assert.Equal(1, scene.PrefabInstanceCount);
        PrefabInstanceState? state = scene.FindPrefabInstanceByRoot(spawnedId);
        Assert.NotNull(state);
        Assert.Equal(PrefabId, state.PrefabId);
        Assert.Equal(2, state.SourceIds.Count);
        Assert.Single(state.ComponentBaselines);
    }
}
