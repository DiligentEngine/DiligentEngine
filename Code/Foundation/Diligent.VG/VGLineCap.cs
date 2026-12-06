namespace Diligent.VG;

/// How a stroke ends.
public enum VGLineCap
{
    /// Flat, at exactly the endpoint.
    Butt,

    /// Rounded, extending half the stroke width past the endpoint.
    Round,

    /// Square, extending half the stroke width past the endpoint.
    Square,
}
