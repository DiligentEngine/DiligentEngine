using System;
using Diligent.Core;
using Xunit;

namespace Diligent.VG.Tests;

/// Building a path, and the two rules that keep a malformed one from reaching the tessellator.
public class PathBuilderTests
{
    /// A drawing command before the pen has been placed IMPLIES a move to the origin. Dropping it
    /// instead would produce a shape silently missing an edge.
    [Fact]
    public void ADrawBeforeAMoveImpliesOne()
    {
        PathBuilder builder = new PathBuilder();
        builder.LineTo(10, 10);

        Path path = builder.ToPath();

        Assert.Equal(2, path.CommandCount);
        Assert.Equal(PathCommand.MoveTo, path.Commands[0]);
        Assert.Equal(Float2.Zero, path.Points[0]);
        Assert.Equal(PathCommand.LineTo, path.Commands[1]);
    }

    /// Every drawing command carries the same rule.
    [Fact]
    public void EveryDrawCommandImpliesAMove()
    {
        Action<PathBuilder>[] draws =
        [
            b => b.LineTo(1, 1),
            b => b.QuadTo(1, 1, 2, 2),
            b => b.CubicTo(1, 1, 2, 2, 3, 3),
            b => b.ArcTo(5, 5, 0, false, true, 5, 5),
        ];

        foreach (Action<PathBuilder> draw in draws)
        {
            PathBuilder builder = new PathBuilder();
            draw(builder);

            Path path = builder.ToPath();
            Assert.Equal(PathCommand.MoveTo, path.Commands[0]);
        }
    }

    /// A Close before any move does NOTHING: there is no subpath to close, and emitting one leaves
    /// a command the iterator cannot place.
    [Fact]
    public void ACloseBeforeAnyMoveDoesNothing()
    {
        PathBuilder builder = new PathBuilder();
        builder.Close();

        Assert.Equal(0, builder.ToPath().CommandCount);
    }

    [Fact]
    public void ThePenFollowsWhatWasDrawn()
    {
        PathBuilder builder = new PathBuilder();
        Assert.Equal(Float2.Zero, builder.CurrentPoint);

        builder.MoveTo(3, 4);
        Assert.Equal(new Float2(3, 4), builder.CurrentPoint);

        builder.LineTo(5, 6);
        Assert.Equal(new Float2(5, 6), builder.CurrentPoint);

        builder.QuadTo(7, 7, 8, 9);
        Assert.Equal(new Float2(8, 9), builder.CurrentPoint); // the endpoint, not the control

        builder.CubicTo(1, 1, 2, 2, 10, 11);
        Assert.Equal(new Float2(10, 11), builder.CurrentPoint);

        builder.Close();
        Assert.Equal(new Float2(3, 4), builder.CurrentPoint); // back to the subpath start
    }

    /// An arc is stored as the cubics that approximate it, so nothing downstream needs an arc case
    /// at all.
    [Fact]
    public void AnArcBecomesCubics()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.ArcTo(10, 10, 0, false, true, 10, 10);

        Path path = builder.ToPath();

        Assert.True(CountOf(path, PathCommand.CubicTo) > 0);
        Assert.Equal(1, CountOf(path, PathCommand.MoveTo));
        Assert.Equal(new Float2(10, 10), builder.CurrentPoint); // the pen lands where asked
    }

    /// An arc that produces nothing still leaves the pen where the caller said, because the
    /// position comes from the argument rather than from the last emitted point.
    [Fact]
    public void ADegenerateArcStillMovesThePen()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(5, 5);
        builder.ArcTo(10, 10, 0, false, true, 5, 5);

        Assert.Equal(new Float2(5, 5), builder.CurrentPoint);
        Assert.Equal(0, CountOf(builder.ToPath(), PathCommand.CubicTo)); // nothing to draw
    }

    /// Building a path leaves the builder usable, so one builder can emit a family of related
    /// paths.
    [Fact]
    public void BuildingDoesNotConsumeTheBuilder()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(1, 0);

        Path first = builder.ToPath();

        builder.LineTo(2, 0);
        Path second = builder.ToPath();

        Assert.Equal(2, first.CommandCount); // the first path did not grow
        Assert.Equal(3, second.CommandCount);
    }

    [Fact]
    public void ClearingResetsEverything()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(5, 5);
        builder.LineTo(9, 9);
        builder.Clear();

        Assert.Equal(0, builder.CommandCount);
        Assert.Equal(Float2.Zero, builder.CurrentPoint);

        // And the move state is reset too, so the next draw implies its own move.
        builder.LineTo(1, 1);
        Assert.Equal(PathCommand.MoveTo, builder.ToPath().Commands[0]);
    }

    [Fact]
    public void ThePointOverloadsMatchTheComponentOnes()
    {
        PathBuilder byComponent = new PathBuilder();
        byComponent.MoveTo(1, 2);
        byComponent.LineTo(3, 4);
        byComponent.QuadTo(5, 6, 7, 8);
        byComponent.CubicTo(9, 10, 11, 12, 13, 14);
        Path first = byComponent.ToPath();

        PathBuilder byPoint = new PathBuilder();
        byPoint.MoveTo(new Float2(1, 2));
        byPoint.LineTo(new Float2(3, 4));
        byPoint.QuadTo(new Float2(5, 6), new Float2(7, 8));
        byPoint.CubicTo(new Float2(9, 10), new Float2(11, 12), new Float2(13, 14));
        Path second = byPoint.ToPath();

        Assert.Equal(first.PointCount, second.PointCount);
        for (int i = 0; i < first.PointCount; i++)
        {
            Assert.Equal(first.Points[i], second.Points[i]);
        }
    }

    /// A path minted twice from the same builder is still two different paths, which is what the
    /// tessellation cache keys on.
    [Fact]
    public void EveryPathGetsItsOwnInstanceId()
    {
        PathBuilder builder = new PathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(1, 1);

        Path first = builder.ToPath();
        Path second = builder.ToPath();

        Assert.NotEqual(0u, first.InstanceId);
        Assert.NotEqual(first.InstanceId, second.InstanceId);
        Assert.NotEqual(first.InstanceId, new Path().InstanceId);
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
