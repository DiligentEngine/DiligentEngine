using System.Collections.Generic;
using System.Threading;
using Diligent.Core;
using Xunit;

using static Diligent.Core.Math;
using static Diligent.Physics.Tests.PhysicsFixture;

namespace Diligent.Physics.Tests;

/// Cooked geometry: hulls and triangle meshes built offline, and the plane, which needs no cooking
/// at all.
[Collection("Physics")]
public sealed class PhysicsCookedShapeTests
{
    /// The corners of a cube, which is the smallest cloud worth hulling.
    private static void CubeCorners(float half, List<Float3> outPoints)
    {
        float[] ends = [-half, half];
        foreach (float x in ends)
        {
            foreach (float y in ends)
            {
                foreach (float z in ends)
                {
                    outPoints.Add(new Float3(x, y, z));
                }
            }
        }
    }

    [Fact]
    public void ACookedHullSimulatesLikeTheBoxItWasMadeFrom()
    {
        List<Float3> corners = [];
        CubeCorners(0.5f, corners);

        List<byte> blob = [];
        Assert.True(ShapeCooking.CookConvexHull(corners.ToArray(), blob));
        Assert.NotEmpty(blob);

        using PhysicsWorld world = FlatWorld();

        BodyDesc drop = new BodyDesc { Position = new Float3(0.0f, 5.0f, 0.0f) };
        drop.Shapes.Add(CookedShape(blob));

        BodyId body = world.CreateBody(drop);
        Assert.True(body.IsValid);

        Simulate(world, 300);
        world.GetBodyTransform(body, out Float3 position, out _);

        // Its half extent above the floor, give or take the convex radius.
        Assert.True(Near(position.Y, 0.5f, 0.05f), $"at {position.Y}");
    }

    /// The material slot each triangle was cooked with reaches a ray hit as its surface, which is
    /// what lets a footstep sound know what it landed on.
    [Fact]
    public void ACookedMeshCarriesItsPerFaceSlotsToARayHit()
    {
        // A ground quad of two triangles, the far one slot seven and the near one slot three.
        Float3[] positions =
        [
            new Float3(-2.0f, 0.0f, -2.0f),
            new Float3(-2.0f, 0.0f, 2.0f),
            new Float3(2.0f, 0.0f, 2.0f),
            new Float3(2.0f, 0.0f, -2.0f),
        ];
        uint[] indices = [0, 1, 3, 1, 2, 3];
        uint[] slots = [7, 3];

        List<byte> blob = [];
        Assert.True(ShapeCooking.CookTriangleMesh(positions, indices, slots, blob));

        using PhysicsWorld world = new PhysicsWorld();
        BodyDesc ground = new BodyDesc { Motion = MotionKind.Static, Layer = PhysicsLayer.Static };
        ground.Shapes.Add(CookedShape(blob));
        Assert.True(world.CreateBody(ground).IsValid);

        Assert.True(world.RayCast(new Float3(-1.5f, 1.0f, -1.5f), new Float3(0.0f, -1.0f, 0.0f),
            5.0f, out RayHit first));
        Assert.Equal(7u, first.Surface);
        Assert.True(Near(first.Normal.Y, 1.0f, 0.01f));

        Assert.True(world.RayCast(new Float3(1.5f, 1.0f, 1.5f), new Float3(0.0f, -1.0f, 0.0f),
            5.0f, out RayHit second));
        Assert.Equal(3u, second.Surface);

        // The mesh COLLIDES as well as answering queries.
        BodyId body = world.CreateBody(BoxAt(3.0f));
        Simulate(world, 300);
        world.GetBodyTransform(body, out Float3 position, out _);
        Assert.True(Near(position.Y, 0.5f, 0.05f), $"at {position.Y}");
    }

    /// A cooked shape takes a scale, bytes that are not a shape make no body rather than a crash,
    /// and a good blob gives up its outline geometry.
    [Fact]
    public void ACookedShapeScalesAndGarbageFailsGracefully()
    {
        List<Float3> corners = [];
        CubeCorners(0.5f, corners);
        List<byte> blob = [];
        Assert.True(ShapeCooking.CookConvexHull(corners.ToArray(), blob));

        using PhysicsWorld world = FlatWorld();

        BodyDesc drop = new BodyDesc { Position = new Float3(0.0f, 5.0f, 0.0f) };
        ShapeDesc shape = CookedShape(blob);
        shape.Scale = new Float3(2.0f, 2.0f, 2.0f);
        drop.Shapes.Add(shape);

        BodyId body = world.CreateBody(drop);
        Assert.True(body.IsValid);
        Simulate(world, 300);
        world.GetBodyTransform(body, out Float3 position, out _);
        Assert.True(Near(position.Y, 1.0f, 0.05f), "the doubled half extent");

        byte[] garbage = [0xDE, 0xAD, 0xBE, 0xEF];
        BodyDesc bad = new BodyDesc();
        bad.Shapes.Add(new ShapeDesc { Kind = ShapeKind.Cooked, Cooked = garbage });
        Assert.False(world.CreateBody(bad).IsValid);

        List<Float3> triangles = [];
        Assert.True(ShapeCooking.ExtractShapeTriangles(blob.ToArray(), triangles));
        Assert.Equal(0, triangles.Count % 3);
        Assert.NotEmpty(triangles);

        List<Float3> none = [];
        Assert.False(ShapeCooking.ExtractShapeTriangles(garbage, none));
    }

