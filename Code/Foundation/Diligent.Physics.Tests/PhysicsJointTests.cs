using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;

using static Diligent.Core.Math;
using static Diligent.Physics.Tests.PhysicsFixture;

namespace Diligent.Physics.Tests;

/// The joints: what they hold, what they drive, and what they let go of.
[Collection("Physics")]
public sealed class PhysicsJointTests
{
    /// A joint to the world holds a body up, and DESTROYING it wakes the body so gravity takes it
    /// again: removing the constraint alone would leave it asleep and hanging.
    [Fact]
    public void AFixedJointToTheWorldHoldsABodyUpAndReleasesIt()
    {
        using PhysicsWorld world = new PhysicsWorld();
        BodyId body = world.CreateBody(BoxAt(3.0f));

        JointDesc desc = new JointDesc { Kind = JointKind.Fixed, BodyA = body };
        JointId joint = world.CreateJoint(desc);
        Assert.True(joint.IsValid);

        Simulate(world, 120);
        world.GetBodyTransform(body, out Float3 held, out _);
        Assert.True(Near(held.Y, 3.0f, 0.01f), $"at {held.Y}");

        world.DestroyJoint(joint);
        Simulate(world, 60);
        world.GetBodyTransform(body, out Float3 fallen, out _);
        Assert.True(fallen.Y < 2.0f, $"at {fallen.Y}");
    }

    /// A hinge's motor spins its body about the axis while the anchor holds it in place, and the
    /// motor can be re-aimed live.
    [Fact]
    public void AMotorisedHingeSpinsItsBody()
    {
        using PhysicsWorld world = new PhysicsWorld();
        world.SetGravity(new Float3(0, 0, 0));

        BodyDesc blade = BoxAt(2.0f);

        // The Beef read the shape out, changed it and wrote it back, because indexing a List of
        // structs gives a copy. C# has the same trap and the same two spellings; this one writes
        // through the list's own storage.
        CollectionsMarshal.AsSpan(blade.Shapes)[0].HalfExtents = new Float3(1.5f, 0.1f, 0.1f);
        BodyId body = world.CreateBody(blade);

        JointDesc desc = new JointDesc
        {
            Kind = JointKind.Hinge,
            BodyA = body,
            Anchor = new Float3(0.0f, 2.0f, 0.0f),
            Axis = new Float3(0.0f, 1.0f, 0.0f),
            MotorEnabled = true,
            MotorTargetVelocity = 2.0f,
            MotorLimit = 1.0e6f,
        };
        JointId joint = world.CreateJoint(desc);
        Assert.True(joint.IsValid);

        Simulate(world, 120);

        world.GetBodyTransform(body, out Float3 position, out Quaternion rotation);
        Assert.True(Near(position.Y, 2.0f, 0.01f), "the anchor held it in place");

        // Away from the identity rotation, which is what having spun at all looks like.
        Assert.True(Abs(rotation.W) < 0.99f, $"w {rotation.W}");

        // Re-aiming it live must reach the constraint even if the body had settled.
        world.SetJointMotor(joint, true, -2.0f);
        Simulate(world, 10);
        world.GetBodyTransform(body, out Float3 after, out _);
        Assert.True(Near(after.Y, 2.0f, 0.02f), $"at {after.Y}");
    }

    /// A distance joint to a world anchor is a rope: the body hangs at the maximum distance below
    /// it rather than falling on.
    [Fact]
    public void ADistanceJointToAWorldAnchorHangsLikeARope()
    {
        using PhysicsWorld world = new PhysicsWorld();

        BodyDesc bob = new BodyDesc { Position = new Float3(0.0f, 3.0f, 0.0f) };
        bob.Shapes.Add(new ShapeDesc { Kind = ShapeKind.Sphere, Radius = 0.25f });
        BodyId body = world.CreateBody(bob);

        JointDesc desc = new JointDesc
        {
            Kind = JointKind.Distance,
            BodyA = body,
            Anchor = new Float3(0.0f, 5.0f, 0.0f),
            MinDistance = 0.0f,
            MaxDistance = 2.0f,
        };
        Assert.True(world.CreateJoint(desc).IsValid);

        Simulate(world, 300);
        world.GetBodyTransform(body, out Float3 position, out _);

        // Two below the anchor, and there is no floor for it to reach anyway.
        Assert.True(Near(position.Y, 3.0f, 0.09f), $"at {position.Y}");
    }

