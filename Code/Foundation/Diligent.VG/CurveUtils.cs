using System.Collections.Generic;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.VG;

/// Bezier math: evaluating curves, measuring them, flattening them to polylines, and turning an
/// SVG arc into cubics.
public static class CurveUtils
{
    /// How deep adaptive subdivision may go before it gives up and accepts the segment.
    ///
    /// A bound rather than a tolerance alone, because a cusp or a degenerate control polygon never
    /// reaches flat: without it a pathological curve subdivides until the stack runs out.
    private const int MaxFlattenDepth = 16;

    /// Below this a length is treated as zero. Squared distances compare against its square where
    /// that is what is being measured.
    ///
    /// Named for the curves rather than taking the Beef's `cEpsilon` to plain `Epsilon`, which
    /// would shadow Core's own Epsilon in this file: that one is 1e-6f, this is 1e-4f, and a use
    /// of the wrong one would be silent.
    private const float CurveEpsilon = 0.0001f;

    // ---- evaluation ----

    public static Float2 QuadraticPointAt(Float2 p0, Float2 p1, Float2 p2, float t)
    {
        float mt = 1.0f - t;
        return (p0 * (mt * mt)) + (p1 * (2.0f * mt * t)) + (p2 * (t * t));
    }

    public static Float2 CubicPointAt(Float2 p0, Float2 p1, Float2 p2, Float2 p3, float t)
    {
        float mt = 1.0f - t;
        float mt2 = mt * mt;
        float t2 = t * t;
        return (p0 * (mt2 * mt)) + (p1 * (3.0f * mt2 * t)) + (p2 * (3.0f * mt * t2))
            + (p3 * (t2 * t));
    }

    /// The NORMALISED direction of travel. A degenerate curve has no direction, so it answers
    /// along positive X rather than a zero vector a caller would go on to divide by.
    public static Float2 QuadraticTangentAt(Float2 p0, Float2 p1, Float2 p2, float t)
    {
        float mt = 1.0f - t;
        Float2 tangent = ((p1 - p0) * (2.0f * mt)) + ((p2 - p1) * (2.0f * t));
        return Normalised(tangent);
    }

    public static Float2 CubicTangentAt(Float2 p0, Float2 p1, Float2 p2, Float2 p3, float t)
    {
        float mt = 1.0f - t;
        float mt2 = mt * mt;
        float t2 = t * t;
        Float2 tangent = ((p1 - p0) * (3.0f * mt2)) + ((p2 - p1) * (6.0f * mt * t))
            + ((p3 - p2) * (3.0f * t2));
        return Normalised(tangent);
    }

    // ---- length ----

    /// The arc length, approximated by walking a fixed number of steps.
    ///
    /// Fixed rather than adaptive because this measures rather than draws: a dash pattern and a
    /// point-at-distance query want a stable answer for the same curve, and an adaptive one
    /// changes with the tolerance in effect.
    public static float QuadraticLength(Float2 p0, Float2 p1, Float2 p2, int steps = 16)
    {
        float length = 0.0f;
        Float2 previous = p0;
        for (int i = 1; i <= steps; i++)
        {
            Float2 next = QuadraticPointAt(p0, p1, p2, i / (float)steps);
            length += Distance(previous, next);
            previous = next;
        }

        return length;
    }

    public static float CubicLength(Float2 p0, Float2 p1, Float2 p2, Float2 p3, int steps = 16)
    {
        float length = 0.0f;
        Float2 previous = p0;
        for (int i = 1; i <= steps; i++)
        {
            Float2 next = CubicPointAt(p0, p1, p2, p3, i / (float)steps);
            length += Distance(previous, next);
            previous = next;
        }

        return length;
    }

    // ---- flattening ----

    /// Flattens to line segments, subdividing only where the curve is not yet flat enough.
    ///
    /// The output receives every point EXCEPT the last, which is appended here: the recursion
    /// emits the start of each accepted span, so the far end would otherwise be missing.
    public static void FlattenQuadratic(Float2 p0, Float2 p1, Float2 p2, float tolerance,
        List<Float2> output)
    {
        FlattenQuadraticRecursive(p0, p1, p2, tolerance * tolerance, 0, output);
        output.Add(p2);
    }

    public static void FlattenCubic(Float2 p0, Float2 p1, Float2 p2, Float2 p3, float tolerance,
        List<Float2> output)
    {
        FlattenCubicRecursive(p0, p1, p2, p3, tolerance * tolerance, 0, output);
        output.Add(p3);
    }

    // ---- arcs ----

