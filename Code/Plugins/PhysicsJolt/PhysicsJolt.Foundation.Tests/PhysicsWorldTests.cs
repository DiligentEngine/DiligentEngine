using System.Collections.Generic;
using Diligent.Core;
using Xunit;

using static Diligent.Core.Math;
using static Diligent.Physics.Tests.PhysicsFixture;

namespace Diligent.Physics.Tests;

/// The world simulating: gravity, the layer matrix, compounds, kinematic motion, sensors,
/// continuous collision and mass.
[Collection("Physics")]
public sealed class PhysicsWorldTests
{
    /// A body id holds a backend's 64-bit handle, and the invalid id names no body: asking about it
    /// answers nothing and destroying it destroys nothing.
    [Fact]
    public unsafe void ABodyIdIs64BitsWideAndTheInvalidIdNamesNoBody()
    {
        Assert.Equal(8, sizeof(BodyId));
        using PhysicsWorld world = new PhysicsWorld();
        BodyId first = world.CreateBody(BoxAt(1.0f));
        BodyId second = world.CreateBody(BoxAt(3.0f));
        Assert.True(first.IsValid && second.IsValid);
        Assert.True(first != second);
        Assert.False(new BodyId().IsValid);
        Assert.Equal(MotionKind.Static, world.MotionOf(new BodyId()));
        Assert.False(world.IsBodyActive(new BodyId()));
        world.DestroyBody(new BodyId()); // nothing to destroy
        Assert.Equal(2, world.BodyCount);
        world.DestroyBody(first);
        Assert.Equal(1, world.BodyCount);
        Assert.Equal(MotionKind.Dynamic, world.MotionOf(second));
    }

    /// A box thinner than the backend's default convex radius (0.05) builds with a smaller one
    /// instead of tripping the backend's assert: an imported model's prefab gives its body a 0.01
    /// placeholder box beside the real collider, so a level of such models stopped a debug build
    /// at play.
    [Fact]
    public void ABoxThinnerThanTheConvexRadiusBuildsAloneAndInACompound()
    {
        using PhysicsWorld world = new PhysicsWorld();

        ShapeDesc sliver = new ShapeDesc
        {
            Kind = ShapeKind.Box,
            HalfExtents = new Float3(0.01f, 0.01f, 0.01f),
        };
        BodyDesc thin = new BodyDesc { Motion = MotionKind.Static, Layer = PhysicsLayer.Static };
        thin.Shapes.Add(sliver);
        Assert.True(world.CreateBody(thin).IsValid);

        // The prefab's shape: the placeholder at the origin and the real collider (a half metre
        // box) beside it, compounded. A ray finds the real one.
        BodyDesc model = new BodyDesc
        {
            Motion = MotionKind.Static,
            Layer = PhysicsLayer.Static,
            UserData = 7,
            Position = new Float3(5.0f, 0.0f, 0.0f),
        };
        model.Shapes.Add(sliver);
        ShapeDesc solid = new ShapeDesc
        {
            Kind = ShapeKind.Box,
            HalfExtents = new Float3(0.5f, 0.5f, 0.5f),
            LocalPosition = new Float3(0.0f, 0.5f, 0.0f),
        };
        model.Shapes.Add(solid);
        Assert.True(world.CreateBody(model).IsValid);
        Assert.True(world.RayCast(new Float3(5.0f, 10.0f, 0.0f), new Float3(0.0f, -1.0f, 0.0f),
            100.0f, out RayHit hit));
        Assert.Equal(7ul, hit.UserData);
        Assert.True(Near(hit.Position.Y, 1.0f, 0.02f), "the real box's top face");

        // A box with no extent is no shape: the body is refused, not built degenerate.
        ShapeDesc flatBox = new ShapeDesc
        {
            Kind = ShapeKind.Box,
            HalfExtents = new Float3(0.5f, 0.0f, 0.5f),
        };
        BodyDesc flat = new BodyDesc { Motion = MotionKind.Static, Layer = PhysicsLayer.Static };
        flat.Shapes.Add(flatBox);
        Assert.False(world.CreateBody(flat).IsValid);
    }

