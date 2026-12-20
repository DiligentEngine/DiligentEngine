using System.Collections.Generic;
using Xunit;

namespace Diligent.Scenes.Tests;

/// A transient entity goes away once nothing under it plays any more, or after its time; only while
/// the scene simulates.
public class TransientTests
{
    /// Stands in for a system with playing components (particles, audio): the entities it names
    /// play until they are taken out.
    private sealed class Player : SceneSystem, IScenePlayback
    {
        public HashSet<EntityHandle> Playing { get; } = [];

        public override IScenePlayback AsPlayback => this;

        public bool IsPlaying(EntityHandle entity) => Playing.Contains(entity);
    }

    private static Scene Running(out Player player, out TransientComponentManager transients)
    {
        Scene scene = new Scene("transient");
        player = scene.AddSystem<Player>();
        transients = scene.AddSystem<TransientComponentManager>();
        scene.SetSimulationEnabled(true);
        return scene;
    }

    /// It stays while something under it plays, its child's sound or effect included, and goes,
    /// children and all, once the last of them ends.
    [Fact]
    public void ItGoesOnceNothingUnderItPlays()
    {
        using Scene scene = Running(out Player player, out TransientComponentManager transients);
        EntityHandle root = scene.CreateEntity("hit");
        EntityHandle sparks = scene.CreateEntity("sparks");
        EntityHandle smoke = scene.CreateEntity("smoke");
        scene.SetParent(sparks, root);
        scene.SetParent(smoke, root);
        _ = transients.Add(root);
        player.Playing.Add(sparks);
        player.Playing.Add(smoke);

        scene.Update(0.016f);
        Assert.True(scene.IsValid(root));

        _ = player.Playing.Remove(sparks);
        scene.Update(0.016f);
        Assert.True(scene.IsValid(root), "the smoke still plays");

        _ = player.Playing.Remove(smoke);
        scene.Update(0.016f);
        Assert.False(scene.IsValid(root));
        Assert.False(scene.IsValid(smoke));
    }

    /// With a time, it lasts that long whatever plays under it, so a looping effect ends.
    [Fact]
    public void WithATimeItLastsThatLong()
    {
        using Scene scene = Running(out Player player, out TransientComponentManager transients);
        EntityHandle root = scene.CreateEntity("glow");
        transients.Add(root).Seconds = 0.5f;
        player.Playing.Add(root);

        scene.Update(0.25f);
        Assert.True(scene.IsValid(root));
        scene.Update(0.25f);
        Assert.False(scene.IsValid(root));
    }

    /// An editor's scene keeps what was placed: nothing goes while it does not simulate.
    [Fact]
    public void ItStaysWhileTheSceneDoesNotSimulate()
    {
        using Scene scene = new Scene("edit");
        TransientComponentManager transients = scene.AddSystem<TransientComponentManager>();
        scene.SetSimulationEnabled(false);
        EntityHandle root = scene.CreateEntity("placed");
        _ = transients.Add(root);

        scene.Update(0.016f);
        Assert.True(scene.IsValid(root));
    }
}
