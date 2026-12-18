using System;
using System.Collections.Generic;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Scenes;
using Xunit;
using static Diligent.Engine.Animation.Tests.Near;

namespace Diligent.Engine.Animation.Tests;

/// One-shots and crossfades on the animated entities: a one-shot asked for on an animator starts
/// over its clip, plays and ends, and its end is posted to its scene as an entity event with the
/// clip; the manager says it plays and stops it; a clip changed with a fade time eases in; a
/// graph's entity takes a one-shot too. (The handler side, onAnimationFinished, is the behavior
/// system's, a sink on the scene.)
public sealed class OneShotTests
{
    [Fact]
    public void AOneShotAskedOfAnAnimatorPlaysOverItsClipEndsAndItsListenersHearIt()
    {
        using Stage stage = new Stage();
        AnimationClip stand = new AnimationClip("Stand", 1.0f, true);
        Hold(stand, 0.0f);
        AnimationClip hop = new AnimationClip("Hop", 0.5f, true);
        Hold(hop, 1.0f);
        stage.Animator(stand);

        // The player is built and the clip plays.
        stage.Run(0.05f);

        Guid hopId = new Guid(0x51, 0, 0, 0, 0, 0, 0, 0, 0, 0, 7);

        // What the facade's PlayOneShot asks for, with a clip made in code.
        ref SkeletalAnimationComponent animator = ref stage.Animators.Edit(stage.Hero);
        animator.OneShot.Clip.SetDirect(hop);
        animator.OneShot.Clip.SetId(hopId);
        animator.OneShot.Settings = new OneShotSettings(1.0f, 0.1f, 0.1f, 0);
        animator.OneShot.Pending = true;

        // Asked for counts as playing.
        Assert.True(stage.Animators.IsPlayingOneShot(stage.Hero));

        AnimationSubsystem subsystem = new AnimationSubsystem();
        Listener listener = new Listener();
        stage.Level.AddEntityEventSink(listener);
        subsystem.OnSystemsReady(stage.Level);

        stage.Run(0.25f);

        // In full over the clip.
        Assert.True(IsNear(stage.Height(), 1.0f));
        Assert.True(stage.Animators.IsPlayingOneShot(stage.Hero));
        subsystem.Update(0.0f);
        Assert.Empty(listener.Ended);

        stage.Run(0.35f);
        Assert.False(stage.Animators.IsPlayingOneShot(stage.Hero));

        // The clip's own pose again.
        Assert.True(IsNear(stage.Height(), 0.0f));
        subsystem.Update(0.0f);
        Assert.Single(listener.Ended);
        Assert.Same(stage.Level, listener.Ended[0].Scene);
        Assert.Equal(stage.Hero, listener.Ended[0].Entity);
        Assert.Equal(hopId, listener.Ended[0].Clip);
        subsystem.Update(0.0f);

        // Told once.
        Assert.Single(listener.Ended);

        // Stopped, it blends out and is reported too.
        stage.Animators.Edit(stage.Hero).OneShot.Settings =
            new OneShotSettings(1.0f, 0.0f, 0.0f, -1);
        stage.Animators.Edit(stage.Hero).OneShot.Pending = true;
        stage.Run(0.1f);
        Assert.True(stage.Animators.IsPlayingOneShot(stage.Hero));
        stage.Animators.StopOneShot(stage.Hero, 0.05f);
        stage.Run(0.1f);
        Assert.False(stage.Animators.IsPlayingOneShot(stage.Hero));
        subsystem.Update(0.0f);
        Assert.Equal(2, listener.Ended.Count);
        stage.Level.RemoveEntityEventSink(listener);
        subsystem.OnDestroying(stage.Level);
    }

    [Fact]
    public void AClipChangedWithAFadeTimeEasesIntoTheNewClip()
    {
        using Stage stage = new Stage();
        AnimationClip high = new AnimationClip("High", 1.0f, true);
        Hold(high, 1.0f);
        AnimationClip low = new AnimationClip("Low", 1.0f, true);
        Hold(low, 0.0f);
        AnimationClip highAgain = new AnimationClip("High again", 1.0f, true);
        Hold(highAgain, 1.0f);
        stage.Animator(high);
        stage.Run(0.1f);
        Assert.True(IsNear(stage.Height(), 1.0f));

        // What SetClip(entity, clip, 0.5) asks for, with a clip made in code.
        stage.Animators.Edit(stage.Hero).ClipFade = 0.5f;
        stage.Animators.Edit(stage.Hero).Clip.SetDirect(low);
        stage.Run(0.25f);

        // Halfway through the fade.
        Assert.True(IsNear(stage.Height(), 0.5f, 0.06f));
        stage.Run(0.35f);
        Assert.True(IsNear(stage.Height(), 0.0f));

        // Spent on that change.
        Assert.Equal(0.0f, stage.Animators.Get(stage.Hero).ClipFade);

        // No fade asked: at once.
        stage.Animators.Edit(stage.Hero).Clip.SetDirect(highAgain);
        stage.Run(0.02f);
        Assert.True(IsNear(stage.Height(), 1.0f));
    }

