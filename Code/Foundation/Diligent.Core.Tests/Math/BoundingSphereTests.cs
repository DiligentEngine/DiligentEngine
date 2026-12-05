using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// BoundingSphere.
public class BoundingSphereTests
{
    [Fact]
    public void ContainsAndPlaneSide()
    {
        BoundingSphere s = new BoundingSphere(Float3.Zero, 2.0f);
        Assert.Equal(ContainmentType.Contains, s.Contains(Float3.Zero));
        Assert.Equal(ContainmentType.Contains, s.Contains(new Float3(1.0f, 0.0f, 0.0f)));
        Assert.Equal(ContainmentType.Disjoint, s.Contains(new Float3(3.0f, 0.0f, 0.0f)));

        // The test is strict, so a point exactly on the surface is not contained.
        Assert.Equal(ContainmentType.Disjoint, s.Contains(new Float3(2.0f, 0.0f, 0.0f)));

        // A plane well clear on the normal side leaves the sphere in front.
        Plane plane = Plane.FromPointNormal(new Float3(0.0f, -5.0f, 0.0f), Float3.UnitY);
        Assert.Equal(PlaneIntersectionType.Front, s.Intersects(plane));

        // Well clear on the other side puts it behind.
        Plane above = Plane.FromPointNormal(new Float3(0.0f, 5.0f, 0.0f), Float3.UnitY);
        Assert.Equal(PlaneIntersectionType.Back, s.Intersects(above));

        // Through the middle it straddles.
        Plane through = Plane.FromPointNormal(Float3.Zero, Float3.UnitY);
        Assert.Equal(PlaneIntersectionType.Intersecting, s.Intersects(through));

        // Exactly tangent counts as intersecting, since the test is not strict there.
        Plane tangent = Plane.FromPointNormal(new Float3(0.0f, 2.0f, 0.0f), Float3.UnitY);
        Assert.Equal(-2.0f, tangent.SignedDistance(s.Center));
        Assert.Equal(PlaneIntersectionType.Intersecting, s.Intersects(tangent));
    }

    [Fact]
    public void MergeEnclosesBoth()
    {
        BoundingSphere a = new BoundingSphere(new Float3(-1.0f, 0.0f, 0.0f), 1.0f);
        BoundingSphere b = new BoundingSphere(new Float3(1.0f, 0.0f, 0.0f), 1.0f);
        BoundingSphere m = BoundingSphere.Merge(a, b);

        // Spanning -2..2 on x, so centred at the origin with radius 2.
        Assert.True(NearlyEqual(m.Center, Float3.Zero, 1.0e-4f));
        Assert.True(NearlyEqual(m.Radius, 2.0f, 1.0e-4f));

        // The result encloses both originals.
        Assert.Equal(ContainmentType.Contains, Contains(m, a));
        Assert.Equal(ContainmentType.Contains, Contains(m, b));
    }

    /// When one sphere already swallows the other, Merge returns the larger untouched rather than
    /// growing it. Both orders are checked, since the two early exits are separate branches.
    [Fact]
    public void MergeWithAContainedSphereReturnsTheLarger()
    {
        BoundingSphere big = new BoundingSphere(Float3.Zero, 10.0f);
        BoundingSphere small = new BoundingSphere(new Float3(1.0f, 0.0f, 0.0f), 1.0f);

        BoundingSphere m1 = BoundingSphere.Merge(big, small);
        Assert.True(NearlyEqual(m1.Radius, 10.0f));
        Assert.True(NearlyEqual(m1.Center, big.Center));

        BoundingSphere m2 = BoundingSphere.Merge(small, big);
        Assert.True(NearlyEqual(m2.Radius, 10.0f));
        Assert.True(NearlyEqual(m2.Center, big.Center));

        // Concentric and identical is one degenerate case, where the distance is zero.
        BoundingSphere same = BoundingSphere.Merge(big, big);
        Assert.True(NearlyEqual(same.Radius, 10.0f));

        // Concentric with DIFFERENT radii is the case the first shortcut exists for. Identical
        // radii are caught by the second one, so only this reaches the first, and without it the
        // general formula divides by a zero distance and yields NaN.
        BoundingSphere concentric = BoundingSphere.Merge(
            big, new BoundingSphere(Float3.Zero, 1.0f));
        Assert.False(float.IsNaN(concentric.Radius));
        Assert.True(NearlyEqual(concentric.Radius, 10.0f));
        Assert.True(NearlyEqual(concentric.Center, Float3.Zero));

        BoundingSphere concentricFlipped = BoundingSphere.Merge(
            new BoundingSphere(Float3.Zero, 1.0f), big);
        Assert.True(NearlyEqual(concentricFlipped.Radius, 10.0f));
    }

