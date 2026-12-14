using System;
using System.Collections.Generic;
using Diligent.Core;

using static Diligent.Core.Math;

namespace Diligent.Physics;

/// The triangles of shapes, in no backend's terms: a primitive tessellated, a cooked shape's
/// geometry, a heightfield's grid without its holes. The navigation bake reads level geometry
/// this way. Nothing here builds a backend's shape, so it reads the same whichever backend runs
/// the worlds.
public static class PhysicsTriangles
{
    /// Around a sphere or a capsule.
    private const int RoundSlices = 16;

    /// Pole to pole (a capsule's two halves share them).
    private const int RoundStacks = 8;

    /// The world space triangles of bodies' collision shapes that touch `bounds`, appended to
    /// `outTriangles` (three positions per triangle, counter clockwise seen from outside). Each
    /// shape is placed as CreateBody places it (compounds, scale, cooked geometry, a plane as wide
    /// as its half extent, heightfields without their holes; spheres and capsules tessellated),
    /// so a consumer such as the navigation bake sees what the bodies collide with whichever
    /// backend runs them. Triangles are not cut at `bounds`: one that touches it comes whole
    /// (Recast clips to its own bounds as it rasterizes). Needs no world.
    ///
    /// Returns the number of bodies whose shape did not build.
    public static int AppendBodyTriangles(ReadOnlySpan<BodyDesc> bodies, AABB bounds,
        List<Float3> outTriangles)
    {
        ArgumentNullException.ThrowIfNull(outTriangles);

        int failed = 0;
        List<Float3> local = [];
        List<Float3> world = [];
        Span<Float3> corner = stackalloc Float3[3];
        foreach (BodyDesc body in bodies)
        {
            world.Clear();
            bool built = body.Shapes.Count != 0;
            for (int s = 0; built && (s < body.Shapes.Count); s++)
            {
                ShapeDesc shape = body.Shapes[s];
                local.Clear();
                built = LocalTriangles(shape, local);
                // A mirroring scale turns the triangles inside out: their winding swaps back.
                bool mirrored = (shape.Scale.X * shape.Scale.Y * shape.Scale.Z) < 0.0f;
                for (int i = 0; built && ((i + 2) < local.Count); i += 3)
                {
                    for (int v = 0; v < 3; v++)
                    {
                        Float3 scaled = local[i + v] * shape.Scale;
                        Float3 placed = shape.LocalPosition
                            + RotateVector(shape.LocalRotation, scaled);
                        corner[v] = body.Position + RotateVector(body.Rotation, placed);
                    }

                    if (mirrored)
                    {
                        (corner[1], corner[2]) = (corner[2], corner[1]);
                    }

                    world.Add(corner[0]);
                    world.Add(corner[1]);
                    world.Add(corner[2]);
                }
            }

            if (!built)
            {
                failed++;
                continue;
            }

            // Whole triangles that touch the bounds; the bake clips to its own as it rasterizes.
            for (int i = 0; (i + 2) < world.Count; i += 3)
            {
                AABB extent = AABB.Empty();
                extent.Expand(world[i]);
                extent.Expand(world[i + 1]);
                extent.Expand(world[i + 2]);
                if (!extent.Intersects(bounds))
                {
                    continue;
                }

                outTriangles.Add(world[i]);
                outTriangles.Add(world[i + 1]);
                outTriangles.Add(world[i + 2]);
            }
        }

        return failed;
    }