    [Fact]
    public void ABoxFallsAndRestsOnTheFloor()
    {
        using PhysicsWorld world = FlatWorld();

        BodyDesc drop = BoxAt(5.0f);
        drop.UserData = 42;
        BodyId body = world.CreateBody(drop);
        Assert.True(body.IsValid);
        Assert.Equal(42ul, world.UserData(body));

        Simulate(world, 240);

        world.GetBodyTransform(body, out Float3 position, out Quaternion rotation);

        // Resting is its half extent above the floor's top face.
        Assert.True(Near(position.Y, 0.5f, 0.05f), $"at {position.Y}");
        Assert.True(Abs(position.X) < 0.01f);
        Assert.True(Near(world.LinearVelocity(body).Y, 0.0f, 0.05f));
    }

    /// A heightfield is collidable only within the footprint it was AUTHORED with: the backend
    /// pads the sample count up to its own block size and fills the padding with no collision
    /// values, so collision never widens past the extent asked for.
    [Fact]
    public void AHeightfieldCarriesBodiesOnlyWithinItsFootprint()
    {
        using PhysicsWorld world = new PhysicsWorld();

        const uint N = 65;
        float[] samples = new float[N * N];
        System.Array.Fill(samples, 2.0f);

        BodyDesc ground = new BodyDesc { Motion = MotionKind.Static, Layer = PhysicsLayer.Static };
        ShapeDesc field = new ShapeDesc
        {
            Kind = ShapeKind.Heightfield,
            HeightSamples = samples,
            HeightSampleCount = N,
            HeightWorldSize = new Float2(64.0f, 64.0f),
        };
        ground.Shapes.Add(field);
        Assert.True(world.CreateBody(ground).IsValid);

        ShapeDesc sphere = new ShapeDesc { Kind = ShapeKind.Sphere, Radius = 0.5f };
        BodyDesc drop = new BodyDesc { Position = new Float3(0.0f, 10.0f, 0.0f) };
        drop.Shapes.Add(sphere);
        BodyId ball = world.CreateBody(drop);
        Assert.True(ball.IsValid);

        // Well outside the footprint, so there is nothing under it at all.
        BodyDesc off = new BodyDesc { Position = new Float3(100.0f, 10.0f, 0.0f) };
        off.Shapes.Add(sphere);
        BodyId offBall = world.CreateBody(off);
        Assert.True(offBall.IsValid);

        Simulate(world, 240);

        world.GetBodyTransform(ball, out Float3 onPosition, out _);
        Assert.True(Near(onPosition.Y, 2.5f, 0.1f), $"on the field at {onPosition.Y}");
        Assert.True(Abs(onPosition.X) < 0.1f);

        world.GetBodyTransform(offBall, out Float3 offPosition, out _);
        Assert.True(offPosition.Y < 0.0f, $"off the field at {offPosition.Y}");
    }

