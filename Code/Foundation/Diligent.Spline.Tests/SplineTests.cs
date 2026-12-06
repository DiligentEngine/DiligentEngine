using System;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Spline.Tests;

/// The authorable spline. The parts worth pinning down are the ones an author would notice: that
/// the curve passes through its points, that a closed loop actually closes, and that distance
/// queries are evenly spaced where raw parameter queries are not.
public class SplineTests
{
    private static bool Near(float a, float b, float tolerance = 0.001f) => Abs(a - b) <= tolerance;

    private static bool Near(Float3 a, Float3 b, float tolerance = 0.001f) =>
        Length(a - b) <= tolerance;

    private static SplineCurve Line()
    {
        SplineCurve curve = new SplineCurve();
        curve.Points.Add(new SplinePoint(new Float3(0, 0, 0)));
        curve.Points.Add(new SplinePoint(new Float3(1, 0, 0)));
        curve.Points.Add(new SplinePoint(new Float3(2, 0, 0)));
        curve.UpdateAutoHandles();
        return curve;
    }

    [Fact]
    public void SegmentCountFollowsOpenOrClosed()
    {
        SplineCurve curve = new SplineCurve();
        Assert.Equal(0u, curve.SegmentCount);

        curve.Points.Add(new SplinePoint(new Float3(0, 0, 0)));
        Assert.Equal(0u, curve.SegmentCount);

        curve.Points.Add(new SplinePoint(new Float3(1, 0, 0)));
        Assert.Equal(1u, curve.SegmentCount);
        Assert.Equal(1.0f, curve.MaxT);

        curve.Points.Add(new SplinePoint(new Float3(2, 0, 0)));
        Assert.Equal(2u, curve.SegmentCount);

        curve.Closed = true;
        Assert.Equal(3u, curve.SegmentCount);
    }

    /// The curve passes THROUGH its authored points. That is the property an author is relying on
    /// when they drop a point where they want the path to go.
    [Fact]
    public void TheCurvePassesThroughItsPoints()
    {
        SplineCurve curve = new SplineCurve();
        curve.Points.Add(new SplinePoint(new Float3(0, 0, 0)));
        curve.Points.Add(new SplinePoint(new Float3(1, 2, 0)));
        curve.Points.Add(new SplinePoint(new Float3(3, 1, 1)));
        curve.UpdateAutoHandles();

        Assert.True(Near(curve.Evaluate(0.0f), new Float3(0, 0, 0)));
        Assert.True(Near(curve.Evaluate(1.0f), new Float3(1, 2, 0)), "the interior point exactly");
        Assert.True(Near(curve.Evaluate(2.0f), new Float3(3, 1, 1)));
    }

    /// Auto handles follow the Catmull-Rom rule: a sixth of the chord between the neighbours. An
    /// open endpoint has only one neighbour, so its outward handle is the chord and the other
    /// side is zero.
    [Fact]
    public void AutoHandlesFollowTheNeighbourChord()
    {
        SplineCurve curve = Line();

        // The middle point's neighbours are 2 apart along X, so each handle is 1/3 of X.
        Assert.True(Near(curve.Points[1].OutHandle, new Float3(2.0f / 6.0f, 0, 0)));
        Assert.True(Near(curve.Points[1].InHandle, new Float3(-2.0f / 6.0f, 0, 0)),
            "the in handle points back");

        // The open ends have nothing on one side.
        Assert.True(Near(curve.Points[0].InHandle, new Float3(0, 0, 0)), "no previous neighbour");
        Assert.True(Near(curve.Points[2].OutHandle, new Float3(0, 0, 0)), "no next neighbour");
    }

