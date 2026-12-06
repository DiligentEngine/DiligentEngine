using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.VG;

/// Builds a path, one command at a time.
///
/// Every drawing command IMPLIES a MoveTo when none has been issued: a line drawn before the pen
/// has been placed starts at the origin rather than being dropped, because dropping it produces a
/// shape that is silently missing an edge.
public sealed class PathBuilder
{
    private readonly List<PathCommand> m_commands = [];
    private readonly List<Float2> m_points = [];
    private Float2 m_currentPoint;
    private Float2 m_subPathStart;
    private bool m_hasMoveTo;

    public Float2 CurrentPoint => m_currentPoint;

    public int CommandCount => m_commands.Count;

    public void MoveTo(float x, float y)
    {
        m_commands.Add(PathCommand.MoveTo);
        m_points.Add(new Float2(x, y));
        m_currentPoint = new Float2(x, y);
        m_subPathStart = m_currentPoint;
        m_hasMoveTo = true;
    }

    public void MoveTo(Float2 point) => MoveTo(point.X, point.Y);

    public void LineTo(float x, float y)
    {
        EnsureMoveTo();
        m_commands.Add(PathCommand.LineTo);
        m_points.Add(new Float2(x, y));
        m_currentPoint = new Float2(x, y);
    }

    public void LineTo(Float2 point) => LineTo(point.X, point.Y);

    public void QuadTo(float cx, float cy, float x, float y)
    {
        EnsureMoveTo();
        m_commands.Add(PathCommand.QuadTo);
        m_points.Add(new Float2(cx, cy));
        m_points.Add(new Float2(x, y));
        m_currentPoint = new Float2(x, y);
    }

    public void QuadTo(Float2 control, Float2 end) =>
        QuadTo(control.X, control.Y, end.X, end.Y);

    public void CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
    {
        EnsureMoveTo();
        m_commands.Add(PathCommand.CubicTo);
        m_points.Add(new Float2(c1x, c1y));
        m_points.Add(new Float2(c2x, c2y));
        m_points.Add(new Float2(x, y));
        m_currentPoint = new Float2(x, y);
    }

    public void CubicTo(Float2 control1, Float2 control2, Float2 end) =>
        CubicTo(control1.X, control1.Y, control2.X, control2.Y, end.X, end.Y);

    /// An SVG endpoint arc, stored as the cubics that approximate it.
    ///
    /// Converted HERE rather than kept as an arc command, so everything downstream only ever sees
    /// lines and beziers: one fewer case in the tessellator, the hit test, and the length walk
    /// each.
    public void ArcTo(float rx, float ry, float xAxisRotation, bool largeArc, bool sweep, float x,
        float y)
    {
        EnsureMoveTo();
        Float2 to = new Float2(x, y);

        List<Float2> cubicPoints = [];
        CurveUtils.ArcToCubics(m_currentPoint, rx, ry, xAxisRotation, largeArc, sweep, to,
            cubicPoints);

        // Three points per cubic: two controls and an end.
        for (int i = 0; (i + 2) < cubicPoints.Count; i += 3)
        {
            m_commands.Add(PathCommand.CubicTo);
            m_points.Add(cubicPoints[i]);
            m_points.Add(cubicPoints[i + 1]);
            m_points.Add(cubicPoints[i + 2]);
        }

        // Set from the ARGUMENT rather than from the last emitted point, so an arc that produced
        // nothing still leaves the pen where the caller said.
        m_currentPoint = to;
    }

    public void ArcTo(float rx, float ry, float xAxisRotation, bool largeArc, bool sweep,
        Float2 to) => ArcTo(rx, ry, xAxisRotation, largeArc, sweep, to.X, to.Y);

    /// Closes the current subpath. Does NOTHING before the first MoveTo: there is no subpath to
    /// close, and emitting one would leave a command the iterator cannot place.
    public void Close()
    {
        if (!m_hasMoveTo)
        {
            return;
        }

        m_commands.Add(PathCommand.Close);
        m_currentPoint = m_subPathStart;
    }

    /// A NEW path, and the builder is unchanged: it can go on being used, which is what lets one
    /// builder emit a family of related paths.
    public Path ToPath() => new Path(
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_commands),
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_points));

    public void Clear()
    {
        m_commands.Clear();
        m_points.Clear();
        m_currentPoint = Float2.Zero;
        m_subPathStart = Float2.Zero;
        m_hasMoveTo = false;
    }

    private void EnsureMoveTo()
    {
        if (!m_hasMoveTo)
        {
            MoveTo(0.0f, 0.0f);
        }
    }
}
