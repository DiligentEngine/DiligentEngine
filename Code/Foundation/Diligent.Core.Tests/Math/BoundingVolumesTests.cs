using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// The cross-type bounding volume tests that do not belong to a single type: AABB against planes
/// and spheres, TransformAABB, GetCorners, and the ContainmentType forms.
public class BoundingVolumesTests
{
    [Fact]
    public void ApproxHelpers()
    {
        Assert.True(ApproxZero(0.0f));
        Assert.True(ApproxZero(1.0e-8f));
        Assert.False(ApproxZero(1.0e-6f));
        Assert.True(ApproxNonZero(1.0e-6f));
        Assert.False(ApproxNonZero(1.0e-8f));

        // Exact equality counts as greater; otherwise it needs a real gap AND the order.
        Assert.True(ApproxGreater(1.0f, 1.0f));
        Assert.True(ApproxGreater(2.0f, 1.0f));
        Assert.False(ApproxGreater(1.0f, 2.0f));

        // Greater, but by less than the tolerance, does not count. This has to be tried at a small
        // magnitude: the next float above 1.0 is about 1.19e-7 away, which is already larger than
        // the 1e-7 tolerance, so at magnitude 1 the case cannot be expressed at all. At 1e-3 the
        // spacing is about 1.2e-10 and a 1e-8 gap is real.
        Assert.NotEqual(0.001f, 0.001f + 1.0e-8f);
        Assert.False(ApproxGreater(0.001f + 1.0e-8f, 0.001f));

        // A gap above the tolerance does count.
        Assert.True(ApproxGreater(0.001f + 1.0e-6f, 0.001f));
    }

    [Fact]
    public void ClampVecIsComponentWise()
    {
        Float3 lo = new Float3(-1.0f, -1.0f, -1.0f);
        Float3 hi = new Float3(1.0f, 1.0f, 1.0f);

        Assert.True(NearlyEqual(ClampVec(new Float3(0.0f, 0.0f, 0.0f), lo, hi), Float3.Zero));
        Assert.True(NearlyEqual(
            ClampVec(new Float3(5.0f, -5.0f, 0.5f), lo, hi), new Float3(1.0f, -1.0f, 0.5f)));
    }

    [Fact]
    public void BoxAgainstPlane()
    {
        AABB b = new AABB(new Float3(-1.0f, -1.0f, -1.0f), new Float3(1.0f, 1.0f, 1.0f));

        // A plane well below, normal up: the box is entirely in front.
        Assert.Equal(
            PlaneIntersectionType.Front,
            Intersects(b, Plane.FromPointNormal(new Float3(0.0f, -5.0f, 0.0f), Float3.UnitY)));

        // Well above: entirely behind.
        Assert.Equal(
            PlaneIntersectionType.Back,
            Intersects(b, Plane.FromPointNormal(new Float3(0.0f, 5.0f, 0.0f), Float3.UnitY)));

        // Through the middle: straddling.
        Assert.Equal(
            PlaneIntersectionType.Intersecting,
            Intersects(b, Plane.FromPointNormal(Float3.Zero, Float3.UnitY)));

        // A diagonal normal exercises the per-axis corner selection rather than one axis.
        Plane diagonal = Plane.FromPointNormal(
            new Float3(2.0f, 2.0f, 2.0f), Normalized(new Float3(1.0f, 1.0f, 1.0f)));
        Assert.Equal(PlaneIntersectionType.Back, Intersects(b, diagonal));
    }

    /// The per-axis corner selection is invisible on a symmetric box: swapping min for max on an
    /// axis gives the same answer when the box is centred on the origin. This uses an asymmetric
    /// box and a normal dominated by that axis, where picking the wrong corner changes the verdict.
    [Fact]
    public void BoxAgainstPlanePicksThePerAxisCorner()
    {
        // Far from the origin on x, and thin, so the two candidate corners are far apart relative
        // to the plane's distance.
        AABB b = new AABB(new Float3(10.0f, -1.0f, -1.0f), new Float3(20.0f, 1.0f, 1.0f));

        // A plane at x = 15 with normal +X cuts the box, and only the correct corner pair reports
        // that.
        Plane cutting = Plane.FromPointNormal(new Float3(15.0f, 0.0f, 0.0f), Float3.UnitX);
        Assert.Equal(PlaneIntersectionType.Intersecting, Intersects(b, cutting));

        // Just clear of the near face: the whole box is in front.
        Plane beforeIt = Plane.FromPointNormal(new Float3(9.0f, 0.0f, 0.0f), Float3.UnitX);
        Assert.Equal(PlaneIntersectionType.Front, Intersects(b, beforeIt));

        // Just clear of the far face: the whole box is behind.
        Plane afterIt = Plane.FromPointNormal(new Float3(21.0f, 0.0f, 0.0f), Float3.UnitX);
        Assert.Equal(PlaneIntersectionType.Back, Intersects(b, afterIt));

        // And with the normal reversed, front and back swap.
        Plane reversed = Plane.FromPointNormal(new Float3(9.0f, 0.0f, 0.0f), -Float3.UnitX);
        Assert.Equal(PlaneIntersectionType.Back, Intersects(b, reversed));
    }

