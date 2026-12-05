using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// Axis-aligned bounding boxes: contains, expand, merge.
public class AABBTests
{
    [Fact]
    public void AabbContainsExpandMerge()
    {
        AABB bounds = new AABB(
            new Float3(0.0f, 0.0f, 0.0f), new Float3(2.0f, 2.0f, 2.0f));
        Assert.True(bounds.Contains(new Float3(1.0f, 1.0f, 1.0f)));
        Assert.False(bounds.Contains(new Float3(3.0f, 1.0f, 1.0f)));
        Assert.True(NearlyEqual(bounds.Center(), new Float3(1.0f, 1.0f, 1.0f)));
        Assert.True(NearlyEqual(bounds.Extents(), new Float3(1.0f, 1.0f, 1.0f)));

        // Built from points, via Empty and Expand.
        AABB grown = AABB.Empty();
        Assert.False(grown.IsValid());
        grown.Expand(new Float3(-1.0f, 0.0f, 5.0f));
        grown.Expand(new Float3(3.0f, 4.0f, -2.0f));
        Assert.True(grown.IsValid());
        Assert.True(NearlyEqual(grown.Min, new Float3(-1.0f, 0.0f, -2.0f)));
        Assert.True(NearlyEqual(grown.Max, new Float3(3.0f, 4.0f, 5.0f)));

        AABB a = new AABB(new Float3(0.0f, 0.0f, 0.0f), new Float3(1.0f, 1.0f, 1.0f));
        AABB b = new AABB(new Float3(2.0f, 2.0f, 2.0f), new Float3(3.0f, 3.0f, 3.0f));
        Assert.False(a.Intersects(b));

        AABB m = Merge(a, b);
        Assert.True(NearlyEqual(m.Min, Float3.Zero));
        Assert.True(NearlyEqual(m.Max, new Float3(3.0f, 3.0f, 3.0f)));
        Assert.True(m.Intersects(a));
    }

    /// Containment and intersection are inclusive at the boundary. A point well inside and one
    /// well outside would not tell, since a strict comparison also passes those.
    [Fact]
    public void AabbBoundariesAreInclusive()
    {
        AABB bounds = new AABB(Float3.Zero, new Float3(2.0f, 2.0f, 2.0f));
        Assert.True(bounds.Contains(Float3.Zero));                          // the min corner
        Assert.True(bounds.Contains(new Float3(2.0f, 2.0f, 2.0f)));         // the max corner
        Assert.True(bounds.Contains(new Float3(0.0f, 1.0f, 2.0f)));         // on two faces

        // Boxes that merely touch do intersect.
        AABB touching = new AABB(
            new Float3(2.0f, 0.0f, 0.0f), new Float3(4.0f, 2.0f, 2.0f));
        Assert.True(bounds.Intersects(touching));
        Assert.True(touching.Intersects(bounds));

        // Separated on a single axis is enough to miss.
        AABB apart = new AABB(
            new Float3(2.001f, 0.0f, 0.0f), new Float3(4.0f, 2.0f, 2.0f));
        Assert.False(bounds.Intersects(apart));
    }

    [Fact]
    public void AabbSizeAndFromCenterExtents()
    {
        AABB bounds = AABB.FromCenterExtents(
            new Float3(1.0f, 2.0f, 3.0f), new Float3(0.5f, 1.0f, 1.5f));
        Assert.True(NearlyEqual(bounds.Min, new Float3(0.5f, 1.0f, 1.5f)));
        Assert.True(NearlyEqual(bounds.Max, new Float3(1.5f, 3.0f, 4.5f)));
        Assert.True(NearlyEqual(bounds.Center(), new Float3(1.0f, 2.0f, 3.0f)));
        Assert.True(NearlyEqual(bounds.Size(), new Float3(1.0f, 2.0f, 3.0f)));
        Assert.True(NearlyEqual(bounds.Extents(), new Float3(0.5f, 1.0f, 1.5f)));

        // Size is twice the extents, which is the pair most easily confused.
        Assert.True(NearlyEqual(bounds.Size(), bounds.Extents() * 2.0f));
    }

    /// Merging with an Empty bounds has to leave the other bounds alone, which is what makes
    /// Empty's inverted bounds work as an accumulator seed.
    [Fact]
    public void MergingWithEmptyIsIdentity()
    {
        AABB real = new AABB(
            new Float3(-1.0f, -2.0f, -3.0f), new Float3(4.0f, 5.0f, 6.0f));
        AABB merged = Merge(AABB.Empty(), real);
        Assert.True(NearlyEqual(merged.Min, real.Min));
        Assert.True(NearlyEqual(merged.Max, real.Max));
    }
}
