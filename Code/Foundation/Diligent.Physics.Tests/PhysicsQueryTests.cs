using System.Collections.Generic;
using Diligent.Core;
using Xunit;

using static Diligent.Physics.Tests.PhysicsFixture;

namespace Diligent.Physics.Tests;

/// The queries: rays, points, overlaps and sweeps, and the group mask that filters them.
[Collection("Physics")]
public sealed class PhysicsQueryTests
{
    [Fact]
    public void ARayHitsTheNearestBodyWithItsUserDataAndNormal()
    {
        using PhysicsWorld world = FlatWorld();

        BodyDesc target = BoxAt(0.5f, MotionKind.Static);
        target.UserData = 99;
        _ = world.CreateBody(target);

        Assert.True(world.RayCast(new Float3(0.0f, 10.0f, 0.0f), new Float3(0.0f, -1.0f, 0.0f),
            100.0f, out RayHit hit));

        // The box rather than the floor beneath it.
        Assert.Equal(99ul, hit.UserData);
        Assert.True(Near(hit.Position.Y, 1.0f, 0.02f), "its top face");
        Assert.True(Near(hit.Normal.Y, 1.0f, 0.02f), "pointing up");

        Assert.False(world.RayCast(new Float3(500.0f, 10.0f, 0.0f), new Float3(0.0f, 1.0f, 0.0f),
            10.0f, out _));
    }

    [Fact]
    public void APointQueryFindsWhatContainsIt()
    {
        using PhysicsWorld world = new PhysicsWorld();
        BodyId body = world.CreateBody(BoxAt(0.0f, MotionKind.Static));

        List<BodyId> hits = [];
        world.QueryPoint(new Float3(0, 0, 0), hits);
        Assert.Single(hits);
        Assert.Equal(body, hits[0]);

        world.QueryPoint(new Float3(10, 0, 0), hits);
        Assert.Empty(hits);
    }

    /// An overlap reports each body ONCE however many of its sub shapes were hit, and the mask
    /// keeps a group out of the answer entirely.
    [Fact]
    public void AnOverlapDeduplicatesBodiesAndHonoursTheGroupMask()
    {
        using PhysicsWorld world = new PhysicsWorld();

        BodyId bodyA = world.CreateBody(BoxAt(0.0f, MotionKind.Static));
        BodyDesc descB = BoxAt(0.0f, MotionKind.Static);
        descB.Position = new Float3(5.0f, 0.0f, 0.0f);
        descB.Group = 1;
        BodyId bodyB = world.CreateBody(descB);

        QueryShape sphere = new QueryShape { Kind = ShapeKind.Sphere, Radius = 1.0f };

        List<BodyId> hits = [];
        world.ShapeOverlap(sphere, new Float3(0, 0, 0), Quaternion.Identity, hits);
        Assert.Single(hits);
        Assert.Equal(bodyA, hits[0]);

        world.ShapeOverlap(sphere, new Float3(5, 0, 0), Quaternion.Identity, hits);
        Assert.Single(hits);
        Assert.Equal(bodyB, hits[0]);

        // The gap between them.
        world.ShapeOverlap(sphere, new Float3(2.5f, 0, 0), Quaternion.Identity, hits);
        Assert.Empty(hits);

        QueryShape big = new QueryShape { Kind = ShapeKind.Sphere, Radius = 3.0f };
        world.ShapeOverlap(big, new Float3(2.5f, 0, 0), Quaternion.Identity, hits);
        Assert.Equal(2, hits.Count);

        // The same sphere with group one masked out.
        world.ShapeOverlap(big, new Float3(2.5f, 0, 0), Quaternion.Identity, hits,
            ~(uint)(1 << 1));
        Assert.Single(hits);
        Assert.Equal(bodyA, hits[0]);
    }

    /// A box is a query volume too, not only a sphere.
    [Fact]
    public void ABoxOverlapsAsWell()
    {
        using PhysicsWorld world = new PhysicsWorld();
        BodyId body = world.CreateBody(BoxAt(0.0f, MotionKind.Static));

        QueryShape volume = new QueryShape
        {
            Kind = ShapeKind.Box,
            HalfExtents = new Float3(0.4f, 0.4f, 0.4f),
        };

        List<BodyId> hits = [];

        // Three tenths inside the body.
        world.ShapeOverlap(volume, new Float3(0.7f, 0, 0), Quaternion.Identity, hits);
        Assert.Single(hits);
        Assert.Equal(body, hits[0]);

        world.ShapeOverlap(volume, new Float3(2.0f, 0, 0), Quaternion.Identity, hits);
        Assert.Empty(hits);
    }