    /// A heightfield has no mass to move, so a body asked to be dynamic over one is static
    /// instead: it stays put, and a ball still lands on it. The backend would otherwise assert in
    /// a checked build, and in a release one give the body no inertia at all.
    [Fact]
    public void AHeightfieldAskedToBeDynamicIsStatic()
    {
        using PhysicsWorld world = new PhysicsWorld();

        const uint N = 17;
        float[] samples = new float[N * N];
        System.Array.Fill(samples, 2.0f);

        BodyDesc ground = new BodyDesc { Motion = MotionKind.Dynamic }; // the authored default
        ShapeDesc field = new ShapeDesc
        {
            Kind = ShapeKind.Heightfield,
            HeightSamples = samples,
            HeightSampleCount = N,
            HeightWorldSize = new Float2(16.0f, 16.0f),
        };
        ground.Shapes.Add(field);
        BodyId terrain = world.CreateBody(ground);
        Assert.True(terrain.IsValid);
        Assert.Equal(0.0f, world.BodyMass(terrain));

        BodyDesc drop = new BodyDesc { Position = new Float3(0.0f, 10.0f, 0.0f) };
        drop.Shapes.Add(new ShapeDesc { Kind = ShapeKind.Sphere, Radius = 0.5f });
        BodyId ball = world.CreateBody(drop);
        Assert.True(ball.IsValid);

        Simulate(world, 240);

        world.GetBodyTransform(terrain, out Float3 groundPosition, out _);
        Assert.True(Near(groundPosition.Y, 0.0f, 0.001f), "the ground never fell");
        world.GetBodyTransform(ball, out Float3 onPosition, out _);
        Assert.True(Near(onPosition.Y, 2.5f, 0.1f), "and the ball landed on it");
    }

    /// A dynamic body over a mesh or a plane simulates as static rather than asserting: such
    /// shapes derive no mass and have no collision path against each other. A compound with a mesh
    /// part is static only too, and so is a KINEMATIC mesh, since the backend sets mass properties
    /// for every non static body. A dynamic box still falls through the same world.
    [Fact]
    public void ADynamicBodyOverAMeshOrPlaneSimulatesAsStatic()
    {
        using PhysicsWorld world = new PhysicsWorld();
        _ = world.CreateBody(FloorDesc());

        Float3[] positions =
        [
            new Float3(-1, 0, -1), new Float3(1, 0, -1), new Float3(1, 0, 1), new Float3(-1, 0, 1),
        ];
        uint[] indices = [0, 2, 1, 0, 3, 2];
        uint[] slots = [0, 0];
        CookedShape cooked = new CookedShape();
        Assert.True(ShapeCooking.CookTriangleMesh(positions, indices, slots, cooked));

        ShapeDesc meshShape = CookedDesc(cooked);
        BodyDesc meshBody = new BodyDesc
        {
            Motion = MotionKind.Dynamic,
            Position = new Float3(0.0f, 5.0f, 0.0f),
        };
        meshBody.Shapes.Add(meshShape);
        BodyId mesh = world.CreateBody(meshBody);
        Assert.True(mesh.IsValid);
        Assert.Equal(0.0f, world.BodyMass(mesh)); // static: no mass

        BodyDesc planeBody = new BodyDesc
        {
            Motion = MotionKind.Dynamic,
            Position = new Float3(20.0f, 5.0f, 0.0f),
        };
        planeBody.Shapes.Add(new ShapeDesc { Kind = ShapeKind.Plane, PlaneHalfExtent = 2.0f });
        BodyId plane = world.CreateBody(planeBody);
        Assert.True(plane.IsValid);
        Assert.Equal(0.0f, world.BodyMass(plane));

        // A compound with a mesh part is static only too.
        BodyDesc compound = new BodyDesc
        {
            Motion = MotionKind.Dynamic,
            Position = new Float3(-20.0f, 5.0f, 0.0f),
        };
        compound.Shapes.Add(meshShape);
        ShapeDesc cube = new ShapeDesc { Kind = ShapeKind.Box };
        compound.Shapes.Add(cube);
        BodyId compoundId = world.CreateBody(compound);
        Assert.True(compoundId.IsValid);
        Assert.Equal(0.0f, world.BodyMass(compoundId));

        // A KINEMATIC mesh: the same assert, demoted the same way.
        BodyDesc kinematic = new BodyDesc
        {
            Motion = MotionKind.Kinematic,
            Position = new Float3(0.0f, 5.0f, 20.0f),
        };
        kinematic.Shapes.Add(meshShape);
        BodyId kinematicId = world.CreateBody(kinematic);
        Assert.True(kinematicId.IsValid);
        Assert.Equal(0.0f, world.BodyMass(kinematicId));

        // A dynamic BOX still falls through the same world, and the demoted bodies stay put.
        BodyDesc drop = new BodyDesc
        {
            Motion = MotionKind.Dynamic,
            Position = new Float3(0.0f, 8.0f, 0.0f),
        };
        drop.Shapes.Add(cube);
        BodyId dropped = world.CreateBody(drop);
        Assert.True(dropped.IsValid);
        Simulate(world, 60); // mesh against box contacts are supported; nothing asserts

        world.GetBodyTransform(mesh, out Float3 meshPosition, out _);
        Assert.True(Near(meshPosition.Y, 5.0f, 0.001f));
        world.GetBodyTransform(dropped, out Float3 droppedPosition, out _);
        Assert.True(droppedPosition.Y < 7.9f);
    }

