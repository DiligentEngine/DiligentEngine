using System;
using System.Collections.Generic;
using Xunit;

namespace Diligent.Scenes.Tests;

/// The records a scene HOLDS but does not interpret: prefab instance state, parked prefab
/// descriptors, and the component and settings records whose code has not arrived.
///
/// Scene.Resource drives all of it. The scene owns it because the scene owns the entities it
/// points at, and these are about that ownership behaving.
public class SceneBookkeepingTests
{
    /// An instance is found by its ROOT, and removing it drops the record without touching the
    /// entities, which are the caller's business.
    [Fact]
    public void PrefabInstanceStateIsFoundByItsRootAndRemovedByIt()
    {
        using Scene scene = new Scene("prefabs");
        EntityHandle root = scene.CreateEntity("root");
        Guid rootId = scene.GetEntityId(root);

        PrefabInstanceState state = new PrefabInstanceState
        {
            PrefabId = Id(1),
            RootEntityId = rootId,
        };
        scene.AddPrefabInstance(state);

        Assert.Equal(1, scene.PrefabInstanceCount);
        Assert.Same(state, scene.FindPrefabInstanceByRoot(rootId));
        Assert.Null(scene.FindPrefabInstanceByRoot(Id(99)));

        scene.RemovePrefabInstance(rootId);
        Assert.Equal(0, scene.PrefabInstanceCount);
        Assert.True(scene.IsValid(root), "the entities were left alone");
    }

    /// A record whose root entity was DESTROYED is pruned during the walk, so nothing has to be
    /// kept in step through a destroy hook.
    [Fact]
    public void WalkingPrefabInstancesPrunesTheOnesWhoseRootIsGone()
    {
        using Scene scene = new Scene("prefabs");
        EntityHandle liveRoot = scene.CreateEntity("live");
        EntityHandle deadRoot = scene.CreateEntity("dead");

        PrefabInstanceState live = new PrefabInstanceState
        {
            RootEntityId = scene.GetEntityId(liveRoot),
        };
        scene.AddPrefabInstance(live);

        PrefabInstanceState dead = new PrefabInstanceState
        {
            RootEntityId = scene.GetEntityId(deadRoot),
        };
        scene.AddPrefabInstance(dead);

        scene.DestroyEntity(deadRoot);

        int visited = 0;
        scene.ForEachPrefabInstance(state =>
        {
            visited++;
            Assert.Same(live, state);
        });

        Assert.Equal(1, visited);
        Assert.True(scene.PrefabInstanceCount == 1,
            "the orphan was pruned, not merely skipped");
    }

    /// A parked descriptor is walked WITHOUT being consumed, so a load then save with no resolve in
    /// between re-emits it verbatim and stays lossless. Taking them is the separate, consuming
    /// operation.
    [Fact]
    public void PendingPrefabsAreWalkedWithoutConsumingAndTakenSeparately()
    {
        using Scene scene = new Scene("pending");

        scene.AddPendingPrefabInstance(new PendingPrefabInstance { PrefabId = Id(1) });
        scene.AddPendingPrefabInstance(new PendingPrefabInstance { PrefabId = Id(2) });

        int walked = 0;
        scene.ForEachPendingPrefabInstance(pending => walked++);
        Assert.Equal(2, walked);
        Assert.True(scene.PendingPrefabInstanceCount == 2, "walking consumed nothing");

        List<PendingPrefabInstance> taken = [];
        scene.TakePendingPrefabInstances(taken);

        Assert.Equal(2, taken.Count);
        Assert.True(scene.PendingPrefabInstanceCount == 0, "and taking took them");
    }

    /// A component record whose manager is absent is kept VERBATIM and taken by type when the
    /// manager arrives. Never dropped: dropping it would silently lose a plugin's data from every
    /// save made while the plugin was not loaded.
    [Fact]
    public void UnresolvedComponentsAreKeptAndTakenByType()
    {
        using Scene scene = new Scene("unresolved");

        scene.AddUnresolvedComponent(new UnresolvedComponent
        {
            TypeId = "plugin.Health",
            Owner = Id(1),
        });
        scene.AddUnresolvedComponent(new UnresolvedComponent
        {
            TypeId = "plugin.Health",
            Owner = Id(2),
        });
        scene.AddUnresolvedComponent(new UnresolvedComponent { TypeId = "plugin.Mana" });

        Assert.Equal(3, scene.UnresolvedComponents.Length);

        List<UnresolvedComponent> taken = [];
        scene.TakeUnresolvedComponents("plugin.Health", taken);

        Assert.True(taken.Count == 2, "both of that type");
        Assert.True(scene.UnresolvedComponents.Length == 1, "and the other type stayed");
        Assert.Equal("plugin.Mana", scene.UnresolvedComponents[0].TypeId);
    }

    /// The same bargain for a SYSTEM's settings block, one level up. There is at most one per
    /// system, so taking it is a single record rather than a list.
    [Fact]
    public void UnresolvedSettingsAreKeptAndTakenBySystem()
    {
        using Scene scene = new Scene("unresolved");

        UnresolvedSettings settings = new UnresolvedSettings { SystemId = "plugin.contrib" };
        scene.AddUnresolvedSettings(settings);
        Assert.Equal(1, scene.UnresolvedSettingsRecords.Length);

        Assert.Null(scene.TakeUnresolvedSettings("plugin.missing"));
        Assert.True(scene.UnresolvedSettingsRecords.Length == 1, "a miss takes nothing");

        UnresolvedSettings? taken = scene.TakeUnresolvedSettings("plugin.contrib");
        Assert.Same(settings, taken);
        Assert.Equal(0, scene.UnresolvedSettingsRecords.Length);
    }

    private static Guid Id(uint value) =>
        new Guid((int)value, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1);
}
