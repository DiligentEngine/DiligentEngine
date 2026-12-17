using System;
using Diligent.Core;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// Capture, spawn, and the deltas derived from what an instance became.
public class PrefabTests
{
    private static Guid PrefabId => new Guid(0xABCD, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

    /// A template scene with a two entity subtree and a component on the root.
    private static EntityHandle BuildTemplate(Scene scene, out HealthManager manager)
    {
        manager = scene.AddSystem<HealthManager>();
        EntityHandle root = scene.CreateEntity("Turret");
        EntityHandle barrel = scene.CreateEntity("Barrel");
        scene.SetParent(barrel, root);

        Transform transform = new Transform { Position = new Float3(0, 1, 0) };
        scene.SetLocalTransform(barrel, transform);

        manager.Add(root).Value = 200.0f;
        return root;
    }

    private static void CaptureTo(Scene scene, EntityHandle root, Core.IO.MemoryStream payload,
        SceneStreamEncoding encoding = SceneStreamEncoding.Binary)
    {
        Assert.True(PrefabCapture.Capture(scene, root, payload, encoding).IsOk);
        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);
    }

    [Fact]
    public void APrefabCapturesAndSpawnsAsAnIndependentCopy()
    {
        using Scene template = new Scene();
        EntityHandle root = BuildTemplate(template, out HealthManager templateManager);

        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CaptureTo(template, root, payload);

        // Spawned into the TEMPLATE'S OWN scene, which is where "fresh ids" is a claim
        // with any content. A guid is scene scoped, so two separate scenes minting the
        // same sequence from the same seed is expected rather than a collision.
        EntityHandle spawned = PrefabSpawn.Spawn(template, payload, PrefabId);

        Assert.True(spawned.IsAssigned);
        Assert.Equal("Turret", template.GetEntityName(spawned));
        Assert.Equal(1u, template.GetChildCount(spawned));
        Assert.Equal("Barrel", template.GetEntityName(template.GetFirstChild(spawned)));
        Assert.Equal(200.0f, templateManager.Get(spawned).Value);

        // The template's guids stay the template's: an instance sharing one would BE that
        // entity as far as every map in the scene is concerned.
        Assert.NotEqual(root, spawned);
        Assert.NotEqual(template.GetEntityId(root), template.GetEntityId(spawned));

        // And the instance is recorded, with a baseline per member.
        Assert.Equal(1, template.PrefabInstanceCount);
        PrefabInstanceState? state =
            template.FindPrefabInstanceByRoot(template.GetEntityId(spawned));
        Assert.NotNull(state);
        Assert.Equal(PrefabId, state.PrefabId);
        Assert.Equal(2, state.SourceIds.Count);
        Assert.Single(state.ComponentBaselines);
    }

    /// Two instances of one payload are independent: editing one leaves the other alone.
    [Fact]
    public void TwoInstancesOfOnePayloadAreIndependent()
    {
        using Scene template = new Scene();
        EntityHandle root = BuildTemplate(template, out _);
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CaptureTo(template, root, payload);

        using Scene target = new Scene();
        HealthManager manager = target.AddSystem<HealthManager>();

        EntityHandle first = PrefabSpawn.Spawn(target, payload, PrefabId);
        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);
        EntityHandle second = PrefabSpawn.Spawn(target, payload, PrefabId);

        Assert.True(first.IsAssigned && second.IsAssigned);
        Assert.NotEqual(first, second);
        Assert.NotEqual(target.GetEntityId(first), target.GetEntityId(second));
        Assert.Equal(2, target.PrefabInstanceCount);