    /// The one reachable zero volume convex, a hull cooked from a flat quad: the backend derives no
    /// mass for it, so the world gives it a solid box mass over its bounds, a centimetre thick, and
    /// it falls like the dynamic body it was asked to be.
    [Fact]
    public void ADynamicBodyOverAFlatHullGetsASolidBoxMassAndSimulates()
    {
        using PhysicsWorld world = new PhysicsWorld();
        _ = world.CreateBody(FloorDesc());

        Float3[] quad =
        [
            new Float3(-1, 0, -1), new Float3(1, 0, -1), new Float3(1, 0, 1), new Float3(-1, 0, 1),
        ];
        CookedShape cooked = new CookedShape();
        Assert.SkipUnless(ShapeCooking.CookConvexHull(quad, cooked),
            "this backend refuses a coplanar hull, so the degenerate path is unreachable here");

        ShapeDesc shape = CookedDesc(cooked);
        BodyDesc flat = new BodyDesc
        {
            Motion = MotionKind.Dynamic,
            Position = new Float3(0.0f, 5.0f, 0.0f),
        };
        flat.Shapes.Add(shape);
        BodyId body = world.CreateBody(flat);
        Assert.True(body.IsValid);
        Assert.True(world.BodyMass(body) > 0.0f);

        BodyDesc heavy = new BodyDesc
        {
            Motion = MotionKind.Dynamic,
            Position = new Float3(20.0f, 5.0f, 0.0f),
            MassOverride = 3.0f,
        };
        heavy.Shapes.Add(shape);
        BodyId heavyId = world.CreateBody(heavy);
        Assert.True(heavyId.IsValid);
        Assert.True(Near(world.BodyMass(heavyId), 3.0f, 0.001f));

        Simulate(world, 60);
        world.GetBodyTransform(body, out Float3 position, out _);
        Assert.True(position.Y < 4.9f,
            "it falls: a dynamic body, the mass invented, the collision real");
    }

    /// Two statics never pair, since neither can move into the other, and pairing them would be
    /// work done every step for a contact that can never change.
    [Fact]
    public void TwoStaticsNeverPairAndADynamicStillLands()
    {
        using PhysicsWorld world = FlatWorld();

        // A static body buried INSIDE the floor, which overlaps it completely.
        _ = world.CreateBody(BoxAt(0.0f, MotionKind.Static));
        world.Step(Step);

        List<ContactEvent> events = [];
        world.DrainContacts(events);
        Assert.Empty(events);

        _ = world.CreateBody(BoxAt(1.2f));
        Simulate(world, 60);

        events.Clear();
        world.DrainContacts(events);
        bool sawBegin = false;
        foreach (ContactEvent contact in events)
        {
            if (contact.Kind == ContactKind.Begin)
            {
                sawBegin = true;
            }
        }

        Assert.True(sawBegin);
    }