    /// One shape's triangles in its own space, before its scale and placement; false when it
    /// builds nothing (a box with a side of no length, a cooked shape with no geometry).
    private static bool LocalTriangles(ShapeDesc desc, List<Float3> outTriangles)
    {
        switch (desc.Kind)
        {
            case ShapeKind.Box:
                if (!(Min(desc.HalfExtents.X, Min(desc.HalfExtents.Y, desc.HalfExtents.Z)) > 0.0f))
                {
                    return false;
                }

                BoxTriangles(desc.HalfExtents, outTriangles);
                return true;
            case ShapeKind.Sphere:
                if (!(desc.Radius > 0.0f))
                {
                    return false;
                }

                RoundTriangles(desc.Radius, 0.0f, outTriangles);
                return true;
            case ShapeKind.Capsule:
                if (!(desc.Radius > 0.0f) || (desc.HalfHeight < 0.0f))
                {
                    return false;
                }

                RoundTriangles(desc.Radius, desc.HalfHeight, outTriangles);
                return true;
            case ShapeKind.Cooked:
            {
                ReadOnlySpan<uint> indices = desc.Geometry.Indices.Span;
                ReadOnlySpan<Float3> points = desc.Geometry.Points.Span;
                if (indices.Length < 3)
                {
                    return false;
                }

                for (int i = 0; (i + 2) < indices.Length; i += 3)
                {
                    for (int v = 0; v < 3; v++)
                    {
                        uint index = indices[i + v];
                        if (index >= (uint)points.Length)
                        {
                            return false;
                        }

                        outTriangles.Add(points[(int)index]);
                    }
                }

                return true;
            }

            case ShapeKind.Plane:
                return PlaneTriangles(desc, outTriangles);
            case ShapeKind.Heightfield:
                return HeightfieldTriangles(desc, outTriangles);
            default:
                return false;
        }
    }

    /// A triangle added facing away from `inside` (a point inside a convex shape).
    private static void AddOutward(List<Float3> outTriangles, Float3 a, Float3 b, Float3 c,
        Float3 inside)
    {
        Float3 normal = Cross(b - a, c - a);
        if (Dot(normal, normal) <= 1.0e-20f)
        {
            return; // no area (a pole's sliver)
        }

        Float3 centre = (a + b + c) * (1.0f / 3.0f);
        outTriangles.Add(a);
        if (Dot(normal, centre - inside) < 0.0f)
        {
            outTriangles.Add(c);
            outTriangles.Add(b);
        }
        else
        {
            outTriangles.Add(b);
            outTriangles.Add(c);
        }
    }

    // Each box face as a quad of corner indices, split in two.
    private static ReadOnlySpan<byte> BoxFaces =>
    [
        0, 2, 3, 1,
        4, 5, 7, 6,
        0, 1, 5, 4,
        2, 6, 7, 3,
        0, 4, 6, 2,
        1, 3, 7, 5,
    ];

    private static void BoxTriangles(Float3 half, List<Float3> outTriangles)
    {
        Span<Float3> corner = stackalloc Float3[8];
        for (int i = 0; i < 8; i++)
        {
            corner[i] = new Float3(((i & 1) != 0) ? half.X : -half.X,
                ((i & 2) != 0) ? half.Y : -half.Y, ((i & 4) != 0) ? half.Z : -half.Z);
        }

        ReadOnlySpan<byte> faces = BoxFaces;
        Float3 centre = new Float3(0, 0, 0);
        for (int f = 0; f < faces.Length; f += 4)
        {
            AddOutward(outTriangles, corner[faces[f]], corner[faces[f + 1]],
                corner[faces[f + 2]], centre);
            AddOutward(outTriangles, corner[faces[f]], corner[faces[f + 2]],
                corner[faces[f + 3]], centre);
        }
    }

    /// A sphere (half height nought) or a capsule along Y: rings from the bottom pole to the top.
    private static void RoundTriangles(float radius, float halfHeight, List<Float3> outTriangles)
    {
        // Each ring's height and radius.
        List<(float Y, float R)> rings = [];
        for (int i = 0; i <= RoundStacks; i++)
        {
            float phi = (-0.5f * Pi) + (Pi * i / RoundStacks);
            float y = radius * Sin(phi);
            float r = radius * Cos(phi);
            if ((halfHeight > 0.0f) && (i == (RoundStacks / 2)))
            {
                // The capsule's cylinder: the equator twice, a half height below and above.
                rings.Add((y - halfHeight, r));
                rings.Add((y + halfHeight, r));
                continue;
            }

            rings.Add(((phi < 0.0f) ? (y - halfHeight) : (y + halfHeight), r));
        }

        for (int i = 0; (i + 1) < rings.Count; i++)
        {
            for (int j = 0; j < RoundSlices; j++)
            {
                Float3 a = RingPoint(rings[i], j);
                Float3 b = RingPoint(rings[i], j + 1);
                Float3 c = RingPoint(rings[i + 1], j + 1);
                Float3 d = RingPoint(rings[i + 1], j);
                // Outward from the axis point level with the quad (a capsule is convex about it).
                float level = Clamp((a.Y + c.Y) * 0.5f, -halfHeight, halfHeight);
                Float3 axis = new Float3(0, level, 0);
                AddOutward(outTriangles, a, b, c, axis);
                AddOutward(outTriangles, a, c, d, axis);
            }
        }
    }