    [Fact]
    public void FromPointsEnclosesThemAll()
    {
        ReadOnlySpan<Float3> pts =
        [
            new Float3(-5.0f, 0.0f, 0.0f), new Float3(5.0f, 0.0f, 0.0f),
            new Float3(0.0f, -3.0f, 0.0f), new Float3(0.0f, 3.0f, 0.0f),
            new Float3(0.0f, 0.0f, -1.0f), new Float3(0.0f, 0.0f, 1.0f),
        ];

        BoundingSphere s = BoundingSphere.FromPoints(pts);

        // Every point is inside, allowing for the surface being exclusive.
        foreach (Float3 p in pts)
        {
            Assert.True(LengthSquared(p - s.Center) <= (s.Radius * s.Radius) + 1.0e-3f);
        }

        // X is the widest spread, so the sphere is driven by it.
        Assert.True(s.Radius >= 5.0f - 1.0e-3f);

        // Empty gives a zero sphere rather than reading past the end.
        Assert.Equal(0.0f, BoundingSphere.FromPoints(ReadOnlySpan<Float3>.Empty).Radius);
    }

    /// FromPoints picks its starting axis from the widest spread, so a point set that is widest in
    /// Y or Z takes a different branch from one widest in X.
    [Fact]
    public void FromPointsHandlesEachDominantAxis()
    {
        ReadOnlySpan<Float3> wideY =
        [
            new Float3(0.0f, -8.0f, 0.0f), new Float3(0.0f, 8.0f, 0.0f),
            new Float3(-1.0f, 0.0f, 0.0f), new Float3(1.0f, 0.0f, 0.0f),
        ];
        ReadOnlySpan<Float3> wideZ =
        [
            new Float3(0.0f, 0.0f, -8.0f), new Float3(0.0f, 0.0f, 8.0f),
            new Float3(-1.0f, 0.0f, 0.0f), new Float3(1.0f, 0.0f, 0.0f),
        ];

        BoundingSphere sy = BoundingSphere.FromPoints(wideY);
        Assert.True(sy.Radius >= 8.0f - 1.0e-3f);
        foreach (Float3 p in wideY)
        {
            Assert.True(LengthSquared(p - sy.Center) <= (sy.Radius * sy.Radius) + 1.0e-3f);
        }

        BoundingSphere sz = BoundingSphere.FromPoints(wideZ);
        Assert.True(sz.Radius >= 8.0f - 1.0e-3f);
        foreach (Float3 p in wideZ)
        {
            Assert.True(LengthSquared(p - sz.Center) <= (sz.Radius * sz.Radius) + 1.0e-3f);
        }
    }

    [Fact]
    public void ExpandGrowsOnlyWhenNeeded()
    {
        BoundingSphere s = new BoundingSphere(Float3.Zero, 1.0f);

        // A point already inside changes nothing.
        s.Expand(new Float3(0.5f, 0.0f, 0.0f));
        Assert.True(NearlyEqual(s.Radius, 1.0f));
        Assert.True(NearlyEqual(s.Center, Float3.Zero));

        // A point outside grows the sphere just enough to reach it.
        s.Expand(new Float3(3.0f, 0.0f, 0.0f));
        Assert.True(s.Radius >= 2.0f - 1.0e-4f);
        Assert.True(LengthSquared(new Float3(3.0f, 0.0f, 0.0f) - s.Center)
            <= (s.Radius * s.Radius) + 1.0e-3f);

        // And the original extent is still enclosed.
        Assert.True(LengthSquared(new Float3(-1.0f, 0.0f, 0.0f) - s.Center)
            <= (s.Radius * s.Radius) + 1.0e-3f);
    }

    [Fact]
    public void SphereAgainstSphere()
    {
        BoundingSphere a = new BoundingSphere(Float3.Zero, 2.0f);

        Assert.True(Intersects(a, new BoundingSphere(new Float3(3.0f, 0.0f, 0.0f), 2.0f)));
        Assert.False(Intersects(a, new BoundingSphere(new Float3(10.0f, 0.0f, 0.0f), 2.0f)));

        // Exactly touching counts as intersecting.
        Assert.True(Intersects(a, new BoundingSphere(new Float3(4.0f, 0.0f, 0.0f), 2.0f)));

        Assert.Equal(
            ContainmentType.Contains, Contains(a, new BoundingSphere(Float3.Zero, 1.0f)));
        Assert.Equal(
            ContainmentType.Intersects,
            Contains(a, new BoundingSphere(new Float3(3.0f, 0.0f, 0.0f), 2.0f)));
        Assert.Equal(
            ContainmentType.Disjoint,
            Contains(a, new BoundingSphere(new Float3(10.0f, 0.0f, 0.0f), 1.0f)));
    }
}