    [Fact]
    public void BoxAgainstSphere()
    {
        AABB b = new AABB(new Float3(-1.0f, -1.0f, -1.0f), new Float3(1.0f, 1.0f, 1.0f));

        Assert.True(Intersects(b, new BoundingSphere(Float3.Zero, 0.5f)));
        Assert.True(Intersects(b, new BoundingSphere(new Float3(2.0f, 0.0f, 0.0f), 1.5f)));
        Assert.False(Intersects(b, new BoundingSphere(new Float3(5.0f, 0.0f, 0.0f), 1.0f)));

        // Exactly touching counts.
        Assert.True(Intersects(b, new BoundingSphere(new Float3(2.0f, 0.0f, 0.0f), 1.0f)));

        // The argument order does not matter.
        Assert.True(Intersects(new BoundingSphere(Float3.Zero, 0.5f), b));

        // A sphere nearest a corner rather than a face is what the clamp is for: it sits sqrt(3)
        // from the corner along the diagonal, so a per-axis test would be wrong.
        BoundingSphere cornerward = new BoundingSphere(new Float3(2.0f, 2.0f, 2.0f), 1.0f);
        Assert.False(Intersects(b, cornerward));
        Assert.True(Intersects(b, new BoundingSphere(new Float3(2.0f, 2.0f, 2.0f), 1.8f)));
    }

    [Fact]
    public void ContainmentTypeForms()
    {
        AABB b = new AABB(new Float3(-2.0f, -2.0f, -2.0f), new Float3(2.0f, 2.0f, 2.0f));

        Assert.Equal(ContainmentType.Contains, ContainsCT(b, Float3.Zero));
        Assert.Equal(ContainmentType.Disjoint, ContainsCT(b, new Float3(5.0f, 0.0f, 0.0f)));

        Assert.Equal(
            ContainmentType.Contains, ContainsCT(b, new BoundingSphere(Float3.Zero, 0.5f)));
        Assert.Equal(
            ContainmentType.Intersects,
            ContainsCT(b, new BoundingSphere(new Float3(1.9f, 0.0f, 0.0f), 0.5f)));
        Assert.Equal(
            ContainmentType.Disjoint,
            ContainsCT(b, new BoundingSphere(new Float3(10.0f, 0.0f, 0.0f), 0.5f)));

        Assert.Equal(
            ContainmentType.Contains,
            ContainsCT(b, new AABB(
                new Float3(-1.0f, -1.0f, -1.0f), new Float3(1.0f, 1.0f, 1.0f))));
        Assert.Equal(
            ContainmentType.Intersects,
            ContainsCT(b, new AABB(
                new Float3(1.0f, 1.0f, 1.0f), new Float3(5.0f, 5.0f, 5.0f))));
        Assert.Equal(
            ContainmentType.Disjoint,
            ContainsCT(b, new AABB(
                new Float3(10.0f, 10.0f, 10.0f), new Float3(12.0f, 12.0f, 12.0f))));
    }

    [Fact]
    public void SphereContainsBox()
    {
        AABB b = new AABB(new Float3(-1.0f, -1.0f, -1.0f), new Float3(1.0f, 1.0f, 1.0f));

        // A sphere enclosing every corner, which are at distance sqrt(3).
        Assert.Equal(
            ContainmentType.Contains, Contains(new BoundingSphere(Float3.Zero, 2.0f), b));

        // One reaching the faces but not the corners.
        Assert.Equal(
            ContainmentType.Intersects, Contains(new BoundingSphere(Float3.Zero, 1.2f), b));

        // One nowhere near.
        Assert.Equal(
            ContainmentType.Disjoint,
            Contains(new BoundingSphere(new Float3(10.0f, 0.0f, 0.0f), 1.0f), b));
    }

