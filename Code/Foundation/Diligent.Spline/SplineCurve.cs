using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

// Spelled out, so that which Math this is about is never in doubt: a file that imports System
// for Span and Diligent.Core for Float3 has two of them, and `using static` is no help here
// because this type has a Length of its own that would win over an imported one.
using Math = Diligent.Core.Math;

namespace Diligent.Spline;

/// An authorable 3D spline, cubic Bezier natively.
///
/// Every point carries its own handles plus a mode, so the same curve serves a smooth path
/// dropped point by point, an editor keeping tangents collinear, and a corner. Arc length rides a
/// per segment lookup table, which is what makes even spacing and distance parameterised queries
/// possible; closest point is a coarse sample followed by a refine.
///
/// Both the handles and the arc length table are STORED and rebuilt explicitly after an edit.
/// Deriving either on demand would make evaluation depend on when it last happened.
///
/// Math.Length is written out throughout, rather than imported with `using static`, because this
/// type has a Length of its own and a member wins over an imported name. The Beef had the same
/// collision and spelled out `Sedulous.Core.Length`.
public sealed class SplineCurve
{
    /// Chord samples per segment in the arc length table.
    public const uint SamplesPerSegment = 16;

    private readonly List<float> m_arcLength = [];
    private float m_totalLength;

    public List<SplinePoint> Points { get; } = [];

    public bool Closed;

    /// Open curves have one fewer segment than points; a closed one has the wrap segment as well.
    public uint SegmentCount
    {
        get
        {
            int n = Points.Count;
            if (n < 2)
            {
                return 0;
            }

            return (uint)(Closed ? n : n - 1);
        }
    }

    /// The largest global parameter, so t runs over [0, MaxT].
    public float MaxT => SegmentCount;

    /// The total length as of the last RebuildArcLength, and zero until one has run.
    public float Length => m_totalLength;

    /// Recomputes the handles of every Auto point from its neighbours. Smooth and Broken points
    /// are left exactly as authored.
    public void UpdateAutoHandles()
    {
        int n = Points.Count;
        if (n < 2)
        {
            return;
        }

        // Through the span: a List indexer hands back a COPY, so the Beef's
        // `Points[i].OutHandle = tangent` would edit a temporary and lose the edit.
        Span<SplinePoint> points = CollectionsMarshal.AsSpan(Points);
        for (int i = 0; i < n; i++)
        {
            if (points[i].Mode != SplineHandleMode.Auto)
            {
                continue;
            }

            // The Catmull-Rom rule: the tangent is the chord between the neighbours and each
            // handle is a sixth of it, which is the standard Bezier conversion. An open endpoint
            // has only one neighbour, so it falls back to that chord.
            bool hasPrev = Closed || i > 0;
            bool hasNext = Closed || i + 1 < n;
            Float3 prev = hasPrev ? points[(i + n - 1) % n].Position : points[i].Position;
            Float3 next = hasNext ? points[(i + 1) % n].Position : points[i].Position;
            Float3 tangent = (next - prev) * (1.0f / 6.0f);

            points[i].OutHandle = hasNext ? tangent : Float3.Zero;
            points[i].InHandle = hasPrev ? tangent * -1.0f : Float3.Zero;
        }
    }

    /// The position at a global parameter, clamped on an open curve and wrapped on a closed one.
    public Float3 Evaluate(float t)
    {
        uint segments = SegmentCount;
        if (segments == 0)
        {
            return Points.Count == 0 ? Float3.Zero : Points[0].Position;
        }

        float local = Localise(t, segments, out uint index);
        SegmentControls(index, out Float3 b0, out Float3 b1, out Float3 b2, out Float3 b3);
        return EvalCubic(b0, b1, b2, b3, local);
    }

    /// The unit tangent at a global parameter, or zero where the curve is genuinely degenerate.
    public Float3 Tangent(float t)
    {
        uint segments = SegmentCount;
        if (segments == 0)
        {
            return Float3.Zero;
        }

        float local = Localise(t, segments, out uint index);
        SegmentControls(index, out Float3 b0, out Float3 b1, out Float3 b2, out Float3 b3);

        Float3 derivative = EvalCubicDerivative(b0, b1, b2, b3, local);
        float length = Math.Length(derivative);
        if (length >= 0.000001f)
        {
            return derivative * (1.0f / length);
        }

        // A knot with zero handles has no derivative exactly at the parameter, but the curve
        // either side of it still has a direction. Nudge off the point rather than reporting that
        // a perfectly ordinary curve has no tangent here.
        derivative = EvalCubicDerivative(b0, b1, b2, b3, Math.Clamp(local + 0.001f, 0.0f, 1.0f));
        float retry = Math.Length(derivative);
        return retry < 0.000001f ? Float3.Zero : derivative * (1.0f / retry);
    }

    /// Rebuilds the arc length table. Call after any edit; distance queries read it.
    public void RebuildArcLength()
    {
        m_arcLength.Clear();
        m_totalLength = 0.0f;

        uint segments = SegmentCount;
        if (segments == 0)
        {
            return;
        }

        m_arcLength.EnsureCapacity((int)(segments * SamplesPerSegment) + 1);
        m_arcLength.Add(0.0f);

        Float3 previous = Evaluate(0.0f);
        for (uint s = 0; s < segments; s++)
        {
            for (uint i = 1; i <= SamplesPerSegment; i++)
            {
                float t = s + ((float)i / SamplesPerSegment);
                Float3 position = Evaluate(t);
                m_totalLength += Math.Length(position - previous);
                m_arcLength.Add(m_totalLength);
                previous = position;
            }
        }
    }

