using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// Ear clipping, and the fan fast path for convex polygons.
public class TriangulatorTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    /// Positive counter clockwise, negative clockwise. Everything downstream reads the sign, so
    /// this is the thing that must not drift.
    [Fact]
    public void TheAreaSignFollowsTheWinding()
    {
        Float2[] counterClockwise =
            [new Float2(0, 0), new Float2(10, 0), new Float2(10, 10), new Float2(0, 10)];
        Assert.True(Near(Triangulator.PolygonArea(counterClockwise), 100.0f));

        Float2[] clockwise =
            [new Float2(0, 10), new Float2(10, 10), new Float2(10, 0), new Float2(0, 0)];
        Assert.True(Near(Triangulator.PolygonArea(clockwise), -100.0f));
    }

    /// The boundary counts as inside: a vertex sitting exactly on an ear's edge still blocks the
    /// clip, because cutting it would strand that vertex outside.
    [Fact]
    public void PointInTriangleIncludesTheBoundary()
    {
        Float2 a = new Float2(0, 0);
        Float2 b = new Float2(10, 0);
        Float2 c = new Float2(0, 10);

        Assert.True(Triangulator.PointInTriangle(new Float2(1, 1), a, b, c));
        Assert.True(Triangulator.PointInTriangle(new Float2(5, 0), a, b, c), "on an edge");
        Assert.True(Triangulator.PointInTriangle(a, a, b, c), "on a vertex");
        Assert.False(Triangulator.PointInTriangle(new Float2(6, 6), a, b, c));
        Assert.False(Triangulator.PointInTriangle(new Float2(-1, 1), a, b, c));
    }

    [Fact]
    public void AConvexPolygonBecomesAFan()
    {
        Float2[] square =
            [new Float2(0, 0), new Float2(10, 0), new Float2(10, 10), new Float2(0, 10)];
        List<uint> indices = [];
        Triangulator.Triangulate(square, FillRule.NonZero, indices);

        Assert.Equal(6, indices.Count); // four points, two triangles
        Assert.True(Near(TriangulatedArea(square, indices), 100.0f), "the whole square, once");
    }

    /// Whatever the input winding, the triangles come out facing the same way. Otherwise half the
    /// shapes in a scene would be backface culled.
    [Fact]
    public void TheOutputWindingIsConsistentWhicheverWayTheInputWound()
    {
        Float2[] counterClockwise =
            [new Float2(0, 0), new Float2(10, 0), new Float2(10, 10), new Float2(0, 10)];
        Float2[] clockwise =
            [new Float2(0, 10), new Float2(10, 10), new Float2(10, 0), new Float2(0, 0)];

        List<uint> a = [];
        Triangulator.Triangulate(counterClockwise, FillRule.NonZero, a);
        List<uint> b = [];
        Triangulator.Triangulate(clockwise, FillRule.NonZero, b);

        Assert.True(TriangulatedArea(counterClockwise, a) > 0.0f);
        Assert.True(TriangulatedArea(clockwise, b) > 0.0f, "reversed back to match");
    }

    /// A concave polygon takes the ear clipping path and still covers exactly its own area.
    [Fact]
    public void AConcavePolygonIsFullyCovered()
    {
        // An L shape: area 100 minus the 25 bitten out of the corner.
        Float2[] shape =
        [
            new Float2(0, 0), new Float2(10, 0), new Float2(10, 5), new Float2(5, 5),
            new Float2(5, 10), new Float2(0, 10),
        ];

        List<uint> indices = [];
        Triangulator.Triangulate(shape, FillRule.NonZero, indices);

        Assert.Equal(12, indices.Count); // six points, four triangles
        Assert.True(Near(TriangulatedArea(shape, indices), 75.0f));
    }

    /// A deeply concave shape still resolves rather than falling back to the fan.
    [Fact]
    public void AStarIsTriangulatedWithoutOverlap()
    {
        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildStar(new Float2(0, 0), 10, 4, 5, builder);

        List<FlattenedSubPath> subPaths = [];
        PathFlattener.Flatten(builder.ToPath(), 0.25f, subPaths);

        ReadOnlySpan<Float2> points = CollectionsMarshal.AsSpan(subPaths[0].Points);
        List<uint> indices = [];
        Triangulator.Triangulate(points, FillRule.NonZero, indices);

        Assert.Equal((points.Length - 2) * 3, indices.Count); // n minus two triangles
        float expected = Abs(Triangulator.PolygonArea(points));
        Assert.True(Near(Abs(TriangulatedArea(points, indices)), expected, 0.1f));
    }

    /// Fewer than three points is not a polygon.
    [Fact]
    public void ADegenerateContourProducesNoTriangles()
    {
        List<uint> indices = [];
        Triangulator.Triangulate([new Float2(0, 0), new Float2(1, 1)], FillRule.NonZero, indices);
        Assert.Empty(indices);

        Triangulator.Triangulate(default, FillRule.NonZero, indices);
        Assert.Empty(indices);
    }

    /// A self intersecting polygon has no valid ear decomposition. It must still terminate and
    /// produce something bounded rather than looping or dropping the shape.
    [Fact]
    public void ASelfIntersectingPolygonStillTerminates()
    {
        // A bowtie: the two edges cross in the middle.
        Float2[] bowtie =
            [new Float2(0, 0), new Float2(10, 10), new Float2(10, 0), new Float2(0, 10)];

        List<uint> indices = [];
        Triangulator.Triangulate(bowtie, FillRule.NonZero, indices);

        Assert.NotEmpty(indices); // the shape is not dropped
        Assert.True(indices.Count <= (bowtie.Length - 2) * 3);
        foreach (uint index in indices)
        {
            Assert.True(index < (uint)bowtie.Length, "every index is in range");
        }
    }

    /// The base index offsets everything, so several contours can share one vertex buffer.
    [Fact]
    public void TheBaseIndexOffsetsEveryIndex()
    {
        Float2[] square =
            [new Float2(0, 0), new Float2(10, 0), new Float2(10, 10), new Float2(0, 10)];

        List<uint> indices = [];
        Triangulator.Triangulate(square, FillRule.NonZero, indices, 100);

        foreach (uint index in indices)
        {
            Assert.True(index is >= 100 and < 104);
        }
    }

    // ---- holes ----

    /// A hole is bridged into the outer contour, so the merged result covers the outer area minus
    /// the hole's.
    [Fact]
    public void AHoleIsCutOutOfTheOuterContour()
    {
        Float2[] outer =
            [new Float2(0, 0), new Float2(20, 0), new Float2(20, 20), new Float2(0, 20)];

        // Wound the other way, which is how a hole states that it is one.
        Float2[] hole =
            [new Float2(5, 5), new Float2(5, 15), new Float2(15, 15), new Float2(15, 5)];
        ReadOnlyMemory<Float2>[] holes = [hole];

        List<uint> indices = [];
        List<Float2> merged = [];
        Triangulator.TriangulateWithHoles(outer, holes, FillRule.EvenOdd, indices, merged);

        Assert.NotEmpty(indices);

        // Bridging INTRODUCES vertices: the corridor visits two points twice.
        Assert.True(merged.Count > (outer.Length + hole.Length));

        float area = Abs(TriangulatedArea(CollectionsMarshal.AsSpan(merged), indices));
        Assert.True(Near(area, 300.0f, 1.0f), "four hundred less the hundred cut out");
    }

    /// With no holes it is the plain path, and the merged vertices are just the contour.
    [Fact]
    public void NoHolesIsThePlainPath()
    {
        Float2[] outer =
            [new Float2(0, 0), new Float2(10, 0), new Float2(10, 10), new Float2(0, 10)];

        List<uint> indices = [];
        List<Float2> merged = [];
        Triangulator.TriangulateWithHoles(outer, default, FillRule.NonZero, indices, merged);

        Assert.Equal(outer.Length, merged.Count);
        Assert.True(Near(Abs(TriangulatedArea(CollectionsMarshal.AsSpan(merged), indices)),
            100.0f));
    }

    /// Several holes each get their own bridge, cut rightmost first so a later one still has an
    /// unbroken path out.
    [Fact]
    public void SeveralHolesAreEachBridged()
    {
        Float2[] outer =
            [new Float2(0, 0), new Float2(30, 0), new Float2(30, 20), new Float2(0, 20)];
        Float2[] left =
            [new Float2(2, 5), new Float2(2, 15), new Float2(8, 15), new Float2(8, 5)];
        Float2[] right =
            [new Float2(20, 5), new Float2(20, 15), new Float2(28, 15), new Float2(28, 5)];
        ReadOnlyMemory<Float2>[] holes = [left, right];

        List<uint> indices = [];
        List<Float2> merged = [];
        Triangulator.TriangulateWithHoles(outer, holes, FillRule.EvenOdd, indices, merged);

        Assert.NotEmpty(indices);
        float area = Abs(TriangulatedArea(CollectionsMarshal.AsSpan(merged), indices));
        Assert.True(Near(area, 600.0f - 60.0f - 80.0f, 2.0f));
    }

    /// A contour too small to be a polygon is refused before anything is merged.
    [Fact]
    public void ADegenerateOuterContourIsRefused()
    {
        List<uint> indices = [];
        List<Float2> merged = [];
        Triangulator.TriangulateWithHoles([new Float2(0, 0), new Float2(1, 1)], default,
            FillRule.NonZero, indices, merged);

        Assert.Empty(indices);
        Assert.Empty(merged);
    }

    /// The signed area of the triangles an index list describes.
    private static float TriangulatedArea(ReadOnlySpan<Float2> contour, List<uint> indices)
    {
        float total = 0.0f;
        for (int i = 0; i < indices.Count; i += 3)
        {
            Float2 a = contour[(int)indices[i]];
            Float2 b = contour[(int)indices[i + 1]];
            Float2 c = contour[(int)indices[i + 2]];
            total += (((b.X - a.X) * (c.Y - a.Y)) - ((c.X - a.X) * (b.Y - a.Y))) * 0.5f;
        }

        return total;
    }
}
