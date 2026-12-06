namespace Diligent.VG;

/// How the interior of a path is decided.
public enum FillRule
{
    /// Inside when a ray from the point crosses an odd number of edges. Overlapping subpaths
    /// cancel, which is how a hole is cut without stating that it is one.
    EvenOdd,

    /// Inside when the winding number is non zero, so direction decides: a hole is a subpath
    /// wound the other way.
    NonZero,
}