        manager.Edit(first).Value = 5.0f;
        Assert.Equal(200.0f, manager.Get(second).Value);
    }

    /// An instance that was NOT edited has no overrides. That is what makes an override
    /// meaningful: if spawning itself produced differences, every save would carry noise.
    [Fact]
    public void AnUntouchedInstanceHasNoOverrides()
    {
        using Scene template = new Scene();
        EntityHandle root = BuildTemplate(template, out _);
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CaptureTo(template, root, payload);

        using Scene target = new Scene();
        _ = target.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(target, payload, PrefabId);
        PrefabInstanceState? state =
            target.FindPrefabInstanceByRoot(target.GetEntityId(spawned));
        Assert.NotNull(state);

        PendingPrefabInstance delta = PrefabDeltas.Compute(target, state);

        Assert.Empty(delta.ComponentOps);
        Assert.Empty(delta.OverrideTransformIds);
        Assert.Empty(delta.DestroyedMembers);
    }

    /// Every kind of edit shows up as exactly one op, DERIVED from the baseline rather than
    /// tracked as it happened.
    [Fact]
    public void EditsAreDerivedAsOverrides()
    {
        using Scene template = new Scene();
        EntityHandle root = BuildTemplate(template, out _);
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CaptureTo(template, root, payload);

        using Scene target = new Scene();
        HealthManager manager = target.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(target, payload, PrefabId);
        PrefabInstanceState? state =
            target.FindPrefabInstanceByRoot(target.GetEntityId(spawned));
        Assert.NotNull(state);

        // A changed component value.
        manager.Edit(spawned).Value = 42.0f;

        // A moved member.
        EntityHandle barrel = target.GetFirstChild(spawned);
        Transform moved = new Transform { Position = new Float3(9, 9, 9) };
        target.SetLocalTransform(barrel, moved);

        PendingPrefabInstance delta = PrefabDeltas.Compute(target, state);

        Assert.Single(delta.ComponentOps);
        Assert.Equal(PendingPrefabComponentOp.Kind.Modify, delta.ComponentOps[0].Op);
        Assert.Single(delta.OverrideTransformIds);
        Assert.Equal(9.0f, delta.OverrideTransforms[0].Position.X);
    }

    /// Adding, removing and deleting are each their own kind of override.
    [Fact]
    public void AddRemoveAndDeleteAreDistinctOverrides()
    {
        using Scene template = new Scene();
        EntityHandle root = BuildTemplate(template, out _);
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CaptureTo(template, root, payload);

        using Scene target = new Scene();
        HealthManager manager = target.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(target, payload, PrefabId);
        PrefabInstanceState? state =
            target.FindPrefabInstanceByRoot(target.GetEntityId(spawned));
        Assert.NotNull(state);

        // The barrel gains a component the template never gave it.
        EntityHandle barrel = target.GetFirstChild(spawned);
        manager.Add(barrel).Value = 1.0f;

        // The root loses the one it had.
        manager.RemoveComponent(spawned);

        PendingPrefabInstance delta = PrefabDeltas.Compute(target, state);

        Assert.Equal(2, delta.ComponentOps.Count);
        bool sawAdd = false;
        bool sawRemove = false;
        foreach (PendingPrefabComponentOp op in delta.ComponentOps)
        {
            if (op.Op == PendingPrefabComponentOp.Kind.Add)
            {
                sawAdd = true;
            }

            if (op.Op == PendingPrefabComponentOp.Kind.Remove)
            {
                sawRemove = true;
            }
        }

        Assert.True(sawAdd && sawRemove);

        // And a member deleted out of the instance is itself an override: respawning must
        // not bring it back.
        target.DestroyEntity(barrel);
        PendingPrefabInstance afterDelete = PrefabDeltas.Compute(target, state);
        Assert.Single(afterDelete.DestroyedMembers);
    }

    /// Re-applying a descriptor onto a fresh spawn reproduces the edited instance. This is
    /// the round trip a saved scene depends on: reference plus deltas, back to what it was.
    [Fact]
    public void ApplyingDeltasReproducesTheEditedInstance()
    {
        using Scene template = new Scene();
        EntityHandle root = BuildTemplate(template, out _);
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CaptureTo(template, root, payload);

        using Scene target = new Scene();
        HealthManager manager = target.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(target, payload, PrefabId);
        PrefabInstanceState? state =
            target.FindPrefabInstanceByRoot(target.GetEntityId(spawned));
        Assert.NotNull(state);

        manager.Edit(spawned).Value = 42.0f;
        EntityHandle barrel = target.GetFirstChild(spawned);
        Transform moved = new Transform { Position = new Float3(9, 9, 9) };
        target.SetLocalTransform(barrel, moved);

        PendingPrefabInstance delta = PrefabDeltas.Compute(target, state);

        // A second scene: spawn clean, then apply.
        using Scene restored = new Scene();
        HealthManager restoredManager = restored.AddSystem<HealthManager>();
        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);
        EntityHandle respawned = PrefabSpawn.Spawn(restored, payload, PrefabId);
        PrefabInstanceState? respawnedState =
            restored.FindPrefabInstanceByRoot(restored.GetEntityId(respawned));

        Assert.Equal(200.0f, restoredManager.Get(respawned).Value);
        PrefabDeltas.Apply(restored, respawnedState, delta);

        Assert.Equal(42.0f, restoredManager.Get(respawned).Value);
        Assert.Equal(9.0f,
            restored.GetLocalTransform(restored.GetFirstChild(respawned)).Position.X);
    }

    /// A payload captured as TEXT spawns the same way: capture and spawn agree across both
    /// encodings, because spawning sniffs rather than being told.
    [Fact]
    public void ATextPayloadSpawnsTheSameWay()
    {
        using Scene template = new Scene();
        EntityHandle root = BuildTemplate(template, out _);
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CaptureTo(template, root, payload, SceneStreamEncoding.Text);

        using Scene target = new Scene();
        HealthManager manager = target.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(target, payload, PrefabId);

        Assert.True(spawned.IsAssigned);
        Assert.Equal("Turret", target.GetEntityName(spawned));
        Assert.Equal(1u, target.GetChildCount(spawned));
        Assert.Equal(200.0f, manager.Get(spawned).Value);
    }

    /// A component's reference to another MEMBER of the template becomes the instance's
    /// own copy, so two instances do not both point at the same entity.
    [Fact]
    public void AnEntityReferenceInsideTheTemplateFollowsTheInstance()
    {
        using Scene template = new Scene();
        HealthManager manager = template.AddSystem<HealthManager>();
        EntityHandle root = template.CreateEntity("Turret");
        EntityHandle barrel = template.CreateEntity("Barrel");
        template.SetParent(barrel, root);

        // The root points at the barrel, by id.
        manager.Add(root).Target = new EntityRef(template.GetEntityId(barrel));

        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CaptureTo(template, root, payload);

        // Into the template's own scene, so "the instance's barrel, not the template's" is
        // a distinction the ids can actually express.
        EntityHandle spawned = PrefabSpawn.Spawn(template, payload, PrefabId);
        EntityHandle spawnedBarrel = template.GetFirstChild(spawned);

        Assert.Equal(template.GetEntityId(spawnedBarrel), manager.Get(spawned).Target.Id);
        Assert.NotEqual(template.GetEntityId(barrel), manager.Get(spawned).Target.Id);
    }
}