    /// A trigger SENSES without responding: the events arrive and the body falls straight through
    /// it.
    [Fact]
    public void ATriggerSensesWithoutColliding()
    {
        using PhysicsWorld world = FlatWorld();

        // Kinematic rather than static, because a static sensor would not pair with the static
        // floor and a trigger volume that can move is the useful shape anyway.
        BodyDesc sensor = new BodyDesc
        {
            Motion = MotionKind.Kinematic,
            IsTrigger = true,
            Position = new Float3(0.0f, 2.0f, 0.0f),
            UserData = 7,
        };
        sensor.Shapes.Add(new ShapeDesc
        {
            Kind = ShapeKind.Box,
            HalfExtents = new Float3(1.0f, 1.0f, 1.0f),
        });
        Assert.True(world.CreateBody(sensor).IsValid);

        BodyDesc drop = BoxAt(5.0f);
        drop.UserData = 42;
        BodyId body = world.CreateBody(drop);

        bool entered = false;
        List<ContactEvent> events = [];
        for (int i = 0; i < 240; i++)
        {
            world.Step(Step);
            events.Clear();
            world.DrainContacts(events);
            foreach (ContactEvent contact in events)
            {
                if ((contact.Kind == ContactKind.TriggerEnter)
                    && ((contact.UserA == 7) || (contact.UserB == 7))
                    && ((contact.UserA == 42) || (contact.UserB == 42)))
                {
                    entered = true;
                }
            }
        }

        Assert.True(entered);

        // No response at all: it went through and landed on the floor.
        world.GetBodyTransform(body, out Float3 position, out _);
        Assert.True(Near(position.Y, 0.5f, 0.05f), $"at {position.Y}");
    }

    /// A compound's EXTENT is what rests on the floor, not a point at its origin.
    [Fact]
    public void ACompoundBuildsAndSimulates()
    {
        using PhysicsWorld world = FlatWorld();

        BodyDesc dumbbell = new BodyDesc { Position = new Float3(0.0f, 4.0f, 0.0f) };
        ShapeDesc left = new ShapeDesc
        {
            Kind = ShapeKind.Sphere,
            Radius = 0.5f,
            LocalPosition = new Float3(-1.0f, 0.0f, 0.0f),
        };
        ShapeDesc right = left;
        right.LocalPosition = new Float3(1.0f, 0.0f, 0.0f);
        dumbbell.Shapes.Add(left);
        dumbbell.Shapes.Add(right);

        BodyId body = world.CreateBody(dumbbell);
        Assert.True(body.IsValid);

        Simulate(world, 240);
        world.GetBodyTransform(body, out Float3 position, out _);
        Assert.True(Near(position.Y, 0.5f, 0.1f), $"at {position.Y}");
    }

    /// A kinematic move is VELOCITY CORRECT: the body arrives where it was sent and reports the
    /// speed it travelled at, which is what makes it push what it meets.
    [Fact]
    public void AKinematicBodyFollowsItsMoveWithVelocity()
    {
        using PhysicsWorld world = new PhysicsWorld();

        BodyDesc platform = BoxAt(0.0f, MotionKind.Kinematic);
        platform.Layer = PhysicsLayer.Kinematic;
        BodyId body = world.CreateBody(platform);

        Float3 position = new Float3(0, 0, 0);
        for (int i = 0; i < 60; i++)
        {
            position.X += Step;
            world.MoveKinematic(body, position, Quaternion.Identity, Step);
            world.Step(Step);
        }

        world.GetBodyTransform(body, out Float3 result, out _);
        Assert.True(Near(result.X, 1.0f, 0.02f), $"at {result.X}");
        Assert.True(Near(world.LinearVelocity(body).X, 1.0f, 0.1f));
    }

    /// Continuous collision SWEEPS rather than sampling, so a fast small body stops at thin
    /// geometry a discrete one jumps clean over in a single step.
    [Fact]
    public void ContinuousCollisionStopsWhatDiscreteSteppingTunnelsThrough()
    {
        Assert.True(FireAtWall(false) > 6.0f, "discrete: it sailed through");
        Assert.True(FireAtWall(true) < 5.0f, "swept: it stopped at the wall");
    }