    /// Only Auto points are recomputed. An authored handle survives an edit elsewhere, which is
    /// the whole reason the mode exists.
    [Fact]
    public void AuthoredHandlesSurviveAnUpdate()
    {
        SplineCurve curve = new SplineCurve();
        curve.Points.Add(new SplinePoint(new Float3(0, 0, 0)));
        curve.Points.Add(new SplinePoint(new Float3(1, 0, 0), SplineHandleMode.Broken));
        curve.Points.Add(new SplinePoint(new Float3(2, 0, 0)));

        // Through the span, as the module does: a List indexer hands back a copy, so the Beef's
        // `curve.Points[1].InHandle = ...` has to go through CollectionsMarshal here.
        Span<SplinePoint> points = CollectionsMarshal.AsSpan(curve.Points);
        points[1].InHandle = new Float3(0, 5, 0);
        points[1].OutHandle = new Float3(0, -5, 0);
        curve.UpdateAutoHandles();

        Assert.True(Near(curve.Points[1].InHandle, new Float3(0, 5, 0)), "a Broken handle is left");
        Assert.True(Near(curve.Points[1].OutHandle, new Float3(0, -5, 0)));
        Assert.False(Near(curve.Points[0].OutHandle, new Float3(0, 0, 0)),
            "and the Auto ones were resolved");
    }

    /// A closed curve wraps: the parameter runs past the last point and back to the first.
    [Fact]
    public void AClosedCurveWrapsRatherThanClamping()
    {
        SplineCurve curve = new SplineCurve();
        curve.Points.Add(new SplinePoint(new Float3(0, 0, 0)));
        curve.Points.Add(new SplinePoint(new Float3(1, 0, 0)));
        curve.Points.Add(new SplinePoint(new Float3(1, 1, 0)));
        curve.Closed = true;
        curve.UpdateAutoHandles();

        Assert.True(Near(curve.Evaluate(3.0f), curve.Evaluate(0.0f)), "one lap returns to start");
        Assert.True(Near(curve.Evaluate(4.0f), curve.Evaluate(1.0f)));
        Assert.True(Near(curve.Evaluate(-1.0f), curve.Evaluate(2.0f)), "it wraps backwards too");
    }

    /// An open curve clamps instead. Past the end is the end, not a wrap to the start, which
    /// would teleport whatever is following the path.
    [Fact]
    public void AnOpenCurveClampsAtItsEnds()
    {
        SplineCurve curve = Line();

        Assert.True(Near(curve.Evaluate(-5.0f), new Float3(0, 0, 0)));
        Assert.True(Near(curve.Evaluate(99.0f), new Float3(2, 0, 0)));
    }

    [Fact]
    public void TheTangentIsUnitLength()
    {
        SplineCurve curve = new SplineCurve();
        curve.Points.Add(new SplinePoint(new Float3(0, 0, 0)));
        curve.Points.Add(new SplinePoint(new Float3(1, 2, 0)));
        curve.Points.Add(new SplinePoint(new Float3(3, 1, 1)));
        curve.UpdateAutoHandles();

        for (int i = 0; i <= 20; i++)
        {
            float t = curve.MaxT * i / 20.0f;
            Float3 tangent = curve.Tangent(t);
            Assert.True(Near(LengthSquared(tangent), 1.0f),
                $"at t={t} the tangent was {LengthSquared(tangent)}");
        }
    }

    /// A knot whose handles are both zero has no derivative exactly at the point, but the curve
    /// either side of it still has a direction. Reporting no tangent there would make anything
    /// orienting along the path snap to identity for one frame.
    [Fact]
    public void AZeroHandleKnotStillHasADirection()
    {
        SplineCurve curve = new SplineCurve();
        curve.Points.Add(new SplinePoint(new Float3(0, 0, 0), SplineHandleMode.Broken));
        curve.Points.Add(new SplinePoint(new Float3(1, 0, 0), SplineHandleMode.Broken));

        // Handles left at zero, so the segment is a straight line with a degenerate derivative at
        // each end.
        Float3 atStart = curve.Tangent(0.0f);
        Assert.True(Near(LengthSquared(atStart), 1.0f), "nudged off the knot rather than giving up");
        Assert.True(atStart.X > 0.9f, "and it points along the segment");
    }

