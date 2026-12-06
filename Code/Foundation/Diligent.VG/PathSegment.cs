using System;
using Diligent.Core;

namespace Diligent.VG;

/// One step of a path, as iteration yields it.
///
/// A `ref struct`, because its points are a borrowed span into the path's own point stream and C#
/// will not put a span in an ordinary struct. The Beef's span was just as borrowed: a segment
/// outlives nothing, being read and discarded inside the iteration that produced it.
public ref struct PathSegment
{
    public PathCommand Command;

    /// This command's own points, NOT including where the pen already was.
    public ReadOnlySpan<Float2> Points;

    /// Where the pen was before this segment, which every curve needs as its first point.
    public Float2 StartPoint;
}
