using System.Collections.Generic;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.VG;

/// Reduces a path to polylines, one per subpath.
///
/// Everything downstream, filling and stroking alike, works on polylines. Doing the reduction once
/// here is what keeps the curve mathematics out of the tessellators.
public static class PathFlattener
{
    /// How close two points must be to count as the same one.
    ///
    /// A hundredth of a pixel: coincident points produce zero length edges, whose normal is a
    /// division by zero, and a stroke built on one gets a spike or a hole where the join should
    /// be.
    private const float DistanceTolerance = 0.01f;

    /// Appends one subpath per MoveTo to `output`.
    public static void Flatten(Path path, float tolerance, List<FlattenedSubPath> output)
    {
        PathIterator iterator = path.GetIterator();
        FlattenedSubPath? current = null;

        while (iterator.GetNext(out PathSegment segment))
        {
            switch (segment.Command)
            {
                case PathCommand.MoveTo:
                    current = new FlattenedSubPath();
                    output.Add(current);
                    current.Points.Add(segment.Points[0]);
                    break;

                case PathCommand.LineTo:
                    if (current is not null)
                    {
                        AddPoint(current.Points, segment.Points[0]);
                    }

                    break;

                case PathCommand.QuadTo:
                    if (current is not null)
                    {
                        int previousCount = current.Points.Count;
                        CurveUtils.FlattenQuadratic(segment.StartPoint, segment.Points[0],
                            segment.Points[1], tolerance, current.Points);
                        DeduplicateFrom(current.Points, previousCount);
                    }

                    break;

                case PathCommand.CubicTo:
                    if (current is not null)
                    {
                        int previousCount = current.Points.Count;
                        CurveUtils.FlattenCubic(segment.StartPoint, segment.Points[0],
                            segment.Points[1], segment.Points[2], tolerance, current.Points);
                        DeduplicateFrom(current.Points, previousCount);
                    }

                    break;

                case PathCommand.Close:
                    if (current is not null)
                    {
                        CloseSubPath(current);
                    }

                    break;

                default:
                    // Unreachable: the iterator refuses a command no member declares.
                    break;
            }
        }
    }

    private static void CloseSubPath(FlattenedSubPath subPath)
    {
        subPath.IsClosed = true;

        // Trailing points sitting on the first one would make the closing edge zero length, whose
        // normal is undefined. Two points are kept regardless: below that there is no subpath left
        // to speak of.
        if (subPath.Points.Count <= 2)
        {
            return;
        }

        Float2 first = subPath.Points[0];
        while ((subPath.Points.Count > 2) && PointsEqual(subPath.Points[^1], first))
        {
            subPath.Points.RemoveAt(subPath.Points.Count - 1);
        }
    }

    /// Appends only if it is somewhere new.
    private static void AddPoint(List<Float2> points, Float2 point)
    {
        if ((points.Count > 0) && PointsEqual(points[^1], point))
        {
            return;
        }

        points.Add(point);
    }

    /// Drops points coincident with their predecessor, from `startIndex` on.
    ///
    /// Flattening emits the start of every accepted span, and a curve that begins where the
    /// previous segment ended therefore repeats that point. Comparing against the predecessor also
    /// catches a curve that folds back on itself.
    private static void DeduplicateFrom(List<Float2> points, int startIndex)
    {
        int index = Max(startIndex, 1);
        while (index < points.Count)
        {
            if (PointsEqual(points[index], points[index - 1]))
            {
                points.RemoveAt(index);
            }
            else
            {
                index++;
            }
        }
    }

    private static bool PointsEqual(Float2 a, Float2 b)
    {
        float dx = b.X - a.X;
        float dy = b.Y - a.Y;
        return ((dx * dx) + (dy * dy)) < (DistanceTolerance * DistanceTolerance);
    }
}
