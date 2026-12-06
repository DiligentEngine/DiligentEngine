using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.SVG.Tests;

/// Parsing path data.
public class SVGPathParserTests
{
    [Fact]
    public void AbsoluteCommandsPlacePointsWhereTheySay()
    {
        Path path = Parse("M 10 20 L 30 40");

        Assert.Equal(2, path.CommandCount);
        Assert.True(NearPoint(path.Points[0], new Float2(10, 20)));
        Assert.True(NearPoint(path.Points[1], new Float2(30, 40)));
    }

    /// A lower case command is RELATIVE to where the pen is.
    [Fact]
    public void RelativeCommandsAccumulate()
    {
        Path path = Parse("m 10 20 l 5 5 l 5 5");

        Assert.True(NearPoint(path.Points[0], new Float2(10, 20)));
        Assert.True(NearPoint(path.Points[1], new Float2(15, 25)));
        Assert.True(NearPoint(path.Points[2], new Float2(20, 30)));
    }

    /// A bare number repeats the previous command, which is how a polyline is written with one
    /// letter.
    [Fact]
    public void ABareNumberRepeatsTheCommand()
    {
        Path path = Parse("M 0 0 L 10 0 20 0 30 0");

        Assert.Equal(3, CountOf(path, PathCommand.LineTo));
        Assert.True(NearPoint(path.Points[3], new Float2(30, 0)));
    }

    /// Except after a MOVE, which repeats as a LINE. Without that, a triangle written as one M
    /// with three pairs would be three disconnected moves.
    [Fact]
    public void ARepeatAfterAMoveIsALine()
    {
        Path path = Parse("M 0 0 10 0 10 10");

        Assert.Equal(1, CountOf(path, PathCommand.MoveTo));
        Assert.Equal(2, CountOf(path, PathCommand.LineTo));

        Path relative = Parse("m 0 0 10 0 10 10");
        Assert.Equal(1, CountOf(relative, PathCommand.MoveTo));
        Assert.Equal(2, CountOf(relative, PathCommand.LineTo));
        Assert.True(NearPoint(relative.Points[2], new Float2(20, 10)),
            "and it stays relative");
    }

    /// Horizontal and vertical each take ONE number and keep the other coordinate.
    [Fact]
    public void HorizontalAndVerticalKeepTheOtherAxis()
    {
        Path path = Parse("M 10 20 H 50 V 60");

        Assert.True(NearPoint(path.Points[1], new Float2(50, 20)), "the Y stayed");
        Assert.True(NearPoint(path.Points[2], new Float2(50, 60)), "and then the X");

        Path relative = Parse("M 10 20 h 5 v 5");
        Assert.True(NearPoint(relative.Points[1], new Float2(15, 20)));
        Assert.True(NearPoint(relative.Points[2], new Float2(15, 25)));
    }

    [Fact]
    public void CurvesTakeTheirControlPoints()
    {
        Path cubic = Parse("M 0 0 C 1 2 3 4 5 6");
        Assert.Equal(1, CountOf(cubic, PathCommand.CubicTo));
        Assert.True(NearPoint(cubic.Points[1], new Float2(1, 2)));
        Assert.True(NearPoint(cubic.Points[2], new Float2(3, 4)));
        Assert.True(NearPoint(cubic.Points[3], new Float2(5, 6)));

        Path quadratic = Parse("M 0 0 Q 1 2 3 4");
        Assert.Equal(1, CountOf(quadratic, PathCommand.QuadTo));
        Assert.True(NearPoint(quadratic.Points[1], new Float2(1, 2)));
        Assert.True(NearPoint(quadratic.Points[2], new Float2(3, 4)));
    }

    /// A smooth cubic REFLECTS the previous control point through the current point, which is what
    /// makes the join tangent continuous.
    [Fact]
    public void ASmoothCubicReflectsThePreviousControl()
    {
        Path path = Parse("M 0 0 C 1 1 2 2 3 3 S 5 5 6 6");

        // The cubic ended at (3,3) with its last control at (2,2), so the reflection is (4,4).
        Assert.True(NearPoint(path.Points[4], new Float2(4, 4)),
            "reflected through the endpoint");
        Assert.True(NearPoint(path.Points[5], new Float2(5, 5)));
    }

    /// After something that was NOT a cubic there is nothing to reflect, so the control sits on
    /// the current point and the curve starts straight.
    [Fact]
    public void ASmoothCubicAfterALineStartsStraight()
    {
        Path path = Parse("M 0 0 L 3 3 S 5 5 6 6");
        Assert.True(NearPoint(path.Points[2], new Float2(3, 3)),
            "the current point, not a reflection");
    }

    [Fact]
    public void ASmoothQuadraticReflectsToo()
    {
        Path path = Parse("M 0 0 Q 1 1 2 2 T 4 4");

        // The quadratic's control was (1,1) and it ended at (2,2), so the reflection is (3,3).
        Assert.True(NearPoint(path.Points[3], new Float2(3, 3)));

        Path afterLine = Parse("M 0 0 L 2 2 T 4 4");
        Assert.True(NearPoint(afterLine.Points[2], new Float2(2, 2)), "nothing to reflect");
    }

    /// An arc becomes cubics, so nothing downstream needs an arc case.
    [Fact]
    public void AnArcBecomesCubics()
    {
        Path path = Parse("M 0 0 A 10 10 0 0 1 10 10");

        Assert.True(CountOf(path, PathCommand.CubicTo) > 0);
        Assert.True(NearPoint(path.Points[path.PointCount - 1], new Float2(10, 10), 0.01f));
    }

