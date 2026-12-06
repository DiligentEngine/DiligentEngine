using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// Bezier evaluation, measurement, and flattening.
public class CurveUtilsTests
{
    private static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    private static bool NearPoint(Float2 a, Float2 b, float epsilon = 0.001f) =>
        Near(a.X, b.X, epsilon) && Near(a.Y, b.Y, epsilon);

    [Fact]
    public void ACurvePassesThroughItsEndpoints()
    {
        Float2 p0 = new Float2(0, 0);
        Float2 p1 = new Float2(1, 2);
        Float2 p2 = new Float2(3, 0);
        Float2 p3 = new Float2(4, 2);

        Assert.True(NearPoint(CurveUtils.QuadraticPointAt(p0, p1, p2, 0.0f), p0));
        Assert.True(NearPoint(CurveUtils.QuadraticPointAt(p0, p1, p2, 1.0f), p2));
        Assert.True(NearPoint(CurveUtils.CubicPointAt(p0, p1, p2, p3, 0.0f), p0));
        Assert.True(NearPoint(CurveUtils.CubicPointAt(p0, p1, p2, p3, 1.0f), p3));
    }

    /// A curve whose control points are collinear IS the line, which is the case the flattener
    /// has to recognise immediately.
    [Fact]
    public void ACollinearCurveIsItsChord()
    {
        Float2 p0 = new Float2(0, 0);
        Float2 p3 = new Float2(6, 0);

        Assert.True(NearPoint(
            CurveUtils.QuadraticPointAt(p0, new Float2(3, 0), p3, 0.5f), new Float2(3, 0)));
        Assert.True(NearPoint(
            CurveUtils.CubicPointAt(p0, new Float2(2, 0), new Float2(4, 0), p3, 0.5f),
            new Float2(3, 0)));
    }

    [Fact]
    public void ATangentIsNormalisedAndPointsAlongTheCurve()
    {
        Float2 tangent = CurveUtils.CubicTangentAt(new Float2(0, 0), new Float2(1, 0),
            new Float2(2, 0), new Float2(3, 0), 0.5f);
        Assert.True(Near(Length(tangent), 1.0f), "normalised");
        Assert.True(NearPoint(tangent, new Float2(1, 0)));

        Float2 vertical = CurveUtils.QuadraticTangentAt(new Float2(0, 0), new Float2(0, 1),
            new Float2(0, 2), 0.5f);
        Assert.True(NearPoint(vertical, new Float2(0, 1)));
    }

    /// A degenerate curve has no direction, so it answers along positive X rather than a zero
    /// vector a caller would go on to divide by.
    [Fact]
    public void ADegenerateCurveHasAFallbackTangent()
    {
        Float2 point = new Float2(5, 5);
        Assert.Equal(new Float2(1, 0), CurveUtils.QuadraticTangentAt(point, point, point, 0.5f));
        Assert.Equal(new Float2(1, 0),
            CurveUtils.CubicTangentAt(point, point, point, point, 0.5f));
    }

    /// A straight curve's length is its chord, exactly. A bent one is longer than its chord and
    /// no longer than its control polygon, which brackets the approximation.
    [Fact]
    public void LengthIsTheChordWhenStraightAndBracketedWhenNot()
    {
        Assert.True(Near(CurveUtils.CubicLength(new Float2(0, 0), new Float2(1, 0),
            new Float2(2, 0), new Float2(3, 0)), 3.0f));
        Assert.True(Near(CurveUtils.QuadraticLength(new Float2(0, 0), new Float2(1, 0),
            new Float2(2, 0)), 2.0f));

        Float2 p0 = new Float2(0, 0);
        Float2 p1 = new Float2(0, 4);
        Float2 p2 = new Float2(4, 4);
        float bent = CurveUtils.QuadraticLength(p0, p1, p2);
        Assert.True(bent > Distance(p0, p2), "longer than the chord");
        Assert.True(bent < (Distance(p0, p1) + Distance(p1, p2)), "shorter than the controls");
    }

    /// More steps can only get closer to the true length, never further.
    [Fact]
    public void MoreStepsMeasureAtLeastAsMuch()
    {
        float coarse = CurveUtils.CubicLength(new Float2(0, 0), new Float2(0, 10),
            new Float2(10, 10), new Float2(10, 0), 4);
        float fine = CurveUtils.CubicLength(new Float2(0, 0), new Float2(0, 10),
            new Float2(10, 10), new Float2(10, 0), 64);
        Assert.True(fine >= coarse, "a polyline inscribed in a curve only grows");
    }

    // ---- flattening ----

    [Fact]
    public void FlatteningStartsAndEndsOnTheCurve()
    {
        List<Float2> points = [];
        CurveUtils.FlattenCubic(new Float2(0, 0), new Float2(0, 10), new Float2(10, 10),
            new Float2(10, 0), 0.25f, points);

        Assert.True(points.Count >= 2);
        Assert.True(NearPoint(points[0], new Float2(0, 0)));
        Assert.True(NearPoint(points[^1], new Float2(10, 0)), "the end is appended");
    }