    [Fact]
    public void CornersAndSphereBox()
    {
        AABB b = new AABB(new Float3(-1.0f, -2.0f, -3.0f), new Float3(1.0f, 2.0f, 3.0f));
        Span<Float3> corners = stackalloc Float3[8];
        GetCorners(b, corners);

        // The order: index 0 is (min.X, max.Y, max.Z), index 7 is all min.
        Assert.True(NearlyEqual(corners[0], new Float3(-1.0f, 2.0f, 3.0f)));
        Assert.True(NearlyEqual(corners[7], new Float3(-1.0f, -2.0f, -3.0f)));
        Assert.True(NearlyEqual(corners[1], new Float3(1.0f, 2.0f, 3.0f)));

        // All eight are distinct and inside the box.
        for (int i = 0; i < 8; i++)
        {
            Assert.True(b.Contains(corners[i]));
            for (int j = i + 1; j < 8; j++)
            {
                Assert.NotEqual(corners[i], corners[j]);
            }
        }

        // A sphere's bounding box is the cube around it.
        AABB fromSphere = BoundingBoxFromSphere(
            new BoundingSphere(new Float3(1.0f, 2.0f, 3.0f), 2.0f));
        Assert.True(NearlyEqual(fromSphere.Min, new Float3(-1.0f, 0.0f, 1.0f)));
        Assert.True(NearlyEqual(fromSphere.Max, new Float3(3.0f, 4.0f, 5.0f)));
    }

    [Fact]
    public void TransformAABBFollowsTranslationAndScale()
    {
        AABB b = new AABB(new Float3(-1.0f, -1.0f, -1.0f), new Float3(1.0f, 1.0f, 1.0f));

        AABB translated = TransformAABB(b, Float4x4.Translation(new Float3(10.0f, 0.0f, 0.0f)));
        Assert.True(NearlyEqual(translated.Min, new Float3(9.0f, -1.0f, -1.0f)));
        Assert.True(NearlyEqual(translated.Max, new Float3(11.0f, 1.0f, 1.0f)));

        AABB scaled = TransformAABB(b, Float4x4.Scale(new Float3(2.0f, 3.0f, 4.0f)));
        Assert.True(NearlyEqual(scaled.Min, new Float3(-2.0f, -3.0f, -4.0f)));
        Assert.True(NearlyEqual(scaled.Max, new Float3(2.0f, 3.0f, 4.0f)));
    }

    /// Rotating an axis-aligned box gives a larger axis-aligned box, because the result must
    /// enclose the rotated original. 45 degrees about Z grows the x and y extent by sqrt(2) and
    /// leaves z alone, which the absolute row sums are what produce.
    [Fact]
    public void TransformAABBGrowsUnderRotation()
    {
        AABB b = new AABB(new Float3(-1.0f, -1.0f, -1.0f), new Float3(1.0f, 1.0f, 1.0f));
        AABB rotated = TransformAABB(b, Float4x4.RotationZ(DegreesToRadians(45.0f)));

        float root2 = Sqrt(2.0f);
        Assert.True(NearlyEqual(rotated.Max.X, root2, 1.0e-4f));
        Assert.True(NearlyEqual(rotated.Max.Y, root2, 1.0e-4f));
        Assert.True(NearlyEqual(rotated.Max.Z, 1.0f, 1.0e-4f));

        // A quarter turn maps the box onto itself, so the bound does not grow.
        AABB quarter = TransformAABB(b, Float4x4.RotationZ(DegreesToRadians(90.0f)));
        Assert.True(NearlyEqual(quarter.Max, new Float3(1.0f, 1.0f, 1.0f), 1.0e-4f));

        // The result always encloses the transformed corners.
        Float4x4 m = Float4x4.RotationZ(DegreesToRadians(30.0f))
            * Float4x4.Translation(new Float3(5.0f, 0.0f, 0.0f));
        AABB general = TransformAABB(b, m);
        Span<Float3> corners = stackalloc Float3[8];
        GetCorners(b, corners);
        for (int i = 0; i < 8; i++)
        {
            Assert.True(general.Contains(TransformPoint(corners[i], m)));
        }
    }
}
