namespace Diligent.VG;

/// What one step of a path does. The number of POINTS each consumes is part of the contract: a
/// command stream and a point stream are walked together, so a mismatch silently reinterprets
/// everything after it.
public enum PathCommand : byte
{
    /// Move the pen, starting a new subpath. One point.
    MoveTo,

    /// A straight line. One point.
    LineTo,

    /// A quadratic curve: one control point, then the end.
    QuadTo,

    /// A cubic curve: two control points, then the end.
    CubicTo,

    /// Back to where the current subpath began. NO points: the destination is already known.
    Close,
}