    /// The global parameter at a distance along the curve, clamped to its ends. Needs
    /// RebuildArcLength, and answers zero without one.
    public float DistanceToT(float distance)
    {
        if (SegmentCount == 0 || m_arcLength.Count < 2 || m_totalLength <= 0.0f)
        {
            return 0.0f;
        }

        float target = Math.Clamp(distance, 0.0f, m_totalLength);

        // Binary search the cumulative table, then interpolate within the chord it lands in. The
        // table is what makes spacing even: parameter space is not.
        int lo = 0;
        int hi = m_arcLength.Count - 1;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (m_arcLength[mid] <= target)
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }

        float span = m_arcLength[hi] - m_arcLength[lo];
        float within = span > 0.000001f ? (target - m_arcLength[lo]) / span : 0.0f;
        float step = 1.0f / SamplesPerSegment;
        return (lo + within) * step;
    }

    /// The distance along the curve at global t, DistanceToT's inverse, clamped to the curve's
    /// ends. Needs RebuildArcLength, and answers zero without one. It is how far a closest point
    /// is down a course, which t, spread over the segments however long each is, does not say.
    public float TToDistance(float t)
    {
        if (SegmentCount == 0 || m_arcLength.Count < 2 || m_totalLength <= 0.0f)
        {
            return 0.0f;
        }

        // The table holds SamplesPerSegment chords per segment: t's sample index, then a lerp
        // inside the chord, as DistanceToT reads it the other way.
        float sample = Math.Clamp(t, 0.0f, SegmentCount) * SamplesPerSegment;
        int last = m_arcLength.Count - 1;
        int lo = (int)sample;
        if (lo >= last)
        {
            return m_totalLength;
        }

        float within = sample - lo;
        return m_arcLength[lo] + ((m_arcLength[lo + 1] - m_arcLength[lo]) * within);
    }

    /// The position at a distance along the curve, which is what evenly spaced placement wants.
    /// Needs RebuildArcLength.
    public Float3 EvaluateAtDistance(float distance) => Evaluate(DistanceToT(distance));

    /// The closest point on the curve to a target.
    ///
    /// A coarse sweep followed by a ternary refine around the winner. Ternary rather than Newton
    /// because it needs no derivative of the distance function and cannot diverge on the kinds of
    /// curve an author actually draws.
    public SplineSample ClosestPoint(Float3 target)
    {
        uint segments = SegmentCount;
        if (segments == 0)
        {
            return new SplineSample(
                Points.Count == 0 ? Float3.Zero : Points[0].Position, 0.0f);
        }

        uint coarse = segments * SamplesPerSegment;
        float bestT = 0.0f;
        float bestDistance = Math.FloatMax;

        for (uint i = 0; i <= coarse; i++)
        {
            float t = MaxT * i / coarse;
            float distance = Math.LengthSquared(Evaluate(t) - target);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestT = t;
            }
        }

        float window = MaxT / coarse;
        float lo = bestT - window > 0.0f ? bestT - window : 0.0f;
        float hi = bestT + window < MaxT ? bestT + window : MaxT;
        for (int i = 0; i < 24; i++)
        {
            float m1 = lo + ((hi - lo) / 3.0f);
            float m2 = hi - ((hi - lo) / 3.0f);
            if (Math.LengthSquared(Evaluate(m1) - target)
                < Math.LengthSquared(Evaluate(m2) - target))
            {
                hi = m2;
            }
            else
            {
                lo = m1;
            }
        }

        float found = (lo + hi) * 0.5f;
        return new SplineSample(Evaluate(found), found);
    }

    /// Maps a global parameter onto a segment index and the local parameter within it.
    private float Localise(float t, uint segments, out uint index)
    {
        float value = t;
        if (Closed)
        {
            value -= Math.Floor(value / segments) * segments;
        }

        value = Math.Clamp(value, 0.0f, segments);

        uint segment = (uint)value;

        // t exactly at MaxT belongs to the END of the last segment, not the start of one that is
        // not there.
        if (segment >= segments)
        {
            segment = segments - 1;
        }

        index = segment;
        return value - segment;
    }

    /// The Bezier control points of one segment.
    private void SegmentControls(uint index, out Float3 b0, out Float3 b1, out Float3 b2,
        out Float3 b3)
    {
        int n = Points.Count;
        SplinePoint a = Points[(int)index % n];
        SplinePoint b = Points[((int)index + 1) % n];
        b0 = a.Position;
        b1 = a.Position + a.OutHandle;
        b2 = b.Position + b.InHandle;
        b3 = b.Position;
    }

    private static Float3 EvalCubic(Float3 b0, Float3 b1, Float3 b2, Float3 b3, float u)
    {
        float v = 1.0f - u;
        return (b0 * (v * v * v)) + (b1 * (3.0f * v * v * u)) + (b2 * (3.0f * v * u * u))
            + (b3 * (u * u * u));
    }

    private static Float3 EvalCubicDerivative(Float3 b0, Float3 b1, Float3 b2, Float3 b3, float u)
    {
        float v = 1.0f - u;
        return ((b1 - b0) * (3.0f * v * v)) + ((b2 - b1) * (6.0f * v * u))
            + ((b3 - b2) * (3.0f * u * u));
    }
}
