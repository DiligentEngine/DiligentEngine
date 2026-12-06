using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// Reducing a path to polylines, and the deduplication that keeps degenerate edges out of the
/// tessellators.
public class PathFlattenerTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    [Fact]
    public void EachMoveStartsANewSubPath()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(10, 0);
        builder.MoveTo(0, 10);
        builder.LineTo(10, 10);

        List<FlattenedSubPath> subPaths = Flatten(builder.ToPath());

        Assert.Equal(2, subPaths.Count);
        Assert.Equal(2, subPaths[0].Points.Count);
        Assert.Equal(2, subPaths[1].Points.Count);
        Assert.False(subPaths[0].IsClosed);
    }

    [Fact]
    public void AClosedPathIsMarkedClosed()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(10, 0);
        builder.LineTo(10, 10);
        builder.Close();

        List<FlattenedSubPath> subPaths = Flatten(builder.ToPath());

        Assert.Single(subPaths);
        Assert.True(subPaths[0].IsClosed);

        // The closing edge is implied rather than stored, so the first point is not repeated at
        // the end.
        Assert.Equal(3, subPaths[0].Points.Count);
    }

    /// A path that draws back to where it started AND closes must not keep the repeat: a zero
    /// length closing edge has no normal, and a stroke built on one gets a spike.
    [Fact]
    public void AnExplicitReturnToTheStartIsNotRepeated()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(10, 0);
        builder.LineTo(10, 10);
        builder.LineTo(0, 0);
        builder.Close();

        List<FlattenedSubPath> subPaths = Flatten(builder.ToPath());

        Assert.Equal(3, subPaths[0].Points.Count); // the duplicate closing point is dropped
    }

    /// Repeated identical points are dropped, whatever produced them.
    [Fact]
    public void CoincidentPointsAreDropped()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(10, 0);
        builder.LineTo(10, 0);
        builder.LineTo(10, 0);
        builder.LineTo(10, 10);

        List<FlattenedSubPath> subPaths = Flatten(builder.ToPath());

        Assert.Equal(3, subPaths[0].Points.Count);
    }

    /// Flattening a curve appends the start of each span, so the point where the previous segment
    /// ended repeats. The deduplication is what removes it.
    [Fact]
    public void ACurveDoesNotRepeatTheSeamPoint()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(10, 0);
        builder.CubicTo(15, 0, 20, 5, 20, 10);

        List<FlattenedSubPath> subPaths = Flatten(builder.ToPath());

        List<Float2> points = subPaths[0].Points;
        for (int i = 1; i < points.Count; i++)
        {
            Assert.True(Distance(points[i], points[i - 1]) > 0.005f, "no zero length edge");
        }
    }

    /// A tighter tolerance buys more points, which is the contract the tessellator passes through
    /// from its caller.
    [Fact]
    public void ATighterToleranceProducesMorePoints()
    {
        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildCircle(new Float2(0, 0), 100, builder);
        Path path = builder.ToPath();

        List<FlattenedSubPath> coarse = Flatten(path, 4.0f);
        List<FlattenedSubPath> fine = Flatten(path, 0.05f);

        Assert.True(fine[0].Points.Count > coarse[0].Points.Count);
    }

    /// A flattened circle stays on the circle: every point is at the radius, which is the end to
    /// end check that the shape, the curve math and the flattener all agree.
    [Fact]
    public void AFlattenedCircleStaysOnTheCircle()
    {
        PathBuilder builder = new PathBuilder();
        ShapeBuilder.BuildCircle(new Float2(0, 0), 50, builder);

        List<FlattenedSubPath> subPaths = Flatten(builder.ToPath(), 0.1f);

        Assert.True(subPaths[0].IsClosed);
        foreach (Float2 point in subPaths[0].Points)
        {
            Assert.True(Near(Length(point), 50.0f, 0.5f));
        }
    }

    /// A path with no move at all flattens to nothing rather than faulting on a null subpath.
    [Fact]
    public void AnEmptyPathFlattensToNothing()
    {
        Assert.Empty(Flatten(new Path()));
    }

    private static List<FlattenedSubPath> Flatten(Path path, float tolerance = 0.25f)
    {
        List<FlattenedSubPath> output = [];
        PathFlattener.Flatten(path, tolerance, output);
        return output;
    }
}
