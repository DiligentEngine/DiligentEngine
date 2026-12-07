using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// The post load pass reaching a component's resource references.
///
/// Loading leaves a reference unbound on purpose: binding needs a manager over the
/// database the scene came from, and the loader has no business knowing about one. This is
/// the pass that closes that, and it has to reach COMPONENTS, not only the systems'
/// settings blocks.
public class ComponentResourceTests
{
    [Fact]
    public void TheResolvePassReachesEveryComponentThatHoldsReferences()
    {
        using Scene scene = new Scene();
        AmmoManager manager = scene.AddSystem<AmmoManager>();

        EntityHandle first = scene.CreateEntity("First");
        EntityHandle second = scene.CreateEntity("Second");
        manager.Add(first).Rounds = 30;
        manager.Add(second).Rounds = 12;

        Assert.Equal(0, manager.Get(first).Binds);

        // The pass only hands the manager through, so nothing in the database is read.
        using SceneResourceFixture fixture =
            new SceneResourceFixture("scratch_scene_component_binds");
        SceneResolve.ResolveSceneResources(scene, fixture.Manager);

        Assert.Equal(1, manager.Get(first).Binds);
        Assert.Equal(1, manager.Get(second).Binds);

        // Idempotent: running it again is a re bind, not a fault.
        SceneResolve.ResolveSceneResources(scene, fixture.Manager);
        Assert.Equal(2, manager.Get(first).Binds);
    }

    /// A component with NO references costs nothing: its manager does not implement the
    /// bind, so the pass walks past it.
    [Fact]
    public void AComponentWithoutReferencesIsUntouched()
    {
        using Scene scene = new Scene();
        HealthManager health = scene.AddSystem<HealthManager>();
        EntityHandle entity = scene.CreateEntity("Plain");
        health.Add(entity).Value = 5.0f;

        using SceneResourceFixture fixture =
            new SceneResourceFixture("scratch_scene_component_plain");
        SceneResolve.ResolveSceneResources(scene, fixture.Manager);

        Assert.Equal(5.0f, health.Get(entity).Value);
    }
}