    private static Float3 RingPoint((float Y, float R) ring, int slice)
    {
        float theta = 2.0f * Pi * (slice % RoundSlices) / RoundSlices;
        return new Float3(ring.R * Cos(theta), ring.Y, ring.R * Sin(theta));
    }

    /// A plane as a square `PlaneHalfExtent` across, about its point nearest the shape origin.
    private static bool PlaneTriangles(ShapeDesc desc, List<Float3> outTriangles)
    {
        float length = Length(desc.PlaneNormal);
        if (!(length > 0.0f) || !(desc.PlaneHalfExtent > 0.0f))
        {
            return false;
        }

        Float3 normal = desc.PlaneNormal * (1.0f / length);
        Float3 origin = normal * -desc.PlaneDistance;
        Float3 helper = (Abs(normal.Y) < 0.9f) ? new Float3(0, 1, 0) : new Float3(1, 0, 0);
        Float3 u = Normalized(Cross(helper, normal)) * desc.PlaneHalfExtent;
        Float3 v = Cross(normal, u);
        Float3 a = origin - u - v;
        Float3 b = origin + u - v;
        Float3 c = origin + u + v;
        Float3 d = origin - u + v;
        Float3 below = origin - normal; // the solid side
        AddOutward(outTriangles, a, b, c, below);
        AddOutward(outTriangles, a, c, d, below);
        return true;
    }

    /// A heightfield's cells, two triangles each, facing up; a triangle touching a sample with
    /// no surface is left out (a hole).
    private static bool HeightfieldTriangles(ShapeDesc desc, List<Float3> outTriangles)
    {
        int n = (int)desc.HeightSampleCount;
        if ((n < 2) || (desc.HeightSamples.Length < (n * n)))
        {
            return false;
        }

        float sx = desc.HeightWorldSize.X / (n - 1);
        float sz = desc.HeightWorldSize.Y / (n - 1);
        for (int z = 0; (z + 1) < n; z++)
        {
            for (int x = 0; (x + 1) < n; x++)
            {
                bool ha = Sample(desc, n, sx, sz, x, z, out Float3 a);
                bool hb = Sample(desc, n, sx, sz, x, z + 1, out Float3 b);
                bool hc = Sample(desc, n, sx, sz, x + 1, z + 1, out Float3 c);
                bool hd = Sample(desc, n, sx, sz, x + 1, z, out Float3 d);
                if (ha && hb && hc)
                {
                    outTriangles.Add(a);
                    outTriangles.Add(b);
                    outTriangles.Add(c);
                }

                if (ha && hc && hd)
                {
                    outTriangles.Add(a);
                    outTriangles.Add(c);
                    outTriangles.Add(d);
                }
            }
        }

        return true;
    }

    /// The sample at (x, z) placed over the grid; false when it has no surface.
    private static bool Sample(ShapeDesc desc, int n, float sx, float sz, int x, int z,
        out Float3 at)
    {
        float h = desc.HeightSamples.Span[(z * n) + x];
        at = new Float3((-desc.HeightWorldSize.X * 0.5f) + (sx * x), h,
            (-desc.HeightWorldSize.Y * 0.5f) + (sz * z));
        return h != ShapeDesc.NoCollisionHeight;
    }
}