    /// A sweep has VOLUME, so it meets what a ray from the same place meets later: the sphere's
    /// leading surface touches before its centre reaches the face.
    [Fact]
    public void ASweepHitsEarlierThanTheRayFromTheSamePlace()
    {
        using PhysicsWorld world = FlatWorld();

        BodyDesc target = BoxAt(0.5f, MotionKind.Static);
        target.UserData = 42;
        _ = world.CreateBody(target);

        QueryShape sphere = new QueryShape { Kind = ShapeKind.Sphere, Radius = 0.5f };

        Assert.True(world.ShapeCast(sphere, new Float3(0.0f, 10.0f, 0.0f), Quaternion.Identity,
            new Float3(0.0f, -1.0f, 0.0f), 100.0f, out RayHit hit));
        Assert.Equal(42ul, hit.UserData); // the box, not the floor below it

        // It touches the top face at y = 1 once its centre is at 1.5, which is 8.5 of 100.
        Assert.True(Near(hit.Fraction, 0.085f, 0.005f), $"fraction {hit.Fraction}");
        Assert.True(Near(hit.Position.Y, 1.0f, 0.05f));

        Assert.True(world.RayCast(new Float3(0.0f, 10.0f, 0.0f), new Float3(0.0f, -1.0f, 0.0f),
            100.0f, out RayHit rayHit));
        Assert.True(hit.Fraction < rayHit.Fraction);

        Assert.False(world.ShapeCast(sphere, new Float3(500.0f, 10.0f, 0.0f), Quaternion.Identity,
            new Float3(0.0f, 1.0f, 0.0f), 10.0f, out _));
    }

    /// A query dimension of nought or less is a clean miss.
    ///
    /// These numbers come off a game's own code, so they arrive unvalidated. The backend asserts on
    /// a non positive radius and builds a garbage broad phase box for a negative extent, so the
    /// guard has to sit in front of the shape rather than behind it.
    [Fact]
    public void ANonPositiveQuerySizeIsACleanMiss()
    {
        using PhysicsWorld world = FlatWorld();
        _ = world.CreateBody(BoxAt(0.5f, MotionKind.Static));

        List<BodyId> hits = [];

        QueryShape sphere = new QueryShape { Kind = ShapeKind.Sphere };
        foreach (float radius in (float[])[0.0f, -1.0f])
        {
            sphere.Radius = radius;
            Assert.False(world.ShapeCast(sphere, new Float3(0.0f, 5.0f, 0.0f),
                Quaternion.Identity, new Float3(0.0f, -1.0f, 0.0f), 20.0f, out _));

            world.ShapeOverlap(sphere, new Float3(0.0f, 0.5f, 0.0f), Quaternion.Identity, hits);
            Assert.Empty(hits); // and the output is cleared, not left as it was
        }

        QueryShape cube = new QueryShape
        {
            Kind = ShapeKind.Box,

            // Flat in one axis is still degenerate.
            HalfExtents = new Float3(1.0f, 0.0f, 1.0f),
        };
        world.ShapeOverlap(cube, new Float3(0.0f, 0.5f, 0.0f), Quaternion.Identity, hits);
        Assert.Empty(hits);

        QueryShape capsule = new QueryShape
        {
            Kind = ShapeKind.Capsule,
            Radius = 0.5f,
            HalfHeight = -2.0f,
        };
        world.ShapeOverlap(capsule, new Float3(0.0f, 0.5f, 0.0f), Quaternion.Identity, hits);
        Assert.Empty(hits);

        // And a well formed query on the same world still answers, so the guard has not simply
        // turned every query off.
        sphere.Radius = 1.0f;
        world.ShapeOverlap(sphere, new Float3(0.0f, 0.5f, 0.0f), Quaternion.Identity, hits);
        Assert.NotEmpty(hits);
    }
}
