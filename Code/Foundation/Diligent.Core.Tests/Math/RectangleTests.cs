using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// Rectangles: contains, intersects, and Rectangle.Intersect.
public class RectangleTests
{
    [Fact]
    public void RectangleContainsAndIntersects()
    {
        Rectangle r = new Rectangle(0.0f, 0.0f, 4.0f, 2.0f);
        Assert.True(r.Contains(new Float2(2.0f, 1.0f)));
        Assert.False(r.Contains(new Float2(5.0f, 1.0f)));
        Assert.True(NearlyEqual(r.Center(), new Float2(2.0f, 1.0f)));

        Assert.True(r.Intersects(new Rectangle(3.0f, 1.0f, 2.0f, 2.0f)));
        Assert.False(r.Intersects(new Rectangle(10.0f, 10.0f, 1.0f, 1.0f)));
    }

    /// Contains is inclusive on all four edges. One inside point and one far outside would not
    /// tell, since a half-open rectangle passes those and differs here.
    [Fact]
    public void RectangleEdgesAreInclusive()
    {
        Rectangle r = new Rectangle(0.0f, 0.0f, 4.0f, 2.0f);
        Assert.True(r.Contains(new Float2(0.0f, 0.0f)));   // min corner
        Assert.True(r.Contains(new Float2(4.0f, 2.0f)));   // max corner
        Assert.True(r.Contains(new Float2(4.0f, 1.0f)));   // right edge
        Assert.True(r.Contains(new Float2(2.0f, 0.0f)));   // bottom edge
        Assert.False(r.Contains(new Float2(4.001f, 1.0f)));
        Assert.False(r.Contains(new Float2(-0.001f, 1.0f)));

        Assert.True(NearlyEqual(r.Min(), new Float2(0.0f, 0.0f)));
        Assert.True(NearlyEqual(r.Max(), new Float2(4.0f, 2.0f)));

        // Rectangles that share an edge intersect.
        Assert.True(r.Intersects(new Rectangle(4.0f, 0.0f, 1.0f, 2.0f)));
    }

    /// Rectangle.Intersect, the overlap rectangle.
    [Fact]
    public void RectangleIntersectComputesTheOverlap()
    {
        Rectangle a = new Rectangle(0.0f, 0.0f, 4.0f, 4.0f);

        // Partial overlap in both axes.
        Rectangle partial = Rectangle.Intersect(a, new Rectangle(2.0f, 1.0f, 4.0f, 2.0f));
        Assert.True(NearlyEqual(partial.X, 2.0f) && NearlyEqual(partial.Y, 1.0f));
        Assert.True(NearlyEqual(partial.Width, 2.0f) && NearlyEqual(partial.Height, 2.0f));

        // Order does not matter.
        Rectangle flipped = Rectangle.Intersect(new Rectangle(2.0f, 1.0f, 4.0f, 2.0f), a);
        Assert.True(
            NearlyEqual(flipped.X, partial.X) && NearlyEqual(flipped.Width, partial.Width));

        // One containing the other yields the inner rectangle.
        Rectangle inner = new Rectangle(1.0f, 1.0f, 2.0f, 2.0f);
        Rectangle contained = Rectangle.Intersect(a, inner);
        Assert.True(NearlyEqual(contained.X, 1.0f) && NearlyEqual(contained.Width, 2.0f));

        // Disjoint yields zero size rather than a negative one, on each axis independently:
        // overlapping in x but not y still has to come out empty.
        Rectangle disjoint = Rectangle.Intersect(a, new Rectangle(10.0f, 10.0f, 1.0f, 1.0f));
        Assert.Equal(0.0f, disjoint.Width);
        Assert.Equal(0.0f, disjoint.Height);

        Rectangle sameXOnly = Rectangle.Intersect(a, new Rectangle(1.0f, 10.0f, 2.0f, 1.0f));
        Assert.Equal(0.0f, sameXOnly.Height);

        // Touching along an edge overlaps in zero width, not negative.
        Rectangle touching = Rectangle.Intersect(a, new Rectangle(4.0f, 0.0f, 2.0f, 4.0f));
        Assert.Equal(0.0f, touching.Width);
        Assert.True(NearlyEqual(touching.Height, 4.0f));
    }
}
