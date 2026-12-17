using System;
using System.Text;
using Diligent.Core;
using Diligent.Physics;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Physics.Tests;

/// A scene's world comes from the active backend.
[Collection("EnginePhysics")]
public sealed class PhysicsBackendSceneTests
{
    /// A backend of its own id that runs Jolt's worlds, counting the worlds it makes.
    private sealed class CountingBackend : IPhysicsBackend
    {
        public int Made { get; private set; }

        public string Id => "counting";

        public PhysicsFeatures Features => new PhysicsFeatures();

        public IPhysicsWorld? CreateWorld(PhysicsWorldSettings settings)
        {
            Made++;
            return new PhysicsWorld(settings);
        }

        public bool CookConvexHull(ReadOnlySpan<Float3> points, float tolerance,
            CookedShape outShape) => false;

        public bool CookTriangleMesh(ReadOnlySpan<Float3> positions, ReadOnlySpan<uint> indices,
            ReadOnlySpan<uint> slots, CookedShape outShape) => false;
    }

    [Fact]
    public void AScenesWorldComesFromTheActiveBackend()
    {
        // What a host's physics_jolt plugin registers.
        JoltPhysics.Register();
        Assert.NotNull(PhysicsScene.ActiveBackend());
        string before = PhysicsBackends.Active!.Id;
        CountingBackend counting = new CountingBackend();
        PhysicsBackends.Register(counting);
        Assert.True(PhysicsBackends.SetActive("counting"));
        using (PhysicsPlayScene play = new PhysicsPlayScene())
        {
            _ = play.AddFloor();
            _ = play.AddBox(3.0f);
            play.Start();
            Assert.Equal(1, counting.Made);
            Assert.NotNull(play.Physics.World);
            Assert.Equal(2, play.Physics.World.BodyCount);
        }

        Assert.True(PhysicsBackends.SetActive(before));
        Assert.True(PhysicsBackends.Unregister("counting"));
    }

    /// A backend that runs Jolt's worlds but claims none of the features only some backends have.
    private sealed class PlainBackend : IPhysicsBackend
    {
        public string Id => "plain";

        public PhysicsFeatures Features => new PhysicsFeatures
        {
            JointKinds = 1u << (int)JointKind.Fixed,
        };

        public IPhysicsWorld? CreateWorld(PhysicsWorldSettings settings) =>
            new PhysicsWorld(settings);

        public bool CookConvexHull(ReadOnlySpan<Float3> points, float tolerance,
            CookedShape outShape) => false;

        public bool CookTriangleMesh(ReadOnlySpan<Float3> positions, ReadOnlySpan<uint> indices,
            ReadOnlySpan<uint> slots, CookedShape outShape) => false;
    }

