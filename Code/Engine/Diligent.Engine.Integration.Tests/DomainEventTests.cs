using System;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Engine.Animation;
using Diligent.Engine.Physics;
using Diligent.Physics;
using Diligent.Scenes;
using Xunit;


namespace Diligent.Engine.Integration.Tests;

/// Counts the one-shots that ended, with the clip each named.
public sealed class FinishWatcher : EntityBehavior
{
    public int Finished;

    public Guid Clip;

    public override void OnConfigure() =>
        Messages.Subscribe(AnimationEntityEvents.Finished, payload =>
        {
            Finished++;
            Clip = payload.AsAsset();
        });
}

/// Counts a clip's authored events, with the last name heard.
public sealed class EventListener : EntityBehavior
{
    public int Heard;

    public string Last = string.Empty;

    public override void OnConfigure() =>
        Messages.Subscribe(AnimationEntityEvents.ClipEvent, payload =>
        {
            Heard++;
            Last = payload.AsText();
        });
}

/// Records the OTHER entity's name only when the speed is non negative and the normal is unit-ish,
/// which is what proves all four arguments crossed the boundary intact.
public sealed class Bumper : EntityBehavior
{
    public string Hit = string.Empty;

    public override void OnConfigure() =>
        Messages.SubscribeArgs(PhysicsEntityEvents.ContactBegin, args =>
        {
            Float3 normal = args[2].AsFloat3();
            float length = (normal.X * normal.X) + (normal.Y * normal.Y)
                + (normal.Z * normal.Z);
            if ((args[3].AsFloat() >= 0.0f) && (length > 0.5f))
            {
                Hit = Scene?.GetEntityName(args[0].AsEntity()) ?? string.Empty;
            }
        });
}

/// Records what entered the volume.
public sealed class Sensor : EntityBehavior
{
    public string Sensed = string.Empty;

    public override void OnConfigure() =>
        Messages.Subscribe(PhysicsEntityEvents.TriggerEnter, payload =>
            Sensed = Scene?.GetEntityName(payload.AsEntity()) ?? string.Empty);
}

/// A real animation's one-shot ending and a clip's authored event reaching the entity's
/// behaviours, posted to the scene with nothing between the two.
public sealed class AnimationEventTests
{
    [Fact]
    public void AOneShotThatEndsCallsTheEntitysBehavioursOnAnimationFinished()
    {
        using DomainEventWorld world = new DomainEventWorld(true);
        Skeleton skeleton = OneBoneSkeleton();
        AnimationClip stand = new AnimationClip("Stand", 1.0f, true);
        AnimationClip hop = new AnimationClip("Hop", 0.25f, true);

        EntityHandle pet = world.Scene.CreateEntity("pet");
        SkeletalAnimationComponentManager animators =
            world.Scene.GetSystem<SkeletalAnimationComponentManager>()!;
        {
            ref SkeletalAnimationComponent animator = ref animators.Add(pet);
            animator.Skeleton.SetDirect(skeleton);
            animator.Clip.SetDirect(stand);
        }

        BehaviorClass watcher = world.Class<FinishWatcher>("Watcher");
        world.Attach(pet, watcher);

        // The animator's player is built.
        world.Play(3);
        Guid hopId = new Guid(0x51, 0, 0, 0, 0, 0, 0, 0, 0, 0, 8);

        // What a game's PlayOneShot asks for, with a clip made in code.
        {
            ref SkeletalAnimationComponent animator = ref animators.Edit(pet);
            animator.OneShot.Clip.SetDirect(hop);
            animator.OneShot.Clip.SetId(hopId);
            animator.OneShot.Settings = new OneShotSettings(1.0f, 0.0f, 0.0f, 0);
            animator.OneShot.Pending = true;
        }

        world.Step(5);
        Assert.True(world.Instance<FinishWatcher>(pet).Finished == 0, "still playing");

        // A quarter second has passed: it ended, and a later tick delivered it, once.
        world.Step(20);
        FinishWatcher heard = world.Instance<FinishWatcher>(pet);
        Assert.True(heard.Finished == 1, $"heard {heard.Finished} times");
        Assert.Equal(hopId, heard.Clip);
        Assert.False(world.BehaviorOf(pet).Faulted);
    }

