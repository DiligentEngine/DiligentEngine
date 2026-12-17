using System;
using Diligent.Core;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// What an inspector asks to mark a field as overridden.
///
/// It asks the same question saving does, so what the inspector shows and what the file
/// records cannot disagree.
public class PrefabOverrideQueryTests
{
    private static Guid PrefabId => new Guid(0xABCD, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);

    private static EntityHandle SpawnTurret(Scene scene, out HealthManager manager)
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

        manager = scene.AddSystem<HealthManager>();
        return PrefabSpawn.Spawn(scene, payload, PrefabId);
    }

    [Fact]
    public void AMemberIsFoundAndAPlainEntityIsNot()
    {
        using Scene scene = new Scene();
        EntityHandle spawned = SpawnTurret(scene, out _);
        EntityHandle plain = scene.CreateEntity("Plain");

        Assert.True(PrefabOverrides.FindMember(scene, scene.GetEntityId(spawned),
            out PrefabMemberInfo member));
        Assert.NotNull(member.State);
        Assert.Equal(PrefabId, member.State.PrefabId);

        Assert.True(PrefabOverrides.FindMember(scene,
            scene.GetEntityId(scene.GetFirstChild(spawned)), out PrefabMemberInfo child));
        Assert.NotEqual(member.MemberIndex, child.MemberIndex);

        Assert.False(PrefabOverrides.FindMember(scene, scene.GetEntityId(plain), out _));
    }

    /// All three ways a component can differ read as an override. An inspector noticing
    /// only the first would show a field as clean after somebody deleted it.
    [Fact]
    public void EveryKindOfDifferenceReadsAsAnOverride()
    {
        using Scene scene = new Scene();
        EntityHandle spawned = SpawnTurret(scene, out HealthManager manager);
        EntityHandle barrel = scene.GetFirstChild(spawned);

        Assert.True(PrefabOverrides.FindMember(scene, scene.GetEntityId(spawned),
            out PrefabMemberInfo root));
        Assert.True(PrefabOverrides.FindMember(scene, scene.GetEntityId(barrel),
            out PrefabMemberInfo member));

        // Untouched.
        Assert.False(PrefabOverrides.IsComponentOverridden(scene, root, manager));
        Assert.False(PrefabOverrides.IsTransformOverridden(scene, root));

        // Modified.
        manager.Edit(spawned).Value = 1.0f;
        Assert.True(PrefabOverrides.IsComponentOverridden(scene, root, manager));

        // Added, where the template gave none.
        Assert.False(PrefabOverrides.IsComponentOverridden(scene, member, manager));
        _ = manager.Add(barrel);
        Assert.True(PrefabOverrides.IsComponentOverridden(scene, member, manager));

        // Removed, where the template gave one.
        manager.RemoveComponent(spawned);
        Assert.True(PrefabOverrides.IsComponentOverridden(scene, root, manager));

        // And a move.
        Transform moved = new Transform { Position = new Float3(1, 2, 3) };
        scene.SetLocalTransform(barrel, moved);
        Assert.True(PrefabOverrides.IsTransformOverridden(scene, member));
    }

    /// The query and the save agree: what reads as overridden is what gets written.
    [Fact]
    public void TheQueryAgreesWithWhatIsSaved()
    {
        using Scene scene = new Scene();
        EntityHandle spawned = SpawnTurret(scene, out HealthManager manager);
        manager.Edit(spawned).Value = 77.0f;

        Assert.True(PrefabOverrides.FindMember(scene, scene.GetEntityId(spawned),
            out PrefabMemberInfo member));
        Assert.True(PrefabOverrides.IsComponentOverridden(scene, member, manager));
        Assert.NotNull(member.State);

        PendingPrefabInstance delta = PrefabDeltas.Compute(scene, member.State);
        Assert.Single(delta.ComponentOps);
        Assert.Equal(PendingPrefabComponentOp.Kind.Modify, delta.ComponentOps[0].Op);
    }
}
