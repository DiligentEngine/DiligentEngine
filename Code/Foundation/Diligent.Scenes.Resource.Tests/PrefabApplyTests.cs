using System;
using Diligent.Core;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// Applying an instance back to its prefab.
///
/// The two rules that keep every OTHER instance working: members keep their SOURCE ids, so
/// the deltas keyed on them still name the same things, and the root's placement does not
/// become template content.
public class PrefabApplyTests
{
    private static Guid PrefabId => new Guid(0xABCD, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

    private static void CapturePayload(Core.IO.MemoryStream payload, float health = 200.0f)
    {
        using Scene template = new Scene();
        HealthManager manager = template.AddSystem<HealthManager>();
        EntityHandle root = template.CreateEntity("Turret");
        template.SetParent(template.CreateEntity("Barrel"), root);
        manager.Add(root).Value = health;
        Assert.True(PrefabCapture.Capture(template, root, payload, SceneStreamEncoding.Binary)
            .IsOk);
        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);
    }

    /// What the instance became IS the template afterwards, and a second instance spawned
    /// from it agrees.
    [Fact]
    public void AnInstancesEditsBecomeTheTemplate()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        PrefabInstanceState? state =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(spawned));
        Assert.NotNull(state);

        manager.Edit(spawned).Value = 77.0f;

        Core.IO.MemoryStream applied = new Core.IO.MemoryStream();
        Assert.True(PrefabApply
            .CaptureAsTemplate(scene, state, applied, null, SceneStreamEncoding.Binary).IsOk);
        _ = applied.Seek(0, System.IO.SeekOrigin.Begin);

        // A fresh instance of the NEW template carries the edit.
        using Scene target = new Scene();
        HealthManager targetManager = target.AddSystem<HealthManager>();
        EntityHandle fresh = PrefabSpawn.Spawn(target, applied, PrefabId);

        Assert.True(fresh.IsAssigned);
        Assert.Equal("Turret", target.GetEntityName(fresh));
        Assert.Equal(1u, target.GetChildCount(fresh));
        Assert.Equal(77.0f, targetManager.Get(fresh).Value);
    }

    /// Members keep their SOURCE ids, so another instance's overrides still name the same
    /// things after an apply. Writing live ids would orphan every delta in the project.
    [Fact]
    public void MembersKeepTheirSourceIdsSoOtherInstancesStillMatch()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        HealthManager manager = scene.AddSystem<HealthManager>();
        EntityHandle first = PrefabSpawn.Spawn(scene, payload, PrefabId);
        _ = payload.Seek(0, System.IO.SeekOrigin.Begin);
        EntityHandle second = PrefabSpawn.Spawn(scene, payload, PrefabId);

        PrefabInstanceState? firstState =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(first));
        Assert.NotNull(firstState);

        // The second instance is remembered by its root GUID, not by its state: a rebuild
        // destroys and recreates the state objects, so a reference held across one is stale.
        Guid secondRootId = scene.GetEntityId(second);

        // The second instance has an override of its own.
        manager.Edit(second).Value = 5.0f;

        // The FIRST is applied back to the prefab.
        manager.Edit(first).Value = 77.0f;
        Core.IO.MemoryStream applied = new Core.IO.MemoryStream();
        Assert.True(PrefabApply
            .CaptureAsTemplate(scene, firstState, applied, null, SceneStreamEncoding.Binary)
            .IsOk);
        _ = applied.Seek(0, System.IO.SeekOrigin.Begin);
        byte[] appliedBytes = applied.Bytes.ToArray();

        // The source ids in the written template are the ones the OTHER instance is keyed
        // on, so a rebuild against it still finds its member and keeps its override.
        Assert.Equal(2u, PrefabRebuild.Rebuild(scene, PrefabId, appliedBytes));

        EntityHandle survivor = scene.FindEntity(secondRootId);
        Assert.True(survivor.IsAssigned);
        Assert.Equal(5.0f, manager.Get(survivor).Value);
    }

    /// An instance's PLACEMENT does not become template content. A root transform belongs
    /// to the one instance; letting it through would teleport every other instance to
    /// wherever this one happened to be sitting.
    [Fact]
    public void ThePlacementDoesNotLeakIntoTheTemplate()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        PrefabInstanceState? state =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(spawned));
        Assert.NotNull(state);

        // The user drags it somewhere.
        Transform placed = new Transform { Position = new Float3(100, 200, 300) };
        scene.SetLocalTransform(spawned, placed);

        Core.IO.MemoryStream applied = new Core.IO.MemoryStream();
        Assert.True(PrefabApply
            .CaptureAsTemplate(scene, state, applied, null, SceneStreamEncoding.Binary).IsOk);
        _ = applied.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene target = new Scene();
        _ = target.AddSystem<HealthManager>();
        EntityHandle fresh = PrefabSpawn.Spawn(target, applied, PrefabId);

        Transform transform = target.GetLocalTransform(fresh);
        Assert.Equal(0.0f, transform.Position.X);
        Assert.Equal(0.0f, transform.Position.Y);
        Assert.Equal(0.0f, transform.Position.Z);
    }

    /// An entity the user ADDED under the instance becomes part of the template, under a
    /// brand new source id: it was never in the template, so nothing was keyed on it.
    [Fact]
    public void AUserAddedEntityJoinsTheTemplate()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        PrefabInstanceState? state =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(spawned));
        Assert.NotNull(state);

        EntityHandle addition = scene.CreateEntity("Scope");
        scene.SetParent(addition, scene.GetFirstChild(spawned));

        Core.IO.MemoryStream applied = new Core.IO.MemoryStream();
        Assert.True(PrefabApply
            .CaptureAsTemplate(scene, state, applied, null, SceneStreamEncoding.Binary).IsOk);
        _ = applied.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene target = new Scene();
        _ = target.AddSystem<HealthManager>();
        _ = PrefabSpawn.Spawn(target, applied, PrefabId);

        Assert.Equal(3u, target.EntityCount);
        Assert.True(target.FindEntityByPath("Turret/Barrel/Scope").IsAssigned);
    }

    /// A moved MEMBER is template content, unlike the root: it is where the template says
    /// that part sits, not where the instance was put.
    [Fact]
    public void AMovedMemberIsTemplateContent()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        PrefabInstanceState? state =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(spawned));
        Assert.NotNull(state);

        Transform moved = new Transform { Position = new Float3(0, 7, 0) };
        scene.SetLocalTransform(scene.GetFirstChild(spawned), moved);

        Core.IO.MemoryStream applied = new Core.IO.MemoryStream();
        Assert.True(PrefabApply
            .CaptureAsTemplate(scene, state, applied, null, SceneStreamEncoding.Binary).IsOk);
        _ = applied.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene target = new Scene();
        _ = target.AddSystem<HealthManager>();
        EntityHandle fresh = PrefabSpawn.Spawn(target, applied, PrefabId);

        Assert.Equal(7.0f, target.GetLocalTransform(target.GetFirstChild(fresh)).Position.Y);
    }

    /// Applying an instance whose root is gone says so rather than writing a ruin.
    [Fact]
    public void ApplyingADeadInstanceIsRefused()
    {
        Core.IO.MemoryStream payload = new Core.IO.MemoryStream();
        CapturePayload(payload);

        using Scene scene = new Scene();
        _ = scene.AddSystem<HealthManager>();
        EntityHandle spawned = PrefabSpawn.Spawn(scene, payload, PrefabId);
        PrefabInstanceState? state =
            scene.FindPrefabInstanceByRoot(scene.GetEntityId(spawned));
        Assert.NotNull(state);
        scene.DestroyEntity(spawned);

        Core.IO.MemoryStream applied = new Core.IO.MemoryStream();
        Result refused = PrefabApply.CaptureAsTemplate(scene, state, applied, null,
            SceneStreamEncoding.Binary);
        Assert.True(refused.IsError);
        Assert.Equal(ErrorCode.NotFound, refused.Error);
    }
}
