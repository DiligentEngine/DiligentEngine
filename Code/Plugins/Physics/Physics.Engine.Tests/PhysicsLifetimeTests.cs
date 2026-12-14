using Diligent.Core;
using Diligent.Physics;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Physics.Tests;

/// What a physics component held leaves the world when the component goes, its entity destroyed or
/// the component taken off, rather than staying as an invisible collider until the scene stops.
[Collection("EnginePhysics")]
public sealed class PhysicsLifetimeTests
{
    [Fact]
    public void ADestroyedEntitysBodyAndARemovedComponentsBodyLeaveTheWorld()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle doomed = play.AddBox(5.0f);
        EntityHandle stripped = play.AddBox(8.0f);
        play.Start();
        play.Step(2);
        Assert.NotNull(play.Physics.World);
        Assert.Equal(3, play.Physics.World.BodyCount);

        play.Scene.DestroyEntity(doomed);
        play.Step(2);
        Assert.Equal(2, play.Physics.World.BodyCount);

        play.Bodies.RemoveComponent(stripped);
        play.Step(2);

        // The floor only.
        Assert.Equal(1, play.Physics.World.BodyCount);
    }

    /// The joint's target goes: the joint drops in the same reconcile, before the target's body.
    [Fact]
    public void AJointLetsGoBeforeItsTargetsBodyLeaves()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle left = play.AddBox(0.5f);
        EntityHandle right = play.AddBox(0.5f);
        play.Scene.SetLocalPosition(left, new Float3(4.0f, 0.5f, 0.0f));
        play.Scene.SetLocalPosition(right, new Float3(5.2f, 0.5f, 0.0f));
        {
            ref JointComponent joint = ref play.Joints.Add(right);
            joint.Kind = JointKind.Fixed;
            joint.TargetEntity = new EntityRef(play.Scene.GetEntityId(left));
        }

        play.Start();
        play.Step(10);
        Assert.Equal(3, play.Physics.World!.BodyCount);
        Assert.True(play.Joints.Get(right).Joint.IsValid);

        play.Scene.DestroyEntity(left);
        play.Step(10);
        Assert.Equal(2, play.Physics.World.BodyCount);
        Assert.False(play.Joints.Get(right).Joint.IsValid);
    }

    /// A joint whose own entity's body is taken off has nothing to hold by: it goes with the body
    /// though its target stays, and does not come back.
    [Fact]
    public void AJointWhoseOwnBodyIsTakenOffGoes()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle left = play.AddBox(0.5f);
        EntityHandle right = play.AddBox(0.5f);
        play.Scene.SetLocalPosition(left, new Float3(4.0f, 0.5f, 0.0f));
        play.Scene.SetLocalPosition(right, new Float3(5.2f, 0.5f, 0.0f));
        {
            ref JointComponent joint = ref play.Joints.Add(right);
            joint.Kind = JointKind.Fixed;
            joint.TargetEntity = new EntityRef(play.Scene.GetEntityId(left));
        }

        play.Start();
        play.Step(10);
        Assert.True(play.Joints.Get(right).Joint.IsValid);

        play.Bodies.RemoveComponent(right);
        play.Step(1);
        Assert.False(play.Joints.Get(right).Joint.IsValid);
        Assert.Equal(2, play.Physics.World!.BodyCount);

        play.Step(10);
        Assert.False(play.Joints.Get(right).Joint.IsValid);
        Assert.True(play.Bodies.Get(left).Body.IsValid);
    }

    /// A joint with no named target holds the nearest ANCESTOR's body. Taking that body off drops
    /// the joint before the body leaves, and the next reconcile builds it again against what is
    /// left: here, the world.
    [Fact]
    public void AJointLetsGoOfAnAncestorBodyTakenOffAndHoldsTheWorld()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle holder = play.AddBox(4.0f, MotionKind.Kinematic);
        EntityHandle hanging = play.AddBox(0.0f);
        play.Scene.SetParent(hanging, holder);
        play.Scene.SetLocalPosition(hanging, new Float3(0.0f, -1.5f, 0.0f));
        play.Joints.Add(hanging).Kind = JointKind.Fixed;

        play.Start();
        play.Step(10);
        Assert.Equal(3, play.Physics.World!.BodyCount);
        JointId held = play.Joints.Get(hanging).Joint;
        Assert.True(held.IsValid);
        Assert.True(play.Physics.World.JointHolds(held, play.Bodies.Get(holder).Body));

        BodyId holderBody = play.Bodies.Get(holder).Body;
        play.Bodies.RemoveComponent(holder);
        play.Step(1);
        Assert.Equal(2, play.Physics.World.BodyCount);
        Assert.False(play.Joints.Get(hanging).Joint.IsValid);

        // Built again on the next step, to the world this time.
        play.Step(1);
        JointId rebuilt = play.Joints.Get(hanging).Joint;
        Assert.True(rebuilt.IsValid);
        Assert.False(play.Physics.World.JointHolds(rebuilt, holderBody));
        Assert.True(play.Physics.World.JointHolds(rebuilt, play.Bodies.Get(hanging).Body));

        // It holds the hanging box where it was rather than letting it fall.
        play.Step(60);
        play.Settle();
        Assert.True(PhysicsPlayScene.Near(play.Scene.GetWorldPosition(hanging).Y, 2.5f, 0.05f));
    }

    /// A character goes with its entity; the world steps on.
    [Fact]
    public void ADestroyedEntitysCharacterLeavesTheWorld()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();
        EntityHandle hero = play.Scene.CreateEntity("hero");
        play.Scene.SetLocalPosition(hero, new Float3(-3.0f, 0.9f, 0.0f));
        _ = play.Characters.Add(hero);
        play.Start();
        play.Step(10);

        CharacterId character = play.Characters.Get(hero).Character;
        Assert.True(character.IsValid);
        Assert.NotNull(play.Physics.World);
        Assert.True(PhysicsPlayScene.Near(
            play.Physics.World.CharacterPosition(character).X, -3.0f, 0.05f));

        play.Scene.DestroyEntity(hero);
        play.Step(10);

        // The world answers the origin for a character it does not have.
        Assert.True(PhysicsPlayScene.Near(
            play.Physics.World.CharacterPosition(character).X, 0.0f));
        Assert.Equal(1, play.Physics.World.BodyCount);
    }

    /// What a component removed in the last frame before a stop held goes with that run's world: it
    /// is not dropped in the next play's world, where its id may name another body.
    [Fact]
    public void ABodyReleasedBeforeTheStopIsNotDroppedInTheNextPlay()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        EntityHandle floor = play.AddFloor();
        EntityHandle box = play.AddBox(5.0f);
        play.Start();
        play.Step(2);

        // Released, then stopped before a reconcile took it.
        play.Bodies.RemoveComponent(floor);
        play.Scene.Stop();

        play.Start();
        play.Step(2);
        Assert.Equal(1, play.Physics.World!.BodyCount);
        Assert.True(play.Bodies.Get(box).Body.IsValid);
    }
}
