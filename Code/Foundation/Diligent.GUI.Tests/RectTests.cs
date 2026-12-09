using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// Rect: eepp's Rectf behaviour (Left/Top/Right/Bottom, contains, intersect), on x/y/w/h
/// storage.
public class RectTests
{
    [Fact]
    public void DefaultIsZero()
    {
        Rect r = new Rect();
        Assert.Equal(0.0f, r.X);
        Assert.Equal(0.0f, r.Y);
        Assert.Equal(0.0f, r.Width);
        Assert.Equal(0.0f, r.Height);
        Assert.True(r.IsEmpty);
    }

    [Fact]
    public void EdgesAndAccessors()
    {
        Rect r = new Rect(10.0f, 20.0f, 30.0f, 40.0f);
        Assert.Equal(10.0f, r.Left);
        Assert.Equal(20.0f, r.Top);
        Assert.Equal(40.0f, r.Right);
        Assert.Equal(60.0f, r.Bottom);
        Assert.Equal(new Float2(10.0f, 20.0f), r.Position);
        Assert.Equal(new Float2(30.0f, 40.0f), r.Size);
        Assert.Equal(new Float2(25.0f, 40.0f), r.Center);
        Assert.False(r.IsEmpty);
    }

    [Fact]
    public void FromLTRBMatchesEdges() =>
        Assert.Equal(new Rect(10.0f, 20.0f, 30.0f, 40.0f),
            Rect.FromLTRB(10.0f, 20.0f, 40.0f, 60.0f));

    [Fact]
    public void FromMinMax() =>
        Assert.Equal(new Rect(1.0f, 2.0f, 4.0f, 6.0f),
            Rect.FromMinMax(new Float2(1.0f, 2.0f), new Float2(5.0f, 8.0f)));

    [Fact]
    public void ContainsPoint()
    {
        Rect r = new Rect(0.0f, 0.0f, 100.0f, 50.0f);
        Assert.True(r.Contains(new Float2(50.0f, 25.0f)));
        Assert.True(r.Contains(new Float2(0.0f, 0.0f)), "edge inclusive");
        Assert.True(r.Contains(new Float2(100.0f, 50.0f)), "edge inclusive");
        Assert.False(r.Contains(new Float2(101.0f, 25.0f)));
        Assert.False(r.Contains(new Float2(50.0f, -1.0f)));
    }

    [Fact]
    public void ContainsRect()
    {
        Rect outer = new Rect(0.0f, 0.0f, 100.0f, 100.0f);
        Assert.True(outer.Contains(new Rect(10.0f, 10.0f, 20.0f, 20.0f)));
        Assert.False(outer.Contains(new Rect(90.0f, 90.0f, 20.0f, 20.0f)));
    }

    [Fact]
    public void Intersects()
    {
        Rect a = new Rect(0.0f, 0.0f, 50.0f, 50.0f);
        Assert.True(a.Intersects(new Rect(25.0f, 25.0f, 50.0f, 50.0f)));
        Assert.False(a.Intersects(new Rect(60.0f, 0.0f, 10.0f, 10.0f)));
        Assert.False(a.Intersects(new Rect(50.0f, 0.0f, 10.0f, 10.0f)),
            "touching, not overlapping");
    }

    [Fact]
    public void IntersectOverlap() =>
        Assert.Equal(new Rect(25.0f, 25.0f, 25.0f, 25.0f),
            Rect.Intersect(new Rect(0.0f, 0.0f, 50.0f, 50.0f),
                new Rect(25.0f, 25.0f, 50.0f, 50.0f)));

    [Fact]
    public void IntersectDisjointIsEmpty() =>
        Assert.True(Rect.Intersect(new Rect(0.0f, 0.0f, 10.0f, 10.0f),
            new Rect(100.0f, 100.0f, 10.0f, 10.0f)).IsEmpty);

    [Fact]
    public void MergeUnion() =>
        Assert.Equal(new Rect(0.0f, 0.0f, 30.0f, 15.0f),
            Rect.Merge(new Rect(0.0f, 0.0f, 10.0f, 10.0f),
                new Rect(20.0f, 5.0f, 10.0f, 10.0f)));

    [Fact]
    public void RectangleRoundTrip()
    {
        Rect r = new Rect(3.0f, 4.0f, 5.0f, 6.0f);
        Rectangle cr = r.ToRectangle();
        Assert.Equal(3.0f, cr.X);
        Assert.Equal(5.0f, cr.Width);
        Assert.Equal(r, Rect.FromRectangle(cr));
    }
}