    /// A curve with nothing to interpolate answers its single point rather than reading past the
    /// list.
    [Fact]
    public void ADegenerateCurveIsHarmless()
    {
        SplineCurve empty = new SplineCurve();
        Assert.True(Near(empty.Evaluate(0.5f), new Float3(0, 0, 0)));
        Assert.True(Near(empty.Tangent(0.5f), new Float3(0, 0, 0)));
        Assert.Equal(0.0f, empty.Length);
        Assert.Equal(0.0f, empty.DistanceToT(10.0f));
        Assert.True(Near(empty.ClosestPoint(new Float3(5, 5, 5)).Position, new Float3(0, 0, 0)));

        SplineCurve single = new SplineCurve();
        single.Points.Add(new SplinePoint(new Float3(7, 8, 9)));
        single.RebuildArcLength();
        Assert.True(Near(single.Evaluate(0.5f), new Float3(7, 8, 9)));
        Assert.True(Near(single.ClosestPoint(new Float3(0, 0, 0)).Position, new Float3(7, 8, 9)));
    }

    /// A straight line's arc length is its chord. Anything else means the table is being built
    /// over the wrong parameter range.
    [Fact]
    public void AStraightLineMeasuresItsChord()
    {
        SplineCurve curve = Line();

        Assert.Equal(0.0f, curve.Length);
        curve.RebuildArcLength();
        Assert.True(Near(curve.Length, 2.0f, 0.01f), $"got {curve.Length}");
    }

    /// Distance queries are evenly spaced where parameter queries are not. That is what the table
    /// is for: placing fence posts every two metres along a path.
    ///
    /// Measured on a POLYLINE, with the handles held at zero, so the curve is exactly its chords
    /// and any error is the arc length machinery's own rather than the difference between a chord
    /// and the arc it subtends.
    [Fact]
    public void DistanceQueriesAreEvenlySpaced()
    {
        SplineCurve curve = new SplineCurve();

        // A short segment and a very long one, so parameter space and distance space disagree
        // loudly.
        curve.Points.Add(new SplinePoint(new Float3(0, 0, 0), SplineHandleMode.Broken));
        curve.Points.Add(new SplinePoint(new Float3(1, 0, 0), SplineHandleMode.Broken));
        curve.Points.Add(new SplinePoint(new Float3(11, 0, 0), SplineHandleMode.Broken));
        curve.RebuildArcLength();

        Assert.True(Near(curve.Length, 11.0f, 0.01f), $"the polyline is 11 long, got {curve.Length}");

        float step = curve.Length / 10.0f;
        Float3 previous = curve.EvaluateAtDistance(0.0f);
        for (int i = 1; i <= 10; i++)
        {
            Float3 position = curve.EvaluateAtDistance(step * i);
            float travelled = Length(position - previous);
            Assert.True(Near(travelled, step, step * 0.05f),
                $"step {i} moved {travelled}, expected about {step}");
            previous = position;
        }

        // Parameter space, by contrast, is lumpy: half the PARAMETER is one unit along, because it
        // is the midpoint of a segment that covers a tenth of the curve.
        Assert.True(Near(curve.Evaluate(1.0f), new Float3(1, 0, 0)), "half the parameter");
        Assert.True(Near(curve.EvaluateAtDistance(curve.Length * 0.5f),
            new Float3(5.5f, 0, 0), 0.05f), "half the distance is genuinely halfway");
    }

    /// And on a genuinely curved path, where a chord understates the arc it subtends, the spacing
    /// is still even to within the resolution of the table.
    [Fact]
    public void DistanceQueriesAreEvenlySpacedOnACurve()
    {
        SplineCurve curve = new SplineCurve();
        curve.Points.Add(new SplinePoint(new Float3(0, 0, 0)));
        curve.Points.Add(new SplinePoint(new Float3(2, 1, 0)));
        curve.Points.Add(new SplinePoint(new Float3(5, 1, 0)));
        curve.Points.Add(new SplinePoint(new Float3(7, 0, 0)));
        curve.UpdateAutoHandles();
        curve.RebuildArcLength();

        float step = curve.Length / 12.0f;
        Float3 previous = curve.EvaluateAtDistance(0.0f);
        for (int i = 1; i <= 12; i++)
        {
            Float3 position = curve.EvaluateAtDistance(step * i);
            float travelled = Length(position - previous);
            Assert.True(Near(travelled, step, step * 0.12f),
                $"step {i} moved {travelled}, expected about {step}");
            previous = position;
        }
    }

