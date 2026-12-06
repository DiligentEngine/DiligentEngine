using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// The path model: building one, walking it, and the queries over it.
public class PathTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    private static bool NearPoint(Float2 a, Float2 b, float epsilon = 0.01f) =>
        Near(a.X, b.X, epsilon) && Near(a.Y, b.Y, epsilon);

    [Fact]
    public void BoundsCoverEveryPoint()
    {
        Rectangle bounds = Square().GetBounds();
        Assert.Equal(0.0f, bounds.X);
        Assert.Equal(0.0f, bounds.Y);
        Assert.Equal(10.0f, bounds.Width);
        Assert.Equal(10.0f, bounds.Height);
    }

    /// An empty path has empty bounds rather than an inverted or infinite box.
    [Fact]
    public void AnEmptyPathHasEmptyBounds()
    {
        Path path = new Path();
        Rectangle bounds = path.GetBounds();
        Assert.Equal(0.0f, bounds.Width);
        Assert.Equal(0.0f, bounds.Height);
        Assert.Equal(0, path.CommandCount);
        Assert.Equal(0, path.SubPathCount);
    }

    /// The bounds cover the CONTROL points, so a curve's box is conservative rather than tight.
    /// That is what a cover quad and a culling test both want.
    [Fact]
    public void CurveBoundsAreConservative()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);

        // The curve never reaches y = 10; its control points do.
        builder.CubicTo(0, 10, 10, 10, 10, 0);

        // The control polygon, not the curve.
        Assert.Equal(10.0f, builder.ToPath().GetBounds().Height);
    }

    [Fact]
    public void ContainsAnswersInsideAndOutside()
    {
        Path path = Square();

        Assert.True(path.Contains(new Float2(5, 5), FillRule.NonZero));
        Assert.True(path.Contains(new Float2(5, 5), FillRule.EvenOdd));
        Assert.False(path.Contains(new Float2(15, 5), FillRule.NonZero));
        Assert.False(path.Contains(new Float2(-1, 5), FillRule.EvenOdd));
        Assert.False(path.Contains(new Float2(5, 20), FillRule.NonZero));
    }

    /// The two rules disagree about a hole, which is the entire reason both exist. Two squares
    /// wound the SAME way: even odd cancels them, non zero does not.
    [Fact]
    public void TheFillRulesDisagreeAboutAnOverlap()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(10, 0);
        builder.LineTo(10, 10);
        builder.LineTo(0, 10);
        builder.Close();
        builder.MoveTo(2, 2);
        builder.LineTo(8, 2);
        builder.LineTo(8, 8);
        builder.LineTo(2, 8);
        builder.Close();

        Path path = builder.ToPath();

        Assert.False(path.Contains(new Float2(5, 5), FillRule.EvenOdd), "two crossings cancel");
        Assert.True(path.Contains(new Float2(5, 5), FillRule.NonZero),
            "wound the same way, so it fills");

        // Between the two squares only the outer one contains the point, so both agree.
        Assert.True(path.Contains(new Float2(1, 5), FillRule.EvenOdd));
        Assert.True(path.Contains(new Float2(1, 5), FillRule.NonZero));
    }

    /// A point exactly on a horizontal ray through a vertex must be counted once, not twice or
    /// never. The asymmetric edge comparisons are what guarantee it.
    [Fact]
    public void APointLevelWithAVertexIsCountedOnce()
    {
        Path path = Square();

        Assert.True(path.Contains(new Float2(5, 0.0f), FillRule.NonZero),
            "on the bottom edge's level");
        Assert.False(path.Contains(new Float2(15, 0.0f), FillRule.NonZero),
            "and outside it horizontally");
    }

    /// A rule no member declares is refused rather than read as one of the two, since which one
    /// it would be decides whether a hole is a hole.
    [Fact]
    public void EveryDeclaredFillRuleIsAnswered()
    {
        Path path = Square();
        FillRule[] declared = Enum.GetValues<FillRule>();
        Assert.Equal(2, declared.Length);

        foreach (FillRule rule in declared)
        {
            Assert.True(path.Contains(new Float2(5, 5), rule), rule.ToString());
        }

        Assert.Throws<ArgumentOutOfRangeException>(
            () => path.Contains(new Float2(5, 5), (FillRule)99));
    }

    [Fact]
    public void SubPathsAreCountedByTheirMoves()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(1, 1);
        builder.MoveTo(5, 5);
        builder.LineTo(6, 6);
        builder.MoveTo(9, 9);

        Assert.Equal(3, builder.ToPath().SubPathCount);
    }

    [Fact]
    public void LengthAddsUpTheDrawnSegments()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(10, 0);
        builder.LineTo(10, 5);

        Assert.True(Near(builder.ToPath().GetLength(), 15.0f));
    }

    /// A Close contributes NOTHING to the length, so a closed shape measures the segments that
    /// were drawn rather than the implicit return.
    [Fact]
    public void ACloseAddsNoLength()
    {
        PathBuilder open = new PathBuilder();
        open.MoveTo(0, 0);
        open.LineTo(10, 0);

        PathBuilder closed = new PathBuilder();
        closed.MoveTo(0, 0);
        closed.LineTo(10, 0);
        closed.Close();

        Assert.True(Near(open.ToPath().GetLength(), closed.ToPath().GetLength()));
    }

    [Fact]
    public void PointAtDistanceWalksTheSegments()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(10, 0);
        builder.LineTo(10, 10);
        Path path = builder.ToPath();

        Assert.True(NearPoint(path.GetPointAtDistance(0.0f), new Float2(0, 0)));
        Assert.True(NearPoint(path.GetPointAtDistance(5.0f), new Float2(5, 0)));
        Assert.True(NearPoint(path.GetPointAtDistance(10.0f), new Float2(10, 0)), "the seam");
        Assert.True(NearPoint(path.GetPointAtDistance(15.0f), new Float2(10, 5)),
            "onto the next segment");
    }

    /// Past the end it is the last point, which is what a caller stepping a dash pattern wants
    /// rather than a wrap or an error.
    [Fact]
    public void PastTheEndIsTheLastPoint()
    {
        Assert.True(NearPoint(Square().GetPointAtDistance(9999.0f), new Float2(0, 10)));

        Path empty = new Path();
        Assert.Equal(Float2.Zero, empty.GetPointAtDistance(1.0f));
        Assert.Equal(new Float2(1, 0), empty.GetTangentAtDistance(1.0f));
    }

    [Fact]
    public void TangentAtDistanceFollowsTheDirectionOfTravel()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(10, 0);
        builder.LineTo(10, 10);
        Path path = builder.ToPath();

        Assert.True(NearPoint(path.GetTangentAtDistance(5.0f), new Float2(1, 0)));
        Assert.True(NearPoint(path.GetTangentAtDistance(15.0f), new Float2(0, 1)));
    }

    // ---- iteration ----

    [Fact]
    public void IterationYieldsEachCommandWithItsPoints()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(1, 1);
        builder.LineTo(2, 2);
        builder.QuadTo(3, 3, 4, 4);
        builder.CubicTo(5, 5, 6, 6, 7, 7);
        builder.Close();

        Path path = builder.ToPath();

        PathIterator iterator = path.GetIterator();
        List<PathCommand> commands = [];
        List<int> counts = [];
        List<Float2> starts = [];

        while (iterator.GetNext(out PathSegment segment))
        {
            commands.Add(segment.Command);
            counts.Add(segment.Points.Length);
            starts.Add(segment.StartPoint);
        }

        Assert.Equal(5, commands.Count);
        Assert.Equal(PathCommand.MoveTo, commands[0]);
        Assert.Equal(1, counts[0]);
        Assert.Equal(PathCommand.LineTo, commands[1]);
        Assert.Equal(1, counts[1]);
        Assert.Equal(PathCommand.QuadTo, commands[2]);
        Assert.Equal(2, counts[2]);
        Assert.Equal(PathCommand.CubicTo, commands[3]);
        Assert.Equal(3, counts[3]);
        Assert.Equal(PathCommand.Close, commands[4]);
        Assert.Equal(0, counts[4]); // a close carries no points

        // The start point is where the pen was, which is what every curve needs as its own first
        // point.
        Assert.True(NearPoint(starts[1], new Float2(1, 1)));
        Assert.True(NearPoint(starts[2], new Float2(2, 2)));
        Assert.True(NearPoint(starts[3], new Float2(4, 4)),
            "the quad's endpoint, not its control");
    }

    /// After a Close the pen is back at the subpath's start, so what follows continues from
    /// there.
    [Fact]
    public void ACloseReturnsThePenToTheSubPathStart()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(5, 5);
        builder.LineTo(9, 5);
        builder.Close();
        builder.LineTo(9, 9);

        Path path = builder.ToPath();

        PathIterator iterator = path.GetIterator();
        PathCommand lastCommand = PathCommand.MoveTo;
        Float2 lastStart = Float2.Zero;
        while (iterator.GetNext(out PathSegment segment))
        {
            lastCommand = segment.Command;
            lastStart = segment.StartPoint;
        }

        Assert.Equal(PathCommand.LineTo, lastCommand);
        Assert.True(NearPoint(lastStart, new Float2(5, 5)), "back where the subpath began");
    }

    /// A closed square from (0,0) to (10,10).
    private static Path Square()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(10, 0);
        builder.LineTo(10, 10);
        builder.LineTo(0, 10);
        builder.Close();
        return builder.ToPath();
    }
}