    /// A plane is collidable anywhere within its half extent, which is what makes it the cheap
    /// ground for a scene with no authored floor.
    [Fact]
    public void APlaneCatchesBodiesAnywhereWithinItsHalfExtent()
    {
        using PhysicsWorld world = new PhysicsWorld();

        BodyDesc ground = new BodyDesc { Motion = MotionKind.Static, Layer = PhysicsLayer.Static };
        ground.Shapes.Add(new ShapeDesc { Kind = ShapeKind.Plane });
        Assert.True(world.CreateBody(ground).IsValid);

        // Far outside where any box shaped floor would reach, and still well inside the plane's
        // own extent.
        BodyDesc drop = BoxAt(5.0f);
        drop.Position = new Float3(800.0f, 5.0f, -650.0f);
        BodyId body = world.CreateBody(drop);

        Simulate(world, 300);
        world.GetBodyTransform(body, out Float3 position, out _);
        Assert.True(Near(position.Y, 0.5f, 0.05f), $"at {position.Y}");

        Assert.True(world.RayCast(new Float3(-300.0f, 2.0f, 40.0f), new Float3(0.0f, -1.0f, 0.0f),
            5.0f, out RayHit hit));
        Assert.True(Near(hit.Normal.Y, 1.0f, 0.01f));
    }

    /// The backend's process wide bring up is shared by every world and every cook. The cook driver
    /// cooks collision shapes on parallel job workers with no world alive: each cook acquires the
    /// backend, and none may use it before the first has finished bringing it up.
    [Fact]
    public void TriangleMeshesCookInParallelWithNoWorldKeepingTheBackendUp()
    {
        Float3[] positions =
        [
            new Float3(-2, 0, -2), new Float3(-2, 0, 2), new Float3(2, 0, 2), new Float3(2, 0, -2),
        ];
        uint[] indices = [0, 1, 3, 1, 2, 3];
        int cooked = 0;
        bool go = false;

        List<Thread> threads = [];
        for (int t = 0; t < 8; t++)
        {
            Thread thread = new Thread(() =>
            {
                // All at once: the bring up is where they collide.
                while (!Volatile.Read(ref go))
                {
                }

                for (int i = 0; i < 25; i++)
                {
                    List<byte> blob = [];
                    if (ShapeCooking.CookTriangleMesh(positions, indices, default, blob)
                        && (blob.Count > 0))
                    {
                        _ = Interlocked.Increment(ref cooked);
                    }
                }
            });
            thread.Start();
            threads.Add(thread);
        }

        Volatile.Write(ref go, true);
        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        Assert.Equal(8 * 25, cooked);
    }

    /// The y of the cross of a triangle's two edges: positive when it faces up.
    private static float NormalY(List<Float3> triangles, int i)
    {
        Float3 a = triangles[i + 1] - triangles[i];
        Float3 b = triangles[i + 2] - triangles[i];
        return (a.Z * b.X) - (a.X * b.Z);
    }