    [Fact]
    public void DistanceQueriesClampToTheEnds()
    {
        SplineCurve curve = Line();
        curve.RebuildArcLength();

        Assert.True(Near(curve.EvaluateAtDistance(-10.0f), new Float3(0, 0, 0)));
        Assert.True(Near(curve.EvaluateAtDistance(curve.Length + 10.0f), new Float3(2, 0, 0)));
    }

    /// The tangent at the very end of an OPEN curve belongs to the last segment, not to the wrap
    /// segment that does not exist. Unit length alone does not catch this: the wrong segment still
    /// yields a unit vector, just one pointing somewhere else entirely.
    [Fact]
    public void TheTangentAtTheEndBelongsToTheLastSegment()
    {
        SplineCurve curve = Line();

        Float3 atEnd = curve.Tangent(curve.MaxT);
        Assert.True(Near(LengthSquared(atEnd), 1.0f));
        Assert.True(atEnd.X > 0.9f, $"expected +X, got {atEnd.X},{atEnd.Y},{atEnd.Z}");

        // And it agrees with the tangent just before the end, rather than jumping.
        Float3 justBefore = curve.Tangent(curve.MaxT - 0.01f);
        Assert.True(Near(atEnd, justBefore, 0.05f), "no discontinuity at the last point");
    }

    /// The parameter a distance maps to stays inside the curve, which callers reading DistanceToT
    /// directly depend on: they index segments with it.
    [Fact]
    public void DistanceToTStaysInsideTheCurve()
    {
        SplineCurve curve = Line();
        curve.RebuildArcLength();

        Assert.True(curve.DistanceToT(-100.0f) >= 0.0f, "before the start clamps to the start");
        Assert.True(curve.DistanceToT(-100.0f) <= curve.MaxT);

        float past = curve.DistanceToT(curve.Length * 10.0f);
        Assert.True(past <= curve.MaxT, $"past the end gave t={past}, MaxT is {curve.MaxT}");
        Assert.True(Near(past, curve.MaxT, 0.05f), "it clamps to the far end, not somewhere else");

        // The ends map to the ends.
        Assert.True(Near(curve.DistanceToT(0.0f), 0.0f, 0.01f));
        Assert.True(Near(curve.DistanceToT(curve.Length), curve.MaxT, 0.05f));
    }

    /// A short segment then a long one: t's share of the segments (half at the knot) is far from
    /// the share of the length, which is what a course needs.
    [Fact]
    public void TToDistanceInvertsDistanceToTOnSegmentsOfDifferentLengths()
    {
        SplineCurve curve = new SplineCurve();
        curve.Points.Add(new SplinePoint(new Float3(0, 0, 0)));
        curve.Points.Add(new SplinePoint(new Float3(2, 0, 0)));
        curve.Points.Add(new SplinePoint(new Float3(20, 0, 0)));
        curve.UpdateAutoHandles();
        curve.RebuildArcLength();

        Assert.True(Near(curve.TToDistance(0.0f), 0.0f));
        Assert.True(Near(curve.TToDistance(curve.MaxT), curve.Length));

        // The middle knot: the first segment's own arc (auto handles bow it past the 2 m chord),
        // measured here by fine chords, independent of the table.
        float firstArc = 0.0f;
        for (int i = 1; i <= 1000; i++)
        {
            firstArc += Length(curve.Evaluate(i / 1000.0f) - curve.Evaluate((i - 1) / 1000.0f));
        }

        float atKnot = curve.TToDistance(1.0f);
        Assert.True(Abs(atKnot - firstArc) <= 0.01f * firstArc, $"{atKnot} against {firstArc}");
        Assert.True(atKnot < 0.5f * curve.Length, "not t's half of the segments");

        foreach (float d in (float[])[0.5f, 1.9f, 3.0f, 7.5f, 12.0f, 19.5f])
        {
            float back = curve.TToDistance(curve.DistanceToT(d));
            Assert.True(Abs(back - d) <= 0.001f * d, $"{d} came back as {back}");
        }

        // Out of range clamps; an empty curve answers nought.
        Assert.True(Near(curve.TToDistance(-1.0f), 0.0f));
        Assert.True(Near(curve.TToDistance(9.0f), curve.Length));
        Assert.Equal(0.0f, new SplineCurve().TToDistance(0.5f));
    }

