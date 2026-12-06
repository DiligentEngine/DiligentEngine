namespace Diligent.VG;

/// How a stroke turns a corner.
public enum VGLineJoin
{
    /// Sharp, clamped by the miter limit: a very shallow angle produces an arbitrarily long spike
    /// otherwise.
    Miter,
    Round,

    /// Cut flat across the corner.
    Bevel,
}
