using System;
using Diligent.Core;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// A scene with prefab instances, saved and loaded.
///
/// The whole point of reference plus deltas: a saved scene stores which prefab, where, and
/// what differs. Editing the prefab afterwards changes every instance, and what the user
/// changed on an instance survives that.
public class PrefabPersistenceTests
{
    private static Guid PrefabId => new Guid(0xABCD, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

    /// The template: a turret with a barrel, and health on the root.
    private static void CapturePayload(Core.IO.MemoryStream payload,
        SceneStreamEncoding encoding = SceneStreamEncoding.Binary)
    {
        using Scene template = new Scene();
        HealthManager manager = template.AddSystem<HealthManager>();
        EntityHandle root = template.CreateEntity("Turret");
        EntityHandle barrel = template.CreateEntity("Barrel");
        template.SetParent(barrel, root);
        manager.Add(root).Value = 200.0f;

        Assert.True(PrefabCapture.Capture(template, root, payload, encoding).IsOk);
        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);
    }

    private static void RoundTrip(Scene source, Scene target,
        SceneStreamEncoding encoding = SceneStreamEncoding.Binary)
    {
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        SceneSerializer.SerializeScene(writer, source, ScenePrefabMode.Referenced, true, encoding);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, target, ScenePrefabMode.Referenced, true, encoding);
    }

    /// The pass owns what it is handed, so each call gets its own stream.
    private static ScenePrefabs.PayloadResolver ResolverOver(Core.IO.MemoryStream payload,
        bool checkId = true) =>
        prefabId =>
        {
            if (checkId && (prefabId != PrefabId))
            {
                return null;
            }

            Core.IO.MemoryStream copy = new Core.IO.MemoryStream();
            _ = copy.Write(payload.Bytes);
            _ = copy.Seek(0, System.IO.SeekOrigin.Begin);
            return copy;
        };

    /// A saved scene stores the instance as a REFERENCE: its members are not written as
    /// plain entities, so editing the prefab later reaches every instance.
    [Fact]
    public void AnInstanceSavesAsAReferenceNotAsItsEntities()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        Assert.True(spawned.IsAssigned);
        Assert.Equal(2u, scene.EntityCount);

        using Scene loaded = new Scene();
        _ = loaded.AddSystem<HealthManager>();
        RoundTrip(scene, loaded);

        // The members did NOT come back as plain entities: they are a parked descriptor
        // waiting for their payload.
        Assert.Equal(0u, loaded.EntityCount);
        Assert.Equal(1, loaded.PendingPrefabInstanceCount);
    }

    /// Resolving respawns it, with its identity and its place intact.
    [Fact]
    public void ResolvingRespawnsTheInstanceWithItsIdentity()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        Guid spawnedId = scene.GetEntityId(spawned);
        Guid barrelId = scene.GetEntityId(scene.GetFirstChild(spawned));

        using Scene loaded = new Scene();
        HealthManager loadedManager = loaded.AddSystem<HealthManager>();
        RoundTrip(scene, loaded);

        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);
        ScenePrefabs.ResolveScenePrefabs(loaded, ResolverOver(payload));

        Assert.Equal(0, loaded.PendingPrefabInstanceCount);
        Assert.Equal(2u, loaded.EntityCount);

        // The SAME guids: everything else in the scene that named a member still resolves.
        EntityHandle root = loaded.FindEntity(spawnedId);
        Assert.True(root.IsAssigned, "the instance root kept its id");
        Assert.True(loaded.FindEntity(barrelId).IsAssigned, "and so did its member");
        Assert.Equal("Turret", loaded.GetEntityName(root));
        Assert.Equal(200.0f, loadedManager.Get(root).Value);
        Assert.Equal(1, loaded.PrefabInstanceCount);
    }

    /// A record that names its instance but not its members (a scene a tool wrote, or a member the
    /// prefab gained after the save) gives every load the same member ids, taken from the
    /// instance's, so what names a member holds without the scene being saved first.
    [Fact]
    public void AnInstanceWrittenWithoutItsMembersGetsTheSameMemberIdsOnEveryLoad()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        Guid instanceId = scene.GetEntityId(spawned);

        using Scene parked = new Scene();
        _ = parked.AddSystem<HealthManager>();
        RoundTrip(scene, parked);
        Guid barrelSource = default;
        parked.ForEachPendingPrefabInstance(descriptor =>
        {
            barrelSource = descriptor.SourceIds[1];
            descriptor.SourceIds.Clear();
            descriptor.LiveIds.Clear();
        });

        Guid LoadBarrel()
        {
            using Scene loaded = new Scene();
            _ = loaded.AddSystem<HealthManager>();
            RoundTrip(parked, loaded);
            ScenePrefabs.ResolveScenePrefabs(loaded, ResolverOver(payload));
            EntityHandle root = loaded.FindEntity(instanceId);
            Assert.True(root.IsAssigned, "the root takes the instance's id");
            return loaded.GetEntityId(loaded.GetFirstChild(root));
        }

        Guid first = LoadBarrel();
        Assert.Equal(first, LoadBarrel());
        Assert.Equal(GuidGeneration.FromName(instanceId, barrelSource), first);
    }

    /// An entity someone parented under a member comes back under it: its parent is not in the
    /// stream's entities but respawns from the prefab, after them.
    [Fact]
    public void AnEntityUnderAMemberIsUnderItAgainOnceTheInstanceRespawns()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        EntityHandle barrel = scene.GetFirstChild(spawned);
        EntityHandle flash = scene.CreateEntity("Flash");
        scene.SetParent(flash, barrel);
        Guid flashId = scene.GetEntityId(flash);
        Guid barrelId = scene.GetEntityId(barrel);

        using Scene loaded = new Scene();
        _ = loaded.AddSystem<HealthManager>();
        RoundTrip(scene, loaded);

        // Loaded and saved again with no resolve between, as a transcode does: the link is
        // still in the stream.
        using Scene transcoded = new Scene();
        _ = transcoded.AddSystem<HealthManager>();
        RoundTrip(loaded, transcoded);

        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);
        ScenePrefabs.ResolveScenePrefabs(transcoded, ResolverOver(payload));

        EntityHandle loadedFlash = transcoded.FindEntity(flashId);
        Assert.True(loadedFlash.IsAssigned);
        Assert.Equal(barrelId, transcoded.GetEntityId(transcoded.GetParent(loadedFlash)));
    }

    /// What the user changed on an instance survives the round trip, and what they did not
    /// touch comes from the template.
    [Fact]
    public void OverridesSurviveSaveAndLoad()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);

        // One edit of each kind that has to persist.
        manager.Edit(spawned).Value = 42.0f;
        EntityHandle barrel = scene.GetFirstChild(spawned);
        Transform moved = new Transform { Position = new Float3(9, 9, 9) };
        scene.SetLocalTransform(barrel, moved);

        using Scene loaded = new Scene();
        HealthManager loadedManager = loaded.AddSystem<HealthManager>();
        RoundTrip(scene, loaded);

        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);
        ScenePrefabs.ResolveScenePrefabs(loaded, ResolverOver(payload, false));

        EntityHandle root = loaded.FindEntityByName("Turret");
        Assert.True(root.IsAssigned);
        Assert.Equal(42.0f, loadedManager.Get(root).Value);
        Assert.Equal(9.0f, loaded.GetLocalTransform(loaded.GetFirstChild(root)).Position.X);
    }

    /// A load then save that never resolved re-emits the parked descriptors VERBATIM, so a
    /// transcode with nothing mounted is lossless rather than quietly dropping every
    /// instance in the scene.
    [Fact]
    public void AnUnresolvedSceneReSavesItsInstancesVerbatim()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        Guid spawnedId = scene.GetEntityId(spawned);

        // Load once, WITHOUT resolving.
        using Scene parked = new Scene();
        _ = parked.AddSystem<HealthManager>();
        RoundTrip(scene, parked);
        Assert.Equal(1, parked.PendingPrefabInstanceCount);

        // Save and load that again: the descriptor survived untouched.
        using Scene again = new Scene();
        _ = again.AddSystem<HealthManager>();
        RoundTrip(parked, again);
        Assert.Equal(1, again.PendingPrefabInstanceCount);

        Guid seenRoot = default;
        again.ForEachPendingPrefabInstance(descriptor =>
        {
            seenRoot = descriptor.RootLiveId;
            Assert.Equal(PrefabId, descriptor.PrefabId);
            Assert.Equal(2, descriptor.SourceIds.Count);
        });

        Assert.Equal(spawnedId, seenRoot);
    }

    /// An instance whose prefab cannot be reached is SKIPPED rather than half spawned, and
    /// the rest of the scene loads.
    [Fact]
    public void AnUnresolvablePrefabIsSkipped()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        _ = PrefabSpawn.Spawn(scene, payload, PrefabId);
        _ = scene.CreateEntity("Bystander");

        using Scene loaded = new Scene();
        _ = loaded.AddSystem<HealthManager>();
        RoundTrip(scene, loaded);

        ScenePrefabs.ResolveScenePrefabs(loaded, prefabId => null);

        Assert.Equal(0, loaded.PendingPrefabInstanceCount);
        Assert.True(loaded.FindEntityByName("Bystander").IsAssigned);
        Assert.Equal(EntityHandle.Invalid, loaded.FindEntityByName("Turret"));
    }

    /// The whole loop through TEXT, which is what a source scene is stored in.
    [Fact]
    public void TheLoopWorksThroughTheTextEncodingToo()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload, SceneStreamEncoding.Text);

        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        manager.Edit(spawned).Value = 7.0f;

        using Scene loaded = new Scene();
        HealthManager loadedManager = loaded.AddSystem<HealthManager>();
        RoundTrip(scene, loaded, SceneStreamEncoding.Text);
        Assert.Equal(1, loaded.PendingPrefabInstanceCount);

        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);
        ScenePrefabs.ResolveScenePrefabs(loaded, ResolverOver(payload, false));

        EntityHandle root = loaded.FindEntityByName("Turret");
        Assert.True(root.IsAssigned);
        Assert.Equal(7.0f, loadedManager.Get(root).Value);
    }
}