    [Fact]
    public void ClosestPointFindsTheNearestPositionOnTheCurve()
    {
        SplineCurve curve = Line();
        curve.RebuildArcLength();

        // Directly above the middle of the line.
        SplineSample sample = curve.ClosestPoint(new Float3(1.0f, 5.0f, 0.0f));
        Assert.True(Near(sample.Position, new Float3(1, 0, 0), 0.02f),
            $"got {sample.Position.X},{sample.Position.Y},{sample.Position.Z}");
        Assert.True(Near(sample.T, 1.0f, 0.05f), $"got t={sample.T}");

        // Past the end: the closest point is the end itself.
        SplineSample beyond = curve.ClosestPoint(new Float3(50.0f, 0.0f, 0.0f));
        Assert.True(Near(beyond.Position, new Float3(2, 0, 0), 0.02f));

        // And a point already on the curve comes back as itself.
        SplineSample on = curve.ClosestPoint(new Float3(0.5f, 0, 0));
        Assert.True(Near(on.Position, new Float3(0.5f, 0, 0), 0.02f));
    }

    /// The reported parameter and position agree with each other. A sample whose t does not
    /// evaluate back to its own position would send anything following the curve to a different
    /// place than it was told.
    [Fact]
    public void AClosestPointSampleIsSelfConsistent()
    {
        SplineCurve curve = new SplineCurve();
        curve.Points.Add(new SplinePoint(new Float3(0, 0, 0)));
        curve.Points.Add(new SplinePoint(new Float3(2, 3, 0)));
        curve.Points.Add(new SplinePoint(new Float3(5, 0, 1)));
        curve.UpdateAutoHandles();
        curve.RebuildArcLength();

        foreach (Float3 target in (Float3[])[
            new Float3(1, 1, 0), new Float3(4, -2, 0), new Float3(0, 5, 5), new Float3(3, 0, 2)])
        {
            SplineSample sample = curve.ClosestPoint(target);
            Assert.True(Near(sample.Position, curve.Evaluate(sample.T), 0.01f),
                "the sample's parameter evaluates back to its own position");
        }
    }

    /// Rebuilding after an edit picks up the change, rather than answering from the table the
    /// previous shape left behind.
    [Fact]
    public void RebuildingPicksUpAnEdit()
    {
        SplineCurve curve = Line();
        curve.RebuildArcLength();
        float before = curve.Length;

        CollectionsMarshal.AsSpan(curve.Points)[2].Position = new Float3(10, 0, 0);
        curve.UpdateAutoHandles();
        Assert.Equal(before, curve.Length);

        curve.RebuildArcLength();
        Assert.True(curve.Length > before + 5.0f, $"got {curve.Length} after the edit");
    }

    /// A TWO point auto curve has no second neighbour to bend toward, so it has to come out as
    /// the exact straight segment.
    ///
    /// This is the degenerate case for auto handles: with one neighbour there is nothing to
    /// average, and a handle scaled from a chord that is not there either bows the line or
    /// collapses it to a point. The three point fixture above cannot catch that, because its
    /// middle knot always has two neighbours.
    [Fact]
    public void ATwoPointAutoCurveIsTheStraightSegment()
    {
        SplineCurve curve = new SplineCurve();
        curve.Points.Add(new SplinePoint(new Float3(0, 0, 0)));
        curve.Points.Add(new SplinePoint(new Float3(10, 0, 0)));
        curve.UpdateAutoHandles();
        curve.RebuildArcLength();

        Assert.True(Near(curve.Evaluate(0.5f), new Float3(5, 0, 0)), "the midpoint is the midpoint");
        Assert.True(Near(curve.Tangent(0.5f), new Float3(1, 0, 0)), "straight down the line");
        Assert.True(Near(curve.Length, 10.0f, 0.01f), $"got {curve.Length}");
        Assert.True(Near(curve.EvaluateAtDistance(2.5f), new Float3(2.5f, 0, 0), 0.01f),
            "distance along a straight segment is linear");
    }
}