    /// Converts an SVG endpoint arc into cubics, appended as groups of THREE points: the two
    /// control points and the end.
    ///
    /// The endpoint parameterisation is what SVG stores and what a person authors; every renderer
    /// wants centre and angles. This is the conversion from the specification, including its two
    /// correction steps: radii too small to reach are scaled up rather than refused, and a
    /// degenerate radius becomes a line.
    public static void ArcToCubics(Float2 from, float rx, float ry, float xAxisRotation,
        bool largeArc, bool sweep, Float2 to, List<Float2> controlPoints)
    {
        // An arc to where it already is has no arc to draw.
        if (Distance(from, to) < CurveEpsilon)
        {
            return;
        }

        float radiusX = Abs(rx);
        float radiusY = Abs(ry);

        // A zero radius is a straight line by the specification, not an error.
        if ((radiusX < CurveEpsilon) || (radiusY < CurveEpsilon))
        {
            controlPoints.Add(from);
            controlPoints.Add(to);
            controlPoints.Add(to);
            return;
        }

        float sinPhi = Sin(xAxisRotation);
        float cosPhi = Cos(xAxisRotation);

        // Into the space where the ellipse is a unit circle.
        float dx = (from.X - to.X) * 0.5f;
        float dy = (from.Y - to.Y) * 0.5f;
        float x1p = (cosPhi * dx) + (sinPhi * dy);
        float y1p = (-sinPhi * dx) + (cosPhi * dy);

        float x1pSquared = x1p * x1p;
        float y1pSquared = y1p * y1p;

        // Radii too small to span the endpoints are SCALED UP until they just reach, which is what
        // the specification says to do rather than refusing the arc.
        float lambda = (x1pSquared / (radiusX * radiusX)) + (y1pSquared / (radiusY * radiusY));
        if (lambda > 1.0f)
        {
            float scale = Sqrt(lambda);
            radiusX *= scale;
            radiusY *= scale;
        }

        float rx2 = radiusX * radiusX;
        float ry2 = radiusY * radiusY;

        // Clamped at zero: the exact arithmetic cannot go negative, but rounding at the
        // scaled-radii boundary can, and a negative square root would be a NaN centre.
        float underRoot = ((rx2 * ry2) - (rx2 * y1pSquared) - (ry2 * x1pSquared))
            / ((rx2 * y1pSquared) + (ry2 * x1pSquared));
        if (underRoot < 0.0f)
        {
            underRoot = 0.0f;
        }

        float coefficient = Sqrt(underRoot);

        // The two flags together pick which of the two possible centres is meant.
        if (largeArc == sweep)
        {
            coefficient = -coefficient;
        }

        float cxp = coefficient * radiusX * y1p / radiusY;
        float cyp = coefficient * -radiusY * x1p / radiusX;

        float mx = (from.X + to.X) * 0.5f;
        float my = (from.Y + to.Y) * 0.5f;
        float cx = (cosPhi * cxp) - (sinPhi * cyp) + mx;
        float cy = (sinPhi * cxp) + (cosPhi * cyp) + my;

        float startAngle = VectorAngle(1.0f, 0.0f, (x1p - cxp) / radiusX, (y1p - cyp) / radiusY);
        float deltaAngle = VectorAngle((x1p - cxp) / radiusX, (y1p - cyp) / radiusY,
            (-x1p - cxp) / radiusX, (-y1p - cyp) / radiusY);

        // The sweep flag says which way round, so a delta with the wrong sign takes the long way
        // instead.
        if (!sweep && (deltaAngle > 0.0f))
        {
            deltaAngle -= TwoPi;
        }
        else if (sweep && (deltaAngle < 0.0f))
        {
            deltaAngle += TwoPi;
        }

        // A cubic approximates a circular arc well up to about a quarter turn, so the sweep is
        // split into that many pieces.
        int segments = Max(1, (int)((Abs(deltaAngle) / HalfPi) + 0.999f));
        float segmentAngle = deltaAngle / segments;

        for (int i = 0; i < segments; i++)
        {
            ArcSegmentToCubic(cx, cy, radiusX, radiusY, xAxisRotation,
                startAngle + (segmentAngle * i), startAngle + (segmentAngle * (i + 1)),
                controlPoints);
        }
    }

    private static Float2 Normalised(Float2 v)
    {
        float length = Length(v);
        if (length > CurveEpsilon)
        {
            return v / length;
        }

        return new Float2(1.0f, 0.0f);
    }

