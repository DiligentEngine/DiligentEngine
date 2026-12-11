using System;
using Diligent.Animation;
using Diligent.Engine.Render;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;
using static Diligent.Engine.Animation.Tests.Near;

namespace Diligent.Engine.Animation.Tests;

/// The runtime control surface on the managers: the verbs a caller drives a player with, which the
/// component data cannot reach because the player is the manager's.
public sealed class AnimationControlTests
{
    private const float Step = 1.0f / 60.0f;

    /// Before the first tick there is no player, and every verb is a quiet no-op.
    [Fact]
    public void ClipVerbsAreNoOpsUntilThePlayerIsBuilt()
    {
        using Scene scene = new Scene();
        _ = scene.AddSystem<MeshComponentManager>();
        SkeletalAnimationComponentManager animators =
            scene.AddSystem<SkeletalAnimationComponentManager>();
        EntityHandle entity = scene.CreateEntity("Rig");
        _ = animators.Add(entity);

        animators.Play(entity);
        animators.Stop(entity);
        animators.Pause(entity);
        animators.Resume(entity);
        animators.SetTime(entity, 1.0f);
        Assert.False(animators.IsPlaying(entity));
        Assert.True(IsNear(animators.Time(entity), 0.0f));

        // And an entity with no animator at all.
        EntityHandle bare = scene.CreateEntity("Bare");
        animators.Play(bare);
        Assert.False(animators.IsPlaying(bare));
    }

    [Fact]
    public void ClipVerbsDriveTheBuiltPlayer()
    {
        using Scene scene = new Scene();
        _ = scene.AddSystem<MeshComponentManager>();
        SkeletalAnimationComponentManager animators =
            scene.AddSystem<SkeletalAnimationComponentManager>();
        EntityHandle entity = scene.CreateEntity("Rig");

        Skeleton skeleton = new Skeleton(2);
        AnimationResourceFixture.BuildChain(skeleton);
        AnimationClip walk = new AnimationClip("walk", 1.0f, false);

        ref SkeletalAnimationComponent animator = ref animators.Add(entity);
        animator.Skeleton.SetDirect(skeleton);
        animator.Clip.SetDirect(walk);
        animator.AutoPlay = false;

        // Built, but AutoPlay is off so nothing plays.
        scene.Update(Step);
        Assert.NotNull(animators.Get(entity).Player);
        Assert.False(animators.IsPlaying(entity));

        animators.Play(entity);
        Assert.True(animators.IsPlaying(entity));
        scene.Update(Step);
        scene.Update(Step);

        // The clock runs.
        Assert.True(animators.Time(entity) > 0.0f);

        // Pause holds the clock; Resume lets it go.
        animators.Pause(entity);
        Assert.False(animators.IsPlaying(entity));
        float held = animators.Time(entity);
        scene.Update(Step);
        Assert.True(IsNear(animators.Time(entity), held));
        animators.Resume(entity);
        Assert.True(animators.IsPlaying(entity));

        // SetTime seeks.
        animators.SetTime(entity, 0.5f);
        Assert.True(IsNear(animators.Time(entity), 0.5f));

        // Stop rewinds and halts.
        animators.Stop(entity);
        Assert.False(animators.IsPlaying(entity));
        Assert.True(IsNear(animators.Time(entity), 0.0f));

        // Play again restarts from the top.
        animators.SetTime(entity, 0.5f);
        animators.Play(entity);
        Assert.True(IsNear(animators.Time(entity), 0.0f));
    }

    /// SetClip by id binds through the manager the scene was resolved with, and the next tick
    /// plays the new clip because AutoPlay is on.
    [Fact]
    public void SetClipRebindsByIdThroughTheResolvedManager()
    {
        using AnimationResourceFixture fixture =
            new AnimationResourceFixture("scratch_engine_animctl_db");
        Guid skeletonId = fixture.CookSkeleton("Skel");
        Guid walkId = fixture.CookClip("Walk", 2.0f);
        Guid runId = fixture.CookClip("Run", 0.5f);

        using Scene scene = new Scene();
        _ = scene.AddSystem<MeshComponentManager>();
        SkeletalAnimationComponentManager animators =
            scene.AddSystem<SkeletalAnimationComponentManager>();
        EntityHandle entity = scene.CreateEntity("Rig");
        ref SkeletalAnimationComponent animator = ref animators.Add(entity);
        animator.Skeleton.SetId(skeletonId);
        animator.Clip.SetId(walkId);

        SceneResolve.ResolveSceneResources(scene, fixture.Manager);

        // The manager is remembered.
        Assert.Same(fixture.Manager, animators.Resources);

        scene.Update(Step);
        AnimationPlayer? player = animators.Get(entity).Player;
        Assert.NotNull(player);
        Assert.True(IsNear(player.CurrentClip!.Duration, 2.0f));

        animators.SetClip(entity, runId);
        Assert.Equal(runId, animators.Get(entity).Clip.Id);
        scene.Update(Step);
        player = animators.Get(entity).Player;
        Assert.NotNull(player!.CurrentClip);

        // The swap played.
        Assert.True(IsNear(player.CurrentClip.Duration, 0.5f));

        // An entity without an animator is a no-op.
        animators.SetClip(scene.CreateEntity("Bare"), walkId);
    }

