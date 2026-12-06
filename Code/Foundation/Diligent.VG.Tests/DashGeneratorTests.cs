using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// Cutting a polyline into dashes.
public class DashGeneratorTests
{
    private static bool Near(float a, float b, float epsilon = 0.01f) => Abs(a - b) <= epsilon;

    [Fact]
    public void AnEvenPatternCutsALineIntoAlternatingDashes()
    {
        Float2[] points = [new Float2(0, 0), new Float2(100, 0)];
        float[] pattern = [10, 10];

        List<List<Float2>> dashes = Dash(points, false, pattern, 0.0f);

        Assert.Equal(5, dashes.Count); // a hundred units of ten on, ten off
        Assert.True(Near(TotalLength(dashes), 50.0f), "half the line is drawn");

        Assert.Equal(2, dashes[0].Count);
        Assert.True(Near(dashes[0][0].X, 0.0f));
        Assert.True(Near(dashes[0][1].X, 10.0f));
        Assert.True(Near(dashes[1][0].X, 20.0f), "the gap was skipped");
    }

    /// The offset is a PHASE into the pattern, which is what an animated marching ants effect
    /// steps.
    [Fact]
    public void TheOffsetShiftsThePattern()
    {
        Float2[] points = [new Float2(0, 0), new Float2(100, 0)];
        float[] pattern = [10, 10];

        List<List<Float2>> shifted = Dash(points, false, pattern, 5.0f);

        Assert.True(Near(shifted[0][0].X, 0.0f));
        Assert.True(Near(shifted[0][1].X, 5.0f), "the first dash is half consumed");
    }

    /// It wraps, so a caller can keep increasing the offset forever.
    [Fact]
    public void TheOffsetWrapsInBothDirections()
    {
        Float2[] points = [new Float2(0, 0), new Float2(100, 0)];
        float[] pattern = [10, 10];

        List<List<Float2>> forward = Dash(points, false, pattern, 25.0f);
        List<List<Float2>> backward = Dash(points, false, pattern, -15.0f);

        Assert.Equal(forward.Count, backward.Count);
        Assert.True(Near(TotalLength(forward), TotalLength(backward)));
    }

    /// A dash that spans a corner keeps going: the pattern measures along the polyline, not per
    /// edge.
    [Fact]
    public void ADashContinuesAroundACorner()
    {
        Float2[] points = [new Float2(0, 0), new Float2(10, 0), new Float2(10, 10)];
        float[] pattern = [15, 5];

        List<List<Float2>> dashes = Dash(points, false, pattern, 0.0f);

        Assert.Equal(3, dashes[0].Count); // the corner is a vertex of the dash
        Assert.True(Near(dashes[0][1].X, 10.0f));
        Assert.True(Near(dashes[0][1].Y, 0.0f));
        Assert.True(Near(dashes[0][2].Y, 5.0f), "and it carries on up the second edge");
    }

    /// A closed polyline walks one more edge than it has points, back to the first.
    [Fact]
    public void AClosedPolylineWalksItsFinalEdge()
    {
        Float2[] square =
            [new Float2(0, 0), new Float2(10, 0), new Float2(10, 10), new Float2(0, 10)];
        float[] pattern = [40, 40];

        List<List<Float2>> open = Dash(square, false, pattern, 0.0f);
        List<List<Float2>> closed = Dash(square, true, pattern, 0.0f);

        Assert.True(Near(TotalLength(open), 30.0f), "three edges");
        Assert.True(Near(TotalLength(closed), 40.0f), "four, including the closing one");
    }

    /// An ODD length pattern is walked TWICE, so its elements alternate meaning on the second
    /// pass: SVG says a dasharray of "10" is ten on and ten off, not a solid line in ten unit
    /// pieces.
    [Fact]
    public void AnOddPatternRepeatsToAnEvenOne()
    {
        Float2[] points = [new Float2(0, 0), new Float2(100, 0)];

        List<List<Float2>> single = Dash(points, false, [10], 0.0f);

        // The same as writing the doubled pattern out by hand, which is what it means.
        List<List<Float2>> doubled = Dash(points, false, [10, 10], 0.0f);

        Assert.True(Near(TotalLength(single), 50.0f), "half on, half off");
        Assert.True(Near(TotalLength(single), TotalLength(doubled)));
        Assert.Equal(single.Count, doubled.Count);
    }

    /// A three element pattern alternates the same way: `5 3 2` runs as `5 3 2 5 3 2`, so the five
    /// and the two are dashes on the first pass and the three is on the second.
    [Fact]
    public void AThreeElementPatternAlternatesOnTheSecondPass()
    {
        Float2[] points = [new Float2(0, 0), new Float2(100, 0)];

        List<List<Float2>> dashes = Dash(points, false, [5, 3, 2], 0.0f);
        List<List<Float2>> doubled = Dash(points, false, [5, 3, 2, 5, 3, 2], 0.0f);

        Assert.True(Near(TotalLength(dashes), TotalLength(doubled)));
        Assert.Equal(dashes.Count, doubled.Count);

        // Half the cycle is drawn: 5 + 2 + 3 of every 20.
        Assert.True(Near(TotalLength(dashes), 50.0f, 5.0f));
    }

    /// Degenerate inputs produce nothing rather than looping forever or faulting.
    [Fact]
    public void DegenerateInputsProduceNothing()
    {
        Float2[] single = [new Float2(0, 0)];
        Assert.Empty(Dash(single, false, [10, 10], 0.0f)); // one point is not a line

        Float2[] points = [new Float2(0, 0), new Float2(100, 0)];
        Assert.Empty(Dash(points, false, default, 0.0f)); // no pattern

        // An all zero pattern would consume nothing per step and never advance.
        Assert.Empty(Dash(points, false, [0, 0], 0.0f));
    }

    /// A zero length edge is skipped rather than dividing by its length.
    [Fact]
    public void AZeroLengthEdgeIsSkipped()
    {
        Float2[] points = [new Float2(0, 0), new Float2(0, 0), new Float2(100, 0)];
        float[] pattern = [10, 10];

        Assert.True(Near(TotalLength(Dash(points, false, pattern, 0.0f)), 50.0f));
    }

    private static List<List<Float2>> Dash(ReadOnlySpan<Float2> points, bool closed,
        ReadOnlySpan<float> pattern, float offset)
    {
        List<List<Float2>> output = [];
        DashGenerator.GenerateDashes(points, closed, pattern, offset, output);
        return output;
    }

    private static float TotalLength(List<List<Float2>> dashes)
    {
        float total = 0.0f;
        foreach (List<Float2> dash in dashes)
        {
            for (int i = 1; i < dash.Count; i++)
            {
                total += Distance(dash[i], dash[i - 1]);
            }
        }

        return total;
    }
}