    [Fact]
    public void AGraphsEntityTakesAOneShotOverItsGraph()
    {
        using Stage stage = new Stage();

        // No layers: its pose is the bind pose.
        AnimationGraph graph = new AnimationGraph();
        AnimationClip wave = new AnimationClip("Wave", 0.3f, false);
        Hold(wave, 1.0f);
        ref AnimationGraphComponent animator = ref stage.Graphs.Add(stage.Hero);
        animator.Skeleton.SetDirect(stage.Skeleton);
        animator.Graph.SetDirect(graph);
        stage.Run(0.02f);
        Assert.NotNull(stage.Graphs.Get(stage.Hero).Player);

        stage.Graphs.Edit(stage.Hero).OneShot.Clip.SetDirect(wave);
        stage.Graphs.Edit(stage.Hero).OneShot.Settings =
            new OneShotSettings(1.0f, 0.0f, 0.0f, 0);
        stage.Graphs.Edit(stage.Hero).OneShot.Pending = true;
        stage.Run(0.1f);
        Assert.True(stage.Graphs.IsPlayingOneShot(stage.Hero));
        Assert.True(IsNear(
            stage.Graphs.Get(stage.Hero).Player!.GetLocalPoses()[0].Position.Y, 1.0f));
        stage.Run(0.3f);
        Assert.False(stage.Graphs.IsPlayingOneShot(stage.Hero));
        Assert.True(IsNear(
            stage.Graphs.Get(stage.Hero).Player!.GetLocalPoses()[0].Position.Y, 0.0f));
        List<OneShotEnded> ended = [];
        stage.Graphs.DrainEnded(ended);
        Assert.Single(ended);
        Assert.Equal(stage.Hero, ended[0].Entity);
    }

    /// A request with no clip id, or before the scene was resolved against a resource manager,
    /// asks for nothing.
    [Fact]
    public void ARequestWithNothingToBindAsksForNothing()
    {
        using Stage stage = new Stage();
        AnimationClip stand = new AnimationClip("Stand", 1.0f, true);
        stage.Animator(stand);
        stage.Animators.PlayOneShot(stage.Hero, Guid.Empty, new OneShotSettings());
        Assert.False(stage.Animators.IsPlayingOneShot(stage.Hero));
        stage.Animators.PlayOneShot(stage.Hero, new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0),
            new OneShotSettings());

        // No resource manager yet.
        Assert.False(stage.Animators.IsPlayingOneShot(stage.Hero));