    /// What a backend lacks is said, left out or made without, never half made.
    [Fact]
    public void WhatABackendLacksIsSaidLeftOutOrMadeWithoutNeverHalfMade()
    {
        PhysicsFeatures none = new PlainBackend().Features;
        PhysicsFeatures all = none;
        all.CharacterController = all.ContinuousCollision = all.Heightfields = all.Planes = true;
        all.JointKinds = PhysicsFeatures.AllJoints;
        RigidBodyComponent planeBody = new RigidBodyComponent { Shape = ShapeKind.Plane };
        RigidBodyComponent fast = new RigidBodyComponent { ContinuousCollision = true };
        ColliderComponent field = new ColliderComponent { Shape = ShapeKind.Heightfield };
        JointComponent hinge = new JointComponent { Kind = JointKind.Hinge };
        JointComponent fixedJoint = new JointComponent();
        StringBuilder text = new StringBuilder();
        PhysicsUnsupported.RigidBody("plain", none, planeBody, text.Clear());
        Assert.Equal("The 'plain' physics backend has no plane shape: this body is left out.",
            text.ToString());
        PhysicsUnsupported.RigidBody("plain", none, fast, text.Clear());
        Assert.Equal(
            "The 'plain' physics backend has no continuous collision: this body runs without it.",
            text.ToString());
        PhysicsUnsupported.Collider("plain", none, field, text.Clear());
        Assert.Equal(
            "The 'plain' physics backend has no heightfield shape: this collider is left out.",
            text.ToString());
        PhysicsUnsupported.Joint("plain", none, hinge, text.Clear());
        Assert.Equal("The 'plain' physics backend has no hinge joint: this joint is not made.",
            text.ToString());
        PhysicsUnsupported.Joint("plain", none, fixedJoint, text.Clear());
        Assert.Equal(0, text.Length);
        PhysicsUnsupported.Character("plain", none, text.Clear());
        Assert.Equal(
            "The 'plain' physics backend has no character controller: this character is not made.",
            text.ToString());
        PhysicsUnsupported.RigidBody("all", all, planeBody, text.Clear());
        PhysicsUnsupported.RigidBody("all", all, fast, text);
        PhysicsUnsupported.Collider("all", all, field, text);
        PhysicsUnsupported.Joint("all", all, hinge, text);
        PhysicsUnsupported.Character("all", all, text);
        Assert.True(text.Length == 0, text.ToString());

        // What a host's physics_jolt plugin registers.
        JoltPhysics.Register();
        Assert.NotNull(PhysicsScene.ActiveBackend());
        string before = PhysicsBackends.Active!.Id;
        PhysicsBackends.Register(new PlainBackend());
        Assert.True(PhysicsBackends.SetActive("plain"));
        using (PhysicsPlayScene play = new PhysicsPlayScene())
        {
            // A plane body: left out.
            EntityHandle ground = play.Scene.CreateEntity("plane ground");
            ref RigidBodyComponent groundBody = ref play.Bodies.Add(ground);
            groundBody.Motion = MotionKind.Static;
            groundBody.Layer = PhysicsLayer.Static;
            groundBody.Shape = ShapeKind.Plane;
            // A box body with a plane collider under it: the box alone.
            EntityHandle crate = play.AddBox(3.0f, MotionKind.Static);
            EntityHandle flat = play.Scene.CreateEntity("flat");
            play.Scene.SetParent(flat, crate);
            play.Colliders.Add(flat).Shape = ShapeKind.Plane;
            // A fast body: made, without continuous collision.
            EntityHandle bullet = play.AddBox(6.0f);
            play.Bodies.Edit(bullet).ContinuousCollision = true;
            // A hinge to the world, and a fixed joint: the hinge not made.
            EntityHandle door = play.AddBox(9.0f);
            play.Joints.Add(door).Kind = JointKind.Hinge;
            EntityHandle post = play.AddBox(12.0f);
            play.Joints.Add(post).Kind = JointKind.Fixed;
            // A character: not made.
            EntityHandle hero = play.Scene.CreateEntity("hero");
            _ = play.Characters.Add(hero);
            play.Start();
            Assert.False(play.Joints.Get(door).Joint.IsValid, "not made at the start either");
            play.Step(2);

            Assert.False(play.Bodies.Get(ground).Body.IsValid);
            Assert.True(play.Bodies.Get(crate).Body.IsValid);
            Assert.False(play.Physics.World!.RayCast(new Float3(20.0f, 20.0f, 0.0f),
                new Float3(0.0f, -1.0f, 0.0f), 40.0f, out _), "no plane under the crate");
            Assert.True(play.Bodies.Get(bullet).Body.IsValid);
            Assert.False(((PhysicsWorld)play.Physics.World).IsContinuous(
                play.Bodies.Get(bullet).Body));
            Assert.False(play.Joints.Get(door).Joint.IsValid);
            Assert.True(play.Joints.Get(post).Joint.IsValid);
            ref readonly CharacterComponent character = ref play.Characters.Get(hero);
            Assert.False(character.Character.IsValid);
            Assert.False(character.Grounded, "a script reads the failure value");
        }

        Assert.True(PhysicsBackends.SetActive(before));
        Assert.True(PhysicsBackends.Unregister("plain"));

        // Jolt has continuous collision: the same body asking for it gets it.
        using (PhysicsPlayScene play = new PhysicsPlayScene())
        {
            EntityHandle bullet = play.AddBox(6.0f);
            play.Bodies.Edit(bullet).ContinuousCollision = true;
            play.Start();
            play.Step(1);
            Assert.True(((PhysicsWorld)play.Physics.World!).IsContinuous(
                play.Bodies.Get(bullet).Body));
        }
    }
}
