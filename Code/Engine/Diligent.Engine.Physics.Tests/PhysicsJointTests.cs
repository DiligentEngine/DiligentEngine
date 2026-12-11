using Diligent.Core;
using Diligent.Physics;
using Diligent.Scenes;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Engine.Physics.Tests;

/// Joints: how the other end resolves, and what a motor does.
[Collection("EnginePhysics")]
public sealed class PhysicsJointTests
{
    [Fact]
    public void AMotorisedHingeSpinsADoorAgainstTheWorld()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();

        EntityHandle door = play.Scene.CreateEntity("door");
        play.Scene.SetLocalPosition(door, new Float3(0.0f, 2.0f, 0.0f));
        {
            play.Bodies.Add(door).HalfExtents = new Float3(1.0f, 1.0f, 0.05f);

            ref JointComponent joint = ref play.Joints.Add(door);

            // No ancestor body, so it anchors to the WORLD.
            joint.Kind = JointKind.Hinge;
            joint.LocalAxis = new Float3(0.0f, 1.0f, 0.0f);
            joint.MotorEnabled = true;
            joint.MotorTargetVelocity = 3.0f;
        }

        play.Start();
        play.Step(120);
        play.Settle();

        // Held at its pivot, and meaningfully turned by the motor.
        Assert.True(Near(play.Scene.GetWorldPosition(door).Y, 2.0f, 0.02f));
        Assert.True(Uprightness(play.Scene.GetLocalTransform(door).Rotation) < 0.99f);
    }

    /// The SETUP TRAP: enabling a motor without a target velocity holds the hinge at a standstill,
    /// which reads as "the joint does nothing" when it is in fact a motor actively holding still.
    /// The working recipe needs a NON ZERO target velocity.
    [Fact]
    public void AMotorWithNoTargetVelocityHoldsStill()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();

        EntityHandle door = play.Scene.CreateEntity("door");
        play.Scene.SetLocalPosition(door, new Float3(0.0f, 2.0f, 0.0f));

        play.Bodies.Add(door).HalfExtents = new Float3(1.0f, 1.0f, 0.05f);

        ref JointComponent joint = ref play.Joints.Add(door);
        joint.Kind = JointKind.Hinge;

        // Enabled, but the target velocity stays at its default of nought.
        joint.MotorEnabled = true;

        play.Start();
        play.Step(120);
        play.Settle();

        // Still essentially upright.
        Assert.True(Uprightness(play.Scene.GetLocalTransform(door).Rotation) > 0.999f);

        // Give it a target and it spins. The motor fields are live, so no rebuild is needed.
        play.Joints.Edit(door).MotorTargetVelocity = 3.0f;
        play.Step(120);
        play.Settle();

        Assert.True(Uprightness(play.Scene.GetLocalTransform(door).Rotation) < 0.99f);
    }

    /// An unnamed target resolves to the nearest ANCESTOR body, and a named one binds explicitly.
    [Fact]
    public void UnnamedTargetsUseTheAncestorAndNamedOnesBindExplicitly()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        _ = play.AddFloor();

        // A static anchor above, with a bob hanging from it on a rope.
        EntityHandle anchor = play.Scene.CreateEntity("anchor");
        play.Scene.SetLocalPosition(anchor, new Float3(0.0f, 6.0f, 0.0f));
        {
            ref RigidBodyComponent body = ref play.Bodies.Add(anchor);
            body.Motion = MotionKind.Static;
            body.Layer = PhysicsLayer.Static;
            body.HalfExtents = new Float3(0.2f, 0.2f, 0.2f);
        }

        EntityHandle bob = play.Scene.CreateEntity("bob");
        play.Scene.SetParent(bob, anchor);
        play.Scene.SetLocalPosition(bob, new Float3(0.0f, -1.0f, 0.0f));
        {
            ref RigidBodyComponent body = ref play.Bodies.Add(bob);
            body.Shape = ShapeKind.Sphere;
            body.Radius = 0.25f;

            ref JointComponent joint = ref play.Joints.Add(bob);

            // Unnamed, so it finds the ancestor.
            joint.Kind = JointKind.Distance;
            joint.MaxDistance = 2.0f;
            joint.MinDistance = 0.0f;
        }

        // And an explicitly named pair, welded side by side on the floor.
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
        play.Step(300);
        play.Settle();

        // The bob hangs on its rope rather than reaching the floor.
        Assert.True(Near(play.Scene.GetWorldPosition(bob).Y, 4.0f, 0.05f));

        // The welded pair stays welded: push one and the other follows. It may ROTATE as one rigid
        // unit from an off centre push, so the invariant is the distance between their centres
        // rather than any per axis offset.
        play.Physics.World!.AddImpulse(play.Bodies.Get(left).Body,
            new Float3(0.0f, 0.0f, 4000.0f));
        play.Step(60);
        play.Settle();

        Float3 a = play.Scene.GetWorldPosition(left);
        Float3 b = play.Scene.GetWorldPosition(right);
        Assert.True(Near(Length(b - a), 1.2f, 0.03f));
    }

    /// A slalom flag: a panel on an upright hinge to the world, a child of its gate, turned to face
    /// back up the course, pushed back toward rest every frame. Run as frames run (a step, the
    /// interpolated pose written, the transforms updated), the scale decomposed from its world
    /// matrix wavered between 1.0 and 0.9999999, which read as a rescale: its body was rebuilt and
    /// its hinge made again at the sagged pose, and the flag slid down its pole and through the
    /// ground.
    [Fact]
    public void AFlagHingedToTheWorldHoldsItsHeightAsFramesRun()
    {
        using PhysicsPlayScene play = new PhysicsPlayScene();
        EntityHandle gate = play.Scene.CreateEntity("gate");
        play.Scene.SetLocalPosition(gate, new Float3(10.0f, 3.0f, -4.0f));
        EntityHandle flag = play.Scene.CreateEntity("flag");
        play.Scene.SetParent(flag, gate);

        // Half a turn about up.
        play.Scene.SetLocalTransform(flag, new Transform(new Float3(-4.33f, 1.55f, 0.0f),
            new Quaternion(0.0f, 1.0f, 0.0f, 0.0f), new Float3(1.0f, 1.0f, 1.0f)));
        {
            ref RigidBodyComponent body = ref play.Bodies.Add(flag);
            body.HalfExtents = new Float3(0.275f, 0.225f, 0.01f);
            body.Mass = 0.3f;
            body.LinearDamping = 0.6f;
            body.AngularDamping = 3.0f;
            ref JointComponent joint = ref play.Joints.Add(flag);

            // No ancestor body: the world.
            joint.Kind = JointKind.Hinge;
            joint.LocalAnchor = new Float3(-0.3f, 0.0f, 0.0f);
            joint.LocalAxis = new Float3(0.0f, 1.0f, 0.0f);
            joint.LimitMin = -1.3f;
            joint.LimitMax = 1.3f;
        }

        play.Start();
        float startY = play.Scene.GetWorldPosition(flag).Y;
        for (int frame = 0; frame < 600; frame++)
        {
            // The gate's spring back to rest: a small push across the panel every frame.
            play.Physics.World!.AddImpulse(play.Bodies.Get(flag).Body,
                new Float3(0.0f, 0.0f, ((frame % 2) == 0) ? 0.002f : -0.002f));
            play.Step();
            play.Settle(0.5f);
        }

        play.Settle();
        float endY = play.Scene.GetWorldPosition(flag).Y;
        Assert.True(Near(endY, startY, Abs(startY) * 0.01f), $"held at {startY}, now {endY}");
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        PhysicsPlayScene.Near(a, b, epsilon);

    /// How far from upright a rotation is, which is what says a hinge actually turned.
    private static float Uprightness(Quaternion rotation) => Abs(rotation.W);
}
