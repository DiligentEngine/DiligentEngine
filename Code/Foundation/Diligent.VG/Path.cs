using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.VG;

/// An immutable path: a command stream and the points those commands consume.
///
/// Built through a PathBuilder. Immutable because a path is CACHED against its tessellation, and
/// something that could change underneath the cache would serve geometry for a shape that no
/// longer exists.
public sealed class Path
{
    private static long s_nextInstanceId;

    private readonly List<PathCommand> m_commands = [];
    private readonly List<Float2> m_points = [];

    public Path()
    {
    }

    /// COPIES what it is given, so a builder can go on being used afterwards.
    public Path(ReadOnlySpan<PathCommand> commands, ReadOnlySpan<Float2> points)
    {
        m_commands.AddRange(commands);
        m_points.AddRange(points);
    }

    /// A process unique id, minted per constructed path.
    ///
    /// A tessellation cache keys on THIS, never on the reference: the same rule ImageData states,
    /// for the same reason. Keying on the path itself would root it for as long as the cache
    /// lives, and a hash code is not unique.
    public ulong InstanceId { get; } = (ulong)Interlocked.Increment(ref s_nextInstanceId);

    public ReadOnlySpan<PathCommand> Commands => CollectionsMarshal.AsSpan(m_commands);

    public ReadOnlySpan<Float2> Points => CollectionsMarshal.AsSpan(m_points);

    public int CommandCount => m_commands.Count;

    public int PointCount => m_points.Count;

    /// How many subpaths, which is how many times the pen was moved without drawing.
    public int SubPathCount
    {
        get
        {
            int count = 0;
            foreach (PathCommand command in m_commands)
            {
                if (command == PathCommand.MoveTo)
                {
                    count++;
                }
            }

            return count;
        }
    }

    public PathIterator GetIterator() => new PathIterator(Commands, Points);

    /// The axis aligned box around the path's CONTROL POINTS.
    ///
    /// Not around the curve itself, which is always inside its control polygon: this is
    /// conservative, which is what a culling test and a cover quad both want, and it costs one
    /// pass rather than a flattening.
    public Rectangle GetBounds()
    {
        if (m_points.Count == 0)
        {
            return default;
        }

        float minX = m_points[0].X;
        float minY = m_points[0].Y;
        float maxX = minX;
        float maxY = minY;

        foreach (Float2 point in m_points)
        {
            minX = Min(minX, point.X);
            minY = Min(minY, point.Y);
            maxX = Max(maxX, point.X);
            maxY = Max(maxY, point.Y);
        }

        return new Rectangle(minX, minY, maxX - minX, maxY - minY);
    }

    /// Whether a point is inside, under the given fill rule.
    ///
    /// Curves are sampled rather than solved: a hit test is answered at interaction rates and a
    /// few steps are indistinguishable from exact at the scale a person clicks.
    public bool Contains(Float2 point, FillRule fillRule)
    {
        PathIterator iterator = GetIterator();
        int winding = 0;
        Float2 pen = Float2.Zero;
        Float2 subPathStart = Float2.Zero;

        while (iterator.GetNext(out PathSegment segment))
        {
            switch (segment.Command)
            {
                case PathCommand.MoveTo:
                    pen = segment.Points[0];
                    subPathStart = pen;
                    break;

                case PathCommand.LineTo:
                    winding += RayCrossing(point, pen, segment.Points[0]);
                    pen = segment.Points[0];
                    break;

                case PathCommand.QuadTo:
                    winding += CurveCrossings(point, pen, segment, 8);
                    pen = segment.Points[1];
                    break;

                case PathCommand.CubicTo:
                    // More steps than a quadratic, because a cubic can turn twice.
                    winding += CurveCrossings(point, pen, segment, 16);
                    pen = segment.Points[2];
                    break;

                case PathCommand.Close:
                    winding += RayCrossing(point, pen, subPathStart);
                    pen = subPathStart;
                    break;

                default:
                    // Unreachable: the iterator refuses a command no member declares, because the
                    // point stream cannot be walked past one.
                    break;
            }
        }

        return fillRule switch
        {
            FillRule.EvenOdd => (winding & 1) != 0,
            FillRule.NonZero => winding != 0,
            _ => throw new ArgumentOutOfRangeException(nameof(fillRule)),
        };
    }

    /// The total arc length.
    ///
    /// A Close contributes NOTHING: its implicit line back to the subpath start is not counted, so
    /// a closed shape's length is the length of what was drawn.
    public float GetLength()
    {
        float total = 0.0f;
        PathIterator iterator = GetIterator();

        while (iterator.GetNext(out PathSegment segment))
        {
            switch (segment.Command)
            {
                case PathCommand.LineTo:
                    total += Distance(segment.StartPoint, segment.Points[0]);
                    break;

                case PathCommand.QuadTo:
                    total += CurveUtils.QuadraticLength(segment.StartPoint, segment.Points[0],
                        segment.Points[1]);
                    break;

                case PathCommand.CubicTo:
                    total += CurveUtils.CubicLength(segment.StartPoint, segment.Points[0],
                        segment.Points[1], segment.Points[2]);
                    break;

                default:
                    break;
            }
        }

        return total;
    }