    /// A tighter tolerance means more segments. That is the whole contract of adaptive
    /// flattening: the caller buys accuracy with vertices.
    [Fact]
    public void ATighterToleranceProducesMoreSegments()
    {
        List<Float2> coarse = [];
        CurveUtils.FlattenCubic(new Float2(0, 0), new Float2(0, 10), new Float2(10, 10),
            new Float2(10, 0), 2.0f, coarse);

        List<Float2> fine = [];
        CurveUtils.FlattenCubic(new Float2(0, 0), new Float2(0, 10), new Float2(10, 10),
            new Float2(10, 0), 0.05f, fine);

        Assert.True(fine.Count > coarse.Count);
    }

    /// A curve that is already flat needs no subdivision at all.
    [Fact]
    public void AFlatCurveIsTwoPoints()
    {
        List<Float2> points = [];
        CurveUtils.FlattenQuadratic(new Float2(0, 0), new Float2(5, 0), new Float2(10, 0), 0.25f,
            points);
        Assert.Equal(2, points.Count); // the start and the end, nothing between
    }

    /// A cubic whose control points bulge OPPOSITE ways is not flat, even though the midpoint
    /// sits on the chord. Checking one control point would accept it.
    [Fact]
    public void AnSBendIsNotMistakenForFlat()
    {
        List<Float2> points = [];
        CurveUtils.FlattenCubic(new Float2(0, 0), new Float2(3, 5), new Float2(7, -5),
            new Float2(10, 0), 0.25f, points);
        Assert.True(points.Count > 2, "both control points are measured against the chord");
    }

    /// A cusp never becomes flat, so the depth bound is what stops it. Without one this runs
    /// until the stack does.
    [Fact]
    public void ACuspTerminatesOnTheDepthBound()
    {
        List<Float2> points = [];
        CurveUtils.FlattenCubic(new Float2(0, 0), new Float2(10, 10), new Float2(0, 10),
            new Float2(10, 0), 0.0001f, points);
        Assert.True(points.Count > 2);
        Assert.True(points.Count < 200000, "bounded rather than subdividing forever");
    }

    // ---- arcs ----

    /// Each cubic is three points: two controls and an end.
    [Fact]
    public void AnArcConvertsToWholeCubics()
    {
        List<Float2> points = [];
        CurveUtils.ArcToCubics(new Float2(0, 0), 10, 10, 0, false, true, new Float2(10, 10),
            points);

        Assert.NotEmpty(points);
        Assert.Equal(0, points.Count % 3); // whole cubics only
        Assert.True(NearPoint(points[^1], new Float2(10, 10), 0.01f), "ends where asked");
    }

    /// A large arc sweeps the long way round, so it needs more segments than the short one
    /// between the same endpoints.
    [Fact]
    public void TheLargeArcFlagTakesTheLongWayRound()
    {
        List<Float2> small = [];
        CurveUtils.ArcToCubics(new Float2(0, 0), 10, 10, 0, false, true, new Float2(10, 10),
            small);

        List<Float2> large = [];
        CurveUtils.ArcToCubics(new Float2(0, 0), 10, 10, 0, true, true, new Float2(10, 10), large);

        Assert.True(large.Count > small.Count);
        Assert.True(NearPoint(large[^1], new Float2(10, 10), 0.01f));
    }

    /// The sweep flag picks the other side, so the two curves bow opposite ways between the same
    /// endpoints.
    [Fact]
    public void TheSweepFlagPicksTheOtherSide()
    {
        List<Float2> clockwise = [];
        CurveUtils.ArcToCubics(new Float2(0, 0), 10, 10, 0, false, true, new Float2(10, 10),
            clockwise);

        List<Float2> counter = [];
        CurveUtils.ArcToCubics(new Float2(0, 0), 10, 10, 0, false, false, new Float2(10, 10),
            counter);

        Assert.False(NearPoint(clockwise[0], counter[0]), "bowed the other way");
    }

    /// An arc to where the pen already is has nothing to draw.
    [Fact]
    public void ADegenerateArcEmitsNothing()
    {
        List<Float2> points = [];
        CurveUtils.ArcToCubics(new Float2(5, 5), 10, 10, 0, false, true, new Float2(5, 5), points);
        Assert.Empty(points);
    }

    /// A zero radius is a straight LINE by the specification, not an error.
    [Fact]
    public void AZeroRadiusArcIsALine()
    {
        List<Float2> points = [];
        CurveUtils.ArcToCubics(new Float2(0, 0), 0, 10, 0, false, true, new Float2(10, 0), points);

        Assert.Equal(3, points.Count);
        Assert.True(NearPoint(points[^1], new Float2(10, 0)));
    }

    /// Radii too small to span the endpoints are SCALED UP until they just reach, rather than the
    /// arc being refused.
    [Fact]
    public void TooSmallRadiiAreScaledUpToReach()
    {
        List<Float2> points = [];

        // A radius of one cannot span twenty units.
        CurveUtils.ArcToCubics(new Float2(0, 0), 1, 1, 0, false, true, new Float2(20, 0), points);

        Assert.NotEmpty(points);
        Assert.True(NearPoint(points[^1], new Float2(20, 0), 0.01f),
            "it still lands on the endpoint");
    }
}
