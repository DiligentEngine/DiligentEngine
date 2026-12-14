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

    /// A hull cooks to its corners and its faces as triangles, with the backend's shape as the
    /// cache, and simulates as the box it was made from whether the world loads the cache or
    /// builds from the geometry.
    [Fact]
    public void ACookedHullSimulatesLikeTheBoxItWasMadeFromItsCacheOrItsGeometry()
    {
        List<Float3> corners = [];
        CubeCorners(0.5f, corners);

        CookedShape cooked = new CookedShape();
        Assert.True(ShapeCooking.CookConvexHull(corners.ToArray(), cooked));
        Assert.True(cooked.Geometry.Convex);
        Assert.Equal(8, cooked.Geometry.Points.Length); // the cube's corners
        Assert.Equal(36, cooked.Geometry.Indices.Length); // six square faces, two triangles each
        Assert.Empty(cooked.Geometry.TriangleSlots);
        Assert.Equal(JoltPhysics.BackendId, cooked.CacheBackend);
        Assert.NotEmpty(cooked.Cache);

        foreach (bool withCache in (bool[])[true, false])
        {
            using PhysicsWorld world = FlatWorld();
            BodyDesc drop = new BodyDesc { Position = new Float3(0.0f, 5.0f, 0.0f) };
            drop.Shapes.Add(CookedDesc(cooked, withCache));
            BodyId body = world.CreateBody(drop);
            Assert.True(body.IsValid);
            Assert.True(Near(world.BodyMass(body), 1000.0f, 20.0f),
                "a 1 m cube of 1000 kg per cubic metre");

            Simulate(world, 300);
            world.GetBodyTransform(body, out Float3 position, out _);

            // Its half extent above the floor, give or take the convex radius.
            Assert.True(Near(position.Y, 0.5f, 0.05f), $"at {position.Y}");
        }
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

        CookedShape cooked = new CookedShape();
        Assert.True(ShapeCooking.CookTriangleMesh(positions, indices, slots, cooked));

        using PhysicsWorld world = new PhysicsWorld();
        BodyDesc ground = new BodyDesc { Motion = MotionKind.Static, Layer = PhysicsLayer.Static };
        ground.Shapes.Add(CookedDesc(cooked));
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

        // Built from the geometry alone, the mesh gives the same slots.
        using PhysicsWorld bare = new PhysicsWorld();
        ground.Shapes.Clear();
        ground.Shapes.Add(CookedDesc(cooked, false));
        Assert.True(bare.CreateBody(ground).IsValid);
        Assert.True(bare.RayCast(new Float3(-1.5f, 1.0f, -1.5f), new Float3(0.0f, -1.0f, 0.0f),
            5.0f, out RayHit farHit));
        Assert.Equal(7u, farHit.Surface);
        Assert.True(bare.RayCast(new Float3(1.5f, 1.0f, 1.5f), new Float3(0.0f, -1.0f, 0.0f),
            5.0f, out RayHit nearHit));
        Assert.Equal(3u, nearHit.Surface);
    }

    /// A mesh cook leaves out triangles with no area, keeping each kept one's slot; nothing with
    /// area, or an index past the points, is no shape.
    [Fact]
    public void AMeshCookLeavesOutTrianglesWithNoAreaKeepingEachKeptOnesSlot()
    {
        Float3[] positions =
        [
            new Float3(0, 0, 0), new Float3(0, 0, 1), new Float3(1, 0, 0), new Float3(2, 0, 0),
        ];
        // A real triangle (slot 4), one with a repeated corner (slot 5), three corners in a line
        // (slot 6), and another real one (slot 8).
        uint[] indices = [0, 1, 2, 0, 0, 1, 0, 2, 3, 2, 1, 3];
        uint[] slots = [4, 5, 6, 8];
        CookedShape cooked = new CookedShape();
        Assert.True(ShapeCooking.CookTriangleMesh(positions, indices, slots, cooked));
        Assert.False(cooked.Geometry.Convex);
        Assert.Equal(4, cooked.Geometry.Points.Length);
        Assert.Equal(6, cooked.Geometry.Indices.Length);
        Assert.Equal(2, cooked.Geometry.TriangleSlots.Length);
        Assert.Equal(4u, cooked.Geometry.TriangleSlots[0]);
        Assert.Equal(8u, cooked.Geometry.TriangleSlots[1]);
        Assert.Equal(2u, cooked.Geometry.Indices[3]);

        Assert.False(ShapeCooking.CookTriangleMesh(positions, (uint[])[0, 2, 3], default,
            cooked));
        Assert.False(ShapeCooking.CookTriangleMesh(positions, (uint[])[0, 1, 9], default,
            cooked));
    }

    /// A cooked shape takes a scale; a cache that does not load is built from the geometry beside
    /// it, and with no geometry there is no body rather than a crash; the outline is the
    /// geometry's triangles.
    [Fact]
    public void ACookedShapeScalesAndACacheThatDoesNotLoadIsBuiltFromTheGeometry()
    {
        List<Float3> corners = [];
        CubeCorners(0.5f, corners);
        CookedShape cooked = new CookedShape();
        Assert.True(ShapeCooking.CookConvexHull(corners.ToArray(), cooked));

        using PhysicsWorld world = FlatWorld();

        BodyDesc drop = new BodyDesc { Position = new Float3(0.0f, 5.0f, 0.0f) };
        ShapeDesc shape = CookedDesc(cooked);
        shape.Scale = new Float3(2.0f, 2.0f, 2.0f);
        drop.Shapes.Add(shape);

        BodyId body = world.CreateBody(drop);
        Assert.True(body.IsValid);
        Simulate(world, 300);
        world.GetBodyTransform(body, out Float3 position, out _);
        Assert.True(Near(position.Y, 1.0f, 0.05f), "the doubled half extent");

        byte[] garbage = [0xDE, 0xAD, 0xBE, 0xEF];
        BodyDesc bad = new BodyDesc();
        ShapeDesc badShape = CookedDesc(cooked, false);
        badShape.Cache = garbage;
        bad.Shapes.Add(badShape);
        Assert.True(world.CreateBody(bad).IsValid, "built from the geometry");
        badShape.Geometry = new ShapeGeometryView();
        bad.Shapes[0] = badShape;
        Assert.False(world.CreateBody(bad).IsValid);

        List<Float3> triangles = [];
        cooked.Geometry.Triangles(triangles);
        Assert.Equal(36, triangles.Count);
    }

    /// A shape prepared once serves many bodies, each with its own density and scale; let go while
    /// bodies use it, they keep it and no new body may name it.
    [Fact]
    public void AShapePreparedOnceServesManyBodiesEachWithItsOwnDensityAndScale()
    {
        List<Float3> corners = [];
        CubeCorners(0.5f, corners);
        CookedShape cooked = new CookedShape();
        Assert.True(ShapeCooking.CookConvexHull(corners.ToArray(), cooked));

        using PhysicsWorld world = FlatWorld();
        ShapeDesc plain = new ShapeDesc { Kind = ShapeKind.Box };
        Assert.False(world.CreateShape(plain).IsValid, "only cooked data is prepared");
        ShapeHandle hull = world.CreateShape(CookedDesc(cooked));
        Assert.True(hull.IsValid);
        Assert.Equal(1, world.ShapeCount);

        // No geometry: the shape alone.
        ShapeDesc named = new ShapeDesc { Kind = ShapeKind.Cooked, Shape = hull };
        BodyDesc light = new BodyDesc
        {
            Position = new Float3(-2.0f, 3.0f, 0.0f),
            Density = 500.0f,
        };
        light.Shapes.Add(named);
        BodyDesc heavy = new BodyDesc
        {
            Position = new Float3(2.0f, 3.0f, 0.0f),
            Density = 2000.0f,
        };
        ShapeDesc doubled = named;
        doubled.Scale = new Float3(2.0f, 2.0f, 2.0f);
        heavy.Shapes.Add(doubled);
        BodyId lightBody = world.CreateBody(light);
        BodyId heavyBody = world.CreateBody(heavy);
        Assert.True(lightBody.IsValid && heavyBody.IsValid);
        Assert.True(Near(world.BodyMass(lightBody), 500.0f, 10.0f));
        Assert.True(Near(world.BodyMass(heavyBody), 16000.0f, 320.0f), "8 cubic metres at 2000");

        // Let go while the bodies use it: they keep it; a new body may not name it.
        world.DestroyShape(hull);
        Assert.Equal(0, world.ShapeCount);
        Assert.False(world.CreateBody(light).IsValid);
        Simulate(world, 300);
        world.GetBodyTransform(lightBody, out Float3 lightAt, out _);
        Assert.True(Near(lightAt.Y, 0.5f, 0.05f), $"at {lightAt.Y}");
        world.GetBodyTransform(heavyBody, out Float3 heavyAt, out _);
        Assert.True(Near(heavyAt.Y, 1.0f, 0.05f), $"at {heavyAt.Y}");
    }

    /// Density sets a body's mass alone and in a compound, as it did before shapes were shared.
    [Fact]
    public void DensitySetsABodysMassAloneAndInACompound()
    {
        using PhysicsWorld world = new PhysicsWorld();
        BodyDesc cube = BoxAt(5.0f);
        cube.Density = 250.0f;
        Assert.True(Near(world.BodyMass(world.CreateBody(cube)), 250.0f, 2.5f));

        // A unit cube and a sphere of radius 0.5 beside it, both at 250 kg per cubic metre.
        BodyDesc pair = BoxAt(5.0f);
        pair.Density = 250.0f;
        ShapeDesc box = pair.Shapes[0];
        box.LocalPosition = new Float3(-1.0f, 0.0f, 0.0f);
        pair.Shapes[0] = box;
        ShapeDesc ball = new ShapeDesc
        {
            Kind = ShapeKind.Sphere,
            Radius = 0.5f,
            LocalPosition = new Float3(1.0f, 0.0f, 0.0f),
        };
        pair.Shapes.Add(ball);
        float sphere = 4.0f / 3.0f * Pi * 0.125f;
        Assert.True(Near(world.BodyMass(world.CreateBody(pair)), 250.0f * (1.0f + sphere), 3.0f));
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
                    CookedShape shape = new CookedShape();
                    if (ShapeCooking.CookTriangleMesh(positions, indices, default, shape)
                        && (shape.Cache.Length > 0))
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
        Assert.Equal(0, PhysicsTriangles.AppendBodyTriangles((BodyDesc[])[cubeBody], everywhere,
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
        Assert.Equal(0, PhysicsTriangles.AppendBodyTriangles((BodyDesc[])[pair], everywhere,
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
        Assert.Equal(0, PhysicsTriangles.AppendBodyTriangles((BodyDesc[])[ground],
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

        // A cooked hull whose centre of mass is off its origin (a cube from nought to two): its
        // triangles come back where the hull is, not about that centre.
        CookedShape hullCooked = new CookedShape();
        Assert.True(ShapeCooking.CookConvexHull((Float3[])
        [
            new Float3(0, 0, 0), new Float3(2, 0, 0), new Float3(0, 2, 0), new Float3(0, 0, 2),
            new Float3(2, 2, 0), new Float3(2, 0, 2), new Float3(0, 2, 2), new Float3(2, 2, 2),
        ], hullCooked));
        // Its geometry is in the points' own space too, not about that centre.
        AABB cornerExtent = AABB.Empty();
        foreach (Float3 p in hullCooked.Geometry.Points)
        {
            cornerExtent.Expand(p);
        }

        Assert.True((Abs(cornerExtent.Min.X) < 0.001f) && (Abs(cornerExtent.Max.Y - 2.0f) < 0.001f),
            $"{cornerExtent.Min} {cornerExtent.Max}");
        BodyDesc hull = new BodyDesc { Motion = MotionKind.Static };
        hull.Shapes.Add(CookedDesc(hullCooked));
        triangles.Clear();
        Assert.Equal(0, PhysicsTriangles.AppendBodyTriangles((BodyDesc[])[hull], everywhere,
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
        Assert.Equal(1, PhysicsTriangles.AppendBodyTriangles((BodyDesc[])[cubeBody, broken],
            new AABB(new Float3(-5, -1, 25), new Float3(5, 1, 35)), triangles));
        Assert.Empty(triangles);
    }

    /// The triangle on `triangles` at `i` faces away from `inside`.
    private static bool Outward(List<Float3> triangles, int i, Float3 inside)
    {
        Float3 normal = Cross(triangles[i + 1] - triangles[i], triangles[i + 2] - triangles[i]);
        return Dot(normal, ((triangles[i] + triangles[i + 1] + triangles[i + 2]) * (1.0f / 3.0f))
            - inside) > 0.0f;
    }

    /// Round shapes, heightfields and cooked shapes give their triangles with no backend: each
    /// tessellated or read from its geometry, placed and facing out.
    [Fact]
    public void RoundShapesHeightfieldsAndCookedShapesGiveTheirTrianglesWithNoBackend()
    {
        AABB everywhere = new AABB(new Float3(-50, -50, -50), new Float3(50, 50, 50));

        // A sphere of radius two at (0, 5, 0): every corner on it, every triangle facing out.
        BodyDesc ball = new BodyDesc { Position = new Float3(0, 5, 0) };
        ball.Shapes.Add(new ShapeDesc { Kind = ShapeKind.Sphere, Radius = 2.0f });
        List<Float3> triangles = [];
        Assert.Equal(0, PhysicsTriangles.AppendBodyTriangles((BodyDesc[])[ball], everywhere,
            triangles));
        Assert.True(triangles.Count >= 3 * 64, $"{triangles.Count}");
        for (int i = 0; i < triangles.Count; i += 3)
        {
            for (int v = 0; v < 3; v++)
            {
                Assert.True(Abs(Length(triangles[i + v] - ball.Position) - 2.0f) < 0.002f);
            }

            Assert.True(Outward(triangles, i, ball.Position));
        }

        // A capsule along y, lying along x (a quarter turn about z): it reaches 1.5 out along x.
        BodyDesc pill = new BodyDesc
        {
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 0, 1), 0.5f * 3.14159265f),
        };
        pill.Shapes.Add(new ShapeDesc
        {
            Kind = ShapeKind.Capsule,
            Radius = 0.5f,
            HalfHeight = 1.0f,
        });
        triangles.Clear();
        Assert.Equal(0, PhysicsTriangles.AppendBodyTriangles((BodyDesc[])[pill], everywhere,
            triangles));
        float reach = 0.0f;
        foreach (Float3 p in triangles)
        {
            reach = Max(reach, Abs(p.X));
            Assert.True(Abs(p.Y) <= 0.5001f);
        }

        Assert.True(Abs(reach - 1.5f) < 0.002f, $"{reach}");
        for (int i = 0; i < triangles.Count; i += 3)
        {
            // Outward from the axis point level with the triangle.
            float level = Clamp((triangles[i].X + triangles[i + 1].X + triangles[i + 2].X) / 3.0f,
                -1.0f, 1.0f);
            Assert.True(Outward(triangles, i, new Float3(level, 0, 0)));
        }

        // A 3x3 heightfield, flat at one, its middle sample a hole: only the cells' triangles that
        // do not touch the middle are left, two of the eight.
        const float Hole = ShapeDesc.NoCollisionHeight;
        float[] heights = [1, 1, 1, 1, Hole, 1, 1, 1, 1];
        BodyDesc field = new BodyDesc { Motion = MotionKind.Static };
        field.Shapes.Add(new ShapeDesc
        {
            Kind = ShapeKind.Heightfield,
            HeightSamples = heights,
            HeightSampleCount = 3,
            HeightWorldSize = new Float2(4, 4),
        });
        triangles.Clear();
        Assert.Equal(0, PhysicsTriangles.AppendBodyTriangles((BodyDesc[])[field], everywhere,
            triangles));
        Assert.Equal(6, triangles.Count);
        for (int i = 0; i < triangles.Count; i += 3)
        {
            Assert.True(NormalY(triangles, i) > 0.0f); // up
            for (int v = 0; v < 3; v++)
            {
                Assert.True(Abs(triangles[i + v].Y - 1.0f) < 0.001f);
                Assert.True(Abs(triangles[i + v].X) <= 2.0f);
            }
        }

        // A cooked cube scaled by -1 in x: the same cube, still facing out.
        CookedShape cooked = new CookedShape();
        List<Float3> corners = [];
        CubeCorners(0.5f, corners);
        Assert.True(ShapeCooking.CookConvexHull(corners.ToArray(), cooked));
        BodyDesc mirrored = new BodyDesc();
        ShapeDesc flipped = CookedDesc(cooked);
        flipped.Scale = new Float3(-1, 1, 1);
        mirrored.Shapes.Add(flipped);
        triangles.Clear();
        Assert.Equal(0, PhysicsTriangles.AppendBodyTriangles((BodyDesc[])[mirrored], everywhere,
            triangles));
        Assert.Equal(36, triangles.Count);
        for (int i = 0; i < triangles.Count; i += 3)
        {
            Assert.True(Outward(triangles, i, new Float3(0, 0, 0)));
        }

        // With no geometry, nothing builds.
        BodyDesc empty = new BodyDesc();
        empty.Shapes.Add(new ShapeDesc { Kind = ShapeKind.Cooked });
        triangles.Clear();
        Assert.Equal(1, PhysicsTriangles.AppendBodyTriangles((BodyDesc[])[empty], everywhere,
            triangles));
    }
}