    /// The point a given distance along the path. Past the end it is the last point, which is what
    /// a caller stepping a dash pattern wants rather than a wrap or an error.
    public Float2 GetPointAtDistance(float distance)
    {
        float remaining = distance;
        PathIterator iterator = GetIterator();

        while (iterator.GetNext(out PathSegment segment))
        {
            float segmentLength = 0.0f;
            switch (segment.Command)
            {
                case PathCommand.LineTo:
                    segmentLength = Distance(segment.StartPoint, segment.Points[0]);
                    if (remaining <= segmentLength)
                    {
                        return Lerp(segment.StartPoint, segment.Points[0],
                            remaining / segmentLength);
                    }

                    break;

                case PathCommand.QuadTo:
                    segmentLength = CurveUtils.QuadraticLength(segment.StartPoint,
                        segment.Points[0], segment.Points[1]);
                    if (remaining <= segmentLength)
                    {
                        // The parameter is the distance FRACTION, which is only the arc length
                        // parameter for a curve of even speed. Close enough for a dash phase, and
                        // exact for the line case above.
                        return CurveUtils.QuadraticPointAt(segment.StartPoint, segment.Points[0],
                            segment.Points[1], remaining / segmentLength);
                    }

                    break;

                case PathCommand.CubicTo:
                    segmentLength = CurveUtils.CubicLength(segment.StartPoint, segment.Points[0],
                        segment.Points[1], segment.Points[2]);
                    if (remaining <= segmentLength)
                    {
                        return CurveUtils.CubicPointAt(segment.StartPoint, segment.Points[0],
                            segment.Points[1], segment.Points[2], remaining / segmentLength);
                    }

                    break;

                default:
                    continue;
            }

            remaining -= segmentLength;
        }

        if (m_points.Count > 0)
        {
            return m_points[^1];
        }

        return Float2.Zero;
    }

    /// The direction of travel at a given distance. Past the end, or on a degenerate path, it is
    /// positive X rather than a zero vector a caller would divide by.
    public Float2 GetTangentAtDistance(float distance)
    {
        float remaining = distance;
        PathIterator iterator = GetIterator();

        while (iterator.GetNext(out PathSegment segment))
        {
            float segmentLength = 0.0f;
            switch (segment.Command)
            {
                case PathCommand.LineTo:
                    segmentLength = Distance(segment.StartPoint, segment.Points[0]);
                    if (remaining <= segmentLength)
                    {
                        Float2 tangent = segment.Points[0] - segment.StartPoint;
                        float length = Length(tangent);
                        return (length > 0.0001f) ? (tangent / length) : new Float2(1.0f, 0.0f);
                    }

                    break;

                case PathCommand.QuadTo:
                    segmentLength = CurveUtils.QuadraticLength(segment.StartPoint,
                        segment.Points[0], segment.Points[1]);
                    if (remaining <= segmentLength)
                    {
                        return CurveUtils.QuadraticTangentAt(segment.StartPoint,
                            segment.Points[0], segment.Points[1], remaining / segmentLength);
                    }

                    break;

                case PathCommand.CubicTo:
                    segmentLength = CurveUtils.CubicLength(segment.StartPoint, segment.Points[0],
                        segment.Points[1], segment.Points[2]);
                    if (remaining <= segmentLength)
                    {
                        return CurveUtils.CubicTangentAt(segment.StartPoint, segment.Points[0],
                            segment.Points[1], segment.Points[2], remaining / segmentLength);
                    }

                    break;

                default:
                    continue;
            }

            remaining -= segmentLength;
        }

        return new Float2(1.0f, 0.0f);
    }

    private static int CurveCrossings(Float2 point, Float2 pen, PathSegment segment, int steps)
    {
        int crossings = 0;
        Float2 previous = pen;

        for (int i = 1; i <= steps; i++)
        {
            float t = i / (float)steps;
            Float2 next = (segment.Command == PathCommand.QuadTo)
                ? CurveUtils.QuadraticPointAt(pen, segment.Points[0], segment.Points[1], t)
                : CurveUtils.CubicPointAt(pen, segment.Points[0], segment.Points[1],
                    segment.Points[2], t);

            crossings += RayCrossing(point, previous, next);
            previous = next;
        }

        return crossings;
    }

    /// Whether a ray from the point crosses this edge, and which way: up counts once forward, down
    /// once back. Summing them over a closed contour gives the winding number, which both fill
    /// rules are then read off.
    private static int RayCrossing(Float2 point, Float2 a, Float2 b)
    {
        // The comparisons are deliberately asymmetric, one side inclusive and the other not, so a
        // vertex exactly on the ray is counted by exactly one of the two edges meeting there
        // rather than by both or neither.
        if (a.Y <= point.Y)
        {
            if ((b.Y > point.Y) && (CrossProduct(b - a, point - a) > 0.0f))
            {
                return 1;
            }
        }
        else if ((b.Y <= point.Y) && (CrossProduct(b - a, point - a) < 0.0f))
        {
            return -1;
        }

        return 0;
    }

    private static float CrossProduct(Float2 a, Float2 b) => (a.X * b.Y) - (a.Y * b.X);
}
