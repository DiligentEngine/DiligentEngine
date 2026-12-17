using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// Prefabs that contain instances of other prefabs.
///
/// The hard part is that a nested instance carries TWO layers of customisation. What the
/// person editing the OUTER prefab changed about the inner one becomes the nested
/// instance's baseline, so editing the outer template still reaches every placement of it.
/// What somebody changed about one PLACEMENT sits on top as an override, and is the only
/// layer a scene file records.
public class PrefabNestingTests
{
    private static Guid InnerId => new Guid(0x1111, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

    private static Guid OuterId => new Guid(0x2222, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

    /// A resolver over a fixed set of payloads. Hands out a fresh copy each call, since the
    /// spawn owns what it is given.
    private sealed class Payloads
    {
        private readonly Dictionary<Guid, byte[]> m_byPrefab = [];

        public void Add(Guid prefabId, Core.IO.MemoryStream source) =>
            m_byPrefab[prefabId] = source.Bytes.ToArray();

        public IStream? Resolve(Guid prefabId)
        {
            if (!m_byPrefab.TryGetValue(prefabId, out byte[]? bytes))
            {
                return null;
            }

            Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
            _ = stream.Write(bytes);
            _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
            return stream;
        }

        public byte[] BytesOf(Guid prefabId) => m_byPrefab[prefabId];
    }

    /// The inner prefab: a barrel carrying health.
    private static void CaptureInner(Core.IO.MemoryStream payload, float health = 10.0f)
    {
        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle root = scene.CreateEntity("Barrel");
        manager.Add(root).Value = health;
        Assert.True(PrefabCapture.Capture(scene, root, payload, SceneStreamEncoding.Binary).IsOk);
        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);
    }

    /// The outer prefab: a turret with an instance of the inner one under it.
    ///
    /// <paramref name="innerOverride"/> is what the OUTER prefab's author changed about the
    /// inner instance, which is the layer that has to become a baseline rather than an override.
    private static void CaptureOuter(Core.IO.MemoryStream outer, Payloads payloads,
        float innerOverride)
    {
        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle root = scene.CreateEntity("Turret");
        manager.Add(root).Value = 100.0f;

        IStream? inner = payloads.Resolve(InnerId);
        Assert.NotNull(inner);
        EntityHandle nested = PrefabSpawn.Spawn(scene, inner, InnerId, root);
        Assert.True(nested.IsAssigned);

        // The outer prefab's author customises the inner instance.
        manager.Edit(nested).Value = innerOverride;

        Assert.True(PrefabCapture.Capture(scene, root, outer, SceneStreamEncoding.Binary).IsOk);
        _ = outer.Seek(0, System.IO.SeekOrigin.Begin);
    }

    /// The inner prefab, then the outer one that contains it, both in the resolver.
    private static Payloads BuildPayloads(float innerOverride, float innerHealth = 10.0f)
    {
        Payloads payloads = new Payloads();

        Core.IO.MemoryStream innerPayload = new Core.IO.MemoryStream();
        CaptureInner(innerPayload, innerHealth);
        payloads.Add(InnerId, innerPayload);

        Core.IO.MemoryStream outerPayload = new Core.IO.MemoryStream();
        CaptureOuter(outerPayload, payloads, innerOverride);
        payloads.Add(OuterId, outerPayload);

        return payloads;
    }

    private static EntityHandle SpawnOuter(Scene scene, Payloads payloads)
    {
        IStream? outer = payloads.Resolve(OuterId);
        Assert.NotNull(outer);
        return PrefabSpawn.Spawn(scene, outer, OuterId, EntityHandle.Invalid, null,
            payloads.Resolve);
    }

    private static void RoundTrip(Scene source, Scene target)
    {
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        SceneSerializer.SerializeScene(writer, source, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, target, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);
    }

    [Fact]
    public void AContainedInstanceStaysAnInstanceThroughCapture()
    {
        Payloads payloads = BuildPayloads(55.0f);

        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle spawned = SpawnOuter(scene, payloads);

        Assert.True(spawned.IsAssigned);
        Assert.Equal("Turret", scene.GetEntityName(spawned));
        Assert.Equal(1u, scene.GetChildCount(spawned));

        EntityHandle nested = scene.GetFirstChild(spawned);
        Assert.Equal("Barrel", scene.GetEntityName(nested));

        // It is still an INSTANCE, linked to its owner, not a flattened copy.
        Assert.Equal(2, scene.PrefabInstanceCount);
        PrefabInstanceState? nestedState =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(nested));
        Assert.NotNull(nestedState);
        Assert.Equal(InnerId, nestedState.PrefabId);
        Assert.Equal(scene.GetEntityId(spawned), nestedState.OwnerRootEntityId);

        // And the outer prefab's customisation of it came through.
        Assert.Equal(55.0f, manager.Get(nested).Value);
    }