    /// Without a resolve there is no manager: the identity lands, the direct object is dropped,
    /// and nothing binds until a resolve comes.
    [Fact]
    public void SetClipBeforeAnyResolveSetsTheIdentityOnly()
    {
        using Scene scene = new Scene();
        _ = scene.AddSystem<MeshComponentManager>();
        SkeletalAnimationComponentManager animators =
            scene.AddSystem<SkeletalAnimationComponentManager>();
        EntityHandle entity = scene.CreateEntity("Rig");
        AnimationClip walk = new AnimationClip("walk", 1.0f, false);
        animators.Add(entity).Clip.SetDirect(walk);

        Guid id = Guid.NewGuid();
        animators.SetClip(entity, id);
        Assert.Null(animators.Resources);
        Assert.Equal(id, animators.Get(entity).Clip.Id);

        // The direct override is gone.
        Assert.Null(animators.Get(entity).Clip.Get);
    }

    [Fact]
    public void GraphParametersReachThePlayer()
    {
        using Scene scene = new Scene();
        _ = scene.AddSystem<MeshComponentManager>();
        AnimationGraphComponentManager graphs =
            scene.AddSystem<AnimationGraphComponentManager>();
        EntityHandle entity = scene.CreateEntity("Rig");

        Skeleton skeleton = new Skeleton(2);
        AnimationResourceFixture.BuildChain(skeleton);
        AnimationGraph graph = new AnimationGraph();
        int speed = graph.AddParameter("Speed", AnimationParameterType.Float);
        int stance = graph.AddParameter("Stance", AnimationParameterType.Int);
        int grounded = graph.AddParameter("Grounded", AnimationParameterType.Bool);
        int jump = graph.AddParameter("Jump", AnimationParameterType.Trigger);
        graph.AddLayer(new AnimationLayer("Base"));

        ref AnimationGraphComponent component = ref graphs.Add(entity);
        component.Skeleton.SetDirect(skeleton);
        component.Graph.SetDirect(graph);

        // No player yet: quiet no-ops.
        graphs.SetFloat(entity, "Speed", 3.0f);
        graphs.SetTrigger(entity, "Jump");

        scene.Update(Step);
        AnimationGraphPlayer? player = graphs.Get(entity).Player;
        Assert.NotNull(player);

        // The early set was dropped, not queued.
        Assert.True(IsNear(player.GetFloat(speed), 0.0f));

        graphs.SetFloat(entity, "Speed", 3.0f);
        graphs.SetInt(entity, "Stance", 2);
        graphs.SetBool(entity, "Grounded", true);
        graphs.SetTrigger(entity, "Jump");
        Assert.True(IsNear(player.GetFloat(speed), 3.0f));
        Assert.Equal(2, player.GetInt(stance));
        Assert.True(player.GetBool(grounded));

        // Armed.
        Assert.True(player.GetBool(jump));

        // The update keeps them all: a trigger waits for a transition that tests it, and this
        // graph has none.
        scene.Update(Step);

        // Still armed, nothing has tested it.
        Assert.True(player.GetBool(jump));
        Assert.True(IsNear(player.GetFloat(speed), 3.0f));
        Assert.Equal(2, player.GetInt(stance));
        Assert.True(player.GetBool(grounded));

        // An unknown name is a no-op, as is an entity without a graph.
        graphs.SetFloat(entity, "Missing", 9.0f);
        graphs.SetInt(entity, "Missing", 7);
        Assert.Equal(2, player.GetInt(stance));
        graphs.SetBool(scene.CreateEntity("Bare"), "Grounded", false);
        Assert.True(player.GetBool(grounded));
    }
}