    /// Driving a motor after one of its bodies is gone is SAFE.
    ///
    /// The wake goes by the slot's body ids through the interface, which refuses a dead one, rather
    /// than through the constraint's own body pointers, which dangle the moment a connected body is
    /// destroyed before the joint. The subsystem calls this every fixed step, so a destroyed body
    /// would be read every step until the joint went too.
    [Fact]
    public void DrivingAMotorAfterABodyIsDestroyedIsSafe()
    {
        using PhysicsWorld world = new PhysicsWorld();
        world.SetGravity(new Float3(0, 0, 0));

        BodyId anchor = world.CreateBody(BoxAt(0.0f, MotionKind.Static));
        BodyId arm = world.CreateBody(BoxAt(2.0f));

        JointDesc desc = new JointDesc
        {
            Kind = JointKind.Hinge,
            BodyA = arm,
            BodyB = anchor,
            Anchor = new Float3(0.0f, 1.0f, 0.0f),
            Axis = new Float3(0.0f, 0.0f, 1.0f),
            MotorEnabled = true,
            MotorTargetVelocity = 1.0f,
            MotorLimit = 1.0e6f,
        };
        JointId joint = world.CreateJoint(desc);
        Assert.True(joint.IsValid);

        Simulate(world, 10);

        // The joint OUTLIVES one of its bodies, which is the reconcile order that found this.
        world.DestroyBody(arm);

        world.SetJointMotor(joint, true, 2.0f);
        Simulate(world, 10);
        world.SetJointMotor(joint, true, -2.0f);
        Simulate(world, 10);

        world.DestroyJoint(joint);
        Simulate(world, 5);
    }

    /// A joint says which bodies it holds, at either end, and holds none once it is gone.
    [Fact]
    public void AJointSaysWhichBodiesItHolds()
    {
        using PhysicsWorld world = new PhysicsWorld();
        BodyId anchor = world.CreateBody(BoxAt(0.0f, MotionKind.Static));
        BodyId arm = world.CreateBody(BoxAt(2.0f));
        BodyId bystander = world.CreateBody(BoxAt(5.0f));

        JointDesc desc = new JointDesc
        {
            Kind = JointKind.Fixed,
            BodyA = arm,
            BodyB = anchor,
        };
        JointId joint = world.CreateJoint(desc);
        Assert.True(joint.IsValid);

        Assert.True(world.JointHolds(joint, arm));
        Assert.True(world.JointHolds(joint, anchor));
        Assert.False(world.JointHolds(joint, bystander));
        Assert.False(world.JointHolds(joint, new BodyId()));
        Assert.False(world.JointHolds(JointId.Invalid, arm));

        world.DestroyJoint(joint);
        Assert.False(world.JointHolds(joint, arm));
    }

    /// A slider LOCKS everything but its own axis, and its limits stop the travel along it.
    [Fact]
    public void ASliderConstrainsTravelToItsAxisAndLimits()
    {
        using PhysicsWorld world = new PhysicsWorld();
        world.SetGravity(new Float3(0, 0, 0));

        BodyId body = world.CreateBody(BoxAt(1.0f));

        JointDesc desc = new JointDesc
        {
            Kind = JointKind.Slider,
            BodyA = body,
            Axis = new Float3(1.0f, 0.0f, 0.0f),
            LimitMin = -1.5f,
            LimitMax = 1.5f,
        };
        Assert.True(world.CreateJoint(desc).IsValid);

        // Shoved in every axis at once, so only the constraint can be what keeps it in line.
        world.AddImpulse(body, new Float3(4000.0f, 3000.0f, 3000.0f));
        Simulate(world, 180);

        world.GetBodyTransform(body, out Float3 position, out _);
        Assert.True(position.X <= 1.55f, $"clamped by the limit, at {position.X}");
        Assert.True(Near(position.Y, 1.0f, 0.01f), "off axis, locked");
        Assert.True(Near(position.Z, 0.0f, 0.01f));
    }

    /// A destroyed joint's id stays stale when its slot is reused: a kept copy reaches neither the
    /// joint that took the slot nor, by a second destroy or a motor write, tears that one down.
    [Fact]
    public void ADestroyedJointsIdStaysStaleWhenItsSlotIsReused()
    {
        using PhysicsWorld world = new PhysicsWorld();
        BodyId a = world.CreateBody(BoxAt(3.0f));
        BodyId b = world.CreateBody(BoxAt(5.0f));

        JointDesc pair = new JointDesc { Kind = JointKind.Fixed, BodyA = a };
        JointId first = world.CreateJoint(pair);
        Assert.True(first.IsValid);
        world.DestroyJoint(first);

        pair.BodyA = b;
        JointId second = world.CreateJoint(pair);
        Assert.True(second.IsValid);
        Assert.Equal(first.Index, second.Index); // the slot came back
        Assert.NotEqual(first, second);
        Assert.False(world.JointHolds(first, b), "the old id does not reach the new joint");
        Assert.True(world.JointHolds(second, b));

        world.SetJointMotor(first, true, 1.0f);
        world.DestroyJoint(first); // a stale destroy leaves the new joint alone
        Assert.True(world.JointHolds(second, b));
        Simulate(world, 60);
        world.GetBodyTransform(b, out Float3 held, out _);
        Assert.True(Near(held.Y, 5.0f, 0.01f), "still held by the new joint");
    }
}