    private static float FireAtWall(bool continuous)
    {
        using PhysicsWorld world = new PhysicsWorld();

        BodyDesc wall = new BodyDesc
        {
            Motion = MotionKind.Static,
            Layer = PhysicsLayer.Static,
            Position = new Float3(5.0f, 0.0f, 0.0f),
        };

        // Thin, but no thinner than the default convex radius, which the backend asserts on.
        wall.Shapes.Add(new ShapeDesc
        {
            Kind = ShapeKind.Box,
            HalfExtents = new Float3(0.1f, 5.0f, 5.0f),
        });
        _ = world.CreateBody(wall);

        BodyDesc bullet = new BodyDesc
        {
            Motion = MotionKind.Dynamic,
            Layer = PhysicsLayer.Dynamic,
            ContinuousCollision = continuous,
            Position = new Float3(0.0f, 0.0f, 0.0f),
        };
        bullet.Shapes.Add(new ShapeDesc { Kind = ShapeKind.Sphere, Radius = 0.05f });

        BodyId id = world.CreateBody(bullet);

        // Three and a third units per step, against twenty centimetres of wall.
        world.SetLinearVelocity(id, new Float3(200.0f, 0.0f, 0.0f));

        Simulate(world, 30);
        world.GetBodyTransform(id, out Float3 position, out _);
        return position.X;
    }

    /// A LONE shape carrying only a rotation keeps it: a placement is a rotation as much as an
    /// offset, and a bar authored on its side must not collide upright.
    [Fact]
    public void ALoneShapeKeepsItsLocalRotation()
    {
        using PhysicsWorld world = new PhysicsWorld();

        BodyDesc bar = new BodyDesc
        {
            Motion = MotionKind.Static,
            Layer = PhysicsLayer.Static,
            Position = new Float3(0, 0, 0),
        };

        // Long in X, thin in Y and Z, then laid over onto its Z axis so it stands tall.
        bar.Shapes.Add(new ShapeDesc
        {
            Kind = ShapeKind.Box,
            HalfExtents = new Float3(2.0f, 0.1f, 0.1f),
            LocalRotation = Quaternion.FromAxisAngle(new Float3(0, 0, 1), 3.14159265f * 0.5f),
        });
        Assert.True(world.CreateBody(bar).IsValid);

        // Rotated, the bar reaches to about two in Y and only a tenth in X. A ray straight down
        // well above it hits; unrotated it would be a tenth tall and this would miss.
        Assert.True(world.RayCast(new Float3(0.0f, 5.0f, 0.0f), new Float3(0.0f, -1.0f, 0.0f),
            10.0f, out RayHit hit));
        Assert.True(Near(hit.Position.Y, 2.0f, 0.05f), $"at {hit.Position.Y}");

        // And it is NOT wide: a ray down at x = 1 passes through where the unrotated bar would
        // have been.
        Assert.False(world.RayCast(new Float3(1.0f, 5.0f, 0.0f), new Float3(0.0f, -1.0f, 0.0f),
            10.0f, out _));
    }

    /// An explicit mass overrides the scalar the density would have given, and leaving it unset
    /// changes nothing at all.
    [Fact]
    public void AnExplicitMassOverridesTheDensityDerivedOne()
    {
        using PhysicsWorld world = new PhysicsWorld();

        BodyId dense = world.CreateBody(BoxAt(1.0f));
        float derived = world.BodyMass(dense);

        // A cubic metre at a thousand kilograms per cubic metre.
        Assert.True(Near(derived, 1000.0f, 10.0f), $"{derived} kg");

        BodyDesc overridden = BoxAt(3.0f);
        overridden.MassOverride = 5.0f;
        Assert.True(Near(world.BodyMass(world.CreateBody(overridden)), 5.0f, 0.005f));

        Assert.True(Near(world.BodyMass(world.CreateBody(BoxAt(5.0f))), derived, 0.005f));

        // A static has no mass to report.
        Assert.Equal(0.0f, world.BodyMass(world.CreateBody(FloorDesc())));
    }
}
