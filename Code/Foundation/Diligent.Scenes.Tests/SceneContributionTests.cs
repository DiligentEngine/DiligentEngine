using System;
using System.Collections.Generic;
using Xunit;

namespace Diligent.Scenes.Tests;

/// Modules a plugin contributes at RUNTIME.
///
/// The contribution list is process wide, so each test clears its own key first: sharing state
/// between tests is exactly the failure these would otherwise cause each other. The collection is
/// what keeps them from running beside SceneCompositionTests as well.
[Collection(SceneGlobals.Name)]
public class SceneContributionTests
{
    /// A scene composed AFTER a contribution gets its system through the tail of every
    /// instantiation, and one composed after it is withdrawn does not.
    [Fact]
    public void InstantiateAppendsContributedSystemsAndRemoveWithdrawsThem()
    {
        SceneModuleContributions registry = SceneModuleContributions.Global;
        registry.Remove(typeof(ContributedSystem));

        List<Type> recorded = [];
        registry.SetRegistrationObserver(systemType => recorded.Add(systemType));

        registry.Add(MakeContribution());

        // Idempotent by system type: no second insert, and so no second record.
        registry.Add(MakeContribution());
        registry.SetRegistrationObserver(null);

        Assert.Equal(typeof(ContributedSystem), Assert.Single(recorded));
        Assert.True(registry.Contains(typeof(ContributedSystem)));

        SceneModule moduleA = new SceneModule("a", CompositionProbes.InstallA,
            CompositionProbes.ReflectA);
        SceneComposition composition = SceneComposition.Build([moduleA]);

        using Scene scene = new Scene("contrib-new");
        composition.Instantiate(scene);
        Assert.True(scene.HasSystem<ContributedSystem>());

        ContributedSystem? contributed = scene.GetSystem<ContributedSystem>();
        Assert.NotNull(contributed);
        Assert.Equal(7, Assert.IsType<ContributedSettings>(contributed.Settings).Value);

        registry.Remove(typeof(ContributedSystem));
        Assert.False(registry.Contains(typeof(ContributedSystem)));

        using Scene later = new Scene("contrib-after-remove");
        composition.Instantiate(later);
        Assert.False(later.HasSystem<ContributedSystem>());
    }

    /// A scene ALREADY ALIVE gains the system when the contribution arrives and loses it when the
    /// contribution goes.
    ///
    /// The removal order is what matters: the system goes while the code that built it is still
    /// loaded, which is the whole reason the withdrawal happens before the plugin's registrations
    /// reverse.
    [Fact]
    public void ALiveSceneGainsTheSystemOnAddAndLosesItOnRemove()
    {
        SceneModuleContributions registry = SceneModuleContributions.Global;
        registry.Remove(typeof(ContributedSystem));

        using Scene live = new Scene("contrib-live");
        List<Scene> liveScenes = [live];

        registry.SetLiveSceneSink(visit =>
        {
            foreach (Scene scene in liveScenes)
            {
                visit(scene);
            }
        });

        registry.Add(MakeContribution());
        Assert.True(live.HasSystem<ContributedSystem>(), "applied to the already alive scene");

        registry.Remove(typeof(ContributedSystem));
        Assert.False(live.HasSystem<ContributedSystem>(), "and withdrawn from it");

        registry.SetLiveSceneSink(null);
    }

    /// Removing a system DESTROYS it, and every lookup forgets it. A manager's pool goes with it,
    /// which is what makes unloading the code behind it safe.
    [Fact]
    public void RemoveSystemDestroysItAndEveryLookupForgetsIt()
    {
        using Scene scene = new Scene("remove-system");
        ContributedSystem system = scene.AddSystem<ContributedSystem>();
        Assert.NotNull(system);
        Assert.Equal(1, scene.Systems.Length);

        Assert.True(scene.RemoveSystem<ContributedSystem>());
        Assert.False(scene.HasSystem<ContributedSystem>());
        Assert.Null(scene.GetSystem<ContributedSystem>());
        Assert.Equal(0, scene.Systems.Length);

        Assert.False(scene.RemoveSystem<ContributedSystem>(),
            "removing again says so rather than faulting");
    }

    private static SceneModuleContribution MakeContribution() =>
        new SceneModuleContribution("contrib", CompositionProbes.InstallContribution, null,
            typeof(ContributedSystem));
}

/// Scene.EntityWorldBounds merges what every measuring system (ISceneEntityBounds) answers, and
/// says when none does.
public class EntityBoundsTests
{
    [Fact]
    public void EveryMeasuringSystemsAnswerMergesAndNoneIsFalse()
    {
        using Scene scene = new Scene();
        EntityHandle crate = scene.CreateEntity("Crate");
        EntityHandle marker = scene.CreateEntity("Marker");

        // No system measures anything yet.
        Assert.False(scene.EntityWorldBounds(crate, out _));

        // One system: its box.
        MeshMeasure mesh = scene.AddSystem<MeshMeasure>();
        mesh.Entity = crate;
        mesh.Box = new Core.AABB(new Core.Float3(0.0f, 0.0f, 0.0f),
            new Core.Float3(1.0f, 2.0f, 1.0f));
        Assert.True(scene.EntityWorldBounds(crate, out Core.AABB one));
        Assert.Equal(2.0f, one.Max.Y);

        // A second one: the box holding both.
        ColliderMeasure collider = scene.AddSystem<ColliderMeasure>();
        collider.Entity = crate;
        collider.Box = new Core.AABB(new Core.Float3(-1.0f, 0.0f, 0.0f),
            new Core.Float3(0.5f, 1.0f, 3.0f));
        Assert.True(scene.EntityWorldBounds(crate, out Core.AABB both));
        Assert.True((both.Min.X == -1.0f) && (both.Max.Y == 2.0f) && (both.Max.Z == 3.0f));

        // An entity neither measures.
        Assert.False(scene.EntityWorldBounds(marker, out _));
    }

    /// Measures one entity as a fixed box: what a render or physics domain answers.
    public class MeshMeasure : SceneSystem, ISceneEntityBounds
    {
        public EntityHandle Entity { get; set; } = EntityHandle.Invalid;

        public Core.AABB Box { get; set; }

        public override ISceneEntityBounds AsEntityBounds => this;

        public bool EntityBounds(Scene scene, EntityHandle entity, out Core.AABB outBounds)
        {
            outBounds = Box;
            return entity == Entity;
        }
    }

    /// A second domain, a collider reaching further.
    public sealed class ColliderMeasure : MeshMeasure
    {
    }
}