        // Stopping what never played, and asking of an entity with no animator, are quiet.
        stage.Animators.StopOneShot(stage.Hero, 0.2f);
        Assert.False(
            stage.Animators.IsPlayingOneShot(stage.Level.CreateEntity("Bare")));
    }

    /// The player fired its events into a handler nobody set: an authored footstep or hit marker
    /// reached nothing, and handlers never heard onAnimationEvent.
    [Fact]
    public void AClipsEventsReachTheAnimationSubsystemsListeners()
    {
        using Stage stage = new Stage();
        AnimationClip walk = new AnimationClip("Walk", 1.0f, true);
        Hold(walk, 0.0f);
        walk.AddEvent(0.25f, "StepLeft");
        walk.AddEvent(0.75f, "StepRight");
        stage.Animator(walk);

        AnimationSubsystem subsystem = new AnimationSubsystem();
        Listener listener = new Listener();
        stage.Level.AddEntityEventSink(listener);
        subsystem.OnSystemsReady(stage.Level);

        stage.Run(0.5f);
        subsystem.Update(0.0f);
        Assert.Single(listener.Events);
        Assert.Equal("StepLeft", listener.Events[0]);

        // Past 0.75 and round the loop to 1.1 (0.1 into the next pass).
        stage.Run(0.6f);
        subsystem.Update(0.0f);
        Assert.Equal(2, listener.Events.Count);
        Assert.Equal("StepRight", listener.Events[1]);
        subsystem.Update(0.0f);

        // Told once.
        Assert.Equal(2, listener.Events.Count);

        stage.Level.RemoveEntityEventSink(listener);
        subsystem.OnDestroying(stage.Level);
    }

    /// A one-shot's clip events reach the listeners as the animator's own do: an attack played
    /// over the idle drives its hit.
    [Fact]
    public void AOneShotsClipEventsReachTheListeners()
    {
        using Stage stage = new Stage();
        AnimationClip stand = new AnimationClip("Stand", 1.0f, true);
        Hold(stand, 0.0f);
        AnimationClip slash = new AnimationClip("Slash", 0.5f, false);
        Hold(slash, 1.0f);
        slash.AddEvent(0.25f, "Hit");
        stage.Animator(stand);

        AnimationSubsystem subsystem = new AnimationSubsystem();
        Listener listener = new Listener();
        stage.Level.AddEntityEventSink(listener);
        subsystem.OnSystemsReady(stage.Level);
        stage.Run(0.05f);

        ref SkeletalAnimationComponent animator = ref stage.Animators.Edit(stage.Hero);
        animator.OneShot.Clip.SetDirect(slash);
        animator.OneShot.Settings = new OneShotSettings(1.0f, 0.1f, 0.1f, 0);
        animator.OneShot.Pending = true;

        stage.Run(0.4f);
        subsystem.Update(0.0f);
        Assert.Equal(["Hit"], listener.Events);

        stage.Level.RemoveEntityEventSink(listener);
        subsystem.OnDestroying(stage.Level);
    }

    /// The names games' handlers are written against (onAnimationFinished, onAnimationEvent): a
    /// rename here is a break in every game.
    [Fact]
    public void TheAnimationEventNamesAreTheOnesHandlersAreWrittenAgainst()
    {
        Assert.Equal("animationFinished", AnimationEntityEvents.Finished);
        Assert.Equal("animationEvent", AnimationEntityEvents.ClipEvent);
    }

    /// A clip that holds the one bone at height `y` for its whole duration.
    private static void Hold(AnimationClip clip, float y)
    {
        clip.GetOrCreatePositionTrack(0).AddKeyframe(0.0f, new Float3(0, y, 0));
        clip.GetOrCreatePositionTrack(0).AddKeyframe(clip.Duration, new Float3(0, y, 0));
    }

    /// An ended one-shot as its entity event told it.
    private struct EndedEvent
    {
        public Scene Scene;
        public EntityHandle Entity;
        public Guid Clip;
    }

    /// A sink on the scene, keeping the animation's entity events.
    private sealed class Listener : IEntityEventSink
    {
        public List<EndedEvent> Ended { get; } = [];

        /// The clip events heard, by name.
        public List<string> Events { get; } = [];

        public void OnEntityEvent(Scene scene, EntityEvent entityEvent)
        {
            Assert.True(entityEvent.Target.IsAssigned);
            if (entityEvent.Name == AnimationEntityEvents.Finished)
            {
                Ended.Add(new EndedEvent
                {
                    Scene = scene,
                    Entity = entityEvent.Target,
                    Clip = entityEvent.Args[0].Guid,
                });
            }
            else if (entityEvent.Name == AnimationEntityEvents.ClipEvent)
            {
                Events.Add(entityEvent.Args[0].String);
            }
        }
    }

    private sealed class Stage : IDisposable
    {
        public Stage()
        {
            Skeleton.Bones[0].Index = 0;
            Skeleton.Bones[0].ParentIndex = -1;
            Skeleton.FindRootBones();
            Skeleton.BuildChildIndices();
            Skeleton.ComputeInverseBindPoses();
            _ = Level.AddSystem<MeshComponentManager>();
            AnimationScene.AddAnimationSceneManagers(Level);
            Hero = Level.CreateEntity("Hero");
        }

        public Scene Level { get; } = new Scene("oneshots");

        public Skeleton Skeleton { get; } = new Skeleton(1);

        public EntityHandle Hero { get; }

        public SkeletalAnimationComponentManager Animators =>
            Level.GetSystem<SkeletalAnimationComponentManager>()!;

        public AnimationGraphComponentManager Graphs =>
            Level.GetSystem<AnimationGraphComponentManager>()!;

        public void Animator(AnimationClip clip)
        {
            ref SkeletalAnimationComponent animator = ref Animators.Add(Hero);
            animator.Skeleton.SetDirect(Skeleton);
            animator.Clip.SetDirect(clip);
        }

        public void Run(float seconds)
        {
            for (float t = 0.0f; t < (seconds - 1.0e-4f); t += 0.01f)
            {
                Level.Update(0.01f);
            }
        }

        /// The hero's first bone, as shown: the Beef read it through a component pointer.
        public float Height()
        {
            AnimationPlayer player = Animators.Get(Hero).Player!;

            // Evaluates.
            _ = player.GetSkinningMatrices();
            return player.GetFinalPoses()[0].Position.Y;
        }

        public void Dispose() => Level.Dispose();
    }
}