    /// The arc flags are SINGLE DIGITS with no separator required, which is why they are scanned
    /// rather than parsed as numbers.
    [Fact]
    public void ArcFlagsNeedNoSeparator()
    {
        Path spaced = Parse("M 0 0 A 10 10 0 0 1 10 10");

        // The two flags and the following coordinate run together.
        Path packed = Parse("M 0 0 A 10 10 0 0110 10");

        Assert.Equal(spaced.CommandCount, packed.CommandCount);
        Assert.True(NearPoint(packed.Points[packed.PointCount - 1], new Float2(10, 10), 0.01f));
    }

    [Fact]
    public void CloseReturnsThePenToTheSubPathStart()
    {
        Path path = Parse("M 10 10 L 20 10 L 20 20 Z L 30 30");

        Assert.Equal(1, CountOf(path, PathCommand.Close));

        // The last segment's start point, kept rather than the segment itself: a PathSegment
        // borrows a span of the path's points, so it cannot outlive the walk that produced it.
        Float2 lastStart = Float2.Zero;
        PathIterator iterator = path.GetIterator();
        while (iterator.GetNext(out PathSegment segment))
        {
            lastStart = segment.StartPoint;
        }

        Assert.True(NearPoint(lastStart, new Float2(10, 10)), "back where the subpath began");
    }

    /// Separators are flexible: commas, spaces, newlines, or nothing at all between a sign and the
    /// previous number.
    [Theory]
    [InlineData("M 0 0 L 10 20")]
    [InlineData("M0 0L10 20")]
    [InlineData("M 0,0 L 10,20")]
    [InlineData("M0,0L10,20")]
    [InlineData("M 0 0\nL 10 20")]
    [InlineData("M 0 0 L 10 20 ")]
    [InlineData("M0 0L10,20")]
    public void SeparatorsAreFlexible(string data)
    {
        Path path = Parse(data);
        Assert.True(NearPoint(path.Points[1], new Float2(10, 20)), $"'{data}'");
    }

    /// A negative number needs no separator before it: the sign ends the previous token.
    [Fact]
    public void ANegativeSignSeparatesNumbers()
    {
        Path path = Parse("M0 0L-10-20");
        Assert.True(NearPoint(path.Points[1], new Float2(-10, -20)));
    }

    [Fact]
    public void FractionalAndExponentialNumbersParse()
    {
        Path path = Parse("M 0.5 .25 L 1e2 -1.5e1");
        Assert.True(NearPoint(path.Points[0], new Float2(0.5f, 0.25f)));
        Assert.True(NearPoint(path.Points[1], new Float2(100, -15)));
    }

    [Fact]
    public void AnEmptyPathParsesToNothing()
    {
        Assert.Equal(0, Parse("").CommandCount);
        Assert.Equal(0, Parse("   \n\t ").CommandCount);
    }

    /// Malformed data FAILS rather than producing a partial shape, which would draw something the
    /// file never described.
    [Theory]
    [InlineData("M")]
    [InlineData("M 10")]
    [InlineData("L 10 20 30")]
    [InlineData("X 10 20")]
    [InlineData("M 0 0 C 1 2 3")]
    [InlineData("M 0 0 A 10 10 0 5 1 10 10")]
    [InlineData("M 0 0 Q 1 2")]
    public void MalformedDataFails(string data)
    {
        PathBuilder builder = new PathBuilder();
        Assert.True(SVGPathParser.Parse(data, builder).IsError, $"'{data}' should not parse");
    }

    /// A number after Z is an error, never a loop. It repeated Close, which reads nothing, so the
    /// parser never moved on and the load hung.
    [Theory]
    [InlineData("M 0 0 L 10 0 Z 5")]
    [InlineData("M 0 0 L 10 0 z 5 5")]
    [InlineData("5 5")]
    public void ANumberAfterCloseIsAnError(string data)
    {
        PathBuilder builder = new PathBuilder();
        Assert.True(SVGPathParser.Parse(data, builder).IsError, $"'{data}' should not parse");
    }

    /// Closing and going on with a new command is fine.
    [Fact]
    public void ClosingAndStartingAgainIsFine() =>
        Assert.Equal(2, CountOf(Parse("M 0 0 L 10 0 Z M 1 1 L 2 2 Z"), PathCommand.Close));

    /// A real path: several subpaths, mixed cases, and every command kind.
    [Fact]
    public void AMixedPathParsesEndToEnd()
    {
        Path path = Parse("M10,10 h30 v30 h-30 z M60,10 c5,0 5,10 0,10 s-5,10 0,10 Z");

        Assert.Equal(2, CountOf(path, PathCommand.MoveTo));
        Assert.Equal(2, CountOf(path, PathCommand.Close));
        Assert.Equal(3, CountOf(path, PathCommand.LineTo));
        Assert.Equal(2, CountOf(path, PathCommand.CubicTo));
        Assert.Equal(2, path.SubPathCount);
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    private static bool NearPoint(Float2 a, Float2 b, float epsilon = 0.001f)
        => Near(a.X, b.X, epsilon) && Near(a.Y, b.Y, epsilon);

    private static Path Parse(string data)
    {
        PathBuilder builder = new PathBuilder();
        Assert.True(SVGPathParser.Parse(data, builder).IsOk, $"'{data}' did not parse");
        return builder.ToPath();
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
}