    /// The OUTER prefab's customisation of the inner instance is a BASELINE, not an
    /// override: a scene that changed nothing writes no overrides for it.
    [Fact]
    public void TheOwnersCustomisationBecomesTheBaseline()
    {
        Payloads payloads = BuildPayloads(55.0f);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned = SpawnOuter(scene, payloads);

        EntityHandle nested = scene.GetFirstChild(spawned);
        PrefabInstanceState? nestedState =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(nested));
        Assert.NotNull(nestedState);

        PendingPrefabInstance delta = PrefabDeltas.Compute(scene, nestedState);

        Assert.Empty(delta.ComponentOps);
    }

    /// A change to ONE placement is an override on top, and only that layer is a scene's.
    [Fact]
    public void ASceneEditOfANestedInstanceIsAnOverride()
    {
        Payloads payloads = BuildPayloads(55.0f);

        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle spawned = SpawnOuter(scene, payloads);

        EntityHandle nested = scene.GetFirstChild(spawned);
        PrefabInstanceState? nestedState =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(nested));
        Assert.NotNull(nestedState);

        manager.Edit(nested).Value = 999.0f;

        PendingPrefabInstance delta = PrefabDeltas.Compute(scene, nestedState);
        Assert.Single(delta.ComponentOps);
        Assert.Equal(PendingPrefabComponentOp.Kind.Modify, delta.ComponentOps[0].Op);
    }

    /// The whole loop: a scene with a nested instance saves, loads and resolves back to
    /// what it was, with both layers in the right places.
    [Fact]
    public void ANestedInstanceSurvivesSaveAndLoad()
    {
        Payloads payloads = BuildPayloads(55.0f);

        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle spawned = SpawnOuter(scene, payloads);

        // One scene level edit of the nested instance.
        EntityHandle nested = scene.GetFirstChild(spawned);
        manager.Edit(nested).Value = 999.0f;
        Guid nestedId = scene.GetEntityId(nested);
        Guid outerId = scene.GetEntityId(spawned);

        using Scene loaded = new Scene();
        HealthManager loadedManager = loaded.AddSystem<HealthManager>();
        RoundTrip(scene, loaded);

        Assert.Equal(0u, loaded.EntityCount);
        Assert.Equal(2, loaded.PendingPrefabInstanceCount);

        ScenePrefabs.ResolveScenePrefabs(loaded, payloads.Resolve);

        Assert.Equal(2u, loaded.EntityCount);
        EntityHandle restoredOuter = loaded.FindEntity(outerId);
        Assert.True(restoredOuter.IsAssigned, "the outer kept its id");
        EntityHandle restoredNested = loaded.FindEntity(nestedId);
        Assert.True(restoredNested.IsAssigned, "and so did the nested one");
        Assert.Equal(restoredOuter, loaded.GetParent(restoredNested));

        Assert.Equal(999.0f, loadedManager.Get(restoredNested).Value);
        Assert.Equal(2, loaded.PrefabInstanceCount);
        PrefabInstanceState? state = loaded.FindPrefabInstanceByRoot(nestedId);
        Assert.NotNull(state);
        Assert.Equal(outerId, state.OwnerRootEntityId);
    }

    /// Editing the INNER prefab reaches a nested instance, through the outer one.
    [Fact]
    public void EditingTheInnerPrefabReachesANestedInstance()
    {
        // This time the outer prefab does NOT customise the inner instance, so the inner
        // template's value is what shows.
        Payloads payloads = BuildPayloads(10.0f);

        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle spawned = SpawnOuter(scene, payloads);
        Assert.Equal(10.0f, manager.Get(scene.GetFirstChild(spawned)).Value);

        // The INNER prefab changes.
        Core.IO.MemoryStream editedInner = new Core.IO.MemoryStream();
        CaptureInner(editedInner, 44.0f);
        payloads.Add(InnerId, editedInner);

        // Rebuilding the inner prefab reaches the nested instance.
        uint rebuilt = PrefabRebuild.Rebuild(scene, InnerId, payloads.BytesOf(InnerId),
            payloads.Resolve);
        Assert.True(rebuilt >= 1);

        EntityHandle nested = scene.FindEntityByName("Barrel");
        Assert.True(nested.IsAssigned);
        Assert.Equal(44.0f, manager.Get(nested).Value);
    }

    /// A nested record whose owner never came back spawns STANDALONE rather than being
    /// lost: a demoted instance is recoverable, a deleted one is not.
    [Fact]
    public void AnOrphanedNestedRecordSpawnsStandalone()
    {
        Payloads payloads = BuildPayloads(55.0f);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        _ = SpawnOuter(scene, payloads);

        using Scene loaded = new Scene();
        _ = loaded.AddSystem<HealthManager>();
        RoundTrip(scene, loaded);

        // A resolver that can no longer reach the OUTER prefab: its record cannot spawn, so
        // the nested one is orphaned.
        ScenePrefabs.ResolveScenePrefabs(loaded,
            id => (id == OuterId) ? null : payloads.Resolve(id));

        EntityHandle survivor = loaded.FindEntityByName("Barrel");
        Assert.True(survivor.IsAssigned, "the nested instance was not lost with its owner");
        Assert.Equal(EntityHandle.Invalid, loaded.GetParent(survivor));
    }

    /// Applying an outer instance back to its prefab KEEPS what that instance says about
    /// its nested one.
    ///
    /// This is why a nested record is diffed against the child's own template rather than
    /// against the instance's baselines. The owner's customisation was folded INTO those
    /// baselines on purpose, so a baseline diff reports it as nothing at all, and the
    /// applied template would come out having forgotten it.
    [Fact]
    public void ApplyingAnOwnerKeepsWhatItSaysAboutItsNestedInstance()
    {
        Payloads payloads = BuildPayloads(55.0f);

        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle spawned = SpawnOuter(scene, payloads);
        PrefabInstanceState? state =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(spawned));
        Assert.NotNull(state);

        // Sanity: the outer's customisation of the inner is live and is the baseline.
        Assert.Equal(55.0f, manager.Get(scene.GetFirstChild(spawned)).Value);

        // Apply this instance back to the outer prefab.
        Core.IO.MemoryStream applied = new Core.IO.MemoryStream();
        Assert.True(PrefabApply.CaptureAsTemplate(scene, state, applied, payloads.Resolve,
            SceneStreamEncoding.Binary).IsOk);
        _ = applied.Seek(0, System.IO.SeekOrigin.Begin);
        payloads.Add(OuterId, applied);

        // A FRESH instance of the applied template still customises its nested one.
        using Scene target = new Scene();
        HealthManager targetManager = target.AddSystem<HealthManager>();
        EntityHandle fresh = SpawnOuter(target, payloads);

        Assert.True(fresh.IsAssigned);
        Assert.Equal(1u, target.GetChildCount(fresh));
        Assert.Equal(55.0f, targetManager.Get(target.GetFirstChild(fresh)).Value);
    }
}