    private static void FlattenQuadraticRecursive(Float2 p0, Float2 p1, Float2 p2,
        float toleranceSquared, int depth, List<Float2> output)
    {
        if (depth > MaxFlattenDepth)
        {
            output.Add(p0);
            return;
        }

        // Flat enough when the control point sits close to the midpoint of the chord.
        Float2 mid = (p0 + p2) * 0.5f;
        Float2 deviation = p1 - mid;
        if (((deviation.X * deviation.X) + (deviation.Y * deviation.Y)) <= toleranceSquared)
        {
            output.Add(p0);
            return;
        }

        // De Casteljau at the halfway parameter.
        Float2 p01 = (p0 + p1) * 0.5f;
        Float2 p12 = (p1 + p2) * 0.5f;
        Float2 p012 = (p01 + p12) * 0.5f;

        FlattenQuadraticRecursive(p0, p01, p012, toleranceSquared, depth + 1, output);
        FlattenQuadraticRecursive(p012, p12, p2, toleranceSquared, depth + 1, output);
    }

    private static void FlattenCubicRecursive(Float2 p0, Float2 p1, Float2 p2, Float2 p3,
        float toleranceSquared, int depth, List<Float2> output)
    {
        if (depth > MaxFlattenDepth)
        {
            output.Add(p0);
            return;
        }

        // Flat enough when BOTH control points sit close to the chord. Checking only one accepts
        // an S bend whose halves cancel.
        float first = PointToLineDistanceSquared(p1, p0, p3);
        float second = PointToLineDistanceSquared(p2, p0, p3);
        if ((first <= toleranceSquared) && (second <= toleranceSquared))
        {
            output.Add(p0);
            return;
        }

        Float2 p01 = (p0 + p1) * 0.5f;
        Float2 p12 = (p1 + p2) * 0.5f;
        Float2 p23 = (p2 + p3) * 0.5f;
        Float2 p012 = (p01 + p12) * 0.5f;
        Float2 p123 = (p12 + p23) * 0.5f;
        Float2 p0123 = (p012 + p123) * 0.5f;

        FlattenCubicRecursive(p0, p01, p012, p0123, toleranceSquared, depth + 1, output);
        FlattenCubicRecursive(p0123, p123, p23, p3, toleranceSquared, depth + 1, output);
    }

    /// The squared perpendicular distance from a point to the INFINITE line through two others. A
    /// degenerate line falls back to the distance to its start.
    private static float PointToLineDistanceSquared(Float2 point, Float2 lineStart, Float2 lineEnd)
    {
        float dx = lineEnd.X - lineStart.X;
        float dy = lineEnd.Y - lineStart.Y;
        float lengthSquared = (dx * dx) + (dy * dy);
        if (lengthSquared < CurveEpsilon)
        {
            return DistanceSquared(point, lineStart);
        }

        float cross = ((point.X - lineStart.X) * dy) - ((point.Y - lineStart.Y) * dx);
        return (cross * cross) / lengthSquared;
    }

    /// The SIGNED angle from one vector to another, which is what tells the arc conversion which
    /// way it is going.
    private static float VectorAngle(float ux, float uy, float vx, float vy)
    {
        float dot = (ux * vx) + (uy * vy);
        float cross = (ux * vy) - (uy * vx);
        return Atan2(cross, dot);
    }

    private static void ArcSegmentToCubic(float cx, float cy, float rx, float ry, float phi,
        float a1, float a2, List<Float2> controlPoints)
    {
        // The control point distance that makes a cubic match a circular arc of this sweep.
        float half = (a2 - a1) * 0.5f;
        float alpha = Sin(a2 - a1) * (Sqrt(4.0f + (3.0f * Tan(half) * Tan(half))) - 1.0f) / 3.0f;

        float sinPhi = Sin(phi);
        float cosPhi = Cos(phi);
        float cosA1 = Cos(a1);
        float sinA1 = Sin(a1);
        float cosA2 = Cos(a2);
        float sinA2 = Sin(a2);

        float x1 = (cosPhi * rx * cosA1) - (sinPhi * ry * sinA1) + cx;
        float y1 = (sinPhi * rx * cosA1) + (cosPhi * ry * sinA1) + cy;
        float x4 = (cosPhi * rx * cosA2) - (sinPhi * ry * sinA2) + cx;
        float y4 = (sinPhi * rx * cosA2) + (cosPhi * ry * sinA2) + cy;

        // The derivatives at each end, which the control points travel along.
        float dx1 = (-cosPhi * rx * sinA1) - (sinPhi * ry * cosA1);
        float dy1 = (-sinPhi * rx * sinA1) + (cosPhi * ry * cosA1);
        float dx2 = (-cosPhi * rx * sinA2) - (sinPhi * ry * cosA2);
        float dy2 = (-sinPhi * rx * sinA2) + (cosPhi * ry * cosA2);

        controlPoints.Add(new Float2(x1 + (alpha * dx1), y1 + (alpha * dy1)));
        controlPoints.Add(new Float2(x4 - (alpha * dx2), y4 - (alpha * dy2)));
        controlPoints.Add(new Float2(x4, y4));
    }
}