    [Fact]
    public void AClipsEventCallsTheEntitysBehavioursOnAnimationEvent()
    {
        using DomainEventWorld world = new DomainEventWorld(true);
        Skeleton skeleton = OneBoneSkeleton();
        AnimationClip walk = new AnimationClip("Walk", 1.0f, true);
        walk.AddEvent(0.1f, "Footstep");

        EntityHandle pet = world.Scene.CreateEntity("pet");
        {
            ref SkeletalAnimationComponent animator = ref world.Scene
                .GetSystem<SkeletalAnimationComponentManager>()!.Add(pet);
            animator.Skeleton.SetDirect(skeleton);
            animator.Clip.SetDirect(walk);
        }

        BehaviorClass listener = world.Class<EventListener>("Listener");
        world.Attach(pet, listener);

        // Past 0.1 s, and the next tick delivered it.
        world.Play(20);
        EventListener heard = world.Instance<EventListener>(pet);
        Assert.True(heard.Heard == 1, $"heard {heard.Heard} times");
        Assert.True(heard.Last == "Footstep", $"heard '{heard.Last}'");
        Assert.False(world.BehaviorOf(pet).Faulted);
    }

    private static Skeleton OneBoneSkeleton()
    {
        Skeleton skeleton = new Skeleton(1);
        skeleton.Bones[0].Index = 0;
        skeleton.Bones[0].ParentIndex = -1;
        skeleton.FindRootBones();
        skeleton.BuildChildIndices();
        return skeleton;
    }
}

/// A real Jolt collision and trigger reaching behaviours: physics posts them to the scene, with
/// nothing between it and the behaviour system.
public sealed class ContactEventTests
{
    [Fact]
    public void AJoltCollisionDispatchesOnContactBeginWithAllFourArguments()
    {
        using DomainEventWorld world = new DomainEventWorld(false);
        _ = world.AddBody("floor", new Float3(0, -0.5f, 0), MotionKind.Static,
            new Float3(50, 0.5f, 50));
        EntityHandle crate = world.AddBody("crate", new Float3(0, 1.4f, 0), MotionKind.Dynamic,
            new Float3(0.5f, 0.5f, 0.5f));

        BehaviorClass bumper = world.Class<Bumper>("Bumper");
        world.Attach(crate, bumper);
        world.Play(180);
        Bumper hit = world.Instance<Bumper>(crate);
        Assert.True(hit.Hit == "floor", $"got '{hit.Hit}'");
        Assert.False(world.BehaviorOf(crate).Faulted);
    }

    [Fact]
    public void AJoltTriggerDispatchesOnTriggerEnterWithTheOther()
    {
        using DomainEventWorld world = new DomainEventWorld(false);
        _ = world.AddBody("floor", new Float3(0, -0.5f, 0), MotionKind.Static,
            new Float3(50, 0.5f, 50));

        // A kinematic sensor volume with a behaviour; a crate falls through it.
        EntityHandle volume = world.AddBody("volume", new Float3(0, 2.0f, 0),
            MotionKind.Kinematic, new Float3(1, 1, 1), true);
        _ = world.AddBody("faller", new Float3(0, 4.5f, 0), MotionKind.Dynamic,
            new Float3(0.25f, 0.25f, 0.25f));

        BehaviorClass sensor = world.Class<Sensor>("Sensor");
        world.Attach(volume, sensor);
        world.Play(180);
        Sensor sensed = world.Instance<Sensor>(volume);
        Assert.True(sensed.Sensed == "faller", $"got '{sensed.Sensed}'");
        Assert.False(world.BehaviorOf(volume).Faulted);
    }
}
