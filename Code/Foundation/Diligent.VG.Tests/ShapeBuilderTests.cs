using System;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// The common shapes, and the clamping that keeps a rounded rectangle from folding through
/// itself.
public class ShapeBuilderTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    [Fact]
    public void ARoundedRectHasFourCornerArcs()
    {
        Path path = Build(b => ShapeBuilder.BuildRoundedRect(new Rectangle(0, 0, 100, 50),
            new CornerRadii(10.0f), b));

        Assert.Equal(4, CountOf(path, PathCommand.CubicTo)); // one per corner
        Assert.Equal(4, CountOf(path, PathCommand.LineTo)); // one per edge
        Assert.Equal(1, CountOf(path, PathCommand.Close));
    }

    /// A zero radius corner is a plain corner: no arc is emitted for it at all.
    [Fact]
    public void ZeroRadiusCornersEmitNoArcs()
    {
        Path square = Build(b => ShapeBuilder.BuildRoundedRect(new Rectangle(0, 0, 100, 50),
            new CornerRadii(0.0f), b));
        Assert.Equal(0, CountOf(square, PathCommand.CubicTo));

        Path mixed = Build(b => ShapeBuilder.BuildRoundedRect(new Rectangle(0, 0, 100, 50),
            new CornerRadii(10, 0, 10, 0), b));
        Assert.Equal(2, CountOf(mixed, PathCommand.CubicTo)); // only the rounded corners
    }

    /// A radius larger than half the smaller side is CLAMPED. Two radii that together exceed a
    /// side would otherwise cross, folding the shape through itself.
    [Fact]
    public void AnOversizedRadiusIsClampedToTheShape()
    {
        Path path = Build(b => ShapeBuilder.BuildRoundedRect(new Rectangle(0, 0, 100, 20),
            new CornerRadii(999.0f), b));

        Rectangle bounds = path.GetBounds();
        Assert.True(Near(bounds.X, 0.0f));
        Assert.True(Near(bounds.Y, 0.0f));
        Assert.True(bounds.Width <= 100.01f, "no control point escapes the rectangle");
        Assert.True(bounds.Height <= 20.01f);
        Assert.Equal(4, CountOf(path, PathCommand.CubicTo));
    }

    [Fact]
    public void ACircleIsFourCubics()
    {
        Path path = Build(b => ShapeBuilder.BuildCircle(new Float2(50, 50), 25, b));

        Assert.Equal(1, CountOf(path, PathCommand.MoveTo));
        Assert.Equal(4, CountOf(path, PathCommand.CubicTo)); // one per quadrant
        Assert.Equal(1, CountOf(path, PathCommand.Close));

        Rectangle bounds = path.GetBounds();
        Assert.True(Near(bounds.Width, 50.0f));
        Assert.True(Near(bounds.Height, 50.0f));
    }

    /// The circle actually passes through its quadrant points, which is what the control offset
    /// is chosen for.
    [Fact]
    public void ACirclePassesThroughItsQuadrants()
    {
        Path path = Build(b => ShapeBuilder.BuildCircle(new Float2(0, 0), 10, b));

        Assert.True(path.Contains(new Float2(0, 0), FillRule.NonZero), "the centre is inside");
        Assert.True(path.Contains(new Float2(9, 0), FillRule.NonZero));
        Assert.False(path.Contains(new Float2(11, 0), FillRule.NonZero));

        // The corner of the bounding box is outside a circle, which a square would fail.
        Assert.False(path.Contains(new Float2(9.5f, 9.5f), FillRule.NonZero));
    }

    [Fact]
    public void AnEllipseIsFourCubicsOfDifferentRadii()
    {
        Path path = Build(b => ShapeBuilder.BuildEllipse(new Float2(0, 0), 30, 10, b));

        Assert.Equal(4, CountOf(path, PathCommand.CubicTo));
        Rectangle bounds = path.GetBounds();
        Assert.True(Near(bounds.Width, 60.0f));
        Assert.True(Near(bounds.Height, 20.0f));
    }

    /// A polygon of N sides is one move and N minus one lines: the last edge is the Close.
    [Fact]
    public void APolygonClosesItsLastEdgeImplicitly()
    {
        Path hexagon = Build(b => ShapeBuilder.BuildRegularPolygon(new Float2(0, 0), 10, 6, b));

        Assert.Equal(1, CountOf(hexagon, PathCommand.MoveTo));
        Assert.Equal(5, CountOf(hexagon, PathCommand.LineTo));
        Assert.Equal(1, CountOf(hexagon, PathCommand.Close));

        Path triangle = Build(b => ShapeBuilder.BuildRegularPolygon(new Float2(0, 0), 10, 3, b));
        Assert.Equal(2, CountOf(triangle, PathCommand.LineTo));
    }

    /// It starts at the TOP, so an even sided polygon rests on a flat side.
    [Fact]
    public void APolygonStartsAtTheTop()
    {
        Path path = Build(b => ShapeBuilder.BuildRegularPolygon(new Float2(0, 0), 10, 6, b));

        Assert.True(Near(path.Points[0].X, 0.0f));
        Assert.True(Near(path.Points[0].Y, -10.0f), "straight up from the centre");
    }

    /// Fewer than three sides is not a polygon, and emits nothing rather than a degenerate shape
    /// the tessellator would have to reject later.
    [Fact]
    public void ADegeneratePolygonEmitsNothing()
    {
        foreach (int sides in new[] { 2, 1, 0, -1 })
        {
            Path path = Build(b => ShapeBuilder.BuildRegularPolygon(new Float2(0, 0), 10, sides,
                b));
            Assert.Equal(0, path.CommandCount);
        }
    }

    /// A star has twice as many vertices as points, alternating between the two radii.
    [Fact]
    public void AStarAlternatesItsTwoRadii()
    {
        Path path = Build(b => ShapeBuilder.BuildStar(new Float2(0, 0), 10, 4, 5, b));

        Assert.Equal(1, CountOf(path, PathCommand.MoveTo));
        Assert.Equal(9, CountOf(path, PathCommand.LineTo)); // ten vertices, the last closed

        // Even indices sit on the outer radius, odd ones on the inner.
        for (int i = 0; i < path.PointCount; i++)
        {
            float radius = Length(path.Points[i]);
            Assert.True(Near(radius, ((i % 2) == 0) ? 10.0f : 4.0f));
        }
    }

    [Fact]
    public void ADegenerateStarEmitsNothing()
    {
        Path path = Build(b => ShapeBuilder.BuildStar(new Float2(0, 0), 10, 4, 2, b));
        Assert.Equal(0, path.CommandCount);
    }

    private static int CountOf(Path path, PathCommand wanted)
    {
        int count = 0;
        foreach (PathCommand command in path.Commands)
        {
            if (command == wanted)
            {
                count++;
            }
        }

        return count;
    }

    private static Path Build(Action<PathBuilder> build)
    {
        PathBuilder builder = new PathBuilder();
        build(builder);
        return builder.ToPath();
    }
}