    /// The navigation bake reads level geometry from the bodies themselves: the triangles come out
    /// in world space, facing out, a compound's leaves each placed, only what touches the box asked
    /// for, and a body whose shape cannot build counted rather than dropped silently. No world.
    [Fact]
    public void BodiesGiveTheirWorldTrianglesTouchingABoxCompoundsAndPlanesIncluded()
    {
        AABB everywhere = new AABB(new Float3(-50, -50, -50), new Float3(50, 50, 50));

        // A two unit cube raised one: twelve triangles between y nought and two, its top up.
        BodyDesc cubeBody = new BodyDesc
        {
            Motion = MotionKind.Static,
            Layer = PhysicsLayer.Static,
            Position = new Float3(3, 1, 0),
        };
        ShapeDesc cube = new ShapeDesc { HalfExtents = new Float3(1, 1, 1) };
        cubeBody.Shapes.Add(cube);
        List<Float3> triangles = [];
        Assert.Equal(0, PhysicsWorld.AppendBodyTriangles((BodyDesc[])[cubeBody], everywhere,
            triangles));
        Assert.Equal(36, triangles.Count);
        int upward = 0;
        for (int i = 0; i < triangles.Count; i += 3)
        {
            for (int v = 0; v < 3; v++)
            {
                Float3 p = triangles[i + v];
                Assert.True((p.X >= 1.999f) && (p.X <= 4.001f) && (p.Y >= -0.001f)
                    && (p.Y <= 2.001f), $"{p}");
            }

            if ((triangles[i].Y > 1.99f) && (triangles[i + 1].Y > 1.99f)
                && (triangles[i + 2].Y > 1.99f))
            {
                Assert.True(NormalY(triangles, i) > 0.0f);
                upward++;
            }
        }

        Assert.Equal(2, upward);

        // Two boxes as one compound body, each placed: both leaves give their triangles, the left
        // one's spanning x from nought to two.
        BodyDesc pair = new BodyDesc
        {
            Motion = MotionKind.Static,
            Position = new Float3(3, 1, 0),
        };
        ShapeDesc left = cube;
        left.LocalPosition = new Float3(-2, 0, 0);
        ShapeDesc right = cube;
        right.LocalPosition = new Float3(2, 0, 0);
        pair.Shapes.Add(left);
        pair.Shapes.Add(right);
        triangles.Clear();
        Assert.Equal(0, PhysicsWorld.AppendBodyTriangles((BodyDesc[])[pair], everywhere,
            triangles));
        Assert.Equal(72, triangles.Count);
        float leastX = float.MaxValue;
        foreach (Float3 p in triangles)
        {
            leastX = Min(leastX, p.X);
        }

        Assert.True(Abs(leastX) < 0.001f, $"{leastX}");

        // A ground plane as wide as a level allows: its triangles touch the box asked for and face
        // up.
        BodyDesc ground = new BodyDesc { Motion = MotionKind.Static };
        ground.Shapes.Add(new ShapeDesc { Kind = ShapeKind.Plane, PlaneHalfExtent = 1000.0f });
        triangles.Clear();
        Assert.Equal(0, PhysicsWorld.AppendBodyTriangles((BodyDesc[])[ground],
            new AABB(new Float3(-5, -1, -5), new Float3(5, 1, 5)), triangles));
        Assert.NotEmpty(triangles);
        for (int i = 0; i < triangles.Count; i += 3)
        {
            Assert.True(NormalY(triangles, i) > 0.0f);
        }

        foreach (Float3 p in triangles)
        {
            Assert.True(Abs(p.Y) < 0.001f);
        }

        // A cooked hull whose centre of mass is off its origin (a cube from nought to two): Jolt
        // gives its triangles about that centre, and they come back where the hull is.
        List<byte> hullBlob = [];
        Assert.True(ShapeCooking.CookConvexHull((Float3[])
        [
            new Float3(0, 0, 0), new Float3(2, 0, 0), new Float3(0, 2, 0), new Float3(0, 0, 2),
            new Float3(2, 2, 0), new Float3(2, 0, 2), new Float3(0, 2, 2), new Float3(2, 2, 2),
        ], hullBlob));
        BodyDesc hull = new BodyDesc { Motion = MotionKind.Static };
        hull.Shapes.Add(CookedShape(hullBlob));
        triangles.Clear();
        Assert.Equal(0, PhysicsWorld.AppendBodyTriangles((BodyDesc[])[hull], everywhere,
            triangles));
        Assert.NotEmpty(triangles);
        AABB hullExtent = AABB.Empty();
        foreach (Float3 p in triangles)
        {
            hullExtent.Expand(p);
        }

        Assert.True((Abs(hullExtent.Min.X) < 0.05f) && (Abs(hullExtent.Max.Y - 2.0f) < 0.05f),
            $"{hullExtent.Min} {hullExtent.Max}");

        // Nothing of a body outside the box; a shape that does not build is counted.
        BodyDesc broken = new BodyDesc { Position = new Float3(3, 1, 0) };
        ShapeDesc flat = cube;
        flat.HalfExtents = new Float3(0, 1, 1);
        broken.Shapes.Add(flat);
        triangles.Clear();
        Assert.Equal(1, PhysicsWorld.AppendBodyTriangles((BodyDesc[])[cubeBody, broken],
            new AABB(new Float3(-5, -1, 25), new Float3(5, 1, 35)), triangles));
        Assert.Empty(triangles);
    }
}
